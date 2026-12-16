using System.Xml.Linq;
using Avalonia.Media;
using Avalonia.Platform;
using Chess.Core;

namespace Chess.Desktop;

/// <summary>Контуры фигур из pieces.svg: силуэт цвета деталей и поверх него тело.</summary>
public static class PieceArt
{
    /// <summary>Сторона квадрата, в котором нарисованы контуры.</summary>
    public const double Size = 100;

    private static readonly IBrush White = new SolidColorBrush(Color.Parse("#fffdf6")).ToImmutable();
    private static readonly IBrush WhiteDetail = new SolidColorBrush(Color.Parse("#2a2724")).ToImmutable();
    private static readonly IBrush BlackDetail = new SolidColorBrush(Color.Parse("#e9e2d2")).ToImmutable();

    private static readonly Dictionary<PieceType, (Geometry Edge, Geometry Body)> Shapes = Load();

    public static void Draw(DrawingContext context, Piece piece)
    {
        var (edge, body) = Shapes[piece.Type];
        var (fill, detail) = piece.Color == PieceColor.White ? (White, WhiteDetail) : (WhiteDetail, BlackDetail);
        context.DrawGeometry(detail, new Pen(detail, 3, lineJoin: PenLineJoin.Round), edge);
        context.DrawGeometry(fill, null, body);
    }

    private static Dictionary<PieceType, (Geometry Edge, Geometry Body)> Load()
    {
        using var stream = AssetLoader.Open(new Uri("avares://Chess.Desktop/Assets/pieces.svg"));
        XNamespace svg = "http://www.w3.org/2000/svg";
        return XDocument.Load(stream).Descendants(svg + "symbol").ToDictionary(
            symbol => Enum.Parse<PieceType>(symbol.Attribute("id")!.Value, ignoreCase: true),
            symbol => symbol.Elements(svg + "path").Select(path => Geometry.Parse(path.Attribute("d")!.Value)).ToArray()
                is [var edge, var body] ? (edge, body) : throw new InvalidDataException("В символе фигуры должно быть два контура."));
    }
}
