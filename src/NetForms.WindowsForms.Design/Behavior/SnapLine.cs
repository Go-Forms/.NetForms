namespace System.Windows.Forms.Design.Behavior;

public enum SnapLineType { Top, Bottom, Left, Right, Horizontal, Vertical, Baseline }
public enum SnapLinePriority { Low = 1, Medium, High, Always }

public sealed class SnapLine
{
    public SnapLine(SnapLineType type, int offset) : this(type, offset, null, SnapLinePriority.Low) { }
    public SnapLine(SnapLineType type, int offset, string? filter) : this(type, offset, filter, SnapLinePriority.Low) { }
    public SnapLine(SnapLineType type, int offset, SnapLinePriority priority) : this(type, offset, null, priority) { }
    public SnapLine(SnapLineType type, int offset, string? filter, SnapLinePriority priority)
    {
        SnapLineType = type;
        Offset = offset;
        Filter = filter;
        Priority = priority;
    }

    public SnapLineType SnapLineType { get; }
    public string? Filter { get; }
    public int Offset { get; private set; }
    public SnapLinePriority Priority { get; }
    public bool IsHorizontal => SnapLineType is SnapLineType.Horizontal or SnapLineType.Top or SnapLineType.Bottom or SnapLineType.Baseline;
    public bool IsVertical => SnapLineType is SnapLineType.Vertical or SnapLineType.Left or SnapLineType.Right;
    public void AdjustOffset(int adjustment) => Offset += adjustment;

    public static bool ShouldSnap(SnapLine line1, SnapLine line2)
    {
        ArgumentNullException.ThrowIfNull(line1);
        ArgumentNullException.ThrowIfNull(line2);
        if (line1.SnapLineType != line2.SnapLineType) return false;
        // Margins meet opposing margins, or the container padding on the same side.
        return line1.Filter switch
        {
            "Margin.Left" => line2.Filter is "Margin.Right" or "Padding.Left",
            "Margin.Right" => line2.Filter is "Margin.Left" or "Padding.Right",
            "Margin.Top" => line2.Filter is "Margin.Bottom" or "Padding.Top",
            "Margin.Bottom" => line2.Filter is "Margin.Top" or "Padding.Bottom",
            "Padding.Left" => line2.Filter == "Margin.Left",
            "Padding.Right" => line2.Filter == "Margin.Right",
            "Padding.Top" => line2.Filter == "Margin.Top",
            "Padding.Bottom" => line2.Filter == "Margin.Bottom",
            _ => line1.Filter == line2.Filter
        };
    }

    public override string ToString() =>
        $"SnapLine: {{type = {SnapLineType}, offset = {Offset}, priority = {Priority}, filter = {Filter ?? "<null>"}}}";
}
