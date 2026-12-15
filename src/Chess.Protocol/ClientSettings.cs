using System.Text.Json;

namespace Chess.Protocol;

/// <summary>Общие настройки клиентов на C#. Клиент добавляет свои в наследнике.</summary>
public class ClientSettings
{
    private static readonly JsonSerializerOptions FileOptions = new(ChessJson.Options) { WriteIndented = true };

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

    /// <summary>Подключается под именем <see cref="Name"/>; при первом входе или после сброса сервера регистрируется.</summary>
    public async Task<IChessClient> ConnectAsync(CancellationToken ct = default)
    {
        var key = $"{Server}|{Name}";
        if (Tokens.TryGetValue(key, out var token))
        {
            var known = new ChessHttpClient(Server, token);
            if (await known.IsTokenValidAsync(ct))
            {
                return known;
            }
        }

        var session = await new ChessHttpClient(Server).RegisterAsync(Name, ct);
        Tokens[key] = session.Token;
        return new ChessHttpClient(Server, session.Token);
    }
}
