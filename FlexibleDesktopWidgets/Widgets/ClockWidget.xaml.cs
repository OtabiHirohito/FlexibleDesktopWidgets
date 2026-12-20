using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopWidgets;

public partial class ClockWidget : UserControl, IWidgetMenuProvider
{
    private static readonly CultureInfo Ja = new("ja-JP");

    private readonly WidgetPos _pos;
    private readonly ClockTimeZone _timeZone;

    public ClockWidget(string id)
    {
        InitializeComponent();
        _pos = App.Settings.Get(id);
        _timeZone = new ClockTimeZone(_pos);

        Update();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Update();
        timer.Start();
        Unloaded += (_, _) => timer.Stop(); // 削除時にタイマーを止める
    }

    #region 右クリックメニュー

    public IEnumerable<Control> GetMenuItems()
    {
        var seconds = new MenuItem
        {
            Header = "秒を表示",
            IsCheckable = true,
            IsChecked = _pos.ClockShowSeconds,
        };
        seconds.Click += (_, _) =>
        {
            _pos.ClockShowSeconds = seconds.IsChecked;
            SettingsStore.Save(App.Settings);
            Update();
        };

        return new Control[] { seconds, _timeZone.CreateMenu(this, Update) };
    }

    #endregion

    private void Update()
    {
        bool local = _timeZone.IsLocal;
        var now = _timeZone.Now;

        TimeText.Text = _pos.ClockShowSeconds ? now.ToString("HH:mm:ss") : now.ToString("HH:mm");
        DateText.Text = now.ToString("yyyy年M月d日 dddd", Ja);

        // 世界時計のときだけ地域名と UTC オフセットを添える
        ZoneText.Visibility = local ? Visibility.Collapsed : Visibility.Visible;

        // 3行になると既定サイズに収まらないため、世界時計のときは行間を詰める
        TimeText.LineHeight = local ? double.NaN : 56;
        TimeText.LineStackingStrategy = local
            ? LineStackingStrategy.MaxHeight
            : LineStackingStrategy.BlockLineHeight;

        if (!local)
        {
            ZoneText.Text = _timeZone.DisplayText;
            ZoneText.ToolTip = _timeZone.ToolTip;
        }
    }
}
