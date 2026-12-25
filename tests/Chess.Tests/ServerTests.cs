using System.Net;
using Chess.Core;
using Chess.Core.Bots;
using Chess.Protocol;
using Chess.Sdk;
using Microsoft.Extensions.Time.Testing;

namespace Chess.Tests;

public class ServerTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task TwoClientsPlayToMateWhileSpectatorWatches()
    {
        using var server = new TestServer();
        var white = await server.RegisterAsync("Анна");
        var black = await server.RegisterAsync("Борис");

        var seat = await white.CreateGameAsync(new CreateGameRequest(PieceColor.White));
        Assert.Equal(GameStatus.Waiting, seat.Game.Status);
        Assert.Contains(await black.ListGamesAsync(GameStatus.Waiting), game => game.Id == seat.Game.Id);

        // Зрителю токен не нужен.
        var spectator = WatchToEndAsync(new ChessHttpClient(server.Url), seat.Game.Id);

        var state = (await black.JoinGameAsync(seat.Game.Id.ToLowerInvariant())).Game;
        foreach (var move in new[] { "f2f3", "e7e5", "g4", "Qh4" })
        {
            var player = state.Turn == PieceColor.White ? white : black;
            state = await player.MoveAsync(state.Id, new MoveRequest(move, state.Version));
        }

        var last = await spectator.WaitAsync(Patience);
        Assert.Equal(GameStatus.Finished, last.Status);
        Assert.Equal(new GameResult(PieceColor.Black, EndReason.Checkmate), last.Result);
        Assert.Equal(["f3", "e5", "g4", "Qh4#"], last.Moves);
        Assert.Equal("d8h4", last.LastMove);
        Assert.Empty(last.LegalMoves);
        Assert.Contains("1. f3 e5 2. g4 Qh4# 0-1", await white.GetPgnAsync(last.Id));
    }

    [Fact]
    public async Task ServerRejectsWrongMoves()
    {
        using var server = new TestServer();
        var white = await server.RegisterAsync("Анна");
        var black = await server.RegisterAsync("Борис");
        var id = (await white.CreateGameAsync(new CreateGameRequest(PieceColor.White))).Game.Id;

        await AssertRefusedAsync(HttpStatusCode.Conflict, () => white.MoveAsync(id, new MoveRequest("e2e4", 0)));
        var version = (await black.JoinGameAsync(id)).Game.Version;

        var stranger = await server.RegisterAsync("Чужой");
        await AssertRefusedAsync(HttpStatusCode.Conflict, () => stranger.JoinGameAsync(id));
        await AssertRefusedAsync(HttpStatusCode.Forbidden, () => stranger.MoveAsync(id, new MoveRequest("e2e4", version)));
        await AssertRefusedAsync(HttpStatusCode.Unauthorized, () => new ChessHttpClient(server.Url).JoinGameAsync(id, default));
        await AssertRefusedAsync(HttpStatusCode.Conflict, () => black.MoveAsync(id, new MoveRequest("e7e5", version)));
        await AssertRefusedAsync(HttpStatusCode.BadRequest, () => white.MoveAsync(id, new MoveRequest("e2e5", version)));
        await AssertRefusedAsync(HttpStatusCode.NotFound, () => white.GetGameAsync("ZZZZZ"));

        // Повтор того же запроса не делает второй ход.
        await white.MoveAsync(id, new MoveRequest("e2e4", version));
        await AssertRefusedAsync(HttpStatusCode.Conflict, () => white.MoveAsync(id, new MoveRequest("e2e4", version)));
        Assert.Equal(["e4"], (await white.GetGameAsync(id)).Moves);
    }

    [Fact]
    public async Task RejoiningReturnsSameSeat()
    {
        using var server = new TestServer();
        var white = await server.RegisterAsync("Анна");
        var id = (await white.CreateGameAsync(new CreateGameRequest(PieceColor.White))).Game.Id;
        await (await server.RegisterAsync("Борис")).JoinGameAsync(id);

        Assert.Equal(PieceColor.White, (await white.JoinGameAsync(id)).Color);
    }

    [Fact]
    public async Task ResigningBeforeOpponentJoinsCancelsGame()
    {
        using var server = new TestServer();
        var white = await server.RegisterAsync("Анна");
        var id = (await white.CreateGameAsync(new CreateGameRequest())).Game.Id;

        Assert.Equal(EndReason.Aborted, (await white.ResignAsync(id)).Result!.Reason);
        await AssertRefusedAsync(HttpStatusCode.NotFound, () => white.GetGameAsync(id));
        Assert.Empty(Directory.GetFiles(Path.Combine(server.Data, "games")));
    }

    [Fact]
    public async Task ClockRunsOnlyForSideToMoveAndEndsGame()
    {
        var time = new FakeTimeProvider();
        using var server = new TestServer(time: time);
        var white = await server.RegisterAsync("Анна");
        var black = await server.RegisterAsync("Борис");
        var id = (await white.CreateGameAsync(new CreateGameRequest(PieceColor.White, "5+3"))).Game.Id;

        // Пока соперника нет, время не идёт.
        time.Advance(TimeSpan.FromMinutes(30));
        var state = (await black.JoinGameAsync(id)).Game;
        Assert.Equal(new ClockState(300_000, 300_000), state.Clock);

        time.Advance(TimeSpan.FromSeconds(10));
        state = await white.MoveAsync(id, new MoveRequest("e4", state.Version));
        Assert.Equal(new ClockState(293_000, 300_000), state.Clock);

        // Срабатывает сам сервер, без запросов от игроков.
        var end = WatchToEndAsync(white, id);
        time.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        Assert.Equal(new GameResult(PieceColor.White, EndReason.Timeout), (await end.WaitAsync(Patience)).Result);
    }

    [Fact]
    public async Task SessionSurvivesServerRestart()
    {
        var first = new TestServer();
        var (data, url) = (first.Data, new Uri(first.Url));
        var white = await first.RegisterAsync("Анна");
        var black = await first.RegisterAsync("Борис");
        var seat = await white.CreateGameAsync(new CreateGameRequest(PieceColor.White, "5+3"));
        await black.JoinGameAsync(seat.Game.Id);

        var session = new GameSession(white, seat.Game, seat.Color);
        var running = session.RunAsync();
        await UntilAsync(session, () => session.IsMyTurn);
        await session.MoveAsync("e2e4");

        first.Dispose();
        await UntilAsync(session, () => !session.IsConnected);

        using var second = new TestServer(data, url.Port);
        await UntilAsync(session, () => session.IsConnected);
        var state = await black.GetGameAsync(seat.Game.Id);
        Assert.Equal(["e4"], state.Moves);
        Assert.InRange(state.Clock!.BlackMs, 280_000, 300_000);

        await black.MoveAsync(state.Id, new MoveRequest("e5", state.Version));
        await UntilAsync(session, () => session.State.Moves.Count == 2);
        await black.ResignAsync(state.Id);
        await running.WaitAsync(Patience);
        Assert.Equal(EndReason.Resignation, session.State.Result!.Reason);
    }

    [Fact]
    public async Task BotsPlayWholeGameThroughServer()
    {
        using var server = new TestServer();
        var strong = await server.RegisterAsync("bot-3");
        var weak = await server.RegisterAsync("bot-1");
        var seat = await strong.CreateGameAsync(new CreateGameRequest(PieceColor.White));
        var rival = await weak.JoinGameAsync(seat.Game.Id);

        var results = await Task.WhenAll(
            new BotPlayer(strong, ChessBots.Create(3)).PlayAsync(seat),
            new BotPlayer(weak, ChessBots.Create(1)).PlayAsync(rival)).WaitAsync(TimeSpan.FromMinutes(2));

        Assert.All(results, state => Assert.Equal(GameStatus.Finished, state.Status));
        Assert.NotEqual(PieceColor.Black, results[0].Result!.Winner);
    }

    private static async Task<GameState> WatchToEndAsync(IChessClient client, string id)
    {
        GameState? last = null;
        await foreach (var state in client.WatchGameAsync(id))
        {
            last = state;
        }

        return last!;
    }

    private static async Task UntilAsync(GameSession session, Func<bool> condition)
    {
        var done = new TaskCompletionSource();
        void Check(object? sender, EventArgs e)
        {
            if (condition())
            {
                done.TrySetResult();
            }
        }

        session.Changed += Check;
        Check(null, EventArgs.Empty);
        await done.Task.WaitAsync(Patience);
        session.Changed -= Check;
    }

    private static async Task AssertRefusedAsync(HttpStatusCode status, Func<Task> action) =>
        Assert.Equal(status, (await Assert.ThrowsAsync<ChessServerException>(action)).Status);
}
