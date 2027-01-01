using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using IOleDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace System.Windows.Forms;

public partial class DataObject : IOleDataObject
{
    private const int InvalidFormat = unchecked((int)0x80040064);
    private const int InvalidMedium = unchecked((int)0x80040069);
    private const int InvalidAspect = unchecked((int)0x8004006B);
    private const int NoAdvise = unchecked((int)0x80040003);
    private const int NotImplemented = unchecked((int)0x80004001);
    private const TYMED SupportedMedia = TYMED.TYMED_HGLOBAL | TYMED.TYMED_GDI | TYMED.TYMED_ENHMF | TYMED.TYMED_MFPICT | TYMED.TYMED_ISTREAM;

    private static FORMATETC Descriptor(string name) => new()
    {
        cfFormat = unchecked((short)DataFormats.GetFormat(name).Id),
        dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1,
        tymed = name == DataFormats.Bitmap ? TYMED.TYMED_GDI :
            name == DataFormats.EnhancedMetafile ? TYMED.TYMED_ENHMF : TYMED.TYMED_HGLOBAL
    };

    private int Query(ref FORMATETC format)
    {
        if (_inner is OleSource source) return source.Native.QueryGetData(ref format);
        if ((format.dwAspect & DVASPECT.DVASPECT_CONTENT) == 0) return InvalidAspect;
        if ((format.tymed & SupportedMedia) == 0) return InvalidMedium;
        foreach (string name in GetFormats())
            if (DataFormats.GetFormat(name).Id == (ushort)format.cfFormat) return 0;
        return InvalidFormat;
    }

    int IOleDataObject.QueryGetData(ref FORMATETC format) => Query(ref format);

