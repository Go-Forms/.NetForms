using System.ComponentModel;
using System.Drawing.Imaging;
using Xunit;

namespace NetForms.Tests;

public sealed class PictureBoxLoadingTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "NetForms-" + Guid.NewGuid().ToString("N") + ".png");

    public PictureBoxLoadingTests()
    {
        TestPlatform.Install();
        using var bitmap = new Bitmap(31, 19);
        using (var graphics = Graphics.FromImage(bitmap)) graphics.Clear(Color.Red);
        bitmap.Save(_file, ImageFormat.Png);
    }

    public void Dispose() => File.Delete(_file);

    [Fact]
    public void WaitOnLoadDefersDuringDesignerInitializationAndHandlesFileUris()
    {
        using var picture = new PictureBox { WaitOnLoad = true, SizeMode = PictureBoxSizeMode.AutoSize };
        var init = (ISupportInitialize)picture;
        init.BeginInit();
        picture.ImageLocation = new Uri(_file).AbsoluteUri;
        Assert.Null(picture.Image);
        init.EndInit();
        using var image = picture.Image;
        Assert.Equal(new Size(31, 19), picture.Size);
        Assert.Equal(picture.Size, image?.Size);
        picture.ImageLocation = null;
        Assert.Null(picture.Image);
        Assert.Throws<InvalidOperationException>(picture.Load);
        Assert.Throws<InvalidOperationException>(picture.LoadAsync);
        Assert.Throws<FileNotFoundException>(() => picture.Load(_file + ".missing"));
        Assert.Equal(_file + ".missing", picture.ImageLocation);
    }

    [Fact]
    public async Task LoadAsyncReportsProgressAndCompletionOnce()
    {
        using var picture = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize };
        var progress = new List<int>();
        var completed = Completion(picture);
        picture.LoadProgressChanged += (_, e) => progress.Add(e.ProgressPercentage);
        picture.LoadAsync(_file);
        var result = await completed;
        Assert.False(result.Cancelled);
        Assert.Null(result.Error);
        Assert.Equal(_file, picture.ImageLocation);
        Assert.Equal(100, progress.Last());
        Assert.Equal(progress.OrderBy(i => i), progress);
        using var bitmap = Assert.IsType<Bitmap>(picture.Image);
        Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(2, 2).ToArgb());
        Assert.Equal(new Size(31, 19), picture.Size);
    }

    [Fact]
    public async Task LoadingOnPaintUsesPlaceholdersAndSurfacesFailure()
    {
        using var waiting = new Bitmap(3, 3);
        using var error = new Bitmap(5, 5);
        using var picture = new PictureBox { ImageLocation = _file + ".missing", InitialImage = waiting, ErrorImage = error };
        var completed = Completion(picture);
        Assert.Null(picture.Image);
        using var surface = new Bitmap(picture.Width, picture.Height);
        picture.DrawToBitmap(surface, picture.ClientRectangle);
        var result = await completed;
        Assert.False(result.Cancelled);
        Assert.NotNull(result.Error);
        Assert.Same(error, picture.Image);
    }

    [Fact]
    public async Task CancellationKeepsTheInitialImageAndCompletesWithoutError()
    {
        using var picture = new PictureBox();
        using var initial = new Bitmap(7, 7);
        picture.InitialImage = initial;
        var completed = Completion(picture);
        picture.LoadProgressChanged += (_, _) => picture.CancelAsync();
        picture.LoadAsync(_file);
        var result = await completed;
        Assert.True(result.Cancelled);
        Assert.Null(result.Error);
        Assert.Same(initial, picture.Image);
    }

    [Fact]
    public async Task NewRequestSupersedesAnEarlierRequestBeforeCompletion()
    {
        using var picture = new PictureBox();
        int count = 0;
        picture.LoadCompleted += (_, _) => count++;
        var completed = Completion(picture);
        bool replaced = false;
        picture.LoadProgressChanged += (_, _) =>
        {
            if (replaced) return;
            replaced = true;
            picture.LoadAsync(_file + ".missing");
        };
        picture.LoadAsync(_file);
        var result = await completed;
        Assert.NotNull(result.Error);
        Assert.Same(picture.ErrorImage, picture.Image);
        Assert.Equal(1, count);
    }

    private static Task<AsyncCompletedEventArgs> Completion(PictureBox picture)
    {
        var completion = new TaskCompletionSource<AsyncCompletedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        picture.LoadCompleted += (_, args) => completion.TrySetResult(args);
        return completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
