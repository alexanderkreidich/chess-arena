using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Chess.Core;
using Chess.Desktop;
using Chess.Protocol;
using Chess.Sdk;
using Chess.Tests;

[assembly: AvaloniaTestApplication(typeof(DesktopTestApp))]

namespace Chess.Tests;

public static class DesktopTestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    /// <summary>Тесты не должны трогать настоящие настройки и токены.</summary>
    [ModuleInitializer]
    public static void UseTemporarySettings() =>
        Environment.SetEnvironmentVariable("CHESS_ARENA_HOME", Directory.CreateTempSubdirectory("chess-arena-home-").FullName);
}

/// <summary>Графический клиент без экрана: настоящее окно, настоящая мышь и настоящий сервер.</summary>
public class DesktopTests
{
    [AvaloniaFact]
    public async Task PlayerMovesPieceWithMouse()
    {
        await using var server = new TestServer();
        var (window, main) = Open(server);
        Find<TextBox>(window, "NameBox").Text = "Анна";
        var lobby = Assert.IsType<LobbyViewModel>(main.Page);
        lobby.Color = LobbyViewModel.Colors.Single(color => color.Value == PieceColor.White);

        var create = Find<Button>(window, "CreateButton");
        ClickAt(window, create.TranslatePoint(create.Bounds.WithX(0).WithY(0).Center, window)!.Value);
        await UntilAsync(() => main.Game is not null);
        Assert.StartsWith("Ждём соперника", main.Game!.Status);

        var rival = await server.RegisterAsync("Борис");
        await rival.JoinGameAsync(main.Game.Title);
        await UntilAsync(() => main.Game.Status == "Ваш ход");
        Capture(window, "desktop-start");

        // Щелчок по фигуре и по полю.
        ClickSquare(window, "g1");
        Capture(window, "desktop-targets");
        ClickSquare(window, "f3");
        await UntilAsync(() => main.Game.Status == "Ходят чёрные");

        var state = await rival.GetGameAsync(main.Game.Title);
        Assert.Equal(["Nf3"], state.Moves);
        await rival.MoveAsync(state.Id, new MoveRequest("d5", state.Version));
        await UntilAsync(() => main.Game.Status == "Ваш ход");

        // Перетаскивание.
        Drag(window, "f3", "e5");
        await UntilAsync(() => main.Game.Status == "Ходят чёрные");
        Assert.Equal(["Nf3", "d5", "Ne5"], (await rival.GetGameAsync(state.Id)).Moves);

        await rival.ResignAsync(state.Id);
        await UntilAsync(() => main.Game.Status.StartsWith("Партия закончена: 1-0"));
        Capture(window, "desktop-end");
        Assert.Contains("1. Nf3 d5 2. Ne5 1-0", main.Game.ToPgn());
        window.Close();
    }

