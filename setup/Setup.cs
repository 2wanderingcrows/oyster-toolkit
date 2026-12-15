// Oyster Toolkit Setup
// ---------------------------------------------------------------------------
// A small window for installing, updating and removing the toolkit's tools, so nobody has to answer
// prompts in a command window. It holds the same all-in-one installer as the website (install.ps1,
// with every tool's source inside) and runs it hidden, without its menu:
//   OYSTER_MODE=install|uninstall  OYSTER_TOOLS=leanback,toolkit,...
// It reads the "##OYSTER begin/end <tool>" lines the installer prints to show progress.
//
// After an install it copies itself to %LOCALAPPDATA%\OysterToolkit\Setup and adds
// "Oyster Toolkit" to Settings > Apps (for this user only, no admin rights), so the toolkit
// can be changed or removed from there.
//
// Built by scripts/build-setup.ps1 (in GitHub Actions) with the C# compiler that ships with Windows.
// Embedded resources: Setup.xaml, Theme.xaml (the tray app's styles), install.ps1, manifest.ini.
//
// Options:
//   --uninstall                 open on "Remove tools"
//   --silent [ids|all]          install without a window (default: all), exit code 0 when everything worked
//   --make-icon <file.ico>      write the app icon (used by the build)
//   --selftest <folder>         render every screen to PNG with sample data and check bindings, then exit
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using SD = System.Drawing;

