using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using NetForms.Design.Serialization;

namespace NetForms.Design;

/// <summary>An edit the designer refuses, with a message for the user.</summary>
public sealed class DesignerEditException : Exception
{
    public DesignerEditException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// One form open in the designer (Ф5.3, docs/PLAN.md): the live object tree built from its
/// <c>*.Designer.cs</c>, the edits the client asks for, undo/redo and saving.
/// </summary>
/// <remarks>
/// <para>
/// <b>The file is the truth.</b> Every batch of edits is applied to the live objects, written with
/// <see cref="DesignerCodeWriter"/> and read back with <see cref="DesignerCodeReader"/>; the model the
/// client sees next is the one the new file gives. A batch that fails anywhere - an edit, the write,
/// the read-back - leaves source and model exactly as they were. Undo and redo are snapshots of the
/// two files (the designer file and its code-behind, which receives handler stubs), like the history
/// GoFormsDesigner keeps.
/// </para>
/// <para>
/// <b>Nothing runs.</b> The form lives on a headless platform: no window, no timers ticking, no input
/// reaching the controls - a click in the designer selects, it never presses. <c>Visible</c> and
/// <c>Enabled</c> are design-time shadows, as in the VS ControlDesigner: a control the code hides is
/// still drawn and selectable, and the value to write is kept on the model.
/// </para>
/// </remarks>
public sealed partial class DesignSurface : IDisposable
{
    /// <summary>One editing step touches at most one language in addition to the form files.</summary>
    private sealed record Snapshot(string Source, string? Companion, int Epoch, string? Resx, string Language, string? Translation);

    private Snapshot Capture(string language) =>
        new(Source, CompanionSource, _companionEpoch, ResxSource, language, _translations.GetValueOrDefault(language));

    private void Restore(Snapshot snapshot)
    {
        Source = snapshot.Source;
        ResxSource = snapshot.Resx;
        Language = snapshot.Language;
        if (Language.Length != 0) _translations[Language] = snapshot.Translation;
        // Never put back a version of the code-behind edited outside the designer.
        if (snapshot.Epoch == _companionEpoch) CompanionSource = snapshot.Companion;
        Reload();
    }

    /// <summary>
    /// The two files as they were on disk when last read or written. Anything else found there was written by
    /// someone else - a text editor, git, a formatter - and is taken in before the next edit, never overwritten.
    /// </summary>
    private string? _diskSource;
    private string? _diskCompanion;
    private string? _diskResx;

    /// <summary>Bumped each time the code-behind is found edited outside: older history must not put it back.</summary>
    private int _companionEpoch;

    private readonly DesignerCodeReader _reader;
    private readonly DesignerCodeWriter _writer;
    private readonly DesignerLibraries _libraries;
    private readonly List<Snapshot> _undo = new();
    private readonly List<Snapshot> _redo = new();
    private DesignerHandlerLocation? _lastHandler;
    private DesignerModel? _model;

    private DesignSurface(string source, string? companion, string? path, string? companionPath, DesignerLibraries? libraries)
    {
        HeadlessPlatform.Install();
        _extenders = new ExtenderList(this);
        _libraries = libraries ?? DesignerLibraries.None;
        _reader = new DesignerCodeReader(_libraries.AllAssemblies());
        _writer = new DesignerCodeWriter(_libraries.AllAssemblies());
        Source = source;
        CompanionSource = companion;
        FilePath = path;
        CompanionPath = companionPath;
        ResxPath = path != null ? ResxResources.ResxPathOf(path) : null;
        ResxSource = ResxPath != null ? ReadResourceFile(ResxPath) : null;
        if (path != null)
        {
            _diskSource = source;
            _diskCompanion = companion;
            _diskResx = ResxSource;
        }
        Reload();
    }

    /// <summary>Opens <c>MainForm.Designer.cs</c> (and <c>MainForm.cs</c> beside it, when there is one).</summary>
    public static DesignSurface Open(string designerPath) => Open(designerPath, null);

    /// <summary>
    /// Opens a form whose file may name the controls of the project and its libraries: types are resolved
    /// from <paramref name="libraries"/> too (the caller keeps them loaded while the surface is open).
    /// </summary>
    public static DesignSurface Open(string designerPath, DesignerLibraries? libraries)
    {
        var companionPath = DesignerCodeReader.CompanionPath(designerPath);
        var companion = companionPath != null && File.Exists(companionPath) ? File.ReadAllText(companionPath) : null;
        return new DesignSurface(File.ReadAllText(designerPath), companion, Path.GetFullPath(designerPath), companion != null ? Path.GetFullPath(companionPath!) : null, libraries);
    }

    /// <summary>A form from memory; <see cref="Save"/> is then a no-op.</summary>
    public static DesignSurface Load(string designerSource, string? companionSource = null, DesignerLibraries? libraries = null) =>
        new(designerSource, companionSource, null, null, libraries);

    public string? FilePath { get; }
    public string? CompanionPath { get; }

    /// <summary>The form's .resx (<c>MainForm.resx</c> beside the designer file), whether or not there is one yet.</summary>
    public string? ResxPath { get; }

    /// <summary>The neutral .resx after the last edit, or null when the form has none.</summary>
    public string? ResxSource { get; private set; }

    /// <summary>The designer file as it stands after the last edit.</summary>
    public string Source { get; private set; }

    /// <summary>The code-behind file (handler stubs are added to it), or null when there is none.</summary>
    public string? CompanionSource { get; private set; }

    public DesignerModel Model => _model!;

    /// <summary>Write both files after every edit, undo and redo (the VS Code editor does not keep a buffer of its own).</summary>
    public bool AutoSave { get; set; }

    /// <summary>Edited since the last <see cref="Save"/>.</summary>
    public bool IsDirty { get; private set; }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    private Control Root => (Control)Model.Root.Instance;

    // --- editing ---------------------------------------------------------------------------------

    /// <summary>Applies a batch of edits as one undoable step. On any failure nothing changes.</summary>
    public void Apply(IEnumerable<DesignerOp> ops)
    {
        ArgumentNullException.ThrowIfNull(ops);
        SyncWithDisk();
        var edits = ops.ToList();
        if (edits.Count == 1 && IsLanguageChange(edits[0]))
        {
            SelectLanguage(edits[0].Op == "resetProp" ? null : edits[0].Value);
            return;
        }
        var before = Capture(Language);
        try
        {
            try
            {
                // A translation or a position change often only affects the resource file.
                // Compare like-for-like so such edits never reformat the user's C#.
                var canonical = Model.IsLocalizable ? _writer.Write(Model, Source) : null;
                var resets = new HashSet<string>(StringComparer.Ordinal);
                foreach (var op in edits)
                {
                    if (Language.Length != 0 && IsTranslationReset(op, resets)) continue;
                    ApplyOne(op);
                }
                var generated = _writer.Write(Model, Source);
                if (Language.Length != 0)
                {
                    if (generated != canonical || CompanionSource != before.Companion) throw DefaultLanguageRequired();
                    UpdateTranslation(resets);
                }
                else
                {
                    if (generated != canonical) Source = generated;
                    ResxSource = _writer.UpdateResources(ResxSource, before.Source, Source);
                }
            }
            catch (NotSupportedException ex) { throw new DesignerEditException(ex.Message, ex); }
            Reload();
        }
        catch
        {
            _pasted = null;
            _lastHandler = null;
            Restore(before);
            throw;
        }
        if (Capture(Language) != before)
        {
            _undo.Add(before);
            _redo.Clear();
            Changed();
        }
    }

    public bool Undo() => Step(_undo, _redo);

    public bool Redo() => Step(_redo, _undo);

    private bool Step(List<Snapshot> from, List<Snapshot> to)
    {
        SyncWithDisk();
        if (from.Count == 0) return false;
        var target = from[^1];
        to.Add(Capture(target.Language));
        from.RemoveAt(from.Count - 1);
        Restore(target);
        Changed();
        return true;
    }

    private void Changed()
    {
        IsDirty = true;
        if (AutoSave) Save();
    }

    /// <summary>
    /// Takes in what was written to the two files since they were last read or written here: the designer file
    /// edited as text (the undo history, made of the old text, starts over) or the code-behind edited in its
    /// editor (kept as it is from now on). Called before every edit, undo and redo, so the designer's write
    /// never puts an old copy back over someone else's. A designer file that no longer reads throws
    /// <see cref="DesignerCodeException"/> and leaves everything as it was - nothing is written over it.
    /// </summary>
    /// <returns>Whether anything was taken in.</returns>
    public bool SyncWithDisk()
    {
        if (FilePath == null) return false;
        var source = ReadIfExists(FilePath);
        var companion = CompanionPath != null ? ReadIfExists(CompanionPath) : null;
        var resx = ResxPath != null ? ReadResourceFile(ResxPath) : null;
        bool sourceChanged = source != null && source != _diskSource;
        bool companionChanged = companion != null && companion != _diskCompanion;
        bool resxChanged = resx != _diskResx;
        var translations = ExternalTranslations();
        if (!sourceChanged && !companionChanged && !resxChanged && translations.Count == 0) return false;

        var (oldSource, oldCompanion, oldResx) = (Source, CompanionSource, ResxSource);
        if (sourceChanged) Source = source!;
        if (companionChanged) CompanionSource = companion;
        if (resxChanged) ResxSource = resx;
        var oldTranslations = translations.Keys.ToDictionary(k => k, k => _translations[k]);
        foreach (var (language, text) in translations) _translations[language] = text;
        try { Reload(); }
        catch
        {
            (Source, CompanionSource, ResxSource) = (oldSource, oldCompanion, oldResx);
            foreach (var (language, text) in oldTranslations) _translations[language] = text;
            throw;
        }
        if (sourceChanged || resxChanged || translations.Count != 0)
        {
            // The history is made of the old files: it starts over.
            if (sourceChanged) _diskSource = source;
            if (resxChanged) _diskResx = resx;
            foreach (var (language, text) in translations) _diskTranslations[language] = text;
            _undo.Clear();
            _redo.Clear();
        }
        if (companionChanged)
        {
            _diskCompanion = companion;
            _companionEpoch++;
        }
        return true;
    }

