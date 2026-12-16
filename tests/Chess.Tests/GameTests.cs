using Chess.Core;
using Chess.Core.Bots;

namespace Chess.Tests;

public class GameTests
{
    private static readonly DateTimeOffset Date = new(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("f3 e5 g4 Qh4#", PieceColor.Black, EndReason.Checkmate)]
    [InlineData("Nf3 Nf6 Ng1 Ng8 Nf3 Nf6 Ng1 Ng8", null, EndReason.ThreefoldRepetition)]
    [InlineData("e3 a5 Qh5 Ra6 Qxa5 h5 h4 Rah6 Qxc7 f6 Qxd7+ Kf7 Qxb7 Qd3 Qxb8 Qh7 Qxc8 Kg6 Qe6", null, EndReason.Stalemate)]
    public void GameEndsByItself(string moves, PieceColor? winner, EndReason reason) =>
        Assert.Equal(new GameResult(winner, reason), Play(moves).Result);

    [Theory]
    [InlineData("7k/8/8/8/8/8/6p1/7K w - - 0 1", "Kxg2", EndReason.InsufficientMaterial)]
    [InlineData("7k/8/8/8/8/8/R7/7K w - - 99 90", "Ra3", EndReason.FiftyMoves)]
    [InlineData("7k/8/8/8/8/7B/5bp1/7K w - - 0 1", "Kxg2", null)] // слоны на полях разного цвета
    [InlineData("7k/8/8/8/8/8/5NpN/7K w - - 0 1", "Kxg2", null)] // два коня могут поставить мат
    public void DrawIsFoundInPosition(string fen, string move, EndReason? reason)
    {
        var game = new ChessGame(Position.FromFen(fen));
        game.Play(San.Parse(game.Position, move));
        Assert.Equal(reason, game.Result?.Reason);
        Assert.Null(game.Result?.Winner);
    }

    [Fact]
    public void RepetitionIsFoundInLongCycle()
    {
        // Начальная позиция повторяется каждые 6 полуходов.
        var game = new ChessGame(Position.FromFen("8/7k/8/8/8/8/8/R6K w - - 0 1"));
        foreach (var san in "Ra2 Kg7 Ra3 Kg6 Ra1 Kh7 Ra2 Kg7 Ra3 Kg6 Ra1".Split(' '))
        {
            game.Play(San.Parse(game.Position, san));
        }

        Assert.Null(game.Result);
        game.Play(San.Parse(game.Position, "Kh7"));
        Assert.Equal(new GameResult(null, EndReason.ThreefoldRepetition), game.Result);
    }

    [Fact]
    public void FinishedGameAcceptsNoMoves()
    {
        var game = Play("e4");
        game.Resign(PieceColor.Black);

        Assert.Equal(new GameResult(PieceColor.White, EndReason.Resignation), game.Result);
        Assert.Throws<ChessException>(() => game.Play(San.Parse(game.Position, "e5")));
    }

    [Fact]
    public void DrawNeedsBothPlayers()
    {
        var game = Play("e4");
        game.OfferDraw(PieceColor.White);
        game.OfferDraw(PieceColor.White);
        Assert.Null(game.Result);

        // Ход вместо ответа — отказ.
        game.Play(San.Parse(game.Position, "e5"));
        Assert.Null(game.DrawOfferedBy);

        game.OfferDraw(PieceColor.White);
        game.OfferDraw(PieceColor.Black);
        Assert.Equal(new GameResult(null, EndReason.Agreement), game.Result);
    }

    [Theory]
    [InlineData("7k/8/8/8/8/8/R7/7K b - - 0 1", PieceColor.White)]
    [InlineData("7k/r7/8/8/8/8/8/7K b - - 0 1", null)] // голый король выиграть не может
    public void TimeoutWinsOnlyIfOpponentCanMate(string fen, PieceColor? winner)
    {
        var game = new ChessGame(Position.FromFen(fen));
        game.Timeout(PieceColor.Black);
        Assert.Equal(new GameResult(winner, EndReason.Timeout), game.Result);
    }

    [Fact]
    public void PgnSurvivesRoundTrip()
    {
        // 12 ходов: номера 10 и больше, рокировки, перенос строки.
        var game = Play("e4 e5 Nf3 Nc6 Bb5 a6 Ba4 Nf6 O-O Be7 Re1 b5 Bb3 d6 c3 O-O h3 Nb8 d4 Nbd7 Nbd2 Bb7 Bc2 Re8");
        game.Resign(PieceColor.Black);

        var pgn = Pgn.Write(game, "Саша \"Гроссмейстер\"", "bot", Date);
        var parsed = Pgn.Parse(pgn);

        Assert.All(pgn.Split('\n'), line => Assert.True(line.Length <= 80));
        Assert.Equal("Саша 'Гроссмейстер'", parsed.Tags["White"]); // кавычки библиотека не читает
        Assert.Equal("1-0", parsed.Score);
        Assert.Equal(game.Moves.Select(move => move.San), parsed.Game.Moves.Select(move => move.San));
    }

    [Fact]
    public void PgnKeepsStartPosition()
    {
        var game = new ChessGame(Position.FromFen("7k/8/8/8/8/8/R7/7K b - - 5 40"));
        game.Play(San.Parse(game.Position, "Kg7"));
        var pgn = Pgn.Write(game, "a", "b", Date);

        Assert.Contains("40... Kg7 *", pgn);
        Assert.Equal(game.Position.ToFen(), Pgn.Parse(pgn).Game.Position.ToFen());
    }

    [Fact]
    public void PgnSkipsCommentsVariationsAndNextGames()
    {
        var parsed = Pgn.Parse("""
            [White "A"]
            [Result "1/2-1/2"]

            1.e4 {лучший (по тесту) ход} e5 $1 (1... c5 2. Nf3 (2. c3) d6) 2.Nf3! ; комментарий 3. d4
            Nc6 1/2-1/2

            [White "B"]

            1. d4 *
            """);

        Assert.Equal(["e4", "e5", "Nf3", "Nc6"], parsed.Game.Moves.Select(move => move.San));
        Assert.Equal("1/2-1/2", parsed.Score);
        Assert.Equal("A", parsed.Tags["White"]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void BotFindsMateInOne(int level)
    {
        var position = Position.FromFen("6k1/5ppp/8/8/8/8/5PPP/R5K1 w - - 0 1");
        Assert.Equal(EndReason.Checkmate, position.Play(ChessBots.Create(level).ChooseMove(position)).Result?.Reason);
    }

    [Fact]
    public void StrongBotDoesNotTakeProtectedPawn()
    {
        // Жадный бот возьмёт пешку ферзём и потеряет его.
        var position = Position.FromFen("4k3/2p5/3p4/8/8/8/3Q4/4K3 w - - 0 1");
        Assert.NotEqual("d2d6", ChessBots.Create(3).ChooseMove(position).ToString());
    }

    private static ChessGame Play(string moves)
    {
        var game = new ChessGame();
        foreach (var san in moves.Split(' '))
        {
            game.Play(San.Parse(game.Position, san));
        }

        return game;
    }
}
