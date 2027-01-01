using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NetForms.Platform.Avalonia;

internal static class DesktopPower
{
    internal static PlatformPowerStatus Read()
    {
        if (OperatingSystem.IsWindows() && GetSystemPowerStatus(out var power))
            return new(power.Line, power.Charge, power.Percent, power.Remaining, power.Full);
        if (OperatingSystem.IsLinux()) return ReadLinux("/sys/class/power_supply");
        return PlatformPowerStatus.Unknown;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePowerStatus
    {
        public byte Line, Charge, Percent, Saver;
        public int Remaining, Full;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out NativePowerStatus status);

    [SupportedOSPlatform("windows")]
    [DllImport("powrprof.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool disableWakeEvent);

    // Keep energy (uWh) and charge (uAh) separate. Their respective rate files are power (uW) and current (uA).
    internal static PlatformPowerStatus ReadLinux(string root)
    {
        string[] devices;
        try { devices = Directory.GetDirectories(root); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return PlatformPowerStatus.Unknown; }

        bool? online = null;
        bool charging = false, draining = false;
        int batteries = 0, remaining = -1, fullTime = -1;
        double total = 0, full = 0, rate = 0;
        bool allEnergy = true;
        var levels = new List<double>();
        foreach (var device in devices)
        {
            string? ReadValue(string name)
            {
                string path = Path.Combine(device, name);
                if (!File.Exists(path)) return null;
                try { return File.ReadAllText(path).Trim(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
            }

            long Number(string name) =>
                long.TryParse(ReadValue(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : -1;

            if (ReadValue("scope") == "Device") continue;
            if (ReadValue("type") != "Battery")
            {
                long connected = Number("online");
                if (connected >= 0) online = online == true || connected != 0;
                continue;
            }
            if (Number("present") == 0) continue;
            batteries++;
            var status = ReadValue("status");
            charging |= status == "Charging";
            draining |= status == "Discharging";
            double now = Number("energy_now"), max = Number("energy_full"), power = Number("power_now");
            if (now < 0 || max <= 0)
            {
                allEnergy = false;
                now = Number("charge_now");
                max = Number("charge_full");
                power = Number("current_now");
            }
            if (max > 0 && now >= 0)
            {
                levels.Add(Math.Clamp(100 * now / max, 0, 100));
                total += now;
                full += max;
                if (power > 0) rate += power;
            }
            else if (Number("capacity") is >= 0 and <= 100 and var percent)
            {
                levels.Add(percent);
                allEnergy = false;
            }
            if (batteries == 1 && status == "Discharging")
            {
                if (Number("time_to_empty_now") is > 0 and <= int.MaxValue and var time) remaining = (int)time;
                if (power > 0)
                {
                    if (remaining < 0) remaining = Seconds(now / power);
                    fullTime = Seconds(max / power);
                }
            }
        }

        online ??= charging ? true : draining ? false : null;
        byte line = online == null ? (byte)255 : online.Value ? (byte)1 : (byte)0;
        if (batteries == 0) return new(line, 128, -1, -1, -1);
        if (levels.Count == 0) return new(line, charging ? (byte)8 : (byte)255, -1, -1, -1);
        int level;
        if (allEnergy && full > 0)
        {
            level = (int)Math.Round(Math.Min(100, 100 * total / full));
        }
        else
        {
            double sum = 0;
            foreach (double value in levels) sum += value;
            level = (int)Math.Round(sum / levels.Count);
        }
        if (batteries > 1)
        {
            bool estimated = allEnergy && levels.Count == batteries && draining && !charging && rate > 0;
            remaining = estimated ? Seconds(total / rate) : -1;
            fullTime = estimated ? Seconds(full / rate) : -1;
        }
        int flags = level < 5 ? 4 : level < 33 ? 2 : level > 66 ? 1 : 0;
        if (charging) flags |= 8;
        return new(line, (byte)flags, level, remaining, fullTime);
    }

    private static int Seconds(double hours) =>
        hours >= 0 && hours <= int.MaxValue / 3600d ? (int)Math.Round(hours * 3600) : -1;
}
