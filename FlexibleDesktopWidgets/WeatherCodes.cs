namespace DesktopWidgets;

/// <summary>WMO weather code をアイコンと日本語の説明へ変換する。</summary>
internal static class WeatherCodes
{
    public static (string Icon, string Text) Describe(int code) => code switch
    {
        0 => ("☀️", "快晴"),
        1 => ("🌤️", "晴れ"),
        2 => ("⛅", "くもり時々晴れ"),
        3 => ("☁️", "くもり"),
        45 or 48 => ("🌫️", "霧"),
        >= 51 and <= 57 => ("🌦️", "霧雨"),
        >= 61 and <= 67 => ("🌧️", "雨"),
        >= 71 and <= 77 => ("❄️", "雪"),
        >= 80 and <= 82 => ("🌦️", "にわか雨"),
        85 or 86 => ("🌨️", "にわか雪"),
        >= 95 => ("⛈️", "雷雨"),
        _ => ("❓", "不明"),
    };
}
