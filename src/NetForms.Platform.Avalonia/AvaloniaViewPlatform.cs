using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;
using Rectangle = System.Drawing.Rectangle;

namespace NetForms.Platform.Avalonia;

/// <summary>Experimental single-view host. No desktop Window and no nested message pump.</summary>
public sealed class AvaloniaViewPlatform : IPlatform, IAsyncPlatformIO, IDisposable
{
    private readonly Grid _view = new() { Background = Brushes.Transparent, ClipToBounds = true };
    private readonly List<ViewWindow> _windows = new();
    private readonly Border _blocker = new() { Background = new SolidColorBrush(Color.FromArgb(80, 0, 0, 0)) };
    private ViewWindow? _main;
    private ViewWindow? _active;
    private bool _disposed;
    public Control View => _view;
    /// <summary>
    /// Optional download target for hosts without a writable file picker. Receives the suggested
    /// name and buffered contents when the write stream closes. Intended for small exports.
    /// </summary>
    public Action<string, byte[]>? DownloadFile { get; init; }
    public PlatformColors Colors => HostColors.Read() ?? default;
    public bool SupportsNestedMessageLoops => false;
    public bool IsUIThread => Dispatcher.UIThread.CheckAccess();

    public AvaloniaViewPlatform()
    {
        _view.SizeChanged += (_, _) => LayoutWindows();
        _view.AttachedToVisualTree += (_, _) => LayoutWindows();
    }
    public void Initialize()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Dispatcher.UIThread.VerifyAccess();
        if (global::Avalonia.Application.Current == null)
            throw new InvalidOperationException("Initialize Avalonia before creating a NetForms view host.");
    }
    public IPlatformWindow CreateWindow(IWindowHost host)
    {
        Initialize();
        var window = new ViewWindow(this, host);
        _main ??= window;
        return window;
    }
    private static PlatformNotSupportedException Sync(string operation) =>
        new(operation + " is unavailable in a single-view host. Use Application.Start, ShowDialogAsync and asynchronous platform I/O.");
    public void RunMessageLoop() => throw Sync(nameof(RunMessageLoop));
    public void ExitMessageLoop() => throw Sync(nameof(ExitMessageLoop));
    public void DoEvents() => throw Sync(nameof(DoEvents));
    public string? GetClipboardText() => throw Sync(nameof(GetClipboardText));
    public void SetClipboardText(string text) => throw Sync(nameof(SetClipboardText));
    public string[]? ShowOpenFileDialog(IPlatformWindow? owner, FileDialogOptions options) => throw Sync(nameof(ShowOpenFileDialog));
    public string? ShowSaveFileDialog(IPlatformWindow? owner, FileDialogOptions options) => throw Sync(nameof(ShowSaveFileDialog));
    public string? ShowFolderDialog(IPlatformWindow? owner, FolderDialogOptions options) => throw Sync(nameof(ShowFolderDialog));
    public IPlatformTrayIcon? CreateTrayIcon(ITrayIconHost host) => throw new PlatformNotSupportedException("Tray icons require a desktop host.");
    public void Post(Action action) => Dispatcher.UIThread.Post(action);
    public void PostIdle(Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.ApplicationIdle);
    public IPlatformTimer CreateTimer(Action tick) => new ViewTimer(tick);
    public ScreenInfo[] GetScreens()
    {
        var bounds = new Rectangle(0, 0, Math.Max(1, (int)_view.Bounds.Width), Math.Max(1, (int)_view.Bounds.Height));
        return [new("view", bounds, bounds, true, 32)];
    }
    private TopLevel TopLevel => global::Avalonia.Controls.TopLevel.GetTopLevel(_view)
        ?? throw new InvalidOperationException("Attach the view to the host before using platform I/O.");
    public Task<IPlatformFile?> OpenFileAsync(IPlatformWindow? owner, FileDialogOptions options)
        => AvaloniaStorage.OpenAsync(TopLevel.StorageProvider, options);
    public Task<IPlatformFile?> SaveFileAsync(IPlatformWindow? owner, FileDialogOptions options)
        => DownloadFile == null ? AvaloniaStorage.SaveAsync(TopLevel.StorageProvider, options)
            : Task.FromResult<IPlatformFile?>(new Download(options, DownloadFile));
    public Task<string?> GetClipboardTextAsync() => ClipboardExtensions.TryGetTextAsync(TopLevel.Clipboard
        ?? throw new PlatformNotSupportedException("Clipboard is not available."));
    public Task SetClipboardTextAsync(string text) => ClipboardExtensions.SetTextAsync(TopLevel.Clipboard
        ?? throw new PlatformNotSupportedException("Clipboard is not available."), text);

    /// <summary>Android Back first dismisses a popup/dialog, then asks the main form to close (cancellable).</summary>
    public void Back()
    {
        Dispatcher.UIThread.VerifyAccess();
        _windows.LastOrDefault(w => w.IsVisible)?.Close();
    }
    private void LayoutWindows()
    {
        foreach (var window in _windows.ToArray()) window.Layout();
    }
    private ViewWindow? Modal => _windows.LastOrDefault(w => w.IsVisible && w.IsModal);
    private void Refresh()
    {
        // A popup can appear between pointer down and pointer up. Detaching the owner's
        // surface at this point drops the pending release and breaks keyboard focus.
        var children = _view.Children;
        var modal = Modal;
        int modalIndex = modal == null ? -1 : _windows.IndexOf(modal);
        if (modal == null) children.Remove(_blocker);
        int index = 0;
        for (int i = 0; i < _windows.Count; i++)
        {
            var window = _windows[i];
            window.Surface.IsEnabled = modalIndex < 0 || i >= modalIndex;
            if (window == modal) Place(_blocker);
            Place(window.Frame);
        }
        LayoutWindows();

        void Place(Control child)
        {
            if (index >= children.Count || !ReferenceEquals(children[index], child))
            {
                int oldIndex = children.IndexOf(child);
                if (oldIndex < 0) children.Insert(index, child);
                else children.Move(oldIndex, index);
            }
            index++;
        }
    }
    private void Activate(ViewWindow window)
    {
        if (!window.IsVisible || !window.ShowActivated) return;
        var modal = Modal;
        if (modal != null && _windows.IndexOf(window) < _windows.IndexOf(modal)) return;
        if (_active != window)
        {
            _active?.Host.Deactivated();
            _active = window;
            window.Host.Activated();
        }
        window.Surface.Focus();
    }
    private void Remove(ViewWindow window)
    {
        _windows.Remove(window);
        _view.Children.Remove(window.Frame);
        if (_active == window) { _active.Host.Deactivated(); _active = null; }
        Refresh();
        var next = Modal ?? _windows.LastOrDefault(w => w.IsVisible && w.ShowActivated);
        if (next != null) Activate(next);
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var window in _windows.ToArray()) window.Dispose();
        _view.Children.Clear();
    }

    private sealed class ViewTimer : IPlatformTimer
    {
        private readonly DispatcherTimer _timer = new();
        public ViewTimer(Action tick) { _timer.Interval = TimeSpan.FromMilliseconds(100); _timer.Tick += (_, _) => tick(); }
        public TimeSpan Interval { get => _timer.Interval; set => _timer.Interval = value; }
        public bool IsRunning => _timer.IsEnabled;
        public void Start() => _timer.Start();
        public void Stop() => _timer.Stop();
        public void Dispose() => _timer.Stop();
    }

    private sealed class ViewWindow : IPlatformWindow
    {
        private readonly AvaloniaViewPlatform _platform;
        internal readonly IWindowHost Host;
        internal readonly FormSurface Surface;
        internal readonly Border Frame;
        private Size _requested = new(300, 300);
        private Size _size;
        private Point _location;
        private bool _closed;
        internal bool IsModal;
        public ViewWindow(AvaloniaViewPlatform platform, IWindowHost host)
        {
            _platform = platform;
            Host = host;
            Surface = new FormSurface(host);
            Frame = new Border { Child = Surface, ClipToBounds = true };
            Surface.PointerPressed += (_, _) => _platform.Activate(this);
        }
        public string Title { get; set; } = "";
        public Size ClientSize { get => _size.IsEmpty ? _requested : _size; set { _requested = value; Layout(); } }
        public Point Location { get => _location; set { _location = value; Layout(); } }
        public bool Resizable { get; set; } = true;
        public bool ShowInTaskbar { get; set; }
        public Size MinimumClientSize { get; set; }
        public Size MaximumClientSize { get; set; }
        public WindowStartPosition StartPosition { get; set; }
        public IPlatformWindow? Owner { get; set; }
        public PlatformWindowState State { get; set; }
        public bool Decorations { get; set; } = true;
        public bool CanMinimize { get; set; }
        public bool CanMaximize { get; set; }
        public bool TopMost { get; set; }
        public double Opacity { get => Frame.Opacity; set => Frame.Opacity = value; }
        public bool ShowActivated { get => Surface.Focusable; set => Surface.Focusable = value; }
        public bool IsVisible { get; private set; }
        public bool IsActive => _platform._active == this;
        public double Scaling => global::Avalonia.Controls.TopLevel.GetTopLevel(Surface)?.RenderScaling ?? 1;
        internal void Layout()
        {
            if (!IsVisible) return;
            int width = (int)_platform._view.Bounds.Width, height = (int)_platform._view.Bounds.Height;
            if (width <= 0 || height <= 0) return;
            bool main = this == _platform._main;
            var size = main ? new Size(width, height) : new Size(Math.Min(width, _requested.Width), Math.Min(height, _requested.Height));
            var location = main ? Point.Empty : StartPosition is WindowStartPosition.CenterOwner or WindowStartPosition.CenterScreen
                ? new Point((width - size.Width) / 2, (height - size.Height) / 2)
                : new Point(Math.Clamp(_location.X, 0, Math.Max(0, width - size.Width)), Math.Clamp(_location.Y, 0, Math.Max(0, height - size.Height)));
            Frame.HorizontalAlignment = HorizontalAlignment.Left;
            Frame.VerticalAlignment = VerticalAlignment.Top;
            Frame.Width = size.Width;
            Frame.Height = size.Height;
            Frame.Margin = new Thickness(location.X, location.Y, 0, 0);
            if (_location != location) { _location = location; Host.Moved(location); }
            if (_size != size) { _size = size; Host.Resized(size); Surface.Invalidate(null); }
        }
        public void Show()
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (IsVisible) return;
            IsVisible = true;
            var modal = _platform.Modal;
            // A modeless form opened by a timer cannot escape an existing modal barrier.
            if (modal != null && !IsModal && Owner != modal)
                _platform._windows.Insert(_platform._windows.IndexOf(modal), this);
            else
                _platform._windows.Add(this);
            _platform.Refresh();
            _platform.Activate(this);
            Host.Shown();
        }
        public void ShowModal(IPlatformWindow? owner) { Owner = owner; IsModal = true; Show(); }
        public void Hide() { if (!IsVisible) return; IsVisible = false; _platform.Remove(this); }
        public void Close()
        {
            if (_closed || Host.Closing(false)) return;
            Dispose();
            Host.Closed();
        }
        public void Activate() => _platform.Activate(this);
        public void SetFrameAppearance(WindowFrameAppearance appearance) => Surface.TransparencyKey = appearance.TransparencyKey;
        public void Invalidate(Rectangle? area) => Surface.Invalidate(area);
        public bool NotifyAccessibility(IAccessibleNode source, AccessibilityChange change, string? text) =>
            Surface.NotifyAccessibility(source, change, text);
        public void SetCapture(bool capture) => Surface.SetPointerCapture(capture);
        public void SetCursor(string cursorName) => Surface.SetCursor(cursorName);
        public void SetCursor(byte[] png, Point hotSpot) => Surface.SetCursor(png, hotSpot);
        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            Hide();
            Surface.ReleaseBuffer();
        }
    }
}
