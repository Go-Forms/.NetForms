using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;

namespace System.Windows.Forms;

public partial class PropertyGrid
{
    private readonly List<(DesignerVerb Verb, LinkLabel Label)> _commands = new();
    private int _commandsHeight;

    [Browsable(false)]
    public virtual bool CommandsVisible => CommandsVisibleIfAvailable && CanShowCommands;

    [Category("Appearance")]
    [Description("Shows commands provided by the selected component's designer.")]
    [DefaultValue(true)]
    public virtual bool CommandsVisibleIfAvailable
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            LayoutRows();
            Invalidate();
        }
    } = true;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Point ContextMenuDefaultLocation
    {
        get
        {
            int index = _selected == null ? -1 : IndexOf(_selected);
            if (index < 0) return new Point(8, 23);
            var row = RowBounds(index);
            return PointToScreen(new Point(Math.Max(row.X, SplitterPosition / 2), row.Top + row.Height / 2));
        }
    }

    [Category("Appearance")]
    [Description("The color of the background of the commands pane.")]
    public Color CommandsBackColor
    {
        get;
        set { if (field == value) return; field = value; UpdateCommandColors(); Invalidate(); }
    } = SystemColors.Control;

    internal bool ShouldSerializeCommandsBackColor() => CommandsBackColor != SystemColors.Control;

    [Category("Appearance")]
    [Description("The color of the text in the commands pane.")]
    public Color CommandsForeColor
    {
        get;
        set { if (field == value) return; field = value; UpdateCommandColors(); Invalidate(); }
    } = SystemColors.ControlText;

    internal bool ShouldSerializeCommandsForeColor() => CommandsForeColor != SystemColors.ControlText;

    [Category("Appearance")]
    [Description("The color of the command links.")]
    public Color CommandsLinkColor
    {
        get;
        set { if (field == value) return; field = value; UpdateCommandColors(); Invalidate(); }
    } = Color.FromArgb(0, 0, 255);

    internal bool ShouldSerializeCommandsLinkColor() => CommandsLinkColor != Color.FromArgb(0, 0, 255);

    [Category("Appearance")]
    [Description("The color of the active command links.")]
    public Color CommandsActiveLinkColor
    {
        get;
        set { if (field == value) return; field = value; UpdateCommandColors(); Invalidate(); }
    } = Color.Red;

    internal bool ShouldSerializeCommandsActiveLinkColor() => CommandsActiveLinkColor != Color.Red;

    [Category("Appearance")]
    [Description("The color of the disabled command links.")]
    public Color CommandsDisabledLinkColor
    {
        get;
        set { if (field == value) return; field = value; UpdateCommandColors(); Invalidate(); }
    } = Color.FromArgb(133, 133, 133);

    internal bool ShouldSerializeCommandsDisabledLinkColor() => CommandsDisabledLinkColor != Color.FromArgb(133, 133, 133);

    [Category("Appearance")]
    [Description("The color of the border around the commands pane.")]
    [DefaultValue(typeof(Color), "ControlDark")]
    public Color CommandsBorderColor
    {
        get;
        set { if (field == value) return; field = value; UpdateCommandColors(); Invalidate(); }
    } = SystemColors.ControlDark;

    [Category("Appearance")]
    [Description("The color of the border around the description pane.")]
    [DefaultValue(typeof(Color), "ControlDark")]
    public Color HelpBorderColor
    {
        get;
        set { if (field == value) return; field = value; Invalidate(); }
    } = SystemColors.ControlDark;

    [Category("Appearance")]
    [Description("The color of the read-only properties.")]
    [DefaultValue(typeof(Color), "GrayText")]
    public Color DisabledItemForeColor
    {
        get;
        set { if (field == value) return; field = value; Invalidate(); }
    } = SystemColors.GrayText;

    [Category("Appearance")]
    [Description("The color of the border around the property list.")]
    [DefaultValue(typeof(Color), "ControlDark")]
    public Color ViewBorderColor
    {
        get;
        set { if (field == value) return; field = value; Invalidate(); }
    } = SystemColors.ControlDark;

    [Category("Appearance")]
    [Description("Uses visual style glyphs for expandable items.")]
    [DefaultValue(true)]
    public bool CanShowVisualStyleGlyphs
    {
        get;
        set { if (field == value) return; field = value; Invalidate(); }
    } = true;

    [Category("Behavior")]
    [Description("Uses Graphics.DrawString to render property labels and values.")]
    [DefaultValue(false)]
    public bool UseCompatibleTextRendering
    {
        get => CompatibleRendering;
        set => CompatibleRendering = value;
    }

    private void ClearCommands()
    {
        foreach (var (verb, label) in _commands)
        {
            verb.CommandChanged -= CommandChanged;
            label.Dispose();
        }
        _commands.Clear();
        _commandsHeight = 0;
    }

    private void RefreshCommands()
    {
        ClearCommands();
        if (_selectedObjects.Length != 1 || SelectedObject is not IComponent component) return;
        var verbs = (DesignService(typeof(IMenuCommandService)) as IMenuCommandService)?.Verbs;
        if (verbs == null || verbs.Count == 0)
            verbs = (DesignService(typeof(IDesignerHost)) as IDesignerHost)?.GetDesigner(component)?.Verbs;
        if (verbs == null) return;

        foreach (DesignerVerb verb in verbs)
        {
            var label = new LinkLabel { Text = verb.Text, TabStop = true, AutoSize = false };
            label.LinkClicked += (_, _) =>
            {
                if (!verb.Enabled || !verb.Visible || !verb.Supported) return;
                EndEdit(commit: true);
                verb.Invoke();
                if (!IsDisposed) Refresh();
            };
            _commands.Add((verb, label));
            verb.CommandChanged += CommandChanged;
            Controls.Add(label);
        }
        UpdateCommandColors();
    }

    private void CommandChanged(object? sender, EventArgs e)
    {
        LayoutRows();
        Invalidate();
    }

    private void UpdateCommandColors()
    {
        foreach (var (_, label) in _commands)
        {
            label.BackColor = CommandsBackColor;
            label.ForeColor = CommandsForeColor;
            label.LinkColor = CommandsLinkColor;
            label.ActiveLinkColor = CommandsActiveLinkColor;
            label.DisabledLinkColor = CommandsDisabledLinkColor;
        }
    }

    private Rectangle CommandsRectangle =>
        new(0, Height - (_helpVisible ? HelpHeight : 0) - _commandsHeight, Width, _commandsHeight);

    private void LayoutCommands()
    {
        _commandsHeight = 0;
        if (_commands.Count == 0) return;
        int lineHeight = Font.Height + 3;
        int x = 5, y = 4;
        foreach (var (verb, label) in _commands)
        {
            bool visible = CommandsVisible && verb.Visible && verb.Supported;
            label.Visible = visible;
            if (!visible) continue;
            label.Enabled = verb.Enabled;
            label.Text = verb.Text;
            int width = Math.Min(Math.Max(0, Width - 10), TextRenderer.MeasureText(label.Text, Font).Width + 2);
            if (x != 5 && x + width > Width - 5)
            {
                x = 5;
                y += lineHeight;
            }
            label.Bounds = new Rectangle(x, y, width, lineHeight);
            x += width + 8;
            _commandsHeight = y + lineHeight + 4;
        }
        if (_commandsHeight > 0) _commandsHeight = Math.Max(_commandsHeight, PaneHeight(_commandsHeightRatio, _commandsHeight));
        int top = CommandsRectangle.Top;
        foreach (var (verb, label) in _commands)
            if (CommandsVisible && verb.Visible && verb.Supported) label.Top += top;
    }

    private void PaintCommands(Graphics g)
    {
        if (_commandsHeight == 0) return;
        var area = CommandsRectangle;
        using var brush = new SolidBrush(CommandsBackColor);
        using var border = new Pen(CommandsBorderColor);
        g.FillRectangle(brush, area);
        g.DrawRectangle(border, area.Left, area.Top, Math.Max(0, area.Width - 1), area.Height - 1);
    }
}
