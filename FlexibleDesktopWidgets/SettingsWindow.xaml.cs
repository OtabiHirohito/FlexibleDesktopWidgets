using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DesktopWidgets;

public partial class SettingsWindow : Window
{
    private static readonly Color[] Palette =
    {
        ColorUtil.DefaultBackground, Color.FromRgb(0x11, 0x11, 0x18),
        Color.FromRgb(0x2D, 0x2D, 0x44), Color.FromRgb(0x2B, 0x1B, 0x1B),
        Color.FromRgb(0x1B, 0x2B, 0x1B), Color.FromRgb(0x1B, 0x22, 0x2B),
        Color.FromRgb(0x4C, 0x8D, 0xFF), Color.FromRgb(0x4C, 0xD9, 0x7B),
        Color.FromRgb(0xFF, 0xB3, 0x47), Color.FromRgb(0xFF, 0x5C, 0x5C),
        Color.FromRgb(0x9B, 0x7B, 0xFF), Color.FromRgb(0x00, 0x00, 0x00),
    };

    private readonly WidgetManager _manager;
    private readonly AppSettings _snapshot;
    private readonly Dictionary<string, CheckBox> _checks = new();
    private bool _suppressVisibility;
    private bool _suppressMonitor;

    public SettingsWindow(WidgetManager manager)
    {
        InitializeComponent();
        _manager = manager;

        // 「保存せずに閉じる」で戻せるよう、開いた時点の状態を控えておく
        _snapshot = SettingsStore.Clone(manager.Settings);

        BuildRows();
        BuildMonitorBar();
        UpdateLayoutModeButton();

        _manager.LayoutModeChanged += UpdateLayoutModeButton;
        _manager.VisibilityChanged += OnVisibilityChanged;
        _manager.LayoutChanged += OnLayoutChanged;
        _manager.MonitorSetupChanged += OnMonitorSetupChanged;
        Closed += (_, _) =>
        {
            _manager.LayoutModeChanged -= UpdateLayoutModeButton;
            _manager.VisibilityChanged -= OnVisibilityChanged;
            _manager.LayoutChanged -= OnLayoutChanged;
            _manager.MonitorSetupChanged -= OnMonitorSetupChanged;
            if (_manager.LayoutMode) _manager.SetLayoutMode(false);
        };
    }

    #region 行の生成

    private void BuildRows()
    {
        RowsPanel.Children.Clear();
        _checks.Clear();

        foreach (var w in _manager.Windows)
            RowsPanel.Children.Add(CreateRow(w));
    }

    private FrameworkElement CreateRow(WidgetWindow w)
    {
        var row = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 6),
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

        // 表示 / 非表示
        var check = new CheckBox
        {
            IsChecked = w.Pos.Visible,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "このウィジェットを表示する",
        };
        check.Checked += (_, _) =>
        {
            if (_suppressVisibility) return;
            _manager.SetVisible(w.Id, true);
        };
        check.Unchecked += (_, _) =>
        {
            if (_suppressVisibility) return;
            if (!_manager.SetVisible(w.Id, false))
            {
                _suppressVisibility = true;
                check.IsChecked = true;
                _suppressVisibility = false;
                MessageBox.Show(this,
                    "少なくとも1つのウィジェットは表示しておく必要があります。",
                    "ウィジェット設定", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        };
        Grid.SetColumn(check, 0);
        grid.Children.Add(check);
        _checks[w.Id] = check;

        // 名前
        var name = new TextBlock
        {
            Text = w.DisplayName,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);

        // 背景色
        var colorPanel = CreateColorEditor(w);
        Grid.SetColumn(colorPanel, 2);
        grid.Children.Add(colorPanel);

        // 背景の不透明度
        var opacityPanel = CreateOpacityEditor(w);
        Grid.SetColumn(opacityPanel, 3);
        grid.Children.Add(opacityPanel);

        // 削除
        var remove = CreateRemoveButton(w);
        Grid.SetColumn(remove, 4);
        grid.Children.Add(remove);

        row.Child = grid;
        return row;
    }

    private FrameworkElement CreateColorEditor(WidgetWindow w)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
        };

