using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace GameLauncher.Core;

/// <summary>読み取り結果です。Error がある場合、Game は null です。</summary>
public sealed record ShortcutResult(GameEntry? Game, string? Error);

/// <summary>ショートカットの中身を読むだけのクラスです。起動も変更もしません。</summary>
public static class ShortcutReader
{
    private const long MaxFileBytes = 1024 * 1024;

    public static ShortcutResult Read(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return Fail("ショートカットのファイルを1つ落としてください（フォルダーなどは使えません）。");
            }

            var type = file.Extension.ToUpperInvariant();
            if (type == ".EXE")
            {
                return Exe(path, path, null);
            }

            if (type is not (".LNK" or ".URL"))
            {
                return Fail("使えるのは、ショートカット（.lnk、.url）と exe ファイルだけです。");
            }

            if (file.Length > MaxFileBytes)
            {
                return Fail("ショートカットのファイルが大きすぎます。");
            }

            return type == ".URL" ? ReadUrl(path) : ReadLink(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException
            or Win32Exception or ArgumentException)
        {
            return Fail($"ショートカットを読み取れませんでした。\n{ex.Message}");
        }
    }

    private static ShortcutResult ReadUrl(string path)
    {
        var inSection = false;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
            {
                inSection = line.Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase);
            }
            else if (inSection && line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
            {
                return new(new GameEntry { Name = NameOf(path), Type = "url", Target = line[4..].Trim() }, null);
            }
        }

        return Fail("ショートカットの中にURLが見つかりません。");
    }

    private static ShortcutResult ReadLink(string path)
    {
        var link = (IShellLinkW)(object)new ShellLink();
        try
        {
            // 読み取り専用で開きます。リンク先を探し直す処理（Resolve）は呼びません。
            ((IPersistFile)link).Load(path, 0);

            var target = new char[32768];
            link.GetPath(target, target.Length, IntPtr.Zero, 0);
            var arguments = new char[32768];
            link.GetArguments(arguments, arguments.Length);

            var exe = Text(target);
            return exe.Length == 0
                ? Fail("このショートカットには、プログラムの場所が入っていません。")
                : Exe(path, exe, Text(arguments));
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    private static ShortcutResult Exe(string shortcut, string target, string? arguments)
    {
        var args = SplitArguments(arguments);
        if (args.Any(a => a.Length == 0 || a.AsSpan().IndexOfAny('\r', '\n') >= 0))
        {
            return Fail("このショートカットの引数には、空の値か改行が含まれているため、読み込めません。");
        }

        return new(new GameEntry
        {
            Name = NameOf(shortcut),
            Type = "exe",
            Target = target,
            Args = args.Length == 0 ? null : args,
        }, null);
    }

    private static string NameOf(string path)
    {
        const string Suffix = " - ショートカット";
        var name = Path.GetFileNameWithoutExtension(path);
        return name.EndsWith(Suffix, StringComparison.Ordinal) ? name[..^Suffix.Length] : name;
    }

    /// <summary>Windows と同じ決まりで、1行の引数を1つずつに分けます。</summary>
    public static string[] SplitArguments(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return [];
        }

        // 先頭はプログラム名として特別に扱われるため、仮の名前を付けて、後で除きます。
        var list = CommandLineToArgvW("x " + arguments, out var count);
        if (list == IntPtr.Zero)
        {
            throw new Win32Exception();
        }

        try
        {
            return Enumerable.Range(1, count - 1)
                .Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, i * IntPtr.Size))!)
                .ToArray();
        }
        finally
        {
            Marshal.FreeHGlobal(list);
        }
    }

    private static string Text(char[] buffer) => new(buffer, 0, Math.Max(0, Array.IndexOf(buffer, '\0')));

    private static ShortcutResult Fail(string message) => new(null, message);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private sealed class ShellLink;

    // Windows の決まった並び順です。使わない項目も、順番を保つために必要です。
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] file, int size, IntPtr data, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription(IntPtr text, int size);
        void SetDescription(IntPtr text);
        void GetWorkingDirectory(IntPtr text, int size);
        void SetWorkingDirectory(IntPtr text);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] text, int size);
    }
}
