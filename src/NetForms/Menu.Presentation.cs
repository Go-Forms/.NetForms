using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>Keeps the visible strip in sync without closing unchanged drop-downs.</summary>
internal static class MenuPresentation
{
    internal static void Update(Menu menu, ToolStrip strip)
    {
        strip.SuspendLayout();
        try
        {
            var items = strip.Items;
            int index = 0;
            foreach (MenuItem item in menu.MenuItems)
            {
                bool separator = item.Text == "-" && !item.OwnerDraw;
                if (index >= items.Count || items[index].Tag != item || (items[index] is ToolStripSeparator) != separator)
                {
                    ToolStripItem added = separator ? new ToolStripSeparator() : new Entry(item);
                    added.Tag = item;
                    items.Insert(index, added);
                }
                var entry = items[index++];
                entry.Name = item.Name;
                entry.Available = item.Visible;
                entry.Enabled = item.Enabled;
                if (entry is Entry button) button.Synchronize();
            }
            while (items.Count > index)
            {
                var old = items[items.Count - 1];
                items.RemoveAt(items.Count - 1);
                old.Dispose();
            }
        }
        finally { strip.ResumeLayout(); }
    }

    private sealed class Entry(MenuItem model) : ToolStripMenuItem
    {
        private Font? _bold;
        private Font? _normal;
        private Bitmap? _radio;

        public void Synchronize()
        {
            Text = model.Text;
            ShortcutKeys = (Keys)model.Shortcut;
            ShowShortcutKeys = model.ShowShortcut;
            Checked = model.Checked && !model.RadioCheck;
            Image = model.Checked && model.RadioCheck ? _radio ??= CheckedRadio() : null;
            if (model.DefaultItem && _bold == null)
            {
                _normal = Font;
                Font = _bold = new Font(Font, Font.Style | FontStyle.Bold);
            }
            else if (!model.DefaultItem && _bold != null)
            {
                Font = _normal!;
                _bold.Dispose();
                _bold = null;
            }
            if (model.MenuItems.Count != 0 || HasDropDown) Update(model, DropDown);
            if (model.MdiList && model.GetMainMenu()?.GetForm() is { } form)
                MenuStrip.PopulateMdiItems(this, form);
            Invalidate();
        }

        private static Bitmap CheckedRadio()
        {
            var image = new Bitmap(16, 16);
            using var g = Graphics.FromImage(image);
            using var brush = new SolidBrush(SystemColors.MenuText);
            g.FillEllipse(brush, 4, 4, 8, 8);
            return image;
        }

        protected override void OnClick(EventArgs e)
        {
            if (!model.IsParent) model.PerformClick();
            base.OnClick(e);
        }

        protected override void OnSelectedChanged(EventArgs e)
        {
            if (Selected) model.PerformSelect();
            base.OnSelectedChanged(e);
        }

        protected internal override void OnDropDownShow(EventArgs e)
        {
            model.PopupOpening();
            if (model.MdiList && model.GetMainMenu()?.GetForm() is { } form)
                MenuStrip.PopulateMdiItems(this, form);
            base.OnDropDownShow(e);
        }

