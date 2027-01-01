using System.Runtime.Serialization;

namespace System.ComponentModel.Design;

public abstract class DataSourceDescriptor
{
    public abstract string Name { get; }
    public abstract Bitmap? Image { get; }
    public abstract string TypeName { get; }
    public abstract bool IsDesignable { get; }
}

public abstract class DataSourceGroup
{
    public abstract string Name { get; }
    public abstract Bitmap? Image { get; }
    public abstract DataSourceDescriptorCollection DataSources { get; }
    public abstract bool IsDefault { get; }
}

public class DataSourceDescriptorCollection : CollectionBase
{
    public DataSourceDescriptor this[int index] { get => (DataSourceDescriptor)List[index]!; set => List[index] = value; }
    public int Add(DataSourceDescriptor value) => List.Add(value);
    public int IndexOf(DataSourceDescriptor value) => List.IndexOf(value);
    public void Insert(int index, DataSourceDescriptor value) => List.Insert(index, value);
    public bool Contains(DataSourceDescriptor value) => List.Contains(value);
    public void CopyTo(DataSourceDescriptor[] array, int index) => List.CopyTo(array, index);
    public void Remove(DataSourceDescriptor value) => List.Remove(value);
}

public class DataSourceGroupCollection : CollectionBase
{
    public DataSourceGroup this[int index] { get => (DataSourceGroup)List[index]!; set => List[index] = value; }
    public int Add(DataSourceGroup value) => List.Add(value);
    public int IndexOf(DataSourceGroup value) => List.IndexOf(value);
    public void Insert(int index, DataSourceGroup value) => List.Insert(index, value);
    public bool Contains(DataSourceGroup value) => List.Contains(value);
    public void CopyTo(DataSourceGroup[] array, int index) => List.CopyTo(array, index);
    public void Remove(DataSourceGroup value) => List.Remove(value);
}

public abstract class DataSourceProviderService
{
    public abstract DataSourceGroupCollection GetDataSources();
    public abstract bool SupportsAddNewDataSource { get; }
    public abstract bool SupportsConfigureDataSource { get; }
    public abstract DataSourceGroup? InvokeAddNewDataSource(IWin32Window? parentWindow, FormStartPosition startPosition);
    public abstract bool InvokeConfigureDataSource(IWin32Window? parentWindow, FormStartPosition startPosition, DataSourceDescriptor dataSourceDescriptor);
    public abstract object? AddDataSourceInstance(IDesignerHost host, DataSourceDescriptor dataSourceDescriptor);
    public abstract void NotifyDataSourceComponentAdded(object dsc);
}

public interface IMultitargetHelperService
{
    string? GetAssemblyQualifiedName(Type type);
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface)]
public sealed class ProjectTargetFrameworkAttribute(string targetFrameworkMoniker) : Attribute
{
    public string TargetFrameworkMoniker { get; } = targetFrameworkMoniker;
}

[Serializable]
public sealed class ExceptionCollection(ArrayList exceptions) : Exception
{
    public ArrayList Exceptions { get; } = exceptions;

    [Obsolete("Formatter-based serialization is obsolete.")]
    public override void GetObjectData(SerializationInfo info, StreamingContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        base.GetObjectData(info, context);
        info.AddValue(nameof(Exceptions), Exceptions);
    }
}
