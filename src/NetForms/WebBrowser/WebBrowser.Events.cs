using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public enum WebBrowserEncryptionLevel
{
    Insecure = 0,
    Mixed = 1,
    Unknown = 2,
    Bit40 = 3,
    Bit56 = 4,
    Fortezza = 5,
    Bit128 = 6,
}

public enum WebBrowserReadyState
{
    Uninitialized = 0,
    Loading = 1,
    Loaded = 2,
    Interactive = 3,
    Complete = 4,
}

public enum WebBrowserRefreshOption
{
    Normal = 0,
    IfExpired = 1,
    Continue = 2,
    Completely = 3,
}

public enum HtmlElementInsertionOrientation
{
    BeforeBegin = 0,
    AfterBegin = 1,
    BeforeEnd = 2,
    AfterEnd = 3,
}

public delegate void WebBrowserDocumentCompletedEventHandler(object? sender, WebBrowserDocumentCompletedEventArgs e);

public class WebBrowserDocumentCompletedEventArgs(Uri url) : EventArgs
{
    public Uri Url { get; } = url;
}

public delegate void WebBrowserNavigatingEventHandler(object? sender, WebBrowserNavigatingEventArgs e);

public class WebBrowserNavigatingEventArgs(Uri url, string targetFrameName) : CancelEventArgs
{
    public Uri Url { get; } = url;
    public string TargetFrameName { get; } = targetFrameName;
}

public delegate void WebBrowserNavigatedEventHandler(object? sender, WebBrowserNavigatedEventArgs e);

public class WebBrowserNavigatedEventArgs(Uri url) : EventArgs
{
    public Uri Url { get; } = url;
}

public delegate void WebBrowserProgressChangedEventHandler(object? sender, WebBrowserProgressChangedEventArgs e);

public class WebBrowserProgressChangedEventArgs(long currentProgress, long maximumProgress) : EventArgs
{
    public long CurrentProgress { get; } = currentProgress;
    public long MaximumProgress { get; } = maximumProgress;
}

public partial class WebBrowser
{
    [Browsable(false)]
    public new event EventHandler? PaddingChanged
    {
        add => base.PaddingChanged += value;
        remove => base.PaddingChanged -= value;
    }

    [Category("Property Changed")]
    [Description("Occurs when back navigation becomes available or unavailable.")]
    [Browsable(false)]
    public event EventHandler? CanGoBackChanged;

    [Category("Property Changed")]
    [Description("Occurs when forward navigation becomes available or unavailable.")]
    [Browsable(false)]
    public event EventHandler? CanGoForwardChanged;

    [Category("Behavior")]
    [Description("Occurs after the document is ready for use.")]
    public event WebBrowserDocumentCompletedEventHandler? DocumentCompleted;

    [Category("Property Changed")]
    [Description("Occurs when the document title changes.")]
    [Browsable(false)]
    public event EventHandler? DocumentTitleChanged;

    [Category("Property Changed")]
    [Description("Occurs when the connection security indicator changes.")]
    [Browsable(false)]
    public event EventHandler? EncryptionLevelChanged;

    [Category("Behavior")]
    [Description("Occurs when navigation encounters a file download.")]
    public event EventHandler? FileDownload;

    [Category("Action")]
    [Description("Occurs when the browser has located a document.")]
    public event WebBrowserNavigatedEventHandler? Navigated;

    [Category("Action")]
    [Description("Occurs before navigation starts and allows the application to cancel it.")]
    public event WebBrowserNavigatingEventHandler? Navigating;

    [Category("Action")]
    [Description("Occurs when a link requests a separate window.")]
    public event CancelEventHandler? NewWindow;

    [Category("Action")]
    [Description("Reports the number of bytes read while loading the document.")]
    public event WebBrowserProgressChangedEventHandler? ProgressChanged;

    [Category("Property Changed")]
    [Description("Occurs when the browser status text changes.")]
    [Browsable(false)]
    public event EventHandler? StatusTextChanged;

    protected virtual void OnCanGoBackChanged(EventArgs e) => CanGoBackChanged?.Invoke(this, e);
    protected virtual void OnCanGoForwardChanged(EventArgs e) => CanGoForwardChanged?.Invoke(this, e);
    protected virtual void OnDocumentCompleted(WebBrowserDocumentCompletedEventArgs e) => DocumentCompleted?.Invoke(this, e);
    protected virtual void OnDocumentTitleChanged(EventArgs e) => DocumentTitleChanged?.Invoke(this, e);
    protected virtual void OnEncryptionLevelChanged(EventArgs e) => EncryptionLevelChanged?.Invoke(this, e);
    protected virtual void OnFileDownload(EventArgs e) => FileDownload?.Invoke(this, e);
    protected virtual void OnNavigated(WebBrowserNavigatedEventArgs e) => Navigated?.Invoke(this, e);
    protected virtual void OnNavigating(WebBrowserNavigatingEventArgs e) => Navigating?.Invoke(this, e);
    protected virtual void OnNewWindow(CancelEventArgs e) => NewWindow?.Invoke(this, e);
    protected virtual void OnProgressChanged(WebBrowserProgressChangedEventArgs e) => ProgressChanged?.Invoke(this, e);
    protected virtual void OnStatusTextChanged(EventArgs e) => StatusTextChanged?.Invoke(this, e);
}
