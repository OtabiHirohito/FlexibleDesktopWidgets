using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopWidgets;

public partial class NetworkWidget : UserControl
{
    private readonly List<double> _down = new(), _up = new();
    private long _prevRx, _prevTx;
    private DateTime _prevTime;
    private double _totalRx, _totalTx;              // アプリ起動後の累計
    private bool _first = true;

    public NetworkWidget()
    {
        InitializeComponent();
        Tick();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Tick();
        timer.Start();
        Unloaded += (_, _) => timer.Stop(); // 削除時にタイマーを止める
    }

    private void Tick()
    {
        var (rx, tx) = ReadTotals();
        var now = DateTime.UtcNow;
        double down = 0, up = 0;

        if (!_first)
        {
            double dt = Math.Max((now - _prevTime).TotalSeconds, 0.001);
            long dRx = Math.Max(rx - _prevRx, 0), dTx = Math.Max(tx - _prevTx, 0);
            down = dRx / dt;
            up = dTx / dt;
            _totalRx += dRx;
            _totalTx += dTx;
        }
        _first = false;
        _prevRx = rx; _prevTx = tx; _prevTime = now;

        Sparkline.Push(_down, down);
        Sparkline.Push(_up, up);

        DownText.Text = FormatSpeed(down);
        UpText.Text = FormatSpeed(up);
        TotalText.Text = $"起動後の累計  ↓ {FormatBytes(_totalRx)}  ↑ {FormatBytes(_totalTx)}";
        Draw();
    }

    private static (long Rx, long Tx) ReadTotals()
    {
        long rx = 0, tx = 0;
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                if (IsVirtual(ni)) continue; // 仮想アダプタは二重計上になりやすいので除外

                try
                {
                    var st = ni.GetIPv4Statistics();
                    rx += st.BytesReceived;
                    tx += st.BytesSent;
                }
                catch { }
            }
        }
        catch { }
        return (rx, tx);
    }

    private static bool IsVirtual(NetworkInterface ni)
    {
        string s = ni.Description + " " + ni.Name;
        string[] keys = { "Virtual", "vEthernet", "VMware", "VirtualBox", "Hyper-V", "TAP-", "Pseudo", "Loopback" };
        return keys.Any(k => s.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    private void Draw()
    {
        double width = Graph.ActualWidth;
        double height = Graph.ActualHeight;
        if (width <= 0 || height <= 0) return;

        double maxDown = _down.Count == 0 ? 0 : _down.Max();
        double maxUp = _up.Count == 0 ? 0 : _up.Max();
        double max = Math.Max(100 * 1024, Math.Max(maxDown, maxUp)); // 最低でも100KB/sを上限に

        DownLine.Points = Sparkline.ToPoints(_down, max, width, height, clampValues: false);
        UpLine.Points = Sparkline.ToPoints(_up, max, width, height, clampValues: false);
    }

    private void Graph_SizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    private static string FormatSpeed(double bytesPerSec) =>
        bytesPerSec >= 1024 * 1024 ? $"{bytesPerSec / 1024 / 1024:F1} MB/s"
        : bytesPerSec >= 1024 ? $"{bytesPerSec / 1024:F0} KB/s"
        : $"{bytesPerSec:F0} B/s";

    private static string FormatBytes(double b) =>
        b >= 1024.0 * 1024 * 1024 ? $"{b / 1024 / 1024 / 1024:F2} GB"
        : b >= 1024.0 * 1024 ? $"{b / 1024 / 1024:F1} MB"
        : $"{b / 1024:F0} KB";
}
