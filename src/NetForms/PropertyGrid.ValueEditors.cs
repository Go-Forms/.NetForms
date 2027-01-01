using System;
using System.Drawing;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

public partial class PropertyGrid
{
    private IPropertyValueUIService? _valueService;
    private ToolTip? _valueTip;
    private PropertyValueUIItem? _tipItem;
    private ValueEditorPopup? _valuePopup;

    private void UseValueService(IPropertyValueUIService? service)
    {
        if (_valueService == service) return;
        if (_valueService != null) _valueService.PropertyUIValueItemsChanged -= OnNotifyPropertyValueUIItemsChanged;
        _valueService = service;
        if (service != null) service.PropertyUIValueItemsChanged += OnNotifyPropertyValueUIItemsChanged;
    }

    private sealed partial class PropertyItem
    {
        private UITypeEditor? _valueEditor;
        private bool _editorResolved;
        public UITypeEditor? ValueEditor
        {
            get
            {
                if (!_editorResolved)
                {
                    _valueEditor = _property.GetEditor(typeof(UITypeEditor)) as UITypeEditor
                        ?? StandardValueEditor.For(_property.PropertyType);
                    _editorResolved = true;
                }
                return _valueEditor;
            }
        }

        public UITypeEditorEditStyle EditStyle => ValueEditor?.GetEditStyle(Context) ?? UITypeEditorEditStyle.None;

        public PropertyValueUIItem[] GetIndicators() =>
            _owner._valueService?.GetPropertyUIValueItems(Context, _property) ?? [];

        public void Invoke(PropertyValueUIItem indicator) => indicator.InvokeHandler(Context, _property, indicator);

        public Rectangle PaintPreview(Graphics graphics, Rectangle bounds)
        {
            if (ValueEditor is not { } editor || bounds.Width < 24) return bounds;
            var context = Context;
            if (!editor.GetPaintValueSupported(context)) return bounds;
            var rect = new Rectangle(bounds.Left + 3, bounds.Top + 3, 16, bounds.Height - 6);
            var state = graphics.Save();
            try
            {
                graphics.IntersectClip(rect);
                editor.PaintValue(new PaintValueEventArgs(context, Value, graphics, rect));
            }
            finally { graphics.Restore(state); }
            graphics.DrawRectangle(SystemPens.ControlDark, Rectangle.Inflate(rect, 1, 1));
            return Rectangle.FromLTRB(rect.Right + 3, bounds.Top, bounds.Right, bounds.Bottom);
        }

        public void EditCustom()
        {
            if (ValueEditor is not { } editor) return;
            _owner.EndEdit(commit: true);
            int index = _owner.IndexOf(this);
            if (index < 0) return;
            var context = Context;
            context.EditorService = new ValueEditorService(_owner, _owner.ValueBounds(index), editor.IsDropDownResizable);
            object? old = Value;
            var value = editor.EditValue(context, context, old);
            if (_owner.IsDisposed || _owner.IndexOf(this) < 0) return;
            if (!Equals(value, old) && Write(value))
            {
                _owner.LayoutRows();
                _owner.OnPropertyValueChanged(new PropertyValueChangedEventArgs(this, old));
            }
            _owner.Invalidate();
        }
    }

    private static Rectangle EditButton(Rectangle value) =>
        new(value.Right - RowHeight, value.Top, RowHeight, value.Height - 1);

    private Rectangle PaintValueEditor(Graphics graphics, PropertyItem property, Rectangle value, bool selected)
    {
        if (selected && value.Width >= RowHeight && !property.IsReadOnly)
        {
            var button = EditButton(value);
            switch (property.EditStyle)
            {
                case UITypeEditorEditStyle.DropDown:
                    ComboBoxRenderer.DrawDropDownButton(graphics, button, ComboBoxState.Normal);
                    value.Width -= button.Width;
                    break;
                case UITypeEditorEditStyle.Modal:
                    ButtonRenderer.DrawButton(graphics, button, "…", Font, false, PushButtonState.Normal);
                    value.Width -= button.Width;
                    break;
            }
        }
        return property.PaintPreview(graphics, value);
    }

