#if !NETFORMS_EXTERNAL_HOST
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace System.Windows.Forms;

/// <summary>
/// A ProjectReference copies the facade next to NetForms.dll without putting it in the
/// application's deps.json. ResourceManager resolves assembly-qualified names while reading
/// e.g. AnchorStyles, Padding or ImageListStreamer. The package and portable hosts reference
/// the facade directly and don't need a fallback.
/// </summary>
internal static class WinFormsFacade
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2255", Justification = "Project references need the facade resolver before the first ResourceManager lookup.")]
    [ModuleInitializer]
    internal static void Install()
    {
        var assembly = typeof(Control).Assembly;
        if (AssemblyLoadContext.GetLoadContext(assembly) is not { } context) return;
        // Never probe the working directory. Single-file apps resolve their bundled assemblies.
        string? directory = Path.GetDirectoryName(assembly.Location);
        if (string.IsNullOrEmpty(directory)) return;
        string path = Path.Combine(directory, "System.Windows.Forms.dll");
        context.Resolving += (loader, name) =>
            string.Equals(name.Name, "System.Windows.Forms", StringComparison.OrdinalIgnoreCase) && File.Exists(path)
                ? loader.LoadFromAssemblyPath(path) : null;
    }
}
#endif
