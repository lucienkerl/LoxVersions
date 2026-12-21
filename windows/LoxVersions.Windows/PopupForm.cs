using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LoxVersions;

/// <summary>Das Popup über dem Infobereich – entspricht dem Menü der Mac-Version.</summary>
sealed class PopupForm : Form
{
    readonly Store store;
    readonly float scale;
    readonly ToolTip tips = new();

    readonly Label checkedLabel;
    readonly Button refreshButton;
    readonly Label[] chipVersions = new Label[3];
    readonly Panel updatePanel;
    readonly Label updateLabel;
    readonly Button updateInstall;
    readonly LinkLabel updateNotes;
    readonly Panel installPanel;
    readonly Panel errorPanel;
    readonly Label errorLabel;
    readonly FlowLayoutPanel list;
    readonly Label emptyLabel;
    readonly CheckBox autoDownload;
    readonly CheckBox deleteZip;
    readonly CheckBox launchAtLogin;
    readonly List<VersionRow> rows = new();
    readonly List<Label> sectionLabels = new();
    int pinnedCount = -1;
    bool updating;
    bool dialogOpen;

    public event Action? QuitRequested;

    int S(int px) => (int)Math.Round(px * scale);
    int ContentWidth => S(420);

    public PopupForm(Store store)
    {
        this.store = store;
        scale = DeviceDpi / 96f;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = SystemColors.Window;
        Font = new Font("Segoe UI", 9f);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(1);

        var root = new TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        Controls.Add(root);

        // ---- Kopf ----
        var header = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Width = ContentWidth, Padding = new Padding(S(12), S(10), S(8), S(6)), Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(new Label { Text = "Loxone Config für Windows", Font = new Font("Segoe UI Semibold", 11f), AutoSize = true, Margin = new Padding(0, S(4), 0, 0) }, 0, 0);
        refreshButton = new Button { Text = "↻", Width = S(30), Height = S(28), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI Symbol", 11f), Margin = Padding.Empty };
        refreshButton.FlatAppearance.BorderSize = 0;
        refreshButton.Click += async (_, _) => await store.CheckAsync();
        tips.SetToolTip(refreshButton, "Jetzt auf neue Versionen prüfen");
        header.Controls.Add(refreshButton, 1, 0);

        var publishedLabel = new Label { Text = "Aktuell von Loxone veröffentlicht", AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, S(6), 0, 0) };
        header.Controls.Add(publishedLabel, 0, 1);
        header.SetColumnSpan(publishedLabel, 2);
        var chips = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(4), 0, 0) };
        foreach (var level in new[] { Level.Release, Level.Beta, Level.Test })
        {
            chips.Controls.Add(Badge.Create(level, scale, new Padding(0, 0, S(4), 0)));
            var label = new Label { AutoSize = true, Font = new Font("Consolas", 9f), Margin = new Padding(0, S(2), S(16), 0) };
            chipVersions[(int)level] = label;
            chips.Controls.Add(label);
        }
        header.Controls.Add(chips, 0, 2);
        header.SetColumnSpan(chips, 2);
        checkedLabel = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, S(6), 0, 0) };
        header.Controls.Add(checkedLabel, 0, 3);
        header.SetColumnSpan(checkedLabel, 2);
        root.Controls.Add(header);

        // ---- Hinweis auf neue LoxVersions-Version ----
        updatePanel = new Panel { Width = ContentWidth, Height = S(40), BackColor = Color.FromArgb(232, 240, 254), Margin = Padding.Empty, Visible = false };
        updateLabel = new Label { Location = new Point(S(12), S(12)), AutoSize = true, Font = new Font("Segoe UI Semibold", 9f), ForeColor = Color.FromArgb(25, 80, 170) };
        updateInstall = new Button { Text = "Installieren", AutoSize = true, MinimumSize = new Size(S(84), S(26)) };
        updateInstall.Location = new Point(ContentWidth - S(96), S(7));
        updateInstall.Click += async (_, _) => await store.InstallAppUpdateAsync();
        updateNotes = new LinkLabel { Text = "Was ist neu", AutoSize = true, Location = new Point(ContentWidth - S(180), S(12)) };
        updateNotes.LinkClicked += (_, _) => store.OpenAppUpdate(releasePage: true);
        updatePanel.Controls.AddRange([updateInstall, updateNotes, updateLabel]);
        root.Controls.Add(updatePanel);

        // ---- Angebot: fest installieren (Startmenü, Autostart, Updates) ----
        installPanel = new Panel { Width = ContentWidth, Height = S(56), BackColor = Color.FromArgb(234, 248, 234), Margin = Padding.Empty, Visible = false };
        var installText = new Label
        {
            Text = "LoxVersions fest installieren?\nMit Startmenü-Eintrag und Updates per Klick.",
            Location = new Point(S(12), S(8)), AutoSize = true, ForeColor = Color.FromArgb(30, 90, 30),
        };
        var installButton = new Button { Text = "Installieren", AutoSize = true, MinimumSize = new Size(S(84), S(26)) };
        installButton.Location = new Point(ContentWidth - S(96), S(8));
        installButton.Click += (_, _) => store.InstallSelf();
        var installLater = new LinkLabel { Text = "Nicht mehr fragen", AutoSize = true, Font = new Font("Segoe UI", 8f) };
        installLater.Location = new Point(ContentWidth - S(110), S(38));
        installLater.LinkClicked += (_, _) => store.DismissInstallHint();
        tips.SetToolTip(installButton, $"Kopiert die App nach {SelfUpdater.InstallDir}");
        installPanel.Controls.AddRange([installButton, installLater, installText]);
        root.Controls.Add(installPanel);

        // ---- Fehlerleiste ----
        errorPanel = new Panel { Width = ContentWidth, Height = S(40), BackColor = Color.FromArgb(255, 248, 225), Margin = Padding.Empty, Visible = false };
        errorLabel = new Label { Location = new Point(S(12), S(4)), Size = new Size(ContentWidth - S(48), S(32)), ForeColor = Color.FromArgb(120, 80, 0) };
        var closeError = new Button { Text = "✕", Location = new Point(ContentWidth - S(32), S(6)), Size = new Size(S(24), S(24)), FlatStyle = FlatStyle.Flat };
        closeError.FlatAppearance.BorderSize = 0;
        closeError.Click += (_, _) => { store.LastError = null; RefreshView(); };
        errorPanel.Controls.Add(errorLabel);
        errorPanel.Controls.Add(closeError);
        root.Controls.Add(errorPanel);

        root.Controls.Add(Separator());

        // ---- Liste ----
        list = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Width = ContentWidth,
            Margin = Padding.Empty,
        };
        emptyLabel = new Label
        {
            Text = "Keine Versionen. Prüfe den Feed oder importiere ein Setup.",
            AutoSize = false, Size = new Size(ContentWidth - S(24), S(40)),
            ForeColor = SystemColors.GrayText, Margin = new Padding(S(12), S(8), 0, 0),
        };
        root.Controls.Add(list);
        root.Controls.Add(Separator());

        // ---- Fuß ----
        var footer = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Width = ContentWidth, Padding = new Padding(S(10), S(6), S(10), S(10)), Margin = Padding.Empty, WrapContents = false };
        autoDownload = new CheckBox { Text = "Neue Versionen automatisch laden", AutoSize = true };
        autoDownload.CheckedChanged += (_, _) => { if (!updating) store.AutoDownload = autoDownload.Checked; };
        deleteZip = new CheckBox { Text = "ZIP nach Installation löschen", AutoSize = true };
        deleteZip.CheckedChanged += (_, _) => { if (!updating) store.DeleteZipAfterInstall = deleteZip.Checked; };
        launchAtLogin = new CheckBox { Text = "Bei Anmeldung starten", AutoSize = true };
        launchAtLogin.CheckedChanged += (_, _) => { if (!updating) store.LaunchAtLogin = launchAtLogin.Checked; };
        footer.Controls.AddRange([autoDownload, deleteZip, launchAtLogin]);

        var buttons = new TableLayoutPanel { ColumnCount = 5, AutoSize = true, Width = ContentWidth - S(20), Margin = new Padding(0, S(6), 0, 0) };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var import = new Button { Text = "Setup importieren …", AutoSize = true };
        import.Click += async (_, _) => await ImportAsync();
        var folder = new Button { Text = "Ordner", AutoSize = true };
        folder.Click += (_, _) => store.OpenFolder();
        var cleanup = new Button { Text = "Aufräumen ▾", AutoSize = true };
        var cleanupMenu = new ContextMenuStrip();
        cleanupMenu.Items.Add("Alte Test-Versionen …", null, async (_, _) => await CleanupAsync([Level.Test]));
        cleanupMenu.Items.Add("Alte Beta-Versionen …", null, async (_, _) => await CleanupAsync([Level.Beta]));
        cleanupMenu.Items.Add("Alte Test- und Beta-Versionen …", null, async (_, _) => await CleanupAsync([Level.Test, Level.Beta]));
        cleanupMenu.Items.Add(new ToolStripSeparator());
        cleanupMenu.Items.Add("Unbekannte Versionen …", null, async (_, _) => await CleanupUnknownAsync());
        cleanup.Click += (_, _) => cleanupMenu.Show(cleanup, new Point(0, cleanup.Height));
        tips.SetToolTip(cleanup, "Ältere Test-/Beta-Versionen entfernen – die neueste je Kanal bleibt");
        var quit = new Button { Text = "Beenden", AutoSize = true };
        quit.Click += (_, _) => QuitRequested?.Invoke();
        buttons.Controls.Add(import, 0, 0);
        buttons.Controls.Add(folder, 1, 0);
        buttons.Controls.Add(cleanup, 2, 0);
        buttons.Controls.Add(quit, 4, 0);
        var appVersion = new LinkLabel
        {
            Text = "v" + AppUpdater.CurrentVersion, AutoSize = true, Anchor = AnchorStyles.Right,
            LinkColor = SystemColors.GrayText, ActiveLinkColor = SystemColors.GrayText,
            LinkBehavior = LinkBehavior.HoverUnderline, Font = new Font("Segoe UI", 8f), Margin = new Padding(0, 0, S(6), 0),
        };
        appVersion.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo("https://github.com/lucienkerl/LoxVersions") { UseShellExecute = true });
        tips.SetToolTip(appVersion, $"LoxVersions {AppUpdater.CurrentVersion} – öffnet die Projektseite");
        buttons.Controls.Add(appVersion, 3, 0);
        footer.Controls.Add(buttons);
        root.Controls.Add(footer);

        store.Changed += () =>
        {
            if (InvokeRequired) BeginInvoke(new Action(RefreshView));
            else RefreshView();
        };
        RefreshView();
    }

    Control Separator() => new Panel { Height = 1, Width = ContentWidth, BackColor = Color.FromArgb(225, 225, 225), Margin = Padding.Empty };

    // ---------- Anzeigen und Verstecken ----------

    public void Toggle()
    {
        if (Visible) Hide();
        else ShowNearTray();
    }

    /// <summary>Screenshot-Modus: Popup außerhalb des Bildschirms aufbauen und als PNG speichern.</summary>
    public void RenderTo(string path)
    {
        Location = new Point(-10000, -10000);
        RefreshView();
        Show();
        Application.DoEvents();
        RefreshView();
        Application.DoEvents();
        using var bitmap = new Bitmap(Width, Height);
        DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        Hide();
    }

    public void ShowNearTray()
    {
        store.RescanLocal();
        RefreshView();
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Right - Width - S(12), area.Bottom - Height - S(12));
        Show();
        Activate();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!dialogOpen) Hide();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var round = 2; // DWMWCP_ROUND (Windows 11)
        _ = DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Color.FromArgb(200, 200, 200));
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    // ---------- Aktualisieren ----------

    void RefreshView()
    {
        if (IsDisposed) return;
        updating = true;
        SuspendLayout();

        foreach (var level in new[] { Level.Release, Level.Beta, Level.Test })
        {
            var version = store.Published(level);
            chipVersions[(int)level].Text = version ?? "keine";
            chipVersions[(int)level].ForeColor = version == null ? SystemColors.GrayText : SystemColors.ControlText;
        }
        checkedLabel.Text = store.LastCheck is { } date ? "Geprüft " + Relative(date) : "Noch nicht geprüft";
        refreshButton.Enabled = !store.IsChecking;
        refreshButton.Text = store.IsChecking ? "…" : "↻";

        updatePanel.Visible = store.AppUpdate != null;
        updateLabel.Text = store.AppUpdate is not { } update ? ""
            : store.AppUpdateProgress switch
            {
                null => $"LoxVersions {update.Version} ist verfügbar",
                > 1 => $"LoxVersions {update.Version} wird gestartet …",
                var p => $"LoxVersions {update.Version} wird geladen … {p:P0}",
            };
        updateInstall.Enabled = store.AppUpdateProgress == null;
        updateNotes.Visible = store.AppUpdateProgress == null;
        installPanel.Visible = store.ShowInstallHint;
        tips.SetToolTip(updateLabel, $"Installiert: {AppUpdater.CurrentVersion}");
        errorPanel.Visible = store.LastError != null;
        errorLabel.Text = store.LastError ?? "";

        // Oben je Kanal die aktuelle Version, darunter der Rest – neueste zuerst.
        var pinned = store.PinnedVersions;
        var pinnedIds = pinned.Select(v => v.Version).ToHashSet();
        var versions = pinned.Concat(store.VisibleVersions.Where(v => !pinnedIds.Contains(v.Version))).ToList();
        if (pinned.Count != pinnedCount || !rows.Select(r => r.VersionId).SequenceEqual(versions.Select(v => v.Version)))
        {
            pinnedCount = pinned.Count;
            list.Controls.Clear();
            foreach (var row in rows) row.Dispose();
            rows.Clear();
            foreach (var label in sectionLabels) label.Dispose();
            sectionLabels.Clear();
            var showSections = pinned.Count > 0 && versions.Count > pinned.Count;
            for (var i = 0; i < versions.Count; i++)
            {
                if (showSections && i == 0) list.Controls.Add(SectionLabel("Aktuell je Kanal"));
                if (showSections && i == pinned.Count) list.Controls.Add(SectionLabel("Weitere Versionen"));
                var row = new VersionRow(store, versions[i].Version, scale, ContentWidth - SystemInformation.VerticalScrollBarWidth, this);
                rows.Add(row);
                list.Controls.Add(row);
            }
            if (rows.Count == 0) list.Controls.Add(emptyLabel);
        }
        foreach (var (row, v) in rows.Zip(versions)) row.UpdateFrom(v);

        var rowsHeight = rows.Count == 0 ? emptyLabel.Height + S(16)
            : rows.Sum(r => r.Height + r.Margin.Vertical) + sectionLabels.Sum(l => l.Height + l.Margin.Vertical);
        list.Height = Math.Min(rowsHeight, S(440));

        autoDownload.Checked = store.AutoDownload;
        deleteZip.Checked = store.DeleteZipAfterInstall;
        launchAtLogin.Checked = store.LaunchAtLogin;

        ResumeLayout(true);
        updating = false;
        if (Visible && Left > -10000)
        {
            var area = Screen.FromControl(this).WorkingArea;
            Top = Math.Max(area.Top, area.Bottom - Height - S(12));
        }
        Invalidate();
    }

    Label SectionLabel(string text)
    {
        var label = new Label
        {
            Text = text, AutoSize = false,
            Size = new Size(ContentWidth - SystemInformation.VerticalScrollBarWidth - S(12), S(20)),
            Margin = new Padding(S(12), S(6), 0, 0),
            ForeColor = SystemColors.GrayText,
            Font = new Font("Segoe UI Semibold", 8.25f),
            TextAlign = ContentAlignment.BottomLeft,
        };
        sectionLabels.Add(label);
        return label;
    }

    static string Relative(DateTimeOffset date)
    {
        var span = DateTimeOffset.Now - date;
        if (span.TotalSeconds < 60) return "gerade eben";
        if (span.TotalMinutes < 60) return $"vor {(int)span.TotalMinutes} Min.";
        if (span.TotalHours < 24) return $"vor {(int)span.TotalHours} Std.";
        return $"am {date.LocalDateTime:dd.MM.yyyy HH:mm}";
    }

    // ---------- Dialoge ----------

    internal T WithDialog<T>(Func<T> show)
    {
        dialogOpen = true;
        try { return show(); }
        finally { dialogOpen = false; Activate(); }
    }

    async Task ImportAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Loxone-Config-Setup importieren",
            Filter = "Loxone-Config-Setup (*.zip;*.exe)|*.zip;*.exe",
            Multiselect = true,
        };
        if (WithDialog(() => dialog.ShowDialog(this)) != DialogResult.OK) return;
        foreach (var file in dialog.FileNames) await store.ImportAsync(file);
    }

    internal void OpenProject(ConfigVersion v)
    {
        using var dialog = new OpenFileDialog
        {
            Title = $"Projekt mit Loxone Config {v.Version} öffnen",
            Filter = "Loxone-Projekt (*.Loxone)|*.Loxone|Alle Dateien (*.*)|*.*",
        };
        if (WithDialog(() => dialog.ShowDialog(this)) == DialogResult.OK) store.Launch(v, dialog.FileName);
    }

    async Task CleanupAsync(Level[] levels)
    {
        var names = string.Join(" und ", levels.Select(l => l.ToString()));
        var items = store.CleanupCandidates(levels);
        if (items.Count == 0)
        {
            WithDialog(() => MessageBox.Show(this,
                $"Es gibt keine älteren {names}-Versionen, die LoxVersions entfernen kann.\n\nDie jeweils neueste, veröffentlichte und laufende Versionen bleiben immer erhalten.",
                "Nichts aufzuräumen", MessageBoxButtons.OK, MessageBoxIcon.Information));
            return;
        }
        var size = items.Sum(Store.DiskSize) / 1024.0 / 1024.0;
        var list = string.Join("\n", items.Select(v => $"• {v.Version} ({v.HighestLevel})"));
        var answer = WithDialog(() => MessageBox.Show(this,
            $"{items.Count} alte {names}-Version(en) deinstallieren?\n\n{list}\n\nFrei werden etwa {(size >= 1024 ? $"{size / 1024:0.0} GB" : $"{size:0} MB")}. Windows fragt einmal nach Administratorrechten.",
            "Aufräumen", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2));
        if (answer == DialogResult.Yes) await store.CleanupAsync(items);
    }

    async Task CleanupUnknownAsync()
    {
        var items = store.UnknownCandidates();
        if (items.Count == 0)
        {
            WithDialog(() => MessageBox.Show(this, "Es gibt keine unbekannten Versionen, die gerade nicht laufen.",
                "Nichts aufzuräumen", MessageBoxButtons.OK, MessageBoxIcon.Information));
            return;
        }
        var size = items.Sum(Store.DiskSize) / 1024.0 / 1024.0;
        var list = string.Join("\n", items.Select(v => $"• {v.Version}  ({Path.GetFileName(v.InstalledPath)})"));
        var answer = WithDialog(() => MessageBox.Show(this,
            $"{items.Count} unbekannte Version(en) entfernen?\n\n{list}\n\n" +
            "Diese Versionen waren nie in Loxones Update-Feed. Auch nicht von LoxVersions installierte Ordner werden gelöscht " +
            "(Projekte und Einstellungen unter ProgramData/AppData bleiben erhalten). " +
            $"Frei werden etwa {(size >= 1024 ? $"{size / 1024:0.0} GB" : $"{size:0} MB")}. Windows fragt einmal nach Administratorrechten.",
            "Aufräumen", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2));
        if (answer == DialogResult.Yes) await store.CleanupAsync(items);
    }

    internal async Task ConfirmUninstallAsync(ConfigVersion v)
    {
        var answer = WithDialog(() => MessageBox.Show(this,
            $"Loxone Config {v.Version} deinstallieren?\n\nDie Programmdateien in\n{v.InstalledPath}\nwerden entfernt.",
            "LoxVersions", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2));
        if (answer == DialogResult.Yes) await store.UninstallAsync(v);
    }
}

