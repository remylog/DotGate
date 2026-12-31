using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameLauncher.Core;

/// <summary>games.json の1件分です。</summary>
public sealed class GameEntry
{
    public string? Name { get; init; }
    public string? Type { get; init; }
    public string? Target { get; init; }
    public IReadOnlyList<string?>? Args { get; init; }

    /// <summary>プレイ時間を数える、ゲーム本体のプログラム名です（省略できます）。</summary>
    public string? Process { get; init; }

    /// <summary>画像のファイル名です（省略できます）。場所は含めません。</summary>
    public string? Image { get; init; }

    /// <summary>末尾の .exe を除いた本体の名前です。指定がなければ null です。</summary>
    [JsonIgnore]
    public string? ProcessName => string.IsNullOrWhiteSpace(Process)
        ? null
        : Process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Process[..^4] : Process;

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "（名前なし）" : Name;
}

/// <summary>読み込み結果です。Error がある場合、Games は空です。</summary>
public sealed record ConfigResult(IReadOnlyList<GameEntry> Games, string? Error);

public static class GameConfig
{
    private const long MaxFileBytes = 1024 * 1024;

    internal static readonly StringComparer NameOrder =
        StringComparer.Create(CultureInfo.GetCultureInfo("ja-JP"), ignoreCase: true);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // 項目名の打ち間違いを、黙って無視せずにエラーにします。
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static ConfigResult Load(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return Fail($"設定ファイルが見つかりません。\n{path}");
            }

            if (file.Length > MaxFileBytes)
            {
                return Fail("設定ファイルが大きすぎます（上限は1MBです）。");
            }

            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail($"設定ファイルを読み込めませんでした。\n{ex.Message}");
        }
    }

    public static ConfigResult Parse(string json)
    {
        try
        {
            var games = JsonSerializer.Deserialize<List<GameEntry?>>(json, Options);
            if (games is null || games.Any(g => g is null))
            {
                return Fail("設定ファイルに空の項目（null）があります。");
            }

            return new ConfigResult(games.Select(g => g!).ToList(), null);
        }
        catch (JsonException ex)
        {
            return Fail($"設定ファイルの書き方に誤りがあります（{ex.LineNumber + 1}行目付近）。");
        }
    }

    /// <summary>登録内容を保存します。成功なら null、失敗なら理由を返します。</summary>
    public static string? Save(string path, IReadOnlyList<GameEntry> games)
    {
        try
        {
            RecordFile.Write(path, JsonSerializer.Serialize(games, Options));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"登録内容を保存できませんでした。\n{ex.Message}";
        }
    }

    /// <summary>名前の順（数字・アルファベット、かな、漢字）に並べます。</summary>
    public static IReadOnlyList<GameEntry> Sort(IEnumerable<GameEntry> games) =>
        games.OrderBy(g => g.DisplayName, NameOrder).ToList();

    /// <summary>画面で入力された名前と本体の名前を調べます。問題がなければ null です。</summary>
    public static string? CheckInput(GameEntry game, IEnumerable<GameEntry> others)
    {
        if (string.IsNullOrWhiteSpace(game.Name))
        {
            return "名前を入力してください。";
        }

        if (others.Any(o => string.Equals(o.DisplayName, game.DisplayName, StringComparison.OrdinalIgnoreCase)))
        {
            return "同じ名前のゲームが、すでに登録されています。";
        }

        if (game.Process is not null && (string.IsNullOrWhiteSpace(game.ProcessName)
            || game.Process.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
        {
            return "本体のプログラム名には、場所を含めず、名前だけを入力してください。";
        }

        return null;
    }

    /// <summary>まとめて追加できるか調べます。問題がなければ null です。</summary>
    public static string? CheckNew(IReadOnlyList<GameEntry> games, IEnumerable<GameEntry> registered)
    {
        var others = registered.ToList();
        foreach (var game in games)
        {
            if (CheckInput(game, others) is { } problem)
            {
                return $"「{game.DisplayName}」を追加できません。{problem}";
            }

            others.Add(game);
        }

        return null;
    }

    private static ConfigResult Fail(string message) => new([], message);
}
