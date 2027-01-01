using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using NetForms.Platform;

namespace System.Windows.Forms;

/// <summary>The base of the modal dialogs, as WinForms shapes it: <see cref="ShowDialog()"/> and <see cref="Reset"/>.</summary>
public abstract class CommonDialog : Component
{
    public CommonDialog() { }

    [Category("Data")]
    [Description("User-defined data associated with the object.")]
    [DefaultValue(null)]
    public object? Tag { get; set; }

    [Description("Occurs when the user clicks the Help button.")]
    public event EventHandler? HelpRequest;

    protected virtual void OnHelpRequest(EventArgs e) => HelpRequest?.Invoke(this, e);

    public abstract void Reset();

    /// <summary>Shows the dialog with the native owner handle when the platform exposes one.</summary>
    protected abstract bool RunDialog(IntPtr hwndOwner);

    protected virtual IntPtr HookProc(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam) => IntPtr.Zero;

    protected virtual IntPtr OwnerWndProc(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam)
    {
        if (msg == 0x0053) OnHelpRequest(EventArgs.Empty); // WM_HELP
        return IntPtr.Zero;
    }

    private protected static IntPtr ApplicationInstance
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return IntPtr.Zero;
            using var process = Diagnostics.Process.GetCurrentProcess();
            return process.MainModule?.BaseAddress ?? IntPtr.Zero;
        }
    }

    private protected void ConnectDialog(Form dialog)
    {
        dialog.Load += (_, _) => HookProc(dialog.Handle, 0x0110, IntPtr.Zero, IntPtr.Zero); // WM_INITDIALOG
        dialog.HelpRequested += (_, e) =>
        {
            OwnerWndProc(OwnerWindow?.Handle ?? IntPtr.Zero, 0x0053, IntPtr.Zero, IntPtr.Zero);
            e.Handled = true;
        };
    }

    public DialogResult ShowDialog() => ShowDialog(null);

    public DialogResult ShowDialog(IWin32Window? owner)
    {
        var previous = OwnerWindow;
        OwnerWindow = owner as Form ?? (owner as Control)?.FindForm() ?? Form.ActiveForm;
        try
        {
            var handle = OwnerWindow?.Handle ?? owner?.Handle ?? IntPtr.Zero;
            return RunDialog(handle) ? DialogResult.OK : DialogResult.Cancel;
        }
        finally { OwnerWindow = previous; }
    }

    /// <summary>The form the dialog is modal against; set by <see cref="ShowDialog(IWin32Window)"/>.</summary>
    private protected Form? OwnerWindow { get; private set; }
}

/// <summary>
/// The common base of the file pickers. The dialog itself is the system's: WinForms called
/// GetOpenFileName, we hand the request to the platform layer, which uses Avalonia's storage
/// provider (the XDG portal on Linux, the common item dialog on Windows).
/// </summary>
[DefaultEvent("FileOk")]
[DefaultProperty("FileName")]
public abstract class FileDialog : CommonDialog
{
    private string _fileName = string.Empty;
    private string[] _fileNames = Array.Empty<string>();
    private string? _defaultExt, _initialDirectory, _title;
    protected static readonly object EventFileOk = new();

    protected FileDialog() => Reset();

    [Description("Occurs when the user clicks the Open or Save button in the dialog box.")]
    public event CancelEventHandler? FileOk
    {
        add => Events.AddHandler(EventFileOk, value);
        remove => Events.RemoveHandler(EventFileOk, value);
    }

    protected void OnFileOk(CancelEventArgs e) => (Events[EventFileOk] as CancelEventHandler)?.Invoke(this, e);

    protected override IntPtr HookProc(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam) =>
        base.HookProc(hWnd, msg, wparam, lparam);

    protected virtual IntPtr Instance => ApplicationInstance;

    // The protected mask includes only the flags exposed by WinForms to derived file dialogs.
    protected int Options =>
        (this is OpenFileDialog { ReadOnlyChecked: true } ? 1 : 0) |
        (this is OpenFileDialog { ShowReadOnly: true } ? 0 : 4) |
        (RestoreDirectory ? 8 : 0) | (ShowHelp ? 16 : 0) | (ValidateNames ? 0 : 0x100) |
        (this is OpenFileDialog { Multiselect: true } ? 0x200 : 0) | (CheckPathExists ? 0x800 : 0) |
        (this is OpenFileDialog { SelectReadOnly: false } ? 0x8000 : 0) |
        (this is SaveFileDialog { CheckWriteAccess: false } ? 0x10000 : 0) |
        (ShowPinnedPlaces ? 0 : 0x40000) | (DereferenceLinks ? 0 : 0x100000) |
        (OkRequiresInteraction ? 0x200000 : 0) | (AddToRecent ? 0 : 0x2000000) |
        (ShowHiddenFiles ? 0x10000000 : 0) |
        (this is SaveFileDialog { ExpandedMode: true } ? 0x20000000 : 0) |
        (this is OpenFileDialog { ShowPreview: true } ? 0x40000000 : 0);

