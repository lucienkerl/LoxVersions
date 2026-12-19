namespace LoxVersions;

static class Program
{
    const string MutexName = @"Local\LoxVersions.SingleInstance";
    const string ShowEventName = @"Local\LoxVersions.Show";

    [STAThread]
    static void Main()
    {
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

        ApplicationConfiguration.Initialize();
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        using var app = new TrayApp(showEvent);
        Application.Run(app);
    }
}
