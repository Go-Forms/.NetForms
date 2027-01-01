using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.Design;

namespace System.Windows.Forms;

public partial class PropertyGrid
{
    private readonly ToolStrip _toolbar = new()
    {
        AutoSize = false,
        Dock = DockStyle.None,
        GripStyle = ToolStripGripStyle.Hidden,
        CanOverflow = false,
        TabStop = false,
        RenderMode = ToolStripRenderMode.System
    };
    private readonly List<ToolStripButton> _tabButtons = new();
    private ToolStripButton _byCategory = null!, _byName = null!, _unsorted = null!, _pages = null!;
    private Bitmap? _categoryImage, _alphabeticalImage, _pageImage;
    private bool _toolbarVisible = true;
    private bool _largeButtons;

    protected ToolStripRenderer ToolStripRenderer
    {
        get => _toolbar.Renderer;
        set => _toolbar.Renderer = value;
    }

    protected bool DrawFlatToolbar
    {
        get => _toolbar.Renderer is ToolStripProfessionalRenderer;
        set => _toolbar.RenderMode = value ? ToolStripRenderMode.Professional : ToolStripRenderMode.System;
    }

    protected virtual Bitmap SortByPropertyImage => _alphabeticalImage ??= CreateTabBitmap("alpha");
    protected virtual Bitmap SortByCategoryImage => _categoryImage ??= CreateTabBitmap("category");
    protected virtual Bitmap ShowPropertyPageImage => _pageImage ??= CreateTabBitmap("pages");

    private int ToolbarHeight => !_toolbarVisible ? 0 : _largeButtons ? 42 : 26;

    private static ToolStripButton CreateButton(string label, Image? image, EventHandler handler) =>
        new(label, image, handler)
        {
            AutoSize = false,
            DisplayStyle = ToolStripItemDisplayStyle.Image,
            ToolTipText = label
        };

    private void InitializeToolbar()
    {
        _ = SelectedTab;
        _byCategory = CreateButton(SystemStrings.Get("Categorized"), SortByCategoryImage,
            (_, _) => PropertySort = PropertySort.CategorizedAlphabetical);
        _byName = CreateButton(SystemStrings.Get("Alphabetical"), SortByPropertyImage,
            (_, _) => PropertySort = PropertySort.Alphabetical);
        _unsorted = CreateButton(string.Empty, null, (_, _) => PropertySort = PropertySort.NoSort);
        _unsorted.Available = false;
        _pages = CreateButton(SystemStrings.Get("Property Pages"), ShowPropertyPageImage, ShowPropertyPage);
        _toolbar.Items.AddRange(_byCategory, _byName, _unsorted, new ToolStripSeparator(), _pages);
        Controls.Add(_toolbar);
        UpdateToolbar();
        LayoutToolbar();
    }

    private ComponentEditor? GetComponentEditor() => _selectedObjects.Length == 1 && SelectedObject is { } target
        ? TypeDescriptor.GetEditor(target, typeof(ComponentEditor)) as ComponentEditor
        : null;

    private void ShowPropertyPage(object? sender, EventArgs e)
    {
        EndEdit(commit: true);
        if (SelectedObject is not { } target) return;
        var owner = FindForm();
        bool changed;
        if (DesignService(typeof(IUIService)) is IUIService service && service.CanShowComponentEditor(target))
            changed = service.ShowComponentEditor(target, owner);
        else
        {
            var editor = GetComponentEditor();
            changed = editor is WindowsFormsComponentEditor pages
                ? pages.EditComponent(target, owner)
                : editor?.EditComponent(target) == true;
        }
        if (changed) Refresh();
    }

