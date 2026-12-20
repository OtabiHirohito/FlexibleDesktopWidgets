using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
        bool canDrop = e.Data.GetDataPresent(DataFormats.FileDrop)
                       || e.Data.GetDataPresent(DataFormats.UnicodeText);
        e.Effects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnPreviewDrop(object sender, DragEventArgs e)
    {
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

    private void Commit()
    {
        SettingsStore.Save(App.Settings);
        Rebuild(scrollToEnd: true);
    }

    private void Rebuild(bool scrollToEnd = false)
    {
        Items.Children.Clear();
        Hint.Visibility = Shortcuts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var sc in Shortcuts) Items.Children.Add(CreateButton(sc));
        Items.Children.Add(CreateAddButton());

        if (scrollToEnd)
            Dispatcher.BeginInvoke(new Action(() => Scroller.ScrollToEnd()));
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

        var remove = new MenuItem { Header = "削除" };
        remove.Click += (_, _) => { Shortcuts.Remove(sc); Commit(); };
        menu.Items.Add(remove);

        var btn = new Button
        {
            Content = panel,
            Style = (Style)FindResource("FlatButton"),
            Padding = new Thickness(4),
            Margin = new Thickness(2),
            ToolTip = sc.Path,
            ContextMenu = menu,
            AllowDrop = true,
        };
        btn.Click += (_, _) => Launch(sc);
        return btn;
    }

    /// <summary>一覧の末尾に表示する「＋」ボタン。左クリックで追加メニューを開く。</summary>
    private Button CreateAddButton()
    {
        var panel = new StackPanel { Width = 54, AllowDrop = true };
        panel.Children.Add(new TextBlock
        {
            Text = "＋",
            FontSize = 28,
            Foreground = new SolidColorBrush(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        panel.Children.Add(new TextBlock
        {
            Text = "追加",
            FontSize = 11,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
        });

        var btn = new Button
        {
            Content = panel,
            Style = (Style)FindResource("FlatButton"),
            Padding = new Thickness(4),
            Margin = new Thickness(2),
            ToolTip = "ショートカットを追加",
            AllowDrop = true,
        };
        btn.Click += (_, _) => ShowAddMenu(btn);
        return btn;
    }

    private void ShowAddMenu(FrameworkElement target)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
        };

        foreach (var item in CreateAddItems()) menu.Items.Add(item);
        menu.IsOpen = true;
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
