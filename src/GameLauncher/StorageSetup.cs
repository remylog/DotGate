using System.IO;
using System.Windows;
using GameLauncher.Core;
using Microsoft.Win32;

namespace GameLauncher;

/// <summary>保存先を決めるときに使う場所です。</summary>
/// <param name="LocationPath">どこに保存しているかの覚え書きです。</param>
/// <param name="DefaultFolder">既定の保存先です。</param>
/// <param name="AppFolder">アプリ自身のフォルダーです。以前の版は、ここに記録を保存していました。</param>
public sealed record StoragePaths(string LocationPath, string DefaultFolder, string AppFolder)
{
    public static StoragePaths ForThisPc() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            DataFolder.Name, "location.json"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), DataFolder.Name),
        AppContext.BaseDirectory);
}

/// <summary>画面での尋ね方です。</summary>
public interface IStorageDialogs
{
    MessageBoxResult Ask(string message, MessageBoxButton buttons);

    void Tell(string message);

    /// <summary>選ばなかったときは null です。</summary>
    string? PickFolder();
}

/// <summary>保存先を決め、必要なら記録をコピーします。元の記録は消さず、別の記録には上書きしません。</summary>
public sealed class StorageSetup(StoragePaths paths, IStorageDialogs dialogs)
{
    public string DefaultFolder => paths.DefaultFolder;

    /// <summary>アプリを開くときの保存先です。決まらなければ null で、アプリを閉じます。</summary>
    public string? Open()
    {
        var location = LocationFile.Load(paths.LocationPath);
        if (location.Folder is { } folder)
        {
            return DataFolder.HasRecords(folder)
                ? folder
                : AskMissing($"保存先に、登録内容と記録が見つかりません。\n{folder}\n\n"
                    + "外付けディスクなどを使っている場合は、つないでから「はい」を押してください。");
        }

        return location.Error is null ? OpenFirstTime() : AskMissing(location.Error);
    }

    /// <summary>保存先を変えます。変えなかったときは null です。</summary>
    public string? Change(string current, string picked, bool exact = false)
    {
        if (Target(picked, exact) is not { } target)
        {
            return null;
        }

        if (DataFolder.IsSame(current, target))
        {
            dialogs.Tell("今と同じ保存先です。");
            return null;
        }

        if (DataFolder.HasRecords(target))
        {
            var answer = dialogs.Ask($"この場所には、以前の記録か、別の記録があります。\n{target}\n\n"
                + $"今の記録の保存日時: {DataFolder.LastSaved(current):yyyy/M/d H:mm}\n"
                + $"この場所の記録の保存日時: {DataFolder.LastSaved(target):yyyy/M/d H:mm}\n\n"
                + "はい: 今の記録をコピーして使う（この場所にある記録は、「以前の記録」フォルダーに残します）\n"
                + "いいえ: この場所にある記録に切り替える（今の記録は、元の場所に残します）\nキャンセル: 変更しない",
                MessageBoxButton.YesNoCancel);
            return answer switch
            {
                MessageBoxResult.Yes => TellIfFailed(DataFolder.CopyKeepingOther(current, target)) ? Remember(target) : null,
                MessageBoxResult.No => Remember(target),
                _ => null,
            };
        }

        return dialogs.Ask($"登録内容、記録、画像、設定をコピーして、次の場所に保存するようにします。\n{target}\n\n"
            + "今の場所の記録は、消さずに残します。変更しますか？", MessageBoxButton.YesNo) == MessageBoxResult.Yes
            ? CopyAndRemember(current, target)
            : null;
    }

