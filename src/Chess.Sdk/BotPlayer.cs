using System.Net;
using Chess.Core;
using Chess.Core.Bots;
using Chess.Protocol;

namespace Chess.Sdk;

/// <summary>Сажает бота за доску. Для сервера это такой же клиент, как человек.</summary>
public sealed class BotPlayer(IChessClient client, IChessBot bot)
{
    /// <summary>Играет партию до конца.</summary>
    public async Task<GameState> PlayAsync(Seat seat, CancellationToken ct = default)
    {
        var last = seat.Game;
        await foreach (var state in client.WatchGameWithReconnectAsync(seat.Game.Id, ct: ct))
        {
            last = state;
            if (state.Status != GameStatus.Active || state.Turn != seat.Color)
            {
                continue;
            }

            var move = bot.ChooseMove(Position.FromFen(state.Fen));
            try
            {
                await client.MoveAsync(state.Id, new MoveRequest(move.ToString(), state.Version), ct);
            }
            catch (ChessServerException e) when (e.Status is null or HttpStatusCode.Conflict)
            {
                // Пока бот думал, партия изменилась или пропала связь. Свежее состояние уже в пути.
            }
        }

        return last;
    }
}
