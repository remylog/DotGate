using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using GameLauncher.Core;

namespace GameLauncher;

/// <summary>
/// 「自由」の並び替えです。つかんだカードの写しがマウスに付いて動き、ほかのカードが滑ってよけます。
/// Windows のドラッグ＆ドロップは使わないので、ファイルを落とす操作とは混ざりません。
/// </summary>
public partial class MainWindow
{
    private static readonly TimeSpan SlideTime = TimeSpan.FromMilliseconds(160);

    private GameRow? _pressed;
    private Point _pressedAt;

    private GameRow? _dragged;
    private int _from;
    private int _to;

    /// <summary>マウスの位置です。DragLayer の左上から数えます。</summary>
    private Point _dragAt;

    /// <summary>カードの左上から、つかんだ所までの距離です。</summary>
    private Vector _grab;
    private TimeSpan _lastFrame;

    /// <summary>離したあと、置く場所まで滑っている途中のカードです。</summary>
    private GameRow? _landing;

    private void GameList_PreviewMouseDown(object sender, MouseButtonEventArgs e) => _pressed = null;

    /// <summary>ボタンの上で押したときは、ここには来ません。</summary>
    private void GameList_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_order == GameOrder.Free && _dragged is null
            && e.OriginalSource is FrameworkElement { DataContext: GameRow row })
        {
            _pressed = row;
            _pressedAt = e.GetPosition(DragLayer);
        }
    }

    private void GameList_MouseMove(object sender, MouseEventArgs e)
    {
        var at = e.GetPosition(DragLayer);
        if (_dragged is not null)
        {
            _dragAt = at;
            return;
        }

        if (_pressed is null)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _pressed = null;
            return;
        }

        var moved = at - _pressedAt;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var row = _pressed;
        _pressed = null;
        if (GameList.CaptureMouse())
        {
            BeginDrag(row, _pressedAt);
            _dragAt = at;
        }
    }

    private void GameList_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _pressed = null;
        if (_dragged is not null)
        {
            _dragAt = e.GetPosition(DragLayer);
            UpdateDrag(0);
            EndDrag(true);
        }
    }

    /// <summary>ほかの窓に切り替わったときなどは、元の順に戻します。</summary>
    private void GameList_LostMouseCapture(object sender, MouseEventArgs e) => EndDrag(false);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (_dragged is not null)
        {
            // つかんでいる間は、並び順などをキーで変えられないようにします。
            e.Handled = true;
            if (e.Key == Key.Escape)
            {
                EndDrag(false);
            }
        }

        base.OnPreviewKeyDown(e);
    }

    private void BeginDrag(GameRow row, Point at)
    {
        FinishLanding();
        var card = (FrameworkElement)VisualTreeHelper.GetChild(ContainerOf(row), 0);
        var corner = card.TranslatePoint(new Point(), DragLayer);
        Ghost.Source = Picture(card);
        Ghost.Width = card.ActualWidth;
        Ghost.Height = card.ActualHeight;
        Ghost.Visibility = Visibility.Visible;
        GhostPlace.BeginAnimation(TranslateTransform.XProperty, null);
        GhostPlace.BeginAnimation(TranslateTransform.YProperty, null);
        (GhostPlace.X, GhostPlace.Y) = (corner.X, corner.Y);

        _dragged = row;
        _from = _to = _rows.IndexOf(row);
        _dragAt = at;
        _grab = at - corner;
        _lastFrame = TimeSpan.Zero;
        row.IsDragging = true;
        GameList.Cursor = Cursors.SizeAll;
        CompositionTarget.Rendering += Drag_Rendering;
    }

    /// <summary>画面を描き直すたびに動かすので、マウスの動きに遅れません。</summary>
    private void Drag_Rendering(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        var seconds = _lastFrame == TimeSpan.Zero ? 0 : Math.Min((now - _lastFrame).TotalSeconds, 0.05);
        _lastFrame = now;
        UpdateDrag(seconds);
    }

    private void UpdateDrag(double seconds)
    {
        GhostPlace.X = _dragAt.X - _grab.X;
        GhostPlace.Y = _dragAt.Y - _grab.Y;

        // 端に近いほど速く、隠れている行まで動きます。
        const double edge = 56;
        const double speed = 1000;
        var near = _dragAt.Y < edge ? _dragAt.Y - edge
            : _dragAt.Y > DragLayer.ActualHeight - edge ? _dragAt.Y - DragLayer.ActualHeight + edge
            : 0;
        if (near != 0 && seconds > 0)
        {
            ListScroll.ScrollToVerticalOffset(
                ListScroll.VerticalOffset + Math.Clamp(near / edge, -1, 1) * speed * seconds);
        }

        var at = DragLayer.TranslatePoint(_dragAt, GameList);
        var to = Columns.CellAt(at.X, at.Y, GameList.ActualWidth, GameList.ActualHeight, ColumnCount, _rows.Count);
        if (to == _to)
        {
            return;
        }

        _to = to;
        for (var i = 0; i < _rows.Count; i++)
        {
            Slide(PlaceOf(ContainerOf(_rows[i])), null, Shift(i));
        }
    }

    /// <summary>離したカードを置きます。keep が false のときと、保存できないときは、元の順に戻します。</summary>
    private void EndDrag(bool keep)
    {
        if (_dragged is not { } row)
        {
            return;
        }

        CompositionTarget.Rendering -= Drag_Rendering;
        if (keep && _to != _from)
        {
            var games = GameSorter.Move(_games, row.Game, _to);
            if (GameConfig.Save(_gamesPath, games) is { } error)
            {
                StatusText.Text = error;
                keep = false;
            }
            else
            {
                // お知らせの帯が急に出て一覧がずれないように、移動したことは文字では出しません。
                _games = games;
            }
        }

        var target = keep ? _to : _from;

        // 並びを入れ替えても見た目が飛ばないように、滑り残した分を引き継ぎます。
        var rest = new Dictionary<GameRow, Vector>();
        for (var i = 0; i < _rows.Count; i++)
        {
            var place = PlaceOf(ContainerOf(_rows[i]));
            rest[_rows[i]] = new Vector(place.X, place.Y) - (keep ? Shift(i) : new Vector());
        }

        Arrange();
        GameList.UpdateLayout();
        foreach (var (other, left) in rest)
        {
            Slide(PlaceOf(ContainerOf(other)), other == row ? new Vector() : left, new Vector());
        }

        _dragged = null;
        GameList.ClearValue(CursorProperty);
        GameList.ReleaseMouseCapture();

        _landing = row;
        var cell = Cell(target);
        var end = GameList.TranslatePoint(new Point(cell.X, cell.Y), DragLayer);
        Slide(GhostPlace, null, new Vector(end.X, end.Y), () =>
        {
            if (_landing == row)
            {
                FinishLanding();
            }
        });
    }

    private void FinishLanding()
    {
        if (_landing is { } row)
        {
            _landing = null;
            row.IsDragging = false;
            Ghost.Visibility = Visibility.Collapsed;
            Ghost.Source = null;
        }
    }

    private FrameworkElement ContainerOf(GameRow row) =>
        (FrameworkElement)GameList.ItemContainerGenerator.ContainerFromItem(row);

    /// <summary>一覧の中で、index 番目のカードを置く場所です。</summary>
    private Vector Cell(int index)
    {
        var rows = (_rows.Count + ColumnCount - 1) / ColumnCount;
        return new(index % ColumnCount * (GameList.ActualWidth / ColumnCount),
            index / ColumnCount * (GameList.ActualHeight / rows));
    }

    /// <summary>つかんだカードを _to に入れるために、index 番目のカードがよける距離です。</summary>
    private Vector Shift(int index)
    {
        var moved = index == _from ? _to
            : index > _from && index <= _to ? index - 1
            : index < _from && index >= _to ? index + 1
            : index;
        return Cell(moved) - Cell(index);
    }

    private static TranslateTransform PlaceOf(FrameworkElement container)
    {
        if (container.RenderTransform is not TranslateTransform { IsFrozen: false } place)
        {
            container.RenderTransform = place = new TranslateTransform();
        }

        return place;
    }

    /// <summary>from が null なら、今の場所から滑らせます。Windows の設定でアニメーションを切っているときは、すぐに移します。</summary>
    private static void Slide(TranslateTransform place, Vector? from, Vector to, Action? done = null)
    {
        var time = SystemParameters.ClientAreaAnimation ? SlideTime : TimeSpan.Zero;
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        var x = new DoubleAnimation { From = from?.X, To = to.X, Duration = time, EasingFunction = ease };
        var y = new DoubleAnimation { From = from?.Y, To = to.Y, Duration = time, EasingFunction = ease };
        if (done is not null)
        {
            y.Completed += (_, _) => done();
        }

        place.BeginAnimation(TranslateTransform.XProperty, x);
        place.BeginAnimation(TranslateTransform.YProperty, y);
    }

    /// <summary>カードの写しです。動かすたびに描き直さないように、画像にします。</summary>
    private static RenderTargetBitmap Picture(FrameworkElement card)
    {
        var size = new Rect(0, 0, card.ActualWidth, card.ActualHeight);
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(new VisualBrush(card)
            {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = size,
            }, null, size);
        }

        var dpi = VisualTreeHelper.GetDpi(card);
        var picture = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX),
            (int)Math.Ceiling(size.Height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);
        picture.Render(drawing);
        picture.Freeze();
        return picture;
    }
}
