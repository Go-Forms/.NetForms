using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>Default appearance supplied by a component's design site.</summary>
public sealed class AmbientProperties
{
    public Color BackColor { get; set; }
    public Color ForeColor { get; set; }
    public Cursor? Cursor { get; set; }
    public Font? Font { get; set; }
}

public partial class Control
{
    private AmbientProperties? _ambientProperties;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override ISite? Site
    {
        get => base.Site;
        set
        {
            var ambient = value?.GetService(typeof(AmbientProperties)) as AmbientProperties;
            if (ReferenceEquals(_ambientProperties, ambient))
            {
                base.Site = value;
                return;
            }

            var font = Font;
            var fore = ForeColor;
            var back = BackColor;
            _ambientProperties = ambient;
            base.Site = value;
            if (!Equals(font, Font)) OnFontChanged(EventArgs.Empty);
            if (fore != ForeColor) OnForeColorChanged(EventArgs.Empty);
            if (back != BackColor) OnBackColorChanged(EventArgs.Empty);
        }
    }

    private Color InheritedBackColor => _parent?.BackColor ??
        (this is not Form && _ambientProperties?.BackColor is { IsEmpty: false } color ? color : DefaultBackColor);

    private Color InheritedForeColor => _parent?.ForeColor ??
        (_ambientProperties?.ForeColor is { IsEmpty: false } color ? color : DefaultForeColor);
}
