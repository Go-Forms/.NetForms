using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class DataGridViewCompatibilityTests
{
    private static Point Center(Rectangle rectangle) => new(rectangle.Left + rectangle.Width / 2, rectangle.Top + rectangle.Height / 2);

    [Fact]
    public void BuiltInColumnDefaultsAreOmittedUntilAPropertyChanges()
    {
        TestPlatform.Install();
        using var check = new DataGridViewCheckBoxColumn();
        using var button = new DataGridViewButtonColumn();
        using var image = new DataGridViewImageColumn();
        foreach (var column in new DataGridViewColumn[] { check, button, image })
        {
            Assert.True(column.HasDefaultCellStyle);
            Assert.Equal(DataGridViewContentAlignment.MiddleCenter, column.DefaultCellStyle.Alignment);
            Assert.False(column.ShouldSerializeDefaultCellStyle());
        }
        Assert.Equal(false, check.DefaultCellStyle.NullValue);
        check.ThreeState = true;
        Assert.Equal(CheckState.Indeterminate, check.DefaultCellStyle.NullValue);
        Assert.False(check.ShouldSerializeDefaultCellStyle());
        check.DefaultCellStyle.NullValue = "unknown";
        check.ThreeState = false;
        Assert.Equal("unknown", check.DefaultCellStyle.NullValue);
        Assert.True(check.ShouldSerializeDefaultCellStyle());
        Assert.IsType<Bitmap>(image.DefaultCellStyle.NullValue);
        image.ValuesAreIcons = true;
        Assert.Equal(new Size(16, 16), Assert.IsType<Icon>(image.DefaultCellStyle.NullValue).Size);
        Assert.False(image.ShouldSerializeDefaultCellStyle());
        button.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        Assert.True(button.ShouldSerializeDefaultCellStyle());
    }

    [Fact]
    public void InvalidCheckAndImageValuesReportErrorsWithoutCrashingPaint()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { AllowUserToAddRows = false, Size = new Size(360, 140) };
        grid.Columns.AddRange(new DataGridViewCheckBoxColumn(true), new DataGridViewImageColumn());
        grid.Rows.Add(2, null);
        grid.CreateControl();
        var errors = new List<int>();
        grid.DataError += (_, e) =>
        {
            Assert.IsType<FormatException>(e.Exception);
            errors.Add(e.ColumnIndex);
            e.ThrowException = false;
        };
        Assert.Equal(CheckState.Indeterminate, grid[0, 0].FormattedValue);
        var fallback = Assert.IsType<Bitmap>(grid[1, 0].FormattedValue);
        Assert.Empty(errors);
        grid[0, 0].Value = "invalid";
        grid[1, 0].Value = false;
        Assert.Equal("invalid", grid[0, 0].FormattedValue);
        Assert.Same(fallback, grid[1, 0].FormattedValue);
        Assert.Equal(new[] { 0, 1 }, errors);
        using var canvas = new Bitmap(grid.Width, grid.Height);
        grid.DrawToBitmap(canvas, grid.ClientRectangle);
    }

    [Fact]
    public void ColumnOrderChangesGeometryAndInputWithoutReorderingValues()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(480, 210) };
        var grid = new DataGridView { Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToOrderColumns = true };
        foreach (var name in new[] { "A", "B", "C" }) grid.Columns.Add(name, name);
        grid.Rows.Add("first", "second", "third");
        var changes = new List<string>();
        grid.ColumnDisplayIndexChanged += (_, e) => changes.Add(e.Column.Name);
        grid.Columns[0].DisplayIndex = 2;
        Assert.Equal(new[] { "A", "B", "C" }, changes);
        Assert.Equal(new[] { 2, 0, 1 }, grid.Columns.Select(c => c.DisplayIndex));
        Assert.Equal(0, grid.Columns[0].Index);
        Assert.Equal("first", grid[0, 0].Value);
        Assert.Same(grid.Columns[1], grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.Columns[1].DisplayIndex = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.Columns[1].DisplayIndex = 3);
        form.Controls.Add(grid);
        form.Show();
        var window = platform.Windows.Last();
        var b = grid.GetCellDisplayRectangle(1, 0, false);
        var c = grid.GetCellDisplayRectangle(2, 0, false);
        Assert.Equal(b.Right, c.Left);
        DataGridView.HitTestInfo hit = grid.HitTest(b.Left + 5, b.Top + 5);
        Assert.Equal((1, 0, b.Left, b.Top), (hit.ColumnIndex, hit.RowIndex, hit.ColumnX, hit.RowY));
        Assert.Equal(hit, grid.HitTest(b.Left + 6, b.Top + 7));
        Assert.Same(DataGridView.HitTestInfo.Nowhere, grid.HitTest(-3, -4));
        // A second click on the current cell starts editing, where arrows move the caret.
        window.Click(Center(c));
        window.Click(Center(b));
        Assert.Equal("second", grid.CurrentCell?.Value);
        window.Host.KeyDown((int)Keys.Right, InputModifiers.None);
        window.Host.KeyUp((int)Keys.Right, InputModifiers.None);
        Assert.Equal("third", grid.CurrentCell?.Value);
        var from = Center(grid.GetCellDisplayRectangle(2, -1, false));
        var to = Center(grid.GetCellDisplayRectangle(1, -1, false));
        window.Host.MouseDown(MouseButton.Left, from, 1, InputModifiers.None);
        window.Host.MouseMove(to, MouseButton.Left, InputModifiers.None);
        window.Host.MouseUp(MouseButton.Left, to, InputModifiers.None);
        Assert.Equal(0, grid.Columns[2].DisplayIndex);
        Assert.Equal("third", grid[2, 0].Value);
    }

    [Fact]
    public void InsertingAndRemovingAMiddleColumnKeepsSelectionAndCellIdentity()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { AllowUserToAddRows = false, ColumnCount = 3 };
        grid.Rows.Add("one", "two", "three");
        var middle = grid[1, 0];
        var last = grid[2, 0];
        last.Selected = true;
        grid.Columns[2].DisplayIndex = 0;
        grid.Columns.Insert(1, new DataGridViewTextBoxColumn { Name = "new" });
        Assert.Same(last, grid[3, 0]);
        Assert.Same(middle, grid[2, 0]);
        Assert.True(last.Selected);
        Assert.Null(grid[1, 0].Value);
        grid.Columns.RemoveAt(2);
        Assert.Same(last, grid[2, 0]);
        Assert.Single(grid.SelectedCells);
        Assert.True(last.Selected);
        Assert.Null(middle.OwningRow);
        Assert.Null(middle.OwningColumn);
        Assert.Null(middle.DataGridView);
        Assert.Equal("three", grid[2, 0].Value);
        Assert.Equal(new[] { 2, 1, 0 }, grid.Columns.Select(column => column.DisplayIndex));
    }

    [Fact]
    public void RowsIncludeTheNewRecordAndBatchNotificationsUseTheInsertionPoint()
    {
        TestPlatform.Install();
        using var grid = new DataGridView();
        Assert.Throws<InvalidOperationException>(() => grid.Rows.Add());
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.RowCount = 0);
        grid.ColumnCount = 2;
        var added = new List<(int, int)>();
        grid.RowsAdded += (_, e) => added.Add((e.RowIndex, e.RowCount));
        Assert.Equal(2, grid.Rows.Add(3));
        Assert.Equal(new[] { (0, 3) }, added);
        Assert.Equal(3, grid.NewRowIndex);
        Assert.False(grid.Rows[0].SetValues("A", "B", "C"));
        Assert.Equal("B", grid[1, 0].Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.Rows.Add(0));
        Assert.Equal(4, grid.Rows.AddCopies(0, 2));
        Assert.Null(grid[1, 4].Value);
        var newRow = grid.Rows[grid.NewRowIndex];
        grid.RowCount = 2;
        Assert.Same(newRow, grid.Rows[1]);
        Assert.Equal(1, grid.NewRowIndex);
        grid.AllowUserToAddRows = false;
        grid.RowCount = 0;
        Assert.Empty(grid.Rows);
        var row = new DataGridViewRow();
        row.CreateCells(grid, "alpha", "beta");
        grid.Rows.Add(row);
        Assert.Same(grid.Columns[1], row.Cells[1].OwningColumn);
        Assert.Equal("beta", grid[1, 0].Value);
        grid.Rows.Remove(row);
        Assert.Equal(-1, row.Index);
        Assert.Null(row.Cells[0].DataGridView);
    }

    [Fact]
    public void ReplacingHeadersDetachesTheOldHeaderAndRetainsNewValue()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { ColumnCount = 1, RowCount = 2 };
        var column = grid.Columns[0];
        var old = column.HeaderCell;
        var header = new DataGridViewColumnHeaderCell { Value = "replacement" };
        int changes = 0;
        grid.ColumnHeaderCellChanged += (_, e) => { Assert.Same(column, e.Column); changes++; };
        column.HeaderCell = header;
        Assert.Same(grid, header.DataGridView);
        Assert.Same(column, header.OwningColumn);
        Assert.Equal("replacement", column.HeaderText);
        Assert.Null(old.DataGridView);
        Assert.Null(old.OwningColumn);
        column.HeaderText = "changed";
        Assert.Equal("changed", header.Value);
        Assert.Equal(1, changes);
        var rowHeader = new DataGridViewRowHeaderCell { Value = "row" };
        grid.Rows[0].HeaderCell = rowHeader;
        Assert.Same(grid.Rows[0], rowHeader.OwningRow);
        Assert.Same(grid, rowHeader.DataGridView);
        Assert.Equal("row", rowHeader.Value);
        grid.TopLeftHeaderCell = new DataGridViewHeaderCell { Value = "top" };
        Assert.Same(grid, grid.TopLeftHeaderCell.DataGridView);
        using IDisposable cell = new DataGridViewTextBoxCell();
    }

    [Fact]
    public void ClipboardKeepsDisplayOrderHolesHeadersAndUtf8Offsets()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { AllowUserToAddRows = false, SelectionMode = DataGridViewSelectionMode.CellSelect };
        grid.Columns.Add("a", "Первый");
        grid.Columns.Add("b", "Второй");
        grid.Columns.Add("c", "Третий");
        grid.Rows.Add("A", "B", "x &\t2");
        grid.Rows.Add("D", "a,b", "F");
        grid.Rows[0].HeaderCell.Value = "r1";
        grid.Rows[1].HeaderCell.Value = "r2";
        grid.TopLeftHeaderCell.Value = "№";
        grid.Columns[2].DisplayIndex = 0;
        grid.CreateControl();
        grid.ClearSelection();
        Assert.Null(grid.GetClipboardContent());
        grid[2, 0].Selected = true;
        grid[1, 1].Selected = true;
        Assert.Equal(2, grid.GetCellCount(DataGridViewElementStates.Selected));
        var plain = grid.GetClipboardContent()!;
        Assert.Equal("x & 2\t\t\r\n\t\ta,b", plain.GetData(DataFormats.UnicodeText));
        Assert.Equal("x &\t2,,\r\n,,\"a,b\"", plain.GetData(DataFormats.CommaSeparatedValue));
        grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
        var headers = grid.GetClipboardContent()!;
        Assert.Equal("№\tТретий\tПервый\tВторой\r\nr1\tx & 2\t\t\r\nr2\t\t\ta,b", headers.GetData(DataFormats.Text));
        var stream = Assert.IsType<MemoryStream>(headers.GetData(DataFormats.Html));
        var bytes = stream.ToArray();
        var html = System.Text.Encoding.UTF8.GetString(bytes);
        int Offset(string field) => int.Parse(html.Split(field + ":")[1].Split("\r\n")[0]);
        var fragment = System.Text.Encoding.UTF8.GetString(bytes[Offset("StartFragment")..Offset("EndFragment")]);
        Assert.StartsWith("<TABLE><THEAD>", fragment);
        Assert.Contains("x &amp;\t2", fragment);
        Assert.EndsWith("</TABLE>", fragment);
        Assert.Equal(bytes.Length, Offset("EndHTML"));
        grid.Columns[0].Visible = false;
        grid[1, 0].Selected = grid[2, 1].Selected = true;
        Assert.True(grid.AreAllCellsSelected(false));
        Assert.False(grid.AreAllCellsSelected(true));
        grid.SelectAll();
        Assert.True(grid.AreAllCellsSelected(true));
        Assert.Empty(grid.SelectedRows);
        grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
        Assert.Throws<NotSupportedException>(() => grid.GetClipboardContent());
    }

    [Fact]
    public void AutoSizeUsesFormattedContentHeaderVisibilityAndWrappedText()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { ColumnCount = 2, RowCount = 3, Width = 400 };
        grid.Columns[0].HeaderText = "Long column title";
        grid[0, 0].Value = "a";
        grid[1, 0].Value = "test";
        grid.CreateControl();
        grid.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.AllCellsExceptHeader);
        var shortWidth = grid.Columns[0].Width;
        grid.AutoResizeColumn(0);
        Assert.True(grid.Columns[0].Width > shortWidth);
        Assert.Equal(grid.Columns[0].GetPreferredWidth(DataGridViewAutoSizeColumnMode.AllCells, true), grid.Columns[0].Width);
        grid[1, 0].Value = "Several words that will need more than one line.";
        grid.Columns[1].Width = 72;
        grid[1, 0].Style.WrapMode = DataGridViewTriState.True;
        grid.AutoResizeRows();
        Assert.True(grid.Rows[0].Height > grid.Rows[1].Height);
        Assert.Equal(grid.Rows[0].GetPreferredHeight(0, DataGridViewAutoSizeRowMode.AllCells, true), grid.Rows[0].Height);
        grid.Rows[0].HeaderCell.Value = "number one";
        grid.AutoResizeRowHeadersWidth(DataGridViewRowHeadersWidthSizeMode.AutoSizeToAllHeaders);
        Assert.True(grid.RowHeadersWidth > 41);
        int width = grid.RowHeadersWidth;
        grid.RowHeadersVisible = false;
        Assert.Equal(width, grid.RowHeadersWidth);
        Assert.Equal(1, grid.GetCellDisplayRectangle(0, 0, false).Left);
        Assert.Throws<InvalidOperationException>(() => grid.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllHeaders));
        Assert.Throws<ArgumentException>(() => grid.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.Fill));
    }

    [Fact]
    public void DisplayedCellSizingAndPaintingRequestOnlyVisibleVirtualRows()
    {
        TestPlatform.Install();
        using var grid = new DataGridView
        {
            Size = new Size(240, 150), VirtualMode = true, AllowUserToAddRows = false,
            ColumnCount = 1, RowCount = 1200
        };
        var requested = new HashSet<int>();
        grid.CellValueNeeded += (_, e) =>
        {
            requested.Add(e.RowIndex);
            e.Value = e.RowIndex == 1100 ? "this text is very long" : e.RowIndex.ToString();
        };
        grid.CreateControl();
        Assert.Equal("501", grid[0, 501].Value);
        grid.FirstDisplayedScrollingRowIndex = 900;
        requested.Clear();
        grid.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.DisplayedCells);
        using var bitmap = new Bitmap(grid.Width, grid.Height);
        grid.DrawToBitmap(bitmap, grid.ClientRectangle);
        Assert.Equal(grid.DisplayedRowCount(true), requested.Count);
        Assert.All(requested, index => Assert.InRange(index, 900, 905));
        var visibleWidth = grid.Columns[0].Width;
        grid.AutoResizeColumns();
        Assert.Contains(1100, requested);
        Assert.True(grid.Columns[0].Width > visibleWidth);
        Assert.Throws<InvalidOperationException>(() => grid.Rows.Add("value"));
    }

    [Fact]
    public void ViewportAccountsForFrozenHiddenAndPartialBands()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { Size = new Size(320, 165), ColumnCount = 6, RowCount = 30 };
        Assert.Equal(-1, grid.FirstDisplayedScrollingRowIndex);
        grid.Columns[1].Frozen = true;
        grid.Rows[1].Frozen = true;
        Assert.True(grid.Columns[0].Frozen);
        Assert.True(grid.Rows[0].Frozen);
        Assert.Throws<InvalidOperationException>(() => grid.Columns[0].DisplayIndex = 4);
        grid.Columns[1].Frozen = false;
        grid.Rows[1].Frozen = false;
        grid.Columns[2].Visible = false;
        grid.Rows[3].Visible = false;
        grid.CreateControl();
        var frozen = grid.GetCellDisplayRectangle(0, 0, false);
        Assert.Same(grid[0, 0], grid.FirstDisplayedCell);
        Assert.Equal(1, grid.FirstDisplayedScrollingRowIndex);
        Assert.Throws<InvalidOperationException>(() => grid.FirstDisplayedScrollingRowIndex = 0);
        Assert.Throws<InvalidOperationException>(() => grid.FirstDisplayedScrollingColumnIndex = 2);
        var scrolls = new List<ScrollEventArgs>();
        grid.Scroll += (_, e) => scrolls.Add(e);
        grid.FirstDisplayedScrollingRowIndex = 6;
        grid.HorizontalScrollingOffset = 120;
        Assert.Equal(6, grid.FirstDisplayedScrollingRowIndex);
        Assert.Equal(3, grid.FirstDisplayedScrollingColumnIndex);
        Assert.Equal(20, grid.FirstDisplayedScrollingColumnHiddenWidth);
        Assert.Equal(frozen, grid.GetCellDisplayRectangle(0, 0, false));
        Assert.Equal(Rectangle.Empty, grid.GetCellDisplayRectangle(1, 2, true));
        var cell = grid.GetCellDisplayRectangle(3, 6, true);
        Assert.Equal((frozen.Right, frozen.Bottom), (cell.Left, cell.Top));
        Assert.Equal(80, cell.Width);
        Assert.Equal(3, grid.HitTest(cell.Left, cell.Top).ColumnIndex);
        Assert.Equal(6, grid.HitTest(cell.Left, cell.Top).RowIndex);
        Assert.Equal(2, scrolls.Count);
        Assert.Equal(ScrollOrientation.VerticalScroll, scrolls[0].ScrollOrientation);
        Assert.Equal(6, scrolls[0].NewValue);
        Assert.Equal(ScrollOrientation.HorizontalScroll, scrolls[1].ScrollOrientation);
        Assert.True(grid.DisplayedColumnCount(true) > grid.DisplayedColumnCount(false));
        Assert.Equal(29, grid.Rows.GetRowCount(DataGridViewElementStates.Visible));
        Assert.Equal(4, grid.Rows.GetNextRow(2, DataGridViewElementStates.Visible));
    }
}
