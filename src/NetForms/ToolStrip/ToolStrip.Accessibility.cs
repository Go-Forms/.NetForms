using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public abstract partial class ToolStripItem
{
    private AccessibleObject? _accessibilityObject;

    [Category("Behavior")]
    [Description("Occurs when an accessibility client requests help for this item.")]
    public event QueryAccessibilityHelpEventHandler? QueryAccessibilityHelp;

    [Browsable(false)]
    [Description("The accessible representation of this item.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AccessibleObject AccessibilityObject => _accessibilityObject ??= CreateAccessibilityInstance();

    protected virtual AccessibleObject CreateAccessibilityInstance() => new ToolStripItemAccessibleObject(this);

    public class ToolStripItemAccessibleObject : AccessibleObject
    {
        private readonly ToolStripItem _owner;
        private AccessibleStates _additionalState;

        public ToolStripItemAccessibleObject(ToolStripItem ownerItem) =>
            _owner = ownerItem ?? throw new ArgumentNullException(nameof(ownerItem));

        public override string? Name
        {
            get => _owner.AccessibleName ?? Control.ControlAccessibleObject.StripMnemonic(_owner.Text ?? string.Empty);
            set => _owner.AccessibleName = value;
        }

        public override string? DefaultAction => _owner.AccessibleDefaultActionDescription ??
            (Role == AccessibleRole.StaticText ? null : "Press");

        public override string? Description => _owner.AccessibleDescription;
        public override string? Help => QueryHelp().HelpString;

        private QueryAccessibilityHelpEventArgs QueryHelp()
        {
            var args = new QueryAccessibilityHelpEventArgs();
            _owner.QueryAccessibilityHelp?.Invoke(_owner, args);
            return args;
        }

        public override int GetHelpTopic(out string? fileName)
        {
            var help = QueryHelp();
            fileName = help.HelpNamespace;
            return int.TryParse(help.HelpKeyword, out int topic) ? topic : -1;
        }

        public override string? KeyboardShortcut
        {
            get
            {
                char key = Control.ControlAccessibleObject.Mnemonic(_owner.Text ?? string.Empty);
                return key == '\0' ? null : "Alt+" + char.ToLowerInvariant(key);
            }
        }

        public override AccessibleRole Role => _owner.AccessibleRole != AccessibleRole.Default ? _owner.AccessibleRole : _owner switch
        {
            ToolStripSeparator => AccessibleRole.Separator,
            ToolStripMenuItem => AccessibleRole.MenuItem,
            ToolStripSplitButton => AccessibleRole.SplitButton,
            ToolStripDropDownItem => AccessibleRole.ButtonDropDown,
            ToolStripLabel { IsLink: true } => AccessibleRole.Link,
            ToolStripLabel => AccessibleRole.StaticText,
            _ => AccessibleRole.PushButton,
        };

        public override AccessibleStates State
        {
            get
            {
                var state = _additionalState;
                if (_owner.CanSelect) state |= AccessibleStates.Focusable;
                if (_owner is ToolStripLabel { IsLink: false }) state |= AccessibleStates.ReadOnly;
                if (!_owner.Available) state |= AccessibleStates.Invisible;
                if (!_owner.Enabled) state |= AccessibleStates.Unavailable;
                if (_owner.Selected) state |= AccessibleStates.Focused | AccessibleStates.HotTracked;
                if (_owner.Pressed) state |= AccessibleStates.Pressed;
                if (_owner is ToolStripButton { Checked: true } or ToolStripMenuItem { Checked: true }) state |= AccessibleStates.Checked;
                if (_owner is ToolStripDropDownItem { HasDropDownItems: true } menu)
                    state |= AccessibleStates.HasPopup | (menu.DropDownVisible ? AccessibleStates.Expanded : AccessibleStates.Collapsed);
                return state;
            }
        }

        public void AddState(AccessibleStates state) => _additionalState |= state;

        public override Rectangle Bounds => _owner.Visible && _owner.Parent != null
            ? _owner.Parent.RectangleToScreen(_owner.Bounds) : Rectangle.Empty;

        public override AccessibleObject? Parent => _owner.Parent is ToolStripDropDown { OwnerItem: { } item }
            ? item.AccessibilityObject : _owner.Parent?.AccessibilityObject;

        public override void DoDefaultAction() => _owner.PerformClick();

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => base.Navigate(navigationDirection);

        public override string ToString() => $"ToolStripItemAccessibleObject: Owner = {_owner.GetType().FullName}, Text: {_owner.Text}";
    }
}

public partial class ToolStrip
{
    protected override AccessibleObject CreateAccessibilityInstance() => new ToolStripAccessibleObject(this);

    public class ToolStripAccessibleObject : ControlAccessibleObject
    {
        private readonly ToolStrip _strip;
        public ToolStripAccessibleObject(ToolStrip owner) : base(owner) => _strip = owner;

        public override AccessibleRole Role => _strip.AccessibleRole != AccessibleRole.Default ? _strip.AccessibleRole : _strip switch
        {
            MenuStrip => AccessibleRole.MenuBar,
            StatusStrip => AccessibleRole.StatusBar,
            _ => AccessibleRole.ToolBar,
        };

        public override int GetChildCount()
        {
            _strip.EnsureItemLayout();
            return _strip._displayed.Count + (_strip.OverflowButtonVisible ? 1 : 0);
        }

        public override AccessibleObject? GetChild(int index)
        {
            _strip.EnsureItemLayout();
            if ((uint)index < (uint)_strip._displayed.Count) return _strip._displayed[index].AccessibilityObject;
            if (index == _strip._displayed.Count && _strip.OverflowButtonVisible) return _strip.OverflowButton.AccessibilityObject;
            return null;
        }

        public override AccessibleObject? HitTest(int x, int y)
        {
            var point = _strip.PointToClient(new Point(x, y));
            return _strip.GetItemAt(point)?.AccessibilityObject ?? (_strip.ClientRectangle.Contains(point) ? this : null);
        }
    }
}

public partial class ToolStripDropDown
{
    protected override AccessibleObject CreateAccessibilityInstance() => new ToolStripDropDownAccessibleObject(this);

    public class ToolStripDropDownAccessibleObject : ToolStripAccessibleObject
    {
        private readonly ToolStripDropDown _menu;
        public ToolStripDropDownAccessibleObject(ToolStripDropDown owner) : base(owner) => _menu = owner;

        public override string? Name
        {
            get => _menu.AccessibleName ?? _menu.OwnerItem?.AccessibilityObject.Name ?? base.Name;
            set => _menu.AccessibleName = value;
        }

        public override AccessibleRole Role => _menu.AccessibleRole == AccessibleRole.Default ? AccessibleRole.MenuPopup : _menu.AccessibleRole;
    }
}

public class ToolStripDropDownItemAccessibleObject : ToolStripItem.ToolStripItemAccessibleObject
{
    private readonly ToolStripDropDownItem _item;
    public ToolStripDropDownItemAccessibleObject(ToolStripDropDownItem item) : base(item) => _item = item;

    public override AccessibleRole Role => _item.IsOnDropDown && _item.AccessibleRole == AccessibleRole.Default ? AccessibleRole.MenuItem : base.Role;
    public override int GetChildCount() => _item.HasDropDownItems ? _item.DropDown.AccessibilityObject.GetChildCount() : -1;
    public override AccessibleObject? GetChild(int index) => _item.HasDropDownItems ? _item.DropDown.AccessibilityObject.GetChild(index) : null;

    public override void DoDefaultAction()
    {
        if (!_item.Enabled || !_item.Available) return;
        if (_item.HasDropDownItems) _item.ShowDropDown();
        else base.DoDefaultAction();
    }
}

public partial class ToolStripSplitButton
{
    protected override AccessibleObject CreateAccessibilityInstance() => new ToolStripSplitButtonAccessibleObject(this);

    public class ToolStripSplitButtonAccessibleObject : ToolStripItemAccessibleObject
    {
        private readonly ToolStripSplitButton _button;
        public ToolStripSplitButtonAccessibleObject(ToolStripSplitButton item) : base(item) => _button = item;
        public override void DoDefaultAction() => _button.PerformButtonClick();
    }
}

public partial class ToolStripControlHost
{
    protected override AccessibleObject CreateAccessibilityInstance() => new ToolStripHostedControlAccessibleObject(Control, this);

    public class ToolStripHostedControlAccessibleObject : Control.ControlAccessibleObject
    {
        private readonly ToolStripControlHost _host;
        public ToolStripHostedControlAccessibleObject(Control toolStripHostedControl, ToolStripControlHost toolStripControlHost) : base(toolStripHostedControl)
            => _host = toolStripControlHost ?? throw new ArgumentNullException(nameof(toolStripControlHost));

        public override AccessibleObject? Parent => _host.Parent?.AccessibilityObject;
        public override string? Name { get => _host.AccessibleName ?? base.Name; set => _host.AccessibleName = value; }
    }
}
