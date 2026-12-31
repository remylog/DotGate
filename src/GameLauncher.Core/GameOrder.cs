namespace GameLauncher.Core;

/// <summary>一覧の並び順です。</summary>
public enum GameOrder
{
    Name,
    Recent,
    PlayTime,

    /// <summary>自分で入れ替えた順です。games.json に書いてある順を、そのまま使います。</summary>
    Free,
}

public static class GameSorter
{
    /// <summary>記録のないゲームは、最後に名前の順で並べます。</summary>
    public static IReadOnlyList<GameEntry> Sort(IEnumerable<GameEntry> games, GameOrder order,
        IReadOnlyDictionary<string, double> totals, IReadOnlyDictionary<string, DateTimeOffset>? lastPlayed) =>
        order switch
        {
            GameOrder.Free => games.ToList(),
            GameOrder.Recent => GameConfig.Sort(games)
                .OrderByDescending(g => lastPlayed?.GetValueOrDefault(g.DisplayName) ?? default).ToList(),
            GameOrder.PlayTime => GameConfig.Sort(games)
                .OrderByDescending(g => totals.GetValueOrDefault(g.DisplayName)).ToList(),
            _ => GameConfig.Sort(games),
        };

    /// <summary>1本を、index 番目に移します。</summary>
    public static IReadOnlyList<GameEntry> Move(IReadOnlyList<GameEntry> games, GameEntry game, int index)
    {
        var from = games.ToList().IndexOf(game);
        if (from < 0)
        {
            return games;
        }

        var moved = games.ToList();
        moved.RemoveAt(from);
        moved.Insert(Math.Clamp(index, 0, moved.Count), game);
        return moved;
    }
}
