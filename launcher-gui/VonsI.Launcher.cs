// VonsI — the window that starts the pack.
//
// One job: let someone set their game folder and their graphics settings
// without touching a command file, then launch. Settings are written to
// data\launcher.ini, which VonsI.cmd reads (it only fills in what is missing,
// so the window and the command file can never fight each other).
//
// Everything is drawn by the program itself, and every hover, press and page
// change is animated by one timer, so the window does not snap between states.
//
// Build: launcher-gui\build.cmd   (csc from the .NET Framework, no SDK needed)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Runs the engine's own `shaders` command: every shader the title ships is
// translated into the cache ahead of time, so a run does not have to. Output is
// captured line by line, because that is the only honest sign of progress.
sealed class ShaderRunner
{
    readonly object gate = new object();
    readonly Action onChanged;
    public readonly List<string> Lines = new List<string>();
    public bool Running;
    public int ExitCode = int.MinValue;
    public int Done;
    public int Seconds;
    public int Total = Baseline();
    Process proc;

    public ShaderRunner(Action onChanged)
    {
        this.onChanged = onChanged;
    }

    public bool Start(string exe, string folder)
    {
        lock (gate) { if (Running) return false; }
        ProcessStartInfo psi = new ProcessStartInfo(exe, "shaders " + Quote(folder));
        psi.UseShellExecute = false;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.CreateNoWindow = true;
        psi.WorkingDirectory = Program.Root;
        psi.EnvironmentVariables["VICTORY_CACHE_DIR"] = Path.Combine(Program.Root, "cache");
        psi.EnvironmentVariables["VICTORY_DATA_DIR"] = Path.Combine(Program.Root, "data");

        proc = new Process();
        proc.StartInfo = psi;
        proc.EnableRaisingEvents = true;
        proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { Add(e.Data); };
        proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { Add(e.Data); };
        proc.Exited += delegate
        {
            lock (gate)
            {
                Running = false;
                try { ExitCode = proc.ExitCode; } catch { ExitCode = -1; }
            }
            Notify();
        };

        Add("$ victory shaders \"" + folder + "\"");
        try { proc.Start(); }
        catch (Exception ex)
        {
            Add("Could not start the engine: " + ex.Message);
            return false;
        }
        lock (gate) { Running = true; }
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        Notify();
        return true;
    }

    public void Stop()
    {
        Process p;
        lock (gate) { p = proc; }
        if (p == null) return;
        try { if (!p.HasExited) p.Kill(); } catch { }
        Add("Stopped by you.");
    }

    public List<string> Snapshot()
    {
        List<string> copy;
        lock (gate) { copy = new List<string>(Lines); }
        return copy;
    }

    public bool WaitForExit(int timeoutMs)
    {
        Process p;
        lock (gate) { p = proc; }
        if (p == null) return false;
        return p.WaitForExit(timeoutMs);
    }

    void Add(string line)
    {
        if (line == null) return;
        Note(line.TrimEnd());
        lock (gate)
        {
            Lines.Add(line.TrimEnd());
            if (Lines.Count > 400) Lines.RemoveRange(0, Lines.Count - 400);
        }
        Notify();
    }

    // The engine prints "12000 shaders in the cache, 60 s" every thousand and
    // a closing line that also says how many would not translate. That is
    // enough for an honest "time left" instead of a spinner.
    void Note(string line)
    {
        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(line,
            @"^(\d+) shaders in the cache, (?:(\d+) do not translate, )?(\d+(?:\.\d+)?) s$");
        if (!m.Success) return;
        int done = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        int seconds = (int)Math.Round(double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));
        lock (gate)
        {
            Done = done;
            Seconds = seconds;
            if (m.Groups[2].Success)
            {
                Total = done;
                SaveTotal(done);
            }
            else if (Total <= 0)
            {
                Total = Baseline();
            }
        }
    }

    // A finished run keeps its own total, so the next translation on any
    // machine has a real estimate on its first press.
    public static int Baseline()
    {
        try
        {
            string file = Path.Combine(Program.Root, Path.Combine("data", "shaders-total.txt"));
            if (File.Exists(file))
            {
                int known;
                if (int.TryParse(File.ReadAllText(file).Trim(), out known) && known > 500) return known;
            }
        }
        catch { }
        return 22778;
    }

    static void SaveTotal(int total)
    {
        try
        {
            string dir = Path.Combine(Program.Root, "data");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "shaders-total.txt"), total + Environment.NewLine);
        }
        catch { }
    }

    void Notify()
    {
        if (onChanged != null) onChanged();
    }

    static string Quote(string path)
    {
        return "\"" + path.TrimEnd('\\') + "\"";
    }
}

sealed class Settings
{
    public string Mode = "1920x1080";
    // 0 means the engine's own budgets; anything else is this card's size in
    // GB, and the budgets below are worked out from it.
    public int CardGb;
    // 0 max performance, 1 low, 2 medium, 3 high: how much of the card's memory
    // the engine may use for targets and textures.
    public int Level = 3;
    // "keyboard" or "pad": the engine reads either, and the prompts follow.
    public string Controls = "keyboard";

    public static readonly string[] ShortLevels = new string[] { "Max", "Low", "Med", "High" };
    public static readonly string[] Levels = new string[] { "Max performance", "Low", "Medium", "High" };
    public static readonly string[] Modes = new string[] { "1280x720", "1920x1080", "2560x1440", "3840x2160" };
    // The Setup page offers 1600x900 as well; the quick panel keeps to four so
    // its segments stay readable.
    public static readonly string[] AllModes = new string[] { "1280x720", "1600x900", "1920x1080", "2560x1440", "3840x2160" };
    public static readonly string[] AllModeLabels = new string[] { "720p", "900p", "1080p", "1440p", "4K" };
    public bool MouseLook = true;
    public double Sensitivity = 1.0;
    public bool InvertY;
    // How much light the stand-in for the title's indirect light puts back.
    // The pack asks for all of the estimate and a share of the key (what the
    // sky and the sun let in through the openings); this picks that share and
    // writes it as VICTORY_AMBIENT / VICTORY_AMBIENT_FILL, which VonsI.cmd
    // hands to the engine.
    public int Light = 1;
    public static readonly string[] LightLabels = new string[] { "Dim", "Normal", "Bright", "Max" };
    public static readonly float[] LightAmbient = new float[] { 0.80f, 1.00f, 1.10f, 1.25f };
    public static readonly float[] LightFill = new float[] { 0.05f, 0.30f, 0.55f, 0.85f };

    // What a preset asks the engine for, in words the page can show.
    public static string LightNumbers(int light)
    {
        light = Math.Max(0, Math.Min(LightLabels.Length - 1, light));
        return LightAmbient[light].ToString("0.00", CultureInfo.InvariantCulture)
            + " of the estimate and " + LightFill[light].ToString("0.00", CultureInfo.InvariantCulture)
            + " of the light the openings let in.";
    }

    public static string PathOf()
    {
        return Path.Combine(Program.Root, Path.Combine("data", "launcher.ini"));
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
                else if (key == "VICTORY_CARD_PRESET_GB")
                {
                    int gb;
                    if (int.TryParse(val, out gb) && gb >= 0) s.CardGb = gb;
                }
                else if (key == "VICTORY_CARD_ROOM_FOR_TARGETS_MB" && s.CardGb == 0) s.CardGb = 3;
                else if (key == "VICTORY_CARD_PRESET_LEVEL")
                {
                    int level;
                    if (int.TryParse(val, out level) && level >= 0 && level <= 3) s.Level = level;
                }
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
                else if (key == "VICTORY_AMBIENT_FILL")
                {
                    // Whatever number is there, the page shows the nearest of
                    // its four, so a hand-edited file still reads back.
                    float fill;
                    if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out fill) && fill >= 0f)
                    {
                        int nearest = 0;
                        for (int i = 1; i < LightFill.Length; i++)
                            if (Math.Abs(LightFill[i] - fill) < Math.Abs(LightFill[nearest] - fill)) nearest = i;
                        s.Light = nearest;
                    }
                }
                else if (key == "VICTORY_CONTROLS") s.Controls = val.ToLowerInvariant() == "pad" ? "pad" : "keyboard";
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
        text.AppendLine("VICTORY_CONTROLS=" + (Controls == "pad" ? "pad" : "keyboard"));
        text.AppendLine("VICTORY_PROMPTS=" + (Controls == "pad" ? "gamepad" : "keys"));
        // The room's light: the keys VonsI.cmd hands to the engine. Read next
        // start, so a game already running keeps the light it began with.
        int light = Math.Max(0, Math.Min(LightLabels.Length - 1, Light));
        text.AppendLine("VICTORY_AMBIENT=" + LightAmbient[light].ToString("0.00", CultureInfo.InvariantCulture));
        text.AppendLine("VICTORY_AMBIENT_FILL=" + LightFill[light].ToString("0.00", CultureInfo.InvariantCulture));
        int targets, textures;
        Budgets(CardGb, Level, out targets, out textures);
        text.AppendLine("VICTORY_CARD_PRESET_GB=" + CardGb);
        text.AppendLine("VICTORY_CARD_PRESET_LEVEL=" + Level);
        if (CardGb > 0)
        {
            text.AppendLine("VICTORY_CARD_ROOM_FOR_TARGETS_MB=" + targets);
            text.AppendLine("VICTORY_TEXTURE_BUDGET_MB=" + textures);
            text.AppendLine("VICTORY_TEXTURE_ROOM_PERCENT=85");
        }
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }

    // What a card of this size can hold: a quarter of it for the title's own
    // targets and a fifth of it for textures, so the rest stays with the game.
    public static void Budgets(int gb, int level, out int targets, out int textures)
    {
        if (gb <= 0) { targets = 0; textures = 0; return; }
        double[] share = new double[] { 0.5, 0.6, 0.8, 1.0 };
        double factor = share[Math.Max(0, Math.Min(3, level))];
        int baseTargets = gb >= 12 ? 3072 : gb * 256;
        int baseTextures = gb >= 12 ? 2560 : gb * 200;
        targets = Round64((int)Math.Round(baseTargets * factor));
        textures = Round64((int)Math.Round(baseTextures * factor));
    }

    static int Round64(int mb)
    {
        return Math.Max(64, (mb / 64) * 64);
    }

    public string Preset()
    {
        string level = Levels[Math.Max(0, Math.Min(3, Level))];
        return CardGb > 0 ? level + " · " + CardGb + " GB card" : "standard preset";
    }

    public string Summary()
    {
        return Mode + "  ·  " + Preset() + "  ·  mouse look " + (MouseLook ? "on" : "off");
    }
}

// What this PC is, so the settings page can say it before anything is started.
// Read once, on a worker thread: WMI is not fast enough to sit in a paint.
sealed class Machine
{
    public bool Ready;
    public string Cpu = "";
    public string Gpu = "";
    public string Ram = "";
    public string Os = "";
    public int Threads;
    public ulong GpuBytes;
    public string Vram = "";
    public int VramGb;

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    public void ProbeNow()
    {
        Probe();
    }

