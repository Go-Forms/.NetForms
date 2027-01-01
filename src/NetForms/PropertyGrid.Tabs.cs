using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Windows.Forms.Design;
using System.Windows.Forms.PropertyGridInternal;

namespace System.Windows.Forms;

public partial class PropertyGrid
{
    private AttributeCollection _browsableAttributes = new(BrowsableAttribute.Yes);
    private Attribute[] _propertyFilter = [BrowsableAttribute.Yes];
    private readonly List<(PropertyTab Tab, PropertyTabScope Scope)> _tabs = new();
    private PropertyTab? _selectedTab;
    private bool _showEvents = true;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public AttributeCollection BrowsableAttributes
    {
        get => _browsableAttributes;
        set
        {
            _browsableAttributes = value ?? new AttributeCollection(BrowsableAttribute.Yes);
            _propertyFilter = new Attribute[_browsableAttributes.Count];
            _browsableAttributes.CopyTo(_propertyFilter, 0);
            Rebuild();
        }
    }

    protected virtual Type DefaultTabType => typeof(PropertiesTab);

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PropertyTabCollection PropertyTabs => field ??= new PropertyTabCollection(this);

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PropertyTab SelectedTab => _selectedTab ??= AddTab(DefaultTabType, PropertyTabScope.Static)
        ?? throw new InvalidOperationException("The default tab must derive from PropertyTab.");

    [Category("Property Changed")]
    [Description("Occurs when the selected property tab changes.")]
    public event PropertyTabChangedEventHandler? PropertyTabChanged;

    protected virtual void OnPropertyTabChanged(PropertyTabChangedEventArgs e) => PropertyTabChanged?.Invoke(this, e);

    protected void OnComComponentNameChanged(ComponentRenameEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (Array.IndexOf(_selectedObjects, e.Component) >= 0) Rebuild();
        ComponentNameChanged?.Invoke(this, e);
    }

    protected void OnNotifyPropertyValueUIItemsChanged(object? sender, EventArgs e) => Invalidate();

    protected virtual PropertyTab? CreatePropertyTab(Type tabType)
    {
        ArgumentNullException.ThrowIfNull(tabType);
        if (!typeof(PropertyTab).IsAssignableFrom(tabType) || tabType.IsAbstract) return null;
        var constructor = tabType.GetConstructor([typeof(IServiceProvider)]);
        if (constructor != null) return (PropertyTab)constructor.Invoke([new TabServices(this)]);
        return tabType.GetConstructor(Type.EmptyTypes)?.Invoke(null) as PropertyTab;
    }

    private sealed class TabServices(PropertyGrid grid) : IServiceProvider
    {
        public object? GetService(Type serviceType) => grid.DesignService(serviceType);
    }

    private object? DesignService(Type serviceType) =>
        (SelectedObject as IComponent)?.Site?.GetService(serviceType) ?? GetService(serviceType);

    private PropertyTab? AddTab(Type type, PropertyTabScope scope)
    {
        foreach (var existing in _tabs)
            if (existing.Tab.GetType() == type) return existing.Tab;

        if (CreatePropertyTab(type) is not { } tab) return null;
        if (tab.Bitmap == null || string.IsNullOrEmpty(tab.TabName))
        {
            tab.Dispose();
            throw new ArgumentException("A property tab requires a name and a bitmap.");
        }

        int index = _tabs.Count;
        if (type == DefaultTabType) index = 0;
        else if (type == typeof(EventsTab)) index = Math.Min(1, index);
        else
        {
            while (index > 1 && _tabs[index - 1].Tab is not EventsTab &&
                string.Compare(_tabs[index - 1].Tab.TabName, tab.TabName, StringComparison.CurrentCulture) > 0) index--;
        }
        _tabs.Insert(index, (tab, scope));
        return tab;
    }

    private void SelectTab(PropertyTab tab)
    {
        if (ReferenceEquals(tab, _selectedTab)) return;
        EndEdit(commit: true);
        var previous = _selectedTab;
        _selectedTab = tab;
        UpdateToolbarState();
        OnPropertyTabChanged(new PropertyTabChangedEventArgs(previous, tab));
        Rebuild();
    }

