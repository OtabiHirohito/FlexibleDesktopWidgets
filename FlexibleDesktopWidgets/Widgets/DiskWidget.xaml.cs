using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>ディスクの読み取り・書き込み速度をタスクマネージャーのようにグラフ表示するウィジェット</summary>
public partial class DiskWidget : UserControl, IWidgetMenuProvider
{
    private readonly WidgetPos _pos;
    private readonly List<double> _read = new(), _write = new();
    private readonly List<MenuItem> _driveMenuItems = new();
    private readonly DispatcherTimer _timer;
    private readonly object _sampleLock = new();
    private DiskThroughputCounter? _counter;
    private string? _counterDrive;                  // 実際にカウンターを割り当てたドライブ
    private string? _pendingDrive;                  // カウンター準備中のドライブ
    private CancellationTokenSource? _samplingCts;
    private Task? _samplingTask;
    private double _lastRead, _lastWrite;           // 背景スレッドが取得した最新値
    private bool _disposed;

    public DiskWidget(string id)
    {
        InitializeComponent();
        _pos = App.Settings.Get(id);

        // 外付けドライブなどが外れて保存済みのドライブが見つからない場合はシステムドライブへ戻す
        if (!string.IsNullOrWhiteSpace(_pos.DiskDrive)
            && !SystemMonitor.GetDiskVolumes().Any(d =>
                string.Equals(d.Name.TrimEnd('\\'), _pos.DiskDrive, StringComparison.OrdinalIgnoreCase)))
        {
            _pos.DiskDrive = null;
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();

        // 非表示中はUI更新を止める（起動時から非表示ならカウンターも作らない）
        IsVisibleChanged += (_, _) => SyncTimer();
        Unloaded += (_, _) =>
        {
            _disposed = true;
            _timer.Stop();
            ReleaseCounter();
        };

        SyncTimer();
    }

    /// <summary>表示するドライブ（"C:" 形式）。未設定ならシステムドライブ。</summary>
    private string Drive
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_pos.DiskDrive))
                _pos.DiskDrive = SystemMonitor.SystemDriveName;
            return _pos.DiskDrive!;
        }
    }

    #region 右クリックメニュー

    public IEnumerable<Control> GetMenuItems()
    {
        var drives = new MenuItem { Header = "ドライブ" };
        string current = Drive;

        foreach (var info in SystemMonitor.GetDiskVolumes())
        {
            string name = info.Name.TrimEnd('\\');
            var item = new MenuItem
            {
                Header = DescribeDrive(info, name),
                IsCheckable = true,
                IsChecked = string.Equals(name, current, StringComparison.OrdinalIgnoreCase),
                Tag = name,
            };
            item.Click += (_, _) => SelectDrive(name);
            _driveMenuItems.Add(item);
            drives.Items.Add(item);
        }

        return new Control[] { drives };
    }

    private static string DescribeDrive(DriveInfo info, string name)
    {
        try
        {
            return string.IsNullOrWhiteSpace(info.VolumeLabel) ? name : $"{name} {info.VolumeLabel}";
        }
        catch { return name; }
    }

    private void SelectDrive(string drive)
    {
        if (!string.Equals(drive, Drive, StringComparison.OrdinalIgnoreCase))
        {
            _pos.DiskDrive = drive;
            SettingsStore.Save(App.Settings);
        }

        // カウンターを作り直して、前のドライブのグラフを消す
        ReleaseCounter();
        _read.Clear();
        _write.Clear();

        SyncDriveMenu();
        Tick();
    }

    /// <summary>右クリックメニューのチェック状態を現在のドライブに合わせる</summary>
    private void SyncDriveMenu()
    {
        string current = Drive;
        MenuHelper.CheckOnly(_driveMenuItems, item =>
            item.Tag is string name && string.Equals(name, current, StringComparison.OrdinalIgnoreCase));
    }

    #endregion

    private void Tick()
    {
        string drive = Drive;
        EnsureCounter(drive);

        // PerformanceCounter.NextValue() は数秒ブロックすることがあるため、
        // UI スレッドでは呼ばず背景スレッドが取得した最新値を使う。
        double read, write;
        lock (_sampleLock)
        {
            read = _lastRead;
            write = _lastWrite;
        }

        Sparkline.Push(_read, read);
        Sparkline.Push(_write, write);

        ReadText.Text = FormatSpeed(read);
        WriteText.Text = FormatSpeed(write);
        CapacityText.Text = FormatCapacity(drive);
        Draw();
    }

    /// <summary>表示中だけUIタイマーを動かす。</summary>
    private void SyncTimer()
    {
        if (_disposed) return;

        if (IsVisible)
        {
            Tick();
            _timer.Start();
            StartSampling(Drive);
        }
        else
        {
            _timer.Stop();
            // 一度表示した後は背景取得を続ける（UI スレッドは止めない）。
            // 非表示のまま起動した場合は Tick されないため、カウンター自体が作られない。
        }
    }

    /// <summary>カウンターの取得を背景スレッドで 1 秒ごとに行う。</summary>
    private void StartSampling(string drive)
    {
        if (_disposed) return;
        if (_samplingCts != null) return;
        if (_counter == null || !string.Equals(_counterDrive, drive, StringComparison.OrdinalIgnoreCase)) return;

        var counter = _counter;
        var cts = new CancellationTokenSource();
        _samplingCts = cts;

        // NextValue() が数秒ブロックしてもスレッドプールを占有しないよう専用スレッドで回す
        _samplingTask = Task.Factory.StartNew(() =>
        {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    double read = 0, write = 0;
                    try { (read, write) = counter.Next(); } catch { }

                    lock (_sampleLock)
                    {
                        _lastRead = read;
                        _lastWrite = write;
                    }

                    if (cts.IsCancellationRequested) break;
                    Thread.Sleep(1000);
                }
            }
            finally
            {
                cts.Dispose();
            }
        }, cts.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>サンプリングを止める。実行中のタスクは完了後に返す。</summary>
    private Task? StopSampling()
    {
        var cts = _samplingCts;
        var task = _samplingTask;
        _samplingCts = null;
        _samplingTask = null;

        cts?.Cancel();
        return task;
    }

    /// <summary>カウンターを解放する。取得中の場合は完了を待ってから破棄する。</summary>
    private void ReleaseCounter()
    {
        var task = StopSampling();
        var counter = _counter;
        _counter = null;
        _counterDrive = null;
        _pendingDrive = null;

        if (counter == null) return;
        if (task == null) counter.Dispose();
        else _ = task.ContinueWith(_ => counter.Dispose(), TaskScheduler.Default);
    }

    /// <summary>
    /// パフォーマンスカウンターの初回初期化は数秒かかることがあるため、
    /// UI を止めないよう裏でカウンターを作る。
    /// </summary>
    private void EnsureCounter(string drive)
    {
        if (_disposed) return;
        if (string.Equals(_counterDrive, drive, StringComparison.OrdinalIgnoreCase)) return;
        if (string.Equals(_pendingDrive, drive, StringComparison.OrdinalIgnoreCase)) return;

        _pendingDrive = drive;
        Task.Run(() =>
        {
            var counter = new DiskThroughputCounter(drive);
            Dispatcher.InvokeAsync(() =>
            {
                if (_disposed || !string.Equals(_pendingDrive, drive, StringComparison.OrdinalIgnoreCase))
                {
                    counter.Dispose();
                    return;
                }

                _counter = counter;
                _counterDrive = drive;
                if (IsVisible && !_disposed) StartSampling(drive);
            });
        });
    }

    private static string FormatCapacity(string drive)
    {
        var (used, total) = SystemMonitor.GetDiskUsage(drive);
        if (total <= 0) return $"{drive} 容量を取得できません";

        double pct = used / total * 100;
        return $"{drive} {FormatSize(used)} / {FormatSize(total)}（{pct:F0}%）";
    }

    private void Draw()
    {
        double width = Graph.ActualWidth;
        double height = Graph.ActualHeight;
        if (width <= 0 || height <= 0) return;

        double maxRead = _read.Count == 0 ? 0 : _read.Max();
        double maxWrite = _write.Count == 0 ? 0 : _write.Max();
        double max = Math.Max(1024 * 1024, Math.Max(maxRead, maxWrite)); // 最低でも1MB/sを上限に

        ReadLine.Points = Sparkline.ToPoints(_read, max, width, height, clampValues: false);
        WriteLine.Points = Sparkline.ToPoints(_write, max, width, height, clampValues: false);
    }

    private void Graph_SizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    private static string FormatSpeed(double bytesPerSec) =>
        bytesPerSec >= 1024.0 * 1024 * 1024 ? $"{bytesPerSec / 1024 / 1024 / 1024:F2} GB/s"
        : bytesPerSec >= 1024 * 1024 ? $"{bytesPerSec / 1024 / 1024:F1} MB/s"
        : bytesPerSec >= 1024 ? $"{bytesPerSec / 1024:F0} KB/s"
        : $"{bytesPerSec:F0} B/s";

    /// <summary>容量表示用。1TB 以上は TB 表記にする。</summary>
    private static string FormatSize(double bytes)
    {
        const double gb = 1024.0 * 1024 * 1024;
        return bytes >= 1024 * gb ? $"{bytes / (1024 * gb):F2} TB" : $"{bytes / gb:F1} GB";
    }
}