    public void ProbeAsync(Action done)
    {
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            Probe();
            if (done != null) done();
        });
    }

    void Probe()
    {
        try
        {
            Cpu = First("SELECT Name FROM Win32_Processor", "Name");
        }
        catch { }
        if (Cpu.Length == 0) Cpu = RegistryCpu();

        try
        {
            Gpu = BestGpu();
        }
        catch { }
        if (Gpu.Length == 0) Gpu = RegistryGpu();
        Vram = VramText();
        VramGb = ParseGb(Vram);

        try
        {
            int threads;
            if (int.TryParse(First("SELECT NumberOfLogicalProcessors FROM Win32_Processor", "NumberOfLogicalProcessors"), out threads))
            {
                Threads = threads;
            }
        }
        catch { }

        try
        {
            Os = First("SELECT Caption FROM Win32_OperatingSystem", "Caption");
        }
        catch { }
        if (Os.Length == 0) Os = Environment.OSVersion.VersionString;
        Os = Os.Replace("Microsoft ", "").Replace("Windows 10 ", "Windows 10 ");

        MemoryStatus status = new MemoryStatus();
        status.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
        if (GlobalMemoryStatusEx(ref status) && status.TotalPhys > 0)
        {
            double gb = status.TotalPhys / (1024.0 * 1024.0 * 1024.0);
            double whole = Math.Round(gb);
            // 15.9 is a 16 GB machine; the exact number is noise from the BIOS
            Ram = (Math.Abs(gb - whole) <= 0.3 ? whole.ToString("0", CultureInfo.InvariantCulture)
                                               : gb.ToString("0.#", CultureInfo.InvariantCulture)) + " GB RAM";
        }
        Ready = true;
    }

    // The first video controller is often a virtual display (Parsec, RDP, a
    // VM), so the real card is the one with the most memory that is not one.
    string BestGpu()
    {
        string best = "";
        ulong bestRam = 0;
        using (System.Management.ManagementObjectSearcher searcher = new System.Management.ManagementObjectSearcher(
            "SELECT Name, AdapterRAM FROM Win32_VideoController"))
        {
            foreach (System.Management.ManagementBaseObject item in searcher.Get())
            {
                object value = item["Name"];
                string name = value == null ? "" : value.ToString().Trim();
                if (name.Length == 0) continue;
                string lower = name.ToLowerInvariant();
                if (lower.Contains("parsec") || lower.Contains("virtual") || lower.Contains("remote")
                    || lower.Contains("basic display") || lower.Contains("basic render") || lower.Contains("vmware")
                    || lower.Contains("virtualbox") || lower.Contains("citrix")) continue;
                ulong ram = 0;
                try
                {
                    object memory = item["AdapterRAM"];
                    if (memory != null) ram = Convert.ToUInt64(memory);
                }
                catch { }
                if (best.Length == 0 || ram > bestRam)
                {
                    best = name;
                    bestRam = ram;
                }
            }
        }
        GpuBytes = bestRam;
        return best;
    }

    // AdapterRAM is a 32-bit number and lies on cards with more than 4 GB, so
    // the driver's own 64-bit figure is preferred when it is there.
    string VramText()
    {
        try
        {
            using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}"))
            {
                if (key != null)
                {
                    long best = 0;
                    foreach (string name in key.GetSubKeyNames())
                    {
                        using (Microsoft.Win32.RegistryKey child = key.OpenSubKey(name))
                        {
                            if (child == null) continue;
                            object value = child.GetValue("HardwareInformation.qwMemorySize");
                            if (value == null) continue;
                            long bytes = 0;
                            try { bytes = Convert.ToInt64(value); }
                            catch { }
                            if (bytes > best) best = bytes;
                        }
                    }
                    if (best > 0) return Gb(best);
                }
            }
        }
        catch { }
        try
        {
            // Newer drivers keep the real figure under the adapter's own key.
            using (Microsoft.Win32.RegistryKey video = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Video"))
            {
                if (video != null)
                {
                    long best = 0;
                    foreach (string guid in video.GetSubKeyNames())
                    {
                        using (Microsoft.Win32.RegistryKey node = video.OpenSubKey(guid + @"\0000"))
                        {
                            if (node == null) continue;
                            object value = node.GetValue("HardwareInformation.qwMemorySize");
                            if (value == null) continue;
                            long bytes = 0;
                            try { bytes = Convert.ToInt64(value); }
                            catch { }
                            if (bytes > best) best = bytes;
                        }
                    }
                    if (best > 0) return Gb(best);
                }
            }
        }
        catch { }
        if (GpuBytes > 0) return Gb((long)GpuBytes);
        return "";
    }

    static string Gb(long bytes)
    {
        double gb = bytes / (1024.0 * 1024.0 * 1024.0);
        double whole = Math.Round(gb);
        string number = Math.Abs(gb - whole) <= 0.3 ? whole.ToString("0", CultureInfo.InvariantCulture)
                                                    : gb.ToString("0.#", CultureInfo.InvariantCulture);
        return number + " GB video memory";
    }

    static int ParseGb(string text)
    {
        if (text.Length == 0) return 0;
        int space = text.IndexOf(' ');
        string head = space > 0 ? text.Substring(0, space) : text;
        double gb;
        if (double.TryParse(head, NumberStyles.Float, CultureInfo.InvariantCulture, out gb) && gb > 0) return (int)Math.Round(gb);
        return 0;
    }

    static string First(string query, string property)
    {
        using (System.Management.ManagementObjectSearcher searcher = new System.Management.ManagementObjectSearcher(query))
        {
            foreach (System.Management.ManagementBaseObject item in searcher.Get())
            {
                object value = item[property];
                if (value != null) return value.ToString().Trim();
            }
        }
        return "";
    }

    static string RegistryCpu()
    {
        try
        {
            object value = Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null);
            if (value != null) return value.ToString().Trim();
        }
        catch { }
        return Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "";
    }

    static string RegistryGpu()
    {
        try
        {
            using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\0000"))
            {
                if (key != null)
                {
                    object value = key.GetValue("DriverDesc");
                    if (value != null) return value.ToString();
                }
            }
        }
        catch { }
        return "";
    }

    public string[] Chips()
    {
        if (!Ready) return new string[] { "Reading this PC…" };
        List<string> chips = new List<string>();
        if (Cpu.Length > 0) chips.Add(Short(Cpu, 34));
        if (Gpu.Length > 0) chips.Add(Short(Gpu, 30));
        if (Ram.Length > 0) chips.Add(Ram);
        if (Os.Length > 0) chips.Add(Short(Os, 26));
        return chips.ToArray();
    }

    public static string Short(string text, int most)
    {
        text = text.Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
        return text.Length <= most ? text : text.Substring(0, most - 1) + "…";
    }
}

// Asks GitHub for the pack's newest release, and can install it from inside the
// window: the installer is downloaded and then run once this window has gone,
// so the files it replaces are not locked by the program doing the replacing.
sealed class UpdateChecker
{
    internal const string Api = "https://api.github.com/repos/The-fonso-bloss/Project6-VonsI/releases/latest";

    readonly Action onChanged;
    public string State = "checking";   // checking, current, available, none, error
    public string Tag = "";
    public string AssetUrl = "";
    public string Message = "Checking for updates…";

    public UpdateChecker(Action onChanged)
    {
        this.onChanged = onChanged;
    }

    public void CheckAsync()
    {
        System.Threading.ThreadPool.QueueUserWorkItem(delegate { Check(); });
    }

    void Check()
    {
        string state = "error";
        string message = "";
        string tag = "";
        string url = "";
        try
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            using (System.Net.WebClient client = new System.Net.WebClient())
            {
                client.Headers["User-Agent"] = "VonsI/" + Program.AppVersion;
                client.Headers["Accept"] = "application/vnd.github+json";
                string json = client.DownloadString(Api);
                tag = Field(json, "tag_name");
                url = ExeAsset(json);
                Version latest;
                Version running;
                Version.TryParse(tag.TrimStart('v', 'V'), out latest);
                Version.TryParse(Program.AppVersion, out running);
                if (latest == null)
                {
                    state = "none";
                    message = "A release is published, but its tag is not a version number.";
                }
                else if (running != null && latest > running && url.Length > 0)
                {
                    state = "available";
                    message = "Version " + tag + " is ready.";
                }
                else if (running != null && latest > running)
                {
                    state = "none";
                    message = "Version " + tag + " exists but has no installer attached.";
                }
                else
                {
                    state = "current";
                    message = "You have the newest version (" + Program.AppVersion + ").";
                }
            }
        }
        catch (System.Net.WebException ex)
        {
            System.Net.HttpWebResponse response = ex.Response as System.Net.HttpWebResponse;
            if (response != null && response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                state = "none";
                message = "No release has been published yet.";
            }
            else
            {
                state = "error";
                message = "Could not reach GitHub: " + ex.Message;
            }
        }
        catch (Exception ex)
        {
            state = "error";
            message = "Could not check: " + ex.Message;
        }

        Tag = tag;
        AssetUrl = url;
        State = state;
        Message = message;
        if (onChanged != null) onChanged();
    }

    static string Field(string json, string name)
    {
        string key = "\"" + name + "\"";
        int at = json.IndexOf(key);
        if (at < 0) return "";
        int colon = json.IndexOf(':', at + key.Length);
        if (colon < 0) return "";
        int open = json.IndexOf('"', colon);
        if (open < 0) return "";
        int close = json.IndexOf('"', open + 1);
        if (close < 0) return "";
        return json.Substring(open + 1, close - open - 1);
    }

    static string ExeAsset(string json)
    {
        int at = json.IndexOf("\"assets\"");
        if (at < 0) return "";
        string rest = json.Substring(at);
        int from = 0;
        while (true)
        {
            int key = rest.IndexOf("\"browser_download_url\"", from);
            if (key < 0) return "";
            int colon = rest.IndexOf(':', key);
            if (colon < 0) return "";
            int open = rest.IndexOf('"', colon);
            if (open < 0) return "";
            int close = rest.IndexOf('"', open + 1);
            if (close < 0) return "";
            string url = rest.Substring(open + 1, close - open - 1);
            if (url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return url;
            from = close;
        }
    }
}

// One file that says what this run did, written next to the pack so the window
// can point at it: a start that went wrong can then be sent whole instead of
// described from memory.
static class RunLog
{
    const long Limit = 256 * 1024;

    internal static string Dir()
    {
        return Path.Combine(Program.Root, "logs");
    }

    internal static string FilePath()
    {
        return Path.Combine(Dir(), "launcher-log.txt");
    }

    internal static bool Exists()
    {
        try { return File.Exists(FilePath()); }
        catch { return false; }
    }

    internal static void Write(string line)
    {
        try
        {
            Directory.CreateDirectory(Dir());
            string file = FilePath();
            // Kept across runs, but not forever: it moves aside once, and the
            // new one starts empty.
            FileInfo info = new FileInfo(file);
            if (info.Exists && info.Length > Limit)
            {
                string old = Path.Combine(Dir(), "launcher-log.old.txt");
                try { if (File.Exists(old)) File.Delete(old); } catch { }
                try { File.Move(file, old); } catch { }
            }
            File.AppendAllText(file,
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + line + Environment.NewLine);
        }
        catch
        {
            // A log that cannot be written is not a reason to fail a start.
        }
    }
}

static class Program
{
    internal const string AppVersion = "1.11";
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
        if (args.Length > 1 && args[0] == "--clicktest") return ClickTest(args[1]);
        if (args.Length > 2 && args[0] == "--shadertest") return ShaderTest(args[1], args[2]);
        if (args.Length > 1 && args[0] == "--updatetest") return UpdateTest(args[1]);

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        RunLog.Write("window opened  -  version " + AppVersion + "  -  " + Root);
        Application.Run(new MainForm());
        RunLog.Write("window closed");
        return 0;
    }

    internal static string GameDir()
    {
        try
        {
            string saved = Path.Combine(Root, Path.Combine("data", "game-dir.txt"));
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
        s.CardGb = 6;
        s.MouseLook = false;
        s.Sensitivity = 1.35;
        s.InvertY = true;
        string real = Settings.PathOf();
        string backup = null;
        try
        {
            Directory.CreateDirectory(Path.Combine(Root, "data"));
            if (File.Exists(real)) backup = File.ReadAllText(real);
            s.Save();
            log.AppendLine("--- " + real + " ---");
            log.Append(File.ReadAllText(real));
            Settings back = Settings.Load();
            log.AppendLine("readback mode=" + back.Mode + " cardgb=" + back.CardGb + " look=" + back.MouseLook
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

    static int UpdateTest(string outPath)
    {
        UpdateChecker checker = new UpdateChecker(null);
        checker.CheckAsync();
        for (int i = 0; i < 300 && checker.State == "checking"; i++) System.Threading.Thread.Sleep(100);
        StringBuilder log = new StringBuilder();
        log.AppendLine("version=" + AppVersion);
        log.AppendLine("state=" + checker.State);
        log.AppendLine("tag=" + checker.Tag);
        log.AppendLine("asset=" + checker.AssetUrl);
        log.AppendLine("message=" + checker.Message);
        File.WriteAllText(outPath, log.ToString());
        return 0;
    }

    // Runs the same translation the Shaders page runs, on whatever folder it is
    // given, and writes the engine's output to a file: proof that the button
    // does the work and not only looks like it would.
    static int ShaderTest(string folder, string outPath)
    {
        StringBuilder log = new StringBuilder();
        string engine = EngineExe();
        log.AppendLine("engine=" + (engine.Length > 0 ? engine : "(not built)"));
        log.AppendLine("folder=" + folder);
        if (engine.Length == 0)
        {
            File.WriteAllText(outPath, log.ToString());
            return 1;
        }
        ShaderRunner runner = new ShaderRunner(null);
        bool started = runner.Start(engine, folder);
        bool finished = started && runner.WaitForExit(300000);
        log.AppendLine("started=" + started + " finished=" + finished + " exit=" + runner.ExitCode);
        foreach (string line in runner.Snapshot()) log.AppendLine(line);
        log.AppendLine("running=" + runner.Running);
        File.WriteAllText(outPath, log.ToString());
        return 0;
    }

    // Presses the painted buttons in process, so the hit rectangles are checked
    // without a mouse: this is the only way to prove the Change buttons act.
    static int ClickTest(string outPath)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        StringBuilder log = new StringBuilder();
        MainForm form = new MainForm("play");
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-4000, -4000);
        form.SettleForShot = true;
        form.Show();
        form.ForcePaint();
        log.AppendLine(form.ClickOn("changeFolder") + "   (the dialog is not opened by this test)");
        log.AppendLine(form.ClickOn("changeGfx"));
        form.ForcePaint();
        log.AppendLine("settings controls visible: " + form.SettingsControlsVisible());
        log.AppendLine(form.ClickOn("play"));
        form.ForcePaint();
        log.AppendLine(form.ClickOn("setup"));
        form.ForcePaint();
        log.AppendLine(form.ClickOn("play"));
        form.ForcePaint();
        string ini = Settings.PathOf();
        string backup = File.Exists(ini) ? File.ReadAllText(ini) : null;
        log.AppendLine(form.ClickOn("quickHeader"));
        form.ForcePaint();
        log.AppendLine("panel open=" + form.QuickOpenState() + " rect=" + form.QuickRectState());
        log.AppendLine(form.ClickOn("qs:0:1"));
        form.ForcePaint();
        log.AppendLine(form.ClickOn("qs:1:0"));
        form.ForcePaint();
        log.AppendLine(form.ClickOn("setup"));
        form.ForcePaint();
        log.AppendLine(form.ClickOn("preset:2") + "   (the Setup page's own preset row)");
        form.ForcePaint();
        log.AppendLine(form.ClickOn("mode:2") + "   (the Setup page's own resolution row)");
        form.ForcePaint();
        log.AppendLine(form.ClickOn("look") + "   (the switch turns itself off)");
        form.ForcePaint();
        log.AppendLine(form.ClickOn("invert") + "   (and this one on)");
        form.ForcePaint();
        log.AppendLine(form.ClickOn("sens") + "   (the slider takes the click where it landed)");
        form.ForcePaint();
        log.AppendLine(form.ClickOn("light:3") + "   (the room light takes the click)");
        form.ForcePaint();
        log.AppendLine("settings now: " + form.SettingsState());
        try { if (backup != null) File.WriteAllText(ini, backup); }
        catch { }
        log.AppendLine("rects: " + form.HitList());
        form.Close();
        File.WriteAllText(outPath, log.ToString());
        return 0;
    }

    static int Shot(string path, string which)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        MainForm form = new MainForm(which.Replace("-open", ""));
        if (which.EndsWith("-open")) form.OpenQuick();
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-4000, -4000);
        form.SettleForShot = true;
        form.Show();
        Application.DoEvents();
        System.Threading.Thread.Sleep(900);
        Application.DoEvents();
        using (Bitmap bmp = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
            bmp.Save(path, ImageFormat.Png);
        }
        form.Close();
        return 0;
    }
}

