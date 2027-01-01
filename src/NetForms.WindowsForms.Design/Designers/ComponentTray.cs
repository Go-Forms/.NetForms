namespace System.Windows.Forms.Design;

[ProvideProperty("TrayLocation", typeof(IComponent))]
[ProvideProperty("Location", typeof(IComponent))]
public class ComponentTray : ScrollableControl, IExtenderProvider
{
    private sealed class Entry(IComponent component, Bitmap icon)
    {
        internal readonly IComponent Component = component;
        internal readonly Bitmap Icon = icon;
        internal Rectangle Bounds;
        internal string Text => Component.Site?.Name ?? Component.GetType().Name;
    }

    private readonly List<Entry> _entries = new();
    private readonly IDesigner _mainDesigner;
    private readonly IServiceProvider? _provider;
    private readonly ISelectionService? _selection;
    private bool _large;
    private bool _auto;
    private bool _arranging;
    private Entry? _drag;
    private Point _start;
    private Point _original;
    private ToolboxItem? _tool;

    public ComponentTray(IDesigner mainDesigner, IServiceProvider? serviceProvider)
    {
        _mainDesigner = mainDesigner ?? throw new ArgumentNullException(nameof(mainDesigner));
        _provider = serviceProvider;
        _selection = GetService(typeof(ISelectionService)) as ISelectionService;
        if (_selection != null) _selection.SelectionChanged += RefreshSelection;
        if (GetService(typeof(IComponentChangeService)) is IComponentChangeService changes)
            changes.ComponentRename += Rename;
        AutoScroll = true;
        AllowDrop = true;
        BackColor = SystemColors.Control;
    }

    private void RefreshSelection(object? sender, EventArgs e) => Invalidate();
    private void Rename(object? sender, ComponentRenameEventArgs e)
    {
        if (e.Component is IComponent component && IsTrayComponent(component)) PerformLayout();
    }

    [DefaultValue(false)]
    public bool AutoArrange
    {
        get => _auto;
        set { if (_auto != value) { _auto = value; PerformLayout(); } }
    }

    [DefaultValue(false)]
    public bool ShowLargeIcons
    {
        get => _large;
        set { if (_large != value) { _large = value; PerformLayout(); } }
    }

    [Browsable(false)] public int ComponentCount => _entries.Count;
    bool IExtenderProvider.CanExtend(object extendee) => extendee is IComponent component && IsTrayComponent(component);
    protected override object? GetService(Type serviceType) => _provider?.GetService(serviceType) ?? base.GetService(serviceType);
    protected virtual bool CanDisplayComponent(IComponent component) => component != _mainDesigner.Component &&
        TypeDescriptor.GetAttributes(component)[typeof(DesignTimeVisibleAttribute)] is not DesignTimeVisibleAttribute { Visible: false };

    private Entry? Find(IComponent component) => _entries.Find(e => ReferenceEquals(e.Component, component));
    public bool IsTrayComponent(IComponent comp) => Find(comp) != null;

    public virtual void AddComponent(IComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        if (!CanDisplayComponent(component)) return;
        if (IsTrayComponent(component)) throw new InvalidOperationException("The component is already in the tray.");
        var item = new ToolboxItem(component.GetType());
        var entry = new Entry(component, item.OriginalBitmap ?? item.Bitmap ?? new Bitmap(16, 16));
        _entries.Add(entry);
        PerformLayout();
        Invalidate();
    }

    public virtual void RemoveComponent(IComponent component)
    {
        if (Find(component) is not { } entry) return;
        if (_drag == entry) _drag = null;
        _entries.Remove(entry);
        entry.Icon.Dispose();
        PerformLayout();
        Invalidate();
    }

    public IComponent? GetNextComponent(IComponent? component, bool forward)
    {
        if (_entries.Count == 0) return null;
        int index = _entries.FindIndex(e => ReferenceEquals(e.Component, component));
        if (index < 0) return _entries[0].Component;
        return _entries[(index + (forward ? 1 : _entries.Count - 1)) % _entries.Count].Component;
    }

