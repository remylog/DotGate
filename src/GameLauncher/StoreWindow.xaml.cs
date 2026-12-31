using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media.Imaging;
using GameLauncher.Core;

namespace GameLauncher;

/// <summary>見つかったゲーム1本分の行です。画像は、小さくしたものをメモリに読むだけです。</summary>
public sealed class StoreRow(StoreGame found) : INotifyPropertyChanged
{
    private bool _isPicked;

    public event PropertyChangedEventHandler? PropertyChanged;

    public StoreGame Found { get; } = found;

    public string Name => Found.Game.DisplayName;

    public string Store => Found.Store;

    public string Label => $"{Name}（{Store}）";

    public string Initial => Image is null ? StringInfo.GetNextTextElement(Name) : "";

    public BitmapSource? Image { get; } = found.Image is null ? null : GameImages.Read(found.Image).Image;

    public bool IsPicked
    {
        get => _isPicked;
        set
        {
            _isPicked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPicked)));
        }
    }
}

/// <summary>Steam と Epic Games で見つかったゲームから、追加するものを選ぶ画面です。</summary>
public partial class StoreWindow : Window
{
    private readonly IReadOnlyList<StoreRow> _rows;
    private readonly Func<IReadOnlyList<StoreRow>, string?> _add;

    /// <param name="rows">見つかったゲームです。最初は何も選ばれていません。</param>
    /// <param name="problems">読み取れなかったものの説明です。</param>
    /// <param name="add">追加の処理。失敗した理由を返し、成功なら null を返します。</param>
    public StoreWindow(IReadOnlyList<StoreRow> rows, IReadOnlyList<string> problems,
        Func<IReadOnlyList<StoreRow>, string?> add)
    {
        _rows = rows;
        _add = add;
        InitializeComponent();
        GameList.ItemsSource = rows;
        ProblemText.Text = string.Join("\n", problems);
        ProblemText.Visibility = problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
    }

    private List<StoreRow> Picked => _rows.Where(r => r.IsPicked).ToList();

    private void Pick_Click(object sender, RoutedEventArgs e) => UpdateButtons();

    private void AllButton_Click(object sender, RoutedEventArgs e)
    {
        var pick = Picked.Count < _rows.Count;
        foreach (var row in _rows)
        {
            row.IsPicked = pick;
        }

        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var count = Picked.Count;
        SaveButton.IsEnabled = count > 0;
        SaveButton.Content = count > 0 ? $"{count}本を追加" : "追加";
        AllButton.Content = count < _rows.Count ? "すべて選ぶ" : "すべて外す";
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var error = _add(Picked);
        if (error is null)
        {
            DialogResult = true;
            return;
        }

        ErrorText.Text = error;
        ErrorText.Visibility = Visibility.Visible;
    }
}
