using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Text;

namespace System.Windows.Forms;

/// <summary>Converts a shortcut to its menu caption, its component keys or the invariant resource syntax.</summary>
public class KeysConverter : TypeConverter, IComparer
{
    private static readonly Keys[] s_standard =
    [
        Keys.Back, Keys.Enter, Keys.PageUp, Keys.PageDown, Keys.End, Keys.Home, Keys.Insert, Keys.Delete,
        Keys.D0, Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9,
        Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11, Keys.F12,
        Keys.Shift, Keys.Control, Keys.Alt,
    ];

    private static readonly Keys[] s_special =
    [
        Keys.None, Keys.Control, Keys.Shift, Keys.Alt, Keys.Enter, Keys.Back, Keys.PageUp, Keys.PageDown,
        Keys.Home, Keys.End, Keys.Insert, Keys.Delete,
    ];

    private static readonly Dictionary<string, string[]> s_names = new(StringComparer.Ordinal)
    {
        ["en"] = ["(none)", "Ctrl", "Shift", "Alt", "Enter", "Back", "PgUp", "PgDn", "Home", "End", "Insert", "Del"],
        ["ru"] = ["(нет)", "Ctrl", "Shift", "Alt", "Enter", "Назад", "PgUp", "PgDn", "Home", "End", "Insert", "Del"],
        ["de"] = ["(keine)", "Strg", "Umschalttaste", "Alt", "EINGABE", "Zurück", "Bild auf", "Bild ab", "Startseite", "Ende", "Einfügen", "Entf"],
        ["fr"] = ["(aucune)", "Ctrl", "Majuscule", "Alt", "Entrée", "Précédent", "Page précédente", "Page suivante", "Début", "Fin", "Insérer", "Supprimer"],
        ["es"] = ["(ninguna)", "Ctrl", "Mayúsculas", "Alt", "Entrar", "Atrás", "Retroceder página", "Avanzar página", "Inicio", "Fin", "Insertar", "Suprimir"],
        ["it"] = ["(nessuna)", "Ctrl", "MAIUSC", "Alt", "INVIO", "Indietro", "PGSU", "PGGIÙ", "Home", "FINE", "Insert", "CANC"],
        ["ja"] = ["(なし)", "Ctrl", "Shift", "Alt", "Enter", "戻る", "PgUp", "PgDn", "Home", "End", "Insert", "Delete"],
        ["zh"] = ["(无)", "Ctrl", "Shift", "Alt", "Enter", "后退", "PgUp", "PgDn", "Home", "End", "Insert", "Delete"],
        ["pl"] = ["(brak)", "Ctrl", "Shift", "Alt", "Enter", "Wstecz", "PgUp", "PgDn", "Home", "End", "Insert", "Delete"],
        ["pt"] = ["(nenhum)", "Ctrl", "Shift", "Alt", "Enter", "Voltar", "PgUp", "PgDn", "Home", "End", "Insert", "Delete"],
    };

    private static string[] Names(CultureInfo? culture) =>
        s_names.GetValueOrDefault((culture ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName) ?? s_names["en"];

    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || sourceType == typeof(Enum[]) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(Enum[]) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        Keys keys = Keys.None;
        if (value is Enum[] components)
        {
            foreach (var item in components) keys |= (Keys)Convert.ToInt32(item, CultureInfo.InvariantCulture);
            return keys;
        }
        if (value is not string text) return base.ConvertFrom(context, culture, value);
        if (string.IsNullOrWhiteSpace(text)) return null;
        var names = Names(culture);
        foreach (var token in text.Split('+', StringSplitOptions.TrimEntries))
        {
            int index = Array.IndexOf(names, token);
            Keys part = index >= 0 ? s_special[index]
                : token.Length == 1 && char.IsAsciiDigit(token[0]) ? Keys.D0 + (token[0] - '0')
                : Enum.Parse<Keys>(token);
            if ((keys & Keys.KeyCode) != 0 && (part & Keys.KeyCode) != 0)
                throw new FormatException("A shortcut can contain only one key in addition to the modifier keys.");
            keys |= part;
        }
        return keys;
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        ArgumentNullException.ThrowIfNull(destinationType);
        if (value is Keys or int)
        {
            Keys keys = value is Keys k ? k : (Keys)(int)value;
            if (destinationType == typeof(string)) return Format(keys, culture);
            if (destinationType == typeof(Enum[]))
            {
                var parts = new List<Enum>(4);
                if ((keys & Keys.Control) != 0) parts.Add(Keys.Control);
                if ((keys & Keys.Alt) != 0) parts.Add(Keys.Alt);
                if ((keys & Keys.Shift) != 0) parts.Add(Keys.Shift);
                var code = keys & Keys.KeyCode;
                if (Enum.IsDefined(code)) parts.Add(code);
                return parts.ToArray();
            }
        }
        return base.ConvertTo(context, culture, value, destinationType);
    }

    internal static string Format(Keys keys, CultureInfo? culture)
    {
        var names = Names(culture);
        var result = new StringBuilder();
        if ((keys & Keys.Control) != 0) result.Append(names[1]).Append('+');
        if ((keys & Keys.Alt) != 0) result.Append(names[3]).Append('+');
        if ((keys & Keys.Shift) != 0) result.Append(names[2]).Append('+');
        var code = keys & Keys.KeyCode;
        int index = Array.IndexOf(s_special, code);
        if (index >= 0) result.Append(names[index]);
        else if (code is >= Keys.D0 and <= Keys.D9) result.Append((char)('0' + (code - Keys.D0)));
        else result.Append(Enum.GetName(code));
        return result.ToString();
    }

    public int Compare(object? a, object? b) => string.Compare(ConvertToString(a), ConvertToString(b), StringComparison.InvariantCulture);
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => false;
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context) => new(s_standard);
}
