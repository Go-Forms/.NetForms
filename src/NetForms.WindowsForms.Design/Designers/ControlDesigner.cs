namespace System.Windows.Forms.Design;

[Flags]
public enum SelectionRules
{
    None = 0, TopSizeable = 1, BottomSizeable = 2, LeftSizeable = 4, RightSizeable = 8,
    AllSizeable = 15, Moveable = 0x10000000, Visible = 0x40000000, Locked = int.MinValue
}

public partial class ControlDesigner : ComponentDesigner
{
    protected AccessibleObject? accessibilityObj;
    protected static readonly Point InvalidPoint = new(int.MinValue, int.MinValue);
    private readonly Dictionary<Control, Target> _targets = new();
    private readonly List<ControlDesigner> _internal = new();
    private bool _designDrop;
    private bool _originalFormVisibility;
    private bool _locked;
    private INestedContainer? _nested;
    private DesignerInput? _input;

    internal Behavior.Behavior InputBehavior => _input ??= new DesignerInput(this, SelectionRules.None);
    internal bool PassThrough(Point point) => GetHitTest(BehaviorService?.AdornerWindowPointToScreen(point) ?? point);
    protected BehaviorService? BehaviorService => GetService(typeof(BehaviorService)) as BehaviorService;
    private ISelectionService? Selection => GetService(typeof(ISelectionService)) as ISelectionService;
    private IDesignerHost? Host => GetService(typeof(IDesignerHost)) as IDesignerHost;
    public virtual Control Control => (Control)Component;
    public virtual AccessibleObject AccessibilityObject => accessibilityObj ??= new ControlDesignerAccessibleObject(this, Control);
    public bool AutoResizeHandles { get; set; } = true;
    public override ICollection AssociatedComponents => Control.Controls.Cast<Control>()
        .Where(c => c.Site?.Container != null && c.Site.Container == Control.Site?.Container).ToArray();
    protected override IComponent? ParentComponent => Control.Parent ?? base.ParentComponent;
    protected override InheritanceAttribute InheritanceAttribute => base.InheritanceAttribute;
    protected virtual bool EnableDragRect => false;
    public virtual bool ParticipatesWithSnapLines => true;
    public virtual int NumberOfInternalControlDesigners() => _internal.Count;
    public virtual ControlDesigner? InternalControlDesigner(int internalControlIndex) =>
        (uint)internalControlIndex < (uint)_internal.Count ? _internal[internalControlIndex] : null;

    public virtual SelectionRules SelectionRules
    {
        get
        {
            if (_locked || InheritanceAttribute.InheritanceLevel == InheritanceLevel.InheritedReadOnly)
                return SelectionRules.Visible | SelectionRules.Locked;
            SelectionRules rules = Control.Dock switch
            {
                DockStyle.Fill => SelectionRules.None,
                DockStyle.Left => SelectionRules.RightSizeable,
                DockStyle.Right => SelectionRules.LeftSizeable,
                DockStyle.Top => SelectionRules.BottomSizeable,
                DockStyle.Bottom => SelectionRules.TopSizeable,
                _ => SelectionRules.Moveable | SelectionRules.AllSizeable
            };
            if (Control.AutoSize && (Control is Label or CheckBox or RadioButton ||
                TypeDescriptor.GetProperties(Control.GetType())["AutoSizeMode"]?.GetValue(Control) is AutoSizeMode.GrowAndShrink))
                rules &= ~SelectionRules.AllSizeable;
            else if (Control is TextBoxBase { Multiline: false } or ComboBox { DropDownStyle: not ComboBoxStyle.Simple } or UpDownBase)
                rules &= ~(SelectionRules.TopSizeable | SelectionRules.BottomSizeable);
            return rules | SelectionRules.Visible;
        }
    }

