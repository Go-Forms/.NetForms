using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace System.Windows.Forms.Layout;

/// <summary>Reads and writes the XML used for a localized TableLayoutPanel in .resx files.</summary>
public class TableLayoutSettingsTypeConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string text) return base.ConvertFrom(context, culture, value);
        using var input = new StringReader(text);
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        });
        var root = XElement.Load(reader);
        var settings = new TableLayoutSettings(null);
        foreach (var item in root.Elements("Controls").Elements("Control"))
        {
            string? name = (string?)item.Attribute("Name");
            if (string.IsNullOrEmpty(name)) continue;
            int column = (int?)item.Attribute("Column") ?? -1;
            int row = (int?)item.Attribute("Row") ?? -1;
            int columnSpan = (int?)item.Attribute("ColumnSpan") ?? 1;
            int rowSpan = (int?)item.Attribute("RowSpan") ?? 1;
            if (column < 0 && row < 0 && columnSpan == 1 && rowSpan == 1) continue;
            settings.SetCellPosition(name, new TableLayoutPanelCellPosition(column, row));
            settings.SetColumnSpan(name, columnSpan);
            settings.SetRowSpan(name, rowSpan);
        }
        foreach (var (type, size) in ReadStyles(root.Element("Columns")))
            settings.ColumnStyles.Add(new ColumnStyle(type, size));
        foreach (var (type, size) in ReadStyles(root.Element("Rows")))
            settings.RowStyles.Add(new RowStyle(type, size));
        return settings;
    }

    private static IEnumerable<(SizeType Type, float Size)> ReadStyles(XElement? group)
    {
        string? styles = (string?)group?.Attribute("Styles");
        if (string.IsNullOrWhiteSpace(styles)) yield break;
        var tokens = styles.Split(',', StringSplitOptions.TrimEntries);
        int i = 0;
        while (i < tokens.Length)
        {
            if (!Enum.TryParse<SizeType>(tokens[i++], true, out var type) || !Enum.IsDefined(type) || i == tokens.Length)
                throw new FormatException("Invalid table style.");
            // Windows can use a comma both between fields and in a decimal fraction.
            string number = tokens[i++];
            if (i < tokens.Length && tokens[i].Length > 0 && char.IsDigit(tokens[i][0])) number += "." + tokens[i++];
            if (!float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var size)
                || !float.IsFinite(size) || size < 0) throw new FormatException("Invalid table size.");
            yield return (type, size);
        }
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType != typeof(string) || value is not TableLayoutSettings settings)
            return base.ConvertTo(context, culture, value, destinationType);
        var controls = new XElement("Controls");
        foreach (var key in settings.ControlKeys)
        {
            string name = key is Control control ? control.Name : key.ToString() ?? string.Empty;
            controls.Add(new XElement("Control",
                new XAttribute("Name", name),
                new XAttribute("Row", settings.GetRow(key)),
                new XAttribute("RowSpan", settings.GetRowSpan(key)),
                new XAttribute("Column", settings.GetColumn(key)),
                new XAttribute("ColumnSpan", settings.GetColumnSpan(key))));
        }

        static XElement Styles(string name, TableLayoutStyleCollection styles)
            => new(name, new XAttribute("Styles", string.Join(",", styles.Cast<TableLayoutStyle>()
                .Select(s => s.SizeType + "," + s.Size.ToString(CultureInfo.CurrentCulture)))));

        var root = new XElement("TableLayoutSettings", controls,
            Styles("Columns", settings.ColumnStyles), Styles("Rows", settings.RowStyles));
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        root.Save(output, SaveOptions.DisableFormatting);
        return output.ToString();
    }
}
