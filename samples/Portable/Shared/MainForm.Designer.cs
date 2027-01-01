#nullable enable
namespace PortableSample;

partial class MainForm
{
    private System.ComponentModel.IContainer? components;
    private Label title = null!;
    private TextBox input = null!;
    private CheckBox check = null!;
    private ComboBox choices = null!;
    private ListBox items = null!;
    private Label status = null!;
    private Label clock = null!;
    private PictureBox picture = null!;
    private Button click = null!;
    private Button dialog = null!;
    private Button open = null!;
    private Button save = null!;
    private System.Windows.Forms.Timer timer = null!;

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        title = new Label();
        input = new TextBox();
        check = new CheckBox();
        choices = new ComboBox();
        items = new ListBox();
        status = new Label();
        clock = new Label();
        picture = new PictureBox();
        click = new Button();
        dialog = new Button();
        open = new Button();
        save = new Button();
        timer = new System.Windows.Forms.Timer(components);
        SuspendLayout();
        title.Text = "NetForms · Android / Browser";
        title.SetBounds(14, 12, 340, 28);
        title.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        input.Name = "input";
        input.Text = "Привет, мир!";
        input.SetBounds(14, 48, 332, 30);
        input.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        input.TabIndex = 0;
        check.Text = "Проверка CheckBox";
        check.SetBounds(14, 88, 250, 30);
        check.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        check.TabIndex = 1;
        choices.DropDownStyle = ComboBoxStyle.DropDownList;
        choices.Items.AddRange(new object[] { "Москва", "Казань", "Новосибирск" });
        choices.SetBounds(14, 128, 332, 30);
        choices.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        choices.SelectedIndex = 0;
        choices.TabIndex = 2;
        click.Text = "Нажать";
        click.SetBounds(14, 174, 155, 42);
        click.TabIndex = 3;
        click.Click += ClickCount;
        dialog.Text = "Диалог";
        dialog.SetBounds(184, 174, 162, 42);
        dialog.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        dialog.TabIndex = 4;
        dialog.Click += OpenDialog;
        items.IntegralHeight = false;
        items.SetBounds(14, 230, 332, 138);
        items.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        items.TabIndex = 5;
        open.Text = "Открыть файл";
        open.SetBounds(14, 382, 155, 42);
        open.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        open.TabIndex = 6;
        open.Click += OpenFile;
        save.Text = "Сохранить";
        save.SetBounds(184, 382, 162, 42);
        save.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        save.TabIndex = 7;
        save.Click += SaveFile;
        picture.SetBounds(14, 440, 32, 32);
        picture.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        picture.SizeMode = PictureBoxSizeMode.StretchImage;
        clock.SetBounds(58, 440, 288, 30);
        clock.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        status.Dock = DockStyle.Bottom;
        status.Height = 52;
        status.Text = "Готово · экспериментальный хост";
        timer.Interval = 1000;
        timer.Tick += Tick;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(360, 540);
        Text = "NetForms portable sample";
        Controls.AddRange(new Control[] { title, input, check, choices, click, dialog, items, open, save, picture, clock, status });
        ResumeLayout(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { components?.Dispose(); picture?.Image?.Dispose(); }
        base.Dispose(disposing);
    }
}
