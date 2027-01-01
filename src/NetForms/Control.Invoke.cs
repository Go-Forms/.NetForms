using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace System.Windows.Forms;

public partial class Control
{
    private CallbackQueue? _callbacks;

    // A hidden child can marshal through the closest created parent. A detached
    // control without a handle has no thread affinity yet.
    private Control? MarshalingControl
    {
        get
        {
            for (Control? control = this; control != null; control = control._parent)
                if (control.IsHandleCreated) return control;
            return null;
        }
    }

    private Control RequireMarshalingControl() => MarshalingControl ??
        throw new InvalidOperationException("Invoke or BeginInvoke cannot be called on a control until the window handle has been created.");

    private CallbackQueue Callbacks => LazyInitializer.EnsureInitialized(ref _callbacks, () => new CallbackQueue(this));

    // EndInvoke on the UI thread has to drain earlier work itself: blocking that thread
    // while waiting for the platform to deliver the posted action would deadlock.
    private sealed class CallbackQueue(Control owner)
    {
        private readonly Queue<PendingCall> _pending = new();
        private bool _closed;

        internal void Post(PendingCall call, bool synchronous = false)
        {
            lock (_pending)
            {
                if (_closed || !owner.IsHandleCreated) throw new ObjectDisposedException(owner.Name);
                _pending.Enqueue(call);
            }
            // Invoke on the owning thread also runs work posted earlier.
            // A reentrant Invoke must keep that order inside the outer callback.
            if (synchronous) Drain();
            else Application.Platform.Post(DrainPosted);
        }

        private void DrainPosted()
        {
            using var scope = WindowsFormsSynchronizationContext.EnterDispatch();
            Drain();
            Application.QueueIdle();
        }

        private void Drain()
        {
            while (true)
            {
                PendingCall call;
                lock (_pending)
                {
                    if (_pending.Count == 0) return;
                    call = _pending.Dequeue();
                }
                call.Run();
            }
        }

        internal void DrainOnUiThread()
        {
            if (owner._handleThreadId == Environment.CurrentManagedThreadId) Drain();
        }

        internal void Close()
        {
            lock (_pending) _closed = true;
            while (true)
            {
                PendingCall call;
                lock (_pending)
                {
                    if (_pending.Count == 0) return;
                    call = _pending.Dequeue();
                }
                call.Reject(new ObjectDisposedException(owner.Name));
            }
        }
    }

    private abstract class PendingCall
    {
        private readonly ExecutionContext? _context = ExecutionContext.Capture();

        internal void Run()
        {
            try
            {
                if (_context == null) Execute();
                else ExecutionContext.Run(_context, static o => ((PendingCall)o!).Execute(), this);
            }
            catch (Exception ex) { Reject(ex); }
        }

        protected abstract void Execute();
        internal abstract void Reject(Exception error);
    }

    private sealed class Invocation(CallbackQueue queue, Control caller, Delegate method, object?[]? args) : PendingCall, IAsyncResult
    {
        private readonly TaskCompletionSource<object?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public object? AsyncState => null;
        public WaitHandle AsyncWaitHandle => ((IAsyncResult)_result.Task).AsyncWaitHandle;
        public bool CompletedSynchronously => false;
        public bool IsCompleted => _result.Task.IsCompleted;

        protected override void Execute() => _result.TrySetResult(caller.InvokeDelegate(method, args));
        internal override void Reject(Exception error) => _result.TrySetException(error);
        internal object? End()
        {
            if (!IsCompleted) queue.DrainOnUiThread();
            return _result.Task.GetAwaiter().GetResult();
        }
    }

    private object? InvokeDelegate(Delegate method, object?[]? args)
    {
        if (method is EventHandler handler)
        {
            handler(args is { Length: > 0 } ? args[0] : this, args is { Length: > 1 } ? (EventArgs)args[1]! : EventArgs.Empty);
            return null;
        }
        try { return method.DynamicInvoke(args); }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    public IAsyncResult BeginInvoke(Action method) => BeginInvoke((Delegate)method, null);
    public IAsyncResult BeginInvoke(Delegate method) => BeginInvoke(method, null);

