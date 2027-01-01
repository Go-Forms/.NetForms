using System.Drawing;

namespace NetForms.Platform;

/// <summary>A virtual control inside a window's drawing surface. Coordinates share the root's screen origin.</summary>
public interface IAccessibleNode
{
    string? Name { get; }
    string? Description { get; }
    string? KeyboardShortcut { get; }
    string? DefaultAction { get; }
    string? Value { get; set; }
    string? AutomationId { get; }
    string ClassName { get; }
    Rectangle Bounds { get; }
    int RoleId { get; } // MSAA ROLE_SYSTEM_*
    int StateFlags { get; } // MSAA STATE_SYSTEM_*
    int LiveSetting { get; }
    int GetChildCount();
    IAccessibleNode? ChildAt(int index);
    void Focus();
    void DoDefaultAction();
    AccessibleRange? Range { get; }
    void SetRangeValue(double value);
}

public readonly record struct AccessibleRange(double Minimum, double Maximum, double Value, double SmallChange,
    double LargeChange, bool ReadOnly);

public enum AccessibilityChange
{
    Children, Name, Focus, State, Value, Notification
}
