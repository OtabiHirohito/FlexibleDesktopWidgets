using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopWidgets;

public partial class CalendarWidget : UserControl, IWidgetMenuProvider
{
    private static readonly string[] Week = { "日", "月", "火", "水", "木", "金", "土" };
    private static readonly Brush SunBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x7B, 0x7B));
    private static readonly Brush SatBrush = new SolidColorBrush(Color.FromRgb(0x7B, 0xB5, 0xFF));
    private static readonly Brush TodayBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xC8));
    private static readonly Brush OutOfMonthBrush = new SolidColorBrush(Color.FromRgb(0x78, 0x78, 0x88));

    private DateTime _view;   // 表示中の月の1日
    private DateTime _today = DateTime.Today;

    public CalendarWidget()
    {
        InitializeComponent();
        _view = new DateTime(_today.Year, _today.Month, 1);

        for (int i = 0; i < 7; i++)
        {
            WeekHeader.Children.Add(new TextBlock
            {
                Text = Week[i],
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4),
                Foreground = i == 0 ? SunBrush : i == 6 ? SatBrush : MutedBrush,
            });
        }

        Render();

        // 日付が変わったら今日の強調を更新
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += (_, _) =>
        {
            bool dateChanged = _today != DateTime.Today;
            if (dateChanged) _today = DateTime.Today;

            // 祝日ファイルを編集して保存した場合も、ここで自動的に反映する
            if (dateChanged || JapaneseHolidays.ReloadIfChanged()) Render();
        };
        timer.Start();
        Unloaded += (_, _) => timer.Stop(); // 削除時にタイマーを止める
    }

    public IEnumerable<Control> GetMenuItems()
    {
        var open = new MenuItem { Header = "祝日ファイルを開く…" };
        open.Click += (_, _) => JapaneseHolidays.OpenFile();

        var reload = new MenuItem { Header = "祝日を再読み込み" };
        reload.Click += (_, _) =>
        {
            JapaneseHolidays.Reload();
            Render();
        };

        return new Control[] { open, reload };
    }

    private void Render()
    {
        TitleButton.Content = $"{_view.Year}年{_view.Month}月";
        DayGrid.Children.Clear();

        var holidayLines = new List<string>();
        var start = _view.AddDays(-(int)_view.DayOfWeek); // 日曜始まり
        for (int i = 0; i < 42; i++)
        {
            var d = start.AddDays(i);
            var tb = new TextBlock
            {
                Text = d.Day.ToString(),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var cell = new Border
            {
                Width = 28, Height = 28,
                CornerRadius = new CornerRadius(14),
                Child = tb,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

            if (d.DayOfWeek == DayOfWeek.Sunday) tb.Foreground = SunBrush;
            else if (d.DayOfWeek == DayOfWeek.Saturday) tb.Foreground = SatBrush;

            var holiday = JapaneseHolidays.GetName(d);
            if (holiday != null)
            {
                tb.Foreground = SunBrush;

                // 名前が空白だけの日は、日付を赤くするだけで詳細は出さない
                if (holiday.Length > 0)
                {
                    cell.ToolTip = holiday;
                    if (d.Month == _view.Month) holidayLines.Add($"{d.Day}日 {holiday}");
                }
            }

            // 前月・翌月の日付は透明にせず、不透明の暗い色で表示する
            if (d.Month != _view.Month) tb.Foreground = OutOfMonthBrush;

            if (d.Date == _today)
            {
                cell.Background = TodayBrush;
                tb.Foreground = Brushes.White;
                tb.FontWeight = FontWeights.Bold;
            }
            DayGrid.Children.Add(cell);
        }

        HolidayList.Text = string.Join(" ・ ", holidayLines);
        HolidayList.Visibility = holidayLines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Prev_Click(object sender, RoutedEventArgs e) { _view = _view.AddMonths(-1); Render(); }
    private void Next_Click(object sender, RoutedEventArgs e) { _view = _view.AddMonths(1); Render(); }
    private void Today_Click(object sender, RoutedEventArgs e)
    {
        _view = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        Render();
    }
}
