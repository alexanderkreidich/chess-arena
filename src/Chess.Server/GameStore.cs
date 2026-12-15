using System.Collections.Concurrent;
using System.Security.Cryptography;
using Chess.Core;
using Chess.Protocol;

namespace Chess.Server;

/// <summary>Все партии сервера: в памяти и на диске.</summary>
public sealed class GameStore
{
    /// <summary>Без похожих символов: код диктуют вслух.</summary>
    private const string IdAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int IdLength = 4;
    private const int MaxListed = 100;

    private readonly Lock creation = new();
    private readonly TimeProvider time;
    private readonly JsonFolder<GameRecord> files;
    private readonly ConcurrentDictionary<string, GameRoom> rooms;

    public GameStore(IConfiguration configuration, TimeProvider time)
    {
        this.time = time;
        files = new JsonFolder<GameRecord>(Path.Combine(configuration["Data"]!, "games"));
        rooms = new(files.LoadAll().ToDictionary(record => record.Id, OpenRoom));
    }

    public Seat Create(Player player, CreateGameRequest request)
    {
        var start = request.Fen is null ? Position.Initial : Position.FromFen(request.Fen);
        if (start.LegalMoves.Count == 0 || start.IsInsufficientMaterial)
        {
            throw new ChessException("В этой позиции партия уже закончена.");
        }

        var control = request.TimeControl is null ? null : TimeControl.Parse(request.TimeControl);
        var initial = (long?)control?.Initial.TotalMilliseconds;
        var color = request.Color ?? (PieceColor)Random.Shared.Next(2);
        lock (creation)
        {
            string id;
            do
            {
                id = RandomNumberGenerator.GetString(IdAlphabet, IdLength);
            }
            while (rooms.ContainsKey(id));

            var record = new GameRecord(
                id,
                time.GetUtcNow(),
                Version: 0,
                color == PieceColor.White ? player : null,
                color == PieceColor.Black ? player : null,
                control?.ToString(),
                initial is { } ms ? new ClockState(ms, ms) : null,
                start.ToFen(),
                Moves: [],
                DrawOfferedBy: null,
                Result: null);

            // Сначала на диск: как только партия появится в списке, её начнёт сохранять сама комната.
            files.Save(id, record);
            var room = rooms[id] = OpenRoom(record);
            return new Seat(color, room.GetState());
        }
    }

    public GameRoom Get(string id) => rooms.GetValueOrDefault(id.ToUpperInvariant())
        ?? throw new ApiException(StatusCodes.Status404NotFound, $"Партии {id} нет.");

    /// <summary>Последние партии, новые первыми.</summary>
    public IReadOnlyList<GameState> List(GameStatus? status) =>
    [
        .. rooms.Values
            .OrderByDescending(room => room.CreatedAt)
            .Select(room => room.GetState())
            .Where(state => status is null || state.Status == status)
            .Take(MaxListed),
    ];

    /// <summary>Сдаётся; отменённая партия исчезает с сервера.</summary>
    public GameState Resign(string id, Player player)
    {
        var state = Get(id).Resign(player);
        if (state.Result?.Reason == EndReason.Aborted)
        {
            rooms.TryRemove(state.Id, out _);
            files.Delete(state.Id);
        }

        return state;
    }

    private GameRoom OpenRoom(GameRecord record) => new(record, time, changed => files.Save(changed.Id, changed));
}
