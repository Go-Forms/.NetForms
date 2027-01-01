using System;
using System.IO;

namespace System.Windows.Forms;

public interface IFileReaderService
{
    Stream OpenFileFromSource(string relativePath);
}

public interface ICommandExecutor
{
    void Execute();
}

public interface IAsyncDropTarget : IDropTarget
{
    void OnAsyncDragDrop(DragEventArgs e);
}

public enum SecurityIDType
{
    User = 1,
    Group = 2,
    Domain = 3,
    Alias = 4,
    WellKnownGroup = 5,
    DeletedAccount = 6,
    Invalid = 7,
    Unknown = 8,
    Computer = 9,
}

public enum StructFormat
{
    Ansi = 1,
    Unicode = 2,
    Auto = 3,
}

public sealed class WindowsFormsSection
{
    public bool JitDebugging { get; set; }
}

public delegate void UpDownEventHandler(object? source, UpDownEventArgs e);

public class UpDownEventArgs(int buttonPushed) : EventArgs
{
    public int ButtonID { get; } = buttonPushed;
}

public delegate void NavigateEventHandler(object? sender, NavigateEventArgs ne);

public class NavigateEventArgs(bool isForward) : EventArgs
{
    public bool Forward { get; } = isForward;
}

public delegate void DateBoldEventHandler(object? sender, DateBoldEventArgs e);

public class DateBoldEventArgs : EventArgs
{
    internal DateBoldEventArgs(DateTime start, int size) => (StartDate, Size) = (start, size);

    public DateTime StartDate { get; }
    public int Size { get; }
    public int[]? DaysToBold { get; set; }

    internal int IndexOf(DateTime date) => (date.Year - StartDate.Year) * 12 + date.Month - StartDate.Month;
    internal bool IsBold(DateTime date)
    {
        int index = IndexOf(date);
        return DaysToBold is { } masks && (uint)index < (uint)masks.Length &&
            (masks[index] & (1 << (date.Day - 1))) != 0;
    }
}
