using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Chess.Core;

namespace Chess.Desktop;

/// <summary>
/// Доска: рисует позицию и превращает щелчки и перетаскивание в ходы. Правил не знает — ходит только по <see cref="LegalMoves"/>.
/// </summary>
public sealed class BoardControl : Control
{
    public static readonly StyledProperty<Position> PositionProperty =
        AvaloniaProperty.Register<BoardControl, Position>(nameof(Position), Position.Initial);

    public static readonly StyledProperty<Move?> LastMoveProperty =
        AvaloniaProperty.Register<BoardControl, Move?>(nameof(LastMove));

    public static readonly StyledProperty<IReadOnlyList<Move>> LegalMovesProperty =
        AvaloniaProperty.Register<BoardControl, IReadOnlyList<Move>>(nameof(LegalMoves), []);

    public static readonly StyledProperty<bool> IsFlippedProperty =
        AvaloniaProperty.Register<BoardControl, bool>(nameof(IsFlipped));

    public static readonly StyledProperty<BoardPalette> PaletteProperty =
        AvaloniaProperty.Register<BoardControl, BoardPalette>(nameof(Palette), BoardPalette.All[0]);

    public static readonly StyledProperty<bool> ShowLegalMovesProperty =
        AvaloniaProperty.Register<BoardControl, bool>(nameof(ShowLegalMoves), true);

    private static readonly IBrush LastMoveBrush = new SolidColorBrush(Color.Parse("#66d98a3c")).ToImmutable();
    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#88b93f1a")).ToImmutable();
    private static readonly IBrush CheckBrush = new SolidColorBrush(Color.Parse("#99d32f1f")).ToImmutable();
    private static readonly IBrush TargetBrush = new SolidColorBrush(Color.Parse("#6623211d")).ToImmutable();

    private Square? selected;
    private Point? dragPoint;

    static BoardControl() => AffectsRender<BoardControl>(
        PositionProperty, LastMoveProperty, LegalMovesProperty, IsFlippedProperty, PaletteProperty, ShowLegalMovesProperty);

    /// <summary>Игрок сделал ход на доске.</summary>
    public event EventHandler<Move>? MoveMade;

    public Position Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public Move? LastMove
    {
        get => GetValue(LastMoveProperty);
        set => SetValue(LastMoveProperty, value);
    }

    /// <summary>Ходы, которые сейчас может сделать игрок. Пусто — доска только для просмотра.</summary>
    public IReadOnlyList<Move> LegalMoves
    {
        get => GetValue(LegalMovesProperty);
        set => SetValue(LegalMovesProperty, value);
    }

    public bool IsFlipped
    {
        get => GetValue(IsFlippedProperty);
        set => SetValue(IsFlippedProperty, value);
    }

    public BoardPalette Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    public bool ShowLegalMoves
    {
        get => GetValue(ShowLegalMovesProperty);
        set => SetValue(ShowLegalMovesProperty, value);
    }

    private double CellSize => Math.Min(Bounds.Width, Bounds.Height) / 8;

    private Point Origin => new((Bounds.Width - 8 * CellSize) / 2, (Bounds.Height - 8 * CellSize) / 2);

    /// <summary>Прямоугольник поля внутри доски.</summary>
    public Rect SquareBounds(Square square)
    {
        var (column, row) = IsFlipped ? (7 - square.File, square.Rank) : (square.File, 7 - square.Rank);
        return new Rect(Origin.X + column * CellSize, Origin.Y + row * CellSize, CellSize, CellSize);
    }

