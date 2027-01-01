using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;

namespace System.Windows.Forms;

public enum ToolBarAppearance { Normal, Flat }
public enum ToolBarButtonStyle { PushButton = 1, ToggleButton = 2, Separator = 3, DropDownButton = 4 }
public enum ToolBarTextAlign { Underneath, Right }

public delegate void ToolBarButtonClickEventHandler(object? sender, ToolBarButtonClickEventArgs e);

public class ToolBarButtonClickEventArgs(ToolBarButton button) : EventArgs
{
    public ToolBarButton Button { get; set; } = button;
}

[DefaultProperty(nameof(Text))]
public class ToolBarButton : Component
{
    private string _name = string.Empty;
    private int _imageIndex = -1;
    private string _imageKey = string.Empty;

    public ToolBarButton() { }
    public ToolBarButton(string? text) => Text = text;

    [Browsable(false)]
    [DefaultValue(null)]
    public Menu? DropDownMenu
    {
        get;
        set
        {
            if (value is not (null or ContextMenu))
                throw new ArgumentException("Only a context menu can be shown below a toolbar button.", nameof(value));
            field = value;
        }
    }

    [Localizable(true)]
    [DefaultValue(true)]
    public bool Enabled { get; set { field = value; Parent?.Invalidate(); } } = true;

    [Localizable(true)]
    [DefaultValue(-1)]
    [RelatedImageList("Parent.ImageList")]
    [TypeConverter(typeof(ImageIndexConverter))]
    public int ImageIndex
    {
        get => Parent?.ImageList is { } list ? Math.Min(_imageIndex, list.Images.Count - 1) : _imageIndex;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
            _imageKey = string.Empty;
            _imageIndex = value;
            Parent?.ItemsChanged();
        }
    }

    [Localizable(true)]
    [DefaultValue("")]
    [AllowNull]
    [RelatedImageList("Parent.ImageList")]
    [TypeConverter(typeof(ImageKeyConverter))]
    public string ImageKey
    {
        get => _imageKey;
        set
        {
            _imageIndex = -1;
            _imageKey = value ?? string.Empty;
            Parent?.ItemsChanged();
        }
    }

    internal Image? Image => Parent?.ImageList is { } list
        ? list.Images.GetImage(_imageKey.Length == 0 ? ImageIndex : list.Images.IndexOfKey(_imageKey)) : null;

    [Browsable(false)]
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
    public ToolBar? Parent { get; private set; }

    internal void SetParent(ToolBar? bar)
    {
        Parent = bar;
        Rectangle = Rectangle.Empty;
    }

    [DefaultValue(false)]
    public bool PartialPush { get; set { field = value; Parent?.Invalidate(); } }

    [DefaultValue(false)]
    public bool Pushed { get; set { field = value; Parent?.Invalidate(); } }

    public Rectangle Rectangle { get; internal set; }

    [Browsable(false)]
    [DefaultValue(ToolBarButtonStyle.PushButton)]
    public ToolBarButtonStyle Style
    {
        get;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ToolBarButtonStyle));
            field = value;
            Parent?.ItemsChanged();
        }
    } = ToolBarButtonStyle.PushButton;

    [DefaultValue(null)]
    public object? Tag { get; set; }

    [Localizable(true)]
    [DefaultValue("")]
    [AllowNull]
    public string Text { get; set { field = value ?? string.Empty; Parent?.ItemsChanged(); } } = string.Empty;

    [Localizable(true)]
    [DefaultValue("")]
    [AllowNull]
    public string ToolTipText { get; set => field = value ?? string.Empty; } = string.Empty;

    [Localizable(true)]
    [DefaultValue(true)]
    public bool Visible
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Parent?.ItemsChanged();
        }
    } = true;

    public override string ToString() => $"ToolBarButton: {Text}, Style: {Style}";

    protected override void Dispose(bool disposing)
    {
        if (disposing) Parent?.Buttons.Remove(this);
        base.Dispose(disposing);
    }
}
