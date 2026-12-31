using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public class ViewTests
{
    private static string NewPath() =>
        Path.Combine(Directory.CreateTempSubdirectory("launcher-test-").FullName, "settings.json");

    [Theory]
    [InlineData(GameView.List, GameOrder.Name)]
    [InlineData(GameView.Grid, GameOrder.Recent)]
    [InlineData(GameView.List, GameOrder.PlayTime)]
    [InlineData(GameView.Grid, GameOrder.Free)]
    public void Chosen_view_and_order_are_remembered(GameView view, GameOrder order)
    {
        var path = NewPath();

        Assert.Null(ViewSettings.Save(path, new(view, order)));

        Assert.Equal(new(view, order), ViewSettings.Load(path));
    }

    [Fact]
    public void Grid_is_used_until_a_view_is_chosen() => Assert.Equal(new(), ViewSettings.Load(NewPath()));

    [Fact]
    public void Settings_from_before_orders_existed_keep_the_view()
    {
        var path = NewPath();
        File.WriteAllText(path, "{\"view\":\"list\"}");

        Assert.Equal(new(GameView.List, GameOrder.Name), ViewSettings.Load(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"view\":1}")]
    [InlineData("{\"view\":\"x\"}")]
    [InlineData("{\"view\":\"grid\",\"order\":\"x\"}")]
    public void Broken_settings_fall_back_to_grid(string json)
    {
        var path = NewPath();
        File.WriteAllText(path, json);

        Assert.Equal(new(), ViewSettings.Load(path));
    }

    [Fact]
    public void Save_failure_is_reported() =>
        Assert.NotNull(ViewSettings.Save(Path.Combine(NewPath(), "missing", "settings.json"), new(GameView.List)));

    [Theory]
    [InlineData(GameView.Grid, 920, 5)]
    [InlineData(GameView.Grid, 440, 2)]
    [InlineData(GameView.Grid, 1640, 7)]
    [InlineData(GameView.List, 920, 2)]
    [InlineData(GameView.List, 440, 1)]
    [InlineData(GameView.List, 1640, 3)]
    [InlineData(GameView.List, 0, 1)]
    public void Columns_follow_the_window_width(GameView view, double width, int expected) =>
        Assert.Equal(expected, Columns.For(view, width));
}
