using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GameLauncher;

/// <summary>
/// 左側の下端に出す、ドット絵「夜の門」です。星と町の明かりと門の印が、ゆっくり変わります。
/// ゲームの邪魔をしないように、この窓を使っている間だけ動かします。
/// Windows の設定でアニメーションを切っている場合は、止まった絵を出します。
/// </summary>
public sealed class GateScene : FrameworkElement
{
    private const int Dot = 6;

    private static readonly (int X, int Y)[] Stars = [(4, 2), (9, 5), (28, 1), (32, 5), (6, 7)];
    private static readonly (int X, int Y)[] Lights = [(1, 12), (2, 12), (33, 11), (34, 13), (5, 14), (30, 14)];

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(400),
    };

    private Window? _window;
    private int _frame;

    public GateScene()
    {
        Width = 36 * Dot;
        Height = 16 * Dot;
        IsHitTestVisible = false;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        _timer.Tick += (_, _) =>
        {
            _frame++;
            InvalidateVisual();
        };
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null)
            {
                _window.Activated += Window_Changed;
                _window.Deactivated += Window_Changed;
            }

            Update();
        };
        Unloaded += (_, _) =>
        {
            _timer.Stop();
            if (_window is not null)
            {
                _window.Activated -= Window_Changed;
                _window.Deactivated -= Window_Changed;
            }
        };
    }

    private void Window_Changed(object? sender, EventArgs e) => Update();

    private void Update() => _timer.IsEnabled = _window is { IsActive: true } && SystemParameters.ClientAreaAnimation;

    protected override void OnRender(DrawingContext drawingContext)
    {
        var white = Color("Surface");
        var pale = Color("Placeholder");
        var gray = Color("Line");
        var dim = Color("FgMuted");
        var dark = Color("Fg");

        void Fill(Brush brush, int x, int y, int width = 1, int height = 1) =>
            drawingContext.DrawRectangle(brush, null, new Rect(x * Dot, y * Dot, width * Dot, height * Dot));

        // 星は、1つずつ違うときに暗くなります。
        for (var i = 0; i < Stars.Length; i++)
        {
            var step = (_frame + i * 5) % 13;
            Fill(step is 10 or 12 ? gray : step == 11 ? dim : white, Stars[i].X, Stars[i].Y);
        }

        // 流れ星は、およそ20秒に1回です。
        var fall = _frame % 50 - 40;
        if (fall is >= 0 and < 4)
        {
            Fill(gray, 28 - fall * 4, fall / 2, 2);
            Fill(white, 27 - fall * 4, fall / 2);
        }

        // 町並み
        Fill(gray, 0, 10, 4, 6);
        Fill(gray, 4, 12, 4, 4);
        Fill(gray, 32, 9, 4, 7);
        Fill(gray, 28, 12, 4, 4);
        for (var i = 0; i < Lights.Length; i++)
        {
            Fill((_frame / 10 + i) % Lights.Length == 0 ? dim : pale, Lights[i].X, Lights[i].Y);
        }

        // 門
        Fill(white, 11, 3, 14, 2);
        Fill(pale, 12, 6, 3, 8);
        Fill(pale, 21, 6, 3, 8);
        Fill(gray, 14, 6, 1, 8);
        Fill(gray, 23, 6, 1, 8);
        Fill(dark, 15, 6, 6, 8);
        var mark = _frame % 8 < 5 ? white : gray;
        Fill(mark, 17, 9, 1, 3);
        Fill(mark, 18, 10);
        Fill(pale, 8, 14, 20);
        Fill(gray, 8, 15, 20);
    }

    private Brush Color(string key) => (Brush)FindResource(key);
}