    void IOleDataObject.GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        if (_inner is OleSource source) { source.Native.GetData(ref format, out medium); return; }
        int result = Query(ref format);
        if (result != 0) throw new COMException("The requested data format is unavailable.", result);
        medium = CreateMedium(DataFormats.GetFormat(format.cfFormat).Name, format.tymed);
    }

    void IOleDataObject.GetDataHere(ref FORMATETC format, ref STGMEDIUM medium)
    {
        if (_inner is OleSource source) { source.Native.GetDataHere(ref format, ref medium); return; }
        int result = Query(ref format);
        if (result != 0) throw new COMException("The requested data format is unavailable.", result);
        if (medium.tymed != TYMED.TYMED_HGLOBAL || (format.tymed & medium.tymed) == 0 || medium.unionmember == IntPtr.Zero)
            throw new COMException("The destination must be an allocated HGLOBAL.", InvalidMedium);
        string name = DataFormats.GetFormat(format.cfFormat).Name;
        CopyToGlobal(medium.unionmember, Encode(name, GetData(name)));
    }

    void IOleDataObject.SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release)
    {
        if (_inner is OleSource source) { source.Native.SetData(ref formatIn, ref medium, release); return; }
        if ((formatIn.tymed & medium.tymed) == 0) throw new COMException("Invalid medium.", InvalidMedium);
        string name = DataFormats.GetFormat(formatIn.cfFormat).Name;
        object data = ReadMedium(name, medium);
        SetData(name, data);
        if (release) ReleaseStgMedium(ref medium);
    }

    private STGMEDIUM CreateMedium(string name, TYMED accepted)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("OLE media require Windows.");
        object? value = GetData(name);
        if ((accepted & TYMED.TYMED_GDI) != 0 && value is Bitmap bitmap)
            return new() { tymed = TYMED.TYMED_GDI, unionmember = bitmap.GetHbitmap() };
        if ((accepted & TYMED.TYMED_ENHMF) != 0 && value is Metafile metafile)
            return new() { tymed = TYMED.TYMED_ENHMF, unionmember = metafile.GetHenhmetafile() };
        if ((accepted & TYMED.TYMED_HGLOBAL) != 0)
            return new() { tymed = TYMED.TYMED_HGLOBAL, unionmember = AllocateGlobal(Encode(name, value)) };
        throw new COMException("Unsupported storage medium.", InvalidMedium);
    }

    private static object ReadMedium(string name, STGMEDIUM medium)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("OLE media require Windows.");
        if (medium.unionmember == IntPtr.Zero) throw new COMException("No data.", InvalidMedium);
        return medium.tymed switch
        {
            TYMED.TYMED_HGLOBAL => Decode(name, ReadGlobal(medium.unionmember)),
            TYMED.TYMED_GDI when name == DataFormats.Bitmap => Image.FromHbitmap(medium.unionmember),
            TYMED.TYMED_ENHMF => new Metafile(medium.unionmember, deleteEmf: false),
            _ => throw new COMException("Unsupported storage medium.", InvalidMedium)
        };
    }

    int IOleDataObject.GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut)
    {
        formatOut = default;
        return 0x40130; // DATA_S_SAMEFORMATETC
    }

    IEnumFORMATETC IOleDataObject.EnumFormatEtc(DATADIR direction)
    {
        if (_inner is OleSource source) return source.Native.EnumFormatEtc(direction);
        if (direction != DATADIR.DATADIR_GET) throw new ExternalException("Only GET formats can be enumerated.", NotImplemented);
        return new FormatEnumerator(Array.ConvertAll(GetFormats(), Descriptor));
    }

    int IOleDataObject.DAdvise(ref FORMATETC pFormatetc, ADVF advf, IAdviseSink adviseSink, out int connection)
    {
        connection = 0;
        return NotImplemented;
    }

    void IOleDataObject.DUnadvise(int connection) => throw new NotImplementedException();

    int IOleDataObject.EnumDAdvise(out IEnumSTATDATA? enumAdvise)
    {
        enumAdvise = null;
        return NoAdvise;
    }

    private sealed class FormatEnumerator(FORMATETC[] formats) : IEnumFORMATETC
    {
        private int _position;
        public int Next(int celt, FORMATETC[] rgelt, int[]? pceltFetched)
        {
            if (pceltFetched is { Length: > 0 }) pceltFetched[0] = 0;
            if (celt < 0 || celt > rgelt.Length) return unchecked((int)0x80070057);
            int count = Math.Min(celt, formats.Length - _position);
            Array.Copy(formats, _position, rgelt, 0, count);
            _position += count;
            if (pceltFetched is { Length: > 0 }) pceltFetched[0] = count;
            return count == celt ? 0 : 1;
        }

        public int Skip(int celt)
        {
            if (celt < 0) return unchecked((int)0x80070057);
            int count = Math.Min(celt, formats.Length - _position);
            _position += count;
            return count == celt ? 0 : 1;
        }

        public int Reset() { _position = 0; return 0; }
        public void Clone(out IEnumFORMATETC newEnum) => newEnum = new FormatEnumerator(formats) { _position = _position };
    }

    /// <summary>Wrap an OLE data object without asking it for every offered payload.</summary>
    private sealed class OleSource(IOleDataObject native) : IDataObject
    {
        internal readonly IOleDataObject Native = native;
        public object? GetData(string format, bool autoConvert)
        {
            foreach (var name in autoConvert ? Mapped(format) : [format])
            {
                var request = Descriptor(name);
                if (Native.QueryGetData(ref request) != 0) continue;
                try
                {
                    Native.GetData(ref request, out var medium);
                    try { return Convert(format, ReadMedium(name, medium)); }
                    finally { ReleaseStgMedium(ref medium); }
                }
                catch (COMException) { }
            }
            return null;
        }

        public object? GetData(string format) => GetData(format, true);
        public object? GetData(Type format) => GetData(format.FullName!);
        public bool GetDataPresent(string format, bool autoConvert)
        {
            foreach (var name in autoConvert ? Mapped(format) : [format])
            {
                var request = Descriptor(name);
                if (Native.QueryGetData(ref request) == 0) return true;
            }
            return false;
        }
        public bool GetDataPresent(string format) => GetDataPresent(format, true);
        public bool GetDataPresent(Type format) => GetDataPresent(format.FullName!);
        public string[] GetFormats() => GetFormats(true);
        public string[] GetFormats(bool autoConvert)
        {
            var results = new HashSet<string>(StringComparer.Ordinal);
            var formats = Native.EnumFormatEtc(DATADIR.DATADIR_GET);
            FORMATETC[] next = new FORMATETC[1];
            int[] fetched = new int[1];
            for (int i = 0; i < 65536 && formats.Next(1, next, fetched) == 0 && fetched[0] == 1; i++)
            {
                var name = DataFormats.GetFormat(next[0].cfFormat).Name;
                if (next[0].ptd != IntPtr.Zero) Marshal.FreeCoTaskMem(next[0].ptd);
                results.Add(name);
                if (autoConvert) results.UnionWith(Mapped(name));
            }
            return [.. results];
        }

        public void SetData(string format, bool autoConvert, object? data)
        {
            var descriptor = Descriptor(format);
            var store = new DataObject();
            store.SetData(format, autoConvert, data);
            var medium = store.CreateMedium(format, descriptor.tymed);
            try { Native.SetData(ref descriptor, ref medium, false); }
            finally { ReleaseStgMedium(ref medium); }
        }
        public void SetData(string format, object? data) => SetData(format, true, data);
        public void SetData(Type format, object? data) => SetData(format.FullName!, data);
        public void SetData(object? data)
        {
            ArgumentNullException.ThrowIfNull(data);
            SetData(data is Bitmap ? DataFormats.Bitmap : data.GetType().FullName!, data);
        }
    }

    [DllImport("ole32.dll")] private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
}
