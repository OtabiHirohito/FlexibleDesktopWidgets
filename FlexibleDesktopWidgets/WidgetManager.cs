using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>
/// すべてのウィジェットウィンドウを管理する。
/// 通常モードではウィンドウ群を「塊」として移動し、
/// レイアウト編集モードでは1つずつ移動できる。
/// サイズ変更は各ウィンドウの端をドラッグしていつでも行える。
/// </summary>
public sealed class WidgetManager
{
    private readonly AppSettings _settings;
    private readonly List<WidgetWindow> _windows = new();
    private SettingsWindow? _settingsWindow;
    private DispatcherTimer? _saveTimer;
    private DispatcherTimer? _monitorSwitchTimer;
    private bool _layoutMode;
    private int _monitorCount;
    private MonitorOrientation _monitorOrientation;
    private DispatcherTimer? _desktopWatchTimer;
    private IntPtr _lastForeground;

    public static WidgetManager? Instance { get; private set; }

    public AppSettings Settings => _settings;
    public IReadOnlyList<WidgetWindow> Windows => _windows;
    public bool LayoutMode => _layoutMode;

    /// <summary>現在接続しているモニタの枚数</summary>
    public int MonitorCount => _monitorCount;

    /// <summary>現在接続しているモニタの拡張方向</summary>
    public MonitorOrientation MonitorOrientation => _monitorOrientation;

    /// <summary>モニタの枚数・向きごとに登録したレイアウトファイル（キーは "枚数:向き"）</summary>
    public IReadOnlyDictionary<string, string> MonitorLayoutFiles => _settings.MonitorLayoutFiles;

    public event Action? LayoutModeChanged;
    public event Action<string, bool>? VisibilityChanged;

    /// <summary>レイアウトファイルの読み込みなどで配置・見た目がまとめて変わった</summary>
    public event Action? LayoutChanged;

    /// <summary>モニタの枚数・向きや、モニタ別レイアウトの設定が変わった</summary>
    public event Action? MonitorSetupChanged;

    public WidgetManager(AppSettings settings)
    {
        _settings = settings;
        // 前回終了時の枚数・向きと比較できるよう、保存されている状態から始める
        _monitorCount = settings.LastMonitorCount > 0 ? settings.LastMonitorCount : MonitorUtil.Count;
        _monitorOrientation = settings.LastMonitorCount > 0 && settings.LastMonitorOrientation.HasValue
            ? settings.LastMonitorOrientation.Value
            : MonitorUtil.Orientation;
        Instance = this;

        // モニタの抜き差し直後は解像度などが一時的に不安定なため、少し待ってから切り替える
        _monitorSwitchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _monitorSwitchTimer.Tick += (_, _) =>
        {
            _monitorSwitchTimer?.Stop();
            RefreshMonitorLayout();
        };
    }

    public void Initialize()
    {
        bool hadExistingSettings = _settings.Widgets.Count > 0;

        if (hadExistingSettings)
        {
            foreach (var (id, pos) in _settings.Widgets.ToList())
            {
                string typeId = string.IsNullOrWhiteSpace(pos.Type) ? WidgetRegistry.TypeOf(id) : pos.Type;
                var def = WidgetRegistry.Find(typeId);
                if (def == null) continue; // 廃止された種類などは無視する

                ApplyDefinitionDefaults(def, pos);
                pos.Type = def.Id;
                AddWindow(def, id, pos);
            }
        }

        // 初回起動、または設定に有効なウィジェットが無い場合は1種類ずつ作成する
        if (_windows.Count == 0)
        {
            foreach (var def in WidgetRegistry.All)
            {
                var pos = _settings.Get(def.Id);
                ApplyDefinitionDefaults(def, pos);
                pos.Type = def.Id;
                pos.Visible = true;
                AddWindow(def, def.Id, pos);
            }
            hadExistingSettings = false;
        }

        // 前回終了時からモニタ枚数が変わっている場合、起動時の RefreshMonitorLayout で
        // その枚数に登録されたレイアウトファイルが読み込まれる。
        InitializeLayout(hadExistingSettings);

        // 後から追加されたウィジェットを、既存の設定にも一度だけ自動配置する
        SeedMissingWidgets(hadExistingSettings);

        // モニタの抜き差しを監視する
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        // 前回の起動時から枚数が変わっていれば、その枚数用のレイアウトへ切り替える
        // （同じ枚数なら通常の保存済み配置をそのまま使う）
        RefreshMonitorLayout(applyVisibility: false);

        foreach (var w in _windows)
        {
            w.ApplySettings();
            if (w.Pos.Visible) w.Show();
        }

        // 単色など最背面固定のウィジェットは、起動時も他のウィジェットより下に置く
        SendBackdropsToBack();

        // Win+D（デスクトップの表示）でデスクトップに覆われた場合に備え、
        // デスクトップが前面に来たことを監視する（覆われているときだけ再表示する）。
        _desktopWatchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _desktopWatchTimer.Tick += (_, _) => UpdateDesktopForeground();
        _desktopWatchTimer.Start();

        _settings.LayoutVersion = 2;
        Save();
    }

