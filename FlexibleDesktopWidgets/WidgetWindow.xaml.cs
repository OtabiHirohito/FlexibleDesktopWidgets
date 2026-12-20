using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>ウィジェット固有の右クリックメニュー項目を追加したい場合に実装する</summary>
public interface IWidgetMenuProvider
{
    IEnumerable<Control> GetMenuItems();
}

/// <summary>中身の量に応じてウィンドウの幅も自動で変えたいウィジェットが実装する</summary>
public interface IWidgetAutoWidth
{
    /// <summary>中身に必要な幅（カードの余白を除く）。null なら自動幅を使わない</summary>
    double? PreferredContentWidth { get; }
}

/// <summary>枠・余白・角丸を表示せず、背景色だけで描画するウィジェットが実装する</summary>
public interface IWidgetPlainChrome
{
}

/// <summary>常に他のウィジェットより背面へ置くウィジェットが実装する</summary>
public interface IWidgetBackdrop
{
}

public partial class WidgetWindow : Window
{
    private readonly WidgetManager _manager;
    private readonly WidgetDefinition _definition;
    private readonly string _instanceId;
    private readonly WidgetPos _pos;
    private double _defaultWidth;
    private double _defaultHeight;
    private double _designContentHeight;
    private bool _removing;
    private readonly bool _isBackdrop;
    private readonly Brush? _defaultCardBorder;

    private const double ResizeBorder = 8;
    private const double MinMeasureWidth = 80;

    // 中身の拡大率。ウィンドウサイズに合わせて文字などを大小させる。
    private const double MinContentScale = 0.35;
    private const double MaxContentScale = 5.0;
    private readonly ScaleTransform _contentScale = new(1, 1);

    private bool _dragging;
    private Point _dragStartMouse;
    private Dictionary<WidgetWindow, (double Left, double Top)> _dragOrigins = new();

    private ResizeEdge _resizeEdge;
    private Point _resizeStartMouse;
    private double _resizeStartLeft;
    private double _resizeStartTop;
    private double _resizeStartWidth;
    private double _resizeStartHeight;

    private enum ResizeEdge
    {
        None,
        Left,
        Right,
        Top,
        Bottom,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
    }

    public string Id => _instanceId;
    public WidgetDefinition Definition => _definition;
    public WidgetPos Pos => _pos;

    /// <summary>常に最背面へ固定するウィジェットか</summary>
    public bool IsBackdrop => _isBackdrop;

    public bool IsTopmostWindow
    {
        get
        {
            var helper = new WindowInteropHelper(this);
            if (helper.Handle == IntPtr.Zero) return false;
            return (NativeMethods.GetWindowLong(helper.Handle, NativeMethods.GWL_EXSTYLE) & NativeMethods.WS_EX_TOPMOST) != 0;
        }
    }

    /// <summary>設定一覧などに表示する名前（同じ種類の2つ目以降は番号付き）</summary>
    public string DisplayName
    {
        get
        {
            int hash = _instanceId.IndexOf('#');
            return hash < 0 ? _definition.Name : $"{_definition.Name} {_instanceId[(hash + 1)..]}";
        }
    }

    public double InitialWidth => _pos.Width > 0 ? _pos.Width : _defaultWidth;
    public double InitialHeight => _pos.Height > 0 ? _pos.Height : _defaultHeight;

