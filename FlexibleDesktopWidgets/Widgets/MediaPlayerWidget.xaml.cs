using System.Windows;
using System.Windows.Controls;

namespace DesktopWidgets;

/// <summary>メディアの再生・一時停止・曲送りなどを操作するウィジェット</summary>
public partial class MediaPlayerWidget : UserControl
{
    public MediaPlayerWidget(string id)
    {
        InitializeComponent();
    }

    private void Previous_Click(object sender, RoutedEventArgs e) =>
        MediaKeys.Send(MediaKeys.PreviousTrack);

    private void PlayPause_Click(object sender, RoutedEventArgs e) =>
        MediaKeys.Send(MediaKeys.PlayPause);

    private void Next_Click(object sender, RoutedEventArgs e) =>
        MediaKeys.Send(MediaKeys.NextTrack);

    private void Stop_Click(object sender, RoutedEventArgs e) =>
        MediaKeys.Send(MediaKeys.Stop);
}
