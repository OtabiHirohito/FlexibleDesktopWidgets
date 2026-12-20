using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DesktopWidgets;

/// <summary>
/// 1枚の画像、フォルダー内のスライドショー、またはプレイリスト(JSON)を表示する。
/// プレイリストには複数のフォルダー・任意のファイル・インターネット上の画像を並べられ、
/// 間隔や表示順も JSON 側で細かく指定できる。
/// </summary>
public partial class ImageWidget : UserControl, IWidgetMenuProvider
{
    private static readonly (double W, double H)[] Sizes = { (220, 160), (320, 240), (440, 330) };
    private static readonly string[] SizeNames = { "小", "中", "大" };
    private static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff" };

    private static readonly (string Name, int Seconds)[] Intervals =
    {
        ("3秒", 3), ("5秒", 5), ("10秒", 10), ("30秒", 30),
        ("1分", 60), ("5分", 300), ("15分", 900), ("1時間", 3600),
    };

    private const string DefaultHint = "🖼️\n右クリックで画像・フォルダーを選択\nまたはドラッグ＆ドロップ";

    /// <summary>表示する1枚分</summary>
    private sealed class Slide
    {
        public string Location { get; init; } = "";
        public bool IsUrl { get; init; }
        public int? Seconds { get; init; }
    }

    /// <summary>全体の表示順</summary>
    private enum PlayOrder
    {
        Listed, // 記載順
        Name,
        Date,
        Random,
    }

    /// <summary>画像ウィジェットのウィンドウサイズ（余白込み）を返す</summary>
    public static (double Width, double Height) GetWindowSize(int index)
    {
        var (w, h) = Sizes[Math.Clamp(index, 0, Sizes.Length - 1)];
        return (w + 34, h + 34);
    }

    private readonly WidgetPos _pos;
    private readonly string _id;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly List<Slide> _slides = new();

    private Slide? _current;
    private string? _shownLocation;
    private string? _loadLocation;
    private PlayOrder _activeOrder = PlayOrder.Listed;
    private PlayOrder? _jsonOrder;
    private int? _jsonInterval;
    private string? _error;
    private int _index;
    private bool _paused;
    private bool _hasImage;
    private int _loadToken;

    private MenuItem? _pauseItem;
    private MenuItem? _intervalMenu;
    private MenuItem? _orderMenu;
    private MenuItem? _playlistLabel;
    private MenuItem? _showUrlsItem;

    private FileSystemWatcher? _watcher;
    private string? _watchedPlaylist;
    private DispatcherTimer? _reloadTimer;

    public ImageWidget(string id)
    {
        InitializeComponent();
        _id = id;
        _pos = App.Settings.Get(id);
        AllowDrop = true;
        Drop += OnDrop;
        _timer.Tick += (_, _) => Next();
        ApplySlideshow();

        Unloaded += (_, _) =>
        {
            // 削除時にタイマーとファイル監視を止める
            _timer.Stop();
            _reloadTimer?.Stop();
            _watcher?.Dispose();
            _watcher = null;
        };
    }

