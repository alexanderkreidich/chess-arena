using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Chess.Core;
using Chess.Protocol;

namespace Chess.Server;

/// <summary>Партия на диске. По ходам восстанавливается всё остальное.</summary>
public sealed record GameRecord(
    string Id,
    DateTimeOffset CreatedAt,
    int Version,
    Player? White,
    Player? Black,
    string? TimeControl,
    ClockState? Clock,
    string StartFen,
    IReadOnlyList<string> Moves,
    PieceColor? DrawOfferedBy,
    GameResult? Result);

/// <summary>
/// Комната: партия, игроки, часы и зрители. Все изменения идут под одной блокировкой.
/// На диск партию пишет фоновая задача вне блокировки, поэтому игра не ждёт диск.
/// </summary>
public sealed class GameRoom
{
    private static readonly TimeSpan SaveRetryDelay = TimeSpan.FromSeconds(1);

    private readonly Lock sync = new();
    private readonly TimeProvider time;
    private readonly Func<GameRecord, bool> save;
    private readonly ITimer flagTimer;
    private readonly List<Channel<GameState>> watchers = [];

    /// <summary>Сигнал «партия изменилась». Больше одного не копится: запись всегда берёт свежее состояние.</summary>
    private readonly Channel<bool> unsaved = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    private readonly Task saving;
    private readonly string? timeControl;
    private readonly ChessGame game;
    private readonly ChessClock? clock;
    private Player? white;
    private Player? black;
    private int version;

