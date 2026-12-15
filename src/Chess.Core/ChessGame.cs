namespace Chess.Core;

/// <summary>Сделанный ход: запись и позиция после него.</summary>
public sealed record PlayedMove(Move Move, string San, Position After);

/// <summary>
/// Партия: ходы, предложения ничьей, завершение.
/// Троекратное повторение и правило 50 ходов дают ничью сразу, без заявления игрока.
/// </summary>
public sealed class ChessGame(Position start)
{
    private readonly List<PlayedMove> moves = [];

    public ChessGame() : this(Position.Initial)
    {
    }

    /// <summary>Партия изменилась: ход, предложение ничьей или завершение.</summary>
    public event EventHandler? Changed;

    public Position Start { get; } = start;

    public Position Position => moves is [.., var last] ? last.After : Start;

    public IReadOnlyList<PlayedMove> Moves => moves;

    public GameResult? Result { get; private set; }

    /// <summary>Кто предложил ничью и ждёт ответа.</summary>
    public PieceColor? DrawOfferedBy { get; private set; }

    public void Play(Move move)
    {
        EnsureInProgress();
        var before = Position;
        var after = before.Play(move);
        moves.Add(new PlayedMove(move, San.Format(before, move), after));

        // Ход в ответ на предложение ничьей — отказ.
        if (DrawOfferedBy == after.Turn)
        {
            DrawOfferedBy = null;
        }

        Result = FindResult(after);
        OnChanged();
    }

    /// <summary>Предлагает ничью или принимает встречное предложение.</summary>
    public void OfferDraw(PieceColor player)
    {
        EnsureInProgress();
        if (DrawOfferedBy == player)
        {
            return;
        }

        if (DrawOfferedBy is null)
        {
            DrawOfferedBy = player;
        }
        else
        {
            Result = new GameResult(null, EndReason.Agreement);
        }

        OnChanged();
    }

    public void Resign(PieceColor player) => Finish(new GameResult(player.Opponent(), EndReason.Resignation));

    /// <summary>У игрока вышло время. Если у соперника остался один король, это ничья.</summary>
    public void Timeout(PieceColor player)
    {
        var opponentCanMate = Position.Pieces()
            .Any(item => item.Piece.Color != player && item.Piece.Type != PieceType.King);
        Finish(new GameResult(opponentCanMate ? player.Opponent() : null, EndReason.Timeout));
    }

    public void Finish(GameResult result)
    {
        EnsureInProgress();
        Result = result;
        OnChanged();
    }

    private GameResult? FindResult(Position position)
    {
        if (position.IsCheckmate)
        {
            return new GameResult(position.Turn.Opponent(), EndReason.Checkmate);
        }

        EndReason? draw =
            position.IsStalemate ? EndReason.Stalemate
            : position.IsInsufficientMaterial ? EndReason.InsufficientMaterial
            : position.HalfmoveClock >= 100 ? EndReason.FiftyMoves
            : moves.Select(move => move.After).Prepend(Start)
                .Count(other => other.RepetitionKey == position.RepetitionKey) >= 3 ? EndReason.ThreefoldRepetition
            : null;
        return draw is { } reason ? new GameResult(null, reason) : null;
    }

    private void EnsureInProgress()
    {
        if (Result is not null)
        {
            throw new ChessException("Партия уже закончена.");
        }
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