    public IEnumerable<Control> GetMenuItems()
    {
        var choose = new MenuItem { Header = "画像を選択…" };
        choose.Click += (_, _) => ChooseImage();

        var folder = new MenuItem { Header = "フォルダーを選択…（スライドショー）" };
        folder.Click += (_, _) => ChooseFolder();

        var json = new MenuItem { Header = "JSONプレイリスト" };

        var pickJson = new MenuItem { Header = "プレイリストを選択…" };
        pickJson.Click += (_, _) => ChoosePlaylist();

        var template = new MenuItem { Header = "テンプレートを作成して開く" };
        template.Click += (_, _) => CreatePlaylistTemplate();

        var reload = new MenuItem { Header = "再読み込み" };
        reload.Click += (_, _) => ApplySlideshow();

        _playlistLabel = new MenuItem { IsEnabled = false, Header = "使用中: （なし）" };

        json.Items.Add(pickJson);
        json.Items.Add(template);
        json.Items.Add(reload);
        json.Items.Add(new Separator { Style = (Style)FindResource("MenuSeparator") });
        json.Items.Add(_playlistLabel);

        var url = new MenuItem { Header = "URL" };

        var addUrl = new MenuItem { Header = "URLを追加…" };
        addUrl.Click += (_, _) => AddUrl();

        _showUrlsItem = new MenuItem { Header = "URLを表示" };
        _showUrlsItem.Click += (_, _) => SwitchToUrls();

        var clearUrls = new MenuItem { Header = "URLをすべて消去" };
        clearUrls.Click += (_, _) =>
        {
            _pos.Urls?.Clear();
            Save();
            ApplySlideshow();
        };

        url.Items.Add(addUrl);
        url.Items.Add(_showUrlsItem);
        url.Items.Add(clearUrls);

        var next = new MenuItem { Header = "次の画像" };
        next.Click += (_, _) => Next();

        var prev = new MenuItem { Header = "前の画像" };
        prev.Click += (_, _) => Prev();

        _pauseItem = new MenuItem { Header = "一時停止", IsCheckable = true, IsChecked = _paused };
        _pauseItem.Click += (_, _) =>
        {
            _paused = _pauseItem.IsChecked;
            ApplySlideshow();
        };

        _intervalMenu = new MenuItem { Header = "切り替え間隔" };
        var intervalItems = new List<MenuItem>();
        foreach (var (name, seconds) in Intervals)
        {
            var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = _pos.SlideSeconds == seconds };
            item.Click += (_, _) =>
            {
                _pos.SlideSeconds = seconds;
                MenuHelper.CheckOnly(intervalItems, candidate => candidate == item);
                Save();
                ApplySlideshow();
            };
            intervalItems.Add(item);
            _intervalMenu.Items.Add(item);
        }

        _orderMenu = new MenuItem { Header = "表示順" };
        var orderItems = new List<MenuItem>();
        foreach (var value in Enum.GetValues<SlideOrder>())
        {
            var item = new MenuItem { Header = OrderName(value), IsCheckable = true, IsChecked = _pos.SlideOrder == value };
            item.Click += (_, _) =>
            {
                _pos.SlideOrder = value;
                MenuHelper.CheckOnly(orderItems, candidate => candidate == item);
                Save();
                ApplySlideshow();
            };
            orderItems.Add(item);
            _orderMenu.Items.Add(item);
        }

        var clear = new MenuItem { Header = "画像を消去" };
        clear.Click += (_, _) =>
        {
            _pos.ImagePath = null;
            _pos.FolderPath = null;
            _pos.PlaylistPath = null;
            ResetPause();
            Save();
            ApplySlideshow();
        };

        var size = new MenuItem { Header = "サイズ" };
        for (int i = 0; i < Sizes.Length; i++)
        {
            int idx = i;
            var item = new MenuItem { Header = SizeNames[i] };
            item.Click += (_, _) =>
            {
                _pos.SizeIndex = idx;
                var (w, h) = GetWindowSize(idx);
                WidgetManager.Instance?.SetSize(_id, w, h);
                Save();
            };
            size.Items.Add(item);
        }

        UpdateMenuState();

