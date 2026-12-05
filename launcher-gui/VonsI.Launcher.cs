// VonsI — the window that starts the pack.
//
// One job: let someone set their game folder and their graphics settings
// without touching a command file, then launch. Settings are written to
// data\launcher.ini, which VonsI.cmd reads (it only fills in what is missing,
// so the window and the command file can never fight each other).
//
// Build: launcher-gui\build.cmd   (csc from the .NET Framework, no SDK needed)

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

sealed class Settings
{
    public string Mode = "1920x1080";
    public bool ThreeGb;
    public bool MouseLook = true;
    public double Sensitivity = 1.0;
    public bool InvertY;

    public static string PathOf()
    {
        return Path.Combine(Program.Root, "data", "launcher.ini");
    }

    public static Settings Load()
    {
        Settings s = new Settings();
        string path = PathOf();
        try
        {
            if (!File.Exists(path)) return s;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                string val = line.Substring(eq + 1).Trim();
                if (key == "VICTORY_DISPLAY_MODE" && val.Length > 0) s.Mode = val;
                else if (key == "VICTORY_CARD_ROOM_FOR_TARGETS_MB") s.ThreeGb = true;
                else if (key == "VICTORY_MOUSE_LOOK")
                {
                    double look;
                    double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out look);
                    s.MouseLook = look > 0.0;
                }
                else if (key == "VICTORY_MOUSE_SENS")
                {
                    double sens;
                    if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out sens) && sens > 0.0) s.Sensitivity = sens;
                }
                else if (key == "VICTORY_MOUSE_INVERT_Y") s.InvertY = val == "1";
            }
        }
        catch
        {
            // A settings file that cannot be read is a settings file with no
            // settings: the defaults above are what the pack would have used.
        }
        return s;
    }

    public void Save()
    {
        string path = PathOf();
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        StringBuilder text = new StringBuilder();
        text.AppendLine("rem Written by VonsI.exe. VonsI.cmd reads this before its own defaults.");
        text.AppendLine("VICTORY_DISPLAY_MODE=" + Mode);
        text.AppendLine("VICTORY_WINDOW_MAX=" + Mode);
        // The engine's own switch takes dots of mouse per poll, 0.08 being what
        // it uses when nothing is set, so writing 1 here would steer 12x faster.
        text.AppendLine("VICTORY_MOUSE_LOOK=" + (MouseLook ? "0.08" : "0"));
        text.AppendLine("VICTORY_MOUSE_SENS=" + Sensitivity.ToString("0.00", CultureInfo.InvariantCulture));
        text.AppendLine("VICTORY_MOUSE_INVERT_Y=" + (InvertY ? "1" : "0"));
        if (ThreeGb)
        {
            text.AppendLine("VICTORY_CARD_ROOM_FOR_TARGETS_MB=1024");
            text.AppendLine("VICTORY_TEXTURE_BUDGET_MB=800");
            text.AppendLine("VICTORY_TEXTURE_ROOM_PERCENT=85");
        }
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }

    public string Summary()
    {
        return Mode + "  ·  " + (ThreeGb ? "3 GB card preset" : "standard preset") + "  ·  mouse look " + (MouseLook ? "on" : "off");
    }
}

static class Program
{
    internal static string Root;

    [STAThread]
    static int Main(string[] args)
    {
        Root = AppDomain.CurrentDomain.BaseDirectory;
        while (Root.Length > 3 && (Root.EndsWith("\\") || Root.EndsWith("/"))) Root = Root.Substring(0, Root.Length - 1);

        // Both take an output path: this is a window program, so it has no
        // console of its own to print to.
        if (args.Length > 1 && args[0] == "--selftest") return SelfTest(args[1]);
        if (args.Length > 1 && args[0] == "--shot") return Shot(args[1], args.Length > 2 ? args[2] : "play");

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
        return 0;
    }

    internal static string GameDir()
    {
        try
        {
            string saved = Path.Combine(Root, "data", "game-dir.txt");
            if (File.Exists(saved))
            {
                string d = File.ReadAllText(saved).Trim().Trim('"');
                if (d.Length > 0 && File.Exists(Path.Combine(d, "game_scarlett_master.exe"))) return d;
            }
        }
        catch { }
        string here = Path.Combine(Root, "game");
        if (File.Exists(Path.Combine(here, "game_scarlett_master.exe"))) return here;
        return "";
    }

