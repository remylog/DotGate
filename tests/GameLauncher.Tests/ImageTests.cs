using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public class ImageTests
{
    private static string NewFolder() => Directory.CreateTempSubdirectory("launcher-test-").FullName;

    private static string WritePng(string folder, int width, int height)
    {
        var path = Path.Combine(folder, "source.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(
            width, height, 96, 96, PixelFormats.Bgr24, null, new byte[width * 3 * height], width * 3)));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }

    [Theory]
    [InlineData(800, 400, 192)]
    [InlineData(400, 800, 192)]
    [InlineData(50, 30, 30)]
    public void Picked_image_is_copied_as_a_small_square(int width, int height, int side)
    {
        var folder = NewFolder();
        var source = WritePng(folder, width, height);
        var before = File.ReadAllBytes(source);
        var images = new GameImages(Path.Combine(folder, "images"));

        var (name, error) = images.Save(GameImages.Read(source).Image!);

        Assert.Null(error);
        var loaded = Assert.IsAssignableFrom<BitmapSource>(images.Load(name));
        Assert.Equal((side, side), (loaded.PixelWidth, loaded.PixelHeight));
        Assert.Equal(before, File.ReadAllBytes(source));

        images.Delete(name);
        Assert.Null(images.Load(name));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void Broken_image_is_reported()
    {
        var path = Path.Combine(NewFolder(), "broken.png");
        File.WriteAllText(path, "not an image");

        var (image, error) = GameImages.Read(path);

        Assert.Null(image);
        Assert.NotNull(error);
    }

    [Fact]
    public void Names_pointing_outside_the_folder_are_ignored()
    {
        var folder = NewFolder();
        var source = WritePng(folder, 10, 10);
        var images = new GameImages(Path.Combine(folder, "images"));

        foreach (var name in new[] { null, "", @"..\source.png", source, @"\\server\share\a.png" })
        {
            Assert.Null(images.Load(name));
            images.Delete(name);
        }

        Assert.True(File.Exists(source));
    }

    [Fact]
    public void Exe_icon_is_read_and_missing_icon_is_null()
    {
        var system = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var noIcon = Path.Combine(NewFolder(), "empty.exe");
        File.WriteAllText(noIcon, "not a program");

        Assert.NotNull(ExeIcon.Load(Path.Combine(system, "explorer.exe")));
        Assert.Null(ExeIcon.Load(noIcon));
        Assert.Null(ExeIcon.Load(noIcon + ".missing.exe"));
    }

    [Fact]
    public void Image_name_is_kept_in_the_saved_games()
    {
        var path = Path.Combine(NewFolder(), "games.json");
        GameEntry[] games = [new() { Name = "a", Type = "exe", Target = @"C:\g\g.exe", Image = "a.png" }];

        Assert.Null(GameConfig.Save(path, games));

        Assert.Equal("a.png", Assert.Single(GameConfig.Load(path).Games).Image);
    }

    [Theory]
    [InlineData("見本の森", "見")]
    [InlineData(" Zulu", "Z")]
    public void Initial_is_the_first_letter(string name, string initial) =>
        Assert.Equal(initial, new GameRow(new() { Name = name }).Initial);
}
