using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>アナログ表示の時計ウィジェット。時計と同じく任意のタイムゾーンを表示できる。</summary>
public partial class AnalogClockWidget : UserControl, IWidgetMenuProvider
{
    private static readonly CultureInfo Ja = new("ja-JP");
    private static readonly Brush MinorTickBrush = BrushUtil.Create(0x77, 0xFF, 0xFF, 0xFF);
    private static readonly Brush MajorTickBrush = BrushUtil.Create(0xCC, 0xFF, 0xFF, 0xFF);
    private static readonly Brush HourLabelBrush = BrushUtil.Create(0xAA, 0xFF, 0xFF, 0xFF);

    private const double Center = 100;

    private readonly WidgetPos _pos;
    private readonly ClockTimeZone _timeZone;

    public AnalogClockWidget(string id)
    {
        InitializeComponent();
        _pos = App.Settings.Get(id);
        _timeZone = new ClockTimeZone(_pos);
        BuildFace();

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

    /// <summary>目盛りと12・3・6・9の数字を組み立てる。</summary>
    private void BuildFace()
    {
        for (int i = 0; i < 60; i++)
        {
            bool major = i % 5 == 0;
            double angle = i * 6 * Math.PI / 180;
            double outer = 92;
            double inner = major ? 80 : 86;

            Ticks.Children.Add(new Line
            {
                X1 = Center + Math.Sin(angle) * inner,
                Y1 = Center - Math.Cos(angle) * inner,
                X2 = Center + Math.Sin(angle) * outer,
                Y2 = Center - Math.Cos(angle) * outer,
                Stroke = major ? MajorTickBrush : MinorTickBrush,
                StrokeThickness = major ? 2 : 1,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            });
        }

        AddHourLabel("12", Center, 29);
        AddHourLabel("3", 171, Center);
        AddHourLabel("6", Center, 171);
        AddHourLabel("9", 29, Center);
    }

    private void AddHourLabel(string text, double x, double y)
    {
        var label = new TextBlock
        {
            Text = text,
            Width = 16,
            TextAlignment = TextAlignment.Center,
            FontSize = 11,
            Foreground = HourLabelBrush,
            IsHitTestVisible = false,
        };

        Canvas.SetLeft(label, x - 8);
        Canvas.SetTop(label, y - 7);
        HourLabels.Children.Add(label);
    }

    private void Update()
    {
        bool local = _timeZone.IsLocal;
        var now = _timeZone.Now;

        // 時計回りに動くよう、12時を 0 度として角度を計算する
        HourRotate.Angle = (now.Hour % 12 + now.Minute / 60.0 + now.Second / 3600.0) * 30;
        MinuteRotate.Angle = (now.Minute + now.Second / 60.0) * 6;
        SecondRotate.Angle = now.Second * 6;
        SecondHand.Visibility = _pos.ClockShowSeconds ? Visibility.Visible : Visibility.Collapsed;

        DateText.Text = now.ToString("yyyy年M月d日 (ddd)", Ja);

        ZoneText.Visibility = local ? Visibility.Collapsed : Visibility.Visible;
        if (!local)
        {
            ZoneText.Text = _timeZone.DisplayText;
            ZoneText.ToolTip = _timeZone.ToolTip;
        }
    }
}
