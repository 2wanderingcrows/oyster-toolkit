// Startup Minimizer  (part of Oyster Toolkit)
// ---------------------------------------------------------------------------
// Sign in to a calm desktop. For a few minutes after you sign in, it watches for the apps you picked
// and minimizes their windows as they show up, splash screens and late windows included. It can also open chosen startup apps a
// little later, so the desktop is usable right away, then it quits.
//
// settings.ini, next to this program (the toolkit tray app edits it; you can too):
//   App=<process name>|<window title pattern>   minimize this app's first window. The pattern is optional
//                                                (a regular expression); use it for web apps, e.g.
//                                                App=msedge|^Google Keep
//   Later=run|<name>          open this "Run" startup entry (HKCU\...\CurrentVersion\Run) later
//   Later=startup|<file.lnk>  open this shortcut from your Startup folder later
//   LaterSeconds=60           how long after sign-in "later" apps open
//   WatchMinutes=3            how long to keep watching for windows to minimize
//   MinimizeDelayMs=800       wait this long after a window appears, so the app finishes opening
//
// A startup entry that opens later is switched off in Windows' own startup list (Task Manager and
// Settings > Apps > Startup show it as off), and this program opens it instead. Run with --restore to
// switch them all back on (the uninstaller and the toolkit do this when you remove or turn it off).
//
// Options:
//   --signin    what runs at sign-in: open "later" apps and watch for windows to minimize
//   (none)      just watch for windows to minimize for one minute (handy for trying a rule)
//   --apply     make Windows' startup list match the Later= lines, then exit
//   --restore   switch every entry this program held back on again, then exit
//
// It doesn't go online and doesn't look at anything except window titles and process names.
// Built by Build.ps1 with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace StartupMinimizer
{
    class Rule
    {
        public string Proc;
        public Regex Title;
        public bool Done;    // you opened the app yourself, so it's left alone from now on
        public Dictionary<IntPtr, int> Seen = new Dictionary<IntPtr, int>(); // windows minimized, and how many times
    }

    static class Program
    {
        const string AppName = "StartupMinimizer";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string ApprovedFolder = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

        static string dir, logPath, settingsPath, heldPath;
        static bool logOn = true;

        delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("kernel32.dll")] static extern uint GetTickCount();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        const int SW_MINIMIZE = 6;
        const int GWL_EXSTYLE = -20;
        const int WS_EX_TOOLWINDOW = 0x80;
        const uint GW_OWNER = 4;

        [STAThread]
        static int Main(string[] args)
        {
            dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
            try { Directory.CreateDirectory(dir); } catch { }
            logPath = Path.Combine(dir, "log.txt");
            settingsPath = Path.Combine(dir, "settings.ini");
            heldPath = Path.Combine(dir, "held.txt");
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";

            var cfg = ReadSettings();
            logOn = Bool(cfg.Values, "Log", true);

            if (first == "--apply") { Apply(cfg.Later); return 0; }
            if (first == "--restore") { Apply(new List<string>()); return 0; }

            bool created;
            var mutex = new Mutex(true, "Local\\" + AppName, out created);
            if (!created) return 0;
            try
            {
                bool signin = first == "--signin";
                Log("Started (" + (signin ? "sign-in" : "watching for one minute") + "): " + cfg.Rules.Count + " app(s) to minimize, " + (signin ? cfg.Later.Count : 0) + " to open later.");
                double watch = signin ? Num(cfg.Values, "WatchMinutes", 3) : 1;
                int laterSeconds = (int)Math.Max(0, Math.Min(1800, Num(cfg.Values, "LaterSeconds", 60)));
                int delayMs = (int)Math.Max(0, Math.Min(10000, Num(cfg.Values, "MinimizeDelayMs", 800)));
                DateTime start = DateTime.Now;
                DateTime laterAt = start.AddSeconds(laterSeconds);
                bool laterDone = !signin || cfg.Later.Count == 0;
                DateTime end = start.AddMinutes(Math.Max(0.25, Math.Min(30, watch)));
                if (!laterDone) end = end.AddSeconds(laterSeconds);

                while (DateTime.Now < end)
                {
                    if (!laterDone && DateTime.Now >= laterAt)
                    {
                        laterDone = true;
                        foreach (var entry in cfg.Later) OpenLater(entry);
                        // Give apps opened later the full watch time too.
                        DateTime e2 = DateTime.Now.AddMinutes(Math.Max(0.25, Math.Min(30, watch)));
                        if (e2 > end) end = e2;
                    }
                    if (cfg.Rules.Count > 0) Scan(cfg.Rules, delayMs);
                    bool allDone = laterDone;
                    foreach (var r in cfg.Rules) if (!r.Done) allDone = false;
                    if (allDone) break;
                    Thread.Sleep(250);
                }
                Log("Done.");
            }
            catch (Exception ex) { Log("Error: " + ex); return 1; }
            finally { GC.KeepAlive(mutex); }
            return 0;
        }

        // ---------------------------------------------------------------- settings

        class Settings
        {
            public Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public List<Rule> Rules = new List<Rule>();
            public List<string> Later = new List<string>();
        }

        static Settings ReadSettings()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(settingsPath)) return s;
                foreach (string raw in File.ReadAllLines(settingsPath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                    if (key.Equals("App", StringComparison.OrdinalIgnoreCase))
                    {
                        string proc = value, title = "";
                        int bar = value.IndexOf('|');
                        if (bar >= 0) { proc = value.Substring(0, bar).Trim(); title = value.Substring(bar + 1).Trim(); }
                        if (proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) proc = proc.Substring(0, proc.Length - 4);
                        if (proc.Length == 0) continue;
                        var r = new Rule();
                        r.Proc = proc;
                        if (title.Length > 0)
                        {
                            try { r.Title = new Regex(title, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }
                            catch (Exception ex) { Log("Skipping App=" + value + ": the title pattern isn't valid (" + ex.Message + ")"); continue; }
                        }
                        s.Rules.Add(r);
                    }
                    else if (key.Equals("Later", StringComparison.OrdinalIgnoreCase))
                    {
                        if (value.IndexOf('|') > 0) s.Later.Add(value);
                    }
                    else s.Values[key] = value;
                }
            }
            catch (Exception ex) { Log("Couldn't read settings.ini: " + ex.Message); }
            return s;
        }

        static double Num(Dictionary<string, string> d, string key, double fallback)
        {
            string v;
            double n;
            if (d.TryGetValue(key, out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out n)) return n;
            return fallback;
        }

        static bool Bool(Dictionary<string, string> d, string key, bool fallback)
        {
            string v;
            if (!d.TryGetValue(key, out v)) return fallback;
            v = v.ToLowerInvariant();
            if (v == "true" || v == "1" || v == "yes" || v == "on") return true;
            if (v == "false" || v == "0" || v == "no" || v == "off") return false;
            return fallback;
        }

        // ---------------------------------------------------------------- minimizing

        // Every pass looks at all open app windows. An app stays watched for the whole watch time, because many
        // apps (Discord, Claude and other Electron apps) first show a splash or updater window, then open their
        // real window a few seconds later, and some pop the same window back up once they finish loading.
        // Each window is minimized when it shows up, and again if it comes back by itself, up to MaxTimes.
        // Once you open the app yourself, it's left alone.
        const int MaxTimes = 4;

        static void Scan(List<Rule> rules, int delayMs)
        {
            var found = new List<KeyValuePair<IntPtr, Rule>>();
            var names = new Dictionary<uint, string>();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                if (GetWindow(h, GW_OWNER) != IntPtr.Zero) return true;
                if ((GetWindowLong(h, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;
                var sb = new StringBuilder(512);
                GetWindowText(h, sb, sb.Capacity);
                if (sb.Length == 0) return true;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                string name;
                if (!names.TryGetValue(pid, out name))
                {
                    name = "";
                    try { using (var p = Process.GetProcessById((int)pid)) name = p.ProcessName; } catch { }
                    names[pid] = name;
                }
                foreach (var r in rules)
                {
                    if (r.Done || !name.Equals(r.Proc, StringComparison.OrdinalIgnoreCase)) continue;
                    if (r.Title != null && !r.Title.IsMatch(sb.ToString())) continue;
                    found.Add(new KeyValuePair<IntPtr, Rule>(h, r));
                    break;
                }
                return true;
            }, IntPtr.Zero);

            foreach (var kv in found)
            {
                var r = kv.Value;
                IntPtr h = kv.Key;
                if (r.Done) continue;
                int times;
                bool again = r.Seen.TryGetValue(h, out times);
                if (again && times >= MaxTimes) continue; // it keeps coming back; stop fighting it
                if (!again) Thread.Sleep(delayMs); // let the app finish showing first
                if (!IsWindow(h) || !IsWindowVisible(h) || IsIconic(h)) continue;
                if (YouOpened(h))
                {
                    r.Done = true;
                    Log("You opened " + r.Proc + ", so it's left alone.");
                    continue;
                }
                ShowWindow(h, SW_MINIMIZE);
                r.Seen[h] = times + 1;
                Log(again ? "Minimized " + r.Proc + " again (it came back up by itself)." : "Minimized " + r.Proc + ".");
            }
        }

        // The window is in front and you clicked or typed just now: you opened it (from the taskbar, the tray
        // or a shortcut), so it shouldn't be minimized.
        static bool YouOpened(IntPtr hwnd)
        {
            if (GetForegroundWindow() != hwnd) return false;
            var info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref info)) return false;
            return unchecked((int)(GetTickCount() - info.dwTime)) < 1200;
        }

        // ---------------------------------------------------------------- opening later

        static void OpenLater(string entry)
        {
            int bar = entry.IndexOf('|');
            string kind = entry.Substring(0, bar).Trim().ToLowerInvariant(), name = entry.Substring(bar + 1).Trim();
            try
            {
                if (kind == "run")
                {
                    string cmd;
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) cmd = k == null ? null : k.GetValue(name) as string;
                    if (string.IsNullOrEmpty(cmd)) { Log("Skipped " + name + ": it's no longer a startup app."); return; }
                    string exe, rest;
                    SplitCommand(Environment.ExpandEnvironmentVariables(cmd), out exe, out rest);
                    var psi = new ProcessStartInfo(exe, rest);
                    psi.UseShellExecute = true;
                    try { psi.WorkingDirectory = Path.GetDirectoryName(exe); } catch { }
                    Process.Start(psi).Dispose();
                    Log("Opened " + name + ".");
                }
                else if (kind == "startup")
                {
                    string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), name);
                    if (!File.Exists(path)) { Log("Skipped " + name + ": it's no longer in the Startup folder."); return; }
                    var psi = new ProcessStartInfo(path);
                    psi.UseShellExecute = true;
                    var p = Process.Start(psi);
                    if (p != null) p.Dispose();
                    Log("Opened " + name + ".");
                }
            }
            catch (Exception ex) { Log("Couldn't open " + name + ": " + ex.Message); }
        }

        // "C:\Program Files\App\app.exe" --flag   or   C:\Program Files\App\app.exe --flag (unquoted, with spaces)
        static void SplitCommand(string cmd, out string exe, out string rest)
        {
            cmd = cmd.Trim();
            if (cmd.StartsWith("\""))
            {
                int close = cmd.IndexOf('"', 1);
                if (close > 0) { exe = cmd.Substring(1, close - 1); rest = cmd.Substring(close + 1).Trim(); return; }
            }
            int at = 0;
            while (true)
            {
                int space = cmd.IndexOf(' ', at);
                if (space < 0) { exe = cmd; rest = ""; return; }
                string candidate = cmd.Substring(0, space);
                if (File.Exists(candidate)) { exe = candidate; rest = cmd.Substring(space + 1).Trim(); return; }
                at = space + 1;
            }
        }

        // ---------------------------------------------------------------- Windows' startup list

        // Switches off (in Windows' own startup list) the entries this program opens later, and switches back
        // on the ones it held before that are no longer on the list.
        static void Apply(List<string> later)
        {
            var want = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in later) want.Add(Norm(e));
            var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { if (File.Exists(heldPath)) foreach (var l in File.ReadAllLines(heldPath)) if (l.Trim().Length > 0) held.Add(Norm(l)); } catch { }

            foreach (var e in new List<string>(held))
            {
                if (want.Contains(e)) continue;
                if (SetApproved(e, true)) Log("Switched " + e + " back on in Windows' startup list.");
                held.Remove(e);
            }
            foreach (var e in want)
            {
                if (SetApproved(e, false))
                {
                    if (!held.Contains(e)) Log("Switched " + e + " off in Windows' startup list; Startup Minimizer opens it instead.");
                    held.Add(e);
                }
            }
            try
            {
                if (held.Count == 0) { if (File.Exists(heldPath)) File.Delete(heldPath); }
                else File.WriteAllLines(heldPath, new List<string>(held).ToArray());
            }
            catch (Exception ex) { Log("Couldn't save held.txt: " + ex.Message); }
        }

        static string Norm(string entry)
        {
            int bar = entry.IndexOf('|');
            if (bar < 0) return entry.Trim();
            return entry.Substring(0, bar).Trim().ToLowerInvariant() + "|" + entry.Substring(bar + 1).Trim();
        }

        static bool SetApproved(string entry, bool on)
        {
            int bar = entry.IndexOf('|');
            if (bar < 0) return false;
            string kind = entry.Substring(0, bar), name = entry.Substring(bar + 1);
            string key = kind == "run" ? ApprovedRun : kind == "startup" ? ApprovedFolder : null;
            if (key == null) return false;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(key))
                {
                    var data = new byte[12];
                    if (on) data[0] = 2;
                    else
                    {
                        data[0] = 3;
                        BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
                    }
                    k.SetValue(name, data, RegistryValueKind.Binary);
                }
                return true;
            }
            catch (Exception ex) { Log("Couldn't change " + name + " in Windows' startup list: " + ex.Message); return false; }
        }

        // ---------------------------------------------------------------- log

        static readonly object logGate = new object();
        static void Log(string text)
        {
            if (!logOn || logPath == null) return;
            lock (logGate)
            {
                try
                {
                    var fi = new FileInfo(logPath);
                    if (fi.Exists && fi.Length > 128 * 1024) { File.Delete(logPath + ".old"); File.Move(logPath, logPath + ".old"); }
                    File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
