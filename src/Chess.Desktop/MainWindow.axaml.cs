using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Chess.Desktop;

public sealed partial class MainWindow : Window
{
    private static readonly FilePickerFileType PgnFiles = new("Партии PGN") { Patterns = ["*.pgn"] };

    private bool isLeaving;

    public MainWindow() => InitializeComponent();

    private MainViewModel Main => (MainViewModel)DataContext!;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        var command = Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;
        var isCommand = e.KeyModifiers == command || e.KeyModifiers == KeyModifiers.Control;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.F1:
                OnHelp(this, e);
                break;
            case Key.OemComma when isCommand:
                OnSettings(this, e);
                break;
            case Key.O when isCommand:
                OnOpen(this, e);
                break;
            case Key.S when isCommand:
                OnSave(this, e);
                break;
            case Key.F when e.KeyModifiers == KeyModifiers.None:
                Main.Game?.FlipCommand.Execute(null);
                break;
            case Key.Left:
                Main.Game?.PreviousCommand.Execute(null);
                break;
            case Key.Right:
                Main.Game?.NextCommand.Execute(null);
                break;
            case Key.Home:
                Main.Game?.FirstCommand.Execute(null);
                break;
            case Key.End:
                Main.Game?.LastCommand.Execute(null);
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (isLeaving)
        {
            return;
        }

        // Сначала отменяем партию, в которую никто не пришёл, и останавливаем бота, потом закрываем окно.
        e.Cancel = true;
        isLeaving = true;
        await Main.LeavePageAsync();
        Close();
    }

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Открыть партию",
            FileTypeFilter = [PgnFiles],
        });
        if (files is [var file])
        {
            await Main.AttemptAsync(async () =>
            {
                await using var stream = await file.OpenReadAsync();
                using var reader = new StreamReader(stream);
                await Main.OpenPgnAsync(await reader.ReadToEndAsync());
            });
        }
    }

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (Main.Game is not { } game)
        {
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Сохранить партию",
            SuggestedFileName = $"{game.Title}.pgn",
            DefaultExtension = "pgn",
            FileTypeChoices = [PgnFiles],
        });
        if (file is not null)
        {
            await Main.AttemptAsync(async () =>
            {
                await using var stream = await file.OpenWriteAsync();
                await using var writer = new StreamWriter(stream);
                await writer.WriteAsync(game.ToPgn());
            });
        }
    }

    private async void OnSettings(object? sender, RoutedEventArgs e) =>
        await new SettingsWindow(Main).ShowDialog(this);

    private async void OnHelp(object? sender, RoutedEventArgs e) => await new HelpWindow().ShowDialog(this);
}
