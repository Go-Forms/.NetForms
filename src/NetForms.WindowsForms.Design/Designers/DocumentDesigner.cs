namespace System.Windows.Forms.Design;

/// <summary>A root designer renders the control tree in a frame without showing the form as a window.</summary>
public class DocumentDesigner : ScrollableControlDesigner, IRootDesigner, IToolboxUser
{
    private DesignerFrame? _frame;
    private BehaviorService? _behaviors;
    private ComponentTray? _tray;
    private IDesignerHost? _host;
    private ISelectionService? _selection;
    private IComponentChangeService? _changes;
    private InheritanceService? _inheritance;
    private bool _syncing;
    private const int Border = 15;

    public override SelectionRules SelectionRules => SelectionRules.Visible |
        (base.SelectionRules & (SelectionRules.RightSizeable | SelectionRules.BottomSizeable | SelectionRules.Locked));

    public override void Initialize(IComponent component)
    {
        base.Initialize(component);
        _host = GetService(typeof(IDesignerHost)) as IDesignerHost;
        _selection = GetService(typeof(ISelectionService)) as ISelectionService;
        _changes = GetService(typeof(IComponentChangeService)) as IComponentChangeService;
        _frame = new DesignerFrame(this) { AllowDrop = true, BackColor = SystemColors.AppWorkspace };
        _behaviors = new BehaviorService(_frame, Control) { Origin = new Point(Border, Border) };
        _behaviors.Synchronize += Synchronize;
        if (_host != null)
        {
            _host.AddService(typeof(BehaviorService), _behaviors);
            if (_host.GetService(typeof(IInheritanceService)) == null)
            {
                _inheritance = new InheritanceService();
                _host.AddService(typeof(IInheritanceService), _inheritance);
            }
        }
        if (_selection != null) _selection.SelectionChanged += Synchronize;
        if (_changes != null)
        {
            _changes.ComponentAdded += Added;
            _changes.ComponentRemoved += Removed;
            _changes.ComponentChanged += Changed;
        }
        _inheritance?.AddInheritedComponents(component, _host!.Container);
        Synchronize(this, EventArgs.Empty);
    }

    private void Added(object? sender, ComponentEventArgs e)
    {
        if (e.Component is Control control) control.Invalidated += Repaint;
        else if (e.Component != null && _host != null && _frame != null)
        {
            if (_tray == null)
            {
                _tray = new ComponentTray(this, _host);
                _host.AddService(typeof(ComponentTray), _tray);
                if (_host.GetService(typeof(IExtenderProviderService)) is IExtenderProviderService providers)
                    providers.AddExtenderProvider(_tray);
                _frame.Controls.Add(_tray);
            }
            _tray.AddComponent(e.Component);
        }
        _behaviors?.SyncSelection();
    }
    private void Removed(object? sender, ComponentEventArgs e)
    {
        if (e.Component is Control control) control.Invalidated -= Repaint;
        else if (e.Component != null) _tray?.RemoveComponent(e.Component);
        _behaviors?.SyncSelection();
    }

    private void Changed(object? sender, ComponentChangedEventArgs e) => _behaviors?.SyncSelection();
    private void Repaint(object? sender, InvalidateEventArgs e) => _frame?.Invalidate();
    private void Synchronize(object? sender, EventArgs e)
    {
        if (_syncing || _behaviors == null || _frame == null) return;
        _syncing = true;
        try
        {
            int trayHeight = _tray is { ComponentCount: > 0 } ? 96 : 0;
            _frame.Size = new Size(Control.Width + Border * 2, Control.Height + Border * 2 + trayHeight);
            if (_tray != null)
            {
                _tray.Visible = trayHeight > 0;
                _tray.Bounds = new Rectangle(0, _frame.Height - trayHeight, _frame.Width, trayHeight);
            }
            var bodies = _behaviors.Bodies.Glyphs;
            var selection = _behaviors.Selection.Glyphs;
            bodies.Clear();
            selection.Clear();
            Visit(Control);
            _frame.Invalidate();

            void Visit(Control control)
            {
                foreach (Control child in control.Controls) Visit(child);
                if (_host?.GetDesigner(control) is not ControlDesigner designer) return;
                var kind = _selection?.PrimarySelection == control ? GlyphSelectionType.SelectedPrimary :
                    _selection?.GetComponentSelected(control) == true ? GlyphSelectionType.Selected : GlyphSelectionType.NotSelected;
                bodies.Add(designer.BodyGlyph(kind));
                selection.AddRange(designer.GetGlyphs(kind));
            }
        }
        finally { _syncing = false; }
    }

    public override GlyphCollection GetGlyphs(GlyphSelectionType selectionType) => base.GetGlyphs(selectionType);
    protected override void OnCreateHandle()
    {
        base.OnCreateHandle();
        _behaviors?.SyncSelection();
    }

