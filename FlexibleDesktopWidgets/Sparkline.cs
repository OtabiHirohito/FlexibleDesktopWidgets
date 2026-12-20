using System.Windows;
using System.Windows.Media;

namespace DesktopWidgets;

/// <summary>
/// 履歴を右端が最新の折れ線グラフへ変換する、ディスク・ネットワーク・GPU 共通の処理。
/// </summary>
internal static class Sparkline
{
    /// <summary>グラフに残すサンプル数（秒）</summary>
    public const int Capacity = 60;

    /// <summary>最新値を末尾へ追加し、上限を超えた古い値から捨てる。</summary>
    public static void Push(List<double> values, double value)
    {
        values.Add(value);
        if (values.Count > Capacity) values.RemoveAt(0);
    }

    /// <summary>右端が最新になるよう、履歴を折れ線の座標へ変換する。</summary>
    public static PointCollection ToPoints(
        IReadOnlyList<double> values, double max, double width, double height, bool clampValues)
    {
        var points = new PointCollection();
        if (values.Count == 0) return points;

        double step = width / (Capacity - 1);
        for (int i = 0; i < values.Count; i++)
        {
            double x = width - (values.Count - 1 - i) * step;
            double value = clampValues ? Math.Clamp(values[i], 0, max) : values[i];
            double y = height - 1 - value / max * (height - 2);
            points.Add(new Point(x, y));
        }
        return points;
    }
}
