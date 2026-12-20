using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopWidgets;

public class ShortcutItem
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>画像スライドショーの表示順</summary>
public enum SlideOrder
{
    /// <summary>ファイル名順（エクスプローラーと同じ自然順）</summary>
    Name,

    /// <summary>更新日時の古い順</summary>
    Date,

    /// <summary>毎回ランダム</summary>
    Random,
}

public class WidgetPos
{
    /// <summary>ウィジェットの種類ID（"disk" など）。インスタンスIDが "disk#2" でも種類を判別できるようにする。</summary>
    public string Type { get; set; } = "";

    // 旧バージョンの絶対座標（設定移行用。新バージョンでは X / Y を使用）
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Left { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Top { get; set; }

    /// <summary>ウィジェット群の基準点からの相対位置</summary>
    public double X { get; set; }
    public double Y { get; set; }

    /// <summary>0 のときは既定サイズを使用</summary>
    public double Width { get; set; }
    public double Height { get; set; }

    /// <summary>このウィジェットを表示するか</summary>
    public bool Visible { get; set; } = true;

    /// <summary>背景色 (#RRGGBB または R,G,B)</summary>
    public string Background { get; set; } = ColorUtil.DefaultBackgroundHex;

    /// <summary>背景の不透明度 0.0 - 1.0</summary>
    public double BackgroundOpacity { get; set; } = 0.8;

    public bool Topmost { get; set; }

    // 画像ウィジェット用
    public string? ImagePath { get; set; }
    public int SizeIndex { get; set; } = 1;

    /// <summary>スライドショーするフォルダー。指定すると画像ウィジェットはスライドショーになる</summary>
    public string? FolderPath { get; set; }

    /// <summary>スライドショーのプレイリスト(JSON)。指定するとフォルダー設定より優先される</summary>
    public string? PlaylistPath { get; set; }

    /// <summary>右クリックメニューで追加したURL（一覧の後ろに続けて表示する）</summary>
    public List<string> Urls { get; set; } = new();

    /// <summary>スライドの切り替え間隔（秒）</summary>
    public int SlideSeconds { get; set; } = 10;

    /// <summary>スライドの表示順</summary>
    public SlideOrder SlideOrder { get; set; } = SlideOrder.Name;

    // ショートカットウィジェット用
    public List<ShortcutItem> Shortcuts { get; set; } = new();

    // メモウィジェット用（自由入力のテキスト。アプリを終了しても保持する）
    public string MemoText { get; set; } = "";

    // 天気ウィジェット用（未設定なら AppSettings の地点を使用する）
    public string? WeatherPlace { get; set; }
    public double? WeatherLatitude { get; set; }
    public double? WeatherLongitude { get; set; }

    /// <summary>天気を表示する日数（1 - 7）</summary>
    public int WeatherDays { get; set; } = 1;

    /// <summary>日別予報を横に並べる（false なら縦に並べる）</summary>
    public bool WeatherHorizontal { get; set; }

    // ディスクウィジェット用（"C:" 形式。未設定ならシステムドライブ）
    public string? DiskDrive { get; set; }

    // 時計・アナログ時計ウィジェット用（TimeZoneInfo.Id。未設定ならローカル時刻）
    public string? ClockTimeZoneId { get; set; }

    // 時計・アナログ時計ウィジェット用（秒を表示するか）
    public bool ClockShowSeconds { get; set; } = true;

    // GPU ウィジェット用（複数 GPU のときの表示対象。0 始まり）
    public int GpuIndex { get; set; }

    // アラームウィジェット用（"HH:mm" 形式）
    public string AlarmTime { get; set; } = "07:00";
    public bool AlarmEnabled { get; set; }

    // タイマーウィジェット用（設定した時間・秒）
    public int TimerSeconds { get; set; } = 300;

    // アラーム・タイマー用（通知音のファイルパス。未設定ならシステム音）
    public string? SoundPath { get; set; }

    /// <summary>
    /// 配置・表示・見た目だけを別の設定値で上書きする。
    /// 設定画面で変更できる項目だけを戻し、メモ本文などウィジェット固有の設定には触れない。
    /// </summary>
    public void CopyLayoutFrom(WidgetPos other)
    {
        X = other.X;
        Y = other.Y;
        Width = other.Width;
        Height = other.Height;
        Visible = other.Visible;
        Background = other.Background;
        BackgroundOpacity = other.BackgroundOpacity;
        Topmost = other.Topmost;
    }

    /// <summary>
    /// 別の設定値でこのインスタンスを上書きする。
    /// 設定ウィンドウの「保存せずに閉じる」で、削除したウィジェットを作り直すために使う。
    /// </summary>
    public void CopyFrom(WidgetPos other)
    {
        Type = other.Type;
        Left = other.Left;
        Top = other.Top;
        X = other.X;
        Y = other.Y;
        Width = other.Width;
        Height = other.Height;
        Visible = other.Visible;
        Background = other.Background;
        BackgroundOpacity = other.BackgroundOpacity;
        Topmost = other.Topmost;

        ImagePath = other.ImagePath;
        SizeIndex = other.SizeIndex;
        FolderPath = other.FolderPath;
        PlaylistPath = other.PlaylistPath;
        Urls = new List<string>(other.Urls ?? new List<string>());
        SlideSeconds = other.SlideSeconds;
        SlideOrder = other.SlideOrder;

        Shortcuts = (other.Shortcuts ?? new List<ShortcutItem>())
            .Select(s => new ShortcutItem { Path = s.Path, Name = s.Name })
            .ToList();
        MemoText = other.MemoText;

        WeatherPlace = other.WeatherPlace;
        WeatherLatitude = other.WeatherLatitude;
        WeatherLongitude = other.WeatherLongitude;
        WeatherDays = other.WeatherDays;
        WeatherHorizontal = other.WeatherHorizontal;

        DiskDrive = other.DiskDrive;
        ClockTimeZoneId = other.ClockTimeZoneId;
        ClockShowSeconds = other.ClockShowSeconds;
        GpuIndex = other.GpuIndex;
        AlarmTime = other.AlarmTime;
        AlarmEnabled = other.AlarmEnabled;
        TimerSeconds = other.TimerSeconds;
        SoundPath = other.SoundPath;
    }
}

public class AppSettings
{
    public string City { get; set; } = "Tokyo";
    public double Latitude { get; set; } = 35.6762;
    public double Longitude { get; set; } = 139.6503;
    public Dictionary<string, WidgetPos> Widgets { get; set; } = new();

