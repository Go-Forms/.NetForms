using System.Reflection;
using System.Text.Json;
using NetForms.ApiDiff;
using Xunit;

namespace NetForms.Tests;

public sealed class ApiCoverageTests
{
    [Flags]
    private enum FlagsContract { None, Value }
    private enum PlainEnum { None, Value }

    [Fact]
    public void EnumValuesAndTheFlagsAttributeAreCheckedSeparately()
    {
        var implementations = new Dictionary<string, Type> { [ApiSignature.Name(typeof(FlagsContract))] = typeof(PlainEnum) };
        var row = Assert.Single(ApiCoverage.Compare([typeof(FlagsContract)], implementations, extended: true));
        Assert.Contains("flags attribute", row.Issues);
        Assert.False(row.Compatible);
    }

    private class Contract
    {
        public virtual int Count { get; set; }
        public virtual string Render(string text, int limit = 3) => text;
        public void Append(params object[] entries) { }
        public void Replace(object[] entries) { }
        public void Read(int[,] values) { }
        protected virtual void Raise() { }
        public void Inspect<T>(T item) { }
    }

    private class Narrower
    {
        public int Count { get; protected set; }
        public string Render(string value, int limit = 7) => value;
        public void Append(object[] entries) { }
        public void Replace(params object[] entries) { }
        public void Read(int[] values) { }
        public virtual void Raise() { }
        public void Inspect<T>(T item) where T : class { }
    }

    [Fact]
    public void FlagsSourceIncompatibilitiesEvenWhenNamesMatch()
    {
        var implementations = new Dictionary<string, Type> { [ApiSignature.Name(typeof(Contract))] = typeof(Narrower) };
        var row = Assert.Single(ApiCoverage.Compare([typeof(Contract)], implementations, extended: true));
        var render = row.Declared.Single(m => m.Signature.Contains(" Render("));
        Assert.True(render.Present);
        Assert.Contains("cannot override", render.Issues);
        Assert.Contains("default for limit", render.Issues);
        Assert.Contains("parameter text renamed to value", render.Issues);
        Assert.Contains("less visible", row.Declared.Single(m => m.Signature.Contains(" Count ")).Issues);
        Assert.Contains("params absent", row.Declared.Single(m => m.Signature.Contains(" Append(")).Issues);
        Assert.Contains("params added", row.Declared.Single(m => m.Signature.Contains(" Replace(")).Issues);
        var read = row.Declared.Single(m => m.Signature.Contains(" Read("));
        Assert.Contains("System.Int32[,]", read.Signature);
        Assert.False(read.Present);
        Assert.Contains("override requires public access", row.Declared.Single(m => m.Signature.Contains(" Raise(")).Issues);
        Assert.Contains("stricter constraint for T", row.Declared.Single(m => m.Signature.Contains(" Inspect")).Issues);
    }

    [Fact]
    public void MissingTypesCountTowardsBothDenominatorsAndTheCompactSummaryHasNoSourcePaths()
    {
        var expected = new[] { typeof(Contract), typeof(Narrower) };
        var implementations = new Dictionary<string, Type> { [ApiSignature.Name(typeof(Contract))] = typeof(Contract) };
        var rows = ApiCoverage.Compare(expected, implementations, extended: true);
        string file = Path.GetTempFileName();
        try
        {
            Assert.False(ApiCoverage.Report(rows, "10.0.0", true, null, file));
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            var totals = json.RootElement.GetProperty("totals");
            Assert.Equal(2, totals.GetProperty("types").GetProperty("total").GetInt32());
            Assert.Equal(1, totals.GetProperty("types").GetProperty("matched").GetInt32());
            Assert.Equal(rows.Sum(row => row.Declared.Length), totals.GetProperty("declared").GetProperty("total").GetInt32());
            Assert.False(totals.GetProperty("complete").GetBoolean());
            Assert.DoesNotContain(AppContext.BaseDirectory, File.ReadAllText(file));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void DocumentationAndCheckShareTheSameResults()
    {
        var implementations = new Dictionary<string, Type> { [ApiSignature.Name(typeof(Contract))] = typeof(Narrower) };
        var rows = ApiCoverage.Compare([typeof(Contract)], implementations, extended: true);
        var dir = Directory.CreateTempSubdirectory("netforms-docs-");
        try
        {
            ApiMarkdown.Write(dir.FullName, rows, "10.0.12", true);
            var index = File.ReadAllText(Path.Combine(dir.FullName, "README.md"));
            var page = File.ReadAllText(Path.Combine(dir.FullName, typeof(Contract).Namespace + ".md"));
            Assert.Contains("10.0.12", index);
            Assert.Equal(".ctor()", Assert.Single(rows[0].Declared, m => m.Compatible).Signature);
            Assert.Contains("1/8", index);
            Assert.Contains("1/8", page);
            Assert.Contains("parameter text renamed to value", page);
            Assert.Contains("override requires public access", page);
            Assert.Contains("System.Int32[,]", page);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ProtectedNestedTypesExposeTheMembersUsedByDerivedControlsAndDesigners()
    {
        const BindingFlags nested = BindingFlags.NonPublic;
        var site = typeof(WebBrowser).GetNestedType("WebBrowserSite", nested)!;
        Assert.True(site.IsNestedFamily);
        Assert.NotNull(site.GetConstructor([typeof(WebBrowser)]));
        var switches = typeof(DataGridColumnStyle).GetNestedType("CompModSwitches", nested)!;
        Assert.True(switches.GetProperty("DGEditColumnEditing")!.GetMethod!.IsStatic);
        var header = typeof(DataGridColumnStyle).GetNestedType("DataGridColumnHeaderAccessibleObject", nested)!;
        using var column = new DataGridTextBoxColumn { HeaderText = "Name" };
        Assert.IsType(header, column.HeaderAccessibleObject);
        Assert.Equal("Name", column.HeaderAccessibleObject.Name);
        Assert.Same(column, header.GetProperty("Owner", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(column.HeaderAccessibleObject));
    }
}
