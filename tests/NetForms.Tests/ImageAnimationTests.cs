using System.ComponentModel;
using System.Drawing.Imaging;
using Xunit;

namespace NetForms.Tests;

public class ImageAnimationTests
{
    // Two solid 2 x 1 frames. Delays are in hundredths of a second.
    private static byte[] TwoFrames(byte? repeat = 0, byte first = 10, byte second = 20) =>
        Convert.FromHexString("47494638396102000100810000000000FF000000FF000000FF" +
            (repeat is byte n ? $"21FF0B4E45545343415045322E300301{n:X2}0000" : "") +
            $"21F90404{first:X2}0000002C00000000020001000002024C0A00" +
            $"21F90404{second:X2}0000002C0000000002000100000202940A003B");

    private static Bitmap Animation()
    {
        using var buffer = new MemoryStream(TwoFrames());
        return new Bitmap(buffer);
    }

    [Fact]
    public void FramesRemainIndependentOfTheStreamAndSurviveResourceConversion()
    {
        using var image = Animation();
        Assert.Equal(ImageFormat.Gif, image.RawFormat);
        Assert.True(ImageAnimator.CanAnimate(image));
        Assert.False(ImageAnimator.CanAnimate(null));
        Assert.Equal(FrameDimension.Time.Guid, Assert.Single(image.FrameDimensionsList));
        Assert.Equal(2, image.GetFrameCount(new FrameDimension(FrameDimension.Time.Guid)));
        Assert.Equal(new byte[] { 10, 0, 0, 0, 20, 0, 0, 0 }, image.GetPropertyItem(0x5100)!.Value);
        Assert.Equal(Color.Red.ToArgb(), image.GetPixel(0, 0).ToArgb());
        using var clone = (Bitmap)image.Clone();
        clone.SelectActiveFrame(FrameDimension.Time, 1);
        Assert.Equal(Color.Lime.ToArgb(), clone.GetPixel(0, 0).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), image.GetPixel(0, 0).ToArgb());
        Assert.Throws<System.Runtime.InteropServices.ExternalException>(() => clone.SelectActiveFrame(FrameDimension.Time, 2));
        Assert.Equal(Color.Lime.ToArgb(), clone.GetPixel(0, 0).ToArgb());
        var converter = TypeDescriptor.GetConverter(typeof(Image));
        byte[] resource = Assert.IsType<byte[]>(converter.ConvertTo(image, typeof(byte[])));
        Assert.Equal(TwoFrames(), resource);
        using var restored = Assert.IsType<Bitmap>(converter.ConvertFrom(resource));
        Assert.Equal(2, restored.GetFrameCount(FrameDimension.Time));
        using var stream = new MemoryStream();
        restored.Save(stream, ImageFormat.Gif);
        Assert.Equal(TwoFrames(), stream.ToArray());
    }

    [Fact]
    public void GifWithoutTimingOrLoopRendersOneStillPicture()
    {
        using var buffer = new MemoryStream(TwoFrames(null, 0, 0));
        using var still = new Bitmap(buffer);
        Assert.False(ImageAnimator.CanAnimate(still));
        Assert.Equal(1, still.GetFrameCount(FrameDimension.Time));
        Assert.Equal(Color.Lime.ToArgb(), still.GetPixel(0, 0).ToArgb());
        Assert.Equal(new byte[] { 1, 0 }, still.GetPropertyItem(0x5101)!.Value);
        still.SetPixel(0, 0, Color.Blue);
        still.SelectActiveFrame(FrameDimension.Time, 0);
        Assert.Equal(Color.Blue.ToArgb(), still.GetPixel(0, 0).ToArgb());
        still.SelectActiveFrame(FrameDimension.Time, 1);
        Assert.Equal(Color.Lime.ToArgb(), still.GetPixel(0, 0).ToArgb());
        Assert.Throws<System.Runtime.InteropServices.ExternalException>(() => still.SelectActiveFrame(FrameDimension.Time, 2));
        using var timedData = new MemoryStream(TwoFrames(null, 0, 10));
        using var timed = new Bitmap(timedData);
        Assert.True(ImageAnimator.CanAnimate(timed));
        Assert.Equal(2, timed.GetFrameCount(FrameDimension.Time));
        Assert.Equal(Color.Red.ToArgb(), timed.GetPixel(0, 0).ToArgb());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(6)]
    public void ExplicitGifLoopCountIsPreservedEvenWithZeroDelay(byte repeat)
    {
        using var buffer = new MemoryStream(TwoFrames(repeat, 0, 0));
        using var gif = new Bitmap(buffer);
        Assert.Equal(2, gif.GetFrameCount(FrameDimension.Time));
        Assert.True(ImageAnimator.CanAnimate(gif));
        Assert.Equal(new byte[] { repeat, 0 }, gif.GetPropertyItem(0x5101)!.Value);
        Assert.Equal(new byte[8], gif.GetPropertyItem(0x5100)!.Value);
    }

    [Fact]
    public void ClonedAnimationsSaveTheirSelectedFrameAndRotationDetachesTheRaster()
    {
        using var image = Animation();
        using var clone = (Bitmap)image.Clone();
        clone.SelectActiveFrame(FrameDimension.Time, 1);
        using var stream = new MemoryStream();
        clone.Save(stream, ImageFormat.Gif);
        stream.Position = 0;
        using var saved = new Bitmap(stream);
        Assert.Equal(1, saved.GetFrameCount(FrameDimension.Time));
        Assert.Equal(Color.Lime.ToArgb(), saved.GetPixel(0, 0).ToArgb());
        clone.RotateFlip(RotateFlipType.RotateNoneFlipNone);
        Assert.Equal(2, clone.GetFrameCount(FrameDimension.Time));
        clone.RotateFlip(RotateFlipType.Rotate90FlipNone);
        Assert.False(ImageAnimator.CanAnimate(clone));
        Assert.Equal(1, clone.GetFrameCount(FrameDimension.Time));
        Assert.Equal(ImageFormat.MemoryBmp, clone.RawFormat);
        Assert.Equal(new Size(1, 2), clone.Size);
        Assert.Equal(2, image.GetFrameCount(FrameDimension.Time));
        Assert.True(ImageAnimator.CanAnimate(image));
    }

    [Fact]
    public async Task AnimationCallbackReportsAPendingFrameAndCanStopItself()
    {
        using var image = Animation();
        var completion = new TaskCompletionSource<(object?, int, int)>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Change(object? sender, EventArgs args)
        {
            try
            {
                int before = image.GetPixel(1, 0).ToArgb();
                ImageAnimator.UpdateFrames(image);
                int after = image.GetPixel(1, 0).ToArgb();
                ImageAnimator.StopAnimate(image, Change);
                completion.TrySetResult((sender, before, after));
            }
            catch (Exception ex) { completion.TrySetException(ex); }
        }
        ImageAnimator.Animate(image, Change);
        var (sender, before, after) = await completion.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(image, sender);
        Assert.Equal(Color.Red.ToArgb(), before);
        Assert.Equal(Color.Lime.ToArgb(), after);
    }

    [Fact]
    public async Task PictureBoxReceivesInvalidationAndPaintsTheNewFrame()
    {
        TestPlatform.Install();
        using var image = Animation();
        using var picture = new PictureBox { Size = image.Size, Image = image };
        using var output = new Bitmap(2, 1);
        picture.CreateControl();
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        void PaintFrame(object? sender, InvalidateEventArgs args)
        {
            if (completion.Task.IsCompleted) return;
            try
            {
                picture.DrawToBitmap(output, picture.ClientRectangle);
                if (output.GetPixel(0, 0).G == 255) completion.TrySetResult(output.GetPixel(1, 0).ToArgb());
            }
            catch (Exception ex) { completion.TrySetException(ex); }
        }
        picture.Invalidated += PaintFrame;
        int color = await completion.Task.WaitAsync(TimeSpan.FromSeconds(5));
        picture.Invalidated -= PaintFrame;
        Assert.Equal(Color.Lime.ToArgb(), color);
        picture.Image = null;
        Assert.Null(picture.Image);
    }

    [Fact]
    public void SaveAddCreatesAnAnimatedGifWithTimingAndLocalPalettes()
    {
        using var first = new Bitmap(3, 2);
        using (var g = Graphics.FromImage(first)) g.Clear(Color.Orange);
        first.SetPropertyItem(new PropertyItem(0x5100, 4, [12, 0, 0, 0, 14, 0, 0, 0]));
        using var second = new Bitmap(3, 2);
        using (var g = Graphics.FromImage(second)) g.Clear(Color.Purple);
        using var data = new MemoryStream();
        using var options = new EncoderParameters();
        void Flag(EncoderValue value)
        {
            options.Param[0]?.Dispose();
            options.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)value);
        }
        Flag(EncoderValue.MultiFrame);
        first.Save(data, ImageCodecInfo.GetImageEncoders().Single(c => c.MimeType == "image/gif"), options);
        Flag(EncoderValue.FrameDimensionTime);
        first.SaveAdd(second, options);
        Flag(EncoderValue.Flush);
        first.SaveAdd(options);
        data.Position = 0;
        using var read = new Bitmap(data);
        Assert.True(ImageAnimator.CanAnimate(read));
        Assert.Equal(Color.Orange.ToArgb(), read.GetPixel(0, 0).ToArgb());
        Assert.Equal(first.GetPropertyItem(0x5100)!.Value, read.GetPropertyItem(0x5100)!.Value);
        read.SelectActiveFrame(FrameDimension.Time, 1);
        Assert.Equal(Color.Purple.ToArgb(), read.GetPixel(0, 0).ToArgb());
    }
}
