using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameLauncher.Core;
using Microsoft.Win32;

namespace GameLauncher;

/// <summary>ゲームの追加と編集の画面です。</summary>
public partial class EditWindow : Window
{
    private readonly GameEntry? _original;
    private readonly GameImages _images;
    private readonly Func<GameEntry?, string?> _apply;

    // 保存済みの画像の名前と、選んだだけでまだ保存していない画像です。
    private string? _imageName;
    private BitmapSource? _picked;

    /// <param name="original">編集する登録。追加のときは null です。</param>
    /// <param name="images">画像の置き場所です。</param>
    /// <param name="apply">保存の処理。null を渡すと削除します。失敗した理由を返し、成功なら null を返します。</param>
    /// <param name="prefill">追加のときに、最初から入れておく内容です。</param>
    public EditWindow(GameEntry? original, GameImages images, Func<GameEntry?, string?> apply, GameEntry? prefill = null)
    {
        _original = original;
        _images = images;
        _apply = apply;
        InitializeComponent();
        Loaded += (_, _) => NameBox.Focus();

        if (original is not null)
        {
            Title = "ゲームを編集";
            DeleteButton.Visibility = Visibility.Visible;
            Fill(original);
        }
        else if (prefill is not null)
        {
            NoticeText.Visibility = Visibility.Visible;
            Fill(prefill);
        }
    }

    private void Fill(GameEntry game)
    {
        NameBox.Text = game.Name;
        UrlRadio.IsChecked = game.Type == "url";
        ExeRadio.IsChecked = game.Type != "url";
        TargetBox.Text = game.Target;
        ArgsBox.Text = string.Join(Environment.NewLine, game.Args ?? []);
        ProcessBox.Text = game.Process;
        _imageName = game.Image;
        ShowImage(_images.Load(game.Image));
    }

    private bool IsUrl => UrlRadio.IsChecked == true;

    private GameEntry ReadInput(string? image)
    {
        var args = ArgsBox.Text.Split(["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries);
        var process = ProcessBox.Text.Trim();
        var target = TargetBox.Text.Trim();
        return new GameEntry
        {
            Name = NameBox.Text.Trim(),
            Type = IsUrl ? "url" : "exe",
            // エクスプローラーの「パスのコピー」で付く引用符を外します。
            Target = IsUrl ? target : target.Trim('"'),
            Args = IsUrl || args.Length == 0 ? null : args,
            Process = process.Length == 0 ? null : process,
            Image = image,
        };
    }

    private void Type_Checked(object sender, RoutedEventArgs e)
    {
        // 画面の組み立て中は、まだ部品がそろっていません。
        if (ArgsPanel is null)
        {
            return;
        }

        TargetLabel.Content = IsUrl ? "URL（DMM・Steam・Epic Games のゲームを起動するもの）" : "exe の場所";
        BrowseButton.Visibility = ArgsPanel.Visibility = IsUrl ? Visibility.Collapsed : Visibility.Visible;
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "ランチャーまたはゲームの exe を選んでください",
            Filter = "プログラム (*.exe)|*.exe",
        };
        if (dialog.ShowDialog(this) == true)
        {
            TargetBox.Text = dialog.FileName;
        }
    }

    private void PickImageButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "ゲームの画像を選んでください",
            Filter = "画像 (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var (image, error) = GameImages.Read(dialog.FileName);
        ErrorText.Text = error ?? "";
        if (image is not null)
        {
            _picked = image;
            ShowImage(image);
        }
    }

    private void RemoveImageButton_Click(object sender, RoutedEventArgs e)
    {
        _picked = null;
        _imageName = null;
        ShowImage(null);
    }

    private void ShowImage(ImageSource? image)
    {
        Preview.Source = image;
        RemoveImageButton.IsEnabled = image is not null || _imageName is not null;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_picked is null)
        {
            Apply(ReadInput(_imageName));
            return;
        }

        var (name, error) = _images.Save(_picked);
        if (error is not null)
        {
            ErrorText.Text = error;
        }
        else if (!Apply(ReadInput(name)))
        {
            // 登録できなかったので、いま作ったコピーを残しません。
            _images.Delete(name);
        }
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this,
            $"「{_original!.DisplayName}」を一覧から外しますか？\n\nゲーム本体は消えません。プレイ時間の記録も残ります。",
            "ドットゲート", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
        {
            Apply(null);
        }
    }

    private bool Apply(GameEntry? game)
    {
        var error = _apply(game);
        if (error is null)
        {
            DialogResult = true;
            return true;
        }

        ErrorText.Text = error;
        return false;
    }
}