sealed class MainForm : Form
{
    // Blue for the actions, the icon's own magenta for the identity, and black
    // and white in between. The magenta values are the ones read out of the
    // icon file, not picked by eye: e030c8, b830c8 and 8838c8.
    static readonly Color Back = Color.FromArgb(8, 11, 18);
    static readonly Color BackTop = Color.FromArgb(16, 26, 46);
    static readonly Color Card = Color.FromArgb(15, 23, 39);
    static readonly Color CardHot = Color.FromArgb(22, 34, 58);
    static readonly Color Edge = Color.FromArgb(36, 52, 78);
    static readonly Color Ink = Color.FromArgb(244, 247, 252);
    static readonly Color Muted = Color.FromArgb(149, 167, 192);
    static readonly Color Accent = Color.FromArgb(61, 139, 255);
    static readonly Color AccentDeep = Color.FromArgb(30, 90, 200);
    static readonly Color Brand = Color.FromArgb(224, 48, 200);
    static readonly Color BrandDeep = Color.FromArgb(136, 56, 200);
    static readonly Color Ice = Color.FromArgb(127, 196, 255);
    static readonly Color Good = Color.FromArgb(85, 214, 154);
    static readonly Color Warn = Color.FromArgb(255, 176, 58);
    static readonly Color Bad = Color.FromArgb(255, 110, 96);

    readonly ComboBox cmbMode = new ComboBox();
    readonly ComboBox cmbPreset = new ComboBox();
    readonly CheckBox chkLook = new CheckBox();
    readonly CheckBox chkInvert = new CheckBox();
    readonly TrackBar trkSens = new TrackBar();

    readonly ShaderRunner shaders;
    readonly UpdateChecker updates;
    readonly Machine machine = new Machine();
    readonly Timer anim = new Timer();
    PointF glowAt = new PointF(500f, 320f);
    PointF glowTarget = new PointF(500f, 320f);
    float glowEnergy = 0.35f;
    readonly Dictionary<string, float> hot = new Dictionary<string, float>();
    // Every control can be held down; the value eases so the press is seen.
    readonly Dictionary<string, float> down = new Dictionary<string, float>();
    float barTarget;
    float barTexture;
    float barWantTarget;
    float barWantTexture;
    // The two switches slide between off and on, so a click is seen.
    float lookAt = 1f;
    float invertAt;
    bool sensDrag;
    Rectangle sensRect;
    readonly Dictionary<string, Rectangle> hit = new Dictionary<string, Rectangle>();

    Settings settings;
    internal string StartPage = "play";
    string page = "play";
    string hoverId = "";
    string pressId = "";
    string statusNote = "";
    float fade = 0f;
    // The rail marker is the only thing that moves when the page changes: the
    // pages themselves appear at once, so two of them are never on screen.
    float railAt;
    int railRow;
    int cachedFiles = -1;
    DateTime cachedFilesAt;
    Bitmap backArt;

    internal bool SettleForShot;

    public MainForm(string startPage = "play")
    {
        StartPage = startPage;
        settings = Settings.Load();
        shaders = new ShaderRunner(OnShadersChanged);
        updates = new UpdateChecker(OnUpdatesChanged);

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
        cmbMode.BackColor = Color.FromArgb(28, 36, 47);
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
        cmbPreset.Items.AddRange(new object[] { "Max performance", "Low", "Medium", "High" });
        cmbPreset.FlatStyle = FlatStyle.Flat;
        cmbPreset.BackColor = Color.FromArgb(28, 36, 47);
        cmbPreset.ForeColor = Ink;
        cmbPreset.Visible = false;
        cmbPreset.SelectedIndexChanged += delegate
        {
            if (cmbPreset.SelectedIndex < 0) return;
            settings.Level = cmbPreset.SelectedIndex;
            SaveAndRefresh();
        };
        Controls.Add(cmbPreset);

        chkLook.Text = "On";
        chkLook.ForeColor = Ink;
        chkLook.BackColor = Card;
        chkLook.FlatStyle = FlatStyle.Flat;
        chkLook.Visible = false;
        chkLook.CheckedChanged += delegate { settings.MouseLook = chkLook.Checked; SaveAndRefresh(); };
        Controls.Add(chkLook);

        chkInvert.Text = "On";
        chkInvert.ForeColor = Ink;
        chkInvert.BackColor = Card;
        chkInvert.FlatStyle = FlatStyle.Flat;
        chkInvert.Visible = false;
        chkInvert.CheckedChanged += delegate { settings.InvertY = chkInvert.Checked; SaveAndRefresh(); };
        Controls.Add(chkInvert);

        trkSens.Minimum = 4;
        trkSens.Maximum = 20;
        trkSens.TickStyle = TickStyle.None;
        trkSens.BackColor = Card;
        trkSens.Visible = false;
        trkSens.ValueChanged += delegate
        {
            settings.Sensitivity = trkSens.Value / 10.0;
            SaveAndRefresh();
        };
        Controls.Add(trkSens);

        ApplyToControls();
        lookAt = settings.MouseLook ? 1f : 0f;
        invertAt = settings.InvertY ? 1f : 0f;
        railRow = RowOf(StartPage);
        railAt = railRow;
        if (StartPage != "play") SetPage(StartPage);

        if (SettleForShot)
        {
            machine.ProbeNow();
            AutoFit(false);
        }
        else
        {
            Opacity = 0.0;
            anim.Interval = 16;
            anim.Tick += OnAnim;
            anim.Start();
            updates.CheckAsync();
            machine.ProbeAsync(OnMachineChanged);
        }
    }

    void ApplyToControls()
    {
        int index = cmbMode.Items.IndexOf(settings.Mode);
        cmbMode.SelectedIndex = index >= 0 ? index : 2;
        cmbPreset.SelectedIndex = Math.Max(0, Math.Min(3, settings.Level));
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
        catch (Exception ex) { statusNote = "Could not save the settings: " + ex.Message; RunLog.Write("settings: " + ex.Message); }
        Invalidate();
    }

    static int RowOf(string which)
    {
        return which == "settings" ? 1 : which == "about" ? 2 : 0;
    }

    void SetPage(string which)
    {
        page = which;
        railRow = RowOf(which);
        bool s = which == "settings";
        // Resolution and card preset are drawn as segments on the page now, so
        // the two dropdowns stay behind the scenes and are never shown.
        cmbMode.Visible = false;
        cmbPreset.Visible = false;
        // Every control on this page is drawn now, so no native one is shown.
        chkLook.Visible = false;
        chkInvert.Visible = false;
        trkSens.Visible = false;
        ApplyToControls();
        Invalidate();
    }

    // ---- animation -----------------------------------------------------

    void OnAnim(object sender, EventArgs e)
    {
        bool dirty = false;

        if (fade < 1f)
        {
            fade = Math.Min(1f, fade + 0.09f);
            Opacity = fade;
            dirty = true;
        }
        // The marker slides from the row you left to the row you picked, while
        // the page under it is already the new one.
        float railLeft = railRow - railAt;
        if (Math.Abs(railLeft) > 0.004f)
        {
            railAt += railLeft * 0.24f;
            dirty = true;
        }
        else if (railAt != railRow)
        {
            railAt = railRow;
            dirty = true;
        }

        // the light that follows the pointer, easing instead of jumping
        float dx = glowTarget.X - glowAt.X;
        float dy = glowTarget.Y - glowAt.Y;
        if (Math.Abs(dx) > 0.4f || Math.Abs(dy) > 0.4f)
        {
            glowAt = new PointF(glowAt.X + dx * 0.16f, glowAt.Y + dy * 0.16f);
            dirty = true;
        }
        float wanted = 0.35f;
        if (Math.Abs(glowEnergy - wanted) > 0.01f)
        {
            glowEnergy += (wanted - glowEnergy) * 0.05f;
            dirty = true;
        }

        List<string> ids = new List<string>(hit.Keys);
        if (hoverId.Length > 0 && !ids.Contains(hoverId)) ids.Add(hoverId);
        foreach (string id in ids)
        {
            if (Ease(id, hot, id == hoverId ? 1f : 0f, 0.22f)) dirty = true;
            if (Ease(id, down, id == pressId ? 1f : 0f, 0.45f)) dirty = true;
        }

        // The memory bar slides to its new shares instead of jumping.
        if (Math.Abs(barWantTarget - barTarget) > 0.001f || Math.Abs(barWantTexture - barTexture) > 0.001f)
        {
            barTarget += (barWantTarget - barTarget) * 0.2f;
            barTexture += (barWantTexture - barTexture) * 0.2f;
            dirty = true;
        }

        float wantLook = settings.MouseLook ? 1f : 0f;
        if (Math.Abs(wantLook - lookAt) > 0.01f) { lookAt += (wantLook - lookAt) * 0.25f; dirty = true; }
        else if (lookAt != wantLook) { lookAt = wantLook; dirty = true; }
        float wantInvert = settings.InvertY ? 1f : 0f;
        if (Math.Abs(wantInvert - invertAt) > 0.01f) { invertAt += (wantInvert - invertAt) * 0.25f; dirty = true; }
        else if (invertAt != wantInvert) { invertAt = wantInvert; dirty = true; }

        if (dirty) Invalidate();
    }

    float Hot(string id)
    {
        float v;
        return hot.TryGetValue(id, out v) ? v : 0f;
    }

    float Pressed(string id)
    {
        float v;
        return down.TryGetValue(id, out v) ? v : 0f;
    }

    // Moves one eased value towards its target; true when it still has to move.
    static bool Ease(string id, Dictionary<string, float> map, float want, float rate)
    {
        float current;
        map.TryGetValue(id, out current);
        if (Math.Abs(current - want) < 0.01f)
        {
            if (current == want) return false;
            map[id] = want;
            return true;
        }
        map[id] = current + (want - current) * rate;
        return true;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        anim.Stop();
        anim.Dispose();
        // A translation that outlived the window would keep the CPU busy with
        // nothing on screen to stop it.
        if (shaders.Running) shaders.Stop();
        if (backArt != null) { backArt.Dispose(); backArt = null; }
        base.OnFormClosed(e);
    }

    // ---- painting ------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        hit.Clear();

        // The window's own gradient never changes, so it is painted once and
        // copied after that instead of being rebuilt brush-first every frame.
        if (backArt == null || backArt.Width != Width || backArt.Height != Height)
        {
            if (backArt != null) backArt.Dispose();
            backArt = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
            using (Graphics bg = Graphics.FromImage(backArt))
            using (LinearGradientBrush b = new LinearGradientBrush(
                new Rectangle(0, 0, backArt.Width, backArt.Height), BackTop, Back, 90f))
            {
                bg.FillRectangle(b, new Rectangle(0, 0, backArt.Width, backArt.Height));
            }
        }
        g.DrawImageUnscaled(backArt, 0, 0);

        DrawMouseLight(g);
        DrawHeader(g);
        DrawRail(g);

