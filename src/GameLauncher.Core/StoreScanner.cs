using System.Globalization;
using System.Security;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace GameLauncher.Core;

/// <summary>見つかったゲーム1本です。Image は、公式ランチャーがPC内に保存している画像の場所です（ないときは null）。</summary>
public sealed record StoreGame(string Store, GameEntry Game, string? Image);

/// <summary>調べた結果です。Problems には、読み取れなかったものの説明が入ります。</summary>
public sealed record StoreScanResult(IReadOnlyList<StoreGame> Games, IReadOnlyList<string> Problems);

/// <summary>
/// Steam と Epic Games の、PC内のインストール記録を読むだけのクラスです。
/// 起動、変更、通信はしません。ログイン情報のファイルは開きません。
/// </summary>
public sealed class StoreScanner(string? steamFolder, string? epicFolder, ISystem system)
{
    public const string Steam = "Steam";
    public const string Epic = "Epic Games";

    private const long MaxRecordBytes = 4 * 1024 * 1024;
    private const long MaxCatalogBytes = 64 * 1024 * 1024;
    private const int MaxNameLength = 100;
    private const int Installed = 4;

    // ゲームではなく、Steam がゲームのために入れる共通部品です。
    private const string SteamCommonParts = "228980";

    private readonly List<string> _problems = [];

    /// <summary>このPCの Steam と Epic Games を調べます。</summary>
    public static StoreScanResult ScanThisPc()
    {
        string? steam = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            steam = key?.GetValue("SteamPath") as string;
        }
        catch (Exception ex) when (IsReadError(ex))
        {
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new StoreScanner(steam, Path.Combine(local, "com.epicgames.eglv2"), new WindowsSystem()).Scan();
    }

    public StoreScanResult Scan()
    {
        _problems.Clear();
        var games = Try(Steam, ScanSteam).Concat(Try(Epic, ScanEpic))
            // 起動できない形のものは、選べるようにしません。
            .Where(g => Launcher.IsAllowedUrl(g.Game.Target!))
            .DistinctBy(g => g.Game.Target, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new StoreScanResult(games, _problems.ToList());
    }

    /// <summary>まだ登録していないゲームだけを、名前の順に返します。</summary>
    public static IReadOnlyList<StoreGame> NotRegistered(IEnumerable<StoreGame> found, IEnumerable<GameEntry> registered)
    {
        var targets = registered.Select(g => g.Target ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        return found.Where(g => !targets.Contains(g.Game.Target!))
            .OrderBy(g => g.Game.DisplayName, GameConfig.NameOrder).ToList();
    }

    private List<StoreGame> Try(string store, Func<List<StoreGame>> scan)
    {
        try
        {
            return scan();
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            _problems.Add($"{store} の記録を読み取れませんでした。");
            return [];
        }
    }

    private List<StoreGame> ScanSteam()
    {
        var games = new List<StoreGame>();
        if (!IsLocalFolder(steamFolder))
        {
            return games;
        }

        var steam = Path.GetFullPath(steamFolder!);
        var folders = new List<string> { steam };
        var list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(list) && Vdf.Parse(ReadText(list, MaxRecordBytes)).Child("libraryfolders") is { } libraries)
        {
            folders.AddRange(libraries.Children.Select(c => c.Value.Text("path")).OfType<string>()
                .Where(IsLocalFolder).Select(Path.GetFullPath));
        }

        foreach (var apps in folders.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(f => Path.Combine(f, "steamapps")).Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                try
                {
                    var app = Vdf.Parse(ReadText(file, MaxRecordBytes)).Child("AppState");
                    var id = app?.Text("appid");
                    var name = CleanName(app?.Text("name"));
                    if (id is null or SteamCommonParts || name is null
                        || !int.TryParse(app!.Text("StateFlags"), CultureInfo.InvariantCulture, out var state)
                        || (state & Installed) == 0)
                    {
                        continue;
                    }

                    var url = $"steam://rungameid/{id}";
                    games.Add(new StoreGame(Steam, Entry(name, url),
                        Launcher.IsAllowedUrl(url) ? SteamImage(steam, id) : null));
                }
                catch (Exception ex) when (IsReadError(ex))
                {
                    _problems.Add($"Steam の記録を1つ読み取れませんでした（{Path.GetFileName(file)}）。");
                }
            }
        }

        return games;
    }

