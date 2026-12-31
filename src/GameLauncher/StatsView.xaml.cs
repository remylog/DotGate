using System.Windows;
using System.Windows.Controls;
using GameLauncher.Core;

namespace GameLauncher;

/// <summary>遊んだ時間の統計です。記録は読むだけで、変更しません。</summary>
public partial class StatsView : UserControl
{
    private const double MaxBarHeight = 220;

    private IReadOnlyDictionary<string, double> _totals = new Dictionary<string, double>();
    private PlayHistory? _history;
    private DateOnly _today;

    // null の間は今週を表示し、週が変わったら自動で新しい週に移ります。
    private DateOnly? _monday;

    public StatsView() => InitializeComponent();

    private sealed record Tile(string Label, string Time);

    private sealed record DayBar(string Label, string Time, double Height, bool IsToday, string? Detail);

    private sealed record GameBar(string Name, string Time, double Share, string LastPlayed);

    /// <param name="history">日ごとの記録を読み込めていない場合は null です。</param>
    public void Show(IReadOnlyDictionary<string, double> totals, PlayHistory? history, DateOnly today)
    {
        (_totals, _history, _today) = (totals, history, today);
        Refresh();
    }

    public void ShowThisWeek() => _monday = null;

    private void Refresh()
    {
        var history = _history ?? new PlayHistory();
        var stats = new PlayStats(_totals, history, _today);
        var monday = _monday ?? stats.ThisWeek;

        SetItems(Tiles, new Tile[]
        {
            new("今日", _history is null ? "不明" : PlayStats.Format(stats.TodaySeconds)),
            new("今週", _history is null ? "不明" : PlayStats.Format(stats.WeekSeconds)),
            new("これまでの合計", PlayStats.Format(stats.AllSeconds)),
        });

        var week = stats.Week(monday);
        var longest = week.Max(d => d.Seconds);
        WeekText.Text = $"{monday:yyyy/M/d} ～ {monday.AddDays(6):M/d}";
        SetItems(Bars, week.Select((d, i) => new DayBar(
            $"{"月火水木金土日"[i]}\n{d.Day:M/d}",
            d.Seconds > 0 ? PlayStats.Format(d.Seconds) : "",
            d.Seconds > 0 ? Math.Max(2, d.Seconds / longest * MaxBarHeight) : 0,
            d.Day == _today,
            d.Seconds > 0
                ? string.Join('\n', d.Games.Select(g => $"{g.Key}  {PlayStats.Format(g.Value)}"))
                : null)).ToArray());
        NextButton.IsEnabled = monday < stats.ThisWeek;
        PreviousButton.IsEnabled = history.FirstDay is { } first && monday > PlayStats.WeekStart(first);

        var period = AllChoice.IsChecked == true ? StatsPeriod.All
            : MonthChoice.IsChecked == true ? StatsPeriod.Month
            : StatsPeriod.Week;
        var games = stats.Games(period);
        SetItems(GameBars, games.Select(g => new GameBar(
            g.Name,
            PlayStats.Format(g.Seconds),
            g.Seconds / games[0].Seconds,
            g.LastPlayed is { } last ? $"最後に遊んだ日 {last:yyyy/M/d}" : "最後に遊んだ日 記録なし")).ToArray());
        EmptyText.Visibility = games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        NoteText.Text = (_history is null
                ? "日ごとの記録を読み込めないため、合計だけを表示しています。\n"
                : history.FirstDay is { } start ? $"日ごとの記録は {start:yyyy/M/d} からです。それより前の分は、合計だけに含みます。\n"
                : "日ごとの記録は、これから遊んだ分から始まります。\n")
            + "1日は朝5時に切り替わります。本体のプログラム名を登録したゲームだけを記録します。";
    }

    /// <summary>5秒ごとの更新で説明の吹き出しが消えないように、内容が変わったときだけ入れ替えます。</summary>
    private static void SetItems<T>(ItemsControl control, T[] items)
    {
        if (control.ItemsSource is not T[] current || !current.SequenceEqual(items))
        {
            control.ItemsSource = items;
        }
    }

    private void MoveWeek(int days)
    {
        var thisWeek = PlayStats.WeekStart(_today);
        var monday = (_monday ?? thisWeek).AddDays(days);
        _monday = monday >= thisWeek ? null : monday;
        Refresh();
    }

    /// <summary>窓が狭いときは、左右に並べずに上下に並べます。</summary>
    private void Charts_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var wide = e.NewSize.Width >= 760;
        RightColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        DaysCard.Margin = new Thickness(0, 0, wide ? 16 : 0, 16);
        Grid.SetColumn(GamesCard, wide ? 1 : 0);
        Grid.SetRow(GamesCard, wide ? 0 : 1);
    }

    private void PreviousButton_Click(object sender, RoutedEventArgs e) => MoveWeek(-7);

    private void NextButton_Click(object sender, RoutedEventArgs e) => MoveWeek(7);

    private void Period_Click(object sender, RoutedEventArgs e) => Refresh();
}
