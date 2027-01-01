using System.ComponentModel;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms;

public enum LinkState
{
    Normal = 0,
    Hover = 1,
    Active = 2,
    Visited = 4,
}

public enum LinkBehavior
{
    SystemDefault = 0,
    AlwaysUnderline = 1,
    HoverUnderline = 2,
    NeverUnderline = 3,
}

public delegate void LinkLabelLinkClickedEventHandler(object? sender, LinkLabelLinkClickedEventArgs e);

public class LinkLabelLinkClickedEventArgs : EventArgs
{
    public LinkLabelLinkClickedEventArgs(LinkLabel.Link? link) : this(link, MouseButtons.Left) { }

    public LinkLabelLinkClickedEventArgs(LinkLabel.Link? link, MouseButtons button)
    {
        Link = link;
        Button = button;
    }

    public LinkLabel.Link? Link { get; }
    public MouseButtons Button { get; }
}

/// <summary>A label whose whole text (by default) or given ranges of it act as hyperlinks.</summary>
[DefaultEvent("LinkClicked")]
public class LinkLabel : Label, IButtonControl
{
    private readonly LinkCollection _links;
    private Color _linkColor = Theme.LinkText;
    private Color _activeLinkColor = Theme.LinkActive;
    private Color _visitedLinkColor = Theme.LinkVisited;
    private Color _disabledLinkColor = Theme.DisabledText;
    private LinkBehavior _linkBehavior = LinkBehavior.SystemDefault;
    private Link? _hoverLink;
    private Link? _pressedLink;
    private readonly List<Link> _linkItems = new();
    private int[]? _textElements;

    public LinkLabel()
    {
        _links = new LinkCollection(this);
        _linkItems.Add(new Link(0, -1) { Owner = this });
        SetStyle(ControlStyles.Selectable, true);
        // A link label with no text has nothing to tab to; WinForms turns TabStop on as soon as
        // there is a link to visit (see OnTextChanged / the LinkCollection).
        TabStop = false;
    }

