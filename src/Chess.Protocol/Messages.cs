using System.Text.Json;
using System.Text.Json.Serialization;
using Chess.Core;

namespace Chess.Protocol;

public enum GameStatus
{
    /// <summary>Ждёт второго игрока.</summary>
    Waiting,
    Active,
    Finished,
}

/// <summary>Полное состояние партии. Его достаточно, чтобы нарисовать доску и сделать ход.</summary>
/// <param name="Id">Короткий код партии, его можно продиктовать сопернику.</param>
/// <param name="Version">Растёт при каждом изменении партии. Нужен в запросе хода.</param>
/// <param name="White">Имя игрока или <c>null</c>, если место свободно.</param>
/// <param name="Black">Имя игрока или <c>null</c>, если место свободно.</param>
/// <param name="Turn">Чей ход.</param>
/// <param name="StartFen">Позиция, с которой началась партия.</param>
/// <param name="Fen">Текущая позиция.</param>
/// <param name="Moves">Все ходы в стандартной записи: <c>e4</c>, <c>Nf3</c>.</param>
/// <param name="LastMove">Последний ход в формате UCI: <c>e2e4</c>.</param>
/// <param name="LegalMoves">Все возможные сейчас ходы в формате UCI. Пусто, если партия не идёт.</param>
/// <param name="DrawOfferedBy">Кто предложил ничью и ждёт ответа.</param>
/// <param name="TimeControl">Например, <c>5+3</c>: пять минут и три секунды за ход; <c>null</c> — без часов.</param>
/// <param name="Clock">Оставшееся время на момент отправки.</param>
/// <param name="Result">Итог или <c>null</c>, если партия не закончена.</param>
public sealed record GameState(
    string Id,
    GameStatus Status,
    int Version,
    string? White,
    string? Black,
    PieceColor Turn,
    string StartFen,
    string Fen,
    IReadOnlyList<string> Moves,
    string? LastMove,
    IReadOnlyList<string> LegalMoves,
    PieceColor? DrawOfferedBy,
    string? TimeControl,
    ClockState? Clock,
    GameResult? Result);

public sealed record ClockState(long WhiteMs, long BlackMs);

/// <summary>Место игрока за доской.</summary>
public sealed record Seat(PieceColor Color, GameState Game);

public sealed record CreatePlayerRequest(string Name);

/// <param name="Token">Секрет игрока для заголовка <c>Authorization: Bearer …</c>.</param>
public sealed record PlayerSession(string Name, string Token);

/// <param name="Color">Цвет создателя; <c>null</c> — случайный.</param>
/// <param name="TimeControl">Например, <c>5+3</c>; <c>null</c> — без часов.</param>
/// <param name="Fen">Начальная позиция; <c>null</c> — обычная.</param>
public sealed record CreateGameRequest(PieceColor? Color = null, string? TimeControl = null, string? Fen = null);

/// <param name="Move">Ход в формате UCI (<c>g1f3</c>) или в стандартной записи (<c>Nf3</c>).</param>
/// <param name="Version">Версия состояния, которую видел игрок.</param>
public sealed record MoveRequest(string Move, int Version);

public static class ChessJson
{
    public static JsonSerializerOptions Options { get; } = Configure(new(JsonSerializerDefaults.Web));

    public static JsonSerializerOptions Configure(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}
