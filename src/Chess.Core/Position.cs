using System.Text;

namespace Chess.Core;

[Flags]
public enum CastlingRights
{
    None = 0,
    WhiteKingSide = 1,
    WhiteQueenSide = 2,
    BlackKingSide = 4,
    BlackQueenSide = 8,
}

/// <summary>Позиция на доске. Неизменяема: ход создаёт новую позицию.</summary>
public sealed class Position
{
    private const string InitialFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    private const string CastlingLetters = "KQkq";

    private readonly Piece?[] board;
    private readonly Lazy<IReadOnlyList<Move>> legalMoves;

    private Position(
        Piece?[] board, PieceColor turn, CastlingRights castling, Square? enPassant, int halfmoveClock, int fullmoveNumber)
    {
        this.board = board;
        Turn = turn;
        Castling = castling;
        EnPassant = enPassant;
        HalfmoveClock = halfmoveClock;
        FullmoveNumber = fullmoveNumber;
        legalMoves = new(() => [.. PseudoLegalMoves().Where(move => !Apply(move).IsKingAttacked(Turn))]);
    }

    public static Position Initial { get; } = FromFen(InitialFen);

    /// <summary>Чей ход.</summary>
    public PieceColor Turn { get; }

    public CastlingRights Castling { get; }

    /// <summary>Поле, которое пешка только что перепрыгнула двойным ходом.</summary>
    public Square? EnPassant { get; }

    /// <summary>Полуходы без взятий и движения пешек — для правила 50 ходов.</summary>
    public int HalfmoveClock { get; }

    public int FullmoveNumber { get; }

    public Piece? this[Square square] => board[square.Index];

    public IReadOnlyList<Move> LegalMoves => legalMoves.Value;

    public bool IsCheck => IsKingAttacked(Turn);

    public bool IsCheckmate => LegalMoves.Count == 0 && IsCheck;

    public bool IsStalemate => LegalMoves.Count == 0 && !IsCheck;

    /// <summary>Мат невозможен ни при какой игре: короли с одной лёгкой фигурой или со слонами на полях одного цвета.</summary>
    public bool IsInsufficientMaterial
    {
        get
        {
            var rest = Pieces().Where(item => item.Piece.Type != PieceType.King).ToList();
            return rest is [] or [{ Piece.Type: PieceType.Knight or PieceType.Bishop }]
                || (rest.All(item => item.Piece.Type == PieceType.Bishop)
                    && rest.Select(item => item.Square.IsLight).Distinct().Count() == 1);
        }
    }

    /// <summary>Позиции с одинаковым ключом считаются повторением.</summary>
    public string RepetitionKey => string.Join(' ', ToFen().Split(' ').Take(4));

    public IEnumerable<(Square Square, Piece Piece)> Pieces()
    {
        foreach (var square in Square.All)
        {
            if (this[square] is { } piece)
            {
                yield return (square, piece);
            }
        }
    }

