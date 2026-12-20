using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace DesktopWidgets;

/// <summary>レイアウトファイルに保存するウィジェット1つ分の配置・見た目</summary>
public class LayoutWidget
{
    /// <summary>人間が読むための名前（読み込み時は使用しない）</summary>
    public string Name { get; set; } = "";

    /// <summary>ウィジェット群の基準点からの相対位置</summary>
    public double X { get; set; }
    public double Y { get; set; }

    /// <summary>0 のときは既定サイズを使用</summary>
    public double Width { get; set; }
    public double Height { get; set; }

    public bool Visible { get; set; } = true;

    /// <summary>背景色 (#RRGGBB)</summary>
    public string Background { get; set; } = ColorUtil.DefaultBackgroundHex;

    /// <summary>背景の不透明度 0.0 - 1.0</summary>
    public double BackgroundOpacity { get; set; } = 0.8;

    public bool Topmost { get; set; }
}

/// <summary>
/// レイアウトファイル（配置・サイズ・表示/非表示・色合い・最前面）の内容。
/// 画像パスなどウィジェット固有の設定は含めない。
/// </summary>
public class LayoutFile
{
    public const string FormatId = "DesktopWidgets.Layout";

    /// <summary>ファイル形式の識別子</summary>
    public string Format { get; set; } = FormatId;

    /// <summary>形式のバージョン（将来の移行用）</summary>
    public int Version { get; set; } = 1;

    /// <summary>ウィジェット群の基準点（画面座標）</summary>
    public double GroupLeft { get; set; }
    public double GroupTop { get; set; }

    public Dictionary<string, LayoutWidget> Widgets { get; set; } = new();
}

public static class LayoutStore
{
    public const string Filter = "レイアウトファイル (*.json)|*.json|すべてのファイル (*.*)|*.*";

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static void Save(string path, LayoutFile layout)
    {
        string? folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
            Directory.CreateDirectory(folder);

        File.WriteAllText(path, JsonSerializer.Serialize(layout, WriteOptions));
    }

    public static LayoutFile Load(string path)
    {
        var layout = JsonSerializer.Deserialize<LayoutFile>(File.ReadAllText(path), ReadOptions)
            ?? throw new InvalidDataException("レイアウトファイルの内容を読み取れませんでした。");

        layout.Widgets ??= new();

        if (!string.IsNullOrEmpty(layout.Format) && layout.Format != LayoutFile.FormatId)
            throw new InvalidDataException("このファイルはウィジェットのレイアウトファイルではありません。");

        return layout;
    }
}

/// <summary>レイアウトの保存・読み込みダイアログ</summary>
public static class LayoutDialogs
{
    private static string _lastFolder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    /// <summary>前回使ったフォルダーを初期位置にする。</summary>
    private static void ApplyLastFolder(FileDialog dialog)
    {
        if (Directory.Exists(_lastFolder))
            dialog.InitialDirectory = _lastFolder;
    }

    /// <summary>ダイアログで選んだフォルダーを次回のために控える。</summary>
    private static void RememberLastFolder(FileDialog dialog) =>
        _lastFolder = Path.GetDirectoryName(dialog.FileName) ?? _lastFolder;

    /// <summary>
    /// モニタ枚数に登録するレイアウトファイルを選ぶ。キャンセルしたら null。
    /// 「レイアウト保存…」で保存したファイルを想定している。
    /// </summary>
    public static string? ChooseFile(Window? owner)
    {
        var dialog = new OpenFileDialog
        {
            Title = "登録するレイアウトファイルを選択",
            Filter = LayoutStore.Filter,
            DefaultExt = ".json",
            CheckFileExists = true,
        };

        ApplyLastFolder(dialog);

        if (dialog.ShowDialog(owner) != true) return null;

        RememberLastFolder(dialog);
        return dialog.FileName;
    }

    /// <summary>現在のレイアウトをファイルへ保存する。保存したら true。</summary>
    public static bool Save(Window? owner, WidgetManager manager)
    {
        var dialog = new SaveFileDialog
        {
            Title = "レイアウトを保存",
            Filter = LayoutStore.Filter,
            DefaultExt = ".json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"widget-layout-{DateTime.Now:yyyyMMdd-HHmm}.json",
        };

        ApplyLastFolder(dialog);

        if (dialog.ShowDialog(owner) != true) return false;

        try
        {
            LayoutStore.Save(dialog.FileName, manager.CreateLayout());
            RememberLastFolder(dialog);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner,
                $"レイアウトを保存できませんでした。\n\n{ex.Message}",
                "レイアウトを保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    /// <summary>ファイルからレイアウトを読み込んで適用する。適用したら true。</summary>
    public static bool Load(Window? owner, WidgetManager manager)
    {
        var dialog = new OpenFileDialog
        {
            Title = "レイアウトを読み込み",
            Filter = LayoutStore.Filter,
            DefaultExt = ".json",
            CheckFileExists = true,
        };

        ApplyLastFolder(dialog);

        if (dialog.ShowDialog(owner) != true) return false;

        try
        {
            var layout = LayoutStore.Load(dialog.FileName);
            RememberLastFolder(dialog);

            int applied = manager.ApplyLayout(layout);
            if (applied == 0)
            {
                MessageBox.Show(owner,
                    "このレイアウトファイルに、現在のウィジェットと一致する項目がありませんでした。",
                    "レイアウトを読み込み", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner,
                $"レイアウトを読み込めませんでした。\n\n{ex.Message}",
                "レイアウトを読み込み", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }
}
