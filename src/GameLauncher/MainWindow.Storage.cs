using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using GameLauncher.Core;

namespace GameLauncher;

/// <summary>保存先と「設定」の画面を受け持つ部分です。</summary>
public partial class MainWindow
{
    private readonly StorageSetup _storage;
    private readonly IStorageDialogs _dialogs;
    private string _folder;
    private GameImages _images;

    private string _gamesPath => Path.Combine(_folder, DataFolder.Games);
    private string _playTimePath => Path.Combine(_folder, DataFolder.PlayTime);
    private string _historyPath => Path.Combine(_folder, DataFolder.PlayDays);
    private string _lastPlayedPath => Path.Combine(_folder, DataFolder.LastPlayed);
    private string _settingsPath => Path.Combine(_folder, DataFolder.Settings);

    private void ConnectSettings()
    {
        Settings.ChangeRequested += (_, _) =>
        {
            if (_dialogs.PickFolder() is { } picked)
            {
                ChangeFolder(picked);
            }
        };
        Settings.DefaultRequested += (_, _) => ChangeFolder(_storage.DefaultFolder, exact: true);
        Settings.OpenRequested += (_, _) => OpenInExplorer(_folder);
        Settings.LicenseRequested += (_, _) => OpenInExplorer(Path.Combine(AppContext.BaseDirectory, "licenses"));
        ShowFolder();
    }

    private void ShowFolder() => Settings.Show(_folder, DataFolder.IsSame(_folder, _storage.DefaultFolder));

    private void ChangeFolder(string picked, bool exact = false)
    {
        // ここまで遊んだ分も、コピーに含めます。
        CheckPlaying();
        if (Save() is { } error)
        {
            _dialogs.Tell($"{error}\n\n今の記録を保存できないため、保存先は変えませんでした。");
            return;
        }

        if (_storage.Change(_folder, picked, exact) is not { } folder)
        {
            return;
        }

        _timer.Stop();
        _folder = folder;
        _images = new(Path.Combine(folder, DataFolder.Images));
        _tracker = null;
        _history = null;
        _lastPlayed = null;
        _totals = [];
        _dirty = false;
        StatsMenu.IsEnabled = true;

        // 切り替えた先の設定を、そのまま使います。
        var choice = ViewSettings.Load(_settingsPath);
        _order = choice.Order;
        OrderChoice.SelectedIndex = (int)_order;
        ShowView(choice.View);

        StatusText.Text = "";
        LoadGames();
        ShowFolder();
        if (StatusText.Text.Length == 0)
        {
            StatusText.Text = "保存先を変えました。元の場所の記録は、そのまま残っています。";
        }
    }

    private void OpenInExplorer(string folder)
    {
        if (!Directory.Exists(folder))
        {
            _dialogs.Tell($"フォルダーが見つかりません。\n{folder}");
            return;
        }

        try
        {
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer) { ArgumentList = { folder }, UseShellExecute = false })?.Dispose();
        }
        catch (Win32Exception ex)
        {
            _dialogs.Tell($"フォルダーを開けませんでした。\n{ex.Message}");
        }
    }
}
