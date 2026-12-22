// Game Mode  (part of Oyster Toolkit)
// ---------------------------------------------------------------------------
// Frees up your PC in one press. A mode (Gaming, Streaming, Focus, Battery saver, or your own) lists
// apps and what to do with each one while the mode is on:
//
//   Freeze   pause the app completely and move its memory out of RAM. Frees the most. Its network
//            connections can drop (a call hangs up, a download pauses) until it wakes up.
//   Calm     keep it running, but in Windows' Efficiency mode, at the lowest priority, with its memory
//            trimmed. Calls, music and downloads keep going.
//   Close    close the app, and open it again when the mode turns off.
//
// Turning the mode off puts everything back exactly as it was. Safety nets:
//   - Windows itself, audio, antivirus, anti-cheat and the toolkit are never touched (see Rules.Protected).
//   - The app you're using when the mode turns on is left alone.
//   - Switch to a frozen app (taskbar, Alt+Tab) and it wakes up straight away.
//   - If Game Mode crashes or is ended, a small guard process wakes everything it froze. If the PC
//     restarts or you sign out, Game Mode wakes what's left the next time it starts.
//
// Files, in %LOCALAPPDATA%\GameMode (the toolkit tray app edits them; you can too):
//   settings.ini   Hotkey=Ctrl+Alt+G  HotkeyMode=Gaming  WakeOnSwitch=true  Indicator=true
//   modes.ini      [Gaming]  Color=#22C55E  Game=eldenring,cs2  App=msedge|Freeze  App=Discord|Calm ...
//                  Game= lists games (process names) that turn the mode on when they start, and off when they close.
//   presets.ini    the built-in recommended modes, rewritten on each start (the tray app offers them)
//   status.ini     written for the tray app: On, Mode, Freed, Apps, HotkeyOk
//   held.txt       what's frozen or calmed right now, so it can always be undone
//
// Options:
//   --on "Mode"     turn a mode on            --off       turn it off
//   --toggle "Mode" turn a mode on or off (the hotkey mode if none is given)
//   --shortcut "Mode"  put a shortcut on the desktop that turns that mode on and off
//   --exit          turn off and close the running copy (installer, uninstaller)
//   --recover       wake anything held.txt still lists (uninstaller)
//
// It never goes online. Built by Build.ps1 with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace GameMode
{
    // ======================================================================
    // Windows calls
    // ======================================================================

    static class Native
    {
        public const uint PROCESS_SET_QUOTA = 0x0100, PROCESS_SET_INFORMATION = 0x0200, PROCESS_QUERY_INFORMATION = 0x0400,
                          PROCESS_SUSPEND_RESUME = 0x0800, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, SYNCHRONIZE = 0x100000;

        [DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr h);
        [DllImport("ntdll.dll")] public static extern int NtResumeProcess(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] public static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] public static extern uint GetPriorityClass(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool SetPriorityClass(IntPtr h, uint cls);
        [DllImport("kernel32.dll")] public static extern bool SetProcessInformation(IntPtr h, int cls, ref PowerThrottling info, int size);
        [DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr h);

        [StructLayout(LayoutKind.Sequential)]
        public struct PowerThrottling { public uint Version, ControlMask, StateMask; }
        public const int ProcessPowerThrottling = 4;
        public const uint IDLE_PRIORITY_CLASS = 0x40;

        public delegate bool EnumProc(IntPtr hwnd, IntPtr lp);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lp);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
        [DllImport("user32.dll")] public static extern IntPtr HungWindowFromGhostWindow(IntPtr ghost);

        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        public const uint EVENT_SYSTEM_FOREGROUND = 3;

        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

        // Per-pixel alpha windows (the on-screen note).
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref POINT pos, ref SIZE size, IntPtr src, ref POINT srcPos, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);

        public static string ImagePath(IntPtr h)
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
        }

        public static long Created(IntPtr h)
        {
            long c, e, k, u;
            return GetProcessTimes(h, out c, out e, out k, out u) ? c : 0;
        }

        // The process that owns a window. For the "not responding" stand-in Windows shows over a frozen
        // app's window, the app behind it.
        public static int OwnerPid(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return 0;
            var cls = new StringBuilder(64);
            GetClassName(hwnd, cls, cls.Capacity);
            if (cls.ToString() == "Ghost")
            {
                try { IntPtr real = HungWindowFromGhostWindow(hwnd); if (real != IntPtr.Zero) hwnd = real; } catch { }
            }
            int pid;
            GetWindowThreadProcessId(hwnd, out pid);
            return pid;
        }
    }

    // ======================================================================
    // Which apps may be touched, and how
    // ======================================================================

    static class Rules
    {
        // Never touched, whatever a mode says: Windows itself, audio, security, anti-cheat, the toolkit.
        // (The toolkit tray app keeps a copy of these lists to label apps; keep them in step.)
        public static readonly HashSet<string> Protected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Idle", "System", "Registry", "Memory Compression", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "LsaIso",
            "svchost", "dwm", "explorer", "fontdrvhost", "sihost", "ctfmon", "taskhostw", "RuntimeBroker", "ShellExperienceHost",
            "StartMenuExperienceHost", "SearchHost", "SearchApp", "SearchIndexer", "TextInputHost", "ApplicationFrameHost", "LockApp",
            "LogonUI", "userinit", "consent", "conhost", "dllhost", "spoolsv", "WmiPrvSE", "Taskmgr", "audiodg", "WUDFHost",
            "MsMpEng", "NisSrv", "MpDefenderCoreService", "SecurityHealthService", "SecurityHealthSystray", "smartscreen",
            "msedgewebview2", "WidgetService", "CrossDeviceService",
            "EasyAntiCheat", "EasyAntiCheat_EOS", "EasyAntiCheat_EOS_Setup", "BEService", "BEService_x64", "vgc", "vgtray", "vgk",
            "FACEIT", "FACEITService", "faceitclient", "EAAntiCheat.GameService", "EAAntiCheat.GameServiceLauncher", "PnkBstrA", "PnkBstrB",
            "GameMode", "OysterToolkit", "LeanbackMode", "MediaTabJump", "AutoZoom", "MicMute", "FocusGuard", "SoundMixer",
            "WindowTabs", "StartupMinimizer", "antimicrox"
        };

        // Apps that are fine to freeze but lose something while frozen. They start as Calm.
        static readonly string[] Calls = { "Discord", "Zoom", "Teams", "ms-teams", "Slack", "Skype", "3CXSoftphone", "3CXDesktopApp", "WhatsApp", "Signal", "Webex", "CiscoCollabHost" };
        static readonly string[] Launchers = { "steam", "steamwebhelper", "EpicGamesLauncher", "EADesktop", "Battle.net", "upc", "UbisoftConnect", "GalaxyClient", "RiotClientServices", "RiotClientUx", "XboxPcApp", "Overwolf" };
        static readonly string[] Recorders = { "obs64", "obs32", "Streamlabs OBS", "XSplit.Core" };

        public static bool In(string[] list, string name)
        {
            foreach (var s in list) if (s.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Shown next to an app set to Freeze, or "" when freezing it is fine.
        public static string Caution(string name)
        {
            if (In(Calls, name)) return "Calls and voice chat drop while it's frozen.";
            if (In(Launchers, name)) return "Games from this launcher can stop responding while it's frozen.";
            if (In(Recorders, name)) return "Recording and streaming stop while it's frozen.";
            return "";
        }

        public static string DefaultMethod(string name) { return Caution(name).Length > 0 ? "Calm" : "Freeze"; }
    }

    // ======================================================================
    // Modes
    // ======================================================================

    class ModeApp { public string Name, Method; }

    class Mode
    {
        public string Name = "", Color = "#22C55E", Blurb = "";
        public List<string> Games = new List<string>();
        public List<ModeApp> Apps = new List<ModeApp>();
    }

    static class Modes
    {
        public static List<Mode> Read(string path)
        {
            var list = new List<Mode>();
            string[] lines;
            try { lines = File.Exists(path) ? File.ReadAllLines(path) : new string[0]; } catch { return list; }
            Mode cur = null;
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    cur = new Mode();
                    cur.Name = line.Substring(1, line.Length - 2).Trim();
                    list.Add(cur);
                    continue;
                }
                int eq = line.IndexOf('=');
                if (cur == null || eq <= 0) continue;
                string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                if (key.Equals("Color", StringComparison.OrdinalIgnoreCase)) cur.Color = value;
                else if (key.Equals("Blurb", StringComparison.OrdinalIgnoreCase)) cur.Blurb = value;
                else if (key.Equals("Game", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var g in value.Split(',')) { string n = Clean(g); if (n.Length > 0) cur.Games.Add(n); }
                }
                else if (key.Equals("App", StringComparison.OrdinalIgnoreCase))
                {
                    var f = value.Split('|');
                    string name = Clean(f[0]);
                    if (name.Length == 0) continue;
                    var a = new ModeApp();
                    a.Name = name;
                    a.Method = f.Length > 1 ? Method(f[1]) : Rules.DefaultMethod(name);
                    cur.Apps.Add(a);
                }
            }
            return list;
        }

        public static string Clean(string name)
        {
            name = name.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            return name;
        }

        public static string Method(string m)
        {
            m = m.Trim();
            if (m.Equals("Calm", StringComparison.OrdinalIgnoreCase)) return "Calm";
            if (m.Equals("Close", StringComparison.OrdinalIgnoreCase)) return "Close";
            return "Freeze";
        }

        public static string Text(IEnumerable<Mode> modes, string header)
        {
            var sb = new StringBuilder();
            sb.AppendLine(header);
            foreach (var m in modes)
            {
                sb.AppendLine();
                sb.AppendLine("[" + m.Name + "]");
                sb.AppendLine("Color=" + m.Color);
                if (m.Blurb.Length > 0) sb.AppendLine("Blurb=" + m.Blurb);
                if (m.Games.Count > 0) sb.AppendLine("Game=" + string.Join(",", m.Games.ToArray()));
                foreach (var a in m.Apps) sb.AppendLine("App=" + a.Name + "|" + a.Method);
            }
            return sb.ToString();
        }

        static Mode Make(string name, string color, string blurb, params string[] apps)
        {
            var m = new Mode();
            m.Name = name; m.Color = color; m.Blurb = blurb;
            foreach (var s in apps)
            {
                var f = s.Split('|');
                var a = new ModeApp();
                a.Name = f[0];
                a.Method = f[1];
                m.Apps.Add(a);
            }
            return m;
        }

        // The recommended modes. Apps that aren't on the PC are simply skipped.
        public static List<Mode> Presets()
        {
            var list = new List<Mode>();
            list.Add(Make("Gaming", "#22C55E", "More memory and CPU for your game. Chat and calls stay connected.",
                "msedge|Freeze", "chrome|Freeze", "firefox|Freeze", "brave|Freeze", "opera|Freeze",
                "Discord|Calm", "ms-teams|Calm", "Teams|Calm", "Slack|Calm", "Zoom|Calm", "3CXSoftphone|Calm",
                "OneDrive|Freeze", "Dropbox|Freeze", "GoogleDriveFS|Freeze", "Creative Cloud|Freeze", "PhoneExperienceHost|Freeze",
                "EpicGamesLauncher|Calm", "EADesktop|Calm", "Battle.net|Calm", "upc|Calm", "GalaxyClient|Calm"));
            list.Add(Make("Streaming", "#A855F7", "For recording or streaming. Your browser, chat and OBS keep running; pop-ups and sync wait.",
                "msedge|Calm", "chrome|Calm", "firefox|Calm", "brave|Calm",
                "ms-teams|Freeze", "Teams|Freeze", "Slack|Freeze", "WhatsApp|Freeze", "Telegram|Freeze",
                "OneDrive|Freeze", "Dropbox|Freeze", "GoogleDriveFS|Freeze", "Creative Cloud|Freeze", "PhoneExperienceHost|Freeze",
                "EpicGamesLauncher|Calm", "EADesktop|Calm", "Battle.net|Calm"));
            list.Add(Make("Focus", "#3B82F6", "Quiets chat and games while you work. They catch up when you're done.",
                "Discord|Freeze", "WhatsApp|Freeze", "Telegram|Freeze", "Messenger|Freeze", "PhoneExperienceHost|Freeze",
                "steam|Freeze", "steamwebhelper|Freeze", "EpicGamesLauncher|Freeze", "EADesktop|Freeze", "Battle.net|Freeze"));
            list.Add(Make("Battery saver", "#F59E0B", "Slows background apps down and pauses sync, so your battery lasts longer.",
                "msedge|Calm", "chrome|Calm", "firefox|Calm", "brave|Calm", "Discord|Calm", "ms-teams|Calm", "Teams|Calm", "Slack|Calm",
                "OneDrive|Freeze", "Dropbox|Freeze", "GoogleDriveFS|Freeze", "Creative Cloud|Freeze", "PhoneExperienceHost|Calm",
                "steam|Freeze", "steamwebhelper|Freeze", "EpicGamesLauncher|Freeze", "EADesktop|Freeze", "Battle.net|Freeze"));
            return list;
        }
    }

    // ======================================================================
    // The part that freezes, calms, closes and puts back
    // ======================================================================

    // One process Game Mode is holding.
    class Held
    {
        public string Kind; // "F" frozen, "C" calmed
        public int Pid;
        public long Created;
        public string Name;
        public uint Priority;
    }

    class Closed { public string Name, Path; }

    // What happened to one app of the mode.
    class AppResult
    {
        public string Name, Method, Result; // Result: frozen, calmed, closed, woken, using, admin, protected, notrunning, failed
        public long FreedBytes;
        public int Count;
    }

    class Engine
    {
        readonly string heldPath;
        readonly object gate = new object();
        public readonly List<Held> HeldList = new List<Held>();
        public readonly List<Closed> ClosedList = new List<Closed>();
        public readonly List<AppResult> Results = new List<AppResult>();
        readonly HashSet<string> woken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> skipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly int session = Process.GetCurrentProcess().SessionId;
        public Mode Active;

        public Engine(string heldPath) { this.heldPath = heldPath; }

        public long Freed
        {
            get { long n = 0; lock (gate) foreach (var r in Results) n += r.FreedBytes; return n; }
        }

        // Turns a mode on. foregroundPid: the app you're using, which is left alone.
        public void Apply(Mode mode, int foregroundPid)
        {
            lock (gate)
            {
                Active = mode;
                Results.Clear();
                woken.Clear();
                skipNames.Clear();
                foreach (var g in mode.Games) skipNames.Add(g);
                string fgName = NameOf(foregroundPid);
                if (fgName != null && !fgName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) skipNames.Add(fgName);
                foreach (var app in mode.Apps)
                {
                    var r = new AppResult();
                    r.Name = app.Name;
                    r.Method = app.Method;
                    Results.Add(r);
                    if (Rules.Protected.Contains(app.Name)) { r.Result = "protected"; continue; }
                    if (skipNames.Contains(app.Name)) { r.Result = "using"; continue; }
                    try { Handle(app, r); }
                    catch (Exception ex) { r.Result = "failed"; Program.Log(app.Name + ": " + ex.Message); }
                }
                Save();
            }
        }

        void Handle(ModeApp app, AppResult r)
        {
            var procs = Find(app.Name);
            if (procs.Count == 0) { r.Result = "notrunning"; return; }
            try
            {
                if (app.Method == "Close")
                {
                    string path = MainPath(procs);
                    if (path != null && path.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) < 0) { CloseApp(app.Name, path, procs, r); return; }
                    r.Method = "Calm"; // Store apps can't be reopened by path, so they're calmed instead
                }
                bool freeze = app.Method == "Freeze";
                int done = 0, denied = 0;
                foreach (var p in procs)
                {
                    var h = Hold(p, freeze, r);
                    if (h == 1) done++; else if (h == -1) denied++;
                }
                r.Count = done;
                r.Result = done > 0 ? (freeze ? "frozen" : "calmed") : denied > 0 ? "admin" : "failed";
            }
            finally { foreach (var p in procs) p.Dispose(); }
        }

        // 1 held, 0 already held or gone, -1 not allowed (runs as administrator).
        int Hold(Process p, bool freeze, AppResult r)
        {
            foreach (var x in HeldList) if (x.Pid == p.Id) return 0;
            IntPtr h = Native.OpenProcess(Native.PROCESS_SUSPEND_RESUME | Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.PROCESS_QUERY_INFORMATION
                                          | Native.PROCESS_SET_INFORMATION | Native.PROCESS_SET_QUOTA, false, p.Id);
            if (h == IntPtr.Zero) return -1;
            try
            {
                long before = 0;
                try { before = p.WorkingSet64; } catch { }
                var held = new Held();
                held.Kind = freeze ? "F" : "C";
                held.Pid = p.Id;
                held.Created = Native.Created(h);
                held.Name = r.Name;
                if (freeze)
                {
                    if (Native.NtSuspendProcess(h) != 0) return -1;
                }
                else
                {
                    held.Priority = Native.GetPriorityClass(h);
                    Native.SetPriorityClass(h, Native.IDLE_PRIORITY_CLASS);
                    var t = new Native.PowerThrottling();
                    t.Version = 1; t.ControlMask = 1; t.StateMask = 1;
                    try { Native.SetProcessInformation(h, Native.ProcessPowerThrottling, ref t, Marshal.SizeOf(t)); } catch { }
                }
                HeldList.Add(held);
                Native.EmptyWorkingSet(h);
                try { p.Refresh(); long after = p.WorkingSet64; if (before > after) r.FreedBytes += before - after; } catch { }
                return 1;
            }
            finally { Native.CloseHandle(h); }
        }

        void CloseApp(string name, string path, List<Process> procs, AppResult r)
        {
            long before = 0;
            var pids = new HashSet<int>();
            foreach (var p in procs) { pids.Add(p.Id); try { before += p.WorkingSet64; } catch { } }
            // Ask nicely first: the same as clicking the window's X.
            Native.EnumWindows(delegate(IntPtr hwnd, IntPtr lp)
            {
                int pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (pids.Contains(pid) && Native.IsWindowVisible(hwnd) && Native.GetWindow(hwnd, 4) == IntPtr.Zero) Native.PostMessage(hwnd, 0x10, IntPtr.Zero, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
            var until = DateTime.Now.AddSeconds(5);
            while (DateTime.Now < until && Find(name).Count > 0) Thread.Sleep(200);
            // Apps that keep running in the tray after their window closes are ended.
            foreach (var p in Find(name)) { try { p.Kill(); } catch { } p.Dispose(); }
            var c = new Closed();
            c.Name = name;
            c.Path = path;
            ClosedList.Add(c);
            r.Result = "closed";
            r.Count = procs.Count;
            r.FreedBytes = before;
        }

        // Every couple of seconds while a mode is on: holds processes of the mode's apps that started since
        // (a browser opening a new tab process, say), unless you woke that app.
        public bool KeepUp()
        {
            lock (gate)
            {
                if (Active == null) return false;
                bool changed = false;
                var all = Snapshot();
                foreach (var r in Results)
                {
                    if (woken.Contains(r.Name) || skipNames.Contains(r.Name)) continue;
                    if (r.Result != "frozen" && r.Result != "calmed") continue;
                    List<Process> procs;
                    if (!all.TryGetValue(r.Name, out procs)) continue;
                    foreach (var p in procs) if (Hold(p, r.Result == "frozen", r) == 1) { r.Count++; changed = true; }
                }
                foreach (var list in all.Values) foreach (var p in list) p.Dispose();
                if (changed) Save();
                return changed;
            }
        }

        // Wakes one app (you switched to it). Returns its result, or null if Game Mode wasn't holding it.
        public AppResult Wake(int pid)
        {
            lock (gate)
            {
                Held hit = null;
                foreach (var h in HeldList) if (h.Pid == pid && h.Kind == "F") { hit = h; break; }
                if (hit == null) return null;
                string name = hit.Name;
                woken.Add(name);
                foreach (var h in HeldList.ToArray()) if (h.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) { Release(h); HeldList.Remove(h); }
                AppResult res = null;
                foreach (var r in Results) if (r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) { r.Result = "woken"; r.FreedBytes = 0; res = r; }
                Save();
                return res;
            }
        }

        // Puts everything back. Returns how many apps came back.
        public int Restore()
        {
            lock (gate)
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var h in HeldList) { Release(h); names.Add(h.Name); }
                HeldList.Clear();
                foreach (var c in ClosedList) { Reopen(c); names.Add(c.Name); }
                ClosedList.Clear();
                Results.Clear();
                woken.Clear();
                Active = null;
                Save();
                return names.Count;
            }
        }

        static void Release(Held h)
        {
            IntPtr ph = Native.OpenProcess(Native.PROCESS_SUSPEND_RESUME | Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.PROCESS_QUERY_INFORMATION | Native.PROCESS_SET_INFORMATION, false, h.Pid);
            if (ph == IntPtr.Zero) return; // it has closed
            try
            {
                if (h.Created != 0 && Native.Created(ph) != h.Created) return; // a different process that got the same number
                if (h.Kind == "F") Native.NtResumeProcess(ph);
                else
                {
                    // Efficiency mode off first (back to letting Windows decide), then the priority it had.
                    var t = new Native.PowerThrottling();
                    t.Version = 1; t.ControlMask = 0; t.StateMask = 0;
                    try { Native.SetProcessInformation(ph, Native.ProcessPowerThrottling, ref t, Marshal.SizeOf(t)); } catch { }
                    uint want = h.Priority != 0 ? h.Priority : 0x20;
                    for (int i = 0; i < 3; i++)
                    {
                        if (!Native.SetPriorityClass(ph, want)) Program.Log("Couldn't restore " + h.Name + "'s priority (error " + Marshal.GetLastWin32Error() + ").");
                        if (Native.GetPriorityClass(ph) == want) break;
                        Thread.Sleep(50);
                    }
                }
            }
            finally { Native.CloseHandle(ph); }
        }

        static void Reopen(Closed c)
        {
            var running = Find(c.Name);
            bool already = running.Count > 0;
            foreach (var p in running) p.Dispose();
            if (already || !File.Exists(c.Path)) return;
            try
            {
                var psi = new ProcessStartInfo(c.Path);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = Path.GetDirectoryName(c.Path);
                psi.WindowStyle = ProcessWindowStyle.Minimized;
                Process.Start(psi);
            }
            catch (Exception ex) { Program.Log("Couldn't reopen " + c.Name + ": " + ex.Message); }
        }

        // ---- held.txt: what to undo, even after a crash or a restart

        void Save()
        {
            try
            {
                if (HeldList.Count == 0 && ClosedList.Count == 0) { if (File.Exists(heldPath)) File.Delete(heldPath); return; }
                var sb = new StringBuilder();
                foreach (var h in HeldList) sb.Append(h.Kind).Append('|').Append(h.Pid).Append('|').Append(h.Created).Append('|').Append(h.Priority).Append('|').Append(h.Name).AppendLine();
                foreach (var c in ClosedList) sb.Append("X|0|0|0|").Append(c.Name).Append('|').Append(c.Path).AppendLine();
                File.WriteAllText(heldPath, sb.ToString());
            }
            catch (Exception ex) { Program.Log("Couldn't save held.txt: " + ex.Message); }
        }

        // Wakes whatever held.txt lists (after a crash, or at sign-in after a restart). Returns how many apps.
        public static int Recover(string heldPath)
        {
            if (!File.Exists(heldPath)) return 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var line in File.ReadAllLines(heldPath))
                {
                    var f = line.Split('|');
                    if (f.Length < 5) continue;
                    if (f[0] == "X")
                    {
                        var c = new Closed();
                        c.Name = f[4];
                        c.Path = f.Length > 5 ? f[5] : "";
                        Reopen(c);
                        names.Add(c.Name);
                        continue;
                    }
                    var h = new Held();
                    h.Kind = f[0];
                    int.TryParse(f[1], out h.Pid);
                    long.TryParse(f[2], out h.Created);
                    uint.TryParse(f[3], out h.Priority);
                    h.Name = f[4];
                    Release(h);
                    names.Add(h.Name);
                }
                File.Delete(heldPath);
            }
            catch (Exception ex) { Program.Log("Couldn't finish waking apps from held.txt: " + ex.Message); }
            return names.Count;
        }

        // ---- finding processes

        public static List<Process> Find(string name)
        {
            var list = new List<Process>();
            Process[] all;
            try { all = Process.GetProcessesByName(name); } catch { return list; }
            foreach (var p in all)
            {
                bool mine = false;
                try { mine = p.SessionId == session && p.Id != Process.GetCurrentProcess().Id; } catch { }
                if (mine) list.Add(p); else p.Dispose();
            }
            return list;
        }

        // Every process in this session, by name.
        static Dictionary<string, List<Process>> Snapshot()
        {
            var d = new Dictionary<string, List<Process>>(StringComparer.OrdinalIgnoreCase);
            int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
            {
                bool mine = false;
                string name = null;
                try { mine = p.SessionId == session && p.Id != me; name = p.ProcessName; } catch { }
                if (!mine || name == null) { p.Dispose(); continue; }
                List<Process> list;
                if (!d.TryGetValue(name, out list)) { list = new List<Process>(); d[name] = list; }
                list.Add(p);
            }
            return d;
        }

        static string MainPath(List<Process> procs)
        {
            string any = null;
            foreach (var p in procs)
            {
                IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                if (h == IntPtr.Zero) continue;
                string path = Native.ImagePath(h);
                Native.CloseHandle(h);
                if (path == null) continue;
                bool main = false;
                try { main = p.MainWindowHandle != IntPtr.Zero; } catch { }
                if (main) return path;
                if (any == null) any = path;
            }
            return any;
        }

        public static string NameOf(int pid)
        {
            if (pid <= 0) return null;
            try { using (var p = Process.GetProcessById(pid)) return p.ProcessName; } catch { return null; }
        }
    }

    // ======================================================================
    // The note on screen: a soft pill that fades in and out
    // ======================================================================

    class Note : Form
    {
        const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        Bitmap face;
        Point home;
        DateTime shownAt, hideAt;
        double alpha; // 0..1 as drawn
        bool leaving;

        public Note()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            anim.Interval = 15;
            anim.Tick += delegate { Step(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public void Flash(string title, string detail, Color dot, double seconds)
        {
            if (face != null) face.Dispose();
            face = Draw(title, detail, dot, DpiScale());
            var area = Screen.PrimaryScreen.WorkingArea;
            home = new Point(area.Left + (area.Width - face.Width) / 2, area.Top + (int)(22 * DpiScale()));
            shownAt = DateTime.Now;
            hideAt = shownAt.AddSeconds(seconds);
            leaving = false;
            if (!Visible) { alpha = 0; base.Show(); }
            Render(alpha, 0);
            anim.Start();
        }

        static float DpiScale()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }

        void Step()
        {
            var now = DateTime.Now;
            if (!leaving && now >= hideAt) { leaving = true; hideAt = now; }
            double t;
            if (!leaving)
            {
                t = Math.Min(1, (now - shownAt).TotalMilliseconds / 220.0);
                double target = Ease(t);
                alpha = Math.Max(alpha, target);
                Render(alpha, (1 - Ease(t)) * 8);
            }
            else
            {
                t = Math.Min(1, (now - hideAt).TotalMilliseconds / 320.0);
                double a = alpha * (1 - Ease(t));
                Render(a, -Ease(t) * 6);
                if (t >= 1) { anim.Stop(); alpha = 0; Hide(); }
            }
        }

        static double Ease(double t) { return 1 - Math.Pow(1 - t, 3); }

        void Render(double a, double dy)
        {
            if (face == null || !IsHandleCreated) return;
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen);
            IntPtr bmp = face.GetHbitmap(Color.FromArgb(0)), old = Native.SelectObject(mem, bmp);
            try
            {
                var size = new Native.SIZE(face.Width, face.Height);
                var pos = new Native.POINT(home.X, home.Y + (int)Math.Round(dy * DpiScale()));
                var src = new Native.POINT(0, 0);
                var blend = new Native.BLENDFUNCTION();
                blend.Op = 0; blend.Flags = 0; blend.Alpha = (byte)Math.Max(0, Math.Min(255, a * 255)); blend.Format = 1;
                Native.UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, 2);
            }
            finally
            {
                Native.SelectObject(mem, old);
                Native.DeleteObject(bmp);
                Native.DeleteDC(mem);
                Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        // The pill: dark glass, a dot in the mode's colour, a bold title and a softer detail.
        public static Bitmap Draw(string title, string detail, Color dot, float s)
        {
            using (var ft = new Font("Segoe UI Semibold", 10.5f * s, GraphicsUnit.Point))
            using (var fd = new Font("Segoe UI", 10.5f * s, GraphicsUnit.Point))
            {
                SizeF st, sd;
                using (var probe = new Bitmap(1, 1))
                using (var g = Graphics.FromImage(probe))
                {
                    g.PageUnit = GraphicsUnit.Pixel;
                    st = g.MeasureString(title, ft, PointF.Empty, StringFormat.GenericTypographic);
                    sd = detail.Length > 0 ? g.MeasureString(detail, fd, PointF.Empty, StringFormat.GenericTypographic) : SizeF.Empty;
                }
                float pad = 18 * s, gap = 8 * s, dotD = 9 * s, shadow = 10 * s;
                float h = 40 * s;
                float w = pad + dotD + 10 * s + st.Width + (sd.Width > 0 ? gap + sd.Width : 0) + pad;
                var bmp = new Bitmap((int)Math.Ceiling(w + shadow * 2), (int)Math.Ceiling(h + shadow * 2), PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.Clear(Color.Transparent);
                    // soft shadow
                    for (int i = 0; i < 6; i++)
                    {
                        float grow = shadow * (i + 1) / 6f;
                        using (var path = Pill(new RectangleF(shadow - grow * 0.6f, shadow - grow * 0.3f, w + grow * 1.2f, h + grow), (h + grow) / 2))
                        using (var b = new SolidBrush(Color.FromArgb(7, 0, 0, 0)))
                            g.FillPath(b, path);
                    }
                    var r = new RectangleF(shadow, shadow, w, h);
                    using (var path = Pill(r, h / 2))
                    using (var fill = new LinearGradientBrush(r, Color.FromArgb(246, 40, 42, 50), Color.FromArgb(246, 26, 27, 33), 90f))
                    using (var edge = new Pen(Color.FromArgb(60, 255, 255, 255), 1f))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(edge, path);
                    }
                    float cx = shadow + pad + dotD / 2, cy = shadow + h / 2;
                    using (var glow = new SolidBrush(Color.FromArgb(70, dot)))
                        g.FillEllipse(glow, cx - dotD, cy - dotD, dotD * 2, dotD * 2);
                    using (var b = new SolidBrush(dot))
                        g.FillEllipse(b, cx - dotD / 2, cy - dotD / 2, dotD, dotD);
                    float x = shadow + pad + dotD + 10 * s;
                    using (var ink = new SolidBrush(Color.White))
                        g.DrawString(title, ft, ink, x, cy - st.Height / 2, StringFormat.GenericTypographic);
                    if (sd.Width > 0)
                        using (var mut = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
                            g.DrawString(detail, fd, mut, x + st.Width + gap, cy - sd.Height / 2, StringFormat.GenericTypographic);
                }
                return bmp;
            }
        }

        static GraphicsPath Pill(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }
    }

    // ======================================================================
    // The app
    // ======================================================================

    class GameApp : Form
    {
        const int WM_HOTKEY = 0x312;
        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;

        readonly string settingsPath, modesPath, statusPath, heldPath, commandPath;
        readonly Engine engine;
        readonly Note note = new Note();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        readonly EventWaitHandle evCommand, evExit, evGuardStop;
        readonly Native.WinEventProc onForeground;
        IntPtr hook;

        Dictionary<string, string> cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        List<Mode> modes = new List<Mode>();
        DateTime settingsStamp, modesStamp, nextSecond, nextKeep, since;
        bool registered, busy, keeping;
        string autoBy;                  // the game that turned the mode on
        DateTime autoGoneSince = DateTime.MaxValue;
        readonly HashSet<string> declined = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // games you turned the mode off during
        readonly Queue<string> pending = new Queue<string>();

        public GameApp(string dir, string firstCommand)
        {
            settingsPath = Path.Combine(dir, "settings.ini");
            modesPath = Path.Combine(dir, "modes.ini");
            statusPath = Path.Combine(dir, "status.ini");
            heldPath = Path.Combine(dir, "held.txt");
            commandPath = Path.Combine(dir, "command.txt");
            engine = new Engine(heldPath);
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            Opacity = 0;
            Size = new Size(1, 1);

            evCommand = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\GameMode_Command");
            evExit = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\GameMode_Exit");
            evGuardStop = new EventWaitHandle(false, EventResetMode.ManualReset, "Local\\GameMode_GuardStop");

            int woke = Engine.Recover(heldPath);
            if (woke > 0) Program.Log("Woke " + woke + (woke == 1 ? " app" : " apps") + " left over from last time.");

            ReadSettings();
            ReadModes();
            onForeground = OnForeground;
            hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, onForeground, 0, 0, 0);
            SystemEvents.SessionEnding += delegate { TurnOff(false); };
            if (!string.IsNullOrEmpty(firstCommand)) pending.Enqueue(firstCommand);
            WriteStatus();

            tick.Interval = 100;
            tick.Tick += delegate { Tick(); };
            tick.Start();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!IsHandleCreated) CreateHandle();
            base.SetVisibleCore(false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetHotkey();
        }

        void Tick()
        {
            if (evExit.WaitOne(0)) { Quit(); return; }
            if (evCommand.WaitOne(0)) ReadCommands();
            if (pending.Count > 0 && !busy) Run(pending.Dequeue());

            var now = DateTime.Now;
            if (now < nextSecond) return;
            nextSecond = now.AddSeconds(1);
            ReloadIfChanged();
            WatchGames();
            if (engine.Active != null && now >= nextKeep && !busy && !keeping)
            {
                nextKeep = now.AddSeconds(3);
                keeping = true;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    bool changed = false;
                    try { changed = engine.KeepUp(); } catch (Exception ex) { Program.Log("Keep-up: " + ex.Message); }
                    try { BeginInvoke((MethodInvoker)delegate { keeping = false; if (changed) WriteStatus(); }); } catch { }
                });
            }
        }

        // command.txt: one command per line, from a second copy (a desktop shortcut, the tray app).
        void ReadCommands()
        {
            try
            {
                if (!File.Exists(commandPath)) return;
                foreach (var line in File.ReadAllLines(commandPath)) if (line.Trim().Length > 0) pending.Enqueue(line.Trim());
                File.Delete(commandPath);
            }
            catch (Exception ex) { Program.Log("Couldn't read command.txt: " + ex.Message); }
        }

        void Run(string command)
        {
            int bar = command.IndexOf('|');
            string verb = (bar < 0 ? command : command.Substring(0, bar)).ToLowerInvariant();
            string arg = bar < 0 ? "" : command.Substring(bar + 1);
            if (verb == "on") TurnOn(FindMode(arg), null);
            else if (verb == "off") TurnOff(true);
            else if (verb == "toggle")
            {
                var m = FindMode(arg);
                if (engine.Active != null && (m == null || arg.Length == 0 || engine.Active.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase))) TurnOff(true);
                else TurnOn(m, null);
            }
        }

        Mode FindMode(string name)
        {
            ReadModes();
            if (string.IsNullOrEmpty(name)) name = Get("HotkeyMode", "");
            foreach (var m in modes) if (m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return m;
            return modes.Count > 0 ? modes[0] : null;
        }

        void TurnOn(Mode mode, string byGame)
        {
            if (mode == null) { Program.Log("There are no modes yet. Add one in the toolkit."); return; }
            if (engine.Active != null)
            {
                if (engine.Active.Name.Equals(mode.Name, StringComparison.OrdinalIgnoreCase)) return;
                engine.Restore(); // switching modes: put the last one back first
            }
            busy = true;
            autoBy = byGame;
            autoGoneSince = DateTime.MaxValue;
            int fgPid = Native.OwnerPid(Native.GetForegroundWindow());
            if (byGame != null) fgPid = 0; // the game itself is skipped through Games
            evGuardStop.Reset();
            StartGuard();
            var color = ColorOf(mode.Color);
            if (Bool("Indicator", true)) note.Flash(mode.Name + " on", "Pausing apps…", color, 30);
            var t = new Thread(delegate()
            {
                try { engine.Apply(mode, fgPid); }
                catch (Exception ex) { Program.Log("Error turning " + mode.Name + " on: " + ex); }
                BeginInvoke((MethodInvoker)delegate
                {
                    busy = false;
                    since = DateTime.Now;
                    Program.Log(mode.Name + " on" + (byGame != null ? " (" + byGame + " started)" : "") + ": " + Summary(true) + ".");
                    if (Bool("Indicator", true)) note.Flash(mode.Name + " on", Summary(false), color, 2.6);
                    WriteStatus();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void TurnOff(bool announce)
        {
            if (engine.Active == null) { if (File.Exists(heldPath)) Engine.Recover(heldPath); return; }
            string name = engine.Active.Name;
            var color = ColorOf(engine.Active.Color);
            if (autoBy != null && announce) declined.Add(autoBy); // you turned it off while the game runs: don't turn it straight back on
            int n = engine.Restore();
            autoBy = null;
            evGuardStop.Set();
            Program.Log(name + " off: " + n + (n == 1 ? " app" : " apps") + " back.");
            if (announce && Bool("Indicator", true)) note.Flash(name + " off", n == 0 ? "Nothing was paused" : "Everything is back", color, 1.8);
            WriteStatus();
        }

        // A game listed in a mode's Game= starts: turn that mode on. It closes: turn it off again.
        void WatchGames()
        {
            bool any = false;
            foreach (var m in modes) if (m.Games.Count > 0) { any = true; break; }
            if (!any || busy) return;
            var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses()) { try { running.Add(p.ProcessName); } catch { } p.Dispose(); }
            declined.RemoveWhere(g => !running.Contains(g));
            if (autoBy != null)
            {
                if (running.Contains(autoBy)) autoGoneSince = DateTime.MaxValue;
                else if (autoGoneSince == DateTime.MaxValue) autoGoneSince = DateTime.Now;
                else if ((DateTime.Now - autoGoneSince).TotalSeconds >= 4) TurnOff(true);
                return;
            }
            if (engine.Active != null) return;
            foreach (var m in modes)
                foreach (var g in m.Games)
                    if (running.Contains(g) && !declined.Contains(g)) { TurnOn(m, g); return; }
        }

        // You switched to a frozen app: wake it.
        void OnForeground(IntPtr h, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
        {
            if (engine.Active == null || busy || !Bool("WakeOnSwitch", true)) return;
            int pid = Native.OwnerPid(hwnd);
            var r = engine.Wake(pid);
            if (r == null) return;
            Program.Log("Woke " + r.Name + " (you switched to it).");
            if (Bool("Indicator", true)) note.Flash(Friendly(r.Name) + " is back", "Woken because you switched to it", ColorOf(engine.Active.Color), 1.8);
            WriteStatus();
        }

        // A separate copy that waits for this one to end, and wakes everything if it ends while a mode is on.
        void StartGuard()
        {
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath, "--guard " + Process.GetCurrentProcess().Id);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi).Dispose();
            }
            catch (Exception ex) { Program.Log("Couldn't start the guard: " + ex.Message); }
        }

        string Summary(bool log)
        {
            int frozen = 0, calmed = 0, closed = 0;
            foreach (var r in engine.Results)
            {
                if (r.Result == "frozen") frozen++;
                else if (r.Result == "calmed") calmed++;
                else if (r.Result == "closed") closed++;
            }
            var parts = new List<string>();
            if (frozen > 0) parts.Add(frozen + (frozen == 1 ? " app paused" : " apps paused"));
            if (calmed > 0) parts.Add(calmed + " calmed");
            if (closed > 0) parts.Add(closed + " closed");
            if (parts.Count == 0) return "None of its apps are open";
            long mb = engine.Freed / (1024 * 1024);
            if (mb >= 100) parts.Add(MbText(mb) + " freed");
            return string.Join(log ? ", " : " · ", parts.ToArray());
        }

        static string MbText(long mb) { return mb >= 1024 ? (mb / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB" : mb + " MB"; }

        public static string Friendly(string proc)
        {
            switch (proc.ToLowerInvariant())
            {
                case "msedge": return "Edge";
                case "chrome": return "Chrome";
                case "firefox": return "Firefox";
                case "brave": return "Brave";
                case "ms-teams": return "Teams";
                case "3cxsoftphone": return "3CX";
                case "phoneexperiencehost": return "Phone Link";
                case "googledrivefs": return "Google Drive";
                case "epicgameslauncher": return "Epic Games";
                case "eadesktop": return "EA app";
                case "upc": return "Ubisoft Connect";
                case "steamwebhelper": return "Steam";
                case "steam": return "Steam";
            }
            return proc;
        }

        void WriteStatus()
        {
            var sb = new StringBuilder();
            sb.AppendLine("On=" + (engine.Active != null ? "true" : "false"));
            sb.AppendLine("Mode=" + (engine.Active != null ? engine.Active.Name : ""));
            sb.AppendLine("Busy=" + (busy ? "true" : "false"));
            sb.AppendLine("Since=" + (engine.Active != null ? since.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) : ""));
            sb.AppendLine("Auto=" + (autoBy ?? ""));
            sb.AppendLine("FreedMB=" + (engine.Freed / (1024 * 1024)));
            var apps = new List<string>();
            foreach (var r in engine.Results) apps.Add(r.Name + ":" + r.Method + ":" + r.Result);
            sb.AppendLine("Apps=" + string.Join(";", apps.ToArray()));
            sb.AppendLine("Hotkey=" + Get("Hotkey", "Ctrl+Alt+G"));
            sb.AppendLine("HotkeyOk=" + (registered ? "true" : "false"));
            try { File.WriteAllText(statusPath, sb.ToString()); } catch { }
        }

        // ---- settings

        string Get(string key, string fallback) { string v; return cfg.TryGetValue(key, out v) && v.Length > 0 ? v : fallback; }

        bool Bool(string key, bool fallback)
        {
            string v;
            if (!cfg.TryGetValue(key, out v)) return fallback;
            v = v.ToLowerInvariant();
            if (v == "true" || v == "1" || v == "yes" || v == "on") return true;
            if (v == "false" || v == "0" || v == "no" || v == "off") return false;
            return fallback;
        }

        void ReadSettings()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                settingsStamp = File.Exists(settingsPath) ? File.GetLastWriteTimeUtc(settingsPath) : DateTime.MinValue;
                if (File.Exists(settingsPath))
                    foreach (var raw in File.ReadAllLines(settingsPath))
                    {
                        string line = raw.Trim();
                        int eq = line.IndexOf('=');
                        if (line.StartsWith("#") || eq <= 0) continue;
                        d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                    }
            }
            catch (Exception ex) { Program.Log("Couldn't read settings.ini: " + ex.Message); }
            cfg = d;
        }

        void ReadModes()
        {
            try { modesStamp = File.Exists(modesPath) ? File.GetLastWriteTimeUtc(modesPath) : DateTime.MinValue; } catch { }
            modes = Modes.Read(modesPath);
        }

        void ReloadIfChanged()
        {
            try
            {
                var s = File.Exists(settingsPath) ? File.GetLastWriteTimeUtc(settingsPath) : DateTime.MinValue;
                if (s != settingsStamp)
                {
                    string oldKey = Get("Hotkey", "");
                    ReadSettings();
                    if (Get("Hotkey", "") != oldKey) SetHotkey();
                    WriteStatus();
                }
                var m = File.Exists(modesPath) ? File.GetLastWriteTimeUtc(modesPath) : DateTime.MinValue;
                if (m != modesStamp) ReadModes();
            }
            catch { }
        }

        void SetHotkey()
        {
            if (registered) { Native.UnregisterHotKey(Handle, 1); registered = false; }
            Keys keys = ParseKeys(Get("Hotkey", "Ctrl+Alt+G"));
            if ((keys & Keys.KeyCode) == Keys.None) return;
            uint mods = MOD_NOREPEAT;
            if ((keys & Keys.Control) != 0) mods |= MOD_CONTROL;
            if ((keys & Keys.Alt) != 0) mods |= MOD_ALT;
            if ((keys & Keys.Shift) != 0) mods |= MOD_SHIFT;
            registered = Native.RegisterHotKey(Handle, 1, mods, (uint)(keys & Keys.KeyCode));
            if (!registered) Program.Log("Couldn't use " + Get("Hotkey", "Ctrl+Alt+G") + ": another app already uses that shortcut. Pick another one in the toolkit.");
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == 1) { if (!busy) pending.Enqueue("toggle|"); return; }
            base.WndProc(ref m);
        }

        public static Keys ParseKeys(string text)
        {
            Keys result = Keys.None;
            foreach (var part in text.Split('+'))
            {
                string p = part.Trim();
                if (p.Length == 0) continue;
                switch (p.ToLowerInvariant())
                {
                    case "ctrl": case "control": result |= Keys.Control; continue;
                    case "alt": result |= Keys.Alt; continue;
                    case "shift": result |= Keys.Shift; continue;
                }
                Keys k;
                if (Enum.TryParse(p, true, out k)) result |= k & Keys.KeyCode;
                else if (p.Length == 1 && char.IsDigit(p[0])) result |= (Keys)((int)Keys.D0 + (p[0] - '0'));
            }
            return result;
        }

        public static Color ColorOf(string hex)
        {
            try { return ColorTranslator.FromHtml(hex); } catch { return Color.FromArgb(0x22, 0xC5, 0x5E); }
        }

        void Quit()
        {
            tick.Stop();
            TurnOff(false);
            if (registered) Native.UnregisterHotKey(Handle, 1);
            if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook);
            note.Close();
            try { File.Delete(statusPath); } catch { }
            Program.Log("Stopped.");
            Application.ExitThread();
        }
    }

    // ======================================================================
    // Desktop shortcuts
    // ======================================================================

    static class Shortcuts
    {
        // The Game Mode bolt from the toolkit's icon set (OysterGlyphs, at the end of this file), in shades
        // of the mode's colour.
        public static Bitmap IconImage(Color color, int size)
        {
            return OysterGlyphs.Draw("gamemode", size, OysterGlyphs.Tones(color), false);
        }

        static Color Lighten(Color c, float f) { return Color.FromArgb(c.R + (int)((255 - c.R) * f), c.G + (int)((255 - c.G) * f), c.B + (int)((255 - c.B) * f)); }
        static Color Darken(Color c, float f) { return Color.FromArgb((int)(c.R * (1 - f)), (int)(c.G * (1 - f)), (int)(c.B * (1 - f))); }

        static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // A .ico file holding PNG images (Windows Vista and later read these).
        public static void WriteIcon(Color color, string path)
        {
            int[] sizes = { 256, 48, 32, 16 };
            var images = new List<byte[]>();
            foreach (int sz in sizes)
                using (var bmp = IconImage(color, sz))
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    images.Add(ms.ToArray());
                }
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                    w.Write(images[i].Length); w.Write(offset);
                    offset += images[i].Length;
                }
                foreach (var img in images) w.Write(img);
            }
        }

        public static string SafeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
            return name.Trim();
        }

        // Creates "<Mode> (Game Mode).lnk" in folder; it turns that mode on and off. Returns its path.
        public static string Create(string dir, Mode mode, string folder)
        {
            string icons = Path.Combine(dir, "icons");
            Directory.CreateDirectory(icons);
            string ico = Path.Combine(icons, SafeName(mode.Name) + ".ico");
            WriteIcon(GameApp.ColorOf(mode.Color), ico);
            string lnk = Path.Combine(folder, SafeName(mode.Name) + " (Game Mode).lnk");
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            try
            {
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { Application.ExecutablePath });
                st.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { "--toggle \"" + mode.Name + "\"" });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { dir });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { ico + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "Turn " + mode.Name + " on or off (Game Mode)" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Marshal.ReleaseComObject(sc);
            }
            finally { Marshal.ReleaseComObject(shell); }
            return lnk;
        }
    }

    // ======================================================================
    // Start-up, the guard, and the self-test
    // ======================================================================

    static class Program
    {
        static string logPath;
        public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameMode");

        [STAThread]
        static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            string second = args.Length > 1 ? args[1] : "";
            try { Directory.CreateDirectory(Dir); } catch { }
            logPath = Path.Combine(Dir, "log.txt");

            if (first == "--exit") { Signal("Local\\GameMode_Exit"); return 0; }
            if (first == "--guard") return Guard(second);
            if (first == "--selftest") { try { Native.SetProcessDPIAware(); } catch { } if (second.Length > 0) { Directory.CreateDirectory(second); logPath = Path.Combine(second, "log.txt"); } return SelfTest.Run(second); }
            if (first == "--recover")
            {
                if (Running()) { Signal("Local\\GameMode_Exit"); Thread.Sleep(1500); }
                int n = Engine.Recover(Path.Combine(Dir, "held.txt"));
                Log("Recover: woke " + n + " apps.");
                return 0;
            }
            if (first == "--shortcut")
            {
                try
                {
                    WritePresets();
                    Mode mode = null;
                    foreach (var m in Modes.Read(Path.Combine(Dir, "modes.ini"))) if (m.Name.Equals(second, StringComparison.OrdinalIgnoreCase)) mode = m;
                    if (mode == null) { Log("No mode called " + second + "."); return 2; }
                    string folder = args.Length > 2 ? args[2] : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    Log("Made a shortcut: " + Shortcuts.Create(Dir, mode, folder));
                    return 0;
                }
                catch (Exception ex) { Log("Couldn't make the shortcut: " + ex.Message); return 1; }
            }

            string command = null;
            if (first == "--on") command = "on|" + second;
            else if (first == "--off") command = "off|";
            else if (first == "--toggle") command = "toggle|" + second;

            bool created;
            var mutex = new Mutex(true, "Local\\GameMode", out created);
            if (!created)
            {
                // Already running: pass the command on.
                if (command != null)
                {
                    try { File.AppendAllText(Path.Combine(Dir, "command.txt"), command + Environment.NewLine); } catch { }
                    Signal("Local\\GameMode_Command");
                }
                return 0;
            }

            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException); // so a crash reaches the handler below
            WritePresets();
            Log("Started.");
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Log("Error: " + e.ExceptionObject);
                Engine.Recover(Path.Combine(Dir, "held.txt"));
            };
            try { Application.Run(new GameApp(Dir, command)); }
            catch (Exception ex) { Log("Error: " + ex); Engine.Recover(Path.Combine(Dir, "held.txt")); return 1; }
            finally { GC.KeepAlive(mutex); }
            return 0;
        }

        // presets.ini always holds the current built-in modes; modes.ini starts as a copy of them.
        static void WritePresets()
        {
            try
            {
                File.WriteAllText(Path.Combine(Dir, "presets.ini"), Modes.Text(Modes.Presets(), "# Game Mode's recommended modes. Rewritten each time it starts; edit modes.ini instead."));
                string modes = Path.Combine(Dir, "modes.ini");
                if (!File.Exists(modes))
                    File.WriteAllText(modes, Modes.Text(Modes.Presets(), "# Game Mode's modes. The toolkit tray app edits this file; you can too.\r\n# App=<process name>|Freeze, Calm or Close.  Game=<process names> turn the mode on while one of them runs."));
            }
            catch (Exception ex) { Log("Couldn't write the modes: " + ex.Message); }
        }

        static bool Running()
        {
            Mutex m;
            if (!Mutex.TryOpenExisting("Local\\GameMode", out m)) return false;
            m.Dispose();
            return true;
        }

        static void Signal(string name)
        {
            try { EventWaitHandle h; if (EventWaitHandle.TryOpenExisting(name, out h)) { h.Set(); h.Dispose(); } } catch { }
        }

        // Waits for the main copy to end. If it ends without turning the mode off (it crashed, or was ended
        // in Task Manager), wakes everything it was holding.
        static int Guard(string pidText)
        {
            int pid;
            if (!int.TryParse(pidText, out pid)) return 2;
            IntPtr h = Native.OpenProcess(Native.SYNCHRONIZE, false, pid);
            if (h == IntPtr.Zero) return 2;
            EventWaitHandle stop;
            if (!EventWaitHandle.TryOpenExisting("Local\\GameMode_GuardStop", out stop)) { Native.CloseHandle(h); return 2; }
            using (var proc = new ManualResetEvent(false))
            {
                proc.SafeWaitHandle = new SafeWaitHandle(h, true);
                int which = WaitHandle.WaitAny(new WaitHandle[] { proc, stop });
                if (which == 0)
                {
                    Thread.Sleep(500);
                    string held = Path.Combine(Dir, "held.txt");
                    if (File.Exists(held))
                    {
                        int n = Engine.Recover(held);
                        Log("Game Mode ended while a mode was on; the guard woke " + n + (n == 1 ? " app." : " apps."));
                    }
                }
            }
            stop.Dispose();
            return 0;
        }

        static readonly object gate = new object();
        public static void Log(string text)
        {
            if (logPath == null) return;
            lock (gate)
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

    // Checks the parts that touch other apps, on real processes (CI runs it on a Windows runner).
    static class SelfTest
    {
        static StringBuilder report = new StringBuilder();
        static int failures;

        static void Check(bool ok, string what)
        {
            report.AppendLine((ok ? "ok    " : "FAIL  ") + what);
            if (!ok) failures++;
        }

        static bool Suspended(int pid)
        {
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    if (p.Threads.Count == 0) return false;
                    foreach (ProcessThread t in p.Threads)
                        if (t.ThreadState != System.Diagnostics.ThreadState.Wait || t.WaitReason != ThreadWaitReason.Suspended) return false;
                    return true;
                }
            }
            catch { return false; }
        }

        static Process StartDummy()
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe"));
            psi.UseShellExecute = true;
            var p = Process.Start(psi);
            try { p.WaitForInputIdle(5000); } catch { }
            Thread.Sleep(800);
            return p;
        }

        static void KillAll(string name) { foreach (var p in Process.GetProcessesByName(name)) { try { p.Kill(); p.WaitForExit(3000); } catch { } p.Dispose(); } }

        public static int Run(string outDir)
        {
            if (string.IsNullOrEmpty(outDir)) outDir = Path.Combine(Path.GetTempPath(), "GameModeTest");
            Directory.CreateDirectory(outDir);
            Program.Dir = outDir;
            string held = Path.Combine(outDir, "held.txt");
            try
            {
                // modes.ini round trip
                string modesPath = Path.Combine(outDir, "modes.ini");
                File.WriteAllText(modesPath, Modes.Text(Modes.Presets(), "# test"));
                var read = Modes.Read(modesPath);
                Check(read.Count == 4 && read[0].Name == "Gaming" && read[0].Apps.Count == Modes.Presets()[0].Apps.Count, "modes.ini reads back the presets");
                Check(Rules.DefaultMethod("Discord") == "Calm" && Rules.DefaultMethod("msedge") == "Freeze", "call apps start as Calm, others as Freeze");

                KillAll("notepad");
                var mode = new Mode();
                mode.Name = "Test";
                var app = new ModeApp(); app.Name = "notepad"; app.Method = "Freeze";
                mode.Apps.Add(app);
                var prot = new ModeApp(); prot.Name = "explorer"; prot.Method = "Freeze";
                mode.Apps.Add(prot);

                // Freeze and wake
                var dummy = StartDummy();
                var engine = new Engine(held);
                engine.Apply(mode, 0);
                Thread.Sleep(300);
                Check(engine.Results[0].Result == "frozen", "notepad frozen (" + engine.Results[0].Result + ")");
                Check(engine.Results[1].Result == "protected", "explorer is never touched");
                Check(Suspended(dummy.Id), "notepad's threads are suspended");
                Check(File.Exists(held), "held.txt lists what to undo");
                var woke = engine.Wake(dummy.Id);
                Check(woke != null && !Suspended(dummy.Id), "switching to it wakes it");
                engine.Restore();
                Check(!Suspended(dummy.Id) && !File.Exists(held), "turning off puts it back");

                // Recover after a crash
                engine = new Engine(held);
                engine.Apply(mode, 0);
                Thread.Sleep(300);
                Check(Suspended(dummy.Id), "frozen again");
                int n = Engine.Recover(held); // what the guard or the next start does
                Check(n == 1 && !Suspended(dummy.Id), "recovering from held.txt wakes it");

                // The app you're using is left alone
                engine = new Engine(held);
                engine.Apply(mode, dummy.Id);
                Check(engine.Results[0].Result == "using" && !Suspended(dummy.Id), "the app in front is skipped");
                engine.Restore();

                // Calm
                app.Method = "Calm";
                dummy.Refresh();
                var original = dummy.PriorityClass; // what it started with (CI runners start apps below normal)
                engine = new Engine(held);
                engine.Apply(mode, 0);
                dummy.Refresh();
                Check(engine.Results[0].Result == "calmed" && dummy.PriorityClass == ProcessPriorityClass.Idle, "calm lowers priority");
                engine.Restore();
                dummy.Refresh();
                Check(dummy.PriorityClass == original, "turning off restores priority (" + original + " -> " + dummy.PriorityClass + ")");

                // Close and reopen
                app.Method = "Close";
                engine = new Engine(held);
                engine.Apply(mode, 0);
                var after = Engine.Find("notepad");
                Check(engine.Results[0].Result == "closed" && after.Count == 0, "close closes it (" + engine.Results[0].Result + ", " + after.Count + " left)");
                engine.Restore();
                Thread.Sleep(2000);
                after = Engine.Find("notepad");
                Check(after.Count > 0, "turning off opens it again");
                foreach (var p in after) p.Dispose();
                KillAll("notepad");

                // The note and the shortcut icon draw
                using (var bmp = Note.Draw("Gaming on", "6 apps paused · 2.1 GB freed", Color.FromArgb(0x22, 0xC5, 0x5E), 2f))
                    bmp.Save(Path.Combine(outDir, "note.png"), ImageFormat.Png);
                Shortcuts.WriteIcon(Color.FromArgb(0xA8, 0x55, 0xF7), Path.Combine(outDir, "icon.ico"));
                var icoBytes = File.ReadAllBytes(Path.Combine(outDir, "icon.ico"));
                Check(icoBytes.Length > 1000 && icoBytes[2] == 1 && icoBytes[4] == 4, "the shortcut icon is written");
                read[0].Name = "Gaming";
                string lnk = Shortcuts.Create(outDir, read[0], outDir);
                Check(File.Exists(lnk), "a desktop shortcut can be made");
            }
            catch (Exception ex) { Check(false, "error: " + ex); }
            finally { try { Engine.Recover(held); } catch { } KillAll("notepad"); }
            report.AppendLine(failures == 0 ? "PASS" : failures + " failed");
            File.WriteAllText(Path.Combine(outDir, "selftest.txt"), report.ToString());
            return failures == 0 ? 0 : 1;
        }
    }
}

