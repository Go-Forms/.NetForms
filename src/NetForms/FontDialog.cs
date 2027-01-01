using System.ComponentModel;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;

namespace System.Windows.Forms;

/// <summary>
/// The font picker. Like <see cref="ColorDialog"/> this is our own form rather than a system
/// dialog, so it looks and behaves the same on Windows and Linux.
/// </summary>
[DefaultEvent("Apply")]
[DefaultProperty("Font")]
public class FontDialog : CommonDialog
{
    private Font? _font;
    private int _minSize, _maxSize;
    private Color _color;
    protected static readonly object EventApply = new();

    protected int Options =>
        0x40001 | (AllowSimulations ? 0 : 0x1000) | (AllowVectorFonts ? 0 : 0x800) |
        (AllowVerticalFonts ? 0 : 0x1000000) | (AllowScriptChange ? 0 : 0x400000) |
        (FixedPitchOnly ? 0x4000 : 0) | (FontMustExist ? 0x10000 : 0) |
        (ScriptsOnly ? 0x400 : 0) | (ShowApply ? 0x200 : 0) |
        (ShowEffects ? 0x100 : 0) | (ShowHelp ? 4 : 0);

    protected override IntPtr HookProc(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam)
    {
        if (msg == 0x0111 && ((long)wparam & 0xFFFF) == 0x402) // WM_COMMAND, Apply
            OnApply(EventArgs.Empty);
        return base.HookProc(hWnd, msg, wparam, lparam);
    }

    public FontDialog() => Reset();

    [Category("Data")]
    [Description("The font selected in the dialog box.")]
    public Font Font
    {
        get
        {
            Font font = _font ?? Control.DefaultFont;
            float size = font.SizeInPoints;
            if (size >= MinSize && (MaxSize == 0 || size <= MaxSize)) return font;
            return new Font(font.FontFamily, size < MinSize ? MinSize : MaxSize, font.Style,
                GraphicsUnit.Point, font.GdiCharSet, font.GdiVerticalFont);
        }
        set => _font = value;
    }

    internal bool ShouldSerializeFont() => !Font.Equals(Control.DefaultFont);

    [Category("Data")]
    [Description("The color selected in the dialog box.")]
    [DefaultValue(typeof(Color), "Black")]
    public Color Color { get => _color.IsEmpty ? Color.Black : _color; set => _color = value; }

    [Category("Behavior")]
    [Description("Controls whether to show a color choice.")]
    [DefaultValue(false)]
    public bool ShowColor { get; set; }

