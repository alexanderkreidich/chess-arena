using Chess.Core;

namespace Chess.Tests;

public class RulesTests
{
    /// <summary>
    /// Perft: число позиций на заданной глубине. Эталоны — https://www.chessprogramming.org/Perft_Results.
    /// Вместе эти позиции покрывают рокировки, взятия на проходе, превращения, связки и вскрытые шахи.
    /// </summary>
    [Theory]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", 4, 197_281)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 3, 97_862)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", 5, 674_624)]
    [InlineData("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", 4, 422_333)]
    [InlineData("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", 3, 62_379)]
    [InlineData("r4rk1/1pp1qppp/p1np1n2/2b1p1B1/2B1P1b1/P1NP1N2/1PP1QPPP/R4RK1 w - - 0 10", 3, 89_890)]
    public void Perft(string fen, int depth, long expected) =>
        Assert.Equal(expected, CountPositions(Position.FromFen(fen), depth));

    [Theory]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1")]
    [InlineData("rnbqkbnr/ppp1p1pp/8/3pPp2/8/8/PPPP1PPP/RNBQKBNR w KQkq f6 0 3")]
    [InlineData("8/8/8/4k3/8/8/4K3/7R b - - 12 57")]
    public void FenSurvivesRoundTrip(string fen) => Assert.Equal(fen, Position.FromFen(fen).ToFen());

    [Theory]
    [InlineData("")]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP w KQkq - 0 1")] // нет горизонтали
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNpR w KQkq - 0 1")] // 9 фигур на горизонтали
    [InlineData("8/8/8/8/8/8/8/4K3 w - - 0 1")] // нет короля
    [InlineData("4k3/8/8/8/8/8/4R3/4K3 w - - 0 1")] // чужой король уже под шахом
    [InlineData("4k2P/8/8/8/8/8/8/4K3 w - - 0 1")] // пешка на последней горизонтали
    [InlineData("4k3/8/8/8/8/8/8/4K3 w K - 0 1")] // рокировка без ладьи
    public void InvalidFenIsRejected(string fen) => Assert.Throws<ChessException>(() => Position.FromFen(fen));

    [Theory]
    [InlineData("4k3/8/8/8/8/8/8/R3K2R w KQ - 0 1", "e1g1", "O-O")]
    [InlineData("4k3/8/8/8/8/8/8/R3K2R w KQ - 0 1", "e1c1", "O-O-O")]
    [InlineData("4k3/8/8/8/8/8/8/R4K1R w - - 0 1", "f1f2", "Kf2")]
    [InlineData("4k3/8/8/8/8/5N2/8/1N2K3 w - - 0 1", "b1d2", "Nbd2")] // уточнение по вертикали
    [InlineData("4k3/8/8/N7/8/8/8/N3K3 w - - 0 1", "a1b3", "N1b3")] // уточнение по горизонтали
    [InlineData("3rk3/4P3/8/8/8/8/8/4K3 w - - 0 1", "e7d8q", "exd8=Q+")]
    [InlineData("rnbqkbnr/ppp1p1pp/8/3pPp2/8/8/PPPP1PPP/RNBQKBNR w KQkq f6 0 3", "e5f6", "exf6")]
    [InlineData("rnbqkbnr/pppp1ppp/8/4p3/6P1/5P2/PPPPP2P/RNBQKBNR b KQkq - 0 2", "d8h4", "Qh4#")]
    public void SanIsWrittenAndRead(string fen, string uci, string san)
    {
        var position = Position.FromFen(fen);
        Assert.True(Move.TryParse(uci, out var move));

        Assert.Equal(san, San.Format(position, move));
        Assert.Equal(move, San.Parse(position, san));
        Assert.Equal(move, San.Parse(position, uci));
    }

    [Fact]
    public void AmbiguousSanIsRejected()
    {
        var position = Position.FromFen("4k3/8/8/8/8/5N2/8/1N2K3 w - - 0 1");
        Assert.Throws<ChessException>(() => San.Parse(position, "Nd2"));
    }

    private static long CountPositions(Position position, int depth) => depth == 1
        ? position.LegalMoves.Count
        : position.LegalMoves.Sum(move => CountPositions(position.Play(move), depth - 1));
}