    public IAsyncResult BeginInvoke(Delegate method, params object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(method);
        var queue = RequireMarshalingControl().Callbacks;
        var call = new Invocation(queue, this, method, args);
        queue.Post(call);
        return call;
    }

    public object? EndInvoke(IAsyncResult asyncResult)
    {
        ArgumentNullException.ThrowIfNull(asyncResult);
        if (asyncResult is not Invocation call)
            throw new ArgumentException("Expected a result returned by BeginInvoke.", nameof(asyncResult));
        return call.End();
    }

    public void Invoke(Action method) => Invoke((Delegate)method, null);
    public T Invoke<T>(Func<T> method) => (T)Invoke((Delegate)method)!;
    public object? Invoke(Delegate method) => Invoke(method, null);

    public object? Invoke(Delegate method, params object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(method);
        var owner = RequireMarshalingControl();
        bool sameThread = owner._handleThreadId == Environment.CurrentManagedThreadId;
        if (sameThread && owner._callbacks == null) return InvokeDelegate(method, args);
        var queue = owner.Callbacks;
        var call = new Invocation(queue, this, method, args);
        queue.Post(call, synchronous: sameThread);
        return call.End();
    }

    public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return InvokeAsync<object?>(() => { callback(); return null; }, cancellationToken);
    }

    public Task<T> InvokeAsync<T>(Func<T> callback, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return PostAsync(_ => ValueTask.FromResult(callback()), cancellationToken);
    }

    public Task InvokeAsync(Func<CancellationToken, ValueTask> callback, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return PostAsync<object?>(async token => { await callback(token); return null; }, cancellationToken);
    }

    public Task<T> InvokeAsync<T>(Func<CancellationToken, ValueTask<T>> callback, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return PostAsync(callback, cancellationToken);
    }

    private Task<T> PostAsync<T>(Func<CancellationToken, ValueTask<T>> callback, CancellationToken cancellationToken)
    {
        // Unlike BeginInvoke, .NET 10 InvokeAsync requires the target's own handle. An
        // already cancelled request completes with default(T) before anything is posted.
        if (!IsHandleCreated)
            return Task.FromException<T>(new InvalidOperationException("InvokeAsync requires a created control."));
        if (cancellationToken.IsCancellationRequested) return Task.FromResult<T>(default!);
        var call = new AsyncInvocation<T>(callback, cancellationToken);
        try { Callbacks.Post(call); }
        catch (Exception ex) { call.Reject(ex); }
        return call.Result;
    }

    private sealed class AsyncInvocation<T> : PendingCall
    {
        private readonly Func<CancellationToken, ValueTask<T>> _callback;
        private readonly CancellationToken _token;
        private readonly CancellationTokenRegistration _registration;
        private readonly TaskCompletionSource<T> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal AsyncInvocation(Func<CancellationToken, ValueTask<T>> callback, CancellationToken token)
        {
            _callback = callback;
            _token = token;
            _registration = token.UnsafeRegister(static (state, canceled) =>
                ((TaskCompletionSource<T>)state!).TrySetCanceled(canceled), _result);
        }

        internal Task<T> Result => _result.Task;

        internal override void Reject(Exception error)
        {
            _registration.Dispose();
            _result.TrySetException(error);
        }

        protected override void Execute() => _ = RunAsync();

        private async Task RunAsync()
        {
            try
            {
                if (!_result.Task.IsCompleted) _result.TrySetResult(await _callback(_token));
            }
            catch (OperationCanceledException ex) when (ex.CancellationToken.IsCancellationRequested)
            {
                _result.TrySetCanceled(ex.CancellationToken);
            }
            catch (Exception ex) { _result.TrySetException(ex); }
            finally { _registration.Dispose(); }
        }
    }
}
