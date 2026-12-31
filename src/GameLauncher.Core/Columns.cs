namespace GameLauncher.Core;

/// <summary>窓の幅に合わせて、一覧を何列にするかを決めます。</summary>
public static class Columns
{
    /// <summary>項目の間の空きです。</summary>
    public const double Gap = 16;

    // 広い画面でも画像がぼやけたり、間のびしたりしないように、列の数に上限を付けます。
    public static int For(GameView view, double width) => view == GameView.Grid
        ? Fit(width, 160, 7)
        : Fit(width, 420, 3);

    /// <summary>その位置が何番目のカードの場所かを返します。width と height は一覧全体の大きさです。</summary>
    public static int CellAt(double x, double y, double width, double height, int columns, int count)
    {
        if (count == 0 || width <= 0 || height <= 0)
        {
            return 0;
        }

        var rows = (count + columns - 1) / columns;
        var row = (int)Math.Clamp(Math.Floor(y / height * rows), 0, rows - 1);
        var column = (int)Math.Clamp(Math.Floor(x / width * columns), 0, columns - 1);
        return Math.Min(row * columns + column, count - 1);
    }

    private static int Fit(double width, double minItem, int max) =>
        (int)Math.Clamp(Math.Floor((width + Gap) / (minItem + Gap)), 1, max);
}
