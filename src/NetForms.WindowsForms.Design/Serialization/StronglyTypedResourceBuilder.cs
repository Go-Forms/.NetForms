using System.CodeDom;
using System.CodeDom.Compiler;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace System.Resources.Tools;

public interface ITargetAwareCodeDomProvider
{
    bool SupportsProperty(Type type, string propertyName, bool isWritable);
}

public static class StronglyTypedResourceBuilder
{
    private const string Separators = " !\"#%&'()*+,-./:;<>?@[\\]^{|}~";

    public static string? VerifyResourceName(string key, CodeDomProvider provider)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(provider);
        string name = string.Create(key.Length, key, static (span, value) =>
        {
            for (int i = 0; i < value.Length; ++i)
                span[i] = Separators.Contains(value[i]) ? '_' : value[i];
        });
        if (provider.IsValidIdentifier(name)) return name;
        string escaped = provider.CreateValidIdentifier(name);
        if (provider.IsValidIdentifier(escaped)) return escaped;
        return provider.IsValidIdentifier("_" + name) ? "_" + name : null;
    }

    public static CodeCompileUnit Create(string resxFile, string baseName, string? generatedCodeNamespace,
        CodeDomProvider codeProvider, bool internalClass, out string[] unmatchable) =>
        Create(resxFile, baseName, generatedCodeNamespace, null, codeProvider, internalClass, out unmatchable);

    public static CodeCompileUnit Create(string resxFile, string baseName, string? generatedCodeNamespace, string? resourcesNamespace,
        CodeDomProvider codeProvider, bool internalClass, out string[] unmatchable)
    {
        ArgumentNullException.ThrowIfNull(resxFile);
        // Read type names from the nodes. Generating source does not require opening linked files
        // or constructing the referenced resources.
        using var reader = new ResXResourceReader(resxFile) { UseResXDataNodes = true, BasePath = Path.GetDirectoryName(resxFile) };
        var data = new OrderedDictionary(StringComparer.Ordinal);
        foreach (DictionaryEntry item in reader) data.Add(item.Key, item.Value);
        return Create(data, baseName, generatedCodeNamespace, resourcesNamespace, codeProvider, internalClass, out unmatchable);
    }

    public static CodeCompileUnit Create(IDictionary resourceList, string baseName, string? generatedCodeNamespace,
        CodeDomProvider codeProvider, bool internalClass, out string[] unmatchable) =>
        Create(resourceList, baseName, generatedCodeNamespace, null, codeProvider, internalClass, out unmatchable);

    public static CodeCompileUnit Create(IDictionary resourceList, string baseName, string? generatedCodeNamespace, string? resourcesNamespace,
        CodeDomProvider codeProvider, bool internalClass, out string[] unmatchable)
    {
        ArgumentNullException.ThrowIfNull(resourceList);
        ArgumentNullException.ThrowIfNull(baseName);
        ArgumentNullException.ThrowIfNull(codeProvider);
        string name = VerifyResourceName(baseName, codeProvider) ??
            throw new ArgumentException("The class name is not a valid identifier.", nameof(baseName));
        var unit = new CodeCompileUnit();
        var space = new CodeNamespace(generatedCodeNamespace ?? "");
        unit.Namespaces.Add(space);
        space.Imports.Add(new CodeNamespaceImport("System"));
        var type = new CodeTypeDeclaration(name) { TypeAttributes = internalClass ? TypeAttributes.NotPublic : TypeAttributes.Public };
        space.Types.Add(type);
        var visibility = (internalClass ? MemberAttributes.Assembly : MemberAttributes.Public) | MemberAttributes.Static;
        var prefix = resourcesNamespace ?? generatedCodeNamespace;
        var resourceName = string.IsNullOrEmpty(prefix) ? baseName : prefix + "." + baseName;
        var properties = new SortedDictionary<string, (string Key, Type Type)>(StringComparer.InvariantCultureIgnoreCase);
        var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry item in resourceList)
        {
            string key = (string)item.Key;
            if (key.StartsWith('$') || key.StartsWith(">>", StringComparison.Ordinal)) continue;
            if (!keys.Add(key)) throw new ArgumentException($"A resource named '{key}' already exists.");
            var id = VerifyResourceName(key, codeProvider);
            if (id == null || id is "ResourceManager" or "Culture" || id == name || duplicates.Contains(id))
            {
                errors.Add(key);
                continue;
            }
            if (properties.Remove(id, out var other))
            {
                errors.Add(other.Key);
                errors.Add(key);
                duplicates.Add(id);
                continue;
            }
            var valueType = GetResourceType(item.Value);
            properties.Add(id, (key, valueType));
        }
        var manager = FreeFieldName("resourceMan");
        var culture = FreeFieldName("resourceCulture");
        AddInfrastructure(type, resourceName, manager, culture, visibility);
        foreach (var (identifier, item) in properties)
            type.Members.Add(GetResourceProperty(identifier, item.Key, item.Type, culture, visibility));
        unmatchable = errors.ToArray();
        CodeGenerator.ValidateIdentifiers(unit);
        return unit;

        string FreeFieldName(string candidate)
        {
            while (properties.ContainsKey(candidate) || candidate == name) candidate = "_" + candidate;
            return candidate;
        }
    }

    private static Type GetResourceType(object? value)
    {
        var type = value is ResXDataNode node
            ? node.GetValueTypeName((ITypeResolutionService?)null) is { } name ? ResXValue.Resolve(name, null, null) : null
            : value?.GetType();
        if (type != null && typeof(Stream).IsAssignableFrom(type)) return typeof(UnmanagedMemoryStream);
        while (type != null && !type.IsVisible) type = type.BaseType;
        return type ?? typeof(object);
    }

    private static CodeTypeReference Global(Type type) => new(type, CodeTypeReferenceOptions.GlobalReference);
    private static CodeFieldReferenceExpression Field(string name) => new(null, name);

    private static void AddInfrastructure(CodeTypeDeclaration type, string resourceName, string manager, string culture, MemberAttributes visibility)
    {
        type.CustomAttributes.Add(new CodeAttributeDeclaration(Global(typeof(GeneratedCodeAttribute)),
            new CodeAttributeArgument(new CodePrimitiveExpression(typeof(StronglyTypedResourceBuilder).FullName)),
            new CodeAttributeArgument(new CodePrimitiveExpression(typeof(StronglyTypedResourceBuilder).Assembly.GetName().Version?.ToString()))));
        type.CustomAttributes.Add(new CodeAttributeDeclaration(Global(typeof(Diagnostics.DebuggerNonUserCodeAttribute))));
        type.CustomAttributes.Add(new CodeAttributeDeclaration(Global(typeof(Runtime.CompilerServices.CompilerGeneratedAttribute))));
        type.Members.Add(new CodeMemberField(Global(typeof(ResourceManager)), manager) { Attributes = MemberAttributes.Private | MemberAttributes.Static });
        type.Members.Add(new CodeMemberField(Global(typeof(CultureInfo)), culture) { Attributes = MemberAttributes.Private | MemberAttributes.Static });
        type.Members.Add(new CodeConstructor { Attributes = MemberAttributes.Assembly });
        var access = new CodeMemberProperty
        {
            Name = "ResourceManager", Type = Global(typeof(ResourceManager)), Attributes = visibility, HasGet = true
        };
        access.CustomAttributes.Add(Advanced());
        var assembly = new CodePropertyReferenceExpression(new CodeTypeOfExpression(type.Name), "Assembly");
        var create = new CodeObjectCreateExpression(Global(typeof(ResourceManager)), new CodePrimitiveExpression(resourceName), assembly);
        var empty = new CodeMethodInvokeExpression(new CodeTypeReferenceExpression(typeof(object)), "ReferenceEquals",
            Field(manager), new CodePrimitiveExpression(null));
        access.GetStatements.Add(new CodeConditionStatement(empty, new CodeAssignStatement(Field(manager), create)));
        access.GetStatements.Add(new CodeMethodReturnStatement(Field(manager)));
        type.Members.Add(access);
        var current = new CodeMemberProperty
        {
            Name = "Culture", Type = Global(typeof(CultureInfo)), Attributes = visibility, HasGet = true, HasSet = true
        };
        current.CustomAttributes.Add(Advanced());
        current.GetStatements.Add(new CodeMethodReturnStatement(Field(culture)));
        current.SetStatements.Add(new CodeAssignStatement(Field(culture), new CodePropertySetValueReferenceExpression()));
        type.Members.Add(current);

        static CodeAttributeDeclaration Advanced() => new(Global(typeof(EditorBrowsableAttribute)),
            new CodeAttributeArgument(new CodeFieldReferenceExpression(new CodeTypeReferenceExpression(Global(typeof(EditorBrowsableState))), "Advanced")));
    }

    private static CodeMemberProperty GetResourceProperty(string name, string key, Type type, string culture, MemberAttributes visibility)
    {
        var access = new CodeMemberProperty { Name = name, Type = Global(type), Attributes = visibility, HasGet = true };
        string method = type == typeof(string) ? "GetString" : type == typeof(UnmanagedMemoryStream) ? "GetStream" : "GetObject";
        var lookup = new CodeMethodInvokeExpression(new CodePropertyReferenceExpression(null, "ResourceManager"),
            method, new CodePrimitiveExpression(key), Field(culture));
        access.GetStatements.Add(new CodeMethodReturnStatement(method == "GetObject" ? new CodeCastExpression(Global(type), lookup) : lookup));
        return access;
    }
}
