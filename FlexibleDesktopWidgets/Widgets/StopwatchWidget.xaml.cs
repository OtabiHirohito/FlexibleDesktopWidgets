using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>経過時間を計測するストップウォッチウィジェット</summary>
public partial class StopwatchWidget : UserControl, IWidgetMenuProvider
{
    private readonly Stopwatch _stopwatch = new();
    private readonly DispatcherTimer _timer;
    private int _laps;
    private TimeSpan _lastLap;

    public StopwatchWidget()
    {
        InitializeComponent();

        // 描画処理に負けて更新が遅れないよう、Render より高い優先度で動かす
        _timer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(50),
        };
        _timer.Tick += (_, _) => Update();

        Update();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) Update();
            SyncTimer();
        };
        Unloaded += (_, _) => _timer.Stop(); // 削除時にタイマーを止める
    }

    #region 右クリックメニュー

    public IEnumerable<Control> GetMenuItems()
    {
        var reset = new MenuItem { Header = "リセット" };
        reset.Click += (_, _) => Reset();
        return new Control[] { reset };
    }

    #endregion

    /// <summary>表示中かつ計測中のみタイマーを動かす（非表示中も Stopwatch 自体は進み続ける）</summary>
    private void SyncTimer()
    {
        if (_stopwatch.IsRunning && IsVisible) _timer.Start();
        else _timer.Stop();
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_stopwatch.IsRunning) _stopwatch.Stop();
        else _stopwatch.Start();

        Update();
        SyncTimer();
    }

    private void Lap_Click(object sender, RoutedEventArgs e)
    {
        if (!_stopwatch.IsRunning) return;

        var elapsed = _stopwatch.Elapsed;
        _laps++;
        var lapTime = elapsed - _lastLap;
        _lastLap = elapsed;

        LapText.Text = $"ラップ {_laps}  {Format(lapTime)}（合計 {Format(elapsed)}）";
    }

    private void Reset_Click(object sender, RoutedEventArgs e) => Reset();

    private void Reset()
    {
        _stopwatch.Reset();
        _laps = 0;
        _lastLap = TimeSpan.Zero;
        LapText.Text = "ラップはまだありません";
        _timer.Stop();
        Update();
    }

    private void Update()
    {
        string text = Format(_stopwatch.Elapsed);
        if (TimeText.Text != text) TimeText.Text = text;

        string startLabel = _stopwatch.IsRunning
            ? "一時停止"
            : _stopwatch.Elapsed > TimeSpan.Zero ? "再開" : "スタート";
        if (!Equals(StartButton.Content, startLabel)) StartButton.Content = startLabel;

        bool canLap = _stopwatch.IsRunning;
        if (LapButton.IsEnabled != canLap) LapButton.IsEnabled = canLap;

        bool canReset = _stopwatch.Elapsed > TimeSpan.Zero;
        if (ResetButton.IsEnabled != canReset) ResetButton.IsEnabled = canReset;
    }

    private static string Format(TimeSpan time)
    {
        long hours = (long)time.TotalHours;
        int minutes = time.Minutes;
        int seconds = time.Seconds;
        int centiseconds = time.Milliseconds / 10;

        return hours > 0
            ? $"{hours}:{minutes:00}:{seconds:00}.{centiseconds:00}"
            : $"{minutes:00}:{seconds:00}.{centiseconds:00}";
    }
}