    [Category("Data")]
    [Description("The file first shown in the dialog box, or the last one selected by the user.")]
    [DefaultValue("")]
    [AllowNull]
    public virtual string FileName
    {
        get => _fileName;
        set
        {
            _fileName = value ?? string.Empty;
            _fileNames = value is null ? Array.Empty<string>() : new[] { value };
        }
    }

    [Description("Retrieves the file names of all selected files in the dialog box.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] FileNames => (string[])_fileNames.Clone();

    /// <summary>WinForms' filter string: "Text files (*.txt)|*.txt|All files (*.*)|*.*".</summary>
    [Category("Behavior")]
    [Description("The file filters to display in the dialog box, for example, \"C# files|*.cs|All files|*.*\".")]
    [DefaultValue("")]
    [Localizable(true)]
    [AllowNull]
    public string Filter
    {
        get => _filter;
        set
        {
            value ??= string.Empty;
            if (value.Length > 0 && value.Split('|').Length % 2 != 0)
                throw new ArgumentException("The filter string is not valid.", nameof(value));
            _filter = value;
        }
    }

    private string _filter = string.Empty;

    [Category("Behavior")]
    [Description("The index of the file filter selected in the dialog box. The first item has an index of 1.")]
    [DefaultValue(1)]
    public int FilterIndex { get; set; } = 1;

    [Category("Data")]
    [Description("The initial directory for the dialog box.")]
    [DefaultValue("")]
    [AllowNull]
    public string InitialDirectory { get => _initialDirectory ?? string.Empty; set => _initialDirectory = value; }

    [Category("Appearance")]
    [Description("The string to display in the title bar of the dialog box.")]
    [DefaultValue("")]
    [Localizable(true)]
    [AllowNull]
    public string Title { get => _title ?? string.Empty; set => _title = value; }

    [Category("Behavior")]
    [Description("The default file name extension. If the user types a file name, this extension is added at the end of the file name if one is not specified.")]
    [DefaultValue("")]
    [AllowNull]
    public string DefaultExt
    {
        get => _defaultExt ?? string.Empty;
        set => _defaultExt = value?.StartsWith('.') == true ? value[1..] : value;
    }

    [Category("Behavior")]
    [Description("Controls whether extensions are automatically added to file names.")]
    [DefaultValue(true)]
    public bool AddExtension { get; set; } = true;

    [Category("Behavior")]
    [Description("Checks that the specified file exists before returning from the dialog.")]
    [DefaultValue(false)]
    public virtual bool CheckFileExists { get; set; }

    [Category("Behavior")]
    [Description("Checks that the specified path exists before returning from the dialog.")]
    [DefaultValue(true)]
    public bool CheckPathExists { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether shortcuts are dereferenced before returning from the dialog.")]
    [DefaultValue(true)]
    public bool DereferenceLinks { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether the dialog box restores the current directory before closing.")]
    [DefaultValue(false)]
    public bool RestoreDirectory { get; set; }

    [Category("Behavior")]
    [Description("Enables the Help button.")]
    [DefaultValue(false)]
    public bool ShowHelp { get; set; }

    [Category("Behavior")]
    [Description("Controls whether multi-dotted extensions are supported.")]
    [DefaultValue(false)]
    public bool SupportMultiDottedExtensions { get; set; }

    [Category("Behavior")]
    [Description("Controls whether the dialog box ensures that file names do not contain invalid characters or sequences.")]
    [DefaultValue(true)]
    public bool ValidateNames { get; set; } = true;

    [Category("Behavior")]
    [Description("Add the selected item to the list of recent documents.")]
    [DefaultValue(true)]
    public bool AddToRecent { get; set; } = true;

    [Category("Behavior")]
    [Description("Show hidden and system items in the picker.")]
    [DefaultValue(false)]
    public bool ShowHiddenFiles { get; set; }

    [Category("Behavior")]
    [Description("Show pinned locations in the navigation pane.")]
    [DefaultValue(true)]
    public bool ShowPinnedPlaces { get; set; } = true;

    [Category("Behavior")]
    [Description("Require a user action before enabling the confirmation button.")]
    [DefaultValue(false)]
    public bool OkRequiresInteraction { get; set; }

    [DefaultValue(true)]
    public bool AutoUpgradeEnabled { get; set; } = true;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Guid? ClientGuid { get; set; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public FileDialogCustomPlacesCollection CustomPlaces { get; } = new();

    public override void Reset()
    {
        _fileName = string.Empty;
        _fileNames = Array.Empty<string>();
        _filter = string.Empty;
        FilterIndex = 1;
        InitialDirectory = string.Empty;
        Title = string.Empty;
        DefaultExt = string.Empty;
        AddExtension = true;
        AddToRecent = true;
        ShowHiddenFiles = false;
        ShowPinnedPlaces = true;
        OkRequiresInteraction = false;
        ClientGuid = null;
        CustomPlaces.Clear();
        DereferenceLinks = true;
        ShowHelp = false;
        SupportMultiDottedExtensions = false;
        CheckFileExists = false;
        CheckPathExists = true;
        RestoreDirectory = false;
        ValidateNames = true;
    }

    private protected FileDialogOptions BuildOptions() => new()
    {
        Title = Title,
        Filter = _filter,
        FilterIndex = FilterIndex,
        InitialDirectory = string.IsNullOrEmpty(InitialDirectory) && Path.IsPathFullyQualified(_fileName)
            ? Path.GetDirectoryName(_fileName) ?? string.Empty : InitialDirectory,
        FileName = _fileName.Length > 0 ? Path.GetFileName(_fileName) : string.Empty,
        DefaultExt = DefaultExt,
        AddExtension = AddExtension,
        SupportMultiDottedExtensions = SupportMultiDottedExtensions,
        ClientGuid = ClientGuid,
        AddToRecent = AddToRecent,
        ShowHiddenFiles = ShowHiddenFiles,
        ShowPinnedPlaces = ShowPinnedPlaces,
        OkRequiresInteraction = OkRequiresInteraction,
        CheckFileExists = CheckFileExists,
        CheckPathExists = CheckPathExists,
        ValidateNames = ValidateNames,
        DereferenceLinks = DereferenceLinks,
        RestoreDirectory = RestoreDirectory,
        HelpLabel = SystemStrings.Get("Help"),
        ReadOnlyLabel = SystemStrings.Get("Open as read-only"),
        CustomPlaces = CustomPlaces.Where(p => p != null).Select(p => new FileDialogPlace(p.Path, p.KnownFolderGuid)).ToArray(),
    };

    private bool Accept(string[]? paths, FileDialogOptions options)
    {
        if (paths == null || paths.Length == 0) return false;
        var oldNames = _fileNames;
        int oldFilter = FilterIndex;
        bool oldReadOnly = this is OpenFileDialog { ReadOnlyChecked: true };
        _fileNames = (string[])paths.Clone();
        if (options.ValidateNames && options.GetDefaultExtension() is { } ext)
        {
            for (int i = 0; i < _fileNames.Length; i++)
            {
                if (Path.HasExtension(_fileNames[i])) continue;
                string candidate = Path.ChangeExtension(_fileNames[i], ext);
                if (!options.CheckFileExists || File.Exists(candidate)) _fileNames[i] = candidate;
            }
        }
        _fileName = _fileNames[0];
        FilterIndex = options.FilterIndex;
        if (this is OpenFileDialog open) open.ReadOnlyChecked = options.ReadOnlyChecked;
        var e = new CancelEventArgs();
        bool accepted = false;
        try
        {
            OnFileOk(e);
            accepted = !e.Cancel;
            return accepted;
        }
        finally
        {
            if (!accepted)
            {
                _fileNames = oldNames;
                _fileName = oldNames.Length == 0 ? string.Empty : oldNames[0];
                FilterIndex = oldFilter;
                if (this is OpenFileDialog dialog) dialog.ReadOnlyChecked = oldReadOnly;
            }
        }
    }

    private protected IPlatformWindow? OwnerPlatformWindow => OwnerWindow?.PlatformWindow;

    private protected bool ChooseFiles(FileDialogOptions options, bool save)
    {
        bool? accepted = null;
        if (ShowHelp) options.RequestHelp = () => OnHelpRequest(EventArgs.Empty);
        options.ConfirmSelection = paths =>
        {
            bool result = Accept(paths, options);
            accepted = result;
            return result;
        };
        try
        {
            string[]? paths;
            if (save)
            {
                string? path = Application.Platform.ShowSaveFileDialog(OwnerPlatformWindow, options);
                paths = path == null ? null : new[] { path };
            }
            else paths = Application.Platform.ShowOpenFileDialog(OwnerPlatformWindow, options);
            // Some storage providers return only a final result and have no pre-close callback.
            return accepted ?? Accept(paths, options);
        }
        finally
        {
            options.ConfirmSelection = null;
            options.RequestHelp = null;
        }
    }

    public override string ToString() => base.ToString() + ": Title: " + Title + ", FileName: " + _fileName;

    protected override bool RunDialog(IntPtr hWndOwner)
    {
        var options = BuildOptions();
        if (this is OpenFileDialog open)
        {
            options.Multiselect = open.Multiselect;
            options.ShowPreview = open.ShowPreview;
            options.SelectReadOnly = open.SelectReadOnly;
            options.ShowReadOnly = open.ShowReadOnly;
            options.ReadOnlyChecked = open.ReadOnlyChecked;
        }
        return ChooseFiles(options, save: false);
    }
}

public class OpenFileDialog : FileDialog
{

    /// <summary>The chosen file's name without its folder (<see cref="FileDialog.FileName"/> less the path).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SafeFileName => System.IO.Path.GetFileName(FileName);

    /// <summary>The chosen files' names without their folders.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] SafeFileNames => Array.ConvertAll(FileNames, f => System.IO.Path.GetFileName(f));

    /// <summary>Whether the user may select read-only files.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Indicates whether the read-only check box is selectable.")]
    public bool SelectReadOnly { get; set; } = true;
    [Category("Behavior")]
    [Description("Controls whether multiple files can be selected in the dialog.")]
    [DefaultValue(false)]
    public bool Multiselect { get; set; }

    [Category("Behavior")]
    [Description("The state of the read-only check box in the dialog.")]
    [DefaultValue(false)]
    public bool ReadOnlyChecked { get; set; }

    [Category("Behavior")]
    [Description("Controls whether to show the read-only check box in the dialog.")]
    [DefaultValue(false)]
    public bool ShowReadOnly { get; set; }

    [Category("Behavior")]
    [Description("Controls whether the dialog box shows a preview for selected files.")]
    [DefaultValue(false)]
    public bool ShowPreview { get; set; }

    public override void Reset()
    {
        base.Reset();
        Multiselect = false;
        ReadOnlyChecked = false;
        ShowReadOnly = false;
        ShowPreview = false;
        SelectReadOnly = true;
        CheckFileExists = true;
    }

    public Stream OpenFile()
    {
        if (FileName.Length == 0) throw new ArgumentNullException(nameof(FileName));
        return new FileStream(FileName, FileMode.Open, FileAccess.Read);
    }

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Category("Behavior")]
    [DefaultValue(true)]
    [Localizable(false)]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool CheckFileExists { get => base.CheckFileExists; set => base.CheckFileExists = value; }
}

public class SaveFileDialog : FileDialog
{
    [Category("Behavior")]
    [Description("Check write access before accepting a file name.")]
    [DefaultValue(true)]
    public bool CheckWriteAccess { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether to prompt the user when an existing file is about to be overwritten. It is only applicable if 'ValidateNames' is set to true.")]
    [DefaultValue(true)]
    public bool OverwritePrompt { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether to prompt the user when a new file is about to be created. It is only applicable if 'ValidateNames' is set to true.")]
    [DefaultValue(false)]
    public bool CreatePrompt { get; set; }

    [Category("Behavior")]
    [Description("Controls whether the dialog box is always opened in the expanded mode.")]
    [DefaultValue(true)]
    public bool ExpandedMode { get; set; } = true;

    public override void Reset()
    {
        base.Reset();
        OverwritePrompt = true;
        ExpandedMode = true;
        CheckWriteAccess = true;
        CreatePrompt = false;
        CheckFileExists = false;
    }

    protected override bool RunDialog(IntPtr hWndOwner)
    {
        var options = BuildOptions();
        options.OverwritePrompt = OverwritePrompt;
        options.CreatePrompt = CreatePrompt;
        options.CheckWriteAccess = CheckWriteAccess;
        options.ExpandedMode = ExpandedMode;
        return ChooseFiles(options, save: true);
    }

    public Stream OpenFile()
    {
        if (FileName.Length == 0) throw new ArgumentNullException(nameof(FileName));
        return new FileStream(FileName, FileMode.Create, FileAccess.ReadWrite);
    }
}

[DefaultEvent("HelpRequest")]
[DefaultProperty("SelectedPath")]
public class FolderBrowserDialog : CommonDialog
{
    private string[] _selectedPaths = Array.Empty<string>();
    private string? _description, _initialDirectory;

    public FolderBrowserDialog() => Reset();

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Guid? ClientGuid { get; set; }

    [Category("Folder Browsing")]
    [Description("The path of the folder first selected in the dialog or the last one selected by the user.")]
    [DefaultValue("")]
    [Localizable(true)]
    [AllowNull]
    public string SelectedPath
    {
        get => _selectedPaths.Length == 0 ? string.Empty : _selectedPaths[0];
        set => _selectedPaths = value is null ? Array.Empty<string>() : new[] { value };
    }

    [Category("Folder Browsing")]
    [Description("The string that is displayed above the tree view control in the dialog box. This string can be used to specify instructions to the user.")]
    [DefaultValue("")]
    [Localizable(true)]
    [AllowNull]
    public string Description { get => _description ?? string.Empty; set => _description = value; }

    [Category("Folder Browsing")]
    [Description("The initial directory for the dialog box.")]
    [DefaultValue("")]
    [AllowNull]
    public string InitialDirectory { get => _initialDirectory ?? string.Empty; set => _initialDirectory = value; }

    [Category("Folder Browsing")]
    [Description("Include the New Folder button in the dialog box.")]
    [DefaultValue(true)]
    public bool ShowNewFolderButton { get; set; } = true;

    [Category("Folder Browsing")]
    [Description("A value that indicates whether to use the value of the Description property as the dialog title for Vista style dialogs. This property has no effect on old style dialogs.")]
    [DefaultValue(false)]
    [Localizable(true)]
    public bool UseDescriptionForTitle { get; set; }

    [Category("Behavior")]
    [Description("Add the selected item to the list of recent documents.")]
    [DefaultValue(true)]
    public bool AddToRecent { get; set; } = true;

    [Category("Behavior")]
    [Description("Show hidden and system items in the picker.")]
    [DefaultValue(false)]
    public bool ShowHiddenFiles { get; set; }

    [Category("Behavior")]
    [Description("Show pinned locations in the navigation pane.")]
    [DefaultValue(true)]
    public bool ShowPinnedPlaces { get; set; } = true;

    [Category("Behavior")]
    [Description("Require a user action before enabling the confirmation button.")]
    [DefaultValue(false)]
    public bool OkRequiresInteraction { get; set; }

    [DefaultValue(true)]
    public bool AutoUpgradeEnabled { get; set; } = true;

    [Category("Behavior")]
    [Description("Controls whether multiple folders can be selected in the dialog.")]
    [DefaultValue(false)]
    public bool Multiselect { get; set; }

    [Description("Retrieves the paths of all selected folders in the dialog box.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] SelectedPaths => (string[])_selectedPaths.Clone();

    [Category("Folder Browsing")]
    [Description("The location of the root folder from which to start browsing. Only the specified folder and any subfolders that are beneath it will appear in the dialog box.")]
    [DefaultValue(typeof(Environment.SpecialFolder), "Desktop")]
    public Environment.SpecialFolder RootFolder { get; set; } = Environment.SpecialFolder.Desktop;

    public override void Reset()
    {
        SelectedPath = null;
        Multiselect = false;
        AddToRecent = true;
        ShowHiddenFiles = false;
        ShowPinnedPlaces = true;
        OkRequiresInteraction = false;
        ClientGuid = null;
        Description = string.Empty;
        InitialDirectory = string.Empty;
        ShowNewFolderButton = true;
        RootFolder = Environment.SpecialFolder.Desktop;
    }

    protected override bool RunDialog(IntPtr hwndOwner)
    {
        var start = InitialDirectory.Length > 0 ? InitialDirectory
            : SelectedPath.Length > 0 ? SelectedPath
            : Environment.GetFolderPath(RootFolder);

        var paths = Application.Platform.ShowFolderDialogs(OwnerWindow?.PlatformWindow, new FolderDialogOptions
        {
            Title = Description,
            InitialDirectory = start,
            SelectedPath = SelectedPath,
            UseDescriptionForTitle = UseDescriptionForTitle,
            ShowNewFolderButton = ShowNewFolderButton,
            Multiselect = Multiselect,
            ClientGuid = ClientGuid,
            AddToRecent = AddToRecent,
            ShowHiddenFiles = ShowHiddenFiles,
            ShowPinnedPlaces = ShowPinnedPlaces,
            OkRequiresInteraction = OkRequiresInteraction,
        });
        if (paths is not { Length: > 0 }) return false;
        _selectedPaths = Multiselect ? (string[])paths.Clone() : new[] { paths[0] };
        return true;
    }

    public override string ToString() => base.ToString() + ": SelectedPath: " + SelectedPath;

    // Members WinForms hides or re-defaults on this control; TypeDescriptor reads them
    // off the derived type, so they have to be re-declared here to be advertised differently.

    [Localizable(false)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public new event EventHandler? HelpRequest
    {
        add => base.HelpRequest += value;
        remove => base.HelpRequest -= value;
    }
}
