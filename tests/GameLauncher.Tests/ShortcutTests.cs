using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public class ShortcutTests
{
    private static string NewPath(string name) =>
        Path.Combine(Directory.CreateTempSubdirectory("launcher-test-").FullName, name);

    private static string UrlFile(string name, string content)
    {
        var path = NewPath(name);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>Windows の機能で本物の .lnk を作ります。</summary>
    private static string LinkFile(string name, string target, string arguments)
    {
        var path = NewPath(name);

        // この作り方は、日本語版でない Windows では日本語の名前を扱えないため、あとから名前を変えます。
        var plain = NewPath("link.lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
        dynamic link = shell.CreateShortcut(plain);
        link.TargetPath = target;
        link.Arguments = arguments;
        link.Save();
        File.Move(plain, path);
        return path;
    }

    [Fact]
    public void Link_gives_name_target_and_separate_arguments_and_is_not_changed()
    {
        var target = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        var path = LinkFile("SampleGame - ショートカット.lnk", target, "--game=sample --title \"A B\"");
        var before = File.ReadAllBytes(path);

        var (game, error) = ShortcutReader.Read(path);

        Assert.Null(error);
        Assert.Equal(("SampleGame", "exe"), (game!.Name, game.Type));
        Assert.Equal(target, game.Target, ignoreCase: true);
        Assert.Equal("--game=sample|--title|A B", string.Join('|', game.Args!));
        Assert.Null(game.Process);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Link_without_arguments_has_none()
    {
        var path = LinkFile("a.lnk", Path.Combine(Environment.SystemDirectory, "notepad.exe"), "");

        Assert.Null(ShortcutReader.Read(path).Game!.Args);
    }

    [Fact]
    public void Link_to_a_blocked_program_is_still_rejected()
    {
        var path = LinkFile("a.lnk", Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c calc");

        Assert.NotNull(new Launcher(new FakeSystem()).Check(ShortcutReader.Read(path).Game!));
    }

    [Fact]
    public void Url_file_gives_name_and_url()
    {
        var path = UrlFile("ダミークエスト.url",
            "[Other]\r\nURL=https://example.com/\r\n[InternetShortcut]\r\nIconIndex=0\r\nURL=dmmgameplayer://play/SAMPLE/dummyquest/cl/win\r\n");

        var (game, error) = ShortcutReader.Read(path);

        Assert.Null(error);
        Assert.Equal(("ダミークエスト", "url", "dmmgameplayer://play/SAMPLE/dummyquest/cl/win"),
            (game!.Name, game.Type, game.Target));
    }

    [Theory]
    [InlineData("steam://uninstall/1")]
    [InlineData("https://example.com/")]
    public void Other_urls_are_still_rejected(string url)
    {
        var path = UrlFile("a.url", $"[InternetShortcut]\nURL={url}\n");

        Assert.NotNull(new Launcher(new FakeSystem()).Check(ShortcutReader.Read(path).Game!));
    }

    [Fact]
    public void Exe_can_be_dropped_directly()
    {
        var path = UrlFile("Game.exe", "");

        var game = ShortcutReader.Read(path).Game!;

        Assert.Equal(("Game", "exe", path), (game.Name, game.Type, game.Target));
    }

    [Theory]
    [InlineData("a.txt", "x")]
    [InlineData("a.url", "")]
    [InlineData("a.url", "URL=dmmgameplayer://play")]
    [InlineData("a.lnk", "broken")]
    public void Unreadable_files_return_a_message(string name, string content)
    {
        var (game, error) = ShortcutReader.Read(UrlFile(name, content));

        Assert.Null(game);
        Assert.NotNull(error);
    }

    [Fact]
    public void Folder_or_missing_file_returns_a_message()
    {
        Assert.NotNull(ShortcutReader.Read(Path.GetTempPath()).Error);
        Assert.NotNull(ShortcutReader.Read(NewPath("none.lnk")).Error);
    }
}