    private static string? ReadIfExists(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (IOException) { return null; }
    }

    /// <summary>
    /// Writes what this designer changed - the designer file, and the code-behind when a handler stub was added
    /// or renamed - keeping a byte-order mark where there was one. A file this designer did not change is not
    /// touched, so an edit made to it elsewhere since is never put back.
    /// </summary>
    public void Save()
    {
        if (FilePath == null) { IsDirty = false; return; }
        if (Source != _diskSource)
        {
            WriteKeepingBom(FilePath, Source);
            _diskSource = Source;
        }
        if (CompanionPath != null && CompanionSource != null && CompanionSource != _diskCompanion)
        {
            WriteKeepingBom(CompanionPath, CompanionSource);
            _diskCompanion = CompanionSource;
        }
        SaveResources();
        IsDirty = false;
    }

    private static void WriteKeepingBom(string path, string text, bool bomIfNew = false)
    {
        bool bom = bomIfNew && !File.Exists(path);
        if (File.Exists(path))
        {
            if (File.ReadAllText(path) == text) return;
            var head = new byte[3];
            using (var s = File.OpenRead(path)) bom = s.Read(head, 0, 3) == 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF;
        }
        File.WriteAllText(path, text, new UTF8Encoding(bom));
    }

    private void Reload()
    {
        var old = _model;
        _model = _reader.Read(Source, CompanionSource != null ? new[] { CompanionSource } : Array.Empty<string>(), FilePath, EffectiveResources());
        try { PrepareForDesign(); }
        finally { DisposeModel(old); }
    }

    /// <summary>
    /// Sites every component (DesignMode is true, as for a component on a VS design surface - a control
    /// that behaves differently while designed sees it) and moves Visible/Enabled into design-time shadows,
    /// so everything is drawn and selectable.
    /// </summary>
    private void PrepareForDesign()
    {
        // Inline controls need a stable selection ID on the very first render. Use the same
        // names as the writer without changing the source or making the document dirty.
        Model.NameInlineComponents();
        foreach (var c in Model.Components.Prepend(Model.Root))
            // Also one the file put into components (new ToolTip(this.components)): that container's site has no
            // name and no services, so "ToolTip on toolTip1" would not be listed.
            if (c.Instance is IComponent component && component.Site is not DesignSite)
                component.Site = new DesignSite(component, c.IsRoot ? Model.ClassName : c.Name ?? "", _extenders);
        foreach (var c in Model.Components)
        {
            if (c.Instance is DataGridView grid) PrepareGridForDesign(c, grid);
            // An item inside a closed drop-down has Visible == false even when the item
            // itself is available. Keep hidden items selectable on the design surface.
            if (c.Instance is ToolStripItem { Available: false } item)
            {
                c.SetShadowProperty("Visible", false);
                item.Available = true;
            }
            // Tray dialogs are separate top-level forms. Setting their Visible property
            // would create a window, activate the first editor and start its caret timer.
            if (c.Instance is not Control control || control is Form || !IsShadowable(control)) continue;
            if (!control.VisibleOwn)
            {
                c.SetShadowProperty("Visible", false);
                control.Visible = true;
            }
            if (control.ShouldSerializeEnabled())
            {
                c.SetShadowProperty("Enabled", false);
                control.Enabled = true;
            }
        }
        if (Root.ShouldSerializeEnabled())
        {
            Model.Root.SetShadowProperty("Enabled", false);
            Root.Enabled = true;
        }
        Settle(Root);
        Model.CaptureLocalizedValues();
    }

    /// <summary>Tab pages and drop-downs are shown and hidden by their owners; they are not shadowed.</summary>
    private static bool IsShadowable(Control control) => control is not TabPage and not ToolStripDropDown;

    private static void Settle(Control control)
    {
        control.PerformLayout();
        foreach (Control child in control.Controls) Settle(child);
        if (control is ToolStrip strip) strip.EnsureItemLayout();
    }

    private void ApplyOne(DesignerOp op)
    {
        switch (op.Op)
        {
            case "setBounds": SetBounds(Resolve(op.Id), op); break;
            case "setForm": SetBounds(Root, op); break;
            case "setProp": SetProperty(Resolve(op.Id), Required(op.Prop, "prop"), op.Value); break;
            case "resetProp": ResetProperty(Resolve(op.Id), Required(op.Prop, "prop")); break;
            case "paste": Paste(op); break;
            case "duplicate": Duplicate(op); break;
            case "setItems": SetItems(Resolve(op.Id), Required(op.Prop, "prop"), op.Values ?? Array.Empty<string>(), op.Ids); break;
            case "setEvent": SetEvent(Resolve(op.Id), Required(op.Event, "event"), op.Handler); break;
            case "add": Add(op); break;
            case "remove": Remove(Resolve(op.Id)); break;
            case "setParent": SetParent(Resolve(op.Id), Resolve(op.Parent), op); break;
            case "setImage": SetImage(Resolve(op.Id), Required(op.Prop, "prop"), op.Value); break;
            case "setImages": SetImages(Resolve(op.Id), op.Values ?? Array.Empty<string>(), op.Ids); break;
            case "setTreeNodes": SetTreeNodes(Resolve(op.Id), op.Value); break;
            case "reorder": Reorder(AsControl(Resolve(op.Id)), op.Ids ?? Array.Empty<string?>()); break;
            case "setCell": MoveToCell(AsControl(Resolve(op.Id)), op.Column ?? throw new DesignerEditException("The edit needs 'column'."), op.Row ?? throw new DesignerEditException("The edit needs 'row'.")); break;
            case "setStyles": SetStyles(Resolve(op.Id), Required(op.Prop, "prop"), op.Values ?? Array.Empty<string>(), op.Ids); break;
            case "rename": SetProperty(Resolve(op.Id), "Name", Required(op.Value, "value")); break;
            case "bringToFront": AsControl(Resolve(op.Id)).BringToFront(); break;
            case "verb": ApplyVerb(Resolve(op.Id), op.Value); break;
            case "setChildIndex": SetChildIndex(AsControl(Resolve(op.Id)), op.Index ?? throw new DesignerEditException("The edit needs 'index'.")); break;
            case "sendToBack": AsControl(Resolve(op.Id)).SendToBack(); break;
            default: throw new DesignerEditException($"Unknown edit '{op.Op}'.");
        }
    }

    private static void SetStyles(object target, string prop, string[] values, string?[]? ids)
    {
        bool columns = prop switch
        {
            "ColumnStyles" or "Columns" => true,
            "RowStyles" or "Rows" => false,
            _ => throw new DesignerEditException($"'{prop}' is not ColumnStyles or RowStyles."),
        };
        SetTracks(AsTable(target), columns, values, ids);
    }

    private static string Required(string? value, string name) =>
        value ?? throw new DesignerEditException($"The edit needs '{name}'.");

    private static Control AsControl(object target) =>
        target as Control ?? throw new DesignerEditException($"'{target.GetType().Name}' is not a control.");

    /// <summary>"" or the class name → the root; a field name; <c>owner.Property</c> for a nested component.</summary>
    public object Resolve(string? id)
    {
        if (string.IsNullOrEmpty(id) || id == Model.ClassName) return Root;
        var component = Model.Find(id);
        if (component != null) return component.Instance;
        int dot = id.LastIndexOf('.');
        if (dot > 0)
        {
            var owner = Resolve(id.Substring(0, dot));
            if (TypeDescriptor.GetProperties(owner)[id.Substring(dot + 1)]?.GetValue(owner) is IComponent nested) return nested;
        }
        throw new DesignerEditException($"There is no component '{id}' on the form.");
    }

    private void SetBounds(object target, DesignerOp op)
    {
        switch (target)
        {
            case Control c when ReferenceEquals(c, Root):
                c.ClientSize = new Size(op.W ?? c.ClientSize.Width, op.H ?? c.ClientSize.Height);
                break;
            case Control c:
                c.SetBounds(op.X ?? c.Left, op.Y ?? c.Top, op.W ?? c.Width, op.H ?? c.Height);
                break;
            case ToolStripItem item when op.W != null || op.H != null:
                item.Size = new Size(op.W ?? item.Width, op.H ?? item.Height);
                break;
            default:
                throw new DesignerEditException($"'{target.GetType().Name}' has no bounds to set.");
        }
    }

