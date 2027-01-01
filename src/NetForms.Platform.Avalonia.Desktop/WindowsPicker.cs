using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace NetForms.Platform.Avalonia;

/// <summary>Windows common item dialogs for synchronous desktop requests with shell-specific options.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsPicker : IDisposable
{
    private static readonly Guid OpenClass = new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
    private static readonly Guid SaveClass = new("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B");
    private const int Cancelled = unchecked((int)0x800704C7);
    private const uint ReadOnlyId = 0x100, HelpId = 0x101, DescriptionId = 0x102;
    private readonly PickerOptions _options;
    private readonly IFileDialog _dialog;
    private readonly bool _save;
    private uint? _cookie;
    private string[]? _result;
    private ExceptionDispatchInfo? _callbackError;
    private bool _disposed;

    internal static bool Available => RuntimeFeature.IsDynamicCodeSupported &&
        Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;

    internal WindowsPicker(PickerOptions options, bool save)
    {
        _options = options;
        _save = save;
        var type = Type.GetTypeFromCLSID(save ? SaveClass : OpenClass, throwOnError: true)!;
        _dialog = (IFileDialog)Activator.CreateInstance(type)!;
        try
        {
            Configure();
            if (options is FileDialogOptions file && (file.ConfirmSelection != null || file.RequestHelp != null))
            {
                _dialog.Advise(new DialogEvents(this), out uint cookie);
                _cookie = cookie;
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void Configure()
    {
        if (_options.ClientGuid is Guid id) _dialog.SetClientGuid(id);
        Flags = Options(_options, _save);
        if (!string.IsNullOrEmpty(_options.Title))
        {
            if (_options is FolderDialogOptions { UseDescriptionForTitle: false })
                ((IFileDialogCustomize)_dialog).AddText(DescriptionId, _options.Title);
            else _dialog.SetTitle(_options.Title);
        }
        string start = _options.InitialDirectory;
        if (_options is FileDialogOptions file)
        {
            if (!string.IsNullOrEmpty(file.FileName))
            {
                if (Path.IsPathFullyQualified(file.FileName)) start = Path.GetDirectoryName(file.FileName) ?? start;
                _dialog.SetFileName(Path.GetFileName(file.FileName));
            }
            if (!string.IsNullOrEmpty(file.Filter))
            {
                var parts = file.Filter.Split('|');
                if (parts.Length % 2 != 0) throw new ArgumentException("Invalid filter.", nameof(file.Filter));
                var filters = new FilterSpec[parts.Length / 2];
                for (int i = 0; i < filters.Length; i++)
                    filters[i] = new FilterSpec { Name = parts[i * 2], Pattern = parts[i * 2 + 1] };
                _dialog.SetFileTypes(filters.Length, filters);
                if (file.FilterIndex >= 1 && file.FilterIndex <= filters.Length) _dialog.SetFileTypeIndex(file.FilterIndex);
            }
            if (file.AddExtension && !string.IsNullOrEmpty(file.DefaultExt)) _dialog.SetDefaultExtension(file.DefaultExt);

            if (file.ShowReadOnly && !_save)
                ((IFileDialogCustomize)_dialog).AddCheckButton(ReadOnlyId, file.ReadOnlyLabel, file.ReadOnlyChecked);
            if (file.RequestHelp != null) ((IFileDialogCustomize)_dialog).AddPushButton(HelpId, file.HelpLabel);
            foreach (var place in file.CustomPlaces)
            {
                if (GetItem(place.Path, place.KnownFolderGuid) is not { } item) continue;
                try { _dialog.AddPlace(item, 0); }
                catch (COMException) { /* The shell can decline a duplicate or unavailable shortcut. */ }
                finally { Marshal.ReleaseComObject(item); }
            }
        }
        if (_options is FolderDialogOptions folder && !string.IsNullOrEmpty(folder.SelectedPath))
        {
            string path = Path.TrimEndingDirectorySeparator(folder.SelectedPath);
            if (Directory.Exists(path))
            {
                start = Path.GetDirectoryName(path) ?? path;
                if (Path.GetFileName(path) is { Length: > 0 } name) _dialog.SetFileName(name);
            }
        }
        if (!string.IsNullOrEmpty(start) && GetItem(start, Guid.Empty) is { } location)
        {
            try
            {
                _dialog.SetDefaultFolder(location);
                _dialog.SetFolder(location);
            }
            finally { Marshal.ReleaseComObject(location); }
        }
    }

    private static IShellItem? GetItem(string path, Guid folder)
    {
        var iid = typeof(IShellItem).GUID;
        if (folder != Guid.Empty)
            return SHGetKnownFolderItem(folder, 0, IntPtr.Zero, iid, out var item) >= 0 ? item : null;
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return null;
        return SHCreateItemFromParsingName(Path.GetFullPath(path), IntPtr.Zero, iid, out var location) >= 0 ? location : null;
    }

    [Flags]
    internal enum PickerFlags : uint
    {
        OverwritePrompt = 2, NoChangeDir = 8, PickFolders = 0x20, ForceFileSystem = 0x40,
        NoValidate = 0x100, AllowMultiSelect = 0x200, PathMustExist = 0x800, FileMustExist = 0x1000,
        CreatePrompt = 0x2000, NoReadOnlyReturn = 0x8000, NoTestFileCreate = 0x10000,
        HidePinnedPlaces = 0x40000, NoDereferenceLinks = 0x100000, OkButtonNeedsInteraction = 0x200000,
        DontAddToRecent = 0x2000000, ForceShowHidden = 0x10000000,
        DefaultNoMiniMode = 0x20000000, ForcePreviewPaneOn = 0x40000000
    }

    internal PickerFlags Flags
    {
        get { _dialog.GetOptions(out uint flags); return (PickerFlags)flags; }
        private set => _dialog.SetOptions((uint)value);
    }

    internal int FilterIndex { get { _dialog.GetFileTypeIndex(out int index); return index; } }
    internal bool ReadOnlyChecked
    {
        get { ((IFileDialogCustomize)_dialog).GetCheckButtonState(ReadOnlyId, out bool value); return value; }
    }

    private static PickerFlags Options(PickerOptions options, bool save)
    {
        var flags = PickerFlags.ForceFileSystem;
        if (!options.ShowPinnedPlaces) flags |= PickerFlags.HidePinnedPlaces;
        if (!options.AddToRecent) flags |= PickerFlags.DontAddToRecent;
        if (options.ShowHiddenFiles) flags |= PickerFlags.ForceShowHidden;
        if (options.OkRequiresInteraction) flags |= PickerFlags.OkButtonNeedsInteraction;
        if (!save && options.Multiselect) flags |= PickerFlags.AllowMultiSelect;
        if (options is FolderDialogOptions) return flags | PickerFlags.PickFolders | PickerFlags.PathMustExist;
        if (options is FileDialogOptions file)
        {
            if (!file.ValidateNames) flags |= PickerFlags.NoValidate;
            if (file.CheckFileExists) flags |= PickerFlags.FileMustExist;
            if (file.CheckPathExists) flags |= PickerFlags.PathMustExist;
            if (!file.DereferenceLinks) flags |= PickerFlags.NoDereferenceLinks;
            if (file.RestoreDirectory) flags |= PickerFlags.NoChangeDir;
            if (!file.SelectReadOnly) flags |= PickerFlags.NoReadOnlyReturn;
            if (!save && file.ShowPreview) flags |= PickerFlags.ForcePreviewPaneOn;
            if (save && file.ExpandedMode) flags |= PickerFlags.DefaultNoMiniMode;
            if (save && file.ValidateNames && file.OverwritePrompt) flags |= PickerFlags.OverwritePrompt;
            if (save && file.ValidateNames && file.CreatePrompt) flags |= PickerFlags.CreatePrompt;
            if (save && !file.CheckWriteAccess) flags |= PickerFlags.NoTestFileCreate;
        }
        return flags;
    }

    internal static string[]? Show(IPlatformWindow? owner, PickerOptions options, bool save = false)
    {
        using var picker = new WindowsPicker(options, save);
        int hr = picker._dialog.Show(owner?.NativeHandle ?? IntPtr.Zero);
        picker._callbackError?.Throw();
        if (hr == Cancelled) return null;
        Marshal.ThrowExceptionForHR(hr);
        return picker._result ?? picker.ReadSelection();
    }

    private string[] ReadSelection()
    {
        if (_options is FileDialogOptions file)
        {
            if (!string.IsNullOrEmpty(file.Filter)) file.FilterIndex = FilterIndex;
            if (!_save && file.ShowReadOnly) file.ReadOnlyChecked = ReadOnlyChecked;
        }
        if (_save || !_options.Multiselect)
        {
            _dialog.GetResult(out var item);
            return [ReadPath(item)];
        }
        ((IFileOpenDialog)_dialog).GetResults(out var items);
        try
        {
            items.GetCount(out int count);
            var result = new string[count];
            for (int i = 0; i < count; i++)
            {
                items.GetItemAt(i, out var item);
                result[i] = ReadPath(item);
            }
            return result;
        }
        finally { Marshal.ReleaseComObject(items); }
    }

    private static string ReadPath(IShellItem item)
    {
        try { item.GetDisplayName(0x80058000, out string name); return name; } // SIGDN_FILESYSPATH
        finally { Marshal.ReleaseComObject(item); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { if (_cookie.HasValue) _dialog.Unadvise(_cookie.Value); }
        finally { Marshal.ReleaseComObject(_dialog); }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class DialogEvents(WindowsPicker owner) : IFileDialogEvents, IFileDialogControlEvents
    {
        public int OnFileOk(IntPtr dialog)
        {
            try
            {
                var files = owner.ReadSelection();
                // Returning S_FALSE leaves the dialog up when a FileOk handler vetoes the selection.
                if (owner._options is FileDialogOptions file && file.ConfirmSelection?.Invoke(files) == false) return 1;
                owner._result = files;
                return 0;
            }
            catch (Exception ex) { Fail(ex); return 1; }
        }

        public void OnButtonClicked(IntPtr controls, uint id)
        {
            if (id != HelpId || owner._options is not FileDialogOptions file) return;
            try { file.RequestHelp?.Invoke(); }
            catch (Exception ex) { Fail(ex); }
        }

        private void Fail(Exception ex)
        {
            owner._callbackError = ExceptionDispatchInfo.Capture(ex);
            owner._dialog.Close(Cancelled);
        }

        public void OnFolderChanging(IntPtr dialog, IntPtr folder) { }
        public void OnFolderChange(IntPtr dialog) { }
        public void OnSelectionChange(IntPtr dialog) { }
        public void OnShareViolation(IntPtr dialog, IntPtr item, out uint response) => response = 0;
        public void OnTypeChange(IntPtr dialog) { }
        public void OnOverwrite(IntPtr dialog, IntPtr item, out uint response) => response = 0;
        public void OnItemSelected(IntPtr controls, uint id, uint item) { }
        public void OnCheckButtonToggled(IntPtr controls, uint id, bool check) { }
        public void OnControlActivating(IntPtr controls, uint id) { }
    }
}
