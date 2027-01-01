namespace System.Windows.Forms.Design.Behavior;

public class GlyphCollection : CollectionBase
{
    public GlyphCollection() { }
    public GlyphCollection(GlyphCollection value) => AddRange(value);
    public GlyphCollection(Glyph[] value) => AddRange(value);
    public Glyph this[int index] { get => (Glyph)List[index]!; set => List[index] = value; }
    public int Add(Glyph value) => List.Add(value);
    public void Insert(int index, Glyph value) => List.Insert(index, value);
    public void Remove(Glyph value) => List.Remove(value);
    public int IndexOf(Glyph value) => List.IndexOf(value);
    public bool Contains(Glyph value) => List.Contains(value);
    public void CopyTo(Glyph[] array, int index) => List.CopyTo(array, index);
    public void AddRange(params Glyph[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        foreach (var item in value) Add(item);
    }
    public void AddRange(GlyphCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        AddRange(value.Cast<Glyph>().ToArray());
    }
}

public sealed class BehaviorServiceAdornerCollection : CollectionBase
{
    private readonly BehaviorService? _service;
    public BehaviorServiceAdornerCollection(BehaviorService behaviorService) => _service = behaviorService;
    public BehaviorServiceAdornerCollection(BehaviorServiceAdornerCollection value) => AddRange(value);
    public BehaviorServiceAdornerCollection(Adorner[] value) => AddRange(value);
    public Adorner this[int index] { get => (Adorner)List[index]!; set => List[index] = value; }
    public int Add(Adorner value) => List.Add(value);
    public void Insert(int index, Adorner value) => List.Insert(index, value);
    public void Remove(Adorner value) => List.Remove(value);
    public int IndexOf(Adorner value) => List.IndexOf(value);
    public bool Contains(Adorner value) => List.Contains(value);
    public void CopyTo(Adorner[] array, int index) => List.CopyTo(array, index);
    public void AddRange(params Adorner[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        foreach (var item in value) Add(item);
    }
    public void AddRange(BehaviorServiceAdornerCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        AddRange(value.Cast<Adorner>().ToArray());
    }

    public new BehaviorServiceAdornerCollectionEnumerator GetEnumerator() => new(this);
    protected override void OnInsertComplete(int index, object? value) => Attach(value);
    protected override void OnSetComplete(int index, object? oldValue, object? newValue) => Attach(newValue);
    private void Attach(object? value)
    {
        if (_service != null && value is Adorner adorner) adorner.BehaviorService = _service;
    }
}

public class BehaviorServiceAdornerCollectionEnumerator : IEnumerator
{
    private readonly IEnumerator _items;
    public BehaviorServiceAdornerCollectionEnumerator(BehaviorServiceAdornerCollection mappings) =>
        _items = ((IEnumerable)mappings).GetEnumerator();
    public bool MoveNext() => _items.MoveNext();
    public void Reset() => _items.Reset();
    public Adorner Current => (Adorner)_items.Current!;
    object IEnumerator.Current => Current;
}
