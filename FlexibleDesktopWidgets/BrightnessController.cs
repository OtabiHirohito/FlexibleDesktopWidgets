using System.Management;
using System.Runtime.InteropServices;

namespace DesktopWidgets;

/// <summary>
/// ディスプレイの明るさを操作する。
/// 外部モニタは DDC/CI、ノート PC の内蔵画面は WMI を使う。
/// </summary>
internal static class BrightnessController
{
    /// <summary>現在の明るさ（0 - 100）を取得する。取得できなければ null。</summary>
    public static int? Get(IntPtr windowHandle)
    {
        if (TryGetDdc(windowHandle, out int percent)) return percent;
        if (TryGetWmi(out percent)) return percent;
        return null;
    }

    /// <summary>明るさ（0 - 100）を設定する。</summary>
    public static bool Set(IntPtr windowHandle, int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (TrySetDdc(windowHandle, percent)) return true;
        return TrySetWmi(percent);
    }

    #region DDC/CI

    private const uint MonitorDefaultToPrimary = 1;
    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PHYSICAL_MONITOR
    {
        public IntPtr Handle;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT point, uint flags);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(
        IntPtr monitor, uint count, [Out] PHYSICAL_MONITOR[] monitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetMonitorBrightness(
        IntPtr monitor, out uint minimum, out uint current, out uint maximum);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool SetMonitorBrightness(IntPtr monitor, uint brightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool DestroyPhysicalMonitors(uint count, [In] PHYSICAL_MONITOR[] monitors);

    private static bool TryGetDdc(IntPtr windowHandle, out int percent)
    {
        int result = 0;

        bool ok = WithMonitors(windowHandle, monitors =>
        {
            foreach (var monitor in monitors)
            {
                if (!GetMonitorBrightness(monitor.Handle, out uint min, out uint current, out uint max))
                    continue;
                if (max <= min) continue;

                result = (int)Math.Round((current - min) * 100.0 / (max - min));
                return true;
            }
            return false;
        });

        percent = result;
        return ok;
    }

    private static bool TrySetDdc(IntPtr windowHandle, int percent) =>
        WithMonitors(windowHandle, monitors =>
        {
            bool any = false;

            foreach (var monitor in monitors)
            {
                if (!GetMonitorBrightness(monitor.Handle, out uint min, out _, out uint max))
                    continue;
                if (max <= min) continue;

                uint value = (uint)Math.Round(min + (max - min) * percent / 100.0);
                if (SetMonitorBrightness(monitor.Handle, value)) any = true;
            }

            return any;
        });

    /// <summary>ウィンドウが載っているモニタのハンドルを返す（未確定ならプライマリ）</summary>
    internal static IntPtr GetMonitor(IntPtr windowHandle) =>
        windowHandle != IntPtr.Zero
            ? MonitorFromWindow(windowHandle, MonitorDefaultToNearest)
            : MonitorFromPoint(new POINT(), MonitorDefaultToPrimary);

    private static bool WithMonitors(IntPtr windowHandle, Func<PHYSICAL_MONITOR[], bool> action)
    {
        // ウィンドウが載っているモニタを対象にする（未確定ならプライマリ）
        IntPtr monitor = GetMonitor(windowHandle);

        if (monitor == IntPtr.Zero) return false;
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out uint count) || count == 0)
            return false;

        var monitors = new PHYSICAL_MONITOR[count];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, monitors))
            return false;

        try
        {
            return action(monitors);
        }
        finally
        {
            DestroyPhysicalMonitors(count, monitors);
        }
    }

    #endregion

    #region WMI（内蔵ディスプレイ）

    private static bool TryGetWmi(out int percent)
    {
        percent = 0;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");

            foreach (ManagementObject item in searcher.Get())
            {
                using (item)
                {
                    object? value = item["CurrentBrightness"];
                    if (value == null) continue;

                    percent = Convert.ToInt32(value);
                    return true;
                }
            }
        }
        catch { }

        return false;
    }

    private static bool TrySetWmi(int percent)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");

            foreach (ManagementObject item in searcher.Get())
            {
                using (item)
                {
                    item.InvokeMethod("WmiSetBrightness", new object[] { 1u, (byte)percent });
                    return true;
                }
            }
        }
        catch { }

        return false;
    }

    #endregion
}
