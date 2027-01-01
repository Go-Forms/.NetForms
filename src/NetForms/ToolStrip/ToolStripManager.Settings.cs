using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace System.Windows.Forms;

public static partial class ToolStripManager
{
    public static void SaveSettings(Form sourceForm)
    {
        ArgumentNullException.ThrowIfNull(sourceForm);
        SaveSettings(sourceForm, sourceForm.GetType().FullName!);
    }

    public static void LoadSettings(Form targetForm)
    {
        ArgumentNullException.ThrowIfNull(targetForm);
        LoadSettings(targetForm, targetForm.GetType().FullName!);
    }

    // Treat keys as opaque identifiers, including keys with path separators. The
    // portable host can use the same format in its application-local file system.
    internal static string SettingsFile(string key)
    {
        if (string.IsNullOrEmpty(key)) throw new ArgumentNullException(nameof(key));
        string id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(Application.LocalUserAppDataPath, $"ToolStrips-{id}.xml");
    }

    private static IEnumerable<Control> StripContainers(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is ToolStripDropDown or Form) continue;
            if (child is ToolStrip or ToolStripPanel) yield return child;
            if (child is not ToolStrip && child.HasChildren)
                foreach (var nested in StripContainers(child)) yield return nested;
        }
    }

    private static string PanelKey(ToolStripPanel panel) => !string.IsNullOrEmpty(panel.Name)
        ? panel.Name : $"{panel.Parent?.Name}.{panel.Dock}";

    public static void SaveSettings(Form sourceForm, string key)
    {
        ArgumentNullException.ThrowIfNull(sourceForm);
        string file = SettingsFile(key);
        var root = new XElement("ToolStrips");
        foreach (var strip in StripContainers(sourceForm).OfType<ToolStrip>())
        {
            if (string.IsNullOrEmpty(strip.Name)) continue;
            var element = new XElement("Strip", new XAttribute("name", strip.Name),
                new XAttribute("x", strip.Left), new XAttribute("y", strip.Top),
                new XAttribute("width", strip.Width), new XAttribute("height", strip.Height),
                new XAttribute("visible", strip.VisibleOwn));
            if (strip.Parent is ToolStripPanel panel) element.SetAttributeValue("panel", PanelKey(panel));
            foreach (ToolStripItem item in strip.Items)
                if (!string.IsNullOrEmpty(item.Name))
                    element.Add(new XElement("Item", new XAttribute("name", item.Name),
                        new XAttribute("index", strip.Items.IndexOf(item))));
            root.Add(element);
        }

        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            new XDocument(root).Save(temporary);
            File.Move(temporary, file, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    public static void LoadSettings(Form targetForm, string key)
    {
        ArgumentNullException.ThrowIfNull(targetForm);
        string file = SettingsFile(key);
        if (!File.Exists(file)) return;
        using var reader = XmlReader.Create(file, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        });
        var root = XDocument.Load(reader).Root;
        if (root?.Name != "ToolStrips") return;
        var containers = StripContainers(targetForm).ToArray();
        var strips = containers.OfType<ToolStrip>().ToArray();
        var items = strips.SelectMany(s => s.Items).Where(i => !string.IsNullOrEmpty(i.Name))
            .GroupBy(i => i.Name).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());

        targetForm.SuspendLayout();
        foreach (var control in containers) control.SuspendLayout();
        try
        {
            // Keep unnamed items (often separators) and controls added since the
            // settings were saved. Never instantiate controls from persisted data.
            var placements = new List<(ToolStrip Strip, ToolStripItem Item, int Index)>();
            foreach (var element in root.Elements("Strip"))
            {
                string? name = (string?)element.Attribute("name");
                if (string.IsNullOrEmpty(name) || strips.FirstOrDefault(s => s.Name == name) is not { } strip) continue;
                if (int.TryParse((string?)element.Attribute("width"), out int width) && width >= 0 &&
                    int.TryParse((string?)element.Attribute("height"), out int height) && height >= 0)
                    strip.Size = new Size(width, height);
                if (int.TryParse((string?)element.Attribute("x"), out int x) &&
                    int.TryParse((string?)element.Attribute("y"), out int y))
                {
                    var panelName = (string?)element.Attribute("panel");
                    var panel = containers.OfType<ToolStripPanel>().FirstOrDefault(p => PanelKey(p) == panelName);
                    if (panel != null) panel.Join(strip, new Point(x, y));
                    else strip.Location = new Point(x, y);
                }
                if (bool.TryParse((string?)element.Attribute("visible"), out bool visible)) strip.Visible = visible;
                foreach (var entry in element.Elements("Item"))
                {
                    if ((string?)entry.Attribute("name") is not { } itemName || !items.Remove(itemName, out var item)) continue;
                    if (!int.TryParse((string?)entry.Attribute("index"), out int index) || index < 0) continue;
                    placements.Add((strip, item, index));
                }
            }

            foreach (var placement in placements) placement.Item.Owner?.Items.Remove(placement.Item);
            foreach (var (strip, item, index) in placements) strip.Items.Insert(Math.Min(strip.Items.Count, index), item);
        }
        finally
        {
            for (int i = containers.Length - 1; i >= 0; i--) containers[i].ResumeLayout();
            targetForm.ResumeLayout();
        }
    }
}
