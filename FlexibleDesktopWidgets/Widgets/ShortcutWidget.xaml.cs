using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DesktopWidgets;

public partial class ShortcutWidget : UserControl, IWidgetMenuProvider
{
    private readonly WidgetPos _pos;

    private List<ShortcutItem> Shortcuts => _pos.Shortcuts ??= new();

    public ShortcutWidget(string id)
    {
        InitializeComponent();
        _pos = App.Settings.Get(id);
        AllowDrop = true;
        PreviewDragOver += OnPreviewDragOver;
        PreviewDrop += OnPreviewDrop;
        PreviewDragLeave += OnPreviewDragLeave;
        Rebuild();
    }

    public IEnumerable<Control> GetMenuItems() => CreateAddItems();

    /// <summary>追加用のメニュー項目。ウィジェット本体・各ショートカット・＋ボタンで共通に使う。</summary>
    private Control[] CreateAddItems()
    {
        var addFile = new MenuItem { Header = "ファイル/アプリを追加…" };
        addFile.Click += (_, _) => ChooseFiles();

        var addFolder = new MenuItem { Header = "フォルダを追加…" };
        addFolder.Click += (_, _) => ChooseFolders();

        var addUrl = new MenuItem { Header = "クリップボードのURLを追加" };
        addUrl.Click += (_, _) => AddClipboardUrls();

        return new Control[] { addFile, addFolder, addUrl };
    }

    private void ChooseFiles()
    {
        var dlg = new OpenFileDialog
        {
            Title = "追加するファイルを選択（複数選択できます）",
            Multiselect = true,
            DereferenceLinks = false,
        };

        if (dlg.ShowDialog() != true) return;

        foreach (var f in dlg.FileNames) AddItem(f);
        Commit();
    }