    /// <summary>
    /// The site of a designed component: its name, DesignMode = true, and the one service TypeDescriptor asks it for -
    /// the extender providers of the form (ToolTip, HelpProvider, ErrorProvider, a FlowLayoutPanel), so a control has
    /// "ToolTip on toolTip1" among its properties, as on the VS design surface.
    /// </summary>
    private sealed class DesignSite : ISite
    {
        private readonly IExtenderListService _extenders;

        public DesignSite(IComponent component, string name, IExtenderListService extenders) => (Component, Name, _extenders) = (component, name, extenders);
        public IComponent Component { get; }
        public IContainer? Container => null;
        public bool DesignMode => true;
        public string? Name { get; set; }
        public object? GetService(Type serviceType) => serviceType == typeof(IExtenderListService) ? _extenders : null;
    }

    /// <summary>The extender providers among the components of the open form.</summary>
    private sealed class ExtenderList : IExtenderListService
    {
        private readonly DesignSurface _surface;
        public ExtenderList(DesignSurface surface) => _surface = surface;
        public IExtenderProvider[] GetExtenderProviders() =>
            _surface._model == null ? Array.Empty<IExtenderProvider>()
                : _surface._model.Components.Select(c => c.Instance).OfType<IExtenderProvider>().Where(p => p is IComponent { Site: not null }).ToArray();
    }

    private readonly IExtenderListService _extenders;

    /// <summary>
    /// A property of the grid by the name it shows: an extender's is "ToolTip on toolTip1" (its display name - two
    /// tool tips give a control two "ToolTip" properties); anything else by its name.
    /// </summary>
    private static PropertyDescriptor? FindProperty(object target, string name)
    {
        var all = TypeDescriptor.GetProperties(target);
        foreach (PropertyDescriptor pd in all)
            if (DesignerCodeWriter.IsExtenderProperty(pd) && pd.DisplayName == name) return pd;
        var own = all[name];
        return own;
    }

    /// <summary>Extenders the grid does not list as such: the table's cells have rows of their own.</summary>
    private static bool HiddenExtender(PropertyDescriptor pd) =>
        pd.Attributes[typeof(ExtenderProvidedPropertyAttribute)] is ExtenderProvidedPropertyAttribute { Provider: TableLayoutPanel };

    private static bool IsShadowed(object target, PropertyDescriptor pd, bool isRoot) =>
        target is ToolStripItem && pd.Name == "Visible" ||
        pd.Name is "Visible" or "Enabled" && target is Control control && IsShadowable(control) && !(isRoot && pd.Name == "Visible");

    // Current Windows metadata hides the collections of the retired controls. They are
    // usable in NetForms and must remain editable when opening a legacy form.
    private bool ClassicEditorProperty(object target, string name) => target switch
    {
        Form when name == "Menu" => Model.Components.Any(c => c.Instance is MainMenu),
        Control when name == "ContextMenu" => Model.Components.Any(c => c.Instance is ContextMenu),
        Menu => name == "MenuItems",
        ToolBar => name is "Buttons" or "Appearance" or "TextAlign" or "BorderStyle",
        ToolBarButton => name is "Style" or "DropDownMenu",
        StatusBar => name == "Panels",
        StatusBarPanel => name is "Style" or "AutoSize" or "BorderStyle",
        DataGrid => name is "TableStyles" or "GridLineStyle" or "ParentRowsLabelStyle",
        DataGridTableStyle => name is "GridColumnStyles" or "GridLineStyle",
        _ => false
    };

    private static bool OwnerControlsVisibility(object target, DesignerComponent? component) =>
        component?.IsRoot == true || target is Form or TabPage or ToolStripDropDown;

    private void SetProperty(object target, string name, string? value)
    {
        var component = Model.FindByInstance(target);
        if (component?.IsRoot == true && name == "Localizable")
        {
            if (!bool.TryParse(value, out bool enabled)) throw new DesignerEditException("Localizable expects True or False.");
            Model.SetLocalizable(enabled);
            return;
        }
        if (name == "Name" && component != null)
        {
            if (component.IsRoot) throw new DesignerEditException("The form is named by its class; rename the class instead.");
            var oldName = component.Name;
            try { Model.Rename(component, value ?? ""); }
            catch (ArgumentException ex) { throw new DesignerEditException(ex.Message, ex); }
            if (oldName != null && oldName != component.Name) RenameInCode(component, oldName, component.Name!);
            // A grid column's own Name (Columns["..."]) is its name in the code, as VS keeps the two together.
            if (target is DataGridViewColumn gridColumn && (string.IsNullOrEmpty(gridColumn.Name) || gridColumn.Name == oldName)) gridColumn.Name = component.Name!;
            return;
        }

        if (IsCellProperty(target, name, out var table, out var cellControl))
        {
            SetCellProperty(table, cellControl, name, value);
            return;
        }
        if (target is TableLayoutPanel grid && SetTrackCount(grid, name, value)) return;
        if (target is DataGridViewColumn column && name == "ColumnType")
        {
            SetColumnType(column, value);
            return;
        }
        if (IsBindingProperty(name, out var bound))
        {
            SetBinding(target, bound, value);
            return;
        }

        var pd = FindProperty(target, name)
            ?? throw new DesignerEditException($"'{target.GetType().Name}' has no property '{name}'.");
        if (name == "Visible" && OwnerControlsVisibility(target, component))
            throw new DesignerEditException("The owner controls the visibility of this component.");
        if (component != null && IsShadowed(target, pd, component.IsRoot))
        {
            if (!bool.TryParse(value, out var flag)) throw new DesignerEditException($"'{value}' is not a valid value for {name}.");
            if (flag) component.RemoveShadowProperty(name);
            else component.SetShadowProperty(name, false);
            return;
        }
        if (pd.IsReadOnly) throw new DesignerEditException($"{name} is read-only.");
        if (IsDataSourceProperty(pd))
        {
            SetDataSource(target, pd, value);
            return;
        }

        object? converted;
        try { converted = Convert(pd, value); }
        catch (Exception ex) when (ex is not DesignerEditException)
        {
            throw new DesignerEditException($"'{value}' is not a valid value for {name}: {Unwrap(ex).Message}", ex);
        }
        try { pd.SetValue(target, converted); }
        catch (Exception ex) { throw new DesignerEditException($"{name} cannot be set to '{value}': {Unwrap(ex).Message}", ex); }
    }

    /// <summary>
    /// A property that points at another component of the form, picked by name: a component type, or an
    /// interface only components implement (Form.AcceptButton and CancelButton are IButtonControl).
    /// </summary>
    private static bool IsReference(Type type) =>
        typeof(IComponent).IsAssignableFrom(type) || type == typeof(IButtonControl);

    private object? Convert(PropertyDescriptor pd, string? text)
    {
        var type = pd.PropertyType;
        if (IsReference(type))
        {
            if (string.IsNullOrEmpty(text)) return null;
            var component = Resolve(text);
            if (!type.IsInstanceOfType(component)) throw new DesignerEditException($"'{text}' is not a {type.Name}.");
            return component;
        }
        if (type == typeof(string)) return text ?? "";
        if (text == null) return null;
        return pd.Converter.ConvertFromInvariantString(text);
    }

    private void ResetProperty(object target, string name)
    {
        if (name == "Localizable" && ReferenceEquals(Root, target))
        {
            Model.SetLocalizable(false);
            return;
        }
        if (IsBindingProperty(name, out var bound))
        {
            SetBinding(target, bound, null);
            return;
        }
        var component = Model.FindByInstance(target);
        if (component != null && component.RemoveShadowProperty(name)) return;
        if (IsCellProperty(target, name, out var table, out var cellControl))
        {
            // The spans go back to 1; a cell has no default to go back to.
            if (name is "ColumnSpan" or "RowSpan") SetCellProperty(table, cellControl, name, "1");
            return;
        }
        var pd = FindProperty(target, name)
            ?? throw new DesignerEditException($"'{target.GetType().Name}' has no property '{name}'.");
        if (pd.CanResetValue(target)) pd.ResetValue(target);
        else if (pd.Attributes[typeof(DefaultValueAttribute)] is DefaultValueAttribute dv && !pd.IsReadOnly) pd.SetValue(target, dv.Value);
        else throw new DesignerEditException($"{name} has no default to go back to.");
    }

    private void SetItems(object target, string name, string[] values, string?[]? ids)
    {
        var pd = TypeDescriptor.GetProperties(target)[name]
            ?? throw new DesignerEditException($"'{target.GetType().Name}' has no property '{name}'.");
        var value = pd.GetValue(target);
        if (value is IList components && ComponentElementType(components) != null)
        {
            SetComponentItems(target, components, values, ids);
            return;
        }
        switch (value)
        {
            case TreeNodeCollection nodes:
                SetNodes(nodes, values);
                return;
            case ListView.ListViewItemCollection items:
                SetListViewItems(items, values);
                return;
            case IList list when !list.IsReadOnly:
                int selected = target is ListControl control && name == "Items" ? control.SelectedIndex : -1;
                string? previous = selected >= 0 && selected < list.Count ? list[selected] as string : null;
                list.Clear();
                foreach (var v in values) list.Add(v);
                if (selected >= 0 && target is ListControl owner)
                {
                    int match = previous == null ? -1 : list.IndexOf(previous);
                    owner.SelectedIndex = match >= 0 ? match : selected < list.Count ? selected : -1;
                }
                return;
            default:
                throw new DesignerEditException($"{name} is not an editable list.");
        }
    }

