using System.Globalization;

namespace DesktopWidgets;

/// <summary>時計・アナログ時計ウィジェットのタイムゾーン選択で使う共通処理</summary>
public static class TimeZones
{
    /// <summary>この PC のローカル時刻を表すID（設定では空文字）</summary>
    public const string LocalId = "";

    /// <summary>
    /// タイムゾーンID → 代表都市と検索用の別名。
    /// OS の表示名が英語・日本語のどちらでも、都市名で探せるようにする。
    /// </summary>
    private static readonly Dictionary<string, string[]> CityAliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Dateline Standard Time"] = new[] { "国際日付変更線", "International Date Line" },
            ["Aleutian Standard Time"] = new[] { "アリューシャン", "Aleutian" },
            ["Hawaiian Standard Time"] = new[] { "ホノルル", "Honolulu", "ハワイ", "Hawaii" },
            ["Marquesas Standard Time"] = new[] { "マルキーズ", "Marquesas" },
            ["Alaskan Standard Time"] = new[] { "アンカレジ", "Anchorage", "アラスカ", "Alaska" },
            ["Pacific Standard Time"] = new[]
            {
                "ロサンゼルス", "Los Angeles", "LA", "サンフランシスコ", "San Francisco",
                "シアトル", "Seattle", "ラスベガス", "Las Vegas", "バンクーバー", "Vancouver",
            },
            ["US Mountain Standard Time"] = new[] { "フェニックス", "Phoenix", "アリゾナ", "Arizona" },
            ["Mountain Standard Time"] = new[]
            {
                "デンバー", "Denver", "ソルトレイクシティ", "Salt Lake City",
            },
            ["Central Standard Time"] = new[]
            {
                "シカゴ", "Chicago", "ダラス", "Dallas", "ヒューストン", "Houston",
            },
            ["Central Standard Time (Mexico)"] = new[]
            {
                "メキシコシティ", "Mexico City", "グアダラハラ", "Guadalajara",
            },
            ["Eastern Standard Time"] = new[]
            {
                "ニューヨーク", "New York", "NYC", "ワシントン", "Washington",
                "トロント", "Toronto", "マイアミ", "Miami", "ボストン", "Boston",
            },
            ["Atlantic Standard Time"] = new[] { "ハリファックス", "Halifax", "バミューダ", "Bermuda" },
            ["Newfoundland Standard Time"] = new[]
            {
                "ニューファンドランド", "Newfoundland", "セントジョンズ", "St. John's",
            },
            ["SA Pacific Standard Time"] = new[] { "ボゴタ", "Bogota", "リマ", "Lima", "キト", "Quito" },
            ["SA Western Standard Time"] = new[] { "ラパス", "La Paz", "サンフアン", "San Juan" },
            ["Venezuela Standard Time"] = new[] { "カラカス", "Caracas", "ベネズエラ", "Venezuela" },
            ["E. South America Standard Time"] = new[]
            {
                "サンパウロ", "Sao Paulo", "ブラジリア", "Brasilia", "ブラジル", "Brazil",
            },
            ["Argentina Standard Time"] = new[]
            {
                "ブエノスアイレス", "Buenos Aires", "アルゼンチン", "Argentina",
            },
            ["Pacific SA Standard Time"] = new[] { "サンティアゴ", "Santiago", "チリ", "Chile" },
            ["Montevideo Standard Time"] = new[] { "モンテビデオ", "Montevideo" },
            ["Paraguay Standard Time"] = new[] { "アスンシオン", "Asuncion" },
            ["Azores Standard Time"] = new[] { "アゾレス", "Azores" },
            ["Cape Verde Standard Time"] = new[] { "カーボベルデ", "Cape Verde" },
            ["Morocco Standard Time"] = new[] { "カサブランカ", "Casablanca", "モロッコ", "Morocco" },
            ["GMT Standard Time"] = new[]
            {
                "ロンドン", "London", "イギリス", "UK", "ダブリン", "Dublin", "リスボン", "Lisbon",
            },
            ["Greenwich Standard Time"] = new[]
            {
                "レイキャビク", "Reykjavik", "アイスランド", "Iceland",
            },
            ["W. Europe Standard Time"] = new[]
            {
                "ベルリン", "Berlin", "アムステルダム", "Amsterdam", "ローマ", "Rome",
                "ウィーン", "Vienna", "チューリッヒ", "Zurich", "ストックホルム", "Stockholm",
                "ドイツ", "Germany",
            },
            ["Central Europe Standard Time"] = new[]
            {
                "ブダペスト", "Budapest", "プラハ", "Prague", "ベオグラード", "Belgrade",
                "ワルシャワ", "Warsaw",
            },
            ["Romance Standard Time"] = new[]
            {
                "パリ", "Paris", "マドリード", "Madrid", "バルセロナ", "Barcelona",
                "ブリュッセル", "Brussels", "コペンハーゲン", "Copenhagen",
            },
            ["Central European Standard Time"] = new[]
            {
                "ワルシャワ", "Warsaw", "ザグレブ", "Zagreb", "サラエボ", "Sarajevo",
            },
            ["W. Central Africa Standard Time"] = new[]
            {
                "ラゴス", "Lagos", "ナイジェリア", "Nigeria", "キンシャサ", "Kinshasa",
            },
            ["GTB Standard Time"] = new[]
            {
                "アテネ", "Athens", "ブカレスト", "Bucharest", "ソフィア", "Sofia",
            },
            ["Middle East Standard Time"] = new[] { "ベイルート", "Beirut" },
            ["Egypt Standard Time"] = new[] { "カイロ", "Cairo", "エジプト", "Egypt" },
            ["E. Europe Standard Time"] = new[] { "キシナウ", "Chisinau" },
            ["West Bank Standard Time"] = new[] { "ガザ", "Gaza", "ヘブロン", "Hebron" },
            ["South Africa Standard Time"] = new[]
            {
                "ヨハネスブルグ", "Johannesburg", "ケープタウン", "Cape Town",
                "南アフリカ", "South Africa",
            },
            ["FLE Standard Time"] = new[]
            {
                "キエフ", "Kyiv", "ヘルシンキ", "Helsinki", "リガ", "Riga",
                "タリン", "Tallinn", "ビリニュス", "Vilnius",
            },
            ["Israel Standard Time"] = new[]
            {
                "エルサレム", "Jerusalem", "イスラエル", "Israel", "テルアビブ", "Tel Aviv",
            },
            ["Kaliningrad Standard Time"] = new[] { "カリーニングラード", "Kaliningrad" },
            ["Sudan Standard Time"] = new[] { "ハルツーム", "Khartoum" },
            ["Libya Standard Time"] = new[] { "トリポリ", "Tripoli" },
            ["Namibia Standard Time"] = new[] { "ウィントフック", "Windhoek" },
            ["Jordan Standard Time"] = new[] { "アンマン", "Amman" },
            ["Arabic Standard Time"] = new[] { "バグダッド", "Baghdad" },
            ["Syria Standard Time"] = new[] { "ダマスカス", "Damascus" },
            ["Turkey Standard Time"] = new[]
            {
                "イスタンブール", "Istanbul", "トルコ", "Turkey",
            },
            ["Arab Standard Time"] = new[]
            {
                "リヤド", "Riyadh", "クウェート", "Kuwait", "サウジアラビア", "Saudi Arabia",
            },
            ["Belarus Standard Time"] = new[] { "ミンスク", "Minsk" },
            ["Russian Standard Time"] = new[]
            {
                "モスクワ", "Moscow", "サンクトペテルブルク", "St. Petersburg", "ロシア", "Russia",
            },
            ["E. Africa Standard Time"] = new[]
            {
                "ナイロビ", "Nairobi", "ケニア", "Kenya", "アディスアベバ", "Addis Ababa",
            },
            ["Iran Standard Time"] = new[] { "テヘラン", "Tehran", "イラン", "Iran" },
            ["Arabian Standard Time"] = new[]
            {
                "ドバイ", "Dubai", "アブダビ", "Abu Dhabi", "UAE", "アラブ首長国連邦",
            },
            ["Azerbaijan Standard Time"] = new[] { "バクー", "Baku" },
            ["Georgian Standard Time"] = new[] { "トビリシ", "Tbilisi" },
            ["Caucasus Standard Time"] = new[] { "エレバン", "Yerevan" },
            ["Afghanistan Standard Time"] = new[]
            {
                "カブール", "Kabul", "アフガニスタン", "Afghanistan",
            },
            ["West Asia Standard Time"] = new[] { "タシケント", "Tashkent" },
            ["Ekaterinburg Standard Time"] = new[] { "エカテリンブルク", "Ekaterinburg" },
            ["Pakistan Standard Time"] = new[]
            {
                "カラチ", "Karachi", "イスラマバード", "Islamabad", "パキスタン", "Pakistan",
            },
            ["India Standard Time"] = new[]
            {
                "インド", "India", "デリー", "Delhi", "ニューデリー", "New Delhi",
                "ムンバイ", "Mumbai", "チェンナイ", "Chennai", "コルカタ", "Kolkata",
            },
            ["Sri Lanka Standard Time"] = new[] { "コロンボ", "Colombo", "スリランカ", "Sri Lanka" },
            ["Nepal Standard Time"] = new[] { "カトマンズ", "Kathmandu", "ネパール", "Nepal" },
            ["Central Asia Standard Time"] = new[] { "ビシュケク", "Bishkek" },
            ["Bangladesh Standard Time"] = new[]
            {
                "ダッカ", "Dhaka", "バングラデシュ", "Bangladesh",
            },
            ["Omsk Standard Time"] = new[] { "オムスク", "Omsk" },
            ["Myanmar Standard Time"] = new[] { "ヤンゴン", "Yangon", "ミャンマー", "Myanmar" },
            ["SE Asia Standard Time"] = new[]
            {
                "バンコク", "Bangkok", "ジャカルタ", "Jakarta", "ハノイ", "Hanoi",
                "タイ", "Thailand", "ベトナム", "Vietnam",
            },
            ["North Asia Standard Time"] = new[] { "クラスノヤルスク", "Krasnoyarsk" },
            ["N. Central Asia Standard Time"] = new[] { "ノヴォシビルスク", "Novosibirsk" },
            ["China Standard Time"] = new[]
            {
                "北京", "Beijing", "上海", "Shanghai", "香港", "Hong Kong", "中国", "China",
            },
            ["Singapore Standard Time"] = new[]
            {
                "シンガポール", "Singapore", "クアラルンプール", "Kuala Lumpur",
            },
            ["W. Australia Standard Time"] = new[] { "パース", "Perth", "オーストラリア", "Australia" },
            ["Taipei Standard Time"] = new[] { "台北", "Taipei", "台湾", "Taiwan" },
            ["Ulaanbaatar Standard Time"] = new[]
            {
                "ウランバートル", "Ulaanbaatar", "モンゴル", "Mongolia",
            },
            ["Tokyo Standard Time"] = new[]
            {
                "東京", "Tokyo", "日本", "Japan", "大阪", "Osaka", "札幌", "Sapporo",
            },
            ["Korea Standard Time"] = new[]
            {
                "ソウル", "Seoul", "韓国", "Korea", "釜山", "Busan",
            },
            ["North Korea Standard Time"] = new[] { "平壌", "Pyongyang" },
            ["Cen. Australia Standard Time"] = new[] { "アデレード", "Adelaide" },
            ["AUS Central Standard Time"] = new[] { "ダーウィン", "Darwin" },
            ["E. Australia Standard Time"] = new[]
            {
                "ブリスベン", "Brisbane", "ゴールドコースト", "Gold Coast",
            },
            ["AUS Eastern Standard Time"] = new[]
            {
                "シドニー", "Sydney", "メルボルン", "Melbourne", "キャンベラ", "Canberra",
            },
            ["West Pacific Standard Time"] = new[]
            {
                "グアム", "Guam", "ポートモレスビー", "Port Moresby",
            },
            ["Tasmania Standard Time"] = new[] { "ホバート", "Hobart", "タスマニア", "Tasmania" },
            ["Vladivostok Standard Time"] = new[] { "ウラジオストク", "Vladivostok" },
            ["Central Pacific Standard Time"] = new[]
            {
                "ソロモン", "Solomon", "ニューカレドニア", "New Caledonia",
            },
            ["New Zealand Standard Time"] = new[]
            {
                "オークランド", "Auckland", "ウェリントン", "Wellington",
                "ニュージーランド", "New Zealand",
            },
            ["Fiji Standard Time"] = new[] { "フィジー", "Fiji", "スバ", "Suva" },
            ["Tonga Standard Time"] = new[] { "トンガ", "Tonga", "ヌクアロファ", "Nuku'alofa" },
            ["Samoa Standard Time"] = new[] { "サモア", "Samoa", "アピア", "Apia" },
            ["Line Islands Standard Time"] = new[]
            {
                "キリチマティ", "Kiritimati", "ライン諸島", "Line Islands",
            },
        };

    /// <summary>選択候補。先頭はローカル、以降は UTC オフセット順。</summary>
    public static IReadOnlyList<TimeZoneInfo> All { get; } = BuildList();

    private static List<TimeZoneInfo> BuildList()
    {
        var list = new List<TimeZoneInfo> { TimeZoneInfo.Local };

        try
        {
            list.AddRange(TimeZoneInfo.GetSystemTimeZones()
                .Where(z => !string.Equals(z.Id, TimeZoneInfo.Local.Id, StringComparison.OrdinalIgnoreCase))
                .OrderBy(z => z.BaseUtcOffset)
                .ThenBy(z => z.DisplayName, StringComparer.CurrentCulture));
        }
        catch { }

        return list;
    }

    /// <summary>ローカルの候補か（先頭の1件）</summary>
    public static bool IsLocal(TimeZoneInfo zone) =>
        string.Equals(zone.Id, TimeZoneInfo.Local.Id, StringComparison.OrdinalIgnoreCase);

    /// <summary>ID（空ならローカル）からタイムゾーンを取得する。見つからなければローカル。</summary>
    public static TimeZoneInfo Resolve(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return TimeZoneInfo.Local;

        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch { return TimeZoneInfo.Local; }
    }

    /// <summary>一覧に表示する名前（"UTC+09:00" などのオフセット付き）</summary>
    public static string DisplayName(TimeZoneInfo zone) =>
        string.IsNullOrWhiteSpace(zone.DisplayName) ? zone.StandardName : zone.DisplayName;

    /// <summary>代表都市名（別名が無ければ空文字）</summary>
    public static string CityName(TimeZoneInfo zone) =>
        CityAliases.TryGetValue(zone.Id, out var names) && names.Length > 0 ? names[0] : "";

    /// <summary>検索用の別名（都市名・国名など）</summary>
    public static string SearchTerms(TimeZoneInfo zone) =>
        CityAliases.TryGetValue(zone.Id, out var names) ? string.Join(" ", names) : "";

    /// <summary>
    /// 時計に添える短い名前。
    /// "(UTC+09:00) Osaka, Sapporo, Tokyo" → "Osaka, Sapporo, Tokyo"
    /// </summary>
    public static string ShortName(TimeZoneInfo zone)
    {
        string name = DisplayName(zone);

        int close = name.IndexOf(')');
        if (close >= 0 && close + 1 < name.Length)
        {
            string tail = name[(close + 1)..].Trim();
            if (tail.Length > 0) name = tail;
        }

        return name;
    }

    /// <summary>現在の UTC オフセット（夏時間を反映）を "UTC+9" 形式で返す</summary>
    public static string OffsetText(TimeZoneInfo zone)
    {
        TimeSpan offset = zone.GetUtcOffset(DateTimeOffset.Now);
        string sign = offset < TimeSpan.Zero ? "-" : "+";
        offset = offset.Duration();

        int hours = (int)offset.TotalHours;
        return offset.Minutes == 0
            ? $"UTC{sign}{hours}"
            : $"UTC{sign}{hours}:{offset.Minutes:00}";
    }

    /// <summary>指定したタイムゾーンでの現在時刻（夏時間も反映される）</summary>
    public static DateTimeOffset Now(TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(DateTimeOffset.Now, zone);
}
