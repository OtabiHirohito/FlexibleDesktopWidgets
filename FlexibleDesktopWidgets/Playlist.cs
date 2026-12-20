using System.IO;
using System.Text.Json;

namespace DesktopWidgets;

/// <summary>プレイリスト(JSON)の1項目。フォルダー・ファイル・URL のいずれか</summary>
public sealed class PlaylistEntry
{
    public string Location { get; init; } = "";

    /// <summary>フォルダーとして中の画像を展開する</summary>
    public bool IsFolder { get; init; }

    /// <summary>インターネット上の画像</summary>
    public bool IsUrl { get; init; }

    /// <summary>フォルダー内の並び（name / date / random）</summary>
    public string? Sort { get; init; }

    /// <summary>サブフォルダーの中も含める</summary>
    public bool Recursive { get; init; }

    /// <summary>この項目だけ表示時間を変える（秒）</summary>
    public int? Seconds { get; init; }
}

public sealed class PlaylistSettings
{
    /// <summary>切り替え間隔（秒）。未指定ならウィジェットの設定を使う</summary>
    public int? IntervalSeconds { get; set; }

    /// <summary>全体の表示順（listed / name / date / random）。未指定ならウィジェットの設定を使う</summary>
    public string? Order { get; set; }

    public List<PlaylistEntry> Entries { get; } = new();
}

/// <summary>
/// 画像ウィジェットのプレイリスト(JSON)を読み込む。
/// <code>
/// {
///   "intervalSeconds": 10,
///   "order": "listed",
///   "items": [
///     "C:\\Pictures\\Wallpapers",
///     { "path": "D:\\Photos", "sort": "date", "recursive": true },
///     "C:\\Pictures\\one.png",
///     { "url": "https://example.com/photo.jpg", "seconds": 30 }
///   ]
/// }
/// </code>
/// 「//」コメントと末尾カンマを許可している。
/// </summary>
public static class Playlist
{
    private static readonly JsonDocumentOptions ParseOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>「テンプレートを作成」で書き出す雛形</summary>
    public const string Template = """
{
  // 切り替え間隔（秒）。省略するとウィジェットのメニュー設定を使います
  "intervalSeconds": 10,

  // 全体の表示順: "listed"（記載順） / "name"（名前順） / "date"（更新日時順） / "random"（完全ランダム）
  "order": "listed",

  // 表示するフォルダー・ファイル・URL を順番に並べます
  "items": [
    // フォルダー（中の画像を名前順で表示）
    "%USERPROFILE%\\Pictures",

    // サブフォルダーも含めて更新日時順で
    // { "path": "D:\\Photos", "sort": "date", "recursive": true },

    // 1枚だけ指定
    // "C:\\Pictures\\one.png",

    // インターネット上の画像
    // { "url": "https://example.com/photo.jpg" },

    // この項目だけ30秒表示する
    // { "path": "D:\\Slow", "seconds": 30 }
  ]
}
""";

    public static PlaylistSettings Load(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(path), ParseOptions);
        var root = json.RootElement;

        var result = new PlaylistSettings
        {
            IntervalSeconds = ReadInt(root, "intervalSeconds"),
            Order = ReadString(root, "order"),
        };

        foreach (var element in ReadItems(root))
            result.Entries.Add(ParseEntry(element));

        return result;
    }

    private static IEnumerable<JsonElement> ReadItems(JsonElement root)
    {
        if (!TryGet(root, "items", out var items) && !TryGet(root, "sources", out items)) yield break;
        if (items.ValueKind != JsonValueKind.Array) yield break;

        foreach (var element in items.EnumerateArray())
            yield return element;
    }

    private static PlaylistEntry ParseEntry(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String)
            return Classify(element.GetString() ?? "");

        if (element.ValueKind != JsonValueKind.Object)
            return new PlaylistEntry();

        string location = ReadString(element, "path")
                          ?? ReadString(element, "folder")
                          ?? ReadString(element, "url")
                          ?? "";
        if (location.Length == 0) return new PlaylistEntry();
        location = Environment.ExpandEnvironmentVariables(location); // %USERPROFILE% などに対応

        string? type = ReadString(element, "type");
        string? sort = ReadString(element, "sort");
        bool recursive = ReadBool(element, "recursive") ?? false;
        int? seconds = ReadInt(element, "seconds");

        if (IsUrl(location) || string.Equals(type, "url", StringComparison.OrdinalIgnoreCase))
            return new PlaylistEntry { Location = location, IsUrl = true, Seconds = seconds };

        if (string.Equals(type, "folder", StringComparison.OrdinalIgnoreCase) || Directory.Exists(location))
            return new PlaylistEntry
            {
                Location = location,
                IsFolder = true,
                Sort = sort,
                Recursive = recursive,
                Seconds = seconds,
            };

        return new PlaylistEntry { Location = location, Sort = sort, Seconds = seconds };
    }

    private static PlaylistEntry Classify(string location)
    {
        if (location.Length == 0) return new PlaylistEntry();

        location = Environment.ExpandEnvironmentVariables(location); // %USERPROFILE% などに対応
        if (IsUrl(location)) return new PlaylistEntry { Location = location, IsUrl = true };
        if (Directory.Exists(location)) return new PlaylistEntry { Location = location, IsFolder = true };

        // 存在しないフォルダーでも末尾が区切り文字ならフォルダー扱い
        if (location.EndsWith('\\') || location.EndsWith('/'))
            return new PlaylistEntry { Location = location, IsFolder = true };

        return new PlaylistEntry { Location = location };
    }

    private static bool IsUrl(string location) =>
        location.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        location.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string? ReadString(JsonElement element, string name) =>
        TryGet(element, name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? ReadInt(JsonElement element, string name) =>
        TryGet(element, name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out int number)
            ? number
            : null;

    private static bool? ReadBool(JsonElement element, string name) =>
        TryGet(element, name, out var value) &&
        (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)
            ? value.GetBoolean()
            : null;
}
