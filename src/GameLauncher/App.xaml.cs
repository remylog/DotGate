using System.Windows;
using System.Windows.Threading;

namespace GameLauncher;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "OnExit で解放します。")]
public partial class App : Application
{
    private Mutex? _single;

    public App() => DispatcherUnhandledException += OnUnhandledException;

    protected override void OnStartup(StartupEventArgs e)
    {
        // 2つ同時に動くとプレイ時間の記録が食い違うため、1つだけにします。
        // 保存先は共通なので、別のフォルダーに置いたアプリとも、同時には開きません。
        _single = new Mutex(true, @"Local\DotGate", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("ドットゲートは、すでに開いています。", "ドットゲート");
            Shutdown();
            return;
        }

        base.OnStartup(e);
        var dialogs = new StorageDialogs();
        var storage = new StorageSetup(StoragePaths.ForThisPc(), dialogs);
        if (storage.Open() is not { } folder)
        {
            Shutdown();
            return;
        }

        MainWindow = new MainWindow(folder, storage, dialogs);
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _single?.Dispose();
        base.OnExit(e);
    }

    // 想定外のエラーでも、アプリを終了させずに内容を表示します。
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"エラーが発生しました。\n{e.Exception.Message}", "ドットゲート",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
