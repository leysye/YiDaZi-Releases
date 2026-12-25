using System.Windows;

namespace YiDaZi;

public partial class PromptPreviewWindow : Window
{
    public PromptPreviewWindow(string preview)
    {
        InitializeComponent();
        PreviewTextBox.Text = preview;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
