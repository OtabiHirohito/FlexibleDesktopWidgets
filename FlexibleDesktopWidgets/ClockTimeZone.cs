using System.Windows;
using System.Windows.Controls;

namespace DesktopWidgets;

/// <summary>
/// 時計・アナログ時計ウィジェットで共通のタイムゾーン設定。
/// 設定値の読み込み、表示名の組み立て、右クリックメニューをまとめて扱う。
/// </summary>
internal sealed class ClockTimeZone
{
    private readonly WidgetPos _pos;
    private string? _cachedId;
    private TimeZoneInfo _cachedZone = TimeZoneInfo.Local;

    public ClockTimeZone(WidgetPos pos) => _pos = pos;

    /// <summary>ローカル時刻を表示するか</summary>
    public bool IsLocal => string.IsNullOrWhiteSpace(_pos.ClockTimeZoneId);

    /// <summary>設定で指定されたタイムゾーン（未設定ならローカル）</summary>
    public TimeZoneInfo Zone
    {
        get
        {
            string? id = _pos.ClockTimeZoneId;
            if (!string.Equals(id, _cachedId, StringComparison.Ordinal))
            {
                _cachedId = id;
                _cachedZone = TimeZones.Resolve(id);
            }
            return _cachedZone;
        }
    }

    /// <summary>表示する現在時刻（ローカルのときは OS のタイムゾーン変更にも追従する）</summary>
    public DateTimeOffset Now => IsLocal ? DateTimeOffset.Now : TimeZones.Now(Zone);

    /// <summary>時計に添える地域名</summary>
    public string Label
    {
        get
        {
            string city = TimeZones.CityName(Zone);
            return city.Length > 0 ? city : TimeZones.ShortName(Zone);
        }
    }

    /// <summary>「🌐 東京 (UTC+9)」のような表示用テキスト</summary>
    public string DisplayText => $"🌐 {Label} ({TimeZones.OffsetText(Zone)})";

    /// <summary>マウスオーバー時に出す正式名称とID</summary>
    public string ToolTip => $"{TimeZones.DisplayName(Zone)}  /  {Zone.Id}";

    /// <summary>
    /// 「タイムゾーン…」メニューを作る。
    /// 選択が変わったら保存し、<paramref name="changed"/> で表示を更新する。
    /// </summary>
    public MenuItem CreateMenu(UserControl owner, Action changed)
    {
        var item = new MenuItem { Header = "タイムゾーン…" };
        item.Click += (_, _) => Choose(owner, changed);
        return item;
    }

    private void Choose(UserControl owner, Action changed)
    {
        string? selected = TimeZoneDialog.Show(Window.GetWindow(owner), _pos.ClockTimeZoneId);
        if (selected == null) return; // キャンセル

        string? id = string.IsNullOrEmpty(selected) ? null : selected;
        if (string.Equals(id, _pos.ClockTimeZoneId, StringComparison.Ordinal)) return;

        _pos.ClockTimeZoneId = id;
        SettingsStore.Save(App.Settings);

        changed();
        (Window.GetWindow(owner) as WidgetWindow)?.RefreshContent();
    }
}
