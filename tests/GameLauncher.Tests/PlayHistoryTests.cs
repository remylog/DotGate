using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public class PlayHistoryTests
{
    // 2026-12-31 は木曜日です。
    private static readonly DateOnly Today = new(2026, 12, 31);

    private static string NewPath() =>
        Path.Combine(Directory.CreateTempSubdirectory("launcher-test-").FullName, "playdays.json");

    [Theory]
    [InlineData("2027-01-01T04:59:59", "2026-12-31")]
    [InlineData("2027-01-01T05:00:00", "2027-01-01")]
    public void Day_changes_at_five_in_the_morning(string time, string expected) =>
        Assert.Equal(
            DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            PlayHistory.DayOf(DateTime.Parse(time, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData(28, 28)]
    [InlineData(31, 28)]
    [InlineData(27, 21)]
    public void Week_starts_on_monday(int day, int monday) =>
        Assert.Equal(new DateOnly(2026, 12, monday), PlayStats.WeekStart(new DateOnly(2026, 12, day)));

    [Fact]
    public void Tracker_records_the_same_time_in_total_and_day()
    {
        var totals = new Dictionary<string, double> { ["g"] = 100 };
        var history = new PlayHistory();
        var tracker = new PlayTimeTracker(totals, history);
        GameEntry[] games = [new() { Name = "g", Process = "Game.exe" }];
        HashSet<string> running = ["Game"];

        tracker.Tick(TimeSpan.Zero, games, running, Today);
        tracker.Tick(TimeSpan.FromSeconds(5), games, running, Today);
        tracker.Tick(TimeSpan.FromSeconds(10), games, running, Today.AddDays(1));
        tracker.Rename("g", "new");

        Assert.Equal(110, totals["new"]);
        Assert.Equal(5, history.Days[Today]["new"]);
        Assert.Equal(5, history.Days[Today.AddDays(1)]["new"]);
        Assert.Null(history.LastPlayed("g"));
        Assert.Equal(Today.AddDays(1), history.LastPlayed("new"));
    }

    [Fact]
    public void Stats_are_split_by_period_and_sorted()
    {
        var history = new PlayHistory();
        history.Add("a", Today, 60);
        history.Add("b", Today.AddDays(-1), 120);
        history.Add("a", Today.AddDays(-7), 600);
        history.Add("a", Today.AddDays(-31), 1000);
        var totals = new Dictionary<string, double> { ["a"] = 1660, ["b"] = 120, ["old"] = 5000 };
        var stats = new PlayStats(totals, history, Today);

        Assert.Equal(60, stats.TodaySeconds);
        Assert.Equal(180, stats.WeekSeconds);
        Assert.Equal(6780, stats.AllSeconds);
        Assert.Equal(["b", "a"], stats.Games(StatsPeriod.Week).Select(g => g.Name));
        Assert.Equal(660, stats.Games(StatsPeriod.Month)[0].Seconds);
        Assert.Equal(new GameStat("old", 5000, null), stats.Games(StatsPeriod.All)[0]);
        Assert.Equal([0, 0, 120, 60, 0, 0, 0], stats.Week(stats.ThisWeek).Select(d => d.Seconds));
    }

    [Fact]
    public void Saved_days_can_be_loaded_again()
    {
        var path = NewPath();
        var history = PlayHistoryStore.Load(path).History!;
        history.Add("見本の森", Today, 12);

        Assert.Null(PlayHistoryStore.Save(path, history));

        Assert.Equal(12, PlayHistoryStore.Load(path).History!.Days[Today]["見本の森"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"x\":{}}")]
    [InlineData("{\"2026-12-31\":null}")]
    [InlineData("{\"2026-12-31\":{\"g\":-1}}")]
    public void Broken_days_are_reported(string json)
    {
        var path = NewPath();
        File.WriteAllText(path, json);

        var result = PlayHistoryStore.Load(path);

        Assert.Null(result.History);
        Assert.NotNull(result.Error);
        Assert.Equal(json, File.ReadAllText(path));
    }
}
