using System.Collections;
using System.ComponentModel;

namespace System.Drawing.Design;

public enum UITypeEditorEditStyle
{
    None = 1,
    Modal = 2,
    DropDown = 3
}

public class UITypeEditor
{
    // TypeDescriptor initializes the editor base type before looking up an editor table.
    // Keep the design assembly optional so drawing-only and browser applications need no designer dependencies.
    static UITypeEditor()
    {
        if (Type.GetType("System.Drawing.Design.ColorEditor, System.Windows.Forms.Design", false) is not Type color ||
            !typeof(UITypeEditor).IsAssignableFrom(color)) return;
        var assembly = color.Assembly;
        var table = new Hashtable();
        void Register(Type? target, string name)
        {
            if (target != null && assembly.GetType(name, false) is Type editor) table[target] = editor;
        }
        foreach (var target in new[] { typeof(Bitmap), typeof(Color), typeof(ContentAlignment), typeof(Font),
            typeof(Icon), typeof(Image), typeof(Imaging.Metafile) })
            Register(target, "System.Drawing.Design." + target.Name + "Editor");
        Register(typeof(DateTime), "System.ComponentModel.Design.DateTimeEditor");
        Register(typeof(byte[]), "System.ComponentModel.Design.BinaryEditor");
        Register(typeof(System.IO.Stream), "System.ComponentModel.Design.BinaryEditor");
        Register(typeof(Array), "System.ComponentModel.Design.ArrayEditor");
        Register(typeof(ICollection), "System.ComponentModel.Design.CollectionEditor");
        Register(Type.GetType("System.Windows.Forms.Cursor, NetForms"), "System.Drawing.Design.CursorEditor");
        Register(Type.GetType("System.Windows.Forms.AnchorStyles, NetForms"), "System.Windows.Forms.Design.AnchorEditor");
        Register(Type.GetType("System.Windows.Forms.DockStyle, NetForms"), "System.Windows.Forms.Design.DockEditor");
        Register(Type.GetType("System.Windows.Forms.Keys, NetForms"), "System.Windows.Forms.Design.ShortcutKeysEditor");
        Register(Type.GetType("System.Windows.Forms.ToolStripStatusLabelBorderSides, NetForms"), "System.Windows.Forms.Design.BorderSidesEditor");
        TypeDescriptor.AddEditorTable(typeof(UITypeEditor), table);
    }

    public virtual bool IsDropDownResizable => false;

    public object? EditValue(IServiceProvider provider, object? value) => EditValue(null, provider, value);
    public virtual object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value) => value;
    public UITypeEditorEditStyle GetEditStyle() => GetEditStyle(null);
    public virtual UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.None;
    public bool GetPaintValueSupported() => GetPaintValueSupported(null);
    public virtual bool GetPaintValueSupported(ITypeDescriptorContext? context) => false;
    public void PaintValue(object? value, Graphics canvas, Rectangle rectangle) =>
        PaintValue(new PaintValueEventArgs(null, value, canvas, rectangle));
    public virtual void PaintValue(PaintValueEventArgs e) { }
}

public class PaintValueEventArgs : EventArgs
{
    public PaintValueEventArgs(ITypeDescriptorContext? context, object? value, Graphics graphics, Rectangle bounds)
    {
        Context = context;
        Value = value;
        Graphics = graphics ?? throw new ArgumentNullException(nameof(graphics));
        Bounds = bounds;
    }

    public Rectangle Bounds { get; }
    public ITypeDescriptorContext? Context { get; }
    public Graphics Graphics { get; }
    public object? Value { get; }
}

public delegate void PropertyValueUIHandler(ITypeDescriptorContext context, PropertyDescriptor propDesc, ArrayList valueUIItemList);

public delegate void PropertyValueUIItemInvokeHandler(ITypeDescriptorContext context, PropertyDescriptor descriptor, PropertyValueUIItem invokedItem);

public interface IPropertyValueUIService
{
    void AddPropertyValueUIHandler(PropertyValueUIHandler newHandler);
    void RemovePropertyValueUIHandler(PropertyValueUIHandler newHandler);
    PropertyValueUIItem[] GetPropertyUIValueItems(ITypeDescriptorContext context, PropertyDescriptor propDesc);
    void NotifyPropertyValueUIItemsChanged();
    event EventHandler PropertyUIValueItemsChanged;
}

public class PropertyValueUIItem
{
    public PropertyValueUIItem(Image uiItemImage, PropertyValueUIItemInvokeHandler handler, string? tooltip)
    {
        Image = uiItemImage ?? throw new ArgumentNullException(nameof(uiItemImage));
        InvokeHandler = handler ?? throw new ArgumentNullException(nameof(handler));
        ToolTip = tooltip;
    }

    public virtual Image Image { get; }
    public virtual PropertyValueUIItemInvokeHandler InvokeHandler { get; }
    public virtual string? ToolTip { get; }
    public virtual void Reset() { }
}

public sealed class CategoryNameCollection : ReadOnlyCollectionBase
{
    public CategoryNameCollection(CategoryNameCollection value) => InnerList.AddRange(value);
    public CategoryNameCollection(string[] value) => InnerList.AddRange(value);
    public string this[int index] => (string)InnerList[index]!;
    public bool Contains(string? value) => InnerList.Contains(value);
    public int IndexOf(string? value) => InnerList.IndexOf(value);
    public void CopyTo(string[] array, int index) => InnerList.CopyTo(array, index);
}
