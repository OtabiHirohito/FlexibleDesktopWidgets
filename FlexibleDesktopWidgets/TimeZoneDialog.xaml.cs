using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>時計・アナログ時計ウィジェットで表示するタイムゾーンを選ぶダイアログ</summary>
public partial class TimeZoneDialog : Window
{
    /// <summary>一覧1行分。Id が空文字ならローカル時刻。</summary>
    private sealed class ZoneEntry
    {
        public string Id { get; init; } = TimeZones.LocalId;
        public string Name { get; init; } = "";
        public string Time { get; init; } = "";
        public string Tooltip { get; init; } = "";
    }

    private bool _rebuilding;
    private ZoneEntry? _pendingScroll;

    /// <summary>選択されたタイムゾーンID（空文字はローカル）</summary>
    public string SelectedId { get; private set; }

    public TimeZoneDialog(string? currentId)
    {
        InitializeComponent();

        SelectedId = string.IsNullOrWhiteSpace(currentId) ? TimeZones.LocalId : currentId!;
        Rebuild();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => UpdatePreview();
        timer.Start();
        Closed += (_, _) => timer.Stop();

        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += (_, _) =>
        {
            SearchBox.Focus();

            // 表示前はコンテナが未生成でスクロール位置がずれるため、表示後にもう一度合わせる
            if (_pendingScroll is { } target)
            {
                _pendingScroll = null;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                    new Action(() => ZoneList.ScrollIntoView(target)));
            }
        };
    }

    /// <summary>選択されたIDを返す。キャンセル時は null。</summary>
    public static string? Show(Window? owner, string? currentId)
    {
        var dialog = new TimeZoneDialog(currentId) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.SelectedId : null;
    }

    #region 一覧

    private void Rebuild()
    {
        _rebuilding = true;

        string query = SearchBox.Text.Trim();
        var entries = new List<ZoneEntry>();

        foreach (var zone in TimeZones.All)
        {
            bool local = TimeZones.IsLocal(zone);
            string id = local ? TimeZones.LocalId : zone.Id;
            string city = TimeZones.CityName(zone);
            string display = TimeZones.DisplayName(zone);
            string name = local
                ? $"ローカル（この PC: {TimeZones.ShortName(zone)}）"
                : city.Length > 0 ? $"{city}  —  {display}" : display;

            if (query.Length > 0 && !Matches(zone, id, name, query)) continue;

            entries.Add(new ZoneEntry
            {
                Id = id,
                Name = name,
                Time = TimeZones.Now(zone).ToString("HH:mm"),
                Tooltip = local ? $"ローカル（{zone.Id}）" : $"{display}  /  {zone.Id}",
            });
        }

        ZoneList.ItemsSource = entries;

        ZoneEntry? target = entries.FirstOrDefault(e => e.Id == SelectedId) ?? entries.FirstOrDefault();
        if (target != null)
        {
            ZoneList.SelectedItem = target;
            SelectedId = target.Id;

            if (ZoneList.IsLoaded)
                ZoneList.ScrollIntoView(target);
            else
                _pendingScroll = target;
        }

        CountText.Text = query.Length > 0
            ? $"「{query}」の検索結果: {entries.Count} 件"
            : $"{entries.Count} 件のタイムゾーン（都市名・地域名で検索できます）";

        _rebuilding = false;
        UpdatePreview();
    }

    private static bool Matches(TimeZoneInfo zone, string id, string displayName, string query)
    {
        return displayName.Contains(query, StringComparison.CurrentCultureIgnoreCase)
               || TimeZones.SearchTerms(zone).Contains(query, StringComparison.CurrentCultureIgnoreCase)
               || zone.StandardName.Contains(query, StringComparison.OrdinalIgnoreCase)
               || zone.DaylightName.Contains(query, StringComparison.OrdinalIgnoreCase)
               || id.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ZoneList == null) return; // InitializeComponent 前
        Rebuild();
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Down) return;

        // ↓ で一覧へ移動して選べるようにする
        ZoneList.Focus();
        if (ZoneList.SelectedIndex < 0 && ZoneList.Items.Count > 0)
            ZoneList.SelectedIndex = 0;
        e.Handled = true;
    }

    private void ZoneList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_rebuilding) return;

        if (ZoneList.SelectedItem is ZoneEntry entry)
            SelectedId = entry.Id;

        UpdatePreview();
    }

    private void ZoneList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ZoneList.SelectedItem is ZoneEntry) Confirm();
    }

    private void UpdatePreview()
    {
        if (PreviewText == null) return;

        if (ZoneList.Items.Count == 0)
        {
            PreviewText.Text = "該当するタイムゾーンがありません";
            return;
        }

        var zone = TimeZones.Resolve(SelectedId);
        string label = string.IsNullOrEmpty(SelectedId) ? "ローカル" : TimeZones.DisplayName(zone);
        PreviewText.Text = $"{label} の現在時刻: {TimeZones.Now(zone):yyyy/MM/dd HH:mm:ss}";
    }

    #endregion

    #region ボタン・キー操作

    private void Ok_Click(object sender, RoutedEventArgs e) => Confirm();

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Confirm()
    {
        if (ZoneList.SelectedItem is not ZoneEntry entry) return; // 検索結果が空のとき

        SelectedId = entry.Id;
        DialogResult = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            Confirm();
            e.Handled = true;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        WindowChrome.Drag(this, e);

    #endregion
}
