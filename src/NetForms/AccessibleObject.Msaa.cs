using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Accessibility;

namespace System.Windows.Forms;

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
[ComDefaultInterface(typeof(IAccessible))]
public partial class AccessibleObject : StandardOleMarshalObject, IAccessible, IReflect
{
    private IAccessible? _standard;
    private object _standardId = 0;

    // MSAA addresses the object itself as CHILDID_SELF (0) and numbers children from 1.
    private AccessibleObject? Target(object? child)
    {
        if (child is not int id || id == 0 || id == unchecked((int)0x80020004)) return this;
        return id > 0 && id <= GetChildCount() ? GetChild(id - 1) : null;
    }

    private object? AsVariant(AccessibleObject? result) => ReferenceEquals(result, this) ? 0 : result;

    object? IAccessible.accParent => Parent;
    int IAccessible.accChildCount => Math.Max(0, GetChildCount());
    object? IAccessible.get_accChild(object childID) => Target(childID);
    string? IAccessible.get_accName(object childID) => Target(childID) is { } child ? child.Name : Name;
    void IAccessible.set_accName(object childID, string? value) { if (Target(childID) is { } child) child.Name = value; }
    string? IAccessible.get_accValue(object childID) => Target(childID)?.Value;
    void IAccessible.set_accValue(object childID, string? value) { if (Target(childID) is { } child) child.Value = value; }
    string? IAccessible.get_accDescription(object childID) => Target(childID)?.Description;
    object? IAccessible.get_accRole(object childID) => Target(childID) is { } child ? (int)child.Role : null;
    object? IAccessible.get_accState(object childID) => Target(childID) is { } child ? (int)child.State : null;
    string? IAccessible.get_accHelp(object childID) => Target(childID)?.Help;
    int IAccessible.get_accHelpTopic(out string? pszHelpFile, object childID)
    {
        pszHelpFile = null;
        return Target(childID)?.GetHelpTopic(out pszHelpFile) ?? -1;
    }

    string? IAccessible.get_accKeyboardShortcut(object childID) => Target(childID)?.KeyboardShortcut;
    object? IAccessible.accFocus => AsVariant(GetFocused());
    object? IAccessible.accSelection => AsVariant(GetSelected());
    string? IAccessible.get_accDefaultAction(object childID) => Target(childID)?.DefaultAction;
    void IAccessible.accSelect(int flagsSelect, object childID) => Target(childID)?.Select((AccessibleSelection)flagsSelect);

    void IAccessible.accLocation(out int pxLeft, out int pyTop, out int pcxWidth, out int pcyHeight, object childID)
    {
        var rect = Target(childID)?.Bounds ?? Rectangle.Empty;
        (pxLeft, pyTop, pcxWidth, pcyHeight) = (rect.Left, rect.Top, rect.Width, rect.Height);
    }

    object? IAccessible.accNavigate(int navDir, object childID) => AsVariant(Target(childID)?.Navigate((AccessibleNavigation)navDir));
    object? IAccessible.accHitTest(int xLeft, int yTop) => AsVariant(HitTest(xLeft, yTop));
    void IAccessible.accDoDefaultAction(object childID) => Target(childID)?.DoDefaultAction();

