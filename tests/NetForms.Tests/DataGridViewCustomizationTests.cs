using System.ComponentModel;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class DataGridViewCustomizationTests
{
    private sealed class CustomRows(DataGridView owner) : DataGridViewRowCollection(owner);
    private sealed class CustomColumns(DataGridView owner) : DataGridViewColumnCollection(owner);
    private sealed class CustomCells(DataGridViewRow owner) : DataGridViewCellCollection(owner);

    private sealed class Grid : DataGridView
    {
        protected override DataGridViewColumnCollection CreateColumnsInstance() => new CustomColumns(this);
        protected override DataGridViewRowCollection CreateRowsInstance() => new CustomRows(this);
    }

    private sealed class Row : DataGridViewRow
    {
        protected override DataGridViewCellCollection CreateCellsInstance() => new CustomCells(this);
    }

    private sealed class Header : DataGridViewRowHeaderCell { }

    [Fact]
    public void HeaderSelectionAndIndividuallySelectedCellsHaveDifferentStatesAndEvents()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { ColumnCount = 2, AllowUserToAddRows = false, RowCount = 3 };
        grid.CreateControl();
        grid.ClearSelection();
        var changes = new List<string>();
        grid.CellStateChanged += (_, e) =>
        {
            if (e.StateChanged == DataGridViewElementStates.Selected) changes.Add($"c{e.Cell.ColumnIndex}={e.Cell.Selected}");
        };
        grid.RowStateChanged += (_, e) =>
        {
            if (e.StateChanged == DataGridViewElementStates.Selected) changes.Add($"r{e.Row.Index}={e.Row.Selected}");
        };
        grid.SelectionChanged += (_, _) => changes.Add("selection");
        grid[0, 0].Selected = true;
        grid[1, 0].Selected = true;
        Assert.Empty(grid.SelectedRows);
        Assert.Same(grid[1, 0], grid.SelectedCells[0]);
        grid.Rows[0].Selected = true;
        Assert.False(grid[0, 0].State.HasFlag(DataGridViewElementStates.Selected));
        Assert.True(grid[0, 0].InheritedState.HasFlag(DataGridViewElementStates.Selected));
        Assert.True(grid.Rows[0].State.HasFlag(DataGridViewElementStates.Selected));
        grid[0, 0].Selected = false;
        Assert.Same(grid[1, 0], Assert.Single(grid.SelectedCells));
        Assert.Equal(new[]
        {
            "c0=True", "selection", "c1=True", "selection", "c1=False", "c0=False", "r0=True",
            "selection", "r0=False", "c1=True", "selection",
        }, changes);
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid[1, 1].Selected = true;
        grid.SelectAll();
        Assert.Equal(new[] { 2, 0, 1 }, grid.SelectedRows.Select(r => r.Index));
        Assert.Equal(6, grid.GetCellCount(DataGridViewElementStates.Selected));
        grid.Rows.Insert(0, 1);
        Assert.Equal(new[] { 3, 1, 2 }, grid.SelectedRows.Select(r => r.Index));
    }

    [Fact]
    public void CellCollectionReportsAtomicRangeChangesAndGuardsTheShapeOfAttachedRows()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { ColumnCount = 2, AllowUserToAddRows = false };
        var row = new DataGridViewRow();
        var log = new List<CollectionChangeAction>();
        row.Cells.CollectionChanged += (_, e) => log.Add(e.Action);
        var original = new DataGridViewTextBoxCell();
        Assert.Throws<InvalidOperationException>(() => row.Cells.AddRange(original, original));
        Assert.Empty(row.Cells);
        row.Cells.AddRange(original, new DataGridViewTextBoxCell());
        grid.Rows.Add(row);
        grid.CreateControl();
        Assert.Same(original, grid.CurrentCell);
        Assert.Throws<InvalidOperationException>(() => row.Cells.Clear());
        Assert.Throws<InvalidOperationException>(() => row.Cells.Add(new DataGridViewButtonCell()));
        Assert.Throws<InvalidOperationException>(() => row.Cells[1] = original);
        var replacement = new DataGridViewTextBoxCell();
        row.Cells[0] = replacement;
        Assert.Same(replacement, grid.CurrentCell);
        Assert.Null(original.OwningRow);
        grid.Columns.Add("C", "C");
        grid.Columns.Remove("C");
        Assert.Equal(new[] { CollectionChangeAction.Refresh, CollectionChangeAction.Add, CollectionChangeAction.Remove }, log);
        var snapshot = grid.SelectedCells;
        var array = new DataGridViewCell[snapshot.Count];
        snapshot.CopyTo(array, 0);
        Assert.Contains(replacement, array);
        Assert.Throws<NotSupportedException>(() => snapshot.Clear());
    }

    [Fact]
    public void ColumnSettingsReachOldAndNewCellsAndComboEditor()
    {
        TestPlatform.Install();
        using var form = new Form();
        var grid = new DataGridView { Dock = DockStyle.Fill, AllowUserToAddRows = false };
        var combo = new DataGridViewComboBoxColumn();
        combo.Items.AddRange("Z", "C");
        var link = new DataGridViewLinkColumn();
        var button = new DataGridViewButtonColumn();
        var check = new DataGridViewCheckBoxColumn();
        grid.Columns.AddRange(combo, link, button, check);
        grid.Rows.Add("C", "A", "B", "unknown");
        combo.Sorted = true;
        combo.AutoComplete = false;
        combo.DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing;
        combo.DropDownWidth = 212;
        combo.FlatStyle = FlatStyle.Popup;
        var cell = (DataGridViewComboBoxCell)grid[0, 0];
        cell.Items.Clear();
        Assert.Equal(0, combo.Items.Add("A"));
        Assert.Equal(new[] { "A", "C", "Z" }, cell.Items.Cast<string>());
        link.Text = "Open";
        link.UseColumnTextForLinkValue = true;
        link.TrackVisitedState = false;
        link.ActiveLinkColor = Color.Orange;
        button.FlatStyle = FlatStyle.Flat;
        button.Text = "Button";
        button.UseColumnTextForButtonValue = true;
        check.ThreeState = true;
        check.IndeterminateValue = "unknown";
        grid.Rows.Add("Z", "A", "B", "unknown");
        form.Controls.Add(grid);
        form.Show();
        for (int r = 0; r < 2; r++)
        {
            Assert.Equal(DataGridViewComboBoxDisplayStyle.Nothing, ((DataGridViewComboBoxCell)grid[0, r]).DisplayStyle);
            Assert.Equal("Open", grid[1, r].Value);
            Assert.Equal(Color.Orange, ((DataGridViewLinkCell)grid[1, r]).ActiveLinkColor);
            Assert.False(((DataGridViewLinkCell)grid[1, r]).TrackVisitedState);
            Assert.Equal("Button", grid[2, r].Value);
            Assert.Equal(FlatStyle.Flat, ((DataGridViewButtonCell)grid[2, r]).FlatStyle);
            Assert.Equal(CheckState.Indeterminate, grid[3, r].FormattedValue);
        }
        grid.CurrentCell = cell;
        Assert.True(grid.BeginEdit(true));
        var editor = Assert.IsType<DataGridViewComboBoxEditingControl>(grid.EditingControl);
        Assert.Equal(212, editor.DropDownWidth);
        Assert.Equal(FlatStyle.Popup, editor.FlatStyle);
        Assert.Equal(AutoCompleteMode.None, editor.AutoCompleteMode);
        Assert.Equal("C", editor.Text);
        Assert.True(grid.EndEdit());
        Assert.Throws<ArgumentOutOfRangeException>(() => combo.MaxDropDownItems = 101);
        Assert.Throws<ArgumentOutOfRangeException>(() => combo.DropDownWidth = 0);
    }

    [Fact]
    public void ImageColumnFallbackAndLayoutApplyToExistingCells()
    {
        TestPlatform.Install();
        using var image = new Bitmap(4, 4);
        using var grid = new DataGridView { AllowUserToAddRows = false };
        var column = new DataGridViewImageColumn { Image = image };
        grid.Columns.Add(column);
        grid.Rows.Add(1);
        grid.Rows[0].Height = 25;
        var cell = Assert.IsType<DataGridViewImageCell>(grid[0, 0]);
        Assert.Same(image, cell.Value);
        Assert.Same(image, cell.FormattedValue);
        Assert.Equal(new Rectangle(47, 10, 4, 4), cell.ContentBounds);
        column.ImageLayout = DataGridViewImageCellLayout.Zoom;
        Assert.Equal(new Rectangle(37, 0, 24, 24), cell.ContentBounds);
        column.ImageLayout = DataGridViewImageCellLayout.Stretch;
        cell.ImageLayout = DataGridViewImageCellLayout.NotSet;
        Assert.Equal(new Rectangle(0, 0, 99, 24), cell.ContentBounds);
        column.ValuesAreIcons = true;
        Assert.Equal(typeof(Icon), cell.ValueType);
        Assert.Null(cell.Value);
    }

    [Fact]
    public void CollectionFactoriesAndLazyHeaderCreationRespectDerivedTypes()
    {
        TestPlatform.Install();
        using var grid = new Grid { AllowUserToAddRows = false, ColumnCount = 1 };
        Assert.IsType<CustomColumns>(grid.Columns);
        Assert.IsType<CustomRows>(grid.Rows);
        var row = new Row();
        var property = TypeDescriptor.GetProperties(row)[nameof(row.DefaultHeaderCellType)]!;
        Assert.False(property.ShouldSerializeValue(row));
        row.DefaultHeaderCellType = typeof(Header);
        Assert.True(property.ShouldSerializeValue(row));
        Assert.IsType<CustomCells>(row.Cells);
        Assert.IsType<Header>(row.HeaderCell);
        grid.Rows.Add(row);
        Assert.Equal(new Size(grid.RowHeadersWidth, row.Height), row.HeaderCell.Size);
        Assert.Same(grid, row.HeaderCell.DataGridView);
        var copy = Assert.IsType<Row>(row.Clone());
        Assert.IsType<Header>(copy.HeaderCell);
        Assert.NotSame(row.HeaderCell, copy.HeaderCell);
        Assert.Same(copy, copy.HeaderCell.OwningRow);
        Assert.Throws<ArgumentException>(() => row.DefaultHeaderCellType = typeof(object));
    }

    [Fact]
    public void TypedCellsKeepTheirOverridesWhenTheColumnTypeChanges()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { AllowUserToAddRows = false, ColumnCount = 1, RowCount = 2 };
        Assert.Equal(typeof(object), grid[0, 0].ValueType);
        grid[0, 0].ValueType = typeof(int);
        grid.Columns[0].ValueType = typeof(string);
        Assert.Equal(typeof(int), grid[0, 0].ValueType);
        Assert.Equal(typeof(string), grid[0, 1].ValueType);
        var copy = (DataGridViewCell)grid[0, 0].Clone();
        Assert.Equal(typeof(int), copy.ValueType);
        Assert.Equal(new Size(-1, -1), copy.Size);
    }

    [Fact]
    public void CellMeasurementUsesWordWrappingAndValidatesFlagsAndConstraints()
    {
        TestPlatform.Install();
        using var bmp = new Bitmap(320, 100);
        using var g = Graphics.FromImage(bmp);
        const string text = "The quick brown fox jumps";
        const TextFormatFlags flags = TextFormatFlags.WordBreak;
        var font = Control.DefaultFont;
        var size = DataGridViewCell.MeasureTextSize(g, text, font, flags);
        Assert.Equal(TextRenderer.MeasureText(g, text, font), size);
        var preferred = DataGridViewCell.MeasureTextPreferredSize(g, text, font, 2f, flags);
        Assert.True(preferred.Width < size.Width && preferred.Height > size.Height);
        Assert.True(DataGridViewCell.MeasureTextWidth(g, text, font, preferred.Height, flags) < size.Width);
        int height = DataGridViewCell.MeasureTextHeight(g, text, font, 15, TextFormatFlags.SingleLine, out bool truncated);
        Assert.Equal(size.Height, height);
        Assert.True(truncated);
        Assert.Throws<ArgumentOutOfRangeException>(() => DataGridViewCell.MeasureTextWidth(g, text, font, 0, flags));
        Assert.Throws<InvalidEnumArgumentException>(() => DataGridViewCell.MeasureTextSize(g, text, font, TextFormatFlags.NoPadding));
    }

    [Fact]
    public void AccessibilityUsesDisplayOrderAndRoutesActivationThroughCellEvents()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { Size = new Size(420, 190), AllowUserToAddRows = false };
        grid.Columns.Add("Name", "Name");
        grid.Columns.Add("Hidden", "Hidden");
        grid.Columns.Add(new DataGridViewButtonColumn { HeaderText = "Open" });
        grid.Rows.Add("A", "B", "Go");
        grid.Rows.Add("C", "D", "Go");
        grid.Rows.Add("E", "F", "Go");
        grid.Columns[1].Visible = false;
        grid.Columns[2].DisplayIndex = 0;
        grid.Rows[1].Visible = false;
        grid.CreateControl();
        var table = grid.AccessibilityObject;
        Assert.Equal(AccessibleRole.Table, table.Role);
        Assert.Equal(3, table.GetChildCount());
        Assert.Equal("Open", table.GetChild(0)!.GetChild(1)!.Name);
        var row = table.GetChild(1)!;
        Assert.Same(grid.Rows[0].AccessibilityObject, row);
        Assert.Equal(3, row.GetChildCount());
        Assert.Equal(AccessibleRole.RowHeader, row.GetChild(0)!.Role);
        var button = row.GetChild(1)!;
        Assert.Equal(AccessibleRole.Cell, button.Role);
        Assert.Equal("Go", button.Value);
        Assert.Same(row, button.Parent);
        Assert.Same(grid[2, 2].AccessibilityObject, button.Navigate(AccessibleNavigation.Down));
        Assert.Same(grid.Columns[2].HeaderCell.AccessibilityObject, button.Navigate(AccessibleNavigation.Up));
        Assert.Same(button, table.HitTest(button.Bounds.Left + 4, button.Bounds.Top + 4));
        int clicks = 0;
        grid.CellContentClick += (_, e) => { if (e.ColumnIndex == 2 && e.RowIndex == 0) clicks++; };
        button.DoDefaultAction();
        Assert.Equal(1, clicks);
        Assert.Same(button, table.GetFocused());
        Assert.Same(button, table.GetSelected());
    }

    private sealed class KeyCell : DataGridViewTextBoxCell
    {
        public List<Keys> Seen { get; } = new();
        protected override void OnKeyDown(KeyEventArgs e, int rowIndex)
        {
            Seen.Add(e.KeyCode);
            if (e.KeyCode == Keys.Down) e.Handled = true;
        }
    }

    [Fact]
    public void CurrentCellCanConsumeNavigationAndF3SortsTheCurrentColumn()
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        var grid = new DataGridView { Dock = DockStyle.Fill, ColumnCount = 1, AllowUserToAddRows = false };
        grid.Rows.Add("B");
        grid.Rows.Add("A");
        grid.Columns[0].SortMode = DataGridViewColumnSortMode.Automatic;
        var cell = new KeyCell { Value = "B" };
        grid[0, 0] = cell;
        form.Controls.Add(grid);
        form.Show();
        grid.Focus();
        var window = platform.Windows.Last();
        window.Host.KeyDown((int)Keys.Down, InputModifiers.None);
        window.Host.KeyUp((int)Keys.Down, InputModifiers.None);
        Assert.Same(cell, grid.CurrentCell);
        Assert.Contains(Keys.Down, cell.Seen);
        window.Host.KeyDown((int)Keys.F3, InputModifiers.None);
        window.Host.KeyUp((int)Keys.F3, InputModifiers.None);
        Assert.Equal(SortOrder.Ascending, grid.SortOrder);
        Assert.Equal("A", grid[0, 0].Value);
    }
}