        public override Size GetPreferredSize(Size constrainingSize)
        {
            var size = base.GetPreferredSize(constrainingSize);
            if (!model.OwnerDraw) return size;
            using var scratch = new Bitmap(1, 1);
            using var graphics = Graphics.FromImage(scratch);
            var args = new MeasureItemEventArgs(graphics, model.Index, size.Height) { ItemWidth = size.Width };
            model.Measure(args);
            return new Size(Math.Max(1, args.ItemWidth), Math.Max(1, args.ItemHeight));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!model.OwnerDraw) { base.OnPaint(e); return; }
            DrawItemState state = Selected ? DrawItemState.Selected : DrawItemState.None;
            if (!Enabled) state |= DrawItemState.Disabled;
            if (model.Checked) state |= DrawItemState.Checked;
            if (model.DefaultItem) state |= DrawItemState.Default;
            using var args = new DrawItemEventArgs(e.Graphics, Font, new Rectangle(Point.Empty, Size),
                model.Index, state, ForeColor, BackColor);
            model.PaintItem(args);
            RaisePaint(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _bold?.Dispose();
                _radio?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

public class MainMenu : Menu
{
    internal Form? OwnerForm { get; set; }
    public MainMenu() : base(null) { }
    public MainMenu(IContainer container) : this()
    {
        ArgumentNullException.ThrowIfNull(container);
        container.Add(this);
    }
    public MainMenu(MenuItem[]? items) : base(items) { }

    [Localizable(true)]
    public virtual RightToLeft RightToLeft
    {
        get => field == RightToLeft.Inherit ? OwnerForm?.RightToLeft ?? RightToLeft.No : field;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(RightToLeft));
            if (field == value) return;
            field = value;
            ItemsChanged();
        }
    } = RightToLeft.Inherit;

    public event EventHandler? Collapse;
    protected internal virtual void OnCollapse(EventArgs e) => Collapse?.Invoke(this, e);

    public Form? GetForm() => OwnerForm;
    public virtual MainMenu CloneMenu()
    {
        var clone = new MainMenu { Name = Name, Tag = Tag, RightToLeft = RightToLeft };
        clone.CloneMenu(this);
        return clone;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && OwnerForm?.Menu == this) OwnerForm.Menu = null;
        OwnerForm = null;
        base.Dispose(disposing);
    }
}

[DefaultEvent(nameof(Popup))]
public class ContextMenu : Menu
{
    private ContextMenuStrip? _strip;
    public ContextMenu() : this(null) { }
    public ContextMenu(MenuItem[]? menuItems) : base(menuItems) => Changed += UpdateMenu;

    [DefaultValue(RightToLeft.No)]
    [Localizable(true)]
    public virtual RightToLeft RightToLeft
    {
        get => field == RightToLeft.Inherit ? SourceControl?.RightToLeft ?? RightToLeft.No : field;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(RightToLeft));
            if (field == value) return;
            field = value;
            ItemsChanged();
        }
    } = RightToLeft.Inherit;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Control? SourceControl { get; private set; }

    public event EventHandler? Popup;
    public event EventHandler? Collapse;
    protected internal virtual void OnPopup(EventArgs e) => Popup?.Invoke(this, e);
    protected internal virtual void OnCollapse(EventArgs e) => Collapse?.Invoke(this, e);

    protected internal virtual bool ProcessCmdKey(ref Message msg, Keys keyData, Control control)
    {
        SourceControl = control;
        return ProcessCmdKey(ref msg, keyData);
    }

    public void Show(Control control, Point pos) => Show(control, pos, LeftRightAlignment.Right);

    public void Show(Control control, Point pos, LeftRightAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (!Enum.IsDefined(alignment)) throw new InvalidEnumArgumentException(nameof(alignment), (int)alignment, typeof(LeftRightAlignment));
        if (control.IsDisposed || !control.Visible || !control.IsHandleCreated)
            throw new ArgumentException("The menu needs a visible control with a window.", nameof(control));
        SourceControl = control;
        OnPopup(EventArgs.Empty);
        if (MenuItems.Count == 0) return;
        if (_strip == null)
        {
            _strip = new ContextMenuStrip();
            _strip.Closed += (_, _) => OnCollapse(EventArgs.Empty);
        }
        _strip.SourceControl = control;
        UpdateMenu(this, EventArgs.Empty);
        _strip.Show(control, pos, alignment == LeftRightAlignment.Left ?
            ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight);
    }

    private void UpdateMenu(object? sender, EventArgs e)
    {
        if (_strip == null) return;
        _strip.RightToLeft = RightToLeft;
        MenuPresentation.Update(this, _strip);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _strip?.Dispose();
            _strip = null;
            SourceControl = null;
        }
        base.Dispose(disposing);
    }
}
