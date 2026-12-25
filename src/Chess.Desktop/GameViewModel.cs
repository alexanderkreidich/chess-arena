using Avalonia.Threading;
using Chess.Core;
using Chess.Protocol;
using Chess.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Chess.Desktop;

/// <summary>Игрок на панели: имя, часы, чей ход.</summary>
public sealed record PlayerPanel(string Name, string Clock, bool IsTurn, bool IsLowOnTime);

/// <summary>Ход в списке. <c>Ply</c> — номер позиции после хода.</summary>
public sealed partial class MoveCell(int ply, string san) : ObservableObject
{
    public int Ply { get; } = ply;

    public string San { get; } = san;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}

public sealed record MoveRow(string Number, MoveCell? White, MoveCell? Black);

/// <summary>Партия на доске: идущая на сервере или открытая из PGN-файла. В обеих можно листать ходы.</summary>
public sealed partial class GameViewModel : ObservableObject
{
    private static readonly TimeSpan LowTime = TimeSpan.FromSeconds(20);

    private readonly ChessGame replay;
    private readonly GameSession? session;
    private readonly PgnGame? record;
    private readonly CancellationTokenSource stop = new();
    private readonly DispatcherTimer clockTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    /// <summary>Какая позиция на доске: 0 — начальная.</summary>
    private int ply;

    public GameViewModel(GameSession session)
    {
        this.session = session;
        replay = new ChessGame(Position.FromFen(session.State.StartFen));
        IsFlipped = session.Color == PieceColor.Black;
        session.Changed += (_, _) => Dispatcher.UIThread.Post(Refresh);
        clockTimer.Tick += (_, _) => RefreshPlayers();
        clockTimer.Start();
        Refresh();
    }

    public GameViewModel(PgnGame record)
    {
        this.record = record;
        replay = record.Game;
        Refresh();
        GoTo(0);
    }

    /// <summary>Соперник не пришёл, а партию закрывают — её надо отменить.</summary>
    public bool IsWaiting => session is { Color: not null, State.Status: GameStatus.Waiting };

    public string Title => session?.State.Id ?? "Запись партии";

    [ObservableProperty]
    public partial Position Position { get; private set; } = Position.Initial;

