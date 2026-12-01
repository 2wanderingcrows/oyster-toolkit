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
// It never goes online. Built on your PC with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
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
            "GameMode", "OysterToolkit", "WindowsUnlockedToolkit", "LeanbackMode", "MediaTabJump", "AutoZoom", "MicMute", "FocusGuard", "SoundMixer",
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
        // An icon in the mode's colour: a rounded tile with two pause bars.
        public static Bitmap IconImage(Color color, int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size / 256f, pad = 14 * s, r = 58 * s;
                var rect = new RectangleF(pad, pad, size - pad * 2, size - pad * 2);
                using (var path = Round(rect, r))
                using (var b = new LinearGradientBrush(rect, Lighten(color, 0.18f), Darken(color, 0.28f), 60f))
                    g.FillPath(b, path);
                using (var white = new SolidBrush(Color.White))
                {
                    float bw = 34 * s, bh = 104 * s, cy = size / 2f;
                    using (var p1 = Round(new RectangleF(size / 2f - 14 * s - bw, cy - bh / 2, bw, bh), 12 * s)) g.FillPath(white, p1);
                    using (var p2 = Round(new RectangleF(size / 2f + 14 * s, cy - bh / 2, bw, bh), 12 * s)) g.FillPath(white, p2);
                }
            }
            return bmp;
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
