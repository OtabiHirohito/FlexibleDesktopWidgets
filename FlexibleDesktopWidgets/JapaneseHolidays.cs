using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopWidgets;

/// <summary>
/// カレンダーの祝日。%APPDATA%\DesktopWidgets\holidays.json を読み込む。
/// ファイルが無いときは内蔵の計算式から作成するので、以降は自由に編集できる。
/// </summary>
public static class JapaneseHolidays
{
    private const int FirstYear = 2007;
    private const int LastYear = 2099;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static Dictionary<DateTime, string> _holidays = new();
    private static bool _loaded;
    private static DateTime _fileWriteTime;
    private static DateTime _lastCheck = DateTime.MinValue;

    /// <summary>編集用の祝日ファイル</summary>
    public static string FilePath => Path.Combine(SettingsStore.DataFolder, "holidays.json");

    public static string? GetName(DateTime date)
    {
        EnsureLoaded();
        return _holidays.TryGetValue(date.Date, out var name) ? name : null;
    }

    /// <summary>祝日ファイルを既定のエディターで開く</summary>
    public static void OpenFile()
    {
        EnsureLoaded();

        try
        {
            Process.Start(new ProcessStartInfo(FilePath) { UseShellExecute = true });
        }
        catch
        {
            // .json に関連付けられたアプリが無い場合はメモ帳で開く
            try
            {
                Process.Start(new ProcessStartInfo("notepad.exe", $"\"{FilePath}\"")
                {
                    UseShellExecute = true,
                });
            }
            catch (Exception ex)
            {
                Log.Write("祝日ファイルを開けません", ex);
            }
        }
    }

    /// <summary>編集した内容をすぐに反映する</summary>
    public static void Reload()
    {
        _loaded = false;
        EnsureLoaded(forceCheck: true);
    }

    /// <summary>ファイルが更新されていれば読み直す。読み直したら true。</summary>
    public static bool ReloadIfChanged()
    {
        DateTime before = _fileWriteTime;
        EnsureLoaded(forceCheck: true);
        return _loaded && _fileWriteTime != before;
    }

