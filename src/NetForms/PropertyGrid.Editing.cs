using System;
using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;

namespace System.Windows.Forms;

public partial class PropertyGrid
{
    // CollectionEditor needs the value of each actual target. The public change event only
    // reports a single merged value, which is null when the original values differ.
    internal Action<object, PropertyDescriptor, object?>? TrackPropertyWrite { get; set; }

    private sealed class PropertyContext(PropertyGrid owner, object instance, PropertyDescriptor descriptor)
        : ITypeDescriptorContext
    {
        public object Instance => instance;
        public PropertyDescriptor PropertyDescriptor => descriptor;
        public IContainer? Container => (instance as IComponent)?.Site?.Container ?? owner.Site?.Container;
        public Design.IWindowsFormsEditorService? EditorService { get; set; }
        public object? GetService(Type serviceType) =>
            serviceType == typeof(ITypeDescriptorContext) ? this :
            owner.DesignService(serviceType) ??
            (serviceType == typeof(Design.IWindowsFormsEditorService) ? EditorService : null);

        public bool OnComponentChanging()
        {
            if (GetService(typeof(IComponentChangeService)) is not IComponentChangeService service) return true;
            try
            {
                service.OnComponentChanging(instance, descriptor);
                return true;
            }
            catch (CheckoutException e) when (e == CheckoutException.Canceled)
            {
                return false;
            }
        }

        public void OnComponentChanged()
        {
            if (GetService(typeof(IComponentChangeService)) is IComponentChangeService service)
                service.OnComponentChanged(instance, descriptor, null, null);
        }
    }

    private sealed partial class PropertyItem
    {
        private PropertyContext Context => new(_owner, Instance(_target) ?? _target, _property);

        private object? Instance(object root) => Parent is PropertyItem parent ? parent.ReadValue(root) : root;

        private PropertyDescriptor? DescriptorFor(object root) =>
            Parent is PropertyItem || ReferenceEquals(root, _target)
                ? _property
                : _owner.SelectedTab.GetProperties(null, root, _owner._propertyFilter).Find(_property.Name, false);

        private object? ReadValue(object root)
        {
            var instance = Instance(root);
            return instance == null ? null : DescriptorFor(root)?.GetValue(instance);
        }

        public override object? Value
        {
            get
            {
                try
                {
                    var value = ReadValue(_target);
                    for (int i = 1; i < _owner._selectedObjects.Length; i++)
                    {
                        var other = ReadValue(_owner._selectedObjects[i]!);
                        if (!Equals(value, other) && !(value is Array a && other is Array b &&
                            StructuralComparisons.StructuralEqualityComparer.Equals(a, b))) return null;
                    }
                    return value;
                }
                catch (Exception)
                {
                    // A failing property getter must not prevent the rest of the object from being browsed.
                    return null;
                }
            }
        }

        public bool IsReadOnly
        {
            get
            {
                if (Parent is PropertyItem parent && parent._property.Converter.GetCreateInstanceSupported(parent.Context))
                    return parent.IsReadOnly;
                if (_property.IsReadOnly) return true;
                if (Parent is PropertyItem container && container._property.PropertyType.IsValueType) return container.IsReadOnly;
                for (int i = 1; i < _owner._selectedObjects.Length; i++)
                    if (DescriptorFor(_owner._selectedObjects[i]!)?.IsReadOnly != false) return true;
                return false;
            }
        }

        public bool Write(object? value, bool reset = false) => Write(value, reset, out _);

        public bool Write(object? value, bool reset, out bool accepted)
        {
            accepted = true;
            bool changed = false;
            _owner._propertySetDepth++;
            try
            {
                foreach (var root in _owner._selectedObjects)
                {
                    try
                    {
                        changed |= Write(root!, value, reset);
                    }
                    catch (Exception)
                    {
                        // Keep accepted values, but let a host know that some targets rejected the edit.
                        accepted = false;
                    }
                }
            }
            finally { _owner._propertySetDepth--; }
            if (changed) _children = null;
            return changed;
        }

        private bool Write(object root, object? value, bool reset)
        {
            var descriptor = DescriptorFor(root);
            if (descriptor == null || Instance(root) is not { } instance) return false;
            if (Parent is PropertyItem parent && !reset)
            {
                var parentDescriptor = parent.DescriptorFor(root);
                var converter = parentDescriptor?.Converter;
                if (converter != null && parent.Instance(root) is { } enclosing)
                {
                    var context = new PropertyContext(_owner, enclosing, parentDescriptor!);
                    if (converter.GetCreateInstanceSupported(context))
                    {
                        // A converter may expose editable fields on an immutable value. Reconstruct it
                        // from the original sibling values, then write it back up the property chain.
                        var fields = converter.GetProperties(context, instance, null);
                        if (fields == null) return false;
                        var values = new Hashtable(StringComparer.Ordinal);
                        foreach (PropertyDescriptor field in fields)
                            values[field.Name] = field.Name == descriptor.Name ? value : field.GetValue(instance);
                        return parent.Write(root, converter.CreateInstance(context, values), reset: false);
                    }
                }
            }

            object? previous = null;
            if (reset)
            {
                if (!descriptor.CanResetValue(instance)) return false;
                if (_owner.TrackPropertyWrite != null) previous = descriptor.GetValue(instance);
                descriptor.ResetValue(instance);
            }
            else
            {
                if (descriptor.IsReadOnly) return false;
                previous = descriptor.GetValue(instance);
                if (Equals(previous, value)) return false;
                descriptor.SetValue(instance, value);
            }
            if (Parent is PropertyItem outer && instance.GetType().IsValueType)
                return outer.Write(root, instance, reset: false);
            _owner.TrackPropertyWrite?.Invoke(instance, descriptor, previous);
            return true;
        }
    }
}
