using System;
using System.Drawing;
using System.Linq;

namespace System.Windows.Forms;

public partial class WebBrowser
{
    private TextBox? _input;
    private HtmlElement? _field;
    private string? _originalValue;
    private bool _sync;
    private Cursor? _restore;

    private static HtmlElement? FindAnchor(HtmlElement? node)
    {
        for (; node != null; node = node.Parent)
            if (node.TagName == "A" && node.Node.HasAttribute("href")) return node;
        return null;
    }

    private static HtmlElement? FocusableParent(HtmlElement? node)
    {
        for (; node != null; node = node.Parent)
            if (node.TagName is "A" or "INPUT" or "TEXTAREA" or "SELECT" or "BUTTON" || node.Node.HasAttribute("tabindex")) return node;
        return null;
    }

    internal void ActiveChanged()
    {
        var active = Document?.ActiveElement;
        if (_field == active && active != null) return;
        HideInput();
        if (active == null || !active.Enabled || !HtmlLayout.IsEditor(active)) { Invalidate(); return; }
        if (_input == null)
        {
            _input = new TextBox { AutoSize = false, TabStop = false, Visible = false, BorderStyle = BorderStyle.FixedSingle };
            _input.TextChanged += (_, _) =>
            {
                if (!_sync && _field is { } field) field.Document.UpdateField(field, _input.Text);
            };
            _input.KeyDown += (_, e) =>
            {
                if (_field is { } field && !field.Dispatch(new("keydown", field, key: e.KeyValue))) e.SuppressKeyPress = true;
            };
            _input.KeyPress += (_, e) =>
            {
                if (_field is { } field && !field.Dispatch(new("keypress", field, key: e.KeyChar))) e.Handled = true;
            };
            _input.KeyUp += (_, e) =>
            {
                if (_field is { } field) field.Dispatch(new("keyup", field, key: e.KeyValue));
            };
            Controls.Add(_input);
        }

        _sync = true;
        try
        {
            _field = active;
            _originalValue = HtmlDocument.FieldValue(active.Node);
            _input.ReadOnly = active.Node.HasAttribute("readonly");
            _input.Multiline = active.TagName == "TEXTAREA";
            _input.PasswordChar = HtmlLayout.InputType(active.Node) == "password" ? '•' : '\0';
            _input.MaxLength = int.TryParse(active.GetAttribute("maxlength"), out int length) && length > 0 ? length : 32767;
            _input.Text = _originalValue;
            _input.Select(_input.TextLength, 0);
            EnsureLayout();
            PositionInput();
        }
        finally { _sync = false; }
        _input.BringToFront();
        _input.Focus();
    }

    private void HideInput()
    {
        if (_input == null) return;
        var active = _field;
        _field = null;
        _input.Visible = false;
        if (active != null && active.Document == Document && _originalValue != _input.Text)
            active.Dispatch(new("change", active));
        _originalValue = null;
    }

    private void PositionInput()
    {
        if (_input == null || _field == null || _layout == null) return;
        var r = Rectangle.Intersect(ElementBounds(_field), _viewport);
        _input.Bounds = r;
        _input.Visible = !r.IsEmpty;
    }

    internal void SelectDocumentText(HtmlElement? element)
    {
        _selection = element;
        if (element != null && _field == element) _input?.SelectAll();
        Invalidate();
    }

    internal void CopySelection()
    {
        if (_input?.Focused == true && _field != null && _selection != Document?.Body) { _input.Copy(); return; }
        if (_selection == null) return;
        string text = _selection.InnerText;
        Clipboard.CopyTextFromControl(text);
    }

    internal void CutSelection()
    {
        if (_field != null && _input is { ReadOnly: false }) _input.Cut();
    }

    internal void PasteSelection()
    {
        if (_field != null && _input is { ReadOnly: false }) _input.Paste();
    }

    internal void InsertText(string text)
    {
        if (_field != null && _input is { ReadOnly: false }) _input.SelectedText = text;
    }

