using System.Text;
using Chess.Core;
using Chess.Protocol;

namespace Chess.Cli;

/// <summary>Рисует партию текстом: доска слева, игроки и последние ходы справа.</summary>
internal sealed class BoardText(bool ascii, bool useColor)
{
    private const int VisibleMoves = 5;
    private const string Reset = "\e[0m";
    private const string Bold = "\e[1m";

    /// <param name="remaining">Время игрока сейчас; <c>null</c> — партия без часов.</param>
    public IReadOnlyList<string> Render(GameState state, bool flipped, Func<PieceColor, TimeSpan?> remaining)
    {
        var board = BoardLines(state, flipped);
        var side = SideLines(state, flipped, remaining);
        return [.. board.Select((line, i) => i < side.Count ? $"{line}   {side[i]}" : line)];
    }

    public static string FormatClock(TimeSpan left)
    {
        var seconds = (int)Math.Ceiling(left.TotalSeconds);
        return $"{seconds / 60:00}:{seconds % 60:00}";
    }

    public static string Describe(GameState state) => state switch
    {
        { Status: GameStatus.Waiting } => $"Ждём соперника. Код партии: {state.Id}",
        { Result: { } result } => $"Партия закончена: {result}",
        { DrawOfferedBy: { } color } => $"{NameOf(color)} предлагают ничью",
        _ => $"Ход: {NameOf(state.Turn).ToLowerInvariant()}",
    };

    public static string NameOf(PieceColor color) => color == PieceColor.White ? "Белые" : "Чёрные";

    private List<string> BoardLines(GameState state, bool flipped)
    {
        var position = Position.FromFen(state.Fen);
        var lastMove = state.LastMove is { } text && Move.TryParse(text, out var move) ? move : (Move?)null;
        var files = flipped ? Enumerable.Range(0, 8).Reverse() : Enumerable.Range(0, 8);
        var ranks = flipped ? Enumerable.Range(0, 8) : Enumerable.Range(0, 8).Reverse();
        var header = "  " + string.Concat(files.Select(file => $" {(char)('a' + file)} ")) + "  ";

        var lines = new List<string> { header };
        foreach (var rank in ranks)
        {
            var line = new StringBuilder($"{rank + 1} ");
            foreach (var file in files)
            {
                var square = new Square(file, rank);
                var isLast = square == lastMove?.From || square == lastMove?.To;
                line.Append(Cell(position[square], square.IsLight, isLast));
            }

            lines.Add(line.Append($" {rank + 1}").ToString());
        }

        lines.Add(header);
        return lines;
    }

    private string Cell(Piece? piece, bool isLight, bool isLast)
    {
        if (!useColor)
        {
            var symbol = piece is null ? "·" : ascii ? piece.Symbol.ToString() : Glyph(piece, piece.Color);
            return isLast ? $"[{symbol}]" : $" {symbol} ";
        }

        // На цветной доске сторону задаёт цвет, поэтому берём сплошной символ для обеих.
        var content = piece is null ? " " : ascii ? piece.Symbol.ToString() : Glyph(piece, PieceColor.Black);
        var background = (isLast, isLight) switch { (true, true) => 222, (true, false) => 179, (_, true) => 187, _ => 101 };
        var foreground = piece?.Color == PieceColor.White ? 231 : 16;
        return $"\e[48;5;{background};38;5;{foreground}m {content} {Reset}";
    }

    /// <summary>Символы ♔–♙ и ♚–♟ идут в Юникоде подряд. U+FE0E запрещает рисовать пешку как эмодзи.</summary>
    private static string Glyph(Piece piece, PieceColor style)
    {
        var first = style == PieceColor.White ? '♔' : '♚';
        return $"{(char)(first + (PieceType.King - piece.Type))}︎";
    }

    private List<string> SideLines(GameState state, bool flipped, Func<PieceColor, TimeSpan?> remaining)
    {
        string Player(PieceColor color)
        {
            var name = (color == PieceColor.White ? state.White : state.Black) ?? "—";
            var clock = remaining(color) is { } left ? $"  {FormatClock(left)}" : "";
            var isTurn = state.Status == GameStatus.Active && state.Turn == color;
            var line = $"{(isTurn ? "►" : " ")} {NameOf(color),-6} {name}{clock}";
            return isTurn && useColor ? $"{Bold}{line}{Reset}" : line;
        }

        var bottom = flipped ? PieceColor.Black : PieceColor.White;
        return
        [
            $"{state.Id} · {state.TimeControl ?? "без часов"}",
            Player(bottom.Opponent()),
            "",
            .. MoveRows(state).TakeLast(VisibleMoves).Concat(Enumerable.Repeat("", VisibleMoves)).Take(VisibleMoves),
            Player(bottom),
            Describe(state),
        ];
    }

    private static IEnumerable<string> MoveRows(GameState state)
    {
        var start = Position.FromFen(state.StartFen);
        string[] cells = start.Turn == PieceColor.Black ? ["…", .. state.Moves] : [.. state.Moves];
        return cells.Chunk(2).Select((pair, i) => $"  {start.FullmoveNumber + i,3}. {pair[0],-7} {pair.ElementAtOrDefault(1)}");
    }
}
