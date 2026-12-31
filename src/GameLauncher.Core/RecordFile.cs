namespace GameLauncher.Core;

/// <summary>
/// 登録内容と遊んだ記録を、壊れにくい手順で書きます。同じ内容の控え（.bak）も残します。
/// </summary>
public static class RecordFile
{
    public static string BackupPath(string path) => path + ".bak";

    /// <summary>元のファイル、控えの順に書きます。途中で電源が切れても、どちらかは残ります。</summary>
    public static void Write(string path, string text)
    {
        Replace(path, text);
        TryWriteBackup(path, text);
    }

    /// <summary>正しく読めたファイルの控えがない、または古いときに、控えを作ります。</summary>
    public static void KeepBackup(string path)
    {
        try
        {
            var text = File.ReadAllText(path);
            var backup = BackupPath(path);
            if (!File.Exists(backup) || File.ReadAllText(backup) != text)
            {
                TryWriteBackup(path, text);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>控えから戻します。壊れたファイルは消さずに、別の名前で残します。成功なら null、失敗なら理由です。</summary>
    public static string? Restore(string path)
    {
        try
        {
            var text = File.ReadAllText(BackupPath(path));
            if (File.Exists(path))
            {
                File.Copy(path, $"{path}.broken-{Stamp()}");
            }

            Replace(path, text);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"控えから戻せませんでした。\n{ex.Message}";
        }
    }

    /// <summary>控えを使わずに始めるとき、新しい記録で上書きされないように、別の名前で残します。</summary>
    public static void SetBackupAside(string path)
    {
        try
        {
            File.Move(BackupPath(path), $"{BackupPath(path)}-{Stamp()}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    internal static string Stamp() => DateTime.Now.ToString("yyyyMMdd-HHmmssfff", System.Globalization.CultureInfo.InvariantCulture);

    // 元のファイルは保存できているので、控えだけの失敗では止めません。次の保存でまた書きます。
    private static void TryWriteBackup(string path, string text)
    {
        try
        {
            Replace(BackupPath(path), text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>別のファイルに書き、ディスクに届いてから置き換えます。</summary>
    private static void Replace(string path, string text)
    {
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
    }
}
