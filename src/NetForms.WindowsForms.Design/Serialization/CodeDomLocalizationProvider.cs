using System.CodeDom;
using System.Globalization;

namespace System.ComponentModel.Design.Serialization;

public enum CodeDomLocalizationModel
{
    None,
    PropertyAssignment,
    PropertyReflection
}

public sealed class CodeDomLocalizationProvider : IDisposable, IDesignerSerializationProvider
{
    private readonly CodeDomLocalizationModel _model;
    private readonly IExtenderProviderService? _extenders;
    private LanguageProperties? _properties;

    public CodeDomLocalizationProvider(IServiceProvider provider, CodeDomLocalizationModel model) : this(provider, model, null) { }

    public CodeDomLocalizationProvider(IServiceProvider provider, CodeDomLocalizationModel model, CultureInfo[]? supportedCultures)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _model = model;
        _extenders = provider.GetService(typeof(IExtenderProviderService)) as IExtenderProviderService;
        _properties = new LanguageProperties(provider);
        _extenders?.AddExtenderProvider(_properties);
        if (_properties.Root != null) TypeDescriptor.Refresh(_properties.Root);
    }

    public void Dispose()
    {
        if (_properties is not { } properties) return;
        _properties = null;
        _extenders?.RemoveExtenderProvider(properties);
        if (properties.Root != null) TypeDescriptor.Refresh(properties.Root);
    }

    object? IDesignerSerializationProvider.GetSerializer(IDesignerSerializationManager manager, object? currentSerializer,
        Type? objectType, Type serializerType)
    {
        if (_properties == null || _model == CodeDomLocalizationModel.None ||
            serializerType != typeof(MemberCodeDomSerializer) || objectType == null ||
            !typeof(PropertyDescriptor).IsAssignableFrom(objectType) || currentSerializer is LocalizedPropertySerializer)
            return currentSerializer;
        return new LocalizedPropertySerializer(this, currentSerializer as MemberCodeDomSerializer);
    }

    [ProvideProperty("Language", typeof(IComponent))]
    [ProvideProperty("LoadLanguage", typeof(IComponent))]
    [ProvideProperty("Localizable", typeof(IComponent))]
    private sealed class LanguageProperties(IServiceProvider provider) : IExtenderProvider
    {
        private bool _localizable;
        private CultureInfo _language = CultureInfo.InvariantCulture;
        private CultureInfo _loaded = CultureInfo.InvariantCulture;
        private IDesignerHost? Host => provider.GetService(typeof(IDesignerHost)) as IDesignerHost;
        internal IComponent? Root => Host?.RootComponent;
        public bool CanExtend(object extendee) => ReferenceEquals(extendee, Root);

        [DesignOnly(true), Category("Design"), DefaultValue(false)]
        public bool GetLocalizable(IComponent component) => _localizable;
        public void SetLocalizable(IComponent component, bool value)
        {
            _localizable = value;
            if (!value) SetLanguage(component, CultureInfo.InvariantCulture);
        }

        [DesignOnly(true), Browsable(false)]
        public CultureInfo GetLoadLanguage(IComponent component) => _loaded;

        [DesignOnly(true), Category("Design"), RefreshProperties(RefreshProperties.All)]
        public CultureInfo GetLanguage(IComponent component) => _language;
        public void SetLanguage(IComponent component, CultureInfo? value)
        {
            value ??= CultureInfo.InvariantCulture;
            if (_language.Equals(value)) return;
            _language = value;
            if (!_language.Equals(CultureInfo.InvariantCulture)) _localizable = true;
            if (Host?.Loading == true || provider.GetService(typeof(IDesignerLoaderService)) is not IDesignerLoaderService loader ||
                !loader.Reload()) _loaded = _language;
        }
        public void ResetLanguage(IComponent component) => SetLanguage(component, CultureInfo.InvariantCulture);
        public bool ShouldSerializeLanguage(IComponent component) => false;
        internal void BeginLoad() => _loaded = _language;
    }

    internal void BeginLoad() => _properties?.BeginLoad();

    private sealed class LocalizedPropertySerializer(CodeDomLocalizationProvider owner, MemberCodeDomSerializer? fallback)
        : MemberCodeDomSerializer
    {
        public override bool ShouldSerialize(IDesignerSerializationManager manager, object value, MemberDescriptor descriptor)
            => descriptor is PropertyDescriptor;

        public override void Serialize(IDesignerSerializationManager manager, object value, MemberDescriptor descriptor,
            CodeStatementCollection statements)
        {
            var property = (PropertyDescriptor)descriptor;
            var model = owner._properties is { Root: { } root } properties && properties.GetLocalizable(root) &&
                manager.GetService(typeof(IResourceService)) != null && property.IsLocalizable
                ? owner._model : CodeDomLocalizationModel.None;
            if (model == CodeDomLocalizationModel.None && fallback != null)
            {
                if (fallback.ShouldSerialize(manager, value, descriptor)) fallback.Serialize(manager, value, descriptor, statements);
                return;
            }
            SerializePropertyCore(manager, statements, value, property, model);
        }
    }
}
