using System;
using System.ComponentModel.Design;
using System.Globalization;
using System.Windows.Forms.ComponentModel.Com2Interop;
using Microsoft.Win32;

namespace System.Windows.Forms;

public partial class PropertyGrid : IComPropertyBrowser
{
    private event ComponentRenameEventHandler? ComponentNameChanged;
    private int _propertySetDepth;
    private int _helpHeightRatio = -1;
    private int _commandsHeightRatio = -1;

    event ComponentRenameEventHandler? IComPropertyBrowser.ComComponentNameChanged
    {
        add => ComponentNameChanged += value;
        remove => ComponentNameChanged -= value;
    }

    bool IComPropertyBrowser.InPropertySet => _propertySetDepth != 0;

    bool IComPropertyBrowser.EnsurePendingChangesCommitted() =>
        _propertySetDepth != 0 || EndEdit(commit: true, keepInvalid: true);

    void IComPropertyBrowser.DropDownDone()
    {
        _valuePopup?.Dismiss();
        if (_editor is ComboBox combo) combo.DroppedDown = false;
    }

    void IComPropertyBrowser.HandleF4()
    {
        if (_selected is PropertyItem property)
            BeginEdit(property, showEditor: true);
    }

    // The host owns the key. A null key is the normal way to restore the initial browser settings.
    void IComPropertyBrowser.LoadState(RegistryKey? key)
    {
        string Read(string name, string fallback) =>
            OperatingSystem.IsWindows() && key?.GetValue(name) is { } value
                ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback
                : fallback;
        int ReadRatio(string name) =>
            int.TryParse(Read(name, "-1"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ratio)
                && ratio is > 0 and < 100 ? ratio : -1;
        _helpHeightRatio = ReadRatio("PbrsDescHeightRatio");
        _commandsHeightRatio = ReadRatio("PbrsHotCommandHeightRatio");
        PropertySort = Read("PbrsAlpha", "0") == "1" ? PropertySort.Alphabetical : PropertySort.CategorizedAlphabetical;
        HelpVisible = Read("PbrsShowDesc", "1") == "1";
        CommandsVisibleIfAvailable = Read("PbrsShowCommands", "0") == "1";
        LayoutRows();
        Invalidate();
    }

    void IComPropertyBrowser.SaveState(RegistryKey? key)
    {
        if (key == null || !OperatingSystem.IsWindows()) return;
        key.SetValue("PbrsAlpha", (PropertySort & PropertySort.Categorized) == 0 ? "1" : "0");
        key.SetValue("PbrsShowDesc", HelpVisible ? "1" : "0");
        key.SetValue("PbrsShowCommands", CommandsVisibleIfAvailable ? "1" : "0");
        key.SetValue("PbrsDescHeightRatio", _helpHeightRatio.ToString(CultureInfo.InvariantCulture));
        key.SetValue("PbrsHotCommandHeightRatio", _commandsHeightRatio.ToString(CultureInfo.InvariantCulture));
    }

    private int PaneHeight(int ratio, int preferred) =>
        ratio <= 0 ? preferred : Math.Max(Font.Height + 4, (int)((long)Height * ratio / 100));
}
