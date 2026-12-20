using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopWidgets;

public partial class WeatherWidget : UserControl, IWidgetMenuProvider, IWidgetAutoWidth
{
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xC8));
    private static readonly CultureInfo Ja = CultureInfo.GetCultureInfo("ja-JP");

    // 日別予報を横に並べるときの1日分の幅と間隔（中身の幅。カードの余白は含まない）
    private const double DayColumnWidth = 76;
    private const double DayColumnGap = 6;

    // 横並びのとき、現在の天気欄と予報欄の間に空ける幅
    private const double CurrentGap = 16;

    // 読み込み中でも現在の天気欄が潰れないようにする最小幅
    private const double MinCurrentWidth = 190;

    // 縦並びのとき、現在の天気欄と予報欄の間に空ける高さ
    private const double ForecastTopMargin = 6;

    // 通常の更新間隔
    private static readonly TimeSpan NormalInterval = TimeSpan.FromMinutes(15);

    // 取得に失敗したときの再試行間隔（だんだん間を空ける）
    private static readonly TimeSpan[] RetryIntervals =
    {
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
    };

    private readonly string _id;
    private readonly WidgetPos _pos;
    private readonly DispatcherTimer _refreshTimer = new() { Interval = NormalInterval };
    private readonly List<MenuItem> _dayMenuItems = new();
    private MenuItem? _directionMenuItem;
    private WeatherForecast? _forecast;
    private bool _refreshing;
    private bool _refreshPending;
    private int _failureCount;

    public WeatherWidget(string id)
    {
        InitializeComponent();
        _id = id;
        _pos = App.Settings.Get(id);
        MigrateLegacyLocation();

        ApplyOrientation();
        UpdateCity();
        DescText.Text = "読み込み中…";
        Loaded += async (_, _) => await RefreshAsync();

        _refreshTimer.Tick += async (_, _) => await RefreshAsync();
        _refreshTimer.Start();
        Unloaded += (_, _) => _refreshTimer.Stop(); // 削除時にタイマーを止める
    }

    #region 設定

    /// <summary>日数（1 - 7）</summary>
    private int Days => Math.Clamp(_pos.WeatherDays, 1, 7);

    /// <summary>日別予報を横に並べるか（縦に並べると日数に応じて縦長になる）</summary>
    private bool Horizontal => _pos.WeatherHorizontal;

    /// <summary>横並びのときに中身が必要とする幅（ウィンドウ側が自動で幅を広げる）</summary>
    public double? PreferredContentWidth
    {
        get
        {
            if (!Horizontal || Days <= 1) return null;

            // 左側へ置く現在の天気欄の幅を実測する（読み込み中でも最低限の幅を確保する）
            CurrentPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double currentWidth = Math.Max(CurrentPanel.DesiredSize.Width, MinCurrentWidth);

            double forecastWidth = Days * DayColumnWidth + (Days - 1) * DayColumnGap;
            return currentWidth + CurrentGap + forecastWidth;
        }
    }

    private double Latitude => _pos.WeatherLatitude ?? App.Settings.Latitude;
    private double Longitude => _pos.WeatherLongitude ?? App.Settings.Longitude;

    private string PlaceName => string.IsNullOrWhiteSpace(_pos.WeatherPlace)
        ? $"{Latitude.ToString("0.##", CultureInfo.InvariantCulture)}, " +
          $"{Longitude.ToString("0.##", CultureInfo.InvariantCulture)}"
        : _pos.WeatherPlace!;

    /// <summary>旧バージョンの共通設定（City / Latitude / Longitude）をウィジェット設定へ引き継ぐ</summary>
    private void MigrateLegacyLocation()
    {
        if (_pos.WeatherLatitude is null || _pos.WeatherLongitude is null)
        {
            _pos.WeatherLatitude = App.Settings.Latitude;
            _pos.WeatherLongitude = App.Settings.Longitude;
            if (string.IsNullOrWhiteSpace(_pos.WeatherPlace)) _pos.WeatherPlace = App.Settings.City;
        }

        if (_pos.WeatherDays is < 1 or > 7) _pos.WeatherDays = 1;
    }

    public IEnumerable<Control> GetMenuItems()
    {
        var location = new MenuItem { Header = "地点・日数・並び方を設定…" };
        location.Click += (_, _) => EditLocation();

        var days = new MenuItem { Header = "表示日数" };
        _dayMenuItems.Clear();
        for (int i = 1; i <= 7; i++)
        {
            // ループ変数を直接キャプチャすると全項目が最終値（8）を参照してしまうためコピーする
            int dayCount = i;
            var item = new MenuItem
            {
                Header = $"{dayCount}日間",
                IsCheckable = true,
                IsChecked = dayCount == Days,
                Tag = dayCount,
            };
            item.Click += (_, _) => SetDays(dayCount);
            _dayMenuItems.Add(item);
            days.Items.Add(item);
        }

        var direction = new MenuItem
        {
            Header = "日別予報を横に並べる",
            IsCheckable = true,
            IsChecked = Horizontal,
        };
        direction.Click += (_, _) => SetHorizontal(direction.IsChecked);
        _directionMenuItem = direction;

        var refresh = new MenuItem { Header = "今すぐ更新" };
        refresh.Click += (_, _) => _ = RefreshAsync();

        return new Control[] { location, days, direction, refresh };
    }

    private void EditLocation()
    {
        var dialog = new WeatherSettingsWindow(PlaceName, Latitude, Longitude, Days, Horizontal)
        {
            Owner = Window.GetWindow(this),
        };

        if (dialog.ShowDialog() != true) return;

        bool directionChanged = _pos.WeatherHorizontal != dialog.Horizontal;

        _pos.WeatherPlace = dialog.PlaceName;
        _pos.WeatherLatitude = dialog.Latitude;
        _pos.WeatherLongitude = dialog.Longitude;
        _pos.WeatherDays = dialog.Days;
        _pos.WeatherHorizontal = dialog.Horizontal;

        // 並び方向が変わったら、中身に合わせた自動サイズへ戻す
        if (directionChanged)
        {
            _pos.Width = 0;
            _pos.Height = 0;
        }

        SettingsStore.Save(App.Settings);

        SyncDayMenu();
        UpdateCity();
        if (_directionMenuItem != null) _directionMenuItem.IsChecked = dialog.Horizontal;
        ApplyOrientation();
        if (directionChanged && _forecast != null) RenderForecast(_forecast);
        else App.Manager?.Find(_id)?.RefreshContent();
        DescText.Text = "読み込み中…";
        _ = RefreshAsync();
    }

    private void SetDays(int days)
    {
        _pos.WeatherDays = Math.Clamp(days, 1, 7);
        SyncDayMenu();
        SettingsStore.Save(App.Settings);

        // 横並びなら幅、縦並びなら高さを先に追従させてから取得する
        App.Manager?.Find(_id)?.RefreshContent();
        _ = RefreshAsync();
    }

    private void SetHorizontal(bool horizontal)
    {
        if (_pos.WeatherHorizontal == horizontal) return;

        _pos.WeatherHorizontal = horizontal;

        // 並び方向が変わったら、中身に合わせた自動サイズへ戻す
        _pos.Width = 0;
        _pos.Height = 0;
        SettingsStore.Save(App.Settings);
        if (_directionMenuItem != null) _directionMenuItem.IsChecked = horizontal;

        ApplyOrientation();
        if (_forecast != null) RenderForecast(_forecast);
        else App.Manager?.Find(_id)?.RefreshContent();
    }

    /// <summary>右クリックメニューのチェック状態を現在の日数に合わせる</summary>
    private void SyncDayMenu()
    {
        int days = Days;
        MenuHelper.CheckOnly(_dayMenuItems, item => item.Tag is int value && value == days);
    }

    #endregion

    #region 表示

    /// <summary>縦並び／横並びを中身の構成へ反映する。</summary>
    private void ApplyOrientation()
    {
        // 1日だけのときは予報欄を表示しないため、横並びでも1列構成にする
        bool horizontal = Horizontal && Days > 1;

        // 縦並び：現在の天気の下に予報を並べる
        // 横並び：現在の天気を左端に置き、その右へ予報を並べる
        ContentPanel.ColumnDefinitions.Clear();
        ContentPanel.RowDefinitions.Clear();

        if (horizontal)
        {
            // 現在の天気欄の幅を確保し、残りの横幅は予報欄がすべて使う
            ContentPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ContentPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ContentPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetColumn(CurrentPanel, 0);
            Grid.SetColumn(ForecastPanel, 1);
            CurrentPanel.MinWidth = MinCurrentWidth;
            CurrentPanel.VerticalAlignment = VerticalAlignment.Center;
            ForecastPanel.Margin = new Thickness(CurrentGap, 0, 0, 0);
            ForecastPanel.VerticalAlignment = VerticalAlignment.Center;
        }
        else
        {
            ContentPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ContentPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ContentPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetColumn(CurrentPanel, 0);
            Grid.SetColumn(ForecastPanel, 0);
            CurrentPanel.MinWidth = 0;
            CurrentPanel.VerticalAlignment = VerticalAlignment.Top;
            ForecastPanel.Margin = new Thickness(0, ForecastTopMargin, 0, 0);
            ForecastPanel.VerticalAlignment = VerticalAlignment.Top;
        }

        Grid.SetRow(CurrentPanel, 0);
        Grid.SetRow(ForecastPanel, horizontal ? 0 : 1);
        ForecastPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    private void UpdateCity() => CityText.Text = $"📍 {PlaceName}";

    private async Task RefreshAsync()
    {
        if (_refreshing)
        {
            // 取得中に地点や日数が変わったら、終わったあとにもう一度取得する
            _refreshPending = true;
            return;
        }

        _refreshing = true;
        bool success = false;
        try
        {
            do
            {
                _refreshPending = false;
                success = await FetchOnceAsync();
            }
            while (_refreshPending);
        }
        finally
        {
            _refreshing = false;
            ScheduleNextRefresh(success);
        }
    }

    /// <summary>天気を1回取得して画面へ反映する。失敗したら false。</summary>
    private async Task<bool> FetchOnceAsync()
    {
        try
        {
            ShowForecast(await WeatherApi.GetForecastAsync(Latitude, Longitude, Days));
            _failureCount = 0;
            return true;
        }
        catch (Exception ex)
        {
            _failureCount++;
            Log.Write(
                "天気を取得できません" +
                $" (地点={PlaceName}" +
                $", 緯度={Latitude.ToString(CultureInfo.InvariantCulture)}" +
                $", 経度={Longitude.ToString(CultureInfo.InvariantCulture)}" +
                $", 日数={Days})",
                ex);

            DescText.Text = "天気を取得できません";
            return false;
        }
    }

    /// <summary>
    /// 次に取得する時刻を決める。成功したら通常の15分間隔、
    /// 失敗したら 30秒 → 1分 → 5分 と間隔を空けて再試行する。
    /// </summary>
    private void ScheduleNextRefresh(bool success)
    {
        TimeSpan interval = success
            ? NormalInterval
            : RetryIntervals[Math.Clamp(_failureCount, 1, RetryIntervals.Length) - 1];

        _refreshTimer.Stop();
        _refreshTimer.Interval = interval;
        _refreshTimer.Start();
    }

    /// <summary>取得した天気を画面へ反映する。</summary>
    private void ShowForecast(WeatherForecast forecast)
    {
        var (icon, desc) = WeatherCodes.Describe(forecast.Code);

        IconText.Text = icon;
        DescText.Text = desc;
        TempText.Text = $"{forecast.Temperature:F0}°C";
        DetailText.Text = BuildDetailText(forecast);

        RenderForecast(forecast);
        UpdateCity();
    }

    /// <summary>現在の天気欄へ出す補足（1日だけのときは最高・最低気温も含める）。</summary>
    private static string BuildDetailText(WeatherForecast forecast)
    {
        if (forecast.Days.Count > 1)
            return $"湿度 {forecast.Humidity}% ・ 風 {forecast.WindSpeed:F0} m/s";

        var today = forecast.Days.FirstOrDefault();
        return today == null
            ? $"湿度 {forecast.Humidity}%"
            : $"最高 {today.Max:F0}° / 最低 {today.Min:F0}° ・ 湿度 {forecast.Humidity}%";
    }

    /// <summary>日別予報の一覧を組み立てる（1日だけのときは現在の天気欄にまとめるので非表示）</summary>
    private void RenderForecast(WeatherForecast forecast)
    {
        _forecast = forecast;
        ApplyOrientation();
        ForecastPanel.Children.Clear();
        ForecastPanel.ColumnDefinitions.Clear();
        ForecastPanel.RowDefinitions.Clear();
        ForecastPanel.Visibility = forecast.Days.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        if (forecast.Days.Count > 1)
        {
            if (Horizontal)
            {
                // 各日の列を Star 幅にして、ウィンドウを横に広げた分を均等に配分する。
                // 列の間隔は固定幅のダミー列で空ける。
                for (int i = 0; i < forecast.Days.Count; i++)
                {
                    if (i > 0)
                        ForecastPanel.ColumnDefinitions.Add(
                            new ColumnDefinition { Width = new GridLength(DayColumnGap) });

                    int column = ForecastPanel.ColumnDefinitions.Count;
                    ForecastPanel.ColumnDefinitions.Add(
                        new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var dayColumn = CreateDayColumn(forecast.Days[i]);
                    Grid.SetColumn(dayColumn, column);
                    ForecastPanel.Children.Add(dayColumn);
                }
            }
            else
            {
                for (int i = 0; i < forecast.Days.Count; i++)
                {
                    ForecastPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var dayRow = CreateDayRow(forecast.Days[i]);
                    Grid.SetRow(dayRow, i);
                    ForecastPanel.Children.Add(dayRow);
                }
            }
        }

        // 行数・列数が変わったので、ウィンドウ側に中身のサイズを測り直してもらう
        App.Manager?.Find(_id)?.RefreshContent();
    }

    /// <summary>横並びの1日分（日付・アイコン・降水確率・気温を縦に積む）</summary>
    private UIElement CreateDayColumn(DailyForecast day)
    {
        var panel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        panel.Children.Add(CreateColumnLine(FormatDay(day.Date), 11));
        panel.Children.Add(CreateColumnLine(WeatherCodes.Describe(day.Code).Icon, 18, top: 3));
        panel.Children.Add(CreateColumnLine(
            day.PrecipitationChance > 0 ? $"💧 {day.PrecipitationChance}%" : " ",
            11, MutedBrush, 2));
        panel.Children.Add(CreateColumnLine($"{day.Max:F0}° / {day.Min:F0}°", 11, top: 2));

        return panel;
    }

    private static TextBlock CreateColumnLine(
        string text, double fontSize, Brush? foreground = null, double top = 0)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, top, 0, 0),
        };
        if (foreground != null) block.Foreground = foreground;
        return block;
    }

    private UIElement CreateDayRow(DailyForecast day)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });

        var dayText = new TextBlock
        {
            Text = FormatDay(day.Date),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var icon = new TextBlock
        {
            Text = WeatherCodes.Describe(day.Code).Icon,
            FontSize = 16,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var rain = new TextBlock
        {
            Text = day.PrecipitationChance > 0 ? $"💧 {day.PrecipitationChance}%" : "",
            FontSize = 11,
            Foreground = MutedBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var temp = new TextBlock
        {
            Text = $"{day.Max:F0}° / {day.Min:F0}°",
            FontSize = 11,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };

        Grid.SetColumn(icon, 1);
        Grid.SetColumn(rain, 2);
        Grid.SetColumn(temp, 3);

        grid.Children.Add(dayText);
        grid.Children.Add(icon);
        grid.Children.Add(rain);
        grid.Children.Add(temp);
        return grid;
    }

    private static string FormatDay(DateTime date) => date.ToString("M/d (ddd)", Ja);

    #endregion
}
