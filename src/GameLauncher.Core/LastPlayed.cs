using System.Text.Json;

namespace GameLauncher.Core;

/// <summary>読み込み結果です。Times が null の場合は、記録を上書きしないでください。</summary>
public sealed record LastPlayedResult(Dictionary<string, DateTimeOffset>? Times, string? Error);

/// <summary>「ゲーム名 → 最後に遊んだ時刻」を lastplayed.json に残します。「最近遊んだ順」に使います。</summary>
public static class LastPlayedStore
{
    public static LastPlayedResult Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new([], null);
            }

            if (JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(File.ReadAllText(path)) is { } times)
            {
                return new(times, null);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return new(null, $"最後に遊んだ時刻を読み込めないため、時刻の記録を止めています。\n{path}");
    }

    public static string? Save(string path, IReadOnlyDictionary<string, DateTimeOffset> times) =>
        PlayTimeStore.Write(path, times);

    /// <summary>名前の変更に合わせて、時刻を新しい名前に移します。</summary>
    public static void Rename(IDictionary<string, DateTimeOffset> times, string from, string to)
    {
        if (from != to && times.TryGetValue(from, out var time))
        {
            times.Remove(from);
            times[to] = time;
        }
    }
}
