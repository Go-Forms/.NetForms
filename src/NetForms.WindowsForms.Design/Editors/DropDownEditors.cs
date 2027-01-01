namespace System.Windows.Forms.Design;

internal static class DropDown
{
    internal static object? Choose(IServiceProvider provider, object? value, object[] values, Func<object, string> label,
        Action<Graphics, Rectangle, object>? draw = null)
    {
        if (EditorServices.Windows(provider) is not { } service) return value;
        using var list = new ListBox
        {
            IntegralHeight = false, Size = new Size(200, Math.Clamp(values.Length, 1, 10) * 22 + 4),
            ItemHeight = 22, DrawMode = DrawMode.OwnerDrawFixed
        };
        list.Items.AddRange(values);
        list.SelectedIndex = Array.IndexOf(values, value);
        list.DrawItem += (_, e) =>
        {
            e.DrawBackground();
            if ((uint)e.Index >= (uint)values.Length) return;
            var bounds = e.Bounds;
            var option = values[e.Index];
            if (draw != null)
            {
                draw(e.Graphics, new Rectangle(bounds.X + 3, bounds.Y + 2, 20, bounds.Height - 4), option);
                bounds.X += 28;
                bounds.Width = Math.Max(0, bounds.Width - 28);
            }
            TextRenderer.DrawText(e.Graphics, label(option), list.Font, bounds, e.ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            e.DrawFocusRectangle();
        };
        object? result = value;
        void ChooseItem()
        {
            if (list.SelectedIndex >= 0) result = values[list.SelectedIndex];
            service.CloseDropDown();
        }
        list.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left && list.IndexFromPoint(e.Location) >= 0) ChooseItem(); };
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; ChooseItem(); }
            else if (e.KeyCode == Keys.Escape) { e.Handled = true; service.CloseDropDown(); }
        };
        service.DropDownControl(list);
        return result;
    }

    internal static object? Sides<T>(IServiceProvider provider, object? value) where T : struct, Enum
    {
        if (EditorServices.Windows(provider) is not { } service) return value;
        using var list = new CheckedListBox { Size = new Size(150, 100), CheckOnClick = true };
        int bits = value is T flags ? Convert.ToInt32(flags) : 0;
        foreach (var side in Enum.GetValues<T>())
        {
            int mask = Convert.ToInt32(side);
            if (mask > 0 && (mask & (mask - 1)) == 0) list.Items.Add(side, (bits & mask) != 0);
        }
        bool cancel = false;
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Enter or Keys.Escape)) return;
            e.Handled = true;
            cancel = e.KeyCode == Keys.Escape;
            service.CloseDropDown();
        };
        service.DropDownControl(list);
        if (cancel) return value;
        int result = 0;
        foreach (var item in list.CheckedItems) result |= Convert.ToInt32(item);
        return (T)Enum.ToObject(typeof(T), result);
    }
}

public sealed class AnchorEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value) =>
        DropDown.Sides<AnchorStyles>(provider, value);
}

public class BorderSidesEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value) =>
        DropDown.Sides<ToolStripStatusLabelBorderSides>(provider, value);
}

public sealed class DockEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value) =>
        DropDown.Choose(provider, value, Enum.GetValues<DockStyle>().Cast<object>().ToArray(),
            item => item.ToString()!, (g, b, option) =>
            {
                g.DrawRectangle(SystemPens.ControlDark, b.X, b.Y, b.Width - 1, b.Height - 1);
                var rect = Rectangle.Inflate(b, -2, -2);
                switch ((DockStyle)option)
                {
                    case DockStyle.Top: rect.Height = 4; break;
                    case DockStyle.Bottom: rect.Y = rect.Bottom - 4; rect.Height = 4; break;
                    case DockStyle.Left: rect.Width = 4; break;
                    case DockStyle.Right: rect.X = rect.Right - 4; rect.Width = 4; break;
                    case DockStyle.None: return;
                }
                g.FillRectangle(SystemBrushes.Highlight, rect);
            });
}

public class ShortcutKeysEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) is not { } service) return value;
        using var editor = new TextBox { ReadOnly = true, Width = 210, Text = EditorServices.Russian ? "Нажмите сочетание клавиш" : "Press shortcut keys" };
        object? result = value;
        editor.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape) { service.CloseDropDown(); return; }
            if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu) return;
            if (e.KeyData is Keys.Back or Keys.Delete) result = Keys.None;
            else if (ToolStripManager.IsValidShortcut(e.KeyData)) result = e.KeyData;
            else return;
            service.CloseDropDown();
        };
        service.DropDownControl(editor);
        return result;
    }
}
