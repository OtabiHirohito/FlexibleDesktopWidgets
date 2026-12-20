using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>GPU の使用率と温度をグラフ付きで表示するウィジェット</summary>
public partial class GpuWidget : UserControl, IWidgetMenuProvider
{
    private const double Gigabytes = 1024.0 * 1024 * 1024;

    private readonly WidgetPos _pos;
    private readonly List<double> _history = new();
    private readonly List<MenuItem> _adapterItems = new();
    private readonly DispatcherTimer _timer;

    public GpuWidget(string id)
    {
        InitializeComponent();
        _pos = App.Settings.Get(id);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();

        // 非表示中は UI 更新を止める
        IsVisibleChanged += (_, _) => SyncTimer();
        Unloaded += (_, _) => _timer.Stop(); // 削除時にタイマーを止める

        SyncTimer();
    }

    /// <summary>表示する GPU（NVML のデバイス番号）</summary>
    private int AdapterIndex
    {
        get
        {
            int count = GpuMonitor.Adapters.Count;
            if (count == 0) return 0;

            int index = Math.Clamp(_pos.GpuIndex, 0, count - 1);
            if (index != _pos.GpuIndex) _pos.GpuIndex = index; // GPU を外した場合などの補正
            return index;
        }
    }

    #region 右クリックメニュー

    public IEnumerable<Control> GetMenuItems()
    {
        var adapters = GpuMonitor.Adapters;
        if (adapters.Count <= 1) return Array.Empty<Control>();

        var root = new MenuItem { Header = "GPU" };
        int current = AdapterIndex;

        foreach (var adapter in adapters)
        {
            var item = new MenuItem
            {
                Header = adapter.Name,
                IsCheckable = true,
                IsChecked = adapter.Index == current,
                Tag = adapter.Index,
            };
            item.Click += (_, _) => SelectAdapter(adapter.Index);
            _adapterItems.Add(item);
            root.Items.Add(item);
        }

        return new Control[] { root };
    }

    private void SelectAdapter(int index)
    {
        if (index == _pos.GpuIndex) return;

        _pos.GpuIndex = index;
        SettingsStore.Save(App.Settings);

        // 前の GPU のグラフを消す
        _history.Clear();
        SyncAdapterMenu();
        Tick();
    }

    private void SyncAdapterMenu()
    {
        int current = AdapterIndex;
        MenuHelper.CheckOnly(_adapterItems, item => item.Tag is int index && index == current);
    }

    #endregion

    /// <summary>表示中だけタイマーを動かす。</summary>
    private void SyncTimer()
    {
        if (IsVisible)
        {
            Tick();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void Tick()
    {
        var reading = GpuMonitor.Read(AdapterIndex);

        bool hasUsage = reading.Usage.HasValue;
        double usage = reading.Usage ?? 0;

        PercentText.Text = hasUsage ? $"{usage:F0}%" : "--%";
        Bar.Value = usage;
        Bar.Opacity = hasUsage ? 1 : 0.3;
        Bar.Foreground = new SolidColorBrush(UsageColor(usage));

        if (hasUsage) Sparkline.Push(_history, usage);

        UpdateTemperature(reading.Temperature);
        DetailText.Text = BuildDetail(reading, hasUsage, reading.Temperature.HasValue);
        Draw();
    }

    private void UpdateTemperature(double? celsius)
    {
        if (celsius is double temperature)
        {
            var color = TemperatureColor(temperature);
            TempText.Text = $"{temperature:F0}°C";
            TempText.Foreground = new SolidColorBrush(color);
            TempBadge.Background = new SolidColorBrush(Color.FromArgb(0x26, color.R, color.G, color.B));
            TempBadge.ToolTip = "GPU 温度";
        }
        else
        {
            TempText.Text = "—";
            TempText.Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xC8));
            TempBadge.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
            TempBadge.ToolTip = "この GPU の温度は取得できません（NVIDIA GPU のみ対応）";
        }
    }

    private static string BuildDetail(GpuMonitor.GpuReading reading, bool hasUsage, bool hasTemperature)
    {
        if (!hasUsage && !hasTemperature) return "GPU の情報を取得できません";

        string detail = string.IsNullOrWhiteSpace(reading.Name) ? "GPU" : reading.Name;

        if (reading.VramUsed is double used && reading.VramTotal is double total && total > 0)
            detail += $"\nVRAM {used / Gigabytes:F1} / {total / Gigabytes:F1} GB";

        return detail;
    }

    private static Color UsageColor(double percent) =>
        percent < 60 ? Color.FromRgb(0x4C, 0xD9, 0x7B)
        : percent < 85 ? Color.FromRgb(0xFF, 0xB3, 0x47)
        : Color.FromRgb(0xFF, 0x5C, 0x5C);

    private static Color TemperatureColor(double celsius) =>
        celsius < 60 ? Color.FromRgb(0x4C, 0xD9, 0x7B)
        : celsius < 80 ? Color.FromRgb(0xFF, 0xB3, 0x47)
        : Color.FromRgb(0xFF, 0x5C, 0x5C);

    private void Draw()
    {
        double width = Graph.ActualWidth;
        double height = Graph.ActualHeight;
        if (width <= 0 || height <= 0) return;

        // GPU 使用率は常に 0 - 100% の固定スケールで表示する
        UsageLine.Points = Sparkline.ToPoints(_history, 100, width, height, clampValues: true);
        UsageLine.Stroke = new SolidColorBrush(UsageColor(_history.Count == 0 ? 0 : _history[^1]));
    }

    private void Graph_SizeChanged(object sender, SizeChangedEventArgs e) => Draw();
}