    /// <summary>アプリ終了時にイベント購読を解除する</summary>
    public void Shutdown()
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _monitorSwitchTimer?.Stop();
        _monitorSwitchTimer = null;
        _desktopWatchTimer?.Stop();
        _desktopWatchTimer = null;
    }

    /// <summary>
    /// 前面のウィンドウを監視して、デスクトップウィジェットの重なり順を調整する。
    /// デスクトップがウィジェットを覆ったときだけ前面へ戻し、
    /// 通常のデスクトップクリックでは何もしない。
    /// 別のアプリが前面に来たら、ウィジェットはそのアプリの背後へ戻す。
    /// </summary>
    private void UpdateDesktopForeground()
    {
        if (App.IsExiting) return;

        IntPtr foreground = NativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return;

        bool foregroundChanged = foreground != _lastForeground;
        _lastForeground = foreground;

        if (IsDesktopForeground(foreground))
        {
            // デスクトップが実際にウィジェットを覆っている場合だけ前面へ出し直す。
            // 通常のデスクトップクリックではウィジェットは手前にあるため何もしない。
            // 最小化からの復帰直後でも拾えるよう、デスクトップが前面の間は毎回確認する。
            foreach (var w in _windows)
            {
                if (w.NeedsDesktopRestore()) w.ShowOnDesktop();
            }
            return;
        }

        if (!foregroundChanged) return;

        if (IsShellUiForeground(foreground))
        {
            // タスクバーやスタートメニューの操作中は今の重なり順を保つ
        }
        else if (IsOwnProcessWindow(foreground))
        {
            // ウィジェットや設定画面を操作した: 一時的な最前面を解除する
            foreach (var w in _windows) w.RestoreNormalZOrder();
        }
        else
        {
            // 他のアプリが前面に来た: デスクトップウィジェットとして背後へ回す
            SendAllToBack();
        }
    }

    private static bool IsDesktopForeground(IntPtr hWnd) => NativeMethods.IsDesktopWindow(hWnd);

    /// <summary>前面のウィンドウがこのアプリ自身のものか（ウィジェット・設定画面など）</summary>
    private static bool IsOwnProcessWindow(IntPtr hWnd)
    {
        NativeMethods.GetWindowThreadProcessId(hWnd, out uint processId);
        return processId == (uint)Environment.ProcessId;
    }

    /// <summary>タスクバー・スタートメニューなど、シェル UI が前面に来ているか</summary>
    private static bool IsShellUiForeground(IntPtr hWnd)
    {
        return NativeMethods.GetWindowClassName(hWnd) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
            or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow"
            or "MultitaskingViewFrame" or "TaskSwitcherWnd" or "ForegroundStaging"
            or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland";
    }

    private WidgetWindow CreateWindow(WidgetDefinition def, string id, WidgetPos pos) =>
        new(this, def, id, def.Create(id), pos);

    private WidgetWindow AddWindow(WidgetDefinition def, string id, WidgetPos pos)
    {
        var w = CreateWindow(def, id, pos);
        _windows.Add(w);
        return w;
    }

    /// <summary>
    /// 後から追加されたウィジェットを既存の設定へ配置する手順。
    /// 到達した版（Version）までを <see cref="AppSettings.SeededWidgets"/> に記録する。
    /// </summary>
    private static readonly (int Version, string[] TypeIds)[] WidgetSeeds =
    {
        (1, new[] { "alarm", "timer", "stopwatch" }),
        (4, new[] { "gpu", "memo" }), // v2: GPU / v3: メモ
        (5, new[] { "analogclock" }),
        (6, new[] { "solidcolor" }),
        (7, new[] { "volume", "microphone", "brightness", "mediaplayer" }),
        (8, new[] { "speaker" }),
    };

    private void SeedMissingWidgets(bool hadExistingSettings)
    {
        if (!hadExistingSettings) return;

        foreach (var (version, typeIds) in WidgetSeeds)
        {
            if (_settings.SeededWidgets >= version) continue;

            SeedNewWidgets(typeIds);
            _settings.SeededWidgets = version;
        }
    }

    /// <summary>既存の設定に、後から追加したウィジェットを配置する（既にある種類は飛ばす）</summary>
    private void SeedNewWidgets(IEnumerable<string> typeIds)
    {
        foreach (string typeId in typeIds)
        {
            if (_windows.Any(w => WidgetRegistry.TypeOf(w.Id) == typeId)) continue;

            var def = WidgetRegistry.Find(typeId);
            if (def == null) continue;

            AddNewWindow(def, place: true);
        }
    }

    /// <summary>
    /// 新しいウィジェットのIDと設定を用意してウィンドウを作り、一覧へ加える。
    /// place が true なら既存グループの隣へ配置する。
    /// </summary>
    private WidgetWindow AddNewWindow(WidgetDefinition def, bool place)
    {
        string id = NextInstanceId(def.Id);
        var pos = _settings.Get(id);
        ApplyDefinitionDefaults(def, pos);
        pos.Type = def.Id;
        pos.Visible = true;

        if (place) PlaceNewWindow(pos, def);

        return AddWindow(def, id, pos);
    }

    /// <summary>新規作成時だけ、ウィジェット種別ごとの背景色・不透明度を設定する。</summary>
    private static void ApplyDefinitionDefaults(WidgetDefinition def, WidgetPos pos)
    {
        if (!string.IsNullOrEmpty(pos.Type)) return;

        if (!string.IsNullOrEmpty(def.DefaultBackground))
            pos.Background = def.DefaultBackground;

        if (def.DefaultOpacity is double opacity)
            pos.BackgroundOpacity = Math.Clamp(opacity, 0, 1);
    }

    #region レイアウト初期化

    private void InitializeLayout(bool hadExistingSettings)
    {
        if (_settings.LayoutVersion < 2 && hadExistingSettings)
        {
            // 旧画像ウィジェットのサイズ設定を新しいウィンドウサイズへ引き継ぐ
            var image = _settings.Get("image");
            if (image.Width == 0 && image.Height == 0)
            {
                var (iw, ih) = ImageWidget.GetWindowSize(image.SizeIndex);
                image.Width = iw;
                image.Height = ih;
            }
        }

        var defaults = ComputeDefaultPositions();

        if (_settings.LayoutVersion < 2)
        {
            // 旧バージョンの絶対座標を、グループ基準の相対座標へ移行する
            var absolute = new Dictionary<WidgetWindow, (double X, double Y)>();
            foreach (var w in _windows)
            {
                if (w.Pos.Left.HasValue && w.Pos.Top.HasValue)
                    absolute[w] = (w.Pos.Left.Value, w.Pos.Top.Value);
                else
                    absolute[w] = defaults[w];
            }

            Normalize(absolute);

            foreach (var w in _windows)
            {
                w.Pos.Left = null;
                w.Pos.Top = null;
            }

            _settings.LayoutVersion = 2;
            return;
        }

        if (!_settings.HasGroupPosition || !IsOnScreen())
            Normalize(defaults);
    }

    private Dictionary<WidgetWindow, (double X, double Y)> ComputeDefaultPositions()
    {
        var area = SystemParameters.WorkArea;
        double x = area.Right - 20;
        double y = area.Top + 20;
        double columnWidth = 0;
        var result = new Dictionary<WidgetWindow, (double X, double Y)>();

        foreach (var w in _windows)
        {
            double ww = w.InitialWidth;
            double wh = w.InitialHeight;

            if (y > area.Top + 20 && y + wh > area.Bottom - 10)
            {
                x -= columnWidth + 12;
                y = area.Top + 20;
                columnWidth = 0;
            }

            result[w] = (x - ww, y);
            columnWidth = Math.Max(columnWidth, ww);
            y += wh + 12;
        }

        return result;
    }

    private void Normalize(Dictionary<WidgetWindow, (double X, double Y)> absolute)
    {
        double minX = absolute.Values.Min(v => v.X);
        double minY = absolute.Values.Min(v => v.Y);

        _settings.GroupLeft = minX;
        _settings.GroupTop = minY;
        _settings.HasGroupPosition = true;

        foreach (var w in _windows)
        {
            var (x, y) = absolute[w];
            w.Pos.X = x - minX;
            w.Pos.Y = y - minY;
        }
    }

    private bool IsOnScreen()
    {
        var targets = TargetWindows();
        var (left, top, right, bottom) = GroupBounds(targets);
        return IsRectOnScreen(left, top, right, bottom);
    }

    /// <summary>画面内判定の対象。表示中のウィンドウが無ければ全ウィンドウを使う。</summary>
    private List<WidgetWindow> TargetWindows()
    {
        var targets = _windows.Where(w => w.Pos.Visible).ToList();
        return targets.Count > 0 ? targets : _windows.ToList();
    }

    /// <summary>ウィンドウ群の絶対座標での範囲（グループ基準点を含む）。</summary>
    private (double Left, double Top, double Right, double Bottom) GroupBounds(
        IReadOnlyList<WidgetWindow> windows)
    {
        double left = _settings.GroupLeft + windows.Min(w => w.Pos.X);
        double top = _settings.GroupTop + windows.Min(w => w.Pos.Y);
        double right = _settings.GroupLeft + windows.Max(w => w.Pos.X + w.InitialWidth);
        double bottom = _settings.GroupTop + windows.Max(w => w.Pos.Y + w.InitialHeight);
        return (left, top, right, bottom);
    }

    /// <summary>仮想画面全体の範囲。</summary>
    private static (double Left, double Top, double Right, double Bottom) VirtualScreenBounds()
    {
        double left = SystemParameters.VirtualScreenLeft;
        double top = SystemParameters.VirtualScreenTop;
        return (left, top,
            left + SystemParameters.VirtualScreenWidth,
            top + SystemParameters.VirtualScreenHeight);
    }

    /// <summary>矩形が仮想画面に重なっているか（端から40px以内は許容）。</summary>
    private static bool IsRectOnScreen(double left, double top, double right, double bottom)
    {
        const double margin = 40;
        var (vl, vt, vr, vb) = VirtualScreenBounds();
        return right > vl + margin && left < vr - margin
            && bottom > vt + margin && top < vb - margin;
    }

    #endregion

    #region 表示・設定

    public WidgetWindow? Find(string id) => _windows.FirstOrDefault(w => w.Id == id);

    #region ウィジェットの追加・削除

    /// <summary>
    /// 指定した種類のウィジェットを1つ追加する。同じ種類が既にあれば "disk#2" のようなIDになる。
    /// 追加したウィンドウを返す（種類IDが不正なら null）。
    /// </summary>
    public WidgetWindow? AddWidget(string typeId)
    {
        var def = WidgetRegistry.Find(typeId);
        if (def == null) return null;

        var w = AddNewWindow(def, place: true);
        w.ApplySettings();
        w.ApplyVisibility();
        SendBackdropsToBack();
        Save();
        return w;
    }

    /// <summary>ウィジェットを削除する。表示中の最後の1つは削除できない。</summary>
    public bool RemoveWidget(string id)
    {
        var w = Find(id);
        if (w == null) return false;
        if (w.Pos.Visible && !_windows.Any(o => o != w && o.Pos.Visible)) return false;

        _windows.Remove(w);
        _settings.Widgets.Remove(id);
        w.CloseForRemoval();
        Save();
        return true;
    }

    private string NextInstanceId(string typeId)
    {
        if (!_windows.Any(w => w.Id == typeId)) return typeId;

        for (int i = 2; ; i++)
        {
            string id = $"{typeId}#{i}";
            if (!_windows.Any(w => w.Id == id)) return id;
        }
    }

    /// <summary>追加したウィジェットを既存グループの右隣（入りきらなければ下）に置く</summary>
    private void PlaceNewWindow(WidgetPos pos, WidgetDefinition def)
    {
        var area = SystemParameters.WorkArea;
        double width = def.DefaultWidth, height = def.DefaultHeight;
        double left = area.Left + 20, top = area.Top + 20;

        if (_windows.Count > 0)
        {
            double right = _windows.Max(w => w.Pos.X + w.InitialWidth);
            double bottom = _windows.Max(w => w.Pos.Y + w.InitialHeight);
            left = _settings.GroupLeft + right + 12;
            top = _settings.GroupTop + 20;

            if (left + width > area.Right)
            {
                // 右に入りきらない場合は、グループの左端に揃えて一番下へ置く
                left = _settings.GroupLeft + _windows.Min(w => w.Pos.X);
                top = _settings.GroupTop + bottom + 12;
            }
        }

        left = Math.Clamp(left, area.Left + 8, Math.Max(area.Left + 8, area.Right - width - 8));
        top = Math.Clamp(top, area.Top + 8, Math.Max(area.Top + 8, area.Bottom - height - 8));

        pos.X = left - _settings.GroupLeft;
        pos.Y = top - _settings.GroupTop;
    }

    #endregion

    public void SetLayoutMode(bool on)
    {
        if (_layoutMode == on) return;
        _layoutMode = on;
        foreach (var w in _windows) w.ApplyLayoutMode();
        LayoutModeChanged?.Invoke();
        Save();
    }

    /// <summary>指定ウィジェット以外に表示中のものがあるか</summary>
    public bool CanHide(string id) => _windows.Any(w => w.Id != id && w.Pos.Visible);

    /// <summary>表示/非表示を切り替える。最後の1つは非表示にできない。</summary>
    public bool SetVisible(string id, bool visible)
    {
        var w = Find(id);
        if (w == null) return false;

        if (!visible && !CanHide(id))
            return false;

        w.Pos.Visible = visible;
        w.ApplyVisibility();
        SendBackdropsToBack();
        VisibilityChanged?.Invoke(id, visible);
        Save();
        return true;
    }

    /// <summary>最背面固定ウィジェットだけを最背面へ送る。</summary>
    private void SendBackdropsToBack()
    {
        foreach (var w in _windows.Where(w => w.IsBackdrop))
            w.SendToBack();
    }

    /// <summary>
    /// すべてのウィジェットを最背面へ送る。最背面固定ウィジェットは
    /// 通常ウィジェットより下になるよう最後に送る。
    /// </summary>
    private void SendAllToBack()
    {
        foreach (var w in _windows.Where(w => !w.IsBackdrop))
            w.SendToBack();
        SendBackdropsToBack();
    }

    public void NotifyVisibilityChanged(WidgetWindow w)
    {
        VisibilityChanged?.Invoke(w.Id, w.Pos.Visible);
    }

    public void SetAppearance(string id)
    {
        Find(id)?.ApplyAppearance();
        QueueSave();
    }

    public void SetSize(string id, double width, double height)
    {
        var w = Find(id);
        if (w == null) return;

        w.Pos.Width = Math.Clamp(width, w.MinWidth, 4000);
        w.Pos.Height = Math.Clamp(height, w.MinHeight, 4000);
        w.ApplySize();
        w.ApplyPosition();
        QueueSave();
    }

    public void ResetLayout()
    {
        foreach (var w in _windows)
        {
            w.Pos.Width = 0;
            w.Pos.Height = 0;
            w.ApplySize();
        }

        Normalize(ComputeDefaultPositions());

        foreach (var w in _windows)
        {
            w.ApplySize();
            w.ApplyPosition();
        }

        Save();
    }

    public void OpenSettings()
    {
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(this);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    #endregion

    #region レイアウトファイル

    /// <summary>現在の配置・サイズ・表示状態・色合いをレイアウトファイル用にまとめる。</summary>
    public LayoutFile CreateLayout()
    {
        var file = new LayoutFile
        {
            GroupLeft = _settings.GroupLeft,
            GroupTop = _settings.GroupTop,
        };

        foreach (var w in _windows)
        {
            file.Widgets[w.Id] = new LayoutWidget
            {
                Name = w.DisplayName,
                X = w.Pos.X,
                Y = w.Pos.Y,
                Width = w.Pos.Width,
                Height = w.Pos.Height,
                Visible = w.Pos.Visible,
                Background = w.Pos.Background,
                BackgroundOpacity = w.Pos.BackgroundOpacity,
                Topmost = w.Pos.Topmost,
            };
        }

        return file;
    }

    /// <summary>
    /// レイアウトファイルの内容を現在のウィジェットへ適用する。
    /// 戻り値は適用したウィジェット数（0 なら一致する項目なし）。
    /// </summary>
    public int ApplyLayout(LayoutFile layout) =>
        ApplyLayoutCore(layout, notify: true, save: true, applyVisibility: true);

    private int ApplyLayoutCore(LayoutFile layout, bool notify, bool save, bool applyVisibility)
    {
        layout.Widgets ??= new();

        var targets = new List<(WidgetWindow Window, LayoutWidget Source)>();
        foreach (var w in _windows)
        {
            if (layout.Widgets.TryGetValue(w.Id, out var source))
                targets.Add((w, source));
        }

        if (targets.Count == 0) return 0;

        foreach (var (w, source) in targets)
        {
            var fallback = ColorUtil.Parse(w.Pos.Background, ColorUtil.DefaultBackground);
            w.Pos.Background = ColorUtil.ToHex(ColorUtil.Parse(source.Background, fallback));
            w.Pos.BackgroundOpacity = Math.Clamp(
                double.IsFinite(source.BackgroundOpacity) ? source.BackgroundOpacity : 0.8, 0, 1);
            w.Pos.Topmost = source.Topmost;

            if (double.IsFinite(source.X)) w.Pos.X = source.X;
            if (double.IsFinite(source.Y)) w.Pos.Y = source.Y;

            w.Pos.Width = SanitizeSize(source.Width, w.MinWidth);
            w.Pos.Height = SanitizeSize(source.Height, w.MinHeight);
            w.Pos.Visible = source.Visible;
        }

        if (double.IsFinite(layout.GroupLeft)) _settings.GroupLeft = layout.GroupLeft;
        if (double.IsFinite(layout.GroupTop)) _settings.GroupTop = layout.GroupTop;
        _settings.HasGroupPosition = true;

        // すべて非表示のレイアウトは操作できなくなるため、先頭の1つだけ表示する
        if (!_windows.Any(w => w.Pos.Visible))
            targets[0].Window.Pos.Visible = true;

        EnsureGroupOnScreen();

        foreach (var (w, _) in targets)
            w.ApplySettings();

        if (applyVisibility)
        {
            // 読み込み前に表示されていたウィンドウも含め、レイアウトJSONの表示状態どおりに揃える
            foreach (var w in _windows)
                w.ApplyVisibility();
        }

        if (notify) LayoutChanged?.Invoke();
        if (save) Save();
        return targets.Count;
    }

    private static double SanitizeSize(double value, double min)
    {
        if (!double.IsFinite(value) || value <= 0) return 0;
        return Math.Clamp(value, min, 4000);
    }

    /// <summary>読み込んだレイアウトが画面外なら、作業領域の左上へ移動する。</summary>
    private void EnsureGroupOnScreen()
    {
        if (_windows.Count == 0 || AllWindowsOnScreen()) return;

        var (vl, vt, vr, vb) = VirtualScreenBounds();
        double vw = SystemParameters.VirtualScreenWidth;
        double vh = SystemParameters.VirtualScreenHeight;

        double minX = _windows.Min(w => w.Pos.X);
        double minY = _windows.Min(w => w.Pos.Y);
        double maxX = _windows.Max(w => w.Pos.X + w.InitialWidth);
        double maxY = _windows.Max(w => w.Pos.Y + w.InitialHeight);
        double width = maxX - minX;
        double height = maxY - minY;

        // グループ全体が仮想画面に収まるなら、配置を保ったまままとめて移動する
        if (width <= vw - 16 && height <= vh - 16)
        {
            double left = Math.Clamp(_settings.GroupLeft + minX, vl + 8, vr - width - 8);
            double top = Math.Clamp(_settings.GroupTop + minY, vt + 8, vb - height - 8);
            _settings.GroupLeft = left - minX;
            _settings.GroupTop = top - minY;
        }

        // それでも画面外に残るウィンドウ（モニタを外した場合など）を個別に引き戻す
        foreach (var w in _windows)
        {
            double ww = w.InitialWidth;
            double wh = w.InitialHeight;
            double left = _settings.GroupLeft + w.Pos.X;
            double top = _settings.GroupTop + w.Pos.Y;

            double newLeft = Math.Clamp(left, vl + 8, Math.Max(vl + 8, vr - ww - 8));
            double newTop = Math.Clamp(top, vt + 8, Math.Max(vt + 8, vb - wh - 8));

            if (newLeft != left || newTop != top)
            {
                w.Pos.X = newLeft - _settings.GroupLeft;
                w.Pos.Y = newTop - _settings.GroupTop;
            }
        }
    }

    /// <summary>すべてのウィンドウが画面内にあるか（1つでもはみ出していれば false）</summary>
    private bool AllWindowsOnScreen()
    {
        if (_windows.Count == 0) return true;

        return _windows.All(w => IsRectOnScreen(
            _settings.GroupLeft + w.Pos.X,
            _settings.GroupTop + w.Pos.Y,
            _settings.GroupLeft + w.Pos.X + w.InitialWidth,
            _settings.GroupTop + w.Pos.Y + w.InitialHeight));
    }

    #endregion

    #region モニタ別レイアウト

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;

        // 連続でイベントが来ることがあるため、少し待ってから1回だけ処理する
        dispatcher.BeginInvoke(new Action(() =>
        {
            _monitorSwitchTimer?.Stop();
            _monitorSwitchTimer?.Start();
        }));
    }

    /// <summary>
    /// 現在のモニタの枚数・向きを確認し、必要なら自動レイアウトへ切り替える。
    /// 枚数か向きが変わったときは、その組み合わせに登録されたレイアウトファイルを読み込んで適用する。
    /// 向き指定の登録が無ければ、同じ枚数の「向き問わない」登録を予備として使う。
    /// force が true なら変化が無くても登録済みレイアウトを適用する。
    /// </summary>
    public void RefreshMonitorLayout(bool force = false, bool applyVisibility = true)
    {
        int count = MonitorUtil.Count;
        var orientation = MonitorUtil.Orientation;
        bool changed = count != _monitorCount || orientation != _monitorOrientation;
        _monitorCount = count;
        _monitorOrientation = orientation;

        _settings.LastMonitorCount = count;
        _settings.LastMonitorOrientation = orientation;
        MonitorSetupChanged?.Invoke();

        if (!_settings.AutoLayoutByMonitor)
        {
            // 自動切替が無効でも、モニタを外して画面外に出たウィンドウは戻す
            EnsureVisibleOnScreen();
            if (changed) Save();
            return;
        }

        if (!changed && !force)
        {
            // 解像度やモニタの配置だけが変わった場合に備え、画面外へ出ていないか確認する
            EnsureVisibleOnScreen();
            return;
        }

        if (TryGetMonitorLayout(count, orientation, allowAnyFallback: true, out var layout))
            ApplyLayoutCore(layout, notify: true, save: true, applyVisibility: applyVisibility);
        else
            EnsureVisibleOnScreen();

        if (changed) Save();
    }

    /// <summary>指定した枚数・向きに登録されたレイアウトファイルを読み込む。</summary>
    private bool TryGetMonitorLayout(
        int count, MonitorOrientation orientation, bool allowAnyFallback, out LayoutFile layout)
    {
        layout = null!;

        if (TryLoadMonitorLayoutFile(MonitorLayoutKey.Make(count, orientation), out layout))
            return true;

        if (allowAnyFallback && orientation != MonitorOrientation.Any
            && TryLoadMonitorLayoutFile(MonitorLayoutKey.Make(count, MonitorOrientation.Any), out layout))
            return true;

        return false;
    }

    private bool TryLoadMonitorLayoutFile(string key, out LayoutFile layout)
    {
        layout = null!;

        if (!_settings.MonitorLayoutFiles.TryGetValue(key, out string? path)) return false;

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            Log.Write($"モニタレイアウトのファイルが見つかりません: {key} -> {path}");
            return false;
        }

        try
        {
            layout = LayoutStore.Load(path);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"モニタレイアウトのファイルを読み込めません: {key} -> {path}", ex);
            return false;
        }
    }

    /// <summary>指定した枚数・向きに、レイアウトファイルを登録する。</summary>
    public void RegisterMonitorLayoutFile(int count, MonitorOrientation orientation, string path)
    {
        if (count < 1 || string.IsNullOrWhiteSpace(path)) return;

        _settings.MonitorLayoutFiles[MonitorLayoutKey.Make(count, orientation)] = path;
        Save();
        MonitorSetupChanged?.Invoke();
    }

    /// <summary>指定した枚数・向きに登録されたレイアウトを今すぐ適用する。</summary>
    public bool ApplyMonitorLayout(int count, MonitorOrientation orientation)
    {
        if (!TryGetMonitorLayout(count, orientation, allowAnyFallback: false, out var layout))
            return false;
        return ApplyLayoutCore(layout, notify: true, save: true, applyVisibility: true) > 0;
    }

    /// <summary>指定した枚数・向きのレイアウト登録を解除する（ファイル自体は削除しない）。</summary>
    public bool RemoveMonitorLayout(int count, MonitorOrientation orientation)
    {
        if (!_settings.MonitorLayoutFiles.Remove(MonitorLayoutKey.Make(count, orientation)))
            return false;
        Save();
        MonitorSetupChanged?.Invoke();
        return true;
    }

    /// <summary>モニタ枚数による自動切替を有効・無効にする。</summary>
    public void SetAutoLayoutByMonitor(bool enabled)
    {
        if (_settings.AutoLayoutByMonitor == enabled) return;

        _settings.AutoLayoutByMonitor = enabled;
        Save();
        MonitorSetupChanged?.Invoke();
    }

    private void EnsureVisibleOnScreen()
    {
        if (AllWindowsOnScreen()) return;

        EnsureGroupOnScreen();
        foreach (var w in _windows) w.ApplyPosition();
        Save();
    }

    /// <summary>画面外に出たウィジェットを、現在の画面内へ戻す。</summary>
    public void BringWidgetsOnScreen()
    {
        EnsureVisibleOnScreen();
        foreach (var w in _windows) w.ApplyPosition();
    }

    #endregion

    #region ドラッグ・リサイズ

    /// <summary>ドラッグ開始時の各ウィンドウの位置を返す。</summary>
    public Dictionary<WidgetWindow, (double Left, double Top)> BeginDrag(WidgetWindow source)
    {
        var result = new Dictionary<WidgetWindow, (double Left, double Top)>();

        if (_layoutMode)
        {
            result[source] = (source.Left, source.Top);
        }
        else
        {
            foreach (var w in _windows)
            {
                if (w.Pos.Visible && w.IsVisible)
                    result[w] = (w.Left, w.Top);
            }
        }

        return result;
    }

    public static void DragMove(
        Dictionary<WidgetWindow, (double Left, double Top)> origins, double dx, double dy)
    {
        foreach (var (w, origin) in origins)
        {
            w.Left = origin.Left + dx;
            w.Top = origin.Top + dy;
        }
    }

    public void EndDrag(
        WidgetWindow source,
        Dictionary<WidgetWindow, (double Left, double Top)> origins,
        double dx,
        double dy)
    {
        if (_layoutMode)
        {
            // 個別配置：グループ基準点からの相対位置を更新
            source.Pos.X = source.Left - _settings.GroupLeft;
            source.Pos.Y = source.Top - _settings.GroupTop;
        }
        else
        {
            // グループ移動：基準点を移動（各ウィンドウの相対位置は維持）
            _settings.GroupLeft += dx;
            _settings.GroupTop += dy;
        }

        Save();
    }

    public void OnResized(WidgetWindow w)
    {
        double width = double.IsNaN(w.Width) ? w.ActualWidth : w.Width;
        double height = double.IsNaN(w.Height) ? w.ActualHeight : w.Height;
        w.Pos.Width = Math.Max(w.MinWidth, width);
        w.Pos.Height = Math.Max(w.MinHeight, height);

        // 左端・上端をつかんでサイズを変えた場合はウィンドウ自体も動くため、
        // グループ基準点からの相対位置も更新する。
        w.Pos.X = w.Left - _settings.GroupLeft;
        w.Pos.Y = w.Top - _settings.GroupTop;

        Save();
    }

    #endregion

    #region 保存

    public void Save()
    {
        if (_saveTimer != null)
        {
            _saveTimer.Stop();
            _saveTimer = null;
        }

        SettingsStore.Save(_settings);
    }

    /// <summary>スライダー操作など連続する変更用の遅延保存</summary>
    public void QueueSave()
    {
        if (_saveTimer == null)
        {
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _saveTimer.Tick += (_, _) =>
            {
                _saveTimer?.Stop();
                _saveTimer = null;
                Save();
            };
        }

        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>
    /// 設定ウィンドウを開いた時点の状態へ戻す（「保存せずに閉じる」用）。
    /// 変更は操作のたびに保存されているため、戻した内容を改めて保存してファイルも元に戻す。
    /// </summary>
    public void RevertTo(AppSettings snapshot)
    {
        // 遅延保存が残っていると復元後に古い内容が書き込まれてしまう
        if (_saveTimer != null)
        {
            _saveTimer.Stop();
            _saveTimer = null;
        }

        // 開いた後に追加されたウィジェットを閉じる
        foreach (var w in _windows.Where(w => !snapshot.Widgets.ContainsKey(w.Id)).ToList())
        {
            _windows.Remove(w);
            w.CloseForRemoval();
        }

        // 残ったウィンドウへ元の値を書き戻し、削除されたウィジェットは作り直す
        var ordered = new List<WidgetWindow>(snapshot.Widgets.Count);
        foreach (var (id, saved) in snapshot.Widgets)
        {
            var w = Find(id);
            if (w == null)
            {
                var def = WidgetRegistry.Find(saved.Type);
                if (def == null) continue;

                var pos = _settings.Get(id);
                pos.CopyFrom(saved);
                w = AddWindow(def, id, pos);
            }
            else
            {
                w.Pos.CopyLayoutFrom(saved);
            }

            ordered.Add(w);
        }

        // 並び順も開いた時点に戻す
        _windows.Clear();
        _windows.AddRange(ordered);

        var widgets = new Dictionary<string, WidgetPos>(snapshot.Widgets.Count);
        foreach (string id in snapshot.Widgets.Keys)
            if (_settings.Widgets.TryGetValue(id, out var pos)) widgets[id] = pos;
        _settings.Widgets = widgets;

        _settings.GroupLeft = snapshot.GroupLeft;
        _settings.GroupTop = snapshot.GroupTop;
        _settings.HasGroupPosition = snapshot.HasGroupPosition;
        _settings.LayoutVersion = snapshot.LayoutVersion;
        _settings.SeededWidgets = snapshot.SeededWidgets;
        _settings.AutoLayoutByMonitor = snapshot.AutoLayoutByMonitor;
        _settings.LastMonitorCount = snapshot.LastMonitorCount;
        _settings.LastMonitorOrientation = snapshot.LastMonitorOrientation;
        _settings.MonitorLayoutFiles = snapshot.MonitorLayoutFiles;

        foreach (var w in _windows)
        {
            w.ApplySettings();
            w.ApplyVisibility();
        }

        foreach (var w in _windows)
            VisibilityChanged?.Invoke(w.Id, w.Pos.Visible);
        LayoutChanged?.Invoke();
        MonitorSetupChanged?.Invoke();

        Save();
    }

    #endregion
}
