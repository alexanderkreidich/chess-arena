using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Chess.Protocol;

namespace Chess.Sdk;

/// <summary>Клиент по HTTP. Без токена можно только смотреть партии.</summary>
public sealed class ChessHttpClient : IChessClient
{
    private const string Games = "api/v1/games";
    private const string Players = "api/v1/players";

    /// <summary>
    /// Один на всю программу: соединения переиспользуются, сколько бы клиентов ни создали.
    /// Срок жизни соединения нужен, чтобы заметить смену адреса сервера в DNS.
    /// </summary>
    private static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });

    private readonly Uri server;
    private readonly AuthenticationHeaderValue? authorization;

    public ChessHttpClient(string server, string? token = null)
    {
        if (!Uri.TryCreate(server.TrimEnd('/') + "/", UriKind.Absolute, out var address)
            || address.Scheme is not ("http" or "https"))
        {
            throw new ChessServerException(null, $"Неверный адрес сервера: «{server}». Пример: http://localhost:5080");
        }

        this.server = address;
        authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
    }

    public Task<PlayerSession> RegisterAsync(string name, CancellationToken ct = default) =>
        SendAsync<PlayerSession>(HttpMethod.Post, Players, new CreatePlayerRequest(name), ct);

    /// <summary>Знает ли сервер наш токен.</summary>
    public async Task<bool> IsTokenValidAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await SendAsync(HttpMethod.Get, $"{Players}/me", null, ct);
            return true;
        }
        catch (ChessServerException e) when (e.Status == HttpStatusCode.Unauthorized)
        {
            return false;
        }
    }

    public Task<IReadOnlyList<GameState>> ListGamesAsync(GameStatus? status, CancellationToken ct) =>
        SendAsync<IReadOnlyList<GameState>>(HttpMethod.Get, status is null ? Games : $"{Games}?status={status}", null, ct);

    public Task<Seat> CreateGameAsync(CreateGameRequest request, CancellationToken ct) =>
        SendAsync<Seat>(HttpMethod.Post, Games, request, ct);

    public Task<Seat> JoinGameAsync(string id, CancellationToken ct) =>
        SendAsync<Seat>(HttpMethod.Post, $"{Games}/{Uri.EscapeDataString(id)}/join", null, ct);

    public Task<GameState> GetGameAsync(string id, CancellationToken ct) =>
        SendAsync<GameState>(HttpMethod.Get, $"{Games}/{Uri.EscapeDataString(id)}", null, ct);

    public Task<GameState> MoveAsync(string id, MoveRequest request, CancellationToken ct) =>
        SendAsync<GameState>(HttpMethod.Post, $"{Games}/{Uri.EscapeDataString(id)}/moves", request, ct);

    public Task<GameState> ResignAsync(string id, CancellationToken ct) =>
        SendAsync<GameState>(HttpMethod.Post, $"{Games}/{Uri.EscapeDataString(id)}/resign", null, ct);

    public Task<GameState> OfferDrawAsync(string id, CancellationToken ct) =>
        SendAsync<GameState>(HttpMethod.Post, $"{Games}/{Uri.EscapeDataString(id)}/draw", null, ct);

    public async Task<string> GetPgnAsync(string id, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Get, $"{Games}/{Uri.EscapeDataString(id)}/pgn", null, ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    public async IAsyncEnumerable<GameState> WatchGameAsync(string id, [EnumeratorCancellation] CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Get, $"{Games}/{Uri.EscapeDataString(id)}/events", null, ct);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var events = SseParser
            .Create(stream, (_, data) => JsonSerializer.Deserialize<GameState>(data, ChessJson.Options)!)
            .EnumerateAsync(ct)
            .GetAsyncEnumerator(ct);
        await using (events)
        {
            while (await MoveNextAsync(events))
            {
                yield return events.Current.Data;
            }
        }
    }

    private static async Task<bool> MoveNextAsync(IAsyncEnumerator<SseItem<GameState>> events)
    {
        try
        {
            return await events.MoveNextAsync();
        }
        catch (IOException e)
        {
            throw new ChessServerException(null, "Связь с сервером оборвалась.", e);
        }
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var response = await SendAsync(method, path, body, ct);
        return (await response.Content.ReadFromJsonAsync<T>(ChessJson.Options, ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(server, path));
        request.Headers.Authorization = authorization;
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: ChessJson.Options);
        }

        HttpResponseMessage response;
        try
        {
            response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (HttpRequestException e)
        {
            throw new ChessServerException(null, $"Сервер {server} недоступен.", e);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            throw new ChessServerException(response.StatusCode, await ReadErrorAsync(response, ct));
        }
    }

    /// <summary>Сервер объясняет отказ в поле <c>detail</c> (RFC 9457).</summary>
    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (problem.ValueKind == JsonValueKind.Object && problem.TryGetProperty("detail", out var detail))
            {
                return detail.ToString();
            }
        }
        catch (JsonException)
        {
            // По этому адресу отвечает не шахматный сервер.
        }

        return $"Сервер ответил {(int)response.StatusCode}.";
    }
}
