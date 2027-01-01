using System;
using System.ComponentModel;

namespace System.Windows.Forms;

public partial class Control
{
    private ContextMenu? _contextMenu;

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual ContextMenu? ContextMenu
    {
        get => _contextMenu;
        set
        {
            if (_contextMenu == value) return;
            if (_contextMenu != null) _contextMenu.Disposed -= ContextMenuDisposed;
            _contextMenu = value;
            if (value != null) value.Disposed += ContextMenuDisposed;
            OnContextMenuChanged(EventArgs.Empty);
        }
    }

    private void ContextMenuDisposed(object? sender, EventArgs e) => ContextMenu = null;

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public event EventHandler? ContextMenuChanged;

    protected virtual void OnContextMenuChanged(EventArgs e) => ContextMenuChanged?.Invoke(this, e);
}

public partial class Form
{
    private MainMenu? _menu;
    private MainMenu? _mergedMenu;
    private MenuStrip? _menuBar;

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MainMenu? Menu
    {
        get => _menu;
        set
        {
            if (value == _menu) return;
            if (_menu != null)
            {
                _menu.Changed -= MainMenuChanged;
                _menu.OwnerForm = null;
            }
            if (value?.OwnerForm is { } previous && previous != this) previous.Menu = null;
            _menu = value;
            if (value != null)
            {
                value.OwnerForm = this;
                value.Changed += MainMenuChanged;
            }
            MainMenuChanged(this, EventArgs.Empty);
        }
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MainMenu? MergedMenu => IsMdiChild ? MdiParent?._mergedMenu : _mergedMenu;

    private void MainMenuChanged(object? sender, EventArgs e)
    {
        if (IsMdiChild && MdiParent?.ActiveMdiChild == this) MdiParent.UpdateMenuBar();
        UpdateMenuBar();
    }

    internal void UpdateMenuBar()
    {
        if (IsDisposed || Disposing) return;
        _mergedMenu?.Dispose();
        _mergedMenu = null;
        if (_activeMdiChild?.Menu is { } childMenu)
        {
            _mergedMenu = _menu?.CloneMenu() ?? new MainMenu();
            _mergedMenu.MergeMenu(childMenu);
            _mergedMenu.OwnerForm = this;
        }
        var model = _mergedMenu ?? _menu;
        if (model == null || IsMdiChild)
        {
            if (_menuBar == null) return;
            if (MainMenuStrip == _menuBar) MainMenuStrip = null;
            _menuBar.Dispose();
            _menuBar = null;
            return;
        }
        if (_menuBar == null)
        {
            _menuBar = new MenuStrip();
            Controls.Add(_menuBar);
            _menuBar.SendToBack();
        }
        _menuBar.RightToLeft = model.RightToLeft;
        MenuPresentation.Update(model, _menuBar);
        _menuBar.Visible = model.IsParent;
    }

    internal void MenuActivityChanged(MenuStrip bar, bool active)
    {
        if (active) OnMenuStart(EventArgs.Empty);
        else
        {
            if (bar == _menuBar) _menu?.OnCollapse(EventArgs.Empty);
            OnMenuComplete(EventArgs.Empty);
        }
    }

    private void DetachMainMenu()
    {
        if (_menu != null)
        {
            _menu.Changed -= MainMenuChanged;
            _menu.OwnerForm = null;
            _menu = null;
        }
        _mergedMenu?.Dispose();
        _mergedMenu = null;
    }
}
