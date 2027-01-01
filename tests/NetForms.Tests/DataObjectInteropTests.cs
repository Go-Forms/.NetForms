using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using IOleDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using Xunit;

namespace NetForms.Tests;

public sealed class DataObjectInteropTests
{
    private static FORMATETC Request(string format, TYMED medium = TYMED.TYMED_HGLOBAL) => new()
    {
        dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1,
        tymed = medium, cfFormat = (short)DataFormats.GetFormat(format).Id
    };

    [Fact]
    public void DataObjectEnumeratesOnlyAdvertisedFormatsAndTheEnumeratorClonesItsPosition()
    {
        var item = new DataObject();
        item.SetText("Форма");
        item.SetText("<p>Форма</p>", TextDataFormat.Html);
        item.SetFileDropList(new StringCollection { "sample.txt", "two.txt" });
        Assert.Same(DataFormats.GetFormat("text"), DataFormats.GetFormat("Text"));
        Assert.Equal("Форма", item.GetData(DataFormats.Text));
        Assert.DoesNotContain(DataFormats.Text, item.GetFormats());

        var ole = (IOleDataObject)item;
        var get = Request(DataFormats.UnicodeText);
        Assert.Equal(0, ole.QueryGetData(ref get));
        get.dwAspect = DVASPECT.DVASPECT_ICON;
        Assert.Equal(unchecked((int)0x8004006B), ole.QueryGetData(ref get));
        get = Request(DataFormats.Text);
        Assert.Equal(unchecked((int)0x80040064), ole.QueryGetData(ref get));
        get.tymed = TYMED.TYMED_NULL;
        Assert.Equal(unchecked((int)0x80040069), ole.QueryGetData(ref get));
        var formats = ole.EnumFormatEtc(DATADIR.DATADIR_GET);
        var buffer = new FORMATETC[2];
        var fetched = new int[1];
        Assert.Equal(0, formats.Next(2, buffer, fetched));
        Assert.Equal(2, fetched[0]);
        Assert.Equal(13, buffer[0].cfFormat);
        Assert.Equal(DataFormats.Html, DataFormats.GetFormat(buffer[1].cfFormat).Name);
        formats.Clone(out var clone);
        Assert.Equal(0, formats.Skip(2));
        Assert.Equal(1, formats.Next(2, buffer, fetched));
        Assert.Equal(1, fetched[0]);
        Assert.Equal("FileName", DataFormats.GetFormat(buffer[0].cfFormat).Name);
        Assert.Equal(0, clone.Next(1, buffer, fetched));
        Assert.Equal(15, buffer[0].cfFormat);
        Assert.Equal(0, formats.Reset());
        Assert.Equal(0, formats.Next(1, buffer, fetched));
        Assert.Equal(13, buffer[0].cfFormat);
    }

    [Fact]
    public void TransferDataThroughWindowsStorageMediaWithoutUsingTheSystemClipboard()
    {
        if (!OperatingSystem.IsWindows()) return;
        var source = new DataObject();
        source.SetText("Проверка — ёж");
        source.SetText("<p>Привет</p>", TextDataFormat.Html);
        source.SetFileDropList(new StringCollection { @"C:\Файл.txt", @"D:\Другой.txt" });
        using var bitmap = new Bitmap(4, 3);
        bitmap.SetPixel(1, 1, Color.Magenta);
        source.SetImage(bitmap);
        var result = new DataObject();
        foreach (var request in new[] { Request(DataFormats.UnicodeText), Request(DataFormats.Html),
            Request(DataFormats.FileDrop), Request(DataFormats.Bitmap, TYMED.TYMED_GDI) })
        {
            var format = request;
            ((IOleDataObject)source).GetData(ref format, out var medium);
            try
            {
                Assert.Equal(request.tymed, medium.tymed);
                Assert.NotEqual(IntPtr.Zero, medium.unionmember);
                ((IOleDataObject)result).SetData(ref format, ref medium, false);
            }
            finally { ReleaseStgMedium(ref medium); }
        }
        Assert.Equal(source.GetText(), result.GetText());
        Assert.Equal(source.GetText(TextDataFormat.Html), result.GetText(TextDataFormat.Html));
        Assert.Equal(source.GetFileDropList().Cast<string>(), result.GetFileDropList().Cast<string>());
        using var decoded = Assert.IsType<Bitmap>(result.GetImage());
        Assert.Equal(Color.Magenta.ToArgb(), decoded.GetPixel(1, 1).ToArgb());
    }

    [Fact]
    public void CallerSuppliedStorageCanBeFilledAndOwnershipTransferred()
    {
        if (!OperatingSystem.IsWindows()) return;
        var request = Request(DataFormats.UnicodeText);
        var original = new DataObject();
        original.SetText("a longer block");
        var replacement = new DataObject();
        replacement.SetText("short");
        ((IOleDataObject)original).GetData(ref request, out var storage);
        try
        {
            ((IOleDataObject)replacement).GetDataHere(ref request, ref storage);
            var result = new DataObject();
            ((IOleDataObject)result).SetData(ref request, ref storage, true);
            storage = default;
            Assert.Equal("short", result.GetText());
        }
        finally { if (storage.unionmember != IntPtr.Zero) ReleaseStgMedium(ref storage); }
    }

    [DllImport("ole32.dll")] private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
}