    public WidgetWindow(WidgetManager manager, WidgetDefinition definition, string instanceId,
                        UserControl content, WidgetPos pos)
    {
        InitializeComponent();
        _manager = manager;
        _definition = definition;
        _instanceId = instanceId;
        _pos = pos;
        _defaultCardBorder = Card.BorderBrush;

        MinWidth = definition.MinWidth;
        MinHeight = definition.MinHeight;

        Host.Content = content;
        _isBackdrop = content is IWidgetBackdrop;

        // 単色ウィジェットなど、枠を持たず背景色だけで見せたいものはカードの装飾を外す
        if (content is IWidgetPlainChrome)
        {
            Card.Padding = new Thickness(0);
            Card.BorderThickness = new Thickness(0);
            Card.CornerRadius = new CornerRadius(0);
            EditOutline.RadiusX = 0;
            EditOutline.RadiusY = 0;
        }

        // 内容から既定の幅・高さを測る（幅は定義値ベース。中身が幅の自動調整に対応していれば広げる）
        _defaultWidth = definition.DefaultWidth;
        MeasureContent();

        // ウィジェット固有のメニューを先頭に差し込む
        if (content is IWidgetMenuProvider provider)
        {
            var items = provider.GetMenuItems().ToList();
            if (items.Count > 0)
            {
                int i = 0;
                foreach (var item in items) Menu.Items.Insert(i++, item);
                Menu.Items.Insert(i, new Separator { Style = (Style)FindResource("MenuSeparator") });
            }
        }

        ApplySize();
        ApplyAppearance();
        ApplyTopmost();
        LayoutModeItem.IsChecked = manager.LayoutMode;
        ApplyLayoutMode();

        ScaleHost.RenderTransform = _contentScale;
        SizeChanged += (_, _) => UpdateContentScale();
        UpdateContentScale();
    }

    public void ApplySettings()
    {
        ApplySize();
        ApplyPosition();
        ApplyAppearance();

        ApplyTopmost();
        LayoutModeItem.IsChecked = _manager.LayoutMode;
        ApplyLayoutMode();
    }