/// <summary>Eine Zeile pro Version.</summary>
sealed class VersionRow : UserControl
{
    readonly Store store;
    readonly PopupForm popup;
    readonly float scale;
    readonly Label version;
    readonly Label badge;
    readonly Label promoted;
    readonly Label running;
    readonly Label subtitle;
    readonly Control[] actionControls;
    readonly Button primary;
    readonly Button more;
    readonly Button cancel;
    readonly ProgressBar progress;
    readonly Label statusText;
    readonly ContextMenuStrip menu = new();
    readonly ToolStripItem uninstallItem;
    readonly ToolTip tips = new();
    ConfigVersion? current;

    public string VersionId { get; }

    int S(int px) => (int)Math.Round(px * scale);

    public VersionRow(Store store, string versionId, float scale, int width, PopupForm popup)
    {
        this.store = store;
        this.popup = popup;
        this.scale = scale;
        VersionId = versionId;
        Width = width;
        Height = S(54);
        Margin = Padding.Empty;

        version = new Label { AutoSize = true, Font = new Font("Consolas", 10.5f, FontStyle.Bold), Location = new Point(S(12), S(8)) };
        badge = Badge.Create(null, scale, Padding.Empty);
        promoted = new Label { AutoSize = true, ForeColor = Color.FromArgb(200, 100, 0), Font = new Font("Segoe UI Semibold", 8f) };
        running = new Label { AutoSize = true, Text = "●", ForeColor = Color.FromArgb(40, 170, 80), Font = new Font("Segoe UI", 9f) };
        tips.SetToolTip(running, "Läuft");
        subtitle = new Label { AutoSize = false, ForeColor = SystemColors.GrayText, Location = new Point(S(12), S(31)), Size = new Size(width - S(150), S(18)), AutoEllipsis = true };

        primary = new Button { AutoSize = true, MinimumSize = new Size(S(70), S(26)) };
        primary.Click += (_, _) => OnPrimary();
        more = new Button { Text = "⋯", Size = new Size(S(30), S(26)) };
        more.Click += (_, _) => { if (current != null) menu.Show(more, new Point(0, more.Height)); };
        cancel = new Button { Text = "✕", Size = new Size(S(26), S(26)) };
        cancel.Click += (_, _) => store.CancelDownload(VersionId);
        tips.SetToolTip(cancel, "Download abbrechen");
        progress = new ProgressBar { Size = new Size(S(80), S(14)), Maximum = 100 };
        statusText = new Label { AutoSize = true, ForeColor = SystemColors.GrayText };

        actionControls = [primary, more, cancel, progress, statusText];
        foreach (var c in actionControls) c.Visible = false;
        Controls.AddRange(actionControls);
        Controls.AddRange([version, badge, promoted, running, subtitle]);

        // Klick auf die Zeile = Hauptaktion (Starten / Zeigen / Laden), mit Hover-Hervorhebung
        foreach (var c in new Control[] { this, version, promoted, running, subtitle })
        {
            c.Click += (_, _) => { if (primary.Visible && primary.Enabled) OnPrimary(); };
            c.MouseEnter += (_, _) => BackColor = Color.FromArgb(243, 243, 243);
            c.MouseLeave += (_, _) => { if (!ClientRectangle.Contains(PointToClient(MousePosition))) BackColor = SystemColors.Window; };
        }

        menu.Items.Add("Projekt öffnen …", null, (_, _) => { if (current != null) popup.OpenProject(current); });
        menu.Items.Add("Im Explorer zeigen", null, (_, _) => { if (current != null) store.Reveal(current); });
        menu.Items.Add(new ToolStripSeparator());
        uninstallItem = menu.Items.Add("Deinstallieren …", null, async (_, _) => { if (current != null) await popup.ConfirmUninstallAsync(current); });
    }

