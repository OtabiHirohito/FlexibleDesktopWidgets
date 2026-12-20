using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace DesktopWidgets;

/// <summary>モニタの明るさを操作するウィジェット</summary>
public partial class BrightnessWidget : UserControl
{
    private const int BrightnessStep = 5;

    private int _brightness = -1;
    private int _pendingBrightness = -1;
    private bool _brightnessBusy;
    private bool _brightnessUnsupported;
    private IntPtr _brightnessMonitor;

    public BrightnessWidget(string id)
    {
        InitializeComponent();

        Loaded += (_, _) => _ = LoadBrightnessAsync();
    }

    private IntPtr GetMonitorHandle()
    {
        var window = Window.GetWindow(this);
        return window != null ? new WindowInteropHelper(window).Handle : IntPtr.Zero;
    }

    /// <summary>現在の明るさを読み込む。取得できたら true。</summary>
    private async Task<bool> LoadBrightnessAsync()
    {
        IntPtr handle = GetMonitorHandle();
        int? value = await Task.Run(() => BrightnessController.Get(handle));
        _brightnessMonitor = BrightnessController.GetMonitor(handle);

        if (value is int brightness)
        {
            _brightness = brightness;
            BrightnessText.Text = $"{brightness}%";
            BrightnessText.ToolTip = null;
            return true;
        }

        _brightness = -1;
        BrightnessText.Text = "—";
        BrightnessText.ToolTip = "このディスプレイは明るさの変更に対応していません";
        return false;
    }

    private void BrightnessUp_Click(object sender, RoutedEventArgs e) => ChangeBrightness(BrightnessStep);

    private void BrightnessDown_Click(object sender, RoutedEventArgs e) => ChangeBrightness(-BrightnessStep);

    private async void ChangeBrightness(int delta)
    {
        // ウィンドウが別のモニタへ移動していたら、そのモニタの明るさを読み直す
        IntPtr monitor = BrightnessController.GetMonitor(GetMonitorHandle());
        bool reloaded = false;
        if (monitor != _brightnessMonitor)
        {
            _brightnessUnsupported = false;
            await LoadBrightnessAsync();
            reloaded = true;
        }

        if (_brightnessUnsupported) return;

        if (!reloaded && _brightness < 0)
            await LoadBrightnessAsync();

        // 取得できなくても設定だけは試せるモニタがあるため、その場合は 50% を基準にする
        int current = _brightness >= 0 ? _brightness : 50;
        int target = Math.Clamp(current + delta, 0, 100);

        _brightness = target;
        BrightnessText.Text = $"{target}%";
        _pendingBrightness = target;

        // 連打されたときは最新の値だけを順番に反映する
        if (_brightnessBusy) return;

        _brightnessBusy = true;
        try
        {
            while (_pendingBrightness >= 0)
            {
                int value = _pendingBrightness;
                _pendingBrightness = -1;

                IntPtr handle = GetMonitorHandle();
                bool ok = await Task.Run(() => BrightnessController.Set(handle, value));
                if (ok) continue;

                _brightnessUnsupported = true;
                _brightness = -1;
                BrightnessText.Text = "—";
                BrightnessText.ToolTip = "このディスプレイは明るさの変更に対応していません";
                break;
            }
        }
        finally
        {
            _brightnessBusy = false;
        }
    }
}