    internal static string EngineExe()
    {
        string visual = Path.Combine(Root, Path.Combine("engine", Path.Combine("target", Path.Combine("x86_64-pc-windows-msvc", Path.Combine("release", "victory.exe")))));
        if (File.Exists(visual)) return visual;
        string host = Path.Combine(Root, Path.Combine("engine", Path.Combine("target", Path.Combine("release", "victory.exe"))));
        if (File.Exists(host)) return host;
        return "";
    }

    internal static string CrashLog()
    {
        string local = Path.Combine(Root, Path.Combine("logs", "crashes.log"));
        if (File.Exists(local)) return local;
        try
        {
            string data = Path.Combine(Root, "data");
            if (Directory.Exists(data))
            {
                foreach (string dir in Directory.GetDirectories(data))
                {
                    string f = Path.Combine(dir, "crashes.log");
                    if (File.Exists(f)) return f;
                }
            }
        }
        catch { }
        return "";
    }

    static int SelfTest(string outPath)
    {
        StringBuilder log = new StringBuilder();
        log.AppendLine("root=" + Root);
        string game = GameDir();
        string engine = EngineExe();
        log.AppendLine("game=" + (game.Length > 0 ? game : "(not set)"));
        log.AppendLine("engine=" + (engine.Length > 0 ? engine : "(not built)"));
        Settings s = new Settings();
        s.Mode = "2560x1440";
        s.ThreeGb = true;
        s.MouseLook = false;
        s.Sensitivity = 1.35;
        s.InvertY = true;
        string probe = Path.Combine(Path.GetTempPath(), "vonsi-launcher-selftest.ini");
        Directory.CreateDirectory(Path.Combine(Root, "data"));
        string real = Path.Combine(Root, Path.Combine("data", "launcher.ini"));
        string backup = null;
        try
        {
            if (File.Exists(real))
            {
                backup = File.ReadAllText(real);
            }
            s.Save();
            probe = real;
            log.AppendLine("--- " + probe + " ---");
            log.Append(File.ReadAllText(probe));
            Settings back = Settings.Load();
            log.AppendLine("readback mode=" + back.Mode + " threegb=" + back.ThreeGb + " look=" + back.MouseLook
                + " sens=" + back.Sensitivity.ToString("0.00", CultureInfo.InvariantCulture) + " invert=" + back.InvertY);
        }
        finally
        {
            if (backup != null) File.WriteAllText(real, backup);
            else if (File.Exists(real)) File.Delete(real);
        }
        File.WriteAllText(outPath, log.ToString());
        return 0;
    }

    static int Shot(string path, string which)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        MainForm form = new MainForm(which);
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-4000, -4000);
        form.Show();
        Application.DoEvents();
        System.Threading.Thread.Sleep(400);
        Application.DoEvents();        using (Bitmap bmp = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
        form.Close();
        File.WriteAllText(path + ".txt", "shot=" + path + " size=" + form.Width + "x" + form.Height);
        return 0;
    }
}

sealed class MainForm : Form
{
    // Palette: the same dark violet the pack uses on its screenshots, with the
    // ticket gradient of the reference launchers as the accent.
    static readonly Color Back = Color.FromArgb(11, 9, 15);
    static readonly Color Card = Color.FromArgb(20, 16, 26);
    static readonly Color CardEdge = Color.FromArgb(38, 30, 50);
    static readonly Color Ink = Color.FromArgb(238, 236, 243);
    static readonly Color Muted = Color.FromArgb(150, 143, 165);
    static readonly Color Accent = Color.FromArgb(255, 61, 110);
    static readonly Color Accent2 = Color.FromArgb(255, 176, 58);
    static readonly Color Good = Color.FromArgb(91, 214, 141);
    static readonly Color Warn = Color.FromArgb(255, 176, 58);
    static readonly Color Bad = Color.FromArgb(255, 94, 94);

    readonly ComboBox cmbMode = new ComboBox();
    readonly ComboBox cmbPreset = new ComboBox();
    readonly CheckBox chkLook = new CheckBox();
    readonly CheckBox chkInvert = new CheckBox();
    readonly TrackBar trkSens = new TrackBar();

    Settings settings;
    internal string StartPage = "play";
    string page = "play";
    string statusNote = "";

