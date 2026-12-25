using System.Net;
using System.Runtime.CompilerServices;
using Chess.Core;
using Chess.Protocol;

namespace Chess.Sdk;

/// <summary>Партия глазами клиента: следит за состоянием, сама переподключается, считает часы между событиями.</summary>
/// <param name="color">Цвет игрока или <c>null</c> для зрителя.</param>
public sealed class GameSession(IChessClient client, GameState state, PieceColor? color)
{
    private long receivedAt = TimeProvider.System.GetTimestamp();

    /// <summary>Пришло новое состояние, пропала или вернулась связь. Вызывается из фонового потока.</summary>
    public event EventHandler? Changed;

    public GameState State { get; private set; } = state;

    public PieceColor? Color { get; } = color;

    public bool IsConnected { get; private set; } = true;

    public bool IsMyTurn => State.Status == GameStatus.Active && State.Turn == Color;

    /// <summary>Сколько времени осталось у игрока сейчас; <c>null</c> — партия без часов.</summary>
    public TimeSpan? Remaining(PieceColor player)
    {
        if (State.Clock is not { } clock)
        {
            return null;
        }

        var left = TimeSpan.FromMilliseconds(player == PieceColor.White ? clock.WhiteMs : clock.BlackMs);
        if (State.Status == GameStatus.Active && State.Turn == player)
        {
            left -= TimeProvider.System.GetElapsedTime(receivedAt);
        }

        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>Следит за партией, пока она не закончится.</summary>
    public async Task RunAsync(CancellationToken ct = default)
    {
        await foreach (var next in client.WatchGameWithReconnectAsync(State.Id, SetConnected, ct))
        {
            Update(next);
        }
    }

    public async Task MoveAsync(string move, CancellationToken ct = default) =>
        Update(await client.MoveAsync(State.Id, new MoveRequest(move, State.Version), ct));

    public async Task ResignAsync(CancellationToken ct = default) => Update(await client.ResignAsync(State.Id, ct));

    public async Task OfferDrawAsync(CancellationToken ct = default) => Update(await client.OfferDrawAsync(State.Id, ct));

    private void Update(GameState next)
    {
        // Ответ на ход и событие о нём приходят в любом порядке.
        if (next.Version < State.Version)
        {
            return;
        }

        (State, receivedAt) = (next, TimeProvider.System.GetTimestamp());
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SetConnected(bool connected)
    {
        IsConnected = connected;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

public static class ChessClientExtensions
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Как <see cref="IChessClient.WatchGameAsync"/>, но после обрыва подключается снова.
    /// Каждое событие несёт полное состояние, поэтому пропущенные ничего не портят.
    /// </summary>
    /// <param name="connectionChanged">Вызывается с <c>false</c> при обрыве и с <c>true</c>, когда связь вернулась.</param>
    public static async IAsyncEnumerable<GameState> WatchGameWithReconnectAsync(
        this IChessClient client,
        string id,
        Action<bool>? connectionChanged = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var isConnected = true;
        while (true)
        {
            await using var states = client.WatchGameAsync(id, ct).GetAsyncEnumerator(ct);
            while (await TryMoveNextAsync(states))
            {
                if (!isConnected)
                {
                    isConnected = true;
                    connectionChanged?.Invoke(true);
                }

                yield return states.Current;
                if (states.Current.Status == GameStatus.Finished)
                {
                    yield break;
                }
            }

            if (isConnected)
            {
                isConnected = false;
                connectionChanged?.Invoke(false);
            }

            await Task.Delay(RetryDelay, ct);
        }
    }

    private static async Task<bool> TryMoveNextAsync(IAsyncEnumerator<GameState> states)
    {
        try
        {
            return await states.MoveNextAsync();
        }
        catch (ChessServerException e) when (e.Status is null or >= HttpStatusCode.InternalServerError)
        {
            return false;
        }
    }
}
