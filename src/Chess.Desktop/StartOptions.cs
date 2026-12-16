using Chess.Core;

namespace Chess.Desktop;

/// <summary>Параметры командной строки графического клиента.</summary>
public sealed record StartOptions(string? PgnFile = null, string? JoinId = null, string? Server = null, string? Name = null)
{
    public const string Help = """
        Chess.Desktop [файл.pgn] [--join КОД] [--server АДРЕС] [--name ИМЯ]

          файл.pgn         открыть запись партии
          --join КОД       сразу войти в партию
          --server АДРЕС   адрес сервера, например http://localhost:5080
          --name ИМЯ       имя игрока
        """;

    /// <exception cref="ChessException">Неизвестный параметр или нет значения.</exception>
    public static StartOptions Parse(IReadOnlyList<string> args)
    {
        var options = new StartOptions();
        for (var i = 0; i < args.Count; i++)
        {
            string Value() => ++i < args.Count ? args[i] : throw new ChessException($"После {args[^1]} нужно значение.");
            options = args[i] switch
            {
                "--join" => options with { JoinId = Value() },
                "--server" => options with { Server = Value() },
                "--name" => options with { Name = Value() },
                ['-', ..] => throw new ChessException($"Неизвестный параметр {args[i]}. Справка — F1."),
                _ => options with { PgnFile = args[i] },
            };
        }

        return options;
    }
}
