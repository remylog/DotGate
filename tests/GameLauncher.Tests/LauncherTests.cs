using System.ComponentModel;
using System.Diagnostics;
using GameLauncher.Core;
using Xunit;

namespace GameLauncher.Tests;

/// <summary>実際には何も起動せず、起動しようとした内容を記録します。</summary>
internal sealed class FakeSystem : ISystem
{
    public List<ProcessStartInfo> Started { get; } = [];
    public bool Exists { get; init; } = true;
    public bool Network { get; init; }
    public bool Registered { get; init; } = true;
    public Exception? StartError { get; init; }

    public bool FileExists(string path) => Exists;
    public bool IsNetworkDrive(string path) => Network;
    public bool IsSchemeRegistered(string scheme) => Registered;

    public void Start(ProcessStartInfo info)
    {
        if (StartError is not null)
        {
            throw StartError;
        }

        Started.Add(info);
    }
}

public class LauncherTests
{
    private static GameEntry Exe(string? target, params string?[] args) =>
        new() { Name = "t", Type = "exe", Target = target, Args = args };

    private static GameEntry Url(string? target) => new() { Name = "t", Type = "url", Target = target };

    private static void AssertRejected(GameEntry game, FakeSystem? system = null)
    {
        system ??= new FakeSystem();
        var result = new Launcher(system).Launch(game);
        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.Empty(system.Started);
    }

    [Fact]
    public void Exe_passes_arguments_separately_and_uses_its_folder()
    {
        var system = new FakeSystem();
        var result = new Launcher(system).Launch(
            Exe(@"C:\Program Files\Game\launcher.exe", "--game", "A B & calc"));

        Assert.True(result.Ok);
        var info = Assert.Single(system.Started);
        Assert.Equal(@"C:\Program Files\Game\launcher.exe", info.FileName);
        Assert.Equal(@"C:\Program Files\Game", info.WorkingDirectory);
        Assert.Equal(["--game", "A B & calc"], info.ArgumentList);
        Assert.Empty(info.Arguments);
    }

    [Theory]
    [InlineData("dmmgameplayer://play/SAMPLE/dummyquest/cl/win")]
    [InlineData("steam://rungameid/999999999")]
    [InlineData("com.epicgames.launcher://apps/0123456789ab%3Aba9876543210%3ASampleApp?action=launch&silent=true")]
    public void Url_is_opened_as_is(string url)
    {
        var system = new FakeSystem();
        var result = new Launcher(system).Launch(Url(url));

        Assert.True(result.Ok);
        Assert.Equal(url, Assert.Single(system.Started).FileName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://example.com/")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("steam://rungameid/")]
    [InlineData("steam://rungameid/0")]
    [InlineData("steam://rungameid/1/")]
    [InlineData("steam://rungameid/1//-applaunch")]
    [InlineData("steam://rungameid/1\n")]
    [InlineData("steam://rungameid/12345678901")]
    [InlineData("steam://rungameid/１")]
    [InlineData("steam://run/1")]
    [InlineData("steam://uninstall/1")]
    [InlineData("steam://purchase/1")]
    [InlineData("steam://openurl/https://example.com/")]
    [InlineData("com.epicgames.launcher://store/p/game")]
    [InlineData("com.epicgames.launcher://apps/ns%3Aitem%3Aapp")]
    [InlineData("com.epicgames.launcher://apps/ns%3Aitem%3Aapp?action=uninstall&silent=true")]
    [InlineData("com.epicgames.launcher://apps/ns%3Aitem%3Aapp?action=launch&silent=true&x=1")]
    [InlineData("com.epicgames.launcher://apps/ns%3Aitem?action=launch&silent=true")]
    [InlineData("com.epicgames.launcher://apps/ns%3Aitem%3A..%2Fapp?action=launch&silent=true")]
    [InlineData("com.epicgames.launcher://apps/%3A%3A?action=launch&silent=true")]
    [InlineData("ms-settings:")]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    [InlineData(" dmmgameplayer://play")]
    [InlineData("dmmgameplayer://play --extra")]
    [InlineData("dmmgameplayer://play\" --extra")]
    [InlineData("dmmgameplayer://play\n")]
    public void Unsafe_urls_are_rejected(string? url) => AssertRejected(Url(url));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("launcher.exe")]
    [InlineData(@"..\launcher.exe")]
    [InlineData(@"C:launcher.exe")]
    [InlineData(@"\\server\share\launcher.exe")]
    [InlineData(@"\\?\C:\Game\launcher.exe")]
    [InlineData(@"C:\Game\readme.txt:hidden.exe")]
    [InlineData(@"C:\Game\run.bat")]
    [InlineData(@"C:\Game\run.lnk")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData(@"C:\Windows\System32\CMD.EXE")]
    [InlineData(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe")]
    [InlineData(@"C:\Program Files\PowerShell\7\pwsh.exe")]
    [InlineData(@"C:\Game\..\Windows\System32\mshta.exe")]
    public void Unsafe_exe_paths_are_rejected(string? path) => AssertRejected(Exe(path));

    [Fact]
    public void Missing_file_is_reported() =>
        AssertRejected(Exe(@"C:\none\a.exe"), new FakeSystem { Exists = false });

    [Fact]
    public void Network_drive_is_rejected() =>
        AssertRejected(Exe(@"Z:\a.exe"), new FakeSystem { Network = true });

    [Fact]
    public void Unregistered_scheme_is_reported() =>
        AssertRejected(Url("dmmgameplayer://play"), new FakeSystem { Registered = false });

    [Fact]
    public void Null_argument_is_rejected() => AssertRejected(Exe(@"C:\a\a.exe", "x", null));

    [Fact]
    public void Url_with_args_is_rejected() => AssertRejected(
        new GameEntry { Type = "url", Target = "dmmgameplayer://play", Args = ["x"] });

    [Theory]
    [InlineData(null)]
    [InlineData("cmd")]
    public void Unknown_type_is_rejected(string? type) =>
        AssertRejected(new GameEntry { Type = type, Target = @"C:\a.exe" });

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(1223)]
    public void Start_failure_becomes_a_message(int code) =>
        AssertRejected(Exe(@"C:\a\a.exe"), new FakeSystem { StartError = new Win32Exception(code) });
}
