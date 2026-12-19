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

        idleIcon = DrawIcon(busy: false);
        busyIcon = DrawIcon(busy: true);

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

    /// <summary>Drei versetzte Karten (Versionen-Stapel); während Downloads mit grünem Punkt.</summary>
    static Icon DrawIcon(bool busy)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            Color[] colors = [Color.FromArgb(90, 140, 230), Color.FromArgb(60, 110, 210), Color.FromArgb(30, 80, 180)];
            for (var i = 0; i < 3; i++)
            {
                var rect = new Rectangle(4 + i * 5, 2 + i * 6, 18, 14);
                using var path = Rounded(rect, 3);
                using var fill = new SolidBrush(colors[i]);
                using var pen = new Pen(Color.White, 1.5f);
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
            if (busy)
            {
                using var dot = new SolidBrush(Color.FromArgb(40, 180, 90));
                g.FillEllipse(dot, 19, 19, 12, 12);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());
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
