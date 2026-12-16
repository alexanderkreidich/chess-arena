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
            var score = -Search(position.Play(move), depth - 1, -Mate * 2, -bestScore);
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
        if (position.Result is { } result)
        {
            // Чем быстрее мат, тем он лучше.
            return result.Winner is null ? 0 : -Mate - depthLeft;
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
            alpha = Math.Max(alpha, -Search(position.Play(move), depthLeft - 1, -beta, -alpha));
            if (alpha >= beta)
            {
                break;
            }
        }

        return alpha;
    }

    /// <summary>Сначала самые ценные взятия: так отсекается больше вариантов.</summary>
    private static IEnumerable<Move> CapturesFirst(Position position, IEnumerable<Move> moves) =>
        moves.OrderByDescending(move => position[move.To] is { } victim ? ValueOf(victim) * 10 - ValueOf(position[move.From]!) : 0);

    /// <summary>Материал, близость фигур к центру и продвижение пешек.</summary>
    private static int Evaluate(Position position)
    {
        var score = 0;
        foreach (var (square, piece) in position.Pieces())
        {
            var fromCenter = Math.Max(Math.Abs(2 * square.File - 7), Math.Abs(2 * square.Rank - 7)) / 2;
            var placement = piece.Type switch
            {
                PieceType.Pawn => 5 * (piece.Color == PieceColor.White ? square.Rank - 1 : 6 - square.Rank) + 5 * (3 - fromCenter),
                PieceType.Knight or PieceType.Bishop => 10 * (3 - fromCenter),
                PieceType.King => 10 * fromCenter,
                _ => 0,
            };
            score += (piece.Color == position.Turn ? 1 : -1) * (ValueOf(piece) + placement);
        }

        return score;
    }

    /// <summary>Ценность фигуры в сотых долях пешки.</summary>
    private static int ValueOf(Piece piece) => piece.Type switch
    {
        PieceType.Pawn => 100,
        PieceType.Knight => 320,
        PieceType.Bishop => 330,
        PieceType.Rook => 500,
        PieceType.Queen => 900,
        _ => 0,
    };
}
