using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameLauncher;

/// <summary>ゲーム画像の置き場所です。選んだ画像は、小さな正方形にしてコピーします。元の画像は変更しません。</summary>
public sealed class GameImages(string folder)
{
    private const int Size = 192;

    /// <summary>PC内の画像を読み、中央を正方形に切り抜きます。</summary>
    public static (BitmapSource? Image, string? Error) Read(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var (width, height) = (frame.PixelWidth, frame.PixelHeight);
            stream.Position = 0;

            // 大きな画像でもメモリを使いすぎないように、縮めながら読みます。
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            if (Math.Min(width, height) > Size)
            {
                if (width < height)
                {
                    image.DecodePixelWidth = Size;
                }
                else
                {
                    image.DecodePixelHeight = Size;
                }
            }

            image.EndInit();

            var side = Math.Min(image.PixelWidth, image.PixelHeight);
            var square = new CroppedBitmap(image, new Int32Rect(
                (image.PixelWidth - side) / 2, (image.PixelHeight - side) / 2, side, side));
            square.Freeze();
            return (square, null);
        }
        catch (Exception ex) when (IsImageError(ex))
        {
            return (null, "この画像は読み込めませんでした。PNG か JPEG の画像を選んでください。");
        }
    }

    /// <summary>画像を保存し、付けたファイル名を返します。</summary>
    public (string? Name, string? Error) Save(BitmapSource image)
    {
        var name = $"{Guid.NewGuid():N}.png";
        try
        {
            Directory.CreateDirectory(folder);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(Path.Combine(folder, name));
            encoder.Save(stream);
            return (name, null);
        }
        catch (Exception ex) when (IsImageError(ex))
        {
            Delete(name);
            return (null, $"画像を保存できませんでした。\n{ex.Message}");
        }
    }

    /// <summary>保存した画像を読みます。指定がない、または読めないときは null です。</summary>
    public ImageSource? Load(string? name) => IsPlainName(name) ? Read(Path.Combine(folder, name!)).Image : null;

    /// <summary>コピーした画像を消します。消せなくても、動作に影響はありません。</summary>
    public void Delete(string? name)
    {
        if (!IsPlainName(name))
        {
            return;
        }

        try
        {
            File.Delete(Path.Combine(folder, name!));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    // games.json に別の場所が書かれていても、画像のフォルダーの外には触れません。
    private static bool IsPlainName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private static bool IsImageError(Exception ex) => ex is IOException or UnauthorizedAccessException
        or NotSupportedException or FormatException or ArgumentException or InvalidOperationException
        or ArithmeticException or COMException or OutOfMemoryException;
}
