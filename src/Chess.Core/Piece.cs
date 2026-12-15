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

/// <summary>
/// Фигура. Наследник описывает главное — какие поля она бьёт; ходы и проверка шаха выводятся отсюда.
/// Фигуры неизменяемы, поэтому позиции разделяют одни и те же объекты.
/// </summary>
public abstract class Piece(PieceColor color)
{
    private static readonly Dictionary<char, Piece> BySymbol = Enum.GetValues<PieceColor>()
        .SelectMany(color => new Piece[]
        {
            new Pawn(color), new Knight(color), new Bishop(color), new Rook(color), new Queen(color), new King(color),
        })
        .ToDictionary(piece => piece.Symbol);

    public PieceColor Color { get; } = color;

    public abstract PieceType Type { get; }

    /// <summary>Буква фигуры в английской нотации: P, N, B, R, Q, K.</summary>
    public abstract char Letter { get; }

    /// <summary>Ценность в сотых долях пешки.</summary>
    public abstract int Value { get; }

    /// <summary>Буква FEN: белые заглавные, чёрные строчные.</summary>
    public char Symbol => Color == PieceColor.White ? Letter : char.ToLowerInvariant(Letter);

    public static Piece? FromSymbol(char symbol) => BySymbol.GetValueOrDefault(symbol);

    public static Piece Create(PieceType type, PieceColor color) =>
        BySymbol.Values.First(piece => piece.Type == type && piece.Color == color);

    /// <summary>Бьёт ли фигура с поля <paramref name="from"/> поле <paramref name="to"/>.</summary>
    public abstract bool Attacks(Position position, Square from, Square to);

    /// <summary>Ходы без учёта того, останется ли свой король под шахом.</summary>
    internal virtual IEnumerable<Move> PseudoLegalMoves(Position position, Square from)
    {
        foreach (var to in Square.All)
        {
            if (position[to]?.Color != Color && Attacks(position, from, to))
            {
                yield return new Move(from, to);
            }
        }
    }
}

/// <summary>Дальнобойная фигура: бьёт по прямой до первого препятствия.</summary>
public abstract class SlidingPiece(PieceColor color) : Piece(color)
{
    protected abstract bool CanSlide(int fileDistance, int rankDistance);

    public sealed override bool Attacks(Position position, Square from, Square to)
    {
        var files = to.File - from.File;
        var ranks = to.Rank - from.Rank;
        if (from == to || !CanSlide(Math.Abs(files), Math.Abs(ranks)))
        {
            return false;
        }

        var (fileStep, rankStep) = (Math.Sign(files), Math.Sign(ranks));
        var square = new Square(from.File + fileStep, from.Rank + rankStep);
        while (square != to)
        {
            if (position[square] is not null)
            {
                return false;
            }

            square = new Square(square.File + fileStep, square.Rank + rankStep);
        }

        return true;
    }
}

public sealed class Bishop(PieceColor color) : SlidingPiece(color)
{
    public override PieceType Type => PieceType.Bishop;
    public override char Letter => 'B';
    public override int Value => 330;

    protected override bool CanSlide(int fileDistance, int rankDistance) => fileDistance == rankDistance;
}

public sealed class Rook(PieceColor color) : SlidingPiece(color)
{
    public override PieceType Type => PieceType.Rook;
    public override char Letter => 'R';
    public override int Value => 500;

    protected override bool CanSlide(int fileDistance, int rankDistance) => fileDistance == 0 || rankDistance == 0;
}

public sealed class Queen(PieceColor color) : SlidingPiece(color)
{
    public override PieceType Type => PieceType.Queen;
    public override char Letter => 'Q';
    public override int Value => 900;

    protected override bool CanSlide(int fileDistance, int rankDistance) =>
        fileDistance == rankDistance || fileDistance == 0 || rankDistance == 0;
}

public sealed class Knight(PieceColor color) : Piece(color)
{
    public override PieceType Type => PieceType.Knight;
    public override char Letter => 'N';
    public override int Value => 320;

    public override bool Attacks(Position position, Square from, Square to) =>
        Math.Abs((to.File - from.File) * (to.Rank - from.Rank)) == 2;
}

public sealed class King(PieceColor color) : Piece(color)
{
    public override PieceType Type => PieceType.King;
    public override char Letter => 'K';
    public override int Value => 0;

    public override bool Attacks(Position position, Square from, Square to) =>
        from != to && Math.Abs(to.File - from.File) <= 1 && Math.Abs(to.Rank - from.Rank) <= 1;

    internal override IEnumerable<Move> PseudoLegalMoves(Position position, Square from)
    {
        foreach (var move in base.PseudoLegalMoves(position, from))
        {
            yield return move;
        }

        if (position.CanCastle(Color, kingSide: true))
        {
            yield return new Move(from, new Square(6, from.Rank));
        }

        if (position.CanCastle(Color, kingSide: false))
        {
            yield return new Move(from, new Square(2, from.Rank));
        }
    }
}

public sealed class Pawn(PieceColor color) : Piece(color)
{
    public override PieceType Type => PieceType.Pawn;
    public override char Letter => 'P';
    public override int Value => 100;

    private int Forward => Color == PieceColor.White ? 1 : -1;
    private int StartRank => Color == PieceColor.White ? 1 : 6;
    private int LastRank => Color == PieceColor.White ? 7 : 0;

    public override bool Attacks(Position position, Square from, Square to) =>
        to.Rank - from.Rank == Forward && Math.Abs(to.File - from.File) == 1;

    internal override IEnumerable<Move> PseudoLegalMoves(Position position, Square from)
    {
        var oneStep = new Square(from.File, from.Rank + Forward);
        if (position[oneStep] is null)
        {
            foreach (var move in WithPromotions(from, oneStep))
            {
                yield return move;
            }

            var twoSteps = new Square(from.File, from.Rank + 2 * Forward);
            if (from.Rank == StartRank && position[twoSteps] is null)
            {
                yield return new Move(from, twoSteps);
            }
        }

        foreach (var file in new[] { from.File - 1, from.File + 1 })
        {
            if (file is < 0 or > 7)
            {
                continue;
            }

            var target = new Square(file, oneStep.Rank);
            if (position[target] is { } piece ? piece.Color != Color : target == position.EnPassant)
            {
                foreach (var move in WithPromotions(from, target))
                {
                    yield return move;
                }
            }
        }
    }

    private IEnumerable<Move> WithPromotions(Square from, Square to) => to.Rank == LastRank
        ? new[] { PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight }.Select(type => new Move(from, to, type))
        : [new Move(from, to)];
}
