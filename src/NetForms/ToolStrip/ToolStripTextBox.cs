using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class ToolStripTextBox
{
    public ToolStripTextBox(Control c) : base(RejectHostedControl(c)) { }

    public void AppendText(string? text) => TextBox.AppendText(text);
    public void Clear() => TextBox.Clear();
    public void ClearUndo() => TextBox.ClearUndo();
    public void Copy() => TextBox.Copy();
    public void Cut() => TextBox.Cut();
    public void DeselectAll() => TextBox.DeselectAll();
    public char GetCharFromPosition(Point pt) => TextBox.GetCharFromPosition(pt);
    public int GetCharIndexFromPosition(Point pt) => TextBox.GetCharIndexFromPosition(pt);
    public int GetFirstCharIndexFromLine(int lineNumber) => TextBox.GetFirstCharIndexFromLine(lineNumber);
    public int GetFirstCharIndexOfCurrentLine() => TextBox.GetFirstCharIndexOfCurrentLine();
    public int GetLineFromCharIndex(int index) => TextBox.GetLineFromCharIndex(index);
    public Point GetPositionFromCharIndex(int index) => TextBox.GetPositionFromCharIndex(index);
    public void Paste() => TextBox.Paste();
    public void ScrollToCaret() => TextBox.ScrollToCaret();
    public void Select(int start, int length) => TextBox.Select(start, length);
    public void Undo() => TextBox.Undo();

    [Category("Behavior")]
    [Description("Allows the Tab key to insert a tab character.")]
    [DefaultValue(false)]
    public bool AcceptsTab { get => TextBox.AcceptsTab; set => TextBox.AcceptsTab = value; }

    [Category("Behavior")]
    [Description("Allows the Enter key to start a new line in a multiline text box.")]
    [DefaultValue(false)]
    public bool AcceptsReturn { get => TextBox.AcceptsReturn; set => TextBox.AcceptsReturn = value; }

    [Description("The custom suggestions available for automatic completion.")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public AutoCompleteStringCollection AutoCompleteCustomSource { get => TextBox.AutoCompleteCustomSource; set => TextBox.AutoCompleteCustomSource = value; }

    [Description("How the control presents automatic completions.")]
    [DefaultValue(AutoCompleteMode.None)]
    public AutoCompleteMode AutoCompleteMode { get => TextBox.AutoCompleteMode; set => TextBox.AutoCompleteMode = value; }

    [Description("The source of the automatic completions.")]
    [DefaultValue(AutoCompleteSource.None)]
    public AutoCompleteSource AutoCompleteSource { get => TextBox.AutoCompleteSource; set => TextBox.AutoCompleteSource = value; }

    [Category("Appearance")]
    [Description("The border around the text box.")]
    [DefaultValue(BorderStyle.Fixed3D)]
    public BorderStyle BorderStyle { get => TextBox.BorderStyle; set => TextBox.BorderStyle = value; }

    [Category("Behavior")]
    [Description("Whether the last edit can be undone.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanUndo => TextBox.CanUndo;

    [Category("Behavior")]
    [Description("How typed characters are capitalized.")]
    [DefaultValue(CharacterCasing.Normal)]
    public CharacterCasing CharacterCasing { get => TextBox.CharacterCasing; set => TextBox.CharacterCasing = value; }

    [Category("Behavior")]
    [Description("Hides the selection when the control loses focus.")]
    [DefaultValue(true)]
    public bool HideSelection { get => TextBox.HideSelection; set => TextBox.HideSelection = value; }

    [Category("Appearance")]
    [Description("The individual lines of text.")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] Lines { get => TextBox.Lines; set => TextBox.Lines = value; }

    [Category("Behavior")]
    [Description("Whether the user has edited the text.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Modified { get => TextBox.Modified; set => TextBox.Modified = value; }

    [Category("Behavior")]
    [Description("Allows more than one line of text.")]
    [DefaultValue(false)]
    [Localizable(true)]
    [Browsable(false)]
    public bool Multiline { get => TextBox.Multiline; set => TextBox.Multiline = value; }

    [Category("Appearance")]
    [Description("The number of characters selected.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectionLength { get => TextBox.SelectionLength; set => TextBox.SelectionLength = value; }

    [Category("Appearance")]
    [Description("The starting character of the selection.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectionStart { get => TextBox.SelectionStart; set => TextBox.SelectionStart = value; }

    [Category("Behavior")]
    [Description("Enables standard editing shortcut keys.")]
    [DefaultValue(true)]
    public bool ShortcutsEnabled { get => TextBox.ShortcutsEnabled; set => TextBox.ShortcutsEnabled = value; }

    [Browsable(false)]
    public int TextLength => TextBox.TextLength;

    [Category("Appearance")]
    [Description("The horizontal alignment of the text.")]
    [DefaultValue(HorizontalAlignment.Left)]
    [Localizable(true)]
    public HorizontalAlignment TextBoxTextAlign { get => TextBox.TextAlign; set => TextBox.TextAlign = value; }

    [Category("Behavior")]
    [Description("Wraps text at the edge of a multiline text box.")]
    [DefaultValue(true)]
    [Localizable(true)]
    [Browsable(false)]
    public bool WordWrap { get => TextBox.WordWrap; set => TextBox.WordWrap = value; }

    [Category("Property Changed")]
    [Description("Occurs when the AcceptsTab property changes.")]
    public event EventHandler? AcceptsTabChanged;

    [Category("Property Changed")]
    [Description("Occurs when the BorderStyle property changes.")]
    public event EventHandler? BorderStyleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the HideSelection property changes.")]
    public event EventHandler? HideSelectionChanged;

    [Category("Property Changed")]
    [Description("Occurs when the Modified property changes.")]
    public event EventHandler? ModifiedChanged;

    [Category("Property Changed")]
    [Description("Occurs when the Multiline property changes.")]
    [Browsable(false)]
    public event EventHandler? MultilineChanged;

    [Category("Property Changed")]
    [Description("Occurs when the ReadOnly property changes.")]
    public event EventHandler? ReadOnlyChanged;

    [Category("Property Changed")]
    [Description("Occurs when the TextBoxTextAlign property changes.")]
    public event EventHandler? TextBoxTextAlignChanged;

    protected virtual void OnAcceptsTabChanged(EventArgs e) => AcceptsTabChanged?.Invoke(this, e);
    protected virtual void OnBorderStyleChanged(EventArgs e) => BorderStyleChanged?.Invoke(this, e);
    protected virtual void OnHideSelectionChanged(EventArgs e) => HideSelectionChanged?.Invoke(this, e);
    protected virtual void OnModifiedChanged(EventArgs e) => ModifiedChanged?.Invoke(this, e);
    protected virtual void OnMultilineChanged(EventArgs e) => MultilineChanged?.Invoke(this, e);
    protected virtual void OnReadOnlyChanged(EventArgs e) => ReadOnlyChanged?.Invoke(this, e);

    protected override void OnSubscribeControlEvents(Control control)
    {
        base.OnSubscribeControlEvents(control);
        var child = (TextBox)control;
        child.AcceptsTabChanged += HandleAcceptsTabChanged;
        child.BorderStyleChanged += HandleBorderStyleChanged;
        child.HideSelectionChanged += HandleHideSelectionChanged;
        child.ModifiedChanged += HandleModifiedChanged;
        child.MultilineChanged += HandleMultilineChanged;
        child.ReadOnlyChanged += HandleReadOnlyChanged;
        child.TextAlignChanged += HandleTextBoxTextAlignChanged;
    }

    protected override void OnUnsubscribeControlEvents(Control control)
    {
        base.OnUnsubscribeControlEvents(control);
        var child = (TextBox)control;
        child.AcceptsTabChanged -= HandleAcceptsTabChanged;
        child.BorderStyleChanged -= HandleBorderStyleChanged;
        child.HideSelectionChanged -= HandleHideSelectionChanged;
        child.ModifiedChanged -= HandleModifiedChanged;
        child.MultilineChanged -= HandleMultilineChanged;
        child.ReadOnlyChanged -= HandleReadOnlyChanged;
        child.TextAlignChanged -= HandleTextBoxTextAlignChanged;
    }

    private void HandleAcceptsTabChanged(object? sender, EventArgs e) => OnAcceptsTabChanged(e);
    private void HandleBorderStyleChanged(object? sender, EventArgs e) => OnBorderStyleChanged(e);
    private void HandleHideSelectionChanged(object? sender, EventArgs e) => OnHideSelectionChanged(e);
    private void HandleModifiedChanged(object? sender, EventArgs e) => OnModifiedChanged(e);
    private void HandleMultilineChanged(object? sender, EventArgs e) => OnMultilineChanged(e);
    private void HandleReadOnlyChanged(object? sender, EventArgs e) => OnReadOnlyChanged(e);
    private void HandleTextBoxTextAlignChanged(object? sender, EventArgs e) => TextBoxTextAlignChanged?.Invoke(this, e);
}
