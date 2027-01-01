using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;

namespace System.Windows.Forms;

// A table or column belongs to at most one collection. Validate the entire batch before connecting
// any style to the live grid, where a change immediately rebinds the current row and editor.
internal sealed class GridStyles<T>(Func<T, string> name, Func<T, bool> attached,
    Action<T, bool> attach, Action<CollectionChangeEventArgs> notify) where T : class
{
    internal readonly ArrayList Items = new();
    internal T? Find(string? key)
    {
        foreach (T item in Items)
            if (string.Equals(name(item), key, StringComparison.OrdinalIgnoreCase)) return item;
        return null;
    }

    internal void CheckName(T item, string key, T? replacing = null)
    {
        if (key.Length > 0 && Find(key) is { } existing && existing != item && existing != replacing)
            throw new ArgumentException($"A style for '{key}' already exists.");
    }

    private void Check(T item, T? replacing = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (attached(item) || Items.Contains(item)) throw new ArgumentException("The style already has an owner.");
        CheckName(item, name(item), replacing);
    }

    internal void Insert(int index, T item)
    {
        Check(item);
        Items.Insert(index, item);
        attach(item, true);
        notify(new(CollectionChangeAction.Add, item));
    }

    internal void AddRange(T[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var instances = new HashSet<T>(ReferenceEqualityComparer.Instance);
        foreach (var item in items)
        {
            Check(item);
            if (!instances.Add(item) || (name(item).Length > 0 && !names.Add(name(item))))
                throw new ArgumentException("Duplicate grid style.", nameof(items));
        }
        Items.AddRange(items);
        foreach (var item in items) attach(item, true);
        notify(new(CollectionChangeAction.Refresh, null));
    }

    internal void Replace(int index, T item)
    {
        var old = (T)Items[index]!;
        if (old == item) return;
        Check(item, old);
        Items[index] = item;
        attach(old, false);
        attach(item, true);
        notify(new(CollectionChangeAction.Refresh, item));
    }

    internal void Clear()
    {
        var old = Items.ToArray();
        Items.Clear();
        foreach (object? item in old) attach((T)item!, false);
        notify(new(CollectionChangeAction.Refresh, null));
    }

    internal void Remove(T item)
    {
        int index = Items.IndexOf(item);
        if (index >= 0) RemoveAt(index);
    }

    internal void RemoveAt(int index)
    {
        var item = (T)Items[index]!;
        Items.RemoveAt(index);
        attach(item, false);
        notify(new(CollectionChangeAction.Remove, item));
    }
}

public class GridColumnStylesCollection : BaseCollection, IList
{
    private readonly DataGridTableStyle _owner;
    private readonly GridStyles<DataGridColumnStyle> _styles;
    protected override ArrayList List => _styles.Items;
    internal GridColumnStylesCollection(DataGridTableStyle owner)
    {
        _owner = owner;
        _styles = new(s => s.MappingName, s => s.DataGridTableStyle != null,
            (s, attach) => s.Attach(attach ? owner : null), OnCollectionChanged);
    }

    internal void CheckName(DataGridColumnStyle item, string name) => _styles.CheckName(item, name);
    public DataGridColumnStyle this[int index] => (DataGridColumnStyle)List[index]!;
    public DataGridColumnStyle? this[string columnName] => _styles.Find(columnName);
    public bool Contains(string name) => this[name] != null;
    public bool Contains(DataGridColumnStyle column) => List.Contains(column);

    // The spelling is part of the WinForms API for callers using named arguments.
    public DataGridColumnStyle? this[PropertyDescriptor propertyDesciptor]
    {
        get
        {
            foreach (DataGridColumnStyle column in List)
                if (Equals(column.PropertyDescriptor, propertyDesciptor)) return column;
            return null;
        }
    }

    public int IndexOf(DataGridColumnStyle element) => List.IndexOf(element);
    public bool Contains(PropertyDescriptor propertyDescriptor) => this[propertyDescriptor] != null;

    public void ResetPropertyDescriptors()
    {
        foreach (DataGridColumnStyle column in List) column.PropertyDescriptor = null;
    }

    public virtual int Add(DataGridColumnStyle column)
    {
        int index = Count;
        _styles.Insert(index, column);
        return index;
    }

    public void AddRange(DataGridColumnStyle[] columns) => _styles.AddRange(columns);
    public void RemoveAt(int index) => _styles.RemoveAt(index);
    public void Remove(DataGridColumnStyle column) => _styles.Remove(column);
    public void Clear() => _styles.Clear();

    public event CollectionChangeEventHandler? CollectionChanged;
    protected void OnCollectionChanged(CollectionChangeEventArgs e)
    {
        _owner.ColumnsChanged();
        CollectionChanged?.Invoke(this, e);
    }

    object? IList.this[int index]
    {
        get => this[index];
        set => _styles.Replace(index, Require(value));
    }

    bool IList.IsFixedSize => false;
    bool IList.Contains(object? value) => List.Contains(value);
    int IList.IndexOf(object? value) => List.IndexOf(value);
    int IList.Add(object? value) => Add(Require(value));
    void IList.Remove(object? value) { if (value is DataGridColumnStyle style) Remove(style); }
    void IList.Insert(int index, object? value) => _styles.Insert(index, Require(value));
    private static DataGridColumnStyle Require(object? value) =>
        value as DataGridColumnStyle ?? throw new ArgumentException("Expected a DataGridColumnStyle.", nameof(value));
}

public class GridTableStylesCollection : BaseCollection, IList
{
    private readonly DataGrid _owner;
    private readonly GridStyles<DataGridTableStyle> _styles;
    protected override ArrayList List => _styles.Items;
    internal GridTableStylesCollection(DataGrid owner)
    {
        _owner = owner;
        _styles = new(s => s.MappingName, s => s.DataGrid != null,
            (s, attach) => s.DataGrid = attach ? owner : null, OnCollectionChanged);
    }

    internal void CheckName(DataGridTableStyle item, string name) => _styles.CheckName(item, name);
    public DataGridTableStyle this[int index] => (DataGridTableStyle)List[index]!;
    public DataGridTableStyle? this[string tableName] => _styles.Find(tableName);
    public bool Contains(string name) => this[name] != null;
    public bool Contains(DataGridTableStyle table) => List.Contains(table);

    public virtual int Add(DataGridTableStyle table)
    {
        int index = Count;
        _styles.Insert(index, table);
        return index;
    }

    public virtual void AddRange(DataGridTableStyle[] tables) => _styles.AddRange(tables);
    public void RemoveAt(int index) => _styles.RemoveAt(index);
    public void Remove(DataGridTableStyle table) => _styles.Remove(table);
    public void Clear() => _styles.Clear();

    public event CollectionChangeEventHandler? CollectionChanged;
    protected void OnCollectionChanged(CollectionChangeEventArgs e)
    {
        _owner.StylesChanged();
        CollectionChanged?.Invoke(this, e);
    }

    object? IList.this[int index]
    {
        get => this[index];
        set => _styles.Replace(index, Require(value));
    }

    bool IList.IsFixedSize => false;
    bool IList.Contains(object? value) => List.Contains(value);
    int IList.IndexOf(object? value) => List.IndexOf(value);
    int IList.Add(object? value) => Add(Require(value));
    void IList.Remove(object? value) { if (value is DataGridTableStyle style) Remove(style); }
    void IList.Insert(int index, object? value) => _styles.Insert(index, Require(value));
    private static DataGridTableStyle Require(object? value) =>
        value as DataGridTableStyle ?? throw new ArgumentException("Expected a DataGridTableStyle.", nameof(value));
}
