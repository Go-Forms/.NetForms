using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using NetForms.Platform;

namespace System.Windows.Forms;

/// <summary>A system cursor or a cursor image with a hot spot.</summary>
[System.ComponentModel.TypeConverter(typeof(CursorConverter))]
public sealed partial class Cursor : IDisposable, System.Runtime.Serialization.ISerializable
{
    void System.Runtime.Serialization.ISerializable.GetObjectData(System.Runtime.Serialization.SerializationInfo info,
        System.Runtime.Serialization.StreamingContext context) =>
        throw new PlatformNotSupportedException("Use CursorConverter to store a cursor.");

    private Cursor(string name, bool named) => Name = name;

    /// <summary>A cursor the platform knows by name (the Cursors set).</summary>
    internal static Cursor Named(string name) => new(name, named: true);

    /// <summary>Reads a cursor without taking ownership of the stream.</summary>
    public Cursor(System.IO.Stream stream) : this(stream, false) { }

    public Cursor(string fileName) : this(OpenFile(fileName), true) { }

    public Cursor(Type type, string resource) : this(type.Module.Assembly.GetManifestResourceStream(type, resource)
        ?? throw new ArgumentException($"Resource '{resource}' cannot be found in class '{type.FullName}'."), true) { }

    private Cursor(System.IO.Stream stream, bool owned)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            Name = "System.Windows.Forms.Cursor";
            using var buffer = new System.IO.MemoryStream();
            stream.CopyTo(buffer);
            _source = buffer.ToArray();
            (_image, _hotSpot) = Decode(_source);
        }
        finally { if (owned) stream.Dispose(); }
    }

    public Cursor(IntPtr handle)
    {
        if (handle == IntPtr.Zero) throw new ArgumentException("Parameter is not valid.", nameof(handle));
        Name = "System.Windows.Forms.Cursor";
        _borrowed = true;
        _handle = new System.Drawing.WindowsBitmap.IconHandle(handle, ownsHandle: false);
        if (OperatingSystem.IsWindows()) _image = System.Drawing.WindowsBitmap.ReadIcon(handle, out _hotSpot);
    }

    private static System.IO.Stream OpenFile(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return System.IO.File.OpenRead(fileName.Replace('\\', System.IO.Path.DirectorySeparatorChar));
    }

    private System.Drawing.Bitmap? _image;

    internal string Name { get; }

    public System.Drawing.Size Size { get; } = new(32, 32);

    public System.Drawing.Point HotSpot { get { LoadSystemImage(); return _hotSpot; } }

    public object? Tag { get; set; }

    public void Draw(System.Drawing.Graphics g, System.Drawing.Rectangle targetRect)
    {
        LoadSystemImage();
        if (_image != null) g.DrawImage(_image, targetRect.X, targetRect.Y, Size.Width, Size.Height);
    }

    public void DrawStretched(System.Drawing.Graphics g, System.Drawing.Rectangle targetRect)
    {
        LoadSystemImage();
        if (_image != null) g.DrawImage(_image, targetRect);
    }

    private static Cursor? s_current;

    /// <summary>
    /// The cursor shown now. Setting it shows it on the active form until the mouse moves (WM_SETCURSOR
    /// then restores the control's cursor) - enough for the wait cursor of a blocking operation.
    /// </summary>
    public static Cursor? Current
    {
        get => s_current ?? Cursors.Default;
        set
        {
            s_current = value;
            Form.ActiveForm?.ShowCursorNow(value ?? Cursors.Default);
        }
    }

    // A view host has no system cursor of its own. Keep its logical position
    // and clipping region isolated from other, independently installed hosts.
    private sealed class PointerState
    {
        internal Point Position;
        internal Rectangle Clip;

        internal Point Move(Point value)
        {
            if (Clip.Width > 0 && Clip.Height > 0)
            {
                value.X = Math.Clamp(value.X, Clip.Left, (int)Math.Min(int.MaxValue, (long)Clip.Left + Clip.Width - 1));
                value.Y = Math.Clamp(value.Y, Clip.Top, (int)Math.Min(int.MaxValue, (long)Clip.Top + Clip.Height - 1));
            }
            return Position = value;
        }
    }

    private static readonly ConditionalWeakTable<IPlatform, PointerState> s_pointers = new();

    public static Point Position
    {
        get
        {
            var host = Application.Platform;
            return host.Desktop?.CursorPosition ?? s_pointers.GetOrCreateValue(host).Position;
        }
        set
        {
            var host = Application.Platform;
            if (host.Desktop is { } desktop) desktop.CursorPosition = value;
            else s_pointers.GetOrCreateValue(host).Move(value);
        }
    }

    public static Rectangle Clip
    {
        get
        {
            var host = Application.Platform;
            if (host.Desktop is { } desktop) return desktop.CursorClip;
            var bounds = s_pointers.GetOrCreateValue(host).Clip;
            return bounds.IsEmpty ? SystemInformation.VirtualScreen : bounds;
        }
        set
        {
            var host = Application.Platform;
            if (host.Desktop is { } desktop) desktop.CursorClip = value;
            else
            {
                var pointer = s_pointers.GetOrCreateValue(host);
                pointer.Clip = value;
                pointer.Move(pointer.Position);
            }
        }
    }

    internal static Point RecordPointer(Point position)
    {
        var host = Application.Platform;
        // A system cursor already arrives clipped. Never warp it in response
        // to an input event, which would produce a feedback loop.
        return host.Desktop != null ? position : s_pointers.GetOrCreateValue(host).Move(position);
    }

    [ThreadStatic] private static int t_hideCount;
    internal static Cursor Invisible { get; } = Named("None");
    internal static bool IsHidden => t_hideCount > 0;

    public static void Hide()
    {
        if (++t_hideCount == 1) Form.ActiveForm?.UpdateCursor();
    }

    public static void Show()
    {
        if (t_hideCount > 0 && --t_hideCount == 0) Form.ActiveForm?.UpdateCursor();
    }

    public void Dispose()
    {
        if (!IsCustom || _disposed) return;
        _disposed = true;
        _handle?.Dispose();
        _image?.Dispose();
    }

    public override string ToString() => "[Cursor: " + Name + "]";

    public override bool Equals(object? obj) => obj is Cursor c && (ReferenceEquals(this, c) ||
        (!IsCustom && !c.IsCustom && Identity == c.Identity) ||
        (!_disposed && !c._disposed && OperatingSystem.IsWindows() &&
         (_borrowed || c._borrowed) && Handle != IntPtr.Zero && Handle == c.Handle));

    public override int GetHashCode() => OperatingSystem.IsWindows() && !_disposed
        ? Handle.GetHashCode() : Identity.GetHashCode();

    public static bool operator ==(Cursor? left, Cursor? right) => left is null ? right is null : left.Equals(right);

    public static bool operator !=(Cursor? left, Cursor? right) => !(left == right);
}

