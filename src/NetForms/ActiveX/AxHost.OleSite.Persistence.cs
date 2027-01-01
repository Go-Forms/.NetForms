#if !NETFORMS_EXTERNAL_HOST
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    private sealed partial class OleSite
    {
        // The serialized storage codes used by the WinForms State constructor start at zero.
        private const int Stream = 0, StreamInit = 1, Storage = 2;
        private int _persistence = -1;
        private IntPtr _storage, _bytes;

        public bool IsDirty => _persistence switch
        {
            Stream => (_instance as IPersistStream)?.IsDirty() == 0,
            StreamInit => (_instance as IPersistStreamInit)?.IsDirty() == 0,
            Storage => (_instance as IPersistStorage)?.IsDirty() == 0,
            _ => false
        };

        private void InitNew()
        {
            switch (_instance)
            {
                case IPersistStreamInit init:
                    _persistence = StreamInit;
                    init.InitNew();
                    break;
                case IPersistStream:
                    _persistence = Stream;
                    break;
                case IPersistStorage storage:
                    _persistence = Storage;
                    OpenStorage(null);
                    storage.InitNew(_storage);
                    break;
            }
        }

        public void Load(State state)
        {
            if (_persistence == Storage)
            {
                (_instance as IPersistStorage)?.HandsOffStorage();
                ReleaseStorage();
            }

            _persistence = state.StorageType;
            if (_persistence == Storage)
            {
                OpenStorage(state.Data);
                ((IPersistStorage)_instance!).Load(_storage);
                return;
            }
            if (_persistence is not (Stream or StreamInit))
                throw new NotSupportedException($"Unsupported ActiveX storage type {_persistence}.");
            Marshal.ThrowExceptionForHR(CreateStreamOnHGlobal(IntPtr.Zero, true, out var stream));
            try
            {
                if (state.Data.Length > 0) stream.Write(state.Data, state.Data.Length, IntPtr.Zero);
                stream.Seek(0, 0, IntPtr.Zero);
                if (_persistence == Stream && _instance is IPersistStream plain)
                    plain.Load(stream);
                else
                {
                    _persistence = StreamInit;
                    ((IPersistStreamInit)_instance!).Load(stream);
                }
            }
            finally { Marshal.ReleaseComObject(stream); }
        }

        public State? Save(State? previous)
        {
            byte[] data;
            if (_persistence == Storage && _instance is IPersistStorage storage && _storage != IntPtr.Zero)
            {
                storage.Save(_storage, 1);
                storage.SaveCompleted(IntPtr.Zero);
                Marshal.ThrowExceptionForHR(GetHGlobalFromILockBytes(_bytes, out var memory));
                data = new byte[checked((int)GlobalSize(memory))];
                Copy(memory, data, write: false);
            }
            else if (_persistence is Stream or StreamInit)
            {
                Marshal.ThrowExceptionForHR(CreateStreamOnHGlobal(IntPtr.Zero, true, out var stream));
                try
                {
                    if (_persistence == Stream) ((IPersistStream)_instance!).Save(stream, 1);
                    else ((IPersistStreamInit)_instance!).Save(stream, 1);
                    stream.Stat(out var stat, 1);
                    data = new byte[checked((int)stat.cbSize)];
                    stream.Seek(0, 0, IntPtr.Zero);
                    if (data.Length > 0) stream.Read(data, data.Length, IntPtr.Zero);
                }
                finally { Marshal.ReleaseComObject(stream); }
            }
            else return null;
            return new State(data, _persistence, previous?.ManualUpdate ?? false, previous?.LicenseKey);
        }

        private static void Copy(IntPtr memory, byte[] data, bool write)
        {
            if (data.Length == 0) return;
            var ptr = GlobalLock(memory);
            if (ptr == IntPtr.Zero) throw new OutOfMemoryException();
            try
            {
                if (write) Marshal.Copy(data, 0, ptr, data.Length);
                else Marshal.Copy(ptr, data, 0, data.Length);
            }
            finally { GlobalUnlock(memory); }
        }

        private void OpenStorage(byte[]? data)
        {
            var memory = IntPtr.Zero;
            try
            {
                if (data is { Length: > 0 })
                {
                    memory = GlobalAlloc(0x42, (nuint)data.Length);
                    if (memory == IntPtr.Zero) throw new OutOfMemoryException();
                    Copy(memory, data, write: true);
                }
                Marshal.ThrowExceptionForHR(CreateILockBytesOnHGlobal(memory, true, out _bytes));
                memory = IntPtr.Zero; // The ILockBytes now owns the allocation.
                const int mode = 0x12; // STGM_READWRITE | STGM_SHARE_EXCLUSIVE
                Marshal.ThrowExceptionForHR(data == null
                    ? StgCreateDocfileOnILockBytes(_bytes, mode | 0x1000, 0, out _storage)
                    : StgOpenStorageOnILockBytes(_bytes, IntPtr.Zero, mode, IntPtr.Zero, 0, out _storage));
            }
            catch
            {
                ReleaseStorage();
                throw;
            }
            finally { if (memory != IntPtr.Zero) GlobalFree(memory); }
        }

        private void ReleaseStorage()
        {
            if (_storage != IntPtr.Zero) Marshal.Release(_storage);
            if (_bytes != IntPtr.Zero) Marshal.Release(_bytes);
            _storage = _bytes = IntPtr.Zero;
        }

        [DllImport("ole32.dll")] private static extern int CreateStreamOnHGlobal(IntPtr memory, bool release, out IStream stream);
        [DllImport("ole32.dll")] private static extern int CreateILockBytesOnHGlobal(IntPtr memory, bool release, out IntPtr bytes);
        [DllImport("ole32.dll")] private static extern int GetHGlobalFromILockBytes(IntPtr bytes, out IntPtr memory);
        [DllImport("ole32.dll")] private static extern int StgCreateDocfileOnILockBytes(IntPtr bytes, int mode, int reserved, out IntPtr storage);
        [DllImport("ole32.dll")] private static extern int StgOpenStorageOnILockBytes(IntPtr bytes, IntPtr priority, int mode, IntPtr exclude, int reserved, out IntPtr storage);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(int flags, nuint size);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern nuint GlobalSize(IntPtr memory);
    }
}
#endif
