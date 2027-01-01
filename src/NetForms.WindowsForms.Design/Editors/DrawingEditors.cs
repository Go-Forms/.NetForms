namespace System.Drawing.Design;

public class ColorEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;
    public override void PaintValue(PaintValueEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Value is not Color color) return;
        using var brush = new SolidBrush(color);
        e.Graphics.FillRectangle(brush, e.Bounds);
    }

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        string custom = EditorServices.Russian ? "Другой цвет…" : "Custom color…";
        var colors = Enum.GetValues<KnownColor>().Select(Color.FromKnownColor).OrderBy(c => c.IsSystemColor)
            .ThenBy(c => c.Name, StringComparer.CurrentCulture).Cast<object>().Prepend(custom).ToArray();
        var selected = DropDown.Choose(provider, value, colors, option => option is Color c ? c.Name : custom,
            (g, b, item) =>
            {
                if (item is Color color)
                {
                    PaintValue(color, g, b);
                    g.DrawRectangle(SystemPens.ControlDark, b);
                }
            });
        if (selected is not string) return selected;
        using var dialog = new ColorDialog { Color = value is Color previous ? previous : Color.Black, FullOpen = true };
        return dialog.ShowDialog(EditorServices.Owner(provider)) == DialogResult.OK ? dialog.Color : value;
    }
}

public class CursorEditor : UITypeEditor
{
    public override bool IsDropDownResizable => true;
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        var converter = new CursorConverter();
        var cursors = converter.GetStandardValues(context).Cast<object>().ToArray();
        return DropDown.Choose(provider, value, cursors, item => converter.ConvertToString(item) ?? string.Empty,
            (g, b, item) => ((Cursor)item).DrawStretched(g, b));
    }
}

public class ContentAlignmentEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) is not { } service) return value;
        using var panel = new UserControl { Size = new Size(116, 95) };
        object? result = value;
        int index = 0;
        foreach (var option in Enum.GetValues<ContentAlignment>())
        {
            var button = new Button
            {
                Bounds = new Rectangle(2 + index % 3 * 38, 2 + index / 3 * 31, 36, 29),
                AccessibleName = option.ToString(), Text = "●", TextAlign = option,
                BackColor = Equals(option, value) ? SystemColors.Highlight : SystemColors.Control,
                ForeColor = Equals(option, value) ? SystemColors.HighlightText : SystemColors.ControlText,
                TabIndex = index++
            };
            button.Click += (_, _) => { result = option; service.CloseDropDown(); };
            panel.Controls.Add(button);
        }
        service.DropDownControl(panel);
        return result;
    }
}

public class FontEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) == null) return value;
        using var dialog = new FontDialog();
        if (value is Font font) dialog.Font = font;
        return dialog.ShowDialog(EditorServices.Owner(provider)) == DialogResult.OK ? dialog.Font : value;
    }
}

public class FontNameEditor : UITypeEditor
{
    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;
    public override void PaintValue(PaintValueEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Value is not string { Length: > 0 } name || e.Bounds.Height < 1) return;
        using var font = new Font(name, Math.Max(1f, e.Bounds.Height * 0.72f), FontStyle.Regular, GraphicsUnit.Pixel);
        TextRenderer.DrawText(e.Graphics, "Aa", font, e.Bounds, SystemColors.WindowText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
