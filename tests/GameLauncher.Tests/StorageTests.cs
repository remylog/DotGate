using System.Windows;
using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("launcher-test-").FullName;
    private readonly Dialogs _dialogs = new();
    private readonly StoragePaths _paths;

    public StorageTests()
    {
        _paths = new(Path.Combine(_root, "local", "location.json"), Path.Combine(_root, "docs", "DotGate"),
            Path.Combine(_root, "app") + Path.DirectorySeparatorChar);
        Directory.CreateDirectory(_paths.AppFolder);
    }

    private StorageSetup Setup => new(_paths, _dialogs);

    private string? Remembered => LocationFile.Load(_paths.LocationPath).Folder;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void First_start_makes_an_empty_folder_in_documents_without_asking()
    {
        Assert.Equal(_paths.DefaultFolder, Setup.Open());

        var games = GameConfig.Load(Path.Combine(_paths.DefaultFolder, DataFolder.Games));
        Assert.Null(games.Error);
        Assert.Empty(games.Games);
        Assert.Equal(_paths.DefaultFolder, Remembered);
        Assert.Empty(_dialogs.Messages);
        Assert.Equal(_paths.DefaultFolder, Setup.Open());
    }

    [Fact]
    public void Old_records_are_copied_and_the_originals_are_kept()
    {
        var before = Fill(_paths.AppFolder, 100);
        File.WriteAllText(Path.Combine(_paths.AppFolder, "DotGate.dll"), "program");
        File.WriteAllText(Path.Combine(_paths.AppFolder, "games.json.tmp"), "half");
        _dialogs.Answers.Enqueue(MessageBoxResult.OK);

        Assert.Equal(_paths.DefaultFolder, Setup.Open());

        Assert.Equal(before, Snapshot(_paths.DefaultFolder));
        Assert.All(before, f => Assert.Equal(f.Value, File.ReadAllText(Path.Combine(_paths.AppFolder, f.Key))));
    }

    [Fact]
    public void Cancelling_the_first_copy_changes_nothing()
    {
        Fill(_paths.AppFolder, 100);
        _dialogs.Answers.Enqueue(MessageBoxResult.Cancel);

        Assert.Null(Setup.Open());

        Assert.False(Directory.Exists(_paths.DefaultFolder));
        Assert.Null(Remembered);
    }

    [Fact]
    public void Records_already_in_documents_are_never_overwritten()
    {
        Fill(_paths.AppFolder, 100);
        var documents = Fill(_paths.DefaultFolder, 200);
        _dialogs.Answers.Enqueue(MessageBoxResult.Yes);

        Assert.Equal(_paths.DefaultFolder, Setup.Open());

        Assert.Equal(documents, Snapshot(_paths.DefaultFolder));
    }

    [Fact]
    public void When_documents_cannot_be_used_another_place_can_be_picked()
    {
        Fill(_paths.AppFolder, 100);
        File.WriteAllText(Path.Combine(_root, "docs"), "a file is in the way");
        _dialogs.Answers.Enqueue(MessageBoxResult.OK);
        _dialogs.Answers.Enqueue(MessageBoxResult.Yes);
        _dialogs.Picks.Enqueue(Path.Combine(_root, "other"));

        Assert.Equal(Path.Combine(_root, "other"), Setup.Open());

        Assert.Equal(100, PlayTimeStore.Load(Path.Combine(_root, "other", DataFolder.PlayTime)).Totals["見本"]);
    }

    [Fact]
    public void A_missing_folder_is_reported_and_not_started_empty()
    {
        var gone = Path.Combine(_root, "usb");
        LocationFile.Save(_paths.LocationPath, gone);
        _dialogs.Answers.Enqueue(MessageBoxResult.Yes);
        _dialogs.Answers.Enqueue(MessageBoxResult.Cancel);

        Assert.Null(Setup.Open());

        Assert.False(Directory.Exists(gone));
        Assert.False(Directory.Exists(_paths.DefaultFolder));
        Assert.Equal(gone, Remembered);
    }

    [Fact]
    public void A_missing_folder_can_be_connected_again()
    {
        var usb = Path.Combine(_root, "usb");
        LocationFile.Save(_paths.LocationPath, usb);
        _dialogs.OnAsk = () => Fill(usb, 100);
        _dialogs.Answers.Enqueue(MessageBoxResult.Yes);

        Assert.Equal(usb, Setup.Open());
    }

    [Fact]
    public void A_broken_note_is_reported()
    {
        Fill(_paths.DefaultFolder, 200);
        Directory.CreateDirectory(Path.GetDirectoryName(_paths.LocationPath)!);
        File.WriteAllText(_paths.LocationPath, "{");
        _dialogs.Answers.Enqueue(MessageBoxResult.No);
        _dialogs.Picks.Enqueue(_paths.DefaultFolder);

        Assert.Equal(_paths.DefaultFolder, Setup.Open());

        Assert.Equal(_paths.DefaultFolder, Remembered);
    }

    [Fact]
    public void Changing_the_folder_copies_everything_and_keeps_the_original()
    {
        var before = Fill(_paths.DefaultFolder, 100);
        var target = Path.Combine(_root, "new");
        _dialogs.Answers.Enqueue(MessageBoxResult.Yes);

        Assert.Equal(target, Setup.Change(_paths.DefaultFolder, target));

        Assert.Equal(before, Snapshot(target));
        Assert.Equal(before, Snapshot(_paths.DefaultFolder));
        Assert.Equal(target, Remembered);
    }

    [Fact]
    public void A_folder_with_other_files_gets_its_own_subfolder()
    {
        Fill(_paths.DefaultFolder, 100);
        var picked = Directory.CreateDirectory(Path.Combine(_root, "busy")).FullName;
        File.WriteAllText(Path.Combine(picked, "settings.json"), "someone else's");
        _dialogs.Answers.Enqueue(MessageBoxResult.Yes);

        Assert.Equal(Path.Combine(picked, "DotGate"), Setup.Change(_paths.DefaultFolder, picked));

        Assert.Equal("someone else's", File.ReadAllText(Path.Combine(picked, "settings.json")));
    }

    [Theory]
    [InlineData(MessageBoxResult.No, true)]
    [InlineData(MessageBoxResult.Cancel, false)]
    public void Other_records_at_the_target_are_used_or_left_but_never_overwritten(MessageBoxResult answer, bool changed)
    {
        var current = Fill(_paths.DefaultFolder, 100);
        var target = Path.Combine(_root, "new");
        var other = Fill(target, 200);
        _dialogs.Answers.Enqueue(answer);

        Assert.Equal(changed ? target : null, Setup.Change(_paths.DefaultFolder, target));

        Assert.Equal(current, Snapshot(_paths.DefaultFolder));
        Assert.Equal(other, Snapshot(target));
        Assert.Equal(changed ? target : null, Remembered);
    }

    [Fact]
    public void Going_back_brings_the_newer_records_and_sets_the_older_ones_aside()
    {
        var current = Fill(Path.Combine(_root, "new"), 300);
        var older = Fill(_paths.DefaultFolder, 100);
        _dialogs.Answers.Enqueue(MessageBoxResult.Yes);

        Assert.Equal(_paths.DefaultFolder, Setup.Change(Path.Combine(_root, "new"), _paths.DefaultFolder, exact: true));

        var aside = Assert.Single(Directory.GetDirectories(_paths.DefaultFolder, "以前の記録-*"));
        Assert.Equal(older, Snapshot(aside));
        Assert.All(current, f => Assert.Equal(f.Value, File.ReadAllText(Path.Combine(_paths.DefaultFolder, f.Key))));
    }

    [Fact]
    public void A_failed_change_puts_the_other_records_back()
    {
        var current = Path.Combine(_root, "new");
        Fill(current, 300);
        var older = Fill(_paths.DefaultFolder, 100);
        _dialogs.Answers.Enqueue(MessageBoxResult.Yes);

        using (File.Open(Path.Combine(current, DataFolder.Settings), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(Setup.Change(current, _paths.DefaultFolder, exact: true));
        }

        Assert.Equal(older, Snapshot(_paths.DefaultFolder));
        Assert.Null(Remembered);
    }

    [Fact]
    public void A_failed_copy_cleans_up_only_what_it_made()
    {
        Fill(_paths.DefaultFolder, 100);
        var target = Path.Combine(_root, "new");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, DataFolder.Settings), "left here");
        _dialogs.Answers.Enqueue(MessageBoxResult.Yes);

        Assert.Null(Setup.Change(_paths.DefaultFolder, target, exact: true));

        Assert.Equal("left here", Assert.Single(Snapshot(target)).Value);
        Assert.Null(Remembered);
    }

    [Fact]
    public void The_app_folder_and_the_same_folder_are_refused()
    {
        Fill(_paths.DefaultFolder, 100);

        Assert.Null(Setup.Change(_paths.DefaultFolder, Path.Combine(_paths.AppFolder, "data")));
        Assert.Null(Setup.Change(_paths.DefaultFolder, _paths.DefaultFolder.ToUpperInvariant() + "\\"));

        Assert.Equal(2, _dialogs.Messages.Count);
        Assert.Null(Remembered);
    }

    /// <summary>登録内容、記録、設定、控え、壊れた記録、画像を置きます。</summary>
    private static SortedDictionary<string, string> Fill(string folder, double seconds)
    {
        Directory.CreateDirectory(Path.Combine(folder, DataFolder.Images));
        string At(string name) => Path.Combine(folder, name);
        GameConfig.Save(At(DataFolder.Games), [new() { Name = "見本", Type = "exe", Target = @"C:\g\g.exe", Image = "a.png" }]);
        PlayTimeStore.Save(At(DataFolder.PlayTime), new Dictionary<string, double> { ["見本"] = seconds });
        PlayHistoryStore.Save(At(DataFolder.PlayDays), new PlayHistory());
        LastPlayedStore.Save(At(DataFolder.LastPlayed), new Dictionary<string, DateTimeOffset>());
        ViewSettings.Save(At(DataFolder.Settings), new(GameView.List));
        File.WriteAllText(At("playtime.json.broken-20261231-000000000"), "broken");
        File.WriteAllText(At(Path.Combine(DataFolder.Images, "a.png")), "image");
        return Snapshot(folder);
    }

    private static SortedDictionary<string, string> Snapshot(string folder) => new(
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(folder, f), File.ReadAllText));

    private sealed class Dialogs : IStorageDialogs
    {
        public Queue<MessageBoxResult> Answers { get; } = new();
        public Queue<string> Picks { get; } = new();
        public List<string> Messages { get; } = [];
        public Action? OnAsk { get; set; }

        public MessageBoxResult Ask(string message, MessageBoxButton buttons)
        {
            Messages.Add(message);
            OnAsk?.Invoke();
            return Answers.Dequeue();
        }

        public void Tell(string message) => Messages.Add(message);

        public string? PickFolder() => Picks.Dequeue();
    }
}
