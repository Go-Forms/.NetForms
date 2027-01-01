using System;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.IO;

namespace System.Windows.Forms.Design
{
    /// <summary>Provides the descriptors and toolbar image for a property browser view.</summary>
    public abstract class PropertyTab : IExtenderProvider, IDisposable
    {
        private Bitmap? _bitmap;
        private bool _searched;

        public abstract string TabName { get; }
        public virtual string HelpKeyword => TabName;
        public virtual object[]? Components { get; set; }
        public virtual Bitmap? Bitmap
        {
            get
            {
                if (_searched) return _bitmap;
                _searched = true;
                var type = GetType();
                using Stream? resource = type.Assembly.GetManifestResourceStream(type, type.Name + ".bmp");
                if (resource != null) _bitmap = new Bitmap(resource);
                return _bitmap;
            }
        }

        public virtual bool CanExtend(object extendee) => true;
        public virtual PropertyDescriptor? GetDefaultProperty(object component) => TypeDescriptor.GetDefaultProperty(component);

        public virtual PropertyDescriptorCollection GetProperties(object component) =>
            GetProperties(component, null);

        public abstract PropertyDescriptorCollection GetProperties(object component, Attribute[]? attributes);

        public virtual PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object component, Attribute[]? attributes) =>
            GetProperties(component, attributes);

        public virtual void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposing) _bitmap?.Dispose();
            _bitmap = null;
        }
    }

    /// <summary>The events offered by the selected component's design host.</summary>
    public class EventsTab : PropertyTab
    {
        private readonly IServiceProvider? _services;
        private Bitmap? _image;

        public EventsTab(IServiceProvider? sp) => _services = sp;
        public override string TabName => SystemStrings.Get("Events");
        public override string HelpKeyword => "Events";
        public override Bitmap Bitmap => _image ??= PropertyGrid.CreateTabBitmap("events");
        public override bool CanExtend(object extendee) => extendee is not null;

        private IEventBindingService? Service(object component) =>
            (_services?.GetService(typeof(IEventBindingService)) ??
                (component as IComponent)?.Site?.GetService(typeof(IEventBindingService))) as IEventBindingService;

        public override PropertyDescriptor? GetDefaultProperty(object obj) =>
            TypeDescriptor.GetDefaultEvent(obj) is { } descriptor ? Service(obj)?.GetEventProperty(descriptor) : null;

        public override PropertyDescriptorCollection GetProperties(object component, Attribute[]? attributes) =>
            GetProperties(null, component, attributes);

        public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object component, Attribute[]? attributes)
        {
            var service = Service(component) ?? context?.GetService(typeof(IEventBindingService)) as IEventBindingService;
            return service?.GetEventProperties(TypeDescriptor.GetEvents(component, attributes ?? [BrowsableAttribute.Yes]))
                ?? PropertyDescriptorCollection.Empty;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _image?.Dispose();
            _image = null;
            base.Dispose(disposing);
        }
    }
}

namespace System.Windows.Forms.PropertyGridInternal
{
    public class PropertiesTab : Design.PropertyTab
    {
        private Bitmap? _image;

        public override string TabName => SystemStrings.Get("Properties");
        public override string HelpKeyword => "vs.properties";
        public override Bitmap Bitmap => _image ??= PropertyGrid.CreateTabBitmap("properties");
        public override PropertyDescriptor? GetDefaultProperty(object obj) =>
            TypeDescriptor.GetDefaultProperty(obj) ?? TypeDescriptor.GetProperties(obj)["Name"];

        public override PropertyDescriptorCollection GetProperties(object component, Attribute[]? attributes) =>
            GetProperties(null, component, attributes);

        public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object component, Attribute[]? attributes)
        {
            attributes ??= [BrowsableAttribute.Yes];
            var converter = context?.PropertyDescriptor?.Converter ?? TypeDescriptor.GetConverter(component);
            if (converter.GetPropertiesSupported(context))
                return converter.GetProperties(context, component, attributes) ?? PropertyDescriptorCollection.Empty;
            return TypeDescriptor.GetProperties(component, attributes);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _image?.Dispose();
            _image = null;
            base.Dispose(disposing);
        }
    }
}

namespace System.Windows.Forms
{
    public delegate void PropertyTabChangedEventHandler(object? s, PropertyTabChangedEventArgs e);

    public class PropertyTabChangedEventArgs : EventArgs
    {
        public PropertyTabChangedEventArgs(Design.PropertyTab? oldTab, Design.PropertyTab? newTab) =>
            (OldTab, NewTab) = (oldTab, newTab);

        public Design.PropertyTab? OldTab { get; }
        public Design.PropertyTab? NewTab { get; }
    }
}
