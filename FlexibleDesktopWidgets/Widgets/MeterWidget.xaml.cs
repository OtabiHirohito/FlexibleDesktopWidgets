using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>CPU・メモリ・ディスクで共通利用するメーター型ウィジェット</summary>
public partial class MeterWidget : UserControl, IWidgetMenuProvider
{
    private readonly Func<(double Percent, string Detail)> _provider;
    private readonly Func<IEnumerable<Control>>? _menu;

    public MeterWidget(string title, string icon, Func<(double Percent, string Detail)> provider, int intervalMs = 1000,
                       Func<IEnumerable<Control>>? menu = null)
    {
        InitializeComponent();
        TitleText.Text = $"{icon} {title}";
        _provider = provider;
        _menu = menu;
        Update();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(intervalMs) };
        timer.Tick += (_, _) => Update();
        timer.Start();
        Unloaded += (_, _) => timer.Stop(); // 削除時にタイマーを止める
    }

    public IEnumerable<Control> GetMenuItems() => _menu?.Invoke() ?? Array.Empty<Control>();

    private void Update()
    {
        var (pct, detail) = _provider();
        PercentText.Text = $"{pct:F0}%";
        DetailText.Text = detail;
        Bar.Value = pct;
        Bar.Foreground = new SolidColorBrush(pct < 60 ? Color.FromRgb(0x4C, 0xD9, 0x7B)
                                           : pct < 85 ? Color.FromRgb(0xFF, 0xB3, 0x47)
                                                      : Color.FromRgb(0xFF, 0x5C, 0x5C));
    }
}
