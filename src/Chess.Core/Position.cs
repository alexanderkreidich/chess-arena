namespace Chess.Core;

/// <summary>
/// Позиция на доске. Неизменяема: ход создаёт новую позицию.
/// Правила считает библиотека Gera.Chess, здесь — только перевод на наши типы и то, чего в ней нет.
/// </summary>
public sealed class Position
{
    private readonly ChessBoard board;
    private readonly string[] fen;
    private readonly Lazy<IReadOnlyList<Move>> legalMoves;

    private Position(ChessBoard board)
    {
        this.board = board;
        fen = board.ToFen().Split(' ');
        legalMoves = new(() =>
        [
            .. Pieces()
                .Where(item => item.Piece.Color == Turn)
                .SelectMany(item => board.Moves(new Chess.Position($"{item.Square}"), generateSan: false))
                .Select(FromLibrary),
        ]);
    }

    public static Position Initial { get; } = FromFen("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1");

    /// <summary>Чей ход.</summary>
    public PieceColor Turn => FromLibrary(board.Turn);

    public int FullmoveNumber => int.Parse(fen[5]);

    public Piece? this[Square square] =>
        board[square.File, square.Rank] is { } piece ? Piece.FromSymbol(piece.ToFenChar()) : null;

    public IReadOnlyList<Move> LegalMoves => legalMoves.Value;

    public bool IsCheck => IsKingChecked(Turn);

    /// <summary>Итог, который виден по самой позиции: мат, пат, нехватка фигур или правило 50 ходов.</summary>
    public GameResult? Result =>
        board.EndGame is { WonSide: { } winner } ? new GameResult(FromLibrary(winner), EndReason.Checkmate)
        : board.IsEndGame ? new GameResult(null, EndReason.Stalemate)
        : IsInsufficientMaterial ? new GameResult(null, EndReason.InsufficientMaterial)
        : int.Parse(fen[4]) >= 100 ? new GameResult(null, EndReason.FiftyMoves)
        : null;

    /// <summary>Позиции с одинаковым ключом считаются повторением.</summary>
    public string RepetitionKey => string.Join(' ', ToFen().Split(' ').Take(4));

    /// <summary>Запись хода, который привёл к этой позиции. Пат библиотека помечает знаком «$», в обычной записи его нет.</summary>
    internal string LastSan => board.ExecutedMoves[^1].San!.TrimEnd('$');

    /// <summary>
    /// Мат невозможен ни при какой игре: короли с одной лёгкой фигурой или со слонами на полях одного цвета.
    /// Библиотека считает ничьей и двух коней против короля, а по правилам ФИДЕ такая партия продолжается.
    /// </summary>
    private bool IsInsufficientMaterial
    {
        get
        {
            var rest = Pieces().Where(item => item.Piece.Type != PieceType.King).ToList();
            return rest is [] or [{ Piece.Type: PieceType.Knight or PieceType.Bishop }]
                || (rest.All(item => item.Piece.Type == PieceType.Bishop)
                    && rest.Select(item => item.Square.IsLight).Distinct().Count() == 1);
        }
    }

    public IEnumerable<(Square Square, Piece Piece)> Pieces() =>
        from square in Square.All
        let piece = this[square]
        where piece is not null
        select (square, piece);

    /// <summary>Делает ход или бросает <see cref="ChessException"/>, если он не по правилам.</summary>
    public Position Play(Move move)
    {
        if (!LegalMoves.Contains(move))
        {
            throw new ChessException($"Ход {move} невозможен.");
        }

        var next = ChessBoard.LoadFromFen(string.Join(' ', fen));
        var promotion = move.Promotion is null ? "" : $" - ={$"{move}"[^1]}";
        next.Move(new Chess.Move($"{{{move.From} - {move.To}{promotion}}}"));
        return new Position(next);
    }

    public static Position FromFen(string fen)
    {
        var fields = fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length == 4)
        {
            fields = [.. fields, "0", "1"];
        }

        ChessBoard board;
        try
        {
            board = ChessBoard.LoadFromFen(string.Join(' ', fields));
        }
        catch (Exception)
        {
            // На испорченной записи библиотека бросает что угодно, вплоть до выхода за границы массива.
            throw new ChessException($"Неверная запись FEN: «{fen}».");
        }

        // Библиотека проверяет только форму записи, а на невозможной позиции может упасть уже посреди партии.
        var position = new Position(board);
        var problem =
            position.fen[0] != fields[0] ? "в каждой горизонтали должно быть 8 полей"
            : position.Pieces().Any(item => item is { Piece.Type: PieceType.Pawn, Square.Rank: 0 or 7 }) ? "пешка на крайней горизонтали"
            : position.IsKingChecked(position.Turn.Opponent()) ? "король под шахом, а ход соперника"
            : !fields[2].Where(char.IsLetter).All(position.HasCastlingPieces) ? "для рокировки король и ладья должны стоять на своих местах"
            : null;
        return problem is null ? position : throw new ChessException($"Неверная позиция FEN: {problem}.");
    }

    public string ToFen()
    {
        // Поле взятия на проходе пишем, только если такое взятие действительно возможно: от этого зависит повторение позиций.
        var canCapture = LegalMoves.Any(move => $"{move.To}" == fen[3] && this[move.From]!.Type == PieceType.Pawn);
        return string.Join(' ', [.. fen[..3], canCapture ? fen[3] : "-", .. fen[4..]]);
    }

    public override string ToString() => ToFen();

    /// <exception cref="ChessException">Такой записи нет среди возможных ходов.</exception>
    internal Move ParseSan(string san)
    {
        try
        {
            return FromLibrary(board.ParseFromSan(san));
        }
        catch (ChessSanTooAmbiguousException)
        {
            throw new ChessException($"Ход «{san}» неоднозначен.");
        }
        catch (Chess.ChessException)
        {
            throw new ChessException($"Ход «{san}» невозможен.");
        }
    }

    private bool IsKingChecked(PieceColor color) =>
        color == PieceColor.White ? board.WhiteKingChecked : board.BlackKingChecked;

    private bool HasCastlingPieces(char right)
    {
        var (color, rank) = char.IsUpper(right) ? (PieceColor.White, 0) : (PieceColor.Black, 7);
        var rookFile = char.ToUpperInvariant(right) == 'K' ? 7 : 0;
        return this[new Square(4, rank)] == new Piece(PieceType.King, color)
            && this[new Square(rookFile, rank)] == new Piece(PieceType.Rook, color);
    }

    private static PieceColor FromLibrary(Chess.PieceColor color) =>
        color == Chess.PieceColor.White ? PieceColor.White : PieceColor.Black;

    private static Move FromLibrary(Chess.Move move) =>
        Move.TryParse($"{move.OriginalPosition}{move.NewPosition}{move.Promotion?.Type.AsChar}", out var result)
            ? result
            : throw new InvalidOperationException($"Библиотека вернула непонятный ход: {move}.");
}