    DialogResult IButtonControl.DialogResult
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DialogResult));
            field = value;
        }
    }

    void IButtonControl.NotifyDefault(bool value) { }

    void IButtonControl.PerformClick() => ActivateLink(MouseButtons.Left);

    private Link? _focusedLink;

    private bool CanActivate(Link? link) =>
        link is { Enabled: true, Length: > 0 } && link.Owner == this && (uint)link.Start < (uint)TextElements.Length;

    private Link? CurrentLink => CanActivate(_focusedLink) ? _focusedLink : _linkItems.Find(CanActivate);

    private bool ActivateLink(MouseButtons button)
    {
        if (CurrentLink is not { } link) return false;
        OnLinkClicked(new LinkLabelLinkClickedEventArgs(link, button));
        return true;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        _focusedLink = (ModifierKeys & Keys.Shift) == 0 ? CurrentLink : _linkItems.FindLast(CanActivate);
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _focusedLink = null;
        _pressedLink = null;
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if ((keyData & (Keys.Alt | Keys.Control)) == 0 && key is Keys.Tab or Keys.Left or Keys.Right or Keys.Up or Keys.Down)
        {
            bool forward = key == Keys.Tab ? (keyData & Keys.Shift) == 0 : key is Keys.Right or Keys.Down;
            int step = forward ? 1 : -1;
            int start = CurrentLink is { } current ? _linkItems.IndexOf(current) : forward ? -1 : _linkItems.Count;
            for (int i = start + step; (uint)i < (uint)_linkItems.Count; i += step)
            {
                if (!CanActivate(_linkItems[i])) continue;
                _focusedLink = _linkItems[i];
                FindForm()?.ShowFocusCuesFromKeyboard();
                Invalidate();
                return true;
            }
        }
        return base.ProcessDialogKey(keyData);
    }

    private Cursor? _overrideCursor;

    /// <summary>
    /// A cursor shown instead of <see cref="Control.Cursor"/> while it is set - what WinForms' LinkLabel sets over a link;
    /// derived link labels set it too (a busy cursor while a link opens, say).
    /// </summary>
    protected Cursor? OverrideCursor
    {
        get => _overrideCursor;
        set
        {
            if (ReferenceEquals(_overrideCursor, value)) return;
            _overrideCursor = value;
            TopLevelForm?.UpdateCursor();
        }
    }

    internal override Cursor EffectiveCursor => _overrideCursor ?? (_hoverLink is { Enabled: true } ? Cursors.Hand : Cursor);

    /// <summary>The link at (<paramref name="x"/>, <paramref name="y"/>) in client coordinates, or null.</summary>
    protected Link? PointInLink(int x, int y) => LinkAt(new Point(x, y));

    [Category("Action")]
    [Description("Occurs when the link is clicked.")]
    public event LinkLabelLinkClickedEventHandler? LinkClicked;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public LinkCollection Links => _links;

    [Category("Appearance")]
    [Description("Determines the color of the hyperlink in its default state.")]
    public Color LinkColor { get => _linkColor; set { _linkColor = value; Invalidate(); } }

    [Category("Appearance")]
    [Description("Determines the color of the hyperlink when the user clicks the link.")]
    public Color ActiveLinkColor { get => _activeLinkColor; set { _activeLinkColor = value; Invalidate(); } }

    [Category("Appearance")]
    [Description("Determines the color of the hyperlink when the LinkVisited property is set to true.")]
    public Color VisitedLinkColor { get => _visitedLinkColor; set { _visitedLinkColor = value; Invalidate(); } }

    [Category("Appearance")]
    [Description("Determines the color of the hyperlink when disabled.")]
    public Color DisabledLinkColor { get => _disabledLinkColor; set { _disabledLinkColor = value; Invalidate(); } }

    internal bool ShouldSerializeLinkColor() => _linkColor != Theme.LinkText;

    internal bool ShouldSerializeActiveLinkColor() => _activeLinkColor != Theme.LinkActive;

    internal bool ShouldSerializeVisitedLinkColor() => _visitedLinkColor != Theme.LinkVisited;

    internal bool ShouldSerializeDisabledLinkColor() => _disabledLinkColor != Theme.DisabledText;

    [Category("Behavior")]
    [Description("Determines the underline behavior of the hyperlink.")]
    [DefaultValue(LinkBehavior.SystemDefault)]
    public LinkBehavior LinkBehavior
    {
        get => _linkBehavior;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(LinkBehavior));
            _linkBehavior = value;
            Invalidate();
        }
    }

    [Category("Behavior")]
    [Description("Portion of the text in the label to render as a hyperlink.")]
    [Localizable(true)]
    public LinkArea LinkArea
    {
        get => _links.Count == 0 ? default : new LinkArea(_links[0].Start, _links[0].Length);
        set
        {
            if (value.Start < 0 || value.Length < -1) throw new ArgumentOutOfRangeException(nameof(LinkArea));
            _links.Clear();
            if (!value.IsEmpty)
            {
                _linkItems.Add(new Link(value.Start, value.Length) { Owner = this });
                UpdateLinks();
            }
        }
    }

    /// <summary>The implicit single link over the whole text is not written.</summary>
    internal bool ShouldSerializeLinkArea() =>
        _links.Count != 1 || _links[0].Start != 0 || _links[0].RawLength != -1;

    [Category("Appearance")]
    [Description("Determines if the hyperlink should be rendered as visited.")]
    [DefaultValue(false)]
    public bool LinkVisited
    {
        get => _links.Count > 0 && _links[0].Visited;
        set
        {
            if (_links.Count == 0) _links.Add(0, 0);
            _links[0].Visited = value;
        }
    }

    protected virtual void OnLinkClicked(LinkLabelLinkClickedEventArgs e) => LinkClicked?.Invoke(this, e);

    /// <summary>Link ranges count text elements. Convert to UTF-16 offsets only when slicing the string.</summary>
    private int[] TextElements => _textElements ??= StringInfo.ParseCombiningCharacters(Text);
    private int TextOffset(long element) => element < 0 ? 0 : element < TextElements.Length ? TextElements[element] : Text.Length;

    protected override void OnTextChanged(EventArgs e)
    {
        _layout = null;
        _textElements = null;
        base.OnTextChanged(e);
        UpdateSelectability();
    }

    private void UpdateSelectability()
    {
        TabStop = _linkItems.Exists(link => link.Start >= 0 && link.Start < TextElements.Length && link.Length > 0);
    }

    private void UpdateLinks()
    {
        _layout = null;
        _linkItems.Sort((left, right) => left.Start.CompareTo(right.Start));
        long end = 0;
        foreach (var link in _linkItems)
        {
            if (link.Start < end || link.Length < 0)
                throw new InvalidOperationException("Link ranges cannot overlap.");
            end = (long)link.Start + link.Length;
        }
        if (_focusedLink?.Owner != this) _focusedLink = null;
        if (_hoverLink?.Owner != this) _hoverLink = null;
        if (_pressedLink?.Owner != this) _pressedLink = null;
        UpdateSelectability();
        Invalidate();
    }

    // The positions used for pointing, painting and focus must come from the same layout.
    private readonly record struct Run(TextLayout.Line Line, Link? Link, RectangleF Bounds);
    private RectangleF _textBounds;
    private readonly List<Run> _runs = new();
    private (Font Font, Rectangle Bounds, TextFormatFlags Flags)? _layout;

    private List<Run> LayoutRuns()
    {
        var flags = CreateTextFormatFlags();
        var bounds = LabelContentBounds;
        var font = Font;
        if (_layout is { } cached && ReferenceEquals(cached.Font, font) && cached.Flags == flags && cached.Bounds == bounds)
            return _runs;

        _runs.Clear();
        var raw = Text;
        int[]? offsets = (flags & TextFormatFlags.NoPrefix) == 0 && raw.Contains('&') ? new int[raw.Length + 1] : null;
        string text = TextRenderer.PrepareText(raw, flags, offsets);
        int DisplayOffset(long element)
        {
            int index = TextOffset(element);
            return offsets?[index] ?? index;
        }

        var lines = TextRenderer.LayoutLines(text, font, bounds, flags, out var inner);
        _textBounds = inner;
        float height = TextLayout.LineHeight(font);
        int current = 0;
        foreach (var line in lines)
        {
            if (line.Y >= inner.Bottom) break;
            if (line.Text.Length == 0 || line.Y + height <= inner.Top) continue;
            int pos = 0;
            float x = line.X;
            while (pos < line.Text.Length)
            {
                Link? active = null;
                int next = line.Text.Length;
                if (current < _linkItems.Count)
                {
                    var link = _linkItems[current];
                    int start = DisplayOffset(link.Start) - line.Start;
                    int end = DisplayOffset((long)link.Start + link.Length) - line.Start;
                    if (end <= pos || end <= start)
                    {
                        current++;
                        continue;
                    }
                    if (start > pos) next = Math.Min(next, start);
                    else
                    {
                        next = Math.Min(next, end);
                        active = link;
                    }
                }
                string part = line.Text[pos..next];
                float width = next == line.Text.Length ? line.X + line.Width - x : TextLayout.MeasureWidth(font, part);
                var run = new TextLayout.Line(part, width, line.Start + pos, x, line.Y);
                _runs.Add(new Run(run, active, RectangleF.Intersect(inner, new RectangleF(x, line.Y, width, height))));
                x += width;
                pos = next;
            }
        }
        _layout = (font, bounds, flags);
        return _runs;
    }

    private Link? LinkAt(Point point)
    {
        foreach (var run in LayoutRuns())
            if (run.Link != null && run.Bounds.Contains(point.X, point.Y)) return run.Link;
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var link = LinkAt(e.Location);
        if (!ReferenceEquals(link, _hoverLink))
        {
            _hoverLink = link;
            TopLevelForm?.UpdateCursor();
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoverLink != null)
        {
            _hoverLink = null;
            TopLevelForm?.UpdateCursor();
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _hoverLink = LinkAt(e.Location);
        _pressedLink = _hoverLink is { Enabled: true } ? _hoverLink : null;
        if (_pressedLink != null)
        {
            if (CanFocus) Focus();
            _focusedLink = _pressedLink;
        }
        TopLevelForm?.UpdateCursor();
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var pressed = _pressedLink;
        _pressedLink = null;
        Invalidate();
        if (CanActivate(pressed) && ReferenceEquals(LinkAt(e.Location), pressed))
        {
            OnLinkClicked(new LinkLabelLinkClickedEventArgs(pressed, e.Button));
        }
        base.OnMouseUp(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        // Enter was already routed to IButtonControl by the form on key down.
        if (e.KeyCode == Keys.Space)
        {
            if (ActivateLink(MouseButtons.None)) e.Handled = true;
        }
        base.OnKeyUp(e);
    }

    private LinkState StateOf(Link link) =>
        ReferenceEquals(link, _pressedLink) ? LinkState.Active :
        ReferenceEquals(link, _hoverLink) ? LinkState.Hover :
        link.Visited ? LinkState.Visited : LinkState.Normal;

    internal override void DrawLabelText(Graphics g, Rectangle rect)
    {
        var runs = LayoutRuns();
        if (runs.Count == 0) return;
        var font = Font;
        using var underlined = !font.Underline && _linkBehavior != LinkBehavior.NeverUnderline
            ? new Font(font, font.Style | FontStyle.Underline) : null;
        using var paint = new SkiaSharp.SKPaint { IsAntialias = true };
        var focus = Focused && ShowFocusCues ? CurrentLink : null;
        var canvas = g.Canvas;
        int saved = canvas.Save();
        try
        {
            canvas.ClipRect(SkiaConvert.ToSK(_textBounds));
            foreach (var run in runs)
            {
                var currentFont = font;
                var color = Enabled ? ForeColor : Theme.DisabledText;
                if (run.Link is { } link)
                {
                    var state = StateOf(link);
                    color = !Enabled || !link.Enabled ? _disabledLinkColor :
                        state == LinkState.Active ? _activeLinkColor :
                        link.Visited ? _visitedLinkColor : _linkColor;
                    if (underlined != null && (_linkBehavior != LinkBehavior.HoverUnderline ||
                        state is LinkState.Active or LinkState.Hover)) currentFont = underlined;
                }
                paint.Color = SkiaConvert.ToSK(color);
                TextLayout.DrawLine(canvas, run.Line, currentFont, paint);
                if (focus != null && run.Link == focus && !run.Bounds.IsEmpty)
                    ControlPaint.DrawFocusRectangle(g, Rectangle.Ceiling(run.Bounds), ForeColor, BackColor);
            }
        }
        finally { canvas.RestoreToCount(saved); }
    }

    [TypeConverter(typeof(LinkConverter))]
    public class Link
    {
        public Link() { }

        public Link(int start, int length) => (Start, Length) = (start, length);
        public Link(int start, int length, object? linkData) : this(start, length) => LinkData = linkData;

        internal LinkLabel? Owner { get; set; }
        internal int RawLength { get; private set; }

        public int Start
        {
            get;
            set { field = value; Owner?.UpdateLinks(); }
        }

        public int Length
        {
            get => RawLength == -1 ? Owner == null ? 0 : Math.Max(0, Owner.TextElements.Length - Start) : RawLength;
            set { RawLength = value; Owner?.UpdateLinks(); }
        }

        public object? LinkData { get; set; }
        public bool Enabled
        {
            get;
            set { field = value; Owner?.Invalidate(); }
        } = true;
        public bool Visited
        {
            get;
            set { field = value; Owner?.Invalidate(); }
        }
        public string? Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public object? Tag { get; set; }
    }

    public class LinkCollection : IList<Link>, IList
    {
        private readonly LinkLabel _owner;
        private List<Link> Items => _owner._linkItems;

        public LinkCollection(LinkLabel owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        public int Count => Items.Count;
        public bool IsReadOnly => false;
        public bool LinksAdded { get; private set; }

        public virtual Link this[int index]
        {
            get => Items[index];
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                if (ReferenceEquals(value, Items[index])) return;
                Items[index].Owner = null;
                value.Owner = _owner;
                Items[index] = value;
                _owner.UpdateLinks();
            }
        }

        public virtual Link? this[string? key]
        {
            get
            {
                int index = IndexOfKey(key);
                return index >= 0 ? Items[index] : null;
            }
        }

        public virtual bool ContainsKey(string? key) => IndexOfKey(key) >= 0;

        public virtual int IndexOfKey(string? key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            return Items.FindIndex(link => string.Equals(link.Name, key, StringComparison.OrdinalIgnoreCase));
        }

        public virtual void RemoveByKey(string? key)
        {
            int index = IndexOfKey(key);
            if (index >= 0) RemoveAt(index);
        }

        public Link Add(int start, int length) => Add(start, length, null);

        public Link Add(int start, int length, object? linkData)
        {
            var link = new Link(start, length, linkData);
            Add(link);
            return link;
        }

        public int Add(Link value)
        {
            ArgumentNullException.ThrowIfNull(value);
            if (Items.Count == 1 && Items[0] is { Start: 0, RawLength: -1 }) Clear();
            value.Owner = _owner;
            Items.Add(value);
            if (value.Length != 0) LinksAdded = true;
            _owner.UpdateLinks();
            return Items.IndexOf(value);
        }

        void ICollection<Link>.Add(Link item) => Add(item);

        public virtual void Clear()
        {
            foreach (var link in Items) link.Owner = null;
            Items.Clear();
            _owner.UpdateLinks();
        }

        public bool Contains(Link link) => Items.Contains(link);
        public int IndexOf(Link link) => Items.IndexOf(link);
        public void Insert(int index, Link value)
        {
            if ((uint)index > (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            Add(value);
        }

        public void Remove(Link value)
        {
            if (!Items.Remove(value)) return;
            value.Owner = null;
            _owner.UpdateLinks();
        }

        bool ICollection<Link>.Remove(Link item)
        {
            if (!Contains(item)) return false;
            Remove(item);
            return true;
        }

        public void RemoveAt(int index) => Remove(Items[index]);
        public void CopyTo(Link[] array, int index) => Items.CopyTo(array, index);
        public IEnumerator GetEnumerator() => Items.GetEnumerator();
        IEnumerator<Link> IEnumerable<Link>.GetEnumerator() => Items.GetEnumerator();
        bool IList.IsFixedSize => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object? IList.this[int index] { get => Items[index]; set => this[index] = (Link)value!; }
        int IList.Add(object? value) => Add((Link)value!);
        bool IList.Contains(object? value) => value is Link l && Contains(l);
        int IList.IndexOf(object? value) => value is Link l ? IndexOf(l) : -1;
        void IList.Insert(int index, object? value) => Insert(index, (Link)value!);
        void IList.Remove(object? value) { if (value is Link l) Remove(l); }
        void ICollection.CopyTo(Array array, int index) => ((ICollection)Items).CopyTo(array, index);
    }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Appearance")]
    [DefaultValue(FlatStyle.Standard)]
    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new FlatStyle FlatStyle { get => base.FlatStyle; set => base.FlatStyle = value; }

    [Category("Behavior")]
    [DefaultValue(false)]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Property Changed")]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? TabStopChanged
    {
        add => base.TabStopChanged += value;
        remove => base.TabStopChanged -= value;
    }

    // Preserve the parameter names exposed to callers of this WinForms type.
    protected override void OnPaintBackground(PaintEventArgs e) => base.OnPaintBackground(e);
    protected override void WndProc(ref Message msg) => base.WndProc(ref msg);
}

[TypeConverter(typeof(LinkArea.LinkAreaConverter))]
public partial struct LinkArea : IEquatable<LinkArea>
{
    public LinkArea(int start, int length)
    {
        Start = start;
        Length = length;
    }

    public int Start { get; set; }
    public int Length { get; set; }
    [Browsable(false)]
    public readonly bool IsEmpty => Length == 0 && Start == 0;

    public readonly bool Equals(LinkArea other) => Start == other.Start && Length == other.Length;
    public override readonly bool Equals(object? o) => o is LinkArea a && Equals(a);
    public override readonly int GetHashCode() => HashCode.Combine(Start, Length);
    public static bool operator ==(LinkArea linkArea1, LinkArea linkArea2) => linkArea1.Equals(linkArea2);
    public static bool operator !=(LinkArea linkArea1, LinkArea linkArea2) => !linkArea1.Equals(linkArea2);
    public override readonly string ToString() => $"{{Start={Start}, Length={Length}}}";
}
