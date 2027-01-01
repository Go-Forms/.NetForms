using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using NetForms.Design.Serialization;

namespace NetForms.Design;

public sealed partial class DesignSurface
{
    private const string DefaultLanguage = "(Default)";
    private readonly Dictionary<string, string?> _translations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _diskTranslations = new(StringComparer.Ordinal);
    private readonly HashSet<string> _createdResourceFiles = new(StringComparer.Ordinal);
    private static readonly Lazy<string[]> s_languages = new(() =>
        CultureInfo.GetCultures(CultureTypes.NeutralCultures | CultureTypes.SpecificCultures)
            .Select(c => c.Name).Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray());

    /// <summary>The culture displayed in the editor. The empty string is the default form.</summary>
    public string Language { get; private set; } = "";

    /// <summary>Text of the selected file alone. Values inherited from other cultures are shown on the canvas.</summary>
    public string? CurrentResourceSource => Language.Length == 0 ? ResxSource : _translations[Language];

    private string TranslationPath(string language) => Path.ChangeExtension(ResxPath!, "." + language + ".resx")!;

    private bool IsLanguageChange(DesignerOp op) => Model.IsLocalizable && op.Op is "setProp" or "resetProp"
        && op.Prop == "Language" && (string.IsNullOrEmpty(op.Id) || op.Id == Model.ClassName);

    private static IEnumerable<string> FallbackChain(string name)
    {
        for (var culture = CultureInfo.GetCultureInfo(name); culture.Name.Length != 0; culture = culture.Parent)
            yield return culture.Name;
    }

    /// <summary>Changing the preview neither writes a file nor adds an undo step.</summary>
    private void SelectLanguage(string? name)
    {
        string requested = string.IsNullOrEmpty(name) || name == DefaultLanguage ? ""
            : s_languages.Value.FirstOrDefault(l => l.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? throw new DesignerEditException($"Unknown language '{name}'.");
        if (requested == Language) return;
        foreach (var culture in FallbackChain(requested))
        {
            if (_translations.ContainsKey(culture)) continue;
            var text = ResxPath == null ? null : ReadResourceFile(TranslationPath(culture));
            _diskTranslations[culture] = _translations[culture] = text;
        }
        var previous = Language;
        Language = requested;
        try { Reload(); }
        catch
        {
            Language = previous;
            Reload();
            throw;
        }
    }

    // Only the reader sees a merged copy. Existing files are always edited separately.
    // The last matching key wins, just as ResourceManager walks fr-CA -> fr -> neutral.
    private string? EffectiveResources()
    {
        if (Language.Length == 0 || ResxSource == null) return ResxSource;
        var extra = FallbackChain(Language).Reverse().Select(l => _translations[l]).OfType<string>().ToList();
        if (extra.Count == 0) return ResxSource;
        var merged = XDocument.Parse(ResxSource, LoadOptions.PreserveWhitespace);
        foreach (var text in extra)
        {
            var doc = XDocument.Parse(text, LoadOptions.PreserveWhitespace);
            if (doc.Root?.Name != "root") throw new DesignerEditException($"Invalid resource file for {Language}.");
            merged.Root!.Add(doc.Root.Elements().Where(e => e.Name == "data" || e.Name == "assembly"));
        }
        var xml = new StringBuilder();
        using (var writer = XmlWriter.Create(xml, new XmlWriterSettings { NewLineHandling = NewLineHandling.Entitize }))
            merged.WriteTo(writer);
        return xml.ToString();
    }

    private static DesignerEditException DefaultLanguageRequired() =>
        new("Select the default language to change the form structure or a shared property.");

    private bool IsTranslationReset(DesignerOp op, HashSet<string> resets)
    {
        if (op.Op is "setBounds" or "setForm" or "setItems") return false;
        if (op.Op is not ("setProp" or "setImage" or "resetProp")) throw DefaultLanguageRequired();
        var key = Model.GetResourceKey(Resolve(op.Id), Required(op.Prop, "prop")) ?? throw DefaultLanguageRequired();
        if (op.Op != "resetProp")
        {
            resets.Remove(key);
            return false;
        }
        resets.Add(key);
        return true;
    }

    private void UpdateTranslation(HashSet<string> resets)
    {
        resets.UnionWith(_writer.RemovedResources);
        var put = _writer.Resources.Where(kv => !resets.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        _translations[Language] = ResxWriter.Update(_translations[Language], put, resets);
    }

    private void LanguageRows(object target, List<DesignerPropertyRow> rows)
    {
        if (ReferenceEquals(Root, target))
        {
            rows.Add(new DesignerPropertyRow
            {
                Name = "Localizable", Type = "Boolean", Category = "Design", Editor = "bool",
                Description = "Store localizable properties in resource files and enable language selection.",
                Value = Model.IsLocalizable.ToString(), Modified = Model.IsLocalizable,
            });
        }
        if (!Model.IsLocalizable) return;
        if (Language.Length != 0)
        {
            var defined = _translations[Language] is string xml
                ? XDocument.Parse(xml).Root!.Elements("data").Select(e => (string?)e.Attribute("name")).ToHashSet()
                : new HashSet<string?>();
            foreach (var row in rows)
            {
                if (row.Name == "Items" && row.ItemsFormat == "lines") continue;
                var key = Model.GetResourceKey(target, row.Name);
                row.Modified = key != null && defined.Contains(key);
                if (key == null)
                {
                    row.ReadOnly = true;
                    row.Editor = "readonly";
                }
            }
        }
        if (!ReferenceEquals(Root, target)) return;
        rows.Add(new DesignerPropertyRow
        {
            Name = "Language", Type = "CultureInfo", Category = "Design", Editor = "enum",
            Description = "Select the language to edit. The default language also controls the form structure.",
            Options = s_languages.Value.Prepend(DefaultLanguage).ToList(),
            Value = Language.Length == 0 ? DefaultLanguage : Language,
            Modified = Language.Length != 0,
        });
    }

    private static string? ReadResourceFile(string path)
    {
        try { return File.ReadAllText(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private Dictionary<string, string?> ExternalTranslations()
    {
        var changed = new Dictionary<string, string?>();
        foreach (var (culture, disk) in _diskTranslations)
        {
            var text = ReadResourceFile(TranslationPath(culture));
            if (text != disk) changed[culture] = text;
        }
        return changed;
    }

    private void SaveResources()
    {
        if (ResxPath == null) return;
        SaveResource(ResxPath, _diskResx, ResxSource);
        _diskResx = ResxSource;
        foreach (var (culture, text) in _translations)
        {
            SaveResource(TranslationPath(culture), _diskTranslations[culture], text);
            _diskTranslations[culture] = text;
        }
    }

    private void SaveResource(string path, string? previous, string? next)
    {
        if (previous == next) return;
        if (ReadResourceFile(path) != previous)
            throw new DesignerEditException($"'{Path.GetFileName(path)}' has been changed outside the designer.");
        if (next != null)
        {
            WriteKeepingBom(path, next, bomIfNew: true);
            if (previous == null) _createdResourceFiles.Add(path);
        }
        else if (_createdResourceFiles.Contains(path))
        {
            // Undo the creation of a file made by this session, only if still unmodified.
            File.Delete(path);
            _createdResourceFiles.Remove(path);
        }
    }
}