    private static void EnsureLoaded(bool forceCheck = false)
    {
        var now = DateTime.UtcNow;
        if (!forceCheck && _loaded && (now - _lastCheck).TotalSeconds < 2) return;
        _lastCheck = now;

        DateTime writeTime;
        try
        {
            if (!File.Exists(FilePath)) CreateDefaultFile();
            writeTime = File.GetLastWriteTimeUtc(FilePath);
        }
        catch (Exception ex)
        {
            Log.Write("祝日ファイルを確認できません（内蔵の祝日を使用します）", ex);
            if (!_loaded)
            {
                _holidays = BuildAll();
                _loaded = true;
            }
            return;
        }

        if (_loaded && writeTime == _fileWriteTime) return;

        try
        {
            var file = JsonSerializer.Deserialize<HolidayFile>(
                File.ReadAllText(FilePath), JsonOptions);
            var table = new Dictionary<DateTime, string>();

            foreach (var (key, name) in file?.Holidays ?? new SortedDictionary<string, string>())
            {
                if (!DateTime.TryParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date))
                {
                    Log.Write($"祝日ファイルの日付が不正です: {key}");
                    continue;
                }

                // 名前が空白だけの日は「名前なしの祝日」として扱う（日付は赤くなるが詳細は出さない）
                table[date] = name?.Trim() ?? "";
            }

            _holidays = table;
            _fileWriteTime = writeTime;
            _loaded = true;
        }
        catch (Exception ex)
        {
            // 壊れたファイルは上書きせず、内蔵の祝日で動かす
            Log.Write("祝日ファイルを読み込めません（内蔵の祝日を使用します）", ex);
            if (!_loaded) _holidays = BuildAll();
            _fileWriteTime = writeTime;
            _loaded = true;
        }
    }

    /// <summary>初回起動時に、内蔵の計算式から編集用ファイルを作る</summary>
    private static void CreateDefaultFile()
    {
        Directory.CreateDirectory(SettingsStore.DataFolder);

        var file = new HolidayFile();
        foreach (var (date, name) in BuildAll().OrderBy(kv => kv.Key))
            file.Holidays[date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)] = name;

        File.WriteAllText(FilePath, JsonSerializer.Serialize(file, JsonOptions));
    }

    private static Dictionary<DateTime, string> BuildAll()
    {
        var all = new Dictionary<DateTime, string>();
        for (int y = FirstYear; y <= LastYear; y++)
        {
            foreach (var (date, name) in Build(y))
                all[date] = name;
        }
        return all;
    }

    private sealed class HolidayFile
    {
        [JsonPropertyName("_comment")]
        public string Comment { get; set; } =
            "カレンダーの祝日です。\"yyyy-MM-dd\": \"祝日名\" の形式で自由に追加・変更・削除できます。祝日名を空白だけにすると、日付だけ祝日（赤）になり、詳細は表示されません。";

        [JsonPropertyName("holidays")]
        public SortedDictionary<string, string> Holidays { get; set; } = new();
    }

    /// <summary>日本の祝日（2007〜2099年）。春分・秋分は近似式、振替休日・国民の休日にも対応。</summary>
    private static Dictionary<DateTime, string> Build(int y)
    {
        var h = new Dictionary<DateTime, string>();
        if (y < FirstYear || y > LastYear) return h;

        void Add(int m, int d, string n) => h[new DateTime(y, m, d)] = n;
        DateTime NthMonday(int month, int n)
        {
            var first = new DateTime(y, month, 1);
            int off = ((int)DayOfWeek.Monday - (int)first.DayOfWeek + 7) % 7;
            return first.AddDays(off + 7 * (n - 1));
        }

        int shunbun = (int)(20.8431 + 0.242194 * (y - 1980) - Math.Floor((y - 1980) / 4.0));
        int shubun = (int)(23.2488 + 0.242194 * (y - 1980) - Math.Floor((y - 1980) / 4.0));

        Add(1, 1, "元日");
        h[NthMonday(1, 2)] = "成人の日";
        Add(2, 11, "建国記念の日");
        if (y >= 2020) Add(2, 23, "天皇誕生日");
        Add(3, shunbun, "春分の日");
        Add(4, 29, "昭和の日");
        Add(5, 3, "憲法記念日");
        Add(5, 4, "みどりの日");
        Add(5, 5, "こどもの日");

        // 2020・2021年は東京五輪のため海の日・山の日・スポーツの日が移動
        if (y == 2020) Add(7, 23, "海の日"); else if (y == 2021) Add(7, 22, "海の日"); else h[NthMonday(7, 3)] = "海の日";
        if (y == 2020) Add(8, 10, "山の日"); else if (y == 2021) Add(8, 8, "山の日"); else if (y >= 2016) Add(8, 11, "山の日");
        h[NthMonday(9, 3)] = "敬老の日";
        Add(9, shubun, "秋分の日");
        if (y == 2020) Add(7, 24, "スポーツの日");
        else if (y == 2021) Add(7, 23, "スポーツの日");
        else h[NthMonday(10, 2)] = y >= 2020 ? "スポーツの日" : "体育の日";
        Add(11, 3, "文化の日");
        Add(11, 23, "勤労感謝の日");
        if (y <= 2018) Add(12, 23, "天皇誕生日");

        if (y == 2019)
        {
            Add(5, 1, "休日（即位の日）");
            Add(10, 22, "休日（即位礼正殿の儀）");
        }

        // 国民の休日：前日と翌日が祝日に挟まれた平日
        for (var d = new DateTime(y, 1, 2); d < new DateTime(y, 12, 31); d = d.AddDays(1))
        {
            if (h.ContainsKey(d) || d.DayOfWeek == DayOfWeek.Sunday) continue;
            if (h.ContainsKey(d.AddDays(-1)) && h.ContainsKey(d.AddDays(1))) h[d] = "国民の休日";
        }

        // 振替休日：日曜が祝日なら、次の祝日でない日
        foreach (var sunday in h.Keys.Where(k => k.DayOfWeek == DayOfWeek.Sunday).OrderBy(k => k).ToList())
        {
            var t = sunday.AddDays(1);
            while (h.ContainsKey(t)) t = t.AddDays(1);
            h[t] = "振替休日";
        }

        return h;
    }
}
