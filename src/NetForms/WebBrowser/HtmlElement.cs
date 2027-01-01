using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using AngleSharp.Dom;

namespace System.Windows.Forms;

public sealed partial class HtmlElement
{
    private Point _localOffset;

    internal HtmlElement(HtmlDocument document, IElement node) => (Document, Node) = (document, node);
    internal IElement Node { get; }
    public HtmlDocument Document { get; }
    public object DomElement => Node;
    public string TagName => Node.TagName;
    public string Id { get => Node.Id ?? string.Empty; set => SetAttribute("id", value); }
    public string Name { get => GetAttribute("name"); set => SetAttribute("name", value); }
    public string Style { get => GetAttribute("style"); set => SetAttribute("style", value); }
    public bool CanHaveChildren => Node.LocalName is not ("area" or "base" or "br" or "col" or "embed" or
        "hr" or "img" or "input" or "link" or "meta" or "param" or "source" or "track" or "wbr");
    public bool Enabled
    {
        get => !Node.HasAttribute("disabled");
        set => ToggleAttribute("disabled", !value);
    }
    public short TabIndex
    {
        get => short.TryParse(GetAttribute("tabindex"), NumberStyles.Integer, CultureInfo.InvariantCulture, out short order)
            ? order : (short)0;
        set => SetAttribute("tabindex", value.ToString(CultureInfo.InvariantCulture));
    }

    public HtmlElementCollection All => GetElementsByTagName("*");
    public HtmlElementCollection Children => new(Document, () => Node.Children);
    public HtmlElement? Parent => Document.Wrap(Node.ParentElement);
    public HtmlElement? FirstChild => Document.Wrap(Node.FirstElementChild);
    public HtmlElement? NextSibling => Document.Wrap(Node.NextElementSibling);

    public string InnerHtml
    {
        get => Node.InnerHtml;
        set { EnsureContainer(); Node.InnerHtml = value ?? string.Empty; Changed(); }
    }

    public string InnerText
    {
        get => Node.TextContent;
        set { EnsureContainer(); Node.TextContent = value ?? string.Empty; Changed(); }
    }

    public string OuterHtml
    {
        get => Node.OuterHtml;
        set { Node.OuterHtml = value ?? string.Empty; Changed(); }
    }

    public string OuterText
    {
        get => InnerText;
        set
        {
            Node.Replace(Document.Dom.CreateTextNode(value ?? string.Empty));
            Changed();
        }
    }

    private void Changed() => Document.Changed();
    private void EnsureContainer()
    {
        if (!CanHaveChildren) throw new NotSupportedException($"A {TagName} element cannot have children.");
    }

    public HtmlElementCollection GetElementsByTagName(string tagName)
    {
        ArgumentNullException.ThrowIfNull(tagName);
        return new(Document, () => Node.GetElementsByTagName(tagName));
    }

    private static string AttributeName(string name) =>
        string.Equals(name, "className", StringComparison.OrdinalIgnoreCase) ? "class" : name;

    public string GetAttribute(string attributeName)
    {
        ArgumentException.ThrowIfNullOrEmpty(attributeName);
        string name = AttributeName(attributeName);
        if (string.Equals(name, "value", StringComparison.OrdinalIgnoreCase)) return HtmlDocument.FieldValue(Node);
        if (string.Equals(name, "checked", StringComparison.OrdinalIgnoreCase) && Node is AngleSharp.Html.Dom.IHtmlInputElement input)
            return input.IsChecked ? "checked" : string.Empty;
        return Node.GetAttribute(name) ?? string.Empty;
    }

    public void SetAttribute(string attributeName, string? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(attributeName);
        string name = AttributeName(attributeName);
        string text = value ?? string.Empty;
        Node.SetAttribute(name, text);
        if (string.Equals(name, "value", StringComparison.OrdinalIgnoreCase))
        {
            if (Node is AngleSharp.Html.Dom.IHtmlInputElement input) input.Value = text;
            if (Node is AngleSharp.Html.Dom.IHtmlSelectElement select) select.Value = text;
            if (Node is AngleSharp.Html.Dom.IHtmlTextAreaElement area) area.Value = text;
        }
        Changed();
    }

    internal void ToggleAttribute(string name, bool enabled)
    {
        if (enabled) Node.SetAttribute(name, name);
        else Node.RemoveAttribute(name);
        Changed();
    }

    public HtmlElement AppendChild(HtmlElement newElement) =>
        InsertAdjacentElement(HtmlElementInsertionOrientation.BeforeEnd, newElement);

