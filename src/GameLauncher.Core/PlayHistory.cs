using System.Text.Json;

namespace GameLauncher.Core;

/// <summary>日ごとの記録です。「日付 → ゲーム名 → 秒数」で持ちます。</summary>
public sealed class PlayHistory(SortedDictionary<DateOnly, Dictionary<string, double>>? days = null)
{
    // 夜中に遊んだ分を前の日として数えるため、1日を朝5時で区切ります。
    private const int DayStartHour = 5;

    private readonly SortedDictionary<DateOnly, Dictionary<string, double>> _days = days ?? [];

    public IReadOnlyDictionary<DateOnly, Dictionary<string, double>> Days => _days;

    public DateOnly? FirstDay => _days.Count == 0 ? null : _days.Keys.First();

    public static DateOnly DayOf(DateTime local) => DateOnly.FromDateTime(local.AddHours(-DayStartHour));

    public void Add(string name, DateOnly day, double seconds)
    {
        if (!_days.TryGetValue(day, out var games))
        {
            _days[day] = games = [];
        }

        games[name] = games.GetValueOrDefault(name) + seconds;
    }

    public void Rename(string from, string to)
    {
        if (from == to)
        {
            return;
        }

        foreach (var games in _days.Values)
        {
            if (games.Remove(from, out var seconds))
            {
                games[to] = games.GetValueOrDefault(to) + seconds;
            }
        }
    }

    /// <summary>first から last まで（両端を含む）の、ゲームごとの秒数です。</summary>
    public Dictionary<string, double> Totals(DateOnly first, DateOnly last)
    {
        var totals = new Dictionary<string, double>();
        foreach (var (day, games) in _days)
        {
            if (day < first || day > last)
            {
                continue;
            }

            foreach (var (name, seconds) in games)
            {
                totals[name] = totals.GetValueOrDefault(name) + seconds;
            }
        }

        return totals;
    }

    /// <summary>日付の分かる記録がなければ null です。</summary>
    public DateOnly? LastPlayed(string name)
    {
        DateOnly? last = null;
        foreach (var (day, games) in _days)
        {
            if (games.GetValueOrDefault(name) > 0)
            {
                last = day;
            }
        }

        return last;
    }
}

/// <summary>読み込み結果です。History が null の場合は、記録を上書きしないでください。</summary>
public sealed record PlayHistoryResult(PlayHistory? History, string? Error);

public static class PlayHistoryStore
{
    public static PlayHistoryResult Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new(new PlayHistory(), null);
            }

            var days = JsonSerializer.Deserialize<SortedDictionary<DateOnly, Dictionary<string, double>>>(
                File.ReadAllText(path));
            if (days is not null && days.Values.All(
                games => games is not null && games.Values.All(v => double.IsFinite(v) && v >= 0 && v < 1e10)))
            {
                return new(new PlayHistory(days), null);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return new(null, $"日ごとの記録を読み込めないため、日ごとの記録を止めています。\n{path}");
    }

    public static string? Save(string path, PlayHistory history) => PlayTimeStore.Write(path, history.Days);
}

public enum StatsPeriod
{
    Week,
    Month,
    All,
}

public sealed record DayStat(DateOnly Day, double Seconds, IReadOnlyList<KeyValuePair<string, double>> Games);

public sealed record GameStat(string Name, double Seconds, DateOnly? LastPlayed);

/// <summary>統計の画面に出す数字を計算します。全期間には、日付の分からない以前の記録も含みます。</summary>
public sealed class PlayStats(IReadOnlyDictionary<string, double> totals, PlayHistory history, DateOnly today)
{
    public DateOnly ThisWeek => WeekStart(today);

    public double TodaySeconds => history.Totals(today, today).Values.Sum();

    public double WeekSeconds => history.Totals(ThisWeek, today).Values.Sum();

    public double AllSeconds => totals.Values.Sum();

    /// <summary>その日を含む週の月曜日です。</summary>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public IReadOnlyList<DayStat> Week(DateOnly monday) =>
        [.. Enumerable.Range(0, 7).Select(i =>
        {
            var day = monday.AddDays(i);
            var games = Order(history.Totals(day, day));
            return new DayStat(day, games.Sum(g => g.Value), games);
        })];

    public IReadOnlyList<GameStat> Games(StatsPeriod period)
    {
        IReadOnlyDictionary<string, double> source = period switch
        {
            StatsPeriod.Week => history.Totals(ThisWeek, today),
            StatsPeriod.Month => history.Totals(new DateOnly(today.Year, today.Month, 1), today),
            _ => totals,
        };
        return [.. Order(source).Select(g => new GameStat(g.Key, g.Value, history.LastPlayed(g.Key)))];
    }

    public static string Format(double seconds) =>
        seconds is > 0 and < 60 ? "1分未満" : PlayTimeTracker.Format(seconds);

    private static List<KeyValuePair<string, double>> Order(IReadOnlyDictionary<string, double> source) =>
        [.. source.Where(g => g.Value > 0).OrderByDescending(g => g.Value).ThenBy(g => g.Key, StringComparer.Ordinal)];
}
