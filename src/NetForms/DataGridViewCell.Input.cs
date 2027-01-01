namespace System.Windows.Forms;

public abstract partial class DataGridViewCell
{
    private DataGridViewCell InputCell(int rowIndex, bool unshare)
    {
        if (!unshare || OwningRow?.IsShared != true || DataGridView == null) return this;
        var row = DataGridView.Rows[rowIndex];
        return ColumnIndex < 0 ? row.HeaderCell : row.Cells[ColumnIndex];
    }

    protected virtual bool MouseDownUnsharesRow(DataGridViewCellMouseEventArgs e) => false;
    protected virtual void OnMouseDown(DataGridViewCellMouseEventArgs e) { }
    internal void DispatchMouseDown(DataGridViewCellMouseEventArgs e)
    {
        InputCell(e.RowIndex, MouseDownUnsharesRow(e)).OnMouseDown(e);
    }

    protected virtual bool MouseUpUnsharesRow(DataGridViewCellMouseEventArgs e) => false;
    protected virtual void OnMouseUp(DataGridViewCellMouseEventArgs e) { }
    internal void DispatchMouseUp(DataGridViewCellMouseEventArgs e)
    {
        InputCell(e.RowIndex, MouseUpUnsharesRow(e)).OnMouseUp(e);
    }

    protected virtual bool MouseEnterUnsharesRow(int rowIndex) => false;
    protected virtual void OnMouseEnter(int rowIndex) { }
    internal void DispatchMouseEnter(int rowIndex)
    {
        InputCell(rowIndex, MouseEnterUnsharesRow(rowIndex)).OnMouseEnter(rowIndex);
    }

    protected virtual bool MouseLeaveUnsharesRow(int rowIndex) => false;
    protected virtual void OnMouseLeave(int rowIndex) { }
    internal void DispatchMouseLeave(int rowIndex)
    {
        InputCell(rowIndex, MouseLeaveUnsharesRow(rowIndex)).OnMouseLeave(rowIndex);
    }

    protected virtual bool MouseMoveUnsharesRow(DataGridViewCellMouseEventArgs e) => false;
    protected virtual void OnMouseMove(DataGridViewCellMouseEventArgs e) { }
    internal void DispatchMouseMove(DataGridViewCellMouseEventArgs e)
    {
        var target = InputCell(e.RowIndex, MouseMoveUnsharesRow(e));
        target.DataGridView?.UpdateCellTip(target, e);
        target.OnMouseMove(e);
    }

    protected virtual bool MouseClickUnsharesRow(DataGridViewCellMouseEventArgs e) => false;
    protected virtual void OnMouseClick(DataGridViewCellMouseEventArgs e) { }
    internal void DispatchMouseClick(DataGridViewCellMouseEventArgs e)
    {
        InputCell(e.RowIndex, MouseClickUnsharesRow(e)).OnMouseClick(e);
    }

    protected virtual bool MouseDoubleClickUnsharesRow(DataGridViewCellMouseEventArgs e) => false;
    protected virtual void OnMouseDoubleClick(DataGridViewCellMouseEventArgs e) { }
    internal void DispatchMouseDoubleClick(DataGridViewCellMouseEventArgs e)
    {
        InputCell(e.RowIndex, MouseDoubleClickUnsharesRow(e)).OnMouseDoubleClick(e);
    }

    protected virtual bool ClickUnsharesRow(DataGridViewCellEventArgs e) => false;
    internal void DispatchClick(DataGridViewCellEventArgs e)
    {
        InputCell(e.RowIndex, ClickUnsharesRow(e)).OnClick(e);
    }

    protected virtual bool DoubleClickUnsharesRow(DataGridViewCellEventArgs e) => false;
    protected virtual void OnDoubleClick(DataGridViewCellEventArgs e) { }
    internal void DispatchDoubleClick(DataGridViewCellEventArgs e)
    {
        InputCell(e.RowIndex, DoubleClickUnsharesRow(e)).OnDoubleClick(e);
    }

    protected virtual bool ContentClickUnsharesRow(DataGridViewCellEventArgs e) => false;
    internal void DispatchContentClick(DataGridViewCellEventArgs e)
    {
        InputCell(e.RowIndex, ContentClickUnsharesRow(e)).OnContentClick(e);
    }

    protected virtual bool ContentDoubleClickUnsharesRow(DataGridViewCellEventArgs e) => false;
    protected virtual void OnContentDoubleClick(DataGridViewCellEventArgs e) { }
    internal void DispatchContentDoubleClick(DataGridViewCellEventArgs e)
    {
        InputCell(e.RowIndex, ContentDoubleClickUnsharesRow(e)).OnContentDoubleClick(e);
    }

    protected virtual bool EnterUnsharesRow(int rowIndex, bool throughMouseClick) => false;
    protected virtual void OnEnter(int rowIndex, bool throughMouseClick) { }
    internal void DispatchEnter(int rowIndex, bool throughMouseClick)
    {
        InputCell(rowIndex, EnterUnsharesRow(rowIndex, throughMouseClick)).OnEnter(rowIndex, throughMouseClick);
    }

    protected virtual bool LeaveUnsharesRow(int rowIndex, bool throughMouseClick) => false;
    protected virtual void OnLeave(int rowIndex, bool throughMouseClick) { }
    internal void DispatchLeave(int rowIndex, bool throughMouseClick)
    {
        InputCell(rowIndex, LeaveUnsharesRow(rowIndex, throughMouseClick)).OnLeave(rowIndex, throughMouseClick);
    }

    protected virtual bool KeyDownUnsharesRow(KeyEventArgs e, int rowIndex) => false;
    protected virtual void OnKeyDown(KeyEventArgs e, int rowIndex) { }
    internal void DispatchKeyDown(KeyEventArgs e, int rowIndex)
    {
        InputCell(rowIndex, KeyDownUnsharesRow(e, rowIndex)).OnKeyDown(e, rowIndex);
    }

    protected virtual bool KeyPressUnsharesRow(KeyPressEventArgs e, int rowIndex) => false;
    protected virtual void OnKeyPress(KeyPressEventArgs e, int rowIndex) { }
    internal void DispatchKeyPress(KeyPressEventArgs e, int rowIndex)
    {
        InputCell(rowIndex, KeyPressUnsharesRow(e, rowIndex)).OnKeyPress(e, rowIndex);
    }

    protected virtual bool KeyUpUnsharesRow(KeyEventArgs e, int rowIndex) => false;
    protected virtual void OnKeyUp(KeyEventArgs e, int rowIndex) { }
    internal void DispatchKeyUp(KeyEventArgs e, int rowIndex)
    {
        InputCell(rowIndex, KeyUpUnsharesRow(e, rowIndex)).OnKeyUp(e, rowIndex);
    }
}
