using System;
using System.Collections;
using System.Collections.Generic;

namespace System.Windows.Forms.Layout;

/// <summary>The elements arranged by a layout, in their current display order.</summary>
public class ArrangedElementCollection : IList
{
    private List<object>? _items;
    private protected List<object> InnerList => _items ??= new List<object>();

    // Typed collections expose their own backing list through the same non-generic view.
    private protected virtual IList Elements => InnerList;

    internal ArrangedElementCollection() { }

    internal ArrangedElementCollection(int capacity) => _items = new List<object>(capacity);

    public virtual int Count => Elements.Count;

    public virtual bool IsReadOnly => true;

    bool IList.IsFixedSize => false;

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    object? IList.this[int index]
    {
        get => Elements[index];
        set => throw new NotSupportedException();
    }

    public override bool Equals(object? obj)
    {
        if (obj is not ArrangedElementCollection other || other.Count != Count) return false;
        for (int i = 0; i < Count; i++)
            if (!Equals(Elements[i], other.Elements[i])) return false;
        return true;
    }

    public override int GetHashCode() => Count;

    public void CopyTo(Array array, int index) => ((ICollection)Elements).CopyTo(array, index);

    public virtual IEnumerator GetEnumerator() => Elements.GetEnumerator();

    int IList.Add(object? value) => throw new NotSupportedException();

    void IList.Clear() => throw new NotSupportedException();

    bool IList.Contains(object? value) => value != null && Elements.Contains(value);

    int IList.IndexOf(object? value) => value == null ? -1 : Elements.IndexOf(value);

    void IList.Insert(int index, object? value) => throw new NotSupportedException();

    void IList.Remove(object? value) => throw new NotSupportedException();

    void IList.RemoveAt(int index) => throw new NotSupportedException();
}
