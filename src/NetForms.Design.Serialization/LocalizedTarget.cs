using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;

namespace NetForms.Design.Serialization;

/// <summary>
/// A resource prefix belongs to the object, independent of its field name. Keeping it on
/// rename also keeps the connection to translations in other cultures' resource files.
/// </summary>
internal sealed class LocalizedTarget(string prefix)
{
    internal string Prefix { get; } = prefix;
    internal bool MultipleApplications { get; set; }
    internal Dictionary<string, object?> Initial { get; } = new(StringComparer.Ordinal);

    internal string Key(string property) => Prefix + "." + property;

    // The parent menu is never shown as a native window by the designer. Its current
    // visibility must not leak into a child's Visible resource.
    internal static object? DesignValue(object instance, DesignerComponent? component, string property, object? value)
    {
        if (component != null && component.ShadowProperties.TryGetValue(property, out var shadow)) return shadow;
        return instance is ToolStripItem item && property == "Visible" ? item.Available : value;
    }

    internal void Capture(object instance, DesignerComponent? component, HashSet<string> names)
    {
        Initial.Clear();
        foreach (PropertyDescriptor pd in TypeDescriptor.GetProperties(instance))
        {
            if (pd.IsReadOnly || DesignerCodeWriter.IsExtenderProperty(pd)
                || pd.Name == "Name" || pd.SerializationVisibility == DesignerSerializationVisibility.Content) continue;
            if (!pd.IsLocalizable && !names.Contains(Key(pd.Name))) continue;
            // Mixed forms sometimes set a localizable property explicitly after ApplyResources.
            if (component?.Assignments.Any(a => a.Path == pd.Name) == true) continue;
            try
            {
                Initial[pd.Name] = DesignValue(instance, component, pd.Name, pd.GetValue(instance));
            }
            catch (Exception) { } // An uninspectable property stays in the original resource file.
        }
    }
}
