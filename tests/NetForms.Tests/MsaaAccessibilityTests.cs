using System.Reflection;
using System.Runtime.InteropServices;
using Accessibility;
using Xunit;

namespace NetForms.Tests;

public sealed class MsaaAccessibilityTests
{
    private sealed class Root : AccessibleObject
    {
        public readonly AccessibleObject Child = new Item();
        public override int GetChildCount() => 1;
        public override AccessibleObject? GetChild(int index) => index == 0 ? Child : null;
        public override Rectangle Bounds => new(5, 5, 80, 90);
        public override AccessibleObject GetSelected() => this;
    }

    private sealed class Item : AccessibleObject
    {
        public override string? Name { get; set; } = "Entry";
        public override string? Value { get; set; } = "30";
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override Rectangle Bounds => new(10, 12, 21, 31);
        public override int GetHelpTopic(out string? fileName) { fileName = "manual"; return 100; }
        public override void DoDefaultAction() => Value = "40";
    }

    [Fact]
    public void MsaaChildIdsNavigationAndDispatchReachTheManagedAccessibilityObject()
    {
        var root = new Root();
        var client = (IAccessible)root;
        Assert.Equal(1, client.accChildCount);
        Assert.Same(root, client.get_accChild(0));
        Assert.Same(root.Child, client.get_accChild(1));
        Assert.Null(client.get_accChild(2));
        Assert.Same(root.Child, client.accNavigate((int)AccessibleNavigation.FirstChild, 0));
        Assert.Same(root.Child, client.accHitTest(11, 20));
        Assert.Equal(0, client.accHitTest(6, 6));
        Assert.Equal(0, client.accSelection);
        Assert.Equal((int)AccessibleRole.ListItem, client.get_accRole(1));
        Assert.Equal(100, client.get_accHelpTopic(out string file, 1));
        Assert.Equal("manual", file);
        client.accLocation(out int x, out int y, out int w, out int h, 1);
        Assert.Equal(root.Child.Bounds, new Rectangle(x, y, w, h));
        client.set_accName(1, "Value");
        Assert.Equal("Value", root.Child.Name);
        client.accDoDefaultAction(1);
        Assert.Equal("40", client.get_accValue(1));
        var reflection = (IReflect)root;
        Assert.Same(typeof(IAccessible), reflection.UnderlyingSystemType);
        Assert.Equal("Value", reflection.InvokeMember("accName", BindingFlags.Public | BindingFlags.GetProperty |
            BindingFlags.Instance, null, root, [1], null, null, null));
    }

    [Fact]
    public void PasswordFieldsDoNotExposeTextInTheNameOrValue()
    {
        TestPlatform.Install();
        using var entry = new TextBox { UseSystemPasswordChar = true, Text = "private" };
        using var mask = new MaskedTextBox { PasswordChar = '*', Text = "private" };
        foreach (var control in new Control[] { entry, mask })
        {
            var client = (IAccessible)control.AccessibilityObject;
            Assert.NotEqual("private", client.get_accName(0));
            Assert.True(string.IsNullOrEmpty(client.get_accValue(0)));
            Assert.NotEqual(0, (int)client.get_accState(0) & (int)AccessibleStates.Protected);
        }
        entry.Text = "p&rivate";
        Assert.Null(entry.AccessibilityObject.KeyboardShortcut);
        entry.UseSystemPasswordChar = false;
        Assert.Null(entry.AccessibilityObject.Name);
        Assert.Equal("p&rivate", entry.AccessibilityObject.Value);
    }

    [Fact]
    public void WindowsCanRequestTheClientObjectFromTheControlsOwnHandle()
    {
        if (!OperatingSystem.IsWindows()) return;
        TestPlatform.Install();
        using var button = new Button { Text = "&Open" };
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        var result = SendMessageW(button.Handle, 0x003D, IntPtr.Zero, -4);
        Assert.NotEqual(IntPtr.Zero, result);
        Guid iid = typeof(IAccessible).GUID;
        Marshal.ThrowExceptionForHR(ObjectFromLresult(result, ref iid, IntPtr.Zero, out var client));
        Assert.Equal("Open", client.get_accName(0));
        client.accDoDefaultAction(0);
        Assert.Equal(1, clicks);
    }

    [DllImport("oleacc.dll")]
    private static extern int ObjectFromLresult(IntPtr result, ref Guid iid, IntPtr wParam,
        [MarshalAs(UnmanagedType.Interface)] out IAccessible value);

    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
}
