using Avalonia.Media;
using Chess.Protocol;

namespace Chess.Desktop;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>Цвета доски.</summary>
public sealed record BoardPalette(string Name, Color Light, Color Dark)
{
    public static IReadOnlyList<BoardPalette> All { get; } =
    [
        new("Песок", Color.Parse("#ebe4d4"), Color.Parse("#a8977f")),
        new("Лес", Color.Parse("#ebecd0"), Color.Parse("#739552")),
        new("Море", Color.Parse("#dee3e6"), Color.Parse("#7f99a8")),
    ];

    public static BoardPalette Find(string name) => All.FirstOrDefault(palette => palette.Name == name) ?? All[0];

    public override string ToString() => Name;
}

public sealed class DesktopSettings : ClientSettings
{
    public const string FileName = "desktop.json";

    public AppTheme Theme { get; set; }

    public string Palette { get; set; } = BoardPalette.All[0].Name;

    /// <summary>Подсвечивать поля, куда может пойти выбранная фигура.</summary>
    public bool ShowLegalMoves { get; set; } = true;
}
