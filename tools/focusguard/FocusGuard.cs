// Focus Guard  (part of Oyster Toolkit)
// ---------------------------------------------------------------------------
// Stops windows from jumping in front of you while you type. When an app grabs the focus by itself
// (an installer finishing, a chat app, an update prompt) and you were typing a moment ago, Focus Guard
// puts you straight back where you were and makes the other app's taskbar button flash instead.
//
// It only steps in when the switch wasn't yours. Anything you do yourself always goes through: a click,
// Alt+Tab, the Windows key, Enter, a shortcut with Ctrl, Alt or Windows, a function key. Windows from the
// app you are typing in (its own dialogs and new windows) always go through too.
//
// settings.ini, next to this program (the toolkit tray app edits it; you can too; changes apply within a second):
//   TypingSeconds=2       how long after your last keystroke counts as "typing"
//   Flash=true            flash the taskbar button of a window that was held back
//   Allow=<process name>  this app may always come to the front (one line per app, process name without .exe)
//   Never=<process name>  this app never comes to the front by itself, even when you aren't typing
//   Log=true              keep log.txt
//
// recent.txt, written next to it for the toolkit tray app: the last windows held back, one per line:
//   <local time>|<process name>|<app name>|typing or never
//
// Options:  --exit   close the running copy (installer, uninstaller, toolkit)
//
// It doesn't record what you type: it only notes when a key was pressed and whether it was a shortcut.
// It never goes online. Built on your PC with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace FocusGuard
{
    static class Native
    {
        public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        public delegate void TimerProc(IntPtr hwnd, uint msg, IntPtr id, uint time);

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }

        [StructLayout(LayoutKind.Sequential)]
        public struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags, uCount, dwTimeout; }

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] public static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG msg);
        [DllImport("user32.dll")] public static extern IntPtr DispatchMessage(ref MSG msg);
        [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint thread, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern void PostQuitMessage(int code);
        [DllImport("user32.dll")] public static extern IntPtr SetTimer(IntPtr hwnd, IntPtr id, uint ms, TimerProc proc);
        [DllImport("user32.dll")] public static extern bool KillTimer(IntPtr hwnd, IntPtr id);
        [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr hwnd, bool altTab);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint to, bool on);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
        [DllImport("user32.dll")] public static extern bool FlashWindowEx(ref FLASHWINFO info);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder path, ref uint size);

        public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        public const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
        public const uint WM_QUIT = 0x12, GA_ROOT = 2, GA_ROOTOWNER = 3, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint FLASHW_TRAY = 2, FLASHW_TIMERNOFG = 12;
    }

    // What the keyboard and mouse were doing, written by the input thread and read by the main thread.
    // Only times are kept, never which keys.
    static class Input
    {
        public static volatile int LastTyped = Environment.TickCount - 600000;    // a plain key (letters, digits, space...)
        public static volatile int LastCommand = Environment.TickCount - 600000;  // a click, Enter, a shortcut, Alt+Tab, Windows key...
        public static IntPtr TypedIn;                                              // the window that had the focus when you last typed
        static bool ctrl, lalt, ralt, win;

        static IntPtr kbHook, mouseHook;
        static Native.HookProc kbProc, mouseProc;   // kept alive while the hooks are in place
        public static uint ThreadId;

        public static void Run()
        {
            ThreadId = Native.GetCurrentThreadId();
            kbProc = OnKey;
            mouseProc = OnMouse;
            IntPtr mod = Native.GetModuleHandle(null);
            kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, mod, 0);
            mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, mouseProc, mod, 0);
            if (kbHook == IntPtr.Zero || mouseHook == IntPtr.Zero) Program.Log("Couldn't watch the keyboard and mouse (error " + Marshal.GetLastWin32Error() + ").");
            Native.MSG msg;
            while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg); }
            if (kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(kbHook);
            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
        }

        static IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                try
                {
                    int m = wParam.ToInt32();
                    bool down = m == 0x100 || m == 0x104, up = m == 0x101 || m == 0x105;
                    uint vk = (uint)Marshal.ReadInt32(lParam);
                    if (down) Key(vk); else if (up) KeyUp(vk);
                }
                catch { }
            }
            return Native.CallNextHookEx(kbHook, code, wParam, lParam);
        }

        static void KeyUp(uint vk)
        {
            switch (vk)
            {
                case 0x11: case 0xA2: case 0xA3: ctrl = false; break;
                case 0x12: case 0xA4: lalt = false; LastCommand = Environment.TickCount; break; // releasing Alt finishes Alt+Tab
                case 0xA5: ralt = false; break;
                case 0x5B: case 0x5C: win = false; LastCommand = Environment.TickCount; break;  // releasing Windows opens Start
            }
        }

        static void Key(uint vk)
        {
            switch (vk)
            {
                case 0x11: case 0xA2: case 0xA3: ctrl = true; return;
                case 0x12: case 0xA4: lalt = true; LastCommand = Environment.TickCount; return;
                case 0xA5: ralt = true; return;                       // AltGr types characters on many layouts
                case 0x5B: case 0x5C: win = true; LastCommand = Environment.TickCount; return;
                case 0x10: case 0xA0: case 0xA1: case 0x14: case 0x90: case 0x91: return; // Shift, Caps Lock, Num Lock, Scroll Lock
            }
            bool shortcut = win || lalt || (ctrl && !ralt);
            bool command = shortcut
                || vk == 0x0D || vk == 0x1B                  // Enter, Esc
                || (vk >= 0x70 && vk <= 0x87)                // F1-F24
                || vk == 0x5D || vk == 0x5F || vk == 0x2C    // menu key, sleep, Print Screen
                || (vk >= 0xA6 && vk <= 0xB7);               // browser, volume, media and launch keys
            int now = Environment.TickCount;
            if (command) LastCommand = now;
            else { TypedIn = Native.GetForegroundWindow(); LastTyped = now; }
        }

        static IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                int m = wParam.ToInt32();
                if (m == 0x201 || m == 0x204 || m == 0x207 || m == 0x20B) LastCommand = Environment.TickCount;
            }
            return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
        }
    }

    class Settings
    {
        public int TypingMs = 2000;
        public bool Flash = true, Log = true;
        public HashSet<string> Allow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Never = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static Settings Read(string path)
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(path)) return s;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant(), value = line.Substring(eq + 1).Trim();
                    if (key == "allow" || key == "never")
                    {
                        if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) value = value.Substring(0, value.Length - 4);
                        if (value.Length > 0) (key == "allow" ? s.Allow : s.Never).Add(value);
                    }
                    else if (key == "typingseconds")
                    {
                        double d;
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.TypingMs = (int)(Math.Max(0.5, Math.Min(10, d)) * 1000);
                    }
                    else if (key == "flash") s.Flash = !IsFalse(value);
                    else if (key == "log") s.Log = !IsFalse(value);
                }
            }
            catch (Exception ex) { Program.Log("Couldn't read settings.ini: " + ex.Message); }
            return s;
        }

        static bool IsFalse(string v) { v = v.ToLowerInvariant(); return v == "false" || v == "0" || v == "no" || v == "off"; }
    }

    static class Guard
    {
        // A click or shortcut this recent means the switch was yours. So does one a little longer ago, if you
        // haven't typed since (an app you opened with a shortcut can take a few seconds to show up).
        const int YoursMs = 1000, YoursUntypedMs = 6000;

        // Parts of Windows itself (Start, search, Alt+Tab, the taskbar, the lock screen...). They always go through,
        // and anything opened from them does too.
        static readonly HashSet<string> ShellProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "SearchHost", "SearchApp", "SearchUI", "StartMenuExperienceHost", "ShellExperienceHost", "ShellHost", "LockApp", "LogonUI",
            "TextInputHost", "consent", "CredentialUIBroker", "ScreenClippingHost", "Taskmgr", "FocusGuard", "OysterToolkit", "WindowsUnlockedToolkit",
            "PowerToys.PowerLauncher", "PowerToys.PowerAccent", "Flow.Launcher", "Keypirinha", "Listary", "Wox", "Everything"
        };
        static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.Ordinal) {
            "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "MultitaskingViewFrame", "XamlExplorerHostIslandWindow", "TaskSwitcherWnd",
            "ForegroundStaging", "Progman", "WorkerW", "#32768", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland"
        };

        public static Settings Cfg = new Settings();
        static IntPtr current;      // the window that last had the focus legitimately
        static readonly Dictionary<IntPtr, List<int>> fights = new Dictionary<IntPtr, List<int>>();
        static readonly Dictionary<IntPtr, int> givenUp = new Dictionary<IntPtr, int>();
        static int busy;

        public static void Start() { current = Native.GetForegroundWindow(); }

        public static void OnForeground(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || busy > 0) return;
            IntPtr prev = current;
            if (hwnd == prev) return;
            if (Native.GetForegroundWindow() != hwnd) return;   // already gone again; the next switch will say where to
            string why = Decide(hwnd, prev);
            if (why == null) { current = hwnd; return; }
            Block(hwnd, prev, why);
        }

        // Returns null to let the switch happen, or the reason to hold the window back.
        static string Decide(IntPtr hwnd, IntPtr prev)
        {
            int now = Environment.TickCount;
            int sinceCommand = unchecked(now - Input.LastCommand);
            if (sinceCommand < YoursMs) return null;                                // you clicked or used a shortcut
            if (sinceCommand < YoursUntypedMs && unchecked(Input.LastCommand - Input.LastTyped) > 0) return null; // ...and haven't typed since
            if (prev == IntPtr.Zero || !Native.IsWindow(prev) || !Native.IsWindowVisible(prev) || Native.IsIconic(prev)) return null; // you closed or minimized it

            uint pid, prevPid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            Native.GetWindowThreadProcessId(prev, out prevPid);
            if (pid == prevPid || pid == 0) return null;                            // the same app (its dialogs, new windows)
            IntPtr owner = Native.GetAncestor(hwnd, Native.GA_ROOTOWNER);
            if (owner == prev) return null;

            string proc = ProcName(pid), prevProc = ProcName(prevPid);
            if (proc.Length == 0) return null;
            if (ShellProcs.Contains(proc) || ShellClasses.Contains(ClassOf(hwnd))) return null;
            if (ShellProcs.Contains(prevProc) || ShellClasses.Contains(ClassOf(prev))) return null;
            if (Cfg.Allow.Contains(proc)) return null;

            int gaveUpAt;
            if (givenUp.TryGetValue(hwnd, out gaveUpAt))
            {
                if (unchecked(now - gaveUpAt) < 30000) return null;
                givenUp.Remove(hwnd);
            }

            if (Cfg.Never.Contains(proc)) return "never";
            bool typing = unchecked(now - Input.LastTyped) < Cfg.TypingMs
                && Native.GetAncestor(Input.TypedIn, Native.GA_ROOT) == Native.GetAncestor(prev, Native.GA_ROOT);
            return typing ? "typing" : null;
        }

        static void Block(IntPtr hwnd, IntPtr prev, string why)
        {
            int now = Environment.TickCount;
            List<int> times;
            if (!fights.TryGetValue(hwnd, out times)) { times = new List<int>(); fights[hwnd] = times; }
            times.RemoveAll(delegate(int t) { return unchecked(now - t) > 10000; });
            times.Add(now);
            if (fights.Count > 64) fights.Clear();
            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            string proc = ProcName(pid);
            if (times.Count > 6)
            {
                // It keeps coming back. Let it be for a while rather than fight it.
                givenUp[hwnd] = now;
                if (givenUp.Count > 64) givenUp.Clear();
                Program.Log("Let " + proc + " through: it kept taking the focus back.");
                current = hwnd;
                return;
            }

            busy++;
            bool ok;
            try { ok = BringBack(prev); }
            finally { busy--; }
            if (ok) { Done(hwnd, prev, why, pid, proc, times.Count == 1); return; }

            // Straight after a forced switch, Windows can still refuse. Try again a moment later.
            var r = new Pending();
            r.Intruder = hwnd; r.Target = prev; r.Why = why; r.Pid = pid; r.Proc = proc; r.First = times.Count == 1;
            Schedule(r, 60);
        }

        class Pending { public IntPtr Intruder, Target; public string Why, Proc; public uint Pid; public bool First; public int Tries; }
        static readonly Dictionary<IntPtr, Pending> pending = new Dictionary<IntPtr, Pending>();
        static readonly Native.TimerProc retryProc = Retry;

        static void Schedule(Pending r, uint ms)
        {
            IntPtr id = Native.SetTimer(IntPtr.Zero, IntPtr.Zero, ms, retryProc);
            if (id == IntPtr.Zero) { Program.Log("Couldn't put the focus back after " + r.Proc + " took it."); return; }
            pending[id] = r;
        }

        static void Retry(IntPtr hwnd, uint msg, IntPtr id, uint time)
        {
            Native.KillTimer(IntPtr.Zero, id);
            Pending r;
            if (!pending.TryGetValue(id, out r)) return;
            pending.Remove(id);
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == r.Target) { Done(r.Intruder, r.Target, r.Why, r.Pid, r.Proc, r.First); return; }
            if (fg != r.Intruder) { if (pending.Count == 0) current = fg; return; } // you've moved on
            bool ok;
            busy++;
            try { ok = BringBack(r.Target); }
            finally { busy--; }
            if (ok) { Done(r.Intruder, r.Target, r.Why, r.Pid, r.Proc, r.First); return; }
            if (++r.Tries < 4) { Schedule(r, (uint)(80 * r.Tries)); return; }
            Program.Log("Couldn't put the focus back after " + r.Proc + " took it.");
            current = fg;
        }

        static void Done(IntPtr hwnd, IntPtr prev, string why, uint pid, string proc, bool first)
        {
            current = prev;
            if (Cfg.Flash)
            {
                var fi = new Native.FLASHWINFO();
                fi.cbSize = (uint)Marshal.SizeOf(typeof(Native.FLASHWINFO));
                fi.hwnd = hwnd;
                fi.dwFlags = Native.FLASHW_TRAY | Native.FLASHW_TIMERNOFG;
                Native.FlashWindowEx(ref fi);
            }
            if (first) Program.Held(proc, AppName(pid, proc), why);
        }

        static bool BringBack(IntPtr target)
        {
            IntPtr fg = Native.GetForegroundWindow();
            uint dummy;
            uint fgThread = fg == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(fg, out dummy);
            uint targetThread = Native.GetWindowThreadProcessId(target, out dummy);
            uint me = Native.GetCurrentThreadId();
            bool a1 = fgThread != 0 && fgThread != me && Native.AttachThreadInput(me, fgThread, true);
            bool a2 = targetThread != 0 && targetThread != me && targetThread != fgThread && Native.AttachThreadInput(me, targetThread, true);
            try
            {
                Native.BringWindowToTop(target);
                Native.SetForegroundWindow(target);
                Native.SetFocus(target);
            }
            finally
            {
                if (a2) Native.AttachThreadInput(me, targetThread, false);
                if (a1) Native.AttachThreadInput(me, fgThread, false);
            }
            if (Native.GetForegroundWindow() != target) Native.SwitchToThisWindow(target, true);
            return Native.GetForegroundWindow() == target;
        }

        static readonly Dictionary<uint, string> names = new Dictionary<uint, string>();
        static string ProcName(uint pid)
        {
            if (pid == 0) return "";
            string n;
            if (names.TryGetValue(pid, out n)) return n;
            try { using (var p = Process.GetProcessById((int)pid)) n = p.ProcessName; } catch { n = ""; }
            if (names.Count > 256) names.Clear();
            names[pid] = n;
            return n;
        }

        static string AppName(uint pid, string proc)
        {
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return proc;
            try
            {
                var sb = new StringBuilder(1024);
                uint size = (uint)sb.Capacity;
                if (!Native.QueryFullProcessImageName(h, 0, sb, ref size)) return proc;
                string d = FileVersionInfo.GetVersionInfo(sb.ToString()).FileDescription;
                return string.IsNullOrEmpty(d) ? proc : d.Trim();
            }
            catch { return proc; }
            finally { Native.CloseHandle(h); }
        }

        static string ClassOf(IntPtr hwnd)
        {
            var sb = new StringBuilder(128);
            Native.GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }
    }

    static class Program
    {
        static string dir, logPath, settingsPath, recentPath;
        static DateTime settingsStamp = DateTime.MinValue;
        static EventWaitHandle evExit;
        static Native.WinEventProc fgProc;
        static Native.TimerProc timerProc;

        [STAThread]
        static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (first == "--exit")
            {
                try { EventWaitHandle h; if (EventWaitHandle.TryOpenExisting("Local\\FocusGuard_Exit", out h)) { h.Set(); h.Dispose(); } } catch { }
                return 0;
            }

            bool created;
            var mutex = new Mutex(true, "Local\\FocusGuard", out created);
            if (!created) return 0;

            dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusGuard");
            try { Directory.CreateDirectory(dir); } catch { }
            logPath = Path.Combine(dir, "log.txt");
            settingsPath = Path.Combine(dir, "settings.ini");
            recentPath = Path.Combine(dir, "recent.txt");
            try
            {
                Reload();
                Log("Started.");
                evExit = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\FocusGuard_Exit");

                var input = new Thread(Input.Run);
                input.IsBackground = true;
                input.Start();

                Guard.Start();
                fgProc = delegate(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
                {
                    try { Guard.OnForeground(hwnd); } catch (Exception ex) { Log("Error: " + ex.Message); }
                };
                IntPtr fgHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, fgProc, 0, 0,
                    Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
                if (fgHook == IntPtr.Zero) { Log("Couldn't watch for window switches."); return 1; }

                timerProc = delegate
                {
                    if (evExit.WaitOne(0)) { Native.PostQuitMessage(0); return; }
                    Reload();
                };
                Native.SetTimer(IntPtr.Zero, IntPtr.Zero, 1000, timerProc);

                Native.MSG msg;
                while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg); }
                Native.UnhookWinEvent(fgHook);
                if (Input.ThreadId != 0) Native.PostThreadMessage(Input.ThreadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                Log("Stopped.");
            }
            catch (Exception ex) { Log("Error: " + ex); return 1; }
            finally { GC.KeepAlive(mutex); }
            return 0;
        }

        static void Reload()
        {
            DateTime stamp;
            try { stamp = File.Exists(settingsPath) ? File.GetLastWriteTimeUtc(settingsPath) : DateTime.MinValue; } catch { return; }
            if (stamp == settingsStamp) return;
            settingsStamp = stamp;
            Guard.Cfg = Settings.Read(settingsPath);
            Log("Settings loaded: typing means the last " + (Guard.Cfg.TypingMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " s, "
                + Guard.Cfg.Allow.Count + " always allowed, " + Guard.Cfg.Never.Count + " never in front.");
        }

        // Adds a line to recent.txt for the toolkit tray app, keeping the last 50.
        public static void Held(string proc, string app, string why)
        {
            Log("Held back " + proc + (why == "never" ? " (never in front)." : " (you were typing)."));
            try
            {
                var lines = new List<string>();
                if (File.Exists(recentPath)) lines.AddRange(File.ReadAllLines(recentPath));
                lines.Add(DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "|" + proc + "|" + app.Replace("|", " ") + "|" + why);
                if (lines.Count > 50) lines.RemoveRange(0, lines.Count - 50);
                File.WriteAllLines(recentPath, lines.ToArray());
            }
            catch { }
        }

        static readonly object gate = new object();
        public static void Log(string text)
        {
            if (logPath == null || !Guard.Cfg.Log) return;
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
}
