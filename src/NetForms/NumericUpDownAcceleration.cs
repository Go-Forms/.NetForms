using System.Collections;
using System.Collections.Generic;

namespace System.Windows.Forms;

/// <summary>A change to the increment after holding a spin button or arrow key.</summary>
public class NumericUpDownAcceleration
{
    private int _seconds;
    private decimal _increment;

    public NumericUpDownAcceleration(int seconds, decimal increment)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        ArgumentOutOfRangeException.ThrowIfNegative(increment);
        _seconds = seconds;
        _increment = increment;
    }

    public int Seconds
    {
        get => _seconds;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(_seconds));
            _seconds = value;
        }
    }

    public decimal Increment
    {
        get => _increment;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(_increment));
            _increment = value;
        }
    }
}

public class NumericUpDownAccelerationCollection : MarshalByRefObject, ICollection<NumericUpDownAcceleration>
{
    private readonly List<NumericUpDownAcceleration> _items = new();

    public int Count => _items.Count;
    public bool IsReadOnly => false;
    public NumericUpDownAcceleration this[int index] => _items[index];

    public void Add(NumericUpDownAcceleration acceleration)
    {
        ArgumentNullException.ThrowIfNull(acceleration);
        int index = _items.Count;
        while (index > 0 && _items[index - 1].Seconds > acceleration.Seconds) index--;
        _items.Insert(index, acceleration);
    }

    public void AddRange(params NumericUpDownAcceleration[] accelerations)
    {
        ArgumentNullException.ThrowIfNull(accelerations);
        foreach (var acceleration in accelerations) ArgumentNullException.ThrowIfNull(acceleration);
        foreach (var acceleration in accelerations) Add(acceleration);
    }

    public void Clear() => _items.Clear();
    public bool Contains(NumericUpDownAcceleration acceleration) => _items.Contains(acceleration);
    public void CopyTo(NumericUpDownAcceleration[] array, int index) => _items.CopyTo(array, index);
    public bool Remove(NumericUpDownAcceleration acceleration) => _items.Remove(acceleration);
    public IEnumerator<NumericUpDownAcceleration> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
