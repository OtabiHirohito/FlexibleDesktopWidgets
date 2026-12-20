using System.Windows;

namespace DesktopWidgets;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();
    public static WidgetManager? Manager { get; private set; }

    /// <summary>アプリ終了処理中か（ウィジェット個別の Closing を無視するため）</summary>
    public static bool IsExiting { get; set; }

    private TrayIcon? _trayIcon;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 原因不明の終了をあとから調べられるように、未処理の例外をログへ残す
        DispatcherUnhandledException += (_, args) => Log.Write("未処理の例外（UIスレッド）", args.Exception);
        AppDomain.CurrentDomain.UnhandledException +=
            (_, args) => Log.Write("未処理の例外", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException +=
            (_, args) => Log.Write("監視されていない非同期処理の例外", args.Exception);

        Settings = SettingsStore.Load();

        Manager = new WidgetManager(Settings);
        Manager.Initialize();

        // タスクトレイに常駐する（設定画面・終了をここからも操作できる）
        _trayIcon = new TrayIcon();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        IsExiting = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        _trayIcon = null;

        Manager?.Save();
        Manager?.Shutdown();
        SettingsStore.Save(Settings);
        base.OnExit(e);
    }
}
