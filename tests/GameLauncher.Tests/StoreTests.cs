using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

/// <summary>見本の記録だけを使います。このPCの Steam や Epic Games には触れません。</summary>
public class StoreTests
{
    private readonly string _root = Directory.CreateTempSubdirectory("launcher-test-").FullName;

    private string SteamFolder => Path.Combine(_root, "steam");
    private string EpicFolder => Path.Combine(_root, "epic");

    private void Write(string path, string content)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private void WriteApp(string folder, string id, string name, int state = 4) => Write(
        $@"{folder}\steamapps\appmanifest_{id}.acf",
        $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{id}\"\n\t\"name\"\t\t\"{name}\"\n\t\"StateFlags\"\t\t\"{state}\"\n"
        + "\t\"InstalledDepots\"\n\t{\n\t\t\"1\"\n\t\t{\n\t\t\t\"name\"\t\t\"inner\"\n\t\t}\n\t}\n}\n");

    private StoreScanResult Scan(bool network = false) =>
        new StoreScanner(SteamFolder, EpicFolder, new FakeSystem { Network = network }).Scan();

    private static string Install(string id, string item, string app, string complete = "true") =>
        $$"""{"installationId":"{{id}}","complete":{{complete}},"dir":"G:\\EpicGames\\Folder{{item}}","namespace":"ns","itemId":"{{item}}","artifactId":"{{app}}"}""" + "\n";

    [Fact]
    public void Steam_games_are_found_in_every_library()
    {
        var other = Path.Combine(_root, "other");
        Write(@"steam\steamapps\libraryfolders.vdf",
            $"\"libraryfolders\"\n{{\n\"0\"\n{{\n\"path\" \"{SteamFolder.Replace(@"\", @"\\")}\"\n}}\n"
            + $"\"1\"\n{{\n\"path\" \"{other.Replace(@"\", @"\\")}\"\n\"apps\"\n{{\n\"20\" \"5\"\n}}\n}}\n}}\n");
        WriteApp("steam", "10", "A \\\"B\\\"");
        WriteApp("other", "20", "サンプル冒険記", 6);

        var result = Scan();

        Assert.Empty(result.Problems);
        Assert.Equal(["A \"B\"|steam://rungameid/10", "サンプル冒険記|steam://rungameid/20"],
            result.Games.Select(g => $"{g.Game.Name}|{g.Game.Target}"));
        Assert.All(result.Games, g => Assert.Equal(("url", null, "Steam"), (g.Game.Type, g.Game.Process, g.Store)));
    }

    [Fact]
    public void Steam_parts_unfinished_installs_and_bad_ids_are_skipped()
    {
        WriteApp("steam", "228980", "Steamworks Common Redistributables");
        WriteApp("steam", "10", "downloading", 1026);
        WriteApp("steam", "1x", "bad");
        WriteApp("steam", "30", " ");

        Assert.Empty(Scan().Games);
    }

    [Fact]
    public void One_broken_steam_record_does_not_hide_the_others()
    {
        WriteApp("steam", "10", "ok");
        Write(@"steam\steamapps\appmanifest_11.acf", "\"AppState\"\n{\n\"appid\" \"11");

        var result = Scan();

        Assert.Equal("ok", Assert.Single(result.Games).Game.Name);
        Assert.Contains("appmanifest_11.acf", Assert.Single(result.Problems), StringComparison.Ordinal);
    }

    [Fact]
    public void Steam_records_can_be_read_while_in_use_and_are_not_changed()
    {
        WriteApp("steam", "10", "ok");
        var path = Path.Combine(SteamFolder, "steamapps", "appmanifest_10.acf");
        var before = File.ReadAllBytes(path);

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            Assert.Single(Scan().Games);
        }

        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Steam_image_prefers_japanese_and_ignores_other_pictures()
    {
        WriteApp("steam", "10", "a");
        WriteApp("steam", "20", "b");
        Write(@"steam\appcache\librarycache\10\library_600x900.jpg", "");
        Write(@"steam\appcache\librarycache\10\hash\library_capsule_japanese.jpg", "");
        Write(@"steam\appcache\librarycache\20\library_hero.jpg", "");

        var games = Scan().Games;

        Assert.EndsWith(@"10\hash\library_capsule_japanese.jpg", games[0].Image, StringComparison.Ordinal);
        Assert.Null(games[1].Image);
    }

