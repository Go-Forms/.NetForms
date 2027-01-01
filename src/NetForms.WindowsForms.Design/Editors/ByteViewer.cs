using System.IO;
using System.Text;

namespace System.ComponentModel.Design;

public enum DisplayMode { Hexdump = 1, Ansi, Unicode, Auto }

/// <summary>Scrollable hex and text view. Only visible rows are formatted.</summary>
public class ByteViewer : TableLayoutPanel
{
    private readonly VScrollBar _scroll = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Font _mono = new(FontFamily.GenericMonospace, 9);
    private DisplayMode _mode = DisplayMode.Hexdump;
    private DisplayMode _actual = DisplayMode.Hexdump;
    private int _first;
    private byte[] _bytes = [];
    private bool _updating;
    private int RowHeight => _mono.Height + 2;
    private int VisibleRows => Math.Max(1, (ClientSize.Height - 8) / RowHeight);
    private int RowWidth => _actual == DisplayMode.Hexdump ? 16 : _actual == DisplayMode.Unicode ? 128 : 64;
    private int Rows => _bytes.Length == 0 ? 0 : (_bytes.Length - 1) / RowWidth + 1;
    private int Last => Math.Max(0, Rows - VisibleRows);

    public ByteViewer()
    {
        SuspendLayout();
        ColumnCount = 2;
        RowCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SystemInformation.VerticalScrollBarWidth));
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.WindowText;
        Size = new Size(640, 280);
        Controls.Add(_scroll, 1, 0);
        _scroll.ValueChanged += ScrollChanged;
        ResumeLayout(true);
        UpdateScroll();
    }

    public virtual byte[] GetBytes() => _bytes;
    public virtual void SetBytes(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        _bytes = bytes;
        _first = 0;
        UpdateMode();
    }
    public virtual void SetFile(string path) => SetBytes(File.ReadAllBytes(path));
    public virtual void SaveToFile(string path) => File.WriteAllBytes(path, GetBytes());
    public virtual DisplayMode GetDisplayMode() => _mode;
    public virtual void SetDisplayMode(DisplayMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new InvalidEnumArgumentException(nameof(mode), (int)mode, typeof(DisplayMode));
        int offset = _first * RowWidth;
        _mode = mode;
        UpdateMode();
        SetStartLine(offset / RowWidth);
    }

    private void UpdateMode()
    {
        _actual = _mode == DisplayMode.Auto ? Detect(_bytes.AsSpan(0, Math.Min(_bytes.Length, 512))) : _mode;
        UpdateScroll();
        Invalidate();
    }

    private static DisplayMode Detect(ReadOnlySpan<byte> prefix)
    {
        if (prefix.Length >= 2 && ((prefix[0] == 255 && prefix[1] == 254) || (prefix[0] == 254 && prefix[1] == 255)))
            return DisplayMode.Unicode;
        int zeros = 0, control = 0;
        for (int i = 0; i < prefix.Length; ++i)
        {
            if (prefix[i] == 0 && (i & 1) == 1) zeros++;
            if (prefix[i] < 32 && prefix[i] is not (9 or 10 or 13)) control++;
        }
        if (zeros > prefix.Length / 4) return DisplayMode.Unicode;
        return prefix.IsEmpty || control > prefix.Length / 10 ? DisplayMode.Hexdump : DisplayMode.Ansi;
    }

    public virtual void SetStartLine(int line)
    {
        _first = Math.Clamp(line, 0, Last);
        UpdateScroll();
        Invalidate();
    }

    private void UpdateScroll()
    {
        if (_scroll == null || _mono == null || _updating) return;
        _updating = true;
        try
        {
            _first = Math.Clamp(_first, 0, Last);
            _scroll.Maximum = Math.Max(0, Rows - 1);
            _scroll.LargeChange = VisibleRows;
            _scroll.Enabled = Last > 0;
            _scroll.Value = _first;
        }
        finally { _updating = false; }
    }

    protected virtual void ScrollChanged(object? source, EventArgs e)
    {
        if (!_updating) SetStartLine(_scroll.Value);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        UpdateScroll();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        SetStartLine(_first - 3 * Math.Sign(e.Delta));
        base.OnMouseWheel(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int next = e.KeyCode switch
        {
            Keys.Up => _first - 1, Keys.Down => _first + 1,
            Keys.PageUp => _first - VisibleRows, Keys.PageDown => _first + VisibleRows,
            Keys.Home => 0, Keys.End => Last, _ => -1
        };
        if (next >= 0 || e.KeyCode is Keys.PageUp or Keys.Up)
        {
            SetStartLine(next);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int width = Math.Max(0, ClientSize.Width - _scroll.Width - 8);
        for (int i = 0; i < VisibleRows && i + _first < Rows; i++)
        {
            var bounds = new Rectangle(4, 4 + i * RowHeight, width, RowHeight);
            if (!bounds.IntersectsWith(e.ClipRectangle)) continue;
            int offset = (i + _first) * RowWidth;
            var bytes = _bytes.AsSpan(offset, Math.Min(RowWidth, _bytes.Length - offset));
            string text;
            if (_actual == DisplayMode.Hexdump)
            {
                var buffer = new StringBuilder(80);
                buffer.Append(offset.ToString("X8")).Append("  ");
                for (int j = 0; j < 16; ++j)
                {
                    if (j == 8) buffer.Append(' ');
                    buffer.Append(j < bytes.Length ? bytes[j].ToString("X2") : "  ").Append(' ');
                }
                buffer.Append(' ');
                foreach (byte value in bytes) buffer.Append(value is >= 32 and < 127 ? (char)value : '.');
                text = buffer.ToString();
            }
            else
            {
                var encoding = _actual == DisplayMode.Unicode ? _bytes.Length >= 2 && _bytes[0] == 254 && _bytes[1] == 255
                    ? Encoding.BigEndianUnicode : Encoding.Unicode : Encoding.Latin1;
                text = encoding.GetString(bytes).TrimStart('\ufeff').Replace('\0', '.').Replace('\r', ' ').Replace('\n', ' ');
            }
            TextRenderer.DrawText(e.Graphics, text, _mono, bounds, ForeColor, TextFormatFlags.NoPadding |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _scroll.ValueChanged -= ScrollChanged; _mono.Dispose(); }
        base.Dispose(disposing);
    }
}

public sealed class BinaryEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) is not { } service) return value;
        byte[] source;
        if (value is Stream stream)
        {
            if (!stream.CanSeek || !stream.CanRead) return value;
            long position = stream.Position;
            using var buffer = new MemoryStream();
            try { stream.Position = 0; stream.CopyTo(buffer); }
            finally { stream.Position = position; }
            source = buffer.ToArray();
        }
        else if (value is string text) source = Encoding.Unicode.GetBytes(text);
        else if (value is byte[] data) source = data;
        else return value;
        bool ru = EditorServices.Russian;
        using var form = new Form { Text = ru ? "Двоичные данные" : "Binary data", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(660, 350), MinimumSize = new Size(480, 250) };
        var viewer = new ByteViewer { Bounds = new Rectangle(10, 10, 640, 292),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        viewer.SetBytes((byte[])source.Clone());
        var modes = new ComboBox { Bounds = new Rectangle(10, 312, 150, 25), DropDownStyle = ComboBoxStyle.DropDownList,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        modes.Items.AddRange(ru ? ["Шестнадцатеричный", "ANSI", "Юникод", "Авто"] : ["Hexadecimal", "ANSI", "Unicode", "Auto"]);
        modes.SelectedIndexChanged += (_, _) => viewer.SetDisplayMode((DisplayMode)(modes.SelectedIndex + 1));
        modes.SelectedIndex = value is string ? 2 : 0;
        var load = new Button { Bounds = new Rectangle(172, 310, 100, 28), Text = ru ? "Загрузить…" : "Load…",
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left, Enabled = value is not Stream { CanWrite: false } };
        load.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog();
            if (dialog.ShowDialog(form) == DialogResult.OK) viewer.SetFile(dialog.FileName);
        };
        var save = new Button { Bounds = new Rectangle(282, 310, 100, 28), Text = ru ? "Сохранить…" : "Save…",
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        save.Click += (_, _) =>
        {
            using var dialog = new SaveFileDialog();
            if (dialog.ShowDialog(form) == DialogResult.OK) viewer.SaveToFile(dialog.FileName);
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(460, 310, 90, 28),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
        var cancel = new Button { Text = ru ? "Отмена" : "Cancel", DialogResult = DialogResult.Cancel,
            Bounds = new Rectangle(560, 310, 90, 28), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
        form.Controls.AddRange(viewer, modes, load, save, ok, cancel);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        if (service.ShowDialog(form) != DialogResult.OK) return value;
        var updated = viewer.GetBytes();
        if (updated.AsSpan().SequenceEqual(source)) return value;
        if (value is string) return Encoding.Unicode.GetString(updated);
        if (value is Stream original)
        {
            if (!original.CanWrite) return original;
            long position = original.Position;
            try
            {
                original.SetLength(updated.Length);
                original.Position = 0;
                original.Write(updated);
            }
            finally { original.Position = Math.Min(original.Length, position); }
            return original;
        }
        return updated;
    }
}
