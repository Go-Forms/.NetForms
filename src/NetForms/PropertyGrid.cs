using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
/// The property browser. Rows come from <see cref="TypeDescriptor"/>, so anything that describes
/// itself with ComponentModel attributes - including our own controls - shows up the way it does in
/// the designer: categories, descriptions, read-only flags and nested (expandable) values.
/// </summary>
public partial class PropertyGrid : ContainerControl
{
    // Members WinForms hides from the designer on this control (Browsable(false)); checked against the real
    // WinForms by AttributeDiffTests.

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override Image? BackgroundImage
    {
        get => base.BackgroundImage;
        set => base.BackgroundImage = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ImageLayout BackgroundImageLayout
    {
        get => base.BackgroundImageLayout;
        set => base.BackgroundImageLayout = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageChanged
    {
        add => base.BackgroundImageChanged += value;
        remove => base.BackgroundImageChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageLayoutChanged
    {
        add => base.BackgroundImageLayoutChanged += value;
        remove => base.BackgroundImageLayoutChanged -= value;
    }

    private const int RowHeight = 20;
    private const int IndentWidth = 16;
    private const int GlyphWidth = 9;

    private readonly ScrollBarCore _vscroll;
    private object?[] _selectedObjects = Array.Empty<object?>();
    private RootItem? _root;
    private readonly List<PropertyGridRow> _rows = new();
    private GridItem? _selected;
    private PropertySort _propertySort = PropertySort.CategorizedAlphabetical;
    private int _splitterX = -1;
    private bool _draggingSplitter;
    private int _scrollY;
    private bool _helpVisible = true;
    private Control? _editor;
    private PropertyItem? _editing;

    public PropertyGrid()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.ResizeRedraw, true);
        _vscroll = new ScrollBarCore(this, vertical: true, (v, _) => ScrollTo(v));
        InitializeToolbar();
    }

    protected override Size DefaultSize => new Size(130, 130);

    public override Size GetPreferredSize(Size proposedSize)
    {
        // WinForms measures its internal view, toolbar and help pane. Before
        // handle creation their initial extents determine the preferred size.
        int width = Created ? Width + 3 : ToolbarVisible ? 100 : 3;
        int height = Created ? Height + 3 : HelpVisible ? 62 : ToolbarVisible ? 25 : 3;
        return ConstrainPreferredSize(new Size(Math.Max(Padding.Left, width) + Padding.Right,
            Math.Max(Padding.Top, height) + Padding.Bottom));
    }

    // --- selection ----------------------------------------------------------------------------

    [Category("Behavior")]
    [Description("Sets the currently selected object that the grid will browse.")]
    [DefaultValue(null)]
    public object? SelectedObject
    {
        get => _selectedObjects.Length > 0 ? _selectedObjects[0] : null;
        set => SelectedObjects = value == null ? Array.Empty<object?>() : new[] { value };
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object?[] SelectedObjects
    {
        get => (object?[])_selectedObjects.Clone();
        set
        {
            if (value != null && Array.IndexOf(value, null) >= 0)
                throw new ArgumentException("SelectedObjects cannot contain null entries.");
            bool changed = _selectedObjects.Length != (value?.Length ?? 0);
            for (int i = 0; !changed && i < _selectedObjects.Length; i++)
                changed = !ReferenceEquals(_selectedObjects[i], value![i]);
            EndEdit(commit: false);
            _selectedObjects = value == null ? Array.Empty<object?>() : (object?[])value.Clone();
            if (changed) UpdateTabs(PropertyTabScope.Component);
            RefreshCommands();
            if (changed) OnSelectedObjectsChanged(EventArgs.Empty);
            Rebuild();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public GridItem? SelectedGridItem
    {
        get => _selected;
        set => SelectItem(value);
    }

    /// <summary>
    /// The invisible root of the item tree. WinForms has no such property - there it is reached
    /// through <c>SelectedGridItem.Parent</c> - so this is a NetForms convenience, not a copy.
    /// </summary>
    public GridItem? RootGridItem => _root;

    // --- appearance -----------------------------------------------------------------------------

    [Category("Appearance")]
    [Description("Sets the type of sorting that the PropertyGrid will use to display properties.")]
    [DefaultValue(PropertySort.CategorizedAlphabetical)]
    public PropertySort PropertySort
    {
        get => _propertySort;
        set
        {
            if (_propertySort == value) return;
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(PropertySort));
            EndEdit(commit: true);
            bool sameButton = (_propertySort & value & PropertySort.Categorized) != 0;
            _propertySort = value;
            UpdateToolbarState();
            Rebuild();
            if (!sameButton) OnPropertySortChanged(EventArgs.Empty);
        }
    }

    [Category("Appearance")]
    [Description("Sets whether to show the description pane.")]
    [DefaultValue(true)]
    [Localizable(true)]
    public virtual bool HelpVisible
    {
        get => _helpVisible;
        set
        {
            if (_helpVisible == value) return;
            _helpVisible = value;
            LayoutRows();
            Invalidate();
        }
    }

    [Category("Appearance")]
    [Description("Sets whether to display the ToolBar at the top of the PropertyGrid.")]
    [DefaultValue(true)]
    public virtual bool ToolbarVisible
    {
        get => _toolbarVisible;
        set { if (_toolbarVisible == value) return; _toolbarVisible = value; LayoutToolbar(); }
    }

    [Category("Appearance")]
    [Description("Sets buttons to large (32x32) on the PropertyGrid tool bar.")]
    [DefaultValue(false)]
    public bool LargeButtons
    {
        get => _largeButtons;
        set { if (_largeButtons == value) return; _largeButtons = value; LayoutToolbar(); }
    }

    [Description("Sets whether the commands window will be displayed for components with commands.")]
    [Browsable(false)]
    public virtual bool CanShowCommands => _commands.Count != 0;

    [Category("Appearance")]
    [Description("The text color used for category headings. The background color is determined by the LineColor property.")]
    [DefaultValue(typeof(Color), "ControlText")]
    public Color CategoryForeColor { get; set; } = SystemColors.ControlText;

    [Category("Appearance")]
    [Description("The color of the line that separates categories.")]
    [DefaultValue(typeof(Color), "Control")]
    public Color CategorySplitterColor { get; set; } = SystemColors.Control;

    [Category("Appearance")]
    [Description("The background color of the description pane.")]
    [DefaultValue(typeof(Color), "Control")]
    public Color HelpBackColor { get; set; } = SystemColors.Control;

    [Category("Appearance")]
    [Description("The foreground color of the description pane.")]
    [DefaultValue(typeof(Color), "ControlText")]
    public Color HelpForeColor { get; set; } = SystemColors.ControlText;

    [Category("Appearance")]
    [Description("Sets the color of the borders and grid lines within the grid area.")]
    [DefaultValue(typeof(Color), "InactiveBorder")]
    public Color LineColor { get; set; } = SystemColors.InactiveBorder;

    [Category("Appearance")]
    [Description("Sets the background color of the grid area.")]
    [DefaultValue(typeof(Color), "Window")]
    public Color ViewBackColor { get; set; } = SystemColors.Window;

    [Category("Appearance")]
    [Description("Sets the foreground color of the grid area.")]
    [DefaultValue(typeof(Color), "WindowText")]
    public Color ViewForeColor { get; set; } = SystemColors.WindowText;

    [Category("Appearance")]
    [Description("The background color of selected items that have focus.")]
    [DefaultValue(typeof(Color), "Highlight")]
    public Color SelectedItemWithFocusBackColor { get; set; } = SystemColors.Highlight;

    [Category("Appearance")]
    [Description("The foreground color of selected items that have focus.")]
    [DefaultValue(typeof(Color), "HighlightText")]
    public Color SelectedItemWithFocusForeColor { get; set; } = SystemColors.HighlightText;

    [Category("Appearance")]
    [Description("The background color of the component.")]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override Color BackColor
    {
        get => IsBackColorSet ? base.BackColor : SystemColors.Control;
        set => base.BackColor = value;
    }

    // --- events -----------------------------------------------------------------------------------

    [Category("Property Changed")]
    [Description("Occurs when a property value changes.")]
    public event PropertyValueChangedEventHandler? PropertyValueChanged;

    [Category("Property Changed")]
    [Description("Occurs when the SelectedObjects property has changed.")]
    public event EventHandler? SelectedObjectsChanged;

    [Category("Property Changed")]
    [Description("Occurs when the selected grid item has changed.")]
    public event SelectedGridItemChangedEventHandler? SelectedGridItemChanged;

    [Category("Property Changed")]
    [Description("Occurs when the PropertySort property on the PropertyGrid has changed.")]
    public event EventHandler? PropertySortChanged;

    protected virtual void OnPropertyValueChanged(PropertyValueChangedEventArgs e) => PropertyValueChanged?.Invoke(this, e);
    protected virtual void OnSelectedObjectsChanged(EventArgs e) => SelectedObjectsChanged?.Invoke(this, e);
    protected virtual void OnSelectedGridItemChanged(SelectedGridItemChangedEventArgs e) => SelectedGridItemChanged?.Invoke(this, e);
    protected virtual void OnPropertySortChanged(EventArgs e) => PropertySortChanged?.Invoke(this, e);

    // --- the item tree -------------------------------------------------------------------------------

    /// <summary>Re-reads the selected object's properties, as WinForms' PropertyGrid.Refresh does.</summary>
    public override void Refresh()
    {
        RefreshCommands();
        UpdateToolbarState();
        Rebuild();
        base.Refresh();
    }

    public void CollapseAllGridItems() => SetAllExpanded(false);

    public void ExpandAllGridItems() => SetAllExpanded(true);

    private bool _batchExpanding;

    private void OnExpansionChanged()
    {
        if (_batchExpanding) return;
        LayoutRows();
        Invalidate();
    }

    private void SetAllExpanded(bool expanded)
    {
        if (_root == null) return;
        _batchExpanding = true;
        try
        {
            SetExpanded(_root.GridItems, expanded, 0);
        }
        finally
        {
            _batchExpanding = false;
            OnExpansionChanged();
        }
    }

    private static void SetExpanded(GridItemCollection items, bool expanded, int depth)
    {
        // Type converters can point back to their own component.
        if (depth >= 10) return;
        foreach (GridItem item in items)
        {
            if (expanded ? !item.Expandable : !item.Expanded) continue;
            item.Expanded = expanded;
            SetExpanded(item.GridItems, expanded, depth + 1);
        }
    }

    private void Rebuild()
    {
        EndEdit(commit: true);
        ShowIndicatorTip(null, default);
        UseValueService(DesignService(typeof(IPropertyValueUIService)) as IPropertyValueUIService);
        var target = SelectedObject;
        if (target == null)
        {
            _root = null;
            _selected = null;
            LayoutRows();
            Invalidate();
            return;
        }

        bool sameTarget = ReferenceEquals(target, _root?.Value);
        string? selectedName = sameTarget ? _selected?.PropertyDescriptor?.Name : null;
        selectedName ??= SelectedTab.GetDefaultProperty(target)?.Name;
        if (!sameTarget) _scrollY = 0;
        _root = new RootItem(this, target);
        PopulateRoot(selectedName);
    }

    private void PopulateRoot(string? selectedName)
    {
        if (_root == null || SelectedObject is not { } target) return;
        var properties = SelectedTab.GetProperties(null, target, _root.Filter);
        var others = new List<PropertyDescriptorCollection>();
        for (int i = 1; i < _selectedObjects.Length; i++)
            others.Add(SelectedTab.GetProperties(null, _selectedObjects[i]!, _root.Filter));
        var visible = new List<PropertyDescriptor>();
        foreach (PropertyDescriptor property in properties)
        {
            if (others.Count > 0 && !SharedByAll(property, others)) continue;
            visible.Add(property);
        }

        bool alphabetical = _propertySort is PropertySort.Alphabetical or PropertySort.CategorizedAlphabetical;
        if (alphabetical) visible.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCulture));

        _root.Children = new GridItemCollection(Array.Empty<GridItem>());
        if (_root.Categorized)
        {
            var categories = new List<string>();
            var byCategory = new Dictionary<string, List<PropertyDescriptor>>(StringComparer.CurrentCulture);
            foreach (var property in visible)
            {
                var name = string.IsNullOrEmpty(property.Category) ? "Misc" : property.Category;
                if (!byCategory.TryGetValue(name, out var list))
                {
                    list = new List<PropertyDescriptor>();
                    byCategory[name] = list;
                    categories.Add(name);
                }
                list.Add(property);
            }
            categories.Sort(StringComparer.CurrentCulture);
            foreach (var name in categories)
            {
                var category = new CategoryItem(this, _root, name);
                foreach (var property in byCategory[name]) category.Children.Add(new PropertyItem(this, category, property, target));
                _root.Children.Add(category);
            }
        }
        else
        {
            foreach (var property in visible) _root.Children.Add(new PropertyItem(this, _root, property, target));
        }

        LayoutRows();

        GridItem? selection = null;
        foreach (var row in _rows)
        {
            if (row.Item.GridItemType != GridItemType.Property) continue;
            selection ??= row.Item;
            if (row.Item.PropertyDescriptor?.Name != selectedName) continue;
            selection = row.Item;
            break;
        }
        SelectItem(selection);
        Invalidate();
    }

    private static bool SharedByAll(PropertyDescriptor property, List<PropertyDescriptorCollection> others)
    {
        if (property.Attributes.Contains(MergablePropertyAttribute.No)) return false;
        foreach (var descriptors in others)
        {
            var match = descriptors.Find(property.Name, false);
            if (match == null || match.PropertyType != property.PropertyType ||
                match.Attributes.Contains(MergablePropertyAttribute.No)) return false;
        }
        return true;
    }

    /// <summary>Writes a value to every selected object, so a multi-selection edits them all.</summary>
    internal void SetValueOnTargets(PropertyDescriptor property, object? value)
    {
        if (_root == null || SelectedObject == null) return;
        var item = _selected is PropertyItem selected && selected.PropertyDescriptor == property ? selected :
            new PropertyItem(this, _root, property, SelectedObject);
        if (item.Write(value)) Invalidate();
    }

    // --- rows ------------------------------------------------------------------------------------------

    private readonly struct PropertyGridRow
    {
        public PropertyGridRow(GridItem item, int depth)
        {
            Item = item;
            Depth = depth;
        }

        public GridItem Item { get; }
        public int Depth { get; }
    }

    private void LayoutRows()
    {
        _rows.Clear();
        if (_root != null) AddRows(_root.GridItems, 0);

        LayoutCommands();
        var area = RowsRectangle;
        int content = _rows.Count * RowHeight;
        bool needed = content > area.Height;
        _vscroll.Minimum = 0;
        _vscroll.Maximum = Math.Max(0, content - 1);
        _vscroll.LargeChange = Math.Max(1, area.Height);
        _vscroll.SmallChange = RowHeight;
        _vscroll.Bounds = new Rectangle(Width - 1 - ScrollBarCore.Thickness, area.Top, ScrollBarCore.Thickness, Math.Max(0, area.Height));
        _vscroll.Enabled = Enabled;
        _scrollVisible = needed;
        _scrollY = Math.Clamp(_scrollY, 0, Math.Max(0, content - area.Height));
        _vscroll.Value = _scrollY;
        PositionEditor();
    }

    private bool _scrollVisible;

    private void AddRows(GridItemCollection items, int depth)
    {
        foreach (GridItem item in items)
        {
            _rows.Add(new PropertyGridRow(item, depth));
            if (item.Expanded) AddRows(item.GridItems, depth + 1);
        }
    }

    private Rectangle RowsRectangle
    {
        get
        {
            int height = Math.Max(0, Height - 2 - ToolbarHeight - _commandsHeight - (_helpVisible ? HelpHeight : 0));
            return new Rectangle(1, ToolbarHeight + 1, Math.Max(0, Width - 2), height);
        }
    }

    private int HelpHeight => PaneHeight(_helpHeightRatio, Math.Max(40, Font.Height * 3 + 10));

    private Rectangle HelpRectangle => new Rectangle(1, Math.Max(0, Height - 1 - HelpHeight), Math.Max(0, Width - 2), HelpHeight);

    /// <summary>The x of the splitter between the label and value columns.</summary>
    public int SplitterPosition
    {
        get => _splitterX > 0 ? _splitterX : Math.Max(60, Width / 2);
        set
        {
            _splitterX = Math.Clamp(value, 40, Math.Max(41, Width - 40));
            PositionEditor();
            Invalidate();
        }
    }

    private Rectangle RowBounds(int index)
    {
        var area = RowsRectangle;
        return new Rectangle(area.X, area.Y + index * RowHeight - _scrollY, area.Width - (_scrollVisible ? ScrollBarCore.Thickness : 0), RowHeight);
    }

    private Rectangle ValueBounds(int index)
    {
        var row = RowBounds(index);
        int x = SplitterPosition + 1;
        return new Rectangle(x, row.Y, Math.Max(0, row.Right - x), row.Height);
    }

    private int RowAt(Point p)
    {
        var area = RowsRectangle;
        if (!area.Contains(p)) return -1;
        int index = (p.Y - area.Y + _scrollY) / RowHeight;
        return index >= 0 && index < _rows.Count ? index : -1;
    }

    private void ScrollTo(int y)
    {
        var area = RowsRectangle;
        int max = Math.Max(0, _rows.Count * RowHeight - area.Height);
        int next = Math.Clamp(y, 0, max);
        if (next == _scrollY) return;
        _scrollY = next;
        _vscroll.Value = next;
        PositionEditor();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_toolbar == null || _vscroll == null) return;
        _toolbar.Width = Width;
        LayoutRows();
    }

