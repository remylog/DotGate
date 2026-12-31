using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public class ConfigAndSafetyTests
{
    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("[{\"name\":1}]")]
    [InlineData("[{\"nmae\":\"typo\"}]")]
    public void Broken_config_returns_a_message(string json)
    {
        var result = GameConfig.Parse(json);

        Assert.NotNull(result.Error);
        Assert.Empty(result.Games);
    }

    [Fact]
    public void Missing_config_returns_a_message()
    {
        var result = GameConfig.Load(Path.Combine(AppContext.BaseDirectory, "no-such-file.json"));

        Assert.NotNull(result.Error);
        Assert.Empty(result.Games);
    }

    [Theory]
    [InlineData(typeof(Launcher))]
    [InlineData(typeof(App))]
    public void App_code_references_no_network_libraries(Type type)
    {
        var names = type.Assembly.GetReferencedAssemblies().Select(a => a.Name!);

        Assert.DoesNotContain(names, n => n.StartsWith("System.Net", StringComparison.Ordinal));
    }
}
