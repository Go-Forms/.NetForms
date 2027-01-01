using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class DataGridViewInputTests
{
    private sealed class GridWithBars : DataGridView
    {
        public ScrollBar Horizontal => HorizontalScrollBar;
        public ScrollBar Vertical => VerticalScrollBar;
    }

    [Fact]
    public void BuiltInScrollBarsAreLiveChildrenAndVisibleRowsFollowMouseInput()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(213, 120) };
        var grid = new GridWithBars { Dock = DockStyle.Fill, AllowUserToAddRows = false, ColumnCount = 4, RowCount = 30 };
        Assert.IsType<DataGridView.DataGridViewControlCollection>(grid.Controls);
        Assert.Same(grid.Horizontal, grid.Controls[0]);
        Assert.Same(grid.Vertical, grid.Controls[1]);
        grid.Controls.Add(new TextBox());
        grid.Controls.Clear();
        grid.Controls.Remove(grid.Vertical);
        Assert.Equal(2, grid.Controls.Count);
        form.Controls.Add(grid);
        form.Show();
        var vertical = grid.Vertical;
        var horizontal = grid.Horizontal;
        Assert.True(vertical.Visible);
        Assert.True(horizontal.Visible);
        grid.FirstDisplayedScrollingRowIndex = 4;
        grid.HorizontalScrollingOffset = 95;
        Assert.Equal(grid.Rows[0].Height * 4, vertical.Value);
        Assert.Equal(95, horizontal.Value);
        var arrow = new Point(vertical.Left + 7, vertical.Bottom - 7);
        Assert.Equal(DataGridViewHitTestType.VerticalScrollBar, grid.HitTest(arrow.X, arrow.Y).Type);
        platform.Windows.Last().Click(arrow);
        Assert.Equal(5, grid.FirstDisplayedScrollingRowIndex);
        Assert.Equal(grid.Rows[0].Height * 5, vertical.Value);
        grid.ScrollBars = ScrollBars.None;
        Assert.False(grid.Vertical.Visible);
        Assert.False(grid.Horizontal.Visible);
    }

    private static Point Inside(Rectangle r) => new(r.X + 8, r.Y + 7);

    private static (Form form, DataGridView grid, TestWindow window) ShowGrid()
    {
        var platform = TestPlatform.Install();
        var form = new Form { ClientSize = new Size(480, 210) };
        var grid = new DataGridView { Dock = DockStyle.Fill, AllowUserToAddRows = false };
        grid.Columns.Add(new DataGridViewButtonColumn { Name = "Action" });
        grid.Columns.Add("Text", "Text");
        grid.Rows.Add("A", "B");
        grid.Rows.Add("C", "D");
        form.Controls.Add(grid);
        form.Show();
        return (form, grid, platform.Windows.Last());
    }

    [Fact]
    public void CellAndHeaderEventsUseLocalCoordinatesAndClickBeforeRelease()
    {
        var (form, grid, window) = ShowGrid();
        using (form)
        {
            var log = new List<string>();
            grid.CellMouseDown += (_, e) => log.Add($"down {e.ColumnIndex},{e.RowIndex} {e.X}/{e.Y}");
            grid.CellClick += (_, _) => log.Add("click");
            grid.CellMouseClick += (_, _) => log.Add("mouse");
            grid.CellContentClick += (_, _) => log.Add("content");
            grid.ColumnHeaderMouseClick += (_, e) => log.Add($"column {e.X}/{e.Y}");
            grid.RowHeaderMouseClick += (_, e) => log.Add($"row {e.X}/{e.Y}");
            grid.CellMouseUp += (_, e) => log.Add($"up {e.X}/{e.Y}");
            window.Click(Inside(grid.GetCellDisplayRectangle(0, 0, false)));
            window.Click(Inside(grid.GetCellDisplayRectangle(0, -1, false)));
            window.Click(Inside(grid.GetCellDisplayRectangle(-1, 0, false)));
            Assert.Equal(new[]
            {
                "down 0,0 8/7", "click", "mouse", "content", "up 8/7",
                "down 0,-1 8/7", "click", "mouse", "column 8/7", "up 8/7",
                "down -1,0 8/7", "click", "mouse", "row 8/7", "up 8/7",
            }, log);
        }
    }

    [Fact]
    public void HostCarriesDoubleClickCountAndCancelledDragsDoNotInvokeButtons()
    {
        var (form, grid, window) = ShowGrid();
        using (form)
        {
            var log = new List<string>();
            grid.CellClick += (_, _) => log.Add("click");
            grid.CellDoubleClick += (_, _) => log.Add("double");
            grid.CellMouseDoubleClick += (_, e) => log.Add($"mouse {e.Clicks}");
            grid.CellContentDoubleClick += (_, _) => log.Add("content");
            var point = Inside(grid.GetCellDisplayRectangle(0, 0, false));
            window.Host.MouseDown(MouseButton.Left, point, 2, InputModifiers.None);
            window.Host.MouseUp(MouseButton.Left, point, InputModifiers.None);
            window.Host.MouseDown(MouseButton.Left, point, 1, InputModifiers.None);
            window.Host.MouseUp(MouseButton.Left, Inside(grid.GetCellDisplayRectangle(0, 1, false)), InputModifiers.None);
            Assert.Equal(new[] { "double", "mouse 2", "content" }, log);
        }
    }

    [Fact]
    public void ResizingHonorsMinimumSizeHandledDoubleClickAndTheOriginalCursor()
    {
        var (form, grid, window) = ShowGrid();
        using (form)
        {
            var column = grid.Columns[1];
            column.MinimumWidth = 28;
            grid.Cursor = Cursors.Cross;
            var header = grid.GetCellDisplayRectangle(1, -1, false);
            var grip = new Point(header.Right - 1, header.Top + 8);
            var end = new Point(grip.X - column.Width + 6, grip.Y);
            window.Host.MouseMove(grip, MouseButton.None, InputModifiers.None);
            Assert.Same(Cursors.VSplit, grid.EffectiveCursor);
            Assert.Same(Cursors.Cross, grid.UserSetCursor);
            window.Host.MouseDown(MouseButton.Left, grip, 1, InputModifiers.None);
            window.Host.MouseMove(end, MouseButton.Left, InputModifiers.None);
            window.Host.MouseUp(MouseButton.Left, end, InputModifiers.None);
            Assert.Equal(column.MinimumWidth, column.Width);
            grid.ColumnDividerDoubleClick += (_, e) =>
            {
                Assert.Equal(1, e.ColumnIndex);
                column.Width = 137;
                e.Handled = true;
            };
            grip.X = grid.GetCellDisplayRectangle(1, -1, false).Right;
            window.Host.MouseDown(MouseButton.Left, grip, 2, InputModifiers.None);
            window.Host.MouseUp(MouseButton.Left, grip, InputModifiers.None);
            Assert.Equal(137, column.Width);
            window.Host.MouseMove(Inside(grid.GetCellDisplayRectangle(0, 0, false)), MouseButton.None, InputModifiers.None);
            Assert.Same(Cursors.Cross, grid.EffectiveCursor);
        }
    }
}
