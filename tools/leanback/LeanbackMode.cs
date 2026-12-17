// Leanback Mode for Windows  (part of Oyster Toolkit)
// Watches for a game controller: Xbox-style (XInput) pads, plus PlayStation, Switch Pro, 8BitDo and
// generic Bluetooth / 2.4 GHz pads that Windows lists as "HID-compliant game controller".
// Controller on  -> "Leanback mode": bigger Windows scaling on one screen + bigger mouse pointer.
//                    Which screen is up to you (Screen= in settings.ini): your main display, or say the TV.
//                    Other screens are left alone, and the pointer jumps to the Leanback screen.
// Controller off -> back to your normal scaling and pointer size ("desktop mode").
// If the controller only fell asleep (it went off by itself after sitting idle), Leanback mode stays on;
// switching the controller off yourself goes back to desktop mode. See StayInLeanbackWhenAsleep.
// (Internally and in settings.ini, Leanback mode is still called "TV", e.g. TvScale and Mode=TV.)
//
// The switch is hidden behind a frosted overlay:
//   1. blur in (vsync-paced fade)            2. switch scaling + pointer behind it
//   3. wait until the screen stops changing  4. dissolve to a blurred snapshot of the NEW layout
//   5. fade that away into the sharp new layout (a soft "focus pull", no layout jumping)
// The overlay hides the pointer, stays above the taskbar, and is excluded from its own screen captures.
//
// Settings: %LOCALAPPDATA%\LeanbackMode\settings.ini (edit from the tray menu; changes apply live).
//
// Build (no SDK needed, uses the C# compiler that ships with Windows):
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+
//     /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:..\LeanbackMode.exe LeanbackMode.cs
//   (Install.ps1 builds it twice: first plain to draw the icon with --make-icon, then with /win32icon so
//   the Start menu, Windows search and Task Manager show the controller instead of a blank program icon.)
// Management options (used by uninstall.ps1):
//   --make-icon <file.ico>  write the app icon (the controller from the toolkit's icon set), then exit
//   --exit     ask the running copy to close (it switches back to desktop mode first), wait for it, then exit
//   --reset    set display scaling and pointer size back to NormalScale / NormalPointerSize right away
// Test options:
//   --render-backdrop <file.png> [tv|desktop]   save what the overlay looks like, then exit
//   --preview [tv|desktop]                      play the transition without changing any settings, then exit
//   --capture-test <file.txt>                   check that screen captures skip the overlay, then exit
//   --layer-test <layout.amgp> <out.txt> [combo...]  write which button the layout holds for the controller layer
//   --render-menu <file.png> [items] [light]    save a picture of the quick menu, then exit
//   --list-audio <out.txt>                      list sound outputs and HDR support, then exit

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
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace LeanbackMode
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length >= 2 && args[0] == "--make-icon")
            {
                OysterGlyphs.WriteIco(args[1], delegate(int size) { return OysterGlyphs.Draw("leanback", size, null, false); });
                return;
            }
            if (args.Length >= 1 && args[0] == "--exit")
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting(TrayApp.ExitEventName, out ev))
                {
                    using (ev) ev.Set();
                    int me = Process.GetCurrentProcess().Id;
                    var sw = Stopwatch.StartNew();
                    while (sw.Elapsed.TotalSeconds < 20)
                    {
                        bool running = false;
                        foreach (var p in Process.GetProcessesByName("LeanbackMode")) { if (p.Id != me) running = true; p.Dispose(); }
                        if (!running) break;
                        Thread.Sleep(200);
                    }
                }
                return;
            }
            if (args.Length >= 1 && args[0] == "--reset")
            {
                var s = File.Exists(Settings.FilePath) ? Settings.Load() : new Settings();
                DisplayScale.ScreenName = s.ScreenName;
                DisplayScale.Set(s.NormalScale);
                PointerSize.Set(s.NormalPointerSize);
                return;
            }
            if (args.Length >= 3 && args[0] == "--layer-test")
            {
                // Which button the layout holds for the controller layer, and how LayerTap combos are read.
                var sb = new StringBuilder();
                sb.AppendLine("layer=" + (Layer.FindButton(args[1]) ?? "none"));
                for (int i = 3; i < args.Length; i++)
                {
                    var names = new List<string>();
                    foreach (var t in Inject.Parse(args[i])) { Keys k; names.Add(Enum.TryParse(t, true, out k) ? k.ToString() : t); }
                    sb.AppendLine("tap " + args[i] + "=" + string.Join(",", names));
                }
                File.WriteAllText(args[2], sb.ToString());
                return;
            }
            if (args.Length >= 2 && args[0] == "--render-backdrop")
            {
                bool tv = !(args.Length >= 3 && args[2] == "desktop");
                Rectangle b = DisplayScale.TargetBounds(), ind;
                using (var small = Visuals.CaptureSmall(b))
                using (var bg = Visuals.MakeBackdrop(small, b.Size, tv, "preview", out ind))
                {
                    using (var g = Graphics.FromImage(bg)) Visuals.DrawIndicator(g, ind, 0.35, false);
                    bg.Save(args[1], ImageFormat.Png);
                }
                return;
            }
            if (args.Length >= 2 && args[0] == "--capture-test")
            {
                Rectangle b = Screen.PrimaryScreen.Bounds;
                using (var before = Visuals.CaptureSmall(b))
                using (var red = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(red)) g.Clear(Color.Red);
                    var v = new Veil(red, b, Rectangle.Empty);
                    v.Show(); v.Refresh(); v.SetAlpha(110);
                    for (int i = 0; i < 3; i++) Native.DwmFlush();
                    Thread.Sleep(30);
                    double d;
                    using (var after = Visuals.CaptureSmall(b)) d = Visuals.Diff(before, after);
                    v.Close();
                    File.WriteAllText(args[1], "diff=" + d.ToString("0.00", CultureInfo.InvariantCulture));
                }
                return;
            }
            if (args.Length >= 3 && args[0] == "--check-game")
            {
                // --check-game <out.txt> <exe path> [<exe path> ...]
                var det = new GameDetector();
                det.Configure(Settings.Load());
                var sb = new StringBuilder();
                for (int i = 2; i < args.Length; i++)
                    sb.AppendLine((det.IsGamePath(args[i]) ? "GAME      " : "not game  ") + args[i]);
                File.WriteAllText(args[1], sb.ToString());
                return;
            }
            if (args.Length >= 2 && args[0] == "--render-menu")
            {
                // --render-menu <file.png> [items] [light]: save what the quick menu looks like (1920 x 1080), then exit
                var items = TrayApp.MenuLayout(args.Length >= 3 && args[2].Length > 0 ? args[2] : Settings.DefaultMenuItems, true);
                QuickMenu.RenderTo(args[1], items, new Size(1920, 1080), 1, !(args.Length >= 4 && args[3] == "light"));
                return;
            }
            if (args.Length >= 2 && args[0] == "--list-audio")
            {
                // --list-audio <out.txt>: the sound outputs, the default one, the volume and HDR on each screen, then exit
                var sb = new StringBuilder();
                try
                {
                    string def = Sound.DefaultId();
                    foreach (var d in Sound.Outputs()) sb.AppendLine((d.Id == def ? "* " : "  ") + d.Name + "  " + d.Id);
                    sb.AppendLine("volume=" + Sound.GetVolume().ToString("0.00", CultureInfo.InvariantCulture) + " muted=" + Sound.GetMute());
                }
                catch (Exception ex) { sb.AppendLine("sound: " + ex.GetType().Name + ": " + ex.Message); }
                foreach (var sc in Screens.List()) sb.AppendLine("screen " + sc.Name + " hdr=" + Hdr.State(sc.Device));
                File.WriteAllText(args[1], sb.ToString());
                return;
            }
            if (args.Length >= 1 && args[0] == "--preview")
            {
                bool tv = !(args.Length >= 2 && args[1] == "desktop");
                var t = new Transition(tv, "preview", delegate { Thread.Sleep(1200); return null; }, Settings.Load());
                t.Finished += delegate { Application.ExitThread(); };
                t.Start();
                Application.Run();
                return;
            }

            if (args.Length >= 1 && args[0] == "--open")
            {
                // From the Start menu: bring the controller mouse back if it was quit, then run Leanback Mode as usual.
                try { var st = Settings.Load(); if (!MouseMapper.IsRunning() && !MouseMapper.TurnedOff()) MouseMapper.Start(st); } catch { }
            }
            bool created;
            using (var mutex = new Mutex(true, "Local\\LeanbackMode_SingleInstance", out created))
            {
                if (!created) return; // already running
                Application.Run(new TrayApp());
            }
        }
    }

    // ---------------------------------------------------------------- native helpers

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        // How long since any keyboard, mouse or controller-as-mouse input (AntiMicroX types and clicks for the controller).
        public static TimeSpan SinceLastInput()
        {
            var li = new LASTINPUTINFO();
            li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref li)) return TimeSpan.Zero;
            return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - li.dwTime));
        }

        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern bool StretchBlt(IntPtr dst, int xd, int yd, int wd, int hd, IntPtr src, int xs, int ys, int ws, int hs, uint rop);
        [DllImport("gdi32.dll")] public static extern int SetStretchBltMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")] public static extern bool SetBrushOrgEx(IntPtr hdc, int x, int y, IntPtr prev);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr SetCursor(IntPtr cursor);
        [DllImport("user32.dll")] public static extern bool SendNotifyMessage(IntPtr hwnd, uint msg, UIntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint p);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint p);
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);

        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public MOUSEINPUT mi; }

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;

        // A zero-distance mouse move: makes Windows re-evaluate which cursor to show, without moving it.
        public static void NudgeCursor()
        {
            try
            {
                var inp = new INPUT[1];
                inp[0].type = 0; inp[0].mi.dwFlags = 0x0001; // MOUSEEVENTF_MOVE, dx = dy = 0
                SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
            }
            catch { }
        }

        // Wait for the next frame the compositor presents (falls back to a short sleep).
        public static void WaitFrame()
        {
            var sw = Stopwatch.StartNew();
            try { DwmFlush(); } catch { }
            if (sw.Elapsed.TotalMilliseconds < 2) Thread.Sleep(4);
        }
    }

    // ---------------------------------------------------------------- settings

    class Settings
    {
        public int TvScale = 150;
        public int NormalScale = 100;
        public int TvPointerSize = 48;
        public int NormalPointerSize = 32;
        public double SwitchOnDelaySeconds = 0.5;
        public double SwitchOffDelaySeconds = 1;
        public bool SmoothTransition = true;
        public int FadeInMs = 250;
        public int SettleMinMs = 600;
        public int SettleMaxMs = 4500;
        public int CrossfadeMs = 220;
        public int FadeOutMs = 420;
        public string Mode = "Auto"; // Auto | TV | Normal
        public string ScreenName = Screens.Main; // which screen gets bigger: Main, or a screen's name ("LG TV SSCR2")
        public bool MovePointerToScreen = true;  // bring the pointer to that screen when Leanback mode starts
        public string Hotkey = "Ctrl+Alt+T";
        public bool PauseMouseInGames = true;
        public bool FixGameScaling = true;
        public double ResumeAfterGameSeconds = 2;
        public string GameFolders = @"C:\Games";
        public string NotGames = "";
        public string PauseForApps = DefaultPauseForApps;  // always pause for these: emulators and the like
        public const string DefaultPauseForApps = "yuzu.exe;suyu.exe;sudachi.exe;citron.exe;eden.exe;torzu.exe;Ryujinx*.exe;cemu.exe;Dolphin.exe;" +
            "retroarch.exe;pcsx2*.exe;rpcs3.exe;duckstation*.exe;PPSSPP*.exe;xemu.exe;xenia*.exe;citra*.exe;lime3ds*.exe;azahar*.exe;" +
            "melonDS.exe;mGBA.exe;flycast.exe;redream.exe;Vita3K.exe;shadPS4.exe;Project64.exe;snes9x*.exe;Mesen*.exe;ares.exe;bsnes.exe";
        public bool PauseForLaunchedGames = true;          // anything a game launcher starts counts as a game
        public string GameLaunchers = DefaultGameLaunchers;
        public const string DefaultGameLaunchers = "Playnite.DesktopApp.exe;Playnite.FullscreenApp.exe;LaunchBox.exe;BigBox.exe;" +
            "EmulationStation.exe;ES-DE.exe;pegasus-fe.exe;steam.exe;GalaxyClient.exe;EpicGamesLauncher.exe;heroic.exe";
        public bool StepAsideForApps = true;     // let controller-friendly launchers (Playnite, Kodi, Big Picture) have the controller
        public string ControllerApps = DefaultControllerApps;
        public const string DefaultControllerApps = "Playnite.FullscreenApp.exe;kodi.exe;Steam Big Picture Mode";
        public string AntiMicroXPath = @"C:\Program Files\AntiMicroX\bin\antimicrox.exe";
        public bool ShowTrayIcon = true;        // the Oyster Toolkit app turns this off and shows its own icon
        public bool StayInLeanbackWhenAsleep = true; // controller went off by itself after sitting idle -> keep Leanback mode
        public double AsleepAfterIdleMinutes = 5;     // idle this long before going off = it fell asleep
        public string LayerTap = "Space";       // what a quick tap of the layer button does (keys like Ctrl+Shift+T)
        public int VolumeSpeed = 50;            // controller layer: volume percent per second at full tilt
        public string DetectControllers = "All"; // All | XInput
        public string IgnoreControllers = "";    // VID:PID;VID:PID  (hex, as shown in the log)
        public bool QuickMenuOn = true;          // hold the Home button for the quick menu
        public string QuickMenuItems = DefaultMenuItems;
        public const string DefaultMenuItems = "Mode;Sound;Keyboard;Windows;Sleep;Close;Desktop;ControllerOff";
        // The default before 1.27. Mute made way for Controller off (X still mutes while the menu is open).
        public const string OldMenuItems = "Mode;Sound;Keyboard;Windows;Sleep;Close;Desktop;Mute";
        public string HomeTap = "";             // what a quick tap of the Home button does (like LayerTap)
        public string TvAudio = "Auto";         // sound output in Leanback mode: Auto, Off, or an output's name
        public bool TvHdr = false;              // turn HDR on for the Leanback screen in Leanback mode
        public string OpenOnLeanback = "";      // an app to open when Leanback mode starts (Steam Big Picture, Playnite...)
        public string AntiMicroXProfile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"antimicrox\profiles\controller-mouse.amgp");

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LeanbackMode"); }
        }
        public static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            if (!File.Exists(FilePath))
            {
                // First run: remember what "normal" looks like on this PC.
                DisplayScale.ScreenName = s.ScreenName;
                int cur = DisplayScale.GetCurrent();
                if (cur > 0) s.NormalScale = cur;
                if (s.TvScale <= s.NormalScale) s.TvScale = s.NormalScale + 50; // TV mode should always be bigger
                s.NormalPointerSize = PointerSize.Get();
                s.Save();
                s.ApplyToController();
                return s;
            }
            var seen = new HashSet<string>();
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                seen.Add(k);
                int i; double d;
                switch (k)
                {
                    case "tvscale": if (int.TryParse(v, out i)) s.TvScale = i; break;
                    case "normalscale": if (int.TryParse(v, out i)) s.NormalScale = i; break;
                    case "tvpointersize": if (int.TryParse(v, out i)) s.TvPointerSize = i; break;
                    case "normalpointersize": if (int.TryParse(v, out i)) s.NormalPointerSize = i; break;
                    case "switchondelayseconds": if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.SwitchOnDelaySeconds = d; break;
                    case "switchoffdelayseconds": if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.SwitchOffDelaySeconds = d; break;
                    case "smoothtransition": s.SmoothTransition = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)); break;
                    case "fadeinms": if (int.TryParse(v, out i)) s.FadeInMs = Math.Max(0, i); break;
                    case "settleminms": if (int.TryParse(v, out i)) s.SettleMinMs = Math.Max(0, i); break;
                    case "settlemaxms": if (int.TryParse(v, out i)) s.SettleMaxMs = Math.Max(0, i); break;
                    case "crossfadems": if (int.TryParse(v, out i)) s.CrossfadeMs = Math.Max(0, i); break;
                    case "fadeoutms": if (int.TryParse(v, out i)) s.FadeOutMs = Math.Max(0, i); break;
                    case "mode": s.Mode = v; break;
                    case "screen": s.ScreenName = v.Length > 0 ? v : Screens.Main; break;
                    case "movepointertoscreen": s.MovePointerToScreen = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)); break;
                    case "hotkey": s.Hotkey = v; break;
                    case "pausemouseingames": s.PauseMouseInGames = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)); break;
                    case "fixgamescaling": s.FixGameScaling = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)); break;
                    case "resumeaftergameseconds": if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.ResumeAfterGameSeconds = Math.Max(0, d); break;
                    case "gamefolders": s.GameFolders = v; break;
                    case "notgames": s.NotGames = v; break;
                    case "pauseforapps": s.PauseForApps = v; break;
                    case "pauseforlaunchedgames": s.PauseForLaunchedGames = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)); break;
                    case "gamelaunchers": s.GameLaunchers = v; break;
                    case "stepasideforapps": s.StepAsideForApps = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)); break;
                    case "controllerapps": s.ControllerApps = v; break;
                    case "showtrayicon": s.ShowTrayIcon = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)); break;
                    case "stayinleanbackwhenasleep": s.StayInLeanbackWhenAsleep = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)); break;
                    case "asleepafteridleminutes": if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.AsleepAfterIdleMinutes = Math.Max(0.5, d); break;
                    case "layertap": s.LayerTap = v; break;
                    case "volumespeed": if (int.TryParse(v, out i)) s.VolumeSpeed = Math.Max(10, Math.Min(200, i)); break;
                    case "detectcontrollers": s.DetectControllers = v.Equals("xinput", StringComparison.OrdinalIgnoreCase) ? "XInput" : "All"; break;
                    case "ignorecontrollers": s.IgnoreControllers = v; break;
                    case "quickmenu": s.QuickMenuOn = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)); break;
                    case "quickmenuitems": s.QuickMenuItems = v.Length > 0 ? v : DefaultMenuItems; break;
                    case "hometap": s.HomeTap = v; break;
                    case "tvaudio": s.TvAudio = v.Length > 0 ? v : "Off"; break;
                    case "openonleanback": s.OpenOnLeanback = v; break;
                    case "tvhdr": s.TvHdr = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("on", StringComparison.OrdinalIgnoreCase); break;
                    case "antimicroxpath": if (v.Length > 0) s.AntiMicroXPath = v; break;
                    case "antimicroxprofile": if (v.Length > 0) s.AntiMicroXProfile = v; break;
                }
            }
            bool migrated = false;
            if (s.QuickMenuItems.Replace(" ", "").Equals(OldMenuItems, StringComparison.OrdinalIgnoreCase)) { s.QuickMenuItems = DefaultMenuItems; migrated = true; }
            // Older defaults revealed the new layout before slower apps had finished redrawing at the new size.
            if (s.SettleMinMs == 250 && s.SettleMaxMs == 3000) { s.SettleMinMs = 600; s.SettleMaxMs = 4500; migrated = true; }
            if (migrated) { try { s.Save(); } catch { } }
            if (!seen.Contains("crossfadems") || !seen.Contains("pausemouseingames") || !seen.Contains("hotkey") || !seen.Contains("detectcontrollers") || !seen.Contains("stayinleanbackwhenasleep") || !seen.Contains("screen") || !seen.Contains("layertap") || !seen.Contains("quickmenu") || !seen.Contains("tvaudio")) { try { s.Save(); } catch { } } // add new options to older files
            s.ApplyToController();
            return s;
        }

        public void ApplyToController()
        {
            DisplayScale.ScreenName = ScreenName;
            Controller.AllTypes = DetectControllers != "XInput";
            var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in IgnoreControllers.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                ignored.Add(part.Trim());
            Controller.Ignored = ignored;
        }

        public void Save()
        {
            Directory.CreateDirectory(Dir);
            var sb = new StringBuilder();
            sb.AppendLine("# Leanback Mode settings. Save this file and changes apply right away.");
            sb.AppendLine("#");
            sb.AppendLine("# Which screen gets bigger in Leanback mode. Main = your main display, or a screen's name as Windows");
            sb.AppendLine("# Settings > Display shows it (log.txt lists the connected ones), e.g. Screen=LG TV SSCR2. Other screens");
            sb.AppendLine("# are never changed. If the named screen isn't connected (TV off), scaling is left alone until it is.");
            sb.AppendLine("Screen=" + ScreenName);
            sb.AppendLine("# Move the pointer onto that screen when Leanback mode starts (only if it's on another screen).");
            sb.AppendLine("MovePointerToScreen=" + (MovePointerToScreen ? "true" : "false"));
            sb.AppendLine("#");
            sb.AppendLine("# Display scaling of that screen in percent. Windows allows 100, 125, 150, 175, 200, 225 on most screens.");
            sb.AppendLine("TvScale=" + TvScale);
            sb.AppendLine("NormalScale=" + NormalScale);
            sb.AppendLine("#");
            sb.AppendLine("# Mouse pointer size: 32 is the Windows default, up to 256. (Windows also scales it with the display.)");
            sb.AppendLine("TvPointerSize=" + TvPointerSize);
            sb.AppendLine("NormalPointerSize=" + NormalPointerSize);
            sb.AppendLine("#");
            sb.AppendLine("# Which controllers count. All = Xbox-style (XInput) plus PlayStation, Switch Pro and other Bluetooth / 2.4 GHz");
            sb.AppendLine("# game controllers. XInput = only Xbox-style ones. If something that isn't a controller keeps Leanback mode on, the log");
            sb.AppendLine("# (log.txt in this folder) names it with an ID like 054C:0CE6: add that to IgnoreControllers (separate with ;).");
            sb.AppendLine("DetectControllers=" + DetectControllers);
            sb.AppendLine("IgnoreControllers=" + IgnoreControllers);
            sb.AppendLine("#");
            sb.AppendLine("# How long the controller must stay on / off before switching (avoids flicker on brief signal drops).");
            sb.AppendLine("SwitchOnDelaySeconds=" + SwitchOnDelaySeconds.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("SwitchOffDelaySeconds=" + SwitchOffDelaySeconds.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("#");
            sb.AppendLine("# Controllers switch themselves off after sitting idle for a while. Windows can't tell that apart from you");
            sb.AppendLine("# switching it off, so Leanback Mode looks at what happened just before: if nothing on the controller was");
            sb.AppendLine("# touched for AsleepAfterIdleMinutes, it fell asleep and Leanback mode stays on (until the controller next");
            sb.AppendLine("# turns on and off, or you use the shortcut). Holding the Home / Xbox button to switch it off always counts as");
            sb.AppendLine("# you switching it off (Xbox-style controllers only). StayInLeanbackWhenAsleep=false: always go back to desktop.");
            sb.AppendLine("StayInLeanbackWhenAsleep=" + (StayInLeanbackWhenAsleep ? "true" : "false"));
            sb.AppendLine("AsleepAfterIdleMinutes=" + AsleepAfterIdleMinutes.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("#");
            sb.AppendLine("# Controller layer (Xbox-style controllers). Hold LT (or the button your controller layout holds for its");
            sb.AppendLine("# second set) and tilt the right stick: up / down changes the volume, the further the faster (VolumeSpeed =");
            sb.AppendLine("# percent per second at full tilt); left / right flips through open windows, and letting go picks one.");
            sb.AppendLine("# A quick tap of the button presses LayerTap instead: a key or combo such as Space, Ctrl+Shift+T, MediaPlayPause,");
            sb.AppendLine("# BrowserBack or LeftClick (Windows Forms key names), or Run:C:\\path\\to\\app.exe to open an app.");
            sb.AppendLine("LayerTap=" + LayerTap);
            sb.AppendLine("VolumeSpeed=" + VolumeSpeed);
            sb.AppendLine("#");
            sb.AppendLine("# Quick menu: hold the Home / Xbox button for a round menu (Xbox-style controllers). Point the left stick or the");
            sb.AppendLine("# D-pad at an item and press A; the right stick changes the volume, X mutes, Y opens these settings, B or Home closes it.");
            sb.AppendLine("# QuickMenuItems: up to 8, clockwise from the top, separated by ;. Mode (Leanback / desktop mode), Sound (next");
            sb.AppendLine("# sound output), Keyboard (touch keyboard), Windows (task view), Sleep, Close (close the app in front), Desktop");
            sb.AppendLine("# (show the desktop), ControllerOff (switch the controller off), Mute, Screenshot, Lock, Run:C:\\path\\to\\app.exe,");
            sb.AppendLine("# Keys:Ctrl+Shift+T. Each can add |icon|#RRGGBB for its own icon and color (the toolkit app's settings set these).");
            sb.AppendLine("QuickMenu=" + (QuickMenuOn ? "true" : "false"));
            sb.AppendLine("QuickMenuItems=" + QuickMenuItems);
            sb.AppendLine("# A quick tap of the Home button: keys like LayerTap, or Run:C:\\path\\to\\app.exe. Empty = nothing.");
            sb.AppendLine("# With the quick menu on, an app set for Home in the controller layout moves here, so holding Home doesn't open it.");
            sb.AppendLine("HomeTap=" + HomeTap);
            sb.AppendLine("#");
            sb.AppendLine("# Sound in Leanback mode. Auto = the Leanback screen's own speakers (a TV over HDMI) when Screen= names a screen");
            sb.AppendLine("# other than the main display; Off = leave sound alone; or an output's name as Windows shows it (part is enough,");
            sb.AppendLine("# e.g. TvAudio=LG TV). Going back to desktop mode puts back the output you had before.");
            sb.AppendLine("TvAudio=" + TvAudio);
            sb.AppendLine("# Turn HDR on for the Leanback screen in Leanback mode, and off again afterwards (screens that support HDR).");
            sb.AppendLine("TvHdr=" + (TvHdr ? "true" : "false"));
            sb.AppendLine("# Open an app when Leanback mode starts, unless it's already running, e.g. a launcher like Playnite or Kodi.");
            sb.AppendLine("# Full path to the .exe, or steam://open/bigpicture for Steam Big Picture. Empty = nothing.");
            sb.AppendLine("OpenOnLeanback=" + OpenOnLeanback);
            sb.AppendLine("#");
            sb.AppendLine("# Transition (milliseconds). SmoothTransition=false switches instantly with no overlay.");
            sb.AppendLine("#   FadeInMs     blur in");
            sb.AppendLine("#   SettleMinMs  after switching, reveal once the screen has stopped changing (at least this long)...");
            sb.AppendLine("#   SettleMaxMs  ...but never wait longer than this");
            sb.AppendLine("#   CrossfadeMs  dissolve from the old blurred layout to the new blurred layout");
            sb.AppendLine("#   FadeOutMs    un-blur into the new layout");
            sb.AppendLine("SmoothTransition=" + (SmoothTransition ? "true" : "false"));
            sb.AppendLine("FadeInMs=" + FadeInMs);
            sb.AppendLine("SettleMinMs=" + SettleMinMs);
            sb.AppendLine("SettleMaxMs=" + SettleMaxMs);
            sb.AppendLine("CrossfadeMs=" + CrossfadeMs);
            sb.AppendLine("FadeOutMs=" + FadeOutMs);
            sb.AppendLine("#");
            sb.AppendLine("# Auto = follow the controller, TV = always Leanback mode, Normal = always desktop mode (also set from the tray menu).");
            sb.AppendLine("Mode=" + Mode);
            sb.AppendLine("#");
            sb.AppendLine("# Keyboard shortcut that switches between Leanback and desktop mode from anywhere (Ctrl/Alt/Shift/Win + a key).");
            sb.AppendLine("# In automatic mode the switch lasts until the controller next turns on (-> Leanback) or off (-> desktop).");
            sb.AppendLine("Hotkey=" + Hotkey);
            sb.AppendLine("#");
            sb.AppendLine("# Pause the controller mouse (AntiMicroX) while a game is the window in front, so the game gets the controller.");
            sb.AppendLine("# A game = anything run from Steam/Epic/Xbox/GOG/EA/Ubisoft/Riot/Rockstar game folders, a folder in GameFolders,");
            sb.AppendLine("# a game Windows Game Bar has recognised, anything running full screen the way games do (exclusive full screen),");
            sb.AppendLine("# an app in PauseForApps, or (with PauseForLaunchedGames) anything started from a launcher in GameLaunchers,");
            sb.AppendLine("# like an emulator Playnite opens. NotGames lists exe names to never treat as games.");
            sb.AppendLine("# PauseForApps: exe names (* matches anything, e.g. Ryujinx*.exe) or words from the window title, separated by ;");
            sb.AppendLine("# Separate multiple entries with ;   e.g.  GameFolders=C:\\Games;D:\\Emulators   NotGames=someapp.exe");
            sb.AppendLine("PauseMouseInGames=" + (PauseMouseInGames ? "true" : "false"));
            sb.AppendLine("ResumeAfterGameSeconds=" + ResumeAfterGameSeconds.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("GameFolders=" + GameFolders);
            sb.AppendLine("NotGames=" + NotGames);
            sb.AppendLine("PauseForApps=" + PauseForApps);
            sb.AppendLine("PauseForLaunchedGames=" + (PauseForLaunchedGames ? "true" : "false"));
            sb.AppendLine("GameLaunchers=" + GameLaunchers);
            sb.AppendLine("#");
            sb.AppendLine("# Games that don't handle Windows scaling look zoomed in and blurry if they start while Leanback mode has");
            sb.AppendLine("# scaling up. FixGameScaling=true sets each game's \"Override high DPI scaling: Application\" option the first");
            sb.AppendLine("# time it is seen in front, so it gets the screen's real resolution from its next launch on.");
            sb.AppendLine("FixGameScaling=" + (FixGameScaling ? "true" : "false"));
            sb.AppendLine("#");
            sb.AppendLine("# Also step aside while an app with its own controller navigation is in front. ControllerApps lists exe names");
            sb.AppendLine("# (ending in .exe) or words from the window title, separated by ;. Press the Home button to take the controller back.");
            sb.AppendLine("StepAsideForApps=" + (StepAsideForApps ? "true" : "false"));
            sb.AppendLine("ControllerApps=" + ControllerApps);
            sb.AppendLine("#");
            sb.AppendLine("# Show Leanback Mode's own tray icon. The Oyster Toolkit app sets this to false while it runs.");
            sb.AppendLine("ShowTrayIcon=" + (ShowTrayIcon ? "true" : "false"));
            sb.AppendLine("AntiMicroXPath=" + AntiMicroXPath);
            sb.AppendLine("AntiMicroXProfile=" + AntiMicroXProfile);
            // Keep lines other apps added (the toolkit app keeps a few of its own here, like LayerButton).
            try
            {
                if (File.Exists(FilePath))
                {
                    var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var line in sb.ToString().Split('\n'))
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0 && !line.StartsWith("#")) written.Add(line.Substring(0, eq).Trim());
                    }
                    var extra = new StringBuilder();
                    foreach (var raw in File.ReadAllLines(FilePath))
                    {
                        string line = raw.Trim();
                        int eq = line.IndexOf('=');
                        if (line.StartsWith("#") || line.StartsWith(";") || eq <= 0) continue;
                        if (!written.Contains(line.Substring(0, eq).Trim())) extra.AppendLine(line);
                    }
                    if (extra.Length > 0) sb.AppendLine("#").AppendLine("# Kept from other apps").Append(extra.ToString());
                }
            }
            catch { }
            File.WriteAllText(FilePath, sb.ToString());
        }
    }

    static class Log
    {
        static readonly object gate = new object();
        public static void Write(string msg)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Settings.Dir);
                    string p = Path.Combine(Settings.Dir, "log.txt");
                    if (File.Exists(p) && new FileInfo(p).Length > 200 * 1024) File.Delete(p);
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + msg + Environment.NewLine);
                }
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- controller detection

    static class Controller
    {
        // 1) XInput: Xbox controllers and pads in "X-input" mode (most 8BitDo pads and dongles, many generic ones).
        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_STATE { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
        [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index, out XINPUT_STATE state);
        // Undocumented export #100 also reports the Home / Xbox (guide) button. Used only to notice it being held
        // to switch the controller off; falls back to the normal call if it's missing.
        [DllImport("xinput1_4.dll", EntryPoint = "#100")] static extern uint XInputGetStateEx(uint index, out XINPUT_STATE state);
        static volatile bool exMissing;
        public const ushort GUIDE = 0x0400;
        // Undocumented export #103 switches a wireless Xbox-style controller off, the same as holding its Home button.
        [DllImport("xinput1_4.dll", EntryPoint = "#103")] static extern uint XInputPowerOffController(uint index);

        // Switches off every connected Xbox-style controller that Windows can switch off. Returns how many went off.
        // Counts as switching it off by hand (not falling asleep), so Leanback mode goes back to desktop mode.
        public static int PowerOff()
        {
            int done = 0;
            for (uint i = 0; i < 4; i++)
            {
                XINPUT_STATE s;
                try
                {
                    if (ReadXInput(i, out s) != 0) continue;
                    LastGuide = DateTime.Now;
                    if (XInputPowerOffController(i) == 0) done++;
                }
                catch (EntryPointNotFoundException) { return done; }
                catch { }
            }
            return done;
        }

        // When a controller was last used (button, trigger or stick), and when its Home button was last pressed.
        // Lets the app tell "fell asleep after sitting idle" apart from "switched off by hand".
        public static DateTime LastActivity = DateTime.Now, LastGuide = DateTime.MinValue;
        public static bool SawXInput;   // activity above came from an XInput pad (HID pads fall back to system input time)
        static readonly XINPUT_STATE[] prev = new XINPUT_STATE[4];
        static readonly bool[] hadPrev = new bool[4];

        public static bool AnyXInput()
        {
            for (uint i = 0; i < 4; i++)
            {
                XINPUT_STATE s;
                try { if (ReadXInput(i, out s) == 0) return true; } catch { }
            }
            return false;
        }

        public static uint ReadXInput(uint i, out XINPUT_STATE s)
        {
            if (!exMissing)
            {
                try { return XInputGetStateEx(i, out s); }
                catch (EntryPointNotFoundException) { exMissing = true; }
            }
            return XInputGetState(i, out s);
        }

        static bool Moved(short a, short b) { return Math.Abs(a - b) > 2500 && (Math.Abs((int)a) > 7000 || Math.Abs((int)b) > 7000); }

        static void Track(uint i, XINPUT_STATE s)
        {
            SawXInput = true;
            if (hadPrev[i])
            {
                var p = prev[i];
                bool used = s.Buttons != p.Buttons || Math.Abs(s.LT - p.LT) > 40 || Math.Abs(s.RT - p.RT) > 40 ||
                            Moved(s.LX, p.LX) || Moved(s.LY, p.LY) || Moved(s.RX, p.RX) || Moved(s.RY, p.RY);
                if (used) LastActivity = DateTime.Now;
            }
            if ((s.Buttons & GUIDE) != 0) LastGuide = DateTime.Now;
            prev[i] = s;
            hadPrev[i] = true;
        }

        // 2) Raw Input HID devices whose usage is joystick / gamepad / multi-axis controller: PlayStation,
        //    Switch Pro, and generic Bluetooth / 2.4 GHz pads. Listing them is cheap and needs no driver.
        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICELIST { public IntPtr hDevice; public uint dwType; }
        [StructLayout(LayoutKind.Explicit, Size = 32)]
        struct RID_DEVICE_INFO
        {
            [FieldOffset(0)] public uint cbSize;
            [FieldOffset(4)] public uint dwType;
            [FieldOffset(8)] public uint VendorId;
            [FieldOffset(12)] public uint ProductId;
            [FieldOffset(16)] public uint VersionNumber;
            [FieldOffset(20)] public ushort UsagePage;
            [FieldOffset(22)] public ushort Usage;
        }
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint GetRawInputDeviceList([In, Out] RAWINPUTDEVICELIST[] list, ref uint count, uint size);
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, ref RID_DEVICE_INFO data, ref uint size);
        const uint RIM_TYPEHID = 2, RIDI_DEVICEINFO = 0x2000000b, FAILED = 0xFFFFFFFF;

        // Set from settings.ini: DetectControllers=All|XInput and IgnoreControllers=VID:PID;VID:PID
        public static bool AllTypes = true;
        public static HashSet<string> Ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static bool AnyConnected() { return Find() != null; }

        // A short description of the first controller that's on (for the log), or null if none is.
        public static string Find()
        {
            for (uint i = 0; i < 4; i++)
            {
                XINPUT_STATE s;
                try
                {
                    if (ReadXInput(i, out s) == 0) { Track(i, s); return "Xbox-style controller (XInput slot " + (i + 1) + ")"; }
                    hadPrev[i] = false;
                }
                catch { break; } // XInput missing: fall through to HID
            }
            return AllTypes ? FindHid() : null;
        }

        static string FindHid()
        {
            try
            {
                uint size = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICELIST));
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    uint count = 0;
                    if (GetRawInputDeviceList(null, ref count, size) != 0 || count == 0) return null;
                    var list = new RAWINPUTDEVICELIST[count + 4];
                    count = (uint)list.Length;
                    uint got = GetRawInputDeviceList(list, ref count, size);
                    if (got == FAILED) continue; // a device arrived between the two calls; try again
                    for (int i = 0; i < got; i++)
                    {
                        if (list[i].dwType != RIM_TYPEHID) continue;
                        var info = new RID_DEVICE_INFO();
                        info.cbSize = 32;
                        uint infoSize = 32;
                        if (GetRawInputDeviceInfo(list[i].hDevice, RIDI_DEVICEINFO, ref info, ref infoSize) == FAILED) continue;
                        if (info.UsagePage != 0x01) continue;                                          // Generic Desktop
                        if (info.Usage != 0x04 && info.Usage != 0x05 && info.Usage != 0x08) continue;  // joystick, gamepad, multi-axis
                        string id = (info.VendorId & 0xFFFF).ToString("X4") + ":" + (info.ProductId & 0xFFFF).ToString("X4");
                        if (Ignored.Contains(id)) continue;
                        return Brand(info.VendorId & 0xFFFF) + " (" + id + ")";
                    }
                    return null;
                }
            }
            catch { }
            return null;
        }

        static string Brand(uint vendor)
        {
            switch (vendor)
            {
                case 0x054C: return "PlayStation controller";
                case 0x057E: return "Nintendo controller";
                case 0x045E: return "Xbox controller";
                case 0x2DC8: return "8BitDo controller";
                case 0x046D: return "Logitech controller";
                case 0x0F0D: return "HORI controller";
                case 0x0E6F: return "PDP controller";
                case 0x24C6: return "PowerA controller";
                case 0x28DE: return "Steam controller";
                default: return "Game controller";
            }
        }
    }

    // ---------------------------------------------------------------- screens
    // The connected screens, named the way Windows Settings names them ("LG TV SSCR2", "Built-in display").
    // The same code is in Leanback Mode, AutoZoom and the toolkit app, so all of them name screens alike.
    // Settings refer to a screen by Name; "Main" (or nothing) always means the main display.

    class ScreenInfo
    {
        public string Name = "";     // friendly name, made unique ("DELL P2419H", "DELL P2419H 2")
        public string Device = "";   // Windows' own name for it, e.g. \\.\DISPLAY2 (can change between restarts)
        public bool Primary;
        public int Left, Top, Right, Bottom;   // physical pixels
        public IntPtr Handle;        // HMONITOR
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
    }

    static class Screens
    {
        [StructLayout(LayoutKind.Sequential)] struct SRECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX
        {
            public int cbSize; public SRECT rcMonitor; public SRECT rcWork; public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }
        [StructLayout(LayoutKind.Sequential)] struct SLUID { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] struct SHEADER { public int type; public int size; public SLUID adapterId; public uint id; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SOURCE_NAME { public SHEADER h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string gdiName; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TARGET_NAME
        {
            public SHEADER h; public uint flags; public uint outputTechnology; public ushort edidManufactureId; public ushort edidProductCodeId;
            public uint connectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
        }
        delegate bool MonitorEnumProc(IntPtr monitor, IntPtr dc, ref SRECT rect, IntPtr data);

        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, IntPtr paths, ref uint numModes, IntPtr modes, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME p);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TARGET_NAME p);

        public const string Main = "Main";

        public static bool IsMain(string name) { return string.IsNullOrEmpty(name) || name.Trim().Equals(Main, StringComparison.OrdinalIgnoreCase); }

        // Main display first, then left to right.
        public static List<ScreenInfo> List()
        {
            var names = FriendlyNames();
            var list = new List<ScreenInfo>();
            MonitorEnumProc proc = delegate(IntPtr h, IntPtr dc, ref SRECT r, IntPtr data)
            {
                var mi = new MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                if (!GetMonitorInfo(h, ref mi)) return true;
                var s = new ScreenInfo();
                s.Handle = h;
                s.Device = mi.szDevice ?? "";
                s.Primary = (mi.dwFlags & 1) != 0;
                s.Left = mi.rcMonitor.Left; s.Top = mi.rcMonitor.Top; s.Right = mi.rcMonitor.Right; s.Bottom = mi.rcMonitor.Bottom;
                string n;
                s.Name = names.TryGetValue(s.Device, out n) ? n : "";
                list.Add(s);
                return true;
            };
            try { EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero); } catch { }
            GC.KeepAlive(proc);
            list.Sort(delegate(ScreenInfo a, ScreenInfo b)
            {
                if (a.Primary != b.Primary) return a.Primary ? -1 : 1;
                return a.Left != b.Left ? a.Left.CompareTo(b.Left) : a.Top.CompareTo(b.Top);
            });
            var used = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < list.Count; i++)
            {
                string n = list[i].Name.Trim();
                if (n.Length == 0) n = "Screen " + (i + 1);
                if (n.Equals(Main, StringComparison.OrdinalIgnoreCase)) n = n + " screen";
                int count;
                used.TryGetValue(n, out count);
                used[n] = count + 1;
                list[i].Name = count == 0 ? n : n + " " + (count + 1);
            }
            return list;
        }

        // The screen a setting names. "Main" or empty -> the main display. Returns null if that screen isn't connected.
        public static ScreenInfo Find(List<ScreenInfo> list, string name)
        {
            if (IsMain(name))
            {
                foreach (var s in list) if (s.Primary) return s;
                return list.Count > 0 ? list[0] : null;
            }
            foreach (var s in list) if (s.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        public static ScreenInfo FromHandle(List<ScreenInfo> list, IntPtr monitor)
        {
            foreach (var s in list) if (s.Handle == monitor) return s;
            return null;
        }

        // \\.\DISPLAY1 -> "LG ULTRAGEAR". Built-in laptop panels have no name of their own, so they're "Built-in display".
        static Dictionary<string, string> FriendlyNames()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                const uint QDC_ONLY_ACTIVE_PATHS = 2;
                const int PathSize = 72, ModeSize = 64;
                uint np, nm;
                if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm) != 0 || np == 0) return d;
                IntPtr paths = Marshal.AllocHGlobal((int)np * PathSize), modes = Marshal.AllocHGlobal((int)Math.Max(nm, 1) * ModeSize);
                try
                {
                    if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return d;
                    for (int i = 0; i < np; i++)
                    {
                        IntPtr p = new IntPtr(paths.ToInt64() + i * PathSize);
                        var sn = new SOURCE_NAME();
                        sn.h.type = 1; sn.h.size = Marshal.SizeOf(typeof(SOURCE_NAME));
                        sn.h.adapterId.Low = (uint)Marshal.ReadInt32(p, 0); sn.h.adapterId.High = Marshal.ReadInt32(p, 4);
                        sn.h.id = (uint)Marshal.ReadInt32(p, 8);
                        if (DisplayConfigGetDeviceInfo(ref sn) != 0 || string.IsNullOrEmpty(sn.gdiName) || d.ContainsKey(sn.gdiName)) continue;
                        var tn = new TARGET_NAME();
                        tn.h.type = 2; tn.h.size = Marshal.SizeOf(typeof(TARGET_NAME));
                        tn.h.adapterId.Low = (uint)Marshal.ReadInt32(p, 20); tn.h.adapterId.High = Marshal.ReadInt32(p, 24);
                        tn.h.id = (uint)Marshal.ReadInt32(p, 28);
                        if (DisplayConfigGetDeviceInfo(ref tn) != 0) continue;
                        string name = (tn.monitorFriendlyDeviceName ?? "").Trim();
                        uint tech = tn.outputTechnology;
                        if (name.Length == 0 && (tech == 0x80000000u || tech == 11 || tech == 13)) name = "Built-in display";
                        d[sn.gdiName] = name;
                    }
                }
                finally { Marshal.FreeHGlobal(paths); Marshal.FreeHGlobal(modes); }
            }
            catch { }
            return d;
        }
    }

    // ---------------------------------------------------------------- display scaling

    // Uses the same (undocumented) DisplayConfig calls the Windows Settings app uses for per-display scaling.
    static class DisplayScale
    {
        [StructLayout(LayoutKind.Sequential)] struct LUID { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] struct HEADER { public int type; public int size; public LUID adapterId; public uint id; }
        [StructLayout(LayoutKind.Sequential)] struct DPI_GET { public HEADER h; public int minRel; public int curRel; public int maxRel; }
        [StructLayout(LayoutKind.Sequential)] struct DPI_SET { public HEADER h; public int scaleRel; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SOURCE_NAME { public HEADER h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string gdiName; }

        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, IntPtr paths, ref uint numModes, IntPtr modes, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref DPI_GET p);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME p);
        [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref DPI_SET p);

        const uint QDC_ONLY_ACTIVE_PATHS = 2;
        const int GET_SOURCE_NAME = 1, GET_DPI = -3, SET_DPI = -4;
        static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

        // The screen Leanback mode changes (settings: Screen=). Set from the settings whenever they load.
        public static string ScreenName = Screens.Main;

        // Windows' device name (\\.\DISPLAYn) of that screen, or null if it isn't connected.
        public static string TargetDevice()
        {
            var t = Screens.Find(Screens.List(), ScreenName);
            if (t != null) return t.Device;
            return Screens.IsMain(ScreenName) ? Screen.PrimaryScreen.DeviceName : null;
        }

        // Where to show the transition overlay: the Leanback screen, or the main display if it isn't connected.
        public static Rectangle TargetBounds()
        {
            var list = Screens.List();
            var t = Screens.Find(list, ScreenName) ?? Screens.Find(list, Screens.Main);
            return t != null ? Rectangle.FromLTRB(t.Left, t.Top, t.Right, t.Bottom) : Screen.PrimaryScreen.Bounds;
        }

        static bool FindDevice(string device, out LUID adapter, out uint sourceId)
        {
            adapter = new LUID(); sourceId = 0;
            if (device == null) return false;
            bool anyMatch = Screens.IsMain(ScreenName); // a named screen must match exactly; never change another one
            string primary = device;
            uint np, nm;
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm) != 0 || np == 0) return false;
            IntPtr paths = Marshal.AllocHGlobal((int)np * 72), modes = Marshal.AllocHGlobal((int)Math.Max(nm, 1) * 64);
            try
            {
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return false;
                bool found = false;
                for (int i = 0; i < np; i++)
                {
                    IntPtr p = new IntPtr(paths.ToInt64() + i * 72);
                    var luid = new LUID { Low = (uint)Marshal.ReadInt32(p, 0), High = Marshal.ReadInt32(p, 4) };
                    uint sid = (uint)Marshal.ReadInt32(p, 8);
                    var sn = new SOURCE_NAME();
                    sn.h.type = GET_SOURCE_NAME; sn.h.size = Marshal.SizeOf(typeof(SOURCE_NAME)); sn.h.adapterId = luid; sn.h.id = sid;
                    DisplayConfigGetDeviceInfo(ref sn);
                    bool match = string.Equals(sn.gdiName, primary, StringComparison.OrdinalIgnoreCase);
                    if (match || (!found && anyMatch))
                    {
                        adapter = luid; sourceId = sid; found = true;
                        if (match) return true;
                    }
                }
                return found; // fall back to the first display if no name matches
            }
            finally { Marshal.FreeHGlobal(paths); Marshal.FreeHGlobal(modes); }
        }

        static bool Query(out LUID adapter, out uint sourceId, out DPI_GET info) { return Query(TargetDevice(), out adapter, out sourceId, out info); }

        static bool Query(string device, out LUID adapter, out uint sourceId, out DPI_GET info)
        {
            info = new DPI_GET();
            if (!FindDevice(device, out adapter, out sourceId)) return false;
            info.h.type = GET_DPI; info.h.size = Marshal.SizeOf(typeof(DPI_GET)); info.h.adapterId = adapter; info.h.id = sourceId;
            return DisplayConfigGetDeviceInfo(ref info) == 0;
        }

        static int TargetRel(DPI_GET g, int percent)
        {
            int recIdx = Math.Abs(g.minRel), target = 0, bestDiff = int.MaxValue;
            for (int i = 0; i < Steps.Length; i++)
            {
                int diff = Math.Abs(Steps[i] - percent);
                if (diff < bestDiff) { bestDiff = diff; target = i; }
            }
            return Math.Max(g.minRel, Math.Min(g.maxRel, target - recIdx));
        }

        public static int GetCurrent() { return GetCurrent(TargetDevice()); }

        public static int GetCurrent(string device)
        {
            LUID a; uint id; DPI_GET g;
            if (device == null || !Query(device, out a, out id, out g)) return -1;
            int idx = Math.Abs(g.minRel) + g.curRel;
            return (idx >= 0 && idx < Steps.Length) ? Steps[idx] : -1;
        }

        public static bool WouldChange(int percent)
        {
            LUID a; uint id; DPI_GET g;
            if (!Query(out a, out id, out g)) return false;
            return TargetRel(g, percent) != g.curRel;
        }

        public static string Set(int percent) { return Set(percent, TargetDevice(), true); }
        public static string Set(int percent, string device) { return Set(percent, device, true); }

        // device = \\.\DISPLAYn of the screen to change.
        // save = false (Leanback scaling): change the screen now, but leave the scaling Windows has saved for it as it
        // was. Windows uses that saved value at the next sign-in and the sign-in screen, long before Leanback Mode starts,
        // so a crash, power cut or reset in Leanback mode would otherwise come back zoomed in.
        public static string Set(int percent, string device, bool save)
        {
            LUID a; uint id; DPI_GET g;
            if (device == null) return "the Leanback screen (" + ScreenName + ") isn't connected, so scaling was left alone";
            if (!Query(device, out a, out id, out g)) return "could not read display scaling";
            int rel = TargetRel(g, percent);
            if (rel == g.curRel) return null; // already there
            var before = save ? null : Saved();
            var s = new DPI_SET();
            s.h.type = SET_DPI; s.h.size = Marshal.SizeOf(typeof(DPI_SET)); s.h.adapterId = a; s.h.id = id; s.scaleRel = rel;
            int err = DisplayConfigSetDeviceInfo(ref s);
            if (err != 0) return "setting display scaling failed (error " + err + ")";
            if (!save && PutBack(before) == 0) { Thread.Sleep(300); PutBack(before); }
            Flush(); // on disk now, not whenever Windows gets to it (a crash could otherwise lose a switch back)
            return null;
        }

        const string SavedKey = @"Control Panel\Desktop\PerMonitorSettings";

        // Windows' saved scaling for each screen setup it has seen (a screen can have several, e.g. one per refresh rate).
        static Dictionary<string, object> Saved()
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SavedKey))
                    if (k != null)
                        foreach (var n in k.GetSubKeyNames())
                            using (var sub = k.OpenSubKey(n)) d[n] = sub == null ? null : sub.GetValue("DpiValue");
            }
            catch { }
            return d;
        }

        // Puts back every saved value that changed since 'before'. Returns how many it put back.
        static int PutBack(Dictionary<string, object> before)
        {
            int n = 0;
            foreach (var kv in Saved())
            {
                object old;
                before.TryGetValue(kv.Key, out old);
                if (object.Equals(old, kv.Value)) continue;
                try
                {
                    using (var sub = Registry.CurrentUser.OpenSubKey(SavedKey + "\\" + kv.Key, true))
                    {
                        if (sub == null) continue;
                        if (old == null) sub.DeleteValue("DpiValue", false);
                        else sub.SetValue("DpiValue", old, RegistryValueKind.DWord);
                        n++;
                    }
                }
                catch { }
            }
            return n;
        }

        static void Flush()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(SavedKey)) if (k != null) k.Flush(); } catch { }
        }
    }

    // ---------------------------------------------------------------- pointer size

    static class PointerSize
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SystemParametersInfo(uint action, uint uiParam, IntPtr pvParam, uint winIni);
        const uint SPI_SETCURSORBASESIZE = 0x2029; // same call Settings > Accessibility > Mouse pointer uses
        const uint SPIF_UPDATEINIFILE = 0x01;
        const uint WM_SETTINGCHANGE = 0x001A;

        public static int Clamp(int size) { return Math.Max(32, Math.Min(256, size)); }

        public static int Get()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors"))
            {
                object v = k == null ? null : k.GetValue("CursorBaseSize");
                return v is int ? (int)v : 32;
            }
        }

        public static string Set(int size)
        {
            size = Clamp(size);
            if (Get() == size) return null;
            // Apply + save without the blocking "tell every app and wait" broadcast...
            bool ok = SystemParametersInfo(SPI_SETCURSORBASESIZE, 0, new IntPtr(size), SPIF_UPDATEINIFILE);
            int lastErr = Marshal.GetLastWin32Error();
            // ...then tell apps without waiting for them.
            try { Native.SendNotifyMessage(new IntPtr(0xFFFF), WM_SETTINGCHANGE, new UIntPtr(SPI_SETCURSORBASESIZE), IntPtr.Zero); } catch { }
            try
            {
                // Keep the slider in Settings > Accessibility > Mouse pointer in sync (1..15, steps of 16px).
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Accessibility"))
                    k.SetValue("CursorSize", Math.Max(1, Math.Min(15, (size - 32) / 16 + 1)), RegistryValueKind.DWord);
            }
            catch { }
            return ok ? null : "setting pointer size failed (error " + lastErr + ")";
        }
    }

    // ---------------------------------------------------------------- transition visuals

    static class Visuals
    {
        const int CaptureDivisor = 20;

        // Fast, already-softened screen capture at 1/20 size (the overlay windows are excluded from it).
        public static Bitmap CaptureSmall(Rectangle b) { return CaptureSmall(b, CaptureDivisor); }

        // The same at 1/divisor size. The settle check uses 1/8, fine enough to see text and buttons re-flow.
        public static Bitmap CaptureSmall(Rectangle b, int divisor)
        {
            int sw = Math.Max(1, b.Width / divisor), sh = Math.Max(1, b.Height / divisor);
            var bmp = new Bitmap(sw, sh, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(bmp))
            {
                IntPtr dst = g.GetHdc();
                IntPtr src = Native.GetDC(IntPtr.Zero);
                try
                {
                    Native.SetStretchBltMode(dst, 4 /*HALFTONE*/);
                    Native.SetBrushOrgEx(dst, 0, 0, IntPtr.Zero);
                    Native.StretchBlt(dst, 0, 0, sw, sh, src, b.X, b.Y, b.Width, b.Height, 0x00CC0020 /*SRCCOPY*/ | 0x40000000 /*CAPTUREBLT*/);
                }
                finally { Native.ReleaseDC(IntPtr.Zero, src); g.ReleaseHdc(dst); }
            }
            return bmp;
        }

        // Fraction (0..1) of the screen that visibly changed between two same-size captures.
        // A rescale changes nearly everything; a playing video or blinking cursor only a small patch.
        public static double ChangedFraction(Bitmap a, Bitmap b)
        {
            if (a.Width != b.Width || a.Height != b.Height) return 1;
            var r = new Rectangle(0, 0, a.Width, a.Height);
            BitmapData da = a.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            BitmapData db = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                int n = da.Stride * a.Height;
                byte[] x = new byte[n], y = new byte[n];
                Marshal.Copy(da.Scan0, x, 0, n);
                Marshal.Copy(db.Scan0, y, 0, n);
                int changed = 0;
                for (int row = 0; row < a.Height; row++)
                {
                    int o = row * da.Stride;
                    for (int col = 0; col < a.Width; col++, o += 4)
                        if (Math.Abs(x[o] - y[o]) + Math.Abs(x[o + 1] - y[o + 1]) + Math.Abs(x[o + 2] - y[o + 2]) > 24) changed++;
                }
                return (double)changed / (a.Width * a.Height);
            }
            finally { a.UnlockBits(da); b.UnlockBits(db); }
        }

        // Which pixels visibly changed between two same-size captures (null if the sizes differ).
        public static bool[] ChangeMap(Bitmap a, Bitmap b)
        {
            if (a.Width != b.Width || a.Height != b.Height) return null;
            var r = new Rectangle(0, 0, a.Width, a.Height);
            BitmapData da = a.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            BitmapData db = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                int n = da.Stride * a.Height;
                byte[] x = new byte[n], y = new byte[n];
                Marshal.Copy(da.Scan0, x, 0, n);
                Marshal.Copy(db.Scan0, y, 0, n);
                var map = new bool[a.Width * a.Height];
                for (int row = 0, i = 0; row < a.Height; row++)
                {
                    int o = row * da.Stride;
                    for (int col = 0; col < a.Width; col++, o += 4, i++)
                        map[i] = Math.Abs(x[o] - y[o]) + Math.Abs(x[o + 1] - y[o + 1]) + Math.Abs(x[o + 2] - y[o + 2]) > 24;
                }
                return map;
            }
            finally { a.UnlockBits(da); b.UnlockBits(db); }
        }

        // Mean absolute difference per colour channel (0..255) between two same-size captures.
        public static double Diff(Bitmap a, Bitmap b)
        {
            if (a.Width != b.Width || a.Height != b.Height) return 255;
            var r = new Rectangle(0, 0, a.Width, a.Height);
            BitmapData da = a.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            BitmapData db = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                int n = da.Stride * a.Height;
                byte[] x = new byte[n], y = new byte[n];
                Marshal.Copy(da.Scan0, x, 0, n);
                Marshal.Copy(db.Scan0, y, 0, n);
                long sum = 0; int count = 0;
                for (int row = 0; row < a.Height; row++)
                {
                    int o = row * da.Stride;
                    for (int col = 0; col < a.Width; col++, o += 4)
                    {
                        sum += Math.Abs(x[o] - y[o]) + Math.Abs(x[o + 1] - y[o + 1]) + Math.Abs(x[o + 2] - y[o + 2]);
                        count += 3;
                    }
                }
                return count == 0 ? 0 : (double)sum / count;
            }
            finally { a.UnlockBits(da); b.UnlockBits(db); }
        }

        public static string IconFontName() { return IconFont(); }

        // Windows 11's rounder UI font when it's there, else Segoe UI.
        public static string TextFontName()
        {
            foreach (var f in FontFamily.Families)
                if (f.Name == "Segoe UI Variable Display") return f.Name;
            return "Segoe UI";
        }

        static string IconFont()
        {
            foreach (var f in FontFamily.Families)
                if (f.Name == "Segoe Fluent Icons") return f.Name;
            return "Segoe MDL2 Assets";
        }

        // Frosted, dimmed full-size version of a small capture, with a centered card. Returns where the progress bar goes.
        public static Bitmap MakeBackdrop(Bitmap small, Size full, bool tv, string reason, out Rectangle indicator)
        {
            int w = full.Width, h = full.Height;
            var bg = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            // 1/40 of the screen, whatever size the capture is, so the blur always looks the same.
            using (var tiny = new Bitmap(Math.Max(1, w / (CaptureDivisor * 2)), Math.Max(1, h / (CaptureDivisor * 2)), PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(tiny))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(small, new Rectangle(0, 0, tiny.Width, tiny.Height));
                }
                using (var g = Graphics.FromImage(bg))
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY); // no dark edges when blurring
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(tiny, new Rectangle(0, 0, w, h), 0, 0, tiny.Width, tiny.Height, GraphicsUnit.Pixel, ia);
                }
            }

            using (var g = Graphics.FromImage(bg))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                // Dim, slightly darker toward the bottom, plus a soft vignette.
                using (var dim = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(145, 8, 10, 16), Color.FromArgb(185, 6, 8, 12), LinearGradientMode.Vertical))
                    g.FillRectangle(dim, 0, 0, w, h);
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(-w * 0.25f, -h * 0.6f, w * 1.5f, h * 2.2f);
                    using (var vig = new PathGradientBrush(path))
                    {
                        vig.CenterColor = Color.FromArgb(0, 0, 0, 0);
                        vig.SurroundColors = new[] { Color.FromArgb(110, 0, 0, 0) };
                        vig.FocusScales = new PointF(0.55f, 0.55f);
                        g.FillRectangle(vig, 0, 0, w, h);
                    }
                }

                float s = h / 1440f, cx = w / 2f, cy = h / 2f;
                string glyph = tv ? "\uE7FC" : "\uE7F4"; // game controller / monitor
                string title = tv ? "Leanback mode" : "Desktop mode";
                string sub = reason == "manual" ? "Switched from the tray menu"
                           : reason == "preview" ? "Preview"
                           : reason == "controller" ? (tv ? "Controller connected" : "Controller turned off")
                           : reason; // any other text is shown as-is (e.g. "Switched with Ctrl+Alt+T")

                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var iconFont = new Font(IconFont(), 88 * s, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var titleFont = new Font("Segoe UI Semibold", 54 * s, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var subFont = new Font("Segoe UI", 26 * s, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                using (var white = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
                using (var soft = new SolidBrush(Color.FromArgb(185, 255, 255, 255)))
                {
                    float off = 2 * s;
                    var iconRect = new RectangleF(cx - 150 * s, cy - 150 * s, 300 * s, 116 * s);
                    var titleRect = new RectangleF(cx - 400 * s, cy - 26 * s, 800 * s, 74 * s);
                    var subRect = new RectangleF(cx - 400 * s, cy + 46 * s, 800 * s, 40 * s);
                    foreach (var item in new[] { new { r = iconRect, f = iconFont, t = glyph, b = (Brush)white },
                                                 new { r = titleRect, f = titleFont, t = title, b = (Brush)white },
                                                 new { r = subRect, f = subFont, t = sub, b = (Brush)soft } })
                    {
                        var rs = item.r; rs.Offset(0, off);
                        g.DrawString(item.t, item.f, shadow, rs, fmt);
                        g.DrawString(item.t, item.f, item.b, item.r, fmt);
                    }
                }
                indicator = Rectangle.Round(new RectangleF(cx - 120 * s, cy + 118 * s, 240 * s, Math.Max(4, 5 * s)));
            }
            return bg;
        }

        // Slim progress bar: an indeterminate sweep while switching, full once done. phase 0..1 loops.
        public static void DrawIndicator(Graphics g, Rectangle r, double phase, bool complete)
        {
            if (r.Width <= 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;
            using (var track = Pill(r))
            {
                if (complete)
                {
                    using (var full = new SolidBrush(Color.FromArgb(230, 255, 255, 255))) g.FillPath(full, track);
                    return;
                }
                using (var trackBrush = new SolidBrush(Color.FromArgb(55, 255, 255, 255))) g.FillPath(trackBrush, track);
                double e = phase < 0.5 ? 4 * phase * phase * phase : 1 - Math.Pow(-2 * phase + 2, 3) / 2;
                float segW = r.Width * 0.32f;
                float x = (float)(r.X - segW + (r.Width + segW) * e);
                var old = g.Clip;
                using (var clip = new Region(track))
                {
                    g.SetClip(clip, CombineMode.Intersect);
                    using (var segPath = Pill(Rectangle.Round(new RectangleF(x, r.Y, segW, r.Height))))
                    using (var segBrush = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                        g.FillPath(segBrush, segPath);
                    g.Clip = old;
                }
            }
        }

        static GraphicsPath Pill(Rectangle r)
        {
            var p = new GraphicsPath();
            int d = Math.Max(1, r.Height);
            p.AddArc(r.X, r.Y, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }
    }

    // A full-screen overlay: topmost, never activates, hides the pointer, never re-sizes on DPI changes,
    // left out of screen captures, and faded with per-window alpha (composited by DWM, no repainting).
    class Veil : Form
    {
        const int WM_DPICHANGED = 0x02E0, WM_SETCURSOR = 0x0020, WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;
        const uint LWA_ALPHA = 0x2, WDA_EXCLUDEFROMCAPTURE = 0x11;

        readonly Bitmap bg;
        readonly Rectangle indicator;
        double phase;
        bool complete;

        public Veil(Bitmap background, Rectangle bounds, Rectangle indicatorRect)
        {
            bg = background; indicator = indicatorRect;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.Black;
            Bounds = bounds;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x08 /*TOPMOST*/ | 0x80000 /*LAYERED*/;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetLayeredWindowAttributes(Handle, 0, 0, LWA_ALPHA); // start invisible
            int on = 1;
            try { Native.DwmSetWindowAttribute(Handle, 3 /*DWMWA_TRANSITIONS_FORCEDISABLED*/, ref on, 4); } catch { }
            try { Native.SetWindowDisplayAffinity(Handle, WDA_EXCLUDEFROMCAPTURE); } catch { }
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_DPICHANGED: m.Result = IntPtr.Zero; return;                     // stay pixel-for-pixel full screen
                case WM_SETCURSOR: Native.SetCursor(IntPtr.Zero); m.Result = new IntPtr(1); return; // hide the pointer
                case WM_MOUSEACTIVATE: m.Result = new IntPtr(MA_NOACTIVATE); return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(bg, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            if (e.ClipRectangle.IntersectsWith(indicator)) Visuals.DrawIndicator(g, indicator, phase, complete);
        }

        public void SetAlpha(byte a) { if (IsHandleCreated) Native.SetLayeredWindowAttributes(Handle, 0, a, LWA_ALPHA); }

        public void KeepOnTop()
        {
            if (IsHandleCreated)
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        public void PlaceBelow(Veil other)
        {
            Native.SetWindowPos(Handle, other.Handle, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        public void TickIndicator(double p)
        {
            phase = p;
            var r = indicator; r.Inflate(4, 4);
            Invalidate(r);
        }

        public void MarkComplete()
        {
            complete = true;
            var r = indicator; r.Inflate(4, 4);
            Invalidate(r);
            Update();
        }
    }

    // Blur in -> switch on a background thread -> wait until the screen is still ->
    // dissolve to a blurred snapshot of the new layout -> un-blur into it.
    class Transition
    {
        public delegate string Work();
        public event EventHandler Finished;
        public string Error;

        readonly bool tv; readonly string reason; readonly Work work; readonly Settings cfg;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch loopClock = new Stopwatch(), total = new Stopwatch();
        Rectangle bounds, indicator;
        Veil veil1, veil2;
        Bitmap bg1, bg2;
        int topTick;

        public Transition(bool toTv, string why, Work w, Settings settings)
        {
            tv = toTv; reason = why; work = w; cfg = settings;
            timer.Interval = 10;
            timer.Tick += delegate
            {
                veil1.TickIndicator((loopClock.Elapsed.TotalMilliseconds % 1500) / 1500.0);
                if (++topTick % 8 == 0) veil1.KeepOnTop(); // Windows may re-raise the taskbar while rescaling
            };
        }

        static double OutCubic(double p) { return 1 - Math.Pow(1 - p, 3); }
        static double InOutSine(double p) { return -(Math.Cos(Math.PI * p) - 1) / 2; }
        static double InOutCubic(double p) { return p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2; }

        // Vsync-paced alpha animation (blocks the UI thread for its duration; DWM keeps showing the window).
        static void Fade(Veil v, int from, int to, int ms, Func<double, double> ease)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                double p = ms <= 0 ? 1 : Math.Min(1, sw.Elapsed.TotalMilliseconds / ms);
                v.SetAlpha((byte)Math.Round(from + (to - from) * ease(p)));
                if (p >= 1) break;
                Native.WaitFrame();
            }
        }

        public void Start()
        {
            total.Start();
            Native.timeBeginPeriod(1);
            bounds = DisplayScale.TargetBounds();
            var sw = Stopwatch.StartNew();
            using (var small = Visuals.CaptureSmall(bounds))
                bg1 = Visuals.MakeBackdrop(small, bounds.Size, tv, reason, out indicator);
            long prepMs = sw.ElapsedMilliseconds;

            veil1 = new Veil(bg1, bounds, indicator);
            veil1.Show();
            veil1.Refresh();
            veil1.KeepOnTop();
            Native.NudgeCursor();
            Fade(veil1, 0, 255, cfg.FadeInMs, OutCubic);
            Log.Write("transition: prep " + prepMs + " ms, fade-in done at " + total.ElapsedMilliseconds + " ms");

            loopClock.Start();
            timer.Start();
            var th = new Thread(WorkerMain);
            th.IsBackground = true;
            th.Start();
        }

        void WorkerMain()
        {
            var sw = Stopwatch.StartNew();
            string err = null;
            try { err = work(); } catch (Exception ex) { err = ex.Message; }
            long workMs = sw.ElapsedMilliseconds;

            // Wait until the screen (minus our overlay) has finished changing, so everything has redrawn at its new
            // size behind the blur and the reveal shows the finished layout. Apps redraw in waves after a scale
            // change (the taskbar, then each app, then late ones like browsers), so it takes several quiet looks in
            // a row, at 1/8 size so a window re-flowing its text counts. A playing video changes the same spot every
            // time, which isn't a layout change: a look counts as quiet when almost nothing changed that was still
            // in the three looks before it.
            sw.Restart();
            Bitmap prev = null;
            var recent = new List<bool[]>();
            int stableRuns = 0;
            try
            {
                while (true)
                {
                    Thread.Sleep(80);
                    Bitmap cur = Visuals.CaptureSmall(bounds, 8);
                    if (prev != null)
                    {
                        bool[] map = Visuals.ChangeMap(prev, cur);
                        bool quiet = false;
                        if (map != null)
                        {
                            int changed = 0, fresh = 0;
                            for (int i = 0; i < map.Length; i++)
                            {
                                if (!map[i]) continue;
                                changed++;
                                bool seen = false;
                                foreach (var m in recent) if (m.Length == map.Length && m[i]) { seen = true; break; }
                                if (!seen) fresh++;
                            }
                            double all = (double)changed / map.Length, now = (double)fresh / map.Length;
                            quiet = all < 0.005 || (recent.Count >= 2 && now < 0.004 && all < 0.4);
                            recent.Add(map);
                            if (recent.Count > 3) recent.RemoveAt(0);
                        }
                        stableRuns = quiet ? stableRuns + 1 : 0;
                        prev.Dispose();
                    }
                    prev = cur;
                    long el = sw.ElapsedMilliseconds;
                    if ((stableRuns >= 5 && el >= cfg.SettleMinMs) || el >= cfg.SettleMaxMs) break;
                }
            }
            catch (Exception ex) { Log.Write("settle check failed: " + ex.Message); }
            long settleMs = sw.ElapsedMilliseconds;

            Bitmap newBg = null;
            try
            {
                if (prev != null) { Rectangle ignore; newBg = Visuals.MakeBackdrop(prev, bounds.Size, tv, reason, out ignore); }
            }
            catch (Exception ex) { Log.Write("new backdrop failed: " + ex.Message); }
            if (prev != null) prev.Dispose();

            string timing = "switch " + workMs + " ms, settle " + settleMs + " ms (" + (stableRuns >= 5 ? "screen still" : "hit max") + ")";
            try { veil1.BeginInvoke((MethodInvoker)delegate { Reveal(newBg, err, timing); }); } catch { }
        }

        void Reveal(Bitmap newBg, string err, string timing)
        {
            Error = err;
            timer.Stop();
            veil1.MarkComplete();
            try
            {
                if (newBg != null)
                {
                    bg2 = newBg;
                    veil2 = new Veil(bg2, bounds, indicator);
                    veil2.MarkComplete();
                    veil2.Show();             // invisible (alpha 0) until placed under veil1
                    veil2.Refresh();
                    veil2.PlaceBelow(veil1);
                    veil2.SetAlpha(255);
                    Native.WaitFrame();
                    Fade(veil1, 255, 0, cfg.CrossfadeMs, InOutSine); // old blurred layout -> new blurred layout
                    CloseVeil(ref veil1, ref bg1);
                    Fade(veil2, 255, 0, cfg.FadeOutMs, InOutCubic);  // un-blur into the new layout
                    CloseVeil(ref veil2, ref bg2);
                }
                else
                {
                    Fade(veil1, 255, 0, cfg.FadeOutMs, InOutCubic);
                    CloseVeil(ref veil1, ref bg1);
                }
            }
            finally
            {
                CloseVeil(ref veil1, ref bg1);
                CloseVeil(ref veil2, ref bg2);
                Native.NudgeCursor(); // bring the pointer back
                Native.timeEndPeriod(1);
                Log.Write("transition: " + timing + ", total " + total.ElapsedMilliseconds + " ms");
                if (Finished != null) Finished(this, EventArgs.Empty);
            }
        }

        static void CloseVeil(ref Veil v, ref Bitmap b)
        {
            if (v != null) { try { v.Close(); v.Dispose(); } catch { } v = null; }
            if (b != null) { b.Dispose(); b = null; }
        }
    }

    // ---------------------------------------------------------------- game detection

    // Decides whether the window in front belongs to a game.
    // Lets a game draw at the screen's real resolution whatever the Windows scaling, the same as the exe's
    // Properties > Compatibility > "Override high DPI scaling: Application". A game that doesn't handle scaling
    // and starts while Leanback mode has Windows at 150% otherwise sees a smaller screen and gets stretched up
    // (zoomed in, blurry, wrong resolution). Windows reads it when the game starts, so it applies from the next launch.
    static class GameScaling
    {
        const string LayersKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
        static readonly string[] DpiFlags = { "HIGHDPIAWARE", "DPIUNAWARE", "GDIDPISCALING" };
        static readonly HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void Ensure(string exe)
        {
            if (!done.Add(exe)) return;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(LayersKey))
                {
                    string cur = ((k.GetValue(exe) as string) ?? "").Trim();
                    foreach (var f in DpiFlags)
                        if (cur.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) return; // already chosen, by you or by us
                    string others = cur.StartsWith("~") ? cur.Substring(1).Trim() : cur;   // keep e.g. RUNASADMIN
                    k.SetValue(exe, others.Length > 0 ? "~ " + others + " HIGHDPIAWARE" : "~ HIGHDPIAWARE");
                    Log.Write("scaling fix set for " + Path.GetFileName(exe) + " (applies from its next launch)");
                }
            }
            catch (Exception ex) { Log.Write("scaling fix failed for " + Path.GetFileName(exe) + ": " + ex.Message); }
        }
    }

    class GameDetector
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 e);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32
        {
            public uint dwSize, cntUsage, th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID, cntThreads, th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }
        const int QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_BUSY = 2;
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        // A minimized or hidden window can still be the "foreground" one: a full-screen game that minimized itself
        // when something covered it, or a game that's closing. Neither has the controller, so neither counts.
        static bool Showing(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && IsWindowVisible(hwnd) && !IsIconic(hwnd);
        }

        // The game in front, if it fills its whole screen (exclusive or borderless full screen), otherwise null.
        // Switching scaling under such a game, or covering it with the switch overlay, makes many games minimize.
        public string FullScreenGameInFront()
        {
            string game = GameInFront();
            if (game == null) return null;
            int state;
            try { if (SHQueryUserNotificationState(out state) == 0 && (state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_BUSY)) return game; } catch { }
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                RECT r;
                if (!GetWindowRect(hwnd, out r)) return null;
                var sc = Screen.FromHandle(hwnd).Bounds;
                if (r.Left <= sc.Left && r.Top <= sc.Top && r.Right >= sc.Right && r.Bottom >= sc.Bottom) return game;
            }
            catch { }
            return null;
        }

        // Things a launcher opens that aren't games: its own helpers, browsers, the shell.
        static readonly HashSet<string> NotLaunchedGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "explorer.exe", "steamwebhelper.exe", "gameoverlayui.exe", "steamerrorreporter.exe", "steamservice.exe",
            "CefSharp.BrowserSubprocess.exe", "Toolbox.exe", "conhost.exe", "cmd.exe", "powershell.exe", "WindowsTerminal.exe",
            "OpenConsole.exe", "notepad.exe", "msedge.exe", "chrome.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe",
            "iexplore.exe", "ApplicationFrameHost.exe", "SystemSettings.exe", "LeanbackMode.exe", "OysterToolkit.exe" };

        // Standard places launchers install games (matched anywhere in the path, any drive).
        static readonly string[] LauncherFolders = {
            @"\steamapps\common\", @"\xboxgames\", @"\epic games\", @"\gog galaxy\games\", @"\gog games\",
            @"\ea games\", @"\ubisoft game launcher\games\", @"\riot games\", @"\rockstar games\" };
        // Launchers and tools that live inside those folders but aren't games.
        static readonly string[] NotGameFolders = {
            @"\epic games\launcher\", @"\epic games\epic online services\", @"\riot games\riot client\",
            @"\rockstar games\launcher\", @"\rockstar games\social club\", @"\steamapps\common\steamworks shared\",
            @"\steamapps\common\steam controller configs\", @"\steamapps\common\wallpaper_engine\", @"\steamapps\common\steamvr\" };

        List<string> extraFolders = new List<string>();
        HashSet<string> knownGameExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);     // full paths
        HashSet<string> knownGameNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);    // file names (fallback)
        HashSet<string> notGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime lastRefresh = DateTime.MinValue;
        uint cachedPid; string cachedPath; bool cachedResult;

        public void Configure(Settings s)
        {
            extraFolders.Clear();
            foreach (var f in (s.GameFolders ?? "").Split(';'))
            {
                string t = f.Trim().TrimEnd('\\');
                if (t.Length > 0) extraFolders.Add(t.ToLowerInvariant() + "\\");
            }
            notGames.Clear();
            foreach (var n in (s.NotGames ?? "").Split(';'))
                if (n.Trim().Length > 0) notGames.Add(Path.GetFileName(n.Trim()));
            fixScaling = s.FixGameScaling;
            pauseExes.Clear(); pauseTitles.Clear();
            foreach (var raw in (s.PauseForApps ?? "").Split(';'))
            {
                string e = raw.Trim();
                if (e.Length == 0) continue;
                if (e.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) pauseExes.Add(Path.GetFileName(e));
                else pauseTitles.Add(e);
            }
            launchers.Clear();
            if (s.PauseForLaunchedGames)
                foreach (var raw in (s.GameLaunchers ?? "").Split(';'))
                    if (raw.Trim().Length > 0) launchers.Add(Path.GetFileName(raw.Trim()));
            lastRefresh = DateTime.MinValue; cachedPid = 0;
        }
        List<string> pauseExes = new List<string>(), pauseTitles = new List<string>();
        HashSet<string> launchers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Why the last game in front counts as one, for the log.
        public string Why { get; private set; }
        string cachedWhy;

        // "yuzu.exe" or "Ryujinx*.exe" (* matches anything) against a program's file name.
        public static bool NameMatches(string pattern, string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (pattern.IndexOf('*') < 0) return pattern.Equals(name, StringComparison.OrdinalIgnoreCase);
            string rx = "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*", ".*") + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(name, rx, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        bool InPauseList(string name)
        {
            foreach (var p in pauseExes) if (NameMatches(p, name)) return true;
            return false;
        }

        // The launcher (from GameLaunchers) that started this process, a few steps up (Playnite -> emulator,
        // or Playnite -> a script -> the game), or null. Checks start times so a reused process id can't fool it.
        string LaunchedBy(uint pid)
        {
            if (launchers.Count == 0) return null;
            var parent = new Dictionary<uint, uint>();
            var names = new Dictionary<uint, string>();
            IntPtr snap = CreateToolhelp32Snapshot(0x2, 0); // TH32CS_SNAPPROCESS
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return null;
            try
            {
                var e = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32)) };
                if (Process32First(snap, ref e))
                    do { parent[e.th32ProcessID] = e.th32ParentProcessID; names[e.th32ProcessID] = e.szExeFile; }
                    while (Process32Next(snap, ref e));
            }
            finally { CloseHandle(snap); }
            uint cur = pid;
            long curStart = StartTime(cur);
            for (int depth = 0; depth < 4; depth++)
            {
                uint up;
                if (!parent.TryGetValue(cur, out up) || up == 0 || up == cur || !names.ContainsKey(up)) return null;
                long upStart = StartTime(up);
                if (curStart != 0 && upStart != 0 && upStart > curStart) return null; // that id now belongs to a newer process
                string n = names[up];
                if (launchers.Contains(n)) return n;
                if (n.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) || n.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)) return null;
                cur = up; curStart = upStart;
            }
            return null;
        }

        static long StartTime(uint pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return 0;
            try { long c, x, k, u; return GetProcessTimes(h, out c, out x, out k, out u) ? c : 0; }
            finally { CloseHandle(h); }
        }
        bool fixScaling = true;

        // Games Windows Game Bar has recognised (refreshed every minute).
        void RefreshKnownGames()
        {
            if ((DateTime.Now - lastRefresh).TotalSeconds < 60) return;
            lastRefresh = DateTime.Now;
            knownGameExes.Clear(); knownGameNames.Clear();
            try
            {
                using (var root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                {
                    if (root == null) return;
                    foreach (var name in root.GetSubKeyNames())
                        using (var k = root.OpenSubKey(name))
                        {
                            var p = k == null ? null : k.GetValue("MatchedExeFullPath") as string;
                            if (string.IsNullOrEmpty(p)) continue;
                            knownGameExes.Add(p);
                            knownGameNames.Add(Path.GetFileName(p));
                        }
                }
            }
            catch { }
        }

        public bool IsGamePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (notGames.Contains(Path.GetFileName(path))) return false;
            string p = path.ToLowerInvariant();
            foreach (var n in NotGameFolders) if (p.Contains(n)) return false;
            foreach (var f in LauncherFolders) if (p.Contains(f)) return true;
            foreach (var f in extraFolders) if (p.StartsWith(f)) return true;
            RefreshKnownGames();
            return knownGameExes.Contains(path);
        }

        // Returns the game's exe name if the window in front is a game, otherwise null.
        public string GameInFront()
        {
            uint pid;
            IntPtr hwnd = GetForegroundWindow();
            if (!Showing(hwnd)) return null;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id) return null;
            if (pid != cachedPid)
            {
                cachedPid = pid;
                cachedWhy = null;
                cachedPath = ExePath(pid);
                if (cachedPath != null)
                {
                    cachedResult = IsGamePath(cachedPath);
                    if (cachedResult) { cachedWhy = "game"; if (fixScaling) GameScaling.Ensure(cachedPath); }
                }
                else
                {
                    // Can't read the path (e.g. protected by anti-cheat): fall back to the process name.
                    string pname = null;
                    try { pname = Process.GetProcessById((int)pid).ProcessName + ".exe"; } catch { }
                    RefreshKnownGames();
                    cachedPath = pname;
                    cachedResult = pname != null && knownGameNames.Contains(pname) && !notGames.Contains(pname);
                    if (cachedResult) cachedWhy = "game";
                }
                string file = cachedPath == null ? null : Path.GetFileName(cachedPath);
                if (!cachedResult && file != null && !notGames.Contains(file))
                {
                    if (InPauseList(file)) { cachedResult = true; cachedWhy = "in PauseForApps"; }
                    else if (!launchers.Contains(file) && !NotLaunchedGames.Contains(file))
                    {
                        string by = null;
                        try { by = LaunchedBy(pid); } catch { }
                        if (by != null) { cachedResult = true; cachedWhy = "started by " + by; }
                    }
                }
            }
            string name = cachedPath == null ? null : Path.GetFileName(cachedPath);
            if (cachedResult) { Why = cachedWhy; return name; }
            if (name != null && notGames.Contains(name)) return null;
            if (pauseTitles.Count > 0)
            {
                var sb = new StringBuilder(512); GetWindowText(hwnd, sb, sb.Capacity);
                string title = sb.ToString();
                foreach (var t in pauseTitles)
                    if (title.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) { Why = "title has \"" + t + "\""; return name ?? t; }
            }
            // Exclusive full screen (Direct3D): only games and the like run that way.
            int state;
            try
            {
                if (SHQueryUserNotificationState(out state) == 0 && state == QUNS_RUNNING_D3D_FULL_SCREEN && (name == null || !NotLaunchedGames.Contains(name)))
                { Why = "full screen"; return name ?? "a full-screen game"; }
            }
            catch { }
            return null;
        }

        // Returns the matching ControllerApps entry if the window in front is one of them, otherwise null.
        // Entries ending in .exe match the program's file name; anything else matches words in the window title.
        public string ControllerAppInFront(string list, out uint pid)
        {
            IntPtr hwnd = GetForegroundWindow();
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id || string.IsNullOrEmpty(list)) return null;
            string exe = null, title = null;
            foreach (var raw in list.Split(';'))
            {
                string e = raw.Trim();
                if (e.Length == 0) continue;
                if (e.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    if (exe == null)
                    {
                        string full = ExePath(pid);
                        if (full == null) try { full = Process.GetProcessById((int)pid).ProcessName + ".exe"; } catch { full = ""; }
                        exe = Path.GetFileName(full);
                    }
                    if (exe.Equals(Path.GetFileName(e), StringComparison.OrdinalIgnoreCase)) return e;
                }
                else
                {
                    if (title == null) { var sb = new StringBuilder(512); GetWindowText(hwnd, sb, sb.Capacity); title = sb.ToString(); }
                    if (title.IndexOf(e, StringComparison.OrdinalIgnoreCase) >= 0) return e;
                }
            }
            return null;
        }

        static string ExePath(uint pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }
    }

    // Stops / restarts AntiMicroX (the controller-to-mouse mapper) around games.
    static class MouseMapper
    {
        public static bool IsRunning() { return Process.GetProcessesByName("antimicrox").Length > 0; }

        // True if AntiMicroX is running and was started before the given time.
        public static bool StartedBefore(DateTime t)
        {
            bool before = false;
            foreach (var p in Process.GetProcessesByName("antimicrox"))
            {
                try { if (p.StartTime < t) before = true; } catch { }
                finally { p.Dispose(); }
            }
            return before;
        }

        public static void Stop()
        {
            bool stopped = false;
            foreach (var p in Process.GetProcessesByName("antimicrox"))
            {
                try { p.Kill(); p.WaitForExit(2000); stopped = true; } catch { }
                finally { p.Dispose(); }
            }
            // A button held at that moment (A = left click, say) would stay pressed in Windows, so let go of it.
            if (stopped) try { Inject.ReleaseHeld(); } catch { }
        }

        // The controller mouse is "turned off" in the toolkit app: its startup shortcut is parked there.
        public static bool TurnedOff()
        {
            string parked = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"OysterToolkit\turned-off\AntiMicroX (controller mouse).lnk");
            return File.Exists(parked);
        }

        public static string Start(Settings s)
        {
            try
            {
                if (IsRunning()) return null;
                var psi = new ProcessStartInfo(s.AntiMicroXPath, "--tray --profile \"" + s.AntiMicroXProfile + "\"");
                psi.WorkingDirectory = Path.GetDirectoryName(s.AntiMicroXPath);
                psi.UseShellExecute = false;
                Process.Start(psi).Dispose();
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }

    // ---------------------------------------------------------------- pressing keys for the controller

    // Presses keys, key combos and mouse buttons as if they came from the keyboard and mouse.
    static class Inject
    {
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public INPUTUNION u; }
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        // Lets go of every key and mouse button Windows thinks is still down. Used after AntiMicroX is stopped,
        // since a key it was holding never gets its "up".
        public static void ReleaseHeld()
        {
            var ups = new List<INPUT>();
            int[] buttons = { 0x01, 0x02, 0x04, 0x05, 0x06 };
            uint[] upFlags = { 0x0004, 0x0010, 0x0040, 0x0100, 0x0100 };
            for (int i = 0; i < buttons.Length; i++)
            {
                if ((GetAsyncKeyState(buttons[i]) & 0x8000) == 0) continue;
                var inp = new INPUT(); inp.type = 0; inp.u.mi.dwFlags = upFlags[i];
                if (buttons[i] == 0x05) inp.u.mi.mouseData = 1; else if (buttons[i] == 0x06) inp.u.mi.mouseData = 2;
                ups.Add(inp);
            }
            for (int vk = 0x08; vk <= 0xFE; vk++)
            {
                if (vk == 0x10 || vk == 0x11 || vk == 0x12) continue; // the left/right versions are released instead
                if ((GetAsyncKeyState(vk) & 0x8000) == 0) continue;
                var inp = new INPUT(); inp.type = 1;
                inp.u.ki.wVk = (ushort)vk;
                inp.u.ki.wScan = (ushort)MapVirtualKey((uint)vk, 0);
                inp.u.ki.dwFlags = KEYUP | (IsExtended((Keys)vk) ? EXTENDED : 0);
                ups.Add(inp);
            }
            if (ups.Count > 0) SendInput((uint)ups.Count, ups.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        const uint KEYUP = 0x2, EXTENDED = 0x1;

        static bool IsExtended(Keys k)
        {
            switch (k)
            {
                case Keys.Insert: case Keys.Delete: case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown:
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.RMenu: case Keys.RControlKey:
                case Keys.LWin: case Keys.RWin: case Keys.Apps: case Keys.NumLock: case Keys.Divide: case Keys.PrintScreen:
                    return true;
            }
            return false;
        }

        public static void Key(Keys k, bool down)
        {
            var inp = new INPUT[1];
            inp[0].type = 1;
            inp[0].u.ki.wVk = (ushort)k;
            inp[0].u.ki.wScan = (ushort)MapVirtualKey((uint)k, 0);
            inp[0].u.ki.dwFlags = (down ? 0 : KEYUP) | (IsExtended(k) ? EXTENDED : 0);
            SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void Tap(Keys k) { Key(k, true); Key(k, false); }

        static void Mouse(uint downFlag)
        {
            var inp = new INPUT[2];
            inp[0].type = 0; inp[0].u.mi.dwFlags = downFlag;
            inp[1].type = 0; inp[1].u.mi.dwFlags = downFlag << 1; // the matching "up" flag
            SendInput(2, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        // "Space", "Ctrl+Shift+T", "MediaPlayPause", "BrowserBack", "LeftClick"... Key names are Windows Forms Keys names.
        public static List<string> Parse(string combo)
        {
            var list = new List<string>();
            foreach (var raw in (combo ?? "").Split('+'))
            {
                string t = raw.Trim();
                if (t.Length == 0) continue;
                string l = t.ToLowerInvariant();
                if (l == "ctrl" || l == "control") t = "LControlKey";
                else if (l == "alt") t = "LMenu";
                else if (l == "shift") t = "LShiftKey";
                else if (l == "win" || l == "windows") t = "LWin";
                else if (l == "none" || l == "nothing") continue;
                list.Add(t);
            }
            return list;
        }

        public static void Combo(string combo)
        {
            string c = (combo ?? "").Trim();
            if (c.StartsWith("Run:", StringComparison.OrdinalIgnoreCase))
            {
                // Open an app (set from the toolkit app's "Open an app..." choice).
                try { var proc = Process.Start(new ProcessStartInfo(c.Substring(4).Trim()) { UseShellExecute = true }); if (proc != null) proc.Dispose(); }
                catch (Exception ex) { Log.Write("controller layer: couldn't open " + c.Substring(4).Trim() + ": " + ex.Message); }
                return;
            }
            var keys = new List<Keys>();
            foreach (var t in Parse(combo))
            {
                string l = t.ToLowerInvariant();
                if (l == "leftclick") { Mouse(0x0002); continue; }
                if (l == "rightclick") { Mouse(0x0008); continue; }
                if (l == "middleclick") { Mouse(0x0020); continue; }
                Keys k;
                if (Enum.TryParse(t, true, out k) && k != Keys.None) keys.Add(k & Keys.KeyCode);
                else Log.Write("controller layer: unknown key \"" + t + "\" in LayerTap");
            }
            foreach (var k in keys) Key(k, true);
            for (int i = keys.Count - 1; i >= 0; i--) Key(keys[i], false);
        }
    }

    // ---------------------------------------------------------------- the controller layer

    // Hold a button (LT unless the layout says otherwise) for a second layer of controls:
    //   right stick up / down     volume, smoothly: the further you tilt, the faster it moves
    //   right stick left / right  flip through open windows (Alt+Tab); let go of the button to pick one
    //   a quick tap                does the button's own job (LayerTap, Space for LT)
    // AntiMicroX switches its layout to set 2 while the button is held (its other buttons can do other things
    // there, set from the toolkit app); set 2 leaves the right stick alone so this can use it.
    // Only Xbox-style (XInput) controllers report the stick here, so the layer needs one of those.
    // Watches the Home / Xbox button (Xbox-style controllers report it; a tap is shorter than the main 250 ms tick).
    //   a quick tap  -> Tapped (in a launcher: take the controller back or give it again; elsewhere: HomeTap)
    //   hold it      -> Held   (opens the quick menu)
    // Holding it for several seconds switches most controllers off; the menu just closes when that happens.
    static class HomeButton
    {
        public static volatile bool Watching;     // a launcher is in front: taps toggle the controller mouse
        public static volatile bool HoldEnabled;  // the quick menu is on
        public static volatile bool TapEnabled;   // HomeTap is set
        public static volatile int HoldMs = 450;
        public static volatile bool SeenGuide;    // Home has been seen on an Xbox-style controller
        static int presses;
        public static int Presses { get { return presses; } }
        public static event Action Held, Tapped;
        static Thread thread;

        public static void Start()
        {
            if (thread != null) return;
            thread = new Thread(Run) { IsBackground = true, Name = "home button" };
            thread.Start();
        }

        static void Run()
        {
            bool was = false, fired = false;
            var since = Stopwatch.StartNew();
            var connected = new bool[4];
            var rescan = Stopwatch.StartNew();
            bool scanned = false;
            while (true)
            {
                if (!(Watching || HoldEnabled || TapEnabled) || QuickMenu.IsOpen) { was = true; fired = true; Thread.Sleep(200); continue; } // wait for a fresh press afterwards
                // Empty XInput slots are slow to ask about, so only look for new controllers every couple of seconds.
                bool full = !scanned || rescan.ElapsedMilliseconds > 2000;
                if (full) { rescan.Restart(); scanned = true; }
                bool down = false, any = false;
                for (uint i = 0; i < 4; i++)
                {
                    if (!full && !connected[i]) continue;
                    Controller.XINPUT_STATE s;
                    bool ok = false;
                    try { ok = Controller.ReadXInput(i, out s) == 0; if (ok && (s.Buttons & Controller.GUIDE) != 0) down = true; } catch { }
                    connected[i] = ok;
                    any |= ok;
                }
                if (down && !was) { since.Restart(); fired = false; SeenGuide = true; }
                if (down && !fired && HoldEnabled && since.ElapsedMilliseconds >= HoldMs)
                {
                    fired = true;
                    var h = Held; if (h != null) try { h(); } catch { }
                }
                if (!down && was && !fired)
                {
                    Interlocked.Increment(ref presses);
                    var t = Tapped; if (t != null) try { t(); } catch { }
                }
                was = down;
                Thread.Sleep(any ? 30 : 250);
            }
        }
    }

    class Layer
    {
        public volatile bool Active;           // AntiMicroX running with a layout that has a layer button, no game in front
        public volatile string Button = "LT"; // LT | RT | LB | RB
        public volatile string Tap = "Space";
        public volatile int VolumeSpeed = 50;  // volume percent per second at full tilt

        const short STICK_START = 9000, STICK_REST = 7000, SWITCH_START = 16000, SWITCH_REST = 9000;
        bool held, used, altDown;
        DateTime heldSince;
        ushort buttonsAtPress;
        byte otherTriggerAtPress;
        int axis;                 // 0 = stick at rest, 1 = volume (up/down), 2 = windows (left/right)
        double steps;             // volume steps owed (each volume key press moves Windows' volume by 2)
        DateTime nextFlip;
        bool loggedError;

        public void Start()
        {
            var t = new Thread(Run);
            t.IsBackground = true;
            t.Name = "controller layer";
            t.Start();
        }

        void Run()
        {
            var clock = Stopwatch.StartNew();
            double last = clock.Elapsed.TotalSeconds;
            while (true)
            {
                double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.1, now - last);
                last = now;
                bool pad = false;
                try { pad = Step(dt); }
                catch (Exception ex)
                {
                    if (!loggedError) { Log.Write("controller layer: " + ex.Message); loggedError = true; }
                    Reset();
                }
                Thread.Sleep(Active && pad ? (held ? 10 : 25) : 250);
            }
        }

        bool IsHeld(Controller.XINPUT_STATE s)
        {
            switch (Button)
            {
                case "RT": return s.RT > (held ? 25 : 40);
                case "LB": return (s.Buttons & 0x0100) != 0;
                case "RB": return (s.Buttons & 0x0200) != 0;
                default: return s.LT > (held ? 25 : 40);
            }
        }

        ushort OwnBit { get { return (ushort)(Button == "LB" ? 0x0100 : Button == "RB" ? 0x0200 : 0); } }
        byte OtherTrigger(Controller.XINPUT_STATE s) { return Button == "LT" ? s.RT : Button == "RT" ? s.LT : Math.Max(s.LT, s.RT); }

        // Returns whether an Xbox-style controller is connected.
        bool Step(double dt)
        {
            if (!Active) { Reset(); return false; }
            if (QuickMenu.IsOpen) { Reset(); return true; } // the menu has the sticks
            Controller.XINPUT_STATE cur = new Controller.XINPUT_STATE(), s;
            bool any = false, down = false;
            for (uint i = 0; i < 4; i++)
            {
                if (Controller.ReadXInput(i, out s) != 0) continue;
                if (!any) { cur = s; any = true; }
                if (IsHeld(s)) { cur = s; down = true; break; }
            }
            if (!any) { Reset(); return false; }

            if (down && !held)
            {
                held = true; used = false; heldSince = DateTime.Now;
                buttonsAtPress = (ushort)(cur.Buttons & ~Controller.GUIDE);
                otherTriggerAtPress = OtherTrigger(cur);
                axis = 0;
            }
            else if (!down && held)
            {
                held = false;
                if (altDown) { Inject.Key(Keys.LMenu, false); altDown = false; }
                else if (!used && (DateTime.Now - heldSince).TotalMilliseconds < 400 && Tap.Length > 0) Inject.Combo(Tap);
                axis = 0;
                return true;
            }
            if (!held) return true;

            // Anything else pressed during the hold belongs to the layer, so letting go isn't a tap.
            ushort others = (ushort)(cur.Buttons & ~Controller.GUIDE & ~OwnBit);
            if ((others & ~buttonsAtPress) != 0 || OtherTrigger(cur) > otherTriggerAtPress + 60) used = true;

            int rx = cur.RX, ry = cur.RY;
            int ax = Math.Abs(rx), ay = Math.Abs(ry);
            if (axis == 0)
            {
                if (ay >= STICK_START && ay >= ax) { axis = 1; steps = 1; used = true; }      // first step right away
                else if (ax >= SWITCH_START && ax > ay) { axis = 2; Flip(rx > 0 ? 1 : -1); nextFlip = DateTime.Now.AddMilliseconds(450); used = true; }
            }
            else if (axis == 1)
            {
                if (ay < STICK_REST) axis = 0;
                else
                {
                    double t = Math.Min(1.0, (ay - STICK_START) / (32767.0 - STICK_START));
                    if (t < 0) t = 0;
                    double pctPerSec = 6 + (Math.Max(10, VolumeSpeed) - 6) * t * t;
                    steps += pctPerSec / 2.0 * dt;
                    int dir = ry > 0 ? 1 : -1;
                    int n = 0;
                    while (steps >= 1 && n < 4) { Inject.Tap(dir > 0 ? Keys.VolumeUp : Keys.VolumeDown); steps -= 1; n++; }
                }
            }
            else if (axis == 2)
            {
                if (ax < SWITCH_REST) axis = 0;
                else if (DateTime.Now >= nextFlip) { Flip(rx > 0 ? 1 : -1); nextFlip = DateTime.Now.AddMilliseconds(170); }
            }
            return true;
        }

        // Alt stays down for as long as the layer button is held, so Windows' window switcher stays open.
        void Flip(int dir)
        {
            if (!altDown) { Inject.Key(Keys.LMenu, true); altDown = true; }
            if (dir < 0) Inject.Key(Keys.LShiftKey, true);
            Inject.Tap(Keys.Tab);
            if (dir < 0) Inject.Key(Keys.LShiftKey, false);
        }

        // Leanback Mode is closing: never leave Alt held down.
        public void Shutdown()
        {
            Active = false;
            if (altDown) { try { Inject.Key(Keys.LMenu, false); } catch { } altDown = false; }
        }

        void Reset()
        {
            if (altDown) { try { Inject.Key(Keys.LMenu, false); } catch { } altDown = false; }
            held = false; axis = 0;
        }

        // Which button the AntiMicroX layout holds for set 2 (null = none). Plain text search: no XML library needed.
        public static string FindButton(string profile)
        {
            try
            {
                if (string.IsNullOrEmpty(profile) || !File.Exists(profile)) return null;
                string xml = File.ReadAllText(profile);
                var set = System.Text.RegularExpressions.Regex.Match(xml, "<set index=\"1\">(.*?)</set>", System.Text.RegularExpressions.RegexOptions.Singleline);
                if (!set.Success) return null;
                string[][] candidates =
                {
                    new[] { "LT", "<trigger index=\"5\">", "</trigger>" }, new[] { "RT", "<trigger index=\"6\">", "</trigger>" },
                    new[] { "LB", "<button index=\"10\">", "</button>" }, new[] { "RB", "<button index=\"11\">", "</button>" }
                };
                foreach (var c in candidates)
                {
                    int a = set.Groups[1].Value.IndexOf(c[1], StringComparison.Ordinal);
                    if (a < 0) continue;
                    int b = set.Groups[1].Value.IndexOf(c[2], a, StringComparison.Ordinal);
                    if (b < 0) continue;
                    if (set.Groups[1].Value.Substring(a, b - a).Contains("<setselectcondition>while-held</setselectcondition>")) return c[0];
                }
            }
            catch { }
            return null;
        }
    }

    // ---------------------------------------------------------------- sound outputs (Windows Core Audio)
    // Lists speakers / headphones / TVs, reads and sets which one Windows plays through, and the volume.
    // Setting the default output uses the same interface the Windows sound settings use (IPolicyConfig).

    class SoundDevice { public string Id = "", Name = ""; }

    static class Sound
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCo { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index, out IMMDevice device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }
        [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public int pid; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] struct PROPVARIANT { [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public IntPtr p; }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int GetAt(int i, out PROPERTYKEY key);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
        }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out uint n);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfigClient { }
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr format);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int def, IntPtr format);
            [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpointFormat, IntPtr mixFormat);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int def, IntPtr defaultPeriod, IntPtr minPeriod);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr period);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);

        const int RENDER = 0, ACTIVE = 1, MULTIMEDIA = 1;
        static readonly Guid FriendlyNameKey = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0");
        static Guid volumeIid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static Guid noContext = Guid.Empty;

        static IMMDeviceEnumerator Enumerator() { return (IMMDeviceEnumerator)new MMDeviceEnumeratorCo(); }

        static string NameOf(IMMDevice d)
        {
            IPropertyStore store;
            if (d.OpenPropertyStore(0, out store) != 0 || store == null) return "";
            var key = new PROPERTYKEY { fmtid = FriendlyNameKey, pid = 14 };
            PROPVARIANT v;
            if (store.GetValue(ref key, out v) != 0) return "";
            string name = v.vt == 31 && v.p != IntPtr.Zero ? Marshal.PtrToStringUni(v.p) : "";
            PropVariantClear(ref v);
            Marshal.ReleaseComObject(store);
            return name ?? "";
        }

        // The outputs that are plugged in and switched on (a TV that's off usually isn't listed).
        public static List<SoundDevice> Outputs()
        {
            var list = new List<SoundDevice>();
            var e = Enumerator();
            IMMDeviceCollection all;
            if (e.EnumAudioEndpoints(RENDER, ACTIVE, out all) != 0 || all == null) return list;
            uint n;
            all.GetCount(out n);
            for (uint i = 0; i < n; i++)
            {
                IMMDevice d;
                if (all.Item(i, out d) != 0 || d == null) continue;
                string id;
                if (d.GetId(out id) == 0 && id != null) list.Add(new SoundDevice { Id = id, Name = NameOf(d) });
                Marshal.ReleaseComObject(d);
            }
            Marshal.ReleaseComObject(all);
            Marshal.ReleaseComObject(e);
            return list;
        }

        public static string DefaultId()
        {
            var e = Enumerator();
            IMMDevice d;
            string id = null;
            if (e.GetDefaultAudioEndpoint(RENDER, MULTIMEDIA, out d) == 0 && d != null) { d.GetId(out id); Marshal.ReleaseComObject(d); }
            Marshal.ReleaseComObject(e);
            return id;
        }

        // Sets the output for everything: games and videos, and calls.
        public static string SetDefault(string id)
        {
            object o = new PolicyConfigClient();
            try
            {
                var pc = (IPolicyConfig)o;
                for (int role = 0; role < 3; role++)
                {
                    int hr = pc.SetDefaultEndpoint(id, role);
                    if (hr != 0) return "switching sound output failed (0x" + hr.ToString("X8") + ")";
                }
                return null;
            }
            finally { Marshal.ReleaseComObject(o); }
        }

        // An output a setting names: its id, its exact name, or part of its name ("LG TV").
        public static SoundDevice Find(List<SoundDevice> list, string spec)
        {
            if (string.IsNullOrEmpty(spec)) return null;
            spec = spec.Trim();
            foreach (var d in list) if (d.Id.Equals(spec, StringComparison.OrdinalIgnoreCase)) return d;
            foreach (var d in list) if (d.Name.Equals(spec, StringComparison.OrdinalIgnoreCase)) return d;
            foreach (var d in list) if (d.Name.IndexOf(spec, StringComparison.OrdinalIgnoreCase) >= 0) return d;
            return null;
        }

        static IAudioEndpointVolume Volume(out IMMDevice dev)
        {
            dev = null;
            var e = Enumerator();
            try
            {
                if (e.GetDefaultAudioEndpoint(RENDER, MULTIMEDIA, out dev) != 0 || dev == null) return null;
                object o;
                if (dev.Activate(ref volumeIid, 23, IntPtr.Zero, out o) != 0) return null;
                return (IAudioEndpointVolume)o;
            }
            finally { Marshal.ReleaseComObject(e); }
        }

        // 0..1, or -1 when there's no output.
        public static float GetVolume()
        {
            IMMDevice d;
            var v = Volume(out d);
            float level = -1;
            if (v != null) { v.GetMasterVolumeLevelScalar(out level); Marshal.ReleaseComObject(v); }
            if (d != null) Marshal.ReleaseComObject(d);
            return level;
        }

        public static void SetVolume(float level)
        {
            IMMDevice d;
            var v = Volume(out d);
            if (v != null) { v.SetMasterVolumeLevelScalar(Math.Max(0f, Math.Min(1f, level)), ref noContext); Marshal.ReleaseComObject(v); }
            if (d != null) Marshal.ReleaseComObject(d);
        }

        public static bool GetMute()
        {
            IMMDevice d;
            var v = Volume(out d);
            bool m = false;
            if (v != null) { v.GetMute(out m); Marshal.ReleaseComObject(v); }
            if (d != null) Marshal.ReleaseComObject(d);
            return m;
        }

        public static void SetMute(bool mute)
        {
            IMMDevice d;
            var v = Volume(out d);
            if (v != null) { v.SetMute(mute, ref noContext); Marshal.ReleaseComObject(v); }
            if (d != null) Marshal.ReleaseComObject(d);
        }

        // "LG TV SSCR2 (NVIDIA High Definition Audio)" -> "LG TV SSCR2"
        public static string Short(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int p = name.IndexOf(" (", StringComparison.Ordinal);
            return p > 0 ? name.Substring(0, p) : name;
        }
    }

    // ---------------------------------------------------------------- HDR

    // Turns HDR ("Use HDR" in Windows display settings) on or off for one screen.
    static class Hdr
    {
        [StructLayout(LayoutKind.Sequential)] struct LUID { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] struct HEADER { public int type; public int size; public LUID adapterId; public uint id; }
        [StructLayout(LayoutKind.Sequential)] struct COLOR_INFO { public HEADER h; public uint value; public int encoding; public uint bits; }
        [StructLayout(LayoutKind.Sequential)] struct COLOR_SET { public HEADER h; public uint value; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SOURCE_NAME { public HEADER h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string gdiName; }
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, IntPtr paths, ref uint numModes, IntPtr modes, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME p);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref COLOR_INFO p);
        [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref COLOR_SET p);

        static bool FindTarget(string device, out LUID adapter, out uint target)
        {
            adapter = new LUID(); target = 0;
            if (device == null) return false;
            uint np, nm;
            if (GetDisplayConfigBufferSizes(2, out np, out nm) != 0 || np == 0) return false;
            IntPtr paths = Marshal.AllocHGlobal((int)np * 72), modes = Marshal.AllocHGlobal((int)Math.Max(nm, 1) * 64);
            try
            {
                if (QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return false;
                for (int i = 0; i < np; i++)
                {
                    IntPtr p = new IntPtr(paths.ToInt64() + i * 72);
                    var sn = new SOURCE_NAME();
                    sn.h.type = 1; sn.h.size = Marshal.SizeOf(typeof(SOURCE_NAME));
                    sn.h.adapterId.Low = (uint)Marshal.ReadInt32(p, 0); sn.h.adapterId.High = Marshal.ReadInt32(p, 4);
                    sn.h.id = (uint)Marshal.ReadInt32(p, 8);
                    if (DisplayConfigGetDeviceInfo(ref sn) != 0 || !string.Equals(sn.gdiName, device, StringComparison.OrdinalIgnoreCase)) continue;
                    adapter.Low = (uint)Marshal.ReadInt32(p, 20); adapter.High = Marshal.ReadInt32(p, 24);
                    target = (uint)Marshal.ReadInt32(p, 28);
                    return true;
                }
            }
            finally { Marshal.FreeHGlobal(paths); Marshal.FreeHGlobal(modes); }
            return false;
        }

        // -1 = the screen can't do HDR (or isn't connected), 0 = off, 1 = on.
        public static int State(string device)
        {
            LUID a; uint t;
            if (!FindTarget(device, out a, out t)) return -1;
            var ci = new COLOR_INFO();
            ci.h.type = 9; ci.h.size = Marshal.SizeOf(typeof(COLOR_INFO)); ci.h.adapterId = a; ci.h.id = t;
            if (DisplayConfigGetDeviceInfo(ref ci) != 0) return -1;
            bool supported = (ci.value & 1) != 0, forcedOff = (ci.value & 8) != 0;
            if (!supported || forcedOff) return -1;
            return (ci.value & 2) != 0 ? 1 : 0;
        }

        public static string Set(string device, bool on)
        {
            LUID a; uint t;
            if (!FindTarget(device, out a, out t)) return "screen not found";
            var cs = new COLOR_SET();
            cs.h.type = 10; cs.h.size = Marshal.SizeOf(typeof(COLOR_SET)); cs.h.adapterId = a; cs.h.id = t;
            cs.value = on ? 1u : 0u;
            int err = DisplayConfigSetDeviceInfo(ref cs);
            return err == 0 ? null : "switching HDR failed (error " + err + ")";
        }
    }

    // ---------------------------------------------------------------- touch keyboard

    static class TouchKeyboard
    {
        [ComImport, Guid("4CE576FA-83DC-4F88-951C-9D0782B4E376")] class UIHostNoLaunch { }
        [ComImport, Guid("37C994E7-432B-4834-A2F7-DCE1F13B834B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITipInvocation { void Toggle(IntPtr hwnd); }
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();

        // Shows the Windows touch keyboard (or hides it if it's up). Falls back to the classic on-screen keyboard.
        public static void Toggle()
        {
            try
            {
                object o = new UIHostNoLaunch();
                ((ITipInvocation)o).Toggle(GetDesktopWindow());
                Marshal.ReleaseComObject(o);
                return;
            }
            catch { } // the touch keyboard's host isn't running yet
            try
            {
                string tip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), @"microsoft shared\ink\TabTip.exe");
                if (File.Exists(tip)) { using (Process.Start(new ProcessStartInfo(tip) { UseShellExecute = true })) { } return; }
                using (Process.Start(new ProcessStartInfo("osk.exe") { UseShellExecute = true })) { }
            }
            catch (Exception ex) { Log.Write("couldn't open the touch keyboard: " + ex.Message); }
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

    // ---------------------------------------------------------------- quick menu

    // ======================================================================
    // <oyster-menu> Tray right-click menus drawn like Windows 11's own taskbar menus (the volume icon's,
    // for one). The same class is in the toolkit, Sound Mixer and Leanback, so keep the copies identical.
    //   - solid surface, 8 px rounded corners with Windows' own border and shadow
    //   - 32 px rows, 16 px Segoe Fluent glyphs in a 40 px gutter, 14 px Segoe UI Variable text
    //   - a soft rounded hover fill inset 4 px, full-width hairline separators
    //   - the same background as the toolkit's panels and Sound Mixer: the app's light or dark mode, with the
    //     chosen accent washed in from the top (solid, never see-through), so every tool's menus match
    //   - opens centred over the clicked icon, 12 px above the taskbar, rising and fading in
    // Every size is in 96-dpi pixels, scaled to the screen's DPI, and the menu is always kept on screen.
    // ======================================================================
    class ModernMenuRenderer : WF.ToolStripProfessionalRenderer
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        // Set by an app that has its own "Motion" switch turned off.
        public static bool Motion = true;
        // The colour of the "update ready" dot. Apps with their own accent colour set this.
        public static Func<SD.Color> AccentSource = null;
        // The app's own light or dark mode and accent, for the menu's background. Left unset (Leanback), the menu
        // reads the toolkit's Theme and Accent settings itself, the way Sound Mixer does, so every tool matches.
        public static Func<bool> DarkSource = null;
        public static Func<SD.Color> WashSource = null;

        static bool dark;
        static float scale = 1f;
        static SD.Font iconFont, arrowFont, textFont;
        static float fontScale;

        public static void Style(WF.ToolStripDropDown m, bool glyphs)
        {
            m.Renderer = new ModernMenuRenderer();
            var dm = m as WF.ToolStripDropDownMenu;
            if (dm != null) { dm.ShowImageMargin = false; dm.ShowCheckMargin = false; } // the gutter is drawn here, not by WinForms
            m.DropShadowEnabled = true;
            m.HandleCreated += delegate { Frame(m); };
            m.Opening += delegate { Dress(m); Measure(m); };
            m.Closed += delegate { HideTip(); };
            Animate(m, m is WF.ContextMenuStrip);
        }

        // Shows a tray menu where Windows shows its own: centred on the pointer, just above (or beside) the
        // taskbar, all of it on screen. Some window of ours has to be in front first, or a click elsewhere
        // doesn't close the menu.
        static WF.Form owner;
        public static void ShowAtCursor(WF.ContextMenuStrip menu)
        {
            if (owner == null)
            {
                owner = new WF.Form { ShowInTaskbar = false, FormBorderStyle = WF.FormBorderStyle.None, StartPosition = WF.FormStartPosition.Manual, Location = new SD.Point(-32000, -32000), Size = new SD.Size(1, 1), Opacity = 0 };
                var h = owner.Handle; // create the window without showing it
            }
            SetForegroundWindow(owner.Handle);
            ShowFitted(menu, WF.Cursor.Position);
        }

        public static void ShowFitted(WF.ToolStripDropDown m, SD.Point at)
        {
            Prepare(m);
            var size = Measure(m);
            var scr = WF.Screen.FromPoint(at);
            var wa = scr.WorkingArea;
            var b = scr.Bounds;
            int gap = Px(12), edge = Px(8);
            int x = at.X - size.Width / 2, y = at.Y - size.Height - gap;
            if (wa.Bottom < b.Bottom && at.Y >= wa.Bottom) y = wa.Bottom - size.Height - gap;   // taskbar at the bottom
            else if (wa.Top > b.Top && at.Y < wa.Top) y = wa.Top + gap;                          // at the top
            else if (wa.Left > b.Left && at.X < wa.Left) { x = wa.Left + gap; y = at.Y - size.Height / 2; }   // on the left
            else if (wa.Right < b.Right && at.X >= wa.Right) { x = wa.Right - size.Width - gap; y = at.Y - size.Height / 2; } // on the right
            else if (y < wa.Top + edge) y = at.Y + gap;                                          // no room above the pointer
            x = Math.Max(wa.Left + edge, Math.Min(x, wa.Right - edge - size.Width));
            y = Math.Max(wa.Top + edge, Math.Min(y, wa.Bottom - edge - size.Height));
            m.Show(new SD.Point(x, y));
        }

        static int Px(double v) { return (int)Math.Round(v * scale); }

        static void ReadLook()
        {
            // The menus wear the toolkit's own background (its panels and Sound Mixer's), so they follow the app's
            // light or dark mode and the chosen accent rather than the taskbar.
            SD.Color accent;
            ToolkitLook(out dark, out accent);
            if (DarkSource != null) try { dark = DarkSource(); } catch { }
            if (WashSource != null) try { accent = WashSource(); } catch { }
            Wash(accent);
            try { using (var g = SD.Graphics.FromHwnd(IntPtr.Zero)) scale = Math.Max(1f, g.DpiX / 96f); } catch { scale = 1f; }
            if (textFont == null || fontScale != scale)
            {
                // 14 px text and 16 px glyphs, as in Windows' own menus. Points scale with the DPI by themselves.
                fontScale = scale;
                // Segoe UI, not Segoe UI Variable: this menu is drawn with GDI, which leans on a font's hinting to fit
                // letters to the pixel grid. Segoe UI Variable is made for Windows' newer text engine and has little
                // hinting, so through GDI it came out chunky. Windows' own GDI menus use Segoe UI for the same reason.
                string face = "Segoe UI";
                textFont = new SD.Font(face, 10.5f);
                string icons = Has("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
                iconFont = new SD.Font(icons, 12f);
                arrowFont = new SD.Font(icons, 9f);
            }
        }

        // The toolkit's Theme (System, Light, Dark) and Accent (Windows or #RRGGBB), read as Sound Mixer reads them.
        static void ToolkitLook(out bool isDark, out SD.Color accent)
        {
            string mode = "System", key = "Windows";
            tint = 1;
            try
            {
                string ini = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OysterToolkit", "settings.ini");
                if (System.IO.File.Exists(ini))
                    foreach (var raw in System.IO.File.ReadAllLines(ini))
                    {
                        string line = raw.Trim();
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                        if (k.Equals("Theme", StringComparison.OrdinalIgnoreCase)) mode = v;
                        else if (k.Equals("Accent", StringComparison.OrdinalIgnoreCase)) key = v;
                        else if (k.Equals("Tint", StringComparison.OrdinalIgnoreCase)) tint = TintAmount(v);
                    }
            }
            catch { }
            isDark = mode == "Dark";
            if (mode != "Dark" && mode != "Light")
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    {
                        object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                        isDark = v is int && (int)v == 0;
                    }
                }
                catch { }
            }
            accent = SD.Color.Empty;
            if (key.StartsWith("#") && key.Length == 7)
                try { accent = SD.Color.FromArgb(Convert.ToInt32(key.Substring(1, 2), 16), Convert.ToInt32(key.Substring(3, 2), 16), Convert.ToInt32(key.Substring(5, 2), 16)); } catch { }
            if (accent.IsEmpty) accent = WindowsAccent();
        }

        // Sound Mixer's panel colour, with a wash of the accent at the top fading into it down the menu (Look.Apply in
        // SoundMixer.cs and Theme.FlyoutWash / MenuWash in OysterToolkit.cs use the same numbers: keep them in step).
        // The toolkit's Tint setting (Appearance) says how strong the wash is: None 0, A little 1, More 1.5.
        static SD.Color washTop = SD.Color.FromArgb(0xF9, 0xF9, 0xF9), washBg = SD.Color.FromArgb(0xF9, 0xF9, 0xF9);
        static double tint = 1;
        public static double TintAmount(string v) { return "Off".Equals(v, StringComparison.OrdinalIgnoreCase) ? 0 : "Rich".Equals(v, StringComparison.OrdinalIgnoreCase) ? 1.5 : 1; }
        static void Wash(SD.Color accent)
        {
            if (dark && Luma(accent) < 0.18) accent = Mix(accent, SD.Color.White, 0.3);
            washBg = dark ? SD.Color.FromArgb(0x23, 0x23, 0x29) : SD.Color.FromArgb(0xFB, 0xFB, 0xFD);
            washTop = Mix(accent, washBg, 1 - (dark ? Math.Min(0.25, 0.20 * tint) : 0.12 * tint));
        }

        static SD.Color Mix(SD.Color a, SD.Color b, double t)
        {
            return SD.Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        static double Luma(SD.Color c) { return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0; }
        static double Lin(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        static double Contrast(SD.Color a, SD.Color b)
        {
            double la = 0.2126 * Lin(a.R) + 0.7152 * Lin(a.G) + 0.0722 * Lin(a.B), lb = 0.2126 * Lin(b.R) + 0.7152 * Lin(b.G) + 0.0722 * Lin(b.B);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }
        // A see-through fill (hover, separator) as it comes out on a background.
        static SD.Color Over(SD.Color bg, SD.Color fill)
        {
            double a = fill.A / 255.0;
            return SD.Color.FromArgb((int)Math.Round(bg.R + (fill.R - bg.R) * a), (int)Math.Round(bg.G + (fill.G - bg.G) * a), (int)Math.Round(bg.B + (fill.B - bg.B) * a));
        }

        // For the self-tests: every text colour of the menu against every background it can sit on (top and foot of the
        // wash, with and without the hover fill), in light and dark, with accents from pale to deep. Text needs 4.5 to 1,
        // the arrow and check glyphs 3 to 1 (WCAG). Returns what falls short.
        public static List<string> ContrastProblems()
        {
            var bad = new List<string>();
            bool keepDark = dark; SD.Color keepTop = washTop, keepBg = washBg; double keepTint = tint;
            tint = 1.5; // the strongest wash (Tint: More) is the hardest on the text
            try
            {
                foreach (bool d in new[] { false, true })
                    foreach (var hex in new[] { "3B6CF6", "D98E04", "FFD400", "E5484D", "0B1A5C", "FFFFFF", "000000", "2E9E62", "C95FD0", "20B8A0" })
                    {
                        dark = d;
                        Wash(SD.Color.FromArgb(Convert.ToInt32(hex, 16) | unchecked((int)0xFF000000)));
                        foreach (var bg in new[] { washTop, washBg, Over(washTop, Hot), Over(washBg, Hot), Over(washTop, Down) })
                        {
                            double t = Contrast(Fg, bg), s = Contrast(Sub, bg);
                            if (t < 4.5) bad.Add((d ? "dark" : "light") + " #" + hex + ": menu text " + t.ToString("0.00") + " to 1");
                            if (s < 3.0) bad.Add((d ? "dark" : "light") + " #" + hex + ": menu arrow " + s.ToString("0.00") + " to 1");
                        }
                    }
            }
            finally { dark = keepDark; washTop = keepTop; washBg = keepBg; tint = keepTint; }
            return bad;
        }

        // ---- tooltips: drawn here in Windows 11's own tooltip look (WinForms would show the old yellow box)
        sealed class TipForm : WF.Form
        {
            public string Text2 = "";
            public TipForm()
            {
                // Not TopMost = true: WinForms gives a TopMost form the focus each time it's shown, ShowWithoutActivation
                // or not. That made the tooltip the active window, so the menu under it closed by itself (its owner had
                // lost the focus) the moment the tooltip appeared. The tooltip is put on top in ShowTip instead.
                FormBorderStyle = WF.FormBorderStyle.None; ShowInTaskbar = false; StartPosition = WF.FormStartPosition.Manual;
                SetStyle(WF.ControlStyles.OptimizedDoubleBuffer | WF.ControlStyles.AllPaintingInWmPaint | WF.ControlStyles.UserPaint, true);
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_TOPMOST
            protected override WF.CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x08; return cp; } }
            protected override void OnPaint(WF.PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(dark ? SD.Color.FromArgb(0x2C, 0x2C, 0x2C) : SD.Color.FromArgb(0xF9, 0xF9, 0xF9));
                using (var pen = new SD.Pen(dark ? SD.Color.FromArgb(0x45, 0x45, 0x45) : SD.Color.FromArgb(0xE0, 0xE0, 0xE0)))
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                var ink = dark ? SD.Color.White : SD.Color.FromArgb(0x1B, 0x1B, 0x1B);
                var box = new SD.Rectangle(Px(9), Px(5), Width - Px(18), Height - Px(10));
                WF.TextRenderer.DrawText(g, Text2, tipFont, box, ink, WF.TextFormatFlags.WordBreak | WF.TextFormatFlags.NoPadding | WF.TextFormatFlags.Left | WF.TextFormatFlags.Top);
            }
        }

        static TipForm tipForm;
        static WF.Timer tipTimer;
        static WF.ToolStripItem tipItem;
        static SD.Font tipFont;
        static readonly HashSet<WF.ToolStripItem> tipHooked = new HashSet<WF.ToolStripItem>();

        static void HookTips(WF.ToolStripDropDown m)
        {
            m.ShowItemToolTips = false;
            foreach (WF.ToolStripItem it in m.Items)
            {
                if (!tipHooked.Add(it)) continue;
                it.MouseEnter += TipEnter;
                it.MouseLeave += delegate { HideTip(); };
                it.MouseDown += delegate { HideTip(); };
            }
        }

        static void TipEnter(object sender, EventArgs e)
        {
            var it = sender as WF.ToolStripItem;
            HideTip();
            if (it == null || string.IsNullOrEmpty(it.ToolTipText)) return;
            tipItem = it;
            if (tipTimer == null)
            {
                tipTimer = new WF.Timer { Interval = 500 };
                tipTimer.Tick += delegate { tipTimer.Stop(); ShowTip(); };
            }
            tipTimer.Stop();
            tipTimer.Start();
        }

        // For the self-tests: whether a menu item's tooltip is on screen now.
        public static string TipNote; // why the last tooltip didn't show, for the self-tests
        public static bool TipShowing { get { return tipForm != null && tipForm.Visible; } }
        // For the self-tests: what happens when the pointer comes to rest on an item.
        public static void TestHover(WF.ToolStripItem it) { TipEnter(it, EventArgs.Empty); }

        static void HideTip()
        {
            if (tipTimer != null) tipTimer.Stop();
            tipItem = null;
            if (tipForm != null && tipForm.Visible) tipForm.Hide();
        }

        static void ShowTip()
        {
            var it = tipItem;
            if (it == null || it.Owner == null || !it.Owner.Visible || !it.Selected)
            {
                TipNote = it == null ? "no item" : it.Owner == null ? "no menu" : !it.Owner.Visible ? "menu hidden" : "item not selected";
                return;
            }
            try
            {
                ReadLook();
                if (tipFont == null || tipFont.Size != 9f) tipFont = new SD.Font("Segoe UI", 9f);
                if (tipForm == null) { tipForm = new TipForm(); var h = tipForm.Handle; try { int r = 3; DwmSetWindowAttribute(h, 33, ref r, 4); } catch { } }
                tipForm.Text2 = it.ToolTipText;
                var text = WF.TextRenderer.MeasureText(it.ToolTipText, tipFont, new SD.Size(Px(304), 0), WF.TextFormatFlags.WordBreak | WF.TextFormatFlags.NoPadding);
                var size = new SD.Size(text.Width + Px(18), text.Height + Px(10));
                var r2 = it.Owner.RectangleToScreen(it.Bounds);
                var wa = WF.Screen.FromRectangle(r2).WorkingArea;
                int gap = Px(6);
                int x = r2.Left + (r2.Width - size.Width) / 2, y = r2.Top - size.Height - gap;
                if (y < wa.Top) y = r2.Bottom + gap;
                x = Math.Max(wa.Left, Math.Min(x, wa.Right - size.Width));
                tipForm.SetBounds(x, y, size.Width, size.Height);
                tipForm.Invalidate();
                if (!tipForm.Visible) tipForm.Show();
                // Above the menu (which is topmost too and may be newer), without taking the focus.
                SetWindowPos(tipForm.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // HWND_TOPMOST; NOSIZE | NOMOVE | NOACTIVATE
            }
            catch (Exception ex) { TipNote = ex.GetType().Name + ": " + ex.Message; }
        }

        static bool Has(string face)
        {
            foreach (var f in SD.FontFamily.Families) if (f.Name == face) return true;
            return false;
        }

        // Rounded corners, and a dark or light frame, from the window manager (Windows 11).
        static readonly Dictionary<IntPtr, bool> rounded = new Dictionary<IntPtr, bool>();
        static void Frame(WF.ToolStripDropDown m)
        {
            bool round = false;
            try { int r = 2; round = DwmSetWindowAttribute(m.Handle, 33, ref r, 4) == 0; } catch { }
            try { int d = dark ? 1 : 0; DwmSetWindowAttribute(m.Handle, 20, ref d, 4); } catch { }
            try { int c = ToRef(Border); DwmSetWindowAttribute(m.Handle, 34, ref c, 4); } catch { }
            rounded[m.Handle] = round;
        }

        static int ToRef(SD.Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        static void Prepare(WF.ToolStripDropDown m)
        {
            Dress(m);
            foreach (WF.ToolStripItem it in m.Items)
            {
                var mi = it as WF.ToolStripMenuItem;
                if (mi != null && mi.HasDropDownItems) { Dress(mi.DropDown); Measure(mi.DropDown); }
            }
        }

        // Sizes the menu to its rows exactly (WinForms' own measure ignores rows of a fixed size), and every row
        // to the menu's full width, so the marks at the right end are never cut off.
        static SD.Size Measure(WF.ToolStripDropDown m)
        {
            m.PerformLayout();
            int w = 0, h = m.Padding.Vertical;
            foreach (WF.ToolStripItem it in m.Items)
            {
                if (!it.Available) continue;
                w = Math.Max(w, it.Width);
                h += it.Height;
            }
            var size = new SD.Size(w + m.Padding.Horizontal, h);
            if (m.AutoSize) m.AutoSize = false;
            if (m.Size != size) m.Size = size;
            m.PerformLayout();
            // WinForms can keep the menu a little wider than asked; the rows then stretch to it, so the
            // hover fill keeps the same 4 px inset on both sides.
            int full = Math.Max(w, m.ClientSize.Width - m.Padding.Horizontal);
            foreach (WF.ToolStripItem it in m.Items) if (it.Available && !(it is WF.ToolStripSeparator) && it.Width != full) it.Width = full;
            return size;
        }

        // A gutter for glyphs or check marks when any row has one; text then lines up after it.
        static bool Gutter(WF.ToolStripDropDown m)
        {
            foreach (WF.ToolStripItem it in m.Items)
            {
                var mi = it as WF.ToolStripMenuItem;
                if (it.Tag is string || (mi != null && mi.Checked)) return true;
            }
            return false;
        }

        static readonly Dictionary<WF.ToolStrip, bool> gutters = new Dictionary<WF.ToolStrip, bool>();
        static int TextLeft(WF.ToolStrip m) { bool on; return Px(m != null && gutters.TryGetValue(m, out on) && on ? 40 : 12) + Lane(m); }

        // A menu whose submenus open to the left shows their arrows on the left, pointing left, as Windows does: every
        // row moves over by a narrow lane for the arrow. The menu keeps its width (the room on the right that the
        // arrow used is still there), so nothing jumps when the side is picked.
        static readonly Dictionary<WF.ToolStrip, bool> lanes = new Dictionary<WF.ToolStrip, bool>();
        static int Lane(WF.ToolStrip m) { bool on; return m != null && lanes.TryGetValue(m, out on) && on ? Px(14) : 0; }
        static bool OpensLeft(WF.ToolStripMenuItem mi) { return mi != null && mi.HasDropDownItems && mi.DropDownDirection == WF.ToolStripDropDownDirection.Left; }

        static void Dress(WF.ToolStripDropDown m)
        {
            HookTips(m);
            ReadLook();
            if (m.IsHandleCreated) Frame(m);
            gutters[m] = Gutter(m);
            m.Opened -= PickSides; m.Opened += PickSides;
            m.Font = textFont;
            m.BackColor = Bg;
            m.ForeColor = Fg;
            var pad = new WF.Padding(0, Px(2), 0, Px(2));
            if (m.Padding != pad) m.Padding = pad;
            bool gutter; gutters.TryGetValue(m, out gutter);
            int width = Px(160), left = Px(gutter ? 40 : 12);
            bool subs = false;
            foreach (WF.ToolStripItem it in m.Items)
            {
                var sub = it as WF.ToolStripMenuItem;
                if (sub != null && it.Available && sub.HasDropDownItems) subs = true;
            }
            foreach (WF.ToolStripItem it in m.Items)
            {
                var mi = it as WF.ToolStripMenuItem;
                if (mi == null || !it.Available) continue;
                // Room on the right for the submenu arrow, a check mark (when there's no gutter) or the update dot,
                // and in a menu with submenus, room for the arrow lane on the left too (see Lane), so no row is cut off.
                bool marks = mi.HasDropDownItems || it.AccessibleDescription == "dot" || (mi.Checked && it.Tag is string);
                int w = left + WF.TextRenderer.MeasureText(it.Text ?? "", textFont, SD.Size.Empty, WF.TextFormatFlags.SingleLine | WF.TextFormatFlags.NoPadding).Width + Px(marks ? 48 : subs ? 34 : 20);
                width = Math.Max(width, w);
            }
            foreach (WF.ToolStripItem it in m.Items)
            {
                it.ForeColor = Fg;
                it.Margin = WF.Padding.Empty;
                it.AutoSize = false;
                if (it.Font != textFont) it.Font = textFont; // one weight for every row, as in Windows' menus
                int h = it is WF.ToolStripSeparator ? Px(3) : Px(32);
                var sz = new SD.Size(width, h);
                if (it.Size != sz) it.Size = sz;
                var mi = it as WF.ToolStripMenuItem;
                if (mi != null && mi.HasDropDownItems && mi.DropDown != m) mi.DropDown.BackColor = Bg;
                if (mi != null) { mi.DropDownOpening -= PickSide; mi.DropDownOpening += PickSide; }
            }
        }

        // A submenu opens to the right of its menu when it fits there on the menu's own screen, and to the left
        // when it doesn't, as Windows' own menus do. WinForms only checks for room on the screen the submenu
        // would land on, so a menu near the right edge of one monitor opened its submenu onto the next one.
        static void PickSide(object sender, EventArgs e)
        {
            var mi = sender as WF.ToolStripMenuItem;
            if (mi == null || mi.Owner == null || !mi.HasDropDownItems) return;
            try { mi.DropDownDirection = Side(mi); }
            catch { }
            var owner = mi.Owner as WF.ToolStripDropDown;
            if (owner != null) SetLane(owner);
        }

        static WF.ToolStripDropDownDirection Side(WF.ToolStripMenuItem mi)
        {
            var menu = mi.Owner.RectangleToScreen(mi.Owner.ClientRectangle);
            var wa = WF.Screen.FromRectangle(menu).WorkingArea;
            Dress(mi.DropDown);
            int w = Measure(mi.DropDown).Width; // its rows may have been filled in just now
            bool right = menu.Right + w <= wa.Right, left = menu.Left - w >= wa.Left;
            return right || !left ? WF.ToolStripDropDownDirection.Right : WF.ToolStripDropDownDirection.Left;
        }

        // As soon as a menu is on screen, pick each submenu's side, so its arrow is drawn on that side from the start.
        static void PickSides(object sender, EventArgs e)
        {
            var m = sender as WF.ToolStripDropDown;
            if (m == null) return;
            try
            {
                foreach (WF.ToolStripItem it in m.Items)
                {
                    var mi = it as WF.ToolStripMenuItem;
                    if (mi != null && it.Available && mi.HasDropDownItems) mi.DropDownDirection = Side(mi);
                }
            }
            catch { }
            SetLane(m);
        }

        static void SetLane(WF.ToolStripDropDown m)
        {
            bool any = false;
            foreach (WF.ToolStripItem it in m.Items)
                if (it.Available && OpensLeft(it as WF.ToolStripMenuItem)) any = true;
            bool was;
            if (lanes.TryGetValue(m, out was) && was == any) return;
            lanes[m] = any;
            m.Invalidate();
        }


        // The menu's surface is the toolkit's wash (see Wash); hover, press and separators are Windows 11's own
        // see-through fills over it, so they sit as lightly on any accent as they do on Windows' plain grey.
        static SD.Color Bg { get { return washBg; } }
        static SD.Color Fg { get { return dark ? SD.Color.White : SD.Color.FromArgb(0x1B, 0x1B, 0x1B); } }
        static SD.Color Dim { get { return dark ? SD.Color.FromArgb(0x79, 0x79, 0x79) : SD.Color.FromArgb(0x9F, 0x9F, 0x9F); } }
        static SD.Color Sub { get { return dark ? SD.Color.FromArgb(0xC5, 0xC5, 0xC5) : SD.Color.FromArgb(0x5F, 0x5F, 0x5F); } }
        static SD.Color Hot { get { return dark ? SD.Color.FromArgb(0x0F, 255, 255, 255) : SD.Color.FromArgb(0x0A, 0, 0, 0); } }
        static SD.Color Down { get { return dark ? SD.Color.FromArgb(0x0B, 255, 255, 255) : SD.Color.FromArgb(0x06, 0, 0, 0); } }
        static SD.Color Line { get { return dark ? SD.Color.FromArgb(0x16, 255, 255, 255) : SD.Color.FromArgb(0x0F, 0, 0, 0); } }
        static SD.Color Border { get { return dark ? SD.Color.FromArgb(0x1C, 0x1C, 0x1C) : SD.Color.FromArgb(0xE0, 0xE0, 0xE0); } }

        static SD.Color AccentNow()
        {
            if (AccentSource != null) try { return AccentSource(); } catch { }
            return WindowsAccent();
        }

        static SD.Color WindowsAccent()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    object v = k == null ? null : k.GetValue("AccentColor");
                    if (v is int) { uint abgr = unchecked((uint)(int)v); return SD.Color.FromArgb((int)(abgr & 0xFF), (int)((abgr >> 8) & 0xFF), (int)((abgr >> 16) & 0xFF)); }
                }
            }
            catch { }
            return SD.Color.FromArgb(0x00, 0x67, 0xC0);
        }

        static SD.Drawing2D.GraphicsPath Round(SD.RectangleF r, float radius)
        {
            float d = radius * 2;
            var p = new SD.Drawing2D.GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // The glyph is drawn smoothed, and the setting is put back afterwards: TextRenderer takes its font quality from
        // the Graphics it draws on, so a row's words drawn after its glyph came out in plain grey smoothing instead of
        // ClearType (blocky, heavier letters on every row with an icon; rows without one, like a submenu's, were crisp).
        static void Glyph(SD.Graphics g, string glyph, SD.Font font, SD.Color c, SD.RectangleF r)
        {
            var was = g.TextRenderingHint;
            g.TextRenderingHint = SD.Text.TextRenderingHint.AntiAliasGridFit;
            try
            {
                using (var b = new SD.SolidBrush(c))
                using (var sf = new SD.StringFormat(SD.StringFormat.GenericTypographic) { Alignment = SD.StringAlignment.Center, LineAlignment = SD.StringAlignment.Center })
                    g.DrawString(glyph, font, b, r, sf);
            }
            finally { g.TextRenderingHint = was; }
        }

        protected override void OnRenderToolStripBackground(WF.ToolStripRenderEventArgs e)
        {
            // One gradient for the whole menu, however much of it is being repainted, so a hovered row never shows a seam.
            var strip = e.ToolStrip;
            var full = new SD.Rectangle(0, -1, Math.Max(1, strip.Width), Math.Max(1, strip.Height) + 2);
            using (var b = new SD.Drawing2D.LinearGradientBrush(full, washTop, washBg, SD.Drawing2D.LinearGradientMode.Vertical))
                e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        // Windows 11 draws the rounded border itself. Older Windows gets a plain hairline.
        protected override void OnRenderToolStripBorder(WF.ToolStripRenderEventArgs e)
        {
            bool round;
            if (e.ToolStrip.IsHandleCreated && rounded.TryGetValue(e.ToolStrip.Handle, out round) && round) return;
            using (var pen = new SD.Pen(Border)) e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(WF.ToolStripItemRenderEventArgs e)
        {
            var it = e.Item;
            var g = e.Graphics;
            g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
            var mi = it as WF.ToolStripMenuItem;
            bool open = mi != null && mi.DropDown.Visible;
            if ((it.Selected || open) && it.Enabled)
            {
                var r = new SD.RectangleF(Px(4), Px(2) - 0.5f, it.Width - Px(8), it.Height - Px(4));
                using (var path = Round(r, Px(4)))
                using (var b = new SD.SolidBrush(it.Pressed ? Down : Hot)) g.FillPath(b, path);
            }
            string glyph = it.Tag as string;
            int lane = Lane(it.Owner);
            bool leftArrow = OpensLeft(mi);
            if (!string.IsNullOrEmpty(glyph)) Glyph(g, glyph, iconFont, it.Enabled ? Fg : Dim, new SD.RectangleF(Px(12) + lane, 0, Px(16), it.Height));
            int right = (it.Owner != null ? Math.Min(it.Width, it.Owner.ClientSize.Width - it.Bounds.X) : it.Width) - Px(12);
            if (it.AccessibleDescription == "dot")
                using (var b = new SD.SolidBrush(AccentNow()))
                    g.FillEllipse(b, right - Px(mi != null && mi.HasDropDownItems && !leftArrow ? 24 : 8), it.Height / 2f - Px(4), Px(8), Px(8));
            if (leftArrow)
                Glyph(g, "\uE76B", arrowFont, it.Enabled ? Sub : Dim, new SD.RectangleF(Px(5), 0, Px(14), it.Height));
            else if (mi != null && mi.HasDropDownItems)
                Glyph(g, "\uE76C", arrowFont, it.Enabled ? Sub : Dim, new SD.RectangleF(right - Px(16), 0, Px(16), it.Height));
            if (mi != null && mi.Checked)
            {
                // In the gutter when the row has no glyph (as Windows does); otherwise at the right end.
                bool inGutter = !(it.Tag is string);
                var r = inGutter ? new SD.RectangleF(Px(12) + lane, 0, Px(16), it.Height) : new SD.RectangleF(right - Px(16), 0, Px(16), it.Height);
                Glyph(g, "\uE73E", iconFont, it.Enabled ? Fg : Dim, r);
            }
        }

        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
        {
            var it = e.Item;
            if (it is WF.ToolStripSeparator) return;
            int left = TextLeft(it.Owner);
            var r = new SD.Rectangle(left, 0, it.Width - left - Px(12), it.Height - Px(1));
            // Windows' own text smoothing (ClearType where it's on), like Windows' menus, on every row.
            e.Graphics.TextRenderingHint = SD.Text.TextRenderingHint.SystemDefault;
            WF.TextRenderer.DrawText(e.Graphics, it.Text ?? "", it.Font, r, it.Enabled ? Fg : Dim,
                WF.TextFormatFlags.Left | WF.TextFormatFlags.VerticalCenter | WF.TextFormatFlags.SingleLine | WF.TextFormatFlags.NoPadding | WF.TextFormatFlags.HidePrefix);
        }

        protected override void OnRenderArrow(WF.ToolStripArrowRenderEventArgs e) { }
        protected override void OnRenderItemCheck(WF.ToolStripItemImageRenderEventArgs e) { }
        protected override void OnRenderImageMargin(WF.ToolStripRenderEventArgs e) { }

        // Glyphs (each item's Tag, a Segoe Fluent character) are drawn with the row background, in the gutter.
        protected override void OnRenderItemImage(WF.ToolStripItemImageRenderEventArgs e) { }
        protected override void OnRenderItemBackground(WF.ToolStripItemRenderEventArgs e) { }
        protected override void OnRenderToolStripContentPanelBackground(WF.ToolStripContentPanelRenderEventArgs e) { }

        protected override void OnRenderSeparator(WF.ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new SD.Pen(Line)) e.Graphics.DrawLine(p, 0, y, e.Item.Width, y);
        }

        // ---- opening and closing: up and in like Windows' own menus, out with a quick fade.

        static bool MotionOn
        {
            get
            {
                if (!Motion) return false;
                try { return WF.SystemInformation.IsMenuAnimationEnabled || WF.SystemInformation.UIEffectsEnabled; } catch { return true; }
            }
        }

        static double Ease(double t) { t = Math.Max(0, Math.Min(1, t)); return 1 - Math.Pow(1 - t, 3); }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);

        // Windows draws text in a see-through (layered) window without ClearType, so the fade in left the words
        // a little soft. Once the menu is fully shown it becomes an ordinary window and repaints with crisp text;
        // a fade (in or out) makes it see-through again first, at its current opacity, so nothing blinks.
        static void Layered(WF.ToolStripDropDown m, bool on)
        {
            if (m.IsDisposed || !m.IsHandleCreated) return;
            int ex = GetWindowLong(m.Handle, -20), want = on ? ex | 0x80000 : ex & ~0x80000;
            if (want == ex) return;
            SetWindowLong(m.Handle, -20, want);
            if (on) SetLayeredWindowAttributes(m.Handle, 0, (byte)Math.Round(255 * Math.Max(0.0, Math.Min(1.0, m.Opacity))), 2);
        }
        static void Crisp(WF.ToolStripDropDown m)
        {
            if (m.IsDisposed || !m.IsHandleCreated) return;
            Layered(m, false);
            m.Invalidate(true);
        }

        static void Animate(WF.ToolStripDropDown m, bool rise)
        {
            const double OpenMs = 170, CloseMs = 120;
            bool closingNow = false, leaving = false;
            WF.Timer t = null;
            DateTime start = DateTime.UtcNow;
            SD.Point home = SD.Point.Empty;
            Action stop = delegate { if (t != null) { t.Stop(); t.Dispose(); t = null; } };
            m.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (e.Cancel) return;
                stop();
                leaving = false;
                if (MotionOn) Layered(m, true);
                m.Opacity = MotionOn ? 0.01 : 1.0;
            };
            m.Opened += delegate
            {
                if (m.Opacity >= 1.0) { Crisp(m); return; }
                stop();
                home = m.Location;
                int lift = rise ? Px(10) : 0;
                start = DateTime.UtcNow;
                if (lift != 0) m.Location = new SD.Point(home.X, home.Y + lift);
                t = new WF.Timer();
                t.Interval = 10;
                t.Tick += delegate
                {
                    if (m.IsDisposed) { stop(); return; }
                    double p = (DateTime.UtcNow - start).TotalMilliseconds / OpenMs;
                    double k = Ease(p);
                    if (lift != 0) m.Location = new SD.Point(home.X, home.Y + (int)Math.Round(lift * (1 - k)));
                    if (p >= 1) { stop(); m.Opacity = 1.0; Crisp(m); return; }
                    m.Opacity = Math.Max(0.01, k);
                };
                t.Start();
            };
            m.Closing += delegate(object s, WF.ToolStripDropDownClosingEventArgs e)
            {
                if (closingNow || e.Cancel || !m.Visible || !MotionOn) return;
                if (e.CloseReason == WF.ToolStripDropDownCloseReason.ItemClicked && !(m is WF.ContextMenuStrip)) return;
                e.Cancel = true;
                if (leaving) return;
                leaving = true;
                stop();
                if (rise && home != SD.Point.Empty) m.Location = home;
                Layered(m, true);
                double from = m.Opacity;
                start = DateTime.UtcNow;
                t = new WF.Timer();
                t.Interval = 10;
                t.Tick += delegate
                {
                    if (m.IsDisposed) { stop(); return; }
                    double p = (DateTime.UtcNow - start).TotalMilliseconds / CloseMs;
                    if (p < 1) { m.Opacity = Math.Max(0.01, from * (1 - Ease(p))); return; }
                    stop();
                    closingNow = true;
                    try { m.Close(); } finally { closingNow = false; leaving = false; }
                };
                t.Start();
            };
        }
    }
    // </oyster-menu>

    // Hold the Home button: a round menu over the screen. Point the left stick (or the D-pad) at an item and press A.
    // The right stick changes the volume while it's open. B or Home closes it.
    // Drawn as one per-pixel-alpha layered window over the whole screen, so the dimmed background and the soft
    // edges cost one upload per change; opening is a fade of the window's overall alpha (no redraw).
    class QuickMenu : Form
    {
        public static volatile bool IsOpen;

        public class Item
        {
            public string Id = "", Glyph = "", Label = "", Detail = "";
            public Color Tint = Color.FromArgb(255, 79, 134, 255); // the item's circle
            public bool OwnGlyph;            // an icon chosen in settings (else Mode and Mute change theirs as they switch)
            public string Confirm;           // ask for a second press first ("Press A again to sleep")
            public bool Stay;                // keep the menu open afterwards (and redraw with a new Detail)
            public Func<string> Run;         // does the thing; with Stay, returns the new Detail (null = keep)
            public Action After;             // runs after the menu has closed and the previous window is back in front
        }

        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte op, flags, alpha, format; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
        static extern bool UpdateLayered(IntPtr hwnd, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, uint key, ref BLEND blend, uint flags);
        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
        static extern bool UpdateAlpha(IntPtr hwnd, IntPtr dst, IntPtr pos, IntPtr size, IntPtr src, IntPtr srcPos, uint key, ref BLEND blend, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr pid);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] static extern bool ClipCursor(ref RECT r);
        [DllImport("user32.dll", EntryPoint = "ClipCursor")] static extern bool UnclipCursor(IntPtr r);
        [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr cursor);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("xinput1_4.dll")] static extern uint XInputGetBatteryInformation(uint index, byte devType, out BATTERY battery);
        [StructLayout(LayoutKind.Sequential)] struct BATTERY { public byte type, level; }

        const ushort UP = 0x1, DOWN = 0x2, LEFT = 0x4, RIGHT = 0x8, BTN_A = 0x1000, BTN_B = 0x2000, BTN_X = 0x4000, BTN_Y = 0x8000;

        readonly List<Item> items;
        readonly Rectangle bounds;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly string iconFont, textFont;
        IntPtr previous;
        Point pointerWas;
        int selected, confirming = -1;
        DateTime confirmUntil, lastInput = DateTime.Now, volumeSent = DateTime.MinValue;
        ushort lastButtons;
        bool guideArmed, closing, dirty = true;
        float volume = -1; bool muted;
        string output = "", battery = "";
        double openedAt, closingAt, lastTick;
        Bitmap frame;
        Action after;
        public event Action Finished;

        public QuickMenu(List<Item> items, Rectangle bounds, int start)
        {
            this.items = items;
            this.bounds = bounds;
            selected = Math.Max(0, Math.Min(items.Count - 1, start));
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            Text = "Leanback quick menu";
            iconFont = Visuals.IconFontName();
            textFont = Visuals.TextFontName();
            timer.Interval = 15;
            timer.Tick += delegate { Step(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x8 | 0x80; // layered, topmost, tool window (no taskbar button, no Alt+Tab entry)
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x20) { SetCursor(IntPtr.Zero); m.Result = new IntPtr(1); return; } // WM_SETCURSOR: no pointer over the menu
            base.WndProc(ref m);
        }

        bool soft = true; // fade in and out (off when Windows' animation effects are off)

        public void Open()
        {
            IsOpen = true;
            soft = Fx.On;
            dark = DarkLook();
            canEdit = File.Exists(ToolkitExe);
            previous = GetForegroundWindow();
            pointerWas = Cursor.Position;
            ReadSound();
            ReadBattery();
            Show();
            Render();
            Push(0);
            TakeFocus();
            // Keep the controller mouse's pointer (and its clicks) on the menu, out of the apps underneath.
            var r = new RECT { l = bounds.Left, t = bounds.Top, r = bounds.Right, b = bounds.Bottom };
            try { Cursor.Position = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2); ClipCursor(ref r); } catch { }
            openedAt = lastTick = clock.Elapsed.TotalSeconds;
            timer.Start();
        }

        // Windows only lets the app you're using bring a window to the front; borrow the foreground window's input queue.
        void TakeFocus()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                uint me = GetCurrentThreadId(), them = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, IntPtr.Zero);
                bool attached = them != 0 && them != me && AttachThreadInput(me, them, true);
                BringWindowToTop(Handle);
                SetForegroundWindow(Handle);
                if (attached) AttachThreadInput(me, them, false);
                if (GetForegroundWindow() != Handle)
                {
                    Inject.Key(Keys.LMenu, true);   // an Alt press also unlocks the foreground
                    SetForegroundWindow(Handle);
                    Inject.Key(Keys.LMenu, false);
                }
            }
            catch { }
        }

        void ReadSound()
        {
            try
            {
                volume = Sound.GetVolume();
                muted = Sound.GetMute();
                string id = Sound.DefaultId();
                var d = id == null ? null : Sound.Find(Sound.Outputs(), id);
                output = d != null ? Sound.Short(d.Name) : "";
            }
            catch { volume = -1; output = ""; }
        }

        void ReadBattery()
        {
            battery = "";
            try
            {
                for (uint i = 0; i < 4; i++)
                {
                    BATTERY b;
                    if (XInputGetBatteryInformation(i, 0, out b) != 0) continue;
                    if (b.type == 2 || b.type == 3) { battery = new[] { "Battery empty", "Battery low", "Battery half full", "Battery full" }[Math.Min((int)b.level, 3)]; break; }
                    if (b.type == 1) { battery = "Plugged in"; break; }
                }
            }
            catch { }
        }

        public void CloseMenu(Action then)
        {
            if (closing) return;
            closing = true;
            after = then;
            closingAt = clock.Elapsed.TotalSeconds;
        }

        void Finish()
        {
            timer.Stop();
            try { UnclipCursor(IntPtr.Zero); Cursor.Position = pointerWas; } catch { }
            Hide();
            if (previous != IntPtr.Zero && IsWindow(previous)) try { SetForegroundWindow(previous); } catch { }
            IsOpen = false;
            var a = after;
            var c = Finished;
            Close();
            if (frame != null) { frame.Dispose(); frame = null; }
            if (c != null) try { c(); } catch { }
            if (a != null) try { a(); } catch (Exception ex) { Log.Write("quick menu: " + ex.Message); }
        }

        public IntPtr Previous { get { return previous; } }

        int WedgeAt(double x, double y)
        {
            double a = Math.Atan2(x, y); // 0 = up, clockwise
            if (a < 0) a += 2 * Math.PI;
            int n = items.Count;
            return (int)Math.Round(a / (2 * Math.PI / n)) % n;
        }

        void Step()
        {
            double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.1, now - lastTick);
            lastTick = now;
            if (closing)
            {
                double p = soft ? (now - closingAt) / 0.12 : 1;
                if (p >= 1) { Finish(); return; }
                Push((byte)(255 * (1 - p)));
                return;
            }
            double o = soft ? (now - openedAt) / 0.14 : 1;
            if (o < 1) Push((byte)(255 * (1 - Math.Pow(1 - o, 3))));
            else if (o < 1.5) Push(255);

            ushort buttons = 0; int lx = 0, ly = 0, ry = 0; bool any = false;
            for (uint i = 0; i < 4; i++)
            {
                Controller.XINPUT_STATE s;
                try { if (Controller.ReadXInput(i, out s) != 0) continue; } catch { continue; }
                any = true;
                buttons |= s.Buttons;
                if (Math.Abs((int)s.LX) + Math.Abs((int)s.LY) > Math.Abs(lx) + Math.Abs(ly)) { lx = s.LX; ly = s.LY; }
                if (Math.Abs((int)s.RY) > Math.Abs(ry)) ry = s.RY;
            }
            if (!any) { CloseMenu(null); return; }
            ushort pressed = (ushort)(buttons & ~lastButtons);
            lastButtons = buttons;
            if (pressed != 0 || Math.Abs(lx) > 12000 || Math.Abs(ly) > 12000 || Math.Abs(ry) > 9000) lastInput = DateTime.Now;

            if (!guideArmed) { if ((buttons & Controller.GUIDE) == 0) guideArmed = true; }
            else if ((pressed & Controller.GUIDE) != 0) { CloseMenu(null); return; }
            if ((pressed & BTN_B) != 0) { CloseMenu(null); return; }

            int sel = selected;
            if (Math.Sqrt((double)lx * lx + (double)ly * ly) > 20000) sel = WedgeAt(lx, ly);
            if ((pressed & (UP | DOWN | LEFT | RIGHT)) != 0)
            {
                int dx = ((buttons & RIGHT) != 0 ? 1 : 0) - ((buttons & LEFT) != 0 ? 1 : 0);
                int dy = ((buttons & UP) != 0 ? 1 : 0) - ((buttons & DOWN) != 0 ? 1 : 0);
                if (dx != 0 || dy != 0) sel = WedgeAt(dx, dy);
            }
            if (sel != selected) { selected = sel; confirming = -1; dirty = true; }
            if (confirming >= 0 && DateTime.Now > confirmUntil) { confirming = -1; dirty = true; }

            // Right stick up / down: volume, gentle near the middle, quick at full tilt.
            if (volume >= 0 && Math.Abs(ry) > 9000)
            {
                double t = (Math.Abs(ry) - 9000) / (32767.0 - 9000);
                double rate = 0.06 + 0.64 * t * t; // of full volume per second
                volume = (float)Math.Max(0, Math.Min(1, volume + Math.Sign(ry) * rate * dt));
                if (muted && ry > 0) { muted = false; try { Sound.SetMute(false); } catch { } }
                if ((DateTime.Now - volumeSent).TotalMilliseconds > 30) { volumeSent = DateTime.Now; try { Sound.SetVolume(volume); } catch { } }
                dirty = true;
            }
            if ((pressed & BTN_X) != 0 && volume >= 0) { muted = !muted; try { Sound.SetMute(muted); } catch { } dirty = true; }

            if ((pressed & BTN_Y) != 0 && canEdit) { CloseMenu(OpenSettings); return; }
            if ((pressed & BTN_A) != 0) Activate(selected);
            if ((DateTime.Now - lastInput).TotalSeconds > 20) { CloseMenu(null); return; }
            if (dirty) { dirty = false; Render(); Push(o < 1 ? (byte)(255 * (1 - Math.Pow(1 - o, 3))) : (byte)255); }
        }

        void Activate(int i)
        {
            if (i < 0 || i >= items.Count) return;
            var it = items[i];
            if (it.Confirm != null && confirming != i) { confirming = i; confirmUntil = DateTime.Now.AddSeconds(4); dirty = true; return; }
            confirming = -1;
            if (it.Stay)
            {
                try { string d = it.Run != null ? it.Run() : null; if (d != null) it.Detail = d; } catch (Exception ex) { it.Detail = ex.Message; }
                ReadSound();
                dirty = true;
                return;
            }
            Func<string> run = it.Run;
            Action later = it.After;
            if (run != null) try { run(); } catch (Exception ex) { Log.Write("quick menu: " + ex.Message); }
            CloseMenu(later);
        }

        // ---- drawing

        void Push(byte alpha)
        {
            if (frame == null) return;
            var blend = new BLEND { op = 0, flags = 0, alpha = alpha, format = 1 };
            if (pushedBitmap) { UpdateAlpha(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, 2); return; }
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                bmp = frame.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(mem, bmp);
                var pos = new PT { x = bounds.Left, y = bounds.Top };
                var size = new SZ { cx = bounds.Width, cy = bounds.Height };
                var src = new PT();
                UpdateLayered(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, 2);
                pushedBitmap = true;
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(mem, old);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }
        bool pushedBitmap;

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) CloseMenu(null);
            base.OnKeyDown(e);
        }

        // ---- icons and colors, shared with the toolkit app's quick menu editor (QuickMenuIcons there: keep in step)

        // Icon names as QuickMenuItems stores them, and their Segoe Fluent Icons characters.
        public static readonly string[][] Icons =
        {
            new[] { "tv", "\uE7F4" }, new[] { "desktop", "\uE770" }, new[] { "sound", "\uE7F5" }, new[] { "mute", "\uE74F" },
            new[] { "keyboard", "\uE765" }, new[] { "windows", "\uE7C4" }, new[] { "sleep", "\uE708" }, new[] { "power", "\uE7E8" },
            new[] { "close", "\uE711" }, new[] { "home", "\uE80F" }, new[] { "camera", "\uE722" }, new[] { "lock", "\uE72E" },
            new[] { "apps", "\uE71D" }, new[] { "game", "\uE7FC" }, new[] { "music", "\uE8D6" }, new[] { "video", "\uE714" },
            new[] { "globe", "\uE774" }, new[] { "settings", "\uE713" }, new[] { "star", "\uE734" }, new[] { "mic", "\uE720" },
            new[] { "folder", "\uE8B7" }, new[] { "chat", "\uE8BD" }, new[] { "brightness", "\uE706" }, new[] { "search", "\uE721" }
        };

        public static string GlyphFor(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var i in Icons) if (i[0].Equals(name, StringComparison.OrdinalIgnoreCase)) return i[1];
            return null;
        }

        public static bool TryColor(string hex, out Color c)
        {
            c = Color.Empty;
            string h = (hex ?? "").Trim().TrimStart('#');
            if (h.Length != 6) return false;
            int v;
            if (!int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
            return true;
        }

        public static Color ParseColor(string hex) { Color c; return TryColor(hex, out c) ? c : Color.FromArgb(255, 79, 134, 255); }

        // The toolkit app's Theme setting (System, Light or Dark), as its menus read it.
        static bool DarkLook()
        {
            string mode = "System";
            try
            {
                string ini = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OysterToolkit", "settings.ini");
                if (File.Exists(ini))
                    foreach (var raw in File.ReadAllLines(ini))
                    {
                        int eq = raw.IndexOf('=');
                        if (eq > 0 && raw.Substring(0, eq).Trim().Equals("Theme", StringComparison.OrdinalIgnoreCase)) mode = raw.Substring(eq + 1).Trim();
                    }
            }
            catch { }
            if (mode.Equals("Dark", StringComparison.OrdinalIgnoreCase)) return true;
            if (mode.Equals("Light", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return true; }
        }

        // The toolkit app, which Y opens on the quick menu's settings.
        public static string ToolkitExe { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"OysterToolkit\App\OysterToolkit.exe"); } }
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        static void OpenSettings()
        {
            try
            {
                AllowSetForegroundWindow(-1); // the toolkit may bring its settings window to the front
                var p = Process.Start(new ProcessStartInfo(ToolkitExe, "--settings --page quickmenu") { UseShellExecute = false });
                if (p != null) p.Dispose();
            }
            catch (Exception ex) { Log.Write("quick menu: couldn't open the toolkit's settings: " + ex.Message); }
        }

        bool dark = true, canEdit;

        static Color A(int a, Color c) { return Color.FromArgb(a, c.R, c.G, c.B); }

        static double Luma(Color c)
        {
            Func<int, double> lin = delegate(int v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
            return 0.2126 * lin(c.R) + 0.7152 * lin(c.G) + 0.0722 * lin(c.B);
        }

        // Text on a filled wedge: white on deep colors, near-black on light ones (cyan, yellow, lime), whichever reads better.
        static Color OnTint(Color c)
        {
            double l = Luma(c);
            return (1.05) / (l + 0.05) >= (l + 0.05) / (Luma(Color.FromArgb(255, 27, 27, 33)) + 0.05) ? Color.White : Color.FromArgb(255, 27, 27, 33);
        }

        // An icon's color on the light dial: darkened until it stands out from the white wedge (3:1).
        static Color Deep(Color c)
        {
            for (int i = 0; i < 12 && 1.05 / (Luma(c) + 0.05) < 3.0; i++)
                c = Color.FromArgb(255, (int)(c.R * 0.9), (int)(c.G * 0.9), (int)(c.B * 0.9));
            return c;
        }

        void Render()
        {
            if (frame == null) frame = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
            pushedBitmap = false; // the next Push uploads the new picture
            float u = Math.Min(bounds.Height / 1080f, bounds.Width / 1920f);
            float cx = bounds.Width / 2f, cy = bounds.Height / 2f - 40 * u;
            float R = 300 * u, r = 150 * u, hr = 132 * u;
            int n = items.Count;
            float step = 360f / n, gap = 1.4f;
            var cur = items[selected];
            Color ink = dark ? Color.White : Color.FromArgb(255, 27, 27, 33);
            Color mut = dark ? Color.FromArgb(184, 255, 255, 255) : Color.FromArgb(170, 27, 27, 33);
            Color seg = dark ? Color.FromArgb(244, 32, 35, 46) : Color.FromArgb(246, 251, 251, 253);
            Color ringBack = dark ? Color.FromArgb(244, 39, 42, 54) : Color.FromArgb(246, 230, 232, 238);
            Color hub = dark ? Color.FromArgb(250, 21, 23, 31) : Color.FromArgb(252, 255, 255, 255);
            Color line = dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(22, 0, 0, 0);
            using (var g = Graphics.FromImage(frame))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(dark ? Color.FromArgb(158, 6, 8, 14) : Color.FromArgb(150, 236, 239, 246));

                // A soft glow in the chosen item's color behind the ring, and a shadow under it.
                using (var glow = new GraphicsPath())
                {
                    glow.AddEllipse(cx - R * 1.45f, cy - R * 1.45f, R * 2.9f, R * 2.9f);
                    using (var pb = new PathGradientBrush(glow))
                    {
                        pb.CenterColor = A(dark ? 76 : 56, cur.Tint);
                        pb.SurroundColors = new[] { A(0, cur.Tint) };
                        g.FillPath(pb, glow);
                    }
                }
                using (var shade = new GraphicsPath())
                {
                    float sr = R + 34 * u;
                    shade.AddEllipse(cx - sr, cy + 10 * u - sr, sr * 2, sr * 2);
                    using (var pb = new PathGradientBrush(shade))
                    {
                        pb.CenterColor = Color.FromArgb(dark ? 120 : 46, 0, 0, 0);
                        pb.SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) };
                        pb.FocusScales = new PointF(0.86f, 0.86f);
                        g.FillPath(pb, shade);
                    }
                }
                using (var b = new SolidBrush(ringBack)) g.FillEllipse(b, cx - R, cy - R, R * 2, R * 2);

                using (var iconF = new Font(iconFont, 32 * u, GraphicsUnit.Pixel))
                using (var labelF = new Font(textFont, 15 * u, GraphicsUnit.Pixel))
                using (var labelSel = new Font(textFont, 15 * u, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var wrapTop = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
                {
                    float chord = (float)(2 * ((R + r) / 2) * Math.Sin(Math.PI / Math.Max(n, 3))) - 24 * u;
                    float labelW = Math.Max(90 * u, Math.Min(170 * u, chord));
                    for (int i = 0; i < n; i++)
                    {
                        bool sel = i == selected;
                        var it = items[i];
                        float outer = sel ? R + 10 * u : R;
                        float start = -90 + i * step - step / 2 + gap / 2, sweep = step - gap;
                        using (var path = Wedge(cx, cy, outer, r, start, sweep))
                        {
                            using (var b = new SolidBrush(sel ? it.Tint : seg)) g.FillPath(b, path);
                            if (sel) using (var p = new Pen(A(90, Color.White), 1.5f * u)) { p.LineJoin = LineJoin.Round; g.DrawPath(p, path); }
                        }
                        double mid = (-90 + i * step) * Math.PI / 180;
                        float rad = (outer + r) / 2;
                        float x = cx + (float)Math.Cos(mid) * rad, y = cy + (float)Math.Sin(mid) * rad;
                        Color fg = sel ? OnTint(it.Tint) : ink;
                        Color glyph = sel ? fg : (dark ? it.Tint : Deep(it.Tint));
                        var lf = sel ? labelSel : labelF;
                        var ls = g.MeasureString(it.Label, lf, (int)Math.Ceiling(labelW), wrapTop);
                        float lh = Math.Min(ls.Height, lf.GetHeight(g) * 2 + 2), ih = 38 * u, block = ih + 4 * u + lh;
                        float top = y - block / 2;
                        using (var gb = new SolidBrush(glyph)) g.DrawString(it.Glyph, iconF, gb, new RectangleF(x - 30 * u, top, 60 * u, ih), center);
                        using (var tb = new SolidBrush(fg)) g.DrawString(it.Label, lf, tb, new RectangleF(x - labelW / 2, top + ih + 4 * u, labelW, lh + 2), wrapTop);
                    }

                    // The middle: the time, the chosen item, A and B, and the volume (as a ring in the item's color).
                    using (var b = new SolidBrush(hub)) g.FillEllipse(b, cx - hr, cy - hr, hr * 2, hr * 2);
                    using (var p = new Pen(line, Math.Max(1f, u))) g.DrawEllipse(p, cx - hr, cy - hr, hr * 2, hr * 2);
                    float vr = hr - 10 * u;
                    using (var track = new Pen(dark ? Color.FromArgb(28, 255, 255, 255) : Color.FromArgb(18, 0, 0, 0), 4 * u)) g.DrawEllipse(track, cx - vr, cy - vr, vr * 2, vr * 2);
                    if (volume > 0.001f)
                        using (var fill = new Pen(muted ? Color.FromArgb(150, 150, 154, 166) : cur.Tint, 4 * u))
                        {
                            fill.StartCap = fill.EndCap = LineCap.Round;
                            g.DrawArc(fill, cx - vr, cy - vr, vr * 2, vr * 2, -90, Math.Max(1f, 360f * volume));
                        }

                    using (var timeF = new Font(textFont, 34 * u, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var nameF = new Font(textFont, 20 * u, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var smallF = new Font(textFont, 13 * u, GraphicsUnit.Pixel))
                    using (var inkB = new SolidBrush(ink))
                    using (var mutB = new SolidBrush(mut))
                    {
                        float tw = (hr - 30 * u) * 2;
                        var nameSize = g.MeasureString(cur.Label, nameF, (int)Math.Ceiling(tw), wrapTop);
                        float timeH = timeF.GetHeight(g), nameH = Math.Min(nameSize.Height, nameF.GetHeight(g) * 2 + 2);
                        float total = timeH + nameH + 10 * u + 24 * u + 10 * u + 16 * u;
                        float y = cy - total / 2;
                        g.DrawString(DateTime.Now.ToString("t", CultureInfo.CurrentCulture), timeF, inkB, new RectangleF(cx - tw / 2 - 10 * u, y, tw + 20 * u, timeH + 2), wrapTop);
                        y += timeH;
                        g.DrawString(cur.Label, nameF, inkB, new RectangleF(cx - tw / 2, y, tw, nameH + 2), wrapTop);
                        y += nameH + 10 * u;
                        float keysW = Keys2Width(g, u, new[] { "Select", "Close" });
                        DrawKeys(g, u, cx - keysW / 2, y + 12 * u, new[] { new[] { "A", "Select" }, new[] { "B", "Close" } }, mut);
                        y += 24 * u + 10 * u;
                        string vol = volume < 0 ? "No sound output" : muted ? "Muted" : "Volume " + Math.Round(volume * 100) + "%";
                        if (output.Length > 0) vol += "  \u00B7  " + output;
                        g.DrawString(vol, smallF, mutB, new RectangleF(cx - tw / 2, y, tw, 36 * u), wrapTop);
                    }

                    // Under the ring: what the chosen item does, then the other buttons.
                    string detail = confirming == selected && cur.Confirm != null ? cur.Confirm : cur.Detail;
                    Color warn = dark ? Color.FromArgb(255, 255, 214, 102) : Color.FromArgb(255, 168, 98, 0);
                    using (var detailF = new Font(textFont, 20 * u, GraphicsUnit.Pixel))
                    using (var b = new SolidBrush(confirming == selected ? warn : ink))
                    using (var wrap = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
                        g.DrawString(detail ?? "", detailF, b, new RectangleF(cx - 600 * u, cy + R + 44 * u, 1200 * u, 56 * u), wrap);
                    DrawLegend(g, u, cx, cy + R + 118 * u, ink, mut);
                }
            }
        }

        static readonly Dictionary<string, Color> KeyColors = new Dictionary<string, Color>
        {
            { "A", Color.FromArgb(255, 46, 160, 67) }, { "B", Color.FromArgb(255, 220, 58, 52) },
            { "X", Color.FromArgb(255, 37, 112, 230) }, { "Y", Color.FromArgb(255, 196, 132, 0) }
        };

        float Keys2Width(Graphics g, float u, string[] labels)
        {
            using (var f = new Font(textFont, 15 * u, GraphicsUnit.Pixel))
            {
                float w = 0;
                foreach (var l in labels) w += 22 * u + 7 * u + g.MeasureString(l, f).Width;
                return w + 16 * u * (labels.Length - 1);
            }
        }

        // Controller buttons as Xbox-style colored circles with their letter, each followed by what it does.
        float DrawKeys(Graphics g, float u, float x, float y, string[][] parts, Color text)
        {
            using (var f = new Font(textFont, 15 * u, GraphicsUnit.Pixel))
            using (var key = new Font(textFont, 12 * u, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var key2 = new Font(textFont, 9.5f * u, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var white = new SolidBrush(Color.White))
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                float d = 22 * u;
                foreach (var p in parts)
                {
                    if (p[0].Length > 0)
                    {
                        Color kc;
                        if (!KeyColors.TryGetValue(p[0], out kc)) kc = dark ? Color.FromArgb(255, 88, 92, 106) : Color.FromArgb(255, 120, 124, 138);
                        using (var kb = new SolidBrush(kc)) g.FillEllipse(kb, x, y - d / 2, d, d);
                        g.DrawString(p[0], p[0].Length > 1 ? key2 : key, white, new RectangleF(x, y - d / 2 + 0.5f * u, d, d), mid);
                        x += d + 7 * u;
                    }
                    using (var tb = new SolidBrush(text)) g.DrawString(p[1], f, tb, new PointF(x, y - f.GetHeight(g) / 2f));
                    x += g.MeasureString(p[1], f).Width + 16 * u;
                }
                return x;
            }
        }

        void DrawLegend(Graphics g, float u, float cx, float y, Color ink, Color mut)
        {
            var parts = new List<string[]> { new[] { "X", "Mute" }, new[] { "RS", "Volume" } };
            if (canEdit) parts.Add(new[] { "Y", "Edit this menu" });
            if (battery.Length > 0) parts.Add(new[] { "", battery });
            using (var f = new Font(textFont, 15 * u, GraphicsUnit.Pixel))
            {
                float total = 0;
                foreach (var p in parts) total += (p[0].Length > 0 ? 29 * u : 0) + g.MeasureString(p[1], f).Width + 16 * u;
                total -= 16 * u;
                // a little more room between the groups than inside them
                float x = cx - (total + 12 * u * (parts.Count - 1)) / 2;
                foreach (var p in parts) x = DrawKeys(g, u, x, y, new[] { p }, p[0] == "Y" ? ink : mut) + 12 * u;
            }
        }

        static GraphicsPath Wedge(float cx, float cy, float outer, float inner, float start, float sweep)
        {
            var p = new GraphicsPath();
            p.AddArc(cx - outer, cy - outer, outer * 2, outer * 2, start, sweep);
            p.AddArc(cx - inner, cy - inner, inner * 2, inner * 2, start + sweep, -sweep);
            p.CloseFigure();
            return p;
        }

        // Saves a picture of the menu (for tests and the README), without showing it.
        public static void RenderTo(string file, List<Item> items, Size size, int selectedIndex, bool dark)
        {
            var m = new QuickMenu(items, new Rectangle(Point.Empty, size), selectedIndex);
            m.dark = dark;
            m.canEdit = true;
            m.volume = 0.42f;
            m.output = "LG TV SSCR2";
            m.battery = "Battery full";
            m.Render();
            m.frame.Save(file, ImageFormat.Png);
            m.frame.Dispose();
            m.Dispose();
        }
    }

    // ---------------------------------------------------------------- global keyboard shortcut

    // Listens for a system-wide shortcut such as "Ctrl+Alt+T" (works whichever app is in front).
    class HotkeyListener : NativeWindow, IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        const int WM_HOTKEY = 0x0312, Id = 1;
        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

        public event EventHandler Pressed;
        public string Current;  // the registered shortcut, or null
        public string Error;

        public HotkeyListener() { CreateHandle(new CreateParams()); }

        public bool Register(string spec)
        {
            Unregister();
            uint mods; Keys key;
            if (!Parse(spec, out mods, out key)) { Error = "couldn't read the shortcut \"" + spec + "\""; return false; }
            if (!RegisterHotKey(Handle, Id, mods | MOD_NOREPEAT, (uint)key))
            {
                Error = spec + " is already taken by another app (error " + Marshal.GetLastWin32Error() + ")";
                return false;
            }
            Current = spec; Error = null;
            return true;
        }

        public void Unregister()
        {
            if (Current != null) { UnregisterHotKey(Handle, Id); Current = null; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == Id && Pressed != null) Pressed(this, EventArgs.Empty);
            base.WndProc(ref m);
        }

        static bool Parse(string spec, out uint mods, out Keys key)
        {
            mods = 0; key = Keys.None;
            if (string.IsNullOrEmpty(spec)) return false;
            foreach (var raw in spec.Split('+'))
            {
                string t = raw.Trim();
                switch (t.ToLowerInvariant())
                {
                    case "ctrl": case "control": mods |= MOD_CONTROL; break;
                    case "alt": mods |= MOD_ALT; break;
                    case "shift": mods |= MOD_SHIFT; break;
                    case "win": case "windows": mods |= MOD_WIN; break;
                    default:
                        if (t.Length == 1 && char.IsDigit(t[0])) t = "D" + t; // "1" -> Keys.D1
                        Keys k;
                        if (!Enum.TryParse(t, true, out k)) return false;
                        key = k;
                        break;
                }
            }
            return key != Keys.None && mods != 0;
        }

        public void Dispose()
        {
            Unregister();
            DestroyHandle();
        }
    }

    // ---------------------------------------------------------------- tray app

    class TrayApp : ApplicationContext
    {
        public const string ExitEventName = "Local\\LeanbackMode_Exit"; // set by "LeanbackMode.exe --exit"
        public const string ToggleEventName = "Local\\LeanbackMode_Toggle"; // set by the toolkit app's "Switch" button
        EventWaitHandle exitEvent, toggleEvent;
        Settings settings;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer reloadDebounce = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer displayDebounce = new System.Windows.Forms.Timer();
        string activeDevice;      // the screen (\\.\DISPLAYn) Leanback mode last applied to; null = not connected
        ToolStripMenuItem screenMenu;
        ContextMenuStrip trayMenu;
        readonly Control invoker = new Control();
        FileSystemWatcher watcher;
        readonly Icon iconTv, iconNormal;
        ToolStripMenuItem statusItem, autoItem, tvItem, normalItem;

        bool rawConnected, stableConnected;
        DateTime rawSince = DateTime.Now;
        bool? appliedTv; // null = nothing applied yet
        bool busy, exitRequested;
        string pendingReason;     // why the next switch happens (shown on the overlay)
        bool? overrideTv;         // set by the shortcut; cleared the next time the controller turns on/off
        bool asleepHold;          // overrideTv was set because the controller fell asleep (not by the shortcut)
        TimeSpan idleWhenLost;    // how long the controller had been idle when it disappeared
        HotkeyListener hotkey;
        ToolStripMenuItem toggleItem;

        readonly GameDetector games = new GameDetector();
        ToolStripMenuItem mouseStatusItem, pauseInGamesItem, pauseNowItem;
        bool gameRaw, mousePausedByUs, pausedByHand;
        DateTime gameRawSince = DateTime.Now;
        string pausedFor;

        readonly Layer layer = new Layer();
        DateTime layerChecked = DateTime.MinValue, profileTime = DateTime.MinValue;
        string profileLayer;

        public TrayApp()
        {
            invoker.CreateControl();
            IntPtr ensureHandle = invoker.Handle; // a handle for BeginInvoke from other threads
            GC.KeepAlive(ensureHandle);
            settings = Settings.Load();
            games.Configure(settings);
            iconTv = MakeIcon(true);
            iconNormal = MakeIcon(false);

            var menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("Leanback Mode") { Enabled = false };
            toggleItem = new ToolStripMenuItem("Switch Leanback / desktop mode", null, delegate { ToggleMode("Switched from the tray menu"); });
            autoItem = new ToolStripMenuItem("Follow controller (automatic)", null, delegate { SetMode("Auto"); });
            tvItem = new ToolStripMenuItem("Always Leanback mode", null, delegate { SetMode("TV"); });
            normalItem = new ToolStripMenuItem("Always desktop mode", null, delegate { SetMode("Normal"); });
            mouseStatusItem = new ToolStripMenuItem("Controller mouse") { Enabled = false };
            pauseInGamesItem = new ToolStripMenuItem("Pause controller mouse in games", null, delegate
            {
                settings.PauseMouseInGames = !settings.PauseMouseInGames;
                try { settings.Save(); } catch (Exception ex) { Log.Write("save failed: " + ex.Message); }
                UpdateUi();
            });
            menu.Items.Add(new ToolStripMenuItem("Support on Ko-fi", null, delegate { try { Process.Start("https://ko-fi.com/wanderingcrow"); } catch { } }) { ToolTipText = "If you're feeling generous :)" }); // the very top (Max, 2026-12-16)
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(statusItem);
            menu.Items.Add(toggleItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(autoItem);
            menu.Items.Add(tvItem);
            menu.Items.Add(normalItem);
            screenMenu = new ToolStripMenuItem("Leanback screen");
            screenMenu.DropDownItems.Add("(none)"); // filled in when the menu opens
            menu.Items.Add(screenMenu);
            menu.Items.Add(new ToolStripSeparator());
            pauseNowItem = new ToolStripMenuItem("Pause controller mouse", null, delegate { PauseByHand(); });
            menu.Items.Add(mouseStatusItem);
            menu.Items.Add(pauseNowItem);
            menu.Items.Add(pauseInGamesItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Opening += delegate { UpdateUi(); FillScreenMenu(); };
            menu.Items.Add(new ToolStripMenuItem("Preview transition", null, delegate { Preview(); }));
            menu.Items.Add(new ToolStripMenuItem("Edit settings...", null, delegate { Process.Start("notepad.exe", "\"" + Settings.FilePath + "\""); }));
            menu.Items.Add(new ToolStripMenuItem("Check for updates", null, delegate { OysterUpdates.Open(); }));
            menu.Items.Add(new ToolStripMenuItem("Exit (back to desktop mode)", null, delegate { ExitApp(); }));
            trayMenu = menu;
            ModernMenuRenderer.Style(menu, false);
            ModernMenuRenderer.Style(screenMenu.DropDown, false);

            hotkey = new HotkeyListener();
            hotkey.Pressed += delegate { ToggleMode("Switched with " + settings.Hotkey); };
            RegisterHotkey();
            // Left or right click: the menu, centred over the icon above the taskbar, as Windows' own tray menus open.
            tray.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right) return;
                UpdateUi();
                FillScreenMenu();
                ModernMenuRenderer.ShowAtCursor(trayMenu);
            };

            // Start from the real current state, so sign-in applies the right mode right away.
            lastFound = Controller.Find();
            rawConnected = stableConnected = lastFound != null;
            Log.Write("started; controller " + (rawConnected ? "on: " + lastFound : "off") + ", mode " + settings.Mode + ", screen scaling " + DisplayScale.GetCurrent() + "%");
            LogScreens();
            LoadOverride();
            LoadFollowState();
            tray.Icon = iconNormal;
            tray.Visible = settings.ShowTrayIcon;
            Apply(true);

            poll.Interval = 250;
            poll.Tick += delegate { Tick(); };
            poll.Start();
            UpdateLayer();
            layer.Start();
            ApplyHomeSettings();
            HomeButton.Held += delegate { try { invoker.BeginInvoke((MethodInvoker)OpenMenu); } catch { } };
            HomeButton.Tapped += delegate { try { invoker.BeginInvoke((MethodInvoker)HomeTapped); } catch { } };
            HomeButton.Start();
            WriteOutputs();

            // A screen was plugged in, unplugged, switched on or off (a TV usually disappears when it's off):
            // if that changes which screen Leanback mode is for, apply the current mode to it.
            displayDebounce.Interval = 1500;
            displayDebounce.Tick += delegate
            {
                displayDebounce.Stop();
                if (busy) { displayDebounce.Start(); return; }
                string dev = DisplayScale.TargetDevice();
                if (string.Equals(dev, activeDevice, StringComparison.OrdinalIgnoreCase)) return;
                LogScreens();
                pendingReason = "Screen connected";
                Apply(true);
            };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            // Shutting down or signing out in Leanback mode would otherwise leave the screen zoomed in at the next
            // sign-in until Leanback Mode starts (Windows runs startup apps a minute or two late).
            Microsoft.Win32.SystemEvents.SessionEnding += delegate
            {
                if (!(appliedTv.HasValue && appliedTv.Value)) return;
                try { DisplayScale.Set(settings.NormalScale); PointerSize.Set(settings.NormalPointerSize); appliedTv = false; Follow(false); Log.Write("signing out / shutting down: restored desktop scaling"); }
                catch (Exception ex) { Log.Write("restoring desktop scaling at shutdown failed: " + ex.Message); }
            };

            // Locking in Leanback mode shows the lock screen at desktop size; unlocking goes back to Leanback mode.
            Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;

            reloadDebounce.Interval = 400;
            reloadDebounce.Tick += delegate { reloadDebounce.Stop(); ReloadSettings(); };
            try
            {
                watcher = new FileSystemWatcher(Settings.Dir, "settings.ini");
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
                FileSystemEventHandler fh = delegate { try { invoker.BeginInvoke((MethodInvoker)delegate { reloadDebounce.Stop(); reloadDebounce.Start(); }); } catch { } };
                watcher.Changed += fh; watcher.Created += fh;
                watcher.Renamed += delegate { fh(null, null); }; // editors that save by replacing the file
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Log.Write("settings watcher failed: " + ex.Message); }

            // Let "LeanbackMode.exe --exit" (used by uninstall.ps1) close us cleanly.
            try
            {
                exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
                var waiter = new Thread(delegate()
                {
                    try
                    {
                        exitEvent.WaitOne();
                        invoker.BeginInvoke((MethodInvoker)delegate { Log.Write("exit requested from the command line"); ExitApp(); });
                    }
                    catch { }
                });
                waiter.IsBackground = true;
                waiter.Start();
            }
            catch (Exception ex) { Log.Write("exit listener failed: " + ex.Message); }

            // Let the toolkit app switch modes, like the shortcut does.
            try
            {
                toggleEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ToggleEventName);
                var toggler = new Thread(delegate()
                {
                    while (true)
                    {
                        try
                        {
                            toggleEvent.WaitOne();
                            invoker.BeginInvoke((MethodInvoker)delegate { ToggleMode("Switched from the toolkit"); });
                        }
                        catch { return; }
                    }
                });
                toggler.IsBackground = true;
                toggler.Start();
            }
            catch (Exception ex) { Log.Write("toggle listener failed: " + ex.Message); }
        }

        bool WantTv
        {
            get
            {
                if (string.Equals(settings.Mode, "TV", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(settings.Mode, "Normal", StringComparison.OrdinalIgnoreCase)) return false;
                if (overrideTv.HasValue) return overrideTv.Value;
                return stableConnected;
            }
        }

        // Shortcut / menu toggle. In automatic mode this lasts until the controller next turns on or off
        // (turning it on always ends in TV mode, turning it off in desktop mode).
        // In "Always TV" / "Always desktop" mode it flips that setting instead.
        void ToggleMode(string reason)
        {
            bool target = !WantTv;
            if (string.Equals(settings.Mode, "TV", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(settings.Mode, "Normal", StringComparison.OrdinalIgnoreCase))
            {
                settings.Mode = target ? "TV" : "Normal";
                try { settings.Save(); } catch (Exception ex) { Log.Write("save failed: " + ex.Message); }
            }
            else { overrideTv = target; asleepHold = false; SaveOverride(); }
            Log.Write((target ? "Leanback mode" : "desktop mode") + " requested (" + reason + ")");
            pendingReason = reason;
            Apply(false);
        }

        // A shortcut switch survives restarts (sign-in, reinstall) until the controller turns on or off.
        static string StatePath { get { return Path.Combine(Settings.Dir, "state.ini"); } }

        void SaveOverride()
        {
            try
            {
                if (!overrideTv.HasValue) { if (File.Exists(StatePath)) File.Delete(StatePath); return; }
                File.WriteAllText(StatePath, "OverrideTv=" + (overrideTv.Value ? "true" : "false") + Environment.NewLine +
                                             "ControllerWas=" + (stableConnected ? "on" : "off") + Environment.NewLine +
                                             "Asleep=" + (asleepHold ? "true" : "false") + Environment.NewLine);
            }
            catch (Exception ex) { Log.Write("couldn't save shortcut state: " + ex.Message); }
        }

        void LoadOverride()
        {
            try
            {
                if (!File.Exists(StatePath)) return;
                string tv = null, was = null, asleep = null;
                foreach (var line in File.ReadAllLines(StatePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    if (k == "OverrideTv") tv = v; else if (k == "ControllerWas") was = v; else if (k == "Asleep") asleep = v;
                }
                if (tv != null && was == (stableConnected ? "on" : "off"))
                {
                    overrideTv = tv == "true";
                    asleepHold = asleep == "true" && overrideTv.Value;
                    Log.Write("kept the " + (asleepHold ? "controller-asleep hold" : "shortcut switch") + " to " + (overrideTv.Value ? "Leanback" : "desktop") + " mode from before the restart");
                }
                else { overrideTv = null; File.Delete(StatePath); } // controller changed while we were closed
            }
            catch (Exception ex) { Log.Write("couldn't read shortcut state: " + ex.Message); }
        }

        void RegisterHotkey()
        {
            if (hotkey.Register(settings.Hotkey)) Log.Write("shortcut " + settings.Hotkey + " ready");
            else Log.Write("shortcut not available: " + hotkey.Error);
            UpdateUi();
        }

        // ---- quick menu (hold Home)

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool LockWorkStation();

        QuickMenu menu;

        void ApplyHomeSettings()
        {
            HomeButton.HoldEnabled = settings.QuickMenuOn;
            string tap = (settings.HomeTap ?? "").Trim();
            HomeButton.TapEnabled = tap.Length > 0 && !tap.Equals("none", StringComparison.OrdinalIgnoreCase);
        }

        void HomeTapped()
        {
            if (HomeButton.Watching) return; // a launcher is in front: GameTick hands the controller back and forth
            if (!HomeButton.TapEnabled || QuickMenu.IsOpen) return;
            if (mousePausedByUs || !MouseMapper.IsRunning()) return; // a game has the controller
            Inject.Combo(settings.HomeTap);
        }

        void OpenMenu()
        {
            if (!settings.QuickMenuOn || QuickMenu.IsOpen || busy) return;
            try
            {
                IntPtr front = GetForegroundWindow();
                bool tv = appliedTv.HasValue && appliedTv.Value;
                var items = BuildMenu(front);
                if (items.Count == 0) return;
                Rectangle where = tv ? DisplayScale.TargetBounds() : Screen.FromPoint(Cursor.Position).Bounds;
                menu = new QuickMenu(items, where, 0);
                menu.Finished += delegate { menu = null; };
                menu.Open();
                Log.Write("quick menu opened");
            }
            catch (Exception ex) { QuickMenu.IsOpen = false; Log.Write("quick menu failed: " + ex.Message); }
        }

        // The items, clockwise from the top. Labels only; BuildMenu adds what they do.
        // Each is Id|icon|#RRGGBB (icon and color optional, as the toolkit app's quick menu editor writes them):
        // Mode, Sound, Keyboard, Windows, Sleep, Close, Desktop, ControllerOff, Mute, Screenshot, Lock,
        // Run:C:\path\to\app.exe or Keys:Ctrl+Shift+T.
        public static List<QuickMenu.Item> MenuLayout(string spec, bool tv)
        {
            var list = new List<QuickMenu.Item>();
            foreach (var raw in (spec ?? "").Split(';'))
            {
                string[] parts = raw.Split('|');
                string id = parts[0].Trim();
                if (id.Length == 0) continue;
                var it = new QuickMenu.Item { Id = id };
                string defColor;
                switch (id.ToLowerInvariant())
                {
                    case "mode": it.Glyph = tv ? "\uE770" : "\uE7F4"; it.Label = tv ? "Desktop mode" : "Leanback"; it.Detail = tv ? "Back to desktop mode" : "Switch to Leanback mode"; defColor = "#4F86FF"; break;
                    case "sound": it.Glyph = "\uE7F5"; it.Label = "Sound"; it.Detail = "Press A to play sound on the next output"; defColor = "#22C3E6"; break;
                    case "keyboard": it.Glyph = "\uE765"; it.Label = "Keyboard"; it.Detail = "Type with the touch keyboard"; defColor = "#B07CFF"; break;
                    case "windows": it.Glyph = "\uE7C4"; it.Label = "Task view"; it.Detail = "Pick an open window"; defColor = "#7C8CFF"; break;
                    case "sleep": it.Glyph = "\uE708"; it.Label = "Sleep"; it.Detail = "Put the PC to sleep"; it.Confirm = "Press A again to put the PC to sleep"; defColor = "#98A2B5"; break;
                    case "close": it.Glyph = "\uE711"; it.Label = "Close app"; it.Detail = "Close the app in front"; it.Confirm = "Press A again to close it"; defColor = "#FF5E6C"; break;
                    case "desktop": it.Glyph = "\uE80F"; it.Label = "Show desktop"; it.Detail = "Minimize everything and show the desktop"; defColor = "#FFB938"; break;
                    case "mute": it.Glyph = "\uE74F"; it.Label = "Mute"; it.Detail = "Mute or unmute the sound"; defColor = "#FF8A4C"; break;
                    case "screenshot": it.Glyph = "\uE722"; it.Label = "Screenshot"; it.Detail = "Save a screenshot to Pictures > Screenshots"; defColor = "#FF7AC6"; break;
                    case "lock": it.Glyph = "\uE72E"; it.Label = "Lock"; it.Detail = "Lock the PC"; defColor = "#7C8CFF"; break;
                    case "controlleroff": it.Glyph = "\uE7E8"; it.Label = "Controller off"; it.Detail = "Switch the controller off and go back to desktop mode"; defColor = "#2FC98E"; break;
                    default:
                        if (id.StartsWith("Keys:", StringComparison.OrdinalIgnoreCase))
                        {
                            string keys = id.Substring(5).Trim();
                            if (keys.Length == 0) continue;
                            it.Glyph = "\uE765"; it.Label = keys; it.Detail = "Press " + keys; defColor = "#FF8A4C";
                            break;
                        }
                        if (!id.StartsWith("Run:", StringComparison.OrdinalIgnoreCase)) continue;
                        string exe = id.Substring(4).Trim();
                        string name = Path.GetFileNameWithoutExtension(exe);
                        try { var vi = FileVersionInfo.GetVersionInfo(exe); if (!string.IsNullOrEmpty(vi.FileDescription)) name = vi.FileDescription; } catch { }
                        it.Glyph = "\uE71D"; it.Label = name; it.Detail = "Open " + name; defColor = "#A3D93B";
                        break;
                }
                string own = parts.Length > 1 ? QuickMenu.GlyphFor(parts[1].Trim()) : null;
                if (own != null) { it.Glyph = own; it.OwnGlyph = true; }
                Color c;
                it.Tint = parts.Length > 2 && QuickMenu.TryColor(parts[2].Trim(), out c) ? c : QuickMenu.ParseColor(defColor);
                list.Add(it);
                if (list.Count == 8) break;
            }
            return list;
        }

        List<QuickMenu.Item> BuildMenu(IntPtr front)
        {
            bool tv = appliedTv.HasValue && appliedTv.Value;
            var list = MenuLayout(settings.QuickMenuItems, tv);
            foreach (var it in list)
            {
                switch (it.Id.ToLowerInvariant())
                {
                    case "mode": it.After = delegate { ToggleMode("Switched from the quick menu"); }; break;
                    case "sound":
                        it.Stay = true;
                        try { string id = Sound.DefaultId(); var d = id == null ? null : Sound.Find(Sound.Outputs(), id); if (d != null) it.Detail = "Playing on " + Sound.Short(d.Name) + ". Press A for the next output"; } catch { }
                        it.Run = NextOutput;
                        break;
                    case "keyboard": it.After = TouchKeyboard.Toggle; break;
                    case "windows": it.After = delegate { Inject.Combo("Win+Tab"); }; break;
                    case "sleep": it.After = delegate { Application.SetSuspendState(PowerState.Suspend, false, false); }; break;
                    case "close":
                        string title = Closable(front);
                        if (title == null) { it.Detail = "Nothing to close here"; it.Confirm = null; break; }
                        it.Detail = "Close " + title;
                        it.Confirm = "Press A again to close " + title;
                        IntPtr target = front;
                        it.After = delegate { PostMessage(target, 0x0010, IntPtr.Zero, IntPtr.Zero); }; // WM_CLOSE: the app can still ask to save
                        break;
                    case "desktop": it.After = delegate { Inject.Combo("Win+D"); }; break;
                    case "mute":
                        it.Stay = true;
                        try { if (Sound.GetMute()) { it.Label = "Unmute"; if (!it.OwnGlyph) it.Glyph = "\uE767"; } } catch { }
                        var self = it;
                        it.Run = delegate
                        {
                            bool m = !Sound.GetMute();
                            Sound.SetMute(m);
                            self.Label = m ? "Unmute" : "Mute";
                            if (!self.OwnGlyph) self.Glyph = m ? "\uE767" : "\uE74F";
                            return m ? "Sound muted" : "Sound on";
                        };
                        break;
                    case "screenshot": it.After = delegate { Thread.Sleep(150); Inject.Combo("Win+PrintScreen"); }; break;
                    case "lock": it.After = delegate { LockWorkStation(); }; break;
                    case "controlleroff":
                        if (!Controller.AnyXInput())
                        {
                            // Windows can only switch Xbox-style controllers off; others have their own button for it.
                            it.Stay = true;
                            it.Detail = "Hold the controller's own power or Home button to switch it off";
                            it.Run = delegate { return "Hold the controller's power or Home button to switch it off"; };
                            break;
                        }
                        it.After = delegate
                        {
                            int n = Controller.PowerOff();
                            Log.Write(n > 0 ? "quick menu: switched " + n + " controller" + (n == 1 ? "" : "s") + " off" : "quick menu: Windows couldn't switch the controller off");
                        };
                        break;
                    default:
                        string run = it.Id.StartsWith("Keys:", StringComparison.OrdinalIgnoreCase) ? it.Id.Substring(5).Trim() : it.Id;
                        it.After = delegate { Inject.Combo(run); };
                        break;
                }
            }
            return list;
        }

        // The title of the window in front if it's an app window that can be closed, else null.
        static string Closable(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            var cls = new StringBuilder(256);
            GetClassName(hwnd, cls, cls.Capacity);
            string c = cls.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return null;
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return null;
            var t = new StringBuilder(512);
            GetWindowText(hwnd, t, t.Capacity);
            string title = t.ToString().Trim();
            if (title.Length == 0) return null;
            return title;
        }

        static string NextOutput()
        {
            var list = Sound.Outputs();
            if (list.Count == 0) return "No sound outputs are connected";
            string cur = Sound.DefaultId();
            int i = list.FindIndex(delegate(SoundDevice d) { return d.Id == cur; });
            var next = list[(i + 1) % list.Count];
            string err = Sound.SetDefault(next.Id);
            if (err != null) return err;
            Log.Write("quick menu: sound output " + next.Name);
            return "Playing on " + Sound.Short(next.Name) + ". Press A for the next output";
        }

        // ---- TV sound and HDR follow Leanback mode

        string audioBefore, audioTv, hdrDevice;   // what we changed, so it can be put back (kept in follow.ini)
        bool audioPending;                        // Leanback mode wants the TV's sound, but it isn't there yet
        DateTime audioRetry = DateTime.MinValue, outputsWritten = DateTime.MinValue;
        string lastOutputs;

        static string FollowPath { get { return Path.Combine(Settings.Dir, "follow.ini"); } }

        void LoadFollowState()
        {
            try
            {
                if (!File.Exists(FollowPath)) return;
                foreach (var line in File.ReadAllLines(FollowPath))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    if (v.Length == 0) continue;
                    if (k == "AudioBefore") audioBefore = v; else if (k == "AudioTv") audioTv = v; else if (k == "HdrDevice") hdrDevice = v;
                }
            }
            catch { }
        }

        void SaveFollowState()
        {
            try
            {
                if (audioTv == null && hdrDevice == null) { if (File.Exists(FollowPath)) File.Delete(FollowPath); return; }
                File.WriteAllText(FollowPath, "AudioBefore=" + (audioBefore ?? "") + Environment.NewLine + "AudioTv=" + (audioTv ?? "") + Environment.NewLine +
                                              "HdrDevice=" + (hdrDevice ?? "") + Environment.NewLine);
            }
            catch { }
        }

        bool WantsTvSound()
        {
            string spec = (settings.TvAudio ?? "").Trim();
            if (spec.Length == 0 || spec.Equals("off", StringComparison.OrdinalIgnoreCase)) return false;
            if (spec.Equals("auto", StringComparison.OrdinalIgnoreCase)) return !Screens.IsMain(settings.ScreenName);
            return true;
        }

        // Auto: the output named after the Leanback screen ("LG TV SSCR2 (NVIDIA High Definition Audio)").
        SoundDevice TvOutput(List<SoundDevice> list)
        {
            if (!WantsTvSound()) return null;
            string spec = settings.TvAudio.Trim();
            if (!spec.Equals("auto", StringComparison.OrdinalIgnoreCase)) return Sound.Find(list, spec);
            string screen = settings.ScreenName.Trim();
            foreach (var d in list) if (d.Name.IndexOf(screen, StringComparison.OrdinalIgnoreCase) >= 0) return d;
            // Names made unique with a number ("DELL P2419H 2") won't be in the sound output's name.
            int sp = screen.LastIndexOf(' ');
            int num;
            if (sp > 0 && int.TryParse(screen.Substring(sp + 1), out num))
            {
                string bare = screen.Substring(0, sp);
                foreach (var d in list) if (d.Name.IndexOf(bare, StringComparison.OrdinalIgnoreCase) >= 0) return d;
            }
            return null;
        }

        void FollowSound(bool tv)
        {
            try
            {
                if (tv)
                {
                    if (audioTv != null) { audioPending = false; return; } // already switched this time (you may have picked another since)
                    var list = Sound.Outputs();
                    var target = TvOutput(list);
                    if (target == null) { audioPending = WantsTvSound(); return; }
                    audioPending = false;
                    string cur = Sound.DefaultId();
                    if (cur == target.Id) return; // already playing there: nothing to put back later
                    string err = Sound.SetDefault(target.Id);
                    if (err != null) { Log.Write("Leanback sound: " + err); return; }
                    audioBefore = cur;
                    audioTv = target.Id;
                    SaveFollowState();
                    Log.Write("Leanback sound: playing on " + target.Name);
                }
                else
                {
                    audioPending = false;
                    if (audioTv == null) return;
                    string cur = Sound.DefaultId();
                    if (cur == audioTv && audioBefore != null)
                    {
                        var back = Sound.Find(Sound.Outputs(), audioBefore);
                        if (back != null)
                        {
                            string err = Sound.SetDefault(back.Id);
                            Log.Write("desktop sound: back to " + back.Name + (err != null ? "; " + err : ""));
                        }
                        else Log.Write("desktop sound: the output from before isn't connected, so sound was left as it is");
                    }
                    audioTv = null; audioBefore = null;
                    SaveFollowState();
                }
            }
            catch (Exception ex) { Log.Write("sound output: " + ex.Message); }
        }

        void FollowHdr(bool tv)
        {
            try
            {
                if (tv && settings.TvHdr)
                {
                    if (hdrDevice != null) return;
                    string dev = DisplayScale.TargetDevice();
                    if (dev == null || Hdr.State(dev) != 0) return; // not connected, no HDR, or already on
                    string err = Hdr.Set(dev, true);
                    if (err == null) { hdrDevice = dev; SaveFollowState(); }
                    Log.Write("Leanback HDR on" + (err != null ? ": " + err : ""));
                }
                else
                {
                    if (hdrDevice == null) return;
                    string err = Hdr.State(hdrDevice) == 1 ? Hdr.Set(hdrDevice, false) : null;
                    Log.Write("HDR back off" + (err != null ? ": " + err : ""));
                    hdrDevice = null;
                    SaveFollowState();
                }
            }
            catch (Exception ex) { Log.Write("HDR: " + ex.Message); }
        }

        void Follow(bool tv) { FollowHdr(tv); FollowSound(tv); }

        // OpenOnLeanback: start a launcher when Leanback mode starts (not if it's open already).
        void OpenOnEnter()
        {
            string what = (settings.OpenOnLeanback ?? "").Trim();
            if (what.Length == 0) return;
            try
            {
                if (what.IndexOf("://", StringComparison.Ordinal) < 0)
                {
                    string name = Path.GetFileNameWithoutExtension(what);
                    var running = Process.GetProcessesByName(name);
                    bool open = running.Length > 0;
                    foreach (var p in running) p.Dispose();
                    if (open) return;
                }
                using (Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })) { }
                Log.Write("Leanback mode started: opened " + what);
            }
            catch (Exception ex) { Log.Write("couldn't open " + what + ": " + ex.Message); }
        }

        // audio.ini: the sound outputs, for the toolkit app's picker. Rewritten only when they change.
        void WriteOutputs()
        {
            outputsWritten = DateTime.Now;
            try
            {
                var sb = new StringBuilder();
                string def = Sound.DefaultId();
                foreach (var d in Sound.Outputs()) sb.Append("Output=").Append(d.Name.Replace("\r", "").Replace("\n", "")).Append(d.Id == def ? "|default" : "").AppendLine();
                string text = sb.ToString();
                if (text == lastOutputs) return;
                lastOutputs = text;
                File.WriteAllText(Path.Combine(Settings.Dir, "audio.ini"), text);
            }
            catch { }
        }

        // With the quick menu on, holding Home must not also open an app, so an app the controller layout opens on Home
        // moves to HomeTap (Leanback Mode opens it on a quick tap instead). Only once Home has been seen on an Xbox-style
        // controller, so Home keeps working on controllers Leanback Mode can't read it from.
        DateTime homeChecked = DateTime.MinValue;

        void MoveHomeApp()
        {
            string path = settings.AntiMicroXProfile;
            try
            {
                if (!File.Exists(path)) return;
                var opts = System.Text.RegularExpressions.RegexOptions.Singleline;
                string xml = File.ReadAllText(path);
                var set1 = System.Text.RegularExpressions.Regex.Match(xml, "<set index=\"1\">(.*?)</set>", opts);
                if (!set1.Success) return;
                var btn = System.Text.RegularExpressions.Regex.Match(set1.Groups[1].Value, "<button index=\"6\">(.*?)</button>", opts);
                if (!btn.Success) return;
                var slots = System.Text.RegularExpressions.Regex.Matches(btn.Groups[1].Value, "<slot>(.*?)</slot>", opts);
                if (slots.Count != 1 || slots[0].Value.IndexOf("<mode>execute</mode>", StringComparison.Ordinal) < 0) return;
                var app = System.Text.RegularExpressions.Regex.Match(slots[0].Value, "<path>(.*?)</path>", opts);
                if (!app.Success) return;
                string exe = System.Net.WebUtility.HtmlDecode(app.Groups[1].Value.Trim());
                string tag = app.Value;
                string updated = System.Text.RegularExpressions.Regex.Replace(xml, "<button index=\"6\">(?:(?!</button>).)*?</button>",
                    delegate(System.Text.RegularExpressions.Match m) { return m.Value.Contains(tag) && m.Value.Contains("<mode>execute</mode>") ? "" : m.Value; }, opts);
                if (updated == xml) return;
                File.Copy(path, path + ".bak-home", true);
                File.WriteAllText(path, updated);
                profileTime = File.GetLastWriteTimeUtc(path);
                homeChecked = profileTime;
                settings.HomeTap = "Run:" + exe;
                try { settings.Save(); } catch (Exception ex) { Log.Write("save failed: " + ex.Message); }
                ApplyHomeSettings();
                Log.Write("Home opened " + exe + " from the controller layout; it now opens on a quick tap, and holding Home opens the quick menu");
                if (MouseMapper.IsRunning() && !mousePausedByUs) { MouseMapper.Stop(); string err = MouseMapper.Start(settings); if (err != null) Log.Write("failed to restart AntiMicroX: " + err); }
            }
            catch (Exception ex) { Log.Write("couldn't move the Home app: " + ex.Message); }
        }

        // Pause AntiMicroX while a game (or a launcher with its own controller navigation) is in front;
        // bring it back shortly after you leave it. In a launcher, the Home button takes the controller back and gives it again.
        uint homeOverridePid;   // launcher where you pressed Home to keep the controller mouse
        int homeSeen;

        string heldFor;   // a switch waiting for this full-screen game to leave the front (see Apply)
        bool heldForce;

        void GameTick()
        {
            if (heldFor != null && !busy && !lockedOut)
            {
                string still = null;
                try { still = games.FullScreenGameInFront(); } catch { }
                if (still == null)
                {
                    Log.Write("left " + heldFor + ": switching now");
                    bool f = heldForce;
                    heldFor = null; heldForce = false;
                    Apply(f); // pendingReason is still the one the switch was asked for with
                }
            }
            if (QuickMenu.IsOpen) return; // the menu is in front for a moment: keep things as they were
            if (pausedByHand) return;     // paused from the tray menu: stays paused until you turn it back on
            bool gamesOn = settings.PauseMouseInGames, appsOn = settings.StepAsideForApps;
            if (!gamesOn && !appsOn)
            {
                HomeButton.Watching = false; homeOverridePid = 0;
                if (mousePausedByUs) ResumeMouse("stepping aside turned off");
                return;
            }
            string game = null, app = null;
            uint pid = 0;
            if (gamesOn) try { game = games.GameInFront(); } catch { }
            if (game == null && appsOn) try { app = games.ControllerAppInFront(settings.ControllerApps, out pid); } catch { }

            if (homeOverridePid != 0 && pid != homeOverridePid) homeOverridePid = 0; // you left that launcher
            HomeButton.Watching = app != null;
            int presses = HomeButton.Presses;
            if (presses != homeSeen)
            {
                homeSeen = presses;
                if (app != null)
                {
                    homeOverridePid = homeOverridePid == pid ? 0 : pid;
                    gameRawSince = DateTime.MinValue; // act on it right away
                    Log.Write(homeOverridePid != 0 ? "Home pressed: controller mouse back in " + app : "Home pressed: " + app + " gets the controller again");
                }
            }
            if (app != null && pid == homeOverridePid) app = null;
            if (game == null) game = app;

            bool inGame = game != null;
            if (inGame != gameRaw) { gameRaw = inGame; if (gameRawSince != DateTime.MinValue) gameRawSince = DateTime.Now; }
            double needed = inGame ? 0.5 : settings.ResumeAfterGameSeconds;
            if (gameRawSince != DateTime.MinValue && (DateTime.Now - gameRawSince).TotalSeconds < needed) return;
            if (gameRawSince == DateTime.MinValue) gameRawSince = DateTime.Now;

            if (inGame && !mousePausedByUs)
            {
                if (!MouseMapper.IsRunning()) return; // you quit it yourself: leave it off
                MouseMapper.Stop();
                mousePausedByUs = true;
                UpdateLayer();
                pausedFor = game;
                Log.Write("controller mouse paused: " + game + " is in front" + (app == null && games.Why != null ? " (" + games.Why + ")" : ""));
                UpdateUi();
            }
            else if (!inGame && mousePausedByUs)
            {
                ResumeMouse("left " + pausedFor);
            }
        }

        void ResumeMouse(string why)
        {
            string err = MouseMapper.Start(settings);
            mousePausedByUs = false;
            pausedByHand = false;
            UpdateLayer();
            Log.Write("controller mouse resumed (" + why + ")" + (err != null ? "; failed to start AntiMicroX: " + err : ""));
            UpdateUi();
        }

        // The tray menu's "Pause controller mouse": the controller stops driving the desktop (for a game Leanback
        // doesn't recognise) until you turn it back on. Never leaves it off after Leanback Mode closes.
        void PauseByHand()
        {
            if (mousePausedByUs || !MouseMapper.IsRunning()) { ResumeMouse("turned on from the tray menu"); return; }
            MouseMapper.Stop();
            mousePausedByUs = true;
            pausedByHand = true;
            pausedFor = "paused from the tray menu";
            UpdateLayer();
            Log.Write("controller mouse paused from the tray menu");
            UpdateUi();
        }

        string lastFound;

        void Tick()
        {
            GameTick();
            if ((DateTime.Now - layerChecked).TotalSeconds >= 1.5) UpdateLayer();
            if ((DateTime.Now - scaleChecked).TotalSeconds >= 3) CheckScale();
            if ((DateTime.Now - outputsWritten).TotalSeconds >= 5) WriteOutputs();
            if (audioPending && appliedTv.HasValue && appliedTv.Value && !busy && (DateTime.Now - audioRetry).TotalSeconds >= 3)
            {
                audioRetry = DateTime.Now;
                FollowSound(true); // the TV's sound output shows up a few seconds after the TV turns on
            }
            string found = Controller.Find();
            bool now = found != null;
            if (now) lastFound = found;
            if (now != rawConnected)
            {
                rawConnected = now;
                rawSince = DateTime.Now;
                if (!now) idleWhenLost = IdleBeforeLoss();
            }
            double needed = rawConnected ? settings.SwitchOnDelaySeconds : settings.SwitchOffDelaySeconds;
            if (rawConnected != stableConnected && (DateTime.Now - rawSince).TotalSeconds >= needed)
            {
                stableConnected = rawConnected;
                overrideTv = null; // the controller takes over again after a shortcut switch
                asleepHold = false;
                if (!stableConnected && FellAsleep())
                {
                    // It went off by itself after sitting idle: stay in Leanback mode until it turns on/off again.
                    overrideTv = true;
                    asleepHold = true;
                    Log.Write("controller went off after " + Math.Round(idleWhenLost.TotalMinutes, 1) + " min idle, so it fell asleep; staying in Leanback mode");
                }
                else Log.Write(stableConnected ? "controller turned on: " + lastFound : "controller turned off");
                // AntiMicroX only maps a controller that was there when it started (with --profile). If it started
                // before this controller turned on (at sign-in with the controller off, say), restart it so the
                // controller mouse works.
                if (stableConnected && !mousePausedByUs && MouseMapper.StartedBefore(rawSince))
                {
                    MouseMapper.Stop();
                    string err = MouseMapper.Start(settings);
                    UpdateLayer();
                    Log.Write("controller mouse restarted to pick up the controller" + (err != null ? "; failed to start AntiMicroX: " + err : ""));
                }
                SaveOverride();
                pendingReason = asleepHold ? null : "controller";
                Apply(false);
            }
        }

        // The controller layer is on while AntiMicroX runs a layout with a layer button and no game is in front.
        void UpdateLayer()
        {
            layerChecked = DateTime.Now;
            try
            {
                DateTime t = File.Exists(settings.AntiMicroXProfile) ? File.GetLastWriteTimeUtc(settings.AntiMicroXProfile) : DateTime.MinValue;
                if (t != profileTime) { profileTime = t; profileLayer = Layer.FindButton(settings.AntiMicroXProfile); }
                if (settings.QuickMenuOn && HomeButton.SeenGuide && homeChecked != profileTime) { homeChecked = profileTime; MoveHomeApp(); }
                layer.Button = profileLayer ?? "LT";
                layer.Tap = settings.LayerTap;
                layer.VolumeSpeed = settings.VolumeSpeed;
                bool active = profileLayer != null && !mousePausedByUs && MouseMapper.IsRunning();
                if (active != layer.Active)
                {
                    layer.Active = active;
                    Log.Write(active ? "controller layer on: hold " + profileLayer + " for volume and window switching" : "controller layer off");
                }
            }
            catch (Exception ex) { Log.Write("controller layer check failed: " + ex.Message); }
        }

        // Idle time just before the controller disappeared. XInput pads report their own buttons and sticks;
        // for other pads, the last keyboard/mouse input stands in (the controller mouse produces mouse input).
        TimeSpan IdleBeforeLoss()
        {
            DateTime now = DateTime.Now;
            if (Controller.SawXInput) return now - Controller.LastActivity;
            return Native.SinceLastInput();
        }

        // Only meaningful while Leanback mode is on and following the controller.
        bool FellAsleep()
        {
            if (!settings.StayInLeanbackWhenAsleep) return false;
            if (!string.Equals(settings.Mode, "Auto", StringComparison.OrdinalIgnoreCase)) return false;
            if (!(appliedTv.HasValue && appliedTv.Value)) return false;
            if ((rawSince - Controller.LastGuide).TotalSeconds < 20) return false; // Home button held to switch it off
            return idleWhenLost.TotalMinutes >= settings.AsleepAfterIdleMinutes;
        }

        bool lockedOut;                       // locked, and Leanback scaling was taken off for the lock screen
        DateTime scaleChecked = DateTime.MinValue;

        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            var r = e.Reason;
            try { invoker.BeginInvoke((MethodInvoker)delegate { SessionSwitched(r); }); } catch { }
        }

        void SessionSwitched(SessionSwitchReason r)
        {
            if (r == SessionSwitchReason.SessionLock || r == SessionSwitchReason.ConsoleDisconnect || r == SessionSwitchReason.RemoteDisconnect)
            {
                if (lockedOut || busy || !(appliedTv.HasValue && appliedTv.Value)) return;
                lockedOut = true;
                string err = DisplayScale.Set(settings.NormalScale);
                Log.Write("locked: desktop scaling for the lock screen" + (err != null ? "; " + err : ""));
            }
            else if (r == SessionSwitchReason.SessionUnlock || r == SessionSwitchReason.ConsoleConnect || r == SessionSwitchReason.RemoteConnect)
            {
                if (!lockedOut) return;
                lockedOut = false;
                Log.Write("unlocked");
                pendingReason = "Unlocked";
                Apply(true);
            }
        }

        // Leanback scaling isn't saved in Windows (see DisplayScale.Set), so when the screen comes back (it woke up or
        // changed resolution), Windows may put desktop scaling back. Put Leanback scaling back on, except under a game.
        void CheckScale()
        {
            scaleChecked = DateTime.Now;
            if (busy || lockedOut || !(appliedTv.HasValue && appliedTv.Value) || gameRaw || mousePausedByUs) return;
            string dev = DisplayScale.TargetDevice();
            if (dev == null || settings.TvScale == settings.NormalScale) return;
            if (DisplayScale.GetCurrent(dev) != settings.NormalScale) return; // only undo Windows going back to desktop size
            string err = DisplayScale.Set(settings.TvScale, dev, false);
            Log.Write("Windows put desktop scaling back (screen reconnected); Leanback scaling back on" + (err != null ? "; " + err : ""));
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            try { invoker.BeginInvoke((MethodInvoker)delegate { displayDebounce.Stop(); displayDebounce.Start(); }); } catch { }
        }

        void LogScreens()
        {
            var sb = new StringBuilder("screens: ");
            var list = Screens.List();
            for (int i = 0; i < list.Count; i++)
                sb.Append(i > 0 ? "; " : "").Append(list[i].Name).Append(" (").Append(list[i].Width).Append('x').Append(list[i].Height)
                  .Append(list[i].Primary ? ", main" : "").Append(')');
            string dev = DisplayScale.TargetDevice();
            sb.Append(". Leanback screen: ").Append(settings.ScreenName).Append(dev == null ? " (not connected)" : "");
            Log.Write(sb.ToString());
        }

        void FillScreenMenu()
        {
            screenMenu.DropDownItems.Clear();
            var list = Screens.List();
            var names = new List<string> { Screens.Main };
            foreach (var sc in list) names.Add(sc.Name);
            if (!Screens.IsMain(settings.ScreenName) && Screens.Find(list, settings.ScreenName) == null) names.Add(settings.ScreenName);
            foreach (var n in names)
            {
                string name = n;
                var sc = Screens.IsMain(name) ? null : Screens.Find(list, name);
                string label = Screens.IsMain(name) ? "Main display" : sc == null ? name + " (not connected)" : name + (sc.Primary ? " (main display)" : "");
                var item = new ToolStripMenuItem(label, null, delegate { ChooseScreen(name); });
                item.Checked = Screens.IsMain(name) ? Screens.IsMain(settings.ScreenName) : name.Equals(settings.ScreenName, StringComparison.OrdinalIgnoreCase);
                screenMenu.DropDownItems.Add(item);
            }
        }

        void ChooseScreen(string name)
        {
            if (string.Equals(name, settings.ScreenName, StringComparison.OrdinalIgnoreCase)) return;
            string oldDev = activeDevice;
            int oldNormal = settings.NormalScale;
            bool wasTv = appliedTv.HasValue && appliedTv.Value;
            settings.ScreenName = name;
            settings.ApplyToController();
            ScreenChosen(oldDev, oldNormal, wasTv);
            try { settings.Save(); } catch (Exception ex) { Log.Write("save failed: " + ex.Message); }
            pendingReason = "Leanback screen: " + (Screens.IsMain(name) ? "main display" : name);
            Apply(true);
        }

        // Leanback mode now belongs to another screen. Put the old one back the way it was, and take the new
        // screen's current scaling as its desktop-mode size (it hasn't been touched, so that's its normal).
        void ScreenChosen(string oldDev, int oldNormal, bool wasTv)
        {
            string dev = DisplayScale.TargetDevice();
            LogScreens();
            if (oldDev != null && wasTv && !string.Equals(oldDev, dev, StringComparison.OrdinalIgnoreCase))
            {
                string err = DisplayScale.Set(oldNormal, oldDev);
                Log.Write("previous Leanback screen back to " + oldNormal + "%" + (err != null ? "; " + err : ""));
            }
            if (dev != null && !string.Equals(oldDev, dev, StringComparison.OrdinalIgnoreCase))
            {
                int cur = DisplayScale.GetCurrent(dev);
                if (cur > 0 && cur != settings.NormalScale)
                {
                    settings.NormalScale = cur;
                    if (settings.TvScale <= cur) settings.TvScale = cur + 50; // Leanback mode should always be bigger
                    try { settings.Save(); } catch (Exception ex) { Log.Write("save failed: " + ex.Message); }
                    Log.Write("desktop size on the new Leanback screen is " + cur + "%");
                }
            }
            activeDevice = dev;
        }

        // Leanback mode just started: put the pointer on the Leanback screen if it's somewhere else.
        void BringPointer()
        {
            if (!settings.MovePointerToScreen) return;
            try
            {
                var t = Screens.Find(Screens.List(), settings.ScreenName);
                if (t == null) return;
                var p = Cursor.Position;
                if (p.X >= t.Left && p.X < t.Right && p.Y >= t.Top && p.Y < t.Bottom) return;
                Cursor.Position = new Point((t.Left + t.Right) / 2, (t.Top + t.Bottom) / 2);
                Log.Write("pointer moved to " + t.Name);
            }
            catch (Exception ex) { Log.Write("couldn't move the pointer: " + ex.Message); }
        }

        void Apply(bool force)
        {
            if (busy) return; // re-checked when the current transition finishes
            if (lockedOut) { UpdateUi(); return; } // re-checked on unlock
            bool tv = WantTv;
            activeDevice = DisplayScale.TargetDevice();
            if (!force && appliedTv.HasValue && appliedTv.Value == tv) { heldFor = null; UpdateUi(); return; }

            // A game filling the screen minimizes itself if the overlay covers it or the scaling changes under it,
            // and the controller stops reaching it. So the switch waits until you leave the game (GameTick).
            string fullGame = null;
            try { fullGame = games.FullScreenGameInFront(); } catch { }
            if (fullGame != null)
            {
                if (heldFor == null) Log.Write("switch to " + (tv ? "Leanback" : "desktop") + " mode waits: " + fullGame + " is full screen in front; it happens when you leave the game");
                heldFor = fullGame;
                heldForce |= force;
                UpdateUi();
                return;
            }
            heldFor = null;
            heldForce = false;

            int scale = tv ? settings.TvScale : settings.NormalScale;
            int pointer = tv ? settings.TvPointerSize : settings.NormalPointerSize;
            bool needed = DisplayScale.WouldChange(scale) || PointerSize.Get() != PointerSize.Clamp(pointer);
            string reason = pendingReason ?? "controller";
            pendingReason = null;

            if (!needed) { bool entering = tv && !(appliedTv.HasValue && appliedTv.Value); appliedTv = tv; if (entering) { BringPointer(); OpenOnEnter(); } Follow(tv); UpdateUi(); return; }

            Transition.Work work = MakeWork(scale, pointer, !tv, delegate { FollowHdr(tv); });

            if (!settings.SmoothTransition)
            {
                Done(tv, work());
                return;
            }

            busy = true;
            switchingTo = tv ? "TV" : "Desktop";
            UpdateUi(); // status.ini says Switching= while Windows rescales every app, so AutoZoom can hold off
            try
            {
                var t = new Transition(tv, reason, work, settings);
                t.Finished += delegate { busy = false; Done(tv, t.Error); };
                t.Start();
            }
            catch (Exception ex)
            {
                // If the overlay can't be shown for some reason, still switch.
                busy = false;
                switchingTo = null;
                Log.Write("transition failed, switching directly: " + ex.Message);
                Done(tv, work());
            }
        }

        // Scaling and pointer size change at the same time; the slow part is Windows rescaling every app.
        static Transition.Work MakeWork(int scale, int pointer, bool save, Action alongside)
        {
            return delegate
            {
                if (alongside != null) try { alongside(); } catch { } // HDR switches behind the overlay too
                string pointerErr = null;
                var pt = new Thread(delegate() { pointerErr = PointerSize.Set(pointer); });
                pt.IsBackground = true;
                pt.Start();
                var sw = Stopwatch.StartNew();
                string scaleErr = DisplayScale.Set(scale, DisplayScale.TargetDevice(), save);
                long scaleMs = sw.ElapsedMilliseconds;
                pt.Join(5000);
                Log.Write("switch: scaling took " + scaleMs + " ms, scaling + pointer " + sw.ElapsedMilliseconds + " ms");
                if (scaleErr != null && pointerErr != null) return scaleErr + "; " + pointerErr;
                return scaleErr ?? pointerErr;
            };
        }

        void Done(bool tv, string err)
        {
            switchingTo = null;
            bool entering = tv && !(appliedTv.HasValue && appliedTv.Value);
            appliedTv = tv;
            if (entering) { BringPointer(); OpenOnEnter(); }
            Follow(tv);
            Log.Write((tv ? "Leanback mode" : "desktop mode") + " applied" + (err != null ? "; " + err : ""));
            UpdateUi();
            if (exitRequested) { ExitApp(); return; }
            if (WantTv != tv) Apply(false); // controller changed again mid-transition
        }

        void Preview()
        {
            if (busy) return;
            busy = true;
            bool tv = appliedTv.HasValue && appliedTv.Value;
            var t = new Transition(tv, "preview", delegate { Thread.Sleep(1200); return null; }, settings);
            t.Finished += delegate { busy = false; if (exitRequested) ExitApp(); else Apply(false); };
            t.Start();
        }

        void SetMode(string mode)
        {
            settings.Mode = mode;
            overrideTv = null;
            asleepHold = false;
            SaveOverride();
            pendingReason = "manual";
            try { settings.Save(); } catch (Exception ex) { Log.Write("save failed: " + ex.Message); }
            Apply(false);
        }

        void ReloadSettings()
        {
            try
            {
                string oldName = settings.ScreenName, oldDev = activeDevice;
                int oldNormal = settings.NormalScale;
                bool wasTv = appliedTv.HasValue && appliedTv.Value;
                settings = Settings.Load();
                if (!string.Equals(oldName, settings.ScreenName, StringComparison.OrdinalIgnoreCase)) ScreenChosen(oldDev, oldNormal, wasTv);
                games.Configure(settings);
                Log.Write("settings reloaded");
                if (!string.Equals(hotkey.Current, settings.Hotkey, StringComparison.OrdinalIgnoreCase)) RegisterHotkey();
                ApplyHomeSettings();
                if (appliedTv.HasValue && appliedTv.Value && !settings.TvHdr) FollowHdr(false); // HDR switched off in settings
                tray.Visible = settings.ShowTrayIcon;
                Apply(true); // re-apply current mode with the new numbers
            }
            catch (Exception ex) { Log.Write("reload failed: " + ex.Message); }
        }

        void UpdateUi()
        {
            bool tv = appliedTv.HasValue && appliedTv.Value;
            string why = !string.Equals(settings.Mode, "Auto", StringComparison.OrdinalIgnoreCase) ? "always"
                : overrideTv.HasValue ? (asleepHold ? "controller asleep" : "shortcut")
                : (stableConnected ? "controller on" : "controller off");
            string text = (tv ? "Leanback mode" : "Desktop mode") + " (" + why + ")";
            if (heldFor != null) text = (tv ? "Desktop mode" : "Leanback mode") + " when you leave " + Path.GetFileNameWithoutExtension(heldFor);
            tray.Icon = tv ? iconTv : iconNormal;
            string tip = "Leanback Mode: " + text;
            tray.Text = tip.Length > 63 ? text.Substring(0, Math.Min(text.Length, 63)) : tip; // Windows allows 63 characters
            statusItem.Text = text;
            if (toggleItem != null && hotkey != null)
                toggleItem.ShortcutKeyDisplayString = hotkey.Current ?? "(shortcut unavailable)";
            mouseStatusItem.Text = pausedByHand ? "Controller mouse paused" : mousePausedByUs ? "Controller mouse paused (" + pausedFor + ")"
                : MouseMapper.IsRunning() ? "Controller mouse on" : "Controller mouse off (AntiMicroX not running)";
            pauseInGamesItem.Checked = settings.PauseMouseInGames;
            pauseNowItem.Text = mousePausedByUs || !MouseMapper.IsRunning() ? "Turn controller mouse on" : "Pause controller mouse";
            WriteStatus(tv, why);
            autoItem.Checked = string.Equals(settings.Mode, "Auto", StringComparison.OrdinalIgnoreCase);
            tvItem.Checked = string.Equals(settings.Mode, "TV", StringComparison.OrdinalIgnoreCase);
            normalItem.Checked = string.Equals(settings.Mode, "Normal", StringComparison.OrdinalIgnoreCase);
        }

        // status.ini: what the toolkit app shows. Only rewritten when something changed.
        string lastStatus;
        string switchingTo; // "TV" or "Desktop" while a switch is under way
        void WriteStatus(bool tv, string why)
        {
            string mouse = mousePausedByUs ? "paused" : MouseMapper.IsRunning() ? "on" : "off";
            string text = "Mode=" + (tv ? "TV" : "Desktop") + Environment.NewLine +
                          "Why=" + why + Environment.NewLine +
                          "Controller=" + (stableConnected && lastFound != null ? lastFound : "") + Environment.NewLine +
                          "LastController=" + (lastFound ?? "") + Environment.NewLine +
                          "Mouse=" + mouse + (mousePausedByUs && pausedFor != null ? " (" + pausedFor + ")" : "") + Environment.NewLine +
                          "Hotkey=" + (hotkey != null && hotkey.Current != null ? hotkey.Current : "") + Environment.NewLine +
                          "Screen=" + settings.ScreenName + Environment.NewLine +
                          "ScreenConnected=" + (activeDevice != null ? "true" : "false") + Environment.NewLine +
                          "Switching=" + (switchingTo ?? "") + Environment.NewLine +
                          "WaitingFor=" + (heldFor != null ? Path.GetFileNameWithoutExtension(heldFor) : "") + Environment.NewLine;
            if (text == lastStatus) return;
            lastStatus = text;
            try { File.WriteAllText(Path.Combine(Settings.Dir, "status.ini"), text); } catch { }
        }

        void ExitApp()
        {
            if (busy) { exitRequested = true; return; } // finish the current transition first
            poll.Stop();
            if (appliedTv.HasValue && appliedTv.Value)
            {
                exitRequested = true;
                busy = true; // block other switches while we restore
                var t = new Transition(false, "manual", MakeWork(settings.NormalScale, settings.NormalPointerSize, true, delegate { FollowHdr(false); }), settings);
                t.Finished += delegate { Log.Write("exit: restored normal mode"); Quit(); };
                try { t.Start(); }
                catch { DisplayScale.Set(settings.NormalScale); PointerSize.Set(settings.NormalPointerSize); Quit(); }
                return;
            }
            Log.Write("exit");
            Quit();
        }

        void Quit()
        {
            layer.Shutdown();
            if (menu != null) try { menu.Close(); } catch { }
            QuickMenu.IsOpen = false;
            Follow(false); // sound and HDR back the way they were
            if (mousePausedByUs) ResumeMouse("Leanback Mode closing"); // never leave the controller mouse off
            try { File.Delete(Path.Combine(Settings.Dir, "status.ini")); } catch { }
            if (hotkey != null) hotkey.Dispose();
            try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged; } catch { }
            try { Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch; } catch { }
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }

        // The controller from the toolkit's icon set (OysterGlyphs, at the end of this file): in Leanback
        // blues while Leanback mode is on, in greys while the desktop is.
        static Icon MakeIcon(bool on)
        {
            int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
            var tones = on ? null : OysterGlyphs.Tones(Color.FromArgb(0x8E, 0x93, 0x9E));
            using (var bmp = OysterGlyphs.Draw("leanback", size, tones, false))
                return Icon.FromHandle(bmp.GetHicon());
        }

        static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}

// "Check for updates" in the tray menu: the toolkit tray app's Updates page when it's installed,
// otherwise the small Oyster Toolkit updates window that comes with tools installed on their own.
static class OysterUpdates
{
    public static void Open()
    {
        string data = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "OysterToolkit");
        string tray = System.IO.Path.Combine(data, @"App\OysterToolkit.exe"), updater = System.IO.Path.Combine(data, @"Updater\OysterUpdater.exe");
        try
        {
            if (System.IO.File.Exists(tray)) System.Diagnostics.Process.Start(tray, "--settings --page about");
            else if (System.IO.File.Exists(updater)) System.Diagnostics.Process.Start(updater);
            else System.Diagnostics.Process.Start("https://2wanderingcrows.github.io/oyster-toolkit/");
        }
        catch { }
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
