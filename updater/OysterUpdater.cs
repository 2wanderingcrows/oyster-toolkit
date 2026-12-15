// Oyster Toolkit updates
//
// Keeps tools you installed on their own (with "Install just this" on the website) up to date, for
// PCs that don't have the toolkit tray app. The tray app does the same job itself, so when it's
// installed this program does nothing and the installer removes it.
//
// The installer builds it into %LOCALAPPDATA%\OysterToolkit\Updater\OysterUpdater.exe, adds a Start
// menu entry ("Oyster Toolkit updates") and starts it at sign-in with --background.
//
//   OysterUpdater.exe               the small updates window: installed tools, "Update automatically",
//                                   Check for updates, Update now
//   OysterUpdater.exe --background  every few hours, download manifest.ini from the website (a few hundred
//                                   bytes) and compare it with installed.ini. With automatic updates on, it
//                                   installs a newer version once you've been away from the PC for 10
//                                   minutes. With them off, it shows one notification per new update.
//   OysterUpdater.exe --selftest <folder>   draws the window with sample data (CI)
//   OysterUpdater.exe --make-icon <file>    writes the app icon (the installer uses it)
//
// Installing an update downloads install.ps1 from the website and runs it hidden with
// OYSTER_MODE=update, exactly as the tray app does: it reinstalls only the tools that changed and keeps
// their settings. The "Update automatically" choice is AutoUpdate in %LOCALAPPDATA%\OysterToolkit\settings.ini,
// the same setting the tray app uses, so it carries over if you install the tray app later.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace OysterUpdater
{
    // ======================================================================
    // The focus ring is for the keyboard only, as in Windows 11. A button, switch or slider pressed with the mouse,
    // pen or touch never takes the keyboard focus: the window keeps it instead. So a button's "keyboard focused" look
    // never shows after a click, and WPF has nothing to hand the focus (and the ring) back to the next time the
    // window is activated or opened, even when the click itself hid the window or opened another app (the old fix
    // took the focus away after the click, which was too late in those two cases). A hidden window also forgets
    // what had the focus, and re-reads where the pointer is when it shows again, so no hover shade stays behind.
    // Tab and the arrow keys still move the focus, with the ring. Text boxes, lists and menus behave as before.
    // The same helper is in the tray app, Sound Mixer, the setup app and the updater: keep them in step.
    // ======================================================================
    static class FocusRing
    {
        static bool done;
        static readonly System.Windows.DependencyProperty HookedProperty = System.Windows.DependencyProperty.RegisterAttached(
            "FocusRingHooked", typeof(bool), typeof(FocusRing), new System.Windows.PropertyMetadata(false));

        public static void Install()
        {
            if (done) return;
            done = true;
            System.Windows.EventManager.RegisterClassHandler(typeof(System.Windows.UIElement), System.Windows.Input.Keyboard.PreviewGotKeyboardFocusEvent,
                new System.Windows.Input.KeyboardFocusChangedEventHandler(OnPreviewFocus), true);
            System.Windows.EventManager.RegisterClassHandler(typeof(System.Windows.Window), System.Windows.FrameworkElement.LoadedEvent,
                new System.Windows.RoutedEventHandler(OnWindowLoaded), true);
            HookKeys();
        }

        // Every key this thread's windows get, whatever has the focus (even nothing), and even if a control handles it.
        static readonly System.Collections.Generic.HashSet<System.Windows.Threading.Dispatcher> keysHooked = new System.Collections.Generic.HashSet<System.Windows.Threading.Dispatcher>();
        static void HookKeys()
        {
            lock (keysHooked) if (!keysHooked.Add(System.Windows.Threading.Dispatcher.CurrentDispatcher)) return;
            System.Windows.Input.InputManager.Current.PreNotifyInput += delegate(object s, System.Windows.Input.NotifyInputEventArgs e)
            {
                var k = e.StagingItem.Input as System.Windows.Input.KeyEventArgs;
                if (k != null && k.RoutedEvent == System.Windows.Input.Keyboard.PreviewKeyDownEvent) OnKey(k);
            };
        }

        // Whether the last key pressed in this app moves around (Tab, arrows, an access key...). Alt, Ctrl, Shift and
        // the Windows key alone don't: they're also tapped on the way to other apps.
        static bool navKey;

        static void OnKey(System.Windows.Input.KeyEventArgs e)
        {
            var k = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            navKey = k != System.Windows.Input.Key.LeftAlt && k != System.Windows.Input.Key.RightAlt
                && k != System.Windows.Input.Key.LeftCtrl && k != System.Windows.Input.Key.RightCtrl
                && k != System.Windows.Input.Key.LeftShift && k != System.Windows.Input.Key.RightShift
                && k != System.Windows.Input.Key.LWin && k != System.Windows.Input.Key.RWin && k != System.Windows.Input.Key.None;
        }

        // The keyboard is moving the focus right now: the last thing the person did in this app was a key that moves.
        static bool FromKeyboard()
        {
            return navKey && System.Windows.Input.InputManager.Current.MostRecentInputDevice is System.Windows.Input.KeyboardDevice;
        }

        // Controls whose pressed or hovered look is all they need from the pointer. Anything else (text boxes, lists,
        // menus, combo boxes) still takes the focus on a click, because it needs the keyboard afterwards.
        static bool PointerOnly(object o)
        {
            return o is System.Windows.Controls.Primitives.ButtonBase || o is System.Windows.Controls.Slider
                || o is System.Windows.Controls.Primitives.Thumb || o is System.Windows.Controls.Primitives.ScrollBar
                || o is System.Windows.Controls.ScrollViewer;
        }

        static bool PointerPressed()
        {
            var dev = System.Windows.Input.InputManager.Current.MostRecentInputDevice;
            if (!(dev is System.Windows.Input.MouseDevice || dev is System.Windows.Input.StylusDevice)) return false;
            return System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed
                || System.Windows.Input.Mouse.RightButton == System.Windows.Input.MouseButtonState.Pressed
                || System.Windows.Input.Mouse.MiddleButton == System.Windows.Input.MouseButtonState.Pressed;
        }

        // A button, slider or scroll bar takes the keyboard focus only from the keyboard. Any other way (a mouse press,
        // Windows handing the focus back when the window comes to the front again, code) is refused, so the ring that
        // marks the keyboard's place can't show after a click. Before tray 2.10 and Sound Mixer 1.55 only a press was refused: WPF still
        // remembered the pressed button as the window's focus and gave it back, ring and all, when a click had sent
        // the front to another app and it came back (Sound Mixer's like button, whose press pokes the browser).
        static void OnPreviewFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            // The event tunnels from the window down to the control: act once, at the control itself.
            if (!ReferenceEquals(sender, e.NewFocus) || !PointerOnly(e.NewFocus) || FromKeyboard()) return;
            e.Handled = true;   // the control doesn't take the focus, so it can't show the ring
            var el = (System.Windows.DependencyObject)e.NewFocus;
            var w = System.Windows.Window.GetWindow(el);
            var old = e.OldFocus as System.Windows.DependencyObject;
            bool press = PointerPressed();
            // When the keyboard focus is refused, Focus() remembers the control as its window's focus instead, to give it
            // back later. Forget it, just after (Focus() is still running now).
            el.Dispatcher.BeginInvoke(new Action(delegate
            {
                var scope = System.Windows.Input.FocusManager.GetFocusScope(el);
                if (scope != null && ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(scope), el))
                    System.Windows.Input.FocusManager.SetFocusedElement(scope, null);
            }), System.Windows.Threading.DispatcherPriority.Send);
            if (!press || w == null || old == null || old == w) return;
            // Whatever had the focus before (a text box, or a button reached with Tab) gives it up, as on Windows:
            // the text box saves what was typed, and the ring goes away. Just after this press, not during it.
            w.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!w.IsActive || !w.IsKeyboardFocusWithin || w.IsKeyboardFocused) return;
                if (!w.Focus()) System.Windows.Input.Keyboard.ClearFocus();
            }), System.Windows.Threading.DispatcherPriority.Send);
        }

        static void OnWindowLoaded(object sender, System.Windows.RoutedEventArgs e)
        {
            var w = sender as System.Windows.Window;
            if (w == null || (bool)w.GetValue(HookedProperty)) return;
            HookKeys();   // a window on another thread of the app
            w.SetValue(HookedProperty, true);
            w.IsVisibleChanged += delegate
            {
                if (!w.IsVisible)
                {
                    // Opening again starts fresh, like a Windows flyout: nothing is focused, nothing has the ring.
                    System.Windows.Input.FocusManager.SetFocusedElement(w, null);
                    return;
                }
                w.Dispatcher.BeginInvoke(new Action(delegate { System.Windows.Input.Mouse.Synchronize(); }), System.Windows.Threading.DispatcherPriority.Input);
            };
        }

        // ------------------------------------------------------------------
        // For the self-test. Really presses the mouse on every button in a window that's on screen, and lets go away
        // from it (so nothing is clicked), then hides the window and shows it again, the way a click that opens
        // another app or closes the panel does. No control may have the keyboard focus afterwards, and every one must
        // look exactly as it did before it was touched: no ring, border or hover shade left behind. Before
        // that, another window takes the front and gives it back, without hiding: nothing may get the focus back. Then
        // Tab must still give a control the focus, for the keyboard.
        // ------------------------------------------------------------------
        public static bool SelfTest(System.Windows.Window w, string name, System.Text.StringBuilder report, int limit, Func<System.Windows.Controls.Primitives.ButtonBase, bool> skip)
        {
            bool ok = true;
            int pressed = 0, looked = 0;
            try
            {
                Install();
                w.Topmost = true;
                w.ShowActivated = true;
                if (!w.IsVisible) w.Show();
                Front(w);
                Pump(400);
                var screen = new System.Windows.Rect(0, 0, GetSystemMetrics(0), GetSystemMetrics(1));
                var park = new System.Windows.Point(screen.Right - 3, screen.Bottom - 3);
                if (new System.Windows.Rect(w.Left, w.Top, w.ActualWidth, w.ActualHeight).Contains(park)) park = new System.Windows.Point(3, screen.Bottom - 3);
                SetCursorPos((int)park.X, (int)park.Y);
                Pump(300);

                var all = new System.Collections.Generic.List<System.Windows.Controls.Primitives.ButtonBase>();
                Collect(w, w, screen, all, skip);
                var before = new System.Collections.Generic.List<byte[]>();
                foreach (var b in all) before.Add(Snap(b));

                for (int i = 0; i < all.Count && pressed < limit; i++)
                {
                    var b = all[i];
                    if (!b.IsVisible || !b.IsEnabled) continue;
                    var c = b.PointToScreen(new System.Windows.Point(b.ActualWidth / 2, b.ActualHeight / 2));
                    Front(w);
                    SetCursorPos((int)c.X, (int)c.Y);
                    Pump(60);
                    Press(true);
                    Pump(80);
                    bool held = b.IsKeyboardFocusWithin;
                    SetCursorPos((int)park.X, (int)park.Y);
                    Pump(60);
                    Press(false);
                    Pump(60);
                    pressed++;
                    if (held || b.IsKeyboardFocusWithin)
                    {
                        ok = false;
                        report.AppendLine("FAILED: " + name + ": " + Describe(b) + " took the keyboard focus from a mouse press");
                    }
                }

                // The click that hands the press on to another app (a browser's like button, Windows' own mixer): the
                // window loses the front and gets it back without hiding. Windows then gives the keyboard focus back to
                // whatever the window remembers, so a press must leave nothing remembered (Sound Mixer 1.54's like button).
                var other = new System.Windows.Window { Width = 160, Height = 90, Left = 8, Top = screen.Bottom - 140, ShowInTaskbar = false,
                    WindowStyle = System.Windows.WindowStyle.ToolWindow, Topmost = true, ShowActivated = true, Title = "away" };
                other.Show();
                other.Activate();
                Pump(300);
                bool away = !w.IsActive;
                Back(w);
                Pump(400);
                var back = System.Windows.Input.Keyboard.FocusedElement as System.Windows.DependencyObject;
                if (back != null && back != w && PointerOnly(back))
                {
                    ok = false;
                    report.AppendLine("FAILED: " + name + ": " + Describe(back) + " got the keyboard focus (and its ring) back when the window came to the front again");
                }
                for (int i = 0; i < all.Count; i++)
                {
                    var b = all[i];
                    if (b.IsVisible && b.IsKeyboardFocusWithin && b != back)
                    {
                        ok = false;
                        report.AppendLine("FAILED: " + name + ": " + Describe(b) + " has the keyboard focus after the window came to the front again");
                    }
                }
                if (!away) report.AppendLine("focus ring " + name + ": note: the other window didn't take the front, so coming back wasn't tested");
                other.Close();
                Pump(100);

                // The click that opens another app or hides the panel, then opening it again.
                w.Hide();
                Pump(150);
                w.Show();
                Front(w);
                SetCursorPos((int)park.X, (int)park.Y);
                Pump(500);
                var fe = System.Windows.Input.Keyboard.FocusedElement as System.Windows.DependencyObject;
                if (fe != null && fe != w && PointerOnly(fe))
                {
                    ok = false;
                    report.AppendLine("FAILED: " + name + ": " + Describe(fe) + " got the keyboard focus back when the window opened again");
                }
                for (int i = 0; i < all.Count; i++)
                {
                    var b = all[i];
                    if (!b.IsVisible) continue;
                    looked++;
                    if (b.IsKeyboardFocusWithin)
                    {
                        ok = false;
                        report.AppendLine("FAILED: " + name + ": " + Describe(b) + " has the keyboard focus after reopening");
                    }
                    int diff = Diff(before[i], Snap(b));
                    int area = Math.Max(1, (int)(Math.Ceiling(b.ActualWidth) * Math.Ceiling(b.ActualHeight)));
                    if (diff > Math.Max(12, area / 100))
                    {
                        ok = false;
                        report.AppendLine("FAILED: " + name + ": " + Describe(b) + " looks different after a press and reopening (" + diff + " pixels: a border, ring or shade stayed)");
                    }
                }

                // The keyboard still gets the ring.
                Front(w);
                Pump(100);
                Key(0x09);
                Pump(250);
                var kf = System.Windows.Input.Keyboard.FocusedElement as System.Windows.DependencyObject;
                bool tab = kf != null && kf != w && kf is System.Windows.Media.Visual && w.IsAncestorOf((System.Windows.Media.Visual)kf);
                if (!tab)
                {
                    ok = false;
                    report.AppendLine("FAILED: " + name + ": Tab didn't move the keyboard focus to a control");
                }
                report.AppendLine("focus ring " + name + ": pressed " + pressed + " of " + all.Count + " buttons, compared " + looked + ", Tab " + (tab ? "reaches " + Describe(kf) : "does nothing") + (ok ? ", OK" : ""));
                if (pressed == 0) { ok = false; report.AppendLine("FAILED: " + name + ": no button on screen to press"); }
            }
            catch (Exception ex)
            {
                ok = false;
                report.AppendLine("FAILED: " + name + ": focus ring test: " + ex.Message);
            }
            finally
            {
                try { w.Hide(); } catch { }
            }
            return ok;
        }

        static void Collect(System.Windows.DependencyObject d, System.Windows.Window w, System.Windows.Rect screen, System.Collections.Generic.List<System.Windows.Controls.Primitives.ButtonBase> list, Func<System.Windows.Controls.Primitives.ButtonBase, bool> skip)
        {
            var ui = d as System.Windows.UIElement;
            if (ui != null && (ui.Visibility != System.Windows.Visibility.Visible || !ui.IsEnabled || !ui.IsHitTestVisible)) return;
            if (d is System.Windows.Controls.Slider || d is System.Windows.Controls.Primitives.ScrollBar) return;   // their parts repeat while held
            var b = d as System.Windows.Controls.Primitives.ButtonBase;
            if (b != null && skip != null && skip(b)) return;
            if (b != null && !(b is System.Windows.Controls.Primitives.RepeatButton) && b.ActualWidth >= 8 && b.ActualHeight >= 8)
            {
                try
                {
                    var mid = new System.Windows.Point(b.ActualWidth / 2, b.ActualHeight / 2);
                    var c = b.PointToScreen(mid);
                    var hit = System.Windows.Media.VisualTreeHelper.HitTest(w, b.TranslatePoint(mid, w));
                    var v = hit == null ? null : hit.VisualHit;
                    if (screen.Contains(c) && v != null && (v == b || b.IsAncestorOf(v))) { list.Add(b); return; }
                }
                catch { }
            }
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Collect(System.Windows.Media.VisualTreeHelper.GetChild(d, i), w, screen, list, skip);
        }

        static byte[] Snap(System.Windows.FrameworkElement el)
        {
            int pw = Math.Max(1, (int)Math.Ceiling(el.ActualWidth)), ph = Math.Max(1, (int)Math.Ceiling(el.ActualHeight));
            var dv = new System.Windows.Media.DrawingVisual();
            using (var dc = dv.RenderOpen())
                dc.DrawRectangle(new System.Windows.Media.VisualBrush(el) { Stretch = System.Windows.Media.Stretch.None, AlignmentX = System.Windows.Media.AlignmentX.Left, AlignmentY = System.Windows.Media.AlignmentY.Top },
                    null, new System.Windows.Rect(0, 0, pw, ph));
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(pw, ph, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            rtb.Render(dv);
            var px = new byte[pw * ph * 4];
            rtb.CopyPixels(px, pw * 4, 0);
            return px;
        }

        static int Diff(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return int.MaxValue / 2;
            int n = 0;
            for (int i = 0; i < a.Length; i += 4)
                if (Math.Abs(a[i] - b[i]) > 40 || Math.Abs(a[i + 1] - b[i + 1]) > 40 || Math.Abs(a[i + 2] - b[i + 2]) > 40 || Math.Abs(a[i + 3] - b[i + 3]) > 40) n++;
            return n;
        }

        static string Describe(object o)
        {
            var fe = o as System.Windows.FrameworkElement;
            string what = o == null ? "nothing" : o.GetType().Name;
            if (fe == null) return what;
            string label = System.Windows.Automation.AutomationProperties.GetName(fe);
            if (string.IsNullOrEmpty(label))
            {
                var cc = fe as System.Windows.Controls.ContentControl;
                if (cc != null && cc.Content is string) label = (string)cc.Content;
                else
                {
                    var tb = FirstText(fe);
                    if (tb != null) label = tb.Text;
                }
            }
            if (string.IsNullOrEmpty(label) && fe.ToolTip is string) label = (string)fe.ToolTip;
            if (!string.IsNullOrEmpty(fe.Name)) what += " " + fe.Name;
            return string.IsNullOrEmpty(label) ? what : what + " \"" + label + "\"";
        }

        static System.Windows.Controls.TextBlock FirstText(System.Windows.DependencyObject d)
        {
            var tb = d as System.Windows.Controls.TextBlock;
            if (tb != null && !string.IsNullOrEmpty(tb.Text)) return tb;
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) { var r = FirstText(System.Windows.Media.VisualTreeHelper.GetChild(d, i)); if (r != null) return r; }
            return null;
        }

        static void Front(System.Windows.Window w)
        {
            try
            {
                var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                if (GetForegroundWindow() != h)
                {
                    // A key tap first lets this process bring its window to the front (Windows' foreground rule).
                    keybd_event(0x12, 0, 0, UIntPtr.Zero);
                    keybd_event(0x12, 0, 2, UIntPtr.Zero);
                    SetForegroundWindow(h);
                }
                w.Activate();
            }
            catch { }
        }

        // Back to the front from another window of this app (no key tap: that would count as keyboard use).
        static void Back(System.Windows.Window w)
        {
            try
            {
                SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(w).Handle);
                w.Activate();
            }
            catch { }
        }

        static void Pump(int ms)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); frame.Continue = false; };
            t.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        static void Press(bool down) { mouse_event(down ? 2u : 4u, 0, 0, 0, UIntPtr.Zero); }
        static void Key(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); keybd_event(vk, 0, 2, UIntPtr.Zero); }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            try
            {
                if (first == "--background") return Background.Run();
                if (first == "--make-icon") { OysterGlyphs.WriteIco(args.Length > 1 ? args[1] : "updater.ico", delegate(int s) { return OysterGlyphs.Draw("oyster", s, null, false); }); return 0; }
                if (first == "--selftest") return UpdatesWindow.SelfTest(args.Length > 1 ? args[1] : ".");
                // The tray app has its own Updates page: open that instead.
                if (Core.TrayInstalled) { Core.OpenTray(); return 0; }
                return UpdatesWindow.Run();
            }
            catch (Exception ex) { Core.Log("stopped: " + ex); return 1; }
        }
    }

    // ------------------------------------------------------------------ shared parts

    class Tool
    {
        public string Id, Name, Have, Newest;
        public bool Pending { get { return Newest != null && Newest.Length > 0 && Have != Newest; } }
    }

    class CheckResult
    {
        public List<Tool> Tools = new List<Tool>();
        public string Build = "", Installer = "";
        public List<Tool> Pending { get { return Tools.FindAll(delegate(Tool t) { return t.Pending; }); } }
        public string PendingText
        {
            get { return string.Join(", ", Pending.ConvertAll(delegate(Tool t) { return t.Name + " " + t.Newest; }).ToArray()); }
        }
    }

    static class Core
    {
        public const string Site = "https://2wanderingcrows.github.io/oyster-toolkit/";
        public const string Version = "1.0";
        public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OysterToolkit");
        public static string Settings { get { return Path.Combine(Data, "settings.ini"); } }
        public static string VersionFile { get { return Path.Combine(Data, "installed.ini"); } }
        public static string StatusFile { get { return Path.Combine(Data, "update-status.ini"); } }
        public static string Dir { get { return Path.Combine(Data, "Updater"); } }
        public static string Cache { get { return Path.Combine(Dir, "manifest.ini"); } }
        public static string TrayExe { get { return Path.Combine(Data, @"App\OysterToolkit.exe"); } }

        public static bool TrayInstalled
        {
            get { return Ini.Read(VersionFile).ContainsKey("toolkit") || File.Exists(TrayExe); }
        }

        public static void OpenTray()
        {
            try { Process.Start(TrayExe, "--settings --page about"); } catch (Exception ex) { Log("couldn't open the tray app: " + ex.Message); }
        }

        public static bool Auto
        {
            get { return Ini.Bool(Ini.Read(Settings), "AutoUpdate", true); }
            set { Ini.Set(Settings, "AutoUpdate", value ? "true" : "false"); Log("automatic updates " + (value ? "on" : "off")); }
        }

        // The tools on this PC, with the newest versions from the website (or the last copy of the list
        // when offline is true and nothing could be downloaded).
        public static CheckResult Check(bool offline)
        {
            Dictionary<string, string> m;
            if (offline) m = Ini.Read(Cache);
            else
            {
                string text = Download(Site + "manifest.ini?t=" + DateTime.UtcNow.Ticks);
                m = Ini.Parse(text);
                if (!m.ContainsKey("tools")) throw new Exception("the update list from the website was empty");
                try { Directory.CreateDirectory(Dir); File.WriteAllText(Cache, text, Encoding.ASCII); } catch { }
            }
            var r = new CheckResult();
            r.Build = Ini.Get(m, "build", "");
            r.Installer = Ini.Get(m, "installer", "");
            var have = Ini.Read(VersionFile);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in Ini.Get(m, "tools", "").Split(','))
            {
                string id = raw.Trim();
                if (id.Length == 0 || id == "toolkit") continue;
                string mine = Ini.Get(have, id, "");
                if (mine.Length == 0)
                {
                    string detect = Ini.Get(m, id + ".detect", "");
                    if (detect.Length == 0 || !File.Exists(Environment.ExpandEnvironmentVariables(detect))) continue;
                    mine = "?"; // installed before versions were recorded
                }
                seen.Add(id);
                string newest = Ini.Get(m, id + ".version", "");
                // Tools that need administrator rights update when you run their installer yourself.
                if (Ini.Bool(m, id + ".admin", false)) newest = "";
                r.Tools.Add(new Tool { Id = id, Name = Ini.Get(m, id + ".name", id), Have = mine, Newest = newest });
            }
            foreach (var pair in have)
                if (pair.Key != "toolkit" && !seen.Contains(pair.Key))
                    r.Tools.Add(new Tool { Id = pair.Key, Name = pair.Key, Have = pair.Value, Newest = "" });
            r.Tools.Sort(delegate(Tool a, Tool b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return r;
        }

        public static bool AnyToolInstalled
        {
            get
            {
                foreach (var k in Ini.Read(VersionFile).Keys) if (k != "toolkit") return true;
                return false;
            }
        }

        // Download install.ps1 from the toolkit's own website and start it hidden in update mode.
        public static Process StartUpdate(string installerUrl)
        {
            string text = null;
            if (!string.IsNullOrEmpty(installerUrl) && installerUrl.StartsWith(Site, StringComparison.OrdinalIgnoreCase))
                try { text = Download(installerUrl + "?t=" + DateTime.UtcNow.Ticks); } catch { }
            if (text == null) text = Download(Site + "install.ps1?t=" + DateTime.UtcNow.Ticks);
            if (text.IndexOf("##OYSTER-POWERSHELL-BELOW##", StringComparison.Ordinal) < 0) throw new Exception("the download wasn't the toolkit installer");
            string work = Path.Combine(Dir, "work"), script = Path.Combine(work, "install.ps1"), log = Path.Combine(Data, "update-log.txt");
            Directory.CreateDirectory(work);
            File.WriteAllText(script, text, Encoding.ASCII);
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            string cmd = "Start-Transcript -LiteralPath '" + log.Replace("'", "''") + "' -Force | Out-Null; " +
                         "try { & '" + script.Replace("'", "''") + "' } finally { Stop-Transcript | Out-Null }";
            var psi = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"" + cmd + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = work;
            psi.EnvironmentVariables["OYSTER_MODE"] = "update";
            Ini.Set(Settings, "LastUpdateAttempt", DateTime.Now.ToString("o", CultureInfo.InvariantCulture));
            return Process.Start(psi);
        }

        // What the last update did, from update-status.ini ("" if nothing yet).
        public static string LastResult
        {
            get
            {
                var d = Ini.Read(StatusFile);
                string result = Ini.Get(d, "Result", ""), when = Ini.Get(d, "Checked", "");
                DateTime t;
                string at = DateTime.TryParseExact(when, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? Friendly(t) : when;
                if (result == "updated") return "Updated " + at + ": " + Ini.Get(d, "Updated", "") + ".";
                if (result == "failed") return "The update " + at + " didn’t finish for " + Ini.Get(d, "Failed", "") + ". The log is update-log.txt in " + Data + ".";
                return "";
            }
        }

        public static string Friendly(DateTime t)
        {
            if (t.Date == DateTime.Today) return "today at " + t.ToString("t", CultureInfo.CurrentCulture);
            if (t.Date == DateTime.Today.AddDays(-1)) return "yesterday at " + t.ToString("t", CultureInfo.CurrentCulture);
            return "on " + t.ToString("MMM d", CultureInfo.CurrentCulture) + " at " + t.ToString("t", CultureInfo.CurrentCulture);
        }

        static string Download(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "OysterToolkitUpdates/" + Version;
                wc.Headers[HttpRequestHeader.CacheControl] = "no-cache";
                wc.Encoding = Encoding.UTF8;
                return wc.DownloadString(url);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        // Time since the last key press, mouse move or controller input.
        public static TimeSpan IdleTime()
        {
            var info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(info);
            if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
            return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime));
        }

        static readonly object logLock = new object();
        public static void Log(string text)
        {
            lock (logLock)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    string file = Path.Combine(Dir, "log.txt");
                    if (File.Exists(file) && new FileInfo(file).Length > 256 * 1024) File.Delete(file);
                    File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text + Environment.NewLine);
                }
                catch { }
            }
        }
    }

    static class Ini
    {
        public static Dictionary<string, string> Parse(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                int eq = line.IndexOf('=');
                if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return d;
        }

        public static Dictionary<string, string> Read(string path)
        {
            try { if (File.Exists(path)) return Parse(File.ReadAllText(path)); } catch { }
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public static string Get(Dictionary<string, string> d, string key, string fallback)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : fallback;
        }

        public static bool Bool(Dictionary<string, string> d, string key, bool fallback)
        {
            string v = Get(d, key, "").ToLowerInvariant();
            if (v == "true" || v == "1" || v == "yes" || v == "on") return true;
            if (v == "false" || v == "0" || v == "no" || v == "off") return false;
            return fallback;
        }

        // Change one key and keep every other line (the tray app shares this file).
        public static void Set(string path, string key, string value)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    var lines = File.Exists(path) ? new List<string>(File.ReadAllLines(path)) : new List<string>();
                    bool done = false;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        string t = lines[i].Trim();
                        int eq = t.IndexOf('=');
                        if (eq > 0 && !t.StartsWith("#") && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                        {
                            lines[i] = key + "=" + value;
                            done = true;
                        }
                    }
                    if (!done) lines.Add(key + "=" + value);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllLines(path, lines.ToArray());
                    return;
                }
                catch (IOException) { Thread.Sleep(100); }
            }
        }
    }

    // ------------------------------------------------------------------ in the background

    static class Background
    {
        static readonly TimeSpan CheckEvery = TimeSpan.FromHours(3);
        static readonly TimeSpan IdleNeeded = TimeSpan.FromMinutes(10);
        static readonly TimeSpan RetryAfter = TimeSpan.FromHours(6);

        public static int Run()
        {
            bool mine;
            using (var only = new Mutex(true, @"Local\OysterToolkitUpdaterBackground", out mine))
            {
                if (!mine) return 0;
                Core.Log("started (" + Core.Version + ")");
                DateTime next = DateTime.Now.AddMinutes(2), lastAttempt = DateTime.MinValue;
                DateTime t;
                if (DateTime.TryParseExact(Ini.Get(Ini.Read(Core.Settings), "LastUpdateAttempt", ""), "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) lastAttempt = t;
                CheckResult ready = null;
                while (true)
                {
                    Thread.Sleep(TimeSpan.FromSeconds(30));
                    // The tray app took over, or every tool was removed: nothing left to do.
                    if (Core.TrayInstalled) { Core.Log("the tray app is installed; it keeps the tools up to date"); return 0; }
                    if (!Core.AnyToolInstalled) { Core.Log("no tools installed"); return 0; }

                    if (DateTime.Now >= next)
                    {
                        try
                        {
                            ready = Core.Check(false);
                            next = DateTime.Now + CheckEvery;
                            if (ready.Pending.Count == 0) ready = null;
                            else Core.Log("update available (" + ready.Build + "): " + ready.PendingText);
                        }
                        catch (Exception ex) { Core.Log("update check failed: " + ex.Message); next = DateTime.Now.AddMinutes(30); continue; }

                        // Automatic updates off: say so once per new update, and leave it to you.
                        if (ready != null && !Core.Auto)
                        {
                            var s = Ini.Read(Core.Settings);
                            if (Ini.Get(s, "UpdaterNotified", "") != ready.Build)
                            {
                                Ini.Set(Core.Settings, "UpdaterNotified", ready.Build);
                                Notify.Show("Update available", ready.PendingText + ". Select to see it.");
                            }
                        }
                    }

                    if (ready == null || !Core.Auto) continue;
                    if (DateTime.Now - lastAttempt < RetryAfter || Core.IdleTime() < IdleNeeded) continue;
                    lastAttempt = DateTime.Now;
                    try
                    {
                        Core.Log("updating to " + ready.Build + ": " + ready.PendingText);
                        using (var p = Core.StartUpdate(ready.Installer)) p.WaitForExit();
                        Core.Log("update finished: " + Core.LastResult);
                    }
                    catch (Exception ex) { Core.Log("update failed to start: " + ex.Message); }
                    ready = null;
                    next = DateTime.Now.AddMinutes(1); // see what's left
                }
            }
        }
    }

    // A Windows notification that opens the updates window when selected. It uses its own short-lived
    // thread, so nothing of the notification area is loaded the rest of the time.
    static class Notify
    {
        public static void Show(string title, string text)
        {
            var th = new Thread(delegate()
            {
                try
                {
                    using (var bmp = OysterGlyphs.Draw("oyster", 32, null, false))
                    using (var icon = new WF.NotifyIcon())
                    {
                        IntPtr h = bmp.GetHicon();
                        icon.Icon = SD.Icon.FromHandle(h);
                        icon.Text = "Oyster Toolkit updates";
                        icon.Visible = true;
                        var timer = new WF.Timer { Interval = 30000 };
                        EventHandler open = delegate
                        {
                            try { Process.Start(Process.GetCurrentProcess().MainModule.FileName); } catch { }
                            WF.Application.ExitThread();
                        };
                        icon.BalloonTipClicked += open;
                        icon.Click += open;
                        icon.BalloonTipClosed += delegate { WF.Application.ExitThread(); };
                        timer.Tick += delegate { WF.Application.ExitThread(); };
                        timer.Start();
                        icon.ShowBalloonTip(10000, title, text, WF.ToolTipIcon.None);
                        WF.Application.Run();
                        timer.Dispose();
                        icon.Visible = false;
                        DestroyIcon(h);
                    }
                }
                catch (Exception ex) { Core.Log("notification failed: " + ex.Message); }
            });
            th.SetApartmentState(ApartmentState.STA);
            th.IsBackground = true;
            th.Start();
        }

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    }

    // ------------------------------------------------------------------ the window

    class UpdatesWindow
    {
        Window w;
        CheckBox auto;
        StackPanel list;
        TextBlock status;
        Button check, update;
        CheckResult result;
        bool busy;
        Brush sub, accentText;
        readonly bool dark;

        UpdatesWindow(bool dark) { this.dark = dark; }

        public static int Run()
        {
            bool mine;
            using (var only = new Mutex(true, @"Local\OysterToolkitUpdaterWindow", out mine))
            {
                if (!mine) { Focus(); return 0; }
                var app = new Application();
                FocusRing.Install();   // the focus ring is for the keyboard only
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                var u = new UpdatesWindow(DarkMode());
                u.Build();
                u.Fill(SafeOffline());
                u.w.Loaded += delegate { u.CheckNow(); };
                app.Run(u.w);
                return 0;
            }
        }

        // CI: draw the window with sample data, light and dark, to PNG files.
        public static int SelfTest(string folder)
        {
            Directory.CreateDirectory(folder);
            var report = new StringBuilder();
            int bad = 0;
            FocusRing.Install();
            foreach (bool d in new[] { false, true })
            {
                try
                {
                    var u = new UpdatesWindow(d);
                    u.Build();
                    var r = new CheckResult { Build = "sample" };
                    r.Tools.Add(new Tool { Id = "leanback", Name = "Leanback Mode", Have = "1.14", Newest = "1.16" });
                    r.Tools.Add(new Tool { Id = "soundmixer", Name = "Sound Mixer", Have = "1.20", Newest = "1.20" });
                    r.Tools.Add(new Tool { Id = "windowtabs", Name = "Window Tabs", Have = "1.11", Newest = "1.11" });
                    u.Fill(r);
                    u.status.Text = "Checked today at 9:41 AM. An update is ready for Leanback Mode 1.16.";
                    u.w.WindowStartupLocation = WindowStartupLocation.Manual;
                    u.w.Left = -10000; u.w.ShowActivated = false; u.w.ShowInTaskbar = false;
                    u.w.Show();
                    u.w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
                    var root = (FrameworkElement)u.w.Content;
                    var bmp = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * 2), (int)Math.Ceiling(root.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
                    var visual = new DrawingVisual();
                    using (var dc = visual.RenderOpen())
                    {
                        dc.DrawRectangle(u.w.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                        dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                    }
                    bmp.Render(visual);
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bmp));
                    using (var f = File.Create(Path.Combine(folder, d ? "updater-dark.png" : "updater.png"))) enc.Save(f);
                    report.AppendLine((d ? "dark" : "light") + ": drawn " + root.ActualWidth + "x" + root.ActualHeight);
                    // No button keeps a focus ring or border after a mouse press, then hiding and showing the window.
                    if (!d)
                    {
                        u.w.Left = 16; u.w.Top = 16;
                        if (!FocusRing.SelfTest(u.w, "updater", report, 40, null)) bad++;
                    }
                    u.w.Close();
                }
                catch (Exception ex) { bad++; report.AppendLine((d ? "dark" : "light") + ": FAILED " + ex); }
            }
            try
            {
                var live = Core.Check(false);
                report.AppendLine("live manifest " + live.Build + ", tools on this PC: " + live.Tools.Count);
            }
            catch (Exception ex) { report.AppendLine("live manifest: " + ex.Message); }
            File.WriteAllText(Path.Combine(folder, "updater-selftest.txt"), report.ToString());
            return bad;
        }

        static CheckResult SafeOffline()
        {
            try { return Core.Check(true); } catch { return new CheckResult(); }
        }

        static bool DarkMode()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Oyster Toolkit updates' Width='480' SizeToContent='Height' ResizeMode='CanMinimize' WindowStartupLocation='CenterScreen'
        Background='$BG' Foreground='$TEXT' FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='14' UseLayoutRounding='True'>
  <Window.Resources>
    <Style x:Key='Btn' TargetType='Button'>
      <Setter Property='Background' Value='$BTN'/>
      <Setter Property='Foreground' Value='$TEXT'/>
      <Setter Property='BorderBrush' Value='$BTNLINE'/>
      <Setter Property='Padding' Value='18,6'/>
      <Setter Property='MinHeight' Value='34'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Grid>
              <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='5'/>
              <Border x:Name='Shade' Background='$SHADE' CornerRadius='5' Opacity='0'/>
              <Border x:Name='Ring' BorderBrush='$TEXT' BorderThickness='2' CornerRadius='6' Margin='-3' Opacity='0'/>
              <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Shade' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.12'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
                <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Shade' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.2'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.85'/></Trigger>
              <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Ring' Property='Opacity' Value='1'/></Trigger>
              <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='Accent' TargetType='Button' BasedOn='{StaticResource Btn}'>
      <Setter Property='Background' Value='$ACCENT'/>
      <Setter Property='BorderBrush' Value='$ACCENT'/>
      <Setter Property='Foreground' Value='$ONACCENT'/>
      <Setter Property='FontWeight' Value='SemiBold'/>
    </Style>
    <Style x:Key='Switch' TargetType='CheckBox'>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='CheckBox'>
            <Grid Background='Transparent' Width='44' Height='24'>
              <Border x:Name='Ring' BorderBrush='$TEXT' BorderThickness='2' CornerRadius='14' Margin='-3' Opacity='0'/>
              <Border x:Name='Track' CornerRadius='10' Width='40' Height='20' BorderThickness='1' BorderBrush='$SUB' Background='Transparent'/>
              <Border x:Name='Shade' CornerRadius='10' Width='40' Height='20' Background='$SHADE' Opacity='0'/>
              <Ellipse x:Name='Knob' Width='12' Height='12' Fill='$SUB' HorizontalAlignment='Left' Margin='8,0,0,0'>
                <Ellipse.RenderTransform><TranslateTransform/></Ellipse.RenderTransform>
              </Ellipse>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='Track' Property='Background' Value='$ACCENT'/>
                <Setter TargetName='Track' Property='BorderBrush' Value='$ACCENT'/>
                <Setter TargetName='Knob' Property='Fill' Value='$ONACCENT'/>
                <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='16' Duration='0:0:0.18'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.EnterActions>
                <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='0' Duration='0:0:0.18'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.ExitActions>
              </Trigger>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Shade' Property='Opacity' Value='1'/></Trigger>
              <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Ring' Property='Opacity' Value='1'/></Trigger>
              <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='Card' TargetType='Border'>
      <Setter Property='Background' Value='$CARD'/>
      <Setter Property='BorderBrush' Value='$LINE'/>
      <Setter Property='BorderThickness' Value='1'/>
      <Setter Property='CornerRadius' Value='8'/>
      <Setter Property='Padding' Value='18,14'/>
    </Style>
  </Window.Resources>
  <StackPanel Margin='24,22,24,24'>
    <StackPanel Orientation='Horizontal'>
      <Image x:Name='Logo' Width='32' Height='32' VerticalAlignment='Center'/>
      <TextBlock Text='Oyster Toolkit updates' Margin='12,0,0,0' FontSize='20' FontWeight='SemiBold' FontFamily='Segoe UI Variable Display, Segoe UI' VerticalAlignment='Center'/>
    </StackPanel>
    <TextBlock Margin='0,10,0,0' Foreground='$SUB' TextWrapping='Wrap'
               Text='Keeps the tools you installed on their own up to date. Updates keep your settings.'/>
    <Border Style='{StaticResource Card}' Margin='0,18,0,0'>
      <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
        <StackPanel Margin='0,0,16,0'>
          <TextBlock Text='Update automatically' FontWeight='SemiBold'/>
          <TextBlock Margin='0,3,0,0' FontSize='12.5' Foreground='$SUB' TextWrapping='Wrap'
                     Text='Checks every few hours and installs updates while you are away from the PC.'/>
        </StackPanel>
        <CheckBox x:Name='Auto' Grid.Column='1' Style='{StaticResource Switch}' VerticalAlignment='Center' AutomationProperties.Name='Update automatically'/>
      </Grid>
    </Border>
    <Border Style='{StaticResource Card}' Margin='0,8,0,0'>
      <StackPanel>
        <TextBlock Text='Installed tools' FontWeight='SemiBold'/>
        <StackPanel x:Name='List' Margin='0,6,0,0'/>
      </StackPanel>
    </Border>
    <TextBlock x:Name='Status' Margin='2,16,2,0' Foreground='$SUB' TextWrapping='Wrap'/>
    <WrapPanel HorizontalAlignment='Right' Margin='0,18,0,0'>
      <Button x:Name='Check' Style='{StaticResource Btn}' Content='Check for updates'/>
      <Button x:Name='Update' Style='{StaticResource Accent}' Content='Update now' Margin='8,0,0,0' Visibility='Collapsed'/>
    </WrapPanel>
  </StackPanel>
</Window>";

        void Build()
        {
            string x = Xaml
                .Replace("$BG", dark ? "#202020" : "#F3F3F3")
                .Replace("$CARD", dark ? "#2B2B2B" : "#FBFBFB")
                .Replace("$LINE", dark ? "#1D1D1D" : "#E5E5E5")
                .Replace("$TEXT", dark ? "#FFFFFF" : "#1B1B1B")
                .Replace("$SUB", dark ? "#C8C8C8" : "#5D5D5D")
                .Replace("$BTNLINE", dark ? "#3A3A3A" : "#D6D6D6")
                .Replace("$BTN", dark ? "#2D2D2D" : "#FDFDFD")
                .Replace("$SHADE", dark ? "#14FFFFFF" : "#0C000000")
                .Replace("$ONACCENT", dark ? "#000000" : "#FFFFFF")
                .Replace("$ACCENT", dark ? "#60CDFF" : "#005FB8");
            w = (Window)XamlReader.Parse(x);
            auto = (CheckBox)w.FindName("Auto");
            list = (StackPanel)w.FindName("List");
            status = (TextBlock)w.FindName("Status");
            check = (Button)w.FindName("Check");
            update = (Button)w.FindName("Update");
            sub = (Brush)new BrushConverter().ConvertFromString(dark ? "#C8C8C8" : "#5D5D5D");
            accentText = (Brush)new BrushConverter().ConvertFromString(dark ? "#60CDFF" : "#005FB8");

            var logo = ToImage(OysterGlyphs.Draw("oyster", 64, null, false));
            ((Image)w.FindName("Logo")).Source = logo;
            w.Icon = logo;

            auto.IsChecked = Core.Auto;
            auto.Checked += delegate { Core.Auto = true; Describe(); };
            auto.Unchecked += delegate { Core.Auto = false; Describe(); };
            check.Click += delegate { CheckNow(); };
            update.Click += delegate { UpdateNow(); };
            w.SourceInitialized += delegate
            {
                // A dark title bar to match (Windows 10 20H1 and later; ignored elsewhere).
                int on = dark ? 1 : 0;
                try { DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref on, 4); } catch { }
            };
        }

        static BitmapSource ToImage(SD.Bitmap bmp)
        {
            using (bmp)
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, SD.Imaging.ImageFormat.Png);
                ms.Position = 0;
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.StreamSource = ms;
                img.EndInit();
                img.Freeze();
                return img;
            }
        }

        void Fill(CheckResult r)
        {
            result = r;
            list.Children.Clear();
            if (r.Tools.Count == 0)
            {
                list.Children.Add(new TextBlock { Text = "No tools found on this PC yet.", Foreground = sub, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            }
            foreach (var t in r.Tools)
            {
                var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = t.Name, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) });
                string have = t.Have == "?" ? "Installed" : "Version " + t.Have;
                var right = new TextBlock { Text = t.Pending ? have + "  →  " + t.Newest : have, Foreground = t.Pending ? accentText : sub, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
                if (t.Pending) right.FontWeight = FontWeights.SemiBold;
                Grid.SetColumn(right, 1);
                row.Children.Add(right);
                list.Children.Add(row);
            }
            update.Visibility = r.Pending.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void Describe()
        {
            if (busy || result == null) return;
            var last = Core.LastResult;
            string text;
            if (result.Pending.Count == 0) text = "Everything is up to date.";
            else if (Core.Auto) text = "An update is ready for " + result.PendingText + ". It installs by itself the next time you are away from the PC, or select Update now.";
            else text = "An update is ready for " + result.PendingText + ". Automatic updates are off, so it waits for you.";
            status.Text = (checkedAt.HasValue ? "Checked " + Core.Friendly(checkedAt.Value) + ". " : "") + text + (last.Length > 0 ? " " + last : "");
        }

        DateTime? checkedAt;

        void Busy(bool on, string text)
        {
            busy = on;
            check.IsEnabled = !on;
            update.IsEnabled = !on;
            if (text != null) status.Text = text;
        }

        void CheckNow()
        {
            if (busy) return;
            Busy(true, "Checking for updates");
            CheckResult r = null;
            string err = null;
            Async(delegate { try { r = Core.Check(false); } catch (Exception ex) { err = ex.Message; } }, delegate
            {
                Busy(false, null);
                if (err != null)
                {
                    Core.Log("update check failed: " + err);
                    status.Text = "Couldn’t reach the toolkit’s website. Check your internet connection and try again. (" + err + ")";
                    return;
                }
                checkedAt = DateTime.Now;
                Fill(r);
                Describe();
            });
        }

        void UpdateNow()
        {
            if (busy || result == null || result.Pending.Count == 0) return;
            string what = result.PendingText;
            Busy(true, "Updating " + what + ". This takes about a minute, and the tools restart by themselves.");
            string err = null;
            var installer = result.Installer;
            Core.Log("updating now: " + what);
            Async(delegate
            {
                try { using (var p = Core.StartUpdate(installer)) p.WaitForExit(); }
                catch (Exception ex) { err = ex.Message; }
            }, delegate
            {
                Busy(false, null);
                if (err != null)
                {
                    Core.Log("update failed to start: " + err);
                    status.Text = "The update couldn’t start: " + err;
                    return;
                }
                Core.Log("update finished: " + Core.LastResult);
                CheckNow();
            });
        }

        void Async(Action work, Action done)
        {
            var d = w.Dispatcher;
            ThreadPool.QueueUserWorkItem(delegate
            {
                work();
                d.BeginInvoke(done);
            });
        }

        static void Focus()
        {
            IntPtr h = FindWindow(null, "Oyster Toolkit updates");
            if (h != IntPtr.Zero) { ShowWindow(h, 9); SetForegroundWindow(h); }
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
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