    [DesignOnly(true), Browsable(false)]
    public Point GetTrayLocation(IComponent receiver) => Find(receiver)?.Bounds.Location ?? Point.Empty;
    public void SetTrayLocation(IComponent receiver, Point location)
    {
        if (Find(receiver) is not { } entry) return;
        entry.Bounds.Location = location;
        PerformLayout();
        Invalidate();
    }

    [DesignOnly(true), Browsable(false)]
    public Point GetLocation(IComponent receiver) => receiver is Control c ? c.Location : GetTrayLocation(receiver);
    public void SetLocation(IComponent receiver, Point location)
    {
        if (receiver is Control c) c.Location = location;
        else SetTrayLocation(receiver, location);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (_arranging) return;
        _arranging = true;
        try
        {
            int x = 17, y = 17, rowHeight = _large ? 62 : 39, right = 0, bottom = 0;
            foreach (var entry in _entries)
            {
                int width = Math.Max(48, TextRenderer.MeasureText(entry.Text, Font).Width + (_large ? 8 : 32));
                if (x != 17 && x + width > ClientSize.Width - 17) { x = 17; y += rowHeight; }
                var position = _auto || entry.Bounds.IsEmpty ? new Point(x, y) : entry.Bounds.Location;
                entry.Bounds = new Rectangle(position.X, position.Y, width, rowHeight - 8);
                right = Math.Max(right, entry.Bounds.Right + 8);
                bottom = Math.Max(bottom, entry.Bounds.Bottom + 8);
                x = entry.Bounds.Right + 12;
                y = entry.Bounds.Top;
            }
            AutoScrollMinSize = new Size(right, bottom);
            base.OnLayout(levent);
            Invalidate();
        }
        finally { _arranging = false; }
    }

