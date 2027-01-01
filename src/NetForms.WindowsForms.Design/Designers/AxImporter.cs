using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace System.Runtime.InteropServices
{
    // Keep the four intervening ITypeLib slots, otherwise calls after GetTypeInfoCount
    // would be dispatched through unrelated native methods.
    [ComImport, Guid("00020402-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface UCOMITypeLib
    {
        [PreserveSig] int GetTypeInfoCount();
        internal void GetTypeInfo(int index, out ComTypes.ITypeInfo info);
        void GetTypeInfoType(int index, out TYPEKIND pTKind);
        internal void GetTypeInfoOfGuid(ref Guid guid, out ComTypes.ITypeInfo info);
        void GetLibAttr(out IntPtr ppTLibAttr);
        internal void GetTypeComp(out ITypeComp typeComp);
        void GetDocumentation(int index, out string strName, out string strDocString, out int dwHelpContext, out string strHelpFile);
        bool IsName([MarshalAs(UnmanagedType.LPWStr)] string szNameBuf, int lHashVal);
        internal void FindName([MarshalAs(UnmanagedType.LPWStr)] string name, int hash, IntPtr info, IntPtr ids, ref short count);
        [PreserveSig] void ReleaseTLibAttr(IntPtr pTLibAttr);
    }
}

namespace System.Windows.Forms.Design
{
    public class AxImporter
    {
        // The .NET 10 reference surface retains the .NET Framework option bag but has
        // no generation methods. Its constructor throws, even with valid options.
        public AxImporter(Options options) =>
            throw new NotImplementedException("ActiveX wrapper generation is unavailable in the .NET 10 designer contract.");

        public interface IReferenceResolver
        {
            string? ResolveManagedReference(string assemName);
            string? ResolveComReference(UCOMITypeLib typeLib);
            string? ResolveComReference(AssemblyName name);
            string? ResolveActiveXReference(UCOMITypeLib typeLib);
        }

        public sealed class Options
        {
            public bool delaySign;
            public bool genSources;
            public bool ignoreRegisteredOcx;
            public string? keyContainer;
            public string? keyFile;
#pragma warning disable SYSLIB0017 // Type of the legacy public field.
            public StrongNameKeyPair? keyPair;
#pragma warning restore SYSLIB0017
            public bool msBuildErrors;
            public bool noLogo;
            public string? outputDirectory;
            public string? outputName;
            public bool overwriteRCW;
            public byte[]? publicKey;
            public IReferenceResolver? references;
            public bool silentMode;
            public bool verboseMode;
        }
    }
}
