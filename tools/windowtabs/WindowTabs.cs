// Window Tabs  (part of Oyster Toolkit)
// ---------------------------------------------------------------------------
// Drag one window onto the top of another and they become tabs, like tabs in a browser: one window
// on screen, one button on the taskbar, a row of tabs floating just above it. Click a tab (or scroll
// over the tabs, or press Win+Alt+PageUp / PageDown) to switch. Drag a tab sideways to reorder it,
// or pull it down off the row to take that window back out.
//
// Groups can be named and saved. A saved group opens again in one go (starting any app that isn't
// running), and "Keep these apps together" groups those apps by themselves whenever they open.
//
// How it works: the tabs that aren't showing are hidden windows (the same as an app that is "closed
// to the tray"), moved to the same place and size as the one that is. Nothing is injected into other
// apps and nothing goes online. If Window Tabs closes or is updated, every hidden window is shown
// again first; after an update the groups come back by themselves.
//
// Files next to this program (%LOCALAPPDATA%\WindowTabs):
//   settings.ini   the toolkit tray app edits it; you can too; changes apply within a second
//     DragToGroup=true        drop a window on another window's title bar to make tabs
//     HoldShift=true          only group while Shift is held during the drop (the default since 1.28)
//     DropDelayMs=0           how long a window has to hover over a title bar before it can be dropped
//     NextTab=Win+Alt+PageDown   PrevTab=Win+Alt+PageUp   shortcuts for the group in front
//     TopTabs=Hover|Always    for windows touching the top of the screen (maximized): tabs show
//                             when you point at the top edge, or always, inside the title bar
//     Theme=Auto|Light|Dark   Accent=Auto|#RRGGBB   MaxTabWidth=220
//     Glass=60                0 = solid tab row; above 0 each tab is a frosted pill, 100 = most see-through
//     TabStyle=Full|Icons     Icons: each tab shows only its app's icon (full title on hover)
//     NewTabButton=true       a + at the end of the tabs that opens an app as a new tab
//     CompactTabs=false       true: tabs always tuck into a small bar on the window's top edge, and
//                             slide down when you point at it (snapped windows always work this way)
//     HideDelayMs=700         how long tucked-away tabs stay down after the pointer leaves or a switch
//     TaskbarGroups=true      a group has one taskbar button with a tab-count badge; point at it to
//                             see a preview of every tab, right-click it for its tabs, Ungroup and Save group
//     BadgeSize=Medium        Small|Medium|Large: how big the tab count on that button is
//     BadgeIcons=true         the badge shows the other tabs' app icons (one icon for two tabs, a
//                             stack of the next two for more); false: the number of tabs
//     AppMenus=true           right-clicking a group's taskbar button also shows each app's own menu
//                             items (its tasks, pinned and recent items), in a section per app
//     Exclude=<process name>  never tab this app (one line per app)
//   groups.ini     saved groups ([Name], Color=, Keep=true|false, Tab=<exe path>|<window title>)
//   state.ini      the groups open right now, so they survive an update (written by this program)
//   status.ini     for the tray app: Groups=, Tabs=, HotkeysOk=, Open=<name>|<tabs>|<apps>
//   log.txt
//
// Options:
//   --exit            show every hidden tab and close the running copy (installer, tray app)
//   --rescue          show any windows a copy that was stopped by force left hidden (uninstaller)
//   --open "<name>"   open a saved group (tray app)
//   --ungroup-all     take every window out of its group (tray app)
//   --group <id> <switch|ungroup|save> [window]   from a group's taskbar menu
//   --selftest <dir>  check grouping, switching, closing and restoring with test windows (CI)
//
// Built by Build.ps1 with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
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
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WindowTabs
{
    // ======================================================================
    // Windows functions
    // ======================================================================

    static class N
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
            public Rectangle ToRect() { return Rectangle.FromLTRB(Left, Top, Right, Bottom); }
        }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPLACEMENT
        {
            public int length, flags, showCmd;
            public POINT ptMinPosition, ptMaxPosition;
            public RECT rcNormalPosition;
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
        [StructLayout(LayoutKind.Sequential)]
        public struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

        public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        public const int WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_CHILD = 0x40000000;
        public const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20,
                         WS_EX_LAYERED = 0x80000, WS_EX_TOPMOST = 0x8;
        public const uint GW_OWNER = 4, GW_HWNDPREV = 3, GA_ROOT = 2, GA_ROOTOWNER = 3;
        public const int SW_HIDE = 0, SW_SHOWNORMAL = 1, SW_SHOWMINIMIZED = 2, SW_SHOWMAXIMIZED = 3, SW_SHOWNOACTIVATE = 4,
                         SW_SHOW = 5, SW_MINIMIZE = 6, SW_SHOWMINNOACTIVE = 7, SW_SHOWNA = 8, SW_RESTORE = 9;
        public const int WPF_ASYNCWINDOWPLACEMENT = 4, WPF_RESTORETOMAXIMIZED = 2;
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40,
                          SWP_NOOWNERZORDER = 0x200, SWP_ASYNCWINDOWPOS = 0x4000;
        public static readonly IntPtr HWND_TOP = IntPtr.Zero, HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);
        public const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_SYSTEM_MOVESIZESTART = 0xA, EVENT_SYSTEM_MOVESIZEEND = 0xB,
                          EVENT_SYSTEM_MINIMIZESTART = 0x16, EVENT_SYSTEM_MINIMIZEEND = 0x17,
                          EVENT_OBJECT_DESTROY = 0x8001, EVENT_OBJECT_SHOW = 0x8002, EVENT_OBJECT_HIDE = 0x8003,
                          EVENT_OBJECT_LOCATIONCHANGE = 0x800B, EVENT_OBJECT_NAMECHANGE = 0x800C;
        public const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
        public const int WM_CLOSE = 0x10, WM_HOTKEY = 0x312, WM_COPYDATA = 0x4A, WM_GETICON = 0x7F, WM_QUERYENDSESSION = 0x11,
                         WM_ENDSESSION = 0x16, WM_MOUSEACTIVATE = 0x21, WM_MOUSEWHEEL = 0x20A, MA_NOACTIVATE = 3;
        public const int VK_LBUTTON = 1, VK_RBUTTON = 2, VK_SHIFT = 0x10, SM_SWAPBUTTON = 23;

        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] public static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT wp);
        [DllImport("user32.dll")] public static extern bool SetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT wp);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [StructLayout(LayoutKind.Sequential)] public struct ANIMATIONINFO { public int cbSize; public int iMinAnimate; }
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] public static extern bool SystemParametersInfo(uint action, uint param, ref ANIMATIONINFO info, uint flags);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] static extern IntPtr GetClassLongPtr64(IntPtr h, int index);
        [DllImport("user32.dll", EntryPoint = "GetClassLongW")] static extern IntPtr GetClassLong32(IntPtr h, int index);
        public static IntPtr GetClassLongPtr(IntPtr h, int index) { return IntPtr.Size == 8 ? GetClassLongPtr64(h, index) : GetClassLong32(h, index); }
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern void mouse_event(int flags, int dx, int dy, int data, IntPtr extra);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dstDc, ref POINT dst, ref SIZE size, IntPtr srcDc, ref POINT src, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
        [DllImport("advapi32.dll")] public static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
        [DllImport("advapi32.dll")] public static extern bool GetTokenInformation(IntPtr token, int cls, out int info, int size, out int ret);
    }

    // ======================================================================
    // Facts about other windows
    // ======================================================================

    class ProcInfo { public string Exe = "", Name = ""; public bool Elevated; public DateTime At; }

    static class W
    {
        public static readonly int MyPid = Process.GetCurrentProcess().Id;
        static readonly Dictionary<int, ProcInfo> procs = new Dictionary<int, ProcInfo>();
        static bool? meElevated;

        // Windows that belong to Windows itself, never tabbed.
        static readonly HashSet<string> BadClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "ApplicationFrameWindow",
            "Windows.UI.Core.CoreWindow", "MultitaskingViewFrame", "TaskManagerWindow", "#32770"
        };
        static readonly HashSet<string> BadProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ApplicationFrameHost", "TextInputHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp",
            // (The Oyster Toolkit window itself can be a tab: its menus and panels are owned or tool windows anyway.)
            "LockApp", "LeanbackMode", "MediaTabJump", "AutoZoom", "MicMute", "StartupMinimizer",
            "FocusGuard", "WindowTabs", "antimicrox", "Taskmgr", "ScreenClippingHost", "SnippingTool_Overlay"
        };

        public static string Title(IntPtr h)
        {
            int n = N.GetWindowTextLength(h);
            if (n <= 0) return "";
            var sb = new StringBuilder(n + 2);
            N.GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        public static string ClassOf(IntPtr h)
        {
            var sb = new StringBuilder(256);
            N.GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        public static int Pid(IntPtr h) { uint pid; N.GetWindowThreadProcessId(h, out pid); return (int)pid; }
        public static int Style(IntPtr h) { return N.GetWindowLong(h, N.GWL_STYLE); }
        public static int ExStyle(IntPtr h) { return N.GetWindowLong(h, N.GWL_EXSTYLE); }

        // Apps built on Chromium (Electron apps like Claude, Discord, Slack, VS Code; Chrome, Edge) stop drawing a
        // window that another window fully covers, and only count a window as covering them if it's a plain opaque
        // one: not one marked WS_EX_TRANSPARENT. So while a tab draws behind the one in front (Manager.Stage), the
        // front window carries that mark for a moment. It changes nothing on screen (the mark only means something
        // for layered windows and child windows), and it's taken off as soon as the switch is done.
        public static readonly HashSet<IntPtr> SeeThrough = new HashSet<IntPtr>();

        // True if window a is somewhere above window b in the z-order.
        public static bool Above(IntPtr a, IntPtr b)
        {
            IntPtr h = b;
            for (int i = 0; i < 600; i++) { h = N.GetWindow(h, N.GW_HWNDPREV); if (h == IntPtr.Zero) return false; if (h == a) return true; }
            return false;
        }
        public static bool SetSeeThrough(IntPtr h)
        {
            if (SeeThrough.Contains(h)) return true;
            int ex = ExStyle(h);
            if ((ex & N.WS_EX_TRANSPARENT) != 0) return true; // already: nothing to undo later
            if ((ex & N.WS_EX_LAYERED) != 0)
            {
                // Layered (Electron apps like Claude are): on these the mark would also let clicks fall through.
                // Chromium already doesn't count one as covering unless it's fully opaque by SetLayeredWindowAttributes.
                byte a; uint key, fl;
                if (!N.GetLayeredWindowAttributes(h, out key, out a, out fl) || (fl & 2) != 0 && a < 255 || (fl & 1) != 0) return true;
            }
            N.SetWindowLong(h, N.GWL_EXSTYLE, ex | N.WS_EX_TRANSPARENT);
            if ((ExStyle(h) & N.WS_EX_TRANSPARENT) == 0) return false; // refused (an app running as administrator)
            SeeThrough.Add(h);
            return true;
        }
        public static void ClearSeeThrough(IntPtr h)
        {
            if (!SeeThrough.Remove(h) || !N.IsWindow(h)) return;
            N.SetWindowLong(h, N.GWL_EXSTYLE, ExStyle(h) & ~N.WS_EX_TRANSPARENT);
        }
        public static void ClearAllSeeThrough()
        {
            foreach (var h in new List<IntPtr>(SeeThrough)) try { ClearSeeThrough(h); } catch { }
            SeeThrough.Clear();
        }

        public static bool Cloaked(IntPtr h)
        {
            int c;
            try { return N.DwmGetWindowAttribute(h, 14, out c, 4) == 0 && c != 0; } catch { return false; }
        }

        // The visible frame (without the invisible resize borders Windows 10 and 11 add).
        public static Rectangle Frame(IntPtr h)
        {
            N.RECT r;
            try
            {
                if (N.DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(N.RECT))) == 0 && r.Right > r.Left) return r.ToRect();
            }
            catch { }
            N.GetWindowRect(h, out r);
            return r.ToRect();
        }

        public static Rectangle Bounds(IntPtr h) { N.RECT r; N.GetWindowRect(h, out r); return r.ToRect(); }

        static double systemScale = 0;
        public static double Scale(IntPtr h)
        {
            try { uint d = N.GetDpiForWindow(h); if (d > 0) return d / 96.0; } catch { }
            if (systemScale == 0)
            {
                try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) systemScale = g.DpiX / 96.0; } catch { systemScale = 1; }
            }
            return systemScale;
        }

        public static N.MONITORINFO Monitor(IntPtr h)
        {
            var mi = new N.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(N.MONITORINFO));
            N.GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi);
            return mi;
        }

        [DllImport("user32.dll")] static extern bool IsWindowArranged(IntPtr h);
        static bool arrangedMissing;

        // Snapped with Windows' Snap (a half, third, quarter...). Not maximized.
        public static bool Arranged(IntPtr h)
        {
            if (arrangedMissing) return false;
            try { return IsWindowArranged(h); }
            catch (EntryPointNotFoundException) { arrangedMissing = true; return false; }
        }

        // The placement that puts h exactly where a visible frame was, allowing for h's own invisible borders.
        public static N.WINDOWPLACEMENT PlacementAt(IntPtr h, N.WINDOWPLACEMENT wp, Rectangle frame)
        {
            var b = Bounds(h);
            var f = Frame(h);
            int l = Math.Max(0, Math.Min(20, f.Left - b.Left)), r = Math.Max(0, Math.Min(20, b.Right - f.Right)), bo = Math.Max(0, Math.Min(20, b.Bottom - f.Bottom)), t = Math.Max(0, Math.Min(20, f.Top - b.Top));
            var target = Rectangle.FromLTRB(frame.Left - l, frame.Top - t, frame.Right + r, frame.Bottom + bo);
            // rcNormalPosition is in work-area coordinates (it ignores a taskbar on the left or top)
            var mi = Monitor(h);
            if ((ExStyle(h) & N.WS_EX_TOOLWINDOW) == 0) target.Offset(-(mi.rcWork.Left - mi.rcMonitor.Left), -(mi.rcWork.Top - mi.rcMonitor.Top));
            wp.rcNormalPosition.Left = target.Left; wp.rcNormalPosition.Top = target.Top;
            wp.rcNormalPosition.Right = target.Right; wp.rcNormalPosition.Bottom = target.Bottom;
            return wp;
        }

        // Nudges h so its visible frame matches 'frame' (when the placement didn't land exactly).
        public static void FitFrame(IntPtr h, Rectangle frame)
        {
            var b = Bounds(h);
            var f = Frame(h);
            if (Math.Abs(f.Left - frame.Left) <= 1 && Math.Abs(f.Top - frame.Top) <= 1 && Math.Abs(f.Right - frame.Right) <= 1 && Math.Abs(f.Bottom - frame.Bottom) <= 1) return;
            int l = f.Left - b.Left, t = f.Top - b.Top, r = b.Right - f.Right, bo = b.Bottom - f.Bottom;
            N.SetWindowPos(h, IntPtr.Zero, frame.Left - l, frame.Top - t, frame.Width + l + r, frame.Height + t + bo, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
        }

        public static N.WINDOWPLACEMENT Placement(IntPtr h)
        {
            var wp = new N.WINDOWPLACEMENT();
            wp.length = Marshal.SizeOf(typeof(N.WINDOWPLACEMENT));
            N.GetWindowPlacement(h, ref wp);
            return wp;
        }

        public static bool Fullscreen(IntPtr h, Rectangle frame)
        {
            if ((Style(h) & N.WS_CAPTION) == N.WS_CAPTION) return false;
            var m = Monitor(h).rcMonitor.ToRect();
            return frame.Left <= m.Left && frame.Top <= m.Top && frame.Right >= m.Right && frame.Bottom >= m.Bottom;
        }

        public static ProcInfo Proc(int pid)
        {
            ProcInfo pi;
            if (procs.TryGetValue(pid, out pi) && (DateTime.UtcNow - pi.At).TotalSeconds < 60) return pi;
            pi = null;
            IntPtr hp = N.OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (hp != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (N.QueryFullProcessImageName(hp, 0, sb, ref size))
                    {
                        pi = new ProcInfo();
                        pi.Exe = sb.ToString();
                        pi.Name = Path.GetFileNameWithoutExtension(pi.Exe);
                        pi.At = DateTime.UtcNow;
                        pi.Elevated = !MeElevated() && ElevatedProcess(hp);
                    }
                }
                finally { N.CloseHandle(hp); }
            }
            if (pi != null) procs[pid] = pi; else procs.Remove(pid);
            return pi;
        }

        static bool ElevatedProcess(IntPtr hp)
        {
            IntPtr tok;
            if (!N.OpenProcessToken(hp, 8, out tok)) return true; // can't look inside: treat as out of reach
            try { int e, len; return N.GetTokenInformation(tok, 20, out e, 4, out len) && e != 0; }
            finally { N.CloseHandle(tok); }
        }

        static bool MeElevated()
        {
            if (meElevated == null)
            {
                try
                {
                    var id = System.Security.Principal.WindowsIdentity.GetCurrent();
                    meElevated = new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
                catch { meElevated = false; }
            }
            return meElevated.Value;
        }

        public static string ExeOf(IntPtr h)
        {
            if (IsFrame(h))
            {
                // A Store app (Clock, Calculator, Photos...): its window frame belongs to ApplicationFrameHost, which
                // hosts every such app, so the program that counts is the app inside it. Windows takes the app out of
                // its frame while the window is minimized, so the last one seen is remembered.
                string known;
                IntPtr core = Core(h);
                var ci = core == IntPtr.Zero ? null : Proc(Pid(core));
                if (ci != null) { frameExe[h] = ci.Exe; return ci.Exe; }
                if (frameExe.TryGetValue(h, out known)) return known;
            }
            var pi = Proc(Pid(h));
            return pi == null ? "" : pi.Exe;
        }

        static readonly Dictionary<IntPtr, string> frameExe = new Dictionary<IntPtr, string>(), frameId = new Dictionary<IntPtr, string>();
        public static void Forget(IntPtr h) { frameExe.Remove(h); frameId.Remove(h); }

        // A Store app's ID (the one its Start menu entry opens), read from its frame. A frame in a group carries the
        // group's taskbar ID instead, so the app's own is remembered from before.
        public static string AppId(IntPtr h)
        {
            string id = Taskbar.GetId(h), known;
            if (!string.IsNullOrEmpty(id) && !Taskbar.Ours(id)) { frameId[h] = id; return id; }
            return frameId.TryGetValue(h, out known) ? known : null;
        }

        // The frame Windows draws around a Store app.
        public static bool IsFrame(IntPtr h)
        {
            if (!string.Equals(ClassOf(h), "ApplicationFrameWindow", StringComparison.Ordinal)) return false;
            var pi = Proc(Pid(h));
            return pi != null && string.Equals(pi.Name, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase);
        }

        // The app window inside a Store app's frame (it comes from the app's own process), or zero when the frame is
        // empty: still starting, minimized, or closing.
        public static IntPtr Core(IntPtr frame)
        {
            int fp = Pid(frame);
            IntPtr c = IntPtr.Zero;
            for (int i = 0; i < 8; i++)
            {
                c = N.FindWindowEx(frame, c, "Windows.UI.Core.CoreWindow", null);
                if (c == IntPtr.Zero) return IntPtr.Zero;
                if (Pid(c) != fp) return c;
            }
            return IntPtr.Zero;
        }

        // A normal app window that can become a tab. Hidden tabs skip the visibility checks.
        public static bool Tabbable(IntPtr h, bool mustBeVisible, HashSet<string> exclude)
        {
            if (h == IntPtr.Zero || !N.IsWindow(h)) return false;
            if (mustBeVisible && (!N.IsWindowVisible(h) || Cloaked(h))) return false;
            if (N.GetAncestor(h, N.GA_ROOT) != h || N.GetWindow(h, N.GW_OWNER) != IntPtr.Zero) return false;
            int st = Style(h), ex = ExStyle(h);
            if (SeeThrough.Contains(h)) ex &= ~N.WS_EX_TRANSPARENT; // ours, for a moment during a switch
            if ((st & N.WS_CHILD) != 0) return false;
            if ((ex & (N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE | N.WS_EX_TRANSPARENT)) != 0) return false;
            if ((st & N.WS_CAPTION) != N.WS_CAPTION && (st & N.WS_THICKFRAME) == 0) return false;
            if (IsFrame(h))
            {
                // A Store app can be a tab once the app is inside its frame (an empty one is a splash screen or a
                // window that is closing). Settings, exclusions and elevation go by the app, not by the frame's host.
                if (mustBeVisible && Core(h) == IntPtr.Zero) return false;
                string app = Path.GetFileNameWithoutExtension(ExeOf(h));
                if (app.Length == 0 || string.Equals(app, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) { if (mustBeVisible) return false; }
                else if (BadProcs.Contains(app) || (exclude != null && exclude.Contains(app))) return false;
                if (mustBeVisible)
                {
                    var fb = Bounds(h);
                    if (fb.Width < 160 || fb.Height < 100) return false;
                }
                return true;
            }
            if (BadClasses.Contains(ClassOf(h))) return false;
            int pid = Pid(h);
            if (pid == MyPid || pid == 0) return false;
            var pi = Proc(pid);
            if (pi == null || pi.Elevated || BadProcs.Contains(pi.Name) || (exclude != null && exclude.Contains(pi.Name))) return false;
            if (mustBeVisible)
            {
                var b = Bounds(h);
                if (b.Width < 160 || b.Height < 100) return false;
            }
            return true;
        }

        // The window's own icon, or its program's.
        public static Bitmap IconOf(IntPtr h, string exe)
        {
            if (IsFrame(h))
            {
                // Store apps draw their icon inside the app, not on the frame: ask Windows for the app's own tile icon.
                string id = AppId(h);
                if (id != null)
                {
                    var ic = AppCatalog.IconFor(new AppCatalog.App { Id = id }, 32);
                    if (ic != null) return ic;
                }
            }
            IntPtr hi = IntPtr.Zero, res;
            foreach (int type in new int[] { 1, 2, 0 }) // ICON_BIG, ICON_SMALL2, ICON_SMALL
            {
                if (N.SendMessageTimeout(h, N.WM_GETICON, new IntPtr(type), IntPtr.Zero, 2, 150, out res) != IntPtr.Zero && res != IntPtr.Zero) { hi = res; break; }
            }
            if (hi == IntPtr.Zero) hi = N.GetClassLongPtr(h, -14);
            if (hi == IntPtr.Zero) hi = N.GetClassLongPtr(h, -34);
            try
            {
                if (hi != IntPtr.Zero) using (var ic = Icon.FromHandle(hi)) return ic.ToBitmap();
            }
            catch { }
            try
            {
                if (exe.Length > 0 && File.Exists(exe)) using (var ic = Icon.ExtractAssociatedIcon(exe)) if (ic != null) return ic.ToBitmap();
            }
            catch { }
            return null;
        }

        // Brings a window to the front, even when Windows would rather flash its taskbar button.
        public static void Focus(IntPtr h)
        {
            if (h == IntPtr.Zero || N.GetForegroundWindow() == h) return;
            if (N.IsIconic(h)) N.ShowWindow(h, N.SW_RESTORE);
            if (N.SetForegroundWindow(h)) return;
            IntPtr fg = N.GetForegroundWindow();
            uint pid, other = fg == IntPtr.Zero ? 0u : N.GetWindowThreadProcessId(fg, out pid), me = N.GetCurrentThreadId();
            bool attached = other != 0 && other != me && N.AttachThreadInput(me, other, true);
            try { N.BringWindowToTop(h); N.SetForegroundWindow(h); }
            finally { if (attached) N.AttachThreadInput(me, other, false); }
        }

        public static void ShowPlaced(IntPtr h, N.WINDOWPLACEMENT wp, bool activate)
        {
            bool max = wp.showCmd == N.SW_SHOWMAXIMIZED || ((wp.showCmd == N.SW_SHOWMINIMIZED || wp.showCmd == N.SW_SHOWMINNOACTIVE) && (wp.flags & N.WPF_RESTORETOMAXIMIZED) != 0);
            wp.length = Marshal.SizeOf(typeof(N.WINDOWPLACEMENT));
            wp.flags = (wp.flags & N.WPF_RESTORETOMAXIMIZED);
            if (N.IsHungAppWindow(h)) wp.flags |= N.WPF_ASYNCWINDOWPLACEMENT;
            wp.showCmd = max ? N.SW_SHOWMAXIMIZED : (activate ? N.SW_SHOWNORMAL : N.SW_SHOWNOACTIVATE);
            N.SetWindowPlacement(h, ref wp);
        }

        // Switching tabs hides one window and shows another at the same spot. Windows would animate that like a
        // minimize or maximize (very visible with apps that were maximized), so the animation is switched off for
        // a moment around the switch, and switched back on right after. Nothing is saved to the user's settings.
        static bool animOff; static int animOrig; static System.Windows.Forms.Timer animTimer;
        public static void NoAnimation(IntPtr a, IntPtr b)
        {
            try
            {
                int off = 1;
                if (a != IntPtr.Zero) N.DwmSetWindowAttribute(a, 3, ref off, 4); // DWMWA_TRANSITIONS_FORCEDISABLED
                if (b != IntPtr.Zero) N.DwmSetWindowAttribute(b, 3, ref off, 4);
                if (!animOff)
                {
                    var ai = new N.ANIMATIONINFO(); ai.cbSize = 8;
                    if (!N.SystemParametersInfo(0x0048, 8, ref ai, 0)) return; // SPI_GETANIMATION
                    animOrig = ai.iMinAnimate;
                    if (animOrig == 0) return;
                    ai.iMinAnimate = 0;
                    N.SystemParametersInfo(0x0049, 8, ref ai, 0);              // SPI_SETANIMATION, not saved, not broadcast
                    animOff = true;
                }
                if (animTimer == null)
                {
                    animTimer = new System.Windows.Forms.Timer { Interval = 450 };
                    animTimer.Tick += delegate { animTimer.Stop(); RestoreAnimation(); };
                }
                animTimer.Stop(); animTimer.Start();
            }
            catch { }
        }

        public static void RestoreAnimation()
        {
            if (!animOff) return;
            animOff = false;
            try { var ai = new N.ANIMATIONINFO(); ai.cbSize = 8; ai.iMinAnimate = animOrig; N.SystemParametersInfo(0x0049, 8, ref ai, 0); } catch { }
        }

        public static void Hide(IntPtr h)
        {
            if (N.IsHungAppWindow(h)) N.ShowWindowAsync(h, N.SW_HIDE); else N.ShowWindow(h, N.SW_HIDE);
        }

        public static List<IntPtr> TopLevel()
        {
            var list = new List<IntPtr>();
            N.EnumWindows(delegate(IntPtr h, IntPtr l) { list.Add(h); return true; }, IntPtr.Zero);
            return list;
        }
    }

    // ======================================================================
    // Settings, saved groups, colors
    // ======================================================================

    class Settings
    {
        public bool DragToGroup = true, HoldShift = true;
        public int DropDelayMs = 0, MaxTabWidth = 220;
        public int Glass = 60; // 0 = solid row, 100 = the most see-through glass
        public bool TaskbarGroups = true; // one taskbar button per group, with a tab count and a menu
        public bool Compact = false; // always tuck the tabs into a small bar on the window's top edge
        public int HideDelayMs = 700; // tucked-away tabs stay down this long after the pointer leaves or a switch
        public bool IconTabs = false; // TabStyle=Icons: each tab is just its app's icon, like a pinned browser tab
        public int BadgeSize = 1; // the tab count on the taskbar: 0 small, 1 medium, 2 large
        public bool BadgeIcons = true; // the badge shows the other tabs' app icons instead of a number
        public bool AppMenus = true; // the group's taskbar menu has a section with each app's own menu items
        public bool NewTabButton = true; // a "+" at the end of the tab row that opens an app as a new tab
        public string NextTab = "Win+Alt+PageDown", PrevTab = "Win+Alt+PageUp";
        public string Theme = "Auto", Accent = "Auto", TopTabs = "Hover";
        public HashSet<string> Exclude = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static Settings Load(string path)
        {
            var s = new Settings();
            string[] lines;
            try { if (!File.Exists(path)) return s; lines = File.ReadAllLines(path); } catch { return s; }
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "dragtogroup": s.DragToGroup = Bool(v, true); break;
                    case "holdshift": s.HoldShift = Bool(v, true); break;
                    case "dropdelayms": { int dd = Math.Max(0, Math.Min(3000, Int(v, 0))); s.DropDelayMs = dd == 350 ? 0 : dd; break; } // 350 was the old default
                    case "compacttabs": s.Compact = Bool(v, false); break;
                    case "hidedelayms": s.HideDelayMs = Math.Max(0, Math.Min(3000, Int(v, 700))); break;
                    case "taskbargroups": s.TaskbarGroups = Bool(v, true); break;
                    case "badgesize":
                        { string b = v.Trim().ToLowerInvariant(); s.BadgeSize = b == "small" ? 0 : b == "large" ? 2 : 1; break; }
                    case "newtabbutton": s.NewTabButton = Bool(v, true); break;
                    case "badgeicons": s.BadgeIcons = Bool(v, true); break;
                    case "appmenus": s.AppMenus = Bool(v, true); break;
                    case "tabstyle": s.IconTabs = v.Trim().Equals("Icons", StringComparison.OrdinalIgnoreCase); break;
                    case "glass": s.Glass = Math.Max(0, Math.Min(100, Int(v, 60))); break;
                    case "maxtabwidth": s.MaxTabWidth = Math.Max(100, Math.Min(400, Int(v, 220))); break;
                    case "nexttab": s.NextTab = v; break;
                    case "prevtab": s.PrevTab = v; break;
                    case "theme": s.Theme = v; break;
                    case "accent": s.Accent = v; break;
                    case "toptabs": s.TopTabs = v; break;
                    case "exclude":
                        if (v.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) v = v.Substring(0, v.Length - 4);
                        if (v.Length > 0) s.Exclude.Add(v);
                        break;
                }
            }
            return s;
        }

        public static bool Bool(string v, bool def)
        {
            v = (v ?? "").Trim().ToLowerInvariant();
            if (v == "true" || v == "1" || v == "yes" || v == "on") return true;
            if (v == "false" || v == "0" || v == "no" || v == "off") return false;
            return def;
        }

        public static int Int(string v, int def)
        {
            int n;
            return int.TryParse((v ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : def;
        }

        public static bool ParseHotkey(string text, out int mods, out int vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var part in text.Split('+'))
            {
                string p = part.Trim();
                string l = p.ToLowerInvariant();
                if (l == "ctrl" || l == "control") mods |= 2;
                else if (l == "alt") mods |= 1;
                else if (l == "shift") mods |= 4;
                else if (l == "win" || l == "windows") mods |= 8;
                else
                {
                    Keys k;
                    if (l == "pgdn") k = Keys.PageDown;
                    else if (l == "pgup") k = Keys.PageUp;
                    else if (!Enum.TryParse(p, true, out k)) return false;
                    vk = (int)k;
                }
            }
            return vk != 0;
        }
    }

    class SavedTab { public string Exe = "", Title = ""; }

    class SavedGroup
    {
        public string Name = "", Color = "";
        public bool Keep;
        public List<SavedTab> Tabs = new List<SavedTab>();

        public int CountExe(string exe)
        {
            int n = 0;
            foreach (var t in Tabs) if (string.Equals(t.Exe, exe, StringComparison.OrdinalIgnoreCase)) n++;
            return n;
        }
    }

    static class Saved
    {
        public static List<SavedGroup> Load(string path)
        {
            var list = new List<SavedGroup>();
            string[] lines;
            try { if (!File.Exists(path)) return list; lines = File.ReadAllLines(path); } catch { return list; }
            SavedGroup cur = null;
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    cur = new SavedGroup();
                    cur.Name = line.Substring(1, line.Length - 2).Trim();
                    if (cur.Name.Length > 0) list.Add(cur); else cur = null;
                    continue;
                }
                if (cur == null) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                if (k == "color") cur.Color = v;
                else if (k == "keep") cur.Keep = Settings.Bool(v, false);
                else if (k == "tab")
                {
                    var t = new SavedTab();
                    int bar = v.IndexOf('|');
                    t.Exe = (bar < 0 ? v : v.Substring(0, bar)).Trim();
                    t.Title = bar < 0 ? "" : v.Substring(bar + 1).Trim();
                    if (t.Exe.Length > 0) cur.Tabs.Add(t);
                }
            }
            return list;
        }

        public static void Write(string path, List<SavedGroup> list)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Window Tabs saved groups. Right-click a tab and choose Save group to add one.");
            sb.AppendLine("# Keep=true groups these apps by themselves whenever they open. Tab=<program>|<window title when saved>");
            foreach (var g in list)
            {
                sb.AppendLine();
                sb.AppendLine("[" + g.Name + "]");
                if (g.Color.Length > 0) sb.AppendLine("Color=" + g.Color);
                sb.AppendLine("Keep=" + (g.Keep ? "true" : "false"));
                foreach (var t in g.Tabs) sb.AppendLine("Tab=" + t.Exe + "|" + t.Title.Replace("\r", " ").Replace("\n", " "));
            }
            Files.WriteAll(path, sb.ToString());
        }

        public static string CleanName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in (name ?? "").Trim()) if (c != '[' && c != ']' && c != '\r' && c != '\n' && c != '|') sb.Append(c);
            string s = sb.ToString().Trim();
            return s.Length > 60 ? s.Substring(0, 60) : s;
        }
    }

    static class Files
    {
        public static void WriteAll(string path, string text)
        {
            for (int i = 0; i < 6; i++)
            {
                try { File.WriteAllText(path, text, new UTF8Encoding(false)); return; }
                catch (IOException) { Thread.Sleep(60); }
                catch (UnauthorizedAccessException) { Thread.Sleep(60); }
            }
        }

        public static DateTime Stamp(string path)
        {
            try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; } catch { return DateTime.MinValue; }
        }
    }

    // Smooth, crisp edges for the tab row's rounded shapes. GDI+ smooths an edge with only a few shades, and anything
    // it paints inside a shape it was clipped to (a sheen, a frost) gets a hard, stair-stepped edge, because a clip is
    // all-or-nothing per pixel. So each shape is painted four times bigger and then shrunk, every screen pixel the
    // average of the 4 x 4 pixels it covers: curves and one-pixel outlines get 16 shades or more, like Windows' own.
    // The finished pictures are kept, so hovering and animating don't redo the work.
    static class Crisp
    {
        const int K = 4;
        static readonly Dictionary<string, Bitmap> kept = new Dictionary<string, Bitmap>();

        // Paints 'paint' (in the same coordinates as g) smoothly into g. 'area' is the shape, 'spill' how far its
        // shadow or glow reaches past it, 'key' everything else the picture depends on (colors, state, scale).
        public static void Draw(Graphics g, RectangleF area, float spill, string key, Action<Graphics> paint)
        {
            int x0 = (int)Math.Floor(area.X - spill), y0 = (int)Math.Floor(area.Y - spill);
            int x1 = (int)Math.Ceiling(area.Right + spill), y1 = (int)Math.Ceiling(area.Bottom + spill);
            int w = x1 - x0, h = y1 - y0;
            if (w <= 0 || h <= 0) return;
            var ci = CultureInfo.InvariantCulture;
            string k = key + "|" + w + "x" + h + "|" + (area.X - x0).ToString("R", ci) + "," + (area.Y - y0).ToString("R", ci) + ","
                     + area.Width.ToString("R", ci) + "," + area.Height.ToString("R", ci);
            Bitmap pic;
            if (!kept.TryGetValue(k, out pic))
            {
                pic = Make(w, h, x0, y0, paint);
                if (kept.Count >= 160) { foreach (var b in kept.Values) b.Dispose(); kept.Clear(); }
                kept[k] = pic;
            }
            var im = g.InterpolationMode; var po = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(pic, new Rectangle(x0, y0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
            g.InterpolationMode = im; g.PixelOffsetMode = po;
        }

        static Bitmap Make(int w, int h, int x0, int y0, Action<Graphics> paint)
        {
            int W = w * K, H = h * K;
            var big = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            try
            {
                using (var g = Graphics.FromImage(big))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    // with this, whole numbers fall on pixel edges, as in the row's own drawing, so a 1-pixel outline
                    // half a pixel in still lands on exactly one row of screen pixels
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.ScaleTransform(K, K);
                    g.TranslateTransform(-x0, -y0);
                    paint(g);
                }
                var src = new int[W * H];
                var bd = big.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try { for (int y = 0; y < H; y++) Marshal.Copy(bd.Scan0 + y * bd.Stride, src, y * W, W); }
                finally { big.UnlockBits(bd); }
                // premultiplied, so a half-covered pixel averages to the right shade instead of a dark fringe
                var dst = new int[w * h];
                const int n = K * K, half = K * K / 2;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int a = 0, r = 0, gg = 0, b = 0;
                        for (int j = 0; j < K; j++)
                        {
                            int row = (y * K + j) * W + x * K;
                            for (int i = 0; i < K; i++)
                            {
                                int c = src[row + i];
                                a += (c >> 24) & 255; r += (c >> 16) & 255; gg += (c >> 8) & 255; b += c & 255;
                            }
                        }
                        dst[y * w + x] = ((a + half) / n << 24) | ((r + half) / n << 16) | ((gg + half) / n << 8) | ((b + half) / n);
                    }
                var pic = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                var pd = pic.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try { for (int y = 0; y < h; y++) Marshal.Copy(dst, y * w, pd.Scan0 + y * pd.Stride, w); }
                finally { pic.UnlockBits(pd); }
                return pic;
            }
            finally { big.Dispose(); }
        }
    }

    static class Look
    {
        public static readonly string[][] Swatches =
        {
            new[] { "Blue", "#3B82F6" }, new[] { "Indigo", "#6366F1" }, new[] { "Purple", "#A855F7" }, new[] { "Pink", "#EC4899" },
            new[] { "Red", "#EF4444" }, new[] { "Orange", "#F97316" }, new[] { "Yellow", "#EAB308" }, new[] { "Green", "#22C55E" },
            new[] { "Teal", "#14B8A6" }, new[] { "Graphite", "#64748B" }
        };

        static bool? darkCache; static DateTime darkAt;
        public static bool Dark(Settings s)
        {
            if (string.Equals(s.Theme, "Dark", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s.Theme, "Light", StringComparison.OrdinalIgnoreCase)) return false;
            if (darkCache == null || (DateTime.UtcNow - darkAt).TotalSeconds > 2)
            {
                bool dark = false;
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    {
                        object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                        if (v is int) dark = (int)v == 0;
                    }
                }
                catch { }
                darkCache = dark; darkAt = DateTime.UtcNow;
            }
            return darkCache.Value;
        }

        static Color accentCache = Color.Empty; static DateTime accentAt;
        public static Color Accent(Settings s, string groupColor)
        {
            Color c;
            if (TryParse(groupColor, out c)) return c;
            if (TryParse(s.Accent, out c)) return c;
            if (accentCache != Color.Empty && (DateTime.UtcNow - accentAt).TotalSeconds < 2) return accentCache;
            accentCache = SystemAccent();
            accentAt = DateTime.UtcNow;
            return accentCache;
        }

        static Color SystemAccent()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    object v = k == null ? null : k.GetValue("AccentColor");
                    if (v is int)
                    {
                        int abgr = (int)v;
                        return Color.FromArgb(255, abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
                    }
                }
            }
            catch { }
            return Color.FromArgb(0x3B, 0x82, 0xF6);
        }

        public static bool TryParse(string hex, out Color c)
        {
            c = Color.Empty;
            hex = (hex ?? "").Trim().TrimStart('#');
            int v;
            if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromArgb(255, (v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
            return true;
        }

        public static bool Light(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0 > 0.66; }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Puts a drawn bitmap on a layered window at a screen position (per-pixel transparency).
        public static void Present(IntPtr hwnd, Bitmap bmp, Point at) { Present(hwnd, bmp, at, 255); }

        public static void Present(IntPtr hwnd, Bitmap bmp, Point at, byte alpha)
        {
            IntPtr screen = N.GetDC(IntPtr.Zero), mem = N.CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0));
                old = N.SelectObject(mem, hb);
                var size = new N.SIZE(); size.cx = bmp.Width; size.cy = bmp.Height;
                var src = new N.POINT();
                var dst = new N.POINT(); dst.X = at.X; dst.Y = at.Y;
                var blend = new N.BLENDFUNCTION(); blend.BlendOp = 0; blend.SourceConstantAlpha = alpha; blend.AlphaFormat = 1;
                N.UpdateLayeredWindow(hwnd, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
            }
            finally
            {
                if (old != IntPtr.Zero) N.SelectObject(mem, old);
                if (hb != IntPtr.Zero) N.DeleteObject(hb);
                N.DeleteDC(mem);
                N.ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }

    // ======================================================================
    // A group of windows shown as tabs
    // ======================================================================

    // ======================================================================
    // One taskbar button per group
    // ======================================================================
    //
    // Every window in a group gets the same AppUserModelID, which Windows uses to decide which taskbar button a
    // window belongs to. Only the tab in front is ever shown, so the group has one button that stays put while
    // you switch tabs. The button gets a small badge with the number of tabs, and its right-click menu (a jump
    // list kept for that ID) lists the tabs plus Ungroup, Save group and Close all tabs. Taking a window out of
    // its group gives it back the ID it had before.

    static class Taskbar
    {
        public const string Prefix = "Oyster.WindowTabs.";
        public static bool Ours(string id) { return id != null && id.StartsWith(Prefix, StringComparison.Ordinal); }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct PropKey
        {
            public Guid Fmt; public int Pid;
            public PropKey(Guid g, int p) { Fmt = g; Pid = p; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PropVar
        {
            public ushort vt; ushort r1, r2, r3; public IntPtr p; public IntPtr p2;
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint c);
            [PreserveSig] int GetAt(uint i, out PropKey k);
            [PreserveSig] int GetValue(ref PropKey k, out PropVar v);
            [PreserveSig] int SetValue(ref PropKey k, ref PropVar v);
            [PreserveSig] int Commit();
        }

        [ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IObjectArray
        {
            [PreserveSig] int GetCount(out uint c);
            [PreserveSig] int GetAt(uint i, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object o);
        }

        [ComImport, Guid("5632B1A4-E38A-400A-928A-D4CD63230295"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IObjectCollection
        {
            [PreserveSig] int GetCount(out uint c);
            [PreserveSig] int GetAt(uint i, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object o);
            [PreserveSig] int AddObject([MarshalAs(UnmanagedType.Interface)] object o);
            [PreserveSig] int AddFromArray(IObjectArray a);
            [PreserveSig] int RemoveObjectAt(uint i);
            [PreserveSig] int Clear();
        }

        [ComImport, Guid("6332DEBF-87B5-4670-90C0-5E57B408A49E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ICustomDestinationList
        {
            [PreserveSig] int SetAppID([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int BeginList(out uint minSlots, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object removed);
            [PreserveSig] int AppendCategory([MarshalAs(UnmanagedType.LPWStr)] string name, IObjectArray items);
            [PreserveSig] int AppendKnownCategory(int cat);
            [PreserveSig] int AddUserTasks(IObjectArray tasks);
            [PreserveSig] int CommitList();
            [PreserveSig] int GetRemovedDestinations(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object o);
            [PreserveSig] int DeleteList([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int AbortList();
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellLinkW
        {
            [PreserveSig] int GetPath(IntPtr file, int cch, IntPtr fd, int flags);
            [PreserveSig] int GetIDList(out IntPtr pidl);
            [PreserveSig] int SetIDList(IntPtr pidl);
            [PreserveSig] int GetDescription(IntPtr name, int cch);
            [PreserveSig] int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            [PreserveSig] int GetWorkingDirectory(IntPtr dir, int cch);
            [PreserveSig] int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            [PreserveSig] int GetArguments(IntPtr args, int cch);
            [PreserveSig] int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            [PreserveSig] int GetHotkey(out short key);
            [PreserveSig] int SetHotkey(short key);
            [PreserveSig] int GetShowCmd(out int cmd);
            [PreserveSig] int SetShowCmd(int cmd);
            [PreserveSig] int GetIconLocation(IntPtr path, int cch, out int index);
            [PreserveSig] int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            [PreserveSig] int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
            [PreserveSig] int Resolve(IntPtr hwnd, int flags);
            [PreserveSig] int SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        [ComImport, Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ITaskbarList3
        {
            [PreserveSig] int HrInit();
            [PreserveSig] int AddTab(IntPtr h);
            [PreserveSig] int DeleteTab(IntPtr h);
            [PreserveSig] int ActivateTab(IntPtr h);
            [PreserveSig] int SetActiveAlt(IntPtr h);
            [PreserveSig] int MarkFullscreenWindow(IntPtr h, bool full);
            [PreserveSig] int SetProgressValue(IntPtr h, ulong done, ulong total);
            [PreserveSig] int SetProgressState(IntPtr h, int flags);
            [PreserveSig] int RegisterTab(IntPtr tab, IntPtr main);
            [PreserveSig] int UnregisterTab(IntPtr tab);
            [PreserveSig] int SetTabOrder(IntPtr tab, IntPtr before);
            [PreserveSig] int SetTabActive(IntPtr tab, IntPtr main, int reserved);
            [PreserveSig] int ThumbBarAddButtons(IntPtr h, uint n, IntPtr buttons);
            [PreserveSig] int ThumbBarUpdateButtons(IntPtr h, uint n, IntPtr buttons);
            [PreserveSig] int ThumbBarSetImageList(IntPtr h, IntPtr list);
            [PreserveSig] int SetOverlayIcon(IntPtr h, IntPtr icon, [MarshalAs(UnmanagedType.LPWStr)] string description);
            [PreserveSig] int SetThumbnailTooltip(IntPtr h, [MarshalAs(UnmanagedType.LPWStr)] string tip);
            [PreserveSig] int SetThumbnailClip(IntPtr h, IntPtr clip);
        }

        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVar v);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        static readonly Guid AppModel = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        static PropKey KeyId = new PropKey(AppModel, 5);
        static PropKey KeyNoPin = new PropKey(AppModel, 9);
        static PropKey KeySeparator = new PropKey(AppModel, 6);
        static PropKey KeyTitle = new PropKey(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2);
        static Guid IidStore = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
        static Guid IidArray = new Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9");

        static void Release(object o) { try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch { } }

        // The window's own AppUserModelID, or null if it has none (or Windows won't say).
        public static string GetId(IntPtr h)
        {
            IPropertyStore st = null;
            try
            {
                if (SHGetPropertyStoreForWindow(h, ref IidStore, out st) != 0 || st == null) return null;
                PropVar v;
                if (st.GetValue(ref KeyId, out v) != 0) return null;
                string id = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null;
                PropVariantClear(ref v);
                return id;
            }
            catch { return null; }
            finally { Release(st); }
        }

        // Sets (or with null, removes) the window's AppUserModelID. Group IDs also can't be pinned.
        public static bool SetId(IntPtr h, string id)
        {
            IPropertyStore st = null;
            try
            {
                if (SHGetPropertyStoreForWindow(h, ref IidStore, out st) != 0 || st == null) return false;
                bool ours = Ours(id);
                var pin = new PropVar();
                if (ours) { pin.vt = 11; pin.p = new IntPtr(0xFFFF); }
                st.SetValue(ref KeyNoPin, ref pin);
                var v = new PropVar();
                if (id != null) { v.vt = 31; v.p = Marshal.StringToCoTaskMemUni(id); }
                int hr = st.SetValue(ref KeyId, ref v);
                if (id != null) PropVariantClear(ref v);
                st.Commit();
                return hr == 0;
            }
            catch { return false; }
            finally { Release(st); }
        }

        static PropKey KeyRelaunchCmd = new PropKey(AppModel, 2);
        static PropKey KeyRelaunchIcon = new PropKey(AppModel, 3);
        static PropKey KeyRelaunchName = new PropKey(AppModel, 4);

        // What a window says about relaunching it: command, display name and icon. Explorer draws that icon on the
        // window's taskbar button and then keeps it there, whichever window is in front, so a window in a group
        // has these taken off and given back when it leaves (browsers like Edge set them on every window).
        public static string[] GetRelaunch(IntPtr h)
        {
            IPropertyStore st = null;
            var r = new string[3];
            try
            {
                if (SHGetPropertyStoreForWindow(h, ref IidStore, out st) != 0 || st == null) return r;
                var keys = new[] { KeyRelaunchCmd, KeyRelaunchName, KeyRelaunchIcon };
                for (int i = 0; i < 3; i++)
                {
                    PropVar v;
                    if (st.GetValue(ref keys[i], out v) != 0) continue;
                    if (v.vt == 31) r[i] = Marshal.PtrToStringUni(v.p);
                    PropVariantClear(ref v);
                }
            }
            catch { }
            finally { Release(st); }
            return r;
        }

        public static bool SetRelaunch(IntPtr h, string[] vals)
        {
            IPropertyStore st = null;
            try
            {
                if (SHGetPropertyStoreForWindow(h, ref IidStore, out st) != 0 || st == null) return false;
                var keys = new[] { KeyRelaunchCmd, KeyRelaunchName, KeyRelaunchIcon };
                for (int i = 0; i < 3; i++)
                {
                    var v = new PropVar();
                    if (vals[i] != null) { v.vt = 31; v.p = Marshal.StringToCoTaskMemUni(vals[i]); }
                    st.SetValue(ref keys[i], ref v);
                    if (vals[i] != null) PropVariantClear(ref v);
                }
                return st.Commit() == 0;
            }
            catch { return false; }
            finally { Release(st); }
        }

        static ITaskbarList3 list;
        static bool listFailed;

        static ITaskbarList3 List()
        {
            if (list != null || listFailed) return list;
            try
            {
                var o = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11D0-958A-006097C9A090")));
                list = (ITaskbarList3)o;
                list.HrInit();
            }
            catch { listFailed = true; list = null; }
            return list;
        }

        public static ITaskbarList3 ListForTabs() { return List(); }

        // Puts a small badge with the number of tabs on the window's taskbar button (count 0 clears it).
        public static int BadgeSize = 1; // 0 small, 1 medium, 2 large (from settings)

        // Whether the taskbar is dark (Windows' "default app mode" for the system, not for apps). Checked now and then.
        static bool darkBar; static DateTime darkAt;
        public static bool? ForceDark; // self-test pictures
        public static bool DarkTaskbar()
        {
            if (ForceDark.HasValue) return ForceDark.Value;
            if ((DateTime.UtcNow - darkAt).TotalSeconds < 3) return darkBar;
            darkAt = DateTime.UtcNow;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    darkBar = v is int ? (int)v == 0 : true;
                }
            }
            catch { darkBar = true; }
            return darkBar;
        }

        // What the badge would look like now, so it's only redrawn when that changes.
        public static string BadgeLook() { return BadgeSize + (DarkTaskbar() ? "d" : "l") + (BadgeIcons ? "i" : "n"); }

        // Whether the badge shows the other tabs' app icons (from settings); the number is the fallback.
        public static bool BadgeIcons = true;

        public static void Badge(IntPtr h, int count, Color accent) { Badge(h, count, accent, null); }

        // others: the icons of the other tabs, the next one first (null entries for tabs without an icon).
        public static void Badge(IntPtr h, int count, Color accent, IList<Bitmap> others)
        {
            var l = List();
            if (l == null) return;
            if (count <= 0) { try { l.SetOverlayIcon(h, IntPtr.Zero, null); } catch { } return; }
            IntPtr icon = IntPtr.Zero;
            try
            {
                // Drawn at the exact size Windows shows badges (a small icon at the taskbar's scaling), so it stays sharp.
                double sc = 1;
                try { IntPtr tray = N.FindWindow("Shell_TrayWnd", null); uint d = tray == IntPtr.Zero ? 0 : N.GetDpiForWindow(tray); if (d > 0) sc = d / 96.0; } catch { }
                int px = Math.Max(16, (int)Math.Round(16 * sc));
                using (var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        if (!DrawIcons(g, px, count, others)) DrawBadge(g, px, count, accent);
                    }
                    icon = bmp.GetHicon();
                }
                l.SetOverlayIcon(h, icon, count + " tabs");
            }
            catch { }
            finally { if (icon != IntPtr.Zero) DestroyIcon(icon); }
        }

        // A picture of the badge on a stand-in app icon, as on the taskbar (self-test).
        public static Bitmap Sample(int px, int count) { return Sample(px, count, null); }

        public static Bitmap Sample(int px, int count, IList<Bitmap> others)
        {
            int icon = px * 2, pad = px / 2;
            var b = new Bitmap(icon + pad * 2, icon + pad * 2, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(DarkTaskbar() ? Color.FromArgb(32, 32, 32) : Color.FromArgb(238, 238, 238));
                using (var br = new SolidBrush(Color.FromArgb(40, 90, 160))) g.FillEllipse(br, pad, pad, icon, icon);
                using (var br = new SolidBrush(Color.FromArgb(230, 120, 40))) g.FillEllipse(br, pad + icon / 4, pad + icon / 4, icon / 2, icon / 2);
                var st = g.Save();
                g.TranslateTransform(pad + icon - px + px / 8f, pad + icon - px + px / 8f);
                if (!DrawIcons(g, px, count, others)) DrawBadge(g, px, count, Color.Empty);
                g.Restore(st);
            }
            return b;
        }

        // Oyster: a disc in the Oyster Toolkit icon's own colours (teal into blue) with a white number, the way
        // Phone Link's badge matches its icon. Graphite (a grey disc) is kept for comparison pictures.
        public static string BadgeStyle = "Oyster";

        static void DrawBadge(Graphics g, int px, int count, Color accent)
        {
            float u = px / 16f;
            if (BadgeStyle == "Dot")
            {
                float dd = 7f * u, od = px - dd - 1f * u;
                using (var b = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillEllipse(b, od - 0.5f * u, od, dd + u, dd + u);
                g.FillEllipse(Brushes.White, od - 0.3f * u, od - 0.3f * u, dd + 0.6f * u, dd + 0.6f * u);
                using (var b = new SolidBrush(accent.IsEmpty ? Color.FromArgb(0, 120, 212) : accent)) g.FillEllipse(b, od + 0.9f * u, od + 0.9f * u, dd - 1.8f * u, dd - 1.8f * u);
                return;
            }
            if (BadgeStyle == "Stacked")
            {
                int n = Math.Min(3, Math.Max(2, count));
                float w = 9f * u, hh = 7f * u, step = 2f * u;
                for (int i = n - 1; i >= 0; i--)
                {
                    float x = px - w - 0.5f * u - (n - 1 - i) * step, y = px - hh - 0.5f * u - (n - 1 - i) * step;
                    using (var p = RoundRect(new RectangleF(x, y, w, hh), 1.8f * u))
                    {
                        var st = g.Save(); g.TranslateTransform(0, 0.5f * u);
                        using (var sh = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) g.FillPath(sh, p);
                        g.Restore(st);
                        using (var b = new SolidBrush(i == 0 ? Color.FromArgb(250, 252, 252, 253) : Color.FromArgb(235, 225, 225, 230))) g.FillPath(b, p);
                        using (var pen = new Pen(Color.FromArgb(70, 0, 0, 0), 0.6f * u)) g.DrawPath(pen, p);
                        if (i == 0) using (var b = new SolidBrush(accent.IsEmpty ? Color.FromArgb(0, 120, 212) : accent)) g.FillRectangle(b, x + 1.6f * u, y + 1.4f * u, w - 3.2f * u, 1.2f * u);
                    }
                }
                return;
            }
            if (BadgeStyle == "Oyster") { DrawOyster(g, px, count); return; }
            // Graphite. Windows gives a badge one small-icon square in the corner of the button, so "bigger" means
            // filling more of that square. On a dark taskbar the disc turns light with a dark number, so it stands out
            // against the bar and against dark app icons; on a light taskbar it stays dark with a white number.
            bool light = BadgeStyle == "Frosted" || DarkTaskbar();
            float d = (BadgeSize <= 0 ? 12.5f : BadgeSize == 1 ? 14.5f : 15.6f) * u;
            float o = px - d - (px - d) / 2f * (BadgeSize >= 2 ? 1f : 0.25f);
            if (o < 0) o = 0;
            // A soft shadow ring that keeps the disc apart from the app icon under it.
            using (var b = new SolidBrush(Color.FromArgb(light ? 120 : 90, 0, 0, 0))) g.FillEllipse(b, o - 0.4f * u, o - 0.1f * u, d + 0.8f * u, d + 0.8f * u);
            using (var b = new SolidBrush(light ? Color.FromArgb(255, 248, 248, 250) : Color.FromArgb(245, 50, 50, 54))) g.FillEllipse(b, o, o, d, d);
            using (var pen = new Pen(light ? Color.FromArgb(70, 0, 0, 0) : Color.FromArgb(80, 255, 255, 255), 0.7f * u))
                g.DrawEllipse(pen, o + 0.35f * u, o + 0.35f * u, d - 0.7f * u, d - 0.7f * u);
            string s = count > 9 ? "9+" : count.ToString(CultureInfo.InvariantCulture);
            using (var path = new GraphicsPath())
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                float em = d * (count > 9 ? 0.58f : 0.74f);
                path.AddString(s, new FontFamily("Segoe UI"), (int)FontStyle.Bold, em, new RectangleF(o, o + 0.03f * d, d, d), sf);
                using (var b = new SolidBrush(light ? Color.FromArgb(28, 28, 32) : Color.White)) g.FillPath(b, path);
            }
        }

        // Disc size and spot, shared by the badge styles. Windows gives a badge one small-icon square in the corner of
        // the button, so "bigger" means filling more of that square.
        static void BadgeDisc(int px, out float d, out float o)
        {
            float u = px / 16f;
            d = (BadgeSize <= 0 ? 12.5f : BadgeSize == 1 ? 14.5f : 15.6f) * u;
            o = px - d - (px - d) / 2f * (BadgeSize >= 2 ? 1f : 0.25f);
            if (o < 0) o = 0;
        }

        static readonly Color OysterTeal = Color.FromArgb(0x1F, 0xA2, 0xC4), OysterBlue = Color.FromArgb(0x24, 0x59, 0xE0), OysterLight = Color.FromArgb(0x86, 0xD9, 0xEA);

        static void DrawOyster(Graphics g, int px, int count)
        {
            float u = px / 16f, d, o;
            BadgeDisc(px, out d, out o);
            bool dark = DarkTaskbar();
            // A thin ring in the taskbar's own colour keeps the disc apart from the app icon under it (like Windows' badges).
            using (var b = new SolidBrush(dark ? Color.FromArgb(200, 28, 28, 30) : Color.FromArgb(220, 250, 250, 252)))
                g.FillEllipse(b, o - 0.6f * u, o - 0.6f * u, d + 1.2f * u, d + 1.2f * u);
            var r = new RectangleF(o, o, d, d);
            using (var b = new LinearGradientBrush(new RectangleF(o - 0.5f, o - 0.5f, d + 1, d + 1), OysterTeal, OysterBlue, 45f)) g.FillEllipse(b, r);
            // A soft light edge on the top, as on the icon's lighter shell.
            using (var pen = new Pen(Color.FromArgb(dark ? 110 : 90, OysterLight), 0.7f * u))
                g.DrawArc(pen, o + 0.4f * u, o + 0.4f * u, d - 0.8f * u, d - 0.8f * u, 200, 140);
            string s = count > 9 ? "9+" : count.ToString(CultureInfo.InvariantCulture);
            using (var path = new GraphicsPath())
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                float em = d * (count > 9 ? 0.58f : 0.74f);
                path.AddString(s, new FontFamily("Segoe UI"), (int)FontStyle.Bold, em, new RectangleF(o, o + 0.03f * d, d, d), sf);
                g.FillPath(Brushes.White, path);
            }
        }

        // App icons instead of a number. Two tabs: the other app's icon, filling the whole badge square (a little bigger
        // than the number's disc). More tabs: the next two apps stacked like cards, the next one in front, so the badge
        // says "several" without a number too small to read. Each icon wears a thin ring in the taskbar's colour, the
        // way Windows cuts its own badges out of the app icon under them. False when there's no icon to show.
        static bool DrawIcons(Graphics g, int px, int count, IList<Bitmap> others)
        {
            if (!BadgeIcons || others == null || others.Count == 0 || others[0] == null) return false;
            float u = px / 16f;
            Color ring = DarkTaskbar() ? Color.FromArgb(235, 28, 28, 30) : Color.FromArgb(240, 250, 250, 252);
            var ip = g.InterpolationMode; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            try
            {
                if (count <= 2 || others.Count < 2 || others[1] == null)
                {
                    // Nudged up and right so the ring has room where it meets the app icon (bottom left); on the open
                    // sides it may run off the square, where it would only sit on the taskbar anyway.
                    Ringed(g, others[0], new RectangleF(0.6f * u, 0, 15.4f * u, 15.4f * u), ring, 1.1f * u);
                    return true;
                }
                float n = 12f * u;
                Ringed(g, others[1], new RectangleF(px - n, 0, n, n), ring, 1f * u);
                Ringed(g, others[0], new RectangleF(0.4f * u, px - n - 0.4f * u, n, n), ring, 1f * u);
                return true;
            }
            catch { return false; }
            finally { g.InterpolationMode = ip; }
        }

        // Draws an icon into r, its see-through margins trimmed so the drawing itself fills r, on a ring of colour c.
        static void Ringed(Graphics g, Bitmap icon, RectangleF r, Color c, float ringW)
        {
            Rectangle src = Ink(icon);
            // Keep it square around the drawing, so wide or tall icons aren't stretched.
            int side = Math.Max(src.Width, src.Height);
            side = Math.Min(side, Math.Min(icon.Width, icon.Height));
            int sx = Math.Max(0, Math.Min(icon.Width - side, src.X + src.Width / 2 - side / 2));
            int sy = Math.Max(0, Math.Min(icon.Height - side, src.Y + src.Height / 2 - side / 2));
            src = new Rectangle(sx, sy, side, side);
            using (var ia = new ImageAttributes())
            {
                var cm = new ColorMatrix(new float[][] {
                    new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, c.A / 255f, 0 },
                    new float[] { c.R / 255f, c.G / 255f, c.B / 255f, 0, 1 } });
                ia.SetColorMatrix(cm);
                // The icon's outline in colour c, drawn around it in a circle of small steps: a ring that follows its shape.
                for (int k = 0; k < 16; k++)
                {
                    double a = k * Math.PI / 8;
                    var d = new RectangleF(r.X + (float)Math.Cos(a) * ringW, r.Y + (float)Math.Sin(a) * ringW, r.Width, r.Height);
                    g.DrawImage(icon, new[] { d.Location, new PointF(d.Right, d.Top), new PointF(d.Left, d.Bottom) }, src, GraphicsUnit.Pixel, ia);
                }
            }
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY); // no grey fringe at the edges when scaled
                g.DrawImage(icon, new[] { r.Location, new PointF(r.Right, r.Top), new PointF(r.Left, r.Bottom) }, src, GraphicsUnit.Pixel, ia);
            }
        }

        // The part of an icon that isn't see-through (the whole icon if it's empty).
        static Rectangle Ink(Bitmap b)
        {
            int x0 = b.Width, y0 = b.Height, x1 = -1, y1 = -1;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (b.GetPixel(x, y).A > 24) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            if (x1 < 0) return new Rectangle(0, 0, b.Width, b.Height);
            return Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1);
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float dd = rad * 2;
            p.AddArc(r.X, r.Y, dd, dd, 180, 90); p.AddArc(r.Right - dd, r.Y, dd, dd, 270, 90);
            p.AddArc(r.Right - dd, r.Bottom - dd, dd, dd, 0, 90); p.AddArc(r.X, r.Bottom - dd, dd, dd, 90, 90);
            p.CloseFigure(); return p;
        }

        public struct Item
        {
            public string Title, Args, Icon; public int IconIndex; public bool Separator;
            public object Link;  // an app's own menu item, used as it is
            public int Prio;     // which items stay when there are too many (lower first, see AppJumps.Fit)
            public string Key;   // what it does, to tell items apart
        }

        static object Link(string exe, Item it)
        {
            if (it.Link != null) return it.Link;
            var link = (IShellLinkW)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
            var store = (IPropertyStore)link;
            if (it.Separator)
            {
                var sep = new PropVar(); sep.vt = 11; sep.p = new IntPtr(0xFFFF);
                store.SetValue(ref KeySeparator, ref sep);
            }
            else
            {
                link.SetPath(exe);
                link.SetArguments(it.Args);
                link.SetIconLocation(string.IsNullOrEmpty(it.Icon) ? exe : it.Icon, it.IconIndex);
                var t = new PropVar(); t.vt = 31; t.p = Marshal.StringToCoTaskMemUni(it.Title);
                store.SetValue(ref KeyTitle, ref t);
                PropVariantClear(ref t);
            }
            store.Commit();
            return link;
        }

        // Replaces the right-click menu of the taskbar button for "id" with these items (under Tasks), after a
        // section for each app in "apps".
        public static bool SetMenu(string id, string exe, List<Item> items) { return SetMenu(id, exe, items, null); }
        public static bool SetMenu(string id, string exe, List<Item> items, List<AppJumps.Section> apps)
        {
            ICustomDestinationList dl = null;
            IObjectCollection col = null;
            try
            {
                dl = (ICustomDestinationList)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("77F10CF0-3DB5-4966-B520-B7C54FD35ED6")));
                if (dl.SetAppID(id) != 0) return false;
                uint slots; object removed;
                if (dl.BeginList(out slots, ref IidArray, out removed) != 0) return false;
                Release(removed);
                if (apps != null && apps.Count > 0)
                {
                    var fit = AppJumps.Fit(apps, (int)slots);
                    for (int k = 0; k < apps.Count; k++)
                    {
                        if (fit[k].Count == 0) continue;
                        IObjectCollection cc = null;
                        try
                        {
                            cc = (IObjectCollection)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("2D3468C1-36A7-43B6-AC24-D3F02FD9607A")));
                            foreach (var it in fit[k]) cc.AddObject(Link(exe, it));
                            int hr = dl.AppendCategory(apps[k].Name, (IObjectArray)cc);
                            if (hr != 0) Program.Log("Couldn't add " + apps[k].Name + "'s items to a group's taskbar menu (0x" + hr.ToString("X8") + ")");
                        }
                        catch (Exception ex) { Program.Log("Couldn't add " + apps[k].Name + "'s items to a group's taskbar menu: " + ex.Message); }
                        finally { Release(cc); }
                    }
                    LastSlots = (int)slots;
                }
                col = (IObjectCollection)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("2D3468C1-36A7-43B6-AC24-D3F02FD9607A")));
                foreach (var it in items) col.AddObject(Link(exe, it));
                if (dl.AddUserTasks((IObjectArray)col) != 0) { dl.AbortList(); return false; }
                return dl.CommitList() == 0;
            }
            catch { try { if (dl != null) dl.AbortList(); } catch { } return false; }
            finally { Release(col); Release(dl); }
        }

        public static int LastSlots; // how many items Windows said the last menu's sections can show

        public static void DropMenu(string id)
        {
            ICustomDestinationList dl = null;
            try
            {
                dl = (ICustomDestinationList)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("77F10CF0-3DB5-4966-B520-B7C54FD35ED6")));
                dl.DeleteList(id);
            }
            catch { }
            finally { Release(dl); }
        }
    }

    // ======================================================================
    // Each grouped app's own items in the group's taskbar menu
    // ======================================================================
    //
    // Right-clicking an app's taskbar button shows that app's jump list: its pinned and recent items, its own
    // sections (Teams' status, a browser's recently closed tabs) and its tasks (New window). Windows keeps each
    // list under the app's taskbar ID, and grouped windows carry the group's ID instead, so the group's menu gets
    // one section per app, named after it, with what that app's own menu would show. Explorer reads the lists
    // through interfaces Windows doesn't document (the same ones Open-Shell and other taskbars use); if they
    // ever change, the group's menu simply goes back to tabs, Ungroup and Save group.
    //
    // The items are the app's own shortcuts, so picking one runs the app just as its own menu would. Store apps
    // (like the new Teams) are started through Windows' app activation with the item's arguments, by a copy of
    // this program the menu starts (--jump). An item that changes, like Teams' status, shows what the app last
    // saved, the same as on its own button.

    static class AppJumps
    {
        [ComImport, Guid("DE25675A-72DE-44B4-9373-05170450C140"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationResolver
        {
            [PreserveSig] int GetAppIDForShortcut(IntPtr item, out IntPtr id);
            [PreserveSig] int GetAppIDForShortcutObject(IntPtr link, IntPtr item, out IntPtr id);
            [PreserveSig] int GetAppIDForWindow(IntPtr h, out IntPtr id, out int noPin, out int explicitId, out int shortcut);
            [PreserveSig] int GetAppIDForProcess(uint pid, out IntPtr id, out int noPin, out int explicitId, out int shortcut);
        }

        // What Explorer reads the lists apps write with ICustomDestinationList through (Windows 10 1511 and later).
        [ComImport, Guid("507101CD-F6AD-46C8-8E20-EEB9E6BAC47F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IInternalCustomDestinationList
        {
            [PreserveSig] int SetMinItems(uint n);
            [PreserveSig] int SetApplicationID([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int GetSlotCount(out uint n);
            [PreserveSig] int GetCategoryCount(out uint n);
            [PreserveSig] int GetCategory(uint i, int flags, IntPtr cat);
            [PreserveSig] int DeleteCategory(uint i, int permanently);
            [PreserveSig] int EnumerateCategoryDestinations(uint i, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object o);
        }

        // The pinned, recent and frequent items Windows keeps for each app.
        [ComImport, Guid("E9C5EF8D-FD41-4F72-BA87-EB03BAD5817C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAutomaticDestinationList
        {
            [PreserveSig] int Initialize([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr lnk, IntPtr reserved);
            [PreserveSig] int HasList(out int has);
            [PreserveSig] int GetList(int type, int max, int flags, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object o);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr bc, ref Guid bhid, ref Guid riid, out IntPtr o);
            [PreserveSig] int GetParent(out IntPtr parent);
            [PreserveSig] int GetDisplayName(uint sigdn, out IntPtr name);
        }

        [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationActivationManager
        {
            [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId, [MarshalAs(UnmanagedType.LPWStr)] string args, int options, out uint pid);
        }

        [DllImport("shell32.dll")] static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object o, out IntPtr pidl);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemInKnownFolder(ref Guid folder, uint flags, string name, ref Guid riid, out IShellItem item);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string src, StringBuilder outBuf, int cch, IntPtr reserved);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Taskbar.PropVar v);

        static readonly Guid ClsidResolver = new Guid("660B90C8-73A9-4B58-8CAE-355B7F55341B");
        static readonly Guid ClsidCustom = new Guid("77F10CF0-3DB5-4966-B520-B7C54FD35ED6");
        static readonly Guid ClsidAuto = new Guid("F0AE1542-F497-484B-A175-A20DB09144BA");
        static readonly Guid ClsidLink = new Guid("00021401-0000-0000-C000-000000000046");
        static readonly Guid ClsidActivation = new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C");
        static Guid IidArray = new Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9");
        static Guid IidItem = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        static Guid AppsFolder = new Guid("1E87508D-89C2-42F0-8A7E-645A0F50CA58");
        static readonly Guid AppModel = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        static Taskbar.PropKey KeyTitle = new Taskbar.PropKey(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2);
        static Taskbar.PropKey KeyId = new Taskbar.PropKey(AppModel, 5);
        static Taskbar.PropKey KeySeparator = new Taskbar.PropKey(AppModel, 6);
        static Taskbar.PropKey KeyActivation = new Taskbar.PropKey(AppModel, 20);

        public static int Unnamed; // items left out because they had no name (for the log)
        public static bool NoFit; // the self-test turns the fitting off once, to see what Explorer does with too many

        // One grouped app: its name and the items its own menu shows, in the order it shows them.
        public class Section
        {
            public string AppId, Name;
            public readonly List<Taskbar.Item> Items = new List<Taskbar.Item>();
            public string Print = ""; // what it shows, to tell when that changed
        }

        static void Release(object o) { try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch { } }

        static string TakeString(IntPtr p)
        {
            if (p == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(p); } finally { CoTaskMemFree(p); }
        }

        static string Indirect(string s)
        {
            if (string.IsNullOrEmpty(s) || s[0] != '@') return s;
            var sb = new StringBuilder(1024);
            return SHLoadIndirectString(s, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : s;
        }

        // A Store app's ID looks like Family_publisherhash!App.
        public static bool Packaged(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            int bang = id.IndexOf('!');
            if (bang <= 0) return false;
            int us = id.LastIndexOf('_', bang);
            return us > 0 && bang - us - 1 == 13;
        }

        static IApplicationResolver resolver;
        static bool resolverFailed;

        // The taskbar ID Windows gives a process's windows when they don't set their own: the app's Store ID, the
        // ID the program set for itself, or one made from where the program lives.
        public static string ProcessAppId(int pid)
        {
            if (pid <= 0 || resolverFailed) return null;
            try
            {
                if (resolver == null) resolver = (IApplicationResolver)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidResolver));
                IntPtr p; int a, b, c;
                if (resolver.GetAppIDForProcess((uint)pid, out p, out a, out b, out c) != 0) return null;
                return TakeString(p);
            }
            catch (Exception ex) { resolverFailed = true; Program.Log("Couldn't ask Windows for apps' taskbar IDs: " + ex.Message); return null; }
        }

        // The app's name as the Start menu shows it, or null.
        public static string DisplayName(string appId)
        {
            IShellItem it = null;
            try
            {
                if (SHCreateItemInKnownFolder(ref AppsFolder, 0, appId, ref IidItem, out it) != 0 || it == null) return null;
                IntPtr p;
                if (it.GetDisplayName(0, out p) != 0) return null;
                string s = TakeString(p);
                return string.IsNullOrEmpty(s) || s == appId ? null : s;
            }
            catch { return null; }
            finally { Release(it); }
        }

        static string Prop(Taskbar.IPropertyStore st, Taskbar.PropKey k)
        {
            Taskbar.PropVar v;
            if (st == null || st.GetValue(ref k, out v) != 0) return null;
            // a string, whichever way it was stored (VT_LPWSTR or VT_BSTR)
            string s = (v.vt == 31 || v.vt == 8) && v.p != IntPtr.Zero ? Marshal.PtrToStringUni(v.p) : null;
            PropVariantClear(ref v);
            return string.IsNullOrEmpty(s) ? null : s;
        }

        // Where Store apps' lists keep an item's name and its picture (ms-appx:/// or ms-appdata:///local/).
        static Taskbar.PropKey KeyStoreName = new Taskbar.PropKey(AppModel, 27);
        static Taskbar.PropKey KeyStoreLogo = new Taskbar.PropKey(AppModel, 29);
        static Taskbar.PropKey KeyName = new Taskbar.PropKey(new Guid("B725F130-47EF-101A-A5F1-02608C9EEBAC"), 10); // System.ItemNameDisplay

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr names, ref uint bufLen, IntPtr buf);
        static readonly Dictionary<string, string> packages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // The installed package's full name for a Store app ID (Family_hash!App), or null.
        static string PackageOf(string appId)
        {
            if (!Packaged(appId)) return null;
            string fam = appId.Substring(0, appId.IndexOf('!'));
            string full;
            if (packages.TryGetValue(fam, out full)) return full;
            full = null;
            try
            {
                uint count = 0, len = 0;
                GetPackagesByPackageFamily(fam, ref count, IntPtr.Zero, ref len, IntPtr.Zero);
                if (count > 0 && len > 0)
                {
                    IntPtr names = Marshal.AllocHGlobal((int)count * IntPtr.Size), buf = Marshal.AllocHGlobal((int)len * 2);
                    try { if (GetPackagesByPackageFamily(fam, ref count, names, ref len, buf) == 0) full = Marshal.PtrToStringUni(Marshal.ReadIntPtr(names)); }
                    finally { Marshal.FreeHGlobal(names); Marshal.FreeHGlobal(buf); }
                }
            }
            catch { }
            packages[fam] = full;
            return full;
        }

        // A Store app's "ms-resource:" text in the app's own words, the way Explorer looks it up.
        static string Resource(string s, string appId)
        {
            if (string.IsNullOrEmpty(s) || !s.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) return s;
            string full = PackageOf(appId);
            if (full == null) return null;
            string name = full.Substring(0, Math.Max(0, full.IndexOf('_')));
            string rest = s.Substring(12);
            string uri;
            if (rest.StartsWith("//")) uri = s;
            else if (rest.StartsWith("/")) uri = "ms-resource://" + name + rest;
            else uri = "ms-resource://" + name + "/Resources/" + rest;
            string r = Indirect("@{" + full + "?" + uri + "}");
            return r == null || r.StartsWith("@{") ? null : r;
        }

        static bool PropBool(Taskbar.IPropertyStore st, Taskbar.PropKey k)
        {
            Taskbar.PropVar v;
            if (st == null || st.GetValue(ref k, out v) != 0) return false;
            bool on = v.vt == 11 && (v.p.ToInt64() & 0xFFFF) != 0;
            PropVariantClear(ref v);
            return on;
        }

        delegate int Getter(IntPtr buf, int cch);
        static string Text(Getter get)
        {
            IntPtr buf = Marshal.AllocCoTaskMem(2048 * 2);
            try { Marshal.WriteInt16(buf, 0); return get(buf, 2048) == 0 ? Marshal.PtrToStringUni(buf) : null; }
            catch { return null; }
            finally { Marshal.FreeCoTaskMem(buf); }
        }

        // One destination of the app's list as an item for the group's menu, or null to leave it out.
        static Taskbar.Item? ItemOf(object o, string appId, string appExe, string iconDir, int prio)
        {
            var link = o as Taskbar.IShellLinkW;
            if (link != null)
            {
                var st = o as Taskbar.IPropertyStore;
                if (PropBool(st, KeySeparator)) return null; // a section can't hold lines
                string linkId = Prop(st, KeyId), ctx = Prop(st, KeyActivation);
                string owner = Packaged(linkId) ? linkId : appId;
                // Its name: the title, else its display name or description (where Store apps' lists keep theirs).
                string title = null;
                foreach (var raw in new[] { Prop(st, KeyTitle), Prop(st, KeyStoreName), Prop(st, KeyName), Text(delegate(IntPtr b, int n) { return link.GetDescription(b, n); }) })
                {
                    string t = Resource(Indirect(raw), owner);
                    if (!string.IsNullOrEmpty(t) && !t.StartsWith("@") && !t.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) && !Packaged(t)) { title = t; break; }
                }
                string path = Text(delegate(IntPtr b, int n) { return link.GetPath(b, n, IntPtr.Zero, 0); });
                string args = Text(delegate(IntPtr b, int n) { return link.GetArguments(b, n); });
                int idx = 0;
                string icon = Text(delegate(IntPtr b, int n) { return link.GetIconLocation(b, n, out idx); });
                if (string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(path) && File.Exists(path)) title = Path.GetFileNameWithoutExtension(path);
                // No name Windows' own menu could show either: leave it out rather than show an ID.
                if (string.IsNullOrEmpty(title)) { Unnamed++; return null; }
                string store = Packaged(linkId) ? linkId : string.IsNullOrEmpty(linkId) && ctx != null && Packaged(appId) ? appId : null;
                var it = new Taskbar.Item();
                it.Title = title; it.Prio = prio;
                if (store != null)
                {
                    // A Store app's item runs through Windows' app activation, with the arguments the app gave it.
                    it.Args = "--jump " + store + " " + Convert.ToBase64String(Encoding.UTF8.GetBytes(ctx ?? args ?? ""));
                    string logo = Prop(st, KeyStoreLogo);
                    it.Icon = IconFile(!string.IsNullOrEmpty(logo) ? logo : icon, string.IsNullOrEmpty(logo) ? idx : 0, appExe, iconDir, store, out it.IconIndex);
                    it.Key = "s|" + it.Args + "|" + it.Icon;
                }
                else
                {
                    it.Link = o;
                    it.Key = "l|" + path + "|" + args + "|" + icon + "," + idx;
                }
                return it;
            }
            var si = o as IShellItem;
            if (si != null)
            {
                // A file or folder: a shortcut to it, which opens it the way double-clicking it would.
                IntPtr p, pidl;
                string name = si.GetDisplayName(0, out p) == 0 ? TakeString(p) : null;
                if (string.IsNullOrEmpty(name) || SHGetIDListFromObject(o, out pidl) != 0) return null;
                try
                {
                    string parse = si.GetDisplayName(0x80028000, out p) == 0 ? TakeString(p) : name;
                    var nl = (Taskbar.IShellLinkW)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidLink));
                    nl.SetIDList(pidl);
                    var nst = (Taskbar.IPropertyStore)nl;
                    var t = new Taskbar.PropVar(); t.vt = 31; t.p = Marshal.StringToCoTaskMemUni(name);
                    nst.SetValue(ref KeyTitle, ref t);
                    PropVariantClear(ref t);
                    nst.Commit();
                    var it = new Taskbar.Item();
                    it.Title = name; it.Prio = prio; it.Link = nl; it.Key = "f|" + parse;
                    return it;
                }
                finally { CoTaskMemFree(pidl); }
            }
            return null;
        }

        // A file the taskbar menu can take an icon from (it can't show a .png, or a Store app's ms-appx: path).
        static string IconFile(string loc, int idx, string appExe, string iconDir, string storeId, out int index)
        {
            index = idx;
            try
            {
                if (!string.IsNullOrEmpty(loc)) loc = Environment.ExpandEnvironmentVariables(loc);
                // a Store app's own data folder: %LOCALAPPDATA%\Packages\<family>\LocalState
                if (!string.IsNullOrEmpty(loc) && loc.StartsWith("ms-appdata:///local/", StringComparison.OrdinalIgnoreCase) && Packaged(storeId))
                {
                    string fam = storeId.Substring(0, storeId.IndexOf('!'));
                    loc = Scaled(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", fam, "LocalState", loc.Substring(20).Replace('/', '\\')));
                    index = 0;
                }
                if (!string.IsNullOrEmpty(loc) && loc.StartsWith("ms-appx:", StringComparison.OrdinalIgnoreCase))
                {
                    string root = PackageRoot(appExe);
                    string rel = loc.Substring(8).TrimStart('/').Replace('/', '\\');
                    if (rel.StartsWith("\\")) rel = rel.TrimStart('\\');
                    int dbl = rel.IndexOf('\\'); // ms-appx://package/path: skip the package name
                    if (loc.StartsWith("ms-appx://", StringComparison.OrdinalIgnoreCase) && !loc.StartsWith("ms-appx:///", StringComparison.OrdinalIgnoreCase) && dbl > 0) rel = rel.Substring(dbl + 1);
                    loc = root == null ? null : Scaled(Path.Combine(root, rel));
                    index = 0;
                }
                if (!string.IsNullOrEmpty(loc) && File.Exists(loc))
                {
                    string ext = Path.GetExtension(loc).ToLowerInvariant();
                    if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp") { index = 0; return Ico(loc, iconDir) ?? appExe; }
                    return loc;
                }
            }
            catch { }
            index = 0;
            return appExe;
        }

        static string PackageRoot(string exe)
        {
            try
            {
                for (string d = Path.GetDirectoryName(exe); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
                    if (File.Exists(Path.Combine(d, "AppxManifest.xml"))) return d;
            }
            catch { }
            return null;
        }

        // Store apps keep pictures in several sizes (name.scale-200.png): the biggest one there is.
        static string Scaled(string path)
        {
            if (File.Exists(path)) return path;
            try
            {
                string dir = Path.GetDirectoryName(path), stem = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
                if (!Directory.Exists(dir)) return null;
                string best = null; long size = -1;
                foreach (var f in Directory.GetFiles(dir, stem + ".*" + ext))
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    if (n.Contains("contrast-") || n.Contains("altform-lightunplated")) continue;
                    long len = new FileInfo(f).Length;
                    if (len > size) { size = len; best = f; }
                }
                return best;
            }
            catch { return null; }
        }

        // A picture made into an .ico in Window Tabs' data folder (once per picture), for the taskbar menu.
        static string Ico(string picture, string iconDir)
        {
            try
            {
                var fi = new FileInfo(picture);
                string name = "app-" + ((uint)(picture.ToLowerInvariant().GetHashCode())).ToString("x8") + "-" + fi.Length.ToString(CultureInfo.InvariantCulture) + ".ico";
                string dir = Path.Combine(iconDir, "apps");
                string path = Path.Combine(dir, name);
                if (File.Exists(path)) return path;
                Directory.CreateDirectory(dir);
                int[] sizes = { 16, 20, 24, 32, 40, 48, 64 };
                var pngs = new List<byte[]>();
                using (var src = new Bitmap(picture))
                    foreach (int px in sizes)
                        using (var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb))
                        {
                            using (var g = Graphics.FromImage(bmp))
                            {
                                g.Clear(Color.Transparent);
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                double sc = Math.Min(px / (double)src.Width, px / (double)src.Height);
                                float w = (float)(src.Width * sc), h = (float)(src.Height * sc);
                                g.DrawImage(src, (px - w) / 2, (px - h) / 2, w, h);
                            }
                            using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray()); }
                        }
                string tmp = path + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create))
                using (var w = new BinaryWriter(fs))
                {
                    w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                    int offset = 6 + 16 * sizes.Length;
                    for (int i = 0; i < sizes.Length; i++)
                    {
                        w.Write((byte)sizes[i]); w.Write((byte)sizes[i]);
                        w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                        w.Write(pngs[i].Length); w.Write(offset);
                        offset += pngs[i].Length;
                    }
                    foreach (var b in pngs) w.Write(b);
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return path;
            }
            catch { return null; }
        }

        static void Add(Section s, object array, string appId, string appExe, string iconDir, int prio, HashSet<string> skip, HashSet<string> seen)
        {
            var arr = array as Taskbar.IObjectArray;
            if (arr == null) return;
            try
            {
                uint n;
                if (arr.GetCount(out n) != 0) return;
                var iu = new Guid("00000000-0000-0000-C000-000000000046");
                for (uint i = 0; i < n; i++)
                {
                    object o;
                    if (arr.GetAt(i, ref iu, out o) != 0 || o == null) continue;
                    Taskbar.Item? it = null;
                    try { it = ItemOf(o, appId, appExe, iconDir, prio); } catch { }
                    if (it == null) { Release(o); continue; }
                    // a pinned item isn't shown again under Recent
                    if (skip != null && skip.Contains(it.Value.Key)) continue;
                    if (seen != null) seen.Add(it.Value.Key);
                    s.Items.Add(it.Value);
                    s.Print += "\n" + it.Value.Title + "|" + it.Value.Key;
                }
            }
            finally { Release(arr); }
        }

        static bool TrackDocs()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
                {
                    object v = k == null ? null : k.GetValue("Start_TrackDocs");
                    return !(v is int) || (int)v != 0;
                }
            }
            catch { return true; }
        }

        // The app's own menu: pinned items, its sections in its order (Recent or Frequent where it asked for
        // them), then its tasks, as Explorer lays them out. Null if Windows has nothing for it.
        public static Section Read(string appId, string name, string appExe, string iconDir)
        {
            if (string.IsNullOrEmpty(appId) || Taskbar.Ours(appId)) return null;
            var s = new Section();
            s.AppId = appId;
            s.Name = DisplayName(appId) ?? name;
            s.Print = s.Name;
            IInternalCustomDestinationList custom = null;
            IAutomaticDestinationList auto = null;
            try
            {
                try { custom = (IInternalCustomDestinationList)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidCustom)); if (custom.SetApplicationID(appId) != 0) { Release(custom); custom = null; } }
                catch { Release(custom); custom = null; }
                try { auto = (IAutomaticDestinationList)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidAuto)); if (auto.Initialize(appId, IntPtr.Zero, IntPtr.Zero) != 0) { Release(auto); auto = null; } }
                catch { Release(auto); auto = null; }
                if (custom == null && auto == null) return null;
                bool docs = TrackDocs();
                var pinned = new HashSet<string>();
                object o;
                if (auto != null && auto.GetList(0, 50, 1, ref IidArray, out o) == 0) Add(s, o, appId, appExe, iconDir, 2, null, pinned);
                uint cats = 0;
                if (custom != null && custom.GetCategoryCount(out cats) != 0) cats = 0;
                int tasks = -1;
                IntPtr cat = Marshal.AllocCoTaskMem(64);
                try
                {
                    for (uint i = 0; i < cats; i++)
                    {
                        for (int b = 0; b < 64; b += 4) Marshal.WriteInt32(cat, b, 0);
                        if (custom.GetCategory(i, 1, cat) != 0) continue;
                        int type = Marshal.ReadInt32(cat, 0);
                        if (type == 0)
                        {
                            // Its own name goes (the section is named after the app). A section the app calls Tasks
                            // (Store apps' lists) holds its actions, which stay first when there isn't room for all.
                            string cname = TakeString(Marshal.ReadIntPtr(cat, IntPtr.Size)) ?? "";
                            bool actions = Indirect(cname).Trim().Equals("Tasks", StringComparison.OrdinalIgnoreCase);
                            if (custom.EnumerateCategoryDestinations(i, ref IidArray, out o) == 0) Add(s, o, appId, appExe, iconDir, actions ? 0 : 1, pinned, null);
                        }
                        else if (type == 1)
                        {
                            int known = Marshal.ReadInt32(cat, IntPtr.Size); // 1 frequent, 2 recent
                            if (docs && auto != null && (known == 1 || known == 2) && auto.GetList(known == 1 ? 2 : 1, 10, 1, ref IidArray, out o) == 0) Add(s, o, appId, appExe, iconDir, 3, pinned, null);
                        }
                        else if (type == 2 && tasks < 0) tasks = (int)i;
                    }
                }
                finally { Marshal.FreeCoTaskMem(cat); }
                // No list of its own: Windows shows its recent items.
                if (cats == 0 && docs && auto != null && auto.GetList(1, 10, 1, ref IidArray, out o) == 0) Add(s, o, appId, appExe, iconDir, 3, pinned, null);
                if (tasks >= 0 && custom.EnumerateCategoryDestinations((uint)tasks, ref IidArray, out o) == 0) Add(s, o, appId, appExe, iconDir, 0, null, null);
                return s.Items.Count > 0 ? s : null;
            }
            finally { Release(custom); Release(auto); }
        }

        // Windows shows only so many items in a menu's sections (the slots; tasks don't count). With more than
        // that, each app gets its turn until they're used up, starting with its tasks, then its own sections
        // (like Teams' status), pinned items and last recent items, so no app's section is cut off entirely.
        public static List<List<Taskbar.Item>> Fit(List<Section> secs, int slots)
        {
            var outp = new List<List<Taskbar.Item>>();
            int total = 0;
            foreach (var s in secs) total += s.Items.Count;
            if (NoFit || slots <= 0 || total <= slots)
            {
                foreach (var s in secs) outp.Add(new List<Taskbar.Item>(s.Items));
                return outp;
            }
            var order = new List<List<int>>();
            var keep = new List<bool[]>();
            foreach (var s in secs)
            {
                var ix = new List<int>();
                for (int i = 0; i < s.Items.Count; i++) ix.Add(i);
                var items = s.Items;
                ix.Sort(delegate(int x, int y) { int c = items[x].Prio.CompareTo(items[y].Prio); return c != 0 ? c : x.CompareTo(y); });
                order.Add(ix);
                keep.Add(new bool[s.Items.Count]);
            }
            int left = slots;
            for (int round = 0; left > 0; round++)
            {
                bool any = false;
                for (int k = 0; k < secs.Count && left > 0; k++)
                    if (round < order[k].Count) { keep[k][order[k][round]] = true; left--; any = true; }
                if (!any) break;
            }
            for (int k = 0; k < secs.Count; k++)
            {
                var l = new List<Taskbar.Item>();
                for (int i = 0; i < secs[k].Items.Count; i++) if (keep[k][i]) l.Add(secs[k].Items[i]);
                outp.Add(l);
            }
            return outp;
        }

        // From a Store app's item in a group's menu: start the app with the item's arguments.
        public static int Run(string appId, string b64)
        {
            try
            {
                string args = string.IsNullOrEmpty(b64) ? "" : Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                var am = (IApplicationActivationManager)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidActivation));
                uint pid;
                int hr = am.ActivateApplication(appId, args, 0, out pid);
                if (hr != 0) Program.Log("Couldn't start " + appId + " from a group's menu (0x" + hr.ToString("X8") + ")");
                Release(am);
                return hr == 0 ? 0 : 1;
            }
            catch (Exception ex) { Program.Log("Couldn't start " + appId + " from a group's menu: " + ex.Message); return 1; }
        }

        // Changes to any app's list (Windows keeps them in two folders), counted so the group menus are read again.
        public static int Changes;
        static readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        public static void Watch()
        {
            if (watchers.Count > 0) return;
            string recent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Recent");
            foreach (var sub in new[] { "CustomDestinations", "AutomaticDestinations" })
            {
                try
                {
                    string d = Path.Combine(recent, sub);
                    if (!Directory.Exists(d)) continue;
                    var w = new FileSystemWatcher(d);
                    w.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                    FileSystemEventHandler bump = delegate { Interlocked.Increment(ref Changes); };
                    w.Changed += bump; w.Created += bump; w.Deleted += bump;
                    w.Renamed += delegate { Interlocked.Increment(ref Changes); };
                    w.EnableRaisingEvents = true;
                    watchers.Add(w);
                }
                catch (Exception ex) { Program.Log("Couldn't watch the apps' taskbar menus: " + ex.Message); }
            }
        }

        static string Show(Taskbar.PropVar v)
        {
            switch (v.vt)
            {
                case 0: return "(empty)";
                case 8: case 31: return v.p == IntPtr.Zero ? "(null)" : "\"" + Marshal.PtrToStringUni(v.p) + "\"";
                case 11: return (v.p.ToInt64() & 0xFFFF) != 0 ? "true" : "false";
                case 3: case 19: return ((int)v.p.ToInt64()).ToString(CultureInfo.InvariantCulture);
                case 72: try { return ((Guid)Marshal.PtrToStructure(v.p, typeof(Guid))).ToString(); } catch { return "(guid)"; }
                default: return "vt=" + v.vt;
            }
        }

        static void DumpItem(StringBuilder sb, object o)
        {
            var link = o as Taskbar.IShellLinkW;
            if (link != null)
            {
                int idx = 0;
                sb.Append("    link path=").Append(Text(delegate(IntPtr b, int n) { return link.GetPath(b, n, IntPtr.Zero, 0); }))
                  .Append(" args=").Append(Text(delegate(IntPtr b, int n) { return link.GetArguments(b, n); }))
                  .Append(" icon=").Append(Text(delegate(IntPtr b, int n) { return link.GetIconLocation(b, n, out idx); })).Append(',').Append(idx)
                  .Append(" desc=").Append(Text(delegate(IntPtr b, int n) { return link.GetDescription(b, n); })).AppendLine();
                var st = o as Taskbar.IPropertyStore;
                uint n2;
                if (st != null && st.GetCount(out n2) == 0)
                    for (uint i = 0; i < n2; i++)
                    {
                        Taskbar.PropKey k;
                        if (st.GetAt(i, out k) != 0) continue;
                        Taskbar.PropVar v;
                        if (st.GetValue(ref k, out v) != 0) continue;
                        sb.Append("      ").Append(k.Fmt.ToString("B").ToUpperInvariant()).Append(',').Append(k.Pid).Append(" = ").Append(Show(v)).AppendLine();
                        PropVariantClear(ref v);
                    }
                return;
            }
            var si = o as IShellItem;
            if (si != null)
            {
                IntPtr p;
                sb.Append("    file ").Append(si.GetDisplayName(0x80028000, out p) == 0 ? TakeString(p) : "?").AppendLine();
                return;
            }
            sb.AppendLine("    (something else)");
        }

        // Everything Windows keeps for the menus of the apps with windows open now, written to a file: what each item
        // holds, for working out how an app stores its list (--jumpdump <file>).
        public static int DumpAll(string file)
        {
            var sb = new StringBuilder();
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in W.TopLevel())
            {
                if (!N.IsWindowVisible(h)) continue;
                string id = Taskbar.GetId(h);
                if (string.IsNullOrEmpty(id) || Taskbar.Ours(id)) id = ProcessAppId(W.Pid(h));
                if (string.IsNullOrEmpty(id) || !done.Add(id)) continue;
                sb.AppendLine("=== " + id + "  (" + (DisplayName(id) ?? "?") + ", window \"" + W.Title(h) + "\")");
                IInternalCustomDestinationList custom = null;
                IAutomaticDestinationList auto = null;
                try
                {
                    custom = (IInternalCustomDestinationList)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidCustom));
                    uint cats = 0;
                    if (custom.SetApplicationID(id) == 0 && custom.GetCategoryCount(out cats) == 0)
                    {
                        IntPtr cat = Marshal.AllocCoTaskMem(64);
                        try
                        {
                            for (uint i = 0; i < cats; i++)
                            {
                                for (int b = 0; b < 64; b += 4) Marshal.WriteInt32(cat, b, 0);
                                if (custom.GetCategory(i, 1, cat) != 0) { sb.AppendLine("  category " + i + ": unreadable"); continue; }
                                int type = Marshal.ReadInt32(cat, 0);
                                string head = type == 0 ? "custom \"" + TakeString(Marshal.ReadIntPtr(cat, IntPtr.Size)) + "\"" : type == 2 ? "tasks" : "known " + Marshal.ReadInt32(cat, IntPtr.Size);
                                sb.AppendLine("  category " + i + ": " + head);
                                object o;
                                if (type == 1 || custom.EnumerateCategoryDestinations(i, ref IidArray, out o) != 0) continue;
                                var arr = o as Taskbar.IObjectArray;
                                uint n;
                                if (arr == null || arr.GetCount(out n) != 0) continue;
                                var iu = new Guid("00000000-0000-0000-C000-000000000046");
                                for (uint j = 0; j < n; j++) { object it; if (arr.GetAt(j, ref iu, out it) == 0 && it != null) { DumpItem(sb, it); Release(it); } }
                                Release(arr);
                            }
                        }
                        finally { Marshal.FreeCoTaskMem(cat); }
                    }
                    else sb.AppendLine("  no list of its own");
                    auto = (IAutomaticDestinationList)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidAuto));
                    if (auto.Initialize(id, IntPtr.Zero, IntPtr.Zero) == 0)
                        foreach (int type in new[] { 0, 1 })
                        {
                            object o;
                            if (auto.GetList(type, 5, 1, ref IidArray, out o) != 0) continue;
                            var arr = o as Taskbar.IObjectArray;
                            uint n;
                            if (arr == null || arr.GetCount(out n) != 0 || n == 0) continue;
                            sb.AppendLine("  " + (type == 0 ? "pinned" : "recent") + " (" + n + ")");
                            var iu = new Guid("00000000-0000-0000-C000-000000000046");
                            for (uint j = 0; j < Math.Min(n, 3u); j++) { object it; if (arr.GetAt(j, ref iu, out it) == 0 && it != null) { DumpItem(sb, it); Release(it); } }
                            Release(arr);
                        }
                    var sec = Read(id, "?", null, Path.Combine(Path.GetTempPath(), "wt-jumpdump-icons"));
                    sb.AppendLine("  as Window Tabs shows it: " + (sec == null ? "(nothing)" : sec.Name));
                    if (sec != null) foreach (var it in sec.Items) sb.AppendLine("    - " + it.Title + (it.Link != null ? "  [app's own shortcut]" : "  [" + it.Args + "]"));
                }
                catch (Exception ex) { sb.AppendLine("  error: " + ex.Message); }
                finally { Release(custom); Release(auto); }
            }
            File.WriteAllText(file, sb.ToString());
            return 0;
        }

        // A list as Explorer would read it, one line per section ("Name: item | item"), for the self-test.
        public static List<string> Dump(string appId)
        {
            var lines = new List<string>();
            IInternalCustomDestinationList custom = null;
            try
            {
                custom = (IInternalCustomDestinationList)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidCustom));
                if (custom.SetApplicationID(appId) != 0) return lines;
                uint cats;
                if (custom.GetCategoryCount(out cats) != 0) return lines;
                IntPtr cat = Marshal.AllocCoTaskMem(64);
                try
                {
                    for (uint i = 0; i < cats; i++)
                    {
                        for (int b = 0; b < 64; b += 4) Marshal.WriteInt32(cat, b, 0);
                        if (custom.GetCategory(i, 1, cat) != 0) continue;
                        int type = Marshal.ReadInt32(cat, 0);
                        string head = type == 0 ? TakeString(Marshal.ReadIntPtr(cat, IntPtr.Size)) : type == 2 ? "Tasks" : "Known " + Marshal.ReadInt32(cat, IntPtr.Size);
                        var sb = new StringBuilder(head).Append(':');
                        object o;
                        if (custom.EnumerateCategoryDestinations(i, ref IidArray, out o) == 0)
                        {
                            var tmp = new Section();
                            Add(tmp, o, appId, null, null, 0, null, null);
                            foreach (var it in tmp.Items) sb.Append(' ').Append(it.Title).Append(" |");
                        }
                        lines.Add(sb.ToString());
                    }
                }
                finally { Marshal.FreeCoTaskMem(cat); }
            }
            catch (Exception ex) { lines.Add("error: " + ex.Message); }
            finally { Release(custom); }
            return lines;
        }
    }

    // ======================================================================
    // A preview of every tab on the group's taskbar button
    // ======================================================================
    //
    // Windows has a built-in way for one taskbar button to show several previews: the tabbed-document thumbnails
    // browsers used for their tabs. Each tab gets a small invisible stand-in window registered to the window in
    // front; pointing at the button then shows one preview per tab, side by side with its title and icon, and
    // clicking one (or its close button) comes back here. A hidden window has nothing for Windows to draw, so a
    // tab's picture is taken just before it goes behind another tab, and every few seconds while it's in front. The
    // stand-in carries that picture, cloaked: it's never on the screen, but Windows can preview and peek at it.

    static class Shots
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);

        // The window as it looks now, cropped to its visible frame and kept no bigger than "max" on its long side.
        public static Bitmap Take(IntPtr h, int max, out Point at, bool unseen = false)
        {
            at = Point.Empty;
            if (!N.IsWindow(h) || !N.IsWindowVisible(h) || N.IsIconic(h) || N.IsHungAppWindow(h)) return null;
            var wr = W.Bounds(h);
            var fr = W.Frame(h);
            if (wr.Width < 8 || wr.Height < 8 || wr.Width > 16384 || wr.Height > 16384) return null;
            var crop = Rectangle.Intersect(new Rectangle(fr.X - wr.X, fr.Y - wr.Y, fr.Width, fr.Height), new Rectangle(0, 0, wr.Width, wr.Height));
            if (crop.Width < 8 || crop.Height < 8) crop = new Rectangle(0, 0, wr.Width, wr.Height);
            // Asking a window to draw itself (PrintWindow) makes apps built on a browser engine (Aloha, Chrome, Edge,
            // Teams) repaint blank for a moment, on screen too: a white flash. So a window nothing covers is copied
            // from the screen as you see it, and a covered browser-engine window isn't captured at all (its last
            // picture stays).
            if (Uncovered(h, fr))
            {
                var fromScreen = FromScreen(fr, max);
                if (fromScreen != null) { at = new Point(fr.X - wr.X, fr.Y - wr.Y); Taken("screen"); return fromScreen; }
            }
            // "unseen": it's behind another window (or has no picture at all yet), so a blank moment doesn't matter.
            if (!unseen && BrowserEngine(h)) { Taken("skipped"); return null; }
            Taken("print");
            try
            {
                using (var full = new Bitmap(wr.Width, wr.Height, PixelFormat.Format32bppRgb))
                {
                    bool ok;
                    using (var g = Graphics.FromImage(full))
                    {
                        IntPtr dc = g.GetHdc();
                        try { ok = PrintWindow(h, dc, 2); } // 2: the full content, including apps drawn with DirectX
                        finally { g.ReleaseHdc(dc); }
                    }
                    if (!ok) return null;
                    double sc = Math.Min(1.0, max / (double)Math.Max(crop.Width, crop.Height));
                    int w = Math.Max(1, (int)Math.Round(crop.Width * sc)), hh = Math.Max(1, (int)Math.Round(crop.Height * sc));
                    var outp = new Bitmap(w, hh, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(outp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImage(full, new Rectangle(0, 0, w, hh), crop, GraphicsUnit.Pixel);
                    }
                    at = crop.Location;
                    return outp;
                }
            }
            catch { return null; }
        }

        delegate bool ChildProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, ChildProc proc, IntPtr l);
        static readonly Dictionary<IntPtr, bool> engine = new Dictionary<IntPtr, bool>();

        // A window drawn by a browser engine: a Chromium window itself (Chrome, Edge, Aloha, Electron apps), or one
        // holding a WebView2 (the new Teams and Outlook). Asking those to draw themselves makes them flash white.
        public static bool BrowserEngine(IntPtr h)
        {
            bool known;
            if (engine.TryGetValue(h, out known)) return known;
            bool found = W.ClassOf(h).StartsWith("Chrome_", StringComparison.Ordinal);
            if (!found)
                EnumChildWindows(h, delegate(IntPtr c, IntPtr l)
                {
                    if (W.ClassOf(c).StartsWith("Chrome_", StringComparison.Ordinal)) { found = true; return false; }
                    return true;
                }, IntPtr.Zero);
            // only a yes is kept: an app can add its WebView2 a moment after its window opens
            if (found) { if (engine.Count > 500) engine.Clear(); engine[h] = true; }
            return found;
        }

        // How each picture was taken (for the self-test): "screen", "print" or "skipped".
        public static readonly Dictionary<string, int> TakenCount = new Dictionary<string, int>();
        static void Taken(string how) { int n; TakenCount.TryGetValue(how, out n); TakenCount[how] = n + 1; }

        // While you point at the taskbar or its previews, Windows can show another window's big view (its peek) right
        // where this one is, without anything being in front of it in the stack of windows: a copy of the screen would
        // then be a picture of the wrong app. So the screen isn't copied then, nor for a moment after, while the peek
        // fades. The same goes for Task View and Alt+Tab, which rearrange the whole screen.
        static DateTime shellAt = DateTime.MinValue;
        static bool ShellWindow(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            h = N.GetAncestor(h, N.GA_ROOT);
            IntPtr bar = N.FindWindow("Shell_TrayWnd", null);
            if (h == IntPtr.Zero || bar == IntPtr.Zero || W.Pid(h) != W.Pid(bar)) return false;
            string c = W.ClassOf(h);
            return c != "Progman" && c != "WorkerW" && c != "CabinetWClass" && c != "ExploreWClass"; // the desktop and folders
        }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(N.POINT p);
        // Puts away the taskbar's open previews (the pop-up under the pointer). Windows never takes a tab out of previews
        // that are already open: the closed one stays as an empty spot, and the real windows that come and go behind
        // the scenes show up as extra previews. Hidden, the pop-up is built afresh the next time you point at the button.
        public static bool HidePreviews()
        {
            N.POINT p;
            if (!N.GetCursorPos(out p)) return false;
            IntPtr h = WindowFromPoint(p);
            if (h == IntPtr.Zero) return false;
            h = N.GetAncestor(h, N.GA_ROOT);
            IntPtr bar = N.FindWindow("Shell_TrayWnd", null);
            if (bar == IntPtr.Zero || W.Pid(h) != W.Pid(bar) || W.ClassOf(h) != "XamlExplorerHostIslandWindow") return false;
            return N.ShowWindowAsync(h, N.SW_HIDE);
        }

        // Called on every tick, so the moment after is counted from when the pointer left.
        public static bool Peeking()
        {
            N.POINT p;
            if ((N.GetCursorPos(out p) && ShellWindow(WindowFromPoint(p))) || ShellWindow(N.GetForegroundWindow())) shellAt = DateTime.UtcNow;
            return (DateTime.UtcNow - shellAt).TotalMilliseconds < 900;
        }

        // True when every part of the window's frame is on a screen and nothing you can see is in front of it
        // (its own popups and Window Tabs' own windows aside), so the screen shows exactly the window.
        public static bool Uncovered(IntPtr h, Rectangle fr)
        {
            if (Peeking()) return false;
            if (fr.Width < 8 || fr.Height < 8 || W.Cloaked(h)) return false;
            if (!System.Windows.Forms.SystemInformation.VirtualScreen.Contains(fr)) return false;
            bool onScreens = true;
            foreach (var corner in new[] { fr.Location, new Point(fr.Right - 1, fr.Y), new Point(fr.X, fr.Bottom - 1), new Point(fr.Right - 1, fr.Bottom - 1) })
                if (!System.Windows.Forms.Screen.FromPoint(corner).Bounds.Contains(corner)) onScreens = false;
            if (!onScreens) return false;
            IntPtr o = h;
            for (int i = 0; i < 2000; i++)
            {
                o = N.GetWindow(o, N.GW_HWNDPREV);
                if (o == IntPtr.Zero) return true;
                if (!N.IsWindowVisible(o) || N.IsIconic(o) || W.Cloaked(o)) continue;
                if (N.GetAncestor(o, N.GA_ROOTOWNER) == h || W.Pid(o) == W.MyPid) continue;
                var r = W.Bounds(o);
                if (r.Width <= 0 || r.Height <= 0 || !r.IntersectsWith(fr)) continue;
                return false;
            }
            return false;
        }

        static Bitmap FromScreen(Rectangle fr, int max)
        {
            try
            {
                using (var full = new Bitmap(fr.Width, fr.Height, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(full)) g.CopyFromScreen(fr.X, fr.Y, 0, 0, fr.Size, CopyPixelOperation.SourceCopy);
                    double sc = Math.Min(1.0, max / (double)Math.Max(fr.Width, fr.Height));
                    int w = Math.Max(1, (int)Math.Round(fr.Width * sc)), hh = Math.Max(1, (int)Math.Round(fr.Height * sc));
                    var outp = new Bitmap(w, hh, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(outp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImage(full, new Rectangle(0, 0, w, hh), new Rectangle(0, 0, fr.Width, fr.Height), GraphicsUnit.Pixel);
                    }
                    return outp;
                }
            }
            catch { return null; }
        }

        // Whether the window has drawn something: its client area, as Windows would put it on screen, isn't all one
        // flat colour. Apps built on a browser engine (the new Outlook, Teams, Discord, Edge) throw away what they
        // drew while hidden and come back as a plain white or black window until they've drawn again. False also when
        // the window can't be captured; "slow" is set when capturing took long (then don't keep asking).
        static Bitmap paintBuf;
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out N.RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
        public static bool Drawn(IntPtr h, out bool slow)
        {
            slow = false;
            if (!N.IsWindow(h) || N.IsHungAppWindow(h)) { slow = true; return false; }
            var wr = W.Bounds(h);
            N.RECT cr;
            if (wr.Width < 16 || wr.Height < 16 || wr.Width > 16384 || wr.Height > 16384 || !GetClientRect(h, out cr)) return true;
            var o = Point.Empty;
            ClientToScreen(h, ref o);
            var c = Rectangle.Intersect(new Rectangle(o.X - wr.X, o.Y - wr.Y, cr.Right - cr.Left, cr.Bottom - cr.Top), new Rectangle(0, 0, wr.Width, wr.Height));
            if (c.Width < 16 || c.Height < 16) return true;
            var sw = Stopwatch.StartNew();
            try
            {
                if (paintBuf == null || paintBuf.Width != wr.Width || paintBuf.Height != wr.Height)
                {
                    if (paintBuf != null) paintBuf.Dispose();
                    paintBuf = new Bitmap(wr.Width, wr.Height, PixelFormat.Format32bppRgb);
                }
                bool ok;
                using (var g = Graphics.FromImage(paintBuf))
                {
                    IntPtr dc = g.GetHdc();
                    try { ok = PrintWindow(h, dc, 2); }
                    finally { g.ReleaseHdc(dc); }
                }
                if (!ok) { slow = true; return false; }
                var bd = paintBuf.LockBits(new Rectangle(0, 0, wr.Width, wr.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try
                {
                    // A grid of points across the client area (a little in from its edges).
                    int first = -1, differ = 0;
                    for (int gy = 0; gy < 24; gy++)
                        for (int gx = 0; gx < 32; gx++)
                        {
                            int x = c.X + c.Width * (2 * gx + 1) / 64, y = c.Y + c.Height * (2 * gy + 1) / 48;
                            int v = Marshal.ReadInt32(bd.Scan0, y * bd.Stride + x * 4) & 0xFFFFFF;
                            if (first < 0) { first = v; continue; }
                            int d = Math.Abs((v & 255) - (first & 255)) + Math.Abs(((v >> 8) & 255) - ((first >> 8) & 255)) + Math.Abs(((v >> 16) & 255) - ((first >> 16) & 255));
                            if (d > 24) differ++;
                        }
                    return differ >= 2;
                }
                finally { paintBuf.UnlockBits(bd); }
            }
            catch { slow = true; return false; }
            finally { if (sw.ElapsedMilliseconds > 120) slow = true; }
        }

        // "img" fitted inside w x h, or a card with the app's icon when there's no picture yet. "shape" (width over
        // height) is the group's window: every tab's preview takes that shape, so they're all the same size side by
        // side and from one look to the next. A picture of another shape (taken when its window was another size)
        // fills it, trimmed evenly at the sides or at the bottom, never squashed.
        public static Bitmap Fit(Bitmap img, Bitmap icon, int w, int h, bool dark) { return Fit(img, icon, w, h, dark, 0); }

        // Whether a picture is all one colour: a window that hadn't drawn yet (browsers often give a white page
        // for a moment), not worth showing over an older picture of it.
        public static bool Flat(Bitmap b)
        {
            if (b == null || b.Width < 4 || b.Height < 4) return true;
            try
            {
                Color first = b.GetPixel(b.Width / 2, b.Height / 2);
                for (int y = 1; y < 12; y++)
                    for (int x = 1; x < 12; x++)
                    {
                        var c = b.GetPixel(x * (b.Width - 1) / 12, y * (b.Height - 1) / 12);
                        if (Math.Abs(c.R - first.R) + Math.Abs(c.G - first.G) + Math.Abs(c.B - first.B) > 12) return false;
                    }
                return true;
            }
            catch { return false; }
        }
        public static Bitmap Fit(Bitmap img, Bitmap icon, int w, int h, bool dark, double shape)
        {
            if (w < 1 || h < 1) return null;
            if (shape <= 0.05 || shape > 20) shape = img != null ? img.Width / (double)Math.Max(1, img.Height) : 16 / 10.0;
            int ow = w, oh = (int)Math.Round(w / shape);
            if (oh > h) { oh = h; ow = (int)Math.Round(h * shape); }
            ow = Math.Max(1, Math.Min(w, ow)); oh = Math.Max(1, Math.Min(h, oh));
            // The picture always fills the whole size asked for, see-through around the window's shape.
            var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                g.TranslateTransform((w - ow) / 2, (h - oh) / 2);
                g.InterpolationMode = w * h > 500000 ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic; // window-sized ones have to be quick
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (img != null)
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    double want = ow / (double)oh, have = img.Width / (double)img.Height;
                    var src = new RectangleF(0, 0, img.Width, img.Height);
                    if (have > want * 1.002) { float cw = (float)(img.Height * want); src = new RectangleF((img.Width - cw) / 2, 0, cw, img.Height); }
                    else if (have < want / 1.002) src = new RectangleF(0, 0, img.Width, (float)(img.Width / want)); // keep the top: title bar and tabs
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(img, new Rectangle(0, 0, ow, oh), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                else
                {
                    using (var bg = new SolidBrush(dark ? Color.FromArgb(255, 43, 43, 46) : Color.FromArgb(255, 243, 243, 245))) g.FillRectangle(bg, 0, 0, ow, oh);
                    if (icon != null)
                    {
                        int s = Math.Min(48, Math.Min(ow, oh) / 2);
                        g.DrawImage(icon, (ow - s) / 2, (oh - s) / 2, s, s);
                    }
                }
            }
            return b;
        }
    }

    class TabProxy : NativeWindow
    {
        const int WM_ACTIVATE = 0x06, WM_SYSCOMMAND = 0x112, WM_SETICON = 0x80, WM_PICKED = 0x8000 + 0x51,
                  SC_CLOSE = 0xF060, SC_RESTORE = 0xF120, SC_MAXIMIZE = 0xF030;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr h, string text);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        readonly Manager mgr;
        public Tab Tab;            // kept current by Manager.Previews: a window taken out and put back gets a new Tab
        public IntPtr Main;        // the window it's registered to (the tab in front), or zero
        public string Id;          // the taskbar ID it carries (its group's)
        public bool Drawn;         // it shows a picture
        DateTime drawnShot;        // which of the tab's pictures it shows
        Rectangle drawnAt;
        string title;
        IntPtr icon;
        Bitmap iconFrom;

        public TabProxy(Manager m, Tab t)
        {
            mgr = m; Tab = t;
            var cp = new CreateParams();
            cp.Caption = "";
            cp.X = -32000; cp.Y = -32000; cp.Width = 10; cp.Height = 10;
            cp.Style = unchecked((int)0x80000000) | 0x00080000;                // popup, system menu
            cp.ExStyle = 0x80 | 0x08000000 | 0x00080000 | 0x20;                 // tool window, no activate, layered, clicks go through
            CreateHandle(cp);
            int on = 1;
            N.DwmSetWindowAttribute(Handle, 3, ref on, 4);  // DWMWA_TRANSITIONS_FORCEDISABLED
            N.DwmSetWindowAttribute(Handle, 13, ref on, 4); // DWMWA_CLOAK: never on the screen itself
            Update();
        }

        // Puts the tab's picture on the stand-in, at the spot and size of the window in front. Windows then shows it as
        // it shows any window: small on the taskbar, and full size, right there, while you point at the small one.
        // (Handing Windows a picture each time it asks isn't good enough: until the picture arrives it shows a blank
        // window, which was a flash the first time you pointed at a tab.)
        public void Draw()
        {
            var at = mgr.PeekSpot(Tab);
            if (at.Width < 8 || at.Height < 8 || (Drawn && drawnShot == Tab.ShotTime && drawnAt == at)) return;
            using (var b = Shots.Fit(Tab.Shot, Tab.Icon, at.Width, at.Height, Taskbar.DarkTaskbar(), at.Width / (double)at.Height))
            {
                if (b == null) return;
                Look.Present(Handle, b, at.Location);
            }
            if (!Drawn) N.SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE | 0x40); // at the bottom, shown (but cloaked)
            Drawn = true; drawnShot = Tab.ShotTime; drawnAt = at;
        }

        // Keeps its title and icon the same as the tab's.
        public void Update()
        {
            string t = (Tab.Title ?? "").Trim();
            if (t.Length == 0) t = Program.AppName(Tab.Exe);
            if (t != title) { title = t; SetWindowText(Handle, t); }
            if (Tab.Icon != null && Tab.Icon != iconFrom)
            {
                IntPtr old = icon;
                try { icon = Tab.Icon.GetHicon(); iconFrom = Tab.Icon; } catch { icon = IntPtr.Zero; }
                SendMessage(Handle, WM_SETICON, IntPtr.Zero, icon);
                SendMessage(Handle, WM_SETICON, new IntPtr(1), icon);
                if (old != IntPtr.Zero) DestroyIcon(old);
            }
        }

        // The window it stands for changed: what it shows is drawn again.
        public void Redraw() { Drawn = false; }

        public void Close()
        {
            DestroyHandle();
            if (icon != IntPtr.Zero) { DestroyIcon(icon); icon = IntPtr.Zero; }
        }

        protected override void WndProc(ref Message m)
        {
            try
            {
                switch (m.Msg)
                {
                    case WM_ACTIVATE:
                        if ((m.WParam.ToInt64() & 0xFFFF) != 0) N.PostMessage(Handle, WM_PICKED, IntPtr.Zero, IntPtr.Zero);
                        m.Result = IntPtr.Zero;
                        return;
                    case WM_SYSCOMMAND:
                    {
                        int sc = (int)(m.WParam.ToInt64() & 0xFFF0);
                        if (sc == SC_CLOSE) { mgr.PreviewClose(Tab); m.Result = IntPtr.Zero; return; }
                        if (sc == SC_RESTORE || sc == SC_MAXIMIZE) { N.PostMessage(Handle, WM_PICKED, IntPtr.Zero, IntPtr.Zero); m.Result = IntPtr.Zero; return; }
                        break;
                    }
                    case N.WM_CLOSE:
                        mgr.PreviewClose(Tab);
                        m.Result = IntPtr.Zero;
                        return;
                    case WM_PICKED:
                        mgr.PreviewPicked(Tab);
                        return;
                }
            }
            catch (Exception ex) { Program.Log("Preview: " + ex.Message); }
            base.WndProc(ref m);
        }
    }

    class Tab
    {
        public string AppId;     // the taskbar ID we gave the window (its group's)
        public string JumpId;    // the taskbar ID its app keeps its own menu under
        public IntPtr H;
        public int Pid;
        public string Exe = "", Title = "";
        public Bitmap Icon;
        public DateTime IconAt;
        public bool Hidden;      // hidden by us because another tab is showing
        public Bitmap Shot;      // how it looked the last time it showed (for the taskbar previews), or null
        public Point ShotAt;     // where its visible frame sits inside its window rectangle (for peeking)
        public DateTime ShotTime; // when that picture was taken
        public DateTime ShotTried;
        public DateTime Grace;   // ignore visibility changes until then (we just changed it)
        public DateTime GoneAt;  // when the tab in front was first seen hidden by its app
        public bool ShotFailLogged;
        public bool PeekTried;   // shown behind the front tab once to take its first picture (see PeekTick)
        public bool Plain;       // it looked like one flat colour the last time it went behind (so flat isn't "not drawn yet")
    }

    class Group
    {
        public readonly List<Tab> Tabs = new List<Tab>();
        public int Active = -1;
        public string Color = "", Saved = "";
        public Strip Strip;
        public N.WINDOWPLACEMENT Place;
        public bool HavePlace;
        public Rectangle SnapFrame; // where Windows snapped the group; other tabs shown there count as snapped too
        public Rectangle Spot; // the visible frame of the tab in front when it was last seen (not maximized); snapped sizes live here
        public DateTime RevealUntil;
        public DateTime RowTopUntil; // the tab row stays always-on-top until then, right after a switch (see SwitchTo)
        public string AppId, MenuKey, BadgeKey; // its taskbar button: ID, and what its menu and badge show now
        public string MenuPrint;   // what its menu holds, the apps' own items included
        public string MenuSaid;    // the last line about it in the log
        public string PreviewKey;  // the window in front and the tab order its taskbar previews were set up for
        public DateTime PreviewAgain = DateTime.MinValue; // set the previews up once more then (after a switch)
        public Rectangle SizedTo; public Rectangle SeenRect; public DateTime SeenAt; // hidden tabs kept at the front tab's size
        public DateTime MenuAt, BadgeAt;
        public bool DragNear;      // a drag is near the top of this group's window (its hover bar is open for a drop)
        public Tab Under;          // the next tab, shown just behind the front one while that one closes (still Hidden)
        public IntPtr UnderFor;    // the front window it is waiting behind
        public bool UnderByClose;  // we asked that window to close (its tab's x, middle-click, a preview's close)
        public DateTime UnderAt;
        public Tab Staged;         // the tab being switched to, shown just behind the front one until it has drawn (still Hidden)
        public IntPtr StagedFrom;  // the front window it waits behind
        public bool StagedFocus;
        public DateTime StagedAt;
        public int StagedSeen;     // how many looks in a row found it drawn
        public int StagedLooks;
        public bool StagedCovered; // an app that doesn't draw while it's covered
        public bool StagedPeek;    // only waiting behind for its picture, not being switched to
        public Tab Current { get { return Active >= 0 && Active < Tabs.Count ? Tabs[Active] : null; } }
        public int IndexOf(IntPtr h) { for (int i = 0; i < Tabs.Count; i++) if (Tabs[i].H == h) return i; return -1; }
        public string Apps()
        {
            var names = new List<string>();
            foreach (var t in Tabs)
            {
                string n = Program.AppName(t.Exe);
                if (!names.Contains(n)) names.Add(n);
            }
            return string.Join(", ", names.ToArray());
        }
    }

    // ======================================================================
    // The row of tabs above a group's window
    // ======================================================================

    class Strip : Form
    {
        readonly Manager mgr;
        public readonly Group G;
        // The tab drawn as the one in front: the tab being switched to as soon as it's clicked, even while it's still
        // drawing behind the window in front (Manager.Stage), so the row never goes clicked, back, then selected.
        int Lit { get { int s = G.Staged != null && !G.StagedPeek ? G.IndexOf(G.Staged.H) : -1; return s >= 0 ? s : G.Active; } }
        public Rectangle Capsule;   // the visible pill, in screen pixels
        public bool IsUp, Inside;   // Inside: the row sits in the window's title bar; otherwise it is attached above the window
        double s = 1;
        int tabW, tabH, pad, gap, margin;
        int hover = -1; bool hoverClose;
        string drawn = "";
        // Tabs past the edge of the screen: the row stays lined up with its window, and the tabs that would be cut
        // off tuck under a small "+N" pill pinned to that edge. clipL/clipR: the part of the row (in row pixels)
        // where tabs show; nL/nR: how many tabs are tucked away on each side; aL/aR: how far each pill has faded in.
        float clipL = float.MinValue, clipR = float.MaxValue, aL, aR;
        int nL, nR, pillHover = -1;
        RectangleF pillL, pillR;
        Point origin;
        int press = -1; Point pressAt; bool dragging;
        // The "+" at the end of the row: opens an app as a new tab. plusX: where it's drawn while it slides to its spot.
        int plusW; bool plusHover; float plusX = float.NaN;
        bool PlusOn { get { return mgr.S.NewTabButton && G.Tabs.Count > 0; } }
        int PlusRoom { get { return plusW > 0 ? gap + plusW : 0; } }
        int CapW() { int n = Math.Max(1, G.Tabs.Count); return 2 * pad + n * tabW + (n - 1) * gap + PlusRoom; }
        RectangleF PlusRect() { return new RectangleF(float.IsNaN(plusX) ? SlotX(G.Tabs.Count) : plusX, margin + pad, plusW, tabH); }
        bool PlusAt(Point client)
        {
            if (plusW <= 0 || Collapsed || client.X > clipR || client.X < clipL) return false;
            var r = PlusRect(); r.Inflate(R(2), R(2));
            return r.Contains(client);
        }
        public Rectangle PlusScreen() { var r = PlusRect(); return new Rectangle(origin.X + (int)r.X, origin.Y + (int)r.Y, (int)r.Width, (int)r.Height); }
        Font fontReg, fontBold; double fontScale;
        // Reordering like browser tabs: the dragged tab follows the pointer, the others slide to their new places.
        Tab dragTab; float dragX, grabDX;
        readonly Dictionary<Tab, float> slideX = new Dictionary<Tab, float>(); // tabs still on their way to their slot
        System.Windows.Forms.Timer slide; DateTime slideLast;
        bool lastDark; Color lastAccent = Color.DodgerBlue;
        // Hover bar: when there's no room above the window (snapped, maximized) or CompactTabs is on, the row
        // tucks into a small handle on the window's top edge and slides down when you point at it.
        bool hoverMode; double open = 1; int openTarget = 1; int winTop; DateTime openAt; double openFrom;
        System.Windows.Forms.Timer opener;
        public bool Collapsed { get { return hoverMode && openTarget == 0; } }
        public int Tucked { get { return nL + nR; } } // tabs tucked into the pills at the screen's edges
        public bool HoverBar { get { return hoverMode; } }
        // Tabs picked with Ctrl+click or Shift+click (the tab in front counts as picked too, once any are).
        readonly HashSet<IntPtr> picked = new HashSet<IntPtr>();
        bool keepPickOnUp;

        public List<IntPtr> Picked()
        {
            var list = new List<IntPtr>();
            if (picked.Count == 0) return list;
            for (int i = 0; i < G.Tabs.Count; i++) if (picked.Contains(G.Tabs[i].H) || i == G.Active) list.Add(G.Tabs[i].H);
            return list;
        }

        bool IsPicked(int i) { return picked.Count > 0 && i >= 0 && i < G.Tabs.Count && (picked.Contains(G.Tabs[i].H) || i == G.Active); }

        public void ClearPicked() { if (picked.Count > 0) { picked.Clear(); mgr.Refresh(G); } }

        // How lit up each tab is by the pointer: eases toward 1 on the tab under it and back to 0 on the rest.
        readonly Dictionary<Tab, float> hoverLvl = new Dictionary<Tab, float>();
        System.Windows.Forms.Timer hoverAnim; DateTime hoverLast;

        float HoverLevel(Tab t)
        {
            float v;
            if (hoverLvl.TryGetValue(t, out v)) return v;
            return !Fx.On && hover >= 0 && hover < G.Tabs.Count && G.Tabs[hover] == t ? 1 : 0;
        }

        void StartHover()
        {
            if (!Fx.On) { hoverLvl.Clear(); return; }
            if (hoverAnim == null)
            {
                hoverAnim = new System.Windows.Forms.Timer();
                hoverAnim.Interval = 15;
                hoverAnim.Tick += delegate { HoverTick(); };
            }
            if (!hoverAnim.Enabled) { hoverLast = DateTime.UtcNow; hoverAnim.Start(); }
        }

        void HoverTick()
        {
            if (IsDisposed) { hoverAnim.Stop(); return; }
            var now = DateTime.UtcNow;
            double ms = Math.Max(1, Math.Min(50, (now - hoverLast).TotalMilliseconds));
            hoverLast = now;
            float k = (float)(1 - Math.Exp(-ms / 40.0));
            bool moving = false;
            Tab under = hover >= 0 && hover < G.Tabs.Count && press < 0 ? G.Tabs[hover] : null;
            if (under != null && !hoverLvl.ContainsKey(under)) hoverLvl[under] = 0;
            foreach (var t in new List<Tab>(hoverLvl.Keys))
            {
                float v = hoverLvl[t], target = t == under && G.Tabs.Contains(t) ? 1 : 0;
                v += (target - v) * k;
                if (Math.Abs(target - v) < 0.02f) v = target; else moving = true;
                if (v <= 0 && target == 0) hoverLvl.Remove(t); else hoverLvl[t] = v;
            }
            if (!moving) hoverAnim.Stop();
            Frame();
        }

        // Full title on hover, for tabs too narrow to show it.
        TabTip tip; System.Windows.Forms.Timer tipTimer; int tipFor = -1;

        void TipHover(int i)
        {
            if (i == tipFor) return;
            tipFor = i;
            if (tipTimer == null)
            {
                tipTimer = new System.Windows.Forms.Timer();
                tipTimer.Tick += delegate { tipTimer.Stop(); ShowTipNow(); };
            }
            tipTimer.Stop();
            if (i < 0) { if (tip != null) tip.HideTip(); return; }
            // a moment's wait the first time; moving along the row while one is showing switches at once
            tipTimer.Interval = tip != null && tip.IsUp ? 60 : 550;
            tipTimer.Start();
        }

        void ShowTipNow()
        {
            int i = tipFor;
            if (i < 0 || i >= G.Tabs.Count || press >= 0 || Collapsed || !IsUp) { if (tip != null) tip.HideTip(); return; }
            var t = G.Tabs[i];
            string title = t.Title.Length > 0 ? t.Title : Program.AppName(t.Exe);
            Fonts();
            float room = mgr.S.IconTabs ? 0 : tabW - R(31) - R(26);
            float need;
            using (var tmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(tmp)) need = g.MeasureString(title, fontBold).Width;
            if (need <= room) { if (tip != null) tip.HideTip(); return; }
            if (tip == null) tip = new TabTip();
            var r = TabRect(i);
            var work = Screen.FromHandle(Handle).WorkingArea;
            tip.ShowTip(title, origin.X + (int)(r.X + r.Width / 2), origin.Y + (int)r.Bottom + R(6), work, lastDark, s);
        }

        public Strip(Manager m, Group g)
        {
            mgr = m; G = g;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Window Tabs";
            Bounds = new Rectangle(-32000, -32000, 10, 10);
            CreateHandle();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= N.WS_EX_LAYERED | N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == N.WM_MOUSEACTIVATE) { m.Result = new IntPtr(N.MA_NOACTIVATE); return; }
            if (m.Msg == N.WM_MOUSEWHEEL)
            {
                int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                if (delta != 0) mgr.Cycle(G, delta > 0 ? -1 : 1, true);
                return;
            }
            base.WndProc(ref m);
        }

        int R(double v) { return (int)Math.Round(v * s); }

        public bool FitsAbove(Rectangle frame, double scale, Rectangle work)
        {
            s = scale;
            int capH = R(30) + 2 * R(3);
            return frame.Top - capH >= work.Top;
        }

        // Lays out the tabs for this window and shows, moves or hides the row.
        public void Place(Rectangle frame, double scale, Rectangle work, bool inside, bool show, bool dark, Color accent) { Place(frame, scale, work, inside, show, false, dark, accent); }

        public void Place(Rectangle frame, double scale, Rectangle work, bool inside, bool show, bool hover, bool dark, Color accent)
        {
            if (!show && !hover) { HideStrip(); return; }
            if (!IsUp || hover != hoverMode) { open = show || !hover ? 1 : 0; openTarget = (int)open; StopOpen(); }
            hoverMode = hover;
            winTop = frame.Top;
            int want = show ? 1 : 0;
            if (want != openTarget) StartOpen(want);
            s = scale; Inside = inside;
            lastDark = dark; lastAccent = accent;
            tabH = R(30); pad = R(3); gap = mgr.S.Glass > 0 ? R(6) : R(2); margin = R(12);
            int n = Math.Max(1, G.Tabs.Count);
            int avail = Math.Max(R(220), frame.Width - R(36)) - 2 * pad;
            plusW = PlusOn ? tabH : 0;
            tabW = mgr.S.IconTabs ? R(40) : Math.Max(R(92), Math.Min(R(mgr.S.MaxTabWidth), (avail - gap * (n - 1) - PlusRoom) / n));
            int capW = CapW(), capH = tabH + 2 * pad;
            // Above the window the row is attached: its left edge lines up with the window's visible edge and its bottom touches the top.
            int x = inside ? frame.Left + (frame.Width - capW) / 2 : frame.Left;
            int y = inside ? frame.Top + R(5) : frame.Top - capH;
            var at = new Point(x - margin, y - margin);
            Overflow(x, capW, work, at);
            {
                int left = aL > 0 ? work.Left + R(2) : Math.Min(x, work.Right - R(2) - R(44));
                int right = aR > 0 ? work.Right - R(2) : Math.Max(x + capW, work.Left + R(2) + R(44));
                Capsule = new Rectangle(left, y, Math.Max(1, right - left), capH);
            }

            var key = new StringBuilder();
            key.Append(inside).Append(capW).Append('x').Append(capH).Append('|').Append(Lit).Append('|').Append(hover).Append(hoverClose)
               .Append('|').Append(dark).Append(accent.ToArgb()).Append('|').Append(s);
            foreach (var t in G.Tabs) key.Append('|').Append(t.Title).Append(t.Icon != null);
            if (dragTab != null || slideX.Count > 0) key.Append("|anim").Append(dragX).Append(slideX.Count).Append(DateTime.UtcNow.Ticks);
            key.Append('|').Append(hoverMode).Append(open).Append(winTop - y).Append(mgr.S.IconTabs);
            key.Append("|o").Append(clipL).Append(',').Append(clipR).Append(',').Append(nL).Append(',').Append(nR).Append(',').Append(aL).Append(',').Append(aR).Append(',').Append(pillHover).Append("|+").Append(plusW).Append(plusHover).Append(plusX);
            foreach (var ph in picked) key.Append("|p").Append(ph.ToInt64());
            string k = key.ToString();
            bool appearing = !IsUp;
            if (appearing) { StopFade(); level = Fx.On ? (byte)0 : (byte)255; }
            if (k != drawn || !IsUp)
            {
                origin = at;
                Render();
                drawn = k;
            }
            else if (at != origin)
            {
                N.SetWindowPos(Handle, IntPtr.Zero, at.X, at.Y, 0, 0, N.SWP_NOSIZE | N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                origin = at;
            }
            if (!IsUp) { N.ShowWindow(Handle, N.SW_SHOWNA); IsUp = true; }
            if (appearing && level < 255) StartFade(1, null);
        }

        // Works out which tabs run past the screen's edge (row at screen x, capW wide, drawn from "at").
        void Overflow(int x, int capW, Rectangle work, Point at)
        {
            int n = G.Tabs.Count;
            float lo = work.Left + R(2) - at.X, hi = work.Right - R(2) - at.X; // the screen's edges, in row pixels
            float rowL = margin, rowR = margin + capW;
            float pw = R(44), ramp = R(24);
            // A pill fades in over the first few pixels the row goes past the edge, and the tabs tuck under it as it
            // does, so nothing jumps.
            aL = (float)Math.Max(0, Math.Min(1, (lo - rowL) / ramp));
            aR = (float)Math.Max(0, Math.Min(1, (rowR - hi) / ramp));
            if (n < 2 || hoverMode && open < 1 && openTarget == 0) { aL = aR = 0; }
            clipL = aL > 0 ? lo + (pw + gap) * aL : float.MinValue;
            clipR = aR > 0 ? hi - (pw + gap) * aR : float.MaxValue;
            if (clipL != float.MinValue && clipR != float.MaxValue && clipR < clipL) clipR = clipL;
            nL = nR = 0;
            for (int i = 0; i < n; i++)
            {
                float l = SlotX(i), r = l + tabW;
                if (l < clipL - 0.5f) nL++;
                else if (r > clipR + 0.5f) nR++;
            }
            if (nL == 0) { aL = 0; clipL = float.MinValue; }
            if (nR == 0) { aR = 0; clipR = float.MaxValue; }
            pillL = aL > 0 ? new RectangleF(lo, margin + pad, pw, tabH) : RectangleF.Empty;
            pillR = aR > 0 ? new RectangleF(hi - pw, margin + pad, pw, tabH) : RectangleF.Empty;
        }

        bool Shown(int i)
        {
            float l = SlotX(i);
            return l >= clipL - 0.5f && l + tabW <= clipR + 0.5f;
        }

        // 0: the left pill, 1: the right one, -1: neither.
        int PillAt(Point client)
        {
            if (aL > 0.5f && pillL.Contains(client)) return 0;
            if (aR > 0.5f && pillR.Contains(client)) return 1;
            return -1;
        }

        // Clicking a pill: a short list of the tabs tucked away on that side.
        void ShowOverflow(int side)
        {
            if (openMenu != null && !openMenu.IsDisposed) openMenu.Close();
            var m = new List<MenuSpec>();
            for (int i = 0; i < G.Tabs.Count; i++)
            {
                if (Shown(i)) continue;
                bool leftSide = SlotX(i) < clipL - 0.5f;
                if (leftSide != (side == 0)) continue;
                var t = G.Tabs[i];
                IntPtr h = t.H;
                m.Add(new MenuSpec
                {
                    Text = t.Title.Length > 0 ? t.Title : Program.AppName(t.Exe),
                    Image = t.Icon, Wrap = true, Checked = i == G.Active,
                    Click = delegate { int k = G.IndexOf(h); if (k >= 0) mgr.Activate(G, k, true); }
                });
            }
            if (m.Count == 0) return;
            openMenu = new PopupMenu(m, Look.Dark(mgr.S), Look.Accent(mgr.S, G.Color), G.Color, null, s);
            openMenu.ShowAtCursor();
        }

        // The "+N" pill: like a tab, at the screen's edge. Tinted with the group's colour when the tab in front is
        // one of the tucked-away ones.
        void DrawPill(Graphics g, RectangleF r, int count, float alpha, bool hot, bool hasActive, bool dark, Color accent)
        {
            if (alpha <= 0.01f || count <= 0) return;
            int a255 = (int)Math.Round(255 * alpha);
            Func<Color, Color> A = c => Color.FromArgb(c.A * a255 / 255, c.R, c.G, c.B);
            Color bg = dark ? Color.FromArgb(250, 44, 45, 52) : Color.FromArgb(252, 252, 252, 254);
            if (hot) bg = dark ? Color.FromArgb(252, 58, 59, 67) : Color.FromArgb(252, 238, 239, 243);
            Color fg = dark ? Color.FromArgb(235, 236, 237, 242) : Color.FromArgb(230, 24, 26, 32);
            // painted big and shrunk (Crisp), so the rounded corners come out smooth; while it fades, in a few steps
            float aq = (float)Math.Round(alpha * 24) / 24f;
            a255 = (int)Math.Round(255 * aq);
            Crisp.Draw(g, r, 4, Key("more" + hot + hasActive, dark, 0, aq, accent), gg =>
            {
                for (int k = 1; k <= 3; k++)
                {
                    var sr = r; sr.Inflate(k * 0.8f, k * 0.6f); sr.Offset(0, k * 0.5f);
                    using (var p = Look.Round(sr, R(8) + k * 0.6f))
                    using (var b = new SolidBrush(A(Color.FromArgb(dark ? 22 : 12, 0, 0, 0)))) gg.FillPath(b, p);
                }
                using (var p = Look.Round(r, R(8)))
                {
                    using (var b = new SolidBrush(A(bg))) gg.FillPath(b, p);
                    if (hasActive)
                    {
                        using (var b = new SolidBrush(A(Color.FromArgb(hot ? 70 : 52, accent)))) gg.FillPath(b, p);
                        using (var pen = new Pen(A(Color.FromArgb(170, accent)), (float)Math.Max(1, s))) gg.DrawPath(pen, p);
                    }
                    else using (var pen = new Pen(A(dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(36, 0, 0, 0)), 1f)) gg.DrawPath(pen, p);
                }
            });
            a255 = (int)Math.Round(255 * alpha);
            Fonts();
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(A(fg)))
                g.DrawString("+" + count.ToString(CultureInfo.InvariantCulture), fontBold, b, r, sf);
        }

        // The "+" button: a small round-cornered square like a tab, with a plus. Glass like the tabs when they are.
        void DrawPlus(Graphics g, RectangleF r, bool dark, double gl, bool hot, Color fg)
        {
            if (gl > 0) GlassPill(g, r, dark, gl, hot ? 1f : 0f);
            else if (hot)
                Crisp.Draw(g, r, 1, Key("plus-hot", dark, gl, 0, Color.Empty), gg =>
                {
                    using (var p = Look.Round(r, R(8)))
                    using (var b = new SolidBrush(dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0))) gg.FillPath(b, p);
                });
            // a stroke a whole number of pixels wide, centred so it covers whole pixels: crisp, not smudged
            int w = (int)Math.Max(1, Math.Round(1.5 * s, MidpointRounding.AwayFromZero));
            float cx = (float)Math.Round(r.X + r.Width / 2f), cy = (float)Math.Round(r.Y + r.Height / 2f), a = R(5);
            if (w % 2 == 1) { cx += 0.5f; cy += 0.5f; }
            using (var pen = new Pen(Color.FromArgb(hot ? 245 : 215, fg.R, fg.G, fg.B), w))
            {
                pen.StartCap = pen.EndCap = LineCap.Flat;
                g.DrawLine(pen, cx - a, cy, cx + a, cy);
                g.DrawLine(pen, cx, cy - a, cx, cy + a);
            }
        }

        // Fading in when the row appears, and out when its group goes away.
        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
        static extern bool UpdateAlpha(IntPtr h, IntPtr dstDc, IntPtr dst, IntPtr size, IntPtr srcDc, IntPtr src, int key, ref N.BLENDFUNCTION blend, int flags);
        byte level = 255;
        System.Windows.Forms.Timer fader;
        DateTime fadeAt;
        int fadeDir;
        byte fadeFrom;
        Action fadeDone;

        void StartFade(int dir, Action done)
        {
            StopFade();
            fadeDir = dir; fadeDone = done; fadeFrom = level; fadeAt = DateTime.UtcNow;
            fader = new System.Windows.Forms.Timer();
            fader.Interval = 10;
            fader.Tick += delegate { FadeStep(); };
            fader.Start();
        }

        void StopFade()
        {
            if (fader != null) { fader.Stop(); fader.Dispose(); fader = null; }
        }

        void FadeStep()
        {
            if (IsDisposed) { StopFade(); return; }
            double p = (DateTime.UtcNow - fadeAt).TotalMilliseconds / (fadeDir > 0 ? Fx.OpenMs : Fx.CloseMs);
            bool end = p >= 1;
            level = fadeDir > 0 ? (byte)Math.Round(fadeFrom + (255 - fadeFrom) * Fx.Ease(p)) : (byte)Math.Round(fadeFrom * Fx.Ease(1 - p));
            var blend = new N.BLENDFUNCTION(); blend.SourceConstantAlpha = level; blend.AlphaFormat = 1;
            UpdateAlpha(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, 2);
            if (!end) return;
            StopFade();
            var done = fadeDone;
            fadeDone = null;
            if (fadeDir < 0) { HideStrip(); level = 255; }
            if (done != null) done();
        }

        // Fades the row out, then runs 'done'. False when it won't animate (hidden, or animation effects off).
        public bool FadeAway(Action done)
        {
            if (!IsUp || !Fx.On) return false;
            StartFade(-1, done);
            return true;
        }

        public void HideStrip()
        {
            if (!IsUp) return;
            StopFade();
            StopOpen();
            tipFor = -1; if (tipTimer != null) tipTimer.Stop(); if (tip != null) tip.HideTip();
            N.ShowWindow(Handle, N.SW_HIDE);
            IsUp = false;
            hover = -1;
        }

        public void Redraw() { drawn = ""; }
        double GlassLevel { get { return Math.Max(0, Math.Min(100, mgr.S.Glass)) / 100.0; } }

        // One frosted glass tab: a soft shadow beneath, a milky fill that lets a little through,
        // a sheen over the top half and a thin light along the top edge.
        // A frosted glass pill: mostly solid (so titles stay easy to read) with a milky frost, a bright sheen across
        // the top, a crisp light edge and a soft shade along the bottom, so it reads as a thick piece of glass.
        // hot: 0..1, how lit up it is by the pointer (eased in and out).
        void GlassPill(Graphics g, RectangleF r, bool dark, double gl, float hot)
        {
            // painted big and shrunk (Crisp), so the rounded corners and the thin light edges come out smooth
            hot = (float)Math.Round(hot * 24) / 24f;
            Crisp.Draw(g, r, R(3) + 2, Key("glass", dark, gl, hot, lastAccent), gg => GlassPillRaw(gg, r, dark, gl, hot));
        }

        // What a picture of a shape drawn by this row depends on, besides its size and place.
        string Key(string what, bool dark, double gl, float level, Color c)
        {
            var ci = CultureInfo.InvariantCulture;
            return what + "|" + dark + "|" + gl.ToString("R", ci) + "|" + level.ToString("R", ci) + "|" + c.ToArgb() + "|" + s.ToString("R", ci);
        }

        void GlassPillRaw(Graphics g, RectangleF r, bool dark, double gl, float hot)
        {
            float rad = R(8);
            // on whole pixels, so its edges are crisp
            r = new RectangleF((float)Math.Round(r.X), (float)Math.Round(r.Y), (float)Math.Round(r.Width), (float)Math.Round(r.Height));
            // a tight shadow just under it, like Windows' own buttons, rather than a wide haze around it
            for (int k = 1; k <= 2; k++)
            {
                var sr = r; sr.Inflate(k * 0.5f, k * 0.25f); sr.Offset(0, k);
                using (var p = Look.Round(sr, rad + k * 0.5f)) using (var b = new SolidBrush(Color.FromArgb(dark ? (k == 1 ? 46 : 22) : (k == 1 ? 22 : 10), 0, 0, 0))) g.FillPath(b, p);
            }
            // the outline sits on the outermost row of pixels (half a pixel in), so it is one sharp pixel wide
            var edge = r; edge.Inflate(-0.5f, -0.5f);
            using (var ep = Look.Round(edge, rad - 0.5f))
            using (var p = Look.Round(r, rad))
            {
                int a = (int)Math.Round(252 - 42 * gl + 12 * hot);
                Func<int, int, int> L = (x, y) => (int)Math.Round(x + (y - x) * hot);
                Color fill = dark ? Color.FromArgb(Math.Min(255, a), L(39, 60), L(41, 63), L(48, 72)) : Color.FromArgb(Math.Min(255, a), 250, 250, 253);
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                var clip = g.Clip;
                g.SetClip(p);
                // pointed at: a soft wash of the accent colour, so the tab reads as something to click
                if (hot > 0.01f)
                    using (var b = new SolidBrush(Color.FromArgb((int)((dark ? 30 : 34) * hot), lastAccent))) g.FillRectangle(b, r);
                // frost: a milky wash that's strongest at the top
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2),
                    Color.FromArgb((int)((dark ? 26 : 70) * gl), 255, 255, 255), Color.FromArgb((int)((dark ? 6 : 18) * gl), 255, 255, 255), LinearGradientMode.Vertical))
                    g.FillRectangle(b, r);
                // sheen across the top half
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height * 0.5f + 2),
                    Color.FromArgb((int)((dark ? 44 : 140) * gl), 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    g.FillRectangle(b, new RectangleF(r.X, r.Y, r.Width, r.Height * 0.5f));
                // a soft shade along the bottom edge, for thickness
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Bottom - r.Height * 0.35f - 1, r.Width, r.Height * 0.35f + 2),
                    Color.FromArgb(0, 0, 0, 0), Color.FromArgb((int)((dark ? 40 : 16) * gl), 0, 0, 0), LinearGradientMode.Vertical))
                    g.FillRectangle(b, new RectangleF(r.X, r.Bottom - r.Height * 0.35f, r.Width, r.Height * 0.35f));
                g.Clip = clip;
                using (var pen = new Pen(dark ? Color.FromArgb(L(62, 110), 255, 255, 255) : Color.FromArgb(L(38, 30), 0, 0, 0), 1f)) g.DrawPath(pen, ep);
                if (hot > 0.01f)
                    using (var pen = new Pen(Color.FromArgb((int)(90 * hot), lastAccent), 1f)) g.DrawPath(pen, ep);
            }
            var rim = r; rim.Inflate(-1.5f, -1.5f);
            using (var rp = Look.Round(rim, rad - 1.5f))
            using (var b = new LinearGradientBrush(new RectangleF(rim.X, rim.Y - 1, rim.Width, rim.Height / 2f + 2),
                Color.FromArgb((int)((dark ? 80 : 235) * gl), 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
            using (var pen = new Pen(b, 1f))
                g.DrawPath(pen, rp);
        }


        RectangleF TabRect(int i)
        {
            return new RectangleF(SlotX(i), margin + pad, tabW, tabH);
        }

        float SlotX(int i) { return margin + pad + i * (tabW + gap); }

        // Where tab i is drawn right now (its slot, unless it is being dragged or is still sliding there).
        float DrawX(int i)
        {
            var t = G.Tabs[i];
            if (t == dragTab) return dragX;
            float x;
            return slideX.TryGetValue(t, out x) ? x : SlotX(i);
        }

        // Where each tab is drawn now (by window), so after one leaves the others can slide over from there.
        public Dictionary<IntPtr, float> Positions()
        {
            var d = new Dictionary<IntPtr, float>();
            for (int i = 0; i < G.Tabs.Count; i++) d[G.Tabs[i].H] = DrawX(i);
            if (plusW > 0) d[PlusKey] = PlusRect().X;
            return d;
        }

        static readonly IntPtr PlusKey = new IntPtr(-1);

        public void SlideFrom(Dictionary<IntPtr, float> old)
        {
            if (old == null || !Fx.On || !IsUp) return;
            bool any = false;
            float px;
            if (plusW > 0 && old.TryGetValue(PlusKey, out px) && Math.Abs(px - SlotX(G.Tabs.Count)) >= 0.5f) { plusX = px; any = true; }
            for (int i = 0; i < G.Tabs.Count; i++)
            {
                float x;
                var t = G.Tabs[i];
                if (t == dragTab || !old.TryGetValue(t.H, out x)) continue;
                if (Math.Abs(x - SlotX(i)) < 0.5f) continue;
                slideX[t] = x; any = true;
            }
            if (any) { StartSlide(); Frame(); }
        }

        void StartSlide()
        {
            if (slide == null)
            {
                slide = new System.Windows.Forms.Timer();
                slide.Interval = 15;
                slide.Tick += delegate { SlideTick(); };
            }
            if (!slide.Enabled) { slideLast = DateTime.UtcNow; slide.Start(); }
        }

        // Eases every sliding tab toward its slot (fast at first, soft at the end) and repaints the row.
        void SlideTick()
        {
            var now = DateTime.UtcNow;
            double ms = Math.Max(1, Math.Min(50, (now - slideLast).TotalMilliseconds));
            slideLast = now;
            if (dragTab != null && (Control.MouseButtons & MouseButtons.Left) == 0) { slideX[dragTab] = dragX; dragTab = null; press = -1; dragging = false; } // let go elsewhere
            float k = (float)(1 - Math.Exp(-ms / 55.0));
            for (int i = 0; i < G.Tabs.Count; i++)
            {
                var t = G.Tabs[i];
                float x;
                if (t == dragTab || !slideX.TryGetValue(t, out x)) continue;
                float target = SlotX(i);
                x += (target - x) * k;
                if (Math.Abs(target - x) < 0.4f) slideX.Remove(t); else slideX[t] = x;
            }
            var stale = new List<Tab>();
            foreach (var t in slideX.Keys) if (!G.Tabs.Contains(t)) stale.Add(t);
            foreach (var t in stale) slideX.Remove(t);
            if (!float.IsNaN(plusX))
            {
                float target = SlotX(G.Tabs.Count);
                plusX += (target - plusX) * k;
                if (Math.Abs(target - plusX) < 0.4f) plusX = float.NaN;
            }
            if (slideX.Count == 0 && dragTab == null && float.IsNaN(plusX)) slide.Stop();
            Frame();
        }

        // Repaints the row in place (no move, no flicker).
        void Frame()
        {
            if (!IsUp || tabW <= 0) return;
            Render();
            drawn = "";
        }

        // Draws the row (or, in hover mode, the handle and the part of the row that has slid down) and puts it on screen.
        void Render()
        {
            using (var full = Draw(lastDark, lastAccent))
            {
                if (!hoverMode || open >= 1) { Look.Present(Handle, full, origin, level); return; }
                using (var outb = new Bitmap(full.Width, full.Height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(outb))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        double e = Fx.Ease(open);
                        int clipTop = Math.Max(0, winTop - origin.Y);
                        int capH = tabH + 2 * pad;
                        int dy = -(int)Math.Round((1 - e) * (capH + R(5) + margin));
                        if (open > 0)
                        {
                            g.SetClip(new Rectangle(0, clipTop, outb.Width, outb.Height - clipTop));
                            g.DrawImageUnscaled(full, 0, dy);
                            g.ResetClip();
                        }
                        // the pod: like Windows' own Snap bar, a small rounded bar resting on the top edge with a soft
                        // shadow under it, always there while the tabs are tucked away
                        int a = (int)Math.Round(255 * Math.Round((1 - e) * 24) / 24);
                        if (a > 2)
                        {
                            float hw = R(112), hh = Math.Max(6, R(9));
                            var hr = new RectangleF(Capsule.Left - origin.X + Capsule.Width / 2f - hw / 2f, clipTop + R(4), hw, hh);
                            int n = Math.Min(6, G.Tabs.Count), lit = Math.Min(Lit, n - 1);
                            // painted big and shrunk (Crisp), so its round ends come out smooth
                            Crisp.Draw(g, hr, R(3) + 2, Key("pod" + n + "," + lit, lastDark, 0, a, lastAccent), gp =>
                            {
                                for (int k = 1; k <= 3; k++)
                                {
                                    var sr = hr; sr.Inflate(k * 0.9f, k * 0.5f); sr.Offset(0, k * 0.6f + 0.4f);
                                    using (var path = Look.Round(sr, sr.Height / 2f))
                                    using (var b = new SolidBrush(Color.FromArgb(a * (lastDark ? 20 : 11) / 255, 0, 0, 0))) gp.FillPath(b, path);
                                }
                                using (var path = Look.Round(hr, hh / 2f))
                                {
                                    using (var b = new SolidBrush(Color.FromArgb(a * 250 / 255, lastDark ? Color.FromArgb(62, 63, 68) : Color.FromArgb(249, 249, 250))))
                                        gp.FillPath(b, path);
                                    using (var pen = new Pen(Color.FromArgb(a * (lastDark ? 60 : 46) / 255, lastDark ? Color.White : Color.Black), 1f))
                                        gp.DrawPath(pen, path);
                                }
                                // a tiny dot per tab, so you can tell at a glance it's a group of n
                                float dot = Math.Max(2, R(3)), dgap = R(4);
                                float total = n * dot + (n - 1) * dgap, dx0 = hr.X + (hr.Width - total) / 2f, dy0 = hr.Y + (hr.Height - dot) / 2f;
                                for (int k = 0; k < n; k++)
                                {
                                    bool cur = k == lit;
                                    Color dc = cur ? lastAccent : (lastDark ? Color.FromArgb(170, 255, 255, 255) : Color.FromArgb(120, 0, 0, 0));
                                    using (var b = new SolidBrush(Color.FromArgb(a * dc.A / 255, dc.R, dc.G, dc.B)))
                                        gp.FillEllipse(b, dx0 + k * (dot + dgap), dy0, dot, dot);
                                }
                            });
                        }
                    }
                    Look.Present(Handle, outb, origin, level);
                }
            }
        }

        void StartOpen(int target)
        {
            openTarget = target;
            if (!Fx.On || !IsUp) { open = target; StopOpen(); return; }
            openFrom = open; openAt = DateTime.UtcNow;
            if (opener == null)
            {
                opener = new System.Windows.Forms.Timer();
                opener.Interval = 12;
                opener.Tick += delegate { OpenStep(); };
            }
            opener.Start();
        }

        void StopOpen() { if (opener != null) opener.Stop(); }

        void OpenStep()
        {
            if (IsDisposed) { StopOpen(); return; }
            // Slides down quickly and eases into place; folds back up slower, easing in and out so it glides away.
            double ms = openTarget == 1 ? 140 : 300;
            double p = Math.Min(1, (DateTime.UtcNow - openAt).TotalMilliseconds / ms);
            double e = openTarget == 1 ? 1 - Math.Pow(1 - p, 3) : p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
            open = openFrom + (openTarget - openFrom) * e;
            if (p >= 1) { open = openTarget; StopOpen(); }
            Frame();
        }

        PointF CloseCenter(RectangleF r) { return new PointF(r.Right - R(14), r.Y + r.Height / 2f); }

        static string faceReg, faceBold; static bool facesFound;
        static string Face(bool semibold)
        {
            if (!facesFound)
            {
                facesFound = true;
                var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try { foreach (var f in FontFamily.Families) have.Add(f.Name); } catch { }
                // Segoe UI, not Segoe UI Variable: these titles are drawn with GDI+, which fits letters to the pixel
                // grid using the font's hinting. Segoe UI Variable is made for Windows' newer text engine and has
                // little hinting, so here it came out soft. Windows' own GDI text (menus, tooltips) uses Segoe UI.
                faceReg = "Segoe UI";
                faceBold = have.Contains("Segoe UI Semibold") ? "Segoe UI Semibold" : null;
            }
            return semibold ? faceBold : faceReg;
        }

        void Fonts()
        {
            if (fontReg != null && fontScale == s) return;
            if (fontReg != null) { fontReg.Dispose(); fontBold.Dispose(); }
            // A whole number of pixels, so the letters line up with the screen's pixels instead of smearing across
            // them, in Windows 11's own UI typeface when it's there.
            float px = (float)Math.Max(11, Math.Round(13 * s, MidpointRounding.AwayFromZero));
            fontReg = new Font(Face(false), px, FontStyle.Regular, GraphicsUnit.Pixel);
            string bold = Face(true);
            fontBold = bold != null ? new Font(bold, px, FontStyle.Regular, GraphicsUnit.Pixel) : new Font(Face(false), px, FontStyle.Bold, GraphicsUnit.Pixel);
            fontScale = s;
        }

        // For the self-test: the row drawn at another scale and glass level, with one tab pointed at (and its close
        // button), so its edges can be looked at closely without moving the real row.
        public Bitmap DrawSample(double scale, int glass, bool dark, Color accent)
        {
            double s0 = s; int w0 = tabW, h0 = tabH, p0 = pad, g0 = gap, m0 = margin, pw0 = plusW, hv0 = hover, gl0 = mgr.S.Glass;
            bool hc0 = hoverClose; float cl0 = clipL, cr0 = clipR, px0 = plusX;
            try
            {
                mgr.S.Glass = glass;
                tabW = (int)Math.Round(w0 / s0 * scale);
                s = scale; tabH = R(30); pad = R(3); gap = glass > 0 ? R(6) : R(2); margin = R(12);
                plusW = PlusOn ? tabH : 0;
                clipL = float.MinValue; clipR = float.MaxValue; plusX = float.NaN;
                hover = G.Tabs.Count > 1 ? (Lit == 0 ? 1 : 0) : -1; hoverClose = true;
                return Draw(dark, accent);
            }
            finally
            {
                s = s0; tabW = w0; tabH = h0; pad = p0; gap = g0; margin = m0; plusW = pw0; hover = hv0; hoverClose = hc0;
                clipL = cl0; clipR = cr0; plusX = px0; mgr.S.Glass = gl0; Redraw();
            }
        }

        public Bitmap Draw(bool dark, Color accent)
        {
            Fonts();
            int capW = CapW(), capH = tabH + 2 * pad;
            var bmp = new Bitmap(capW + 2 * margin, capH + 2 * margin, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                var cap = new RectangleF(margin, margin, capW, capH);
                // Only the part of the row between the pills shows.
                if (clipL != float.MinValue) { float l = Math.Max(cap.Left, clipL - pad); cap.Width = Math.Max(0, cap.Right - l); cap.X = l; }
                if (clipR != float.MaxValue) { float r0 = Math.Min(cap.Right, clipR + pad); cap.Width = Math.Max(0, r0 - cap.X); }
                float radius = R(10);

                // soft shadow (not with glass: the row is cut to its own shape then)
                if (GlassLevel > 0) { }
                else if (!Inside)
                    for (int i = 1; i <= 3; i++)
                    {
                        float grow = margin * i / 7f;
                        var r = new RectangleF(cap.X - grow * 0.4f, cap.Y - grow * 0.6f, cap.Width + grow * 0.8f, cap.Height);
                        using (var p = Look.Round(r, radius + grow * 0.4f))
                        using (var b = new SolidBrush(Color.FromArgb(dark ? 9 : 6, 0, 0, 0))) g.FillPath(b, p);
                    }
                else
                for (int i = 1; i <= 6; i++)
                {
                    float grow = margin * i / 7f;
                    var r = new RectangleF(cap.X - grow * 0.6f, cap.Y - grow * 0.35f + grow * 0.3f, cap.Width + grow * 1.2f, cap.Height + grow * 0.7f);
                    using (var p = Look.Round(r, radius + grow * 0.6f))
                    using (var b = new SolidBrush(Color.FromArgb(dark ? 11 : 7, 0, 0, 0))) g.FillPath(b, p);
                }

                double gl = GlassLevel;
                // The solid row is fully opaque, so its titles can be drawn with ClearType like Windows' own text.
                Color bg = gl <= 0 ? (dark ? Color.FromArgb(255, 30, 31, 36) : Color.FromArgb(255, 251, 251, 253))
                                   : dark ? Color.FromArgb((int)(244 - 96 * gl), 30, 31, 36) : Color.FromArgb((int)(246 - 84 * gl), 251, 251, 253);
                Color border = dark ? Color.FromArgb((int)(46 + 18 * gl), 255, 255, 255) : Color.FromArgb((int)(28 + 6 * gl), 0, 0, 0);
                Color text = dark ? Color.FromArgb(225, 236, 237, 242) : Color.FromArgb(225, 24, 26, 32);
                Color hoverBg = dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0);
                // Glass: no row behind the tabs at all. Each tab is its own frosted pill (drawn below).
                if (gl <= 0)
                {
                    // painted big and shrunk (Crisp), so its rounded corners come out smooth
                    var capR = cap; bool inside = Inside;
                    Crisp.Draw(g, cap, 1, Key(inside ? "row-in" : "row", dark, gl, 0, bg), gg =>
                    {
                        using (var p = inside ? Look.Round(capR, radius) : TopRound(capR, radius, R(8)))
                        {
                            using (var b = new SolidBrush(bg)) gg.FillPath(b, p);
                            using (var pen = new Pen(border, 1f)) gg.DrawPath(pen, p);
                        }
                    });
                }

                bool animating = dragTab != null || slideX.Count > 0;
                bool clipping = clipL != float.MinValue || clipR != float.MaxValue;
                if (clipping)
                {
                    float l = clipL == float.MinValue ? 0 : clipL, r0 = clipR == float.MaxValue ? bmp.Width : clipR;
                    g.SetClip(new RectangleF(l - 1, 0, Math.Max(0, r0 - l + 2), bmp.Height));
                }
                var order = new List<int>();
                for (int i = 0; i < G.Tabs.Count; i++) if (G.Tabs[i] != dragTab) order.Add(i);
                for (int i = 0; i < G.Tabs.Count; i++) if (G.Tabs[i] == dragTab) order.Add(i);
                foreach (int i in order)
                {
                    var t = G.Tabs[i];
                    var r = TabRect(i);
                    r.X = (float)Math.Round(DrawX(i)); // whole pixels, even while sliding, so edges and text stay sharp
                    bool active = i == Lit, hov = i == hover && !animating;
                    if (t == dragTab && !active)
                    {
                        // lifted: a soft card under the dragged tab so it reads as picked up
                        var lr = r;
                        Crisp.Draw(g, r, 1, Key("lift", dark, gl, 0, Color.Empty), gg =>
                        {
                            using (var p = Look.Round(lr, R(8)))
                            {
                                using (var b = new SolidBrush(dark ? Color.FromArgb(255, 48, 50, 58) : Color.FromArgb(255, 255, 255, 255))) gg.FillPath(b, p);
                                using (var pen = new Pen(dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(40, 0, 0, 0), 1f)) gg.DrawPath(pen, p);
                            }
                        });
                    }
                    Color fg = text;
                    float hl = active ? 0 : HoverLevel(t);
                    if (gl > 0) GlassPill(g, r, dark, gl, hl);
                    var tr = r; bool hv = hov; float hq = (float)Math.Round(hl * 24) / 24f;
                    if (active)
                    {
                        // painted big and shrunk (Crisp), so the rounded corners and the edge come out smooth
                        Crisp.Draw(g, r, 1, Key("active", dark, gl, 0, accent), gg =>
                        {
                            using (var p = Look.Round(tr, R(8)))
                            {
                                using (var b = new LinearGradientBrush(tr, Lighter(accent, 0.10), accent, LinearGradientMode.Vertical)) gg.FillPath(b, p);
                                if (gl > 0)
                                    using (var b = new LinearGradientBrush(new RectangleF(tr.X, tr.Y - 1, tr.Width, tr.Height * 0.55f + 2), Color.FromArgb((int)(48 * gl), 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                                    {
                                        var clip = gg.Clip;
                                        gg.SetClip(p);
                                        gg.FillRectangle(b, new RectangleF(tr.X, tr.Y, tr.Width, tr.Height * 0.55f));
                                        gg.Clip = clip;
                                    }
                            }
                            // a crisp one-pixel edge, a shade deeper than the fill
                            var ae = tr; ae.Inflate(-0.5f, -0.5f);
                            using (var ap = Look.Round(ae, R(8) - 0.5f))
                            using (var pen = new Pen(Color.FromArgb(120, (int)(accent.R * 0.7), (int)(accent.G * 0.7), (int)(accent.B * 0.7)), 1f)) gg.DrawPath(pen, ap);
                        });
                        fg = Look.Light(accent) ? Color.FromArgb(235, 20, 20, 24) : Color.White;
                    }
                    else if (IsPicked(i))
                    {
                        // picked: a soft wash of the group's colour with a thin outline
                        Crisp.Draw(g, r, 1, Key(hv ? "picked-hot" : "picked", dark, gl, 0, accent), gg =>
                        {
                            using (var p = Look.Round(tr, R(8)))
                            {
                                using (var b = new SolidBrush(Color.FromArgb(hv ? 58 : 42, accent))) gg.FillPath(b, p);
                                using (var pen = new Pen(Color.FromArgb(150, accent), (float)Math.Max(1, s))) gg.DrawPath(pen, p);
                            }
                        });
                    }
                    else if (hl > 0.01f && gl <= 0)
                    {
                        Crisp.Draw(g, r, 1, Key("hover", dark, gl, hq, hoverBg), gg =>
                        {
                            using (var p = Look.Round(tr, R(8)))
                            using (var b = new SolidBrush(Color.FromArgb((int)(hoverBg.A * hq * 1.6f), hoverBg.R, hoverBg.G, hoverBg.B))) gg.FillPath(b, p);
                        });
                    }
                    else if (gl <= 0 && !animating && i > 0 && i - 1 != Lit && i - 1 != hover && !IsPicked(i - 1))
                    {
                        using (var pen = new Pen(Color.FromArgb(dark ? 30 : 24, fg.R, fg.G, fg.B), 1f))
                            g.DrawLine(pen, r.X - gap / 2f, r.Y + R(8), r.X - gap / 2f, r.Bottom - R(8));
                    }

                    bool iconsOnly = mgr.S.IconTabs;
                    int ic = R(16);
                    var iconRect = iconsOnly ? new Rectangle((int)Math.Round(r.X + (r.Width - ic) / 2f), (int)Math.Round(r.Y + (r.Height - ic) / 2f), ic, ic)
                                             : new Rectangle((int)(r.X + R(9)), (int)(r.Y + (r.Height - ic) / 2f), ic, ic);
                    if (t.Icon != null) g.DrawImage(t.Icon, iconRect);
                    else
                    {
                        using (var p = Look.Round(iconRect, R(4)))
                        using (var b = new SolidBrush(Color.FromArgb(active ? 70 : 40, fg.R, fg.G, fg.B))) g.FillPath(b, p);
                    }

                    if (iconsOnly) continue; // no title or close button: hover shows the title, middle-click closes
                    bool showClose = active || hov;
                    var textRect = new RectangleF((float)Math.Round(r.X + R(31)), (float)Math.Round(r.Y), (float)Math.Round(r.Width - R(31) - (showClose ? R(26) : R(10))), (float)Math.Round(r.Height));
                    {
                        // Crisp, semibold titles: near-white on dark tabs (a faint shadow keeps them clear over busy
                        // glass), near-black on light ones. A title too long for the tab fades out at its end, like a
                        // browser's, instead of being cut off with dots.
                        string title = t.Title.Length > 0 ? t.Title : Program.AppName(t.Exe);
                        Color tc = active ? fg : dark ? Color.FromArgb(hov ? 255 : 242, 246, 247, 250) : Color.FromArgb(hov ? 250 : 232, 22, 24, 30);
                        using (var sf = new StringFormat(StringFormatFlags.NoWrap))
                        {
                            sf.Trimming = StringTrimming.None;
                            sf.LineAlignment = StringAlignment.Center;
                            var font = fontBold;
                            bool fits = g.MeasureString(title, font).Width <= textRect.Width;
                            float fade = Math.Min(R(22), textRect.Width / 3f);
                            var clip = g.Clip;
                            g.SetClip(textRect, CombineMode.Intersect);
                            // text is snapped to whole pixels (the half-pixel offset used for shapes would blur it)
                            var pom = g.PixelOffsetMode;
                            g.PixelOffsetMode = PixelOffsetMode.None;
                            Func<Color, Brush> paint = col =>
                            {
                                if (fits || fade < 2) return new SolidBrush(col);
                                var gr = new RectangleF(textRect.X - 1, textRect.Y, textRect.Width + 2, textRect.Height);
                                var lb = new LinearGradientBrush(gr, col, Color.FromArgb(0, col.R, col.G, col.B), LinearGradientMode.Horizontal);
                                float start = Math.Max(0, Math.Min(1, 1 - (fade + 1) / gr.Width));
                                var bl = new Blend(3);
                                bl.Positions = new[] { 0f, start, 1f };
                                bl.Factors = new[] { 0f, 0f, 1f };
                                lb.Blend = bl;
                                return lb;
                            };
                            // ClearType, as Windows draws its own text, wherever the tab under the title is opaque (the
                            // tab in front, and every tab on the solid row). On see-through glass ClearType can't blend
                            // with what's behind the window, so there it stays smooth greyscale, as in Windows' own
                            // see-through surfaces.
                            bool opaque = active || gl <= 0;
                            var trh = g.TextRenderingHint;
                            g.TextRenderingHint = opaque ? TextRenderingHint.ClearTypeGridFit : TextRenderingHint.AntiAliasGridFit;
                            if (opaque) tc = Color.FromArgb(255, tc.R, tc.G, tc.B);
                            if (!opaque && dark)
                            {
                                // a faint shadow one pixel down, only on glass, where busy windows can show through
                                var st = g.Save();
                                g.TranslateTransform(0, (float)Math.Max(1, Math.Round(s)));
                                using (var sb = paint(Color.FromArgb(active ? 70 : 110, 0, 0, 0))) g.DrawString(title, font, sb, textRect, sf);
                                g.Restore(st);
                            }
                            using (var b = paint(tc)) g.DrawString(title, font, b, textRect, sf);
                            g.TextRenderingHint = trh;
                            g.PixelOffsetMode = pom;
                            g.Clip = clip;
                        }
                    }

                    if (showClose)
                    {
                        var c = CloseCenter(r);
                        float rad = R(9);
                        if (hov && hoverClose)
                        {
                            var cfg = fg; bool act = active;
                            Crisp.Draw(g, new RectangleF(c.X - rad, c.Y - rad, rad * 2, rad * 2), 0, Key("close-hot" + act, dark, 0, 0, cfg), gg =>
                            {
                                using (var b = new SolidBrush(Color.FromArgb(act ? 60 : 36, cfg.R, cfg.G, cfg.B))) gg.FillEllipse(b, c.X - rad, c.Y - rad, rad * 2, rad * 2);
                            });
                        }
                        float a = R(3.6);
                        using (var pen = new Pen(Color.FromArgb(active ? 230 : 225, fg.R, fg.G, fg.B), (float)(1.5 * s)))
                        {
                            pen.StartCap = pen.EndCap = LineCap.Round;
                            g.DrawLine(pen, c.X - a, c.Y - a, c.X + a, c.Y + a);
                            g.DrawLine(pen, c.X - a, c.Y + a, c.X + a, c.Y - a);
                        }
                    }
                }
                if (plusW > 0) DrawPlus(g, PlusRect(), dark, gl, plusHover, text);
                if (clipping)
                {
                    g.ResetClip();
                    bool actL = false, actR = false;
                    if (Lit >= 0 && Lit < G.Tabs.Count && !Shown(Lit)) { if (SlotX(Lit) < clipL - 0.5f) actL = true; else actR = true; }
                    DrawPill(g, pillL, nL, aL, pillHover == 0, actL, dark, accent);
                    DrawPill(g, pillR, nR, aR, pillHover == 1, actR, dark, accent);
                }
            }
            return bmp;
        }

        // Rounded on top, square at the bottom, with no line along the bottom: the row looks like part of the window.
        // The row above a window: its top corners round like a tab, its bottom corners round like a
        // Windows 11 window (8 px at 100%), so no sharp corners stick out past the window's own.
        static GraphicsPath TopRound(RectangleF r, float rad, float bottom)
        {
            var p = new GraphicsPath();
            float d = rad * 2, e = Math.Min(bottom * 2, r.Height - d);
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            if (e > 0.5f)
            {
                p.AddArc(r.Right - e, r.Bottom - e, e, e, 0, 90);
                p.AddArc(r.Left, r.Bottom - e, e, e, 90, 90);
            }
            else
            {
                p.AddLine(r.Right, r.Bottom, r.Left, r.Bottom);
            }
            p.CloseFigure();
            return p;
        }

        static Color Lighter(Color c, double by)
        {
            return Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * by), (int)(c.G + (255 - c.G) * by), (int)(c.B + (255 - c.B) * by));
        }

        int Hit(Point client, out bool onClose)
        {
            onClose = false;
            if (PillAt(client) >= 0) return -1;
            if (client.X < clipL || client.X > clipR) return -1;
            for (int i = 0; i < G.Tabs.Count; i++)
            {
                var r = TabRect(i);
                if (r.Contains(client))
                {
                    var c = CloseCenter(r);
                    double dx = client.X - c.X, dy = client.Y - c.Y;
                    onClose = !mgr.S.IconTabs && (i == Lit || i == hover) && dx * dx + dy * dy <= R(10) * R(10);
                    return i;
                }
            }
            return -1;
        }

        public bool Pointed
        {
            get
            {
                if (!IsUp) return false;
                var p = Cursor.Position;
                if (Collapsed && open < 0.5)
                {
                    // the handle, with room to spare so it's easy to hit
                    int cx = Capsule.Left + Capsule.Width / 2;
                    return p.X >= cx - R(70) && p.X <= cx + R(70) && p.Y >= winTop - R(2) && p.Y <= winTop + R(16);
                }
                var r = Capsule; r.Inflate(R(8), R(8));
                return r.Contains(p);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (press >= 0 && (Control.MouseButtons & MouseButtons.Left) != 0)
            {
                var p = Cursor.Position;
                if (!dragging && (Math.Abs(p.X - pressAt.X) > R(6) || Math.Abs(p.Y - pressAt.Y) > R(6))) dragging = true;
                if (!dragging) return;
                bool outside = p.Y < Capsule.Top - R(26) || p.Y > Capsule.Bottom + R(26);
                if (outside && G.Tabs.Count > 1 && press < G.Tabs.Count)
                {
                    var t = G.Tabs[press];
                    var many = IsPicked(press) ? Picked() : new List<IntPtr>();
                    press = -1; dragging = false;
                    dragTab = null; slideX.Clear();
                    picked.Clear();
                    Capture = false;
                    if (many.Count > 1 && many.Count < G.Tabs.Count) mgr.BeginDetachMany(G, many, t.H, p);
                    else mgr.BeginDetach(G, t.H, p);
                    return;
                }
                if (press >= G.Tabs.Count) return;
                if (dragTab == null) { dragTab = G.Tabs[press]; grabDX = (pressAt.X - origin.X) - SlotX(press); }
                float minX = SlotX(0), maxX = SlotX(G.Tabs.Count - 1);
                dragX = Math.Max(minX, Math.Min(maxX, (p.X - origin.X) - grabDX));
                int slot = (int)Math.Round((dragX - SlotX(0)) / Math.Max(1, tabW + gap));
                slot = Math.Max(0, Math.Min(G.Tabs.Count - 1, slot));
                if (slot != press)
                {
                    // the tabs in between start from where they are drawn now and slide over
                    var from = new Dictionary<Tab, float>();
                    for (int i = 0; i < G.Tabs.Count; i++) from[G.Tabs[i]] = DrawX(i);
                    mgr.MoveTab(G, press, slot);
                    press = slot;
                    foreach (var kv in from) if (kv.Key != dragTab) slideX[kv.Key] = kv.Value;
                }
                StartSlide();
                Frame();
                return;
            }
            bool onClose;
            int h = Hit(e.Location, out onClose);
            if (Collapsed) { mgr.Refresh(G); return; }
            int ph = PillAt(e.Location);
            if (ph != pillHover) { pillHover = ph; mgr.Refresh(G); }
            bool onPlus = PlusAt(e.Location);
            if (onPlus != plusHover) { plusHover = onPlus; if (onPlus) AppCatalog.Warm(); mgr.Refresh(G); }
            TipHover(h);
            if (h != hover || onClose != hoverClose) { hover = h; hoverClose = onClose; mgr.Refresh(G); StartHover(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            TipHover(-1);
            if (press >= 0) return;
            if (pillHover != -1) { pillHover = -1; mgr.Refresh(G); }
            if (plusHover) { plusHover = false; mgr.Refresh(G); }
            if (hover != -1) { hover = -1; hoverClose = false; mgr.Refresh(G); StartHover(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            tipFor = -2; if (tipTimer != null) tipTimer.Stop(); if (tip != null) tip.HideTip();
            bool onClose;
            int pill = PillAt(e.Location);
            if (pill >= 0)
            {
                if (e.Button == MouseButtons.Left) ShowOverflow(pill);
                else if (e.Button == MouseButtons.Right) ShowMenu(G.Active);
                return;
            }
            if (PlusAt(e.Location))
            {
                if (e.Button == MouseButtons.Left) mgr.NewTab(G);
                else if (e.Button == MouseButtons.Right) ShowMenu(G.Active);
                return;
            }
            int i = Hit(e.Location, out onClose);
            Program.Log("Tab row: " + e.Button + " pressed on tab " + i);
            bool ctrl = (Control.ModifierKeys & Keys.Control) != 0, shift = (Control.ModifierKeys & Keys.Shift) != 0;
            if (e.Button == MouseButtons.Left && i >= 0 && !onClose && (ctrl || shift))
            {
                if (shift)
                {
                    // a range, from the tab in front to this one
                    if (!ctrl) picked.Clear();
                    int a = Math.Min(G.Active, i), z = Math.Max(G.Active, i);
                    for (int k = a; k <= z; k++) picked.Add(G.Tabs[k].H);
                }
                else if (i != G.Active)
                {
                    var h = G.Tabs[i].H;
                    if (!picked.Remove(h)) picked.Add(h);
                }
                drawn = "";
                mgr.Refresh(G);
                // pressing a picked tab can still drag them all out
                if (IsPicked(i)) { press = i; pressAt = Cursor.Position; dragging = false; keepPickOnUp = true; }
                return;
            }
            if (e.Button == MouseButtons.Left && i >= 0)
            {
                keepPickOnUp = false;
                if (!IsPicked(i)) ClearPicked();
                press = i; pressAt = Cursor.Position; dragging = false;
            }
            else if (e.Button == MouseButtons.Middle && i >= 0) mgr.CloseTab(G, i);
            else if (e.Button == MouseButtons.Right) ShowMenu(i < 0 ? G.Active : i);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || press < 0) return;
            int i = press;
            press = -1;
            if (dragging)
            {
                dragging = false;
                // let go: the tab settles into its slot
                if (dragTab != null) { slideX[dragTab] = dragX; dragTab = null; StartSlide(); }
                return;
            }
            bool onClose;
            int at = Hit(e.Location, out onClose);
            if (keepPickOnUp) { keepPickOnUp = false; return; }
            if (at != i || i >= G.Tabs.Count) return;
            if (picked.Count > 0) { picked.Clear(); drawn = ""; }
            if (onClose) mgr.CloseTab(G, i); else mgr.Activate(G, i, true);
        }

        PopupMenu openMenu;

        void ShowMenu(int i)
        {
            if (i < 0 || i >= G.Tabs.Count) return;
            IntPtr h = G.Tabs[i].H;
            if (openMenu != null && !openMenu.IsDisposed) openMenu.Close();
            var m = new List<MenuSpec>();
            m.Add(new MenuSpec { Text = "New tab", Icon = "\uE710", Click = delegate { mgr.NewTab(G); } });
            m.Add(new MenuSpec { Text = "Take out of the group", Icon = "\uE8A7", Click = delegate { mgr.TakeOut(G, h); } });
            m.Add(new MenuSpec { Text = "Close this tab", Icon = "\uE711", Click = delegate { int k = G.IndexOf(h); if (k >= 0) mgr.CloseTab(G, k); } });
            m.Add(new MenuSpec { Separator = true });
            if (G.Saved.Length > 0)
            {
                var sg = mgr.FindSaved(G.Saved);
                m.Add(new MenuSpec { Header = true, Text = "Saved as \u201C" + G.Saved + "\u201D" });
                if (sg != null)
                    m.Add(new MenuSpec { Text = "Keep these apps together", Icon = "\uE840", Checked = sg.Keep, Click = delegate { mgr.SetKeep(sg.Name, !sg.Keep); } });
                m.Add(new MenuSpec { Text = "Update the saved group", Icon = "\uE72C", Click = delegate { mgr.SaveGroup(G, G.Saved, sg != null && sg.Keep); } });
            }
            else m.Add(new MenuSpec { Text = "Save group\u2026", Icon = "\uE74E", Click = delegate { mgr.AskSave(G); } });
            m.Add(new MenuSpec { Separator = true });
            m.Add(new MenuSpec { ColorRow = true });
            m.Add(new MenuSpec { Separator = true });
            m.Add(new MenuSpec { Text = "Ungroup these tabs", Icon = "\uE7A7", Click = delegate { mgr.Ungroup(G); } });
            bool dark = Look.Dark(mgr.S);
            openMenu = new PopupMenu(m, dark, Look.Accent(mgr.S, G.Color), G.Color, delegate(string hex) { mgr.SetColor(G, hex); }, s);
            openMenu.ShowAtCursor();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { StopFade(); if (opener != null) { opener.Stop(); opener.Dispose(); opener = null; } }
            if (disposing && tipTimer != null) { tipTimer.Stop(); tipTimer.Dispose(); tipTimer = null; }
            if (disposing && tip != null) { tip.Close(); tip.Dispose(); tip = null; }
            if (disposing && slide != null) { slide.Stop(); slide.Dispose(); slide = null; }
            if (disposing && hoverAnim != null) { hoverAnim.Stop(); hoverAnim.Dispose(); hoverAnim = null; }
            if (disposing && fontReg != null) { fontReg.Dispose(); fontBold.Dispose(); fontReg = null; }
            base.Dispose(disposing);
        }
    }

    // ======================================================================
    // Soft open and close. The same helper is in every toolkit tool, so windows, popups and menus
    // all come and go the same way: a short fade with a slight rise, like Windows 11's own flyouts.
    // When Windows' "Animation effects" setting is off, things just appear and go.
    // ======================================================================

    static class Fx
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SystemParametersInfo(int action, int param, ref int value, int ini);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(System.IntPtr h, int index);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(System.IntPtr h, int index, int value);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(System.IntPtr h, int key, byte alpha, int flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(System.IntPtr h, System.IntPtr after, int x, int y, int cx, int cy, int flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RedrawWindow(System.IntPtr h, System.IntPtr rect, System.IntPtr rgn, int flags);

        public const double OpenMs = 170, CloseMs = 130;
        const int GWL_EXSTYLE = -20, WS_EX_LAYERED = 0x80000, LWA_COLORKEY = 1, LWA_ALPHA = 2;
        const int SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        const int RDW_INVALIDATE = 0x1, RDW_ERASE = 0x4, RDW_ALLCHILDREN = 0x80, RDW_UPDATENOW = 0x100, RDW_FRAME = 0x400;

        // Set by an app that has its own "Motion" switch turned off.
        public static bool Off;

        public static bool On
        {
            get
            {
                if (Off) return false;
                int v = 1;
                try { if (!SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, ref v, 0)) v = 1; } catch { v = 1; }
                return v != 0;
            }
        }

        // Ease out on the way in; the same curve run backwards eases in on the way out.
        public static double Ease(double t) { t = System.Math.Max(0, System.Math.Min(1, t)); return 1 - System.Math.Pow(1 - t, 3); }

        class Run
        {
            public System.Windows.Forms.Timer Timer;
            public double Level;         // 0 = gone, 1 = fully shown
            public int Dir;              // +1 opening, -1 closing
            public int Rise;             // pixels it travels: positive comes up from below, negative comes down from above
            public System.Drawing.Point Home, At;
            public bool WasLayered;
            public System.Action Done;
            public System.DateTime Last;
        }
        static readonly System.Collections.Generic.Dictionary<System.Windows.Forms.Form, Run> runs = new System.Collections.Generic.Dictionary<System.Windows.Forms.Form, Run>();

        public static bool Closing(System.Windows.Forms.Form f) { Run r; return runs.TryGetValue(f, out r) && r.Dir < 0; }

        // Shows a form (already placed where it should end up) with a fade and a slight rise.
        public static void Open(System.Windows.Forms.Form f, int rise)
        {
            if (f == null || f.IsDisposed) return;
            Run r;
            runs.TryGetValue(f, out r);
            if (!On)
            {
                if (r != null) Finish(f, r, false);
                if (!f.Visible) f.Show();
                return;
            }
            if (r == null)
            {
                if (f.Visible) return; // already up
                r = Start(f, rise);
                r.Level = 0;
                Apply(f, r);
                f.Show();
            }
            else if (f.Location != r.At) { r.Home = f.Location; r.At = f.Location; } // moved by its owner while animating
            r.Dir = 1;
            r.Done = null;
        }

        // Fades a form out, sinking back the way it came, then hides it (or runs 'done' instead, e.g. Close).
        public static void Close(System.Windows.Forms.Form f, int rise, System.Action done)
        {
            if (f == null || f.IsDisposed) return;
            Run r;
            runs.TryGetValue(f, out r);
            if (!f.Visible || !On)
            {
                if (r != null) Finish(f, r, false);
                if (done != null) done(); else if (f.Visible) f.Hide();
                return;
            }
            if (r == null) { r = Start(f, rise); r.Level = 1; }
            else if (f.Location != r.At) { r.Home = f.Location; r.At = f.Location; }
            r.Dir = -1;
            r.Done = done;
        }

        // Makes Close() on this form fade it out first (closing for any other reason, like Windows
        // shutting down, stays instant).
        public static void SoftClose(System.Windows.Forms.Form f, int rise)
        {
            bool gone = false;
            f.FormClosing += delegate(object s, System.Windows.Forms.FormClosingEventArgs e)
            {
                if (gone || e.Cancel || e.CloseReason != System.Windows.Forms.CloseReason.UserClosing && e.CloseReason != System.Windows.Forms.CloseReason.None) return;
                if (!f.Visible || !On) return;
                e.Cancel = true;
                if (!Closing(f)) Close(f, rise, delegate { gone = true; if (!f.IsDisposed) f.Close(); });
            };
        }

        static Run Start(System.Windows.Forms.Form f, int rise)
        {
            var r = new Run();
            r.Rise = rise;
            r.Home = f.Location;
            r.At = f.Location;
            System.IntPtr h = f.Handle;
            int ex = GetWindowLong(h, GWL_EXSTYLE);
            r.WasLayered = (ex & WS_EX_LAYERED) != 0;
            if (!r.WasLayered) SetWindowLong(h, GWL_EXSTYLE, ex | WS_EX_LAYERED);
            r.Last = System.DateTime.UtcNow;
            r.Timer = new System.Windows.Forms.Timer();
            r.Timer.Interval = 10;
            r.Timer.Tick += delegate { Step(f, r); };
            r.Timer.Start();
            runs[f] = r;
            return r;
        }

        static void Step(System.Windows.Forms.Form f, Run r)
        {
            if (f.IsDisposed) { r.Timer.Stop(); r.Timer.Dispose(); runs.Remove(f); return; }
            var now = System.DateTime.UtcNow;
            double ms = System.Math.Min(50, (now - r.Last).TotalMilliseconds);
            r.Last = now;
            r.Level += r.Dir > 0 ? ms / OpenMs : -ms / CloseMs;
            if (r.Dir > 0 && r.Level >= 1) { r.Level = 1; Finish(f, r, true); return; }
            if (r.Dir < 0 && r.Level <= 0) { r.Level = 0; Finish(f, r, true); return; }
            Apply(f, r);
        }

        static void Apply(System.Windows.Forms.Form f, Run r)
        {
            if (f.IsDisposed || !f.IsHandleCreated) return;
            double e = Ease(r.Level);
            SetAlpha(f, (byte)System.Math.Round(255 * e));
            int dy = (int)System.Math.Round(r.Rise * (1 - e));
            var at = new System.Drawing.Point(r.Home.X, r.Home.Y + dy);
            if (at != r.At)
            {
                SetWindowPos(f.Handle, System.IntPtr.Zero, at.X, at.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                r.At = at;
            }
        }

        static void SetAlpha(System.Windows.Forms.Form f, byte a)
        {
            if (f.IsDisposed || !f.IsHandleCreated) return; // a menu can close itself while it fades
            int flags = LWA_ALPHA, key = 0;
            if (!f.TransparencyKey.IsEmpty) { flags |= LWA_COLORKEY; key = System.Drawing.ColorTranslator.ToWin32(f.TransparencyKey); }
            SetLayeredWindowAttributes(f.Handle, key, a, flags);
        }

        // Ends the animation where it stands: shown and solid, or hidden (then 'Done' runs).
        static void Finish(System.Windows.Forms.Form f, Run r, bool natural)
        {
            r.Timer.Stop();
            r.Timer.Dispose();
            runs.Remove(f);
            if (f.IsDisposed) return;
            bool shown = natural ? r.Dir > 0 : true;
            if (r.At != r.Home) SetWindowPos(f.Handle, System.IntPtr.Zero, r.Home.X, r.Home.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            if (!shown && f.Visible) f.Hide(); // hidden first, so it can't flash back at full strength
            if (f.IsDisposed || !f.IsHandleCreated) { if (!shown && r.Done != null) r.Done(); return; } // hiding closed it for good
            SetAlpha(f, 255);
            if (!r.WasLayered)
            {
                // Back to an ordinary window, repainted at once so nothing blinks.
                System.IntPtr h = f.Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) & ~WS_EX_LAYERED);
                if (shown) RedrawWindow(h, System.IntPtr.Zero, System.IntPtr.Zero, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN | RDW_UPDATENOW);
            }
            if (!shown && r.Done != null) r.Done();
        }

        // Fades a menu in as it opens and out as it closes.
        public static void Menu(System.Windows.Forms.ToolStripDropDown m)
        {
            bool closingNow = false, leaving = false;
            System.Windows.Forms.Timer t = null;
            System.DateTime start = System.DateTime.UtcNow;
            System.Action stop = delegate { if (t != null) { t.Stop(); t.Dispose(); t = null; } };
            m.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (e.Cancel) return;
                stop();
                leaving = false;
                m.Opacity = On ? 0.01 : 1.0;
            };
            m.Opened += delegate
            {
                if (m.Opacity >= 1.0) return;
                stop();
                start = System.DateTime.UtcNow;
                t = new System.Windows.Forms.Timer();
                t.Interval = 10;
                t.Tick += delegate
                {
                    if (m.IsDisposed) { stop(); return; }
                    double p = (System.DateTime.UtcNow - start).TotalMilliseconds / OpenMs;
                    if (p >= 1) { stop(); m.Opacity = 1.0; return; }
                    m.Opacity = System.Math.Max(0.01, Ease(p));
                };
                t.Start();
            };
            m.Closing += delegate(object s, System.Windows.Forms.ToolStripDropDownClosingEventArgs e)
            {
                if (closingNow || e.Cancel || !m.Visible || !On) return;
                e.Cancel = true;
                if (leaving) return;
                leaving = true;
                stop();
                double from = m.Opacity;
                start = System.DateTime.UtcNow;
                t = new System.Windows.Forms.Timer();
                t.Interval = 10;
                t.Tick += delegate
                {
                    if (m.IsDisposed) { stop(); return; }
                    double p = (System.DateTime.UtcNow - start).TotalMilliseconds / CloseMs;
                    if (p < 1) { m.Opacity = System.Math.Max(0.01, from * Ease(1 - p)); return; }
                    stop();
                    closingNow = true;
                    try { m.Close(); } finally { closingNow = false; leaving = false; }
                };
                t.Start();
            };
        }
    }

    // ======================================================================
    // The right-click menu: a clean rounded popup in the Windows 11 style
    // ======================================================================

    class MenuSpec
    {
        public string Text = "", Icon = "";
        public Action Click;
        public Bitmap Image;      // an app icon instead of a symbol
        public bool Wrap;         // long text wraps onto more lines instead of being cut short
        public bool Checked, Enabled = true, Separator, Header, ColorRow;
        public Rectangle Bounds;
    }

    // Right-click menus in every Oyster tool wear one background: Sound Mixer's panel colour with the toolkit's accent
    // washed in from the top, solid. The toolkit, Sound Mixer and Leanback draw it in ModernMenuRenderer.Wash; keep
    // the numbers in step. The accent is the toolkit's own (settings.ini Accent), not this group's colour.
    static class MenuWash
    {
        public static Color Base(bool dark) { return dark ? Color.FromArgb(0x23, 0x23, 0x29) : Color.FromArgb(0xFB, 0xFB, 0xFD); }

        public static Color Top(bool dark)
        {
            Color accent = ToolkitAccent();
            if (dark && (0.2126 * accent.R + 0.7152 * accent.G + 0.0722 * accent.B) / 255.0 < 0.18) accent = Mix(accent, Color.White, 0.3);
            return Mix(accent, Base(dark), 1 - (dark ? Math.Min(0.25, 0.20 * tint) : 0.12 * tint));
        }

        public static void Paint(Graphics g, Rectangle area, bool dark)
        {
            var full = new Rectangle(0, -1, Math.Max(1, area.Width), Math.Max(1, area.Height) + 2);
            using (var b = new LinearGradientBrush(full, Top(dark), Base(dark), LinearGradientMode.Vertical)) g.FillRectangle(b, area);
        }

        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        static double tint = 1;

        static Color ToolkitAccent()
        {
            string key = "Windows";
            tint = 1;
            try
            {
                string ini = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OysterToolkit", "settings.ini");
                if (File.Exists(ini))
                    foreach (var raw in File.ReadAllLines(ini))
                    {
                        string line = raw.Trim();
                        if (line.StartsWith("Accent=", StringComparison.OrdinalIgnoreCase)) key = line.Substring(7).Trim();
                        else if (line.StartsWith("Tint=", StringComparison.OrdinalIgnoreCase))
                        {
                            // The toolkit's Tint setting: how strong the wash is. None 0, A little 1, More 1.5.
                            string v = line.Substring(5).Trim();
                            tint = v.Equals("Off", StringComparison.OrdinalIgnoreCase) ? 0 : v.Equals("Rich", StringComparison.OrdinalIgnoreCase) ? 1.5 : 1;
                        }
                    }
                if (key.StartsWith("#") && key.Length == 7)
                    return Color.FromArgb(Convert.ToInt32(key.Substring(1, 2), 16), Convert.ToInt32(key.Substring(3, 2), 16), Convert.ToInt32(key.Substring(5, 2), 16));
            }
            catch { }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    object v = k == null ? null : k.GetValue("AccentColor");
                    if (v is int) { uint abgr = unchecked((uint)(int)v); return Color.FromArgb((int)(abgr & 0xFF), (int)((abgr >> 8) & 0xFF), (int)((abgr >> 16) & 0xFF)); }
                }
            }
            catch { }
            return Color.FromArgb(0x3B, 0x6C, 0xF6);
        }
    }

    class PopupMenu : Form
    {
        readonly List<MenuSpec> items;
        readonly bool dark;
        readonly Color accent;
        readonly string current;      // the group's color ("" = Windows accent)
        readonly Action<string> pickColor;
        readonly float sc;
        readonly Font font, small, icons;
        int hover = -1, hoverSwatch = -2;
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();

        public PopupMenu(List<MenuSpec> items, bool dark, Color accent, string current, Action<string> pickColor, double scale)
        {
            this.items = items; this.dark = dark; this.accent = accent; this.current = current ?? ""; this.pickColor = pickColor;
            sc = (float)Math.Max(1.0, scale);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            DoubleBuffered = true;
            Text = "Window Tabs menu";
            BackColor = MenuWash.Base(dark);
            font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            small = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            string iconFace = "Segoe MDL2 Assets";
            foreach (var f in FontFamily.Families) if (f.Name == "Segoe Fluent Icons") { iconFace = f.Name; break; }
            icons = new Font(iconFace, 10f, FontStyle.Regular, GraphicsUnit.Point);
            LayoutItems();
            watch.Interval = 150;
            watch.Tick += delegate { if (!IsDisposed && N.GetForegroundWindow() != Handle) Close(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= N.WS_EX_TOOLWINDOW;
                cp.ClassStyle |= 0x00020000; // drop shadow
                return cp;
            }
        }

        int S(double v) { return (int)Math.Round(v * sc); }

        void LayoutItems()
        {
            int w = S(272), pad = S(6), y = pad;
            foreach (var it in items)
            {
                int h = it.Separator ? S(9) : it.Header ? S(28) : it.ColorRow ? S(58) : S(34);
                if (it.Wrap && !it.Separator && !it.Header && !it.ColorRow)
                    using (var tmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(tmp))
                    {
                        int tw = w - pad * 2 - S(40) - S(30);
                        var need = g.MeasureString(it.Text, font, tw);
                        h = Math.Max(h, (int)Math.Ceiling(need.Height) + S(14));
                    }
                it.Bounds = new Rectangle(pad, y, w - pad * 2, h);
                y += h;
            }
            ClientSize = new Size(w, y + pad);
        }

        public void ShowAtCursor()
        {
            var p = Cursor.Position;
            var area = Screen.FromPoint(p).WorkingArea;
            int x = p.X, y = p.Y;
            if (x + Width > area.Right) x = area.Right - Width - 4;
            if (y + Height > area.Bottom) y = Math.Max(area.Top, p.Y - Height);
            Location = new Point(Math.Max(area.Left, x), y);
            int rise = y < p.Y ? S(6) : -S(6); // drops in below the pointer, rises in above it
            Fx.SoftClose(this, rise);
            Fx.Open(this, rise);
            N.SetForegroundWindow(Handle);
            Activate();
            watch.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { int round = 2; N.DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
            try { int d = dark ? 1 : 0; N.DwmSetWindowAttribute(Handle, 20, ref d, 4); } catch { }
        }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!IsDisposed) Close(); }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape) { Close(); return true; } return base.ProcessCmdKey(ref m, k); }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            watch.Stop(); watch.Dispose();
            base.OnFormClosed(e);
            font.Dispose(); small.Dispose(); icons.Dispose();
            BeginInvoke(new MethodInvoker(Dispose));
        }

        int SwatchAt(MenuSpec it, Point p)
        {
            int n = Look.Swatches.Length + 1, step = S(23), x0 = it.Bounds.Left + S(8);
            if (p.Y < it.Bounds.Top + S(26) || p.Y > it.Bounds.Bottom) return -2;
            int i = (p.X - x0) / step;
            return i >= 0 && i < n && p.X >= x0 ? i - 1 : -2; // -1 = Windows accent
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1, sw = -2;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it.Separator || it.Header || !it.Bounds.Contains(e.Location)) continue;
                if (it.ColorRow) { sw = SwatchAt(it, e.Location); h = i; }
                else if (it.Enabled) h = i;
                break;
            }
            if (h != hover || sw != hoverSwatch) { hover = h; hoverSwatch = sw; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; hoverSwatch = -2; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || hover < 0) return;
            var it = items[hover];
            Action run = null;
            if (it.ColorRow)
            {
                if (hoverSwatch == -2) return;
                string hex = hoverSwatch < 0 ? "" : Look.Swatches[hoverSwatch][1];
                run = delegate { pickColor(hex); };
            }
            else if (it.Enabled && it.Click != null) run = it.Click;
            if (run == null) return;
            Close();
            var go = run;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 10 };
            t.Tick += delegate { t.Stop(); t.Dispose(); try { go(); } catch (Exception ex) { Program.Log("Menu: " + ex.Message); } };
            t.Start();
        }

        // The same solid background as every other tool's menus: the toolkit's panel colour with its accent washed in.
        protected override void OnPaintBackground(PaintEventArgs e) { MenuWash.Paint(e.Graphics, ClientRectangle, dark); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Color text = dark ? Color.White : Color.FromArgb(27, 27, 27);
            Color dim = dark ? Color.FromArgb(165, 165, 165) : Color.FromArgb(100, 100, 100);
            // See-through, so they sit as lightly on the accent wash as they did on plain grey.
            Color hot = dark ? Color.FromArgb(0x16, 255, 255, 255) : Color.FromArgb(0x0E, 0, 0, 0);
            Color line = dark ? Color.FromArgb(0x1A, 255, 255, 255) : Color.FromArgb(0x17, 0, 0, 0);
            using (var pen = new Pen(dark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(215, 215, 215)))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i]; var r = it.Bounds;
                if (it.Separator)
                {
                    using (var p = new Pen(line)) g.DrawLine(p, r.Left + S(6), r.Top + r.Height / 2, r.Right - S(6), r.Top + r.Height / 2);
                    continue;
                }
                if (it.Header)
                {
                    using (var b = new SolidBrush(dim)) g.DrawString(it.Text, small, b, new RectangleF(r.Left + S(10), r.Top, r.Width - S(20), r.Height), sf);
                    continue;
                }
                if (it.ColorRow)
                {
                    string label = "Color";
                    if (hover == i && hoverSwatch > -2) label = "Color: " + (hoverSwatch < 0 ? "Windows accent" : Look.Swatches[hoverSwatch][0]);
                    using (var b = new SolidBrush(text)) g.DrawString(label, font, b, new RectangleF(r.Left + S(10), r.Top, r.Width - S(20), S(28)), sf);
                    int step = S(23), d = S(18), x0 = r.Left + S(8), y0 = r.Top + S(30);
                    for (int k = -1; k < Look.Swatches.Length; k++)
                    {
                        Color c = accent;
                        if (k >= 0) Look.TryParse(Look.Swatches[k][1], out c);
                        var rc = new Rectangle(x0 + (k + 1) * step + S(2), y0, d, d);
                        bool sel = k < 0 ? current.Length == 0 : string.Equals(current, Look.Swatches[k][1], StringComparison.OrdinalIgnoreCase);
                        if (hover == i && hoverSwatch == k) { var ring = Rectangle.Inflate(rc, S(3), S(3)); using (var pn = new Pen(dim, 1.5f)) g.DrawEllipse(pn, ring); }
                        using (var b = new SolidBrush(c)) g.FillEllipse(b, rc);
                        if (k < 0) using (var pn = new Pen(dark ? Color.White : Color.Black, 1.2f)) { var inner = Rectangle.Inflate(rc, -S(5), -S(5)); g.DrawEllipse(pn, inner); }
                        if (sel)
                        {
                            Color on = Look.Light(c) ? Color.Black : Color.White;
                            using (var pn = new Pen(on, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                                g.DrawLines(pn, new[] { new PointF(rc.Left + d * 0.27f, rc.Top + d * 0.53f), new PointF(rc.Left + d * 0.43f, rc.Top + d * 0.69f), new PointF(rc.Left + d * 0.74f, rc.Top + d * 0.33f) });
                        }
                    }
                    continue;
                }
                if (hover == i && it.Enabled)
                    using (var path = Look.Round(new RectangleF(r.Left, r.Top + S(1), r.Width, r.Height - S(2)), S(4)))
                    using (var b = new SolidBrush(hot)) g.FillPath(b, path);
                Color fg = it.Enabled ? text : dim;
                if (it.Image != null)
                {
                    int ic = S(16);
                    try { g.DrawImage(it.Image, new Rectangle(r.Left + S(14), r.Top + (r.Height - ic) / 2, ic, ic)); } catch { }
                }
                else if (it.Icon.Length > 0)
                    using (var b = new SolidBrush(fg)) g.DrawString(it.Icon, icons, b, new RectangleF(r.Left + S(10), r.Top, S(24), r.Height), sf);
                if (it.Wrap)
                    using (var wf = new StringFormat { LineAlignment = StringAlignment.Center })
                    using (var b = new SolidBrush(fg)) g.DrawString(it.Text, font, b, new RectangleF(r.Left + S(40), r.Top, r.Width - S(40) - S(30), r.Height), wf);
                else
                using (var b = new SolidBrush(fg)) g.DrawString(it.Text, font, b, new RectangleF(r.Left + S(40), r.Top, r.Width - S(40) - S(30), r.Height), sf);
                if (it.Checked)
                    using (var b = new SolidBrush(fg)) g.DrawString("", icons, b, new RectangleF(r.Right - S(30), r.Top, S(24), r.Height), sf);
            }
            sf.Dispose();
        }
    }

    // ======================================================================
    // The highlight that says "let go to add as a tab"
    // ======================================================================

    // A small label under a tab showing its full title, when the tab is too narrow for it.
    class TabTip : Form
    {
        public bool IsUp;
        Bitmap shown; Point shownAt; double alpha; int dir; DateTime last;
        readonly System.Windows.Forms.Timer fade;
        public Bitmap Picture { get { return shown; } } // self-test

        public TabTip()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Window Tabs tip";
            Bounds = new Rectangle(-32000, -32000, 10, 10);
            CreateHandle();
            fade = new System.Windows.Forms.Timer();
            fade.Interval = 15;
            fade.Tick += delegate { Step(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= N.WS_EX_LAYERED | N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE | N.WS_EX_TRANSPARENT | N.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        // centerX, top: where the tip's top-center goes, in screen pixels. work: keeps it on screen.
        public void ShowTip(string text, int centerX, int top, Rectangle work, bool dark, double s)
        {
            // Like Windows 11's own tooltips: Segoe UI at 12 px, its colours, on an opaque card so the text gets
            // ClearType like the rest of Windows. A long title wraps onto more lines instead of ending in dots.
            int pad = (int)Math.Round(9 * s), vpad = (int)Math.Round(6 * s), m = (int)(8 * s), maxW = (int)(480 * s);
            using (var f = new Font("Segoe UI", (float)Math.Round(12 * s), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Word;
                Size sz;
                using (var tmp = new Bitmap(1, 1)) using (var g0 = Graphics.FromImage(tmp))
                {
                    g0.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    sz = Size.Ceiling(g0.MeasureString(text, f, maxW - 2 * pad, sf));
                }
                int w = Math.Min(maxW, sz.Width + 2 * pad);
                int h = Math.Max((int)(28 * s), sz.Height + 2 * vpad);
                var bmp = new Bitmap(w + 2 * m, h + 2 * m, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    var r = new RectangleF(m, m, w, h);
                    for (int i = 1; i <= 4; i++)
                    {
                        var sr = r; sr.Inflate(i * m / 5f, i * m / 6f); sr.Offset(0, m / 5f);
                        using (var p = Look.Round(sr, (float)(8 * s) + i)) using (var b = new SolidBrush(Color.FromArgb(dark ? 14 : 8, 0, 0, 0))) g.FillPath(b, p);
                    }
                    using (var p = Look.Round(r, (float)(8 * s)))
                    {
                        using (var b = new SolidBrush(dark ? Color.FromArgb(255, 44, 44, 44) : Color.FromArgb(255, 249, 249, 249))) g.FillPath(b, p);
                        using (var pen = new Pen(dark ? Color.FromArgb(255, 69, 69, 69) : Color.FromArgb(255, 224, 224, 224), 1f)) g.DrawPath(pen, p);
                    }
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    using (var b = new SolidBrush(dark ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(255, 27, 27, 27)))
                    {
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(text, f, b, new RectangleF(m + pad, m, w - 2 * pad, h), sf);
                    }
                }
                if (shown != null) shown.Dispose();
                shown = bmp;
                int x = Math.Max(work.Left, Math.Min(work.Right - bmp.Width, centerX - bmp.Width / 2));
                int y = Math.Min(work.Bottom - bmp.Height, top - m);
                shownAt = new Point(x, y);
            }
            if (!IsUp) alpha = Fx.On ? 0 : 1;
            IsUp = true; dir = 1; last = DateTime.UtcNow;
            Present();
            N.SetWindowPos(Handle, N.HWND_TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE | N.SWP_SHOWWINDOW);
            if (alpha < 1) fade.Start();
        }

        public void HideTip()
        {
            if (!IsUp) return;
            IsUp = false; dir = -1; last = DateTime.UtcNow;
            if (!Fx.On) { alpha = 0; fade.Stop(); N.ShowWindow(Handle, N.SW_HIDE); return; }
            fade.Start();
        }

        void Step()
        {
            var now = DateTime.UtcNow;
            double ms = Math.Max(1, (now - last).TotalMilliseconds);
            last = now;
            alpha += dir > 0 ? ms / 120 : -ms / 110;
            if (alpha >= 1) { alpha = 1; fade.Stop(); }
            if (alpha <= 0) { alpha = 0; fade.Stop(); N.ShowWindow(Handle, N.SW_HIDE); return; }
            Present();
        }

        void Present()
        {
            if (shown == null) return;
            Look.Present(Handle, shown, shownAt, (byte)Math.Round(255 * Fx.Ease(alpha)));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { fade.Stop(); fade.Dispose(); if (shown != null) shown.Dispose(); shown = null; }
            base.Dispose(disposing);
        }
    }

    // ======================================================================
    // The one-time "Hold Shift to make tabs" card
    // ======================================================================

    // A calm card in the bottom corner, like a Windows 11 notification, shown the first time Window Tabs runs:
    // grouping needs Shift held while you drag. Shown once (shift-tip.txt marks it seen), never steals focus.
    class ShiftTip : Form
    {
        public const string Title = "Hold Shift to make tabs";
        public const string Body = "To put two windows together as tabs, hold Shift while you drag one onto the other's title bar. Without Shift, windows move like they always do.";
        public const string Key = "Shift";

        readonly Settings s;
        readonly string settingsExe; // the toolkit, to open its Window Tabs page; null when it isn't installed
        double sc = 1;
        bool dark;
        Rectangle work;
        Bitmap shown;
        Point at;
        int shadow;
        Rectangle card, closeBox, gotIt, settings;
        string hover = "", pressed = "";
        double alpha; int dir; DateTime last;
        readonly System.Windows.Forms.Timer fade;
        public Action Closed2;
        public Bitmap Picture { get { return shown; } } // self-test

        public ShiftTip(Settings s, string settingsExe)
        {
            this.s = s;
            this.settingsExe = settingsExe;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Window Tabs: hold Shift to make tabs";
            Bounds = new Rectangle(-32000, -32000, 10, 10);
            CreateHandle();
            fade = new System.Windows.Forms.Timer();
            fade.Interval = 15;
            fade.Tick += delegate { Step(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= N.WS_EX_LAYERED | N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE | N.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        // Draws the card for a theme and scale, placed in the bottom-right corner of 'work' (screen pixels).
        public void Layout(bool dark, double scale, Rectangle work)
        {
            this.dark = dark; sc = scale; this.work = work;
            Render();
        }

        int P(double v) { return (int)Math.Round(v * sc); }

        static double Lum(Color c)
        {
            Func<int, double> ch = delegate(int v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
            return 0.2126 * ch(c.R) + 0.7152 * ch(c.G) + 0.0722 * ch(c.B);
        }
        public static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb(255, (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        // Like Windows' accent buttons: a lighter accent with dark text in dark mode, a deeper one with white text in light mode.
        public static void AccentButton(Color accent, bool dark, out Color fill, out Color text)
        {
            fill = dark ? Mix(accent, Color.White, 0.42) : Mix(accent, Color.Black, 0.12);
            Color black = Color.FromArgb(255, 0, 0, 0), white = Color.White;
            text = Contrast(fill, black) >= Contrast(fill, white) ? black : white;
            // Keep the label easy to read whatever the accent is.
            for (int i = 0; i < 6 && Contrast(fill, text) < 4.5; i++) fill = text == white ? Mix(fill, Color.Black, 0.15) : Mix(fill, Color.White, 0.15);
        }

        public static Color CardBack(bool dark) { return dark ? Color.FromArgb(255, 44, 44, 44) : Color.FromArgb(255, 249, 249, 249); }
        public static Color TitleText(bool dark) { return dark ? Color.White : Color.FromArgb(255, 27, 27, 27); }
        public static Color BodyText(bool dark) { return dark ? Color.FromArgb(255, 207, 207, 207) : Color.FromArgb(255, 92, 92, 92); }

        void Render()
        {
            int w = P(368), pad = P(20), gap = P(8), btnH = P(32), keyH = P(28);
            shadow = P(18);
            using (var titleF = new Font("Segoe UI Semibold", P(15), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var bodyF = new Font("Segoe UI", P(13), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var keyF = new Font("Segoe UI Semibold", P(12), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var btnF = new Font("Segoe UI", P(13), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Word; // wraps between words, never ends in dots
                Size keySz, bodySz;
                using (var tmp = new Bitmap(1, 1)) using (var g0 = Graphics.FromImage(tmp))
                {
                    g0.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    keySz = Size.Ceiling(g0.MeasureString(Key, keyF));
                    bodySz = Size.Ceiling(g0.MeasureString(Body, bodyF, w - 2 * pad, sf));
                }
                int keyW = keySz.Width + P(22);
                int titleTop = pad, bodyTop = titleTop + keyH + P(12), btnTop = bodyTop + bodySz.Height + P(18);
                int h = btnTop + btnH + pad;
                card = new Rectangle(shadow, shadow, w, h);
                closeBox = new Rectangle(card.Right - P(8) - P(32), card.Top + P(8), P(32), P(32));
                bool two = settingsExe != null;
                int bw = two ? (w - 2 * pad - gap) / 2 : w - 2 * pad;
                settings = two ? new Rectangle(card.Left + pad, card.Top + btnTop, bw, btnH) : Rectangle.Empty;
                gotIt = new Rectangle(card.Right - pad - bw, card.Top + btnTop, bw, btnH);

                var bmp = new Bitmap(w + 2 * shadow, h + 2 * shadow, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.None;
                    g.Clear(Color.Transparent);
                    // soft shadow, like Windows' flyouts
                    for (int i = 1; i <= 6; i++)
                    {
                        var sr = new RectangleF(card.X, card.Y, card.Width, card.Height);
                        sr.Inflate(i * shadow / 7f, i * shadow / 8f); sr.Offset(0, shadow / 5f);
                        using (var p = Look.Round(sr, P(8) + i * 2)) using (var b = new SolidBrush(Color.FromArgb(dark ? 13 : 7, 0, 0, 0))) g.FillPath(b, p);
                    }
                    var cr = new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1, card.Height - 1);
                    using (var p = Look.Round(cr, P(8)))
                    {
                        using (var b = new SolidBrush(CardBack(dark))) g.FillPath(b, p);
                        using (var pen = new Pen(dark ? Color.FromArgb(255, 69, 69, 69) : Color.FromArgb(255, 224, 224, 224), 1f)) g.DrawPath(pen, p);
                    }

                    // the Shift key, drawn like a keycap
                    var kr = new RectangleF(card.Left + pad + 0.5f, card.Top + titleTop + 0.5f, keyW - 1, keyH - 1 - P(2));
                    using (var p = Look.Round(new RectangleF(kr.X, kr.Y + P(2), kr.Width, kr.Height), P(6)))
                    using (var b = new SolidBrush(dark ? Color.FromArgb(255, 24, 24, 24) : Color.FromArgb(255, 200, 200, 204))) g.FillPath(b, p);
                    using (var p = Look.Round(kr, P(6)))
                    {
                        using (var b = new SolidBrush(dark ? Color.FromArgb(255, 64, 64, 64) : Color.White)) g.FillPath(b, p);
                        using (var pen = new Pen(dark ? Color.FromArgb(255, 88, 88, 88) : Color.FromArgb(255, 212, 212, 216), 1f)) g.DrawPath(pen, p);
                    }
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; // the card is opaque, so text gets ClearType like Windows' own
                    using (var c = new StringFormat()) using (var b = new SolidBrush(TitleText(dark)))
                    {
                        c.Alignment = StringAlignment.Center; c.LineAlignment = StringAlignment.Center;
                        g.DrawString(Key, keyF, b, new RectangleF(kr.X, kr.Y, kr.Width, kr.Height), c);
                    }

                    // title, on the keycap's line
                    using (var c = new StringFormat()) using (var b = new SolidBrush(TitleText(dark)))
                    {
                        c.LineAlignment = StringAlignment.Center; c.FormatFlags = StringFormatFlags.NoWrap;
                        g.DrawString(Title, titleF, b, new RectangleF(card.Left + pad + keyW + P(10), card.Top + titleTop, closeBox.Left - (card.Left + pad + keyW + P(10)), keyH), c);
                    }

                    using (var b = new SolidBrush(BodyText(dark)))
                        g.DrawString(Body, bodyF, b, new RectangleF(card.Left + pad, card.Top + bodyTop, w - 2 * pad, bodySz.Height + P(4)), sf);

                    // close: a light shade on hover, no hand pointer
                    if (hover == "close" || pressed == "close")
                        using (var p = Look.Round(closeBox, P(4))) using (var b = new SolidBrush(dark ? Color.FromArgb(pressed == "close" ? 14 : 24, 255, 255, 255) : Color.FromArgb(pressed == "close" ? 14 : 24, 0, 0, 0))) g.FillPath(b, p);
                    float cx = closeBox.Left + closeBox.Width / 2f, cy = closeBox.Top + closeBox.Height / 2f, d = P(5);
                    using (var pen = new Pen(BodyText(dark), Math.Max(1f, (float)sc)))
                    {
                        g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                        g.DrawLine(pen, cx - d, cy + d, cx + d, cy - d);
                    }

                    if (two) Button(g, settings, "Settings", false, btnF);
                    Button(g, gotIt, "Got it", true, btnF);
                }
                if (shown != null) shown.Dispose();
                shown = bmp;
                at = new Point(work.Right - bmp.Width + shadow - P(12), work.Bottom - bmp.Height + shadow - P(12));
            }
        }

        void Button(Graphics g, Rectangle r, string text, bool accent, Font f)
        {
            string id = accent ? "gotit" : "settings";
            Color fill, fore, edge;
            if (accent)
            {
                AccentButton(Look.Accent(s, null), dark, out fill, out fore);
                edge = fill;
                if (hover == id) fill = Mix(fill, CardBack(dark), 0.12);
                if (pressed == id) fill = Mix(fill, CardBack(dark), 0.24);
            }
            else
            {
                fill = dark ? Color.FromArgb(255, 55, 55, 55) : Color.White;
                edge = dark ? Color.FromArgb(255, 72, 72, 72) : Color.FromArgb(255, 220, 220, 224);
                fore = TitleText(dark);
                if (hover == id) fill = dark ? Color.FromArgb(255, 61, 61, 61) : Color.FromArgb(255, 246, 246, 246);
                if (pressed == id) fill = dark ? Color.FromArgb(255, 50, 50, 50) : Color.FromArgb(255, 240, 240, 240);
            }
            var rr = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            using (var p = Look.Round(rr, P(4)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                using (var pen = new Pen(edge, 1f)) g.DrawPath(pen, p);
            }
            using (var c = new StringFormat()) using (var b = new SolidBrush(fore))
            {
                c.Alignment = StringAlignment.Center; c.LineAlignment = StringAlignment.Center;
                g.DrawString(text, f, b, new RectangleF(r.X, r.Y, r.Width, r.Height), c);
            }
        }

        public void Pop()
        {
            alpha = Fx.On ? 0 : 1; dir = 1; last = DateTime.UtcNow;
            Present();
            N.SetWindowPos(Handle, N.HWND_TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE | N.SWP_SHOWWINDOW);
            if (alpha < 1) fade.Start();
        }

        public void Dismiss()
        {
            if (dir < 0) return;
            dir = -1; last = DateTime.UtcNow;
            if (!Fx.On) { alpha = 0; Done(); return; }
            fade.Start();
        }

        void Done()
        {
            fade.Stop();
            N.ShowWindow(Handle, N.SW_HIDE);
            if (Closed2 != null) { var a = Closed2; Closed2 = null; a(); }
        }

        void Step()
        {
            var now = DateTime.UtcNow;
            double ms = Math.Max(1, (now - last).TotalMilliseconds);
            last = now;
            alpha += dir > 0 ? ms / 220 : -ms / 160;
            if (alpha >= 1) { alpha = 1; fade.Stop(); }
            if (alpha <= 0) { alpha = 0; Done(); return; }
            Present();
        }

        void Present()
        {
            if (shown == null) return;
            double e = Fx.Ease(alpha);
            // eases in with a small rise, like Windows' notifications
            Look.Present(Handle, shown, new Point(at.X, at.Y + (int)Math.Round((1 - e) * P(10))), (byte)Math.Round(255 * e));
        }

        string Hit(Point p)
        {
            if (closeBox.Contains(p)) return "close";
            if (gotIt.Contains(p)) return "gotit";
            if (settings.Contains(p)) return "settings";
            return "";
        }

        void Redraw() { Render(); if (dir > 0) Present(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string h = Hit(e.Location);
            if (h != hover) { hover = h; Redraw(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != "" || pressed != "") { hover = ""; pressed = ""; Redraw(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = Hit(e.Location);
            if (pressed != "") Redraw();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            string p = pressed, h = Hit(e.Location);
            pressed = "";
            if (p == "" || p != h) { Redraw(); return; }
            if (p == "settings")
            {
                try { Process.Start(new ProcessStartInfo(settingsExe, "--settings --page windowtabs") { UseShellExecute = false }); }
                catch (Exception ex) { Program.Log("Couldn't open the toolkit: " + ex.Message); }
            }
            Dismiss();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { fade.Stop(); fade.Dispose(); if (shown != null) shown.Dispose(); shown = null; }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------ when to show it

        public static string MarkPath(string dir) { return Path.Combine(dir, "shift-tip.txt"); }

        // Called once at start. Waits a few seconds so it doesn't land on top of sign-in, and while a
        // full-screen app (a game, a video) is in front, then shows the card once.
        public static void Schedule(Manager m)
        {
            string mark = MarkPath(m.Dir);
            if (File.Exists(mark)) return;
            var t = new System.Windows.Forms.Timer();
            t.Interval = 4000;
            int tries = 0;
            t.Tick += delegate
            {
                tries++;
                if (File.Exists(mark)) { t.Stop(); t.Dispose(); return; }
                if (!m.S.DragToGroup || !m.S.HoldShift) { t.Stop(); t.Dispose(); Files.WriteAll(mark, "seen " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + Environment.NewLine); return; } // nothing to explain
                if (FullScreenInFront() && tries < 900) return; // look again in a few seconds (gives up waiting after an hour)
                t.Stop(); t.Dispose();
                Files.WriteAll(mark, "shown " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + Environment.NewLine);
                try { Show(m); } catch (Exception ex) { Program.Log("Shift card: " + ex.Message); }
            };
            t.Start();
        }

        static void Show(Manager m)
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"OysterToolkit\OysterToolkit.exe");
            var tip = new ShiftTip(m.S, File.Exists(exe) ? exe : null);
            double scale = 1;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            try
            {
                IntPtr tray = N.FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero) { uint d = N.GetDpiForWindow(tray); if (d > 0) scale = d / 96.0; wa = W.Monitor(tray).rcWork.ToRect(); }
            }
            catch { }
            tip.Layout(Look.Dark(m.S), scale, wa);
            tip.Closed2 = delegate { tip.BeginInvoke((MethodInvoker)delegate { tip.Close(); tip.Dispose(); }); };
            tip.Pop();
            Program.Log("Showed the hold-Shift card.");
        }

        static bool FullScreenInFront()
        {
            IntPtr fg = N.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            string cls = W.ClassOf(fg);
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;
            var mon = W.Monitor(fg).rcMonitor.ToRect();
            var b = W.Bounds(fg);
            return b.Left <= mon.Left && b.Top <= mon.Top && b.Right >= mon.Right && b.Bottom >= mon.Bottom;
        }
    }

    class DropHint : Form
    {
        public bool IsUp;           // showing (or fading in); false the moment it starts to fade out
        Rectangle at = Rectangle.Empty;
        string atLabel = "";
        Bitmap shown;               // what is on screen, kept for the fade
        Point shownAt;
        double alpha;               // 0..1 before easing
        int dir;                    // +1 fading in, -1 fading out
        DateTime lastStep;
        readonly System.Windows.Forms.Timer fade;
        const double FadeInMs = 110, FadeOutMs = 140;

        public DropHint()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Window Tabs drop";
            Bounds = new Rectangle(-32000, -32000, 10, 10);
            CreateHandle();
            fade = new System.Windows.Forms.Timer();
            fade.Interval = 15;
            fade.Tick += delegate { Step(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= N.WS_EX_LAYERED | N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE | N.WS_EX_TRANSPARENT | N.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { fade.Stop(); fade.Dispose(); if (shown != null) shown.Dispose(); shown = null; }
            base.Dispose(disposing);
        }

        public void ShowAt(Rectangle band, Color accent, double s, string label)
        {
            if (IsUp && band == at && label == atLabel) return;
            bool fresh = !IsUp && alpha <= 0;
            at = band;
            atLabel = label;
            int w = Math.Max(40, band.Width), h = Math.Max(20, band.Height);
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                float inset = (float)(2 * s);
                var r = new RectangleF(inset, inset, w - 2 * inset, h - 2 * inset);
                using (var p = Look.Round(r, (float)(10 * s)))
                {
                    using (var b = new SolidBrush(Color.FromArgb(70, accent))) g.FillPath(b, p);
                    using (var pen = new Pen(Color.FromArgb(230, accent), (float)(2 * s))) g.DrawPath(pen, p);
                }
                using (var f = new Font("Segoe UI Semibold", (float)(12.5 * s), FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    var size = g.MeasureString(label, f);
                    float pw = size.Width + (float)(28 * s), ph = Math.Min(r.Height - 4, (float)(26 * s));
                    var pill = new RectangleF((w - pw) / 2f, (h - ph) / 2f, pw, ph);
                    using (var p = Look.Round(pill, ph / 2f))
                    using (var b = new SolidBrush(accent)) g.FillPath(b, p);
                    using (var sf = new StringFormat())
                    using (var b = new SolidBrush(Look.Light(accent) ? Color.Black : Color.White))
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(label, f, b, pill, sf);
                    }
                }
            }
            if (shown != null) shown.Dispose();
            shown = bmp;
            shownAt = band.Location;
            IsUp = true;
            dir = 1;
            if (fresh) alpha = 0;
            Present();
            N.SetWindowPos(Handle, N.HWND_TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE | N.SWP_SHOWWINDOW);
            lastStep = DateTime.UtcNow;
            if (alpha < 1) fade.Start();
        }

        // Starts a soft fade out. A drop made from now on doesn't count.
        public void HideHint()
        {
            if (!IsUp) return;
            IsUp = false;
            at = Rectangle.Empty;
            atLabel = "";
            dir = -1;
            lastStep = DateTime.UtcNow;
            fade.Start();
        }

        // Gone at once, no fade (used when a drop has just been made, the tabs take over the spot).
        public void HideNow()
        {
            IsUp = false;
            at = Rectangle.Empty;
            atLabel = "";
            fade.Stop();
            alpha = 0;
            N.ShowWindow(Handle, N.SW_HIDE);
        }

        void Step()
        {
            var now = DateTime.UtcNow;
            double ms = Math.Max(1, (now - lastStep).TotalMilliseconds);
            lastStep = now;
            alpha += dir > 0 ? ms / FadeInMs : -ms / FadeOutMs;
            if (alpha >= 1) { alpha = 1; fade.Stop(); }
            if (alpha <= 0) { alpha = 0; fade.Stop(); N.ShowWindow(Handle, N.SW_HIDE); return; }
            Present();
        }

        void Present()
        {
            if (shown == null) return;
            double e = alpha * alpha * (3 - 2 * alpha); // ease in and out
            Look.Present(Handle, shown, shownAt, (byte)Math.Round(255 * Math.Max(0, Math.Min(1, e))));
        }
    }

    // ======================================================================
    // Asks for a name when saving a group
    // ======================================================================

    class SaveDialog : Form
    {
        public readonly TextBox NameBox = new TextBox();
        public readonly CheckBox KeepBox = new CheckBox();

        public SaveDialog(string suggested, bool dark)
        {
            Text = "Save group";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = true;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(380, 178);
            Color back = dark ? Color.FromArgb(32, 33, 38) : Color.FromArgb(250, 250, 252);
            Color fore = dark ? Color.FromArgb(236, 237, 242) : Color.FromArgb(24, 26, 32);
            BackColor = back; ForeColor = fore;

            var label = new Label();
            label.Text = "Name this group";
            label.Font = new Font("Segoe UI Semibold", 11f);
            label.AutoSize = true;
            label.Location = new Point(18, 16);
            Controls.Add(label);

            NameBox.Text = suggested;
            NameBox.Location = new Point(20, 50);
            NameBox.Width = 340;
            NameBox.MaxLength = 60;
            if (dark) { NameBox.BackColor = Color.FromArgb(46, 47, 54); NameBox.ForeColor = fore; NameBox.BorderStyle = BorderStyle.FixedSingle; }
            Controls.Add(NameBox);

            KeepBox.Text = "Keep these apps together: when one opens, it joins the others";
            KeepBox.Location = new Point(20, 86);
            KeepBox.Size = new Size(350, 40);
            Controls.Add(KeepBox);

            var ok = new Button(); ok.Text = "Save"; ok.DialogResult = DialogResult.OK; ok.Location = new Point(194, 134); ok.Size = new Size(80, 30);
            var cancel = new Button(); cancel.Text = "Cancel"; cancel.DialogResult = DialogResult.Cancel; cancel.Location = new Point(282, 134); cancel.Size = new Size(80, 30);
            if (dark) foreach (var b in new[] { ok, cancel }) { b.FlatStyle = FlatStyle.Flat; b.BackColor = Color.FromArgb(52, 53, 60); b.ForeColor = fore; b.FlatAppearance.BorderColor = Color.FromArgb(80, 82, 90); }
            Controls.Add(ok); Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
            var p = Cursor.Position;
            var wa = Screen.FromPoint(p).WorkingArea;
            Location = new Point(Math.Max(wa.Left, Math.Min(wa.Right - Width, p.X - Width / 2)), Math.Max(wa.Top, Math.Min(wa.Bottom - Height, p.Y + 20)));
            Shown += delegate { Activate(); NameBox.SelectAll(); NameBox.Focus(); };
        }
    }

    // ======================================================================
    // The hidden window that receives shortcuts and commands from the tray app
    // ======================================================================

    class Host : NativeWindow
    {
        public const string Title = "WindowTabs.Host.5c1e";
        readonly Manager mgr;
        public Host(Manager m)
        {
            mgr = m;
            var cp = new CreateParams();
            cp.Caption = Title;
            cp.Style = 0;
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            try
            {
                if (m.Msg == N.WM_HOTKEY) { mgr.OnHotkey(m.WParam.ToInt32()); return; }
                if (m.Msg == N.WM_COPYDATA)
                {
                    var cds = (N.COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(N.COPYDATASTRUCT));
                    // The sender counts the closing NUL in cbData: drop it, or the last word ("ungroup\0") never matches.
                    string cmd = cds.cbData > 0 ? Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2).TrimEnd('\0') : "";
                    m.Result = new IntPtr(mgr.Command(cmd) ? 2 : 1); // 2: a "show" or "istab" that found the tab
                    return;
                }
                if (m.Msg == N.WM_QUERYENDSESSION) { mgr.ShowAll(false); m.Result = new IntPtr(1); return; }
            }
            catch (Exception ex) { Program.Log("Host: " + ex.Message); }
            base.WndProc(ref m);
        }
    }

    // ======================================================================
    // Apps for the "+" button: the same list as Start's "All apps" (desktop and Store apps)
    // ======================================================================

    static class AppCatalog
    {
        public class App
        {
            public string Name = "", Id = "", ExeName = "";
            public Bitmap Icon; public bool IconTried;
        }

        static List<App> apps;
        static DateTime loadedAt;
        static bool loading;
        static readonly object gate = new object();

        public static List<App> Apps { get { lock (gate) return apps; } }

        // Reads the list in the background (it takes a moment), at most every few minutes.
        public static void Warm()
        {
            lock (gate)
            {
                if (loading || apps != null && (DateTime.UtcNow - loadedAt).TotalMinutes < 5) return;
                loading = true;
            }
            var t = new Thread(delegate()
            {
                List<App> l = null;
                try { l = Load(); } catch (Exception ex) { Program.Log("Couldn't list apps: " + ex.Message); }
                if (l != null)
                {
                    // Keep the icons the old list already had, then fetch the rest here, so scrolling the list never
                    // waits on the shell for an icon (that made it stutter).
                    var old = Apps;
                    if (old != null)
                    {
                        var had = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
                        foreach (var o in old) if (o.IconTried && !had.ContainsKey(o.Id)) had[o.Id] = o;
                        foreach (var a in l) { App o; if (had.TryGetValue(a.Id, out o)) { a.Icon = o.Icon; a.IconTried = true; } }
                    }
                }
                lock (gate) { if (l != null) { apps = l; loadedAt = DateTime.UtcNow; } loading = false; }
                if (l != null) foreach (var a in l) { try { IconFor(a, IconPx); } catch { } }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        static object Call(object o, string name, System.Reflection.BindingFlags how, params object[] args)
        {
            return o.GetType().InvokeMember(name, how, null, o, args);
        }

        static List<App> Load()
        {
            var list = new List<App>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            try
            {
                var M = System.Reflection.BindingFlags.InvokeMethod; var P = System.Reflection.BindingFlags.GetProperty;
                object folder = Call(shell, "NameSpace", M, "shell:AppsFolder");
                if (folder == null) return list;
                object items = Call(folder, "Items", M);
                int n = (int)Call(items, "Count", P);
                for (int i = 0; i < n; i++)
                {
                    object it = Call(items, "Item", M, i);
                    if (it == null) continue;
                    string name = (Call(it, "Name", P) as string ?? "").Trim(), id = (Call(it, "Path", P) as string ?? "").Trim();
                    Marshal.ReleaseComObject(it);
                    if (name.Length == 0 || id.Length == 0 || !Wanted(name, id) || !seen.Add(name + "|" + id)) continue;
                    list.Add(new App { Name = name, Id = id, ExeName = ExeOf(id) });
                }
                Marshal.ReleaseComObject(items); Marshal.ReleaseComObject(folder);
            }
            finally { Marshal.ReleaseComObject(shell); }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        // Leaves out what isn't an app: uninstallers, readme files, web links and help.
        static bool Wanted(string name, string id)
        {
            string l = name.ToLowerInvariant(), i = id.ToLowerInvariant();
            if (l.Contains("uninstall") || l.Contains("readme") || l.Contains("read me") || l.StartsWith("release notes")) return false;
            if (i.StartsWith("http:") || i.StartsWith("https:")) return false;
            foreach (var ext in new[] { ".url", ".txt", ".chm", ".pdf", ".htm", ".html", ".ini", ".rtf", ".hlp", ".msc", ".log" })
                if (i.EndsWith(ext)) return false;
            return true;
        }

        // The program file an app runs, when its ID says (e.g. "...\OUTLOOK.EXE" or "Microsoft.Office.OUTLOOK.EXE.15").
        static string ExeOf(string id)
        {
            int k = id.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (k < 0) return "";
            int start = Math.Max(id.LastIndexOf('\\', k) + 1, id.LastIndexOf('.', Math.Max(0, k - 1)) + 1);
            if (start >= k) return "";
            return id.Substring(start, k - start) + ".exe";
        }

        public static bool Launch(App a)
        {
            try
            {
                if (Path.IsPathRooted(a.Id) && File.Exists(a.Id))
                {
                    var psi = new ProcessStartInfo(a.Id);
                    psi.UseShellExecute = true;
                    try { psi.WorkingDirectory = Path.GetDirectoryName(a.Id); } catch { }
                    Process.Start(psi);
                }
                else Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + a.Id) { UseShellExecute = true });
                return true;
            }
            catch (Exception ex) { Program.Log("Couldn't open " + a.Name + ": " + ex.Message); return false; }
        }

        // ---- icons, from Windows' own picture of each app

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bmp); }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public short bmPlanes, bmBitsPixel; public IntPtr bmBits; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory f);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, IntPtr buffer);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, IntPtr bits, IntPtr bmi, uint usage);
        static Guid IidFactory = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");

        public const int IconPx = 48; // fetched once at this size, drawn smaller

        // The icon if it's been fetched already, without waiting for it.
        public static Bitmap IconIfReady(App a) { return a.IconTried ? a.Icon : null; }

        public static Bitmap IconFor(App a, int px)
        {
            lock (a) return IconLocked(a, px);
        }

        static Bitmap IconLocked(App a, int px)
        {
            if (a.IconTried) return a.Icon;
            IShellItemImageFactory f = null;
            IntPtr hb = IntPtr.Zero;
            try
            {
                if (SHCreateItemFromParsingName("shell:AppsFolder\\" + a.Id, IntPtr.Zero, ref IidFactory, out f) != 0 || f == null) return null;
                if (f.GetImage(new SIZE { cx = px, cy = px }, 0x4, out hb) != 0 || hb == IntPtr.Zero) return null; // SIIGBF_ICONONLY
                a.Icon = WithAlpha(hb);
            }
            catch { }
            finally
            {
                a.IconTried = true;
                if (hb != IntPtr.Zero) N.DeleteObject(hb);
                if (f != null) Marshal.ReleaseComObject(f);
            }
            return a.Icon;
        }

        // A 32-bit bitmap from Windows, keeping its see-through edges (Image.FromHbitmap drops them).
        internal static Bitmap WithAlpha(IntPtr hb)
        {
            // The pixels are copied out with GetDIBits, asking for top-down rows. Reading them in place meant
            // guessing which way up the bitmap is stored, and Windows doesn't say reliably (GetObject reports a
            // positive height either way), so some icons came out upside down.
            int bsz = Marshal.SizeOf(typeof(BITMAP));
            IntPtr buf = Marshal.AllocHGlobal(bsz), bmi = Marshal.AllocHGlobal(44), px = IntPtr.Zero, dc = IntPtr.Zero;
            try
            {
                GetObject(hb, bsz, buf);
                var bm = (BITMAP)Marshal.PtrToStructure(buf, typeof(BITMAP));
                if (bm.bmBitsPixel != 32 || bm.bmWidth <= 0 || bm.bmHeight <= 0) return Image.FromHbitmap(hb);
                int w = bm.bmWidth, h = bm.bmHeight;
                for (int i = 0; i < 44; i++) Marshal.WriteByte(bmi, i, 0);
                Marshal.WriteInt32(bmi, 0, 40); Marshal.WriteInt32(bmi, 4, w); Marshal.WriteInt32(bmi, 8, -h); // negative: top row first
                Marshal.WriteInt16(bmi, 12, 1); Marshal.WriteInt16(bmi, 14, 32);
                px = Marshal.AllocHGlobal(w * h * 4);
                dc = N.GetDC(IntPtr.Zero);
                if (GetDIBits(dc, hb, 0, (uint)h, px, bmi, 0) != h) return Image.FromHbitmap(hb);
                using (var wrap = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, px))
                {
                    var copy = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(copy)) { g.Clear(Color.Transparent); g.DrawImageUnscaled(wrap, 0, 0); }
                    return copy;
                }
            }
            finally
            {
                if (dc != IntPtr.Zero) N.ReleaseDC(IntPtr.Zero, dc);
                if (px != IntPtr.Zero) Marshal.FreeHGlobal(px);
                Marshal.FreeHGlobal(bmi); Marshal.FreeHGlobal(buf);
            }
        }

        // ---- the apps opened with "+" lately (newest first)

        public static List<string> Recent(string dir)
        {
            var l = new List<string>();
            try
            {
                string f = Path.Combine(dir, "recent-apps.txt");
                if (File.Exists(f)) foreach (var line in File.ReadAllLines(f)) if (line.Trim().Length > 0) l.Add(line.Trim());
            }
            catch { }
            return l;
        }

        public static void Used(string dir, App a)
        {
            var l = Recent(dir);
            l.RemoveAll(x => string.Equals(x, a.Id, StringComparison.OrdinalIgnoreCase));
            l.Insert(0, a.Id);
            if (l.Count > 6) l.RemoveRange(6, l.Count - 6);
            try { Files.WriteAll(Path.Combine(dir, "recent-apps.txt"), string.Join("\r\n", l.ToArray()) + "\r\n"); } catch { }
        }
    }

    // The small flyout under the "+" button: a search box, the apps opened lately, then every app.
    class AppPicker : Form
    {
        readonly bool dark;
        readonly Color accent;
        readonly float sc;
        readonly string dir;
        readonly Action<AppCatalog.App> pick;
        readonly Font font, small, icons;
        readonly TextBox box;
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer(), anim = new System.Windows.Forms.Timer();
        class Row { public string Header; public AppCatalog.App App; }
        readonly List<Row> rows = new List<Row>();
        int sel = -1, hover = -1;
        float scroll, scrollTo;
        bool ready, chosen;
        const int Visible = 9;

        int S(double v) { return (int)Math.Round(v * sc); }
        int Pad { get { return S(8); } }
        int FieldH { get { return S(36); } }
        int RowH { get { return S(36); } }
        int HeadH { get { return S(28); } }
        Rectangle ListArea { get { int top = Pad + FieldH + S(6); return new Rectangle(Pad, top, ClientSize.Width - 2 * Pad, ClientSize.Height - top - Pad); } }

        public AppPicker(bool dark, Color accent, double scale, string dir, Action<AppCatalog.App> pick)
        {
            this.dark = dark; this.accent = accent; this.dir = dir; this.pick = pick;
            sc = (float)Math.Max(1.0, scale);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            DoubleBuffered = true;
            Text = "Window Tabs new tab";
            BackColor = dark ? Color.FromArgb(44, 44, 44) : Color.FromArgb(249, 249, 249);
            font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            small = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            string iconFace = "Segoe MDL2 Assets";
            foreach (var f in FontFamily.Families) if (f.Name == "Segoe Fluent Icons") { iconFace = f.Name; break; }
            icons = new Font(iconFace, 10f, FontStyle.Regular, GraphicsUnit.Point);
            ClientSize = new Size(S(320), Pad + FieldH + S(6) + Visible * RowH + Pad);

            box = new TextBox();
            box.BorderStyle = BorderStyle.None;
            box.Font = font;
            box.BackColor = FieldColor;
            box.ForeColor = dark ? Color.White : Color.FromArgb(27, 27, 27);
            box.Location = new Point(Pad + S(34), Pad + (FieldH - box.PreferredHeight) / 2);
            box.Width = ClientSize.Width - 2 * Pad - S(44);
            box.TextChanged += delegate { Build(); };
            Controls.Add(box);

            watch.Interval = 150;
            watch.Tick += delegate
            {
                if (IsDisposed) return;
                var fg = N.GetForegroundWindow();
                if (fg != Handle && fg != box.Handle) Close();
                if (!ready && AppCatalog.Apps != null) Build();
            };
            // Eased by the time that really passed, not per tick: Windows' timer ticks unevenly (every 10 to 16 ms),
            // and a fixed step per tick made the glide judder. A finer system timer runs only while it moves.
            anim.Interval = 8;
            anim.Tick += delegate
            {
                double now = clock.Elapsed.TotalMilliseconds, dt = Math.Max(1, Math.Min(50, now - lastFrame));
                lastFrame = now;
                float k = (float)(1 - Math.Exp(-dt / 55.0)), kb = (float)(1 - Math.Exp(-dt / 40.0));
                float d = scrollTo - scroll;
                bool moving = false;
                if (Math.Abs(d) < 0.5f) scroll = scrollTo; else { scroll += d * k; moving = true; }
                float bt = barHot || barDrag ? 1 : 0, bd = bt - barW;
                if (Math.Abs(bd) < 0.03f) barW = bt; else { barW += bd * kb; moving = true; }
                if (!moving) StopAnim();
                Invalidate();
                Update(); // draw now, on this tick, rather than whenever the paint message gets its turn
            };
            AppCatalog.Warm();
            Build();
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] static extern IntPtr SendText(IntPtr h, int msg, IntPtr w, string l);

        Color FieldColor { get { return dark ? Color.FromArgb(56, 56, 56) : Color.FromArgb(255, 255, 255); } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= N.WS_EX_TOOLWINDOW;
                cp.ClassStyle |= 0x00020000; // drop shadow
                return cp;
            }
        }

        public void ShowBelow(Rectangle plus)
        {
            var area = Screen.FromPoint(plus.Location).WorkingArea;
            int x = plus.Left, y = plus.Bottom + S(6);
            if (x + Width > area.Right) x = area.Right - Width - S(4);
            bool above = y + Height > area.Bottom;
            if (above) y = Math.Max(area.Top, plus.Top - Height - S(6));
            Location = new Point(Math.Max(area.Left, x), y);
            int rise = above ? S(6) : -S(6);
            Fx.SoftClose(this, rise);
            Fx.Open(this, rise);
            N.SetForegroundWindow(Handle);
            Activate();
            box.Focus();
            watch.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { int round = 2; N.DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
            try { int d = dark ? 1 : 0; N.DwmSetWindowAttribute(Handle, 20, ref d, 4); } catch { }
            try { SendText(box.Handle, 0x1501, new IntPtr(1), "Search apps"); } catch { } // EM_SETCUEBANNER
        }

        // Fills the list: the apps opened lately and then all of them, or the ones that match what's typed.
        void Build()
        {
            rows.Clear();
            var all = AppCatalog.Apps;
            ready = all != null;
            string q = box.Text.Trim();
            if (all != null)
            {
                if (q.Length == 0)
                {
                    var recent = new List<AppCatalog.App>();
                    foreach (var id in AppCatalog.Recent(dir))
                        foreach (var a in all) if (string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) { recent.Add(a); break; }
                    if (recent.Count > 0)
                    {
                        rows.Add(new Row { Header = "Recent" });
                        foreach (var a in recent) rows.Add(new Row { App = a });
                        rows.Add(new Row { Header = "All apps" });
                    }
                    foreach (var a in all) rows.Add(new Row { App = a });
                }
                else
                {
                    var scored = new List<KeyValuePair<int, AppCatalog.App>>();
                    string l = q.ToLowerInvariant();
                    foreach (var a in all)
                    {
                        string n = a.Name.ToLowerInvariant();
                        int k = n.IndexOf(l, StringComparison.Ordinal);
                        if (k < 0) continue;
                        int score = k == 0 ? 0 : (n[k - 1] == ' ' || n[k - 1] == '-' || n[k - 1] == '(') ? 1 : 2;
                        scored.Add(new KeyValuePair<int, AppCatalog.App>(score, a));
                    }
                    scored.Sort((x, y) => x.Key != y.Key ? x.Key.CompareTo(y.Key) : string.Compare(x.Value.Name, y.Value.Name, StringComparison.CurrentCultureIgnoreCase));
                    foreach (var kv in scored) rows.Add(new Row { App = kv.Value });
                }
            }
            sel = -1;
            for (int i = 0; i < rows.Count; i++) if (rows[i].App != null) { sel = i; break; }
            scroll = scrollTo = 0;
            hover = -1;
            Invalidate();
        }

        int RowTop(int i) { int y = 0; for (int k = 0; k < i; k++) y += rows[k].Header != null ? HeadH : RowH; return y; }
        int Total { get { return RowTop(rows.Count); } }
        float MaxScroll { get { return Math.Max(0, Total - ListArea.Height); } }

        int RowAt(Point p)
        {
            var la = ListArea;
            if (!la.Contains(p)) return -1;
            float y = p.Y - la.Top + scroll;
            int top = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                int h = rows[i].Header != null ? HeadH : RowH;
                if (y >= top && y < top + h) return rows[i].App != null ? i : -1;
                top += h;
            }
            return -1;
        }

        void ScrollTo(float v)
        {
            scrollTo = Math.Max(0, Math.Min(MaxScroll, v));
            if (!Fx.On) { scroll = scrollTo; Invalidate(); return; }
            StartAnim();
        }

        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
        readonly Stopwatch clock = Stopwatch.StartNew();
        double lastFrame;
        bool fineTimer;

        void StartAnim()
        {
            if (anim.Enabled) return;
            lastFrame = clock.Elapsed.TotalMilliseconds - 8;
            if (!fineTimer) { try { timeBeginPeriod(1); fineTimer = true; } catch { } }
            anim.Start();
        }

        void StopAnim()
        {
            anim.Stop();
            if (fineTimer) { try { timeEndPeriod(1); } catch { } fineTimer = false; }
        }


        void KeepInView(int i)
        {
            if (i < 0) return;
            int top = RowTop(i), h = RowH, view = ListArea.Height;
            // a header just above the first row comes along into view
            if (i > 0 && rows[i - 1].Header != null) { top -= HeadH; h += HeadH; }
            if (top < scrollTo) ScrollTo(top);
            else if (top + h > scrollTo + view) ScrollTo(top + h - view);
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            if (k == Keys.Down || k == Keys.Up)
            {
                int d = k == Keys.Down ? 1 : -1;
                for (int i = sel + d; i >= 0 && i < rows.Count; i += d) if (rows[i].App != null) { sel = i; break; }
                KeepInView(sel);
                Invalidate();
                return true;
            }
            if (k == Keys.Enter) { Choose(sel); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollTo(scrollTo - e.Delta / 120f * RowH * 3);
        }

        protected override void WndProc(ref Message m)
        {
            // the wheel goes to the search box (it has the focus); the list scrolls instead
            if (m.Msg == N.WM_MOUSEWHEEL) { int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF); ScrollTo(scrollTo - delta / 120f * RowH * 3); return; }
            base.WndProc(ref m);
        }

        // ---- the scroll bar: slim at rest, wider under the pointer, and easy to grab (its zone is wider than it looks)
        float barW; bool barHot, barDrag, downOnBar; float dragOff;
        int BarZone { get { return S(16); } }
        bool InBar(Point p) { var la = ListArea; return MaxScroll > 0 && p.X >= la.Right - BarZone && p.X <= ClientSize.Width && p.Y >= la.Top && p.Y <= la.Bottom; }
        RectangleF Thumb()
        {
            var la = ListArea;
            float th = Math.Max(S(28), la.Height * (float)la.Height / Math.Max(1, Total));
            float ty = la.Top + (la.Height - th) * (MaxScroll > 0 ? scroll / MaxScroll : 0);
            float w = S(6) + S(4) * barW;
            return new RectangleF(la.Right - S(3) - w, ty, w, th);
        }
        void Animate() { if (!Fx.On) { barW = barHot || barDrag ? 1 : 0; Invalidate(); return; } StartAnim(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            downOnBar = e.Button == MouseButtons.Left && InBar(e.Location);
            if (!downOnBar) return;
            var t = Thumb();
            if (e.Y >= t.Top && e.Y <= t.Bottom) { barDrag = true; dragOff = e.Y - t.Top; Capture = true; Animate(); }
            else ScrollTo(scrollTo + (e.Y < t.Top ? -1 : 1) * ListArea.Height * 0.9f); // a page up or down
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (barDrag)
            {
                var la = ListArea; var t = Thumb();
                float room = Math.Max(1, la.Height - t.Height);
                scroll = scrollTo = Math.Max(0, Math.Min(MaxScroll, (e.Y - dragOff - la.Top) / room * MaxScroll));
                Invalidate();
                return;
            }
            bool hot = InBar(e.Location);
            if (hot != barHot) { barHot = hot; Animate(); }
            int h = hot ? -1 : RowAt(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (barHot && !barDrag) { barHot = false; Animate(); }
            if (hover != -1) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (barDrag) { barDrag = false; Capture = false; barHot = InBar(e.Location); Animate(); return; }
            if (downOnBar) { downOnBar = false; return; }
            if (e.Button == MouseButtons.Left) Choose(RowAt(e.Location));
        }

        void Choose(int i)
        {
            if (chosen || i < 0 || i >= rows.Count || rows[i].App == null) return;
            chosen = true;
            var a = rows[i].App;
            AppCatalog.Used(dir, a);
            Close();
            var t = new System.Windows.Forms.Timer { Interval = 10 };
            t.Tick += delegate { t.Stop(); t.Dispose(); try { pick(a); } catch (Exception ex) { Program.Log("New tab: " + ex.Message); } };
            t.Start();
        }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!IsDisposed && !ContainsFocus) Close(); }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            watch.Stop(); watch.Dispose(); StopAnim(); anim.Dispose();
            base.OnFormClosed(e);
            font.Dispose(); small.Dispose(); icons.Dispose();
            BeginInvoke(new MethodInvoker(Dispose));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            Color text = dark ? Color.White : Color.FromArgb(27, 27, 27);
            Color dim = dark ? Color.FromArgb(165, 165, 165) : Color.FromArgb(100, 100, 100);
            Color hot = dark ? Color.FromArgb(62, 62, 62) : Color.FromArgb(235, 235, 235);
            using (var pen = new Pen(dark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(215, 215, 215)))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            // the search field, with a line in the accent colour along its bottom like Windows' own boxes
            var field = new RectangleF(Pad, Pad, ClientSize.Width - 2 * Pad, FieldH);
            using (var p = Look.Round(field, S(5)))
            {
                using (var b = new SolidBrush(FieldColor)) g.FillPath(b, p);
                using (var pen = new Pen(dark ? Color.FromArgb(72, 72, 72) : Color.FromArgb(222, 222, 222))) g.DrawPath(pen, p);
            }
            using (var pen = new Pen(accent, Math.Max(1.5f, S(2))))
                g.DrawLine(pen, field.Left + S(4), field.Bottom - 1, field.Right - S(4), field.Bottom - 1);
            var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            using (var b = new SolidBrush(dim)) g.DrawString("", icons, b, new RectangleF(field.Left + S(10), field.Top, S(24), field.Height), sf);

            var la = ListArea;
            if (!ready || rows.Count == 0)
            {
                using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var b = new SolidBrush(dim))
                    g.DrawString(!ready ? "Finding your apps" : "No apps match “" + box.Text.Trim() + "”", font, b, new RectangleF(la.Left + S(10), la.Top, la.Width - S(20), S(80)), cf);
                sf.Dispose();
                return;
            }
            g.SetClip(la);
            int y = la.Top - (int)Math.Round(scroll);
            var wrap = new StringFormat { LineAlignment = StringAlignment.Center };
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                int h = row.Header != null ? HeadH : RowH;
                if (y + h >= la.Top && y <= la.Bottom)
                {
                    if (row.Header != null)
                        using (var b = new SolidBrush(dim)) g.DrawString(row.Header, small, b, new RectangleF(la.Left + S(10), y + S(4), la.Width - S(20), h - S(4)), sf);
                    else
                    {
                        var r = new Rectangle(la.Left, y, la.Width - (MaxScroll > 0 ? BarZone : S(6)), h);
                        if (i == hover || i == sel && hover < 0)
                            using (var p = Look.Round(new RectangleF(r.Left, r.Top + S(1), r.Width, r.Height - S(2)), S(4)))
                            using (var b = new SolidBrush(hot)) g.FillPath(b, p);
                        if (i == sel && hover < 0)
                            using (var p = Look.Round(new RectangleF(r.Left + S(1), r.Top + r.Height / 2f - S(8), S(3), S(16)), S(1.5)))
                            using (var b = new SolidBrush(accent)) g.FillPath(b, p);
                        int ic = S(20);
                        // while the list glides, only icons already fetched are drawn (the rest come in the background)
                        var icon = anim.Enabled ? AppCatalog.IconIfReady(row.App) : AppCatalog.IconFor(row.App, AppCatalog.IconPx);
                        var ir = new Rectangle(r.Left + S(12), r.Top + (r.Height - ic) / 2, ic, ic);
                        if (icon != null) g.DrawImage(icon, ir);
                        else using (var p = Look.Round(ir, S(4))) using (var b = new SolidBrush(Color.FromArgb(40, text))) g.FillPath(b, p);
                        // long names wrap onto a second line rather than being cut short
                        using (var b = new SolidBrush(text))
                            g.DrawString(row.App.Name, font, b, new RectangleF(r.Left + S(42), r.Top, r.Width - S(50), r.Height), wrap);
                    }
                }
                y += h;
            }
            g.ResetClip();
            // a slim scroll bar, when there's more than fits
            if (MaxScroll > 0)
            {
                var t = Thumb();
                // a faint track appears behind it while the pointer is on it
                if (barW > 0.02f)
                    using (var p = Look.Round(new RectangleF(t.X, la.Top, t.Width, la.Height), t.Width / 2f))
                    using (var b = new SolidBrush(dark ? Color.FromArgb((int)(28 * barW), 255, 255, 255) : Color.FromArgb((int)(22 * barW), 0, 0, 0))) g.FillPath(b, p);
                using (var p = Look.Round(t, t.Width / 2f))
                using (var b = new SolidBrush(dark ? Color.FromArgb((int)(110 + 60 * barW), 255, 255, 255) : Color.FromArgb((int)(95 + 55 * barW), 0, 0, 0))) g.FillPath(b, p);
            }
            wrap.Dispose(); sf.Dispose();
        }
    }

    class Pending
    {
        public string Saved = ""; public SavedTab Tab; public HashSet<IntPtr> Before; public DateTime Until;
        public Group Into; public string ExeName = ""; // an app opened with the "+" button: its first new window joins this group
        public string AppId = ""; // the app's ID from the Start menu, which a Store app's window also carries
        public IntPtr FrontAtStart;
    }

    // ======================================================================
    // Everything else: groups, switching, dragging, saving
    // ======================================================================

    class Manager : IDisposable
    {
        public Settings S = new Settings();
        public readonly string Dir, SettingsPath, GroupsPath, StatePath, StatusPath;
        public readonly List<Group> Groups = new List<Group>();
        public List<SavedGroup> SavedList = new List<SavedGroup>();
        readonly Dictionary<IntPtr, Group> byHwnd = new Dictionary<IntPtr, Group>();
        readonly Host host;
        readonly DropHint hint;
        readonly System.Windows.Forms.Timer tick, dragTimer, followTimer;
        readonly N.WinEventProc evProc;
        readonly List<IntPtr> hooks = new List<IntPtr>();
        readonly List<MethodInvoker> later = new List<MethodInvoker>();
        DateTime settingsStamp = DateTime.MinValue, groupsStamp = DateTime.MinValue, lastFileCheck = DateTime.MinValue;
        bool stateDirty, statusDirty, frozen;
        DateTime dirtyAt;
        DateTime followSince;
        Rectangle followFrame;
        IntPtr moving, candidate, detached, movingGroup; // movingGroup: a tabbed window being dragged or resized
        DateTime candidateSince;
        Size movingSize;
        bool movingByBar; // the move started on the title bar (or the window was maximized), so it can't be a resize
        DateTime sizeWaitSince = DateTime.MinValue; // a size change seen while the window was still away from the pointer
        Point grab;
        readonly Dictionary<IntPtr, DateTime> fresh = new Dictionary<IntPtr, DateTime>();
        readonly HashSet<IntPtr> known = new HashSet<IntPtr>(); // windows that existed before (never "new", even when shown again)
        readonly List<Pending> pending = new List<Pending>();
        readonly Dictionary<string, IntPtr> anchors = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
        bool hotkeysOk = true;
        IntPtr nearTopWindow; DateTime nearTopSince;
        public int HintsShown; // for the self-test
        public bool Quiet; // self-test: no files outside its folder, no dialogs

        public Manager(string dir)
        {
            Dir = dir;
            SettingsPath = Path.Combine(dir, "settings.ini");
            GroupsPath = Path.Combine(dir, "groups.ini");
            StatePath = Path.Combine(dir, "state.ini");
            StatusPath = Path.Combine(dir, "status.ini");
            host = new Host(this);
            hint = new DropHint();
            tick = new System.Windows.Forms.Timer();
            tick.Interval = 100;
            tick.Tick += delegate { Safe(Tick); };
            dragTimer = new System.Windows.Forms.Timer();
            dragTimer.Interval = 10;
            dragTimer.Tick += delegate { Safe(DragTick); };
            followTimer = new System.Windows.Forms.Timer();
            followTimer.Interval = 15;
            followTimer.Tick += delegate { Safe(FollowTick); };
            evProc = OnEvent;
        }

        static void Safe(MethodInvoker a)
        {
            try { a(); } catch (Exception ex) { Program.Log("Error: " + ex); }
        }

        public void Start(bool restore)
        {
            LoadFiles(true);
            foreach (var h in W.TopLevel()) known.Add(h);
            hooks.Add(N.SetWinEventHook(N.EVENT_SYSTEM_FOREGROUND, N.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, evProc, 0, 0, N.WINEVENT_OUTOFCONTEXT | N.WINEVENT_SKIPOWNPROCESS));
            hooks.Add(N.SetWinEventHook(N.EVENT_OBJECT_DESTROY, N.EVENT_OBJECT_HIDE, IntPtr.Zero, evProc, 0, 0, N.WINEVENT_OUTOFCONTEXT | N.WINEVENT_SKIPOWNPROCESS));
            hooks.Add(N.SetWinEventHook(N.EVENT_OBJECT_LOCATIONCHANGE, N.EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, evProc, 0, 0, N.WINEVENT_OUTOFCONTEXT | N.WINEVENT_SKIPOWNPROCESS));
            if (restore) RestoreState();
            AppJumps.Watch();
            tick.Start();
            WriteStatus();
        }

        public void Dispose()
        {
            tick.Stop();
            dragTimer.Stop();
            followTimer.Stop();
            W.RestoreAnimation();
            foreach (var h in hooks) if (h != IntPtr.Zero) N.UnhookWinEvent(h);
            hooks.Clear();
            N.UnregisterHotKey(host.Handle, 1);
            N.UnregisterHotKey(host.Handle, 2);
            foreach (var g in Groups) if (g.Strip != null) { g.Strip.Close(); g.Strip.Dispose(); }
            Groups.Clear();
            byHwnd.Clear();
            hint.Close();
            hint.Dispose();
            host.DestroyHandle();
        }

        public Group GroupOf(IntPtr h) { Group g; return byHwnd.TryGetValue(h, out g) ? g : null; }

        bool Ours(IntPtr h)
        {
            if (h == hint.Handle || h == host.Handle) return true;
            foreach (var g in Groups) if (g.Strip != null && g.Strip.Handle == h) return true;
            return false;
        }

        // ---------------------------------------------------------- files

        void LoadFiles(bool force)
        {
            var st = Files.Stamp(SettingsPath);
            if (force || st != settingsStamp)
            {
                settingsStamp = st;
                S = Settings.Load(SettingsPath);
                Taskbar.BadgeSize = S.BadgeSize;
                Taskbar.BadgeIcons = S.BadgeIcons;
                RegisterHotkeys();
                foreach (var g in Groups) if (g.Strip != null) g.Strip.Redraw();
                if (!force) Program.Log("Settings reloaded.");
            }
            var gs = Files.Stamp(GroupsPath);
            if (force || gs != groupsStamp)
            {
                groupsStamp = gs;
                SavedList = Saved.Load(GroupsPath);
                foreach (var g in Groups)
                {
                    if (g.Saved.Length == 0) continue;
                    var sg = FindSaved(g.Saved);
                    if (sg == null) g.Saved = "";
                }
                statusDirty = true;
            }
        }

        void RegisterHotkeys()
        {
            N.UnregisterHotKey(host.Handle, 1);
            N.UnregisterHotKey(host.Handle, 2);
            hotkeysOk = true;
            int mods, vk;
            if (Settings.ParseHotkey(S.NextTab, out mods, out vk) && !N.RegisterHotKey(host.Handle, 1, mods, vk)) { hotkeysOk = false; Program.Log("Another app already uses " + S.NextTab); }
            if (Settings.ParseHotkey(S.PrevTab, out mods, out vk) && !N.RegisterHotKey(host.Handle, 2, mods, vk)) { hotkeysOk = false; Program.Log("Another app already uses " + S.PrevTab); }
            statusDirty = true;
        }

        public SavedGroup FindSaved(string name)
        {
            foreach (var sg in SavedList) if (string.Equals(sg.Name, name, StringComparison.OrdinalIgnoreCase)) return sg;
            return null;
        }

        void Dirty() { stateDirty = true; statusDirty = true; dirtyAt = DateTime.UtcNow; }

        // ---------------------------------------------------------- events

        void OnEvent(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || idChild != 0 || h == IntPtr.Zero) return;
            try
            {
                Group g;
                switch (ev)
                {
                    case N.EVENT_OBJECT_LOCATIONCHANGE:
                        if (byHwnd.TryGetValue(h, out g) && g.Current != null && g.Current.H == h) UpdateStrip(g);
                        break;
                    case N.EVENT_OBJECT_NAMECHANGE:
                        if (byHwnd.TryGetValue(h, out g)) { int i = g.IndexOf(h); if (i >= 0) g.Tabs[i].Title = W.Title(h); UpdateStrip(g); }
                        break;
                    case N.EVENT_SYSTEM_FOREGROUND:
                        if (fgNow != h && byHwnd.ContainsKey(fgNow)) { lastFrontTab = fgNow; lastFrontLeft = DateTime.UtcNow; }
                        fgNow = h;
                        foreach (var x in Groups.ToArray()) UpdateStrip(x);
                        break;
                    case N.EVENT_SYSTEM_MINIMIZESTART:
                    case N.EVENT_SYSTEM_MINIMIZEEND:
                        foreach (var x in Groups.ToArray()) UpdateStrip(x);
                        break;
                    case N.EVENT_SYSTEM_MOVESIZESTART:
                        OnMoveStart(h);
                        break;
                    case N.EVENT_SYSTEM_MOVESIZEEND:
                        OnMoveEnd(h);
                        break;
                    case N.EVENT_OBJECT_DESTROY:
                        if (byHwnd.TryGetValue(h, out g)) Remove(g, h, false, false);
                        tagged.Remove(h);
                        fresh.Remove(h);
                        known.Remove(h);
                        W.Forget(h);
                        break;
                    case N.EVENT_OBJECT_SHOW:
                        if (tagged.ContainsKey(h) && !byHwnd.ContainsKey(h)) Untag(h, false);
                        if (byHwnd.ContainsKey(h)) Reconcile();
                        else if (N.GetAncestor(h, N.GA_ROOT) == h && known.Add(h) && (pending.Count > 0 || AnyKeep())) fresh[h] = DateTime.UtcNow;
                        break;
                    case N.EVENT_OBJECT_HIDE:
                        // A window that is closing hides just before it goes away, and that shouldn't count as "closed
                        // to the tray", so the next tick looks again (see Reconcile). But the next tab shows behind it
                        // right away, so the group never vanishes from the screen in between.
                        if (byHwnd.TryGetValue(h, out g) && g.Current != null && g.Current.H == h && !g.Current.Hidden && !N.IsWindowVisible(h))
                        {
                            if (g.Under != null && g.UnderFor == h && g.UnderByClose) Remove(g, h, N.IsWindow(h), false); // we closed it: the next tab is already there
                            else if (DateTime.UtcNow >= g.Current.Grace) ShowUnder(g, false);
                        }
                        break;
                }
            }
            catch (Exception ex) { Program.Log("Event " + ev.ToString("X") + ": " + ex.Message); }
        }

        IntPtr fgNow, lastFrontTab; DateTime lastFrontLeft; // the tab you were last using, and when you left it

        // True if h is the window you're using, or was until a moment ago (a closing window gives up the front
        // just before it hides).
        bool WasFront(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            if (N.GetForegroundWindow() == h) return true;
            return lastFrontTab == h && (DateTime.UtcNow - lastFrontLeft).TotalMilliseconds < 1500;
        }

        bool AnyKeep() { foreach (var sg in SavedList) if (sg.Keep) return true; return false; }

        public void OnHotkey(int id)
        {
            IntPtr fg = N.GetForegroundWindow();
            var g = GroupOf(fg);
            if (g == null)
            {
                foreach (var x in Groups) if (x.Strip != null && x.Strip.Handle == fg) g = x;
            }
            if (g != null) Cycle(g, id == 1 ? 1 : -1, true);
        }

        public bool Command(string cmd)
        {
            int tabAt = cmd.IndexOf('\t');
            string verb = (tabAt < 0 ? cmd : cmd.Substring(0, tabAt)).Trim().ToLowerInvariant();
            string arg = tabAt < 0 ? "" : cmd.Substring(tabAt + 1);
            if (verb != "istab") Program.Log("Command: " + cmd);
            if (verb == "exit") { Exit(); return true; }
            if (verb == "open") { LoadFiles(false); OpenSaved(arg); return true; }
            if (verb == "ungroupall") { foreach (var g in Groups.ToArray()) Ungroup(g); return true; }
            if (verb == "reload") { LoadFiles(true); return true; }
            if (verb == "group") { GroupCommand(arg.Split('\t')); return true; }
            // From Media Tab Jump: is this window a tab (maybe hidden behind another), and bring a tab to the front.
            if (verb == "istab" || verb == "show")
            {
                long v;
                if (!long.TryParse(arg.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return false;
                var h = new IntPtr(v);
                var g = GroupOf(h);
                if (g == null) return false;
                if (verb == "show") { int i = g.IndexOf(h); if (i < 0) return false; SwitchTo(g, i, true); }
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------- the group's taskbar button

        readonly Dictionary<IntPtr, string> tagged = new Dictionary<IntPtr, string>(); // window -> its own taskbar ID (null: none)
        readonly Dictionary<IntPtr, string[]> relaunch = new Dictionary<IntPtr, string[]>(); // window -> the relaunch details it had
        readonly HashSet<string> menus = new HashSet<string>();
        bool taskbarSwept;

        string GroupAppId(Group g)
        {
            if (g.AppId != null) return g.AppId;
            // Reuse a small set of IDs so Windows doesn't keep a menu file for every group ever made.
            for (int n = 1; ; n++)
            {
                string id = Taskbar.Prefix + "Group" + n;
                bool used = false;
                foreach (var x in Groups) if (x != g && x.AppId == id) used = true;
                if (!used) { g.AppId = id; return id; }
            }
        }

        void Tag(Group g, Tab t)
        {
            if (!S.TaskbarGroups || t == null) return;
            string id = GroupAppId(g);
            if (t.AppId == id || !N.IsWindow(t.H) || N.IsHungAppWindow(t.H)) return;
            if (!tagged.ContainsKey(t.H))
            {
                string own = Taskbar.GetId(t.H);
                if (Taskbar.Ours(own)) own = null;
                tagged[t.H] = own;
                // its relaunch icon would stick on the group's button; it comes back when the window leaves
                var rl = Taskbar.GetRelaunch(t.H);
                if (rl[0] != null || rl[1] != null || rl[2] != null) { relaunch[t.H] = rl; Taskbar.SetRelaunch(t.H, new string[3]); }
            }
            Taskbar.SetId(t.H, id);
            t.AppId = id;
        }

        // Gives a window its own taskbar ID back and takes the badge off. A hidden window (one that closed to the
        // tray) waits until it shows again: changing a hidden window's ID makes Explorer put back a taskbar button
        // for it, which then sits there with no window behind it (and keeps the group's badge). "now" skips the
        // wait, for when Window Tabs is stopping and won't be around to do it later.
        void Untag(IntPtr h, bool now)
        {
            string own;
            if (!tagged.TryGetValue(h, out own)) return;
            if (!N.IsWindow(h) || N.IsHungAppWindow(h)) { tagged.Remove(h); return; }
            if (!now && !N.IsWindowVisible(h)) return;
            tagged.Remove(h);
            Taskbar.Badge(h, 0, Color.Empty);
            string[] rl;
            if (relaunch.TryGetValue(h, out rl)) { relaunch.Remove(h); Taskbar.SetRelaunch(h, rl); }
            Taskbar.SetId(h, own);
        }

        // Keeps every group's windows on one taskbar button with a badge and menu, and gives windows that
        // left a group their own button back.
        void TaskbarTick()
        {
            if (!taskbarSwept)
            {
                // A copy stopped by force can leave group IDs behind: windows not in a group get theirs back.
                taskbarSwept = true;
                // Their badges too, or the badge stays on a button that's no longer a group's. Hidden ones wait until they show.
                foreach (var h in W.TopLevel())
                {
                    if (byHwnd.ContainsKey(h) || N.IsHungAppWindow(h)) continue;
                    string id = Taskbar.GetId(h);
                    if (!Taskbar.Ours(id)) continue;
                    tagged[h] = null;
                    Untag(h, false);
                }
            }
            if (tagged.Count > 0)
                foreach (var h in new List<IntPtr>(tagged.Keys))
                    if (!S.TaskbarGroups || !byHwnd.ContainsKey(h) || !N.IsWindow(h)) Untag(h, false);
            if (!S.TaskbarGroups) { TaskbarOff(false); return; }
            var now = DateTime.UtcNow;
            var live = new HashSet<string>();
            foreach (var g in Groups)
            {
                // Only windows that are showing: a hidden tab gets the group's ID just before it shows (see SwitchTo).
                foreach (var t in g.Tabs) if (!t.Hidden && N.IsWindowVisible(t.H)) Tag(g, t);
                var cur = g.Current;
                if (cur == null || g.AppId == null) continue;
                live.Add(g.AppId);
                // The badge belongs to the button of the window in front; it's redrawn now and then in case Explorer restarted.
                if ((now - g.BadgeAt).TotalSeconds > 20) g.BadgeKey = null;
                BadgeNow(g);
                var mk = new StringBuilder(g.AppId).Append(Taskbar.DarkTaskbar() ? "|d" : "|l").Append(S.AppMenus ? "|a" : "|-");
                foreach (var t in g.Tabs) mk.Append('|').Append(t.H.ToInt64()).Append(MenuTitle(t));
                string baseKey = mk.ToString();
                // An app saving a new list of its own (Teams' status, a browser's closed tabs) reads them all again.
                string key = baseKey + (S.AppMenus ? "|j" + AppJumps.Changes : "");
                if (key != g.MenuKey && (now - g.MenuAt).TotalMilliseconds > 1500)
                {
                    g.MenuAt = now;
                    var apps = S.AppMenus ? AppSections(g) : null;
                    var pr = new StringBuilder(baseKey);
                    if (apps != null) foreach (var a in apps) pr.Append("\n#").Append(a.Print);
                    string print = pr.ToString();
                    // (Our own menu being saved counts as a change too: then nothing is different and it's left as it is.)
                    if (print == g.MenuPrint && menus.Contains(g.AppId)) g.MenuKey = key;
                    else if (SetGroupMenu(g, apps))
                    {
                        g.MenuKey = key; g.MenuPrint = print; menus.Add(g.AppId);
                        if (apps != null)
                        {
                            var said = new StringBuilder("Taskbar menu for a group: ");
                            foreach (var a in apps) said.Append(a.Name).Append(" (").Append(a.Items.Count).Append(") ");
                            said.Append(apps.Count == 0 ? "no app items" : "; room for " + Taskbar.LastSlots);
                            if (said.ToString() != g.MenuSaid) { g.MenuSaid = said.ToString(); Program.Log(g.MenuSaid); }
                        }
                    }
                }
            }
            if (menus.Count > live.Count || menus.Count > 0)
                foreach (var id in new List<string>(menus))
                    if (!live.Contains(id)) { Taskbar.DropMenu(id); menus.Remove(id); }
            Previews();
        }

        // Puts the tab count on the button of the window in front, if it changed.
        void BadgeNow(Group g)
        {
            var cur = g.Current;
            if (!S.TaskbarGroups || cur == null || cur.AppId == null || !N.IsWindowVisible(cur.H)) return;
            // The other tabs' icons, starting with the one after the window in front (the badge shows up to two).
            var others = new List<Bitmap>();
            var bk = new StringBuilder().Append(cur.H.ToInt64()).Append('|').Append(g.Tabs.Count).Append('|').Append(Look.Accent(S, g.Color).ToArgb()).Append('|').Append(Taskbar.BadgeLook());
            int at = g.Tabs.IndexOf(cur);
            for (int i = 1; i < g.Tabs.Count && others.Count < 2; i++)
            {
                var t = g.Tabs[(at + i) % g.Tabs.Count];
                if (t == cur) continue;
                others.Add(t.Icon);
                bk.Append('|').Append(t.H.ToInt64()).Append(t.Icon != null ? "i" : "-");
            }
            if (bk.ToString() == g.BadgeKey) return;
            Taskbar.Badge(cur.H, g.Tabs.Count, Look.Accent(S, g.Color), others);
            g.BadgeKey = bk.ToString(); g.BadgeAt = DateTime.UtcNow;
        }

        static string MenuTitle(Tab t)
        {
            string s = (t.Title ?? "").Trim();
            if (s.Length == 0) s = Program.AppName(t.Exe);
            return s.Length > 60 ? s.Substring(0, 59).TrimEnd() + "..." : s;
        }

        // A small .ico of a Segoe Fluent Icons glyph, in the colour Windows uses for its own taskbar menu glyphs,
        // written once to the data folder (the taskbar menu can only point at an icon file).
        string MenuIcon(string name, string glyph, bool dark)
        {
            try
            {
                string folder = Path.Combine(Dir, "icons");
                string path = Path.Combine(folder, name + (dark ? "-dark" : "-light") + ".ico");
                if (File.Exists(path)) return path;
                Directory.CreateDirectory(folder);
                string face = "Segoe MDL2 Assets";
                foreach (var f in FontFamily.Families) if (f.Name == "Segoe Fluent Icons") { face = f.Name; break; }
                Color ink = dark ? Color.FromArgb(255, 255, 255) : Color.FromArgb(26, 26, 26);
                int[] sizes = { 16, 20, 24, 32, 40, 48, 64 };
                var pngs = new List<byte[]>();
                foreach (int px in sizes)
                {
                    using (var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb))
                    using (var gr = Graphics.FromImage(bmp))
                    using (var font = new Font(face, px * 0.75f, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (var brush = new SolidBrush(ink))
                    using (var fmt = new StringFormat(StringFormat.GenericTypographic))
                    {
                        gr.Clear(Color.Transparent);
                        gr.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        fmt.Alignment = StringAlignment.Center; fmt.LineAlignment = StringAlignment.Center;
                        gr.DrawString(glyph, font, brush, new RectangleF(0, 0, px, px), fmt);
                        using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray()); }
                    }
                }
                string tmp = path + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create))
                using (var w = new BinaryWriter(fs))
                {
                    w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                    int offset = 6 + 16 * sizes.Length;
                    for (int i = 0; i < sizes.Length; i++)
                    {
                        w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                        w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                        w.Write(pngs[i].Length); w.Write(offset);
                        offset += pngs[i].Length;
                    }
                    foreach (var b in pngs) w.Write(b);
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return path;
            }
            catch (Exception ex) { Program.Log("Couldn't make a taskbar menu icon: " + ex.Message); return null; }
        }

        // The taskbar ID a tab's app keeps its own menu under: the window's own ID from before it joined the
        // group, or else the one Windows gives its program.
        string JumpIdOf(Tab t)
        {
            if (t.JumpId != null) return t.JumpId;
            string own;
            if (!tagged.TryGetValue(t.H, out own))
            {
                own = Taskbar.GetId(t.H);
                if (Taskbar.Ours(own)) own = null;
            }
            string id = !string.IsNullOrEmpty(own) ? own : AppJumps.ProcessAppId(t.Pid > 0 ? t.Pid : W.Pid(t.H));
            if (!string.IsNullOrEmpty(id)) t.JumpId = id;
            return id;
        }

        readonly HashSet<string> jumpFailed = new HashSet<string>();

        // A section for each app in the group (once per app) with what its own taskbar menu shows.
        List<AppJumps.Section> AppSections(Group g)
        {
            var list = new List<AppJumps.Section>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in g.Tabs)
            {
                string id = JumpIdOf(t);
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                try
                {
                    var s = AppJumps.Read(id, Program.AppName(t.Exe), File.Exists(t.Exe) ? t.Exe : Application.ExecutablePath, Path.Combine(Dir, "icons"));
                    if (s == null) continue;
                    // two sections can't share a name (two profiles of one browser, say)
                    string nm = s.Name; int n = 2;
                    while (names.Contains(nm)) nm = s.Name + " (" + n++ + ")";
                    names.Add(nm); s.Name = nm;
                    list.Add(s);
                }
                catch (Exception ex) { if (jumpFailed.Add(id)) Program.Log("Couldn't read the taskbar menu of " + id + ": " + ex.Message); }
            }
            return list;
        }

        bool SetGroupMenu(Group g) { return SetGroupMenu(g, null); }
        bool SetGroupMenu(Group g, List<AppJumps.Section> apps)
        {
            string exe = Application.ExecutablePath;
            string q = "\"" + g.AppId + "\"";
            var items = new List<Taskbar.Item>();
            // With the apps' own items on, the tabs aren't listed again (their previews switch to them): a shorter menu.
            if (apps == null)
            {
                foreach (var t in g.Tabs)
                {
                    var it = new Taskbar.Item();
                    it.Title = MenuTitle(t);
                    it.Args = "--group " + q + " switch " + t.H.ToInt64().ToString(CultureInfo.InvariantCulture);
                    it.Icon = File.Exists(t.Exe) ? t.Exe : exe;
                    items.Add(it);
                }
                items.Add(new Taskbar.Item { Separator = true });
            }
            // Window Tabs has no icon of its own, so these get glyph icons like Windows' own End task and Close window.
            bool dark = Taskbar.DarkTaskbar();
            items.Add(new Taskbar.Item { Title = "Ungroup", Args = "--group " + q + " ungroup", Icon = MenuIcon("ungroup", "\uE7A7", dark) ?? exe });
            items.Add(new Taskbar.Item { Title = g.Saved.Length > 0 ? "Save group again..." : "Save group...", Args = "--group " + q + " save", Icon = MenuIcon("save", "\uE74E", dark) ?? exe });
            bool ok = Taskbar.SetMenu(g.AppId, exe, items, apps);
            if (!ok) Program.Log("Couldn't set the taskbar menu for a group.");
            return ok;
        }

        // ---------------------------------------------------------- a preview of every tab on the taskbar button

        readonly Dictionary<IntPtr, TabProxy> proxies = new Dictionary<IntPtr, TabProxy>(); // tab window -> its stand-in
        bool previewsFailed;
        readonly HashSet<string> previewsLogged = new HashSet<string>();
        public const int ShotMax = 1920;

        public int PreviewCount(Group g)
        {
            int n = 0;
            foreach (var t in g.Tabs) { TabProxy p; if (proxies.TryGetValue(t.H, out p) && p.Main != IntPtr.Zero) n++; }
            return n;
        }
        public TabProxy ProxyOf(IntPtr h) { TabProxy p; return proxies.TryGetValue(h, out p) ? p : null; }

        // Remembers how the tab looks, for its preview once another tab hides it.
        void Snap(Tab t, bool unseen = false)
        {
            if (!S.TaskbarGroups || previewsFailed) return;
            Point at;
            var b = Shots.Take(t.H, ShotMax, out at, unseen || t.Shot == null);
            if (b == null) { if (!t.ShotFailLogged) { t.ShotFailLogged = true; Program.Log("Couldn't take a picture of \"" + t.Title + "\" for its preview."); } return; }
            // a browser caught between frames gives a blank page: keep the real picture it had
            if (t.Shot != null && Shots.Flat(b) && !Shots.Flat(t.Shot)) { b.Dispose(); Program.Log("Kept the earlier picture of \"" + t.Title + "\": the new one came out blank."); return; }
            if (t.Shot != null) t.Shot.Dispose();
            t.Shot = b; t.ShotAt = at; t.ShotTime = DateTime.UtcNow;
        }

        // Each group's tabs have stand-ins registered to the window in front, in tab order, so its taskbar button
        // shows a preview of every tab. Stand-ins of windows no longer in a group go away.
        void Previews()
        {
            bool on = S.TaskbarGroups && !previewsFailed && !frozen;
            var keep = new HashSet<IntPtr>();
            var l = on ? Taskbar.ListForTabs() : null;
            if (on && l != null)
            {
                foreach (var g in Groups)
                {
                    var cur = g.Current;
                    if (cur == null || cur.Hidden || !N.IsWindowVisible(cur.H)) continue;
                    var sb = new StringBuilder(cur.H.ToInt64().ToString(CultureInfo.InvariantCulture));
                    foreach (var t in g.Tabs) { keep.Add(t.H); sb.Append(',').Append(t.H.ToInt64()); }
                    bool fresh = false;
                    foreach (var t in g.Tabs)
                    {
                        TabProxy p;
                        if (!proxies.TryGetValue(t.H, out p)) { p = new TabProxy(this, t); proxies[t.H] = p; fresh = true; }
                        else
                        {
                            // The window left its group and came back (or moved to another) before the stand-in went
                            // away: it must show the tab as it is now, not the old one, whose picture is gone.
                            if (p.Tab != t) { p.Tab = t; p.Redraw(); }
                            p.Update();
                        }
                        // Explorer only shows a stand-in on a button with the same taskbar ID, so each one carries the
                        // group's. (Without it the stand-ins count as Window Tabs' own windows and the button shows
                        // just the tab in front.)
                        if (g.AppId != null && p.Id != g.AppId)
                        {
                            if (p.Main != IntPtr.Zero) { try { l.UnregisterTab(p.Handle); } catch { } p.Main = IntPtr.Zero; }
                            if (!Taskbar.SetId(p.Handle, g.AppId)) Program.Log("Couldn't give a tab preview its group's taskbar ID.");
                            p.Id = g.AppId;
                        }
                        if (p.Main != cur.H) fresh = true;
                    }
                    string key = sb.ToString();
                    // Once more a moment after a switch: Explorer catches up with the window that hid and the one
                    // that showed in its own time, and could otherwise keep a stale list (a tab twice, another missing).
                    bool again = g.PreviewAgain != DateTime.MinValue && DateTime.UtcNow >= g.PreviewAgain;
                    if (again) g.PreviewAgain = DateTime.MinValue;
                    if (!fresh && !again && key == g.PreviewKey) continue;
                    if (key != g.PreviewKey && g.PreviewKey != null) g.PreviewAgain = DateTime.UtcNow.AddMilliseconds(1200);
                    g.PreviewKey = key;
                    bool ok = true;
                    // The whole list is set up afresh, in tab order, so each tab is on it exactly once.
                    foreach (var t in g.Tabs)
                    {
                        var p = proxies[t.H];
                        if (p.Main != IntPtr.Zero) { try { l.UnregisterTab(p.Handle); } catch { } p.Main = IntPtr.Zero; }
                    }
                    foreach (var t in g.Tabs)
                    {
                        var p = proxies[t.H];
                        if (p.Main != cur.H)
                        {
                            int hr;
                            try { hr = l.RegisterTab(p.Handle, cur.H); } catch (Exception ex) { hr = Marshal.GetHRForException(ex); }
                            if (hr != 0) { ok = false; Program.Log("Couldn't add tab previews to the taskbar (0x" + hr.ToString("X8") + "); the button shows the tab in front only."); break; }
                            p.Main = cur.H;
                        }
                        try { l.SetTabOrder(p.Handle, IntPtr.Zero); } catch { }
                    }
                    if (!ok) { previewsFailed = true; break; }
                    try { l.SetTabActive(proxies[cur.H].Handle, cur.H, 0); } catch { }
                    if (!previewsLogged.Contains(g.AppId ?? ""))
                    {
                        previewsLogged.Add(g.AppId ?? "");
                        Program.Log("Taskbar previews: " + g.Tabs.Count + " tabs registered on " + (g.AppId ?? "(no ID)") + ".");
                    }
                }
                // The tab in front changes while it shows, so its picture is taken again now and then (never while you
                // point at the taskbar). It also stands ready for when the tab goes behind another one.
                foreach (var g in Groups)
                {
                    var cur = g.Current;
                    if (cur == null || (cur.Shot != null && (DateTime.UtcNow - cur.ShotTime).TotalSeconds < 4) || (DateTime.UtcNow - cur.ShotTried).TotalSeconds < 1) continue;
                    cur.ShotTried = DateTime.UtcNow;
                    Refresh(cur);
                }
                // Pictures are only put on the stand-ins when the previews can show (and once at first: Windows expects a
                // window that shows something).
                bool soon = Shots.Peeking();
                foreach (var p in proxies.Values) if (p.Main != IntPtr.Zero && (soon || !p.Drawn)) p.Draw();
            }
            if (proxies.Count == 0) return;
            foreach (var h in new List<IntPtr>(proxies.Keys))
            {
                if (on && !previewsFailed && keep.Contains(h)) continue;
                var p = proxies[h];
                proxies.Remove(h);
                if (p.Main != IntPtr.Zero && l != null) { try { l.UnregisterTab(p.Handle); } catch { } }
                else if (p.Main != IntPtr.Zero) { var l2 = Taskbar.ListForTabs(); if (l2 != null) try { l2.UnregisterTab(p.Handle); } catch { } }
                p.Close();
            }
            if (previewsFailed) foreach (var g in Groups) g.PreviewKey = null;
        }

        // Where a tab's big view goes, and the shape of its small one: the frame of the group's window, or where it was
        // before it was minimized.
        public Rectangle PeekSpot(Tab t)
        {
            var g = GroupOf(t.H);
            var cur = g == null ? null : g.Current;
            if (cur == null) return Rectangle.Empty;
            if (N.IsWindowVisible(cur.H) && !N.IsIconic(cur.H)) return W.Frame(cur.H);
            var wp = W.Placement(cur.H);
            if ((wp.flags & 2) != 0) return Screen.FromHandle(cur.H).WorkingArea; // it comes back maximized
            return g.Spot;
        }
        public bool IsFront(Tab t) { var g = GroupOf(t.H); return g != null && g.Current == t && N.IsWindowVisible(t.H) && !N.IsIconic(t.H); }

        // A new picture of the tab in front, kept for its preview unless it came out blank. True if it changed.
        public bool Refresh(Tab t)
        {
            if (!IsFront(t)) return false;
            Point a2;
            var own = Shots.Take(t.H, ShotMax, out a2);
            if (own == null) return false;
            if (t.Shot != null && Shots.Flat(own) && !Shots.Flat(t.Shot)) { own.Dispose(); return false; }
            if (t.Shot != null) t.Shot.Dispose();
            t.Shot = own; t.ShotAt = a2; t.ShotTime = DateTime.UtcNow;
            return true;
        }

        // A preview was clicked: that tab comes to the front.
        public void PreviewPicked(Tab t)
        {
            var g = GroupOf(t.H);
            if (g == null) return;
            int i = g.IndexOf(t.H);
            if (i < 0) return;
            if (i == g.Active && N.IsIconic(t.H)) N.ShowWindow(t.H, 9); // SW_RESTORE
            SwitchTo(g, i, true);
        }

        // A preview's close button: closes that tab's window (it comes to the front first, in case it asks to save).
        public void PreviewClose(Tab t)
        {
            var g = GroupOf(t.H);
            if (g == null) return;
            int i = g.IndexOf(t.H);
            if (i < 0) return;
            if (!Shots.HidePreviews()) Program.Log("A preview's x was clicked, but the open previews weren't found under the pointer.");
            CloseTab(g, i);
        }

        // Every window gets its own taskbar button back, and the group menus go away.
        void TaskbarOff(bool stopping)
        {
            foreach (var h in new List<IntPtr>(tagged.Keys)) Untag(h, stopping);
            foreach (var g in Groups) { foreach (var t in g.Tabs) t.AppId = null; g.MenuKey = null; g.BadgeKey = null; }
            foreach (var id in menus) Taskbar.DropMenu(id);
            menus.Clear();
            Previews();
        }

        // From a group's taskbar menu (a second copy started with --group passes it on).
        void GroupCommand(string[] a)
        {
            if (a.Length < 2) return;
            Group g = null;
            foreach (var x in Groups) if (x.AppId == a[0]) g = x;
            if (g == null) return;
            string what = a[1].Trim().ToLowerInvariant();
            if (what == "switch" && a.Length > 2)
            {
                long v;
                if (!long.TryParse(a[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return;
                int i = g.IndexOf(new IntPtr(v));
                if (i >= 0) SwitchTo(g, i, true);
            }
            else if (what == "ungroup") Ungroup(g);
            else if (what == "save") { if (g.Current != null) W.Focus(g.Current.H); AskSave(g); }
        }

        // Remembers the groups (so a copy started in the next few minutes brings them back), then shows every tab.
        public void Stop()
        {
            if (lifted != IntPtr.Zero) Lower(lifted);
            SaveState(true);
            frozen = true;
            ShowAll(true);
            Safe(delegate { TaskbarOff(true); });
        }

        public void Exit()
        {
            Program.Stopping = true;
            // If anything below hangs (an app that doesn't answer while its window is shown again), don't linger:
            // a copy that stays running after being told to stop would leave stale tabs on screen.
            var watchdog = new Thread(delegate() { Thread.Sleep(5000); Program.Log("Stop took too long; leaving now."); Environment.Exit(0); });
            watchdog.IsBackground = true;
            watchdog.Start();
            Stop();
            try { File.Delete(StatusPath); } catch { }
            Program.Log("Stopped. Every tab is a window again.");
            Application.ExitThread();
        }

        // ---------------------------------------------------------- the core: join, switch, remove

        Tab MakeTab(IntPtr h)
        {
            var t = new Tab();
            t.H = h;
            t.Pid = W.Pid(h);
            t.Exe = W.ExeOf(h);
            t.Title = W.Title(h);
            t.Icon = W.IconOf(h, t.Exe);
            t.IconAt = DateTime.UtcNow;
            KeptShot ks;
            if (keptShots.TryGetValue(h, out ks)) { keptShots.Remove(h); t.Shot = ks.Shot; t.ShotAt = ks.At; }
            return t;
        }

        // The last picture of a window that left a group, in case it comes back as a tab before it's shown again
        // (an app that hides its window for a moment, or a window moved from one group to another): then its preview
        // still has a picture instead of just its icon.
        class KeptShot { public Bitmap Shot; public Point At; }
        readonly Dictionary<IntPtr, KeptShot> keptShots = new Dictionary<IntPtr, KeptShot>();
        void KeepShot(IntPtr h, Bitmap b, Point at)
        {
            KeptShot old;
            if (keptShots.TryGetValue(h, out old) && old.Shot != null && old.Shot != b) old.Shot.Dispose();
            keptShots[h] = new KeptShot { Shot = b, At = at };
            foreach (var k in new List<IntPtr>(keptShots.Keys))
                if (!N.IsWindow(k)) { keptShots[k].Shot.Dispose(); keptShots.Remove(k); }
            while (keptShots.Count > 16) { foreach (var k in keptShots.Keys) { if (k == h) continue; keptShots[k].Shot.Dispose(); keptShots.Remove(k); break; } }
        }

        // Adds window "moving" to the group "target" is in (making a group if there isn't one) as the tab in front.
        public Group Join(IntPtr moving, IntPtr target)
        {
            if (moving == target || !W.Tabbable(moving, false, S.Exclude) || !N.IsWindow(target)) return null;
            var tg = GroupOf(target);
            if (tg == null && !W.Tabbable(target, false, S.Exclude)) return null;
            var old = GroupOf(moving);
            if (old != null)
            {
                if (old == tg) return tg;
                Remove(old, moving, true, false);
                tg = GroupOf(target);
            }
            if (tg == null)
            {
                tg = new Group();
                tg.Tabs.Add(MakeTab(target));
                tg.Active = 0;
                tg.Place = W.Placement(target);
                tg.HavePlace = true;
                tg.Strip = new Strip(this, tg);
                Groups.Add(tg);
                byHwnd[target] = tg;
            }
            var t = MakeTab(moving);
            int at = Math.Min(tg.Tabs.Count, tg.Active + 1);
            tg.Tabs.Insert(at, t);
            byHwnd[moving] = tg;
            SwitchTo(tg, at, true);
            Program.Log("Grouped \"" + t.Title + "\" with " + (tg.Tabs.Count - 1) + " other window(s).");
            Dirty();
            return tg;
        }

        // Shows tab i (at the group's place and size) and hides the one that was showing.
        void SwitchTo(Group g, int i, bool focus) { SwitchTo(g, i, focus, false); }

        // now: switch at once, without waiting for the new tab to draw first (see Stage).
        void SwitchTo(Group g, int i, bool focus, bool now)
        {
            if (i < 0 || i >= g.Tabs.Count) return;
            var from = g.Current;
            var to = g.Tabs[i];
            if (g.Staged != null)
            {
                if (g.Staged == to && !now) { bool peek = g.StagedPeek; g.StagedPeek = false; g.StagedFocus |= focus; if (peek) UpdateStrip(g); return; } // already on its way
                Unstage(g, to);
            }
            if (g.Under != null)
            {
                if (g.Under == to) { g.Under = null; g.UnderFor = IntPtr.Zero; g.UnderByClose = false; } // already showing, right where it goes
                else HideUnder(g);
            }
            if (!now && CanStage(g, from, to)) { Stage(g, from, to, focus); return; }
            if (from == to)
            {
                if (to.Hidden || !N.IsWindowVisible(to.H)) { to.Hidden = false; to.Grace = DateTime.UtcNow.AddMilliseconds(700); if (g.HavePlace) W.ShowPlaced(to.H, g.Place, focus); else N.ShowWindow(to.H, N.SW_SHOW); }
                if (focus) W.Focus(to.H);
                UpdateStrip(g);
                return;
            }
            if (from != null && N.IsWindow(from.H) && !from.Hidden && N.IsWindowVisible(from.H))
            {
                g.Place = W.Placement(from.H);
                g.HavePlace = true;
                g.Spot = N.IsZoomed(from.H) || N.IsIconic(from.H) ? Rectangle.Empty : W.Frame(from.H);
            }
            if (from != null && !from.Hidden && N.IsWindow(from.H)) Snap(from); // its preview, before it goes behind
            W.NoAnimation(to.H, from == null ? IntPtr.Zero : from.H);
            Tag(g, to); // before it shows, so it lands on the group's taskbar button
            if (from != null && !from.Hidden && N.IsWindow(from.H) && N.IsWindowVisible(from.H)) Tag(g, from); // while it still shows
            g.Active = i;
            to.Hidden = false;
            to.Grace = DateTime.UtcNow.AddMilliseconds(700);
            // The new tab comes to the front by being activated, which puts it above everything, the tab row included,
            // until UpdateStrip puts the row back on top a moment later: on snapped, compact and full-screen groups the
            // row sits inside the window, so for that moment it vanished (the tab "flickered" when clicked). So the row
            // is kept always-on-top just for the switch; PlaceZ (in UpdateStrip below) takes that off again.
            bool rowUp = focus && g.Strip != null && g.Strip.IsUp;
            if (rowUp && RowOnTop) g.RowTopUntil = DateTime.UtcNow.AddMilliseconds(400); // apps that raise themselves again a moment after activation (Electron)
            if (rowUp && RowOnTop && (W.ExStyle(g.Strip.Handle) & N.WS_EX_TOPMOST) == 0)
                N.SetWindowPos(g.Strip.Handle, N.HWND_TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE | N.SWP_NOOWNERZORDER);
            // Snapped (or just moved) windows: the next tab takes the exact spot and size, not the size it had before snapping.
            bool keepSpot = g.HavePlace && !g.Spot.IsEmpty && g.Place.showCmd != N.SW_SHOWMAXIMIZED;
            if (g.HavePlace) W.ShowPlaced(to.H, keepSpot ? W.PlacementAt(to.H, g.Place, g.Spot) : g.Place, focus);
            else N.ShowWindow(to.H, focus ? N.SW_SHOW : N.SW_SHOWNA);
            if (keepSpot) W.FitFrame(to.H, g.Spot);
            if (focus) W.Focus(to.H);
            if (rowUp && !W.Above(g.Strip.Handle, to.H)) { RowCovered++; if (Quiet) Program.Log("Switch to \"" + to.Title + "\": the tab row was under the window for a moment"); }
            BadgeNow(g);
            if (from != null && N.IsWindow(from.H))
            {
                if (StageSwitch && N.IsWindowVisible(from.H) && !N.IsIconic(from.H)) { bool sl; from.Plain = !Shots.Drawn(from.H, out sl) && !sl; }
                from.Hidden = true;
                from.Grace = DateTime.UtcNow.AddMilliseconds(700);
                W.Hide(from.H);
                W.ClearSeeThrough(from.H); // hidden now, so taking the mark off can't show
                if (from.AppId != null) Taskbar.Badge(from.H, 0, Color.Empty);
            }
            // Tucked-away rows (snapped windows, compact tabs, full screen) stay down a little after a switch, then fold back.
            g.RevealUntil = DateTime.UtcNow.AddMilliseconds(S.HideDelayMs + (g.Strip != null && g.Strip.HoverBar ? 0 : 400));
            UpdateStrip(g);
            Safe(Previews);
            Dirty();
        }

        // Switching tabs without a flash. A hidden window has nothing on screen: apps built on a browser engine (the
        // new Outlook, Teams, Discord, Edge) drop what they drew while hidden, and when shown again they're a plain
        // white or black window for a moment until they've drawn. Shown in front straight away, that blank window is
        // the flash. So the new tab is first shown right behind the one in front, at its exact spot and size, where
        // it's covered; it comes to the front (and the old one hides) once it has drawn, or after StageMaxMs at most.
        public bool StageSwitch = true;   // (self-test turns it off to compare)
        public int StageMaxMs = 500;
        System.Windows.Forms.Timer stageTimer;

        bool CanStage(Group g, Tab from, Tab to)
        {
            if (!StageSwitch || frozen || from == null || from == to) return false;
            if (!N.IsWindow(from.H) || from.Hidden || !N.IsWindowVisible(from.H) || N.IsIconic(from.H) || W.Cloaked(from.H)) return false;
            if (from.H == moving || from.H == movingGroup || to.H == moving) return false;
            if (!to.Hidden || !N.IsWindow(to.H) || N.IsWindowVisible(to.H) || N.IsHungAppWindow(to.H)) return false;
            return true;
        }

        void Stage(Group g, Tab from, Tab to, bool focus, bool peek = false)
        {
            g.Place = W.Placement(from.H);
            g.HavePlace = true;
            bool max = N.IsZoomed(from.H);
            g.Spot = max ? Rectangle.Empty : W.Frame(from.H);
            Snap(from); // its preview, before it goes behind
            bool slow;
            from.Plain = !Shots.Drawn(from.H, out slow) && !slow; // one flat colour as it is: then flat isn't "not drawn yet" for it
            W.NoAnimation(to.H, from.H);
            Tag(g, to); // before it shows, so it never gets a taskbar button of its own
            Tag(g, from);
            to.Grace = DateTime.UtcNow.AddMilliseconds(StageMaxMs + 800);
            // So an app that doesn't draw while covered (Chromium, Electron) still draws while it waits behind.
            bool seeThrough = W.SetSeeThrough(from.H);
            const uint F = N.SWP_NOACTIVATE | N.SWP_NOOWNERZORDER;
            // Its place in the z-order first, while it's still hidden, so it never shows above the front window.
            N.SetWindowPos(to.H, from.H, 0, 0, 0, 0, F | N.SWP_NOMOVE | N.SWP_NOSIZE);
            if (max)
            {
                if (N.IsZoomed(to.H)) N.SetWindowPos(to.H, from.H, 0, 0, 0, 0, F | N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_SHOWWINDOW);
                else { var r = W.Bounds(from.H); N.SetWindowPos(to.H, from.H, r.Left, r.Top, r.Width, r.Height, F | N.SWP_SHOWWINDOW); }
            }
            else if (!N.IsZoomed(to.H))
            {
                // Shown and placed behind the front window in one step, so it's never above it, not even for a frame.
                var p = W.PlacementAt(to.H, g.Place, g.Spot).rcNormalPosition;
                var mi = W.Monitor(to.H);
                if ((W.ExStyle(to.H) & N.WS_EX_TOOLWINDOW) == 0) { int dx = mi.rcWork.Left - mi.rcMonitor.Left, dy = mi.rcWork.Top - mi.rcMonitor.Top; p.Left += dx; p.Right += dx; p.Top += dy; p.Bottom += dy; }
                N.SetWindowPos(to.H, from.H, p.Left, p.Top, p.Right - p.Left, p.Bottom - p.Top, F | N.SWP_SHOWWINDOW);
                W.FitFrame(to.H, g.Spot);
            }
            else
            {
                W.ShowPlaced(to.H, W.PlacementAt(to.H, g.Place, g.Spot), false); // shown without being activated
                N.SetWindowPos(to.H, from.H, 0, 0, 0, 0, F | N.SWP_NOMOVE | N.SWP_NOSIZE);
                W.FitFrame(to.H, g.Spot);
            }
            g.Staged = to;
            g.StagedFrom = from.H;
            g.StagedFocus = focus;
            g.StagedPeek = peek;
            g.StagedAt = DateTime.UtcNow;
            g.StagedSeen = 0;
            g.StagedLooks = 0;
            // Chromium browsers and Electron apps (Edge, Chrome, Discord) stop drawing a window that's fully covered,
            // so for them a first look that finds nothing means it won't draw until it's in front: no use waiting.
            // Marking the front window see-through (above) makes them draw anyway; only if that was refused is a
            // blank first look a reason to stop waiting.
            g.StagedCovered = !seeThrough && W.ClassOf(to.H).StartsWith("Chrome_WidgetWin", StringComparison.Ordinal);
            if (stageTimer == null)
            {
                stageTimer = new System.Windows.Forms.Timer { Interval = 15 };
                stageTimer.Tick += delegate { Safe(StageTick); };
            }
            stageTimer.Start();
            UpdateStrip(g); // the clicked tab lights up now, not once the switch is done
        }

        // The tab waiting behind goes back into hiding (unless it's "keep", which is about to show anyway).
        void Unstage(Group g, Tab keep)
        {
            var s = g.Staged;
            var front = g.StagedFrom;
            g.Staged = null;
            g.StagedFrom = IntPtr.Zero;
            g.StagedPeek = false;
            if (front != IntPtr.Zero) W.ClearSeeThrough(front);
            if (s == null || s == keep || !s.Hidden || !N.IsWindow(s.H) || g.IndexOf(s.H) < 0 || !N.IsWindowVisible(s.H)) return;
            s.Grace = DateTime.UtcNow.AddMilliseconds(700);
            W.Hide(s.H);
        }

        // A see-through mark (W.SetSeeThrough) is only ever left on a window that a switch is waiting behind.
        void SeeThroughSweep()
        {
            if (W.SeeThrough.Count == 0) return;
            foreach (var h in new List<IntPtr>(W.SeeThrough))
            {
                bool waiting = false;
                foreach (var g in Groups) if (g.Staged != null && g.StagedFrom == h) waiting = true;
                if (!waiting) W.ClearSeeThrough(h);
            }
        }

        public int StagedSwitches, StageTimeouts, PeekShots; // for the self-test and the log

        // A hidden tab that has never been on screen while Window Tabs ran has no picture, so its taskbar preview
        // is only its icon. That happens to every tab but the front one when groups are brought back after Window
        // Tabs restarts. Such a tab is shown once, right behind the front window where it can't be seen, just long
        // enough to draw and have its picture taken, the same way a switch waits behind (see Stage). One at a time,
        // never during a drag, a switch or a close, and only once per tab.
        DateTime peekNext = DateTime.UtcNow.AddSeconds(2);
        bool peekAsked;
        // The self-test only peeks when it asks, so its other checks see hidden tabs stay hidden.
        public void PeekSoon() { peekAsked = true; peekNext = DateTime.UtcNow; }
        void PeekTick()
        {
            var now = DateTime.UtcNow;
            if (now < peekNext || !S.TaskbarGroups || previewsFailed || frozen || (Quiet && !peekAsked)) return;
            if (moving != IntPtr.Zero || movingGroup != IntPtr.Zero || detached != IntPtr.Zero) return;
            if ((N.GetAsyncKeyState(0x01) & 0x8000) != 0 || (N.GetAsyncKeyState(0x02) & 0x8000) != 0) return; // a button is down
            foreach (var g in Groups) if (g.Staged != null || g.Under != null) return;
            foreach (var g in Groups.ToArray())
            {
                var cur = g.Current;
                if (cur == null) continue;
                foreach (var t in g.Tabs)
                {
                    if (t == cur || t.Shot != null || t.PeekTried || !t.Hidden) continue;
                    if (!CanStage(g, cur, t)) continue;
                    t.PeekTried = true;
                    peekNext = now.AddMilliseconds(1000);
                    Stage(g, cur, t, false, true);
                    return;
                }
            }
        }
        public int RowCovered; // switches where the new tab came up over its own tab row (self-test)
        public bool RowOnTop = true; // (self-test turns it off to compare)
        void StageTick()
        {
            bool any = false;
            foreach (var g in Groups.ToArray())
            {
                var t = g.Staged;
                if (t == null) continue;
                var cur = g.Current;
                if (frozen || g.IndexOf(t.H) < 0 || !N.IsWindow(t.H) || cur == null || cur.H != g.StagedFrom || !N.IsWindowVisible(t.H)) { Unstage(g, null); continue; }
                double ms = (DateTime.UtcNow - g.StagedAt).TotalMilliseconds;
                bool ready = !N.IsWindowVisible(cur.H) || N.IsIconic(cur.H) || t.Plain; // the front one went away: nothing to wait behind
                bool slow = false;
                if (!ready)
                {
                    // Drawn twice in a row: right after it's shown, Windows may still have the picture from before it hid,
                    // which some apps then clear before drawing again.
                    bool d = Shots.Drawn(t.H, out slow);
                    g.StagedSeen = d ? g.StagedSeen + 1 : 0;
                    g.StagedLooks++;
                    ready = slow || g.StagedSeen >= 2 || (!d && g.StagedCovered && g.StagedLooks == 1);
                }
                if (!ready && ms >= StageMaxMs)
                {
                    ready = true;
                    StageTimeouts++;
                    Program.Log("Switch to \"" + t.Title + "\": still not drawn after " + StageMaxMs + " ms, shown anyway.");
                }
                if (!ready) { any = true; continue; }
                if (g.StagedPeek)
                {
                    // Only here for its picture: take it (unless it never drew) and hide it again. The tab in front stays.
                    bool drawn = t.Plain || slow || g.StagedSeen >= 2;
                    if (drawn) Snap(t, true);
                    PeekShots++;
                    Program.Log("Took a first picture of \"" + t.Title + "\" for its preview" + (drawn ? "" : ": it didn't draw, so none") + ".");
                    Unstage(g, null);
                    continue;
                }
                if (Quiet) Program.Log("Staged switch to \"" + t.Title + "\" after " + (int)ms + " ms: " + (t.Plain ? "plain" : slow ? "slow capture" : g.StagedSeen >= 2 ? "drawn" : g.StagedCovered ? "covered" : ms >= StageMaxMs ? "timeout" : "front went away") + ", looks " + g.StagedLooks);
                int i = g.IndexOf(t.H);
                bool focus = g.StagedFocus;
                var front = g.StagedFrom;
                g.Staged = null;
                g.StagedFrom = IntPtr.Zero;
                StagedSwitches++;
                SwitchTo(g, i, focus, true);
                W.ClearSeeThrough(front); // (already done if it hid)
            }
            if (!any && stageTimer != null) stageTimer.Stop();
        }

        // Takes a window out of its group. alive: the window still exists. showIt: show it if it was hidden.
        void Remove(Group g, IntPtr h, bool alive, bool showIt)
        {
            int i = g.IndexOf(h);
            if (i < 0) return;
            var t = g.Tabs[i];
            bool wasActive = i == g.Active;
            if (wasActive && alive && N.IsWindowVisible(h) && !N.IsIconic(h)) { g.Place = W.Placement(h); g.HavePlace = true; }
            // A tab closed from here (its x, or its preview's) brings the next one forward every time, also when another
            // app was in front, and whether or not the closing window is quite gone yet: some hide first and quit later.
            bool weClosed = wasActive && g.Under != null && g.UnderFor == h && g.UnderByClose;
            bool wasFront = weClosed || (wasActive && WasFront(h));
            if (g.Staged != null && (g.Staged == t || wasActive)) Unstage(g, null);
            g.Tabs.RemoveAt(i);
            byHwnd.Remove(h);
            if (t.Icon != null) t.Icon.Dispose();
            if (t.Shot != null) { if (alive) KeepShot(h, t.Shot, t.ShotAt); else t.Shot.Dispose(); t.Shot = null; }
            if (alive && t.AppId != null) Taskbar.Badge(h, 0, Color.Empty);
            if (alive && showIt && t.Hidden && g.HavePlace) W.ShowPlaced(h, g.Place, false);
            if (i < g.Active) g.Active--;
            Dirty();
            if (g.Tabs.Count <= 1)
            {
                IntPtr last = g.Tabs.Count == 1 ? g.Tabs[0].H : IntPtr.Zero;
                Dissolve(g);
                if (last != IntPtr.Zero && wasActive && (wasFront || !alive)) W.Focus(last);
                return;
            }
            if (wasActive)
            {
                g.Active = -1;
                SwitchTo(g, Math.Min(i, g.Tabs.Count - 1), wasFront || !alive);
            }
            else { UpdateStrip(g); Safe(Previews); }
        }

        // Ends a group: every window in it is shown, in the group's place.
        void Dissolve(Group g)
        {
            g.Under = null; g.UnderFor = IntPtr.Zero; g.UnderByClose = false; // every tab is shown below anyway
            if (g.StagedFrom != IntPtr.Zero) W.ClearSeeThrough(g.StagedFrom);
            g.Staged = null; g.StagedFrom = IntPtr.Zero;
            foreach (var t in g.Tabs)
            {
                byHwnd.Remove(t.H);
                if (t.Hidden && N.IsWindow(t.H))
                {
                    // Shown in the group's exact spot (snapped sizes too), with no restore animation, so it doesn't
                    // look like it jumped or minimized.
                    W.NoAnimation(t.H, IntPtr.Zero);
                    bool keepSpot = g.HavePlace && !g.Spot.IsEmpty && g.Place.showCmd != N.SW_SHOWMAXIMIZED;
                    if (g.HavePlace) W.ShowPlaced(t.H, keepSpot ? W.PlacementAt(t.H, g.Place, g.Spot) : g.Place, false); else N.ShowWindow(t.H, N.SW_SHOWNA);
                    if (keepSpot) W.FitFrame(t.H, g.Spot);
                }
                if (t.Icon != null) t.Icon.Dispose();
                if (t.Shot != null) { if (N.IsWindow(t.H)) KeepShot(t.H, t.Shot, t.ShotAt); else t.Shot.Dispose(); t.Shot = null; }
            }
            g.Tabs.Clear();
            Groups.Remove(g);
            var st = g.Strip;
            g.Strip = null;
            if (st != null)
            {
                if (!st.FadeAway(delegate { st.Close(); st.Dispose(); }))
                {
                    st.HideStrip();
                    later.Add(delegate { st.Close(); st.Dispose(); });
                }
            }
            Safe(Previews);
            Dirty();
        }

        public void Activate(Group g, int i, bool focus) { if (Groups.Contains(g)) SwitchTo(g, i, focus); }

        public void Cycle(Group g, int dir, bool focus)
        {
            if (!Groups.Contains(g) || g.Tabs.Count < 2) return;
            int n = g.Tabs.Count;
            int from = g.Staged != null && !g.StagedPeek && g.IndexOf(g.Staged.H) >= 0 ? g.IndexOf(g.Staged.H) : g.Active; // pressed again before the last switch showed
            SwitchTo(g, ((from + dir) % n + n) % n, focus);
        }

        public void MoveTab(Group g, int from, int to)
        {
            if (from == to || from < 0 || to < 0 || from >= g.Tabs.Count || to >= g.Tabs.Count) return;
            var cur = g.Current;
            var t = g.Tabs[from];
            g.Tabs.RemoveAt(from);
            g.Tabs.Insert(to, t);
            g.Active = g.Tabs.IndexOf(cur);
            UpdateStrip(g);
            Dirty();
        }

        public void CloseTab(Group g, int i)
        {
            if (i < 0 || i >= g.Tabs.Count) return;
            var t = g.Tabs[i];
            if (i != g.Active || g.Staged != null) SwitchTo(g, i, true, true); // so a "save changes?" question shows up in front
            ShowUnder(g, true); // the tab that takes its place waits right behind it, so nothing vanishes while it closes
            N.PostMessage(t.H, N.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        // The tab that comes to the front when the one in front closes (the one to its right, or the last one).
        static Tab Successor(Group g)
        {
            if (g.Current == null || g.Tabs.Count < 2) return null;
            return g.Tabs[g.Active + 1 < g.Tabs.Count ? g.Active + 1 : g.Active - 1];
        }

        // Shows the next tab directly behind the front window, at its exact size, without focusing it. When the front
        // window closes (or hides itself), the next tab is already on screen in its place: no blank moment.
        void ShowUnder(Group g, bool byClose)
        {
            var cur = g.Current;
            var next = Successor(g);
            if (cur == null || next == null || !N.IsWindow(next.H) || N.IsHungAppWindow(next.H)) return;
            if (g.Staged != null) return; // a switch is already showing a tab behind it
            if (g.Under != null && g.Under != next) HideUnder(g);
            if (g.Under == null)
            {
                if (N.IsIconic(cur.H) || W.Cloaked(cur.H)) return; // the group is minimized: nothing to cover
                if (N.IsWindowVisible(next.H)) return;
                var r = W.Bounds(cur.H);
                if (r.Width < 50 || r.Height < 50) return;
                W.NoAnimation(next.H, IntPtr.Zero);
                next.Grace = DateTime.UtcNow.AddMilliseconds(700);
                N.SetWindowPos(next.H, cur.H, r.Left, r.Top, r.Width, r.Height, N.SWP_NOACTIVATE | N.SWP_SHOWWINDOW | N.SWP_NOOWNERZORDER);
                N.SetWindowPos(next.H, cur.H, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE | N.SWP_NOOWNERZORDER);
                g.Under = next;
                g.UnderByClose = false;
            }
            g.UnderFor = cur.H;
            g.UnderByClose |= byClose;
            g.UnderAt = DateTime.UtcNow;
        }

        // The front window stayed after all (the close was cancelled, or it only hid for a moment): the next tab goes
        // back behind it.
        void HideUnder(Group g)
        {
            var u = g.Under;
            g.Under = null;
            g.UnderFor = IntPtr.Zero;
            g.UnderByClose = false;
            if (u == null || !u.Hidden || !N.IsWindow(u.H) || g.IndexOf(u.H) < 0) return;
            u.Grace = DateTime.UtcNow.AddMilliseconds(700);
            W.Hide(u.H);
        }

        // Called each tick while a tab waits behind the front window.
        void CheckUnder(Group g)
        {
            if (g.Under == null) return;
            var cur = g.Current;
            if (cur == null || cur.H != g.UnderFor || Successor(g) != g.Under) { HideUnder(g); return; }
            if (!N.IsWindow(cur.H) || !N.IsWindowVisible(cur.H)) return; // closing: Reconcile or the events take it from here
            if (N.IsIconic(cur.H)) { HideUnder(g); return; }
            if (!g.UnderByClose) { HideUnder(g); return; } // it hid only for a moment and is back
            // We asked it to close. It may be asking "save changes?" (a window of the same app), so wait while it does.
            // Once you're back in the window itself, or in another app, the close was cancelled.
            if ((DateTime.UtcNow - g.UnderAt).TotalMilliseconds < 1000) return;
            IntPtr fg = N.GetForegroundWindow();
            if (fg == cur.H || (fg != IntPtr.Zero && W.Pid(fg) != cur.Pid)) HideUnder(g);
        }

        // Right-click > Take out: the window comes out a little lower and to the right, not maximized.
        public void TakeOut(Group g, IntPtr h)
        {
            if (!Groups.Contains(g) || g.IndexOf(h) < 0) return;
            var wp = g.Place;
            var cur = g.Current;
            if (cur != null && !cur.Hidden && N.IsWindow(cur.H)) wp = W.Placement(cur.H);
            Remove(g, h, true, false);
            double s = W.Scale(h);
            int off = (int)(32 * s);
            wp.rcNormalPosition.Left += off; wp.rcNormalPosition.Right += off;
            wp.rcNormalPosition.Top += off; wp.rcNormalPosition.Bottom += off;
            wp.showCmd = N.SW_SHOWNORMAL;
            wp.flags = 0;
            W.ShowPlaced(h, wp, true);
            W.Focus(h);
        }

        public void Ungroup(Group g)
        {
            if (!Groups.Contains(g)) return;
            var front = g.Current;
            Dissolve(g);
            if (front != null) W.Focus(front.H);
        }

        public void SetColor(Group g, string hex)
        {
            g.Color = hex ?? "";
            if (g.Strip != null) g.Strip.Redraw();
            UpdateStrip(g);
            if (g.Saved.Length > 0)
            {
                var sg = FindSaved(g.Saved);
                if (sg != null) { sg.Color = g.Color; WriteSaved(); }
            }
            Dirty();
        }

        public void Refresh(Group g) { UpdateStrip(g); }

        // The tabs behind are kept at exactly the size of the one in front (maximized size too), while they stay
        // hidden. Otherwise a tab first has to resize when it's shown, and apps like Edge, Outlook and Discord show
        // a black window for a moment (or a few seconds) while they redraw at the new size. Done once the front
        // window has kept the same size for a moment, so nothing happens during a drag.
        public bool PresizeHidden = true; // (self-test turns it off to compare)
        void Presize(Group g)
        {
            var cur = g.Current;
            if (!PresizeHidden || cur == null || cur.Hidden || !N.IsWindowVisible(cur.H) || N.IsIconic(cur.H) || cur.H == movingGroup || cur.H == moving) return;
            var r = W.Bounds(cur.H);
            if (r.Width < 50 || r.Height < 50) return;
            var now = DateTime.UtcNow;
            if (r != g.SeenRect) { g.SeenRect = r; g.SeenAt = now; return; }
            if (r == g.SizedTo || (now - g.SeenAt).TotalMilliseconds < 400) return;
            g.SizedTo = r;
            foreach (var t in g.Tabs)
            {
                if (t == cur || !t.Hidden || !N.IsWindow(t.H) || N.IsWindowVisible(t.H) || N.IsHungAppWindow(t.H)) continue;
                if (N.IsZoomed(t.H) == N.IsZoomed(cur.H) && W.Bounds(t.H) == r) continue;
                // no SWP_SHOWWINDOW: it stays hidden, just at the new size
                N.SetWindowPos(t.H, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, N.SWP_NOZORDER | N.SWP_NOACTIVATE | 0x0200 | 0x4000); // NOOWNERZORDER, ASYNCWINDOWPOS
            }
        }

        // Shows every hidden tab (on exit, sign-out, or when something went wrong).
        public void ShowAll(bool focusFront)
        {
            W.ClearAllSeeThrough();
            IntPtr front = IntPtr.Zero;
            foreach (var g in Groups.ToArray())
            {
                var cur = g.Current;
                if (cur != null && N.GetForegroundWindow() == cur.H) front = cur.H;
                Dissolve(g);
            }
            if (focusFront && front != IntPtr.Zero)
                N.SetWindowPos(front, N.HWND_TOP, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE);
        }

        // ---------------------------------------------------------- keeping up with the windows

        void Tick()
        {
            if (later.Count > 0) { var run = later.ToArray(); later.Clear(); foreach (var a in run) Safe(a); }
            if (frozen) return;
            var now = DateTime.UtcNow;
            Safe(TaskbarTick);
            if ((now - lastFileCheck).TotalMilliseconds > 1000) { lastFileCheck = now; LoadFiles(false); }
            Reconcile();
            SeeThroughSweep();
            Shots.Peeking();
            Safe(PeekTick);
            foreach (var g in Groups.ToArray())
            {
                foreach (var t in g.Tabs)
                {
                    string title = W.Title(t.H);
                    if (title != t.Title) t.Title = title;
                    if ((now - t.IconAt).TotalSeconds > 20)
                    {
                        t.IconAt = now;
                        var ic = W.IconOf(t.H, t.Exe);
                        if (ic != null) { if (t.Icon != null) t.Icon.Dispose(); t.Icon = ic; if (g.Strip != null) g.Strip.Redraw(); }
                    }
                }
                Safe(delegate { CheckUnder(g); });
                UpdateStrip(g);
                Presize(g);
            }
            CheckFresh();
            CheckPending();
            if (stateDirty && (now - dirtyAt).TotalMilliseconds > 800) SaveState(false);
            if (statusDirty) WriteStatus();
        }

        // Notices windows that closed, hid themselves (closed to the tray) or came back by themselves.
        void Reconcile()
        {
            var now = DateTime.UtcNow;
            foreach (var g in Groups.ToArray())
            {
                foreach (var t in g.Tabs.ToArray())
                {
                    if (!Groups.Contains(g)) break;
                    if (!N.IsWindow(t.H) || W.Pid(t.H) != t.Pid) { Remove(g, t.H, false, false); continue; }
                    if (now < t.Grace) continue;
                    bool vis = N.IsWindowVisible(t.H);
                    // A Store app that closes may leave its empty frame behind for a moment, hidden from view (cloaked).
                    if (vis && !t.Hidden && !N.IsIconic(t.H) && W.Cloaked(t.H) && W.IsFrame(t.H) && W.Core(t.H) == IntPtr.Zero) vis = false;
                    if (t.Hidden && vis && t == g.Under) continue; // shown by us, behind the front window while it closes
                    if (t.Hidden && vis && t == g.Staged) continue; // shown by us, behind the front window until it has drawn
                    if (t.Hidden && vis)
                    {
                        // The app showed this tab itself (a notification, a reminder): bring it to the front of its group.
                        int i = g.IndexOf(t.H);
                        if (i >= 0) SwitchTo(g, i, false);
                    }
                    else if (!t.Hidden && !vis)
                    {
                        // The tab in front hid itself, like an app that closes to the tray. Wait a moment first: a window
                        // that is closing hides just before it goes away.
                        if (t.GoneAt == DateTime.MinValue) { t.GoneAt = now; continue; }
                        if ((now - t.GoneAt).TotalMilliseconds < 250) continue;
                        t.GoneAt = DateTime.MinValue;
                        Remove(g, t.H, true, false);
                    }
                    else t.GoneAt = DateTime.MinValue;
                }
            }
        }

        void UpdateStrip(Group g)
        {
            if (g.Strip == null || !Groups.Contains(g)) return;
            var t = g.Current;
            if (t == null) { g.Strip.HideStrip(); return; }
            // The front window is closing and the next tab already shows in its place: the row stays put on that one.
            if (g.Under != null && g.UnderFor == t.H && !N.IsWindowVisible(t.H) && N.IsWindow(g.Under.H) && N.IsWindowVisible(g.Under.H)) t = g.Under;
            bool vis = N.IsWindow(t.H) && N.IsWindowVisible(t.H) && !N.IsIconic(t.H) && !W.Cloaked(t.H);
            Rectangle f = vis ? W.Frame(t.H) : Rectangle.Empty;
            if (vis && W.Fullscreen(t.H, f)) vis = false;
            if (!vis) { g.Strip.HideStrip(); return; }
            if (!t.Hidden && DateTime.UtcNow >= t.Grace)
            {
                // Where the group is now, so whichever tab shows next (or is left when the group ends) takes this exact spot.
                g.Place = W.Placement(t.H); g.HavePlace = true;
                g.Spot = N.IsZoomed(t.H) ? Rectangle.Empty : f;
            }
            double sc = W.Scale(t.H);
            var mon = W.Monitor(t.H);
            Rectangle work = mon.rcWork.ToRect();
            bool zoomed = N.IsZoomed(t.H);
            // Only the window Windows snapped is marked as snapped; the other tabs are shown in its exact spot,
            // so they count as snapped for as long as the group stays there.
            bool snapped = false;
            if (!zoomed)
            {
                if (W.Arranged(t.H)) { snapped = true; g.SnapFrame = f; }
                else if (!g.SnapFrame.IsEmpty)
                {
                    var sf = g.SnapFrame;
                    if (Math.Abs(sf.Left - f.Left) <= 4 && Math.Abs(sf.Top - f.Top) <= 4 && Math.Abs(sf.Right - f.Right) <= 4 && Math.Abs(sf.Bottom - f.Bottom) <= 4) snapped = true;
                    else if (t.H != movingGroup) g.SnapFrame = Rectangle.Empty;
                }
            }
            bool inside = !g.Strip.FitsAbove(f, sc, work) || snapped || S.Compact;
            // Hover bar: snapped windows and CompactTabs always; full-size windows unless TopTabs=Always.
            bool hoverBar = inside && (snapped || S.Compact || !string.Equals(S.TopTabs, "Always", StringComparison.OrdinalIgnoreCase));
            bool show = true;
            g.DragNear = DragNear(g, f, sc);
            if (hoverBar)
            {
                var now = DateTime.UtcNow;
                // During a drag only the bar the pointer is near opens, so a window can be dropped on it.
                // Once pointed at, the row stays down for a moment after the pointer leaves, so it doesn't vanish
                // the instant you overshoot it.
                // While another window is being dragged, pointing at the bar doesn't open it: only DragNear does, and
                // that knows whether the window may be dropped here (Hold Shift).
                bool dragging = (moving != IntPtr.Zero && moving != t.H) || (detached != IntPtr.Zero && detached != t.H);
                if (!dragging && g.Strip.Pointed) { var keep = now.AddMilliseconds(S.HideDelayMs); if (keep > g.RevealUntil) g.RevealUntil = keep; }
                show = now < g.RevealUntil || g.DragNear;
                N.POINT p;
                if (!show && !dragging && N.GetCursorPos(out p) && p.X >= f.Left && p.X < f.Right && p.Y >= f.Top - 2 && p.Y <= f.Top + (int)(6 * sc))
                {
                    if (nearTopWindow != t.H) { nearTopWindow = t.H; nearTopSince = now; }
                    else if ((now - nearTopSince).TotalMilliseconds > 120) show = true;
                }
                else if (!show && nearTopWindow == t.H) nearTopWindow = IntPtr.Zero;
            }
            g.Strip.Place(f, sc, work, inside, show, hoverBar, Look.Dark(S), Look.Accent(S, g.Color));
            if (g.Strip.IsUp) PlaceZ(g.Strip, t.H);
        }

        // True while another window or tab is being dragged and the pointer is near the top of group g's window (frame f).
        bool DragNear(Group g, Rectangle f, double sc)
        {
            if (moving == IntPtr.Zero && detached == IntPtr.Zero) return false;
            if (g.Current != null && (g.Current.H == moving || g.Current.H == detached)) return false;
            // A window being dragged can only be dropped here when grouping by dragging is on, and with "Hold Shift"
            // only while Shift is down, so until then the tucked-away tabs stay tucked away. (Tabs pulled out of a
            // row always drop, as before.)
            if (detached == IntPtr.Zero && WindowDropOff()) return false;
            N.POINT p;
            if (!N.GetCursorPos(out p)) return false;
            int top = f.Top - (int)(16 * sc);
            if (g.Strip != null && g.Strip.IsUp && !g.Strip.Inside) top = Math.Min(top, g.Strip.Capsule.Top - (int)(16 * sc));
            return p.X >= f.Left && p.X < f.Right && p.Y >= top && p.Y <= f.Top + (int)(64 * sc);
        }

        // True while a dragged window can't be dropped as a tab: grouping by dragging is off, or "Hold Shift" is on
        // and Shift isn't held.
        bool WindowDropOff()
        {
            return !S.DragToGroup || (S.HoldShift && (N.GetAsyncKeyState(N.VK_SHIFT) & 0x8000) == 0);
        }

        // Opens or closes hover bars as a drag comes near them or leaves.
        void DragHover()
        {
            foreach (var g in Groups.ToArray())
            {
                if (g.Strip == null || g.Current == null) continue;
                var f = W.Frame(g.Current.H);
                if (DragNear(g, f, W.Scale(g.Current.H)) != g.DragNear) UpdateStrip(g);
            }
        }

        // True when nothing you can see sits between the tab row and its window: only hidden windows, or the
        // window's own popups, which Windows always keeps above it.
        static bool JustAbove(IntPtr strip, IntPtr win)
        {
            IntPtr h = win;
            for (int i = 0; i < 400; i++)
            {
                h = N.GetWindow(h, N.GW_HWNDPREV);
                if (h == IntPtr.Zero) return false;
                if (h == strip) return true;
                if (!N.IsWindowVisible(h) || N.GetAncestor(h, N.GA_ROOTOWNER) == win) continue;
                if (W.Cloaked(h)) continue;
                return false;
            }
            return false;
        }

        // Keeps the tabs directly above their own window in the stack of windows, never "always on top": any window
        // in front of the group (one you are dragging around, or one you just clicked) covers its tabs too, the same
        // way it covers the window. Only a window that is itself always on top takes its tabs up there with it.
        static void PlaceZ(Strip st, IntPtr active)
        {
            const uint fl = N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE | N.SWP_NOOWNERZORDER;
            bool winTop = (W.ExStyle(active) & N.WS_EX_TOPMOST) != 0;
            bool isTop = (W.ExStyle(st.Handle) & N.WS_EX_TOPMOST) != 0;
            // Just after a switch the row stays always-on-top for a moment while its window is the one in front:
            // some apps (Electron) raise their window once more as they take the activation, which would put it
            // over the row for a moment. Tick/UpdateStrip lowers it again once that time is up or another window
            // comes to the front.
            if (DateTime.UtcNow < st.G.RowTopUntil && N.GetForegroundWindow() == active)
            {
                if (!isTop) N.SetWindowPos(st.Handle, N.HWND_TOPMOST, 0, 0, 0, 0, fl);
                return;
            }
            if (isTop && !winTop) N.SetWindowPos(st.Handle, N.HWND_NOTOPMOST, 0, 0, 0, 0, fl);
            else if (!isTop && winTop) N.SetWindowPos(st.Handle, N.HWND_TOPMOST, 0, 0, 0, 0, fl);
            if (JustAbove(st.Handle, active)) return; // already in place: touching it again would only cause flicker
            IntPtr prev = N.GetWindow(active, N.GW_HWNDPREV);
            if (prev == st.Handle) return;
            IntPtr after;
            if (prev == IntPtr.Zero) after = winTop ? N.HWND_TOPMOST : N.HWND_TOP;
            else if (!winTop && (W.ExStyle(prev) & N.WS_EX_TOPMOST) != 0) after = N.HWND_TOP; // the window is the top one below the always-on-top band
            else after = prev; // slots in right under whatever is above the window
            N.SetWindowPos(st.Handle, after, 0, 0, 0, 0, fl);
        }

        // ---------------------------------------------------------- dragging a window onto another

        void OnMoveStart(IntPtr h)
        {
            // The size as the move starts, read first: a maximized or snapped window is put back to its own size a
            // moment after this event, while the checks below run.
            var startSize = W.Bounds(h).Size;
            // A maximized window has no edges to resize it by, and a pointer well inside the window as the move starts
            // is on its title bar: either way this is a move, and later size changes are Windows restoring the window.
            bool byBar = N.IsZoomed(h) || PointerInside(h);
            if (Quiet) Program.Log("Move started: " + W.Title(h) + ", " + W.Bounds(h) + (N.IsZoomed(h) ? ", maximized" : ""));
            var g = GroupOf(h);
            if (g != null && g.Current != null && g.Current.H == h)
            {
                // Moving a whole group: keep the tab row glued to it, above it in the window stack, on every step.
                movingGroup = h;
                followSince = DateTime.UtcNow;
                followFrame = Rectangle.Empty;
                followTimer.Start();
            }
            if (!S.DragToGroup || detached != IntPtr.Zero) return;
            // A whole group can be dragged too: dropping it on another window or group merges all its tabs in.
            if (g == null && !W.Tabbable(h, true, S.Exclude)) return;
            moving = h;
            movingSize = startSize;
            movingByBar = byBar;
            sizeWaitSince = DateTime.MinValue;
            NoteSnapBars();
            candidate = IntPtr.Zero;
            dragTimer.Start();
        }

        void OnMoveEnd(IntPtr h)
        {
            if (Quiet) Program.Log("Move ended: " + W.Title(h) + (h == moving ? ", candidate " + W.Title(candidate) + ", highlight " + hint.IsUp : " (not tracked)"));
            if (h == movingGroup)
            {
                followTimer.Stop();
                movingGroup = IntPtr.Zero;
                var mg = GroupOf(h);
                if (mg != null) UpdateStrip(mg);
            }
            if (h != moving) return;
            dragTimer.Stop();
            snapHidden.Clear();
            // Only a drop while the highlight is up counts: leaving the title bar first cancels it (Track hides it at once).
            bool drop = hint.IsUp && candidate != IntPtr.Zero && N.IsWindow(candidate);
            IntPtr target = candidate;
            if (drop) hint.HideNow(); else hint.HideHint();
            moving = IntPtr.Zero;
            candidate = IntPtr.Zero;
            DragHover();
            if (!drop) return;
            // Let Windows finish the move (and any snap) first.
            var once = new System.Windows.Forms.Timer();
            once.Interval = 60;
            once.Tick += delegate { once.Stop(); once.Dispose(); Safe(delegate { Drop(h, target); }); };
            once.Start();
        }

        // While a tabbed window is being dragged, the move events arrive late; this keeps up with the window.
        void FollowTick()
        {
            var g = movingGroup == IntPtr.Zero ? null : GroupOf(movingGroup);
            if (g == null || !N.IsWindow(movingGroup) || (DateTime.UtcNow - followSince).TotalMinutes > 2)
            {
                followTimer.Stop(); movingGroup = IntPtr.Zero; return;
            }
            // Only do anything when the window actually moved or the tab row lost its place; otherwise the screen stays untouched.
            var f = W.Frame(movingGroup);
            if (f == followFrame && g.Strip != null && g.Strip.IsUp && JustAbove(g.Strip.Handle, movingGroup)) return;
            followFrame = f;
            UpdateStrip(g);
        }

        void DragTick()
        {
            if (detached != IntPtr.Zero) { DragHover(); DetachTick(); return; }
            if (moving == IntPtr.Zero || !N.IsWindow(moving)) { dragTimer.Stop(); hint.HideHint(); moving = IntPtr.Zero; DragHover(); return; }
            var size = W.Bounds(moving).Size;
            if (size != movingSize)
            {
                // Dragging a maximized or snapped window away puts it back to its own size (and a window changes size
                // as it crosses to a screen with other scaling). That is still a move: the pointer stays well inside
                // the window, on its title bar. A resize keeps the pointer on an edge, and that cancels the drag here.
                // Windows puts the size back first, at the window's old restored spot, and only then moves it under
                // the pointer, so this tick can catch it far from the pointer. Only a pointer on the window's edge
                // means a resize; a pointer well away from the window means it hasn't caught up yet, so look again
                // on the next ticks (for a short while) before deciding.
                bool inside = movingByBar || PointerInside(moving), onEdge = !inside && PointerNearEdge(moving);
                if (Quiet && (inside || onEdge || sizeWaitSince == DateTime.MinValue))
                {
                    N.POINT cp; N.GetCursorPos(out cp);
                    Program.Log("Size changed during the move: " + movingSize + " -> " + size + ", frame " + W.Frame(moving) + ", pointer " + cp.X + "," + cp.Y +
                        (movingByBar ? ", started on the title bar" : inside ? ", inside" : onEdge ? ", on the edge" : ", away from the window, waiting"));
                }
                if (inside) { movingSize = size; sizeWaitSince = DateTime.MinValue; }
                else if (!onEdge && (sizeWaitSince == DateTime.MinValue || (DateTime.UtcNow - sizeWaitSince).TotalMilliseconds < 600))
                {
                    if (sizeWaitSince == DateTime.MinValue) sizeWaitSince = DateTime.UtcNow;
                    hint.HideHint();
                    return;
                }
                else { sizeWaitSince = DateTime.MinValue; dragTimer.Stop(); hint.HideHint(); moving = IntPtr.Zero; DragHover(); return; }
            }
            DragHover();
            Track(moving);
        }

        // True if the pointer is inside the window, away from the edges you resize it by.
        static bool PointerInside(IntPtr h)
        {
            N.POINT p;
            N.GetCursorPos(out p);
            var f = W.Frame(h);
            double s = W.Scale(h);
            int edge = (int)Math.Ceiling(8 * s), top = (int)Math.Ceiling(3 * s); // a window is grabbed near its top, so that edge is thin
            return p.X >= f.Left + edge && p.X < f.Right - edge && p.Y >= f.Top + top && p.Y < f.Bottom - edge;
        }

        // True if the pointer is on (or just outside) one of the window's edges, where a resize grabs it.
        static bool PointerNearEdge(IntPtr h)
        {
            N.POINT p;
            N.GetCursorPos(out p);
            var f = W.Frame(h);
            int pad = (int)Math.Ceiling(16 * W.Scale(h));
            f.Inflate(pad, pad);
            return f.Contains(p.X, p.Y);
        }

        // Finds what the dragged window would drop on, and shows the highlight once it has hovered long enough.
        void Track(IntPtr dragged)
        {
            if (S.HoldShift && (N.GetAsyncKeyState(N.VK_SHIFT) & 0x8000) == 0) { candidate = IntPtr.Zero; hint.HideHint(); return; }
            N.POINT p;
            N.GetCursorPos(out p);
            Rectangle band;
            IntPtr target = FindTarget(new Point(p.X, p.Y), dragged, out band);
            if (target != candidate) { candidate = target; candidateSince = DateTime.UtcNow; }
            // Off every title bar: the highlight goes away at once, so letting go here does nothing.
            if (target == IntPtr.Zero || (DateTime.UtcNow - candidateSince).TotalMilliseconds < S.DropDelayMs) { hint.HideHint(); ShowSnapBars(); return; }
            var g = GroupOf(target);
            var dg = GroupOf(dragged);
            if (!hint.IsUp) HintsShown++;
            hint.ShowAt(band, Look.Accent(S, g == null ? "" : g.Color), W.Scale(target),
                dg != null && dg.Tabs.Count > 1 ? "Let go to add all " + dg.Tabs.Count + " tabs" : "Let go to add as a tab");
            HideSnapBars();
        }

        // Windows 11 slides a Snap Layouts bar down from the top of the screen during every window drag. While a drop
        // would make tabs, that bar is only in the way, so it is hidden; it comes back if the window leaves the title bar.
        // Nothing is changed in Windows' settings: Explorer makes a new bar for each drag.
        readonly HashSet<IntPtr> snapBefore = new HashSet<IntPtr>();
        readonly List<IntPtr> snapHidden = new List<IntPtr>();

        static List<IntPtr> SnapBarWindows()
        {
            var list = new List<IntPtr>();
            IntPtr h = IntPtr.Zero;
            for (int i = 0; i < 64; i++)
            {
                h = N.FindWindowEx(IntPtr.Zero, h, "XamlExplorerHostIslandWindow", null);
                if (h == IntPtr.Zero) break;
                list.Add(h);
            }
            return list;
        }

        void NoteSnapBars()
        {
            snapBefore.Clear();
            snapHidden.Clear();
            foreach (var h in SnapBarWindows()) if (N.IsWindowVisible(h)) snapBefore.Add(h);
        }

        void HideSnapBars()
        {
            if (moving == IntPtr.Zero) return; // only Windows' own drags make the bar
            IntPtr tray = N.FindWindow("Shell_TrayWnd", null);
            int explorer = tray == IntPtr.Zero ? -1 : W.Pid(tray);
            const int need = N.WS_EX_TOPMOST | N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE;
            foreach (var h in SnapBarWindows())
            {
                if (snapBefore.Contains(h) || snapHidden.Contains(h) || !N.IsWindowVisible(h)) continue;
                if ((W.ExStyle(h) & need) != need || W.Pid(h) != explorer) continue;
                var r = W.Bounds(h);
                if (Math.Abs(r.Top - W.Monitor(h).rcMonitor.ToRect().Top) > 2) continue; // the bar hangs from a screen's top edge
                N.ShowWindow(h, N.SW_HIDE);
                snapHidden.Add(h);
            }
        }

        void ShowSnapBars()
        {
            if (snapHidden.Count == 0) return;
            if (moving != IntPtr.Zero) foreach (var h in snapHidden) if (N.IsWindow(h)) N.ShowWindow(h, N.SW_SHOWNA);
            snapHidden.Clear();
        }

        public bool HintUp { get { return hint.IsUp; } } // for the self-test

        // A window (or a whole group, when dragged by its window) let go on another window's title bar.
        void Drop(IntPtr h, IntPtr target)
        {
            var g = GroupOf(h);
            if (g != null && g.Tabs.Count > 1) Merge(g, target); else Join(h, target);
        }

        // Moves every tab of group "from" into the group of "target" (making one if needed), keeping their order.
        // The tab that was in front of "from" comes to the front; windows that were hidden stay hidden, so nothing flashes.
        public Group Merge(Group from, IntPtr target)
        {
            if (from == null || !Groups.Contains(from) || !N.IsWindow(target)) return null;
            var tg = GroupOf(target);
            if (tg == from) return tg;
            if (tg == null)
            {
                if (!W.Tabbable(target, false, S.Exclude)) return null;
                tg = new Group();
                tg.Tabs.Add(MakeTab(target));
                tg.Active = 0;
                tg.Place = W.Placement(target);
                tg.HavePlace = true;
                tg.Strip = new Strip(this, tg);
                Groups.Add(tg);
                byHwnd[target] = tg;
            }
            var front = from.Current;
            var moved = new List<Tab>(from.Tabs);
            from.Tabs.Clear();
            from.Active = -1;
            Groups.Remove(from);
            var st = from.Strip;
            from.Strip = null;
            if (st != null)
            {
                if (!st.FadeAway(delegate { st.Close(); st.Dispose(); }))
                {
                    st.HideStrip();
                    later.Add(delegate { st.Close(); st.Dispose(); });
                }
            }
            int at = Math.Min(tg.Tabs.Count, tg.Active + 1);
            foreach (var t in moved)
            {
                if (!N.IsWindow(t.H)) { if (t.Icon != null) t.Icon.Dispose(); continue; }
                tg.Tabs.Insert(at++, t);
                byHwnd[t.H] = tg;
            }
            int show = front == null ? -1 : tg.Tabs.IndexOf(front);
            if (show < 0) show = Math.Max(0, Math.Min(tg.Active, tg.Tabs.Count - 1));
            SwitchTo(tg, show, true);
            Program.Log("Merged " + moved.Count + " tabs into a group, now " + tg.Tabs.Count + ".");
            Dirty();
            return tg;
        }

        // The window whose title bar (or tab row) is under the pointer, if it can take a tab.
        public IntPtr FindTarget(Point p, IntPtr dragged, out Rectangle band)
        {
            band = Rectangle.Empty;
            var dg = GroupOf(dragged);
            foreach (var g in Groups)
            {
                if (g == dg || g.Strip == null || !g.Strip.IsUp || g.Current == null) continue;
                var r = g.Strip.Capsule;
                r.Inflate(4, 4);
                if (r.Contains(p)) { band = g.Strip.Capsule; band.Inflate(3, 3); return g.Current.H; }
            }
            foreach (var h in W.TopLevel())
            {
                if (h == dragged || Ours(h)) continue;
                if (!N.IsWindowVisible(h) || N.IsIconic(h) || W.Cloaked(h)) continue;
                int ex = W.ExStyle(h);
                if ((ex & (N.WS_EX_TRANSPARENT | N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE)) != 0) continue;
                var f = W.Frame(h);
                if (!f.Contains(p)) continue;
                // the top window under the pointer
                if (!W.Tabbable(h, true, S.Exclude)) return IntPtr.Zero;
                // A group only takes windows on its tab row (checked above); its title bar is just a title bar.
                if (GroupOf(h) != null) return IntPtr.Zero;
                double s = W.Scale(h);
                int title = (int)(38 * s);
                var mon = W.Monitor(h).rcMonitor.ToRect();
                if (p.Y > f.Top + title) return IntPtr.Zero;
                if (p.Y <= mon.Top + (int)(3 * s)) return IntPtr.Zero; // the top edge snaps windows to full size
                band = new Rectangle(f.Left, f.Top, f.Width, title);
                return h;
            }
            return IntPtr.Zero;
        }

        // ---------------------------------------------------------- pulling a tab out

        public void BeginDetach(Group g, IntPtr h, Point cursor)
        {
            if (!Groups.Contains(g) || g.IndexOf(h) < 0) return;
            Program.Log("Pulled \"" + W.Title(h) + "\" out of its group.");
            var wp = g.Place;
            var cur = g.Current;
            if (cur != null && !cur.Hidden && N.IsWindow(cur.H)) wp = W.Placement(cur.H);
            var oldX = g.Strip != null && g.Strip.IsUp ? g.Strip.Positions() : null;
            bool wasShowing = N.IsWindowVisible(h) && !N.IsIconic(h);
            // No minimize/restore animation for the window coming out or the tab that shows in its place.
            int ai = g.IndexOf(h);
            IntPtr next = IntPtr.Zero;
            if (ai == g.Active && g.Tabs.Count > 1) next = g.Tabs[ai + 1 < g.Tabs.Count ? ai + 1 : ai - 1].H;
            W.NoAnimation(h, next);
            // Above everything first, so the tab that shows in its place never covers it, not even for a frame.
            Lift(h, false);
            var others = new List<IntPtr>();
            foreach (var t in g.Tabs) if (t.H != h) others.Add(t.H);
            Remove(g, h, true, false);
            BehindIt(g, others);
            if (oldX != null && Groups.Contains(g) && g.Strip != null) g.Strip.SlideFrom(oldX); // the other tabs slide closed
            wp.showCmd = N.SW_SHOWNORMAL;
            wp.flags = 0;
            // The window that was showing stays exactly where it is and peels away toward the pointer. A hidden tab
            // appears in the group's spot and does the same, so nothing flashes or jumps.
            if (!wasShowing || N.IsZoomed(h)) W.ShowPlaced(h, wp, true);
            var b = W.Bounds(h);
            double s = W.Scale(h);
            grab = new Point(Math.Min(b.Width / 2, (int)(160 * s)), (int)(20 * s));
            W.Focus(h);
            StartPeel(h, b.Location);
            detached = h;
            candidate = IntPtr.Zero;
            dragTimer.Start();
        }

        // The group (or the window left when it ended) goes right behind the window being pulled out, which is above
        // everything for now: the group stays where it was, just below.
        void BehindIt(Group g, List<IntPtr> others)
        {
            IntPtr rem = IntPtr.Zero;
            if (Groups.Contains(g) && g.Current != null) rem = g.Current.H;
            else foreach (var o in others) if (N.IsWindow(o) && N.IsWindowVisible(o)) { rem = o; break; }
            if (rem == IntPtr.Zero || (W.ExStyle(rem) & N.WS_EX_TOPMOST) != 0) return;
            N.SetWindowPos(rem, N.HWND_TOP, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE);
            if (Groups.Contains(g)) UpdateStrip(g);
        }

        // The pulled-out window glides from where it was to the pointer over a short moment, then follows it exactly.
        Point peelFrom; DateTime peelAt; IntPtr peelWin;
        const double PeelMs = 170;

        void StartPeel(IntPtr h, Point from)
        {
            peelWin = h; peelFrom = from; peelAt = DateTime.UtcNow;
            if (!Fx.On) peelWin = IntPtr.Zero;
        }

        Point PeelPos(IntPtr h, Point target)
        {
            if (h != peelWin) return target;
            double t = (DateTime.UtcNow - peelAt).TotalMilliseconds / PeelMs;
            if (t >= 1) { peelWin = IntPtr.Zero; return target; }
            double e = Fx.Ease(t);
            return new Point((int)Math.Round(peelFrom.X + (target.X - peelFrom.X) * e), (int)Math.Round(peelFrom.Y + (target.Y - peelFrom.Y) * e));
        }

        // A tab being pulled out stays above every other window while it follows the pointer: the group it came from
        // takes the front for a moment as its next tab shows, and would otherwise cover it. Only while dragging; when
        // it's let go it goes back to a normal window, in front.
        IntPtr lifted;
        void Lift(IntPtr h, bool focus)
        {
            if ((W.ExStyle(h) & N.WS_EX_TOPMOST) == 0) // already always on top by itself: leave it be
            {
                N.SetWindowPos(h, N.HWND_TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE);
                lifted = h;
            }
            if (focus) W.Focus(h);
        }

        void Lower(IntPtr h)
        {
            if (lifted != h || h == IntPtr.Zero) return;
            lifted = IntPtr.Zero;
            if (!N.IsWindow(h)) return;
            N.SetWindowPos(h, N.HWND_NOTOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE);
            N.SetWindowPos(h, N.HWND_TOP, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE);
        }

        // Pulls several selected tabs out together: they become a new group that follows the pointer,
        // with the tab you grabbed in front. Drop it on another group to merge, or anywhere to leave it there.
        public void BeginDetachMany(Group g, List<IntPtr> picked, IntPtr grabbed, Point cursor)
        {
            if (!Groups.Contains(g) || picked.Count < 2 || picked.Count >= g.Tabs.Count || !picked.Contains(grabbed)) { BeginDetach(g, grabbed, cursor); return; }
            Program.Log("Pulled " + picked.Count + " tabs out of their group.");
            var wp = g.Place;
            var cur = g.Current;
            if (cur != null && !cur.Hidden && N.IsWindow(cur.H)) wp = W.Placement(cur.H);
            var order = new List<IntPtr>();
            foreach (var t in g.Tabs) if (picked.Contains(t.H)) order.Add(t.H); // keep their order
            var oldX = g.Strip != null && g.Strip.IsUp ? g.Strip.Positions() : null;
            bool wasShowing = N.IsWindowVisible(grabbed) && !N.IsIconic(grabbed);
            foreach (var h in order) W.NoAnimation(h, IntPtr.Zero);
            Lift(grabbed, false);
            var others = new List<IntPtr>();
            foreach (var t in g.Tabs) if (!order.Contains(t.H)) others.Add(t.H);
            foreach (var h in order) Remove(g, h, true, false);
            BehindIt(g, others);
            if (oldX != null && Groups.Contains(g) && g.Strip != null) g.Strip.SlideFrom(oldX);
            foreach (var h in order) if (h != grabbed && N.IsWindow(h) && N.IsWindowVisible(h)) W.Hide(h);
            wp.showCmd = N.SW_SHOWNORMAL;
            wp.flags = 0;
            if (!wasShowing || N.IsZoomed(grabbed)) W.ShowPlaced(grabbed, wp, true);
            var b = W.Bounds(grabbed);
            double sc = W.Scale(grabbed);
            grab = new Point(Math.Min(b.Width / 2, (int)(160 * sc)), (int)(20 * sc));
            W.Focus(grabbed);
            StartPeel(grabbed, b.Location);
            var ng = new Group();
            foreach (var h in order)
            {
                if (!N.IsWindow(h)) continue;
                var t = MakeTab(h);
                t.Hidden = h != grabbed;
                t.Grace = DateTime.UtcNow.AddMilliseconds(700);
                ng.Tabs.Add(t);
                byHwnd[h] = ng;
            }
            ng.Active = ng.IndexOf(grabbed);
            ng.Place = W.Placement(grabbed);
            ng.HavePlace = true;
            ng.Color = g.Color;
            ng.Strip = new Strip(this, ng);
            Groups.Add(ng);
            Dirty();
            UpdateStrip(ng);
            detached = grabbed;
            candidate = IntPtr.Zero;
            dragTimer.Start();
        }

        void DetachTick()
        {
            int button = N.GetSystemMetrics(N.SM_SWAPBUTTON) != 0 ? N.VK_RBUTTON : N.VK_LBUTTON;
            N.POINT p;
            N.GetCursorPos(out p);
            if (!N.IsWindow(detached)) { detached = IntPtr.Zero; lifted = IntPtr.Zero; dragTimer.Stop(); hint.HideHint(); return; }
            if ((N.GetAsyncKeyState(button) & 0x8000) == 0)
            {
                IntPtr h = detached;
                detached = IntPtr.Zero;
                dragTimer.Stop();
                if (h == peelWin)
                {
                    // let go before the glide finished: finish it right where the pointer is
                    peelWin = IntPtr.Zero;
                    N.SetWindowPos(h, IntPtr.Zero, p.X - grab.X, p.Y - grab.Y, 0, 0, N.SWP_NOSIZE | N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                }
                Lower(h);
                bool drop = hint.IsUp && candidate != IntPtr.Zero && N.IsWindow(candidate);
                IntPtr target = candidate;
                if (drop) hint.HideNow(); else hint.HideHint();
                candidate = IntPtr.Zero;
                DragHover();
                if (drop) Drop(h, target); else W.Focus(h);
                return;
            }
            var at = PeelPos(detached, new Point(p.X - grab.X, p.Y - grab.Y));
            var now = W.Bounds(detached);
            if (now.X != at.X || now.Y != at.Y)
                N.SetWindowPos(detached, IntPtr.Zero, at.X, at.Y, 0, 0, N.SWP_NOSIZE | N.SWP_NOZORDER | N.SWP_NOACTIVATE | N.SWP_NOOWNERZORDER);
            Track(detached);
        }

        // ---------------------------------------------------------- saved groups

        public void AskSave(Group g)
        {
            if (!Groups.Contains(g) || Quiet) return;
            string suggested = g.Apps();
            if (suggested.Length > 40) suggested = suggested.Substring(0, 40).Trim();
            using (var d = new SaveDialog(suggested, Look.Dark(S)))
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                string name = Saved.CleanName(d.NameBox.Text);
                if (name.Length == 0) return;
                SaveGroup(g, name, d.KeepBox.Checked);
            }
        }

        public SavedGroup SaveGroup(Group g, string name, bool keep)
        {
            if (!Groups.Contains(g)) return null;
            name = Saved.CleanName(name);
            if (name.Length == 0) return null;
            var sg = new SavedGroup();
            sg.Name = name;
            sg.Color = g.Color;
            sg.Keep = keep;
            foreach (var t in g.Tabs)
            {
                var st = new SavedTab();
                st.Exe = t.Exe;
                st.Title = t.Title;
                if (st.Exe.Length > 0) sg.Tabs.Add(st);
            }
            var old = FindSaved(name);
            if (old != null) SavedList[SavedList.IndexOf(old)] = sg; else SavedList.Add(sg);
            foreach (var x in Groups) if (x != g && string.Equals(x.Saved, name, StringComparison.OrdinalIgnoreCase)) x.Saved = "";
            g.Saved = name;
            WriteSaved();
            Program.Log("Saved group \"" + name + "\" (" + sg.Tabs.Count + " tabs" + (keep ? ", kept together" : "") + ").");
            Dirty();
            return sg;
        }

        public void SetKeep(string name, bool keep)
        {
            var sg = FindSaved(name);
            if (sg == null) return;
            sg.Keep = keep;
            WriteSaved();
        }

        void WriteSaved()
        {
            Saved.Write(GroupsPath, SavedList);
            groupsStamp = Files.Stamp(GroupsPath);
            statusDirty = true;
        }

        // The tabbable windows on screen, front to back.
        List<IntPtr> AppWindows()
        {
            var list = new List<IntPtr>();
            foreach (var h in W.TopLevel()) if (W.Tabbable(h, true, S.Exclude)) list.Add(h);
            return list;
        }

        IntPtr Match(SavedTab st, List<IntPtr> wins, HashSet<IntPtr> used)
        {
            IntPtr loose = IntPtr.Zero, grouped = IntPtr.Zero;
            foreach (var h in wins)
            {
                if (used.Contains(h) || !string.Equals(W.ExeOf(h), st.Exe, StringComparison.OrdinalIgnoreCase)) continue;
                if (st.Title.Length > 0 && W.Title(h) == st.Title) return h;
                if (GroupOf(h) == null) { if (loose == IntPtr.Zero) loose = h; }
                else if (grouped == IntPtr.Zero) grouped = h;
            }
            return loose != IntPtr.Zero ? loose : grouped;
        }

        public void OpenSaved(string name)
        {
            var sg = FindSaved(name);
            if (sg == null) { Program.Log("No saved group called \"" + name + "\"."); return; }
            foreach (var g in Groups)
            {
                if (!string.Equals(g.Saved, sg.Name, StringComparison.OrdinalIgnoreCase) || g.Current == null) continue;
                SwitchTo(g, g.Active, true);
                return;
            }
            var wins = AppWindows();
            var used = new HashSet<IntPtr>();
            var picked = new List<IntPtr>();
            foreach (var st in sg.Tabs)
            {
                IntPtr h = Match(st, wins, used);
                if (h != IntPtr.Zero) { used.Add(h); picked.Add(h); }
                else Launch(sg, st);
            }
            anchors.Remove(sg.Name);
            if (picked.Count == 0) return;
            IntPtr first = picked[0];
            var og = GroupOf(first);
            if (og != null) Remove(og, first, true, true);
            anchors[sg.Name] = first;
            Group grp = null;
            for (int i = 1; i < picked.Count; i++)
            {
                var o = GroupOf(picked[i]);
                if (o != null) Remove(o, picked[i], true, true);
                var j = Join(picked[i], first);
                if (j != null) grp = j;
            }
            if (grp != null)
            {
                grp.Saved = sg.Name;
                grp.Color = sg.Color;
                if (grp.Strip != null) grp.Strip.Redraw();
                SwitchTo(grp, 0, true);
            }
            else W.Focus(first);
            Program.Log("Opened saved group \"" + sg.Name + "\": " + picked.Count + " window(s) found, " + (sg.Tabs.Count - picked.Count) + " starting.");
        }

        void Launch(SavedGroup sg, SavedTab st)
        {
            if (!File.Exists(st.Exe)) { Program.Log("Can't start " + st.Exe + " (not found)."); return; }
            var p = new Pending();
            p.Saved = sg.Name;
            p.Tab = st;
            p.Before = new HashSet<IntPtr>(W.TopLevel());
            p.Until = DateTime.UtcNow.AddSeconds(30);
            try
            {
                var psi = new ProcessStartInfo(st.Exe);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = Path.GetDirectoryName(st.Exe);
                Process.Start(psi);
                pending.Add(p);
            }
            catch (Exception ex) { Program.Log("Couldn't start " + st.Exe + ": " + ex.Message); }
        }

        void CheckPending()
        {
            if (pending.Count == 0) return;
            var now = DateTime.UtcNow;
            List<IntPtr> wins = null;
            foreach (var p in pending.ToArray())
            {
                if (now > p.Until) { pending.Remove(p); continue; }
                if (wins == null) wins = AppWindows();
                if (p.Into != null) { if (JoinNewTab(p, wins)) pending.Remove(p); continue; }
                foreach (var h in wins)
                {
                    if (p.Before.Contains(h) || GroupOf(h) != null) continue;
                    if (!string.Equals(W.ExeOf(h), p.Tab.Exe, StringComparison.OrdinalIgnoreCase)) continue;
                    pending.Remove(p);
                    p.Before.Add(h);
                    AttachToSaved(p.Saved, h);
                    break;
                }
            }
        }

        // ---------------------------------------------------------- the "+" button: an app opened as a new tab

        public AppPicker picker;

        public void NewTab(Group g)
        {
            if (g == null || g.Strip == null || !Groups.Contains(g)) return;
            if (picker != null && !picker.IsDisposed) { picker.Close(); picker = null; return; }
            var at = g.Strip.PlusScreen();
            double sc = W.Scale(g.Current != null ? g.Current.H : g.Strip.Handle);
            picker = new AppPicker(Look.Dark(S), Look.Accent(S, g.Color), sc, Dir, delegate(AppCatalog.App app) { LaunchInto(g, app); });
            picker.ShowBelow(at);
        }

        public void LaunchInto(Group g, AppCatalog.App app)
        {
            var p = new Pending();
            p.Into = g;
            p.Before = new HashSet<IntPtr>(W.TopLevel());
            p.Until = DateTime.UtcNow.AddSeconds(25);
            p.ExeName = app.ExeName;
            p.AppId = app.Id;
            p.FrontAtStart = N.GetForegroundWindow();
            if (!AppCatalog.Launch(app)) return;
            pending.Add(p);
            Program.Log("Opening " + app.Name + " as a new tab.");
        }

        // The app's first new window joins the group, at the end of the row. An app that only brings back a window
        // it already had (one that allows a single window) adds that window instead, if it's not in a group yet.
        bool JoinNewTab(Pending p, List<IntPtr> wins)
        {
            var g = p.Into;
            if (!Groups.Contains(g) || g.Current == null) return true;
            IntPtr pick = IntPtr.Zero;
            foreach (var h in wins)
            {
                if (p.Before.Contains(h) || GroupOf(h) != null) continue;
                if (pick == IntPtr.Zero) pick = h;
                if (IsApp(p, h)) { pick = h; break; }
            }
            if (pick == IntPtr.Zero)
            {
                // Apps that keep one window (like Clock) bring back the one they had instead of opening another.
                var fg = N.GetForegroundWindow();
                if (fg != p.FrontAtStart && GroupOf(fg) == null && wins.Contains(fg) && IsApp(p, fg)) pick = fg;
            }
            if (pick == IntPtr.Zero) return false;
            var j = Join(pick, g.Current.H);
            if (j != null)
            {
                int i = j.IndexOf(pick);
                if (i >= 0 && i != j.Tabs.Count - 1) MoveTab(j, i, j.Tabs.Count - 1);
            }
            return true;
        }

        // True if window h belongs to the app the "+" button opened: by its program file, or for a Store app by its ID.
        static bool IsApp(Pending p, IntPtr h)
        {
            if (p.ExeName.Length > 0 && string.Equals(Path.GetFileName(W.ExeOf(h)), p.ExeName, StringComparison.OrdinalIgnoreCase)) return true;
            if (p.AppId.Length == 0 || !W.IsFrame(h)) return false;
            return string.Equals(W.AppId(h), p.AppId, StringComparison.OrdinalIgnoreCase);
        }

        void AttachToSaved(string name, IntPtr h)
        {
            var sg = FindSaved(name);
            foreach (var g in Groups)
            {
                if (!string.Equals(g.Saved, name, StringComparison.OrdinalIgnoreCase) || g.Current == null) continue;
                Join(h, g.Current.H);
                return;
            }
            IntPtr a;
            if (anchors.TryGetValue(name, out a) && a != h && N.IsWindow(a) && N.IsWindowVisible(a))
            {
                var g = Join(h, a);
                if (g != null)
                {
                    g.Saved = name;
                    if (sg != null) { g.Color = sg.Color; if (g.Strip != null) g.Strip.Redraw(); }
                    Dirty();
                }
                return;
            }
            anchors[name] = h;
        }

        // "Keep these apps together": a window that just opened joins the others from its saved group.
        void CheckFresh()
        {
            if (fresh.Count == 0) return;
            var now = DateTime.UtcNow;
            foreach (var kv in new List<KeyValuePair<IntPtr, DateTime>>(fresh))
            {
                if ((now - kv.Value).TotalMilliseconds < 700) continue;
                fresh.Remove(kv.Key);
                IntPtr h = kv.Key;
                if (GroupOf(h) != null || !W.Tabbable(h, true, S.Exclude)) continue;
                string exe = W.ExeOf(h);
                if (exe.Length == 0) continue;
                foreach (var sg in SavedList)
                {
                    if (!sg.Keep) continue;
                    int want = sg.CountExe(exe);
                    if (want == 0) continue;
                    Group live = null;
                    foreach (var g in Groups) if (string.Equals(g.Saved, sg.Name, StringComparison.OrdinalIgnoreCase)) live = g;
                    if (live != null)
                    {
                        int have = 0;
                        foreach (var t in live.Tabs) if (string.Equals(t.Exe, exe, StringComparison.OrdinalIgnoreCase)) have++;
                        if (have < want && live.Current != null) { Join(h, live.Current.H); break; }
                        continue;
                    }
                    IntPtr partner = IntPtr.Zero;
                    foreach (var w in AppWindows())
                    {
                        if (w == h || GroupOf(w) != null) continue;
                        string e2 = W.ExeOf(w);
                        if (sg.CountExe(e2) == 0) continue;
                        if (string.Equals(e2, exe, StringComparison.OrdinalIgnoreCase) && want < 2) continue;
                        partner = w;
                        break;
                    }
                    if (partner == IntPtr.Zero) continue;
                    var made = Join(h, partner);
                    if (made != null)
                    {
                        made.Saved = sg.Name;
                        made.Color = sg.Color;
                        if (made.Strip != null) made.Strip.Redraw();
                        Program.Log("Kept together: " + sg.Name);
                        Dirty();
                    }
                    break;
                }
            }
        }

        // ---------------------------------------------------------- surviving updates and restarts

        static string BootStamp()
        {
            var boot = DateTime.UtcNow - TimeSpan.FromMilliseconds(N.GetTickCount64());
            return boot.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
        }

        static bool SameBoot(string stamp)
        {
            DateTime a, b;
            if (!DateTime.TryParseExact(stamp, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out a)) return false;
            DateTime.TryParseExact(BootStamp(), "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out b);
            return Math.Abs((a - b).TotalMinutes) <= 2;
        }

        public void SaveState(bool exiting)
        {
            stateDirty = false;
            if (frozen) return;
            var sb = new StringBuilder();
            sb.AppendLine("# Window Tabs: the groups open right now. Written by Window Tabs; used to bring them back after an update.");
            sb.AppendLine("Boot=" + BootStamp());
            if (exiting) sb.AppendLine("Exited=" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture));
            foreach (var g in Groups)
            {
                var cur = g.Current;
                sb.AppendLine("Group=" + (cur == null ? 0 : cur.H.ToInt64()) + "|" + g.Color + "|" + g.Saved);
                foreach (var t in g.Tabs) sb.AppendLine("Tab=" + t.H.ToInt64() + "|" + t.Pid);
            }
            try { Directory.CreateDirectory(Dir); } catch { }
            Files.WriteAll(StatePath, sb.ToString());
        }

        class StateGroup { public long Active; public string Color = "", Saved = ""; public List<long[]> Tabs = new List<long[]>(); }

        static List<StateGroup> ReadState(string path, out bool usable)
        {
            usable = false;
            var list = new List<StateGroup>();
            string[] lines;
            try { if (!File.Exists(path)) return list; lines = File.ReadAllLines(path); } catch { return list; }
            string boot = "", exited = "";
            StateGroup cur = null;
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (line.StartsWith("#") || eq <= 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                var f = v.Split('|');
                long a, b;
                if (k == "Boot") boot = v;
                else if (k == "Exited") exited = v;
                else if (k == "Group")
                {
                    cur = new StateGroup();
                    long.TryParse(f[0], out cur.Active);
                    if (f.Length > 1) cur.Color = f[1];
                    if (f.Length > 2) cur.Saved = f[2];
                    list.Add(cur);
                }
                else if (k == "Tab" && cur != null && f.Length >= 2 && long.TryParse(f[0], out a) && long.TryParse(f[1], out b))
                    cur.Tabs.Add(new long[] { a, b });
            }
            if (!SameBoot(boot)) return list;
            usable = true;
            DateTime ex;
            // After a normal stop, only an update (a quick restart) brings the groups back.
            if (exited.Length > 0 && DateTime.TryParseExact(exited, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out ex)
                && (DateTime.UtcNow - ex).TotalMinutes > 10) usable = false;
            return list;
        }

        static bool Alive(long[] tab)
        {
            var h = new IntPtr(tab[0]);
            return N.IsWindow(h) && W.Pid(h) == (int)tab[1];
        }

        void RestoreState()
        {
            bool usable;
            var list = ReadState(StatePath, out usable);
            if (list.Count == 0) return;
            if (!usable) { Rescue(StatePath); return; }
            int made = 0;
            foreach (var sg in list)
            {
                var alive = new List<IntPtr>();
                foreach (var t in sg.Tabs) if (Alive(t) && GroupOf(new IntPtr(t[0])) == null && W.Tabbable(new IntPtr(t[0]), false, S.Exclude)) alive.Add(new IntPtr(t[0]));
                if (alive.Count < 2)
                {
                    foreach (var h in alive) if (!N.IsWindowVisible(h)) N.ShowWindow(h, N.SW_SHOWNA);
                    continue;
                }
                IntPtr front = new IntPtr(sg.Active);
                int fi = alive.IndexOf(front);
                if (fi < 0 || !N.IsWindowVisible(front))
                {
                    fi = 0;
                    for (int i = 0; i < alive.Count; i++) if (N.IsWindowVisible(alive[i])) { fi = i; break; }
                    front = alive[fi];
                }
                if (!N.IsWindowVisible(front)) N.ShowWindow(front, N.SW_SHOWNA);
                var g = new Group();
                g.Color = sg.Color;
                g.Saved = sg.Saved;
                g.Place = W.Placement(front);
                g.HavePlace = true;
                foreach (var h in alive)
                {
                    var t = MakeTab(h);
                    g.Tabs.Add(t);
                    byHwnd[h] = g;
                }
                g.Active = fi;
                g.Strip = new Strip(this, g);
                Groups.Add(g);
                for (int i = 0; i < g.Tabs.Count; i++)
                {
                    if (i == fi) continue;
                    var t = g.Tabs[i];
                    t.Hidden = true;
                    t.Grace = DateTime.UtcNow.AddMilliseconds(700);
                    if (N.IsWindowVisible(t.H)) W.Hide(t.H);
                }
                UpdateStrip(g);
                made++;
            }
            if (made > 0) Program.Log("Brought back " + made + " group(s).");
            Dirty();
        }

        // Shows windows a stopped copy left hidden. Used at start (after a crash in an old session) and by the uninstaller.
        public static int Rescue(string statePath)
        {
            bool usable;
            var list = ReadState(statePath, out usable);
            int shown = 0;
            foreach (var sg in list)
            {
                IntPtr front = new IntPtr(sg.Active);
                bool haveFront = false;
                N.WINDOWPLACEMENT wp = new N.WINDOWPLACEMENT();
                foreach (var t in sg.Tabs)
                    if (t[0] == sg.Active && Alive(t) && N.IsWindowVisible(front)) { wp = W.Placement(front); haveFront = true; }
                foreach (var t in sg.Tabs)
                {
                    if (!Alive(t)) continue;
                    var h = new IntPtr(t[0]);
                    if (N.IsWindowVisible(h)) continue;
                    if (haveFront) W.ShowPlaced(h, wp, false); else N.ShowWindow(h, N.SW_SHOWNA);
                    shown++;
                }
            }
            try { File.Delete(statePath); } catch { }
            // and give every window its own taskbar button back
            foreach (var h in W.TopLevel())
            {
                if (N.IsHungAppWindow(h)) continue;
                string id = Taskbar.GetId(h);
                if (Taskbar.Ours(id)) { Taskbar.Badge(h, 0, Color.Empty); Taskbar.SetId(h, null); }
            }
            if (shown > 0) Program.Log("Showed " + shown + " window(s) left hidden by an earlier copy.");
            return shown;
        }

        void WriteStatus()
        {
            statusDirty = false;
            if (frozen) return;
            int tabs = 0;
            foreach (var g in Groups) tabs += g.Tabs.Count;
            var sb = new StringBuilder();
            sb.AppendLine("Running=true");
            sb.AppendLine("Groups=" + Groups.Count);
            sb.AppendLine("Tabs=" + tabs);
            sb.AppendLine("HotkeysOk=" + (hotkeysOk ? "true" : "false"));
            foreach (var g in Groups) sb.AppendLine("Open=" + g.Saved + "|" + g.Tabs.Count + "|" + g.Apps().Replace("|", " "));
            try { Directory.CreateDirectory(Dir); } catch { }
            Files.WriteAll(StatusPath, sb.ToString());
        }
    }

    // ======================================================================
    // A plain window from a separate process, for the self-test
    // ======================================================================

    // Tells the test window the moment it's shown or hidden, however that's done (ShowWindow, SetWindowPos or
    // SetWindowPlacement).
    class ShowWatch : NativeWindow
    {
        public Action<bool> Shown;
        bool vis;
        protected override void WndProc(ref Message m)
        {
            bool? now = null;
            if (m.Msg == 0x0018) now = m.WParam != IntPtr.Zero; // WM_SHOWWINDOW
            else if (m.Msg == 0x0047) // WM_WINDOWPOSCHANGED
            {
                int flags = Marshal.ReadInt32(m.LParam, IntPtr.Size * 2 + 16);
                if ((flags & 0x40) != 0) now = true; else if ((flags & 0x80) != 0) now = false;
            }
            if (now.HasValue && now.Value != vis) { vis = now.Value; if (Shown != null) Shown(vis); }
            base.WndProc(ref m);
        }
    }

    static class TestWindow
    {
        public static void Run(string[] args)
        {
            var f = new Form();
            f.Text = args.Length > 1 ? args[1] : "Window Tabs test";
            f.StartPosition = FormStartPosition.Manual;
            int x = 100, y = 100;
            if (args.Length > 3) { int.TryParse(args[2], out x); int.TryParse(args[3], out y); }
            f.Bounds = new Rectangle(x, y, 640, 420);
            f.BackColor = Color.FromArgb(245, 246, 248);
            // each test window has its own coloured icon, so the taskbar pictures show which is which
            try
            {
                int hue = Math.Abs(f.Text.GetHashCode()) % 6;
                var cols = new[] { Color.FromArgb(40, 110, 230), Color.FromArgb(240, 130, 30), Color.FromArgb(40, 170, 90), Color.FromArgb(200, 50, 60), Color.FromArgb(140, 70, 200), Color.FromArgb(20, 160, 170) };
                using (var bmp = new Bitmap(32, 32))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.Clear(Color.Transparent);
                        using (var b = new SolidBrush(cols[hue])) g.FillEllipse(b, 1, 1, 30, 30);
                        using (var fnt = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(f.Text.Length > 8 ? f.Text.Substring(8, 1) : "?", fnt, Brushes.White, new RectangleF(0, 0, 32, 32), sf);
                    }
                    f.Icon = Icon.FromHandle(bmp.GetHicon());
                }
            }
            catch { }
            var l = new Label();
            l.Text = f.Text;
            l.Font = new Font("Segoe UI", 20f);
            l.AutoSize = true;
            l.Location = new Point(24, 24);
            f.Controls.Add(l);
            if (f.Text.Contains("Tint"))
            {
                // One known colour, light or dark, so the flash test can tell it from a blank window.
                bool dk = f.Text.Contains("Dark");
                f.BackColor = dk ? Color.FromArgb(34, 48, 30) : Color.FromArgb(226, 236, 214);
                l.ForeColor = dk ? Color.FromArgb(200, 220, 190) : Color.FromArgb(40, 60, 30);
            }
            if (f.Text.Contains("Lazy"))
            {
                // Like the new Outlook or Teams: each time it's shown it's plain white for a moment until it has drawn.
                l.Visible = false;
                bool blank = false;
                var ready = new System.Windows.Forms.Timer { Interval = 300 };
                ready.Tick += delegate { ready.Stop(); blank = false; f.Invalidate(); };
                f.Paint += delegate(object o, PaintEventArgs e)
                {
                    if (blank) { e.Graphics.Clear(Color.White); return; }
                    e.Graphics.Clear(Color.FromArgb(40, 170, 90));
                    using (var fnt = new Font("Segoe UI", 20f))
                        e.Graphics.DrawString(f.Text, fnt, Brushes.White, 24, 24);
                    // like a real app's content: lots going on, not one flat colour
                    for (int sy = 70; sy < f.ClientSize.Height; sy += 22) e.Graphics.FillRectangle(Brushes.DarkGreen, 0, sy, f.ClientSize.Width, 9);
                    for (int sx = 0; sx < f.ClientSize.Width; sx += 26) e.Graphics.FillRectangle(Brushes.SeaGreen, sx, 70, 10, f.ClientSize.Height - 70);
                };
                var watch = new ShowWatch();
                watch.Shown = delegate(bool on)
                {
                    blank = true; // drops what it drew while hidden
                    if (!on) { ready.Stop(); return; }
                    f.Invalidate();
                    ready.Stop(); ready.Start();
                };
                f.HandleCreated += delegate { watch.AssignHandle(f.Handle); };
            }
            if (f.Text.Contains("Slow"))
            {
                // Like many real apps: on close, the window hides at once and the app takes a moment to quit.
                bool closing = false;
                f.FormClosing += delegate(object o, FormClosingEventArgs e)
                {
                    if (closing) return;
                    closing = true;
                    e.Cancel = true;
                    f.Hide();
                    var t = new System.Windows.Forms.Timer { Interval = 1000 };
                    t.Tick += delegate { t.Stop(); Application.Exit(); };
                    t.Start();
                };
            }
            Application.Run(f);
        }
    }

    // ======================================================================
    // Self-test (CI): real windows in another process, grouped and switched
    // ======================================================================

    static class SelfTest
    {
        static void Shot(string dir, string name, Rectangle r)
        {
            try
            {
                using (var b = new Bitmap(r.Width, r.Height))
                {
                    using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    b.Save(Path.Combine(dir, name), ImageFormat.Png);
                }
            }
            catch (Exception ex) { Program.Log("test: picture " + name + ": " + ex.Message); }
        }

        // Glides the pointer along the middle of the taskbar, resting on each button, until 'done' says so. Pictures of
        // the first few preview pop-ups that show are stacked into one image for the build log.
        static bool SweepTaskbar(string dir, string name, Func<bool> done) { return SweepTaskbar(dir, name, done, false); }
        static bool SweepTaskbar(string dir, string name, Func<bool> done, bool stay)
        {
            var bar = Screen.PrimaryScreen.Bounds; var work = Screen.PrimaryScreen.WorkingArea;
            int top = work.Bottom, hgt = bar.Bottom - work.Bottom;
            if (hgt < 10) return false;
            var shots = new List<Bitmap>();
            int lastShotX = -1000;
            bool ok = false;
            for (int x = bar.Left + bar.Width * 2 / 5; x < bar.Right - bar.Width / 6 && !ok; x += 20)
            {
                MoveTo(new Point(x, top + hgt / 2));
                Pump(700);
                ok = done();
                IntPtr th = N.FindWindow("TaskListThumbnailWnd", null);
                bool pop = th != IntPtr.Zero && N.IsWindowVisible(th);
                if ((pop || ok) && shots.Count < 5 && x - lastShotX >= 40)
                {
                    lastShotX = x;
                    var r = new Rectangle(bar.Left, Math.Max(bar.Top, top - 300), bar.Width, bar.Bottom - Math.Max(bar.Top, top - 300));
                    var b = new Bitmap(r.Width, r.Height);
                    using (var gg = Graphics.FromImage(b)) gg.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    shots.Add(b);
                    Program.Log("test: preview pop-up at x=" + x + " (thumbnail window " + pop + ")");
                }
            }
            if (!stay || !ok) { MoveTo(new Point(bar.Left + bar.Width / 2, bar.Top + bar.Height / 3)); Pump(500); }
            if (shots.Count > 0)
            {
                try
                {
                    using (var sheet = new Bitmap(shots[0].Width, shots[0].Height * shots.Count))
                    {
                        using (var gs = Graphics.FromImage(sheet)) for (int i = 0; i < shots.Count; i++) gs.DrawImage(shots[i], 0, i * shots[0].Height);
                        sheet.Save(Path.Combine(dir, name), ImageFormat.Png);
                    }
                }
                catch { }
                foreach (var b in shots) b.Dispose();
            }
            return ok;
        }

        // The taskbar, for the build log.
        static void TaskbarShot(string dir, string name)
        {
            var bar = Screen.PrimaryScreen.Bounds; var work = Screen.PrimaryScreen.WorkingArea;
            int h = Math.Max(48, bar.Bottom - work.Bottom);
            Shot(dir, name, new Rectangle(bar.Left, bar.Bottom - h, bar.Width, h));
        }

        static readonly StringBuilder report = new StringBuilder();
        static int failures;

        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, IntPtr bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

        // A 4x4 32-bit DIB with only its top row drawn (opaque red), bottom-up as the shell's icons are, or top-down.
        static IntPtr TestDib(bool bottomUp)
        {
            IntPtr bmi = Marshal.AllocHGlobal(44);
            try
            {
                for (int i = 0; i < 44; i++) Marshal.WriteByte(bmi, i, 0);
                Marshal.WriteInt32(bmi, 0, 40); Marshal.WriteInt32(bmi, 4, 4); Marshal.WriteInt32(bmi, 8, bottomUp ? 4 : -4);
                Marshal.WriteInt16(bmi, 12, 1); Marshal.WriteInt16(bmi, 14, 32);
                IntPtr bits;
                IntPtr hb = CreateDIBSection(IntPtr.Zero, bmi, 0, out bits, IntPtr.Zero, 0);
                if (hb == IntPtr.Zero) return hb;
                int topRow = bottomUp ? 3 : 0; // bottom-up keeps the top row last in memory
                for (int x = 0; x < 4; x++) Marshal.WriteInt32(bits, (topRow * 4 + x) * 4, unchecked((int)0xFFFF0000));
                return hb;
            }
            finally { Marshal.FreeHGlobal(bmi); }
        }

        // The PNG frame of this size from an .ico file (System.Drawing's Icon can't read PNG frames).
        static Bitmap IcoFrame(string path, int size)
        {
            try
            {
                var b = File.ReadAllBytes(path);
                int n = BitConverter.ToInt16(b, 4);
                for (int i = 0; i < n; i++)
                {
                    int e = 6 + 16 * i;
                    if ((b[e] == 0 ? 256 : b[e]) != size) continue;
                    int len = BitConverter.ToInt32(b, e + 8), off = BitConverter.ToInt32(b, e + 12);
                    using (var ms = new MemoryStream(b, off, len)) using (var img = Image.FromStream(ms)) return new Bitmap(img);
                }
            }
            catch { }
            return null;
        }

        static void Check(bool ok, string what)
        {
            report.AppendLine((ok ? "PASS  " : "FAIL  ") + what);
            if (!ok) failures++;
        }

        static void Pump(int ms)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(15); }
        }

        static bool Near(Rectangle a, Rectangle b, int tol)
        {
            return Math.Abs(a.Left - b.Left) <= tol && Math.Abs(a.Top - b.Top) <= tol && Math.Abs(a.Width - b.Width) <= tol && Math.Abs(a.Height - b.Height) <= tol;
        }

        static IntPtr WaitWindow(string title)
        {
            var until = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < until)
            {
                IntPtr h = N.FindWindow(null, title);
                if (h != IntPtr.Zero && N.IsWindowVisible(h)) return h;
                Pump(100);
            }
            return IntPtr.Zero;
        }

        // A real mouse move (as if from a mouse), to an absolute point on the main screen.
        static void MoveTo(Point p)
        {
            var b = Screen.PrimaryScreen.Bounds;
            int x = (int)Math.Round(p.X * 65535.0 / Math.Max(1, b.Width - 1)), y = (int)Math.Round(p.Y * 65535.0 / Math.Max(1, b.Height - 1));
            N.mouse_event(0x8001, x, y, 0, IntPtr.Zero); // MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE
        }

        // Presses the left button at "from", glides to "to", waits "hold" ms there, and lets go.
        static void Drag(Point from, Point to, int hold, MethodInvoker during)
        {
            Drag(from, new[] { to }, hold, during);
        }

        // Same, gliding through each point in turn (holding at each) before letting go at the last.
        static void Drag(Point from, Point[] path, int hold, MethodInvoker during)
        {
            MoveTo(from);
            Pump(120);
            N.mouse_event(0x2, 0, 0, 0, IntPtr.Zero); // left down
            Pump(150);
            foreach (var to in path)
            {
                for (int i = 1; i <= 25; i++)
                {
                    MoveTo(new Point(from.X + (to.X - from.X) * i / 25, from.Y + (to.Y - from.Y) * i / 25));
                    Pump(20);
                    if (during != null) during();
                }
                var until = DateTime.UtcNow.AddMilliseconds(hold);
                while (DateTime.UtcNow < until) { Pump(40); if (during != null) during(); }
                from = to;
            }
            N.mouse_event(0x4, 0, 0, 0, IntPtr.Zero); // left up
        }

        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(N.POINT p);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SystemParametersInfo(int action, int param, ref int value, int ini);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);

        // Presses Win+<key> (Win+Left snaps the window in front to the left half).
        static void WinKey(byte vk)
        {
            keybd_event(0x5B, 0, 0, IntPtr.Zero);
            keybd_event(vk, 0, 0, IntPtr.Zero);
            keybd_event(vk, 0, 2, IntPtr.Zero);
            keybd_event(0x5B, 0, 2, IntPtr.Zero);
        }
        // Turns "show window contents while dragging" on or off; returns whether it was on before.
        static bool FullDrag(bool on)
        {
            int full = 1, none = 0;
            try { SystemParametersInfo(0x26 /* SPI_GETDRAGFULLWINDOWS */, 0, ref full, 0); } catch { }
            try { SystemParametersInfo(0x25 /* SPI_SETDRAGFULLWINDOWS */, on ? 1 : 0, ref none, 0); } catch { }
            return full != 0;
        }
        static IntPtr WindowAt(Point p) { var q = new N.POINT(); q.X = p.X; q.Y = p.Y; return WindowFromPoint(q); }

        static bool IsAboveFor(IntPtr strip, IntPtr win)
        {
            IntPtr h = win;
            for (int i = 0; i < 400; i++) { h = N.GetWindow(h, N.GW_HWNDPREV); if (h == IntPtr.Zero) return false; if (h == strip) return true; }
            return false;
        }

        static int VisibleCount(Group g)
        {
            int n = 0;
            foreach (var t in g.Tabs) if (N.IsWindowVisible(t.H)) n++;
            return n;
        }

        public static string Only = ""; // "peek": just the taskbar peek test; "close": just closing tabs from their previews

        public static int Run(string dir)
        {
            var procs = new List<Process>();
            Manager m = null;
            try { Directory.CreateDirectory(dir); } catch { }
            foreach (var f in new[] { "settings.ini", "groups.ini", "state.ini", "status.ini" }) try { File.Delete(Path.Combine(dir, f)); } catch { }
            // Most drags below test plain dropping; the Shift ones turn HoldShift on for themselves.
            try { File.WriteAllText(Path.Combine(dir, "settings.ini"), "HoldShift=false\r\n"); } catch { }
            Program.SetLog(Path.Combine(dir, "log.txt"));
            // The test windows run from a copy with another name: Window Tabs never tabs its own program.
            string exe = Path.Combine(dir, "WTTestApp.exe");
            try { File.Copy(Application.ExecutablePath, exe, true); } catch { exe = Application.ExecutablePath; }
            if (Only == "peek" || Only == "close")
            {
                try { m = new Manager(dir); m.Quiet = true; m.Start(false); Pump(300); if (Only == "peek") PeekTest(dir, m, exe); else PreviewCloseTest(dir, m, exe); m.ShowAll(false); m.Dispose(); m = null; }
                catch (Exception ex) { Check(false, "unexpected error: " + ex); }
                return Finish(dir, procs, m);
            }
            try
            {
                string[] names = { "WT Test Alpha", "WT Test Bravo", "WT Test Charlie" };
                int[][] spots = { new[] { 120, 160 }, new[] { 420, 260 }, new[] { 720, 360 } };
                for (int i = 0; i < 3; i++)
                    procs.Add(Process.Start(exe, "--testwindow \"" + names[i] + "\" " + spots[i][0] + " " + spots[i][1]));
                IntPtr a = WaitWindow(names[0]), b = WaitWindow(names[1]), c = WaitWindow(names[2]);
                Check(a != IntPtr.Zero && b != IntPtr.Zero && c != IntPtr.Zero, "three test windows opened");
                if (a == IntPtr.Zero || b == IntPtr.Zero || c == IntPtr.Zero) return Finish(dir, procs, m);

                m = new Manager(dir);
                m.Quiet = true;
                m.Start(false);
                Pump(200);
                Check(W.Tabbable(a, true, null), "a normal app window can be a tab");
                Check(!W.Tabbable(N.FindWindow(null, Host.Title), false, null), "the toolkit's own windows can't");
                {
                    // The Oyster Toolkit settings window is an ordinary app window, so it can be a tab.
                    string otk = Path.Combine(dir, "OysterToolkit.exe");
                    Process op = null;
                    try
                    {
                        File.Copy(Application.ExecutablePath, otk, true);
                        op = Process.Start(otk, "--testwindow \"WT Test Oyster\" 300 300");
                        IntPtr ow = WaitWindow("WT Test Oyster");
                        Check(ow != IntPtr.Zero && W.Tabbable(ow, true, null), "the Oyster Toolkit window can be a tab");
                    }
                    catch (Exception ex) { Check(false, "the Oyster Toolkit window can be a tab: " + ex.Message); }
                    finally { try { if (op != null && !op.HasExited) op.Kill(); } catch { } }
                }
                foreach (bool up in new[] { true, false })
                {
                    IntPtr dib = TestDib(up);
                    try
                    {
                        using (var bm = dib == IntPtr.Zero ? null : AppCatalog.WithAlpha(dib))
                        {
                            Color top = bm == null ? Color.Empty : bm.GetPixel(1, 0), bottom = bm == null ? Color.Empty : bm.GetPixel(1, 3);
                            Program.Log("test: app icon from a " + (up ? "bottom-up" : "top-down") + " bitmap: top " + top + ", bottom " + bottom);
                            Check(bm != null && top.A > 200 && top.R > 200 && bottom.A < 20, "app icons in the new-tab list are the right way up (" + (up ? "bottom-up" : "top-down") + " bitmap)");
                        }
                    }
                    finally { if (dib != IntPtr.Zero) N.DeleteObject(dib); }
                }

                Rectangle frameA = W.Frame(a);
                // Browsers put a relaunch icon on their windows; give Bravo one to check the group's button still follows the tab in front.
                Taskbar.SetRelaunch(b, new[] { "\"" + exe + "\"", "WT Test Bravo", Path.Combine(Environment.SystemDirectory, "shell32.dll") + ",-16" });
                // Each app's own taskbar menu, under IDs standing in for real apps': Alpha has a section of its own and
                // a task, Bravo the same. Together they hold more than a menu's sections can show.
                string jumpA = "Oyster.Test.Alpha", jumpB = "Oyster.Test.Bravo";
                Taskbar.SetId(a, jumpA); Taskbar.SetId(b, jumpB);
                Func<IntPtr, string> ownId = delegate(IntPtr h) { return h == a ? jumpA : h == b ? jumpB : null; };
                {
                    var secA = new AppJumps.Section(); secA.Name = "Reopen";
                    for (int k = 1; k <= 9; k++) secA.Items.Add(new Taskbar.Item { Title = "Alpha page " + k, Args = "--testwindow \"Alpha page " + k + "\" 300 300" });
                    var tasksA = new List<Taskbar.Item> { new Taskbar.Item { Title = "Alpha new window", Args = "--testwindow \"Alpha new\" 300 300" } };
                    Check(Taskbar.SetMenu(jumpA, exe, tasksA, new List<AppJumps.Section> { secA }), "a test app's own taskbar menu is saved");
                    var secB = new AppJumps.Section(); secB.Name = "Recent";
                    for (int k = 1; k <= 6; k++) secB.Items.Add(new Taskbar.Item { Title = "Bravo page " + k, Args = "--testwindow \"Bravo page " + k + "\" 300 300" });
                    var tasksB = new List<Taskbar.Item> { new Taskbar.Item { Title = "Bravo compose", Args = "--testwindow \"Bravo compose\" 300 300" } };
                    Taskbar.SetMenu(jumpB, exe, tasksB, new List<AppJumps.Section> { secB });
                    var ownMenu = AppJumps.Dump(jumpA);
                    foreach (var line in ownMenu) Program.Log("test: Alpha's own menu: " + line);
                    Check(string.Join("\n", ownMenu.ToArray()).Contains("Alpha page 1"), "Windows' own reader reads an app's taskbar menu back");
                    string pa = AppJumps.ProcessAppId(W.Pid(c));
                    Program.Log("test: taskbar ID Windows gives the test program: " + pa);
                    Check(!string.IsNullOrEmpty(pa), "Windows says which taskbar ID a program's windows get");
                }
                var g = m.Join(b, a);
                Pump(400);
                Check(g != null && m.Groups.Count == 1 && g.Tabs.Count == 2, "dropping Bravo on Alpha makes a group of two");
                if (g == null) return Finish(dir, procs, m);
                Check(N.IsWindowVisible(b) && !N.IsWindowVisible(a), "only the new tab (Bravo) is showing");
                {
                    string ida = Taskbar.GetId(a), idb = Taskbar.GetId(b);
                    Program.Log("test: taskbar IDs " + ida + " / " + idb + ", menu " + (g.MenuKey != null));
                    Check(idb != null && idb.StartsWith(Taskbar.Prefix) && ida == idb, "both tabs share one taskbar button");
                    Check(g.MenuKey != null, "the group's taskbar button has its menu");
                    {
                        List<string> menu = null;
                        for (int k = 0; k < 30; k++) { menu = AppJumps.Dump(g.AppId); if (string.Join("\n", menu.ToArray()).Contains("Bravo compose")) break; Pump(200); }
                        foreach (var line in menu) Program.Log("test: group menu: " + line);
                        Program.Log("test: the menu's sections have room for " + Taskbar.LastSlots + " items");
                        string all = string.Join("\n", menu.ToArray());
                        string tasks = ""; foreach (var line in menu) if (line.StartsWith("Tasks:")) tasks = line;
                        Check(all.Contains("Alpha page 1") && all.Contains("Alpha new window"), "the group's taskbar menu has Alpha's own items and tasks");
                        Check(all.Contains("Bravo page 1") && all.Contains("Bravo compose"), "and Bravo's, in a section of its own");
                        Check(tasks.Contains("Ungroup") && !tasks.Contains("page"), "Ungroup and Save group stay under Tasks, after the apps' sections");
                        int shown = 0; foreach (var line in menu) if (!line.StartsWith("Tasks:")) shown += line.Split('|').Length - 1;
                        Check(Taskbar.LastSlots <= 0 || shown <= Taskbar.LastSlots, "the apps' sections hold no more than the menu can show (" + shown + " of " + Taskbar.LastSlots + ")");
                    }
                    {
                        string icd = Path.Combine(dir, "icons");
                        string[] icf = Directory.Exists(icd) ? Directory.GetFiles(icd, "*.ico") : new string[0];
                        bool iconsOk = icf.Length >= 2;
                        foreach (var f in icf) using (var bm = IcoFrame(f, 32))
                        {
                            if (bm == null) { iconsOk = false; continue; }
                            int ink = 0;
                            for (int y = 0; y < bm.Height; y++) for (int x = 0; x < bm.Width; x++) if (bm.GetPixel(x, y).A > 128) ink++;
                            Program.Log("test: menu icon " + Path.GetFileName(f) + ": " + ink + " of " + (bm.Width * bm.Height) + " pixels drawn");
                            if (ink < 12 || ink > bm.Width * bm.Height / 2) iconsOk = false;
                        }
                        Check(iconsOk, "the menu's Ungroup and Save group have icons");
                    }
                    Check(Taskbar.GetRelaunch(b)[2] == null, "a grouped window's own relaunch icon is set aside while it's in the group");
                    try
                    {
                        // The tab-count badge in each size on a light and a dark taskbar, for the build log.
                        int px = 24, cell = px * 3;
                        using (var sheet = new Bitmap(cell * 3, cell * 2))
                        using (var gs = Graphics.FromImage(sheet))
                        {
                            for (int dk = 0; dk < 2; dk++)
                                for (int sz = 0; sz < 3; sz++)
                                {
                                    Taskbar.ForceDark = dk == 1; Taskbar.BadgeSize = sz;
                                    using (var one = Taskbar.Sample(px, 3)) gs.DrawImage(one, sz * cell, dk * cell, cell, cell);
                                }
                            sheet.Save(Path.Combine(dir, "badges.png"), ImageFormat.Png);
                        }
                        // App icons on the badge: two tabs (the other app's icon) and five (a stack of the next two),
                        // with stand-in icons that have see-through margins like real ones.
                        var green = new Bitmap(32, 32); var violet = new Bitmap(32, 32);
                        using (var gi = Graphics.FromImage(green)) { gi.SmoothingMode = SmoothingMode.AntiAlias; gi.Clear(Color.Transparent); using (var br = new SolidBrush(Color.FromArgb(30, 160, 90))) gi.FillEllipse(br, 3, 3, 26, 26); }
                        using (var gi = Graphics.FromImage(violet)) { gi.SmoothingMode = SmoothingMode.AntiAlias; gi.Clear(Color.Transparent); using (var br = new SolidBrush(Color.FromArgb(120, 80, 220))) gi.FillRectangle(br, 4, 4, 24, 24); }
                        try
                        {
                            using (var sheet = new Bitmap(cell * 2, cell * 2))
                            using (var gs = Graphics.FromImage(sheet))
                            {
                                int greenInk = 0;
                                for (int dk = 0; dk < 2; dk++)
                                    for (int k = 0; k < 2; k++)
                                    {
                                        Taskbar.ForceDark = dk == 1; Taskbar.BadgeSize = 1;
                                        using (var one = Taskbar.Sample(px, k == 0 ? 2 : 5, k == 0 ? new[] { green } : new[] { green, violet }))
                                        {
                                            gs.DrawImage(one, k * cell, dk * cell, cell, cell);
                                            if (k == 0 && dk == 1)
                                                for (int y = 0; y < one.Height; y++) for (int x = 0; x < one.Width; x++) { var px2 = one.GetPixel(x, y); if (px2.G > 130 && px2.R < 70 && px2.B < 120) greenInk++; }
                                        }
                                    }
                                sheet.Save(Path.Combine(dir, "badge-icons.png"), ImageFormat.Png);
                                Program.Log("test: icon badge green pixels " + greenInk + " (a 24 px badge square is " + (px * px) + ")");
                                Check(greenInk > px * px / 2, "with two tabs the badge shows the other app's icon, filling its square");
                                Taskbar.BadgeIcons = false;
                                int numberGreen = 0;
                                using (var one = Taskbar.Sample(px, 2, new[] { green }))
                                    for (int y = 0; y < one.Height; y++) for (int x = 0; x < one.Width; x++) { var px2 = one.GetPixel(x, y); if (px2.G > 130 && px2.R < 70 && px2.B < 120) numberGreen++; }
                                Check(numberGreen == 0, "with BadgeIcons=false the badge shows the number");
                            }
                        }
                        finally { Taskbar.BadgeIcons = true; green.Dispose(); violet.Dispose(); }
                    }
                    catch (Exception ex) { Program.Log("test: badge picture: " + ex.Message); }
                    finally { Taskbar.ForceDark = null; Taskbar.BadgeSize = 1; }
                    {
                        var pa = m.ProxyOf(a); var pb = m.ProxyOf(b);
                        var ta = g.Tabs[Math.Max(0, g.IndexOf(a))];
                        Program.Log("test: taskbar previews " + m.PreviewCount(g) + " of " + g.Tabs.Count + ", hidden tab picture " + (ta.Shot != null));
                        Check(m.PreviewCount(g) == 2, "the group's taskbar button has a preview for each tab");
                        Check(ta.Shot != null, "the tab that went behind has a picture for its preview");
                        if (pa != null && pb != null)
                        {
                            pa.Draw(); pb.Draw();
                            var want = W.Frame(g.Current.H);
                            Program.Log("test: stand-ins at " + W.Bounds(pa.Handle) + " and " + W.Bounds(pb.Handle) + ", window " + want);
                            Check(W.Bounds(pa.Handle) == want && W.Bounds(pb.Handle) == want, "every tab's preview has the size and shape of the group's window");
                            Check(N.IsWindowVisible(pa.Handle) && W.Cloaked(pa.Handle) && W.Cloaked(pb.Handle), "the previews' stand-ins are never on the screen themselves");
                            using (var wide = new Bitmap(400, 100))
                            using (var tall = new Bitmap(100, 400))
                            {
                            using (var gw = Graphics.FromImage(wide)) gw.Clear(Color.SteelBlue);
                            using (var gt = Graphics.FromImage(tall)) gt.Clear(Color.SteelBlue);
                            using (var f1 = Shots.Fit(wide, null, 240, 160, true, 1.0))
                            using (var f2 = Shots.Fit(tall, null, 240, 160, true, 1.0))
                                Check(f1.Size == f2.Size && f1.Width == 240 && f1.Height == 160 && f1.GetPixel(2, 80).A == 0 && f1.GetPixel(120, 80).A == 255, "every preview fills the size the taskbar asks for, the window's shape inside it");
                            }
                            using (var white = new Bitmap(200, 120))
                            using (var busy = new Bitmap(200, 120))
                            {
                                using (var gw = Graphics.FromImage(white)) gw.Clear(Color.White);
                                using (var gb = Graphics.FromImage(busy)) { gb.Clear(Color.White); gb.FillRectangle(Brushes.DarkBlue, 20, 20, 80, 30); }
                                Check(Shots.Flat(white) && !Shots.Flat(busy), "a blank white picture is told apart from a real one");
                            }
                            {
                                var frontTab = g.Current;
                                N.SetForegroundWindow(frontTab.H); Pump(400);
                                bool clear = Shots.Uncovered(frontTab.H, W.Frame(frontTab.H));
                                int screenBefore; Shots.TakenCount.TryGetValue("screen", out screenBefore);
                                Point fat;
                                using (var shot = Shots.Take(frontTab.H, 400, out fat))
                                {
                                    int screenAfter; Shots.TakenCount.TryGetValue("screen", out screenAfter);
                                    Program.Log("test: front tab uncovered " + clear + ", picture " + (shot == null ? "none" : shot.Width + "x" + shot.Height) + ", from the screen " + (screenAfter > screenBefore));
                                    if (clear) Check(shot != null && screenAfter > screenBefore && !Shots.Flat(shot), "a tab in front that nothing covers is pictured from the screen, without asking it to draw itself");
                                }
                            }
                        }
                    }
                    Pump(1200);
                    TaskbarShot(dir, "taskbar-1.png");
                    m.Command("group\t" + g.AppId + "\tswitch\t" + a.ToInt64());
                    Pump(300);
                    Check(g.Current != null && g.Current.H == a && N.IsWindowVisible(a) && !N.IsWindowVisible(b), "picking a tab in the taskbar menu switches to it");
                    Pump(1200);
                    TaskbarShot(dir, "taskbar-2.png");
                    {
                        bool all = SweepTaskbar(dir, "taskbar-hover.png", delegate { return PreviewsOpen(g); });
                        Check(all, "pointing at the group's taskbar button shows a preview of every tab");
                    }
                    {
                        // The menu itself, right-clicked on the real taskbar: once with every item (to see what Windows
                        // does with too many), then as Window Tabs fits it.
                        Action<string, bool> menuShot = delegate(string name, bool every)
                        {
                            AppJumps.NoFit = every;
                            g.MenuKey = null; g.MenuPrint = null; g.MenuAt = DateTime.MinValue;
                            Pump(900);
                            bool found = SweepTaskbar(dir, "taskbar-find.png", delegate { return PreviewsOpen(g); }, true);
                            Check(found, "the group's previews open again before its menu (" + name + ")");
                            if (!found) return;
                            Pump(600);
                            N.POINT mq; N.GetCursorPos(out mq);
                            N.mouse_event(0x8, 0, 0, 0, IntPtr.Zero); Pump(60); N.mouse_event(0x10, 0, 0, 0, IntPtr.Zero);
                            Pump(1600);
                            var mbar = Screen.PrimaryScreen.Bounds; var mwork = Screen.PrimaryScreen.WorkingArea;
                            int mtop = Math.Max(mbar.Top, mwork.Bottom - 720);
                            int mleft = Math.Max(mbar.Left, Math.Min(mbar.Right - 560, mq.X - 280));
                            Shot(dir, name, new Rectangle(mleft, mtop, 560, mbar.Bottom - mtop));
                            keybd_event(0x1B, 0, 0, IntPtr.Zero); keybd_event(0x1B, 0, 2, IntPtr.Zero);
                            Pump(500);
                            MoveTo(new Point(mbar.Left + mbar.Width / 2, mbar.Top + mbar.Height / 3));
                            Pump(400);
                        };
                        try { menuShot("jumplist-all.png", true); menuShot("jumplist.png", false); }
                        finally { AppJumps.NoFit = false; }
                        // Windows' own "how many items" setting, raised: does the menu get more room at once?
                        const string adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                        object was = null;
                        try
                        {
                            using (var k = Registry.CurrentUser.CreateSubKey(adv)) { was = k.GetValue("JumpListItems_Maximum"); k.SetValue("JumpListItems_Maximum", 30, RegistryValueKind.DWord); }
                            menuShot("jumplist-more.png", false);
                            Program.Log("test: with JumpListItems_Maximum=30 the sections have room for " + Taskbar.LastSlots);
                        }
                        catch (Exception ex) { Program.Log("test: more room: " + ex.Message); }
                        finally
                        {
                            try { using (var k = Registry.CurrentUser.CreateSubKey(adv)) { if (was == null) k.DeleteValue("JumpListItems_Maximum", false); else k.SetValue("JumpListItems_Maximum", was, RegistryValueKind.DWord); } } catch { }
                            g.MenuKey = null; g.MenuPrint = null; g.MenuAt = DateTime.MinValue;
                            Pump(600);
                        }
                    }
                    {
                        // Three tabs; click a preview to switch, then point again: each tab should be there once.
                        var g3 = m.Join(c, a);
                        Pump(1500);
                        bool open1 = SweepTaskbar(dir, "taskbar-3a.png", delegate { return PreviewsOpen(g); }, true);
                        Pump(800);
                        Program.Log("test: 3 tabs, front " + W.Title(g.Current.H) + ": " + PreviewsOf(g) + " previews named");
                        Check(open1 && m.PreviewCount(g) == 3, "with three tabs, the previews open with one for each");
                        if (open1)
                        {
                            N.POINT q; N.GetCursorPos(out q);
                            MoveTo(new Point(q.X - 180, q.Y - 150)); // the first preview (Alpha), not the tab in front
                            Pump(700);
                            N.mouse_event(0x2, 0, 0, 0, IntPtr.Zero); Pump(60); N.mouse_event(0x4, 0, 0, 0, IntPtr.Zero);
                            Pump(1500);
                            Program.Log("test: clicked a preview, front is now " + W.Title(g.Current.H) + ", foreground " + W.Title(N.GetForegroundWindow()));
                            // back to the same button, and a picture of its previews
                            var bar0 = Screen.PrimaryScreen.Bounds; var work0 = Screen.PrimaryScreen.WorkingArea;
                            MoveTo(new Point(q.X + 40, work0.Bottom + (bar0.Bottom - work0.Bottom) / 2)); Pump(300);
                            MoveTo(new Point(q.X, work0.Bottom + (bar0.Bottom - work0.Bottom) / 2));
                            Pump(1800);
                            Shot(dir, "taskbar-3b.png", new Rectangle(bar0.Left, work0.Bottom - 300, bar0.Width, bar0.Bottom - work0.Bottom + 300));
                            Check(m.PreviewCount(g) == 3, "after a click on a preview, each tab still has one");
                            Check(g.Current != null && g.Current.H == a, "clicking a tab's taskbar preview switches to it");
                            var bar = Screen.PrimaryScreen.Bounds;
                            MoveTo(new Point(bar.Left + bar.Width / 2, bar.Top + bar.Height / 3));
                            Pump(400);
                        }
                        if (m.GroupOf(c) == g) { m.TakeOut(g, c); Pump(400); }
                        m.Command("group\t" + g.AppId + "\tswitch\t" + a.ToInt64());
                        Pump(400);
                    }

                    m.Command("group\t" + g.AppId + "\tswitch\t" + b.ToInt64());
                    Pump(300);
                }
                // The "+" button: the app list, the picker, and an app opened from it joining as a new tab.
                if (g.Strip != null && g.Strip.IsUp)
                {
                    var plus = g.Strip.PlusScreen();
                    Check(plus.Width > 10 && g.Strip.Capsule.Contains(new Point(plus.Left + plus.Width / 2, plus.Top + plus.Height / 2)), "the tab row ends with a + button");
                    AppCatalog.Warm();
                    for (int k = 0; k < 50 && AppCatalog.Apps == null; k++) Pump(100);
                    var apps = AppCatalog.Apps;
                    Program.Log("test: " + (apps == null ? "no" : apps.Count.ToString()) + " apps listed for the + button");
                    Check(apps != null && apps.Count > 3, "the + button lists the PC's apps");
                    m.NewTab(g);
                    Pump(700);
                    Check(m.picker != null && m.picker.Visible, "clicking + opens the app picker");
                    if (m.picker != null && m.picker.Visible)
                    {
                        var pr = m.picker.Bounds;
                        Shot(dir, "picker.png", Rectangle.Inflate(pr, 16, 16));
                        m.picker.Close();
                        Pump(400);
                    }
                    AppCatalog.App np = null;
                    if (apps != null) foreach (var ap in apps) if (ap.Name.Equals("Notepad", StringComparison.OrdinalIgnoreCase)) { np = ap; break; }
                    if (np != null)
                    {
                        int tabsBefore = g.Tabs.Count;
                        m.LaunchInto(g, np);
                        for (int k = 0; k < 100 && g.Tabs.Count == tabsBefore; k++) Pump(100);
                        Program.Log("test: opened " + np.Name + " (" + np.Id + ") from +, tabs " + tabsBefore + " -> " + g.Tabs.Count);
                        Check(g.Tabs.Count == tabsBefore + 1 && g.Current != null && g.Tabs.IndexOf(g.Current) == g.Tabs.Count - 1, "an app opened from + joins the group as the last tab, in front");
                        if (g.Tabs.Count == tabsBefore + 1)
                        {
                            var nh = g.Current.H;
                            Pump(600);
                            Shot(dir, "newtab.png", Rectangle.Inflate(Rectangle.Union(g.Strip.Capsule, W.Frame(nh)), 12, 12));
                            try
                            {
                                // the tab row drawn dark and light over a busy background, to check the titles read well
                                using (var dk = g.Strip.Draw(true, Color.FromArgb(0, 103, 192)))
                                using (var lt = g.Strip.Draw(false, Color.FromArgb(0, 103, 192)))
                                using (var sheet = new Bitmap(Math.Max(dk.Width, lt.Width), dk.Height + lt.Height))
                                {
                                    using (var gs = Graphics.FromImage(sheet))
                                    {
                                        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, sheet.Width, dk.Height), Color.FromArgb(20, 22, 30), Color.FromArgb(150, 40, 60), LinearGradientMode.Horizontal)) gs.FillRectangle(bg, 0, 0, sheet.Width, dk.Height);
                                        using (var bg = new LinearGradientBrush(new Rectangle(0, dk.Height, sheet.Width, lt.Height), Color.FromArgb(240, 240, 245), Color.FromArgb(120, 170, 220), LinearGradientMode.Horizontal)) gs.FillRectangle(bg, 0, dk.Height, sheet.Width, lt.Height);
                                        gs.DrawImage(dk, 0, 0); gs.DrawImage(lt, 0, dk.Height);
                                    }
                                    sheet.Save(Path.Combine(dir, "tabs.png"), ImageFormat.Png);
                                    // a close-up, pixel for pixel, to check edges and text are sharp
                                    int zw = Math.Min(sheet.Width, 260), zh = sheet.Height;
                                    using (var zoom = new Bitmap(zw * 3, zh * 3))
                                    {
                                        using (var gz = Graphics.FromImage(zoom))
                                        {
                                            gz.InterpolationMode = InterpolationMode.NearestNeighbor;
                                            gz.PixelOffsetMode = PixelOffsetMode.Half;
                                            gz.DrawImage(sheet, new Rectangle(0, 0, zw * 3, zh * 3), new Rectangle(0, 0, zw, zh), GraphicsUnit.Pixel);
                                        }
                                        zoom.Save(Path.Combine(dir, "tabs-zoom.png"), ImageFormat.Png);
                                    }
                                }
                                // edges: the row at 100% and 175%, glass and solid, dark and light, and a close-up of
                                // the left end of each, to check the rounded corners and outlines are smooth
                                var rows = new List<Bitmap>();
                                try
                                {
                                    foreach (double esc in new[] { 1.0, 1.75 })
                                        foreach (int gls in new[] { 60, 0 })
                                            foreach (bool edm in new[] { true, false })
                                                rows.Add(g.Strip.DrawSample(esc, gls, edm, Color.FromArgb(0, 120, 212)));
                                    int ew = 0, eh = 0;
                                    foreach (var rb in rows) { ew = Math.Max(ew, rb.Width); eh += rb.Height; }
                                    using (var esh = new Bitmap(ew, eh))
                                    {
                                        using (var egs = Graphics.FromImage(esh))
                                        {
                                            int ey = 0, ek = 0;
                                            foreach (var rb in rows)
                                            {
                                                bool edk = ek % 2 == 0;
                                                using (var bg = new SolidBrush(edk ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243))) egs.FillRectangle(bg, 0, ey, ew, rb.Height);
                                                egs.DrawImage(rb, 0, ey, rb.Width, rb.Height);
                                                ey += rb.Height; ek++;
                                            }
                                        }
                                        esh.Save(Path.Combine(dir, "edges.png"), ImageFormat.Png);
                                        int ezw = Math.Min(ew, 150);
                                        using (var ezoom = new Bitmap(ezw * 4, eh * 4))
                                        {
                                            using (var egz = Graphics.FromImage(ezoom))
                                            {
                                                egz.InterpolationMode = InterpolationMode.NearestNeighbor;
                                                egz.PixelOffsetMode = PixelOffsetMode.Half;
                                                egz.DrawImage(esh, new Rectangle(0, 0, ezw * 4, eh * 4), new Rectangle(0, 0, ezw, eh), GraphicsUnit.Pixel);
                                            }
                                            ezoom.Save(Path.Combine(dir, "edges-zoom.png"), ImageFormat.Png);
                                        }
                                    }
                                }
                                finally { foreach (var rb in rows) rb.Dispose(); }
                                // the full-title tooltip, dark and light, with a title long enough to wrap
                                using (var tt = new TabTip())
                                {
                                    var far = new Rectangle(-30000, -30000, 4000, 4000);
                                    string longTitle = "A very long page title that goes on and on - YouTube and 39 more pages - Work - Microsoft Edge";
                                    tt.ShowTip(longTitle, -28000, -28000, far, true, 1.0);
                                    using (var dk = (Bitmap)tt.Picture.Clone())
                                    {
                                        tt.ShowTip(longTitle, -28000, -28000, far, false, 1.0);
                                        using (var lt = (Bitmap)tt.Picture.Clone())
                                        using (var sheet = new Bitmap(Math.Max(dk.Width, lt.Width), dk.Height + lt.Height))
                                        {
                                            using (var gs = Graphics.FromImage(sheet))
                                            {
                                                gs.Clear(Color.FromArgb(32, 32, 36));
                                                using (var lb = new SolidBrush(Color.FromArgb(238, 238, 242))) gs.FillRectangle(lb, 0, dk.Height, sheet.Width, lt.Height);
                                                gs.DrawImage(dk, 0, 0); gs.DrawImage(lt, 0, dk.Height);
                                            }
                                            sheet.Save(Path.Combine(dir, "tip.png"), ImageFormat.Png);
                                        }
                                    }
                                    tt.HideTip();
                                }
                            }
                            catch (Exception ex) { Program.Log("test: tabs picture: " + ex.Message); }
                            m.CloseTab(g, g.Tabs.Count - 1);
                            for (int k = 0; k < 40 && N.IsWindow(nh); k++) Pump(100);
                            if (N.IsWindow(nh)) { m.TakeOut(g, nh); Pump(300); N.PostMessage(nh, N.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); }
                            Pump(500);
                        }
                        m.Command("group\t" + g.AppId + "\tswitch\t" + b.ToInt64());
                        Pump(400);
                    }
                    else Program.Log("test: no Notepad in the app list, so opening an app from + wasn't tried");
                }
                Check(Near(W.Frame(b), frameA, 4), "Bravo took Alpha's place and size");
                Check(g.Strip != null && g.Strip.IsUp, "the tab row is showing");
                if (g.Strip != null && g.Strip.IsUp)
                    Check(Math.Abs(g.Strip.Capsule.Bottom - W.Frame(b).Top) <= (int)(12 * W.Scale(b)), "the tab row sits right above the window");

                // Two groups merge into one: Charlie + Delta dropped on Alpha + Bravo.
                var pd = Process.Start(exe, "--testwindow \"WT Test Delta\" 600 120");
                IntPtr d = WaitWindow("WT Test Delta");
                if (d != IntPtr.Zero)
                {
                    var g2 = m.Join(d, c);
                    Pump(300);
                    var merged = m.Merge(g2, b);
                    Pump(400);
                    Check(merged == g && m.Groups.Count == 1 && g.Tabs.Count == 4 && VisibleCount(g) == 1 && g.Current != null && g.Current.H == d,
                        "dropping a group on another merges all four tabs, with the dragged one in front");
                    Check(Near(W.Frame(d), frameA, 4) && g.Strip != null && g.Strip.IsUp, "the dragged tab takes the group's place, under one tab row");
                    // Two picked tabs pulled out together become their own group.
                    var fr = W.Frame(d);
                    m.BeginDetachMany(g, new List<IntPtr> { c, d }, d, new Point(fr.Left + 200, fr.Top + 200));
                    Pump(500);
                    var ng = m.GroupOf(d);
                    Check(g.Tabs.Count == 2 && m.Groups.Count == 2 && ng != null && ng != g && ng.Tabs.Count == 2 && m.GroupOf(c) == ng,
                        "two picked tabs pulled out together make a new group of two");
                    Check(ng != null && N.IsWindowVisible(d) && !N.IsWindowVisible(c) && VisibleCount(g) == 1, "the grabbed tab shows, the other waits behind it");
                    if (ng != null) m.Ungroup(ng);
                    Pump(300);
                    Check(g.Tabs.Count == 2 && m.Groups.Count == 1, "the group they came from keeps the rest");
                }
                else Check(false, "a fourth test window opened");
                try { pd.Kill(); pd.WaitForExit(3000); } catch { }
                Pump(300);

                m.Join(c, a);
                Pump(400);
                Check(g.Tabs.Count == 3 && VisibleCount(g) == 1 && N.IsWindowVisible(c), "a third window joins as the tab in front");

                m.Activate(g, g.IndexOf(a), false);
                Pump(300);
                Check(N.IsWindowVisible(a) && VisibleCount(g) == 1, "clicking a tab switches to it");

                m.Cycle(g, 1, false);
                Pump(300);
                Check(VisibleCount(g) == 1 && g.Current != null && g.Current.H != a, "next tab works");

                // Move the group and check the next tab follows.
                var cur = g.Current.H;
                var before = W.Bounds(cur);
                N.SetWindowPos(cur, IntPtr.Zero, before.Left + 60, before.Top + 40, before.Width + 30, before.Height, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                Pump(300);
                var moved = W.Frame(cur);
                m.Cycle(g, 1, false);
                Pump(300);
                Check(Near(W.Frame(g.Current.H), moved, 4), "after moving and resizing, the next tab opens in the same place");
                if (g.Strip != null) Check(g.Strip.IsUp && Math.Abs(g.Strip.Capsule.Bottom - moved.Top) <= (int)(12 * W.Scale(cur)), "the tab row followed the window");

                // Past the left edge of the screen: the row stays lined up with the window and the cut-off tabs tuck
                // under a "+N" pill at the edge; back on screen, they all show again.
                if (g.Strip != null && g.Tabs.Count >= 2)
                {
                    var cw = g.Current.H;
                    var b0 = W.Bounds(cw);
                    var f0 = W.Frame(cw);
                    var work = W.Monitor(cw).rcWork.ToRect();
                    int push = Math.Max(f0.Width / 2, (int)(160 * W.Scale(cw)));
                    N.SetWindowPos(cw, IntPtr.Zero, b0.Left - (f0.Left - work.Left) - push, b0.Top, 0, 0, N.SWP_NOSIZE | N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                    Pump(400);
                    m.Refresh(g);
                    Pump(100);
                    var f1 = W.Frame(cw);
                    Program.Log("test: overflow frame " + f1 + ", row " + g.Strip.Capsule + ", tucked " + g.Strip.Tucked + ", work " + work);
                    Check(g.Strip.Tucked > 0, "tabs past the screen's edge tuck into a pill");
                    Check(g.Strip.Capsule.Left >= work.Left, "the pill stays on screen");
                    N.SetWindowPos(cw, IntPtr.Zero, b0.Left, b0.Top, 0, 0, N.SWP_NOSIZE | N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                    Pump(400);
                    m.Refresh(g);
                    Pump(100);
                    Check(g.Strip.Tucked == 0, "back on screen, every tab shows again");
                }

                // Compact tabs: the row tucks into a small bar on the window's top edge until pointed at.
                m.S.Compact = true;
                g.RevealUntil = DateTime.MinValue;
                MoveTo(new Point(5, Screen.PrimaryScreen.Bounds.Height - 5));
                m.Refresh(g);
                Pump(500);
                Check(g.Strip != null && g.Strip.IsUp && g.Strip.Collapsed && g.Strip.Inside, "compact tabs tuck into a bar on the window's top edge");
                m.S.Compact = false;
                m.Refresh(g);
                Pump(300);
                Check(g.Strip != null && g.Strip.IsUp && !g.Strip.Collapsed, "with compact off, the row shows above the window again");
                int fullW = g.Strip != null ? g.Strip.Capsule.Width : 0;
                m.S.IconTabs = true;
                m.Refresh(g);
                Pump(300);
                Check(g.Strip != null && g.Strip.Capsule.Width < fullW / 2 && g.Strip.Capsule.Width <= (g.Tabs.Count + 1) * (int)(50 * W.Scale(g.Current.H)), "icons-only tabs are small squares");
                m.S.IconTabs = false;
                m.Refresh(g);
                Pump(200);

                // Maximized groups stay maximized.
                N.ShowWindow(g.Current.H, N.SW_SHOWMAXIMIZED);
                Pump(300);
                m.Cycle(g, 1, false);
                Pump(300);
                Check(N.IsZoomed(g.Current.H) && VisibleCount(g) == 1, "a maximized group stays maximized when switching");
                N.ShowWindow(g.Current.H, N.SW_RESTORE);
                Pump(300);

                // Tab order.
                var first = g.Tabs[0];
                m.MoveTab(g, 0, 2);
                Check(g.Tabs[2] == first && g.Current != null, "tabs can be reordered");

                // Close a hidden tab's app: its tab goes away.
                var hiddenTab = g.Tabs[(g.Active + 1) % g.Tabs.Count];
                Process victim = null;
                foreach (var p in procs) if (p.Id == hiddenTab.Pid) victim = p;
                if (victim != null) { victim.Kill(); victim.WaitForExit(5000); }
                Pump(600);
                Check(g.Tabs.Count == 2 && VisibleCount(g) == 1, "when an app in a tab closes, its tab goes away");

                // The window in front hides itself (like closing to the tray): the other tab comes forward.
                // It was moved first, and was the window you were using: the other one takes its exact spot and comes to the front.
                var front = g.Current.H;
                var fbx = W.Bounds(front);
                N.SetWindowPos(front, IntPtr.Zero, fbx.Left + 50, fbx.Top + 30, 0, 0, N.SWP_NOSIZE | N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                Pump(300);
                W.Focus(front);
                Pump(300);
                var spot = W.Frame(front);
                N.ShowWindow(front, N.SW_HIDE);
                Pump(1200);
                Check(m.Groups.Count == 0 && !N.IsWindowVisible(front), "when the tab in front closes to the tray, the group ends and the last window shows");
                int shownNow = 0; IntPtr left = IntPtr.Zero;
                foreach (var h in new[] { a, b, c }) if (N.IsWindow(h) && N.IsWindowVisible(h)) { shownNow++; left = h; }
                Check(shownNow == 1, "the remaining window is showing");
                if (left != IntPtr.Zero)
                {
                    Program.Log("test: after closing one of two: left " + W.Frame(left) + " (was " + spot + "), minimized " + N.IsIconic(left) + ", foreground " + W.Title(N.GetForegroundWindow()));
                    Check(!N.IsIconic(left) && Near(W.Frame(left), spot, 4), "closing one of two tabs leaves the other exactly where the group was, not minimized");
                    Check(N.GetForegroundWindow() == left, "and it's the window in front");
                }
                Check(Taskbar.Ours(Taskbar.GetId(front)), "a window that closed to the tray keeps its taskbar ID while hidden (no stray button)");
                N.ShowWindow(front, N.SW_SHOWNA);
                Pump(400);
                Check(Taskbar.GetId(front) == ownId(front), "when it shows again it gets its own taskbar button back");

                // Survive a restart (an update): save, show everything, then a new copy regroups.
                var live = new List<IntPtr>();
                foreach (var h in new[] { a, b, c }) if (N.IsWindow(h) && N.IsWindowVisible(h)) live.Add(h);
                Check(live.Count == 2, "two test windows left");
                if (live.Count < 2) return Finish(dir, procs, m);
                g = m.Join(live[1], live[0]);
                Pump(400);
                m.Stop();
                Pump(300);
                Check(N.IsWindowVisible(live[0]) && N.IsWindowVisible(live[1]) && m.Groups.Count == 0, "stopping shows every tab again");
                m.Dispose();
                m = new Manager(dir);
                m.Quiet = true;
                m.Start(true);
                Pump(500);
                Check(m.Groups.Count == 1 && m.Groups[0].Tabs.Count == 2 && VisibleCount(m.Groups[0]) == 1, "after a restart the group comes back");

                // Render the tab row in both themes (for the screenshots).
                if (m.Groups.Count == 1 && m.Groups[0].Strip != null)
                {
                    var strip = m.Groups[0].Strip;
                    try
                    {
                        using (var bmp = strip.Draw(true, Look.Accent(m.S, "#6366F1"))) bmp.Save(Path.Combine(dir, "tabs-dark.png"), ImageFormat.Png);
                        using (var bmp = strip.Draw(false, Look.Accent(m.S, "#3B82F6"))) bmp.Save(Path.Combine(dir, "tabs-light.png"), ImageFormat.Png);
                        Check(true, "the tab row draws in light and dark");
                    }
                    catch (Exception ex) { Check(false, "drawing the tab row: " + ex.Message); }
                }

                // The one-time "Hold Shift" card, dark above light, with readable text and buttons in both.
                try
                {
                    var stFar = new Rectangle(-30000, -30000, 4000, 4000);
                    using (var stDk = new ShiftTip(m.S, "OysterToolkit.exe"))
                    using (var stLt = new ShiftTip(m.S, "OysterToolkit.exe"))
                    {
                        stDk.Layout(true, 1.0, stFar); stLt.Layout(false, 1.0, stFar);
                        using (var stSheet = new Bitmap(Math.Max(stDk.Picture.Width, stLt.Picture.Width), stDk.Picture.Height + stLt.Picture.Height))
                        {
                            using (var stG = Graphics.FromImage(stSheet))
                            {
                                stG.Clear(Color.FromArgb(32, 32, 36));
                                using (var stLb = new SolidBrush(Color.FromArgb(238, 238, 242))) stG.FillRectangle(stLb, 0, stDk.Picture.Height, stSheet.Width, stLt.Picture.Height);
                                stG.DrawImage(stDk.Picture, 0, 0); stG.DrawImage(stLt.Picture, 0, stDk.Picture.Height);
                            }
                            stSheet.Save(Path.Combine(dir, "shift-tip.png"), ImageFormat.Png);
                        }
                    }
                    bool stOk = true;
                    foreach (bool stDark in new[] { true, false })
                    {
                        Color stBack = ShiftTip.CardBack(stDark), stFill, stFore;
                        if (ShiftTip.Contrast(ShiftTip.TitleText(stDark), stBack) < 7 || ShiftTip.Contrast(ShiftTip.BodyText(stDark), stBack) < 4.5) stOk = false;
                        foreach (var stSw in Look.Swatches)
                        {
                            Color stAc; Look.TryParse(stSw[1], out stAc);
                            ShiftTip.AccentButton(stAc, stDark, out stFill, out stFore);
                            if (ShiftTip.Contrast(stFill, stFore) < 4.5) { stOk = false; Program.Log("test: Got it on " + stSw[0] + (stDark ? " (dark)" : " (light)") + " is hard to read"); }
                        }
                    }
                    Check(stOk, "the hold-Shift card's text is easy to read in light and dark, on every accent");
                    Check(new Settings().HoldShift, "grouping needs Shift by default");
                }
                catch (Exception ex) { Check(false, "drawing the hold-Shift card: " + ex.Message); }

                // Saved groups.
                if (m.Groups.Count == 1)
                {
                    var sg = m.SaveGroup(m.Groups[0], "Test [group]", true);
                    var reread = Saved.Load(m.GroupsPath);
                    Check(sg != null && reread.Count == 1 && reread[0].Name == "Test group" && reread[0].Tabs.Count == 2 && reread[0].Keep, "saving a group writes groups.ini");
                    m.Ungroup(m.Groups[0]);
                    Pump(300);
                    Check(m.Groups.Count == 0 && N.IsWindowVisible(live[0]) && N.IsWindowVisible(live[1]), "ungrouping shows both windows");
                    Check(Taskbar.GetId(live[0]) == ownId(live[0]) && Taskbar.GetId(live[1]) == ownId(live[1]), "ungrouped windows get their own taskbar buttons back");
                    m.Command("open\tTest group");
                    Pump(500);
                    Check(m.Groups.Count == 1 && m.Groups[0].Tabs.Count == 2 && m.Groups[0].Saved == "Test group", "opening a saved group regroups its windows");
                    // The group's taskbar menu: each item starts a second copy, which passes it on with Program.Send.
                    if (m.Groups.Count == 1)
                    {
                        var tg = m.Groups[0];
                        string tid = tg.AppId;
                        Program.Log("test: taskbar menu commands on " + (tid ?? "(no taskbar ID)"));
                        if (tid != null)
                        {
                            var other = tg.Tabs[tg.Active == 0 ? 1 : 0];
                            bool sent = Program.Send("group\t" + tid + "\tswitch\t" + other.H.ToInt64().ToString(CultureInfo.InvariantCulture), 8000);
                            Pump(500);
                            Check(sent && m.Groups.Count == 1 && tg.Current == other, "picking a tab in the taskbar menu switches to it");
                            // Media Tab Jump asks the same way about a tab hidden behind another, then brings it forward.
                            var behind = tg.Tabs[tg.Active == 0 ? 1 : 0];
                            int isTab = Program.Ask("istab\t" + behind.H.ToInt64().ToString(CultureInfo.InvariantCulture), 8000);
                            int notTab = Program.Ask("istab\t" + N.FindWindow(null, Host.Title).ToInt64().ToString(CultureInfo.InvariantCulture), 8000);
                            int shown = Program.Ask("show\t" + behind.H.ToInt64().ToString(CultureInfo.InvariantCulture), 8000);
                            Pump(500);
                            Program.Log("test: Media Tab Jump asks: istab " + isTab + ", not a tab " + notTab + ", show " + shown + ", visible " + N.IsWindowVisible(behind.H));
                            Check(isTab == 2 && notTab == 1 && shown == 2 && tg.Current == behind && N.IsWindowVisible(behind.H), "Media Tab Jump can bring a tab hidden behind another to the front");
                            sent = Program.Send("group\t" + tid + "\tungroup", 8000);
                            Pump(500);
                            Check(sent && m.Groups.Count == 0 && N.IsWindowVisible(live[0]) && N.IsWindowVisible(live[1]), "Ungroup in the taskbar menu ungroups");
                            m.Command("open\tTest group");
                            Pump(500);
                        }
                        else Check(false, "a group has a taskbar ID for its menu");
                    }
                    m.Command("ungroupall");
                    Pump(300);
                    Check(m.Groups.Count == 0, "ungroup all");
                }

                // Drop targets: the top of a window takes a drop, the middle doesn't.
                N.SetWindowPos(live[0], N.HWND_TOP, 300, 300, 640, 420, N.SWP_NOACTIVATE);
                Pump(300);
                var fa = W.Frame(live[0]);
                Rectangle band;
                IntPtr hit = m.FindTarget(new Point(fa.Left + 200, fa.Top + 12), live[1], out band);
                Check(hit == live[0], "pointing at a title bar finds a drop target");
                hit = m.FindTarget(new Point(fa.Left + 200, fa.Top + 200), live[1], out band);
                Check(hit == IntPtr.Zero, "pointing at the middle of a window doesn't");

                // Hotkeys parse.
                int mods, vk;
                Check(Settings.ParseHotkey("Ctrl+Alt+PageDown", out mods, out vk) && mods == 3 && vk == (int)Keys.PageDown, "shortcuts are read");

                // Real mouse drags (the way people use it), if this desktop takes simulated input.
                // (CI screens can be as small as 1024 x 768, so both windows fit on it.)
                N.SetWindowPos(live[1], N.HWND_TOP, 540, 380, 440, 320, N.SWP_NOACTIVATE);
                N.SetWindowPos(live[0], IntPtr.Zero, 40, 80, 440, 320, N.SWP_NOACTIVATE | N.SWP_NOZORDER);
                Pump(300);
                var fb = W.Frame(live[1]);
                fa = W.Frame(live[0]);
                Program.Log("test: screen " + Screen.PrimaryScreen.Bounds + ", dragging from " + new Point(fb.Left + 120, fb.Top + 14) + ", window under it " + W.Title(N.GetAncestor(WindowAt(new Point(fb.Left + 120, fb.Top + 14)), N.GA_ROOT)) + ", foreground " + W.Title(N.GetForegroundWindow()));
                int hintsBefore = m.HintsShown;
                Drag(new Point(fb.Left + 120, fb.Top + 14), new Point(fa.Left + 220, fa.Top + 14), 700, null);
                Pump(800);
                Check(m.HintsShown > hintsBefore, "dragging a window by its title bar over another lights it up");
                Check(m.Groups.Count == 1 && m.Groups[0].Tabs.Count == 2, "letting go there makes them tabs");
                // Drag the group over another window: its tabs must stay on top the whole way.
                if (m.Groups.Count == 1 && m.Groups[0].Current != null)
                {
                    var pe = Process.Start(exe, "--testwindow \"WT Test Echo\" 520 120");
                    IntPtr echo = WaitWindow("WT Test Echo");
                    var mg = m.Groups[0];
                    if (echo != IntPtr.Zero)
                    {
                        N.SetWindowPos(echo, N.HWND_TOP, 560, 100, 420, 320, N.SWP_NOACTIVATE);
                        Pump(400);
                        var gf = W.Frame(mg.Current.H);
                        int bad = 0, seen = 0;
                        Drag(new Point(gf.Left + 300, gf.Top + 14), new Point(gf.Left + 520, gf.Top + 40), 300, delegate
                        {
                            if (mg.Strip == null || mg.Current == null) return;
                            seen++;
                            if (!mg.Strip.IsUp || !N.IsWindowVisible(mg.Strip.Handle) || !IsAboveFor(mg.Strip.Handle, mg.Current.H) || !IsAboveFor(mg.Strip.Handle, echo)) bad++;
                        });
                        Pump(500);
                        Program.Log("test: dragging the group over another window: " + bad + " of " + seen + " steps had the tabs hidden or behind");
                        Check(seen > 0 && bad <= 2, "while a group is dragged over another window its tabs stay on top");
                        Check(mg.Strip != null && mg.Strip.IsUp && IsAboveFor(mg.Strip.Handle, mg.Current.H) && IsAboveFor(mg.Strip.Handle, echo), "after the drag the tabs are still on top");
                        // A group takes new windows on its tab row only, not on its title bar.
                        N.SetWindowPos(mg.Current.H, IntPtr.Zero, fa.Left, fa.Top, fa.Width, fa.Height, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                        N.SetWindowPos(echo, N.HWND_TOP, 540, 380, 440, 320, N.SWP_NOACTIVATE);
                        Pump(400);
                        gf = W.Frame(mg.Current.H);
                        var ef = W.Frame(echo);
                        Rectangle eband;
                        Check(m.FindTarget(new Point(gf.Left + 200, gf.Top + 12), echo, out eband) == IntPtr.Zero, "a group's title bar is not a drop target");
                        if (mg.Strip != null && mg.Strip.IsUp)
                        {
                            var rc = mg.Strip.Capsule;
                            Check(m.FindTarget(new Point(rc.Left + rc.Width / 2, rc.Top + rc.Height / 2), echo, out eband) == mg.Current.H, "a group's tab row is");
                        }
                        int hb = m.HintsShown;
                        Drag(new Point(ef.Left + 120, ef.Top + 14), new Point(gf.Left + 220, gf.Top + 14), 700, null);
                        Pump(600);
                        Check(m.HintsShown == hb && m.GroupOf(echo) == null && mg.Tabs.Count == 2, "dropping a window on a group's title bar doesn't add it");
                        ef = W.Frame(echo);
                        if (mg.Strip != null && mg.Strip.IsUp)
                        {
                            var rc = mg.Strip.Capsule;
                            int olap = 0, over = 0;
                            // Windows only moves the window itself during a drag with "show window contents while dragging" on.
                            int full = 1;
                            try { SystemParametersInfo(0x26 /* SPI_GETDRAGFULLWINDOWS */, 0, ref full, 0); } catch { }
                            int none = 0;
                            if (full == 0) try { SystemParametersInfo(0x25 /* SPI_SETDRAGFULLWINDOWS */, 1, ref none, 0); } catch { }
                            Drag(new Point(ef.Left + 120, ef.Top + 14), new Point(rc.Left + rc.Width / 2, rc.Top + rc.Height / 2), 700, delegate
                            {
                                if (mg.Strip == null || !mg.Strip.IsUp || m.GroupOf(echo) != null) return;
                                if (!W.Frame(echo).IntersectsWith(mg.Strip.Capsule)) return;
                                olap++;
                                if (IsAboveFor(mg.Strip.Handle, echo)) over++;
                            });
                            if (full == 0) try { SystemParametersInfo(0x25, 0, ref none, 0); } catch { }
                            Program.Log("test: dragging a window across the tab row: " + over + " of " + olap + " steps had the tabs on top of it");
                            Check(olap > 0 && over <= 1, "a window dragged across the tab row covers it, tabs don't float over it");
                            Pump(800);
                            Check(m.GroupOf(echo) == mg && mg.Tabs.Count == 3 && mg.Current != null && mg.Current.H == echo, "dropping it on the tab row adds it");
                        }
                        else Check(false, "the tab row shows before dropping on it");
                    }
                    else Check(false, "a fifth test window opened");
                    try { pe.Kill(); pe.WaitForExit(3000); } catch { }
                    Pump(800);
                    // put the group back where the next checks expect it
                    if (mg.Current != null) N.SetWindowPos(mg.Current.H, IntPtr.Zero, fa.Left, fa.Top, fa.Width, fa.Height, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                    Pump(300);
                }
                if (m.Groups.Count == 1 && m.Groups[0].Strip != null && m.Groups[0].Strip.IsUp)
                {
                    var cap = m.Groups[0].Strip.Capsule;
                    var tabPoint = new Point(cap.Left + cap.Width / 4, cap.Top + cap.Height / 2);
                    Program.Log("test: pulling the tab at " + tabPoint + ", row " + cap + ", window under it " + W.Title(N.GetAncestor(WindowAt(tabPoint), N.GA_ROOT)));
                    var firstTab = m.Groups[0].Tabs[0];
                    Drag(tabPoint, new Point(tabPoint.X + cap.Width / 2, tabPoint.Y), 300, null);
                    Pump(600);
                    Check(m.Groups.Count == 1 && m.Groups[0].Tabs.Count == 2 && m.Groups[0].Tabs[1] == firstTab, "dragging a tab sideways moves it, like browser tabs");
                    IntPtr pulled = m.Groups[0].Tabs[0].H, stays = m.Groups[0].Tabs[1].H;
                    Drag(tabPoint, new Point(tabPoint.X + 80, tabPoint.Y + 260), 0, null);
                    Pump(600);
                    Check(m.Groups.Count == 0 && N.IsWindowVisible(live[0]) && N.IsWindowVisible(live[1]), "pulling a tab down off the row takes it out");
                    {
                        int ip = -1, isv = -1, k = 0;
                        foreach (var zw in W.TopLevel()) { if (zw == pulled) ip = k; if (zw == stays) isv = k; k++; }
                        Program.Log("test: pulled-out window at " + ip + " in the stack, the group's at " + isv + ", foreground " + W.Title(N.GetForegroundWindow()));
                        Check(ip >= 0 && isv >= 0 && ip < isv, "a tab pulled out lands on top of the window it came from");
                        Check(N.GetForegroundWindow() == pulled, "and it's the window in front");
                        Check((W.ExStyle(pulled) & N.WS_EX_TOPMOST) == 0, "and it isn't left always on top");
                    }
                }
                else Check(false, "the tab row shows after a mouse drop");
                m.Command("ungroupall");
                Pump(300);

                // Changing your mind: over a title bar, then away. The highlight goes as soon as you leave, and letting go does nothing.
                fb = W.Frame(live[1]);
                fa = W.Frame(live[0]);
                hintsBefore = m.HintsShown;
                bool upAway = true;
                var off = new Point(fa.Left + 220, fa.Bottom + 40);
                Drag(new Point(fb.Left + 120, fb.Top + 14), new[] { new Point(fa.Left + 220, fa.Top + 14), off }, 500,
                    delegate { N.POINT q; N.GetCursorPos(out q); if (Math.Abs(q.X - off.X) <= 2 && Math.Abs(q.Y - off.Y) <= 2) upAway = m.HintUp; });
                Pump(600);
                Program.Log("test: changing your mind: dragged " + W.Title(live[1]) + " " + fb + " over " + W.Title(live[0]) + " " + fa + ", highlights " + hintsBefore + " -> " + m.HintsShown + ", up when away " + upAway + ", top window at the drop point " + W.Title(N.GetAncestor(WindowAt(new Point(fa.Left + 220, fa.Top + 14)), N.GA_ROOT)));
                Check(m.HintsShown > hintsBefore && !upAway, "the highlight goes away as soon as the window leaves the title bar");
                Check(m.Groups.Count == 0, "letting go away from a title bar doesn't make tabs");

                // A maximized window dragged away by its title bar: Windows puts it back to its own size as it leaves
                // the top of the screen. That is still a move, so dropping it on a title bar makes tabs.
                N.ShowWindow(live[1], N.SW_SHOWMAXIMIZED);
                W.Focus(live[1]);
                Pump(500);
                if (N.IsZoomed(live[1]))
                {
                    var mb = W.Frame(live[1]);
                    fa = W.Frame(live[0]);
                    hintsBefore = m.HintsShown;
                    // With "show window contents while dragging" on (most PCs), the window shrinks back as the drag starts.
                    bool fullDrag = FullDrag(true);
                    try { Drag(new Point(mb.Left + mb.Width / 2, mb.Top + 14), new Point(fa.Left + 220, fa.Top + 14), 700, null); }
                    finally { if (!fullDrag) FullDrag(false); }
                    Pump(800);
                    Program.Log("test: dragging a maximized window: zoomed after " + N.IsZoomed(live[1]) + ", highlights " + hintsBefore + " -> " + m.HintsShown + ", groups " + m.Groups.Count);
                    if (N.IsZoomed(live[1]) && m.Groups.Count == 0) Program.Log("test: this desktop doesn't drag maximized windows away (Snap off?), skipped");
                    else
                    {
                        Check(m.HintsShown > hintsBefore, "dragging a maximized window by its title bar over another lights it up");
                        Check(m.Groups.Count == 1 && m.GroupOf(live[1]) != null && m.GroupOf(live[1]) == m.GroupOf(live[0]), "letting go there makes them tabs");
                    }
                    m.Command("ungroupall");
                    Pump(300);
                }
                else Program.Log("test: couldn't maximize the test window, skipped the maximized drag");
                if (N.IsZoomed(live[1])) N.ShowWindow(live[1], N.SW_RESTORE);
                N.SetWindowPos(live[1], IntPtr.Zero, 540, 380, 440, 320, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                Pump(300);

                // Rescue: hide one listed window and check --rescue shows it.
                g = m.Join(live[1], live[0]);
                Pump(300);
                // (Snap runs last: a window Windows has snapped stays marked as snapped afterwards.)
                // Windows' Snap: snap the group to the left half. Where this desktop snaps (not every CI machine does),
                // the tabs turn into the hover bar and switching keeps the snapped spot.
                W.Focus(g.Current.H);
                Pump(300);
                WinKey(0x25); // Left
                Pump(900);
                if (W.Arranged(g.Current.H))
                {
                    var snappedFrame = W.Frame(g.Current.H);
                    g.RevealUntil = DateTime.MinValue;
                    MoveTo(new Point(5, Screen.PrimaryScreen.Bounds.Height - 5));
                    m.Refresh(g);
                    Pump(400);
                    Check(g.Strip != null && g.Strip.IsUp && g.Strip.Collapsed, "a snapped group shows the hover bar on its top edge");
                    m.Cycle(g, 1, true);
                    Pump(500);
                    Check(Near(W.Frame(g.Current.H), snappedFrame, 3) && VisibleCount(g) == 1, "switching tabs keeps the snapped size and spot");
                    // Even with "tabs on full-size windows: Always", the tab now in the snapped spot keeps the bar.
                    m.S.TopTabs = "Always";
                    g.RevealUntil = DateTime.MinValue;
                    MoveTo(new Point(5, Screen.PrimaryScreen.Bounds.Height - 5));
                    m.Refresh(g);
                    Pump(400);
                    Check(g.Strip != null && g.Strip.IsUp && g.Strip.Collapsed && N.IsWindowVisible(g.Strip.Handle) && IsAboveFor(g.Strip.Handle, g.Current.H),
                        "the bar stays on a snapped group after switching tabs, and is visible on top of it");
                    m.S.TopTabs = "Hover";
                    // Click inside the snapped window, then on the desktop: the bar stays on the window's top edge.
                    var sf = W.Frame(g.Current.H);
                    MoveTo(new Point(sf.Left + sf.Width / 2, sf.Top + sf.Height / 2));
                    Pump(100);
                    N.mouse_event(0x2, 0, 0, 0, IntPtr.Zero); N.mouse_event(0x4, 0, 0, 0, IntPtr.Zero);
                    Pump(2200); // past the reveal after switching
                    Program.Log("test: after click: strip up " + (g.Strip != null && g.Strip.IsUp) + ", collapsed " + (g.Strip != null && g.Strip.Collapsed)
                        + ", visible " + (g.Strip != null && N.IsWindowVisible(g.Strip.Handle)) + ", above " + (g.Strip != null && IsAboveFor(g.Strip.Handle, g.Current.H))
                        + ", arranged " + W.Arranged(g.Current.H) + ", zoomed " + N.IsZoomed(g.Current.H) + ", frame " + W.Frame(g.Current.H)
                        + ", row " + (g.Strip != null ? g.Strip.Capsule.ToString() : "-") + ", foreground " + W.Title(N.GetForegroundWindow()) + ", current " + W.Title(g.Current.H));
                    Check(g.Strip != null && g.Strip.IsUp && g.Strip.Collapsed && N.IsWindowVisible(g.Strip.Handle) && IsAboveFor(g.Strip.Handle, g.Current.H),
                        "after clicking in a snapped window its bar is still showing on top of it");
                    // Dragging another window over the bar opens it, and letting go there adds the window in the snapped spot.
                    var pf = Process.Start(exe, "--testwindow \"WT Test Foxtrot\" 600 300");
                    procs.Add(pf);
                    IntPtr fox = WaitWindow("WT Test Foxtrot");
                    if (fox != IntPtr.Zero)
                    {
                        var wa = Screen.PrimaryScreen.WorkingArea;
                        N.SetWindowPos(fox, N.HWND_TOP, Math.Max(sf.Right + 20, wa.Right - 400), wa.Bottom - 340, 360, 300, N.SWP_NOACTIVATE);
                        Pump(400);
                        var xf = W.Frame(fox);
                        var xb = W.Bounds(fox);
                        int sizeBefore = g.Tabs.Count;
                        bool opened = false;
                        var pill = new Point(sf.Left + sf.Width / 2, sf.Top + (int)(14 * W.Scale(g.Current.H)));
                        // With "Hold Shift" on, dragging over the bar without Shift leaves it tucked away and drops nothing.
                        {
                            bool hs = m.S.HoldShift;
                            m.S.HoldShift = true;
                            bool openedNoShift = false, shiftSeen = false;
                            int shiftBefore = N.GetAsyncKeyState(N.VK_SHIFT);
                            // An earlier step on this desktop may have left Shift down: let go of it first.
                            foreach (byte k in new byte[] { 0x10, 0xA0, 0xA1 }) keybd_event(k, 0, 2, IntPtr.Zero);
                            Pump(100);
                            Program.Log("test: Shift state before the Hold Shift drag " + shiftBefore.ToString("X") + ", after letting go " + N.GetAsyncKeyState(N.VK_SHIFT).ToString("X"));
                            bool fdOn = FullDrag(true);
                            try
                            {
                                Drag(new Point(xf.Left + 120, xf.Top + 14), pill, 700, delegate
                                {
                                    if (g.Strip != null && g.Strip.IsUp && !g.Strip.Collapsed) openedNoShift = true;
                                    if ((N.GetAsyncKeyState(N.VK_SHIFT) & 0x8000) != 0) shiftSeen = true;
                                });
                            }
                            finally { if (!fdOn) FullDrag(false); }
                            Pump(900); // the drag's end arrives a moment after the button comes up
                            m.S.HoldShift = hs;
                            Program.Log("test: Hold Shift drag without Shift: bar opened " + openedNoShift + ", grouped " + (m.GroupOf(fox) != null) + ", Shift seen down " + shiftSeen);
                            Check(!openedNoShift, "with Hold Shift on, dragging a window over compact tabs without Shift keeps them tucked away");
                            Check(m.GroupOf(fox) == null && g.Tabs.Count == sizeBefore, "with Hold Shift on, letting go there without Shift doesn't group");
                            N.SetWindowPos(fox, N.HWND_TOP, xb.Left, xb.Top, xb.Width, xb.Height, N.SWP_NOACTIVATE);
                            Pump(400);
                            xf = W.Frame(fox);
                            g.RevealUntil = DateTime.MinValue;
                        }
                        Drag(new Point(xf.Left + 120, xf.Top + 14), pill, 700, delegate
                        {
                            N.POINT q; N.GetCursorPos(out q);
                            if (Math.Abs(q.X - pill.X) <= 2 && Math.Abs(q.Y - pill.Y) <= 2 && g.Strip != null && g.Strip.IsUp && !g.Strip.Collapsed && m.HintUp) opened = true;
                        });
                        Pump(900);
                        Program.Log("test: snapped drop: group " + (m.GroupOf(fox) == g) + ", tabs " + g.Tabs.Count + ", frame " + W.Frame(fox) + ", snapped spot " + snappedFrame);
                        Check(opened, "dragging a window over a snapped group's bar opens it and lights it up");
                        Check(m.GroupOf(fox) == g && g.Tabs.Count == sizeBefore + 1 && g.Current != null && g.Current.H == fox, "letting go on the bar adds the window to the snapped group");
                        Check(Near(W.Frame(fox), snappedFrame, 3), "the new tab takes the snapped spot");
                        try { pf.Kill(); pf.WaitForExit(3000); } catch { }
                        Pump(800);
                    }
                    else Check(false, "a sixth test window opened");
                }
                else Program.Log("test: this desktop didn't snap, snap checks skipped");

                m.SaveState(false);
                m.Dispose(); // like being stopped by force: the hidden tab stays hidden
                m = null;
                IntPtr stillHidden = N.IsWindowVisible(live[0]) ? live[1] : live[0];
                Check(!N.IsWindowVisible(stillHidden), "a copy stopped by force leaves a tab hidden");
                Manager.Rescue(Path.Combine(dir, "state.ini"));
                Pump(300);
                Check(N.IsWindowVisible(stillHidden), "the uninstaller's rescue shows it again");
                m = new Manager(dir);
                m.Quiet = true;
                m.Start(false);
                Pump(300);
                CloseNoGap(m, exe);
                SlowDrawSwitch(m, exe);
                EdgeSwitchTimes(dir, m, exe, procs);
                FlashTest(dir, m, exe); // last: it snaps windows, and Windows remembers that
                m.ShowAll(false);
                m.Dispose(); m = null;
            }
            catch (Exception ex) { Check(false, "unexpected error: " + ex); }
            return Finish(dir, procs, m);
        }

        // How long a real browser window (Edge) stays black after its tab is shown in a maximized group, with and
        // without keeping hidden tabs at the front tab's size. Logged for the build; checked only loosely.
        // Closing the tab in front: the next tab is on screen the whole time, even with an app that hides its window
        // a good while before it goes away (the "Slow" test window waits a second).
        static void CloseNoGap(Manager m, string exe)
        {
            Process pg = null, ph = null;
            try
            {
                foreach (var g0 in m.Groups.ToArray()) m.Ungroup(g0);
                Pump(300);
                ph = Process.Start(exe, "--testwindow \"WT Test Hotel\" 160 160");
                pg = Process.Start(exe, "--testwindow \"WT Test Slow Golf\" 160 160");
                IntPtr hotel = WaitWindow("WT Test Hotel"), golf = WaitWindow("WT Test Slow Golf");
                if (hotel == IntPtr.Zero || golf == IntPtr.Zero) { Check(false, "the close test windows open"); return; }
                Pump(800);
                var g = m.Join(golf, hotel);
                if (g == null) { Check(false, "the close test windows group"); return; }
                Pump(1500);
                if (g.Current == null || g.Current.H != golf) { m.Activate(g, g.IndexOf(golf), true); Pump(1500); }
                Check(g.Current != null && g.Current.H == golf, "the slow-closing window is the tab in front");
                m.CloseTab(g, g.IndexOf(golf));
                int blank = 0, longest = 0, run = 0;
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 2000)
                {
                    Application.DoEvents();
                    bool any = (N.IsWindow(golf) && N.IsWindowVisible(golf)) || N.IsWindowVisible(hotel);
                    if (!any) { blank++; run += 10; longest = Math.Max(longest, run); } else run = 0;
                    Thread.Sleep(10);
                }
                Program.Log("test: closing a tab: no window showing for " + blank + " of the checks (longest gap about " + longest + " ms)");
                Check(longest <= 20, "closing the tab in front never leaves the group's spot empty");
                Check(N.IsWindowVisible(hotel) && m.GroupOf(hotel) == null, "after the close the other tab is showing on its own");
                Check(!N.IsWindow(golf) || !N.IsWindowVisible(golf), "the closed window went away");
            }
            catch (Exception ex) { Check(false, "close test: " + ex.Message); }
            finally
            {
                foreach (var p in new[] { pg, ph }) try { if (p != null && !p.HasExited) { p.Kill(); p.WaitForExit(3000); } } catch { }
                Pump(300);
            }
        }

        // Switching to a tab whose app is slow to draw after being shown (like the new Outlook or Teams: plain white
        // for a moment): the screen goes straight from the old tab to the new one's content, never the blank window.
        static void SlowDrawSwitch(Manager m, string exe)
        {
            Process pl = null, pj = null;
            try
            {
                foreach (var g0 in m.Groups.ToArray()) m.Ungroup(g0);
                Pump(300);
                pj = Process.Start(exe, "--testwindow \"WT Test Juliet\" 180 150");
                pl = Process.Start(exe, "--testwindow \"WT Test Lazy India\" 180 150");
                IntPtr jul = WaitWindow("WT Test Juliet"), lazy = WaitWindow("WT Test Lazy India");
                if (jul == IntPtr.Zero || lazy == IntPtr.Zero) { Check(false, "the slow-drawing test windows open"); return; }
                Pump(800);
                var g = m.Join(lazy, jul);
                if (g == null) { Check(false, "the slow-drawing test windows group"); return; }
                Pump(1500);
                Func<bool, int[]> run = delegate(bool stage)
                {
                    m.StageSwitch = stage;
                    m.Activate(g, g.IndexOf(jul), true);
                    Pump(1500);
                    var fr = W.Frame(jul);
                    var at = new Point(fr.Left + fr.Width / 2, fr.Top + fr.Height * 3 / 4);
                    int blank = 0, drawnAt = -1, samples = 0, firstBlank = -1;
                    var sw = Stopwatch.StartNew();
                    m.Activate(g, g.IndexOf(lazy), true);
                    using (var px = new Bitmap(1, 1))
                    using (var gp = Graphics.FromImage(px))
                        while (sw.ElapsedMilliseconds < 1500)
                        {
                            Application.DoEvents();
                            gp.CopyFromScreen(at, Point.Empty, new Size(1, 1));
                            var c = px.GetPixel(0, 0);
                            samples++;
                            if (c.R >= 252 && c.G >= 252 && c.B >= 252) { blank++; if (firstBlank < 0) firstBlank = (int)sw.ElapsedMilliseconds; }
                            else if (drawnAt < 0 && c.G > c.R + 40 && c.G > c.B) drawnAt = (int)sw.ElapsedMilliseconds;
                            Thread.Sleep(4);
                        }
                    return new[] { blank, drawnAt, samples, firstBlank };
                };
                int sw0 = m.StagedSwitches;
                var off = run(false);
                var on = run(true);
                var on2 = run(true);
                m.StageSwitch = true;
                Program.Log("test: slow-drawing tab: shown at once: blank in " + off[0] + " of " + off[2] + " looks, drawn after " + off[1] + " ms; "
                    + "after it has drawn: blank in " + on[0] + "/" + on2[0] + " of " + on[2] + "/" + on2[2] + ", drawn after " + on[1] + "/" + on2[1] + " ms, first blank at " + on[3] + "/" + on2[3] + " ms; staged switches " + (m.StagedSwitches - sw0) + ", timeouts " + m.StageTimeouts);
                Check(on[1] >= 0 && on2[1] >= 0, "a slow-drawing tab shows its content after a switch");
                Check(on[0] == 0 && on2[0] == 0, "switching to a slow-drawing tab never shows it blank");
                Check(on[1] < 0 || on[1] <= 900, "the switch to a slow-drawing tab still happens within a moment");
                m.Activate(g, g.IndexOf(jul), false);
                Pump(300);
                // A hidden tab with no picture yet (as after Window Tabs restarts) gets one, unseen.
                {
                    var lz = g.Tabs[g.IndexOf(lazy)];
                    if (lz.Shot != null) { lz.Shot.Dispose(); lz.Shot = null; }
                    lz.PeekTried = false;
                    int pk0 = m.PeekShots;
                    m.PeekSoon();
                    var pw = Stopwatch.StartNew();
                    while (lz.Shot == null && pw.ElapsedMilliseconds < 5000) Pump(100);
                    Pump(300);
                    Program.Log("test: first picture of a hidden tab: " + (lz.Shot != null ? "taken after " + pw.ElapsedMilliseconds + " ms" : "none") + ", peeks " + (m.PeekShots - pk0));
                    Check(lz.Shot != null, "a hidden tab with no picture gets one for its taskbar preview");
                    Check(g.Current != null && g.Current.H == jul && lz.Hidden && !N.IsWindowVisible(lazy), "taking that picture leaves the front tab in front and the other one hidden");
                }
                m.Cycle(g, 1, false);
                m.Cycle(g, 1, false); // pressed twice before the first switch showed: back to where it started, nothing left showing behind
                Pump(1200);
                Check(g.Current != null && g.Current.H == jul && VisibleCount(g) == 1, "two quick switches in a row leave one tab showing");
                m.Ungroup(g);
                Pump(300);
            }
            catch (Exception ex) { Check(false, "slow-drawing test: " + ex.Message); }
            finally
            {
                m.StageSwitch = true;
                foreach (var p in new[] { pl, pj }) try { if (p != null && !p.HasExited) { p.Kill(); p.WaitForExit(3000); } } catch { }
                Pump(300);
            }
        }

        static int edgeBlank;
        static void EdgeSwitchTimes(string dir, Manager m, string exe, List<Process> procs)
        {
            Process pe = null, pf = null;
            string prof = Path.Combine(dir, "edge-profile");
            try
            {
                foreach (var g0 in m.Groups.ToArray()) m.Ungroup(g0);
                Pump(300);
                pf = Process.Start(exe, "--testwindow \"WT Test Foxtrot\" 140 140");
                IntPtr fox = WaitWindow("WT Test Foxtrot");
                var before = new HashSet<IntPtr>(W.TopLevel());
                var psi = new ProcessStartInfo("msedge.exe", "--no-first-run --no-default-browser-check --disable-features=msEdgeSidebarV2 --user-data-dir=\"" + prof + "\" --new-window \"data:text/html,<title>WT Edge</title><body style='background:%23dd3333;margin:0'></body>\"");
                psi.UseShellExecute = true;
                try { pe = Process.Start(psi); } catch (Exception ex) { Program.Log("test: Edge didn't start: " + ex.Message); return; }
                IntPtr edge = IntPtr.Zero;
                for (int k = 0; k < 200 && edge == IntPtr.Zero; k++)
                {
                    Pump(100);
                    foreach (var h in W.TopLevel())
                        if (!before.Contains(h) && N.IsWindowVisible(h) && W.Title(h).StartsWith("WT Edge") && W.Tabbable(h, true, null)) { edge = h; break; }
                }
                if (fox == IntPtr.Zero || edge == IntPtr.Zero) { Program.Log("test: no Edge window (" + (edge != IntPtr.Zero) + ") or Foxtrot (" + (fox != IntPtr.Zero) + "), timing skipped"); return; }
                N.SetWindowPos(edge, IntPtr.Zero, 140, 140, 640, 420, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                Pump(1500);
                var g = m.Join(edge, fox);
                if (g == null) { Program.Log("test: couldn't group Edge"); return; }
                Pump(2000);
                Func<IntPtr, int> showEdge = delegate(IntPtr f)
                {
                    int ei = g.IndexOf(edge);
                    edgeBlank = 0;
                    var sw = Stopwatch.StartNew();
                    m.Activate(g, ei, true);
                    var fr = W.Frame(edge);
                    var at = new Point(fr.Left + fr.Width / 2, fr.Top + fr.Height / 2);
                    using (var px = new Bitmap(1, 1))
                    using (var gp = Graphics.FromImage(px))
                        while (sw.ElapsedMilliseconds < 8000)
                        {
                            Application.DoEvents();
                            gp.CopyFromScreen(at, Point.Empty, new Size(1, 1));
                            var c = px.GetPixel(0, 0);
                            if (c.R > 180 && c.G < 110 && c.B < 110) return (int)sw.ElapsedMilliseconds;
                            if ((c.R >= 250 && c.G >= 250 && c.B >= 250) || (c.R <= 20 && c.G <= 20 && c.B <= 20)) edgeBlank++; // a white or black window
                            Thread.Sleep(15);
                        }
                    return -1;
                };
                Action toFox = delegate { m.Activate(g, g.IndexOf(fox), true); Pump(4000); };
                m.PresizeHidden = false;
                toFox(); N.ShowWindow(fox, 3); Pump(1500);
                int t1 = showEdge(fox); Pump(800);
                toFox(); N.ShowWindow(fox, 9); Pump(1500);
                int t2 = showEdge(fox); Pump(800);
                m.PresizeHidden = true;
                toFox(); N.ShowWindow(fox, 3); Pump(1500);
                int t3 = showEdge(fox); Pump(800);
                toFox(); N.ShowWindow(fox, 9); Pump(1500);
                int t4 = showEdge(fox); Pump(800);
                toFox();
                int t5 = showEdge(fox);
                int b5 = edgeBlank;
                m.StageSwitch = false;
                toFox();
                int t6 = showEdge(fox);
                int b6 = edgeBlank;
                m.StageSwitch = true;
                Program.Log("test: Edge shown after its group was maximized: " + t1 + " ms, restored: " + t2 + " ms (hidden tabs not resized); with hidden tabs kept at size: " + t3 + " ms, " + t4 + " ms; same size: " + t5 + " ms (blank looks " + b5 + "); shown at once without waiting for it to draw: " + t6 + " ms (blank looks " + b6 + "); waits that ran out " + m.StageTimeouts);
                Check(t3 >= 0 && t4 >= 0, "Edge shows its page after a tab switch in a maximized group");
                Check(t3 < 0 || t3 <= 600 && t4 <= 600, "Edge draws within a moment after a switch, once hidden tabs are kept at the group's size");
                m.Ungroup(g);
                Pump(300);

                // A maximized browser window (its own drawn title bar, like Discord's) dragged by the empty space next
                // to its tabs onto another window's title bar, holding Shift with "Hold Shift" on: it becomes a tab.
                N.ShowWindow(fox, 9);
                N.SetWindowPos(fox, IntPtr.Zero, 60, 420, 440, 300, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                N.ShowWindow(edge, N.SW_SHOWMAXIMIZED);
                W.Focus(edge);
                Pump(1500);
                if (N.IsZoomed(edge))
                {
                    var eb = W.Frame(edge);
                    var ff = W.Frame(fox);
                    bool hs = m.S.HoldShift;
                    m.S.HoldShift = true;
                    int hb = m.HintsShown;
                    bool fullDrag = FullDrag(true);
                    keybd_event(0x10, 0, 0, IntPtr.Zero); // Shift down
                    try { Drag(new Point(eb.Right - 260, eb.Top + 12), new Point(ff.Left + 200, ff.Top + 14), 700, null); }
                    finally { keybd_event(0x10, 0, 2, IntPtr.Zero); m.S.HoldShift = hs; if (!fullDrag) FullDrag(false); }
                    Pump(1000);
                    Program.Log("test: dragging maximized Edge: zoomed after " + N.IsZoomed(edge) + ", highlights " + hb + " -> " + m.HintsShown + ", Edge grouped " + (m.GroupOf(edge) != null));
                    if (N.IsZoomed(edge) && m.GroupOf(edge) == null) Program.Log("test: Edge stayed maximized, so the drag didn't start; skipped");
                    else Check(m.GroupOf(edge) != null && m.GroupOf(edge) == m.GroupOf(fox), "a maximized browser window dragged onto a title bar with Shift held becomes a tab");
                    var eg = m.GroupOf(edge);
                    if (eg != null) m.Ungroup(eg);
                    Pump(300);
                }
                else Program.Log("test: Edge didn't maximize, skipped the maximized drag");
            }
            catch (Exception ex) { Program.Log("test: Edge timing: " + ex.Message); }
            finally
            {
                try { foreach (var p in Process.GetProcessesByName("msedge")) { try { if (p.MainModule.FileName.Length > 0 && p.StartTime > DateTime.Now.AddMinutes(-10)) p.Kill(); } catch { } } } catch { }
                try { if (pf != null) { pf.Kill(); pf.WaitForExit(3000); } } catch { }
                Pump(500);
            }
        }

        // What's inside a window, as screen readers see it (class name, name, ID and place of each part).
        class Part { public string Kind, Name, Id; public Rectangle At; }
        static List<Part> Parts(IntPtr h)
        {
            var parts = new List<Part>();
            try
            {
                var asm = System.Reflection.Assembly.Load("UIAutomationClient, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35");
                var types = System.Reflection.Assembly.Load("UIAutomationTypes, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35");
                var ae = asm.GetType("System.Windows.Automation.AutomationElement");
                var cond = asm.GetType("System.Windows.Automation.Condition").GetField("TrueCondition").GetValue(null);
                var below = Enum.Parse(types.GetType("System.Windows.Automation.TreeScope"), "Descendants");
                var root = ae.GetMethod("FromHandle").Invoke(null, new object[] { h });
                foreach (var el in (System.Collections.IEnumerable)ae.GetMethod("FindAll").Invoke(root, new[] { below, cond }))
                {
                    var info = ae.GetProperty("Current").GetValue(el, null);
                    Func<string, object> get = delegate(string n) { return info.GetType().GetProperty(n).GetValue(info, null); };
                    var r = get("BoundingRectangle");
                    Func<string, int> side = delegate(string n) { double v = (double)r.GetType().GetProperty(n).GetValue(r, null); return double.IsInfinity(v) || double.IsNaN(v) ? 0 : (int)v; };
                    parts.Add(new Part { Kind = (string)get("ClassName"), Name = (string)get("Name"), Id = (string)get("AutomationId"), At = new Rectangle(side("X"), side("Y"), side("Width"), side("Height")) });
                }
            }
            catch (Exception ex) { Program.Log("test: reading a window's parts: " + (ex.InnerException ?? ex).Message); }
            return parts;
        }

        // Whether the pointer is on the group's own taskbar button with the previews open above it.
        static string buttonSaid;
        static bool PreviewsOpen(Group g)
        {
            var at = Cursor.Position;
            foreach (var p in Parts(N.FindWindow("Shell_TrayWnd", null)))
            {
                if (g.AppId == null || p.Id == null || !p.Id.EndsWith(g.AppId, StringComparison.OrdinalIgnoreCase)) continue;
                string said = p.Id + ", " + p.Name + ", " + p.At;
                if (said != buttonSaid) { buttonSaid = said; Program.Log("test: the group's taskbar button: " + said); }
                if (!p.At.Contains(at)) continue;
                return W.ClassOf(N.GetAncestor(WindowAt(new Point(p.At.Left + p.At.Width / 2, p.At.Top - 100)), N.GA_ROOT)) == "XamlExplorerHostIslandWindow";
            }
            return false;
        }

        // How many of the group's tabs are in the open previews, by their names; -1 when one of them is there twice, 0
        // when Windows doesn't say (it only does the first time the pop-up opens on each new copy of Explorer).
        static int PreviewsOf(Group g)
        {
            var names = new List<string>();
            // (EnumWindows leaves Explorer's pop-ups out; looking for them by class finds them.)
            IntPtr h = IntPtr.Zero;
            while ((h = N.FindWindowEx(IntPtr.Zero, h, "XamlExplorerHostIslandWindow", null)) != IntPtr.Zero)
            {
                if (!N.IsWindowVisible(h) || W.Cloaked(h)) continue;
                IntPtr bridge = N.FindWindowEx(h, IntPtr.Zero, "Windows.UI.Composition.DesktopWindowContentBridge", null);
                IntPtr site = bridge == IntPtr.Zero ? IntPtr.Zero : N.FindWindowEx(bridge, IntPtr.Zero, "Windows.UI.Input.InputSite.WindowClass", null);
                if (site != IntPtr.Zero) foreach (var p in Parts(site)) if (p.Kind == "TextBlock") names.Add(p.Name);
            }
            Program.Log("test: in the previews: " + string.Join(" | ", names.ToArray()));
            int n = 0;
            foreach (var t in g.Tabs)
            {
                int k = 0;
                foreach (var x in names) if (x == W.Title(t.H)) k++;
                if (k > 1) return -1;
                n += k;
            }
            return n;
        }

        // Pointing at the group's previews on the real taskbar, back and forth: the big view of a tab (Windows' peek)
        // has to go straight to that tab's picture, never through a blank or white moment, and pointing around or
        // clicking one must not mix up the tabs' pictures. A thread grabs the windows' spot the whole time and notes
        // every color. Runs on its own ("--selftest <folder> peek"), with peeking turned on in Windows.
        static bool Near(Color x, Color y) { return Math.Abs(x.R - y.R) < 12 && Math.Abs(x.G - y.G) < 12 && Math.Abs(x.B - y.B) < 12; }
        static void PeekTest(string dir, Manager m, string exe)
        {
            var started = new List<Process>();
            try
            {
                Color ca = Color.FromArgb(226, 236, 214), cb = Color.FromArgb(34, 48, 30);
                started.Add(Process.Start(exe, "--testwindow \"WT Test Tint Peek\" 100 60"));
                started.Add(Process.Start(exe, "--testwindow \"WT Test Tint Dark Peek\" 100 60"));
                IntPtr a = WaitWindow("WT Test Tint Peek"), b = WaitWindow("WT Test Tint Dark Peek");
                Check(a != IntPtr.Zero && b != IntPtr.Zero, "peek test: two test windows opened");
                if (a == IntPtr.Zero || b == IntPtr.Zero) return;
                N.SetWindowPos(a, IntPtr.Zero, 100, 60, 640, 380, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                N.SetWindowPos(b, IntPtr.Zero, 100, 60, 640, 380, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                Pump(500);
                var g = m.Join(a, b);
                Pump(1500);
                m.Activate(g, g.IndexOf(b), true); Pump(1200);
                m.Activate(g, g.IndexOf(a), true); Pump(2500);
                Func<Tab, Color> colorOf = delegate(Tab t) { return t.H == a ? ca : cb; };
                Action<string> pictures = delegate(string when)
                {
                    foreach (var t in g.Tabs)
                    {
                        Color got = t.Shot == null ? Color.Empty : t.Shot.GetPixel(t.Shot.Width / 2, t.Shot.Height * 2 / 3);
                        Check(Near(got, colorOf(t)), "peek test: \"" + W.Title(t.H) + "\" keeps its own picture " + when + " (" + got + ")");
                    }
                };
                var away = new Point(500, 500);
                MoveTo(away); Pump(1200);
                bool open = SweepTaskbar(dir, "peek-find.png", delegate { return PreviewsOpen(g); }, true);
                Check(open, "peek test: the group's previews open");
                if (open) Check(PreviewsOf(g) == 2, "peek test: each tab is in the previews once");
                if (!open) return;
                N.POINT q; N.GetCursorPos(out q);
                Pump(900);
                var fr = W.Frame(g.Current.H);
                var area = new Rectangle(fr.Left + fr.Width / 4, fr.Top + fr.Height / 2, fr.Width / 2, fr.Height / 3);
                var log = new StringBuilder();
                var clock = Stopwatch.StartNew();
                bool stop = false, watch = true; int grabs = 0, odd = 0, misplaced = 0;
                var th = new Thread(delegate()
                {
                    int last = -1;
                    using (var bm = new Bitmap(area.Width, area.Height))
                    using (var gr = Graphics.FromImage(bm))
                        while (!stop)
                        {
                            if (!watch) { Thread.Sleep(5); continue; }
                            long at = clock.ElapsedMilliseconds;
                            try { gr.CopyFromScreen(area.Location, Point.Empty, area.Size); } catch { Thread.Sleep(5); continue; }
                            grabs++;
                            var c = bm.GetPixel(bm.Width / 2, bm.Height / 2);
                            if (!Near(c, ca) && !Near(c, cb)) odd++;
                            if (c.ToArgb() != last)
                            {
                                last = c.ToArgb();
                                lock (log) log.Append(at).Append(':').Append((last & 0xFFFFFF).ToString("x6")).Append(' ');
                            }
                            Thread.Sleep(2);
                        }
                });
                th.IsBackground = true; th.Start();
                // Points at the left or right preview and checks that the big view fills exactly the window's spot.
                Action<int, string> point = delegate(int i, string shot)
                {
                    int dx = i == 0 ? -105 : 105;
                    lock (log) log.Append("\r\n   [preview ").Append(i + 1).Append(" at ").Append(clock.ElapsedMilliseconds).Append("] ");
                    MoveTo(new Point(q.X + dx, q.Y - 110)); Pump(150); MoveTo(new Point(q.X + dx + 6, q.Y - 106));
                    Pump(1500);
                    using (var bm = new Bitmap(fr.Width, fr.Height + 40))
                    {
                        using (var gr = Graphics.FromImage(bm)) gr.CopyFromScreen(fr.Location, Point.Empty, bm.Size);
                        Color want = colorOf(g.Tabs[i]);
                        Color right = bm.GetPixel(fr.Width - 5, fr.Height / 2), left = bm.GetPixel(5, fr.Height / 2), low = bm.GetPixel(fr.Width / 2, fr.Height - 5), below = bm.GetPixel(fr.Width / 2, fr.Height + 12);
                        if (!Near(left, want) || !Near(right, want) || !Near(low, want) || Near(below, want)) { misplaced++; lock (log) log.Append("(edges ").Append(left).Append(right).Append(low).Append(below).Append(") "); }
                    }
                    if (shot != null) Shot(dir, shot, Screen.PrimaryScreen.Bounds);
                };
                Action click = delegate { N.mouse_event(0x2, 0, 0, 0, IntPtr.Zero); Pump(60); N.mouse_event(0x4, 0, 0, 0, IntPtr.Zero); };
                Action reopen = delegate { MoveTo(new Point(q.X - 6, q.Y)); Pump(200); MoveTo(new Point(q.X, q.Y)); Pump(1500); };
                int behind = g.Tabs[0] == g.Current ? 1 : 0; // the tab behind first: its first big view is the one that flashed
                for (int round = 0; round < 2; round++)
                {
                    point(behind, round == 0 ? "peek-behind.png" : null);
                    point(1 - behind, round == 0 ? "peek-front.png" : null);
                }
                // Clicked while its big view shows: it comes to the front, and the tab that goes behind keeps its picture.
                point(behind, null);
                click(); Pump(1500);
                Check(g.Current == g.Tabs[behind], "peek test: clicking a preview switches to its tab");
                pictures("after a click on a preview");
                reopen();
                point(1 - behind, null);
                point(behind, null);
                watch = false; Pump(50);
                int oddFront = odd, misplacedFront = misplaced;
                MoveTo(away); Pump(1500);
                pictures("after pointing back and forth");
                // Minimized, the big view still shows each tab where the window was.
                N.ShowWindow(g.Current.H, 6); Pump(1500);
                reopen();
                point(behind, "peek-minimized.png");
                point(1 - behind, null);
                int misplacedMin = misplaced - misplacedFront;
                // Found again from scratch, as the full self-test does over and over.
                MoveTo(away); Pump(1200);
                bool again = SweepTaskbar(dir, "peek-again.png", delegate { return PreviewsOpen(g); }, true);
                Check(again, "peek test: the previews open again");
                stop = true; th.Join(1000);
                Program.Log("test: peek: " + grabs + " looks, " + oddFront + " odd, " + misplacedFront + " misplaced, " + misplacedMin + " while minimized; colors by time (ms):" + log);
                Check(oddFront == 0, "peek test: pointing at the previews never shows a blank window");
                Check(misplacedFront == 0, "peek test: the big view is the right tab, exactly where the window is");
                Check(misplacedMin == 0, "peek test: a minimized group's big view is the right tab, where the window was");
                MoveTo(away); Pump(600);
            }
            finally
            {
                foreach (var p in started) try { if (!p.HasExited) p.Kill(); } catch { }
                Pump(300);
            }
        }

        // Closing a tab from its taskbar preview: the previews go away at once, with no extra or empty one showing, not
        // even for a moment, and the next time they open there's one for each tab left. A thread watches how many
        // previews wide the pop-up is. Runs on its own ("--selftest <folder> close").
        static void PreviewCloseTest(string dir, Manager m, string exe)
        {
            const int Wide = 201; // one preview, at 100%
            Point last = Point.Empty;
            // The last round: another app is in front, and the closing window hides at once but takes a second to quit.
            for (int round = 0; round < 5; round++)
                {
                    int tabs = round < 2 ? 2 : 3;
                    bool busy = round == 4, front = round % 2 == 0;
                    string what = "preview close test (" + tabs + " tabs, the one " + (front ? "in front" : "behind") + (busy ? ", another app in front" : "") + ")";
                    var started = new List<Process>();
                    bool stop = false;
                    Thread th = null;
                    try
                    {
                        foreach (var g0 in m.Groups.ToArray()) m.Ungroup(g0);
                        string[] names = { busy ? "WT Test Slow Tint Dark One" : "WT Test Tint Dark One", "WT Test Tint Two", "WT Test Three" };
                        var hs = new List<IntPtr>();
                        for (int i = 0; i < tabs; i++) started.Add(Process.Start(exe, "--testwindow \"" + names[i] + "\" 100 60"));
                        for (int i = 0; i < tabs; i++) { hs.Add(WaitWindow(names[i])); N.SetWindowPos(hs[i], IntPtr.Zero, 100, 60, 640, 380, N.SWP_NOZORDER | N.SWP_NOACTIVATE); }
                        Pump(600);
                        Group g = null;
                        for (int i = 1; i < tabs; i++) { g = m.Join(hs[i], hs[0]); Pump(900); }
                        for (int i = tabs - 1; i >= 0; i--) { m.Activate(g, i, true); Pump(900); } // each one has shown, so each has a picture
                        Pump(1800);
                        if (busy)
                        {
                            started.Add(Process.Start(exe, "--testwindow \"WT Test Other\" 760 60"));
                            IntPtr other = WaitWindow("WT Test Other");
                            N.SetWindowPos(other, IntPtr.Zero, 760, 60, 250, 300, N.SWP_NOZORDER | N.SWP_NOACTIVATE); Pump(500);
                            MoveTo(new Point(885, 300)); Pump(100); N.mouse_event(0x2, 0, 0, 0, IntPtr.Zero); Pump(60); N.mouse_event(0x4, 0, 0, 0, IntPtr.Zero); Pump(1800);
                            Check(N.GetForegroundWindow() == other, what + ": the other app is in front to begin with (" + W.Title(N.GetForegroundWindow()) + ")");
                        }
                        var work = Screen.PrimaryScreen.WorkingArea;
                        var strip = new Rectangle(work.Left, work.Bottom - 190, work.Width, 190);
                        const int row = 26; // through the previews' titles, above the pictures
                        var clear = new Bitmap(strip.Width, strip.Height);
                        MoveTo(new Point(500, 480)); Pump(1500);
                        using (var gr = Graphics.FromImage(clear)) gr.CopyFromScreen(strip.Location, Point.Empty, strip.Size);
                        // the first and last spot along that row that isn't the bare desktop
                        Func<Bitmap, int[]> extent = delegate(Bitmap bm)
                        {
                            int a = -1, z = -1;
                            for (int x = 0; x < bm.Width; x += 2)
                            {
                                Color c = bm.GetPixel(x, row), d = clear.GetPixel(x, row);
                                if (Math.Abs(c.R - d.R) + Math.Abs(c.G - d.G) + Math.Abs(c.B - d.B) < 40) continue;
                                if (a < 0) a = x; z = x;
                            }
                            return new[] { a, z };
                        };
                        bool open = false;
                        if (last != Point.Empty) { MoveTo(new Point(last.X - 6, last.Y)); Pump(200); MoveTo(last); Pump(1200); open = PreviewsOpen(g); }
                        if (!open) open = SweepTaskbar(dir, "close-find.png", delegate { return PreviewsOpen(g); }, true);
                        Check(open, what + ": the previews open");
                        if (!open) continue;
                        last = Cursor.Position;
                        Pump(900);
                        int[] at;
                        using (var bm = new Bitmap(strip.Width, strip.Height)) { using (var gr = Graphics.FromImage(bm)) gr.CopyFromScreen(strip.Location, Point.Empty, strip.Size); at = extent(bm); }
                        int seen = (int)Math.Round((at[1] - at[0]) / (double)Wide);
                        Check(seen == tabs, what + ": one preview for each tab to begin with (" + seen + ")");
                        int pick = front ? g.Active : tabs - 1;
                        IntPtr closing = g.Tabs[pick].H;
                        var x0 = new Point(strip.Left + at[0] + Wide * pick + 181, strip.Top + 39); // its x
                        MoveTo(new Point(x0.X - 60, x0.Y + 60)); Pump(200); MoveTo(new Point(x0.X - 4, x0.Y + 2)); Pump(200); MoveTo(x0); Pump(1200);
                        var log = new StringBuilder();
                        var frames = new List<Bitmap>(); var times = new List<string>();
                        var clock = Stopwatch.StartNew();
                        int most = 0, looks = 0; long gone = -1, clicked = -1;
                        th = new Thread(delegate()
                        {
                            int lastN = -1; long sum = -1;
                            var bm = new Bitmap(strip.Width, strip.Height);
                            while (!stop)
                            {
                                long t = clock.ElapsedMilliseconds;
                                try { using (var gr = Graphics.FromImage(bm)) gr.CopyFromScreen(strip.Location, Point.Empty, strip.Size); } catch { Thread.Sleep(5); continue; }
                                looks++;
                                var e = extent(bm);
                                int wide = e[0] < 0 ? 0 : e[1] - e[0];
                                int n = (int)Math.Round(wide / (double)Wide);
                                most = Math.Max(most, wide);
                                if (n == 0 && gone < 0) gone = t; else if (n > 0) gone = -1;
                                long now = 0;
                                for (int x = 0; x < bm.Width; x += 16) for (int y = row; y < bm.Height; y += 24) { var c = bm.GetPixel(x, y); now = now * 31 + (c.R >> 4) + (c.G >> 4) + (c.B >> 4); }
                                if (n != lastN || now != sum)
                                {
                                    log.Append(t).Append(':').Append(wide).Append(' ');
                                    if (frames.Count < 40) { frames.Add(new Bitmap(bm)); times.Add(t + " ms, " + wide); }
                                }
                                lastN = n; sum = now;
                                Thread.Sleep(2);
                            }
                        });
                        th.IsBackground = true; th.Start();
                        Pump(100);
                        N.mouse_event(0x2, 0, 0, 0, IntPtr.Zero); Pump(60); N.mouse_event(0x4, 0, 0, 0, IntPtr.Zero); clicked = clock.ElapsedMilliseconds;
                        Pump(2500);
                        stop = true; th.Join(1000);
                        Program.Log("test: " + what + ": " + looks + " looks; width by time (ms): " + log);
                        if (frames.Count > 0)
                            using (var sheet = new Bitmap(strip.Width / 2 * 2, 100 * ((frames.Count + 1) / 2)))
                            {
                                using (var gs = Graphics.FromImage(sheet))
                                    for (int i = 0; i < frames.Count; i++)
                                    {
                                        int sx = i % 2 * (strip.Width / 2), sy = i / 2 * 100;
                                        gs.DrawImage(frames[i], sx, sy, strip.Width / 2, 95);
                                        gs.DrawString(times[i], SystemFonts.DefaultFont, Brushes.Red, sx + 4, sy + 4);
                                        frames[i].Dispose();
                                    }
                                sheet.Save(Path.Combine(dir, "close-" + (busy ? "busy-" : "") + tabs + (front ? "-front" : "-behind") + ".png"), ImageFormat.Png);
                            }
                        Check(!N.IsWindow(closing), what + ": the x closes that window");
                        Check(most <= tabs * Wide + 24, what + ": no extra preview shows (" + most + " px wide at most)");
                        Check(gone >= 0 && gone - clicked < 400, what + ": the previews go away at once and stay away (" + (gone < 0 ? "still there" : (gone - clicked) + " ms") + ")");
                        IntPtr next = IntPtr.Zero;
                        foreach (var h in hs) if (h != closing && N.IsWindowVisible(h)) next = h;
                        var fr = W.Frame(next);
                        using (var spot = new Bitmap(1, 1))
                        {
                            using (var gr = Graphics.FromImage(spot)) gr.CopyFromScreen(new Point(fr.Left + fr.Width / 2, fr.Top + fr.Height * 2 / 3), Point.Empty, spot.Size);
                            var c = spot.GetPixel(0, 0);
                            Check(next != IntPtr.Zero && Near(c, next == hs[0] ? Color.FromArgb(34, 48, 30) : next == hs[1] ? Color.FromArgb(226, 236, 214) : Color.FromArgb(245, 246, 248)), what + ": the tab left in front shows, not a leftover big view (" + c + ")");
                        }
                        if (busy) Check(N.GetForegroundWindow() == next, what + ": the tab left comes to the front (" + W.Title(N.GetForegroundWindow()) + ")");
                        if (tabs == 3)
                        {
                            MoveTo(new Point(x0.X + 5, x0.Y + 3)); Pump(900); // (Windows counts them as open until the pointer has moved off them for half a second)
                            // Known gap: when the closed window took more than about a tenth of a second to go, Explorer
                            // shows the next tab twice the first time the previews open again, then drops the extra one.
                            // So a wrong count the first time is only noted in the log, and the second time has to be right.
                            int left = 0;
                            for (int look = 0; look < 2 && left != 2; look++)
                            {
                                if (look > 0) { Program.Log("test: " + what + ": known gap: " + left + " previews the first time they opened again"); MoveTo(new Point(500, 480)); Pump(1500); }
                                MoveTo(new Point(last.X - 6, last.Y)); Pump(200); MoveTo(last); Pump(1500);
                                using (var bm = new Bitmap(strip.Width, strip.Height)) { using (var gr = Graphics.FromImage(bm)) gr.CopyFromScreen(strip.Location, Point.Empty, strip.Size); at = extent(bm); left = (int)Math.Round((at[1] - at[0]) / (double)Wide); }
                            }
                            Shot(dir, "close-again" + (busy ? "-busy" : "") + (front ? "-front" : "-behind") + ".png", Screen.PrimaryScreen.Bounds);
                            Check(PreviewsOpen(g) && left == 2, what + ": pointing again shows one preview for each tab left (" + left + ")");
                        }
                        clear.Dispose();
                    }
                    finally
                    {
                        stop = true; if (th != null) th.Join(1000);
                        MoveTo(new Point(500, 480));
                        foreach (var p in started) try { if (!p.HasExited) p.Kill(); } catch { }
                        Pump(1200);
                    }
                }
        }

        // No flash or flicker when switching tabs, in any setup: watches the screen as fast as it can during each
        // switch between a Chromium window (Edge, like Electron apps such as Claude, Discord, Slack) and a plain
        // window, both ways, in light and dark colours, on a free-floating group and on a snapped one. Every look at
        // the group's spot has to show either the old tab's content or the new tab's: anything else (a white, black
        // or grey blank window, the desktop, a window behind) is a flash.
        static void FlashTest(string dir, Manager m, string exe)
        {
            string prof = Path.Combine(dir, "edge-flash-profile");
            var started = new List<Process>();
            bool edgeSeen = false;
            try
            {
                foreach (var g0 in m.Groups.ToArray()) m.Ungroup(g0);
                Pump(300);
                foreach (bool snap in new[] { false, true })
                    foreach (bool dark in new[] { false, true })
                    {
                        string mode = (snap ? "snapped" : "free") + ", " + (dark ? "dark" : "light");
                        m.S.Theme = dark ? "Dark" : "Light";
                        Color plain = dark ? Color.FromArgb(34, 48, 30) : Color.FromArgb(226, 236, 214);
                        Color page = dark ? Color.FromArgb(29, 42, 68) : Color.FromArgb(214, 228, 252);
                        string pt = "WT Test Tint " + (dark ? "Dark " : "") + (snap ? "Snap" : "Free");
                        var pp = Process.Start(exe, "--testwindow \"" + pt + "\" 120 120");
                        started.Add(pp);
                        IntPtr win = WaitWindow(pt);
                        string et = "WT Flash " + (dark ? "D" : "L") + (snap ? "S" : "F");
                        var before = new HashSet<IntPtr>(W.TopLevel());
                        var psi = new ProcessStartInfo("msedge.exe", "--no-first-run --no-default-browser-check --hide-crash-restore-bubble --disable-features=msEdgeSidebarV2 --user-data-dir=\"" + prof + "\" --new-window \"data:text/html,<title>" + et
                            + "</title><body style='background:%23" + page.R.ToString("x2") + page.G.ToString("x2") + page.B.ToString("x2") + ";margin:0'></body>\"");
                        psi.UseShellExecute = true;
                        try { Process.Start(psi); } catch (Exception ex) { Program.Log("test: flash test: Edge didn't start: " + ex.Message); return; }
                        IntPtr edge = IntPtr.Zero;
                        for (int k = 0; k < 200 && edge == IntPtr.Zero; k++)
                        {
                            Pump(100);
                            foreach (var h in W.TopLevel())
                                if (!before.Contains(h) && N.IsWindowVisible(h) && W.Title(h).StartsWith(et) && W.Tabbable(h, true, null)) { edge = h; break; }
                        }
                        if (win == IntPtr.Zero || edge == IntPtr.Zero)
                        {
                            Program.Log("test: flash test (" + mode + "): no Edge window (" + (edge != IntPtr.Zero) + ") or test window (" + (win != IntPtr.Zero) + ")");
                            if (edgeSeen || win == IntPtr.Zero) Check(false, "flash test (" + mode + "): Edge and the test window open"); // Edge is on this machine: not a skip
                            continue;
                        }
                        edgeSeen = true;
                        N.SetWindowPos(edge, IntPtr.Zero, 120, 120, 640, 420, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                        Pump(1500);
                        var g = m.Join(edge, win);
                        if (g == null) { Check(false, "flash test (" + mode + "): Edge and a test window group"); continue; }
                        Pump(1500);
                        bool really = false;
                        if (snap)
                        {
                            // Like Max's setup: the group snapped to the top-right quarter (Win+Right, then Win+Up).
                            W.Focus(g.Current.H);
                            Pump(300);
                            WinKey(0x27); Pump(700); WinKey(0x26); Pump(900);
                            really = W.Arranged(g.Current.H);
                            if (!really)
                            {
                                // This desktop doesn't snap: put the group in the same spot by hand.
                                var wa = Screen.PrimaryScreen.WorkingArea;
                                if (N.IsZoomed(g.Current.H)) N.ShowWindow(g.Current.H, N.SW_RESTORE);
                                N.SetWindowPos(g.Current.H, IntPtr.Zero, wa.Left + wa.Width / 2, wa.Top, wa.Width / 2, wa.Height / 2, N.SWP_NOZORDER | N.SWP_NOACTIVATE);
                                Pump(600);
                            }
                            Program.Log("test: flash test: snapped by Windows " + really + ", frame " + W.Frame(g.Current.H));
                        }
                        int flashes = 0, looks = 0, worst = 0, missed = 0, covered0 = m.RowCovered, rowLooks = 0;
                        var notes = new List<string>();
                        for (int round = 0; round < 3; round++)
                            for (int dir2 = 0; dir2 < 2; dir2++)
                            {
                                IntPtr fromH = g.Current.H, toH = fromH == edge ? win : edge;
                                if (!N.IsWindowVisible(fromH)) { Pump(800); fromH = g.Current.H; toH = fromH == edge ? win : edge; }
                                Color a = fromH == edge ? page : plain, b = toH == edge ? page : plain;
                                Pump(round == 0 && dir2 == 0 ? 1500 : 900);
                                var fr = W.Frame(fromH);
                                // The lower middle of the window: clear of the tab row, title bars and the test window's label.
                                var area = new Rectangle(fr.Left + fr.Width / 4, fr.Top + fr.Height / 2, fr.Width / 2, fr.Height * 2 / 5);
                                int under0 = rowUnder;
                                int[] res = WatchSwitch(area, a, b, delegate { m.Activate(g, g.IndexOf(toH), true); }, delegate { RowLook(g); });
                                rowLooks += rowUnder - under0;
                                // res: looks, flash looks, first flash at ms, ms until it showed b, the odd colour
                                looks += res[0];
                                flashes += res[1];
                                if (res[3] < 0) missed++;
                                worst = Math.Max(worst, res[3]);
                                if (res[1] > 0) notes.Add((toH == edge ? "to Edge" : "to the plain window") + ": " + res[1] + " odd looks from " + res[2] + " ms, like #" + res[4].ToString("x6"));
                            }
                        if (snap && !dark)
                        {
                            // For comparison: without keeping the row on top, does the check above notice it going under?
                            int c1 = m.RowCovered;
                            m.RowOnTop = false;
                            int u1 = rowUnder;
                            try
                            {
                                for (int k = 0; k < 2; k++)
                                {
                                    m.Activate(g, g.Current.H == edge ? g.IndexOf(win) : g.IndexOf(edge), true);
                                    var swc = Stopwatch.StartNew();
                                    while (swc.ElapsedMilliseconds < 1200) { Application.DoEvents(); RowLook(g); Thread.Sleep(3); }
                                }
                            }
                            finally { m.RowOnTop = true; }
                            Program.Log("test: flash test: without keeping the row on top it went under the window in " + (m.RowCovered - c1) + " of 2 switches, and was seen under it in " + (rowUnder - u1) + " looks");
                            covered0 += m.RowCovered - c1;
                        }
                        Program.Log("test: flash test (" + mode + (snap ? (really ? ", snapped by Windows" : ", placed like a snapped window") : "") + "): " + flashes + " flash looks in " + looks
                            + ", slowest switch " + worst + " ms, staged " + m.StagedSwitches + ", timeouts " + m.StageTimeouts + (notes.Count > 0 ? "; " + string.Join("; ", notes.ToArray()) : ""));
                        Check(missed == 0, "flash test (" + mode + "): every switch shows the new tab");
                        Check(m.RowCovered == covered0 && rowLooks == 0, "flash test (" + mode + "): the tab row stays on top of the window during every switch (covered " + (m.RowCovered - covered0) + " times, seen under it " + rowLooks + " times)");
                        Check(flashes == 0, "flash test (" + mode + "): switching between a Chromium tab and another tab never flashes");
                        Check(W.SeeThrough.Count == 0 && (W.ExStyle(edge) & N.WS_EX_TRANSPARENT) == 0 && (W.ExStyle(win) & N.WS_EX_TRANSPARENT) == 0,
                            "flash test (" + mode + "): no window is left marked see-through after switching");
                        m.Ungroup(g);
                        Pump(300);
                        // Edge is closed completely between rounds: a new window asked of an Edge that's still shutting
                        // down after its last window closed never opens. Closed, not ended by force: after that, Edge
                        // opens with a white "Restore pages?" bubble over its page.
                        try { N.PostMessage(edge, 0x0010, IntPtr.Zero, IntPtr.Zero); } catch { } // WM_CLOSE
                        WaitEdgeGone();
                        try { if (!pp.HasExited) { pp.Kill(); pp.WaitForExit(3000); } } catch { }
                        Pump(800);
                    }
                if (!edgeSeen) Program.Log("test: flash test: no Edge on this machine, skipped");
            }
            catch (Exception ex) { Check(false, "flash test: " + ex.Message); }
            finally
            {
                m.S.Theme = "Auto";
                KillRecentEdge();
                foreach (var p in started) try { if (!p.HasExited) p.Kill(); } catch { }
                Pump(500);
            }
        }

        // Looks at the screen area over and over while "go" switches tabs and for 1.5 s after. Each look checks 12
        // points: all must be colour a (before) or colour b (after). Returns looks, odd looks, first odd look (ms),
        // when b first showed everywhere (ms, -1 never), and the first odd colour seen.
        // One look at whether group g's tab row is above its window right now (counted in rowUnder if not).
        static int rowUnder;
        static void RowLook(Group g)
        {
            var st = g.Strip; var cur = g.Current;
            if (st == null || !st.IsUp || cur == null || !N.IsWindowVisible(st.Handle) || !N.IsWindowVisible(cur.H)) return;
            if (!W.Above(st.Handle, cur.H)) rowUnder++;
        }

        static int[] WatchSwitch(Rectangle area, Color a, Color b, Action go, Action each)
        {
            int looks = 0, odd = 0, firstOdd = -1, shownAt = -1, oddColor = 0;
            using (var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
            using (var gp = Graphics.FromImage(bmp))
            {
                var sw = Stopwatch.StartNew();
                go();
                while (sw.ElapsedMilliseconds < 1500)
                {
                    Application.DoEvents();
                    gp.CopyFromScreen(area.Location, Point.Empty, area.Size);
                    if (each != null) each();
                    looks++;
                    int na = 0, nb = 0, other = -1;
                    for (int y = 0; y < 3; y++)
                        for (int x = 0; x < 4; x++)
                        {
                            var c = bmp.GetPixel(area.Width * (2 * x + 1) / 8, area.Height * (2 * y + 1) / 6);
                            if (ColorNear(c, a)) na++;
                            else if (ColorNear(c, b)) nb++;
                            else if (other < 0) other = c.ToArgb() & 0xFFFFFF;
                        }
                    if (other >= 0) { odd++; if (firstOdd < 0) { firstOdd = (int)sw.ElapsedMilliseconds; oddColor = other; } }
                    else if (nb == 12 && shownAt < 0) shownAt = (int)sw.ElapsedMilliseconds;
                    Thread.Sleep(2);
                }
            }
            return new[] { looks, odd, firstOdd, shownAt, oddColor };
        }
        static void WaitEdgeGone()
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 15000)
            {
                bool any = false;
                try { foreach (var p in Process.GetProcessesByName("msedge")) { try { if (p.StartTime > DateTime.Now.AddMinutes(-15)) any = true; } catch { } } } catch { }
                if (!any) { Pump(300); return; }
                Pump(200);
            }
            Program.Log("test: Edge didn't close by itself within 15 s, ended it");
            KillRecentEdge();
        }

        static void KillRecentEdge()
        {
            var ps = new List<Process>();
            try { foreach (var p in Process.GetProcessesByName("msedge")) { try { if (p.StartTime > DateTime.Now.AddMinutes(-15)) { p.Kill(); ps.Add(p); } } catch { } } } catch { }
            foreach (var p in ps) try { p.WaitForExit(5000); } catch { }
            Pump(500);
        }
        static bool ColorNear(Color c, Color want) { return Math.Abs(c.R - want.R) <= 14 && Math.Abs(c.G - want.G) <= 14 && Math.Abs(c.B - want.B) <= 14; }

        static int Finish(string dir, List<Process> procs, Manager m)
        {
            try { if (m != null) { m.ShowAll(false); m.Dispose(); } } catch { }
            foreach (var p in procs) try { if (!p.HasExited) p.Kill(); } catch { }
            report.AppendLine(failures == 0 ? "All checks passed." : failures + " check(s) failed.");
            try { File.WriteAllText(Path.Combine(dir, "selftest.txt"), report.ToString()); } catch { }
            return failures == 0 ? 0 : 1;
        }
    }

    // ======================================================================
    // Start-up
    // ======================================================================

    static class Program
    {
        static string logPath;
        static Manager manager;
        public static volatile bool Stopping; // set once a stop was asked for, so the exit below isn't logged as unexpected

        public static string DataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowTabs"); }
        }

        public static void SetLog(string path) { logPath = path; }

        static readonly Dictionary<string, string> appNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static string AppName(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return "App";
            string name;
            if (appNames.TryGetValue(exe, out name)) return name;
            name = Path.GetFileNameWithoutExtension(exe);
            try
            {
                var vi = FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrEmpty(vi.FileDescription) && vi.FileDescription.Trim().Length > 0 && vi.FileDescription.Length <= 40) name = vi.FileDescription.Trim();
            }
            catch { }
            appNames[exe] = name;
            return name;
        }

        static void EnableDpi()
        {
            try { if (N.SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
            try { N.SetProcessDPIAware(); } catch { }
        }

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        internal static bool Send(string cmd, uint timeout) { return Ask(cmd, timeout) != 0; }

        // Passes a command to the running copy: 0 if it couldn't, 1 if done, 2 if it found what was asked about.
        internal static int Ask(string cmd, uint timeout)
        {
            IntPtr host = N.FindWindow(null, Host.Title);
            if (host == IntPtr.Zero) return 0;
            IntPtr text = Marshal.StringToHGlobalUni(cmd);
            IntPtr block = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(N.COPYDATASTRUCT)));
            try
            {
                var cds = new N.COPYDATASTRUCT();
                cds.dwData = IntPtr.Zero;
                cds.cbData = (cmd.Length + 1) * 2;
                cds.lpData = text;
                Marshal.StructureToPtr(cds, block, false);
                IntPtr res;
                if (N.SendMessageTimeout(host, N.WM_COPYDATA, IntPtr.Zero, block, 2, timeout, out res) == IntPtr.Zero) return 0;
                return res.ToInt32() == 2 ? 2 : 1;
            }
            finally { Marshal.FreeHGlobal(block); Marshal.FreeHGlobal(text); }
        }

        [STAThread]
        static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (first == "--testwindow") { Application.EnableVisualStyles(); TestWindow.Run(args); return 0; }
            EnableDpi();
            string dir = DataDir;

            if (first == "--selftest")
            {
                Application.EnableVisualStyles();
                SelfTest.Only = args.Length > 2 ? args[2].ToLowerInvariant() : "";
                return SelfTest.Run(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "WindowTabsTest"));
            }
            if (first == "--exit")
            {
                Send("exit", 8000);
                for (int i = 0; i < 40 && N.FindWindow(null, Host.Title) != IntPtr.Zero; i++) Thread.Sleep(100);
                return 0;
            }
            if (first == "--rescue")
            {
                if (N.FindWindow(null, Host.Title) == IntPtr.Zero) { SetLog(Path.Combine(dir, "log.txt")); Manager.Rescue(Path.Combine(dir, "state.ini")); }
                return 0;
            }
            if (first == "--open") return Send("open\t" + (args.Length > 1 ? args[1] : ""), 15000) ? 0 : 1;
            if (first == "--ungroup-all") return Send("ungroupall", 8000) ? 0 : 1;
            if (first == "--jumpdump") return AppJumps.DumpAll(args.Length > 1 ? args[1] : Path.Combine(dir, "jumpdump.txt"));
            if (first == "--jump")
            {
                // A Store app's item in a group's taskbar menu: start that app with the item's arguments.
                try { AllowSetForegroundWindow(-1); } catch { }
                SetLog(Path.Combine(dir, "log.txt"));
                return args.Length > 1 ? AppJumps.Run(args[1], args.Length > 2 ? args[2] : "") : 1;
            }
            if (first == "--group")
            {
                // From a group's taskbar menu: Windows let this copy come to the front, so pass that on to the running one.
                try { AllowSetForegroundWindow(-1); } catch { }
                var parts = new List<string>();
                for (int i = 1; i < args.Length; i++) parts.Add(args[i]);
                return Send("group\t" + string.Join("\t", parts.ToArray()), 8000) ? 0 : 1;
            }

            bool created;
            var mutex = new Mutex(true, "Local\\WindowTabs", out created);
            if (!created) return 0;
            try { Directory.CreateDirectory(dir); } catch { }
            logPath = Path.Combine(dir, "log.txt");
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log("Error: " + e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Log("Fatal: " + e.ExceptionObject);
                try { if (manager != null) manager.ShowAll(false); } catch { }
            };
            // Leaving any other way than being told to stop is written down, so a copy that went away leaves a time and
            // a reason in the log. (Only being ended from outside, as Task Manager does, leaves nothing; the toolkit then
            // notes when it noticed and starts it again.)
            AppDomain.CurrentDomain.ProcessExit += delegate
            {
                if (!Stopping) Log("Leaving without being told to stop (exit code " + Environment.ExitCode + ").");
            };
            Microsoft.Win32.SystemEvents.SessionEnding += delegate(object s, Microsoft.Win32.SessionEndingEventArgs e)
            {
                Stopping = true;
                Log("Windows is " + (e.Reason == Microsoft.Win32.SessionEndReasons.SystemShutdown ? "shutting down" : "signing out") + ".");
            };
            Log("Started" + (Environment.Is64BitProcess ? "" : " (32-bit)") + ", process " + System.Diagnostics.Process.GetCurrentProcess().Id + ".");
            try
            {
                manager = new Manager(dir);
                manager.Start(true);
                ShiftTip.Schedule(manager);
                Application.Run();
            }
            catch (Exception ex)
            {
                Log("Error: " + ex);
                try { if (manager != null) manager.ShowAll(false); } catch { }
                return 1;
            }
            finally { GC.KeepAlive(mutex); }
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
                    if (fi.Exists && fi.Length > 256 * 1024) { File.Delete(logPath + ".old"); File.Move(logPath, logPath + ".old"); }
                    File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
