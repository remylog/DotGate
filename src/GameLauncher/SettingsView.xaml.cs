using System.Windows;
using System.Windows.Controls;

namespace GameLauncher;

/// <summary>設定の画面です。押されたことを知らせるだけで、記録には触れません。</summary>
public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        VersionText.Text = $"ドットゲート {typeof(SettingsView).Assembly.GetName().Version?.ToString(3)}";
    }

    public event EventHandler? ChangeRequested;
    public event EventHandler? DefaultRequested;
    public event EventHandler? OpenRequested;
    public event EventHandler? LicenseRequested;

    public void Show(string folder, bool isDefault)
    {
        FolderText.Text = folder;
        DefaultButton.IsEnabled = !isDefault;
    }

    private void ChangeButton_Click(object sender, RoutedEventArgs e) => ChangeRequested?.Invoke(this, EventArgs.Empty);

    private void DefaultButton_Click(object sender, RoutedEventArgs e) => DefaultRequested?.Invoke(this, EventArgs.Empty);

    private void OpenButton_Click(object sender, RoutedEventArgs e) => OpenRequested?.Invoke(this, EventArgs.Empty);

    private void LicenseButton_Click(object sender, RoutedEventArgs e) => LicenseRequested?.Invoke(this, EventArgs.Empty);
}
