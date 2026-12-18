using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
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

            // Question files, .rrl files and subject folders given on the command line (or by "Open with…") are opened right away.
            var args = desktop.Args ?? [];
            _ = main.Home.OpenAsync(args.Where(File.Exists).Select(PackSource.FromPath).ToList());
            if (args.FirstOrDefault(Directory.Exists) is { } folder)
                _ = main.Home.ImportFolderAsync(folder);
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime activity)
        {
            activity.MainViewFactory = () => new MainView { DataContext = Started(new MainViewModel()) };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            singleView.MainView = new MainView { DataContext = Started(new MainViewModel()) };
        }

        // "Open with…" on Android and macOS.
        if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
            activatable.Activated += (_, e) =>
            {
                if (e is not FileActivatedEventArgs { Files: { } items })
                    return;
                var sources = items.OfType<IStorageFile>().Select(PackSource.FromStorageFile).ToList();
                if (_main is { } main)
                    _ = main.Home.OpenAsync(sources);
                else
                    _openAtStart = sources; // the app was started by opening the file and has no page yet
            };

        base.OnFrameworkInitializationCompleted();
    }

    private MainViewModel? _main;
    private IReadOnlyList<PackSource> _openAtStart = [];

    private MainViewModel Started(MainViewModel main)
    {
        _main = main;
        _ = main.StartAsync();
        _ = main.Home.OpenAsync(_openAtStart);
        _openAtStart = [];
        return main;
    }
}
