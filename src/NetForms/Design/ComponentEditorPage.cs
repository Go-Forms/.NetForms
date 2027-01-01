using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms.Design;

public abstract class ComponentEditorPage : Panel
{
    public ComponentEditorPage() => Visible = false;

    [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool AutoSize { get => base.AutoSize; set => base.AutoSize = value; }

    [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? AutoSizeChanged
    {
        add => base.AutoSizeChanged += value;
        remove => base.AutoSizeChanged -= value;
    }

    protected IComponentEditorPageSite? PageSite { get; set; }
    protected IComponent? Component { get; set; }
    protected bool FirstActivate { get; set; } = true;
    protected bool LoadRequired { get; set; }
    protected int Loading { get; set; }
    public bool CommitOnDeactivate { get; set; }
    protected override CreateParams CreateParams => base.CreateParams;
    public Icon Icon { get; set; } = SystemIcons.Application;
    public virtual string Title => Text;

    public virtual void Activate()
    {
        if (LoadRequired)
        {
            EnterLoadingMode();
            try
            {
                LoadComponent();
                LoadRequired = false;
            }
            finally { ExitLoadingMode(); }
        }
        Visible = true;
        FirstActivate = false;
    }

    public virtual void Deactivate() => Visible = false;
    public virtual void ApplyChanges() => SaveComponent();
    public virtual void OnApplyComplete() => ReloadComponent();
    public virtual Control GetControl() => this;
    protected IComponent? GetSelectedComponent() => Component;
    protected bool IsFirstActivate() => FirstActivate;
    protected bool IsLoading() => Loading > 0;
    protected void EnterLoadingMode() => Loading++;
    protected void ExitLoadingMode() { if (Loading > 0) Loading--; }
    protected abstract void LoadComponent();
    protected abstract void SaveComponent();

    protected virtual void ReloadComponent()
    {
        if (!Visible) LoadRequired = true;
    }

    protected virtual void SetDirty()
    {
        if (!IsLoading()) PageSite?.SetDirty();
    }

    public virtual void SetComponent(IComponent component)
    {
        Component = component;
        LoadRequired = true;
    }

    public virtual void SetSite(IComponentEditorPageSite site)
    {
        PageSite = site;
        Parent = site.GetControl();
    }

    public virtual bool IsPageMessage(ref Message msg) => PreProcessMessage(ref msg);
    public virtual bool SupportsHelp() => false;
    public virtual void ShowHelp() { }
}
