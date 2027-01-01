using System.Collections;
using Xunit;

namespace NetForms.Tests;

public class DataGridViewSharingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RowsAreSharedUntilTheIndexerOrEnumeratorNeedsAConcreteRow(bool virtualMode)
    {
        TestPlatform.Install();
        using var grid = new DataGridView { VirtualMode = virtualMode, AllowUserToAddRows = false, ColumnCount = 2 };
        var rows = grid.Rows;
        var unshared = new List<int>();
        grid.RowUnshared += (_, e) => unshared.Add(e.Row.Index);
        grid.RowCount = 4;
        var template = rows.SharedRow(2);
        Assert.Same(template, rows.SharedRow(0));
        Assert.Equal(-1, template.Index);
        Assert.Equal(-1, template.Cells[1].RowIndex);
        Assert.Same(grid.Columns[1], template.Cells[1].OwningColumn);
        Assert.Throws<InvalidOperationException>(() => template.Visible);
        Assert.Throws<InvalidOperationException>(() => template.Height = 50);
        Assert.Throws<ArgumentOutOfRangeException>(() => template.Cells[0].Value);
        Assert.Equal(DataGridViewElementStates.Visible, rows.GetRowState(2));
        Assert.Equal(4 * grid.RowTemplate.Height, rows.GetRowsHeight(DataGridViewElementStates.Visible));
        var copy = new DataGridViewRow[4];
        rows.CopyTo(copy, 0);
        Assert.All(copy, r => Assert.Same(template, r));
        Assert.Empty(unshared);
        var row = rows[2];
        Assert.NotSame(template, row);
        Assert.Same(row, rows[2]);
        Assert.Same(grid, row.Cells[1].DataGridView);
        Assert.Equal(2, row.Cells[1].RowIndex);
        row.Height = 60;
        row.DefaultCellStyle.ForeColor = Color.Orange;
        Assert.False(template.HasDefaultCellStyle);
        Assert.NotEqual(template.Height, row.Height);
        Assert.Throws<ArgumentException>(() => template.GetState(2));
        Assert.Same(rows[3], ((IList)rows)[3]);
        var en = ((IEnumerable)rows).GetEnumerator();
        Assert.True(en.MoveNext());
        Assert.Same(rows[0], en.Current);
        Assert.Equal(new[] { 2, 3, 0 }, unshared);
        // The last position may take ownership of the original instance.
        Assert.Same(template, rows[1]);
        Assert.Equal(new[] { 2, 3, 0, 1 }, unshared);
    }

    [Fact]
    public void SharedRowsFollowColumnEditsAndAreDetachedOnlyOnce()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { AllowUserToAddRows = false, ColumnCount = 2, RowCount = 10 };
        var common = grid.Rows.SharedRow(0);
        var individual = grid.Rows[2];
        individual.Cells[1].Value = "input";
        grid.Rows.AddCopies(7, 5);
        Assert.Same(common, grid.Rows.SharedRow(14));
        grid.Columns.Insert(1, new DataGridViewButtonColumn { Text = "Edit", UseColumnTextForButtonValue = true });
        Assert.Equal(3, common.Cells.Count);
        Assert.IsType<DataGridViewButtonCell>(common.Cells[1]);
        Assert.Equal("Edit", grid[1, 4].Value);
        grid.Columns.RemoveAt(0);
        Assert.Equal(2, common.Cells.Count);
        Assert.Equal("input", individual.Cells[1].Value);
        grid.Rows.RemoveAt(0);
        Assert.Same(grid, common.DataGridView);
        Assert.Equal(1, individual.Index);
        grid.Rows.Clear();
        Assert.Null(common.DataGridView);
        Assert.Null(common.Cells[0].DataGridView);
        Assert.Null(individual.DataGridView);
    }

    [Fact]
    public void OneMillionVirtualRowsUseTheVisibleWindowForPaintAndMeasurement()
    {
        TestPlatform.Install();
        const int count = 1_000_000;
        using var grid = new DataGridView
        {
            VirtualMode = true, AllowUserToAddRows = false, Size = new Size(500, 250), ColumnCount = 8
        };
        var values = new List<int>();
        var unshared = new List<int>();
        grid.CellValueNeeded += (_, e) => { values.Add(e.RowIndex); e.Value = e.RowIndex; };
        grid.RowUnshared += (_, e) => unshared.Add(e.Row.Index);
        grid.RowCount = count;
        grid.CreateControl();
        Assert.Equal(new[] { 0 }, unshared);
        Assert.Same(grid.Rows.SharedRow(1), grid.Rows.SharedRow(count - 1));
        Assert.Equal(grid.Size, grid.GetPreferredSize(grid.Size));
        Assert.True(grid.PreferredSize.Height >= (long)count * grid.RowTemplate.Height);
        Assert.Empty(values);
        Assert.Equal(new[] { 0 }, unshared);
        grid.FirstDisplayedScrollingRowIndex = count - 25;
        using var bitmap = new Bitmap(500, 250);
        grid.DrawToBitmap(bitmap, grid.ClientRectangle);
        grid.AutoResizeColumn(1, DataGridViewAutoSizeColumnMode.DisplayedCells);
        int start = grid.FirstDisplayedScrollingRowIndex, visible = grid.DisplayedRowCount(true);
        Assert.Equal(count - 25, start);
        Assert.NotEmpty(values);
        Assert.All(values, r => Assert.InRange(r, start, start + visible - 1));
        Assert.True(grid.Rows.GetRowState(start).HasFlag(DataGridViewElementStates.Displayed));
        Assert.False(grid.Rows.GetRowState(1).HasFlag(DataGridViewElementStates.Displayed));
        Assert.Equal(start, grid.HitTest(grid.RowHeadersWidth + 4, grid.ColumnHeadersHeight + 4).RowIndex);
        values.Clear();
        foreach (var mode in new[] { DataGridViewSelectionMode.RowHeaderSelect, DataGridViewSelectionMode.CellSelect })
        {
            grid.SelectionMode = mode;
            grid.SelectAll();
            Assert.Equal(8 * count, grid.GetCellCount(DataGridViewElementStates.Selected));
            Assert.True(grid.AreAllCellsSelected(true));
            grid.ClearSelection();
            Assert.Equal(0, grid.GetCellCount(DataGridViewElementStates.Selected));
        }
        Assert.Equal(new[] { 0 }, unshared);
        Assert.Empty(values);
    }

    [Fact]
    public void SharedRowHeightsValuesAndStylesUseTheirActualPosition()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { VirtualMode = true, AllowUserToAddRows = false, ColumnCount = 1 };
        grid.RowHeightInfoNeeded += (_, e) => e.Height = e.RowIndex + 21;
        grid.CellValueNeeded += (_, e) => e.Value = "row" + e.RowIndex;
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.Orange;
        grid.RowCount = 8;
        var shared = grid.Rows.SharedRow(3);
        Assert.Equal(196, grid.Rows.GetRowsHeight(DataGridViewElementStates.Visible));
        grid.CreateControl();
        Assert.Equal(24, grid.GetRowDisplayRectangle(3, false).Height);
        Assert.Equal(Color.Orange, shared.Cells[0].GetInheritedStyle(null, 3, true).BackColor);
        Assert.NotEqual(Color.Orange, shared.Cells[0].GetInheritedStyle(null, 2, true).BackColor);
        Assert.Equal("row3", shared.Cells[0].GetEditedFormattedValue(3, DataGridViewDataErrorContexts.Display));
        grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
        grid.SelectAll();
        var data = grid.GetClipboardContent()!;
        Assert.Contains("row3", (string)data.GetData(DataFormats.UnicodeText)!);
        Assert.Same(shared, grid.Rows.SharedRow(3));
        Assert.Equal(-1, shared.Index);
    }

    private sealed class HoverGrid : DataGridView
    {
        public void MoveOver(int column, int row, int x = 50)
        {
            var r = GetCellDisplayRectangle(column, row, false);
            OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, r.X + x, r.Y + 7, 0));
        }

        public void LeaveCells() => OnMouseLeave(EventArgs.Empty);
    }

    private sealed class ProbeCell : DataGridViewTextBoxCell
    {
        protected override bool MouseEnterUnsharesRow(int rowIndex) => rowIndex == 1;
        protected override bool MouseMoveUnsharesRow(DataGridViewCellMouseEventArgs e) => e.RowIndex == 2;
        protected override bool MouseLeaveUnsharesRow(int rowIndex) => rowIndex == 3;
        protected override void OnMouseEnter(int i) => Assert.Equal(i == 1 ? i : -1, RowIndex);
        protected override void OnMouseMove(DataGridViewCellMouseEventArgs e) =>
            Assert.Equal(e.RowIndex is 1 or 2 ? e.RowIndex : -1, RowIndex);
        protected override void OnMouseLeave(int i) => Assert.Equal(i is 1 or 2 or 3 ? i : -1, RowIndex);
    }

    [Fact]
    public void HoverOnlyUnsharesWhenAHandlerRequestsAnIndividualRow()
    {
        TestPlatform.Install();
        using var grid = new HoverGrid
        {
            Size = new Size(500, 300), AllowUserToAddRows = false, VirtualMode = true
        };
        grid.Columns.Add(new DataGridViewColumn(new ProbeCell()));
        grid.RowCount = 50;
        grid.CreateControl();
        var log = new List<string>();
        grid.RowUnshared += (_, e) => log.Add("u" + e.Row.Index);
        grid.CellMouseEnter += (_, e) => log.Add("e" + e.RowIndex);
        grid.CellMouseMove += (_, e) => log.Add("m" + e.RowIndex);
        grid.CellMouseLeave += (_, e) => log.Add("l" + e.RowIndex);
        grid.CellToolTipTextNeeded += (_, e) =>
        {
            log.Add("t" + e.RowIndex);
            e.ToolTipText = e.RowIndex.ToString();
        };
        grid.MoveOver(0, 1);
        grid.MoveOver(0, 1);
        grid.MoveOver(0, 2);
        grid.MoveOver(0, 3);
        grid.MoveOver(0, 4);
        grid.MoveOver(-1, 5, 15);
        grid.LeaveCells();
        Assert.Equal("u1 e1 t1 m1 m1 l1 e2 u2 t2 m2 l2 e3 t3 m3 u3 l3 e4 t4 m4 l4 e5 t5 m5 l5",
            string.Join(" ", log));
        Assert.Same(grid.Rows.SharedRow(4), grid.Rows.SharedRow(5));
    }

    [Fact]
    public void MovingAcrossVirtualButtonsHeadersAndEmptyLinksKeepsRowsShared()
    {
        TestPlatform.Install();
        using var grid = new HoverGrid
        {
            Size = new Size(720, 340), AllowUserToAddRows = false, VirtualMode = true, ShowCellToolTips = false
        };
        grid.Columns.AddRange(new DataGridViewButtonColumn(), new DataGridViewCheckBoxColumn(),
            new DataGridViewComboBoxColumn(), new DataGridViewImageColumn(), new DataGridViewLinkColumn(),
            new DataGridViewTextBoxColumn());
        grid.RowCount = 100_000;
        grid.CreateControl();
        var unshared = new List<int>();
        grid.RowUnshared += (_, e) => unshared.Add(e.Row.Index);
        for (int row = 1; row < 10; row++)
        {
            for (int column = 0; column < grid.ColumnCount; column++) grid.MoveOver(column, row);
            grid.MoveOver(-1, row, 17);
        }
        grid.LeaveCells();
        Assert.Empty(unshared);
        grid.CellValueNeeded += (_, e) => { if (e.ColumnIndex == 4) e.Value = "open"; };
        grid.MoveOver(4, 2, 91);
        Assert.Empty(unshared);
        grid.MoveOver(4, 2, 10);
        Assert.Equal(new[] { 2 }, unshared);
    }

    [Fact]
    public void ReselectingAnInteriorColumnMakesItTheNewestEvenAfterAShift()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { AllowUserToAddRows = false, SelectionMode = DataGridViewSelectionMode.FullColumnSelect };
        for (int i = 0; i < 4; i++) grid.Columns.Add(new DataGridViewTextBoxColumn { SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.RowCount = 5;
        grid.Columns[1].Selected = true;
        grid.Columns[2].Selected = true;
        grid.SelectAll();
        Assert.Equal(new[] { 3, 0, 2, 1 }, grid.SelectedColumns.Select(c => c.Index));
        grid[1, 3].Selected = false;
        grid[1, 1].Selected = true;
        Assert.Equal(new[] { 1, 3, 0, 2 }, grid.SelectedColumns.Select(c => c.Index));
        grid.Columns.Insert(3, new DataGridViewTextBoxColumn { SortMode = DataGridViewColumnSortMode.NotSortable });
        Assert.Equal(new[] { 1, 4, 0, 2 }, grid.SelectedColumns.Select(c => c.Index));
        Assert.Equal(20, grid.GetCellCount(DataGridViewElementStates.Selected));
        Assert.False(grid[3, 2].Selected);
    }

    [Fact]
    public void CellOrderSurvivesSplittingTheSelectionAcrossRowAndColumnInsertions()
    {
        TestPlatform.Install();
        using var grid = new DataGridView
        {
            AllowUserToAddRows = false, SelectionMode = DataGridViewSelectionMode.CellSelect, ColumnCount = 3, RowCount = 4
        };
        grid.SelectAll();
        grid[0, 1].Selected = false;
        grid[0, 1].Selected = true;
        var expected = grid.SelectedCells.ToArray();
        Assert.Same(grid[0, 1], expected[0]);
        Assert.Same(grid[2, 3], expected[1]);
        grid.Rows.Insert(2, 2);
        grid.Columns.Insert(1, new DataGridViewTextBoxColumn());
        Assert.Equal(expected, grid.SelectedCells.ToArray());
        Assert.False(grid[2, 2].Selected);
        Assert.False(grid[1, 1].Selected);
        grid.Rows.RemoveAt(2);
        grid.Columns.RemoveAt(1);
        Assert.Equal(expected, grid.SelectedCells.ToArray());
        grid.SelectAll();
        Assert.Equal(new[] { 2, 1, 0 }, grid.SelectedCells.Take(3).Select(c => c.ColumnIndex));
        Assert.All(grid.SelectedCells.Take(3), cell => Assert.Equal(2, cell.RowIndex));
    }
}
