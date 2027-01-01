using System.ComponentModel;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class CursorTests
{
    internal static byte[] MakeCursor()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(new byte[] { 0, 0, 2, 0, 1, 0, 16, 16, 0, 0, 3, 0, 5, 0 });
        writer.Write(40 + 16 * 16 * 4 + 16 * 4);
        writer.Write(22);
        writer.Write(40);
        writer.Write(16);
        writer.Write(32); // XOR bitmap and AND mask.
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write(new byte[24]);
        for (int i = 0; i < 256; i++) writer.Write(i % 16 == 3 ? 0xff0000ffu : 0xffff0000u);
        writer.Write(new byte[64]);
        return buffer.ToArray();
    }

    [Fact]
    public void CursorRetainsSourceBytesAndHotSpotAndDrawsTheImage()
    {
        var bytes = MakeCursor();
        var converter = TypeDescriptor.GetConverter(typeof(Cursor));
        using var stream = new MemoryStream(bytes);
        using var cursor = new Cursor(stream);
        Assert.True(stream.CanRead);
        Assert.NotEqual(Cursors.Default, cursor);
        Assert.Equal(new Point(3, 5), cursor.HotSpot);
        Assert.Equal(new Size(32, 32), cursor.Size);
        Assert.Equal(bytes, (byte[])converter.ConvertTo(cursor, typeof(byte[]))!);
        using var copy = Assert.IsType<Cursor>(converter.ConvertFrom(bytes));
        using var surface = new Bitmap(50, 50);
        using var g = Graphics.FromImage(surface);
        copy.Draw(g, new Rectangle(3, 4, 32, 32));
        Assert.Equal(Color.Red.ToArgb(), surface.GetPixel(24, 23).ToArgb());
        Assert.Equal(0, surface.GetPixel(36, 36).A);
        Assert.Throws<FormatException>(() => converter.ConvertTo(cursor, typeof(string)));
        Assert.Throws<FormatException>(() => converter.ConvertTo(Cursors.Default, typeof(byte[])));
        Assert.Throws<ArgumentException>(() => converter.ConvertFrom(bytes[..30]));
    }

    [Fact]
    public void WindowChangesBetweenAnImageAHiddenPointerAndSystemNames()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(200, 120) };
        using var cursor = new Cursor(new MemoryStream(MakeCursor()));
        form.Controls.Add(new Panel { Bounds = new Rectangle(10, 10, 100, 100), Cursor = cursor });
        form.Show();
        var window = platform.Windows.Last();
        window.Host.MouseMove(new Point(35, 38), MouseButton.None, InputModifiers.None);
        Assert.Equal(new Point(3, 5), window.CursorHotSpot);
        Assert.NotNull(window.CursorPng);
        using var image = Image.FromStream(new MemoryStream(window.CursorPng!));
        Assert.Equal(cursor.Size, image.Size);
        Cursor.Hide();
        Cursor.Hide();
        try
        {
            Cursor.Show();
            Assert.Equal("None", window.CursorName);
            Assert.Null(window.CursorPng);
        }
        finally { Cursor.Show(); }
        Assert.NotNull(window.CursorPng);
        window.Host.MouseMove(new Point(145, 38), MouseButton.None, InputModifiers.None);
        Assert.Equal("Default", window.CursorName);
        Assert.Null(window.CursorPng);
    }

    [Fact]
    public void WindowsHandlesCanBeCopiedBorrowedAndReleasedIndependently()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.NotEqual(IntPtr.Zero, Cursors.Arrow.Handle);
        Assert.Equal(Cursors.Arrow, Cursors.Default);
        using (var borrowed = new Cursor(Cursors.Arrow.Handle)) Assert.Equal(Cursors.Arrow, borrowed);
        using var original = new Cursor(new MemoryStream(MakeCursor()));
        IntPtr copy = original.CopyHandle();
        Assert.NotEqual(IntPtr.Zero, copy);
        try
        {
            original.Dispose();
            using var borrowed = new Cursor(copy);
            Assert.Equal(new Point(3, 5), borrowed.HotSpot);
        }
        finally { Assert.True(WindowsBitmap.DestroyIcon(copy)); }
    }
}
