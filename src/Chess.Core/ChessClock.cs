using System.Globalization;

namespace Chess.Core;

/// <summary>Контроль времени «минуты+секунды»: <c>5+3</c> — пять минут на партию и три секунды за ход.</summary>
public sealed record TimeControl(TimeSpan Initial, TimeSpan Increment)
{
    public static TimeControl Parse(string text)
    {
        var parts = text.Split('+');
        return parts.Length == 2
            && double.TryParse(parts[0], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var minutes)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && minutes is > 0 and <= 180 && seconds <= 60
            ? new TimeControl(TimeSpan.FromMinutes(minutes), TimeSpan.FromSeconds(seconds))
            : throw new ChessException("Контроль времени записывается как «5+3»: до 180 минут и до 60 секунд за ход.");
    }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Initial.TotalMinutes}+{Increment.TotalSeconds}");
}

/// <summary>Шахматные часы. Идёт время только той стороны, чей ход.</summary>
public sealed class ChessClock(TimeSpan white, TimeSpan black, TimeSpan increment, TimeProvider time)
{
    private TimeSpan white = white;
    private TimeSpan black = black;
    private long startedAt;

    /// <summary>Чьё время идёт; <c>null</c> — часы стоят.</summary>
    public PieceColor? Running { get; private set; }

    public TimeSpan Remaining(PieceColor color)
    {
        var saved = color == PieceColor.White ? white : black;
        var left = Running == color ? saved - time.GetElapsedTime(startedAt) : saved;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    public void Start(PieceColor color)
    {
        Running = color;
        startedAt = time.GetTimestamp();
    }

    /// <summary>Ход сделан: добавляет время сходившему и запускает часы соперника.</summary>
    public void Press()
    {
        if (Running is { } player)
        {
            Stop();
            if (player == PieceColor.White)
            {
                white += increment;
            }
            else
            {
                black += increment;
            }

            Start(player.Opponent());
        }
    }

    public void Stop()
    {
        (white, black) = (Remaining(PieceColor.White), Remaining(PieceColor.Black));
        Running = null;
    }
}