    [ObservableProperty]
    public partial Move? LastMove { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<Move> LegalMoves { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsFlipped { get; private set; }

    [ObservableProperty]
    public partial PlayerPanel? Top { get; private set; }

    [ObservableProperty]
    public partial PlayerPanel? Bottom { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<MoveRow> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    /// <summary>Отказ сервера или обрыв связи.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    public partial bool CanResign { get; private set; }

    [ObservableProperty]
    public partial string ResignText { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OfferDrawCommand))]
    public partial bool CanOfferDraw { get; private set; }

    [ObservableProperty]
    public partial bool IsPlaying { get; private set; }

    [ObservableProperty]
    public partial string DrawText { get; private set; } = "";

    private string WhiteName => session is null ? record!.Tags.GetValueOrDefault("White", "?") : session.State.White ?? "место свободно";

    private string BlackName => session is null ? record!.Tags.GetValueOrDefault("Black", "?") : session.State.Black ?? "место свободно";

    /// <summary>Следит за партией на сервере, пока её не закроют.</summary>
    public async Task RunAsync()
    {
        if (session is null)
        {
            return;
        }

        try
        {
            await session.RunAsync(stop.Token);
        }
        catch (OperationCanceledException)
        {
            // Партию закрыли.
        }
        catch (ChessServerException e)
        {
            Message = e.Message;
        }
    }

    public async Task CloseAsync()
    {
        clockTimer.Stop();
        await stop.CancelAsync();
        if (IsWaiting)
        {
            await AttemptAsync(() => session!.ResignAsync());
        }
    }

    public Task MoveAsync(Move move) => AttemptAsync(() => session!.MoveAsync(move.ToString()));

    public string ToPgn() =>
        Pgn.Write(replay, WhiteName, BlackName, DateTimeOffset.Now, record?.Score ?? session?.State.Result?.ToScore());

    [RelayCommand]
    private void Flip()
    {
        IsFlipped = !IsFlipped;
        RefreshPlayers();
    }

    [RelayCommand]
    private void First() => GoTo(0);

    [RelayCommand]
    private void Previous() => GoTo(ply - 1);

    [RelayCommand]
    private void Next() => GoTo(ply + 1);

    [RelayCommand]
    private void Last() => GoTo(replay.Moves.Count);

    [RelayCommand]
    private void GoTo(int target)
    {
        ply = Math.Clamp(target, 0, replay.Moves.Count);
        RefreshBoard();
    }

    [RelayCommand]
    private Task ResignAsync() => AttemptAsync(() => session!.ResignAsync());

    [RelayCommand(CanExecute = nameof(CanOfferDraw))]
    private Task OfferDrawAsync() => AttemptAsync(() => session!.OfferDrawAsync());

    private async Task AttemptAsync(Func<Task> action)
    {
        try
        {
            Message = "";
            await action();
        }
        catch (ChessServerException e)
        {
            Message = e.Message;
        }
    }

    private void Refresh()
    {
        // Если игрок листает старые ходы, новый ход не должен его сбивать.
        var wasAtEnd = ply == replay.Moves.Count;
        foreach (var san in session?.State.Moves.Skip(replay.Moves.Count) ?? [])
        {
            replay.Play(San.Parse(replay.Position, san));
        }

        Rows = CreateRows();
        GoTo(wasAtEnd ? replay.Moves.Count : ply);

        if (session is null)
        {
            return;
        }

        var state = session.State;
        IsPlaying = state.Status == GameStatus.Active && session.Color is not null;
        CanOfferDraw = IsPlaying && state.DrawOfferedBy != session.Color;
        DrawText = IsPlaying && state.DrawOfferedBy == session.Color?.Opponent() ? "Принять ничью" : "Ничья";
        CanResign = IsPlaying || IsWaiting;
        ResignText = IsWaiting ? "Отменить" : "Сдаться";
        Message = session.IsConnected ? "" : "Нет связи с сервером, подключаюсь…";
    }

    private void RefreshBoard()
    {
        var isAtEnd = ply == replay.Moves.Count;
        Position = ply == 0 ? replay.Start : replay.Moves[ply - 1].After;
        LastMove = ply == 0 ? null : replay.Moves[ply - 1].Move;
        LegalMoves = isAtEnd && session is { IsMyTurn: true } ? Position.LegalMoves : [];
        foreach (var cell in Rows.SelectMany(row => new[] { row.White, row.Black }).OfType<MoveCell>())
        {
            cell.IsCurrent = cell.Ply == ply;
        }

        Status = !isAtEnd ? $"Просмотр: ход {ply} из {replay.Moves.Count}" : DescribeGame();
        RefreshPlayers();
    }

    private string DescribeGame() => session?.State switch
    {
        null => $"Конец записи: {record!.Score}",
        { Status: GameStatus.Waiting } state => $"Ждём соперника. Код партии: {state.Id}",
        { Result: { } result } => $"Партия закончена: {result}",
        { DrawOfferedBy: { } color } when color == session.Color?.Opponent() => "Соперник предлагает ничью",
        _ when session.IsMyTurn => "Ваш ход",
        { Turn: PieceColor.White } => "Ходят белые",
        _ => "Ходят чёрные",
    };

    private void RefreshPlayers()
    {
        var bottom = IsFlipped ? PieceColor.Black : PieceColor.White;
        (Top, Bottom) = (CreatePanel(bottom.Opponent()), CreatePanel(bottom));
    }

    private PlayerPanel CreatePanel(PieceColor color)
    {
        var name = color == PieceColor.White ? WhiteName : BlackName;
        var left = session?.Remaining(color);
        var seconds = (int)Math.Ceiling(left?.TotalSeconds ?? 0);
        return new PlayerPanel(
            session?.Color == color ? $"{name} (вы)" : name,
            left is null ? "" : $"{seconds / 60}:{seconds % 60:00}",
            session?.State is { Status: GameStatus.Active } state && state.Turn == color,
            left < LowTime);
    }

    private List<MoveRow> CreateRows()
    {
        var cells = replay.Moves.Select((move, i) => new MoveCell(i + 1, move.San)).ToList<MoveCell?>();
        if (replay.Start.Turn == PieceColor.Black)
        {
            cells.Insert(0, null);
        }

        return [.. cells.Chunk(2).Select((pair, i) =>
            new MoveRow($"{replay.Start.FullmoveNumber + i}.", pair[0], pair.ElementAtOrDefault(1)))];
    }
}
