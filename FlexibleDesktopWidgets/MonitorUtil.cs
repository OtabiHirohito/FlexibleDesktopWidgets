using System.Runtime.InteropServices;

namespace DesktopWidgets;

/// <summary>主モニタに対する、追加モニタの拡張方向</summary>
public enum MonitorOrientation
{
    /// <summary>向きを問わない（予備・既定として使う）</summary>
    Any = 0,

    /// <summary>上に拡張</summary>
    Above,

    /// <summary>下に拡張</summary>
    Below,

    /// <summary>左に拡張</summary>
    Left,

    /// <summary>右に拡張</summary>
    Right,
}

/// <summary>モニタ別レイアウトの登録キー（枚数＋向き）</summary>
internal static class MonitorLayoutKey
{
    /// <summary>キー文字列を作る（例: "2:Left"）</summary>
    public static string Make(int count, MonitorOrientation orientation) => $"{count}:{orientation}";

    /// <summary>キー文字列を枚数と向きへ戻す。旧形式の枚数だけのキー（"2"）は向き問わない扱い。</summary>
    public static bool TryParse(string? key, out int count, out MonitorOrientation orientation)
    {
        count = 0;
        orientation = MonitorOrientation.Any;
        if (string.IsNullOrWhiteSpace(key)) return false;

        string[] parts = key.Split(':', 2);
        if (!int.TryParse(parts[0], out count) || count < 1) return false;

        if (parts.Length == 1) return true;

        if (Enum.TryParse(parts[1], true, out MonitorOrientation parsed)
            && Enum.IsDefined(typeof(MonitorOrientation), parsed))
        {
            orientation = parsed;
            return true;
        }

        return false;
    }
}

/// <summary>接続しているモニタの情報を取得する。</summary>
internal static class MonitorUtil
{
    /// <summary>モニタ別レイアウトで扱う最大枚数</summary>
    public const int MaxCount = 12;

    /// <summary>接続しているモニタの枚数（取得できなければ 1）</summary>
    public static int Count
    {
        get
        {
            try
            {
                int count = NativeMethods.GetSystemMetrics(NativeMethods.SM_CMONITORS);
                return count > 0 ? count : 1;
            }
            catch
            {
                return 1;
            }
        }
    }

    /// <summary>
    /// 主モニタに対する追加モニタの拡張方向。
    /// 1枚だけ・取得できない場合は <see cref="MonitorOrientation.Any"/>。
    /// </summary>
    public static MonitorOrientation Orientation
    {
        get
        {
            try
            {
                return DetectOrientation();
            }
            catch
            {
                return MonitorOrientation.Any;
            }
        }
    }

    private static MonitorOrientation DetectOrientation()
    {
        var monitors = new List<(NativeMethods.RECT Rect, bool Primary)>();

        NativeMethods.MonitorEnumProc callback = (IntPtr hMonitor, IntPtr hdc, ref NativeMethods.RECT lprcMonitor, IntPtr lParam) =>
        {
            var info = new NativeMethods.MONITORINFO
            {
                cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>(),
            };
            if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
            {
                monitors.Add((info.rcMonitor,
                    (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0));
            }
            return true;
        };

        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        GC.KeepAlive(callback);

        return DetectOrientation(monitors);
    }

    /// <summary>
    /// 主モニタとそれ以外のモニタ群の中心位置を比べて拡張方向を判定する。
    /// 追加モニタが複数ある場合は、大きくずれている軸の向きを採用する。
    /// </summary>
    internal static MonitorOrientation DetectOrientation(
        IReadOnlyList<(NativeMethods.RECT Rect, bool Primary)> monitors)
    {
        if (monitors.Count <= 1) return MonitorOrientation.Any;

        int primaryIndex = 0;
        for (int i = 0; i < monitors.Count; i++)
        {
            if (monitors[i].Primary)
            {
                primaryIndex = i;
                break;
            }
        }

        var primary = monitors[primaryIndex].Rect;
        int minLeft = int.MaxValue, minTop = int.MaxValue;
        int maxRight = int.MinValue, maxBottom = int.MinValue;

        for (int i = 0; i < monitors.Count; i++)
        {
            if (i == primaryIndex) continue;
            var r = monitors[i].Rect;
            minLeft = Math.Min(minLeft, r.Left);
            minTop = Math.Min(minTop, r.Top);
            maxRight = Math.Max(maxRight, r.Right);
            maxBottom = Math.Max(maxBottom, r.Bottom);
        }

        double primaryCenterX = (primary.Left + (double)primary.Right) / 2.0;
        double primaryCenterY = (primary.Top + (double)primary.Bottom) / 2.0;
        double othersCenterX = (minLeft + (double)maxRight) / 2.0;
        double othersCenterY = (minTop + (double)maxBottom) / 2.0;

        double dx = othersCenterX - primaryCenterX;
        double dy = othersCenterY - primaryCenterY;

        if (Math.Abs(dx) < 1 && Math.Abs(dy) < 1) return MonitorOrientation.Any;

        if (Math.Abs(dx) >= Math.Abs(dy))
            return dx < 0 ? MonitorOrientation.Left : MonitorOrientation.Right;

        return dy < 0 ? MonitorOrientation.Above : MonitorOrientation.Below;
    }
}
