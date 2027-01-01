using System;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>Shows an exception and lets the user inspect the full error before continuing.</summary>
public class ThreadExceptionDialog : Form
{
    private readonly Bitmap _image;

    public ThreadExceptionDialog(Exception t)
    {
        ArgumentNullException.ThrowIfNull(t);
        var warning = t as WarningException;
        bool canQuit = warning == null && Application.OwnsMessageLoop;
        bool hasHelp = !string.IsNullOrEmpty(warning?.HelpUrl);
        Text = Application.ProductName;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = MinimizeBox = ShowIcon = false;
        int height = warning == null ? 158 : 110;
        ClientSize = new Size(448, height);

        _image = (warning == null ? SystemIcons.Error : SystemIcons.Warning).ToBitmap();
        var icon = new PictureBox { Image = _image, Bounds = new Rectangle(14, 14, 32, 32) };
        string summary = t.Message;
        if (warning == null)
        {
            string caption = canQuit
                ? SystemStrings.Get("An error occurred. You can try to continue or quit the application.")
                : SystemStrings.Get("An error occurred. You can try to continue.");
            summary = caption + Environment.NewLine + Environment.NewLine + summary;
        }
        var message = new Label
        {
            Text = summary, UseMnemonic = false, AutoEllipsis = true,
            Bounds = new Rectangle(60, 14, ClientSize.Width - 74, height - 68)
        };
        var details = new TextBox
        {
            Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both,
            Bounds = new Rectangle(14, height, ClientSize.Width - 28, 196),
            Visible = false, Text = t.ToString()
        };
        Controls.AddRange(icon, message);
        int right = ClientSize.Width - 14;
        Button Action(string caption, DialogResult result)
        {
            var button = new Button
            {
                Text = SystemStrings.Get(caption), DialogResult = result,
                Bounds = new Rectangle(right - 118, height - 42, 118, 30)
            };
            right -= 126;
            return button;
        }
        if (warning == null)
        {
            var expand = new Button { Text = SystemStrings.Get("&Details"), Bounds = new Rectangle(14, height - 42, 118, 30) };
            expand.Click += (_, _) =>
            {
                bool show = !details.Visible;
                ClientSize = new Size(ClientSize.Width, show ? details.Bottom + 14 : height);
                details.Visible = show;
                expand.Text = SystemStrings.Get(show ? "&Hide details" : "&Details");
            };
            Controls.Add(expand);
        }
        // WinForms returns Cancel for Continue (including Escape), Yes for Help and Abort for Quit.
        var secondary = canQuit ? Action("&Quit", DialogResult.Abort) : hasHelp ? Action("Help", DialogResult.Yes) : null;
        var resume = Action("&Continue", DialogResult.Cancel);
        Controls.Add(resume);
        if (secondary != null) Controls.Add(secondary);
        Controls.Add(details);
        AcceptButton = CancelButton = resume;
    }

    [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool AutoSize { get => base.AutoSize; set => base.AutoSize = value; }

    [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? AutoSizeChanged
    {
        add => base.AutoSizeChanged += value;
        remove => base.AutoSizeChanged -= value;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _image?.Dispose();
        base.Dispose(disposing);
    }
}
