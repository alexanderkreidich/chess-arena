namespace Chess.Core;

/// <summary>Нарушение правил шахмат или ошибка в записи хода, FEN или PGN. Текст можно показать игроку.</summary>
public sealed class ChessException(string message) : Exception(message);
