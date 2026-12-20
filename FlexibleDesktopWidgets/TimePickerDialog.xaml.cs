using System.Windows;
using System.Windows.Input;

namespace DesktopWidgets;

/// <summary>＋／− ボタンとマウスホイールで時刻・時間を設定するダイアログ</summary>
public partial class TimePickerDialog : Window
{
    private readonly bool _showSeconds;
    private int _hours;
    private int _minutes;
    private int _seconds;

    public TimeSpan Value => new(_hours, _minutes, _seconds);

    public TimePickerDialog(string title, TimeSpan initial, bool showSeconds)
    {
        InitializeComponent();
        TitleText.Text = title;
        _showSeconds = showSeconds;
        _hours = Math.Clamp(initial.Hours, 0, 23);
        _minutes = Math.Clamp(initial.Minutes, 0, 59);
        _seconds = showSeconds ? Math.Clamp(initial.Seconds, 0, 59) : 0;

        SecondColumn.Visibility = showSeconds ? Visibility.Visible : Visibility.Collapsed;
        SecondColon.Visibility = SecondColumn.Visibility;

        UpdateText();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>設定された時刻。キャンセルされたときは null。</summary>
    public static TimeSpan? Show(Window? owner, string title, TimeSpan initial, bool showSeconds)
    {
        var dialog = new TimePickerDialog(title, initial, showSeconds) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    private void UpdateText()
    {
        HourText.Text = _hours.ToString("00");
        MinuteText.Text = _minutes.ToString("00");
        SecondText.Text = _seconds.ToString("00");

        // タイマーは 0 秒を許可しない
        OkButton.IsEnabled = !_showSeconds || _hours + _minutes + _seconds > 0;
    }

    private void SetHour(int value)
    {
        _hours = (value + 24) % 24;
        UpdateText();
    }

    private void SetMinute(int value)
    {
        _minutes = (value + 60) % 60;
        UpdateText();
    }

    private void SetSecond(int value)
    {
        _seconds = (value + 60) % 60;
        UpdateText();
    }

    private void HourUp_Click(object sender, RoutedEventArgs e) => SetHour(_hours + 1);
    private void HourDown_Click(object sender, RoutedEventArgs e) => SetHour(_hours - 1);
    private void MinuteUp_Click(object sender, RoutedEventArgs e) => SetMinute(_minutes + 1);
    private void MinuteDown_Click(object sender, RoutedEventArgs e) => SetMinute(_minutes - 1);
    private void SecondUp_Click(object sender, RoutedEventArgs e) => SetSecond(_seconds + 1);
    private void SecondDown_Click(object sender, RoutedEventArgs e) => SetSecond(_seconds - 1);

    private void Hour_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        SetHour(_hours + (e.Delta > 0 ? 1 : -1));
        e.Handled = true;
    }

    private void Minute_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        SetMinute(_minutes + (e.Delta > 0 ? 1 : -1));
        e.Handled = true;
    }

    private void Second_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        SetSecond(_seconds + (e.Delta > 0 ? 1 : -1));
        e.Handled = true;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (_showSeconds && Value <= TimeSpan.Zero) return;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            Ok_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        WindowChrome.Drag(this, e);
}
