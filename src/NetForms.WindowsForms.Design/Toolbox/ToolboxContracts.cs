namespace System.Drawing.Design;

public delegate ToolboxItem? ToolboxItemCreatorCallback(object serializedObject, string format);
public delegate void ToolboxComponentsCreatedEventHandler(object? sender, ToolboxComponentsCreatedEventArgs e);
public delegate void ToolboxComponentsCreatingEventHandler(object? sender, ToolboxComponentsCreatingEventArgs e);

public class ToolboxComponentsCreatingEventArgs(IDesignerHost? host) : EventArgs
{
    public IDesignerHost? DesignerHost { get; } = host;
}

public class ToolboxComponentsCreatedEventArgs(IComponent[]? components) : EventArgs
{
    public IComponent[] Components => components == null ? Array.Empty<IComponent>() : (IComponent[])components.Clone();
}

public interface IToolboxUser
{
    bool GetToolSupported(ToolboxItem tool);
    void ToolPicked(ToolboxItem tool);
}

public interface IToolboxItemProvider
{
    ToolboxItemCollection Items { get; }
}

public interface IToolboxService
{
    CategoryNameCollection CategoryNames { get; }
    string SelectedCategory { get; set; }
    void AddCreator(ToolboxItemCreatorCallback creator, string format);
    void AddCreator(ToolboxItemCreatorCallback creator, string format, IDesignerHost host);
    void AddLinkedToolboxItem(ToolboxItem toolboxItem, IDesignerHost host);
    void AddLinkedToolboxItem(ToolboxItem toolboxItem, string category, IDesignerHost host);
    void AddToolboxItem(ToolboxItem toolboxItem);
    void AddToolboxItem(ToolboxItem toolboxItem, string category);
    ToolboxItem? DeserializeToolboxItem(object serializedObject);
    ToolboxItem? DeserializeToolboxItem(object serializedObject, IDesignerHost host);
    ToolboxItem? GetSelectedToolboxItem();
    ToolboxItem? GetSelectedToolboxItem(IDesignerHost host);
    ToolboxItemCollection GetToolboxItems();
    ToolboxItemCollection GetToolboxItems(IDesignerHost host);
    ToolboxItemCollection GetToolboxItems(string category);
    ToolboxItemCollection GetToolboxItems(string category, IDesignerHost host);
    bool IsSupported(object serializedObject, IDesignerHost host);
    bool IsSupported(object serializedObject, ICollection filterAttributes);
    bool IsToolboxItem(object serializedObject);
    bool IsToolboxItem(object serializedObject, IDesignerHost host);
    void Refresh();
    void RemoveCreator(string format);
    void RemoveCreator(string format, IDesignerHost host);
    void RemoveToolboxItem(ToolboxItem toolboxItem);
    void RemoveToolboxItem(ToolboxItem toolboxItem, string category);
    void SelectedToolboxItemUsed();
    object SerializeToolboxItem(ToolboxItem toolboxItem);
    bool SetCursor();
    void SetSelectedToolboxItem(ToolboxItem? toolboxItem);
}

public sealed class ToolboxItemCollection : ReadOnlyCollectionBase
{
    public ToolboxItemCollection(ToolboxItemCollection value) => InnerList.AddRange(value);
    public ToolboxItemCollection(ToolboxItem[] value) => InnerList.AddRange(value);
    public ToolboxItem this[int index] => (ToolboxItem)InnerList[index]!;
    public int IndexOf(ToolboxItem value) => InnerList.IndexOf(value);
    public bool Contains(ToolboxItem value) => InnerList.Contains(value);
    public void CopyTo(ToolboxItem[] array, int index) => InnerList.CopyTo(array, index);
}
