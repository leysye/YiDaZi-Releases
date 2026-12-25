using System.Windows;
using YiDaZi.Services;

namespace YiDaZi;

public partial class DiagnosticsWindow : Window
{
    private readonly AppServices _services;

    public DiagnosticsWindow(AppServices services, Window owner)
    {
        InitializeComponent();
        _services = services;
        Owner = owner;
        RefreshReport();
    }

    private void RefreshReport()
    {
        ReportTextBox.Text = DiagnosticsService.BuildReport(_services);
        ReportTextBox.ScrollToHome();
        StatusText.Text = "诊断不包含密钥、原文和译文。";
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshReport();
        StatusText.Text = "已重新检测。";
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Clipboard.SetText(ReportTextBox.Text);
        StatusText.Text = "诊断信息已复制。";
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
