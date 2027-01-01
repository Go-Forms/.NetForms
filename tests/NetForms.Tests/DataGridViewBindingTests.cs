using System.ComponentModel;
using System.Data;
using Xunit;

namespace NetForms.Tests;

public class DataGridViewBindingTests
{
    private sealed class Entry
    {
        public string Name { get; set; } = "";
        public int Count { get; set; }
    }

    private sealed class Grid : DataGridView
    {
        public Grid(object? dataSource = null)
        {
            TestPlatform.Install();
            BindingContext = new BindingContext();
            Size = new Size(420, 200);
            DataSource = dataSource;
        }

        public bool Escape() => ProcessEscapeKey(Keys.Escape);
        public bool Delete() => ProcessDeleteKey(Keys.Delete);
        public bool SortCurrentColumn() => ProcessF3Key(Keys.F3);
    }

    private static BindingList<Entry> List() => new() { new() { Name = "Ada" }, new() { Name = "Bill" } };

    [Fact]
    public void TheSourceControlsWhetherTheInsertionRowIsAvailable()
    {
        var list = List();
        using var grid = new Grid(list);
        Assert.Equal((3, 2, new Point(-1, -1)), (grid.RowCount, grid.NewRowIndex, grid.CurrentCellAddress));
        Assert.Same(grid.Rows.SharedRow(0), grid.Rows.SharedRow(1));
        Assert.NotSame(grid.Rows.SharedRow(0), grid.Rows.SharedRow(2));
        grid.CreateControl();
        Assert.Same(list[0], grid.CurrentRow!.DataBoundItem);
        Assert.True(grid.CurrentCell!.Selected);
        Assert.Equal(-1, grid.Rows.SharedRow(1).Index);

        list.AllowNew = false;
        Assert.Equal((2, -1, true), (grid.RowCount, grid.NewRowIndex, grid.AllowUserToAddRows));
        list.AllowNew = true;
        Assert.Equal(2, grid.NewRowIndex);
        grid.AllowUserToAddRows = false;
        Assert.Equal((2, -1), (grid.RowCount, grid.NewRowIndex));
        grid.AllowUserToAddRows = true;
        grid.DataSource = list.ToList();
        Assert.Equal((2, -1), (grid.RowCount, grid.NewRowIndex));
        Assert.Throws<InvalidOperationException>(() => grid.Rows.RemoveAt(0));
        Assert.Throws<InvalidOperationException>(() => grid.Rows.Clear());
        grid.SortCurrentColumn();
        Assert.Null(grid.SortedColumn);
        grid.DataSource = null;
        Assert.Equal((0, 0), (grid.ColumnCount, grid.RowCount));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnmodifiedDefaultValuesDoNotCreateARecord(bool throughBindingSource)
    {
        var list = List();
        using var source = new BindingSource { DataSource = list };
        object data = throughBindingSource ? source : list;
        using var grid = new Grid(data);
        grid.CreateControl();
        var manager = (CurrencyManager)grid.BindingContext![data];
        var events = new List<string>();
        list.ListChanged += (_, e) => events.Add($"{e.ListChangedType} {e.NewIndex}");
        grid.DefaultValuesNeeded += (_, e) =>
        {
            Assert.Null(e.Row.DataBoundItem);
            Assert.Equal(2, manager.Position);
            Assert.Equal("", e.Row.Cells[0].Value);
            events.Add("default");
            e.Row.Cells[0].Value = "unset";
        };
        grid.RowEnter += (_, e) => events.Add($"enter {e.RowIndex}");
        grid.RowValidated += (_, e) => events.Add($"validated {e.RowIndex}");
        grid[0, 2].Value = "temporary";
        Assert.Equal(2, list.Count);
        grid.CurrentCell = grid[0, 2];
        Assert.Equal("unset", list[2].Name);
        Assert.False(grid.IsCurrentRowDirty);
        Assert.True(grid.CurrentRow!.IsNewRow);
        Assert.Null(grid.CurrentRow.DataBoundItem);
        grid.CurrentCell = grid[0, 0];
        Assert.Equal(2, list.Count);
        Assert.Equal(0, manager.Position);
        Assert.Null(grid[0, 2].Value);
        Assert.Equal(["validated 0", "ItemAdded 2", "default", "enter 2", "ItemDeleted 2", "validated 2", "enter 0"], events);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void EditingAPendingRecordCanBeUndoneEvenAfterEndEdit(bool finishCell, bool escape)
    {
        var entries = List().ToList();
        using var source = new BindingSource { DataSource = entries };
        using var grid = new Grid(source);
        grid.CreateControl();
        int added = -1;
        grid.UserAddedRow += (_, e) => added = e.Row.Index;
        grid.CurrentCell = grid[0, 2];
        Assert.True(grid.BeginEdit(true));
        Assert.IsAssignableFrom<TextBox>(grid.EditingControl).Text = "new";
        Assert.Equal((3, 3, 4), (added, grid.NewRowIndex, grid.RowCount));
        Assert.Same(entries[2], grid.CurrentRow!.DataBoundItem);
        if (finishCell)
        {
            Assert.True(grid.EndEdit());
            Assert.Equal("new", entries[2].Name);
        }
        Assert.True(escape ? grid.Escape() : grid.CancelEdit());
        Assert.Equal(2, entries.Count);
        Assert.Equal((3, 2, 1, 1), (grid.RowCount, grid.NewRowIndex, grid.CurrentCellAddress.Y, source.Position));
        Assert.False(grid.IsCurrentCellInEditMode);
        Assert.False(grid.IsCurrentRowDirty);
        Assert.Same(entries[1], grid.CurrentRow!.DataBoundItem);
    }

    [Fact]
    public void TableAdditionCommitsOnLeavingTheRowAndHonorsRowValidation()
    {
        using var table = new DataTable();
        table.Columns.Add("Name");
        table.Rows.Add("B");
        using var grid = new Grid(table);
        grid.CreateControl();
        grid.CurrentCell = grid[0, 1];
        Assert.True(grid.BeginEdit(true));
        Assert.IsAssignableFrom<TextBox>(grid.EditingControl).Text = "A";
        Assert.True(grid.EndEdit());
        Assert.Single(table.Rows);
        Assert.Equal(2, table.DefaultView.Count);
        Assert.True(table.DefaultView[1].IsNew);
        bool reject = true;
        grid.RowValidating += (_, e) => e.Cancel = reject;
        Assert.Throws<InvalidOperationException>(() => grid.CurrentCell = grid[0, 0]);
        Assert.Single(table.Rows);
        reject = false;
        grid.CurrentCell = grid[0, 0];
        Assert.Equal("A", table.Rows[1][0]);
        Assert.Equal((3, 2), (grid.RowCount, grid.NewRowIndex));
        grid.Sort(grid.Columns[0], ListSortDirection.Ascending);
        Assert.Equal("A", grid[0, 0].Value);
        Assert.Equal("A", table.DefaultView[0][0]);
        grid.Rows.RemoveAt(0);
        Assert.Equal("B", grid[0, 0].Value);
        Assert.Single(table.DefaultView);
    }

    [Fact]
    public void ListUpdatesFollowTheSelectedItemAndDeleteHonorsTheSourceAndCancellation()
    {
        var list = List();
        using var grid = new Grid(list) { SelectionMode = DataGridViewSelectionMode.FullRowSelect };
        grid.CreateControl();
        var ada = grid.CurrentRow;
        list.Insert(0, new Entry { Name = "First" });
        Assert.Same(ada, grid.CurrentRow);
        Assert.Equal(1, grid.CurrentCellAddress.Y);
        Assert.Same(ada, Assert.Single(grid.SelectedRows.Cast<DataGridViewRow>()));
        bool cancel = true;
        int deleted = 0;
        grid.UserDeletingRow += (_, e) => e.Cancel = cancel;
        grid.UserDeletedRow += (_, _) => deleted++;
        Assert.True(grid.Delete());
        Assert.Equal(3, list.Count);
        cancel = false;
        Assert.True(grid.Delete());
        Assert.Equal(1, deleted);
        Assert.Equal(["First", "Bill"], list.Select(x => x.Name));
        list.AllowRemove = false;
        Assert.Throws<InvalidOperationException>(() => grid.Rows.RemoveAt(0));
        Assert.False(grid.Delete());
        Assert.Throws<InvalidOperationException>(() => grid.Sort(grid.Columns[0], ListSortDirection.Ascending));
        list.AllowRemove = true;
        grid.Rows.Clear();
        Assert.Empty(list);
        Assert.Null(grid.CurrentCell);
        Assert.Equal(0, grid.NewRowIndex);
    }

    [Fact]
    public void UnboundColumnsStayIndependentOfPropertiesWithTheSameName()
    {
        var list = List();
        using var grid = new Grid { AutoGenerateColumns = false };
        grid.Columns.Add("Name", "Custom");
        grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Missing" });
        grid.DataSource = list;
        grid.CreateControl();
        Assert.False(grid.Columns[0].IsDataBound);
        Assert.False(grid.Columns[1].IsDataBound);
        Assert.Null(grid[0, 0].Value);
        grid[0, 0].Value = "Notes";
        grid[1, 0].Value = "Anything";
        Assert.Equal("Ada", list[0].Name);
        grid.AutoGenerateColumns = true;
        Assert.Equal(4, grid.Columns.Count);
        Assert.True(grid.Columns[2].IsDataBound);
        Assert.Equal("Notes", grid[0, 0].Value);
        Assert.Equal("Anything", grid[1, 0].Value);
        Assert.Equal("Ada", grid[2, 0].Value);
        grid.DataSource = null;
        Assert.Equal(2, grid.Columns.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenTheSourceReplacesAnEditedRowTypedTextNeverGoesToItsSuccessor(bool remove)
    {
        var list = List();
        using var grid = new Grid(list);
        grid.CreateControl();
        Assert.True(grid.BeginEdit(true));
        Assert.IsAssignableFrom<TextBox>(grid.EditingControl).Text = "draft";
        if (remove) list.RemoveAt(0);
        else list.ResetBindings();
        Assert.False(grid.IsCurrentCellInEditMode);
        Assert.False(grid.IsCurrentRowDirty);
        Assert.Null(grid.EditingControl);
        Assert.Equal(remove ? "Bill" : "Ada", grid.CurrentCell!.Value);
    }

    [Fact]
    public void RemovingRowsAboveOrAtTheCurrentCellDetachesTheEditorAndPreservesTheCorrectPosition()
    {
        var list = List();
        list.Add(new Entry { Name = "Carol" });
        using var grid = new Grid(list);
        grid.CreateControl();
        grid.CurrentCell = grid[0, 2];
        Assert.True(grid.BeginEdit(true));
        grid.EditingControl!.Text = "draft";
        list.RemoveAt(0);
        Assert.False(grid.IsCurrentCellInEditMode);
        Assert.Equal("Carol", grid.CurrentCell!.Value);
        Assert.Equal(1, grid.CurrentCellAddress.Y);
        Assert.True(grid.CurrentCell.Selected);
        grid.Rows.RemoveAt(1);
        Assert.Equal("Bill", grid.CurrentCell!.Value);
        Assert.Equal(0, grid.CurrentCellAddress.Y);
        Assert.Empty(grid.SelectedCells);
    }

    [Fact]
    public void BindingLargeArraysSharesRowsAndSortingBlanksUsesOriginalIndices()
    {
        var data = new Entry[100_000];
        Array.Fill(data, new Entry { Count = 5 });
        using var grid = new Grid(data);
        Assert.Same(grid.Rows.SharedRow(0), grid.Rows.SharedRow(data.Length - 1));
        grid.CreateControl();
        Assert.Equal(5, grid[1, data.Length - 1].Value);
        Assert.Same(grid.Rows.SharedRow(1), grid.Rows.SharedRow(84_202));
        grid.DataSource = null;
        grid.AllowUserToAddRows = false;
        grid.ColumnCount = 1;
        grid.RowCount = 6;
        grid[0, 2].Value = "Z";
        grid[0, 5].Value = "A";
        int calls = 0;
        grid.SortCompare += (_, e) =>
        {
            calls++;
            Assert.InRange(e.RowIndex1, 0, 5);
            Assert.InRange(e.RowIndex2, 0, 5);
        };
        grid.Sort(grid.Columns[0], ListSortDirection.Ascending);
        Assert.True(calls > 0);
        Assert.Equal("A", grid[0, 4].Value);
        Assert.Equal("Z", grid[0, 5].Value);
    }
}
