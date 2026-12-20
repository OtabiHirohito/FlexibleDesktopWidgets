using System.Windows.Controls;

namespace DesktopWidgets;

/// <summary>右クリックメニューを組み立てる共通処理。</summary>
internal static class MenuHelper
{
    /// <summary>選択肢のうち、条件に合うものだけをチェック状態にする。</summary>
    public static void CheckOnly(IEnumerable<MenuItem> items, Func<MenuItem, bool> isSelected)
    {
        foreach (var item in items)
            item.IsChecked = isSelected(item);
    }
}
