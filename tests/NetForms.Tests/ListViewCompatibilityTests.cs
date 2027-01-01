using NetForms.Platform;
using System.Runtime.Serialization;
using Xunit;

namespace NetForms.Tests;

public sealed class ListViewCompatibilityTests
{
    private static Point Center(Rectangle r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);

    [Fact]
    public void CheckedCollectionsRemainLiveAcrossInsertsChecksAndRemovals()
    {
        TestPlatform.Install();
        using var list = new ListView();
        var items = list.CheckedItems;
        var indices = list.CheckedIndices;
        var first = list.Items.Add("One");
        first.Name = "first";
        first.Checked = true;
        Assert.Empty(items);
        Assert.True(indices.Contains(0));
        list.CheckBoxes = true;
        Assert.Same(items, list.CheckedItems);
        Assert.Same(first, items["FIRST"]);
        Assert.True(items.ContainsKey("first"));
        Assert.Equal(0, items.IndexOfKey("FIRST"));
        var second = list.Items.Insert(0, "Two");
        Assert.Equal(1, Assert.Single(indices));
        second.Checked = true;
        Assert.Equal(new[] { second, first }, items);
        first.Checked = false;
        Assert.Same(second, Assert.Single(items));
        list.Items.Remove(second);
        Assert.Empty(indices);
        Assert.Throws<ArgumentOutOfRangeException>(() => items[0]);
    }