    /// <summary>A collection as the lines the grid's editor shows, and how to read them.</summary>
    private static (List<string> Items, string Format) CollectionText(IList list)
    {
        switch (list)
        {
            case TreeNodeCollection nodes:
            {
                var lines = new List<string>();
                void Walk(TreeNodeCollection level, int depth)
                {
                    foreach (TreeNode node in level)
                    {
                        lines.Add(new string(' ', depth * 2) + node.Text);
                        Walk(node.Nodes, depth + 1);
                    }
                }
                Walk(nodes, 0);
                return (lines, "tree");
            }
            case ListView.ListViewItemCollection items:
                return (items.Cast<ListViewItem>()
                    .Select(i => string.Join(" | ", i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text))).ToList(), "columns");
            case var _ when ComponentElementType(list) != null:
                return (list.Cast<object>().Select(ItemText).ToList(), "components");
            default:
                return (list.Cast<object?>().Select(o => o?.ToString() ?? "").ToList(), "lines");
        }
    }

    // --- collections of components: TabPages, tool strip items, columns -----------------------------

    /// <summary>
    /// The kind of component a collection holds when the designer edits its elements as components of
    /// the form (a tab page, a menu item, a column), as VS's collection editors do; null for any other list.
    /// </summary>
    private static Type? ComponentElementType(IList list) => list switch
    {
        TabControl.TabPageCollection => typeof(TabPage),
        ToolStripItemCollection => typeof(ToolStripItem),
        ListView.ColumnHeaderCollection => typeof(ColumnHeader),
        DataGridViewColumnCollection => typeof(DataGridViewColumn),
        GridTableStylesCollection => typeof(DataGridTableStyle),
        GridColumnStylesCollection => typeof(DataGridColumnStyle),
        ToolBar.ToolBarButtonCollection => typeof(ToolBarButton),
        StatusBar.StatusBarPanelCollection => typeof(StatusBarPanel),
        Menu.MenuItemCollection => typeof(MenuItem),
        _ => null,
    };

    /// <summary>What the collection editor shows for an element: its caption, "-" for a separator.</summary>
    private static string ItemText(object item) => item switch
    {
        ToolStripSeparator => "-",
        ToolStripItem i => i.Text ?? "",
        ColumnHeader h => h.Text ?? "",
        DataGridViewColumn c => c.HeaderText ?? "",
        DataGridTableStyle table => table.MappingName,
        DataGridColumnStyle column => column.HeaderText,
        ToolBarButton button => button.Text,
        StatusBarPanel panel => panel.Text,
        MenuItem menu => menu.Text,
        Control c => c.Text ?? "",
        _ => item.ToString() ?? "",
    };

    private static void SetItemText(object item, string text)
    {
        switch (item)
        {
            case ToolStripSeparator: break;
            case ToolStripItem i: i.Text = text; break;
            case ColumnHeader h: h.Text = text; break;
            case DataGridViewColumn c: c.HeaderText = text; break;
            case DataGridTableStyle table: table.MappingName = text; break;
            case DataGridColumnStyle column: column.HeaderText = text; break;
            case ToolBarButton button: button.Text = text; break;
            case StatusBarPanel panel: panel.Text = text; break;
            case MenuItem menu: menu.Text = text; break;
            case Control c: c.Text = text; break;
        }
    }

    /// <summary>The type a new element of the collection is created as: what VS's collection editor adds first.</summary>
    private static Type NewElementType(object owner, IList list, string text) => list switch
    {
        TabControl.TabPageCollection => typeof(TabPage),
        ToolStripItemCollection when text.Trim() == "-" => typeof(ToolStripSeparator),
        ToolStripItemCollection => owner switch
        {
            StatusStrip => typeof(ToolStripStatusLabel),
            MenuStrip or ToolStripDropDown or ToolStripDropDownItem => typeof(ToolStripMenuItem),
            _ => typeof(ToolStripButton),
        },
        ListView.ColumnHeaderCollection => typeof(ColumnHeader),
        DataGridViewColumnCollection => typeof(DataGridViewTextBoxColumn),
        GridTableStylesCollection => typeof(DataGridTableStyle),
        GridColumnStylesCollection => typeof(DataGridTextBoxColumn),
        ToolBar.ToolBarButtonCollection => typeof(ToolBarButton),
        StatusBar.StatusBarPanelCollection => typeof(StatusBarPanel),
        Menu.MenuItemCollection => typeof(MenuItem),
        _ => throw new DesignerEditException("The designer cannot add elements to this collection."),
    };

    /// <summary>
    /// The item types VS offers for a strip's Items (its "Add" drop-down): a menu takes menu items, combo boxes and
    /// text boxes (and separators below the top level); a tool strip every kind of item; a status strip labels,
    /// progress bars and drop-down and split buttons. The first is what a plain new line becomes.
    /// </summary>
    internal static Type[] NewItemTypes(object owner) => owner switch
    {
        DataGridTableStyle => new[] { typeof(DataGridTextBoxColumn), typeof(DataGridBoolColumn) },
        MenuStrip => new[] { typeof(ToolStripMenuItem), typeof(ToolStripComboBox), typeof(ToolStripTextBox) },
        ToolStripDropDown or ToolStripDropDownItem => new[] { typeof(ToolStripMenuItem), typeof(ToolStripComboBox), typeof(ToolStripSeparator), typeof(ToolStripTextBox) },
        StatusStrip => new[] { typeof(ToolStripStatusLabel), typeof(ToolStripProgressBar), typeof(ToolStripDropDownButton), typeof(ToolStripSplitButton) },
        ToolStrip => new[]
        {
            typeof(ToolStripButton), typeof(ToolStripLabel), typeof(ToolStripSplitButton), typeof(ToolStripDropDownButton),
            typeof(ToolStripSeparator), typeof(ToolStripComboBox), typeof(ToolStripTextBox), typeof(ToolStripProgressBar),
        },
        _ => Type.EmptyTypes,
    };

    /// <summary>
    /// The elements of a component collection, in the order given: <paramref name="ids"/> names the
    /// element each line stands for (its name, <c>#index</c> for one without a name, null or "" for a
    /// new one), <paramref name="values"/> their captions.
    /// An element left out is removed from the form with everything in it (a tab page's controls); a new
    /// one gets the name VS gives it (<c>tabPage3</c>) and the caption typed, or its name when that is empty.
    /// Without ids (a plain list of captions), each line keeps the element that already reads the same.
    /// </summary>
    private void SetComponentItems(object owner, IList list, string[] values, string?[]? ids)
    {
        if (ids != null && ids.Length != values.Length) throw new DesignerEditException("The edit needs one id for each value.");
        var old = list.Cast<object>().ToList();
        var byText = old.GroupBy(ItemText).ToDictionary(g => g.Key, g => new Queue<object>(g));
        var used = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var wanted = new List<(object? Item, string Text)>();
        var newTypes = new Dictionary<int, Type>();
        for (int i = 0; i < values.Length; i++)
        {
            var text = values[i] ?? "";
            object? item = null;
            if (ids != null)
            {
                var id = ids[i];
                if (id is ['+', ..])
                {
                    // "+ToolStripComboBox": a new element of that type (VS's drop-down of item types).
                    newTypes[wanted.Count] = NewItemTypes(owner).FirstOrDefault(t => t.Name == id[1..])
                        ?? throw new DesignerEditException($"A {id[1..]} cannot go into this collection: pick one of {string.Join(", ", NewItemTypes(owner).Select(t => t.Name))}.");
                }
                else if (!string.IsNullOrEmpty(id))
                {
                    // "#2": the element that was third, for one the file declares inline (it has no name yet).
                    item = id[0] == '#' && int.TryParse(id.AsSpan(1), out int at) && at >= 0 && at < old.Count ? old[at] : Resolve(id);
                    if (!old.Contains(item)) throw new DesignerEditException($"'{id}' is not in this collection.");
                }
            }
            else
            {
                if (text.Trim().Length == 0) continue;
                if (byText.TryGetValue(text, out var same)) while (same.TryDequeue(out var candidate)) if (used.Add(candidate)) { item = candidate; break; }
            }
            if (item != null && ids != null && !used.Add(item)) throw new DesignerEditException($"'{ids[i]}' is listed twice.");
            wanted.Add((item, text));
        }

        // What is gone goes first, with its children and the references to it.
        foreach (var item in old.Where(o => !used.Contains(o)).ToList()) Remove(item);

        for (int i = 0; i < wanted.Count; i++)
        {
            var (item, text) = wanted[i];
            if (item == null)
            {
                var type = newTypes.TryGetValue(i, out var picked) ? picked : NewElementType(owner, list, text);
                IComponent instance;
                try { instance = (IComponent)Activator.CreateInstance(type)!; }
                catch (Exception ex) { throw new DesignerEditException($"Creating a {type.Name} failed: {Unwrap(ex).Message}", ex); }
                var component = Model.AddComponent(instance);
                list.Insert(Math.Min(i, list.Count), instance);
                InitializeNew(instance, component, owner);
                if (text.Trim().Length > 0 && instance is not ToolStripSeparator) SetItemText(instance, text);
                wanted[i] = (instance, text);
                continue;
            }
            if (list.IndexOf(item) != i)
            {
                list.Remove(item);
                list.Insert(i, item);
            }
            if (ItemText(item) != text && item is not ToolStripSeparator) SetItemText(item, text);
        }

        if (owner is TabControl tabs)
        {
            // VS numbers the pages in their order.
            for (int i = 0; i < tabs.TabPages.Count; i++) tabs.TabPages[i].TabIndex = i;
            if (tabs.SelectedIndex < 0 && tabs.TabCount > 0) tabs.SelectedIndex = 0;
        }
    }

