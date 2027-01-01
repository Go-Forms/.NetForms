namespace System.ComponentModel.Design;

public abstract class ObjectSelectorEditor : UITypeEditor
{
    public bool SubObjectSelector;
    protected object? prevValue;
    protected object? currValue;
    public ObjectSelectorEditor() : this(false) { }
    public ObjectSelectorEditor(bool subObjectSelector) => SubObjectSelector = subObjectSelector;
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) is not { } service) return value;
        using var selector = new Selector(this);
        prevValue = currValue = value;
        try
        {
            FillTreeWithData(selector, context, provider);
            selector.Start(service, value);
            service.DropDownControl(selector);
            return currValue;
        }
        finally { selector.Stop(); }
    }

    public static void ApplyTreeViewThemeStyles(TreeView treeView)
    {
        ArgumentNullException.ThrowIfNull(treeView);
        treeView.HideSelection = false;
        treeView.FullRowSelect = true;
        treeView.ShowLines = false;
    }

    protected internal bool EqualsToValue(object? value) => ReferenceEquals(currValue, value);
    protected virtual void FillTreeWithData(Selector selector, ITypeDescriptorContext? context, IServiceProvider provider) => selector.Clear();
    public virtual void SetValue(object? value) => currValue = value;

    public class SelectorNode : TreeNode
    {
        public object? value;
        public SelectorNode(string label, object? value) : base(label) => this.value = value;
    }

    public class Selector : TreeView
    {
        private readonly ObjectSelectorEditor _editor;
        private IWindowsFormsEditorService? _service;
        public bool clickSeen;

        public Selector(ObjectSelectorEditor editor)
        {
            _editor = editor ?? throw new ArgumentNullException(nameof(editor));
            ApplyTreeViewThemeStyles(this);
            ShowPlusMinus = ShowRootLines = editor.SubObjectSelector;
            BorderStyle = BorderStyle.None;
            Size = new Size(200, 190);
            AfterSelect += OnAfterSelect;
        }

        public SelectorNode AddNode(string label, object? value, SelectorNode? parent)
        {
            var node = new SelectorNode(label, value);
            (parent?.Nodes ?? Nodes).Add(node);
            return node;
        }

        public void Clear() => Nodes.Clear();
        public bool SetSelection(object? value, TreeNodeCollection? nodes)
        {
            foreach (TreeNode child in nodes ?? Nodes)
            {
                if (child is SelectorNode node && ReferenceEquals(node.value, value))
                {
                    SelectedNode = child;
                    child.EnsureVisible();
                    return true;
                }
                if (child.Nodes.Count != 0 && SetSelection(value, child.Nodes)) return true;
            }
            return false;
        }

        public void Start(IWindowsFormsEditorService edSvc, object? value)
        {
            _service = edSvc;
            clickSeen = false;
            SetSelection(value, Nodes);
        }
        public void Stop() { _service = null; clickSeen = false; }

        private void Commit(TreeNode? node)
        {
            if (node is not SelectorNode choice) return;
            _editor.SetValue(choice.value);
            if (_editor.EqualsToValue(choice.value)) _service?.CloseDropDown();
        }

        protected void OnAfterSelect(object? sender, TreeViewEventArgs e)
        {
            if (!clickSeen) return;
            clickSeen = false;
            Commit(e.Node);
        }
        protected override void OnNodeMouseClick(TreeNodeMouseClickEventArgs e)
        {
            base.OnNodeMouseClick(e);
            if (e.Button == MouseButtons.Left && (clickSeen || e.Node == SelectedNode))
            {
                clickSeen = false;
                Commit(e.Node);
            }
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Commit(SelectedNode); }
            else if (e.KeyCode == Keys.Escape)
            {
                _editor.SetValue(_editor.prevValue);
                _service?.CloseDropDown();
                e.SuppressKeyPress = true;
            }
            else base.OnKeyDown(e);
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (e.KeyChar == '\r') { e.Handled = true; Commit(SelectedNode); }
            else base.OnKeyPress(e);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0201) clickSeen = true;
            base.WndProc(ref m);
            if (m.Msg == 0x0202) clickSeen = false;
        }
    }
}

public class DateTimeEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) is not { } service) return value;
        using var calendar = new MonthCalendar { MaxSelectionCount = 1 };
        var original = value is DateTime date ? date : DateTime.Today;
        if (original.Date >= calendar.MinDate && original.Date <= calendar.MaxDate) calendar.SetDate(original);
        object? result = value;
        void Select(DateTime day)
        {
            result = DateTime.SpecifyKind(day.Date.Add(original.TimeOfDay), original.Kind);
            service.CloseDropDown();
        }
        calendar.DateSelected += (_, e) => Select(e.Start);
        calendar.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; Select(calendar.SelectionStart); }
            if (e.KeyCode == Keys.Escape) { e.Handled = true; service.CloseDropDown(); }
        };
        service.DropDownControl(calendar);
        return result;
    }
}

public sealed class MultilineStringEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;
    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => false;
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (EditorServices.Windows(provider) is not { } service) return value;
        using var text = new TextBox
        {
            Multiline = true, AcceptsReturn = true, AcceptsTab = true, ScrollBars = ScrollBars.Both,
            Size = new Size(310, 170), WordWrap = false, Text = value as string ?? string.Empty
        };
        bool cancel = false;
        text.KeyDown += (_, e) =>
        {
            if (e.KeyData != (Keys.Enter | Keys.Control) && e.KeyCode != Keys.Escape) return;
            e.SuppressKeyPress = true;
            cancel = e.KeyCode == Keys.Escape;
            service.CloseDropDown();
        };
        service.DropDownControl(text);
        return cancel ? value : text.Text;
    }
}
