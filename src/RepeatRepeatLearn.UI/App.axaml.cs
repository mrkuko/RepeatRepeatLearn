using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using RepeatRepeatLearn.UI.Services;
using RepeatRepeatLearn.UI.ViewModels;
using RepeatRepeatLearn.UI.Views;

namespace RepeatRepeatLearn.UI;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var main = Started(new MainViewModel());
            desktop.MainWindow = new MainWindow { DataContext = main };

            // Question files given on the command line (or by "Open with…") are loaded right away.
            var files = (desktop.Args ?? []).Where(File.Exists).Select(PackSource.FromPath).ToList();
            if (files.Count > 0)
                _ = main.Home.LoadAsync(files);
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime activity)
        {
            activity.MainViewFactory = () => new MainView { DataContext = Started(new MainViewModel()) };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            singleView.MainView = new MainView { DataContext = Started(new MainViewModel()) };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static MainViewModel Started(MainViewModel main)
    {
        _ = main.StartAsync();
        return main;
    }
}
