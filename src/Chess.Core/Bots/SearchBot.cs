namespace Chess.Core.Bots;

/// <summary>Перебор с альфа-бета отсечением.</summary>
/// <param name="depth">Глубина в полуходах.</param>
/// <param name="countExchanges">Досчитывать ли размены, чтобы не бросаться на защищённые фигуры.</param>
public sealed class SearchBot(int depth, bool countExchanges) : IChessBot
{
    private const int Mate = 1_000_000;

    public Move ChooseMove(Position position)
    {
        // Порядок случаен, чтобы бот не играл одну и ту же партию.
        var moves = position.LegalMoves.ToArray();
        Random.Shared.Shuffle(moves);

        var (best, bestScore) = (moves[0], -Mate * 2);
        foreach (var move in CapturesFirst(position, moves))
        {
            var score = -Search(position.Apply(move), depth - 1, -Mate * 2, -bestScore);
            if (score > bestScore)
            {
                (best, bestScore) = (move, score);
            }
        }

        return best;
    }

    /// <summary>Оценка позиции для стороны, чей ход.</summary>
    private int Search(Position position, int depthLeft, int alpha, int beta)
    {
        if (position.LegalMoves.Count == 0)
        {
            // Чем быстрее мат, тем он лучше.
            return position.IsCheck ? -Mate - depthLeft : 0;
        }

        if (position.IsInsufficientMaterial)
        {
            return 0;
        }

        IEnumerable<Move> moves = position.LegalMoves;
        if (depthLeft <= 0)
        {
            var score = Evaluate(position);
            if (!countExchanges || score >= beta)
            {
                return score;
            }

            alpha = Math.Max(alpha, score);
            moves = moves.Where(move => position[move.To] is not null);
        }

        foreach (var move in CapturesFirst(position, moves))
        {
            alpha = Math.Max(alpha, -Search(position.Apply(move), depthLeft - 1, -beta, -alpha));
            if (alpha >= beta)
            {
                break;
            }
        }

        return alpha;
    }

    /// <summary>Сначала самые ценные взятия: так отсекается больше вариантов.</summary>
    private static IEnumerable<Move> CapturesFirst(Position position, IEnumerable<Move> moves) =>
        moves.OrderByDescending(move => position[move.To] is { } victim ? victim.Value * 10 - position[move.From]!.Value : 0);

    /// <summary>Материал, близость фигур к центру и продвижение пешек.</summary>
    private static int Evaluate(Position position)
    {
        var score = 0;
        foreach (var (square, piece) in position.Pieces())
        {
            var fromCenter = Math.Max(Math.Abs(2 * square.File - 7), Math.Abs(2 * square.Rank - 7)) / 2;
            var placement = piece switch
            {
                Pawn => 5 * (piece.Color == PieceColor.White ? square.Rank - 1 : 6 - square.Rank) + 5 * (3 - fromCenter),
                Knight or Bishop => 10 * (3 - fromCenter),
                King => 10 * fromCenter,
                _ => 0,
            };
            score += (piece.Color == position.Turn ? 1 : -1) * (piece.Value + placement);
        }

        return score;
    }
}
