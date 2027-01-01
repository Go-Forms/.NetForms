namespace System.Windows.Forms.Design;

public sealed class EventHandlerService(Control? focusWnd)
{
    private readonly List<object> _stack = new();
    public Control? FocusWindow { get; } = focusWnd;
    public event EventHandler? EventHandlerChanged;

    public object? GetHandler(Type handlerType)
    {
        ArgumentNullException.ThrowIfNull(handlerType);
        return _stack.FindLast(handlerType.IsInstanceOfType);
    }

    public void PushHandler(object handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _stack.Add(handler);
        EventHandlerChanged?.Invoke(this, EventArgs.Empty);
    }

    public void PopHandler(object handler)
    {
        int index = _stack.FindLastIndex(item => ReferenceEquals(item, handler));
        if (index < 0) return;
        _stack.RemoveRange(index, _stack.Count - index);
        EventHandlerChanged?.Invoke(this, EventArgs.Empty);
    }
}
