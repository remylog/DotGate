using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;
using GameLauncher.Core;

namespace GameLauncher;

/// <summary>一覧の1行分です。</summary>
public sealed class GameRow(GameEntry game, ImageSource? image = null) : INotifyPropertyChanged
{
    private string _playTime = "";
    private bool _isPlaying;
    private bool _isDragging;

    public event PropertyChangedEventHandler? PropertyChanged;

    public GameEntry Game { get; } = game;

    public string DisplayName => Game.DisplayName;

    public ImageSource? Image { get; } = image;

    /// <summary>画像もアイコンもないときに出す、名前の1文字目です。</summary>
    public string Initial => StringInfo.GetNextTextElement(DisplayName.TrimStart());

    public string PlayTime
    {
        get => _playTime;
        set
        {
            if (_playTime != value)
            {
                _playTime = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlayTime)));
            }
        }
    }

    /// <summary>並び替えのために、つかんでいる間だけ true です。</summary>
    public bool IsDragging
    {
        get => _isDragging;
        set
        {
            if (_isDragging != value)
            {
                _isDragging = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDragging)));
            }
        }
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            if (_isPlaying != value)
            {
                _isPlaying = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPlaying)));
            }
        }
    }
}
