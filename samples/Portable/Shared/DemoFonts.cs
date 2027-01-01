using System.Drawing.Text;

namespace PortableSample;

public static class DemoFonts
{
    private static readonly PrivateFontCollection Fonts = new();
    private static bool _loaded;
    public static void Initialize()
    {
        if (_loaded) return;
        foreach (var name in new[] { "Regular", "Bold" })
        {
            using var stream = typeof(DemoFonts).Assembly.GetManifestResourceStream($"PortableSample.{name}.ttf")!;
            Fonts.AddMemoryFont(stream);
        }
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetDefaultFont(new Font("DejaVu Sans", 10));
        _loaded = true;
    }
}