    void OnPrimary()
    {
        if (current == null) return;
        if (current.IsInstalled) store.Launch(current);
        else store.Download(current.Version);
    }

    public void UpdateFrom(ConfigVersion v)
    {
        current = v;
        version.Text = v.Version;
        Badge.Apply(badge, v.HighestLevel);

        var x = version.Right + S(6);
        badge.Location = new Point(x, S(10));
        x = badge.Right + S(6);

        promoted.Visible = v.PromotedFrom != null;
        if (v.PromotedFrom is { } from)
        {
            promoted.Text = $"↑ aus {from.Title()}";
            promoted.Location = new Point(x, S(11));
            tips.SetToolTip(promoted, string.Join("\n", v.History.Select(e => $"{e.Level.Title()} seit {e.Date.LocalDateTime:dd.MM.yyyy HH:mm}")));
            x = promoted.Right + S(6);
        }
        running.Visible = store.IsRunning(v);
        running.Location = new Point(x, S(8));

        subtitle.Text = Subtitle(v);
        tips.SetToolTip(subtitle, v.InstalledPath is { } path ? $"{subtitle.Text}\n{path}" : subtitle.Text);

        // Aktionen von rechts nach links
        Control[] shown = [];
        if (store.Downloads.TryGetValue(v.Version, out var fraction))
        {
            // Wert kurz überschreiten und zurücksetzen: so springt die Leiste ohne die träge Windows-Animation
            var percent = Math.Clamp((int)(fraction * 100), 0, 100);
            if (percent < 100) progress.Value = percent + 1;
            progress.Value = percent;
            shown = [cancel, progress];
        }
        else if (store.Installing.TryGetValue(v.Version, out var text))
        {
            statusText.Text = text;
            shown = [statusText];
        }
        else if (store.Uninstalling.Contains(v.Version))
        {
            statusText.Text = "Deinstalliere …";
            shown = [statusText];
        }
        else if (v.IsInstalled)
        {
            primary.Text = store.IsRunning(v) ? "Zeigen" : "Starten";
            uninstallItem.Visible = !v.IsExternal;
            uninstallItem.Enabled = store.CanUninstall(v);
            shown = [more, primary];
        }
        else if (v.DownloadUrl != null)
        {
            primary.Text = "Laden";
            shown = [primary];
        }

        var right = Width - S(10);
        var sizes = new List<(Control Control, Size Size)>();
        foreach (var c in actionControls) c.Visible = shown.Contains(c);
        foreach (var c in shown)
        {
            var size = c.AutoSize ? c.PreferredSize : c.Size;
            if (c is Button && c.AutoSize) size = new Size(Math.Max(size.Width, c.MinimumSize.Width), Math.Max(size.Height, c.MinimumSize.Height));
            right -= size.Width;
            c.Location = new Point(right, 0);
            sizes.Add((c, size));
            right -= S(6);
        }
        subtitle.Width = Math.Max(S(60), right - subtitle.Left);

        // Untertitel bei Bedarf zweizeilig statt abgeschnitten; die Zeile wächst mit.
        var lineHeight = S(18);
        var needed = TextRenderer.MeasureText(subtitle.Text, subtitle.Font, new Size(subtitle.Width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
        subtitle.Height = needed > lineHeight ? lineHeight * 2 : lineHeight;
        Height = Math.Max(S(54), subtitle.Bottom + S(5));
        foreach (var (c, size) in sizes) c.Top = (Height - size.Height) / 2;
    }

    static string Subtitle(ConfigVersion v)
    {
        var parts = new List<string>();
        if (v.IsInstalled)
        {
            if (v.OriginLevel is { } origin) parts.Add($"geladen als {origin.Title()}");
            if (v.IsExternal && v.InstalledPath != null) parts.Add($"Ordner {Path.GetFileName(v.InstalledPath.TrimEnd('\\'))}");
            else if (v.InstalledAt is { } at) parts.Add($"installiert {at.LocalDateTime:dd.MM.yyyy}");
        }
        else if (v.Size is { } size)
        {
            parts.Add($"verfügbar · {size / 1_000_000} MB");
        }
        if (!v.IsPublished && v.History.Count > 0) parts.Add("nicht mehr im Feed");
        else if (v.History.Count == 0) parts.Add("nie im Feed");
        return string.Join(" · ", parts);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Color.FromArgb(235, 235, 235));
        e.Graphics.DrawLine(pen, S(12), Height - 1, Width, Height - 1);
    }
}

/// <summary>Farbiges Level-Kennzeichen.</summary>
static class Badge
{
    public static Label Create(Level? level, float scale, Padding margin)
    {
        var label = new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 7.5f),
            Padding = new Padding((int)(5 * scale), (int)(1 * scale), (int)(5 * scale), (int)(1 * scale)),
            Margin = margin,
        };
        Apply(label, level);
        return label;
    }

    public static void Apply(Label label, Level? level)
    {
        label.Text = level?.Title() ?? "unbekannt";
        (label.ForeColor, label.BackColor) = level switch
        {
            Level.Release => (Color.FromArgb(24, 128, 56), Color.FromArgb(230, 244, 234)),
            Level.Beta => (Color.FromArgb(25, 103, 210), Color.FromArgb(232, 240, 254)),
            Level.Test => (Color.FromArgb(194, 100, 1), Color.FromArgb(254, 241, 224)),
            _ => (Color.FromArgb(95, 99, 104), Color.FromArgb(241, 243, 244)),
        };
    }
}