    /// <summary>
    /// Tree nodes from indented lines (two spaces a level). A node whose text and place are unchanged is
    /// kept as it was (its name, image, check state); a new one is named after its text, as VS names
    /// the nodes its editor adds after their text.
    /// </summary>
    private static void SetNodes(TreeNodeCollection nodes, string[] lines)
    {
        var parsed = new List<(int Depth, string Text)>();
        foreach (var raw in lines)
        {
            if (raw.Trim().Length == 0) continue;
            int indent = raw.Length - raw.TrimStart(' ').Length;
            int depth = indent / 2;
            if (depth > (parsed.Count == 0 ? 0 : parsed[^1].Depth + 1))
                throw new DesignerEditException($"'{raw.Trim()}' is indented deeper than a child of the line above.");
            parsed.Add((depth, raw.Trim()));
        }

        int index = 0;
        void Fill(TreeNodeCollection level, int depth)
        {
            var old = level.Cast<TreeNode>().ToList();
            level.Clear();
            int i = 0;
            while (index < parsed.Count && parsed[index].Depth == depth)
            {
                var text = parsed[index++].Text;
                var node = i < old.Count && old[i].Text == text ? old[i] : new TreeNode(text) { Name = text };
                level.Add(node);
                i++;
                Fill(node.Nodes, depth + 1);
            }
        }
        Fill(nodes, 0);
    }

