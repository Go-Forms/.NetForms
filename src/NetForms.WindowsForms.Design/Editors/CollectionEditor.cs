using System.Reflection;

namespace System.ComponentModel.Design;

public partial class CollectionEditor : UITypeEditor
{
    private Type? _itemType;
    private Type[]? _newTypes;
    private IServiceProvider? _provider;
    protected Type CollectionType { get; }
    protected Type CollectionItemType => _itemType ??= CreateCollectionItemType();
    protected Type[] NewItemTypes => _newTypes ??= CreateNewItemTypes();
    protected ITypeDescriptorContext? Context { get; private set; }
    protected virtual string HelpTopic => "net.ComponentModel.CollectionEditor";

    public CollectionEditor(Type type) => CollectionType = type ?? throw new ArgumentNullException(nameof(type));

    protected virtual Type CreateCollectionItemType()
    {
        var indexers = CollectionType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name is "Item" or "Items" && p.GetIndexParameters().Length != 0);
        return indexers.OrderByDescending(p => p.GetIndexParameters()[0].ParameterType == typeof(int))
            .Select(p => p.PropertyType).FirstOrDefault() ?? typeof(object);
    }

    protected virtual Type[] CreateNewItemTypes() => [CollectionItemType];

    protected virtual object? CreateInstance(Type itemType)
    {
        ArgumentNullException.ThrowIfNull(itemType);
        if (itemType == typeof(string)) return string.Empty;
        if (typeof(IComponent).IsAssignableFrom(itemType) && GetService(typeof(IDesignerHost)) is IDesignerHost host)
        {
            var component = host.CreateComponent(itemType);
            if (host.GetDesigner(component) is IComponentInitializer initializer) initializer.InitializeNewComponent(null);
            return component;
        }
        return TypeDescriptor.CreateInstance(_provider, itemType, null, null);
    }

    protected virtual void DestroyInstance(object? instance)
    {
        if (instance is IComponent component && GetService(typeof(IDesignerHost)) is IDesignerHost host &&
            component.Site?.Container == host.Container) host.DestroyComponent(component);
        else if (instance is IDisposable disposable) disposable.Dispose();
    }

    protected virtual bool CanRemoveInstance(object? value)
    {
        if (value is not IComponent component) return true;
        var inheritance = (GetService(typeof(IInheritanceService)) as IInheritanceService)?.GetInheritanceAttribute(component)
            ?? TypeDescriptor.GetAttributes(component)[typeof(InheritanceAttribute)] as InheritanceAttribute;
        return inheritance == null || inheritance.InheritanceLevel == InheritanceLevel.NotInherited;
    }

    protected virtual bool CanSelectMultipleInstances() => true;
    protected virtual void CancelChanges() { }
    protected virtual CollectionForm CreateCollectionForm() => new DefaultCollectionForm(this);
    protected virtual IList GetObjectsFromInstance(object? instance) => new object?[] { instance };
    protected virtual string GetDisplayText(object? value)
    {
        if (value == null) return string.Empty;
        if (value is IComponent { Site.Name: { Length: > 0 } siteName }) return siteName;
        if (TypeDescriptor.GetProperties(value)["Name"] is { PropertyType: { } type } name &&
            type == typeof(string) && name.GetValue(value) is string { Length: > 0 } text) return text;
        return TypeDescriptor.GetConverter(value).ConvertToString(value) ?? value.ToString() ?? string.Empty;
    }

    protected virtual object[] GetItems(object? editValue)
    {
        if (editValue is not ICollection collection) return [];
        var items = new object[collection.Count];
        collection.CopyTo(items, 0);
        return items;
    }

    protected virtual object? SetItems(object? editValue, object[]? value)
    {
        if (editValue is not IList list) return editValue;
        var original = GetItems(list);
        try
        {
            list.Clear();
            if (value != null) foreach (var item in value) list.Add(item);
        }
        catch
        {
            if (!list.IsFixedSize && !list.IsReadOnly)
            {
                list.Clear();
                foreach (var item in original) list.Add(item);
            }
            throw;
        }
        return editValue;
    }

    protected object? GetService(Type serviceType) => Context?.GetService(serviceType) ?? _provider?.GetService(serviceType);
    protected virtual void ShowHelp() => (GetService(typeof(IHelpService)) as IHelpService)?.ShowHelpFromKeyword(HelpTopic);
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) is not { } service) return value;
        Context = context;
        _provider = provider;
        try
        {
            using var form = CreateCollectionForm();
            var host = GetService(typeof(IDesignerHost)) as IDesignerHost;
            using var transaction = host?.CreateTransaction("Edit " + CollectionItemType.Name + " collection");
            form.EditValue = value;
            try
            {
                if (form.ShowEditorDialog(service) != DialogResult.OK)
                {
                    transaction?.Cancel();
                    return value;
                }
                transaction?.Commit();
                return form.EditValue;
            }
            finally { form.EditValue = null; }
        }
        finally { _provider = null; }
    }

    public abstract class CollectionForm : Form
    {
        private object? _editValue;
        private readonly CollectionEditor _editor;
        public CollectionForm(CollectionEditor editor) => _editor = editor ?? throw new ArgumentNullException(nameof(editor));
        protected Type CollectionItemType => _editor.CollectionItemType;
        protected Type CollectionType => _editor.CollectionType;
        protected Type[] NewItemTypes => _editor.NewItemTypes;
        protected ITypeDescriptorContext? Context => _editor.Context;
        public object? EditValue
        {
            get => _editValue;
            set
            {
                if (ReferenceEquals(_editValue, value)) return;
                _editValue = value;
                OnEditValueChanged();
            }
        }
        protected object[] Items
        {
            get => _editor.GetItems(_editValue);
            set
            {
                if (Context?.OnComponentChanging() == false) return;
                _editValue = _editor.SetItems(_editValue, value);
                Context?.OnComponentChanged();
            }
        }
        protected abstract void OnEditValueChanged();
        protected override object? GetService(Type serviceType) => _editor?.GetService(serviceType) ?? base.GetService(serviceType);
        protected object? CreateInstance(Type itemType) => _editor.CreateInstance(itemType);
        protected void DestroyInstance(object? instance) => _editor.DestroyInstance(instance);
        protected bool CanRemoveInstance(object? value) => _editor.CanRemoveInstance(value);
        protected virtual bool CanSelectMultipleInstances() => _editor.CanSelectMultipleInstances();
        protected internal virtual DialogResult ShowEditorDialog(IWindowsFormsEditorService edSvc) => edSvc.ShowDialog(this);
        protected virtual void DisplayError(Exception e)
        {
            if (GetService(typeof(IUIService)) is IUIService service) service.ShowError(e);
            else MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

public class ArrayEditor(Type type) : CollectionEditor(type)
{
    protected override Type CreateCollectionItemType() => CollectionType.GetElementType() ?? base.CreateCollectionItemType();
    protected override object[] GetItems(object? editValue) => editValue is Array array ? array.Cast<object>().ToArray() : [];
    protected override object SetItems(object? editValue, object[]? value)
    {
        var result = Array.CreateInstance(CollectionItemType, value?.Length ?? 0);
        for (int i = 0; i < result.Length; i++) result.SetValue(value![i], i);
        return result;
    }
}
