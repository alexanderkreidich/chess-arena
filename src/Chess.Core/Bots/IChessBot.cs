namespace Chess.Core.Bots;

/// <summary>Выбирает ход. Свой бот — это новая реализация этого интерфейса.</summary>
public interface IChessBot
{
    Move ChooseMove(Position position);
}

public static class ChessBots
{
    public const int MaxLevel = 3;

    /// <summary>Уровни: 1 — случайные ходы, 2 — жадный, 3 — считает на три полухода вперёд.</summary>
    public static IChessBot Create(int level) => level switch
    {
        1 => new RandomBot(),
        2 => new SearchBot(depth: 1, countExchanges: false),
        3 => new SearchBot(depth: 3, countExchanges: true),
        _ => throw new ChessException($"Уровень бота: от 1 до {MaxLevel}."),
    };
}
