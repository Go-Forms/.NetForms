namespace System.Windows.Forms.Design;

public partial class ParentControlDesigner
{
    private Point Local(Point p)
    {
        Point origin = BehaviorService?.ControlToAdornerWindow(Control) ?? Control.Location;
        return new Point(p.X - origin.X, p.Y - origin.Y);
    }

    protected override void OnMouseDragBegin(int x, int y)
    {
        var local = Local(new Point(x, y));
        if (!IsSizing && GetService(typeof(IToolboxService)) is IToolboxService toolbox)
            _tool = toolbox.GetSelectedToolboxItem((IDesignerHost)GetService(typeof(IDesignerHost))!);
        if (!IsSizing && (_tool != null || AllowControlLasso && Control.ClientRectangle.Contains(local) &&
            (this is DocumentDesigner || !new Rectangle(2, 2, 11, 11).Contains(local))))
        {
            _start = local;
            _drag = Rectangle.Empty;
            return;
        }
        base.OnMouseDragBegin(x, y);
    }

    protected override void OnMouseDragMove(int x, int y)
    {
        if (_start == InvalidPoint) { base.OnMouseDragMove(x, y); return; }
        var end = Local(new Point(x, y));
        _drag = Rectangle.FromLTRB(Math.Min(end.X, _start.X), Math.Min(end.Y, _start.Y),
            Math.Max(end.X, _start.X), Math.Max(end.Y, _start.Y));
        BehaviorService?.Invalidate();
    }

    protected override void OnMouseDragEnd(bool cancel)
    {
        if (_start == InvalidPoint) { base.OnMouseDragEnd(cancel); return; }
        try
        {
            if (cancel) return;
            if (_tool != null)
            {
                if (_drag.Width > 3 && _drag.Height > 3 && AllowGenericDragBox) CreateTool(_tool, _drag);
                else CreateTool(_tool, _start);
                (GetService(typeof(IToolboxService)) as IToolboxService)?.SelectedToolboxItemUsed();
            }
            else if (!_drag.IsEmpty && AllowControlLasso)
            {
                var selected = Control.Controls.Cast<Control>().Where(c => c.Site != null && c.Bounds.IntersectsWith(_drag)).ToArray();
                if (selected.Length > 0) (GetService(typeof(ISelectionService)) as ISelectionService)?.SetSelectedComponents(selected);
            }
        }
        finally
        {
            _tool = null;
            _start = InvalidPoint;
            _drag = Rectangle.Empty;
            BehaviorService?.Invalidate();
        }
    }

    protected override void OnPaintAdornments(PaintEventArgs pe)
    {
        base.OnPaintAdornments(pe);
        if (DrawGrid) ControlPaint.DrawGrid(pe.Graphics, Control.ClientRectangle, GridSize, Control.BackColor);
        if (!_drag.IsEmpty && EnableDragRect) ControlPaint.DrawFocusRectangle(pe.Graphics, _drag);
    }

    protected override void OnDragEnter(DragEventArgs de)
    {
        _tool = de.Data?.GetData(typeof(ToolboxItem)) as ToolboxItem;
        if (_tool == null && de.Data != null && GetService(typeof(IToolboxService)) is IToolboxService toolbox && toolbox.IsToolboxItem(de.Data))
            _tool = toolbox.DeserializeToolboxItem(de.Data);
        OnDragOver(de);
    }

    protected override void OnDragOver(DragEventArgs de)
    {
        if (_tool != null) de.Effect = de.AllowedEffect & DragDropEffects.Copy;
        else if (de.Data?.GetData(typeof(Control)) is Control child && CanAddComponent(child))
            de.Effect = de.AllowedEffect & DragDropEffects.Move;
        else de.Effect = DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs de)
    {
        var point = Local(BehaviorService?.ScreenToAdornerWindow(new Point(de.X, de.Y)) ?? new Point(de.X, de.Y));
        if (_tool != null) CreateTool(_tool, point);
        else if (de.Data?.GetData(typeof(Control)) is Control child && CanAddComponent(child))
        {
            using var transaction = (GetService(typeof(IDesignerHost)) as IDesignerHost)?.CreateTransaction("Move control");
            var parent = GetParentForComponent(child);
            var properties = TypeDescriptor.GetProperties(child);
            properties[nameof(Control.Parent)]?.SetValue(child, parent);
            properties[nameof(Control.Location)]?.SetValue(child, point);
            if (AllowSetChildIndexOnDrop) child.BringToFront();
            transaction?.Commit();
        }
    }

    protected override void OnDragLeave(EventArgs e)
    {
        _tool = null;
        base.OnDragLeave(e);
    }
    protected override void OnDragComplete(DragEventArgs de)
    {
        _tool = null;
        BehaviorService?.SyncSelection();
        base.OnDragComplete(de);
    }
}

public class ScrollableControlDesigner : ParentControlDesigner
{
    protected override bool GetHitTest(Point pt)
    {
        if (Control is not ScrollableControl scrollable) return base.GetHitTest(pt);
        var local = BehaviorService is { } service
            ? Point.Subtract(service.ScreenToAdornerWindow(pt), (Size)service.ControlToAdornerWindow(Control))
            : Control.PointToClient(pt);
        return scrollable.ClientRectangle.Contains(local) && !scrollable.ScrollClientRectangle.Contains(local);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg is 0x114 or 0x115) BehaviorService?.SyncSelection();
    }
}
