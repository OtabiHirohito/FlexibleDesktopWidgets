using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>既定のマイクのミュート状態を表示・切り替えるウィジェット</summary>
public partial class MicrophoneWidget : UserControl
{
    private readonly DispatcherTimer _micTimer;

    private static readonly Brush NormalBackground = BrushUtil.Create(0x22, 0xFF, 0xFF, 0xFF);
    private static readonly Brush MutedBackground = BrushUtil.Create(0x55, 0xE0, 0x5A, 0x5A);
    private static readonly Brush MutedTextBrush = BrushUtil.Create(0xFF, 0xFF, 0x9A, 0x9A);
    private static readonly Brush NormalTextBrush = BrushUtil.Create(0xFF, 0xFF, 0xFF, 0xFF);

    public MicrophoneWidget(string id)
    {
        InitializeComponent();

        // マイクのミュートは外部（ヘッドセットのボタンなど）からも変わるため、
        // 定期的に表示を更新する
        _micTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _micTimer.Tick += (_, _) => UpdateMicrophone();

        Loaded += (_, _) =>
        {
            UpdateMicrophone();
            _micTimer.Start();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                UpdateMicrophone();
                _micTimer.Start();
            }
            else
            {
                _micTimer.Stop();
            }
        };
        Unloaded += (_, _) => _micTimer.Stop();
    }

    private void UpdateMicrophone()
    {
        if (!VolumeController.TryGetMicrophoneMute(out bool muted))
        {
            // マイクが無い、またはミュート切り替えに対応していない
            MicMuteButton.IsEnabled = false;
            MicMuteButton.Opacity = 0.4;
            MicMuteButton.Background = NormalBackground;
            MicMuteButton.ToolTip = "マイクが見つからないか、ミュートの切り替えに対応していません";
            MicStateText.Text = "—";
            MicStateText.Foreground = NormalTextBrush;
            MicStateText.ToolTip = null;
            return;
        }

        MicMuteButton.IsEnabled = true;
        MicMuteButton.Opacity = 1;
        MicMuteButton.Background = muted ? MutedBackground : NormalBackground;
        MicMuteButton.ToolTip = muted ? "マイクのミュートを解除" : "マイクをミュートにする";
        MicStateText.Text = muted ? "ミュート" : "オン";
        MicStateText.Foreground = muted ? MutedTextBrush : NormalTextBrush;
        MicStateText.ToolTip = muted ? "マイクはミュート中" : null;
    }

    private void MicMute_Click(object sender, RoutedEventArgs e)
    {
        if (!VolumeController.ToggleMicrophoneMute())
        {
            MicMuteButton.ToolTip = "このマイクはミュートの切り替えに対応していません";
            return;
        }

        UpdateMicrophone();
    }
}
