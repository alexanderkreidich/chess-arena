using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Chess.Desktop;

/// <summary>Настройки применяются и сохраняются сразу.</summary>
public sealed partial class SettingsWindow : Window
{
    /// <summary>Для загрузчика XAML.</summary>
    public SettingsWindow() => InitializeComponent();

    public SettingsWindow(MainViewModel main) : this()
    {
        var settings = main.Settings;
        ThemeBox.SelectedIndex = (int)settings.Theme;
        PaletteBox.ItemsSource = BoardPalette.All;
        PaletteBox.SelectedItem = main.Palette;
        LegalMovesBox.IsChecked = settings.ShowLegalMoves;

        void Apply()
        {
            settings.Theme = (AppTheme)ThemeBox.SelectedIndex;
            settings.Palette = ((BoardPalette)PaletteBox.SelectedItem!).Name;
            settings.ShowLegalMoves = LegalMovesBox.IsChecked == true;
            (Application.Current as App)?.ApplyTheme(settings.Theme);
            main.ApplySettings();
        }

        ThemeBox.SelectionChanged += (_, _) => Apply();
        PaletteBox.SelectionChanged += (_, _) => Apply();
        LegalMovesBox.IsCheckedChanged += (_, _) => Apply();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