public static class Cursors
{
    public static Cursor Default { get; } = Cursor.Named("Default");
    public static Cursor Arrow { get; } = Cursor.Named("Arrow");
    public static Cursor Hand { get; } = Cursor.Named("Hand");
    public static Cursor IBeam { get; } = Cursor.Named("IBeam");
    public static Cursor WaitCursor { get; } = Cursor.Named("Wait");
    public static Cursor Cross { get; } = Cursor.Named("Cross");
    public static Cursor No { get; } = Cursor.Named("No");
    public static Cursor SizeAll { get; } = Cursor.Named("SizeAll");
    public static Cursor SizeNS { get; } = Cursor.Named("SizeNS");
    public static Cursor SizeWE { get; } = Cursor.Named("SizeWE");
    public static Cursor SizeNESW { get; } = Cursor.Named("SizeNESW");
    public static Cursor SizeNWSE { get; } = Cursor.Named("SizeNWSE");
    public static Cursor Help { get; } = Cursor.Named("Help");
    public static Cursor AppStarting { get; } = Cursor.Named("AppStarting");
    public static Cursor HSplit { get; } = Cursor.Named("HSplit");
    public static Cursor VSplit { get; } = Cursor.Named("VSplit");
    public static Cursor UpArrow { get; } = Cursor.Named("UpArrow");

    public static Cursor NoMove2D { get; } = Cursor.Named(nameof(NoMove2D));
    public static Cursor NoMoveHoriz { get; } = Cursor.Named(nameof(NoMoveHoriz));
    public static Cursor NoMoveVert { get; } = Cursor.Named(nameof(NoMoveVert));
    public static Cursor PanEast { get; } = Cursor.Named(nameof(PanEast));
    public static Cursor PanNE { get; } = Cursor.Named(nameof(PanNE));
    public static Cursor PanNorth { get; } = Cursor.Named(nameof(PanNorth));
    public static Cursor PanNW { get; } = Cursor.Named(nameof(PanNW));
    public static Cursor PanSE { get; } = Cursor.Named(nameof(PanSE));
    public static Cursor PanSouth { get; } = Cursor.Named(nameof(PanSouth));
    public static Cursor PanSW { get; } = Cursor.Named(nameof(PanSW));
    public static Cursor PanWest { get; } = Cursor.Named(nameof(PanWest));

    // The OLE drag cursors (not public in WinForms either): what a drag shows while GiveFeedback keeps the defaults.
    internal static Cursor DragCopy { get; } = Cursor.Named("DragCopy");
    internal static Cursor DragMove { get; } = Cursor.Named("DragMove");
    internal static Cursor DragLink { get; } = Cursor.Named("DragLink");
}