    /// <summary>Steam が保存した縦長の画像を探します。日本語版があれば優先します。</summary>
    private static string? SteamImage(string steam, string id)
    {
        try
        {
            var folder = Path.Combine(steam, "appcache", "librarycache", id);
            if (!Directory.Exists(folder))
            {
                return null;
            }

            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1 };
            return Directory.EnumerateFiles(folder, "library_*", options)
                .Where(f => Path.GetExtension(f).ToUpperInvariant() is ".JPG" or ".PNG")
                .Where(f => Path.GetFileName(f).StartsWith("library_600x900", StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(f).StartsWith("library_capsule", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Contains("_japanese", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            return null;
        }
    }

    private List<StoreGame> ScanEpic()
    {
        var games = new List<StoreGame>();
        if (!IsLocalFolder(epicFolder))
        {
            return games;
        }

        var record = Path.Combine(epicFolder!, "installations.jsonl");
        if (!File.Exists(record))
        {
            return games;
        }

        // 追記していく形式の記録なので、同じIDでは、いちばん新しい行だけが有効です。
        var latest = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var line in ReadText(record, MaxRecordBytes).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                using var json = JsonDocument.Parse(line);
                if (Text(json.RootElement, "installationId") is { } id)
                {
                    latest[id] = json.RootElement.Clone();
                }
            }
            catch (JsonException)
            {
                // 書き込みの途中の行は読み飛ばします。
            }
        }

        var installed = latest.Values.Where(e => IsTrue(e, "complete") && !IsTrue(e, "deleted")).ToList();
        if (installed.Count == 0)
        {
            return games;
        }

        using var catalog = ReadCatalog();
        foreach (var item in installed)
        {
            var id = Text(item, "itemId");
            var info = Get(Get(catalog?.RootElement, "items"), id);
            info = Get(info, "item") ?? info;
            if (info is { } known && !IsGame(known))
            {
                continue;
            }

            // 名前の記録がないときは、インストール先のフォルダーの名前を使います。
            var name = CleanName(Text(info, "title"))
                ?? CleanName(Path.GetFileName(Text(item, "dir")?.TrimEnd('\\', '/')));
            if (name is not null)
            {
                games.Add(new StoreGame(Epic, Entry(name, "com.epicgames.launcher://apps/"
                    + $"{Text(item, "namespace")}%3A{id}%3A{Text(item, "artifactId")}?action=launch&silent=true"), null));
            }
        }

        return games;
    }

    /// <summary>ゲーム名などの一覧です。読めなくても、フォルダーの名前で続けられます。</summary>
    private JsonDocument? ReadCatalog()
    {
        try
        {
            var path = Path.Combine(epicFolder!, "cache", "prod", "catalog-cache.json");
            return File.Exists(path) ? JsonDocument.Parse(ReadText(path, MaxCatalogBytes)) : null;
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            _problems.Add("Epic Games のゲーム名を読み取れなかったため、フォルダーの名前を出しています。");
            return null;
        }
    }

    /// <summary>追加コンテンツや開発ツールを除きます。</summary>
    private static bool IsGame(JsonElement info) =>
        Get(info, "mainGameItem") is not { ValueKind: JsonValueKind.Object }
        && (Get(info, "categories") is not { ValueKind: JsonValueKind.Array } categories
            || categories.EnumerateArray().Any(c => Text(c, "path") == "games"));

    private static GameEntry Entry(string name, string url) => new() { Name = name, Type = "url", Target = url };

    private static string? CleanName(string? name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length == 0 ? null : clean.Length > MaxNameLength ? clean[..MaxNameLength] : clean;
    }

    /// <summary>「C:\...」の形の、PC内の場所だけを対象にします。</summary>
    private bool IsLocalFolder(string? path) =>
        path is { Length: >= 3 } && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/'
        && !system.IsNetworkDrive(path);

    /// <summary>公式ランチャーが使っている間でも邪魔をしない開き方で、読み取り専用で読みます。</summary>
    private static string ReadText(string path, long maxBytes)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > maxBytes)
        {
            throw new IOException("ファイルが大きすぎます。");
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static JsonElement? Get(JsonElement? element, string? name) =>
        name is not null && element is { ValueKind: JsonValueKind.Object } e && e.TryGetProperty(name, out var value)
            ? value : null;

    private static string? Text(JsonElement? element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static bool IsTrue(JsonElement element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.True };

    private static bool IsReadError(Exception ex) => ex is IOException or UnauthorizedAccessException
        or SecurityException or JsonException or FormatException or ArgumentException or NotSupportedException;
}

/// <summary>Steam の記録（"名前" "値" と { } の形式）です。</summary>
internal sealed class Vdf
{
    private const int MaxDepth = 32;

    private readonly Dictionary<string, string> _texts = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, Vdf> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Vdf? Child(string name) => Children.GetValueOrDefault(name);

    public string? Text(string name) => _texts.GetValueOrDefault(name);

    /// <exception cref="FormatException">書き方が正しくないときです。</exception>
    public static Vdf Parse(string text)
    {
        var position = 0;
        return ReadBlock(text, ref position, 0);
    }

    private static Vdf ReadBlock(string text, ref int position, int depth)
    {
        var block = new Vdf();
        while (true)
        {
            var name = Next(text, ref position, out var mark);
            if (name is null)
            {
                return mark == (depth == 0 ? '\0' : '}') ? block : throw new FormatException();
            }

            var value = Next(text, ref position, out mark);
            if (value is not null)
            {
                block._texts[name] = value;
            }
            else if (mark == '{' && depth < MaxDepth)
            {
                block.Children[name] = ReadBlock(text, ref position, depth + 1);
            }
            else
            {
                throw new FormatException();
            }
        }
    }

    /// <summary>次の文字列を返します。文字列でなければ null で、mark に { か } か、終わりを表す \0 が入ります。</summary>
    private static string? Next(string text, ref int position, out char mark)
    {
        while (position < text.Length && char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        mark = position < text.Length ? text[position++] : '\0';
        if (mark is '{' or '}' or '\0')
        {
            return null;
        }

        if (mark != '"')
        {
            throw new FormatException();
        }

        var value = new StringBuilder();
        while (position < text.Length)
        {
            var c = text[position++];
            if (c == '"')
            {
                return value.ToString();
            }

            if (c == '\\' && position < text.Length)
            {
                c = text[position++] switch { 'n' => '\n', 't' => '\t', var other => other };
            }

            value.Append(c);
        }

        throw new FormatException();
    }
}
