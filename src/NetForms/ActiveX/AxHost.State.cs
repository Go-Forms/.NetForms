using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Text;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    /// <summary>The versioned OCX state stored by the WinForms resource writer.</summary>
    [Serializable]
    public class State : ISerializable, IDisposable
    {
        private int _length;
        private byte[] _data = [];
        internal int StorageType { get; private set; }
        internal bool ManualUpdate { get; private set; }
        internal string? LicenseKey { get; private set; }
        internal byte[] Data => _data;

        public State(Stream ms, int storageType, bool manualUpdate, string? licKey)
        {
            StorageType = storageType;
            ManualUpdate = manualUpdate;
            LicenseKey = licKey;
            using var reader = new BinaryReader(ms, Encoding.UTF8);
            ReadPayload(reader);
        }

        internal State(byte[] data, int storageType, bool manualUpdate, string? license)
        {
            _length = data.Length;
            _data = data;
            StorageType = storageType;
            ManualUpdate = manualUpdate;
            LicenseKey = license;
        }

        protected State(SerializationInfo info, StreamingContext context)
        {
            ArgumentNullException.ThrowIfNull(info);
            foreach (SerializationEntry entry in info)
            {
                if (entry.Name.Equals("Data", StringComparison.OrdinalIgnoreCase) && entry.Value is byte[] data)
                    Read(data);
            }
        }

        void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
        {
            ArgumentNullException.ThrowIfNull(info);
            info.AddValue("Data", Serialize(), typeof(byte[]));
        }

        internal State(byte[] data) => Read(data);

        private void Read(byte[] data)
        {
            using var stream = new MemoryStream(data, writable: false);
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            StorageType = reader.ReadInt32();
            _ = reader.ReadInt32(); // Format version.
            ManualUpdate = reader.ReadBoolean();
            int chars = reader.ReadInt32();
            if (chars < 0 || chars > stream.Length - stream.Position) throw new EndOfStreamException();
            LicenseKey = chars == 0 ? null : new string(reader.ReadChars(chars));
            int extensions = reader.ReadInt32();
            for (int i = 0; i < extensions; i++)
            {
                int size = reader.ReadInt32();
                if (size < 0 || size > stream.Length - stream.Position) throw new EndOfStreamException();
                stream.Position += size;
            }
            ReadPayload(reader);
        }

        private void ReadPayload(BinaryReader reader)
        {
            _length = reader.ReadInt32();
            ArgumentOutOfRangeException.ThrowIfNegative(_length);
            // Do not allocate a buffer based on an untrusted size in a resource file.
            using var output = new MemoryStream();
            int left = _length;
            while (left > 0)
            {
                var chunk = reader.ReadBytes(Math.Min(32768, left));
                if (chunk.Length == 0) break;
                output.Write(chunk);
                left -= chunk.Length;
            }
            _data = output.ToArray();
        }

        internal byte[] Serialize()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8);
            writer.Write(StorageType);
            writer.Write(1);
            writer.Write(ManualUpdate);
            writer.Write(LicenseKey?.Length ?? 0);
            if (LicenseKey != null) writer.Write(LicenseKey.AsSpan());
            writer.Write(0);
            writer.Write(_length);
            writer.Write(_data);
            writer.Flush();
            return stream.ToArray();
        }

        protected virtual void Dispose(bool disposing) { }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
    }

    public class StateConverter : TypeConverter
    {
        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
            sourceType == typeof(byte[]) || base.CanConvertFrom(context, sourceType);

        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
            destinationType == typeof(byte[]) || base.CanConvertTo(context, destinationType);

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
            value is byte[] data ? new State(data) : base.ConvertFrom(context, culture, value);

        public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value,
            Type destinationType)
        {
            if (destinationType == typeof(byte[]))
            {
                if (value == null) return Array.Empty<byte>();
                if (value is State state) return state.Serialize();
            }
            return base.ConvertTo(context, culture, value, destinationType);
        }
    }
}
