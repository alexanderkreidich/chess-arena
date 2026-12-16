using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Chess.Protocol;

namespace Chess.Desktop;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = ClientSettings.Load<DesktopSettings>(DesktopSettings.FileName);
            ApplyTheme(settings.Theme);

            var main = new MainViewModel(settings);
            desktop.MainWindow = new MainWindow { DataContext = main };
            desktop.MainWindow.Opened += async (_, _) => await main.AttemptAsync(() => main.StartAsync(desktop.Args ?? []));
        }

        base.OnFrameworkInitializationCompleted();
    }

    public void ApplyTheme(AppTheme theme) => RequestedThemeVariant = theme switch
    {
        AppTheme.Light => ThemeVariant.Light,
        AppTheme.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };
}
