namespace System.Windows.Forms.Design;

public class DesignerOptions
{
    private Size _gridSize = new(8, 8);
    public virtual Size GridSize
    {
        get => _gridSize;
        set => _gridSize = new Size(Math.Clamp(value.Width, 2, 200), Math.Clamp(value.Height, 2, 200));
    }

    public virtual bool ShowGrid { get; set; } = true;
    public virtual bool SnapToGrid { get; set; } = true;
    public virtual bool UseSnapLines { get; set; }
    public virtual bool UseSmartTags { get; set; }
    public virtual bool ObjectBoundSmartTagAutoShow { get; set; } = true;
    public virtual bool UseOptimizedCodeGeneration { get; set; }
    public virtual bool EnableInSituEditing { get; set; } = true;
}

public class WindowsFormsDesignerOptionService : DesignerOptionService
{
    public virtual DesignerOptions CompatibilityOptions { get; } = new();
    protected override void PopulateOptionCollection(DesignerOptionCollection options)
    {
        if (options.Parent == null) CreateOptionCollection(options, "DesignerOptions", CompatibilityOptions);
    }
}
