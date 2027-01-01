using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace System.Windows.Forms;

/// <summary>Base class for generated ActiveX wrappers. Native activation is confined to the Windows desktop.</summary>
[ToolboxItem(false)]
[DesignTimeVisible(false)]
[DefaultEvent(nameof(Enter))]
public abstract partial class AxHost : Control, ISupportInitialize, ICustomTypeDescriptor
{
    private readonly Guid _classId;
    private object? _instance;
    private IObjectSite? _server;
    private ContainerControl? _container;
    private AboutBoxDelegate? _aboutBox;
    private State? _state;
    private bool _initializing, _creating, _hasSink, _valid, _dirty, _editing;
    internal bool IsPreview { get; set; }

    protected AxHost(string clsid) : this(clsid, 0) { }

    protected AxHost(string clsid, int flags)
    {
        _classId = new Guid(clsid);
        SetStyle(ControlStyles.UserPaint, false);
    }

    protected override Size DefaultSize => new(75, 23);
    public override ISite? Site { set => base.Site = value; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ContainerControl? ContainingControl
    {
        get => _container ?? GetContainerControl() as ContainerControl;
        set
        {
            if (_container == value) return;
            _container = value;
            RefreshSite();
        }
    }

    [Browsable(false)]
    [DefaultValue(null)]
    [RefreshProperties(RefreshProperties.All)]
    public State? OcxState
    {
        get
        {
            if (_valid && _server != null && (_dirty || _state == null || _server.IsDirty))
            {
                _state = _server.Save(_state) ?? _state;
                _dirty = false;
            }
            return _state;
        }
        set
        {
            if (ReferenceEquals(value, _state)) return;
            if (value != null && _valid) _server?.Load(value);
            _state = value;
            _dirty = false;
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool EditMode => _editing;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HasAboutBox => _aboutBox != null;

    protected delegate void AboutBoxDelegate();
    protected void SetAboutBoxDelegate(AboutBoxDelegate d) => _aboutBox = d;
    public void ShowAboutBox() => _aboutBox?.Invoke();
    protected bool PropsValid() => _valid;
    public object? GetOcx() => _instance;
    public void MakeDirty() => _dirty = true;
    public bool HasPropertyPages() => _server?.HasPages == true;
    public void ShowPropertyPages() => ShowPropertyPages(ContainingControl as Control ?? this);
    public void ShowPropertyPages(Control control)
    {
        if (_server?.HasPages != true) return;
        _server.ShowPages(control.Handle);
        MakeDirty();
        TypeDescriptor.Refresh(this);
    }

    public void BeginInit() => _initializing = true;

    public void EndInit()
    {
        _initializing = false;
        if (Created) EnsureInstance();
    }

    public void InvokeEditMode()
    {
        _editing = true;
        if (_server != null) DoVerb(-4); // OLEIVERB_UIACTIVATE
    }

    public void DoVerb(int verb)
    {
        EnsureInstance();
        if (_server == null) throw new InvalidActiveXStateException(nameof(DoVerb), ActiveXInvokeKind.MethodInvoke);
        _server.DoVerb(verb);
    }

    protected virtual void AttachInterfaces() { }
    protected virtual void CreateSink() { }
    protected virtual void DetachSink() { }
    protected virtual void OnInPlaceActive() { }

    protected virtual object CreateInstanceCore(Guid clsid)
    {
#if !NETFORMS_EXTERNAL_HOST
        if (OperatingSystem.IsWindows())
        {
            var server = new OleSite(this);
            _server = server;
            return server.Create(clsid, _state?.LicenseKey);
        }
#endif
        throw new PlatformNotSupportedException("Native ActiveX controls require the Windows desktop host.");
    }

    private void EnsureInstance()
    {
        if (_instance != null || _creating || _initializing || IsPreview || DesignMode || Disposing || IsDisposed) return;
        _creating = true;
        try
        {
            _instance = CreateInstanceCore(_classId)
                ?? throw new InvalidOperationException("The ActiveX object could not be created.");
#if !NETFORMS_EXTERNAL_HOST
            if (OperatingSystem.IsWindows() && _server == null && Marshal.IsComObject(_instance))
                _server = new OleSite(this);
#endif
            _server?.Initialize(_instance, _state);
            AttachInterfaces();
            _valid = true;
            _hasSink = true;
            CreateSink();
            if (_server == null) OnInPlaceActive();
            else
            {
                ObserveParents();
                RefreshSite();
            }
        }
        catch
        {
            ReleaseInstance();
            throw;
        }
        finally { _creating = false; }
    }

    private void ReleaseInstance()
    {
        StopObservingParents();
        _valid = false;
        _editing = false;
        try
        {
            if (_hasSink)
            {
                _hasSink = false;
                DetachSink();
            }
        }
        finally
        {
            var server = _server;
            _server = null;
            var instance = _instance;
            _instance = null;
            if (server != null) server.Dispose();
            else (instance as IDisposable)?.Dispose();
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Parent = OuterWindow;
            cp.Style |= 0x46000000; // WS_CHILD | WS_CLIPSIBLINGS | WS_CLIPCHILDREN
            return cp;
        }
    }

    private IntPtr OuterWindow => TopLevelForm?.PlatformWindow?.NativeHandle ??
        _container?.TopLevelForm?.PlatformWindow?.NativeHandle ?? IntPtr.Zero;

    protected override void CreateHandle()
    {
        base.CreateHandle();
        EnsureInstance();
    }

    protected override void DestroyHandle()
    {
        try { ReleaseInstance(); }
        finally { base.DestroyHandle(); }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        EnsureInstance();
        base.OnHandleCreated(e);
    }

    protected override void OnCreateControl()
    {
        EnsureInstance();
        base.OnCreateControl();
    }

    protected override void Dispose(bool disposing)
    {
        try
        {
            if (disposing) ReleaseInstance();
        }
        finally { base.Dispose(disposing); }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0002 && !_creating) ReleaseInstance(); // WM_DESTROY, including teardown by the parent
        base.WndProc(ref m);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _editing = false;
        _server?.DeactivateUi();
        base.OnLostFocus(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _server?.Focus();
    }

    protected override bool IsInputChar(char charCode) => _valid || base.IsInputChar(charCode);
    protected override bool ProcessDialogKey(Keys keyData) => base.ProcessDialogKey(keyData);
    public override bool PreProcessMessage(ref Message msg) =>
        _server?.Translate(ref msg) == true || base.PreProcessMessage(ref msg);
    protected internal override bool ProcessMnemonic(char charCode) =>
        _server?.Mnemonic(charCode) == true || base.ProcessMnemonic(charCode);

    public new void DrawToBitmap(Bitmap bitmap, Rectangle targetBounds)
    {
        base.DrawToBitmap(bitmap, targetBounds);
        _server?.Draw(bitmap, targetBounds);
    }

    private interface IObjectSite : IDisposable
    {
        void Initialize(object instance, State? state);
        void DoVerb(int verb);
        bool IsDirty { get; }
        void Load(State state);
        State? Save(State? previous);
        void SetBounds(IntPtr parent, Rectangle bounds, Rectangle clip, bool show, bool enabled);
        void AmbientChanged(int id);
        void DeactivateUi();
        void Focus();
        bool Translate(ref Message msg);
        bool Mnemonic(char key);
        void Draw(Bitmap bitmap, Rectangle bounds);
        bool HasPages { get; }
        void ShowPages(IntPtr owner);
    }

    // Parent controls are painted into the same window. Follow all of them so a scroll,
    // a move of a panel, or moving the wrapper to another form also moves the native child.
    private List<Control>? _parents;
    private void ObserveParents()
    {
        StopObservingParents();
        if (_server == null) return;
        for (var c = Parent; c != null; c = c.Parent)
        {
            (_parents ??= []).Add(c);
            c.LocationChanged += ParentBoundsChanged;
            c.ClientSizeChanged += ParentBoundsChanged;
            c.ParentChanged += HierarchyChanged;
            c.HandleCreated += ParentBoundsChanged;
            if (c is ScrollableControl panel) panel.Scroll += ParentScrolled;
        }
    }

    private void StopObservingParents()
    {
        if (_parents == null) return;
        foreach (var c in _parents)
        {
            c.LocationChanged -= ParentBoundsChanged;
            c.ClientSizeChanged -= ParentBoundsChanged;
            c.ParentChanged -= HierarchyChanged;
            c.HandleCreated -= ParentBoundsChanged;
            if (c is ScrollableControl panel) panel.Scroll -= ParentScrolled;
        }
        _parents.Clear();
    }

    private void ParentBoundsChanged(object? sender, EventArgs e) => RefreshSite();
    private void ParentScrolled(object? sender, ScrollEventArgs e) => RefreshSite();
    private void HierarchyChanged(object? sender, EventArgs e)
    {
        if (Disposing || IsDisposed) return;
        if (IsHandleCreated && _instance == null) EnsureInstance();
        ObserveParents();
        RefreshSite();
    }

    private void RefreshSite()
    {
        if (!_valid || _server == null) return;
        var bounds = new Rectangle(PointToForm(Point.Empty), ClientSize);
        var clip = bounds;
        for (var c = Parent; c != null; c = c.Parent)
            clip.Intersect(new Rectangle(c.PointToForm(Point.Empty), c.ClientSize));
        Rectangle Physical(Rectangle r) => Rectangle.FromLTRB(LogicalToDeviceUnits(r.Left),
            LogicalToDeviceUnits(r.Top), LogicalToDeviceUnits(r.Right), LogicalToDeviceUnits(r.Bottom));
        var window = Physical(bounds);
        clip = Physical(clip);
        clip.Offset(-window.X, -window.Y);
        _server.SetBounds(OuterWindow, window, clip, Visible, Enabled);
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        HierarchyChanged(this, e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        RefreshSite();
    }

    protected override void SetVisibleCore(bool value)
    {
        if (value && IsHandleCreated) EnsureInstance();
        base.SetVisibleCore(value);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        RefreshSite();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        RefreshSite();
    }

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        base.SetBoundsCore(x, y, width, height, specified);
        RefreshSite();
    }

    protected override Rectangle GetScaledBounds(Rectangle bounds, SizeF factor, BoundsSpecified specified) =>
        base.GetScaledBounds(bounds, factor, specified);

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        _server?.AmbientChanged(-701);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _server?.AmbientChanged(-703);
    }

    protected override void OnForeColorChanged(EventArgs e)
    {
        base.OnForeColorChanged(e);
        _server?.AmbientChanged(-704);
    }
}
