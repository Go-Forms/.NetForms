using System.ComponentModel;
using System.Windows.Forms.Layout;
using Xunit;

namespace NetForms.Tests;

public sealed class LayoutCompatibilityTests
{
    public LayoutCompatibilityTests() => TestPlatform.Install();

    [Fact]
    public void FontScalingRunsOnceAtTheOutermostResumeLayout()
    {
        using var root = new ContainerControl { Size = new Size(100, 100), Font = new Font("Segoe UI", 9f) };
        var child = new Control { Bounds = new Rectangle(10, 20, 40, 30), MinimumSize = new Size(12, 13) };
        root.SuspendLayout();
        root.SuspendLayout();
        root.Controls.Add(child);
        root.AutoScaleDimensions = new SizeF(6, 13);
        root.AutoScaleMode = AutoScaleMode.Font;
        root.ResumeLayout(false);
        Assert.Equal(new Size(100, 100), root.Size);
        Assert.Equal(new SizeF(7f / 6f, 15f / 13f), root.AutoScaleFactor);
        root.ResumeLayout(false);
        Assert.Equal(new Size(117, 115), root.Size);
        Assert.Equal(new Rectangle(12, 23, 47, 35), child.Bounds);
        Assert.Equal(new Padding(4, 3, 4, 3), child.Margin);
        Assert.Equal(new Size(14, 15), child.MinimumSize);
        root.PerformAutoScale();
        Assert.Equal(new SizeF(7, 15), root.AutoScaleDimensions);
        Assert.Equal(new Rectangle(12, 23, 47, 35), child.Bounds);
        Assert.Throws<ArgumentOutOfRangeException>(() => root.AutoScaleDimensions = new SizeF(-1, 1));
    }

    [Fact]
    public void DpiScalingUsesLogicalPixelsAndRespectsNestedOptOut()
    {
        using var form = new Form { Bounds = new Rectangle(11, 12, 300, 180) };
        form.SuspendLayout();
        var container = new ContainerControl { AutoScaleMode = AutoScaleMode.None, Bounds = new Rectangle(10, 15, 40, 60) };
        var inner = new Control { Bounds = new Rectangle(3, 4, 5, 6) };
        container.Controls.Add(inner);
        form.Controls.Add(container);
        form.AutoScaleDimensions = new SizeF(48, 48);
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.ResumeLayout(false);
        Assert.Equal(new SizeF(96, 96), form.CurrentAutoScaleDimensions);
        Assert.Equal(new Rectangle(11, 12, 600, 360), form.Bounds);
        Assert.Equal(new Rectangle(20, 30, 80, 120), container.Bounds);
        Assert.Equal(new Rectangle(3, 4, 5, 6), inner.Bounds);
        form.AutoScaleMode = AutoScaleMode.Font;
        Assert.Equal(new Size(600, 360), form.Size);
    }

    private sealed class CustomScrollBar : ScrollBar
    {
        internal void RefreshRange() => UpdateScrollInfo();
    }

    [Fact]
    public void ProgrammaticScrollValuesReachMaximumAndScaleKeepsTheThickness()
    {
        using var bar = new CustomScrollBar { Value = 100, Size = new Size(80, 17) };
        Assert.Equal(100, bar.Value);
        int changes = 0;
        bar.ValueChanged += (_, _) => changes++;
        bar.Maximum = 90;
        Assert.Equal(90, bar.Value);
        Assert.Equal(1, changes);
        bar.LargeChange = 200;
        bar.SmallChange = 170;
        Assert.Equal(91, bar.LargeChange);
        Assert.Equal(91, bar.SmallChange);
        bar.RefreshRange();
        bar.Scale(new SizeF(2, 2));
        Assert.Equal(new Size(160, 17), bar.Size);
        bar.ScaleScrollBarForDpiChange = false;
        bar.Scale(new SizeF(2, 2));
        Assert.Equal(new Size(160, 17), bar.Size);
        Assert.Throws<ArgumentOutOfRangeException>(() => bar.SmallChange = -1);
    }

    [Fact]
    public void ResourceLayoutMapsNamedChildrenAndPreservesRowAndColumnCounts()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-16"?><TableLayoutSettings><Controls>
            <Control Name="a&amp;b" Row="1" RowSpan="2" Column="0" ColumnSpan="2" />
            <Control Name="other" Row="2" RowSpan="1" Column="2" ColumnSpan="1" />
            </Controls><Columns Styles="Absolute,88,5,Percent,100,AutoSize,0" />
            <Rows Styles="Percent,12.5,Percent,87.5" /></TableLayoutSettings>
            """;
        var converter = TypeDescriptor.GetConverter(typeof(TableLayoutSettings));
        Assert.IsType<TableLayoutSettingsTypeConverter>(converter);
        var settings = Assert.IsType<TableLayoutSettings>(converter.ConvertFromInvariantString(xml));
        Assert.Equal(1, settings.GetRow("a&b"));
        Assert.Equal(-1, settings.GetRow("unknown"));
        using var table = new TableLayoutPanel { ColumnCount = 3, RowCount = 4 };
        var first = new Button { Name = "a&b" };
        var second = new Button { Name = "other" };
        table.Controls.Add(second);
        table.Controls.Add(first);
        table.LayoutSettings = settings;
        Assert.Equal(3, table.ColumnCount);
        Assert.Equal(4, table.RowCount);
        Assert.Equal(88.5f, table.ColumnStyles[0].Width);
        Assert.Equal(12.5f, table.RowStyles[0].Height);
        Assert.Equal(new TableLayoutPanelCellPosition(0, 1), table.GetCellPosition(first));
        Assert.Equal(new TableLayoutPanelCellPosition(2, 2), table.GetCellPosition(second));
        Assert.Equal(2, table.GetRowSpan(first));
        Assert.Equal(2, table.GetColumnSpan(first));
        var serialized = converter.ConvertToInvariantString(table.LayoutSettings);
        Assert.Contains("a&amp;b", serialized);
        var copy = Assert.IsType<TableLayoutSettings>(converter.ConvertFromInvariantString(serialized!));
        Assert.Equal(88.5f, copy.ColumnStyles[0].Width);
        Assert.Equal(2, copy.GetRowSpan("a&b"));
        Assert.Throws<NotSupportedException>(() => table.LayoutSettings = table.LayoutSettings);
        Assert.Throws<NotSupportedException>(() => table.LayoutSettings = null!);
    }
}