    // IDispatch must expose the IAccessible contract, including its parameterized properties.
    private static Type Contract => typeof(IAccessible);
    Type IReflect.UnderlyingSystemType => Contract;
    FieldInfo? IReflect.GetField(string name, BindingFlags bindingAttr) => Contract.GetField(name, bindingAttr);
    FieldInfo[] IReflect.GetFields(BindingFlags bindingAttr) => Contract.GetFields(bindingAttr);
    MemberInfo[] IReflect.GetMember(string name, BindingFlags bindingAttr) => Contract.GetMember(name, bindingAttr);
    MemberInfo[] IReflect.GetMembers(BindingFlags bindingAttr) => Contract.GetMembers(bindingAttr);
    MethodInfo? IReflect.GetMethod(string name, BindingFlags bindingAttr) => Contract.GetMethod(name, bindingAttr);
    MethodInfo? IReflect.GetMethod(string name, BindingFlags bindingAttr, Binder? binder, Type[] types, ParameterModifier[]? modifiers) =>
        Contract.GetMethod(name, bindingAttr, binder, types, modifiers);
    MethodInfo[] IReflect.GetMethods(BindingFlags bindingAttr) => Contract.GetMethods(bindingAttr);
    PropertyInfo[] IReflect.GetProperties(BindingFlags bindingAttr) => Contract.GetProperties(bindingAttr);
    PropertyInfo? IReflect.GetProperty(string name, BindingFlags bindingAttr) => Contract.GetProperty(name, bindingAttr);
    PropertyInfo? IReflect.GetProperty(string name, BindingFlags bindingAttr, Binder? binder, Type? returnType,
        Type[] types, ParameterModifier[]? modifiers) => Contract.GetProperty(name, bindingAttr, binder, returnType, types, modifiers);

    object? IReflect.InvokeMember(string name, BindingFlags invokeAttr, Binder? binder, object? target, object?[]? args,
        ParameterModifier[]? modifiers, CultureInfo? culture, string[]? namedParameters) =>
        Contract.InvokeMember(name, invokeAttr, binder, target, args, modifiers, culture, namedParameters);

    private void AttachStandard(IntPtr handle, int id)
    {
        if (!OperatingSystem.IsWindows() || handle == IntPtr.Zero) return;
        var iid = Contract.GUID;
        if (CreateStdAccessibleObject(handle, id, ref iid, out var proxy) >= 0) _standard = proxy;
    }

    private AccessibleObject? Wrap(object? value)
    {
        if (value is AccessibleObject ours) return ours;
        if (value is IAccessible accessible) return new() { _standard = accessible };
        if (value is int id && id >= 0) return id == 0 ? this : new() { _standard = _standard, _standardId = id };
        return null;
    }

    private Rectangle StandardBounds()
    {
        if (_standard == null) return Rectangle.Empty;
        _standard.accLocation(out int x, out int y, out int width, out int height, _standardId);
        return new(x, y, width, height);
    }

    private AccessibleObject? StandardChild(int index)
    {
        if (_standard == null || index < 0 || index >= GetChildCount()) return null;
        return Wrap(_standard.get_accChild(index + 1) ?? index + 1);
    }

    internal IntPtr ClientResult(IntPtr request)
    {
        var id = Contract.GUID;
        return LresultFromObject(ref id, request, this);
    }

    [DllImport("oleacc.dll")]
    private static extern int CreateStdAccessibleObject(IntPtr hwnd, int id, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IAccessible? accessible);

    [DllImport("oleacc.dll")]
    private static extern IntPtr LresultFromObject(ref Guid iid, IntPtr request, [MarshalAs(UnmanagedType.IUnknown)] object value);
}

public partial class Control
{
    private bool ProcessAccessibleObject(ref Message m)
    {
        if (!OperatingSystem.IsWindows() || IsDisposed || Disposing) return false;
        int id = unchecked((int)m.LParam);
        // UI Automation requests for the native window itself are left to the host.
        var accessible = id == -4 ? AccessibilityObject : id > 0 ? GetAccessibilityObjectById(id) : null;
        if (accessible == null) return false;
        m.Result = accessible.ClientResult(m.WParam);
        return m.Result != IntPtr.Zero;
    }

    private void NotifyNativeClient(AccessibleEvents kind, int objectId, int childId)
    {
        if (OperatingSystem.IsWindows() && _nativeWindow is { Handle: var hwnd } && hwnd != IntPtr.Zero)
            NotifyWinEvent((uint)kind, hwnd, objectId, childId + 1);
    }

    [DllImport("user32.dll")] private static extern void NotifyWinEvent(uint kind, IntPtr hwnd, int objectId, int childId);
}