// <oyster-glyphs> generated by scripts/icons.py; edit there, not here
// The Oyster Toolkit icon set ("Tonal"): flat glyphs on a 24-unit grid, each tool in three shades of its own
// colour (deep, mid, light) with no tile behind it. The same shapes are in site/assets/icons/*.svg.
static class OysterGlyphs
{
    // id -> { int[] tones (light, mid, deep, accent as 0xRRGGBB), string[] parts ("role|data"), and optionally
    // float[][] hints { bounds x0 y0 x1 y1, x edges, y edges } for crisp small renders (see Map) }
    static readonly System.Collections.Generic.Dictionary<string, object[]> Table = new System.Collections.Generic.Dictionary<string, object[]>
    {
            { "oyster", new object[] { new int[] { 0x86D9EA, 0x1FA2C4, 0x2459E0, 0xFFE2BD }, new string[] { "m|M2.4 10.8C2.2 6.4 6 2.6 11.2 2.1C15 1.7 18.4 2.8 19.6 4.4C19.9 4.9 19.7 5.5 19.1 5.7L3.6 11.6C3 11.8 2.4 11.4 2.4 10.8Z", "p|O 14.2 10.1 3.8", "d|M2 13.2C2 12.7 2.4 12.4 2.9 12.4H21.1C21.6 12.4 22 12.7 22 13.2C21.4 18 17.2 21 12 21C6.8 21 2.6 18 2 13.2Z" }, new float[][] { new float[] { 2f, 2.02f, 22f, 21f }, new float[] { 10.4f, 18f }, new float[] { 6.3f, 12.4f } } } },
            { "leanback", new object[] { new int[] { 0xA9C2FF, 0x4F86FF, 0x3B3FD8, 0xA9C2FF }, new string[] { "m|M7.4 5.2C9 5.2 10.2 5.8 12 5.8C13.8 5.8 15 5.2 16.6 5.2C19.4 5.2 21 6.8 21.8 9.8L23 15.6C23.5 18.2 22.2 19.6 20.6 19.6C19.4 19.6 18.6 19 17.8 17.8L16.6 16C16.2 15.4 15.6 15.2 14.8 15.2H9.2C8.4 15.2 7.8 15.4 7.4 16L6.2 17.8C5.4 19 4.6 19.6 3.4 19.6C1.8 19.6 0.5 18.2 1 15.6L2.2 9.8C3 6.8 4.6 5.2 7.4 5.2Z", "d|M12 5.8C13.8 5.8 15 5.2 16.6 5.2C19.4 5.2 21 6.8 21.8 9.8L23 15.6C23.5 18.2 22.2 19.6 20.6 19.6C19.4 19.6 18.6 19 17.8 17.8L16.6 16C16.2 15.4 15.6 15.2 14.8 15.2H12Z", "l|M6.05 8H7.95V9.55H9.5V11.45H7.95V13H6.05V11.45H4.5V9.55H6.05Z", "l|O 17 8.55 1.05", "l|O 15.05 10.5 1.05", "l|O 18.95 10.5 1.05", "l|O 17 12.45 1.05" } } },
            { "mediatabjump", new object[] { new int[] { 0xFFD0B8, 0xFF7A59, 0xE23B6E, 0xFFD0B8 }, new string[] { "d|M3.4 7L4.5 4.2C4.7 3.7 5.2 3.4 5.7 3.4H11.3C11.8 3.4 12.3 3.7 12.5 4.2L13.6 7Z", "m|M2 8.8C2 7.7 2.9 6.8 4 6.8H20C21.1 6.8 22 7.7 22 8.8V18.4C22 19.5 21.1 20.4 20 20.4H4C2.9 20.4 2 19.5 2 18.4Z", "l|M10 10.3C10 9.6 10.7 9.2 11.3 9.6L15.9 12.6C16.4 12.9 16.4 13.7 15.9 14L11.3 17C10.7 17.4 10 17 10 16.3Z" } } },
            { "autozoom", new object[] { new int[] { 0xFFE7A3, 0xFFB938, 0xE8710C, 0xFFE7A3 }, new string[] { "d|M15.2 13.4L21.6 19.8C22.4 20.6 22.4 21.8 21.6 22.6C20.8 23.4 19.6 23.4 18.8 22.6L12.4 16.2Z", "m|O 9.8 9.8 8.2", "l|O 9.8 9.8 5.6", "d|M8.8 6.8H10.8V8.8H12.8V10.8H10.8V12.8H8.8V10.8H6.8V8.8H8.8Z" } } },
            { "startupminimizer", new object[] { new int[] { 0xA6F0D0, 0x2FC98E, 0x0C8C7C, 0xA6F0D0 }, new string[] { "m|M2 5C2 3.9 2.9 3 4 3H20C21.1 3 22 3.9 22 5V14.6C22 15.7 21.1 16.6 20 16.6H4C2.9 16.6 2 15.7 2 14.6Z", "d|M2 5C2 3.9 2.9 3 4 3H20C21.1 3 22 3.9 22 5V6.8H2Z", "l|M8.4 9.4H15.6C16.3 9.4 16.7 10.2 16.2 10.7L12.6 14C12.3 14.3 11.7 14.3 11.4 14L7.8 10.7C7.3 10.2 7.7 9.4 8.4 9.4Z", "d|M5.5 18.6H18.5C19.3 18.6 19.9 19.2 19.9 20C19.9 20.8 19.3 21.4 18.5 21.4H5.5C4.7 21.4 4.1 20.8 4.1 20C4.1 19.2 4.7 18.6 5.5 18.6Z" } } },
            { "focusguard", new object[] { new int[] { 0xB5F0FB, 0x22C3E6, 0x2B6FE0, 0xB5F0FB }, new string[] { "d|M12 1.8L4.2 4.8C3.6 5 3.2 5.6 3.2 6.2V11.2C3.2 16.2 6.8 20.2 12 22.4Z", "m|M12 1.8L19.8 4.8C20.4 5 20.8 5.6 20.8 6.2V11.2C20.8 16.2 17.2 20.2 12 22.4Z", "l|P 8.2 12.2 11 15 16 9.6 2.4" } } },
            { "soundmixer", new object[] { new int[] { 0xB4F8CB, 0x2BEA6A, 0x12A150, 0xB4F8CB }, new string[] {  } } },
            { "windowtabs", new object[] { new int[] { 0xCDD2FF, 0x7C8CFF, 0x4747D6, 0xCDD2FF }, new string[] { "l|M12.4 7.6V5.4C12.4 4.6 13 4 13.8 4H19.6C20.4 4 21 4.6 21 5.4V7.6Z", "d|M3 8.2V5.4C3 4.6 3.6 4 4.4 4H10.2C11 4 11.6 4.6 11.6 5.4V8.2Z", "m|M3 8H21V18.6C21 19.7 20.1 20.6 19 20.6H5C3.9 20.6 3 19.7 3 18.6Z", "l|M3 8H11.6V9.8H3Z" } } },
            { "gamemode", new object[] { new int[] { 0xDDF59A, 0xA3D93B, 0x3E9B2A, 0xDDF59A }, new string[] { "d|M14.2 1.6L4.1 13.2C3.7 13.7 4 14.4 4.7 14.4H10.9L13.2 10.2Z", "m|M10.9 14.4L9.6 22.4L19.9 10.8C20.3 10.3 20 9.6 19.3 9.6H13.2L14.2 1.6L13.2 10.2Z" } } },
            { "alltools", new object[] { new int[] { 0x86D9EA, 0x1FA2C4, 0x2459E0, 0x86D9EA }, new string[] { "d|M5.2 3H8.8C10.015 3 11 3.985 11 5.2V8.8C11 10.015 10.015 11 8.8 11H5.2C3.985 11 3 10.015 3 8.8V5.2C3 3.985 3.985 3 5.2 3Z", "m|M15.2 3H18.8C20.015 3 21 3.985 21 5.2V8.8C21 10.015 20.015 11 18.8 11H15.2C13.985 11 13 10.015 13 8.8V5.2C13 3.985 13.985 3 15.2 3Z", "m|M5.2 13H8.8C10.015 13 11 13.985 11 15.2V18.8C11 20.015 10.015 21 8.8 21H5.2C3.985 21 3 20.015 3 18.8V15.2C3 13.985 3.985 13 5.2 13Z", "l|M15.2 13H18.8C20.015 13 21 13.985 21 15.2V18.8C21 20.015 20.015 21 18.8 21H15.2C13.985 21 13 20.015 13 18.8V15.2C13 13.985 13.985 13 15.2 13Z" } } },
            { "profiles", new object[] { new int[] { 0xD8C4FF, 0xB07CFF, 0x7342E0, 0xD8C4FF }, new string[] { "d|M3.2 15.6L12 20.4L20.8 15.6L17.6 13.8L12 16.9L6.4 13.8Z", "m|M3.2 11.6L12 16.4L20.8 11.6L17.6 9.8L12 12.9L6.4 9.8Z", "l|M12 3L20.8 7.8L12 12.6L3.2 7.8Z" } } },
            { "appearance", new object[] { new int[] { 0xFFD0EA, 0xFF7AC6, 0xD63A9A, 0xFFD0EA }, new string[] { "m|M12 2.5C6.5 2.5 2.5 6.6 2.5 11.8C2.5 17.3 6.8 21.5 12 21.5C13.4 21.5 14.2 20.6 14.2 19.5C14.2 18.2 13.1 17.8 13.1 16.6C13.1 15.6 13.9 14.9 15 14.9H16.8C19.6 14.9 21.5 12.9 21.5 10.3C21.5 5.8 17.3 2.5 12 2.5Z", "w|O 7.4 11.2 1.6", "d|O 10.2 6.9 1.6", "l|O 15.2 7 1.6" } } },
            { "about", new object[] { new int[] { 0xDCE1EA, 0x98A2B5, 0x5D6679, 0xDCE1EA }, new string[] { "m|O 12 12 9.5", "w|O 12 7.6 1.4", "w|M12 10.2H12C12.663 10.2 13.2 10.737 13.2 11.4V16.6C13.2 17.263 12.663 17.8 12 17.8H12C11.337 17.8 10.8 17.263 10.8 16.6V11.4C10.8 10.737 11.337 10.2 12 10.2Z" } } },
            { "help", new object[] { new int[] { 0xC4E4FF, 0x4BA3F2, 0x1F66C9, 0xC4E4FF }, new string[] { "m|O 12 12 9.5", "w|P 9.1 9.5 9.5 8.2 10.5 7.2 12 6.9 13.5 7.2 14.6 8.2 14.9 9.5 14.4 10.8 13.2 11.7 12.3 12.5 12 13.6 12 14.2 2.3", "w|O 12 17.4 1.4" } } },
            { "mic", new object[] { new int[] { 0xFFC4CA, 0xFF5E6C, 0xC9264F, 0xFFC4CA }, new string[] { "d|M5 10.6H7C7 13.9 9.2 16.2 12 16.2C14.8 16.2 17 13.9 17 10.6H19C19 14.6 16.3 17.6 13 18.1V20H16C16.6 20 17 20.4 17 21C17 21.6 16.6 22 16 22H8C7.4 22 7 21.6 7 21C7 20.4 7.4 20 8 20H11V18.1C7.7 17.6 5 14.6 5 10.6Z", "m|M12 2H12C13.988 2 15.6 3.612 15.6 5.6V10.4C15.6 12.388 13.988 14 12 14H12C10.012 14 8.4 12.388 8.4 10.4V5.6C8.4 3.612 10.012 2 12 2Z", "l|M11.1 4.2H11.1C11.597 4.2 12 4.603 12 5.1V8.3C12 8.797 11.597 9.2 11.1 9.2H11.1C10.603 9.2 10.2 8.797 10.2 8.3V5.1C10.2 4.603 10.603 4.2 11.1 4.2Z" } } },
            { "micon", new object[] { new int[] { 0xB6F2C4, 0x34C759, 0x1E8E3E, 0xB6F2C4 }, new string[] { "d|M5 10.6H7C7 13.9 9.2 16.2 12 16.2C14.8 16.2 17 13.9 17 10.6H19C19 14.6 16.3 17.6 13 18.1V20H16C16.6 20 17 20.4 17 21C17 21.6 16.6 22 16 22H8C7.4 22 7 21.6 7 21C7 20.4 7.4 20 8 20H11V18.1C7.7 17.6 5 14.6 5 10.6Z", "m|M12 2H12C13.988 2 15.6 3.612 15.6 5.6V10.4C15.6 12.388 13.988 14 12 14H12C10.012 14 8.4 12.388 8.4 10.4V5.6C8.4 3.612 10.012 2 12 2Z", "l|M11.1 4.2H11.1C11.597 4.2 12 4.603 12 5.1V8.3C12 8.797 11.597 9.2 11.1 9.2H11.1C10.603 9.2 10.2 8.797 10.2 8.3V5.1C10.2 4.603 10.603 4.2 11.1 4.2Z" } } },
            { "micoff", new object[] { new int[] { 0xFFC4CA, 0xFF5E6C, 0xC9264F, 0xFFC4CA }, new string[] { "d|M5 10.6H7C7 13.9 9.2 16.2 12 16.2C14.8 16.2 17 13.9 17 10.6H19C19 14.6 16.3 17.6 13 18.1V20H16C16.6 20 17 20.4 17 21C17 21.6 16.6 22 16 22H8C7.4 22 7 21.6 7 21C7 20.4 7.4 20 8 20H11V18.1C7.7 17.6 5 14.6 5 10.6Z", "m|M12 2H12C13.988 2 15.6 3.612 15.6 5.6V10.4C15.6 12.388 13.988 14 12 14H12C10.012 14 8.4 12.388 8.4 10.4V5.6C8.4 3.612 10.012 2 12 2Z", "l|M11.1 4.2H11.1C11.597 4.2 12 4.603 12 5.1V8.3C12 8.797 11.597 9.2 11.1 9.2H11.1C10.603 9.2 10.2 8.797 10.2 8.3V5.1C10.2 4.603 10.603 4.2 11.1 4.2Z", "w|P 3.8 3.4 20.2 20.6 4.8", "d|P 3.8 3.4 20.2 20.6 2.4" } } },
            { "desktop", new object[] { new int[] { 0xFFC4E4, 0xF0489E, 0xB0226B, 0xFFC4E4 }, new string[] { "m|M4.9 3.5H19.1C20.426 3.5 21.5 4.574 21.5 5.9V14.3C21.5 15.626 20.426 16.7 19.1 16.7H4.9C3.574 16.7 2.5 15.626 2.5 14.3V5.9C2.5 4.574 3.574 3.5 4.9 3.5Z", "l|M5.9 5.8H18.1C18.708 5.8 19.2 6.292 19.2 6.9V13.3C19.2 13.908 18.708 14.4 18.1 14.4H5.9C5.292 14.4 4.8 13.908 4.8 13.3V6.9C4.8 6.292 5.292 5.8 5.9 5.8Z", "d|M11 16.2H13C13.331 16.2 13.6 16.469 13.6 16.8V19.2C13.6 19.531 13.331 19.8 13 19.8H11C10.669 19.8 10.4 19.531 10.4 19.2V16.8C10.4 16.469 10.669 16.2 11 16.2Z", "d|M8.1 19.2H15.9C16.508 19.2 17 19.692 17 20.3V20.3C17 20.908 16.508 21.4 15.9 21.4H8.1C7.492 21.4 7 20.908 7 20.3V20.3C7 19.692 7.492 19.2 8.1 19.2Z" } } },
            { "privacy", new object[] { new int[] { 0xBFE3FF, 0x3A9BF0, 0x1F5FC0, 0xBFE3FF }, new string[] { "d|M7.6 10.4V7.6C7.6 5.2 9.6 3.2 12 3.2C14.4 3.2 16.4 5.2 16.4 7.6V10.4H14.4V7.6C14.4 6.3 13.3 5.2 12 5.2C10.7 5.2 9.6 6.3 9.6 7.6V10.4Z", "m|M7 10H17C18.436 10 19.6 11.164 19.6 12.6V19C19.6 20.436 18.436 21.6 17 21.6H7C5.564 21.6 4.4 20.436 4.4 19V12.6C4.4 11.164 5.564 10 7 10Z", "l|O 12 14.9 1.7", "l|M12 15H12C12.442 15 12.8 15.358 12.8 15.8V17.8C12.8 18.242 12.442 18.6 12 18.6H12C11.558 18.6 11.2 18.242 11.2 17.8V15.8C11.2 15.358 11.558 15 12 15Z" } } },
            { "location", new object[] { new int[] { 0xB8DCFF, 0x3D8BFF, 0x1D4FD1, 0xB8DCFF }, new string[] { "m|M12 2C8 2 4.8 5.1 4.8 9.1C4.8 14 12 22 12 22C12 22 19.2 14 19.2 9.1C19.2 5.1 16 2 12 2Z", "d|M12 2C16 2 19.2 5.1 19.2 9.1C19.2 14 12 22 12 22Z", "w|O 12 9.2 2.9" } } },
            { "locationoff", new object[] { new int[] { 0xFFC4CA, 0xFF5E6C, 0xC9264F, 0xFFC4CA }, new string[] { "m|M12 2C8 2 4.8 5.1 4.8 9.1C4.8 14 12 22 12 22C12 22 19.2 14 19.2 9.1C19.2 5.1 16 2 12 2Z", "d|M12 2C16 2 19.2 5.1 19.2 9.1C19.2 14 12 22 12 22Z", "w|O 12 9.2 2.9", "w|P 3.8 3.4 20.2 20.6 4.8", "d|P 3.8 3.4 20.2 20.6 2.4" } } },
            { "camera", new object[] { new int[] { 0xFFD9BD, 0xFF8A4C, 0xD4521C, 0xFFD9BD }, new string[] { "d|M8.2 6L9.3 4.2C9.6 3.7 10.1 3.4 10.7 3.4H13.3C13.9 3.4 14.4 3.7 14.7 4.2L15.8 6Z", "m|M5 5.4H19C20.657 5.4 22 6.743 22 8.4V17.4C22 19.057 20.657 20.4 19 20.4H5C3.343 20.4 2 19.057 2 17.4V8.4C2 6.743 3.343 5.4 5 5.4Z", "d|O 12 12.9 4.7", "l|O 12 12.9 2.7", "l|O 18.2 8.6 1" } } },
            { "cameraoff", new object[] { new int[] { 0xFFC4CA, 0xFF5E6C, 0xC9264F, 0xFFC4CA }, new string[] { "d|M8.2 6L9.3 4.2C9.6 3.7 10.1 3.4 10.7 3.4H13.3C13.9 3.4 14.4 3.7 14.7 4.2L15.8 6Z", "m|M5 5.4H19C20.657 5.4 22 6.743 22 8.4V17.4C22 19.057 20.657 20.4 19 20.4H5C3.343 20.4 2 19.057 2 17.4V8.4C2 6.743 3.343 5.4 5 5.4Z", "d|O 12 12.9 4.7", "l|O 12 12.9 2.7", "l|O 18.2 8.6 1", "w|P 3.8 3.4 20.2 20.6 4.8", "d|P 3.8 3.4 20.2 20.6 2.4" } } },
            { "defender", new object[] { new int[] { 0xB9F0C9, 0x2EBD62, 0x147A3C, 0xB9F0C9 }, new string[] { "m|M12 1.8L3.8 5V11.2C3.8 16.4 7.3 20.6 12 22.4C16.7 20.6 20.2 16.4 20.2 11.2V5Z", "d|M12 1.8L20.2 5V11.2C20.2 16.4 16.7 20.6 12 22.4Z", "l|M12 5.4L7 7.3V11.4C7 14.9 9.1 17.8 12 19.1Z" } } },
            { "defenderoff", new object[] { new int[] { 0xFFC4CA, 0xFF5E6C, 0xC9264F, 0xFFC4CA }, new string[] { "m|M12 1.8L3.8 5V11.2C3.8 16.4 7.3 20.6 12 22.4C16.7 20.6 20.2 16.4 20.2 11.2V5Z", "d|M12 1.8L20.2 5V11.2C20.2 16.4 16.7 20.6 12 22.4Z", "l|M12 5.4L7 7.3V11.4C7 14.9 9.1 17.8 12 19.1Z", "w|P 3.8 3.4 20.2 20.6 4.8", "d|P 3.8 3.4 20.2 20.6 2.4" } } },
            { "mouse", new object[] { new int[] { 0xCFD6FF, 0x8B9BFF, 0x4F5BD5, 0xCFD6FF }, new string[] { "m|M12 2H12C15.59 2 18.5 4.91 18.5 8.5V15.5C18.5 19.09 15.59 22 12 22H12C8.41 22 5.5 19.09 5.5 15.5V8.5C5.5 4.91 8.41 2 12 2Z", "d|M12 2C8.4 2 5.5 4.9 5.5 8.5V10H12Z", "l|M12 5.2H12C12.552 5.2 13 5.648 13 6.2V8.8C13 9.352 12.552 9.8 12 9.8H12C11.448 9.8 11 9.352 11 8.8V6.2C11 5.648 11.448 5.2 12 5.2Z" } } },
            { "glow", new object[] { new int[] { 0xFFD0EA, 0xFF7AC6, 0xD63A9A, 0xFFD0EA }, new string[] { "m|M12 2.5L13.9 8.6C14.2 9.5 14.5 9.8 15.4 10.1L21.5 12L15.4 13.9C14.5 14.2 14.2 14.5 13.9 15.4L12 21.5L10.1 15.4C9.8 14.5 9.5 14.2 8.6 13.9L2.5 12L8.6 10.1C9.5 9.8 9.8 9.5 10.1 8.6Z", "l|O 12 12 2.4", "d|O 19 5 1.6" } } },
    };

