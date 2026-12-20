using System.Windows;
using System.Windows.Input;

namespace DesktopWidgets;

/// <summary>タイトルバーをドラッグしてダイアログを移動する共通処理。</summary>
internal static class WindowChrome
{
    public static void Drag(Window window, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        try { window.DragMove(); } catch { }
    }
}
