using System;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace System.Windows.Forms;

/// <summary>A shortcut in a file picker, identified by either a filesystem path or a known folder ID.</summary>
public class FileDialogCustomPlace
{
    private string? _path;
    private Guid _knownFolderGuid;

    public FileDialogCustomPlace(string? path) => Path = path;
    public FileDialogCustomPlace(Guid knownFolderGuid) => KnownFolderGuid = knownFolderGuid;

    [AllowNull]
    public string Path
    {
        get => _path ?? string.Empty;
        set { _path = value; _knownFolderGuid = Guid.Empty; }
    }

    public Guid KnownFolderGuid
    {
        get => _knownFolderGuid;
        set { _knownFolderGuid = value; _path = null; }
    }

    public override string ToString() => $"{base.ToString()} Path: {Path} KnownFolderGuid: {KnownFolderGuid}";
}

public class FileDialogCustomPlacesCollection : Collection<FileDialogCustomPlace>
{
    public void Add(string? path) => Add(new FileDialogCustomPlace(path));
    public void Add(Guid knownFolderGuid) => Add(new FileDialogCustomPlace(knownFolderGuid));
}
