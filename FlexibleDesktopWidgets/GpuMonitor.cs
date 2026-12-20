using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopWidgets;

/// <summary>
/// GPU の使用率・温度・VRAM を取得する。
/// NVIDIA は NVML（ドライバー同梱の nvml.dll）から、それ以外は Windows の
/// 「GPU Engine」パフォーマンスカウンターから使用率を取得する。
/// </summary>
public static class GpuMonitor
{
    /// <summary>GPU 1台分の情報（右クリックメニュー用）</summary>
    public sealed class GpuAdapter
    {
        public int Index { get; init; }
        public string Name { get; init; } = "GPU";
    }

    /// <summary>取得できた値。取得できなかった項目は null。</summary>
    public readonly record struct GpuReading(
        double? Usage,
        double? Temperature,
        double? VramUsed,
        double? VramTotal,
        string Name);

    private static readonly object InitLock = new();
    private static bool _initialized;
    private static IntPtr[] _devices = Array.Empty<IntPtr>();
    private static GpuAdapter[] _adapters = Array.Empty<GpuAdapter>();

    /// <summary>選択できる GPU の一覧（NVML が使えない場合は空）</summary>
    public static IReadOnlyList<GpuAdapter> Adapters
    {
        get { EnsureInitialized(); return _adapters; }
    }

    /// <summary>指定した GPU の現在値を取得する。</summary>
    public static GpuReading Read(int adapterIndex)
    {
        EnsureInitialized();

        if (_devices.Length > 0)
        {
            int index = Math.Clamp(adapterIndex, 0, _devices.Length - 1);
            return ReadNvml(_devices[index], _adapters[index].Name);
        }

        // NVIDIA 以外（AMD / Intel など）は使用率のみ Windows のカウンターから取得する
        return new GpuReading(GpuEngineUsage.Current(), null, null, null, "GPU");
    }

    #region NVML

    private static void EnsureInitialized()
    {
        if (_initialized) return;

        lock (InitLock)
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                if (nvmlInit_v2() != 0) return;
                if (nvmlDeviceGetCount_v2(out uint count) != 0 || count == 0) return;

                var devices = new List<IntPtr>();
                var adapters = new List<GpuAdapter>();

                for (uint i = 0; i < count; i++)
                {
                    if (nvmlDeviceGetHandleByIndex_v2(i, out IntPtr device) != 0) continue;

                    var buffer = new StringBuilder(96);
                    string name = nvmlDeviceGetName(device, buffer, (uint)buffer.Capacity) == 0
                                  && buffer.Length > 0
                        ? buffer.ToString()
                        : $"GPU {i + 1}";

                    devices.Add(device);
                    adapters.Add(new GpuAdapter { Index = adapters.Count, Name = name });
                }

                _devices = devices.ToArray();
                _adapters = adapters.ToArray();
            }
            catch (DllNotFoundException) { }        // NVIDIA ドライバーが入っていない
            catch (EntryPointNotFoundException) { } // 古いドライバー
            catch (BadImageFormatException) { }
            catch { }
        }
    }

    private static GpuReading ReadNvml(IntPtr device, string name)
    {
        double? usage = null, temperature = null, vramUsed = null, vramTotal = null;

        try
        {
            if (nvmlDeviceGetUtilizationRates(device, out NvmlUtilization utilization) == 0)
                usage = Math.Clamp(utilization.Gpu, 0, 100);

            if (nvmlDeviceGetTemperature(device, NvmlTemperatureGpu, out uint celsius) == 0)
                temperature = celsius;

            if (nvmlDeviceGetMemoryInfo(device, out NvmlMemory memory) == 0 && memory.Total > 0)
            {
                vramUsed = memory.Used;
                vramTotal = memory.Total;
            }
        }
        catch { }

        return new GpuReading(usage, temperature, vramUsed, vramTotal, name);
    }

    private const int NvmlTemperatureGpu = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlInit_v2();

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetCount_v2(out uint count);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temperature);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetUtilizationRates(
        IntPtr device, out NvmlUtilization utilization);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

    #endregion
}

/// <summary>
/// NVML が使えない GPU（AMD / Intel など）向けに、Windows の
/// 「GPU Engine」パフォーマンスカウンターから使用率を求める。
/// 取得には 1 秒間隔の 2 回のサンプルが必要なため、バックグラウンドで計測する。
/// </summary>
internal static class GpuEngineUsage
{
    private const string CategoryName = "GPU Engine";
    private const string CounterName = "Utilization Percentage";