    [AvaloniaFact]
    public async Task PlayerReturnsToGameFromLobby()
    {
        await using var server = new TestServer();
        var (window, main) = Open(server);
        await main.CreateGameAsync(server.Url, "Анна", new CreateGameRequest(PieceColor.White));
        var id = main.Game!.Title;
        var rival = await server.RegisterAsync("Борис");
        await rival.JoinGameAsync(id);
        await UntilAsync(() => main.Game.Status == "Ваш ход");

        await main.ShowLobbyAsync();
        await main.OpenGameAsync(server.Url, "Анна", id);
        ClickSquare(window, "e2");
        ClickSquare(window, "e4");
        await UntilAsync(() => main.Game!.Status == "Ходят чёрные");
        Assert.Equal(["e4"], (await rival.GetGameAsync(id)).Moves);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ClosingWindowCancelsGameWithoutOpponent()
    {
        await using var server = new TestServer();
        var (window, main) = Open(server);
        await main.CreateGameAsync(server.Url, "Анна", new CreateGameRequest());

        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.SetResult();
        window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Empty(await new ChessHttpClient(server.Url).ListGamesAsync(null, default));
    }

    [AvaloniaFact]
    public async Task SavedGameCanBeBrowsedAndContinued()
    {
        await using var server = new TestServer();
        var (window, main) = Open(server);
        await main.OpenPgnAsync("""
            [White "Морфи"]
            [Black "Любители"]

            1. e4 e5 2. Nf3 d6 3. d4 Bg4 1-0
            """);

        var board = BoardOf(window);
        Assert.Equal(Position.Initial.ToFen(), board.Position.ToFen());

        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Assert.Equal("e2e4", board.LastMove.ToString());
        window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
        Assert.Equal("c8g4", board.LastMove.ToString());
        Assert.Equal("Конец записи: 1-0", main.Game!.Status);
        Assert.Contains("[White \"Морфи\"]", main.Game.ToPgn());
        Capture(window, "desktop-pgn");

        var fen = board.Position.ToFen();
        await main.PlayFromHereAsync();
        Assert.Equal(fen, Assert.IsType<LobbyViewModel>(main.Page).Fen);
        Capture(window, "desktop-lobby");
        window.Close();
    }

    [AvaloniaFact]
    public async Task BadInputIsExplained()
    {
        await using var server = new TestServer();
        var (window, main) = Open(server);

        await main.AttemptAsync(() => main.OpenPgnAsync("1. e5"));
        Assert.Contains("e5", main.Error);
        await main.AttemptAsync(() => main.OpenGameAsync(server.Url, "Анна", "ZZZZ"));
        Assert.Contains("ZZZZ", main.Error);
        await main.AttemptAsync(() => main.OpenGameAsync("не адрес", "Анна", "ZZZZ"));
        Assert.Contains("не адрес", main.Error);
        await main.AttemptAsync(() => main.StartAsync(["--bogus"]));
        Assert.Contains("--bogus", main.Error);
        await main.AttemptAsync(() => main.StartAsync(["--join"]));
        Assert.Contains("--join", main.Error);
        window.Close();
    }

    [AvaloniaFact]
    public async Task SettingsApplyAtOnceAndAreSaved()
    {
        await using var server = new TestServer();
        var (window, main) = Open(server);
        await main.OpenPgnAsync("1. e4 e5 1-0");

        window.KeyPressQwerty(PhysicalKey.Comma, RawInputModifiers.Control);
        var settings = Assert.IsType<SettingsWindow>(Assert.Single(window.OwnedWindows));
        Find<ComboBox>(settings, "ThemeBox").SelectedIndex = (int)AppTheme.Dark;
        Find<ComboBox>(settings, "PaletteBox").SelectedIndex = 1;
        Find<CheckBox>(settings, "LegalMovesBox").IsChecked = false;
        Capture(settings, "desktop-settings");
        settings.Close();

        Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
        Assert.Equal("Лес", BoardOf(window).Palette.Name);
        Assert.False(BoardOf(window).ShowLegalMoves);
        var saved = ClientSettings.Load<DesktopSettings>(DesktopSettings.FileName);
        Assert.Equal((AppTheme.Dark, "Лес", false), (saved.Theme, saved.Palette, saved.ShowLegalMoves));

        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        var help = Assert.IsType<HelpWindow>(Assert.Single(window.OwnedWindows));
        Assert.Contains(Descendants<TextBlock>(help), text => text.Text == StartOptions.Help);
        Capture(help, "desktop-help");
        help.Close();
        window.Close();
        ((App)Application.Current!).ApplyTheme(AppTheme.System);
    }

    private static (MainWindow Window, MainViewModel Main) Open(TestServer server)
    {
        var main = new MainViewModel(new DesktopSettings { Server = server.Url });
        var window = new MainWindow { DataContext = main };
        window.Show();
        return (window, main);
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Descendants<T>(window).Single(control => control.Name == name);

    private static BoardControl BoardOf(Window window) => Descendants<BoardControl>(window).Single();

    private static IEnumerable<T> Descendants<T>(Window window)
    {
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<T>();
    }

    private static void ClickSquare(Window window, string square) => ClickAt(window, CenterOf(window, square));

    private static void ClickAt(Window window, Point point)
    {
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    private static void Drag(Window window, string from, string to)
    {
        window.MouseDown(CenterOf(window, from), MouseButton.Left);
        window.MouseMove(CenterOf(window, to));
        Capture(window, "desktop-drag");
        window.MouseUp(CenterOf(window, to), MouseButton.Left);
    }

    private static Point CenterOf(Window window, string square)
    {
        var board = BoardOf(window);
        return board.TranslatePoint(board.SquareBounds(Square.Parse(square)).Center, window)!.Value;
    }

    /// <summary>Снимок окна для просмотра глазами: папку задаёт переменная CHESS_ARENA_SHOTS.</summary>
    private static void Capture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("CHESS_ARENA_SHOTS") is { Length: > 0 } folder)
        {
            window.CaptureRenderedFrame()!.Save(Path.Combine(folder, $"{name}.png"), new PngBitmapEncoderOptions());
        }
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Не дождались изменения на экране.");
            await Task.Delay(20);
        }
    }
}