    [Fact]
    public void Epic_uses_the_newest_line_and_the_catalog_name()
    {
        Write(@"epic\installations.jsonl", "{\"version\":1,\"entries\":3}\n"
            + Install("A", "i1", "App1", "false") + Install("A", "i1", "App1")
            + Install("B", "i2", "App2") + "{\"installationId\":\"B\",\"deleted\":true}\n"
            + Install("C", "i3", "App3") + Install("C", "i3", "App3", "false")
            + Install("D", "i4", "App4") + Install("E", "i5", "App5") + Install("F", "i6", "App6")
            + "{\"installationId\":\"A\",\"comp");
        Write(@"epic\cache\prod\catalog-cache.json", """
            {"items":{
              "i1":{"item":{"title":"SampleQuest","categories":[{"path":"games"}],"mainGameItem":null}},
              "i5":{"item":{"title":"DLC","categories":[{"path":"games"}],"mainGameItem":{"id":"i1"}}},
              "i6":{"item":{"title":"Tool","categories":[{"path":"software"}],"mainGameItem":null}}}}
            """);

        var result = Scan();

        Assert.Empty(result.Problems);
        Assert.Equal(["SampleQuest|com.epicgames.launcher://apps/ns%3Ai1%3AApp1?action=launch&silent=true",
            "Folderi4|com.epicgames.launcher://apps/ns%3Ai4%3AApp4?action=launch&silent=true"],
            result.Games.Select(g => $"{g.Game.Name}|{g.Game.Target}"));
        Assert.All(result.Games, g => Assert.Null(new Launcher(new FakeSystem()).Check(g.Game)));
    }

    [Fact]
    public void Epic_record_with_a_strange_id_is_not_offered()
    {
        Write(@"epic\installations.jsonl", Install("A", "i1", "x?action=uninstall&y="));

        Assert.Empty(Scan().Games);
    }

    [Fact]
    public void Broken_epic_catalog_falls_back_to_the_folder_name()
    {
        Write(@"epic\installations.jsonl", Install("A", "i1", "App1"));
        Write(@"epic\cache\prod\catalog-cache.json", "{");

        var result = Scan();

        Assert.Equal("Folderi1", Assert.Single(result.Games).Game.Name);
        Assert.Single(result.Problems);
    }

    [Fact]
    public void Missing_or_network_folders_give_nothing()
    {
        Assert.Empty(Scan().Games);
        WriteApp("steam", "10", "a");
        Assert.Empty(Scan(network: true).Games);
        Assert.Empty(new StoreScanner(null, @"\\server\share", new FakeSystem()).Scan().Games);
    }

    [Fact]
    public void Registered_games_are_not_offered_again()
    {
        WriteApp("steam", "10", "a");
        WriteApp("steam", "20", "b");

        var games = StoreScanner.NotRegistered(Scan().Games,
            [new() { Name = "renamed", Type = "url", Target = "steam://rungameid/10" }]);

        Assert.Equal("b", Assert.Single(games).Game.Name);
    }

    [Fact]
    public void Same_name_stops_the_whole_addition()
    {
        GameEntry a = new() { Name = "a" }, b = new() { Name = "b" };

        Assert.Null(GameConfig.CheckNew([a, b], []));
        Assert.Contains("「a」", GameConfig.CheckNew([b, a], [new() { Name = "A" }]), StringComparison.Ordinal);
        Assert.NotNull(GameConfig.CheckNew([a, a], []));
    }
}