    private static Rectangle IndicatorBounds(int right, int y, int index) =>
        new(right - 18 * (index + 1), y + 2, 16, 16);

    private PropertyValueUIItem? IndicatorAt(Point point)
    {
        if (_valueService == null || point.X >= SplitterPosition) return null;
        int index = RowAt(point);
        if (index < 0 || _rows[index].Item is not PropertyItem property) return null;
        var indicators = property.GetIndicators();
        for (int i = 0; i < indicators.Length; i++)
            if (IndicatorBounds(SplitterPosition, RowBounds(index).Y, i).Contains(point)) return indicators[i];
        return null;
    }

    private void ShowIndicatorTip(PropertyValueUIItem? item, Point position)
    {
        if (item == _tipItem) return;
        _tipItem = item;
        _valueTip?.Hide(this);
        if (!string.IsNullOrEmpty(item?.ToolTip))
            (_valueTip ??= new ToolTip()).Show(item.ToolTip, this, position.X, position.Y + 16, 5000);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && IndicatorAt(e.Location) is { } indicator &&
            _selected is PropertyItem property)
            property.Invoke(indicator);
        base.OnMouseDoubleClick(e);
    }

    private sealed class ValueEditorService(PropertyGrid owner, Rectangle value, bool resizable)
        : IWindowsFormsEditorService
    {
        public void CloseDropDown() => owner._valuePopup?.Dismiss();

        public DialogResult ShowDialog(Form dialog)
        {
            ArgumentNullException.ThrowIfNull(dialog);
            return owner.DesignService(typeof(IUIService)) is IUIService service
                ? service.ShowDialog(dialog)
                : dialog.ShowDialog(owner.FindForm());
        }

        public void DropDownControl(Control control)
        {
            ArgumentNullException.ThrowIfNull(control);
            Application.RequireMessageLoop(nameof(DropDownControl));
            if (owner._valuePopup != null) throw new InvalidOperationException("An editor is already open.");
            using var popup = new ValueEditorPopup();
            if (resizable) popup.FormBorderStyle = FormBorderStyle.SizableToolWindow;
            var anchor = owner.RectangleToScreen(value);
            var screen = Screen.GetWorkingArea(anchor);
            int width = Math.Min(screen.Width, Math.Max(control.Width, value.Width));
            int height = Math.Min(screen.Height, Math.Max(1, control.Height));
            int x = Math.Clamp(anchor.Right - width, screen.Left, screen.Right - width);
            int y = anchor.Bottom + height <= screen.Bottom ? anchor.Bottom : Math.Max(screen.Top, anchor.Top - height);
            var parent = control.Parent;
            var dock = control.Dock;
            var bounds = control.Bounds;
            bool waiting = false;
            void EndLoop(object? sender, EventArgs e)
            {
                if (!waiting) return;
                waiting = false;
                Application.Platform.ExitMessageLoop();
            }
            owner._valuePopup = popup;
            try
            {
                popup.Dismissed += EndLoop;
                popup.Disposed += EndLoop;
                control.Dock = DockStyle.Fill;
                popup.Controls.Add(control);
                popup.ShowAt(owner, new Point(x, y), new Size(width, height));
                control.Focus();
                if (popup.Visible)
                {
                    waiting = true;
                    Application.Platform.RunMessageLoop();
                }
            }
            finally
            {
                waiting = false;
                owner._valuePopup = null;
                popup.Dismissed -= EndLoop;
                popup.Disposed -= EndLoop;
                popup.Dismiss();
                if (!control.IsDisposed)
                {
                    control.Parent = parent is { IsDisposed: false } ? parent : null;
                    control.Dock = dock;
                    control.Bounds = bounds;
                }
                if (!owner.IsDisposed && owner.CanFocus) owner.Focus();
            }
        }
    }

    private sealed class ValueEditorPopup : PopupForm
    {
        protected override bool ShowWithoutActivation => false;
        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData is not (Keys.Escape or Keys.Return)) return base.ProcessDialogKey(keyData);
            Dismiss();
            return true;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Dismiss();
        }
    }
}
