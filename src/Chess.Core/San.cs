namespace Chess.Core;

/// <summary>Стандартная запись ходов: <c>e4</c>, <c>Nbd7</c>, <c>exd8=Q+</c>, <c>O-O</c>.</summary>
public static class San
{
    public static string Format(Position position, Move move) => position.Play(move).LastSan;

    /// <summary>Понимает и стандартную запись (<c>Nf3</c>), и UCI (<c>g1f3</c>).</summary>
    public static Move Parse(Position position, string text) =>
        Move.TryParse(text, out var uci) && position.LegalMoves.Contains(uci)
            ? uci
            : position.ParseSan(text.TrimEnd('!', '?').Replace('0', 'O'));
}
