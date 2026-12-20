using System.Windows.Controls;

namespace DesktopWidgets;

/// <summary>ウィジェット1種類分の定義</summary>
public sealed class WidgetDefinition
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double DefaultWidth { get; init; } = 254;
    public double DefaultHeight { get; init; } = 110;
    public double MinWidth { get; init; } = 120;
    public double MinHeight { get; init; } = 60;

    /// <summary>新しく追加したときの背景色（null なら共通の既定色）</summary>
    public string? DefaultBackground { get; init; }

    /// <summary>新しく追加したときの背景の不透明度（null なら共通の既定値）</summary>
    public double? DefaultOpacity { get; init; }

    /// <summary>ウィジェット本体を生成する。引数はインスタンスID（"disk" / "disk#2" など）。</summary>
    public Func<string, UserControl> Create { get; init; } = _ => new UserControl();
}

public static class WidgetRegistry
{
    // ここに1行足すとウィジェットが増えます（id は種類のIDなので重複させない）
    public static IReadOnlyList<WidgetDefinition> All { get; } = new[]
    {
        new WidgetDefinition
        {
            Id = "clock", Name = "時計",
            DefaultWidth = 254, DefaultHeight = 120, MinWidth = 180, MinHeight = 90,
            Create = id => new ClockWidget(id),
        },
        new WidgetDefinition
        {
            Id = "analogclock", Name = "アナログ時計",
            DefaultWidth = 254, DefaultHeight = 280, MinWidth = 190, MinHeight = 210,
            Create = id => new AnalogClockWidget(id),
        },
        new WidgetDefinition
        {
            Id = "alarm", Name = "アラーム",
            DefaultWidth = 254, DefaultHeight = 156, MinWidth = 170, MinHeight = 110,
            Create = id => new AlarmWidget(id),
        },
        new WidgetDefinition
        {
            Id = "timer", Name = "タイマー",
            DefaultWidth = 254, DefaultHeight = 166, MinWidth = 170, MinHeight = 120,
            Create = id => new TimerWidget(id),
        },
        new WidgetDefinition
        {
            Id = "stopwatch", Name = "ストップウォッチ",
            DefaultWidth = 254, DefaultHeight = 166, MinWidth = 170, MinHeight = 120,
            Create = _ => new StopwatchWidget(),
        },
        new WidgetDefinition
        {
            Id = "calendar", Name = "カレンダー",
            DefaultWidth = 258, DefaultHeight = 340, MinWidth = 240, MinHeight = 260,
            Create = _ => new CalendarWidget(),
        },
        new WidgetDefinition
        {
            Id = "weather", Name = "天気",
            DefaultWidth = 254, DefaultHeight = 180, MinWidth = 180, MinHeight = 140,
            Create = id => new WeatherWidget(id),
        },
        new WidgetDefinition
        {
            Id = "cpu", Name = "CPU",
            DefaultWidth = 254, DefaultHeight = 110, MinWidth = 180, MinHeight = 90,
            Create = _ => new MeterWidget("CPU", "🧠", SystemMonitor.GetCpu, 1000),
        },
        new WidgetDefinition
        {
            Id = "memory", Name = "メモリ",
            DefaultWidth = 254, DefaultHeight = 110, MinWidth = 180, MinHeight = 90,
            Create = _ => new MeterWidget("メモリ", "💾", SystemMonitor.GetMemory),
        },
        new WidgetDefinition
        {
            Id = "gpu", Name = "GPU",
            DefaultWidth = 254, DefaultHeight = 190, MinWidth = 200, MinHeight = 140,
            Create = id => new GpuWidget(id),
        },
        new WidgetDefinition
        {
            Id = "disk", Name = "ディスク",
            DefaultWidth = 254, DefaultHeight = 190, MinWidth = 200, MinHeight = 150,
            Create = id => new DiskWidget(id),
        },
        new WidgetDefinition
        {
            Id = "network", Name = "ネットワーク",
            DefaultWidth = 254, DefaultHeight = 190, MinWidth = 200, MinHeight = 150,
            Create = _ => new NetworkWidget(),
        },
        new WidgetDefinition
        {
            Id = "image", Name = "画像",
            DefaultWidth = 254, DefaultHeight = 200, MinWidth = 120, MinHeight = 80,
            Create = id => new ImageWidget(id),
        },
        new WidgetDefinition
        {
            Id = "shortcuts", Name = "ショートカット",
            DefaultWidth = 298, DefaultHeight = 150, MinWidth = 160, MinHeight = 90,
            Create = id => new ShortcutWidget(id),
        },
        new WidgetDefinition
        {
            Id = "memo", Name = "メモ",
            // 高さは MemoWidget の基準高さ（226）＋カードの余白（34）に合わせる
            DefaultWidth = 300, DefaultHeight = 260, MinWidth = 160, MinHeight = 120,
            Create = id => new MemoWidget(id),
        },
        new WidgetDefinition
        {
            Id = "volume", Name = "音量",
            // 高さは VolumeWidget の基準高さ（82）＋カードの余白（32）に合わせる
            DefaultWidth = 200, DefaultHeight = 120, MinWidth = 175, MinHeight = 60,
            Create = id => new VolumeWidget(id),
        },
        new WidgetDefinition
        {
            Id = "microphone", Name = "マイク",
            // 高さは MicrophoneWidget の基準高さ（78）＋カードの余白（32）に合わせる
            DefaultWidth = 180, DefaultHeight = 110, MinWidth = 140, MinHeight = 60,
            Create = id => new MicrophoneWidget(id),
        },
        new WidgetDefinition
        {
            Id = "brightness", Name = "明るさ",
            // 高さは BrightnessWidget の基準高さ（78）＋カードの余白（32）に合わせる
            DefaultWidth = 254, DefaultHeight = 110, MinWidth = 170, MinHeight = 60,
            Create = id => new BrightnessWidget(id),
        },
        new WidgetDefinition
        {
            Id = "mediaplayer", Name = "メディア再生",
            // 高さは MediaPlayerWidget の基準高さ（78）＋カードの余白（32）に合わせる
            DefaultWidth = 254, DefaultHeight = 110, MinWidth = 180, MinHeight = 70,
            Create = id => new MediaPlayerWidget(id),
        },
        new WidgetDefinition
        {
            Id = "speaker", Name = "スピーカー",
            // 高さは SpeakerWidget の基準高さ（150）＋カードの余白（32）に合わせる
            DefaultWidth = 230, DefaultHeight = 200, MinWidth = 160, MinHeight = 110,
            Create = id => new SpeakerWidget(id),
        },
        new WidgetDefinition
        {
            Id = "solidcolor", Name = "単色",
            DefaultWidth = 300, DefaultHeight = 200, MinWidth = 80, MinHeight = 60,
            DefaultBackground = "#4C8DFF", DefaultOpacity = 1.0,
            Create = id => new SolidColorWidget(id),
        },
    };

    /// <summary>種類IDから定義を取得する（見つからなければ null）</summary>
    public static WidgetDefinition? Find(string typeId) =>
        All.FirstOrDefault(d => string.Equals(d.Id, typeId, StringComparison.Ordinal));

    /// <summary>インスタンスID（"disk#2"）から種類ID（"disk"）を得る</summary>
    public static string TypeOf(string instanceId)
    {
        int i = instanceId.IndexOf('#');
        return i < 0 ? instanceId : instanceId[..i];
    }
}