    public static bool Has(string id) { return Table.ContainsKey(id); }

    // The parts of a glyph, each "role|data": role d deep, m mid, l light, a accent, w white, p pearl; data is
    // absolute M L H V C Z path data, "O cx cy r" for a circle or "P x y x y ... width" for a round line.
    public static string[] PartsOf(string id) { return (string[])Table[id][1]; }

    public static System.Drawing.Color Rgb(int v) { return System.Drawing.Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }

    // Light, mid, deep and accent for a tool.
    public static System.Drawing.Color[] Tones(string id)
    {
        var t = (int[])Table[id][0];
        return new[] { Rgb(t[0]), Rgb(t[1]), Rgb(t[2]), Rgb(t[3]) };
    }

    // Light, mid and deep shades of any colour (a Game Mode mode's colour, or grey for "off").
    public static System.Drawing.Color[] Tones(System.Drawing.Color c)
    {
        return new[] { Mix(c, System.Drawing.Color.White, 0.55f), c, Mix(c, System.Drawing.Color.Black, 0.3f), Mix(c, System.Drawing.Color.White, 0.8f) };
    }

    static System.Drawing.Color Mix(System.Drawing.Color a, System.Drawing.Color b, float f)
    {
        return System.Drawing.Color.FromArgb(255, (int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));
    }

