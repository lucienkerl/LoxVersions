using System.Drawing.Drawing2D;

namespace LoxVersions;

/// <summary>Symbol im Infobereich der Taskleiste; Linksklick öffnet das Popup.</summary>
sealed class TrayApp : ApplicationContext
{
    readonly Store store;
    readonly NotifyIcon tray;
    readonly PopupForm popup;
    readonly Icon idleIcon;
    readonly Icon busyIcon;
    readonly System.Windows.Forms.Timer checkTimer;
    readonly System.Windows.Forms.Timer runningTimer;
    readonly RegisteredWaitHandle showWait;

    public TrayApp(EventWaitHandle showEvent)
    {
        store = new Store();
        popup = new PopupForm(store);
        _ = popup.Handle; // Fenster-Handle für BeginInvoke anlegen

        idleIcon = LoadIcon("TrayIdle.ico");
        busyIcon = LoadIcon("TrayBusy.ico");

        var menu = new ContextMenuStrip();
        menu.Items.Add("Öffnen", null, (_, _) => popup.ShowNearTray());
        menu.Items.Add("Jetzt prüfen", null, async (_, _) => await store.CheckAsync());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => ExitThread());

        tray = new NotifyIcon
        {
            Icon = idleIcon,
            Text = "LoxVersions – Loxone Config Versionen",
            ContextMenuStrip = menu,
            Visible = true,
        };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) popup.Toggle();
        };

        store.Notify += (title, body) => tray.ShowBalloonTip(6000, title, body, ToolTipIcon.Info);
        store.Changed += () => tray.Icon = store.HasActiveDownloads ? busyIcon : idleIcon;
        popup.QuitRequested += ExitThread;
        store.ExitRequested += () => popup.BeginInvoke(new Action(ExitThread));

        checkTimer = new System.Windows.Forms.Timer { Interval = (int)Store.CheckInterval.TotalMilliseconds };
        checkTimer.Tick += async (_, _) => await store.CheckAsync();
        checkTimer.Start();

        runningTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        runningTimer.Tick += (_, _) => store.UpdateRunning();
        runningTimer.Start();

        showWait = ThreadPool.RegisterWaitForSingleObject(showEvent,
            (_, _) => popup.BeginInvoke(new Action(popup.ShowNearTray)), null, Timeout.Infinite, false);

        _ = store.CheckAsync();
    }

    protected override void ExitThreadCore()
    {
        tray.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            showWait.Unregister(null);
            checkTimer.Dispose();
            runningTimer.Dispose();
            tray.Dispose();
            popup.Dispose();
            idleIcon.Dispose();
            busyIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>Tray-Icon aus den eingebetteten Ressourcen, in der Größe passend zur Bildschirmskalierung.</summary>
    static Icon LoadIcon(string name)
    {
        using var stream = typeof(TrayApp).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Ressource {name} fehlt");
        return new Icon(stream, SystemInformation.SmallIconSize);
    }

    internal static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