    public virtual IList SnapLines
    {
        get
        {
            int width = Control.Width, height = Control.Height;
            var margin = Control.Margin;
            var lines = new ArrayList
            {
                new SnapLine(SnapLineType.Top, 0), new SnapLine(SnapLineType.Bottom, height - 1),
                new SnapLine(SnapLineType.Left, 0), new SnapLine(SnapLineType.Right, width - 1),
                new SnapLine(SnapLineType.Horizontal, -margin.Top, "Margin.Top", SnapLinePriority.Always),
                new SnapLine(SnapLineType.Horizontal, height + margin.Bottom, "Margin.Bottom", SnapLinePriority.Always),
                new SnapLine(SnapLineType.Vertical, -margin.Left, "Margin.Left", SnapLinePriority.Always),
                new SnapLine(SnapLineType.Vertical, width + margin.Right, "Margin.Right", SnapLinePriority.Always)
            };
            if (Control is ButtonBase or TextBoxBase or Label or ComboBox or UpDownBase)
            {
                int top = Control is Label ? Control.Padding.Top : Math.Max(0, (Control.ClientSize.Height - Control.Font.Height) / 2);
                var font = Control.Font;
                int ascent = font.FontFamily.GetCellAscent(font.Style);
                int line = font.FontFamily.GetLineSpacing(font.Style);
                int baseline = top + (int)Math.Round((double)font.Height * ascent / Math.Max(1, line));
                lines.Add(new SnapLine(SnapLineType.Baseline, baseline, SnapLinePriority.Medium));
            }
            return lines;
        }
    }

    public virtual bool CanBeParentedTo(IDesigner parentDesigner) =>
        parentDesigner is ParentControlDesigner parent && parent.CanParent(Control);

    public override void Initialize(IComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        if (component is not Control control) throw new ArgumentException("Expected a control.", nameof(component));
        base.Initialize(component);
        ShadowProperties[nameof(Control.Visible)] = control is Form || control.VisibleOwn;
        ShadowProperties[nameof(Control.Enabled)] = control.EnabledOwn;
        ShadowProperties[nameof(Control.AllowDrop)] = control.AllowDrop;
        // A visible design parent must not create or show a native top-level window.
        _originalFormVisibility = control.VisibleOwn;
        control.VisibleOwn = true;
        control.Enabled = true;
        control.AllowDrop = true;
        Attach(control);
        control.HandleCreated += HandleCreated;
        control.MouseEnter += MouseEntered;
        control.MouseLeave += MouseLeft;
        control.MouseHover += MouseHovered;
        control.LocationChanged += BoundsChanged;
        control.SizeChanged += BoundsChanged;
        control.ParentChanged += BoundsChanged;
        if (control.IsHandleCreated) OnCreateHandle();
    }

    public override void InitializeExistingComponent(IDictionary? defaultValues)
    {
        base.InitializeExistingComponent(defaultValues);
        HookChildControls(Control);
    }

    public override void InitializeNewComponent(IDictionary? defaultValues)
    {
        base.InitializeNewComponent(defaultValues);
        if (defaultValues?["Parent"] is Control parent && Control != parent && Control.Parent != parent)
            parent.Controls.Add(Control);
        if (defaultValues?["Size"] is Size size && !size.IsEmpty) Control.Size = size;
    }

    public override void OnSetComponentDefaults()
    {
        if (Control is TextBoxBase or ListControl or Panel or ScrollBar or UpDownBase or TreeView or ListView or DataGridView) return;
        base.OnSetComponentDefaults();
    }

    protected bool EnableDesignMode(Control child, string name)
    {
        ArgumentNullException.ThrowIfNull(child);
        ArgumentNullException.ThrowIfNull(name);
        if (child.Site != null || child == Control || GetService(typeof(DesignSurface)) is not DesignSurface surface) return false;
        _nested ??= surface.CreateNestedContainer(Control);
        _nested.Add(child, name);
        if (surface.CreateDesigner(child, false) is ControlDesigner designer)
        {
            designer.Initialize(child);
            _internal.Add(designer);
        }
        return true;
    }

    protected void EnableDragDrop(bool value)
    {
        if (_designDrop == value) return;
        _designDrop = value;
        Control.AllowDrop = value;
        if (value)
        {
            Control.DragEnter += DragEntered;
            Control.DragOver += Dragged;
            Control.DragLeave += DragLeft;
            Control.DragDrop += Dropped;
            Control.GiveFeedback += Feedback;
        }
        else
        {
            Control.DragEnter -= DragEntered;
            Control.DragOver -= Dragged;
            Control.DragLeave -= DragLeft;
            Control.DragDrop -= Dropped;
            Control.GiveFeedback -= Feedback;
        }
    }

