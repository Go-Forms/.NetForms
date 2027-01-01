using System.ComponentModel;
using NetForms.Platform;
using NetForms.Platform.Avalonia;
using Xunit;

namespace NetForms.Tests;

public sealed class SystemCompatibilityTests
{
    [Fact]
    public void PowerStatusIsLiveAndOnlyTheTestPlatformReceivesTheSuspendRequest()
    {
        var host = TestPlatform.Install();
        var status = SystemInformation.PowerStatus;
        try
        {
            host.PowerStatus = new(1, 9, 87, 1000, 3600);
            Assert.Equal(PowerLineStatus.Online, status.PowerLineStatus);
            Assert.Equal(BatteryChargeStatus.High | BatteryChargeStatus.Charging, status.BatteryChargeStatus);
            Assert.Equal(0.87f, status.BatteryLifePercent);
            Assert.Equal(1000, status.BatteryLifeRemaining);
            Assert.Equal(3600, status.BatteryFullLifetime);
            host.PowerStatus = new(0, 2, 20, -1, -1);
            Assert.Same(status, SystemInformation.PowerStatus);
            Assert.Equal(PowerLineStatus.Offline, status.PowerLineStatus);
            Assert.Equal(0.2f, status.BatteryLifePercent);
            host.SuspendHandler = (hibernate, force, disable) => hibernate && !force && disable;
            Assert.Same(host, Application.Platform);
            Assert.True(Application.SetSuspendState(PowerState.Hibernate, false, true));
            Assert.False(Application.SetSuspendState(PowerState.Suspend, false, true));
            Assert.Throws<InvalidEnumArgumentException>(() => Application.SetSuspendState((PowerState)8, true, true));
        }
        finally
        {
            host.PowerStatus = PlatformPowerStatus.Unknown;
            host.SuspendHandler = null;
        }
    }

    [Fact]
    public void LinuxSupplyReaderWeightsPackEnergyAndIgnoresAccessoryBatteries()
    {
        var root = Directory.CreateTempSubdirectory("NetForms-Power-");
        try
        {
            void Write(string device, string key, string value) =>
                File.WriteAllText(Path.Combine(root.CreateSubdirectory(device).FullName, key), value + "\n");
            void Battery(string device, string now, string max, string power)
            {
                Write(device, "type", "Battery");
                Write(device, "status", "Discharging");
                Write(device, "energy_now", now);
                Write(device, "energy_full", max);
                Write(device, "power_now", power);
            }
            Write("AC", "type", "Mains");
            Write("AC", "online", "0");
            Battery("mouse", "6", "100", "3");
            Write("mouse", "scope", "Device");
            Assert.Equal((byte)128, DesktopPower.ReadLinux(root.FullName).ChargeStatus);
            Battery("BAT0", "3000", "6000", "1500");
            Assert.Equal(new PlatformPowerStatus(0, 0, 50, 7200, 14400), DesktopPower.ReadLinux(root.FullName));
            Battery("BAT1", "3000", "4000", "500");
            Assert.Equal(new PlatformPowerStatus(0, 0, 60, 10800, 18000), DesktopPower.ReadLinux(root.FullName));
            Write("BAT1", "present", "0");
            Write("AC", "online", "1");
            Write("BAT0", "status", "Charging");
            Write("BAT0", "energy_now", "unavailable");
            Write("BAT0", "capacity", "17");
            Assert.Equal(new PlatformPowerStatus(1, 10, 17, -1, -1), DesktopPower.ReadLinux(root.FullName));
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void GdiMasksUseAlphaAndPreserveOddWidthsAndOrientation()
    {
        Assert.Throws<ArgumentNullException>(() => ControlPaint.CreateHBitmap16Bit(null!, Color.Black));
        using var bitmap = new Bitmap(5, 3);
        bitmap.SetPixel(0, 0, Color.Red);
        bitmap.SetPixel(1, 0, Color.FromArgb(128, 0, 255, 255));
        bitmap.SetPixel(2, 0, Color.FromArgb(1, 0, 0, 255));
        bitmap.SetPixel(0, 2, Color.Green);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Throws<PlatformNotSupportedException>(() => bitmap.GetHbitmap());
            return;
        }
        IntPtr mask = IntPtr.Zero, color = IntPtr.Zero, reduced = IntPtr.Zero;
        try
        {
            mask = ControlPaint.CreateHBitmapTransparencyMask(bitmap);
            color = ControlPaint.CreateHBitmapColorMask(bitmap, mask);
            reduced = ControlPaint.CreateHBitmap16Bit(bitmap, Color.White);
            using var one = Image.FromHbitmap(mask);
            using var rgb = Image.FromHbitmap(color);
            using var low = Image.FromHbitmap(reduced);
            Assert.Equal(bitmap.Size, rgb.Size);
            Assert.Equal(Color.Black.ToArgb(), one.GetPixel(2, 0).ToArgb());
            Assert.Equal(Color.White.ToArgb(), one.GetPixel(3, 0).ToArgb());
            Assert.Equal(Color.Black.ToArgb(), rgb.GetPixel(3, 0).ToArgb());
            Assert.Equal(Color.Green.ToArgb(), rgb.GetPixel(0, 2).ToArgb());
            Assert.Equal(Color.FromArgb(105, 233, 233).ToArgb(), rgb.GetPixel(1, 0).ToArgb());
            Assert.Equal(Color.FromArgb(132, 255, 255).ToArgb(), low.GetPixel(1, 0).ToArgb());
        }
        finally
        {
            if (mask != IntPtr.Zero) WindowsBitmap.DeleteObject(mask);
            if (color != IntPtr.Zero) WindowsBitmap.DeleteObject(color);
            if (reduced != IntPtr.Zero) WindowsBitmap.DeleteObject(reduced);
        }
    }

    [Fact]
    public void IconsRoundTripAsIcoAndBorrowedHandlesRemainValid()
    {
        using var icon = new Icon(SystemIcons.Information, 24, 24);
        using var buffer = new MemoryStream();
        icon.Save(buffer);
        Assert.Equal(new byte[] { 0, 0, 1, 0, 1, 0 }, buffer.ToArray()[..6]);
        buffer.Position = 0;
        using var decoded = new Icon(buffer, icon.Size);
        Assert.Equal(icon.Size, decoded.Size);
        if (!OperatingSystem.IsWindows()) return;
        var handle = icon.Handle;
        Assert.NotEqual(IntPtr.Zero, handle);
        using (var borrowed = Icon.FromHandle(handle))
        {
            Assert.Equal(handle, borrowed.Handle);
            Assert.Equal(icon.Size, borrowed.Size);
        }
        using var bitmap = Bitmap.FromHicon(handle);
        using var task = new TaskDialogIcon(handle);
        Assert.Equal(icon.Size, task.GetImage()!.Size);
        Assert.Equal(icon.Size, bitmap.Size);
        var shell = Path.Combine(Environment.SystemDirectory, "shell32.dll");
        using var extracted = Icon.ExtractIcon(shell, 0, 24);
        Assert.Equal(new Size(24, 24), extracted!.Size);
        Assert.Throws<ArgumentOutOfRangeException>(() => Icon.ExtractIcon(shell, 0, 0));
    }
}
