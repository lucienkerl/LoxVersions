namespace LoxVersions;

static class Program
{
    const string MutexName = @"Local\LoxVersions.SingleInstance";
    const string ShowEventName = @"Local\LoxVersions.Show";

    [STAThread]
    static void Main(string[] args)
    {
        // Screenshot-Modus für README und Projektseite (siehe Demo.cs)
        var render = Array.IndexOf(args, "--render-screenshots");
        if (render >= 0 && render + 1 < args.Length)
        {
            ApplicationConfiguration.Initialize();
            ScreenshotRenderer.Run(args[render + 1]);
            return;
        }

        // Nach Update/Installation: warten, bis die vorige Instanz beendet ist (sie hält noch den Mutex).
        var after = Array.IndexOf(args, "--after");
        if (after >= 0 && after + 1 < args.Length && int.TryParse(args[after + 1], out var pid))
        {
            try { using var previous = System.Diagnostics.Process.GetProcessById(pid); previous.WaitForExit(15000); }
            catch (ArgumentException) { /* schon beendet */ }
        }

        // Zweiter Start: laufende Instanz öffnet ihr Popup, dann beenden.
        using var mutex = new Mutex(true, MutexName, out var isFirst);
        if (!isFirst)
        {
            try
            {
                using var show = EventWaitHandle.OpenExisting(ShowEventName);
                show.Set();
            }
            catch { /* läuft noch an */ }
            return;
        }

        SelfUpdater.CleanupAfterUpdate();
        SelfUpdater.EnsureShortcut();
        ApplicationConfiguration.Initialize();
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        using var app = new TrayApp(showEvent);
        Application.Run(app);
    }
}
