using System.Text.RegularExpressions;

namespace Chess.Core;

/// <summary>Партия из PGN-файла. <c>Score</c> хранится отдельно: по ходам не видно, что соперник сдался.</summary>
public sealed record PgnGame(IReadOnlyDictionary<string, string> Tags, ChessGame Game, string Score);

/// <summary>Чтение и запись партий в формате PGN.</summary>
public static partial class Pgn
{
    /// <param name="score">Счёт, если он известен помимо ходов: например, соперник сдался.</param>
    public static string Write(ChessGame game, string white, string black, DateTimeOffset date, string? score = null)
    {
        score ??= game.Result?.ToScore() ?? "*";
        var start = game.Start;
        var tags = new List<(string Name, string Value)>
        {
            ("Event", "Chess Arena"), ("Site", "?"), ("Date", $"{date:yyyy.MM.dd}"), ("Round", "-"),
            ("White", white), ("Black", black), ("Result", score),
        };
        if (start.ToFen() != Position.Initial.ToFen())
        {
            tags.AddRange([("SetUp", "1"), ("FEN", start.ToFen())]);
        }

        var firstPly = start.FullmoveNumber * 2 + (int)start.Turn;
        var moves = game.Moves.Select((move, i) =>
            (firstPly + i) % 2 == 0 ? $"{(firstPly + i) / 2}. {move.San}"
            : i == 0 ? $"{firstPly / 2}... {move.San}"
            : move.San);

        // Кавычки внутри значения библиотека при чтении не понимает.
        return string.Concat(tags.Select(tag => $"[{tag.Name} \"{tag.Value.Replace('"', '\'')}\"]\n"))
            + "\n" + LinePattern().Replace(string.Join(' ', moves.Append(score)), "$1\n");
    }

    /// <summary>Читает первую партию файла. Комментарии и варианты пропускаются.</summary>
    public static PgnGame Parse(string text)
    {
        text = VariationPattern().Replace(CommentPattern().Replace(text, " "), " ");
        ChessBoard board;
        try
        {
            board = ChessBoard.LoadFromPgn(FirstGamePattern().Match(text).Value);
        }
        catch (ChessSanNotFoundException e)
        {
            throw new ChessException($"Ход «{e.SanMove}» невозможен.");
        }
        catch (Exception e)
        {
            // Как и с FEN: тип исключения на испорченном файле предсказать нельзя.
            throw new ChessException($"Файл PGN не разобран: {e.Message}");
        }

        var game = new ChessGame(board.Headers.TryGetValue("FEN", out var fen) ? Position.FromFen(fen) : Position.Initial);
        foreach (var move in board.ExecutedMoves)
        {
            game.Play(game.Position.ParseSan(move.San!.TrimEnd('$')));
        }

        if (board.Headers.Count == 0 && game.Moves.Count == 0)
        {
            throw new ChessException("В файле нет партии PGN.");
        }

        var score = board.EndGame is not { } end ? board.Headers.GetValueOrDefault("Result", "*")
            : end.WonSide is null ? "1/2-1/2"
            : end.WonSide == Chess.PieceColor.White ? "1-0"
            : "0-1";
        return new PgnGame(board.Headers, game, score);
    }

    /// <summary>Строка не длиннее 80 знаков вместе с пробелом или концом текста после неё.</summary>
    [GeneratedRegex("(.{1,80})(?: |$)")]
    private static partial Regex LinePattern();

    /// <summary>Комментарии в скобках и до конца строки, а также оценки ходов вида <c>$1</c>.</summary>
    [GeneratedRegex("""\{[^}]*\}|(?<!^\[.*);.*$|\$\d+""", RegexOptions.Multiline)]
    private static partial Regex CommentPattern();

    /// <summary>Варианты в круглых скобках, в том числе вложенные: библиотека понимает только один уровень.</summary>
    [GeneratedRegex("""\((?>[^()]+|(?<open>\()|(?<-open>\)))*(?(open)(?!))\)""")]
    private static partial Regex VariationPattern();

    /// <summary>Теги и ходы до тегов следующей партии.</summary>
    [GeneratedRegex("""\A\s*(?:\[.*\]\s*)*[^\[]*""")]
    private static partial Regex FirstGamePattern();
}
