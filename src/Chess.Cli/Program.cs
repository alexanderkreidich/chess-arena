using System.CommandLine;
using System.CommandLine.Help;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Chess.Cli;
using Chess.Core;
using Chess.Core.Bots;
using Chess.Protocol;
using Chess.Sdk;

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ru");

var settings = ClientSettings.Load<CliSettings>(CliSettings.FileName);

var serverOption = new Option<string>("--server", "-s")
{
    Description = "Адрес сервера",
    DefaultValueFactory = _ => settings.Server,
    Recursive = true,
};
var nameOption = new Option<string?>("--name", "-n")
{
    Description = $"Имя игрока; по умолчанию {settings.Name}, у бота — bot-<уровень>",
    Recursive = true,
};
var asciiOption = new Option<bool>("--ascii")
{
    Description = "Фигуры буквами вместо символов",
    DefaultValueFactory = _ => settings.Ascii,
    Recursive = true,
};
var colorOption = new Option<PieceColor?>("--color", "-c") { Description = "Цвет: white или black; по умолчанию случайный" };
var timeOption = new Option<string?>("--time", "-t") { Description = "Контроль времени, например 5+3; по умолчанию без часов" };
var fenOption = new Option<string?>("--fen") { Description = "Начальная позиция в формате FEN" };
var idArgument = new Argument<string>("код") { Description = "Код партии, например K7QX" };

var root = new RootCommand("Chess Arena — шахматы по сети в терминале")
{
    serverOption, nameOption, asciiOption,
};

root.Options.OfType<HelpOption>().Single().Description = "Показать справку";

var play = new Command("play", "Создать партию и играть") { colorOption, timeOption, fenOption };
play.SetAction((parsed, ct) => RunAsync(async () =>
{
    EnsureTerminal();
    var client = await ConnectAsync(parsed, ct);
    var seat = await client.CreateGameAsync(NewGame(parsed), ct);
    await OpenScreenAsync(parsed, client, seat.Game, seat.Color, ct);
}));

var join = new Command("join", "Войти в партию или вернуться в свою") { idArgument };
join.SetAction((parsed, ct) => RunAsync(async () =>
{
    EnsureTerminal();
    var client = await ConnectAsync(parsed, ct);
    var seat = await client.JoinGameAsync(parsed.GetValue(idArgument)!, ct);
    await OpenScreenAsync(parsed, client, seat.Game, seat.Color, ct);
}));

var watch = new Command("watch", "Смотреть чужую партию") { idArgument };
watch.SetAction((parsed, ct) => RunAsync(async () =>
{
    EnsureTerminal();
    var client = Spectator(parsed);
    await OpenScreenAsync(parsed, client, await client.GetGameAsync(parsed.GetValue(idArgument)!, ct), color: null, ct);
}));

var list = new Command("list", "Показать открытые и идущие партии");
list.SetAction((parsed, ct) => RunAsync(async () =>
{
    var games = (await Spectator(parsed).ListGamesAsync(ct: ct)).Where(game => game.Status != GameStatus.Finished).ToList();
    foreach (var game in games)
    {
        var players = $"{game.White ?? "…"} — {game.Black ?? "…"}";
        Console.WriteLine($"{game.Id}  {players,-32} {game.TimeControl ?? "без часов",-10} {BoardText.Describe(game)}");
    }

    if (games.Count == 0)
    {
        Console.WriteLine("Открытых партий нет. Создать: chess play");
    }
}));

var create = new Command("create", "Создать партию и вывести её код (для скриптов)") { colorOption, timeOption, fenOption };
create.SetAction((parsed, ct) => RunAsync(async () =>
{
    var client = await ConnectAsync(parsed, ct);
    Console.WriteLine((await client.CreateGameAsync(NewGame(parsed), ct)).Game.Id);
}));

var show = new Command("show", "Показать позицию") { idArgument };
show.SetAction((parsed, ct) => RunAsync(async () =>
    Print(parsed, await Spectator(parsed).GetGameAsync(parsed.GetValue(idArgument)!, ct))));

var moveArgument = new Argument<string>("ход") { Description = "e2e4 или Nf3" };
var move = new Command("move", "Сделать один ход (для скриптов); если вы ещё не за доской — сесть") { idArgument, moveArgument };
move.SetAction((parsed, ct) => RunAsync(async () =>
{
    var client = await ConnectAsync(parsed, ct);
    var session = new GameSession(client, (await client.JoinGameAsync(parsed.GetValue(idArgument)!, ct)).Game, color: null);
    await session.MoveAsync(parsed.GetValue(moveArgument)!, ct);
    Print(parsed, session.State);
}));

