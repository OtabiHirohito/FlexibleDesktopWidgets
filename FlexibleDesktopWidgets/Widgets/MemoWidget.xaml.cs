using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopWidgets;

/// <summary>自由に文字を書けるメモウィジェット。内容は設定ファイルへ自動保存する。</summary>
public partial class MemoWidget : UserControl, IWidgetMenuProvider
{
    /// <summary>既定サイズのときの中身の高さ（WidgetRegistry の DefaultHeight - 34 と合わせる）</summary>
    private const double DesignHeight = 226;

    private readonly WidgetPos _pos;
    private readonly DispatcherTimer _saveTimer;

    public MemoWidget(string id)
    {
        InitializeComponent();
        _pos = App.Settings.Get(id);

        // 入力のたびに書き込むと重いので、少し待ってからまとめて保存する
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveTimer.Tick += (_, _) => Flush();

        Editor.Text = _pos.MemoText ?? "";
        UpdateHint();

        Editor.TextChanged += (_, _) =>
        {
            _pos.MemoText = Editor.Text;
            UpdateHint();
            _saveTimer.Stop();
            _saveTimer.Start();
        };

        Editor.LostKeyboardFocus += (_, _) => Flush();
        Unloaded += (_, _) => Flush();
    }

    public IEnumerable<Control> GetMenuItems()
    {
        var clear = new MenuItem { Header = "メモをクリア" };
        clear.Click += (_, _) => ClearMemo();
        return new Control[] { clear };
    }

    private void ClearMemo()
    {
        if (Editor.Text.Length == 0) return;

        var result = MessageBox.Show(
            "メモの内容をすべて消します。よろしいですか？",
            "メモをクリア", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No);
        if (result != MessageBoxResult.Yes) return;

        Editor.Clear();
        Flush();
    }

    /// <summary>未保存の内容をすぐに設定ファイルへ書き出す</summary>
    private void Flush()
    {
        _saveTimer.Stop();
        _pos.MemoText = Editor.Text;
        SettingsStore.Save(App.Settings);
    }

    private void UpdateHint() =>
        Hint.Visibility = Editor.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// 長文でもウィンドウの基準サイズが変わらないよう、高さは常に DesignHeight で測る。
    /// これをしないと、メモが長いほど起動時に文字が小さく縮んでしまう。
    /// </summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsInfinity(constraint.Height))
        {
            base.MeasureOverride(new Size(constraint.Width, DesignHeight));
            return new Size(constraint.Width, DesignHeight);
        }

        return base.MeasureOverride(constraint);
    }
}
