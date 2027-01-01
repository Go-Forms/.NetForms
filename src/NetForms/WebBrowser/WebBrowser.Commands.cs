using System;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using NetForms.Platform;

namespace System.Windows.Forms;

public partial class WebBrowser
{
    private ContextMenuStrip? _context;
    private PrintDocument? _printing;

    private void ShowDefaultMenu(Point location)
    {
        _context?.Dispose();
        _context = new ContextMenuStrip();
        void Item(string text, Action action, bool enabled = true) =>
            _context.Items.Add(new ToolStripMenuItem(SystemStrings.Get(text), null, (_, _) => action()) { Enabled = enabled });
        Item("Back", () => GoBack(), CanGoBack && AllowNavigation);
        Item("Forward", () => GoForward(), CanGoForward && AllowNavigation);
        Item("Refresh", Refresh);
        _context.Items.Add(new ToolStripSeparator());
        Item("Copy", CopySelection, _selection != null);
        Item("Select all", () => SelectDocumentText(Document?.Body));
        Item("Save as…", ShowSaveAsDialog);
        if (Application.Platform.SupportsNestedMessageLoops) Item("Print", ShowPrintDialog);
        _context.Show(this, location);
    }

    private PrintDocument Printing
    {
        get
        {
            if (_printing == null)
            {
                _printing = new PrintDocument();
                int top = 0;
                HtmlLayout? layout = null;
                _printing.BeginPrint += (_, _) => top = 0;
                _printing.PrintPage += (_, e) =>
                {
                    if (Document == null || e.Graphics == null || e.MarginBounds.Height <= 0) return;
                    layout ??= new HtmlLayout(Document, Font, e.MarginBounds.Width);
                    DrawLayout(e.Graphics, layout, e.MarginBounds, new Point(0, top), false);
                    top += e.MarginBounds.Height;
                    e.HasMorePages = top < layout.Size.Height;
                };
                _printing.EndPrint += (_, _) => { layout?.Dispose(); layout = null; };
            }
            _printing.DocumentName = DocumentTitle.Length == 0 ? Url?.ToString() ?? string.Empty : DocumentTitle;
            return _printing;
        }
    }

    public void Print() { if (Document != null) Printing.Print(); }
    public void ShowPageSetupDialog()
    {
        using var dialog = new PageSetupDialog { Document = Printing };
        dialog.ShowDialog(this);
    }

    public void ShowPrintDialog()
    {
        if (Document == null) return;
        using var dialog = new PrintDialog { Document = Printing };
        if (dialog.ShowDialog(this) == DialogResult.OK) Print();
    }

    public void ShowPrintPreviewDialog()
    {
        if (Document == null) return;
        using var dialog = new PrintPreviewDialog { Document = Printing };
        dialog.ShowDialog(this);
    }

    public void ShowPropertiesDialog() => MessageBox.Show(this,
        $"{DocumentTitle}\n{Url}\n{DocumentType}  {Document?.Encoding}", SystemStrings.Get("Properties"));

    public void ShowSaveAsDialog()
    {
        if (Document == null) return;
        var options = new FileDialogOptions { FileName = "document.html", Filter = "HTML|*.html;*.htm" };
        if (!Application.Platform.SupportsNestedMessageLoops && Application.Platform is IAsyncPlatformIO)
        {
            _ = SavePageAsync(DocumentText, options);
            return;
        }
        using var dialog = new SaveFileDialog { FileName = options.FileName, Filter = options.Filter, DefaultExt = "html" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        using var file = dialog.OpenFile();
        using var writer = new StreamWriter(file, Encoding.UTF8);
        writer.Write(DocumentText);
    }

    private async Task SavePageAsync(string markup, FileDialogOptions options)
    {
        try
        {
            using var file = await Application.SaveFileAsync(FindForm(), options);
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            await using var writer = new StreamWriter(stream, Encoding.UTF8);
            await writer.WriteAsync(markup);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            if (!_disposing) SetStatus(ex.Message);
        }
    }
}
