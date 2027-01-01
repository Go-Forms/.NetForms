using System.ComponentModel;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public class DataGridViewVirtualTests
{
    private static DataGridView CreateGrid()
    {
        TestPlatform.Install();
        return new DataGridView { AllowUserToAddRows = false, ColumnCount = 2, RowCount = 3, Size = new Size(420, 230) };
    }

    [Fact]
    public void VirtualRequestsStartWithStoredPropertiesAndAllowOverrides()
    {
        using var grid = CreateGrid();
        using var fallback = new ContextMenuStrip();
        using var menu = new ContextMenuStrip();
        var cell = grid[1, 1];
        var row = grid.Rows[1];
        var changes = new List<string>();
        grid.CellErrorTextChanged += (_, e) => changes.Add($"cell {e.ColumnIndex}/{e.RowIndex}");
        grid.CellToolTipTextChanged += (_, _) => changes.Add("tip");
        grid.RowErrorTextChanged += (_, e) => changes.Add($"row {e.Row.Index}");
        grid.CellErrorTextNeeded += (_, e) => { if (e.RowIndex == 1) e.ErrorText += "!"; };
        grid.RowErrorTextNeeded += (_, e) => e.ErrorText = $"Error in {e.RowIndex}";
        grid.CellToolTipTextNeeded += (_, e) => e.ToolTipText += " hint";
        grid.CellContextMenuStripNeeded += (_, e) => { if (e.ColumnIndex == 1) e.ContextMenuStrip = menu; };
        grid.RowContextMenuStripNeeded += (_, e) => e.ContextMenuStrip = fallback;
        cell.ErrorText = "check";
        cell.ErrorText = "check";
        cell.ToolTipText = "test";
        row.ErrorText = "stored";
        Assert.Equal("check", cell.ErrorText);
        Assert.Equal("test", cell.ToolTipText);
        Assert.Equal("stored", row.ErrorText);
        Assert.Null(cell.GetInheritedContextMenuStrip(1));
        grid.VirtualMode = true;
        Assert.Equal("check!", cell.ErrorText);
        Assert.Equal("test hint", cell.ToolTipText);
        Assert.Equal("Error in 1", row.ErrorText);
        Assert.Same(menu, cell.GetInheritedContextMenuStrip(1));
        Assert.Same(fallback, row.Cells[0].GetInheritedContextMenuStrip(1));
        Assert.Equal(new[] { "cell 1/1", "tip", "row 1" }, changes);
        Assert.Equal(new Rectangle(cell.Size.Width - 17, (cell.Size.Height - 12) / 2, 12, 11), cell.ErrorIconBounds);
        grid.ShowCellErrors = false;
        Assert.Equal(Rectangle.Empty, cell.ErrorIconBounds);
        grid.UpdateCellErrorText(-1, -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.UpdateCellValue(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.UpdateRowErrorText(2, 1));
    }

    [Fact]
    public void VirtualHeightAffectsHitTestingAndDragPushesAnUpdatedHeight()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(420, 220) };
        var grid = new DataGridView { Dock = DockStyle.Fill, AllowUserToAddRows = false, VirtualMode = true, ColumnCount = 2, RowCount = 3 };
        int height = 50;
        grid.RowHeightInfoNeeded += (_, e) =>
        {
            if (e.RowIndex != 1) return;
            e.MinimumHeight = 30;
            e.Height = height;
        };
        grid.RowHeightInfoPushed += (_, e) =>
        {
            Assert.Equal(1, e.RowIndex);
            Assert.Equal(30, e.MinimumHeight);
            height = e.Height;
            e.Handled = true;
        };
        form.Controls.Add(grid);
        form.Show();
        var window = platform.Windows.Last();
        var bounds = grid.GetCellDisplayRectangle(-1, 1, false);
        Assert.Equal(50, bounds.Height);
        Assert.Equal(1, grid.HitTest(bounds.Left + 4, bounds.Bottom - 1).RowIndex);
        height = 65;
        grid.UpdateRowHeightInfo(1, true);
        bounds = grid.GetCellDisplayRectangle(-1, 1, false);
        Assert.Equal(65, bounds.Height);
        var start = new Point(bounds.Left + 7, bounds.Bottom - 1);
        var end = new Point(start.X, start.Y + 8);
        window.Host.MouseDown(MouseButton.Left, start, 1, InputModifiers.None);
        window.Host.MouseMove(end, MouseButton.Left, InputModifiers.None);
        window.Host.MouseUp(MouseButton.Left, end, InputModifiers.None);
        Assert.Equal(73, height);
        Assert.Equal(73, grid.GetRowDisplayRectangle(1, false).Height);
    }

    [Fact]
    public void SharedStylesNotifyOncePerGridAndDetachOnReplacement()
    {
        using var grid = CreateGrid();
        var cell = grid[1, 0];
        var common = new DataGridViewCellStyle { Format = "F2" };
        var changed = new List<DataGridViewCellStyleScopes>();
        grid.CellStyleContentChanged += (_, e) => changed.Add(e.CellStyleScope);
        cell.Style = common;
        grid.Rows[2].DefaultCellStyle = common;
        common.ForeColor = Color.Navy;
        common.ForeColor = Color.Navy;
        Assert.Equal(DataGridViewCellStyleScopes.Cell | DataGridViewCellStyleScopes.Row, Assert.Single(changed));
        changed.Clear();
        DataGridViewCellStyle copy = common.Clone();
        cell.Style = copy;
        common.ForeColor = Color.Orange;
        Assert.Equal(DataGridViewCellStyleScopes.Row, Assert.Single(changed));
        changed.Clear();
        grid.Rows.RemoveAt(2);
        common.Format = "C";
        Assert.Empty(changed);
        copy.BackColor = Color.Pink;
        Assert.Equal(DataGridViewCellStyleScopes.Cell, Assert.Single(changed));
        Assert.Equal(Color.Pink, cell.InheritedStyle.BackColor);
        Assert.True(copy.IsDataSourceNullValueDefault);
        Assert.True(copy.IsNullValueDefault);
        copy.NullValue = null;
        Assert.False(copy.IsNullValueDefault);
    }

    private sealed class Entry
    {
        public string Name { get; set; } = "item";
    }

    [Fact]
    public void BindingCompleteReportsResetAndSpecificListChanges()
    {
        TestPlatform.Install();
        using var grid = new DataGridView { BindingContext = new BindingContext(), AllowUserToAddRows = false };
        var calls = new List<string>();
        grid.DataSourceChanged += (_, _) => calls.Add("source");
        grid.DataBindingComplete += (_, e) => calls.Add(e.ListChangedType.ToString());
        var data = new BindingList<Entry> { new() };
        grid.DataSource = data;
        data.Add(new Entry());
        var same = grid.Rows[0];
        data.ResetItem(0);
        Assert.Same(same, grid.Rows[0]);
        Assert.Equal(new[] { "source", "Reset", "ItemAdded", "ItemChanged" }, calls);
        grid.DataSource = null;
        data.Add(new Entry());
        Assert.Equal("source", calls.Last());
    }
}