    protected override void OnPaint(PaintEventArgs pe)
    {
        base.OnPaint(pe);
        var graphics = pe.Graphics;
        foreach (var entry in _entries)
        {
            var bounds = entry.Bounds;
            bounds.Offset(AutoScrollPosition);
            if (!bounds.IntersectsWith(pe.ClipRectangle)) continue;
            bool selected = _selection?.GetComponentSelected(entry.Component) == true;
            if (selected) graphics.FillRectangle(SystemBrushes.Highlight, bounds);
            var icon = _large ? new Rectangle(bounds.Left + (bounds.Width - 32) / 2, bounds.Top + 1, 32, 32) :
                new Rectangle(bounds.Left + 4, bounds.Top + (bounds.Height - 16) / 2, 16, 16);
            graphics.DrawImage(entry.Icon, icon);
            var text = _large ? Rectangle.FromLTRB(bounds.Left, icon.Bottom, bounds.Right, bounds.Bottom) :
                Rectangle.FromLTRB(icon.Right + 4, bounds.Top, bounds.Right, bounds.Bottom);
            TextRenderer.DrawText(graphics, entry.Text, Font, text, selected ? SystemColors.HighlightText : ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (_selection?.PrimarySelection == entry.Component) ControlPaint.DrawFocusRectangle(graphics, bounds);
        }
    }

    private Entry? Hit(Point point) => _entries.FindLast(e => e.Bounds.Contains(Point.Subtract(point, (Size)AutoScrollPosition)));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var entry = Hit(e.Location);
        _selection?.SetSelectedComponents(new[] { entry?.Component ?? _mainDesigner.Component },
            ModifierKeys.HasFlag(Keys.Control) ? SelectionTypes.Toggle : SelectionTypes.Replace);
        if (e.Button == MouseButtons.Left && entry != null && !AutoArrange)
        {
            _drag = entry;
            _original = entry.Bounds.Location;
            _start = e.Location;
        }
        if (e.Button == MouseButtons.Right && GetService(typeof(IMenuCommandService)) is IMenuCommandService menu)
        {
            var point = PointToScreen(e.Location);
            menu.ShowContextMenu(entry == null ? MenuCommands.ComponentTrayMenu : MenuCommands.TraySelectionMenu, point.X, point.Y);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag == null) return;
        _drag.Bounds.Location = new Point(Math.Max(0, _original.X + e.X - _start.X), Math.Max(0, _original.Y + e.Y - _start.Y));
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_drag is not { } entry) return;
        _drag = null;
        var location = entry.Bounds.Location;
        if (location == _original) return;
        entry.Bounds.Location = _original;
        var property = TypeDescriptor.GetProperties(entry.Component)["TrayLocation"];
        if (property != null) property.SetValue(entry.Component, location);
        else SetTrayLocation(entry.Component, location);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (Hit(e.Location) is { } entry && GetService(typeof(IDesignerHost)) is IDesignerHost host)
            host.GetDesigner(entry.Component)?.DoDefaultAction();
    }

    protected virtual void OnLostCapture()
    {
        if (_drag != null) _drag.Bounds.Location = _original;
        _drag = null;
        Invalidate();
    }

    protected virtual void OnSetCursor() => Cursor.Current = _drag != null ? Cursors.SizeAll : Cursors.Default;

    protected virtual bool CanCreateComponentFromTool(ToolboxItem tool)
    {
        var type = tool.GetType(GetService(typeof(IDesignerHost)) as IDesignerHost);
        return type != null && typeof(IComponent).IsAssignableFrom(type) && !typeof(Control).IsAssignableFrom(type);
    }

    public void CreateComponentFromTool(ToolboxItem tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        if (!CanCreateComponentFromTool(tool)) return;
        var host = GetService(typeof(IDesignerHost)) as IDesignerHost;
        using var transaction = host?.CreateTransaction("Add " + tool.DisplayName);
        var components = tool.CreateComponents(host);
        foreach (var component in components)
            if (!IsTrayComponent(component)) AddComponent(component);
        _selection?.SetSelectedComponents(components);
        transaction?.Commit();
    }

    protected override void OnDragEnter(DragEventArgs de)
    {
        base.OnDragEnter(de);
        _tool = de.Data?.GetData(typeof(ToolboxItem)) as ToolboxItem;
        if (_tool == null && de.Data != null && GetService(typeof(IToolboxService)) is IToolboxService toolbox)
            _tool = toolbox.DeserializeToolboxItem(de.Data);
        de.Effect = _tool != null && CanCreateComponentFromTool(_tool) ? de.AllowedEffect & DragDropEffects.Copy : DragDropEffects.None;
    }
    protected override void OnDragOver(DragEventArgs de)
    {
        base.OnDragOver(de);
        de.Effect = _tool != null && CanCreateComponentFromTool(_tool) ? de.AllowedEffect & DragDropEffects.Copy : DragDropEffects.None;
    }
    protected override void OnDragLeave(EventArgs e) { _tool = null; base.OnDragLeave(e); }
    protected override void OnDragDrop(DragEventArgs de)
    {
        base.OnDragDrop(de);
        if (_tool != null) CreateComponentFromTool(_tool);
        _tool = null;
    }
    protected override void OnGiveFeedback(GiveFeedbackEventArgs gfevent)
    {
        base.OnGiveFeedback(gfevent);
        if (gfevent.UseDefaultCursors) OnSetCursor();
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x20) OnSetCursor();
        if (m.Msg == 0x215) OnLostCapture();
        base.WndProc(ref m);
    }
    protected void DisplayError(Exception e)
    {
        if (GetService(typeof(IUIService)) is IUIService service) service.ShowError(e);
        else System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_selection != null) _selection.SelectionChanged -= RefreshSelection;
            if (GetService(typeof(IComponentChangeService)) is IComponentChangeService changes)
                changes.ComponentRename -= Rename;
            foreach (var entry in _entries) entry.Icon.Dispose();
            _entries.Clear();
        }
        base.Dispose(disposing);
    }
}
