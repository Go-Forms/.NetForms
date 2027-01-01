using System.Windows.Input;

namespace System.Windows.Forms;

/// <summary>Command state shared by buttons and tool strip items. Only created
/// when a command or parameter is first supplied.</summary>
internal sealed class CommandBinding(
    Action<bool> setEnabled,
    Action<EventArgs> changed,
    Action<EventArgs> parameterChanged,
    Action<EventArgs> availabilityChanged) : IDisposable
{
    private bool _previousEnabled;
    private object? _parameter;

    public ICommand? Command { get; private set; }

    public object? Parameter
    {
        get => _parameter;
        set
        {
            if (ReferenceEquals(value, _parameter)) return;
            _parameter = value;
            parameterChanged(EventArgs.Empty);
        }
    }

    public void SetCommand(ICommand? command, bool enabled)
    {
        if (ReferenceEquals(command, Command)) return;
        if (Command == null) _previousEnabled = enabled;
        else Command.CanExecuteChanged -= OnCanExecuteChanged;
        Command = command;
        if (command == null) setEnabled(_previousEnabled);
        else command.CanExecuteChanged += OnCanExecuteChanged;
        changed(EventArgs.Empty);
        UpdateEnabled();
    }

    private void OnCanExecuteChanged(object? sender, EventArgs e)
    {
        availabilityChanged(e);
        UpdateEnabled();
    }

    private void UpdateEnabled()
    {
        if (Command != null) setEnabled(Command.CanExecute(_parameter));
    }

    public void Execute() => Command?.Execute(_parameter);

    public void Dispose()
    {
        if (Command != null) Command.CanExecuteChanged -= OnCanExecuteChanged;
        Command = null;
        _parameter = null;
    }
}
