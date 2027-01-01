using System.ComponentModel;
using System.Resources;
using NetForms.Platform;

namespace PortableSample;

public sealed record DemoState(string Text, bool Checked, int Choice, int Clicks, int Ticks);

public partial class MainForm : Form
{
    private int _clicks, _ticks;
    private readonly BindingList<Row> _rows = new() { new("Binding: первая строка"), new("Binding: вторая строка") };
    public sealed record Row(string Name);
    public MainForm()
    {
        InitializeComponent();
        AutoScrollMinSize = new Size(288, 320);
        Resize += (_, _) => ArrangeContent();
        ArrangeContent();
        items.DisplayMember = nameof(Row.Name);
        items.DataSource = _rows;
        var resources = new ResourceManager(typeof(MainForm));
        using var stream = new MemoryStream((byte[])resources.GetObject("SampleImage")!);
        picture.Image = new Bitmap(stream);
        // Exercise both compatibility facades in the published application.
        if (Type.GetType("System.Windows.Forms.Form, System.Windows.Forms") != typeof(Form)
            || Type.GetType("System.Drawing.Bitmap, System.Drawing.Common") != typeof(Bitmap))
            throw new InvalidOperationException("Compatibility facade resolution failed.");
        Load += (_, _) => timer.Start();
    }
    // Keep the list and both action rows reachable in landscape and with a soft keyboard.
    private void ArrangeContent()
    {
        var area = DisplayRectangle;
        bool compact = area.Height < 448;
        int gap = compact ? 8 : 14;
        int left = area.Left + gap, width = area.Width - 2 * gap;
        int buttonWidth = Math.Min(160, (width - gap) / 2);
        int buttonHeight = compact ? 36 : 42;
        int right = left + width - buttonWidth;
        int first = area.Top + (compact ? 123 : 174);
        int last = area.Bottom - (compact ? 102 : 158);
        int top = first + buttonHeight + gap;
        int icon = last + buttonHeight + gap;
        SuspendLayout();
        try
        {
            title.SetBounds(left, area.Top + gap, width, compact ? 20 : 28);
            input.SetBounds(left, area.Top + (compact ? 33 : 48), width, 30);
            check.SetBounds(left, area.Top + (compact ? 60 : 88), width, compact ? 24 : 30);
            choices.SetBounds(left, area.Top + (compact ? 90 : 128), width, 30);
            click.SetBounds(left, first, buttonWidth, buttonHeight);
            dialog.SetBounds(right, first, buttonWidth, buttonHeight);
            items.SetBounds(left, top, width, last - top - gap);
            open.SetBounds(left, last, buttonWidth, buttonHeight);
            save.SetBounds(right, last, buttonWidth, buttonHeight);
            int size = compact ? 24 : 32;
            picture.SetBounds(left, icon, size, size);
            clock.SetBounds(left + size + gap, icon, width - size - gap, size);
            status.Height = compact ? 28 : 52;
        }
        finally { ResumeLayout(); }
    }

    public DemoState CaptureState() => new(input.Text, check.Checked, choices.SelectedIndex, _clicks, _ticks);
    public void RestoreState(DemoState state)
    {
        input.Text = state.Text; check.Checked = state.Checked; choices.SelectedIndex = state.Choice;
        _clicks = state.Clicks; _ticks = state.Ticks;
        clock.Text = $"Таймер: {_ticks} с";
        while (_rows.Count > 2 && _rows.Count - 2 > _clicks) _rows.RemoveAt(_rows.Count - 1);
        while (_rows.Count - 2 < _clicks) _rows.Add(new Row($"Добавлено: {_rows.Count - 1}"));
    }
    private void ClickCount(object? sender, EventArgs e)
    {
        _clicks++;
        status.Text = $"Нажатий: {_clicks} · {input.Text}";
        _rows.Add(new Row($"Добавлено: {_clicks}"));
    }
    private void Tick(object? sender, EventArgs e) => clock.Text = $"Таймер: {++_ticks} с";
    private async void OpenDialog(object? sender, EventArgs e)
    {
        try
        {
            using var prompt = new Form { Text = "Асинхронный диалог", ClientSize = new Size(300, 170), StartPosition = FormStartPosition.CenterParent };
            var label = new Label { Text = "Владелец заблокирован.\nТаймер продолжает работать.", Location = new Point(12, 14), Size = new Size(276, 60) };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(12, 100), Size = new Size(125, 44) };
            var cancel = new Button { Text = "Отмена", DialogResult = DialogResult.Cancel, Location = new Point(155, 100), Size = new Size(130, 44) };
            prompt.Controls.AddRange(new Control[] { label, ok, cancel });
            prompt.AcceptButton = ok; prompt.CancelButton = cancel;
            var result = await prompt.ShowDialogAsync(this);
            if (!IsDisposed) status.Text = "Диалог: " + result;
        }
        catch (Exception ex) { Report(ex); }
    }
    private static FileDialogOptions FileOptions => new() { Title = "Текстовый файл", FileName = "netforms.txt", DefaultExt = "txt", Filter = "Text|*.txt" };
    private async void OpenFile(object? sender, EventArgs e)
    {
        try
        {
            using var file = await Application.OpenFileAsync(this, FileOptions);
            if (file == null) { status.Text = "Открытие отменено"; return; }
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            // A bounded demo: do not put an arbitrarily large selected file in a TextBox.
            var buffer = new char[65537];
            int count = await reader.ReadBlockAsync(buffer, 0, buffer.Length);
            if (count > 65536) throw new IOException("Выберите текст до 64 К символов.");
            if (IsDisposed) return;
            input.Text = new string(buffer, 0, count);
            status.Text = "Открыт: " + file.Name;
        }
        catch (Exception ex) { Report(ex); }
    }
    private async void SaveFile(object? sender, EventArgs e)
    {
        try
        {
            string text = input.Text;
            using var file = await Application.SaveFileAsync(this, FileOptions);
            if (file == null) { status.Text = "Сохранение отменено"; return; }
            await using (var stream = await file.OpenWriteAsync())
            {
                // Some document providers open an existing file without truncating it.
                if (stream.CanSeek) stream.SetLength(0);
                await using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
                await writer.WriteAsync(text);
            }
            if (!IsDisposed) status.Text = (OperatingSystem.IsBrowser() ? "Передан браузеру: " : "Сохранён: ") + file.Name;
        }
        catch (Exception ex) { Report(ex); }
    }
    private void Report(Exception exception)
    {
        Console.Error.WriteLine(exception);
        if (!IsDisposed) status.Text = "Ошибка: " + exception.Message;
    }
}
