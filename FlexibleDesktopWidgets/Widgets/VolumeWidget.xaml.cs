using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>既定のオーディオデバイスの音量とミュートを操作するウィジェット</summary>
public partial class VolumeWidget : UserControl
{
    private const float VolumeStep = 0.02f;

    private readonly DispatcherTimer _volumeTimer;
    private bool _updatingSlider;

    public VolumeWidget(string id)
    {
        InitializeComponent();

        // 音量・ミュートは外部（メディアキーやヘッドセットなど）からも変わるため、
        // 定期的に表示を更新する
        _volumeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _volumeTimer.Tick += (_, _) => UpdateVolume();

        Loaded += (_, _) =>
        {
            UpdateVolume();
            _volumeTimer.Start();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                UpdateVolume();
                _volumeTimer.Start();
            }
            else
            {
                _volumeTimer.Stop();
            }
        };
        Unloaded += (_, _) => _volumeTimer.Stop();
    }

    private void UpdateVolume()
    {
        if (VolumeController.TryGet(out float scalar, out bool muted))
        {
            int percent = (int)Math.Round(scalar * 100);
            VolumeText.Text = $"{percent}%";
            MuteButton.Content = muted ? "🔇" : "🔊";
            MuteButton.ToolTip = muted ? "ミュートを解除" : "ミュートにする";

            // スライダーをドラッグしている間は、つまみの位置を上書きしない
            VolumeSlider.IsEnabled = true;
            if (!VolumeSlider.IsMouseCaptureWithin)
            {
                _updatingSlider = true;
                VolumeSlider.Value = percent;
                _updatingSlider = false;
            }
        }
        else
        {
            VolumeText.Text = "--%";
            MuteButton.Content = "🔊";
            VolumeSlider.IsEnabled = false;
        }
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // 音量表示に合わせてスライダーを動かしたときは、音量を変え直さない
        if (_updatingSlider) return;
        if (!VolumeController.TryGet(out float current, out _)) return;

        float target = (float)(e.NewValue / 100.0);
        if (Math.Abs(target - current) < 0.005f) return;

        ChangeVolume(target - current);
    }

    private void VolumeUp_Click(object sender, RoutedEventArgs e) => ChangeVolume(VolumeStep);

    private void VolumeDown_Click(object sender, RoutedEventArgs e) => ChangeVolume(-VolumeStep);

    private void ChangeVolume(float delta)
    {
        // Core Audio が使えない環境では、Windows の音量キーで代用する
        if (!VolumeController.Adjust(delta))
            MediaKeys.Send(delta > 0 ? MediaKeys.VolumeUp : MediaKeys.VolumeDown);

        UpdateVolume();
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (!VolumeController.ToggleMute())
            MediaKeys.Send(MediaKeys.VolumeMute);

        UpdateVolume();
    }
}
