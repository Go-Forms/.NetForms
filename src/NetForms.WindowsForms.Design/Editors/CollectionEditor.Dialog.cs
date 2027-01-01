namespace System.ComponentModel.Design;

public partial class CollectionEditor
{
    // Keep list membership and ordering local to the dialog until OK. Record individual property
    // changes too, because a PropertyGrid edits the selected objects in place.
    private sealed class DefaultCollectionForm : CollectionForm
    {
        private readonly CollectionEditor _owner;
        private readonly ListBox _list = new() { IntegralHeight = false, Name = "members" };
        private readonly PropertyGrid _properties = new() { Name = "properties" };
        private readonly ComboBox _types = new() { DropDownStyle = ComboBoxStyle.DropDownList, Name = "types" };
        private readonly TextBox _text = new() { Name = "value" };
        private readonly List<object> _values = new();
        private readonly List<object> _created = new();
        private readonly List<(object Target, PropertyDescriptor Property, object? Before)> _changes = new();
        private bool _updating;

        internal DefaultCollectionForm(CollectionEditor editor) : base(editor)
        {
            _owner = editor;
            bool ru = EditorServices.Russian;
            Text = ru ? "Элементы коллекции" : "Collection editor";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(630, 400);
            MinimumSize = new Size(530, 320);
            _list.Bounds = new Rectangle(12, 12, 222, 279);
            _list.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom;
            _list.SelectionMode = CanSelectMultipleInstances() ? SelectionMode.MultiExtended : SelectionMode.One;
            _list.SelectedIndexChanged += (_, _) => SelectMembers();
            _types.Bounds = new Rectangle(12, 300, 137, 25);
            _types.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            foreach (var type in NewItemTypes) _types.Items.Add(type.Name);
            if (_types.Items.Count > 0) _types.SelectedIndex = 0;
            _properties.Bounds = new Rectangle(245, 12, 373, 341);
            _properties.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _properties.TrackPropertyWrite = (target, property, previous) => _changes.Add((target, property, previous));
            _properties.PropertyValueChanged += (_, _) => RedrawLabels();
            _text.Bounds = new Rectangle(246, 13, 371, 25);
            _text.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            _text.TextChanged += (_, _) => EditScalar();
            Controls.AddRange(_list, _types, _properties, _text);
            AddButton("add", ru ? "Добавить" : "Add", 154, 298, 80, AddMember);
            AddButton("remove", ru ? "Удалить" : "Remove", 12, 330, 80, RemoveMembers);
            AddButton("up", ru ? "Вверх" : "Up", 98, 330, 65, () => MoveMember(-1));
            AddButton("down", ru ? "Вниз" : "Down", 169, 330, 65, () => MoveMember(1));
            AddButton("help", ru ? "Справка" : "Help", 12, 361, 84, editor.ShowHelp);
            var ok = AddButton("ok", "OK", 434, 361, 88, null);
            var cancel = AddButton("cancel", ru ? "Отмена" : "Cancel", 530, 361, 88, null);
            ok.Anchor = cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private Button AddButton(string name, string text, int x, int y, int width, Action? action)
        {
            var button = new Button { Name = name, Text = text, Bounds = new Rectangle(x, y, width, 27),
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom };
            if (action != null) button.Click += (_, _) =>
            {
                try { action(); }
                catch (Exception ex) { DisplayError(ex); }
            };
            Controls.Add(button);
            return button;
        }

        protected override void OnEditValueChanged()
        {
            _values.Clear();
            _values.AddRange(Items);
            Rebuild(0);
        }

        private void Rebuild(int index)
        {
            _updating = true;
            try
            {
                _list.Items.Clear();
                foreach (var item in _values) _list.Items.Add(_owner.GetDisplayText(item));
                if (_values.Count > 0) _list.SelectedIndex = Math.Clamp(index, 0, _values.Count - 1);
            }
            finally { _updating = false; }
            SelectMembers();
        }

        private void SelectMembers()
        {
            if (_updating) return;
            _updating = true;
            try
            {
                object[] selected = _list.SelectedIndices.Cast<int>().Select(i => _values[i]).ToArray();
                var value = selected.Length == 1 ? selected[0] : null;
                bool scalar = value is string || value?.GetType().IsPrimitive == true || value?.GetType().IsEnum == true;
                _text.Visible = scalar;
                _properties.Visible = !scalar;
                _properties.SelectedObjects = scalar ? [] : selected;
                if (scalar) _text.Text = TypeDescriptor.GetConverter(value!).ConvertToString(value) ?? string.Empty;
            }
            finally { _updating = false; }
        }

        private void EditScalar()
        {
            if (_updating || _list.SelectedIndex < 0) return;
            int index = _list.SelectedIndex;
            var converter = TypeDescriptor.GetConverter(_values[index]);
            if (!converter.IsValid(_text.Text)) return;
            if (converter.ConvertFromString(_text.Text) is { } converted)
            {
                _values[index] = converted;
                RedrawLabels();
            }
        }

        private void RedrawLabels()
        {
            _updating = true;
            try
            {
                for (int i = 0; i < _values.Count; i++)
                    _list.Items[i] = _owner.GetDisplayText(_values[i]);
            }
            finally { _updating = false; }
        }

        private void AddMember()
        {
            if (_types.SelectedIndex < 0) return;
            var item = CreateInstance(NewItemTypes[_types.SelectedIndex]);
            if (item == null) return;
            foreach (var entry in _owner.GetObjectsFromInstance(item).Cast<object>())
            {
                _created.Add(entry);
                _values.Add(entry);
            }
            Rebuild(_values.Count - 1);
        }

        private void RemoveMembers()
        {
            int index = _list.SelectedIndex;
            foreach (var i in _list.SelectedIndices.Cast<int>().OrderDescending().ToArray())
                if (CanRemoveInstance(_values[i])) _values.RemoveAt(i);
            Rebuild(index);
        }

        private void MoveMember(int delta)
        {
            int index = _list.SelectedIndex, destination = index + delta;
            if (index < 0 || (uint)destination >= (uint)_values.Count) return;
            (_values[index], _values[destination]) = (_values[destination], _values[index]);
            Rebuild(destination);
        }

        protected internal override DialogResult ShowEditorDialog(IWindowsFormsEditorService edSvc)
        {
            var original = Items;
            bool applied = false;
            try
            {
                var result = base.ShowEditorDialog(edSvc);
                if (result != DialogResult.OK) return result;
                if (!original.SequenceEqual(_values) || _changes.Count != 0)
                {
                    if (Context?.OnComponentChanging() == false) return DialogResult.Cancel;
                    var value = EditValue ?? (CollectionType.IsArray ? null : CreateInstance(CollectionType));
                    var newValue = _owner.SetItems(value, _values.ToArray());
                    var retained = new HashSet<object>(_values, ReferenceEqualityComparer.Instance);
                    foreach (var item in original.Concat(_created).Distinct(ReferenceEqualityComparer.Instance))
                        if (!retained.Contains(item)) DestroyInstance(item);
                    EditValue = newValue;
                    Context?.OnComponentChanged();
                }
                else foreach (var item in _created) DestroyInstance(item);
                applied = true;
                return DialogResult.OK;
            }
            finally
            {
                if (!applied)
                {
                    foreach (var change in _changes.AsEnumerable().Reverse())
                        if (!change.Property.IsReadOnly) change.Property.SetValue(change.Target, change.Before);
                    foreach (var item in _created) DestroyInstance(item);
                    _owner.CancelChanges();
                }
                _created.Clear();
                _changes.Clear();
            }
        }
    }
}