        // A page is drawn once, straight to the window. Keeping a picture of
        // the one you left is what made the two overlap for a moment, and it
        // cost more per frame than the whole page does.
        RenderPage(g);
        DrawFooter(g);
    }

    void RenderPage(Graphics g)
    {
        if (page == "play") DrawPlay(g);
        else if (page == "about") DrawAbout(g);
        else DrawSettings(g);
    }

    // Two soft pools of light that follow the pointer, one in the icon's
    // magenta and one in the action blue. They sit under everything else.
    void DrawMouseLight(Graphics g)
    {
        float energy = 0.55f + glowEnergy;
        DrawPool(g, glowAt.X, glowAt.Y, 300f, Color.FromArgb((int)(26 * energy), Brand));
        // The About page is the author's, so it carries no blue in it at all.
        if (page != "about") DrawPool(g, glowAt.X + 46f, glowAt.Y + 34f, 200f, Color.FromArgb((int)(20 * energy), Accent));
    }

    static void DrawPool(Graphics g, float x, float y, float radius, Color colour)
    {
        if (colour.A <= 0) return;
        using (GraphicsPath path = new GraphicsPath())
        {
            path.AddEllipse(x - radius, y - radius, radius * 2f, radius * 2f);
            using (PathGradientBrush brush = new PathGradientBrush(path))
            {
                brush.CenterColor = colour;
                brush.SurroundColors = new Color[] { Color.FromArgb(0, colour) };
                brush.FocusScales = new PointF(0.15f, 0.15f);
                g.FillPath(brush, path);
            }
        }
    }

    void DrawHeader(Graphics g)
    {
        using (Font f = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString("VONSI", f, b, 24, 17);
        }
        using (Font f = new Font("Segoe UI", 7.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString(Program.AppVersion, f, b, 90, 23);
            g.DrawString("Project 6 on a PC", f, b, 114, 23);
        }
        Nav(g, "min", "–", new Rectangle(934, 15, 26, 26), false);
        Nav(g, "close", "×", new Rectangle(966, 15, 26, 26), false);

        // an update, when one is published, sits in the header where it cannot
        // be missed, and installs itself from here
        if (updates.State == "available")
        {
            Rectangle pill = new Rectangle(688, 13, 232, 30);
            hit["installUpdate"] = pill;
            float h = Hot("installUpdate");
            Rectangle body = Rectangle.Inflate(pill, -(int)Math.Round(Pressed("installUpdate") * 2f), -(int)Math.Round(Pressed("installUpdate") * 2f));
            using (GraphicsPath p = Round(body, 15))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(body, Lerp(Brand, Color.White, h * 0.2f), Accent, 20f))
                    g.FillPath(b, p);
            }
            using (Font f = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(248, 250, 255)))
            {
                StringFormat c = new StringFormat();
                c.Alignment = StringAlignment.Center;
                c.LineAlignment = StringAlignment.Center;
                g.DrawString("Update " + updates.Tag + "  ·  install", f, b, body, c);
            }
        }
    }

    void DrawRail(Graphics g)
    {
        Rectangle rail = new Rectangle(20, 76, 72, 452);
        FillCard(g, "rail", rail, 18, 0f);
        NavItem(g, "play", "Play", new Rectangle(28, 92, 56, 62), 0);
        NavItem(g, "setup", "Setup", new Rectangle(28, 162, 56, 62), 1);
        NavItem(g, "about", "About", new Rectangle(28, 232, 56, 62), 2);
        using (Font f = new Font("Segoe UI", 7f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString("VonsI", f, b, new RectangleF(20, 492, 72, 14), c);
        }
    }

    // A row is lit by how close the sliding marker is to it, so the change of
    // page is felt here and nowhere else. A hovered row's picture drifts a few
    // pixels towards the pages, which is the little movement on the icons.
    void NavItem(Graphics g, string id, string label, Rectangle r, int row)
    {
        hit[id] = r;
        float h = Hot(id);
        float on = Math.Max(0f, 1f - Math.Abs(railAt - row));
        float drift = h * 3f + Pressed(id) * 2f;
        int kind = row;

        using (GraphicsPath p = Round(r, 14))
        {
            int alpha = (int)(64 * on + 26 * h * (1f - on));
            if (alpha > 0)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, Brand))) g.FillPath(b, p);
            float edge = Math.Max(on, h * 0.8f);
            if (edge > 0.02f)
                using (Pen pen = new Pen(Color.FromArgb((int)(150 * edge), Brand), 1f)) g.DrawPath(pen, p);
        }
        Color glyphColour = on > 0.5f ? Brand : Lerp(Muted, Ink, Math.Max(h, on));
        Rectangle glyph = new Rectangle(r.X + 16 + (int)Math.Round(drift), r.Y + 10 - (int)Math.Round(drift * 0.5f), 24, 24);
        using (Pen pen = new Pen(glyphColour, 1.7f))
        {
            pen.LineJoin = LineJoin.Round;
            if (kind == 0)
            {
                Point[] tri = new Point[] { new Point(glyph.X + 8, glyph.Y + 5), new Point(glyph.X + 19, glyph.Y + 12), new Point(glyph.X + 8, glyph.Y + 19) };
                g.DrawPolygon(pen, tri);
            }
            else if (kind == 2)
            {
                g.DrawEllipse(pen, glyph.X + 5, glyph.Y + 3, 14, 14);
                using (SolidBrush dot = new SolidBrush(glyphColour))
                {
                    g.FillEllipse(dot, glyph.X + 11, glyph.Y + 6, 3, 3);
                }
                g.DrawLine(pen, glyph.X + 12, glyph.Y + 11, glyph.X + 12, glyph.Y + 15);
            }
            else
            {
                // Two faders: the knob of the top line sits left, the one of the
                // bottom line sits right, the way the settings button reads.
                g.DrawLine(pen, glyph.X + 11, glyph.Y + 8, glyph.X + 20, glyph.Y + 8);
                g.DrawEllipse(pen, glyph.X + 5, glyph.Y + 5, 6, 6);
                g.DrawLine(pen, glyph.X + 4, glyph.Y + 16, glyph.X + 13, glyph.Y + 16);
                g.DrawEllipse(pen, glyph.X + 14, glyph.Y + 13, 6, 6);
            }
        }
        using (Font f = new Font("Segoe UI", 7.5f, on > 0.5f ? FontStyle.Bold : FontStyle.Regular))
        using (SolidBrush b = new SolidBrush(on > 0.5f ? Ink : Lerp(Muted, Ink, Math.Max(h, on))))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString(label, f, b, new RectangleF(r.X + drift * 0.5f, r.Y + 38, r.Width, 16), c);
        }
    }

    void DrawPlay(Graphics g)
    {
        string game = Program.GameDir();
        string engine = Program.EngineExe();
        bool ready = game.Length > 0 && engine.Length > 0;
        int cached = CacheFiles();
        bool hasShaders = cached > 0;

        Rectangle hero = new Rectangle(108, 76, 548, 224);
        FillCard(g, "hero", hero, 18, 0f);

        Rectangle tile = new Rectangle(130, 92, 120, 164);
        using (GraphicsPath p = Round(tile, 16))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(13, 18, 24))) g.FillPath(b, p);
            using (Pen pen = new Pen(Color.FromArgb(110, Brand), 1.2f)) g.DrawPath(pen, p);
        }
        DrawMonogram(g, new Rectangle(tile.X + 12, tile.Y + 14, 96, 96));
        using (Font f = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString("VONSI", f, b, new RectangleF(tile.X, tile.Y + 118, tile.Width, 14), c);
        }
        using (Font f = new Font("Segoe UI", 6.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            g.DrawString(Program.AppVersion, f, b, new RectangleF(tile.X, tile.Y + 132, tile.Width, 12), c);
        }

        using (Font f = new Font("Segoe UI", 7f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Brand))
        {
            g.DrawString("W E L C O M E   T O   V O N S I", f, b, 270, 96);
        }
        using (Font f = new Font("Segoe UI Semibold", 18f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(ready ? "READY TO PLAY" : "ONE STEP LEFT", f, b, 268, 112);
        }
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            string line = ready
                ? settings.Mode + " · " + settings.Preset()
                : (game.Length == 0 ? "Pick your game folder to start." : "Start once and the engine builds itself.");
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(line, f, b, new RectangleF(268, 148, 368, 16), nowrap);
        }
        if (statusNote.Length > 0)
        {
            using (Font f = new Font("Segoe UI", 7.5f))
            using (SolidBrush b = new SolidBrush(Ice))
            {
                StringFormat nowrap = new StringFormat();
                nowrap.Trimming = StringTrimming.EllipsisCharacter;
                nowrap.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(statusNote, f, b, new RectangleF(268, 166, 368, 14), nowrap);
            }
        }

        if (shaders.Running)
        {
            ShaderProgress(g, new Rectangle(268, 208, 362, 60));
            using (Font f = new Font("Segoe UI", 8f))
            using (SolidBrush b = new SolidBrush(Accent))
            {
                g.DrawString(ShaderLeft(), f, b, 268, 276);
            }
        }
        else if (!hasShaders)
        {
            // No Play until the shaders exist: this is the only thing to press,
            // so it is the loudest thing on the page.
            MagentaButton(g, "runShaders", new Rectangle(268, 208, 362, 60), "BUILD SHADERS");
            using (Font f = new Font("Segoe UI", 8f))
            using (SolidBrush b = new SolidBrush(Muted))
            {
                g.DrawString("Press this first: once, a few minutes, then the game starts straight away.", f, b, new RectangleF(268, 276, 368, 16));
            }
        }
        else
        {
            PrimaryButton(g, "playButton", new Rectangle(268, 208, 240, 60), ready ? "PLAY" : "START");
            using (Font f = new Font("Segoe UI", 7.5f))
            using (SolidBrush b = new SolidBrush(Muted))
            {
                g.DrawString(cached == 1 ? "1 shader in the cache" : cached.ToString("N0", CultureInfo.InvariantCulture) + " shaders in the cache", f, b, 268, 276);
            }
        }

        Rectangle c1 = new Rectangle(108, 360, 282, 122);
        Rectangle c2 = new Rectangle(400, 360, 282, 122);
        Rectangle c3 = new Rectangle(692, 360, 284, 122);
        FillCard(g, "cardGame", c1, 14, Hot("cardGame"));
        FillCard(g, "cardGfx", c2, 14, Hot("cardGfx"));
        FillCard(g, "cardStatus", c3, 14, Hot("cardStatus"));

        CardTitle(g, c1, "Game folder");
        CardValue(g, c1, game.Length > 0 ? "Verified" : "Not set yet", game.Length > 0 ? Good : Warn);
        CardNote(g, c1, game.Length > 0 ? ShortPath(game) : "VonsI.cmd asks on the first run too.");
        Action(g, "changeFolder", c1, "Change");

        CardTitle(g, c2, "Graphics");
        CardValue(g, c2, Settings.ShortLevels[Math.Max(0, Math.Min(3, settings.Level))], Ink);
        CardNote(g, c2, settings.CardGb > 0 ? "for a " + settings.CardGb + " GB card" : "standard preset");
        Action(g, "changeGfx", c2, "Change");

        CardTitle(g, c3, "Status");
        CardValue(g, c3, engine.Length > 0 ? "Engine built" : "Builds on first start", engine.Length > 0 ? Good : Warn);
        CardNote(g, c3, Program.CrashLog().Length > 0 ? "A crash log is saved in logs\\" : "Rust and the build tools install themselves.");
        Action(g, "rebuild", c3, "Rebuild");

        using (Font f = new Font("Segoe UI", 7.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("Settings save themselves to data\\launcher.ini  ·  mouse look " + (settings.MouseLook ? "on" : "off"),
                f, b, 112, 546);
        }

        // Drawn last: when it is open it grows down over the cards, so it has
        // to be the one on top.
        QuickPanel(g, new Rectangle(668, 76, 308, quickOpen ? 262 : 148), hasShaders);
    }

    // The settings people change between runs, right where the game starts.
    // The settings people change between runs, right where the game starts.
    void QuickPanel(Graphics g, Rectangle r, bool hasShaders)
    {
        quickRect = r;
        FillCard(g, "quickCard", r, 18, 0f);
        Rectangle head = new Rectangle(r.X + 10, r.Y + 8, r.Width - 20, 34);
        hit["quickHeader"] = head;
        float h = Hot("quickHeader");

        if (h > 0.02f)
        {
            using (GraphicsPath p = Round(head, 10))
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(18 * h), Brand))) g.FillPath(b, p);
        }

        // The little sliders glyph beside the title.
        using (Pen pen = new Pen(Brand, 1.5f))
        {
            g.DrawLine(pen, r.X + 20, r.Y + 19, r.X + 29, r.Y + 19);
            g.DrawLine(pen, r.X + 20, r.Y + 24, r.X + 29, r.Y + 24);
            g.DrawLine(pen, r.X + 20, r.Y + 29, r.X + 29, r.Y + 29);
            using (SolidBrush b = new SolidBrush(Brand))
            {
                g.FillEllipse(b, r.X + 23, r.Y + 17, 4, 4);
                g.FillEllipse(b, r.X + 20, r.Y + 22, 4, 4);
                g.FillEllipse(b, r.X + 24, r.Y + 27, 4, 4);
            }
        }

        using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString("QUICK SETTINGS", f, b, r.X + 38, r.Y + 16);
        }
        using (Pen pen = new Pen(Color.FromArgb(h > 0.5f ? 230 : 150, Ink), 1.6f))
        {
            int cx = r.Right - 28;
            int cy = r.Y + 24;
            if (quickOpen)
            {
                g.DrawLine(pen, cx - 5, cy + 2, cx, cy - 3);
                g.DrawLine(pen, cx, cy - 3, cx + 5, cy + 2);
            }
            else
            {
                g.DrawLine(pen, cx - 5, cy - 3, cx, cy + 2);
                g.DrawLine(pen, cx, cy + 2, cx + 5, cy - 3);
            }
        }

        if (!quickOpen)
        {
            int w = (r.Width - 36 - 10) / 2;
            int x1 = r.X + 18;
            int x2 = x1 + w + 10;
            Chip(g, new Rectangle(x1, r.Y + 50, w, 42), settings.Controls == "pad" ? "Controller" : "Keyboard", 0, Ice);
            Chip(g, new Rectangle(x2, r.Y + 50, w, 42), Settings.ShortLevels[Math.Max(0, Math.Min(3, settings.Level))] + " perf", 1, Brand);
            Chip(g, new Rectangle(x1, r.Y + 98, w, 42), hasShaders ? "Shaders ready" : "No shaders", hasShaders ? 5 : 6, hasShaders ? Good : Warn);
            Chip(g, new Rectangle(x2, r.Y + 98, w, 42), settings.Mode, 2, Ice);
            return;
        }

        int iconX = r.X + 20;
        int labelX = r.X + 48;
        int segX = r.X + 128;
        int segW = r.Right - 18 - segX;
        int rowY = r.Y + 54;

        QuickRow(g, iconX, labelX, rowY, 0, "Controls");
        Segments(g, new Rectangle(segX, rowY - 6, segW, 28), new string[] { "Keyboard", "Controller" }, settings.Controls == "pad" ? 1 : 0, "qs:0:");

        rowY += 38;
        QuickRow(g, iconX, labelX, rowY, 1, "Graphics");
        Segments(g, new Rectangle(segX, rowY - 6, segW, 28), Settings.ShortLevels, Math.Max(0, Math.Min(3, settings.Level)), "qs:1:");

        rowY += 38;
        QuickRow(g, iconX, labelX, rowY, 2, "Resolution");
        Segments(g, new Rectangle(segX, rowY - 6, segW, 28), new string[] { "720p", "1080p", "1440p", "4K" }, Array.IndexOf(Settings.Modes, settings.Mode), "qs:2:");

        rowY += 38;
        QuickRow(g, iconX, labelX, rowY, 3, "Mouse look");
        Segments(g, new Rectangle(segX, rowY - 6, segW, 28), new string[] { "On", "Off" }, settings.MouseLook ? 0 : 1, "qs:3:");

        rowY += 38;
        QuickRow(g, iconX, labelX, rowY, 4, "Invert Y");
        Segments(g, new Rectangle(segX, rowY - 6, segW, 28), new string[] { "On", "Off" }, settings.InvertY ? 0 : 1, "qs:4:");

        using (Pen pen = new Pen(Color.FromArgb(38, Edge), 1f))
        {
            g.DrawLine(pen, r.X + 22, r.Y + 232, r.Right - 22, r.Y + 232);
        }
        SmallLink(g, "allSettings", "All settings", new Rectangle(r.X + 22, r.Y + 238, 100, 20));
    }

    void QuickRow(Graphics g, int iconX, int labelX, int y, int icon, string label)
    {
        QuickIcon(g, new Rectangle(iconX, y - 4, 18, 18), icon);
        using (Font f = new Font("Segoe UI", 8.5f))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(label, f, b, labelX, y);
        }
    }

    // Drawn, not loaded: each row says what it is without a word of English.
    void QuickIcon(Graphics g, Rectangle r, int kind)
    {
        using (Pen pen = new Pen(Color.FromArgb(225, Brand), 1.3f))
        {
            pen.LineJoin = LineJoin.Round;
            if (kind == 0)
            {
                g.DrawRectangle(pen, r.X + 1, r.Y + 5, 16, 9);
                for (int i = 0; i < 4; i++)
                {
                    g.FillRectangle(new SolidBrush(Color.FromArgb(200, Brand)), r.X + 4 + i * 3, r.Y + 8, 2, 2);
                    g.FillRectangle(new SolidBrush(Color.FromArgb(200, Brand)), r.X + 4 + i * 3, r.Y + 11, 2, 2);
                }
            }
            else if (kind == 1)
            {
                g.DrawArc(pen, r.X + 1, r.Y + 3, 16, 16, 190, 160);
                g.DrawLine(pen, r.X + 9, r.Y + 11, r.X + 14, r.Y + 6);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(225, Brand)))
                {
                    g.FillEllipse(b, r.X + 7, r.Y + 9, 4, 4);
                }
            }
            else if (kind == 2)
            {
                g.DrawRectangle(pen, r.X + 1, r.Y + 3, 16, 10);
                g.DrawLine(pen, r.X + 9, r.Y + 13, r.X + 9, r.Y + 16);
                g.DrawLine(pen, r.X + 5, r.Y + 16, r.X + 13, r.Y + 16);
            }
            else if (kind == 3)
            {
                g.DrawRectangle(pen, r.X + 5, r.Y + 2, 8, 14);
                g.DrawLine(pen, r.X + 9, r.Y + 4, r.X + 9, r.Y + 8);
            }
            else if (kind == 5 || kind == 6)
            {
                g.DrawRectangle(pen, r.X + 2, r.Y + 3, 14, 12);
                if (kind == 5)
                {
                    g.DrawLine(pen, r.X + 5, r.Y + 9, r.X + 8, r.Y + 12);
                    g.DrawLine(pen, r.X + 8, r.Y + 12, r.X + 13, r.Y + 6);
                }
            }
            else
            {
                g.DrawLine(pen, r.X + 9, r.Y + 4, r.X + 9, r.Y + 15);
                g.DrawLine(pen, r.X + 9, r.Y + 4, r.X + 6, r.Y + 7);
                g.DrawLine(pen, r.X + 9, r.Y + 4, r.X + 12, r.Y + 7);
                g.DrawLine(pen, r.X + 9, r.Y + 15, r.X + 6, r.Y + 12);
                g.DrawLine(pen, r.X + 9, r.Y + 15, r.X + 12, r.Y + 12);
            }
        }
    }

    void Chip(Graphics g, Rectangle r, string text, int icon, Color dot)
    {
        using (GraphicsPath p = Round(r, 10))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(26, 34, 46, 62))) g.FillPath(b, p);
            using (Pen pen = new Pen(Edge, 1f)) g.DrawPath(pen, p);
        }
        QuickIcon(g, new Rectangle(r.X + 8, r.Y + 12, 18, 18), icon);
        using (Font f = new Font("Segoe UI", 8.5f))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(text, f, b, new RectangleF(r.X + 32, r.Y + (r.Height - 17) / 2f, r.Width - 40, 17), nowrap);
        }
    }

    // One row of choices that press like buttons. The prefix names the ids, so
    // the quick panel and the Setup page can each own their own row.
    void Segments(Graphics g, Rectangle area, string[] labels, int selected, string prefix)
    {
        int gap = 4;
        int w = (area.Width - gap * (labels.Length - 1)) / labels.Length;
        for (int i = 0; i < labels.Length; i++)
        {
            Rectangle r = new Rectangle(area.X + i * (w + gap), area.Y, w, area.Height);
            string id = prefix + i;
            hit[id] = r;
            float h = Hot(id);
            float press = Pressed(id);
            bool on = i == selected;
            Rectangle body = Rectangle.Inflate(r, -(int)Math.Round(press * 2f), -(int)Math.Round(press * 2f));
            using (GraphicsPath p = Round(body, 9))
            {
                if (on)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(body, Accent, BrandDeep, 20f)) g.FillPath(b, p);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(26 + 30 * h - 10 * press), 34, 44, 60))) g.FillPath(b, p);
                }
                using (Pen pen = new Pen(on ? Color.FromArgb(0, 0, 0, 0) : Lerp(Edge, Accent, h), 1f)) g.DrawPath(pen, p);
            }
            using (Font f = new Font("Segoe UI", on ? 8f : 7.8f, on ? FontStyle.Bold : FontStyle.Regular))
            using (SolidBrush b = new SolidBrush(on ? Color.FromArgb(250, 252, 255) : Muted))
            {
                StringFormat c = new StringFormat();
                c.Alignment = StringAlignment.Center;
                c.LineAlignment = StringAlignment.Center;
                c.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(labels[i], f, b, body, c);
            }
        }
    }

   void DrawSettings(Graphics g)
    {
        Rectangle pc = new Rectangle(108, 76, 868, 190);
        FillCard(g, "cardPc", pc, 18, 0f);
        SectionTitle(g, pc, "THIS PC");

        int cw = 402;
        int ch = 66;
        int x1 = pc.X + 24;
        int x2 = x1 + cw + 16;
        int y1 = pc.Y + 40;
        int y2 = y1 + ch + 8;

        SpecCard(g, new Rectangle(x1, y1, cw, ch), 0,
            machine.Ready ? Machine.Short(machine.Cpu, 40) : "Reading this PC…",
            machine.Ready ? (machine.Threads > 0 ? machine.Threads + " threads" : "") : "");
        SpecCard(g, new Rectangle(x2, y1, cw, ch), 1,
            machine.Ready ? Machine.Short(machine.Gpu, 40) : "",
            machine.Vram);
        SpecCard(g, new Rectangle(x1, y2, cw, ch), 2,
            machine.Ram.Replace(" GB RAM", " GB"),
            "System RAM");
        SpecCard(g, new Rectangle(x2, y2, cw, ch), 3,
            machine.Ready ? Machine.Short(machine.Os, 34) : "",
            "Windows");

        Rectangle gfx = new Rectangle(108, 278, 868, 228);
        FillCard(g, "settingsGfx", gfx, 18, 0f);
        SectionTitle(g, gfx, "GRAPHICS");
        GhostButton(g, "autoFit", new Rectangle(gfx.Right - 226, gfx.Y + 10, 194, 28), "AUTO-SET FOR MY CARD");
        // The room's light, in the card's head so no row moves: the engine's
        // stand-in for the indirect light the title's rays would find here.
        using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat right = new StringFormat();
            right.Alignment = StringAlignment.Far;
            right.LineAlignment = StringAlignment.Center;
            right.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString("ROOM LIGHT", f, b, new RectangleF(gfx.Right - 636, gfx.Y + 10, 80, 28), right);
        }
        Segments(g, new Rectangle(gfx.Right - 544, gfx.Y + 12, 300, 24), Settings.LightLabels,
            Math.Max(0, Math.Min(3, settings.Light)), "light:");
        int row = gfx.Y + 50;
        int controlRight = gfx.Right - 252;

        SettingRow(g, gfx, row, "Resolution", "The reported mode and the window; the title draws its own scene size.", false);
        Segments(g, new Rectangle(controlRight, row - 4, 220, 26), Settings.AllModeLabels,
            Math.Max(0, Array.IndexOf(Settings.AllModes, settings.Mode)), "mode:");

        row += 36;
        int presetTargets, presetTextures;
        Settings.Budgets(settings.CardGb, settings.Level, out presetTargets, out presetTextures);
        SettingRow(g, gfx, row, "Card preset", settings.CardGb > 0
            ? presetTargets + " MB for render targets, " + presetTextures + " MB of textures."
            : "Standard: what the engine uses when nothing else is set.", false);
        Segments(g, new Rectangle(controlRight, row - 4, 220, 26), Settings.ShortLevels,
            Math.Max(0, Math.Min(3, settings.Level)), "preset:");
        BudgetBar(g, new Rectangle(controlRight, row + 25, 220, 5), settings.CardGb * 1024, presetTargets, presetTextures);

        row += 36;
        SettingRow(g, gfx, row, "Mouse look", "The mouse steers the camera while the game is focused.", false);
        ToggleSwitch(g, "look", new Rectangle(controlRight, row - 2, 46, 24), lookAt);

        row += 36;
        SettingRow(g, gfx, row, "Invert mouse Y", "Pushing the mouse forward looks up instead of down.", false);
        ToggleSwitch(g, "invert", new Rectangle(controlRight, row - 2, 46, 24), invertAt);

        row += 36;
        SettingRow(g, gfx, row, "Mouse sensitivity", "Multiplying the title's own mouse scale (1.0 is what it ships with).", true);
        SensitivitySlider(g, new Rectangle(controlRight - 34, row + 2, 190, 22), settings.Sensitivity);
        using (Font f = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(settings.Sensitivity.ToString("0.0", CultureInfo.InvariantCulture) + "×", f, b, controlRight + 166, row + 2);
        }

        Rectangle game = new Rectangle(108, 518, 556, 76);
        FillCard(g, "cardFolder", game, 18, Hot("cardFolder"));
        hit["changeFolder2"] = game;
        SectionTitle(g, game, "GAME FOLDER");
        string dir = Program.GameDir();
        using (Font f = new Font("Segoe UI", 9.5f))
        using (SolidBrush b = new SolidBrush(dir.Length > 0 ? Ink : Warn))
        {
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(dir.Length > 0 ? ShortPath(dir) : "Not set: the first start asks for it.", f, b, new RectangleF(game.X + 32, game.Y + 40, game.Width - 190, 20), nowrap);
        }
        GhostButton(g, "changeFolder3", new Rectangle(game.Right - 148, game.Y + 22, 116, 34), "Change");

        // Where a run writes down what it did: the one file to send when the
        // pack misbehaves.
        Rectangle logCard = new Rectangle(680, 518, 296, 76);
        FillCard(g, "cardLogs", logCard, 18, Hot("cardLogs"));
        SectionTitle(g, logCard, "LOGS");
        using (Font f = new Font("Segoe UI", 9f))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(RunLog.Exists() ? "logs\\launcher-log.txt" : "Written on the first start", f, b,
                new RectangleF(logCard.X + 32, logCard.Y + 40, logCard.Width - 150, 20), nowrap);
        }
        GhostButton(g, "logs", new Rectangle(logCard.Right - 106, logCard.Y + 22, 74, 34), "Open");
    }

    // One card per part, with the part's own drawing, like a spec sheet.
    void SpecCard(Graphics g, Rectangle r, int icon, string title, string note)
    {
        FillCard(g, "spec" + icon, r, 12, 0f);
        SpecIcon(g, icon, new Rectangle(r.X + 18, r.Y + 18, 30, 30));

        using (Font f = new Font("Segoe UI Semibold", 11.5f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(title.Length > 0 ? title : "—", f, b, new RectangleF(r.X + 62, r.Y + 12, r.Width - 76, 20), nowrap);
        }

        string label = icon == 0 ? "PROCESSOR" : icon == 1 ? "GRAPHICS" : icon == 2 ? "MEMORY" : "SYSTEM";
        using (Font f = new Font("Segoe UI", 7f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(Space(label) + (note.Length > 0 ? "  /  " + note : ""), f, b,
                new RectangleF(r.X + 62, r.Y + 38, r.Width - 76, 16), nowrap);
        }
    }

    static string Space(string text)
    {
        System.Text.StringBuilder built = new System.Text.StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            if (i > 0) built.Append(' ');
            built.Append(text[i]);
        }
        return built.ToString();
    }

    // Drawn, not loaded: the pack stays one file and nothing has to be found
    // next to it.
    void SpecIcon(Graphics g, int kind, Rectangle r)
    {
        using (Pen pen = new Pen(Color.FromArgb(210, Ink), 1.4f))
        {
            pen.LineJoin = LineJoin.Round;
            if (kind == 0)
            {
                g.DrawRectangle(pen, r.X + 7, r.Y + 7, 16, 16);
                g.DrawRectangle(pen, r.X + 12, r.Y + 12, 6, 6);
                for (int i = 0; i < 3; i++)
                {
                    int at = r.X + 11 + i * 4;
                    g.DrawLine(pen, at, r.Y + 2, at, r.Y + 7);
                    g.DrawLine(pen, at, r.Y + 23, at, r.Y + 28);
                    int down = r.Y + 11 + i * 4;
                    g.DrawLine(pen, r.X + 2, down, r.X + 7, down);
                    g.DrawLine(pen, r.X + 23, down, r.X + 28, down);
                }
            }
            else if (kind == 1)
            {
                g.DrawRectangle(pen, r.X + 3, r.Y + 6, 24, 16);
                g.DrawLine(pen, r.X + 15, r.Y + 22, r.X + 15, r.Y + 26);
                g.DrawLine(pen, r.X + 9, r.Y + 26, r.X + 21, r.Y + 26);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(120, Brand)))
                {
                    g.FillRectangle(b, r.X + 7, r.Y + 10, 16, 8);
                }
            }
            else if (kind == 2)
            {
                g.DrawRectangle(pen, r.X + 4, r.Y + 9, 22, 12);
                g.DrawLine(pen, r.X + 8, r.Y + 21, r.X + 8, r.Y + 24);
                g.DrawLine(pen, r.X + 22, r.Y + 21, r.X + 22, r.Y + 24);
                for (int i = 0; i < 4; i++)
                {
                    int at = r.X + 8 + i * 5;
                    g.DrawLine(pen, at, r.Y + 12, at, r.Y + 18);
                }
            }
            else
            {
                g.DrawArc(pen, r.X + 5, r.Y + 4, 20, 20, 160, 250);
                g.DrawLine(pen, r.X + 15, r.Y + 14, r.X + 22, r.Y + 8);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(210, Ink)))
                {
                    g.FillEllipse(b, r.X + 13, r.Y + 12, 4, 4);
                }
            }
        }
    }

    // A switch with a knob that slides, so turning something on is seen and not
    // only read.
    void ToggleSwitch(Graphics g, string id, Rectangle r, float on)
    {
        hit[id] = r;
        float h = Hot(id);
        float press = Pressed(id);
        Rectangle body = Rectangle.Inflate(r, -(int)Math.Round(press * 1f), -(int)Math.Round(press * 1f));
        using (GraphicsPath p = Round(body, body.Height / 2))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(38, 46, 60))) g.FillPath(b, p);
            int lit = (int)(120 * Math.Max(0f, Math.Min(1f, on)));
            if (lit > 0)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(lit, Brand))) g.FillPath(b, p);
            using (Pen pen = new Pen(Lerp(Edge, Brand, on), 1f)) g.DrawPath(pen, p);
        }
        int d = body.Height - 6;
        int x = body.X + 3 + (int)Math.Round((body.Width - 6 - d) * Math.Max(0f, Math.Min(1f, on)));
        using (SolidBrush b = new SolidBrush(Color.FromArgb(246, 249, 255))) g.FillEllipse(b, x, body.Y + 3, d, d);
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Lerp(Muted, Ink, Math.Max(on, h))))
        {
            g.DrawString(on > 0.5f ? "On" : "Off", f, b, body.Right + 10, body.Y + (body.Height - 15) / 2f);
        }
    }

    // The value is the title's own mouse scale, 0.4 to 2.0.
    void SensitivitySlider(Graphics g, Rectangle r, double value)
    {
        hit["sens"] = r;
        sensRect = r;
        int cy = r.Y + r.Height / 2;
        using (Pen pen = new Pen(Color.FromArgb(44, Edge), 6f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            g.DrawLine(pen, r.X + 7, cy, r.Right - 7, cy);
        }
        double frac = Math.Max(0.0, Math.Min(1.0, (value - 0.4) / 1.6));
        int at = r.X + 7 + (int)Math.Round((r.Width - 14) * frac);
        using (Pen pen = new Pen(Lerp(Accent, Brand, (float)frac), 6f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            g.DrawLine(pen, r.X + 7, cy, at, cy);
        }
        float h = Hot("sens");
        using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 246, 255))) g.FillEllipse(b, at - 7, cy - 7, 14, 14);
        using (Pen pen = new Pen(Lerp(Accent, Color.White, h), 2f)) g.DrawEllipse(pen, at - 7, cy - 7, 14, 14);
    }

    void SetSensitivity(int x)
    {
        if (sensRect.Width <= 14) return;
        double frac = (x - (sensRect.X + 7)) / (double)(sensRect.Width - 14);
        frac = Math.Max(0.0, Math.Min(1.0, frac));
        double value = Math.Round((0.4 + frac * 1.6) * 10.0) / 10.0;
        if (value < 0.4) value = 0.4;
        if (value > 2.0) value = 2.0;
        if (Math.Abs(value - settings.Sensitivity) < 0.001) return;
        settings.Sensitivity = value;
        SaveAndRefresh();
    }

    // What the preset actually does to the card: how much of it goes to render
    // targets, how much to textures, and the rest is left alone. The bars slide
    // to their new shares instead of jumping straight there.
    void BudgetBar(Graphics g, Rectangle r, int cardMb, int targets, int textures)
    {
        barWantTarget = cardMb > 0 ? Math.Min(1f, targets / (float)cardMb) : 0f;
        barWantTexture = cardMb > 0 ? Math.Min(1f - barWantTarget, textures / (float)cardMb) : 0f;

        using (GraphicsPath p = Round(r, 2))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 34, 44, 60))) g.FillPath(b, p);

        GraphicsState state = g.Save();
        using (GraphicsPath clip = Round(r, 2)) g.SetClip(clip);
        int w1 = (int)Math.Round(r.Width * Math.Max(0f, Math.Min(1f, barTarget)));
        int w2 = (int)Math.Round(r.Width * Math.Max(0f, Math.Min(1f, barTexture)));
        if (w1 > 0)
            using (SolidBrush b = new SolidBrush(Accent)) g.FillRectangle(b, r.X, r.Y, w1, r.Height);
        if (w2 > 0)
            using (SolidBrush b = new SolidBrush(Brand)) g.FillRectangle(b, r.X + w1, r.Y, Math.Min(w2, r.Width - w1), r.Height);
        g.Restore(state);
    }

    void SettingRow(Graphics g, Rectangle card, int y, string label, string note, bool last)
    {
        using (Font f = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString(label, f, b, card.X + 32, y - 2);
        }
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(note, f, b, new RectangleF(card.X + 32, y + 15, 520, 16), nowrap);
        }
        if (!last)
        {
            using (Pen pen = new Pen(Color.FromArgb(40, Edge), 1f))
            {
                g.DrawLine(pen, card.X + 32, y + 33, card.Right - 32, y + 33);
            }
        }
    }

    // A bar that answers the only question worth asking: how long is left.
    void ShaderProgress(Graphics g, Rectangle r)
    {
        int done = shaders.Done;
        int total = shaders.Total > 0 ? shaders.Total : ShaderRunner.Baseline();
        if (done > total) total = done;
        float frac = total > 0 ? Math.Min(1f, (float)done / total) : 0f;

        using (GraphicsPath p = Round(r, 10))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(34, 44, 60))) g.FillPath(b, p);
        if (frac > 0.004f)
        {
            int w = Math.Max(r.Height, (int)(r.Width * frac));
            using (GraphicsPath p = Round(new Rectangle(r.X, r.Y, w, r.Height), 10))
            using (LinearGradientBrush b = new LinearGradientBrush(r, Accent, BrandDeep, 15f)) g.FillPath(b, p);
        }
        using (Pen pen = new Pen(Color.FromArgb(90, Brand), 1f))
        {
            using (GraphicsPath p = Round(r, 10)) g.DrawPath(pen, p);
        }

        string label = done > 0
            ? done.ToString("N0", CultureInfo.InvariantCulture) + " / " + total.ToString("N0", CultureInfo.InvariantCulture)
            : "STARTING…";
        using (Font f = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(250, 252, 255)))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString(label, f, b, r, c);
        }
    }

    string ShaderLeft()
    {
        int done = shaders.Done;
        int total = shaders.Total > 0 ? shaders.Total : ShaderRunner.Baseline();
        if (done > total) total = done;
        if (done <= 0 || shaders.Seconds <= 0) return "Starting the engine…";
        double left = total > done ? (total - done) * (double)shaders.Seconds / done : 0;
        string passed = Clock(shaders.Seconds) + " passed";
        return left >= 1 ? "about " + Clock(left) + " left  ·  " + passed : "almost there  ·  " + passed;
    }

    static string Clock(double seconds)
    {
        int whole = (int)Math.Round(seconds);
        if (whole < 60) return whole + " s";
        return (whole / 60) + ":" + (whole % 60).ToString("00", CultureInfo.InvariantCulture);
    }

    void DrawAbout(Graphics g)
    {
        string discord = DiscordInvite();

        Rectangle head = new Rectangle(108, 76, 868, 116);
        FillCard(g, "cardAbout", head, 18, 0f);
        Rectangle tile = new Rectangle(132, 92, 84, 84);
        using (GraphicsPath p = Round(tile, 14))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(13, 18, 24))) g.FillPath(b, p);
            using (Pen pen = new Pen(Color.FromArgb(110, Brand), 1.2f)) g.DrawPath(pen, p);
        }
        DrawMonogram(g, new Rectangle(tile.X + 12, tile.Y + 12, 60, 60));
        using (Font f = new Font("Segoe UI Semibold", 19f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString("VonsI", f, b, 236, 90);
        }
        using (Font f = new Font("Segoe UI", 7.5f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Brand))
        {
            g.DrawString("M A D E   B Y   T H E - F O N S O - B L O S S", f, b, 238, 126);
        }
        using (Font f = new Font("Segoe UI", 8.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            g.DrawString("Project 6 on a PC  ·  version " + Program.AppVersion, f, b, 238, 148);
        }

        GhostButton(g, "openGithub", new Rectangle(head.Right - 164, head.Y + 30, 136, 34), "GitHub");
        if (discord.Length > 0)
        {
            PrimaryButton(g, "openDiscord", new Rectangle(head.Right - 164, head.Y + 70, 136, 34), "Discord");
        }

        Rectangle pack = new Rectangle(108, 204, 868, 84);
        FillCard(g, "cardPack", pack, 18, 0f);
        SectionTitle(g, pack, "ABOUT THIS PACK");
        using (Font f = new Font("Segoe UI", 9.5f))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString("Made for everyone, and free to play.", f, b, pack.X + 32, pack.Y + 48);
        }
        Rectangle made = new Rectangle(108, 300, 868, 76);
        FillCard(g, "cardMade", made, 18, 0f);
        SectionTitle(g, made, "MADE BY");
        using (Font f = new Font("Segoe UI Semibold", 12.5f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            g.DrawString("The-fonso-bloss", f, b, made.X + 32, made.Y + 40);
        }
        string notes = AboutNotes();
        if (notes.Length > 0)
        {
            using (Font f = new Font("Segoe UI", 8.2f))
            using (SolidBrush b = new SolidBrush(Muted))
            {
                StringFormat nowrap = new StringFormat();
                nowrap.Trimming = StringTrimming.EllipsisCharacter;
                nowrap.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(notes, f, b, new RectangleF(made.X + 32, made.Y + 78, made.Width - 64, 16), nowrap);
            }
        }

        Rectangle up = new Rectangle(108, 396, 868, 92);
        FillCard(g, "cardUpdate", up, 18, Hot("cardUpdate"));
        SectionTitle(g, up, "UPDATES");
        using (Font f = new Font("Segoe UI", 8.5f))
        using (SolidBrush b = new SolidBrush(updates.State == "available" ? Ink : Muted))
        {
            g.DrawString(updates.Message, f, b, new RectangleF(up.X + 32, up.Y + 46, updates.State == "available" ? 420 : 600, 20));
        }
        // The pill in the header is easy to miss if you came here looking for
        // the update, so the same install sits on this card as well.
        if (updates.State == "available")
        {
            GhostButton(g, "checkUpdate", new Rectangle(up.Right - 330, up.Y + 30, 126, 32), "Check again");
            PrimaryButton(g, "installUpdate", new Rectangle(up.Right - 190, up.Y + 30, 158, 32), "INSTALL");
        }
        else
        {
            GhostButton(g, "checkUpdate", new Rectangle(up.Right - 158, up.Y + 30, 126, 32), "Check again");
        }
    }

    // A line in about.txt like  discord: https://discord.gg/xxxx  becomes the
    // page's Join button, so the invite lives in a text file, not in the exe.
    static string DiscordInvite()
    {
        foreach (string line in AboutLines())
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("#")) continue;
            int colon = trimmed.IndexOf(':');
            if (colon <= 0) continue;
            string key = trimmed.Substring(0, colon).Trim().ToLowerInvariant();
            if (key != "discord" && key != "discord invite" && key != "invite") continue;
            string url = trimmed.Substring(colon + 1).Trim();
            if (url.StartsWith("http://") || url.StartsWith("https://")) return url;
        }
        return "";
    }

    static string[] AboutLines()
    {
        try
        {
            string file = Path.Combine(Program.Root, "about.txt");
            if (!File.Exists(file)) return new string[0];
            return File.ReadAllText(file).Replace("\r", "").Split('\n');
        }
        catch { return new string[0]; }
    }

    static string AboutNotes()
    {
        System.Text.StringBuilder built = new System.Text.StringBuilder();
        foreach (string line in AboutLines())
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("#")) continue;
            int colon = trimmed.IndexOf(':');
            if (colon > 0)
            {
                string key = trimmed.Substring(0, colon).Trim().ToLowerInvariant();
                if (key == "discord" || key == "discord invite" || key == "invite") continue;
            }
            if (built.Length > 0) built.Append("  ·  ");
            built.Append(trimmed);
        }
        string text = built.ToString();
        return text.Length > 190 ? text.Substring(0, 189) + "…" : text;
    }

    // ---- small drawing helpers ------------------------------------------

    void Place(Control c, int x, int y, int w, int h)
    {
        c.Location = new Point(x, y);
        c.Size = new Size(w, h);
    }

    void FillCard(Graphics g, string id, Rectangle r, int radius, float h)
    {
        hit[id] = r;
        Color fill = Lerp(Card, CardHot, h);
        using (GraphicsPath p = Round(r, radius))
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
            using (Pen pen = new Pen(Lerp(Edge, Color.FromArgb(120, Brand), h), 1f)) g.DrawPath(pen, p);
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
        using (Font f = new Font("Segoe UI Semibold", 12.5f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(colour))
        {
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(text, f, b, new RectangleF(card.X + 20, card.Y + 34, card.Width - 116, 26), nowrap);
        }
    }

    void CardNote(Graphics g, Rectangle card, string text)
    {
        using (Font f = new Font("Segoe UI", 7.5f))
        using (SolidBrush b = new SolidBrush(Muted))
        {
            StringFormat nowrap = new StringFormat();
            nowrap.Trimming = StringTrimming.EllipsisCharacter;
            nowrap.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(text, f, b, new RectangleF(card.X + 20, card.Y + 62, card.Width - 40, 16), nowrap);
        }
    }

    void Action(Graphics g, string id, Rectangle card, string text)
    {
        Rectangle r = new Rectangle(card.Right - 92, card.Y + 32, 74, 24);
        hit[id] = r;
        float h = Hot(id);
        float press = Pressed(id);
        Rectangle body = Rectangle.Inflate(r, -(int)Math.Round(press * 1.5f), -(int)Math.Round(press * 1.5f));
        using (GraphicsPath p = Round(body, 9))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(h > 0f ? (int)(28 + 60 * h - 14 * press) : 22, Brand))) g.FillPath(b, p);
            using (Pen pen = new Pen(Color.FromArgb(70 + (int)(120 * h), Brand), 1f)) g.DrawPath(pen, p);
        }
        using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString(text, f, b, body, c);
        }
    }

    void SmallLink(Graphics g, string id, string text, Rectangle r)
    {
        hit[id] = r;
        float h = Hot(id);
        using (Font f = new Font("Segoe UI", 8f))
        using (SolidBrush b = new SolidBrush(Lerp(Muted, Ink, h)))
        {
            g.DrawString(text, f, b, r.X, r.Y + 2);
        }
        using (Pen pen = new Pen(Lerp(Color.FromArgb(60, Muted), Ink, h), 1f))
        {
            g.DrawLine(pen, r.X, r.Bottom, r.X + r.Width - 12, r.Bottom);
        }
    }

    // The icon's magenta, so the one button that must be pressed first cannot be
    // mistaken for the blue Play that comes after it.
    void MagentaButton(Graphics g, string id, Rectangle r, string text)
    {
        hit[id] = r;
        float h = Hot(id);
        float press = Pressed(id);
        Rectangle body = Rectangle.Inflate(r, -(int)Math.Round(press * 2f), -(int)Math.Round(press * 2f));
        using (GraphicsPath p = Round(Rectangle.Inflate(body, 3, 3), 14))
        using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(32 + 52 * h - 20 * press), Brand)))
        {
            g.FillPath(b, p);
        }
        using (GraphicsPath p = Round(body, 12))
        using (LinearGradientBrush b = new LinearGradientBrush(body, Lerp(Brand, Color.White, h * 0.16f), BrandDeep, 20f))
        {
            g.FillPath(b, p);
        }
        using (Font f = new Font("Segoe UI Semibold", 13f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(253, 248, 255)))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString(text, f, b, body, c);
        }
    }

    void PrimaryButton(Graphics g, string id, Rectangle r, string text, bool enabled = true)
    {
        if (enabled) hit[id] = r;
        float h = enabled ? Hot(id) : 0f;
        if (!enabled)
        {
            using (GraphicsPath p = Round(r, 12))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 42, 56))) g.FillPath(b, p);
            using (Font f = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(110, 126, 142)))
            {
                StringFormat c = new StringFormat();
                c.Alignment = StringAlignment.Center;
                c.LineAlignment = StringAlignment.Center;
                g.DrawString("▶  " + text, f, b, r, c);
            }
            return;
        }
        float press = Pressed(id);
        Rectangle body = Rectangle.Inflate(r, -(int)Math.Round(press * 2f), -(int)Math.Round(press * 2f));
        Rectangle glowRect = Rectangle.Inflate(body, 3, 3);
        using (GraphicsPath p = Round(glowRect, 14))
        using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(26 + 40 * h - 16 * press), Brand)))
        {
            g.FillPath(b, p);
        }
        using (GraphicsPath p = Round(body, 12))
        using (LinearGradientBrush b = new LinearGradientBrush(body,
            Lerp(Accent, Color.White, h * 0.18f), Lerp(BrandDeep, Accent, h * 0.5f), 20f))
        {
            g.FillPath(b, p);
        }
        using (Font f = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Color.FromArgb(250, 251, 255)))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString("▶  " + text, f, b, body, c);
        }
    }

    void GhostButton(Graphics g, string id, Rectangle r, string text)
    {
        hit[id] = r;
        float h = Hot(id);
        float press = Pressed(id);
        Rectangle body = Rectangle.Inflate(r, -(int)Math.Round(press * 1.5f), -(int)Math.Round(press * 1.5f));
        using (GraphicsPath p = Round(body, 10))
        {
            using (SolidBrush b = new SolidBrush(Lerp(Color.FromArgb(24, 32, 42), Color.FromArgb(38, 50, 64), h - press * 0.5f))) g.FillPath(b, p);
            using (Pen pen = new Pen(Lerp(Edge, Accent, h), 1f)) g.DrawPath(pen, p);
        }
        using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(Ink))
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center;
            c.LineAlignment = StringAlignment.Center;
            g.DrawString(text, f, b, body, c);
        }
    }

    void Nav(Graphics g, string id, string glyph, Rectangle r, bool accent)
    {
        hit[id] = r;
        float h = Hot(id);
        Color c = accent ? Accent : Lerp(Muted, Ink, h);
        using (Font f = new Font("Segoe UI", 11f))
        using (SolidBrush b = new SolidBrush(c))
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            g.DrawString(glyph, f, b, r, sf);
        }
    }

    // The monogram is measured, then drawn at the size that fits the tile, so
    // it never gets clipped and its edges stay smooth (the icon file is 32px
    // and turns to mush when it is stretched).
    void DrawMonogram(Graphics g, Rectangle r)
    {
        Bitmap art = MonogramArt();
        if (art != null) g.DrawImage(art, r);
    }

    static Bitmap monogram;
    static bool monogramTried;

    // Measured and rendered once, then reused. Doing it per frame — 512 pixels
    // of text, scaled down — was most of what made a repaint slow.
    static Bitmap MonogramArt()
    {
        if (monogramTried) return monogram;
        monogramTried = true;
        const int Size = 512; // drawn big, then scaled down: clean edges
        Bitmap art = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
        using (Graphics ga = Graphics.FromImage(art))
        {
            ga.SmoothingMode = SmoothingMode.AntiAlias;
            ga.TextRenderingHint = TextRenderingHint.AntiAlias;
            ga.Clear(Color.Transparent);

            using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            using (Font probe = new Font("Segoe UI Semibold", 100f, FontStyle.Bold, GraphicsUnit.Point))
            {
                SizeF measured = ga.MeasureString("VI", probe, PointF.Empty, sf);
                if (measured.Width <= 0f || measured.Height <= 0f)
                {
                    art.Dispose();
                    return null;
                }

                float scale = Math.Min(Size * 0.78f / measured.Width, Size * 0.62f / measured.Height);
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                RectangleF box = new RectangleF(0, 0, Size, Size);

                using (Font fitted = new Font("Segoe UI Semibold", 100f * scale, FontStyle.Bold, GraphicsUnit.Point))
                {
                    using (SolidBrush shadow = new SolidBrush(Color.FromArgb(140, BrandDeep)))
                    {
                        RectangleF shifted = new RectangleF(0, Size * 0.025f, Size, Size);
                        ga.DrawString("VI", fitted, shadow, shifted, sf);
                    }
                    using (LinearGradientBrush fill = new LinearGradientBrush(box, Brand, BrandDeep, 55f))
                    {
                        ga.DrawString("VI", fitted, fill, box, sf);
                    }
                }
            }
        }
        monogram = art;
        return monogram;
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

    static Color Lerp(Color a, Color b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    static string ShortPath(string path)
    {
        if (path.Length <= 34) return path;
        return "…" + path.Substring(path.Length - 33);
    }

    // ---- interaction ---------------------------------------------------

    internal void ForcePaint()
    {
        using (Bitmap b = new Bitmap(Width, Height)) DrawToBitmap(b, new Rectangle(0, 0, Width, Height));
    }

    internal void OpenQuick() { quickOpen = true; }

    internal bool QuickOpenState() { return quickOpen; }
    internal string QuickRectState() { return quickRect.ToString(); }
    internal string SettingsState()
    {
        return "controls=" + settings.Controls + " level=" + settings.Level + " mode=" + settings.Mode
            + " look=" + settings.MouseLook + " invert=" + settings.InvertY
            + " sens=" + settings.Sensitivity.ToString("0.0", CultureInfo.InvariantCulture)
            + " light=" + settings.Light + " (" + Settings.LightNumbers(settings.Light) + ")";
    }

    internal string ClickOn(string id)
    {
        Rectangle r;
        if (!hit.TryGetValue(id, out r)) return id + ": no rectangle (not drawn on this page)";
        if (id == "changeFolder" || id == "changeFolder2" || id == "changeFolder3")
            return id + ": rectangle " + r + " (the folder dialog is skipped in this test)";
        Point p = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        string before = page;
        OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0));
        string captured = pressId;
        string under = HitAt(p);
        OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0));
        return id + ": clicked " + p + ", pressed=\"" + captured + "\", under=\"" + under + "\", page " + before + " -> " + page;
    }

    internal bool SettingsControlsVisible()
    {
        return hit.ContainsKey("preset:3") && hit.ContainsKey("mode:4")
            && hit.ContainsKey("look") && hit.ContainsKey("invert") && hit.ContainsKey("sens")
            && hit.ContainsKey("light:3");
    }

    internal string HitList()
    {
        StringBuilder text = new StringBuilder();
        foreach (KeyValuePair<string, Rectangle> pair in hit)
        {
            if (text.Length > 0) text.Append(", ");
            text.Append(pair.Key);
        }
        return text.ToString();
    }

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    // The smallest rectangle under the pointer wins. Without this a card is
    // found before the button drawn on top of it, and the button does nothing.
    string HitAt(Point p)
    {
        // The panel floats over the cards while it is open, so it answers
        // first and nothing underneath it can be pressed by mistake.
        if (page == "play" && quickRect.Contains(p))
        {
            // Closed, the whole card is the button that opens it.
            if (!quickOpen) return "quickHeader";

            string inside = "";
            int closest = int.MaxValue;
            foreach (KeyValuePair<string, Rectangle> pair in hit)
            {
                if (!pair.Value.Contains(p)) continue;
                if (pair.Key != "quickCard" && pair.Key != "quickHeader" && pair.Key != "allSettings" && !pair.Key.StartsWith("qs:")) continue;
                int size = pair.Value.Width * pair.Value.Height;
                if (size < closest)
                {
                    closest = size;
                    inside = pair.Key;
                }
            }
            return inside;
        }

        string best = "";
        int bestArea = int.MaxValue;
        foreach (KeyValuePair<string, Rectangle> pair in hit)
        {
            if (!pair.Value.Contains(p)) continue;
            int area = pair.Value.Width * pair.Value.Height;
            if (area < bestArea)
            {
                bestArea = area;
                best = pair.Key;
            }
        }
        return best;
    }

    // Everything the window draws as a control. The quick settings panel used
    // to be missing from this list, so pressing its buttons did nothing.
    static bool Actionable(string id)
    {
        if (id.Length == 0) return false;
        if (id.StartsWith("qs:") || id.StartsWith("mode:") || id.StartsWith("preset:") || id.StartsWith("light:")) return true;
        return id == "quickHeader" || id == "allSettings"
            || id == "play" || id == "setup" || id == "about" || id == "back" || id == "playButton"
            || id == "rebuild" || id == "logs" || id == "changeFolder" || id == "changeFolder2"
            || id == "changeFolder3" || id == "changeGfx" || id == "changeGfx2" || id == "min" || id == "close"
            || id == "runShaders" || id == "stopShaders" || id == "openCache" || id == "autoFit"
            || id == "look" || id == "invert"
            || id == "checkUpdate" || id == "installUpdate" || id == "openGithub" || id == "openDiscord";
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (SettleForShot) return;
        if (sensDrag) SetSensitivity(e.Location.X);
        glowTarget = new PointF(e.Location.X, e.Location.Y);
        string id = HitAt(e.Location);
        if (id != hoverId)
        {
            hoverId = id;
            Cursor = Actionable(id) ? Cursors.Hand : Cursors.Default;
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hoverId = "";
        Cursor = Cursors.Default;
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && e.Y <= 56 && HitAt(e.Location).Length == 0)
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0);
            return;
        }
        pressId = HitAt(e.Location);
        if (e.Button == MouseButtons.Left && pressId == "sens") { sensDrag = true; SetSensitivity(e.X); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        string id = pressId;
        pressId = "";
        sensDrag = false;
        if (e.Button == MouseButtons.Left && id.Length > 0 && id == HitAt(e.Location) && Actionable(id)) Act(id);
        base.OnMouseUp(e);
    }

    void Act(string id)
    {
        if (id == "close") { Close(); return; }
        if (id == "min") { WindowState = FormWindowState.Minimized; return; }
        if (id == "play") { if (page != "play") SetPage("play"); return; }
        if (id == "setup") { if (page != "settings") SetPage("settings"); return; }
        if (id == "back") { SetPage("play"); return; }
        if (id == "playButton") { Launch(); return; }
        if (id == "rebuild") { Rebuild(); return; }
        if (id == "logs") { OpenLogs(); return; }
        if (id == "changeGfx" || id == "changeGfx2") { SetPage("settings"); return; }
        if (id == "changeFolder" || id == "changeFolder2" || id == "changeFolder3") { PickFolder(); return; }
        if (id == "about") { if (page != "about") SetPage("about"); return; }
        if (id == "openGithub") { OpenLink("https://github.com/The-fonso-bloss/Project6-VonsI"); return; }
        if (id == "openDiscord") { OpenLink(DiscordInvite()); return; }
        if (id == "autoFit") { AutoFit(true); return; }
        if (id == "look") { settings.MouseLook = !settings.MouseLook; SaveAndRefresh(); return; }
        if (id == "invert") { settings.InvertY = !settings.InvertY; SaveAndRefresh(); return; }
        if (id == "quickHeader") { quickOpen = !quickOpen; Invalidate(); return; }
        if (id == "allSettings") { SetPage("settings"); return; }
        if (id.StartsWith("qs:"))
        {
            string[] bits = id.Split(':');
            int row, pick;
            if (bits.Length == 3 && int.TryParse(bits[1], out row) && int.TryParse(bits[2], out pick))
            {
                if (row == 0) settings.Controls = pick == 1 ? "pad" : "keyboard";
                else if (row == 1 && pick >= 0 && pick < Settings.ShortLevels.Length) settings.Level = pick;
                else if (row == 2 && pick >= 0 && pick < Settings.Modes.Length) settings.Mode = Settings.Modes[pick];
                else if (row == 3) settings.MouseLook = pick == 0;
                else if (row == 4) settings.InvertY = pick == 0;
            }
            SaveAndRefresh();
            return;
        }
        if (id.StartsWith("light:"))
        {
            int pick;
            if (int.TryParse(id.Substring("light:".Length), out pick) && pick >= 0 && pick < Settings.LightLabels.Length)
            {
                settings.Light = pick;
                statusNote = "Room light: " + Settings.LightLabels[pick] + ". Start the game again to see it.";
                RunLog.Write("room light  -  " + Settings.LightLabels[pick] + ": " + Settings.LightNumbers(pick));
            }
            SaveAndRefresh();
            return;
        }
        if (id.StartsWith("mode:") || id.StartsWith("preset:"))
        {
            int pick;
            if (int.TryParse(id.Substring(id.IndexOf(':') + 1), out pick))
            {
                if (id.StartsWith("mode:") && pick >= 0 && pick < Settings.AllModes.Length) settings.Mode = Settings.AllModes[pick];
                else if (id.StartsWith("preset:") && pick >= 0 && pick < Settings.ShortLevels.Length) settings.Level = pick;
            }
            SaveAndRefresh();
            return;
        }
        if (id == "runShaders") { RunShaders(); return; }
        if (id == "stopShaders") { shaders.Stop(); return; }
        if (id == "openCache") { OpenCache(); return; }
        if (id == "installUpdate") { InstallUpdate(); return; }
        if (id == "checkUpdate") { updates.State = "checking"; updates.Message = "Checking for updates…"; updates.CheckAsync(); Invalidate(); return; }
    }

    void PickFolder()
    {
        statusNote = "";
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
            RunLog.Write("game folder set  -  " + dir);
            statusNote = "Game folder saved: " + dir;
            Invalidate();
        }
    }

    void Launch()
    {
        SaveAndRefresh();
        RunLog.Write("play pressed  -  " + settings.Summary() + "  -  " + settings.Controls);
        Start("");
    }

    void RunShaders()
    {
        string engine = Program.EngineExe();
        string game = Program.GameDir();
        if (engine.Length == 0 || game.Length == 0)
        {
            RunLog.Write("shaders: not started  -  engine " + (engine.Length > 0 ? "yes" : "missing")
                + ", game " + (game.Length > 0 ? game : "missing"));
            Invalidate();
            return;
        }
        RunLog.Write("shaders: translating " + game);
        shaders.Start(engine, game);
        Invalidate();
    }

    void OpenLink(string url)
    {
        if (url.Length == 0) return;
        try { Process.Start(url); }
        catch
        {
            try { Process.Start("cmd.exe", "/c start \"\" \"" + url + "\""); }
            catch (Exception ex) { statusNote = "Could not open the link: " + ex.Message; Invalidate(); }
        }
    }

    void OpenCache()
    {
        string dir = Path.Combine(Program.Root, Path.Combine("cache", "shaders"));
        Directory.CreateDirectory(dir);
        try { Process.Start("explorer.exe", "\"" + dir + "\""); }
        catch (Exception ex) { statusNote = "Could not open the folder: " + ex.Message; Invalidate(); }
    }

    string CacheInfo()
    {
        string dir = Path.Combine(Program.Root, Path.Combine("cache", "shaders"));
        if (!Directory.Exists(dir)) return "Cache: empty, nothing translated yet.";
        try
        {
            string[] files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
            long bytes = 0;
            foreach (string file in files)
            {
                try { bytes += new FileInfo(file).Length; } catch { }
            }
            if (files.Length == 0) return "Cache: empty, nothing translated yet.";
            return "Cache: " + files.Length + " files, " + (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB in cache\\shaders";
        }
        catch (Exception ex)
        {
            return "Cache: cannot read it (" + ex.Message + ")";
        }
    }

    void InstallUpdate()
    {
        if (updates.AssetUrl.Length == 0) return;
        string url = updates.AssetUrl;
        string tag = updates.Tag;
        statusNote = "Downloading " + tag + "…";
        Invalidate();
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            string file = Path.Combine(Path.GetTempPath(), "VonsI-Setup-" + tag + ".exe");
            string problem = null;
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                using (System.Net.WebClient client = new System.Net.WebClient())
                {
                    client.Headers["User-Agent"] = "VonsI/" + Program.AppVersion;
                    client.DownloadFile(url, file);
                }
            }
            catch (Exception ex) { problem = ex.Message; }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (problem != null) { statusNote = "Could not download the update: " + problem; Invalidate(); return; }
                    // The window has to be gone before the installer replaces
                    // the files it is running from, so it waits three seconds.
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe",
                        "/c timeout /t 3 >nul & start \"\" \"" + file + "\"");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    Process.Start(psi);
                    Close();
                }));
            }
            catch { }
        });
    }

    bool fitted;
    bool quickOpen;
    Rectangle quickRect;

    void OnMachineChanged()
    {
        if (machine.Ready && !fitted)
        {
            fitted = true;
            // A screenshot or a hit test is not a start someone would send.
            if (!SettleForShot)
            {
                RunLog.Write("pc  -  " + machine.Cpu + "  -  " + machine.Gpu + "  -  " + machine.Vram
                    + "  -  " + machine.Ram + "  -  " + machine.Os + "  -  " + machine.Threads + " threads");
            }
            AutoFit(true);
        }
        OnUpdatesChanged();
    }

    // The card names its own budget: 3 GB gets 768 MB for targets and 600 MB of
    // textures, 4 GB gets 1024 and 800, 8 GB gets 2048 and 1600, and so on.
    void AutoFit(bool announce)
    {
        if (machine.VramGb <= 0) return;
        bool changed = settings.CardGb != machine.VramGb;
        settings.CardGb = machine.VramGb;
        int targets, textures;
        Settings.Budgets(settings.CardGb, settings.Level, out targets, out textures);
        if (changed)
        {
            try { settings.Save(); }
            catch { }
        }
        ApplyToControls();
        if (announce && changed)
        {
            statusNote = "Set for your " + settings.CardGb + " GB card: " + targets + " MB for render targets, " + textures + " MB of textures.";
        }
        Invalidate();
    }

    void OnUpdatesChanged()
    {
        try
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Invalidate));
        }
        catch { }
    }

    // Counting thirty thousand files cannot happen once per frame: the answer
    // is kept for a few seconds, and thrown away when a translation stops.
    int CacheFiles()
    {
        if (cachedFiles >= 0 && (DateTime.Now - cachedFilesAt).TotalSeconds < 5.0) return cachedFiles;
        string dir = Path.Combine(Program.Root, Path.Combine("cache", "shaders"));
        int found = 0;
        if (Directory.Exists(dir))
        {
            try { found = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length; }
            catch { found = 0; }
        }
        cachedFiles = found;
        cachedFilesAt = DateTime.Now;
        return found;
    }

    string LastShaderLine()
    {
        List<string> lines;
        lock (shaders) { lines = new List<string>(shaders.Lines); }
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            string line = lines[i].Trim();
            if (line.Length > 0) return line.Length > 96 ? line.Substring(0, 95) + "…" : line;
        }
        return "";
    }

    void OnShadersChanged()
    {
        if (!shaders.Running) cachedFiles = -1;
        try
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Invalidate));
        }
        catch { }
    }

    void Rebuild()
    {
        SaveAndRefresh();
        RunLog.Write("rebuild pressed");
        Start("--build");
    }

    // Opens the file itself, selected in Explorer, so its place on the device
    // is shown rather than described.
    void OpenLogs()
    {
        RunLog.Write("logs opened from the Setup page");
        try { Directory.CreateDirectory(RunLog.Dir()); } catch { }
        try
        {
            if (RunLog.Exists()) Process.Start("explorer.exe", "/select,\"" + RunLog.FilePath() + "\"");
            else Process.Start("explorer.exe", "\"" + RunLog.Dir() + "\"");
        }
        catch (Exception ex) { statusNote = "Could not open the log: " + ex.Message; Invalidate(); }
    }

    // The script is handed to Windows directly. Going through cmd.exe with the
    // path quoted twice made %0 come out as "C:\...\VonsI.cmd" with the quotes
    // still on it, so %~dp0 inside the script was garbage and it could not even
    // cd into its own folder.
    static void Start(string args)
    {
        string script = Path.Combine(Program.Root, "VonsI.cmd");
        ProcessStartInfo psi = new ProcessStartInfo(script, args);
        psi.WorkingDirectory = Program.Root;
        psi.UseShellExecute = true;
        try { Process.Start(psi); }
        catch (Exception ex) { MessageBox.Show("Could not start: " + ex.Message, "VonsI"); }
    }
}
