using System.Text.RegularExpressions;

namespace Chess.Core;

/// <summary>Стандартная запись ходов: <c>e4</c>, <c>Nbd7</c>, <c>exd8=Q+</c>, <c>O-O</c>.</summary>
public static partial class San
{
    public static string Format(Position position, Move move)
    {
        var next = position.Play(move);
        return FormatWithoutCheck(position, move) + (next.IsCheckmate ? "#" : next.IsCheck ? "+" : "");
    }

    /// <summary>Понимает и стандартную запись (<c>Nf3</c>), и UCI (<c>g1f3</c>).</summary>
    public static Move Parse(Position position, string text)
    {
        if (Move.TryParse(text, out var uci) && position.LegalMoves.Contains(uci))
        {
            return uci;
        }

        var matches = FindMoves(position, text.TrimEnd('+', '#', '!', '?').Replace('0', 'O')).ToList();
        return matches switch
        {
            [var move] => move,
            [] => throw new ChessException($"Ход «{text}» невозможен."),
            _ => throw new ChessException($"Ход «{text}» неоднозначен: {string.Join(", ", matches)}."),
        };
    }

    private static string FormatWithoutCheck(Position position, Move move)
    {
        var piece = position[move.From]!;
        if (piece is King && Math.Abs(move.To.File - move.From.File) == 2)
        {
            return move.To.File == 6 ? "O-O" : "O-O-O";
        }

        var isCapture = position[move.To] is not null || (piece is Pawn && move.From.File != move.To.File);
        if (piece is Pawn)
        {
            var source = isCapture ? $"{move.From.ToString()[0]}x" : "";
            var promotion = move.Promotion is { } type ? $"={Piece.Create(type, PieceColor.White).Letter}" : "";
            return source + move.To + promotion;
        }

        var rivals = position.LegalMoves
            .Where(other => other.To == move.To && other.From != move.From && position[other.From] == piece)
            .Select(other => other.From)
            .ToList();
        var from = move.From.ToString();
        var hint = rivals.Count == 0 ? ""
            : rivals.All(square => square.File != move.From.File) ? from[..1]
            : rivals.All(square => square.Rank != move.From.Rank) ? from[1..]
            : from;
        return $"{piece.Letter}{hint}{(isCapture ? "x" : "")}{move.To}";
    }

    private static IEnumerable<Move> FindMoves(Position position, string text)
    {
        if (text is "O-O" or "O-O-O")
        {
            return position.LegalMoves.Where(move => FormatWithoutCheck(position, move) == text);
        }

        var match = SanPattern().Match(text);
        if (!match.Success)
        {
            return [];
        }

        string Part(string name) => match.Groups[name].Value;
        var letter = Part("piece") is [var p] ? p : 'P';
        return position.LegalMoves.Where(move =>
            position[move.From]!.Letter == letter
            && move.To.ToString() == Part("to")
            && move.From.ToString() is [var file, var rank]
            && (Part("file") is not [var f] || f == file)
            && (Part("rank") is not [var r] || r == rank)
            && (move.Promotion is { } type ? $"{Piece.Create(type, PieceColor.White).Letter}" : "") == Part("promotion"));
    }

    [GeneratedRegex("^(?<piece>[NBRQK])?(?<file>[a-h])?(?<rank>[1-8])?x?(?<to>[a-h][1-8])(=?(?<promotion>[NBRQ]))?$")]
    private static partial Regex SanPattern();
}