    private void UpdateToolbar()
    {
        int count = _tabs.Count > 1 ? _tabs.Count : 0;
        bool changed = count != _tabButtons.Count;
        for (int i = 0; i < count && !changed; i++) changed = _tabButtons[i].Tag != _tabs[i].Tab;
        if (changed)
        {
            _toolbar.SuspendLayout();
            try
            {
                // Keep the sort and page buttons alive when the component changes.
                while (_toolbar.Items.Count > 5)
                {
                    var item = _toolbar.Items[4];
                    _toolbar.Items.RemoveAt(4);
                    item.Dispose();
                }
                _tabButtons.Clear();
                for (int i = 0; i < count; i++)
                {
                    var tab = _tabs[i].Tab;
                    var button = CreateButton(tab.TabName, tab.Bitmap, (_, _) => SelectTab(tab));
                    button.Tag = tab;
                    _toolbar.Items.Insert(4 + i, button);
                    _tabButtons.Add(button);
                }
                if (count > 0) _toolbar.Items.Insert(4 + count, new ToolStripSeparator());
            }
            finally
            {
                _toolbar.ResumeLayout();
            }
            LayoutToolbar();
        }
        UpdateToolbarState();
    }

    private void UpdateToolbarState()
    {
        _byCategory.Checked = (_propertySort & PropertySort.Categorized) != 0;
        _byName.Checked = _propertySort == PropertySort.Alphabetical;
        _unsorted.Checked = _propertySort == PropertySort.NoSort;
        _pages.Enabled = _selectedObjects.Length == 1 && SelectedObject is { } selected &&
            (DesignService(typeof(IUIService)) is IUIService service && service.CanShowComponentEditor(selected)
                || GetComponentEditor() != null);
        foreach (var button in _tabButtons)
        {
            var tab = (PropertyTab)button.Tag!;
            button.Checked = tab == _selectedTab;
            button.Available = tab.GetType() == DefaultTabType || Array.TrueForAll(_selectedObjects, item => tab.CanExtend(item!));
        }
    }

    private void LayoutToolbar()
    {
        int iconSize = _largeButtons ? 32 : 16;
        _toolbar.SuspendLayout();
        _toolbar.Visible = _toolbarVisible;
        _toolbar.Bounds = new Rectangle(0, 1, Width, iconSize + 9);
        _toolbar.ImageScalingSize = new Size(iconSize, iconSize);
        foreach (ToolStripItem button in _toolbar.Items)
            if (button is ToolStripButton) button.Size = new Size(iconSize + 7, iconSize + 7);
        _toolbar.ResumeLayout();
        LayoutRows();
        Invalidate();
    }

    private void DisposeToolbar()
    {
        foreach (var entry in _tabs) entry.Tab.Dispose();
        _tabs.Clear();
        _categoryImage?.Dispose();
        _alphabeticalImage?.Dispose();
        _pageImage?.Dispose();
    }

    // Shared vector primitives keep the built-in tabs independent of Win32 resources.
    internal static Bitmap CreateTabBitmap(string icon)
    {
        var bitmap = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bitmap);
        using var ink = new Pen(SystemColors.ControlText);
        using var blue = new SolidBrush(Color.FromArgb(42, 114, 182));
        using var gold = new SolidBrush(Color.FromArgb(226, 151, 34));
        if (icon == "events")
        {
            g.FillPolygon(gold, new Point(7, 1), new Point(13, 1), new Point(9, 6), new Point(14, 6),
                new Point(4, 15), new Point(7, 9), new Point(3, 9));
        }
        else if (icon == "alpha")
        {
            g.DrawLines(ink, new Point(1, 7), new Point(3, 1), new Point(4, 1), new Point(6, 7));
            g.DrawLine(ink, 2, 5, 5, 5);
            g.DrawLines(ink, new Point(1, 9), new Point(6, 9), new Point(1, 14), new Point(6, 14));
            g.FillRectangle(blue, 11, 1, 2, 10);
            g.FillPolygon(blue, new Point(8, 10), new Point(16, 10), new Point(12, 15));
        }
        else if (icon == "category")
        {
            for (int y = 1; y <= 8; y += 7)
            {
                g.FillRectangle(blue, 1, y, 4, 4);
                g.DrawLine(ink, 7, y + 1, 14, y + 1);
                g.DrawLine(ink, 7, y + 4, 14, y + 4);
            }
        }
        else
        {
            g.DrawRectangle(ink, 1, 2, 13, 12);
            g.FillRectangle(blue, 2, 3, 12, 3);
            g.DrawLine(ink, 2, 10, 13, 10);
            if (icon == "pages") g.FillRectangle(gold, 4, 7, 7, 2);
            else g.DrawLine(ink, 7, 6, 7, 13);
        }
        return bitmap;
    }
}
