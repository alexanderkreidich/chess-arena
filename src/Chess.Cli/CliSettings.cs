using Chess.Protocol;

namespace Chess.Cli;

internal sealed class CliSettings : ClientSettings
{
    public const string FileName = "cli.json";

    /// <summary>Рисовать фигуры буквами: для терминалов без шахматных символов.</summary>
    public bool Ascii { get; set; }
}