    public void ClearSelection()
    {
        (selected, dragPoint) = (null, null);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var light = new SolidColorBrush(Palette.Light);
        var dark = new SolidColorBrush(Palette.Dark);
        var check = Position.IsCheck ? Position.Pieces().First(item => item.Piece is King && item.Piece.Color == Position.Turn).Square : (Square?)null;
        foreach (var square in Square.All)
        {
            var bounds = SquareBounds(square);
            context.FillRectangle(square.IsLight ? light : dark, bounds);
            var highlight = square == selected ? SelectedBrush
                : square == check ? CheckBrush
                : square == LastMove?.From || square == LastMove?.To ? LastMoveBrush
                : null;
            if (highlight is not null)
            {
                context.FillRectangle(highlight, bounds);
            }

            DrawCoordinates(context, square, bounds, square.IsLight ? dark : light);
        }

        foreach (var (square, piece) in Position.Pieces())
        {
            if (square != selected || dragPoint is null)
            {
                DrawPiece(context, piece, SquareBounds(square).Position);
            }
        }

        if (ShowLegalMoves)
        {
            foreach (var target in LegalMoves.Where(move => move.From == selected).Select(move => move.To).Distinct())
            {
                DrawTarget(context, SquareBounds(target), Position[target] is not null);
            }
        }

        if (dragPoint is { } point && selected is { } from && Position[from] is { } dragged)
        {
            DrawPiece(context, dragged, point - new Point(CellSize / 2, CellSize / 2));
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var side = Math.Min(availableSize.Width, availableSize.Height);
        return double.IsFinite(side) ? new Size(side, side) : new Size(400, 400);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LegalMovesProperty && !LegalMoves.Any(move => move.From == selected))
        {
            ClearSelection();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || SquareAt(e.GetPosition(this)) is not { } square)
        {
            return;
        }

        if (TryMove(square))
        {
            return;
        }

        if (square != selected && LegalMoves.Any(move => move.From == square))
        {
            selected = square;
            e.Pointer.Capture(this);
            InvalidateVisual();
        }
        else
        {
            ClearSelection();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (selected is not null && e.Pointer.Captured == this)
        {
            dragPoint = e.GetPosition(this);
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer.Captured != this)
        {
            return;
        }

        e.Pointer.Capture(null);
        var wasDragged = dragPoint is not null;
        dragPoint = null;
        InvalidateVisual();

        // Отпустили на том же поле — это щелчок: фигура остаётся выбранной.
        if (wasDragged && SquareAt(e.GetPosition(this)) is { } square && square != selected)
        {
            TryMove(square);
        }
    }

    private bool TryMove(Square to)
    {
        var moves = LegalMoves.Where(move => move.From == selected && move.To == to).ToList();
        switch (moves)
        {
            case []:
                return false;
            case [var move]:
                ClearSelection();
                MoveMade?.Invoke(this, move);
                return true;
            default:
                AskPromotion(moves);
                return true;
        }
    }

    private void AskPromotion(IEnumerable<Move> moves)
    {
        var menu = new MenuFlyout();
        foreach (var move in moves)
        {
            var item = new MenuItem
            {
                Header = move.Promotion switch
                {
                    PieceType.Queen => "Ферзь",
                    PieceType.Rook => "Ладья",
                    PieceType.Bishop => "Слон",
                    _ => "Конь",
                },
            };
            item.Click += (_, _) =>
            {
                ClearSelection();
                MoveMade?.Invoke(this, move);
            };
            menu.Items.Add(item);
        }

        menu.ShowAt(this, showAtPointer: true);
    }

    private Square? SquareAt(Point point)
    {
        var column = (int)Math.Floor((point.X - Origin.X) / CellSize);
        var row = (int)Math.Floor((point.Y - Origin.Y) / CellSize);
        return column is < 0 or > 7 || row is < 0 or > 7 ? null
            : IsFlipped ? new Square(7 - column, row) : new Square(column, 7 - row);
    }

    private void DrawPiece(DrawingContext context, Piece piece, Point position)
    {
        var scale = CellSize / PieceArt.Size;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(position.X, position.Y)))
        {
            PieceArt.Draw(context, piece);
        }
    }

    private void DrawTarget(DrawingContext context, Rect bounds, bool isCapture)
    {
        if (isCapture)
        {
            var radius = CellSize * 0.44;
            context.DrawEllipse(null, new Pen(TargetBrush, CellSize * 0.05), bounds.Center, radius, radius);
        }
        else
        {
            context.DrawEllipse(TargetBrush, null, bounds.Center, CellSize * 0.14, CellSize * 0.14);
        }
    }

    private void DrawCoordinates(DrawingContext context, Square square, Rect bounds, IBrush brush)
    {
        var (leftFile, bottomRank) = IsFlipped ? (7, 7) : (0, 0);
        var name = square.ToString();
        FormattedText Text(string text) => new(
            text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, Math.Max(8, CellSize * 0.15), brush);
        if (square.File == leftFile)
        {
            context.DrawText(Text(name[1..]), bounds.TopLeft + new Point(3, 1));
        }

        if (square.Rank == bottomRank)
        {
            var text = Text(name[..1]);
            context.DrawText(text, bounds.BottomRight - new Point(text.Width + 3, text.Height + 1));
        }
    }
}
