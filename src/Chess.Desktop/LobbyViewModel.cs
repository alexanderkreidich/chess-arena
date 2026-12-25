using System.Collections.ObjectModel;
using Avalonia.Threading;
using Chess.Core;
using Chess.Core.Bots;
using Chess.Protocol;
using Chess.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Chess.Desktop;

/// <summary>Вариант в выпадающем списке.</summary>
public sealed record Choice<T>(string Text, T Value)
{
    public override string ToString() => Text;
}

/// <summary>Партия в списке на сервере.</summary>
public sealed record GameItem(string Id, string Players, string Details, string Action);

/// <summary>Создание партии и список партий на сервере.</summary>
public sealed partial class LobbyViewModel : ObservableObject
{
    private readonly MainViewModel main;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };

    public LobbyViewModel(MainViewModel main, string fen)
    {
        this.main = main;
        Fen = fen;
        (Server, Name) = (main.Settings.Server, main.Settings.Name);
        (Color, Time, BotLevel) = (Colors[0], Times[2], BotLevels[0]);
        timer.Tick += async (_, _) => await RefreshAsync();
        timer.Start();
    }

    public static IReadOnlyList<Choice<PieceColor?>> Colors { get; } =
        [new("случайный", null), new("белые", PieceColor.White), new("чёрные", PieceColor.Black)];

    public static IReadOnlyList<Choice<string?>> Times { get; } =
        [new("без часов", null), new("3 мин + 2 с", "3+2"), new("5 мин + 3 с", "5+3"), new("15 мин + 10 с", "15+10")];

    public static IReadOnlyList<Choice<int?>> BotLevels { get; } =
    [
        new("человек", null),
        .. Enumerable.Range(1, ChessBots.MaxLevel).Select(level => new Choice<int?>($"бот, уровень {level}", level)),
    ];

    public ObservableCollection<GameItem> Games { get; } = [];

    [ObservableProperty]
    public partial string Server { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial Choice<PieceColor?> Color { get; set; }

    [ObservableProperty]
    public partial Choice<string?> Time { get; set; }

    [ObservableProperty]
    public partial Choice<int?> BotLevel { get; set; }

    /// <summary>Начальная позиция; пусто — обычная.</summary>
    [ObservableProperty]
    public partial string Fen { get; set; }

    [ObservableProperty]
    public partial string Code { get; set; } = "";

    /// <summary>Почему список партий пуст.</summary>
    [ObservableProperty]
    public partial string ListMessage { get; private set; } = "Загружаю…";

    public void Stop() => timer.Stop();

    public async Task RefreshAsync()
    {
        try
        {
            var games = await new ChessHttpClient(Server).ListGamesAsync(null, CancellationToken.None);
            var items = games.Where(game => game.Status != GameStatus.Finished).Select(Describe).ToList();
            if (!items.SequenceEqual(Games))
            {
                Games.Clear();
                items.ForEach(Games.Add);
            }

            ListMessage = items.Count == 0 ? "Пока никого. Создайте партию — её увидят все, кто подключён к серверу." : "";
        }
        catch (ChessServerException e)
        {
            Games.Clear();
            ListMessage = e.Message;
        }
    }

    [RelayCommand]
    private Task CreateAsync() => main.AttemptAsync(() => main.CreateGameAsync(
        Server, Name, new CreateGameRequest(Color.Value, Time.Value, string.IsNullOrWhiteSpace(Fen) ? null : Fen.Trim()), BotLevel.Value));

    [RelayCommand]
    private Task JoinAsync() => OpenAsync(Code.Trim());

    [RelayCommand]
    private Task OpenAsync(string id) => id.Length == 0
        ? Task.CompletedTask
        : main.AttemptAsync(() => main.OpenGameAsync(Server, Name, id));

    private static GameItem Describe(GameState game)
    {
        var time = game.TimeControl ?? "без часов";
        return game.Status == GameStatus.Waiting
            ? new GameItem(
                game.Id,
                (game.White ?? game.Black)!,
                $"{game.Id} · {time} · вам {(game.White is null ? "белые" : "чёрные")}",
                "Играть")
            : new GameItem(game.Id, $"{game.White} — {game.Black}", $"{game.Id} · {time} · ходов: {game.Moves.Count}", "Открыть");
    }
}
