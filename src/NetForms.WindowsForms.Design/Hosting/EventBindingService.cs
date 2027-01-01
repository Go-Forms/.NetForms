using System.Globalization;
using System.Runtime.CompilerServices;

namespace System.ComponentModel.Design;

/// <summary>Exposes event handler names as properties to a property browser.</summary>
public abstract class EventBindingService : IEventBindingService
{
    private readonly IServiceProvider? _provider;
    private readonly ConditionalWeakTable<object, Dictionary<EventDescriptor, string>> _bindings = new();

    protected EventBindingService(IServiceProvider? provider) => _provider = provider;
    protected object? GetService(Type serviceType) => _provider?.GetService(serviceType);
    protected abstract string CreateUniqueMethodName(IComponent component, EventDescriptor e);
    protected abstract ICollection GetCompatibleMethods(EventDescriptor e);
    protected abstract bool ShowCode();
    protected abstract bool ShowCode(int lineNumber);
    protected abstract bool ShowCode(IComponent component, EventDescriptor e, string methodName);
    protected virtual void FreeMethod(IComponent component, EventDescriptor e, string methodName) { }
    protected virtual void UseMethod(IComponent component, EventDescriptor e, string methodName) { }
    protected virtual void ValidateMethodName(string methodName) { }

    string IEventBindingService.CreateUniqueMethodName(IComponent component, EventDescriptor e) => CreateUniqueMethodName(component, e);
    ICollection IEventBindingService.GetCompatibleMethods(EventDescriptor e) => GetCompatibleMethods(e);
    EventDescriptor? IEventBindingService.GetEvent(PropertyDescriptor property) => (property as EventPropertyDescriptor)?.Event;
    PropertyDescriptorCollection IEventBindingService.GetEventProperties(EventDescriptorCollection events)
    {
        ArgumentNullException.ThrowIfNull(events);
        return new PropertyDescriptorCollection(events.Cast<EventDescriptor>()
            .Select(e => (PropertyDescriptor)new EventPropertyDescriptor(this, e)).ToArray(), true);
    }
    PropertyDescriptor IEventBindingService.GetEventProperty(EventDescriptor e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new EventPropertyDescriptor(this, e);
    }
    bool IEventBindingService.ShowCode() => ShowCode();
    bool IEventBindingService.ShowCode(int lineNumber) => ShowCode(lineNumber);
    bool IEventBindingService.ShowCode(IComponent component, EventDescriptor e)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(e);
        return Read(component, e) is { Length: > 0 } method && ShowCode(component, e, method);
    }

    private string? Read(object? target, EventDescriptor descriptor)
    {
        if (target == null) return null;
        if (target is IComponent { Site: { } site } && site.GetService(typeof(IDictionaryService)) is IDictionaryService data)
            return data.GetValue(descriptor) as string;
        return _bindings.TryGetValue(target, out var map) ? map.GetValueOrDefault(descriptor) : null;
    }

    private void Store(IComponent component, EventDescriptor descriptor, string? method)
    {
        if (component.Site?.GetService(typeof(IDictionaryService)) is IDictionaryService data) data.SetValue(descriptor, method);
        else if (method == null) _bindings.GetOrCreateValue(component).Remove(descriptor);
        else _bindings.GetOrCreateValue(component)[descriptor] = method;
    }

    private sealed class EventPropertyDescriptor(EventBindingService service, EventDescriptor descriptor) : PropertyDescriptor(descriptor)
    {
        internal EventDescriptor Event { get; } = descriptor;
        public override Type ComponentType => Event.ComponentType;
        public override Type PropertyType => Event.EventType;
        public override TypeConverter Converter { get; } = new HandlerConverter(service, descriptor);
        public override bool IsReadOnly => Attributes[typeof(ReadOnlyAttribute)] is ReadOnlyAttribute { IsReadOnly: true };
        public override bool CanResetValue(object component) => !IsReadOnly && GetValue(component) != null;
        public override object? GetValue(object? component) => service.Read(component, Event);
        public override void ResetValue(object component) => SetValue(component, null);
        public override bool ShouldSerializeValue(object component) => GetValue(component) != null;

        public override void SetValue(object? component, object? value)
        {
            if (component is not IComponent target) throw new ArgumentException("Expected a design component.", nameof(component));
            if (value is not null and not string) throw new ArgumentException("Expected an event handler name.", nameof(value));
            if (IsReadOnly) throw new InvalidOperationException("The event binding is read-only.");
            string? method = value is string { Length: > 0 } text ? text : null;
            string? old = service.Read(target, Event);
            if (method == old) return;
            if (method != null) service.ValidateMethodName(method);
            var changes = (target.Site?.GetService(typeof(IComponentChangeService)) ?? service.GetService(typeof(IComponentChangeService)))
                as IComponentChangeService;
            try
            {
                changes?.OnComponentChanging(target, this);
                changes?.OnComponentChanging(target, Event);
            }
            catch (CheckoutException ex) when (ex == CheckoutException.Canceled) { return; }
            if (method != null) service.UseMethod(target, Event, method);
            if (old != null) service.FreeMethod(target, Event, old);
            service.Store(target, Event, method);
            changes?.OnComponentChanged(target, Event, null, null);
            changes?.OnComponentChanged(target, this, old, method);
            OnValueChanged(target, EventArgs.Empty);
        }
    }

    private sealed class HandlerConverter(EventBindingService service, EventDescriptor descriptor) : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => false;
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context) =>
            new(service.GetCompatibleMethods(descriptor));
        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
            value is string text ? text : base.ConvertFrom(context, culture, value);
    }
}
