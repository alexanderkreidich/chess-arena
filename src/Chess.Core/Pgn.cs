using System.Text;
using System.Text.RegularExpressions;

namespace Chess.Core;

/// <summary>Партия из PGN-файла. <c>Score</c> хранится отдельно: по ходам не видно, что соперник сдался.</summary>
public sealed record PgnGame(IReadOnlyDictionary<string, string> Tags, ChessGame Game, string Score);

/// <summary>Чтение и запись партий в формате PGN.</summary>
public static partial class Pgn
{
    private const int LineLength = 80;

    /// <param name="score">Счёт, если он известен помимо ходов: например, соперник сдался.</param>
    public static string Write(ChessGame game, string white, string black, DateTimeOffset date, string? score = null)
    {
        score ??= game.Result?.ToScore() ?? "*";
        var text = new StringBuilder();
        void Tag(string name, string value) =>
            text.Append($"[{name} \"{value.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"]\n");

        Tag("Event", "Chess Arena");
        Tag("Site", "?");
        Tag("Date", $"{date:yyyy.MM.dd}");
        Tag("Round", "-");
        Tag("White", white);
        Tag("Black", black);
        Tag("Result", score);
        if (game.Start.ToFen() != Position.Initial.ToFen())
        {
            Tag("SetUp", "1");
            Tag("FEN", game.Start.ToFen());
        }

        text.Append('\n');
        var column = 0;
        foreach (var token in NumberedMoves(game.Start, game.Moves.Select(move => move.San)).Append(score))
        {
            if (column > 0)
            {
                var wraps = column + 1 + token.Length > LineLength;
                text.Append(wraps ? '\n' : ' ');
                column = wraps ? 0 : column + 1;
            }

            text.Append(token);
            column += token.Length;
        }

        return text.Append('\n').ToString();
    }

    /// <summary>Читает первую партию файла. Комментарии и варианты пропускаются.</summary>
    public static PgnGame Parse(string text)
    {
        var tags = new Dictionary<string, string>();
        foreach (Match tag in TagPattern().Matches(text))
        {
            if (!tags.TryAdd(tag.Groups[1].Value, UnescapePattern().Replace(tag.Groups[2].Value, "$1")))
            {
                // Повтор тега — началась следующая партия.
                text = text[..tag.Index];
                break;
            }
        }

        var game = new ChessGame(tags.TryGetValue("FEN", out var fen) ? Position.FromFen(fen) : Position.Initial);
        var movetext = CommentPattern().Replace(TagPattern().Replace(text, " "), " ");
        var depth = 0;
        foreach (Match match in TokenPattern().Matches(movetext))
        {
            var token = match.Value;
            if (token is "(" or ")")
            {
                depth += token == "(" ? 1 : -1;
            }
            else if (token is "1-0" or "0-1" or "1/2-1/2" or "*")
            {
                if (depth == 0)
                {
                    return new PgnGame(tags, game, token);
                }
            }
            else if (depth == 0 && token[0] != '$')
            {
                game.Play(San.Parse(game.Position, token));
            }
        }

        return tags.Count == 0 && game.Moves.Count == 0
            ? throw new ChessException("В файле нет партии PGN.")
            : new PgnGame(tags, game, tags.GetValueOrDefault("Result", "*"));
    }

    /// <summary>Расставляет номера: <c>1.</c>, <c>e4</c>, <c>e5</c>, <c>2.</c>…</summary>
    private static IEnumerable<string> NumberedMoves(Position start, IEnumerable<string> moves)
    {
        var (number, turn) = (start.FullmoveNumber, start.Turn);
        var isFirst = true;
        foreach (var san in moves)
        {
            if (turn == PieceColor.White)
            {
                yield return $"{number}.";
            }
            else if (isFirst)
            {
                yield return $"{number}...";
            }

            yield return san;
            number += turn == PieceColor.Black ? 1 : 0;
            turn = turn.Opponent();
            isFirst = false;
        }
    }

    [GeneratedRegex("""^\s*\[(\w+)\s+"((?:[^"\\]|\\.)*)"\]""", RegexOptions.Multiline)]
    private static partial Regex TagPattern();

    [GeneratedRegex("""\\(.)""")]
    private static partial Regex UnescapePattern();

    [GeneratedRegex("""\{[^}]*\}|;[^\n]*""")]
    private static partial Regex CommentPattern();

    /// <summary>Номера ходов вида «12.» и «12...» не попадают ни в одну ветку и пропускаются.</summary>
    [GeneratedRegex("""[()*]|1-0|0-1|1/2-1/2|\$\d+|(?:[KQRBNa-h]|O-O|0-0)[^\s()]*""")]
    private static partial Regex TokenPattern();
}
