using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Windows.Forms.Design;

namespace System.Windows.Forms;

public partial class PropertyGrid
{
    // Use managed dialogs for common editors that Windows supplies from its design assembly.
    private sealed class StandardValueEditor(Type type) : UITypeEditor
    {
        public static UITypeEditor? For(Type type) =>
            type == typeof(DateTime) || type == typeof(Color) || type == typeof(Font) ||
            type == typeof(Image) || type == typeof(Bitmap) || type == typeof(Icon)
                ? new StandardValueEditor(type) : null;

        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) =>
            type == typeof(DateTime) ? UITypeEditorEditStyle.DropDown : UITypeEditorEditStyle.Modal;

        public override bool GetPaintValueSupported(ITypeDescriptorContext? context) =>
            type != typeof(DateTime) && type != typeof(Font);

        public override void PaintValue(PaintValueEventArgs e)
        {
            switch (e.Value)
            {
                case Color color:
                    using (var brush = new SolidBrush(color)) e.Graphics.FillRectangle(brush, e.Bounds);
                    break;
                case Image image:
                    e.Graphics.DrawImage(image, e.Bounds);
                    break;
                case Icon icon:
                    e.Graphics.DrawIcon(icon, e.Bounds);
                    break;
            }
        }

        public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        {
            if (value is DateTime date)
            {
                if (provider.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService service)
                    return value;
                using var calendar = new MonthCalendar { MaxSelectionCount = 1 };
                if (date.Date >= calendar.MinDate && date.Date <= calendar.MaxDate) calendar.SetDate(date);
                var result = date;
                calendar.DateSelected += (_, e) =>
                {
                    result = DateTime.SpecifyKind(e.Start.Date.Add(date.TimeOfDay), date.Kind);
                    service.CloseDropDown();
                };
                service.DropDownControl(calendar);
                return result;
            }
            if (value is Color color)
            {
                using var dialog = new ColorDialog { Color = color, FullOpen = true };
                return dialog.ShowDialog() == DialogResult.OK ? dialog.Color : value;
            }
            if (type == typeof(Font))
            {
                using var dialog = new FontDialog();
                if (value is Font font) dialog.Font = font;
                return dialog.ShowDialog() == DialogResult.OK ? dialog.Font : value;
            }
            using var open = new OpenFileDialog
            {
                Filter = type == typeof(Icon) ? "Icon|*.ico" : "Image|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp"
            };
            if (open.ShowDialog() != DialogResult.OK) return value;
            return type == typeof(Icon) ? new Icon(open.FileName) : Image.FromFile(open.FileName);
        }
    }
}