    protected override void PreFilterProperties(IDictionary properties)
    {
        base.PreFilterProperties(properties);
        foreach (var name in new[] { nameof(Control.Visible), nameof(Control.Enabled), nameof(Control.AllowDrop), nameof(Control.Name) })
            if (properties[name] is PropertyDescriptor property)
                properties[name] = new DesignProperty(this, property);
        properties["Locked"] = new DesignProperty(this);
    }

    private sealed class DesignProperty : PropertyDescriptor
    {
        private readonly ControlDesigner _owner;
        private readonly PropertyDescriptor? _original;
        internal DesignProperty(ControlDesigner owner, PropertyDescriptor original) : base(original)
        {
            _owner = owner;
            _original = original;
        }
        internal DesignProperty(ControlDesigner owner) : base("Locked",
            [new DefaultValueAttribute(false), DesignOnlyAttribute.Yes, CategoryAttribute.Design]) => _owner = owner;
        public override Type ComponentType => typeof(ControlDesigner);
        public override Type PropertyType => _original?.PropertyType ?? typeof(bool);
        public override bool IsReadOnly => false;
        public override object? GetValue(object? component) => Name switch
        {
            "Locked" => _owner._locked,
            nameof(Control.Name) => _owner.Control.Site?.Name ?? _owner.Control.Name,
            _ => _owner.ShadowProperties[Name]
        };
        public override void SetValue(object? component, object? value)
        {
            object? previous = GetValue(component);
            if (Equals(previous, value)) return;
            _owner.RaiseComponentChanging(this);
            if (Name == "Locked") _owner._locked = (bool)value!;
            else if (Name == nameof(Control.Name))
            {
                if (_owner.Control.Site is { } site) site.Name = (string?)value;
                else _owner.Control.Name = (string?)value ?? string.Empty;
            }
            else _owner.ShadowProperties[Name] = value;
            _owner.RaiseComponentChanged(this, previous, value);
            OnValueChanged(component, EventArgs.Empty);
            _owner.BehaviorService?.SyncSelection();
        }
        private object? Default => (Attributes[typeof(DefaultValueAttribute)] as DefaultValueAttribute)?.Value;
        public override bool CanResetValue(object component) => Name != nameof(Control.Name) && ShouldSerializeValue(component);
        public override void ResetValue(object component) { if (CanResetValue(component)) SetValue(component, Default); }
        public override bool ShouldSerializeValue(object component) => !Equals(Default, GetValue(component));
    }

    protected void BaseWndProc(ref Message m)
    {
        if (_targets.TryGetValue(Control, out var target)) target.Original.OnMessage(ref m);
    }
    protected void DefWndProc(ref Message m) => BaseWndProc(ref m);
    protected virtual void WndProc(ref Message m)
    {
        if (m.Msg == 0x20) OnSetCursor();
        if (m.Msg == 0x7B)
        {
            int value = unchecked((int)m.LParam);
            OnContextMenu((short)value, (short)(value >> 16));
            return;
        }
        BaseWndProc(ref m);
    }

    protected void HookChildControls(Control firstChild)
    {
        ArgumentNullException.ThrowIfNull(firstChild);
        if (firstChild != Control && firstChild.Site == null) Attach(firstChild);
        foreach (Control child in firstChild.Controls)
            if (child.Site == null) HookChildControls(child);
    }

    protected void UnhookChildControls(Control firstChild)
    {
        ArgumentNullException.ThrowIfNull(firstChild);
        foreach (Control child in firstChild.Controls) UnhookChildControls(child);
        if (firstChild != Control) Detach(firstChild);
    }

    private void Attach(Control control)
    {
        if (_targets.ContainsKey(control)) return;
        var target = new Target(this, control, control.WindowTarget);
        _targets.Add(control, target);
        control.WindowTarget = target;
    }

