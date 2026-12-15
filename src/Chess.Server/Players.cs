using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Chess.Protocol;

namespace Chess.Server;

/// <summary>Игрок. <c>Id</c> — хеш токена; сам токен сервер не хранит.</summary>
public sealed record Player(string Id, string Name)
{
    /// <summary>Достаёт игрока из заголовка Authorization, когда он указан параметром обработчика.</summary>
    public static ValueTask<Player?> BindAsync(HttpContext context)
    {
        const string scheme = "Bearer ";
        var header = context.Request.Headers.Authorization.ToString();
        var player = header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)
            ? context.RequestServices.GetRequiredService<PlayerStore>().Find(header[scheme.Length..].Trim())
            : null;
        return player is null
            ? throw new ApiException(StatusCodes.Status401Unauthorized, "Нужен токен игрока: POST /api/v1/players.")
            : ValueTask.FromResult<Player?>(player);
    }
}

public sealed class PlayerStore
{
    private const int MaxNameLength = 20;

    private readonly JsonFolder<Player> files;
    private readonly ConcurrentDictionary<string, Player> players;

    public PlayerStore(IConfiguration configuration)
    {
        files = new JsonFolder<Player>(Path.Combine(configuration["Data"]!, "players"));
        players = new(files.LoadAll().ToDictionary(player => player.Id));
    }

    public PlayerSession Register(string? name)
    {
        name = name?.Trim() ?? "";
        if (name.Length is 0 or > MaxNameLength || name.Any(char.IsControl))
        {
            throw new ApiException(StatusCodes.Status400BadRequest, $"Имя — от 1 до {MaxNameLength} символов.");
        }

        var token = RandomNumberGenerator.GetHexString(32, lowercase: true);
        var player = new Player(IdOf(token), name);
        players[player.Id] = player;
        files.Save(player.Id, player);
        return new PlayerSession(name, token);
    }

    public Player? Find(string token) => players.GetValueOrDefault(IdOf(token));

    private static string IdOf(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
