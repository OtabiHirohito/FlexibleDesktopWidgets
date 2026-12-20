using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DesktopWidgets;

/// <summary>天気ウィジェットの地点（地点名検索または緯度・経度）と表示日数を設定するダイアログ</summary>
public partial class WeatherSettingsWindow : Window
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // 地点名の示す座標（緯度・経度を手入力で変えたら地点名を座標表示に切り替える）
    private double _placeLatitude;
    private double _placeLongitude;

    public string PlaceName { get; private set; } = "";
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public int Days { get; private set; }

    /// <summary>日別予報を横に並べるか</summary>
    public bool Horizontal { get; private set; }

    public WeatherSettingsWindow(string place, double latitude, double longitude, int days, bool horizontal)
    {
        InitializeComponent();

        PlaceName = place;
        Latitude = latitude;
        Longitude = longitude;
        Days = Math.Clamp(days, 1, 7);
        _placeLatitude = latitude;
        _placeLongitude = longitude;

        SearchBox.Text = place;
        LatBox.Text = latitude.ToString("0.####", Inv);
        LonBox.Text = longitude.ToString("0.####", Inv);
        DaysSlider.Value = Days;
        VerticalRadio.IsChecked = !horizontal;
        HorizontalRadio.IsChecked = horizontal;
        UpdateDaysText();
        UpdateCurrentText();
        UpdateDirectionHint();

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            DialogResult = false;
            e.Handled = true;
        };

        Loaded += (_, _) =>
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        };
    }

    #region 地点検索

    private void Search_Click(object sender, RoutedEventArgs e) => _ = SearchAsync();

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        _ = SearchAsync();
    }

    private async Task SearchAsync()
    {
        string query = SearchBox.Text.Trim();
        if (query.Length == 0) return;

        ResultsPanel.Children.Clear();
        SearchStatus.Text = "検索中…";

        try
        {
            var results = await WeatherApi.SearchAsync(query);
            if (results.Count == 0)
            {
                SearchStatus.Text = "地点が見つかりませんでした。別の名前で検索するか、緯度・経度を直接入力してください。";
                return;
            }

            SearchStatus.Text = "候補を選ぶと緯度・経度が入ります。";
            foreach (var place in results) ResultsPanel.Children.Add(CreateResultButton(place));
        }
        catch (Exception ex)
        {
            Log.Write($"地点検索に失敗: {query}", ex);
            SearchStatus.Text = "検索に失敗しました。ネットワーク接続を確認してください。";
        }
    }

    private Button CreateResultButton(GeoPlace place)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = place.Display, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 },
            Style = (Style)FindResource("FlatButton"),
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ToolTip = $"{place.Latitude.ToString("0.####", Inv)}, {place.Longitude.ToString("0.####", Inv)}",
        };

        button.Click += (_, _) => ApplyPlace(place);
        return button;
    }

    private void ApplyPlace(GeoPlace place)
    {
        PlaceName = place.Display;
        Latitude = place.Latitude;
        Longitude = place.Longitude;
        _placeLatitude = place.Latitude;
        _placeLongitude = place.Longitude;

        LatBox.Text = place.Latitude.ToString("0.####", Inv);
        LonBox.Text = place.Longitude.ToString("0.####", Inv);
        SearchStatus.Text = $"「{place.Display}」を選択しました。";
        ResultsPanel.Children.Clear();
        UpdateCurrentText();
    }

    #endregion

    #region 入力の反映

    private void DaysSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (DaysText != null) UpdateDaysText();
    }

    private void UpdateDaysText() => DaysText.Text = $"{(int)Math.Round(DaysSlider.Value)}日間";

    private void Direction_Changed(object sender, RoutedEventArgs e) => UpdateDirectionHint();

    private void UpdateDirectionHint()
    {
        if (DirectionHint == null) return;

        DirectionHint.Text = HorizontalRadio.IsChecked == true
            ? "日数を増やすと、ウィンドウが横に長くなります。"
            : "日数を増やすと、ウィンドウが縦に長くなります。";
    }

    private void UpdateCurrentText()
    {
        string coords = $"{Latitude.ToString("0.####", Inv)}, {Longitude.ToString("0.####", Inv)}";
        CurrentText.Text = $"選択中の地点: {PlaceName}（{coords}）";
    }

    private bool TryReadCoordinates(out double latitude, out double longitude)
    {
        latitude = longitude = 0;

        if (!double.TryParse(LatBox.Text.Trim(), NumberStyles.Float, Inv, out latitude)) return false;
        if (!double.TryParse(LonBox.Text.Trim(), NumberStyles.Float, Inv, out longitude)) return false;

        return latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;
    }

    #endregion

    #region ボタン

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadCoordinates(out double latitude, out double longitude))
        {
            MessageBox.Show(this,
                "緯度は -90 〜 90、経度は -180 〜 180 の数値で入力してください。",
                "天気の設定", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // 手入力で座標が変わっていたら、地点名は座標表示に切り替える
        if (Math.Abs(latitude - _placeLatitude) > 0.0001 ||
            Math.Abs(longitude - _placeLongitude) > 0.0001)
        {
            PlaceName = $"{latitude.ToString("0.##", Inv)}, {longitude.ToString("0.##", Inv)}";
        }

        Latitude = latitude;
        Longitude = longitude;
        Days = (int)Math.Round(DaysSlider.Value);
        Horizontal = HorizontalRadio.IsChecked == true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        WindowChrome.Drag(this, e);

    #endregion
}