    [Fact]
    public void OwnerDrawCanDeferJustOneSubItemToTheDefaultRenderer()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(280, 150) };
        var list = new ListView { View = View.Details, Dock = DockStyle.Fill, OwnerDraw = true };
        list.Columns.Add("Left", 100);
        list.Columns.Add("Right", 100);
        var item = list.Items.Add("Custom");
        item.BackColor = Color.Gold;
        item.UseItemStyleForSubItems = false;
        item.SubItems.AddRange(["Default"], Color.Green, Color.Coral, list.Font);
        var rectangles = new Rectangle[2];
        list.DrawColumnHeader += (_, e) => { e.DrawBackground(); e.DrawText(); };
        list.DrawItem += (_, e) => { e.DrawBackground(); e.DrawFocusRectangle(); };
        list.DrawSubItem += (_, e) =>
        {
            rectangles[e.ColumnIndex] = e.Bounds;
            if (e.ColumnIndex == 1) { e.DrawDefault = true; return; }
            e.DrawBackground();
            e.DrawFocusRectangle(e.Bounds);
            e.DrawText(TextFormatFlags.SingleLine);
        };
        form.Controls.Add(list);
        form.Show();
        using var image = platform.Windows.Last().Paint();
        Assert.All(rectangles, rect => Assert.False(rect.IsEmpty));
        Assert.Equal(Color.Gold.ToArgb(), image.GetPixel(rectangles[0].Right - 5, rectangles[0].Top + 2).ToArgb());
        Assert.Equal(Color.Coral.ToArgb(), image.GetPixel(rectangles[1].Right - 5, rectangles[1].Top + 2).ToArgb());
    }

    private sealed class RestoredItem(SerializationInfo info) : ListViewItem(info, default);

    [Fact]
    public void ItemSerializationRoundTripsContentAndStylesWithoutMovingTheOriginalSubItem()
    {
        TestPlatform.Install();
        var original = new ListViewItem("Row", "image") { Checked = true, BackColor = Color.Aqua, UseItemStyleForSubItems = false };
        var child = original.SubItems.Add("Cell", Color.Blue, Color.Lime, original.Font);
#pragma warning disable SYSLIB0050 // Read the WinForms serialization contract directly. No binary formatter is used.
        var info = new SerializationInfo(typeof(ListViewItem), new FormatterConverter());
        ((ISerializable)original).GetObjectData(info, default);
#pragma warning restore SYSLIB0050
        Assert.Equal(2, info.GetInt32("SubItemCount"));
        Assert.Equal("image", info.GetString("ImageKey"));
        var restored = new RestoredItem(info);
        Assert.Equal("Row", restored.Text);
        Assert.True(restored.Checked);
        Assert.False(restored.UseItemStyleForSubItems);
        Assert.Equal(Color.Aqua, restored.BackColor);
        Assert.Equal(Color.Lime, restored.SubItems[1].BackColor);
        Assert.Same(restored, restored.SubItems[1].Owner);
        Assert.Same(original, child.Owner);
    }

    [Fact]
    public void VirtualViewRequestsOnlyItsViewportAndSelectsAMillionItemsByIndex()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(360, 200) };
        var view = new ListView { View = View.Details, Dock = DockStyle.Fill, VirtualListSize = 1_000_000, VirtualMode = true };
        view.Columns.Add("Name", 200);
        view.Columns.Add("Index", 100);
        var requests = new List<int>();
        var cache = new List<(int First, int Last)>();
        var ranges = new List<(int First, int Last, bool Selected)>();
        view.RetrieveVirtualItem += (_, e) =>
        {
            requests.Add(e.ItemIndex);
            e.Item = new ListViewItem(new[] { "Name " + e.ItemIndex, e.ItemIndex.ToString() });
        };
        view.CacheVirtualItems += (_, e) => cache.Add((e.StartIndex, e.EndIndex));
        view.VirtualItemsSelectionRangeChanged += (_, e) => ranges.Add((e.StartIndex, e.EndIndex, e.IsSelected));
        Assert.Equal(1_000_000, view.Items.Count);
        Assert.Empty(requests);
        form.Controls.Add(view);
        form.Show();
        var window = platform.Windows.Last();
        view.Focus();
        view.TopItem = view.Items[900_000];
        requests.Clear();
        using var bitmap = window.Paint();
        Assert.NotEmpty(cache);
        Assert.Equal(900_000, cache[^1].First);
        Assert.InRange(requests.Count, 1, 15);
        Assert.All(requests, index => Assert.InRange(index, cache[^1].First, cache[^1].Last));
        Assert.Equal(900_000, view.TopItem?.Index);
        Assert.Equal(900_000, view.GetItemAt(6, view.HeaderHeight + 5)?.Index);
        var selected = view.SelectedIndices;
        window.Click(Center(view.GetItemRect(900_001)));
        Assert.True(view.Items[900_001].Selected);
        Assert.True(view.Items[900_001].Focused);
        Assert.Equal(900_001, Assert.Single(selected));
        requests.Clear();
        window.Host.KeyDown((int)Keys.A, InputModifiers.Control);
        window.Host.KeyUp((int)Keys.A, InputModifiers.Control);
        Assert.Equal(1_000_000, selected.Count);
        Assert.Equal(999_999, selected[999_999]);
        Assert.Contains((0, 999_999, true), ranges);
        Assert.Empty(requests);
        selected.Remove(23);
        Assert.False(selected.Contains(23));
        Assert.Equal(24, selected[23]);
        selected.Add(23);
        Assert.Equal(23, selected[23]);
        view.VirtualListSize = 35;
        Assert.Equal(35, selected.Count);
        Assert.Null(view.FocusedItem);
        selected.Clear();
        Assert.Empty(selected);
        Assert.Equal((0, 34, false), ranges[^1]);
    }

    [Fact]
    public void VirtualViewDelegatesSearchAndChecksInvalidOperations()
    {
        TestPlatform.Install();
        using var view = new ListView { View = View.Details, VirtualMode = true, VirtualListSize = 100 };
        Assert.Throws<InvalidOperationException>(() => view.Items[0]);
        Assert.Throws<InvalidOperationException>(() => view.Items.Add("stored"));
        Assert.Throws<InvalidOperationException>(() => view.Items.GetEnumerator());
        Assert.Throws<InvalidOperationException>(() => view.SelectedItems.Count);
        Assert.Throws<InvalidOperationException>(() => view.Sort());
        Assert.Throws<NotSupportedException>(() => view.View = View.Tile);
        Assert.Throws<ArgumentException>(() => view.VirtualListSize = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => view.Items[100]);
        view.RetrieveVirtualItem += (_, e) => e.Item = new ListViewItem("result " + e.ItemIndex);
        view.SearchForVirtualItem += (_, e) =>
        {
            Assert.True(e.IsTextSearch);
            Assert.False(e.IsPrefixSearch);
            Assert.True(e.IncludeSubItemsInSearch);
            Assert.Equal(5, e.StartIndex);
            Assert.Equal("term", e.Text);
            e.Index = 17;
        };
        var item = view.FindItemWithText("term", true, 5, false);
        Assert.Equal("result 17", item?.Text);
        Assert.Equal(17, item?.Index);
        Assert.Same(view, item?.ListView);
        view.VirtualMode = false;
        Assert.Empty(view.Items);
        view.Items.Add("stored");
        Assert.Throws<InvalidOperationException>(() => view.VirtualMode = true);
    }

    [Fact]
    public void ColumnReorderingAffectsHeaderItemAndSubItemHitTestingAndOwnerDraw()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(350, 180) };
        var list = new ListView { View = View.Details, Dock = DockStyle.Fill, AllowColumnReorder = true, OwnerDraw = true };
        var a = new ColumnHeader { Text = "A", Width = 90, DisplayIndex = 2 };
        var b = new ColumnHeader { Text = "B", Width = 100, DisplayIndex = 0 };
        var c = new ColumnHeader { Text = "C", Width = 120, DisplayIndex = 1 };
        list.Columns.AddRange(a, b, c);
        var item = list.Items.Add(new ListViewItem(new[] { "one", "two", "three" }));
        var drawn = new List<(int, Rectangle)>();
        list.DrawSubItem += (_, e) => drawn.Add((e.ColumnIndex, e.Bounds));
        form.Controls.Add(list);
        form.Show();
        var window = platform.Windows.Last();
        using var bitmap = window.Paint();
        Assert.Equal(new[] { 1, 2, 0 }, drawn.Select(v => v.Item1));
        var second = item.SubItems[1].Bounds;
        var third = item.SubItems[2].Bounds;
        Assert.Equal(second.Right, third.Left);
        Assert.Equal(third.Right, item.SubItems[0].Bounds.Left);
        Assert.Equal(second, drawn[0].Item2);
        Assert.Equal("two", list.HitTest(Center(second)).SubItem?.Text);
        Assert.Same(item.SubItems[2], item.GetSubItemAt(third.Left + 2, third.Top + 2));
        Assert.Equal(0, a.Index);
        int attempts = 0;
        list.ColumnReordered += (_, e) =>
        {
            Assert.Same(a, e.Header);
            Assert.Equal((2, 0), (e.OldDisplayIndex, e.NewDisplayIndex));
            e.Cancel = ++attempts == 1;
        };
        var from = Center(list.GetColumnHeaderBounds(0));
        var to = Center(list.GetColumnHeaderBounds(1));
        for (int i = 0; i < 2; i++)
        {
            window.Host.MouseDown(MouseButton.Left, from, 1, InputModifiers.None);
            window.Host.MouseMove(to, MouseButton.Left, InputModifiers.None);
            window.Host.MouseUp(MouseButton.Left, to, InputModifiers.None);
            Assert.Equal(i == 0 ? 2 : 0, a.DisplayIndex);
        }
        Assert.Equal("one", list.HitTest(Center(second)).SubItem?.Text);
        list.RightToLeft = RightToLeft.Yes;
        list.RightToLeftLayout = true;
        Assert.True(item.SubItems[0].Bounds.X > item.SubItems[2].Bounds.X);
        list.Columns.Remove(b);
        Assert.Equal(-1, b.DisplayIndex);
        Assert.Equal(1, c.DisplayIndex);
        Assert.Throws<ArgumentOutOfRangeException>(() => c.DisplayIndex = 2);
    }

    [Fact]
    public void ExpandedGroupsShowTaskLinksAndHideOnlyTheirOwnItemsWhenCollapsed()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(350, 240) };
        var list = new ListView { View = View.Details, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill };
        list.Columns.Add("Items", 350);
        var group = list.Groups.Add("group", "Group");
        group.Subtitle = "Description";
        group.TaskLink = "Action";
        group.Footer = "Footer";
        group.CollapsedState = ListViewGroupCollapsedState.Expanded;
        var first = list.Items.Add(new ListViewItem("first", group));
        var second = list.Items.Add("second");
        form.Controls.Add(list);
        form.Show();
        var window = platform.Windows.Last();
        int task = -1;
        int collapsed = -1;
        list.GroupTaskLinkClick += (_, e) => task = e.GroupIndex;
        list.GroupCollapsedStateChanged += (_, e) => collapsed = e.GroupIndex;
        var original = second.Bounds;
        using var image = window.Paint();
        window.Click(new Point(334, list.HeaderHeight + 10));
        Assert.Equal(0, task);
        window.Click(new Point(8, list.HeaderHeight + 10));
        Assert.Equal(0, collapsed);
        Assert.Equal(ListViewGroupCollapsedState.Collapsed, group.CollapsedState);
        Assert.Equal(Rectangle.Empty, first.Bounds);
        Assert.True(second.Bounds.Y < original.Y);
        group.CollapsedState = ListViewGroupCollapsedState.Expanded;
        Assert.Equal(original, second.Bounds);
        Assert.Same(first, list.GetItemAt(first.Bounds.X + 2, first.Bounds.Y + 2));
    }

    [Fact]
    public void IconsCanBePlacedLocatedAndMarkedForInsertion()
    {
        TestPlatform.Install();
        using var list = new ListView { Size = new Size(480, 260), View = View.LargeIcon, AutoArrange = false };
        var first = list.Items.Add("first");
        var second = list.Items.Add("second");
        first.Position = new Point(15, 20);
        second.Position = new Point(170, 20);
        Assert.Equal(new Point(170, 20), second.Position);
        Assert.Same(second, first.FindNearestItem(SearchDirectionHint.Right));
        Assert.Same(first, second.FindNearestItem(SearchDirectionHint.Left));
        var mark = list.InsertionMark;
        mark.Index = mark.NearestIndex(Center(second.Bounds));
        Assert.Equal(1, mark.Index);
        int left = mark.Bounds.Left;
        mark.AppearsAfterItem = true;
        Assert.Equal(left + second.Bounds.Width, mark.Bounds.Left);
        list.ArrangeIcons(ListViewAlignment.Left);
        Assert.Equal(first.Bounds.Left, second.Bounds.Left);
        Assert.True(second.Bounds.Top > first.Bounds.Top);
        list.HotTracking = true;
        Assert.True(list.HoverSelection);
        Assert.Equal(ItemActivation.OneClick, list.Activation);
        Assert.Throws<ArgumentException>(() => list.HoverSelection = false);
        list.HotTracking = false;
        list.View = View.Details;
        Assert.Throws<InvalidOperationException>(() => list.FindNearestItem(SearchDirectionHint.Left, 0, 0));
    }

    [Fact]
    public void DraggingHeaderEdgeCanBeConstrainedAndCancelled()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(350, 180) };
        var list = new ListView { View = View.Details, Dock = DockStyle.Fill };
        var column = list.Columns.Add("First", 100);
        list.Columns.Add("Second", 100);
        form.Controls.Add(list);
        form.Show();
        var window = platform.Windows.Last();
        var changes = new List<int>();
        list.ColumnWidthChanging += (_, e) =>
        {
            if (e.NewWidth > 150) e.Cancel = true;
            else e.NewWidth = Math.Min(120, e.NewWidth);
        };
        list.ColumnWidthChanged += (_, e) => changes.Add(e.ColumnIndex);
        var header = list.GetColumnHeaderBounds(0);
        var start = new Point(header.Right, header.Top + 5);
        window.Host.MouseDown(MouseButton.Left, start, 1, InputModifiers.None);
        window.Host.MouseMove(new Point(start.X + 30, start.Y), MouseButton.Left, InputModifiers.None);
        Assert.Equal(120, column.Width);
        var end = new Point(start.X + 90, start.Y);
        window.Host.MouseMove(end, MouseButton.Left, InputModifiers.None);
        window.Host.MouseUp(MouseButton.Left, end, InputModifiers.None);
        Assert.Equal(120, column.Width);
        Assert.Equal(new[] { 0 }, changes);
    }

    [Fact]
    public void GroupMembershipTracksBothSidesIndependentlyOfListOwnership()
    {
        TestPlatform.Install();
        using var list = new ListView();
        var first = list.Groups.Add("a", "One");
        var second = list.Groups.Add("b", "Two");
        var item = first.Items.Add("detached");
        Assert.Empty(list.Items);
        Assert.Same(first, item.Group);
        list.Items.Add(item);
        item.Group = second;
        Assert.Empty(first.Items);
        Assert.Same(item, Assert.Single(second.Items));
        second.Items.Remove(item);
        Assert.Null(item.Group);
        Assert.Same(item, Assert.Single(list.Items));
    }
}