    /// <summary>ListView items from lines of sub-items separated by '|'; an item whose line is unchanged is kept.</summary>
    private static void SetListViewItems(ListView.ListViewItemCollection items, string[] lines)
    {
        // Several items may read the same: each line takes the next unused one.
        var keep = items.Cast<ListViewItem>()
            .GroupBy(i => string.Join(" | ", i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text)))
            .ToDictionary(g => g.Key, g => new Queue<ListViewItem>(g));
        items.Clear();
        foreach (var line in lines.Where(l => l.Trim().Length > 0))
        {
            var parts = line.Split('|').Select(p => p.Trim()).ToArray();
            var normal = string.Join(" | ", parts);
            if (keep.TryGetValue(normal, out var same) && same.TryDequeue(out var item)) items.Add(item);
            else items.Add(parts.Length == 1 ? new ListViewItem(parts[0]) : new ListViewItem(parts));
        }
    }

    /// <summary>
    /// A renamed component takes its references in the form's code along, and the handlers named after
    /// it (<c>button1_Click</c> → <c>okButton_Click</c>, wherever else they are bound), when the code
    /// declares them and the new name is free.
    /// </summary>
    private void RenameInCode(DesignerComponent component, string oldName, string newName)
    {
        var renames = new Dictionary<string, string>(StringComparer.Ordinal) { [oldName] = newName };
        if (CompanionSource == null) return;
        foreach (var e in component.Events)
        {
            if (!e.HandlerName.StartsWith(oldName + "_", StringComparison.Ordinal) || renames.ContainsKey(e.HandlerName)) continue;
            var handler = newName + e.HandlerName.Substring(oldName.Length);
            if (!CodeRenamer.Declares(CompanionSource, Model.ClassName, e.HandlerName)) continue;
            if (Model.Events.Any(b => b.HandlerName == handler) || CodeRenamer.Declares(CompanionSource, Model.ClassName, handler)) continue;
            renames[e.HandlerName] = handler;
        }
        foreach (var (from, to) in renames)
            if (from != oldName) Model.RenameHandler(from, to);
        CompanionSource = CodeRenamer.Rename(CompanionSource, Source, Model.ClassName, renames);
    }

    private void SetEvent(object target, string eventName, string? handler)
    {
        var component = Model.FindByInstance(target)
            ?? throw new DesignerEditException("Only components of the form have events the designer can bind.");
        if (string.IsNullOrEmpty(handler))
        {
            Model.UnbindEvent(component, eventName);
            return;
        }
        try { Model.BindEvent(component, eventName, handler); }
        catch (ArgumentException ex) { throw new DesignerEditException(ex.Message, ex); }

        if (CompanionSource == null) return;
        var delegateType = TypeDescriptor.GetEvents(target)[eventName]?.EventType;
        if (delegateType == null) return;
        CompanionSource = EventHandlerWriter.EnsureHandler(CompanionSource, Model.ClassName, handler, delegateType, out bool created, out int line);
        _lastHandler = new DesignerHandlerLocation { File = CompanionPath ?? "", Method = handler, Line = line, Created = created };
    }

    // --- adding and removing ---------------------------------------------------------------------

    private void Add(DesignerOp op)
    {
        var type = DesignerToolbox.ResolveType(Required(op.Type, "type"), _libraries)
            ?? throw new DesignerEditException($"'{op.Type}' is not a component the designer knows.");
        IComponent instance;
        try { instance = (IComponent)Activator.CreateInstance(type)!; }
        catch (Exception ex) { throw new DesignerEditException($"Creating a {type.Name} failed: {Unwrap(ex).Message}", ex); }

        if (instance is WebBrowser browser) browser.IsPreview = true;
        if (instance is AxHost activeX) activeX.IsPreview = true;
        DesignerComponent component;
        try { component = Model.AddComponent(instance, string.IsNullOrEmpty(op.Id) ? null : op.Id); }
        catch (ArgumentException ex) { throw new DesignerEditException(ex.Message, ex); }

        // A form among the components (a PrintPreviewDialog) is top-level: it goes to the tray, as a drop-down does.
        var parent = instance is Control and not ToolStripDropDown and not Form || op.Parent != null ? Resolve(op.Parent) : null;
        Place(instance, parent, op);
        InitializeNew(instance, component, parent);
    }

    /// <summary>Puts a new component where it belongs: a control into its container (on top, as VS does), an item into its strip or menu.</summary>
    private void Place(IComponent instance, object? parent, DesignerOp op)
    {
        switch (instance)
        {
            case TabPage page:
                if (parent is not TabControl tabs) throw new DesignerEditException("A TabPage goes into a TabControl.");
                page.TabIndex = tabs.TabPages.Count;
                tabs.TabPages.Add(page);
                break;
            case ToolStripDropDown:
            case Form:
                break; // the component tray (a top-level form cannot go into Controls)
            case Control control:
                var container = parent as Control ?? throw new DesignerEditException("A control needs a container.");
                if (container is TabControl) throw new DesignerEditException("Only tab pages go directly into a TabControl; drop the control on a page.");
                if (container is SplitContainer) throw new DesignerEditException("Drop the control into one of the SplitContainer's panels.");
                CheckStripPanel(container, control);
                control.TabIndex = container.Controls.Count;
                if (container is ToolStripPanel panel)
                {
                    JoinStripPanel(panel, (ToolStrip)control, op.X, op.Y);
                    break;
                }
                if (container is TableLayoutPanel table)
                {
                    // A table places by cell: the one the drop was on, or the first free one.
                    PlaceInTable(table, control, op, atTop: true);
                    break;
                }
                if (container is FlowLayoutPanel flow)
                {
                    // A flow places by order: where the drop was, or at the end (VS appends; first in Controls is first in the flow).
                    PlaceInFlow(flow, control, op.Index);
                    if (op.W != null || op.H != null) control.Size = new Size(op.W ?? control.Width, op.H ?? control.Height);
                    break;
                }
                container.Controls.Add(control);
                container.Controls.SetChildIndex(control, 0);
                control.SetBounds(op.X ?? control.Left, op.Y ?? control.Top, op.W ?? control.Width, op.H ?? control.Height);
                break;
            case ToolStripItem item:
                switch (parent)
                {
                    case ToolStrip strip: strip.Items.Add(item); break;
                    case ToolStripDropDownItem owner: owner.DropDownItems.Add(item); break;
                    default: throw new DesignerEditException("A tool strip item goes into a ToolStrip, a MenuStrip, a StatusStrip or a menu item.");
                }
                break;
            case ToolBarButton button:
                (parent as ToolBar ?? throw new DesignerEditException("Select a ToolBar for this button.")).Buttons.Add(button);
                break;
            case StatusBarPanel statusPanel:
                (parent as StatusBar ?? throw new DesignerEditException("Select a StatusBar for this panel.")).Panels.Add(statusPanel);
                break;
            case MenuItem menuItem:
                (parent as Menu ?? throw new DesignerEditException("Select a menu for this item.")).MenuItems.Add(menuItem);
                break;
            case DataGridTableStyle tableStyle:
                (parent as DataGrid ?? throw new DesignerEditException("Select a DataGrid for this table style.")).TableStyles.Add(tableStyle);
                break;
            case DataGridColumnStyle columnStyle:
                (parent as DataGridTableStyle ?? throw new DesignerEditException("Select a DataGridTableStyle for this column.")).GridColumnStyles.Add(columnStyle);
                break;
            case ColumnHeader header:
                (parent as ListView ?? throw new DesignerEditException("A ColumnHeader goes into a ListView.")).Columns.Add(header);
                break;
            case DataGridViewColumn column:
                (parent as DataGridView ?? throw new DesignerEditException("A column goes into a DataGridView.")).Columns.Add(column);
                break;
        }
    }

    /// <summary>What the VS designers set on a component they have just created (ControlDesigner.InitializeNewComponent and friends).</summary>
    private void InitializeNew(IComponent instance, DesignerComponent component, object? parent)
    {
        var name = component.Name!;
        switch (instance)
        {
            case TabPage page:
                page.Text = name;
                page.Padding = new Padding(3);
                page.UseVisualStyleBackColor = true;
                break;
            case TabControl tabs:
                for (int i = 0; i < 2; i++)
                {
                    var page = new TabPage();
                    var pageComponent = Model.AddComponent(page);
                    Place(page, tabs, new DesignerOp());
                    InitializeNew(page, pageComponent, tabs);
                }
                break;
            case ButtonBase button:
                button.Text = name;
                button.UseVisualStyleBackColor = true;
                if (button is CheckBox or RadioButton) button.AutoSize = true;
                break;
            case Label label:
                label.Text = name;
                label.AutoSize = true;
                break;
            case GroupBox group:
                group.Text = name;
                break;
            case ToolStripContainer container:
                container.Text = name;
                break;
            case DataGridViewColumn column:
                // DataGridViewColumnCollectionEditor: the column's Name is its name in the code (Columns["Column1"]).
                column.Name = name;
                break;
            case TableLayoutPanel table:
                InitializeTable(table);
                break;
            case ErrorProvider provider when Root is ContainerControl root:
                // ErrorProvider.Site does this through IDesignerHost.RootComponent in VS.
                provider.ContainerControl = root;
                break;
            case BindingNavigator navigator:
                // BindingNavigatorDesigner.InitializeNewComponent: the standard items, each a component of the form
                // under the name AddStandardItems gave it (bindingNavigatorMoveFirstItem, ...).
                navigator.AddStandardItems();
                foreach (ToolStripItem item in navigator.Items)
                {
                    string? itemName = item.Name;
                    Model.AddComponent(item, !string.IsNullOrEmpty(itemName) && Model.Find(itemName) == null ? itemName : null);
                }
                break;
            case MenuStrip menu when Root is Form form && form.MainMenuStrip == null:
                form.MainMenuStrip = menu;
                break;
            case ToolStripItem item and not ToolStripSeparator and not ToolStripControlHost:
                item.Text = name;
                break;
        }
    }

    private void Remove(object target)
    {
        if (ReferenceEquals(target, Root)) throw new DesignerEditException("The form itself cannot be removed.");
        var removed = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Collect(target, removed);

        switch (target)
        {
            case Control control: control.Parent?.Controls.Remove(control); break;
            case ToolStripItem item: item.Owner?.Items.Remove(item); break;
            case ToolBarButton button: button.Parent?.Buttons.Remove(button); break;
            case StatusBarPanel panel: panel.Parent?.Panels.Remove(panel); break;
            case MenuItem menu: menu.Parent?.MenuItems.Remove(menu); break;
            case DataGridTableStyle table: table.DataGrid?.TableStyles.Remove(table); break;
            case DataGridColumnStyle style: style.DataGridTableStyle?.GridColumnStyles.Remove(style); break;
            case ColumnHeader header: header.ListView?.Columns.Remove(header); break;
            case DataGridViewColumn column: column.DataGridView?.Columns.Remove(column); break;
        }

        foreach (var c in Model.Components.Where(c => removed.Contains(c.Instance)).ToList())
            Model.RemoveComponent(c);

        // Nothing may keep pointing at what is gone (MainMenuStrip, a control's ContextMenuStrip, AcceptButton).
        foreach (var c in Model.Components.Append(Model.Root))
        {
            foreach (PropertyDescriptor pd in TypeDescriptor.GetProperties(c.Instance))
            {
                if (pd.IsReadOnly || !IsReference(pd.PropertyType)) continue;
                object? value;
                try { value = pd.GetValue(c.Instance); }
                catch (Exception) { continue; }
                if (value != null && removed.Contains(value)) pd.SetValue(c.Instance, null);
            }
        }
    }

    /// <summary>The target and everything that goes with it: child controls, strip items, menu items, columns.</summary>
    private static void Collect(object target, HashSet<object> into)
    {
        if (!into.Add(target)) return;
        if (target is Control control)
            foreach (Control child in control.Controls) Collect(child, into);
        if (target is ToolStrip strip)
            foreach (ToolStripItem item in strip.Items) Collect(item, into);
        if (target is ToolStripDropDownItem { HasDropDownItems: true } menu)
            foreach (ToolStripItem item in menu.DropDownItems) Collect(item, into);
        if (target is ListView list)
            foreach (ColumnHeader header in list.Columns) Collect(header, into);
        if (target is DataGridView grid)
            foreach (DataGridViewColumn column in grid.Columns) Collect(column, into);
        if (target is ToolBar tools)
            foreach (ToolBarButton button in tools.Buttons) Collect(button, into);
        if (target is StatusBar status)
            foreach (StatusBarPanel panel in status.Panels) Collect(panel, into);
        if (target is Menu classicMenu)
            foreach (MenuItem item in classicMenu.MenuItems) Collect(item, into);
        if (target is DataGrid classicGrid)
            foreach (DataGridTableStyle table in classicGrid.TableStyles) Collect(table, into);
        if (target is DataGridTableStyle style)
            foreach (DataGridColumnStyle column in style.GridColumnStyles) Collect(column, into);
    }

    private void SetParent(object target, object parent, DesignerOp op)
    {
        var control = AsControl(target);
        var container = AsControl(parent);
        if (ReferenceEquals(control, container) || IsAncestor(control, container))
            throw new DesignerEditException("A control cannot be put inside itself.");
        if (container is TabControl or SplitContainer) throw new DesignerEditException($"A control cannot go directly into a {container.GetType().Name}.");
        CheckStripPanel(container, control);
        if (container is ToolStripPanel panel)
        {
            JoinStripPanel(panel, (ToolStrip)control, op.X, op.Y);
            return;
        }
        if (ReferenceEquals(control.Parent, container) && container is TableLayoutPanel)
        {
            if (op.Column != null || op.Row != null) MoveToCell(control, op.Column ?? ((TableLayoutPanel)container).GetColumn(control), op.Row ?? ((TableLayoutPanel)container).GetRow(control));
            return;
        }
        if (ReferenceEquals(control.Parent, container) && container is FlowLayoutPanel)
        {
            if (op.Index != null) MoveInFlow(control, op.Index.Value);
            return;
        }
        control.Parent?.Controls.Remove(control);
        if (container is TableLayoutPanel table)
        {
            PlaceInTable(table, control, new DesignerOp { Column = op.Column, Row = op.Row }, atTop: true);
            return;
        }
        if (container is FlowLayoutPanel flow)
        {
            PlaceInFlow(flow, control, op.Index);
            return;
        }
        container.Controls.Add(control);
        container.Controls.SetChildIndex(control, 0);
        control.Location = new Point(op.X ?? control.Left, op.Y ?? control.Top);
    }

    /// <summary>A ToolStripContainer takes controls only in its panels: tool strips at the sides, the rest in the middle.</summary>
    private static void CheckStripPanel(Control container, Control control)
    {
        if (container is ToolStripContainer)
            throw new DesignerEditException("Drop the control into the ToolStripContainer's ContentPanel, or a tool strip into one of its side panels.");
        if (container is ToolStripPanel && control is not ToolStrip or ToolStripDropDown)
            throw new DesignerEditException("A ToolStripPanel holds tool strips (ToolStrip, MenuStrip, StatusStrip) only.");
    }

    /// <summary>
    /// A strip dropped into a ToolStripPanel: undocked, as VS's ToolStripPanelDesigner leaves it (Dock = None is written),
    /// and joined to the row at the drop point - a new row past the last one.
    /// </summary>
    private static void JoinStripPanel(ToolStripPanel panel, ToolStrip strip, int? x, int? y)
    {
        strip.Dock = DockStyle.None;
        panel.Join(strip, new Point(x ?? 0, y ?? 0));
    }

    /// <summary>
    /// The Document Outline's order (decision 185): a control's place among its siblings, 0 the front-most - the
    /// docking order and, in a FlowLayoutPanel, the flow's order (Controls.SetChildIndex, as VS's outline does).
    /// </summary>
    private static void SetChildIndex(Control control, int index)
    {
        var parent = control.Parent ?? throw new DesignerEditException("The control is not in a container.");
        if (parent is SplitContainer or ToolStripContainer) throw new DesignerEditException($"The parts of a {parent.GetType().Name} keep their order.");
        parent.Controls.SetChildIndex(control, Math.Clamp(index, 0, parent.Controls.Count - 1));
    }

    private static bool IsAncestor(Control ancestor, Control control)
    {
        for (var c = control.Parent; c != null; c = c.Parent)
            if (ReferenceEquals(c, ancestor)) return true;
        return false;
    }

    private static Exception Unwrap(Exception ex)
    {
        while (ex is System.Reflection.TargetInvocationException { InnerException: { } inner }) ex = inner;
        return ex;
    }

    // --- what the client sees ----------------------------------------------------------------------

    /// <summary>The canvas and where everything is on it.</summary>
    public DesignerView Render()
    {
        Settle(Root);
        var size = Root.ClientSize;
        var view = new DesignerView
        {
            ClassName = Model.ClassName,
            Language = Model.IsLocalizable ? Language : null,
            Languages = Model.IsLocalizable ? s_languages.Value : null,
            RootType = Model.RootType.FullName ?? Model.RootType.Name,
            Text = Root.Text,
            Width = size.Width,
            Height = size.Height,
            CanUndo = CanUndo,
            CanRedo = CanRedo,
            Handler = _lastHandler,
            Select = _pasted,
        };
        _lastHandler = null;
        _pasted = null;

        using (var bitmap = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height)))
        {
            if (size.Width > 0 && size.Height > 0) Root.DrawToBitmap(bitmap, new Rectangle(Point.Empty, size));
            using var png = new MemoryStream();
            bitmap.Save(png, ImageFormat.Png);
            view.Png = System.Convert.ToBase64String(png.ToArray());
        }

        var ids = Ids();
        Walk(Root, "", ids, view.Items);
        AddDropDowns(view, ids);
        foreach (var c in Model.Components)
        {
            if (c.Name == null || c.Instance is not IComponent) continue;
            // A form among the components (a PrintPreviewDialog) is a tray component, as in VS.
            bool onSurface = c.Instance is Control and not ToolStripDropDown and not Form || c.Instance is ToolStripItem or ColumnHeader or DataGridViewColumn;
            if (c.Instance is ToolBarButton or StatusBarPanel) onSurface = view.Items.Any(item => item.Id == c.Name);
            if (!onSurface) view.Tray.Add(new DesignerTrayItem { Id = c.Name, Type = c.Type.FullName ?? c.Type.Name });
        }
        return view;
    }

    /// <summary>Every object the client can address, by id: components, and the nested ones (SplitContainer.Panel1).</summary>
    private Dictionary<object, string> Ids()
    {
        var ids = new Dictionary<object, string>(ReferenceEqualityComparer.Instance) { [Root] = "" };
        foreach (var c in Model.Components)
            if (c.Name != null) ids[c.Instance] = c.Name;
        foreach (var (owner, ownerId) in ids.ToList())
        {
            foreach (PropertyDescriptor pd in TypeDescriptor.GetProperties(owner))
            {
                if (pd.SerializationVisibility != DesignerSerializationVisibility.Content) continue;
                object? value;
                try { value = pd.GetValue(owner); }
                catch (Exception) { continue; }
                if (value is IComponent nested and not ICollection && !ids.ContainsKey(nested))
                    ids[nested] = (ownerId.Length == 0 ? Model.ClassName : ownerId) + "." + pd.Name;
            }
        }
        return ids;
    }

    private void Walk(Control parent, string parentId, Dictionary<object, string> ids, List<DesignerViewItem> into)
    {
        // Paint order: the back of the z-order first, so the client can hit-test from the end.
        for (int i = parent.Controls.Count - 1; i >= 0; i--)
        {
            var child = parent.Controls[i];
            if (!ids.TryGetValue(child, out var id)) continue; // a part of a control (ComboBox's edit box)
            bool nested = !Model.Components.Any(c => ReferenceEquals(c.Instance, child));
            var origin = parent.PointToForm(child.Location);
            var item = new DesignerViewItem
            {
                Id = id,
                Type = child.GetType().FullName ?? child.GetType().Name,
                Parent = parentId,
                Kind = nested ? "nested" : "control",
                X = origin.X,
                Y = origin.Y,
                W = child.Width,
                H = child.Height,
                Left = child.Left,
                Top = child.Top,
                ClientX = child.PointToForm(Point.Empty).X,
                ClientY = child.PointToForm(Point.Empty).Y,
                Visible = VisibleOnCanvas(child),
                Container = child is Panel or GroupBox or ToolStripPanel,
                Strips = child is ToolStripPanel,
                Strip = child is ToolStrip and not ToolStripDropDown,
                // In a table a control moves from cell to cell, docked to fill its cell or not.
                Movable = !nested && child is not TabPage && (child.Dock == DockStyle.None || parent is TableLayoutPanel),
                // An auto-sized label or check box follows its text; an AutoSize button only grows (GrowOnly).
                Resizable = !nested && child is not TabPage && child.Dock != DockStyle.Fill
                    && !(child.LayoutAutoSize && child.AutoSizeModeCore == AutoSizeMode.GrowAndShrink),
                Dock = child.Dock.ToString(),
                Anchor = child.Anchor.ToString(),
                TabIndex = child.TabIndex,
                Margin = new[] { child.Margin.Left, child.Margin.Top, child.Margin.Right, child.Margin.Bottom },
                Padding = new[] { child.Padding.Left, child.Padding.Top, child.Padding.Right, child.Padding.Bottom },
            };
            if (child is TableLayoutPanel table) item.Table = TableView(table);
            if (!nested) item.SmartTag = SmartTagFor(child);
            if (child is SplitContainer split && !split.IsSplitterFixed && !split.Panel1Collapsed && !split.Panel2Collapsed)
            {
                // Dragged on the canvas as in VS's SplitContainerDesigner: the client sends the new SplitterDistance.
                var bar = split.SplitterRectangle;
                item.Splitter = new[] { origin.X + bar.X, origin.Y + bar.Y, bar.Width, bar.Height };
                item.SplitterVertical = split.Orientation == Orientation.Vertical;
            }
            if (child is FlowLayoutPanel flowPanel) item.Flow = flowPanel.FlowDirection.ToString();
            if (parent is FlowLayoutPanel && !nested) item.FlowIndex = parent.Controls.GetChildIndex(child);
            if (parent is TableLayoutPanel cells && !nested)
            {
                var cell = cells.GetPositionFromControl(child);
                item.Cell = new[] { cell.Column, cell.Row, cells.GetColumnSpan(child), cells.GetRowSpan(child) };
            }
            if (child is TabControl tabs)
            {
                // The tab headers, so a click on one can bring its page to the front, as in VS.
                item.SelectedIndex = tabs.SelectedIndex;
                item.Tabs = new List<int[]>();
                for (int t = 0; t < tabs.TabCount; t++)
                {
                    var r = tabs.GetTabRect(t);
                    item.Tabs.Add(new[] { origin.X + r.X, origin.Y + r.Y, r.Width, r.Height });
                }
            }
            into.Add(item);
            AddColumnHeaders(child, id, ids, into);

            if (child is ToolStrip strip)
            {
                foreach (ToolStripItem stripItem in strip.Items)
                {
                    if (!ids.TryGetValue(stripItem, out var itemId)) continue;
                    var b2 = stripItem.Bounds;
                    into.Add(new DesignerViewItem
                    {
                        Id = itemId,
                        Type = stripItem.GetType().FullName ?? stripItem.GetType().Name,
                        Parent = id,
                        Kind = "item",
                        X = origin.X + b2.X,
                        Y = origin.Y + b2.Y,
                        W = b2.Width,
                        H = b2.Height,
                        Left = b2.X,
                        Top = b2.Y,
                        Visible = VisibleOnCanvas(child) && stripItem.Placement == ToolStripItemPlacement.Main,
                        HasDropDown = stripItem is ToolStripDropDownItem { HasDropDownItems: true },
                    });
                }
            }
            Walk(child, id, ids, into);
        }
    }

    /// <summary>Shown on the canvas: visible itself and all the way up - but not counting the root, which is never shown as a window.</summary>
    private bool VisibleOnCanvas(Control control)
    {
        for (var c = control; c != null && !ReferenceEquals(c, Root); c = c.Parent)
            if (!c.VisibleOwn) return false;
        return true;
    }

    // --- property grid and events ------------------------------------------------------------------

    /// <summary>The property grid of one component: browsable properties, by category, as the VS grid lists them.</summary>
    public List<DesignerPropertyRow> GetProperties(string? id)
    {
        var target = Resolve(id);
        var component = Model.FindByInstance(target);
        var rows = new List<DesignerPropertyRow>();
        if (component is { IsRoot: false } && target is Control or ToolStripItem or DataGridViewColumn or ColumnHeader
            or ToolBarButton or StatusBarPanel or Menu or DataGridTableStyle or DataGridColumnStyle)
            rows.Add(new DesignerPropertyRow { Name = "Name", Category = "Design", Description = "Indicates the name used in code to identify the object.", Type = "String", Value = component.Name, Editor = "text", Modified = true });

        foreach (PropertyDescriptor pd in TypeDescriptor.GetProperties(target))
        {
            if (!pd.IsBrowsable && !ClassicEditorProperty(target, pd.Name)) continue;
            if (pd.Name == "Name" || HiddenExtender(pd)) continue;
            bool extender = DesignerCodeWriter.IsExtenderProperty(pd);
            object? value;
            try { value = pd.GetValue(target); }
            catch (Exception) { continue; }
            var row = new DesignerPropertyRow
            {
                // "ToolTip on toolTip1", as the VS grid names what a provider gives.
                Name = extender ? pd.DisplayName : pd.Name,
                Category = pd.Category,
                Description = pd.Description,
                Type = pd.PropertyType.Name,
                ReadOnly = pd.IsReadOnly,
            };

            // Never open a window or change the active tab from the property inspector.
            if (pd.Name == "Visible" && OwnerControlsVisibility(target, component))
            {
                row.ReadOnly = true;
                row.Editor = "readonly";
                row.Value = (component?.IsRoot == true || value is true).ToString();
                rows.Add(row);
                continue;
            }
            if (component != null && IsShadowed(target, pd, component.IsRoot))
            {
                bool shadow = !component.ShadowProperties.TryGetValue(pd.Name, out var s) || s is not false;
                row.Value = shadow ? "True" : "False";
                row.Editor = "bool";
                row.Modified = !shadow;
                rows.Add(row);
                continue;
            }

            try { row.Modified = pd.ShouldSerializeValue(target); } catch (Exception) { }
            var type = Nullable.GetUnderlyingType(pd.PropertyType) ?? pd.PropertyType;
            if (!pd.IsReadOnly && type == typeof(Cursor) && value is Cursor cursor)
            {
                CursorRow(row, cursor);
                rows.Add(row);
                continue;
            }
            if (!pd.IsReadOnly && IsImageProperty(type))
            {
                ImageRow(row, value);
                rows.Add(row);
                continue;
            }
            if (target is ImageList images && pd.Name == "Images")
            {
                ImagesRow(row, images);
                rows.Add(row);
                continue;
            }
            if (ImageChoiceRow(row, target, pd, value))
            {
                rows.Add(row);
                continue;
            }
            if (IsDataSourceProperty(pd))
            {
                DataSourceRow(row, target, value);
            }
            else if (IsReference(type))
            {
                row.Editor = "component";
                row.Value = value == null ? "" : Model.FindByInstance(value)?.Name ?? "";
                row.Options = new List<string> { "" };
                var referenceType = target is ToolBarButton && pd.Name == "DropDownMenu" ? typeof(ContextMenu) : type;
                row.Options.AddRange(Model.Components.Where(c => c.Name != null && referenceType.IsInstanceOfType(c.Instance) && !ReferenceEquals(c.Instance, target)).Select(c => c.Name!));
            }
            else if (value is IList list && type != typeof(string))
            {
                row.Editor = "collection";
                (row.Items, row.ItemsFormat) = CollectionText(list);
                if (list is TreeNodeCollection treeNodes && target is TreeView tree)
                {
                    row.TreeNodes = TreeNodesOf(treeNodes);
                    TreeImages(row, tree);
                }
                if (row.ItemsFormat == "components")
                    row.ItemIds = list.Cast<object>().Select((o, i) => Model.FindByInstance(o)?.Name ?? "#" + i).ToList();
                if (list is ToolStripItemCollection or GridColumnStylesCollection)
                {
                    row.ItemTypes = list.Cast<object>().Select(o => o.GetType().Name).ToList();
                    row.NewTypes = NewItemTypes(target).Select(t => t.Name).ToList();
                }
                row.Value = $"({list.Count} items)";
            }
            else if (value is ControlBindingsCollection)
            {
                // Edited in its own category, (DataBindings), a row per bindable property (BindingRows).
                continue;
            }
            else if (pd.SerializationVisibility == DesignerSerializationVisibility.Content)
            {
                // A content object the grid cannot edit inline (DataBindings, FlatAppearance): shown, not bold unless it holds something.
                row.Editor = "readonly";
                row.Value = value is ICollection c ? $"({c.Count})" : "(" + pd.PropertyType.Name + ")";
                row.Modified = value is ICollection { Count: > 0 };
            }
            else
            {
                row.Value = Text(pd, value);
                row.Editor = pd.IsReadOnly ? "readonly"
                    : type == typeof(bool) ? "bool"
                    : type == typeof(Keys) ? "shortcut"
                    : type.IsEnum ? (type.IsDefined(typeof(FlagsAttribute), false) ? "flags" : "enum")
                    : type == typeof(Color) ? "color"
                    : type == typeof(Font) ? "font"
                    : IsNumber(type) ? "number"
                    : "text";
                if (type == typeof(Color)) ColorOptions(row);
                else if (type == typeof(Font)) row.Options = FontFamilies();
                else if (type.IsEnum && type != typeof(Keys)) row.Options = Enum.GetNames(type).ToList();
                else if (type == typeof(string) && pd.Name is "DisplayMember" or "ValueMember" or "DataMember" or "DataPropertyName") MemberOptions(row, target, pd.Name);
                else if (!pd.IsReadOnly && type != typeof(bool) && pd.Converter is not ImageKeyConverter && pd.Converter.GetStandardValuesSupported())
                {
                    var standard = pd.Converter.GetStandardValues();
                    if (standard != null && standard.Count < 200)
                    {
                        row.Options = standard.Cast<object?>().Select(v => Text(pd, v) ?? "").ToList();
                        if (row.Editor == "text" && pd.Converter.GetStandardValuesExclusive()) row.Editor = "enum";
                    }
                }
            }
            rows.Add(row);
        }
        if (component is { IsRoot: false } || target is TableLayoutPanel) TableRows(target, rows);
        if (target is DataGridViewColumn { DataGridView: not null } column) rows.Add(ColumnTypeRow(column));
        BindingRows(target, rows);
        LanguageRows(target, rows);
        return rows.OrderBy(r => r.Category, StringComparer.Ordinal).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();
    }

    private static List<string>? s_webColors, s_systemColors, s_fontFamilies;
    private static Dictionary<string, string>? s_systemSwatches;

    /// <summary>The color picker's Web and System tabs: the known colors, by kind, in KnownColor order (as VS lists them).</summary>
    private static void ColorOptions(DesignerPropertyRow row)
    {
        if (s_webColors == null)
        {
            var known = Enum.GetValues<KnownColor>().Select(Color.FromKnownColor).ToList();
            s_systemColors = known.Where(c => c.IsSystemColor).Select(c => c.Name).Distinct().ToList();
            s_systemSwatches = known.Where(c => c.IsSystemColor).GroupBy(c => c.Name).ToDictionary(g => g.Key, g => $"#{g.First().R:x2}{g.First().G:x2}{g.First().B:x2}");
            s_webColors = known.Where(c => !c.IsSystemColor).Select(c => c.Name).Distinct().ToList();
        }
        row.Options = s_webColors;
        row.SystemOptions = s_systemColors;
        row.Swatches = s_systemSwatches;
    }

    /// <summary>The installed font families, for the font picker.</summary>
    private static List<string> FontFamilies()
    {
        if (s_fontFamilies != null) return s_fontFamilies;
        try { s_fontFamilies = FontFamily.Families.Select(f => f.Name).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Take(400).ToList(); }
        catch (Exception) { s_fontFamilies = new List<string>(); }
        return s_fontFamilies;
    }

    private static string? Text(PropertyDescriptor pd, object? value)
    {
        if (value == null) return null;
        if (value is string s) return s;
        try
        {
            var converter = pd.Converter;
            if (converter.CanConvertTo(typeof(string))) return converter.ConvertToInvariantString(value);
        }
        catch (Exception) { }
        return System.Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool IsNumber(Type t) =>
        t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte) || t == typeof(float)
        || t == typeof(double) || t == typeof(decimal) || t == typeof(uint) || t == typeof(ushort) || t == typeof(ulong) || t == typeof(sbyte);

    /// <summary>The Events tab of one component.</summary>
    public List<DesignerEventRow> GetEvents(string? id)
    {
        var target = Resolve(id);
        var component = Model.FindByInstance(target) ?? throw new DesignerEditException("Only components of the form have events.");
        var name = component.IsRoot ? Model.ClassName : component.Name!;
        var rows = new List<DesignerEventRow>();
        var defaultEvent = TypeDescriptor.GetDefaultEvent(target)?.Name;
        foreach (EventDescriptor ed in TypeDescriptor.GetEvents(target, new Attribute[] { BrowsableAttribute.Yes }))
        {
            rows.Add(new DesignerEventRow
            {
                Name = ed.Name,
                Category = ed.Category,
                Description = ed.Description,
                Handler = component.Events.FirstOrDefault(e => e.EventName == ed.Name && e.Path == ed.Name)?.HandlerName,
                Parameters = EventHandlerWriter.Parameters(ed.EventType),
                DefaultHandler = name + "_" + ed.Name,
                IsDefault = ed.Name == defaultEvent,
            });
        }
        return rows.OrderBy(r => r.Category, StringComparer.Ordinal).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();
    }

    private static void DisposeModel(DesignerModel? model)
    {
        if (model == null) return;
        (model.Root.Instance as IDisposable)?.Dispose();
        // The root owns the control tree. The component tray is outside that tree.
        foreach (var component in model.Components.Reverse())
        {
            if (component.Instance is Control { IsDisposed: true } or ToolStripItem or ColumnHeader or DataGridViewColumn) continue;
            if (component.Instance is IComponent disposable) disposable.Dispose();
        }
    }

    public void Dispose()
    {
        var old = _model;
        _model = null;
        DisposeModel(old);
    }
}
