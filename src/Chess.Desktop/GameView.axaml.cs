using Avalonia.Controls;
using Avalonia.Threading;

namespace Chess.Desktop;

public sealed partial class GameView : UserControl
{
    public GameView()
    {
        InitializeComponent();
        Board.MoveMade += async (_, move) => await ((GameViewModel)DataContext!).MoveAsync(move);
        DataContextChanged += (_, _) =>
        {
            if (DataContext is GameViewModel game)
            {
                game.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(GameViewModel.Rows))
                    {
                        // Новая строка появится только после разметки.
                        Dispatcher.UIThread.Post(MovesScroll.ScrollToEnd, DispatcherPriority.Background);
                    }
                };
            }
        };
    }
}
