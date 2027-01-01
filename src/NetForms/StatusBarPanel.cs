using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;

namespace System.Windows.Forms;

public enum StatusBarPanelAutoSize { None = 1, Spring = 2, Contents = 3 }
public enum StatusBarPanelBorderStyle { None = 1, Raised = 2, Sunken = 3 }
public enum StatusBarPanelStyle { Text = 1, OwnerDraw = 2 }

public delegate void StatusBarDrawItemEventHandler(object? sender, StatusBarDrawItemEventArgs sbdevent);
public delegate void StatusBarPanelClickEventHandler(object? sender, StatusBarPanelClickEventArgs e);

public class StatusBarDrawItemEventArgs : DrawItemEventArgs
{
    public StatusBarDrawItemEventArgs(Graphics g, Font font, Rectangle r, int itemId, DrawItemState itemState, StatusBarPanel panel)
        : base(g, font, r, itemId, itemState) => Panel = panel;

    public StatusBarDrawItemEventArgs(Graphics g, Font font, Rectangle r, int itemId, DrawItemState itemState,
        StatusBarPanel panel, Color foreColor, Color backColor) : base(g, font, r, itemId, itemState, foreColor, backColor) =>
        Panel = panel;

    public StatusBarPanel Panel { get; }
}

public class StatusBarPanelClickEventArgs(StatusBarPanel statusBarPanel, MouseButtons button, int clicks, int x, int y)
    : MouseEventArgs(button, clicks, x, y, 0)
{
    public StatusBarPanel StatusBarPanel { get; } = statusBarPanel;
}

[DefaultProperty(nameof(Text))]
public class StatusBarPanel : Component, ISupportInitialize
{
    private bool _initializing;
    private int _width = 100;
    private int _minWidth = 10;
    private string _name = string.Empty;

    [Localizable(true)]
    [DefaultValue(HorizontalAlignment.Left)]
    public HorizontalAlignment Alignment
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(HorizontalAlignment));
            field = value;
            Changed();
        }
    }

    [Browsable(false)]
    [DefaultValue(StatusBarPanelAutoSize.None)]
    public StatusBarPanelAutoSize AutoSize
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(StatusBarPanelAutoSize));
            field = value;
            Changed();
        }
    } = StatusBarPanelAutoSize.None;

    [Browsable(false)]
    [DefaultValue(StatusBarPanelBorderStyle.Sunken)]
    public StatusBarPanelBorderStyle BorderStyle
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(StatusBarPanelBorderStyle));
            field = value;
            Changed();
        }
    } = StatusBarPanelBorderStyle.Sunken;

    [Localizable(true)]
    [DefaultValue(null)]
    public Icon? Icon { get; set { field = value; Changed(); } }

    [Localizable(true)]
    [DefaultValue(10)]
    public int MinWidth
    {
        get => _minWidth;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _minWidth = value;
            if (!_initializing) _width = Math.Max(value, _width);
            Changed();
        }
    }

    [Localizable(true)]
    [AllowNull]
    public string Name
    {
        get => Site?.Name ?? _name;
        set
        {
            _name = value ?? string.Empty;
            if (Site != null) Site.Name = _name;
        }
    }

    [Browsable(false)]
    public StatusBar? Parent { get; private set; }

    [Browsable(false)]
    [DefaultValue(StatusBarPanelStyle.Text)]
    public StatusBarPanelStyle Style
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(StatusBarPanelStyle));
            field = value;
            Changed();
        }
    } = StatusBarPanelStyle.Text;

    [DefaultValue(null)]
    public object? Tag { get; set; }

    [Localizable(true)]
    [DefaultValue("")]
    [AllowNull]
    public string Text { get; set { field = value ?? string.Empty; Changed(); } } = string.Empty;

    [Localizable(true)]
    [DefaultValue("")]
    [AllowNull]
    public string ToolTipText { get; set => field = value ?? string.Empty; } = string.Empty;

    [Localizable(true)]
    [DefaultValue(100)]
    public int Width
    {
        get => _width;
        set
        {
            if (!_initializing && value < MinWidth) throw new ArgumentOutOfRangeException(nameof(value));
            _width = value;
            Changed();
        }
    }

    internal Rectangle Bounds { get; private set; }

    internal void SetParent(StatusBar? owner)
    {
        Parent = owner;
        Bounds = Rectangle.Empty;
    }

    internal void Arrange(Rectangle bounds)
    {
        Bounds = bounds;
        if (AutoSize != StatusBarPanelAutoSize.None) _width = bounds.Width;
    }

    private void Changed()
    {
        if (!_initializing) Parent?.ItemsChanged();
    }

    public void BeginInit() => _initializing = true;

    public void EndInit()
    {
        _initializing = false;
        _width = Math.Max(_minWidth, _width);
        Changed();
    }

    public override string ToString() => $"StatusBarPanel: {{{Text}}}";

    protected override void Dispose(bool disposing)
    {
        if (disposing) Parent?.Panels.Remove(this);
        base.Dispose(disposing);
    }
}
