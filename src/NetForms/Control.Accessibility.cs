using System;

namespace System.Windows.Forms;

public abstract partial class ButtonBase
{
    protected override AccessibleObject CreateAccessibilityInstance() => new ButtonBaseAccessibleObject(this);

    public class ButtonBaseAccessibleObject : ControlAccessibleObject
    {
        public ButtonBaseAccessibleObject(Control owner) : base(owner)
        {
            if (owner is not ButtonBase) throw new ArgumentException("Expected a ButtonBase control.");
        }

        public override string? Name => ButtonName(Owner, base.Name);
        public override string? KeyboardShortcut => ButtonMnemonic(Owner) ?? (PreviousLabel() is { } label ? ButtonMnemonic(label) : null);
        public override AccessibleStates State => base.State |
            (Owner is ButtonBase { IsDefault: true } ? AccessibleStates.Default : AccessibleStates.None);

        public override void DoDefaultAction()
        {
            if (Owner.Created) ((ButtonBase)Owner).OnClick(EventArgs.Empty);
        }

        internal static string? ButtonName(Control owner, string? fallback) =>
            owner.AccessibleName ?? (owner is ButtonBase { UseMnemonic: false } ? owner.Text : fallback);

        internal static string? ButtonMnemonic(Control owner)
        {
            char ch = owner is ButtonBase { UseMnemonic: false } ? '\0' : Mnemonic(owner.Text);
            return ch == '\0' ? null : "Alt+" + char.ToLowerInvariant(ch);
        }
    }
}

public partial class CheckBox
{
    protected override AccessibleObject CreateAccessibilityInstance() => new CheckBoxAccessibleObject(this);

    public class CheckBoxAccessibleObject : ButtonBaseAccessibleObject
    {
        public CheckBoxAccessibleObject(Control owner) : base(owner)
        {
            if (owner is not CheckBox) throw new ArgumentException("Expected a CheckBox control.");
        }

        public override AccessibleRole Role => Owner.AccessibleRole == AccessibleRole.Default ? AccessibleRole.CheckButton : Owner.AccessibleRole;
        public override string DefaultAction => Owner.AccessibleDefaultActionDescription ??
            (Owner is CheckBox { Checked: true } ? "Uncheck" : "Check");
        public override AccessibleStates State => base.State;
        public override void DoDefaultAction() => base.DoDefaultAction();
    }
}

public partial class RadioButton
{
    protected override AccessibleObject CreateAccessibilityInstance() => new RadioButtonAccessibleObject(this);

    public class RadioButtonAccessibleObject : ControlAccessibleObject
    {
        public RadioButtonAccessibleObject(RadioButton owner) : base(owner) { }

        public override string? Name => ButtonBaseAccessibleObject.ButtonName(Owner, base.Name);
        public override string? KeyboardShortcut => ButtonBaseAccessibleObject.ButtonMnemonic(Owner)
            ?? (PreviousLabel() is { } label ? ButtonBaseAccessibleObject.ButtonMnemonic(label) : null);
        public override AccessibleRole Role => Owner.AccessibleRole == AccessibleRole.Default ? AccessibleRole.RadioButton : Owner.AccessibleRole;
        public override string DefaultAction => Owner.AccessibleDefaultActionDescription ?? "Check";
        public override AccessibleStates State => base.State;
        public override void DoDefaultAction()
        {
            if (Owner.Created) ((RadioButton)Owner).PerformClick();
        }
    }
}

public partial class DateTimePicker
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DateTimePickerAccessibleObject(this);

    public class DateTimePickerAccessibleObject : ControlAccessibleObject
    {
        public DateTimePickerAccessibleObject(DateTimePicker owner) : base(owner) { }
        private DateTimePicker Picker => (DateTimePicker)Owner;

        public override AccessibleRole Role => Owner.AccessibleRole == AccessibleRole.Default ? AccessibleRole.ComboBox : Owner.AccessibleRole;
        public override string? Name => Owner.AccessibleName;
        public override string? KeyboardShortcut => PreviousLabel() is { } label ? ButtonBase.ButtonBaseAccessibleObject.ButtonMnemonic(label) : null;
        public override string Value => Owner.Created ? Owner.Text : string.Empty;
        public override AccessibleStates State => base.State |
            (Picker.ShowCheckBox && Picker.Checked ? AccessibleStates.Checked : AccessibleStates.None);
        public override string DefaultAction => Picker._droppedDown ? "Collapse" : "Expand";

        public override void DoDefaultAction()
        {
            if (!Owner.Enabled || Picker.ShowUpDown) return;
            if (Picker._droppedDown) Picker.CloseDropDown();
            else Picker.ShowCalendar();
        }
    }
}

public partial class ComboBox
{
    protected override AccessibleObject CreateAccessibilityInstance() => new ComboBoxAccessibleObject(this);

    private sealed class ComboBoxAccessibleObject(ComboBox comboBox) : ControlAccessibleObject(comboBox)
    {
        private ComboBox Combo => (ComboBox)Owner;
        public override string? Name => Owner.AccessibleName ?? (PreviousLabel() is { } label ? StripMnemonic(label.Text) : null);
        public override AccessibleStates State => base.State | (Combo.DropDownStyle == ComboBoxStyle.Simple ? AccessibleStates.None
            : Combo.DroppedDown ? AccessibleStates.Expanded : AccessibleStates.Collapsed);
        public override string? DefaultAction => Owner.AccessibleDefaultActionDescription ??
            (Combo.DropDownStyle == ComboBoxStyle.Simple ? null : Combo.DroppedDown ? "Collapse" : "Expand");
        public override void DoDefaultAction()
        {
            if (Combo.Created && Combo.Enabled && Combo.DropDownStyle != ComboBoxStyle.Simple) Combo.DroppedDown = !Combo.DroppedDown;
        }
    }

    public class ChildAccessibleObject : AccessibleObject
    {
        private readonly ComboBox _owner;
        public ChildAccessibleObject(ComboBox owner, IntPtr handle)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            if (handle != IntPtr.Zero) UseStdAccessibleObjects(handle);
        }

        public override string? Name => _owner.AccessibilityObject.Name;
    }
}

public partial class DomainUpDown
{
    [Obsolete("Use ControlAccessibleObject for DomainUpDown controls.")]
    public class DomainUpDownAccessibleObject : ControlAccessibleObject
    {
        public DomainUpDownAccessibleObject(DomainUpDown owner) : base(owner) { }

        public override AccessibleRole Role => Owner.AccessibleRole == AccessibleRole.Default ? AccessibleRole.SpinButton : Owner.AccessibleRole;
        public override int GetChildCount() => ((DomainUpDown)Owner).Items.Count;
        public override AccessibleObject? GetChild(int index)
        {
            var items = ((DomainUpDown)Owner).Items;
            return (uint)index < (uint)items.Count ? new DomainItemAccessibleObject(items[index]?.ToString() ?? string.Empty, this) : null;
        }
    }

    [Obsolete("DomainItemAccessibleObject is no longer used for DomainUpDown items.")]
    public class DomainItemAccessibleObject : AccessibleObject
    {
        public DomainItemAccessibleObject(string name, AccessibleObject parent) { Name = name; Parent = parent; }

        public override string? Name { get; set; }
        public override AccessibleObject Parent { get; }
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override AccessibleStates State => AccessibleStates.Selectable;
        public override string? Value => Name;
    }
}
