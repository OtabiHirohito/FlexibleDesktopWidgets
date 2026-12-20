using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace DesktopWidgets;

/// <summary>
/// アラーム・タイマーの通知音。ファイルが指定されていればそれを再生し、
/// 未指定・再生失敗時は Windows の警告音にフォールバックする。
/// </summary>
internal sealed class NotificationPlayer
{
    private readonly MediaPlayer _player = new();
    private bool _fallbackPending;

    public NotificationPlayer()
    {
        // 未対応形式などで再生できなかった場合も無音にならないようにする
        _player.MediaFailed += (_, _) =>
        {
            if (!_fallbackPending) return;
            _fallbackPending = false;
            SystemSounds.Exclamation.Play();
        };
    }

    public static bool HasCustomSound(string? path) =>
        !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    public void Play(string? path)
    {
        _fallbackPending = false;

        if (HasCustomSound(path))
        {
            _fallbackPending = true;
            try
            {
                _player.Open(new Uri(path!, UriKind.Absolute));
                _player.Play();
                return;
            }
            catch
            {
                _fallbackPending = false;
            }
        }

        SystemSounds.Exclamation.Play();
    }

    public void Stop()
    {
        _fallbackPending = false;
        try
        {
            _player.Stop();
            _player.Close();
        }
        catch { }
    }

    /// <summary>通知音のファイルを選択する。キャンセル時は null。</summary>
    public static string? PickFile(Window? owner, string? current)
    {
        var dialog = new OpenFileDialog
        {
            Title = "通知音を選択",
            Filter = "音声ファイル|*.wav;*.mp3;*.wma;*.m4a;*.aac|すべてのファイル|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (!string.IsNullOrWhiteSpace(current) && File.Exists(current))
            dialog.FileName = current;

        bool? result = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return result == true ? dialog.FileName : null;
    }
}
