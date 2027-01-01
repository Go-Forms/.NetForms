using System.IO;

namespace System.Windows.Forms.Design;

internal static class EditorServices
{
    internal static bool Russian => Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
    internal static IWindowsFormsEditorService? Windows(IServiceProvider? provider) =>
        provider?.GetService(typeof(IWindowsFormsEditorService)) as IWindowsFormsEditorService;
    internal static IWin32Window? Owner(IServiceProvider? provider) =>
        (provider?.GetService(typeof(IUIService)) as IUIService)?.GetDialogOwnerWindow();
}

public class FileNameEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) == null) return value;
        using var dialog = new OpenFileDialog();
        InitializeDialog(dialog);
        if (value is string file) dialog.FileName = file;
        return dialog.ShowDialog(EditorServices.Owner(provider)) == DialogResult.OK ? dialog.FileName : value;
    }
    protected virtual void InitializeDialog(OpenFileDialog openFileDialog)
    {
        ArgumentNullException.ThrowIfNull(openFileDialog);
        openFileDialog.Filter = EditorServices.Russian ? "Все файлы (*.*)|*.*" : "All files (*.*)|*.*";
        openFileDialog.Title = EditorServices.Russian ? "Открыть файл" : "Open file";
    }
}

public class FolderNameEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) == null) return value;
        using var dialog = new FolderBrowser { InitialPath = value as string };
        InitializeDialog(dialog);
        return dialog.ShowDialog(EditorServices.Owner(provider)) == DialogResult.OK ? dialog.DirectoryPath : value;
    }

    protected virtual void InitializeDialog(FolderBrowser folderBrowser) { }

    protected enum FolderBrowserFolder
    {
        Desktop = 0, Favorites = 6, MyComputer = 17, MyDocuments = 5, MyPictures = 39,
        NetAndDialUpConnections = 49, NetworkNeighborhood = 18, Printers = 4, Recent = 8,
        SendTo = 9, StartMenu = 11, Templates = 21
    }

    [Flags]
    protected enum FolderBrowserStyles
    {
        BrowseForComputer = 4096, BrowseForEverything = 16384, BrowseForPrinter = 8192,
        RestrictToDomain = 2, RestrictToFilesystem = 1, RestrictToSubfolders = 8, ShowTextBox = 16
    }

    protected sealed class FolderBrowser : Component
    {
        public FolderBrowserStyles Style { get; set; } = FolderBrowserStyles.RestrictToFilesystem;
        public FolderBrowserFolder StartLocation { get; set; }
        public string Description { get; set; } = string.Empty;
        public string DirectoryPath { get; private set; } = string.Empty;
        internal string? InitialPath { get; set; }
        public DialogResult ShowDialog() => ShowDialog(null);
        public DialogResult ShowDialog(IWin32Window? owner)
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = Description,
                SelectedPath = InitialPath ?? DirectoryPath,
                ShowNewFolderButton = (Style & (FolderBrowserStyles.BrowseForPrinter | FolderBrowserStyles.BrowseForComputer)) == 0,
            };
            var folder = (Environment.SpecialFolder)StartLocation;
            if (Enum.IsDefined(folder)) dialog.RootFolder = folder;
            var result = dialog.ShowDialog(owner);
            if (result == DialogResult.OK) DirectoryPath = dialog.SelectedPath;
            return result;
        }
    }
}

public class ImageListImageEditor : ImageEditor
{
    protected override Type[] GetImageExtenders() => [typeof(BitmapEditor)];
    protected override string GetFileDialogDescription() => base.GetFileDialogDescription();
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) == null) return value;
        using var dialog = new OpenFileDialog { Filter = CreateFilterEntry(this), Multiselect = true };
        if (dialog.ShowDialog(EditorServices.Owner(provider)) != DialogResult.OK) return value;
        var images = new List<Image>();
        try
        {
            foreach (string file in dialog.FileNames)
            {
                using var stream = File.OpenRead(file);
                images.Add(LoadFromStream(stream));
            }
            return images.Count == 1 ? images[0] : images.ToArray();
        }
        catch
        {
            foreach (var image in images) image.Dispose();
            throw;
        }
    }
    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;
    public override void PaintValue(PaintValueEventArgs e) => base.PaintValue(e);
}
