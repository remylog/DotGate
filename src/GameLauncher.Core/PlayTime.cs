using System.Diagnostics;
using System.Text.Json;

namespace GameLauncher.Core;

/// <summary>ゲーム本体が動いている時間を足し合わせます。合計は「ゲーム名 → 秒数」です。</summary>
public sealed class PlayTimeTracker(IDictionary<string, double> totals, PlayHistory? history = null)
{
    // 確認の間隔がこれより空いた分（PCのスリープなど）は数えません。
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, TimeSpan> _lastSeen = [];

    public bool IsPlaying(string name) => _lastSeen.ContainsKey(name);

    public double TotalSeconds(string name) => totals.TryGetValue(name, out var seconds) ? seconds : 0;

    /// <param name="now">起点は自由ですが、時刻の変更に影響されない経過時間を渡します。</param>
    /// <param name="running">いま動いているプログラム名（大文字・小文字を区別しない集合）。</param>
    /// <param name="day">日ごとの記録で、どの日の分として数えるかです。</param>
    public void Tick(TimeSpan now, IEnumerable<GameEntry> games, IReadOnlySet<string> running, DateOnly day = default)
    {
        foreach (var game in games.DistinctBy(g => g.DisplayName))
        {
            var name = game.DisplayName;
            if (game.ProcessName is not { } process || !running.Contains(process))
            {
                _lastSeen.Remove(name);
                continue;
            }

            if (_lastSeen.TryGetValue(name, out var last) && now > last && now - last <= MaxGap)
            {
                var seconds = (now - last).TotalSeconds;
                totals[name] = TotalSeconds(name) + seconds;
                history?.Add(name, day, seconds);
            }

            _lastSeen[name] = now;
        }
    }

    /// <summary>両方の名前に記録があると混ざってしまうため、変更できません。</summary>
    public bool CanRename(string from, string to) =>
        from == to || TotalSeconds(from) <= 0 || TotalSeconds(to) <= 0;

    /// <summary>名前の変更に合わせて、記録を新しい名前に移します。</summary>
    public void Rename(string from, string to)
    {
        if (from == to || !CanRename(from, to))
        {
            return;
        }

        if (TotalSeconds(from) > 0)
        {
            totals[to] = totals[from];
            totals.Remove(from);
        }

        history?.Rename(from, to);
        if (_lastSeen.Remove(from, out var last))
        {
            _lastSeen[to] = last;
        }
    }

    public static string Format(double seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return time.TotalHours >= 1 ? $"{(long)time.TotalHours}時間{time.Minutes}分" : $"{time.Minutes}分";
    }

    /// <summary>一覧に出す言葉です。まだ遊んでいないことと、1分に満たないことを区別します。</summary>
    public static string FormatForList(double seconds) =>
        seconds <= 0 ? "未プレイ" : seconds < 60 ? "1分未満" : Format(seconds);
}

/// <summary>読み込み結果です。Error がある場合は、記録を上書きしないでください。</summary>
public sealed record PlayTimeResult(Dictionary<string, double> Totals, string? Error);

public static class PlayTimeStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static PlayTimeResult Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new([], null);
            }

            var totals = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(path));
            if (totals is not null && totals.Values.All(v => double.IsFinite(v) && v >= 0 && v < 1e10))
            {
                return new(totals, null);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return new([], $"プレイ時間の記録を読み込めないため、記録を止めています。\n{path}");
    }

    public static string? Save(string path, IReadOnlyDictionary<string, double> totals) => Write(path, totals);

    internal static string? Write<T>(string path, T record)
    {
        try
        {
            RecordFile.Write(path, JsonSerializer.Serialize(record, Options));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"遊んだ記録を保存できませんでした。{ex.Message}";
        }
    }
}

public static class RunningPrograms
{
    /// <summary>動いているプログラムの名前だけを調べます。中身には触れません。</summary>
    public static IReadOnlySet<string> Names()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                names.Add(process.ProcessName);
            }
        }

        return names;
    }
}
