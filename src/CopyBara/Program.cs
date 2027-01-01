using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace CopyBara;

public class App : Application
{
    public override void Initialize() { RequestedThemeVariant = ThemeVariant.Light; Styles.Add(new FluentTheme()); }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new Widget(new Storage(Program.Folder(desktop.Args ?? [])), TimeProvider.System);
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    /// <summary>--folder somewhere: a pile of its own, for trying things out.</summary>
    public static string Folder(string[] args) => Array.IndexOf(args, "--folder") is var i and >= 0 && i + 1 < args.Length
        ? Path.GetFullPath(args[i + 1]) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CopyBara");

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["send", ..]) return Send.Run(args, Folder(args), OneWindow.IsOpen(Folder(args)));
        // One pile, one window: two would each miss what the other did.
        using var one = OneWindow.Open(Folder(args));
        if (one is not null) AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
        return 0;
    }
}
