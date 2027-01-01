using System.ComponentModel;
using System;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// The colour picker. Windows has a system dialog for this and Linux does not, so - unlike the
/// file pickers - this one is our own form, built from our own controls, and looks the same on
/// both platforms (docs/PLAN.md).
/// </summary>
[DefaultProperty("Color")]
public class ColorDialog : CommonDialog
{
    private Color _color;
    private readonly int[] _customColors = new int[16];
    protected virtual IntPtr Instance => ApplicationInstance;
    protected virtual int Options =>
        (FullOpen ? 2 : 0) | (AllowFullOpen ? 0 : 4) | (ShowHelp ? 8 : 0) |
        (SolidColorOnly ? 0x80 : 0) | (AnyColor ? 0x100 : 0);

    private static readonly Color[] s_basicColors =
    {
        Color.FromArgb(255, 128, 128), Color.FromArgb(255, 255, 128), Color.FromArgb(128, 255, 128),
        Color.FromArgb(0, 255, 128), Color.FromArgb(128, 255, 255), Color.FromArgb(0, 128, 255),
        Color.FromArgb(255, 128, 192), Color.FromArgb(255, 128, 255),
        Color.FromArgb(255, 0, 0), Color.FromArgb(255, 255, 0), Color.FromArgb(128, 255, 0),
        Color.FromArgb(0, 255, 64), Color.FromArgb(0, 255, 255), Color.FromArgb(0, 128, 192),
        Color.FromArgb(128, 128, 192), Color.FromArgb(255, 0, 255),
        Color.FromArgb(128, 64, 64), Color.FromArgb(255, 128, 64), Color.FromArgb(0, 255, 0),
        Color.FromArgb(0, 128, 128), Color.FromArgb(0, 64, 128), Color.FromArgb(128, 128, 255),
        Color.FromArgb(128, 0, 64), Color.FromArgb(255, 0, 128),
        Color.FromArgb(128, 0, 0), Color.FromArgb(255, 128, 0), Color.FromArgb(0, 128, 0),
        Color.FromArgb(0, 128, 64), Color.FromArgb(0, 0, 255), Color.FromArgb(0, 0, 160),
        Color.FromArgb(128, 0, 128), Color.FromArgb(128, 0, 255),
        Color.FromArgb(64, 0, 0), Color.FromArgb(128, 64, 0), Color.FromArgb(0, 64, 0),
        Color.FromArgb(0, 64, 64), Color.FromArgb(0, 0, 128), Color.FromArgb(0, 0, 64),
        Color.FromArgb(64, 0, 64), Color.FromArgb(64, 0, 128),
        Color.Black, Color.FromArgb(128, 128, 0), Color.FromArgb(128, 128, 64),
        Color.FromArgb(128, 128, 128), Color.FromArgb(64, 128, 128), Color.FromArgb(192, 192, 192),
        Color.FromArgb(64, 0, 64), Color.White,
    };

    public ColorDialog() => Reset();

    [Category("Data")]
    [Description("The color selected in the dialog box.")]
    public Color Color { get => _color.IsEmpty ? Color.Black : _color; set => _color = value; }

    internal bool ShouldSerializeColor() => Color != Color.Black;

