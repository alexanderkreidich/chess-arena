using System.Net;
using Chess.Protocol;

namespace Chess.Sdk;

/// <summary>Всё, что умеет клиент шахматного сервера. Ошибки — <see cref="ChessServerException"/>.</summary>
public interface IChessClient
{
    Task<IReadOnlyList<GameState>> ListGamesAsync(GameStatus? status = null, CancellationToken ct = default);

    Task<Seat> CreateGameAsync(CreateGameRequest request, CancellationToken ct = default);

    /// <summary>Садится за доску. Повторный вызов возвращает игрока на его место.</summary>
    Task<Seat> JoinGameAsync(string id, CancellationToken ct = default);

    Task<GameState> GetGameAsync(string id, CancellationToken ct = default);

    /// <summary>Текущее состояние и все следующие, пока партия не закончится или не оборвётся связь.</summary>
    IAsyncEnumerable<GameState> WatchGameAsync(string id, CancellationToken ct = default);

    Task<GameState> MoveAsync(string id, MoveRequest request, CancellationToken ct = default);

    /// <summary>Сдаётся. Партия, в которую ещё никто не вошёл, отменяется.</summary>
    Task<GameState> ResignAsync(string id, CancellationToken ct = default);

    /// <summary>Предлагает ничью или принимает предложение соперника.</summary>
    Task<GameState> OfferDrawAsync(string id, CancellationToken ct = default);

    Task<string> GetPgnAsync(string id, CancellationToken ct = default);
}

/// <summary>Сервер отказал или недоступен (тогда <c>Status == null</c>). Текст можно показать игроку.</summary>
public sealed class ChessServerException(HttpStatusCode? status, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public HttpStatusCode? Status { get; } = status;
}
