extern alias server;

using Chess.Core;
using server::Chess.Protocol;
using server::Chess.Server;

namespace Chess.Tests;

public class GameRoomTests
{
    [Fact]
    public async Task SlowDiskDoesNotDelayGame()
    {
        var (white, black) = (new Player("1", "Анна"), new Player("2", "Борис"));
        var record = new GameRecord(
            "TEST", DateTimeOffset.UnixEpoch, Version: 0, white, Black: null, TimeControl: null, Clock: null,
            Position.Initial.ToFen(), Moves: [], DrawOfferedBy: null, Result: null);
        using var disk = new ManualResetEventSlim();
        var saved = new List<GameRecord>();
        var room = new GameRoom(record, TimeProvider.System, changed =>
        {
            disk.Wait();
            saved.Add(changed);
            return true;
        });

        // Первая же запись зависла, а партия идёт.
        var play = Task.Run(() =>
        {
            var state = room.Join(black).Game;
            state = room.Move(white, new MoveRequest("e4", state.Version));
            return room.Move(black, new MoveRequest("e5", state.Version));
        });
        Assert.Equal(["e4", "e5"], (await play.WaitAsync(TimeSpan.FromSeconds(10))).Moves);
        Assert.Empty(saved);

        // Закрытие дожидается диска, и последняя запись содержит все ходы.
        disk.Set();
        await room.CloseAsync();
        Assert.Equal(["e2e4", "e7e5"], saved[^1].Moves);
    }
}