    public bool IsAttacked(Square square, PieceColor by)
    {
        for (var i = 0; i < 64; i++)
        {
            if (board[i] is { } piece && piece.Color == by && piece.Attacks(this, Square.All[i], square))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Делает ход или бросает <see cref="ChessException"/>, если он не по правилам.</summary>
    public Position Play(Move move) =>
        LegalMoves.Contains(move) ? Apply(move) : throw new ChessException($"Ход {move} невозможен.");

    public static Position FromFen(string fen)
    {
        var fields = fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length is not (4 or 6))
        {
            throw new ChessException("В FEN должно быть 6 полей (счётчики ходов можно опустить).");
        }

        var board = ParseBoard(fields[0]);
        var turn = fields[1] switch
        {
            "w" => PieceColor.White,
            "b" => PieceColor.Black,
            _ => throw new ChessException("Очередь хода в FEN: w или b."),
        };
        var castling = ParseCastling(fields[2], board);
        var enPassant = fields[3] == "-" ? (Square?)null : ParseEnPassant(fields[3], board, turn);
        var (halfmoves, fullmoves) = (0, 1);
        if (fields.Length == 6
            && (!int.TryParse(fields[4], out halfmoves) || !int.TryParse(fields[5], out fullmoves)
                || halfmoves < 0 || fullmoves < 1))
        {
            throw new ChessException("Неверные счётчики ходов в FEN.");
        }

        var position = new Position(board, turn, castling, enPassant, halfmoves, fullmoves);
        return position.IsKingAttacked(turn.Opponent())
            ? throw new ChessException("Король под шахом, а ход соперника.")
            : position;
    }

    public string ToFen()
    {
        var text = new StringBuilder();
        for (var rank = 7; rank >= 0; rank--)
        {
            var empty = 0;
            for (var file = 0; file < 8; file++)
            {
                if (this[new Square(file, rank)] is not { } piece)
                {
                    empty++;
                    continue;
                }

                if (empty > 0)
                {
                    text.Append(empty);
                    empty = 0;
                }

                text.Append(piece.Symbol);
            }

            if (empty > 0)
            {
                text.Append(empty);
            }

            text.Append(rank > 0 ? '/' : ' ');
        }

        text.Append(Turn == PieceColor.White ? "w " : "b ");
        text.Append(Castling == CastlingRights.None
            ? "-"
            : string.Concat(CastlingLetters.Where((_, i) => Castling.HasFlag((CastlingRights)(1 << i)))));

        // Поле взятия на проходе пишем, только если такое взятие действительно возможно: от этого зависит повторение позиций.
        var canCapture = LegalMoves.Any(move => move.To == EnPassant && this[move.From] is Pawn);
        text.Append(canCapture ? $" {EnPassant}" : " -");
        return text.Append($" {HalfmoveClock} {FullmoveNumber}").ToString();
    }

    public override string ToString() => ToFen();

    internal bool CanCastle(PieceColor color, bool kingSide)
    {
        if (!Castling.HasFlag(RightFor(color, kingSide)) || IsCheck)
        {
            return false;
        }

        var rank = HomeRank(color);
        var between = kingSide ? new[] { 5, 6 } : [3, 2, 1];
        return between.All(file => this[new Square(file, rank)] is null)
            && !IsAttacked(new Square(between[0], rank), color.Opponent());
    }

    /// <summary>Делает ход без проверки правил.</summary>
    internal Position Apply(Move move)
    {
        var next = (Piece?[])board.Clone();
        var piece = this[move.From]!;
        var isCapture = this[move.To] is not null;
        Square? enPassant = null;

        next[move.From.Index] = null;
        next[move.To.Index] = move.Promotion is { } type ? Piece.Create(type, Turn) : piece;

        if (piece is Pawn)
        {
            if (move.To == EnPassant)
            {
                next[new Square(move.To.File, move.From.Rank).Index] = null;
            }
            else if (Math.Abs(move.To.Rank - move.From.Rank) == 2)
            {
                enPassant = move.From with { Rank = (move.From.Rank + move.To.Rank) / 2 };
            }
        }
        else if (piece is King && Math.Abs(move.To.File - move.From.File) == 2)
        {
            var (rookFrom, rookTo) = move.To.File == 6 ? (7, 5) : (0, 3);
            next[move.To.Rank * 8 + rookTo] = next[move.To.Rank * 8 + rookFrom];
            next[move.To.Rank * 8 + rookFrom] = null;
        }

        return new Position(
            next,
            Turn.Opponent(),
            Castling & ~(RightsLostAt(move.From) | RightsLostAt(move.To)),
            enPassant,
            piece is Pawn || isCapture ? 0 : HalfmoveClock + 1,
            FullmoveNumber + (Turn == PieceColor.Black ? 1 : 0));
    }

    private IEnumerable<Move> PseudoLegalMoves() => Pieces()
        .Where(item => item.Piece.Color == Turn)
        .SelectMany(item => item.Piece.PseudoLegalMoves(this, item.Square));

    private bool IsKingAttacked(PieceColor color)
    {
        var king = Array.FindIndex(board, piece => piece is King && piece.Color == color);
        return IsAttacked(Square.All[king], color.Opponent());
    }

    private static int HomeRank(PieceColor color) => color == PieceColor.White ? 0 : 7;

    private static CastlingRights RightFor(PieceColor color, bool kingSide) => (color, kingSide) switch
    {
        (PieceColor.White, true) => CastlingRights.WhiteKingSide,
        (PieceColor.White, false) => CastlingRights.WhiteQueenSide,
        (_, true) => CastlingRights.BlackKingSide,
        _ => CastlingRights.BlackQueenSide,
    };

    /// <summary>Права на рокировку, которые пропадают, когда с поля уходят или на нём бьют.</summary>
    private static CastlingRights RightsLostAt(Square square) => (square.File, square.Rank) switch
    {
        (4, 0) => CastlingRights.WhiteKingSide | CastlingRights.WhiteQueenSide,
        (7, 0) => CastlingRights.WhiteKingSide,
        (0, 0) => CastlingRights.WhiteQueenSide,
        (4, 7) => CastlingRights.BlackKingSide | CastlingRights.BlackQueenSide,
        (7, 7) => CastlingRights.BlackKingSide,
        (0, 7) => CastlingRights.BlackQueenSide,
        _ => CastlingRights.None,
    };

    private static Piece?[] ParseBoard(string text)
    {
        var board = new Piece?[64];
        var ranks = text.Split('/');
        if (ranks.Length != 8)
        {
            throw new ChessException("В FEN должно быть 8 горизонталей.");
        }

        for (var i = 0; i < 8; i++)
        {
            var (rank, file) = (7 - i, 0);
            foreach (var symbol in ranks[i])
            {
                if (symbol is >= '1' and <= '8')
                {
                    file += symbol - '0';
                    continue;
                }

                var piece = Piece.FromSymbol(symbol) ?? throw new ChessException($"Неизвестная фигура в FEN: «{symbol}».");
                if (file > 7 || (piece is Pawn && rank is 0 or 7))
                {
                    throw new ChessException($"Неверная горизонталь в FEN: «{ranks[i]}».");
                }

                board[rank * 8 + file++] = piece;
            }

            if (file != 8)
            {
                throw new ChessException($"В горизонтали FEN «{ranks[i]}» не 8 полей.");
            }
        }

        return board.Count(piece => piece is King { Color: PieceColor.White }) == 1
            && board.Count(piece => piece is King { Color: PieceColor.Black }) == 1
            ? board
            : throw new ChessException("У каждой стороны должен быть ровно один король.");
    }

    private static CastlingRights ParseCastling(string text, Piece?[] board)
    {
        var rights = CastlingRights.None;
        foreach (var letter in text == "-" ? "" : text)
        {
            var index = CastlingLetters.IndexOf(letter);
            if (index < 0)
            {
                throw new ChessException($"Неверные права на рокировку в FEN: «{text}».");
            }

            var (color, rookFile) = (index < 2 ? PieceColor.White : PieceColor.Black, index % 2 == 0 ? 7 : 0);
            var home = HomeRank(color) * 8;
            if (board[home + 4] is not King king || king.Color != color
                || board[home + rookFile] is not Rook rook || rook.Color != color)
            {
                throw new ChessException("Рокировка в FEN невозможна: король или ладья не на месте.");
            }

            rights |= (CastlingRights)(1 << index);
        }

        return rights;
    }

    private static Square ParseEnPassant(string text, Piece?[] board, PieceColor turn)
    {
        var square = Square.Parse(text);
        var (rank, pawnRank) = turn == PieceColor.White ? (5, 4) : (2, 3);
        return square.Rank == rank
            && board[square.Index] is null
            && board[pawnRank * 8 + square.File] is Pawn pawn && pawn.Color != turn
            ? square
            : throw new ChessException($"Взятие на проходе на поле {text} невозможно.");
    }
}
