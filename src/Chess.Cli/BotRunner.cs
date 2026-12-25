using Chess.Core.Bots;
using Chess.Protocol;
using Chess.Sdk;

namespace Chess.Cli;

/// <summary>Держит одну открытую партию; как только кто-то вошёл, играет с ним и открывает следующую.</summary>
internal sealed class BotRunner(IChessClient client, int level)
{
    private readonly IChessBot bot = ChessBots.Create(level);

    public async Task PlayOneAsync(string id, CancellationToken ct) =>
        await PlayAsync(await client.JoinGameAsync(id, ct), ct);

    public async Task ServeAsync(CreateGameRequest request, CancellationToken ct)
    {
        while (true)
        {
            var seat = await client.CreateGameAsync(request, ct);
            Log(seat, "жду соперника");
            try
            {
                await WaitForOpponentAsync(seat, ct);
            }
            catch (OperationCanceledException)
            {
                // Без этого в списке осталась бы партия, в которой никто не ответит.
                await client.ResignAsync(seat.Game.Id, CancellationToken.None);
                throw;
            }

            _ = PlayAsync(seat, ct);
        }
    }

    private async Task WaitForOpponentAsync(Seat seat, CancellationToken ct)
    {
        await foreach (var state in client.WatchGameWithReconnectAsync(seat.Game.Id, ct: ct))
        {
            if (state.Status != GameStatus.Waiting)
            {
                return;
            }
        }
    }

    private async Task PlayAsync(Seat seat, CancellationToken ct)
    {
        Log(seat, $"играю, мой цвет: {BoardText.NameOf(seat.Color).ToLowerInvariant()}");
        try
        {
            var state = await new BotPlayer(client, bot).PlayAsync(seat, ct);
            Log(seat, $"{state.White} — {state.Black}: {state.Result}");
        }
        catch (ChessServerException e)
        {
            Log(seat, e.Message);
        }
    }

    private static void Log(Seat seat, string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {seat.Game.Id}: {text}");
}
