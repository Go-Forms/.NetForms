using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace System.Windows.Forms;

public sealed partial class HtmlDocument
{
    internal static string FieldValue(IElement node) => node switch
    {
        IHtmlInputElement input => input.Value ?? string.Empty,
        IHtmlTextAreaElement area => area.Value ?? string.Empty,
        IHtmlSelectElement select => select.Value ?? string.Empty,
        _ => node.GetAttribute("value") ?? string.Empty
    };

    internal void UpdateField(HtmlElement field, string text)
    {
        switch (field.Node)
        {
            case IHtmlInputElement input: input.Value = text; break;
            case IHtmlTextAreaElement area: area.Value = text; break;
            default: return;
        }
        field.Dispatch(new("input", field));
        if (IsCurrent) Browser.Invalidate();
    }

    private static HtmlElement? Nearest(HtmlElement? element, string tag)
    {
        for (; element != null; element = element.Parent) if (element.TagName == tag) return element;
        return null;
    }

    internal void Activate(HtmlElement start)
    {
        if (!IsCurrent || !start.Enabled) return;
        for (HtmlElement? item = start; item != null; item = item.Parent)
        {
            if (!item.Enabled) return;
            switch (item.TagName)
            {
                case "A" or "AREA" when item.Node.HasAttribute("href"):
                    if (ResolveLink(item.GetAttribute("href")) is { } link)
                        Browser.Follow(this, link, item.GetAttribute("target"));
                    return;
                case "LABEL" when item.GetAttribute("for") is { Length: > 0 } id:
                    if (GetElementById(id) is { } control && control.TagName is "INPUT" or "SELECT" or "TEXTAREA" or "BUTTON")
                    {
                        control.Focus();
                        control.InvokeMember("click");
                    }
                    return;
                case "BUTTON" or "INPUT":
                    item.Focus();
                    string type = item.GetAttribute("type").ToLowerInvariant();
                    if (type is "checkbox" or "radio" && item.Node is IHtmlInputElement input)
                    {
                        input.IsChecked = type == "radio" || !input.IsChecked;
                        item.Dispatch(new("input", item));
                        item.Dispatch(new("change", item));
                        Changed();
                    }
                    else if (type == "reset") ResetForm(item);
                    else if (type is "submit" or "image" || type.Length == 0 && item.TagName == "BUTTON") Submit(item);
                    return;
                case "TEXTAREA": item.Focus(); return;
                case "SELECT":
                    item.Focus();
                    if (item.Node is IHtmlSelectElement select && select.Options.Length > 0)
                    {
                        select.Options[(select.SelectedIndex + 1) % select.Options.Length].IsSelected = true;
                        item.Dispatch(new("change", item));
                        Changed();
                    }
                    return;
            }
        }
    }

    internal void ResetForm(HtmlElement element)
    {
        var form = Nearest(element, "FORM");
        if (form?.Node is not IHtmlFormElement html || !form.Dispatch(new("reset", form))) return;
        html.Reset();
        Changed();
    }

    internal void Submit(HtmlElement sender)
    {
        var form = Nearest(sender, "FORM");
        if (form == null || !IsCurrent || !form.Dispatch(new("submit", form))) return;
        if (ResolveLink(form.GetAttribute("action")) is not { } target) return;
        var pairs = new List<string>();
        foreach (var node in form.Node.QuerySelectorAll("input,textarea,select,button"))
        {
            if (node.HasAttribute("disabled") || node.GetAttribute("name") is not { Length: > 0 } name) continue;
            var type = node.GetAttribute("type")?.ToLowerInvariant();
            if (type is "reset" or "button" or "file") continue;
            if (node != sender.Node && (node.LocalName == "button" || type is "submit" or "image")) continue;
            if (type is "checkbox" or "radio" && node is IHtmlInputElement { IsChecked: false }) continue;
            void Add(string? value) => pairs.Add(WebUtility.UrlEncode(name) + "=" + WebUtility.UrlEncode(value ?? ""));
            if (node is IHtmlSelectElement select)
            {
                foreach (var option in select.Options) if (option.IsSelected && !option.IsDisabled) Add(option.Value);
            }
            else Add(type is "checkbox" or "radio" && !node.HasAttribute("value") ? "on" : FieldValue(node));
        }

        string encoded = string.Join("&", pairs);
        if (string.Equals(form.GetAttribute("method"), "post", StringComparison.OrdinalIgnoreCase))
            Browser.Follow(this, target, form.GetAttribute("target"), System.Text.Encoding.UTF8.GetBytes(encoded));
        else
        {
            if (target.Scheme is not ("http" or "https" or "file")) return;
            var builder = new UriBuilder(target) { Query = encoded };
            Browser.Follow(this, builder.Uri, form.GetAttribute("target"));
        }
    }
}
