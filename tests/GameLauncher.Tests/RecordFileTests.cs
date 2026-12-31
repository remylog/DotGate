using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

public sealed class RecordFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    private string Target => Path.Combine(_folder, "playtime.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Save_keeps_the_same_content_as_a_backup()
    {
        Assert.Null(PlayTimeStore.Save(Target, new Dictionary<string, double> { ["見本"] = 100 }));
        Assert.Null(PlayTimeStore.Save(Target, new Dictionary<string, double> { ["見本"] = 200 }));

        Assert.Equal(200, PlayTimeStore.Load(RecordFile.BackupPath(Target)).Totals["見本"]);
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0\0\0\0")]
    public void Restore_brings_back_the_record_and_keeps_the_broken_file(string broken)
    {
        PlayTimeStore.Save(Target, new Dictionary<string, double> { ["見本"] = 100 });
        File.WriteAllText(Target, broken);
        Assert.NotNull(PlayTimeStore.Load(Target).Error);

        Assert.Null(RecordFile.Restore(Target));

        Assert.Equal(100, PlayTimeStore.Load(Target).Totals["見本"]);
        Assert.Equal(broken, File.ReadAllText(Assert.Single(Directory.GetFiles(_folder, "*.broken-*"))));
    }

    [Fact]
    public void KeepBackup_makes_a_backup_of_an_existing_record()
    {
        File.WriteAllText(Target, "{\"見本\": 5}");
        RecordFile.KeepBackup(Target);
        Assert.Equal(5, PlayTimeStore.Load(RecordFile.BackupPath(Target)).Totals["見本"]);
    }

    [Fact]
    public void A_failed_save_leaves_the_backup_alone()
    {
        PlayTimeStore.Save(Target, new Dictionary<string, double> { ["見本"] = 100 });
        File.SetAttributes(Target, FileAttributes.ReadOnly);
        try
        {
            Assert.NotNull(PlayTimeStore.Save(Target, new Dictionary<string, double> { ["見本"] = 200 }));
            Assert.Equal(100, PlayTimeStore.Load(RecordFile.BackupPath(Target)).Totals["見本"]);
        }
        finally
        {
            File.SetAttributes(Target, FileAttributes.Normal);
        }
    }
}
