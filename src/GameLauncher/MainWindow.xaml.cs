using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GameLauncher.Core;

namespace GameLauncher;

public partial class MainWindow : Window
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(30);

    private readonly Launcher _launcher = new(new WindowsSystem());
    private readonly DispatcherTimer _timer = new() { Interval = CheckInterval };
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public static readonly DependencyProperty ColumnCountProperty = DependencyProperty.Register(
        nameof(ColumnCount), typeof(int), typeof(MainWindow), new PropertyMetadata(1));

    /// <summary>登録内容です。games.json と同じ順で、「自由」の並びにもなります。</summary>
    private IReadOnlyList<GameEntry> _games = [];

    /// <summary>画面に出している順の一覧です。</summary>
    private ObservableCollection<GameRow> _rows = [];
    private Dictionary<string, DateTimeOffset>? _lastPlayed;
    private GameOrder _order;
    private IReadOnlyList<StoreGame> _found = [];
    private Dictionary<string, double> _totals = [];
    private PlayHistory? _history;
    private PlayTimeTracker? _tracker;
    private TimeSpan _lastSave;
    private bool _dirty;
    private GameView _view;

    /// <param name="folder">登録内容と記録の保存先です。</param>
    public MainWindow(string folder, StorageSetup storage, IStorageDialogs dialogs)
    {
        (_folder, _storage, _dialogs) = (folder, storage, dialogs);
        _images = new(Path.Combine(folder, DataFolder.Images));
        InitializeComponent();
        ConnectSettings();
        var choice = ViewSettings.Load(_settingsPath);
        _order = choice.Order;
        OrderChoice.SelectedIndex = (int)_order;
        ShowView(choice.View);
        // 押そうとしたカードが動かないように、ほかの画面に移ったときに並べ直します。
        Deactivated += (_, _) => Arrange();
        _timer.Tick += (_, _) => CheckPlaying();
        Loaded += async (_, _) =>
        {
            LoadGames();
            await ScanStoresAsync();
        };
        ListMenu.IsChecked = true;
    }

    /// <summary>一覧を何列で並べるかです。</summary>
    public int ColumnCount
    {
        get => (int)GetValue(ColumnCountProperty);
        set => SetValue(ColumnCountProperty, value);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _timer.Stop();
        CheckPlaying();
        while (Save() is { } error)
        {
            var answer = MessageBox.Show(this,
                $"{error}\n\nこのまま閉じると、保存できていないプレイ時間が消えます。もう一度保存しますか？\n\n"
                + "はい: もう一度保存する\nいいえ: 保存せずに閉じる\nキャンセル: 閉じずに戻る",
                "ドットゲート", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Yes);
            if (answer == MessageBoxResult.No)
            {
                break;
            }

            if (answer == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
                _timer.Start();
                return;
            }
        }

        base.OnClosing(e);
    }

    /// <summary>読み込みます。壊れているか見つからないときは、控えから戻すかを尋ねます。勝手には戻しません。</summary>
    private T LoadOrRestore<T>(string path, string label, Func<string, T> load, Func<T, string?> errorOf)
    {
        var result = load(path);
        var found = File.Exists(path);
        if (found && errorOf(result) is null)
        {
            RecordFile.KeepBackup(path);
            return result;
        }

        var backup = RecordFile.BackupPath(path);
        if (!File.Exists(backup) || errorOf(load(backup)) is not null)
        {
            return result;
        }

        var answer = MessageBox.Show(this,
            $"{label}を読み込めませんでした。控えから戻しますか？\n\n控えの日時: {File.GetLastWriteTime(backup):yyyy/M/d H:mm}\n"
            + "今のファイルがある場合は、消さずに別の名前で残します。",
            "ドットゲート", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
        if (answer == MessageBoxResult.Yes)
        {
            if (RecordFile.Restore(path) is { } error)
            {
                ShowError(error);
                return result;
            }

            return load(path);
        }

        if (!found)
        {
            RecordFile.SetBackupAside(path);
        }

        return result;
    }

    private void LoadGames()
    {
        var result = LoadOrRestore(_gamesPath, "登録内容", GameConfig.Load, r => r.Error);
        ShowGames(result.Games);

        // 読み込めないファイルを、空の一覧で上書きしないようにします。
        AddButton.IsEnabled = StoreButton.IsEnabled = result.Error is null || !File.Exists(_gamesPath);

        if (result.Error is not null)
        {
            StatusText.Text = result.Error;
            ShowError(result.Error);
        }
        else if (result.Games.Count == 0)
        {
            StatusText.Text = "「ゲームを追加」から登録してください。";
        }

        var lastPlayed = LoadOrRestore(_lastPlayedPath, "最後に遊んだ時刻", LastPlayedStore.Load, r => r.Error);
        _lastPlayed = lastPlayed.Times;
        if (lastPlayed.Error is not null)
        {
            StatusText.Text = lastPlayed.Error;
            ShowError(lastPlayed.Error);
        }

        Arrange();

        var playTime = LoadOrRestore(_playTimePath, "プレイ時間の記録", PlayTimeStore.Load, r => r.Error);
        if (playTime.Error is not null)
        {
            StatusText.Text = playTime.Error;
            ShowError(playTime.Error);
            StatsMenu.IsEnabled = false;
            return;
        }

        _totals = playTime.Totals;
        var history = LoadOrRestore(_historyPath, "日ごとの記録", PlayHistoryStore.Load, r => r.Error);
        _history = history.History;
        if (history.Error is not null)
        {
            // 合計の記録は続けます。
            StatusText.Text = history.Error;
            ShowError(history.Error);
        }

        _tracker = new PlayTimeTracker(_totals, _history);
        Arrange();
        CheckPlaying();
        _timer.Start();
    }

    private void CheckPlaying()
    {
        if (_tracker is null)
        {
            return;
        }

        var before = _totals.Values.Sum();
        var stopped = false;
        var wasPlaying = _rows.Where(r => _tracker.IsPlaying(r.DisplayName)).ToList();
        _tracker.Tick(_clock.Elapsed, _rows.Select(r => r.Game), RunningPrograms.Names(),
            PlayHistory.DayOf(DateTime.Now));
        _dirty |= _totals.Values.Sum() > before;

        foreach (var row in _rows)
        {
            var playing = _tracker.IsPlaying(row.DisplayName);
            stopped |= !playing && wasPlaying.Contains(row);
            row.IsPlaying = playing;
            if (playing && _lastPlayed is not null)
            {
                _lastPlayed[row.DisplayName] = DateTimeOffset.Now;
                _dirty = true;
            }

            row.PlayTime = row.Game.ProcessName is null
                ? ""
                : PlayTimeTracker.FormatForList(_tracker.TotalSeconds(row.DisplayName));
        }

        if (Stats.IsVisible)
        {
            UpdateStats();
        }

        if (stopped && !IsActive)
        {
            Arrange();
        }

        if (stopped || _clock.Elapsed - _lastSave >= SaveInterval)
        {
            Save();
        }
    }

    /// <summary>1つが失敗しても、残りは保存します。成功なら null、失敗なら理由です。</summary>
    private string? Save()
    {
        if (!_dirty)
        {
            return null;
        }

        _lastSave = _clock.Elapsed;

        // 読み込めなかった記録は、上書きしません。
        string?[] errors =
        [
            _tracker is null ? null : PlayTimeStore.Save(_playTimePath, _totals),
            _history is null ? null : PlayHistoryStore.Save(_historyPath, _history),
            _lastPlayed is null ? null : LastPlayedStore.Save(_lastPlayedPath, _lastPlayed),
        ];
        var error = errors.FirstOrDefault(e => e is not null);
        _dirty = error is not null;
        if (error is not null)
        {
            StatusText.Text = error;
        }

        return error;
    }

    private void Menu_Checked(object sender, RoutedEventArgs e) => ShowPage(sender);

    private void ShowPage(object menu)
    {
        if (menu == StatsMenu)
        {
            Stats.ShowThisWeek();
            UpdateStats();
        }
        else if (menu == ListMenu)
        {
            Arrange();
        }

        Stats.Visibility = menu == StatsMenu ? Visibility.Visible : Visibility.Collapsed;
        Settings.Visibility = menu == SettingsMenu ? Visibility.Visible : Visibility.Collapsed;
        ListArea.Visibility = menu == ListMenu ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowView(GameView view)
    {
        _view = view;
        (view == GameView.List ? ListChoice : GridChoice).IsChecked = true;
        GameList.ItemTemplate = (DataTemplate)FindResource(view == GameView.List ? "ListItem" : "GridItem");
        UpdateColumns();
    }

    private void UpdateColumns() => ColumnCount = Columns.For(_view, GameList.ActualWidth - Columns.Gap);

    private void GameList_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateColumns();

    private void View_Checked(object sender, RoutedEventArgs e)
    {
        var view = sender == ListChoice ? GameView.List : GameView.Grid;
        if (view == _view)
        {
            return;
        }

        ShowView(view);
        SaveChoice();
    }

    private void SaveChoice()
    {
        if (ViewSettings.Save(_settingsPath, new(_view, _order)) is { } error)
        {
            StatusText.Text = error;
        }
    }

    private void OrderChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var order = (GameOrder)OrderChoice.SelectedIndex;
        if (order == _order)
        {
            return;
        }

        _order = order;
        StatusText.Text = order == GameOrder.Free ? "カードをドラッグすると、順番を入れ替えられます。" : "";
        Arrange();
        ListScroll.ScrollToTop();
        SaveChoice();
    }

    /// <summary>選んだ並び順に合わせて、動かす必要のあるカードだけを動かします。</summary>
    private void Arrange()
    {
        var sorted = GameSorter.Sort(_games, _order, _totals, _lastPlayed);
        for (var i = 0; i < sorted.Count; i++)
        {
            var from = i;
            while (_rows[from].Game != sorted[i])
            {
                from++;
            }

            if (from != i)
            {
                _rows.Move(from, i);
            }
        }
    }

    private void UpdateStats() => Stats.Show(_totals, _history, PlayHistory.DayOf(DateTime.Now));

    private void LaunchButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: GameRow row })
        {
            return;
        }

        var result = _launcher.Launch(row.Game);
        if (result.Ok)
        {
            StatusText.Text = $"{row.DisplayName} の起動を依頼しました。";
            if (_lastPlayed is not null)
            {
                _lastPlayed[row.DisplayName] = DateTimeOffset.Now;
                if (LastPlayedStore.Save(_lastPlayedPath, _lastPlayed) is { } error)
                {
                    StatusText.Text = error;
                    _dirty = true;
                }
            }
        }
        else
        {
            StatusText.Text = $"{row.DisplayName} を起動できませんでした。";
            ShowError(result.Error!);
        }
    }

    private void ShowGames(IEnumerable<GameEntry> games)
    {
        _games = games.ToList();
        _rows = new(GameSorter.Sort(_games, _order, _totals, _lastPlayed)
            .Select(g => new GameRow(g, _images.Load(g.Image) ?? LoadIcon(g))));
        GameList.ItemsSource = _rows;
        CountText.Text = $"{_rows.Count}本";
        UpdateStoreNotice();
    }

    /// <summary>起動できる exe の登録だけを対象にします。ネットワーク上の場所には触れません。</summary>
    private ImageSource? LoadIcon(GameEntry game) =>
        game.Type == "exe" && _launcher.Check(game) is null ? ExeIcon.Load(game.Target!) : null;

    private void AddButton_Click(object sender, RoutedEventArgs e) =>
        new EditWindow(null, _images, game => ApplyChange(null, game)) { Owner = this }.ShowDialog();

    /// <summary>Steam と Epic Games の記録を、画面を止めずに調べます。登録はしません。</summary>
    private async Task<IReadOnlyList<string>> ScanStoresAsync()
    {
        var result = await Task.Run(StoreScanner.ScanThisPc);
        _found = result.Games;
        UpdateStoreNotice();
        return result.Problems;
    }

    private IReadOnlyList<StoreGame> NewStoreGames() =>
        StoreScanner.NotRegistered(_found, _rows.Select(r => r.Game));

    private void UpdateStoreNotice()
    {
        // 登録内容を読み込めないときは、何が新しいか分からないので、お知らせしません。
        var count = AddButton.IsEnabled ? NewStoreGames().Count : 0;
        StoreNotice.Text = $"新しいゲームが{count}本あります";
        StoreNotice.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void StoreButton_Click(object sender, RoutedEventArgs e)
    {
        StoreButton.IsEnabled = false;
        try
        {
            var problems = await ScanStoresAsync();
            var games = NewStoreGames();
            if (games.Count == 0)
            {
                MessageBox.Show(this,
                    string.Join("\n", ["Steam と Epic Games に、追加できる新しいゲームは見つかりませんでした。", .. problems]),
                    "ドットゲート", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var rows = await Task.Run(() => games.Select(g => new StoreRow(g)).ToList());
            new StoreWindow(rows, problems, AddStoreGames) { Owner = this }.ShowDialog();
        }
        finally
        {
            StoreButton.IsEnabled = AddButton.IsEnabled;
        }
    }

    /// <summary>選んだゲームをまとめて保存します。1本でも問題があれば、何も追加しません。</summary>
    private string? AddStoreGames(IReadOnlyList<StoreRow> picked)
    {
        var current = _games;
        var entries = picked.Select(p => p.Found.Game).ToList();
        var problem = GameConfig.CheckNew(entries, current)
            ?? entries.Select(_launcher.Check).FirstOrDefault(p => p is not null);
        if (problem is not null)
        {
            return problem;
        }

        // 画像を保存できなくても、名前の1文字目を出せるので、登録は続けます。
        var games = picked.Select(p => new GameEntry
        {
            Name = p.Found.Game.Name,
            Type = p.Found.Game.Type,
            Target = p.Found.Game.Target,
            Image = p.Image is null ? null : _images.Save(p.Image).Name,
        }).ToList();
        List<GameEntry> all = [.. current, .. games];
        if (GameConfig.Save(_gamesPath, all) is { } error)
        {
            games.ForEach(g => _images.Delete(g.Image));
            return error;
        }

        StatusText.Text = $"{games.Count}本のゲームを追加しました。";
        ShowGames(all);
        CheckPlaying();
        return null;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = AddButton.IsEnabled && e.Data.GetDataPresent(DataFormats.FileDrop)
            ? e.AllowedEffects & (DragDropEffects.Copy | DragDropEffects.Link)
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (AddButton.IsEnabled && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            // 画面を開いている間エクスプローラーを待たせないように、落とす操作が終わってから開きます。
            Dispatcher.BeginInvoke(() => AddFromFiles(files));
        }
    }

    private void AddFromFiles(string[] files)
    {
        if (files.Length != 1)
        {
            ShowError("一度に追加できるのは1つだけです。1つずつ落としてください。");
            return;
        }

        var (game, error) = ShortcutReader.Read(files[0]);
        error ??= _launcher.Check(game!);
        if (error is not null)
        {
            ShowError(error);
            return;
        }

        Activate();
        new EditWindow(null, _images, entry => ApplyChange(null, entry), game) { Owner = this }.ShowDialog();
    }

    private void EditButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: GameRow row })
        {
            new EditWindow(row.Game, _images, game => ApplyChange(row, game)) { Owner = this }.ShowDialog();
        }
    }

    /// <summary>追加（old が null）、変更、削除（game が null）を保存します。成功なら null、失敗なら理由です。</summary>
    private string? ApplyChange(GameRow? old, GameEntry? game)
    {
        var others = _games.Where(g => g != old?.Game).ToList();
        var renamed = old is not null && game is not null && old.DisplayName != game.DisplayName;
        if (game is not null)
        {
            var problem = GameConfig.CheckInput(game, others) ?? _launcher.Check(game);
            if (problem is not null)
            {
                return problem;
            }

            if (renamed && (_tracker is null || _history is null))
            {
                return "プレイ時間の記録を読み込めていないため、名前は変更できません。";
            }

            if (renamed && !_tracker!.CanRename(old!.DisplayName, game.DisplayName))
            {
                return "この名前には、以前のプレイ時間の記録が残っています。記録が混ざらないように、別の名前にしてください。";
            }
        }

        // 「自由」の並びを保つため、変更したゲームは元の位置に、新しいゲームは最後に置きます。
        List<GameEntry> games = game is null ? others
            : old is null ? [.. others, game]
            : [.. _games.Select(g => g == old.Game ? game : g)];
        var error = GameConfig.Save(_gamesPath, games);
        if (error is not null)
        {
            return error;
        }

        // 使わなくなったコピーだけを消します。元の画像には触れません。
        if (old?.Game.Image is { } oldImage && games.All(g => g.Image != oldImage))
        {
            _images.Delete(oldImage);
        }

        StatusText.Text = game is null ? $"{old!.DisplayName} を一覧から外しました。"
            : old is null ? $"{game.DisplayName} を追加しました。"
            : $"{game.DisplayName} の変更を保存しました。";

        if (renamed)
        {
            _tracker!.Rename(old!.DisplayName, game!.DisplayName);
            if (_lastPlayed is not null)
            {
                LastPlayedStore.Rename(_lastPlayed, old.DisplayName, game.DisplayName);
            }

            _dirty = true;
            Save();
        }

        ShowGames(games);
        CheckPlaying();
        return null;
    }

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "ドットゲート", MessageBoxButton.OK, MessageBoxImage.Warning);
}
