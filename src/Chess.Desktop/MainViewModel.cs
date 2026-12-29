using System.Net;
using Chess.Core;
using Chess.Protocol;
using Chess.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Chess.Desktop;

/// <summary>Переключает экраны «лобби» и «партия» и открывает партии.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    public MainViewModel(DesktopSettings settings)
    {
        Settings = settings;
        Page = new LobbyViewModel(this, fen: "");
    }

    public DesktopSettings Settings { get; }

    /// <summary><see cref="LobbyViewModel"/> или <see cref="GameViewModel"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Game), nameof(Title))]
    public partial ObservableObject Page { get; private set; }

    [ObservableProperty]
    public partial string Error { get; set; } = "";

    public GameViewModel? Game => Page as GameViewModel;

    public string Title => Game is { } game ? $"{game.Title} — Chess Arena" : "Chess Arena";

    public BoardPalette Palette => BoardPalette.Find(Settings.Palette);

    public bool ShowLegalMoves => Settings.ShowLegalMoves;

    /// <summary>Настройки изменились: сохраняет их и перерисовывает доску.</summary>
    public void ApplySettings()
    {
        Settings.Save(DesktopSettings.FileName);
        OnPropertyChanged(nameof(Palette));
        OnPropertyChanged(nameof(ShowLegalMoves));
    }

    public async Task StartAsync(IReadOnlyList<string> args)
    {
        var options = StartOptions.Parse(args);
        (Settings.Server, Settings.Name) = (options.Server ?? Settings.Server, options.Name ?? Settings.Name);
        await ShowLobbyAsync();
        if (options.PgnFile is { } file)
        {
            await AttemptAsync(async () => await OpenPgnAsync(await File.ReadAllTextAsync(file)));
        }
        else if (options.JoinId is { } id)
        {
            await AttemptAsync(() => OpenGameAsync(Settings.Server, Settings.Name, id));
        }
    }

    public async Task CreateGameAsync(string server, string name, CreateGameRequest request)
    {
        var client = await ConnectAsync(server, name);
        var seat = await client.CreateGameAsync(request);
        await ShowGameAsync(client, seat.Game, seat.Color);
    }

    /// <summary>Садится за доску, а если места заняты — смотрит.</summary>
    public async Task OpenGameAsync(string server, string name, string id)
    {
        var client = await ConnectAsync(server, name);
        Seat seat;
        try
        {
            seat = await client.JoinGameAsync(id);
        }
        catch (ChessServerException e) when (e.Status == HttpStatusCode.Conflict)
        {
            await ShowGameAsync(client, await client.GetGameAsync(id), color: null);
            return;
        }

        await ShowGameAsync(client, seat.Game, seat.Color);
    }

    public async Task OpenPgnAsync(string text)
    {
        var record = Pgn.Parse(text);
        await LeavePageAsync();
        Page = new GameViewModel(record);
    }

    [RelayCommand]
    public Task ShowLobbyAsync() => ShowLobbyAsync(fen: "");

    /// <summary>Новая партия с позиции, которая сейчас на доске.</summary>
    [RelayCommand]
    public Task PlayFromHereAsync() => ShowLobbyAsync(Game?.Position.ToFen() ?? "");

    /// <summary>Останавливает всё, что связано с текущим экраном. Вызывается и перед закрытием окна.</summary>
    public async Task LeavePageAsync()
    {
        Error = "";
        (Page as LobbyViewModel)?.Stop();
        if (Game is { } game)
        {
            await game.CloseAsync();
        }
    }

    /// <summary>Выполняет действие и показывает ошибку, если она случилась.</summary>
    public async Task AttemptAsync(Func<Task> action)
    {
        try
        {
            Error = "";
            await action();
        }
        catch (Exception e) when (e is ChessServerException or ChessException or IOException or UnauthorizedAccessException)
        {
            Error = e.Message;
        }
    }

    private async Task ShowLobbyAsync(string fen)
    {
        await LeavePageAsync();
        var lobby = new LobbyViewModel(this, fen);
        Page = lobby;
        await lobby.RefreshAsync();
    }

    private async Task ShowGameAsync(IChessClient client, GameState state, PieceColor? color)
    {
        await LeavePageAsync();
        var game = new GameViewModel(new GameSession(client, state, color));
        Page = game;
        _ = game.RunAsync();
    }

    private async Task<IChessClient> ConnectAsync(string server, string name)
    {
        var (client, isNew) = await Settings.ConnectAsync(server, name);
        if (isNew || (server, name) != (Settings.Server, Settings.Name))
        {
            (Settings.Server, Settings.Name) = (server, name);
            Settings.Save(DesktopSettings.FileName);
        }

        return client;
    }
}
