using System;
using System.Collections.Generic;
using System.Drawing;

namespace System.Windows.Forms;

public delegate void HtmlElementErrorEventHandler(object? sender, HtmlElementErrorEventArgs e);
public delegate void HtmlElementEventHandler(object? sender, HtmlElementEventArgs e);

public sealed class HtmlElementErrorEventArgs : EventArgs
{
    internal HtmlElementErrorEventArgs(string description, int line, Uri url) =>
        (Description, LineNumber, Url) = (description, line, url);
    public string Description { get; }
    public bool Handled { get; set; }
    public int LineNumber { get; }
    public Uri Url { get; }
}

public sealed class HtmlElementEventArgs : EventArgs
{
    internal HtmlElementEventArgs(string eventName, HtmlElement? target, MouseEventArgs? mouse = null,
        int key = 0, HtmlElement? from = null, HtmlElement? to = null)
    {
        EventType = HtmlEvents.Normalize(eventName);
        MouseButtonsPressed = mouse?.Button ?? MouseButtons.None;
        ClientMousePosition = mouse?.Location ?? Point.Empty;
        var browser = target?.Document.Browser;
        MousePosition = mouse != null && browser != null ? browser.PointToScreen(mouse.Location) : ClientMousePosition;
        if (mouse != null && target != null)
        {
            var bounds = target.Document.ClientBounds(target);
            OffsetMousePosition = new(mouse.X - bounds.X, mouse.Y - bounds.Y);
        }
        KeyPressedCode = key;
        Keys modifiers = Control.ModifierKeys;
        AltKeyPressed = (modifiers & Keys.Alt) != 0;
        CtrlKeyPressed = (modifiers & Keys.Control) != 0;
        ShiftKeyPressed = (modifiers & Keys.Shift) != 0;
        FromElement = from;
        ToElement = to;
    }

    public MouseButtons MouseButtonsPressed { get; }
    public Point ClientMousePosition { get; }
    public Point OffsetMousePosition { get; }
    public Point MousePosition { get; }
    public bool BubbleEvent { get; set; } = true;
    public int KeyPressedCode { get; }
    public bool AltKeyPressed { get; }
    public bool CtrlKeyPressed { get; }
    public bool ShiftKeyPressed { get; }
    public string EventType { get; }
    public bool ReturnValue { get; set; } = true;
    public HtmlElement? FromElement { get; }
    public HtmlElement? ToElement { get; }
}

internal sealed class HtmlEvents
{
    private Dictionary<string, EventHandler>? _handlers;

    internal static string Normalize(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        string lower = name.ToLowerInvariant();
        return lower.StartsWith("on", StringComparison.Ordinal) ? lower[2..] : lower;
    }

    internal void Attach(string name, EventHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        string key = Normalize(name);
        _handlers ??= new();
        _handlers[key] = _handlers.GetValueOrDefault(key) + handler;
    }

    internal void Detach(string name, EventHandler handler)
    {
        string key = Normalize(name);
        if (_handlers == null || !_handlers.TryGetValue(key, out var current)) return;
        var next = current - handler;
        if (next == null) _handlers.Remove(key);
        else _handlers[key] = next;
    }

    internal void Raise(object sender, HtmlElementEventArgs e) =>
        _handlers?.GetValueOrDefault(e.EventType)?.Invoke(sender, e);
}

public sealed partial class HtmlElement
{
    private readonly HtmlEvents _events = new();
    public event HtmlElementEventHandler? Click;
    public event HtmlElementEventHandler? DoubleClick;
    public event HtmlElementEventHandler? Drag;
    public event HtmlElementEventHandler? DragEnd;
    public event HtmlElementEventHandler? DragLeave;
    public event HtmlElementEventHandler? DragOver;
    public event HtmlElementEventHandler? Focusing;
    public event HtmlElementEventHandler? GotFocus;
    public event HtmlElementEventHandler? LosingFocus;
    public event HtmlElementEventHandler? LostFocus;
    public event HtmlElementEventHandler? KeyDown;
    public event HtmlElementEventHandler? KeyPress;
    public event HtmlElementEventHandler? KeyUp;
    public event HtmlElementEventHandler? MouseMove;
    public event HtmlElementEventHandler? MouseDown;
    public event HtmlElementEventHandler? MouseOver;
    public event HtmlElementEventHandler? MouseUp;
    public event HtmlElementEventHandler? MouseEnter;
    public event HtmlElementEventHandler? MouseLeave;

