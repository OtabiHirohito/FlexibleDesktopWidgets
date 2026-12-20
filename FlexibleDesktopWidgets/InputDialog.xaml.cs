using System.Windows;
using System.Windows.Input;

namespace DesktopWidgets;

/// <summary>1行の文字列を入力するための小さなダイアログ（URL の指定などに使う）</summary>
public partial class InputDialog : Window
{
    public string Value => ValueBox.Text.Trim();

    public InputDialog(string title, string hint, string initial)
    {
        InitializeComponent();
        TitleText.Text = title;
        HintText.Text = hint;
        ValueBox.Text = initial;

        Loaded += (_, _) =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }

    /// <summary>入力された文字列。キャンセルされたときは null。</summary>
    public static string? Show(Window? owner, string title, string hint, string initial = "")
    {
        var dialog = new InputDialog(title, hint, initial) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Accept();

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ValueBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Accept();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
    }

    private void Accept()
    {
        if (Value.Length == 0) return;
        DialogResult = true;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        WindowChrome.Drag(this, e);
}