[assembly: AssemblyTitle("Oyster Toolkit Setup")]
[assembly: AssemblyDescription("Installs, updates and removes the Oyster Toolkit tools")]
[assembly: AssemblyCompany("Oyster Toolkit (open source)")]
[assembly: AssemblyProduct("Oyster Toolkit")]
[assembly: AssemblyCopyright("MIT License. Source: github.com/2wanderingcrows/oyster-toolkit")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace OysterToolkitSetup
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
        public const string Site = "https://2wanderingcrows.github.io/oyster-toolkit/";
        public const string Repo = "https://github.com/2wanderingcrows/oyster-toolkit";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OysterToolkit";

        public static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public static string Root { get { return Path.Combine(Local, "OysterToolkit"); } }
        public static string SetupDir { get { return Path.Combine(Root, "Setup"); } }
        public static string SetupCopy { get { return Path.Combine(SetupDir, "OysterToolkitSetup.exe"); } }
        public static string TrayExe { get { return Path.Combine(Root, @"App\OysterToolkit.exe"); } }
        // The toolkit's folder and Settings > Apps entry before it was renamed from Windows Unlocked Toolkit.
        public const string LegacyName = "WindowsUnlockedToolkit";
        public static string LegacyRoot { get { return Path.Combine(Local, LegacyName); } }

        [STAThread]
        static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            CopyLegacySettings();
            try
            {
                if (first == "--make-icon") return MakeIcon(args.Length > 1 ? args[1] : "setup.ico");
                if (first == "--selftest") return SelfTest.Run(args.Length > 1 ? args[1] : ".");
                if (first == "--silent") return Silent(args.Length > 1 ? args[1] : "all");

                var app = new Application();
                FocusRing.Install();   // the focus ring is for the keyboard only

                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message, "Oyster Toolkit Setup");
                    e.Handled = true;
                };
                Ui.LoadTheme(app);
                SmoothScroll.Install(delegate { return SystemParameters.ClientAreaAnimation; });
                var vm = new SetupVm(Manifest.Load(), first == "--uninstall");
                var w = Ui.BuildWindow(vm);
                app.Run(w);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Oyster Toolkit Setup couldn't start:\n\n" + ex.Message, "Oyster Toolkit Setup");
                return 1;
            }
        }

        static int Silent(string ids)
        {
            var m = Manifest.Load();
            if (ids == "all") ids = string.Join(",", m.Ids.ToArray());
            var log = new StringBuilder();
            int rc = Runner.RunBlocking("install", ids, log);
            if (rc == 0) Registration.Register(m);
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "OysterToolkitSetup.log"), log.ToString()); } catch { }
            return rc;
        }

        // Bring settings and installed versions over from the old Windows Unlocked Toolkit folder, so this
        // shows what's on the PC. Never overwrites. The installer does the same; the tray app removes the old folder.
        static void CopyLegacySettings()
        {
            try
            {
                if (!Directory.Exists(LegacyRoot)) return;
                Directory.CreateDirectory(Root);
                foreach (var f in Directory.GetFiles(LegacyRoot))
                {
                    string to = Path.Combine(Root, Path.GetFileName(f));
                    if (!File.Exists(to)) try { File.Copy(f, to); } catch { }
                }
                foreach (var d in Directory.GetDirectories(LegacyRoot))
                {
                    string n = Path.GetFileName(d);
                    if (n.Equals("App", StringComparison.OrdinalIgnoreCase) || n.Equals("updates", StringComparison.OrdinalIgnoreCase) || n.Equals("Setup", StringComparison.OrdinalIgnoreCase)) continue;
                    CopyTree(d, Path.Combine(Root, n));
                }
            }
            catch { }
        }

        static void CopyTree(string from, string to)
        {
            if (Directory.Exists(to)) return;
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from)) try { File.Copy(f, Path.Combine(to, Path.GetFileName(f))); } catch { }
            foreach (var d in Directory.GetDirectories(from)) CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
        }

        static int MakeIcon(string path)
        {
            OysterGlyphs.WriteIco(path, Ui.DrawLogo);
            return 0;
        }
    }

    // ------------------------------------------------------------------ what's in this setup, and what's on the PC

    class ToolInfo
    {
        public string Id, Name, Version, Summary, Detect;
        public bool Admin;
    }

    class Manifest
    {
        public string Build = "";
        public List<string> Ids = new List<string>();
        public List<ToolInfo> Tools = new List<ToolInfo>();

        public static string Resource(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new FileNotFoundException("Setup was built without " + name + ".");
                using (var r = new StreamReader(s)) return r.ReadToEnd();
            }
        }

        public static Dictionary<string, string> Parse(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return d;
        }

        public static string Get(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : "";
        }

        public static Manifest Load() { return FromText(Resource("manifest.ini")); }

        public static Manifest FromText(string text)
        {
            var d = Parse(text);
            var m = new Manifest();
            m.Build = Get(d, "build");
            foreach (var raw in Get(d, "tools").Split(','))
            {
                string id = raw.Trim();
                if (id.Length == 0) continue;
                m.Ids.Add(id);
                var t = new ToolInfo();
                t.Id = id;
                t.Name = Get(d, id + ".name");
                t.Version = Get(d, id + ".version");
                t.Summary = Get(d, id + ".summary");
                t.Detect = Get(d, id + ".detect");
                t.Admin = Get(d, id + ".admin") == "true";
                m.Tools.Add(t);
            }
            return m;
        }

        // The version on this PC, "?" if it's there from before versions were recorded, or null.
        public static string InstalledVersion(ToolInfo t)
        {
            var have = Parse(File.Exists(VersionFile) ? File.ReadAllText(VersionFile) : "");
            string v = Get(have, t.Id);
            if (v.Length > 0) return v;
            if (t.Detect.Length > 0 && File.Exists(Environment.ExpandEnvironmentVariables(t.Detect))) return "?";
            return null;
        }

        public static string VersionFile { get { return Path.Combine(Program.Root, "installed.ini"); } }
    }

    // Settings > Apps entry, for this user.
    static class Registration
    {
        public static void Register(Manifest m)
        {
            try
            {
                string self = Process.GetCurrentProcess().MainModule.FileName;
                Directory.CreateDirectory(Program.SetupDir);
                if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(Program.SetupCopy), StringComparison.OrdinalIgnoreCase))
                    File.Copy(self, Program.SetupCopy, true);
                using (var k = Registry.CurrentUser.CreateSubKey(Program.UninstallKey))
                {
                    string exe = "\"" + Program.SetupCopy + "\"";
                    k.SetValue("DisplayName", "Oyster Toolkit");
                    k.SetValue("DisplayVersion", DisplayVersion(m.Build));
                    k.SetValue("Publisher", "Oyster Toolkit (open source)");
                    k.SetValue("DisplayIcon", Program.SetupCopy + ",0");
                    k.SetValue("InstallLocation", Program.Root);
                    k.SetValue("UninstallString", exe + " --uninstall");
                    k.SetValue("ModifyPath", exe);
                    k.SetValue("URLInfoAbout", Program.Site);
                    k.SetValue("HelpLink", Program.Repo + "/issues");
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", 2048, RegistryValueKind.DWord);
                    k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                }
                // The entry from before the rename.
                Registry.CurrentUser.DeleteSubKeyTree(Program.UninstallKey.Replace("OysterToolkit", Program.LegacyName), false);
            }
            catch { }
        }

        // When nothing is left: take the entry away and delete the setup copy once this window closes.
        public static void Unregister()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(Program.UninstallKey, false); } catch { }
            try
            {
                if (!Directory.Exists(Program.SetupDir)) return;
                var psi = new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"" + Program.SetupDir + "\"");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                Process.Start(psi).Dispose();
            }
            catch { }
        }

        static string DisplayVersion(string build)
        {
            // "2026-11-25 (abc1234)" -> "2026.11.25"
            string date = build.Split(' ')[0];
            return date.Replace('-', '.');
        }
    }

    // ------------------------------------------------------------------ running the installer

    static class Runner
    {
        static string ScriptPath()
        {
            string dir = Path.Combine(Path.GetTempPath(), "OysterToolkitSetup");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "install.ps1");
            File.WriteAllText(path, Manifest.Resource("install.ps1"), Encoding.ASCII);
            return path;
        }

        public static Process Start(string mode, string ids, Action<string> line, Action<int> exited)
        {
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            var psi = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + ScriptPath() + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.WorkingDirectory = Path.GetTempPath();
            psi.EnvironmentVariables["OYSTER_MODE"] = mode;
            psi.EnvironmentVariables["OYSTER_TOOLS"] = ids;
            var p = new Process();
            p.StartInfo = psi;
            p.EnableRaisingEvents = true;
            p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) line(e.Data); };
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) line(e.Data); };
            p.Exited += delegate { p.WaitForExit(); exited(p.ExitCode); };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            return p;
        }

        public static int RunBlocking(string mode, string ids, StringBuilder log)
        {
            bool ok = false;
            var done = new ManualResetEvent(false);
            using (var p = Start(mode, ids, delegate(string l) { lock (log) { log.AppendLine(l); if (l.Trim() == "##OYSTER done ok") ok = true; } }, delegate { done.Set(); }))
                done.WaitOne();
            return ok ? 0 : 1;
        }
    }

    // ------------------------------------------------------------------ view models

    abstract class Obs : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Raise([CallerMemberName] string name = null)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }
        public void RaiseAll()
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    class Cmd : ICommand
    {
        readonly Action run;
        public Cmd(Action run) { this.run = run; }
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object p) { return true; }
        public void Execute(object p) { run(); }
    }

    class ToolItem : Obs
    {
        public ToolInfo Info;
        public SetupVm Owner;
        public string Installed;  // version on the PC, "?" or null
        bool selected;
        public bool InstallPick;  // remembered while the remove page is open
        public string State = "";  // "" | pending | running | ok | fail

        public string Name { get { return Info.Name; } }
        public string Summary { get { return Info.Summary; } }
        public string Mono { get { return Info.Name.Length > 0 ? Info.Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public Brush TileBrush { get { return Ui.ToolBrush(Info.Id); } }
        public string VersionText { get { return "v" + Info.Version; } }
        public bool IsInstalled { get { return Installed != null; } }
        public bool HasUpdate { get { return Installed != null && Installed != Info.Version; } }

        public string Badge
        {
            get
            {
                if (Owner.Mode == "remove") return Installed == "?" ? "Installed" : "v" + Installed + " installed";
                if (Installed == null) return Info.Admin ? "Needs admin" : "";
                if (Installed == Info.Version) return "Installed";
                return Installed == "?" ? "Update" : "Update from v" + Installed;
            }
        }
        public bool HasBadge { get { return Badge.Length > 0; } }
        public bool Listed { get { return Owner.Mode != "remove" || IsInstalled; } }

        public bool Selected
        {
            get { return selected; }
            set { selected = value; Raise(); if (Owner != null) Owner.SelectionChanged(); }
        }
        public void SetQuiet(bool value) { selected = value; RaiseAll(); }

        public bool InRun { get { return State.Length > 0; } }
        public bool IsPending { get { return State == "pending"; } }
        public bool IsRunning { get { return State == "running"; } }
        public bool IsOk { get { return State == "ok"; } }
        public bool IsFail { get { return State == "fail"; } }
        public string StepText
        {
            get
            {
                bool remove = Owner.RunMode == "uninstall";
                switch (State)
                {
                    case "pending": return "Waiting";
                    case "running": return remove ? "Removing\u2026" : HasUpdate ? "Updating\u2026" : "Installing\u2026";
                    case "ok": return remove ? "Removed" : "Ready";
                    case "fail": return "Didn\u2019t finish";
                }
                return "";
            }
        }
    }

    class SetupVm : Obs
    {
        readonly Manifest manifest;
        public ObservableCollection<ToolItem> Tools { get; private set; }
        public string Mode = "choose";     // choose | remove | work | done
        public string RunMode = "install"; // install | uninstall
        bool autoUpdate, showLog, doneOk;
        readonly StringBuilder log = new StringBuilder();
        Process proc;
        public Window Window;

        public SetupVm(Manifest m, bool startOnRemove)
        {
            manifest = m;
            Tools = new ObservableCollection<ToolItem>();
            foreach (var info in m.Tools)
            {
                var t = new ToolItem();
                t.Info = info; t.Owner = this;
                t.Installed = Manifest.InstalledVersion(info);
                Tools.Add(t);
            }
            bool any = AnyInstalled;
            foreach (var t in Tools) t.SetQuiet(any ? t.IsInstalled : true);
            var settings = Manifest.Parse(File.Exists(SettingsFile) ? File.ReadAllText(SettingsFile) : "");
            autoUpdate = Manifest.Get(settings, "AutoUpdate") != "false";
            if (startOnRemove && any) ShowRemove();
        }

        static string SettingsFile { get { return Path.Combine(Program.Root, "settings.ini"); } }
        bool AnyInstalled { get { foreach (var t in Tools) if (t.IsInstalled) return true; return false; } }
        ToolItem Tray { get { foreach (var t in Tools) if (t.Info.Id == "toolkit") return t; return null; } }

        public void SelectionChanged() { RaiseAll(); }

        int Count { get { int n = 0; foreach (var t in Tools) if (t.Selected && t.Listed) n++; return n; } }

        // ---------------- header
        public Brush LogoBrush { get { return Ui.Gradient("#2459E0", "#13A3B4"); } }
        public string Tagline { get { return "Free, open-source fixes for the small annoyances in Windows."; } }

        // ---------------- pick pages
        public bool IsChoose { get { return Mode == "choose"; } }
        public bool IsPicking { get { return Mode == "choose" || Mode == "remove"; } }
        public string PickTitle { get { return Mode == "remove" ? "Remove tools" : AnyInstalled ? "Your tools" : "Pick your tools"; } }
        public string PickHint
        {
            get
            {
                if (Mode == "remove") return "Each tool puts things back the way they were when it\u2019s removed.";
                return AnyInstalled ? "Switch on anything you\u2019d like to add. Installed tools update in place and keep your settings."
                                    : "Everything is switched on. Turn off anything you don\u2019t want.";
            }
        }
        public bool AutoUpdate { get { return autoUpdate && AutoUpdatePossible; } set { autoUpdate = value; RaiseAll(); } }
        public bool AutoUpdatePossible { get { var t = Tray; return t != null && (t.Selected || t.IsInstalled); } }
        public string AutoUpdateHint
        {
            get
            {
                if (!AutoUpdatePossible) return "Needs the Toolkit tray app, which checks for new versions.";
                return "New versions install quietly in the background while you\u2019re away from your PC. You can turn this off in the tray app\u2019s settings.";
            }
        }
        public string Fineprint
        {
            get
            {
                return "Each tool is built on your PC from readable source code, with no admin rights needed. Leanback Mode also installs AntiMicroX (free and open source) with winget if you don\u2019t have it. Build " + manifest.Build + ".";
            }
        }

        // ---------------- run and done pages
        public bool IsWork { get { return Mode == "work"; } }
        public bool IsDone { get { return Mode == "done"; } }
        public bool IsRunOrDone { get { return IsWork || IsDone; } }
        public bool DoneOk { get { return IsDone && doneOk; } }
        public bool DoneFailed { get { return IsDone && !doneOk; } }
        public Brush DoneBrush { get { return doneOk ? (Brush)Application.Current.Resources["Accent"] : Ui.Solid("#E5484D"); } }
        public string RunTitle
        {
            get
            {
                bool remove = RunMode == "uninstall";
                if (IsWork) return remove ? "Removing\u2026" : "Installing\u2026";
                if (!doneOk) return "Some things didn\u2019t finish";
                return remove ? "Removed" : "You\u2019re all set";
            }
        }
        public string RunHint
        {
            get
            {
                bool remove = RunMode == "uninstall";
                if (IsWork) return remove ? "This takes a few seconds." : "Each tool is being built on your PC. This takes a minute, and Windows may ask once to let AntiMicroX install.";
                if (!doneOk) return "Open the details below to see what happened. Running setup again usually fixes it; if not, report a problem and paste the details.";
                if (remove) return "Those tools are gone, and the settings they changed are back to how they were.";
                var tray = Tray;
                if (tray != null && tray.IsOk && File.Exists(Path.Combine(Program.Root, "start-off.txt")))
                    return "Every tool is installed and switched off, so nothing runs until you say so. Open the toolkit and turn on the ones you want.";
                if (tray != null && tray.IsOk) return "Look for the toolkit\u2019s icon in the tray, next to the clock (it may be under the \u02C4 arrow). Click it for quick switches, or open its settings.";
                return "Everything is running in the background.";
            }
        }
        public double Progress
        {
            get
            {
                int total = 0; double done = 0;
                foreach (var t in Tools)
                {
                    if (!t.InRun) continue;
                    total++;
                    if (t.IsOk || t.IsFail) done += 1; else if (t.IsRunning) done += 0.4;
                }
                return total == 0 ? 0 : done / total;
            }
        }
        public string LogText { get { return log.ToString(); } }
        public bool ShowLog { get { return showLog; } }
        public string LogButtonText { get { return showLog ? "Hide details" : "Show details"; } }
        public ICommand ToggleLog { get { return new Cmd(delegate { showLog = !showLog; RaiseAll(); }); } }

        // ---------------- bottom bar
        public string PrimaryText
        {
            get
            {
                if (Mode == "remove") return Count == 0 ? "Remove" : "Remove " + Plural(Count);
                if (Mode == "choose")
                {
                    int n = Count;
                    if (n == 0) return "Install";
                    bool allThere = true, anyNew = false;
                    foreach (var t in Tools) if (t.Selected) { if (!t.IsInstalled) allThere = false; if (t.HasUpdate || !t.IsInstalled) anyNew = true; }
                    if (allThere) return anyNew ? "Update" : "Reinstall";
                    return "Install " + Plural(n);
                }
                if (Mode == "done") { var tray = Tray; return tray != null && tray.IsOk && RunMode == "install" ? "Open the toolkit" : "Done"; }
                return "";
            }
        }
        public bool PrimaryEnabled { get { return !IsPicking || Count > 0; } }
        public bool HasPrimary { get { return Mode != "work"; } }
        public ICommand PrimaryCommand
        {
            get
            {
                return new Cmd(delegate
                {
                    if (Mode == "choose") Run("install");
                    else if (Mode == "remove") Run("uninstall");
                    else if (Mode == "done")
                    {
                        var tray = Tray;
                        if (tray != null && tray.IsOk && RunMode == "install" && File.Exists(Program.TrayExe))
                            try { Process.Start(Program.TrayExe, "--settings").Dispose(); } catch { }
                        if (Window != null) Window.Close();
                    }
                });
            }
        }

        public string SecondaryText { get { return Mode == "remove" ? "Back" : Mode == "done" ? "Close" : "Cancel"; } }
        public bool HasSecondary { get { return Mode == "remove" || Mode == "choose" || (Mode == "done" && PrimaryText != "Done"); } }
        public ICommand SecondaryCommand
        {
            get
            {
                return new Cmd(delegate
                {
                    if (Mode == "remove") ShowChoose();
                    else if (Window != null) Window.Close();
                });
            }
        }

        public string LinkText { get { return Mode == "choose" ? "Remove tools\u2026" : Mode == "done" && !doneOk ? "Report a problem" : ""; } }
        public bool HasLink { get { return (Mode == "choose" && AnyInstalled) || (Mode == "done" && !doneOk); } }
        public ICommand LinkCommand
        {
            get
            {
                return new Cmd(delegate
                {
                    if (Mode == "choose") ShowRemove();
                    else Open(Program.Repo + "/issues");
                });
            }
        }

        static string Plural(int n) { return n == 1 ? "1 tool" : n + " tools"; }

        static void Open(string url)
        {
            try { var psi = new ProcessStartInfo(url); psi.UseShellExecute = true; Process.Start(psi).Dispose(); } catch { }
        }

        void ShowRemove()
        {
            Mode = "remove";
            foreach (var t in Tools) { t.InstallPick = t.Selected; t.SetQuiet(false); }
            RaiseAll();
        }

        void ShowChoose()
        {
            Mode = "choose";
            foreach (var t in Tools) t.SetQuiet(t.InstallPick);
            RaiseAll();
        }

        // ---------------- running
        public void Run(string runMode)
        {
            RunMode = runMode;
            var ids = new List<string>();
            foreach (var t in Tools)
            {
                bool pick = t.Selected && t.Listed;
                t.State = pick ? "pending" : "";
                if (pick) ids.Add(t.Info.Id);
            }
            if (ids.Count == 0) return;
            if (runMode == "install" && AutoUpdatePossible) SaveAutoUpdate(autoUpdate);
            Mode = "work";
            log.Length = 0;
            Refresh();
            var d = Dispatcher.CurrentDispatcher;
            try
            {
                proc = Runner.Start(runMode, string.Join(",", ids.ToArray()),
                    delegate(string line) { d.BeginInvoke(new Action(delegate { OnLine(line); })); },
                    delegate(int code) { d.BeginInvoke(new Action(delegate { Finish(); })); });
            }
            catch (Exception ex)
            {
                log.AppendLine("Couldn't start the installer: " + ex.Message);
                foreach (var t in Tools) if (t.IsPending) t.State = "fail";
                Finish();
            }
        }

        void OnLine(string line)
        {
            string l = line.Trim();
            if (l.StartsWith("##OYSTER ", StringComparison.Ordinal))
            {
                var parts = l.Substring(9).Split(' ');
                ToolItem t = parts.Length > 1 ? Find(parts[1]) : null;
                if (parts[0] == "begin" && t != null) t.State = "running";
                else if (parts[0] == "end" && t != null) t.State = parts.Length > 2 && parts[2] == "ok" ? "ok" : "fail";
                Refresh();
                return;
            }
            log.AppendLine(line);
            Raise("LogText");
            Ui.ScrollLog(Window);
        }

        ToolItem Find(string id) { foreach (var t in Tools) if (t.Info.Id == id) return t; return null; }

        void Finish()
        {
            if (Mode == "done") return;
            if (proc != null) { proc.Dispose(); proc = null; }
            doneOk = true;
            foreach (var t in Tools)
            {
                if (t.IsPending || t.IsRunning) t.State = "fail";
                if (t.IsFail) doneOk = false;
                t.Installed = Manifest.InstalledVersion(t.Info);
            }
            if (AnyInstalled) Registration.Register(manifest); else Registration.Unregister();
            Mode = "done";
            if (!doneOk) showLog = true;
            Refresh();
        }

        void Refresh()
        {
            foreach (var t in Tools) t.RaiseAll();
            RaiseAll();
        }

        public bool Busy { get { return Mode == "work"; } }

        static void SaveAutoUpdate(bool on)
        {
            try
            {
                Directory.CreateDirectory(Program.Root);
                var lines = File.Exists(SettingsFile) ? new List<string>(File.ReadAllLines(SettingsFile)) : new List<string>();
                bool found = false;
                for (int i = 0; i < lines.Count; i++)
                    if (lines[i].Trim().StartsWith("AutoUpdate=", StringComparison.OrdinalIgnoreCase)) { lines[i] = "AutoUpdate=" + (on ? "true" : "false"); found = true; }
                if (!found) lines.Add("AutoUpdate=" + (on ? "true" : "false"));
                File.WriteAllLines(SettingsFile, lines.ToArray());
            }
            catch { }
        }

        // ---------------- self-test helpers
        public void Sample(string mode)
        {
            Mode = mode;
            if (mode == "work" || mode == "done")
            {
                RunMode = "install";
                string[] states = mode == "work" ? new[] { "ok", "running", "pending", "pending" } : new[] { "ok", "ok", "ok", "ok" };
                for (int i = 0; i < Tools.Count; i++) Tools[i].State = i < states.Length ? states[i] : "pending";
                log.AppendLine("==> Building Leanback Mode");
                log.AppendLine("    built C:\\Users\\you\\AppData\\Local\\LeanbackMode\\LeanbackMode.exe");
                showLog = mode == "work";
                doneOk = true;
            }
            Refresh();
        }

        public void SampleInstalled()
        {
            for (int i = 0; i < Tools.Count; i++) Tools[i].Installed = i == 0 ? "1.0" : i == 1 ? Tools[i].Info.Version : null;
            foreach (var t in Tools) t.SetQuiet(t.IsInstalled);
            Refresh();
        }
    }

    // ------------------------------------------------------------------ look

    static class Ui
    {
        public static bool Dark;

        public static object LoadXaml(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new FileNotFoundException("Setup was built without " + name + ".");
                return XamlReader.Load(s);
            }
        }

        public static void LoadTheme(Application app) { LoadTheme(app, SystemDark()); }

        public static void LoadTheme(Application app, bool dark)
        {
            if (app.Resources.MergedDictionaries.Count == 0) app.Resources.MergedDictionaries.Add((ResourceDictionary)LoadXaml("Theme.xaml"));
            Dark = dark;
            var r = app.Resources;
            string[] keys = { "BgPage", "BgWin", "BgSide", "BgCard", "Line", "Ink", "Ink2", "Mut", "Soft", "Off" };
            string[] light = { "#F9F9FB", "#F4F4F7", "#ECECF1", "#FFFFFF", "#E3E3EA", "#1B1B21", "#3B3B45", "#6B6B76", "#EEEEF3", "#C9C9D2" };
            string[] darkC = { "#26262D", "#1C1C21", "#222228", "#2B2B32", "#3A3A43", "#F2F2F5", "#D2D2DA", "#9C9CA8", "#35353D", "#56565F" };
            for (int i = 0; i < keys.Length; i++) r[keys[i]] = Solid(dark ? darkC[i] : light[i]);
            r["Accent"] = Solid(dark ? "#6E8FF8" : "#3B6CF6");
            r["AccentInk"] = Solid("#FFFFFF");
        }

        static bool SystemDark()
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

        public static SolidColorBrush Solid(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static Brush Gradient(string a, string b)
        {
            var g = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a), (Color)ColorConverter.ConvertFromString(b), new Point(0, 0), new Point(1, 1));
            g.Freeze();
            return g;
        }

        // Same colours as the tray app's tool cards.
        public static Brush ToolBrush(string id)
        {
            switch (id)
            {
                case "leanback": return Gradient("#3B6CF6", "#7C5CFF");
                case "mediatabjump": return Gradient("#FF8A5B", "#E5487A");
                case "autozoom": return Gradient("#D98E04", "#B5452A");
                case "startupminimizer": return Gradient("#16A37B", "#0B5F6E");
                case "focusguard": return Gradient("#BC82F3", "#7B4DFF");
                case "soundmixer": return Gradient("#2DD4BF", "#0E8A9E");
                case "windowtabs": return Gradient("#7F87FF", "#4338CA");
                case "gamemode": return Gradient("#A3D93B", "#3E9B2A");
                case "toolkit": return Gradient("#0E8FA3", "#16A37B");
            }
            return Gradient("#5B6472", "#2A2F3A");
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static Window BuildWindow(SetupVm vm)
        {
            var w = (Window)LoadXaml("Setup.xaml");
            w.DataContext = vm;
            vm.Window = w;
            try
            {
                string self = Process.GetCurrentProcess().MainModule.FileName;
                using (var ico = SD.Icon.ExtractAssociatedIcon(self))
                    w.Icon = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            catch { }
            w.SourceInitialized += delegate
            {
                var h = new WindowInteropHelper(w).Handle;
                int on = Dark ? 1 : 0;
                try { DwmSetWindowAttribute(h, 20, ref on, 4); } catch { } // dark title bar to match
            };
            w.Closing += delegate(object s, CancelEventArgs e)
            {
                if (vm.Busy)
                {
                    e.Cancel = true;
                    MessageBox.Show(w, "Setup is still working. It closes by itself if you wait a moment.", "Oyster Toolkit Setup");
                }
            };
            return w;
        }

        public static void ScrollLog(Window w)
        {
            if (w == null) return;
            var box = w.FindName("Log") as TextBox;
            if (box != null) box.ScrollToEnd();
        }

        // The app icon: the oyster from the toolkit's icon set (OysterGlyphs, at the end of this file),
        // the same mark as the website and the tray app.
        public static SD.Bitmap DrawLogo(int size)
        {
            return OysterGlyphs.Draw("oyster", size, null, false);
        }

        static SD.Drawing2D.GraphicsPath Rounded(float x, float y, float w, float h, float r)
        {
            var p = new SD.Drawing2D.GraphicsPath();
            float d = r * 2;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Settle()
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
        }
    }

    // ------------------------------------------------------------------ self-test (CI)

    static class SelfTest
    {
        class Collector : TraceListener
        {
            public readonly StringBuilder Text = new StringBuilder();
            public int Count;
            public override void Write(string message) { Text.Append(message); }
            public override void WriteLine(string message) { Text.AppendLine(message); Count++; }
        }

        public static int Run(string outDir)
        {
            var report = new StringBuilder();
            var errors = new Collector();
            int rc = 0;
            try
            {
                Directory.CreateDirectory(outDir);
                PresentationTraceSources.Refresh();
                PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
                PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;

                var app = new Application();
                FocusRing.Install();   // the focus ring is for the keyboard only

                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var m = Manifest.Load();
                report.AppendLine("manifest: build " + m.Build + ", " + m.Tools.Count + " tools: " + string.Join(", ", m.Ids.ToArray()));
                if (m.Tools.Count == 0) { report.AppendLine("no tools in manifest.ini"); rc = 1; }
                string script = Manifest.Resource("install.ps1");
                if (script.IndexOf("##OYSTER-POWERSHELL-BELOW##", StringComparison.Ordinal) < 0) { report.AppendLine("install.ps1 isn't the toolkit installer"); rc = 1; }

                foreach (var dark in new[] { false, true })
                {
                    Ui.LoadTheme(app, dark);
                    string suffix = dark ? "-dark" : "";
                    var vm = new SetupVm(m, false);
                    foreach (var t in vm.Tools) { t.Installed = null; t.SetQuiet(true); }
                    var root = Detach(Ui.BuildWindow(vm));
                    vm.Sample("choose");
                    Save(root, Path.Combine(outDir, "setup-choose" + suffix + ".png"), report);
                    if (dark) continue;
                    vm.SampleInstalled();
                    Save(root, Path.Combine(outDir, "setup-update.png"), report);
                    vm.LinkCommand.Execute(null); // Remove tools...
                    Save(root, Path.Combine(outDir, "setup-remove.png"), report);
                    vm.SecondaryCommand.Execute(null); // Back
                    vm.Sample("work");
                    Save(root, Path.Combine(outDir, "setup-working.png"), report);
                    vm.Sample("done");
                    Save(root, Path.Combine(outDir, "setup-done.png"), report);
                }
                // No button or switch keeps a focus ring or border after a mouse press, then hiding and showing the window.
                Ui.LoadTheme(app, false);
                var liveVm = new SetupVm(m, false);
                foreach (var t in liveVm.Tools) { t.Installed = null; t.SetQuiet(true); }
                var live = Ui.BuildWindow(liveVm);
                liveVm.Sample("choose");
                live.WindowStartupLocation = WindowStartupLocation.Manual;
                live.Left = 16; live.Top = 16;
                if (!FocusRing.SelfTest(live, "setup", report, 40, null)) rc = 1;
                live.Close();
                using (var bmp = Ui.DrawLogo(256)) bmp.Save(Path.Combine(outDir, "setup-icon.png"));
            }
            catch (Exception ex)
            {
                report.AppendLine("FAILED: " + ex);
                rc = 1;
            }
            if (errors.Count > 0)
            {
                report.AppendLine("Binding problems:");
                report.Append(errors.Text);
                rc = 1;
            }
            report.AppendLine(rc == 0 ? "OK" : "FAILED");
            try { File.WriteAllText(Path.Combine(outDir, "selftest.txt"), report.ToString()); } catch { }
            return rc;
        }

        static FrameworkElement Detach(Window w)
        {
            var root = (FrameworkElement)w.Content;
            object data = w.DataContext;
            w.Content = null;
            root.DataContext = data;
            root.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
            root.SetResourceReference(TextElement.ForegroundProperty, "Ink");
            TextElement.SetFontSize(root, 14);
            return root;
        }

        static void Save(FrameworkElement root, string file, StringBuilder report)
        {
            for (int i = 0; i < 3; i++)
            {
                Ui.Settle();
                root.Measure(new Size(640, 720));
                root.Arrange(new Rect(0, 0, 640, 720));
                root.UpdateLayout();
            }
            var rtb = new RenderTargetBitmap(640, 720, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(file)) enc.Save(f);
            report.AppendLine("rendered " + Path.GetFileName(file));
        }
    }

    // ======================================================================
    // Smooth scrolling. The same helper is in every toolkit app with a scrolling page or list. A mouse
    // wheel notch glides the page to its new spot instead of jumping there, and quick notches build up
    // speed and coast to a stop; touchpad scrolling gets the same gentle smoothing with less lag. It
    // covers every scroll area in the app at once (pages, lists, drop-down menus). Without motion, it
    // scrolls the way Windows normally does.
    // ======================================================================

    static class SmoothScroll
    {
        const double Line = 16;        // what WPF scrolls for one "line" of the Windows wheel setting
        const double WheelMs = 90;     // how long a wheel glide takes to cover most of the way
        const double PadMs = 40;       // touchpads already move smoothly, so they only need a softer edge

        class Glide
        {
            public double Target, Set, Ms;
        }
        static readonly System.Collections.Generic.Dictionary<System.Windows.Controls.ScrollViewer, Glide> glides =
            new System.Collections.Generic.Dictionary<System.Windows.Controls.ScrollViewer, Glide>();
        static System.Func<bool> allowed;
        static System.TimeSpan last;
        static bool ticking;

        // Call once, after the Application exists. 'animate' says whether motion is on right now.
        public static void Install(System.Func<bool> animate)
        {
            if (allowed != null) return;
            allowed = animate;
            System.Windows.EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ScrollViewer),
                System.Windows.UIElement.MouseWheelEvent, new System.Windows.Input.MouseWheelEventHandler(OnWheel));
        }

        static bool On { get { try { return allowed != null && allowed(); } catch { return false; } } }

        static void OnWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (e.Handled || e.Delta == 0) return;
            var sv = sender as System.Windows.Controls.ScrollViewer;
            if (sv == null) return;
            // Item-by-item lists, sideways-only areas and anything with nothing to scroll keep the normal behaviour.
            if (sv.CanContentScroll || sv.ScrollableHeight <= 0 || !On) { Stop(sv); return; }

            Glide g;
            bool moving = glides.TryGetValue(sv, out g);
            double from = moving ? g.Target : sv.VerticalOffset;
            int lines = System.Windows.SystemParameters.WheelScrollLines;
            double step = lines < 0 ? sv.ViewportHeight : lines * Line;
            double to = System.Math.Max(0, System.Math.Min(sv.ScrollableHeight, from - e.Delta / 120.0 * step));
            if (System.Math.Abs(to - from) < 0.5 && !moving)
            {
                // Already at the end: let a scroll area around this one take the wheel instead.
                var outer = Outer(sv);
                if (outer != null) { e.Handled = true; Wheel(outer, e.Delta); }
                return;
            }
            e.Handled = true;
            if (!moving)
            {
                g = new Glide();
                g.Set = sv.VerticalOffset;
                glides[sv] = g;
            }
            g.Target = to;
            // A touchpad sends many small steps; a wheel sends whole notches of 120.
            g.Ms = e.Delta % 120 != 0 ? PadMs : WheelMs;
            if (!ticking)
            {
                ticking = true;
                last = System.TimeSpan.Zero;
                System.Windows.Media.CompositionTarget.Rendering += Tick;
            }
        }

        // Passes a wheel turn to the next scroll area out.
        static void Wheel(System.Windows.Controls.ScrollViewer sv, int delta)
        {
            var e = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, System.Environment.TickCount, delta);
            e.RoutedEvent = System.Windows.UIElement.MouseWheelEvent;
            OnWheel(sv, e);
            if (e.Handled) return;
            if (sv.ScrollableHeight > 0)
            {
                // Motion is off or it scrolls item by item: the usual three lines.
                for (int i = 0; i < 3; i++) { if (delta > 0) sv.LineUp(); else sv.LineDown(); }
            }
            else
            {
                var outer = Outer(sv);
                if (outer != null) Wheel(outer, delta);
            }
        }

        static System.Windows.Controls.ScrollViewer Outer(System.Windows.DependencyObject d)
        {
            d = Parent(d);
            while (d != null && !(d is System.Windows.Controls.ScrollViewer)) d = Parent(d);
            return d as System.Windows.Controls.ScrollViewer;
        }

        static System.Windows.DependencyObject Parent(System.Windows.DependencyObject d)
        {
            if (d is System.Windows.Media.Visual || d is System.Windows.Media.Media3D.Visual3D)
            {
                var p = System.Windows.Media.VisualTreeHelper.GetParent(d);
                if (p != null) return p;
            }
            return System.Windows.LogicalTreeHelper.GetParent(d);
        }

        public static void Stop(System.Windows.Controls.ScrollViewer sv) { glides.Remove(sv); }

        static void Tick(object sender, System.EventArgs args)
        {
            var re = args as System.Windows.Media.RenderingEventArgs;
            var now = re != null ? re.RenderingTime : System.TimeSpan.FromMilliseconds(System.Environment.TickCount);
            if (now == last) return; // the same frame reported twice
            double ms = last == System.TimeSpan.Zero ? 16 : System.Math.Min(50, (now - last).TotalMilliseconds);
            last = now;

            var done = new System.Collections.Generic.List<System.Windows.Controls.ScrollViewer>();
            foreach (var pair in glides)
            {
                var sv = pair.Key;
                var g = pair.Value;
                double max = sv.ScrollableHeight;
                // Stop if the window went away, motion was turned off, or something else moved the page
                // (the scroll bar, the keyboard, a jump back to the top).
                if (!sv.IsVisible || !On || System.Math.Abs(sv.VerticalOffset - System.Math.Min(g.Set, max)) > 1.5) { done.Add(sv); continue; }
                double target = System.Math.Max(0, System.Math.Min(max, g.Target));
                // Eases out: covers a share of the remaining distance each frame, so it starts quick and settles softly.
                double next = g.Set + (target - g.Set) * (1 - System.Math.Exp(-ms / g.Ms * 2.3));
                if (System.Math.Abs(target - next) < 0.5) { next = target; done.Add(sv); }
                g.Set = next;
                sv.ScrollToVerticalOffset(next);
            }
            foreach (var sv in done) glides.Remove(sv);
            if (glides.Count == 0)
            {
                System.Windows.Media.CompositionTarget.Rendering -= Tick;
                ticking = false;
            }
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
