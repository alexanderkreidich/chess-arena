using System.Text;
using Chess.Core;
using Chess.Protocol;
using Chess.Sdk;

namespace Chess.Cli;

/// <summary>Партия на весь терминал: доска обновляется, пока игрок набирает ход.</summary>
internal sealed class GameScreen
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(30);

    private readonly GameSession session;
    private readonly BoardText board;
    private readonly string commandLineHelp;
    private readonly StringBuilder input = new();
    private bool flipped;
    private bool showHelp;
    private int helpOffset;
    private string message = "";
    private string drawn = "";

    /// <param name="commandLineHelp">Справка по параметрам запуска: показывается по F1 вместе с управлением.</param>
    public GameScreen(GameSession session, BoardText board, string commandLineHelp)
    {
        (this.session, this.board, this.commandLineHelp) = (session, board, commandLineHelp);
        flipped = session.Color == PieceColor.Black;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var watching = session.RunAsync(stop.Token);

        // Отдельный экран терминала, без переноса строк: после выхода вернётся всё, что было до игры.
        Console.Write("\e[?1049h\e[?7l");
        try
        {
            var isOpen = true;
            while (isOpen && !ct.IsCancellationRequested)
            {
                if (watching.IsFaulted)
                {
                    await watching;
                }

                Draw();
                isOpen = Console.KeyAvailable
                    ? await HandleKeyAsync(Console.ReadKey(intercept: true))
                    : await WaitAsync(ct);
            }
        }
        finally
        {
            Console.Write("\e[?7h\e[?1049l");
            await stop.CancelAsync();
            await ((Task)watching).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await LeaveAsync();
    }

    private static async Task<bool> WaitAsync(CancellationToken ct)
    {
        await Task.Delay(PollInterval, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return true;
    }

    /// <returns><c>false</c>, если игрок выходит.</returns>
    private async Task<bool> HandleKeyAsync(ConsoleKeyInfo key)
    {
        switch (key.Key)
        {
            case ConsoleKey.F1:
                (showHelp, helpOffset) = (!showHelp, 0);
                break;
            case ConsoleKey.UpArrow:
                helpOffset = Math.Max(0, helpOffset - 1);
                break;
            case ConsoleKey.DownArrow:
                helpOffset = Math.Min(helpOffset + 1, Math.Max(0, HelpLines().Count - Console.WindowHeight));
                break;
            case ConsoleKey.F2:
                flipped = !flipped;
                break;
            case ConsoleKey.Escape:
                showHelp = false;
                input.Clear();
                break;
            case ConsoleKey.Backspace when input.Length > 0:
                input.Length--;
                break;
            case ConsoleKey.Enter:
                var text = input.ToString().Trim();
                input.Clear();
                return await ExecuteAsync(text);
            default:
                if (!char.IsControl(key.KeyChar))
                {
                    input.Append(key.KeyChar);
                }

                break;
        }

        return true;
    }

    private async Task<bool> ExecuteAsync(string text)
    {
        message = "";
        try
        {
            switch (text.ToLowerInvariant())
            {
                case "":
                    showHelp = false;
                    break;
                case "quit" or "exit":
                    return false;
                case "help":
                    (showHelp, helpOffset) = (true, 0);
                    break;
                case "flip":
                    flipped = !flipped;
                    break;
                case "draw":
                    await session.OfferDrawAsync();
                    break;
                case "resign":
                    await session.ResignAsync();
                    break;
                default:
                    await session.MoveAsync(text);
                    break;
            }
        }
        catch (ChessServerException e)
        {
            message = e.Message;
        }

        return true;
    }

    private void Draw()
    {
        var lines = showHelp ? HelpLines().Skip(helpOffset) : GameLines();
        var frame = string.Join("\e[K\r\n", lines.Take(Console.WindowHeight));
        if (frame != drawn)
        {
            // Пишем кадр поверх старого, без очистки экрана: так он не мигает.
            Console.Write($"\e[?25l\e[H{frame}\e[K\e[J\e[?25h");
            drawn = frame;
        }
    }

    private IEnumerable<string> GameLines() =>
    [
        .. board.Render(session.State, flipped, session.Remaining),
        "",
        session.IsConnected ? message : "Нет связи с сервером, подключаюсь…",
        session.State.Status == GameStatus.Finished ? "quit — выход, F1 — справка"
            : session.Color is null ? "Вы зритель. quit — выход, F1 — справка"
            : "Ход: e2e4 или Nf3. Команды: draw, resign, flip, quit. F1 — справка",
        $"{(session.IsMyTurn ? "ваш ход" : "")}> {input}",
    ];

    private IReadOnlyList<string> HelpLines() =>
    [
        "УПРАВЛЕНИЕ",
        "  e2e4, Nf3, O-O   сделать ход (превращение: e7e8q или e8=Q)",
        "  draw             предложить или принять ничью",
        "  resign           сдаться",
        "  flip, F2         перевернуть доску",
        "  quit, Ctrl+C     выйти; в начатую партию можно вернуться командой chess join",
        "  F1, Esc          открыть и закрыть справку; ↑ и ↓ листают её",
        "",
        "ПАРАМЕТРЫ ЗАПУСКА",
        .. commandLineHelp.ReplaceLineEndings("\n").TrimEnd().Split('\n'),
    ];

    /// <summary>Отменяет партию без соперника и оставляет в терминале последнюю позицию.</summary>
    private async Task LeaveAsync()
    {
        if (session.Color is not null && session.State.Status == GameStatus.Waiting)
        {
            await session.ResignAsync();
            Console.WriteLine("Партия отменена: соперник не пришёл.");
            return;
        }

        foreach (var line in board.Render(session.State, flipped, session.Remaining))
        {
            Console.WriteLine(line);
        }

        if (session.Color is not null && session.State.Status == GameStatus.Active)
        {
            Console.WriteLine($"Партия продолжается. Вернуться: chess join {session.State.Id}");
        }
    }
}