    /// <summary>最前面設定を反映する。最背面固定ウィジェットは常に通常ウィンドウにする。</summary>
    private void ApplyTopmost()
    {
        if (_isBackdrop)
        {
            _pos.Topmost = false;
            Topmost = false;
            TopmostItem.IsChecked = false;
            TopmostItem.IsEnabled = false;
            TopmostItem.ToolTip = "単色ウィジェットは常に最背面に固定されます";
            return;
        }

        Topmost = _pos.Topmost;
        TopmostItem.IsChecked = _pos.Topmost;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // ツールウィンドウ扱いにして、Win+D（デスクトップの表示）や Alt+Tab の対象外にする
        var helper = new WindowInteropHelper(this);
        int style = NativeMethods.GetWindowLong(helper.Handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(helper.Handle, NativeMethods.GWL_EXSTYLE,
            style | NativeMethods.WS_EX_TOOLWINDOW);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);

        if (WindowState != WindowState.Minimized) return;
        if (_removing || App.IsExiting || Application.Current.Dispatcher.HasShutdownStarted) return;

        // Win+D / Win+M などで最小化された場合は、フォーカスを奪わずにすぐ元へ戻す
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (WindowState != WindowState.Minimized) return;

            var helper = new WindowInteropHelper(this);
            NativeMethods.ShowWindow(helper.Handle, NativeMethods.SW_SHOWNOACTIVATE);
        }), DispatcherPriority.Send);
    }

    public void ApplySize()
    {
        Width = Math.Max(MinWidth, InitialWidth);
        Height = Math.Max(MinHeight, InitialHeight);
    }

    /// <summary>
    /// 中身の行数などが変わったときに再計測する（天気の表示日数の変更など）。
    /// サイズ未指定（既定サイズ）のウィンドウは中身に合わせて幅・高さを追従させる。
    /// </summary>
    public void RefreshContent()
    {
        MeasureContent();

        if (_pos.Width <= 0 || _pos.Height <= 0) ApplySize();
        UpdateContentScale();
    }

    private double ContentInsetX => Card.Padding.Left + Card.Padding.Right
                                    + Card.BorderThickness.Left + Card.BorderThickness.Right;

    private double ContentInsetY => Card.Padding.Top + Card.Padding.Bottom
                                    + Card.BorderThickness.Top + Card.BorderThickness.Bottom;

    /// <summary>中身が必要とするサイズを測り、既定の幅・高さを更新する。</summary>
    private void MeasureContent()
    {
        if (Host.Content is not FrameworkElement content) return;

        // 中身が幅の自動調整に対応している場合は、必要な幅まで広げる
        double width = _definition.DefaultWidth;
        if (content is IWidgetAutoWidth auto &&
            auto.PreferredContentWidth is double preferred && preferred > 0)
            width = Math.Max(width, preferred + ContentInsetX);
        _defaultWidth = width;

        // UserControl 自体は直前のレイアウト結果を保持していて、中身を差し替えた直後の
        // Measure では古いサイズが返ることがあるため、実際の中身（ルート要素）を測り直す。
        FrameworkElement target =
            content is UserControl { Content: FrameworkElement inner } ? inner : content;
        target.InvalidateMeasure();
        target.Measure(new Size(Math.Max(MinMeasureWidth, width - ContentInsetX), double.PositiveInfinity));
        _designContentHeight = Math.Max(1, target.DesiredSize.Height);
        _defaultHeight = Math.Max(_definition.DefaultHeight, _designContentHeight + ContentInsetY);
    }

    /// <summary>
    /// ウィンドウサイズに合わせて中身（文字・アイコン・バーなど）を拡大縮小する。
    /// 既定サイズを等倍とし、はみ出さないよう縦横のうち小さい方の比率に合わせる。
    /// </summary>
    private void UpdateContentScale()
    {
        double width = ActualWidth > 0 ? ActualWidth : Width;
        double height = ActualHeight > 0 ? ActualHeight : Height;
        if (double.IsNaN(width) || double.IsNaN(height) || width <= 0 || height <= 0) return;

        double availableWidth = Math.Max(1, width - ContentInsetX);
        double availableHeight = Math.Max(1, height - ContentInsetY);

        // 中身が本来必要とするサイズを等倍の基準にする
        double designWidth = Math.Max(1, _defaultWidth - ContentInsetX);
        double designHeight = _designContentHeight;

        double scale = Math.Min(availableWidth / designWidth, availableHeight / designHeight);
        scale = Math.Clamp(scale, MinContentScale, MaxContentScale);

        _contentScale.ScaleX = scale;
        _contentScale.ScaleY = scale;

        // 拡大後の見た目がウィンドウいっぱいになるよう、レイアウト上のサイズを逆算する
        ScaleHost.Width = availableWidth / scale;
        ScaleHost.Height = availableHeight / scale;
    }

    public void ApplyPosition()
    {
        Left = _manager.Settings.GroupLeft + _pos.X;
        Top = _manager.Settings.GroupTop + _pos.Y;
    }

    public void ApplyAppearance()
    {
        var color = ColorUtil.Parse(_pos.Background, ColorUtil.DefaultBackground);
        byte alpha = (byte)Math.Round(Math.Clamp(_pos.BackgroundOpacity, 0, 1) * 255);
        Card.Background = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));

        // 背景を完全に透明にしたときは縁も消し、画像など中身だけを見せる
        Card.BorderBrush = alpha == 0 ? Brushes.Transparent : _defaultCardBorder;
    }

    public void ApplyVisibility()
    {
        if (_pos.Visible)
        {
            ApplyPosition();
            if (!IsVisible) Show();
            if (_isBackdrop) SendToBack();
        }
        else
        {
            // レイアウト読み込みなどで非表示にされたウィンドウは、読み込み前に表示されていた場合も含めて確実に隠す
            SendToBack();
            if (IsVisible) Hide();

            // WPF 側の表示状態と実際の表示がずれていても消えるよう、ネイティブ側でも非表示にする
            var helper = new WindowInteropHelper(this);
            if (helper.Handle != IntPtr.Zero)
                NativeMethods.ShowWindow(helper.Handle, NativeMethods.SW_HIDE);
        }
    }

    /// <summary>
    /// Win+D（デスクトップの表示）などでデスクトップがウィジェットを覆ったとき、
    /// デスクトップ前面へ再表示する。フォーカスは奪わない。
    /// </summary>
    public void ShowOnDesktop()
    {
        if (_removing || !_pos.Visible) return;

        var helper = new WindowInteropHelper(this);
        IntPtr hwnd = helper.Handle;
        if (hwnd == IntPtr.Zero) return;

        if (_isBackdrop)
        {
            // 最背面固定ウィジェットは一時的な最前面化をせず、最背面のまま表示だけ戻す
            if (WindowState == WindowState.Minimized || !IsVisible)
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOWNOACTIVATE);
            SetBottomZOrder(showWindow: true);
            return;
        }

        // シェルに隠された／最小化された場合は、まずフォーカスを奪わずに表示へ戻す
        if (WindowState == WindowState.Minimized || !IsVisible)
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOWNOACTIVATE);

        // WPF の非表示オーナーが最下位にあると所有ウィンドウを最前面にできないため、
        // 先にオーナーを前面へ移動しておく（オーナーは非表示なので見た目には影響しない）。
        IntPtr owner = NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER);
        if (owner != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(owner, NativeMethods.HWND_TOP, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }

        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE
            | NativeMethods.SWP_SHOWWINDOW);
    }

    /// <summary>
    /// デスクトップ前面への再表示が必要か。
    /// ウィジェットが最小化・非表示、またはデスクトップ（Progman / WorkerW）に
    /// 覆われている場合だけ true になる。通常のデスクトップクリックでは
    /// ウィジェットが手前にあるため false になる。
    /// </summary>
    public bool NeedsDesktopRestore()
    {
        if (_removing || !_pos.Visible) return false;

        var helper = new WindowInteropHelper(this);
        IntPtr hwnd = helper.Handle;
        if (hwnd == IntPtr.Zero) return false;

        // 最小化・非表示なら、デスクトップに覆われているものとして扱う
        if (WindowState == WindowState.Minimized || !IsVisible) return true;

        if (!NativeMethods.GetWindowRect(hwnd, out var rect)) return false;

        var center = new NativeMethods.POINT
        {
            X = rect.Left + (rect.Right - rect.Left) / 2,
            Y = rect.Top + (rect.Bottom - rect.Top) / 2,
        };

        IntPtr atPoint = NativeMethods.WindowFromPoint(center);
        if (atPoint == IntPtr.Zero) return false;

        IntPtr root = NativeMethods.GetAncestor(atPoint, NativeMethods.GA_ROOT);
        return root != hwnd && NativeMethods.IsDesktopWindow(root);
    }

    /// <summary>デスクトップ前面表示用に一時的に付けた最前面状態を元に戻す。</summary>
    public void RestoreNormalZOrder()
    {
        if (_removing) return;

        // 最背面固定ウィジェットは、操作などで前面に出ても即座に最背面へ戻す
        if (_isBackdrop)
        {
            SendToBack();
            return;
        }

        if (_pos.Topmost || !IsTopmostWindow) return;

        var helper = new WindowInteropHelper(this);
        IntPtr hwnd = helper.Handle;
        if (hwnd == IntPtr.Zero) return;

        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_NOTOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    /// <summary>
    /// ウィジェットを通常ウィンドウの最背面へ送る。
    /// HWND_NOTOPMOST だけでは通常バンドの最前面に残ってしまうため、
    /// オーナーともども HWND_BOTTOM へ移動する（最前面設定は解除される）。
    /// </summary>
    public void SendToBack()
    {
        if (_removing || _pos.Topmost || !IsVisible) return;
        SetBottomZOrder(showWindow: false);
    }

    /// <summary>オーナーとウィンドウ本体を HWND_BOTTOM へ移動する。</summary>
    private void SetBottomZOrder(bool showWindow)
    {
        var helper = new WindowInteropHelper(this);
        IntPtr hwnd = helper.Handle;
        if (hwnd == IntPtr.Zero) return;

        uint flags = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE;
        if (showWindow) flags |= NativeMethods.SWP_SHOWWINDOW;

        // 所有ウィンドウはオーナーより上に表示されるため、オーナーも最背面へ送る
        IntPtr owner = NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER);
        if (owner != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(owner, NativeMethods.HWND_BOTTOM, 0, 0, 0, 0, flags);
        }

        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_BOTTOM, 0, 0, 0, 0, flags);
    }

    public void ApplyLayoutMode()
    {
        bool on = _manager.LayoutMode;
        EditOutline.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Card.Cursor = on ? Cursors.SizeAll : Cursors.Arrow;
        LayoutModeItem.IsChecked = on;
    }

    /// <summary>ウィジェット削除時に、閉じる操作を「非表示」にせず本当に閉じる</summary>
    public void CloseForRemoval()
    {
        _removing = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // アプリ終了時・削除時以外は「閉じる」ではなく「非表示」として扱う
        if (_removing || App.IsExiting || Application.Current.Dispatcher.HasShutdownStarted)
        {
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;

        if (!_manager.CanHide(Id))
        {
            MessageBox.Show("少なくとも1つのウィジェットは表示しておく必要があります。",
                "ウィジェット", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _pos.Visible = false;
        SendToBack();
        Hide();
        _manager.Save();
        _manager.NotifyVisibilityChanged(this);
    }

    #region ドラッグ

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;

        _dragging = true;
        _dragStartMouse = GetAbsoluteMousePosition(e.GetPosition(this));
        _dragOrigins = _manager.BeginDrag(this);
        Card.CaptureMouse();
        e.Handled = true;
    }

    private void Card_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;

        var current = GetAbsoluteMousePosition(e.GetPosition(this));
        WidgetManager.DragMove(_dragOrigins, current.X - _dragStartMouse.X, current.Y - _dragStartMouse.Y);
    }

    private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        EndDrag();
    }

    private void Card_LostMouseCapture(object sender, MouseEventArgs e)
    {
        EndDrag();
    }

    private void EndDrag()
    {
        if (!_dragging) return;
        _dragging = false;

        if (_dragOrigins.TryGetValue(this, out var origin))
        {
            double dx = Left - origin.Left;
            double dy = Top - origin.Top;
            if (Card.IsMouseCaptured) Card.ReleaseMouseCapture();
            _manager.EndDrag(this, _dragOrigins, dx, dy);
        }
        else if (Card.IsMouseCaptured)
        {
            Card.ReleaseMouseCapture();
        }

        _dragOrigins.Clear();
    }

    #endregion

    #region リサイズ

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);

        if (_resizeEdge != ResizeEdge.None)
        {
            var current = GetAbsoluteMousePosition(e.GetPosition(this));
            ResizeTo(current.X - _resizeStartMouse.X, current.Y - _resizeStartMouse.Y);
            e.Handled = true;
            return;
        }

        if (!_dragging)
            UpdateCursor(e.GetPosition(this));
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);

        if (e.ChangedButton != MouseButton.Left) return;

        var p = e.GetPosition(this);
        var edge = HitTestEdge(p);
        if (edge == ResizeEdge.None) return;

        _resizeEdge = edge;
        _resizeStartMouse = GetAbsoluteMousePosition(p);
        _resizeStartLeft = Left;
        _resizeStartTop = Top;
        _resizeStartWidth = double.IsNaN(Width) ? ActualWidth : Width;
        _resizeStartHeight = double.IsNaN(Height) ? ActualHeight : Height;

        if (!CaptureMouse())
        {
            _resizeEdge = ResizeEdge.None;
            return;
        }

        e.Handled = true;
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);

        if (_resizeEdge == ResizeEdge.None) return;

        EndResize();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);

        if (_resizeEdge != ResizeEdge.None)
            EndResize();
    }

    /// <summary>
    /// ウィンドウ内の座標を、DPI に依存しない画面座標（DIP）へ変換する。
    /// PointToScreen は物理ピクセルを返すため、高 DPI 環境でドラッグ量がずれる。
    /// </summary>
    private Point GetAbsoluteMousePosition(Point windowPoint) =>
        new(Left + windowPoint.X, Top + windowPoint.Y);

    private void ResizeTo(double dx, double dy)
    {
        double left = _resizeStartLeft;
        double top = _resizeStartTop;
        double width = _resizeStartWidth;
        double height = _resizeStartHeight;

        if (IsLeftEdge(_resizeEdge))
        {
            width = Math.Max(MinWidth, _resizeStartWidth - dx);
            left = _resizeStartLeft + (_resizeStartWidth - width);
        }
        else if (IsRightEdge(_resizeEdge))
        {
            width = Math.Max(MinWidth, _resizeStartWidth + dx);
        }

        if (IsTopEdge(_resizeEdge))
        {
            height = Math.Max(MinHeight, _resizeStartHeight - dy);
            top = _resizeStartTop + (_resizeStartHeight - height);
        }
        else if (IsBottomEdge(_resizeEdge))
        {
            height = Math.Max(MinHeight, _resizeStartHeight + dy);
        }

        Left = left;
        Top = top;
        Width = width;
        Height = height;
    }

    private void EndResize()
    {
        if (_resizeEdge == ResizeEdge.None) return;

        _resizeEdge = ResizeEdge.None;
        if (IsMouseCaptured) ReleaseMouseCapture();

        _manager.OnResized(this);
        Card.Cursor = _manager.LayoutMode ? Cursors.SizeAll : Cursors.Arrow;
    }

    private void UpdateCursor(Point p)
    {
        Card.Cursor = HitTestEdge(p) switch
        {
            ResizeEdge.Left or ResizeEdge.Right => Cursors.SizeWE,
            ResizeEdge.Top or ResizeEdge.Bottom => Cursors.SizeNS,
            ResizeEdge.TopLeft or ResizeEdge.BottomRight => Cursors.SizeNWSE,
            ResizeEdge.TopRight or ResizeEdge.BottomLeft => Cursors.SizeNESW,
            _ => _manager.LayoutMode ? Cursors.SizeAll : Cursors.Arrow,
        };
    }

    private ResizeEdge HitTestEdge(Point p)
    {
        if (p.X < 0 || p.Y < 0 || p.X > ActualWidth || p.Y > ActualHeight)
            return ResizeEdge.None;

        bool left = p.X <= ResizeBorder;
        bool right = p.X >= ActualWidth - ResizeBorder;
        bool top = p.Y <= ResizeBorder;
        bool bottom = p.Y >= ActualHeight - ResizeBorder;

        if (top && left) return ResizeEdge.TopLeft;
        if (top && right) return ResizeEdge.TopRight;
        if (bottom && left) return ResizeEdge.BottomLeft;
        if (bottom && right) return ResizeEdge.BottomRight;
        if (left) return ResizeEdge.Left;
        if (right) return ResizeEdge.Right;
        if (top) return ResizeEdge.Top;
        if (bottom) return ResizeEdge.Bottom;
        return ResizeEdge.None;
    }

    private static bool IsLeftEdge(ResizeEdge edge) =>
        edge is ResizeEdge.Left or ResizeEdge.TopLeft or ResizeEdge.BottomLeft;

    private static bool IsRightEdge(ResizeEdge edge) =>
        edge is ResizeEdge.Right or ResizeEdge.TopRight or ResizeEdge.BottomRight;

    private static bool IsTopEdge(ResizeEdge edge) =>
        edge is ResizeEdge.Top or ResizeEdge.TopLeft or ResizeEdge.TopRight;

    private static bool IsBottomEdge(ResizeEdge edge) =>
        edge is ResizeEdge.Bottom or ResizeEdge.BottomLeft or ResizeEdge.BottomRight;

    #endregion

    #region メニュー

    private void LayoutMode_Click(object sender, RoutedEventArgs e)
    {
        _manager.SetLayoutMode(LayoutModeItem.IsChecked);
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        _manager.OpenSettings();
    }

    private void SaveLayout_Click(object sender, RoutedEventArgs e)
    {
        LayoutDialogs.Save(this, _manager);
    }

    private void LoadLayout_Click(object sender, RoutedEventArgs e)
    {
        LayoutDialogs.Load(this, _manager);
    }

    private void Topmost_Click(object sender, RoutedEventArgs e)
    {
        if (_isBackdrop)
        {
            TopmostItem.IsChecked = false;
            return;
        }

        _pos.Topmost = TopmostItem.IsChecked;
        Topmost = _pos.Topmost;
        _manager.Save();
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        App.IsExiting = true;
        _manager.Save();
        Application.Current.Shutdown();
    }

    #endregion
}
