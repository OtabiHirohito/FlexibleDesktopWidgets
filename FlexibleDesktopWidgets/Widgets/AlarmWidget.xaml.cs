using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>指定した時刻に知らせるアラームウィジェット</summary>
public partial class AlarmWidget : UserControl, IWidgetMenuProvider
{
    private static readonly Brush EnabledBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0xD9, 0x7B));
    private static readonly Brush DisabledBrush = new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xC8));
    private static readonly Brush OnBackground = new SolidColorBrush(Color.FromArgb(0x55, 0x4C, 0xD9, 0x7B));
    private static readonly Brush OffBackground = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));

    private readonly WidgetPos _pos;
    private readonly DispatcherTimer _timer;
    private readonly NotificationPlayer _sound = new();
    private DateOnly _lastFired = DateOnly.MinValue;

    public AlarmWidget(string id)
    {
        InitializeComponent();
        _pos = App.Settings.Get(id);
        if (!TryParseTime(_pos.AlarmTime, out _)) _pos.AlarmTime = "07:00";

        Update();
        // 描画処理に負けてアラーム判定が遅れないよう、Render より高い優先度で動かす
        _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Unloaded += (_, _) =>
        {
            _timer.Stop();
            _sound.Stop();
        };
    }

    #region 右クリックメニュー

    public IEnumerable<Control> GetMenuItems()
    {
        var set = new MenuItem { Header = "アラーム時刻を設定…" };
        set.Click += (_, _) => SetAlarm();

        var input = new MenuItem { Header = "時刻を直接入力…" };
        input.Click += (_, _) => SetAlarmByText();

        var sound = SoundMenuItem.Create(this, _pos, _sound);

        var clear = new MenuItem { Header = "アラームを解除" };
        clear.Click += (_, _) => SetEnabled(false);

        return new Control[] { set, input, sound, clear };
    }

    #endregion

    private void Tick()
    {
        if (IsVisible)
        {
            string nowText = $"現在 {DateTime.Now:HH:mm:ss}";
            if (NowText.Text != nowText) NowText.Text = nowText;
        }

        if (!_pos.AlarmEnabled) return;
        if (!TryParseTime(_pos.AlarmTime, out var alarm)) return;

        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);
        var target = now.Date + alarm;

        // タイマーの誤差で秒ちょうどを逃さないよう、1分間の幅で判定する
        if (now >= target && now < target.AddMinutes(1) && _lastFired != today)
        {
            _lastFired = today;
            Fire();
        }
    }

    private void Fire()
    {
        SetEnabled(false);
        _sound.Play(_pos.SoundPath);

        var owner = Window.GetWindow(this);
        const string message = "アラームの時刻になりました。";
        const string title = "アラーム";

        if (owner is { IsVisible: true })
            MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        else
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

        _sound.Stop();
    }

    private void Update()
    {
        AlarmText.Text = TryParseTime(_pos.AlarmTime, out var alarm)
            ? $"{alarm.Hours:00}:{alarm.Minutes:00}"
            : "--:--";
        NowText.Text = $"現在 {DateTime.Now:HH:mm:ss}";

        StateText.Text = _pos.AlarmEnabled ? "ON" : "OFF";
        StateText.Foreground = _pos.AlarmEnabled ? EnabledBrush : DisabledBrush;

        ToggleButton.Content = _pos.AlarmEnabled ? "OFFにする" : "ONにする";
        ToggleButton.Background = _pos.AlarmEnabled ? OnBackground : OffBackground;
    }

    private void SetEnabled(bool enabled)
    {
        _pos.AlarmEnabled = enabled;
        SettingsStore.Save(App.Settings);
        Update();
    }

    private void Toggle_Click(object sender, RoutedEventArgs e) => SetEnabled(!_pos.AlarmEnabled);

    private void Set_Click(object sender, RoutedEventArgs e) => SetAlarm();

    private void SetAlarm()
    {
        var owner = Window.GetWindow(this);
        if (!TryParseTime(_pos.AlarmTime, out var current))
            current = TimeSpan.FromHours(7);

        var picked = TimePickerDialog.Show(owner, "アラーム時刻", current, showSeconds: false);
        if (picked is not TimeSpan alarm) return;

        _pos.AlarmTime = $"{alarm.Hours:00}:{alarm.Minutes:00}";
        _pos.AlarmEnabled = true;
        SettingsStore.Save(App.Settings);
        Update();
    }

    /// <summary>キーボードで時刻を直接入力する（従来の方法）</summary>
    private void SetAlarmByText()
    {
        var owner = Window.GetWindow(this);
        string? input = InputDialog.Show(owner, "アラーム時刻",
            "24時間制の HH:mm 形式で入力してください（例: 07:30）", _pos.AlarmTime);

        if (input == null) return;

        if (!TryParseTime(input, out var alarm))
        {
            const string message = "時刻の形式が正しくありません。\n「7:30」「07:30」のように入力してください。";
            if (owner != null)
                MessageBox.Show(owner, message, "アラーム", MessageBoxButton.OK, MessageBoxImage.Warning);
            else
                MessageBox.Show(message, "アラーム", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _pos.AlarmTime = $"{alarm.Hours:00}:{alarm.Minutes:00}";
        _pos.AlarmEnabled = true;
        SettingsStore.Save(App.Settings);
        Update();
    }

    private static bool TryParseTime(string? text, out TimeSpan time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Trim().Split(':', '：');
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[0], out int hours) || !int.TryParse(parts[1], out int minutes)) return false;
        if (hours is < 0 or > 23 || minutes is < 0 or > 59) return false;

        time = new TimeSpan(hours, minutes, 0);
        return true;
    }
}
