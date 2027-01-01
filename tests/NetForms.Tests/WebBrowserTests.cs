using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NetForms.Design;
using NetForms.Platform;
using Xunit;

namespace NetForms.Tests;

public sealed class WebBrowserTests
{
    public WebBrowserTests() => TestPlatform.Install();

    private const string Page = """
        <!doctype html>
        <html>
        <head><title>Страница № 1</title></head>
        <body><p id='p' name='a'>My &amp; text</p>
        <a id='go' href='#k'>Go</a>
        <input type='text' value='Hello'>
        </body></html>
        """;

    [Fact]
    public void DocumentTextAndStreamSupportLiveCollectionsAndUtf8()
    {
        using var browser = new WebBrowser();
        Assert.Null(browser.Document);
        Assert.Null(browser.Url);
        Assert.Equal(WebBrowserReadyState.Uninitialized, browser.ReadyState);
        Assert.Equal(new Size(250, 250), browser.Size);
        var sequence = new List<string>();
        browser.Navigating += (_, e) => sequence.Add("start " + e.Url);
        browser.Navigated += (_, e) => sequence.Add("visited " + e.Url);
        browser.DocumentTitleChanged += (_, _) => sequence.Add("title " + browser.DocumentTitle);
        browser.DocumentCompleted += (_, e) => sequence.Add("done " + e.Url);
        browser.DocumentText = Page;
        Assert.Equal(new[] { "start about:blank", "visited about:blank", "title Страница № 1", "done about:blank" }, sequence);
        Assert.Equal(WebBrowserReadyState.Complete, browser.ReadyState);
        Assert.False(browser.IsBusy);
        var doc = Assert.IsType<HtmlDocument>(browser.Document);
        Assert.Equal(browser.Url, doc.Url);
        Assert.Same(doc, doc.Window.Document);
        Assert.Same(doc.Body, doc.ActiveElement);
        Assert.Equal("utf-8", doc.Encoding);
        Assert.Equal(7, doc.All.Count);
        Assert.Equal("p", doc.GetElementsByTagName("p")[0].Id);
        Assert.Equal("go", doc.Links[0].Id);
        Assert.Null(doc.All["missing"]);
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.All[-1]);
        var p = doc.GetElementById("p")!;
        Assert.Same(p, doc.All["p"]);
        Assert.Same(p, doc.All.GetElementsByName("a")[0]);
        Assert.Equal("P", p.TagName);
        Assert.Equal("My & text", p.InnerText);
        Assert.Same(doc.Body, p.Parent);
        Assert.Null(p.FirstChild);
        Assert.Equal("A", p.NextSibling!.TagName);
        var children = doc.Body!.Children;
        var q = doc.CreateElement("p");
        q.InnerText = "<x>слово</x>";
        q.Id = "q";
        q.SetAttribute("className", "group");
        p.InsertAdjacentElement(HtmlElementInsertionOrientation.AfterEnd, q);
        Assert.Equal(4, children.Count);
        Assert.Same(q, children[1]);
        Assert.Equal("group", q.GetAttribute("class"));
        Assert.Contains("&lt;x&gt;", q.InnerHtml);
        Assert.Throws<ArgumentException>(() => q.AppendChild(doc.Body));
        q.OuterHtml = "<b id='b'>hello</b>";
        Assert.Null(doc.GetElementById("q"));
        Assert.Equal("B", children[1].TagName);
        var copy = new HtmlElement[children.Count];
        ((ICollection)children).CopyTo(copy, 0);
        Assert.Equal(children.Cast<HtmlElement>(), copy);
        doc.Title = "Новое название";
        Assert.Equal(doc.Title, browser.DocumentTitle);
        using var stream = browser.DocumentStream!;
        var prefix = new byte[3];
        stream.ReadExactly(prefix);
        Assert.Equal(Encoding.UTF8.GetPreamble(), prefix);
        stream.Position = 0;
        using var next = new WebBrowser { DocumentStream = stream };
        Assert.True(stream.CanRead);
        Assert.Equal("Новое название", next.DocumentTitle);
        Assert.Equal("hello", next.Document!.GetElementById("b")!.InnerText);
        using var utf16 = new MemoryStream([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<title>Ёж</title>")]);
        next.DocumentStream = utf16;
        Assert.Equal("Ёж", next.DocumentTitle);
        Assert.Equal("utf-16", next.Document!.Encoding);
    }

    [Fact]
    public void ClickBubblesCanBeCancelledAndDoesNotExecuteDocumentCode()
    {
        using var browser = new WebBrowser
        {
            DocumentText = "<script>document.title='unsafe'</script><div><a id='a' href='https://example.invalid/x'><b id='b'>Go</b></a></div>"
        };
        var doc = browser.Document!;
        Assert.Empty(browser.DocumentTitle);
        var a = doc.GetElementById("a")!;
        var b = doc.GetElementById("b")!;
        var events = new List<string>();
        void Seen(object? sender, EventArgs e) => events.Add("handler");
        a.AttachEventHandler("onclick", Seen);
        b.Click += (_, e) => events.Add(e.EventType);
        a.Click += (_, e) => { events.Add(a.TagName); e.ReturnValue = false; };
        doc.Click += (_, _) => events.Add("document");
        browser.Navigating += (_, e) => { e.Cancel = true; events.Add("navigation"); };
        b.InvokeMember("click");
        Assert.Equal(new[] { "click", "A", "handler", "document" }, events);
        events.Clear();
        a.DetachEventHandler("onclick", Seen);
        b.RaiseEvent("OnClick");
        Assert.Equal(new[] { "click", "A", "document" }, events);
        events.Clear();
        b.Click += (_, e) => { e.BubbleEvent = false; e.ReturnValue = false; };
        b.RaiseEvent("click");
        Assert.Equal(new[] { "click" }, events);
        Assert.Null(doc.InvokeScript("untrusted"));
        Assert.Same(doc, browser.Document);
        b.Focus();
        Assert.Same(b, doc.ActiveElement);
        b.RemoveFocus();
        Assert.Same(doc.Body, doc.ActiveElement);
    }

    [Fact]
    public void NavigationHistorySupportsVetoReentryAndForwardTruncation()
    {
        using var browser = new WebBrowser { DocumentText = "<title>First</title><p>one</p>" };
        var first = browser.Document!;
        int unloaded = 0;
        first.Window.Unload += (_, _) => unloaded++;
        browser.Navigate("data:text/html,%3Ctitle%3ESecond%3C/title%3E");
        Assert.Equal(1, unloaded);
        Assert.Equal("Second", browser.DocumentTitle);
        Assert.True(browser.CanGoBack);
        Assert.True(browser.GoBack());
        Assert.Equal("First", browser.DocumentTitle);
        Assert.True(browser.CanGoForward);
        Assert.True(browser.GoForward());
        Assert.False(browser.GoForward());
        browser.Document!.Window.History.Back(1);
        Assert.Equal("First", browser.DocumentTitle);
        browser.DocumentText = "<title>New</title>";
        Assert.False(browser.CanGoForward);
        Assert.Equal(2, browser.Document!.Window.History.Length);
        var cancelled = new Uri("https://example.invalid/blocked");
        browser.Navigating += (_, e) =>
        {
            if (e.Url == cancelled) e.Cancel = true;
            if (e.Url.Fragment == "#again") browser.DocumentText = "<title>Latest</title>";
        };
        browser.Navigate(cancelled);
        Assert.Equal("New", browser.DocumentTitle);
        browser.Navigate("about:blank#again");
        Assert.Equal("Latest", browser.DocumentTitle);
        bool veto = false;
        browser.NewWindow += (_, e) => { veto = true; e.Cancel = true; };
        browser.Navigate(cancelled, true);
        Assert.True(veto);
        var next = browser.Document!.OpenNew(true);
        next.Write("<html><title>Written</title><body>");
        next.Write("<span id='answer'>42</span>");
        Assert.Equal("Written", browser.DocumentTitle);
        Assert.Equal("42", next.GetElementById("answer")!.InnerText);
        browser.AllowNavigation = false;
        browser.Navigate("data:text/html,<title>ignored</title>");
        Assert.Same(next, browser.Document);
    }

    [Fact]
    public void RenderedTextAndImagesUseTheSameGeometryAsFocusMouseAndScrolling()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(294, 120) };
        using var image = new Bitmap(6, 6);
        using (var graphics = Graphics.FromImage(image)) graphics.Clear(Color.Fuchsia);
        using var output = new MemoryStream();
        image.Save(output, System.Drawing.Imaging.ImageFormat.Png);
        var page = "<style>.go { color: red } .gone {display:none}</style><body bgcolor='#fffeee'>" +
            "<a class='go' id='a' href='#bottom'>Продолжить</a>" +
            $"<img id='picture' src='data:image/png;base64,{Convert.ToBase64String(output.ToArray())}' width='30' height='38'>" +
            "<b id='hide' class='gone'>hidden</b>" + string.Concat(Enumerable.Repeat("<p>Paragraph text</p>", 16)) +
            "<p id='bottom'>Последняя строка</p></body>";
        var browser = new WebBrowser { Dock = DockStyle.Fill, DocumentText = page };
        form.Controls.Add(browser);
        form.Show();
        var window = platform.Windows.Last();
        var doc = browser.Document!;
        var a = doc.GetElementById("a")!;
        var picture = doc.Images[0];
        Assert.Equal(0, doc.GetElementById("hide")!.ClientRectangle.Width);
        var r = a.OffsetRectangle;
        Assert.True(r.Width > 10 && r.Height > 5);
        var hit = new Point(r.X + 3, r.Y + 3);
        Assert.Same(a, doc.GetElementFromPoint(hit));
        var icon = picture.OffsetRectangle;
        Assert.Equal(new Size(30, 38), icon.Size);
        Assert.Same(picture, doc.GetElementFromPoint(new Point(icon.Left + 4, icon.Bottom - 1)));
        using var first = window.Paint();
        Assert.Equal(Color.Fuchsia.ToArgb(), first.GetPixel(icon.X + 10, icon.Y + 10).ToArgb());
        Assert.Equal(Color.FromArgb(255, 254, 238).ToArgb(), first.GetPixel(2, 2).ToArgb());
        Assert.Contains(Enumerable.Range(r.Left, r.Width), x =>
            Enumerable.Range(r.Top, r.Height).Any(y => first.GetPixel(x, y) is { R: > 200, G: < 80, B: < 80 }));
        int scrolled = 0;
        doc.Window.Scroll += (_, _) => scrolled++;
        var events = new List<string>();
        a.MouseDown += (_, e) => { events.Add(e.EventType); Assert.Equal(new Point(3, 3), e.OffsetMousePosition); };
        a.MouseUp += (_, e) => events.Add(e.EventType);
        a.Click += (_, e) => events.Add(e.EventType);
        window.Click(hit);
        Assert.Equal(new[] { "mousedown", "mouseup", "click" }, events);
        Assert.Equal("#bottom", browser.Url!.Fragment);
        Assert.Same(doc, browser.Document);
        Assert.True(scrolled > 0);
        Assert.True(doc.Body!.ScrollTop > 120);
        var bottom = doc.GetElementById("bottom")!;
        var bottomBounds = bottom.OffsetRectangle;
        Assert.Same(bottom, doc.GetElementFromPoint(new Point(bottomBounds.Left + 2, bottomBounds.Top - doc.Body.ScrollTop + 1)));
        doc.Window.ScrollTo(0, 0);
        Assert.Same(a, doc.GetElementFromPoint(hit));
        window.Host.MouseWheel(hit, -120, InputModifiers.None);
        Assert.True(doc.Body.ScrollTop > 0);
    }

    [Fact]
    public void FormsUseTheHostedEditorAndAllowCancellingNavigation()
    {
        var platform = TestPlatform.Install();
        using var form = new Form { ClientSize = new Size(410, 225) };
        var browser = new WebBrowser
        {
            Dock = DockStyle.Fill,
            DocumentText = """
                <form action="https://example.invalid/search" method="get">
                  <input id="name" name="q"><input type="checkbox" name="more" id="more"><br>
                  <select name="lang" id="lang"><option value="en">English</option><option value="ru">Русский</option></select>
                  <button type="submit" id="send">OK</button><button type="reset" id="reset">Reset</button>
                </form>
                """
        };
        form.Controls.Add(browser);
        form.Show();
        var window = platform.Windows.Last();
        var doc = browser.Document!;
        var name = doc.GetElementById("name")!;
        var more = doc.GetElementById("more")!;
        int inputs = 0, changes = 0;
        name.AttachEventHandler("oninput", (_, _) => inputs++);
        more.AttachEventHandler("change", (_, _) => changes++);
        window.Host.Activated();
        name.Focus();
        Assert.True(browser.Focused);
        window.Host.TextInput("Зелёный чай");
        Assert.True(inputs > 0);
        Assert.Equal("Зелёный чай", name.GetAttribute("value"));
        var box = more.OffsetRectangle;
        window.Click(new Point(box.X + 5, box.Y + 5));
        Assert.Equal(1, changes);
        Assert.Equal("checked", more.GetAttribute("checked"));
        doc.GetElementById("lang")!.InvokeMember("click");
        Uri? target = null;
        browser.Navigating += (_, e) => { target = e.Url; e.Cancel = true; };
        doc.GetElementById("send")!.InvokeMember("click");
        Assert.NotNull(target);
        Assert.Equal("?q=Зелёный чай&more=on&lang=ru", WebUtility.UrlDecode(target.Query));
        Assert.Same(doc, browser.Document);
        doc.GetElementById("reset")!.InvokeMember("click");
        Assert.Equal("", name.GetAttribute("value"));
        Assert.Equal("", more.GetAttribute("checked"));
        Assert.Equal("en", doc.GetElementById("lang")!.GetAttribute("value"));
    }

    [Fact]
    public void FrameNamesAndWindowEventsFollowTheDocument()
    {
        using var browser = new WebBrowser { DocumentText = "<iframe id='view' name='content' srcdoc='<b>Hi</b>'></iframe>" };
        var document = browser.Document!;
        var frames = document.Window.Frames;
        var frame = Assert.IsType<HtmlWindow>(frames["view"]);
        Assert.Same(frame, frames["content"]);
        Assert.Same(document.Window, frame.Parent);
        Assert.Same(document.GetElementById("view"), frame.WindowFrameElement);
        Assert.Equal("Hi", frame.Document.Body!.InnerText);
        var events = new List<string>();
        frame.Unload += (_, e) => events.Add(e.EventType);
        frame.Load += (_, e) => events.Add(e.EventType);
        browser.Navigate("data:text/html,%3Cb%3Enext%3C/b%3E", "content");
        Assert.Equal("next", frame.Document.Body!.InnerText);
        Assert.Equal(new[] { "unload", "load" }, events);
        Assert.Same(document, browser.Document);
        frame.Close();
        Assert.True(frame.IsClosed);
        Assert.Empty(frames);
    }

    [Fact]
    public void DesignerReadsAndWritesTheUrlWithoutOpeningTheDocument()
    {
        const string source = """
            namespace Local
            {
                partial class Demo : Form
                {
                    private void InitializeComponent()
                    {
                        page = new WebBrowser();
                        SuspendLayout();
                        page.Url = new System.Uri("data:text/html,should-not-load");
                        Controls.Add(page);
                        ResumeLayout(false);
                    }
                    private WebBrowser page;
                }
            }
            """;
        using var surface = DesignSurface.Load(source);
        var page = (WebBrowser)surface.Model.Find("page")!.Instance;
        Assert.NotNull(page.Url);
        Assert.Null(page.Document);
        Assert.NotEmpty(surface.Render().Png!);
        surface.Apply([new() { Op = "setProp", Id = "page", Prop = "Url", Value = "https://example.invalid/manual" }]);
        using var opened = DesignSurface.Load(surface.Source);
        var updated = (WebBrowser)opened.Model.Find("page")!.Instance;
        Assert.Equal(new Uri("https://example.invalid/manual"), updated.Url);
        Assert.Null(updated.Document);
        Assert.False(updated.IsBusy);
    }

    private static async Task<string> RequestAsync(TcpClient client, CancellationToken token)
    {
        using var reader = new StreamReader(client.GetStream(), Encoding.ASCII, leaveOpen: true);
        var request = new StringBuilder();
        int length = 0;
        while (await reader.ReadLineAsync(token) is { Length: > 0 } line)
        {
            request.AppendLine(line);
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                length = int.Parse(line.Split(':')[1]);
        }
        if (length == 0) return request.ToString();
        var body = new char[length];
        Assert.Equal(length, await reader.ReadBlockAsync(body.AsMemory(), token));
        return request.Append(body).ToString();
    }

    private static async Task RespondAsync(TcpClient client, string text, string? headers, CancellationToken token)
    {
        var body = Encoding.UTF8.GetBytes(text);
        string status = headers?.StartsWith("Location:", StringComparison.Ordinal) == true ? "302 Found" : "200 OK";
        string response = $"HTTP/1.1 {status}\r\nConnection: close\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n{headers}\r\n";
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response), token);
        await stream.WriteAsync(body, token);
    }

    [Fact]
    public async Task HttpNavigationSendsPostDataFollowsRedirectAndKeepsCookiesPerControl()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/post");
        using var browser = new WebBrowser();
        using var independent = new WebBrowser();
        var done = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        browser.DocumentCompleted += (_, e) => done.TrySetResult(e.Url);
        var progress = new List<long>();
        browser.ProgressChanged += (_, e) => progress.Add(e.CurrentProgress);
        browser.Navigate(url, null, Encoding.ASCII.GetBytes("id=72"), "X-Test-Value: A\r\n");
        using (var post = await listener.AcceptTcpClientAsync(token))
        {
            var request = await RequestAsync(post, token);
            Assert.StartsWith("POST /post HTTP/1.1", request);
            Assert.Contains("X-Test-Value: A", request);
            Assert.Contains("application/x-www-form-urlencoded", request);
            Assert.EndsWith("id=72", request);
            await RespondAsync(post, "", "Location: /index\r\nSet-Cookie: lang=ru; Path=/\r\nSet-Cookie: hidden=1; HttpOnly; Path=/\r\n", token);
        }
        using (var get = await listener.AcceptTcpClientAsync(token))
        {
            var request = await RequestAsync(get, token);
            Assert.StartsWith("GET /index HTTP/1.1", request);
            Assert.Contains("lang=ru", request);
            Assert.Contains("hidden=1", request);
            await RespondAsync(get, "<title>Заказ</title><p>Проверено</p>", null, token);
        }
        Assert.Equal("/index", (await done.Task.WaitAsync(token)).AbsolutePath);
        Assert.Equal("Заказ", browser.DocumentTitle);
        Assert.Equal("lang=ru", browser.Document!.Cookie);
        Assert.Equal("", independent.GetCookies(url));
        Assert.False(browser.IsBusy);
        Assert.Contains(progress, p => p > 0);
        Assert.Equal(-1, progress[^1]);
    }

    [Fact]
    public async Task StopAndReplacementCancelPendingRequestsWithoutLateCompletion()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/pending");
        using var browser = new WebBrowser { DocumentText = "<title>Original</title>" };
        int stops = 0;
        var completed = new List<string>();
        browser.DocumentCompleted += (_, _) => completed.Add(browser.DocumentTitle);
        browser.Document!.Stop += (_, _) => stops++;
        foreach (bool stop in new[] { true, false })
        {
            browser.Navigate(url);
            using var slow = await listener.AcceptTcpClientAsync(token);
            await RequestAsync(slow, token);
            Assert.True(browser.IsBusy);
            if (stop) browser.Stop();
            else browser.DocumentText = "<title>Replacement</title>";
            Assert.False(browser.IsBusy);
            Assert.Equal(stop ? "Original" : "Replacement", browser.DocumentTitle);
            try { await RespondAsync(slow, "<title>Stale</title>", null, token); }
            catch (IOException) { } // The client may have closed its side already.
        }
        Assert.Equal(1, stops);
        Assert.Equal("Replacement", Assert.Single(completed));
    }

    [Fact]
    public async Task LocalSaveAndReloadRoundTripMarkupAndUtf8Text()
    {
        var platform = TestPlatform.Install();
        string file = Path.Combine(Path.GetTempPath(), "netforms-doc-" + Guid.NewGuid().ToString("N") + ".html");
        try
        {
            platform.SaveFileResult = file;
            using (var browser = new WebBrowser { DocumentText = Page })
            {
                browser.Document!.GetElementById("p")!.InnerText = "Проверка 42";
                browser.ShowSaveAsDialog();
            }
            Assert.Contains("Проверка 42", await File.ReadAllTextAsync(file));
            using var copy = new WebBrowser();
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            copy.DocumentCompleted += (_, _) => done.TrySetResult();
            copy.Navigate(new Uri(file));
            await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("Страница № 1", copy.DocumentTitle);
            Assert.Equal("Проверка 42", copy.Document!.GetElementById("p")!.InnerText);
        }
        finally
        {
            platform.SaveFileResult = null;
            File.Delete(file);
        }
    }
}
