namespace Chess.Core;

/// <summary>Поле доски. <c>File</c> — вертикаль a–h (0–7), <c>Rank</c> — горизонталь 1–8 (0–7).</summary>
public readonly record struct Square(int File, int Rank)
{
    /// <summary>Все 64 поля от a1 до h8.</summary>
    public static IReadOnlyList<Square> All { get; } =
        [.. Enumerable.Range(0, 64).Select(i => new Square(i % 8, i / 8))];

    public int Index => Rank * 8 + File;

    public bool IsLight => (File + Rank) % 2 == 1;

    public static Square Parse(string text) =>
        TryParse(text, out var square) ? square : throw new ChessException($"Нет такого поля: «{text}».");

    public static bool TryParse(string text, out Square square)
    {
        square = text.Length == 2 ? new Square(text[0] - 'a', text[1] - '1') : default;
        return text.Length == 2 && square is { File: >= 0 and < 8, Rank: >= 0 and < 8 };
    }

    public override string ToString() => $"{(char)('a' + File)}{Rank + 1}";
}
