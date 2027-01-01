using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;

namespace System.Windows.Forms;

public partial class StatusBar
{
    public class StatusBarPanelCollection : IList, IEnumerable<StatusBarPanel>
    {
        private readonly ClassicBarItems<StatusBarPanel> _items;
        public StatusBarPanelCollection(StatusBar owner)
        {
            ArgumentNullException.ThrowIfNull(owner);
            _items = new(item => item.Name, item => item.Parent != null,
                (item, attach) => item.SetParent(attach ? owner : null), owner.ItemsChanged);
        }

        public int Count => _items.Items.Count;
        public bool IsReadOnly => false;
        public virtual StatusBarPanel this[int index]
        {
            get => _items.Items[index];
            set => _items.Replace(index, value);
        }

        public virtual StatusBarPanel? this[string? key] => _items.ByKey(key);

        public virtual StatusBarPanel Add(string? text)
        {
            var panel = new StatusBarPanel { Text = text ?? string.Empty };
            Add(panel);
            return panel;
        }

        public virtual int Add(StatusBarPanel value)
        {
            int index = Count;
            Insert(index, value);
            return index;
        }

        public virtual void AddRange(StatusBarPanel[] panels) => _items.AddRange(panels);
        public virtual void Insert(int index, StatusBarPanel value) => _items.Insert(index, value);
        public virtual void Clear() => _items.Clear();
        public bool Contains(StatusBarPanel panel) => _items.Items.Contains(panel);
        public int IndexOf(StatusBarPanel panel) => _items.Items.IndexOf(panel);
        public virtual bool ContainsKey(string? key) => IndexOfKey(key) >= 0;
        public virtual int IndexOfKey(string? key) => _items.IndexOfKey(key);

        public virtual void Remove(StatusBarPanel value)
        {
            int index = IndexOf(value);
            if (index >= 0) RemoveAt(index);
        }

        public virtual void RemoveAt(int index) => _items.RemoveAt(index);

        public virtual void RemoveByKey(string? key)
        {
            int index = IndexOfKey(key);
            if (index >= 0) RemoveAt(index);
        }

        public IEnumerator GetEnumerator() => _items.Items.GetEnumerator();
        IEnumerator<StatusBarPanel> IEnumerable<StatusBarPanel>.GetEnumerator() => _items.Items.GetEnumerator();

        private static StatusBarPanel Require(object? item) =>
            item as StatusBarPanel ?? throw new ArgumentException("Expected a StatusBarPanel.", nameof(item));

        bool IList.IsFixedSize => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items.Items).CopyTo(array, index);
        object? IList.this[int index] { get => this[index]; set => this[index] = Require(value); }
        int IList.Add(object? value) => Add(Require(value));
        void IList.Insert(int index, object? value) => Insert(index, Require(value));
        bool IList.Contains(object? value) => value is StatusBarPanel item && Contains(item);
        int IList.IndexOf(object? value) => value is StatusBarPanel item ? IndexOf(item) : -1;
        void IList.Remove(object? value) { if (value is StatusBarPanel item) Remove(item); }
    }

    [DefaultValue(DockStyle.Bottom)]
    public override DockStyle Dock { get => base.Dock; set => base.Dock = value; }

    [DefaultValue(false)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }

    [Browsable(false)]
    public new ImeMode ImeMode { get => base.ImeMode; set => base.ImeMode = value; }

    [Browsable(false)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    [Browsable(false)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    [Browsable(false)]
    public override Image? BackgroundImage { get => base.BackgroundImage; set => base.BackgroundImage = value; }

    [Browsable(false)]
    public override ImageLayout BackgroundImageLayout { get => base.BackgroundImageLayout; set => base.BackgroundImageLayout = value; }

    protected override bool DoubleBuffered { get => base.DoubleBuffered; set => base.DoubleBuffered = value; }

    [AllowNull]
    public override Font Font { get => base.Font; set => base.Font = value!; }

    [AllowNull]
    public override string Text { get => base.Text; set => base.Text = value ?? string.Empty; }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackColorChanged
    {
        add => base.BackColorChanged += value;
        remove => base.BackColorChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageChanged
    {
        add => base.BackgroundImageChanged += value;
        remove => base.BackgroundImageChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageLayoutChanged
    {
        add => base.BackgroundImageLayoutChanged += value;
        remove => base.BackgroundImageLayoutChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? ForeColorChanged
    {
        add => base.ForeColorChanged += value;
        remove => base.ForeColorChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? ImeModeChanged
    {
        add => base.ImeModeChanged += value;
        remove => base.ImeModeChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event PaintEventHandler? Paint
    {
        add => base.Paint += value;
        remove => base.Paint -= value;
    }
}
