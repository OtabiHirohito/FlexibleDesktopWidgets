using System.Windows.Media;

namespace DesktopWidgets;

/// <summary>色からフリーズ済みのブラシを作る共通処理。</summary>
internal static class BrushUtil
{
    /// <summary>ARGB から、複数スレッド・複数ウィジェットで共有できるブラシを作る。</summary>
    public static SolidColorBrush Create(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