    [Category("Behavior")]
    [Description("Controls whether to show the underline, strikeout, and font color selections.")]
    [DefaultValue(true)]
    public bool ShowEffects { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether to show the Apply button.")]
    [DefaultValue(false)]
    public bool ShowApply { get; set; }

    [Category("Behavior")]
    [Description("Controls whether to show the Help button.")]
    [DefaultValue(false)]
    public bool ShowHelp { get; set; }

    [Category("Behavior")]
    [Description("Controls whether GDI font simulations are allowed.")]
    [DefaultValue(true)]
    public bool AllowSimulations { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether vector fonts can be selected.")]
    [DefaultValue(true)]
    public bool AllowVectorFonts { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether vertical fonts can be selected.")]
    [DefaultValue(true)]
    public bool AllowVerticalFonts { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether the character set of the font can be changed.")]
    [DefaultValue(true)]
    public bool AllowScriptChange { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether only fixed pitch fonts can be selected.")]
    [DefaultValue(false)]
    public bool FixedPitchOnly { get; set; }

    [Category("Behavior")]
    [Description("Controls whether to report an error if the selected font does not exist.")]
    [DefaultValue(false)]
    public bool FontMustExist { get; set; }

    [Category("Behavior")]
    [Description("Controls whether to exclude OEM and Symbol character sets.")]
    [DefaultValue(false)]
    public bool ScriptsOnly { get; set; }

    [Category("Data")]
    [Description("The minimum point size that can be Selected (or zero to disable).")]
    [DefaultValue(0)]
    public int MinSize
    {
        get => _minSize;
        set
        {
            _minSize = Math.Max(0, value);
            if (_maxSize > 0 && _maxSize < _minSize) _maxSize = _minSize;
        }
    }

    [Category("Data")]
    [Description("The maximum point size that can be Selected (or zero to disable).")]
    [DefaultValue(0)]
    public int MaxSize
    {
        get => _maxSize;
        set
        {
            _maxSize = Math.Max(0, value);
            if (_maxSize > 0 && _maxSize < _minSize) _minSize = _maxSize;
        }
    }

    [Description("Occurs when the user clicks the Apply button.")]
    public event EventHandler? Apply
    {
        add => Events.AddHandler(EventApply, value);
        remove => Events.RemoveHandler(EventApply, value);
    }

    protected virtual void OnApply(EventArgs e) => (Events[EventApply] as EventHandler)?.Invoke(this, e);

    public override void Reset()
    {
        _font = null;
        Color = Color.Black;
        ShowColor = false;
        ShowEffects = true;
        ShowApply = false;
        ShowHelp = ScriptsOnly = false;
        AllowSimulations = AllowVectorFonts = AllowVerticalFonts = AllowScriptChange = true;
        MinSize = 0;
        MaxSize = 0;
        FixedPitchOnly = false;
        FontMustExist = false;
    }

    protected override bool RunDialog(IntPtr hWndOwner)
    {
        using var form = new FontPickerForm(this);
        ConnectDialog(form);
        return form.ShowDialog(OwnerWindow) == DialogResult.OK;
    }

    public override string ToString() => base.ToString() + ", Font: " + Font;

    private sealed class FontPickerForm : Form
    {
        private static readonly float[] s_sizes = { 8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72 };

        private readonly FontDialog _owner;
        private readonly ListBox _families;
        private readonly ListBox _styles;
        private readonly ListBox _sizes;
        private readonly TextBox _familyBox;
        private readonly TextBox _styleBox;
        private readonly TextBox _sizeBox;
        private readonly CheckBox _strikeout;
        private readonly CheckBox _underline;
        private readonly Panel _sample;
        private Font _selected;
        private Color _selectedColor;
        private readonly Button? _apply;
        private bool _ownsFont;
        private static string S(string text) => SystemStrings.Get(text);

        public FontPickerForm(FontDialog owner)
        {
            _owner = owner;
            _selected = owner.Font;
            _ownsFont = !ReferenceEquals(_selected, owner._font) && !ReferenceEquals(_selected, Control.DefaultFont);
            _selectedColor = owner.Color;

            Text = S("Font");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(440, 330);

            Controls.Add(new Label { Text = S("&Font:"), Location = new Point(12, 8), AutoSize = true });
            Controls.Add(new Label { Text = S("Font st&yle:"), Location = new Point(212, 8), AutoSize = true });
            Controls.Add(new Label { Text = S("&Size:"), Location = new Point(338, 8), AutoSize = true });

            _familyBox = new TextBox { Location = new Point(12, 26), Size = new Size(190, 23), Text = _selected.Name };
            _styleBox = new TextBox { Location = new Point(212, 26), Size = new Size(118, 23), Text = StyleName(_selected.Style) };
            _sizeBox = new TextBox { Location = new Point(338, 26), Size = new Size(88, 23), Text = _selected.SizeInPoints.ToString(System.Globalization.CultureInfo.CurrentCulture) };
            Controls.Add(_familyBox);
            Controls.Add(_styleBox);
            Controls.Add(_sizeBox);

            _families = new ListBox { Location = new Point(12, 52), Size = new Size(190, 130) };
            _styles = new ListBox { Location = new Point(212, 52), Size = new Size(118, 130) };
            _sizes = new ListBox { Location = new Point(338, 52), Size = new Size(88, 130) };
            Controls.Add(_families);
            Controls.Add(_styles);
            Controls.Add(_sizes);

            foreach (var family in InstalledFamilies()) _families.Items.Add(family);
            _styles.Items.AddRange(new object[] { S("Regular"), S("Bold"), S("Italic"), S("Bold Italic") });
            foreach (var size in s_sizes)
            {
                if (owner.MinSize > 0 && size < owner.MinSize) continue;
                if (owner.MaxSize > 0 && size > owner.MaxSize) continue;
                _sizes.Items.Add(size.ToString(System.Globalization.CultureInfo.CurrentCulture));
            }

            _families.SelectedIndexChanged += (_, _) => SetFromList(_families, _familyBox);
            _styles.SelectedIndexChanged += (_, _) => SetFromList(_styles, _styleBox);
            _sizes.SelectedIndexChanged += (_, _) => SetFromList(_sizes, _sizeBox);

            _underline = new CheckBox { Text = S("&Underline"), Location = new Point(12, 190), AutoSize = true, Checked = _selected.Underline, Visible = owner.ShowEffects };
            _strikeout = new CheckBox { Text = S("Stri&keout"), Location = new Point(156, 190), AutoSize = true, Checked = _selected.Strikeout, Visible = owner.ShowEffects };
            _underline.CheckedChanged += (_, _) => Recompose();
            _strikeout.CheckedChanged += (_, _) => Recompose();
            Controls.Add(_underline);
            Controls.Add(_strikeout);

            if (owner.ShowColor)
            {
                var choose = new Button { Text = S("&Color..."), Location = new Point(338, 186), Size = new Size(88, 26) };
                choose.Click += (_, _) =>
                {
                    using var picker = new ColorDialog { Color = _selectedColor };
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    _selectedColor = picker.Color;
                    _sample!.Invalidate();
                };
                Controls.Add(choose);
            }

            _sample = new Panel
            {
                Location = new Point(12, 216),
                Size = new Size(414, 66),
                BorderStyle = BorderStyle.Fixed3D,
                BackColor = SystemColors.Window,
            };
            _sample.Paint += PaintSample;
            Controls.Add(_sample);

            var ok = new Button { Text = S("OK"), Size = new Size(80, 26), Location = new Point(ClientSize.Width - 174, ClientSize.Height - 36) };
            var cancel = new Button { Text = S("Cancel"), Size = new Size(80, 26), Location = new Point(ClientSize.Width - 90, ClientSize.Height - 36) };
            ok.Click += (_, _) =>
            {
                if (!TryCommit()) return;
                DialogResult = DialogResult.OK;
                Close();
            };
            cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            if (owner.ShowApply)
            {
                _apply = new Button { Text = S("&Apply"), Size = new Size(108, 26), Location = new Point(ClientSize.Width - 288, ClientSize.Height - 36) };
                _apply.Click += (_, _) =>
                {
                    if (TryCommit()) _owner.HookProc(Handle, 0x0111, (IntPtr)0x402, IntPtr.Zero);
                };
                Controls.Add(_apply);
            }

            if (owner.ShowHelp)
            {
                var help = new Button { Text = S("&Help"), Size = new Size(88, 26), Location = new Point(12, ClientSize.Height - 36) };
                help.Click += (_, _) => _owner.OnHelpRequest(EventArgs.Empty);
                Controls.Add(help);
            }

            SelectCurrent();
            _familyBox.TextChanged += (_, _) => Recompose();
            _styleBox.TextChanged += (_, _) => Recompose();
            _sizeBox.TextChanged += (_, _) => Recompose();
            Recompose();
        }

        private IEnumerable<string> InstalledFamilies()
        {
            var names = new List<string>();
            foreach (var family in FontFamily.Families)
            {
                if (!_owner.AllowVerticalFonts && family.Name.StartsWith('@')) continue;
                if (_owner.FixedPitchOnly && !FontResolver.Resolve(family.Name, FontStyle.Regular).IsFixedPitch) continue;
                names.Add(family.Name);
            }
            names.Sort(StringComparer.CurrentCultureIgnoreCase);
            return names;
        }

        private void SelectCurrent()
        {
            int family = _families.FindStringExact(_selected.Name);
            if (family >= 0) _families.SelectedIndex = family;
            else if (_owner.FixedPitchOnly && _families.Items.Count > 0) _families.SelectedIndex = 0;
            _styles.SelectedIndex = _styles.Items.IndexOf(StyleName(_selected.Style));
            int size = _sizes.Items.IndexOf(_selected.SizeInPoints.ToString(System.Globalization.CultureInfo.CurrentCulture));
            if (size >= 0) _sizes.SelectedIndex = size;
        }

        private static string StyleName(FontStyle style)
        {
            bool bold = (style & FontStyle.Bold) != 0;
            bool italic = (style & FontStyle.Italic) != 0;
            return S(bold && italic ? "Bold Italic" : bold ? "Bold" : italic ? "Italic" : "Regular");
        }

        private static void SetFromList(ListBox list, TextBox box)
        {
            if (list.SelectedItem is string value) box.Text = value;
        }

        private bool TryCommit()
        {
            if (!Recompose()) return false;
            _owner.Font = _selected;
            _ownsFont = false;
            if (_owner.ShowColor) _owner.Color = _selectedColor;
            return true;
        }

        private bool Recompose()
        {
            string family = _familyBox.Text.Trim();
            int styleIndex = _styles.FindStringExact(_styleBox.Text.Trim());
            bool valid = float.TryParse(_sizeBox.Text, Globalization.NumberStyles.Float, Globalization.CultureInfo.CurrentCulture, out float size)
                && float.IsFinite(size) && size > 0 && size >= _owner.MinSize && (_owner.MaxSize == 0 || size <= _owner.MaxSize)
                && styleIndex >= 0 && family.Length > 0 && (_owner.AllowVerticalFonts || !family.StartsWith('@'))
                && (!(_owner.FontMustExist || _owner.FixedPitchOnly) || _families.FindStringExact(family) >= 0);
            if (AcceptButton is Button ok) ok.Enabled = valid;
            if (_apply != null) _apply.Enabled = valid;
            if (!valid) return false;

            // The first four FontStyle values are Regular, Bold, Italic, Bold | Italic.
            var style = (FontStyle)styleIndex;
            if (_underline.Checked) style |= FontStyle.Underline;
            if (_strikeout.Checked) style |= FontStyle.Strikeout;
            if (!_selected.Name.Equals(family, StringComparison.OrdinalIgnoreCase) || _selected.SizeInPoints != size || _selected.Style != style)
            {
                var previous = _selected;
                _selected = new Font(family, size, style, GraphicsUnit.Point, previous.GdiCharSet, family.StartsWith('@'));
                if (_ownsFont) previous.Dispose();
                _ownsFont = true;
            }
            _sample.Invalidate();
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _ownsFont) _selected.Dispose();
            base.Dispose(disposing);
        }

        private void PaintSample(object? sender, PaintEventArgs e)
        {
            var rect = _sample.ClientRectangle;
            TextRenderer.DrawText(e.Graphics, "AaBbYyZz", _selected, rect, _owner.ShowColor ? _selectedColor : SystemColors.ControlText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }
}