    /// <param name="save">Пишет партию на диск и возвращает <c>false</c>, если не получилось.</param>
    public GameRoom(GameRecord record, TimeProvider time, Func<GameRecord, bool> save)
    {
        (Id, CreatedAt, version, white, black, timeControl) =
            (record.Id, record.CreatedAt, record.Version, record.White, record.Black, record.TimeControl);
        this.time = time;
        this.save = save;
        flagTimer = time.CreateTimer(_ => CheckFlag(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        game = new ChessGame(Position.FromFen(record.StartFen));
        foreach (var move in record.Moves)
        {
            game.Play(San.Parse(game.Position, move));
        }

        if (game.Result is null && record.Result is not null)
        {
            game.Finish(record.Result);
        }
        else if (record.DrawOfferedBy is { } player)
        {
            game.OfferDraw(player);
        }

        if (record is { TimeControl: not null, Clock: { } left })
        {
            clock = new ChessClock(
                TimeSpan.FromMilliseconds(left.WhiteMs),
                TimeSpan.FromMilliseconds(left.BlackMs),
                TimeControl.Parse(record.TimeControl).Increment,
                time);
        }

        game.Changed += (_, _) => OnGameChanged();
        if (Status == GameStatus.Active)
        {
            clock?.Start(game.Position.Turn);
            ScheduleFlag();
        }

        saving = Task.Run(SaveChangesAsync);
    }

    public string Id { get; }

    public DateTimeOffset CreatedAt { get; }

    private GameStatus Status =>
        game.Result is not null ? GameStatus.Finished
        : white is null || black is null ? GameStatus.Waiting
        : GameStatus.Active;

    public GameState GetState()
    {
        lock (sync)
        {
            return CreateState();
        }
    }

    public string GetPgn()
    {
        lock (sync)
        {
            return Pgn.Write(game, white?.Name ?? "?", black?.Name ?? "?", CreatedAt.ToLocalTime());
        }
    }

    /// <summary>Сажает игрока на свободное место или возвращает на его собственное.</summary>
    public Seat Join(Player player)
    {
        lock (sync)
        {
            if (ColorOf(player) is not { } color)
            {
                if (Status != GameStatus.Waiting)
                {
                    throw Conflict("За этой доской уже двое игроков.");
                }

                color = white is null ? PieceColor.White : PieceColor.Black;
                (white, black) = (white ?? player, black ?? player);
                clock?.Start(game.Position.Turn);
                Publish();
            }

            return new Seat(color, CreateState());
        }
    }

    public GameState Move(Player player, MoveRequest request)
    {
        lock (sync)
        {
            var color = RequireActivePlayer(player);
            if (request.Version != version)
            {
                throw Conflict($"Партия уже изменилась: версия {version}, а в запросе {request.Version}.");
            }

            if (game.Position.Turn != color)
            {
                throw Conflict("Сейчас ход соперника.");
            }

            game.Play(San.Parse(game.Position, request.Move));
            return CreateState();
        }
    }

    public GameState OfferDraw(Player player)
    {
        lock (sync)
        {
            game.OfferDraw(RequireActivePlayer(player));
            return CreateState();
        }
    }

    /// <summary>Сдаётся; если соперник ещё не пришёл — отменяет партию.</summary>
    public GameState Resign(Player player)
    {
        lock (sync)
        {
            if (Status == GameStatus.Waiting && ColorOf(player) is not null)
            {
                game.Finish(new GameResult(null, EndReason.Aborted));
            }
            else
            {
                game.Resign(RequireActivePlayer(player));
            }

            return CreateState();
        }
    }

    /// <summary>Текущее состояние и все следующие. Отставший зритель получает только самое свежее.</summary>
    public async IAsyncEnumerable<SseItem<GameState>> Watch([EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateBounded<GameState>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
        lock (sync)
        {
            watchers.Add(channel);
            channel.Writer.TryWrite(CreateState());
        }

        // Завершаем поток штатно и при уходе зрителя, и при остановке сервера.
        await using var stop = ct.Register(() => channel.Writer.TryComplete());
        try
        {
            await foreach (var state in channel.Reader.ReadAllAsync(CancellationToken.None))
            {
                yield return new SseItem<GameState>(state);
                if (state.Status == GameStatus.Finished)
                {
                    yield break;
                }
            }
        }
        finally
        {
            lock (sync)
            {
                watchers.Remove(channel);
            }
        }
    }

    /// <summary>Дописывает последние изменения на диск. После этого комната больше ничего не сохраняет.</summary>
    public Task CloseAsync()
    {
        unsaved.Writer.TryComplete();
        return saving;
    }

    private static ApiException Conflict(string message) => new(StatusCodes.Status409Conflict, message);

    private PieceColor? ColorOf(Player player) =>
        player == white ? PieceColor.White : player == black ? PieceColor.Black : null;

    private PieceColor RequireActivePlayer(Player player)
    {
        var color = ColorOf(player)
            ?? throw new ApiException(StatusCodes.Status403Forbidden, "Вы не играете в этой партии.");
        FlagIfExpired();
        return Status switch
        {
            GameStatus.Waiting => throw Conflict("Соперник ещё не пришёл."),
            GameStatus.Finished => throw Conflict($"Партия закончена: {game.Result}."),
            _ => color,
        };
    }

    private void OnGameChanged()
    {
        if (game.Result is not null)
        {
            clock?.Stop();
        }
        else if (clock?.Running is { } running && running != game.Position.Turn)
        {
            clock.Press();
        }

        Publish();
    }

    /// <summary>Новая версия партии: всем, кто смотрит, и в очередь на запись.</summary>
    private void Publish()
    {
        version++;
        ScheduleFlag();
        unsaved.Writer.TryWrite(true);

        var state = CreateState();
        foreach (var watcher in watchers)
        {
            watcher.Writer.TryWrite(state);
        }
    }

    private async Task SaveChangesAsync()
    {
        await foreach (var _ in unsaved.Reader.ReadAllAsync())
        {
            if (!save(CreateRecord()))
            {
                await Task.Delay(SaveRetryDelay);
                unsaved.Writer.TryWrite(true);
            }
        }
    }

    private GameRecord CreateRecord()
    {
        lock (sync)
        {
            return new GameRecord(
                Id, CreatedAt, version, white, black, timeControl, ClockNow(), game.Start.ToFen(),
                [.. game.Moves.Select(played => played.Move.ToString())], game.DrawOfferedBy, game.Result);
        }
    }

    private void CheckFlag()
    {
        lock (sync)
        {
            FlagIfExpired();

            // Таймер мог сработать чуть раньше срока.
            ScheduleFlag();
        }
    }

    private void FlagIfExpired()
    {
        if (Status == GameStatus.Active && clock?.Remaining(game.Position.Turn) == TimeSpan.Zero)
        {
            game.Timeout(game.Position.Turn);
        }
    }

    private void ScheduleFlag()
    {
        var left = Status == GameStatus.Active && clock is not null
            ? clock.Remaining(game.Position.Turn) + TimeSpan.FromMilliseconds(1)
            : Timeout.InfiniteTimeSpan;
        flagTimer.Change(left, Timeout.InfiniteTimeSpan);
    }

    private ClockState? ClockNow() => clock is null ? null : new ClockState(
        (long)clock.Remaining(PieceColor.White).TotalMilliseconds,
        (long)clock.Remaining(PieceColor.Black).TotalMilliseconds);

    private GameState CreateState() => new(
        Id,
        Status,
        version,
        white?.Name,
        black?.Name,
        game.Position.Turn,
        game.Start.ToFen(),
        game.Position.ToFen(),
        [.. game.Moves.Select(move => move.San)],
        game.Moves is [.., var last] ? last.Move.ToString() : null,
        Status == GameStatus.Active ? [.. game.Position.LegalMoves.Select(move => move.ToString())] : [],
        game.DrawOfferedBy,
        timeControl,
        ClockNow(),
        game.Result);
}
