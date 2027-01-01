using Xunit;
using Border = System.Windows.Forms.DataGridViewAdvancedCellBorderStyle;
using Parts = System.Windows.Forms.DataGridViewPaintParts;

namespace NetForms.Tests;

public sealed class DataGridViewPaintingTests
{
    private static DataGridView CreateGrid()
    {
        TestPlatform.Install();
        var grid = new DataGridView
        {
            Size = new Size(385, 180), AllowUserToAddRows = false, ColumnCount = 2, RowCount = 3,
        };
        grid.CreateControl();
        return grid;
    }

    [Fact]
    public void HeadersAndRowsShareOnePaintPipelineWithCancellableRows()
    {
        using var grid = CreateGrid();
        grid.Rows[0].Selected = true;
        var log = new List<string>();
        grid.RowPrePaint += (_, e) =>
        {
            log.Add("pre" + e.RowIndex);
            Assert.Equal(e.RowIndex == 0, e.IsFirstDisplayedRow);
            Assert.Equal(e.RowIndex == 2, e.IsLastVisibleRow);
            Assert.Equal(grid.GetRowDisplayRectangle(e.RowIndex, false), e.RowBounds);
            Assert.True(e.State.HasFlag(DataGridViewElementStates.Displayed));
            if (e.RowIndex == 0) Assert.True(e.State.HasFlag(DataGridViewElementStates.Selected));
            if (e.RowIndex == 1) e.Handled = true;
            if (e.RowIndex == 2) e.PaintParts = Parts.Background;
        };
        grid.CellPainting += (_, e) =>
        {
            log.Add($"{e.ColumnIndex},{e.RowIndex}");
            Assert.Equal(e.RowIndex switch { -1 => Parts.All & ~Parts.Focus, 2 => Parts.Background, _ => Parts.All }, e.PaintParts);
            if (e.ColumnIndex < 0 || e.RowIndex < 0) return;
            Assert.Equal(Border.None, e.AdvancedBorderStyle.Left);
            Assert.Equal(Border.Single, e.AdvancedBorderStyle.Bottom);
        };
        grid.RowPostPaint += (_, e) => log.Add("post" + e.RowIndex);
        using var bitmap = new Bitmap(grid.Width, grid.Height);
        grid.DrawToBitmap(bitmap, grid.ClientRectangle);
        Assert.Equal(new[]
        {
            "-1,-1", "0,-1", "1,-1", "pre0", "-1,0", "0,0", "1,0", "post0",
            "pre1", "pre2", "-1,2", "0,2", "1,2", "post2",
        }, log);
    }

    [Fact]
    public void CustomPaintingRespectsPartsClippingAndSelectionWithoutReenteringTheEvent()
    {
        using var grid = CreateGrid();
        grid.DefaultCellStyle.BackColor = Color.Navy;
        grid.DefaultCellStyle.SelectionBackColor = Color.Red;
        grid[0, 0].Selected = true;
        var parts = new List<Parts>();
        grid.RowPrePaint += (_, e) =>
        {
            if (e.RowIndex != 0) return;
            e.PaintHeader(true);
            e.PaintCellsBackground(e.ClipBounds, true);
            e.PaintCellsContent(e.ClipBounds);
            e.Handled = true;
        };
        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex != 0 || e.ColumnIndex != 0) return;
            parts.Add(e.PaintParts);
            if (e.PaintParts.HasFlag(Parts.Background))
            {
                e.Paint(e.ClipBounds, e.PaintParts);
                e.PaintBackground(new Rectangle(e.CellBounds.X, e.CellBounds.Y, 20, e.CellBounds.Height), false);
            }
            else e.PaintContent(e.ClipBounds);
            e.Handled = true;
        };
        using var bitmap = new Bitmap(grid.Width, grid.Height);
        grid.DrawToBitmap(bitmap, grid.ClientRectangle);
        var cell = grid.GetCellDisplayRectangle(0, 0, false);
        Assert.Equal(Color.Navy.ToArgb(), bitmap.GetPixel(cell.X + 8, cell.Y + 7).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(cell.X + 28, cell.Y + 7).ToArgb());
        Assert.Equal(new[] { Parts.Background | Parts.Border | Parts.SelectionBackground,
            Parts.ContentBackground | Parts.ContentForeground | Parts.ErrorIcon }, parts);
    }

    [Fact]
    public void BorderChangesApplyToTheGridAndClearTheUniformStyle()
    {
        using var grid = CreateGrid();
        int changed = 0;
        grid.CellBorderStyleChanged += (_, _) => changed++;
        var style = grid.AdvancedCellBorderStyle;
        Assert.Equal(Border.Single, style.All);
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        Assert.Equal(Border.NotSet, style.All);
        Assert.Equal(Border.None, style.Right);
        Assert.Equal(Border.Single, style.Bottom);
        style.Top = Border.Outset;
        Assert.Equal(DataGridViewCellBorderStyle.Custom, grid.CellBorderStyle);
        style.All = Border.None;
        Assert.Equal(DataGridViewCellBorderStyle.None, grid.CellBorderStyle);
        Assert.Equal(3, changed);
        Assert.Throws<ArgumentException>(() => style.All = Border.OutsetDouble);
        Assert.Throws<ArgumentException>(() => style.Left = Border.NotSet);
    }
}