    private void RemoveTabs(Predicate<(PropertyTab Tab, PropertyTabScope Scope)> remove)
    {
        for (int i = _tabs.Count - 1; i >= 0; i--)
        {
            var entry = _tabs[i];
            if (!remove(entry)) continue;
            _tabs.RemoveAt(i);
            if (entry.Tab == _selectedTab)
            {
                if (_tabs.Count == 0) _selectedTab = null;
                else SelectTab(_tabs[0].Tab);
            }
            entry.Tab.Dispose();
        }
    }

    protected void ShowEventsButton(bool value)
    {
        if (_showEvents == value) return;
        _showEvents = value;
        UpdateTabs(PropertyTabScope.Component);
        Rebuild();
    }

    private static void CheckScope(PropertyTabScope tabScope)
    {
        if (tabScope is not (PropertyTabScope.Component or PropertyTabScope.Document))
            throw new ArgumentException("Expected Component or Document scope.", nameof(tabScope));
    }

    public void RefreshTabs(PropertyTabScope tabScope)
    {
        CheckScope(tabScope);
        UpdateTabs(tabScope);
        Rebuild();
    }

    private void UpdateTabs(PropertyTabScope scope)
    {
        RemoveTabs(entry => entry.Scope >= scope && entry.Tab is not EventsTab);
        if (_showEvents && DesignService(typeof(IEventBindingService)) != null && SelectedObject is IComponent)
            AddTab(typeof(EventsTab), PropertyTabScope.Static);
        else
            RemoveTabs(entry => entry.Tab is EventsTab);

        if (scope == PropertyTabScope.Document && DesignService(typeof(IDesignerHost)) is IDesignerHost host)
        {
            foreach (IComponent component in host.Container.Components)
                foreach (var type in TabsFor(component, PropertyTabScope.Document))
                    AddTab(type, PropertyTabScope.Document);
        }

        if (SelectedObject != null)
        {
            var common = new HashSet<Type>(TabsFor(SelectedObject, PropertyTabScope.Component));
            for (int i = 1; i < _selectedObjects.Length && common.Count > 0; i++)
                common.IntersectWith(TabsFor(_selectedObjects[i]!, PropertyTabScope.Component));
            foreach (var type in common)
            {
                var tab = AddTab(type, PropertyTabScope.Component);
                if (tab != null) tab.Components = SelectedObjects!;
            }
        }
        UpdateToolbar();
    }

    private static IEnumerable<Type> TabsFor(object component, PropertyTabScope scope)
    {
        foreach (Attribute attribute in TypeDescriptor.GetAttributes(component))
        {
            if (attribute is not PropertyTabAttribute tabs) continue;
            var classes = tabs.TabClasses;
            for (int i = 0; i < classes.Length; i++)
                if (tabs.TabScopes[i] == scope) yield return classes[i];
        }
    }

    public class PropertyTabCollection : ICollection
    {
        private readonly PropertyGrid _grid;

        internal PropertyTabCollection(PropertyGrid grid) => _grid = grid;

        public int Count => _grid._tabs.Count;
        public PropertyTab this[int index] => _grid._tabs[index].Tab;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        void ICollection.CopyTo(Array array, int index)
        {
            for (int i = 0; i < Count; i++) array.SetValue(this[i], index + i);
        }

        public IEnumerator GetEnumerator()
        {
            foreach (var entry in _grid._tabs) yield return entry.Tab;
        }

        public void AddTabType(Type propertyTabType) => AddTabType(propertyTabType, PropertyTabScope.Global);

        public void AddTabType(Type propertyTabType, PropertyTabScope tabScope)
        {
            if (_grid.AddTab(propertyTabType, tabScope) != null) _grid.UpdateToolbar();
        }

        public void RemoveTabType(Type propertyTabType)
        {
            _grid.RemoveTabs(entry => entry.Tab.GetType() == propertyTabType);
            _grid.UpdateToolbar();
        }

        public void Clear(PropertyTabScope tabScope)
        {
            CheckScope(tabScope);
            _grid.RemoveTabs(entry => entry.Scope >= tabScope);
            _grid.UpdateToolbar();
        }
    }
}
