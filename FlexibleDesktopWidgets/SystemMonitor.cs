using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace DesktopWidgets;

public static class SystemMonitor
{
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX s);

    private static ulong ToUlong(FILETIME ft) => ((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;

    private static ulong _prevIdle, _prevTotal;
    private static DateTime _cpuSampleTime;
    private static (double Percent, string Detail) _cpuSample;

    public static (double Percent, string Detail) GetCpu()
    {
        var now = DateTime.UtcNow;
        // 同じ種類のウィジェットを複数出しても同じ値になるよう、短時間は結果を使い回す
        if (_cpuSampleTime != default && (now - _cpuSampleTime).TotalMilliseconds < 500)
            return _cpuSample;

        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return (0, "取得失敗");
        ulong i = ToUlong(idle), total = ToUlong(kernel) + ToUlong(user); // kernel は idle を含む
        ulong dIdle = i - _prevIdle, dTotal = total - _prevTotal;
        _prevIdle = i; _prevTotal = total;
        double pct = dTotal == 0 ? 0 : (1.0 - (double)dIdle / dTotal) * 100;

        _cpuSample = (Math.Clamp(pct, 0, 100), CpuClock.Describe());
        _cpuSampleTime = now;
        return _cpuSample;
    }

    public static (double Percent, string Detail) GetMemory()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref m)) return (0, "取得失敗");
        double gb = 1024.0 * 1024 * 1024;
        double used = (m.ullTotalPhys - m.ullAvailPhys) / gb;
        return (m.dwMemoryLoad, $"{used:F1} / {m.ullTotalPhys / gb:F1} GB");
    }

    /// <summary>システムドライブ名（"C:" 形式）</summary>
    public static string SystemDriveName
    {
        get
        {
            string? root = Path.GetPathRoot(Environment.SystemDirectory);
            return string.IsNullOrWhiteSpace(root) ? "C:" : root.TrimEnd('\\');
        }
    }

    /// <summary>容量を取得できる固定ドライブの一覧</summary>
    public static IReadOnlyList<DriveInfo> GetDiskVolumes()
    {
        try
        {
            // リムーバブル（メディア無しのカードリーダー等）やネットワークドライブは
            // 情報取得に数秒かかることがあるため一覧に含めない
            return DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed)
                .ToList();
        }
        catch { return Array.Empty<DriveInfo>(); }
    }

    /// <summary>ドライブの使用量と容量（バイト）</summary>
    public static (double Used, double Total) GetDiskUsage(string drive)
    {
        try
        {
            var d = new DriveInfo(drive);
            double total = d.TotalSize;
            if (total <= 0) return (0, 0);
            return (total - d.AvailableFreeSpace, total);
        }
        catch { return (0, 0); }
    }
}

/// <summary>
/// 指定ドライブの読み取り・書き込み速度（バイト/秒）を返すパフォーマンスカウンター。
/// タスクマネージャーのディスクグラフと同じ情報源。初回の Next はサンプル不足で 0 になる。
/// </summary>
public sealed class DiskThroughputCounter : IDisposable
{
    private PerformanceCounter? _read, _write;

    public DiskThroughputCounter(string drive)
    {
        string instance = drive.EndsWith(':') ? drive : drive + ":";
        try
        {
            _read = new PerformanceCounter("LogicalDisk", "Disk Read Bytes/sec", instance, true);
            _write = new PerformanceCounter("LogicalDisk", "Disk Write Bytes/sec", instance, true);
            _ = _read.NextValue();  // 基準値を先に取る
            _ = _write.NextValue();
        }
        catch
        {
            Dispose();
        }
    }

    public (double Read, double Write) Next()
    {
        if (_read == null || _write == null) return (0, 0);
        try
        {
            return (Math.Max(_read.NextValue(), 0), Math.Max(_write.NextValue(), 0));
        }
        catch { return (0, 0); }
    }

    public void Dispose()
    {
        _read?.Dispose();
        _write?.Dispose();
        _read = null;
        _write = null;
    }
}
