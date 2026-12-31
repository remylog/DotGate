using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GameLauncher.Core;

/// <summary>PCの状態の確認と、プログラムの開始です。テストでは差し替えます。</summary>
public interface ISystem
{
    bool FileExists(string path);
    bool IsNetworkDrive(string path);
    bool IsSchemeRegistered(string scheme);
    void Start(ProcessStartInfo info);
}

public sealed class WindowsSystem : ISystem
{
    public bool FileExists(string path) => File.Exists(path);

    public bool IsNetworkDrive(string path) =>
        new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network;

    public bool IsSchemeRegistered(string scheme)
    {
        using var key = Registry.ClassesRoot.OpenSubKey($@"{scheme}\shell\open\command");
        return key is not null;
    }

    public void Start(ProcessStartInfo info)
    {
        using var process = Process.Start(info);
    }
}

/// <summary>Error が null なら、Windows への起動の依頼に成功しています。</summary>
public sealed record LaunchResult(string? Error)
{
    public bool Ok => Error is null;
}

public sealed partial class Launcher(ISystem system)
{
    private const string DmmScheme = "dmmgameplayer";

    // 別のコマンドを実行できるプログラムは、登録されていても起動しません。
    private static readonly HashSet<string> BlockedPrograms = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd.exe", "powershell.exe", "pwsh.exe", "powershell_ise.exe", "wscript.exe",
        "cscript.exe", "mshta.exe", "rundll32.exe", "regsvr32.exe", "wsl.exe",
        "bash.exe", "conhost.exe", "wt.exe", "msiexec.exe",
    };

    private const int ErrorCancelled = 1223;

    // Steam と Epic Games は、「ゲームを1本起動する」形だけを許可します。購入、設定、削除などのURLは開きません。
    [GeneratedRegex(@"\Asteam://rungameid/[1-9][0-9]{0,9}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SteamUrl();

    [GeneratedRegex(@"\Acom\.epicgames\.launcher://apps/[A-Za-z0-9_-]{1,64}(%3A[A-Za-z0-9_-]{1,64}){2}\?action=launch&silent=true\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex EpicUrl();

    /// <summary>開いてよい形のURLかどうかです。</summary>
    public static bool IsAllowedUrl(string url) =>
        url.StartsWith(DmmScheme + "://", StringComparison.OrdinalIgnoreCase)
        || SteamUrl().IsMatch(url) || EpicUrl().IsMatch(url);

    public LaunchResult Launch(GameEntry game) => Run(game, system.Start);

    /// <summary>起動せずに、起動できる登録かどうかだけを調べます。問題がなければ null です。</summary>
    public string? Check(GameEntry game) => Run(game, _ => { }).Error;

    private LaunchResult Run(GameEntry game, Action<ProcessStartInfo> start)
    {
        try
        {
            return game.Type switch
            {
                "url" => LaunchUrl(game, start),
                "exe" => LaunchExe(game, start),
                _ => Fail("type には url か exe を指定してください。"),
            };
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return Fail("起動がキャンセルされました（Windows の確認画面で「いいえ」が選ばれました）。");
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException
            or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            return Fail($"起動に失敗しました。\n{ex.Message}");
        }
    }

    private LaunchResult LaunchUrl(GameEntry game, Action<ProcessStartInfo> start)
    {
        var url = game.Target ?? "";
        if (!IsAllowedUrl(url))
        {
            return Fail("許可していない形式のURLです。使えるのは、dmmgameplayer:// で始まるものと、"
                + "Steam・Epic Games のゲームを起動するものだけです。");
        }

        var scheme = url[..url.IndexOf(':')];

        // 空白や引用符は、受け取る側で別の引数と解釈されるおそれがあります。
        if (url.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '\'' or '\\'))
        {
            return Fail("URLに、空白・引用符・\\ などの使えない文字が含まれています。");
        }

        if (game.Args is { Count: > 0 })
        {
            return Fail("url 方式では args を指定できません。");
        }

        if (!system.IsSchemeRegistered(scheme))
        {
            return Fail($"{scheme}:// を開くアプリが見つかりません。公式ランチャーがインストールされているか確認してください。");
        }

        start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        return new LaunchResult(null);
    }

    private LaunchResult LaunchExe(GameEntry game, Action<ProcessStartInfo> start)
    {
        var target = game.Target ?? "";

        // 「C:\...」の形だけを許可します。ネットワーク上の場所や相対パスは使えません。
        if (target.Length < 4 || !char.IsAsciiLetter(target[0]) || target[1] != ':'
            || target[2] is not ('\\' or '/') || target.IndexOf(':', 2) >= 0)
        {
            return Fail($"exe の場所は、C:\\ などで始まるPC内のパスで指定してください。\n{target}");
        }

        var path = Path.GetFullPath(target);
        if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return Fail($"指定できるのは .exe ファイルだけです。\n{target}");
        }

        if (BlockedPrograms.Contains(Path.GetFileName(path)))
        {
            return Fail($"安全のため、このプログラムは起動できません。\n{Path.GetFileName(path)}");
        }

        var args = game.Args ?? [];
        if (args.Any(a => a is null))
        {
            return Fail("args に空の値（null）があります。");
        }

        if (!system.FileExists(path))
        {
            return Fail($"ファイルが見つかりません。\n{path}");
        }

        if (system.IsNetworkDrive(path))
        {
            return Fail($"ネットワークドライブ上のプログラムは起動できません。\n{path}");
        }

        // UseShellExecute を使うと、管理者権限が必要な場合に Windows の確認画面が出ます。
        // cmd.exe は経由しません。
        var info = new ProcessStartInfo
        {
            FileName = path,
            WorkingDirectory = Path.GetDirectoryName(path)!,
            UseShellExecute = true,
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg!);
        }

        start(info);
        return new LaunchResult(null);
    }

    private static LaunchResult Fail(string message) => new(message);
}
