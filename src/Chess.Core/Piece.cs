namespace Chess.Core;

public enum PieceType
{
    Pawn,
    Knight,
    Bishop,
    Rook,
    Queen,
    King,
}

public sealed record Piece(PieceType Type, PieceColor Color)
{
    private const string Letters = "PNBRQK";

    /// <summary>Буква FEN: белые заглавные, чёрные строчные.</summary>
    public char Symbol => Color == PieceColor.White ? Letters[(int)Type] : char.ToLowerInvariant(Letters[(int)Type]);

    internal static Piece FromSymbol(char symbol) => new(
        (PieceType)Letters.IndexOf(char.ToUpperInvariant(symbol)),
        char.IsUpper(symbol) ? PieceColor.White : PieceColor.Black);
}
