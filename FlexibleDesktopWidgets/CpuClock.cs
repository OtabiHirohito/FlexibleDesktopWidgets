using System.Diagnostics;
using Microsoft.Win32;

namespace DesktopWidgets;

/// <summary>
/// CPU の動作周波数（実効クロック）の取得。管理者権限は不要。
/// Windows の「% Processor Performance」パフォーマンスカウンターは公称クロックに対する比率で、
/// タスクマネージャーの「速度」と同じ情報源。これに公称クロックを掛けて実効値を求める。
/// ※ NtPowerInformation の CurrentMhz は Ryzen では常に定格値のままでターボを反映しないため使わない。
/// </summary>
public static class CpuClock
{
    private static readonly Lazy<Task> Init = new(() => Task.Run(Initialize));
    private static readonly object Sync = new();
    private static double _baseMhz;
    private static double _last = double.NaN;

    /// <summary>公称クロック（MHz）。レジストリの ~MHz は BIOS が報告する定格値。</summary>
    private static double BaseMhz
    {
        get
        {
            if (_baseMhz <= 0) _baseMhz = ReadBaseMhz();
            return _baseMhz;
        }
    }

    private static double ReadBaseMhz()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            if (key?.GetValue("~MHz") is int mhz && mhz > 0) return mhz;
        }
        catch { }
        return 3000; // 取得できない場合の保険（表示自体は継続する）
    }

    public static string Describe()
    {
        if (Read() is not double mhz) return "⚡ 周波数 —";
        return mhz >= 1000 ? $"⚡ {mhz / 1000:F2} GHz" : $"⚡ {mhz:F0} MHz";
    }

    /// <summary>実効クロック（MHz）。まだ取得できていないときは null。</summary>
    public static double? Read()
    {
        _ = Init.Value; // 初回のカウンター生成は数秒かかることがあるため裏で行う
        lock (Sync)
            return double.IsNaN(_last) ? null : _last;
    }

    private static void Initialize()
    {
        try
        {
            var counter = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total", true);
            Thread.Sleep(250); // 最初の 1 回はサンプル間隔が無く 0 になるため基準値を先に取る
            counter.NextValue();
            _ = BaseMhz;

            // PerformanceCounter.NextValue() は他のカウンターと競合して数秒ブロックすることがあるため、
            // UI スレッドでは呼ばず専用の背景スレッドで取得する。
            var thread = new Thread(() => Sample(counter))
            {
                IsBackground = true,
                Name = "CpuClockSampler",
            };
            thread.Start();
        }
        catch { }
    }

    private static void Sample(PerformanceCounter counter)
    {
        while (true)
        {
            try
            {
                double ratio = counter.NextValue() / 100.0;
                if (ratio > 0.1 && ratio < 3.0) // 初回はサンプル不足で 0 が返る
                {
                    double mhz = BaseMhz * ratio;
                    lock (Sync) _last = mhz;
                }
            }
            catch
            {
                return; // カウンターが無効になったら停止
            }

            Thread.Sleep(1000);
        }
    }
}