    // A tool's icon as a square bitmap. tones: null for the tool's own colours. It's drawn 8 times larger
    // (4 or 2 times for big sizes) and averaged down, so each edge pixel gets exactly the share of colour it
    // covers; a glyph with hints is also fitted to the square and has its key edges on whole pixels.
    public static System.Drawing.Bitmap Draw(string id, int size, System.Drawing.Color[] tones, bool darkTaskbar)
    {
        int k = size <= 64 ? 8 : size <= 128 ? 4 : 2;
        using (var big = new System.Drawing.Bitmap(size * k, size * k, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        {
            using (var g = System.Drawing.Graphics.FromImage(big))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.Clear(System.Drawing.Color.Transparent);
                g.ScaleTransform(k, k);
                if (id == "soundmixer") PaintMixer(g, size / 24f, 0.6f, false, darkTaskbar);
                else Paint(g, id, Map.For(id, size), tones ?? Tones(id));
            }
            return Shrink(big, k);
        }
    }

    // Averages each k x k block of a premultiplied bitmap into one pixel.
    static System.Drawing.Bitmap Shrink(System.Drawing.Bitmap big, int k)
    {
        int n = big.Width / k, kk = k * k;
        var bd = big.LockBits(new System.Drawing.Rectangle(0, 0, big.Width, big.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        int stride = bd.Stride;
        var src = new byte[stride * big.Height];
        System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, src, 0, src.Length);
        big.UnlockBits(bd);
        var small = new System.Drawing.Bitmap(n, n, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var sd = small.LockBits(new System.Drawing.Rectangle(0, 0, n, n), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var dst = new byte[sd.Stride * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int b = 0, gr = 0, r = 0, a = 0;
                for (int j = 0; j < k; j++)
                {
                    int p = (y * k + j) * stride + x * k * 4;
                    for (int i = 0; i < k; i++, p += 4) { b += src[p]; gr += src[p + 1]; r += src[p + 2]; a += src[p + 3]; }
                }
                if (a == 0) continue;
                int o = y * sd.Stride + x * 4;
                dst[o] = (byte)System.Math.Min(255, (b * 255 + a / 2) / a);
                dst[o + 1] = (byte)System.Math.Min(255, (gr * 255 + a / 2) / a);
                dst[o + 2] = (byte)System.Math.Min(255, (r * 255 + a / 2) / a);
                dst[o + 3] = (byte)((a + kk / 2) / kk);
            }
        System.Runtime.InteropServices.Marshal.Copy(dst, 0, sd.Scan0, dst.Length);
        small.UnlockBits(sd);
        return small;
    }

    // From the 24-unit grid to pixels: a plain scale, or for a glyph with hints, fitted to the square (a margin of
    // 1 px for every 64) and centred, with its key edges moved onto whole pixels and the rest stretched to suit.
    public class Map
    {
        float s, ox, oy;
        float[] xu, xp, yu, yp;
        public Map(float scale) { s = scale; }
        public float Scale { get { return s; } }

        public static Map For(string id, int size)
        {
            var o = Table[id];
            if (o.Length < 3) return new Map(size / 24f);
            var h = (float[][])o[2];
            float[] b = h[0];
            int pad = size / 64;
            var m = new Map((size - 2 * pad) / (b[2] - b[0]));
            m.ox = pad - b[0] * m.s;
            m.oy = (float)System.Math.Round((size - (b[3] - b[1]) * m.s) / 2) - b[1] * m.s;
            Snap(m.ox, m.s, b[0], b[2], h[1], out m.xu, out m.xp);
            Snap(m.oy, m.s, b[1], b[3], h[2], out m.yu, out m.yp);
            return m;
        }

        static void Snap(float off, float s, float lo, float hi, float[] keys, out float[] u, out float[] p)
        {
            var all = new System.Collections.Generic.SortedSet<float>(keys);
            all.Add(lo); all.Add(hi);
            u = new float[all.Count]; p = new float[all.Count];
            int i = 0;
            float last = float.MinValue;
            foreach (float v in all)
            {
                float px = (float)System.Math.Round(v * s + off);
                if (px < last) px = last;
                u[i] = v; p[i] = px; last = px; i++;
            }
        }

        public float X(float v) { return xu == null ? v * s + ox : Through(xu, xp, v); }
        public float Y(float v) { return yu == null ? v * s + oy : Through(yu, yp, v); }

        static float Through(float[] u, float[] p, float v)
        {
            int i = 0;
            while (i < u.Length - 2 && v > u[i + 1]) i++;
            return p[i] + (v - u[i]) * (p[i + 1] - p[i]) / (u[i + 1] - u[i]);
        }
    }

    public static void Paint(System.Drawing.Graphics g, string id, float s, System.Drawing.Color[] tones)
    {
        Paint(g, id, new Map(s), tones);
    }

    public static void Paint(System.Drawing.Graphics g, string id, Map m, System.Drawing.Color[] tones)
    {
        foreach (string part in (string[])Table[id][1])
        {
            char role = part[0];
            string data = part.Substring(2);
            var c = role == 'w' ? System.Drawing.Color.White : role == 'a' || role == 'p' ? tones[3] : role == 'l' ? tones[0] : role == 'm' ? tones[1] : tones[2];
            var n = Numbers(data);
            if (data[0] == 'O')
            {
                float l = m.X(n[0] - n[2]), r = m.X(n[0] + n[2]), t = m.Y(n[1] - n[2]), b = m.Y(n[1] + n[2]);
                if (role == 'p') Pearl(g, (l + r) / 2, (t + b) / 2, (r - l + b - t) / 4, c);
                else using (var br = new System.Drawing.SolidBrush(c)) g.FillEllipse(br, l, t, r - l, b - t);
            }
            else if (data[0] == 'P')
                using (var pen = new System.Drawing.Pen(c, n[n.Count - 1] * m.Scale))
                {
                    pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                    var pts = new System.Drawing.PointF[(n.Count - 1) / 2];
                    for (int i = 0; i < pts.Length; i++) pts[i] = new System.Drawing.PointF(m.X(n[2 * i]), m.Y(n[2 * i + 1]));
                    g.DrawLines(pen, pts);
                }
            else
                using (var path = Path(data, m))
                using (var br = new System.Drawing.SolidBrush(c)) g.FillPath(br, path);
        }
    }

    // Highlight, body and edge colours of a pearl in colour c.
    public static System.Drawing.Color[] PearlTones(System.Drawing.Color c)
    {
        return new[] { Mix(c, System.Drawing.Color.White, 0.75f), c, Mix(c, System.Drawing.Color.FromArgb(0x96, 0x5A, 0x32), 0.75f) };
    }

    // The pearl, lit from the upper left: a soft gradient from a pale centre to a warmer edge, and a white glint.
    // When the pearl is only a few pixels across the glint is a clean bright block of about 2 x 2 whole pixels.
    static void Pearl(System.Drawing.Graphics g, float cx, float cy, float r, System.Drawing.Color c)
    {
        var t = PearlTones(c);
        float fx = cx + -0.38f * r, fy = cy + -0.42f * r, fr = 1.6f * r;
        var state = g.Save();
        using (var disc = new System.Drawing.Drawing2D.GraphicsPath())
        {
            disc.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
            using (var light = new System.Drawing.Drawing2D.GraphicsPath())
            {
                light.AddEllipse(fx - fr, fy - fr, 2 * fr, 2 * fr);
                using (var br = new System.Drawing.Drawing2D.PathGradientBrush(light))
                {
                    br.CenterPoint = new System.Drawing.PointF(fx, fy);
                    var blend = new System.Drawing.Drawing2D.ColorBlend(3);
                    blend.Colors = new[] { t[2], t[1], t[0] };
                    blend.Positions = new[] { 0f, 0.6f, 1f };
                    br.InterpolationColors = blend;
                    g.FillPath(br, disc);
                }
            }
            g.SetClip(disc, System.Drawing.Drawing2D.CombineMode.Intersect);
        }
        float gx = cx + -0.38f * r, gy = cy + -0.38f * r, rx = 0.42f * r, ry = 0.3f * r;
        if (r < 5) { gx = (float)System.Math.Round(gx); gy = (float)System.Math.Round(gy); rx = System.Math.Max(rx, 1f); ry = System.Math.Max(ry, 0.75f); }
        g.TranslateTransform(gx, gy);
        g.RotateTransform(-38f);
        using (var glint = new System.Drawing.Drawing2D.GraphicsPath())
        {
            glint.AddEllipse(-rx * 1.12f, -ry * 1.12f, rx * 2.24f, ry * 2.24f);
            using (var br = new System.Drawing.Drawing2D.PathGradientBrush(glint))
            {
                br.CenterPoint = new System.Drawing.PointF(0, 0);
                br.CenterColor = System.Drawing.Color.White;
                br.SurroundColors = new[] { System.Drawing.Color.FromArgb(0, 255, 255, 255) };
                var fade = new System.Drawing.Drawing2D.Blend(3);
                fade.Factors = new[] { 0f, 1f, 1f };
                fade.Positions = new[] { 0f, 0.55f, 1f };
                br.Blend = fade;
                g.FillPath(br, glint);
            }
        }
        g.Restore(state);
    }

    // Sound Mixer's shape on the 24 grid (from MIXER in scripts/icons.py): x0, x1, line, slider y, speaker y,
    // knob radius, knob gap, speaker x, box w, box h, cone w, cone h, wave width, wave radii (2), muted x half, x width.
    public static readonly float[] MixerShape = { 2.2f, 21.8f, 2.4f, 6.6f, 16.6f, 4.1f, 0.9f, 8.4f, 2.4f, 3.6f, 3.4f, 8.4f, 2.2f, 3.4f, 6.4f, 2.0f, 1.8f };

    // Sound Mixer: a slider above a speaker. The lines are in the taskbar's ink (white on a dark taskbar); the
    // knob, speaker and sound waves are green. The knob slides along the top line with the volume, with a clear
    // gap either side so it stands out. Muted, it turns grey and a round red badge with a white x sits over the
    // speaker, so it reads as off at a glance even at 16 px (a green x where the waves were was too easy to miss).
    // Lines land on whole pixels, so they stay sharp at every scale.
    public static void PaintMixer(System.Drawing.Graphics g, float s, float vol, bool muted, bool darkTaskbar)
    {
        var t = Tones("soundmixer");
        var ink = darkTaskbar ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(0x1B, 0x1B, 0x21);
        var green = darkTaskbar ? t[1] : t[2];
        if (muted) green = darkTaskbar ? System.Drawing.Color.FromArgb(0x9A, 0x9A, 0x9A) : System.Drawing.Color.FromArgb(0x80, 0x80, 0x86);
        var m = MixerShape;
        float x0 = m[0], x1 = m[1], kr = m[5], gap = m[6], sx = m[7];
        vol = System.Math.Max(0, System.Math.Min(1, vol));
        float kx = x0 + kr + vol * (x1 - x0 - 2 * kr);
        float lw = Whole(m[2] * s);
        float ty = SnapLine(m[3] * s, lw), by = SnapLine(m[4] * s, lw);
        float bw = m[8], bh = m[9], cw = m[10], ch = m[11];
        float mouth = sx + bw + cw;
        using (var line = new System.Drawing.Pen(ink, lw))
        using (var fill = new System.Drawing.SolidBrush(green))
        {
            line.StartCap = line.EndCap = System.Drawing.Drawing2D.LineCap.Round;
            System.Action<float, float, float> bar = (xa, xb, y) =>
            {
                float a = xa * s + lw / 2, b = xb * s - lw / 2;
                if (b > a) g.DrawLine(line, a, y, b, y);
            };
            bar(x0, kx - kr - gap, ty);
            bar(kx + kr + gap, x1, ty);
            bar(x0, sx - 1.4f, by);
            g.FillEllipse(fill, (kx - kr) * s, ty - kr * s, 2 * kr * s, 2 * kr * s);
            float c = by / s;
            g.FillPolygon(fill, new[] {
                new System.Drawing.PointF(sx * s, (c - bh / 2) * s), new System.Drawing.PointF((sx + bw) * s, (c - bh / 2) * s),
                new System.Drawing.PointF(mouth * s, (c - ch / 2) * s), new System.Drawing.PointF(mouth * s, (c + ch / 2) * s),
                new System.Drawing.PointF((sx + bw) * s, (c + bh / 2) * s), new System.Drawing.PointF(sx * s, (c + bh / 2) * s) });
            if (muted)
            {
                // The badge, with a clear ring cut around it so it stands apart from the grey shape below.
                var red = darkTaskbar ? System.Drawing.Color.FromArgb(0xFF, 0x4D, 0x4F) : System.Drawing.Color.FromArgb(0xD1, 0x34, 0x38);
                float bc = 17f * s, br = 6.6f * s, cut = 1.4f * s;
                var mode = g.CompositingMode;
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                using (var clear = new System.Drawing.SolidBrush(System.Drawing.Color.Transparent))
                    g.FillEllipse(clear, bc - br - cut, bc - br - cut, 2 * (br + cut), 2 * (br + cut));
                g.CompositingMode = mode;
                using (var dot = new System.Drawing.SolidBrush(red)) g.FillEllipse(dot, bc - br, bc - br, 2 * br, 2 * br);
                using (var cross = new System.Drawing.Pen(System.Drawing.Color.White, System.Math.Max(1f, 2.0f * s)))
                {
                    cross.StartCap = cross.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    float h = 2.5f * s;
                    g.DrawLine(cross, bc - h, bc - h, bc + h, bc + h);
                    g.DrawLine(cross, bc + h, bc - h, bc - h, bc + h);
                }
            }
            else
                using (var wave = new System.Drawing.Pen(green, Whole(m[12] * s)))
                {
                    wave.StartCap = wave.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    float wx = (mouth - 0.6f) * s;
                    for (int i = 13; i <= 14; i++)
                    {
                        float r = m[i] * s - wave.Width / 2;
                        g.DrawArc(wave, wx - r, by - r, 2 * r, 2 * r, -48, 96);
                    }
                }
        }
    }

    // A pen width in whole pixels (at least one).
    static float Whole(float w) { return (float)System.Math.Max(1, System.Math.Round(w)); }

    // Moves a line's centre so a line w pixels wide covers whole pixels: on a pixel centre for odd widths,
    // on a pixel edge for even ones.
    static float SnapLine(float c, float w)
    {
        float edge = (float)System.Math.Round(c - w / 2);
        return edge + w / 2;
    }

    // Sound Mixer's tray icon at a real pixel size, drawn large and averaged down like the other glyphs.
    public static System.Drawing.Bitmap DrawMixer(int size, float vol, bool muted, bool darkTaskbar)
    {
        int k = size <= 64 ? 8 : size <= 128 ? 4 : 2;
        using (var big = new System.Drawing.Bitmap(size * k, size * k, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        {
            using (var g = System.Drawing.Graphics.FromImage(big))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.Clear(System.Drawing.Color.Transparent);
                g.ScaleTransform(k, k);
                PaintMixer(g, size / 24f, vol, muted, darkTaskbar);
            }
            return Shrink(big, k);
        }
    }

    static System.Collections.Generic.List<float> Numbers(string data)
    {
        var list = new System.Collections.Generic.List<float>();
        foreach (var m in System.Text.RegularExpressions.Regex.Matches(data, @"-?(\d+\.?\d*|\.\d+)"))
            list.Add(float.Parse(((System.Text.RegularExpressions.Match)m).Value, System.Globalization.CultureInfo.InvariantCulture));
        return list;
    }

    // Absolute M L H V C Z path data, through a Map.
    static System.Drawing.Drawing2D.GraphicsPath Path(string data, Map t)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        float x = 0, y = 0, sx = 0, sy = 0;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(data, @"[MLHVCZ][^MLHVCZ]*"))
        {
            char cmd = m.Value[0];
            var n = Numbers(m.Value.Substring(1));
            switch (cmd)
            {
                case 'M': p.StartFigure(); x = sx = n[0]; y = sy = n[1]; for (int i = 2; i + 1 < n.Count; i += 2) { p.AddLine(t.X(x), t.Y(y), t.X(n[i]), t.Y(n[i + 1])); x = n[i]; y = n[i + 1]; } break;
                case 'L': for (int i = 0; i + 1 < n.Count; i += 2) { p.AddLine(t.X(x), t.Y(y), t.X(n[i]), t.Y(n[i + 1])); x = n[i]; y = n[i + 1]; } break;
                case 'H': foreach (float v in n) { p.AddLine(t.X(x), t.Y(y), t.X(v), t.Y(y)); x = v; } break;
                case 'V': foreach (float v in n) { p.AddLine(t.X(x), t.Y(y), t.X(x), t.Y(v)); y = v; } break;
                case 'C':
                    for (int i = 0; i + 5 < n.Count; i += 6)
                    {
                        p.AddBezier(t.X(x), t.Y(y), t.X(n[i]), t.Y(n[i + 1]), t.X(n[i + 2]), t.Y(n[i + 3]), t.X(n[i + 4]), t.Y(n[i + 5]));
                        x = n[i + 4]; y = n[i + 5];
                    }
                    break;
                case 'Z': p.CloseFigure(); x = sx; y = sy; break;
            }
        }
        return p;
    }

    // A .ico holding a PNG image for every size Windows asks for, at every display scale up to 300%, each drawn for
    // its own size so Windows never has to stretch one.
    public static void WriteIco(string file, System.Func<int, System.Drawing.Bitmap> draw)
    {
        int[] sizes = { 16, 20, 24, 28, 30, 32, 36, 40, 42, 48, 56, 60, 64, 72, 80, 96, 128, 256 };
        var images = new System.Collections.Generic.List<byte[]>();
        foreach (int size in sizes)
            using (var bmp = draw(size))
            using (var ms = new System.IO.MemoryStream())
            {
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                images.Add(ms.ToArray());
            }
        using (var f = System.IO.File.Create(file))
        using (var w = new System.IO.BinaryWriter(f))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(images[i].Length); w.Write(offset);
                offset += images[i].Length;
            }
            foreach (var img in images) w.Write(img);
        }
    }
}
// </oyster-glyphs>