var resign = new Command("resign", "Сдаться; партия без соперника отменяется") { idArgument };
resign.SetAction((parsed, ct) => RunAsync(async () =>
{
    var client = await ConnectAsync(parsed, ct);
    Console.WriteLine(BoardText.Describe(await client.ResignAsync(parsed.GetValue(idArgument)!, ct)));
}));

var pgn = new Command("pgn", "Вывести запись партии: chess pgn K7QX > game.pgn") { idArgument };
pgn.SetAction((parsed, ct) => RunAsync(async () =>
    Console.Write(await Spectator(parsed).GetPgnAsync(parsed.GetValue(idArgument)!, ct))));

var levelOption = new Option<int>("--level", "-l")
{
    Description = "Сила: 1 — случайные ходы, 2 — жадный, 3 — считает варианты",
    DefaultValueFactory = _ => 2,
};
levelOption.AcceptOnlyFromAmong([.. Enumerable.Range(1, ChessBots.MaxLevel).Select(level => level.ToString())]);
var joinOption = new Option<string?>("--join") { Description = "Сыграть одну партию с этим кодом вместо ожидания соперников" };
var bot = new Command("bot", "Запустить бота: он ждёт соперников и играет с каждым") { levelOption, joinOption, colorOption, timeOption, fenOption };
bot.SetAction((parsed, ct) => RunAsync(async () =>
{
    var level = parsed.GetValue(levelOption);
    var runner = new BotRunner(await ConnectAsync(parsed, ct, $"bot-{level}"), level);
    await (parsed.GetValue(joinOption) is { } id ? runner.PlayOneAsync(id, ct) : runner.ServeAsync(NewGame(parsed), ct));
}));

var config = new Command("config", "Показать настройки или сохранить новые: chess config --name Саша --ascii");
config.SetAction(parsed =>
{
    settings.Server = parsed.GetValue(serverOption)!;
    settings.Name = parsed.GetValue(nameOption) ?? settings.Name;
    settings.Ascii = parsed.GetValue(asciiOption);
    settings.Save(CliSettings.FileName);
    Console.WriteLine($"""
        Сервер:         {settings.Server}
        Имя:            {settings.Name}
        Фигуры буквами: {(settings.Ascii ? "да" : "нет")}
        Файл:           {Path.Combine(ClientSettings.Folder, CliSettings.FileName)}
        """);
});

foreach (var command in new[] { play, join, watch, list, create, show, move, resign, pgn, bot, config })
{
    root.Add(command);
}

// Закрытое окно терминала — такой же выход, как Ctrl+C: бот успеет отменить открытую партию.
using var closed = new CancellationTokenSource();
using var hangup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, signal =>
{
    signal.Cancel = true;
    closed.Cancel();
});
return await root.Parse(args).InvokeAsync(cancellationToken: closed.Token);

// Ошибки сервера и правил — это сообщения игроку, а не сбой программы.
static async Task<int> RunAsync(Func<Task> action)
{
    try
    {
        await action();
        return 0;
    }
    catch (Exception e) when (e is ChessServerException or ChessException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
    catch (OperationCanceledException)
    {
        return 130;
    }
}

async Task<IChessClient> ConnectAsync(ParseResult parsed, CancellationToken ct, string? defaultName = null)
{
    var name = parsed.GetValue(nameOption) ?? defaultName ?? settings.Name;
    var (client, isNew) = await settings.ConnectAsync(parsed.GetValue(serverOption)!, name, ct);
    if (isNew)
    {
        settings.Save(CliSettings.FileName);
    }

    return client;
}

IChessClient Spectator(ParseResult parsed) => new ChessHttpClient(parsed.GetValue(serverOption)!);

CreateGameRequest NewGame(ParseResult parsed) =>
    new(parsed.GetValue(colorOption), parsed.GetValue(timeOption), parsed.GetValue(fenOption));

BoardText Board(ParseResult parsed) => new(
    parsed.GetValue(asciiOption),
    useColor: !Console.IsOutputRedirected && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR")));

void Print(ParseResult parsed, GameState state)
{
    var session = new GameSession(Spectator(parsed), state, color: null);
    foreach (var line in Board(parsed).Render(state, flipped: false, session.Remaining))
    {
        Console.WriteLine(line);
    }
}

async Task OpenScreenAsync(ParseResult parsed, IChessClient client, GameState state, PieceColor? color, CancellationToken ct)
{
    var help = new StringWriter();
    root.Parse("--help").Invoke(new InvocationConfiguration { Output = help });
    await new GameScreen(new GameSession(client, state, color), Board(parsed), help.ToString()).RunAsync(ct);
}

// Проверяем до обращения к серверу, чтобы не оставить там пустую партию.
static void EnsureTerminal()
{
    if (Console.IsInputRedirected || Console.IsOutputRedirected)
    {
        throw new ChessException("Для игры нужен терминал. В скриптах используйте create, move и show.");
    }
}
