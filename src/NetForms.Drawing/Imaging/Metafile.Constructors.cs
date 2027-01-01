using System;
using System.IO;

namespace System.Drawing.Imaging;

public sealed partial class Metafile
{
    public Metafile(IntPtr referenceHdc, EmfType emfType)
        : this(null, null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, emfType, null) { }

    public Metafile(IntPtr referenceHdc, EmfType emfType, string? description)
        : this(null, null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, emfType, description) { }

    public Metafile(IntPtr referenceHdc, Rectangle frameRect)
        : this(null, null, referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null) { }

    public Metafile(IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit)
        : this(null, null, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null) { }

    public Metafile(IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(null, null, referenceHdc, frameRect, frameUnit, type, null) { }

    public Metafile(IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type, string? desc)
        : this(null, null, referenceHdc, frameRect, frameUnit, type, desc) { }

    public Metafile(IntPtr referenceHdc, RectangleF frameRect)
        : this(null, null, referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null) { }

    public Metafile(IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit)
        : this(null, null, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null) { }

    public Metafile(IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(null, null, referenceHdc, frameRect, frameUnit, type, null) { }

    public Metafile(IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
        : this(null, null, referenceHdc, frameRect, frameUnit, type, description) { }

    public Metafile(Stream stream, IntPtr referenceHdc)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null) { }

    public Metafile(Stream stream, IntPtr referenceHdc, EmfType type)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, null) { }

    public Metafile(Stream stream, IntPtr referenceHdc, EmfType type, string? description)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, description) { }

    public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null) { }

    public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null) { }

    public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, frameUnit, type, null) { }

    public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, frameUnit, type, description) { }

    public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null) { }

    public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null) { }

    public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, frameUnit, type, null) { }

    public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
        : this(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, frameUnit, type, description) { }

    public Metafile(string fileName, IntPtr referenceHdc)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null) { }

    public Metafile(string fileName, IntPtr referenceHdc, EmfType type)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, null) { }

    public Metafile(string fileName, IntPtr referenceHdc, EmfType type, string? description)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, description) { }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null) { }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null) { }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, type, null) { }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, type, description) { }

    public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, string? description)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, description) { }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null) { }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null) { }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, type, null) { }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, type, description) { }

    public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, string? desc)
        : this(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, desc) { }
}
