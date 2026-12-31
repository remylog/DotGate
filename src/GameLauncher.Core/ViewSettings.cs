using System.Text.Json;

namespace GameLauncher.Core;

/// <summary>一覧の見せ方です。</summary>
public enum GameView
{
    Grid,
    List,
}

/// <summary>選んだ表示と並び順です。</summary>
public sealed record ViewChoice(GameView View = GameView.Grid, GameOrder Order = GameOrder.Name);

/// <summary>選んだ表示と並び順を settings.json に残します。</summary>
public static class ViewSettings
{
    private sealed record Settings(string? View, string? Order);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>まだ選んでいない、または読めないときは、グリッドと名前順にします。見た目だけの設定なので、エラーにはしません。</summary>
    public static ViewChoice Load(string path)
    {
        try
        {
            if (File.Exists(path)
                && JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Options) is { } settings)
            {
                return new(settings.View == "list" ? GameView.List : GameView.Grid, settings.Order switch
                {
                    "recent" => GameOrder.Recent,
                    "playtime" => GameOrder.PlayTime,
                    "free" => GameOrder.Free,
                    _ => GameOrder.Name,
                });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return new();
    }

    /// <summary>成功なら null、失敗なら理由を返します。</summary>
    public static string? Save(string path, ViewChoice choice)
    {
        try
        {
            var settings = new Settings(choice.View == GameView.List ? "list" : "grid", choice.Order switch
            {
                GameOrder.Recent => "recent",
                GameOrder.PlayTime => "playtime",
                GameOrder.Free => "free",
                _ => "name",
            });
            File.WriteAllText(path, JsonSerializer.Serialize(settings, Options));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"選んだ表示を保存できませんでした。{ex.Message}";
        }
    }
}