    public HtmlElement InsertAdjacentElement(HtmlElementInsertionOrientation orientation, HtmlElement newElement)
    {
        ArgumentNullException.ThrowIfNull(newElement);
        if (newElement.Document != Document) throw new ArgumentException("The element belongs to another document.", nameof(newElement));
        var other = newElement.Node;
        for (var ancestor = Node; ancestor != null; ancestor = ancestor.ParentElement)
            if (other == ancestor) throw new ArgumentException("An element cannot contain itself.", nameof(newElement));
        switch (orientation)
        {
            case HtmlElementInsertionOrientation.BeforeBegin: Node.Before(other); break;
            case HtmlElementInsertionOrientation.AfterBegin: EnsureContainer(); Node.InsertBefore(other, Node.FirstChild); break;
            case HtmlElementInsertionOrientation.BeforeEnd: EnsureContainer(); Node.AppendChild(other); break;
            case HtmlElementInsertionOrientation.AfterEnd: Node.After(other); break;
            default: throw new InvalidEnumArgumentException(nameof(orientation), (int)orientation, typeof(HtmlElementInsertionOrientation));
        }
        Changed();
        return newElement;
    }

    public Rectangle ClientRectangle => new(Point.Empty, Document.ClientBounds(this).Size);
    public HtmlElement? OffsetParent
    {
        get
        {
            if (TagName is "HTML" or "BODY") return null;
            for (var parent = Parent; parent != null; parent = parent.Parent)
                if (parent.TagName is "BODY" or "TD" or "TH" or "TABLE" ||
                    parent.Style.Contains("position", StringComparison.OrdinalIgnoreCase)) return parent;
            return null;
        }
    }

    public Rectangle OffsetRectangle
    {
        get
        {
            var bounds = Document.ClientBounds(this);
            if (OffsetParent is { } parent)
            {
                var origin = Document.ClientBounds(parent);
                bounds.Offset(-origin.X, -origin.Y);
            }
            return bounds;
        }
    }

    private bool ScrollsPage => TagName is "BODY" or "HTML";
    public Rectangle ScrollRectangle => ScrollsPage
        ? new Rectangle(Point.Empty, Document.ContentSize) : ClientRectangle;

    public int ScrollLeft
    {
        get => ScrollsPage ? Document.ScrollOffset.X : _localOffset.X;
        set
        {
            if (ScrollsPage) Document.Window.ScrollTo(value, ScrollTop);
            else _localOffset.X = Math.Max(0, value);
        }
    }

    public int ScrollTop
    {
        get => ScrollsPage ? Document.ScrollOffset.Y : _localOffset.Y;
        set
        {
            if (ScrollsPage) Document.Window.ScrollTo(ScrollLeft, value);
            else _localOffset.Y = Math.Max(0, value);
        }
    }

    public void ScrollIntoView(bool alignWithTop) => Document.ScrollIntoView(this, alignWithTop);
    public void Focus()
    {
        if (!Enabled) return;
        Document.Focus();
        Document.SetActive(this);
    }

    public void RemoveFocus()
    {
        if (this == Document.ActiveElement) Document.SetActive(null);
    }

    internal bool Dispatch(HtmlElementEventArgs args, bool bubble = true)
    {
        for (HtmlElement? current = this; current != null; current = current.Parent)
        {
            current.Fire(args);
            if (!bubble || !args.BubbleEvent) return args.ReturnValue;
        }
        Document.Fire(args);
        return args.ReturnValue;
    }

    public void RaiseEvent(string eventName)
    {
        var e = new HtmlElementEventArgs(eventName, this);
        if (Dispatch(e) && e.EventType == "click") Document.Activate(this);
    }

    public object? InvokeMember(string methodName) => InvokeMember(methodName, []);
    public object? InvokeMember(string methodName, params object?[]? parameter)
    {
        ArgumentException.ThrowIfNullOrEmpty(methodName);
        object? Argument(int n) => parameter != null && n < parameter.Length ? parameter[n] : null;
        string Text(int n) => Argument(n)?.ToString() ?? string.Empty;
        switch (methodName.ToLowerInvariant())
        {
            case "click": if (Enabled) RaiseEvent("click"); break;
            case "focus": Focus(); break;
            case "blur": RemoveFocus(); break;
            case "select": Focus(); Document.SelectText(this); break;
            case "getattribute": return GetAttribute(Text(0));
            case "setattribute": SetAttribute(Text(0), Text(1)); break;
            case "hasattribute": return Node.HasAttribute(AttributeName(Text(0)));
            case "removeattribute": Node.RemoveAttribute(AttributeName(Text(0))); Changed(); break;
            case "scrollintoview": ScrollIntoView(Argument(0) is not false); break;
            case "appendchild" when Argument(0) is HtmlElement child: return AppendChild(child);
            case "remove": Node.Remove(); Changed(); break;
            case "submit": Document.Submit(this); break;
            case "reset": Document.ResetForm(this); break;
            case "tostring": return OuterHtml;
        }
        return null;
    }

    public static bool operator ==(HtmlElement? left, HtmlElement? right) => ReferenceEquals(left?.Node, right?.Node);
    public static bool operator !=(HtmlElement? left, HtmlElement? right) => !(left == right);
    public override bool Equals(object? obj) => obj is HtmlElement other && this == other;
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(Node);
}
