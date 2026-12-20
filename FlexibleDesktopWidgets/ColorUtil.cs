using System.Windows.Media;

namespace DesktopWidgets;

public static class ColorUtil
{
    /// <summary>ウィジェットの既定の背景色</summary>
    public static readonly Color DefaultBackground = Color.FromRgb(0x1E, 0x1E, 0x2E);

    /// <summary>設定ファイルへ保存する既定の背景色</summary>
    public const string DefaultBackgroundHex = "#1E1E2E";

    /// <summary>"#RRGGBB"・"R,G,B"・名前付き色を Color に変換する。失敗時は fallback。</summary>
    public static Color Parse(string? value, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;

        string text = value.Trim();
        if (TryParseRgb(text, out Color rgb)) return rgb;

        try
        {
            if (!text.StartsWith("#") && (text.Length == 6 || text.Length == 8))
                text = "#" + text;

            if (ColorConverter.ConvertFromString(text) is Color c)
                return c;
        }
        catch { }

        return fallback;
    }

    /// <summary>"255, 128, 0" や "rgb(255, 128, 0)" のような RGB 指定を読み取る。</summary>
    private static bool TryParseRgb(string text, out Color color)
    {
        color = default;

        string values = text;
        if (values.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
        {
            int open = values.IndexOf('(');
            int close = values.LastIndexOf(')');
            if (open < 0 || close <= open) return false;
            values = values[(open + 1)..close];
        }

        string[] parts = values.Split(
            new[] { ',', ' ', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != 3) return false;
        if (!byte.TryParse(parts[0], out byte r)
            || !byte.TryParse(parts[1], out byte g)
            || !byte.TryParse(parts[2], out byte b))
        {
            return false;
        }

        color = Color.FromRgb(r, g, b);
        return true;
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