    // --- selection and editing ---------------------------------------------------------------------------

    internal void SelectItem(GridItem? item)
    {
        if (ReferenceEquals(_selected, item)) return;
        EndEdit(commit: true);
        var old = _selected;
        _selected = item;
        int index = item == null ? -1 : IndexOf(item);
        if (index >= 0) EnsureRowVisible(index);
        OnSelectedGridItemChanged(new SelectedGridItemChangedEventArgs(old, item));
        Invalidate();
    }

    public void ResetSelectedProperty()
    {
        if (_selected is not PropertyItem property) return;
        object? old = property.Value;
        if (!property.Write(null, reset: true)) return;
        foreach (var item in property.GetIndicators()) item.Reset();
        OnPropertyValueChanged(new PropertyValueChangedEventArgs(property, old));
        Refresh();
    }

    private void BeginEdit(PropertyItem item, bool showEditor = false)
    {
        if (item.IsReadOnly) return;
        if (showEditor && item.EditStyle != UITypeEditorEditStyle.None)
        {
            item.EditCustom();
            return;
        }
        EndEdit(commit: true);
        _editing = item;

        var choices = item.GetChoices();
        if (choices != null)
        {
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Visible = false };
            foreach (var choice in choices) combo.Items.Add(choice);
            combo.SelectedItem = item.FormattedValue;
            combo.SelectedIndexChanged += (_, _) => CommitEditor();
            _editor = combo;
        }
        else
        {
            var box = new TextBox { BorderStyle = BorderStyle.None, Visible = false, Text = item.FormattedValue };
            box.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Return) { EndEdit(commit: true, keepInvalid: true); e.Handled = true; }
                else if (e.KeyCode == Keys.Escape) { EndEdit(commit: false); e.Handled = true; }
            };
            box.LostFocus += (_, _) => EndEdit(commit: true);
            _editor = box;
        }

        Controls.Add(_editor);
        _editor.BringToFront();
        PositionEditor();
        _editor.Visible = true;
        _editor.Focus();
        if (showEditor && _editor is ComboBox dropDown) dropDown.DroppedDown = true;
    }

    private void CommitEditor()
    {
        if (_editing == null || _editor is not ComboBox combo) return;
        ApplyEditorValue(_editing, combo.SelectedItem?.ToString());
    }

    private void PositionEditor()
    {
        if (_editor == null || _editing == null) return;
        int index = IndexOf(_editing);
        if (index < 0)
        {
            _editor.Visible = false;
            return;
        }
        var bounds = ValueBounds(index);
        _editor.Bounds = new Rectangle(bounds.X + 2, bounds.Y + 1, Math.Max(0, bounds.Width - 4), Math.Max(0, bounds.Height - 2));
    }

    private int IndexOf(GridItem item)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (ReferenceEquals(_rows[i].Item, item)) return i;
        }
        return -1;
    }

    private bool EndEdit(bool commit, bool keepInvalid = false)
    {
        if (_editing == null || _editor == null) return true;
        var item = _editing;
        var editor = _editor;
        string? text = _editor switch
        {
            TextBox box => box.Text,
            ComboBox combo => combo.SelectedItem?.ToString(),
            _ => null,
        };
        // A host can ask to validate without losing the text when a converter or setter rejects it.
        // A setter may also replace the selected object and open a different editor.
        if (commit && keepInvalid)
        {
            if (!ApplyEditorValue(item, text)) return false;
            if (_editor != editor) return true;
            commit = false;
        }
        _editor = null;
        _editing = null;
        Controls.Remove(editor);
        editor.Dispose();
        Invalidate();
        return !commit || ApplyEditorValue(item, text);
    }

    private bool ApplyEditorValue(PropertyItem item, string? text)
    {
        if (_propertySetDepth != 0 || text == item.FormattedValue) return true;
        if (!item.TryParse(text, out object? parsed)) return false;
        object? old = item.Value;
        if (item.Write(parsed, reset: false, out bool accepted))
        {
            LayoutRows();
            OnPropertyValueChanged(new PropertyValueChangedEventArgs(item, old));
        }
        return accepted;
    }

    // --- input ------------------------------------------------------------------------------------------------

    internal override bool IsOverlayPoint(Point p) => _scrollVisible && _vscroll.Bounds.Contains(p);

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) switch
    {
        Keys.Up or Keys.Down or Keys.Left or Keys.Right => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnMouseDown(MouseEventArgs me)
    {
        if (CanFocus) Focus();
        if (me.Button == MouseButtons.Left && _scrollVisible && _vscroll.Bounds.Contains(me.Location))
        {
            _vscroll.MouseDown(me.Location);
            base.OnMouseDown(me);
            return;
        }

        if (me.Button == MouseButtons.Left && Math.Abs(me.X - SplitterPosition) <= 3 && RowsRectangle.Contains(me.Location))
        {
            _draggingSplitter = true;
            Capture = true;
            base.OnMouseDown(me);
            return;
        }

        int index = RowAt(me.Location);
        if (index >= 0)
        {
            var row = _rows[index];
            SelectItem(row.Item);

            var glyph = GlyphBounds(index, row.Depth);
            if (me.Button == MouseButtons.Left && row.Item.Expandable && glyph.Contains(me.Location))
            {
                row.Item.Expanded = !row.Item.Expanded;
            }
            else if (me.Button == MouseButtons.Left && row.Item is PropertyItem property && me.X > SplitterPosition)
            {
                BeginEdit(property, EditButton(ValueBounds(index)).Contains(me.Location));
            }
        }
        base.OnMouseDown(me);
    }

    protected override void OnMouseMove(MouseEventArgs me)
    {
        if (_draggingSplitter)
        {
            SplitterPosition = me.X;
            base.OnMouseMove(me);
            return;
        }
        if (_scrollVisible) _vscroll.MouseMove(me.Location, (me.Button & MouseButtons.Left) != 0);
        ShowIndicatorTip(IndicatorAt(me.Location), me.Location);
        Cursor = Math.Abs(me.X - SplitterPosition) <= 3 && RowsRectangle.Contains(me.Location) ? Cursors.VSplit : Cursors.Default;
        base.OnMouseMove(me);
    }

    protected override void OnMouseUp(MouseEventArgs me)
    {
        if (_draggingSplitter)
        {
            _draggingSplitter = false;
            Capture = false;
        }
        if (_scrollVisible) _vscroll.MouseUp(me.Location);
        base.OnMouseUp(me);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _vscroll.MouseLeave();
        ShowIndicatorTip(null, default);
        base.OnMouseLeave(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int notches = e.Delta / 120;
        if (notches == 0) notches = Math.Sign(e.Delta);
        ScrollTo(_scrollY - notches * RowHeight * 3);
        base.OnMouseWheel(e);
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        // A double click on a label toggles an expandable row, as WinForms does.
        if (_selected is { Expandable: true } item)
        {
            item.Expanded = !item.Expanded;
        }
        base.OnDoubleClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int index = _selected != null ? IndexOf(_selected) : -1;
        switch (e.KeyCode)
        {
            case Keys.Down when e.Alt && _selected is PropertyItem dropDown:
                BeginEdit(dropDown, showEditor: true);
                e.Handled = true;
                break;
            case Keys.Up when index > 0:
                SelectRow(index - 1);
                e.Handled = true;
                break;
            case Keys.Down when index >= 0 && index + 1 < _rows.Count:
                SelectRow(index + 1);
                e.Handled = true;
                break;
            case Keys.Down when index < 0 && _rows.Count > 0:
                SelectRow(0);
                e.Handled = true;
                break;
            case Keys.Left when _selected is { Expandable: true, Expanded: true } collapse:
                collapse.Expanded = false;
                e.Handled = true;
                break;
            case Keys.Right when _selected is { Expandable: true, Expanded: false } expand:
                expand.Expanded = true;
                e.Handled = true;
                break;
            case Keys.Return or Keys.F4 when _selected is PropertyItem property:
                BeginEdit(property, showEditor: e.KeyCode == Keys.F4);
                e.Handled = true;
                break;
        }
        base.OnKeyDown(e);
    }

    private void SelectRow(int index) => SelectItem(_rows[index].Item);

    private void EnsureRowVisible(int index)
    {
        var bounds = RowBounds(index);
        var area = RowsRectangle;
        if (bounds.Top < area.Top) ScrollTo(_scrollY - (area.Top - bounds.Top));
        else if (bounds.Bottom > area.Bottom) ScrollTo(_scrollY + (bounds.Bottom - area.Bottom));
    }

    // --- painting ----------------------------------------------------------------------------------------------

    private Rectangle GlyphBounds(int index, int depth)
    {
        var row = RowBounds(index);
        int x = row.X + depth * IndentWidth + 2;
        return new Rectangle(x, row.Y + (row.Height - GlyphWidth) / 2, GlyphWidth, GlyphWidth);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(ViewBackColor);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        var area = RowsRectangle;

        var state = g.Save();
        g.IntersectClip(area);
        for (int i = 0; i < _rows.Count; i++)
        {
            var bounds = RowBounds(i);
            if (bounds.Bottom < area.Top || bounds.Top > area.Bottom) continue;
            PaintRow(g, i, _rows[i], bounds);
        }
        g.Restore(state);

        using (var border = new Pen(ViewBorderColor))
        {
            if (Width > 0 && area.Height > 0)
                g.DrawRectangle(border, 0, area.Top - 1, Width - 1, area.Height + 1);
        }
        PaintCommands(g);
        if (_helpVisible) PaintHelp(g);
        base.OnPaint(pevent);
    }

    internal override void OnPaintOverlay(Graphics g)
    {
        if (_scrollVisible) _vscroll.Paint(g);
        base.OnPaintOverlay(g);
    }

    private void DrawRowText(Graphics g, string? text, Font font, Rectangle bounds, Color color, TextFormatFlags flags)
    {
        if (!UseCompatibleTextRendering)
        {
            TextRenderer.DrawText(g, text, font, bounds, color, flags);
            return;
        }
        using var brush = new SolidBrush(color);
        using var format = new StringFormat
        {
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter
        };
        g.DrawString(text, font, brush, bounds, format);
    }

    private void PaintRow(Graphics g, int index, PropertyGridRow row, Rectangle bounds)
    {
        bool selected = ReferenceEquals(row.Item, _selected);
        int labelLeft = bounds.X + row.Depth * IndentWidth + (row.Item.GridItemType == GridItemType.Category ? 2 : IndentWidth + 2);

        if (row.Item.GridItemType == GridItemType.Category)
        {
            using (var back = new SolidBrush(CategorySplitterColor))
            {
                g.FillRectangle(back, bounds);
            }
            using var bold = new Font(Font, FontStyle.Bold);
            DrawRowText(g, row.Item.Label, bold, new Rectangle(labelLeft + GlyphWidth + 4, bounds.Y, Math.Max(0, bounds.Width - labelLeft), bounds.Height),
                CategoryForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
        else
        {
            var labelRect = new Rectangle(labelLeft, bounds.Y, Math.Max(0, SplitterPosition - labelLeft), bounds.Height);
            if (selected)
            {
                using var back = new SolidBrush(Focused ? SelectedItemWithFocusBackColor : Theme.HighlightInactive);
                g.FillRectangle(back, labelRect);
            }
            var labelColor = selected ? SelectedItemWithFocusForeColor : ViewForeColor;
            if (_valueService != null && row.Item is PropertyItem item)
            {
                var indicators = item.GetIndicators();
                for (int i = 0; i < indicators.Length && labelRect.Width >= 18; i++)
                {
                    g.DrawImage(indicators[i].Image, IndicatorBounds(SplitterPosition, bounds.Y, i));
                    labelRect.Width -= 18;
                }
            }
            DrawRowText(g, row.Item.Label, Font, labelRect, labelColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            var valueRect = ValueBounds(index);
            bool readOnly = row.Item is PropertyItem { IsReadOnly: true };
            if (!ReferenceEquals(row.Item, _editing))
            {
                if (row.Item is PropertyItem property)
                    valueRect = PaintValueEditor(g, property, valueRect, selected);
                DrawRowText(g, (row.Item as PropertyItem)?.FormattedValue ?? string.Empty, Font,
                    new Rectangle(valueRect.X + 2, valueRect.Y, Math.Max(0, valueRect.Width - 4), valueRect.Height),
                    readOnly ? DisabledItemForeColor : ViewForeColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }

        using (var line = new Pen(LineColor))
        {
            g.DrawLine(line, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
            if (row.Item.GridItemType != GridItemType.Category)
            {
                g.DrawLine(line, SplitterPosition, bounds.Top, SplitterPosition, bounds.Bottom);
            }
        }

        if (row.Item.Expandable) PaintGlyph(g, GlyphBounds(index, row.Depth), row.Item.Expanded);
    }

    private void PaintGlyph(Graphics g, Rectangle box, bool expanded)
    {
        if (CanShowVisualStyleGlyphs)
        {
            using var brush = new SolidBrush(ViewForeColor);
            if (expanded) g.FillPolygon(brush, new Point(box.Right - 1, box.Top + 1),
                new Point(box.Right - 1, box.Bottom - 1), new Point(box.Left + 1, box.Bottom - 1));
            else g.FillPolygon(brush, new Point(box.Left + 2, box.Top), new Point(box.Right - 2, box.Top + 4),
                new Point(box.Left + 2, box.Bottom - 1));
            return;
        }
        using var pen = new Pen(ViewForeColor);
        g.DrawRectangle(pen, box.X, box.Y, box.Width - 1, box.Height - 1);
        int cx = box.X + box.Width / 2;
        int cy = box.Y + box.Height / 2;
        g.DrawLine(pen, box.X + 2, cy, box.Right - 3, cy);
        if (!expanded) g.DrawLine(pen, cx, box.Y + 2, cx, box.Bottom - 3);
    }

    private void PaintHelp(Graphics g)
    {
        var help = HelpRectangle;
        using (var back = new SolidBrush(HelpBackColor))
        {
            g.FillRectangle(back, help);
        }
        using (var line = new Pen(HelpBorderColor))
        {
            if (Width > 0) g.DrawRectangle(line, 0, help.Top + 1, Width - 1, help.Height - 1);
        }

        var item = _selected;
        if (item == null) return;
        using var bold = new Font(Font, FontStyle.Bold);
        var titleRect = new Rectangle(help.X + 4, help.Y + 3, Math.Max(0, help.Width - 8), Font.Height);
        TextRenderer.DrawText(g, item.Label, bold, titleRect, HelpForeColor,
            TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        string description = (item as PropertyItem)?.Description ?? string.Empty;
        var bodyRect = new Rectangle(help.X + 4, titleRect.Bottom + 1, Math.Max(0, help.Width - 8), Math.Max(0, help.Bottom - titleRect.Bottom - 4));
        TextRenderer.DrawText(g, description, Font, bodyRect, HelpForeColor,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _valuePopup?.Dismiss();
            _valueTip?.Dispose();
            UseValueService(null);
            EndEdit(commit: false);
            ClearCommands();
            DisposeToolbar();
            _vscroll.Dispose();
        }
        base.Dispose(disposing);
    }

    public override string ToString() => base.ToString() + ", SelectedObject: " + (SelectedObject?.ToString() ?? "(none)");

    // --- item implementations --------------------------------------------------------------------------------------

    private sealed class RootItem : GridItem, PropertyGridInternal.IRootGridEntry
    {
        private readonly PropertyGrid _owner;
        private readonly object _target;

        public RootItem(PropertyGrid owner, object target)
        {
            _owner = owner;
            _target = target;
            _attributes = owner.BrowsableAttributes;
            Filter = owner._propertyFilter;
            Categorized = (owner.PropertySort & PropertySort.Categorized) != 0;
        }

        private AttributeCollection _attributes;
        internal GridItemCollection Children { get; set; } = GridItemCollection.Empty;
        internal bool Categorized { get; private set; }
        internal Attribute[] Filter { get; private set; }

        public AttributeCollection BrowsableAttributes
        {
            get => _attributes;
            set
            {
                _attributes = value ?? new AttributeCollection(BrowsableAttribute.Yes);
                Filter = new Attribute[_attributes.Count];
                _attributes.CopyTo(Filter, 0);
                RefreshRoot();
            }
        }

        public void ResetBrowsableAttributes() => BrowsableAttributes = new AttributeCollection(BrowsableAttribute.Yes);

        public void ShowCategories(bool showCategories)
        {
            if (Categorized == showCategories) return;
            Categorized = showCategories;
            RefreshRoot();
        }

        private void RefreshRoot()
        {
            if (_owner._root != this) return;
            _owner.EndEdit(commit: true);
            if (_owner._root == this) _owner.PopulateRoot(_owner._selected?.PropertyDescriptor?.Name);
        }

        public override GridItemCollection GridItems => Children;
        public override GridItemType GridItemType => GridItemType.Root;
        public override string? Label => TypeDescriptor.GetClassName(_target);
        public override GridItem? Parent => null;
        public override PropertyDescriptor? PropertyDescriptor => null;
        public override object? Value => _target;
        public override bool Select() => true;
    }

    private sealed class CategoryItem : GridItem
    {
        private readonly PropertyGrid _owner;
        private bool _expanded = true;

        public CategoryItem(PropertyGrid owner, GridItem parent, string label)
        {
            _owner = owner;
            Parent = parent;
            Label = label;
            Children = new GridItemCollection(Array.Empty<GridItem>());
        }

        internal GridItemCollection Children { get; }

        public override GridItemCollection GridItems => Children;
        public override GridItemType GridItemType => GridItemType.Category;
        public override string? Label { get; }
        public override GridItem? Parent { get; }
        public override PropertyDescriptor? PropertyDescriptor => null;
        public override object? Value => null;
        public override bool Expandable => true;

        public override bool Expanded
        {
            get => _expanded;
            set
            {
                if (_expanded == value) return;
                _expanded = value;
                _owner.OnExpansionChanged();
            }
        }

        public override bool Select()
        {
            _owner.SelectItem(this);
            return true;
        }
    }

    private sealed partial class PropertyItem : GridItem
    {
        private readonly PropertyGrid _owner;
        private readonly object _target;
        private readonly PropertyDescriptor _property;
        private GridItemCollection? _children;
        private bool _expanded;

        public PropertyItem(PropertyGrid owner, GridItem parent, PropertyDescriptor property, object target)
        {
            _owner = owner;
            Parent = parent;
            _property = property;
            _target = target;
        }

        public override GridItemCollection GridItems => _children ??= BuildChildren();
        public override GridItemType GridItemType => GridItemType.Property;
        public override string? Label => _property.DisplayName;
        public override GridItem? Parent { get; }
        public override PropertyDescriptor? PropertyDescriptor => _property;

        public string Description => _property.Description;

        /// <summary>A value with sub-properties (Size, Point, Padding) can be expanded, as in the designer.</summary>
        public override bool Expandable
        {
            get
            {
                var converter = _property.Converter;
                return converter.GetPropertiesSupported(Context) && GridItems.Count > 0;
            }
        }

        public override bool Expanded
        {
            get => _expanded;
            set
            {
                if (_expanded == value) return;
                _expanded = value;
                _owner.OnExpansionChanged();
            }
        }

        private GridItemCollection BuildChildren()
        {
            var converter = _property.Converter;
            object? value = Value;
            if (value == null || !converter.GetPropertiesSupported(Context)) return GridItemCollection.Empty;
            var properties = converter.GetProperties(Context, value, _owner._root?.Filter ?? _owner._propertyFilter);
            if (properties == null || properties.Count == 0) return GridItemCollection.Empty;

            var items = new List<GridItem>();
            foreach (PropertyDescriptor child in properties)
            {
                items.Add(new PropertyItem(_owner, this, child, _target));
            }
            return new GridItemCollection(items);
        }

        public string FormattedValue
        {
            get
            {
                object? value = Value;
                if (value == null) return string.Empty;
                try
                {
                    return _property.Converter.ConvertToString(Context, CultureInfo.CurrentCulture, value) ?? string.Empty;
                }
                catch (Exception)
                {
                    return value.ToString() ?? string.Empty;
                }
            }
        }

        /// <summary>The drop-down list for an enum or a bool, or null when the value is typed in.</summary>
        public string[]? GetChoices()
        {
            var type = Nullable.GetUnderlyingType(_property.PropertyType) ?? _property.PropertyType;
            if (type == typeof(bool)) return new[] { "False", "True" };
            if (type.IsEnum) return Enum.GetNames(type);

            var converter = _property.Converter;
            if (!converter.GetStandardValuesSupported(Context)) return null;
            var values = converter.GetStandardValues(Context);
            if (values == null) return null;
            var result = new List<string>();
            foreach (var value in values)
            {
                result.Add(converter.ConvertToString(Context, CultureInfo.CurrentCulture, value) ?? string.Empty);
            }
            return result.Count > 0 ? result.ToArray() : null;
        }

        public bool TryParse(string? text, out object? value)
        {
            value = null;
            if (IsReadOnly) return false;
            try
            {
                value = _property.Converter.ConvertFromString(Context, CultureInfo.CurrentCulture, text ?? string.Empty);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public override bool Select()
        {
            _owner.SelectItem(this);
            return true;
        }
    }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Layout")]
    [DefaultValue(false)]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool AutoScroll { get => base.AutoScroll; set => base.AutoScroll = value; }

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new ControlCollection Controls => base.Controls;

    [Category("Appearance")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    [Category("Layout")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Padding Padding { get => base.Padding; set => base.Padding = value; }

    [Category("Appearance")]
    [Localizable(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override string Text { get => base.Text; set => base.Text = value; }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? ForeColorChanged
    {
        add => base.ForeColorChanged += value;
        remove => base.ForeColorChanged -= value;
    }

    [Category("Key")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event KeyEventHandler? KeyDown
    {
        add => base.KeyDown += value;
        remove => base.KeyDown -= value;
    }

    [Category("Key")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event KeyPressEventHandler? KeyPress
    {
        add => base.KeyPress += value;
        remove => base.KeyPress -= value;
    }

    [Category("Key")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event KeyEventHandler? KeyUp
    {
        add => base.KeyUp += value;
        remove => base.KeyUp -= value;
    }

    [Category("Mouse")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event MouseEventHandler? MouseDown
    {
        add => base.MouseDown += value;
        remove => base.MouseDown -= value;
    }

    [Category("Mouse")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? MouseEnter
    {
        add => base.MouseEnter += value;
        remove => base.MouseEnter -= value;
    }

    [Category("Mouse")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? MouseLeave
    {
        add => base.MouseLeave += value;
        remove => base.MouseLeave -= value;
    }

    [Category("Mouse")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event MouseEventHandler? MouseMove
    {
        add => base.MouseMove += value;
        remove => base.MouseMove -= value;
    }

    [Category("Mouse")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event MouseEventHandler? MouseUp
    {
        add => base.MouseUp += value;
        remove => base.MouseUp -= value;
    }

    [Category("Layout")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? PaddingChanged
    {
        add => base.PaddingChanged += value;
        remove => base.PaddingChanged -= value;
    }

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? TextChanged
    {
        add => base.TextChanged += value;
        remove => base.TextChanged -= value;
    }
}
