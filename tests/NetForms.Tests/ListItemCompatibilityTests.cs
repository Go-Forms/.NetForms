using System.Collections;
using Xunit;

namespace NetForms.Tests;

public sealed class ListItemCompatibilityTests
{
    public ListItemCompatibilityTests() => TestPlatform.Install();

    [Fact]
    public void VariableRowsMeasureOnceAndUseThoseHeightsForInputAndPainting()
    {
        using var list = new ListBox
        {
            DrawMode = DrawMode.OwnerDrawVariable,
            ItemHeight = 17,
            BorderStyle = BorderStyle.None,
            Size = new Size(110, 50)
        };
        var measured = new List<int>();
        var drawn = new List<(int Index, Rectangle Bounds, bool Selected)>();
        list.MeasureItem += (_, e) =>
        {
            measured.Add(e.Index);
            e.ItemHeight = (int)list.Items[e.Index];
        };
        list.DrawItem += (_, e) => drawn.Add((e.Index, e.Bounds, e.State.HasFlag(DrawItemState.Selected)));
        list.Items.AddRange(10, 25, 30, 15);
        Assert.Equal(17, list.GetItemHeight(1));
        Assert.Empty(measured);
        list.CreateControl();
        Assert.Equal(new[] { 0, 1, 2, 3 }, measured);
        Assert.Equal(25, list.GetItemHeight(1));
        Assert.Equal(80, list.PreferredHeight);
        Assert.Equal(0, list.IndexFromPoint(5, 9));
        Assert.Equal(1, list.IndexFromPoint(5, 10));
        Assert.Equal(1, list.IndexFromPoint(5, 34));
        Assert.Equal(2, list.IndexFromPoint(5, 35));
        Assert.Equal(35, list.GetItemRectangle(2).Top);
        list.SelectedIndex = 3;
        Assert.Equal(2, list.TopIndex);
        Assert.Equal(3, list.IndexFromPoint(5, 30));
        Assert.Equal(ListBox.NoMatches, list.IndexFromPoint(5, 46));
        using var bitmap = new Bitmap(110, 50);
        list.DrawToBitmap(bitmap, list.ClientRectangle);
        Assert.Equal(new[] { (2, list.GetItemRectangle(2), false), (3, list.GetItemRectangle(3), true) }, drawn);
        Assert.Equal(4, measured.Count);
        list.Items.Add(12);
        Assert.Equal(4, measured[^1]);
        Assert.Equal(5, measured.Count);
        list.Items.RemoveAt(0);
        Assert.Equal(25, list.GetItemHeight(0));
        Assert.Equal(82, list.PreferredHeight);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => list.GetItemHeight(4));
    }

    private sealed class SortableList : ListBox
    {
        public int SortCalls { get; private set; }
        public void AddItems(params object[] values) => AddItemsCore(values);
        protected override void Sort() { SortCalls++; base.Sort(); }
    }

    [Fact]
    public void SortingRemapsSelectionAndCheckMarksWithoutLosingDuplicateItems()
    {
        using var list = new SortableList { SelectionMode = SelectionMode.MultiExtended };
        list.AddItems("B", "A", "A", "C");
        list.SetSelected(0, true);
        list.SetSelected(2, true);
        list.Sorted = true;
        Assert.Equal(1, list.SortCalls);
        Assert.Equal(new[] { 1, 2 }, list.SelectedIndices.Cast<int>());
        using var checks = new CheckedListBox();
        checks.Items.Add("B", true);
        checks.Items.Add("A", false);
        checks.SelectedIndex = 0;
        checks.Sorted = true;
        Assert.True(checks.GetItemChecked(1));
        Assert.Equal(1, checks.SelectedIndex);
    }

    [Fact]
    public void TabOffsetsAreSortedUniqueAndMoveTheSecondTextColumn()
    {
        using var list = new ListBox
        {
            UseCustomTabOffsets = true,
            UseTabStops = false,
            BorderStyle = BorderStyle.None,
            Size = new Size(300, 50),
            BackColor = Color.White,
            ForeColor = Color.Black
        };
        list.CustomTabOffsets.AddRange(60, 30, 60, 40);
        Assert.Equal(1, list.CustomTabOffsets.Add(40));
        Assert.Equal(new[] { 30, 40, 60 }, list.CustomTabOffsets.Cast<int>());
        Assert.Throws<NotSupportedException>(() => ((IList)list.CustomTabOffsets).Insert(0, 5));
        list.Items.Add("\tColumn");
        int FirstInk()
        {
            using var bitmap = new Bitmap(300, 50);
            list.DrawToBitmap(bitmap, list.ClientRectangle);
            for (int x = 0; x < bitmap.Width; x++)
                for (int y = 0; y < list.ItemHeight; y++)
                    if (bitmap.GetPixel(x, y).R < 128) return x;
            throw new InvalidOperationException("The tabbed text was not drawn.");
        }
        int first = FirstInk();
        list.CustomTabOffsets.Remove(30);
        Assert.True(FirstInk() > first);
    }

    private sealed class Combo : ComboBox
    {
        public List<string> Changes { get; } = new();
        public void AddItems(params object[] values) => AddItemsCore(values);
        protected override void OnSelectedItemChanged(EventArgs e)
        {
            Changes.Add("item");
            base.OnSelectedItemChanged(e);
        }
    }

    [Fact]
    public void ComboSelectionNotificationPrecedesValueAndIndexAndSupportsVariableHeights()
    {
        using var combo = new Combo();
        Assert.Equal(combo.ItemHeight, combo.GetItemHeight(-1));
        combo.DrawMode = DrawMode.OwnerDrawVariable;
        combo.MeasureItem += (_, e) => e.ItemHeight = 10 + e.Index * 5;
        combo.AddItems("x", "y", "z");
        Assert.Equal(20, combo.GetItemHeight(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => combo.GetItemHeight(3));
        combo.TextChanged += (_, _) => combo.Changes.Add("text");
        combo.SelectedIndexChanged += (_, _) => combo.Changes.Add("index");
        combo.SelectedValueChanged += (_, _) => combo.Changes.Add("value");
        combo.SelectedIndex = 1;
        combo.SelectedIndex = 1;
        Assert.Equal(new[] { "text", "item", "value", "index" }, combo.Changes);
    }

    [Fact]
    public void SimpleComboAlwaysDisplaysItsListAndCommitsAClick()
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.Simple, Bounds = new Rectangle(5, 5, 150, 125) };
        combo.Items.AddRange("first", "second", "third");
        form.Controls.Add(combo);
        form.Show();
        var list = Assert.Single(combo.Controls.OfType<ListBox>());
        int committed = 0;
        combo.SelectionChangeCommitted += (_, _) => committed++;
        var row = list.GetItemRectangle(1);
        platform.Windows.Last().Click(new Point(combo.Left + list.Left + 10, combo.Top + list.Top + row.Y + 3));
        Assert.Equal("second", combo.Text);
        Assert.Equal(1, combo.SelectedIndex);
        Assert.Equal(1, committed);
        combo.SelectedIndex = 2;
        Assert.Equal(2, list.SelectedIndex);
        Assert.Equal(1, committed);
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        Assert.True(list.IsDisposed);
        Assert.Equal(combo.PreferredHeight, combo.Height);
    }
}
