using System;
using System.ComponentModel;
using System.Threading;

namespace System.Windows.Forms;

[DefaultEvent(nameof(Click))]
[DefaultProperty(nameof(Text))]
public class MenuItem : Menu
{
    private static int s_nextId;
    private readonly int _menuId = Interlocked.Increment(ref s_nextId);

    public MenuItem() : this(string.Empty) { }
    public MenuItem(string? text) : this(text, (EventHandler?)null) { }
    public MenuItem(string? text, EventHandler? onClick) : this(text, onClick, Shortcut.None) { }
    public MenuItem(string? text, EventHandler? onClick, Shortcut shortcut)
        : this(MenuMerge.Add, 0, shortcut, text, onClick, null, null, null) { }
    public MenuItem(string? text, MenuItem[]? items)
        : this(MenuMerge.Add, 0, Shortcut.None, text, null, null, null, items) { }

    public MenuItem(MenuMerge mergeType, int mergeOrder, Shortcut shortcut, string? text, EventHandler? onClick,
        EventHandler? onPopup, EventHandler? onSelect, MenuItem[]? items) : base(items)
    {
        MergeType = mergeType;
        MergeOrder = mergeOrder;
        Shortcut = shortcut;
        Text = text ?? string.Empty;
        Click += onClick;
        Popup += onPopup;
        Select += onSelect;
    }

    protected int MenuID => _menuId;

    [Browsable(false)]
    public Menu? Parent { get; internal set; }

    [Browsable(false)]
    public int Index
    {
        get => Parent?.MenuItems.IndexOf(this) ?? -1;
        set
        {
            if (Parent == null) return;
            if ((uint)value >= (uint)Parent.MenuItems.Count) throw new ArgumentOutOfRangeException(nameof(value));
            if (Index != value) Parent.MenuItems.Add(value, this);
        }
    }

    [Browsable(false)]
    public override bool IsParent => base.IsParent || MdiList;

    [Browsable(false)]
    public char Mnemonic
    {
        get
        {
            for (int i = 0; i + 1 < Text.Length; i++)
            {
                if (Text[i] != '&') continue;
                if (Text[++i] != '&') return char.ToUpperInvariant(Text[i]);
            }
            return '\0';
        }
    }

    [Localizable(true)]
    public string Text
    {
        get;
        set
        {
            value ??= string.Empty;
            if (field == value) return;
            field = value;
            ItemsChanged();
        }
    } = string.Empty;

    [Browsable(false)]
    [DefaultValue(MenuMerge.Add)]
    public MenuMerge MergeType
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(MenuMerge));
            if (field == value) return;
            field = value;
            ItemsChanged();
        }
    }

    [DefaultValue(0)]
    public int MergeOrder
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    }

    [DefaultValue(Shortcut.None)]
    [Localizable(true)]
    public Shortcut Shortcut
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(Shortcut));
            if (field == value) return;
            field = value;
            ItemsChanged();
        }
    }

    [DefaultValue(false)]
    [Browsable(false)]
    public bool BarBreak
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    }

    [DefaultValue(false)]
    [Browsable(false)]
    public bool Break
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    }

    [DefaultValue(false)]
    public bool Checked
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    }

    [DefaultValue(false)]
    public bool DefaultItem
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    }

    [DefaultValue(true)]
    [Localizable(true)]
    public bool Enabled
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    } = true;

    [DefaultValue(false)]
    public bool MdiList
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    }

    [DefaultValue(false)]
    public bool OwnerDraw
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    }

    [DefaultValue(false)]
    public bool RadioCheck
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    }

    [DefaultValue(true)]
    [Localizable(true)]
    public bool ShowShortcut
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    } = true;

    [DefaultValue(true)]
    [Localizable(true)]
    public bool Visible
    {
        get;
        set { if (field == value) return; field = value; ItemsChanged(); }
    } = true;

    public event EventHandler? Click;
    public event DrawItemEventHandler? DrawItem;
    public event MeasureItemEventHandler? MeasureItem;
    public event EventHandler? Popup;
    public event EventHandler? Select;

    public void PerformClick() => OnClick(EventArgs.Empty);
    public virtual void PerformSelect() => OnSelect(EventArgs.Empty);
    protected virtual void OnClick(EventArgs e) => Click?.Invoke(this, e);
    protected virtual void OnDrawItem(DrawItemEventArgs e) => DrawItem?.Invoke(this, e);
    protected virtual void OnInitMenuPopup(EventArgs e) => OnPopup(e);
    protected virtual void OnMeasureItem(MeasureItemEventArgs e) => MeasureItem?.Invoke(this, e);
    protected virtual void OnPopup(EventArgs e) => Popup?.Invoke(this, e);
    protected virtual void OnSelect(EventArgs e) => Select?.Invoke(this, e);

    internal void PopupOpening() => OnInitMenuPopup(EventArgs.Empty);
    internal void PaintItem(DrawItemEventArgs args) => OnDrawItem(args);
    internal void Measure(MeasureItemEventArgs args) => OnMeasureItem(args);

    public virtual MenuItem CloneMenu()
    {
        var clone = new MenuItem();
        clone.CloneMenu(this);
        return clone;
    }

    protected void CloneMenu(MenuItem itemSrc)
    {
        ArgumentNullException.ThrowIfNull(itemSrc);
        Name = itemSrc.Name;
        Tag = itemSrc.Tag;
        Text = itemSrc.Text;
        Shortcut = itemSrc.Shortcut;
        MergeType = itemSrc.MergeType;
        MergeOrder = itemSrc.MergeOrder;
        BarBreak = itemSrc.BarBreak;
        Break = itemSrc.Break;
        Checked = itemSrc.Checked;
        DefaultItem = itemSrc.DefaultItem;
        Enabled = itemSrc.Enabled;
        MdiList = itemSrc.MdiList;
        OwnerDraw = itemSrc.OwnerDraw;
        RadioCheck = itemSrc.RadioCheck;
        ShowShortcut = itemSrc.ShowShortcut;
        Visible = itemSrc.Visible;
        Click = itemSrc.Click;
        Popup = itemSrc.Popup;
        Select = itemSrc.Select;
        DrawItem = itemSrc.DrawItem;
        MeasureItem = itemSrc.MeasureItem;
        base.CloneMenu(itemSrc);
    }

    public virtual MenuItem MergeMenu() => CloneMenu();

    public void MergeMenu(MenuItem itemSrc) => base.MergeMenu(itemSrc);

    public override string ToString() => base.ToString() + ", Text: " + Text;
}