        var swatch = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(6),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 6, 0),
        };

        var hex = new TextBox
        {
            Width = 104,
            Text = w.Pos.Background,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 2, 4, 2),
            ToolTip = "#RRGGBB 形式、または R,G,B（例: 255, 128, 0）で入力",
        };

        var paletteButton = new Button
        {
            Content = "…",
            Width = 28,
            Height = 26,
            Margin = new Thickness(4, 0, 0, 0),
            Style = (Style)FindResource("FlatButton"),
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            ToolTip = "色を選択",
        };

        void ApplyColor(string value)
        {
            var c = ColorUtil.Parse(value, ColorUtil.DefaultBackground);
            w.Pos.Background = ColorUtil.ToHex(c);
            hex.Text = w.Pos.Background;
            swatch.Background = new SolidColorBrush(c);
            _manager.SetAppearance(w.Id);
        }

        swatch.Background = new SolidColorBrush(ColorUtil.Parse(w.Pos.Background, ColorUtil.DefaultBackground));
        hex.LostFocus += (_, _) => ApplyColor(hex.Text);
        hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ApplyColor(hex.Text);
                e.Handled = true;
            }
        };
        paletteButton.Click += (_, _) => ShowPalette(paletteButton, hex, ApplyColor);

        panel.Children.Add(swatch);
        panel.Children.Add(hex);
        panel.Children.Add(paletteButton);
        return panel;
    }

    private FrameworkElement CreateOpacityEditor(WidgetWindow w)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
        };

        var slider = new Slider
        {
            Width = 110,
            Minimum = 0,
            Maximum = 100,
            Value = Math.Clamp(w.Pos.BackgroundOpacity, 0, 1) * 100,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var label = new TextBlock
        {
            Width = 40,
            Text = $"{slider.Value:F0}%",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Right,
            Margin = new Thickness(6, 0, 0, 0),
        };

        slider.ValueChanged += (_, _) =>
        {
            w.Pos.BackgroundOpacity = slider.Value / 100.0;
            label.Text = $"{slider.Value:F0}%";
            _manager.SetAppearance(w.Id);
        };

        panel.Children.Add(slider);
        panel.Children.Add(label);
        return panel;
    }

    private FrameworkElement CreateRemoveButton(WidgetWindow w)
    {
        var remove = new Button
        {
            Content = "✕",
            Width = 28,
            Height = 26,
            Style = (Style)FindResource("FlatButton"),
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            ToolTip = "このウィジェットを削除",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        remove.Click += (_, _) => RemoveWidget(w);
        return remove;
    }

    private void OnVisibilityChanged(string id, bool visible)
    {
        if (!_checks.TryGetValue(id, out var check)) return;

        _suppressVisibility = true;
        check.IsChecked = visible;
        _suppressVisibility = false;
    }

    private void OnLayoutChanged()
    {
        // 読み込んだレイアウトの色・不透明度・表示状態を一覧へ反映する
        BuildRows();
    }

    #endregion

    #region モニタ別レイアウト

    private static readonly MonitorOrientation[] OrientationValues =
    {
        MonitorOrientation.Any,
        MonitorOrientation.Above,
        MonitorOrientation.Below,
        MonitorOrientation.Left,
        MonitorOrientation.Right,
    };

    private static string OrientationLabel(MonitorOrientation orientation) => orientation switch
    {
        MonitorOrientation.Above => "上に拡張",
        MonitorOrientation.Below => "下に拡張",
        MonitorOrientation.Left => "左に拡張",
        MonitorOrientation.Right => "右に拡張",
        _ => "向き問わない",
    };

    private MonitorOrientation SelectedMonitorOrientation =>
        MonitorOrientationCombo.SelectedIndex >= 0
        && MonitorOrientationCombo.SelectedIndex < OrientationValues.Length
            ? OrientationValues[MonitorOrientationCombo.SelectedIndex]
            : MonitorOrientation.Any;

    /// <summary>枚数・向きの選択肢を作り、現在の構成を選んでおく</summary>
    private void BuildMonitorBar()
    {
        int max = Math.Max(MonitorUtil.MaxCount, _manager.MonitorCount);

        _suppressMonitor = true;
        MonitorCountCombo.Items.Clear();
        for (int i = 1; i <= max; i++)
            MonitorCountCombo.Items.Add($"{i}枚");
        MonitorCountCombo.SelectedIndex = Math.Clamp(_manager.MonitorCount - 1, 0, max - 1);

        int orientationIndex = MonitorOrientationCombo.SelectedIndex;
        MonitorOrientationCombo.Items.Clear();
        foreach (var orientation in OrientationValues)
            MonitorOrientationCombo.Items.Add(OrientationLabel(orientation));
        MonitorOrientationCombo.SelectedIndex = orientationIndex >= 0
            ? Math.Min(orientationIndex, OrientationValues.Length - 1)
            : Math.Max(0, Array.IndexOf(OrientationValues, _manager.MonitorOrientation));
        _suppressMonitor = false;

        UpdateMonitorBar();
    }

    private void UpdateMonitorBar()
    {
        if (AutoMonitorCheck == null) return;

        int currentCount = _manager.MonitorCount;
        var currentOrientation = _manager.MonitorOrientation;
        int selectedCount = MonitorCountCombo.SelectedIndex + 1;
        var selectedOrientation = SelectedMonitorOrientation;
        string selectedKey = MonitorLayoutKey.Make(selectedCount, selectedOrientation);

        _suppressMonitor = true;
        AutoMonitorCheck.IsChecked = _manager.Settings.AutoLayoutByMonitor;
        _suppressMonitor = false;

        int registeredCount = _manager.MonitorLayoutFiles.Keys
            .Count(k => MonitorLayoutKey.TryParse(k, out _, out _));
        MonitorStatusText.Text =
            $"現在 {currentCount} 枚（{OrientationLabel(currentOrientation)}） / 登録 {registeredCount} 件";
        MonitorHintText.Opacity = _manager.Settings.AutoLayoutByMonitor ? 1 : 0.5;

        bool has = selectedCount >= 1 && _manager.MonitorLayoutFiles.ContainsKey(selectedKey);
        ApplyMonitorButton.IsEnabled = has;
        RemoveMonitorButton.IsEnabled = has;
        ApplyMonitorButton.Opacity = has ? 1 : 0.4;
        RemoveMonitorButton.Opacity = has ? 1 : 0.4;

        RebuildMonitorLayoutList(currentCount, currentOrientation, selectedCount, selectedOrientation);
    }

    /// <summary>
    /// 「枚数・向き → レイアウトファイル」を一覧に表示する。
    /// 未登録の組み合わせも「未登録」として並べ、常にリストが見えるようにする。
    /// </summary>
    private void RebuildMonitorLayoutList(
        int currentCount, MonitorOrientation currentOrientation,
        int selectedCount, MonitorOrientation selectedOrientation)
    {
        bool previous = _suppressMonitor;
        _suppressMonitor = true;

        // 登録済みの組み合わせに加えて、現在の構成と選択中の構成も必ず行として出す
        var setups = new SortedSet<(int Count, MonitorOrientation Orientation)>();
        foreach (string key in _manager.MonitorLayoutFiles.Keys)
        {
            if (MonitorLayoutKey.TryParse(key, out int count, out var orientation))
                setups.Add((count, orientation));
        }
        setups.Add((currentCount, currentOrientation));
        if (selectedCount >= 1) setups.Add((selectedCount, selectedOrientation));

        string currentExactKey = MonitorLayoutKey.Make(currentCount, currentOrientation);
        bool hasExactForCurrent = _manager.MonitorLayoutFiles.ContainsKey(currentExactKey);

        var entries = setups
            .OrderBy(s => s.Count)
            .ThenBy(s => (int)s.Orientation)
            .Select(s =>
            {
                string key = MonitorLayoutKey.Make(s.Count, s.Orientation);
                _manager.MonitorLayoutFiles.TryGetValue(key, out string? path);

                bool isCurrent = s.Count == currentCount
                    && (s.Orientation == currentOrientation
                        || (s.Orientation == MonitorOrientation.Any && !hasExactForCurrent));

                return new MonitorLayoutEntry(s.Count, s.Orientation, path, isCurrent);
            })
            .ToList();

        MonitorLayoutList.ItemsSource = entries;
        MonitorLayoutList.SelectedItem = entries.FirstOrDefault(e =>
            e.Count == selectedCount && e.Orientation == selectedOrientation);
        MonitorLayoutList.Visibility = Visibility.Visible;
        MonitorEmptyText.Visibility = Visibility.Visible;

        _suppressMonitor = previous;
    }

    private void MonitorLayout_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressMonitor) return;
        if (MonitorLayoutList.SelectedItem is not MonitorLayoutEntry entry) return;

        _suppressMonitor = true;
        int index = entry.Count - 1;
        if (index >= 0 && index < MonitorCountCombo.Items.Count)
            MonitorCountCombo.SelectedIndex = index;

        int orientationIndex = Array.IndexOf(OrientationValues, entry.Orientation);
        if (orientationIndex >= 0 && orientationIndex < MonitorOrientationCombo.Items.Count)
            MonitorOrientationCombo.SelectedIndex = orientationIndex;
        _suppressMonitor = false;

        UpdateMonitorBar();
    }

    /// <summary>一覧1行分（枚数・向きと登録ファイル）</summary>
    private sealed class MonitorLayoutEntry
    {
        public MonitorLayoutEntry(int count, MonitorOrientation orientation, string? path, bool isCurrent)
        {
            Count = count;
            Orientation = orientation;
            FullPath = path ?? "";
            Registered = !string.IsNullOrWhiteSpace(path);
            Missing = Registered && !File.Exists(path);

            CountLabel = $"{count}枚・{OrientationLabel(orientation)}";
            if (!Registered)
            {
                FileLabel = "未登録" + (isCurrent ? "（現在）" : "");
            }
            else
            {
                string name = Path.GetFileName(path!);
                if (string.IsNullOrEmpty(name)) name = path!;

                FileLabel = name
                    + (Missing ? "（見つかりません）" : "")
                    + (isCurrent ? "（現在）" : "");
            }
        }

        public int Count { get; }
        public MonitorOrientation Orientation { get; }
        public string CountLabel { get; }
        public string FileLabel { get; }
        public string FullPath { get; }
        public bool Registered { get; }
        public bool Missing { get; }
    }

    private void OnMonitorSetupChanged()
    {
        // 枚数が増えて選択肢が足りなくなったら作り直す
        int needed = Math.Max(MonitorUtil.MaxCount, _manager.MonitorCount);
        if (MonitorCountCombo.Items.Count != needed)
            BuildMonitorBar();
        else
            UpdateMonitorBar();
    }

    private void AutoMonitor_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressMonitor) return;
        _manager.SetAutoLayoutByMonitor(AutoMonitorCheck.IsChecked == true);
        UpdateMonitorBar();
    }

    private void MonitorCount_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressMonitor) return;
        UpdateMonitorBar();
    }

    private void MonitorOrientation_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressMonitor) return;
        UpdateMonitorBar();
    }

    private void RegisterMonitor_Click(object sender, RoutedEventArgs e)
    {
        int count = MonitorCountCombo.SelectedIndex + 1;
        if (count < 1) return;
        var orientation = SelectedMonitorOrientation;

        string? path = LayoutDialogs.ChooseFile(this);
        if (path == null) return;

        // 選んだファイルがレイアウトファイルとして読めるか確認する
        try
        {
            LayoutStore.Load(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                $"このファイルはレイアウトファイルとして読み込めません。\n\n{ex.Message}",
                "モニタ別レイアウト", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _manager.RegisterMonitorLayoutFile(count, orientation, path);
        UpdateMonitorBar();
    }

    private void ApplyMonitor_Click(object sender, RoutedEventArgs e)
    {
        int count = MonitorCountCombo.SelectedIndex + 1;
        if (count < 1) return;
        var orientation = SelectedMonitorOrientation;

        if (_manager.ApplyMonitorLayout(count, orientation))
            BuildRows();
        else
            MessageBox.Show(this,
                "登録したレイアウトを適用できませんでした。\n" +
                "ファイルが移動・削除されていないか、現在のウィジェットと一致する項目があるか確認してください。",
                "モニタ別レイアウト", MessageBoxButton.OK, MessageBoxImage.Warning);

        UpdateMonitorBar();
    }

    private void RemoveMonitor_Click(object sender, RoutedEventArgs e)
    {
        int count = MonitorCountCombo.SelectedIndex + 1;
        if (count < 1) return;
        var orientation = SelectedMonitorOrientation;

        var result = MessageBox.Show(this,
            $"{count}枚（{OrientationLabel(orientation)}）のときのレイアウト登録を解除しますか？\n（レイアウトファイル自体は削除されません）",
            "モニタ別レイアウト", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        _manager.RemoveMonitorLayout(count, orientation);
        UpdateMonitorBar();
    }

    #endregion

    #region ウィジェットの追加・削除

    private void AddWidget_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = (UIElement)sender,
            Placement = PlacementMode.Bottom,
        };

        foreach (var def in WidgetRegistry.All)
        {
            var item = new MenuItem { Header = def.Name };
            item.Click += (_, _) =>
            {
                _manager.AddWidget(def.Id);
                BuildRows();
            };
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    private void RemoveWidget(WidgetWindow w)
    {
        var result = MessageBox.Show(this,
            $"「{w.DisplayName}」を削除しますか？\nこのウィジェットの設定（背景色・固有の設定など）も削除されます。",
            "ウィジェットを削除", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        if (!_manager.RemoveWidget(w.Id))
        {
            MessageBox.Show(this,
                "表示中のウィジェットをすべて削除することはできません。\n少なくとも1つは表示しておいてください。",
                "ウィジェットを削除", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        BuildRows();
    }

    #endregion

    #region 色パレット

    private void ShowPalette(FrameworkElement target, TextBox hex, Action<string> apply)
    {
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
        };

        var panel = new WrapPanel { Width = 196 };

        foreach (var color in Palette)
        {
            string value = ColorUtil.ToHex(color);

            var swatch = new Border
            {
                Width = 26,
                Height = 26,
                Margin = new Thickness(2),
                Background = new SolidColorBrush(color),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Cursor = Cursors.Hand,
                ToolTip = value,
            };

            swatch.MouseLeftButtonUp += (_, _) =>
            {
                hex.Text = value;
                apply(value);
                popup.IsOpen = false;
            };

            panel.Children.Add(swatch);
        }

        popup.Child = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x25, 0x25, 0x3A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8),
            Child = panel,
        };

        popup.IsOpen = true;
    }

    #endregion

    #region フッター操作

    private void UpdateLayoutModeButton()
    {
        LayoutModeButton.Content = _manager.LayoutMode ? "レイアウト編集を終了" : "レイアウト編集モード";
        LayoutModeButton.Background = new SolidColorBrush(_manager.LayoutMode
            ? Color.FromArgb(0x55, 0xFF, 0xB3, 0x47)
            : Color.FromArgb(0x33, 0x4C, 0x8D, 0xFF));
    }

    private void LayoutMode_Click(object sender, RoutedEventArgs e)
    {
        _manager.SetLayoutMode(!_manager.LayoutMode);
    }

    private void ResetLayout_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(this,
            "すべてのウィジェットの位置とサイズを初期状態に戻します。よろしいですか？",
            "初期配置に戻す", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        _manager.ResetLayout();
        BuildRows();
    }

    private void SaveClose_Click(object sender, RoutedEventArgs e)
    {
        _manager.Save();
        Close();
    }

    private void SaveLayout_Click(object sender, RoutedEventArgs e)
    {
        LayoutDialogs.Save(this, _manager);
    }

    private void LoadLayout_Click(object sender, RoutedEventArgs e)
    {
        LayoutDialogs.Load(this, _manager);
    }

    /// <summary>タイトルバーの ✕。変更内容を保存して閉じる（破棄するときは「保存せずに閉じる」）</summary>
    private void Close_Click(object sender, RoutedEventArgs e) => SaveClose_Click(sender, e);

    /// <summary>この画面で変更した内容を破棄して閉じる</summary>
    private void DiscardClose_Click(object sender, RoutedEventArgs e)
    {
        _manager.RevertTo(_snapshot);
        Close();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        WindowChrome.Drag(this, e);

    #endregion
}
