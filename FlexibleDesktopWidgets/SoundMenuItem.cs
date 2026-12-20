using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DesktopWidgets;

/// <summary>
/// タイマー・アラームで共通の「通知音」右クリックメニュー。
/// ファイルの選択・試聴・解除を行い、選択内容はウィジェットの設定へ保存する。
/// </summary>
internal static class SoundMenuItem
{
    public static MenuItem Create(UserControl owner, WidgetPos pos, NotificationPlayer player)
    {
        string Header() => NotificationPlayer.HasCustomSound(pos.SoundPath)
            ? $"通知音（{Path.GetFileName(pos.SoundPath)}）"
            : "通知音（既定）";

        var item = new MenuItem { Header = Header() };
        item.SubmenuOpened += (_, _) => item.Header = Header();

        var choose = new MenuItem { Header = "ファイルを選択…" };
        choose.Click += (_, _) =>
        {
            string? path = NotificationPlayer.PickFile(Window.GetWindow(owner), pos.SoundPath);
            if (path == null) return;

            pos.SoundPath = path;
            SettingsStore.Save(App.Settings);
            item.Header = Header();
            player.Play(path); // 選択時に試聴する
        };

        var test = new MenuItem { Header = "試聴" };
        test.Click += (_, _) => player.Play(pos.SoundPath);

        var clear = new MenuItem { Header = "解除" };
        clear.Click += (_, _) =>
        {
            pos.SoundPath = null;
            SettingsStore.Save(App.Settings);
            item.Header = Header();
            player.Stop();
        };

        item.Items.Add(choose);
        item.Items.Add(test);
        item.Items.Add(clear);
        return item;
    }
}
