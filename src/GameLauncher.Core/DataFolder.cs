using System.Text.Json;

namespace GameLauncher.Core;

/// <summary>登録内容、遊んだ記録、画像、表示の設定をまとめて置くフォルダーです。</summary>
public static class DataFolder
{
    public const string Name = "DotGate";
    public const string Games = "games.json";
    public const string PlayTime = "playtime.json";
    public const string PlayDays = "playdays.json";
    public const string LastPlayed = "lastplayed.json";
    public const string Settings = "settings.json";
    public const string Images = "images";

    private static readonly string[] Records = [Games, PlayTime, PlayDays, LastPlayed];

    /// <summary>登録内容か遊んだ記録が、控えも含めて1つでもあるかです。</summary>
    public static bool HasRecords(string folder) => Records.Any(name =>
        File.Exists(Path.Combine(folder, name)) || File.Exists(RecordFile.BackupPath(Path.Combine(folder, name))));

    /// <summary>空の登録内容を置いて、新しく始めます。成功なら null、失敗なら理由です。</summary>
    public static string? CreateNew(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return $"保存先のフォルダーを作れませんでした。\n{ex.Message}";
        }

        return HasRecords(folder) ? null : GameConfig.Save(Path.Combine(folder, Games), []);
    }

    /// <summary>
    /// 記録一式をコピーし、同じ内容になったことを確かめます。元のファイルは変更も削除もしません。
    /// 変更先のファイルは上書きしません。失敗したときは、今回コピーした分だけを片付けます。
    /// </summary>
    public static string? Copy(string from, string to)
    {
        List<string> made = [];
        try
        {
            foreach (var source in FilesToCopy(from))
            {
                var target = Path.Combine(to, Path.GetRelativePath(from, source));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target))
                {
                    throw new IOException($"同じ名前のファイルがすでにあります: {target}");
                }

                made.Add(target);
                File.Copy(source, target);
                if (!File.ReadAllBytes(source).AsSpan().SequenceEqual(File.ReadAllBytes(target)))
                {
                    throw new IOException($"コピーした内容が元と一致しません: {target}");
                }
            }

            return null;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            foreach (var path in made)
            {
                TryDelete(path);
            }

            return $"記録をコピーできませんでした。元の記録はそのまま残っています。\n{ex.Message}";
        }
    }

    /// <summary>変更先にある別の記録を、消さずに同じ場所の中の別のフォルダーへ移してから、コピーします。</summary>
    public static string? CopyKeepingOther(string from, string to)
    {
        var aside = Path.Combine(to, "以前の記録-" + RecordFile.Stamp());
        List<(string Old, string New)> moved = [];
        string? error;
        try
        {
            foreach (var source in FilesToCopy(to))
            {
                var target = Path.Combine(aside, Path.GetRelativePath(to, source));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(source, target);
                moved.Add((source, target));
            }

            error = Copy(from, to);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            error = $"変更先にある記録を、別のフォルダーに移せませんでした。\n{ex.Message}";
        }

        if (error is null)
        {
            return null;
        }

        try
        {
            moved.ForEach(m => File.Move(m.New, m.Old));
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return $"{error}\n\n変更先にあった記録は、次のフォルダーに残っています。\n{aside}";
        }

        return error;
    }

    /// <summary>登録内容か遊んだ記録を、最後に保存した日時です。</summary>
    public static DateTime LastSaved(string folder) => Records
        .SelectMany(name => new[] { Path.Combine(folder, name), RecordFile.BackupPath(Path.Combine(folder, name)) })
        .Where(File.Exists).Select(File.GetLastWriteTime).DefaultIfEmpty().Max();

    /// <summary>選ばれた場所にほかのファイルがあるときは、混ざらないように、その中の DotGate フォルダーを使います。</summary>
    public static string TargetFor(string picked) =>
        HasRecords(picked) || !Directory.Exists(picked) || !Directory.EnumerateFileSystemEntries(picked).Any()
            ? picked
            : Path.Combine(picked, Name);

    public static bool IsSame(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    public static bool IsInside(string path, string folder) => IsSame(path, folder)
        || Normalize(path).StartsWith(
            Path.TrimEndingDirectorySeparator(Normalize(folder)) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    internal static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException
        or ArgumentException or NotSupportedException or System.Security.SecurityException;

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // 控え（.bak）と、別の名前で残した壊れたファイルも含めます。書きかけの .tmp は含めません。
    private static List<string> FilesToCopy(string folder)
    {
        var files = Records.Append(Settings).SelectMany(name =>
            Directory.EnumerateFiles(folder, name + "*")
                .Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)));
        var images = Path.Combine(folder, Images);
        return [.. files, .. Directory.Exists(images) ? Directory.EnumerateFiles(images, "*.png") : []];
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
        }
    }
}

/// <summary>読み込み結果です。Folder も Error も null のときは、まだ決めていません。</summary>
public sealed record LocationResult(string? Folder, string? Error);

/// <summary>どのフォルダーに保存しているかの覚え書きです。</summary>
public static class LocationFile
{
    private sealed record Location(string? Folder);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static LocationResult Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new(null, null);
            }

            if (JsonSerializer.Deserialize<Location>(File.ReadAllText(path), Options)?.Folder is { } folder
                && Path.IsPathFullyQualified(folder))
            {
                return new(folder, null);
            }
        }
        catch (Exception ex) when (DataFolder.IsFileError(ex) || ex is JsonException)
        {
        }

        return new(null, $"保存先の覚え書きを読めませんでした。\n{path}");
    }

    public static string? Save(string path, string folder)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            RecordFile.Write(path, JsonSerializer.Serialize(new Location(folder), Options));
            return null;
        }
        catch (Exception ex) when (DataFolder.IsFileError(ex))
        {
            return $"保存先の覚え書きを保存できませんでした。\n{ex.Message}";
        }
    }
}