    [Description("The custom set of colors shown in the dialog box.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Diagnostics.CodeAnalysis.AllowNull]
    public int[] CustomColors
    {
        get => (int[])_customColors.Clone();
        set
        {
            Array.Fill(_customColors, 0xFFFFFF);
            if (value != null) Array.Copy(value, _customColors, Math.Min(value.Length, _customColors.Length));
        }
    }

    [Category("Behavior")]
    [Description("Enables and disables the Define Custom Colors button.")]
    [DefaultValue(true)]
    public virtual bool AllowFullOpen { get; set; } = true;

    [Category("Appearance")]
    [Description("Controls whether the custom color section of the dialog box is initially displayed.")]
    [DefaultValue(false)]
    public virtual bool FullOpen { get; set; }

    [Category("Behavior")]
    [Description("Indicates whether the dialog box displays all available colors in the set of basic colors.")]
    [DefaultValue(false)]
    public virtual bool AnyColor { get; set; }

    [Category("Behavior")]
    [Description("Indicates whether the dialog box will restrict users to only selecting solid colors.")]
    [DefaultValue(false)]
    public virtual bool SolidColorOnly { get; set; }

    [Category("Behavior")]
    [Description("Controls whether the Help button is displayed.")]
    [DefaultValue(false)]
    public virtual bool ShowHelp { get; set; }

    public override void Reset()
    {
        Color = Color.Black;
        CustomColors = null;
        AllowFullOpen = true;
        FullOpen = false;
        AnyColor = false;
        SolidColorOnly = false;
        ShowHelp = false;
    }

    protected override bool RunDialog(IntPtr hwndOwner)
    {
        using var form = new ColorPickerForm(this);
        ConnectDialog(form);
        return form.ShowDialog(OwnerWindow) == DialogResult.OK;
    }

    public override string ToString() => base.ToString() + ",  Color: " + Color;

    /// <summary>The dialog's form: a palette of basic colours, custom slots and RGB boxes.</summary>
    private sealed class ColorPickerForm : Form
    {
        private const int SwatchSize = 24;
        private const int Columns = 8;
        private const int CompactWidth = 250;
        private const int ExpandedWidth = 450;
        private const int PickerHeight = 350;

        private readonly ColorDialog _owner;
        private readonly int[] _slots;
        private int _nextSlot;
        private readonly Panel _preview;
        private readonly NumericUpDown _red;
        private readonly NumericUpDown _green;
        private readonly NumericUpDown _blue;
        private readonly Button _addCustom;
        private Color _selected;
        private bool _updating;

        public ColorPickerForm(ColorDialog owner)
        {
            static string S(string text) => SystemStrings.Get(text);
            _owner = owner;
            _selected = owner.Color;
            _slots = owner.CustomColors;
            _nextSlot = Math.Max(0, Array.IndexOf(_slots, 0xFFFFFF));
            int options = owner.Options;

            Text = S("Color");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(CompactWidth, PickerHeight);

            var basicLabel = new Label { Text = S("&Basic colors:"), Location = new Point(12, 8), AutoSize = true };
            var customLabel = new Label { Text = S("&Custom colors:"), Location = new Point(12, 200), AutoSize = true };
            Controls.Add(basicLabel);
            Controls.Add(customLabel);

            var expand = new Button
            {
                Text = S("&Define Custom Colors >>"), Location = new Point(12, 282),
                Size = new Size(CompactWidth - 24, 26), Enabled = (options & 4) == 0
            };
            Controls.Add(expand);
            var ok = new Button { Text = S("OK"), Size = new Size(62, 26), Location = new Point(12, 314) };
            var cancel = new Button { Text = S("Cancel"), Size = new Size(72, 26), Location = new Point(80, 314) };
            ok.Click += (_, _) =>
            {
                _owner.Color = _selected;
                _owner.CustomColors = _slots;
                DialogResult = DialogResult.OK;
                Close();
            };
            cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            if ((options & 8) != 0)
            {
                var help = new Button { Text = S("&Help"), Size = new Size(80, 26), Location = new Point(158, 314) };
                help.Click += (_, _) => _owner.OnHelpRequest(EventArgs.Empty);
                Controls.Add(help);
            }

            int firstCustomControl = Controls.Count;
            const int right = CompactWidth + 4;
            _preview = new Panel
            {
                Location = new Point(right, 28),
                Size = new Size(182, 136),
                BorderStyle = BorderStyle.Fixed3D,
                BackColor = _selected,
            };
            Controls.Add(new Label { Text = S("Co&lor:"), Location = new Point(right, 8), AutoSize = true });
            Controls.Add(_preview);

            _red = AddChannel(S("&Red:"), right, 184, _selected.R);
            _green = AddChannel(S("&Green:"), right, 216, _selected.G);
            _blue = AddChannel(S("Bl&ue:"), right, 248, _selected.B);

            _addCustom = new Button
            {
                Text = S("&Add to Custom Colors"),
                Location = new Point(right, 282),
                Size = new Size(182, 26),
            };
            _addCustom.Click += (_, _) => AddToCustom();
            Controls.Add(_addCustom);

            void SetExpanded(bool expanded)
            {
                ClientSize = new Size(expanded ? ExpandedWidth : CompactWidth, PickerHeight);
                for (int i = firstCustomControl; i < Controls.Count; i++) Controls[i].Visible = expanded;
                expand.Enabled = !expanded && (options & 4) == 0;
            }
            expand.Click += (_, _) => SetExpanded(true);
            SetExpanded((options & 6) == 2);
        }

        private NumericUpDown AddChannel(string label, int x, int y, int value)
        {
            Controls.Add(new Label { Text = label, Location = new Point(x, y + 3), AutoSize = true });
            var box = new NumericUpDown
            {
                Location = new Point(x + 100, y),
                Size = new Size(82, 23),
                Minimum = 0,
                Maximum = 255,
                Value = value,
            };
            box.ValueChanged += (_, _) => ChannelChanged();
            Controls.Add(box);
            return box;
        }

        private void ChannelChanged()
        {
            if (_updating) return;
            SetSelected(Color.FromArgb((int)_red.Value, (int)_green.Value, (int)_blue.Value), fromChannels: true);
        }

        private void SetSelected(Color color, bool fromChannels = false)
        {
            _selected = color;
            _preview.BackColor = color;
            if (!fromChannels)
            {
                _updating = true;
                _red.Value = color.R;
                _green.Value = color.G;
                _blue.Value = color.B;
                _updating = false;
            }
            Invalidate();
        }

        private void AddToCustom()
        {
            _slots[_nextSlot] = ColorTranslator.ToWin32(_selected);
            _nextSlot = (_nextSlot + 1) % _slots.Length;
            Invalidate();
        }

        private Rectangle BasicSwatch(int index) =>
            new Rectangle(12 + index % Columns * (SwatchSize + 4), 28 + index / Columns * (SwatchSize + 4), SwatchSize, SwatchSize);

        private Rectangle CustomSwatch(int index) =>
            new Rectangle(12 + index % Columns * (SwatchSize + 4), 220 + index / Columns * (SwatchSize + 4), SwatchSize, SwatchSize);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            for (int i = 0; i < s_basicColors.Length; i++)
            {
                if (BasicSwatch(i).Contains(e.Location))
                {
                    SetSelected(s_basicColors[i]);
                    return;
                }
            }
            for (int i = 0; i < _slots.Length; i++)
            {
                if (CustomSwatch(i).Contains(e.Location))
                {
                    _nextSlot = i;
                    SetSelected(ColorTranslator.FromWin32(_slots[i]));
                    return;
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using var border = new Pen(Theme.ButtonBorder);
            using var selectedBorder = new Pen(Theme.Accent, 2f);

            for (int i = 0; i < s_basicColors.Length; i++)
            {
                PaintSwatch(g, BasicSwatch(i), s_basicColors[i], border, selectedBorder);
            }
            for (int i = 0; i < _slots.Length; i++)
            {
                PaintSwatch(g, CustomSwatch(i), ColorTranslator.FromWin32(_slots[i]), border, selectedBorder);
            }
            base.OnPaint(e);
        }

        private void PaintSwatch(Graphics g, Rectangle bounds, Color color, Pen border, Pen selectedBorder)
        {
            using (var brush = new SolidBrush(color))
            {
                g.FillRectangle(brush, bounds);
            }
            bool isSelected = color.ToArgb() == _selected.ToArgb();
            g.DrawRectangle(isSelected ? selectedBorder : border, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        }
    }
}
