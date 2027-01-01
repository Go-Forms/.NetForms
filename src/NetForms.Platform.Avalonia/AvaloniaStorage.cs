using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;

namespace NetForms.Platform.Avalonia;

internal static class AvaloniaStorage
{
    public static async Task<IPlatformFile?> OpenAsync(IStorageProvider provider, FileDialogOptions options)
    {
        var files = await OpenFilesAsync(provider, options, multiple: false);
        if (files.Count == 0) return null;
        for (int i = 1; i < files.Count; i++) files[i].Dispose();
        return new File(files[0]);
    }

    public static async Task<IPlatformFile?> SaveAsync(IStorageProvider provider, FileDialogOptions options)
    {
        var file = await ChooseSaveFileAsync(provider, options);
        return file == null ? null : new File(file);
    }

    internal static async Task<IReadOnlyList<IStorageFile>> OpenFilesAsync(IStorageProvider provider, FileDialogOptions options, bool multiple)
    {
        if (!provider.CanOpen) throw new PlatformNotSupportedException("The host does not support file upload/open.");
        using var start = await StartLocationAsync(provider, options);
        var types = Types(options.Filter);
        var result = await provider.OpenFilePickerWithResultAsync(new FilePickerOpenOptions
        {
            Title = options.Title,
            AllowMultiple = multiple,
            SuggestedStartLocation = start,
            SuggestedFileName = options.FileName,
            FileTypeFilter = types,
            SuggestedFileType = Suggested(types, options.FilterIndex)
        });
        if (result.Files.Count > 0) RememberSelection(options, types, result.SelectedFileType);
        return result.Files;
    }

    internal static async Task<IStorageFile?> ChooseSaveFileAsync(IStorageProvider provider, FileDialogOptions options)
    {
        if (!provider.CanSave) throw new PlatformNotSupportedException("The host does not support file download/save.");
        using var start = await StartLocationAsync(provider, options);
        var types = Types(options.Filter);
        var result = await provider.SaveFilePickerWithResultAsync(new FilePickerSaveOptions
        {
            Title = options.Title,
            SuggestedFileName = options.FileName,
            SuggestedStartLocation = start,
            FileTypeChoices = types,
            SuggestedFileType = Suggested(types, options.FilterIndex),
            DefaultExtension = options.GetDefaultExtension(),
            ShowOverwritePrompt = options.OverwritePrompt
        });
        if (result.File != null) RememberSelection(options, types, result.SelectedFileType);
        return result.File;
    }

    internal static async Task<string[]?> ChooseFoldersAsync(IStorageProvider provider, FolderDialogOptions options)
    {
        using var start = await StartLocationAsync(provider, options);
        var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = options.Title,
            AllowMultiple = options.Multiselect,
            SuggestedStartLocation = start
        });
        return Paths(folders);
    }

    internal static string[]? Paths(IReadOnlyList<IStorageItem> items)
    {
        if (items.Count == 0) return null;
        var paths = new string[items.Count];
        try
        {
            for (int i = 0; i < items.Count; i++) paths[i] = items[i].Path.LocalPath;
            return paths;
        }
        finally
        {
            foreach (var item in items) item.Dispose();
        }
    }

    private static async Task<IStorageFolder?> StartLocationAsync(IStorageProvider provider, PickerOptions options)
    {
        // Web pickers require transient user activation and cannot resolve local paths.
        if (OperatingSystem.IsBrowser() || string.IsNullOrEmpty(options.InitialDirectory)) return null;
        try { return await provider.TryGetFolderFromPathAsync(options.InitialDirectory); }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static FilePickerFileType? Suggested(List<FilePickerFileType>? types, int index) =>
        types != null && index >= 1 && index <= types.Count ? types[index - 1] : null;

    private static void RememberSelection(FileDialogOptions options, List<FilePickerFileType>? types, FilePickerFileType? selected)
    {
        if (selected == null || types == null) return;
        int index = types.IndexOf(selected);
        if (index < 0) index = types.FindIndex(t => t.Name == selected.Name);
        if (index >= 0) options.FilterIndex = index + 1;
    }

    private static List<FilePickerFileType>? Types(string filter)
    {
        if (string.IsNullOrEmpty(filter)) return null;
        var parts = filter.Split('|');
        var types = new List<FilePickerFileType>();
        for (int i = 0; i + 1 < parts.Length; i += 2)
            types.Add(new(parts[i]) { Patterns = parts[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) });
        return types;
    }
    private sealed class File(IStorageFile file) : IPlatformFile
    {
        public string Name => file.Name;
        public Task<Stream> OpenReadAsync() => file.OpenReadAsync();
        public Task<Stream> OpenWriteAsync() => file.OpenWriteAsync();
        public void Dispose() => file.Dispose();
    }
}
