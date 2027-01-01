using System.ComponentModel;
using Xunit;

namespace NetForms.Tests;

public class ImeTests
{
    private sealed class Editor : TextBox
    {
        public bool CanUseIme => CanEnableIme;
    }

    [Fact]
    public void ReadOnlyAndPasswordsSuspendButPreserveAnExplicitOrInheritedMode()
    {
        TestPlatform.Install();
        using var panel = new Panel { ImeMode = ImeMode.On };
        var editor = new Editor();
        var mask = new MaskedTextBox();
        panel.Controls.AddRange([editor, mask]);
        var changes = new List<ImeMode>();
        editor.ImeModeChanged += (_, _) => changes.Add(editor.ImeMode);
        Assert.True(editor.CanUseIme);
        Assert.Equal(ImeMode.On, editor.ImeMode);
        editor.ReadOnly = true;
        Assert.False(editor.CanUseIme);
        Assert.Equal(ImeMode.Disable, editor.ImeMode);
        editor.ImeMode = ImeMode.Hiragana;
        Assert.Equal(ImeMode.Disable, editor.ImeMode);
        editor.ReadOnly = false;
        Assert.Equal(ImeMode.Hiragana, editor.ImeMode);
        editor.PasswordChar = '*';
        Assert.Equal(ImeMode.Disable, editor.ImeMode);
        editor.UseSystemPasswordChar = true;
        editor.PasswordChar = '\0';
        Assert.Equal(ImeMode.Disable, editor.ImeMode);
        editor.UseSystemPasswordChar = false;
        Assert.Equal(ImeMode.Hiragana, editor.ImeMode);
        editor.ResetImeMode();
        Assert.Equal(ImeMode.On, editor.ImeMode);
        Assert.Equal(new[]
        {
            ImeMode.Disable, ImeMode.Disable, ImeMode.Hiragana, ImeMode.Disable, ImeMode.Hiragana, ImeMode.On
        }, changes);
        Assert.False(TypeDescriptor.GetProperties(editor)["ImeMode"]!.ShouldSerializeValue(editor));
        mask.PasswordChar = '*';
        Assert.Equal(ImeMode.Disable, mask.ImeMode);
        mask.PasswordChar = '\0';
        Assert.Equal(ImeMode.On, mask.ImeMode);
    }

    [Fact]
    public void ControlDefaultsDistinguishInheritingAndNonTextControls()
    {
        TestPlatform.Install();
        using var form = new Form { ImeMode = ImeMode.Hangul };
        var button = new Button();
        var label = new Label();
        var calendar = new MonthCalendar();
        var view = new ListView();
        form.Controls.AddRange([button, label, calendar, view]);
        Assert.Equal(ImeMode.Disable, button.ImeMode);
        Assert.Equal(ImeMode.Disable, label.ImeMode);
        Assert.Equal(ImeMode.Disable, calendar.ImeMode);
        Assert.Equal(ImeMode.Hangul, view.ImeMode);
        button.ImeMode = ImeMode.On;
        Assert.Equal(ImeMode.On, button.ImeMode);
        button.ResetImeMode();
        Assert.Equal(ImeMode.Disable, button.ImeMode);
        form.ResetImeMode();
        Assert.Equal(ImeMode.NoControl, view.ImeMode);
    }

    [Fact]
    public void ModeBitsPreserveUnrelatedFlagsAndDecodeByInputLanguage()
    {
        Assert.Equal(8, ImeModeConversion.ImeModeConversionBits.Count);
        foreach (var pair in ImeModeConversion.ImeModeConversionBits)
        {
            int language = pair.Key switch
            {
                ImeMode.HangulFull or ImeMode.Hangul => ImeModeConversion.Korean,
                ImeMode.OnHalf => ImeModeConversion.Chinese,
                _ => ImeModeConversion.Japanese,
            };
            uint flags = (0x400Bu & ~pair.Value.ClearBits) | pair.Value.SetBits;
            Assert.Equal(0x4000u, flags & 0x4000u);
            Assert.Equal(pair.Key, ImeModeConversion.Decode(language, true, flags));
        }
        Assert.Equal(ImeMode.Close, ImeModeConversion.Decode(ImeModeConversion.Chinese, false, 1));
        Assert.Equal(ImeMode.Alpha, ImeModeConversion.Decode(ImeModeConversion.Korean, false, 0));
        Assert.Equal(ImeMode.Off, ImeModeConversion.Decode(ImeModeConversion.Japanese, false, 0));
        Assert.Equal(ImeMode.Inherit, ImeModeConversion.Decode(9, true, 1));
        ImeContext.Disable(0);
        ImeContext.Enable(0);
        ImeContext.SetOpenStatus(true, 0);
        ImeContext.SetImeStatus(ImeMode.On, 0);
        Assert.False(ImeContext.IsOpen(0));
        Assert.Equal(ImeMode.Inherit, ImeContext.GetImeMode(0));
    }
}
