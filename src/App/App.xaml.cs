using System.Windows;
using System.Windows.Threading;
using PPlusTracklistEditor.App.Services;
using PPlusTracklistEditor.App.ViewModels;
using PPlusTracklistEditor.App.Views;
using PPlusTracklistEditor.Core.Diagnostics;
using PPlusTracklistEditor.Core.Library;

namespace PPlusTracklistEditor.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        // Crashes outside the UI thread: the app can't keep going, but the details still get saved.
        AppDomain.CurrentDomain.UnhandledException += (_, args) => { if (args.ExceptionObject is Exception ex) ReportUnexpected(ex, "background work (the app had to close)"); };
        TaskScheduler.UnobservedTaskException += (_, args) => { LogUnexpected(args.Exception, "background work"); args.SetObserved(); };
        // Lagoon colors, light or dark. Follows Windows until there is a setting; PPLUS_THEME=light|dark forces one (for testing).
        ThemeService.Initialize(Environment.GetEnvironmentVariable("PPLUS_THEME")?.ToLowerInvariant() switch
        {
            "dark" => ThemeChoice.Dark,
            "light" => ThemeChoice.Light,
            _ => ThemeChoice.FollowWindows,
        });
        NewSongFiles.CleanUpOld();

        string root = AppLibrary.DefaultRoot(out bool usedFallback);
        _logFolder = Path.GetDirectoryName(root);   // next to the Library folder
        if (!AppLibrary.Exists(root))
        {
            var setup = new SetupWindow(root, usedFallback);
            if (setup.ShowDialog() != true) { Shutdown(); return; }
        }

        AppLibrary library;
        try { library = AppLibrary.Open(root); }
        catch (Exception ex)
        {
            Dialogs.Error(null, $"Your song library at \"{root}\" couldn't be opened.\n\n{ex.Message}");
            Shutdown();
            return;
        }

        // The light/dark choice saved in Settings (PPLUS_THEME, if set, still wins for testing).
        if (Environment.GetEnvironmentVariable("PPLUS_THEME") is null)
            ThemeService.Apply(SettingsViewModel.ParseTheme(library.Info.Theme));

        var main = new MainWindow(new MainViewModel(library, usedFallback));
        MainWindow = main;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        main.Show();
    }

    // ---- unexpected errors ----

    /// <summary>Where "P+ Jukebox errors.txt" goes: next to the Library folder (LocalAppData until that's known).</summary>
    private static string? _logFolder;
    private static string LogFolder => _logFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PPlusTracklistEditor");

    private static string AppVersion =>
        typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";

    private const string IssuesUrl = "github.com/JaysonRice/p-plus-jukebox/issues";

    private static string? LogUnexpected(Exception ex, string? context = null) => ErrorLog.Write(LogFolder, ex, AppVersion, context);

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Problems the user can act on come as MusicLibraryException / AudioImportException with a plain message: no log.
        if (e.Exception is MusicLibraryException or Core.Audio.AudioImportException) Dialogs.Error(Current?.MainWindow, e.Exception.Message);
        else ReportUnexpected(e.Exception);
        e.Handled = true;
    }

    /// <summary>Saves the details to the error file, then tells the user where it is and offers to show it.</summary>
    private static void ReportUnexpected(Exception ex, string? context = null)
    {
        string? log = LogUnexpected(ex, context);
        string message = $"Something went wrong:\n\n{ex.Message}\n\nYour saved work is safe."
            + (log is null
                ? $" If this keeps happening, please report it at {IssuesUrl} with this message."
                : $" The details were saved in:\n{log}\n\nIf this keeps happening, please report it at {IssuesUrl} and attach that file. Show the file now?");
        try
        {
            Window? owner = Current?.Dispatcher.CheckAccess() == true ? Current.MainWindow : null;
            if (log is null) Dialogs.Error(owner, message);
            else if (Dialogs.AskYesNo(owner, message)) Dialogs.ShowInExplorer(log);
        }
        catch (InvalidOperationException) { }   // no way to show a window right now; the file is still there
    }
}
