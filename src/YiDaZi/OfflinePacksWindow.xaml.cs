using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using YiDaZi.Models;
using YiDaZi.Services;

namespace YiDaZi;

public partial class OfflinePacksWindow : Window
{
    private readonly AppServices _services;

    public OfflinePacksWindow(AppServices services, Window owner)
    {
        InitializeComponent();
        _services = services;
        Owner = owner;
        RefreshPacks();
    }

    private void RefreshPacks()
    {
        var packs = _services.OfflinePackManager.GetInstalledPacks();
        InstalledPacksListBox.ItemsSource = packs;
        EmptyText.Visibility = packs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var activeId = _services.Settings.Offline.DictionaryPackId;
        InstalledPacksListBox.SelectedItem = packs.FirstOrDefault(pack =>
            string.Equals(pack.Manifest.Id, activeId, StringComparison.OrdinalIgnoreCase))
            ?? packs.FirstOrDefault();
        StatusText.Text = packs.Count == 0
            ? "请导入由译搭子生成并校验过的离线包 ZIP。"
            : $"已安装 {packs.Count} 个离线包。";
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.OpenFileDialog
        {
            Title = "导入译搭子离线包",
            Filter = "译搭子离线包 (*.zip)|*.zip",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
        {
            return;
        }

        try
        {
            StatusText.Text = "正在校验并安装离线包…";
            var installed = _services.OfflinePackManager.InstallFromZip(dialog.FileName);
            if (string.Equals(
                    installed.Manifest.Type,
                    "dictionary",
                    StringComparison.OrdinalIgnoreCase))
            {
                _services.Settings.Offline.DictionaryPackId = installed.Manifest.Id;
                _services.SaveSettings();
                _services.LocalDictionary.Warmup();
            }

            RefreshPacks();
            StatusText.Text = $"离线包“{installed.Manifest.Name}”已安装并通过 SHA256 校验。";
        }
        catch (Exception exception)
        {
            StatusText.Text = $"导入失败：{exception.Message}";
        }
    }

    private void SetActive_Click(object sender, RoutedEventArgs e)
    {
        if (InstalledPacksListBox.SelectedItem is not OfflinePackInfo pack)
        {
            StatusText.Text = "请先选择一个离线包。";
            return;
        }

        if (!string.Equals(pack.Manifest.Type, "dictionary", StringComparison.OrdinalIgnoreCase))
        {
            StatusText.Text = "当前只有词典包可以设为点词查义词典。";
            return;
        }

        _services.Settings.Offline.DictionaryPackId = pack.Manifest.Id;
        _services.SaveSettings();
        _services.LocalDictionary.Warmup();
        StatusText.Text = $"已将“{pack.Manifest.Name}”设为当前离线词典。";
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_services.OfflinePackManager.PacksDirectory);
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{_services.OfflinePackManager.PacksDirectory}\"",
            UseShellExecute = true
        });
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (InstalledPacksListBox.SelectedItem is not OfflinePackInfo pack)
        {
            StatusText.Text = "请先选择要删除的离线包。";
            return;
        }

        var answer = System.Windows.MessageBox.Show(
            $"确定删除离线包“{pack.Manifest.Name}”吗？删除后需要重新导入。",
            "删除离线包",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _services.OfflinePackManager.DeletePack(pack.Manifest.Id);
            if (string.Equals(
                    _services.Settings.Offline.DictionaryPackId,
                    pack.Manifest.Id,
                    StringComparison.OrdinalIgnoreCase))
            {
                _services.Settings.Offline.DictionaryPackId = string.Empty;
                _services.SaveSettings();
            }

            RefreshPacks();
            StatusText.Text = "离线包已删除。";
        }
        catch (Exception exception)
        {
            StatusText.Text = $"删除失败：{exception.Message}";
        }
    }

    private void InstalledPacksListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InstalledPacksListBox.SelectedItem is OfflinePackInfo pack)
        {
            StatusText.Text =
                $"{pack.Manifest.Name} · {pack.Manifest.Version} · " +
                pack.SizeDisplay;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
