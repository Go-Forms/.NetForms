using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;

namespace System.Windows.Forms;

public partial class ToolBar
{
    public class ToolBarButtonCollection : IList, IEnumerable<ToolBarButton>
    {
        private readonly ClassicBarItems<ToolBarButton> _items;
        public ToolBarButtonCollection(ToolBar owner)
        {
            ArgumentNullException.ThrowIfNull(owner);
            _items = new(item => item.Name, item => item.Parent != null,
                (item, attach) => item.SetParent(attach ? owner : null), owner.ItemsChanged);
        }

        public int Count => _items.Items.Count;
        public bool IsReadOnly => false;
        public virtual ToolBarButton this[int index]
        {
            get => _items.Items[index];
            set => _items.Replace(index, value);
        }

        public virtual ToolBarButton? this[string? key] => _items.ByKey(key);

        public int Add(string? text) => Add(new ToolBarButton(text));

        public int Add(ToolBarButton button)
        {
            int index = Count;
            Insert(index, button);
            return index;
        }

        public void AddRange(ToolBarButton[] buttons) => _items.AddRange(buttons);
        public void Insert(int index, ToolBarButton button) => _items.Insert(index, button);
        public void Clear() => _items.Clear();
        public bool Contains(ToolBarButton button) => _items.Items.Contains(button);
        public int IndexOf(ToolBarButton button) => _items.Items.IndexOf(button);
        public virtual bool ContainsKey(string? key) => IndexOfKey(key) >= 0;
        public virtual int IndexOfKey(string? key) => _items.IndexOfKey(key);

        public void Remove(ToolBarButton button)
        {
            int index = IndexOf(button);
            if (index >= 0) RemoveAt(index);
        }

        public void RemoveAt(int index) => _items.RemoveAt(index);

        public virtual void RemoveByKey(string? key)
        {
            int index = IndexOfKey(key);
            if (index >= 0) RemoveAt(index);
        }

        public IEnumerator GetEnumerator() => _items.Items.GetEnumerator();
        IEnumerator<ToolBarButton> IEnumerable<ToolBarButton>.GetEnumerator() => _items.Items.GetEnumerator();

        private static ToolBarButton Require(object? item) =>
            item as ToolBarButton ?? throw new ArgumentException("Expected a ToolBarButton.", nameof(item));

        bool IList.IsFixedSize => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items.Items).CopyTo(array, index);
        object? IList.this[int index] { get => this[index]; set => this[index] = Require(value); }
        int IList.Add(object? value) => Add(Require(value));
        void IList.Insert(int index, object? value) => Insert(index, Require(value));
        bool IList.Contains(object? value) => value is ToolBarButton item && Contains(item);
        int IList.IndexOf(object? value) => value is ToolBarButton item ? IndexOf(item) : -1;
        void IList.Remove(object? value) { if (value is ToolBarButton item) Remove(item); }
    }

    [DefaultValue(DockStyle.Top)]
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

    [Browsable(false)]
    public override RightToLeft RightToLeft { get => base.RightToLeft; set => base.RightToLeft = value; }

    [Browsable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    [DefaultValue(true)]
    public override bool AutoSize { get => base.AutoSize; set => base.AutoSize = value; }

    [Browsable(true)]
    public new event EventHandler? AutoSizeChanged
    {
        add => base.AutoSizeChanged += value;
        remove => base.AutoSizeChanged -= value;
    }

    [AllowNull]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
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

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? RightToLeftChanged
    {
        add => base.RightToLeftChanged += value;
        remove => base.RightToLeftChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? TextChanged
    {
        add => base.TextChanged += value;
        remove => base.TextChanged -= value;
    }
}
