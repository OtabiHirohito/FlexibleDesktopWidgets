using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DesktopWidgets;

/// <summary>RGB の数値で色と不透明度を指定するダイアログ</summary>
public partial class ColorSettingsWindow : Window
{
    private bool _initializing = true;

    public Color SelectedColor { get; private set; }
    public double SelectedOpacity { get; private set; }

    public ColorSettingsWindow(Color color, double opacity)
    {
        InitializeComponent();

        SelectedColor = color;
        SelectedOpacity = Math.Clamp(opacity, 0, 1);
        RBox.Text = color.R.ToString();
        GBox.Text = color.G.ToString();
        BBox.Text = color.B.ToString();
        OpacitySlider.Value = SelectedOpacity * 100;

        _initializing = false;
        UpdatePreview();

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            DialogResult = false;
            e.Handled = true;
        };

        Loaded += (_, _) =>
        {
            RBox.Focus();
            RBox.SelectAll();
        };
    }

    /// <summary>選択された色と不透明度。キャンセル時は null。</summary>
    public static (Color Color, double Opacity)? Show(Window? owner, Color color, double opacity)
    {
        var dialog = new ColorSettingsWindow(color, opacity) { Owner = owner };
        return dialog.ShowDialog() == true
            ? (dialog.SelectedColor, dialog.SelectedOpacity)
            : null;
    }

    private void Value_Changed(object sender, RoutedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        if (_initializing || Preview == null || OpacitySlider == null) return;

        var color = Color.FromRgb(ParseOrZero(RBox.Text), ParseOrZero(GBox.Text), ParseOrZero(BBox.Text));
        Preview.Background = new SolidColorBrush(color);
        Preview.Opacity = Math.Clamp(OpacitySlider.Value / 100.0, 0, 1);
        OpacityText.Text = $"{OpacitySlider.Value:F0}%";
        HexText.Text = $"現在: {ColorUtil.ToHex(color)}";
    }

    private static byte ParseOrZero(string text) =>
        byte.TryParse(text.Trim(), out byte value) ? value : (byte)0;

    private static bool TryReadByte(TextBox box, string name, out byte value)
    {
        if (byte.TryParse(box.Text.Trim(), out value)) return true;

        MessageBox.Show(Window.GetWindow(box),
            $"{name} は 0〜255 の数字で入力してください。",
            "色の設定", MessageBoxButton.OK, MessageBoxImage.Information);
        box.Focus();
        box.SelectAll();
        return false;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Accept();

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ByteBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Accept();
        e.Handled = true;
    }

    private void Accept()
    {
        if (!TryReadByte(RBox, "R", out byte r)
            || !TryReadByte(GBox, "G", out byte g)
            || !TryReadByte(BBox, "B", out byte b))
        {
            return;
        }

        SelectedColor = Color.FromRgb(r, g, b);
        SelectedOpacity = Math.Clamp(OpacitySlider.Value / 100.0, 0, 1);
        DialogResult = true;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        WindowChrome.Drag(this, e);
}
