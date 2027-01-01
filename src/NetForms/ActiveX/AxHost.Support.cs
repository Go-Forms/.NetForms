using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;
using System.Windows.Forms.Design;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ClsidAttribute(string clsid) : Attribute
    {
        public string Value { get; } = clsid;
    }

    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class TypeLibraryTimeStampAttribute(string timestamp) : Attribute
    {
        public DateTime Value { get; } = DateTime.Parse(timestamp, CultureInfo.InvariantCulture);
    }

    public enum ActiveXInvokeKind { MethodInvoke, PropertyGet, PropertySet }

    public class InvalidActiveXStateException : Exception
    {
        private readonly string? _name;
        private readonly ActiveXInvokeKind _kind;

        public InvalidActiveXStateException() { }

        public InvalidActiveXStateException(string name, ActiveXInvokeKind kind)
        {
            _name = name;
            _kind = kind;
        }

        public override string ToString()
        {
            if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru")
            {
                return _kind switch
                {
                    ActiveXInvokeKind.MethodInvoke => $"В данный момент вызов метода '{_name}' невозможен.",
                    ActiveXInvokeKind.PropertyGet => $"В данный момент обращение к свойству get для '{_name}' невозможно.",
                    ActiveXInvokeKind.PropertySet => $"В данный момент обращение к свойству set для '{_name}' невозможно.",
                    _ => base.ToString()
                };
            }

            return _kind switch
            {
                ActiveXInvokeKind.MethodInvoke => $"Method '{_name}' cannot be invoked at this time.",
                ActiveXInvokeKind.PropertyGet => $"Property get of '{_name}' cannot be invoked at this time.",
                ActiveXInvokeKind.PropertySet => $"Property set of '{_name}' cannot be invoked at this time.",
                _ => base.ToString()
            };
        }
    }

    public class AxComponentEditor : WindowsFormsComponentEditor
    {
        public override bool EditComponent(ITypeDescriptorContext? context, object obj, IWin32Window? parent)
        {
            if (obj is not AxHost host || !host.HasPropertyPages()) return false;
            host.ShowPropertyPages(parent as Control ?? host);
            return true;
        }
    }

    public class ConnectionPointCookie
    {
        private IConnectionPoint? _point;
        private readonly int _cookie;

        public ConnectionPointCookie(object source, object sink, Type eventInterface)
        {
            if (source is not IConnectionPointContainer container)
                throw new InvalidCastException("The ActiveX object does not expose connection points.");
            ArgumentNullException.ThrowIfNull(eventInterface);
            if (!eventInterface.IsInstanceOfType(sink))
                throw new InvalidCastException($"The sink must implement {eventInterface.FullName}.");
            var id = eventInterface.GUID;
            container.FindConnectionPoint(ref id, out var point);
            if (point == null) throw new ArgumentException($"No connection point for {eventInterface.FullName}.");
            try
            {
                point.Advise(sink, out _cookie);
                if (_cookie == 0) throw new InvalidOperationException("The connection point returned an invalid cookie.");
                _point = point;
            }
            finally
            {
                if (_point == null) Release(point);
            }
        }

        private static void Release(IConnectionPoint point)
        {
#if !NETFORMS_EXTERNAL_HOST
            if (OperatingSystem.IsWindows() && Marshal.IsComObject(point)) Marshal.ReleaseComObject(point);
#endif
        }

        private void Unsubscribe()
        {
            var point = Interlocked.Exchange(ref _point, null);
            if (point == null) return;
            try { point.Unadvise(_cookie); }
            catch (Exception ex) when (ex is COMException or InvalidComObjectException) { }
            finally { Release(point); }
        }

        public void Disconnect()
        {
            Unsubscribe();
            GC.SuppressFinalize(this);
        }

        ~ConnectionPointCookie()
        {
            try { Unsubscribe(); }
            catch (Exception ex) when (!ex.IsCriticalException()) { }
        }
    }
}
