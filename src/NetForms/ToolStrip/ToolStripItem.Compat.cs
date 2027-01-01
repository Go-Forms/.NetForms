using System.ComponentModel;
using System.Windows.Input;

namespace System.Windows.Forms;

/// <summary>Tool strip item commands, lifetime and accessibility metadata.</summary>
public abstract partial class ToolStripItem
{
    private CommandBinding? _commandBinding;
    private CommandBinding Binding => _commandBinding ??= new(value => Enabled = value, OnCommandChanged,
        OnCommandParameterChanged, OnCommandCanExecuteChanged);

    [Category("Data")]
    [Description("The command executed when the item is clicked.")]
    [Browsable(false)]
    [Bindable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual ICommand? Command
    {
        get => _commandBinding?.Command;
        set => Binding.SetCommand(value, _enabled);
    }

    [Category("Data")]
    [Description("The parameter passed to the command.")]
    [Bindable(true)]
    [TypeConverter(typeof(StringConverter))]
    public virtual object? CommandParameter
    {
        get => _commandBinding?.Parameter;
        set => Binding.Parameter = value;
    }

    internal bool ShouldSerializeCommandParameter() => CommandParameter != null;

    [Category("Data")]
    [Description("Occurs when the command changes.")]
    public event EventHandler? CommandChanged;

    [Category("Data")]
    [Description("Occurs when the command parameter changes.")]
    public event EventHandler? CommandParameterChanged;

    [Category("Data")]
    [Description("Occurs when the command reports a change in its availability.")]
    public event EventHandler? CommandCanExecuteChanged;

    protected virtual void OnCommandChanged(EventArgs e) => CommandChanged?.Invoke(this, e);

    protected virtual void OnCommandParameterChanged(EventArgs e) => CommandParameterChanged?.Invoke(this, e);

    protected virtual void OnCommandCanExecuteChanged(EventArgs e) => CommandCanExecuteChanged?.Invoke(this, e);

    protected virtual void OnRequestCommandExecute(EventArgs e) => _commandBinding?.Execute();

    private bool _isDisposed;

    /// <summary>True once the item is disposed (BindingNavigator forgets disposed items through it).</summary>
    [Browsable(false)]
    public bool IsDisposed => _isDisposed;

    protected override void Dispose(bool disposing)
    {
        if (_isDisposed) return;
        _isDisposed = true;
        if (disposing)
        {
            _commandBinding?.Dispose();
            Owner?.Items.Remove(this);
        }
        base.Dispose(disposing);
    }

    /// <summary>Whether to mirror the image when the item reads from right to left.</summary>
    [Category("Appearance")]
    [Localizable(true)]
    [DefaultValue(false)]
    [Description("Specifies whether the image should be mirrored when the ToolStripItem is right to left.")]
    public bool RightToLeftAutoMirrorImage { get; set; }

    [Category("Accessibility")]
    [DefaultValue(null)]
    [Localizable(true)]
    [Description("The name that will be reported to accessibility clients.")]
    public string? AccessibleName { get; set; }

    [Category("Accessibility")]
    [DefaultValue(null)]
    [Localizable(true)]
    [Description("The description that will be reported to accessibility clients.")]
    public string? AccessibleDescription { get; set; }

    [Category("Accessibility")]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Description("The default action description of the control for use by accessibility client applications.")]
    public string? AccessibleDefaultActionDescription { get; set; }

    [Category("Accessibility")]
    [DefaultValue(AccessibleRole.Default)]
    [Description("The role that will be reported to accessibility clients.")]
    public AccessibleRole AccessibleRole { get; set; } = AccessibleRole.Default;
}
