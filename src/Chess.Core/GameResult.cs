namespace Chess.Core;

public enum EndReason
{
    Checkmate,
    Resignation,
    Timeout,
    Stalemate,
    InsufficientMaterial,
    ThreefoldRepetition,
    FiftyMoves,
    Agreement,

    /// <summary>Партию отменили до прихода соперника.</summary>
    Aborted,
}

/// <summary>Итог партии. <c>Winner == null</c> — ничья или отмена.</summary>
public sealed record GameResult(PieceColor? Winner, EndReason Reason)
{
    /// <summary>Счёт в записи PGN.</summary>
    public string ToScore() => (Winner, Reason) switch
    {
        (PieceColor.White, _) => "1-0",
        (PieceColor.Black, _) => "0-1",
        (_, EndReason.Aborted) => "*",
        _ => "1/2-1/2",
    };

    public override string ToString() => $"{ToScore()}, " + Reason switch
    {
        EndReason.Checkmate => "мат",
        EndReason.Resignation => "соперник сдался",
        EndReason.Timeout => "время вышло",
        EndReason.Stalemate => "пат",
        EndReason.InsufficientMaterial => "мат невозможен",
        EndReason.ThreefoldRepetition => "троекратное повторение",
        EndReason.FiftyMoves => "правило 50 ходов",
        EndReason.Agreement => "ничья по соглашению",
        EndReason.Aborted => "партия отменена",
        _ => Reason.ToString(),
    };
}
