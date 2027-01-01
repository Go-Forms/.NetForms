using System.ComponentModel;
using System.Drawing.Imaging;
using System.Globalization;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public class TextAndServiceTests
{
    private sealed class Links : LinkLabel
    {
        public Link? Hit(Point point) => PointInLink(point.X, point.Y);
    }

    [Fact]
    public void TextBreaksKeepTheSourceOffsetAndDoNotSplitTextElements()
    {
        TestPlatform.Install();
        var font = Control.DefaultFont;
        var lines = TextLayout.Break("A📁e\u0301👨‍👦\r\n\nЯ", font, 1, true);
        Assert.Equal(new[] { "A", "📁", "e\u0301", "👨‍👦", "", "Я" }, lines.Select(line => line.Text));
        Assert.Equal(new[] { 0, 1, 3, 5, 12, 13 }, lines.Select(line => line.Start));
        var width = TextLayout.MeasureWidth(font, "abc ");
        lines = TextLayout.Break("abc    def\r\nghi", font, width, true);
        Assert.Equal(new[] { "abc", "def", "ghi" }, lines.Select(line => line.Text));
        Assert.Equal(new[] { 0, 7, 12 }, lines.Select(line => line.Start));
        Assert.Equal("…", TextLayout.Ellipsize("👨‍👦Test", font, TextLayout.MeasureWidth(font, "👨…") + 0.1f));
    }

    [Fact]
    public void WrappedLinksHitThePaintedTextAfterAlignmentMnemonicsAndResizing()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(212, 164) };
        var label = new Links
        {
            AutoSize = false, Padding = new Padding(6), Size = form.ClientSize, BorderStyle = BorderStyle.FixedSingle,
            Text = "📁 &Файл && окно\r\nИзменить подпись", TextAlign = ContentAlignment.BottomRight,
            BackColor = Color.White, ForeColor = Color.Black, LinkColor = Color.Blue, VisitedLinkColor = Color.Red
        };
        var elements = StringInfo.ParseCombiningCharacters(label.Text);
        var first = label.Links.Add(Array.IndexOf(elements, label.Text.IndexOf("Файл", StringComparison.Ordinal)), 4);
        var second = label.Links.Add(Array.IndexOf(elements, label.Text.IndexOf("Изменить", StringComparison.Ordinal)), -1);
        second.Visited = true;
        form.Controls.Add(label);
        form.Show();
        var window = platform.Windows.Last();
        var clicked = new List<LinkLabel.Link?>();
        label.LinkClicked += (_, e) => clicked.Add(e.Link);
        Point Find(Bitmap bmp, bool red)
        {
            for (int y = bmp.Height - 1; y >= 0; y--)
            for (int x = 0; x < bmp.Width; x++)
            {
                var pixel = bmp.GetPixel(x, y);
                if (red ? pixel.R - pixel.B > 160 : pixel.B - pixel.R > 160) return new Point(x, y);
            }
            throw new InvalidOperationException("The link was not drawn.");
        }

        using var before = window.Paint();
        var a = Find(before, false);
        var b = Find(before, true);
        Assert.True(a.Y < b.Y && b.Y > 120);
        Assert.Null(label.Hit(new Point(10, 10)));
        Assert.Same(first, label.Hit(a));
        Assert.Same(second, label.Hit(b));
        window.Click(a);
        window.Click(b);
        label.Width = 80;
        label.TextAlign = ContentAlignment.TopCenter;
        using var after = window.Paint();
        var wrapped = Find(after, true);
        Assert.False(label.ClientRectangle.Contains(b));
        Assert.Null(label.Hit(b));
        Assert.Same(second, label.Hit(wrapped));
        window.Click(wrapped);
        second.Enabled = false;
        window.Click(wrapped);
        Assert.Same(second, label.Hit(wrapped));
        Assert.Equal(new[] { first, second, second }, clicked);
    }

    [Fact]
    public void FocusMovesBetweenEnabledLinksBeforeLeavingTheControl()
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        var links = new LinkLabel { Text = "One Two Three", TabIndex = 0 };
        var next = new Button { TabIndex = 1, Top = 45 };
        var a = links.Links.Add(0, 3);
        links.Links.Add(4, 3).Enabled = false;
        var c = links.Links.Add(8, 5);
        var clicks = new List<LinkLabel.Link?>();
        links.LinkClicked += (_, e) => clicks.Add(e.Link);
        form.Controls.AddRange([links, next]);
        form.Show();
        links.Focus();
        var host = platform.Windows.Last().Host;
        void Key(Keys key, InputModifiers modifiers = InputModifiers.None)
        {
            host.KeyDown((int)key, modifiers);
            host.KeyUp((int)key, modifiers);
        }
        Key(Keys.Tab);
        Assert.True(links.Focused);
        Key(Keys.Enter);
        Key(Keys.Left);
        Key(Keys.Space);
        Key(Keys.Right);
        Key(Keys.Enter);
        Key(Keys.Tab);
        Assert.True(next.Focused);
        Key(Keys.Tab, InputModifiers.Shift);
        Key(Keys.Enter);
        Assert.Equal(new[] { c, a, c, c }, clicks);
    }

    [Fact]
    public void BoldDayMasksIncludeAdjacentMonthsAndRepeatingDates()
    {
        TestPlatform.Install();
        using var calendar = new MonthCalendar();
        calendar.SetDate(new DateTime(2020, 1, 1));
        calendar.SetCalendarDimensions(4, 3);
        Assert.Null(calendar.GetDayState());
        calendar.MonthlyBoldedDates = [new DateTime(2001, 1, 31)];
        calendar.AnnuallyBoldedDates = [new DateTime(2000, 1, 2), new DateTime(2000, 2, 29)];
        calendar.BoldedDates = [new DateTime(2020, 12, 7, 10, 45, 50), DateTime.MaxValue];
        var state = calendar.GetDayState()!;
        Assert.Equal(new DateTime(2019, 12, 1), state.StartDate);
        Assert.Equal(14, state.Size);
        Assert.True(state.IsBold(new DateTime(2019, 12, 31)));
        Assert.True(state.IsBold(new DateTime(2020, 1, 2)));
        Assert.True(state.IsBold(new DateTime(2021, 1, 2)));
        Assert.True(state.IsBold(new DateTime(2020, 2, 29)));
        Assert.True(state.IsBold(new DateTime(2020, 12, 7)));
        Assert.False(state.IsBold(new DateTime(2020, 11, 7)));
        Assert.False(state.IsBold(new DateTime(2019, 11, 30)));
        calendar.RemoveAllBoldedDates();
        Assert.False(calendar.GetDayState()!.IsBold(new DateTime(2020, 12, 7)));
    }

    private sealed class Reader(PictureBox picture, byte[] png) : ISite, IFileReaderService
    {
        public IComponent Component => picture;
        public IContainer? Container => null;
        public bool DesignMode => false;
        public string? Name { get; set; }
        public List<string> Requests { get; } = new();
        public MemoryStream? Opened { get; private set; }
        public object? GetService(Type type) => type == typeof(IFileReaderService) ? this : null;
        public Stream OpenFileFromSource(string relativePath)
        {
            Requests.Add(relativePath);
            return Opened = new MemoryStream(png, false);
        }
    }

    [Fact]
    public async Task RelativeImagesCanBeReadFromTheDesignSiteAndStreamsAreReleased()
    {
        TestPlatform.Install();
        using var buffer = new MemoryStream();
        using var image = new Bitmap(15, 23);
        image.SetPixel(4, 5, Color.Red);
        image.Save(buffer, ImageFormat.Png);
        using var picture = new PictureBox();
        var reader = new Reader(picture, buffer.ToArray());
        picture.Site = reader;
        picture.Load("design/red.png");
        using var sync = Assert.IsType<Bitmap>(picture.Image);
        Assert.Equal(Color.Red.ToArgb(), sync.GetPixel(4, 5).ToArgb());
        Assert.False(reader.Opened!.CanRead);
        var completion = new TaskCompletionSource<AsyncCompletedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        picture.LoadCompleted += (_, e) => completion.TrySetResult(e);
        picture.LoadAsync("design/second.png");
        Assert.Null((await completion.Task.WaitAsync(TimeSpan.FromSeconds(10))).Error);
        using var loaded = picture.Image;
        Assert.Equal(image.Size, loaded!.Size);
        Assert.False(reader.Opened!.CanRead);
        Assert.Throws<FileNotFoundException>(() => picture.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".png")));
        Assert.Equal(new[] { "design/red.png", "design/second.png" }, reader.Requests);
    }

    private sealed class AsyncPanel : Panel, IAsyncDropTarget
    {
        public List<IDataObject?> Snapshots { get; } = new();
        public void OnAsyncDragDrop(DragEventArgs e) => Snapshots.Add(e.Data);
    }

    [Fact]
    public void ExternalDropRetainsAnIndependentSnapshotForAnAsyncTarget()
    {
        var platform = TestPlatform.Install();
        using var form = new Form();
        var panel = new AsyncPanel { Dock = DockStyle.Fill, AllowDrop = true };
        int syncDrops = 0;
        panel.DragDrop += (_, _) => syncDrops++;
        panel.DragEnter += (_, e) => e.Effect = DragDropEffects.Copy;
        form.Controls.Add(panel);
        form.Show();
        var host = platform.Windows.Last().Host;
        foreach (var value in new[] { "first", "second" })
            Assert.Equal(PlatformDragEffects.Copy, host.Drop(new Point(10, 10), new PlatformDragData { Text = value },
                PlatformDragEffects.Copy, InputModifiers.None));
        Assert.Equal(0, syncDrops);
        Assert.Equal(new[] { "first", "second" }, panel.Snapshots.Select(s => s!.GetData(DataFormats.Text)));
    }
}