    public void AttachEventHandler(string eventName, EventHandler eventHandler) => _events.Attach(eventName, eventHandler);
    public void DetachEventHandler(string eventName, EventHandler eventHandler) => _events.Detach(eventName, eventHandler);

    internal void Fire(HtmlElementEventArgs e)
    {
        switch (e.EventType)
        {
            case "click": Click?.Invoke(this, e); break;
            case "dblclick": DoubleClick?.Invoke(this, e); break;
            case "drag": Drag?.Invoke(this, e); break;
            case "dragend": DragEnd?.Invoke(this, e); break;
            case "dragleave": DragLeave?.Invoke(this, e); break;
            case "dragover": DragOver?.Invoke(this, e); break;
            case "focusin": Focusing?.Invoke(this, e); break;
            case "focus": GotFocus?.Invoke(this, e); break;
            case "focusout": LosingFocus?.Invoke(this, e); break;
            case "blur": LostFocus?.Invoke(this, e); break;
            case "keydown": KeyDown?.Invoke(this, e); break;
            case "keypress": KeyPress?.Invoke(this, e); break;
            case "keyup": KeyUp?.Invoke(this, e); break;
            case "mousemove": MouseMove?.Invoke(this, e); break;
            case "mousedown": MouseDown?.Invoke(this, e); break;
            case "mouseover": MouseOver?.Invoke(this, e); break;
            case "mouseup": MouseUp?.Invoke(this, e); break;
            case "mouseenter": MouseEnter?.Invoke(this, e); break;
            case "mouseleave": MouseLeave?.Invoke(this, e); break;
        }
        _events.Raise(this, e);
    }
}

public sealed partial class HtmlDocument
{
    private readonly HtmlEvents _events = new();
    public event HtmlElementEventHandler? Click;
    public event HtmlElementEventHandler? ContextMenuShowing;
    public event HtmlElementEventHandler? Focusing;
    public event HtmlElementEventHandler? LosingFocus;
    public event HtmlElementEventHandler? MouseDown;
    public event HtmlElementEventHandler? MouseLeave;
    public event HtmlElementEventHandler? MouseMove;
    public event HtmlElementEventHandler? MouseOver;
    public event HtmlElementEventHandler? MouseUp;
    public event HtmlElementEventHandler? Stop;

    public void AttachEventHandler(string eventName, EventHandler eventHandler) => _events.Attach(eventName, eventHandler);
    public void DetachEventHandler(string eventName, EventHandler eventHandler) => _events.Detach(eventName, eventHandler);

    internal void Fire(HtmlElementEventArgs e)
    {
        switch (e.EventType)
        {
            case "click": Click?.Invoke(this, e); break;
            case "contextmenu": ContextMenuShowing?.Invoke(this, e); break;
            case "focusin": Focusing?.Invoke(this, e); break;
            case "focusout": LosingFocus?.Invoke(this, e); break;
            case "mousedown": MouseDown?.Invoke(this, e); break;
            case "mouseleave": MouseLeave?.Invoke(this, e); break;
            case "mousemove": MouseMove?.Invoke(this, e); break;
            case "mouseover": MouseOver?.Invoke(this, e); break;
            case "mouseup": MouseUp?.Invoke(this, e); break;
            case "stop": Stop?.Invoke(this, e); break;
        }
        _events.Raise(this, e);
    }
}

public sealed partial class HtmlWindow
{
    private readonly HtmlEvents _events = new();
    public event HtmlElementErrorEventHandler? Error;
    public event HtmlElementEventHandler? GotFocus;
    public event HtmlElementEventHandler? Load;
    public event HtmlElementEventHandler? LostFocus;
    public event HtmlElementEventHandler? Resize;
    public event HtmlElementEventHandler? Scroll;
    public event HtmlElementEventHandler? Unload;

    public void AttachEventHandler(string eventName, EventHandler eventHandler) => _events.Attach(eventName, eventHandler);
    public void DetachEventHandler(string eventName, EventHandler eventHandler) => _events.Detach(eventName, eventHandler);

    internal void Fire(HtmlElementEventArgs e)
    {
        switch (e.EventType)
        {
            case "focus": GotFocus?.Invoke(this, e); break;
            case "load": Load?.Invoke(this, e); break;
            case "blur": LostFocus?.Invoke(this, e); break;
            case "resize": Resize?.Invoke(this, e); break;
            case "scroll": Scroll?.Invoke(this, e); break;
            case "unload": Unload?.Invoke(this, e); break;
        }
        _events.Raise(this, e);
    }
}
