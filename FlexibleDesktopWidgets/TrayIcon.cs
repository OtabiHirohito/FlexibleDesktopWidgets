using System.Windows;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DesktopWidgets;

/// <summary>タスクトレイに常駐するアイコンとメニュー</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Drawing.Icon _icon;

    public TrayIcon()
    {
        _menu = new Forms.ContextMenuStrip();

        var settings = new Forms.ToolStripMenuItem("設定…");
        settings.Click += (_, _) => App.Manager?.OpenSettings();
        _menu.Items.Add(settings);

        var bringBack = new Forms.ToolStripMenuItem("ウィジェットを画面内に戻す");
        bringBack.Click += (_, _) => App.Manager?.BringWidgetsOnScreen();
        _menu.Items.Add(bringBack);

        _menu.Items.Add(new Forms.ToolStripSeparator());

        var exit = new Forms.ToolStripMenuItem("すべて終了");
        exit.Click += (_, _) => ExitApplication();
        _menu.Items.Add(exit);

        _icon = LoadIcon();
        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "Flexible Desktop Widgets",
            Icon = _icon,
            ContextMenuStrip = _menu,
            Visible = true,
        };

        // ダブルクリックでも設定画面を開けるようにする
        _notifyIcon.DoubleClick += (_, _) => App.Manager?.OpenSettings();
    }

    private static Drawing.Icon LoadIcon()
    {
        try
        {
            string? path = Environment.ProcessPath;
            if (path != null)
            {
                var icon = Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon != null) return icon;
            }
        }
        catch
        {
            // アイコンが取れない環境では既定のアイコンを使う
        }

        return Drawing.SystemIcons.Application;
    }

    private static void ExitApplication()
    {
        if (App.IsExiting) return;

        App.IsExiting = true;
        App.Manager?.Save();
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();

        // SystemIcons の共有アイコンは破棄しない
        if (!ReferenceEquals(_icon, Drawing.SystemIcons.Application))
            _icon.Dispose();
    }
}
