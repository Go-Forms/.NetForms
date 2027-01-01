using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using DataFormat = Avalonia.Input.DataFormat;
using DataTransfer = Avalonia.Input.DataTransfer;
using DataTransferItem = Avalonia.Input.DataTransferItem;
using NetForms.Platform;
using NetForms.Platform.Avalonia;
using Xunit;
using DataObject = System.Windows.Forms.DataObject;


namespace NetForms.Tests;

public sealed class ClipboardTests : IDisposable
{
    private readonly TestPlatform _platform = TestPlatform.Install();

    public ClipboardTests()
    {
        _platform.Clipboard = null;
        Clipboard.Clear();
    }

    public void Dispose()
    {
        Application.Platform = _platform;
        _platform.Clipboard = null;
        Clipboard.Clear();
    }

    [Fact]
    public void FormatSpecificTextAndClearingNeverReturnThePreviousTransfer()
    {
        const string html = "<b>Привет</b>";
        Clipboard.SetText(html, TextDataFormat.Html);
        Assert.True(Clipboard.ContainsText(TextDataFormat.Html));
        Assert.False(Clipboard.ContainsText());
        Assert.Equal("", Clipboard.GetText());
        Assert.Equal(html, Clipboard.GetText(TextDataFormat.Html));
        Clipboard.SetText("same", TextDataFormat.Text);
        Assert.True(Clipboard.ContainsText());
        Assert.Equal("same", Clipboard.GetText(TextDataFormat.UnicodeText));
        Assert.False(Clipboard.ContainsText(TextDataFormat.Html));

        var data = new DataObject();
        data.SetText("same");
        data.SetText(@"{\rtf1 same}", TextDataFormat.Rtf);
        Clipboard.SetDataObject(data);
        Assert.True(Clipboard.ContainsText(TextDataFormat.Rtf));
        Clipboard.SetText("same");
        Assert.False(Clipboard.ContainsText(TextDataFormat.Rtf));
        Clipboard.SetDataObject(data);
        _platform.SetClipboardText("outside");
        Assert.Equal("outside", Clipboard.GetText());
        Assert.False(Clipboard.ContainsText(TextDataFormat.Rtf));

        using var bitmap = new Bitmap(4, 4);
        Clipboard.SetImage(bitmap);
        Assert.True(Clipboard.ContainsImage());
        Clipboard.Clear();
        Assert.Null(Clipboard.GetDataObject());
        Assert.False(Clipboard.ContainsImage());
        Assert.False(Clipboard.ContainsText());
        Assert.Throws<InvalidEnumArgumentException>(() => Clipboard.GetText((TextDataFormat)35));
        Assert.Throws<InvalidEnumArgumentException>(() => Clipboard.ContainsText((TextDataFormat)(-1)));
        Assert.Throws<InvalidEnumArgumentException>(() => Clipboard.SetText("a", (TextDataFormat)80));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CopyAndCutCannotPutPasswordTextOnTheClipboard(bool masked, bool useMask)
    {
        using TextBoxBase box = masked ? new MaskedTextBox { Mask = useMask ? "00-00" : "" } : new TextBox();
        box.Text = "1234";
        if (box is MaskedTextBox mask) mask.PasswordChar = '*';
        else ((TextBox)box).PasswordChar = '*';
        var original = box.Text;
        Clipboard.SetText("unmodified");
        box.SelectAll();
        box.Copy();
        box.Cut();
        Assert.Equal(original, box.Text);
        Assert.Equal("unmodified", Clipboard.GetText());
        if (!useMask) Assert.Equal("****", box.DisplayText(box.Text));
        if (box is MaskedTextBox m) { m.PasswordChar = '\0'; m.UseSystemPasswordChar = true; }
        else { ((TextBox)box).PasswordChar = '\0'; ((TextBox)box).UseSystemPasswordChar = true; }
        box.SelectAll();
        box.Copy();
        box.Cut();
        Assert.Equal(original, box.Text);
        Assert.Equal("unmodified", Clipboard.GetText());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheHostAndKeyboardShortcutsRespectPasswordChangesWhileFocused(bool masked)
    {
        using var form = new Form();
        TextBoxBase box = masked ? new MaskedTextBox("00-00-00") : new TextBox();
        box.Text = "1234";
        form.Controls.Add(box);
        form.Show();
        var host = _platform.Windows.Last().Host;
        box.Focus();
        Assert.False(host.GetTextInputState()!.Password);
        if (box is MaskedTextBox mask) mask.UseSystemPasswordChar = true;
        else ((TextBox)box).PasswordChar = '*';
        box.SelectAll();
        var current = box.Text;
        var state = host.GetTextInputState()!;
        Assert.True(state.Password);
        Assert.Empty(state.Text);
        Assert.Equal((0, 0), (state.SelectionStart, state.SelectionEnd));
        host.SetTextInputSelection(0, 0);
        Assert.NotEqual(0, box.SelectionLength);
        Clipboard.SetText("other");
        foreach (var (key, mods) in new[]
        {
            (Keys.C, InputModifiers.Control), (Keys.X, InputModifiers.Control),
            (Keys.Insert, InputModifiers.Control), (Keys.Delete, InputModifiers.Shift)
        })
        {
            host.KeyDown((int)key, mods);
            host.KeyUp((int)key, InputModifiers.None);
            Assert.Equal(current, box.Text);
            Assert.Equal("other", Clipboard.GetText());
        }
        if (box is MaskedTextBox m)
        {
            m.Mask = "";
            Assert.Equal("1234", m.Text);
            Assert.Equal(4, m.SelectionLength);
            Assert.Equal("●●●●", m.DisplayText(m.Text));
        }
    }

    [Theory]
    [InlineData(MaskFormat.ExcludePromptAndLiterals, "123", "23")]
    [InlineData(MaskFormat.IncludePrompt, "123___", "23_")]
    [InlineData(MaskFormat.IncludeLiterals, "12-3 -", "2-3 -")]
    [InlineData(MaskFormat.IncludePromptAndLiterals, "12-3_-__", "2-3_-")]
    public void MaskedSelectionHonorsCutCopyFormatIndependentlyOfTextMaskFormat(MaskFormat format, string all, string part)
    {
        using var mask = new MaskedTextBox("00-00-00") { Text = "123", CutCopyMaskFormat = format };
        mask.SelectAll();
        mask.Copy();
        Assert.Equal(all, Clipboard.GetText());
        mask.Select(1, 5);
        Assert.Equal(part, mask.SelectedText);
        mask.Copy();
        Assert.Equal(part, Clipboard.GetText());
        mask.Select(0, 2);
        mask.SelectedText = "45";
        Assert.Equal("45-3 -", mask.Text);
        mask.Select(0, 3);
        mask.SelectedText = "";
        Assert.Equal("3 -  -", mask.Text);
    }

    [Fact]
    public void RetryUsesOnlyTheRequestedAttemptsAndOnlyForClipboardErrors()
    {
        var backend = new Transfer { Failures = 2 };
        _platform.Clipboard = backend;
        Clipboard.SetDataObject("third", copy: true, retryTimes: 2, retryDelay: 0);
        Assert.Equal(3, backend.Attempts);
        Assert.True(backend.Copy);
        Assert.Equal("third", Clipboard.GetText());
        backend.Failures = 4;
        Assert.Throws<COMException>(() => Clipboard.SetDataObject("fourth", false, 1, 0));
        Assert.Equal(5, backend.Attempts);
        Assert.Throws<ArgumentOutOfRangeException>(() => Clipboard.SetDataObject("a", true, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Clipboard.SetDataObject("a", true, 0, -1));
        backend.Error = unchecked((int)0x80004005);
        Assert.Throws<COMException>(() => Clipboard.SetDataObject("fifth", false, 5, 0));
        Assert.Equal(6, backend.Attempts);
    }

    [Fact]
    public void MultiFormatTransferCanCrossThePlatformWithoutSharingObjects()
    {
        var backend = new Transfer();
        _platform.Clipboard = backend;
        using var bitmap = new Bitmap(3, 5);
        bitmap.SetPixel(2, 1, Color.Magenta);
        using var audio = new MemoryStream([1, 2, 3, 4]) { Position = 2 };
        var source = new DataObject();
        source.SetText("label");
        source.SetText("a,b", TextDataFormat.CommaSeparatedValue);
        source.SetImage(bitmap);
        source.SetFileDropList(new StringCollection { "один.txt", "two.txt" });
        source.SetAudio(audio);
        Clipboard.SetDataObject(source, true);
        Assert.True(Clipboard.ContainsImage());
        Assert.True(Clipboard.ContainsAudio());
        Assert.True(Clipboard.ContainsFileDropList());
        Assert.Equal(0, backend.ReadValues);
        Assert.Equal("label", Clipboard.GetText());
        Assert.Equal("a,b", Clipboard.GetText(TextDataFormat.CommaSeparatedValue));
        Assert.Equal(new[] { "один.txt", "two.txt" }, Clipboard.GetFileDropList().Cast<string>());
        using var copy = Assert.IsType<Bitmap>(Clipboard.GetImage());
        Assert.NotSame(bitmap, copy);
        Assert.Equal(Color.Magenta.ToArgb(), copy.GetPixel(2, 1).ToArgb());
        using var stream = Assert.IsType<MemoryStream>(Clipboard.GetAudioStream());
        Assert.Equal(audio.ToArray(), stream.ToArray());
        Assert.Equal(2, audio.Position);
        Clipboard.SetDataAsJson("custom", new[] { "α", "β" });
        Assert.True(Clipboard.TryGetData<string[]>("custom", out var strings));
        Assert.Equal(new[] { "α", "β" }, strings);
        Clipboard.Clear();
        Assert.Null(Clipboard.GetDataObject());
    }

    private sealed class Transfer : IPlatformClipboard
    {
        public int Attempts, Failures, ReadValues;
        public int Error = unchecked((int)0x800401D0);
        public bool Copy;
        private PlatformClipboardData? _item;
        public void Write(PlatformClipboardData? data, bool copy)
        {
            Attempts++;
            if (Failures-- > 0) throw new COMException("busy", Error);
            _item = data;
            Copy = copy;
        }

        public PlatformClipboardData? Read(string? format, bool formatsOnly)
        {
            if (_item == null) return null;
            return new PlatformClipboardData
            {
                Formats = _item.Formats.Where(n => format == null || format == n).ToArray(),
                GetValue = name => { ReadValues++; return _item.GetValue!(name); }
            };
        }
    }

    [Fact]
    public void SingleViewClipboardCommandsWaitForPermissionAndIgnoreStaleSelections()
    {
        var host = new AsyncHost { SupportsNestedMessageLoops = false };
        Application.Platform = host;
        using var field = new TextBox { Text = "abc" };
        field.Select(1, 1);
        field.Copy();
        Assert.Equal("b", host.Write);
        Assert.Null(host.ClipboardText);
        host.Save = new TaskCompletionSource();
        field.Cut();
        Assert.Equal("abc", field.Text);
        host.Save.SetException(new UnauthorizedAccessException());
        Assert.Equal("abc", field.Text);
        host.Save = new TaskCompletionSource();
        field.Cut();
        host.Save.SetResult();
        Assert.Equal("ac", field.Text);
        field.Undo();
        Assert.Equal("abc", field.Text);
        field.Select(0, 1);
        field.Paste();
        field.Select(1, 2);
        host.Read.SetResult("discarded");
        Assert.Equal("abc", field.Text);
        host.Read = new TaskCompletionSource<string?>();
        field.Paste();
        host.Read.SetResult("ёж");
        Assert.Equal("aёж", field.Text);
        host.Read = new TaskCompletionSource<string?>();
        field.Paste();
        field.Dispose();
        host.Read.SetResult("too late");
        Assert.Equal("aёж", field.Text);
    }

    private sealed class AsyncHost : TestPlatform, IAsyncPlatformIO
    {
        public string? Write;
        public TaskCompletionSource? Save;
        public TaskCompletionSource<string?> Read = new();
        public Task<string?> GetClipboardTextAsync() => Read.Task;
        public Task SetClipboardTextAsync(string text)
        {
            Write = text;
            return Save?.Task ?? Task.CompletedTask;
        }
        public Task<IPlatformFile?> OpenFileAsync(IPlatformWindow? owner, FileDialogOptions options) => throw new NotSupportedException();
        public Task<IPlatformFile?> SaveFileAsync(IPlatformWindow? owner, FileDialogOptions options) => throw new NotSupportedException();
    }

    [Fact]
    public void CsvPreservesLegacyBytesWhenLosslessAndUsesUtf8ForUnrepresentableText()
    {
        var western = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        Assert.Equal(new byte[] { 0xE9, 0x2C, 0x42 }, TransferFormats.EncodeCsv("é,B", western));
        const string text = "ёж,東京,😀";
        var encoded = TransferFormats.EncodeCsv(text, western);
        Assert.True(encoded.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        Assert.Equal(text, TransferFormats.Decode("Csv", [.. encoded, 0], "Csv"));
        Assert.Equal(Encoding.UTF8.GetBytes(text), TransferFormats.EncodeCsv(text, Encoding.UTF8));
        Assert.Equal(text, TransferFormats.Decode("Csv", Encoding.UTF8.GetBytes(text), "text/csv; charset=utf-8"));
        Assert.Same(encoded, TransferFormats.Encode("Csv", encoded));
    }

    [Fact]
    public void AvaloniaTransferCarriesGridTextCsvAndHtmlTogetherAndReadsOtherApps()
    {
        var memory = new MemoryClipboard();
        _platform.Clipboard = memory;
        using var grid = new DataGridView
        {
            ColumnCount = 2, AllowUserToAddRows = false,
            ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText
        };
        grid.Rows.Add("ёж", "B");
        grid.SelectAll();
        Clipboard.SetDataObject(grid.GetClipboardContent()!, true);
        Assert.True(memory.Flushed);
        var item = Assert.IsType<DataTransfer>(memory.Data);
        Assert.Equal("ёж\tB", Avalonia.Input.DataTransferExtensions.TryGetText(item));
        Assert.Contains(item.Formats, f => f.Identifier is "HTML Format" or "text/html" or "public.html");
        Assert.Contains(item.Formats, f => f.Identifier is "Csv" or "text/csv" or "public.comma-separated-values-text");
        Assert.Contains("ёж", Clipboard.GetText(TextDataFormat.Html));
        Assert.Equal("ёж,B", Clipboard.GetText(TextDataFormat.CommaSeparatedValue));
        var external = new DataTransfer();
        var values = DataTransferItem.CreateText("other");
        values.Set(DataFormat.CreateBytesPlatformFormat("text/html;charset=utf-8"), Encoding.UTF8.GetBytes("<p>внешний</p>"));
        values.Set(DataFormat.CreateBytesPlatformFormat("text/csv;charset=utf-8"), Encoding.UTF8.GetBytes("внешний,東京"));
        values.Set(DataFormat.CreateBytesPlatformFormat("text/rtf"), Encoding.UTF8.GetBytes(@"{\rtf1 external}"));
        external.Add(values);
        var drag = DragDropManager.ToDataObject(FormSurface.ReadDragData(external));
        Assert.Equal("other", drag.GetText());
        Assert.Equal("<p>внешний</p>", drag.GetText(TextDataFormat.Html));
        Assert.Equal("внешний,東京", drag.GetText(TextDataFormat.CommaSeparatedValue));
        Assert.Equal(@"{\rtf1 external}", drag.GetText(TextDataFormat.Rtf));
        memory.External = external;
        var content = Clipboard.GetDataObject()!;
        Assert.Equal("other", content.GetData(DataFormats.Text));
        Assert.Equal("<p>внешний</p>", content.GetData(DataFormats.Html));
        Assert.Equal("внешний,東京", content.GetData(DataFormats.CommaSeparatedValue));
        Assert.Equal(@"{\rtf1 external}", content.GetData(DataFormats.Rtf));
        Clipboard.SetDataAsJson("application/x-test-values", new[] { "one", "два" });
        Assert.True(Clipboard.TryGetData<string[]>("application/x-test-values", out var strings));
        Assert.Equal(new[] { "one", "два" }, strings);
        Assert.False(Clipboard.TryGetData<int>("application/x-test-values", out _));
        Clipboard.SetAudio([0, 0x80, 0xFF]);
        Assert.False(Clipboard.TryGetData<int[]>(DataFormats.WaveAudio, out _));
        Clipboard.Clear();
        Assert.Null(memory.Data);
    }

    private sealed class MemoryClipboard : IPlatformClipboard
    {
        public DataTransfer? Data, External;
        public bool Flushed;

        public void Write(PlatformClipboardData? data, bool copy)
        {
            ((IDisposable?)Data)?.Dispose();
            ((IDisposable?)External)?.Dispose();
            Flushed = copy;
            External = null;
            Data = data == null ? null : DesktopClipboard.CreateTransferAsync(data, () => null).GetAwaiter().GetResult();
        }

        public PlatformClipboardData? Read(string? format, bool formatsOnly) => (External ?? Data) is { } transfer
            ? DesktopClipboard.ReadTransferAsync(transfer, format, formatsOnly).GetAwaiter().GetResult()
            : null;
    }
}
