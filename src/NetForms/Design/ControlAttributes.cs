using System;

namespace System.Windows.Forms
{
    public enum DockingBehavior
    {
        Never = 0,
        Ask = 1,
        AutoDock = 2,
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DockingAttribute : Attribute
    {
        public static readonly DockingAttribute Default = new();
        public DockingAttribute() : this(DockingBehavior.Never) { }
        public DockingAttribute(DockingBehavior dockingBehavior) => DockingBehavior = dockingBehavior;
        public DockingBehavior DockingBehavior { get; }

        public override bool Equals(object? obj) => obj is DockingAttribute other && DockingBehavior == other.DockingBehavior;
        public override int GetHashCode() => (int)DockingBehavior;
        public override bool IsDefaultAttribute() => Equals(Default);
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class RelatedImageListAttribute : Attribute
    {
        public RelatedImageListAttribute(string? relatedImageList) => RelatedImageList = relatedImageList;
        public string? RelatedImageList { get; }
    }
}

namespace System.Windows.Forms.Design
{
    [Flags]
    public enum ToolStripItemDesignerAvailability
    {
        None = 0,
        ToolStrip = 1,
        MenuStrip = 2,
        ContextMenuStrip = 4,
        StatusStrip = 8,
        All = ToolStrip | MenuStrip | ContextMenuStrip | StatusStrip,
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ToolStripItemDesignerAvailabilityAttribute : Attribute
    {
        public static readonly ToolStripItemDesignerAvailabilityAttribute Default = new();
        public ToolStripItemDesignerAvailabilityAttribute() : this(ToolStripItemDesignerAvailability.None) { }
        public ToolStripItemDesignerAvailabilityAttribute(ToolStripItemDesignerAvailability visibility) => ItemAdditionVisibility = visibility;
        public ToolStripItemDesignerAvailability ItemAdditionVisibility { get; }
        public override bool Equals(object? obj) =>
            obj is ToolStripItemDesignerAvailabilityAttribute other && other.ItemAdditionVisibility == ItemAdditionVisibility;
        public override int GetHashCode() => (int)ItemAdditionVisibility;
        public override bool IsDefaultAttribute() => Equals(Default);
    }
}
