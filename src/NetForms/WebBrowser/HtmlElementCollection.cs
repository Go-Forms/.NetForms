using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AngleSharp.Dom;

namespace System.Windows.Forms;

/// <summary>A live view over a document or an element's descendants.</summary>
public sealed class HtmlElementCollection : ICollection
{
    private readonly HtmlDocument _document;
    private readonly Func<IEnumerable<IElement>> _query;
    internal HtmlElementCollection(HtmlDocument document, Func<IEnumerable<IElement>> query) =>
        (_document, _query) = (document, query);

    public int Count => _query().Count();
    public HtmlElement this[int index] => _document.Wrap(_query().ElementAtOrDefault(index)
        ?? throw new ArgumentOutOfRangeException(nameof(index)))!;
    public HtmlElement? this[string elementId] => _document.Wrap(_query().FirstOrDefault(element =>
        element.Id == elementId || element.GetAttribute("name") == elementId));

    public HtmlElementCollection GetElementsByName(string name) =>
        new(_document, () => _query().Where(element => element.GetAttribute("name") == name));

    public IEnumerator GetEnumerator() => _query().Select(node => _document.Wrap(node)!).ToArray().GetEnumerator();
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    void ICollection.CopyTo(Array array, int index) => _query().Select(node => _document.Wrap(node)!).ToArray().CopyTo(array, index);
}

public class HtmlWindowCollection : ICollection
{
    private readonly HtmlWindow _owner;
    internal HtmlWindowCollection(HtmlWindow owner) => _owner = owner;
    private IReadOnlyList<HtmlWindow> Children => _owner.ChildWindows();
    public int Count => Children.Count;
    public HtmlWindow this[int index] => Children[index];
    public HtmlWindow? this[string windowId] => Children.FirstOrDefault(frame =>
        frame.Name == windowId || frame.WindowFrameElement?.Id == windowId);
    public IEnumerator GetEnumerator() => Children.GetEnumerator();
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    void ICollection.CopyTo(Array array, int index) => Children.ToArray().CopyTo(array, index);
}
