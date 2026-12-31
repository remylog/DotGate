using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public class OrderTests
{
    private static readonly GameEntry[] Games = [.. "c|a|d|b".Split('|').Select(n => new GameEntry { Name = n })];

    private static string NewPath() =>
        Path.Combine(Directory.CreateTempSubdirectory("launcher-test-").FullName, "lastplayed.json");

    private static string Names(IEnumerable<GameEntry> games) => string.Concat(games.Select(g => g.Name));

    [Theory]
    [InlineData(GameOrder.Name, "abcd")]
    [InlineData(GameOrder.Recent, "dbac")]
    [InlineData(GameOrder.PlayTime, "cabd")]
    [InlineData(GameOrder.Free, "cadb")]
    public void Games_without_records_come_last_by_name(GameOrder order, string expected)
    {
        var now = DateTimeOffset.Now;
        var sorted = GameSorter.Sort(Games, order, new Dictionary<string, double> { ["c"] = 9 },
            new Dictionary<string, DateTimeOffset> { ["b"] = now.AddDays(-1), ["d"] = now });

        Assert.Equal(expected, Names(sorted));
    }

    [Fact]
    public void Recent_order_works_without_a_record() =>
        Assert.Equal("abcd", Names(GameSorter.Sort(Games, GameOrder.Recent, new Dictionary<string, double>(), null)));

    [Theory]
    [InlineData(0, 0, "cadb")]
    [InlineData(0, 1, "acdb")]
    [InlineData(0, 3, "adbc")]
    [InlineData(0, 99, "adbc")]
    [InlineData(3, 0, "bcad")]
    [InlineData(2, 1, "cdab")]
    public void Dragged_game_moves_to_the_place(int from, int to, string expected) =>
        Assert.Equal(expected, Names(GameSorter.Move(Games, Games[from], to)));

    [Fact]
    public void Moving_an_unknown_game_changes_nothing() =>
        Assert.Equal("cadb", Names(GameSorter.Move(Games, new GameEntry { Name = "x" }, 0)));

    // 7本を3列に並べた、300×300の一覧です。
    [Theory]
    [InlineData(10, 10, 0)]
    [InlineData(90, 10, 0)]
    [InlineData(110, 10, 1)]
    [InlineData(295, 10, 2)]
    [InlineData(10, 110, 3)]
    [InlineData(290, 290, 6)]
    [InlineData(-50, -50, 0)]
    [InlineData(999, 110, 5)]
    [InlineData(10, 999, 6)]
    public void Pointer_picks_the_card_place(double x, double y, int expected) =>
        Assert.Equal(expected, Columns.CellAt(x, y, 300, 300, 3, 7));

    [Fact]
    public void Pointer_on_an_empty_list_is_safe() => Assert.Equal(0, Columns.CellAt(1, 1, 0, 0, 3, 0));

    [Fact]
    public void Last_played_times_are_saved_and_follow_renames()
    {
        var path = NewPath();
        var time = DateTimeOffset.Now;
        var times = new Dictionary<string, DateTimeOffset> { ["見本の森"] = time };

        LastPlayedStore.Rename(times, "見本の森", "new");
        LastPlayedStore.Rename(times, "missing", "other");
        Assert.Null(LastPlayedStore.Save(path, times));

        var loaded = LastPlayedStore.Load(path);
        Assert.Null(loaded.Error);
        Assert.Equal(time, Assert.Single(loaded.Times!).Value);
        Assert.True(loaded.Times!.ContainsKey("new"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"a\":\"x\"}")]
    public void Broken_last_played_file_is_not_overwritten(string json)
    {
        var path = NewPath();
        File.WriteAllText(path, json);

        var result = LastPlayedStore.Load(path);

        Assert.Null(result.Times);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void Missing_last_played_file_starts_empty() => Assert.Empty(LastPlayedStore.Load(NewPath()).Times!);
}
