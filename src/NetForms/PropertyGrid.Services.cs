using System;
using System.ComponentModel;
using System.ComponentModel.Design;
using Microsoft.Win32;

namespace System.Windows.Forms.ComponentModel.Com2Interop
{
    // Kept as a public compatibility type. COM values themselves are marshalled by the runtime.
    public class Com2Variant { }

    public interface ICom2PropertyPageDisplayService
    {
        void ShowPropertyPage(string title, object component, int dispid, Guid pageGuid, IntPtr parentHandle);
    }

    public interface IComPropertyBrowser
    {
        event ComponentRenameEventHandler? ComComponentNameChanged;
        bool InPropertySet { get; }
        void DropDownDone();
        bool EnsurePendingChangesCommitted();
        void HandleF4();
        void LoadState(RegistryKey? key);
        void SaveState(RegistryKey? key);
    }
}

namespace System.Windows.Forms.PropertyGridInternal
{
    public interface IRootGridEntry
    {
        AttributeCollection BrowsableAttributes { get; set; }
        void ResetBrowsableAttributes();
        void ShowCategories(bool showCategories);
    }

    public class PropertyGridCommands
    {
        protected static readonly Guid wfcMenuGroup = new("a72bd644-1979-4cbc-a620-ea4112198a66");
        protected static readonly Guid wfcMenuCommand = new("5a51cf82-7619-4a5d-b054-47f438425aa7");
        public static readonly CommandID Reset = new(wfcMenuCommand, 0x3000);
        public static readonly CommandID Description = new(wfcMenuCommand, 0x3001);
        public static readonly CommandID Hide = new(wfcMenuCommand, 0x3002);
        public static readonly CommandID Commands = new(wfcMenuCommand, 0x3010);
    }
}
