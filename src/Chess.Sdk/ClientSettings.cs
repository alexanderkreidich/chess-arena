using System.Text.Encodings.Web;
using System.Text.Json;
using Chess.Protocol;

namespace Chess.Sdk;

/// <summary>Общие настройки клиентов на C#. Клиент добавляет свои в наследнике.</summary>
public class ClientSettings
{
    private static readonly JsonSerializerOptions FileOptions = new(ChessJson.Options)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // файл читает человек: кириллица без \u0421
    };

    public string Server { get; set; } = "http://localhost:5080";

    public string Name { get; set; } = Environment.UserName;

    /// <summary>Токены по ключу «сервер|имя»: под одним именем игрок возвращается в свои партии.</summary>
    public Dictionary<string, string> Tokens { get; set; } = [];

    /// <summary>Папка настроек. Переменная <c>CHESS_ARENA_HOME</c> позволяет завести отдельную.</summary>
    public static string Folder { get; } =
        Environment.GetEnvironmentVariable("CHESS_ARENA_HOME") is { Length: > 0 } home
            ? home
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChessArena");

    public static T Load<T>(string fileName) where T : ClientSettings, new()
    {
        var path = Path.Combine(Folder, fileName);
        if (!File.Exists(path))
        {
            return new T();
        }

        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), FileOptions) ?? new T();
        }
        catch (JsonException)
        {
            // Испорченный файл не должен мешать запуску, но и терять его нельзя: в нём токены.
            File.Move(path, path + ".broken", overwrite: true);
            return new T();
        }
    }

    public void Save(string fileName)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, fileName);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, GetType(), FileOptions));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    /// <summary>Подключается под указанным именем; при первом входе или после сброса сервера регистрируется.</summary>
    /// <returns>Клиент и признак того, что появился новый токен и настройки пора сохранить.</returns>
    public async Task<(IChessClient Client, bool IsNew)> ConnectAsync(string server, string name, CancellationToken ct = default)
    {
        var key = $"{server}|{name}";
        if (Tokens.TryGetValue(key, out var token))
        {
            var known = new ChessHttpClient(server, token);
            if (await known.IsTokenValidAsync(ct))
            {
                return (known, false);
            }
        }

        var session = await new ChessHttpClient(server).RegisterAsync(name, ct);
        Tokens[key] = session.Token;
        return (new ChessHttpClient(server, session.Token), true);
    }
}
