using System.CodeDom;

namespace System.Windows.Forms.Design;

public class ImageListCodeDomSerializer : CodeDomSerializer
{
    public override object? Deserialize(IDesignerSerializationManager manager, object codeObject) => base.Deserialize(manager, codeObject);

    public override object? Serialize(IDesignerSerializationManager manager, object? value)
    {
        if (value is not ImageList list) return base.Serialize(manager, value);
        var output = base.Serialize(manager, list);
        if (output is not CodeStatementCollection statements || list.Images.Count == 0) return output;
        var target = Target(manager, list);
        var images = new CodePropertyReferenceExpression(target, nameof(ImageList.Images));
        if (manager.GetService(typeof(IResourceService)) is IResourceService && list.ImageStream is { } stream)
        {
            string key = GetUniqueName(manager, list) + ".ImageStream";
            SerializeResourceInvariant(manager, key, stream);
            EnsureResources(manager, manager.Context[typeof(CodeStatementCollection)] as CodeStatementCollection ?? statements);
            statements.Add(new CodeAssignStatement(new CodePropertyReferenceExpression(target, nameof(ImageList.ImageStream)),
                ResourceExpression(key, typeof(ImageListStreamer))));
            for (int i = 0; i < list.Images.Count; i++)
                statements.Add(new CodeMethodInvokeExpression(images, nameof(ImageList.ImageCollection.SetKeyName),
                    new CodePrimitiveExpression(i), new CodePrimitiveExpression(list.Images.Keys[i])));
        }
        else
        {
            for (int i = 0; i < list.Images.Count; i++)
            {
                var buffer = new System.IO.MemoryStream();
                list.Images[i].Save(buffer, Drawing.Imaging.ImageFormat.Png);
                var data = new CodeObjectCreateExpression(typeof(System.IO.MemoryStream), ArrayExpression(manager, buffer.ToArray()));
                statements.Add(new CodeMethodInvokeExpression(images, "Add", new CodePrimitiveExpression(list.Images.Keys[i]),
                    new CodeObjectCreateExpression(typeof(Bitmap), data)));
            }
        }
        return statements;
    }
}
