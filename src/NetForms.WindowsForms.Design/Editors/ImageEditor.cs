using System.Drawing.Imaging;
using System.IO;

namespace System.Drawing.Design;

public class ImageEditor : UITypeEditor
{
    protected virtual Type[] GetImageExtenders() => [typeof(BitmapEditor), typeof(MetafileEditor)];
    protected static string CreateExtensionsString(string[] extensions, string sep) =>
        string.Join(sep, extensions.Select(ext => "*." + ext));

    protected static string CreateFilterEntry(ImageEditor e)
    {
        var extensions = e.GetExtensions();
        return e.GetFileDialogDescription() + "(" + CreateExtensionsString(extensions, ",") + ")|" +
            CreateExtensionsString(extensions, ";");
    }

    protected virtual string[] GetExtensions() => GetImageExtenders()
        .Where(type => type != GetType() && typeof(ImageEditor).IsAssignableFrom(type))
        .SelectMany(type => ((ImageEditor)Activator.CreateInstance(type)!).GetExtensions())
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    protected virtual string GetFileDialogDescription() => EditorServices.Russian ? "Все файлы изображений" : "All image files";
    protected virtual Image LoadFromStream(Stream stream) => Image.FromStream(stream);
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;
    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;
    public override void PaintValue(PaintValueEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Value is Image image) e.Graphics.DrawImage(image, e.Bounds);
    }

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) == null) return value;
        var filters = new List<string> { CreateFilterEntry(this) };
        if (GetType() == typeof(ImageEditor))
            foreach (Type type in GetImageExtenders())
                if (Activator.CreateInstance(type) is ImageEditor editor) filters.Add(CreateFilterEntry(editor));
        using var dialog = new OpenFileDialog { Filter = string.Join('|', filters) };
        if (dialog.ShowDialog(EditorServices.Owner(provider)) != DialogResult.OK) return value;
        using var stream = dialog.OpenFile();
        return LoadFromStream(stream);
    }
}

public class BitmapEditor : ImageEditor
{
    protected static List<string> BitmapExtensions = ["bmp", "gif", "jpg", "jpeg", "png", "ico"];
    protected override string GetFileDialogDescription() => EditorServices.Russian ? "Файлы точечных рисунков" : "Bitmap files";
    protected override string[] GetExtensions() => BitmapExtensions.ToArray();
    protected override Image LoadFromStream(Stream stream) => new Bitmap(stream);
}

public class MetafileEditor : ImageEditor
{
    protected override string GetFileDialogDescription() => EditorServices.Russian ? "Метафайлы" : "Metafiles";
    protected override string[] GetExtensions() => ["emf", "wmf"];
    protected override Image LoadFromStream(Stream stream) => new Metafile(stream);
}

public class IconEditor : UITypeEditor
{
    protected static string CreateExtensionsString(string[] extensions, string sep) =>
        string.Join(sep, extensions.Select(ext => "*." + ext));
    protected static string CreateFilterEntry(IconEditor editor)
    {
        var extensions = editor.GetExtensions();
        return editor.GetFileDialogDescription() + "(" + CreateExtensionsString(extensions, ",") + ")|" +
            CreateExtensionsString(extensions, ";");
    }
    protected virtual string GetFileDialogDescription() => EditorServices.Russian ? "Файлы значков" : "Icon files";
    protected virtual string[] GetExtensions() => ["ico"];
    protected virtual Icon LoadFromStream(Stream stream) => new Icon(stream);
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;
    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;
    public override void PaintValue(PaintValueEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Value is Icon icon) e.Graphics.DrawIcon(icon, e.Bounds);
    }

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) == null) return value;
        using var dialog = new OpenFileDialog { Filter = CreateFilterEntry(this) };
        if (dialog.ShowDialog(EditorServices.Owner(provider)) != DialogResult.OK) return value;
        using var stream = dialog.OpenFile();
        return LoadFromStream(stream);
    }
}
