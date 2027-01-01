using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class ListBox
{
    private IntegerCollection? _tabOffsets;
    private bool _useCustomTabOffsets;
    private bool _useTabStops = true;

    [Category("Behavior")]
    [Browsable(false)]
    [DefaultValue(false)]
    public bool UseCustomTabOffsets
    {
        get => _useCustomTabOffsets;
        set
        {
            if (_useCustomTabOffsets == value) return;
            _useCustomTabOffsets = value;
            Invalidate();
        }
    }

    [Category("Behavior")]
    [Description("The custom tab stops in dialog units.")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public IntegerCollection CustomTabOffsets => _tabOffsets ??= new IntegerCollection(this);

    public class IntegerCollection : IList
    {
        private readonly List<int> _values = new();
        private readonly ListBox _owner;

        public IntegerCollection(ListBox owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        public int Count => _values.Count;
        public int this[int index]
        {
            get => _values[index];
            set
            {
                _values[index] = value;
                _owner.Invalidate();
            }
        }

        public int Add(int item)
        {
            int index = _values.BinarySearch(item);
            if (index >= 0) return index;
            _values.Insert(~index, item);
            _owner.Invalidate();
            return ~index;
        }

        public void AddRange(params int[] items)
        {
            ArgumentNullException.ThrowIfNull(items);
            foreach (int i in items) Add(i);
        }

        public void AddRange(IntegerCollection value)
        {
            ArgumentNullException.ThrowIfNull(value);
            AddRange(value._values.ToArray());
        }

        public void Clear()
        {
            _values.Clear();
            _owner.Invalidate();
        }

        public bool Contains(int item) => _values.Contains(item);
        public int IndexOf(int item) => _values.IndexOf(item);
        public void CopyTo(Array destination, int index) => ((ICollection)_values).CopyTo(destination, index);
        public IEnumerator GetEnumerator() => _values.GetEnumerator();

        public void Remove(int item)
        {
            if (_values.Remove(item)) _owner.Invalidate();
        }

        public void RemoveAt(int index)
        {
            _values.RemoveAt(index);
            _owner.Invalidate();
        }

        private static int Integer(object? value, string name) =>
            value is int n ? n : throw new ArgumentException("Expected an integer.", name);

        bool IList.IsFixedSize => false;
        bool IList.IsReadOnly => false;
        bool ICollection.IsSynchronized => true;
        object ICollection.SyncRoot => this;
        object? IList.this[int index] { get => this[index]; set => this[index] = Integer(value, nameof(value)); }
        int IList.Add(object? item) => Add(Integer(item, nameof(item)));
        bool IList.Contains(object? value) => value is int n && Contains(n);
        int IList.IndexOf(object? value) => value is int n ? IndexOf(n) : -1;
        void IList.Insert(int index, object? value) => throw new NotSupportedException();
        void IList.Remove(object? value) => Remove(Integer(value, nameof(value)));
    }

    private protected void DrawItemText(Graphics graphics, string? text, Font font, Rectangle bounds, Color color)
    {
        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        if (string.IsNullOrEmpty(text)) return;
        bool compatible = this is CheckedListBox { UseCompatibleTextRendering: true };
        if (!text.Contains('\t') || (!UseTabStops && !UseCustomTabOffsets))
        {
            CompatibleText.Draw(graphics, text, font, bounds, color, flags, compatible);
            return;
        }

        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        const TextFormatFlags measure = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int average = Math.Max(1, (TextRenderer.MeasureText(letters, font, Size.Empty, measure).Width / 26 + 1) / 2);
        var offsets = UseCustomTabOffsets ? _tabOffsets : null;
        long repeat = offsets is { Count: 1 } && offsets[0] > 0 ? Math.Max(1, (long)offsets[0] * average / 4) : 8L * average;
        long x = 0;
        foreach (string part in text.Split('\t'))
        {
            if (x >= bounds.Width) break;
            var field = new Rectangle(bounds.X + (int)x, bounds.Y, bounds.Width - (int)x, bounds.Height);
            CompatibleText.Draw(graphics, part, font, field, color, flags, compatible);
            if (part.Length > 0) x += TextRenderer.MeasureText(part, font, Size.Empty, measure).Width;
            long next = (x / repeat + 1) * repeat;
            if (offsets is { Count: > 1 })
            {
                for (int i = 0; i < offsets.Count; i++)
                {
                    long stop = (long)offsets[i] * average / 4;
                    if (stop > x) { next = stop; break; }
                }
            }
            x = next;
        }
    }
}
