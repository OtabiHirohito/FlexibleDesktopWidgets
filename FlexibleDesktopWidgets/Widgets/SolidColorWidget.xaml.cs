using System.Windows;
using System.Windows.Controls;

namespace DesktopWidgets;

/// <summary>枠や文字を持たず、設定した単色で塗りつぶすウィジェット</summary>
public partial class SolidColorWidget : UserControl, IWidgetMenuProvider, IWidgetPlainChrome, IWidgetBackdrop
{
    private readonly string _id;
    private readonly WidgetPos _pos;

    public SolidColorWidget(string id)
    {
        InitializeComponent();
        _id = id;
        _pos = App.Settings.Get(id);
    }

    public IEnumerable<Control> GetMenuItems()
    {
        var color = new MenuItem { Header = "色を設定…" };
        color.Click += (_, _) => ChooseColor();
        return new Control[] { color };
    }

    private void ChooseColor()
    {
        var color = ColorUtil.Parse(_pos.Background, ColorUtil.DefaultBackground);
        var selected = ColorSettingsWindow.Show(
            Window.GetWindow(this), color, _pos.BackgroundOpacity);
        if (selected == null) return;

        _pos.Background = ColorUtil.ToHex(selected.Value.Color);
        _pos.BackgroundOpacity = selected.Value.Opacity;
        SettingsStore.Save(App.Settings);
        App.Manager?.SetAppearance(_id);
    }
}
