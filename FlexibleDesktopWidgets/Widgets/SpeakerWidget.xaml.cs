using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>使用するスピーカー（再生デバイス）を一覧から選んで切り替えるウィジェット</summary>
public partial class SpeakerWidget : UserControl
{
    private static readonly Brush SelectedBackground = BrushUtil.Create(0x44, 0x4C, 0x8D, 0xFF);
    private static readonly Brush SelectedTextBrush = BrushUtil.Create(0xFF, 0xFF, 0xFF, 0xFF);
    private static readonly Brush NormalTextBrush = BrushUtil.Create(0xFF, 0xD0, 0xD0, 0xDC);
    private static readonly Brush MutedTextBrush = BrushUtil.Create(0xFF, 0xB8, 0xB8, 0xC8);

    private readonly DispatcherTimer _refreshTimer;
    private string _signature = "";
    private bool _switching;

    public SpeakerWidget(string id)
    {
        InitializeComponent();

        // スピーカーの抜き差しや、ほかのアプリからの既定デバイス変更を反映する
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _refreshTimer.Tick += (_, _) => RefreshDevices();

        Loaded += (_, _) =>
        {
            RefreshDevices(force: true);
            _refreshTimer.Start();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                RefreshDevices();
                _refreshTimer.Start();
            }
            else
            {
                _refreshTimer.Stop();
            }
        };
        Unloaded += (_, _) => _refreshTimer.Stop();
    }

    private void RefreshDevices(bool force = false)
    {
        var devices = AudioDeviceController.GetOutputDevices();
        string? defaultId = AudioDeviceController.GetDefaultOutputDeviceId();

        // 一覧も既定デバイスも変わっていなければ作り直さない（ちらつき防止）
        string signature = (defaultId ?? "") + "\n"
            + string.Join("\n", devices.Select(d => d.Id + "\t" + d.Name));
        if (!force && signature == _signature) return;
        _signature = signature;

        RebuildDeviceList(devices, defaultId);
    }

    private void RebuildDeviceList(IReadOnlyList<AudioOutputDevice> devices, string? defaultId)
    {
        DeviceList.Children.Clear();

        if (devices.Count == 0)
        {
            DeviceList.Children.Add(new TextBlock
            {
                Text = "スピーカーが見つかりません",
                FontSize = 12,
                Foreground = MutedTextBrush,
                Margin = new Thickness(2, 4, 2, 4),
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        foreach (var device in devices)
        {
            bool selected = string.Equals(device.Id, defaultId, StringComparison.OrdinalIgnoreCase);

            var button = new Button
            {
                Style = (Style)FindResource("FlatButton"),
                Height = 32,
                Margin = new Thickness(0, 0, 0, 2),
                Padding = new Thickness(8, 0, 8, 0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = selected ? SelectedBackground : Brushes.Transparent,
                ToolTip = selected ? $"{device.Name}（使用中）" : $"{device.Name} に切り替え",
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
            });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var name = new TextBlock
            {
                Text = device.Name,
                FontSize = 13,
                Foreground = selected ? SelectedTextBrush : NormalTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };

            var check = new TextBlock
            {
                Text = selected ? "✓" : "",
                FontSize = 13,
                Foreground = SelectedTextBrush,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(check, 1);

            grid.Children.Add(name);
            grid.Children.Add(check);
            button.Content = grid;
            button.Click += (_, _) => SwitchTo(device);

            DeviceList.Children.Add(button);
        }
    }

    private void SwitchTo(AudioOutputDevice device)
    {
        if (_switching) return;

        _switching = true;
        try
        {
            if (AudioDeviceController.SetDefaultOutputDevice(device.Id))
                RefreshDevices(force: true);
        }
        finally
        {
            _switching = false;
        }
    }
}
