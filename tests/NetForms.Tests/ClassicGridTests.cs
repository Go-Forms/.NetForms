using System.Collections;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class ClassicGridTests
{
    private sealed class Grid : DataGrid
    {
        public CurrencyManager? Source => ListManager;
        public ScrollBar Horizontal => HorizScrollBar;
        public ScrollBar Vertical => VertScrollBar;
        public int Edits { get; private set; }
        public bool Press(Keys key) => ProcessGridKey(new KeyEventArgs(key));
        protected internal override void ColumnStartedEditing(Rectangle bounds)
        {
            Edits++;
            base.ColumnStartedEditing(bounds);
        }
    }

    private sealed class Entry
    {
        public int Quantity { get; set; }
        public string Title { get; set; } = "";
        public bool Enabled { get; set; }
        public bool? Partial { get; set; }
        public decimal Price { get; set; }
    }

    private static Point Inside(Rectangle rectangle) => new(rectangle.X + 8, rectangle.Y + 7);
    private static BindingList<Entry> Data(int count = 8) =>
        new(Enumerable.Range(1, count).Select(i => new Entry { Quantity = i, Title = "Row " + i, Price = i + .5m }).ToList());

    [Fact]
    public void InitConnectsOnceAndCurrentRowFollowsOtherBindingsAndSourceChanges()
    {
        TestPlatform.Install();
        var list = Data(6);
        using var form = new Form();
        var grid = new Grid { Dock = DockStyle.Fill };
        form.Controls.Add(grid);
        var context = form.BindingContext!;
        int changes = 0;
        grid.DataSourceChanged += (_, _) => changes++;
        grid.BeginInit();
        grid.DataSource = list;
        var style = new DataGridTableStyle { MappingName = nameof(Entry) };
        style.GridColumnStyles.Add(new DataGridTextBoxColumn { MappingName = nameof(Entry.Title) });
        style.GridColumnStyles.Add(new DataGridTextBoxColumn { MappingName = nameof(Entry.Quantity) });
        grid.TableStyles.Add(style);
        Assert.Null(grid.Source);
        grid.EndInit();
        Assert.Equal(1, changes);
        form.Show();
        Assert.Same(context[list], grid.Source);
        Assert.Equal(new DataGridCell(0, 0), grid.CurrentCell);
        Assert.Equal("Row 2", grid[1, 0]);
        Assert.Equal(2, grid[1, 1]);
        grid.CurrentCell = new DataGridCell(4, 1);
        Assert.Equal(4, context[list].Position);
        grid[grid.CurrentCell] = 100;
        Assert.Equal(100, list[4].Quantity);
        context[list].Position = 2;
        Assert.Equal(new DataGridCell(2, 1), grid.CurrentCell);
        grid.Select(4);
        list.Insert(0, new Entry());
        Assert.True(grid.IsSelected(5));
        list.RemoveAt(5);
        Assert.False(grid.IsSelected(5));
        grid.DataSource = null;
        list.Add(new Entry());
        Assert.Null(grid.Source);
        Assert.Equal(-1, grid.CurrentRowIndex);
        Assert.Equal(0, grid.VisibleRowCount);
        Assert.Equal(Rectangle.Empty, grid.GetCurrentCellBounds());
    }

    [Fact]
    public void InvalidEditBlocksNavigationAndCancelRestoresTheSource()
    {
        TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(310, 170) };
        var list = Data();
        var grid = new Grid { Dock = DockStyle.Fill };
        form.Controls.Add(grid);
        var style = new DataGridTableStyle { MappingName = nameof(Entry) };
        var number = new DataGridTextBoxColumn { MappingName = nameof(Entry.Quantity) };
        var price = new DataGridTextBoxColumn
        {
            MappingName = nameof(Entry.Price), Format = "F2", FormatInfo = CultureInfo.GetCultureInfo("fr-FR")
        };
        style.GridColumnStyles.AddRange([number, price]);
        grid.TableStyles.Add(style);
        grid.DataSource = list;
        form.Show();
        Assert.True(style.BeginEdit(number, 1));
        Assert.Same(grid, number.TextBox.Parent);
        Assert.True(number.TextBox.Visible);
        Assert.Equal("2", number.TextBox.Text);
        number.TextBox.Text = "not numeric";
        Assert.Equal(1, grid.Edits);
        Assert.False(style.EndEdit(number, 1, false));
        grid.CurrentRowIndex = 5;
        Assert.Equal(1, grid.CurrentRowIndex);
        Assert.True(number.TextBox.Visible);
        Assert.Equal(2, list[1].Quantity);
        Assert.True(grid.Press(Keys.Escape));
        Assert.False(number.TextBox.Visible);
        Assert.Equal(2, list[1].Quantity);
        Assert.True(grid.BeginEdit(price, 2));
        Assert.Equal("3,50", price.TextBox.Text);
        price.TextBox.Text = "19,80";
        Assert.True(grid.Press(Keys.Tab));
        Assert.Equal(19.8m, list[2].Price);
        Assert.Equal(new DataGridCell(3, 0), grid.CurrentCell);
        Assert.True(grid.BeginEdit(price, 3));
        price.TextBox.Text = "12,50";
        Assert.True(grid.EndEdit(price, 3, true));
        Assert.Equal(4.5m, list[3].Price);
        style.ReadOnly = true;
        Assert.False(grid.BeginEdit(price, 0));
        style.ReadOnly = false;
        grid.ReadOnly = true;
        Assert.False(grid.BeginEdit(number, 1));
    }

    [Fact]
    public void MouseAndKeyboardHonorCheckboxMappingReadOnlyAndRowSelection()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(370, 197) };
        var list = Data();
        var grid = new Grid { Dock = DockStyle.Fill };
        var style = new DataGridTableStyle { MappingName = nameof(Entry) };
        var flag = new DataGridBoolColumn { MappingName = nameof(Entry.Enabled), AllowNull = false };
        var mapping = new DataGridBoolColumn { MappingName = nameof(Entry.Title), TrueValue = "yes", FalseValue = "no", AllowNull = false };
        var partial = new DataGridBoolColumn { MappingName = nameof(Entry.Partial) };
        style.GridColumnStyles.AddRange([flag, mapping, partial]);
        grid.TableStyles.Add(style);
        form.Controls.Add(grid);
        grid.DataSource = list;
        int clicks = 0;
        grid.RowHeaderClick += (_, _) => clicks++;
        form.Show();
        var window = platform.Windows.Last();
        window.Click(Inside(grid.GetCellBounds(1, 0)));
        Assert.True(list[1].Enabled);
        window.Host.KeyDown((int)Keys.Space, InputModifiers.None);
        Assert.False(list[1].Enabled);
        window.Click(Inside(grid.GetCellBounds(1, 1)));
        Assert.Equal("yes", list[1].Title);
        window.Click(Inside(grid.GetCellBounds(1, 1)));
        Assert.Equal("no", list[1].Title);
        mapping.ReadOnly = true;
        window.Click(Inside(grid.GetCellBounds(1, 1)));
        Assert.Equal("no", list[1].Title);
        var p = Inside(grid.GetCellBounds(1, 2));
        window.Click(p);
        Assert.True(list[1].Partial);
        window.Click(p);
        Assert.False(list[1].Partial);
        window.Click(p);
        Assert.Null(list[1].Partial);
        window.Click(new Point(14, p.Y));
        Assert.Equal(1, clicks);
        Assert.True(grid.IsSelected(1));
        using var paint = window.Paint();
        Assert.Equal(SystemColors.ActiveCaption, style.SelectionBackColor);
        Assert.Equal(HermeticRendering.WindowsDefaultPalette[KnownColor.ActiveCaption].ToArgb(), paint.GetPixel(p.X, p.Y).ToArgb());
    }

    [Fact]
    public void HeaderDragScrollAndMirroredHitTestsUseTheSameGeometry()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(245, 180) };
        var grid = new Grid { Dock = DockStyle.Fill, DataSource = Data(70), CaptionText = "Stock" };
        form.Controls.Add(grid);
        form.Show();
        var window = platform.Windows.Last();
        var host = window.Host;
        Assert.True(grid.Vertical.Visible);
        Assert.True(grid.Horizontal.Visible);
        Assert.InRange(grid.VisibleColumnCount, 2, 4);
        Assert.InRange(grid.VisibleRowCount, 2, 10);
        var original = grid.GetCellBounds(0, 0);
        var resizePoint = new Point(original.Right - 1, original.Y - 6);
        Assert.Equal(DataGrid.HitTestType.ColumnResize, grid.HitTest(resizePoint).Type);
        host.MouseMove(resizePoint, MouseButton.None, InputModifiers.None);
        host.MouseDown(MouseButton.Left, resizePoint, 1, InputModifiers.None);
        var target = resizePoint + new Size(26, 0);
        host.MouseMove(target, MouseButton.Left, InputModifiers.None);
        host.MouseUp(MouseButton.Left, target, InputModifiers.None);
        Assert.Equal(original.Width + 26, grid.GetCellBounds(0, 0).Width);
        int scrolls = 0;
        grid.Scroll += (_, _) => scrolls++;
        host.MouseWheel(Inside(original), -120, InputModifiers.None);
        Assert.Equal(3, grid.HitTest(Inside(original)).Row);
        Assert.True(scrolls > 0);
        grid.CurrentCell = new DataGridCell(69, 4);
        Assert.True(grid.FirstVisibleColumn > 0);
        Assert.True(grid.Vertical.Value > 0);
        Assert.True(grid.Horizontal.Value > 0);
        var p = Inside(grid.GetCurrentCellBounds());
        Assert.Equal(69, grid.HitTest(p).Row);
        Assert.Equal(4, grid.HitTest(p).Column);
        grid.RightToLeft = RightToLeft.Yes;
        grid.CurrentCell = new DataGridCell(0, 0);
        var current = grid.GetCurrentCellBounds();
        Assert.True(current.Left > grid.GetCellBounds(0, 1).Left);
        Assert.Equal(0, grid.HitTest(Inside(current)).Column);
        Assert.Equal(DataGrid.HitTestType.RowHeader, grid.HitTest(current.Right + 7, current.Y + 7).Type);
        Assert.Equal(DataGrid.HitTestType.Caption, grid.HitTest(18, 8).Type);
        Assert.Same(DataGrid.HitTestInfo.Nowhere, grid.HitTest(-1, -1));
    }

    [Fact]
    public void DataRelationOpensChildRowsAndBackRestoresExpandedParentAndSort()
    {
        var platform = TestPlatform.Install();
        using var data = new DataSet("Inventory");
        var orders = data.Tables.Add("Orders");
        orders.Columns.Add("Id", typeof(int));
        orders.Columns.Add("Name", typeof(string));
        orders.Rows.Add(2, "Beta");
        orders.Rows.Add(1, "Alpha");
        var lines = data.Tables.Add("Lines");
        lines.Columns.Add("OrderId", typeof(int));
        lines.Columns.Add("Item", typeof(string));
        lines.Rows.Add(2, "Tea");
        lines.Rows.Add(1, "Bread");
        lines.Rows.Add(1, "Milk");
        data.Relations.Add("Items", orders.Columns[0], lines.Columns[0]);
        using var form = new Form { ClientSize = new Size(420, 270) };
        var grid = new Grid { Dock = DockStyle.Fill, CaptionText = "Orders" };
        form.Controls.Add(grid);
        grid.SetDataBinding(data, "Orders");
        form.Show();
        var window = platform.Windows.Last();
        Assert.Equal(2, grid[0, 0]);
        var header = grid.GetCellBounds(0, 0);
        window.Click(new(header.Left + 10, header.Y - 6));
        Assert.Equal(1, grid[0, 0]);
        var nav = new List<bool>();
        grid.Navigate += (_, e) => nav.Add(e.Forward);
        int before = grid.GetCellBounds(1, 0).Y;
        grid.Expand(0);
        Assert.True(grid.IsExpanded(0));
        Assert.True(grid.GetCellBounds(1, 0).Y > before);
        var parent = grid.GetCellBounds(0, 0);
        window.Click(new Point(parent.Left + 8, parent.Bottom + 6));
        Assert.Equal(new[] { true }, nav);
        Assert.Equal(2, grid.Source!.Count);
        Assert.Equal("Bread", grid[0, 1]);
        Assert.Equal("Milk", grid[1, 1]);
        grid[1, 1] = "Milk 1L";
        using var paint = window.Paint();
        Assert.Equal(DataGrid.HitTestType.ParentRows, grid.HitTest(10, parent.Top - 6).Type);
        grid.NavigateBack();
        Assert.Equal(new[] { true, false }, nav);
        Assert.Equal(0, grid.CurrentRowIndex);
        Assert.True(grid.IsExpanded(0));
        grid.Collapse(-1);
        Assert.Equal(before, grid.GetCellBounds(1, 0).Y);
        grid.NavigateTo(0, "Items");
        Assert.Equal("Milk 1L", grid[1, 1]);
        grid.NavigateBack();
        grid.AllowNavigation = false;
        grid.NavigateTo(0, "Items");
        Assert.Equal("Alpha", grid[0, 1]);
        var factory = GridTablesFactory.CreateGridTables(new DataGridTableStyle(), data, "Orders", form.BindingContext!);
        Assert.Equal(new[] { "Orders", "Lines" }, factory.Select(s => s.MappingName));
        foreach (var table in factory) table.Dispose();
    }

    private sealed class CustomColumn : DataGridTextBoxColumn
    {
        public readonly List<int> Painted = new();
        protected internal override void Paint(Graphics g, Rectangle bounds, CurrencyManager source, int rowNum,
            Brush backBrush, Brush foreBrush, bool alignToRight)
        {
            Painted.Add(rowNum);
            g.FillRectangle(Brushes.Red, bounds);
        }
    }

    [Fact]
    public void PaintingAndScrollingTouchOnlyVisibleCellsAndCallCustomColumns()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(280, 160) };
        var grid = new Grid { Dock = DockStyle.Fill };
        var style = new DataGridTableStyle { MappingName = nameof(Entry) };
        var column = new CustomColumn { MappingName = "Quantity", Width = 90, HeaderText = "Quantity" };
        style.GridColumnStyles.Add(column);
        grid.TableStyles.Add(style);
        form.Controls.Add(grid);
        grid.DataSource = Enumerable.Repeat(new Entry(), 1_000_000).ToArray();
        form.Show();
        var window = platform.Windows.Last();
        using var first = window.Paint();
        var p = Inside(grid.GetCellBounds(0, 0));
        Assert.Equal(Color.Red.ToArgb(), first.GetPixel(p.X, p.Y).ToArgb());
        Assert.Equal(Enumerable.Range(0, grid.VisibleRowCount), column.Painted);
        Assert.InRange(column.Painted.Count, 1, 8);
        column.Painted.Clear();
        grid.CurrentRowIndex = 999_999;
        using var last = window.Paint();
        Assert.Equal(Enumerable.Range(1_000_000 - grid.VisibleRowCount, grid.VisibleRowCount), column.Painted);
        Assert.Equal("Quantity", column.HeaderAccessibleObject.Name);
        Assert.Equal(AccessibleRole.ColumnHeader, column.HeaderAccessibleObject.Role);
    }

    [Fact]
    public void BorderPreservesTheContentsUnlessMiddleIsExplicitlyRequested()
    {
        TestPlatform.Install();
        using var bitmap = new Bitmap(24, 24);
        using var graphics = Graphics.FromImage(bitmap);
        var bounds = new Rectangle(0, 0, 24, 24);
        foreach (var style in new[] { Border3DStyle.Sunken, Border3DStyle.Etched, Border3DStyle.RaisedInner })
        {
            graphics.Clear(Color.Red);
            ControlPaint.DrawBorder3D(graphics, bounds, style);
            Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(7, 7).ToArgb());
            ControlPaint.DrawBorder3D(graphics, bounds, style, Border3DSide.All);
            Assert.Equal(HermeticRendering.WindowsDefaultPalette[KnownColor.Control].ToArgb(), bitmap.GetPixel(7, 7).ToArgb());
        }
    }

    [Fact]
    public void StyleOwnershipAndEditorCleanupAreConsistentAcrossCollectionChanges()
    {
        TestPlatform.Install();
        using var grid = new Grid { DataSource = Data() };
        using var old = new DataGridTableStyle { MappingName = nameof(Entry) };
        var flag = new DataGridBoolColumn { MappingName = nameof(Entry.Enabled) };
        var column = new DataGridTextBoxColumn { MappingName = nameof(Entry.Title) };
        var changes = new List<CollectionChangeAction>();
        old.GridColumnStyles.CollectionChanged += (_, e) => changes.Add(e.Action);
        old.GridColumnStyles.AddRange([flag, column]);
        grid.TableStyles.Add(old);
        Assert.Same(old, grid.TableStyles["entry"]);
        Assert.Same(column, old.GridColumnStyles["title"]);
        Assert.Same(column, old.GridColumnStyles[column.PropertyDescriptor!]);
        Assert.Same(grid, old.DataGrid);
        Assert.Equal(0, old.GridColumnStyles.IndexOf(flag));
        using var other = new DataGridTableStyle { MappingName = "Order" };
        using var fresh = new DataGridTextBoxColumn { MappingName = "Fresh" };
        Assert.Throws<ArgumentException>(() => other.GridColumnStyles.AddRange([fresh, column]));
        Assert.Null(fresh.DataGridTableStyle);
        Assert.Throws<ArgumentException>(() => column.MappingName = "enabled");
        Assert.Equal(nameof(Entry.Title), column.MappingName);
        Assert.True(grid.BeginEdit(column, 1));
        column.TextBox.Text = "cancel";
        var replacement = new DataGridTextBoxColumn { MappingName = nameof(Entry.Title) };
        ((IList)old.GridColumnStyles)[1] = replacement;
        Assert.Null(column.DataGridTableStyle);
        Assert.Null(column.TextBox.Parent);
        Assert.Same(old, replacement.DataGridTableStyle);
        Assert.Equal("Row 2", grid[1, 1]);
        column.Dispose();
        old.GridColumnStyles.Remove(flag);
        flag.Dispose();
        Assert.Equal(new[] { CollectionChangeAction.Refresh, CollectionChangeAction.Refresh, CollectionChangeAction.Remove }, changes);
        grid.TableStyles.Clear();
        Assert.Null(old.DataGrid);
        Assert.Equal(1, grid[0, 0]);
        Assert.Equal("Row 1", grid[0, 1]);
    }
}