    private void Detach(Control control)
    {
        if (_targets.Remove(control, out var target) && control.WindowTarget == target) control.WindowTarget = target.Original;
    }

    private sealed class Target(ControlDesigner designer, Control control, IWindowTarget original) : IWindowTarget
    {
        public IWindowTarget Original { get; } = original;
        public void OnHandleChange(IntPtr newHandle) => Original.OnHandleChange(newHandle);
        public void OnMessage(ref Message m)
        {
            if (control == designer.Control || m.Msg is 0x20 or 0x7B) designer.WndProc(ref m);
            else Original.OnMessage(ref m);
        }
    }

    private void HandleCreated(object? sender, EventArgs e) => OnCreateHandle();
    private void MouseEntered(object? sender, EventArgs e) => OnMouseEnter();
    private void MouseLeft(object? sender, EventArgs e) => OnMouseLeave();
    private void MouseHovered(object? sender, EventArgs e) => OnMouseHover();
    private void BoundsChanged(object? sender, EventArgs e) => BehaviorService?.SyncSelection();
    private void DragEntered(object? sender, DragEventArgs e) => OnDragEnter(e);
    private void Dragged(object? sender, DragEventArgs e) => OnDragOver(e);
    private void DragLeft(object? sender, EventArgs e) => OnDragLeave(e);
    private void Dropped(object? sender, DragEventArgs e) { OnDragDrop(e); OnDragComplete(e); }
    private void Feedback(object? sender, GiveFeedbackEventArgs e) => OnGiveFeedback(e);

    protected void DisplayError(Exception e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (GetService(typeof(IUIService)) is IUIService service) service.ShowError(e);
        else System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
    }

    protected virtual void OnCreateHandle() => HookChildControls(Control);
    protected virtual void OnSetCursor() => Cursor.Current = (SelectionRules & SelectionRules.Moveable) != 0 ? Cursors.SizeAll : Cursors.Default;
    protected virtual void OnContextMenu(int x, int y) =>
        (GetService(typeof(IMenuCommandService)) as IMenuCommandService)?.ShowContextMenu(MenuCommands.SelectionMenu, x, y);
    protected virtual bool GetHitTest(Point point) => false;
    protected virtual void OnDragEnter(DragEventArgs de) { }
    protected virtual void OnDragComplete(DragEventArgs de) { }
    protected virtual void OnDragDrop(DragEventArgs de) { }
    protected virtual void OnDragLeave(EventArgs e) { }
    protected virtual void OnDragOver(DragEventArgs de) { }
    protected virtual void OnGiveFeedback(GiveFeedbackEventArgs e) { }
    protected virtual void OnMouseEnter() { }
    protected virtual void OnMouseHover() { }
    protected virtual void OnMouseLeave() { }
    protected virtual void OnPaintAdornments(PaintEventArgs pe) { }
    internal void PaintAdornments(PaintEventArgs pe) => OnPaintAdornments(pe);

    protected override void Dispose(bool disposing)
    {
        if (disposing && _targets.Count != 0)
        {
            if (_designDrop) EnableDragDrop(false);
            Control.HandleCreated -= HandleCreated;
            Control.MouseEnter -= MouseEntered;
            Control.MouseLeave -= MouseLeft;
            Control.MouseHover -= MouseHovered;
            Control.LocationChanged -= BoundsChanged;
            Control.SizeChanged -= BoundsChanged;
            Control.ParentChanged -= BoundsChanged;
            foreach (var target in _targets.Keys.ToArray()) Detach(target);
            foreach (var designer in _internal) designer.Dispose();
            _internal.Clear();
            _nested?.Dispose();
            _nested = null;
            if (!Control.IsDisposed)
            {
                Control.AllowDrop = ShadowProperties[nameof(Control.AllowDrop)] is true;
                Control.Enabled = ShadowProperties[nameof(Control.Enabled)] is true;
                Control.VisibleOwn = Control is Form ? _originalFormVisibility : ShadowProperties[nameof(Control.Visible)] is true;
            }
        }
        base.Dispose(disposing);
    }
}
