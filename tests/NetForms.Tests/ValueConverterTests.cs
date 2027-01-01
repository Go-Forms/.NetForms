using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;
using Xunit;

namespace NetForms.Tests;

public class ValueConverterTests
{
    private static T Recreate<T>(T value)
    {
        var converter = TypeDescriptor.GetConverter(typeof(T));
        Assert.True(converter.CanConvertTo(typeof(InstanceDescriptor)));
        var descriptor = Assert.IsType<InstanceDescriptor>(converter.ConvertTo(value, typeof(InstanceDescriptor)));
        return Assert.IsType<T>(descriptor.Invoke());
    }

    [Fact]
    public void KeysUseWinFormsNamesInResourcesAndComponentArrays()
    {
        var converter = Assert.IsType<KeysConverter>(TypeDescriptor.GetConverter(typeof(Keys)));
        const Keys shortcut = Keys.Control | Keys.Alt | Keys.Shift | Keys.D3;
        Assert.Equal("Ctrl+Alt+Shift+3", converter.ConvertToInvariantString(shortcut));
        Assert.Equal(shortcut, converter.ConvertFromInvariantString("Ctrl + Shift + Alt + 3"));
        Assert.Equal(Keys.Control | Keys.Delete, converter.ConvertFromInvariantString("Ctrl+Del"));
        Assert.Equal(Keys.None, converter.ConvertFromInvariantString("(none)"));
        Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("Ctrl+C+V"));
        var components = Assert.IsType<Enum[]>(converter.ConvertTo(shortcut, typeof(Enum[])));
        Assert.Equal(new Enum[] { Keys.Control, Keys.Alt, Keys.Shift, Keys.D3 }, components);
        Assert.Equal(shortcut, converter.ConvertFrom(components));
        Assert.False(converter.GetStandardValuesExclusive());
        Assert.Equal(33, converter.GetStandardValues()!.Count);
        var german = CultureInfo.GetCultureInfo("de-DE");
        Assert.Equal(Keys.Control | Keys.PageUp, converter.ConvertFrom(null, german, "Strg+Bild auf"));
    }

    [Fact]
    public void MenuRejectsBareModifiersAndPlainLettersWithoutLosingPreviousShortcut()
    {
        TestPlatform.Install();
        using var item = new ToolStripMenuItem();
        foreach (var key in new[] { Keys.F24, Keys.Shift | Keys.Insert, Keys.Delete, Keys.Control | Keys.Alt | Keys.X })
        {
            Assert.True(ToolStripManager.IsValidShortcut(key));
            item.ShortcutKeys = key;
        }
        foreach (var key in new[] { Keys.Shift | Keys.A, Keys.B, Keys.Control | Keys.Shift, Keys.Alt | Keys.ControlKey })
        {
            Assert.False(ToolStripManager.IsValidShortcut(key));
            Assert.Throws<InvalidEnumArgumentException>(() => item.ShortcutKeys = key);
            Assert.Equal(Keys.Control | Keys.Alt | Keys.X, item.ShortcutKeys);
        }
        item.ShortcutKeys = Keys.None;
        Assert.Equal(Keys.None, item.ShortcutKeys);
    }

    [Theory]
    [InlineData("ru-RU", "4; 5", "0,25")]
    [InlineData("en-US", "4, 5", "0.25")]
    public void RangesAndPercentagesRespectTheDeclaredCulture(string language, string bounds, string fraction)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        var link = TypeDescriptor.GetConverter(typeof(LinkArea));
        var area = Assert.IsType<LinkArea>(link.ConvertFrom(null, culture, bounds));
        Assert.Equal(new LinkArea(4, 5), area);
        Assert.Equal(bounds, link.ConvertToString(null, culture, Recreate(area)));
        Assert.Equal(new LinkArea(7, 3), link.CreateInstance(new Hashtable { ["Start"] = 7, ["Length"] = 3 }));
        var copy = Recreate(new LinkLabel.Link(4, 5, "uri"));
        Assert.Equal("uri", copy.LinkData);
        Assert.Equal(bounds, TypeDescriptor.GetConverter(copy).ConvertToString(null, culture, copy));

        var dates = TypeDescriptor.GetConverter(typeof(SelectionRange));
        var original = new SelectionRange(new DateTime(2026, 9, 23), new DateTime(2026, 10, 4));
        var serialized = dates.ConvertToString(null, culture, original)!;
        Assert.Contains(culture.TextInfo.ListSeparator, serialized);
        var result = Recreate(Assert.IsType<SelectionRange>(dates.ConvertFrom(null, culture, serialized)));
        Assert.Equal((original.Start, original.End), (result.Start, result.End));

        var opacity = TypeDescriptor.GetProperties(typeof(Form))["Opacity"]!.Converter;
        Assert.Equal(.25d, opacity.ConvertFrom(null, culture, fraction));
        Assert.Equal(.25d, opacity.ConvertFrom(null, culture, "25%"));
        Assert.Equal("25%", opacity.ConvertToString(null, culture, .25d));
        Assert.Throws<FormatException>(() => opacity.ConvertFrom(null, culture, "101%"));
    }

    [Fact]
    public void OpacityFollowsTheLiveWindowAndDisablingTransparencyRestoresIt()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { Opacity = .7d };
        Assert.True(form.AllowTransparency);
        form.Show();
        var window = platform.Windows.Last();
        Assert.Equal(.7d, window.Opacity);
        form.Opacity = -1;
        Assert.Equal(0d, window.Opacity);
        form.AllowTransparency = false;
        Assert.Equal(1d, window.Opacity);
        using var menu = new ToolStripDropDown { Opacity = .5d };
        Assert.True(menu.AllowTransparency);
        menu.AllowTransparency = false;
        Assert.Equal(1d, menu.Opacity);
    }

    [Fact]
    public void ListViewDescriptorsKeepImageChoiceAndCustomSubItemStyles()
    {
        TestPlatform.Install();
        using var column = new ColumnHeader("file");
        using var rebuilt = Recreate(column);
        Assert.Equal("file", rebuilt.ImageKey);
        var first = Recreate(new ListViewItem(new[] { "one", "two" }, 3) { ForeColor = Color.Navy });
        Assert.Equal((3, Color.Navy, "two"), (first.ImageIndex, first.ForeColor, first.SubItems[1].Text));
        var second = new ListViewItem("title", "icon");
        second.SubItems.Add("status").BackColor = Color.LightBlue;
        var copy = Recreate(second);
        Assert.Equal(("icon", "status", Color.LightBlue), (copy.ImageKey, copy.SubItems[1].Text, copy.SubItems[1].BackColor));
    }
}
