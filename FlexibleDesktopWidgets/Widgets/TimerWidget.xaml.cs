using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>設定した時間をカウントダウンするタイマーウィジェット</summary>
public partial class TimerWidget : UserControl, IWidgetMenuProvider
{
    private static readonly Brush NormalBrush = Brushes.White;
    private static readonly Brush FinishedBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x5C, 0x5C));
    private static readonly Brush ProgressBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0xD9, 0x7B));

    private readonly WidgetPos _pos;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _alarmTimer;
    private readonly NotificationPlayer _sound = new();
    private TimeSpan _total;
    private TimeSpan _remaining;
    private DateTime _endAt;
    private bool _running;
    private bool _finished;
    private bool _flash;
    private int _beepsLeft;
    private int _shownSeconds = -1;
    private bool _customSound;

    public TimerWidget(string id)
    {
        InitializeComponent();
        _pos = App.Settings.Get(id);

        if (_pos.TimerSeconds is < 1 or > 86400) _pos.TimerSeconds = 300;
        _total = TimeSpan.FromSeconds(_pos.TimerSeconds);
        _remaining = _total;

        // 計測中のみ動かす。表示は秒が変わったときだけ更新して再描画を抑える。
        // 描画処理に負けて更新が遅れないよう、Render より高い優先度で動かす。
        _timer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(100),
        };
        _timer.Tick += (_, _) => Tick();

        _alarmTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(600),
        };
        _alarmTimer.Tick += (_, _) => Beep();

        Update();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) Update();
        };
        Unloaded += (_, _) =>
        {
            // 削除時にタイマーを止める
            _timer.Stop();
            _alarmTimer.Stop();
            _sound.Stop();
        };
    }

    #region 右クリックメニュー

    public IEnumerable<Control> GetMenuItems()
    {
        var set = new MenuItem { Header = "時間を設定…" };
        set.Click += (_, _) => SetDuration();

        var input = new MenuItem { Header = "時間を直接入力…" };
        input.Click += (_, _) => SetDurationByText();

        var sound = SoundMenuItem.Create(this, _pos, _sound);

        var reset = new MenuItem { Header = "リセット" };
        reset.Click += (_, _) => Reset();

        return new Control[] { set, input, sound, reset };
    }

    #endregion

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            Pause();
            return;
        }

        if (_finished)
        {
            _remaining = _total;
            _finished = false;
        }

        if (_remaining <= TimeSpan.Zero) return;

        StopAlarm();
        _running = true;
        _endAt = DateTime.Now + _remaining;
        _timer.Start();
        Update();
    }

    private void Reset()
    {
        _running = false;
        _finished = false;
        _remaining = _total;
        _timer.Stop();
        StopAlarm();
        Update();
    }

    private void Reset_Click(object sender, RoutedEventArgs e) => Reset();

    private void Pause()
    {
        if (!_running) return;

        _remaining = _endAt - DateTime.Now;
        if (_remaining < TimeSpan.Zero) _remaining = TimeSpan.Zero;
        _running = false;
        _timer.Stop();
        Update();
    }

    private void Tick()
    {
        if (!_running) return;

        _remaining = _endAt - DateTime.Now;
        if (_remaining <= TimeSpan.Zero)
        {
            _remaining = TimeSpan.Zero;
            _running = false;
            _finished = true;
            _timer.Stop();
            OnFinished();
            Update();
            return;
        }

        // 非表示中は描画せず、秒の表示が変わったときだけ UI を更新する
        if (!IsVisible) return;

        int seconds = (int)Math.Ceiling(_remaining.TotalSeconds);
        if (seconds == _shownSeconds) return;

        _shownSeconds = seconds;
        Update();
    }

    private void OnFinished()
    {
        _beepsLeft = 6;
        _alarmTimer.Start();

        _customSound = NotificationPlayer.HasCustomSound(_pos.SoundPath);
        if (_customSound) _sound.Play(_pos.SoundPath);
        else SystemSounds.Exclamation.Play();
    }

    private void Beep()
    {
        _flash = !_flash;
        TimeText.Foreground = _flash ? FinishedBrush : NormalBrush;

        // ファイル指定時は最初に一度だけ再生し、点滅だけを続ける
        if (!_customSound) SystemSounds.Exclamation.Play();

        if (--_beepsLeft <= 0)
        {
            _alarmTimer.Stop();
            TimeText.Foreground = FinishedBrush;
        }
    }

    private void StopAlarm()
    {
        _alarmTimer.Stop();
        _sound.Stop();
        _customSound = false;
        _beepsLeft = 0;
        _flash = false;
        TimeText.Foreground = NormalBrush;
    }

    private void Update()
    {
        _shownSeconds = (int)Math.Ceiling(_remaining.TotalSeconds);

        string text = _finished ? "終了" : Format(_remaining);
        if (TimeText.Text != text) TimeText.Text = text;

        Brush timeBrush = _finished ? FinishedBrush : NormalBrush;
        if (!ReferenceEquals(TimeText.Foreground, timeBrush)) TimeText.Foreground = timeBrush;

        double total = Math.Max(1, _total.TotalSeconds);
        double value = Math.Clamp((1 - _remaining.TotalSeconds / total) * 100, 0, 100);
        if (Math.Abs(Bar.Value - value) > 0.01) Bar.Value = value;

        Brush barBrush = _finished ? FinishedBrush : ProgressBrush;
        if (!ReferenceEquals(Bar.Foreground, barBrush)) Bar.Foreground = barBrush;

        string startLabel = _running ? "一時停止" : _finished ? "もう一度" : "スタート";
        if (!Equals(StartButton.Content, startLabel)) StartButton.Content = startLabel;

        bool canSet = !_running;
        if (SetButton.IsEnabled != canSet) SetButton.IsEnabled = canSet;

        bool canReset = _running || _remaining != _total || _finished;
        if (ResetButton.IsEnabled != canReset) ResetButton.IsEnabled = canReset;
    }

    private void Set_Click(object sender, RoutedEventArgs e) => SetDuration();

    private void SetDuration()
    {
        var owner = Window.GetWindow(this);
        var picked = TimePickerDialog.Show(owner, "タイマー時間", _total, showSeconds: true);
        if (picked is not TimeSpan duration || duration <= TimeSpan.Zero) return;

        ApplyDuration(duration);
    }

    /// <summary>キーボードで時間を直接入力する（従来の方法）</summary>
    private void SetDurationByText()
    {
        var owner = Window.GetWindow(this);
        string? input = InputDialog.Show(owner, "タイマー時間",
            "例: 5（5分） / 1:30（1分30秒） / 90s（90秒）", FormatInput(_total));

        if (input == null) return;

        if (!TryParseDuration(input, out var duration))
        {
            const string message =
                "時間の形式が正しくありません。\n「5」（5分）、「1:30」（1分30秒）、「90s」（90秒）のように入力してください。";
            if (owner != null)
                MessageBox.Show(owner, message, "タイマー", MessageBoxButton.OK, MessageBoxImage.Warning);
            else
                MessageBox.Show(message, "タイマー", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ApplyDuration(duration);
    }

    private void ApplyDuration(TimeSpan duration)
    {
        _total = duration;
        _pos.TimerSeconds = (int)duration.TotalSeconds;
        SettingsStore.Save(App.Settings);
        Reset();
    }

    /// <summary>カウントダウン表示用（端数は切り上げて「05:00」から始まるようにする）</summary>
    private static string Format(TimeSpan time)
    {
        if (time < TimeSpan.Zero) time = TimeSpan.Zero;

        int totalSeconds = (int)Math.Ceiling(time.TotalSeconds);
        int hours = totalSeconds / 3600;
        int minutes = totalSeconds % 3600 / 60;
        int seconds = totalSeconds % 60;

        return hours > 0 ? $"{hours}:{minutes:00}:{seconds:00}" : $"{minutes:00}:{seconds:00}";
    }

    private static string FormatInput(TimeSpan time)
    {
        if (time.TotalSeconds < 60) return $"{(int)time.TotalSeconds}s";
        if (time.TotalSeconds % 60 == 0) return $"{(int)time.TotalMinutes}";
        return $"{(int)time.TotalMinutes}:{time.Seconds:00}";
    }

    /// <summary>「5」（分）・「1:30」（分:秒）・「90s」（秒）を受け付ける</summary>
    private static bool TryParseDuration(string text, out TimeSpan duration)
    {
        duration = default;
        text = text.Trim();
        if (text.Length == 0) return false;

        bool secondsOnly = text.EndsWith('s') || text.EndsWith('S') || text.EndsWith('秒');
        if (secondsOnly) text = text[..^1];

        if (text.Contains(':'))
        {
            var parts = text.Split(':');
            if (parts.Length is < 2 or > 3) return false;

            var numbers = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!int.TryParse(parts[i], out numbers[i]) || numbers[i] < 0) return false;

            int hours = 0, minutes, seconds;
            if (numbers.Length == 2)
            {
                minutes = numbers[0];
                seconds = numbers[1];
            }
            else
            {
                hours = numbers[0];
                minutes = numbers[1];
                seconds = numbers[2];
            }

            if (hours > 23 || minutes > 59 || seconds > 59) return false;

            duration = new TimeSpan(hours, minutes, seconds);
            return duration > TimeSpan.Zero;
        }

        if (!int.TryParse(text, out int value) || value <= 0) return false;

        duration = secondsOnly ? TimeSpan.FromSeconds(value) : TimeSpan.FromMinutes(value);
        return duration <= TimeSpan.FromHours(24);
    }
}