        return new Control[]
        {
            choose, folder, json, url, next, prev, _pauseItem, _intervalMenu, _orderMenu, clear, size,
        };
    }

    #region 設定・メニュー操作

    private static string OrderName(SlideOrder order) => order switch
    {
        SlideOrder.Date => "日時順（更新日時）",
        SlideOrder.Random => "完全ランダム",
        _ => "名前順",
    };

    private void UpdateMenuState()
    {
        if (_playlistLabel != null)
        {
            _playlistLabel.Header = string.IsNullOrWhiteSpace(_pos.PlaylistPath)
                ? "使用中: （なし）"
                : "使用中: " + Path.GetFileName(_pos.PlaylistPath);
        }

        // 登録済みの URL があるときだけ「URLを表示」を選べる
        if (_showUrlsItem != null) _showUrlsItem.IsEnabled = _pos.Urls is { Count: > 0 };

        // JSON 側で指定されている項目はメニューから変更できないようにする
        SetMenuLocked(_intervalMenu, _jsonInterval != null);
        SetMenuLocked(_orderMenu, _jsonOrder != null);
    }

    private static void SetMenuLocked(MenuItem? item, bool locked)
    {
        if (item == null) return;
        item.IsEnabled = !locked;
        item.ToolTip = locked ? "JSONプレイリストで設定されています" : null;
    }

    private void ResetPause()
    {
        _paused = false;
        if (_pauseItem != null) _pauseItem.IsChecked = false;
    }

    private void ChooseImage()
    {
        var dlg = new OpenFileDialog
        {
            Title = "表示する画像を選択",
            Filter = "画像ファイル|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff|すべてのファイル|*.*",
        };
        if (dlg.ShowDialog() == true) SetImage(dlg.FileName);
    }

    private void ChooseFolder()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "スライドショーするフォルダーを選択",
            InitialDirectory = Directory.Exists(_pos.FolderPath)
                ? _pos.FolderPath!
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dlg.ShowDialog() == true) SetFolder(dlg.FolderName);
    }

    private void ChoosePlaylist()
    {
        var dlg = new OpenFileDialog
        {
            Title = "プレイリスト(JSON)を選択",
            Filter = "JSON プレイリスト|*.json|すべてのファイル|*.*",
            InitialDirectory = SettingsStore.DataFolder,
        };
        if (dlg.ShowDialog() == true) SetPlaylist(dlg.FileName);
    }

    /// <summary>雛形の playlist.json を作って開く（既にあれば開くだけ）</summary>
    private void CreatePlaylistTemplate()
    {
        string path = Path.Combine(SettingsStore.DataFolder, "playlist.json");

        try
        {
            Directory.CreateDirectory(SettingsStore.DataFolder);
            if (!File.Exists(path)) File.WriteAllText(path, Playlist.Template);

            SetPlaylist(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch
        {
            // エディタを開けなくても設定自体は反映済み
        }
    }

    /// <summary>右クリックメニューからURLを追加する（表示間隔ごとに再取得する）</summary>
    private void AddUrl()
    {
        string? input = InputDialog.Show(
            Window.GetWindow(this),
            "URLを指定",
            "画像のURL。スライドの表示間隔ごとにサーバーから取得し直します。\n例: https://example.com/photo.jpg",
            "");

        if (input == null) return;

        string url = input;
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://" + url; // スキーム省略時は https を補う
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host.Length == 0)
        {
            MessageBox.Show(Window.GetWindow(this),
                "URLの形式が正しくありません。",
                "URL", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _pos.Urls ??= new List<string>();
        if (!_pos.Urls.Any(u => string.Equals(u, url, StringComparison.OrdinalIgnoreCase)))
        {
            _pos.Urls.Add(url);
        }

        SwitchToUrls();
    }

    /// <summary>URL だけを表示する状態に切り替える（画像・フォルダー・JSON は解除する）</summary>
    private void SwitchToUrls() => SetSource(null, null, null);

    private void SetImage(string path) => SetSource(path, null, null);

    private void SetFolder(string path) => SetSource(null, path, null);

    private void SetPlaylist(string path) => SetSource(null, null, path);

    /// <summary>表示元を1つだけ選んだ状態にして、スライドショーを作り直す。</summary>
    private void SetSource(string? imagePath, string? folderPath, string? playlistPath)
    {
        _pos.ImagePath = imagePath;
        _pos.FolderPath = folderPath;
        _pos.PlaylistPath = playlistPath;
        ResetPause();
        Save();
        ApplySlideshow();
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;

        var folder = files.FirstOrDefault(Directory.Exists);
        if (folder != null) { SetFolder(folder); return; }

        var json = files.FirstOrDefault(f => Path.GetExtension(f).Equals(".json", StringComparison.OrdinalIgnoreCase));
        if (json != null) { SetPlaylist(json); return; }

        var image = files.FirstOrDefault(f => Exts.Contains(Path.GetExtension(f).ToLowerInvariant()));
        if (image != null) SetImage(image);
    }

    #endregion

    #region 一覧の作成

    /// <summary>設定と JSON の内容を表示に反映する</summary>
    private void ApplySlideshow()
    {
        Rebuild();
        EnsureWatcher();
        UpdateMenuState();

        _timer.Stop();  // 進行中のカウントダウンは破棄する
        ShowCurrent();  // 表示する画像と間隔を決める
        if (!_paused && _slides.Count > 0) _timer.Start();
    }

    private void Rebuild()
    {
        string? keep = _shownLocation;
        _slides.Clear();
        _error = null;
        _jsonInterval = null;
        _jsonOrder = null;
        _activeOrder = PlayOrder.Listed;

        // 最後に操作した項目だけを表示する（画像単体 / フォルダー / JSON / URL は排他）
        if (!string.IsNullOrWhiteSpace(_pos.PlaylistPath)) BuildFromPlaylist();
        else if (!string.IsNullOrWhiteSpace(_pos.FolderPath)) BuildFromFolder();
        else if (!string.IsNullOrWhiteSpace(_pos.ImagePath)) AddSlide(_pos.ImagePath, null, false);
        else if (_pos.Urls != null)
        {
            foreach (var url in _pos.Urls)
            {
                if (!string.IsNullOrWhiteSpace(url)) AddSlide(url, null, true);
            }
        }

        SortSlides();

        // 表示中の画像がまだ一覧にあれば、その位置を維持する
        _index = 0;
        if (keep != null)
        {
            int found = _slides.FindIndex(s => string.Equals(s.Location, keep, StringComparison.OrdinalIgnoreCase));
            if (found >= 0) _index = found;
        }
    }

    private void BuildFromPlaylist()
    {
        string path = _pos.PlaylistPath!;
        if (!File.Exists(path))
        {
            _error = "⚠️\nプレイリストが見つかりません";
            return;
        }

        PlaylistSettings playlist;
        try
        {
            playlist = Playlist.Load(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _error = "⚠️\nプレイリストを読み込めません\nJSONの書式を確認してください";
            return;
        }

        _jsonInterval = playlist.IntervalSeconds is > 0 ? playlist.IntervalSeconds : null;
        _jsonOrder = ParseOrder(playlist.Order);
        _activeOrder = _jsonOrder ?? FromMenuOrder(_pos.SlideOrder);

        foreach (var entry in playlist.Entries) AddEntry(entry);

        if (_slides.Count == 0)
            _error = "⚠️\n画像がありません\nJSONにフォルダーやURLを追加してください";
    }

    private void BuildFromFolder()
    {
        string folder = _pos.FolderPath!;
        if (!Directory.Exists(folder))
        {
            _error = "⚠️\nフォルダーが見つかりません";
            return;
        }

        _activeOrder = FromMenuOrder(_pos.SlideOrder);
        foreach (var file in ListImages(folder, recursive: false, sort: SortName(_pos.SlideOrder)))
            AddSlide(file, null, false);

        if (_slides.Count == 0) _error = "⚠️\n画像がありません";
    }

    private void AddEntry(PlaylistEntry entry)
    {
        if (entry.Location.Length == 0) return;

        if (entry.IsUrl)
        {
            AddSlide(entry.Location, entry.Seconds, true);
            return;
        }

        if (entry.IsFolder)
        {
            foreach (var file in ListImages(entry.Location, entry.Recursive, entry.Sort))
                AddSlide(file, entry.Seconds, false);
            return;
        }

        if (File.Exists(entry.Location)) AddSlide(entry.Location, entry.Seconds, false);
    }

    private void AddSlide(string location, int? seconds, bool isUrl) =>
        _slides.Add(new Slide { Location = location, IsUrl = isUrl, Seconds = seconds });

    private void SortSlides()
    {
        if (_activeOrder is PlayOrder.Listed or PlayOrder.Random) return; // 記載順のまま／表示のたびに抽選

        // URL は並べ替えの対象外にして末尾へ
        var urls = _slides.Where(s => s.IsUrl).ToList();
        _slides.RemoveAll(s => s.IsUrl);

        if (_activeOrder == PlayOrder.Date)
            _slides.Sort((a, b) => File.GetLastWriteTime(a.Location).CompareTo(File.GetLastWriteTime(b.Location)));
        else
            _slides.Sort((a, b) => StrCmpLogicalW(Path.GetFileName(a.Location), Path.GetFileName(b.Location)));

        _slides.AddRange(urls);
    }

    private static List<string> ListImages(string folder, bool recursive, string? sort)
    {
        var files = new List<string>();
        if (!Directory.Exists(folder)) return files;

        try
        {
            var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            files.AddRange(Directory.EnumerateFiles(folder, "*", option)
                .Where(file => Exts.Contains(Path.GetExtension(file).ToLowerInvariant())));
        }
        catch { return files; }

        switch ((sort ?? "name").ToLowerInvariant())
        {
            case "date":
                files.Sort((a, b) => File.GetLastWriteTime(a).CompareTo(File.GetLastWriteTime(b)));
                break;
            case "random":
                Shuffle(files);
                break;
            default:
                // エクスプローラーと同じ自然順（img2 < img10）
                files.Sort((a, b) => StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b)));
                break;
        }

        return files;
    }

    private static void Shuffle(List<string> files)
    {
        for (int i = files.Count - 1; i > 0; i--)
        {
            int j = Random.Shared.Next(i + 1);
            (files[i], files[j]) = (files[j], files[i]);
        }
    }

    private static PlayOrder? ParseOrder(string? order) => order?.ToLowerInvariant() switch
    {
        "listed" or "list" or "order" => PlayOrder.Listed,
        "name" => PlayOrder.Name,
        "date" or "time" => PlayOrder.Date,
        "random" or "shuffle" => PlayOrder.Random,
        _ => null,
    };

    private static PlayOrder FromMenuOrder(SlideOrder order) => order switch
    {
        SlideOrder.Date => PlayOrder.Date,
        SlideOrder.Random => PlayOrder.Random,
        _ => PlayOrder.Name,
    };

    private static string SortName(SlideOrder order) => order switch
    {
        SlideOrder.Date => "date",
        SlideOrder.Random => "random",
        _ => "name",
    };

    #endregion

    #region 表示の切り替え

    /// <summary>次の画像へ。最後まで表示したら一覧を作り直して先頭に戻る</summary>
    private void Next()
    {
        if (_slides.Count == 0) return;

        if (_activeOrder == PlayOrder.Random && _slides.Count > 1)
        {
            _index = DifferentRandomIndex();
        }
        else if (_index + 1 < _slides.Count)
        {
            _index++;
        }
        else
        {
            Rebuild(); // 追加・削除・JSON の変更に追従する
            _index = 0;

            if (_slides.Count == 0)
            {
                _current = null;
                _timer.Stop();
                LoadImage();
                return;
            }
        }

        ShowCurrent();
    }

    private void Prev()
    {
        if (_slides.Count == 0) return;

        _index = _activeOrder == PlayOrder.Random
            ? (_slides.Count == 1 ? 0 : DifferentRandomIndex())
            : (_index - 1 + _slides.Count) % _slides.Count;

        ShowCurrent();
    }

    /// <summary>今表示している画像とは違う画像を選ぶ（完全ランダム用）</summary>
    private int DifferentRandomIndex()
    {
        int index;
        do { index = Random.Shared.Next(_slides.Count); } while (index == _index);
        return index;
    }

    private void ShowCurrent()
    {
        _index = Math.Clamp(_index, 0, Math.Max(0, _slides.Count - 1));
        _current = _slides.Count > 0 ? _slides[_index] : null;
        _shownLocation = _current?.Location;

        _timer.Interval = TimeSpan.FromSeconds(CurrentSeconds());
        LoadImage();
    }

    /// <summary>この1枚を表示しておく秒数</summary>
    private int CurrentSeconds() =>
        Math.Clamp(_current?.Seconds ?? _jsonInterval ?? _pos.SlideSeconds, 1, 86400);

    #endregion

    #region 描画

    private void LoadImage()
    {
        var slide = _current;

        // 表示する画像が変わったときだけ進行中の読み込みを無効にする。
        // 同じ URL の定期更新ではトークンを進めず、遅れて届いた最新画像を反映できるようにする。
        if (!string.Equals(_loadLocation, slide?.Location, StringComparison.Ordinal))
        {
            _loadLocation = slide?.Location;
            _loadToken++;
        }

        int token = _loadToken;
        Hint.Text = DefaultHint;

        if (_error != null)
        {
            ShowPlaceholder();
            Hint.Text = _error;
            Hint.Visibility = Visibility.Visible;
            return;
        }

        if (slide == null)
        {
            ShowPlaceholder();
            Hint.Visibility = Visibility.Visible;
            return;
        }

        if (slide.IsUrl)
        {
            // まず保存済みの画像をすぐ出し、そのあとサーバーの最新画像に差し替える。
            // 取得に失敗したときはこの画像を表示したままにする。
            var cached = RemoteImageCache.LoadCached(slide.Location);
            if (cached != null)
            {
                SetImageBrush(cached);
            }
            else if (_hasImage)
            {
                // 前回の画像を出したまま（ちらつき防止）
                Hint.Visibility = Visibility.Collapsed;
            }
            else
            {
                ShowPlaceholder();
                Hint.Text = "🌐\n画像を読み込み中…";
                Hint.Visibility = Visibility.Visible;
            }

            _ = LoadRemoteAsync(slide.Location, token);
            return;
        }

        if (!File.Exists(slide.Location))
        {
            ShowPlaceholder();
            Hint.Text = "⚠️\n画像が見つかりません";
            Hint.Visibility = Visibility.Visible;
            return;
        }

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad; // ファイルをロックしない
            bmp.UriSource = new Uri(slide.Location);
            bmp.DecodePixelWidth = 900;
            bmp.EndInit();
            bmp.Freeze();
            SetImageBrush(bmp);
        }
        catch
        {
            ShowPlaceholder();
            Hint.Text = "⚠️\n画像を読み込めません";
            Hint.Visibility = Visibility.Visible;
        }
    }

    private async Task LoadRemoteAsync(string url, int token)
    {
        var bmp = await RemoteImageCache.RefreshAsync(url);

        if (token != _loadToken) return; // もう次の画像に進んでいる

        if (bmp == null)
        {
            // 取得できなくても、表示中の画像（キャッシュ）はそのまま残す
            if (!_hasImage)
            {
                Hint.Text = "⚠️\n画像を取得できません";
                Hint.Visibility = Visibility.Visible;
            }
            return;
        }

        SetImageBrush(bmp);
    }

    private void ShowPlaceholder()
    {
        ImageFrame.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        _hasImage = false;
    }

    private void SetImageBrush(BitmapImage bmp)
    {
        ImageFrame.Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
        Hint.Visibility = Visibility.Collapsed;
        _hasImage = true;
    }

    #endregion

    #region プレイリストの自動再読み込み

    private void EnsureWatcher()
    {
        if (_watchedPlaylist == _pos.PlaylistPath) return;

        _watcher?.Dispose();
        _watcher = null;
        _watchedPlaylist = _pos.PlaylistPath;

        if (string.IsNullOrWhiteSpace(_pos.PlaylistPath)) return;

        try
        {
            _watcher = new FileSystemWatcher(
                Path.GetDirectoryName(_pos.PlaylistPath)!,
                Path.GetFileName(_pos.PlaylistPath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            _watcher.Changed += OnPlaylistFileChanged;
            _watcher.Created += OnPlaylistFileChanged;
            _watcher.Renamed += OnPlaylistFileChanged;
        }
        catch
        {
            _watcher = null;
        }
    }

    private void OnPlaylistFileChanged(object sender, FileSystemEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(SchedulePlaylistReload));

    /// <summary>エディタは保存時に何度も書き込むので、少し待ってから1回だけ読み直す</summary>
    private void SchedulePlaylistReload()
    {
        if (_reloadTimer == null)
        {
            _reloadTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _reloadTimer.Tick += (_, _) =>
            {
                _reloadTimer!.Stop();
                ApplySlideshow();
            };
        }

        _reloadTimer.Stop();
        _reloadTimer.Start();
    }

    #endregion

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string x, string y);

    private static void Save() => SettingsStore.Save(App.Settings);
}