    /// <summary>ウィジェット群の基準点（左上）</summary>
    public double GroupLeft { get; set; }
    public double GroupTop { get; set; }
    public bool HasGroupPosition { get; set; }

    /// <summary>レイアウト形式のバージョン（設定移行用）</summary>
    public int LayoutVersion { get; set; }

    /// <summary>後から追加したウィジェットを自動配置したか（設定移行用）</summary>
    public int SeededWidgets { get; set; }

    /// <summary>接続しているモニタの枚数・向きに合わせてレイアウトを自動で切り替える</summary>
    public bool AutoLayoutByMonitor { get; set; }

    /// <summary>前回この設定を保存したときのモニタ枚数（起動時に枚数の変化を判定する）</summary>
    public int LastMonitorCount { get; set; }

    /// <summary>
    /// 前回この設定を保存したときのモニタの向き。
    /// 旧バージョンの設定ファイルでは未設定（null）になる。
    /// </summary>
    public MonitorOrientation? LastMonitorOrientation { get; set; }

    /// <summary>
    /// モニタの枚数と向きごとに登録したレイアウトファイルのパス。
    /// キーは "枚数:向き"（例: "2:Left"、"3:Any"）。向きが Any のものは
    /// 同じ枚数に向き指定の登録が無いときの予備として使う。
    /// </summary>
    public Dictionary<string, string> MonitorLayoutFiles { get; set; } = new();

    /// <summary>
    /// 旧形式（設定ファイル内に直接保存していたレイアウト）。
    /// 読み込み時にレイアウトファイルへ移行するためだけに残している。
    /// </summary>
    [JsonPropertyName("MonitorLayouts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<int, LayoutFile>? LegacyMonitorLayouts { get; set; }

    public WidgetPos Get(string id)
    {
        if (!Widgets.TryGetValue(id, out var p)) Widgets[id] = p = new WidgetPos();
        return p;
    }
}

public static class SettingsStore
{
    /// <summary>設定ファイルなどを置くフォルダー</summary>
    public static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopWidgets");

    private static readonly string PathName = Path.Combine(DataFolder, "settings.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>設定の完全な複製を作る（設定ウィンドウを開いた時点の状態を保存しておくため）</summary>
    public static AppSettings Clone(AppSettings s) =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s, Options)) ?? new();

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(PathName))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(PathName)) ?? new();
                settings.Widgets ??= new();
                settings.MonitorLayoutFiles ??= new();
                NormalizeMonitorLayoutKeys(settings);
                MigrateMonitorLayouts(settings);
                return settings;
            }
        }
        catch { }
        return new();
    }

    /// <summary>
    /// 旧形式（枚数だけのキー "2" など）の登録を "2:Any" の形へ揃える。
    /// </summary>
    private static void NormalizeMonitorLayoutKeys(AppSettings settings)
    {
        if (settings.MonitorLayoutFiles.Count == 0) return;

        var normalized = new Dictionary<string, string>();
        foreach (var (key, path) in settings.MonitorLayoutFiles)
        {
            if (!MonitorLayoutKey.TryParse(key, out int count, out var orientation)) continue;
            normalized.TryAdd(MonitorLayoutKey.Make(count, orientation), path);
        }
        settings.MonitorLayoutFiles = normalized;
    }

    /// <summary>
    /// 旧形式で設定内に保存されていたモニタ別レイアウトを、
    /// 枚数ごと（向き問わない）のレイアウトファイルとして書き出して登録し直す。
    /// </summary>
    private static void MigrateMonitorLayouts(AppSettings settings)
    {
        if (settings.LegacyMonitorLayouts is { Count: > 0 } legacy)
        {
            foreach (var (count, layout) in legacy)
            {
                if (count < 1) continue;

                string key = MonitorLayoutKey.Make(count, MonitorOrientation.Any);
                if (settings.MonitorLayoutFiles.ContainsKey(key)) continue;

                layout.Widgets ??= new();
                string path = Path.Combine(DataFolder, "layouts", $"monitor-{count}.json");
                try
                {
                    LayoutStore.Save(path, layout);
                    settings.MonitorLayoutFiles[key] = path;
                }
                catch { }
            }
        }

        // 移行済みの旧データは次回の保存で消える
        settings.LegacyMonitorLayouts = null;
    }

    public static void Save(AppSettings s)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PathName)!);
            File.WriteAllText(PathName, JsonSerializer.Serialize(s, Options));
        }
        catch { }
    }
}
