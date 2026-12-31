// Focus Guard  (part of Oyster Toolkit)
// ---------------------------------------------------------------------------
// Helps you keep your attention on your work, in three ways:
//
// 1. Focus sessions. While one runs, the websites and apps you picked are blocked, in every browser and in private
//    windows too: a blocked site is swapped for a calm "this can wait" page, and a blocked app's windows are
//    sent to the taskbar. A session can be locked, so it can't be stopped early, its block list can't be shortened
//    and Focus Guard can't be turned off until it ends (it comes back after a restart too).
// 2. A Pomodoro timer. Work and break periods take turns (25 and 5 minutes to start with); blocking is on while you
//    work, and during breaks too if you like. A small notice and a soft chime tell you when each one starts.
// 3. Typing guard. When an app grabs the focus by itself (an installer finishing, a chat app, an update prompt)
//    and you were typing a moment ago, Focus Guard puts you straight back where you were and makes the other app's
//    taskbar button flash instead. Anything you do yourself always goes through: a click, Alt+Tab, the Windows
//    key, Enter, a shortcut with Ctrl, Alt or Windows, a function key, and windows from the app you're typing in.
//
// settings.ini, next to this program (the toolkit tray app edits it; you can too; changes apply within a second):
//   GuardTyping=true      hold back windows that jump in front while you type
//   TypingSeconds=2       how long after your last keystroke counts as "typing"
//   Flash=true            flash the taskbar button of a window that was held back
//   Allow=<process name>  this app may always come to the front (one line per app, process name without .exe)
//   Never=<process name>  this app never comes to the front by itself, even when you aren't typing
//   BlockSite=<site>      blocked during focus sessions, like youtube.com or reddit.com/r/all (one line each)
//   BlockApp=<process>    blocked during focus sessions (process name without .exe)
//   Sound=true            a soft chime when a work period or break starts
//   Log=true              keep log.txt
//
// session.ini, the focus session that's running (the tray app writes it; see the Session class). Focus Guard deletes
// it when the session ends, and puts a locked one back as it was if anything changes it.
//
// recent.txt, written for the toolkit tray app: the last windows held back, one per line:
//   <local time>|<process name>|<app name>|typing or never
// blocks.txt, written for the toolkit tray app: what a focus session blocked, one per line:
//   <local time>|site or app|<site or process name>
//
// Options:  --exit             close the running copy (installer, uninstaller, toolkit); a locked session ignores it
//           --netoff           put Windows' proxy settings back if Focus Guard was ended without doing it (uninstaller)
//           --selftest <dir>   check the timer, the site matching and blocking in real browsers, then exit
//
// It doesn't record what you type: it only notes when a key was pressed and whether it was a shortcut. To block
// sites it reads the address bar of the browser window in front, through Windows' accessibility interface (UI
// Automation), and never keeps or sends it. So that blocking works in every browser and in private windows too,
// while sites are blocked it also sets Windows' proxy setup script to a tiny script it serves on this PC only
// (see NetBlock): browsers ask it which sites to refuse, and everything else goes straight to the internet.
// EveryBrowser=false in settings.ini turns that part off. It never goes online itself.
// Built by Build.ps1 with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using SD = System.Drawing;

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
        [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr hwnd, bool altTab);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint to, bool on);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
        [DllImport("user32.dll")] public static extern bool FlashWindowEx(ref FLASHWINFO info);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder path, ref uint size);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);

        // When a process started (0 if Windows won't say). Windows hands a finished process's id to the next
        // one soon, so a name remembered by id is only good while the start time still matches.
        public static long Started(uint pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return 0;
            try { long c, e, k, u; return GetProcessTimes(h, out c, out e, out k, out u) ? c : 0; }
            finally { CloseHandle(h); }
        }

        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        // Keys Focus Guard presses itself carry this mark, so the typing guard doesn't take them for your typing.
        public static readonly IntPtr OwnKeys = new IntPtr(0x46470001);

        // On another virtual desktop (or hidden by an app): not on screen even though Windows calls it visible.
        public static bool Cloaked(IntPtr hwnd)
        {
            int v;
            try { return DwmGetWindowAttribute(hwnd, 14, out v, 4) == 0 && v != 0; } catch { return false; }   // DWMWA_CLOAKED
        }

        // Covers its whole screen (a game, a full-screen video, a presentation).
        public static bool FullScreen(IntPtr hwnd)
        {
            RECT rc;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out rc)) return false;
            var mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref mi)) return false;
            return rc.Left <= mi.rcMonitor.Left && rc.Top <= mi.rcMonitor.Top && rc.Right >= mi.rcMonitor.Right && rc.Bottom >= mi.rcMonitor.Bottom;
        }
        [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }

        // Presses and releases keys, in order (a key held for the others is released after them).
        public static void Keys(params ushort[] vks)
        {
            var list = new List<INPUT>();
            foreach (ushort vk in vks) list.Add(Key(vk, 0, 0));
            for (int i = vks.Length - 1; i >= 0; i--) list.Add(Key(vks[i], 0, 2));
            SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        // Types text as characters, whatever the keyboard layout.
        public static void Type(string text)
        {
            var list = new List<INPUT>();
            foreach (char c in text) { list.Add(Key(0, c, 4)); list.Add(Key(0, c, 4 | 2)); }
            SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        static INPUT Key(ushort vk, ushort scan, uint flags)
        {
            var i = new INPUT();
            i.type = 1;
            i.u.ki.wVk = vk; i.u.ki.wScan = scan; i.u.ki.dwFlags = flags; i.u.ki.extra = OwnKeys;
            return i;
        }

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
                    var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                    if (k.extra == Native.OwnKeys) return Native.CallNextHookEx(kbHook, code, wParam, lParam);   // Focus Guard's own
                    if (down) Key(k.vkCode); else if (up) KeyUp(k.vkCode);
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
        public bool Flash = true, Log = true, GuardTyping = true, Sound = true, EveryBrowser = true;
        public string Mode = "off";      // the focus mode you're in, when no timed session runs: off, or a mode's id
        public List<string> Sites = new List<string>();
        public HashSet<string> Apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                    else if (key == "blocksite")
                    {
                        string site = SiteMatch.Clean(value);
                        if (site.Length > 0 && !s.Sites.Contains(site)) s.Sites.Add(site);
                    }
                    else if (key == "blockapp")
                    {
                        if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) value = value.Substring(0, value.Length - 4);
                        if (value.Length > 0) s.Apps.Add(value);
                    }
                    else if (key == "mode") s.Mode = value.Length == 0 ? "off" : value.ToLowerInvariant();
                    else if (key == "guardtyping") s.GuardTyping = !IsFalse(value);
                    else if (key == "sound") s.Sound = !IsFalse(value);
                    else if (key == "flash") s.Flash = !IsFalse(value);
                    else if (key == "log") s.Log = !IsFalse(value);
                    else if (key == "everybrowser") s.EveryBrowser = !IsFalse(value);
                }
            }
            catch (Exception ex) { Program.Log("Couldn't read settings.ini: " + ex.Message); }
            return s;
        }

        public static bool IsFalse(string v) { v = v.ToLowerInvariant(); return v == "false" || v == "0" || v == "no" || v == "off"; }
    }

    static class Guard
    {
        // A click or shortcut this recent means the switch was yours. So does one a little longer ago, if you
        // haven't typed since (an app you opened with a shortcut can take a few seconds to show up).
        const int YoursMs = 1000, YoursUntypedMs = 6000;

        // Parts of Windows itself (Start, search, Alt+Tab, the taskbar, the lock screen...). They always go through,
        // and anything opened from them does too.
        public static readonly HashSet<string> ShellProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "SearchHost", "SearchApp", "SearchUI", "StartMenuExperienceHost", "ShellExperienceHost", "ShellHost", "LockApp", "LogonUI",
            "TextInputHost", "consent", "CredentialUIBroker", "ScreenClippingHost", "Taskmgr", "FocusGuard", "OysterToolkit",
            "PowerToys.PowerLauncher", "PowerToys.PowerAccent", "Flow.Launcher", "Keypirinha", "Listary", "Wox", "Everything"
        };
        public static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.Ordinal) {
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
            if (!Cfg.GuardTyping) { current = hwnd; return; }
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

        public static string LastBring = "";   // what the last BringBack did, for the log and the self-test report
        public static bool BringBack(IntPtr target)
        {
            IntPtr fg = Native.GetForegroundWindow();
            uint fgPid;
            uint fgThread = fg == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(fg, out fgPid);
            uint dummy;
            uint targetThread = Native.GetWindowThreadProcessId(target, out dummy);
            uint me = Native.GetCurrentThreadId();
            bool a1 = fgThread != 0 && fgThread != me && Native.AttachThreadInput(me, fgThread, true);
            bool a2 = targetThread != 0 && targetThread != me && targetThread != fgThread && Native.AttachThreadInput(me, targetThread, true);
            bool set = false;
            try
            {
                Native.BringWindowToTop(target);
                set = Native.SetForegroundWindow(target);
                Native.SetFocus(target);
            }
            finally
            {
                if (a2) Native.AttachThreadInput(me, targetThread, false);
                if (a1) Native.AttachThreadInput(me, fgThread, false);
            }
            bool done = Native.GetForegroundWindow() == target;
            if (!done) { Native.SwitchToThisWindow(target, true); done = Native.GetForegroundWindow() == target; }
            if (!done)
            {
                IntPtr now = Native.GetForegroundWindow();
                uint nowPid;
                Native.GetWindowThreadProcessId(now, out nowPid);
                var title = new StringBuilder(120);
                Native.GetWindowText(now, title, title.Capacity);
                LastBring = "Windows refused (in front: " + ClassOf(now) + " '" + title + "' of " + Program.ProcName(nowPid) + "; asked from " + ClassOf(fg)
                    + ", joined its input " + a1 + ", the window's " + a2 + ", set " + set + (Native.IsHungAppWindow(target) ? ", the window isn't responding" : "") + ")";
            }
            else LastBring = "in front";
            return done;
        }

        static string ProcName(uint pid) { return Program.ProcName(pid); }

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

        public static string ClassOf(IntPtr hwnd)
        {
            var sb = new StringBuilder(128);
            Native.GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }
    }

    // ---------------------------------------------------------------- focus sessions

    // A focus session, as session.ini holds it. The toolkit tray app writes it when you start, pause or stop one;
    // Focus Guard only rewrites it to keep a locked session as it was. Times are UTC, so a change of time zone or
    // summer time doesn't move them. The same class is in the tray app (FgSession): keep the two in step.
    //   Kind=focus or pomodoro      Start=<UTC start>         Minutes=<length of a plain focus session>
    //   Work=, Break=, Rounds=      the Pomodoro: minutes of work, minutes of break, and how many work periods
    //   BlockBreaks=true            keep blocking during breaks
    //   Locked=true                 can't be stopped, paused or changed until it ends
    //   PausedAt=<UTC>              set while paused;  PausedMs= time paused before;  SkipMs= time skipped ahead
    //   Mode=<id>                   the focus mode it blocks with (none: the old single list, BlockSite= and BlockApp=)
    //   List=, Site=, App=          a locked session's own copy of what it blocks
    //   LockedUntil=<UTC>           for the uninstaller (written, never read)
    class Session
    {
        public const long MaxLockMs = 12L * 3600 * 1000;   // a lock never holds longer than this, whatever the file says
        const string Stamp = "yyyy-MM-ddTHH:mm:ss.fffZ";

        public string Kind = "focus";
        public DateTime StartUtc;
        public int Minutes = 50, Work = 25, Break = 5, Rounds = 4;
        public bool BlockBreaks, Locked;
        public DateTime PausedAtUtc = DateTime.MinValue;
        public long PausedMs, SkipMs;
        public string Mode = "";                         // the focus mode it blocks with ("": the old single block list)
        public List<string> Lists = new List<string>();  // a locked session's own copy of its mode's lists
        public List<string> Sites = new List<string>();
        public List<string> Apps = new List<string>();

        public bool Pomodoro { get { return Kind == "pomodoro"; } }
        public bool Paused { get { return PausedAtUtc != DateTime.MinValue; } }
        public long TotalMs
        {
            get { return Pomodoro ? Rounds * (long)Work * 60000 + Math.Max(0, Rounds - 1) * (long)Break * 60000 : Minutes * 60000L; }
        }

        // How far into the session it is (paused time doesn't count, skipped time does).
        public long Elapsed(DateTime utc)
        {
            DateTime upTo = Paused ? PausedAtUtc : utc;
            return Math.Max(0, (long)(upTo - StartUtc).TotalMilliseconds - PausedMs + SkipMs);
        }
        public bool Over(DateTime utc) { return Elapsed(utc) >= TotalMs; }
        public bool LockedNow(DateTime utc) { return Locked && TotalMs <= MaxLockMs && !Over(utc); }
        // When it ends, if it carries on from now without a pause.
        public DateTime EndUtc(DateTime utc) { return utc.AddMilliseconds(Math.Max(0, TotalMs - Elapsed(utc))); }

        public struct Phase { public int Index, Round; public bool Work; public long StartMs, EndMs; }

        // Work and breaks take turns: work 1, break, work 2, break ... work N. A plain session is one long work period.
        public Phase At(long elapsed)
        {
            var p = new Phase();
            p.Work = true; p.Round = 1; p.EndMs = TotalMs;
            if (!Pomodoro) return p;
            long t = 0;
            int phases = Rounds * 2 - 1;
            for (int i = 0; i < phases; i++)
            {
                long len = (i % 2 == 0 ? Work : Break) * 60000L;
                if (elapsed < t + len || i == phases - 1)
                {
                    p.Index = i; p.Work = i % 2 == 0; p.Round = i / 2 + 1; p.StartMs = t; p.EndMs = t + len;
                    return p;
                }
                t += len;
            }
            return p;
        }

        public static Session Read(string path)
        {
            try { return File.Exists(path) ? Parse(File.ReadAllLines(path)) : null; }
            catch { return null; }
        }

        public static Session Parse(string[] lines)
        {
            var s = new Session();
            bool started = false;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "kind": s.Kind = v.ToLowerInvariant() == "pomodoro" ? "pomodoro" : "focus"; break;
                    case "start": started = Time(v, out s.StartUtc); break;
                    case "minutes": s.Minutes = Num(v, 1, 720, 50); break;
                    case "work": s.Work = Num(v, 1, 180, 25); break;
                    case "break": s.Break = Num(v, 1, 60, 5); break;
                    case "rounds": s.Rounds = Num(v, 1, 12, 4); break;
                    case "blockbreaks": s.BlockBreaks = v.Length > 0 && !Settings.IsFalse(v); break;
                    case "locked": s.Locked = v.Length > 0 && !Settings.IsFalse(v); break;
                    case "pausedat": if (!Time(v, out s.PausedAtUtc)) s.PausedAtUtc = DateTime.MinValue; break;
                    case "pausedms": long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out s.PausedMs); break;
                    case "skipms": long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out s.SkipMs); break;
                    case "mode": s.Mode = v.ToLowerInvariant(); break;
                    case "list": { string l = v.ToLowerInvariant(); if (l.Length > 0 && !s.Lists.Contains(l)) s.Lists.Add(l); break; }
                    case "site": { string c = SiteMatch.Clean(v); if (c.Length > 0 && !s.Sites.Contains(c)) s.Sites.Add(c); break; }
                    case "app": if (v.Length > 0 && !s.Apps.Contains(v)) s.Apps.Add(v); break;
                }
            }
            if (!started) return null;
            s.PausedMs = Math.Max(0, s.PausedMs);
            s.SkipMs = Math.Max(0, s.SkipMs);
            if (s.Locked) s.PausedAtUtc = DateTime.MinValue;   // a locked session can't be paused
            return s;
        }

        public string Text()
        {
            var b = new StringBuilder();
            b.AppendLine("# Focus Guard session, written by the Oyster Toolkit tray app. Times are UTC.");
            b.AppendLine("Kind=" + Kind);
            b.AppendLine("Start=" + StartUtc.ToString(Stamp, CultureInfo.InvariantCulture));
            b.AppendLine("Minutes=" + Minutes.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("Work=" + Work.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("Break=" + Break.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("Rounds=" + Rounds.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("BlockBreaks=" + (BlockBreaks ? "true" : "false"));
            b.AppendLine("Locked=" + (Locked ? "true" : "false"));
            b.AppendLine("PausedAt=" + (Paused ? PausedAtUtc.ToString(Stamp, CultureInfo.InvariantCulture) : ""));
            b.AppendLine("PausedMs=" + PausedMs.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("SkipMs=" + SkipMs.ToString(CultureInfo.InvariantCulture));
            if (Locked) b.AppendLine("LockedUntil=" + StartUtc.AddMilliseconds(TotalMs + PausedMs - SkipMs).ToString(Stamp, CultureInfo.InvariantCulture));
            if (Mode.Length > 0) b.AppendLine("Mode=" + Mode);
            foreach (string l in Lists) b.AppendLine("List=" + l);
            foreach (string site in Sites) b.AppendLine("Site=" + site);
            foreach (string app in Apps) b.AppendLine("App=" + app);
            return b.ToString();
        }

        public bool Write(string path)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    // Whole or not at all: a reader never sees half a file.
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, Text());
                    if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                    return true;
                }
                catch (IOException) { Thread.Sleep(60); }
                catch (UnauthorizedAccessException) { Thread.Sleep(60); }
            }
            return false;
        }

        static bool Time(string v, out DateTime utc)
        {
            return DateTime.TryParseExact(v, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc);
        }

        static int Num(string v, int min, int max, int fallback)
        {
            int n;
            if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return fallback;
            return Math.Max(min, Math.Min(max, n));
        }
    }

    // Sites on a block list, and the address in a browser's address bar.
    static class SiteMatch
    {
        // "https://www.YouTube.com/" -> "youtube.com"; "reddit.com/r/all/" -> "reddit.com/r/all". "" if it isn't a site.
        public static string Clean(string entry)
        {
            string host, path;
            if (!Parse(entry, out host, out path)) return "";
            path = path.TrimEnd('/');
            return host + path;
        }

        // Splits what an address bar shows into the site and the rest. False for searches, browser pages and files.
        public static bool Parse(string text, out string host, out string path)
        {
            host = ""; path = "";
            if (text == null) return false;
            string t = text.Trim().ToLowerInvariant();
            if (t.Length == 0 || t.IndexOf(' ') >= 0 || t.IndexOf('\\') >= 0) return false;
            if (t.StartsWith("view-source:")) t = t.Substring(12);
            int scheme = t.IndexOf("://", StringComparison.Ordinal);
            if (scheme >= 0)
            {
                string s = t.Substring(0, scheme);
                if (s != "http" && s != "https") return false;
                t = t.Substring(scheme + 3);
            }
            else if (t.Length > 1 && t[1] == ':') return false;           // C:/... (a file)
            int cut = t.IndexOfAny(new[] { '/', '?', '#' });
            host = cut < 0 ? t : t.Substring(0, cut);
            path = cut < 0 ? "" : t.Substring(cut);
            if (path.Length > 0 && path[0] != '/') path = "/" + path;
            int at = host.LastIndexOf('@');
            if (at >= 0) host = host.Substring(at + 1);
            int colon = host.IndexOf(':');
            if (colon >= 0) host = host.Substring(0, colon);
            host = host.Trim('.');
            if (host.StartsWith("www.")) host = host.Substring(4);
            if (host.IndexOf('.') <= 0 || host.EndsWith(".")) return false;
            foreach (char c in host) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '.')) return false;
            return true;
        }

        // youtube.com blocks youtube.com and m.youtube.com; reddit.com/r/all blocks that page and the pages under it.
        public static bool Matches(string entry, string host, string path)
        {
            int slash = entry.IndexOf('/');
            string h = slash < 0 ? entry : entry.Substring(0, slash), p = slash < 0 ? "" : entry.Substring(slash);
            if (host != h && !host.EndsWith("." + h, StringComparison.Ordinal)) return false;
            if (p.Length == 0) return true;
            return path == p || path.StartsWith(p + "/", StringComparison.Ordinal) || path.StartsWith(p + "?", StringComparison.Ordinal)
                || path.StartsWith(p + "#", StringComparison.Ordinal);
        }

        // The word a site is known by, for app windows that show no address: youtube.com -> youtube. "" if too short to be safe.
        public static string Word(string entry)
        {
            int slash = entry.IndexOf('/');
            string h = slash < 0 ? entry : entry.Substring(0, slash);
            string[] parts = h.Split('.');
            string w = parts.Length >= 2 ? parts[parts.Length - 2] : h;
            return w.Length >= 4 ? w : "";
        }
    }

    // A set of sites to block, quick to look up however long it is (the big downloaded lists hold tens of thousands).
    // youtube.com blocks youtube.com and every address under it, like m.youtube.com; reddit.com/r/all blocks that page
    // and the pages under it; !aws.amazon.com is never blocked, even when amazon.com is. The most specific entry wins.
    class SiteSet
    {
        readonly Dictionary<string, bool> hosts = new Dictionary<string, bool>(StringComparer.Ordinal);
        readonly List<string> paths = new List<string>(), pathAllows = new List<string>();
        public int Count { get { return hosts.Count + paths.Count; } }
        public int Blocked;   // entries that block (not the ! ones)

        public void Add(string entry)
        {
            bool allow = entry.StartsWith("!");
            string site = SiteMatch.Clean(allow ? entry.Substring(1) : entry);
            if (site.Length == 0) return;
            if (site.IndexOf('/') >= 0)
            {
                var list = allow ? pathAllows : paths;
                if (!list.Contains(site)) { list.Add(site); if (!allow) Blocked++; }
                return;
            }
            bool was;
            if (hosts.TryGetValue(site, out was)) { if (!was || allow) return; hosts[site] = false; Blocked--; return; }   // a ! line wins a tie
            hosts[site] = !allow;
            if (!allow) Blocked++;
        }

        public void AddAll(IEnumerable<string> entries) { foreach (string e in entries) Add(e); }
        public IEnumerable<KeyValuePair<string, bool>> HostEntries { get { return hosts; } }   // whole sites: true blocks, false keeps open
        public List<string> PathAllows { get { return pathAllows; } }

        // The entry that blocks this address, or null.
        public string Match(string host, string path)
        {
            foreach (string p in pathAllows) if (SiteMatch.Matches(p, host, path)) return null;
            foreach (string p in paths) if (SiteMatch.Matches(p, host, path)) return p;
            string h = host;
            while (true)
            {
                bool block;
                if (hosts.TryGetValue(h, out block)) return block ? h : null;
                int dot = h.IndexOf('.');
                if (dot < 0 || h.IndexOf('.', dot + 1) < 0) return null;   // stop at the last two parts (example.com)
                h = h.Substring(dot + 1);
            }
        }
    }

    // A block list: one that comes with Focus Guard (presets\<id>.txt, your changes to it in lists\<id>.txt as +site and
    // -site lines, and the bigger part it can download in downloads\<id>.txt), or one of your own (lists\<id>.txt,
    // with "# Name: ..." at the top and a site on each line). The same class is in the tray app (FgList): keep the two in step.
    class BlockList
    {
        public string Id = "", Name = "", Color = "", About = "";
        public bool Preset;
        public int Order = 1000;
        public List<string> Entries = new List<string>();     // what it blocks (and ! lines it never blocks), downloads included
        public string Stamp = "";                             // changes whenever one of its files does

        public static string Header(string line, string key)
        {
            string t = line.Trim();
            if (!t.StartsWith("#")) return null;
            t = t.Substring(1).Trim();
            return t.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase) ? t.Substring(key.Length + 1).Trim() : null;
        }

        static string FileStamp(string path)
        {
            try { var fi = new FileInfo(path); return fi.Exists ? fi.LastWriteTimeUtc.Ticks + ":" + fi.Length : "-"; } catch { return "?"; }
        }

        public static string StampOf(string dir, string id)
        {
            return FileStamp(Path.Combine(dir, "presets\\" + id + ".txt")) + "|" + FileStamp(Path.Combine(dir, "lists\\" + id + ".txt"))
                + "|" + FileStamp(Path.Combine(dir, "downloads\\" + id + ".txt"));
        }

        static string[] Lines(string path)
        {
            try { return File.Exists(path) ? File.ReadAllLines(path) : null; } catch { return null; }
        }

        // An entry as a list file holds it: a site, or ! and a site. "" if the line isn't one.
        public static string Entry(string line)
        {
            string t = line.Trim();
            if (t.Length == 0 || t[0] == '#') return "";
            // Lines from a hosts file: "0.0.0.0 example.com  # a note".
            if (t.StartsWith("0.0.0.0 ") || t.StartsWith("127.0.0.1 ") || t.StartsWith("0.0.0.0\t") || t.StartsWith("127.0.0.1\t"))
            {
                t = t.Substring(t.IndexOfAny(new[] { ' ', '\t' })).Trim();
                int hash = t.IndexOf('#');
                if (hash >= 0) t = t.Substring(0, hash).Trim();
                if (t == "localhost" || t.StartsWith("0.0.0.0")) return "";
            }
            if (t.Length == 0) return "";
            bool allow = t[0] == '!';
            string site = SiteMatch.Clean(allow ? t.Substring(1) : t);
            return site.Length == 0 ? "" : (allow ? "!" : "") + site;
        }

        // Reads a list by its id. Null if there's no such list.
        public static BlockList Load(string dir, string id)
        {
            var b = new BlockList();
            b.Id = id;
            b.Stamp = StampOf(dir, id);
            string[] preset = Lines(Path.Combine(dir, "presets\\" + id + ".txt"));
            string[] own = Lines(Path.Combine(dir, "lists\\" + id + ".txt"));
            if (preset == null && own == null) return null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (preset != null)
            {
                b.Preset = true;
                ReadHeaders(b, preset);
                foreach (string line in preset) { string e = Entry(line); if (e.Length > 0 && seen.Add(e)) b.Entries.Add(e); }
                string[] got = Lines(Path.Combine(dir, "downloads\\" + id + ".txt"));
                if (got != null) foreach (string line in got) { string e = Entry(line); if (e.Length > 0 && seen.Add(e)) b.Entries.Add(e); }
                if (own != null)
                {
                    var drop = new HashSet<string>(StringComparer.Ordinal);
                    foreach (string line in own)
                    {
                        string t = line.Trim();
                        if (t.Length < 2 || (t[0] != '+' && t[0] != '-')) continue;
                        string e = Entry(t.Substring(1));
                        if (e.Length == 0) continue;
                        if (t[0] == '+') { if (seen.Add(e)) b.Entries.Add(e); drop.Remove(e); }
                        else drop.Add(e);
                    }
                    if (drop.Count > 0) b.Entries.RemoveAll(e => drop.Contains(e));
                }
            }
            else
            {
                ReadHeaders(b, own);
                foreach (string line in own) { string e = Entry(line); if (e.Length > 0 && seen.Add(e)) b.Entries.Add(e); }
            }
            if (b.Name.Length == 0) b.Name = id;
            return b;
        }

        static void ReadHeaders(BlockList b, string[] lines)
        {
            foreach (string line in lines)
            {
                string t = line.Trim();
                if (t.Length == 0) continue;
                if (t[0] != '#') break;
                string v;
                if ((v = Header(t, "Name")) != null) b.Name = v;
                else if ((v = Header(t, "Color")) != null) b.Color = v;
                else if ((v = Header(t, "About")) != null) b.About = v;
                else if ((v = Header(t, "Order")) != null) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out b.Order);
            }
        }
    }

    // A focus mode: a name, the block lists it uses and the apps it blocks (modes.ini, written by the tray app):
    //   [work]
    //   Name=Work
    //   Lists=social,news,video,mine
    //   Apps=Discord,Steam
    // Without a modes.ini, the three below are the modes. The same class is in the tray app (FgMode): keep the two in step.
    class Mode
    {
        public string Id = "", Name = "";
        public List<string> Lists = new List<string>();
        public List<string> Apps = new List<string>();

        public static List<Mode> Defaults()
        {
            return new List<Mode> {
                Make("work", "Work", "social,news,video,mine"),
                Make("study", "Study", "social,video,gaming,mine"),
                Make("deep", "Deep focus", "social,news,video,gaming,shopping,mine"),
            };
        }

        static Mode Make(string id, string name, string lists)
        {
            var m = new Mode();
            m.Id = id; m.Name = name;
            m.Lists.AddRange(lists.Split(','));
            return m;
        }

        public static List<Mode> Read(string path)
        {
            string[] lines;
            try { if (!File.Exists(path)) return Defaults(); lines = File.ReadAllLines(path); } catch { return Defaults(); }
            var all = new List<Mode>();
            Mode m = null;
            foreach (string raw in lines)
            {
                string t = raw.Trim();
                if (t.Length == 0 || t[0] == '#' || t[0] == ';') continue;
                if (t[0] == '[' && t.EndsWith("]"))
                {
                    string id = t.Substring(1, t.Length - 2).Trim().ToLowerInvariant();
                    m = null;
                    if (id.Length == 0 || id == "off" || all.Exists(x => x.Id == id)) continue;
                    m = new Mode(); m.Id = id; m.Name = id;
                    all.Add(m);
                    continue;
                }
                int eq = t.IndexOf('=');
                if (m == null || eq <= 0) continue;
                string k = t.Substring(0, eq).Trim().ToLowerInvariant(), v = t.Substring(eq + 1).Trim();
                if (k == "name" && v.Length > 0) m.Name = v;
                else if (k == "lists") Split(v, m.Lists, true);
                else if (k == "apps") Split(v, m.Apps, false);
            }
            return all;
        }

        static void Split(string v, List<string> into, bool lower)
        {
            into.Clear();
            foreach (string part in v.Split(','))
            {
                string p = part.Trim();
                if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) p = p.Substring(0, p.Length - 4);
                if (lower) p = p.ToLowerInvariant();
                if (p.Length > 0 && !into.Exists(x => x.Equals(p, StringComparison.OrdinalIgnoreCase))) into.Add(p);
            }
        }
    }

    // Blocks the sites and apps on the list while a focus session says so. Runs on its own thread, so a slow
    // browser never holds up the typing guard.
    static class Blocker
    {
        public class Rules
        {
            public SiteSet Sites = new SiteSet();
            // For browser windows with no address bar (a site installed as an app): a word in the title -> the site.
            public Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal);
            public HashSet<string> Apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public DateTime UntilUtc = DateTime.MaxValue;   // when blocking stops; MaxValue: when you switch modes
            public string ModeName = "";
            public string Key = "";
            public bool UntilSwitch { get { return UntilUtc == DateTime.MaxValue; } }
        }

        public static volatile Rules Current;   // null: nothing is blocked right now

        public static readonly HashSet<string> Browsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "chromium", "thorium", "librewolf",
            "waterfox", "floorp", "zen", "arc", "yandex", "iridium", "whale", "duckduckgo", "comet", "mercury", "palemoon",
            "basilisk", "seamonkey", "mullvadbrowser", "maxthon", "slimjet", "epic", "iron", "cent", "sidekick", "wavebox",
            "AvastBrowser", "AVGBrowser", "CCleanerBrowser", "NortonBrowser", "ladybird", "msedge_beta", "chrome_beta"
        };
        // Plus every browser Windows knows is installed (the ones you can pick as the default), whatever it's called.
        static HashSet<string> installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static int installedAt = Environment.TickCount - 3600000;

        public static bool IsBrowser(string proc)
        {
            if (proc.Length == 0 || Never.Contains(proc)) return false;
            if (Browsers.Contains(proc)) return true;
            if (unchecked(Environment.TickCount - installedAt) > 600000) { installedAt = Environment.TickCount; installed = InstalledBrowsers(); }
            return installed.Contains(proc);
        }

        public static HashSet<string> InstalledBrowsers()
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var roots = new[] { Registry.CurrentUser, Registry.LocalMachine };
            foreach (var root in roots)
            {
                foreach (string at in new[] { @"SOFTWARE\Clients\StartMenuInternet", @"SOFTWARE\WOW6432Node\Clients\StartMenuInternet" })
                {
                    try
                    {
                        using (var k = root.OpenSubKey(at))
                        {
                            if (k == null) continue;
                            foreach (string name in k.GetSubKeyNames())
                            {
                                try
                                {
                                    using (var c = k.OpenSubKey(name + @"\shell\open\command"))
                                    {
                                        string cmd = c == null ? null : c.GetValue("") as string;
                                        if (string.IsNullOrEmpty(cmd)) continue;
                                        cmd = cmd.Trim();
                                        int dotExe = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                                        string exe = cmd.StartsWith("\"") ? cmd.Substring(1, Math.Max(0, cmd.IndexOf('"', 1) - 1))
                                            : dotExe > 0 ? cmd.Substring(0, dotExe + 4) : cmd.Split(' ')[0];
                                        string proc = Path.GetFileNameWithoutExtension(exe);
                                        if (proc.Length > 0 && !proc.Equals("iexplore", StringComparison.OrdinalIgnoreCase)) found.Add(proc);
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
            return found;
        }
        // Never blocked, even if someone adds them: Windows itself and the toolkit.
        static readonly HashSet<string> Never = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "explorer", "dwm", "FocusGuard", "OysterToolkit", "SystemSettings", "Taskmgr", "LockApp", "LogonUI", "ShellExperienceHost",
            "StartMenuExperienceHost", "SearchHost", "TextInputHost"
        };

        class Bar { public AutomationElement El; public int FoundAt; }
        static readonly Dictionary<IntPtr, Bar> bars = new Dictionary<IntPtr, Bar>();
        static readonly Dictionary<IntPtr, int> acted = new Dictionary<IntPtr, int>();
        static readonly Dictionary<string, int> told = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static int lastSweep = Environment.TickCount - 60000, lastError = Environment.TickCount - 600000;
        static IntPtr checkWindow; static string checkSite; static int checkAt; static bool checkRetried;
        public static int Minimized, Retried;    // block pages that took a second try, or never opened (for the self-test)

        static string Norm(string a)
        {
            string t = (a ?? "").Trim().Replace('\\', '/').ToLowerInvariant();
            foreach (string pre in new[] { "file:///", "https://", "http://" }) if (t.StartsWith(pre)) { t = t.Substring(pre.Length); break; }
            return t.TrimEnd('/');
        }

        // Puts an address in the address bar and goes to it. A browser can put its own address back as the box takes
        // the keyboard (it shows the full address then), so the box gets a moment first, and the text is checked.
        // Text put in through the accessibility interface doesn't count as typed in Chrome, Edge or Firefox: Enter
        // would just reload the page it was on. A space typed and taken away again makes it count.
        static string trace = "";      // what the last PutAddress did, for the log when it didn't take
        static bool PutAddress(IntPtr fg, Bar bar, ValuePattern vp, string url)
        {
            var t = new StringBuilder();
            try
            {
                bar.El.SetFocus();
                Thread.Sleep(90);
                t.Append("focus " + bar.El.Current.HasKeyboardFocus);
                int i = 0;
                for (; i < 3; i++)
                {
                    vp.SetValue(url);
                    Thread.Sleep(60);
                    if (Norm(vp.Current.Value) == Norm(url)) break;
                    Thread.Sleep(80);
                }
                t.Append(", set " + (i + 1) + "x");
                if (i == 3) { t.Append(" but shows " + vp.Current.Value); return false; }
                if (Native.GetForegroundWindow() != fg || !bar.El.Current.HasKeyboardFocus) { t.Append(", lost focus"); return false; }
                Native.Keys(0x23);              // End
                Native.Keys(0x20);              // Space
                Native.Keys(0x08);              // Backspace
                Thread.Sleep(40);
                string v = vp.Current.Value ?? "";
                if (Norm(v) != Norm(url) || Native.GetForegroundWindow() != fg) { t.Append(", after keys shows " + v); return false; }
                Native.Keys(0x0D);
                t.Append(", Enter");
                return true;
            }
            catch (Exception ex) { t.Append(", " + ex.GetType().Name); return false; }
            finally { trace = t.ToString(); }
        }

        public static void Run()
        {
            while (true)
            {
                Thread.Sleep(350);
                try { Tick(); }
                catch (Exception ex)
                {
                    if (unchecked(Environment.TickCount - lastError) > 60000) { lastError = Environment.TickCount; Program.Log("Blocking: " + ex.Message); }
                }
            }
        }

        public static void TestTick() { Tick(); }

        static void Tick()
        {
            Rules r = Current;
            RestorePages(r);
            if (r == null) { checkWindow = IntPtr.Zero; return; }
            int now = Environment.TickCount;
            if (r.Apps.Count > 0 && unchecked(now - lastSweep) >= 1000) { lastSweep = now; SweepApps(r); }
            if (r.Sites.Count > 0) { CheckBrowser(r); CheckOthers(r); }
        }

        // A blocked site that was already open when blocking started (a video playing, say) would carry on until you
        // clicked into its window, because the address bar check looks at the window you're using. So every browser
        // window on screen is looked at too, straight away when blocking starts and every second and a half after.
        // One showing a blocked site is brought forward for a moment and swapped for the block page, as above, and
        // then the window you were in gets the focus back. Never while you're typing, never over a full-screen game or
        // video, never on another virtual desktop; minimized windows are swapped when you open them.
        static Rules othersFor;
        static int lastOthers = Environment.TickCount - 60000;
        static readonly Dictionary<IntPtr, int> otherTries = new Dictionary<IntPtr, int>();
        public static int Fronted;     // windows brought forward to be swapped (for the self-test)
        public static readonly HashSet<string> WindowsPopups = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp", "SearchUI", "ShellHost", "LockApp", "LogonUI",
            "consent", "CredentialUIBroker", "ScreenClippingHost"
        };
        // For the self-test: how long the browsers took to tell their addresses on the look that found the blocked
        // site, and what Front did, step by step. Firefox can take seconds to answer right after another app comes
        // in front of it (it's busy then); that's the browser's time, not Focus Guard's.
        public static int OthersReadMs;
        public static string FrontTrace = "";

        static void CheckOthers(Rules r)
        {
            int now = Environment.TickCount;
            if (checkWindow != IntPtr.Zero) return;                                         // a swap is still being checked
            bool fresh = !ReferenceEquals(r, othersFor);
            if (!fresh && unchecked(now - lastOthers) < 1500) return;
            if (fresh) { othersFor = r; otherTries.Clear(); }
            lastOthers = now;
            if (unchecked(now - Input.LastTyped) < Math.Max(2500, Guard.Cfg.TypingMs + 500)) return;   // you're typing: not now
            IntPtr fg = Native.GetForegroundWindow();
            uint fgPid = 0;
            if (fg != IntPtr.Zero) Native.GetWindowThreadProcessId(fg, out fgPid);
            if (fg != IntPtr.Zero && Native.FullScreen(fg) && !Guard.ShellClasses.Contains(Guard.ClassOf(fg)) && !IsBrowser(Program.ProcName(fgPid))) return;
            // Windows' own pop-ups in front (a notification, Start, search, a permission prompt): you may be using them, and
            // Windows doesn't let another app come in front of them anyway. Wait until they're gone, so the tries aren't
            // used up on them (after two the window would only be swapped once you click into it).
            if (fg != IntPtr.Zero && WindowsPopups.Contains(Program.ProcName(fgPid))) return;
            var wins = new List<KeyValuePair<IntPtr, string>>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (h == fg || !Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.GetWindow(h, 4) != IntPtr.Zero) return true;  // GW_OWNER
                if ((Native.GetWindowLong(h, -20) & 0x80) != 0) return true;                                                           // a tool window
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                string proc = Program.ProcName(pid);
                if (!IsBrowser(proc) || Native.Cloaked(h) || Native.GetWindowTextLength(h) == 0) return true;
                wins.Add(new KeyValuePair<IntPtr, string>(h, proc));
                return true;
            }, IntPtr.Zero);
            if (otherTries.Count > 64) otherTries.Clear();
            int reading = 0;
            foreach (var kv in wins)
            {
                IntPtr h = kv.Key;
                int tries, at;
                otherTries.TryGetValue(h, out tries);
                if (tries >= 2) continue;                                                   // it didn't take twice: it's swapped when you open it
                if (acted.TryGetValue(h, out at) && unchecked(now - at) < 2500) continue;
                int r0 = Environment.TickCount;
                string value = Address(h), host, path;
                reading += unchecked(Environment.TickCount - r0);
                if (value == null || !SiteMatch.Parse(value, out host, out path) || r.Sites.Match(host, path) == null) continue;
                otherTries[h] = tries + 1;
                OthersReadMs = reading;
                Front(h, kv.Value, r, fg);
                return;                                                                     // one at a time; the next one in a moment
            }
        }

        static void Front(IntPtr win, string proc, Rules r, IntPtr was)
        {
            var sw = Stopwatch.StartNew();
            var t = new StringBuilder();
            try { Front(win, proc, r, was, sw, t); }
            finally { FrontTrace = t.ToString(); }
        }

        static void Front(IntPtr win, string proc, Rules r, IntPtr was, Stopwatch sw, StringBuilder t)
        {
            if (!Guard.BringBack(win))
            {
                Program.Log("Couldn't bring " + proc + " forward to swap a blocked site it shows: " + Guard.LastBring + ".");
                t.Append("couldn't bring it forward: " + Guard.LastBring);
                return;
            }
            t.Append("forward at " + sw.ElapsedMilliseconds + " ms");
            Interlocked.Increment(ref Fronted);
            Thread.Sleep(120);
            trace = "not swapped";
            CheckBrowser(r);
            t.Append(", address put in at " + sw.ElapsedMilliseconds + " ms (" + trace + ")");
            // Once the block page shows, back to the window you were in. Until then this one stays in front, so the
            // usual second try (or sending it to the taskbar) happens as it would in the window you're using.
            bool shows = false;
            string site, back;
            var wait = Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 2500 && Native.GetForegroundWindow() == win)
            {
                Thread.Sleep(150);
                if (Program.ReadBlockPage(Address(win), out site, out back)) { shows = true; break; }
            }
            t.Append(shows ? ", block page at " + sw.ElapsedMilliseconds + " ms" : ", no block page yet")
             .Append(Native.GetForegroundWindow() == win ? "" : ", no longer in front");
            if (!shows || Native.GetForegroundWindow() != win) return;
            checkWindow = IntPtr.Zero;
            if (was == IntPtr.Zero || !Native.IsWindow(was) || !Native.IsWindowVisible(was) || Native.IsIconic(was)) return;
            if (Guard.ShellClasses.Contains(Guard.ClassOf(was))) return;                    // the taskbar or the desktop: stay on the block page
            Guard.BringBack(was);
            t.Append(", back to the app you were in at " + sw.ElapsedMilliseconds + " ms");
        }

        // Sends every window of a blocked app to the taskbar.
        static void SweepApps(Rules r)
        {
            var hits = new List<KeyValuePair<IntPtr, string>>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.GetWindow(h, 4) != IntPtr.Zero) return true;  // GW_OWNER
                if ((Native.GetWindowLong(h, -20) & 0x80) != 0) return true;                                                  // a tool window
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                string proc = Program.ProcName(pid);
                if (proc.Length > 0 && r.Apps.Contains(proc) && !Never.Contains(proc)) hits.Add(new KeyValuePair<IntPtr, string>(h, proc));
                return true;
            }, IntPtr.Zero);
            foreach (var kv in hits)
            {
                Native.ShowWindowAsync(kv.Key, 6);   // SW_MINIMIZE
                Told(kv.Value, Program.AppName(kv.Value), "app");
            }
        }

        static void Told(string key, string name, string kind)
        {
            int now = Environment.TickCount, last;
            if (told.TryGetValue(key, out last) && unchecked(now - last) < 20000) return;
            told[key] = now;
            Program.Blocked(kind, key);
            if (kind == "app") Notice.Show(name + " is blocked", Program.Again(Current) + " Back to what you were doing.");
        }

        static void CheckBrowser(Rules r)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return;
            uint pid;
            Native.GetWindowThreadProcessId(fg, out pid);
            string proc = Program.ProcName(pid);
            if (!IsBrowser(proc)) return;
            int now = Environment.TickCount, at;

            // Straight after swapping a page: if the address still shows the blocked site, try once more, typing the
            // address this time; if that doesn't take either, send the window down instead.
            bool retry = false;
            if (checkWindow != IntPtr.Zero && unchecked(now - checkAt) > 6000) checkWindow = IntPtr.Zero;   // long past: the page has moved on
            string seenSite, seenBack;
            if (checkWindow == fg && Program.ReadBlockPage(Address(fg), out seenSite, out seenBack)) checkWindow = IntPtr.Zero;   // it opened
            if (checkWindow == fg && unchecked(now - checkAt) > 1500)
            {
                // (Once the block page has been seen, a site shown later is a new visit: it's simply swapped again.)
                string again = Address(fg);
                string h2, p2;
                checkWindow = IntPtr.Zero;
                if (again != null && SiteMatch.Parse(again, out h2, out p2) && SiteMatch.Matches(checkSite, h2, p2) && r.Sites.Match(h2, p2) != null)
                {
                    if (!checkRetried)
                    {
                        Program.Log("The block page didn't open in " + proc + " (it shows " + again + "; " + trace + "): trying again.");
                        Interlocked.Increment(ref Retried);
                        acted.Remove(fg);
                        retry = true;
                    }
                    else
                    {
                        Program.Log("Couldn't swap the page for " + checkSite + " in " + proc + ": sent the window to the taskbar.");
                        Interlocked.Increment(ref Minimized);
                        Native.ShowWindowAsync(fg, 6);
                        return;
                    }
                }
            }
            if (acted.TryGetValue(fg, out at) && unchecked(now - at) < 2500) return;

            Bar bar = BarFor(fg);
            if (bar == null) { CheckTitle(fg, proc, r); return; }
            string value;
            ValuePattern vp;
            try
            {
                if (bar.El.Current.HasKeyboardFocus) return;     // you're typing an address: wait until you've gone to it
                object o;
                if (!bar.El.TryGetCurrentPattern(ValuePattern.Pattern, out o)) { bars.Remove(fg); return; }
                vp = (ValuePattern)o;
                value = vp.Current.Value;
            }
            catch { bars.Remove(fg); return; }
            string host, path;
            if (!SiteMatch.Parse(value, out host, out path)) return;
            string hit = r.Sites.Match(host, path);
            if (hit == null) return;
            Swap(fg, bar, vp, hit, proc, r, value, retry);
        }

        // Puts the block page where the blocked one was: into the address bar, then Enter.
        static void Swap(IntPtr fg, Bar bar, ValuePattern vp, string site, string proc, Rules r, string from, bool retry)
        {
            acted[fg] = Environment.TickCount;
            if (acted.Count > 64) acted.Clear();
            // Noted before the page opens, so the page never reads an old list without its own site on it.
            Program.NoteShown(site);
            string url = Program.BlockPage(site, r, from);
            lock (pages) { pages[fg] = Environment.TickCount; if (pages.Count > 64) pages.Clear(); }
            bool done = !retry && PutAddress(fg, bar, vp, url);
            if (!done && !retry) trace += ", typed";
            if (!done && Native.GetForegroundWindow() == fg)
            {
                // Some browsers don't take a new address that way: type it, as you would.
                Native.Keys(0x11, 0x4C);        // Ctrl+L
                Thread.Sleep(120);
                Native.Type(url);
                Native.Keys(0x0D);
                done = true;
            }
            checkWindow = fg; checkSite = site; checkAt = Environment.TickCount; checkRetried = retry;
            if (!retry) Program.Log("Blocked " + site + " in " + proc + ".");
            Told(site, site, "site");
        }

        // Browser windows that were sent to the block page. When you're looking at one and its site isn't blocked any
        // more (you switched modes, a break started, the session ended), it goes back to the address you wanted.
        // The page does this by itself too (it reads blocked-state.js); this covers browsers that don't let it.
        static readonly Dictionary<IntPtr, int> pages = new Dictionary<IntPtr, int>();
        static int lastRestore = Environment.TickCount - 60000;

        static void RestorePages(Rules r)
        {
            int now = Environment.TickCount;
            if (unchecked(now - lastRestore) < 700) return;
            lastRestore = now;
            IntPtr fg = Native.GetForegroundWindow();
            lock (pages) { if (fg == IntPtr.Zero || !pages.ContainsKey(fg)) { if (r == null && pages.Count == 0 && bars.Count > 0) bars.Clear(); return; } }
            if (!Native.IsWindow(fg)) { lock (pages) pages.Remove(fg); return; }
            int at;
            if (acted.TryGetValue(fg, out at) && unchecked(now - at) < 2500) return;
            Bar bar = BarFor(fg);
            if (bar == null) return;
            ValuePattern vp;
            string value;
            try
            {
                if (bar.El.Current.HasKeyboardFocus) return;
                object o;
                if (!bar.El.TryGetCurrentPattern(ValuePattern.Pattern, out o)) return;
                vp = (ValuePattern)o;
                value = vp.Current.Value;
            }
            catch { bars.Remove(fg); return; }
            string site, back;
            if (!Program.ReadBlockPage(value, out site, out back)) { lock (pages) pages.Remove(fg); return; }
            if (Program.StillBlocked(site, r) || back.Length == 0) return;
            acted[fg] = now;
            bool done = PutAddress(fg, bar, vp, back);
            if (!done && Native.GetForegroundWindow() == fg)
            {
                Native.Keys(0x11, 0x4C);        // Ctrl+L
                Thread.Sleep(120);
                Native.Type(back);
                Native.Keys(0x0D);
            }
            lock (pages) pages.Remove(fg);
            Program.Log("Opened " + site + " again: it isn't blocked any more.");
        }

        // A browser window with no address bar (a site installed as an app): go by its title.
        static void CheckTitle(IntPtr fg, string proc, Rules r)
        {
            var sb = new StringBuilder(512);
            Native.GetWindowText(fg, sb, sb.Capacity);
            string title = sb.ToString().ToLowerInvariant();
            if (title.Length == 0) return;
            var words = new HashSet<string>(title.Split(new[] { ' ', '-', '|', ':', '.', ',', '(', ')', '/', '–', '—', '·' }, StringSplitOptions.RemoveEmptyEntries));
            foreach (string w in words)
            {
                string site;
                if (!r.Words.TryGetValue(w, out site)) continue;
                acted[fg] = Environment.TickCount;
                Native.ShowWindowAsync(fg, 6);
                Program.Log("Blocked " + site + " (an app window of " + proc + ").");
                Told(site, site, "site");
                Notice.Show(site + " is blocked", Program.Again(r));
                return;
            }
        }

        public static string Address(IntPtr hwnd)
        {
            Bar bar = BarFor(hwnd);
            if (bar == null) return null;
            try
            {
                object o;
                if (!bar.El.TryGetCurrentPattern(ValuePattern.Pattern, out o)) return null;
                return ((ValuePattern)o).Current.Value;
            }
            catch { bars.Remove(hwnd); return null; }
        }

        // The address bar of a browser window, found once and kept for a minute. Null when it has none.
        static Bar BarFor(IntPtr hwnd)
        {
            Bar b;
            int now = Environment.TickCount;
            if (bars.TryGetValue(hwnd, out b) && unchecked(now - b.FoundAt) < (b.El == null ? 5000 : 60000)) return b.El == null ? null : b;
            if (bars.Count > 32) bars.Clear();
            b = new Bar();
            b.FoundAt = now;
            try { b.El = FindBar(AutomationElement.FromHandle(hwnd)); }
            catch { b.El = null; }
            bars[hwnd] = b;
            return b.El == null ? null : b;
        }

        // Looks through the browser's own controls (never into the page) for the address box: the first text box
        // with a name like "Address and search bar", or else the first text box at all.
        public static AutomationElement FindBar(AutomationElement root)
        {
            var walker = TreeWalker.ControlViewWalker;
            var queue = new Queue<AutomationElement>();
            queue.Enqueue(root);
            AutomationElement first = null;
            int seen = 0;
            while (queue.Count > 0 && seen < 700)
            {
                var e = queue.Dequeue();
                seen++;
                ControlType type;
                string name;
                try { type = e.Current.ControlType; name = e.Current.Name ?? ""; }
                catch { continue; }
                if (type == ControlType.Document) continue;
                if (type == ControlType.Edit || type == ControlType.ComboBox)
                {
                    // Chromium's address bar is a text box; Firefox's is a combo box (a text box with a list of suggestions).
                    object o;
                    string n = name.ToLowerInvariant();
                    bool named = n.Contains("addres") || n.Contains("adres") || n.Contains("adress") || n.Contains("url") || n.Contains("direcci")
                        || n.Contains("indirizzo") || n.Contains("endere") || n.Contains("location") || n.Contains("adresse");
                    if (e.TryGetCurrentPattern(ValuePattern.Pattern, out o))
                    {
                        if (named) return e;
                        if (type == ControlType.Edit) { if (first == null) first = e; continue; }
                    }
                    if (type == ControlType.Edit) continue;
                }
                try
                {
                    for (var c = walker.GetFirstChild(e); c != null; c = walker.GetNextSibling(c)) queue.Enqueue(c);
                }
                catch { }
            }
            return first;
        }
    }

    // Blocking in every browser, private and incognito windows included: while sites are blocked, Windows' proxy setup
    // script (the "Use setup script" setting, which Chrome, Edge, Brave, Opera, Vivaldi, Arc, Firefox and most apps
    // follow) points at a tiny script Focus Guard serves on this PC only (127.0.0.1). The script sends every site
    // straight to the internet as usual, except the blocked ones, which it sends to Focus Guard, and Focus Guard
    // refuses them. Normal browsing never passes through Focus Guard. The script holds the blocked sites as short
    // fingerprints (36 bits, 6 characters each), so even the big lists fit Chrome's 1 MB limit for it. The rare site
    // that shares a fingerprint with a blocked one is sent to Focus Guard too, which checks it exactly and lets it through.
    // If Focus Guard isn't running, the script can't be read and browsers simply go straight to the internet.
    // Your own proxy settings, if you have any, are left alone (then only the address bar check blocks sites).
    static class NetBlock
    {
        const int OptPerConnection = 75, OptSettingsChanged = 39, OptRefresh = 37;
        const int ConnFlags = 1, ConnProxyServer = 2, ConnAutoConfigUrl = 4;
        const int TypeDirect = 1, TypeProxy = 2, TypeAutoUrl = 4, TypeAutoDetect = 8;
        const string Marker = "/focusguard-";
        const string Key = @"Software\OysterToolkit\FocusGuard";

        [StructLayout(LayoutKind.Sequential)]
        struct ConnList { public int Size; public IntPtr Connection; public int Count; public int Error; public IntPtr Options; }

        // The W versions: the setup script's address is read and written as Unicode text.
        [DllImport("wininet.dll", SetLastError = true, EntryPoint = "InternetSetOptionW")] static extern bool InternetSetOption(IntPtr h, int option, IntPtr buffer, int length);
        [DllImport("wininet.dll", SetLastError = true, EntryPoint = "InternetQueryOptionW")] static extern bool InternetQueryOption(IntPtr h, int option, IntPtr buffer, ref int length);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr h);

        // The 64 characters fingerprints are written with, in the order JavaScript and C# both sort them.
        public const int MaxScript = 1000000;
        public const string Digits = "-.0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

        public class Net
        {
            public readonly Dictionary<string, bool> Hosts = new Dictionary<string, bool>(StringComparer.Ordinal);   // true: blocked; false: kept open
            public string Pac = "";
            public int Count;
            // Blocked here, by the same rule as the script: the most specific site wins.
            public bool Blocks(string host)
            {
                string h = (host ?? "").ToLowerInvariant().Trim('.');
                if (h.StartsWith("www.")) h = h.Substring(4);
                while (h.Length > 0)
                {
                    bool b;
                    if (Hosts.TryGetValue(h, out b)) return b;
                    int dot = h.IndexOf('.');
                    if (dot < 0) return false;
                    h = h.Substring(dot + 1);
                }
                return false;
            }
        }

        static TcpListener listener;
        static int port;
        static string token;
        static volatile Net net;                 // what the script blocks now (null: nothing)
        static Blocker.Rules netFor;             // the rules it was made from
        static string netKey;                    // and their lists
        static bool active;                      // our script is Windows' setup script right now
        static int version, lastCheck = Environment.TickCount - 600000;
        static bool warnedForeign, warnedFail;
        public static bool Disabled;             // settings.ini NetBlock=false

        // 36-bit fingerprint of a site, as 6 characters. The setup script works it out the same way (see Build).
        public static string Print(string host)
        {
            uint a = 2166136261, b = 0x6C62272E;
            foreach (char c in host)
            {
                a = unchecked((a ^ c) * 16777619u);
                b = unchecked((b ^ c) * 16777619u);
            }
            var sb = new StringBuilder(6);
            uint x = a & 0x3FFFF, y = b & 0x3FFFF;
            for (int i = 2; i >= 0; i--) sb.Append(Digits[(int)((x >> (6 * i)) & 63)]);
            for (int i = 2; i >= 0; i--) sb.Append(Digits[(int)((y >> (6 * i)) & 63)]);
            return sb.ToString();
        }

        // The setup script for these rules: only whole sites (a page like reddit.com/r/all, or a site with a page
        // kept open under it, stays with the address bar check). Plain JavaScript that every proxy engine runs.
        public static Net Build(Blocker.Rules r)
        {
            var n = new Net();
            if (r == null) return n;
            var allowPaths = r.Sites.PathAllows;
            foreach (var kv in r.Sites.HostEntries)
            {
                if (kv.Value)
                {
                    bool pageOpen = false;
                    foreach (string p in allowPaths)
                    {
                        string ph = p.Substring(0, p.IndexOf('/'));
                        if (ph == kv.Key || ph.EndsWith("." + kv.Key, StringComparison.Ordinal)) { pageOpen = true; break; }
                    }
                    if (pageOpen) continue;
                }
                n.Hosts[kv.Key] = kv.Value;
            }
            var blocks = new List<string>(); var opens = new List<string>();
            foreach (var kv in n.Hosts) { (kv.Value ? blocks : opens).Add(Print(kv.Key)); if (kv.Value) n.Count++; }
            blocks.Sort(StringComparer.Ordinal); opens.Sort(StringComparer.Ordinal);
            // Past Chrome's 1 MB limit the whole script would be ignored: the sites that don't fit are left to the address bar.
            int room = (MaxScript - 4096) / 6 - opens.Count;
            if (blocks.Count > room)
            {
                Program.Log("Too many sites for the every-browser check (" + blocks.Count + "): the first " + room + " are in it, the address bar check covers the rest.");
                var kept = new HashSet<string>(blocks.GetRange(0, room), StringComparer.Ordinal);
                blocks.RemoveRange(room, blocks.Count - room);
                var drop = new List<string>();
                foreach (var kv in n.Hosts) if (kv.Value && !kept.Contains(Print(kv.Key))) drop.Add(kv.Key);
                foreach (string d in drop) n.Hosts.Remove(d);
                n.Count = blocks.Count;
            }
            var sb = new StringBuilder(blocks.Count * 6 + opens.Count * 6 + 4096);
            sb.Append("// Focus Guard (Oyster Toolkit): sends blocked sites to Focus Guard on this PC, everything else straight to the internet.\n");
            sb.Append("var FocusGuardFind = (function () {\n");
            sb.Append("var B = \"").Append(string.Join("", blocks.ToArray())).Append("\";\n");
            sb.Append("var O = \"").Append(string.Join("", opens.ToArray())).Append("\";\n");
            sb.Append("var D = \"" + Digits + "\";\n");
            sb.Append(@"function mul(a, b) { var al = a & 65535, ah = a >>> 16; return ((al * b) + (((ah * b) & 65535) * 65536)) % 4294967296; }
function enc(x) { var s = ''; for (var i = 2; i >= 0; i--) s += D.charAt(Math.floor(x / Math.pow(64, i)) % 64); return s; }
function print(h) {
  var a = 2166136261, b = 1818371886;
  for (var i = 0; i < h.length; i++) { var c = h.charCodeAt(i); a = mul((a ^ c) >>> 0, 16777619); b = mul((b ^ c) >>> 0, 16777619); }
  return enc(a % 262144) + enc(b % 262144);
}
function has(S, p) {
  var lo = 0, hi = S.length / 6 - 1;
  while (lo <= hi) { var mid = Math.floor((lo + hi) / 2), v = S.substr(mid * 6, 6); if (v == p) return true; if (v < p) lo = mid + 1; else hi = mid - 1; }
  return false;
}
return function (url, host) {
  var h = String(host).toLowerCase();
  while (h.charAt(h.length - 1) == '.') h = h.substring(0, h.length - 1);
  if (h.indexOf('.') < 0 || /^[0-9.]+$/.test(h) || h.indexOf(':') >= 0) return 'DIRECT';
  if (h.substring(0, 4) == 'www.') h = h.substring(4);
  while (h.length > 0) {
    var p = print(h);
    if (has(O, p)) return 'DIRECT';
    if (has(B, p)) return 'PROXY 127.0.0.1:" + port + @"';
    var dot = h.indexOf('.');
    if (dot < 0) break;
    h = h.substring(dot + 1);
  }
  return 'DIRECT';
};
})();
function FindProxyForURL(url, host) { return FocusGuardFind(url, host); }
");
            n.Pac = sb.ToString();
            return n;
        }

        // ---- called every half second from the main thread

        public static void Update(Blocker.Rules r)
        {
            bool want = !Disabled && r != null && r.Sites.Count > 0;
            if (want && listener == null && !Listen()) want = false;
            if (!want) { netFor = null; netKey = null; }
            else if (r != netFor && r.Key.Length > 0 && r.Key == netKey) netFor = r;     // the same lists, only a new end time
            else if (r != netFor)
            {
                netFor = r; netKey = r.Key;
                var n = Build(r);
                if (n.Hosts.Count > 0)
                {
                    net = n;
                    version++;
                    Apply();       // a new address makes browsers read the new script straight away
                    return;
                }
                want = false;      // only pages are blocked: the address bar check does it
            }
            if (want && net == null) want = false;
            if (!want)
            {
                if (active || net != null) { net = null; Remove(); }
                return;
            }
            // Put it back if something took it away (the script's address changes only when the rules do).
            int now = Environment.TickCount;
            if (unchecked(now - lastCheck) < 3000) return;
            lastCheck = now;
            string url; int flags;
            if (!Read(out flags, out url)) return;
            if (url == Url() && (flags & TypeAutoUrl) != 0) return;
            Apply();
        }

        static string Url() { return "http://127.0.0.1:" + port + Marker + token + ".pac?v=" + version; }

        static bool Listen()
        {
            if (token == null)
            {
                var bytes = new byte[12];
                using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
                token = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            }
            for (int p = 47390; p < 47400; p++)
            {
                try
                {
                    var l = new TcpListener(IPAddress.Loopback, p);
                    l.ExclusiveAddressUse = true;
                    l.Start(64);
                    listener = l; port = p;
                    var t = new Thread(AcceptLoop);
                    t.IsBackground = true;
                    t.Start();
                    return true;
                }
                catch { }
            }
            if (!warnedFail) { warnedFail = true; Program.Log("Couldn't open a port for blocking in every browser: only the address bar check blocks sites."); }
            return false;
        }

        // Makes our script Windows' setup script. Your settings from before are kept, to put back afterwards.
        static void Apply()
        {
            string url; int flags;
            if (net == null || !Read(out flags, out url)) return;
            bool ours = url != null && url.Contains(Marker);
            if (!ours && ((flags & TypeProxy) != 0 || ((flags & TypeAutoUrl) != 0 && !string.IsNullOrEmpty(url))))
            {
                if (!warnedForeign) { warnedForeign = true; Program.Log("This PC has its own proxy settings, so they're left alone: sites are blocked through the address bar only."); }
                return;
            }
            if (!ours) SaveBefore(flags);
            // Automatic detection goes before a setup script in most browsers, so it's off while ours is on.
            int set = TypeDirect | TypeAutoUrl;
            if (Write(set, Url()))
            {
                if (!active) Program.Log("Blocking in every browser and private window (" + net.Count + " sites).");
                active = true;
            }
        }

        // Puts back the settings from before ours. Also run at start, in case Focus Guard was ended without tidying up.
        public static void Remove()
        {
            string url; int flags;
            active = false;
            if (!Read(out flags, out url)) return;
            if (url == null || !url.Contains(Marker)) return;
            int before = TypeDirect;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    object v = k == null ? null : k.GetValue("ProxyFlagsBefore");
                    if (v is int) before = (int)v;
                }
            }
            catch { }
            before = (before & ~TypeAutoUrl & ~TypeProxy) | TypeDirect;
            if (Write(before, "")) Program.Log("Browsers go straight to the internet again.");
            try { using (var k = Registry.CurrentUser.OpenSubKey(Key, true)) if (k != null) k.DeleteValue("ProxyFlagsBefore", false); } catch { }
        }

        static void SaveBefore(int flags)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue("ProxyFlagsBefore", flags, RegistryValueKind.DWord); } catch { }
        }

        public static string TestUrl { get { return Url(); } }
        public static int Port { get { return port; } }
        public static bool TestRead(out int flags, out string url) { return Read(out flags, out url); }
        public static Net Current { get { return net; } }

        // ---- Windows' proxy settings, through the same interface as its Settings page

        static int OptSize { get { return IntPtr.Size == 8 ? 16 : 12; } }

        static bool Read(out int flags, out string url)
        {
            flags = TypeDirect; url = null;
            int os = OptSize, vo = IntPtr.Size == 8 ? 8 : 4;
            IntPtr opts = Marshal.AllocHGlobal(os * 2), list = IntPtr.Zero;
            try
            {
                for (int i = 0; i < os * 2; i++) Marshal.WriteByte(opts, i, 0);
                Marshal.WriteInt32(opts, 0, ConnFlags);
                Marshal.WriteInt32(opts, os, ConnAutoConfigUrl);
                var cl = new ConnList { Size = Marshal.SizeOf(typeof(ConnList)), Count = 2, Options = opts };
                int size = cl.Size;
                list = Marshal.AllocHGlobal(size);
                Marshal.StructureToPtr(cl, list, false);
                if (!InternetQueryOption(IntPtr.Zero, OptPerConnection, list, ref size)) return false;
                flags = Marshal.ReadInt32(opts, vo);
                IntPtr s = Marshal.ReadIntPtr(opts, os + vo);
                if (s != IntPtr.Zero) { url = Marshal.PtrToStringUni(s); GlobalFree(s); }
                return true;
            }
            catch { return false; }
            finally { Marshal.FreeHGlobal(opts); if (list != IntPtr.Zero) Marshal.FreeHGlobal(list); }
        }

        static bool Write(int flags, string url)
        {
            int os = OptSize, vo = IntPtr.Size == 8 ? 8 : 4;
            IntPtr opts = Marshal.AllocHGlobal(os * 2), list = IntPtr.Zero, s = Marshal.StringToHGlobalUni(url ?? "");
            try
            {
                for (int i = 0; i < os * 2; i++) Marshal.WriteByte(opts, i, 0);
                Marshal.WriteInt32(opts, 0, ConnFlags);
                Marshal.WriteInt32(opts, vo, flags);
                Marshal.WriteInt32(opts, os, ConnAutoConfigUrl);
                Marshal.WriteIntPtr(opts, os + vo, s);
                var cl = new ConnList { Size = Marshal.SizeOf(typeof(ConnList)), Count = 2, Options = opts };
                list = Marshal.AllocHGlobal(cl.Size);
                Marshal.StructureToPtr(cl, list, false);
                bool ok = InternetSetOption(IntPtr.Zero, OptPerConnection, list, cl.Size);
                InternetSetOption(IntPtr.Zero, OptSettingsChanged, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, OptRefresh, IntPtr.Zero, 0);
                if (!ok) Program.Log("Couldn't change the proxy setup script (error " + Marshal.GetLastWin32Error() + ").");
                return ok;
            }
            catch (Exception ex) { Program.Log("Couldn't change the proxy setup script: " + ex.Message); return false; }
            finally { Marshal.FreeHGlobal(opts); Marshal.FreeHGlobal(s); if (list != IntPtr.Zero) Marshal.FreeHGlobal(list); }
        }

        // ---- the little server on 127.0.0.1: the script, and the refusals

        static void AcceptLoop()
        {
            while (true)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); }
                catch { return; }
                ThreadPool.QueueUserWorkItem(delegate { try { Serve(c); } catch { } finally { try { c.Close(); } catch { } } });
            }
        }

        static readonly Dictionary<string, int> refused = new Dictionary<string, int>(StringComparer.Ordinal);
        public static int Refusals;              // for the self-test

        static void Serve(TcpClient c)
        {
            c.ReceiveTimeout = 20000; c.SendTimeout = 20000; c.NoDelay = true;
            var s = c.GetStream();
            byte[] rest;
            string head = ReadHead(s, out rest);
            if (head == null) return;
            string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            if (first.Length < 3) return;
            string method = first[0].ToUpperInvariant(), target = first[1];
            Net n = net;

            if (method == "CONNECT")
            {
                string host = target, portText = "443";
                int colon = target.LastIndexOf(':');
                if (colon > 0 && target.IndexOf(']') < colon) { host = target.Substring(0, colon); portText = target.Substring(colon + 1); }
                host = host.Trim('[', ']');
                if (n != null && n.Blocks(host)) { Refuse(s, host); return; }
                // Not blocked (any more): a browser still using the old script. Connect it through.
                int p;
                if (!int.TryParse(portText, out p)) return;
                using (var up = new TcpClient())
                {
                    try { up.Connect(host, p); }
                    catch { Send(s, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); return; }
                    Send(s, "HTTP/1.1 200 Connection established\r\n\r\n");
                    Pipe(s, up.GetStream(), rest);
                }
                return;
            }

            if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                Uri u;
                if (!Uri.TryCreate(target, UriKind.Absolute, out u)) return;
                var r = Blocker.Current;
                if ((n != null && n.Blocks(u.Host)) || (r != null && r.Sites.Match(SiteHost(u.Host), u.AbsolutePath) != null)) { Refuse(s, u.Host); return; }
                // A plain web page that isn't blocked any more: fetch it as the browser asked, then close.
                var sb = new StringBuilder();
                sb.Append(method).Append(' ').Append(u.PathAndQuery).Append(' ').Append(first[2]).Append("\r\n");
                for (int i = 1; i < lines.Length; i++)
                {
                    string l = lines[i];
                    if (l.Length == 0) continue;
                    string low = l.ToLowerInvariant();
                    if (low.StartsWith("proxy-connection:") || low.StartsWith("connection:") || low.StartsWith("proxy-authorization:")) continue;
                    sb.Append(l).Append("\r\n");
                }
                sb.Append("Connection: close\r\n\r\n");
                using (var up = new TcpClient())
                {
                    try { up.Connect(u.Host, u.Port); }
                    catch { Send(s, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); return; }
                    var us = up.GetStream();
                    byte[] h = Encoding.ASCII.GetBytes(sb.ToString());
                    us.Write(h, 0, h.Length);
                    Pipe(s, us, rest);
                }
                return;
            }

            // Asked of Focus Guard itself: only the script, and only at its secret address.
            string path = target;
            int q = path.IndexOf('?');
            if (q >= 0) path = path.Substring(0, q);
            if (method == "GET" && token != null && path == Marker + token + ".pac" && n != null)
            {
                byte[] body = Encoding.UTF8.GetBytes(n.Pac);
                Send(s, "HTTP/1.1 200 OK\r\nContent-Type: application/x-ns-proxy-autoconfig\r\nCache-Control: no-store\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                s.Write(body, 0, body.Length);
                return;
            }
            Send(s, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        }

        static string SiteHost(string host)
        {
            string h = host.ToLowerInvariant().Trim('.');
            return h.StartsWith("www.") ? h.Substring(4) : h;
        }

        // A blocked site: a refusal the browser shows as a connection error (secure sites), or a short page (plain ones).
        // The address bar check then swaps the tab for the full block page where it can.
        static void Refuse(Stream s, string host)
        {
            string h = SiteHost(host);
            Interlocked.Increment(ref Refusals);
            lock (refused)
            {
                int now = Environment.TickCount, last;
                if (!refused.TryGetValue(h, out last) || unchecked(now - last) > 60000)
                {
                    if (refused.Count > 200) refused.Clear();
                    refused[h] = now;
                    Program.Log("Blocked " + h + " (every-browser check).");
                }
            }
            string html = "<!DOCTYPE html><html><head><meta charset='utf-8'><meta name='color-scheme' content='light dark'><title>" + h + " can wait</title>"
                + "<style>body{font-family:'Segoe UI Variable Text','Segoe UI',system-ui,sans-serif;display:flex;align-items:center;justify-content:center;height:100vh;margin:0;background:Canvas;color:CanvasText}"
                + "div{text-align:center;max-width:420px}h1{font-size:26px;font-weight:600;margin:0 0 8px}p{opacity:.75;margin:0}</style></head>"
                + "<body><div><h1>" + h + " can wait</h1><p>Focus Guard is blocking it right now.</p></div></body></html>";
            byte[] body = Encoding.UTF8.GetBytes(html);
            Send(s, "HTTP/1.1 403 Forbidden\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
            s.Write(body, 0, body.Length);
        }

        static void Send(Stream s, string text) { byte[] b = Encoding.ASCII.GetBytes(text); s.Write(b, 0, b.Length); }

        static string ReadHead(Stream s, out byte[] rest)
        {
            rest = new byte[0];
            var buf = new byte[16384];
            int got = 0;
            while (got < buf.Length)
            {
                int n = s.Read(buf, got, buf.Length - got);
                if (n <= 0) return null;
                got += n;
                for (int i = Math.Max(0, got - n - 3); i + 3 < got; i++)
                {
                    if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10)
                    {
                        rest = new byte[got - i - 4];
                        Array.Copy(buf, i + 4, rest, 0, rest.Length);
                        return Encoding.ASCII.GetString(buf, 0, i);
                    }
                }
            }
            return null;
        }

        // Copies both ways until either side closes.
        static void Pipe(Stream browser, Stream site, byte[] early)
        {
            if (early.Length > 0) site.Write(early, 0, early.Length);
            var a = browser.CopyToAsync(site);
            var b = site.CopyToAsync(browser);
            System.Threading.Tasks.Task.WaitAny(a, b);
        }
    }

    // A small notice in the corner of the screen, in the style of a Windows notification: when a work period or
    // break starts, when a session ends, when a blocked app tries to open. It never takes the focus.
    static class Notice
    {
        static NoticeForm form;
        static readonly object gate = new object();
        public static bool Quiet;      // the self-test draws it without showing it

        public static void Show(string title, string body)
        {
            if (Quiet) return;
            try
            {
                lock (gate)
                {
                    if (form == null)
                    {
                        var ready = new ManualResetEvent(false);
                        var t = new Thread(delegate()
                        {
                            form = new NoticeForm();
                            IntPtr h = form.Handle;   // makes the window on this thread
                            ready.Set();
                            WF.Application.Run();
                        });
                        t.IsBackground = true;
                        t.SetApartmentState(ApartmentState.STA);
                        t.Start();
                        ready.WaitOne(5000);
                    }
                }
                if (form != null) form.BeginInvoke(new Action(delegate { form.Present(title, body); }));
            }
            catch (Exception ex) { Program.Log("Couldn't show a notice: " + ex.Message); }
        }
    }

    class NoticeForm : WF.Form
    {
        string title = "", body = "";
        readonly WF.Timer fade = new WF.Timer(), stay = new WF.Timer();
        bool closing, dark, win11;
        float scale = 1;
        SD.Font fTitle, fBody, fApp;

        public NoticeForm()
        {
            FormBorderStyle = WF.FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = WF.FormStartPosition.Manual;
            DoubleBuffered = true;
            Opacity = 0;
            fade.Interval = 15;
            fade.Tick += delegate { Step(); };
            stay.Tick += delegate { stay.Stop(); closing = true; fade.Start(); };
            MouseUp += delegate { stay.Stop(); closing = true; fade.Start(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override WF.CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x8;     // no activate, tool window (not in Alt+Tab), topmost
                cp.ClassStyle |= 0x20000;                  // a soft shadow
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2;   // DWMWCP_ROUND: Windows 11's rounded corners
            win11 = Native.DwmSetWindowAttribute(Handle, 33, ref round, 4) == 0;
        }

        public void Present(string t, string b)
        {
            title = t; body = b;
            closing = false;
            stay.Stop();
            Theme();
            Place();
            if (!Visible) { Opacity = 0; Show(); }
            Invalidate();
            fade.Start();
            stay.Interval = 5500;
            stay.Start();
        }

        void Theme()
        {
            dark = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    dark = v is int && (int)v == 0;
                }
            }
            catch { }
            BackColor = dark ? SD.Color.FromArgb(0x2B, 0x2B, 0x2B) : SD.Color.FromArgb(0xF9, 0xF9, 0xF9);
        }

        static string Family(string want, string fallback)
        {
            try { using (var f = new SD.FontFamily(want)) return want; } catch { return fallback; }
        }

        // Bottom right of the screen you're working on, just above the taskbar, sized for that screen's scaling.
        void Place()
        {
            IntPtr fg = Native.GetForegroundWindow();
            var screen = fg != IntPtr.Zero ? WF.Screen.FromHandle(fg) : WF.Screen.PrimaryScreen;
            uint dx = 96, dy = 96;
            try
            {
                IntPtr mon = Native.MonitorFromWindow(fg != IntPtr.Zero ? fg : Handle, 2);
                if (Native.GetDpiForMonitor(mon, 0, out dx, out dy) != 0) dx = 96;
            }
            catch { dx = (uint)(96 * Math.Max(1, CreateGraphics().DpiX / 96f)); }
            scale = dx / 96f;
            string ui = Family("Segoe UI Variable Text", "Segoe UI"), disp = Family("Segoe UI Variable Display", "Segoe UI");
            if (fTitle != null) { fTitle.Dispose(); fBody.Dispose(); fApp.Dispose(); }
            fTitle = new SD.Font(disp, 14.5f * scale, SD.FontStyle.Bold, SD.GraphicsUnit.Pixel);
            fBody = new SD.Font(ui, 13.5f * scale, SD.FontStyle.Regular, SD.GraphicsUnit.Pixel);
            fApp = new SD.Font(ui, 12f * scale, SD.FontStyle.Regular, SD.GraphicsUnit.Pixel);
            int w = (int)Math.Round(364 * scale), pad = (int)Math.Round(16 * scale);
            var flags = WF.TextFormatFlags.WordBreak | WF.TextFormatFlags.NoPadding;
            int textW = w - pad * 2;
            int hTitle = WF.TextRenderer.MeasureText(title, fTitle, new SD.Size(textW, 1000), flags).Height;
            int hBody = body.Length == 0 ? 0 : WF.TextRenderer.MeasureText(body, fBody, new SD.Size(textW, 1000), flags).Height;
            int h = pad + (int)Math.Round(20 * scale) + (int)Math.Round(10 * scale) + hTitle + (hBody > 0 ? (int)Math.Round(4 * scale) + hBody : 0) + pad + (int)Math.Round(2 * scale);
            var wa = screen.WorkingArea;
            int margin = (int)Math.Round(12 * scale);
            Bounds = new SD.Rectangle(wa.Right - w - margin, wa.Bottom - h - margin, w, h);
        }

        void Step()
        {
            double o = Opacity + (closing ? -0.12 : 0.1);
            if (!closing && o >= 1) { Opacity = 1; fade.Stop(); return; }   // fully opaque again: crisp ClearType text
            if (closing && o <= 0) { fade.Stop(); Opacity = 0; Hide(); return; }
            Opacity = o;
        }

        protected override void OnPaint(WF.PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
            var ink = dark ? SD.Color.White : SD.Color.FromArgb(0x1A, 0x1A, 0x1A);
            var sub = dark ? SD.Color.FromArgb(0xC8, 0xC8, 0xC8) : SD.Color.FromArgb(0x5C, 0x5C, 0x5C);
            int pad = (int)Math.Round(16 * scale);
            // The app's mark: a small shield, in Focus Guard's colours.
            float s = 16 * scale, x = pad, y = pad + 2 * scale;
            using (var path = new SD.Drawing2D.GraphicsPath())
            {
                path.AddLines(new[] {
                    new SD.PointF(x + s * 0.5f, y), new SD.PointF(x + s * 0.94f, y + s * 0.17f), new SD.PointF(x + s * 0.94f, y + s * 0.47f),
                    new SD.PointF(x + s * 0.5f, y + s), new SD.PointF(x + s * 0.06f, y + s * 0.47f), new SD.PointF(x + s * 0.06f, y + s * 0.17f) });
                path.CloseFigure();
                using (var br = new SD.Drawing2D.LinearGradientBrush(new SD.PointF(x, y), new SD.PointF(x + s, y + s), SD.Color.FromArgb(0x22, 0xC3, 0xE6), SD.Color.FromArgb(0x2B, 0x6F, 0xE0)))
                    g.FillPath(br, path);
            }
            var flags = WF.TextFormatFlags.WordBreak | WF.TextFormatFlags.NoPadding;
            int textW = Width - pad * 2;
            WF.TextRenderer.DrawText(g, "Focus Guard", fApp, new SD.Rectangle(pad + (int)Math.Round(24 * scale), pad + (int)Math.Round(2 * scale), textW, (int)Math.Round(20 * scale)), sub, BackColor, WF.TextFormatFlags.NoPadding);
            int top = pad + (int)Math.Round(30 * scale);
            var tr = new SD.Rectangle(pad, top, textW, 1000);
            int hTitle = WF.TextRenderer.MeasureText(title, fTitle, new SD.Size(textW, 1000), flags).Height;
            WF.TextRenderer.DrawText(g, title, fTitle, tr, ink, BackColor, flags);
            if (body.Length > 0)
                WF.TextRenderer.DrawText(g, body, fBody, new SD.Rectangle(pad, top + hTitle + (int)Math.Round(4 * scale), textW, 1000), sub, BackColor, flags);
            if (!win11)
                using (var pen = new SD.Pen(dark ? SD.Color.FromArgb(0x45, 0x45, 0x45) : SD.Color.FromArgb(0xDD, 0xDD, 0xDD)))
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        // For the self-test: the notice as a picture.
        public SD.Bitmap Picture(string t, string b, bool darkTheme)
        {
            title = t; body = b; dark = darkTheme;
            BackColor = dark ? SD.Color.FromArgb(0x2B, 0x2B, 0x2B) : SD.Color.FromArgb(0xF9, 0xF9, 0xF9);
            Place();
            dark = darkTheme;
            BackColor = dark ? SD.Color.FromArgb(0x2B, 0x2B, 0x2B) : SD.Color.FromArgb(0xF9, 0xF9, 0xF9);
            var bmp = new SD.Bitmap(Width, Height);
            using (var g = SD.Graphics.FromImage(bmp))
            {
                g.Clear(BackColor);
                OnPaint(new WF.PaintEventArgs(g, new SD.Rectangle(0, 0, Width, Height)));
            }
            return bmp;
        }
    }

    // The calm page a blocked site is swapped for (blocked.html, written next to the program).
    static class Page
    {
        public const string Html = @"<!DOCTYPE html>
<html lang='en'>
<head>
<meta charset='utf-8'>
<meta name='viewport' content='width=device-width, initial-scale=1'>
<title>This can wait</title>
<style>
  :root { --bg: #f3f3f3; --card: #ffffff; --ink: #1a1a1a; --mut: #5c5c5c; --line: #e5e5e5; --a1: #22c3e6; --a2: #2b6fe0; }
  @media (prefers-color-scheme: dark) { :root { --bg: #202020; --card: #2b2b2b; --ink: #ffffff; --mut: #c5c5c5; --line: #3a3a3a; } }
  * { box-sizing: border-box; }
  html, body { height: 100%; margin: 0; }
  body { background: var(--bg); color: var(--ink); font-family: 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
         display: flex; align-items: center; justify-content: center; -webkit-font-smoothing: antialiased; }
  .card { width: min(520px, calc(100vw - 48px)); background: var(--card); border: 1px solid var(--line); border-radius: 14px;
          padding: 44px 40px 36px; text-align: center; box-shadow: 0 8px 32px rgba(0,0,0,.08); animation: in .45s cubic-bezier(.2,.8,.2,1) both; }
  @keyframes in { from { opacity: 0; transform: translateY(8px); } to { opacity: 1; transform: none; } }
  .mark { width: 64px; height: 64px; margin: 0 auto 22px; border-radius: 50%; display: grid; place-items: center;
          background: linear-gradient(135deg, var(--a1), var(--a2)); box-shadow: 0 6px 20px rgba(43,111,224,.35); }
  h1 { font-family: 'Segoe UI Variable Display', 'Segoe UI', system-ui, sans-serif; font-size: 28px; font-weight: 600; margin: 0 0 10px; letter-spacing: -.2px; overflow-wrap: anywhere; }
  p { color: var(--mut); font-size: 15px; line-height: 1.5; margin: 0 auto; max-width: 400px; }
  .time { font-family: 'Segoe UI Variable Display', 'Segoe UI', system-ui, sans-serif; font-variant-numeric: tabular-nums; font-size: 56px; font-weight: 600;
          margin: 26px 0 4px; background: linear-gradient(135deg, var(--a1), var(--a2)); -webkit-background-clip: text; background-clip: text; color: transparent; }
  .small { font-size: 13px; }
  a.btn { display: none; margin-top: 24px; padding: 9px 18px; border-radius: 10px; background: var(--a2); color: #fff; text-decoration: none; font-weight: 600; font-size: 14px; cursor: default; }
  a.btn:hover { opacity: .9; }
  .foot { margin-top: 28px; font-size: 12px; color: var(--mut); opacity: .8; }
</style>
</head>
<body>
  <div class='card'>
    <div class='mark'>
      <svg width='30' height='30' viewBox='0 0 24 24' fill='none' stroke='#fff' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round'>
        <path d='M12 2.5 19.5 5.5V11c0 4.6-3.1 8.3-7.5 10.5C7.6 19.3 4.5 15.6 4.5 11V5.5Z'/><path d='m8.8 11.6 2.2 2.2 4.4-4.4'/>
      </svg>
    </div>
    <h1 id='title'>This can wait</h1>
    <p id='lede'>You're in a focus session. Your attention is on your work right now.</p>
    <div class='time' id='left'></div>
    <p class='small' id='when'></p>
    <a class='btn' id='open' href='#'>Open it</a>
    <div class='foot'>Focus Guard &middot; Oyster Toolkit</div>
  </div>
<script>
  var q = {};
  location.hash.replace(/^#/, '').split('&').forEach(function (kv) { var i = kv.indexOf('='); if (i > 0) q[kv.slice(0, i)] = decodeURIComponent(kv.slice(i + 1)); });
  // The address after url= is the rest of the hash, so it can hold & and # of its own.
  var hu = location.hash.indexOf('&url=');
  if (hu >= 0) { try { q.url = decodeURIComponent(location.hash.slice(hu + 5)); } catch (e) { q.url = ''; } }
  var site = (q.site || '').replace(/[^a-z0-9.\-\/_]/gi, '');
  var back = /^https?:\/\//i.test(q.url || '') ? q.url : (site ? 'https://' + site : '');
  var leaving = false;
  // If going back doesn't happen (the browser dropped it, say because Focus Guard put this page in again at that
  // moment), the page carries on checking instead of waiting forever. Asking again drops the load that's under way,
  // so each wait is twice as long as the last: a site that takes 6 seconds to answer never opened when it was 5 every time.
  var patience = 5000;
  function goBack() {
    if (leaving || !back) return;
    leaving = true;
    console.info('Focus Guard: no longer blocked, going back to ' + back);
    location.replace(back);
    setTimeout(function () { if (!leaving) return; leaving = false; console.info('Focus Guard: still here, checking again'); poll(); }, patience);
    patience = Math.min(patience * 2, 60000);
  }
  // Put in again for another site (only the part after # changes, so the browser keeps this page): start afresh.
  window.addEventListener('hashchange', function () { location.reload(); });
  // Focus Guard keeps blocked-state.js next to this page: the sites that are blocked right now. Once this one
  // isn't (you switched modes, a break started, the session ended, Focus Guard closed), the page goes back to it.
  window.fgState = function (st) {
    if (!site || !st || !st.blocked) return;
    for (var i = 0; i < st.blocked.length; i++) if (String(st.blocked[i]).toLowerCase() === site.toLowerCase()) return;
    goBack();
  };
  // Each check loads blocked-state.js afresh. A load that never finishes mustn't end the checking, so the next one
  // comes after 4 seconds at most.
  function poll() {
    if (leaving) return;
    var s = document.createElement('script'), done = false;
    function next(e) { if (done) return; done = true; if (e && e.type == 'error') console.info('Focus Guard: blocked-state.js didn\'t load'); if (s.parentNode) s.parentNode.removeChild(s); setTimeout(poll, 1200); }
    s.onload = s.onerror = next;
    setTimeout(next, 4000);
    s.src = 'blocked-state.js?t=' + Date.now();
    document.head.appendChild(s);
  }
  poll();
  var until = parseInt(q.until || '0', 10);
  var mode = (q.mode || '').slice(0, 40);
  if (site) { document.getElementById('title').textContent = site + ' can wait'; document.title = site + ' can wait'; }
  if (mode) document.getElementById('lede').textContent = until ? 'You\'re focusing in ' + mode + ' mode. Your attention is on your work right now.'
    : 'You\'re in ' + mode + ' mode. It opens again when you switch modes.';
  function pad(n) { return (n < 10 ? '0' : '') + n; }
  function tick() {
    var ms = until - Date.now();
    if (!until) { document.getElementById('left').textContent = ''; return; }
    if (ms <= 0) {
      document.getElementById('title').textContent = 'Time for a break';
      document.getElementById('lede').textContent = site ? 'You can open ' + site + ' now.' : 'Blocking is off until your next focus period.';
      document.getElementById('left').textContent = '';
      document.getElementById('when').textContent = '';
      var b = document.getElementById('open');
      if (site) { b.href = back; b.textContent = 'Open ' + site; b.style.display = 'inline-block'; }
      return;
    }
    var s = Math.ceil(ms / 1000), h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60);
    document.getElementById('left').textContent = (h > 0 ? h + ':' + pad(m) : m) + ':' + pad(s % 60);
    document.getElementById('when').textContent = 'Opens again at ' + new Date(until).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' });
    setTimeout(tick, 1000 - (Date.now() % 1000) + 5);
  }
  tick();
</script>
</body>
</html>
";
    }

    // --selftest <folder>: checks the timer, the site matching, draws the notice, and blocks a page in a real
    // browser (Edge and Chrome, where installed). Writes selftest.txt and pictures there; exit code 1 on a failure.
    static class SelfTest
    {
        static readonly StringBuilder report = new StringBuilder();
        static int failed;

        static void Check(string what, bool ok)
        {
            report.AppendLine((ok ? "OK    " : "FAIL  ") + what);
            if (!ok) failed++;
        }

        public static int Run(string folder)
        {
            Directory.CreateDirectory(folder);
            Program.UsePaths(folder);
            Notice.Quiet = true;
            try
            {
                Timer();
                Sites();
                Lists(folder);
                NetLogic(folder);
                Pictures(folder);
                if (Environment.GetEnvironmentVariable("FG_SELFTEST_NO_BROWSERS") == "1") { report.AppendLine("SKIP  browsers (FG_SELFTEST_NO_BROWSERS)"); }
                else
                {
                    var found = new List<string[]>();
                    foreach (var b in new[] {
                        new[] { "Edge", @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe", "msedge" },
                        new[] { "Chrome", @"%ProgramFiles%\Google\Chrome\Application\chrome.exe", "chrome" },
                        new[] { "Firefox", @"%ProgramFiles%\Mozilla Firefox\firefox.exe", "firefox" } })
                    {
                        string exe = Environment.ExpandEnvironmentVariables(b[1]);
                        if (!File.Exists(exe)) { report.AppendLine("SKIP  " + b[0] + " isn't installed"); continue; }
                        found.Add(new[] { b[0], exe, b[2] });
                        report.AppendLine("      " + b[0] + " counts as a browser: " + Blocker.IsBrowser(b[2]));
                    }
                    ProcNames();
                    report.AppendLine("      browsers Windows lists as installed: " + string.Join(", ", new List<string>(Blocker.InstalledBrowsers()).ToArray()));
                    // The address bar check, in normal and private windows.
                    foreach (var b in found) { Browser(b[0], b[1], b[2], folder, false); Browser(b[0], b[1], b[2], folder, true); }
                    // The tests below need the front of the screen; a browser's first-run prompt mustn't be holding it
                    // (Firefox once asked Windows to pin it to the taskbar, and that notification stayed in front).
                    Thread.Sleep(1500);
                    string popup = PopupInFront();
                    Check("no Windows pop-up from the browsers is in front" + (popup == null ? "" : " (" + popup + ")"), popup == null);
                    // A site already open in a window behind another app, when blocking starts.
                    foreach (var b in found) Behind(b[0], b[1], b[2], folder);
                    // Blocking in every browser: Windows' proxy setup script.
                    NetSystem(folder);
                    foreach (var b in found) NetBrowser(b[0], b[1], b[2], folder);
                }
            }
            catch (Exception ex) { Check("no errors (" + ex + ")", false); }
            finally { Blocker.Current = null; try { NetBlock.Update(null); NetBlock.Remove(); } catch { } }
            File.WriteAllText(Path.Combine(folder, "selftest.txt"), report.ToString());
            return failed == 0 ? 0 : 1;
        }

        static void Timer()
        {
            var s = new Session();
            s.Kind = "pomodoro"; s.Work = 25; s.Break = 5; s.Rounds = 4;
            s.StartUtc = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
            Check("Pomodoro 4 x 25 + 3 x 5 lasts 115 minutes", s.TotalMs == 115 * 60000L);
            var p = s.At(0);
            Check("starts with work, round 1", p.Work && p.Round == 1 && p.Index == 0);
            p = s.At(25 * 60000L);
            Check("break after 25 minutes", !p.Work && p.Index == 1 && p.EndMs == 30 * 60000L);
            p = s.At(30 * 60000L + 1);
            Check("round 2 after the break", p.Work && p.Round == 2);
            p = s.At(114 * 60000L);
            Check("ends on round 4 of work", p.Work && p.Round == 4);
            Check("over after 115 minutes", s.Over(s.StartUtc.AddMinutes(115)) && !s.Over(s.StartUtc.AddMinutes(114.9)));
            s.SkipMs = 5 * 60000L;
            Check("skipping moves the timer ahead", s.At(s.Elapsed(s.StartUtc.AddMinutes(20))).Index == 1);
            s.SkipMs = 0;
            s.PausedAtUtc = s.StartUtc.AddMinutes(10);
            Check("paused time doesn't count", s.Elapsed(s.StartUtc.AddMinutes(50)) == 10 * 60000L);
            s.PausedAtUtc = DateTime.MinValue; s.PausedMs = 40 * 60000L;
            Check("time paused before doesn't count", s.Elapsed(s.StartUtc.AddMinutes(50)) == 10 * 60000L);
            s.PausedMs = 0;

            s.Locked = true; s.Sites.Add("youtube.com"); s.Apps.Add("Discord");
            var back = Session.Parse(s.Text().Replace("\r", "").Split('\n'));
            Check("a session reads back as it was written", back != null && back.Text() == s.Text() && back.Locked && back.Sites.Count == 1);
            Check("locked while it runs", s.LockedNow(s.StartUtc.AddMinutes(60)) && !s.LockedNow(s.StartUtc.AddMinutes(116)));
            var plain = new Session();
            plain.Minutes = 13 * 60; plain.Locked = true; plain.StartUtc = s.StartUtc;
            Check("a lock never holds past 12 hours", !plain.LockedNow(s.StartUtc.AddMinutes(1)));
            Check("a file without a start is no session", Session.Parse(new[] { "Kind=focus" }) == null);
        }

        static void Sites()
        {
            string h, p;
            Check("cleans a pasted address", SiteMatch.Clean("https://www.YouTube.com/") == "youtube.com");
            Check("keeps a path", SiteMatch.Clean("reddit.com/r/all/") == "reddit.com/r/all");
            Check("reads an address bar without https", SiteMatch.Parse("youtube.com/watch?v=1", out h, out p) && h == "youtube.com" && p == "/watch?v=1");
            Check("reads an address with a port and login", SiteMatch.Parse("https://me@www.example.com:8080/a", out h, out p) && h == "example.com");
            Check("a search isn't a site", !SiteMatch.Parse("funny cat videos", out h, out p));
            Check("a file isn't a site", !SiteMatch.Parse("C:/Users/x/blocked.html#site=youtube.com", out h, out p) && !SiteMatch.Parse("file:///C:/x.html", out h, out p));
            Check("browser pages aren't sites", !SiteMatch.Parse("edge://settings", out h, out p) && !SiteMatch.Parse("about:blank", out h, out p));
            Check("blocks subdomains", SiteMatch.Matches("youtube.com", "m.youtube.com", "/"));
            Check("not lookalikes", !SiteMatch.Matches("youtube.com", "notyoutube.com", "/"));
            Check("a path blocks the pages under it", SiteMatch.Matches("reddit.com/r/all", "reddit.com", "/r/all/top"));
            Check("but not others", !SiteMatch.Matches("reddit.com/r/all", "reddit.com", "/r/allx") && !SiteMatch.Matches("reddit.com/r/all", "reddit.com", "/r/books"));
            Check("the word for app windows", SiteMatch.Word("youtube.com") == "youtube" && SiteMatch.Word("x.com") == "");
        }

        // Block lists, modes, and what a mode blocks.
        static void Lists(string folder)
        {
            var set = new SiteSet();
            set.AddAll(new[] { "amazon.com", "!aws.amazon.com", "reddit.com/r/all", "www.YouTube.com", "not a site", "nytimes.com/games", "!nytimes.com/games/wordle" });
            Check("a set blocks a site and its subdomains", set.Match("amazon.com", "/") == "amazon.com" && set.Match("smile.amazon.com", "/x") == "amazon.com");
            Check("a ! line keeps a subdomain open", set.Match("aws.amazon.com", "/") == null && set.Match("console.aws.amazon.com", "/") == null);
            Check("a path blocks only its pages", set.Match("reddit.com", "/r/all/top") == "reddit.com/r/all" && set.Match("reddit.com", "/r/books") == null);
            Check("a ! path wins over a wider path", set.Match("nytimes.com", "/games/connections") == "nytimes.com/games" && set.Match("nytimes.com", "/games/wordle/index.html") == null);
            Check("entries are cleaned, and junk is skipped", set.Match("m.youtube.com", "/") == "youtube.com" && set.Blocked == 4);
            Check("lookalikes aren't blocked", set.Match("notamazon.com", "/") == null && set.Match("com", "/") == null);
            var big = new SiteSet();
            for (int i = 0; i < 100000; i++) big.Add("site" + i + ".example");
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 10000; i++) big.Match("a.b.site" + (i * 7) + ".example", "/");
            Check("100,000 sites: 10,000 lookups in under 200 ms (" + sw.ElapsedMilliseconds + " ms)", sw.ElapsedMilliseconds < 200 && big.Match("x.site99999.example", "/") != null);

            Directory.CreateDirectory(Path.Combine(folder, "presets"));
            Directory.CreateDirectory(Path.Combine(folder, "lists"));
            Directory.CreateDirectory(Path.Combine(folder, "downloads"));
            File.WriteAllLines(Path.Combine(folder, "presets\\social.txt"), new[] { "# Name: Social media", "# Color: #3B6CF6", "# Order: 10", "facebook.com", "reddit.com", "x.com" });
            File.WriteAllLines(Path.Combine(folder, "presets\\adult.txt"), new[] { "# Name: Adult content", "pornhub.com" });
            File.WriteAllLines(Path.Combine(folder, "downloads\\adult.txt"), new[] { "# From the internet", "0.0.0.0 example-adult.test", "www.second-adult.test" });
            File.WriteAllLines(Path.Combine(folder, "lists\\social.txt"), new[] { "+bsky.app", "-x.com" });
            File.WriteAllLines(Path.Combine(folder, "lists\\mine.txt"), new[] { "# Name: My sites", "example.com" });
            var social = BlockList.Load(folder, "social");
            Check("a preset reads its name and sites", social != null && social.Preset && social.Name == "Social media" && social.Order == 10);
            Check("your changes to a preset count", social != null && social.Entries.Contains("bsky.app") && !social.Entries.Contains("x.com") && social.Entries.Contains("reddit.com"));
            var adult = BlockList.Load(folder, "adult");
            Check("a preset's downloaded part counts, written either way", adult != null && adult.Entries.Contains("second-adult.test") && adult.Entries.Contains("example-adult.test") && adult.Entries.Count == 3);
            Check("a list of your own", BlockList.Load(folder, "mine") != null && BlockList.Load(folder, "mine").Name == "My sites" && BlockList.Load(folder, "nope") == null);

            Check("without modes.ini, the built-in modes", Mode.Read(Path.Combine(folder, "none.ini")).Count == 3);
            File.WriteAllLines(Path.Combine(folder, "modes.ini"), new[] { "[study]", "Name=Study", "Lists=social, Mine", "Apps=Discord.exe,Steam", "[off]", "Name=Nope", "[study]", "Name=Twice" });
            var ms = Mode.Read(Path.Combine(folder, "modes.ini"));
            Check("modes.ini reads back", ms.Count == 1 && ms[0].Name == "Study" && ms[0].Lists.Count == 2 && ms[0].Lists[1] == "mine" && ms[0].Apps[0] == "Discord");

            // The mode you're in blocks until you switch.
            File.WriteAllLines(Path.Combine(folder, "settings.ini"), new[] { "Mode=study", "Log=false" });
            Guard.Cfg = Settings.Read(Path.Combine(folder, "settings.ini"));
            var r = StandingNow();
            Check("a mode blocks its lists and apps", r != null && r.UntilSwitch && r.Sites.Match("www.reddit.com", "/") != null && r.Sites.Match("example.com", "/") != null
                && r.Sites.Match("x.com", "/") == null && r.Apps.Contains("steam"));
            Check("and says so", r != null && Program.Again(r) == "It opens again when you leave Study mode.");
            Check("the same rules while nothing changes", r != null && StandingNow() == r);
            Guard.Cfg = new Settings();
            Check("Off blocks nothing", StandingNow() == null);
            Blocker.Current = null;
        }

        // ---- blocking in every browser: the setup script and the little server

        static Blocker.Rules NetRules(params string[] sites)
        {
            var r = new Blocker.Rules();
            r.Sites.AddAll(sites);
            r.UntilUtc = DateTime.UtcNow.AddMinutes(30);
            return r;
        }

        static void NetLogic(string folder)
        {
            Check("fingerprints don't change", NetBlock.Print("example.com") == NetBlock.Print("example.com") && NetBlock.Print("example.com").Length == 6
                && NetBlock.Print("example.com") != NetBlock.Print("example.org"));
            var n = NetBlock.Build(NetRules("example.com", "!keep.example.com", "youtube.com", "!youtube.com/kids", "reddit.com/r/all", "www.ads.test"));
            Check("whole sites go in the script", n.Blocks("example.com") && n.Blocks("www.example.com") && n.Blocks("a.b.example.com") && n.Blocks("ads.test"));
            Check("a ! site stays open in it", !n.Blocks("keep.example.com") && !n.Blocks("x.keep.example.com"));
            Check("pages, and sites with a page kept open, are left to the address bar", !n.Blocks("reddit.com") && !n.Blocks("youtube.com"));
            Check("other sites aren't in it", !n.Blocks("example.org") && !n.Blocks("notexample.com") && !n.Blocks("com"));
            Check("the script is plain JavaScript with FindProxyForURL", n.Pac.Contains("function FindProxyForURL(url, host)") && n.Pac.IndexOf("=>") < 0 && n.Pac.IndexOf("let ") < 0);
            var big = new Blocker.Rules();
            for (int i = 0; i < 150000; i++) big.Sites.Add("site" + i + ".example");
            var sw = Stopwatch.StartNew();
            var bn = NetBlock.Build(big);
            Check("150,000 sites: a script under 1 MB, made in under 1.5 s (" + bn.Pac.Length / 1024 + " KB, " + sw.ElapsedMilliseconds + " ms)",
                bn.Pac.Length < NetBlock.MaxScript && sw.ElapsedMilliseconds < 1500 && bn.Count == 150000 && bn.Blocks("site149999.example"));
            for (int i = 150000; i < 200000; i++) big.Sites.Add("site" + i + ".example");
            bn = NetBlock.Build(big);
            Check("200,000 sites: the ones that fit, still under 1 MB (" + bn.Count + ")", bn.Pac.Length < NetBlock.MaxScript && bn.Count > 150000 && bn.Count < 200000);
            File.WriteAllText(Path.Combine(folder, "big.pac"), NetBlock.Build(NetRules("example.com")).Pac);
            File.WriteAllText(Path.Combine(folder, "test.pac"), n.Pac);
            Check("empty rules make no script", NetBlock.Build(null).Hosts.Count == 0 && NetBlock.Build(NetRules("reddit.com/r/all")).Hosts.Count == 0);
        }

        static string Http(string request)
        {
            using (var c = new System.Net.Sockets.TcpClient("127.0.0.1", NetBlock.Port))
            {
                c.ReceiveTimeout = 10000;
                var s = c.GetStream();
                byte[] b = Encoding.ASCII.GetBytes(request);
                s.Write(b, 0, b.Length);
                var ms = new MemoryStream();
                var buf = new byte[4096];
                try
                {
                    int got;
                    while ((got = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, got);
                        if (request.StartsWith("CONNECT") && ms.Length > 0) break;    // a tunnel stays open: the answer is enough
                    }
                }
                catch (IOException) { }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        static string Status(string response) { int e = response.IndexOf('\r'); return e < 0 ? response : response.Substring(0, e); }

        // Windows' proxy settings, the script as Windows' own engines run it, and quick switching.
        static void NetSystem(string folder)
        {
            int flags0; string url0;
            Check("reads Windows' proxy settings", NetBlock.TestRead(out flags0, out url0));
            report.AppendLine("      proxy settings before: flags " + flags0 + ", script " + (string.IsNullOrEmpty(url0) ? "(none)" : url0));
            var r = NetRules("example.com", "!keep.example.com");
            Blocker.Current = r;
            NetBlock.Update(r);
            int flags; string url;
            NetBlock.TestRead(out flags, out url);
            report.AppendLine("      while blocking: flags " + flags + ", script " + url);
            Check("our script is Windows' setup script while sites are blocked", url != null && url == NetBlock.TestUrl && (flags & 4) != 0 && (flags & 8) == 0);

            // The script, from the server, only at its secret address.
            string path = NetBlock.TestUrl.Substring(NetBlock.TestUrl.IndexOf('/', 8));
            string got = Http("GET " + path + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
            Check("serves the script (" + Status(got) + ")", got.StartsWith("HTTP/1.1 200") && got.Contains("x-ns-proxy-autoconfig"));
            Check("but not at any other address", Status(Http("GET /focusguard-0.pac HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n")).Contains("404"));
            Check("refuses a blocked secure site", Status(Http("CONNECT www.example.com:443 HTTP/1.1\r\nHost: www.example.com:443\r\n\r\n")).Contains("403"));
            Check("refuses a blocked plain site with a short page", Http("GET http://example.com/ HTTP/1.1\r\nHost: example.com\r\n\r\n").Contains("can wait"));
            Check("connects a site that isn't blocked", Status(Http("CONNECT example.org:443 HTTP/1.1\r\nHost: example.org:443\r\n\r\n")).Contains("200"));

            // Windows' own proxy engine (WinHTTP, through .NET) reading the setup script.
            try
            {
                Thread.Sleep(500);
                var sys = WebRequest.GetSystemWebProxy();
                Uri pb = sys.GetProxy(new Uri("https://www.example.com/")), po = sys.GetProxy(new Uri("https://example.org/"));
                report.AppendLine("      Windows sends example.com to " + pb + " and example.org to " + po);
                Check("Windows' proxy engine sends a blocked site to Focus Guard", pb.Host == "127.0.0.1" && pb.Port == NetBlock.Port);
                Check("and other sites straight to the internet", po.Host == "example.org");
            }
            catch (Exception ex) { Check("Windows' proxy engine (" + ex.Message + ")", false); }

            // The oldest JavaScript engine there is (Windows Script Host's JScript, as old proxy engines use).
            try
            {
                string harness = Path.Combine(folder, "pac-test.js");
                File.WriteAllText(harness, "var t = new ActiveXObject('Scripting.FileSystemObject').OpenTextFile(WScript.Arguments(0), 1).ReadAll();\n"
                    + "eval(t);\nvar h = WScript.Arguments(1).split(',');\nvar out = [];\n"
                    + "for (var i = 0; i < h.length; i++) out.push(h[i] + '=' + FindProxyForURL('https://' + h[i] + '/', h[i]));\nWScript.Echo(out.join(';'));\n");
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cscript.exe"),
                    "//nologo //E:jscript \"" + harness + "\" \"" + Path.Combine(folder, "test.pac") + "\" example.com,www.example.com,keep.example.com,ads.test,example.org,reddit.com,10.0.0.1,intranet");
                psi.UseShellExecute = false; psi.RedirectStandardOutput = true; psi.CreateNoWindow = true;
                string o;
                using (var pr = Process.Start(psi)) { o = pr.StandardOutput.ReadToEnd().Trim(); pr.WaitForExit(15000); }
                report.AppendLine("      JScript: " + o);
                string pfx = "PROXY 127.0.0.1:";
                Check("JScript runs the script the same way", o.Contains("example.com=" + pfx) && o.Contains("www.example.com=" + pfx) && o.Contains("ads.test=" + pfx)
                    && o.Contains("keep.example.com=DIRECT") && o.Contains("example.org=DIRECT") && o.Contains("reddit.com=DIRECT")
                    && o.Contains("10.0.0.1=DIRECT") && o.Contains("intranet=DIRECT"));
            }
            catch (Exception ex) { Check("JScript (" + ex.Message + ")", false); }

            // Switching modes as fast as you can click: the settings always end up matching the last switch.
            var r2 = NetRules("example.net");
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 30; i++)
            {
                var pick = i % 3 == 0 ? null : i % 3 == 1 ? r : r2;
                Blocker.Current = pick;
                NetBlock.Update(pick);
            }
            NetBlock.TestRead(out flags, out url);
            Check("30 quick switches end on the last one (" + sw.ElapsedMilliseconds + " ms)", url == NetBlock.TestUrl && NetBlock.Current != null
                && NetBlock.Current.Blocks("example.net") && !NetBlock.Current.Blocks("example.com"));
            Check("the server follows at once", Status(Http("CONNECT example.net:443 HTTP/1.1\r\n\r\n")).Contains("403")
                && Status(Http("CONNECT example.com:443 HTTP/1.1\r\n\r\n")).Contains("200"));
            Blocker.Current = null;
            NetBlock.Update(null);
            NetBlock.TestRead(out flags, out url);
            report.AppendLine("      after: flags " + flags + ", script " + (string.IsNullOrEmpty(url) ? "(none)" : url));
            Check("Off puts Windows' proxy settings back as they were", flags == flags0 && (url ?? "") == (url0 ?? ""));

            // Something takes the script away while sites are blocked: it comes back.
            Blocker.Current = r;
            NetBlock.Update(r);
            NetBlock.Remove();
            Thread.Sleep(3100);
            NetBlock.Update(r);
            NetBlock.TestRead(out flags, out url);
            Check("puts the script back if it's taken away", url == NetBlock.TestUrl);
            Blocker.Current = null;
            NetBlock.Update(null);
        }

        // Windows soon hands a closed process's id to a new one (in CI a Firefox window once got the id of a Chrome
        // closed seconds before, and was taken for Chrome). A name remembered for an id that changed hands isn't used.
        static void ProcNames()
        {
            uint me = (uint)Process.GetCurrentProcess().Id;
            string real = Process.GetCurrentProcess().ProcessName;
            Check("knows its own process's name", Program.ProcName(me) == real);
            lock (Program.names) Program.names[me] = new KeyValuePair<long, string>(Native.Started(me) - 1, "chrome");
            Check("a name remembered for an id from an older process isn't used", Program.ProcName(me) == real);
            Check("and the right one is remembered instead", Program.names[me].Value == real && Program.names[me].Key == Native.Started(me));
            Check("a process that's gone has no name", Program.ProcName(0xFFFFFFF0) == "");
        }

        static string Title(IntPtr win)
        {
            var t = new StringBuilder(512);
            Native.GetWindowText(win, t, t.Capacity);
            return t.ToString();
        }

        // In a private window, with the address bar check left out: the site opens, is blocked once the mode
        // starts (just reloading the tab), and opens again once it ends.
        static void NetBrowser(string name, string exe, string proc, string folder)
        {
            name += (proc == "msedge" ? " InPrivate" : proc == "chrome" ? " incognito" : " private window");
            string profile = Path.Combine(Path.GetTempPath(), "fg-net-" + proc + "-" + Environment.TickCount);
            Process p = null;
            DateTime since = DateTime.Now.AddSeconds(-1);
            try
            {
                p = Launch(exe, proc, profile, true, "https://example.com/");
                IntPtr win = IntPtr.Zero;
                var sw = Stopwatch.StartNew();
                bool asked = false;
                while (sw.ElapsedMilliseconds < 45000)
                {
                    Thread.Sleep(500);
                    win = FindWindow(proc);
                    if (win == IntPtr.Zero && !asked && sw.ElapsedMilliseconds > 15000) { asked = true; p = Relaunch(exe, proc, profile, true, since, p); }
                    if (win != IntPtr.Zero && Title(win).Contains("Example Domain")) break;
                }
                report.AppendLine("      " + name + " shows: " + (win == IntPtr.Zero ? "(no window)" : Title(win)));
                Check(name + ": opens the site before blocking", win != IntPtr.Zero && Title(win).Contains("Example Domain"));
                if (win == IntPtr.Zero || !Title(win).Contains("Example Domain")) { Clues(proc, profile); return; }

                var r = NetRules("example.com");
                Blocker.Current = r;           // the address bar check doesn't run here: no ticks
                NetBlock.Update(r);
                int before = NetBlock.Refusals, presses = ReloadPresses;
                string popup = PopupInFront();
                if (popup != null) report.AppendLine("      a Windows pop-up is in front: " + popup);
                bool blocked = Reload(win, false, 20000, delegate { return NetBlock.Refusals > before; });
                if (ReloadPresses == presses) report.AppendLine("      no Reload button found: reloaded with F5");
                Thread.Sleep(1500);
                Shot(win, Path.Combine(folder, "net-" + proc + ".png"));
                report.AppendLine("      after reloading while blocked: " + Title(win) + " (" + (NetBlock.Refusals - before) + " refused)");
                Check(name + ": blocked by the every-browser check", blocked && NetBlock.Refusals > before);

                Blocker.Current = null;
                NetBlock.Update(null);
                bool open = Reload(win, true, 15000);
                report.AppendLine("      after the mode is switched off: " + Title(win));
                Check(name + ": opens again once it's no longer blocked", open);
            }
            catch (Exception ex) { Check(name + ": no errors (" + ex.Message + ")", false); }
            finally { Blocker.Current = null; NetBlock.Update(null); Close(proc, since, p, profile); }
        }

        // Reloads the tab (F5) until the page has loaded (or hasn't, when 'loaded' is false), or the time is up.
        // 'also' is a second thing that has to hold (the proxy having refused the request): a browser can show an error
        // page for other reasons while its proxy setup is still loading, and that isn't the block being checked.
        static bool Reload(IntPtr win, bool loaded, int ms, Func<bool> also = null)
        {
            var sw = Stopwatch.StartNew();
            int last = -10000;
            while (sw.ElapsedMilliseconds < ms)
            {
                if (sw.ElapsedMilliseconds - last > 4000)
                {
                    last = (int)sw.ElapsedMilliseconds;
                    // The browser's own Reload button, through the accessibility interface: it needs no keyboard focus,
                    // so it can't go to whatever else is in front (F5 once went to a Windows notification, and the tab
                    // was never reloaded). F5 only when there's no such button.
                    if (!PressReload(win))
                    {
                        Native.SetForegroundWindow(win);
                        FocusPage(win);
                        Native.Keys(0x74);   // F5
                    }
                }
                Thread.Sleep(700);
                bool shows = Title(win).Contains("Example Domain");
                if (shows == loaded && sw.ElapsedMilliseconds - last > 2500 && (also == null || also())) return true;
            }
            return false;
        }

        public static int ReloadPresses;     // reloads done with the Reload button (the rest with F5)
        static bool PressReload(IntPtr win)
        {
            try
            {
                var buttons = AutomationElement.FromHandle(win).FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                foreach (AutomationElement b in buttons)
                {
                    string n = b.Current.Name ?? "";
                    if (!n.Equals("Reload", StringComparison.OrdinalIgnoreCase) && !n.Equals("Refresh", StringComparison.OrdinalIgnoreCase)
                        && !n.StartsWith("Reload current page", StringComparison.OrdinalIgnoreCase)) continue;
                    object o;
                    if (!b.TryGetCurrentPattern(InvokePattern.Pattern, out o)) continue;
                    ((InvokePattern)o).Invoke();
                    ReloadPresses++;
                    return true;
                }
            }
            catch { }
            return false;
        }

        // A Windows pop-up in front (a notification, Start, a prompt): it keeps the keyboard and Windows won't let
        // another window come in front of it, so a test that needs the front says so in its report.
        static string PopupInFront()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return null;
            uint pid;
            Native.GetWindowThreadProcessId(fg, out pid);
            string proc = Program.ProcName(pid);
            if (!Blocker.WindowsPopups.Contains(proc)) return null;
            return Guard.ClassOf(fg) + " '" + Title(fg) + "' of " + proc;
        }

        static Blocker.Rules StandingNow() { Blocker.Current = Program.TestStanding(); return Blocker.Current; }

        static void Pictures(string folder)
        {
            var f = new NoticeForm();
            using (var b = f.Picture("Time for a break", "5 minutes. Round 2 starts at 3:50 PM. Everything is unblocked until then.", false)) b.Save(Path.Combine(folder, "notice.png"));
            using (var b = f.Picture("Discord is blocked", "It can open again at 4:30 PM. Back to what you were doing.", true)) b.Save(Path.Combine(folder, "notice-dark.png"));
            Program.WritePage();
            Check("drew the notice and wrote the block page", File.Exists(Path.Combine(folder, "notice.png")) && File.Exists(Path.Combine(folder, "blocked.html")));
        }

        // Opens example.com in the browser with a fresh profile, blocks it, and checks the block page took its place.
        // Waits for the browser's address to show 'want', running the blocker each time when 'tick' is set.
        const int SiteMs = 45000;   // the longest a site on the internet may take to open again
        static string WaitFor(IntPtr win, string want, int ms, bool tick)
        {
            string address = null;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                Native.SetForegroundWindow(win);
                if (tick) Blocker.TestTick();
                Thread.Sleep(400);
                address = Blocker.Address(win);
                if (address != null && address.Contains(want) && (want == "blocked.html" || !address.Contains("blocked.html"))) break;
            }
            return address;
        }

        // Starts a browser with a fresh profile, in a private window if asked.
        static Process Launch(string exe, string proc, string profile, bool priv, string url)
        {
            if (proc == "firefox")
            {
                Directory.CreateDirectory(profile);
                File.WriteAllText(Path.Combine(profile, "user.js"), string.Join("\n", new[] {
                    "user_pref(\"browser.shell.checkDefaultBrowser\", false);",
                    "user_pref(\"browser.aboutwelcome.enabled\", false);",
                    "user_pref(\"datareporting.policy.dataSubmissionEnabled\", false);",
                    "user_pref(\"datareporting.policy.dataSubmissionPolicyBypassNotification\", true);",
                    "user_pref(\"toolkit.telemetry.reportingpolicy.firstRun\", false);",
                    "user_pref(\"browser.startup.homepage_override.mstone\", \"ignore\");",
                    "user_pref(\"trailhead.firstrun.didSeeAboutWelcome\", true);",
                    "user_pref(\"browser.tabs.warnOnClose\", false);",
                    "user_pref(\"browser.warnOnQuit\", false);",
                    "user_pref(\"app.update.enabled\", false);",
                    // Firefox's own first-run and messaging prompts, as Mozilla's test profiles turn them off. One of them asks
                    // Windows to pin Firefox to the taskbar: a notification that stays in front until it's answered, so the
                    // keys and windows of every test after it went to the notification instead (CI, 2026-12-17/18).
                    "user_pref(\"browser.preonboarding.enabled\", false);",
                    // The pin request itself: the onboarding message PIN_FIREFOX_TASKBAR_WIN_OS_PROMPT, sent on the first
                    // start of a profile (Firefox's OnboardingMessageProvider). The other prefs here didn't stop it.
                    "user_pref(\"browser.newtabpage.activity-stream.asrouter.providers.onboarding\", \"{\\\"id\\\":\\\"onboarding\\\",\\\"type\\\":\\\"local\\\",\\\"localProvider\\\":\\\"OnboardingMessageProvider\\\",\\\"enabled\\\":false,\\\"exclude\\\":[]}\");",
                    "user_pref(\"browser.promo.pin.enabled\", false);",
                    "user_pref(\"browser.shell.skipDefaultBrowserCheckOnFirstRun\", true);",
                    "user_pref(\"browser.startup.upgradeDialog.enabled\", false);",
                    "user_pref(\"browser.newtabpage.activity-stream.asrouter.providers.cfr\", \"null\");",
                    "user_pref(\"browser.newtabpage.activity-stream.asrouter.providers.message-groups\", \"null\");",
                    "user_pref(\"browser.newtabpage.activity-stream.asrouter.providers.messaging-experiments\", \"null\");",
                    "user_pref(\"browser.newtabpage.activity-stream.asrouter.userprefs.cfr.addons\", false);",
                    "user_pref(\"browser.newtabpage.activity-stream.asrouter.userprefs.cfr.features\", false);",
                    "user_pref(\"nimbus.rollouts.enabled\", false);",
                    "user_pref(\"app.shield.optoutstudies.enabled\", false);",
                    "user_pref(\"browser.translations.automaticallyPopup\", false);" }) + "\n");
                return Process.Start(exe, "-profile \"" + profile + "\" -no-remote -new-instance " + (priv ? "-private-window " : "") + url);
            }
            // No offer to translate (example.com now has text in several languages, and Edge offered to translate it
            // from Russian in a bubble over the page).
            try
            {
                Directory.CreateDirectory(Path.Combine(profile, "Default"));
                File.WriteAllText(Path.Combine(profile, "Default", "Preferences"), "{\"translate\":{\"enabled\":false}}");
            }
            catch { }
            return Process.Start(exe, "--user-data-dir=\"" + profile + "\" --disable-features=Translate --no-first-run --no-default-browser-check --disable-sync --enable-logging --v=1 "
                + (priv ? (proc == "msedge" ? "--inprivate " : "--incognito ") : "") + "--new-window " + url);
        }

        // A browser that has shown no window after 15 s (a slow start on a busy runner) is closed and started afresh once.
        static Process Relaunch(string exe, string proc, string profile, bool priv, DateTime since, Process old)
        {
            foreach (var q in Process.GetProcessesByName(proc)) { try { if (q.StartTime >= since) q.Kill(); } catch { } q.Dispose(); }
            if (old != null) old.Dispose();
            Thread.Sleep(1500);
            try { Directory.Delete(profile, true); } catch { }
            report.AppendLine("      " + proc + " showed no window after 15 s: started it again");
            return Launch(exe, proc, profile, priv, "https://example.com/");
        }

        static void Browser(string name, string exe, string proc, string folder, bool priv)
        {
            int minimizedBefore = Blocker.Minimized, retriedBefore = Blocker.Retried;
            if (priv) name += (proc == "msedge" ? " InPrivate" : proc == "chrome" ? " incognito" : " private window");
            string profile = Path.Combine(Path.GetTempPath(), "fg-test-" + proc + "-" + Environment.TickCount);
            Process p = null;
            DateTime since = DateTime.Now.AddSeconds(-1);
            try
            {
                p = Launch(exe, proc, profile, priv, "https://example.com/");
                IntPtr win = IntPtr.Zero;
                string address = null;
                var sw = Stopwatch.StartNew();
                bool asked = false;
                while (sw.ElapsedMilliseconds < 45000)
                {
                    Thread.Sleep(500);
                    win = FindWindow(proc);
                    if (win == IntPtr.Zero && !asked && sw.ElapsedMilliseconds > 15000) { asked = true; p = Relaunch(exe, proc, profile, priv, since, p); }
                    if (win == IntPtr.Zero) continue;
                    Native.SetForegroundWindow(win);
                    address = Blocker.Address(win);
                    if (address != null && address.Contains("example.com")) break;
                }
                report.AppendLine("      " + name + " shows: " + (address ?? "(no address bar found)"));
                Check(name + ": found the address bar", address != null && address.Contains("example.com"));
                if (address == null || !address.Contains("example.com")) { if (win != IntPtr.Zero) Dump(win); Clues(proc, profile); return; }
                FocusPage(win);

                var r = new Blocker.Rules();
                r.Sites.Add("example.com");
                r.UntilUtc = DateTime.UtcNow.AddMinutes(18);
                Blocker.Current = r;
                sw.Restart();
                var seen = new List<string>();
                while (sw.ElapsedMilliseconds < 10000)
                {
                    Native.SetForegroundWindow(win);
                    Blocker.TestTick();
                    Thread.Sleep(400);
                    address = Blocker.Address(win);
                    seen.Add(sw.ElapsedMilliseconds + " ms: " + (address == null ? "-" : address.Contains("blocked.html") ? "block page" : address));
                    if (address != null && address.Contains("blocked.html")) break;
                }
                report.AppendLine("      on the way: " + string.Join(" | ", seen.ToArray()));
                // Focus Guard keeps checking while the mode is on, as it would on a PC (and sees the block page opened).
                for (int i = 0; i < 3; i++) { Native.SetForegroundWindow(win); Blocker.TestTick(); Thread.Sleep(350); }
                Blocker.Current = null;
                report.AppendLine("      then: " + (address ?? "(no address)"));
                Check(name + ": swapped the blocked site for the block page", address != null && address.Contains("blocked.html"));
                Thread.Sleep(1200);
                Shot(win, Path.Combine(folder, "blocked-" + proc + (priv ? "-private" : "") + ".png"));
                Check(name + ": the block page keeps the address to go back to", address != null && address.Contains("url=") && address.Contains("example.com"));

                // Switching to Off: the open block page reads blocked-state.js and goes back to the site by itself.
                // The page leaves within 2 seconds, but the site is on the internet: example.com has taken over 10 s to
                // answer a test PC. The limit is there to catch a page that never leaves.
                Program.WriteState(null);
                sw.Restart();
                address = WaitFor(win, "example.com", SiteMs, false);
                if (sw.ElapsedMilliseconds > 5000)
                {
                    report.AppendLine("      the site took " + sw.ElapsedMilliseconds + " ms to come back; title '" + Title(win) + "'");
                    PageClues(profile);
                }
                report.AppendLine("      after the mode is switched off: " + (address ?? "(no address)"));
                Check(name + ": the block page went back to the site once it was no longer blocked", address != null && !address.Contains("blocked.html") && address.Contains("example.com"));

                // Blocked again, then unblocked with the page not told (as in a browser that won't let a page read
                // files): Focus Guard puts the address back itself while you look at it.
                Blocker.Current = r;
                address = WaitFor(win, "blocked.html", 10000, true);
                Check(name + ": blocked again", address != null && address.Contains("blocked.html"));
                Program.WriteState(r);
                Blocker.Current = null;
                Thread.Sleep(2600);
                address = WaitFor(win, "example.com", SiteMs, true);
                report.AppendLine("      after Focus Guard put it back: " + (address ?? "(no address)"));
                Check(name + ": Focus Guard sent the block page back to the site", address != null && !address.Contains("blocked.html") && address.Contains("example.com"));
                Program.WriteState(null);
                Check(name + ": the block page opened without sending the window to the taskbar", Blocker.Minimized == minimizedBefore);
                Check(name + ": and on the first try", Blocker.Retried == retriedBefore);
            }
            catch (Exception ex) { Check(name + ": no errors (" + ex.Message + ")", false); }
            finally { Close(proc, since, p, profile); }
        }

        // The site is open in a browser window that isn't the one in use (another app is in front), as when a video
        // plays in a window behind and you pick a mode in the tray. It must be swapped at once, without clicking
        // into the window, and the app you were in gets the focus back. Then off and straight back on, twice.
        static void Behind(string name, string exe, string proc, string folder)
        {
            int minimizedBefore = Blocker.Minimized, frontedBefore = Blocker.Fronted;
            string profile = Path.Combine(Path.GetTempPath(), "fg-behind-" + proc + "-" + Environment.TickCount);
            Process p = null;
            WF.Form helper = null;
            IntPtr pad = IntPtr.Zero;
            DateTime since = DateTime.Now.AddSeconds(-1);
            name += " behind another app";
            try
            {
                p = Launch(exe, proc, profile, false, "https://example.com/");
                IntPtr win = IntPtr.Zero;
                string address = null;
                var sw = Stopwatch.StartNew();
                bool asked = false;
                while (sw.ElapsedMilliseconds < 45000)
                {
                    Thread.Sleep(500);
                    win = FindWindow(proc);
                    if (win == IntPtr.Zero && !asked && sw.ElapsedMilliseconds > 15000) { asked = true; p = Relaunch(exe, proc, profile, false, since, p); }
                    if (win == IntPtr.Zero) continue;
                    Native.SetForegroundWindow(win);
                    address = Blocker.Address(win);
                    if (address != null && address.Contains("example.com")) break;
                }
                Check(name + ": opens the site", address != null && address.Contains("example.com"));
                if (address == null || !address.Contains("example.com")) { Clues(proc, profile); return; }
                FocusPage(win);

                // Another app in front, not covering the browser fully (as on a real desktop).
                // The test's own window, not Notepad: on a runner Notepad can be a Store app that never opens a window.
                sw.Restart();
                pad = OpenHelper(out helper);
                long padAt = sw.ElapsedMilliseconds;
                bool padFront = pad != IntPtr.Zero && Guard.BringBack(pad);
                if (!padFront) report.AppendLine("      bringing the helper window forward: " + Guard.LastBring);
                Thread.Sleep(500);
                IntPtr front = Native.GetForegroundWindow();
                report.AppendLine("      in front before blocking: " + (front == pad && pad != IntPtr.Zero ? "the helper window" : front == win ? "the browser" : "something else")
                    + " (helper " + (pad == IntPtr.Zero ? "never showed" : "showed after " + padAt + " ms, brought forward " + padFront) + ")");
                string popupFront = PopupInFront();
                if (popupFront != null) report.AppendLine("      a Windows pop-up is in front: " + popupFront);
                Check(name + ": another app is in front to start with", front != win && front != IntPtr.Zero && popupFront == null);

                var r = new Blocker.Rules();
                r.Sites.Add("example.com");
                Blocker.Current = r;
                Blocker.OthersReadMs = 0;
                Blocker.FrontTrace = "(nothing)";
                sw.Restart();
                long took = -1;
                bool firstLook = false;
                for (int look = 0; sw.ElapsedMilliseconds - Blocker.OthersReadMs < 10000 && sw.ElapsedMilliseconds < 45000; look++)
                {
                    Blocker.TestTick();         // no clicking into the browser, no SetForegroundWindow here
                    if (look == 0) firstLook = Blocker.Fronted == frontedBefore + 1;
                    address = Blocker.Address(win);
                    string s1, b1;
                    if (Program.ReadBlockPage(address, out s1, out b1)) { took = sw.ElapsedMilliseconds; break; }
                    Thread.Sleep(300);
                }
                // "At once" means on Focus Guard's first look, without waiting for a click. How long it then takes is mostly
                // the browser's: on a busy two-core test PC Firefox can take seconds to tell its address just after another
                // app came in front of it (once 15), and Edge seconds to take a new one. So the time Firefox took to answer isn't
                // counted: the block page has to show within 10 s without it, and within 45 s in all. The report gives each
                // step's time.
                long read = Blocker.OthersReadMs;
                report.AppendLine("      " + name + ": block page after " + (took < 0 ? "(never)" : took + " ms") + " (the browser took " + read
                    + " ms to tell its address), now in front: "
                    + (Native.GetForegroundWindow() == front ? "the app from before" : Native.GetForegroundWindow() == win ? "the browser" : "something else"));
                report.AppendLine("      what Focus Guard did: " + Blocker.FrontTrace);
                Check(name + ": swapped at once without clicking into it", firstLook && took >= 0 && took - read < 10000 && took < 45000);
                Check(name + ": the app you were in has the focus again", Native.GetForegroundWindow() == front);
                Check(name + ": brought forward once", Blocker.Fronted == frontedBefore + 1);
                Shot(win, Path.Combine(folder, "behind-" + proc + ".png"));

                // Quick off and on again, twice: never stuck, never sent to the taskbar, blocked at the end.
                for (int round = 0; round < 2; round++)
                {
                    Program.WriteState(null);
                    Blocker.Current = null;
                    for (int i = 0; i < 2; i++) { Blocker.TestTick(); Thread.Sleep(250); }
                    var again = new Blocker.Rules();
                    again.Sites.Add("example.com");
                    Program.WriteState(again);
                    Blocker.Current = again;
                    for (int i = 0; i < 20; i++) { Blocker.TestTick(); Thread.Sleep(300); }
                }
                address = Blocker.Address(win);
                string s2, b2;
                report.AppendLine("      after quick off and on: " + (address ?? "(no address)") + "; minimized " + (Blocker.Minimized - minimizedBefore));
                Check(name + ": blocked after quick off and on", Program.ReadBlockPage(address, out s2, out b2));
                Check(name + ": never sent to the taskbar", Blocker.Minimized == minimizedBefore && !Native.IsIconic(win));

                // Off for good: the page goes back to the site by itself, even though the window is behind. Firefox can keep
                // telling the block page's address for a window that's behind long after the page has changed, so the window's
                // title counts too: it has to change from the block page's to the site's.
                string blockedTitle = Title(win);
                bool titleBack = false;
                Program.WriteState(null);
                Blocker.Current = null;
                sw.Restart();
                while (sw.ElapsedMilliseconds < SiteMs)
                {
                    Blocker.TestTick();
                    Thread.Sleep(400);
                    address = Blocker.Address(win);
                    if (address != null && address.Contains("example.com") && !address.Contains("blocked.html")) break;
                    titleBack = !blockedTitle.StartsWith("Example Domain") && Title(win).StartsWith("Example Domain");
                    if (titleBack) break;
                }
                bool backOn = titleBack || address != null && address.Contains("example.com") && !address.Contains("blocked.html");
                if (titleBack) report.AppendLine("      the page is back; the browser still tells its old address");
                if (!backOn)
                {
                    string state = "(none)";
                    try { state = File.ReadAllText(Path.Combine(folder, "blocked-state.js")).Trim(); } catch (Exception ex) { state = ex.GetType().Name; }
                    report.AppendLine("      still showing: " + (address ?? "(no address)") + "; title '" + Title(win) + "', on the block page '" + blockedTitle + "'; blocked-state.js: " + state
                        + "; in front: " + (Native.GetForegroundWindow() == win ? "the browser" : "another window"));
                    PageClues(profile);
                }
                Check(name + ": back on the site once the mode is off", backOn);
            }
            catch (Exception ex) { Check(name + ": no errors (" + ex.Message + ")", false); }
            finally
            {
                Blocker.Current = null;
                Program.WriteState(null);
                if (pad != IntPtr.Zero) Native.PostMessage(pad, 0x0010, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE, without waiting
                Close(proc, since, p, profile);
            }
        }

        // When a browser never showed its window: what its processes were doing, and the end of its own log
        // (chrome_debug.log in the profile, from --enable-logging), so the cause can be read in the report.
        static void Clues(string proc, string profile)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(proc))
                {
                    try
                    {
                        int waiting = 0, other = 0;
                        foreach (ProcessThread th in p.Threads) { if (th.ThreadState == System.Diagnostics.ThreadState.Wait) waiting++; else other++; }
                        report.AppendLine("        pid " + p.Id + " started " + p.StartTime.ToString("HH:mm:ss.fff") + ", cpu " + Math.Round(p.TotalProcessorTime.TotalMilliseconds)
                            + " ms, threads " + other + " running/" + waiting + " waiting, main window '" + p.MainWindowTitle + "', responding " + p.Responding);
                    }
                    catch (Exception ex) { report.AppendLine("        pid " + p.Id + ": " + ex.Message); }
                    p.Dispose();
                }
                string log = Path.Combine(profile, "chrome_debug.log");
                if (!File.Exists(log)) { report.AppendLine("        no chrome_debug.log"); return; }
                string[] lines;
                using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var rd = new StreamReader(fs)) lines = rd.ReadToEnd().Split('\n');
                report.AppendLine("        chrome_debug.log, " + lines.Length + " lines; the last ones:");
                for (int i = Math.Max(0, lines.Length - 40); i < lines.Length; i++) if (lines[i].Trim().Length > 0) report.AppendLine("          " + lines[i].TrimEnd());
            }
            catch (Exception ex) { report.AppendLine("        (couldn't look: " + ex.Message + ")"); }
        }

        // The block page's own notes (console lines) and navigation errors from the browser's log, for a page that
        // didn't go back by itself.
        static void PageClues(string profile)
        {
            try
            {
                string log = Path.Combine(profile, "chrome_debug.log");
                if (!File.Exists(log)) return;
                string[] lines;
                using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var rd = new StreamReader(fs)) lines = rd.ReadToEnd().Split('\n');
                var hits = new List<string>();
                foreach (string l in lines)
                    if (l.Contains("CONSOLE") || l.Contains("Focus Guard") || l.Contains("net::ERR_") || l.Contains("NotifyBeforeURLRequest: https://example.com") || l.Contains("blocked-state")) hits.Add(l.TrimEnd());
                report.AppendLine("        from the browser's log (" + hits.Count + " lines; the last ones):");
                for (int i = Math.Max(0, hits.Count - 20); i < hits.Count; i++) report.AppendLine("          " + (hits[i].Length > 300 ? hits[i].Substring(0, 300) : hits[i]));
            }
            catch (Exception ex) { report.AppendLine("        (couldn't read the browser's log: " + ex.Message + ")"); }
        }

        // A plain window of this process on a thread of its own, placed so it covers only part of the screen. Waits until
        // Windows has really shown it (up to 10 s) and returns its handle, or zero.
        static IntPtr OpenHelper(out WF.Form form)
        {
            WF.Form f = null;
            IntPtr handle = IntPtr.Zero;
            var shown = new ManualResetEvent(false);
            var t = new Thread(delegate()
            {
                f = new WF.Form();
                f.Text = "Focus Guard test window";
                f.StartPosition = WF.FormStartPosition.Manual;
                f.Location = new System.Drawing.Point(40, 40);
                f.Size = new System.Drawing.Size(500, 360);
                f.ShowInTaskbar = true;
                f.Shown += delegate { handle = f.Handle; shown.Set(); };
                WF.Application.Run(f);
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
            form = null;
            if (!shown.WaitOne(10000)) return IntPtr.Zero;
            form = f;
            // No calls across to the form's thread from here: Focus Guard attaches input queues when it brings a window
            // forward, and waiting on that thread could then stall for good.
            return Native.IsWindowVisible(handle) ? handle : IntPtr.Zero;
        }

        static IntPtr FindAny(string proc)
        {
            IntPtr found = IntPtr.Zero;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero || Native.GetWindowTextLength(h) == 0) return true;
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (!Program.ProcName(pid).Equals(proc, StringComparison.OrdinalIgnoreCase)) return true;
                found = h;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        static void Close(string proc, DateTime since, Process p, string profile)
        {
            foreach (var q in Process.GetProcessesByName(proc)) { try { if (q.StartTime >= since) q.Kill(); } catch { } q.Dispose(); }
            if (p != null) p.Dispose();
            Thread.Sleep(1200);
            try { Directory.Delete(profile, true); } catch { }
        }

        // What the browser shows Windows' accessibility interface, to see why no address bar was found.
        static void Dump(IntPtr win)
        {
            try
            {
                var walker = TreeWalker.ControlViewWalker;
                var queue = new Queue<KeyValuePair<AutomationElement, int>>();
                queue.Enqueue(new KeyValuePair<AutomationElement, int>(AutomationElement.FromHandle(win), 0));
                int seen = 0;
                while (queue.Count > 0 && seen < 120)
                {
                    var kv = queue.Dequeue();
                    seen++;
                    string type = "?", name = "";
                    object o;
                    bool value = false;
                    try { type = kv.Key.Current.ControlType.ProgrammaticName; name = kv.Key.Current.Name ?? ""; value = kv.Key.TryGetCurrentPattern(ValuePattern.Pattern, out o); } catch { }
                    report.AppendLine("        " + new string(' ', kv.Value * 2) + type + " '" + (name.Length > 60 ? name.Substring(0, 60) : name) + "'" + (value ? " [value]" : ""));
                    if (type == "ControlType.Document" || kv.Value > 7) continue;
                    try { for (var c = walker.GetFirstChild(kv.Key); c != null; c = walker.GetNextSibling(c)) queue.Enqueue(new KeyValuePair<AutomationElement, int>(c, kv.Value + 1)); } catch { }
                }
            }
            catch (Exception ex) { report.AppendLine("        (couldn't look: " + ex.Message + ")"); }
        }

        static IntPtr FindWindow(string proc)
        {
            IntPtr found = IntPtr.Zero;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero) return true;
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (!Program.ProcName(pid).Equals(proc, StringComparison.OrdinalIgnoreCase)) return true;
                var cls = new StringBuilder(64);
                Native.GetClassName(h, cls, cls.Capacity);
                if (cls.ToString() != "Chrome_WidgetWin_1" && cls.ToString() != "MozillaWindowClass") return true;
                var t = new StringBuilder(256);
                Native.GetWindowText(h, t, t.Capacity);
                if (t.Length == 0) return true;
                found = h;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        // Puts the keyboard in the page, so the address bar shows the address rather than waiting for typing.
        static void FocusPage(IntPtr win)
        {
            try
            {
                var doc = AutomationElement.FromHandle(win).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));
                if (doc != null) doc.SetFocus();
                Thread.Sleep(300);
            }
            catch { }
        }

        static void Shot(IntPtr win, string path)
        {
            try
            {
                Native.RECT rc;
                if (!Native.GetWindowRect(win, out rc)) return;
                int w = Math.Min(1600, rc.Right - rc.Left), h = Math.Min(1000, rc.Bottom - rc.Top);
                if (w <= 0 || h <= 0) return;
                using (var bmp = new SD.Bitmap(w, h))
                {
                    using (var g = SD.Graphics.FromImage(bmp)) g.CopyFromScreen(rc.Left, rc.Top, 0, 0, new SD.Size(w, h));
                    bmp.Save(path);
                }
            }
            catch { }
        }
    }

    static class Program
    {
        static string dir, logPath, settingsPath, recentPath, blocksPath, sessionPath, pagePath, modesPath;
        static DateTime settingsStamp = DateTime.MinValue, sessionStamp = DateTime.MinValue, modesStamp = DateTime.MinValue;
        static List<Mode> modes;
        static EventWaitHandle evExit;
        static Native.WinEventProc fgProc;
        static Native.TimerProc timerProc;

        static Session session;          // the focus session that's running, or null
        static Session locked;           // a locked one, as it was when it started: it stays this way until it ends
        static DateTime lastStartSeen = DateTime.MinValue;
        static int lastPhase = -1;
        static DateTime lastWall; static ulong lastTick;
        static int lastLockCheck = Environment.TickCount - 600000, lastExitNote = Environment.TickCount - 600000;
        const string LockKey = @"Software\OysterToolkit\FocusGuard";

        [STAThread]
        static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (first == "--exit")
            {
                try { EventWaitHandle h; if (EventWaitHandle.TryOpenExisting("Local\\FocusGuard_Exit", out h)) { h.Set(); h.Dispose(); } } catch { }
                return 0;
            }
            if (first == "--netoff")
            {
                // The uninstaller: puts Windows' proxy settings back as they were, if Focus Guard was ended without doing it.
                bool running = false;
                using (var m = new Mutex(false, "Local\\FocusGuard"))
                {
                    try { running = !m.WaitOne(0); } catch (AbandonedMutexException) { running = false; }
                }
                if (!running) NetBlock.Remove();
                return 0;
            }
            // Crisp notices on every screen, whatever its scaling (Windows 10 1703 and later; older ones: system scaling).
            try { if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) Native.SetProcessDPIAware(); } catch { try { Native.SetProcessDPIAware(); } catch { } }
            if (first == "--selftest") return SelfTest.Run(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "FocusGuardTest"));

            bool created;
            var mutex = new Mutex(true, "Local\\FocusGuard", out created);
            if (!created) return 0;

            UsePaths(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusGuard"));
            try
            {
                Reload();
                Log("Started.");
                NetBlock.Remove();      // left over if Focus Guard was ended without tidying up
                WritePage();
                LoadShown();
                BringBackLock();
                lastWall = DateTime.UtcNow; lastTick = Native.GetTickCount64();
                evExit = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\FocusGuard_Exit");

                var input = new Thread(Input.Run);
                input.IsBackground = true;
                input.Start();

                var blocker = new Thread(Blocker.Run);
                blocker.IsBackground = true;
                blocker.Start();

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
                    try
                    {
                        if (evExit.WaitOne(0))
                        {
                            if (locked != null && locked.LockedNow(DateTime.UtcNow))
                            {
                                if (unchecked(Environment.TickCount - lastExitNote) > 10000) Log("Asked to close, but a locked focus session is running: staying on.");
                                lastExitNote = Environment.TickCount;
                            }
                            else { Native.PostQuitMessage(0); return; }
                        }
                        Reload();
                        Tick();
                        SyncState();
                        NetBlock.Disabled = !Guard.Cfg.EveryBrowser && locked == null;
                        NetBlock.Update(Blocker.Current);
                    }
                    catch (Exception ex) { Log("Error: " + ex.Message); }
                };
                Native.SetTimer(IntPtr.Zero, IntPtr.Zero, 500, timerProc);

                Native.MSG msg;
                while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg); }
                Native.UnhookWinEvent(fgHook);
                Blocker.Current = null;
                NetBlock.Remove();
                WriteState(null);       // open block pages go back to their sites
                if (Input.ThreadId != 0) Native.PostThreadMessage(Input.ThreadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                Log("Stopped.");
            }
            catch (Exception ex) { Log("Error: " + ex); return 1; }
            finally { GC.KeepAlive(mutex); }
            return 0;
        }

        public static void UsePaths(string folder)
        {
            dir = folder;
            try { Directory.CreateDirectory(dir); } catch { }
            logPath = Path.Combine(dir, "log.txt");
            settingsPath = Path.Combine(dir, "settings.ini");
            recentPath = Path.Combine(dir, "recent.txt");
            blocksPath = Path.Combine(dir, "blocks.txt");
            sessionPath = Path.Combine(dir, "session.ini");
            pagePath = Path.Combine(dir, "blocked.html");
            modesPath = Path.Combine(dir, "modes.ini");
            modes = null;
            listCache.Clear();
            stampCache.Clear();
        }

        static void Reload()
        {
            DateTime stamp;
            try { stamp = File.Exists(settingsPath) ? File.GetLastWriteTimeUtc(settingsPath) : DateTime.MinValue; } catch { return; }
            if (stamp != settingsStamp)
            {
                settingsStamp = stamp;
                Guard.Cfg = Settings.Read(settingsPath);
                Log("Settings loaded: typing guard " + (Guard.Cfg.GuardTyping ? "on" : "off") + ", typing means the last "
                    + (Guard.Cfg.TypingMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " s, "
                    + Guard.Cfg.Allow.Count + " always allowed, " + Guard.Cfg.Never.Count + " never in front, "
                    + "focus mode " + Guard.Cfg.Mode + ".");
            }
            try { stamp = File.Exists(sessionPath) ? File.GetLastWriteTimeUtc(sessionPath) : DateTime.MinValue; } catch { return; }
            if (stamp == sessionStamp) return;
            var s = Session.Read(sessionPath);
            // Caught halfway through being written: read it again next time.
            if (s == null && stamp != DateTime.MinValue && session != null && locked == null) return;
            sessionStamp = stamp;
            DateTime now = DateTime.UtcNow;
            if (locked != null && locked.LockedNow(now))
            {
                if (s == null || s.Text() != locked.Text())
                {
                    // Locked means locked: put it back as it was.
                    locked.Write(sessionPath);
                    try { sessionStamp = File.GetLastWriteTimeUtc(sessionPath); } catch { }
                    Log("Something changed the locked focus session: put it back as it was.");
                    s = locked;
                }
            }
            else locked = null;
            session = s;
            if (s != null && s.LockedNow(now) && locked == null) { locked = s; SaveLockCopy(s); }
        }

        // A locked session is also kept in the registry, so deleting session.ini doesn't end it.
        static void SaveLockCopy(Session s)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(LockKey)) k.SetValue("LockedSession", s.Text()); } catch { }
        }

        static void DropLockCopy()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(LockKey, true)) if (k != null) k.DeleteValue("LockedSession", false); } catch { }
        }

        static void BringBackLock()
        {
            try
            {
                string text;
                using (var k = Registry.CurrentUser.OpenSubKey(LockKey)) text = k == null ? null : k.GetValue("LockedSession") as string;
                if (string.IsNullOrEmpty(text)) return;
                var s = Session.Parse(text.Replace("\r", "").Split('\n'));
                if (s == null || !s.LockedNow(DateTime.UtcNow)) { DropLockCopy(); return; }
                if (session != null && session.Text() == s.Text()) { locked = s; return; }
                s.Write(sessionPath);
                Log("Brought back the locked focus session.");
                sessionStamp = DateTime.MinValue;
                Reload();
            }
            catch { }
        }

        // Every half second: the session's clock, its periods, and what's blocked right now.
        static void Tick()
        {
            DateTime now = DateTime.UtcNow;
            ulong tick = Native.GetTickCount64();
            // If the PC's clock is changed, the session keeps its own time (the tick count runs on through sleep, too).
            double drift = (now - lastWall).TotalMilliseconds - (double)(tick - lastTick);
            lastWall = now; lastTick = tick;
            var s = session;
            if (s != null && Math.Abs(drift) > 60000 && !s.Over(now.AddMilliseconds(-drift)))
            {
                s.StartUtc = s.StartUtc.AddMilliseconds(drift);
                if (s.Paused) s.PausedAtUtc = s.PausedAtUtc.AddMilliseconds(drift);
                s.Write(sessionPath);
                try { sessionStamp = File.GetLastWriteTimeUtc(sessionPath); } catch { }
                if (locked != null) { locked = s; SaveLockCopy(s); }
                Log("The PC's clock changed: the focus session keeps its own time.");
            }

            if (s != null && s.Over(now))
            {
                if (lastPhase >= 0) { Notice.Show("Focus session done", "Nice work. " + AfterSession()); Chime(); }
                Log("The focus session ended.");
                try { File.Delete(sessionPath); } catch { }
                session = null; locked = null; lastPhase = -1;
                DropLockCopy();
                s = null;
            }
            if (s == null)
            {
                lastPhase = -1;
                lastStartSeen = DateTime.MinValue;
                Blocker.Current = StandingRules();
                return;
            }

            var ph = s.At(s.Elapsed(now));
            Blocker.Current = RulesFor(s, ph, now);
            if (s.StartUtc != lastStartSeen)
            {
                lastStartSeen = s.StartUtc;
                lastPhase = ph.Index;
                if ((now - s.StartUtc).TotalSeconds < 20) Started(s);
            }
            else if (ph.Index != lastPhase && !s.Paused)
            {
                lastPhase = ph.Index;
                PhaseNotice(s, ph, now);
            }

            if (s.LockedNow(now) && unchecked(Environment.TickCount - lastLockCheck) > 30000) { lastLockCheck = Environment.TickCount; KeepOn(); }
        }

        // ---- what's blocked: a focus mode's lists and apps

        static readonly Dictionary<string, BlockList> listCache = new Dictionary<string, BlockList>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> stampCache = new Dictionary<string, string>(StringComparer.Ordinal);
        static int stampAt = Environment.TickCount - 600000;
        static string standingShown = null;      // the mode the last "mode on" notice was for (null: none yet, since start)

        public static List<Mode> Modes()
        {
            DateTime stamp;
            try { stamp = File.Exists(modesPath) ? File.GetLastWriteTimeUtc(modesPath) : DateTime.MinValue; } catch { stamp = modesStamp; }
            if (modes == null || stamp != modesStamp) { modesStamp = stamp; modes = Mode.Read(modesPath); }
            return modes;
        }

        static Mode FindMode(string id)
        {
            foreach (var m in Modes()) if (m.Id == id) return m;
            return null;
        }

        // A list's files are looked at every few seconds, and read again only when one changed.
        static string StampFor(string id)
        {
            if (unchecked(Environment.TickCount - stampAt) > 3000) { stampAt = Environment.TickCount; stampCache.Clear(); }
            string st;
            if (!stampCache.TryGetValue(id, out st)) { st = BlockList.StampOf(dir, id); stampCache[id] = st; }
            return id == "mine" ? st + "|" + settingsStamp.Ticks : st;
        }

        public static BlockList GetList(string id, bool keep)
        {
            BlockList b;
            // A locked session keeps its lists as they were when it started, whatever happens to the files.
            if (keep && listCache.TryGetValue(id, out b) && b != null) return b;
            string st = StampFor(id);
            if (listCache.TryGetValue(id, out b) && b != null && b.Stamp == st) return b;
            b = BlockList.Load(dir, id);
            if (b == null && id == "mine")
            {
                // Sites blocked before there were lists (BlockSite= in settings.ini) until the tray app moves them into lists\mine.txt.
                b = new BlockList();
                b.Id = "mine"; b.Name = "My sites";
                b.Entries.AddRange(Guard.Cfg.Sites);
            }
            if (b != null) b.Stamp = st;
            listCache[id] = b;
            return b;
        }

        // Builds what a mode blocks; the same rules object is kept while nothing changed.
        static Blocker.Rules Build(string modeName, List<string> lists, ICollection<string> apps, DateTime until, bool keep)
        {
            var key = new StringBuilder(modeName);
            foreach (string id in lists) key.Append('|').Append(id).Append('=').Append(StampFor(id));
            key.Append("|apps=").Append(string.Join(",", new List<string>(apps).ToArray()).ToLowerInvariant());
            var old = Blocker.Current;
            if (old != null && old.Key == key.ToString() && (old.UntilUtc == until || (old.UntilUtc != DateTime.MaxValue && until != DateTime.MaxValue
                && Math.Abs((old.UntilUtc - until).TotalSeconds) < 2))) return old;
            var r = new Blocker.Rules();
            r.Key = key.ToString();
            r.ModeName = modeName;
            r.UntilUtc = until;
            foreach (string id in lists)
            {
                var b = GetList(id, keep);
                if (b == null) continue;
                r.Sites.AddAll(b.Entries);
                // App windows of sites go by a word in their title, so only short lists you'd expect that from count.
                if (b.Preset && id != "social" && id != "video") continue;
                foreach (string e in b.Entries)
                {
                    if (e.StartsWith("!") || e.IndexOf('/') >= 0 || e.Split('.').Length != 2) continue;
                    string w = SiteMatch.Word(e);
                    if (w.Length >= 4 && !r.Words.ContainsKey(w)) r.Words[w] = e;
                }
            }
            foreach (string a in apps) r.Apps.Add(a);
            if (r.Sites.Blocked == 0 && r.Apps.Count == 0) return null;
            if (old == null || old.Key != r.Key) Log((modeName.Length > 0 ? modeName : "Focus session") + ": blocking " + r.Sites.Blocked + " sites and " + r.Apps.Count + " apps.");
            return r;
        }

        public static Blocker.Rules TestStanding() { return StandingRules(); }

        // The mode you're in when no timed session runs: it blocks until you switch.
        static Blocker.Rules StandingRules()
        {
            string id = Guard.Cfg.Mode;
            Mode m = id == "off" ? null : FindMode(id);
            if (standingShown != null && standingShown != (m == null ? "off" : m.Id))
            {
                if (m == null) Notice.Show("Focus mode off", "Nothing is blocked.");
                else Notice.Show(m.Name + " mode", What(m.Lists.Count, m.Apps.Count) + " until you switch modes.");
            }
            standingShown = m == null ? "off" : m.Id;
            if (m == null) return null;
            return Build(m.Name, m.Lists, m.Apps, DateTime.MaxValue, false);
        }

        static Blocker.Rules RulesFor(Session s, Session.Phase ph, DateTime now)
        {
            if (s.Paused || (!ph.Work && !s.BlockBreaks)) return null;
            long left = s.BlockBreaks || !s.Pomodoro ? s.TotalMs - s.Elapsed(now) : ph.EndMs - s.Elapsed(now);
            DateTime until = now.AddMilliseconds(Math.Max(0, left));
            var lists = new List<string>();
            var apps = new List<string>();
            string name = "";
            Mode m = s.Mode.Length > 0 ? FindMode(s.Mode) : null;
            if (m != null) { name = m.Name; lists.AddRange(m.Lists); apps.AddRange(m.Apps); }
            else if (s.Mode.Length == 0) { lists.Add("mine"); apps.AddRange(Guard.Cfg.Apps); }   // a session from before there were modes
            bool keep = s.LockedNow(now);
            if (s.Locked)
            {
                foreach (string l in s.Lists) if (!lists.Contains(l)) lists.Add(l);
                foreach (string a in s.Apps) if (!apps.Exists(x => x.Equals(a, StringComparison.OrdinalIgnoreCase))) apps.Add(a);
                if (s.Sites.Count > 0 && !lists.Contains("mine")) lists.Add("mine");
            }
            standingShown = null;
            return Build(name, lists, apps, until, keep);
        }

        static string What(int lists, int apps)
        {
            var parts = new List<string>();
            if (lists > 0) parts.Add(Count(lists, "list"));
            if (apps > 0) parts.Add(Count(apps, "app"));
            return parts.Count == 0 ? "Nothing to block yet" : "Blocking " + string.Join(" and ", parts);
        }

        static string AfterSession()
        {
            Mode m = Guard.Cfg.Mode == "off" ? null : FindMode(Guard.Cfg.Mode);
            return m == null ? "Everything is unblocked." : "Back to " + m.Name + " mode.";
        }

        static void Started(Session s)
        {
            var r = Blocker.Current;
            var parts = new List<string>();
            if (r != null && r.Sites.Blocked > 0) parts.Add(Count(r.Sites.Blocked, "site"));
            if (r != null && r.Apps.Count > 0) parts.Add(Count(r.Apps.Count, "app"));
            string what = parts.Count == 0 ? "Nothing is on the block list yet." : "Blocking " + string.Join(" and ", parts) + ".";
            DateTime now = DateTime.UtcNow;
            string until = Local(s.Pomodoro ? s.StartUtc.AddMinutes(s.Work) : s.EndUtc(now));
            string title = s.Locked ? "Locked until " + Local(s.EndUtc(now)) : s.Pomodoro ? "Focus until " + until : "Focus session started";
            string body = s.Pomodoro ? what + " Break at " + until + "." : what + " Until " + Local(s.EndUtc(now)) + ".";
            Notice.Show(title, body);
            Log("A focus session started: " + (s.Pomodoro ? s.Rounds + " x " + s.Work + " min work, " + s.Break + " min breaks" : s.Minutes + " min")
                + (s.Locked ? ", locked." : "."));
        }

        static void PhaseNotice(Session s, Session.Phase ph, DateTime now)
        {
            long e = s.Elapsed(now);
            string next = Local(now.AddMilliseconds(ph.EndMs - e));
            if (ph.Work)
                Notice.Show("Back to focus", "Round " + ph.Round + " of " + s.Rounds + ". " + (ph.Round == s.Rounds ? "Done at " : "Break at ") + next + ".");
            else
                Notice.Show("Time for a break", (s.Break == 1 ? "1 minute" : s.Break + " minutes") + ". Round " + (ph.Round + 1) + " starts at " + next + "."
                    + (s.BlockBreaks ? " Blocking stays on." : " Everything is unblocked until then."));
            Log(ph.Work ? "Work period " + ph.Round + " started." : "Break started.");
            Chime();
        }

        static string Count(int n, string what) { return n == 1 ? "1 " + what : n + " " + what + "s"; }

        public static string Local(DateTime utc) { return utc.ToLocalTime().ToString("t", CultureInfo.CurrentCulture); }
        // When a blocked site or app can open again, as a sentence.
        public static string Again(Blocker.Rules r)
        {
            if (r == null) return "It can open again when this session ends.";
            if (r.UntilSwitch) return "It opens again when you leave " + r.ModeName + " mode.";
            return "It can open again at " + Local(r.UntilUtc) + ".";
        }

        static void Chime()
        {
            if (!Guard.Cfg.Sound || Notice.Quiet) return;
            try
            {
                string wav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Media\Windows Notify Calendar.wav");
                if (File.Exists(wav)) new System.Media.SoundPlayer(wav).Play();
                else System.Media.SystemSounds.Asterisk.Play();
            }
            catch { }
        }

        // While a locked session runs, Focus Guard stays set to start at sign-in, whatever else changed that.
        static void KeepOn()
        {
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                if (!exe.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) return;
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    string want = "\"" + exe + "\"";
                    if (!want.Equals(k.GetValue("FocusGuard") as string, StringComparison.OrdinalIgnoreCase)) { k.SetValue("FocusGuard", want); Log("A locked session is running: set to start at sign-in again."); }
                }
                string parked = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"OysterToolkit\turned-off\FocusGuard.run.txt");
                if (File.Exists(parked)) File.Delete(parked);
            }
            catch { }
        }

        // The page a blocked site is swapped for. It reads the site and the time from the part after #.
        public static string BlockPage(string site, Blocker.Rules r, string from)
        {
            long until = r == null || r.UntilSwitch ? 0 : (long)(r.UntilUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            if (!File.Exists(pagePath)) WritePage();
            return new Uri(pagePath).AbsoluteUri + "#site=" + Uri.EscapeDataString(site) + "&until=" + until.ToString(CultureInfo.InvariantCulture)
                + (r != null && r.ModeName.Length > 0 ? "&mode=" + Uri.EscapeDataString(r.ModeName) : "")
                + "&url=" + Uri.EscapeDataString(BackTo(from, site));
        }

        // Where the block page sends you once the site opens again: the address you went to (only a web address),
        // or else the site's home page. The address stays last on the page's address, so it can hold # and &.
        public static string BackTo(string from, string site)
        {
            string h, p;
            string t = (from ?? "").Trim();
            if (t.Length > 0 && t.Length < 2000 && SiteMatch.Parse(t, out h, out p))
            {
                string low = t.ToLowerInvariant();
                return low.StartsWith("http://") || low.StartsWith("https://") ? t : "https://" + t;
            }
            return "https://" + site;
        }

        // The site and the address to go back to, from the address of a block page. False for any other address.
        public static bool ReadBlockPage(string address, out string site, out string back)
        {
            site = ""; back = "";
            if (string.IsNullOrEmpty(address) || pagePath == null) return false;
            int hash = address.IndexOf('#');
            if (hash < 0) return false;
            string file = address.Substring(0, hash).Replace('\\', '/').ToLowerInvariant();
            if (file.StartsWith("file:///")) file = file.Substring(8);
            try { file = Uri.UnescapeDataString(file); } catch { }
            if (!file.Equals(pagePath.Replace('\\', '/').ToLowerInvariant())) return false;
            string rest = address.Substring(hash + 1);
            int u = rest.IndexOf("&url=", StringComparison.Ordinal);
            string head = u < 0 ? rest : rest.Substring(0, u);
            foreach (string kv in head.Split('&'))
            {
                int eq = kv.IndexOf('=');
                if (eq > 0 && kv.Substring(0, eq) == "site") { try { site = Uri.UnescapeDataString(kv.Substring(eq + 1)); } catch { } }
            }
            if (site.Length == 0) return false;
            string url = "";
            if (u >= 0) { try { url = Uri.UnescapeDataString(rest.Substring(u + 5)); } catch { url = ""; } }
            back = BackTo(url, site);
            return true;
        }

        // Whether a site shown on a block page is still blocked by these rules.
        public static bool StillBlocked(string site, Blocker.Rules r)
        {
            if (r == null) return false;
            string h, p;
            if (!SiteMatch.Parse(site, out h, out p)) return false;
            return r.Sites.Match(h, p) != null;
        }

        // ---- blocked-state.js, next to blocked.html: which of the sites block pages were shown for are blocked right
        // now. Open block pages read it every second or two and go back to their site once it's no longer on it.
        // Written when what's blocked changes, when a page is shown, and (empty) when Focus Guard closes.
        static readonly object stateGate = new object();
        static readonly List<string> shown = new List<string>();
        static Blocker.Rules stateRules;
        static bool stateDone, stateWarned;

        public static void NoteShown(string site)
        {
            lock (stateGate)
            {
                shown.Remove(site);
                shown.Add(site);
                if (shown.Count > 100) shown.RemoveAt(0);
                WriteState(Blocker.Current);
            }
        }

        // The sites from blocks.txt, so pages left open from before a restart are looked after too.
        static void LoadShown()
        {
            lock (stateGate)
            {
                try
                {
                    if (!File.Exists(blocksPath)) return;
                    foreach (string line in File.ReadAllLines(blocksPath))
                    {
                        string[] f = line.Split('|');
                        if (f.Length < 3 || f[1] != "site" || f[2].Length == 0) continue;
                        shown.Remove(f[2]); shown.Add(f[2]);
                    }
                    if (shown.Count > 100) shown.RemoveRange(0, shown.Count - 100);
                }
                catch { }
            }
        }

        static void SyncState()
        {
            var r = Blocker.Current;
            lock (stateGate) { if (stateDone && r == stateRules) return; WriteState(r); }
        }

        public static void WriteState(Blocker.Rules r)
        {
            if (dir == null) return;
            lock (stateGate)
            {
                var still = new List<string>();
                foreach (string site in shown) if (StillBlocked(site, r)) still.Add("\"" + site.Replace("\\", "").Replace("\"", "") + "\"");
                string js = "fgState({\"blocked\":[" + string.Join(",", still.ToArray()) + "]});\n";
                try
                {
                    string path = Path.Combine(dir, "blocked-state.js"), tmp = path + ".tmp";
                    File.WriteAllText(tmp, js, new UTF8Encoding(false));
                    if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                }
                catch (Exception ex)
                {
                    // Tried again on the next tick (a browser may have been reading it just then).
                    if (!stateWarned) { stateWarned = true; Log("Couldn't write blocked-state.js: " + ex.Message); }
                    stateDone = false;
                    return;
                }
                stateRules = r;
                stateDone = true;
            }
        }

        public static void WritePage()
        {
            try { File.WriteAllText(pagePath, Page.Html, new UTF8Encoding(false)); }
            catch (Exception ex) { Log("Couldn't write the block page: " + ex.Message); }
        }

        // Adds a line to recent.txt for the toolkit tray app, keeping the last 50.
        public static void Held(string proc, string app, string why)
        {
            Log("Held back " + proc + (why == "never" ? " (never in front)." : " (you were typing)."));
            AddLine(recentPath, DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "|" + proc + "|" + app.Replace("|", " ") + "|" + why, 50);
        }

        // Adds a line to blocks.txt for the toolkit tray app, keeping the last 200.
        public static void Blocked(string kind, string what)
        {
            AddLine(blocksPath, DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "|" + kind + "|" + what.Replace("|", " "), 200);
        }

        static readonly object fileGate = new object();
        static void AddLine(string path, string line, int keep)
        {
            if (path == null) return;
            lock (fileGate)
            {
                try
                {
                    var lines = new List<string>();
                    if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path));
                    lines.Add(line);
                    if (lines.Count > keep) lines.RemoveRange(0, lines.Count - keep);
                    File.WriteAllLines(path, lines.ToArray());
                }
                catch { }
            }
        }

        internal static readonly Dictionary<uint, KeyValuePair<long, string>> names = new Dictionary<uint, KeyValuePair<long, string>>();
        // A process's name (without .exe), from any thread. Remembered by process id together with when the
        // process started: Windows soon gives a closed process's id to a new one, and a name remembered by id
        // alone then names the wrong app (a new Firefox window taken for the Chrome that had its id before).
        public static string ProcName(uint pid)
        {
            if (pid == 0) return "";
            long started = Native.Started(pid);
            lock (names)
            {
                KeyValuePair<long, string> known;
                if (names.TryGetValue(pid, out known) && known.Key == started) return known.Value;
            }
            string n;
            try { using (var p = Process.GetProcessById((int)pid)) n = p.ProcessName; } catch { n = ""; }
            // Started again after reading the name: if the id changed hands in between, don't remember either.
            if (n.Length > 0 && Native.Started(pid) == started)
                lock (names)
                {
                    if (names.Count > 256) names.Clear();
                    names[pid] = new KeyValuePair<long, string>(started, n);
                }
            return n;
        }

        // An app's own name ("Discord", "Microsoft Teams"), or its process name if it has none.
        public static string AppName(string proc)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(proc))
                {
                    using (p)
                    {
                        try
                        {
                            string d = p.MainModule.FileVersionInfo.FileDescription;
                            if (!string.IsNullOrEmpty(d)) return d.Trim();
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return proc;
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
