using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public class EditTests
{
    private static string NewPath() =>
        Path.Combine(Directory.CreateTempSubdirectory("launcher-test-").FullName, "games.json");

    private static GameEntry Named(string? name, string? process = null) =>
        new() { Name = name, Type = "exe", Target = @"C:\g\g.exe", Process = process };

    [Fact]
    public void Saved_games_can_be_loaded_again_unchanged()
    {
        var path = NewPath();
        GameEntry[] games =
        [
            new() { Name = "見本の森 \"A\" & <B>", Type = "exe", Target = @"C:\Program Files\a.exe", Args = ["--game", "A B"], Process = "a" },
            new() { Name = "url", Type = "url", Target = "dmmgameplayer://play" },
        ];

        Assert.Null(GameConfig.Save(path, games));
        Assert.Null(GameConfig.Save(path, games));
        var result = GameConfig.Load(path);

        Assert.Null(result.Error);
        Assert.Equal(games.Select(g => (g.Name, g.Type, g.Target, g.Process)),
            result.Games.Select(g => (g.Name, g.Type, g.Target, g.Process)));
        Assert.Equal(["--game", "A B"], result.Games[0].Args!);
        Assert.Null(result.Games[1].Args);
        Assert.Contains("見本の森", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Failed_save_reports_and_keeps_the_original()
    {
        var path = NewPath();
        Assert.Null(GameConfig.Save(path, [Named("before")]));
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.NotNull(GameConfig.Save(path, [Named("after")]));
        }

        Assert.Equal("before", Assert.Single(GameConfig.Load(path).Games).Name);
    }

    [Fact]
    public void Games_are_sorted_by_name()
    {
        var sorted = GameConfig.Sort(
            "見本の森|ダミークエスト！|Zulu|サンプル冒険記|alpha|Bravo".Split('|')
                .Select(n => Named(n)));

        Assert.Equal(["alpha", "Bravo", "Zulu", "サンプル冒険記", "ダミークエスト！", "見本の森"],
            sorted.Select(g => g.Name));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    [InlineData("TAKEN", null)]
    [InlineData("new", @"C:\g\g.exe")]
    [InlineData("new", ".exe")]
    public void Bad_input_is_rejected(string? name, string? process) =>
        Assert.NotNull(GameConfig.CheckInput(Named(name, process), [Named("taken")]));

    [Theory]
    [InlineData(null)]
    [InlineData("Sample Game")]
    [InlineData("SampleGame.exe")]
    public void Good_input_is_accepted(string? process) =>
        Assert.Null(GameConfig.CheckInput(Named("new", process), [Named("taken")]));

    [Fact]
    public void Check_reports_problems_without_starting_anything()
    {
        var system = new FakeSystem();
        var launcher = new Launcher(system);

        Assert.Null(launcher.Check(Named("ok")));
        Assert.NotNull(launcher.Check(new() { Name = "x", Type = "exe", Target = @"C:\Windows\System32\cmd.exe" }));
        Assert.NotNull(launcher.Check(new() { Name = "x", Type = "url", Target = "https://example.com/" }));
        Assert.NotNull(new Launcher(new FakeSystem { Exists = false }).Check(Named("missing")));
        Assert.Empty(system.Started);
    }

    [Fact]
    public void Rename_carries_play_time_over_even_while_playing()
    {
        var totals = new Dictionary<string, double> { ["old"] = 100 };
        var tracker = new PlayTimeTracker(totals);
        var running = new HashSet<string> { "g" };

        tracker.Tick(TimeSpan.FromSeconds(0), [Named("old", "g")], running);
        tracker.Rename("old", "new");
        tracker.Tick(TimeSpan.FromSeconds(5), [Named("new", "g")], running);

        Assert.Equal(105, totals["new"]);
        Assert.False(totals.ContainsKey("old"));
    }

    [Fact]
    public void Rename_never_overwrites_another_record()
    {
        var totals = new Dictionary<string, double> { ["a"] = 1, ["b"] = 2 };
        var tracker = new PlayTimeTracker(totals);

        Assert.False(tracker.CanRename("a", "b"));
        tracker.Rename("a", "b");

        Assert.Equal(1, totals["a"]);
        Assert.Equal(2, totals["b"]);
    }
}