    protected override void OnContextMenu(int x, int y) =>
        (GetService(typeof(IMenuCommandService)) as IMenuCommandService)?.ShowContextMenu(MenuCommands.ContainerMenu, x, y);

    protected override void PreFilterProperties(IDictionary properties)
    {
        base.PreFilterProperties(properties);
        foreach (var name in new[] { "Location", "Visible", "Dock", "Anchor", "TabIndex", "TabStop" })
            if (properties[name] is PropertyDescriptor property)
                properties[name] = TypeDescriptor.CreateProperty(property.ComponentType, property, BrowsableAttribute.No);
    }

    protected virtual bool GetToolSupported(ToolboxItem tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        var type = tool.GetType(_host);
        return type != null && typeof(IComponent).IsAssignableFrom(type) && !typeof(Form).IsAssignableFrom(type) && !type.IsAbstract;
    }

    protected virtual void ToolPicked(ToolboxItem tool)
    {
        if (!GetToolSupported(tool)) return;
        var target = _selection?.PrimarySelection as Control;
        while (target != null && _host?.GetDesigner(target) is not ParentControlDesigner) target = target.Parent;
        var parent = target != null ? _host?.GetDesigner(target) as ParentControlDesigner : null;
        InvokeCreateTool(parent ?? this, tool);
        (GetService(typeof(IToolboxService)) as IToolboxService)?.SelectedToolboxItemUsed();
    }

    bool IToolboxUser.GetToolSupported(ToolboxItem tool) => GetToolSupported(tool);
    void IToolboxUser.ToolPicked(ToolboxItem tool) => ToolPicked(tool);
#pragma warning disable CS0618 // The legacy designer contract still advertises both view identifiers.
    ViewTechnology[] IRootDesigner.SupportedTechnologies => [ViewTechnology.Default, ViewTechnology.WindowsForms];
    object IRootDesigner.GetView(ViewTechnology technology) =>
        technology is ViewTechnology.Default or ViewTechnology.WindowsForms ?
            _frame ?? throw new InvalidOperationException("The designer has no view.") :
            throw new ArgumentException("Unsupported view technology.", nameof(technology));
#pragma warning restore CS0618

    private sealed class DesignerFrame(DocumentDesigner designer) : Control
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var service = designer._behaviors;
            if (service == null) return;
            var g = e.Graphics;
            var root = designer.Control;
            var state = g.Save();
            try
            {
                g.TranslateTransform(Border, Border);
                root.PaintTree(g, new Rectangle(Point.Empty, root.Size));
            }
            finally { g.Restore(state); }
            foreach (ComponentGlyph glyph in service.Bodies.Glyphs.OfType<ComponentGlyph>().Reverse())
            {
                if (glyph.RelatedComponent is not Control c || designer._host?.GetDesigner(c) is not ControlDesigner cd) continue;
                var bounds = glyph.Bounds;
                state = g.Save();
                try
                {
                    g.IntersectClip(bounds);
                    g.TranslateTransform(bounds.Left, bounds.Top);
                    using var paint = new PaintEventArgs(g, c.ClientRectangle);
                    cd.PaintAdornments(paint);
                }
                finally { g.Restore(state); }
            }
            service.Paint(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) designer._behaviors?.CancelInput();
            else if (e.KeyCode == Keys.Enter && designer._selection?.PrimarySelection is IComponent selected)
                designer._host?.GetDesigner(selected)?.DoDefaultAction();
            else { base.OnKeyDown(e); return; }
            e.Handled = true;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_selection != null) _selection.SelectionChanged -= Synchronize;
            if (_changes != null)
            {
                _changes.ComponentAdded -= Added;
                _changes.ComponentRemoved -= Removed;
                _changes.ComponentChanged -= Changed;
            }
            if (_host != null)
            {
                foreach (var control in _host.Container.Components.OfType<Control>()) control.Invalidated -= Repaint;
                if (_host.GetService(typeof(BehaviorService)) == _behaviors) _host.RemoveService(typeof(BehaviorService));
                if (_inheritance != null) _host.RemoveService(typeof(IInheritanceService));
                if (_tray != null)
                {
                    if (_host.GetService(typeof(IExtenderProviderService)) is IExtenderProviderService providers)
                        providers.RemoveExtenderProvider(_tray);
                    _host.RemoveService(typeof(ComponentTray));
                    _tray = null;
                }
            }
            _inheritance?.Dispose();
            _behaviors?.Dispose();
            _frame?.Dispose();
            _frame = null;
            _behaviors = null;
            _inheritance = null;
            _host = null;
        }
        base.Dispose(disposing);
    }
}