    private static readonly object Sync = new();
    private static PerformanceCounterCategory? _category;
    private static double? _latest;
    private static bool _running;
    private static bool _unsupported;
    private static DateTime _lastRequest;

    /// <summary>直近の使用率（%）。まだ計測できていなければ null。</summary>
    public static double? Current()
    {
        lock (Sync)
        {
            _lastRequest = DateTime.UtcNow;
            if (_unsupported) return null;

            if (!_running)
            {
                _running = true;
                Task.Factory.StartNew(Loop, CancellationToken.None,
                    TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }

            return _latest;
        }
    }

    private static void Loop()
    {
        Dictionary<string, CounterSample>? previous = null;

        try
        {
            while (true)
            {
                var current = ReadSamples();
                if (current == null)
                {
                    lock (Sync) _unsupported = true;
                    return;
                }

                if (previous != null)
                {
                    double? usage = ComputeUsage(previous, current);
                    if (usage.HasValue)
                    {
                        lock (Sync) _latest = usage;
                    }
                }
                previous = current;

                // ウィジェットが消えて誰も参照しなくなったらスレッドを止める
                for (int i = 0; i < 10; i++)
                {
                    Thread.Sleep(100);
                    lock (Sync)
                    {
                        if ((DateTime.UtcNow - _lastRequest).TotalSeconds >= 8) return;
                    }
                }
            }
        }
        catch { }
        finally
        {
            lock (Sync)
            {
                _running = false;
                _latest = null;
            }
        }
    }

    private static Dictionary<string, CounterSample>? ReadSamples()
    {
        try
        {
            // カテゴリの生成（インスタンス名の列挙）は重いので一度だけ行う
            var category = _category ??= new PerformanceCounterCategory(CategoryName);
            var data = category.ReadCategory();
            if (data[CounterName] is not InstanceDataCollection collection) return null;

            // カウンターの増分から使用率を求めるため、生のサンプルを保持しておく
            var samples = new Dictionary<string, CounterSample>(StringComparer.OrdinalIgnoreCase);
            foreach (InstanceData instance in collection.Values)
                samples[instance.InstanceName] = instance.Sample;

            return samples;
        }
        catch { return null; }
    }

    /// <summary>
    /// エンジン（3D / Copy / VideoDecode など）ごとの使用率のうち、最も高いものを返す。
    /// タスクマネージャーの GPU 使用率と同じ考え方。
    /// </summary>
    private static double? ComputeUsage(
        Dictionary<string, CounterSample> previous,
        Dictionary<string, CounterSample> current)
    {
        var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        bool measured = false;

        foreach (var (instanceName, sample) in current)
        {
            if (!previous.TryGetValue(instanceName, out var before)) continue;

            double value;
            try { value = CounterSample.Calculate(before, sample); }
            catch { continue; }

            if (!double.IsFinite(value)) continue;

            measured = true;
            string key = EngineKey(instanceName);
            engines[key] = (engines.TryGetValue(key, out double sum) ? sum : 0) + Math.Max(0, value);
        }

        if (!measured || engines.Count == 0) return null;
        return Math.Clamp(engines.Values.Max(), 0, 100);
    }

    /// <summary>
    /// インスタンス名（pid_1234_luid_0x00000000_0x0000ABCD_phys_0_eng_0_engtype_3D）から
    /// 「GPU とエンジンの種類」を表すキーを作る。
    /// </summary>
    private static string EngineKey(string instanceName)
    {
        string luid = "";
        int luidIndex = instanceName.IndexOf("luid_", StringComparison.Ordinal);
        if (luidIndex >= 0)
        {
            int start = luidIndex + "luid_".Length;
            int phys = instanceName.IndexOf("_phys_", start, StringComparison.Ordinal);
            luid = phys > start ? instanceName[start..phys] : instanceName[start..];
        }

        string engine = "";
        int engineIndex = instanceName.IndexOf("engtype_", StringComparison.Ordinal);
        if (engineIndex >= 0)
            engine = instanceName[(engineIndex + "engtype_".Length)..];

        return luid + "/" + engine;
    }
}