    private string? OpenFirstTime()
    {
        var old = DataFolder.HasRecords(paths.AppFolder);
        if (DataFolder.HasRecords(paths.DefaultFolder))
        {
            if (old && dialogs.Ask($"ドキュメントに、登録内容と記録があります。これを使いますか？\n{paths.DefaultFolder}\n\n"
                + "アプリのフォルダーにある以前の記録は、使わずにそのまま残します。\n「いいえ」を押すと、何も変えずに閉じます。",
                MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            {
                return null;
            }

            return Remember(paths.DefaultFolder);
        }

        if (old && dialogs.Ask("登録内容、記録、画像、設定の保存先を、アプリのフォルダーからドキュメントに変えます。\n"
            + $"{paths.DefaultFolder}\n\nコピーするだけで、元の記録は消しません。保存先は、あとから「設定」で変えられます。\n"
            + "「キャンセル」を押すと、何も変えずに閉じます。", MessageBoxButton.OKCancel) != MessageBoxResult.OK)
        {
            return null;
        }

        var target = paths.DefaultFolder;
        while (true)
        {
            var folder = DataFolder.HasRecords(target) ? Remember(target)
                : old ? CopyAndRemember(paths.AppFolder, target)
                : StartNew(target);
            if (folder is not null)
            {
                return folder;
            }

            if (dialogs.Ask("別の場所を選びますか？\n「いいえ」を押すと、アプリを閉じます。", MessageBoxButton.YesNo)
                != MessageBoxResult.Yes)
            {
                return null;
            }

            target = PickTarget() ?? target;
        }
    }

    /// <summary>空の状態で勝手に始めないように、どうするかを尋ねます。</summary>
    private string? AskMissing(string message)
    {
        while (true)
        {
            var answer = dialogs.Ask($"{message}\n\nはい: もう一度確認する\nいいえ: 別の場所を選ぶ\nキャンセル: アプリを閉じる",
                MessageBoxButton.YesNoCancel);
            if (answer == MessageBoxResult.Yes)
            {
                if (LocationFile.Load(paths.LocationPath).Folder is { } folder && DataFolder.HasRecords(folder))
                {
                    return folder;
                }
            }
            else if (answer != MessageBoxResult.No)
            {
                return null;
            }
            else if (PickTarget() is { } target)
            {
                var opened = DataFolder.HasRecords(target) ? Remember(target)
                    : dialogs.Ask($"この場所には記録がありません。空の状態で、新しく始めますか？\n{target}",
                        MessageBoxButton.YesNo) == MessageBoxResult.Yes ? StartNew(target)
                    : null;
                if (opened is not null)
                {
                    return opened;
                }
            }
        }
    }

    private string? PickTarget() => dialogs.PickFolder() is { } picked ? Target(picked, exact: false) : null;

    private string? Target(string picked, bool exact)
    {
        try
        {
            var target = exact ? picked : DataFolder.TargetFor(picked);
            if (!DataFolder.IsInside(target, paths.AppFolder))
            {
                return target;
            }

            dialogs.Tell("アプリのフォルダーの中は選べません。新しい版に入れ替えるときに、記録を失うおそれがあるためです。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            dialogs.Tell($"この場所は使えません。\n{ex.Message}");
        }

        return null;
    }

    private string? StartNew(string folder) => TellIfFailed(DataFolder.CreateNew(folder)) ? Remember(folder) : null;

    private string? CopyAndRemember(string from, string to) =>
        TellIfFailed(DataFolder.Copy(from, to)) ? Remember(to) : null;

    private string? Remember(string folder) =>
        TellIfFailed(LocationFile.Save(paths.LocationPath, folder)) ? folder : null;

    private bool TellIfFailed(string? error)
    {
        if (error is not null)
        {
            dialogs.Tell(error);
        }

        return error is null;
    }
}

/// <summary>Windows 標準の画面で尋ねます。</summary>
public sealed class StorageDialogs : IStorageDialogs
{
    public MessageBoxResult Ask(string message, MessageBoxButton buttons) =>
        Show(message, buttons, MessageBoxImage.Question);

    public void Tell(string message) => Show(message, MessageBoxButton.OK, MessageBoxImage.Warning);

    public string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "保存先のフォルダーを選んでください" };
        return (Owner is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true ? dialog.FolderName : null;
    }

    // 開くときは、まだ画面がありません。
    private static Window? Owner => Application.Current?.MainWindow is { IsVisible: true } window ? window : null;

    private static MessageBoxResult Show(string message, MessageBoxButton buttons, MessageBoxImage image) =>
        Owner is { } owner
            ? MessageBox.Show(owner, message, "ドットゲート", buttons, image)
            : MessageBox.Show(message, "ドットゲート", buttons, image);
}
