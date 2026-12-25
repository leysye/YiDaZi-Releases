using System.Windows;
using System.Windows.Input;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi;

public partial class QuickInputWindow : Window
{
    private readonly AppServices _services;

    public QuickInputWindow(AppServices services, string? initialMessage = null)
    {
        InitializeComponent();
        _services = services;
        TargetLanguageComboBox.ItemsSource = LanguageCatalog.TargetOptions;
        TargetLanguageComboBox.ToolTip =
            "翻译：中英互译。";
        TargetLanguageComboBox.SelectedItem = LanguageCatalog.TargetOptions.First(option =>
            string.Equals(
                option.Code,
                services.Settings.DefaultTargetLanguage,
                StringComparison.OrdinalIgnoreCase));
        StatusText.Text = initialMessage ?? "内容仅发送给你配置的翻译服务。";
        Loaded += (_, _) =>
        {
            Activate();
            SourceTextBox.Focus();
        };
    }

    public event EventHandler<(string Text, string TargetLanguage)>? TranslateRequested;

    private void Translate_Click(object sender, RoutedEventArgs e)
    {
        var text = SourceTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            StatusText.Text = "请先输入要翻译的内容。";
            return;
        }

        var selectedTarget = (TargetLanguageComboBox.SelectedItem as LanguageOption)?.Code
                             ?? LanguageCatalog.Auto;
        TranslateRequested?.Invoke(this, (text, selectedTarget));
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            return;
        }

        if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Translate_Click(sender, e);
        }

    }
}