    private bool MoveFocus(bool backwards)
    {
        if (EnsureLayout() is not { } layout || Document == null) return false;
        var order = layout.TabOrder.OrderBy(node => node.TabIndex > 0 ? node.TabIndex : int.MaxValue).ToList();
        if (order.Count == 0) return false;
        int previous = Document.ActiveElement is { } active ? order.IndexOf(active) : -1;
        int next = previous == -1 ? backwards ? order.Count - 1 : 0 : previous + (backwards ? -1 : 1);
        if ((uint)next >= (uint)order.Count) { Document.SetActive(null); return false; }
        var target = order[next];
        var r = ElementBounds(target);
        if (!_viewport.Contains(r)) target.ScrollIntoView(r.Y < 0);
        target.Focus();
        return true;
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Tab && MoveFocus((keyData & Keys.Shift) != 0)) return true;
        if ((keyData & Keys.KeyCode) == Keys.Enter && Document?.ActiveElement is { } current)
        {
            if (current.TagName == "INPUT" && HtmlLayout.IsEditor(current)) { Document.Submit(current); return true; }
            if (current.TagName is "A" or "BUTTON" or "INPUT") { current.InvokeMember("click"); return true; }
        }
        return base.ProcessDialogKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (Document?.ActiveElement is { } active && !active.Dispatch(new("keydown", active, key: e.KeyValue)))
        { e.SuppressKeyPress = true; return; }
        if (WebBrowserShortcutsEnabled)
        {
            switch (e.KeyData)
            {
                case Keys.Alt | Keys.Left:
                case Keys.Back: e.Handled = GoBack(); return;
                case Keys.Alt | Keys.Right: e.Handled = GoForward(); return;
                case Keys.Control | Keys.A: SelectDocumentText(Document?.Body); e.Handled = true; return;
                case Keys.Control | Keys.C: CopySelection(); e.Handled = true; return;
                case Keys.Control | Keys.P: ShowPrintDialog(); e.Handled = true; return;
                case Keys.Control | Keys.S: ShowSaveAsDialog(); e.Handled = true; return;
                case Keys.Control | Keys.R:
                case Keys.F5: Refresh(); e.Handled = true; return;
            }
        }
        switch (e.KeyCode)
        {
            case Keys.Escape: Stop(); break;
            case Keys.Enter:
            case Keys.Tab: e.Handled = ProcessDialogKey(e.KeyData); return;
            case Keys.Space when Document?.ActiveElement is { TagName: "INPUT" or "BUTTON" } control:
                control.InvokeMember("click");
                break;
            case Keys.Down: ScrollDocument(new(_scroll.X, _scroll.Y + Font.Height)); break;
            case Keys.Up: ScrollDocument(new(_scroll.X, _scroll.Y - Font.Height)); break;
            case Keys.Home: ScrollDocument(Point.Empty); break;
            case Keys.End: ScrollDocument(new(_scroll.X, ContentSize.Height)); break;
            case Keys.PageDown:
            case Keys.Space: ScrollDocument(new(_scroll.X, _scroll.Y + Height - Font.Height)); break;
            case Keys.PageUp: ScrollDocument(new(_scroll.X, _scroll.Y - Height + Font.Height)); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (Document?.ActiveElement is { } active && !active.Dispatch(new("keyup", active, key: e.KeyValue))) e.Handled = true;
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (Document?.ActiveElement is { } active && !active.Dispatch(new("keypress", active, key: e.KeyChar))) e.Handled = true;
    }

    private void UpdateHover(HtmlElement? next, MouseEventArgs? mouse)
    {
        if (_hover == next) return;
        var old = _hover;
        _hover = next;
        old?.Dispatch(new("mouseleave", old, mouse, from: old, to: next), false);
        if (next != null)
        {
            next.Dispatch(new("mouseover", next, mouse, from: old, to: next));
            next.Dispatch(new("mouseenter", next, mouse, from: old, to: next), false);
        }
        var link = FindAnchor(next);
        if (link != null)
        {
            _restore ??= Cursor;
            Cursor = Cursors.Hand;
            SetStatus(link.Document.ResolveLink(link.GetAttribute("href"))?.ToString());
        }
        else
        {
            if (_restore != null) { Cursor = _restore; _restore = null; }
            SetStatus(null);
        }
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = ElementAt(e.Location);
        UpdateHover(hit, e);
        hit?.Dispatch(new("mousemove", hit, e));
        if (_pressed != null && e.Button == MouseButtons.Left)
        {
            _pressed.Dispatch(new("drag", _pressed, e));
            hit?.Dispatch(new("dragover", hit, e));
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        UpdateHover(null, null);
        Document?.Fire(new("mouseleave", Document.Body));
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var hit = ElementAt(e.Location);
        if (hit == null || !hit.Enabled || !hit.Dispatch(new("mousedown", hit, e))) return;
        _pressed = hit;
        _selection = null;
        if (FocusableParent(hit) is { } target) target.Focus();
        else { Document?.SetActive(null); Focus(); }
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var hit = ElementAt(e.Location);
        var pressed = _pressed;
        _pressed = null;
        Invalidate();
        if (hit == null || !hit.Enabled || !hit.Dispatch(new("mouseup", hit, e))) return;
        if (hit != pressed)
        {
            pressed?.Dispatch(new("dragend", pressed, e));
            return;
        }
        if (e.Button == MouseButtons.Right)
        {
            var args = new HtmlElementEventArgs("contextmenu", hit, e);
            if (hit.Dispatch(args) && IsWebBrowserContextMenuEnabled && ContextMenuStrip == null && ContextMenu == null)
                ShowDefaultMenu(e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        if (hit.Dispatch(new("click", hit, e))) hit.Document.Activate(hit);
        if (e.Clicks > 1) hit.Dispatch(new("dblclick", hit, e));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int delta = e.Delta / 120;
        ScrollDocument(new Point(_scroll.X, _scroll.Y - (delta == 0 ? Math.Sign(e.Delta) : delta) * Font.Height * 3));
    }

    private Uri? DropAddress(DragEventArgs e)
    {
        if (!AllowWebBrowserDrop || e.Data == null || !AllowNavigation) return null;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
            return Uri.TryCreate(paths[0], UriKind.Absolute, out var file) ? file : null;
        return Uri.TryCreate(e.Data.GetData(DataFormats.Text) as string, UriKind.Absolute, out var url)
            && url.Scheme is "http" or "https" ? url : null;
    }

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        if (DropAddress(drgevent) != null) drgevent.Effect = drgevent.AllowedEffect & DragDropEffects.Copy;
        base.OnDragEnter(drgevent);
    }

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        if (DropAddress(drgevent) != null) drgevent.Effect = drgevent.AllowedEffect & DragDropEffects.Copy;
        base.OnDragOver(drgevent);
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        if (drgevent.Effect != DragDropEffects.None && DropAddress(drgevent) is { } address) Navigate(address);
    }
}