    Rectangle rNavPlay, rNavSettings, rPlay, rChangeFolder, rChangeGfx, rRebuild, rLogs, rBack, rMin, rClose;

    public MainForm(string startPage = "play")
    {
        StartPage = startPage;
        settings = Settings.Load();

        Text = "VonsI";
        ClientSize = new Size(1000, 640);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Back;
        DoubleBuffered = true;
        KeyPreview = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        cmbMode.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbMode.Items.AddRange(new object[] { "1280x720", "1600x900", "1920x1080", "2560x1440", "3840x2160" });
        cmbMode.FlatStyle = FlatStyle.Flat;
        cmbMode.BackColor = Color.FromArgb(28, 23, 36);
        cmbMode.ForeColor = Ink;
        cmbMode.Visible = false;
        cmbMode.SelectedIndexChanged += delegate
        {
            if (cmbMode.SelectedItem == null) return;
            settings.Mode = cmbMode.SelectedItem.ToString();
            SaveAndRefresh();
        };
        Controls.Add(cmbMode);

        cmbPreset.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbPreset.Items.AddRange(new object[] { "Standard", "3 GB card" });
        cmbPreset.FlatStyle = FlatStyle.Flat;
        cmbPreset.BackColor = Color.FromArgb(28, 23, 36);
        cmbPreset.ForeColor = Ink;
        cmbPreset.Visible = false;
        cmbPreset.SelectedIndexChanged += delegate
        {
            settings.ThreeGb = cmbPreset.SelectedIndex == 1;
            SaveAndRefresh();
        };
        Controls.Add(cmbPreset);

        chkLook.Text = "Mouse look";
        chkLook.ForeColor = Ink;
        chkLook.BackColor = Color.FromArgb(20, 16, 26);
        chkInvert.BackColor = Color.FromArgb(20, 16, 26);
        chkLook.FlatStyle = FlatStyle.Flat;
        chkLook.Visible = false;
        chkLook.CheckedChanged += delegate { settings.MouseLook = chkLook.Checked; SaveAndRefresh(); };
        Controls.Add(chkLook);

        chkInvert.Text = "Invert mouse Y";
        chkInvert.ForeColor = Ink;
        trkSens.BackColor = Color.FromArgb(20, 16, 26);
        chkInvert.FlatStyle = FlatStyle.Flat;
        chkInvert.Visible = false;
        chkInvert.CheckedChanged += delegate { settings.InvertY = chkInvert.Checked; SaveAndRefresh(); };
        Controls.Add(chkInvert);

        trkSens.Minimum = 4;
        trkSens.Maximum = 20;
        trkSens.TickStyle = TickStyle.None;
        trkSens.Visible = false;
        trkSens.ValueChanged += delegate
        {
            settings.Sensitivity = trkSens.Value / 10.0;
            SaveAndRefresh();
        };
        Controls.Add(trkSens);

        MouseDown += OnHeaderDrag;
        MouseClick += OnClick;
        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && page == "settings") SetPage("play");
        };

        ApplyToControls();
        if (StartPage == "settings") SetPage("settings");
    }

    void ApplyToControls()
    {
        int index = cmbMode.Items.IndexOf(settings.Mode);
        cmbMode.SelectedIndex = index >= 0 ? index : 2;
        cmbPreset.SelectedIndex = settings.ThreeGb ? 1 : 0;
        chkLook.Checked = settings.MouseLook;
        chkInvert.Checked = settings.InvertY;
        int v = (int)Math.Round(settings.Sensitivity * 10.0);
        if (v < trkSens.Minimum) v = trkSens.Minimum;
        if (v > trkSens.Maximum) v = trkSens.Maximum;
        trkSens.Value = v;
    }

    void SaveAndRefresh()
    {
        try { settings.Save(); }
        catch (Exception ex) { statusNote = "Could not save the settings: " + ex.Message; }
        Invalidate();
    }

    void SetPage(string which)
    {
        page = which;
        bool s = which == "settings";
        cmbMode.Visible = s;
        cmbPreset.Visible = s;
        chkLook.Visible = s;
        chkInvert.Visible = s;
        trkSens.Visible = s;
        ApplyToControls();
        Invalidate();
    }

    // ---- drawing -------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (SolidBrush b = new SolidBrush(Back)) g.FillRectangle(b, ClientRectangle);

        // soft glow behind the header, so the flat dark has some depth
        using (LinearGradientBrush glow = new LinearGradientBrush(new Rectangle(0, 0, 1000, 240),
            Color.FromArgb(38, 255, 61, 110), Color.FromArgb(0, 11, 9, 15), 90f))
        {
            g.FillRectangle(glow, new Rectangle(0, 0, 1000, 240));
        }

        DrawHeader(g);
        DrawRail(g);
        if (page == "play") DrawPlay(g); else DrawSettings(g);
        DrawFooter(g);
    }

    void DrawHeader(Graphics g)
    {
        using (Font f = new Font("Segoe UI", 11f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString("VONSI", f, b, 24, 18);
        }
        using (Font f = new Font("Segoe UI", 7.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("1.0", f, b, 88, 24);
            g.DrawString("Project 6 on a PC", f, b, 112, 24);
        }
        rMin = new Rectangle(934, 16, 26, 26);
        rClose = new Rectangle(966, 16, 26, 26);
        DrawGlyphButton(g, rMin, "–", false);
        DrawGlyphButton(g, rClose, "×", false);
    }

    void DrawRail(Graphics g)
    {
        Rectangle rail = new Rectangle(20, 76, 72, 452);
        FillCard(g, rail, 18);
        rNavPlay = new Rectangle(28, 92, 56, 62);
        rNavSettings = new Rectangle(28, 162, 56, 62);
        DrawNav(g, rNavPlay, "Play", page == "play");
        DrawNav(g, rNavSettings, "Setup", page == "settings");
        using (Font f = new Font("Segoe UI", 7f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString("VonsI", f, b, new RectangleF(20, 492, 72, 14), c);
        }
    }

    void DrawNav(Graphics g, Rectangle r, string label, bool active)
    {
        using (GraphicsPath p = Round(r, 14))
        {
            using (SolidBrush b = new SolidBrush(active ? Color.FromArgb(48, 30, 44) : Color.FromArgb(0, 0, 0)))
                g.FillPath(b, p);
            if (active)
                using (Pen pen = new Pen(Color.FromArgb(255, 61, 110, 70), 1f)) g.DrawPath(pen, p);
        }
        Rectangle glyph = new Rectangle(r.X + 16, r.Y + 10, 24, 24);
        using (Pen pen = new Pen(active ? Accent : Muted, 1.6f))
        {
            if (label == "Play")
            {
                Point[] tri = new Point[] { new Point(glyph.X + 8, glyph.Y + 5), new Point(glyph.X + 19, glyph.Y + 12), new Point(glyph.X + 8, glyph.Y + 19) };
                g.DrawPolygon(pen, tri);
            }
            else
            {
                g.DrawEllipse(pen, glyph.X + 8, glyph.Y + 3, 9, 9);
                g.DrawLine(pen, glyph.X + 4, glyph.Y + 21, glyph.X + 21, glyph.Y + 21);
                g.DrawLine(pen, glyph.X + 7, glyph.Y + 14, glyph.X + 7, glyph.Y + 21);
                g.DrawLine(pen, glyph.X + 18, glyph.Y + 14, glyph.X + 18, glyph.Y + 21);
            }
        }
        using (Font f = new Font("Segoe UI", 7.5f, active ? FontStyle.Bold : FontStyle.Regular))
        using (SolidBrush b = new SolidBrush(active ? Ink : Muted))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString(label, f, b, new RectangleF(r.X, r.Y + 38, r.Width, 16), c);
        }
    }

    void DrawPlay(Graphics g)
    {
        string game = Program.GameDir();
        string engine = Program.EngineExe();
        bool ready = game.Length > 0 && engine.Length > 0;

        // hero
        Rectangle hero = new Rectangle(108, 76, 868, 268);
        FillCard(g, hero, 18);
        Rectangle tile = new Rectangle(136, 104, 148, 212);
        using (GraphicsPath p = Round(tile, 14))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(22, 17, 30))) g.FillPath(b, p);
            using (Pen pen = new Pen(Color.FromArgb(120, 255, 61, 110), 1.4f)) g.DrawPath(pen, p);
        }
        DrawLogo(g, new Rectangle(tile.X + 19, tile.Y + 44, 110, 110));
        using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString("VONSI", f, b, new RectangleF(tile.X, tile.Y + 172, tile.Width, 18), c);
        }
        using (Font f = new Font("Segoe UI", 7f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString("1.0", f, b, new RectangleF(tile.X, tile.Y + 190, tile.Width, 14), c);
        }

        using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Accent2))
        {
            g.DrawString("W E L C O M E   T O   V O N S I", f, b, 316, 118);
        }
        using (Font f = new Font("Segoe UI", 26f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(ready ? "READY TO PLAY" : "ONE STEP LEFT", f, b, 312, 142);
        }
        using (Font f = new Font("Segoe UI", 9f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            string line = ready
                ? "Engine built · game folder set · " + settings.Summary()
                : (game.Length == 0 ? "Pick your game folder to start. It must hold game_scarlett_master.exe."
                                    : "The engine is not built yet. Start once and it builds itself.");
            g.DrawString(line, f, b, new RectangleF(316, 196, 520, 40));
        }

        // the three cards of the reference layout: what is set, what it will
        // run at, and what still needs doing
        Rectangle c1 = new Rectangle(108, 360, 282, 118);
        Rectangle c2 = new Rectangle(400, 360, 282, 118);
        Rectangle c3 = new Rectangle(692, 360, 284, 118);
        FillCard(g, c1, 14);
        FillCard(g, c2, 14);
        FillCard(g, c3, 14);

        CardTitle(g, c1, "Game folder");
        CardValue(g, c1, game.Length > 0 ? "Verified" : "Not set yet", game.Length > 0 ? Good : Warn);
        CardNote(g, c1, game.Length > 0 ? ShortPath(game) : "VonsI.cmd asks on the first run too.");
        rChangeFolder = CardAction(g, c1, "Change");

        CardTitle(g, c2, "Graphics");
        CardValue(g, c2, settings.Mode, Ink);
        CardNote(g, c2, settings.ThreeGb ? "3 GB card preset" : "Standard preset");
        rChangeGfx = CardAction(g, c2, "Change");

        CardTitle(g, c3, "Status");
        CardValue(g, c3, engine.Length > 0 ? "Engine built" : "Builds on first start", engine.Length > 0 ? Good : Warn);
        CardNote(g, c3, statusNote.Length > 0 ? statusNote : (Program.CrashLog().Length > 0 ? "A crash log is saved in logs\\" : "Rust and the build tools install themselves."));
        rRebuild = CardAction(g, c3, "Rebuild");
        rLogs = new Rectangle(c3.X + 20, c3.Y + c3.Height - 30, 46, 20);
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("Logs", f, b, rLogs.X, rLogs.Y + 1);
        }

        // bottom bar: the whole answer in one line, and the button
        Rectangle bar = new Rectangle(108, 500, 868, 68);
        FillCard(g, bar, 16);
        using (Font f = new Font("Segoe UI", 9.5f))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(settings.Mode + "  ·  " + (settings.ThreeGb ? "3 GB profile" : "standard profile"), f, b, bar.X + 20, bar.Y + 14);
        }
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("Settings save themselves to data\\launcher.ini", f, b, bar.X + 20, bar.Y + 38);
        }
        rPlay = new Rectangle(bar.Right - 208, bar.Y + 12, 188, 44);
        DrawPlayButton(g, rPlay, ready ? "PLAY" : "START");
    }

    void DrawSettings(Graphics g)
    {
        Rectangle gfx = new Rectangle(108, 76, 868, 288);
        FillCard(g, gfx, 18);
        SectionTitle(g, gfx, "GRAPHICS");

        Place(cmbMode, gfx.X + 32, gfx.Y + 76, 200, 26);
        Place(cmbPreset, gfx.X + 268, gfx.Y + 76, 200, 26);
        chkLook.Location = new Point(gfx.X + 32, gfx.Y + 124);
        chkLook.Size = new Size(160, 24);
        chkInvert.Location = new Point(gfx.X + 268, gfx.Y + 124);
        chkInvert.Size = new Size(180, 24);
        trkSens.Location = new Point(gfx.X + 30, gfx.Y + 166);
        trkSens.Size = new Size(300, 45);

        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("Resolution", f, b, gfx.X + 32, gfx.Y + 56);
            g.DrawString("Card preset", f, b, gfx.X + 268, gfx.Y + 56);
            g.DrawString("Mouse sensitivity", f, b, gfx.X + 340, gfx.Y + 178);
        }
        using (Font f = new Font("Segoe UI", 10f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(settings.Sensitivity.ToString("0.0", CultureInfo.InvariantCulture) + "×", f, b, gfx.X + 452, gfx.Y + 174);
        }
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("The resolution is the reported mode and the window; the title draws its own scene size.", f, b, new RectangleF(gfx.X + 32, gfx.Y + 216, 800, 40));
            g.DrawString("The 3 GB preset keeps 1 GB for render targets instead of 3 GB and caps textures at 800 MB.", f, b, new RectangleF(gfx.X + 32, gfx.Y + 236, 800, 40));
        }

        Rectangle game = new Rectangle(108, 376, 868, 132);
        FillCard(g, game, 18);
        SectionTitle(g, game, "GAME FOLDER");
        string dir = Program.GameDir();
        using (Font f = new Font("Segoe UI", 9.5f))
        using (SolidBrush b = new SolidBrush(dir.Length > 0 ? Ink : Warn))
        {
            g.DrawString(dir.Length > 0 ? dir : "Not set: the first start asks for it.", f, b, new RectangleF(game.X + 32, game.Y + 56, 700, 40));
        }
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("Point this at your own copy: the folder that contains game_scarlett_master.exe.", f, b, new RectangleF(game.X + 32, game.Y + 88, 700, 30));
        }
        rChangeFolder = new Rectangle(game.Right - 156, game.Y + 46, 124, 34);
        DrawGhostButton(g, rChangeFolder, "Change");

        rBack = new Rectangle(108, 524, 140, 40);
        DrawGhostButton(g, rBack, "Done");
    }

    // ---- small drawing helpers ----------------------------------------

    void Place(Control c, int x, int y, int w, int h)
    {
        c.Location = new Point(x, y);
        c.Size = new Size(w, h);
    }

    void FillCard(Graphics g, Rectangle r, int radius)
    {
        using (GraphicsPath p = Round(r, radius))
        {
            using (SolidBrush b = new SolidBrush(Card)) g.FillPath(b, p);
            using (Pen pen = new Pen(CardEdge, 1f)) g.DrawPath(pen, p);
        }
    }

    void SectionTitle(Graphics g, Rectangle card, string text)
    {
        using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString(text, f, b, card.X + 32, card.Y + 24);
        }
    }

    void CardTitle(Graphics g, Rectangle card, string text)
    {
        using (Font f = new Font("Segoe UI", 8.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString(text, f, b, card.X + 20, card.Y + 16);
        }
    }

    void CardValue(Graphics g, Rectangle card, string text, Color colour)
    {
        using (Font f = new Font("Segoe UI", 13f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(colour))
        {
            g.DrawString(text, f, b, new RectangleF(card.X + 20, card.Y + 40, card.Width - 40, 26));
        }
    }

    void CardNote(Graphics g, Rectangle card, string text)
    {
        using (Font f = new Font("Segoe UI", 7.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat wrap = new StringFormat();
            wrap.Trimming = StringTrimming.EllipsisCharacter;
            wrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(text, f, b, new RectangleF(card.X + 20, card.Y + 74, card.Width - 70, 22), wrap);
        }
    }

    Rectangle CardAction(Graphics g, Rectangle card, string text)
    {
        Rectangle r = new Rectangle(card.Right - 74, card.Y + card.Height - 30, 54, 20);
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Accent))
        {
            StringFormat right = new StringFormat();
            right.Alignment = StringAlignment.Far;
            g.DrawString(text, f, b, new RectangleF(r.X, r.Y, r.Width, r.Height), right);
        }
        return r;
    }

    void DrawPlayButton(Graphics g, Rectangle r, string text)
    {
        using (GraphicsPath p = Round(r, 12))
        {
            using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(255, 61, 110), Color.FromArgb(255, 130, 70), 20f))
                g.FillPath(b, p);
        }
        using (Font f = new Font("Segoe UI", 11f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 8, 14)))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString("▶  " + text, f, b, r, c);
        }
    }

    void DrawGhostButton(Graphics g, Rectangle r, string text)
    {
        using (GraphicsPath p = Round(r, 10))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 24, 38))) g.FillPath(b, p);
            using (Pen pen = new Pen(CardEdge, 1f)) g.DrawPath(pen, p);
        }
        using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString(text, f, b, r, c);
        }
    }

    void DrawGlyphButton(Graphics g, Rectangle r, string glyph, bool accent)
    {
        using (Font f = new Font("Segoe UI", 11f))
        using (SolidBrush b = new SolidBrush(accent ? Accent : Muted))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString(glyph, f, b, r, c);
        }
    }

    void DrawLogo(Graphics g, Rectangle r)
    {
        try
        {
            using (Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            {
                if (icon != null)
                {
                    using (Bitmap big = new Bitmap(icon.Width, icon.Height))
                    {
                        using (Graphics gi = Graphics.FromImage(big)) gi.DrawIcon(icon, 0, 0);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(big, r);
                        return;
                    }
                }
            }
        }
        catch { }
        using (Font f = new Font("Segoe UI", 30f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 8, 14)))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString("V", f, b, r, c);
        }
    }

    void DrawFooter(Graphics g)
    {
        using (Font f = new Font("Segoe UI", 7.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("VonsI by The-fonso-bloss  ·  a free community project  ·  bring your own copy of the game",
                f, b, 24, 606);
        }
    }

    static GraphicsPath Round(Rectangle r, int radius)
    {
        GraphicsPath p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static string ShortPath(string path)
    {
        if (path.Length <= 34) return path;
        return "…" + path.Substring(path.Length - 33);
    }

    // ---- interaction ---------------------------------------------------

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    void OnHeaderDrag(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || e.Y > 56 || rMin.Contains(e.Location) || rClose.Contains(e.Location)) return;
        ReleaseCapture();
        SendMessage(Handle, 0xA1, 0x2, 0);
    }

    void OnClick(object sender, MouseEventArgs e)
    {
        if (rClose.Contains(e.Location)) { Close(); return; }
        if (rMin.Contains(e.Location)) { WindowState = FormWindowState.Minimized; return; }
        if (rNavPlay.Contains(e.Location)) { SetPage("play"); return; }
        if (rNavSettings.Contains(e.Location)) { SetPage("settings"); return; }
        if (rChangeFolder.Contains(e.Location)) { PickFolder(); return; }
        if (rChangeGfx.Contains(e.Location)) { SetPage("settings"); return; }
        if (rRebuild.Contains(e.Location)) { Rebuild(); return; }
        if (rLogs.Contains(e.Location)) { OpenLogs(); return; }
        if (rBack.Contains(e.Location)) { SetPage("play"); return; }
        if (rPlay.Contains(e.Location)) { Launch(); return; }
    }

    void PickFolder()
    {
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Pick the folder that contains game_scarlett_master.exe";
            dialog.ShowNewFolderButton = false;
            string current = Program.GameDir();
            if (current.Length > 0) dialog.SelectedPath = current;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            string dir = dialog.SelectedPath;
            if (!File.Exists(Path.Combine(dir, "game_scarlett_master.exe")))
            {
                MessageBox.Show(this,
                    "game_scarlett_master.exe is not in that folder.\n\nPick the folder that holds the game itself, not the one above it.",
                    "VonsI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string data = Path.Combine(Program.Root, "data");
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "game-dir.txt"), dir + Environment.NewLine);
            statusNote = "Game folder saved.";
            Invalidate();
        }
    }

    void Launch()
    {
        SaveAndRefresh();
        Start(VonsI(""), "");
    }

    void Rebuild()
    {
        SaveAndRefresh();
        Start(VonsI("--build"), "Rebuilding the engine");
    }

    void OpenLogs()
    {
        string dir = Path.Combine(Program.Root, "logs");
        Directory.CreateDirectory(dir);
        try { Process.Start("explorer.exe", "\"" + dir + "\""); }
        catch (Exception ex) { statusNote = "Could not open the folder: " + ex.Message; Invalidate(); }
    }

    static string VonsI(string args)
    {
        return "\"" + Path.Combine(Program.Root, "VonsI.cmd") + "\"" + args;
    }

    static void Start(string command, string title)
    {
        ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + command + "\"\"");
        psi.WorkingDirectory = Program.Root;
        psi.UseShellExecute = true;
        psi.WindowStyle = title.Length > 0 ? ProcessWindowStyle.Normal : ProcessWindowStyle.Normal;
        try { Process.Start(psi); }
        catch (Exception ex) { MessageBox.Show("Could not start: " + ex.Message, "VonsI"); }
    }
}
