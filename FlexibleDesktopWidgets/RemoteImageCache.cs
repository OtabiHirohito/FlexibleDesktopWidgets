using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;

namespace DesktopWidgets;

/// <summary>
/// インターネット上の画像を取得する。ディスクにキャッシュするので、
/// オフラインでも前回の画像を表示できる。
///
/// 呼び出し側はまず <see cref="LoadCached"/> で前回の画像を表示し、
/// 続けて <see cref="RefreshAsync"/> で最新画像に差し替える。
/// 取得に失敗したときは前回の画像を表示したままにできる。
/// </summary>
internal static class RemoteImageCache
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static readonly Dictionary<string, BitmapImage> Memory = new();
    private static readonly Queue<string> MemoryOrder = new();
    private const int MaxMemoryItems = 8;

    /// <summary>同じ URL の取得を同時に何本も走らせないための、実行中の取得</summary>
    private static readonly Dictionary<string, Task<BitmapImage?>> InFlight = new();

    /// <summary>同じ URL の失敗ログを短時間に何度も書かないための最終記録時刻</summary>
    private static readonly Dictionary<string, DateTime> LastFailureLog = new();
    private static readonly object FailureLogGate = new();
    private static readonly TimeSpan FailureLogInterval = TimeSpan.FromMinutes(5);

    private static readonly string CacheFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DesktopWidgets", "cache");

    /// <summary>
    /// 保存済みの画像（メモリ → ディスクの順）を返す。ネットワークへは行かない。
    /// 古いキャッシュでもよいので、まずこれを表示してから更新する。
    /// </summary>
    public static BitmapImage? LoadCached(string url)
    {
        lock (Memory)
        {
            if (Memory.TryGetValue(url, out var cached)) return cached;
        }

        var fromDisk = Decode(ReadBytes(CacheFile(url)));
        return fromDisk == null ? null : Remember(url, fromDisk);
    }

    /// <summary>
    /// サーバーから取り直してキャッシュを更新する（UI スレッド外で実行してよい）。
    /// 失敗したときは null。同じ URL の取得中に呼ばれた場合はその結果を共有する。
    /// </summary>
    public static Task<BitmapImage?> RefreshAsync(string url)
    {
        lock (InFlight)
        {
            if (InFlight.TryGetValue(url, out var running)) return running;

            var task = RefreshCoreAsync(url);
            InFlight[url] = task;

            // 完了したら次の更新を受け付ける（結果は呼び出し側が受け取る）
            _ = task.ContinueWith(
                _ => { lock (InFlight) InFlight.Remove(url); },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            return task;
        }
    }

    private static async Task<BitmapImage?> RefreshCoreAsync(string url)
    {
        string cacheFile = CacheFile(url);

        try
        {
            byte[] bytes = await DownloadAsync(url).ConfigureAwait(false);
            await SaveIfChangedAsync(cacheFile, bytes).ConfigureAwait(false);

            var downloaded = Decode(bytes);
            if (downloaded != null) return Remember(url, downloaded);

            Log.Write($"画像を読み込めません（デコード失敗）: {url}");
            return null;
        }
        catch (Exception ex)
        {
            // 前回の画像は呼び出し側が表示したままにできる
            LogFailure(url, ex);
            return null;
        }
    }

    /// <summary>失敗ログを書く。同じ URL は5分に1回までにしてログがあふれるのを防ぐ。</summary>
    private static void LogFailure(string url, Exception ex)
    {
        lock (FailureLogGate)
        {
            if (LastFailureLog.TryGetValue(url, out var last) &&
                DateTime.UtcNow - last < FailureLogInterval)
                return;

            LastFailureLog[url] = DateTime.UtcNow;
        }

        Log.Write($"画像を取得できません: {url}", ex);
    }

    private static async Task<byte[]> DownloadAsync(string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        // 中間キャッシュに古い画像を返させない
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
    }

    private static async Task SaveIfChangedAsync(string path, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(CacheFolder);

            if (File.Exists(path))
            {
                var existing = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
                if (existing.Length == bytes.Length && existing.AsSpan().SequenceEqual(bytes)) return;
            }

            await File.WriteAllBytesAsync(path, bytes).ConfigureAwait(false);
        }
        catch { }
    }

    private static string CacheFile(string url) => Path.Combine(CacheFolder, Hash(url) + ".img");

    private static byte[]? ReadBytes(string path)
    {
        try { return File.ReadAllBytes(path); } catch { return null; }
    }

    private static BitmapImage? Decode(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0) return null;

        try
        {
            using var stream = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = stream;
            bmp.DecodePixelWidth = 900;
            bmp.EndInit();
            bmp.Freeze(); // 別スレッドで作った画像を UI スレッドで使うため
            return bmp;
        }
        catch { return null; }
    }

    private static BitmapImage Remember(string url, BitmapImage bmp)
    {
        lock (Memory)
        {
            if (!Memory.ContainsKey(url))
            {
                MemoryOrder.Enqueue(url);
                if (MemoryOrder.Count > MaxMemoryItems) Memory.Remove(MemoryOrder.Dequeue());
            }
            Memory[url] = bmp;
        }
        return bmp;
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
