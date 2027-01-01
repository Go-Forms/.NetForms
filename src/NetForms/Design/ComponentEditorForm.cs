using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;

namespace System.Windows.Forms.Design;

/// <summary>A component's property pages with deferred loading, validation and explicit Apply.</summary>
public class ComponentEditorForm : Form
{
    private readonly IComponent _component;
    private readonly List<PageSite> _pages = new();
    private readonly TreeView _selector = new()
    {
        ShowLines = false, ShowPlusMinus = false, ShowRootLines = false,
        FullRowSelect = true, HideSelection = false
    };
    private readonly Panel _host = new();
    private readonly ImageList _icons = new();
    private readonly Button _apply = new() { Text = SystemStrings.Get("&Apply"), Enabled = false };
    private readonly Button _cancel = new() { Text = SystemStrings.Get("Cancel"), DialogResult = DialogResult.Cancel };
    private readonly Button _help = new() { Text = SystemStrings.Get("Help"), Enabled = false };
    private int _initialPage;
    private PageSite? _active;

    public ComponentEditorForm(object component, Type[] pageTypes)
    {
        _component = component as IComponent ?? throw new ArgumentException("Expected an IComponent.", nameof(component));
        ArgumentNullException.ThrowIfNull(pageTypes);
        Text = SystemStrings.Get("Properties");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false;
        int width = 324, height = 152;
        _selector.ImageList = _icons;
        Controls.AddRange(_selector, _host);
        try
        {
            foreach (Type type in pageTypes)
            {
                if (!typeof(ComponentEditorPage).IsAssignableFrom(type)) throw new InvalidCastException(type.FullName);
                var page = (ComponentEditorPage)Activator.CreateInstance(type)!;
                var site = new PageSite(this, page);
                _pages.Add(site);
                page.SetSite(site);
                page.SetComponent(_component);
                var control = page.GetControl();
                if (control.Parent != _host) _host.Controls.Add(control);
                width = Math.Max(width, control.Width);
                height = Math.Max(height, control.Height);
                control.TabIndex = _pages.Count - 1;
                _icons.Images.Add(page.Icon ?? SystemIcons.Application);
                int image = _icons.Images.Count - 1;
                _selector.Nodes.Add(new TreeNode(page.Title, image, image) { Tag = site });
            }
        }
        catch
        {
            Dispose();
            throw;
        }

        ClientSize = new Size(width + 170, height + 72);
        _selector.SetBounds(10, 10, 140, height);
        _host.SetBounds(160, 10, width, height);
        foreach (var site in _pages) site.Page.GetControl().Bounds = _host.ClientRectangle;
        _selector.AfterSelect += OnSelChangeSelector;
        var ok = new Button { Text = SystemStrings.Get("OK") };
        var buttons = new[] { ok, _cancel, _apply, _help };
        for (int i = 0; i < buttons.Length; i++)
            buttons[i].SetBounds(ClientSize.Width - 10 - (4 - i) * 114, height + 28, 106, 32);
        Controls.AddRange(buttons);
        AcceptButton = ok;
        CancelButton = _cancel;
        ok.Click += (_, _) => { if (Apply(closing: true)) DialogResult = DialogResult.OK; };
        _apply.Click += (_, _) => Apply(closing: false);
        _help.Click += (_, _) => _active?.Page.ShowHelp();
    }

    [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool AutoSize { get => base.AutoSize; set => base.AutoSize = value; }

    [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? AutoSizeChanged
    {
        add => base.AutoSizeChanged += value;
        remove => base.AutoSizeChanged -= value;
    }

    public virtual DialogResult ShowForm() => ShowForm(null, 0);
    public virtual DialogResult ShowForm(int page) => ShowForm(null, page);
    public virtual DialogResult ShowForm(IWin32Window? owner) => ShowForm(owner, 0);
    public virtual DialogResult ShowForm(IWin32Window? owner, int page)
    {
        if (page < 0 || (page != 0 && page >= _pages.Count)) throw new ArgumentOutOfRangeException(nameof(page));
        _initialPage = page;
        return ShowDialog(owner);
    }

    protected override void OnActivated(EventArgs e)
    {
        if (_active == null && _pages.Count != 0) _selector.SelectedNode = _selector.Nodes[_initialPage];
        base.OnActivated(e);
    }

    protected virtual void OnSelChangeSelector(object? source, TreeViewEventArgs e)
    {
        if (e.Node?.Tag is not PageSite site || site == _active) return;
        if (_active != null)
        {
            if (_active.Page.CommitOnDeactivate && _active.Dirty && !Apply(closing: false))
            {
                _selector.SelectedNode = _selector.Nodes[_pages.IndexOf(_active)];
                return;
            }
            _active.Page.Deactivate();
        }
        _active = site;
        site.Page.Activate();
        _help.Enabled = site.Page.SupportsHelp();
    }

    protected override void OnHelpRequested(HelpEventArgs e)
    {
        if (_active?.Page.SupportsHelp() == true)
        {
            _active.Page.ShowHelp();
            e.Handled = true;
        }
        base.OnHelpRequested(e);
    }

    public override bool PreProcessMessage(ref Message msg) =>
        _active?.Page.IsPageMessage(ref msg) == true || base.PreProcessMessage(ref msg);

    private bool Apply(bool closing)
    {
        if (!_apply.Enabled) return true;
        var changes = _component.Site?.GetService(typeof(IComponentChangeService)) as IComponentChangeService;
        try { changes?.OnComponentChanging(_component, null); }
        catch (CheckoutException ex) when (ex == CheckoutException.Canceled) { return false; }
        foreach (var site in _pages)
        {
            if (!site.Dirty) continue;
            site.Page.ApplyChanges();
            site.Dirty = false;
        }
        changes?.OnComponentChanged(_component, null, null, null);
        _apply.Enabled = false;
        _cancel.Text = SystemStrings.Get("&Close");
        if (!closing) foreach (var site in _pages) site.Page.OnApplyComplete();
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _selector.AfterSelect -= OnSelChangeSelector;
            _icons.Dispose();
            foreach (var site in _pages) site.Page.Dispose();
            _pages.Clear();
            _active = null;
        }
        base.Dispose(disposing);
    }

    private sealed class PageSite(ComponentEditorForm owner, ComponentEditorPage page) : IComponentEditorPageSite
    {
        public ComponentEditorPage Page => page;
        public bool Dirty { get; set; }
        public Control GetControl() => owner._host;

        public void SetDirty()
        {
            Dirty = true;
            owner._cancel.Text = SystemStrings.Get("Cancel");
            owner._apply.Enabled = true;
        }
    }
}
