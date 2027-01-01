using System;
using System.ComponentModel;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace System.Windows.Forms;

public enum PowerState { Suspend, Hibernate }

public enum PowerLineStatus { Offline, Online, Unknown = 255 }

[Flags]
public enum BatteryChargeStatus
{
    High = 1,
    Low = 2,
    Critical = 4,
    Charging = 8,
    NoSystemBattery = 128,
    Unknown = 255
}

/// <summary>Each read reflects current host power information, including after a change of platform.</summary>
public class PowerStatus
{
    internal PowerStatus() { }
    public PowerLineStatus PowerLineStatus => (PowerLineStatus)Application.Platform.GetPowerStatus().LineStatus;
    public BatteryChargeStatus BatteryChargeStatus => (BatteryChargeStatus)Application.Platform.GetPowerStatus().ChargeStatus;
    public int BatteryFullLifetime => Application.Platform.GetPowerStatus().FullLifetime;
    public int BatteryLifeRemaining => Application.Platform.GetPowerStatus().LifeRemaining;
    public float BatteryLifePercent
    {
        get
        {
            int value = Application.Platform.GetPowerStatus().Percent;
            return value < 0 ? 1f : Math.Min(1f, value / 100f);
        }
    }
}

public sealed partial class Application
{
    public static bool SetSuspendState(PowerState state, bool force, bool disableWakeEvent)
    {
        if (state is not (PowerState.Suspend or PowerState.Hibernate))
            throw new InvalidEnumArgumentException(nameof(state), (int)state, typeof(PowerState));
        return Platform.SetSuspendState(state == PowerState.Hibernate, force, disableWakeEvent);
    }

    private static string AppDataRegistryPath => $@"Software\{CompanyName}\{ProductName}\{ProductVersion}";

    [SupportedOSPlatform("windows")]
    public static RegistryKey CommonAppDataRegistry => Registry.LocalMachine.CreateSubKey(AppDataRegistryPath);

    [SupportedOSPlatform("windows")]
    public static RegistryKey UserAppDataRegistry => Registry.CurrentUser.CreateSubKey(AppDataRegistryPath);
}
