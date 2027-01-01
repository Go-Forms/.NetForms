using System.Threading.Tasks;

namespace System.Windows.Forms;

/// <summary>Lifetime of a form hosted by an existing UI event loop.</summary>
public sealed class ApplicationSession : System.IDisposable
{
    private readonly Form _mainForm;
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _ending;
    internal ApplicationSession(Form mainForm) => _mainForm = mainForm;
    public Task Completion => _completion.Task;
    internal void Complete()
    {
        if (_ending || _completion.Task.IsCompleted) return;
        _ending = true;
        try
        {
            foreach (var form in System.Linq.Enumerable.ToArray(Application.OpenForms)) form.Dispose();
            Application.EndSession(this);
        }
        finally { _completion.TrySetResult(); }
    }
    /// <summary>Host destruction is unconditional, unlike the cancellable Form.Close.</summary>
    public void Dispose()
    {
        if (_completion.Task.IsCompleted) return;
        foreach (var form in System.Linq.Enumerable.ToArray(Application.OpenForms)) form.Dispose();
        _mainForm.Dispose();
        Complete();
    }
}
