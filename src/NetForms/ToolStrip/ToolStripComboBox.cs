using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class ToolStripComboBox
{
    public ToolStripComboBox(Control c) : base(RejectHostedControl(c)) { }

    public void BeginUpdate() => ComboBox.BeginUpdate();
    public void EndUpdate() => ComboBox.EndUpdate();
    public int FindString(string s) => ComboBox.FindString(s);
    public int FindString(string s, int startIndex) => ComboBox.FindString(s, startIndex);
    public int FindStringExact(string s) => ComboBox.FindStringExact(s);
    public int FindStringExact(string s, int startIndex) => ComboBox.FindStringExact(s, startIndex);
    public int GetItemHeight(int index) => ComboBox.GetItemHeight(index);
    public void Select(int start, int length) => ComboBox.Select(start, length);
    public void SelectAll() => ComboBox.SelectAll();

    internal bool ShouldSerializeDropDownWidth() => ComboBox.ShouldSerializeDropDownWidth();

    [Description("The custom suggestions available for automatic completion.")]
    [Localizable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public AutoCompleteStringCollection AutoCompleteCustomSource { get => ComboBox.AutoCompleteCustomSource; set => ComboBox.AutoCompleteCustomSource = value; }

    [Description("How the control presents automatic completions.")]
    [DefaultValue(AutoCompleteMode.None)]
    public AutoCompleteMode AutoCompleteMode { get => ComboBox.AutoCompleteMode; set => ComboBox.AutoCompleteMode = value; }

    [Description("The source of the automatic completions.")]
    [DefaultValue(AutoCompleteSource.None)]
    public AutoCompleteSource AutoCompleteSource { get => ComboBox.AutoCompleteSource; set => ComboBox.AutoCompleteSource = value; }

    [Category("Behavior")]
    [Description("The height of the drop-down list in pixels.")]
    [DefaultValue(106)]
    public int DropDownHeight { get => ComboBox.DropDownHeight; set => ComboBox.DropDownHeight = value; }

    [Category("Behavior")]
    [Description("The width of the drop-down list in pixels.")]
    public int DropDownWidth { get => ComboBox.DropDownWidth; set => ComboBox.DropDownWidth = value; }

    [Description("Whether the drop-down list is visible.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DroppedDown { get => ComboBox.DroppedDown; set => ComboBox.DroppedDown = value; }

    [Category("Appearance")]
    [Description("The drawing style of the combo box.")]
    [DefaultValue(FlatStyle.Popup)]
    [Localizable(true)]
    public FlatStyle FlatStyle { get => ComboBox.FlatStyle; set => ComboBox.FlatStyle = value; }

    [Category("Behavior")]
    [Description("Fits a whole number of items in the drop-down list.")]
    [DefaultValue(true)]
    [Localizable(true)]
    public bool IntegralHeight { get => ComboBox.IntegralHeight; set => ComboBox.IntegralHeight = value; }

    [Category("Behavior")]
    [Description("The maximum number of items shown in the drop-down list.")]
    [DefaultValue(8)]
    [Localizable(true)]
    public int MaxDropDownItems { get => ComboBox.MaxDropDownItems; set => ComboBox.MaxDropDownItems = value; }

    [Category("Behavior")]
    [Description("The maximum number of characters the user can enter.")]
    [DefaultValue(0)]
    [Localizable(true)]
    public int MaxLength { get => ComboBox.MaxLength; set => ComboBox.MaxLength = value; }

    [Description("The selected portion of the text.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SelectedText { get => ComboBox.SelectedText; set => ComboBox.SelectedText = value; }

    [Description("The number of characters selected.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectionLength { get => ComboBox.SelectionLength; set => ComboBox.SelectionLength = value; }

    [Description("The starting character of the selection.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectionStart { get => ComboBox.SelectionStart; set => ComboBox.SelectionStart = value; }

    [Category("Behavior")]
    [Description("Keeps items sorted by their display text.")]
    [DefaultValue(false)]
    public bool Sorted { get => ComboBox.Sorted; set => ComboBox.Sorted = value; }

    [Category("Behavior")]
    [Description("Occurs when the drop-down list opens.")]
    public event EventHandler? DropDown;

    [Category("Behavior")]
    [Description("Occurs when the drop-down list closes.")]
    public event EventHandler? DropDownClosed;

    [Category("Behavior")]
    [Description("Occurs when the DropDownStyle property changes.")]
    public event EventHandler? DropDownStyleChanged;

    [Category("Behavior")]
    [Description("Occurs when the user edits the text.")]
    public event EventHandler? TextUpdate;

    protected virtual void OnDropDown(EventArgs e) => DropDown?.Invoke(this, e);
    protected virtual void OnDropDownClosed(EventArgs e) => DropDownClosed?.Invoke(this, e);
    protected virtual void OnDropDownStyleChanged(EventArgs e) => DropDownStyleChanged?.Invoke(this, e);
    protected virtual void OnTextUpdate(EventArgs e) => TextUpdate?.Invoke(this, e);
    protected virtual void OnSelectedIndexChanged(EventArgs e) => SelectedIndexChanged?.Invoke(this, e);
    protected virtual void OnSelectionChangeCommitted(EventArgs e) { }

    protected override void OnSubscribeControlEvents(Control control)
    {
        base.OnSubscribeControlEvents(control);
        var child = (ComboBox)control;
        child.DropDown += HandleDropDown;
        child.DropDownClosed += HandleDropDownClosed;
        child.DropDownStyleChanged += HandleDropDownStyleChanged;
        child.TextUpdate += HandleTextUpdate;
        child.SelectedIndexChanged += HandleSelectedIndexChanged;
        child.SelectionChangeCommitted += HandleSelectionChangeCommitted;
    }

    protected override void OnUnsubscribeControlEvents(Control control)
    {
        base.OnUnsubscribeControlEvents(control);
        var child = (ComboBox)control;
        child.DropDown -= HandleDropDown;
        child.DropDownClosed -= HandleDropDownClosed;
        child.DropDownStyleChanged -= HandleDropDownStyleChanged;
        child.TextUpdate -= HandleTextUpdate;
        child.SelectedIndexChanged -= HandleSelectedIndexChanged;
        child.SelectionChangeCommitted -= HandleSelectionChangeCommitted;
    }

    private void HandleDropDown(object? sender, EventArgs e) => OnDropDown(e);
    private void HandleDropDownClosed(object? sender, EventArgs e) => OnDropDownClosed(e);
    private void HandleDropDownStyleChanged(object? sender, EventArgs e) => OnDropDownStyleChanged(e);
    private void HandleTextUpdate(object? sender, EventArgs e) => OnTextUpdate(e);
    private void HandleSelectedIndexChanged(object? sender, EventArgs e) => OnSelectedIndexChanged(e);
    private void HandleSelectionChangeCommitted(object? sender, EventArgs e) => OnSelectionChangeCommitted(e);
}
