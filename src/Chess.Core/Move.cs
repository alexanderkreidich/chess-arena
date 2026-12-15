namespace Chess.Core;

/// <summary>Ход. Записывается в формате UCI: <c>e2e4</c>, <c>e7e8q</c>; рокировка — ход короля, <c>e1g1</c>.</summary>
public readonly record struct Move(Square From, Square To, PieceType? Promotion = null)
{
    private const string PromotionLetters = "nbrq";

    public static bool TryParse(string text, out Move move)
    {
        move = default;
        if (text.Length is not (4 or 5)
            || !Square.TryParse(text[..2], out var from)
            || !Square.TryParse(text[2..4], out var to))
        {
            return false;
        }

        PieceType? promotion = null;
        if (text.Length == 5)
        {
            var index = PromotionLetters.IndexOf(text[4]);
            if (index < 0)
            {
                return false;
            }

            promotion = PieceType.Knight + index;
        }

        move = new Move(from, to, promotion);
        return true;
    }

    public override string ToString() =>
        Promotion is { } type ? $"{From}{To}{PromotionLetters[type - PieceType.Knight]}" : $"{From}{To}";
}
