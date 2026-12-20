using System.IO;
using System.Text;

namespace DesktopWidgets;

/// <summary>
/// 診断用のログ。%LOCALAPPDATA%\DesktopWidgets\logs\ に日付ごとのファイルで書き出す。
/// 失敗してもアプリの動作には影響させない（例外は握りつぶす）。
/// </summary>
internal static class Log
{
    private static readonly object Gate = new();

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DesktopWidgets", "logs");

    /// <summary>1ファイルの上限。超えたらその日は書き込まない（無限に増やさない）</summary>
    private const long MaxBytesPerFile = 1024 * 1024;

    /// <summary>残す日数</summary>
    private const int KeepDays = 7;

    private static DateTime _lastCleanup = DateTime.MinValue;

    /// <summary>メッセージ（と例外）を1行分書き出す。</summary>
    public static void Write(string message, Exception? exception = null)
    {
        try
        {
            var text = new StringBuilder();
            text.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
                .Append("  ")
                .Append(message)
                .AppendLine();

            if (exception != null)
            {
                text.AppendLine(exception.ToString());
            }

            lock (Gate)
            {
                Directory.CreateDirectory(Folder);

                string path = Path.Combine(Folder, $"desktopwidgets-{DateTime.Now:yyyyMMdd}.log");
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytesPerFile) return;

                File.AppendAllText(path, text.ToString(), Encoding.UTF8);
                CleanupOldFiles();
            }
        }
        catch
        {
            // ログが書けなくてもアプリは動かす
        }
    }

    /// <summary>古いログを削除する（1日1回だけ）</summary>
    private static void CleanupOldFiles()
    {
        if ((DateTime.Now - _lastCleanup).TotalDays < 1) return;
        _lastCleanup = DateTime.Now;

        try
        {
            var limit = DateTime.Now.AddDays(-KeepDays);
            foreach (var file in Directory.EnumerateFiles(Folder, "desktopwidgets-*.log"))
            {
                if (File.GetLastWriteTime(file) < limit) File.Delete(file);
            }
        }
        catch { }
    }
}