    private void ChooseFolders()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "追加するフォルダを選択（複数選択できます）",
            Multiselect = true,
        };

        if (dlg.ShowDialog() != true) return;

        foreach (var f in dlg.FolderNames) AddItem(f);
        Commit();
    }

    /// <summary>クリップボードのURLを追加する。複数行・スペース区切りのURLもまとめて登録できる。</summary>
    private void AddClipboardUrls()
    {
        string text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
        var urls = SplitUrls(text)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (urls.Count == 0)
        {
            MessageBox.Show(
                "クリップボードにURL（http/https）がありません。\n複数行のURLもまとめて追加できます。",
                "URLを追加");
            return;
        }

        foreach (var url in urls) AddItem(url);
        Commit();
    }

    private void OnPreviewDragOver(object sender, DragEventArgs e)
    {
        // ウィジェット内のショートカットを並び替えるドラッグ
        if (e.Data.GetDataPresent(ReorderFormat))
        {
            int index = GetInsertionIndex(e.GetPosition(Items));
            ShowInsertMarker(index);
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
            return;
        }

        bool canDrop = e.Data.GetDataPresent(DataFormats.FileDrop)
                       || e.Data.GetDataPresent(DataFormats.UnicodeText);
        e.Effects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnPreviewDragLeave(object sender, DragEventArgs e)
    {
        // ウィジェットの外へ出たら挿入位置マーカーを消す
        var p = e.GetPosition(this);
        if (p.X < 0 || p.Y < 0 || p.X > ActualWidth || p.Y > ActualHeight)
            HideInsertMarker();
    }

    private void OnPreviewDrop(object sender, DragEventArgs e)
    {
        HideInsertMarker();

        // ウィジェット内での並び替え
        if (e.Data.GetDataPresent(ReorderFormat) &&
            e.Data.GetData(ReorderFormat) is string fromText &&
            int.TryParse(fromText, out int from))
        {
            int insertBefore = GetInsertionIndex(e.GetPosition(Items));
            if (MoveShortcut(from, insertBefore))
                Commit(scrollToEnd: false);
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
            return;
        }

        bool changed = false;

        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (var f in files) changed |= AddItem(f);
        }
        else if (e.Data.GetDataPresent(DataFormats.UnicodeText) &&
                 e.Data.GetData(DataFormats.UnicodeText) is string text)
        {
            foreach (var url in SplitUrls(text)) changed |= AddItem(url);
        }

        if (changed) Commit();
        e.Handled = true;
    }

    private static IEnumerable<string> SplitUrls(string text) =>
        text.Split(new[] { '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(IsUrl);

    private static bool IsUrl(string s) =>
        Uri.TryCreate(s, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    private bool AddItem(string path)
    {
        if (Shortcuts.Any(s => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase))) return false;

        string name;
        if (IsUrl(path)) name = new Uri(path).Host;
        else if (Directory.Exists(path)) name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        else name = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrEmpty(name)) name = path;

        Shortcuts.Add(new ShortcutItem { Path = path, Name = name });
        return true;
    }

    private const string ReorderFormat = "DesktopWidgets.ShortcutReorder";

    private void Commit(bool scrollToEnd = true)
    {
        SettingsStore.Save(App.Settings);
        Rebuild(scrollToEnd);
    }

    private void Rebuild(bool scrollToEnd = false)
    {
        double verticalOffset = Scroller.VerticalOffset;
        double horizontalOffset = Scroller.HorizontalOffset;

        Items.Children.Clear();
        HideInsertMarker();
        Hint.Visibility = Shortcuts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var sc in Shortcuts) Items.Children.Add(CreateButton(sc));

        if (scrollToEnd)
        {
            Dispatcher.BeginInvoke(new Action(() => Scroller.ScrollToEnd()));
        }
        else
        {
            // 並び替えや削除ではスクロール位置を保つ
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Scroller.ScrollToVerticalOffset(verticalOffset);
                Scroller.ScrollToHorizontalOffset(horizontalOffset);
            }));
        }
    }

    private Button CreateButton(ShortcutItem sc)
    {
        UIElement icon;
        var src = IsUrl(sc.Path) ? null : GetIcon(sc.Path);
        if (src != null)
            icon = new Image { Source = src, Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Center };
        else
            icon = new TextBlock
            {
                Text = IsUrl(sc.Path) ? "🌐" : Directory.Exists(sc.Path) ? "📁" : "📄",
                FontSize = 28,
                HorizontalAlignment = HorizontalAlignment.Center,
            };

        var label = new TextBlock
        {
            Text = sc.Name,
            FontSize = 11,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 4, 0, 0),
        };

        var panel = new StackPanel { Width = 54, AllowDrop = true };
        panel.Children.Add(icon);
        panel.Children.Add(label);

        // アイコンの上で右クリックしても「追加」を選べるようにする
        var menu = new ContextMenu();
        foreach (var item in CreateAddItems()) menu.Items.Add(item);
        menu.Items.Add(new Separator { Style = (Style)FindResource("MenuSeparator") });

        var reorder = CreateReorderMenu(sc);
        if (reorder != null) menu.Items.Add(reorder);

        var remove = new MenuItem { Header = "削除" };
        remove.Click += (_, _) => { Shortcuts.Remove(sc); Commit(scrollToEnd: false); };
        menu.Items.Add(remove);

        var btn = new Button
        {
            Content = panel,
            Style = (Style)FindResource("FlatButton"),
            Padding = new Thickness(4),
            Margin = new Thickness(2),
            ToolTip = sc.Path + "\n（ドラッグで並び替え）",
            ContextMenu = menu,
            AllowDrop = true,
        };

        // ドラッグ＆ドロップで並び替え（クリックは従来どおり起動）
        bool armed = false;
        bool dragged = false;
        Point dragStart = default;

        btn.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left) return;
            armed = true;
            dragged = false;
            dragStart = e.GetPosition(this);
        };

        btn.PreviewMouseMove += (_, e) =>
        {
            if (!armed || e.LeftButton != MouseButtonState.Pressed) return;

            var p = e.GetPosition(this);
            if (Math.Abs(p.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(p.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            armed = false;
            dragged = true;

            int index = Shortcuts.IndexOf(sc);
            if (index < 0) return;

            btn.Opacity = 0.4;
            try
            {
                DragDrop.DoDragDrop(btn, new DataObject(ReorderFormat, index.ToString()), DragDropEffects.Move);
            }
            finally
            {
                btn.Opacity = 1.0;
                HideInsertMarker();
            }
        };

        btn.PreviewMouseLeftButtonUp += (_, _) => armed = false;

        btn.Click += (_, _) =>
        {
            if (dragged)
            {
                dragged = false;
                return;
            }
            Launch(sc);
        };
        return btn;
    }

    /// <summary>右クリックメニュー用の「並び替え」サブメニュー。2個以上あるときだけ返す。</summary>
    private MenuItem? CreateReorderMenu(ShortcutItem sc)
    {
        int count = Shortcuts.Count;
        if (count <= 1) return null;

        int index = Shortcuts.IndexOf(sc);
        var menu = new MenuItem { Header = "並び替え" };

        MenuItem AddMove(string header, int target)
        {
            var item = new MenuItem
            {
                Header = header,
                IsEnabled = index >= 0 && target >= 0 && target < count && target != index,
            };
            item.Click += (_, _) =>
            {
                if (MoveShortcutToIndex(index, target)) Commit(scrollToEnd: false);
            };
            return item;
        }

        menu.Items.Add(AddMove("先頭へ移動", 0));
        menu.Items.Add(AddMove("1つ前へ移動", index - 1));
        menu.Items.Add(AddMove("1つ後ろへ移動", index + 1));
        menu.Items.Add(AddMove("末尾へ移動", count - 1));
        return menu;
    }

    /// <summary>from の位置のショートカットを、元の並びの insertBefore の位置へ移動する。</summary>
    private bool MoveShortcut(int from, int insertBefore)
    {
        int count = Shortcuts.Count;
        if (from < 0 || from >= count) return false;

        insertBefore = Math.Clamp(insertBefore, 0, count);
        if (from < insertBefore) insertBefore--;
        if (insertBefore == from) return false;

        var item = Shortcuts[from];
        Shortcuts.RemoveAt(from);
        Shortcuts.Insert(Math.Clamp(insertBefore, 0, Shortcuts.Count), item);
        return true;
    }

    /// <summary>from の位置のショートカットを、取り除いた後の並びで to の位置へ移動する。</summary>
    private bool MoveShortcutToIndex(int from, int to)
    {
        int count = Shortcuts.Count;
        if (from < 0 || from >= count || to < 0 || to >= count) return false;
        if (from == to) return false;
        return MoveShortcut(from, to < from ? to : to + 1);
    }

    private static Rect GetBounds(FrameworkElement element, UIElement relativeTo)
    {
        var p = element.TranslatePoint(new Point(0, 0), relativeTo);
        return new Rect(p.X, p.Y, element.ActualWidth, element.ActualHeight);
    }

    /// <summary>ドロップ位置から、ショートカット一覧のどの位置へ挿入するかを求める。</summary>
    private int GetInsertionIndex(Point p)
    {
        int count = Shortcuts.Count;
        if (count == 0) return 0;

        var rects = new Rect[count];
        for (int i = 0; i < count && i < Items.Children.Count; i++)
        {
            if (Items.Children[i] is not FrameworkElement fe) return count;
            rects[i] = GetBounds(fe, Items);
        }

        // WrapPanel は行優先で並ぶため、ポインタYに最も近い行を選んでからX位置で挿入位置を決める
        int bestRowStart = 0, bestRowEnd = count;
        double bestRowDistance = double.MaxValue;
        for (int i = 0; i < count;)
        {
            int start = i;
            double top = rects[start].Top;
            double bottom = rects[start].Bottom;
            int end = start + 1;
            while (end < count && Math.Abs(rects[end].Top - top) < 1)
            {
                bottom = Math.Max(bottom, rects[end].Bottom);
                end++;
            }

            double dy = p.Y < top ? top - p.Y : p.Y > bottom ? p.Y - bottom : 0;
            if (dy < bestRowDistance)
            {
                bestRowDistance = dy;
                bestRowStart = start;
                bestRowEnd = end;
            }
            i = end;
        }

        for (int i = bestRowStart; i < bestRowEnd; i++)
        {
            var b = rects[i];
            if (p.X < b.Left + b.Width / 2) return i;
        }
        return bestRowEnd;
    }

    /// <summary>ドラッグ中の挿入位置に縦線マーカーを表示する。</summary>
    private void ShowInsertMarker(int index)
    {
        int count = Shortcuts.Count;
        if (count == 0) { HideInsertMarker(); return; }

        index = Math.Clamp(index, 0, count);
        FrameworkElement? left = index > 0 ? Items.Children[index - 1] as FrameworkElement : null;
        FrameworkElement? right = index < count ? Items.Children[index] as FrameworkElement : null;

        double x, top, bottom;
        if (left != null && right != null)
        {
            var l = GetBounds(left, this);
            var r = GetBounds(right, this);
            if (Math.Abs(l.Top - r.Top) < 1)
            {
                x = (l.Right + r.Left) / 2;
                top = l.Top;
                bottom = l.Bottom;
            }
            else
            {
                // 行の折り返し位置は次の行の先頭の左側に出す
                x = r.Left - 2;
                top = r.Top;
                bottom = r.Bottom;
            }
        }
        else if (left != null)
        {
            var l = GetBounds(left, this);
            x = l.Right + 2;
            top = l.Top;
            bottom = l.Bottom;
        }
        else
        {
            var r = GetBounds(right!, this);
            x = r.Left - 2;
            top = r.Top;
            bottom = r.Bottom;
        }

        Canvas.SetLeft(DropMarker, x - DropMarker.Width / 2);
        Canvas.SetTop(DropMarker, top);
        DropMarker.Height = Math.Max(4, bottom - top);
        DropMarker.Visibility = Visibility.Visible;
    }

    private void HideInsertMarker()
    {
        DropMarker.Visibility = Visibility.Collapsed;
    }

    private static void Launch(ShortcutItem sc)
    {
        try
        {
            Process.Start(new ProcessStartInfo(sc.Path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "起動できません");
        }
    }

    private static ImageSource? GetIcon(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon == null) return null;
            var src = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch { return null; }
    }
}
