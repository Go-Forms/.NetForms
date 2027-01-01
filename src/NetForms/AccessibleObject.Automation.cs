using NetForms.Platform;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

public partial class AccessibleObject : IAccessibleNode
{
    private Control? AccessibleOwner => (this as Control.ControlAccessibleObject)?.Owner;
    string? IAccessibleNode.AutomationId => AccessibleOwner?.Name;
    string IAccessibleNode.ClassName => AccessibleOwner?.GetType().Name ?? GetType().Name;
    int IAccessibleNode.RoleId => (int)Role;
    int IAccessibleNode.StateFlags => (int)State;
    int IAccessibleNode.LiveSetting => AccessibleOwner is IAutomationLiveRegion region ? (int)region.LiveSetting : 0;
    IAccessibleNode? IAccessibleNode.ChildAt(int index) => GetChild(index);
    void IAccessibleNode.Focus() => Select(AccessibleSelection.TakeFocus);

    AccessibleRange? IAccessibleNode.Range => AccessibleOwner switch
    {
        TrackBar bar => new(bar.Minimum, bar.Maximum, bar.Value, bar.SmallChange, bar.LargeChange, false),
        ProgressBar bar => new(bar.Minimum, bar.Maximum, bar.Value, bar.Step, bar.Step, true),
        ScrollBar bar => new(bar.Minimum, bar.Maximum, bar.Value, bar.SmallChange, bar.LargeChange, false),
        NumericUpDown number => new((double)number.Minimum, (double)number.Maximum, (double)number.Value,
            (double)number.Increment, (double)number.Increment * 10, number.ReadOnly),
        _ => null
    };

    void IAccessibleNode.SetRangeValue(double value)
    {
        if (((IAccessibleNode)this).Range is not { ReadOnly: false } range) throw new InvalidOperationException();
        if (!double.IsFinite(value) || value < range.Minimum || value > range.Maximum)
            throw new ArgumentOutOfRangeException(nameof(value));
        switch (AccessibleOwner)
        {
            case TrackBar bar: bar.Value = (int)Math.Round(value); break;
            case ScrollBar bar: bar.Value = (int)Math.Round(value); break;
            case NumericUpDown number: number.Value = (decimal)value; break;
        }
    }

    private bool NotifyPlatform(AccessibilityChange change, string? text = null) =>
        AccessibleOwner?.TopLevelForm?.PlatformWindow?.NotifyAccessibility(this, change, text) == true;
}

public partial class Control
{
    internal void NotifyAutomation(AccessibilityChange change)
    {
        if (_accessibilityObject != null)
            TopLevelForm?.PlatformWindow?.NotifyAccessibility(_accessibilityObject, change, null);
    }
}
