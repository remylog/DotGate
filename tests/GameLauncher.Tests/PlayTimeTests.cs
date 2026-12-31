using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public class PlayTimeTests
{
    private static readonly GameEntry[] Games = [new() { Name = "g", Process = "Game.exe" }];

    private static HashSet<string> Running(params string[] names) =>
        new(names, StringComparer.OrdinalIgnoreCase);

    private static TimeSpan At(int seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void Time_is_added_only_while_the_game_runs()
    {
        var totals = new Dictionary<string, double> { ["g"] = 100 };
        var tracker = new PlayTimeTracker(totals);

        tracker.Tick(At(0), Games, Running());
        tracker.Tick(At(5), Games, Running("game"));
        tracker.Tick(At(10), Games, Running("GAME"));
        Assert.True(tracker.IsPlaying("g"));
        tracker.Tick(At(15), Games, Running());
        tracker.Tick(At(20), Games, Running("Game"));

        Assert.Equal(105, totals["g"]);
    }

    [Fact]
    public void Long_gap_such_as_sleep_is_not_counted()
    {
        var totals = new Dictionary<string, double>();
        var tracker = new PlayTimeTracker(totals);

        tracker.Tick(At(0), Games, Running("Game"));
        tracker.Tick(At(3600), Games, Running("Game"));
        tracker.Tick(At(3605), Games, Running("Game"));

        Assert.Equal(5, totals["g"]);
    }

    [Fact]
    public void Same_name_twice_is_not_double_counted()
    {
        var totals = new Dictionary<string, double>();
        var tracker = new PlayTimeTracker(totals);

        tracker.Tick(At(0), [.. Games, .. Games], Running("Game"));
        tracker.Tick(At(5), [.. Games, .. Games], Running("Game"));

        Assert.Equal(5, totals["g"]);
    }

    [Theory]
    [InlineData(0, "0分")]
    [InlineData(59, "0分")]
    [InlineData(95, "1分")]
    [InlineData(3660, "1時間1分")]
    [InlineData(90000, "25時間0分")]
    public void Time_is_shown_in_hours_and_minutes(int seconds, string expected) =>
        Assert.Equal(expected, PlayTimeTracker.Format(seconds));

    // テストごとに別の名前を使い、ファイルは一時フォルダーに作ります。
    private static string NewPath() =>
        Path.Combine(Directory.CreateTempSubdirectory("launcher-test-").FullName, "playtime.json");

    [Fact]
    public void Saved_time_can_be_loaded_again()
    {
        var path = NewPath();

        Assert.Empty(PlayTimeStore.Load(path).Totals);
        Assert.Null(PlayTimeStore.Save(path, new Dictionary<string, double> { ["見本の森"] = 12 }));
        Assert.Null(PlayTimeStore.Save(path, new Dictionary<string, double> { ["見本の森"] = 34 }));

        Assert.Equal(34, PlayTimeStore.Load(path).Totals["見本の森"]);
    }

    [Theory]
    [InlineData(0, "未プレイ")]
    [InlineData(5, "1分未満")]
    [InlineData(59, "1分未満")]
    [InlineData(150, "2分")]
    [InlineData(8100, "2時間15分")]
    public void List_shows_unplayed_and_under_one_minute(double seconds, string expected) =>
        Assert.Equal(expected, PlayTimeTracker.FormatForList(seconds));

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("{\"g\":-1}")]
    [InlineData("{\"g\":\"x\"}")]
    public void Broken_record_is_reported(string json)
    {
        var path = NewPath();
        File.WriteAllText(path, json);

        Assert.NotNull(PlayTimeStore.Load(path).Error);
        Assert.Equal(json, File.ReadAllText(path));
    }

    [Fact]
    public void Running_programs_include_this_test_process()
    {
        using var current = System.Diagnostics.Process.GetCurrentProcess();

        Assert.Contains(current.ProcessName, RunningPrograms.Names());
    }
}
