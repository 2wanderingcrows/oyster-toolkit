// Oyster Toolkit  (tray app)
// ---------------------------------------------------------------------------
// One icon in the system tray for every tool in the toolkit:
//   - left-click: a small menu with quick switches (Leanback mode, controller mouse, Media Tab Jump, glow, AutoZoom, microphone, Focus Guard, Sound Mixer, Window Tabs, Game Mode)
//   - "Open settings": a window with a page per tool, plus appearance and updates
//
// The tools keep running as their own small background apps, so a problem in one can't take down the
// others. This app only reads their status files and edits their settings files:
//   Leanback Mode    %LOCALAPPDATA%\LeanbackMode\settings.ini (it reloads on save), status.ini (it writes)
//   Controller mouse %LOCALAPPDATA%\antimicrox\profiles\controller-mouse.amgp (AntiMicroX layout)
//   Media Tab Jump   %LOCALAPPDATA%\MediaTabJump\settings.ini and glow-off.txt
//   AutoZoom         %LOCALAPPDATA%\AutoZoom\settings.ini (it reloads on save)
//   Startup Minimizer %LOCALAPPDATA%\StartupMinimizer\settings.ini (read at sign-in; "--apply" updates Windows' startup list)
//   Focus Guard      %LOCALAPPDATA%\FocusGuard\settings.ini (it reloads on save), recent.txt (it writes)
//   Game Mode        %LOCALAPPDATA%\GameMode\settings.ini and modes.ini (it reloads on save), status.ini (it writes)
//   Sound Mixer      %LOCALAPPDATA%\SoundMixer\settings.ini (it reloads on save), status.ini (it writes); also the microphone switch (it was Mic Mute)
//   Window Tabs      %LOCALAPPDATA%\WindowTabs\settings.ini (it reloads on save), groups.ini (saved groups, both edit), status.ini (it writes)
// Privacy and security: Windows' "Let apps use" switches (HKCU ConsentStore, the same as Windows Settings) and
// Microsoft Defender's status (read through WMI; the toolkit never changes Defender). See the Privacy and Defender classes.
// Its own settings and log are in %LOCALAPPDATA%\OysterToolkit.
// Automatic updates (on unless you turn them off): every few hours it downloads the small manifest.ini
// from the toolkit's website to compare versions. When a tool you have is newer there, it downloads
// install.ps1 from the same site and runs it quietly while you're away from the PC (see Updater).
// That's the only time it goes online. The GitHub buttons just open your browser.
//
// Built by Build.ps1 with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
// The window layouts (Theme.xaml, MainWindow.xaml, Flyout.xaml) are embedded with /resource.
//
// Options:
//   --settings            start and open the settings window (used right after install)
//   --profile <name>      switch to a saved profile (starts the toolkit if it isn't running)
//   --exit                close the running copy (used by the installer and uninstaller)
//   --make-icon <file.ico>  write the app icon (Build.ps1 builds it into the .exe for the taskbar and Start menu)
//   --selftest <folder> [layout.amgp]   render every page to PNG with sample data and check bindings, then exit
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace OysterToolkit
{
    // ------------------------------------------------------------------ entry point

    static class Program
    {
        public const string Version = "2.37";
        public const string Site = "https://2wanderingcrows.github.io/oyster-toolkit/";
        public const string Repo = "https://github.com/2wanderingcrows/oyster-toolkit";
        public const string Kofi = "https://ko-fi.com/wanderingcrow";
        public const string ShowEventName = "Local\\OysterToolkit_Show";
        public const string ExitEventName = "Local\\OysterToolkit_Exit";
        public const string ProfileEventName = "Local\\OysterToolkit_Profile";
        public static string StartProfile; // "--profile Couch": switch to it once started
        public static string StartPage;    // "--settings --page sound": open settings on that page
        public static string PageRequest { get { return Path.Combine(P.Data, "open-page.txt"); } }
        public static string ProfileRequest { get { return Path.Combine(P.Data, "switch-to-profile.txt"); } }

        [STAThread]
        static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (first == "--selftest") return SelfTest.Run(args.Length > 1 ? args[1] : ".", args.Length > 2 ? args[2] : null);
            if (first == "--textshots") return SelfTest.TextShots(args.Length > 1 ? args[1] : ".", args.Length > 2 ? args[2] : "0");
            if (first == "--exit") return AskToExit();
            if (first == "--make-icon") return Shell.WriteAppIcon(args.Length > 1 ? args[1] : "toolkit.ico");

            if (first == "--profile" && args.Length > 1) StartProfile = args[1];
            for (int i = 0; i + 1 < args.Length; i++) if (args[i].ToLowerInvariant() == "--page") StartPage = args[i + 1].ToLowerInvariant();

            bool created;
            var mutex = new Mutex(true, "Local\\OysterToolkit", out created);
            if (!created && StartProfile != null)
            {
                // already running: hand it the profile's name
                try { Directory.CreateDirectory(P.Data); File.WriteAllText(ProfileRequest, StartProfile); } catch { }
                Signal(ProfileEventName);
                return 0;
            }
            if (!created)
            {
                if (StartPage != null) { try { Directory.CreateDirectory(P.Data); File.WriteAllText(PageRequest, StartPage); } catch { } }
                Signal(ShowEventName); // already running: open its settings window instead
                return 0;
            }
            try
            {
                Legacy.CopySettings(); // from Windows Unlocked Toolkit, the toolkit's old name
                IconCache.RefreshIfNew();
                // WPF draws through DirectX, which NVIDIA's overlay mistakes for a game starting ("Press Alt+' to open
                // NVIDIA Overlay"). With an NVIDIA driver installed, the panel, menus and tooltips draw on the CPU
                // instead; they're small. The settings window is big and scrolls, so it uses the graphics card while
                // it's open (GpuDrawing), or scrolling it can't keep up with the screen.
                try
                {
                    if (File.Exists(Path.Combine(Environment.SystemDirectory, "nvapi64.dll")))
                        GpuDrawing.CpuByDefault();
                }
                catch { }
                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    Log.Write("error: " + e.Exception);
                    e.Handled = true;
                };
                Ui.LoadTheme(app);
                SmoothScroll.Install(delegate { return Theme.Animate; });
                ClickSound.Install();
                var shell = new Shell(false);
                shell.Start(first == "--settings" || StartPage != null);
                Legacy.Start();
                app.Run();
            }
            catch (Exception ex)
            {
                Log.Write("fatal: " + ex);
                WF.MessageBox.Show("Oyster Toolkit couldn't start:\n\n" + ex.Message, "Oyster Toolkit");
                return 1;
            }
            finally { GC.KeepAlive(mutex); }
            return 0;
        }

        static void Signal(string name)
        {
            try
            {
                EventWaitHandle h;
                if (EventWaitHandle.TryOpenExisting(name, out h)) { h.Set(); h.Dispose(); }
            }
            catch { }
        }

        static int AskToExit()
        {
            Signal(ExitEventName);
            int self = Process.GetCurrentProcess().Id;
            var deadline = DateTime.Now.AddSeconds(8);
            while (DateTime.Now < deadline)
            {
                bool any = false;
                foreach (var p in Process.GetProcessesByName("OysterToolkit"))
                {
                    if (p.Id != self) any = true;
                    p.Dispose();
                }
                if (!any) return 0;
                Thread.Sleep(200);
            }
            return 1;
        }
    }

    // ------------------------------------------------------------------ files, processes, startup

    // The toolkit was called Windows Unlocked Toolkit until tray app 1.29. Its folder, website, startup
    // entry and Settings > Apps entry had that name. The installer copies the old folder's settings over
    // (and so does CopySettings, in case it didn't). Finish then points Settings > Apps at the new setup
    // app and removes the old folder, once nothing from the old version is running.
    static class Legacy
    {
        public const string Name = "WindowsUnlockedToolkit";
        public const string Site = "https://2wanderingcrows.github.io/windows-unlocked-toolkit/";
        const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
        public static string Data { get { return Path.Combine(P.Local, Name); } }
        static DispatcherTimer timer;

        // Settings, profiles, turned-off tools and the list of installed versions. Never overwrites.
        public static void CopySettings()
        {
            try
            {
                if (!Directory.Exists(Data)) return;
                Directory.CreateDirectory(P.Data);
                foreach (var f in Directory.GetFiles(Data))
                {
                    string to = Path.Combine(P.Data, Path.GetFileName(f));
                    if (!File.Exists(to)) try { File.Copy(f, to); } catch { }
                }
                foreach (var d in Directory.GetDirectories(Data))
                {
                    string n = Path.GetFileName(d);
                    if (n.Equals("App", StringComparison.OrdinalIgnoreCase) || n.Equals("updates", StringComparison.OrdinalIgnoreCase) || n.Equals("Setup", StringComparison.OrdinalIgnoreCase)) continue;
                    CopyTree(d, Path.Combine(P.Data, n));
                }
            }
            catch (Exception ex) { Log.Write("copying settings from the old folder: " + ex.Message); }
        }

        static void CopyTree(string from, string to)
        {
            if (Directory.Exists(to)) return;
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from)) try { File.Copy(f, Path.Combine(to, Path.GetFileName(f))); } catch { }
            foreach (var d in Directory.GetDirectories(from)) CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
        }

        static bool OldEntry()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(UninstallRoot + Name)) return k != null;
        }

        public static void Start()
        {
            if (Shell.Demo || (!Directory.Exists(Data) && !OldEntry())) return;
            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMinutes(3);
            timer.Tick += delegate
            {
                timer.Interval = TimeSpan.FromMinutes(30);
                bool done = false;
                Procs.Background(delegate { done = Finish(); }, delegate { if (done) timer.Stop(); });
            };
            timer.Start();
        }

        // True when nothing of the old name is left.
        static bool Finish()
        {
            try
            {
                var old = Process.GetProcessesByName(Name);
                foreach (var p in old) p.Dispose();
                if (old.Length > 0) return false; // the old tray app is still running
                Mutex m;
                if (Mutex.TryOpenExisting("Local\\OysterToolkitInstaller", out m)) { m.Dispose(); return false; } // an install is running
                CopySettings();
                if (OldEntry() && !MoveAppsEntry()) return false; // keep the old setup app while Settings > Apps still points at it
                if (Directory.Exists(Data)) Directory.Delete(Data, true);
                Log.Write("finished moving from Windows Unlocked Toolkit: removed the old folder");
                return true;
            }
            catch (Exception ex) { Log.Write("moving from the old name: " + ex.Message + " (tries again later)"); return false; }
        }

        // Settings > Apps: the entry opens the setup app, so fetch the renamed one from the website
        // (unless the setup app already made its own entry), then take the old entry away.
        static bool MoveAppsEntry()
        {
            string key = UninstallRoot + "OysterToolkit";
            bool haveNew;
            using (var k = Registry.CurrentUser.OpenSubKey(key)) haveNew = k != null;
            if (!haveNew)
            {
                string dir = Path.Combine(P.Data, "Setup"), exe = Path.Combine(dir, "OysterToolkitSetup.exe");
                if (!File.Exists(exe))
                {
                    Directory.CreateDirectory(dir);
                    string tmp = exe + ".download";
                    if (!Updater.DownloadFile("OysterToolkitSetup.exe", tmp)) return false;
                    File.Move(tmp, exe);
                }
                string version = "", date = DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                using (var old = Registry.CurrentUser.OpenSubKey(UninstallRoot + Name))
                    if (old != null) { version = (old.GetValue("DisplayVersion") ?? "").ToString(); date = (old.GetValue("InstallDate") ?? date).ToString(); }
                using (var k = Registry.CurrentUser.CreateSubKey(key))
                {
                    string q = "\"" + exe + "\"";
                    k.SetValue("DisplayName", "Oyster Toolkit");
                    k.SetValue("DisplayVersion", version);
                    k.SetValue("Publisher", "Oyster Toolkit (open source)");
                    k.SetValue("DisplayIcon", exe + ",0");
                    k.SetValue("InstallLocation", P.Data);
                    k.SetValue("UninstallString", q + " --uninstall");
                    k.SetValue("ModifyPath", q);
                    k.SetValue("URLInfoAbout", Program.Site);
                    k.SetValue("HelpLink", Program.Repo + "/issues");
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", 2048, RegistryValueKind.DWord);
                    k.SetValue("InstallDate", date);
                }
            }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallRoot + Name, false);
            Log.Write("Settings > Apps now lists Oyster Toolkit");
            return true;
        }
    }

    // Windows' taskbar keeps its own copy of each program's icon and went on drawing the old oyster after an
    // update, even though the new exe and its window had the new one. Once per version, before any window opens,
    // tell the shell that the exe and its Start menu shortcut changed, so it reads the icon again.
    static class IconCache
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern void SHChangeNotify(int eventId, int flags, string item1, IntPtr item2);
        const int UpdateItem = 0x2000, AssocChanged = 0x08000000, PathW = 0x0005, Flush = 0x1000;

        public static void RefreshIfNew()
        {
            try
            {
                string stamp = Path.Combine(P.Data, "icon-version.txt");
                if (File.Exists(stamp) && File.ReadAllText(stamp).Trim() == Program.Version) return;
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                string link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Oyster Toolkit.lnk");
                SHChangeNotify(UpdateItem, PathW | Flush, exe, IntPtr.Zero);
                if (File.Exists(link)) SHChangeNotify(UpdateItem, PathW | Flush, link, IntPtr.Zero);
                SHChangeNotify(AssocChanged, Flush, null, IntPtr.Zero);
                Directory.CreateDirectory(P.Data);
                File.WriteAllText(stamp, Program.Version);
                Log.Write("asked Windows to refresh its copy of the app icon (" + Program.Version + ")");
            }
            catch (Exception ex) { Log.Write("icon refresh: " + ex.Message); }
        }
    }

    static class P
    {
        public static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string Data { get { return Path.Combine(Local, "OysterToolkit"); } }
        public static string Settings { get { return Path.Combine(Data, "settings.ini"); } }
        public static string LogFile { get { return Path.Combine(Data, "log.txt"); } }
        public static string Parked { get { return Path.Combine(Data, "turned-off"); } } // startup entries of tools you turned off

        public static string LeanDir { get { return Path.Combine(Local, "LeanbackMode"); } }
        public static string LeanExe { get { return Path.Combine(LeanDir, "LeanbackMode.exe"); } }
        public static string LeanSettings { get { return Path.Combine(LeanDir, "settings.ini"); } }
        public static string LeanStatus { get { return Path.Combine(LeanDir, "status.ini"); } }
        public static string LeanAudio { get { return Path.Combine(LeanDir, "audio.ini"); } } // sound outputs, written by Leanback Mode

        public static string MtjDir { get { return Path.Combine(Local, "MediaTabJump"); } }
        public static string MtjExe { get { return Path.Combine(MtjDir, "MediaTabJump.exe"); } }
        public static string MtjSettings { get { return Path.Combine(MtjDir, "settings.ini"); } }
        public static string MtjGlowOff { get { return Path.Combine(MtjDir, "glow-off.txt"); } }

        public static string AzDir { get { return Path.Combine(Local, "AutoZoom"); } }
        public static string AzExe { get { return Path.Combine(AzDir, "AutoZoom.exe"); } }
        public static string AzSettings { get { return Path.Combine(AzDir, "settings.ini"); } }

        public static string SmDir { get { return Path.Combine(Local, "StartupMinimizer"); } }
        public static string SmExe { get { return Path.Combine(SmDir, "StartupMinimizer.exe"); } }
        public static string SmSettings { get { return Path.Combine(SmDir, "settings.ini"); } }

        public static string FgDir { get { return Path.Combine(Local, "FocusGuard"); } }
        public static string FgExe { get { return Path.Combine(FgDir, "FocusGuard.exe"); } }
        public static string FgSettings { get { return Path.Combine(FgDir, "settings.ini"); } }
        public static string FgRecent { get { return Path.Combine(FgDir, "recent.txt"); } }
        public static string FgSession { get { return Path.Combine(FgDir, "session.ini"); } }
        public static string FgBlocks { get { return Path.Combine(FgDir, "blocks.txt"); } }

        public static string SmxDir { get { return Path.Combine(Local, "SoundMixer"); } }
        public static string SmxExe { get { return Path.Combine(SmxDir, "SoundMixer.exe"); } }
        public static string SmxSettings { get { return Path.Combine(SmxDir, "settings.ini"); } }
        public static string SmxStatus { get { return Path.Combine(SmxDir, "status.ini"); } }
        public static string WtDir { get { return Path.Combine(Local, "WindowTabs"); } }
        public static string WtExe { get { return Path.Combine(WtDir, "WindowTabs.exe"); } }
        public static string WtSettings { get { return Path.Combine(WtDir, "settings.ini"); } }
        public static string WtGroups { get { return Path.Combine(WtDir, "groups.ini"); } }
        public static string WtStatus { get { return Path.Combine(WtDir, "status.ini"); } }

        public static string GmDir { get { return Path.Combine(Local, "GameMode"); } }
        public static string GmExe { get { return Path.Combine(GmDir, "GameMode.exe"); } }
        public static string GmSettings { get { return Path.Combine(GmDir, "settings.ini"); } }
        public static string GmModes { get { return Path.Combine(GmDir, "modes.ini"); } }
        public static string GmPresets { get { return Path.Combine(GmDir, "presets.ini"); } }
        public static string GmStatus { get { return Path.Combine(GmDir, "status.ini"); } }
    }

    // Windows 11 keeps a "show on the taskbar" choice for every tray icon (Settings > Personalization >
    // Taskbar > Other system tray icons), stored per app under Control Panel\NotifyIconSettings. A new
    // entry starts hidden under the ^ arrow, and Windows makes new ones now and then (after an update,
    // when an app moves folders, for a second icon). While "Keep icon next to the clock" is on, the app
    // turns its own entries back on: a few times right after it starts, then once a minute. Windows 10
    // has no such setting that apps can change, so there this does nothing.
    static class TrayPin
    {
        const string RootKey = @"Control Panel\NotifyIconSettings";
        public static readonly bool Supported = Build() >= 22000;
        static Func<bool> wanted;
        static Action<string> log;
        static Action changed;
        static System.Threading.Timer timer;
        static int ticks;
        static string tail;

        // want: whether the setting is on (read on a background thread). onChange: called on that thread
        // when an entry was switched on, to show the icon again so Windows puts it in its new place.
        public static void Start(Func<bool> want, Action<string> logger, Action onChange)
        {
            if (!Supported || timer != null) return;
            wanted = want; log = logger; changed = onChange;
            try
            {
                // Windows may write the path with a known-folder id in place of AppData, so match the end.
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                tail = "\\" + Path.GetFileName(Path.GetDirectoryName(exe)) + "\\" + Path.GetFileName(exe);
            }
            catch { return; }
            timer = new System.Threading.Timer(delegate { Tick(); }, null, 1500, 3000);
        }

        // The setting was just turned on: check now and for the next minute.
        public static void Soon()
        {
            if (timer == null) return;
            ticks = 0;
            try { timer.Change(200, 3000); } catch { }
        }

        static void Tick()
        {
            ticks++;
            if (ticks == 20) { try { timer.Change(60000, 60000); } catch { } } // every 3 s for a minute, then once a minute
            try { if (wanted == null || !wanted()) return; } catch { return; }
            int n = Now();
            if (n > 0)
            {
                if (log != null) log("Put the tray icon back next to the clock (" + n + " Windows entr" + (n == 1 ? "y" : "ies") + ").");
                if (changed != null) try { changed(); } catch { }
            }
        }

        // Switches on every entry for this app that Windows has off. Returns how many it changed.
        public static int Now()
        {
            if (!Supported || tail == null) return 0;
            int n = 0;
            try
            {
                using (var root = Registry.CurrentUser.OpenSubKey(RootKey, true))
                {
                    if (root == null) return 0;
                    foreach (var name in root.GetSubKeyNames())
                        using (var k = root.OpenSubKey(name, true))
                        {
                            var path = k == null ? null : k.GetValue("ExecutablePath") as string;
                            if (path == null || !path.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) continue;
                            object v = k.GetValue("IsPromoted");
                            int cur = 0;
                            try { if (v != null) cur = Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch { }
                            if (cur == 1) continue;
                            k.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                            n++;
                        }
                }
            }
            catch (Exception ex) { if (log != null) log("Couldn't keep the tray icon next to the clock: " + ex.Message); }
            return n;
        }

        static int Build()
        {
            int build = 0;
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (k != null) int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber"), CultureInfo.InvariantCulture), out build);
            }
            catch { }
            return build;
        }
    }

    static class Log
    {
        static readonly object gate = new object();
        public static void Write(string text)
        {
            lock (gate)
            {
                try
                {
                    Directory.CreateDirectory(P.Data);
                    var fi = new FileInfo(P.LogFile);
                    if (fi.Exists && fi.Length > 256 * 1024) { File.Delete(P.LogFile + ".old"); File.Move(P.LogFile, P.LogFile + ".old"); }
                    File.AppendAllText(P.LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text + Environment.NewLine);
                }
                catch { }
            }
        }
    }

    // Simple key=value files. Update() changes only the keys given and keeps comments and everything else.
    static class Ini
    {
        public static Dictionary<string, string> Read(string path)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path)) return d;
                foreach (var raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return d;
        }

        public static Dictionary<string, string> Pairs(params string[] kv)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
            return d;
        }

        public static bool Update(string path, Dictionary<string, string> values)
        {
            if (Shell.Demo) return true;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    var lines = File.Exists(path) ? new List<string>(File.ReadAllLines(path)) : new List<string>();
                    var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < lines.Count; i++)
                    {
                        string t = lines[i].Trim();
                        if (t.StartsWith("#") || t.StartsWith(";")) continue;
                        int eq = t.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = t.Substring(0, eq).Trim(), v;
                        if (values.TryGetValue(k, out v)) { lines[i] = k + "=" + v; done.Add(k); }
                    }
                    foreach (var kv in values) if (!done.Contains(kv.Key)) lines.Add(kv.Key + "=" + kv.Value);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, string.Join(Environment.NewLine, lines) + Environment.NewLine);
                    return true;
                }
                catch (IOException) { Thread.Sleep(80); }
                catch (UnauthorizedAccessException) { Thread.Sleep(80); }
            }
            Log.Write("couldn't save " + path);
            return false;
        }

        public static string Get(Dictionary<string, string> d, string key, string fallback)
        {
            string v;
            return d.TryGetValue(key, out v) && v.Length > 0 ? v : fallback;
        }

        public static double Num(Dictionary<string, string> d, string key, double fallback)
        {
            double v;
            return double.TryParse(Get(d, key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        public static bool Bool(Dictionary<string, string> d, string key, bool fallback)
        {
            string v = Get(d, key, "").ToLowerInvariant();
            if (v == "") return fallback;
            return !(v == "0" || v == "false" || v == "off" || v == "no");
        }
    }

    static class Procs
    {
        // The names of everything running, read once. Asking Windows about each tool on its own reads the whole list
        // every time, which adds up when the once-a-second check asks about eight of them (see Shell.Refresh).
        public static HashSet<string> RunningNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
            {
                try { names.Add(p.ProcessName); } catch { }
                finally { p.Dispose(); }
            }
            return names;
        }

        public static bool Running(string name)
        {
            var list = Process.GetProcessesByName(name);
            foreach (var p in list) p.Dispose();
            return list.Length > 0;
        }

        public static void Kill(string name)
        {
            if (Shell.Demo) return;
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { }
                finally { p.Dispose(); }
            }
        }

        public static string Start(string exe, string args)
        {
            if (Shell.Demo) return null;
            try
            {
                var psi = new ProcessStartInfo(exe, args ?? "");
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.UseShellExecute = false;
                Process.Start(psi).Dispose();
                return null;
            }
            catch (Exception ex) { Log.Write("couldn't start " + exe + ": " + ex.Message); return ex.Message; }
        }

        // Every tool is started and stopped through these two, one at a time per tool. Turned off and straight back on,
        // the start waits until the old copy is gone. Otherwise the new copy sees the old one and quits, or is ended with it.
        static readonly Dictionary<string, object> gates = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        static object Gate(string name)
        {
            lock (gates)
            {
                object g;
                if (!gates.TryGetValue(name, out g)) gates[name] = g = new object();
                return g;
            }
        }

        public static void StartTool(string name, string exe, string args) { lock (Gate(name)) Start(exe, args); }

        // True while the tool is being started or stopped (its gate is held), so a watcher leaves it alone.
        public static bool Busy(string name)
        {
            var g = Gate(name);
            if (!System.Threading.Monitor.TryEnter(g)) return true;
            System.Threading.Monitor.Exit(g);
            return false;
        }

        // Asks the tool to close (exe --exit; null = just end it), gives it graceMs to finish and goes on as soon as it is gone.
        // Still there after that: it is ended, and then "rescue" runs; with force off it is left alone.
        public static void StopTool(string name, string exe, int askMs, int graceMs, bool force, Action rescue)
        {
            if (Shell.Demo) return;
            lock (Gate(name))
            {
                if (exe != null)
                {
                    RunAndWait(exe, "--exit", askMs);
                    var clock = Stopwatch.StartNew();
                    while (Running(name) && clock.ElapsedMilliseconds < graceMs) Thread.Sleep(50);
                }
                if (!force || !Running(name)) return;
                Kill(name);
                if (rescue != null) rescue();
            }
        }

        // Runs exe with args and waits (on a background thread; callers pass a "done" to come back to the UI).
        public static void RunAndWait(string exe, string args, int timeoutMs)
        {
            if (Shell.Demo) return;
            try
            {
                var psi = new ProcessStartInfo(exe, args ?? "");
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.UseShellExecute = false;
                using (var p = Process.Start(psi)) p.WaitForExit(timeoutMs);
            }
            catch (Exception ex) { Log.Write("couldn't run " + exe + " " + args + ": " + ex.Message); }
        }

        public static void Open(string target)
        {
            if (Shell.Demo) return;
            try
            {
                // A link handled by an app that's already running (windowsdefender:, ms-settings:) starts no new
                // process, so Process.Start returns null even though the page opened.
                var psi = new ProcessStartInfo(target); psi.UseShellExecute = true;
                var p = Process.Start(psi);
                if (p != null) p.Dispose();
            }
            catch (Exception ex) { Log.Write("couldn't open " + target + ": " + ex.Message); }
        }

        public static void Background(Action work, Action done)
        {
            var d = Dispatcher.CurrentDispatcher;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { work(); } catch (Exception ex) { Log.Write("error: " + ex.Message); }
                if (done != null) d.BeginInvoke(done);
            });
        }
    }

    // Turning a tool off parks its startup entry in %LOCALAPPDATA%\OysterToolkit\turned-off,
    // so it stays off after a restart; turning it on puts the entry back. Uninstall.ps1 puts all of them back.
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static string Folder { get { return Environment.GetFolderPath(Environment.SpecialFolder.Startup); } }

        public static bool ShortcutParked(string name) { return File.Exists(Path.Combine(P.Parked, name)); }

        public static void SetShortcut(string name, bool on)
        {
            if (Shell.Demo) return;
            if (on) Welcome.End();
            string live = Path.Combine(Folder, name), parked = Path.Combine(P.Parked, name);
            try
            {
                if (on && File.Exists(parked))
                {
                    if (File.Exists(live)) File.Delete(parked); else File.Move(parked, live);
                }
                else if (!on && File.Exists(live))
                {
                    Directory.CreateDirectory(P.Parked);
                    if (File.Exists(parked)) File.Delete(parked);
                    File.Move(live, parked);
                }
            }
            catch (Exception ex) { Log.Write("couldn't change startup entry " + name + ": " + ex.Message); }
        }

        public static bool RunParked(string name) { return File.Exists(Path.Combine(P.Parked, name + ".run.txt")); }

        public static void SetRun(string name, bool on, bool endWelcome = true)
        {
            if (Shell.Demo) return;
            if (on && endWelcome) Welcome.End();
            string parked = Path.Combine(P.Parked, name + ".run.txt");
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on && File.Exists(parked))
                    {
                        k.SetValue(name, File.ReadAllText(parked).Trim());
                        File.Delete(parked);
                    }
                    else if (!on)
                    {
                        var cmd = k.GetValue(name) as string;
                        if (cmd == null) return;
                        Directory.CreateDirectory(P.Parked);
                        File.WriteAllText(parked, cmd);
                        k.DeleteValue(name, false);
                    }
                }
            }
            catch (Exception ex) { Log.Write("couldn't change startup entry " + name + ": " + ex.Message); }
        }

        public static string GetRunValue(string name)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k == null ? null : k.GetValue(name) as string; }
            catch { return null; }
        }

        public static void SetRunValue(string name, string cmd)
        {
            if (Shell.Demo) return;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (cmd == null) k.DeleteValue(name, false); else k.SetValue(name, cmd);
                }
            }
            catch (Exception ex) { Log.Write("couldn't change startup entry " + name + ": " + ex.Message); }
        }
    }

    // A first install puts every tool on the PC switched off (the installer parks their startup entries)
    // and lists them in start-off.txt. While that file is there, All tools welcomes you and invites you
    // to turn on what you want; turning any tool on clears it.
    static class Welcome
    {
        static string FilePath { get { return Path.Combine(P.Data, "start-off.txt"); } }

        public static bool Active { get { return !Shell.Demo && File.Exists(FilePath); } }

        // Whether the first install switched this tool off (Leanback then brings its controller mouse along).
        public static bool Has(string id)
        {
            if (!Active) return false;
            try { foreach (var l in File.ReadAllLines(FilePath)) if (l.Trim() == id) return true; } catch { }
            return false;
        }

        public static void End()
        {
            if (Shell.Demo) return;
            try { if (File.Exists(FilePath)) { File.Delete(FilePath); Log.Write("first tool turned on; welcome done"); } }
            catch (Exception ex) { Log.Write("couldn't clear start-off.txt: " + ex.Message); }
        }
    }

    // ------------------------------------------------------------------ screens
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

    // ------------------------------------------------------------------ the tools

    static class Leanback
    {
        public const string Shortcut = "Leanback Mode.lnk";
        const string ToggleEventName = "Local\\LeanbackMode_Toggle";

        public static bool Installed { get { return File.Exists(P.LeanExe); } }
        public static bool Enabled { get { return !Startup.ShortcutParked(Shortcut); } }

        public static void Start() { Procs.StartTool("LeanbackMode", P.LeanExe, ""); }

        // "--exit" switches back to desktop mode first, then closes.
        public static void Exit() { Procs.StopTool("LeanbackMode", P.LeanExe, 21000, 1000, false, null); }

        public static bool Toggle()
        {
            if (Shell.Demo) return true;
            try
            {
                EventWaitHandle h;
                if (!EventWaitHandle.TryOpenExisting(ToggleEventName, out h)) return false;
                h.Set();
                h.Dispose();
                return true;
            }
            catch { return false; }
        }

        public static void ShowOwnIcon(bool show)
        {
            if (!File.Exists(P.LeanSettings)) return;
            Ini.Update(P.LeanSettings, Ini.Pairs("ShowTrayIcon", show ? "true" : "false"));
        }
    }

    // Asks SDL (the library AntiMicroX itself uses) which extra buttons the connected controllers have.
    static class PadButtons
    {
        public static readonly HashSet<string> Extras = new HashSet<string>();
        static bool started;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
        [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] static extern int SDL_Init(uint flags);
        [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] static extern void SDL_Quit();
        [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] static extern int SDL_NumJoysticks();
        [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] static extern int SDL_IsGameController(int index);
        [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SDL_GameControllerOpen(int index);
        [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] static extern void SDL_GameControllerClose(IntPtr pad);
        [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] static extern int SDL_GameControllerHasButton(IntPtr pad, int button);

        // SDL_GameControllerButton values: 15 misc1, 16-19 paddle1-4, 20 touchpad.
        static readonly string[] Names = { "Misc", "P1", "P2", "P3", "P4", "Pad" };

        public static void Detect(Action done)
        {
            if (started || Shell.Demo) return;
            started = true;
            var t = new Thread(delegate()
            {
                try
                {
                    string dll = Path.Combine(Path.GetDirectoryName(Amx.Exe) ?? "", "SDL2.dll");
                    if (!File.Exists(dll) || LoadLibrary(dll) == IntPtr.Zero) return;
                    if (SDL_Init(0x2000 | 0x200) != 0) return; // game controller + joystick
                    var found = new HashSet<string>();
                    try
                    {
                        for (int i = 0; i < SDL_NumJoysticks(); i++)
                        {
                            if (SDL_IsGameController(i) == 0) continue;
                            IntPtr pad = SDL_GameControllerOpen(i);
                            if (pad == IntPtr.Zero) continue;
                            for (int b = 0; b < Names.Length; b++) if (SDL_GameControllerHasButton(pad, 15 + b) != 0) found.Add(Names[b]);
                            SDL_GameControllerClose(pad);
                        }
                    }
                    finally { SDL_Quit(); }
                    lock (Extras) { Extras.Clear(); Extras.UnionWith(found); }
                    if (found.Count > 0) Log.Write("controller has extra buttons: " + string.Join(", ", found));
                    if (done != null) done();
                }
                catch (Exception ex) { Log.Write("couldn't ask SDL about the controller's buttons: " + ex.Message); }
            });
            t.IsBackground = true;
            t.Start();
        }
    }

    static class Amx
    {
        public const string Shortcut = "AntiMicroX (controller mouse).lnk";

        public static string Exe
        {
            get
            {
                return Ini.Get(Ini.Read(P.LeanSettings), "AntiMicroXPath",
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"AntiMicroX\bin\antimicrox.exe"));
            }
        }

        public static string Profile
        {
            get { return Ini.Get(Ini.Read(P.LeanSettings), "AntiMicroXProfile", Path.Combine(P.Local, @"antimicrox\profiles\controller-mouse.amgp")); }
        }

        public static bool Installed { get { return File.Exists(Exe); } }
        public static bool Enabled { get { return !Startup.ShortcutParked(Shortcut); } }
        public static void Start() { Procs.StartTool("antimicrox", Exe, "--tray --profile \"" + Profile + "\""); }
        public static void Stop() { Procs.StopTool("antimicrox", null, 0, 0, true, null); }
    }

    static class Mtj
    {
        public const string RunName = "MediaTabJump";
        public static bool Installed { get { return File.Exists(P.MtjExe); } }
        public static bool Enabled { get { return !Startup.RunParked(RunName); } }
        public static void Start() { Procs.StartTool("MediaTabJump", P.MtjExe, ""); }
        public static void Stop() { Procs.StopTool("MediaTabJump", null, 0, 0, true, null); }
    }

    static class Az
    {
        public const string RunName = "AutoZoom";
        public static bool Installed { get { return File.Exists(P.AzExe); } }
        public static bool Enabled { get { return !Startup.RunParked(RunName); } }
        public static void Start() { Procs.StartTool("AutoZoom", P.AzExe, ""); }
        public static void Stop() { Procs.StopTool("AutoZoom", null, 0, 0, true, null); }
    }

    static class Sm
    {
        public const string RunName = "StartupMinimizer";
        static readonly object gate = new object(); // one at a time, in the order you clicked
        public static bool Installed { get { return File.Exists(P.SmExe); } }
        public static bool Enabled { get { return !Startup.RunParked(RunName); } }
        // Makes Windows' startup list match the apps set to open later (or switches them all back on).
        public static void Apply() { lock (gate) Procs.RunAndWait(P.SmExe, "--apply", 15000); }
        public static void Restore() { lock (gate) Procs.RunAndWait(P.SmExe, "--restore", 15000); }
    }

    static class Fg
    {
        public const string RunName = "FocusGuard";
        public static bool Installed { get { return File.Exists(P.FgExe); } }
        public static bool Enabled { get { return !Startup.RunParked(RunName); } }
        public static void Start() { Procs.StartTool("FocusGuard", P.FgExe, ""); }
        // A locked focus session keeps Focus Guard running until it ends, whatever asks it to stop.
        public static void Stop()
        {
            if (Locked) { Log.Write("Focus Guard stays on: a locked focus session is running"); return; }
            // Ended rather than closed: it puts Windows' proxy settings back itself (--netoff), as it would on closing.
            Procs.StopTool("FocusGuard", P.FgExe, 3000, 3000, true, delegate { Procs.RunAndWait(P.FgExe, "--netoff", 3000); });
        }
        public static bool Locked
        {
            get
            {
                if (Shell.Demo) return false;
                var s = FgSession.Read(P.FgSession);
                return s != null && s.LockedNow(DateTime.UtcNow);
            }
        }
    }

    static class Smx
    {
        public const string RunName = "SoundMixer";
        public static bool Installed { get { return File.Exists(P.SmxExe); } }
        public static bool Enabled { get { return !Startup.RunParked(RunName); } }
        public static void Start() { Procs.StartTool("SoundMixer", P.SmxExe, ""); }
        public static void Stop() { Procs.StopTool("SoundMixer", P.SmxExe, 3000, 3000, true, null); }

        // Sound Mixer is always on (2026-12-17). A PC where it was switched off (or a first install that parked it) gets
        // its startup entry back and the mixer started, once, when the toolkit starts. Doesn't end the first-run welcome.
        public static void KeepOn()
        {
            if (Shell.Demo || !Installed || !Startup.RunParked(RunName)) return;
            Startup.SetRun(RunName, true, false);
            Log.Write("Sound Mixer was off; turned it back on (it is always on now)");
            if (!Procs.Running("SoundMixer")) Start();
        }
        // Opens the mixer panel of the running copy (or starts it, which opens it).
        public static void Open() { Procs.Start(P.SmxExe, "--open"); }
        public static void UseOutput(string id) { Procs.RunAndWait(P.SmxExe, "--set-output \"" + id + "\"", 5000); }

        // The microphone switch (it was Mic Mute): "MicMute", "MicUnmute" or "MicToggle".
        public static bool Signal(string what)
        {
            if (Shell.Demo) return true;
            try
            {
                EventWaitHandle h;
                if (!EventWaitHandle.TryOpenExisting("Local\\SoundMixer_" + what, out h)) return false;
                h.Set();
                h.Dispose();
                return true;
            }
            catch { return false; }
        }
    }

    static class Wt
    {
        public const string RunName = "WindowTabs";
        public static bool Installed { get { return File.Exists(P.WtExe); } }
        public static bool Enabled { get { return !Startup.RunParked(RunName); } }
        public static void Start() { Procs.StartTool("WindowTabs", P.WtExe, ""); }
        // --exit shows every hidden tab before it closes; --rescue shows any that a forced stop left hidden.
        public static void Stop()
        {
            Procs.StopTool("WindowTabs", P.WtExe, 8000, 2000, true, delegate { Procs.RunAndWait(P.WtExe, "--rescue", 5000); });
        }
        public static void Send(string args) { if (Procs.Running("WindowTabs")) Procs.RunAndWait(P.WtExe, args, 20000); }
    }

    static class Gm
    {
        public const string RunName = "GameMode";
        public static bool Installed { get { return File.Exists(P.GmExe); } }
        public static bool Enabled { get { return !Startup.RunParked(RunName); } }
        public static void Start() { Procs.StartTool("GameMode", P.GmExe, ""); }
        // --exit turns any mode off first, so everything it paused wakes up.
        public static void Stop() { Procs.StopTool("GameMode", P.GmExe, 5000, 5000, true, null); }
    }

    // What the tools are doing right now. Built by Shell.Refresh about once a second.
    class Snap
    {
        public bool LeanInstalled, LeanRunning, LeanEnabled;
        public bool AmxInstalled, AmxRunning, AmxEnabled;
        public bool MtjInstalled, MtjRunning, MtjEnabled, GlowOn;
        public bool AzInstalled, AzRunning, AzEnabled;
        public bool SmInstalled, SmEnabled;
        public bool MicMuted; // the microphone switch in Sound Mixer
        public bool FgInstalled, FgRunning, FgEnabled;
        public bool SmxInstalled, SmxRunning, SmxEnabled;
        public Dictionary<string, string> SmxStatus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool WtInstalled, WtRunning, WtEnabled;
        public bool GmInstalled, GmRunning, GmEnabled;
        public Dictionary<string, string> GmStatus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Status = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public bool Tv { get { return LeanRunning && Ini.Get(Status, "Mode", "") == "TV"; } }
        public string Mouse { get { return Ini.Get(Status, "Mouse", ""); } }

        public string Key()
        {
            var sb = new StringBuilder();
            sb.Append(LeanInstalled).Append(LeanRunning).Append(LeanEnabled).Append(AmxInstalled).Append(AmxRunning).Append(AmxEnabled)
              .Append(MtjInstalled).Append(MtjRunning).Append(MtjEnabled).Append(GlowOn)
              .Append(AzInstalled).Append(AzRunning).Append(AzEnabled)
              .Append(SmInstalled).Append(SmEnabled).Append(MicMuted)
              .Append(FgInstalled).Append(FgRunning).Append(FgEnabled).Append(SmxInstalled).Append(SmxRunning).Append(SmxEnabled)
              .Append(WtInstalled).Append(WtRunning).Append(WtEnabled).Append(GmInstalled).Append(GmRunning).Append(GmEnabled);
            foreach (var kv in GmStatus) sb.Append("|gm.").Append(kv.Key).Append('=').Append(kv.Value);
            foreach (var kv in SmxStatus) sb.Append('|').Append(kv.Key).Append('=').Append(kv.Value);
            foreach (var kv in Status) sb.Append('|').Append(kv.Key).Append('=').Append(kv.Value);
            return sb.ToString();
        }
    }

    // ------------------------------------------------------------------ controller mouse layout (AntiMicroX)

    class MouseAction
    {
        public string Id, Label, Mode, Code; // Code: one code, or several keys pressed together ("0x1000023,0x1000001")
        public MouseAction(string id, string label, string mode, string code) { Id = id; Label = label; Mode = mode; Code = code; }
    }

    // Keys as AntiMicroX (Qt key codes), Leanback Mode (Windows Forms key names) and people (labels) name them.
    static class QtKeys
    {
        public class Entry { public WF.Keys Key; public long Qt; public string Label, Name; }
        static readonly List<Entry> all = new List<Entry>();

        static void Add(WF.Keys k, long qt, string label, string name) { all.Add(new Entry { Key = k, Qt = qt, Label = label, Name = name ?? k.ToString() }); }

        static QtKeys()
        {
            // Modifiers first: combos are written and shown in this order.
            Add(WF.Keys.ControlKey, 0x1000021, "Ctrl", "Ctrl");
            Add(WF.Keys.Menu, 0x1000023, "Alt", "Alt");
            Add(WF.Keys.ShiftKey, 0x1000020, "Shift", "Shift");
            Add(WF.Keys.LWin, 0x1000022, "Win", "Win");
            for (int i = 0; i < 26; i++) Add(WF.Keys.A + i, 0x41 + i, ((char)('A' + i)).ToString(), null);
            for (int i = 0; i < 10; i++) Add(WF.Keys.D0 + i, 0x30 + i, i.ToString(CultureInfo.InvariantCulture), null);
            for (int i = 0; i < 10; i++) Add(WF.Keys.NumPad0 + i, 0x30 + i, i.ToString(CultureInfo.InvariantCulture), "D" + i);
            for (int i = 0; i < 24; i++) Add(WF.Keys.F1 + i, 0x1000030 + i, "F" + (i + 1), null);
            Add(WF.Keys.Space, 0x20, "Space", null);
            Add(WF.Keys.Return, 0x1000004, "Enter", "Enter");
            Add(WF.Keys.Escape, 0x1000000, "Esc", null);
            Add(WF.Keys.Tab, 0x1000001, "Tab", null);
            Add(WF.Keys.Back, 0x1000003, "Backspace", null);
            Add(WF.Keys.Insert, 0x1000006, "Insert", null);
            Add(WF.Keys.Delete, 0x1000007, "Delete", null);
            Add(WF.Keys.Pause, 0x1000008, "Pause", null);
            Add(WF.Keys.PrintScreen, 0x1000009, "Print Screen", null);
            Add(WF.Keys.Home, 0x1000010, "Home", null);
            Add(WF.Keys.End, 0x1000011, "End", null);
            Add(WF.Keys.Left, 0x1000012, "Left", null);
            Add(WF.Keys.Up, 0x1000013, "Up", null);
            Add(WF.Keys.Right, 0x1000014, "Right", null);
            Add(WF.Keys.Down, 0x1000015, "Down", null);
            Add(WF.Keys.PageUp, 0x1000016, "Page Up", "PageUp");
            Add(WF.Keys.PageDown, 0x1000017, "Page Down", "PageDown");
            Add(WF.Keys.CapsLock, 0x1000024, "Caps Lock", null);
            Add(WF.Keys.Apps, 0x1000055, "Menu", null);
            Add(WF.Keys.VolumeDown, 0x1000070, "Volume down", null);
            Add(WF.Keys.VolumeMute, 0x1000071, "Mute", null);
            Add(WF.Keys.VolumeUp, 0x1000072, "Volume up", null);
            Add(WF.Keys.MediaPlayPause, 0x1000080, "Play / pause", null);
            Add(WF.Keys.MediaStop, 0x1000081, "Stop", null);
            Add(WF.Keys.MediaPreviousTrack, 0x1000082, "Previous track", null);
            Add(WF.Keys.MediaNextTrack, 0x1000083, "Next track", null);
            Add(WF.Keys.BrowserBack, 0x1000061, "Browser back", null);
            Add(WF.Keys.BrowserForward, 0x1000062, "Browser forward", null);
            Add(WF.Keys.BrowserRefresh, 0x1000064, "Refresh", null);
            Add(WF.Keys.Oemcomma, 0x2c, ",", null);
            Add(WF.Keys.OemMinus, 0x2d, "-", null);
            Add(WF.Keys.OemPeriod, 0x2e, ".", null);
            Add(WF.Keys.OemQuestion, 0x2f, "/", null);
            Add(WF.Keys.OemSemicolon, 0x3b, ";", null);
            Add(WF.Keys.Oemplus, 0x3d, "=", null);
            Add(WF.Keys.OemOpenBrackets, 0x5b, "[", null);
            Add(WF.Keys.OemPipe, 0x5c, "\\", null);
            Add(WF.Keys.OemCloseBrackets, 0x5d, "]", null);
            Add(WF.Keys.Oemtilde, 0x60, "`", null);
            Add(WF.Keys.OemQuotes, 0x27, "'", null);
        }

        public static Entry ByKey(WF.Keys k)
        {
            if (k == WF.Keys.LControlKey || k == WF.Keys.RControlKey) k = WF.Keys.ControlKey;
            if (k == WF.Keys.LMenu || k == WF.Keys.RMenu) k = WF.Keys.Menu;
            if (k == WF.Keys.LShiftKey || k == WF.Keys.RShiftKey) k = WF.Keys.ShiftKey;
            if (k == WF.Keys.RWin) k = WF.Keys.LWin;
            foreach (var e in all) if (e.Key == k) return e;
            return null;
        }

        public static Entry ByQt(long qt) { foreach (var e in all) if (e.Qt == qt) return e; return null; }

        public static Entry ByName(string name)
        {
            string n = (name ?? "").Trim();
            string l = n.ToLowerInvariant();
            if (l == "control" || l == "lcontrolkey" || l == "rcontrolkey" || l == "controlkey") n = "Ctrl";
            else if (l == "menu" || l == "lmenu" || l == "rmenu") n = "Alt";
            else if (l == "shiftkey" || l == "lshiftkey" || l == "rshiftkey") n = "Shift";
            else if (l == "lwin" || l == "rwin" || l == "windows") n = "Win";
            else if (l == "return") n = "Enter";
            else if (l == "prior") n = "PageUp";
            else if (l == "next") n = "PageDown";
            foreach (var e in all) if (string.Equals(e.Name, n, StringComparison.OrdinalIgnoreCase)) return e;
            WF.Keys k;
            if (Enum.TryParse(n, true, out k)) return ByKey(k);
            return null;
        }

        static int Rank(long qt) { return qt == 0x1000021 ? 0 : qt == 0x1000023 ? 1 : qt == 0x1000020 ? 2 : qt == 0x1000022 ? 3 : 4; }

        // Modifiers first, in the usual Ctrl, Alt, Shift, Win order; then the rest as given.
        public static List<long> Sort(IEnumerable<long> codes)
        {
            var list = new List<long>();
            foreach (var c in codes) if (!list.Contains(c)) list.Add(c);
            var sorted = new List<long>();
            for (int r = 0; r <= 4; r++) foreach (var c in list) if (Rank(c) == r) sorted.Add(c);
            return sorted;
        }

        public static string Hex(long qt) { return "0x" + qt.ToString("x", CultureInfo.InvariantCulture); }
    }

    // Reads and edits the AntiMicroX layout (.amgp, XML). Codes are Qt key codes, mouse buttons 1-5.
    // Set 1 is the normal layout. With a layer button (LT by default), set 2 is what the buttons do while it's held;
    // Leanback Mode then uses the right stick for volume and window switching, and presses the button's own
    // action (LayerTap in its settings) on a quick tap.
    class MouseLayout
    {
        public static readonly MouseAction[] Actions =
        {
            new MouseAction("left", "Left click", "mousebutton", "1"),
            new MouseAction("right", "Right click", "mousebutton", "3"),
            new MouseAction("middle", "Middle click", "mousebutton", "2"),
            new MouseAction("enter", "Enter", "keyboard", "0x1000004"),
            new MouseAction("esc", "Escape", "keyboard", "0x1000000"),
            new MouseAction("space", "Space", "keyboard", "0x20"),
            new MouseAction("backspace", "Backspace", "keyboard", "0x1000003"),
            new MouseAction("tab", "Tab", "keyboard", "0x1000001"),
            new MouseAction("win", "Windows key", "keyboard", "0x1000022"),
            new MouseAction("back", "Browser back", "keyboard", "0x1000061"),
            new MouseAction("forward", "Browser forward", "keyboard", "0x1000062"),
            new MouseAction("refresh", "Refresh", "keyboard", "0x1000064"),
            new MouseAction("f11", "Full screen (F11)", "keyboard", "0x100003a"),
            new MouseAction("alttab", "Last window (Alt+Tab)", "keyboard", "0x1000023,0x1000001"),
            new MouseAction("taskview", "All windows (Win+Tab)", "keyboard", "0x1000022,0x1000001"),
            new MouseAction("desktop", "Show desktop (Win+D)", "keyboard", "0x1000022,0x44"),
            new MouseAction("closetab", "Close tab (Ctrl+W)", "keyboard", "0x1000021,0x57"),
            new MouseAction("reopentab", "Reopen tab (Ctrl+Shift+T)", "keyboard", "0x1000021,0x1000020,0x54"),
            new MouseAction("closewin", "Close window (Alt+F4)", "keyboard", "0x1000023,0x1000033"),
            new MouseAction("play", "Play / pause", "keyboard", "0x1000080"),
            new MouseAction("prev", "Previous track", "keyboard", "0x1000082"),
            new MouseAction("next", "Next track", "keyboard", "0x1000083"),
            new MouseAction("volup", "Volume up", "keyboard", "0x1000072"),
            new MouseAction("voldown", "Volume down", "keyboard", "0x1000070"),
            new MouseAction("mute", "Mute", "keyboard", "0x1000071"),
            new MouseAction("none", "Nothing", "", "")
        };

        // Shown name, AntiMicroX element. LT/RT are triggers 5/6; buttons use SDL game controller numbering (1-based):
        // 1 A, 2 B, 3 X, 4 Y, 5 Back/Select, 6 Home, 7 Start, 8 LS, 9 RS, 10 LB, 11 RB, 16 Misc, 17-20 paddles, 21 touchpad.
        // The D-pad is dpad 1 (up 1, right 2, down 4, left 8). Y is the fast pointer, set on its own card.
        public static readonly string[][] Buttons =
        {
            new[] { "A", "button:1" }, new[] { "B", "button:2" }, new[] { "X", "button:3" },
            new[] { "LB", "button:10" }, new[] { "RB", "button:11" }, new[] { "LT", "trigger:5" }, new[] { "RT", "trigger:6" },
            new[] { "Select", "button:5" }, new[] { "Start", "button:7" }, new[] { "Home", "button:6" },
            new[] { "LS", "button:8" }, new[] { "RS", "button:9" },
            new[] { "\u2191", "dpad:1:1" }, new[] { "\u2193", "dpad:1:4" }, new[] { "\u2190", "dpad:1:8" }, new[] { "\u2192", "dpad:1:2" },
            new[] { "Misc", "button:16" }, new[] { "P1", "button:17" }, new[] { "P2", "button:18" },
            new[] { "P3", "button:19" }, new[] { "P4", "button:20" }, new[] { "Pad", "button:21" }
        };

        // Extra buttons only some controllers have; shown when the connected controller reports them.
        public static readonly string[] ExtraButtons = { "Misc", "P1", "P2", "P3", "P4", "Pad" };

        // Buttons that can be held for the second layer.
        public static readonly string[] LayerButtons = { "LT", "RT", "LB", "RB" };

        public static string Where(string button)
        {
            foreach (var b in Buttons) if (b[0] == button) return b[1];
            return null;
        }

        public string FilePath;
        public bool Found;
        public double Speed = 45, Fast = 2.6, Scroll = 15;
        public bool Curve = true;
        public string LayerButton;   // null = no layer
        public Dictionary<string, string> Map = new Dictionary<string, string>();  // set 1: button -> action id, "combo:..." or "custom"
        public Dictionary<string, string> Map2 = new Dictionary<string, string>(); // set 2 (while the layer button is held)
        XmlDocument doc;

        public bool HasSet2 { get { return doc != null && SetEl(2, false) != null; } }

        public static MouseLayout Load(string path)
        {
            var m = new MouseLayout();
            m.FilePath = path;
            try
            {
                if (path == null || !File.Exists(path)) return m;
                m.doc = new XmlDocument();
                m.doc.PreserveWhitespace = true;
                m.doc.Load(path);
                m.Found = true;
                var speed = m.doc.SelectSingleNode("//set[@index='1']/stick[@index='1']/stickbutton[@index='1']/mousespeedx");
                if (speed != null) m.Speed = ParseNum(speed.InnerText, 45);
                var accel = m.doc.SelectSingleNode("//set[@index='1']/stick[@index='1']/stickbutton[@index='1']/mouseacceleration");
                m.Curve = accel == null || accel.InnerText.Trim() != "linear";
                var fast = m.doc.SelectSingleNode("//set[@index='1']/button[@index='4']/slots/slot[mode='mousespeedmod']/code");
                if (fast != null) m.Fast = ParseNum(fast.InnerText, 260) / 100.0;
                var wheel = m.doc.SelectSingleNode("//set[@index='1']/stick[@index='2']/stickbutton[@index='1']/wheelspeedy");
                if (wheel != null) m.Scroll = ParseNum(wheel.InnerText, 15);
                foreach (var lb in LayerButtons)
                {
                    var owner = m.Owner(1, Where(lb), false);
                    var cond = owner == null ? null : owner.SelectSingleNode("setselectcondition");
                    if (cond != null && cond.InnerText.Trim() == "while-held") { m.LayerButton = lb; break; }
                }
                m.ReadMaps();
            }
            catch (Exception ex) { Log.Write("couldn't read the controller layout: " + ex.Message); m.Found = false; m.Error = ex.ToString(); }
            return m;
        }

        public string Error; // why the layout couldn't be read (self-test)

        public string Get(int set, string button)
        {
            string id;
            return (set == 1 ? Map : Map2).TryGetValue(button, out id) ? id : "(missing)";
        }

        void ReadMaps()
        {
            foreach (var b in Buttons)
            {
                Map[b[0]] = Identify(Slots(1, b[1], false));
                if (HasSet2) Map2[b[0]] = Identify(Slots(2, b[1], false));
            }
        }

        // Adds set 2 (a copy of set 1, minus the right stick, which Leanback Mode uses while the layer button is held).
        public void EnsureSet2()
        {
            if (doc == null || HasSet2) return;
            var one = SetEl(1, false);
            if (one == null) return;
            var two = (XmlElement)one.CloneNode(true);
            two.SetAttribute("index", "2");
            var rs = two.SelectSingleNode("stick[@index='2']");
            if (rs != null) two.RemoveChild(rs);
            one.ParentNode.InsertAfter(two, one);
            foreach (var b in Buttons) Map2[b[0]] = Map.ContainsKey(b[0]) ? Map[b[0]] : "none";
        }

        static double ParseNum(string s, double fallback)
        {
            double v;
            return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        public static long Code(string s)
        {
            s = (s ?? "").Trim();
            long v;
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return long.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? v : -1;
            return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : -1;
        }

        public static List<long> Codes(string list)
        {
            var r = new List<long>();
            foreach (var part in (list ?? "").Split(',')) { long c = Code(part); if (c >= 0) r.Add(c); }
            return r;
        }

        static bool SameKeys(List<long> a, List<long> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var c in a) if (!b.Contains(c)) return false;
            return true;
        }

        // A list of keys pressed together -> a named action if there is one, else "combo:0x..,0x..".
        public static string IdForKeys(List<long> keys)
        {
            if (keys.Count == 0) return "none";
            foreach (var a in Actions)
                if (a.Mode == "keyboard" && SameKeys(Codes(a.Code), keys)) return a.Id;
            var parts = new List<string>();
            foreach (var c in QtKeys.Sort(keys)) parts.Add(QtKeys.Hex(c));
            return "combo:" + string.Join(",", parts);
        }

        public static MouseAction Find(string id)
        {
            foreach (var a in Actions) if (a.Id == id) return a;
            return null;
        }

        // The keys an action id presses (empty for clicks, "none" and "custom").
        public static List<long> KeysOf(string id)
        {
            if (id != null && id.StartsWith("combo:")) return Codes(id.Substring(6));
            var a = Find(id);
            return a != null && a.Mode == "keyboard" ? Codes(a.Code) : new List<long>();
        }

        // "app:C:\path\Program.exe" -> the app's own name ("Playnite"), else the file name.
        public static string AppName(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    var v = FileVersionInfo.GetVersionInfo(path);
                    string n = (v.FileDescription ?? "").Trim();
                    if (n.Length == 0) n = (v.ProductName ?? "").Trim();
                    if (n.Length > 0 && n.Length <= 40) return n;
                }
            }
            catch { }
            return Path.GetFileNameWithoutExtension(path ?? "");
        }

        public static string Label(string id)
        {
            if (id == "custom") return "Custom";
            if (id != null && id.StartsWith("app:")) return "Open " + AppName(id.Substring(4));
            if (id != null && id.StartsWith("combo:"))
            {
                var names = new List<string>();
                foreach (var c in QtKeys.Sort(Codes(id.Substring(6)))) { var e = QtKeys.ByQt(c); names.Add(e != null ? e.Label : "?"); }
                return string.Join(" + ", names);
            }
            var a = Find(id);
            return a != null ? a.Label : "Nothing";
        }

        string Identify(XmlElement slots)
        {
            if (slots == null) return "none";
            var list = slots.SelectNodes("slot");
            if (list.Count == 0) return "none";
            var keys = new List<long>();
            foreach (XmlNode slot in list)
            {
                var mode = slot.SelectSingleNode("mode");
                var code = slot.SelectSingleNode("code");
                if (mode == null) return "custom";
                string md = mode.InnerText.Trim();
                if (list.Count == 1 && md == "execute")
                {
                    var path = slot.SelectSingleNode("path");
                    return path != null && path.InnerText.Trim().Length > 0 ? "app:" + path.InnerText.Trim() : "custom";
                }
                if (code == null) return "custom";
                if (list.Count == 1 && md != "keyboard")
                {
                    foreach (var a in Actions)
                        if (a.Mode == md && a.Code.Length > 0 && Code(a.Code) == Code(code.InnerText)) return a.Id;
                    return "custom";
                }
                if (md != "keyboard") return "custom";
                keys.Add(Code(code.InnerText));
            }
            return IdForKeys(keys);
        }

        XmlElement SetEl(int set, bool create)
        {
            if (doc == null) return null;
            return doc.SelectSingleNode("/gamecontroller/sets/set[@index='" + set + "']") as XmlElement;
        }

        XmlElement El(XmlNode parent, string name, string index, bool create)
        {
            var n = parent.SelectSingleNode(name + "[@index='" + index + "']") as XmlElement;
            if (n != null || !create) return n;
            n = doc.CreateElement(name);
            n.SetAttribute("index", index);
            parent.AppendChild(n);
            return n;
        }

        // The element for a button ("button:3") or trigger ("trigger:5") in a set.
        XmlElement Owner(int setIndex, string where, bool create)
        {
            var set = SetEl(setIndex, false);
            if (set == null || where == null) return null;
            string[] parts = where.Split(':');
            if (parts[0] == "dpad")
            {
                var pad = El(set, "dpad", parts[1], create);
                return pad == null ? null : El(pad, "dpadbutton", parts[2], create);
            }
            if (parts[0] == "trigger")
            {
                var trig = El(set, "trigger", parts[1], create);
                return trig == null ? null : El(trig, "triggerbutton", "2", create);
            }
            return El(set, "button", parts[1], create);
        }

        // The <slots> element of a button or trigger.
        XmlElement Slots(int setIndex, string where, bool create)
        {
            var owner = Owner(setIndex, where, create);
            if (owner == null) return null;
            var slots = owner.SelectSingleNode("slots") as XmlElement;
            if (slots == null && create) { slots = doc.CreateElement("slots"); owner.AppendChild(slots); }
            return slots;
        }

        static void SetChild(XmlElement parent, string name, string value)
        {
            var n = parent.SelectSingleNode(name);
            if (n == null)
            {
                n = parent.OwnerDocument.CreateElement(name);
                // AntiMicroX expects settings before <slots>
                var slots = parent.SelectSingleNode("slots");
                if (slots != null) parent.InsertBefore(n, slots); else parent.AppendChild(n);
            }
            n.InnerText = value;
        }

        static void RemoveChild(XmlElement parent, string name)
        {
            var n = parent.SelectSingleNode(name);
            if (n != null) parent.RemoveChild(n);
        }

        void WriteSlots(int setIndex, string where, string id)
        {
            if (id == null || id == "custom") return;
            var slots = Slots(setIndex, where, true);
            if (slots == null) return;
            slots.RemoveAll();
            if (id.StartsWith("app:"))
            {
                // AntiMicroX starts the program itself when the button is pressed.
                var slot = MakeSlot("0", "execute");
                var path = doc.CreateElement("path"); path.InnerText = id.Substring(4);
                slot.InsertBefore(path, slot.SelectSingleNode("mode"));
                slots.AppendChild(slot);
                return;
            }
            var a = Find(id);
            if (a != null && a.Mode.Length > 0 && a.Mode != "keyboard") { slots.AppendChild(MakeSlot(a.Code, a.Mode)); return; }
            foreach (var c in QtKeys.Sort(KeysOf(id))) slots.AppendChild(MakeSlot(QtKeys.Hex(c), "keyboard"));
        }

        public bool Save()
        {
            if (!Found || doc == null) return false;
            try
            {
                if (LayerButton != null) EnsureSet2();
                foreach (XmlElement sb in doc.SelectNodes("//set/stick[@index='1']/stickbutton"))
                {
                    SetChild(sb, "mousespeedx", inv(Math.Round(Speed)));
                    SetChild(sb, "mousespeedy", inv(Math.Round(Speed)));
                    SetChild(sb, "mouseacceleration", Curve ? "power" : "linear");
                    SetChild(sb, "mousesensitivity", Curve ? "1.2" : "1");
                }
                foreach (XmlElement sb in doc.SelectNodes("//set[@index='1']/stick[@index='2']/stickbutton[@index='1' or @index='5']"))
                    SetChild(sb, "wheelspeedy", inv(Math.Round(Scroll)));
                for (int set = 1; set <= 2; set++)
                {
                    if (SetEl(set, false) == null) continue;
                    var fastSlots = Slots(set, "button:4", true);
                    if (fastSlots != null)
                    {
                        fastSlots.RemoveAll();
                        fastSlots.AppendChild(MakeSlot(((int)Math.Round(Fast * 100)).ToString(CultureInfo.InvariantCulture), "mousespeedmod"));
                    }
                    var map = set == 1 ? Map : Map2;
                    foreach (var b in Buttons)
                    {
                        bool isLayer = b[0] == LayerButton;
                        bool canLayer = Array.IndexOf(LayerButtons, b[0]) >= 0;
                        var owner = Owner(set, b[1], isLayer);
                        if (owner != null && canLayer)
                        {
                            if (isLayer)
                            {
                                // Held: AntiMicroX switches to set 2 and back. Its tap is pressed by Leanback Mode.
                                var slots = owner.SelectSingleNode("slots");
                                if (slots != null) owner.RemoveChild(slots);
                                SetChild(owner, "setselect", set == 1 ? "2" : "1");
                                SetChild(owner, "setselectcondition", "while-held");
                                continue;
                            }
                            RemoveChild(owner, "setselect");
                            RemoveChild(owner, "setselectcondition");
                        }
                        string id;
                        if (map.TryGetValue(b[0], out id)) WriteSlots(set, b[1], id);
                    }
                }
                if (Shell.Demo) return true;
                if (!File.Exists(FilePath + ".before-toolkit")) File.Copy(FilePath, FilePath + ".before-toolkit"); // your original, once
                doc.Save(FilePath);
                return true;
            }
            catch (Exception ex) { Log.Write("couldn't save the controller layout: " + ex.Message); return false; }
        }

        // Writes the layout somewhere else (the self-test checks a round trip with it).
        public void SaveAs(string path) { FilePath = path; Save(); doc.Save(path); }

        static string inv(double d) { return d.ToString("0.##", CultureInfo.InvariantCulture); }

        XmlElement MakeSlot(string code, string mode)
        {
            var slot = doc.CreateElement("slot");
            var c = doc.CreateElement("code"); c.InnerText = code; slot.AppendChild(c);
            var m = doc.CreateElement("mode"); m.InnerText = mode; slot.AppendChild(m);
            return slot;
        }
    }

    // ======================================================================
    // Soft open and close. The same helper is in every toolkit tool, so windows, popups and menus
    // all come and go the same way: a short fade with a slight rise, like Windows 11's own flyouts.
    // When Windows' "Animation effects" setting is off, things just appear and go.
    // ======================================================================

    // Puts the tray panel next to the pointer, above (or beside) the taskbar, on whichever screen the pointer is on.
    static class FlyoutPlace
    {
        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct RC { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MI { public int cbSize; public RC rcMonitor, rcWork; public int dwFlags; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out PT p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(PT p, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MI info);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RC r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, int flags);
        const int MONITOR_DEFAULTTONEAREST = 2, SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;

        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public int flags; }
        const int SWP_NOMOVE = 0x2, WM_WINDOWPOSCHANGING = 0x46;

        public static void Move(Window w)
        {
            PT cur;
            if (GetCursorPos(out cur)) MoveAt(w, cur.X, cur.Y);
        }

        // Places the panel as if the tray icon were clicked at (x, y), in screen pixels. The self-test calls it directly.
        public static void MoveAt(Window w, int x, int y)
        {
            IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            PT cur; cur.X = x; cur.Y = y;
            RC win;
            if (h == IntPtr.Zero || !GetWindowRect(h, out win)) return;
            var mi = new MI(); mi.cbSize = Marshal.SizeOf(typeof(MI));
            if (!GetMonitorInfo(MonitorFromPoint(cur, MONITOR_DEFAULTTONEAREST), ref mi)) return;
            RC area = mi.rcWork, bounds = mi.rcMonitor;
            int wd = win.Right - win.Left, ht = win.Bottom - win.Top;
            // The panel's 6-unit inset (its shadow margin), in pixels at the size it was drawn.
            double px = w.ActualWidth > 0 ? wd / w.ActualWidth : 1;
            int inset = (int)Math.Round(6 * px);
            int left = cur.X - wd / 2;
            int top = area.Bottom - ht + inset;
            if (area.Top > bounds.Top) top = area.Top - inset;                          // taskbar at the top
            if (area.Left > bounds.Left) left = area.Left - inset;                      // taskbar on the left
            if (area.Right < bounds.Right) left = area.Right - wd + inset;              // taskbar on the right
            if (area.Left > bounds.Left || area.Right < bounds.Right) top = cur.Y - ht / 2;
            left = Math.Max(area.Left - inset, Math.Min(left, area.Right - wd + inset));
            top = Math.Max(area.Top - inset, Math.Min(top, area.Bottom - ht + inset));
            // Remember which edge sits against the taskbar, so a change of size keeps it there (see Hook).
            edge = area.Top > bounds.Top ? 1 : area.Left > bounds.Left || area.Right < bounds.Right ? 2 : 0;
            line = edge == 0 ? top + ht : edge == 1 ? top : top + ht / 2;
            work = area; placedInset = inset; placed = h;
            SetWindowPos(h, IntPtr.Zero, left, top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        static IntPtr placed;
        static int edge, line, placedInset;  // edge: 0 taskbar below, 1 above, 2 at the side (then 'line' is the middle)
        static RC work;

        // Where the top goes for a given height, so the edge next to the taskbar stays put and the panel stays on the screen.
        static int TopFor(int ht)
        {
            int top = edge == 0 ? line - ht : edge == 1 ? line : line - ht / 2;
            return Math.Max(work.Top - placedInset, Math.Min(top, work.Bottom - ht + placedInset));
        }

        // The panel grows and shrinks with what's in it (circles added or taken out, a row more or less). The window
        // grows from its top-left corner, so without this it drifted up off the taskbar when it shrank, or ran under
        // it when it grew. Like Windows' Quick Settings, the edge next to the taskbar stays where it is and the panel
        // grows away from it.
        // This has to happen in the same step as the resize. Tray 1.90 moved it from SizeChanged, but WPF raises
        // SizeChanged before it resizes a SizeToContent window, so the move saw the old size, did nothing, and the
        // panel then grew down under the taskbar. Here, every resize Windows is asked to make (by WPF's layout or
        // anything else) gets the matching position written into the same request: one move, no in-between frame.
        public static IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg != WM_WINDOWPOSCHANGING || h != placed || lp == IntPtr.Zero) return IntPtr.Zero;
            var pos = (WINDOWPOS)Marshal.PtrToStructure(lp, typeof(WINDOWPOS));
            if ((pos.flags & SWP_NOSIZE) != 0) return IntPtr.Zero;
            RC win;
            if (!GetWindowRect(h, out win)) return IntPtr.Zero;
            if (win.Right < work.Left || win.Left > work.Right) return IntPtr.Zero;   // not placed yet (it opens off-screen, then moves)
            int top = TopFor(pos.cy);
            int left = (pos.flags & SWP_NOMOVE) != 0 ? win.Left : pos.x;
            if (top == ((pos.flags & SWP_NOMOVE) != 0 ? win.Top : pos.y)) return IntPtr.Zero;
            pos.x = left; pos.y = top; pos.flags &= ~SWP_NOMOVE;
            Marshal.StructureToPtr(pos, lp, false);
            return IntPtr.Zero;
        }

        // A second look once layout has settled, in case a size change ever reached the window without passing through Hook.
        public static void Keep(Window w)
        {
            IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            RC win;
            if (h == IntPtr.Zero || h != placed || !GetWindowRect(h, out win)) return;
            if (win.Right < work.Left || win.Left > work.Right) return;
            int top = TopFor(win.Bottom - win.Top);
            if (top == win.Top) return;
            SetWindowPos(h, IntPtr.Zero, win.Left, top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        // For the self-test: the panel's edge on the taskbar side, and where it should be.
        public static bool Check(Window w, out string why)
        {
            why = null;
            IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            RC win;
            if (h == IntPtr.Zero || h != placed || !GetWindowRect(h, out win)) { why = "panel not placed"; return false; }
            int ht = win.Bottom - win.Top;
            int want = TopFor(ht);
            bool inside = win.Bottom <= work.Bottom + placedInset && win.Top >= work.Top - placedInset;
            if (win.Top != want || !inside)
            {
                why = "top " + win.Top + " (wanted " + want + "), bottom " + win.Bottom + ", work area " + work.Top + ".." + work.Bottom + ", height " + ht;
                return false;
            }
            why = "top " + win.Top + ", bottom " + win.Bottom + ", height " + ht + ", work area bottom " + work.Bottom;
            return true;
        }

        public static int Height(Window w)
        {
            IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            RC win;
            return h != IntPtr.Zero && GetWindowRect(h, out win) ? win.Bottom - win.Top : 0;
        }

        public static void Forget() { placed = IntPtr.Zero; }
    }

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

    // Tooltips the way Windows shows them: after a short pause (also when moving from one control to the next, so they
    // don't pop up all the time), and always in the same place: centred just above the control, as Windows does (below when there's no room).
    static class Tips
    {
        static bool done;
        public static void Defaults()
        {
            if (done) return;
            done = true;
            try { ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(500)); } catch { }
            try { ToolTipService.BetweenShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(0)); } catch { }
            FocusRing.Install();   // the focus ring is for the keyboard only
        }

        public static void Place(Style st)
        {
            if (st == null || st.IsSealed) return;
            st.Setters.Add(new Setter(ToolTip.PlacementProperty, System.Windows.Controls.Primitives.PlacementMode.Custom));
            st.Setters.Add(new Setter(ToolTip.CustomPopupPlacementCallbackProperty, new System.Windows.Controls.Primitives.CustomPopupPlacementCallback(Above)));
        }

        static System.Windows.Controls.Primitives.CustomPopupPlacement[] Above(Size popup, Size target, Point offset)
        {
            double x = Math.Round((target.Width - popup.Width) / 2), gap = Math.Round(6 * Math.Max(1.0, popup.Height / 30.0));
            return new[]
            {
                new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(x, -popup.Height - gap), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal),
                new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(x, target.Height + gap), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)
            };
        }
    }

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

    // ---- Focus Guard's banner pictures. Every focus mode gets its own: a deep gradient with soft light and a
    // little quiet art (ribbons, rings, lamp-light circles, a starry night) kept to the right and the bottom,
    // away from the title. Text on the banner is white, so the gradients are deepened until it reads (WhiteOn),
    // and the art stays faint. Modes you make yourself get one of the extra pictures, picked by their id so
    // it doesn't change when another mode is added or deleted.
    static class FocusScenes
    {
        const double W = 800, H = 260;
        static readonly Dictionary<string, Brush> made = new Dictionary<string, Brush>(StringComparer.Ordinal);

        public static Brush For(string key)
        {
            key = key ?? "off";
            Brush b;
            if (!made.TryGetValue(key, out b)) { b = Make(key); made[key] = b; }
            return b;
        }

        // The pictures by name, for the self-test and the previews.
        public static readonly string[] Names = { "off", "work", "study", "deep", "break", "paused", "custom-forest", "custom-rose", "custom-ocean", "custom-ember" };

        static Brush Make(string key)
        {
            switch (key)
            {
                case "off": case "paused": return Scene("#454C5C", "#1E222C", Glow(120, -40, 420, 240, "#9AA7BD", 0.22), Rings(690, 150, "#FFFFFF", 0.07));
                case "work": return Scene("#2563D8", "#1B2C86", Glow(720, -30, 460, 260, "#38BDF8", 0.55), Glow(560, 300, 360, 160, "#6366F1", 0.35), Ribbons("#BAE6FD", 0.16));
                case "study": return Scene("#B4501F", "#5E1A4A", Glow(760, -20, 440, 260, "#FBBF24", 0.42), Glow(420, 320, 420, 170, "#F43F5E", 0.25), Lamp("#FDE68A", 0.10));
                case "deep": return Scene("#2A1C66", "#080B24", Glow(640, 20, 420, 150, "#2DD4BF", 0.30, -14), Glow(760, 110, 360, 170, "#A78BFA", 0.36, -14), Stars(31));
                case "break": return Scene("#0E9384", "#0B4F5E", Glow(730, -20, 420, 240, "#5EEAD4", 0.45), Glow(500, 300, 380, 150, "#34D399", 0.25), Ribbons("#CCFBF1", 0.14));
            }
            string[] extra = { "custom-forest", "custom-rose", "custom-ocean", "custom-ember" };
            string pick = key.StartsWith("custom-") ? key : extra[(int)(Hash(key) % (uint)extra.Length)];
            switch (pick)
            {
                case "custom-forest": return Scene("#1F7A4D", "#0B3B35", Glow(720, -30, 440, 250, "#A3E635", 0.30), Ribbons("#D9F99D", 0.14));
                case "custom-rose": return Scene("#B0306E", "#3E1A78", Glow(740, -20, 440, 250, "#F9A8D4", 0.36), Lamp("#FBCFE8", 0.09));
                case "custom-ocean": return Scene("#0F6C93", "#10325C", Glow(700, 10, 440, 240, "#67E8F9", 0.38), Rings(700, 140, "#E0F2FE", 0.08));
                default: return Scene("#C0392B", "#4A1530", Glow(740, -30, 460, 260, "#FB923C", 0.40), Ribbons("#FED7AA", 0.13));
            }
        }

        static uint Hash(string s) { uint h = 2166136261; foreach (char c in s) { h ^= c; h *= 16777619; } return h; }
        static Color C(string hex, double alpha)
        {
            var c = Theme.Parse(hex, Colors.Gray);
            return Color.FromArgb((byte)Math.Round(255 * Math.Max(0, Math.Min(1, alpha))), c.R, c.G, c.B);
        }

        static Brush Scene(string from, string to, params Drawing[] layers)
        {
            var g = new DrawingGroup();
            var bg = new LinearGradientBrush(Theme.WhiteOn(Theme.Parse(from, Colors.Gray), Theme.HeroContrast), Theme.WhiteOn(Theme.Parse(to, Colors.Black), Theme.HeroContrast), new Point(0, 0), new Point(1, 1));
            g.Children.Add(new GeometryDrawing(bg, null, new RectangleGeometry(new Rect(0, 0, W, H))));
            foreach (var d in layers) g.Children.Add(d);
            // The text sits on the left: a soft shade there keeps it reading however bright the light on the right is.
            var shade = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(46, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.6) }, new Point(0, 0.5), new Point(1, 0.5));
            g.Children.Add(new GeometryDrawing(shade, null, new RectangleGeometry(new Rect(0, 0, W, H))));
            g.ClipGeometry = new RectangleGeometry(new Rect(0, 0, W, H));
            var b = new DrawingBrush(g);
            b.Stretch = Stretch.UniformToFill;
            b.AlignmentX = AlignmentX.Right;
            b.Viewbox = new Rect(0, 0, W, H); b.ViewboxUnits = BrushMappingMode.Absolute;
            RenderOptions.SetCachingHint(b, CachingHint.Cache);
            b.Freeze();
            return b;
        }

        // A soft round light that fades to nothing at its edge.
        static Drawing Glow(double x, double y, double rx, double ry, string hex, double alpha, double tilt = 0)
        {
            var r = new RadialGradientBrush();
            r.GradientStops.Add(new GradientStop(C(hex, alpha), 0));
            r.GradientStops.Add(new GradientStop(C(hex, alpha * 0.45), 0.45));
            r.GradientStops.Add(new GradientStop(C(hex, 0), 1));
            var e = new EllipseGeometry(new Point(x, y), rx, ry);
            if (tilt != 0) e.Transform = new RotateTransform(tilt, x, y);
            return new GeometryDrawing(r, null, e);
        }

        // Two long ribbons sweeping up from the bottom left, brightest on the right.
        static Drawing Ribbons(string hex, double alpha)
        {
            var g = new DrawingGroup();
            string[] paths = {
                "M 0,250 C 220,210 380,250 560,170 C 680,118 760,70 800,40 L 800,96 C 740,140 650,190 540,220 C 360,268 180,250 0,270 Z",
                "M 120,272 C 330,240 470,262 640,190 C 720,156 770,128 800,110 L 800,150 C 760,170 700,206 620,230 C 470,272 300,268 120,280 Z" };
            for (int i = 0; i < paths.Length; i++)
            {
                var fill = new LinearGradientBrush(C(hex, 0), C(hex, alpha * (i == 0 ? 1 : 0.7)), new Point(0, 0.5), new Point(1, 0.5));
                g.Children.Add(new GeometryDrawing(fill, null, Geometry.Parse(paths[i])));
            }
            return g;
        }

        // Thin circles spreading out from one point, like ripples on still water.
        static Drawing Rings(double x, double y, string hex, double alpha)
        {
            var g = new DrawingGroup();
            for (int i = 0; i < 7; i++)
            {
                double r = 46 + i * 42;
                var pen = new Pen(new SolidColorBrush(C(hex, alpha * (1 - i * 0.11))), 1.4);
                g.Children.Add(new GeometryDrawing(null, pen, new EllipseGeometry(new Point(x, y), r, r)));
            }
            return g;
        }

        // Overlapping soft circles of warm light, like a desk lamp out of focus.
        static Drawing Lamp(string hex, double alpha)
        {
            var g = new DrawingGroup();
            double[,] dots = { { 690, 70, 70 }, { 600, 170, 46 }, { 760, 190, 54 }, { 520, 60, 28 }, { 470, 210, 22 }, { 650, 250, 34 } };
            for (int i = 0; i < dots.GetLength(0); i++)
            {
                var fill = new RadialGradientBrush(C(hex, alpha * 1.3), C(hex, alpha * 0.6));
                g.Children.Add(new GeometryDrawing(fill, new Pen(new SolidColorBrush(C(hex, alpha * 1.4)), 1), new EllipseGeometry(new Point(dots[i, 0], dots[i, 1]), dots[i, 2], dots[i, 2])));
            }
            return g;
        }

        // A sprinkle of small stars, thicker toward the right, always in the same places.
        static Drawing Stars(int seed)
        {
            var g = new DrawingGroup();
            var rnd = new Random(seed);
            for (int i = 0; i < 70; i++)
            {
                double x = 300 + Math.Sqrt(rnd.NextDouble()) * 500, y = rnd.NextDouble() * H;
                double r = 0.6 + rnd.NextDouble() * rnd.NextDouble() * 1.4;
                double a = 0.25 + rnd.NextDouble() * 0.55;
                g.Children.Add(new GeometryDrawing(new SolidColorBrush(C("#FFFFFF", a)), null, new EllipseGeometry(new Point(x, y), r, r)));
            }
            return g;
        }
    }

    // Crossfades a banner from one background to the next (Focus Guard's modes), drawn as one brush so nothing
    // else on the banner moves or repaints. Off-screen banners, and anything with motion turned off, just switch.
    static class HeroFade
    {
        public static readonly DependencyProperty BrushProperty = DependencyProperty.RegisterAttached("Brush", typeof(Brush), typeof(HeroFade), new PropertyMetadata(null, Changed));
        public const double Ms = 520;

        public static void Bind(Border b, string path)
        {
            if (b == null) return;
            System.Windows.Data.BindingOperations.SetBinding(b, BrushProperty, new System.Windows.Data.Binding(path));
        }

        static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var b = d as Border;
            var next = e.NewValue as Brush;
            if (b == null) return;
            var shown = b.Background;
            double w = b.ActualWidth, h = b.ActualHeight;
            if (shown == null || next == null || !Fx.On || !b.IsVisible || w < 1 || h < 1 || PresentationSource.FromVisual(b) == null)
            {
                b.Background = next;
                return;
            }
            var area = new RectangleGeometry(new Rect(0, 0, w, h));
            var top = new DrawingGroup();
            top.Children.Add(new GeometryDrawing(next, null, area));
            top.Opacity = 0;
            var mix = new DrawingGroup();
            mix.Children.Add(new GeometryDrawing(shown, null, area));
            mix.Children.Add(top);
            var brush = new DrawingBrush(mix);
            brush.Stretch = Stretch.Fill;
            b.Background = brush;
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Ms));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut };
            fade.Completed += delegate { if (b.Background == brush) b.Background = (Brush)b.GetValue(BrushProperty); };
            top.BeginAnimation(DrawingGroup.OpacityProperty, fade);
        }
    }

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
        // Self-test: a real menu at the right edge of the screen, its submenu open. The submenu has to open to the
        // left, and its arrow has to be drawn on the left (the lane is on). Saves a picture of the menu.
        public static string FlipSelfTest(string file)
        {
            var m = new WF.ContextMenuStrip();
            try
            {
                var sub = new WF.ToolStripMenuItem("Game Mode") { Tag = "\uE7FC" };
                foreach (var n in new[] { "Gaming", "Streaming", "Focus", "Battery saver" }) sub.DropDownItems.Add(new WF.ToolStripMenuItem(n));
                m.Items.Add(new WF.ToolStripMenuItem("Open Oyster Toolkit") { Tag = "\uE713" });
                m.Items.Add(sub);
                m.Items.Add(new WF.ToolStripMenuItem("A longer row with no submenu") { Tag = "\uE711" });
                Style(m, true);
                Style(sub.DropDown, false);
                var wa = WF.Screen.PrimaryScreen.WorkingArea;
                Prepare(m);
                var size = Measure(m);
                m.Show(new SD.Point(wa.Right - size.Width - 2, wa.Top + 120));
                Ui.Pump(500);
                sub.ShowDropDown();
                Ui.Pump(600);
                string problem = null;
                if (sub.DropDownDirection != WF.ToolStripDropDownDirection.Left) problem = "the submenu didn't open to the left at the screen's right edge";
                else if (Lane(m) == 0) problem = "the submenu opens to the left but its arrow isn't on the left";
                else if (!sub.DropDown.Visible || sub.DropDown.Bounds.Right > m.Bounds.Left + 4) problem = "the submenu isn't showing to the left of the menu";
                try
                {
                    var both = SD.Rectangle.Union(m.Bounds, sub.DropDown.Visible ? sub.DropDown.Bounds : m.Bounds);
                    both.Inflate(8, 8);
                    using (var bmp = new SD.Bitmap(both.Width, both.Height))
                    {
                        using (var g = SD.Graphics.FromImage(bmp)) g.CopyFromScreen(both.Location, SD.Point.Empty, both.Size);
                        bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { }
                return problem;
            }
            catch (Exception ex) { return "couldn't show the menu (" + ex.Message + ")"; }
            finally { try { m.Close(); m.Dispose(); } catch { } }
        }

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

    // ------------------------------------------------------------------ look (theme + accent)

    // ======================================================================
    // A thank-you card, shown once. About a month after the toolkit was first started, opening the
    // settings window shows a small card in the corner asking for a GitHub star or a Ko-fi coffee.
    // Whatever the user presses (or if they just close the window), it never comes back.
    // It never pops up over other apps, only inside the settings window the user just opened.
    // ======================================================================

    static class Thanks
    {
        const int FirstAfterDays = 30;

        static string Today() { return DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        static bool Day(string text, out DateTime day)
        {
            return DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
        }

        // Remembers the day the toolkit first ran (or, for older installs, the day this version first ran).
        public static void NoteFirstRun()
        {
            if (Shell.Demo) return;
            if (Ini.Get(Ini.Read(P.Settings), "FirstRun", "") == "") Ini.Update(P.Settings, Ini.Pairs("FirstRun", Today()));
        }

        public static bool Due
        {
            get
            {
                if (Shell.Demo) return false;
                var d = Ini.Read(P.Settings);
                if (Ini.Bool(d, "ThanksDone", false)) return false;
                if (Ini.Num(d, "ThanksShown", 0) >= 1) return false;
                DateTime first;
                return Day(Ini.Get(d, "FirstRun", ""), out first) && (DateTime.Today - first).TotalDays >= FirstAfterDays;
            }
        }

        public static void Shown()
        {
            Ini.Update(P.Settings, Ini.Pairs("ThanksShown", "1", "ThanksLast", Today()));
        }

        public static void Done() { Ini.Update(P.Settings, Ini.Pairs("ThanksDone", "true")); }
    }

    // A soft, short click when a switch or a panel circle is flipped, barely there (Max, 2026-12-12): a little higher
    // for on than for off, like a real switch. Made here as a 30 ms sound in memory, so there's no file to ship. Off
    // with Click sounds in Appearance. Only a click or key press on a switch plays it, never a change from code.
    static class ClickSound
    {
        static System.Media.SoundPlayer on, off;
        static DateTime last = DateTime.MinValue;

        public static void Install()
        {
            EventManager.RegisterClassHandler(typeof(CheckBox), System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                var c = s as CheckBox;
                if (c == null || c.Style == null || c.Style != Application.Current.TryFindResource("Switch")) return;
                Play(c.IsChecked == true);
            }));
        }

        public static void Play(bool up)
        {
            if (!Theme.Clicks || Shell.Demo) return;
            if ((DateTime.UtcNow - last).TotalMilliseconds < 120) return; // one click, however it got here
            last = DateTime.UtcNow;
            try
            {
                if (on == null) { on = Player(Wave(1.0, true)); off = Player(Wave(0.82, true)); }
                (up ? on : off).Play();
            }
            catch (Exception ex) { Log.Write("click sound: " + ex.Message); Theme.Clicks = false; }
        }

        // A tick: a quick high tap over a softer low thump, each dying away in a few milliseconds, at about 6% of full volume.
        // Turning on is one single clean tap (Max, 2026-12-16): the same high tap as the off sound, with no low thump after it
        // (the thump made it sound like two clicks stuttering), and it's over in 14 ms.
        public static byte[] Wave(double pitch, bool single)
        {
            const int rate = 44100;
            int n = rate * (single ? 14 : 30) / 1000;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate;
                double attack = Math.Min(1, t / 0.0004);
                double v = single
                    ? attack * Math.Sin(2 * Math.PI * 2400 * pitch * t) * Math.Exp(-t / 0.0022)
                    : attack * (0.55 * Math.Sin(2 * Math.PI * 2400 * pitch * t) * Math.Exp(-t / 0.0018)
                              + 0.45 * Math.Sin(2 * Math.PI * 950 * pitch * t) * Math.Exp(-t / 0.0045));
                w.Write((short)Math.Round(v * (single ? 0.05 : 0.06) * short.MaxValue));
            }
            w.Flush();
            return ms.ToArray();
        }

        static System.Media.SoundPlayer Player(byte[] wave)
        {
            var p = new System.Media.SoundPlayer(new MemoryStream(wave));
            p.Load();
            return p;
        }
    }

    static class Theme
    {
        public static string Mode = "System";   // System | Light | Dark
        public static string AccentKey = "Windows"; // Windows | #RRGGBB
        public static string Icon = "Oyster";   // Oyster | Dot | Mode
        public static string Tint = "Soft";     // Off | Soft | Rich: how much of the accent colors the window
        // How strong the accent wash is on the tools' own panels and menus (the tray panel, Sound Mixer, every menu):
        // its share of the accent at the top, at "A little". None takes it away; More is half as much again (in dark, at most
        // a quarter of the accent, so menu text and arrows stay readable even on a white accent).
        public static double WashShare { get { double t = ModernMenuRenderer.TintAmount(Tint); return Dark ? Math.Min(0.25, 0.20 * t) : 0.12 * t; } }
        public static bool Mica = true;         // Windows 11 see-through window material
        public static bool Motion = true;
        // Sound Mixer's Glass background switch (on unless turned off): the tray panel and this window wear the same
        // frosted look then, soft pools of the accent's colors behind see-through cards (Max, 2026-12-15).
        public static bool Glass = true;
        // Picture-only trial (not shipped): 0 = today, 1 = solid cards with ClearType + clearer descriptions, 2 = clearer descriptions only.
        public static int TextVariant = 0;
        public static void SetGlass(bool on)
        {
            if (on == Glass) return;
            Glass = on;
            if (Application.Current != null) Apply();
        }
        public static bool Clicks = true;       // a soft click when a switch or circle is flipped (ClickSound)
        // Motion is on here and Windows' own "Animation effects" setting is on too.
        public static bool Animate { get { return Motion && SystemParameters.ClientAreaAnimation; } }
        public static bool Dark;
        public static Color Accent = Color.FromRgb(0x3B, 0x6C, 0xF6);
        public static event Action Changed;

        public static readonly string[][] Swatches =
        {
            new[] { "Windows accent", "Windows" }, new[] { "Blue", "#3B6CF6" }, new[] { "Indigo", "#5B5BF0" }, new[] { "Violet", "#7C5CFF" },
            new[] { "Orchid", "#B14FD8" }, new[] { "Rose", "#E5487A" }, new[] { "Coral", "#F2643D" }, new[] { "Amber", "#D98E04" },
            new[] { "Lime", "#5E9E1A" }, new[] { "Mint", "#16A37B" }, new[] { "Teal", "#0E8FA3" }, new[] { "Sky", "#1F8FE0" }, new[] { "Graphite", "#4B5563" }
        };

        // Each tool's own colour: a small gradient used for its icon in the sidebar, its card and its tray tile.
        // Pages refer to these as {DynamicResource ToolBlue} and so on. They stay the same in light and dark.
        public static readonly string[][] ToolColors =
        {
            new[] { "ToolBlue", "#4F86FF", "#6A4DF4" },   // Leanback Mode
            new[] { "ToolCoral", "#FF8A5B", "#EC4C7C" },  // Media Tab Jump
            new[] { "ToolAmber", "#FFB938", "#F07B12" },  // AutoZoom
            new[] { "ToolGreen", "#2FC98E", "#0C8C7C" },  // Startup Minimizer
            new[] { "ToolRed", "#FF5E6C", "#C9264F" },    // the microphone tile
            new[] { "ToolCyan", "#22C3E6", "#2B6FE0" },   // Focus Guard
            new[] { "ToolPurple", "#B07CFF", "#7342E0" }, // Profiles
            new[] { "ToolPink", "#FF7AC6", "#D63A9A" },   // Appearance
            new[] { "ToolGray", "#98A2B5", "#5D6679" },   // Updates and about
            new[] { "ToolTeal", "#2DD4BF", "#0E8A9E" },   // spare: sound and volume
            new[] { "ToolIndigo", "#7C8CFF", "#4747D6" }, // spare: windows and tabs
            new[] { "ToolLime", "#A3D93B", "#3E9B2A" }    // spare
        };

        public static void Load()
        {
            var d = Ini.Read(P.Settings);
            Mode = Ini.Get(d, "Theme", "System");
            AccentKey = Ini.Get(d, "Accent", "Windows");
            Icon = Ini.Get(d, "TrayIcon", "Oyster");
            if (Icon == "Lock") Icon = "Oyster"; // the padlock from before the rename
            Tint = Ini.Get(d, "Tint", "Soft");
            Mica = Ini.Bool(d, "Mica", true);
            Motion = Ini.Bool(d, "Motion", true);
            Clicks = Ini.Bool(d, "ClickSounds", true);
            Glass = Ini.Bool(Ini.Read(P.SmxSettings), "GlassPanel", true);
        }

        public static void Save()
        {
            Ini.Update(P.Settings, Ini.Pairs("Theme", Mode, "Accent", AccentKey, "TrayIcon", Icon, "Tint", Tint,
                "Mica", Mica ? "true" : "false", "Motion", Motion ? "true" : "false", "ClickSounds", Clicks ? "true" : "false"));
        }

        public static Color Parse(string hex, Color fallback)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return fallback; }
        }

        // "#abc", "abc", "#AABBCC" or "aabbcc" -> "#AABBCC", or null when it isn't a colour.
        public static string CleanHex(string text)
        {
            if (text == null) return null;
            string t = text.Trim().TrimStart('#');
            if (Regex.IsMatch(t, "^[0-9a-fA-F]{3}$")) t = new string(new[] { t[0], t[0], t[1], t[1], t[2], t[2] });
            if (!Regex.IsMatch(t, "^[0-9a-fA-F]{6}$")) return null;
            return "#" + t.ToUpperInvariant();
        }

        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        public static Color WindowsAccent()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    object v = k == null ? null : k.GetValue("AccentColor");
                    if (v is int)
                    {
                        uint abgr = unchecked((uint)(int)v);
                        return Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
                    }
                }
            }
            catch { }
            return Color.FromRgb(0x3B, 0x6C, 0xF6);
        }

        static bool RegLight(string name)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue(name);
                    return !(v is int) || (int)v != 0;
                }
            }
            catch { return true; }
        }

        // The self-test sets this to draw the settings previews as they look with Windows in dark mode.
        public static bool? PreviewDark;
        public static bool SystemDark() { return PreviewDark ?? !RegLight("AppsUseLightTheme"); }
        public static bool TaskbarDark() { return PreviewDark ?? !RegLight("SystemUsesLightTheme"); }

        public static Color AccentFor(string key)
        {
            if (key == null || key == "Windows") return WindowsAccent();
            return Parse(key, Color.FromRgb(0x3B, 0x6C, 0xF6));
        }

        public static double Luma(Color c) { return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0; }

        // ---- legible colours. Contrast is the usual screen measure (WCAG): 4.5 to 1 is the bar for text,
        // 3 to 1 for large text and icons. The self-test checks every piece of text against it (Legibility).

        static double Lin(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        public static double Luminance(Color c) { return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B); }
        public static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        // A text colour moved away from its background (darker on light ones, lighter on dark ones), just far
        // enough to read at 'need' to 1. Colours that already read well come back unchanged.
        public static Color Readable(Color fg, Color bg, double need)
        {
            Color to = Luminance(bg) > 0.18 ? Colors.Black : Colors.White;
            for (int i = 0; i < 40 && Contrast(fg, bg) < need; i++) fg = Mix(fg, to, 0.05);
            return fg;
        }

        // A background deepened just enough for white text on it to read at 'need' to 1.
        public static Color WhiteOn(Color bg, double need)
        {
            byte a = bg.A;
            for (int i = 0; i < 40 && Contrast(Colors.White, bg) < need; i++) bg = Mix(bg, Colors.Black, 0.04);
            return Color.FromArgb(a, bg.R, bg.G, bg.B);
        }

        // The same for a whole brush (a colour or a gradient), for banners and tiles with white text on them.
        public static Brush ForWhite(Brush b, double need)
        {
            var solid = b as SolidColorBrush;
            if (solid != null) return Brush(WhiteOn(solid.Color, need));
            var lin = b as LinearGradientBrush;
            if (lin == null) return b;
            var g = lin.Clone();
            foreach (var stop in g.GradientStops) stop.Color = WhiteOn(stop.Color, need);
            g.Freeze();
            return g;
        }

        // Banners (the big coloured cards at the top of pages) carry white text, and lighter white chips and
        // buttons on top of that, so they're deepened a little more than plain text needs.
        public const double HeroContrast = 5.5;

        public static SolidColorBrush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static SolidColorBrush Brush(string hex) { return Brush(Parse(hex, Colors.Magenta)); }

        public static LinearGradientBrush Gradient(Color a, Color b)
        {
            var g = new LinearGradientBrush(a, b, new Point(0, 0), new Point(1, 1));
            g.Freeze();
            return g;
        }

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        // Turns the hue a little (degrees), for a gradient partner that sits next to a colour.
        public static Color Shift(Color c, double degrees, double light)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, h = 0, s = 0;
            if (max != min)
            {
                double d = max - min;
                s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
                else if (max == g) h = (b - r) / d + 2;
                else h = (r - g) / d + 4;
                h *= 60;
            }
            h = ((h + degrees) % 360 + 360) % 360;
            l = Math.Max(0, Math.Min(1, l + light));
            Func<double, double, double, double> f = delegate(double p, double q, double t)
            {
                if (t < 0) t += 1; if (t > 1) t -= 1;
                if (t < 1.0 / 6) return p + (q - p) * 6 * t;
                if (t < 0.5) return q;
                if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
                return p;
            };
            if (s == 0) { byte v = (byte)Math.Round(l * 255); return Color.FromRgb(v, v, v); }
            double qq = l < 0.5 ? l * (1 + s) : l + s - l * s, pp = 2 * l - qq, hh = h / 360;
            return Color.FromRgb((byte)Math.Round(f(pp, qq, hh + 1.0 / 3) * 255), (byte)Math.Round(f(pp, qq, hh) * 255), (byte)Math.Round(f(pp, qq, hh - 1.0 / 3) * 255));
        }

        public static Brush Tool(string key)
        {
            foreach (var t in ToolColors) if (t[0] == key) return Gradient(Parse(t[1], Colors.Gray), Parse(t[2], Colors.Gray));
            return Brush("#8A93A6");
        }

        // True when the settings window can use Windows 11's Mica material (Windows 11 22H2 and later).
        // (Environment.OSVersion reports Windows 8 to apps without a manifest, so ask the registry.)
        public static bool MicaSupported
        {
            get
            {
                if (micaSupported == null)
                {
                    int build = 0;
                    try
                    {
                        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                            if (k != null) int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber")), out build);
                    }
                    catch { }
                    micaSupported = build >= 22621;
                }
                return micaSupported.Value;
            }
        }
        static bool? micaSupported;

        public static void Apply()
        {
            Dark = Mode == "Dark" || (Mode == "System" && SystemDark());
            Accent = AccentFor(AccentKey);
            if (Dark && Luma(Accent) < 0.18) Accent = Mix(Accent, Colors.White, 0.3); // keep dark accents visible on dark
            // White text sits on the accent (buttons, selected chips): deepen it just enough to read, unless it's so
            // light that it takes dark text instead.
            if (Luma(Accent) <= 0.62) Accent = WhiteOn(Accent, 4.6);
            var r = Application.Current.Resources;
            string[] keys = { "BgPage", "BgWin", "BgSide", "BgCard", "Line", "Ink", "Ink2", "Mut", "Soft", "Off" };
            string[] light = { "#FAFAFC", "#F3F3F7", "#F3F3F7", "#FFFFFF", "#E4E4EC", "#17171D", "#3A3A46", "#6A6A78", "#ECECF2", "#C6C6D0" };
            string[] dark = { "#25252C", "#1B1B20", "#1B1B20", "#28282F", "#36363F", "#F3F3F6", "#D4D4DC", "#9C9CA9", "#33333B", "#585862" };
            // How much of the accent goes into each surface, for Soft (Rich is twice as much).
            double[] tint = { 0.03, 0.05, 0.05, 0.0, 0.06, 0, 0, 0, 0.07, 0.05 };
            double amount = Tint == "Off" ? 0 : Tint == "Rich" ? 2.2 : 1;
            for (int i = 0; i < keys.Length; i++)
            {
                Color c = Parse(Dark ? dark[i] : light[i], Colors.Gray);
                double t = tint[i] * amount * (Dark ? 1.3 : 1);
                if (keys[i] == "BgCard" && Tint == "Rich") t = Dark ? 0.05 : 0.025;
                if (t > 0) c = Mix(c, Accent, t);
                if (keys[i] == "Mut" && TextVariant > 0) c = Parse(Dark ? "#C8C8D0" : "#575763", Colors.Gray); // like Windows 11 Settings' secondary text
                r[keys[i]] = Brush(c);
            }
            r["Accent"] = Brush(Accent);
            r["AccentInk"] = Brush(Luma(Accent) > 0.62 ? "#1B1B21" : "#FFFFFF");
            Color card = Parse(Dark ? dark[3] : light[3], Colors.White);
            r["AccentSoft"] = Brush(Mix(card, Accent, Dark ? 0.22 : 0.12));
            r["AccentText"] = Brush(Dark ? Mix(Accent, Colors.White, 0.35) : Luma(Accent) > 0.55 ? Mix(Accent, Colors.Black, 0.35) : Accent);
            r["AccentGrad"] = Gradient(Shift(Accent, -14, 0.06), Shift(Accent, 22, -0.08));
            r["HeroGrad"] = ForWhite(HeroGradient(), HeroContrast);
            FlyoutWash(r);
            GlassBrushes(r);
            MenuWash(r);
            TonalIcons.Register(r);
            // Tooltips: Windows 11's own tooltip colours, untinted.
            r["TipBg"] = Brush(Dark ? "#2C2C2C" : "#F9F9F9");
            r["TipLine"] = Brush(Dark ? "#454545" : "#E0E0E0");
            r["TipInk"] = Brush(Dark ? "#FFFFFF" : "#1B1B1B");
            r["Good"] = Brush(Dark ? "#3DD68C" : "#16A37B");
            r["Warn"] = Brush(Dark ? "#F5B045" : "#C2410C");
            foreach (var t in ToolColors) r[t[0]] = Tool(t[0]);
            // Every text colour reads on the surfaces it sits on, in both themes and with any accent and tint: muted
            // text on the soft grey of switches and chips, accent text, warnings, the Ko-fi link on its pink pill.
            Color soft = ((SolidColorBrush)r["Soft"]).Color, cardC = ((SolidColorBrush)r["BgCard"]).Color, side = ((SolidColorBrush)r["BgSide"]).Color;
            var surfaces = new List<Color> { soft, cardC, side, ((SolidColorBrush)r["BgPage"]).Color };
            surfaces.AddRange(glassSurfaces); // the glass look's pools and see-through cards
            Func<string, Color, Color> legible = delegate(string key, Color c)
            {
                foreach (var bg in surfaces) c = Readable(c, bg, 5.0);
                r[key] = Brush(c);
                return c;
            };
            legible("Mut", ((SolidColorBrush)r["Mut"]).Color);
            legible("Ink2", ((SolidColorBrush)r["Ink2"]).Color);
            legible("AccentText", ((SolidColorBrush)r["AccentText"]).Color);
            legible("Warn", ((SolidColorBrush)r["Warn"]).Color);
            legible("Good", ((SolidColorBrush)r["Good"]).Color);
            r["KofiInk"] = Brush(Readable(Parse(Dark ? "#F27AA6" : "#D4487C", Colors.HotPink), Mix(side, Parse("#E5568A", Colors.HotPink), 0.16), 4.8));
            ThemeSystemText(r, (SolidColorBrush)r["Ink"], (SolidColorBrush)r["Mut"]);
            if (Changed != null) Changed();
        }

        // WPF's built-in control styles (Button, CheckBox, RadioButton, ContentControl, menus...) colour their text with
        // Windows' classic system colours, which are black whatever the theme. Any text inside one of those controls that
        // doesn't name its own colour then came out black on the dark theme's dark surfaces. Pointing the system text
        // colours at the theme's own makes every such text follow light and dark, including text in controls added later.
        // (The self-test checks every piece of text against what's behind it in both themes; see Legibility.)
        public static void ThemeSystemText(ResourceDictionary r, SolidColorBrush ink, SolidColorBrush mut)
        {
            r[SystemColors.ControlTextBrushKey] = ink;
            r[SystemColors.WindowTextBrushKey] = ink;
            r[SystemColors.MenuTextBrushKey] = ink;
            r[SystemColors.InfoTextBrushKey] = ink;
            r[SystemColors.GrayTextBrushKey] = mut;
            r[SystemColors.ControlTextColorKey] = ink.Color;
            r[SystemColors.WindowTextColorKey] = ink.Color;
            r[SystemColors.MenuTextColorKey] = ink.Color;
            r[SystemColors.InfoTextColorKey] = ink.Color;
            r[SystemColors.GrayTextColorKey] = mut.Color;
        }

        // The tray panel's background is Sound Mixer's own: its panel colour, with the same wash of the accent
        // running down from the top through the header and fading into the panel. Both apps work it out from
        // the same Theme and Accent settings with the same numbers (Look.Apply in SoundMixer.cs), so the two
        // panels always match, and both follow any change to them straight away. Keep the numbers in step.
        static void FlyoutWash(ResourceDictionary r)
        {
            Color bg = Parse(Dark ? "#232329" : "#FBFBFD", Colors.White);
            Color top = Mix(Accent, bg, 1 - WashShare);
            r["FlyoutBg"] = Brush(bg);
            // Sound Mixer's wash covers its header, about 59 px from the panel's top edge; past that the
            // brush keeps its last colour, so the rest of the panel is plain.
            var g = new LinearGradientBrush(top, bg, new Point(0, 0), new Point(0, 59));
            g.MappingMode = BrushMappingMode.Absolute;
            g.Freeze();
            r["FlyoutWash"] = g;
        }

        // The glass look, as Sound Mixer draws it (Look.GlassBrushes in SoundMixer.cs: keep the numbers in step): three
        // soft pools of color from the accent's hue (the accent, a hue across the wheel, and one a little to the side),
        // and see-through cards over them. GlassPools has no base of its own: it goes over the panel's wash, or over
        // this window's background.
        // The colors text can end up on with the glass look: the page over the deepest part of each pool, with and without
        // a see-through card on top (in the settings window and the tray panel). The legibility step reads them.
        static readonly List<Color> glassSurfaces = new List<Color>();

        static Color Over(Color under, Color c, double a)
        {
            return Color.FromRgb((byte)Math.Round(under.R + (c.R - under.R) * a), (byte)Math.Round(under.G + (c.G - under.G) * a), (byte)Math.Round(under.B + (c.B - under.B) * a));
        }

        static void GlassBrushes(ResourceDictionary r)
        {
            Brush line = (Brush)r["Line"];
            glassSurfaces.Clear();
            if (!Glass)
            {
                r["GlassPools"] = Brushes.Transparent;
                r["GlassPoolsWin"] = Brushes.Transparent;
                r["FlyoutCard"] = Brushes.Transparent;
                r["FlyoutCardLine"] = Brushes.Transparent;
                r["FlyoutFootLine"] = line;
                r["FlyoutCardMargin"] = new Thickness(0);
                r["FlyoutSheet"] = r["FlyoutBg"];
                r["CardFill"] = r["BgCard"];
                return;
            }
            double h, s, l;
            ToHsl(Accent, out h, out s, out l);
            double sat = Math.Max(0.45, Math.Min(0.85, s));
            Func<double, Brush> pools = delegate(double k)
            {
                var g = new DrawingGroup();
                g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
                Action<double, double, double, double, Color, byte> blob = (cx, cy, rx, ry, c, a) =>
                {
                    var rg = new RadialGradientBrush();
                    rg.GradientStops.Add(new GradientStop(Color.FromArgb(a, c.R, c.G, c.B), 0));
                    rg.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(a * 0.45), c.R, c.G, c.B), 0.5));
                    rg.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
                    rg.Freeze();
                    g.Children.Add(new GeometryDrawing(rg, null, new EllipseGeometry(new Point(cx, cy), rx, ry)));
                };
                // Tint sets how strong the pools are too: None keeps a faint hint of them, More makes them richer.
                double amount = Tint == "Off" ? 0.35 : ModernMenuRenderer.TintAmount(Tint);
                byte strong = (byte)Math.Min(255, (Dark ? 150 : 110) * Math.Min(1.25, amount) * k);
                blob(0.05, 0.10, 0.75, 0.40, FromHsl(h, sat, Dark ? 0.42 : 0.70), strong);
                blob(0.95, 0.55, 0.70, 0.35, FromHsl(h + 150, sat * 0.8, Dark ? 0.40 : 0.72), (byte)(strong * 0.85));
                blob(0.20, 0.95, 0.70, 0.30, FromHsl(h - 45, sat * 0.9, Dark ? 0.38 : 0.74), (byte)(strong * 0.7));
                g.ClipGeometry = new RectangleGeometry(new Rect(0, 0, 1, 1));
                g.Freeze();
                var db = new DrawingBrush(g) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 1, 1) };
                db.Freeze();
                return db;
            };
            r["GlassPools"] = pools(1);
            // The settings window is big and full of text: its pools are softer.
            r["GlassPoolsWin"] = pools(0.55);
            {
                double amount = Tint == "Off" ? 0.35 : ModernMenuRenderer.TintAmount(Tint);
                double peak = (Dark ? 150 : 110) * Math.Min(1.25, amount) / 255.0 * 1.15; // a pool's centre, a little extra where two overlap
                Color[] hues = { FromHsl(h, sat, Dark ? 0.42 : 0.70), FromHsl(h + 150, sat * 0.8, Dark ? 0.40 : 0.72), FromHsl(h - 45, sat * 0.9, Dark ? 0.38 : 0.74) };
                double[] shares = { 1, 0.85, 0.7 };
                Color win = ((SolidColorBrush)r["BgWin"]).Color, panel = ((SolidColorBrush)r["FlyoutBg"]).Color;
                Color veil = Dark ? Colors.White : Colors.White;
                for (int i = 0; i < hues.Length; i++)
                {
                    Color onWin = Over(win, hues[i], Math.Min(1, peak * shares[i] * 0.55));
                    Color onPanel = Over(panel, hues[i], Math.Min(1, peak * shares[i]));
                    glassSurfaces.Add(onWin);
                    glassSurfaces.Add(Over(onWin, veil, (Dark ? 40 : 170) / 255.0));
                    glassSurfaces.Add(Over(onPanel, veil, (Dark ? 26 : 120) / 255.0));
                    glassSurfaces.Add(Over(Over(onWin, veil, (Dark ? 40 : 170) / 255.0), Dark ? Colors.White : Colors.Black, Dark ? 0.08 : 0.05)); // a soft chip on a card
                }
            }
            r["FlyoutCard"] = Brush(Dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255));
            r["FlyoutCardLine"] = Brush(Dark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(150, 255, 255, 255));
            r["FlyoutFootLine"] = Brushes.Transparent;
            r["FlyoutCardMargin"] = new Thickness(10, 0, 10, 8);
            r["FlyoutSheet"] = r["FlyoutBg"];
            // The settings pages' cards: see-through like Sound Mixer's rows, a little more solid so long text stays easy to read.
            r["CardFill"] = Brush(Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(170, 255, 255, 255));
            if (TextVariant == 1)
            {
                // Solid cards, so the text on them can use ClearType: the card's color as the glass shows it over the
                // window's middle, without letting anything through.
                Color win = ((SolidColorBrush)r["BgWin"]).Color;
                Color under = Over(win, FromHsl(h, sat, Dark ? 0.42 : 0.70), Dark ? 0.10 : 0.08);
                r["CardFill"] = Brush(Dark ? Over(Over(under, Colors.White, 40 / 255.0), Colors.White, 0.02) : Over(under, Colors.White, 0.86));
            }
        }

        static void ToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2;
            double d = max - min;
            if (d < 1e-6) { h = 0; s = 0; return; }
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60;
        }

        static Color FromHsl(double h, double s, double l)
        {
            h = ((h % 360) + 360) % 360 / 360.0;
            s = Math.Max(0, Math.Min(1, s)); l = Math.Max(0, Math.Min(1, l));
            Func<double, double, double, double> hue = (p, q, t) =>
            {
                if (t < 0) t += 1; if (t > 1) t -= 1;
                if (t < 1 / 6.0) return p + (q - p) * 6 * t;
                if (t < 0.5) return q;
                if (t < 2 / 3.0) return p + (q - p) * (2 / 3.0 - t) * 6;
                return p;
            };
            double q2 = l < 0.5 ? l * (1 + s) : l + s - l * s, p2 = 2 * l - q2;
            return Color.FromRgb((byte)Math.Round(255 * hue(p2, q2, h + 1 / 3.0)), (byte)Math.Round(255 * hue(p2, q2, h)), (byte)Math.Round(255 * hue(p2, q2, h - 1 / 3.0)));
        }

        // Right-click and drop-down menus wear the same background in every tool: Sound Mixer's panel colour with the
        // accent washed in from the top, solid. The WinForms menus (ModernMenuRenderer, in the toolkit, Sound Mixer and
        // Leanback) work it out the same way; these brushes are for the WPF menus on the settings pages (Theme.xaml).
        // Keep the numbers in step with Look.Apply in SoundMixer.cs and ModernMenuRenderer.Wash.
        static void MenuWash(ResourceDictionary r)
        {
            Color accent = AccentFor(AccentKey);
            if (Dark && Luma(accent) < 0.18) accent = Mix(accent, Colors.White, 0.3);
            Color bg = Parse(Dark ? "#232329" : "#FBFBFD", Colors.White);
            Color top = Mix(accent, bg, 1 - WashShare);
            var g = new LinearGradientBrush(top, bg, new Point(0, 0), new Point(0, 1));
            g.Freeze();
            r["MenuWash"] = g;
            r["MenuInk"] = Brush(Dark ? "#FFFFFF" : "#1B1B1B");
            r["MenuSub"] = Brush(Dark ? "#C5C5C5" : "#5F5F5F");
            r["MenuHot"] = Brush(Dark ? Color.FromArgb(0x0F, 255, 255, 255) : Color.FromArgb(0x0A, 0, 0, 0));
            r["MenuDown"] = Brush(Dark ? Color.FromArgb(0x0B, 255, 255, 255) : Color.FromArgb(0x06, 0, 0, 0));
            r["MenuLine"] = Brush(Dark ? Color.FromArgb(0x16, 255, 255, 255) : Color.FromArgb(0x0F, 0, 0, 0));
            r["MenuEdge"] = Brush(Dark ? "#1C1C1C" : "#E0E0E0");
            ModernMenuRenderer.DarkSource = delegate { return Dark; };
            ModernMenuRenderer.WashSource = delegate { Color a = AccentFor(AccentKey); return SD.Color.FromArgb(a.R, a.G, a.B); };
        }

        // The big banner on the home page: the accent, deepened toward the corner.
        static Brush HeroGradient()
        {
            var g = new LinearGradientBrush();
            g.StartPoint = new Point(0, 0); g.EndPoint = new Point(1, 1);
            g.GradientStops.Add(new GradientStop(Shift(Accent, -18, 0.05), 0));
            g.GradientStops.Add(new GradientStop(Accent, 0.45));
            g.GradientStops.Add(new GradientStop(Shift(Accent, 34, -0.16), 1));
            g.Freeze();
            return g;
        }

        // ---- Windows 11 window material and title bar

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);

        // Dark title bar in dark theme, and Mica behind the window when it's on. Returns true when Mica is showing.
        public static bool Dress(Window w)
        {
            IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return false;
            var src = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
            try
            {
                int dark = Dark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, 20, ref dark, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref dark, 4); // immersive dark mode
                bool mica = Mica && MicaSupported;
                int backdrop = mica ? 2 : 1;  // 2 = Mica, 1 = none
                bool ok = DwmSetWindowAttribute(hwnd, 38, ref backdrop, 4) == 0 && mica;
                var m = ok ? new MARGINS { L = -1, R = -1, T = -1, B = -1 } : new MARGINS();
                DwmExtendFrameIntoClientArea(hwnd, ref m);
                if (src != null && src.CompositionTarget != null)
                    src.CompositionTarget.BackgroundColor = ok ? Colors.Transparent : ((SolidColorBrush)Application.Current.Resources["BgWin"]).Color;
                // Let the material show through the window and sidebar; cards stay solid.
                if (ok)
                {
                    w.Resources["BgWin"] = Brushes.Transparent;
                    w.Resources["BgSide"] = Brushes.Transparent;
                }
                else
                {
                    w.Resources.Remove("BgWin");
                    w.Resources.Remove("BgSide");
                }
                return ok;
            }
            catch { return false; }
        }
    }

    // On PCs with an NVIDIA driver the toolkit draws on the CPU (see Program.Main), because NVIDIA's overlay takes
    // a DirectX window for a game starting. That's fine for the small panel and menus, but the settings window is
    // big, with soft glass colors behind see-through cards, and the CPU has to redraw all of it for every frame of
    // a scroll: scrolling then can't keep up with the screen and looks uneven however smooth the motion itself is.
    // So the settings window gets the graphics card while it's open. Windows that open while it's closed draw on
    // the CPU again.
    static class GpuDrawing
    {
        static bool cpuByDefault;

        public static void CpuByDefault()
        {
            cpuByDefault = true;
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        }

        // Before the settings window shows. A window keeps the way of drawing it was made with, so a window made
        // earlier is asked to set itself up again.
        // Returns true when a window that already existed was moved from the CPU to the graphics card (see FirstFrame).
        public static bool Open(Window w)
        {
            if (!cpuByDefault) return false;
            try
            {
                bool wasCpu = RenderOptions.ProcessRenderMode == System.Windows.Interop.RenderMode.SoftwareOnly;
                RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.Default;
                var src = System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(w).Handle);
                if (src != null && src.CompositionTarget != null) src.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.Default;
                return wasCpu && src != null;
            }
            catch (Exception ex) { Log.Write("gpu drawing: " + ex.Message); return false; }
        }

        public static void Closed()
        {
            if (!cpuByDefault) return;
            try { RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; } catch { }
        }

        // Self-test: act as a PC with an NVIDIA driver (CPU by default, graphics card in the settings window), or not.
        public static bool Emulate(bool nvidia)
        {
            bool was = cpuByDefault;
            cpuByDefault = nvidia;
            try { RenderOptions.ProcessRenderMode = nvidia ? System.Windows.Interop.RenderMode.SoftwareOnly : System.Windows.Interop.RenderMode.Default; } catch { }
            return was;
        }
    }

    // Opening the settings window without a white flash. Windows puts a window on screen as soon as it's shown,
    // before WPF has drawn anything into it, and on a PC where the window uses the graphics card (GpuDrawing) the
    // card's first frame for a new drawing surface is blank white. That surface is new on every open: a new window
    // gets one, and a reopened window is moved from the CPU to the card as it shows. So the window is shown hidden
    // from view (cloaked: shown as far as Windows and WPF know, but not drawn on screen) and only revealed once WPF
    // has drawn a few frames into it and the blank frame has had time to pass (HoldMs). Then its contents fade in
    // softly over the window's background. A timer reveals it anyway, so it can't be left invisible.
    static class FirstFrame
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        // HoldMs: the blank frame is the first one the graphics card puts on screen for a new drawing surface, and it
        // comes later than the frames WPF reports drawing (they're handed to the card and shown afterwards): about
        // 110 ms after showing a reopened window in CI, and up to 150 ms for a new window (2.33 held only reopened
        // ones, and a new window flashed once in a while). Every open is held about twice that. Nothing in WPF or
        // Windows says when that first frame has been shown: the window's own picture, read back while it's cloaked,
        // never shows it, so it can't be watched for.
        const int DWMWA_CLOAK = 13, DWMWA_CLOAKED = 14, Frames = 3, HoldMs = 320, GiveUpMs = 800;

        public static int LastRevealMs = -1; // self-test: how long the window stayed cloaked
        public static string LastTrace = "";  // self-test: when frames came while it was cloaked

        static bool Cloak(IntPtr h, bool on)
        {
            try { int v = on ? 1 : 0; return DwmSetWindowAttribute(h, DWMWA_CLOAK, ref v, 4) == 0; } catch { return false; }
        }

        public static bool IsCloaked(Window w)
        {
            try
            {
                IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                int v;
                return h != IntPtr.Zero && DwmGetWindowAttribute(h, DWMWA_CLOAKED, out v, 4) == 0 && v != 0;
            }
            catch { return false; }
        }

        // Share of pixels whose red, green and blue are all at least min (every other pixel, every other row; self-test).
        public static double WhiteShare(SD.Bitmap bmp, SD.Rectangle area, int min)
        {
            var d = bmp.LockBits(area, SD.Imaging.ImageLockMode.ReadOnly, SD.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var px = new byte[d.Stride * d.Height];
                Marshal.Copy(d.Scan0, px, 0, px.Length);
                int n = 0, hit = 0;
                for (int y = 0; y < d.Height; y += 2)
                    for (int x = 0; x < d.Width; x += 2)
                    {
                        int i = y * d.Stride + x * 4;
                        n++;
                        if (px[i] >= min && px[i + 1] >= min && px[i + 2] >= min) hit++;
                    }
                return n == 0 ? 0 : (double)hit / n;
            }
            finally { bmp.UnlockBits(d); }
        }

        // swapped: the window existed and GpuDrawing just moved it to the graphics card (for the self-test's report).
        public static void Show(Window w, bool swapped)
        {
            IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
            bool cloaked = Cloak(h, true);
            var root = w.Content as UIElement;
            bool fade = cloaked && Theme.Animate && root != null;
            if (root != null) { root.BeginAnimation(UIElement.OpacityProperty, null); root.Opacity = fade ? 0 : 1; }
            var started = DateTime.Now;
            LastRevealMs = cloaked ? -1 : 0;
            LastTrace = cloaked ? (swapped ? "swapped," : "new,") : "not cloaked";
            w.Show();
            if (!cloaked) return;

            int frames = 0;
            bool done = false;
            EventHandler tick = null;
            var giveUp = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(GiveUpMs) };
            Action reveal = delegate
            {
                if (done) return;
                done = true;
                CompositionTarget.Rendering -= tick;
                giveUp.Stop();
                Cloak(h, false);
                LastRevealMs = (int)(DateTime.Now - started).TotalMilliseconds;
                if (!fade) return;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Fx.OpenMs)) { EasingFunction = ease };
                anim.Completed += delegate { root.BeginAnimation(UIElement.OpacityProperty, null); root.Opacity = 1; };
                root.BeginAnimation(UIElement.OpacityProperty, anim);
            };
            // Listening to Rendering keeps WPF drawing a frame every screen refresh until the window is revealed.
            tick = delegate
            {
                int ms = (int)(DateTime.Now - started).TotalMilliseconds;
                LastTrace += " " + ms;
                if (++frames >= Frames && ms >= HoldMs) w.Dispatcher.BeginInvoke(DispatcherPriority.Normal, reveal); // above Render, which these frames keep busy
            };
            CompositionTarget.Rendering += tick;
            giveUp.Tick += delegate { LastTrace += " gave up"; reveal(); };
            giveUp.Start();
            // Hidden again before it was revealed (closed at once): show it normally next time.
            DependencyPropertyChangedEventHandler hidden = null;
            hidden = delegate { w.IsVisibleChanged -= hidden; if (!done) { reveal(); } };
            w.IsVisibleChanged += hidden;
        }
    }

    // The settings window in a narrow space: Leanback mode makes everything bigger, so a window that was roomy
    // on the desktop can end up a few hundred pixels wide in Leanback mode. Like Windows 11's Settings, the sidebar
    // then shows only its icons (each with its name as a tooltip), pages use slimmer margins, and the Leanback page's
    // picture steps aside so its title keeps its words whole. Widths are in WPF units, so this holds at any scale.
    static class Responsive
    {
        public const double CompactBelow = 900, HeroArtBelow = 560, StackBelow = 760, HeroButtonsBelow = 720;

        public static void Wire(Window w)
        {
            var root = w.FindName("Root") as Grid;
            var side = w.FindName("Sidebar") as Border;
            var pages = w.FindName("PageStack") as FrameworkElement;
            if (root != null && side != null && pages != null && root.ColumnDefinitions.Count > 0)
            {
                bool? compact = null;
                SizeChangedEventHandler apply = delegate
                {
                    bool now = root.ActualWidth > 0 && root.ActualWidth < CompactBelow;
                    if (compact == now) return;
                    compact = now;
                    root.ColumnDefinitions[0].Width = new GridLength(now ? 76 : 236);
                    pages.Margin = now ? new Thickness(24, 24, 24, 32) : new Thickness(40, 30, 40, 40);
                    Sidebar(side, now);
                };
                root.SizeChanged += apply;
            }
            // The Leanback page's two columns of cards stack once each would be too narrow for its rows.
            var cols = w.FindName("LeanColumns") as Grid;
            if (cols != null && cols.ColumnDefinitions.Count == 3 && cols.RowDefinitions.Count == 2)
            {
                bool? stacked = null;
                cols.SizeChanged += delegate
                {
                    bool now = cols.ActualWidth > 0 && cols.ActualWidth < StackBelow;
                    if (stacked == now) return;
                    stacked = now;
                    cols.ColumnDefinitions[1].Width = new GridLength(now ? 0 : 16);
                    cols.ColumnDefinitions[2].Width = now ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                    foreach (UIElement child in cols.Children)
                    {
                        var fe = child as FrameworkElement;
                        if (fe == null) continue;
                        bool second = fe.Tag as string == "second" || Grid.GetColumn(fe) == 2;
                        if (!second) continue;
                        fe.Tag = "second";
                        Grid.SetColumn(fe, now ? 0 : 2);
                        Grid.SetRow(fe, now ? 1 : 0);
                    }
                };
            }
            // The All tools banner: its two buttons move under the greeting instead of squeezing it.
            var heroButtons = w.FindName("HomeHeroButtons") as FrameworkElement;
            if (heroButtons != null && heroButtons.Parent is DockPanel)
            {
                var dock = (DockPanel)heroButtons.Parent;
                bool? under = null;
                dock.SizeChanged += delegate
                {
                    bool now = dock.ActualWidth > 0 && dock.ActualWidth < HeroButtonsBelow;
                    if (under == now) return;
                    under = now;
                    DockPanel.SetDock(heroButtons, now ? Dock.Bottom : Dock.Right);
                    heroButtons.HorizontalAlignment = now ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
                    heroButtons.Margin = now ? new Thickness(0, 18, 0, 0) : new Thickness(0);
                };
            }
            var hero = w.FindName("LeanHero") as Grid;
            var art = w.FindName("LeanHeroArt") as FrameworkElement;
            if (hero != null && art != null && hero.ColumnDefinitions.Count > 1)
            {
                bool? hidden = null;
                hero.SizeChanged += delegate
                {
                    bool now = hero.ActualWidth > 0 && hero.ActualWidth < HeroArtBelow;
                    if (hidden == now) return;
                    hidden = now;
                    hero.ColumnDefinitions[0].Width = new GridLength(now ? 0 : 300);
                    art.Visibility = now ? Visibility.Collapsed : Visibility.Visible;
                };
            }
        }

        // Icons only: every text in the sidebar folds away, the icons centre, and each page's name shows on hover.
        static void Sidebar(DependencyObject d, bool compact)
        {
            var rb = d as RadioButton;
            if (rb != null)
            {
                if (compact) rb.ToolTip = System.Windows.Automation.AutomationProperties.GetName(rb); else rb.ClearValue(FrameworkElement.ToolTipProperty);
                var panel = rb.Content as StackPanel;
                if (panel != null)
                {
                    if (compact) panel.HorizontalAlignment = HorizontalAlignment.Center; else panel.ClearValue(FrameworkElement.HorizontalAlignmentProperty);
                    foreach (var child in panel.Children)
                    {
                        var t = child as TextBlock;
                        if (t == null) continue;
                        if (compact) t.Visibility = Visibility.Collapsed; else t.ClearValue(UIElement.VisibilityProperty);
                    }
                }
                return;
            }
            var tb = d as TextBlock;
            if (tb != null) { if (compact) tb.Visibility = Visibility.Collapsed; else tb.ClearValue(UIElement.VisibilityProperty); return; }
            var btn = d as Button; // the Ko-fi link: it's a label, so it goes with the others (the tray panel keeps its cup)
            if (btn != null) { if (compact) btn.Visibility = Visibility.Collapsed; else btn.ClearValue(UIElement.VisibilityProperty); return; }
            var sp = d as StackPanel;
            if (sp != null && sp.Orientation == Orientation.Horizontal && VisualTreeHelper.GetParent(sp) is DockPanel)
            {
                // The oyster mark at the top: centre it once its name has gone.
                if (compact) { sp.HorizontalAlignment = HorizontalAlignment.Center; sp.Margin = new Thickness(0, 0, 0, 12); }
                else { sp.ClearValue(FrameworkElement.HorizontalAlignmentProperty); sp.ClearValue(FrameworkElement.MarginProperty); }
            }
            int n = VisualTreeHelper.GetChildrenCount(d);
            if (n == 0 && d is FrameworkElement)
            {
                // Not drawn yet (a window that hasn't been shown): walk what it holds instead.
                foreach (var child in LogicalTreeHelper.GetChildren(d)) { var dd = child as DependencyObject; if (dd != null) Sidebar(dd, compact); }
                return;
            }
            for (int i = 0; i < n; i++) Sidebar(VisualTreeHelper.GetChild(d, i), compact);
        }
    }

    static class Ui
    {
        public static object LoadXaml(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new FileNotFoundException("The app was built without " + name + ".");
                return XamlReader.Load(s);
            }
        }

        public static void LoadTheme(Application app)
        {
            Theme.Load();
            Tips.Defaults();
            var theme = (ResourceDictionary)LoadXaml("Theme.xaml");
            Tips.Place(theme[typeof(ToolTip)] as Style);
            if (Theme.TextVariant > 0)
            {
                var hint = new Style(typeof(TextBlock), (Style)theme["Hint"]);
                hint.Setters.Add(new Setter(TextBlock.FontSizeProperty, 13.5));
                theme["Hint"] = hint;
            }
            if (Theme.TextVariant == 1)
            {
                var card = new Style(typeof(Border), (Style)theme["Card"]);
                card.Setters.Add(new Setter(RenderOptions.ClearTypeHintProperty, ClearTypeHint.Enabled));
                theme["Card"] = card;
            }
            app.Resources.MergedDictionaries.Add(theme);
            Theme.Apply();
        }

        // A quick fade and rise when you switch pages (when Motion is on), and back to the top of the page.
        public static void AnimatePages(Window w, MainVm vm)
        {
            vm.PropertyChanged += delegate(object sender, PropertyChangedEventArgs e)
            {
                if (!string.IsNullOrEmpty(e.PropertyName) && e.PropertyName != "Page") return;
                if (vm.Page == lastPage) return;
                lastPage = vm.Page;
                var scroller = w.FindName("Scroller") as ScrollViewer;
                if (scroller == null) return;
                SmoothScroll.Stop(scroller);
                scroller.ScrollToTop();
                var content = scroller.Content as FrameworkElement;
                if (content == null || !Theme.Animate || !w.IsVisible) return;
                var move = new TranslateTransform(0, 10);
                content.RenderTransform = move;
                var ease = new CubicEase();
                ease.EasingMode = EasingMode.EaseOut;
                var rise = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220));
                rise.EasingFunction = ease;
                move.BeginAnimation(TranslateTransform.YProperty, rise);
                content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            };
        }
        static string lastPage;

        // A section that slides open and closed (an eased height and a fade) instead of popping, with its
        // chevron turning to match. Without motion, or before the window is on screen, it just shows or hides.
        public static void Fold(Window w, FrameworkElement body, bool open, RotateTransform chevron, Func<bool> isOpen)
        {
            body.BeginAnimation(FrameworkElement.MaxHeightProperty, null);
            body.BeginAnimation(UIElement.OpacityProperty, null);
            bool animate = Theme.Motion && Fx.On && w != null && w.IsVisible;
            var ease = new CubicEase();
            ease.EasingMode = EasingMode.EaseOut;
            if (chevron != null)
            {
                if (animate) chevron.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open ? 180 : 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                else { chevron.BeginAnimation(RotateTransform.AngleProperty, null); chevron.Angle = open ? 180 : 0; }
            }
            if (!animate)
            {
                body.Opacity = 1;
                body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                return;
            }
            if (open)
            {
                body.Visibility = Visibility.Visible;
                var parent = VisualTreeHelper.GetParent(body) as FrameworkElement;
                double width = parent != null && parent.ActualWidth > 0 ? parent.ActualWidth : 700;
                body.Measure(new Size(width, double.PositiveInfinity));
                double h = Math.Max(1, body.DesiredSize.Height - body.Margin.Top - body.Margin.Bottom);
                var grow = new DoubleAnimation(0, h, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease };
                grow.Completed += delegate { if (isOpen()) body.BeginAnimation(FrameworkElement.MaxHeightProperty, null); };
                body.BeginAnimation(FrameworkElement.MaxHeightProperty, grow);
                body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            }
            else
            {
                if (body.Visibility != Visibility.Visible) return;
                var shrink = new DoubleAnimation(body.ActualHeight, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
                shrink.Completed += delegate
                {
                    if (isOpen()) return; // opened again meanwhile
                    body.Visibility = Visibility.Collapsed;
                    body.BeginAnimation(FrameworkElement.MaxHeightProperty, null);
                    body.BeginAnimation(UIElement.OpacityProperty, null);
                    body.Opacity = 1;
                };
                body.BeginAnimation(FrameworkElement.MaxHeightProperty, shrink);
                body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(body.Opacity, 0, TimeSpan.FromMilliseconds(150)));
            }
        }

        // Runs the message loop for a while, so animations (like a switch's knob sliding over) finish (self-test).
        public static void Pump(int ms)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(ms);
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        // Lets queued layout and rendering finish (used by the self-test).
        public static void Settle()
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
        }
    }

    // ------------------------------------------------------------------ view-model plumbing

    abstract class Obs : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public ICommand OpenKofi { get { return new Cmd(delegate { Procs.Open(Program.Kofi); }); } }
        // On a tool's page: that tool's card, so the on/off switch at the top of the page is the same one All tools shows.
        public ToolCard Card { get; set; }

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

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            Raise(name);
            return true;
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

    // Runs an action once things have been quiet for a moment (sliders send many changes while dragging).
    class Debounce
    {
        readonly DispatcherTimer timer;
        readonly Action action;
        public Debounce(int ms, Action action)
        {
            this.action = action;
            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(ms);
            timer.Tick += delegate { timer.Stop(); action(); };
        }
        public void Kick() { timer.Stop(); timer.Start(); }
        public void Flush() { if (timer.IsEnabled) { timer.Stop(); action(); } }
    }

    // A pickable item (glow style, accent swatch).
    class Choice : Obs
    {
        readonly Action<Choice> picked;
        bool selected;
        public string Key { get; private set; }
        public string Label { get; private set; }
        public Brush Swatch { get; set; }
        public Choice(string key, string label, Brush swatch, Action<Choice> picked) { Key = key; Label = label; Swatch = swatch; this.picked = picked; }
        public bool IsSelected
        {
            get { return selected; }
            set { if (Set(ref selected, value) && value && picked != null) picked(this); }
        }
        public void Mark(bool on) { Set(ref selected, on, "IsSelected"); }
    }

    // A screen you can pick (Leanback screen, AutoZoom levels per screen).
    class ScreenChip : Obs
    {
        readonly Action<ScreenChip> picked;
        bool selected;
        public string Key { get; private set; }     // a screen name, "Main", or "" for "all screens"
        public string Label { get; private set; }
        public string Sub { get; private set; }
        public string Group { get; private set; }   // keeps each page's chips a separate radio group
        public bool Off { get; private set; }       // not connected right now
        public double Glyph { get { return Off ? 0.4 : 1.0; } }
        public string Aria { get { return Label + (Sub.Length > 0 ? ", " + Sub : ""); } }
        public ScreenChip(string group, string key, string label, string sub, bool off, Action<ScreenChip> picked)
        {
            Group = group; Key = key; Label = label; Sub = sub ?? ""; Off = off; this.picked = picked;
        }
        public bool IsSelected
        {
            get { return selected; }
            set { if (Set(ref selected, value) && value && picked != null) picked(this); }
        }
        public void Mark(bool on) { Set(ref selected, on, "IsSelected"); }

        public static string Describe(ScreenInfo s)
        {
            return s.Width + " \u00D7 " + s.Height + (s.Primary ? " \u00B7 main" : "");
        }
    }

    // ------------------------------------------------------------------ All tools page

    // Each tool's outline icon (24 by 24, drawn with a stroke). The sidebar in MainWindow.xaml has its own copies.
    // The real icon of an app, for the lists on the Startup Minimizer, AutoZoom, Focus Guard and Game Mode pages.
    // Taken from the app's file when known, else found from its process name; null shows the letter tile.
    static class AppIcons
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource For(string proc, string path)
        {
            string key = !string.IsNullOrEmpty(path) ? path : "proc:" + (proc ?? "");
            ImageSource img;
            if (cache.TryGetValue(key, out img)) return img;
            img = null;
            try
            {
                string file = !string.IsNullOrEmpty(path) && File.Exists(path) ? path : Find(proc);
                if (file != null)
                    using (var ic = SD.Icon.ExtractAssociatedIcon(file))
                        if (ic != null)
                        {
                            var bmp = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            bmp.Freeze();
                            img = bmp;
                        }
            }
            catch { }
            cache[key] = img;
            return img;
        }

        static string Find(string proc)
        {
            if (string.IsNullOrEmpty(proc)) return null;
            string exe = proc + ".exe";
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using (var k = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + exe))
                    {
                        var v = k == null ? null : k.GetValue("") as string;
                        if (!string.IsNullOrEmpty(v))
                        {
                            v = Environment.ExpandEnvironmentVariables(v).Trim('"');
                            if (File.Exists(v)) return v;
                        }
                    }
                }
                catch { }
            }
            try
            {
                foreach (var p in Process.GetProcessesByName(proc))
                {
                    try { var f = p.MainModule.FileName; if (File.Exists(f)) return f; }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            try
            {
                string sys = Path.Combine(Environment.SystemDirectory, exe);
                if (File.Exists(sys)) return sys;
                string win = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), exe);
                if (File.Exists(win)) return win;
            }
            catch { }
            return null;
        }
    }

    static class Glyphs
    {
        public const string Home = "M 3,3 H 10.5 V 10.5 H 3 Z M 13.5,3 H 21 V 10.5 H 13.5 Z M 3,13.5 H 10.5 V 21 H 3 Z M 13.5,13.5 H 21 V 21 H 13.5 Z";
        public const string Lean = "M 6.5,8 H 17.5 A 4,4 0 0 1 21.4,12.9 L 20.4,17.2 A 2.3,2.3 0 0 1 16.4,18.1 L 14.8,16 H 9.2 L 7.6,18.1 A 2.3,2.3 0 0 1 3.6,17.2 L 2.6,12.9 A 4,4 0 0 1 6.5,8 Z M 7.5,11 V 14 M 6,12.5 H 9";
        public const string Mouse = "M 12,3 A 6,6 0 0 1 18,9 V 15 A 6,6 0 0 1 6,15 V 9 A 6,6 0 0 1 12,3 Z M 12,7 V 10";
        public const string Mtj = "M 5,5 H 19 A 2.5,2.5 0 0 1 21.5,7.5 V 16.5 A 2.5,2.5 0 0 1 19,19 H 5 A 2.5,2.5 0 0 1 2.5,16.5 V 7.5 A 2.5,2.5 0 0 1 5,5 Z M 10,9.5 V 14.5 L 14.5,12 Z";
        public const string Glow = "M 12,3 V 5 M 12,19 V 21 M 3,12 H 5 M 19,12 H 21 M 5.6,5.6 L 7,7 M 17,17 L 18.4,18.4 M 5.6,18.4 L 7,17 M 17,7 L 18.4,5.6 M 8,12 A 4,4 0 1 0 16,12 A 4,4 0 1 0 8,12 Z";
        public const string Az = "M 3.5,10.5 A 7,7 0 1 0 17.5,10.5 A 7,7 0 1 0 3.5,10.5 Z M 15.5,15.5 L 21,21 M 10.5,7.5 V 13.5 M 7.5,10.5 H 13.5";
        public const string Sm = "M 4,4 H 20 A 1.5,1.5 0 0 1 21.5,5.5 V 16 A 1.5,1.5 0 0 1 20,17.5 H 4 A 1.5,1.5 0 0 1 2.5,16 V 5.5 A 1.5,1.5 0 0 1 4,4 Z M 8,13.5 H 16 M 9,21 H 15";
        public const string Mic = "M 9,6 A 3,3 0 0 1 15,6 V 11 A 3,3 0 0 1 9,11 Z M 5.5,10.5 A 6.5,6.5 0 0 0 18.5,10.5 M 12,17 V 21";
        public const string Focus = "M 12,2.5 L 19.5,5.5 V 11 C 19.5,15.6 16.4,19.3 12,21.5 C 7.6,19.3 4.5,15.6 4.5,11 V 5.5 Z M 8.8,11.6 L 11,13.8 L 15.4,9.4";
        public const string Sound = "M 3.5,9 H 7.5 L 12.5,4.5 V 19.5 L 7.5,15 H 3.5 Z M 15.5,9.5 A 3.5,3.5 0 0 1 15.5,14.5 M 18,6.5 A 7.5,7.5 0 0 1 18,17.5";
        public const string Tabs = "M 3,9 V 6.5 A 1.5,1.5 0 0 1 4.5,5 H 9.5 A 1.5,1.5 0 0 1 11,6.5 V 9 M 11,9 V 6.5 A 1.5,1.5 0 0 1 12.5,5 H 17.5 A 1.5,1.5 0 0 1 19,6.5 V 9 M 3,9 H 21 V 18.5 A 1.5,1.5 0 0 1 19.5,20 H 4.5 A 1.5,1.5 0 0 1 3,18.5 Z";
        public const string Game = "M 13.5,2.5 L 5,13.5 H 11.5 L 10.5,21.5 L 19,10.5 H 12.5 Z";
        public const string Profiles = "M 12,3 L 21,7.5 L 12,12 L 3,7.5 Z M 3,12 L 12,16.5 L 21,12 M 3,16.5 L 12,21 L 21,16.5";

        static readonly Dictionary<string, Geometry> cache = new Dictionary<string, Geometry>();
        public static Geometry Get(string data)
        {
            if (string.IsNullOrEmpty(data)) return Geometry.Empty;
            Geometry g;
            if (!cache.TryGetValue(data, out g)) { g = Geometry.Parse(data); g.Freeze(); cache[data] = g; }
            return g;
        }
    }

    // The toolkit's Tonal icons (OysterGlyphs, at the end of this file) as WPF images for the sidebar, page
    // titles, tool cards and tray panel. Registered as resources "Icon.<id>"; Sound Mixer's lines follow
    // light and dark.
    static class TonalIcons
    {
        public static readonly string[] Ids = { "alltools", "leanback", "mediatabjump", "autozoom", "startupminimizer", "focusguard",
            "soundmixer", "windowtabs", "gamemode", "profiles", "appearance", "about", "help", "mic", "micon", "micoff", "mouse", "glow", "oyster",
            "privacy", "location", "locationoff", "camera", "cameraoff", "defender", "defenderoff" };

        static readonly Dictionary<string, string> byGlyph = new Dictionary<string, string>
        {
            { Glyphs.Home, "alltools" }, { Glyphs.Lean, "leanback" }, { Glyphs.Mouse, "mouse" }, { Glyphs.Mtj, "mediatabjump" },
            { Glyphs.Glow, "glow" }, { Glyphs.Az, "autozoom" }, { Glyphs.Sm, "startupminimizer" }, { Glyphs.Mic, "mic" },
            { Glyphs.Focus, "focusguard" }, { Glyphs.Sound, "soundmixer" }, { Glyphs.Tabs, "windowtabs" }, { Glyphs.Game, "gamemode" },
            { Glyphs.Profiles, "profiles" }
        };

        // Puts every icon into the app's resources; call again when light or dark changes.
        public static void Register(ResourceDictionary res)
        {
            foreach (var id in Ids) { res["Icon." + id] = Build(id, Theme.Dark); res["IconGrey." + id] = Build(id, Theme.Dark, true); }
        }

        // The same icon in greys, for a switch that's off.
        public static ImageSource Grey(string id)
        {
            if (id == null) return null;
            var app = Application.Current;
            return (app == null ? null : app.TryFindResource("IconGrey." + id) as ImageSource) ?? Build(id, Theme.Dark, true);
        }

        public static ImageSource ForId(string id)
        {
            if (id == null) return null;
            var app = Application.Current;
            return (app == null ? null : app.TryFindResource("Icon." + id) as ImageSource) ?? Build(id, Theme.Dark);
        }

        // The icon for one of the outline glyphs in Glyphs, or null.
        public static ImageSource ForGlyph(string data)
        {
            string id;
            if (data == null || !byGlyph.TryGetValue(data, out id)) return null;
            var app = Application.Current;
            return (app == null ? null : app.TryFindResource("Icon." + id) as ImageSource) ?? Build(id, Theme.Dark);
        }

        static Brush Solid(SD.Color c) { var b = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)); b.Freeze(); return b; }

        public static ImageSource Build(string id, bool dark) { return Build(id, dark, false); }

        public static ImageSource Build(string id, bool dark, bool grey)
        {
            var group = new DrawingGroup();
            // A clear 24 x 24 square, so every icon keeps the same size and position.
            group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
            var t = grey ? OysterGlyphs.Tones(dark ? SD.Color.FromArgb(255, 0x8A, 0x8D, 0x99) : SD.Color.FromArgb(255, 0x9A, 0x9D, 0xA8)) : OysterGlyphs.Tones(id);
            if (id == "soundmixer")
            {
                // The slider and speaker, from OysterGlyphs.MixerShape (the same numbers as the tray icon), at about 60%.
                var m = OysterGlyphs.MixerShape;
                var ink = new SolidColorBrush(grey ? Color.FromRgb(t[1].R, t[1].G, t[1].B) : dark ? Colors.White : Color.FromRgb(0x1B, 0x1B, 0x21));
                ink.Freeze();
                var green = Solid(dark ? t[1] : t[2]);
                double x0 = m[0], x1 = m[1], lw = m[2], ty = m[3], by = m[4], kr = m[5], gap = m[6], sx = m[7];
                double kx = x0 + kr + 0.6 * (x1 - x0 - 2 * kr), mouth = sx + m[8] + m[10];
                var line = new Pen(ink, lw) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                foreach (var seg in new[] { new[] { x0, kx - kr - gap, ty }, new[] { kx + kr + gap, x1, ty }, new[] { x0, sx - 1.4, by } })
                    if (seg[1] - seg[0] > lw)
                        group.Children.Add(new GeometryDrawing(null, line, new LineGeometry(new Point(seg[0] + lw / 2, seg[2]), new Point(seg[1] - lw / 2, seg[2]))));
                group.Children.Add(new GeometryDrawing(green, null, new EllipseGeometry(new Point(kx, ty), kr, kr)));
                var cone = new PathFigure { StartPoint = new Point(sx, by - m[9] / 2), IsClosed = true };
                cone.Segments.Add(new PolyLineSegment(new[] { new Point(sx + m[8], by - m[9] / 2), new Point(mouth, by - m[11] / 2),
                    new Point(mouth, by + m[11] / 2), new Point(sx + m[8], by + m[9] / 2), new Point(sx, by + m[9] / 2) }, true));
                group.Children.Add(new GeometryDrawing(green, null, new PathGeometry(new[] { cone })));
                var wave = new Pen(green, m[12]) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                for (int i = 13; i <= 14; i++)
                {
                    double r = m[i] - m[12] / 2, a = 48 * Math.PI / 180, wx = mouth - 0.6;
                    var arc = new PathFigure { StartPoint = new Point(wx + r * Math.Cos(a), by - r * Math.Sin(a)), IsClosed = false, IsFilled = false };
                    arc.Segments.Add(new ArcSegment(new Point(wx + r * Math.Cos(a), by + r * Math.Sin(a)), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
                    group.Children.Add(new GeometryDrawing(null, wave, new PathGeometry(new[] { arc })));
                }
            }
            else
                foreach (var part in OysterGlyphs.PartsOf(id))
                {
                    char role = part[0];
                    string data = part.Substring(2);
                    var c = role == 'w' ? SD.Color.White : role == 'a' ? t[3] : role == 'l' ? t[0] : role == 'm' ? t[1] : t[2];
                    var n = new List<double>();
                    foreach (Match m in Regex.Matches(data, @"-?(\d+\.?\d*|\.\d+)")) n.Add(double.Parse(m.Value, CultureInfo.InvariantCulture));
                    if (role == 'p') { AddPearl(group, n[0], n[1], n[2], c); continue; }
                    if (data[0] == 'O')
                        group.Children.Add(new GeometryDrawing(Solid(c), null, new EllipseGeometry(new Point(n[0], n[1]), n[2], n[2])));
                    else if (data[0] == 'P')
                    {
                        var fig = new PathFigure { StartPoint = new Point(n[0], n[1]), IsClosed = false, IsFilled = false };
                        for (int i = 2; i + 1 < n.Count - 1; i += 2) fig.Segments.Add(new LineSegment(new Point(n[i], n[i + 1]), true));
                        var pen = new Pen(Solid(c), n[n.Count - 1]) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                        group.Children.Add(new GeometryDrawing(null, pen, new PathGeometry(new[] { fig })));
                    }
                    else
                        group.Children.Add(new GeometryDrawing(Solid(c), null, Geometry.Parse(data)));
                }
            var img = new DrawingImage(group);
            img.Freeze();
            return img;
        }

        // The oyster's pearl, shiny: the same light and glint as OysterGlyphs.Pearl (numbers from scripts/icons.py).
        static void AddPearl(DrawingGroup group, double cx, double cy, double r, SD.Color c)
        {
            var t = OysterGlyphs.PearlTones(c);
            var focus = new Point(cx - 0.38 * r, cy - 0.42 * r);
            var light = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = focus, GradientOrigin = focus, RadiusX = 1.6 * r, RadiusY = 1.6 * r };
            light.GradientStops.Add(new GradientStop(Color.FromRgb(t[0].R, t[0].G, t[0].B), 0));
            light.GradientStops.Add(new GradientStop(Color.FromRgb(t[1].R, t[1].G, t[1].B), 0.4));
            light.GradientStops.Add(new GradientStop(Color.FromRgb(t[2].R, t[2].G, t[2].B), 1));
            light.Freeze();
            group.Children.Add(new GeometryDrawing(light, null, new EllipseGeometry(new Point(cx, cy), r, r)));
            var glint = new RadialGradientBrush();
            glint.GradientStops.Add(new GradientStop(Colors.White, 0.45));
            glint.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
            glint.Freeze();
            var gc = new Point(cx - 0.38 * r, cy - 0.38 * r);
            var shape = new EllipseGeometry(gc, 0.42 * r * 1.12, 0.3 * r * 1.12) { Transform = new RotateTransform(-38, gc.X, gc.Y) };
            shape.Freeze();
            group.Children.Add(new GeometryDrawing(glint, null, shape));
        }
    }

    class ToolCard : Obs
    {
        public string Id, NameText, MonoText, BlurbText, BadgeText;
        public Brush TileBrush;
        public string GlyphData;
        public Func<bool> GetInstalled, GetOn, GetRunning;
        public Action<bool> SetOn;
        // Sound Mixer is always on: no On/Off switch, not stopped by Pause, not counted in "N of M tools are on".
        public bool AlwaysOn;
        public bool CanSwitch { get { return Installed && SetOn != null && !AlwaysOn; } }
        public string Name { get { return NameText; } }
        public string Mono { get { return MonoText; } }
        public Brush Tile { get { return TileBrush; } }
        public Geometry Glyph { get { return Glyphs.Get(GlyphData); } }
        public ImageSource Icon { get { return TonalIcons.ForGlyph(GlyphData); } }
        public string Blurb { get { return BlurbText; } }
        public bool Installed { get { return GetInstalled != null && GetInstalled(); } }
        public bool NotInstalled { get { return !Installed; } }
        public string Badge { get { return BadgeText ?? "Not installed"; } }
        public double CardOpacity { get { return Installed ? 1.0 : 0.72; } }
        public ICommand Open { get; set; }
        // A tool that lives inside another tool's page (Media Tab Jump inside Sound Mixer's): no card on All tools, not counted.
        public Func<bool> GetFolded;
        public bool Folded { get { return GetFolded != null && GetFolded(); } }
        public bool Shown { get { return !Folded; } }

        // Install button for a tool that isn't on this PC: runs the toolkit installer for just this tool.
        public ICommand Install { get { return new Cmd(delegate { Updater.InstallTool(Id, NameText); }); } }
        public bool Installing { get { return Updater.InstallingId == Id; } }
        public string InstallText { get { return Installing ? "Installing\u2026" : "Install"; } }
        public string InstallName { get { return "Install " + NameText; } }
        public bool CanInstall { get { return !Shell.Demo && Updater.State != "checking" && Updater.State != "updating"; } }

        public string Status
        {
            get
            {
                if (GetInstalled == null) return "Coming soon";
                if (!Installed) return Installing ? "Installing\u2026" : "Not installed";
                if (AlwaysOn) return GetRunning() ? "Always on" : "Starting\u2026";
                if (Shell.Paused) return "Paused";
                if (!GetOn()) return "Off";
                return GetRunning() ? "On" : "On, starting\u2026";
            }
        }

        public Brush StatusBrush
        {
            get
            {
                if (!Installed || (!AlwaysOn && (Shell.Paused || !GetOn()))) return (Brush)Application.Current.Resources["Off"];
                return (Brush)Application.Current.Resources[GetRunning() ? "Good" : "Warn"];
            }
        }

        public bool IsOn
        {
            get { return Installed && (AlwaysOn || (GetOn() && !Shell.Paused)); }
            set { if (Installed && SetOn != null && !AlwaysOn) SetOn(value); RaiseAll(); }
        }
    }

    // ------------------------------------------------------------------ Leanback Mode page

    class Mapping : Obs
    {
        readonly LeanVm owner;
        public string Button { get; private set; }
        public int Set { get; private set; } // 1 = normal, 2 = while the layer button is held
        public Mapping(LeanVm owner, string button, int set) { this.owner = owner; Button = button; Set = set; Cycle = new Cmd(Pick); }
        public string Action { get { return owner.ActionLabel(Button, Set); } }
        public bool Recording { get { return owner.RecordingFor == this; } }
        public bool Locked { get { return Set == 2 && owner.LayerButton == Button; } }
        public bool Editable { get { return !Locked; } }
        public string Aria { get { return Button + " button" + (Set == 2 ? " while holding " + owner.LayerButton : "") + ": " + Action + ". Change"; } }
        public ICommand Cycle { get; private set; }
        public void Refresh() { RaiseAll(); }

        void Pick()
        {
            if (Locked) return;
            if (Recording) { owner.StopRecording(); return; }
            var menu = new ContextMenu();
            string current = owner.ActionId(Button, Set);
            bool isCombo = current != null && current.StartsWith("combo:");
            if (isCombo)
            {
                var mine = new MenuItem();
                mine.Header = MouseLayout.Label(current);
                mine.IsCheckable = true;
                mine.IsChecked = true;
                menu.Items.Add(mine);
            }
            var record = new MenuItem();
            record.Header = "Record a key combo\u2026";
            record.Click += delegate { owner.StartRecording(this); };
            menu.Items.Add(record);
            if (current != null && current.StartsWith("app:"))
            {
                var mineApp = new MenuItem();
                mineApp.Header = MouseLayout.Label(current);
                mineApp.IsCheckable = true;
                mineApp.IsChecked = true;
                menu.Items.Insert(0, mineApp);
            }
            foreach (var sug in LeanVm.SuggestedApps())
            {
                if (current == "app:" + sug) continue;
                var item = new MenuItem();
                item.Header = "Open " + MouseLayout.AppName(sug);
                string id = "app:" + sug;
                item.Click += delegate { owner.SetAction(Button, Set, id); };
                menu.Items.Add(item);
            }
            var openApp = new MenuItem();
            openApp.Header = "Open an app\u2026";
            openApp.Click += delegate { owner.PickApp(Button, Set); };
            menu.Items.Add(openApp);
            menu.Items.Add(new Separator());
            foreach (var a in MouseLayout.Actions)
            {
                var item = new MenuItem();
                item.Header = a.Label;
                item.IsCheckable = true;
                item.IsChecked = a.Id == current;
                string id = a.Id;
                item.Click += delegate { owner.SetAction(Button, Set, id); };
                menu.Items.Add(item);
            }
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }
    }

    // One spot of Leanback Mode's quick menu, as the editor's small dial draws it (300 x 300, clockwise from the top).
    class MenuSpot : Obs
    {
        public const double Box = 300, Outer = 140, Inner = 62, DiscRadius = 17; // DiscRadius: the icon's box, half its size
        public int Index { get; private set; }
        public string Label { get; private set; }
        public string Glyph { get; private set; }
        public Brush Tint { get; private set; }
        readonly Color tint;
        // The icon: the spot's color (deepened on the light theme), or white / near-black on the filled chosen spot.
        public Brush GlyphBrush { get { return Freeze(new SolidColorBrush(IsSelected ? OnTint(tint) : Theme.Dark ? tint : Deep(tint, WedgeColor()))); } }

        // The wedge's own fill (the theme's Soft, which takes some of the accent), so the icon is checked against it.
        static Color WedgeColor()
        {
            var b = Application.Current != null ? Application.Current.TryFindResource("Soft") as SolidColorBrush : null;
            return b != null ? b.Color : Colors.White;
        }
        public Geometry Wedge { get; private set; }
        public Thickness DiscAt { get; private set; }
        public bool IsSelected { get; private set; }
        public ICommand Select { get; private set; }
        public string Aria { get { return "Spot " + (Index + 1) + ": " + Label; } }

        public MenuSpot(int index, int count, string label, string glyph, Color tint, bool selected, Action<int> select)
        {
            Index = index; Label = label; Glyph = glyph; IsSelected = selected;
            Tint = Freeze(new SolidColorBrush(tint));
            this.tint = tint;
            double step = 360.0 / count, gap = 1.6, c = Box / 2;
            double a0 = -90 + index * step - step / 2 + gap / 2, a1 = a0 + step - gap;
            Wedge = MakeWedge(c, c, Outer, Inner, a0, a1);
            double mid = (-90 + index * step) * Math.PI / 180, rad = (Outer + Inner) / 2;
            DiscAt = new Thickness(c + Math.Cos(mid) * rad - DiscRadius, c + Math.Sin(mid) * rad - DiscRadius, 0, 0);
            Select = new Cmd(delegate { select(Index); });
        }

        static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

        // Same as Leanback Mode's quick menu (QuickMenu.OnTint and Deep there).
        static double Lin(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        static double Lum(Color c) { return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B); }
        static Color OnTint(Color c)
        {
            double l = Lum(c);
            return 1.05 / (l + 0.05) >= (l + 0.05) / (Lum(Color.FromRgb(27, 27, 33)) + 0.05) ? Colors.White : Color.FromRgb(27, 27, 33);
        }
        // Darkened until it stands out from the wedge behind it (3:1, with a little to spare).
        static Color Deep(Color c, Color behind)
        {
            double lb = Lum(behind);
            for (int i = 0; i < 16 && (lb + 0.05) / (Lum(c) + 0.05) < 3.3; i++) c = Color.FromRgb((byte)(c.R * 0.9), (byte)(c.G * 0.9), (byte)(c.B * 0.9));
            return c;
        }

        static Geometry MakeWedge(double cx, double cy, double R, double r, double a0, double a1)
        {
            Func<double, double, Point> at = delegate(double rad, double deg) { double t = deg * Math.PI / 180; return new Point(cx + rad * Math.Cos(t), cy + rad * Math.Sin(t)); };
            bool large = a1 - a0 > 180;
            var f = new PathFigure { StartPoint = at(R, a0), IsClosed = true };
            f.Segments.Add(new ArcSegment(at(R, a1), new Size(R, R), 0, large, SweepDirection.Clockwise, true));
            f.Segments.Add(new LineSegment(at(r, a1), true));
            f.Segments.Add(new ArcSegment(at(r, a0), new Size(r, r), 0, large, SweepDirection.Counterclockwise, true));
            var g = new PathGeometry();
            g.Figures.Add(f);
            g.Freeze();
            return g;
        }
    }

    // An icon or a color you can pick for a quick menu spot.
    class SpotChoice : Obs
    {
        public string Key { get; private set; }
        public string Glyph { get; private set; }
        public Brush Swatch { get; private set; }
        public string Aria { get; private set; }
        readonly Action<string> pick;
        bool on;
        public SpotChoice(string key, string glyph, Brush swatch, string aria, Action<string> pick) { Key = key; Glyph = glyph; Swatch = swatch; Aria = aria; this.pick = pick; }
        public bool IsOn
        {
            get { return on; }
            set { if (value && !on) pick(Key); else Raise("IsOn"); } // clicking the chosen one keeps it chosen
        }
        public void Mark(bool value) { on = value; Raise("IsOn"); }
    }

    class Device : Obs
    {
        public string Name { get; set; }
        public string Meta { get; set; }
        public string ActionText { get; set; }
        public ICommand Act { get; set; }
        public bool HasAction { get { return Act != null; } }
    }

    class LeanVm : Obs
    {
        readonly Shell shell;
        Dictionary<string, string> cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> pending = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly Debounce saveCfg, saveLayout;
        MouseLayout layout = new MouseLayout();
        bool capturing;

        public ObservableCollection<Mapping> Mappings { get; private set; }
        public ObservableCollection<Mapping> LayerMappings { get; private set; }
        public ObservableCollection<Device> Devices { get; private set; }
        public ObservableCollection<ScreenChip> ScreenChips { get; private set; }
        public ICommand ToggleTv { get; private set; }
        public ICommand ChangeHotkey { get; private set; }

        public LeanVm(Shell shell)
        {
            this.shell = shell;
            saveCfg = new Debounce(350, FlushCfg);
            saveLayout = new Debounce(900, FlushLayout);
            Mappings = new ObservableCollection<Mapping>();
            LayerMappings = new ObservableCollection<Mapping>();
            ShowButtons(PadButtons.Extras);
            PadButtons.Detect(delegate { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { ShowButtons(PadButtons.Extras); })); });
            Devices = new ObservableCollection<Device>();
            ScreenChips = new ObservableCollection<ScreenChip>();
            SoundChips = new ObservableCollection<ScreenChip>();
            InitMenuEditor();
            ToggleTv = new Cmd(shell.ToggleTv);
            ChangeHotkey = new Cmd(delegate { Capturing = !Capturing; });
            PickOpenApp = new Cmd(ShowOpenAppMenu);
        }

        // Rows for every button the controller has: the standard ones plus any extras it reports (paddles, misc, touchpad).
        void ShowButtons(ICollection<string> extras)
        {
            var want = new List<string>();
            lock (extras)
                foreach (var b in MouseLayout.Buttons)
                    if (Array.IndexOf(MouseLayout.ExtraButtons, b[0]) < 0 || extras.Contains(b[0])) want.Add(b[0]);
            if (Mappings.Count == want.Count) return;
            Mappings.Clear(); LayerMappings.Clear();
            foreach (var b in want) { Mappings.Add(new Mapping(this, b, 1)); LayerMappings.Add(new Mapping(this, b, 2)); }
        }

        Snap S { get { return shell.State; } }

        public void LoadSettings()
        {
            cfg = Shell.Demo ? Ini.Pairs("TvScale", "175", "NormalScale", "125", "TvPointerSize", "64", "Hotkey", "Ctrl+Alt+T", "Mode", "Auto", "Screen", "LG TV SSCR2")
                             : Ini.Read(P.LeanSettings);
            foreach (var kv in pending) cfg[kv.Key] = kv.Value; // keep edits that haven't been written yet
            RebuildScreens();
            RebuildSound();
            RebuildMenuSpots();
            RaiseAll();
        }

        public void LoadLayout(string path)
        {
            layout = MouseLayout.Load(path ?? Amx.Profile);
            if (!Shell.Demo) NewDefaultsOnce();
            RefreshMappings();
            RaiseAll();
        }

        // Leanback 1.27 / toolkit 2.10: volume and window switching (hold LT) is on, and Select is Alt+Tab, for
        // everyone once, also with a layout kept from before (Max found the layer off on his PC). Afterwards both
        // stay however you set them.
        void NewDefaultsOnce()
        {
            try
            {
                if (!layout.Found || Ini.Get(Ini.Read(P.Settings), "LeanbackDefaults", "") == "1.27") return;
                string what = UpgradeLayout();
                Ini.Update(P.Settings, Ini.Pairs("LeanbackDefaults", "1.27"));
                if (what.Length > 0) Log.Write("Leanback controller layout: " + what);
            }
            catch (Exception ex) { Log.Write("couldn't update the controller layout: " + ex.Message); }
        }

        // Turns the layer on and puts Alt+Tab on Select (where it still had the old default, Refresh). Says what changed.
        public string UpgradeLayout()
        {
            var done = new List<string>();
            if (!layout.Found) return "";
            if (layout.LayerButton == null)
            {
                SetLayerButton(C("LayerButton", "LT"));
                if (layout.LayerButton != null) done.Add("volume and window switching on (hold " + layout.LayerButton + ")");
            }
            string sel;
            if (layout.Map.TryGetValue("Select", out sel) && sel == "refresh")
            {
                layout.Map["Select"] = "alttab";
                done.Add("Select is Alt+Tab");
            }
            if (layout.HasSet2 && layout.Map2.TryGetValue("Select", out sel) && sel == "refresh") layout.Map2["Select"] = "alttab";
            if (done.Count > 0) { saveLayout.Kick(); RefreshMappings(); RaiseAll(); }
            return string.Join(", ", done);
        }

        public void StatusChanged()
        {
            RebuildDevices();
            RebuildSound();
            RaiseAll();
        }

        // ---- which screen

        public void ScreensChanged() { RebuildScreens(); RaiseAll(); }

        string ScreenName { get { return C("Screen", Screens.Main); } }

        void RebuildScreens()
        {
            var list = shell.ScreenList;
            string cur = ScreenName;
            var want = new List<ScreenChip>();
            Action<ScreenChip> pick = delegate(ScreenChip c) { Put("Screen", c.Key); };
            var main = Screens.Find(list, Screens.Main);
            want.Add(new ScreenChip("LbScreen", Screens.Main, "Main display", main != null ? main.Name : "", false, pick));
            foreach (var sc in list) if (!sc.Primary) want.Add(new ScreenChip("LbScreen", sc.Name, sc.Name, ScreenChip.Describe(sc), false, pick));
            if (!Screens.IsMain(cur) && Screens.Find(list, cur) == null) want.Add(new ScreenChip("LbScreen", cur, cur, "Not connected", true, pick));
            bool same = want.Count == ScreenChips.Count;
            for (int i = 0; same && i < want.Count; i++) same = want[i].Key == ScreenChips[i].Key && want[i].Sub == ScreenChips[i].Sub;
            if (!same) { ScreenChips.Clear(); foreach (var c in want) ScreenChips.Add(c); }
            foreach (var c in ScreenChips) c.Mark(Screens.IsMain(cur) ? Screens.IsMain(c.Key) : c.Key.Equals(cur, StringComparison.OrdinalIgnoreCase));
        }

        public bool MultiScreen { get { return shell.ScreenList.Count > 1 || !Screens.IsMain(ScreenName); } }

        bool ScreenOff { get { return !Screens.IsMain(ScreenName) && Screens.Find(shell.ScreenList, ScreenName) == null; } }

        public string ScreenHint
        {
            get
            {
                if (ScreenOff) return ScreenName + " isn't connected right now (a TV that's switched off usually isn't). Leanback mode uses it as soon as it's back, and leaves your other screens alone meanwhile.";
                return "The screen that gets bigger. Your other screens stay as they are.";
            }
        }

        public bool MovePointer
        {
            get { return Ini.Bool(cfg, "MovePointerToScreen", true); }
            set { Put("MovePointerToScreen", value ? "true" : "false"); }
        }

        public string DeskHint { get { return MultiScreen ? "Normal scaling of the Leanback screen." : "Your normal Windows scaling."; } }

        public void Flush() { saveCfg.Flush(); saveLayout.Flush(); }

        string C(string key, string fallback) { return Ini.Get(cfg, key, fallback); }

        void Put(string key, string value, [CallerMemberName] string prop = null)
        {
            if (C(key, null) == value) return;
            cfg[key] = value;
            pending[key] = value;
            saveCfg.Kick();
            RaiseAll();
        }

        void FlushCfg()
        {
            if (pending.Count == 0) return;
            var copy = new Dictionary<string, string>(pending, StringComparer.OrdinalIgnoreCase);
            pending.Clear();
            if (!Leanback.Installed && !Shell.Demo) return;
            Ini.Update(P.LeanSettings, copy);
            shell.NoteOwnWrite(P.LeanSettings);
        }

        void FlushLayout()
        {
            if (!layout.Save()) return;
            // AntiMicroX reads the layout when it starts, so restart it (unless it's paused for a game or turned off).
            if (Shell.Demo || !S.AmxRunning) return;
            Procs.Background(delegate { Amx.Stop(); Thread.Sleep(250); Amx.Start(); }, null);
        }

        // ---- hero

        public bool Running { get { return S.LeanInstalled; } }
        bool Tv { get { return S.Tv; } }

        public Brush HeroBrush { get { return Theme.ForWhite(HeroBase, Theme.HeroContrast); } }
        Brush HeroBase
        {
            get
            {
                if (!S.LeanRunning) return Theme.Gradient(Theme.Parse("#5B6472", Colors.Gray), Theme.Parse("#2A2F3A", Colors.Black));
                return Tv ? Theme.Gradient(Theme.Accent, Theme.Parse("#22183F", Colors.Black))
                          : Theme.Gradient(Theme.Parse("#3A4256", Colors.Gray), Theme.Parse("#262B38", Colors.Black));
            }
        }

        public Brush ScreenBrush
        {
            get
            {
                return Tv ? Theme.Gradient(Theme.Mix(Theme.Accent, Colors.White, 0.15), Theme.Mix(Theme.Accent, Colors.Black, 0.55))
                          : Theme.Gradient(Theme.Parse("#3B4459", Colors.Gray), Theme.Parse("#1E2230", Colors.Black));
            }
        }

        public double PreviewScale
        {
            get
            {
                if (!Tv) return 1.0;
                double normal = Math.Max(100, Ini.Num(cfg, "NormalScale", 100));
                return Math.Min(1.6, Math.Max(1.15, TvScale / normal));
            }
        }

        public Brush StatusBrush
        {
            get
            {
                if (!S.LeanRunning) return (Brush)Application.Current.Resources["Off"];
                return Tv ? Theme.Brush(Theme.Accent) : Theme.Brush("#16A37B");
            }
        }

        public string StatusText
        {
            get
            {
                if (!S.LeanInstalled) return "Not installed";
                if (Shell.Paused) return "Paused";
                if (!S.LeanRunning) return S.LeanEnabled ? "Starting\u2026" : "Turned off";
                string why = Ini.Get(S.Status, "Why", "");
                string controller = Ini.Get(S.Status, "Controller", "");
                if (Tv && why == "controller asleep") return "Leanback mode \u00B7 controller asleep";
                if (Tv && !Screens.IsMain(ScreenName)) return "Leanback mode \u00B7 on " + ScreenName + (ScreenOff ? " (not connected)" : "");
                if (Tv && controller.Length > 0) return "Leanback mode \u00B7 " + Shell.ShortName(controller);
                return (Tv ? "Leanback mode" : "Desktop mode") + (why == "shortcut" ? " \u00B7 switched by you" : why == "always" ? " \u00B7 always" : "");
            }
        }

        public string CtaText
        {
            get
            {
                if (!S.LeanRunning) return "Start Leanback Mode";
                return Tv ? "Back to desktop" : "Switch to Leanback mode";
            }
        }

        public string HotkeyHint
        {
            get { string k = C("Hotkey", "Ctrl+Alt+T"); return S.LeanRunning && k.Length > 0 ? "or press " + k : ""; }
        }

        public string Problem
        {
            get
            {
                if (!S.LeanInstalled) return ""; // the Install banner at the top of the page says so
                if (!S.AmxInstalled) return "AntiMicroX isn't installed, so the controller can't move the pointer. Run the Leanback Mode installer again.";
                if (!layout.Found) return "The controller layout file wasn't found, so mouse settings and buttons can't be changed here. Run the Leanback Mode installer again.";
                return "";
            }
        }
        public bool HasProblem { get { return Problem.Length > 0; } }

        // ---- when and how

        string Mode { get { return C("Mode", "Auto"); } }
        public bool ModeAuto { get { return string.Equals(Mode, "Auto", StringComparison.OrdinalIgnoreCase); } set { if (value) Put("Mode", "Auto"); } }
        public bool ModeTv { get { return string.Equals(Mode, "TV", StringComparison.OrdinalIgnoreCase); } set { if (value) Put("Mode", "TV"); } }
        public bool ModeDesk { get { return string.Equals(Mode, "Normal", StringComparison.OrdinalIgnoreCase); } set { if (value) Put("Mode", "Normal"); } }

        public bool StayWhenAsleep
        {
            get { return Ini.Bool(cfg, "StayInLeanbackWhenAsleep", true); }
            set { Put("StayInLeanbackWhenAsleep", value ? "true" : "false"); }
        }
        public string AsleepHint
        {
            get
            {
                double m = Ini.Num(cfg, "AsleepAfterIdleMinutes", 5);
                return "If it switches itself off after " + m.ToString("0.#", CultureInfo.InvariantCulture) + " minutes untouched, stay big. Holding its Home button still goes back to desktop.";
            }
        }

        public double TvScale
        {
            get { return Ini.Num(cfg, "TvScale", 150); }
            set { int v = (int)(Math.Round(value / 25.0) * 25); Put("TvScale", v.ToString(CultureInfo.InvariantCulture)); }
        }
        public string ScaleText { get { return TvScale.ToString("0", CultureInfo.InvariantCulture) + "%"; } }
        public string ScaleHint { get { return "Windows offers steps of 25%."; } }

        public double DeskScale
        {
            get { return Ini.Num(cfg, "NormalScale", 100); }
            set { int v = (int)(Math.Round(value / 25.0) * 25); Put("NormalScale", v.ToString(CultureInfo.InvariantCulture)); }
        }
        public string DeskScaleText { get { return DeskScale.ToString("0", CultureInfo.InvariantCulture) + "%"; } }

        public double TvPointer
        {
            get { return Ini.Num(cfg, "TvPointerSize", 48); }
            set { int v = (int)(Math.Round(value / 8.0) * 8); Put("TvPointerSize", v.ToString(CultureInfo.InvariantCulture)); }
        }
        public string PointerText { get { return TvPointer.ToString("0", CultureInfo.InvariantCulture); } }

        public bool TransSmooth { get { return Ini.Bool(cfg, "SmoothTransition", true); } set { if (value) Put("SmoothTransition", "true"); } }
        public bool TransInstant { get { return !TransSmooth; } set { if (value) Put("SmoothTransition", "false"); } }

        // ---- shortcut

        public bool Capturing
        {
            get { return capturing; }
            set
            {
                capturing = value;
                if (value && RecordingFor != null) StopRecording();
                RaiseAll();
            }
        }

        public string[] HotkeyKeys
        {
            get
            {
                if (capturing) return new[] { "\u2026" };
                var parts = C("Hotkey", "Ctrl+Alt+T").Split('+');
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = parts[i].Trim();
                    if (p.Length == 2 && p[0] == 'D' && char.IsDigit(p[1])) p = p.Substring(1);
                    parts[i] = p;
                }
                return parts;
            }
        }
        public string HotkeyNote { get { return capturing ? "Press the new shortcut now. Esc cancels." : "Switches modes from any app."; } }
        public string HotkeyButtonText { get { return capturing ? "Cancel" : "Change"; } }

        // Called by the settings window while Capturing. Returns true if the key was used.
        public bool OfferKey(Key key, ModifierKeys mods)
        {
            if (OfferSpotKeys(key, mods)) return true;
            if (OfferRecording(key, mods)) return true;
            if (!capturing) return false;
            if (key == Key.Escape) { Capturing = false; return true; }
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin || key == Key.System) return true;
            if (mods == ModifierKeys.None) return true; // needs at least one of Ctrl / Alt / Shift / Win
            var parts = new List<string>();
            if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
            if ((mods & ModifierKeys.Windows) != 0) parts.Add("Win");
            parts.Add(((WF.Keys)KeyInterop.VirtualKeyFromKey(key)).ToString());
            capturing = false;
            Put("Hotkey", string.Join("+", parts));
            return true;
        }

        // ---- controller mouse

        void Layout(Action change)
        {
            change();
            saveLayout.Kick();
            RaiseAll();
        }

        // The controller-mouse switch (it used to be a round toggle in the tray panel).
        public bool MouseOn { get { return S.AmxEnabled; } set { shell.SetMouse(value); RaiseAll(); } }
        public bool MouseInstalled { get { return S.AmxInstalled; } }
        public double Speed { get { return layout.Speed; } set { Layout(delegate { layout.Speed = Math.Round(value); }); } }
        public string SpeedText { get { return layout.Speed.ToString("0", CultureInfo.InvariantCulture); } }
        public double Fast { get { return layout.Fast; } set { Layout(delegate { layout.Fast = Math.Round(value, 1); }); } }
        public string FastText { get { return layout.Fast.ToString("0.0", CultureInfo.InvariantCulture) + "\u00D7"; } }
        public double Scroll { get { return layout.Scroll; } set { Layout(delegate { layout.Scroll = Math.Round(value); }); } }
        public string ScrollText { get { return layout.Scroll.ToString("0", CultureInfo.InvariantCulture); } }
        public bool Curve { get { return layout.Curve; } set { Layout(delegate { layout.Curve = value; }); } }
        public bool PauseGames { get { return Ini.Bool(cfg, "PauseMouseInGames", true); } set { Put("PauseMouseInGames", value ? "true" : "false"); } }
        public string PauseForApps
        {
            get { return C("PauseForApps", "yuzu.exe;suyu.exe;sudachi.exe;citron.exe;eden.exe;torzu.exe;Ryujinx*.exe;cemu.exe;Dolphin.exe;retroarch.exe;pcsx2*.exe;rpcs3.exe;duckstation*.exe;PPSSPP*.exe;xemu.exe;xenia*.exe;citra*.exe;lime3ds*.exe;azahar*.exe;melonDS.exe;mGBA.exe;flycast.exe;redream.exe;Vita3K.exe;shadPS4.exe;Project64.exe;snes9x*.exe;Mesen*.exe;ares.exe;bsnes.exe"); }
            set
            {
                var parts = new List<string>();
                foreach (var x in (value ?? "").Split(new[] { ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    if (x.Trim().Length > 0) parts.Add(x.Trim());
                Put("PauseForApps", string.Join(";", parts));
            }
        }
        public bool StepAsideApps { get { return Ini.Bool(cfg, "StepAsideForApps", true); } set { Put("StepAsideForApps", value ? "true" : "false"); } }
        public string ControllerApps
        {
            get { return C("ControllerApps", "Playnite.FullscreenApp.exe;kodi.exe;Steam Big Picture Mode"); }
            set
            {
                var parts = new List<string>();
                foreach (var x in (value ?? "").Split(new[] { ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    if (x.Trim().Length > 0) parts.Add(x.Trim());
                Put("ControllerApps", string.Join(";", parts));
            }
        }

        public string ActionId(string button) { return ActionId(button, 1); }
        public string ActionLabel(string button) { return ActionLabel(button, 1); }

        public string ActionId(string button, int set)
        {
            if (button == layout.LayerButton) return set == 1 ? TapId : "layer";
            if (set == 1 && button == "Home" && HomeViaLeanback && C("HomeTap", "").Trim().Length > 0) return TapToId(C("HomeTap", ""));
            string id;
            return (set == 1 ? layout.Map : layout.Map2).TryGetValue(button, out id) ? id : "none";
        }

        public string ActionLabel(string button, int set)
        {
            if (RecordingFor != null && RecordingFor.Button == button && RecordingFor.Set == set) return "Press keys\u2026 (Esc cancels)";
            string id = ActionId(button, set);
            if (id == "layer") return "Holds this layer";
            string label = MouseLayout.Label(id);
            if (set == 1 && button == "Home" && HomeViaLeanback) return id == "none" ? "Hold: quick menu" : "Tap: " + label + " \u00B7 hold: menu";
            return button == layout.LayerButton ? "Tap: " + label : label;
        }

        public void SetAction(string button, int set, string id)
        {
            if (set == 1 && button == layout.LayerButton) Put("LayerTap", TapText(id));
            else if (set == 1 && button == "Home" && HomeViaLeanback)
            {
                // Leanback Mode does Home's tap itself, so holding Home can open the quick menu without also doing this.
                Put("HomeTap", id == "none" ? "" : TapText(id));
                layout.Map["Home"] = "none";
                saveLayout.Kick();
            }
            else
            {
                (set == 1 ? layout.Map : layout.Map2)[button] = id;
                saveLayout.Kick();
            }
            RefreshMappings();
        }

        void RefreshMappings()
        {
            foreach (var m in Mappings) m.Refresh();
            foreach (var m in LayerMappings) m.Refresh();
        }

        // ---- your own key combos

        public Mapping RecordingFor { get; private set; }

        public void StartRecording(Mapping m)
        {
            Capturing = false;
            RecordingFor = m;
            RefreshMappings();
            RaiseAll();
        }

        public void StopRecording()
        {
            RecordingFor = null;
            RefreshMappings();
            RaiseAll();
        }

        bool OfferRecording(Key key, ModifierKeys mods)
        {
            if (RecordingFor == null) return false;
            if (key == Key.Escape && mods == ModifierKeys.None) { StopRecording(); return true; }
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift || key == Key.System) return true; // wait for the main key
            var codes = new List<long>();
            if ((mods & ModifierKeys.Control) != 0) codes.Add(0x1000021);
            if ((mods & ModifierKeys.Alt) != 0) codes.Add(0x1000023);
            if ((mods & ModifierKeys.Shift) != 0) codes.Add(0x1000020);
            if ((mods & ModifierKeys.Windows) != 0 || key == Key.LWin || key == Key.RWin) codes.Add(0x1000022);
            if (key != Key.LWin && key != Key.RWin)
            {
                var e = QtKeys.ByKey((WF.Keys)KeyInterop.VirtualKeyFromKey(key));
                if (e == null) return true; // a key AntiMicroX can't press: keep listening
                codes.Add(e.Qt);
            }
            var m = RecordingFor;
            RecordingFor = null;
            SetAction(m.Button, m.Set, MouseLayout.IdForKeys(codes));
            RaiseAll();
            return true;
        }

        // ---- hold for more (the controller layer)

        public string LayerButton { get { return layout.LayerButton; } }
        string TapId { get { return TapToId(C("LayerTap", "Space")); } }

        // Leanback Mode presses the layer button's tap itself, so it's kept in its settings as key names ("Ctrl+Shift+T").
        // Apps people often want on a controller button, when they're installed.
        public static List<string> SuggestedApps()
        {
            var list = new List<string>();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string[] candidates =
            {
                Path.Combine(local, @"Playnite\Playnite.FullscreenApp.exe"),
                Path.Combine(pf, @"Playnite\Playnite.FullscreenApp.exe"),
                Path.Combine(pf86, @"Steam\steam.exe"),
                Path.Combine(pf, @"Kodi\kodi.exe")
            };
            foreach (var c in candidates) if (File.Exists(c) && !list.Contains(c)) list.Add(c);
            return list;
        }

        public void PickApp(string button, int set)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = "Choose an app for the " + button + " button";
            dlg.Filter = "Apps (*.exe)|*.exe";
            dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            dlg.DereferenceLinks = true; // picking a shortcut gives the app it points to
            if (dlg.ShowDialog() == true) SetAction(button, set, "app:" + dlg.FileName);
        }

        public static string TapText(string id)
        {
            if (id != null && id.StartsWith("app:")) return "Run:" + id.Substring(4);
            if (id == "left") return "LeftClick";
            if (id == "right") return "RightClick";
            if (id == "middle") return "MiddleClick";
            var names = new List<string>();
            foreach (var c in QtKeys.Sort(MouseLayout.KeysOf(id))) { var e = QtKeys.ByQt(c); if (e != null) names.Add(e.Name); }
            return names.Count > 0 ? string.Join("+", names) : "None";
        }

        public static string TapToId(string tap)
        {
            if (tap != null && tap.Trim().StartsWith("Run:", StringComparison.OrdinalIgnoreCase)) return "app:" + tap.Trim().Substring(4).Trim();
            string t = (tap ?? "").Trim().ToLowerInvariant();
            if (t == "leftclick") return "left";
            if (t == "rightclick") return "right";
            if (t == "middleclick") return "middle";
            var codes = new List<long>();
            foreach (var part in (tap ?? "").Split('+'))
            {
                if (part.Trim().Length == 0 || part.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)) continue;
                var e = QtKeys.ByName(part);
                if (e == null) return "custom";
                codes.Add(e.Qt);
            }
            return MouseLayout.IdForKeys(codes);
        }

        public bool LayerOn
        {
            get { return layout.LayerButton != null; }
            set { SetLayerButton(value ? C("LayerButton", "LT") : null); }
        }

        void SetLayerButton(string button)
        {
            if (!layout.Found || button == layout.LayerButton) return;
            string old = layout.LayerButton;
            string oldTap = TapId;
            if (button != null)
            {
                layout.EnsureSet2();
                string id = ActionId(button, 1);
                Put("LayerTap", TapText(id == "custom" ? "space" : id));
                Put("LayerButton", button);
            }
            layout.LayerButton = button;
            if (old != null)
            {
                // The old layer button goes back to doing its tap, in both layers.
                layout.Map[old] = oldTap;
                layout.Map2[old] = oldTap;
            }
            saveLayout.Kick();
            ShowLayer = ShowLayer && button != null;
            RefreshMappings();
            RaiseAll();
        }

        public bool LayerLT { get { return layout.LayerButton == "LT"; } set { if (value) SetLayerButton("LT"); } }
        public bool LayerRT { get { return layout.LayerButton == "RT"; } set { if (value) SetLayerButton("RT"); } }
        public bool LayerLB { get { return layout.LayerButton == "LB"; } set { if (value) SetLayerButton("LB"); } }
        public bool LayerRB { get { return layout.LayerButton == "RB"; } set { if (value) SetLayerButton("RB"); } }

        public string LayerHint
        {
            get
            {
                string b = layout.LayerButton ?? C("LayerButton", "LT");
                if (!layout.Found) return "Needs the controller layout file. Run the Leanback Mode installer again.";
                if (layout.LayerButton == null) return "Hold " + b + " and tilt the right stick to change the volume or flip through windows.";
                return "Hold " + b + ", then tilt the right stick up or down for volume (the further, the faster) or left and right to flip through windows. Let go to pick one. A quick tap of " + b + " still does " + MouseLayout.Label(TapId) + ".";
            }
        }

        // Only Xbox-style (XInput) controllers report the right stick to Leanback Mode.
        public bool LayerWarn
        {
            get
            {
                if (layout.LayerButton == null) return false;
                string c = Ini.Get(S.Status, "Controller", "");
                if (c.Length == 0) c = Ini.Get(S.Status, "LastController", "");
                return c.Length > 0 && c.IndexOf("XInput", StringComparison.OrdinalIgnoreCase) < 0;
            }
        }

        public double VolumeSpeed
        {
            get { return Ini.Num(cfg, "VolumeSpeed", 50); }
            set { int v = (int)(Math.Round(value / 10.0) * 10); Put("VolumeSpeed", v.ToString(CultureInfo.InvariantCulture)); }
        }
        public string VolumeSpeedText { get { return VolumeSpeed.ToString("0", CultureInfo.InvariantCulture) + "%/s"; } }

        bool showLayer;
        public bool ShowLayer { get { return showLayer; } set { showLayer = value && LayerOn; RaiseAll(); } }
        public bool ShowNormal { get { return !showLayer; } set { if (value) ShowLayer = false; } }
        public string LayerTabText { get { return "Holding " + (layout.LayerButton ?? "LT"); } }
        public string ButtonsHint
        {
            get
            {
                return showLayer ? "What each button does while you hold " + layout.LayerButton + "."
                                 : "Click an action to change it, or record your own key combo.";
            }
        }

        // ---- quick menu (hold Home)

        public bool QuickMenuOn { get { return Ini.Bool(cfg, "QuickMenu", true); } set { Put("QuickMenu", value ? "true" : "false"); RefreshMappings(); } }

        // Leanback Mode reads Home only from Xbox-style controllers; with others the layout keeps doing Home's job.
        bool XInputPad
        {
            get
            {
                string c = Ini.Get(S.Status, "Controller", "");
                if (c.Length == 0) c = Ini.Get(S.Status, "LastController", "");
                return Shell.Demo || c.IndexOf("XInput", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        bool HomeViaLeanback { get { return QuickMenuOn && XInputPad; } }

        public string QuickMenuHint
        {
            get
            {
                string hint = "Hold the Home button for a round menu. Point the left stick and press A.";
                if (!XInputPad) hint += " Needs an Xbox-style controller (most pads have an X-input mode).";
                return hint;
            }
        }

        // Leanback Mode's default (Settings.DefaultMenuItems there). Before Leanback 1.27 Mute was where Controller off is.
        const string DefaultMenuItems = "Mode;Sound;Keyboard;Windows;Sleep;Close;Desktop;ControllerOff";
        public const int MaxSpots = 8, MinSpots = 2;

        // What a spot can do: id, name in settings, what it does, its icon and color unless you pick others.
        // Leanback Mode has the same list (TrayApp.MenuLayout there): keep the icons and colors in step.
        static readonly string[][] SpotActions =
        {
            new[] { "Mode", "Leanback / desktop mode", "Switches between Leanback mode and desktop mode.", "tv", "#4F86FF" },
            new[] { "Sound", "Sound output", "Plays sound on the next output each time you press A.", "sound", "#22C3E6" },
            new[] { "Keyboard", "Touch keyboard", "Opens the touch keyboard for typing with the controller.", "keyboard", "#B07CFF" },
            new[] { "Windows", "Task view", "Shows your open windows to pick one.", "windows", "#7C8CFF" },
            new[] { "Sleep", "Sleep", "Puts the PC to sleep (press A twice).", "sleep", "#98A2B5" },
            new[] { "Close", "Close app", "Closes the app in front (press A twice). The app can still ask to save.", "close", "#FF5E6C" },
            new[] { "Desktop", "Show desktop", "Minimizes everything and shows the desktop.", "home", "#FFB938" },
            new[] { "ControllerOff", "Controller off", "Switches the controller off and goes back to desktop mode.", "power", "#2FC98E" },
            new[] { "Mute", "Mute", "Mutes or unmutes the sound.", "mute", "#FF8A4C" },
            new[] { "Screenshot", "Screenshot", "Saves a screenshot to Pictures > Screenshots.", "camera", "#FF7AC6" },
            new[] { "Lock", "Lock", "Locks the PC.", "lock", "#7C8CFF" }
        };

        // Leanback Mode's icon names (QuickMenu.Icons there) and their Segoe Fluent Icons characters.
        public static readonly string[][] SpotIconList =
        {
            new[] { "tv", "\uE7F4", "TV" }, new[] { "desktop", "\uE770", "Monitor" }, new[] { "sound", "\uE7F5", "Speaker" }, new[] { "mute", "\uE74F", "Muted speaker" },
            new[] { "keyboard", "\uE765", "Keyboard" }, new[] { "windows", "\uE7C4", "Windows" }, new[] { "sleep", "\uE708", "Moon" }, new[] { "power", "\uE7E8", "Power" },
            new[] { "close", "\uE711", "Close" }, new[] { "home", "\uE80F", "Home" }, new[] { "camera", "\uE722", "Camera" }, new[] { "lock", "\uE72E", "Lock" },
            new[] { "apps", "\uE71D", "Apps" }, new[] { "game", "\uE7FC", "Game" }, new[] { "music", "\uE8D6", "Music" }, new[] { "video", "\uE714", "Video" },
            new[] { "globe", "\uE774", "Globe" }, new[] { "settings", "\uE713", "Settings" }, new[] { "star", "\uE734", "Star" }, new[] { "mic", "\uE720", "Microphone" },
            new[] { "folder", "\uE8B7", "Folder" }, new[] { "chat", "\uE8BD", "Chat" }, new[] { "brightness", "\uE706", "Brightness" }, new[] { "search", "\uE721", "Search" }
        };

        static readonly string[][] SpotColorList =
        {
            new[] { "#4F86FF", "Blue" }, new[] { "#22C3E6", "Cyan" }, new[] { "#2FC98E", "Green" }, new[] { "#A3D93B", "Lime" },
            new[] { "#FFB938", "Yellow" }, new[] { "#FF8A4C", "Orange" }, new[] { "#FF5E6C", "Red" }, new[] { "#FF7AC6", "Pink" },
            new[] { "#B07CFF", "Purple" }, new[] { "#7C8CFF", "Indigo" }, new[] { "#98A2B5", "Gray" }
        };

        class SpotEntry
        {
            public string Id = "", Icon = "", Color = "";
            public static SpotEntry Parse(string raw)
            {
                var p = raw.Split('|');
                var e = new SpotEntry { Id = p[0].Trim() };
                if (p.Length > 1) e.Icon = p[1].Trim();
                if (p.Length > 2) e.Color = p[2].Trim();
                return e;
            }
            public override string ToString()
            {
                if (Color.Length > 0) return Id + "|" + Icon + "|" + Color;
                if (Icon.Length > 0) return Id + "|" + Icon;
                return Id;
            }
        }

        static string[] ActionFor(string id)
        {
            foreach (var a in SpotActions) if (a[0].Equals(id, StringComparison.OrdinalIgnoreCase)) return a;
            return null;
        }

        static string DefaultIcon(string id)
        {
            var a = ActionFor(id);
            if (a != null) return a[3];
            return id.StartsWith("Keys:", StringComparison.OrdinalIgnoreCase) ? "keyboard" : "apps";
        }

        static string DefaultColor(string id)
        {
            var a = ActionFor(id);
            if (a != null) return a[4];
            return id.StartsWith("Keys:", StringComparison.OrdinalIgnoreCase) ? "#FF8A4C" : "#A3D93B";
        }

        static string SpotName(string id)
        {
            var a = ActionFor(id);
            if (a != null) return a[1];
            if (id.StartsWith("Run:", StringComparison.OrdinalIgnoreCase)) return "Open " + MouseLayout.AppName(id.Substring(4).Trim());
            if (id.StartsWith("Keys:", StringComparison.OrdinalIgnoreCase)) return "Press " + id.Substring(5).Trim();
            return id;
        }

        static string SpotShortName(string id)
        {
            var a = ActionFor(id);
            if (a != null) return a[0] == "Mode" ? "Leanback / desktop" : a[1];
            if (id.StartsWith("Run:", StringComparison.OrdinalIgnoreCase)) return MouseLayout.AppName(id.Substring(4).Trim());
            if (id.StartsWith("Keys:", StringComparison.OrdinalIgnoreCase)) return id.Substring(5).Trim();
            return id;
        }

        static Color SpotColor(string hex)
        {
            try { var c = (Color)ColorConverter.ConvertFromString(hex); return Color.FromRgb(c.R, c.G, c.B); } catch { return Color.FromRgb(0x4F, 0x86, 0xFF); }
        }

        static string GlyphOf(string icon)
        {
            foreach (var i in SpotIconList) if (i[0].Equals(icon, StringComparison.OrdinalIgnoreCase)) return i[1];
            return "\uE71D";
        }

        List<SpotEntry> Spots()
        {
            var list = new List<SpotEntry>();
            foreach (var raw in C("QuickMenuItems", DefaultMenuItems).Split(';'))
            {
                var e = SpotEntry.Parse(raw);
                if (e.Id.Length == 0) continue;
                bool known = ActionFor(e.Id) != null || (e.Id.StartsWith("Run:", StringComparison.OrdinalIgnoreCase) && e.Id.Length > 4) ||
                             (e.Id.StartsWith("Keys:", StringComparison.OrdinalIgnoreCase) && e.Id.Length > 5);
                if (known) list.Add(e);
                if (list.Count == MaxSpots) break;
            }
            if (list.Count == 0) foreach (var raw in DefaultMenuItems.Split(';')) list.Add(SpotEntry.Parse(raw));
            return list;
        }

        void SaveSpots(List<SpotEntry> list)
        {
            var parts = new List<string>();
            foreach (var e in list) parts.Add(e.ToString());
            Put("QuickMenuItems", string.Join(";", parts), "MenuSpots");
            RebuildMenuSpots();
        }

        int spot;
        bool recordingSpot;

        public ObservableCollection<MenuSpot> MenuSpots { get; private set; }
        public ObservableCollection<SpotChoice> SpotIcons { get; private set; }
        public ObservableCollection<SpotChoice> SpotColors { get; private set; }
        public ICommand PickSpotAction { get; private set; }
        public ICommand MoveSpotLeft { get; private set; }
        public ICommand MoveSpotRight { get; private set; }
        public ICommand RemoveSpot { get; private set; }
        public ICommand AddSpot { get; private set; }
        public ICommand ResetMenu { get; private set; }

        void InitMenuEditor()
        {
            MenuSpots = new ObservableCollection<MenuSpot>();
            SpotIcons = new ObservableCollection<SpotChoice>();
            SpotColors = new ObservableCollection<SpotChoice>();
            foreach (var i in SpotIconList) SpotIcons.Add(new SpotChoice(i[0], i[1], null, i[2] + " icon", SetSpotIcon));
            foreach (var c in SpotColorList)
            {
                var b = new SolidColorBrush(SpotColor(c[0]));
                b.Freeze();
                SpotColors.Add(new SpotChoice(c[0], null, b, c[1], SetSpotColor));
            }
            PickSpotAction = new Cmd(ShowSpotActionMenu);
            MoveSpotLeft = new Cmd(delegate { MoveSpot(-1); });
            MoveSpotRight = new Cmd(delegate { MoveSpot(1); });
            RemoveSpot = new Cmd(delegate
            {
                var list = Spots();
                if (list.Count <= MinSpots) return;
                list.RemoveAt(Math.Min(spot, list.Count - 1));
                spot = Math.Min(spot, list.Count - 1);
                SaveSpots(list);
            });
            AddSpot = new Cmd(delegate
            {
                var list = Spots();
                if (list.Count >= MaxSpots) return;
                // the first action that isn't in the menu yet, right after the chosen spot
                string id = "Mute";
                foreach (var a in SpotActions)
                {
                    bool used = false;
                    foreach (var e in list) if (e.Id.Equals(a[0], StringComparison.OrdinalIgnoreCase)) used = true;
                    if (!used) { id = a[0]; break; }
                }
                spot = Math.Min(spot + 1, list.Count);
                list.Insert(spot, new SpotEntry { Id = id });
                SaveSpots(list);
            });
            ResetMenu = new Cmd(delegate { spot = 0; Put("QuickMenuItems", DefaultMenuItems, "MenuSpots"); RebuildMenuSpots(); });
        }

        void RebuildMenuSpots()
        {
            var list = Spots();
            if (spot >= list.Count) spot = list.Count - 1;
            if (spot < 0) spot = 0;
            MenuSpots.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                string icon = e.Icon.Length > 0 ? e.Icon : DefaultIcon(e.Id);
                string color = e.Color.Length > 0 ? e.Color : DefaultColor(e.Id);
                MenuSpots.Add(new MenuSpot(i, list.Count, SpotShortName(e.Id), GlyphOf(icon), SpotColor(color), i == spot, SelectSpot));
            }
            var cur = list[spot];
            string curIcon = cur.Icon.Length > 0 ? cur.Icon : DefaultIcon(cur.Id), curColor = cur.Color.Length > 0 ? cur.Color : DefaultColor(cur.Id);
            foreach (var c in SpotIcons) c.Mark(c.Key.Equals(curIcon, StringComparison.OrdinalIgnoreCase));
            foreach (var c in SpotColors) c.Mark(c.Key.Equals(curColor, StringComparison.OrdinalIgnoreCase));
            RaiseAll();
        }

        void SelectSpot(int i) { spot = i; recordingSpot = false; RebuildMenuSpots(); }

        SpotEntry CurrentEntry { get { var l = Spots(); return l[Math.Min(spot, l.Count - 1)]; } }

        public string SpotTitle { get { var l = Spots(); return "Spot " + (Math.Min(spot, l.Count - 1) + 1) + " of " + l.Count; } }
        public string SpotLabel { get { return SpotShortName(CurrentEntry.Id); } }
        public string SpotActionText { get { return recordingSpot ? "Press keys\u2026 (Esc cancels)" : SpotName(CurrentEntry.Id); } }
        public string SpotActionHint
        {
            get
            {
                if (recordingSpot) return "Press the keys this spot should press, such as Ctrl+Shift+T.";
                string id = CurrentEntry.Id;
                var a = ActionFor(id);
                if (a != null) return a[2];
                if (id.StartsWith("Run:", StringComparison.OrdinalIgnoreCase)) return "Opens " + MouseLayout.AppName(id.Substring(4).Trim()) + ".";
                return "Presses " + id.Substring(5).Trim() + " in the app in front.";
            }
        }
        public bool CanAddSpot { get { return Spots().Count < MaxSpots; } }
        public bool CanRemoveSpot { get { return Spots().Count > MinSpots; } }
        public string SpotCountText
        {
            get
            {
                int n = Spots().Count;
                return n >= MaxSpots ? n + " spots, the most that fit" : n + " spots, up to " + MaxSpots;
            }
        }

        void ChangeSpot(Action<SpotEntry> change)
        {
            var list = Spots();
            change(list[Math.Min(spot, list.Count - 1)]);
            SaveSpots(list);
        }

        void SetSpotIcon(string key) { ChangeSpot(delegate(SpotEntry e) { e.Icon = key.Equals(DefaultIcon(e.Id), StringComparison.OrdinalIgnoreCase) ? "" : key; }); }
        void SetSpotColor(string key)
        {
            ChangeSpot(delegate(SpotEntry e)
            {
                e.Color = key.Equals(DefaultColor(e.Id), StringComparison.OrdinalIgnoreCase) ? "" : key;
                if (e.Color.Length > 0 && e.Icon.Length == 0) e.Icon = DefaultIcon(e.Id); // the color sits after the icon
            });
        }

        // A new action keeps the spot's own icon and color only if you picked them; otherwise it takes the action's.
        void SetSpotId(string id)
        {
            recordingSpot = false;
            ChangeSpot(delegate(SpotEntry e) { e.Id = id; });
        }

        void MoveSpot(int by)
        {
            var list = Spots();
            int from = Math.Min(spot, list.Count - 1), to = (from + by + list.Count) % list.Count;
            var e = list[from];
            list.RemoveAt(from);
            list.Insert(to, e);
            spot = to;
            SaveSpots(list);
        }

        void ShowSpotActionMenu()
        {
            if (recordingSpot) { recordingSpot = false; RaiseAll(); return; }
            string cur = CurrentEntry.Id;
            var menu = new ContextMenu();
            foreach (var a in SpotActions)
            {
                var item = new MenuItem();
                item.Header = a[1];
                item.IsCheckable = true;
                item.IsChecked = a[0].Equals(cur, StringComparison.OrdinalIgnoreCase);
                string id = a[0];
                item.Click += delegate { SetSpotId(id); };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var apps = SuggestedApps();
            if (cur.StartsWith("Run:", StringComparison.OrdinalIgnoreCase) && !apps.Contains(cur.Substring(4).Trim())) apps.Insert(0, cur.Substring(4).Trim());
            foreach (var app in apps)
            {
                var item = new MenuItem();
                item.Header = "Open " + MouseLayout.AppName(app);
                item.IsCheckable = true;
                item.IsChecked = cur.Equals("Run:" + app, StringComparison.OrdinalIgnoreCase);
                string id = "Run:" + app;
                item.Click += delegate { SetSpotId(id); };
                menu.Items.Add(item);
            }
            var other = new MenuItem();
            other.Header = "Open an app\u2026";
            other.Click += delegate
            {
                var dlg = new Microsoft.Win32.OpenFileDialog();
                dlg.Title = "Choose an app for the quick menu";
                dlg.Filter = "Apps (*.exe)|*.exe";
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                dlg.DereferenceLinks = true;
                if (dlg.ShowDialog() == true) SetSpotId("Run:" + dlg.FileName);
            };
            menu.Items.Add(other);
            if (cur.StartsWith("Keys:", StringComparison.OrdinalIgnoreCase))
            {
                var mine = new MenuItem();
                mine.Header = "Press " + cur.Substring(5).Trim();
                mine.IsCheckable = true;
                mine.IsChecked = true;
                menu.Items.Add(mine);
            }
            var record = new MenuItem();
            record.Header = "Press keys\u2026";
            record.Click += delegate { Capturing = false; if (RecordingFor != null) StopRecording(); recordingSpot = true; RaiseAll(); };
            menu.Items.Add(record);
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        // While "Press keys..." waits: the next key, with Ctrl / Alt / Shift / Win held, becomes the spot's keys.
        bool OfferSpotKeys(Key key, ModifierKeys mods)
        {
            if (!recordingSpot) return false;
            if (key == Key.Escape && mods == ModifierKeys.None) { recordingSpot = false; RaiseAll(); return true; }
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift || key == Key.System || key == Key.LWin || key == Key.RWin) return true; // wait for the main key
            var parts = new List<string>();
            if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
            if ((mods & ModifierKeys.Windows) != 0) parts.Add("Win");
            parts.Add(((WF.Keys)KeyInterop.VirtualKeyFromKey(key)).ToString());
            SetSpotId("Keys:" + string.Join("+", parts));
            return true;
        }

        // ---- open an app when Leanback mode starts

        public ICommand PickOpenApp { get; private set; }
        const string BigPicture = "steam://open/bigpicture";

        public string OpenAppText
        {
            get
            {
                string v = C("OpenOnLeanback", "").Trim();
                if (v.Length == 0) return "Nothing";
                if (v.Equals(BigPicture, StringComparison.OrdinalIgnoreCase)) return "Steam Big Picture";
                return MouseLayout.AppName(v);
            }
        }

        void ShowOpenAppMenu()
        {
            string cur = C("OpenOnLeanback", "").Trim();
            var menu = new ContextMenu();
            Action<string, string> add = delegate(string label, string value)
            {
                var item = new MenuItem();
                item.Header = label;
                item.IsCheckable = true;
                item.IsChecked = cur.Equals(value, StringComparison.OrdinalIgnoreCase);
                item.Click += delegate { Put("OpenOnLeanback", value, "OpenAppText"); RaiseAll(); };
                menu.Items.Add(item);
            };
            add("Nothing", "");
            add("Steam Big Picture", BigPicture);
            foreach (var app in SuggestedApps()) if (!app.EndsWith("steam.exe", StringComparison.OrdinalIgnoreCase)) add(MouseLayout.AppName(app), app);
            if (cur.Length > 0 && !cur.Equals(BigPicture, StringComparison.OrdinalIgnoreCase) && !SuggestedApps().Contains(cur)) add(MouseLayout.AppName(cur), cur);
            menu.Items.Add(new Separator());
            var other = new MenuItem();
            other.Header = "Choose an app\u2026";
            other.Click += delegate
            {
                var dlg = new Microsoft.Win32.OpenFileDialog();
                dlg.Title = "Choose an app to open when Leanback mode starts";
                dlg.Filter = "Apps (*.exe)|*.exe";
                dlg.DereferenceLinks = true;
                if (dlg.ShowDialog() == true) { Put("OpenOnLeanback", dlg.FileName, "OpenAppText"); RaiseAll(); }
            };
            menu.Items.Add(other);
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        // ---- sound and HDR in Leanback mode

        public ObservableCollection<ScreenChip> SoundChips { get; private set; }

        void RebuildSound()
        {
            var outputs = new List<string[]>(); // name, "default" or ""
            if (Shell.Demo)
            {
                outputs.Add(new[] { "Speakers (Realtek(R) Audio)", "default" });
                outputs.Add(new[] { "LG TV SSCR2 (NVIDIA High Definition Audio)", "" });
                outputs.Add(new[] { "Headphones (WH-1000XM5)", "" });
            }
            else
            {
                try
                {
                    if (File.Exists(P.LeanAudio))
                        foreach (var line in File.ReadAllLines(P.LeanAudio))
                        {
                            if (!line.StartsWith("Output=", StringComparison.Ordinal)) continue;
                            string v = line.Substring(7);
                            bool def = v.EndsWith("|default", StringComparison.Ordinal);
                            if (def) v = v.Substring(0, v.Length - 8);
                            if (v.Trim().Length > 0) outputs.Add(new[] { v.Trim(), def ? "default" : "" });
                        }
                }
                catch { }
            }
            string cur = C("TvAudio", "Auto");
            Action<ScreenChip> pick = delegate(ScreenChip c) { Put("TvAudio", c.Key); };
            var want = new List<ScreenChip>();
            want.Add(new ScreenChip("LbSound", "Off", "Leave sound alone", "Same output as on the desk", false, pick));
            want.Add(new ScreenChip("LbSound", "Auto", "The TV's speakers", Screens.IsMain(ScreenName) ? "Pick a separate Leanback screen first" : "Whatever " + ScreenName + " plays through", Screens.IsMain(ScreenName), pick));
            bool found = cur.Equals("Off", StringComparison.OrdinalIgnoreCase) || cur.Equals("Auto", StringComparison.OrdinalIgnoreCase);
            foreach (var o in outputs)
            {
                string name = o[0], label = name, sub = o[1] == "default" ? "Playing now" : "";
                int paren = name.IndexOf(" (", StringComparison.Ordinal);
                if (paren > 0 && name.EndsWith(")"))
                {
                    label = name.Substring(0, paren);
                    string kind = name.Substring(paren + 2, name.Length - paren - 3);
                    sub = sub.Length > 0 ? sub + " \u00B7 " + kind : kind;
                }
                if (name.Equals(cur, StringComparison.OrdinalIgnoreCase)) found = true;
                want.Add(new ScreenChip("LbSound", name, label, sub, false, pick));
            }
            if (!found) want.Add(new ScreenChip("LbSound", cur, cur, "Not connected right now", true, pick));
            bool same = want.Count == SoundChips.Count;
            for (int i = 0; same && i < want.Count; i++) same = want[i].Key == SoundChips[i].Key && want[i].Sub == SoundChips[i].Sub;
            if (!same) { SoundChips.Clear(); foreach (var c in want) SoundChips.Add(c); }
            foreach (var c in SoundChips) c.Mark(c.Key.Equals(cur, StringComparison.OrdinalIgnoreCase));
        }

        public string SoundHint
        {
            get
            {
                string cur = C("TvAudio", "Auto");
                if (cur.Equals("Off", StringComparison.OrdinalIgnoreCase)) return "Sound plays wherever it was. The quick menu can still switch it.";
                return "Where sound plays in Leanback mode. Going back to desktop mode puts your usual output back. If the TV is still off, sound follows as soon as it turns on.";
            }
        }

        public bool TvHdr { get { return Ini.Bool(cfg, "TvHdr", false); } set { Put("TvHdr", value ? "true" : "false"); } }

        // ---- controllers

        public bool DetectAll { get { return C("DetectControllers", "All") != "XInput"; } set { if (value) Put("DetectControllers", "All"); } }
        public bool DetectXInput { get { return C("DetectControllers", "All") == "XInput"; } set { if (value) Put("DetectControllers", "XInput"); } }

        static readonly Regex IdPattern = new Regex(@"\(([0-9A-Fa-f]{4}:[0-9A-Fa-f]{4})\)");

        void RebuildDevices()
        {
            Devices.Clear();
            string now = Ini.Get(S.Status, "Controller", ""), last = Ini.Get(S.Status, "LastController", "");
            string shown = now.Length > 0 ? now : last;
            var ignored = new List<string>();
            foreach (var part in C("IgnoreControllers", "").Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)) ignored.Add(part.Trim().ToUpperInvariant());

            if (shown.Length > 0)
            {
                var d = new Device();
                d.Name = Shell.ShortName(shown);
                var m = IdPattern.Match(shown);
                string id = m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
                d.Meta = (now.Length > 0 ? "Connected now" : "Seen last") + (id != null ? " \u00B7 " + id : "");
                if (id != null && !ignored.Contains(id))
                {
                    d.ActionText = "Ignore";
                    d.Act = new Cmd(delegate { ignored.Add(id); Put("IgnoreControllers", string.Join(";", ignored)); RebuildDevices(); });
                }
                Devices.Add(d);
            }
            foreach (var id in ignored)
            {
                string copy = id;
                var d = new Device();
                d.Name = copy;
                d.Meta = "Ignored. It never switches on Leanback mode.";
                d.ActionText = "Stop ignoring";
                d.Act = new Cmd(delegate { ignored.Remove(copy); Put("IgnoreControllers", string.Join(";", ignored)); RebuildDevices(); });
                Devices.Add(d);
            }
            if (Devices.Count == 0)
            {
                var d = new Device();
                d.Name = "No controller seen yet";
                d.Meta = "Turn one on and it shows up here.";
                Devices.Add(d);
            }
        }
    }

    // ------------------------------------------------------------------ Media Tab Jump page

    class MtjVm : Obs
    {
        readonly Shell shell;
        Dictionary<string, string> cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly Debounce save;
        public ObservableCollection<Choice> Styles { get; private set; }

        internal static readonly string[][] StyleList =
        {
            new[] { "Shift", "Color shift" }, new[] { "Accent", "Accent" }, new[] { "Sunset", "Sunset" }, new[] { "Ocean", "Ocean" }, new[] { "White", "Soft white" }
        };

        public MtjVm(Shell shell)
        {
            this.shell = shell;
            save = new Debounce(300, Save);
            Styles = new ObservableCollection<Choice>();
            foreach (var s in StyleList) Styles.Add(new Choice(s[0], s[1], StyleBrush(s[0]), delegate(Choice c) { Put("GlowStyle", c.Key); }));
            Theme.Changed += delegate
            {
                foreach (var c in Styles) if (c.Key == "Accent") c.Swatch = StyleBrush("Accent");
                if (Style == "Accent") Put("GlowColor", Theme.Hex(Theme.Accent));
                foreach (var c in Styles) c.RaiseAll();
                RaiseAll();
            };
        }

        Snap S { get { return shell.State; } }

        public void Load()
        {
            cfg = Ini.Read(P.MtjSettings);
            foreach (var c in Styles) c.Mark(c.Key == Style);
            RaiseAll();
        }

        public void Flush() { save.Flush(); }

        void Put(string key, string value)
        {
            if (Ini.Get(cfg, key, null) == value) return;
            cfg[key] = value;
            if (key == "GlowStyle" && value == "Accent") cfg["GlowColor"] = Theme.Hex(Theme.Accent);
            save.Kick();
            RaiseAll();
        }

        void Save()
        {
            if (!Mtj.Installed && !Shell.Demo) return;
            Ini.Update(P.MtjSettings, Ini.Pairs("GlowStyle", Style, "GlowColor", Ini.Get(cfg, "GlowColor", Theme.Hex(Theme.Accent)),
                "GlowBrightness", Brightness.ToString("0", CultureInfo.InvariantCulture), "GlowSize", Size.ToString("0", CultureInfo.InvariantCulture),
                "BringToMyScreen", BringHere ? "true" : "false", "MediaKeys", MediaKeys ? "true" : "false",
                "PauseOnHeadphones", PauseOnHeadphones ? "true" : "false", "PauseOthers", PauseOthers ? "true" : "false"));
        }

        public bool MediaKeys { get { return Ini.Bool(cfg, "MediaKeys", false); } set { Put("MediaKeys", value ? "true" : "false"); } }
        public bool PauseOnHeadphones { get { return Ini.Bool(cfg, "PauseOnHeadphones", true); } set { Put("PauseOnHeadphones", value ? "true" : "false"); } }
        public bool PauseOthers { get { return Ini.Bool(cfg, "PauseOthers", false); } set { Put("PauseOthers", value ? "true" : "false"); } }

        internal static Brush StyleBrush(string key)
        {
            Func<string, Color> c = delegate(string h) { return Theme.Parse(h, Colors.White); };
            GradientStopCollection stops;
            switch (key)
            {
                case "Accent": return Theme.Brush(Theme.Accent);
                case "Sunset": stops = new GradientStopCollection { new GradientStop(c("#FF9A5A"), 0), new GradientStop(c("#FF5E7E"), 0.55), new GradientStop(c("#FFB86B"), 1) }; break;
                case "Ocean": stops = new GradientStopCollection { new GradientStop(c("#5AB8FF"), 0), new GradientStop(c("#6BE3C4"), 0.5), new GradientStop(c("#8D9FFF"), 1) }; break;
                case "White": stops = new GradientStopCollection { new GradientStop(c("#FFFFFF"), 0), new GradientStop(c("#E4EAFF"), 1) }; break;
                default: stops = new GradientStopCollection { new GradientStop(c("#8D9FFF"), 0), new GradientStop(c("#BC82F3"), 0.25), new GradientStop(c("#F5B9EA"), 0.5), new GradientStop(c("#FF6778"), 0.75), new GradientStop(c("#FFBA71"), 1) }; break;
            }
            var g = new LinearGradientBrush(stops, new Point(0, 0), new Point(1, 1));
            g.Freeze();
            return g;
        }

        public string Style { get { return Ini.Get(cfg, "GlowStyle", "Shift"); } }

        // Sound Mixer's page sets the glow for both media cards.
        public void FollowGlow(string style, double brightness, double size)
        {
            Put("GlowStyle", style);
            Brightness = brightness;
            Size = size;
            foreach (var c in Styles) c.Mark(c.Key == Style);
        }

        public bool MultiScreen { get { return shell.ScreenList.Count > 1 || BringHere; } }
        public bool BringHere
        {
            get { return Ini.Bool(cfg, "BringToMyScreen", false); }
            set { Put("BringToMyScreen", value ? "true" : "false"); }
        }

        public string Problem
        {
            get
            {
                if (!S.MtjInstalled) return ""; // the Install banner at the top of the page says so
                if (Shell.Paused) return "The toolkit is paused. Media Tab Jump comes back when you resume.";
                return "";
            }
        }
        public bool HasProblem { get { return Problem.Length > 0; } }

        public bool GlowOn
        {
            get { return S.GlowOn; }
            set { shell.SetGlow(value); RaiseAll(); }
        }

        public Brush GlowBrush { get { return StyleBrush(Style); } }
        public double GlowOpacity { get { return GlowOn ? Math.Min(1.0, 0.25 + 0.6 * Brightness / 150.0) : 0.0; } }
        public double GlowBlur { get { return 6 + 16 * Size / 100.0; } }

        public double Brightness
        {
            get { return Math.Max(10, Math.Min(150, Ini.Num(cfg, "GlowBrightness", 100))); }
            set { Put("GlowBrightness", Math.Round(value / 5.0 * 5).ToString("0", CultureInfo.InvariantCulture)); }
        }
        public string BrightnessText { get { return Brightness.ToString("0", CultureInfo.InvariantCulture) + "%"; } }

        public double Size
        {
            get { return Math.Max(50, Math.Min(200, Ini.Num(cfg, "GlowSize", 100))); }
            set { Put("GlowSize", (Math.Round(value / 10.0) * 10).ToString("0", CultureInfo.InvariantCulture)); }
        }
        public string SizeText { get { return Size.ToString("0", CultureInfo.InvariantCulture) + "%"; } }
    }

    // ------------------------------------------------------------------ AutoZoom page

    // One app on the AutoZoom list: how many zoom steps it gets when maximized and when not.
    class AzApp : Obs
    {
        const int Limit = 15;
        static readonly string[][] Tiles =
        {
            new[] { "#D98E04", "#B5452A" }, new[] { "#3B6CF6", "#7C5CFF" }, new[] { "#16A37B", "#0B5F6E" },
            new[] { "#FF8A5B", "#E5487A" }, new[] { "#5AB8FF", "#3B6CF6" }, new[] { "#BC82F3", "#7B4DFF" }
        };

        readonly AzVm owner;
        int max, normal;
        // Levels for particular screens (screen name -> maximized, not maximized). Other screens use max / normal.
        readonly Dictionary<string, int[]> onScreen = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
        public string ProcName { get; private set; }
        public string Name { get; private set; }

        public AzApp(AzVm owner, string procName, string name, int max, int normal)
        {
            this.owner = owner;
            ProcName = procName;
            Name = name;
            this.max = Clamp(max);
            this.normal = Clamp(normal);
            MaxDown = new Cmd(delegate { Max = Max - 1; });
            MaxUp = new Cmd(delegate { Max = Max + 1; });
            NormalDown = new Cmd(delegate { Normal = Normal - 1; });
            NormalUp = new Cmd(delegate { Normal = Normal + 1; });
            Remove = new Cmd(delegate { owner.RemoveApp(this); });
            ResetScreen = new Cmd(delegate { if (onScreen.Remove(owner.Editing)) { RaiseAll(); owner.Changed(); } });
        }

        static int Clamp(int v) { return Math.Max(-Limit, Math.Min(Limit, v)); }

        public int BaseMax { get { return max; } }
        public int BaseNormal { get { return normal; } }
        public Dictionary<string, int[]> OnScreen { get { return onScreen; } }
        public void SetOnScreen(string screen, int m, int n) { onScreen[screen] = new[] { Clamp(m), Clamp(n) }; }

        // The levels being edited: the screen picked at the top of the page, or every screen.
        int[] Own
        {
            get
            {
                int[] v;
                return owner.Editing.Length > 0 && onScreen.TryGetValue(owner.Editing, out v) ? v : null;
            }
        }

        void Change(int which, int value)
        {
            int v = Clamp(value);
            if (owner.Editing.Length == 0)
            {
                if (which == 0) { if (v == max) return; max = v; }
                else { if (v == normal) return; normal = v; }
            }
            else
            {
                int[] cur = Own ?? new[] { max, normal };
                if (Own != null && cur[which] == v) return;
                var next = new[] { cur[0], cur[1] };
                next[which] = v;
                onScreen[owner.Editing] = next;
            }
            RaiseAll();
            owner.Changed();
        }

        public int Max { get { var o = Own; return o != null ? o[0] : max; } set { Change(0, value); } }
        public int Normal { get { var o = Own; return o != null ? o[1] : normal; } set { Change(1, value); } }

        public bool HasOwn { get { return Own != null; } }
        public double LevelOpacity { get { return owner.Editing.Length > 0 && Own == null ? 0.85 : 1.0; } }

        public string Meta
        {
            get
            {
                string m = ProcName + ".exe";
                if (owner.Editing.Length > 0) return m + (Own != null ? " \u00B7 own levels on this screen" : " \u00B7 same as all screens");
                if (onScreen.Count > 0) return m + " \u00B7 own levels on " + onScreen.Count + (onScreen.Count == 1 ? " screen" : " screens");
                return m;
            }
        }
        public string Mono { get { return Name.Length > 0 ? Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public ImageSource AppIcon { get { return AppIcons.For(ProcName, null); } }
        public bool NoIcon { get { return AppIcon == null; } }
        public string MaxText { get { return Steps(Max); } }
        public string NormalText { get { return Steps(Normal); } }
        public string MaxAria { get { return Name + " when maximized: " + Spoken(Max); } }
        public string NormalAria { get { return Name + " when not maximized: " + Spoken(Normal); } }
        public ICommand ResetScreen { get; private set; }

        public Brush Tile
        {
            get
            {
                if (AppIcon != null) return Brushes.Transparent;
                int h = 0;
                foreach (char c in ProcName.ToLowerInvariant()) h = (h * 31 + c) & 0x7FFFFFFF;
                var t = Tiles[h % Tiles.Length];
                return Theme.Gradient(Theme.Parse(t[0], Colors.Gray), Theme.Parse(t[1], Colors.Black));
            }
        }

        static string Steps(int s) { return s == 0 ? "100%" : s.ToString("+0;-0", CultureInfo.InvariantCulture); }
        static string Spoken(int s) { return s == 0 ? "normal size" : Math.Abs(s) + (Math.Abs(s) == 1 ? " step " : " steps ") + (s > 0 ? "bigger" : "smaller"); }

        public ICommand MaxDown { get; private set; }
        public ICommand MaxUp { get; private set; }
        public ICommand NormalDown { get; private set; }
        public ICommand NormalUp { get; private set; }
        public ICommand Remove { get; private set; }
    }

    class AzVm : Obs
    {
        public static readonly HashSet<string> NotApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "OysterToolkit", "ApplicationFrameHost", "TextInputHost", "ShellExperienceHost", "StartMenuExperienceHost",
            "SearchHost", "LockApp", "SystemSettings", "explorer", "AutoZoom", "LeanbackMode", "MediaTabJump", "MicMute", "StartupMinimizer", "FocusGuard", "SoundMixer", "WindowTabs", "GameMode"
        };

        readonly Shell shell;
        readonly Debounce save;
        readonly List<string> other = new List<string>(); // comments and other settings, kept as they are
        string editing = "";                               // screen whose levels are shown; "" = all screens
        public ObservableCollection<AzApp> Apps { get; private set; }
        public ObservableCollection<ScreenChip> ScreenTabs { get; private set; }
        public ICommand AddApp { get; private set; }

        public AzVm(Shell shell)
        {
            this.shell = shell;
            save = new Debounce(250, Save);
            Apps = new ObservableCollection<AzApp>();
            ScreenTabs = new ObservableCollection<ScreenChip>();
            AddApp = new Cmd(PickApp);
        }

        public string Editing { get { return editing; } }

        void Edit(string screen)
        {
            if (screen == editing) return;
            editing = screen;
            foreach (var a in Apps) a.RaiseAll();
            RaiseAll();
        }

        public void ScreensChanged() { RebuildTabs(); RaiseAll(); }

        void RebuildTabs()
        {
            var list = shell.ScreenList;
            var want = new List<ScreenChip>();
            Action<ScreenChip> pick = delegate(ScreenChip c) { Edit(c.Key); };
            want.Add(new ScreenChip("AzScreen", "", "All screens", "Unless set below", false, pick));
            foreach (var sc in list) want.Add(new ScreenChip("AzScreen", sc.Name, sc.Name, ScreenChip.Describe(sc), false, pick));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sc in list) seen.Add(sc.Name);
            foreach (var a in Apps)
                foreach (var name in a.OnScreen.Keys)
                    if (seen.Add(name)) want.Add(new ScreenChip("AzScreen", name, name, "Not connected", true, pick));
            bool same = want.Count == ScreenTabs.Count;
            for (int i = 0; same && i < want.Count; i++) same = want[i].Key == ScreenTabs[i].Key && want[i].Sub == ScreenTabs[i].Sub;
            if (!same) { ScreenTabs.Clear(); foreach (var c in want) ScreenTabs.Add(c); }
            bool found = false;
            foreach (var c in ScreenTabs) if (c.Key.Equals(editing, StringComparison.OrdinalIgnoreCase)) found = true;
            if (!found) Edit("");
            foreach (var c in ScreenTabs) c.Mark(c.Key.Equals(editing, StringComparison.OrdinalIgnoreCase));
        }

        public bool ShowScreenTabs { get { return ScreenTabs.Count > 2 || shell.ScreenList.Count > 1; } }

        public string AppsHint
        {
            get
            {
                if (editing.Length > 0) return "Levels on " + editing + ". Apps you don't change here use their all-screens levels. Moving a window to another screen switches its zoom when you let go.";
                return "Zoom goes in steps. One step is one press of the app's zoom-in key (Ctrl and +); below 100% it's zoom-out (Ctrl and -).";
            }
        }

        Snap S { get { return shell.State; } }

        // PauseInLeanback=true: AutoZoom changes no zoom while Leanback Mode has the PC in Leanback mode.
        // The line lives with the other settings AutoZoom reads, so it works with or without the toolkit open.
        public bool PauseInLeanback
        {
            get
            {
                foreach (var raw in other)
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq > 0 && line.Substring(0, eq).Trim().Equals("PauseInLeanback", StringComparison.OrdinalIgnoreCase))
                    {
                        string v = line.Substring(eq + 1).Trim().ToLowerInvariant();
                        return v == "1" || v == "true" || v == "on" || v == "yes";
                    }
                }
                return false;
            }
            set
            {
                if (value == PauseInLeanback) return;
                other.RemoveAll(delegate(string raw)
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    return eq > 0 && line.Substring(0, eq).Trim().Equals("PauseInLeanback", StringComparison.OrdinalIgnoreCase);
                });
                other.Add("PauseInLeanback=" + (value ? "true" : "false"));
                Log.Write("AutoZoom pause in Leanback mode turned " + (value ? "on" : "off"));
                Changed();
            }
        }
        public string PauseInLeanbackHint
        {
            get
            {
                if (PauseInLeanback && S != null && S.Tv) return "Paused right now: you're in Leanback mode. Zoom comes back when you switch to desktop mode.";
                return "Leave apps as they are while you're in Leanback mode, which already makes everything bigger. Zoom comes back when you switch to desktop mode.";
            }
        }

        public void Load()
        {
            Apps.Clear();
            other.Clear();
            var byProc = new Dictionary<string, AzApp>(StringComparer.OrdinalIgnoreCase);
            var later = new List<string[]>(); // per-screen lines: proc, screen, max, normal
            string[] lines = new string[0];
            try { if (File.Exists(P.AzSettings)) lines = File.ReadAllLines(P.AzSettings); } catch { }
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq > 4 && line.StartsWith("App.", StringComparison.OrdinalIgnoreCase))
                {
                    string proc = line.Substring(4, eq - 4).Trim(), screen = "";
                    int at = proc.IndexOf('@');
                    if (at >= 0) { screen = proc.Substring(at + 1).Trim(); proc = proc.Substring(0, at).Trim(); }
                    if (proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) proc = proc.Substring(0, proc.Length - 4);
                    string[] parts = line.Substring(eq + 1).Split(',');
                    int max, normal;
                    if (proc.Length > 0 && parts.Length >= 2
                        && int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out max)
                        && int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out normal))
                    {
                        if (screen.Length > 0) later.Add(new[] { proc, screen, parts[0].Trim(), parts[1].Trim() });
                        else if (!byProc.ContainsKey(proc))
                        {
                            var app = new AzApp(this, proc, FriendlyName(proc), max, normal);
                            byProc[proc] = app;
                            Apps.Add(app);
                        }
                        continue;
                    }
                }
                other.Add(raw);
            }
            foreach (var l in later)
            {
                AzApp app;
                if (!byProc.TryGetValue(l[0], out app)) { app = new AzApp(this, l[0], FriendlyName(l[0]), 0, 0); byProc[l[0]] = app; Apps.Add(app); }
                app.SetOnScreen(l[1], int.Parse(l[2], CultureInfo.InvariantCulture), int.Parse(l[3], CultureInfo.InvariantCulture));
            }
            RebuildTabs();
            RaiseAll();
        }

        // Sample list for the self-test screenshots.
        public void Sample()
        {
            Apps.Clear();
            Apps.Add(new AzApp(this, "claude", "Claude", 4, 1));
            Apps.Add(new AzApp(this, "ms-teams", "Microsoft Teams", 2, 0));
            Apps.Add(new AzApp(this, "notepad", "Notepad", 0, -1));
            Apps[0].SetOnScreen("LG TV SSCR2", 7, 3);
            RebuildTabs();
            RaiseAll();
        }

        public void Flush() { save.Flush(); }
        public void Changed() { save.Kick(); RebuildTabs(); RaiseAll(); }
        public void RemoveApp(AzApp app) { Apps.Remove(app); Changed(); }

        void Save()
        {
            if (Shell.Demo || !Az.Installed) return;
            var lines = new List<string>(other);
            int at = 0;
            while (at < lines.Count && (lines[at].Trim().StartsWith("#") || lines[at].Trim().StartsWith(";"))) at++;
            var apps = new List<string>();
            foreach (var a in Apps)
            {
                apps.Add("App." + a.ProcName + "=" + a.BaseMax.ToString(CultureInfo.InvariantCulture) + "," + a.BaseNormal.ToString(CultureInfo.InvariantCulture));
                foreach (var kv in a.OnScreen)
                    apps.Add("App." + a.ProcName + "@" + kv.Key + "=" + kv.Value[0].ToString(CultureInfo.InvariantCulture) + "," + kv.Value[1].ToString(CultureInfo.InvariantCulture));
            }
            lines.InsertRange(at, apps);
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(P.AzDir);
                    File.WriteAllText(P.AzSettings, string.Join(Environment.NewLine, lines) + Environment.NewLine);
                    shell.NoteOwnWrite(P.AzSettings);
                    return;
                }
                catch (IOException) { Thread.Sleep(80); }
                catch (UnauthorizedAccessException) { Thread.Sleep(80); }
            }
            Log.Write("couldn't save " + P.AzSettings);
        }

        // A menu of the apps that have a window open right now.
        void PickApp()
        {
            var found = new SortedDictionary<string, string>(StringComparer.CurrentCultureIgnoreCase); // name -> process
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in Apps) have.Add(a.ProcName);
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero || p.MainWindowTitle.Length == 0) continue;
                    string proc = p.ProcessName;
                    if (have.Contains(proc) || NotApps.Contains(proc)) continue;
                    string name = Describe(p, proc);
                    if (found.ContainsKey(name) && found[name] != proc) name = name + " (" + proc + ")";
                    found[name] = proc;
                    have.Add(proc);
                }
                catch { }
                finally { p.Dispose(); }
            }

            var menu = new ContextMenu();
            var pickWin = new MenuItem();
            pickWin.Header = "Click a window to add it\u2026";
            pickWin.Click += delegate { PickWindow(); };
            menu.Items.Add(pickWin);
            menu.Items.Add(new Separator());
            foreach (var kv in found)
            {
                var item = new MenuItem();
                item.Header = kv.Key;
                string proc = kv.Value, name = kv.Key;
                int[] lv = PresetLevels(proc);
                item.Click += delegate { Add(proc, name, lv[0], lv[1]); };
                menu.Items.Add(item);
            }
            if (found.Count == 0)
            {
                var none = new MenuItem();
                none.Header = "Open the app first, then add it here";
                none.IsEnabled = false;
                menu.Items.Add(none);
            }
            // Ready-made levels for popular apps, so they can be added before they're open.
            var ready = new MenuItem();
            ready.Header = "Popular apps";
            foreach (var pr in Presets)
            {
                if (have.Contains(pr[0])) continue;
                var item = new MenuItem();
                string proc = pr[0], name = pr[1];
                int m = int.Parse(pr[2], CultureInfo.InvariantCulture), n = int.Parse(pr[3], CultureInfo.InvariantCulture);
                item.Header = name;
                item.InputGestureText = (m > 0 ? "+" : "") + m + " / " + (n > 0 ? "+" : "") + n;
                item.Click += delegate { Add(proc, name, m, n); };
                ready.Items.Add(item);
            }
            if (ready.Items.Count > 0) { menu.Items.Add(new Separator()); menu.Items.Add(ready); }
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        // Process name, display name, steps when maximized, steps when not. Picked for a 1080p to 1440p screen at 100%.
        public static readonly string[][] Presets =
        {
            new[] { "claude", "Claude", "4", "1" },
            new[] { "ms-teams", "Microsoft Teams", "2", "0" },
            new[] { "Discord", "Discord", "2", "0" },
            new[] { "slack", "Slack", "2", "0" },
            new[] { "Code", "Visual Studio Code", "2", "0" },
            new[] { "Cursor", "Cursor", "2", "0" },
            new[] { "Spotify", "Spotify", "2", "0" },
            new[] { "Obsidian", "Obsidian", "2", "0" },
            new[] { "Notion", "Notion", "2", "0" },
            new[] { "Signal", "Signal", "2", "0" },
            new[] { "notepad", "Notepad", "1", "0" }
        };

        static int[] PresetLevels(string proc)
        {
            foreach (var pr in Presets)
                if (pr[0].Equals(proc, StringComparison.OrdinalIgnoreCase))
                    return new[] { int.Parse(pr[2], CultureInfo.InvariantCulture), int.Parse(pr[3], CultureInfo.InvariantCulture) };
            return new[] { 2, 0 };
        }

        public bool Has(string proc)
        {
            foreach (var a in Apps) if (a.ProcName.Equals(proc, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // From the panel's right-click menu: the app you were just using, at its usual levels.
        public void AddRunning(string proc)
        {
            int[] lv = PresetLevels(proc);
            Add(proc, FriendlyName(proc), lv[0], lv[1]);
        }

        void Add(string proc, string name, int max, int normal)
        {
            foreach (var a in Apps) if (a.ProcName.Equals(proc, StringComparison.OrdinalIgnoreCase)) return;
            Apps.Add(new AzApp(this, proc, name, max, normal));
            Log.Write("AutoZoom: added " + proc);
            Changed();
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        public bool Picking { get; private set; }

        // Steps aside and adds the next window you click on (any app, even one with no window title).
        void PickWindow()
        {
            Window settings = null;
            foreach (Window w in Application.Current.Windows) if (w.IsActive) settings = w;
            if (settings == null) return;
            Picking = true;
            RaiseAll();
            uint me = (uint)Process.GetCurrentProcess().Id;
            var until = DateTime.Now.AddSeconds(20);
            settings.WindowState = WindowState.Minimized;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate
            {
                string proc = null;
                uint pid;
                IntPtr fg = GetForegroundWindow();
                if (fg != IntPtr.Zero && GetWindowThreadProcessId(fg, out pid) != 0 && pid != me)
                {
                    try { using (var p = Process.GetProcessById((int)pid)) proc = p.ProcessName; } catch { }
                    if (proc != null && NotApps.Contains(proc)) proc = null; // taskbar, desktop, Start
                }
                if (proc == null && DateTime.Now < until) return;
                timer.Stop();
                Picking = false;
                if (proc != null)
                {
                    int[] lv = PresetLevels(proc);
                    Add(proc, FriendlyName(proc), lv[0], lv[1]);
                }
                settings.WindowState = WindowState.Normal;
                settings.Activate();
                RaiseAll();
            };
            timer.Start();
        }

        public static string FriendlyName(string proc)
        {
            foreach (var p in Process.GetProcessesByName(proc))
            {
                try { return Describe(p, proc); }
                finally { p.Dispose(); }
            }
            return Describe(null, proc);
        }

        public static string Describe(Process p, string proc)
        {
            if (p != null)
            {
                try
                {
                    string d = p.MainModule.FileVersionInfo.FileDescription;
                    if (!string.IsNullOrWhiteSpace(d)) return d.Trim();
                }
                catch { }
            }
            return proc.Length > 0 ? char.ToUpperInvariant(proc[0]) + proc.Substring(1) : proc;
        }

        public bool HasApps { get { return Apps.Count > 0; } }
        public bool NoApps { get { return Apps.Count == 0; } }

        public string Problem
        {
            get
            {
                if (!S.AzInstalled) return ""; // the Install banner at the top of the page says so
                if (Shell.Paused) return "The toolkit is paused. AutoZoom comes back when you resume.";
                return "";
            }
        }
        public bool HasProblem { get { return Problem.Length > 0; } }
    }

    // ------------------------------------------------------------------ Startup Minimizer page

    // One app that opens when you sign in, and what Startup Minimizer does with it.
    class SmEntry : Obs
    {
        readonly SmVm owner;
        string mode = "normal"; // normal | min | later | latermin
        public string Kind { get; set; }      // run | startup (yours: can open later) | machine (for everyone: minimize only)
        public string Key { get; set; }       // Run value name, or the shortcut's file name
        public string Name { get; set; }
        public string ProcName { get; set; }
        public string Title { get; set; }     // window title pattern for web apps, else ""
        public string IconPath { get; set; }  // the file whose icon the row shows, when it is the app itself

        public SmEntry(SmVm owner) { this.owner = owner; Title = ""; }

        public bool CanLater { get { return Kind == "run" || Kind == "startup"; } }
        public string LaterKey { get { return Kind + "|" + Key; } }
        public string Mode { get { return mode; } }
        public void SetMode(string m) { mode = m; }

        void Pick(string m) { if (m == mode) return; mode = m; RaiseAll(); owner.Changed(); }
        public bool IsNormal { get { return mode == "normal"; } set { if (value) Pick("normal"); } }
        public bool IsMin { get { return mode == "min"; } set { if (value) Pick("min"); } }
        public bool IsLater { get { return mode == "later"; } set { if (value) Pick("later"); } }
        public bool IsLaterMin { get { return mode == "latermin"; } set { if (value) Pick("latermin"); } }
        public bool Minimizes { get { return mode == "min" || mode == "latermin"; } }
        public bool Later { get { return mode == "later" || mode == "latermin"; } }

        public string Meta
        {
            get
            {
                string m = ProcName.Length > 0 ? ProcName + ".exe" : "Startup app";
                if (Title.Length > 0) m += " · web app";
                if (!CanLater) m += " · for everyone on this PC";
                return m;
            }
        }
        public string Mono { get { return Name.Length > 0 ? Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public ImageSource AppIcon { get { return AppIcons.For(ProcName, IconPath); } }
        public bool NoIcon { get { return AppIcon == null; } }
        public Brush Tile { get { return AppIcon != null ? Brushes.Transparent : SmVm.TileFor(ProcName.Length > 0 ? ProcName : Name); } }
        public string LaterTip { get { return CanLater ? "Open this app a little after you sign in" : "This app starts for everyone on this PC, so it can only be minimized"; } }
    }

    // An app to minimize that isn't in the startup list (it starts itself, like Phone Link).
    class SmRule : Obs
    {
        public string ProcName { get; set; }
        public string Title { get; set; }
        public string Name { get; set; }
        public ICommand Remove { get; set; }
        public string Meta { get { return ProcName + ".exe" + (Title.Length > 0 ? " · window “" + SmVm.Plain(Title) + "”" : ""); } }
        public string Mono { get { return Name.Length > 0 ? Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public ImageSource AppIcon { get { return AppIcons.For(ProcName, null); } }
        public bool NoIcon { get { return AppIcon == null; } }
        public Brush Tile { get { return AppIcon != null ? Brushes.Transparent : SmVm.TileFor(ProcName); } }
    }

    class SmVm : Obs
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunKey32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string ApprovedRun32 = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
        const string ApprovedFolder = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
        static readonly string[] Browsers = { "msedge", "chrome", "brave", "vivaldi", "opera" };
        // The toolkit's own startup entries aren't listed: they're managed on their own pages.
        static readonly HashSet<string> Ours = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "OysterToolkit", "MediaTabJump", "AutoZoom", "StartupMinimizer", "MicMute", "FocusGuard", "SoundMixer", "WindowTabs", "GameMode", "Leanback Mode.lnk", "AntiMicroX (controller mouse).lnk", "desktop.ini"
        };
        static readonly string[][] Tiles =
        {
            new[] { "#D98E04", "#B5452A" }, new[] { "#3B6CF6", "#7C5CFF" }, new[] { "#16A37B", "#0B5F6E" },
            new[] { "#FF8A5B", "#E5487A" }, new[] { "#5AB8FF", "#3B6CF6" }, new[] { "#BC82F3", "#7B4DFF" }
        };

        readonly Shell shell;
        readonly Debounce save;
        readonly List<string> other = new List<string>(); // comments and other settings, kept as they are
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public ObservableCollection<SmEntry> Entries { get; private set; }
        public ObservableCollection<SmRule> Others { get; private set; }
        public ICommand AddApp { get; private set; }

        public SmVm(Shell shell)
        {
            this.shell = shell;
            save = new Debounce(400, Save);
            Entries = new ObservableCollection<SmEntry>();
            Others = new ObservableCollection<SmRule>();
            AddApp = new Cmd(PickApp);
        }

        Snap S { get { return shell.State; } }

        public static Brush TileFor(string key)
        {
            int h = 0;
            foreach (char c in key.ToLowerInvariant()) h = (h * 31 + c) & 0x7FFFFFFF;
            var t = Tiles[h % Tiles.Length];
            // A white initial sits on it: deepened as far as it needs to read (3 to 1, as for an icon).
            return Theme.Gradient(Theme.WhiteOn(Theme.Parse(t[0], Colors.Gray), 3.2), Theme.WhiteOn(Theme.Parse(t[1], Colors.Black), 3.2));
        }

        // "^Google Keep$" -> "Google Keep" (for showing a title pattern)
        public static string Plain(string pattern)
        {
            string t = pattern.TrimStart('^').TrimEnd('$');
            return Regex.Unescape(t);
        }

        public void Load()
        {
            Entries.Clear();
            Others.Clear();
            other.Clear();
            values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var rules = new List<string[]>(); // proc, title
            var later = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = new string[0];
            try { if (File.Exists(P.SmSettings)) lines = File.ReadAllLines(P.SmSettings); } catch { }
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq > 0 && !line.StartsWith("#"))
                {
                    string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                    if (key.Equals("App", StringComparison.OrdinalIgnoreCase))
                    {
                        int bar = value.IndexOf('|');
                        string proc = bar >= 0 ? value.Substring(0, bar).Trim() : value, title = bar >= 0 ? value.Substring(bar + 1).Trim() : "";
                        if (proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) proc = proc.Substring(0, proc.Length - 4);
                        if (proc.Length > 0) rules.Add(new[] { proc, title });
                        continue;
                    }
                    if (key.Equals("Later", StringComparison.OrdinalIgnoreCase)) { later.Add(value); continue; }
                    values[key] = value;
                }
                other.Add(raw);
            }

            var claimed = new HashSet<int>();
            foreach (var e in ListStartupApps(later))
            {
                bool min = false;
                for (int i = 0; i < rules.Count; i++)
                    if (SameRule(e.ProcName, e.Title, rules[i]))
                    {
                        if (!min) e.Title = rules[i][1]; // keep the rule as it was written
                        claimed.Add(i);
                        min = true;
                    }
                bool lat = e.CanLater && later.Contains(e.LaterKey);
                e.SetMode(lat ? (min ? "latermin" : "later") : (min ? "min" : "normal"));
                Entries.Add(e);
            }
            for (int i = 0; i < rules.Count; i++)
                if (!claimed.Contains(i)) Others.Add(MakeRule(rules[i][0], rules[i][1], null));
            RaiseAll();
        }

        SmRule MakeRule(string proc, string title, string name)
        {
            var r = new SmRule();
            r.ProcName = proc;
            r.Title = title;
            r.Name = name ?? (title.Length > 0 ? Plain(title) : AzVm.FriendlyName(proc));
            r.Remove = new Cmd(delegate { Others.Remove(r); Changed(); });
            return r;
        }

        // Sample list for the self-test screenshots.
        public void Sample()
        {
            Entries.Clear();
            Others.Clear();
            Func<string, string, string, string, string, string, SmEntry> make = delegate(string kind, string key, string name, string proc, string title, string mode)
            {
                var e = new SmEntry(this);
                e.Kind = kind; e.Key = key; e.Name = name; e.ProcName = proc; e.Title = title;
                e.SetMode(mode);
                return e;
            };
            Entries.Add(make("run", "Discord", "Discord", "Discord", "", "latermin"));
            Entries.Add(make("run", "Steam", "Steam", "steam", "", "min"));
            Entries.Add(make("run", "Docker Desktop", "Docker Desktop", "Docker Desktop", "", "later"));
            Entries.Add(make("startup", "Google Keep.lnk", "Google Keep", "msedge", "^Google Keep", "min"));
            Entries.Add(make("run", "Spotify", "Spotify", "Spotify", "", "normal"));
            Entries.Add(make("machine", "Logitech G HUB", "Logitech G HUB", "lghub", "", "normal"));
            Others.Add(MakeRule("PhoneExperienceHost", "^Phone Link$", "Phone Link"));
            RaiseAll();
        }

        public void Flush() { save.Flush(); }
        public void Changed() { save.Kick(); RaiseAll(); }

        void Save()
        {
            if (Shell.Demo || !Sm.Installed) return;
            var lines = new List<string>(other);
            int at = 0;
            while (at < lines.Count && (lines[at].Trim().StartsWith("#") || lines[at].Trim().StartsWith(";"))) at++;
            var add = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, string> rule = delegate(string proc, string title)
            {
                string line = "App=" + proc + (title.Length > 0 ? "|" + title : "");
                if (seen.Add(line)) add.Add(line);
            };
            foreach (var e in Entries) if (e.Minimizes && e.ProcName.Length > 0) rule(e.ProcName, e.Title);
            foreach (var r in Others) rule(r.ProcName, r.Title);
            foreach (var e in Entries) if (e.Later && e.CanLater) add.Add("Later=" + e.LaterKey);
            lines.InsertRange(at, add);
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(P.SmDir);
                    File.WriteAllText(P.SmSettings, string.Join(Environment.NewLine, lines) + Environment.NewLine);
                    shell.NoteOwnWrite(P.SmSettings);
                    break;
                }
                catch (IOException) { Thread.Sleep(80); }
                catch (UnauthorizedAccessException) { Thread.Sleep(80); }
            }
            if (S.SmEnabled) Procs.Background(Sm.Apply, null);
        }

        void PutValue(string key, string value)
        {
            values[key] = value;
            bool found = false;
            for (int i = 0; i < other.Count; i++)
            {
                string t = other[i].Trim();
                int eq = t.IndexOf('=');
                if (eq > 0 && !t.StartsWith("#") && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) { other[i] = key + "=" + value; found = true; }
            }
            if (!found) other.Add(key + "=" + value);
            Changed();
        }

        public double LaterSeconds
        {
            get { return Math.Max(15, Math.Min(300, Ini.Num(values, "LaterSeconds", 60))); }
            set { PutValue("LaterSeconds", (Math.Round(value / 15.0) * 15).ToString("0", CultureInfo.InvariantCulture)); }
        }
        public string LaterText
        {
            get
            {
                int s = (int)LaterSeconds;
                return s < 60 ? s + " sec" : s % 60 == 0 ? (s / 60) + " min" : (s / 60) + " min " + (s % 60) + " sec";
            }
        }

        public double WatchMinutes
        {
            get { return Math.Max(1, Math.Min(10, Ini.Num(values, "WatchMinutes", 3))); }
            set { PutValue("WatchMinutes", Math.Round(value).ToString("0", CultureInfo.InvariantCulture)); }
        }
        public string WatchText { get { return WatchMinutes.ToString("0", CultureInfo.InvariantCulture) + " min"; } }

        public bool HasEntries { get { return Entries.Count > 0; } }
        public bool NoEntries { get { return Entries.Count == 0; } }
        public bool HasOthers { get { return Others.Count > 0; } }

        public string Summary
        {
            get
            {
                int min = 0, later = 0;
                foreach (var e in Entries) { if (e.Minimizes) min++; if (e.Later) later++; }
                min += Others.Count;
                if (min == 0 && later == 0) return "Every app opens as usual. Pick the ones that should open minimized or a little later.";
                var parts = new List<string>();
                if (min > 0) parts.Add(min + (min == 1 ? " app opens" : " apps open") + " minimized");
                if (later > 0) parts.Add(later + (later == 1 ? " app opens " : " apps open ") + LaterText + " after you sign in");
                return string.Join(", ", parts.ToArray()) + ".";
            }
        }

        public string Problem
        {
            get
            {
                if (!S.SmInstalled) return ""; // the Install banner at the top of the page says so
                return "";
            }
        }
        public bool HasProblem { get { return Problem.Length > 0; } }

        // ---- the startup list (the same places Task Manager reads)

        List<SmEntry> ListStartupApps(HashSet<string> later)
        {
            var list = new List<SmEntry>();
            if (Shell.Demo) return list;
            ReadRun(Registry.CurrentUser, RunKey, "run", ApprovedRun, Registry.CurrentUser, later, list);
            ReadRun(Registry.LocalMachine, RunKey, "machine", ApprovedRun, Registry.LocalMachine, later, list);
            ReadRun(Registry.LocalMachine, RunKey32, "machine", ApprovedRun32, Registry.LocalMachine, later, list);
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "startup", later, list);
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "machine", later, list);
            list.Sort(delegate(SmEntry a, SmEntry b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        // Entries you switched off yourself (in Task Manager or Settings) aren't listed, unless Startup Minimizer did it.
        static bool SwitchedOff(RegistryKey hive, string approvedKey, string name)
        {
            try
            {
                using (var k = hive.OpenSubKey(approvedKey))
                {
                    var data = k == null ? null : k.GetValue(name) as byte[];
                    return data != null && data.Length > 0 && (data[0] & 1) == 1;
                }
            }
            catch { return false; }
        }

        void ReadRun(RegistryKey hive, string path, string kind, string approvedKey, RegistryKey approvedHive, HashSet<string> later, List<SmEntry> list)
        {
            try
            {
                using (var k = hive.OpenSubKey(path))
                {
                    if (k == null) return;
                    foreach (var name in k.GetValueNames())
                    {
                        if (name.Length == 0 || Ours.Contains(name)) continue;
                        var cmd = k.GetValue(name) as string;
                        if (string.IsNullOrEmpty(cmd)) continue;
                        if (SwitchedOff(approvedHive, approvedKey, name) && !(kind == "run" && later.Contains("run|" + name))) continue;
                        var e = new SmEntry(this);
                        e.Kind = kind; e.Key = name; e.Name = name;
                        string exe, args;
                        SplitCommand(Environment.ExpandEnvironmentVariables(cmd), out exe, out args);
                        e.ProcName = ProcFor(exe, args);
                        e.IconPath = Path.GetFileNameWithoutExtension(exe ?? "").Equals(e.ProcName, StringComparison.OrdinalIgnoreCase) ? exe : null;
                        e.Title = "";
                        list.Add(e);
                    }
                }
            }
            catch (Exception ex) { Log.Write("couldn't read startup apps in " + path + ": " + ex.Message); }
        }

        void ReadFolder(string folder, string kind, HashSet<string> later, List<SmEntry> list)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
                RegistryKey hive = kind == "startup" ? Registry.CurrentUser : Registry.LocalMachine;
                foreach (var file in Directory.GetFiles(folder))
                {
                    string name = Path.GetFileName(file);
                    if (Ours.Contains(name) || name.StartsWith(".")) continue;
                    if (SwitchedOff(hive, ApprovedFolder, name) && !(kind == "startup" && later.Contains("startup|" + name))) continue;
                    var e = new SmEntry(this);
                    e.Kind = kind; e.Key = name; e.Name = Path.GetFileNameWithoutExtension(file);
                    e.Title = "";
                    string target = file, args = "";
                    if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) ReadShortcut(file, out target, out args);
                    e.ProcName = ProcFor(target, args);
                    e.IconPath = Path.GetFileNameWithoutExtension(target ?? "").Equals(e.ProcName, StringComparison.OrdinalIgnoreCase) ? target : null;
                    foreach (var b in Browsers)
                        if (e.ProcName.Equals(b, StringComparison.OrdinalIgnoreCase) && (args.Contains("--app-id") || args.Contains("--app=")))
                            { e.Title = "^" + Regex.Escape(e.Name); e.IconPath = file; }
                    list.Add(e);
                }
            }
            catch (Exception ex) { Log.Write("couldn't read startup folder " + folder + ": " + ex.Message); }
        }

        static void ReadShortcut(string lnk, out string target, out string args)
        {
            target = lnk; args = "";
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                object sh = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                target = (sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null) as string) ?? lnk;
                args = (sc.GetType().InvokeMember("Arguments", BindingFlags.GetProperty, null, sc, null) as string) ?? "";
                Marshal.ReleaseComObject(sc);
                Marshal.ReleaseComObject(sh);
            }
            catch { }
        }

        // The process an entry ends up as. Apps that start through an updater ("Update.exe --processStart Discord.exe")
        // are named after the app.
        static string ProcFor(string exe, string args)
        {
            var m = Regex.Match(args ?? "", @"--processStart\s+""?([^""\s]+)", RegexOptions.IgnoreCase);
            if (m.Success) exe = m.Groups[1].Value;
            string name = Path.GetFileName(exe ?? "");
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return "";
            name = name.Substring(0, name.Length - 4);
            // Web app shortcuts start the browser through a small proxy; the windows belong to the browser.
            if (name.EndsWith("_proxy", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 6);
            return name;
        }

        // "^Google Keep$", "^Google Keep" and "^Google\ Keep" are the same rule as far as the page is concerned.
        static bool SameRule(string proc, string title, string[] rule)
        {
            return rule[0].Equals(proc, StringComparison.OrdinalIgnoreCase)
                && Plain(rule[1]).Equals(Plain(title), StringComparison.OrdinalIgnoreCase);
        }

        static void SplitCommand(string cmd, out string exe, out string rest)
        {
            cmd = cmd.Trim();
            if (cmd.StartsWith("\""))
            {
                int close = cmd.IndexOf('"', 1);
                if (close > 0) { exe = cmd.Substring(1, close - 1); rest = cmd.Substring(close + 1).Trim(); return; }
            }
            int e = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (e > 0) { exe = cmd.Substring(0, e + 4); rest = cmd.Substring(e + 4).Trim(); return; }
            int space = cmd.IndexOf(' ');
            exe = space > 0 ? cmd.Substring(0, space) : cmd;
            rest = space > 0 ? cmd.Substring(space + 1) : "";
        }

        // A menu of the windows open right now: pick one to minimize at sign-in.
        void PickApp()
        {
            var found = new SortedDictionary<string, string[]>(StringComparer.CurrentCultureIgnoreCase); // label -> proc, title
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Others) have.Add(r.ProcName + "|" + r.Title);
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero || p.MainWindowTitle.Length == 0) continue;
                    string proc = p.ProcessName;
                    if (AzVm.NotApps.Contains(proc)) continue;
                    bool browser = Array.IndexOf(Browsers, proc.ToLowerInvariant()) >= 0;
                    string title = browser ? "^" + Regex.Escape(p.MainWindowTitle) + "$" : "";
                    if (have.Contains(proc + "|" + title)) continue;
                    string label = browser ? p.MainWindowTitle + " (" + AzVm.Describe(p, proc) + ")" : AzVm.Describe(p, proc);
                    if (found.ContainsKey(label)) continue;
                    found[label] = new[] { proc, title, browser ? p.MainWindowTitle : label };
                }
                catch { }
                finally { p.Dispose(); }
            }
            var menu = new ContextMenu();
            foreach (var kv in found)
            {
                var item = new MenuItem();
                item.Header = kv.Key;
                var v = kv.Value;
                item.Click += delegate
                {
                    Others.Add(MakeRule(v[0], v[1], v[2]));
                    Log.Write("Startup Minimizer: added " + v[0]);
                    Changed();
                };
                menu.Items.Add(item);
            }
            if (found.Count == 0)
            {
                var none = new MenuItem();
                none.Header = "Open the app first, then add it here";
                none.IsEnabled = false;
                menu.Items.Add(none);
            }
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }
    }

    // ------------------------------------------------------------------ Sound Mixer page

    // One of Sound Mixer's shortcuts, with its own Change button.
    class SoundKey : Obs
    {
        public string Key, Label, Hint, Default;
        public SoundVm Owner;
        public ICommand Record { get; set; }
        public ICommand Clear { get; set; }
        public string LabelText { get { return Label; } }
        public string HintText { get { return Hint; } }
        public string Combo { get { return Owner.Get(Key, Default); } }
        public bool Recording { get { return Owner.RecordingKey == Key; } }
        public string ComboText { get { return Recording ? "Press the new shortcut…" : Combo.Length == 0 ? "None" : Combo.Replace("+", " + "); } }
        public string RecordText { get { return Recording ? "Cancel" : "Change"; } }
        public bool CanClear { get { return Combo.Length > 0 && !Recording; } }
        public bool Taken { get { return Owner.IsTaken(Combo); } }
        public string TakenText { get { return Combo.Replace("+", " + ") + " is already used by another app, so it does nothing here. Pick another."; } }
    }

    // An output Sound Mixer reported, with its pin.
    // One line of Sound Mixer's microphone level history (status.ini MicChange1..5, newest first):
    // time|from|to|apps joined with ;|1 when the lock put it back|how many times
    class MicChangeRow
    {
        public DateTime At;
        public int From, To, Count;
        public string Who = "";
        public bool Blocked;

        public static MicChangeRow Parse(string line)
        {
            var f = (line ?? "").Split('|');
            if (f.Length < 6) return null;
            var r = new MicChangeRow();
            if (!DateTime.TryParseExact(f[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out r.At)) return null;
            int.TryParse(f[1], out r.From); int.TryParse(f[2], out r.To); int.TryParse(f[5], out r.Count);
            r.Who = f[3]; r.Blocked = f[4] == "1";
            return r;
        }

        public string When
        {
            get
            {
                string t = At.ToString("t", CultureInfo.CurrentCulture);
                if (At.Date == DateTime.Today) return t;
                if (At.Date == DateTime.Today.AddDays(-1)) return "Yesterday " + t;
                return At.ToString("MMM d", CultureInfo.CurrentCulture) + ", " + t;
            }
        }
        public string Levels { get { return From + "% \u2192 " + To + "%"; } }
        public string Likely
        {
            get
            {
                var n = Who.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                if (n.Length == 0) return "App unknown";
                if (n.Length == 1) return "Likely " + n[0];
                if (n.Length == 2) return "Likely " + n[0] + " or " + n[1];
                return "Likely " + n[0] + ", " + n[1] + " or " + (n.Length - 2) + " more";
            }
        }
        public string Outcome { get { return (Blocked ? "Put back" : "") + (Count > 1 ? (Blocked ? ", " : "") + Count + " times" : ""); } }
        public bool HasOutcome { get { return Outcome.Length > 0; } }
    }

    // An app hidden from Sound Mixer's list (its settings.ini HiddenApps=key>name>path|...), with its Show button.
    class HiddenApp : Obs
    {
        public string Key = "", Name = "", Path = "";
        public ICommand Show { get; set; }
        public string NameText { get { return Name; } }
        string Proc { get { return Key.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Key.Substring(0, Key.Length - 4) : ""; } }
        public string Meta { get { return Key.StartsWith("app:", StringComparison.OrdinalIgnoreCase) ? "Store app" : Key; } }
        public string Mono { get { return Name.Length > 0 ? Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public ImageSource AppIcon { get { return AppIcons.For(Proc, Path); } }
        public bool NoIcon { get { return AppIcon == null; } }
        public Brush Tile { get { return AppIcon != null ? Brushes.Transparent : SmVm.TileFor(Proc.Length > 0 ? Proc : Name); } }
        public string ShowName { get { return "Show " + Name + " in the mixer"; } }
    }

    class SoundOut : Obs
    {
        public string Id, Name, Detail, Kind;
        public bool IsDefault;
        public SoundVm Owner;
        public ICommand Use { get; set; }
        public string NameText { get { return Name; } }
        public string DetailText { get { return IsDefault ? (Detail.Length > 0 ? Detail + " · in use" : "In use") : Detail; } }
        public bool CanUse { get { return !IsDefault; } }
        public string GlyphData
        {
            get
            {
                if (Kind == "Headphones") return "M 4,16 V 12.5 A 8,8 0 0 1 20,12.5 V 16 M 4,14.5 H 7.5 V 20.5 H 5.5 A 1.5,1.5 0 0 1 4,19 Z M 20,14.5 H 16.5 V 20.5 H 18.5 A 1.5,1.5 0 0 0 20,19 Z";
                if (Kind == "Screen") return "M 4,5 H 20 A 1.5,1.5 0 0 1 21.5,6.5 V 15.5 A 1.5,1.5 0 0 1 20,17 H 4 A 1.5,1.5 0 0 1 2.5,15.5 V 6.5 A 1.5,1.5 0 0 1 4,5 Z M 8.5,20.5 H 15.5 M 12,17 V 20.5";
                return Glyphs.Sound;
            }
        }
        public Geometry Glyph { get { return Glyphs.Get(GlyphData); } }
        public bool Pinned
        {
            get { return Owner.PinRank(Id) >= 0; }
            set { Owner.Pin(Id, value); }
        }
        public string PinText { get { int r = Owner.PinRank(Id); return r < 0 ? "" : r == 0 ? "First choice" : "Choice " + (r + 1); } }
    }

    class SoundVm : Obs
    {
        readonly Shell shell;
        readonly Debounce save;
        Dictionary<string, string> cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> pending = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string recordingKey, recordNote = "";
        string lastOutputs = null;
        public ObservableCollection<SoundKey> Keys { get; private set; }
        public ObservableCollection<SoundOut> Outputs { get; private set; }
        public ICommand OpenMixer { get; private set; }
        public ObservableCollection<Choice> SliderPresets { get; private set; }
        public ObservableCollection<Choice> SliderSolids { get; private set; }

        public SoundVm(Shell shell)
        {
            this.shell = shell;
            save = new Debounce(250, Save);
            Keys = new ObservableCollection<SoundKey>();
            Outputs = new ObservableCollection<SoundOut>();
            OpenMixer = new Cmd(delegate { if (!Shell.Demo) Smx.Open(); });
            AddKey("AppVolumeUp", "Louder", "The app in front gets louder. Hold to keep going.", "Ctrl+Alt+PageUp");
            AddKey("AppVolumeDown", "Quieter", "The app in front gets quieter.", "Ctrl+Alt+PageDown");
            AddKey("AppMute", "Mute the app in front", "Press again to unmute it.", "Ctrl+Alt+End");
            AddKey("NextOutput", "Next output", "Everything switches to the next speakers or headphones.", "Ctrl+Alt+Insert");
            AddKey("OpenMixer", "Open the mixer", "The same as clicking the Sound Mixer icon in the tray.", "");
            MicKey = MakeKey("MicHotkey", "Shortcut", "Mutes and unmutes every microphone, in every app. In Leanback Mode you can put it on a controller button too.", "Ctrl+Alt+M");
            ToggleMic = new Cmd(delegate { MicOpen = !MicOpen; });
            MuteMic = new Cmd(delegate { shell.SetMicMuted(!S.MicMuted); });
            MicChanges = new ObservableCollection<MicChangeRow>();
            HiddenApps = new ObservableCollection<HiddenApp>();
            ClearMicLog = new Cmd(delegate
            {
                Put("MicLogClearedAt", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture));
                MicChanges.Clear();
                Changed();
            });
            SliderPresets = new ObservableCollection<Choice>();
            SliderSolids = new ObservableCollection<Choice>();
            foreach (var p in SliderPresetList)
                SliderPresets.Add(new Choice(p[0], p[1], SliderSwatch(p[0]), delegate(Choice c) { Put("SliderColors", c.Key); }));
            foreach (var hex in SliderSolidList)
                SliderSolids.Add(new Choice(hex, hex, Theme.Brush(hex), delegate(Choice c) { Put("SliderColors", c.Key); }));
            GlowStyles = new ObservableCollection<Choice>();
            foreach (var g in MtjVm.StyleList)
                GlowStyles.Add(new Choice(g[0], g[1], MtjVm.StyleBrush(g[0]), delegate(Choice c)
                {
                    Put("GlowStyle", c.Key);
                    if (c.Key == "Accent") Put("GlowColor", Theme.Hex(Theme.Accent));
                    GlowToMtj();
                }));
            Theme.Changed += delegate
            {
                SliderPresets[0].Swatch = SliderSwatch("Accent"); SliderPresets[0].RaiseAll();
                foreach (var c in GlowStyles) if (c.Key == "Accent") { c.Swatch = MtjVm.StyleBrush("Accent"); c.RaiseAll(); }
                if (GlowStyle == "Accent") Put("GlowColor", Theme.Hex(Theme.Accent));
                Changed();
            };
        }

        // ---- the media card at the top of the mixer, and its hover glow (the same looks as Media Tab Jump's)

        public ObservableCollection<Choice> GlowStyles { get; private set; }
        public bool MediaCard { get { return Ini.Bool(cfg, "MediaCard", true); } set { Put("MediaCard", value ? "true" : "false"); } }
        public bool MediaGlow
        {
            get { return Ini.Bool(cfg, "MediaGlow", true); }
            set { Put("MediaGlow", value ? "true" : "false"); if (Mtj != null && S.MtjInstalled && Mtj.GlowOn != value) Mtj.GlowOn = value; }
        }
        public bool GlowEnabled { get { return MediaCard && MediaGlow; } }
        public string GlowStyle { get { return Ini.Get(cfg, "GlowStyle", "White"); } }
        public double GlowBrightness
        {
            get { return Math.Max(10, Math.Min(150, Ini.Num(cfg, "GlowBrightness", 100))); }
            set { Put("GlowBrightness", (Math.Round(value / 5.0) * 5).ToString("0", CultureInfo.InvariantCulture)); GlowToMtj(); }
        }
        public string GlowBrightnessText { get { return GlowBrightness.ToString("0", CultureInfo.InvariantCulture) + "%"; } }
        public double GlowSize
        {
            get { return Math.Max(50, Math.Min(200, Ini.Num(cfg, "GlowSize", 100))); }
            set { Put("GlowSize", (Math.Round(value / 10.0) * 10).ToString("0", CultureInfo.InvariantCulture)); GlowToMtj(); }
        }
        public string GlowSizeText { get { return GlowSize.ToString("0", CultureInfo.InvariantCulture) + "%"; } }

        // ---- Media Tab Jump, whose settings live on this page now (its own page only shows when Sound Mixer isn't installed).
        // The card's glow look. It's still written to Media Tab Jump's settings too, though since 7.9 it draws no glow on Windows' flyout.
        public MtjVm Mtj { get; set; }
        public bool ShowMtj { get { return S.MtjInstalled; } }
        public void MtjChanged() { Raise("ShowMtj"); }
        void GlowToMtj()
        {
            if (Mtj != null && S.MtjInstalled) Mtj.FollowGlow(GlowStyle, GlowBrightness, GlowSize);
        }

        // ---- slider colours (the same list Sound Mixer knows)

        static readonly string[][] SliderPresetList =
        {
            new[] { "Accent", "Accent" }, new[] { "Ocean", "Ocean" }, new[] { "Sunset", "Sunset" },
            new[] { "Aurora", "Aurora" }, new[] { "Forest", "Forest" }, new[] { "Graphite", "Graphite" }
        };
        static readonly string[] SliderSolidList = { "#3B82F6", "#14B8A6", "#22C55E", "#F59E0B", "#EF4444", "#EC4899", "#A855F7", "#64748B" };

        static void SliderPair(string style, out Color a, out Color b)
        {
            switch (style)
            {
                case "Ocean": a = Theme.Parse("#2F8FE8", Theme.Accent); b = Theme.Parse("#20B8A0", Theme.Accent); return;
                case "Sunset": a = Theme.Parse("#F2793A", Theme.Accent); b = Theme.Parse("#E0457A", Theme.Accent); return;
                case "Aurora": a = Theme.Parse("#6E7CF5", Theme.Accent); b = Theme.Parse("#C95FD0", Theme.Accent); return;
                case "Forest": a = Theme.Parse("#2E9E62", Theme.Accent); b = Theme.Parse("#8CC63F", Theme.Accent); return;
                case "Graphite": a = b = Theme.Parse("#5B6472", Theme.Accent); return;
            }
            a = b = style != null && style.StartsWith("#") ? Theme.Parse(style, Theme.Accent) : Theme.Accent;
        }

        static Brush SliderSwatch(string style)
        {
            Color a, b;
            SliderPair(style, out a, out b);
            var g = new LinearGradientBrush(a, b, new Point(0, 0), new Point(1, 1));
            g.Freeze();
            return g;
        }

        void MarkSliders()
        {
            if (SliderPresets == null) return;
            foreach (var c in SliderPresets) c.Mark(c.Key == SliderColors);
            foreach (var c in SliderSolids) c.Mark(string.Equals(c.Key, SliderColors, StringComparison.OrdinalIgnoreCase));
            if (GlowStyles != null) foreach (var c in GlowStyles) c.Mark(c.Key == GlowStyle);
        }

        public string SliderColors { get { return Ini.Get(cfg, "SliderColors", "Accent"); } }
        public bool SliderPills
        {
            get { return !Ini.Get(cfg, "SliderStyle", "AppColors").Equals("Standard", StringComparison.OrdinalIgnoreCase); }
            set { if (value) Put("SliderStyle", "AppColors"); }
        }
        public bool SliderStandard { get { return !SliderPills; } set { if (value) Put("SliderStyle", "Standard"); } }
        public bool GlassPanel { get { return Ini.Bool(cfg, "GlassPanel", true); } set { Put("GlassPanel", value ? "true" : "false"); Theme.SetGlass(value); } }

        // The preview on the page: the filled part, the live level over it, and the knob's dot.
        Brush PreviewBrush(double soft)
        {
            Color a, b;
            SliderPair(SliderColors, out a, out b);
            Color bg = Theme.Dark ? Color.FromRgb(0x23, 0x23, 0x29) : Color.FromRgb(0xFB, 0xFB, 0xFD);
            var g = new LinearGradientBrush(Theme.Mix(a, bg, soft), Theme.Mix(b, bg, soft), new Point(0, 0.5), new Point(1, 0.5));
            g.Freeze();
            return g;
        }
        public Brush PreviewFill { get { return PreviewBrush(Theme.Dark ? 0.38 : 0.42); } }
        public Brush PreviewLevel { get { return PreviewBrush(0); } }

        void AddKey(string key, string label, string hint, string def) { Keys.Add(MakeKey(key, label, hint, def)); }

        SoundKey MakeKey(string key, string label, string hint, string def)
        {
            var k = new SoundKey { Key = key, Label = label, Hint = hint, Default = def, Owner = this };
            k.Record = new Cmd(delegate { RecordingKey = RecordingKey == key ? null : key; });
            k.Clear = new Cmd(delegate { Put(key, ""); });
            return k;
        }

        Snap S { get { return shell.State; } }

        public void Load()
        {
            cfg = Ini.Read(P.SmxSettings);
            foreach (var kv in pending) cfg[kv.Key] = kv.Value;
            Theme.SetGlass(GlassPanel);
            lastOutputs = null;
            MarkSliders();
            StatusChanged();
        }

        public void Flush() { save.Flush(); }

        public string Get(string key, string fallback) { return Ini.Get(cfg, key, fallback); }

        void Put(string key, string value)
        {
            if (Ini.Get(cfg, key, null) == value) return;
            cfg[key] = value;
            pending[key] = value;
            save.Kick();
            Changed();
        }

        void Save()
        {
            if (pending.Count == 0) return;
            if (Smx.Installed || Shell.Demo)
            {
                var d = new Dictionary<string, string>(pending, StringComparer.OrdinalIgnoreCase);
                if (!Shell.Demo) Ini.Update(P.SmxSettings, d);
                shell.NoteOwnWrite(P.SmxSettings);
            }
            pending.Clear();
        }

        void Changed()
        {
            LoadHidden();
            RaiseAll();
            MarkSliders();
            foreach (var k in Keys) k.RaiseAll();
            MicKey.RaiseAll();
            foreach (var o in Outputs) o.RaiseAll();
        }

        // Called about once a second with what Sound Mixer reports.
        string lastState;
        public void StatusChanged()
        {
            var st = S.SmxStatus;
            var key = new StringBuilder().Append(S.SmxInstalled).Append(S.SmxRunning).Append(S.SmxEnabled).Append(Shell.Paused);
            foreach (var kv in st) key.Append('|').Append(kv.Key).Append('=').Append(kv.Value);
            if (key.ToString() == lastState && lastOutputs != null) return;
            lastState = key.ToString();
            var sb = new StringBuilder();
            int n;
            int.TryParse(Ini.Get(st, "Outputs", "0"), out n);
            for (int i = 1; i <= n; i++) sb.Append(Ini.Get(st, "Output" + i, "")).Append('\n');
            string all = sb.ToString();
            if (all != lastOutputs)
            {
                lastOutputs = all;
                Outputs.Clear();
                foreach (var line in all.Split('\n'))
                {
                    var f = line.Split('|');
                    if (f.Length < 3) continue;
                    var o = new SoundOut { Id = f[0], Kind = f[2], IsDefault = f.Length > 3 && f[3] == "default", Owner = this };
                    o.Name = f[1]; o.Detail = "";
                    int open = f[1].IndexOf(" (", StringComparison.Ordinal);
                    if (open > 0 && f[1].EndsWith(")")) { o.Name = f[1].Substring(0, open); o.Detail = f[1].Substring(open + 2, f[1].Length - open - 3); }
                    string id = o.Id;
                    o.Use = new Cmd(delegate { if (!Shell.Demo) Procs.Background(delegate { Smx.UseOutput(id); }, shell.Refresh); });
                    Outputs.Add(o);
                }
            }
            LoadMicChanges();
            Changed();
        }

        // ---- apps hidden from the mixer (right-click an app there, Hide from mixer)

        public ObservableCollection<HiddenApp> HiddenApps { get; private set; }
        public bool HasHiddenApps { get { return HiddenApps.Count > 0; } }
        public bool NoHiddenApps { get { return HiddenApps.Count == 0; } }
        string lastHidden;

        void LoadHidden()
        {
            string v = Get("HiddenApps", "");
            if (v == lastHidden) return;
            lastHidden = v;
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rows = new List<HiddenApp>();
            foreach (var entry in v.Split('|'))
            {
                var f = entry.Split('>');
                string key = f[0].Trim();
                if (key.Length == 0 || !keep.Add(key)) continue;
                var h = new HiddenApp { Key = key, Name = f.Length > 1 && f[1].Trim().Length > 0 ? f[1].Trim() : key, Path = f.Length > 2 ? f[2].Trim() : "" };
                h.Show = new Cmd(delegate { ShowHidden(key); });
                rows.Add(h);
            }
            bool same = rows.Count == HiddenApps.Count;
            for (int i = 0; same && i < rows.Count; i++) same = rows[i].Key == HiddenApps[i].Key && rows[i].Name == HiddenApps[i].Name;
            if (same) return;
            HiddenApps.Clear();
            foreach (var h in rows) HiddenApps.Add(h);
        }

        // For the self-test's pictures.
        public void Sample() { Put("HiddenApps", "ticktick.exe>TickTick>|notepad.exe>Notepad>"); }

        void ShowHidden(string key)
        {
            var left = new List<string>();
            foreach (var e in Get("HiddenApps", "").Split('|'))
                if (e.Trim().Length > 0 && !string.Equals(e.Split('>')[0].Trim(), key, StringComparison.OrdinalIgnoreCase)) left.Add(e.Trim());
            Put("HiddenApps", string.Join("|", left.ToArray()));
        }

        // ---- pinned outputs (PreferredOutputs=id|id, best first)

        List<string> Pins()
        {
            var list = new List<string>();
            foreach (var id in Get("PreferredOutputs", "").Split('|')) if (id.Trim().Length > 0) list.Add(id.Trim());
            return list;
        }

        public int PinRank(string id) { return Pins().IndexOf(id); }

        public void Pin(string id, bool on)
        {
            var list = Pins();
            list.Remove(id);
            if (on) list.Add(id);
            Put("PreferredOutputs", string.Join("|", list.ToArray()));
        }

        // ---- shortcuts

        public string RecordingKey
        {
            get { return recordingKey; }
            set { recordingKey = value; recordNote = ""; Changed(); }
        }
        public string RecordNote { get { return recordNote; } }
        public bool HasRecordNote { get { return recordNote.Length > 0; } }

        public bool IsTaken(string combo)
        {
            if (combo.Length == 0 || !S.SmxRunning) return false;
            foreach (var t in Ini.Get(S.SmxStatus, "TakenHotkeys", "").Split(','))
                if (t.Trim().Equals(combo, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // While recording, the settings window passes key presses here (a shortcut needs Ctrl or Alt, or is a function key).
        public bool OfferKey(Key key, ModifierKeys mods)
        {
            if (recordingKey == null) return false;
            if (key == Key.Escape) { RecordingKey = null; return true; }
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin) return true;
            bool fkey = key >= Key.F1 && key <= Key.F24;
            if ((mods & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 && !fkey && key != Key.Pause && key != Key.Scroll) return true;
            int vk = KeyInterop.VirtualKeyFromKey(key);
            var wf = (WF.Keys)vk;
            var parts = new List<string>();
            if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
            string name = wf.ToString();
            if (wf >= WF.Keys.D0 && wf <= WF.Keys.D9) name = name.Substring(1);
            if (wf == WF.Keys.Prior) name = "PageUp";
            if (wf == WF.Keys.Next) name = "PageDown";
            parts.Add(name);
            string combo = string.Join("+", parts.ToArray());
            var all = new List<SoundKey>(Keys);
            all.Add(MicKey);
            foreach (var k in all)
                if (k.Key != recordingKey && k.Combo.Equals(combo, StringComparison.OrdinalIgnoreCase))
                {
                    recordNote = combo.Replace("+", " + ") + " is already the shortcut for “" + k.Label + "”.";
                    Changed();
                    return true;
                }
            string target = recordingKey;
            recordingKey = null;
            recordNote = "";
            Put(target, combo);
            Log.Write("Sound Mixer shortcut " + target + " set to " + combo);
            return true;
        }

        // ---- switches

        public bool ShowTray { get { return Ini.Bool(cfg, "ShowTrayIcon", true); } set { Put("ShowTrayIcon", value ? "true" : "false"); } }
        public bool ReplaceIcon { get { return Ini.Bool(cfg, "ReplaceWindowsIcon", false); } set { Put("ReplaceWindowsIcon", value ? "true" : "false"); } }
        public bool ShowMic { get { return Ini.Bool(cfg, "ShowMic", true); } set { Put("ShowMic", value ? "true" : "false"); } }
        public bool Remember { get { return Ini.Bool(cfg, "RememberVolumes", true); } set { Put("RememberVolumes", value ? "true" : "false"); } }
        public bool ScrollOnTray { get { return Ini.Bool(cfg, "ScrollOnTray", true); } set { Put("ScrollOnTray", value ? "true" : "false"); } }
        public bool MiddleMutes { get { return Ini.Bool(cfg, "MiddleClickMutes", true); } set { Put("MiddleClickMutes", value ? "true" : "false"); } }
        public bool Osd { get { return Ini.Bool(cfg, "ShowOsd", true); } set { Put("ShowOsd", value ? "true" : "false"); } }
        public bool VolumeSound { get { return Ini.Bool(cfg, "VolumeSound", true); } set { Put("VolumeSound", value ? "true" : "false"); } }
        public bool KeepIconInView { get { return Ini.Bool(cfg, "KeepIconInView", true); } set { Put("KeepIconInView", value ? "true" : "false"); } }
        public bool SplitWebApps { get { return Ini.Bool(cfg, "SplitWebApps", false); } set { Put("SplitWebApps", value ? "true" : "false"); } }
        public bool WebAppLinks { get { return Ini.Bool(cfg, "WebAppLinks", true); } set { Put("WebAppLinks", value ? "true" : "false"); } }
        // How many web apps have a slider of their own, as Sound Mixer reports it: WebApps=<all>|<split by the switch>.
        public string WebAppsText
        {
            get
            {
                var f = Ini.Get(S.SmxStatus, "WebApps", "0|0").Split('|');
                int all = 0, auto = 0;
                int.TryParse(f[0], out all);
                if (f.Length > 1) int.TryParse(f[1], out auto);
                if (all == 0) return SplitWebApps ? "No web apps split yet. Sound Mixer looks for newly installed ones every minute." : "No web apps have a slider of their own yet. To split just one, right-click your browser in the mixer.";
                string n = all == 1 ? "1 web app has" : all + " web apps have";
                return n + " a slider of their own" + (auto > 0 && auto < all ? ", " + auto + " of them split by this switch." : ".");
            }
        }
        public bool CanPinIcon { get { return TrayPin.Supported; } }
        public double Step
        {
            get { return Math.Max(1, Math.Min(20, Ini.Num(cfg, "HotkeyStep", 5))); }
            set { Put("HotkeyStep", ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture)); }
        }
        public string StepText { get { return Step.ToString("0", CultureInfo.InvariantCulture) + "%"; } }

        // ---- the microphone (it was the Mic Mute tool): its own section, folded away until opened

        public SoundKey MicKey { get; private set; }
        public ICommand ToggleMic { get; private set; }
        public ICommand MuteMic { get; private set; }
        bool micOpen;
        public bool MicOpen { get { return micOpen; } set { if (micOpen == value) return; micOpen = value; Raise(); } }
        bool MicHoldOn { get { return Get("MicMode", "Toggle").Equals("HoldToTalk", StringComparison.OrdinalIgnoreCase); } }
        public bool MicPress { get { return !MicHoldOn; } set { if (value) Put("MicMode", "Toggle"); } }
        public bool MicHold { get { return MicHoldOn; } set { if (value) Put("MicMode", "HoldToTalk"); } }
        public bool MicPill { get { return Ini.Bool(cfg, "MicIndicator", true); } set { Put("MicIndicator", value ? "true" : "false"); } }
        bool MicBottom { get { return Get("MicIndicatorPlace", "Top").Equals("Bottom", StringComparison.OrdinalIgnoreCase); } }
        public bool MicTop { get { return !MicBottom; } set { if (value) Put("MicIndicatorPlace", "Top"); } }
        public bool MicBottomPlace { get { return MicBottom; } set { if (value) Put("MicIndicatorPlace", "Bottom"); } }
        // The preview of the pill on a little screen: Sound Mixer's MicPill, at the top or just above the taskbar.
        public string PvPillText { get { return MicHold && MicKey.Combo.Length > 0 ? "Hold " + MicKey.Combo + " to talk" : "Microphone off"; } }
        public VerticalAlignment PvPillPlace { get { return MicBottom ? VerticalAlignment.Bottom : VerticalAlignment.Top; } }
        public Thickness PvPillMargin { get { return MicBottom ? new Thickness(0, 0, 0, 44) : new Thickness(0, 14, 0, 0); } }
        public string PvPillCaption { get { return MicBottom ? "Shown above the taskbar while muted" : "Shown at the top of your main screen while muted"; } }
        public Brush PvTaskbar { get { return Theme.Brush(Theme.TaskbarDark() ? Color.FromArgb(235, 32, 32, 32) : Color.FromArgb(235, 238, 238, 238)); } }
        public bool MicSound { get { return Ini.Bool(cfg, "MicSound", true); } set { Put("MicSound", value ? "true" : "false"); } }
        public bool MicTray { get { return Ini.Bool(cfg, "MicTrayIcon", false); } set { Put("MicTrayIcon", value ? "true" : "false"); } }
        public bool MicStartMuted { get { return Ini.Bool(cfg, "MicStartMuted", false); } set { Put("MicStartMuted", value ? "true" : "false"); } }
        // ---- keeping the microphone level (MicLock) and the history of who changed it (MicLog)

        public ObservableCollection<MicChangeRow> MicChanges { get; private set; }
        public ICommand ClearMicLog { get; private set; }
        int StatusLevel { get { int n; return int.TryParse(Ini.Get(S.SmxStatus, "MicLevel", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 ? n : -1; } }
        public bool MicLock
        {
            get { return Ini.Bool(cfg, "MicLock", false); }
            set
            {
                if (value)
                {
                    // Lock the level the microphone has now, on the microphone in use now.
                    int lv = StatusLevel;
                    if (lv >= 0) Put("MicLockLevel", lv.ToString(CultureInfo.InvariantCulture));
                    else if (Get("MicLockLevel", "").Length == 0) Put("MicLockLevel", "85");
                    string id = Ini.Get(S.SmxStatus, "MicId", "");
                    if (id.Length > 0) Put("MicLockDevice", id);
                }
                Put("MicLock", value ? "true" : "false");
            }
        }
        public double MicLockLevel
        {
            get { return Math.Max(0, Math.Min(100, Ini.Num(cfg, "MicLockLevel", StatusLevel >= 0 ? StatusLevel : 85))); }
            set { Put("MicLockLevel", ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture)); }
        }
        public string MicLockText { get { return MicLockLevel.ToString("0", CultureInfo.InvariantCulture) + "%"; } }
        public string MicLockHint
        {
            get
            {
                string n = Ini.Get(S.SmxStatus, "MicName", "");
                return "If an app or Windows changes " + (n.Length > 0 ? n : "your microphone") + "'s level, Sound Mixer gently puts it back. You can still change it here or in the mixer.";
            }
        }
        public bool MicLog { get { return Ini.Bool(cfg, "MicLog", true); } set { Put("MicLog", value ? "true" : "false"); } }
        public bool HasMicChanges { get { return MicLog && MicChanges.Count > 0; } }
        public bool NoMicChanges { get { return MicLog && MicChanges.Count == 0; } }

        void LoadMicChanges()
        {
            var rows = new List<MicChangeRow>();
            for (int i = 1; i <= 5; i++)
            {
                var r = MicChangeRow.Parse(Ini.Get(S.SmxStatus, "MicChange" + i, ""));
                if (r != null) rows.Add(r);
            }
            MicChanges.Clear();
            foreach (var r in rows) MicChanges.Add(r);
        }

        public bool MicMuted { get { return S.MicMuted; } }
        public bool CanMuteMic { get { return S.SmxRunning && !Shell.Paused; } }
        public string MicMuteText { get { return S.MicMuted ? "Unmute" : "Mute now"; } }
        public string MicSummary
        {
            get
            {
                string k = MicKey.Combo.Replace("+", " + ");
                string how = k.Length == 0 ? "No shortcut" : MicHoldOn ? "Hold " + k + " to talk" : k + " mutes every app";
                if (MicLock) how += " \u00B7 level locked at " + MicLockText;
                if (!S.SmxRunning) return how;
                return how + (S.MicMuted ? " \u00B7 muted now" : " \u00B7 on now");
            }
        }

        // ---- Open the mixer, beside the Sliders heading

        public bool CanOpen { get { return S.SmxRunning && !Shell.Paused; } }
        public bool PerApp { get { return !S.SmxRunning || Ini.Bool(S.SmxStatus, "PerAppOutput", true); } }
        public bool NoPerApp { get { return !PerApp; } }
        public string IconProblem { get { return S.SmxRunning && ReplaceIcon ? Ini.Get(S.SmxStatus, "IconProblem", "") : ""; } }
        public bool HasIconProblem { get { return IconProblem.Length > 0; } }
        // Windows 11 keeps its speaker inside the wifi and sound button whatever the setting says, so the
        // switch only shows on Windows 10 (Sound Mixer reports which).
        public bool CanReplaceIcon { get { return S.SmxRunning && Ini.Bool(S.SmxStatus, "CanReplaceIcon", false); } }
        public bool HasOutputs { get { return Outputs.Count > 0; } }
        public bool NoOutputs { get { return Outputs.Count == 0; } }

        public string Problem
        {
            get
            {
                if (!S.SmxInstalled) return ""; // the Install banner at the top of the page says so
                if (Shell.Paused) return "The toolkit is paused. Sound Mixer comes back when you resume.";
                return "";
            }
        }
        public bool HasProblem { get { return Problem.Length > 0; } }
    }

    // ------------------------------------------------------------------ Profiles
    // A profile is a snapshot of which tools are on and of each tool's settings file, kept as a small text file:
    //   %LOCALAPPDATA%\OysterToolkit\profiles\<name>.oysterprofile
    //     Name=Couch   Color=#3B6CF6   Order=2   On.leanback=true   On.micmute=false ...
    //     [[leanback]]  then the lines of LeanbackMode\settings.ini as they were, and so on for each tool
    // Switching writes those files back (every tool reloads its settings file when it changes) and turns
    // tools on or off. Lines that only make sense on this PC (where AntiMicroX is, Leanback's own tray icon)
    // are never saved and never overwritten. Before each switch the current setup is kept in
    // profiles\before-switch.txt, so Undo can put it back.

    class Profile
    {
        public string Name = "", Color = "#3B6CF6", File;
        public int Order;
        public readonly Dictionary<string, bool> On = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, List<string>> Parts = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
    }

    static class Profiles
    {
        public const string Ext = ".oysterprofile";
        const string OldExt = ".wutprofile"; // profiles saved before tray 1.98; renamed on first look, still importable
        public static string FileFilter { get { return "Oyster profile (*" + Ext + ")|*" + Ext + ";*" + OldExt; } }
        public static string Dir { get { return Path.Combine(P.Data, "profiles"); } }
        static string UndoFile { get { return Path.Combine(Dir, "before-switch.txt"); } }

        public static readonly string[] Palette = { "#3B6CF6", "#16A37B", "#D98E04", "#E5487A", "#7C5CFF", "#0E8FA3", "#F2643D", "#4B5563" };
        public static readonly string[] Suggestions = { "Desk", "Couch", "Work", "Gaming", "Night" };

        // The settings files a profile holds, and the lines in each that stay as they are on this PC.
        class Part { public string Id; public Func<string> PathOf; public string[] Keep; }
        static readonly Part[] Parts =
        {
            new Part { Id = "leanback", PathOf = delegate { return P.LeanSettings; }, Keep = new[] { "AntiMicroXPath", "AntiMicroXProfile", "ShowTrayIcon" } },
            new Part { Id = "mediatabjump", PathOf = delegate { return P.MtjSettings; }, Keep = new string[0] },
            new Part { Id = "autozoom", PathOf = delegate { return P.AzSettings; }, Keep = new string[0] },
            // Mode= (the focus mode you're in) goes with the profile; the modes and lists themselves are the same in every one.
            new Part { Id = "focusguard", PathOf = delegate { return P.FgSettings; }, Keep = new[] { "ListDownloads" } },
            new Part { Id = "soundmixer", PathOf = delegate { return P.SmxSettings; }, Keep = new[] { "ReplaceWindowsIcon", "KeepIconInView" } },
            new Part { Id = "windowtabs", PathOf = delegate { return P.WtSettings; }, Keep = new string[0] },
            new Part { Id = "gamemode", PathOf = delegate { return P.GmSettings; }, Keep = new string[0] },
        };

        // What's on. Label is used in a profile's summary (null: not listed there).
        class Switch { public string Id, Label; public Func<Snap, bool> Installed, Get; public Action<Shell, bool> Set; }
        static readonly Switch[] Switches =
        {
            new Switch { Id = "leanback", Label = "Leanback Mode", Installed = s => s.LeanInstalled, Get = s => s.LeanEnabled, Set = (sh, on) => sh.SetLeanback(on) },
            new Switch { Id = "mouse", Label = "controller mouse", Installed = s => s.AmxInstalled, Get = s => s.AmxEnabled, Set = (sh, on) => sh.SetMouse(on) },
            new Switch { Id = "mediatabjump", Label = "Media Tab Jump", Installed = s => s.MtjInstalled, Get = s => s.MtjEnabled, Set = (sh, on) => sh.SetMtj(on) },
            new Switch { Id = "glow", Label = null, Installed = s => s.MtjInstalled, Get = s => s.GlowOn, Set = (sh, on) => sh.SetGlowFile(on) },
            new Switch { Id = "autozoom", Label = "AutoZoom", Installed = s => s.AzInstalled, Get = s => s.AzEnabled, Set = (sh, on) => sh.SetAz(on) },
            new Switch { Id = "focusguard", Label = "Focus Guard", Installed = s => s.FgInstalled, Get = s => s.FgEnabled, Set = (sh, on) => sh.SetFocusGuard(on) },
            new Switch { Id = "windowtabs", Label = "Window Tabs", Installed = s => s.WtInstalled, Get = s => s.WtEnabled, Set = (sh, on) => sh.SetWindowTabs(on) },
            new Switch { Id = "gamemode", Label = "Game Mode", Installed = s => s.GmInstalled, Get = s => s.GmEnabled, Set = (sh, on) => sh.SetGameMode(on) },
        };

        static string KeyOf(string raw)
        {
            string t = raw.Trim();
            if (t.Length == 0 || t[0] == '#' || t[0] == ';' || t[0] == '[') return null;
            int eq = t.IndexOf('=');
            return eq > 0 ? t.Substring(0, eq).Trim() : null;
        }

        static bool Kept(Part part, string raw)
        {
            string k = KeyOf(raw);
            if (k == null) return false;
            foreach (var keep in part.Keep) if (keep.Equals(k, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string[] ReadLines(string path)
        {
            try { return File.Exists(path) ? File.ReadAllLines(path) : new string[0]; } catch { return new string[0]; }
        }

        // ---- files

        public static string SafeName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in (name ?? "").Trim())
                if (Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0 && c != '=' && c != '[' && c != ']') sb.Append(c);
            string s = sb.ToString().Trim().TrimEnd('.');
            return s.Length > 40 ? s.Substring(0, 40).Trim() : s;
        }

        public static List<Profile> List()
        {
            var list = new List<Profile>();
            if (Shell.Demo) return list;
            try
            {
                if (Directory.Exists(Dir))
                    foreach (var old in Directory.GetFiles(Dir, "*" + OldExt))
                    {
                        string f = Path.ChangeExtension(old, Ext);
                        try { if (!File.Exists(f)) File.Move(old, f); } catch (Exception ex) { Log.Write("couldn't rename profile " + Path.GetFileName(old) + ": " + ex.Message); }
                    }
                if (Directory.Exists(Dir))
                    foreach (var f in Directory.GetFiles(Dir, "*" + Ext))
                    {
                        var p = Read(f);
                        if (p != null) list.Add(p);
                    }
            }
            catch (Exception ex) { Log.Write("couldn't list profiles: " + ex.Message); }
            list.Sort(delegate(Profile a, Profile b) { int c = a.Order.CompareTo(b.Order); return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return list;
        }

        public static Profile Read(string path)
        {
            var p = new Profile();
            p.File = path;
            string section = null;
            bool any = false;
            string[] lines;
            try { lines = File.ReadAllLines(path); } catch { return null; }
            foreach (var raw in lines)
            {
                string t = raw.Trim();
                if (t.StartsWith("[[") && t.EndsWith("]]") && t.Length > 4)
                {
                    section = t.Substring(2, t.Length - 4).Trim();
                    if (!p.Parts.ContainsKey(section)) p.Parts[section] = new List<string>();
                    any = true;
                    continue;
                }
                if (section != null) { p.Parts[section].Add(raw); continue; }
                string k = KeyOf(raw);
                if (k == null) continue;
                string v = t.Substring(t.IndexOf('=') + 1).Trim();
                if (k.Equals("Name", StringComparison.OrdinalIgnoreCase)) p.Name = SafeName(v);
                else if (k.Equals("Color", StringComparison.OrdinalIgnoreCase)) p.Color = v;
                else if (k.Equals("Order", StringComparison.OrdinalIgnoreCase)) int.TryParse(v, out p.Order);
                else if (k.StartsWith("On.", StringComparison.OrdinalIgnoreCase))
                {
                    p.On[k.Substring(3)] = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase));
                    any = true;
                }
            }
            if (!any) return null; // not a profile
            if (p.Name.Length == 0) p.Name = SafeName(Path.GetFileNameWithoutExtension(path));
            if (p.Name.Length == 0) p.Name = "Profile";
            return p;
        }

        public static bool WriteTo(Profile p, string path)
        {
            if (Shell.Demo) return true;
            var sb = new StringBuilder();
            sb.AppendLine("# Oyster Toolkit profile: which tools are on, and their settings.");
            sb.AppendLine("# Import it on the Profiles page of the toolkit's settings.");
            sb.AppendLine("Name=" + p.Name);
            sb.AppendLine("Color=" + p.Color);
            sb.AppendLine("Order=" + p.Order.ToString(CultureInfo.InvariantCulture));
            foreach (var kv in p.On) sb.AppendLine("On." + kv.Key + "=" + (kv.Value ? "true" : "false"));
            foreach (var kv in p.Parts)
            {
                sb.AppendLine("[[" + kv.Key + "]]");
                foreach (var line in kv.Value) sb.AppendLine(line);
            }
            return WriteText(path, sb.ToString());
        }

        static bool WriteText(string path, string text)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, text);
                    return true;
                }
                catch (IOException) { Thread.Sleep(80); }
                catch (UnauthorizedAccessException) { Thread.Sleep(80); }
            }
            Log.Write("couldn't save " + path);
            return false;
        }

        public static bool Save(Profile p)
        {
            if (Shell.Demo) return true;
            if (p.File == null)
            {
                string baseName = SafeName(p.Name);
                if (baseName.Length == 0) baseName = "Profile";
                string f = Path.Combine(Dir, baseName + Ext);
                for (int i = 2; File.Exists(f); i++) f = Path.Combine(Dir, baseName + " " + i + Ext);
                p.File = f;
            }
            return WriteTo(p, p.File);
        }

        public static void Delete(Profile p)
        {
            if (Shell.Demo || p.File == null) return;
            try { File.Delete(p.File); } catch (Exception ex) { Log.Write("couldn't delete profile: " + ex.Message); }
        }

        // ---- snapshot and switch

        public static Profile Capture(Shell shell, string name)
        {
            shell.Vm.FlushAll();
            shell.Refresh();
            var p = new Profile();
            p.Name = name;
            var s = shell.State;
            foreach (var w in Switches) if (w.Installed(s)) p.On[w.Id] = w.Get(s);
            foreach (var part in Parts)
            {
                string path = part.PathOf();
                if (!File.Exists(path)) continue;
                var lines = new List<string>();
                foreach (var raw in ReadLines(path))
                {
                    string t = raw.Trim();
                    if (t.StartsWith("[[") || Kept(part, raw)) continue;
                    lines.Add(raw);
                }
                p.Parts[part.Id] = lines;
            }
            return p;
        }

        public static void Apply(Shell shell, Profile p, bool keepUndo)
        {
            if (Shell.Demo) return;
            if (Shell.Paused) shell.Resume();
            if (keepUndo)
            {
                var before = Capture(shell, Ini.Get(Ini.Read(P.Settings), "Profile", ""));
                WriteTo(before, UndoFile);
            }
            else shell.Vm.FlushAll();
            Log.Write("switching to profile " + p.Name);

            foreach (var part in Parts)
            {
                List<string> mine;
                if (!p.Parts.TryGetValue(part.Id, out mine)) continue;
                string path = part.PathOf();
                if (!Directory.Exists(Path.GetDirectoryName(path))) continue; // that tool isn't installed here
                var lines = new List<string>();
                foreach (var raw in mine) if (!Kept(part, raw)) lines.Add(raw);
                foreach (var raw in ReadLines(path)) if (Kept(part, raw)) lines.Add(raw);
                string text = string.Join(Environment.NewLine, lines) + Environment.NewLine;
                string now = null;
                try { if (File.Exists(path)) now = File.ReadAllText(path); } catch { }
                if (now != text) WriteText(path, text);
            }

            shell.Refresh();
            var s = shell.State;
            foreach (var w in Switches)
            {
                bool want;
                if (!p.On.TryGetValue(w.Id, out want) || !w.Installed(s) || w.Get(s) == want) continue;
                w.Set(shell, want);
            }
            shell.Refresh();
        }

        public static Profile ReadUndo() { return Shell.Demo || !File.Exists(UndoFile) ? null : Read(UndoFile); }

        // Whether the PC is still set up the way the profile says (tools it doesn't cover are ignored).
        public static bool Matches(Shell shell, Profile p)
        {
            var s = shell.State;
            foreach (var w in Switches)
            {
                bool want;
                if (p.On.TryGetValue(w.Id, out want) && w.Installed(s) && w.Get(s) != want) return false;
            }
            foreach (var part in Parts)
            {
                List<string> mine;
                if (!p.Parts.TryGetValue(part.Id, out mine)) continue;
                string path = part.PathOf();
                if (!File.Exists(path)) continue;
                var want = Values(part, mine);
                var have = Values(part, ReadLines(path));
                if (want.Count != have.Count) return false;
                foreach (var kv in want)
                {
                    string v;
                    if (!have.TryGetValue(kv.Key, out v) || v != kv.Value) return false;
                }
            }
            return true;
        }

        // key -> value; a key that appears on several lines (like Allow=) keeps all of them, in order.
        static Dictionary<string, string> Values(Part part, IEnumerable<string> lines)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in lines)
            {
                string k = KeyOf(raw);
                if (k == null || Kept(part, raw)) continue;
                string t = raw.Trim(), v = t.Substring(t.IndexOf('=') + 1).Trim(), was;
                d[k] = d.TryGetValue(k, out was) ? was + "\n" + v : v;
            }
            return d;
        }

        // A cheap fingerprint of everything a profile covers, so the "changed since saved" check only runs when something changed.
        public static string Fingerprint(Shell shell)
        {
            var sb = new StringBuilder();
            var s = shell.State;
            foreach (var w in Switches) sb.Append(w.Installed(s) && w.Get(s) ? '1' : '0');
            foreach (var part in Parts)
            {
                try { string path = part.PathOf(); sb.Append('|').Append(File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0); }
                catch { }
            }
            return sb.ToString();
        }

        // "Leanback Mode, Media Tab Jump and Sound Mixer on · always Leanback"
        public static string Describe(Profile p)
        {
            var on = new List<string>();
            foreach (var w in Switches)
            {
                bool v;
                if (w.Label != null && p.On.TryGetValue(w.Id, out v) && v) on.Add(w.Label);
            }
            string text;
            if (on.Count == 0) text = "Every tool off";
            else if (on.Count == 1) text = Cap(on[0]) + " on";
            else text = Cap(string.Join(", ", on.GetRange(0, on.Count - 1))) + " and " + on[on.Count - 1] + " on";
            List<string> lean;
            bool leanOn;
            if (p.Parts.TryGetValue("leanback", out lean) && p.On.TryGetValue("leanback", out leanOn) && leanOn)
            {
                string mode = "";
                foreach (var raw in lean) { string k = KeyOf(raw); if (k != null && k.Equals("Mode", StringComparison.OrdinalIgnoreCase)) mode = raw.Substring(raw.IndexOf('=') + 1).Trim(); }
                if (mode.Equals("TV", StringComparison.OrdinalIgnoreCase)) text += " · always Leanback";
                else if (mode.Equals("Normal", StringComparison.OrdinalIgnoreCase)) text += " · always desktop";
            }
            List<string> fg;
            bool fgOn;
            if (p.Parts.TryGetValue("focusguard", out fg) && p.On.TryGetValue("focusguard", out fgOn) && fgOn)
            {
                string id = "";
                foreach (var raw in fg) { string k = KeyOf(raw); if (k != null && k.Equals("Mode", StringComparison.OrdinalIgnoreCase)) id = raw.Substring(raw.IndexOf('=') + 1).Trim().ToLowerInvariant(); }
                if (id.Length > 0 && id != "off")
                    foreach (var m in FgMode.Read(FgList.Modes)) if (m.Id == id) { text += " · " + m.Name + " focus mode"; break; }
            }
            return text;
        }

        static string Cap(string s) { return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        // For the self-test's pictures.
        public static Profile Sample(string name, string color, int order, bool lean, bool mic, string mode)
        {
            var p = new Profile();
            p.Name = name; p.Color = color; p.Order = order;
            p.On["leanback"] = lean; p.On["mouse"] = lean; p.On["mediatabjump"] = true; p.On["glow"] = true; p.On["autozoom"] = !lean;
            p.Parts["leanback"] = new List<string> { "Mode=" + mode };
            return p;
        }
    }

    class ProfileRow : Obs
    {
        readonly ProfilesVm owner;
        bool confirmDelete;
        DispatcherTimer confirmTimer;
        public Profile Data { get; set; }
        public ICommand Use { get; private set; }
        public ICommand SaveHere { get; private set; }
        public ICommand Export { get; private set; }
        public ICommand Delete { get; private set; }
        public ICommand Recolor { get; private set; }

        public ProfileRow(ProfilesVm owner, Profile p)
        {
            this.owner = owner;
            Data = p;
            Use = new Cmd(delegate { owner.Switch(this); });
            SaveHere = new Cmd(delegate { owner.Overwrite(this); });
            Export = new Cmd(delegate { owner.Export(this); });
            Recolor = new Cmd(delegate { owner.Recolor(this); });
            Delete = new Cmd(delegate
            {
                if (confirmDelete) { owner.Remove(this); return; }
                confirmDelete = true;
                RaiseAll();
                if (confirmTimer == null)
                {
                    confirmTimer = new DispatcherTimer();
                    confirmTimer.Interval = TimeSpan.FromSeconds(4);
                    confirmTimer.Tick += delegate { confirmTimer.Stop(); confirmDelete = false; RaiseAll(); };
                }
                confirmTimer.Stop();
                confirmTimer.Start();
            });
        }

        public string Name { get { return Data.Name; } }
        public string Initial { get { return Data.Name.Length > 0 ? Data.Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public Brush Tile { get { return Theme.Brush(Data.Color); } }
        public string Summary { get { return Profiles.Describe(Data); } }
        public bool IsActive { get { return string.Equals(owner.ActiveName, Data.Name, StringComparison.OrdinalIgnoreCase); } }
        public bool NotActive { get { return !IsActive; } }
        public bool Edited { get { return IsActive && owner.ActiveEdited; } }
        public string StatusText { get { return Edited ? "In use, changed" : "In use"; } }
        public string DeleteText { get { return confirmDelete ? "Delete for good?" : "Delete"; } }
        public string Aria { get { return Data.Name + (IsActive ? ", in use" : "") + ". " + Summary; } }
    }

    class Chip
    {
        public string Label { get; set; }
        public ICommand Pick { get; set; }
    }

    class ProfilesVm : Obs
    {
        readonly Shell shell;
        string newName = "", note = "", fingerprint;
        bool canUndo;
        public string ActiveName { get; private set; }
        public bool ActiveEdited { get; private set; }
        public ObservableCollection<ProfileRow> Rows { get; private set; }
        public ObservableCollection<Chip> Suggestions { get; private set; }
        public ICommand SaveNew { get; private set; }
        public ICommand Import { get; private set; }
        public ICommand Undo { get; private set; }

        public ProfilesVm(Shell shell)
        {
            this.shell = shell;
            ActiveName = "";
            Rows = new ObservableCollection<ProfileRow>();
            Suggestions = new ObservableCollection<Chip>();
            SaveNew = new Cmd(AddNew);
            Import = new Cmd(ImportFile);
            Undo = new Cmd(UndoSwitch);
        }

        public void Load()
        {
            Rows.Clear();
            foreach (var p in Profiles.List()) Rows.Add(new ProfileRow(this, p));
            if (!Shell.Demo) ActiveName = Ini.Get(Ini.Read(P.Settings), "Profile", "");
            Changed(true);
        }

        public void Sample()
        {
            Rows.Clear();
            Rows.Add(new ProfileRow(this, Profiles.Sample("Desk", "#3B6CF6", 1, false, true, "Normal")));
            Rows.Add(new ProfileRow(this, Profiles.Sample("Couch", "#7C5CFF", 2, true, false, "Auto")));
            Rows.Add(new ProfileRow(this, Profiles.Sample("Work", "#16A37B", 3, false, true, "Normal")));
            ActiveName = "Couch";
            Changed(false);
        }

        // Called about once a second: notices when the PC no longer matches the profile in use.
        public void Check()
        {
            if (Shell.Demo) return;
            string fp = Profiles.Fingerprint(shell) + "|" + ActiveName;
            if (fp == fingerprint) return;
            fingerprint = fp;
            Profile active = Find(ActiveName);
            bool edited = active != null && !Profiles.Matches(shell, active);
            if (edited == ActiveEdited) return;
            ActiveEdited = edited;
            Changed(false);
        }

        void Changed(bool recheck)
        {
            if (recheck) fingerprint = null;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Rows) used.Add(r.Name);
            Suggestions.Clear();
            foreach (var s in Profiles.Suggestions)
            {
                if (used.Contains(s)) continue;
                string name = s;
                var c = new Chip();
                c.Label = name;
                c.Pick = new Cmd(delegate { NewName = name; });
                Suggestions.Add(c);
            }
            foreach (var r in Rows) r.RaiseAll();
            RaiseAll();
            shell.Fvm.Refresh();
            if (recheck) Check();
        }

        Profile Find(string name)
        {
            foreach (var r in Rows) if (string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)) return r.Data;
            return null;
        }

        void SetActive(string name)
        {
            ActiveName = name ?? "";
            ActiveEdited = false;
            Ini.Update(P.Settings, Ini.Pairs("Profile", ActiveName));
        }

        public bool HasProfiles { get { return Rows.Count > 0; } }
        public bool NoProfiles { get { return Rows.Count == 0; } }
        public bool HasSuggestions { get { return Suggestions.Count > 0; } }
        public string Note { get { return note; } }
        public bool HasNote { get { return note.Length > 0; } }
        public bool CanUndo { get { return canUndo; } }
        public string NewName { get { return newName; } set { newName = value ?? ""; RaiseAll(); } }
        public string SaveText
        {
            get
            {
                string n = Profiles.SafeName(newName);
                return n.Length > 0 && Find(n) != null ? "Replace " + Find(n).Name : "Save";
            }
        }
        public string ActiveText
        {
            get
            {
                if (ActiveName.Length == 0 || Find(ActiveName) == null) return "No profile in use";
                return ActiveEdited ? ActiveName + ", changed" : ActiveName;
            }
        }

        void Say(string text, bool undo)
        {
            note = text;
            canUndo = undo;
        }

        public void Switch(ProfileRow row)
        {
            Profiles.Apply(shell, row.Data, true);
            SetActive(row.Name);
            Say("Switched to " + row.Name + ".", !Shell.Demo);
            Changed(true);
        }

        public void SwitchTo(string name)
        {
            Profile p = Find(Profiles.SafeName(name));
            if (p == null) { Log.Write("no profile called " + name); return; }
            foreach (var r in Rows) if (r.Data == p) { Switch(r); return; }
        }

        void UndoSwitch()
        {
            var before = Profiles.ReadUndo();
            if (before == null) { Say("", false); RaiseAll(); return; }
            Profiles.Apply(shell, before, false);
            SetActive(Find(before.Name) != null ? before.Name : "");
            Say("Back to how it was.", false);
            Changed(true);
        }

        void AddNew()
        {
            string name = Profiles.SafeName(newName);
            if (name.Length == 0) name = Suggestions.Count > 0 ? Suggestions[0].Label : "Profile " + (Rows.Count + 1);
            Profile old = Find(name);
            var p = Profiles.Capture(shell, old != null ? old.Name : name);
            if (old != null) { p.Color = old.Color; p.Order = old.Order; p.File = old.File; }
            else
            {
                int max = 0;
                foreach (var r in Rows) max = Math.Max(max, r.Data.Order);
                p.Order = max + 1;
                p.Color = Profiles.Palette[Rows.Count % Profiles.Palette.Length];
            }
            if (!Profiles.Save(p)) { Say("Couldn’t save the profile. The log has the details.", false); RaiseAll(); return; }
            if (old != null) { foreach (var r in Rows) if (r.Data == old) r.Data = p; }
            else Rows.Add(new ProfileRow(this, p));
            SetActive(p.Name);
            newName = "";
            Say(old != null ? "Saved your current setup to " + p.Name + "." : "Saved " + p.Name + ". Change things, save another, then switch between them.", false);
            Changed(true);
        }

        public void Overwrite(ProfileRow row)
        {
            var p = Profiles.Capture(shell, row.Name);
            p.Color = row.Data.Color; p.Order = row.Data.Order; p.File = row.Data.File;
            if (!Profiles.Save(p)) { Say("Couldn’t save the profile. The log has the details.", false); RaiseAll(); return; }
            row.Data = p;
            SetActive(p.Name);
            Say("Saved your current setup to " + p.Name + ".", false);
            Changed(true);
        }

        public void Recolor(ProfileRow row)
        {
            int i = Array.IndexOf(Profiles.Palette, row.Data.Color.ToUpperInvariant());
            row.Data.Color = Profiles.Palette[(i + 1) % Profiles.Palette.Length];
            Profiles.Save(row.Data);
            row.RaiseAll();
            shell.Fvm.Refresh();
        }

        public void Remove(ProfileRow row)
        {
            Profiles.Delete(row.Data);
            Rows.Remove(row);
            if (row.IsActive) SetActive("");
            Say("Deleted " + row.Name + ".", false);
            Changed(true);
        }

        public void Export(ProfileRow row)
        {
            if (Shell.Demo) return;
            var dlg = new SaveFileDialog();
            dlg.Title = "Export " + row.Name;
            dlg.FileName = Profiles.SafeName(row.Name) + Profiles.Ext;
            dlg.Filter = "Oyster profile (*" + Profiles.Ext + ")|*" + Profiles.Ext;
            if (dlg.ShowDialog() != true) return;
            Say(Profiles.WriteTo(row.Data, dlg.FileName) ? "Exported " + row.Name + "." : "Couldn’t export " + row.Name + ".", false);
            RaiseAll();
        }

        void ImportFile()
        {
            if (Shell.Demo) return;
            var dlg = new OpenFileDialog();
            dlg.Title = "Import a profile";
            dlg.Filter = Profiles.FileFilter + "|All files (*.*)|*.*";
            if (dlg.ShowDialog() != true) return;
            var p = Profiles.Read(dlg.FileName);
            if (p == null) { Say("That file isn’t a toolkit profile.", false); RaiseAll(); return; }
            string baseName = p.Name, name = baseName;
            for (int i = 2; Find(name) != null; i++) name = baseName + " " + i;
            p.Name = name;
            p.File = null;
            int max = 0;
            foreach (var r in Rows) max = Math.Max(max, r.Data.Order);
            p.Order = max + 1;
            if (!Profiles.Save(p)) { Say("Couldn’t import the profile. The log has the details.", false); RaiseAll(); return; }
            Rows.Add(new ProfileRow(this, p));
            Say("Imported " + p.Name + ". Switch to it when you’re ready.", false);
            Changed(true);
        }
    }

    // ------------------------------------------------------------------ Focus Guard sessions

    // A focus session, as session.ini holds it. The toolkit tray app writes it when you start, pause or stop one;
    // Focus Guard only rewrites it to keep a locked session as it was. Times are UTC, so a change of time zone or
    // summer time doesn't move them. The same class is in FocusGuard.cs (Session): keep the two in step.
    //   Kind=focus or pomodoro      Start=<UTC start>         Minutes=<length of a plain focus session>
    //   Work=, Break=, Rounds=      the Pomodoro: minutes of work, minutes of break, and how many work periods
    //   BlockBreaks=true            keep blocking during breaks
    //   Locked=true                 can't be stopped, paused or changed until it ends
    //   PausedAt=<UTC>              set while paused;  PausedMs= time paused before;  SkipMs= time skipped ahead
    //   Mode=<id>                   the focus mode it blocks with
    //   List=, Site=, App=          a locked session's own copy of what it blocks
    //   LockedUntil=<UTC>           for the uninstaller (written, never read)
    class FgSession
    {
        public const long MaxLockMs = 12L * 3600 * 1000;   // a lock never holds longer than this, whatever the file says
        const string Stamp = "yyyy-MM-ddTHH:mm:ss.fffZ";

        public string Kind = "focus";
        public DateTime StartUtc;
        public int Minutes = 50, Work = 25, Break = 5, Rounds = 4;
        public bool BlockBreaks, Locked;
        public DateTime PausedAtUtc = DateTime.MinValue;
        public long PausedMs, SkipMs;
        public string Mode = "";
        public List<string> Lists = new List<string>();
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

        public static FgSession Read(string path)
        {
            try { return File.Exists(path) ? Parse(File.ReadAllLines(path)) : null; }
            catch { return null; }
        }

        public static FgSession Parse(string[] lines)
        {
            var s = new FgSession();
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
                    case "blockbreaks": s.BlockBreaks = v.Length > 0 && !IsFalse(v); break;
                    case "locked": s.Locked = v.Length > 0 && !IsFalse(v); break;
                    case "pausedat": if (!Time(v, out s.PausedAtUtc)) s.PausedAtUtc = DateTime.MinValue; break;
                    case "pausedms": long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out s.PausedMs); break;
                    case "skipms": long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out s.SkipMs); break;
                    case "mode": s.Mode = v.ToLowerInvariant(); break;
                    case "list": { string l = v.ToLowerInvariant(); if (l.Length > 0 && !s.Lists.Contains(l)) s.Lists.Add(l); break; }
                    case "site": { string c = FgSites.Clean(v); if (c.Length > 0 && !s.Sites.Contains(c)) s.Sites.Add(c); break; }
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

        static bool IsFalse(string v) { v = v.ToLowerInvariant(); return v == "false" || v == "0" || v == "no" || v == "off"; }

        static int Num(string v, int min, int max, int fallback)
        {
            int n;
            if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return fallback;
            return Math.Max(min, Math.Min(max, n));
        }
    }

    // Sites on a block list, and the address in a browser's address bar.
    static class FgSites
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

    // A Focus Guard block list: one that comes with it (presets\<id>.txt, your changes in lists\<id>.txt as +site and
    // -site lines, the bigger part it can download in downloads\<id>.txt), or one of your own (lists\<id>.txt with
    // "# Name: ..." at the top). The same files are read by Focus Guard (BlockList in FocusGuard.cs): keep the two in step.
    class FgList
    {
        public string Id = "", Name = "", Color = "", About = "", Credit = "";
        public bool Preset;
        public int Order = 1000;
        public readonly List<string> Base = new List<string>();        // the preset's own sites, or all of a list of your own
        public readonly List<string> Got = new List<string>();         // downloaded (presets only)
        public readonly List<string> Added = new List<string>(), Removed = new List<string>();   // your changes to a preset
        public readonly List<string> Urls = new List<string>();        // where the bigger part comes from
        public DateTime GotAt = DateTime.MinValue;

        public static string Dir(string sub) { return Path.Combine(P.FgDir, sub); }
        public static string Modes { get { return Path.Combine(P.FgDir, "modes.ini"); } }

        public bool Edited { get { return Added.Count > 0 || Removed.Count > 0; } }

        // Everything it blocks or keeps open, in order.
        public List<string> Entries
        {
            get
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var all = new List<string>();
                var drop = new HashSet<string>(Removed, StringComparer.Ordinal);
                foreach (var list in new[] { Base, Got, Added })
                    foreach (string e in list) if (!drop.Contains(e) && seen.Add(e)) all.Add(e);
                return all;
            }
        }
        public int Count { get { int n = 0; foreach (string e in Entries) if (!e.StartsWith("!")) n++; return n; } }

        public static string Header(string line, string key)
        {
            string t = line.Trim();
            if (!t.StartsWith("#")) return null;
            t = t.Substring(1).Trim();
            return t.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase) ? t.Substring(key.Length + 1).Trim() : null;
        }

        // A line as a list holds it: a site, or ! and a site ("0.0.0.0 site" from a hosts file too). "" if it isn't one.
        public static string Entry(string line)
        {
            string t = (line ?? "").Trim();
            if (t.Length == 0 || t[0] == '#') return "";
            if (t.StartsWith("0.0.0.0 ") || t.StartsWith("127.0.0.1 ") || t.StartsWith("0.0.0.0\t") || t.StartsWith("127.0.0.1\t"))
            {
                t = t.Substring(t.IndexOfAny(new[] { ' ', '\t' })).Trim();
                int hash = t.IndexOf('#');
                if (hash >= 0) t = t.Substring(0, hash).Trim();
                if (t == "localhost" || t.StartsWith("0.0.0.0")) return "";
            }
            if (t.Length == 0) return "";
            bool allow = t[0] == '!';
            string site = FgSites.Clean(allow ? t.Substring(1) : t);
            return site.Length == 0 ? "" : (allow ? "!" : "") + site;
        }

        static string[] Lines(string path)
        {
            try { return File.Exists(path) ? File.ReadAllLines(path) : null; } catch { return null; }
        }

        public static FgList Load(string id)
        {
            string[] preset = Lines(Path.Combine(Dir("presets"), id + ".txt"));
            string[] own = Lines(Path.Combine(Dir("lists"), id + ".txt"));
            if (preset == null && own == null) return null;
            var b = new FgList();
            b.Id = id;
            if (preset != null)
            {
                b.Preset = true;
                b.Headers(preset);
                Fill(b.Base, preset);
                string path = Path.Combine(Dir("downloads"), id + ".txt");
                string[] got = Lines(path);
                if (got != null) { Fill(b.Got, got); try { b.GotAt = File.GetLastWriteTimeUtc(path); } catch { } }
                if (own != null)
                    foreach (string line in own)
                    {
                        string t = line.Trim();
                        if (t.Length < 2 || (t[0] != '+' && t[0] != '-')) continue;
                        string e = Entry(t.Substring(1));
                        if (e.Length == 0) continue;
                        var into = t[0] == '+' ? b.Added : b.Removed;
                        if (!into.Contains(e)) into.Add(e);
                    }
            }
            else
            {
                b.Headers(own);
                Fill(b.Base, own);
            }
            if (b.Name.Length == 0) b.Name = id;
            return b;
        }

        static void Fill(List<string> into, string[] lines)
        {
            var seen = new HashSet<string>(into, StringComparer.Ordinal);
            foreach (string line in lines) { string e = Entry(line); if (e.Length > 0 && seen.Add(e)) into.Add(e); }
        }

        void Headers(string[] lines)
        {
            foreach (string line in lines)
            {
                string t = line.Trim();
                if (t.Length == 0) continue;
                if (t[0] != '#') break;
                string v;
                if ((v = Header(t, "Name")) != null) Name = v;
                else if ((v = Header(t, "Color")) != null) Color = v;
                else if ((v = Header(t, "About")) != null) About = v;
                else if ((v = Header(t, "Credit")) != null) Credit = v;
                else if ((v = Header(t, "Download")) != null) { if (v.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) Urls.Add(v); }
                else if ((v = Header(t, "Order")) != null) int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out Order);
            }
        }

        // Every list: the presets that came with Focus Guard, then your own, in their order.
        public static List<FgList> LoadAll()
        {
            var ids = new List<string>();
            foreach (var sub in new[] { "presets", "lists" })
            {
                try
                {
                    if (!Directory.Exists(Dir(sub))) continue;
                    foreach (var f in Directory.GetFiles(Dir(sub), "*.txt"))
                    {
                        string id = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                        if (!ids.Contains(id)) ids.Add(id);
                    }
                }
                catch { }
            }
            var all = new List<FgList>();
            foreach (string id in ids) { var b = Load(id); if (b != null) all.Add(b); }
            Sort(all);
            return all;
        }

        public static void Sort(List<FgList> all)
        {
            all.Sort(delegate(FgList a, FgList b)
            {
                if (a.Preset != b.Preset) return a.Preset ? -1 : 1;
                int c = a.Order.CompareTo(b.Order);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
        }

        // Saves your side of it: a preset's changes, or the whole of a list of your own.
        public void Save()
        {
            if (Shell.Demo) return;
            var lines = new List<string>();
            if (Preset)
            {
                lines.Add("# Your changes to the " + Name + " list: + adds a site, - takes one off.");
                foreach (string e in Added) lines.Add("+" + e);
                foreach (string e in Removed) lines.Add("-" + e);
            }
            else
            {
                lines.Add("# Name: " + Name.Replace("\r", " ").Replace("\n", " "));
                if (Color.Length > 0) lines.Add("# Color: " + Color);
                lines.Add("# Order: " + Order.ToString(CultureInfo.InvariantCulture));
                lines.AddRange(Base);
            }
            string path = Path.Combine(Dir("lists"), Id + ".txt");
            try
            {
                Directory.CreateDirectory(Dir("lists"));
                if (Preset && !Edited) { if (File.Exists(path)) File.Delete(path); return; }
                string tmp = path + ".tmp";
                File.WriteAllLines(tmp, lines.ToArray());
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch (Exception ex) { Log.Write("Focus Guard: couldn't save the list " + Id + ": " + ex.Message); }
        }

        public void Delete()
        {
            if (Shell.Demo || Preset) return;
            try { File.Delete(Path.Combine(Dir("lists"), Id + ".txt")); } catch { }
        }

        // Fetches the bigger part of a preset (the open lists named in its "# Download:" lines) into downloads\<id>.txt.
        // The tray app does this, not Focus Guard, which never goes online. True if it got something.
        public bool Fetch()
        {
            if (Urls.Count == 0 || Shell.Demo) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var got = new List<string>();
            int ok = 0;
            foreach (string url in Urls)
            {
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "OysterToolkit/" + Program.Version;
                        wc.Encoding = Encoding.UTF8;
                        string text = wc.DownloadString(url);
                        int before = got.Count;
                        foreach (string line in text.Split('\n'))
                        {
                            string e = Entry(line);
                            if (e.Length == 0 || e.StartsWith("!") || e.IndexOf('/') >= 0) continue;
                            if (e.StartsWith("www.")) e = e.Substring(4);
                            if (seen.Add(e)) got.Add(e);
                        }
                        if (got.Count > before) ok++;
                    }
                }
                catch (Exception ex) { Log.Write("Focus Guard: couldn't download " + url + ": " + ex.Message); }
            }
            if (ok == 0 || got.Count < 10) return false;
            // A site under one that's already there adds nothing: leave it out, so the file stays small.
            var kept = new List<string>();
            foreach (string e in got)
            {
                bool covered = false;
                for (int dot = e.IndexOf('.'); dot >= 0 && e.IndexOf('.', dot + 1) >= 0; dot = e.IndexOf('.', dot + 1))
                    if (seen.Contains(e.Substring(dot + 1))) { covered = true; break; }
                if (!covered) kept.Add(e);
            }
            kept.Sort(StringComparer.Ordinal);
            var lines = new List<string>();
            lines.Add("# Downloaded by Oyster Toolkit on " + DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " for the " + Name + " list. Replaced on the next download.");
            foreach (string url in Urls) lines.Add("# From: " + url);
            if (Credit.Length > 0) lines.Add("# " + Credit);
            lines.AddRange(kept);
            string path = Path.Combine(Dir("downloads"), Id + ".txt");
            try
            {
                Directory.CreateDirectory(Dir("downloads"));
                string tmp = path + ".tmp";
                File.WriteAllLines(tmp, lines.ToArray());
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                Log.Write("Focus Guard: downloaded " + kept.Count + " sites for the " + Name + " list");
                return true;
            }
            catch (Exception ex) { Log.Write("Focus Guard: couldn't save " + path + ": " + ex.Message); return false; }
        }
    }

    // A focus mode: a name, the lists it blocks and the apps it blocks, in modes.ini. Focus Guard reads the same
    // file (Mode in FocusGuard.cs, with the same three built-in modes when there's none): keep the two in step.
    class FgMode
    {
        public string Id = "", Name = "";
        public List<string> Lists = new List<string>();
        public List<string> Apps = new List<string>();

        public static List<FgMode> Defaults()
        {
            return new List<FgMode> { Make("work", "Work", "social,news,video,mine"), Make("study", "Study", "social,video,gaming,mine"),
                Make("deep", "Deep focus", "social,news,video,gaming,shopping,mine") };
        }

        static FgMode Make(string id, string name, string lists)
        {
            var m = new FgMode();
            m.Id = id; m.Name = name;
            m.Lists.AddRange(lists.Split(','));
            return m;
        }

        public static List<FgMode> Read(string path)
        {
            string[] lines;
            try { if (!File.Exists(path)) return Defaults(); lines = File.ReadAllLines(path); } catch { return Defaults(); }
            var all = new List<FgMode>();
            FgMode m = null;
            foreach (string raw in lines)
            {
                string t = raw.Trim();
                if (t.Length == 0 || t[0] == '#' || t[0] == ';') continue;
                if (t[0] == '[' && t.EndsWith("]"))
                {
                    string id = t.Substring(1, t.Length - 2).Trim().ToLowerInvariant();
                    m = null;
                    if (id.Length == 0 || id == "off" || all.Exists(x => x.Id == id)) continue;
                    m = new FgMode(); m.Id = id; m.Name = id;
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

        public static void Write(string path, List<FgMode> all)
        {
            if (Shell.Demo) return;
            var b = new StringBuilder();
            b.AppendLine("# Focus Guard modes, written by the Oyster Toolkit tray app. Lists= are block lists (presets\\ and lists\\), Apps= process names.");
            foreach (var m in all)
            {
                b.AppendLine();
                b.AppendLine("[" + m.Id + "]");
                b.AppendLine("Name=" + m.Name.Replace("\r", " ").Replace("\n", " "));
                b.AppendLine("Lists=" + string.Join(",", m.Lists.ToArray()));
                b.AppendLine("Apps=" + string.Join(",", m.Apps.ToArray()));
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, b.ToString());
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch (Exception ex) { Log.Write("Focus Guard: couldn't save modes.ini: " + ex.Message); }
        }
    }

    // ------------------------------------------------------------------ Focus Guard page

    // A site on the block list, or a popular one you can add with a click.
    class FgSite : Obs
    {
        public string Site { get; set; }
        public string Label { get; set; }
        public ICommand Remove { get; set; }
        public ICommand Pick { get; set; }
        public Func<bool> GetLocked;
        public bool CanRemove { get { return GetLocked == null || !GetLocked(); } }
        public bool Locked { get { return !CanRemove; } }
    }

    // An app on the Focus Guard page: one it held back recently, or one on the always / never lists.
    class FgApp : Obs
    {
        public string ProcName { get; set; }
        public string Name { get; set; }
        public string Meta { get; set; }
        public ICommand Allow { get; set; }
        public ICommand Never { get; set; }
        public ICommand Remove { get; set; }
        public Func<bool> GetLocked;     // on the block list: a locked session keeps it there
        public bool CanRemove { get { return GetLocked == null || !GetLocked(); } }
        public bool Locked { get { return !CanRemove; } }
        public string Mono { get { return Name.Length > 0 ? Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public ImageSource AppIcon { get { return AppIcons.For(ProcName, null); } }
        public bool NoIcon { get { return AppIcon == null; } }
        public Brush Tile { get { return AppIcon != null ? Brushes.Transparent : SmVm.TileFor(ProcName); } }
    }

    // A focus mode on the Focus Guard page: in the hero (pick the mode you're in) or above the lists (pick one to edit).
    class FgChip : Obs
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Sub { get; set; }
        public bool IsCurrent { get; set; }
        public bool NotCurrent { get { return !IsCurrent; } }
        public ICommand Pick { get; set; }
        public string Aria { get { return Name + (string.IsNullOrEmpty(Sub) ? "" : ", " + Sub) + (IsCurrent ? ", on" : ""); } }
    }

    // A block list on the Focus Guard page: ticked when the mode being edited blocks it.
    class FgListTile : Obs
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string CountText { get; set; }
        public string Color { get; set; }
        public bool IsEditing { get; set; }
        public bool InMode;
        public bool CanToggle { get; set; }
        public Action<bool> Toggled;
        public ICommand Edit { get; set; }
        public bool IsOn { get { return InMode; } set { if (value == InMode) return; InMode = value; Raise(); if (Toggled != null) Toggled(value); } }
        public string Mono
        {
            get
            {
                switch (Id) { case "adult": return "18"; case "shopping": return "$"; case "gambling": return "%"; case "mine": return "M"; }
                return string.IsNullOrEmpty(Name) ? "?" : Name.Substring(0, 1).ToUpperInvariant();
            }
        }
        public Brush Tile { get { return Theme.Brush(Theme.WhiteOn(Theme.Parse(string.IsNullOrEmpty(Color) ? "#4B5563" : Color, Theme.Parse("#4B5563", Colors.Gray)), 4.5)); } }
        public string EditText { get { return IsEditing ? "Close" : "Edit"; } }
        public string Aria { get { return Name + ", " + CountText; } }
    }

    class FocusVm : Obs
    {
        readonly Shell shell;
        readonly Debounce save;
        readonly List<string> other = new List<string>(); // comments and other settings, kept as they are
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int heldToday;
        string lastHeld = "";
        public ObservableCollection<FgApp> Recent { get; private set; }
        public ObservableCollection<FgApp> Allowed { get; private set; }
        public ObservableCollection<FgApp> Nevers { get; private set; }
        public ObservableCollection<FgApp> BlockApps { get; private set; }
        public ICommand AddAllow { get; private set; }
        public ICommand AddNever { get; private set; }
        public ICommand AddBlockApp { get; private set; }
        public ICommand StartCmd { get; private set; }
        public ICommand StopCmd { get; private set; }
        public ICommand PauseCmd { get; private set; }
        public ICommand SkipCmd { get; private set; }

        FgSession session;            // the session that's running, as session.ini says (null: none)
        readonly DispatcherTimer clock = new DispatcherTimer();
        readonly DispatcherTimer disarm = new DispatcherTimer();
        bool armed;                   // Start was clicked once with Lock on: the next click locks it
        int blockedThisSession;

        public FocusVm(Shell shell)
        {
            this.shell = shell;
            save = new Debounce(250, Save);
            Recent = new ObservableCollection<FgApp>();
            Allowed = new ObservableCollection<FgApp>();
            Nevers = new ObservableCollection<FgApp>();
            BlockApps = new ObservableCollection<FgApp>();
            InitLists();
            AddAllow = new Cmd(delegate { PickApp(true); });
            AddNever = new Cmd(delegate { PickApp(false); });
            AddBlockApp = new Cmd(PickBlockApp);
            StartCmd = new Cmd(StartClicked);
            StopCmd = new Cmd(StopSession);
            PauseCmd = new Cmd(PauseSession);
            SkipCmd = new Cmd(SkipPhase);
            clock.Interval = TimeSpan.FromSeconds(1);
            clock.Tick += delegate { Tick(); };
            disarm.Interval = TimeSpan.FromSeconds(4);
            disarm.Tick += delegate { disarm.Stop(); armed = false; Raise("StartText"); Raise("StartHint"); };
        }

        Snap S { get { return shell.State; } }

        public void Load()
        {
            other.Clear();
            Allowed.Clear();
            Nevers.Clear();
            var oldSites = new List<string>();
            var oldApps = new List<string>();
            values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = new string[0];
            try { if (File.Exists(P.FgSettings)) lines = File.ReadAllLines(P.FgSettings); } catch { }
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq > 0 && !line.StartsWith("#") && !line.StartsWith(";"))
                {
                    string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                    if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) value = value.Substring(0, value.Length - 4);
                    if (key.Equals("Allow", StringComparison.OrdinalIgnoreCase)) { if (value.Length > 0 && Find(Allowed, value) == null) Allowed.Add(Listed(value, AzVm.FriendlyName(value), true)); continue; }
                    if (key.Equals("Never", StringComparison.OrdinalIgnoreCase)) { if (value.Length > 0 && Find(Nevers, value) == null) Nevers.Add(Listed(value, AzVm.FriendlyName(value), false)); continue; }
                    // Before there were modes: one list of sites and apps. LoadLists moves them into My sites and the modes.
                    if (key.Equals("BlockSite", StringComparison.OrdinalIgnoreCase)) { string c = FgSites.Clean(value); if (c.Length > 0 && !oldSites.Contains(c)) oldSites.Add(c); continue; }
                    if (key.Equals("BlockApp", StringComparison.OrdinalIgnoreCase)) { if (value.Length > 0 && !oldApps.Contains(value)) oldApps.Add(value); continue; }
                    values[key] = value;
                }
                other.Add(raw);
            }
            LoadLists(oldSites, oldApps);
            LoadSession();
            ListsChanged();
            LoadRecent();
            FetchSoon();
        }

        // recent.txt: <time>|<process>|<app name>|typing or never, newest last.
        public void LoadRecent()
        {
            Recent.Clear();
            heldToday = 0;
            lastHeld = "";
            string[] lines = new string[0];
            try { if (File.Exists(P.FgRecent)) lines = File.ReadAllLines(P.FgRecent); } catch { }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                var f = lines[i].Split('|');
                if (f.Length < 4) continue;
                DateTime at;
                if (!DateTime.TryParseExact(f[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out at)) continue;
                if (at.Date == DateTime.Today) heldToday++;
                if (lastHeld.Length == 0) lastHeld = f[2] + " at " + at.ToString("t", CultureInfo.CurrentCulture);
                AddRecent(f[1], f[2], at, f[3], seen);
            }
            RaiseAll();
        }

        void AddRecent(string proc, string name, DateTime at, string why, HashSet<string> seen)
        {
            if (Recent.Count >= 6 || !seen.Add(proc) || Find(Allowed, proc) != null) return;
            var a = new FgApp();
            a.ProcName = proc;
            a.Name = name;
            a.Meta = (at.Date == DateTime.Today ? at.ToString("t", CultureInfo.CurrentCulture) : at.ToString("d MMM", CultureInfo.CurrentCulture) + ", " + at.ToString("t", CultureInfo.CurrentCulture))
                + (why == "never" ? " · never in front" : " · while you were typing");
            a.Allow = new Cmd(delegate { Move(proc, name, true); });
            a.Never = new Cmd(delegate { Move(proc, name, false); });
            Recent.Add(a);
        }

        public void Sample()
        {
            heldToday = 3;
            lastHeld = "Discord at 3:42 PM";
            var seen = new HashSet<string>();
            AddRecent("Discord", "Discord", DateTime.Today.AddHours(15.7), "typing", seen);
            AddRecent("Setup", "Steam Setup", DateTime.Today.AddHours(11.2), "typing", seen);
            AddRecent("OneDrive", "Microsoft OneDrive", DateTime.Today.AddDays(-1).AddHours(9.5), "never", seen);
            Allowed.Add(Listed("KeePassXC", "KeePassXC", true));
            Nevers.Add(Listed("OneDrive", "Microsoft OneDrive", false));
            SampleLists();
            // A Pomodoro seven minutes into its first round.
            var demo = new FgSession();
            demo.Kind = "pomodoro"; demo.Work = 25; demo.Break = 5; demo.Rounds = 4;
            demo.StartUtc = DateTime.UtcNow.AddMinutes(-7).AddSeconds(-18);
            demo.Mode = "work";
            session = demo;
            blockedThisSession = 2;
            RaiseAll();
        }

        static FgApp Find(ObservableCollection<FgApp> list, string proc)
        {
            foreach (var a in list) if (a.ProcName.Equals(proc, StringComparison.OrdinalIgnoreCase)) return a;
            return null;
        }

        FgApp Listed(string proc, string name, bool allow)
        {
            var a = new FgApp();
            a.ProcName = proc;
            a.Name = name;
            a.Meta = proc + ".exe";
            a.Remove = new Cmd(delegate
            {
                var list = allow ? Allowed : Nevers;
                var found = Find(list, proc);
                if (found != null) list.Remove(found);
                Log.Write("Focus Guard: removed " + proc + " from " + (allow ? "always allow" : "never in front"));
                Changed();
            });
            return a;
        }

        // Puts an app on one list (and off the other).
        void Move(string proc, string name, bool allow)
        {
            var from = allow ? Nevers : Allowed;
            var to = allow ? Allowed : Nevers;
            var f = Find(from, proc);
            if (f != null) from.Remove(f);
            if (Find(to, proc) == null) to.Add(Listed(proc, name, allow));
            if (allow) { var r = Find(Recent, proc); if (r != null) Recent.Remove(r); }
            Log.Write("Focus Guard: " + proc + (allow ? " may always come to the front" : " never comes to the front"));
            Changed();
        }

        void Changed() { save.Kick(); RaiseAll(); }
        public void Flush() { save.Flush(); }

        void Save()
        {
            if (Shell.Demo || !Fg.Installed) return;
            var lines = new List<string>(other);
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith("#") || t.StartsWith(";")) continue;
                int eq = t.IndexOf('=');
                if (eq <= 0) continue;
                string k = t.Substring(0, eq).Trim(), v;
                if (values.TryGetValue(k, out v)) { lines[i] = k + "=" + v; done.Add(k); }
            }
            foreach (var kv in values) if (!done.Contains(kv.Key)) lines.Add(kv.Key + "=" + kv.Value);
            foreach (var a in Allowed) lines.Add("Allow=" + a.ProcName);
            foreach (var a in Nevers) lines.Add("Never=" + a.ProcName);
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(P.FgDir);
                    File.WriteAllText(P.FgSettings, string.Join(Environment.NewLine, lines) + Environment.NewLine);
                    shell.NoteOwnWrite(P.FgSettings);
                    return;
                }
                catch (IOException) { Thread.Sleep(80); }
                catch (UnauthorizedAccessException) { Thread.Sleep(80); }
            }
            Log.Write("couldn't save " + P.FgSettings);
        }

        void Put(string key, string value)
        {
            if (Ini.Get(values, key, null) == value) return;
            values[key] = value;
            Changed();
        }

        public double TypingSeconds
        {
            get { return Math.Max(1, Math.Min(5, Ini.Num(values, "TypingSeconds", 2))); }
            set { Put("TypingSeconds", (Math.Round(value * 2) / 2).ToString("0.#", CultureInfo.InvariantCulture)); }
        }
        public string TypingText { get { return TypingSeconds.ToString("0.#", CultureInfo.CurrentCulture) + " s"; } }
        public bool Flash
        {
            get { return Ini.Bool(values, "Flash", true); }
            set { Put("Flash", value ? "true" : "false"); }
        }

        public bool NoRecent { get { return Recent.Count == 0; } }
        public bool NoAllowed { get { return Allowed.Count == 0; } }
        public bool NoNevers { get { return Nevers.Count == 0; } }
        public bool NoBlockApps { get { return BlockApps.Count == 0; } }

        public bool On { get { return S.FgRunning && !Shell.Paused; } }

        // ---- settings for the typing guard and for sessions (settings.ini; Focus Guard ignores the session ones)

        public bool GuardTyping
        {
            get { return Ini.Bool(values, "GuardTyping", true); }
            set { Put("GuardTyping", value ? "true" : "false"); }
        }
        public bool Sound
        {
            get { return Ini.Bool(values, "Sound", true); }
            set { Put("Sound", value ? "true" : "false"); }
        }
        public bool Pomodoro
        {
            get { return Ini.Get(values, "SessionKind", "pomodoro") != "focus"; }
            // Radio buttons: only the one being picked counts (acting on the one being cleared too makes them fight).
            set { if (value) Put("SessionKind", "pomodoro"); }
        }
        public bool Plain { get { return !Pomodoro; } set { if (value) Put("SessionKind", "focus"); } }
        public string KindHint
        {
            get
            {
                return Pomodoro ? "Focus for a while, take a short break, and repeat. Blocking follows along."
                    : "One stretch of focus, with everything on the list blocked until it ends.";
            }
        }
        public double FocusMinutes
        {
            get { return Math.Max(15, Math.Min(240, Ini.Num(values, "SessionMinutes", 50))); }
            set { Put("SessionMinutes", ((int)(Math.Round(value / 5) * 5)).ToString(CultureInfo.InvariantCulture)); }
        }
        public string FocusMinutesText { get { return Span((int)FocusMinutes); } }
        public double WorkMinutes
        {
            get { return Math.Max(10, Math.Min(60, Ini.Num(values, "PomodoroWork", 25))); }
            set { Put("PomodoroWork", ((int)(Math.Round(value / 5) * 5)).ToString(CultureInfo.InvariantCulture)); }
        }
        public string WorkText { get { return (int)WorkMinutes + " min"; } }
        public double BreakMinutes
        {
            get { return Math.Max(1, Math.Min(20, Ini.Num(values, "PomodoroBreak", 5))); }
            set { Put("PomodoroBreak", ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture)); }
        }
        public string BreakText { get { return (int)BreakMinutes + " min"; } }
        public double Rounds
        {
            get { return Math.Max(1, Math.Min(8, Ini.Num(values, "PomodoroRounds", 4))); }
            set { Put("PomodoroRounds", ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture)); }
        }
        public string RoundsText { get { return ((int)Rounds).ToString(CultureInfo.CurrentCulture); } }
        public bool BlockBreaks
        {
            get { return Ini.Bool(values, "BlockBreaks", false); }
            set { Put("BlockBreaks", value ? "true" : "false"); }
        }
        public bool LockSession
        {
            get { return Ini.Bool(values, "SessionLock", false); }
            set { Put("SessionLock", value ? "true" : "false"); armed = false; Raise("StartText"); Raise("StartHint"); }
        }

        static string Span(int minutes)
        {
            if (minutes < 60) return minutes + " min";
            int h = minutes / 60, m = minutes % 60;
            return h + " h" + (m > 0 ? " " + m + " min" : "");
        }

        public int PlannedMinutesPublic { get { return PlannedMinutes; } }
        int PlannedMinutes
        {
            get { return Pomodoro ? (int)Rounds * (int)WorkMinutes + Math.Max(0, (int)Rounds - 1) * (int)BreakMinutes : (int)FocusMinutes; }
        }

        // ---- the session that's running

        public void LoadSession()
        {
            var s = Shell.Demo ? session : FgSession.Read(P.FgSession);
            if (s != null && s.Over(DateTime.UtcNow)) s = null;
            session = s;
            if (s != null && !Shell.Demo) CountBlocks();
            if (s != null) clock.Start(); else clock.Stop();
            ListsChanged();     // what a locked session keeps can't be removed
        }

        // How many times this session has blocked something (blocks.txt, written by Focus Guard).
        public void CountBlocks()
        {
            blockedThisSession = 0;
            if (session == null) return;
            DateTime from = session.StartUtc.ToLocalTime().AddSeconds(-2);
            try
            {
                if (!File.Exists(P.FgBlocks)) return;
                foreach (var line in File.ReadAllLines(P.FgBlocks))
                {
                    DateTime at;
                    int bar = line.IndexOf('|');
                    if (bar > 0 && DateTime.TryParseExact(line.Substring(0, bar), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out at) && at >= from)
                        blockedThisSession++;
                }
            }
            catch { }
            Raise("SessionSub");
        }

        static readonly string[] ClockProps = { "TimerText", "PhaseText", "SessionSub", "Progress", "ProgressWidth", "HeroBrush", "Active", "Idle", "PauseText",
            "CanSkip", "CanControl", "SkipText", "IsLocked", "LockText", "Paused", "ProgressRest", "OnBreak", "TileText", "CanPickMode" };
        public bool CanPickMode { get { return !Active; } }

        void Tick()
        {
            if (session != null && session.Over(DateTime.UtcNow))
            {
                session = null;
                clock.Stop();
                LoadSession();
                shell.Refresh();
                return;
            }
            foreach (var n in ClockProps) Raise(n);
            if (DateTime.Now.Second % 15 == 0) shell.RefreshTiles();
        }

        DateTime Now { get { return DateTime.UtcNow; } }
        public bool Active { get { return session != null && !session.Over(Now); } }
        public bool Idle { get { return !Active; } }
        public bool Locked { get { return session != null && session.LockedNow(Now); } }
        public bool IsLocked { get { return Locked; } }
        public bool Paused { get { return Active && session.Paused; } }
        public bool CanControl { get { return Active && !Locked; } }
        public bool CanSkip { get { return CanControl && session.Pomodoro; } }
        FgSession.Phase Phase { get { return session.At(session.Elapsed(Now)); } }
        public bool OnBreak { get { return Active && !Phase.Work; } }

        // Time left in this period (a Pomodoro) or in the session (a plain one).
        long LeftMs
        {
            get
            {
                if (!Active) return 0;
                var ph = Phase;
                return Math.Max(0, ph.EndMs - session.Elapsed(Now));
            }
        }

        public string TimerText
        {
            get
            {
                if (!Active) return CurrentModeName;
                return Clock(LeftMs);
            }
        }

        static string Clock(long ms)
        {
            long sec = (ms + 999) / 1000;
            long h = sec / 3600, m = sec % 3600 / 60, sx = sec % 60;
            return h > 0 ? h + ":" + m.ToString("00") + ":" + sx.ToString("00") : m + ":" + sx.ToString("00");
        }

        public string PhaseText
        {
            get
            {
                if (!Active) return On || Shell.Demo ? (InMode ? "Focus mode" : "Focus mode is off") : "Focus Guard isn’t running";
                if (Paused) return "Paused";
                var ph = Phase;
                var m = FindMode(session.Mode);
                string mode = m == null ? "" : " · " + m.Name;
                if (!session.Pomodoro) return (Locked ? "Locked focus" : "Focus") + mode;
                if (!ph.Work) return "Break";
                return "Focus · round " + ph.Round + " of " + session.Rounds + mode;
            }
        }

        string siteCountKey = "";
        int siteCount;
        string BlockSummary
        {
            get
            {
                var m = Active ? FindMode(session.Mode) : (CurrentMode ?? TimerMode);
                int sites = 0, apps = m == null ? 0 : m.Apps.Count;
                string key = listsVersion + "|" + (m == null ? "" : m.Id);
                if (key == siteCountKey) sites = siteCount;
                else
                {
                    if (m != null) foreach (string id in m.Lists) { var b = FindList(id); if (b != null) sites += b.Count; }
                    siteCountKey = key; siteCount = sites;
                }
                if (session != null && session.Locked) apps = Math.Max(apps, session.Apps.Count);
                var parts = new List<string>();
                if (sites > 0) parts.Add(sites == 1 ? "1 site" : sites.ToString("N0", CultureInfo.CurrentCulture) + " sites");
                if (apps > 0) parts.Add(apps == 1 ? "1 app" : apps + " apps");
                return parts.Count == 0 ? "" : string.Join(" and ", parts);
            }
        }

        public string SessionSub
        {
            get
            {
                string what = BlockSummary;
                if (!Active)
                {
                    if (!On && !Shell.Demo) return Shell.Paused ? "The toolkit is paused." : "Picking a mode or starting a timer turns it on.";
                    if (InMode) return (what.Length == 0 ? "Nothing to block yet: tick some lists below." : "Blocking " + what + " until you switch modes.")
                        + " A timer runs Pomodoro rounds in this mode.";
                    return "Nothing is blocked. Pick a mode to block distractions until you switch, or start a timer.";
                }
                var ph = Phase;
                DateTime nowLocal = DateTime.Now;
                string at = nowLocal.AddMilliseconds(LeftMs).ToString("t", CultureInfo.CurrentCulture);
                string end = session.EndUtc(Now).ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
                string lead;
                if (Paused) lead = "Blocking is off until you resume";
                else if (!session.Pomodoro) lead = (Locked ? "Locked until " : "Until ") + end;
                else if (!ph.Work) lead = "Round " + (ph.Round + 1) + " at " + at + (session.BlockBreaks ? ", still blocking" : ", nothing blocked");
                else lead = (ph.Round == session.Rounds ? "Done at " : "Break at ") + at + (Locked ? ", locked until " + end : "");
                if (blockedThisSession > 0) lead += ". Blocked " + (blockedThisSession == 1 ? "once" : blockedThisSession + " times") + " so far";
                return lead + ".";
            }
        }

        public double Progress
        {
            get
            {
                if (!Active) return 0;
                var ph = Phase;
                double len = Math.Max(1, ph.EndMs - ph.StartMs);
                return Math.Max(0, Math.Min(1, (session.Elapsed(Now) - ph.StartMs) / len));
            }
        }
        // The bar under the timer is drawn as a width out of 100 (the hero scales it).
        public GridLength ProgressWidth { get { return new GridLength(Math.Max(0.001, Progress), GridUnitType.Star); } }
        public GridLength ProgressRest { get { return new GridLength(Math.Max(0.001, 1 - Progress), GridUnitType.Star); } }

        public string PauseText { get { return Paused ? "Resume" : "Pause"; } }
        public string SkipText { get { return OnBreak ? "Skip break" : "Skip to break"; } }
        public string LockText
        {
            get { return Locked ? "Locked until " + session.EndUtc(Now).ToLocalTime().ToString("t", CultureInfo.CurrentCulture) : ""; }
        }

        public string StartText
        {
            get
            {
                if (!LockSession) return Pomodoro ? "Start a Pomodoro" : "Start a " + Span((int)FocusMinutes) + " timer";
                return armed ? "Lock until " + DateTime.Now.AddMinutes(PlannedMinutes).ToString("t", CultureInfo.CurrentCulture) : "Start locked session";
            }
        }
        public string StartHint { get { return armed ? "Click again to lock it. It can't be stopped until then." : ""; } }
        public bool HasStartHint { get { return armed; } }

        // What the panel tile says while a session runs: "Focus, 18 min left", "Break, 4 min left".
        public string TileText
        {
            get
            {
                if (!Active) return NextModeId == "off" ? "Click to turn off" : InMode ? "Click for " + NextModeName : "Click for " + NextModeName + " mode";
                long min = (LeftMs + 59999) / 60000;
                string left = min + " min left";
                if (Paused) return "Session paused";
                if (OnBreak) return "Break, " + left;
                return (Locked ? "Locked, " : "Focus, ") + left;
            }
        }

        // Each focus mode has its own picture behind the banner (FocusScenes); a break and a pause have theirs too.
        // The same brush comes back while nothing changes, so the clock ticking doesn't restart the crossfade.
        public Brush HeroBrush { get { return FocusScenes.For(SceneKey); } }
        public string SceneKey
        {
            get
            {
                if (!Active) return (!On && !Shell.Demo) || !InMode ? "off" : CurrentModeId;
                if (Paused) return "paused";
                if (OnBreak) return "break";
                var m = FindMode(session.Mode);
                return m == null ? "work" : m.Id;
            }
        }

        void StartClicked()
        {
            if (Active) return;
            if (LockSession && !armed)
            {
                armed = true;
                disarm.Stop(); disarm.Start();
                Raise("StartText"); Raise("StartHint"); Raise("HasStartHint");
                return;
            }
            armed = false; disarm.Stop();
            StartSession(LockSession);
        }

        // Starts a session with the settings on this page (from the page, or the panel tile's menu).
        public void StartSession(bool locked)
        {
            if (Active) return;
            save.Flush();
            var s = new FgSession();
            s.Kind = Pomodoro ? "pomodoro" : "focus";
            s.StartUtc = DateTime.UtcNow;
            s.Minutes = (int)FocusMinutes; s.Work = (int)WorkMinutes; s.Break = (int)BreakMinutes; s.Rounds = (int)Rounds;
            s.BlockBreaks = BlockBreaks;
            s.Locked = locked;
            var mode = CurrentMode ?? TimerMode;
            if (mode != null)
            {
                s.Mode = mode.Id;
                if (locked) { s.Lists.AddRange(mode.Lists); s.Apps.AddRange(mode.Apps); }
            }
            session = s;
            blockedThisSession = 0;
            Log.Write("Focus Guard: started a " + (s.Pomodoro ? "Pomodoro" : s.Minutes + "-minute session") + (locked ? ", locked" : ""));
            if (!Shell.Demo)
            {
                Directory.CreateDirectory(P.FgDir);
                if (!s.Write(P.FgSession)) Log.Write("couldn't save " + P.FgSession);
                shell.NoteOwnWrite(P.FgSession);
                if (!S.FgEnabled || !S.FgRunning) shell.SetFocusGuard(true);
            }
            LoadSession();
            shell.Refresh();
        }

        void Rewrite()
        {
            if (!Shell.Demo && session != null) { session.Write(P.FgSession); shell.NoteOwnWrite(P.FgSession); }
            LoadSession();
            shell.Refresh();
        }

        public void StopSession()
        {
            if (!Active || Locked) return;
            Log.Write("Focus Guard: ended the focus session");
            if (!Shell.Demo) { try { File.Delete(P.FgSession); } catch { } }
            session = null;
            LoadSession();
            shell.Refresh();
        }

        public void PauseSession()
        {
            if (!CanControl) return;
            DateTime now = DateTime.UtcNow;
            if (session.Paused) { session.PausedMs += (long)(now - session.PausedAtUtc).TotalMilliseconds; session.PausedAtUtc = DateTime.MinValue; }
            else session.PausedAtUtc = now;
            Rewrite();
        }

        public void SkipPhase()
        {
            if (!CanSkip) return;
            long e = session.Elapsed(DateTime.UtcNow);
            var ph = session.At(e);
            if (ph.Index >= session.Rounds * 2 - 2) return;   // the last work period: Stop ends it
            session.SkipMs += Math.Max(0, ph.EndMs - e) + 1;
            Rewrite();
        }

        // ---- focus modes and block lists

        List<FgList> lists = new List<FgList>();
        List<FgMode> modes = new List<FgMode>();
        string editModeId = "", editListId = "", query = "", newModeName = "";
        readonly HashSet<string> fetching = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, DateTime> fetchTried = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        public ObservableCollection<FgChip> ModeChips { get; private set; }     // the hero: Off and each mode
        public ObservableCollection<FgChip> ModeTabs { get; private set; }      // which mode the cards below edit
        public ObservableCollection<FgListTile> ListTiles { get; private set; }
        public ObservableCollection<FgSite> EditRows { get; private set; }
        public ICommand AddToList { get; private set; }
        public ICommand NewList { get; private set; }
        public ICommand CopyList { get; private set; }
        public ICommand ResetList { get; private set; }
        public ICommand DeleteList { get; private set; }
        public ICommand CloseList { get; private set; }
        public ICommand NewMode { get; private set; }
        public ICommand DeleteMode { get; private set; }
        public ICommand ShowMore { get; private set; }
        int showRows = 12;

        void InitLists()
        {
            ModeChips = new ObservableCollection<FgChip>();
            CircleChips = new ObservableCollection<FgChip>();
            ModeTabs = new ObservableCollection<FgChip>();
            ListTiles = new ObservableCollection<FgListTile>();
            EditRows = new ObservableCollection<FgSite>();
            AddToList = new Cmd(delegate { AddSiteNow(Query); });
            NewList = new Cmd(MakeList);
            CopyList = new Cmd(delegate { var b = EditList; if (b != null) MakeCopy(b); });
            ResetList = new Cmd(delegate
            {
                var b = EditList;
                if (b == null || !b.Preset || ListLocked(b.Id) || !b.Edited) return;
                b.Added.Clear(); b.Removed.Clear(); b.Save();
                Log.Write("Focus Guard: put the " + b.Name + " list back as it came");
                ListsChanged();
            });
            DeleteList = new Cmd(delegate
            {
                var b = EditList;
                if (b == null || b.Preset || ListLocked(b.Id)) return;
                b.Delete();
                lists.Remove(b);
                foreach (var m in modes) m.Lists.Remove(b.Id);
                editListId = "";
                Log.Write("Focus Guard: deleted the list " + b.Name);
                SaveModes();
                ListsChanged();
            });
            CloseList = new Cmd(delegate { editListId = ""; ListsChanged(false); });
            NewMode = new Cmd(MakeMode);
            DeleteMode = new Cmd(delegate
            {
                var m = EditMode;
                if (m == null || !CanDeleteMode) return;
                modes.Remove(m);
                if (CurrentModeId == m.Id) Put("Mode", "off");
                editModeId = modes.Count > 0 ? modes[0].Id : "";
                Log.Write("Focus Guard: deleted the mode " + m.Name);
                SaveModes();
                ListsChanged();
            });
            ShowMore = new Cmd(delegate { showRows += 50; FillEditRows(); });
        }

        // Reads the lists and modes. The first time, sites and apps blocked before there were modes move into
        // "My sites" and into each mode.
        void LoadLists(List<string> oldSites, List<string> oldApps)
        {
            if (Shell.Demo) return;
            lists = FgList.LoadAll();
            bool fresh = !File.Exists(FgList.Modes);
            modes = FgMode.Read(FgList.Modes);
            if (!Fg.Installed) return;
            if (FindList("mine") == null)
            {
                var mine = new FgList();
                mine.Id = "mine"; mine.Name = "My sites"; mine.Order = 0;
                mine.Base.AddRange(oldSites);
                mine.Save();
                lists.Add(mine);
                FgList.Sort(lists);
            }
            if (fresh)
            {
                foreach (var m in modes) foreach (var a in oldApps) if (!m.Apps.Contains(a)) m.Apps.Add(a);
                SaveModes();
                if (oldSites.Count > 0 || oldApps.Count > 0) Log.Write("Focus Guard: moved " + oldSites.Count + " sites into My sites and " + oldApps.Count + " apps into each mode");
            }
            if (oldSites.Count > 0 || oldApps.Count > 0) save.Kick();   // drops the old BlockSite= and BlockApp= lines
        }

        void SaveModes() { FgMode.Write(FgList.Modes, modes); }

        FgList FindList(string id) { foreach (var b in lists) if (b.Id == id) return b; return null; }
        FgMode FindMode(string id) { foreach (var m in modes) if (m.Id == id) return m; return null; }

        // The mode you're in (Mode= in settings.ini, so each profile can have its own): off, or a mode's id.
        public string CurrentModeId
        {
            get { string id = Ini.Get(values, "Mode", "off").ToLowerInvariant(); return id == "off" || FindMode(id) == null ? "off" : id; }
        }
        public FgMode CurrentMode { get { return FindMode(CurrentModeId); } }
        public bool InMode { get { return CurrentMode != null; } }
        public string CurrentModeName { get { var m = CurrentMode; return m == null ? "Off" : m.Name; } }

        public void SetMode(string id)
        {
            id = FindMode(id) == null ? "off" : id;
            if (id == CurrentModeId) return;
            Put("Mode", id);
            Log.Write("Focus Guard: " + (id == "off" ? "focus mode off" : CurrentModeName + " mode"));
            if (id != "off" && !Shell.Demo && (!S.FgEnabled || !S.FgRunning)) shell.SetFocusGuard(true);
            if (id != "off") { editModeId = id; FetchSoon(); }
            save.Flush();
            ListsChanged();
            shell.Refresh();
        }

        // What a click on the panel circle does: Off, then each mode in turn, then Off again.
        // What a click on the circle does (CircleClick= in settings.ini): "toggle" (the default) goes between Off and
        // one mode you pick (CircleMode=, the first mode until you pick one); "cycle" goes through every mode in turn.
        public bool CircleToggle
        {
            get { return Ini.Get(values, "CircleClick", "toggle") != "cycle"; }
            set { if (value) { Put("CircleClick", "toggle"); ListsChanged(false); } }
        }
        public bool CircleCycle
        {
            get { return !CircleToggle; }
            set { if (value) { Put("CircleClick", "cycle"); ListsChanged(false); } }
        }
        public string CircleModeId
        {
            get
            {
                string id = Ini.Get(values, "CircleMode", "").ToLowerInvariant();
                if (FindMode(id) != null) return id;
                return modes.Count > 0 ? modes[0].Id : "off";
            }
        }
        public string CircleHint
        {
            get
            {
                var m = FindMode(CircleModeId);
                if (!CircleToggle || m == null) return "Each click goes to the next mode: Off, then each mode in turn, then Off again.";
                return "A click turns " + m.Name + " mode on, and the next click turns it off. Right-click the tile for the other modes.";
            }
        }
        public ObservableCollection<FgChip> CircleChips { get; private set; }

        public string NextModeId
        {
            get
            {
                string cur = CurrentModeId;
                if (CircleToggle) return cur == "off" ? CircleModeId : "off";
                if (cur == "off") return modes.Count > 0 ? modes[0].Id : "off";
                int i = modes.IndexOf(CurrentMode);
                return i >= 0 && i + 1 < modes.Count ? modes[i + 1].Id : "off";
            }
        }
        public string NextModeName { get { var m = FindMode(NextModeId); return m == null ? "Off" : m.Name; } }
        public void NextMode() { SetMode(NextModeId); }
        public List<KeyValuePair<string, string>> ModeMenu
        {
            get
            {
                var all = new List<KeyValuePair<string, string>>();
                all.Add(new KeyValuePair<string, string>("off", "Off"));
                foreach (var m in modes) all.Add(new KeyValuePair<string, string>(m.Id, m.Name));
                return all;
            }
        }

        // The mode the cards below edit.
        FgMode EditMode
        {
            get
            {
                var m = FindMode(editModeId);
                if (m == null) { m = CurrentMode ?? (modes.Count > 0 ? modes[0] : null); editModeId = m == null ? "" : m.Id; }
                return m;
            }
        }
        public bool HasEditMode { get { return EditMode != null; } }
        public string EditModeTitle { get { var m = EditMode; return m == null ? "" : "What " + m.Name + " blocks"; } }

        // ---- Preview of the page a blocked site shows in the mode being edited (Focus Guard's blocked.html, in
        // Windows' light or dark colors as the browser shows it, without a running timer).
        public string PvSite
        {
            get
            {
                var m = EditMode;
                if (m != null)
                    foreach (var pick in new[] { new[] { "video", "youtube.com" }, new[] { "social", "facebook.com" }, new[] { "news", "cnn.com" }, new[] { "shopping", "amazon.com" }, new[] { "gaming", "steampowered.com" }, new[] { "gambling", "bet365.com" } })
                        if (m.Lists.Contains(pick[0])) return pick[1];
                return "youtube.com";
            }
        }
        public string PvTitle { get { return PvSite + " can wait"; } }
        public string PvLede { get { var m = EditMode; return m == null ? "" : "You're in " + m.Name + " mode. It opens again when you switch modes."; } }
        public string PvCaption { get { var m = EditMode; return m == null ? "" : "What a blocked site shows in " + m.Name + " mode"; } }
        bool PvDark { get { return Theme.SystemDark(); } }
        public Brush PvPage { get { return Theme.Brush(PvDark ? "#202020" : "#F3F3F3"); } }
        public Brush PvCard { get { return Theme.Brush(PvDark ? "#2B2B2B" : "#FFFFFF"); } }
        public Brush PvInk { get { return Theme.Brush(PvDark ? "#FFFFFF" : "#1A1A1A"); } }
        public Brush PvMut { get { return Theme.Brush(PvDark ? "#C5C5C5" : "#5C5C5C"); } }
        public Brush PvLine { get { return Theme.Brush(PvDark ? "#3A3A3A" : "#E5E5E5"); } }
        public Brush PvBar { get { return Theme.Brush(PvDark ? "#2C2C2C" : "#E9E9EC"); } }
        public string EditModeName
        {
            get { var m = EditMode; return m == null ? "" : m.Name; }
            set
            {
                var m = EditMode;
                string v = (value ?? "").Trim();
                if (m == null || v.Length == 0 || v == m.Name) return;
                m.Name = v.Length > 40 ? v.Substring(0, 40) : v;
                SaveModes();
                ListsChanged();
            }
        }
        public string NewModeName { get { return newModeName; } set { Set(ref newModeName, value ?? ""); } }
        public bool CanDeleteMode { get { var m = EditMode; return m != null && modes.Count > 1 && !(Locked && session.Mode == m.Id); } }

        void MakeMode()
        {
            if (modes.Count >= 8) return;
            string name = newModeName.Trim();
            if (name.Length == 0) name = "Mode " + (modes.Count + 1);
            var m = new FgMode();
            m.Id = NewId(name, delegate(string id) { return FindMode(id) != null || id == "off"; });
            m.Name = name.Length > 40 ? name.Substring(0, 40) : name;
            m.Lists.Add("social"); m.Lists.Add("mine");
            modes.Add(m);
            editModeId = m.Id;
            NewModeName = "";
            Log.Write("Focus Guard: new mode " + m.Name);
            SaveModes();
            ListsChanged();
        }

        static string NewId(string name, Func<string, bool> taken)
        {
            var b = new StringBuilder();
            foreach (char c in name.ToLowerInvariant()) if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) b.Append(c);
            string id = b.Length == 0 ? "list" : b.Length > 20 ? b.ToString(0, 20) : b.ToString();
            string tryId = id;
            for (int n = 2; taken(tryId); n++) tryId = id + n;
            return tryId;
        }

        // A locked session keeps what it blocks: its lists can't lose sites, and its mode can't lose lists or apps.
        HashSet<string> LockedLists
        {
            get
            {
                var set = new HashSet<string>(StringComparer.Ordinal);
                if (!Locked) return set;
                foreach (string l in session.Lists) set.Add(l);
                var m = FindMode(session.Mode);
                if (m != null) foreach (string l in m.Lists) set.Add(l);
                return set;
            }
        }
        bool ListLocked(string id) { return LockedLists.Contains(id); }
        bool ModeLocked(FgMode m) { return m != null && Locked && session.Mode == m.Id; }

        public FgList EditList { get { return FindList(editListId); } }
        public bool Editing { get { return EditList != null; } }

        // Rebuilds what the page shows from the lists and modes. tiles false: the list tiles are already right
        // (a tick or an Edit click), so they stay as they are and nothing flickers.
        void ListsChanged() { ListsChanged(true); }
        int listsVersion;
        void ListsChanged(bool tiles)
        {
            listsVersion++;
            ModeChips.Clear();
            string cur = CurrentModeId;
            var off = new FgChip();
            off.Id = "off"; off.Name = "Off"; off.Sub = "Nothing blocked"; off.IsCurrent = cur == "off";
            off.Pick = new Cmd(delegate { SetMode("off"); });
            ModeChips.Add(off);
            foreach (var m in modes)
            {
                var c = new FgChip();
                string id = m.Id;
                c.Id = id; c.Name = m.Name; c.Sub = ListNames(m); c.IsCurrent = id == cur;
                c.Pick = new Cmd(delegate { SetMode(id); });
                ModeChips.Add(c);
            }

            CircleChips.Clear();
            string pref = CircleModeId;
            foreach (var m in modes)
            {
                var c = new FgChip();
                string id = m.Id;
                c.Id = id; c.Name = m.Name; c.IsCurrent = id == pref;
                c.Pick = new Cmd(delegate { Put("CircleMode", id); ListsChanged(false); shell.RefreshTiles(); });
                CircleChips.Add(c);
            }

            ModeTabs.Clear();
            var em = EditMode;
            foreach (var m in modes)
            {
                var c = new FgChip();
                string id = m.Id;
                c.Id = id; c.Name = m.Name; c.IsCurrent = em != null && id == em.Id;
                c.Pick = new Cmd(delegate { editModeId = id; ListsChanged(); });
                ModeTabs.Add(c);
            }

            if (!tiles)
            {
                foreach (var t in ListTiles) { t.IsEditing = t.Id == editListId; t.RaiseAll(); }
                FillEditRows();
                RaiseAll();
                return;
            }
            ListTiles.Clear();
            var locked = LockedLists;
            foreach (var b in lists)
            {
                var t = new FgListTile();
                var list = b;
                t.Id = b.Id; t.Name = b.Name;
                t.CountText = CountText(b);
                t.Color = b.Color;
                t.IsEditing = b.Id == editListId;
                t.InMode = em != null && em.Lists.Contains(b.Id);
                t.CanToggle = em != null && !(t.InMode && ModeLocked(em) && locked.Contains(b.Id));
                t.Toggled = delegate(bool on) { ToggleList(list.Id, on); };
                t.Edit = new Cmd(delegate { editListId = editListId == list.Id ? "" : list.Id; showRows = 12; query = ""; Raise("Query"); Raise("NoQuery"); Say(""); ListsChanged(false); });
                ListTiles.Add(t);
            }

            BlockApps.Clear();
            if (em != null) foreach (var a in em.Apps) BlockApps.Add(BlockRow(a, AzVm.FriendlyName(a)));
            FillEditRows();
            RaiseAll();
        }

        static string ListNames(FgMode m)
        {
            var names = new List<string>();
            foreach (string id in m.Lists) if (id != "mine") names.Add(Short(id));
            if (names.Count == 0) return m.Apps.Count > 0 ? (m.Apps.Count == 1 ? "1 app" : m.Apps.Count + " apps") : "Nothing yet";
            if (names.Count > 3) return names[0] + ", " + names[1] + " and " + (names.Count - 2) + " more";
            return string.Join(", ", names.ToArray());
        }

        static string Short(string id)
        {
            switch (id)
            {
                case "social": return "Social"; case "news": return "News"; case "video": return "Video"; case "gaming": return "Gaming";
                case "shopping": return "Shopping"; case "gambling": return "Gambling"; case "adult": return "Adult";
            }
            return char.ToUpperInvariant(id[0]) + id.Substring(1);
        }

        string CountText(FgList b)
        {
            int n = b.Count;
            string s = n == 1 ? "1 site" : n.ToString("N0", CultureInfo.CurrentCulture) + " sites";
            if (fetching.Contains(b.Id)) return s + ", getting the full list";
            if (b.Urls.Count > 0 && b.Got.Count == 0 && ListDownloads) return s + ", full list when it's used";
            return s;
        }

        void ToggleList(string id, bool on)
        {
            var m = EditMode;
            if (m == null) return;
            if (!on && ModeLocked(m) && LockedLists.Contains(id)) { ListsChanged(); return; }
            if (on && !m.Lists.Contains(id)) m.Lists.Add(id);
            if (!on) m.Lists.Remove(id);
            Log.Write("Focus Guard: " + m.Name + (on ? " blocks the list " : " no longer blocks the list ") + id);
            SaveModes();
            if (on) FetchSoon();
            ListsChanged(false);
        }

        void MakeList()
        {
            var b = new FgList();
            b.Name = "New list";
            b.Id = NewId("custom", delegate(string id) { return FindList(id) != null; });
            b.Order = 100 + lists.Count;
            b.Color = Profiles.Palette[lists.Count % Profiles.Palette.Length];
            b.Save();
            lists.Add(b);
            FgList.Sort(lists);
            editListId = b.Id;
            var m = EditMode;
            if (m != null && !m.Lists.Contains(b.Id)) { m.Lists.Add(b.Id); SaveModes(); }
            Log.Write("Focus Guard: new list");
            ListsChanged();
        }

        void MakeCopy(FgList from)
        {
            var b = new FgList();
            b.Name = from.Name + " (copy)";
            b.Id = NewId(from.Id + "copy", delegate(string id) { return FindList(id) != null; });
            b.Order = 100 + lists.Count;
            b.Color = from.Color;
            b.Base.AddRange(from.Entries);
            b.Save();
            lists.Add(b);
            FgList.Sort(lists);
            editListId = b.Id;
            Log.Write("Focus Guard: copied the " + from.Name + " list");
            ListsChanged();
        }

        // ---- the list being edited

        public string EditTitle { get { var b = EditList; return b == null ? "" : b.Name; } }
        public string EditName
        {
            get { var b = EditList; return b == null ? "" : b.Name; }
            set
            {
                var b = EditList;
                string v = (value ?? "").Trim();
                if (b == null || b.Preset || v.Length == 0 || v == b.Name) return;
                b.Name = v.Length > 40 ? v.Substring(0, 40) : v;
                b.Save();
                ListsChanged();
            }
        }
        public bool EditIsOwn { get { var b = EditList; return b != null && !b.Preset; } }
        public bool EditIsPreset { get { var b = EditList; return b != null && b.Preset; } }
        public bool CanReset { get { var b = EditList; return b != null && b.Preset && b.Edited && !ListLocked(b.Id); } }
        public bool CanDeleteList { get { var b = EditList; return b != null && !b.Preset && !ListLocked(b.Id); } }
        public string EditMeta
        {
            get
            {
                var b = EditList;
                if (b == null) return "";
                var parts = new List<string>();
                parts.Add(b.Preset ? "Comes with Focus Guard" : "Your own list");
                parts.Add(b.Count == 1 ? "1 site" : b.Count.ToString("N0", CultureInfo.CurrentCulture) + " sites");
                if (b.Added.Count > 0) parts.Add(b.Added.Count == 1 ? "1 you added" : b.Added.Count + " you added");
                if (b.Removed.Count > 0) parts.Add(b.Removed.Count == 1 ? "1 you took off" : b.Removed.Count + " you took off");
                if (b.Got.Count > 0) parts.Add(b.Got.Count.ToString("N0", CultureInfo.CurrentCulture) + " from the open list, updated " + b.GotAt.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture));
                return string.Join(" · ", parts.ToArray());
            }
        }
        public string EditAbout
        {
            get
            {
                var b = EditList;
                if (b == null) return "";
                string about = b.About;
                if (b.Credit.Length > 0) about = (about.Length > 0 ? about + " " : "") + "The full list is from " + b.Credit.TrimEnd('.') + ".";
                return about;
            }
        }
        public bool HasEditAbout { get { return EditAbout.Length > 0; } }

        public string Query
        {
            get { return query; }
            set { if (Set(ref query, value ?? "")) { Raise("NoQuery"); showRows = 12; FillEditRows(); } }
        }
        public bool NoQuery { get { return query.Length == 0; } }
        public string NewSite { get { return Query; } set { Query = value; } }
        public bool NoNewSite { get { return NoQuery; } }

        int editTotal, editShown;
        void FillEditRows()
        {
            EditRows.Clear();
            editTotal = 0; editShown = 0;
            var b = EditList;
            if (b != null)
            {
                string q = query.Trim().ToLowerInvariant();
                if (q.StartsWith("http://") || q.StartsWith("https://")) q = FgSites.Clean(q);
                if (q.StartsWith("www.")) q = q.Substring(4);
                bool locked = ListLocked(b.Id);
                foreach (string e in b.Entries)
                {
                    if (q.Length > 0 && e.IndexOf(q, StringComparison.Ordinal) < 0) continue;
                    editTotal++;
                    if (editShown >= showRows) continue;
                    editShown++;
                    EditRows.Add(SiteRow(b, e, locked));
                }
            }
            Raise("EditMore"); Raise("HasEditMore"); Raise("NoEditRows");
        }
        public string EditMore
        {
            get
            {
                if (editTotal <= editShown) return "";
                return "Showing " + editShown.ToString("N0", CultureInfo.CurrentCulture) + " of " + editTotal.ToString("N0", CultureInfo.CurrentCulture)
                    + (query.Length == 0 ? ". Search to find the others." : ".");
            }
        }
        public bool HasEditMore { get { return editTotal > editShown; } }
        public bool NoEditRows { get { return EditList != null && editTotal == 0; } }
        public string NoRowsText { get { return query.Length > 0 ? "Not on this list. Add it with the button." : "No sites yet. Type one above and add it."; } }

        FgSite SiteRow(FgList b, string entry, bool locked)
        {
            var x = new FgSite();
            bool allow = entry.StartsWith("!");
            x.Site = allow ? entry.Substring(1) : entry;
            x.Label = allow ? "Never blocked" : "";
            bool lockedNow = locked && !allow;
            x.GetLocked = delegate { return lockedNow; };
            x.Remove = new Cmd(delegate
            {
                if (lockedNow) return;
                if (b.Preset)
                {
                    if (b.Added.Contains(entry)) b.Added.Remove(entry);
                    else if (!b.Removed.Contains(entry)) b.Removed.Add(entry);
                }
                else b.Base.Remove(entry);
                b.Save();
                Log.Write("Focus Guard: took " + entry + " off " + b.Name);
                ListsChanged();
            });
            return x;
        }

        void AddSiteNow(string text)
        {
            var b = EditList;
            if (b == null) return;
            string e = FgList.Entry(text);
            if (e.Length == 0) { if ((text ?? "").Trim().Length > 0) Say("That doesn’t look like a website. Try something like reddit.com."); return; }
            if (b.Preset)
            {
                if (b.Removed.Contains(e)) b.Removed.Remove(e);
                else if (!b.Entries.Contains(e)) b.Added.Add(e);
            }
            else if (!b.Base.Contains(e)) b.Base.Add(e);
            b.Save();
            Log.Write("Focus Guard: " + b.Name + " blocks " + e);
            query = "";
            Raise("Query"); Raise("NoQuery");
            Say("");
            ListsChanged();
        }

        string siteNote = "";
        void Say(string text) { siteNote = text; Raise("SiteNote"); Raise("HasSiteNote"); }
        public string SiteNote { get { return siteNote; } }
        public bool HasSiteNote { get { return siteNote.Length > 0; } }

        // ---- the bigger lists (adult content, gambling), fetched by the tray app

        public bool ListDownloads
        {
            get { return Ini.Bool(values, "ListDownloads", true); }
            set { Put("ListDownloads", value ? "true" : "false"); if (value) FetchSoon(); ListsChanged(); }
        }

        // Gets the full list for each preset a mode uses, when it's missing or a week old. Never while the toolkit is paused.
        public void FetchSoon()
        {
            if (Shell.Demo || !ListDownloads || !Fg.Installed) return;
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in modes) foreach (string id in m.Lists) used.Add(id);
            foreach (var b in lists)
            {
                if (!b.Preset || b.Urls.Count == 0 || !used.Contains(b.Id) || fetching.Contains(b.Id)) continue;
                if (b.Got.Count > 0 && DateTime.UtcNow - b.GotAt < TimeSpan.FromDays(7)) continue;
                DateTime tried;
                if (fetchTried.TryGetValue(b.Id, out tried) && DateTime.UtcNow - tried < TimeSpan.FromHours(1)) continue;
                fetchTried[b.Id] = DateTime.UtcNow;
                fetching.Add(b.Id);
                var list = b;
                string id = b.Id;
                Procs.Background(delegate { list.Fetch(); }, delegate
                {
                    fetching.Remove(id);
                    var fresh = FgList.Load(id);
                    int i = lists.FindIndex(x => x.Id == id);
                    if (fresh != null && i >= 0) lists[i] = fresh;
                    ListsChanged();
                });
            }
            if (fetching.Count > 0) ListsChanged();
        }


        FgApp BlockRow(string proc, string name)
        {
            var a = new FgApp();
            a.ProcName = proc;
            a.Name = name;
            a.Meta = proc + ".exe";
            var mode = EditMode;
            a.GetLocked = delegate { return ModeLocked(mode); };
            a.Remove = new Cmd(delegate
            {
                if (mode == null || ModeLocked(mode)) return;
                mode.Apps.RemoveAll(x => x.Equals(proc, StringComparison.OrdinalIgnoreCase));
                Log.Write("Focus Guard: " + mode.Name + " no longer blocks the app " + proc);
                SaveModes();
                ListsChanged();
            });
            return a;
        }

        void PickBlockApp()
        {
            var mode = EditMode;
            if (mode == null) return;
            var have = new HashSet<string>(mode.Apps, StringComparer.OrdinalIgnoreCase);
            ShowAppMenu(have, delegate(string proc, string name)
            {
                if (!mode.Apps.Exists(x => x.Equals(proc, StringComparison.OrdinalIgnoreCase))) mode.Apps.Add(proc);
                Log.Write("Focus Guard: " + mode.Name + " blocks the app " + proc);
                SaveModes();
                ListsChanged();
            });
        }

        FgMode TimerMode { get { return modes.Count > 0 ? modes[0] : null; } }

        // For the self-test pictures of each mode's banner: a mode by id (a made-up one is added for a custom mode).
        public void SampleScene(string id, string name)
        {
            session = null;
            clock.Stop();
            if (id != "off" && FindMode(id) == null)
            {
                var m = new FgMode();
                m.Id = id; m.Name = name;
                m.Lists.AddRange(new[] { "social", "video" });
                modes.Add(m);
            }
            values["Mode"] = id;
            ListsChanged();
            foreach (var n in ClockProps) Raise(n);
        }

        public void DropSampleMode(string id)
        {
            modes.RemoveAll(m => m.Id == id);
            if (CurrentModeId == "off") values["Mode"] = "work";
            ListsChanged();
            foreach (var n in ClockProps) Raise(n);
        }

        // For the self-test: in Work mode with no timer, editing the Social media list.
        public void SampleIdle()
        {
            session = null;
            clock.Stop();
            values["Mode"] = "work";
            editModeId = "work";
            editListId = "social";
            ListsChanged();
        }

        // The page in the self-test pictures: the built-in lists, as counted in a real install with downloads.
        void SampleLists()
        {
            lists = new List<FgList>();
            var demo = new[] {
                new[] { "social", "Social media", "#3B6CF6", "10", "facebook.com instagram.com reddit.com tiktok.com x.com youtube.com/shorts", "59" },
                new[] { "news", "News", "#0E8FA3", "20", "cnn.com nytimes.com", "94" },
                new[] { "video", "Video and streaming", "#E5487A", "30", "youtube.com netflix.com", "58" },
                new[] { "gaming", "Gaming", "#7C5CFF", "40", "steampowered.com", "67" },
                new[] { "shopping", "Shopping", "#F2643D", "50", "amazon.com", "87" },
                new[] { "gambling", "Gambling", "#16A37B", "60", "bet365.com", "6142" },
                new[] { "adult", "Adult content", "#4B5563", "70", "example-adult.test", "71530" },
            };
            foreach (var d in demo)
            {
                var b = new FgList();
                b.Id = d[0]; b.Name = d[1]; b.Color = d[2]; b.Order = int.Parse(d[3]); b.Preset = true;
                b.Base.AddRange(d[4].Split(' '));
                int want = int.Parse(d[5]);
                for (int i = b.Base.Count; i < want; i++) b.Got.Add("site" + i + "." + d[0] + ".test");
                if (d[0] == "social") { b.Added.Add("bsky.app"); b.About = "Feeds, short videos and forums."; }
                lists.Add(b);
            }
            var mine = new FgList();
            mine.Id = "mine"; mine.Name = "My sites"; mine.Order = 0; mine.Color = "#3B6CF6";
            mine.Base.Add("news.ycombinator.com");
            lists.Add(mine);
            FgList.Sort(lists);
            modes = FgMode.Defaults();
            modes[0].Apps.Add("Discord");
            values["Mode"] = "work";
            editModeId = "work";
            editListId = "social";
            ListsChanged();
        }

        public string Problem
        {
            get
            {
                if (!S.FgInstalled) return ""; // the Install banner at the top of the page says so
                if (Locked) return "";
                if (Shell.Paused) return "The toolkit is paused. Focus Guard comes back when you resume.";
                return "";
            }
        }
        public bool HasProblem { get { return Problem.Length > 0; } }

        // A menu of the apps that have a window open right now.
        void PickApp(bool allow)
        {
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in allow ? Allowed : Nevers) have.Add(a.ProcName);
            ShowAppMenu(have, delegate(string proc, string name) { Move(proc, name, allow); });
        }

        static void ShowAppMenu(HashSet<string> have, Action<string, string> picked)
        {
            var found = new SortedDictionary<string, string>(StringComparer.CurrentCultureIgnoreCase); // name -> process
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero || p.MainWindowTitle.Length == 0) continue;
                    string proc = p.ProcessName;
                    if (have.Contains(proc) || AzVm.NotApps.Contains(proc)) continue;
                    string name = AzVm.Describe(p, proc);
                    if (found.ContainsKey(name) && found[name] != proc) name = name + " (" + proc + ")";
                    found[name] = proc;
                    have.Add(proc);
                }
                catch { }
                finally { p.Dispose(); }
            }
            var menu = new ContextMenu();
            foreach (var kv in found)
            {
                var item = new MenuItem();
                item.Header = kv.Key;
                string proc = kv.Value, name = kv.Key;
                item.Click += delegate { picked(proc, name); };
                menu.Items.Add(item);
            }
            if (found.Count == 0)
            {
                var none = new MenuItem();
                none.Header = "Open the app first, then add it here";
                none.IsEnabled = false;
                menu.Items.Add(none);
            }
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }
    }

    // ------------------------------------------------------------------ Window Tabs page

    // A saved group on the Window Tabs page.
    class WtSaved : Obs
    {
        bool keep;
        public string Name { get; set; }
        public string Color { get; set; }
        public List<string> TabLines { get; set; }
        public string Meta { get; set; }
        Brush tile;
        public Brush Tile { get { return AppIcon != null ? Brushes.Transparent : tile; } set { tile = value; } }
        public string Proc { get; set; }
        public string Mono { get { return Name.Length > 0 ? Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public ImageSource AppIcon { get { return AppIcons.For(Proc, null); } }
        public bool NoIcon { get { return AppIcon == null; } }
        public ICommand Open { get; set; }
        public ICommand Delete { get; set; }
        public Action Changed;
        public bool Keep
        {
            get { return keep; }
            set { if (Set(ref keep, value) && Changed != null) Changed(); }
        }
        public void MarkKeep(bool on) { Set(ref keep, on, "Keep"); }
    }

    class TabsVm : Obs
    {
        static readonly string[] Known = { "DragToGroup", "HoldShift", "DropDelayMs", "NextTab", "PrevTab", "TopTabs", "Theme", "Glass", "CompactTabs", "HideDelayMs", "TabStyle", "TaskbarGroups", "BadgeSize", "BadgeIcons", "AppMenus", "NewTabButton" };
        readonly Shell shell;
        readonly Debounce save;
        readonly List<string> other = new List<string>(); // comments, Exclude= lines and other settings, kept as they are
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> status = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public ObservableCollection<WtSaved> Saved { get; private set; }
        public ICommand UngroupAll { get; private set; }

        public TabsVm(Shell shell)
        {
            this.shell = shell;
            save = new Debounce(250, Save);
            Saved = new ObservableCollection<WtSaved>();
            UngroupAll = new Cmd(delegate
            {
                if (!S.WtRunning) return;
                Log.Write("Window Tabs: ungroup all");
                Procs.Background(delegate { Wt.Send("--ungroup-all"); }, null);
            });
        }

        Snap S { get { return shell.State; } }

        public void Load()
        {
            other.Clear();
            values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = new string[0];
            try { if (File.Exists(P.WtSettings)) lines = File.ReadAllLines(P.WtSettings); } catch { }
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq > 0 && !line.StartsWith("#") && !line.StartsWith(";"))
                {
                    string key = line.Substring(0, eq).Trim();
                    if (Array.IndexOf(Known, key) >= 0) values[key] = line.Substring(eq + 1).Trim();
                }
                other.Add(raw);
            }
            LoadGroups();
            LoadStatus();
            RaiseAll();
        }

        public void LoadStatus()
        {
            status = S.WtRunning || Shell.Demo ? Ini.Read(P.WtStatus) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            RaiseAll();
        }

        // groups.ini: [Name] then Color=, Keep=, Tab=<program>|<title>. Window Tabs writes it; this page changes Keep or deletes.
        public void LoadGroups()
        {
            Saved.Clear();
            string[] lines = new string[0];
            try { if (File.Exists(P.WtGroups)) lines = File.ReadAllLines(P.WtGroups); } catch { }
            WtSaved cur = null;
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    cur = Item(line.Substring(1, line.Length - 2).Trim(), "", false, new List<string>());
                    if (cur.Name.Length > 0) Saved.Add(cur); else cur = null;
                    continue;
                }
                if (cur == null) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                if (k.Equals("Color", StringComparison.OrdinalIgnoreCase)) cur.Color = v;
                else if (k.Equals("Keep", StringComparison.OrdinalIgnoreCase)) cur.MarkKeep(v.Equals("true", StringComparison.OrdinalIgnoreCase));
                else if (k.Equals("Tab", StringComparison.OrdinalIgnoreCase)) cur.TabLines.Add(v);
            }
            foreach (var g in Saved) Describe(g);
            RaiseAll();
        }

        WtSaved Item(string name, string color, bool keep, List<string> tabs)
        {
            var g = new WtSaved();
            g.Name = name;
            g.Color = color;
            g.TabLines = tabs;
            g.MarkKeep(keep);
            g.Changed = delegate { Log.Write("Window Tabs: " + g.Name + (g.Keep ? " kept together" : " no longer kept together")); WriteGroups(); };
            g.Open = new Cmd(delegate
            {
                if (!S.WtRunning) return;
                Log.Write("Window Tabs: open " + g.Name);
                string arg = "--open \"" + g.Name.Replace("\"", "") + "\"";
                Procs.Background(delegate { Wt.Send(arg); }, null);
            });
            g.Delete = new Cmd(delegate
            {
                Saved.Remove(g);
                Log.Write("Window Tabs: deleted saved group " + g.Name);
                WriteGroups();
                RaiseAll();
            });
            return g;
        }

        static void Describe(WtSaved g)
        {
            var apps = new List<string>();
            foreach (var t in g.TabLines)
            {
                int bar = t.IndexOf('|');
                string exe = bar < 0 ? t : t.Substring(0, bar);
                string name = "";
                try { name = Path.GetFileNameWithoutExtension(exe); } catch { }
                if (name.Length > 0 && !apps.Contains(name)) apps.Add(name);
            }
            int n = g.TabLines.Count;
            g.Meta = (n == 1 ? "1 tab" : n + " tabs") + (apps.Count > 0 ? " \u00B7 " + string.Join(", ", apps.ToArray()) : "");
            g.Proc = apps.Count > 0 ? apps[0] : "";
            g.Tile = SmVm.TileFor(apps.Count > 0 ? apps[0] : g.Name);
        }

        void WriteGroups()
        {
            if (Shell.Demo || !Wt.Installed) return;
            var sb = new StringBuilder();
            sb.AppendLine("# Window Tabs saved groups. Right-click a tab and choose Save group to add one.");
            sb.AppendLine("# Keep=true groups these apps by themselves whenever they open. Tab=<program>|<window title when saved>");
            foreach (var g in Saved)
            {
                sb.AppendLine();
                sb.AppendLine("[" + g.Name + "]");
                if (!string.IsNullOrEmpty(g.Color)) sb.AppendLine("Color=" + g.Color);
                sb.AppendLine("Keep=" + (g.Keep ? "true" : "false"));
                foreach (var t in g.TabLines) sb.AppendLine("Tab=" + t);
            }
            try
            {
                File.WriteAllText(P.WtGroups, sb.ToString());
                shell.NoteOwnWrite(P.WtGroups);
            }
            catch (Exception ex) { Log.Write("couldn't save " + P.WtGroups + ": " + ex.Message); }
        }

        public void Sample()
        {
            status = Ini.Pairs("Running", "true", "Groups", "2", "Tabs", "5", "HotkeysOk", "true");
            Saved.Clear();
            var a = Item("Morning", "#6366F1", true, new List<string> { @"C:\Apps\Outlook.exe|Inbox", @"C:\Apps\Teams.exe|Chat", @"C:\Apps\Notes.exe|Today" });
            var b = Item("Music and chat", "", false, new List<string> { @"C:\Apps\Spotify.exe|Spotify", @"C:\Apps\Discord.exe|Discord" });
            Describe(a); Describe(b);
            Saved.Add(a); Saved.Add(b);
            RaiseAll();
        }

        void Changed() { save.Kick(); RaiseAll(); }
        public void Flush() { save.Flush(); }

        void Save()
        {
            if (Shell.Demo || !Wt.Installed) return;
            var lines = new List<string>(other);
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith("#") || t.StartsWith(";")) continue;
                int eq = t.IndexOf('=');
                if (eq <= 0) continue;
                string k = t.Substring(0, eq).Trim(), v;
                if (values.TryGetValue(k, out v)) { lines[i] = k + "=" + v; done.Add(k); }
            }
            foreach (var kv in values) if (!done.Contains(kv.Key)) lines.Add(kv.Key + "=" + kv.Value);
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(P.WtDir);
                    File.WriteAllText(P.WtSettings, string.Join(Environment.NewLine, lines) + Environment.NewLine);
                    shell.NoteOwnWrite(P.WtSettings);
                    return;
                }
                catch (IOException) { Thread.Sleep(80); }
                catch (UnauthorizedAccessException) { Thread.Sleep(80); }
            }
            Log.Write("couldn't save " + P.WtSettings);
        }

        void Put(string key, string value)
        {
            if (Ini.Get(values, key, null) == value) return;
            values[key] = value;
            Changed();
        }

        public bool DragToGroup
        {
            get { return Ini.Bool(values, "DragToGroup", true); }
            set { Put("DragToGroup", value ? "true" : "false"); }
        }
        public bool HoldShift
        {
            get { return Ini.Bool(values, "HoldShift", true); }
            set { Put("HoldShift", value ? "true" : "false"); }
        }
        public double DropDelay
        {
            get { double dd = Math.Max(0, Math.Min(1500, Ini.Num(values, "DropDelayMs", 0))); return dd == 350 ? 0 : dd; }
            set { Put("DropDelayMs", ((int)(Math.Round(value / 50) * 50)).ToString(CultureInfo.InvariantCulture)); }
        }
        bool Icons { get { return Ini.Get(values, "TabStyle", "Full").Equals("Icons", StringComparison.OrdinalIgnoreCase); } }
        public bool StyleFull
        {
            get { return !Icons; }
            set { if (value) Put("TabStyle", "Full"); }
        }
        public bool StyleIcons
        {
            get { return Icons; }
            set { if (value) Put("TabStyle", "Icons"); }
        }

        public bool NewTabButton
        {
            get { return Ini.Bool(values, "NewTabButton", true); }
            set { Put("NewTabButton", value ? "true" : "false"); }
        }

        public bool TaskbarGroups
        {
            get { return Ini.Bool(values, "TaskbarGroups", true); }
            set { Put("TaskbarGroups", value ? "true" : "false"); }
        }

        public bool BadgeIcons
        {
            get { return Ini.Bool(values, "BadgeIcons", true); }
            set { Put("BadgeIcons", value ? "true" : "false"); }
        }

        public bool AppMenus
        {
            get { return Ini.Bool(values, "AppMenus", true); }
            set { Put("AppMenus", value ? "true" : "false"); }
        }

        string Badge { get { return Ini.Get(values, "BadgeSize", "Medium"); } }
        public bool BadgeSmall
        {
            get { return Badge.Equals("Small", StringComparison.OrdinalIgnoreCase); }
            set { if (value) Put("BadgeSize", "Small"); }
        }
        public bool BadgeMedium
        {
            get { return !BadgeSmall && !BadgeLarge; }
            set { if (value) Put("BadgeSize", "Medium"); }
        }
        public bool BadgeLarge
        {
            get { return Badge.Equals("Large", StringComparison.OrdinalIgnoreCase); }
            set { if (value) Put("BadgeSize", "Large"); }
        }

        public bool CompactTabs
        {
            get { return Ini.Bool(values, "CompactTabs", false); }
            set { Put("CompactTabs", value ? "true" : "false"); }
        }

        public double HideDelay
        {
            get { return Math.Max(0, Math.Min(2000, Ini.Num(values, "HideDelayMs", 700))); }
            set { Put("HideDelayMs", ((int)(Math.Round(value / 100) * 100)).ToString(CultureInfo.InvariantCulture)); }
        }
        public string HideDelayText { get { return HideDelay < 1 ? "At once" : (HideDelay / 1000).ToString("0.0#", CultureInfo.CurrentCulture) + " s"; } }

        public double Glass
        {
            get { return Math.Max(0, Math.Min(100, Ini.Num(values, "Glass", 60))); }
            set { Put("Glass", ((int)(Math.Round(value / 5) * 5)).ToString(CultureInfo.InvariantCulture)); }
        }
        public string GlassText { get { return Glass < 1 ? "Off" : ((int)Glass).ToString(CultureInfo.InvariantCulture) + "%"; } }

        // ---- The live preview at the top of the page: a window with its tabs and its taskbar button, drawn with the
        // same colors, sizes and glass Window Tabs uses (Strip.Draw, GlassPill, DrawBadge), so each switch shows its effect.
        bool PvDark { get { return ThemeDark || (ThemeAuto && Theme.SystemDark()); } }
        double PvGlass { get { return Glass / 100.0; } }
        static Brush VGrad(Color top, Color bottom)
        {
            var g = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(0, 1));
            g.Freeze();
            return g;
        }
        static Color Argb(int a, int r, int g, int b) { return Color.FromArgb((byte)Math.Max(0, Math.Min(255, a)), (byte)r, (byte)g, (byte)b); }
        // The row behind the tabs: solid without glass; with glass there is no row, each tab is its own pill.
        public Brush PvRowBg { get { return PvGlass > 0 ? Brushes.Transparent : Theme.Brush(PvDark ? Argb(255, 30, 31, 36) : Argb(255, 251, 251, 253)); } }
        public Brush PvRowLine { get { return PvGlass > 0 ? Brushes.Transparent : Theme.Brush(PvDark ? Argb(46, 255, 255, 255) : Argb(28, 0, 0, 0)); } }
        public Brush PvTabBg
        {
            get
            {
                if (PvGlass <= 0) return Brushes.Transparent;
                int a = (int)Math.Round(252 - 42 * PvGlass);
                Color top = PvDark ? Argb(a, 39, 41, 48) : Argb(a, 250, 250, 253);
                Color frost = Argb((int)((PvDark ? 26 : 70) * PvGlass), 255, 255, 255);
                Color a1 = Theme.Mix(top, Colors.White, frost.A / 255.0);
                a1.A = top.A;
                return VGrad(a1, top);
            }
        }
        public Brush PvTabLine { get { return PvGlass <= 0 ? Brushes.Transparent : Theme.Brush(PvDark ? Argb(62, 255, 255, 255) : Argb(38, 0, 0, 0)); } }
        public Brush PvInk { get { return Theme.Brush(PvDark ? Argb(242, 246, 247, 250) : Argb(232, 22, 24, 30)); } }
        public Brush PvActiveBg { get { return VGrad(PvAccent, Theme.Mix(PvAccent, Colors.Black, 0.12)); } }
        public Brush PvActiveInk { get { return Theme.Brush(Theme.Luma(PvAccent) > 0.62 ? Argb(235, 20, 20, 24) : Colors.White); } }
        Color PvAccent { get { Color a = Theme.Accent; return PvDark && Theme.Luma(a) < 0.18 ? Theme.Mix(a, Colors.White, 0.3) : a; } }
        public Thickness PvTabGap { get { return new Thickness(0, 0, PvGlass > 0 ? 6 : 2, 0); } }
        public double PvTabWidth { get { return Icons ? 40 : 132; } }
        public Visibility PvTitles { get { return Icons ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility PvPlus { get { return NewTabButton ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility PvRow { get { return CompactTabs ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility PvTucked { get { return CompactTabs ? Visibility.Visible : Visibility.Collapsed; } }
        public Brush PvWindowBg { get { return Theme.Brush(PvDark ? Argb(255, 32, 32, 36) : Colors.White); } }
        public Brush PvWindowLine { get { return Theme.Brush(PvDark ? Argb(255, 58, 58, 64) : Argb(255, 222, 222, 228)); } }
        public Brush PvWindowInk { get { return Theme.Brush(PvDark ? Argb(150, 255, 255, 255) : Argb(120, 0, 0, 0)); } }
        public Brush PvWallpaper
        {
            get
            {
                return PvDark ? Theme.Gradient(Color.FromRgb(0x2B, 0x3A, 0x67), Color.FromRgb(0x5A, 0x2E, 0x6E))
                              : Theme.Gradient(Color.FromRgb(0x8F, 0xB4, 0xF2), Color.FromRgb(0xC7, 0xA4, 0xEC));
            }
        }
        // The taskbar follows Windows' own taskbar color, as the badge does.
        bool PvTaskbarDark { get { return Theme.TaskbarDark(); } }
        public Brush PvTaskbar { get { return Theme.Brush(PvTaskbarDark ? Argb(235, 32, 32, 32) : Argb(235, 238, 238, 238)); } }
        public Brush PvTaskbarHot { get { return Theme.Brush(PvTaskbarDark ? Argb(26, 255, 255, 255) : Argb(18, 0, 0, 0)); } }
        public Visibility PvGrouped { get { return TaskbarGroups ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility PvUngrouped { get { return TaskbarGroups ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility PvBadgeNumber { get { return TaskbarGroups && !BadgeIcons ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility PvBadgeApps { get { return TaskbarGroups && BadgeIcons ? Visibility.Visible : Visibility.Collapsed; } }
        // DrawBadge's disc: 12.5, 14.5 or 15.6 of a 16-pixel icon, here on a 24-pixel one.
        public double PvBadgeSize { get { return (BadgeSmall ? 12.5 : BadgeLarge ? 15.6 : 14.5) * 1.5; } }
        public double PvBadgeFont { get { return PvBadgeSize * 0.62; } }
        public Brush PvBadgeBg { get { return Theme.Brush(PvTaskbarDark ? Argb(255, 248, 248, 250) : Argb(245, 50, 50, 54)); } }
        public Brush PvBadgeInk { get { return Theme.Brush(PvTaskbarDark ? Argb(255, 30, 30, 34) : Colors.White); } }

        public string DropDelayText { get { return DropDelay < 1 ? "None" : (DropDelay / 1000).ToString("0.0#", CultureInfo.CurrentCulture) + " s"; } }

        string Top { get { return Ini.Get(values, "TopTabs", "Hover"); } }
        public bool TopHover
        {
            get { return !Top.Equals("Always", StringComparison.OrdinalIgnoreCase); }
            set { if (value) Put("TopTabs", "Hover"); }
        }
        public bool TopAlways
        {
            get { return Top.Equals("Always", StringComparison.OrdinalIgnoreCase); }
            set { if (value) Put("TopTabs", "Always"); }
        }

        string ThemeKey { get { return Ini.Get(values, "Theme", "Auto"); } }
        public bool ThemeAuto
        {
            get { return !ThemeLight && !ThemeDark; }
            set { if (value) Put("Theme", "Auto"); }
        }
        public bool ThemeLight
        {
            get { return ThemeKey.Equals("Light", StringComparison.OrdinalIgnoreCase); }
            set { if (value) Put("Theme", "Light"); }
        }
        public bool ThemeDark
        {
            get { return ThemeKey.Equals("Dark", StringComparison.OrdinalIgnoreCase); }
            set { if (value) Put("Theme", "Dark"); }
        }

        public string NextText { get { return Ini.Get(values, "NextTab", "Win+Alt+PageDown"); } }
        public string PrevText { get { return Ini.Get(values, "PrevTab", "Win+Alt+PageUp"); } }
        public bool HotkeysTaken { get { return On && !Ini.Bool(status, "HotkeysOk", true); } }

        int GroupsOpen { get { return (int)Ini.Num(status, "Groups", 0); } }
        int TabsOpen { get { return (int)Ini.Num(status, "Tabs", 0); } }
        public bool NoSaved { get { return Saved.Count == 0; } }

        public bool On { get { return S.WtRunning && !Shell.Paused; } }
        public string TileText
        {
            get
            {
                int g = GroupsOpen;
                return g == 0 ? "No groups open" : g == 1 ? "1 group open" : g + " groups open";
            }
        }
        // The row at the top of the page: what's grouped now, beside Ungroup all.
        public string GroupsLine
        {
            get
            {
                if (!On) return Shell.Paused ? "The toolkit is paused, so every window is on its own until it resumes." : "None while Window Tabs is off.";
                int g = GroupsOpen;
                if (g == 0) return "None right now.";
                return (g == 1 ? "1 group" : g + " groups") + ", " + TabsOpen + " tabs";
            }
        }
        public bool CanUngroup { get { return On && GroupsOpen > 0; } }

        public string Problem
        {
            get
            {
                if (!S.WtInstalled) return ""; // the Install banner at the top of the page says so
                if (Shell.Paused) return "The toolkit is paused. Window Tabs comes back when you resume.";
                return "";
            }
        }
        public bool HasProblem { get { return Problem.Length > 0; } }
    }

    // ------------------------------------------------------------------ Game Mode page
    // Game Mode's modes are in %LOCALAPPDATA%\GameMode\modes.ini ([Mode] sections: Color=, Blurb=, Game=, App=<process>|Freeze|Calm|Close).
    // presets.ini holds the recommended ones (Game Mode rewrites it each start). status.ini says what's on now.

    static class GmRules
    {
        // A copy of Game Mode's own lists (Rules in GameMode.cs); keep them in step.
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
        static readonly string[] Calls = { "Discord", "Zoom", "Teams", "ms-teams", "Slack", "Skype", "3CXSoftphone", "3CXDesktopApp", "WhatsApp", "Signal", "Webex", "CiscoCollabHost" };
        static readonly string[] Launchers = { "steam", "steamwebhelper", "EpicGamesLauncher", "EADesktop", "Battle.net", "upc", "UbisoftConnect", "GalaxyClient", "RiotClientServices", "RiotClientUx", "XboxPcApp", "Overwolf" };
        static readonly string[] Recorders = { "obs64", "obs32", "Streamlabs OBS", "XSplit.Core" };

        static bool In(string[] list, string name)
        {
            foreach (var s in list) if (s.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string Caution(string name)
        {
            if (In(Calls, name)) return "Calls and voice chat drop while it's frozen. Calm keeps them going.";
            if (In(Launchers, name)) return "Games from this launcher can stop responding while it's frozen. Calm is safer.";
            if (In(Recorders, name)) return "Recording and streaming stop while it's frozen.";
            return "";
        }
        public static string DefaultMethod(string name) { return Caution(name).Length > 0 ? "Calm" : "Freeze"; }

        static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "msedge", "Microsoft Edge" }, { "chrome", "Google Chrome" }, { "firefox", "Firefox" }, { "brave", "Brave" }, { "opera", "Opera" },
            { "Discord", "Discord" }, { "ms-teams", "Microsoft Teams" }, { "Teams", "Microsoft Teams (classic)" }, { "Slack", "Slack" }, { "Zoom", "Zoom" },
            { "3CXSoftphone", "3CX" }, { "OneDrive", "OneDrive" }, { "Dropbox", "Dropbox" }, { "GoogleDriveFS", "Google Drive" },
            { "Creative Cloud", "Adobe Creative Cloud" }, { "PhoneExperienceHost", "Phone Link" }, { "EpicGamesLauncher", "Epic Games Launcher" },
            { "EADesktop", "EA app" }, { "Battle.net", "Battle.net" }, { "upc", "Ubisoft Connect" }, { "GalaxyClient", "GOG Galaxy" },
            { "WhatsApp", "WhatsApp" }, { "Telegram", "Telegram" }, { "Messenger", "Messenger" }, { "steam", "Steam" }, { "steamwebhelper", "Steam (web helper)" },
            { "Spotify", "Spotify" }, { "obs64", "OBS Studio" }
        };

        public static string Friendly(string proc)
        {
            string n;
            if (names.TryGetValue(proc, out n)) return n;
            return proc.Length > 0 ? char.ToUpperInvariant(proc[0]) + proc.Substring(1) : proc;
        }
        public static bool KnownName(string proc) { return names.ContainsKey(proc); }

        // Short names for summaries: "Edge, Chrome and 3 more"
        public static string Short(string proc)
        {
            string f = Friendly(proc);
            return f.StartsWith("Microsoft ") ? f.Substring(10) : f.StartsWith("Google ") && f != "Google Drive" ? f.Substring(7) : f;
        }
    }

    class GmApp : Obs
    {
        public string Proc, Name, Group;
        public bool Open;
        string method = "Freeze";
        public Action Changed;
        public Action<GmApp> RemoveMe;
        public string Result = ""; // from status.ini while the mode is on

        public string NameText { get { return Name; } }
        public string Mono { get { return Name.Length > 0 ? Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public ImageSource AppIcon { get { return AppIcons.For(Proc, null); } }
        public bool NoIcon { get { return AppIcon == null; } }
        public Brush Tile { get { return AppIcon != null ? Brushes.Transparent : SmVm.TileFor(Proc); } }
        public string GroupName { get { return Group; } }
        public string Method
        {
            get { return method; }
            set { if (method == value) return; method = value; RaiseAll(); if (Changed != null) Changed(); }
        }
        public bool IsFreeze { get { return method == "Freeze"; } set { if (value) Method = "Freeze"; } }
        public bool IsCalm { get { return method == "Calm"; } set { if (value) Method = "Calm"; } }
        public bool IsClose { get { return method == "Close"; } set { if (value) Method = "Close"; } }
        public string Caution { get { return method == "Freeze" ? GmRules.Caution(Proc) : method == "Close" ? "Anything unsaved in it could be lost." : ""; } }
        public bool HasCaution { get { return Caution.Length > 0; } }
        public string Meta
        {
            get
            {
                switch (Result)
                {
                    case "frozen": return "Paused now";
                    case "calmed": return "Calmed now";
                    case "closed": return "Closed for now, opens again when you turn the mode off";
                    case "woken": return "Woken because you switched to it";
                    case "using": return "Left alone: you were using it";
                    case "admin": return "Skipped: it runs as administrator";
                    case "protected": return "Never touched: part of Windows or anti-cheat";
                    case "notrunning": return "Wasn't open";
                    case "failed": return "Couldn't be changed";
                }
                return Open ? "Open now" : "Not open right now";
            }
        }
        public double RowOpacity { get { return Open || Result.Length > 0 ? 1.0 : 0.6; } }
        public ICommand Remove { get { return new Cmd(delegate { if (RemoveMe != null) RemoveMe(this); }); } }
    }

    class GmMode
    {
        public string Name = "", Color = "#22C55E", Blurb = "";
        public List<string> Games = new List<string>();
        public List<KeyValuePair<string, string>> Apps = new List<KeyValuePair<string, string>>();

        public static List<GmMode> Read(string path)
        {
            var list = new List<GmMode>();
            string[] lines;
            try { lines = File.Exists(path) ? File.ReadAllLines(path) : new string[0]; } catch { return list; }
            GmMode cur = null;
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                if (line[0] == '[' && line.EndsWith("]")) { cur = new GmMode(); cur.Name = line.Substring(1, line.Length - 2).Trim(); list.Add(cur); continue; }
                int eq = line.IndexOf('=');
                if (cur == null || eq <= 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                if (k.Equals("Color", StringComparison.OrdinalIgnoreCase)) cur.Color = v;
                else if (k.Equals("Blurb", StringComparison.OrdinalIgnoreCase)) cur.Blurb = v;
                else if (k.Equals("Game", StringComparison.OrdinalIgnoreCase)) { foreach (var g in v.Split(',')) if (g.Trim().Length > 0) cur.Games.Add(Clean(g)); }
                else if (k.Equals("App", StringComparison.OrdinalIgnoreCase))
                {
                    var f = v.Split('|');
                    string name = Clean(f[0]);
                    if (name.Length == 0) continue;
                    string m = f.Length > 1 ? f[1].Trim() : GmRules.DefaultMethod(name);
                    m = m.Equals("Calm", StringComparison.OrdinalIgnoreCase) ? "Calm" : m.Equals("Close", StringComparison.OrdinalIgnoreCase) ? "Close" : "Freeze";
                    cur.Apps.Add(new KeyValuePair<string, string>(name, m));
                }
            }
            return list;
        }

        public static string Clean(string n)
        {
            n = n.Trim();
            return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n;
        }

        public static string Text(IEnumerable<GmMode> modes)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Game Mode's modes. The toolkit tray app edits this file; you can too.");
            sb.AppendLine("# App=<process name>|Freeze, Calm or Close.  Game=<process names> turn the mode on while one of them runs.");
            foreach (var m in modes)
            {
                sb.AppendLine();
                sb.AppendLine("[" + m.Name + "]");
                sb.AppendLine("Color=" + m.Color);
                if (m.Blurb.Length > 0) sb.AppendLine("Blurb=" + m.Blurb);
                if (m.Games.Count > 0) sb.AppendLine("Game=" + string.Join(",", m.Games.ToArray()));
                foreach (var a in m.Apps) sb.AppendLine("App=" + a.Key + "|" + a.Value);
            }
            return sb.ToString();
        }

        public GmMode Copy()
        {
            var c = new GmMode();
            c.Name = Name; c.Color = Color; c.Blurb = Blurb;
            c.Games.AddRange(Games);
            c.Apps.AddRange(Apps);
            return c;
        }

        // "Freezes Edge, Chrome and 3 more. Calms Discord and Teams."
        public string Summary()
        {
            var f = new List<string>(); var c = new List<string>(); var x = new List<string>();
            var seen = new HashSet<string>();
            foreach (var a in Apps)
            {
                string s = GmRules.Short(a.Key);
                if (!seen.Add(s + a.Value)) continue;
                (a.Value == "Calm" ? c : a.Value == "Close" ? x : f).Add(s);
            }
            var parts = new List<string>();
            if (f.Count > 0) parts.Add("Freezes " + List(f));
            if (c.Count > 0) parts.Add("Calms " + List(c));
            if (x.Count > 0) parts.Add("Closes " + List(x));
            return parts.Count == 0 ? "No apps yet." : string.Join(". ", parts.ToArray()) + ".";
        }

        static string List(List<string> items)
        {
            if (items.Count <= 4) return items.Count == 1 ? items[0] : string.Join(", ", items.GetRange(0, items.Count - 1).ToArray()) + " and " + items[items.Count - 1];
            return string.Join(", ", items.GetRange(0, 3).ToArray()) + " and " + (items.Count - 3) + " more";
        }
    }

    class GmModeRow : Obs
    {
        public GmMode Mode;
        public GameVm Vm;
        public string Name { get { return Mode.Name; } }
        public Brush Swatch { get { return Theme.Gradient(Theme.Parse(Mode.Color, Colors.Green), Theme.Parse(GameVm.Darker(Mode.Color), Colors.Black)); } }
        public string Mono { get { return Mode.Name.Length > 0 ? Mode.Name.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public bool IsSelected { get { return Vm.Selected == this; } }
        public bool IsActive { get { return Vm.ActiveName.Equals(Mode.Name, StringComparison.OrdinalIgnoreCase); } }
        public bool IsHotkey { get { return Vm.HotkeyMode.Equals(Mode.Name, StringComparison.OrdinalIgnoreCase); } }
        public string Meta
        {
            get
            {
                if (IsActive) return "On now";
                int n = Mode.Apps.Count;
                string s = n == 0 ? "No apps" : n == 1 ? "1 app" : n + " apps";
                if (IsHotkey) s += " · " + Vm.Hotkey.Replace("+", " + ");
                return s;
            }
        }
        public ICommand Select { get { return new Cmd(delegate { Vm.SelectMode(this); }); } }
    }

    class GmPreset : Obs
    {
        public GmMode Mode;
        public GameVm Vm;
        public string Name { get { return Mode.Name; } }
        public string Blurb { get { return Mode.Blurb; } }
        public string Summary { get { return Mode.Summary(); } }
        public Brush Swatch { get { return Theme.Gradient(Theme.Parse(Mode.Color, Colors.Green), Theme.Parse(GameVm.Darker(Mode.Color), Colors.Black)); } }
        public bool Have { get { return Vm.Has(Mode.Name); } }
        public string ActionText { get { return Have ? "Reset" : "Add"; } }
        public string ActionName { get { return (Have ? "Reset " : "Add ") + Mode.Name; } }
        public ICommand Use { get { return new Cmd(delegate { Vm.UsePreset(Mode); }); } }
    }

    class GmColor : Obs
    {
        public string Hex;
        public GameVm Vm;
        public Brush Swatch { get { return new SolidColorBrush(Theme.Parse(Hex, Colors.Green)); } }
        public bool IsSelected
        {
            get { return Vm.Selected != null && Vm.Selected.Mode.Color.Equals(Hex, StringComparison.OrdinalIgnoreCase); }
            set { if (value) Vm.SetColor(Hex); }
        }
    }

    class GameVm : Obs
    {
        readonly Shell shell;
        readonly Debounce save;
        Dictionary<string, string> cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        List<GmMode> modes = new List<GmMode>();
        bool recording, showAll;
        string recordNote = "", note = "";
        int groupSeq;
        DateTime lastOpenCheck;
        HashSet<string> openNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly string[] Palette = { "#22C55E", "#3B82F6", "#A855F7", "#F59E0B", "#EF4444", "#14B8A6", "#EC4899", "#64748B" };

        public ObservableCollection<GmModeRow> Rows { get; private set; }
        public ObservableCollection<GmApp> OpenApps { get; private set; }
        public ObservableCollection<GmApp> OtherApps { get; private set; }
        public ObservableCollection<GmPreset> Presets { get; private set; }
        public ObservableCollection<GmColor> ColorChoices { get; private set; }
        public ObservableCollection<string> GameList { get; private set; }
        public GmModeRow Selected { get; private set; }

        public ICommand Toggle { get; private set; }
        public ICommand ToggleSelected { get; private set; }
        public ICommand AddApp { get; private set; }
        public ICommand AddGame { get; private set; }
        public ICommand ClearGames { get; private set; }
        public ICommand NewMode { get; private set; }
        public ICommand DeleteMode { get; private set; }
        public ICommand UseForHotkey { get; private set; }
        public ICommand SaveShortcut { get; private set; }
        public ICommand Record { get; private set; }
        public ICommand ShowAllCmd { get; private set; }

        public GameVm(Shell shell)
        {
            this.shell = shell;
            save = new Debounce(300, Save);
            Rows = new ObservableCollection<GmModeRow>();
            OpenApps = new ObservableCollection<GmApp>();
            OtherApps = new ObservableCollection<GmApp>();
            Presets = new ObservableCollection<GmPreset>();
            ColorChoices = new ObservableCollection<GmColor>();
            GameList = new ObservableCollection<string>();
            foreach (var hex in Palette) { var c = new GmColor(); c.Hex = hex; c.Vm = this; ColorChoices.Add(c); }
            Toggle = new Cmd(delegate { if (On) shell.GameModeOff(); else shell.GameModeOn(HotkeyMode); });
            ToggleSelected = new Cmd(delegate
            {
                if (Selected == null) return;
                if (Selected.IsActive) shell.GameModeOff(); else shell.GameModeOn(Selected.Name);
            });
            AddApp = new Cmd(delegate { PickApp(false); });
            AddGame = new Cmd(delegate { PickApp(true); });
            ClearGames = new Cmd(delegate { if (Selected == null) return; Selected.Mode.Games.Clear(); Changed(); });
            NewMode = new Cmd(MakeMode);
            DeleteMode = new Cmd(RemoveMode);
            UseForHotkey = new Cmd(delegate { if (Selected != null) Put("HotkeyMode", Selected.Name); });
            SaveShortcut = new Cmd(MakeShortcut);
            Record = new Cmd(delegate { Recording = !Recording; });
            ShowAllCmd = new Cmd(delegate { showAll = !showAll; RaiseAll(); });
        }

        Snap S { get { return shell.State; } }

        public static string Darker(string hex)
        {
            var c = Theme.Parse(hex, Colors.Green);
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", (int)(c.R * 0.62), (int)(c.G * 0.62), (int)(c.B * 0.62));
        }

        // ---- loading and saving

        public void Load()
        {
            cfg = Ini.Read(P.GmSettings);
            modes = GmMode.Read(P.GmModes);
            string keep = Selected != null ? Selected.Name : null;
            Rows.Clear();
            foreach (var m in modes) { var r = new GmModeRow(); r.Mode = m; r.Vm = this; Rows.Add(r); }
            LoadPresets();
            GmModeRow pick = null;
            foreach (var r in Rows) if (keep != null && r.Name.Equals(keep, StringComparison.OrdinalIgnoreCase)) pick = r;
            if (pick == null) foreach (var r in Rows) if (r.IsActive) pick = r;
            if (pick == null && Rows.Count > 0) pick = Rows[0];
            SelectMode(pick);
        }

        void LoadPresets()
        {
            Presets.Clear();
            foreach (var m in GmMode.Read(P.GmPresets)) { var p = new GmPreset(); p.Mode = m; p.Vm = this; Presets.Add(p); }
        }

        public void Flush() { save.Flush(); }

        void Changed()
        {
            if (Selected != null) FillApps();
            save.Kick();
            foreach (var r in Rows) r.RaiseAll();
            foreach (var p in Presets) p.RaiseAll();
            RaiseAll();
        }

        void Save()
        {
            if (Shell.Demo || !Gm.Installed) return;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(P.GmDir);
                    File.WriteAllText(P.GmModes, GmMode.Text(modes));
                    shell.NoteOwnWrite(P.GmModes);
                    return;
                }
                catch (IOException) { Thread.Sleep(80); }
                catch (UnauthorizedAccessException) { Thread.Sleep(80); }
            }
            Log.Write("couldn't save " + P.GmModes);
        }

        void Put(string key, string value)
        {
            if (Ini.Get(cfg, key, null) == value) return;
            cfg[key] = value;
            if (!Shell.Demo && Gm.Installed) { Ini.Update(P.GmSettings, Ini.Pairs(key, value)); shell.NoteOwnWrite(P.GmSettings); }
            foreach (var r in Rows) r.RaiseAll();
            RaiseAll();
        }

        public bool Has(string name)
        {
            foreach (var m in modes) if (m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // ---- the mode being edited

        public void SelectMode(GmModeRow row)
        {
            Selected = row;
            showAll = false;
            GameList.Clear();
            if (row != null) foreach (var g in row.Mode.Games) GameList.Add(g);
            CheckOpen(true);
            FillApps();
            foreach (var r in Rows) r.RaiseAll();
            foreach (var c in ColorChoices) c.RaiseAll();
            RaiseAll();
        }

        // Which apps are open right now (checked at most every few seconds).
        void CheckOpen(bool force)
        {
            if (!force && (DateTime.Now - lastOpenCheck).TotalSeconds < 4) return;
            lastOpenCheck = DateTime.Now;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Shell.Demo) { foreach (var n in new[] { "msedge", "Discord", "OneDrive", "3CXSoftphone", "steam", "steamwebhelper", "PhoneExperienceHost" }) set.Add(n); }
            else foreach (var p in Process.GetProcesses()) { try { set.Add(p.ProcessName); } catch { } p.Dispose(); }
            openNow = set;
        }

        void FillApps()
        {
            OpenApps.Clear();
            OtherApps.Clear();
            GameList.Clear();
            if (Selected == null) return;
            foreach (var g in Selected.Mode.Games) GameList.Add(g);
            var results = Results();
            bool active = Selected.IsActive;
            foreach (var kv in Selected.Mode.Apps)
            {
                var a = new GmApp();
                a.Proc = kv.Key;
                a.Name = GmRules.Friendly(kv.Key);
                a.Group = "gm" + (groupSeq++);
                a.Open = openNow.Contains(kv.Key);
                string res;
                if (active && results.TryGetValue(kv.Key, out res)) a.Result = res == "notrunning" ? "" : res;
                a.Method = kv.Value;
                string proc = kv.Key;
                a.Changed = delegate { SetMethod(proc, a.Method); };
                a.RemoveMe = delegate(GmApp x) { RemoveApp(x.Proc); };
                (a.Open || a.Result.Length > 0 ? OpenApps : OtherApps).Add(a);
            }
        }

        Dictionary<string, string> Results()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in Ini.Get(S.GmStatus, "Apps", "").Split(';'))
            {
                var f = item.Split(':');
                if (f.Length >= 3) d[f[0]] = f[2];
            }
            return d;
        }

        void SetMethod(string proc, string method)
        {
            if (Selected == null) return;
            var apps = Selected.Mode.Apps;
            for (int i = 0; i < apps.Count; i++) if (apps[i].Key.Equals(proc, StringComparison.OrdinalIgnoreCase)) apps[i] = new KeyValuePair<string, string>(apps[i].Key, method);
            Log.Write("Game Mode: " + proc + " set to " + method + " in " + Selected.Name);
            save.Kick();
            foreach (var r in Rows) r.RaiseAll();
            RaiseAll();
        }

        void RemoveApp(string proc)
        {
            if (Selected == null) return;
            Selected.Mode.Apps.RemoveAll(kv => kv.Key.Equals(proc, StringComparison.OrdinalIgnoreCase));
            Changed();
        }

        public void SetColor(string hex)
        {
            if (Selected == null || Selected.Mode.Color.Equals(hex, StringComparison.OrdinalIgnoreCase)) return;
            Selected.Mode.Color = hex;
            foreach (var c in ColorChoices) c.RaiseAll();
            Changed();
        }

        public string ModeName
        {
            get { return Selected != null ? Selected.Name : ""; }
            set
            {
                if (Selected == null) return;
                string v = (value ?? "").Trim().Replace("[", "").Replace("]", "").Replace("|", "");
                foreach (char c in Path.GetInvalidFileNameChars()) v = v.Replace(c.ToString(), "");
                if (v.Length == 0 || v == Selected.Name) { RaiseAll(); return; }
                if (Has(v)) { note = "There's already a mode called " + v + "."; RaiseAll(); return; }
                bool hot = Selected.IsHotkey;
                Selected.Mode.Name = v;
                if (hot) Put("HotkeyMode", v);
                note = "";
                Changed();
            }
        }

        void MakeMode()
        {
            string name = "My mode";
            for (int i = 2; Has(name); i++) name = "My mode " + i;
            var m = new GmMode();
            m.Name = name;
            m.Color = Palette[modes.Count % Palette.Length];
            modes.Add(m);
            var r = new GmModeRow(); r.Mode = m; r.Vm = this;
            Rows.Add(r);
            SelectMode(r);
            Changed();
        }

        void RemoveMode()
        {
            if (Selected == null) return;
            if (Selected.IsActive) shell.GameModeOff();
            int i = Rows.IndexOf(Selected);
            modes.Remove(Selected.Mode);
            Rows.Remove(Selected);
            SelectMode(Rows.Count == 0 ? null : Rows[Math.Max(0, Math.Min(i, Rows.Count - 1))]);
            Changed();
        }

        // Adds a recommended mode, or puts one you have back to how it came.
        public void UsePreset(GmMode preset)
        {
            var copy = preset.Copy();
            int at = -1;
            for (int i = 0; i < modes.Count; i++) if (modes[i].Name.Equals(copy.Name, StringComparison.OrdinalIgnoreCase)) at = i;
            GmModeRow row;
            if (at >= 0)
            {
                copy.Games.AddRange(modes[at].Games); // keep the games you linked
                modes[at] = copy;
                row = Rows[at];
                row.Mode = copy;
                note = copy.Name + " is back to the recommended apps.";
            }
            else
            {
                modes.Add(copy);
                row = new GmModeRow(); row.Mode = copy; row.Vm = this;
                Rows.Add(row);
                note = "Added " + copy.Name + ".";
            }
            SelectMode(row);
            Changed();
        }

        void MakeShortcut()
        {
            if (Selected == null) return;
            string name = Selected.Name;
            Flush();
            if (Shell.Demo) { note = "Saved “" + name + " (Game Mode)” to your desktop."; RaiseAll(); return; }
            note = "Saving…";
            RaiseAll();
            Procs.Background(delegate { Procs.RunAndWait(P.GmExe, "--shortcut \"" + name + "\"", 10000); }, delegate
            {
                string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + " (Game Mode).lnk");
                note = File.Exists(lnk) ? "Saved “" + name + " (Game Mode)” to your desktop. Double-click it to turn " + name + " on or off."
                                        : "Couldn't save the shortcut. Game Mode's log may say why.";
                Log.Write("Game Mode shortcut for " + name + (File.Exists(lnk) ? " saved" : " failed"));
                RaiseAll();
            });
        }

        // A menu of the apps with a window open right now.
        void PickApp(bool game)
        {
            if (Selected == null) return;
            var found = new SortedDictionary<string, string>(StringComparer.CurrentCultureIgnoreCase); // name -> process
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (game) foreach (var g in Selected.Mode.Games) have.Add(g);
            else foreach (var a in Selected.Mode.Apps) have.Add(a.Key);
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero || p.MainWindowTitle.Length == 0) continue;
                    string proc = p.ProcessName;
                    if (have.Contains(proc) || GmRules.Protected.Contains(proc) || AzVm.NotApps.Contains(proc)) continue;
                    string name = GmRules.KnownName(proc) ? GmRules.Friendly(proc) : AzVm.Describe(p, proc);
                    if (found.ContainsKey(name) && found[name] != proc) name = name + " (" + proc + ")";
                    found[name] = proc;
                    have.Add(proc);
                }
                catch { }
                finally { p.Dispose(); }
            }
            var menu = new ContextMenu();
            foreach (var kv in found)
            {
                var item = new MenuItem();
                item.Header = kv.Key;
                string proc = kv.Value;
                item.Click += delegate
                {
                    if (Selected == null) return;
                    if (game) Selected.Mode.Games.Add(proc);
                    else Selected.Mode.Apps.Add(new KeyValuePair<string, string>(proc, GmRules.DefaultMethod(proc)));
                    openNow.Add(proc);
                    Log.Write("Game Mode: added " + proc + (game ? " as a game" : "") + " to " + Selected.Name);
                    Changed();
                };
                menu.Items.Add(item);
            }
            if (found.Count == 0)
            {
                var none = new MenuItem();
                none.Header = game ? "Start the game first, then add it here" : "Open the app first, then add it here";
                none.IsEnabled = false;
                menu.Items.Add(none);
            }
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        // ---- status from Game Mode (about once a second)

        string lastStatus = "";
        public void StatusChanged()
        {
            CheckOpen(false);
            string key = string.Join("|", new[] { Ini.Get(S.GmStatus, "On", ""), Ini.Get(S.GmStatus, "Mode", ""), Ini.Get(S.GmStatus, "Apps", ""), Ini.Get(S.GmStatus, "Busy", "") });
            if (key != lastStatus) { lastStatus = key; FillApps(); }
            foreach (var r in Rows) r.RaiseAll();
            RaiseAll();
        }

        // ---- shortcut key

        public string Hotkey { get { return Ini.Get(cfg, "Hotkey", "Ctrl+Alt+G"); } }
        public string HotkeyMode
        {
            get
            {
                string m = Ini.Get(cfg, "HotkeyMode", "Gaming");
                if (Has(m) || modes.Count == 0) return m;
                return modes[0].Name;
            }
        }
        public string HotkeyText { get { return recording ? "Press the new shortcut…" : Hotkey.Replace("+", " + "); } }
        public string RecordText { get { return recording ? "Cancel" : "Change"; } }
        public string HotkeyHint { get { return "Turns " + HotkeyMode + " on and off from any app. Use Ctrl or Alt with a key, or a function key."; } }
        public bool Recording { get { return recording; } set { recording = value; recordNote = ""; RaiseAll(); } }
        public string RecordNote { get { return recordNote; } }
        public bool HasRecordNote { get { return recordNote.Length > 0; } }
        public bool HotkeyTaken { get { return S.GmRunning && !Ini.Bool(S.GmStatus, "HotkeyOk", true); } }
        public string TakenText { get { return Hotkey.Replace("+", " + ") + " is already used by another app, so it does nothing. Click Change and pick another shortcut."; } }

        public bool OfferKey(Key key, ModifierKeys mods)
        {
            if (!recording) return false;
            if (key == Key.Escape) { Recording = false; return true; }
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin) return true;
            bool fkey = key >= Key.F1 && key <= Key.F24;
            if ((mods & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 && !fkey && key != Key.Pause && key != Key.Scroll) return true;
            int vk = KeyInterop.VirtualKeyFromKey(key);
            var wf = (WF.Keys)vk;
            var parts = new List<string>();
            if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
            string name = wf.ToString();
            if (wf >= WF.Keys.D0 && wf <= WF.Keys.D9) name = name.Substring(1);
            parts.Add(name);
            string combo = string.Join("+", parts.ToArray());
            if (!combo.Equals(Hotkey, StringComparison.OrdinalIgnoreCase) && !Free(mods, vk))
            {
                recordNote = combo.Replace("+", " + ") + " is already used by another app. Try another.";
                RaiseAll();
                return true;
            }
            recording = false;
            recordNote = "";
            Put("Hotkey", combo);
            Log.Write("Game Mode shortcut set to " + combo);
            return true;
        }

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);

        // True if no other app holds this shortcut (tries it for a moment, then lets it go).
        static bool Free(ModifierKeys mods, int vk)
        {
            if (Shell.Demo) return true;
            uint m = 0x4000;
            if ((mods & ModifierKeys.Alt) != 0) m |= 1;
            if ((mods & ModifierKeys.Control) != 0) m |= 2;
            if ((mods & ModifierKeys.Shift) != 0) m |= 4;
            if (!RegisterHotKey(IntPtr.Zero, 0x5A18, m, (uint)vk)) return false;
            UnregisterHotKey(IntPtr.Zero, 0x5A18);
            return true;
        }

        public bool WakeOnSwitch { get { return Ini.Bool(cfg, "WakeOnSwitch", true); } set { Put("WakeOnSwitch", value ? "true" : "false"); } }
        public bool Indicator { get { return Ini.Bool(cfg, "Indicator", true); } set { Put("Indicator", value ? "true" : "false"); } }

        // ---- what the page shows

        public bool On { get { return S.GmRunning && Ini.Bool(S.GmStatus, "On", false) && !Shell.Paused; } }
        public string ActiveName { get { return On ? Ini.Get(S.GmStatus, "Mode", "") : ""; } }
        public bool Busy { get { return Ini.Bool(S.GmStatus, "Busy", false); } }
        public bool CanToggle { get { return S.GmInstalled && S.GmEnabled && !Shell.Paused && Rows.Count > 0; } }

        GmMode ModeNamed(string name)
        {
            foreach (var m in modes) if (m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return m;
            return null;
        }

        public string Counts
        {
            get
            {
                int frozen = 0, calmed = 0, closed = 0;
                foreach (var r in Results().Values) { if (r == "frozen") frozen++; else if (r == "calmed") calmed++; else if (r == "closed") closed++; }
                var parts = new List<string>();
                if (frozen > 0) parts.Add(frozen + (frozen == 1 ? " app paused" : " apps paused"));
                if (calmed > 0) parts.Add(calmed + " calmed");
                if (closed > 0) parts.Add(closed + " closed");
                double mb = Ini.Num(S.GmStatus, "FreedMB", 0);
                if (mb >= 100) parts.Add((mb >= 1024 ? (mb / 1024).ToString("0.0", CultureInfo.CurrentCulture) + " GB" : mb.ToString("0", CultureInfo.CurrentCulture) + " MB") + " freed");
                return parts.Count == 0 ? "None of its apps are open." : string.Join(" · ", parts.ToArray());
            }
        }

        public string TileText { get { return On ? ActiveName + " on" : "Ready · " + HotkeyMode; } }

        public bool HasSelected { get { return Selected != null; } }
        public bool NoModes { get { return Rows.Count == 0; } }
        public string SelectedBlurb { get { return Selected == null ? "" : Selected.Mode.Blurb.Length > 0 ? Selected.Mode.Blurb : "Your own mode."; } }
        public string SelectedCta { get { return Selected != null && Selected.IsActive ? "Turn off" : "Turn on"; } }
        public bool SelectedIsHotkey { get { return Selected != null && Selected.IsHotkey; } }
        public bool SelectedNotHotkey { get { return Selected != null && !Selected.IsHotkey; } }
        public string HotkeyBadge { get { return "Turned on by " + Hotkey.Replace("+", " + "); } }
        public bool HasOpenApps { get { return OpenApps.Count > 0; } }
        public bool NoOpenApps { get { return Selected != null && OpenApps.Count == 0; } }
        public string OpenHeader
        {
            get
            {
                if (Selected == null) return "";
                if (Selected.IsActive) return "What it's doing now";
                return OpenApps.Count == 0 ? "None of its apps are open right now" : "Open now";
            }
        }
        public bool HasOtherApps { get { return OtherApps.Count > 0; } }
        public bool ShowOthers { get { return showAll && OtherApps.Count > 0; } }
        public string OthersText
        {
            get
            {
                int n = OtherApps.Count;
                if (showAll) return "Hide the apps that aren't open";
                var names = new List<string>();
                foreach (var a in OtherApps) { string s = GmRules.Short(a.Proc); if (!names.Contains(s)) names.Add(s); }
                string list = names.Count <= 3 ? string.Join(", ", names.ToArray()) : string.Join(", ", names.GetRange(0, 3).ToArray()) + " and " + (names.Count - 3) + " more";
                return "Also in this mode when they're open: " + list;
            }
        }
        public string OthersButton { get { return showAll ? "Hide" : "Show all"; } }
        public bool HasGames { get { return GameList.Count > 0; } }
        public string GamesText
        {
            get
            {
                if (Selected == null || Selected.Mode.Games.Count == 0) return "Not linked to a game. Start a game, then add it here.";
                var names = new List<string>();
                foreach (var g in Selected.Mode.Games) names.Add(GmRules.Friendly(g));
                return "Turns on while " + string.Join(" or ", names.ToArray()) + " runs, and off when it closes.";
            }
        }
        public string Note { get { return note; } }
        public bool HasNote { get { return note.Length > 0; } }

        public string Problem
        {
            get
            {
                if (!S.GmInstalled) return "";
                if (Shell.Paused) return "The toolkit is paused. Game Mode comes back when you resume.";
                return "";
            }
        }
        public bool HasProblem { get { return Problem.Length > 0; } }

        // Sample data for the self-test pictures.
        public void Sample()
        {
            modes.Clear();
            foreach (var m in GmMode.Read(P.GmPresets)) modes.Add(m);
            if (modes.Count == 0)
            {
                var g = new GmMode(); g.Name = "Gaming"; g.Color = "#22C55E"; g.Blurb = "More memory and CPU for your game. Chat and calls stay connected.";
                g.Apps.Add(new KeyValuePair<string, string>("msedge", "Freeze")); g.Apps.Add(new KeyValuePair<string, string>("chrome", "Freeze"));
                g.Apps.Add(new KeyValuePair<string, string>("Discord", "Calm")); g.Apps.Add(new KeyValuePair<string, string>("3CXSoftphone", "Calm"));
                g.Apps.Add(new KeyValuePair<string, string>("OneDrive", "Freeze")); g.Apps.Add(new KeyValuePair<string, string>("PhoneExperienceHost", "Freeze"));
                g.Games.Add("eldenring");
                modes.Add(g);
                var f = new GmMode(); f.Name = "Focus"; f.Color = "#3B82F6"; f.Blurb = "Quiets chat and games while you work.";
                f.Apps.Add(new KeyValuePair<string, string>("Discord", "Freeze")); f.Apps.Add(new KeyValuePair<string, string>("steam", "Freeze"));
                modes.Add(f);
                foreach (var m in modes) { var p = new GmPreset(); p.Mode = m.Copy(); p.Vm = this; Presets.Add(p); }
            }
            Rows.Clear();
            foreach (var m in modes) { var r = new GmModeRow(); r.Mode = m; r.Vm = this; Rows.Add(r); }
            cfg["Hotkey"] = "Ctrl+Alt+G";
            cfg["HotkeyMode"] = "Gaming";
            S.GmStatus = Ini.Pairs("On", "true", "Mode", "Gaming", "FreedMB", "2150", "Apps", "msedge:Freeze:frozen;chrome:Freeze:notrunning;Discord:Calm:calmed;3CXSoftphone:Calm:calmed;OneDrive:Freeze:frozen;PhoneExperienceHost:Freeze:frozen", "HotkeyOk", "true");
            SelectMode(Rows[0]);
        }
    }

    // ------------------------------------------------------------------ Appearance page

    class LookVm : Obs
    {
        readonly Shell shell;
        string custom;
        public ObservableCollection<Choice> Swatches { get; private set; }
        public ICommand UseCustom { get; private set; }
        public ICommand Surprise { get; private set; }

        public LookVm(Shell shell)
        {
            this.shell = shell;
            Swatches = new ObservableCollection<Choice>();
            foreach (var s in Theme.Swatches)
            {
                Brush b = s[1] == "Windows" ? Theme.Brush(Theme.WindowsAccent()) : Theme.Brush(s[1]);
                var c = new Choice(s[1], s[0], b, delegate(Choice picked) { Theme.AccentKey = picked.Key; Changed(); });
                Swatches.Add(c);
            }
            custom = Theme.Hex(Theme.AccentFor(Theme.AccentKey));
            MarkSwatches();
            UseCustom = new Cmd(delegate
            {
                string hex = Theme.CleanHex(custom);
                if (hex == null) { CustomProblem = "Type a color like #3B6CF6."; Raise("CustomProblem"); Raise("HasCustomProblem"); return; }
                CustomProblem = "";
                Theme.AccentKey = hex;
                Changed();
            });
            // Picks a random accent that isn't the current one, from a wide range of hues.
            Surprise = new Cmd(delegate
            {
                var rnd = new Random();
                Color c;
                do { c = Theme.Shift(Color.FromRgb(0x3B, 0x6C, 0xF6), rnd.Next(0, 360), (rnd.NextDouble() - 0.5) * 0.12); }
                while (Theme.Luma(c) > 0.6 || Theme.Hex(c) == Theme.Hex(Theme.Accent));
                Theme.AccentKey = Theme.Hex(c);
                Changed();
            });
        }

        void MarkSwatches()
        {
            foreach (var c in Swatches) c.Mark(string.Equals(c.Key, Theme.AccentKey, StringComparison.OrdinalIgnoreCase));
        }

        void Changed()
        {
            Theme.Save();
            Theme.Apply();
            custom = Theme.Hex(Theme.AccentFor(Theme.AccentKey));
            MarkSwatches();
            shell.UpdateIcon();
            RaiseAll();
        }

        public string CustomHex { get { return custom; } set { custom = value; Raise("CustomHex"); Raise("CustomBrush"); } }
        public Brush CustomBrush { get { string h = Theme.CleanHex(custom); return h == null ? (Brush)Brushes.Transparent : Theme.Brush(h); } }
        public string CustomProblem { get; private set; }
        public bool HasCustomProblem { get { return !string.IsNullOrEmpty(CustomProblem); } }

        public bool ThemeSystem { get { return Theme.Mode == "System"; } set { if (value) { Theme.Mode = "System"; Changed(); } } }
        public bool ThemeLight { get { return Theme.Mode == "Light"; } set { if (value) { Theme.Mode = "Light"; Changed(); } } }
        public bool ThemeDark { get { return Theme.Mode == "Dark"; } set { if (value) { Theme.Mode = "Dark"; Changed(); } } }
        public bool TintOff { get { return Theme.Tint == "Off"; } set { if (value) { Theme.Tint = "Off"; Changed(); } } }
        public bool TintSoft { get { return Theme.Tint == "Soft"; } set { if (value) { Theme.Tint = "Soft"; Changed(); } } }
        public bool TintRich { get { return Theme.Tint == "Rich"; } set { if (value) { Theme.Tint = "Rich"; Changed(); } } }
        public bool IconOyster { get { return Theme.Icon == "Oyster"; } set { if (value) { Theme.Icon = "Oyster"; Changed(); } } }
        public bool IconDot { get { return Theme.Icon == "Dot"; } set { if (value) { Theme.Icon = "Dot"; Changed(); } } }
        public bool IconMode { get { return Theme.Icon == "Mode"; } set { if (value) { Theme.Icon = "Mode"; Changed(); } } }
        public bool Motion { get { return Theme.Motion; } set { Theme.Motion = value; Changed(); } }
        public bool Clicks { get { return Theme.Clicks; } set { Theme.Clicks = value; Changed(); } }
        public bool Mica { get { return Theme.Mica && Theme.MicaSupported; } set { Theme.Mica = value; Changed(); } }
        public bool MicaSupported { get { return Theme.MicaSupported; } }
        public string MicaHint
        {
            get
            {
                return Theme.MicaSupported ? "Lets your desktop colors show softly through the settings window, like Windows 11’s own apps."
                                           : "Needs Windows 11 (version 22H2 or later).";
            }
        }
    }

    // ------------------------------------------------------------------ automatic updates
    // Every few hours: download manifest.ini from the website (a few hundred bytes) and compare each
    // tool's version with %LOCALAPPDATA%\OysterToolkit\installed.ini (written by the installer).
    // When something you have is newer, and you've been away from the PC for 10 minutes, it downloads
    // install.ps1 from the same site and runs it hidden with OYSTER_MODE=update. That reinstalls only the
    // tools that changed and keeps their settings. The installer writes update-status.ini when it's done.
    // Updating the tray app itself closes this copy; the installer starts the new one.
    static class Updater
    {
        // The website moved with the rename. Until the new address is live, updates come from the old one.
        static readonly string[] Sites = { Program.Site, Legacy.Site };
        static string site = Program.Site; // where the last manifest.ini came from
        static readonly TimeSpan CheckEvery = TimeSpan.FromHours(3);
        static readonly TimeSpan IdleNeeded = TimeSpan.FromMinutes(10);
        static readonly TimeSpan RetryAfter = TimeSpan.FromHours(6);

        public static string State = "idle";       // idle | checking | current | ready | updating | error
        public static string Error = "";
        public static string PendingText = "";     // "Leanback Mode 1.4, AutoZoom 1.2"
        public static string NewText = "";         // tools on the website that aren't on this PC: "Sound Mixer, Window Tabs"
        public static string InstallingId = "";    // the tool an Install button is installing right now
        public static DateTime LastCheck;
        public static event Action Changed;
        public static event Action QuitRequested;   // the tray app closes itself (Restart)
        public static event Action Finished;   // an install or update just ended: re-read what's on the PC

        static string pendingBuild, installerUrl;
        static DateTime nextCheck, lastAttempt;
        static Process running;
        static DispatcherTimer timer;

        static string StatusFile { get { return Path.Combine(P.Data, "update-status.ini"); } }
        static string VersionFile { get { return Path.Combine(P.Data, "installed.ini"); } }
        static string WorkDir { get { return Path.Combine(P.Data, "updates"); } }

        public static bool Auto
        {
            get { return Ini.Bool(Ini.Read(P.Settings), "AutoUpdate", true); }
            set
            {
                Ini.Update(P.Settings, Ini.Pairs("AutoUpdate", value ? "true" : "false"));
                Log.Write("automatic updates " + (value ? "on" : "off"));
                Raise();
            }
        }

        // What the last automatic update did, from update-status.ini ("" if nothing yet).
        public static string LastResult
        {
            get
            {
                var d = Ini.Read(StatusFile);
                string result = Ini.Get(d, "Result", ""), when = Ini.Get(d, "Checked", "");
                DateTime t;
                string at = DateTime.TryParseExact(when, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? Friendly(t) : when;
                if (result == "updated") return "Last update " + at + ": " + Ini.Get(d, "Updated", "") + ".";
                if (result == "failed") return "The last update (" + at + ") didn\u2019t finish: " + Ini.Get(d, "Failed", "") + ". It tries again later; the log is in the logs folder.";
                return "";
            }
        }

        // What needs you, so the tray icon can show a dot: "" (nothing), "available" (an update is waiting and
        // automatic updates are off), "restart" (a newer toolkit is installed but this copy is still the old
        // one) or "failed" (the last update didn't finish). With automatic updates on, a normal update
        // installs by itself and never shows a dot.
        public static string Attention
        {
            get
            {
                if (Shell.Demo) return "";
                if (State == "updating") return "";
                if (RestartNeeded) return "restart";
                if (State == "ready" && !Auto) return "available";
                if (FailedStamp.Length > 0 && FailedStamp != Ini.Get(Ini.Read(P.Settings), "DismissedUpdateFailure", "")) return "failed";
                return "";
            }
        }

        static bool RestartNeeded
        {
            get
            {
                Version mine, installed;
                if (!Version.TryParse(Program.Version, out mine)) return false;
                if (!Version.TryParse(Ini.Get(Ini.Read(VersionFile), "toolkit", ""), out installed)) return false;
                return installed > mine;
            }
        }

        static string FailedStamp
        {
            get
            {
                var d = Ini.Read(StatusFile);
                return Ini.Get(d, "Result", "") == "failed" ? Ini.Get(d, "Checked", "") : "";
            }
        }

        public static string AttentionTitle
        {
            get
            {
                switch (Attention)
                {
                    case "available": return "Update available";
                    case "restart": return "Restart to finish updating";
                    case "failed": return "An update didn\u2019t finish";
                }
                return "";
            }
        }

        public static string AttentionText
        {
            get
            {
                switch (Attention)
                {
                    case "available": return PendingText + ". Automatic updates are off, so it waits for you.";
                    case "restart": return "The toolkit was updated to " + Ini.Get(Ini.Read(VersionFile), "toolkit", "") + ". Restart the tray app to start using it.";
                    case "failed":
                        string failed = Ini.Get(Ini.Read(StatusFile), "Failed", "");
                        return (failed.Length > 0 ? failed + " " : "") + "couldn\u2019t be updated. It tries again later if automatic updates are on.";
                }
                return "";
            }
        }

        public static string AttentionAction
        {
            get { return Attention == "available" ? "Update now" : Attention == "restart" ? "Restart now" : Attention == "failed" ? "Try again" : ""; }
        }

        public static void AttentionAct()
        {
            switch (Attention)
            {
                case "available": UpdateNow(); break;
                case "restart": Restart(); break;
                case "failed": Dismiss(); CheckNow(); break;
            }
        }

        // "Dismiss" on a failure: the dot goes away until a different update fails.
        public static void Dismiss()
        {
            string stamp = FailedStamp;
            if (stamp.Length > 0) Ini.Update(P.Settings, Ini.Pairs("DismissedUpdateFailure", stamp));
            Raise();
        }

        public static void Restart()
        {
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                var psi = new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & start \"\" \"" + exe + "\"");
                psi.CreateNoWindow = true; psi.UseShellExecute = false;
                Process.Start(psi);
                Log.Write("restarting to use the updated version");
                if (QuitRequested != null) QuitRequested();
            }
            catch (Exception ex) { Log.Write("restart failed: " + ex.Message); }
        }

        public static string Friendly(DateTime t)
        {
            if (t.Date == DateTime.Today) return "today at " + t.ToString("t", CultureInfo.CurrentCulture);
            if (t.Date == DateTime.Today.AddDays(-1)) return "yesterday at " + t.ToString("t", CultureInfo.CurrentCulture);
            return t.ToString("MMM d", CultureInfo.CurrentCulture) + " at " + t.ToString("t", CultureInfo.CurrentCulture);
        }

        static void Raise() { if (Changed != null) Changed(); }

        public static void Start()
        {
            if (Shell.Demo) return;
            var d = Ini.Read(P.Settings);
            DateTime t;
            if (DateTime.TryParseExact(Ini.Get(d, "LastUpdateAttempt", ""), "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) lastAttempt = t;
            nextCheck = DateTime.Now.AddMinutes(2);
            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(30);
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        static void Tick()
        {
            if (running != null)
            {
                bool exited = true;
                try { exited = running.HasExited; } catch { }
                if (!exited) return;
                running.Dispose(); running = null;
                if (InstallingId.Length > 0) Log.Write("install finished: " + PendingText);
                else Log.Write("update finished: " + LastResult);
                InstallingId = "";
                State = "idle";
                Raise();
                if (Finished != null) Finished();
                Check(false); // see what's left
                return;
            }
            if (State == "checking" || State == "updating") return;
            if (DateTime.Now >= nextCheck) Check(false); // with automatic updates off it still checks (so the tray dot can say so) but never installs
            else if (State == "ready" && Auto && !Shell.Paused && IdleTime() >= IdleNeeded && DateTime.Now - lastAttempt >= RetryAfter)
                Install();
        }

        public static void CheckNow() { if (State != "checking" && State != "updating") Check(true); }

        public static void UpdateNow() { if (State == "ready") Install(); }

        static void Check(bool manual)
        {
            nextCheck = DateTime.Now + CheckEvery;
            State = "checking";
            Raise();
            string err = null;
            var pending = new List<string>();
            var fresh = new List<string>();
            string build = null, url = null;
            Procs.Background(delegate
            {
                try
                {
                    var m = ParseIni(DownloadFromSite("manifest.ini"));
                    build = Ini.Get(m, "build", "");
                    url = Ini.Get(m, "installer", "");
                    var have = Ini.Read(VersionFile);
                    foreach (var raw in Ini.Get(m, "tools", "").Split(','))
                    {
                        string id = raw.Trim();
                        if (id.Length == 0) continue;
                        string newest = Ini.Get(m, id + ".version", "");
                        if (newest.Length == 0 || Ini.Bool(m, id + ".admin", false)) continue;
                        string mine = Ini.Get(have, id, "");
                        if (mine.Length == 0)
                        {
                            string detect = Ini.Get(m, id + ".detect", "");
                            if ((detect.Length == 0 || !File.Exists(Environment.ExpandEnvironmentVariables(detect))) && !Replaces(m, id, have))
                            {
                                fresh.Add(Ini.Get(m, id + ".name", id)); // not installed: updates leave it alone, but say it's there
                                continue;
                            }
                            mine = "?";
                        }
                        if (mine != newest) pending.Add(Ini.Get(m, id + ".name", id) + " " + newest);
                    }
                }
                catch (Exception ex) { err = ex.Message; }
            }, delegate
            {
                LastCheck = DateTime.Now;
                if (err == null) NewText = string.Join(", ", fresh.ToArray());
                if (err != null)
                {
                    State = "error"; Error = err;
                    nextCheck = DateTime.Now.AddMinutes(30);
                    Log.Write("update check failed: " + err);
                }
                else if (pending.Count == 0) { State = "current"; PendingText = ""; }
                else
                {
                    State = "ready"; PendingText = string.Join(", ", pending.ToArray());
                    pendingBuild = build; installerUrl = url;
                    Log.Write("update available (" + build + "): " + PendingText);
                }
                Raise();
            });
        }

        // True when a tool this one took over is on the PC (Sound Mixer took over Mic Mute): the update
        // brings the new one in, and its installer moves the old one's settings over and removes it.
        static bool Replaces(Dictionary<string, string> m, string id, Dictionary<string, string> have)
        {
            foreach (var pair in Ini.Get(m, id + ".replaces", "").Split(','))
            {
                var f = pair.Split('|');
                if (f[0].Trim().Length == 0) continue;
                if (Ini.Get(have, f[0].Trim(), "").Length > 0) return true;
                if (f.Length > 1 && f[1].Trim().Length > 0 && File.Exists(Environment.ExpandEnvironmentVariables(f[1].Trim()))) return true;
            }
            return false;
        }

        static void Install()
        {
            lastAttempt = DateTime.Now;
            Ini.Update(P.Settings, Ini.Pairs("LastUpdateAttempt", lastAttempt.ToString("o", CultureInfo.InvariantCulture)));
            RunInstaller("update", null);
        }

        // The Install button on a tool that isn't on this PC yet: the same installer, for just that tool.
        public static void InstallTool(string id, string name)
        {
            if (Shell.Demo || State == "checking" || State == "updating") return;
            InstallingId = id;
            PendingText = name;
            RunInstaller("install", id);
        }

        static void RunInstaller(string mode, string tools)
        {
            State = "updating";
            Raise();
            string err = null, script = Path.Combine(WorkDir, "install.ps1"), log = Path.Combine(P.Data, "update-log.txt");
            string url = installerUrl, build = pendingBuild;
            Process proc = null;
            Procs.Background(delegate
            {
                try
                {
                    // Only ever run the installer from the toolkit's own website.
                    string text = null;
                    if (!string.IsNullOrEmpty(url) && Array.Exists(Sites, delegate(string w) { return url.StartsWith(w, StringComparison.OrdinalIgnoreCase); }))
                        try { text = Download(url + "?t=" + DateTime.UtcNow.Ticks); } catch { }
                    if (text == null) text = DownloadFromSite("install.ps1");
                    if (text.IndexOf("##OYSTER-POWERSHELL-BELOW##", StringComparison.Ordinal) < 0) throw new Exception("the download wasn't the toolkit installer");
                    Directory.CreateDirectory(WorkDir);
                    File.WriteAllText(script, text, Encoding.ASCII);
                    string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
                    string cmd = "Start-Transcript -LiteralPath '" + log.Replace("'", "''") + "' -Force | Out-Null; " +
                                 "try { & '" + script.Replace("'", "''") + "' } finally { Stop-Transcript | Out-Null }";
                    var psi = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"" + cmd + "\"");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.WorkingDirectory = WorkDir;
                    psi.EnvironmentVariables["OYSTER_MODE"] = mode;
                    if (tools != null) psi.EnvironmentVariables["OYSTER_TOOLS"] = tools;
                    proc = Process.Start(psi);
                }
                catch (Exception ex) { err = ex.Message; }
            }, delegate
            {
                if (err != null)
                {
                    State = "error"; Error = err;
                    InstallingId = "";
                    Log.Write(mode + " failed to start: " + err);
                }
                else
                {
                    running = proc;
                    Log.Write(mode == "update" ? "updating to " + build + ": " + PendingText : "installing " + PendingText);
                }
                Raise();
            });
        }

        // A file from the toolkit's website: the one the last check used first, then the others.
        static string DownloadFromSite(string file)
        {
            Exception first = null;
            var order = new List<string> { site };
            foreach (var w in Sites) if (!order.Contains(w)) order.Add(w);
            foreach (var w in order)
            {
                try
                {
                    string text = Download(w + file + "?t=" + DateTime.UtcNow.Ticks);
                    site = w;
                    return text;
                }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            throw first;
        }

        // A program from the website (the setup app), saved to path. False if no site had it.
        public static bool DownloadFile(string file, string path)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            foreach (var w in Sites)
            {
                try
                {
                    using (var wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "OysterToolkit/" + Program.Version;
                        byte[] data = wc.DownloadData(w + file + "?t=" + DateTime.UtcNow.Ticks);
                        if (data.Length < 4096 || data[0] != (byte)'M' || data[1] != (byte)'Z') continue; // not a Windows program
                        File.WriteAllBytes(path, data);
                        return true;
                    }
                }
                catch { }
            }
            return false;
        }

        static string Download(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "OysterToolkit/" + Program.Version;
                wc.Headers[HttpRequestHeader.CacheControl] = "no-cache";
                wc.Encoding = Encoding.UTF8;
                return wc.DownloadString(url);
            }
        }

        static Dictionary<string, string> ParseIni(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            if (!d.ContainsKey("tools")) throw new Exception("the update list from the website was empty");
            return d;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        // Time since the last key press, mouse move or controller input (AntiMicroX's counts too).
        static TimeSpan IdleTime()
        {
            var info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(info);
            if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
            return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime));
        }
    }

    // ------------------------------------------------------------------ Help page

    // One question on the Help page: folded until it's clicked, with an optional button under the answer.
    class HelpItem : Obs
    {
        bool open;
        public string Question { get; set; }
        public string Answer { get; set; }
        public string ActionText { get; set; }
        public ICommand Action { get; set; }
        public bool HasAction { get { return Action != null && !string.IsNullOrEmpty(ActionText); } }
        public bool Open { get { return open; } set { if (Set(ref open, value)) Raise("Name"); } }
        public string Name { get { return Question + (open ? ", open" : ""); } }
        public ICommand Toggle { get { return new Cmd(delegate { Open = !Open; }); } }
    }

    // The questions for one tool (or the toolkit itself), under its icon and name.
    class HelpGroup : Obs
    {
        public string Title { get; set; }
        public string IconId { get; set; }
        public ImageSource Icon { get { return TonalIcons.ForId(IconId); } }
        public List<HelpItem> Items { get; private set; }
        public HelpGroup(string title, string iconId) { Title = title; IconId = iconId; Items = new List<HelpItem>(); }
        public HelpGroup Q(string question, string answer) { return Q(question, answer, null, null); }
        public HelpGroup Q(string question, string answer, string actionText, Action action)
        {
            Items.Add(new HelpItem { Question = question, Answer = answer, ActionText = actionText, Action = action == null ? null : new Cmd(action) });
            return this;
        }
    }

    // Answers to what most often trips people up, grouped by tool. Plain text only: no ellipses (the build checks).
    class HelpVm : Obs
    {
        public List<HelpGroup> Groups { get; private set; }
        public ICommand OpenIssues { get { return new Cmd(delegate { Procs.Open(Program.Repo + "/issues"); }); } }
        public ICommand OpenLogs { get { return new Cmd(delegate { Directory.CreateDirectory(P.Data); Procs.Open(P.Data); }); } }

        public HelpVm(MainVm vm)
        {
            Groups = new List<HelpGroup>();
            Action<string> go = delegate(string page) { vm.Page = page; };

            Groups.Add(new HelpGroup("Leanback Mode", "leanback")
                .Q("How do I pair my controller?",
                   "Pair it with Windows first. Put the controller in pairing mode (on most pads, hold its pairing or Share button until the light flashes fast), then open Settings > Bluetooth & devices > Add device > Bluetooth. A USB cable or the controller's own wireless dongle works too. Any controller Windows sees as a game controller works, and turning it on switches to Leanback mode by itself.",
                   "Open Bluetooth settings", delegate { Procs.Open("ms-settings:bluetooth"); })
                .Q("What does each button do?",
                   "The left stick moves the pointer, A clicks, X right-clicks and B presses Enter. Hold Y for a fast pointer. The right stick scrolls up and down and switches browser tabs left and right. LB and RB go back and forward, Select jumps back to the last window (Alt+Tab), and Start opens the Start menu. Hold LT for volume and window switching. You can change every button on the Leanback Mode page, under Buttons.",
                   "Open Leanback Mode", delegate { go("lean"); })
                .Q("The screen is still zoomed in",
                   "Press Ctrl+Alt+T, or click the Leanback tile in the tray panel, to go back to desktop mode. That puts your desktop scaling back. If everything still looks too big, open Settings > System > Display and set Scale back to your usual size.",
                   "Open display settings", delegate { Procs.Open("ms-settings:display"); })
                .Q("Leanback mode stays on after I turn the controller off",
                   "If the controller was left alone for 5 minutes and fell asleep, Leanback mode stays on on purpose, so a nap mid-movie doesn't shrink the screen. Press Ctrl+Alt+T to go back to the desktop, or turn off \"Stay in Leanback mode when the controller falls asleep\" on the Leanback Mode page.")
                .Q("The Home button opens the Xbox Game Bar",
                   "Press Win+G, open the Game Bar's settings and untick \"Open Game Bar using this button on a controller\". Then you can give the Home button an action of your own on the Leanback Mode page.")
                .Q("I turned the controller on during a game and nothing changed",
                   "That's on purpose. While a game fills the screen, Leanback Mode waits: switching under a full-screen game makes many games minimize, and the controller would stop reaching it. The controller stays with the game, and Leanback mode (or desktop mode) comes on as soon as you leave the game or close it. The controller then works as a mouse again by itself.")
                .Q("How do I turn the controller off?",
                   "Hold the Home button for the round menu, point at Controller off and press A. Xbox-style controllers switch off and the PC goes back to desktop mode. Other controllers have their own power button for it, usually held for a few seconds.")
                .Q("How do I change the round Home menu?",
                   "On the Leanback Mode page, under Quick menu, click a spot on the dial and choose what it does (an action, an app to open or keys to press), its icon and its color. Add a spot, move one around or remove it; the menu holds 2 to 8. Pressing Y while the menu is open on the TV brings you straight there. Reset puts back the menu it came with.",
                   "Open Leanback Mode", delegate { go("lean"); })
                .Q("How do I switch windows with the controller?",
                   "Press Select to jump back to the last window, like Alt+Tab. To pick any window, hold LT and tilt the right stick left or right, then let go of LT. Both can be changed on the Leanback Mode page.",
                   "Open Leanback Mode", delegate { go("lean"); }));

            Groups.Add(new HelpGroup("Focus Guard", "focusguard")
                .Q("How do I change which sites get blocked?",
                   "On the Focus Guard page, under Focus modes, pick a mode and tick the block lists it uses. Press Edit on a list to find a site, add one or take one off. Add a path, like reddit.com/r/all, to block just that part of a site. Put back as it came undoes your changes to a ready-made list.",
                   "Open Focus Guard", delegate { go("focus"); })
                .Q("How do I make a mode of my own?",
                   "Under Focus modes, press New mode, give it a name, tick the lists it blocks and add any apps it should keep closed. It joins Work, Study and Deep focus in the banner at the top, and in the menu you get by right-clicking the Focus Guard tile.",
                   "Open Focus Guard", delegate { go("focus"); })
                .Q("Why does my proxy setting change while sites are blocked?",
                   "To block sites in every browser and private window, Focus Guard points Windows' proxy setup script at a small script on this PC. Browsers ask it where each site goes: blocked sites are refused, and everything else goes straight to the internet as usual. When blocking stops, or Focus Guard closes, your proxy settings go back as they were. If you already use a proxy of your own, Focus Guard leaves it alone.")
                .Q("I can't stop a locked session",
                   "That's what the lock is for. A locked session can't be stopped, paused or shortened, nothing can be unblocked, and Focus Guard can't be turned off or removed until it ends, even after a restart. A lock never lasts more than 12 hours, so it ends by itself when the time you picked runs out."));

            Groups.Add(new HelpGroup("Sound Mixer", "soundmixer")
                .Q("How do I give a web app its own slider?",
                   "Chrome, Edge and Brave play every tab through one stream, so Windows gives them one volume. Right-click the browser's row while the web app is playing and choose to give it its own slider. It then opens in a window of its own, with its own sign-in. To split every installed web app at once, turn on Split all installed web apps under Advanced on the Sound Mixer page.",
                   "Open Sound Mixer", delegate { go("sound"); })
                .Q("My microphone keeps going back to the same level",
                   "The padlock at the end of the microphone's slider is on. While it's locked, Sound Mixer glides the level back whenever an app or Windows changes it. Drag the slider yourself and that becomes the level it keeps, or click the padlock to unlock it. The Sound Mixer page shows which app changed it and when.")
                .Q("How do I take a player out of the media cards?",
                   "Right-click its card and choose Remove from lineup. It stays out until it really starts playing again.")
                .Q("How do I hide an app from the mixer?",
                   "Right-click the app and choose Hide from mixer. It keeps playing at the volume it has. To bring it back, right-click any app and choose Show with its name.")
                .Q("How do I hide an output or microphone I never use?",
                   "Right-click it in Sound Mixer's outputs list or microphone list and choose Hide from list. To bring it back, right-click the output's name at the top of Sound Mixer (or the microphone's name), or any device in that list, and choose Show with its name. The output and microphone in use always show.")
                .Q("A link opened in my web app's window and its browser tab closed",
                   "A web app with its own slider (YouTube Music, say) runs in a window of its own. When another app opens a link to it, Sound Mixer opens the link in that window, closes the new browser tab, and closes the web app's older window, so it plays on its own slider. Links you open inside the browser itself are left alone. To keep links in the browser, turn off \"Open links in their web app\" under Advanced on the Sound Mixer page.")
                .Q("What does Reset at the bottom of Sound Mixer do?",
                   "The same as Reset in Windows' own volume mixer: every app goes back to the default output at full volume, and Sound Mixer forgets the volumes it remembered for each app. Your outputs' own volumes stay as they are."));

            Groups.Add(new HelpGroup("Window Tabs", "windowtabs")
                .Q("Windows don't turn into tabs when I drag them",
                   "Hold Shift while you drag a window by its title bar onto another window's title bar, and let go when it lights up. Shift is needed by default, so moving windows around never makes tabs by accident. To group without Shift, turn off Only while holding Shift on the Window Tabs page. Windows that run as administrator, and small dialog boxes, can't be tabs.",
                   "Open Window Tabs", delegate { go("tabs"); })
                .Q("Where are the tabs?",
                   "Compact tabs are on by default, so a group's tabs tuck into a small bar on the window's top edge. Point at the bar and the tabs slide down; move away and they tuck back up. To keep the full row of tabs above each window, turn off Compact tabs on the Window Tabs page.",
                   "Open Window Tabs", delegate { go("tabs"); })
                .Q("Where are my apps' own right-click items when they're grouped?",
                   "Right-click the group's taskbar button. Each app in the group has a section named after it, with what its own taskbar button would show: its tasks (like New window), pinned and recent items, and its own extras (like Teams' status). Ungroup and Save group come last. Windows only shows so many items above the tasks, so with long lists each app keeps its tasks first. Turn this off with Apps' own menu items on the Window Tabs page.",
                   "Open Window Tabs", delegate { go("tabs"); })
                .Q("A window disappeared",
                   "Tabs you aren't looking at are hidden, not closed. Ungroup all brings every hidden window back. You'll also find it on the Window Tabs page and when you right-click the Window Tabs tile. Window Tabs shows every hidden window by itself whenever it stops or updates, too.",
                   "Ungroup all windows", delegate { vm.WinTabs.UngroupAll.Execute(null); }));

            Groups.Add(new HelpGroup("Oyster Toolkit", "oyster")
                .Q("How do I turn everything off quickly?",
                   "Click the tray icon and press Turn off all. Every tool stops, and they stay off after a restart until you press it again. Pause 1 hour stops them for an hour and then turns them back on by itself. Sound Mixer keeps running either way, so your microphone switch always works. If the tray icon is gone, open Oyster Toolkit from the Start menu.")
                .Q("Where are my settings and logs?",
                   "Each tool keeps its settings and a small log.txt in its own folder in %LOCALAPPDATA% (paste that into File Explorer's address bar): LeanbackMode, FocusGuard, SoundMixer, WindowTabs, AutoZoom and so on. The toolkit's own settings, profiles, log and update log are in the OysterToolkit folder, which the button opens.",
                   "Open logs folder", delegate { Directory.CreateDirectory(P.Data); Procs.Open(P.Data); })
                .Q("What are profiles?",
                   "A profile remembers which tools are on and how Leanback Mode, AutoZoom, Focus Guard, Sound Mixer and Window Tabs are set up, so you can switch between, say, Desk, Couch and Work in one click. Save one on the Profiles page, then pick it from the tray panel. Undo on the Profiles page puts back what you had just before.",
                   "Open Profiles", delegate { go("profiles"); })
                .Q("How do updates work? Can I go back to an older version?",
                   "Updates install themselves while you're away from the PC and keep your settings. Turn off Update automatically under Updates and about to only update when you choose. To go back to an older version, turn automatic updates off first, then download the setup app from an older release on GitHub and install the tools again. Your settings stay.",
                   "See older versions", delegate { Procs.Open(Program.Repo + "/releases"); })
                .Q("How do I uninstall the toolkit?",
                   "Open Settings > Apps > Installed apps, find Oyster Toolkit and choose Uninstall. You can pick which tools to remove, and anything a tool changed, like display scaling, is put back. If Oyster Toolkit isn't listed there, download the setup app from the website and choose Remove tools.",
                   "Open Installed apps", delegate { Procs.Open("ms-settings:appsfeatures"); })
                .Q("Windows Defender says the toolkit is a threat",
                   "The toolkit isn't code-signed yet, so Defender or SmartScreen sometimes mistakes one of its apps for something else. It's a false positive: all of its code is public on GitHub. To get it back, open Windows Security > Virus & threat protection > Protection history, pick the Oyster Toolkit item and choose Restore, then open Oyster Toolkit from the Start menu. Reporting it to Microsoft as a false positive helps everyone.",
                   "Open Windows Security", delegate { Procs.Open("windowsdefender://threat"); })
                .Q("How do I report a bug?",
                   "Open an issue on GitHub. Say what you did, what you expected and what happened instead, and paste the last few lines of the tool's log.txt. Your version number is at the top of Updates and about.",
                   "Report a problem", delegate { Procs.Open(Program.Repo + "/issues"); }));
        }

        // Every icon follows the light or dark theme.
        public void Refresh() { foreach (var g in Groups) g.RaiseAll(); }
    }

    // ------------------------------------------------------------------ Updates and about page

    class AboutVm : Obs
    {
        const string RunName = "OysterToolkit";
        public AboutVm()
        {
            Updater.Changed += delegate { RaiseAll(); };
        }

        public string VersionTitle { get { return "Oyster Toolkit " + Program.Version; } }
        public string VersionHint
        {
            get
            {
                if (Shell.Demo) return "You\u2019re up to date. Checked today at 9:41 AM.";
                string last = Updater.LastResult;
                string tail = last.Length > 0 ? " " + last : "";
                switch (Updater.State)
                {
                    case "checking": return "Checking for updates\u2026";
                    case "updating": return "Installing " + Updater.PendingText + " in the background. Your settings are kept.";
                    case "ready":
                        return "Update ready: " + Updater.PendingText + "." +
                               (Updater.Auto ? " It installs by itself the next time you step away from your PC." : " Automatic updates are off, so it waits for you.");
                    case "current": return "You\u2019re up to date. Checked " + Updater.Friendly(Updater.LastCheck) + "." + NewTail + tail;
                    case "error": return "Couldn\u2019t check for updates (" + Updater.Error + "). It tries again later." + tail;
                }
                return (Updater.Auto ? "Checks for updates a couple of minutes after it starts, then every few hours." : "Automatic updates are off.") + tail;
            }
        }
        // Tools on the website that this PC doesn't have yet. Updates only update what you have, so point at Install.
        static string NewTail
        {
            get { return Updater.NewText.Length > 0 ? " New in the toolkit: " + Updater.NewText + ". Install them from All tools." : ""; }
        }
        public string UpdateButtonText { get { return Updater.State == "ready" ? "Update now" : Updater.State == "checking" ? "Checking\u2026" : Updater.State == "updating" ? "Updating\u2026" : "Check for updates"; } }
        public bool UpdateButtonEnabled { get { return Updater.State != "checking" && Updater.State != "updating"; } }
        public ICommand UpdateCommand { get { return new Cmd(delegate { if (Updater.State == "ready") Updater.UpdateNow(); else Updater.CheckNow(); }); } }
        public bool AutoUpdate { get { return Shell.Demo || Updater.Auto; } set { if (!Shell.Demo) Updater.Auto = value; RaiseAll(); } }
        public ICommand OpenWebsite { get { return new Cmd(delegate { Procs.Open(Program.Site); }); } }
        public ICommand OpenGitHub { get { return new Cmd(delegate { Procs.Open(Program.Repo); }); } }
        public ICommand OpenIssues { get { return new Cmd(delegate { Procs.Open(Program.Repo + "/issues"); }); } }
        public ICommand OpenLogs { get { return new Cmd(delegate { Directory.CreateDirectory(P.Data); Procs.Open(P.Data); }); } }

        public static bool KeepInView { get { return Ini.Bool(Ini.Read(P.Settings), "KeepIconInView", true); } }
        public bool KeepIconInView
        {
            get { return KeepInView; }
            set
            {
                Ini.Update(P.Settings, Ini.Pairs("KeepIconInView", value ? "true" : "false"));
                if (value) TrayPin.Soon();
                Raise();
            }
        }
        public bool CanPinIcon { get { return TrayPin.Supported; } }

        public bool StartWithWindows
        {
            get { return Shell.Demo || Startup.GetRunValue(RunName) != null; }
            set
            {
                Startup.SetRunValue(RunName, value ? "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"" : null);
                Raise();
            }
        }
    }

    // ------------------------------------------------------------------ settings window

    // ------------------------------------------------------------------ privacy switches and Microsoft Defender

    // One of Windows' "Let apps access your ..." switches (Settings > Privacy & security), on the Privacy and security page.
    class PermRow : Obs
    {
        public string Key, NameText, HintText, Uri;
        public bool Allowed = true, DeviceOff;
        public string Name { get { return NameText; } }
        public string Hint { get { return DeviceOff ? "Off for everyone on this PC. Turn it on here and Windows asks for administrator permission." : HintText; } }
        public bool CanChange { get { return true; } }
        public bool IsOn
        {
            get { return Allowed && !DeviceOff; }
            set { Privacy.Switch(Key, value); RaiseAll(); }
        }
        public ICommand Open { get { var u = Uri; return new Cmd(delegate { Procs.Open("ms-settings:" + u); }); } }
    }

    // Windows keeps these switches for each user in HKCU\...\CapabilityAccessManager\ConsentStore\<capability>
    // (Value = Allow or Deny), the same place Windows Settings reads and writes, so the two always agree and no
    // administrator rights are needed. An administrator can turn one off for the whole PC (the same key under HKLM);
    // then the user's switch has no effect, and the page says so instead of pretending.
    static class Privacy
    {
        const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
        const string Ads = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";
        public static readonly List<PermRow> Rows = new List<PermRow>();
        public static event Action Changed;

        static Privacy()
        {
            Add("location", "Location", "Maps, weather and other apps can find where this PC is.", "privacy-location");
            Add("webcam", "Camera", "Apps can use your camera.", "privacy-webcam");
            Add("microphone", "Microphone access", "Apps can use your microphone at all. To mute it for a moment, use the Microphone tile instead.", "privacy-microphone");
            Add("userNotificationListener", "Notifications", "Apps can read the notifications you get.", "privacy-notifications");
            Add("contacts", "Contacts", "Apps can read your contacts.", "privacy-contacts");
            Add("appointments", "Calendar", "Apps can read your calendar.", "privacy-calendar");
            Add("radios", "Radios", "Apps can turn Bluetooth and Wi-Fi on and off.", "privacy-radios");
            Add("graphicsCaptureProgrammatic", "Screenshots", "Apps can take pictures of your screen.", "privacy-graphicscaptureprogrammatic");
            Add("broadFileSystemAccess", "All your files", "Apps that ask can open any file you can.", "privacy-broadfilesystemaccess");
            Add("documentsLibrary", "Documents", "Apps can open your Documents folder.", "privacy-documents");
            Add("picturesLibrary", "Pictures", "Apps can open your Pictures folder.", "privacy-pictures");
            Add("advertising", "Personalized ads", "Apps can use your advertising ID to show ads based on what you do.", "privacy-general");
        }

        static void Add(string key, string name, string hint, string uri)
        {
            Rows.Add(new PermRow { Key = key, NameText = name, HintText = hint, Uri = uri });
        }

        public static PermRow Find(string key)
        {
            foreach (var r in Rows) if (r.Key == key) return r;
            return null;
        }

        static string Str(RegistryKey root, string path, string name)
        {
            try { using (var k = root.OpenSubKey(path)) return k == null ? null : k.GetValue(name) as string; }
            catch { return null; }
        }

        static int Dword(RegistryKey root, string path, string name, int fallback)
        {
            try
            {
                using (var k = root.OpenSubKey(path))
                {
                    object v = k == null ? null : k.GetValue(name);
                    return v is int ? (int)v : fallback;
                }
            }
            catch { return fallback; }
        }

        // Reads every switch (a dozen small registry reads, once a second with the rest of the status). True when one changed.
        public static bool Poll()
        {
            if (Shell.Demo) return false;
            bool changed = false;
            foreach (var r in Rows)
            {
                bool allowed, deviceOff = false;
                if (r.Key == "advertising") allowed = Dword(Registry.CurrentUser, Ads, "Enabled", 1) != 0;
                else
                {
                    allowed = !"Deny".Equals(Str(Registry.CurrentUser, Store + r.Key, "Value"), StringComparison.OrdinalIgnoreCase);
                    deviceOff = "Deny".Equals(Str(Registry.LocalMachine, Store + r.Key, "Value"), StringComparison.OrdinalIgnoreCase);
                }
                if (allowed == r.Allowed && deviceOff == r.DeviceOff) continue;
                r.Allowed = allowed;
                r.DeviceOff = deviceOff;
                r.RaiseAll();
                changed = true;
            }
            return changed;
        }

        // Flipping it is one registry write that lands at once, so quick off-on-off can't leave it half done.
        public static void Set(string key, bool allow)
        {
            var r = Find(key);
            if (r == null || r.DeviceOff) return;
            r.Allowed = allow;
            Log.Write("privacy: " + key + (allow ? " allowed" : " turned off"));
            if (!Shell.Demo)
            {
                try
                {
                    if (key == "advertising")
                        using (var k = Registry.CurrentUser.CreateSubKey(Ads)) k.SetValue("Enabled", allow ? 1 : 0, RegistryValueKind.DWord);
                    else
                        using (var k = Registry.CurrentUser.CreateSubKey(Store + key)) k.SetValue("Value", allow ? "Allow" : "Deny", RegistryValueKind.String);
                }
                catch (Exception ex) { Log.Write("privacy: couldn't change " + key + ": " + ex.Message); }
            }
            r.RaiseAll();
            var h = Changed;
            if (h != null) h();
        }

        // A switch or circle flipped: on turns it on for this PC too when an administrator had turned it off for
        // everyone (Windows asks for permission first), and for you; off turns it off for you, as Windows Settings does.
        public static void Switch(string key, bool on)
        {
            var r = Find(key);
            if (r == null) return;
            if (on && r.DeviceOff) SetDevice(key, true);
            else Set(key, on);
        }

        static bool settingDevice;

        // The whole-PC switch lives under HKLM, so it takes administrator rights: one small reg.exe run, elevated,
        // and Windows shows its usual permission prompt. Saying no there leaves it as it was.
        public static void SetDevice(string key, bool allow)
        {
            var r = Find(key);
            if (r == null || key == "advertising" || settingDevice) return;
            Log.Write("privacy: turning " + key + (allow ? " on" : " off") + " for this PC");
            if (Shell.Demo) { r.DeviceOff = !allow; r.Allowed = allow; r.RaiseAll(); return; }
            settingDevice = true;
            bool ok = false;
            Procs.Background(delegate
            {
                try
                {
                    var psi = new ProcessStartInfo("reg.exe", "add \"HKLM\\" + Store + key + "\" /v Value /t REG_SZ /d " + (allow ? "Allow" : "Deny") + " /f");
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    using (var p = Process.Start(psi)) ok = p.WaitForExit(20000) && p.ExitCode == 0;
                }
                catch (Exception ex) { Log.Write("privacy: couldn't change " + key + " for this PC: " + ex.Message); }
            }, delegate
            {
                settingDevice = false;
                if (ok && allow && !r.Allowed) Set(key, true);
                Poll();
                r.RaiseAll();
                var h = Changed;
                if (h != null) h();
            });
        }

        public static string Key()
        {
            var sb = new StringBuilder();
            foreach (var r in Rows) sb.Append(r.Allowed ? '1' : '0').Append(r.DeviceOff ? 'x' : '.');
            return sb.ToString();
        }
    }

    // Microsoft Defender Antivirus: shows what Windows Security shows (through WMI, which needs no administrator
    // rights). The toolkit only reads it: every change goes through Windows Security. (Up to tray 1.96 the toolkit
    // could switch real-time protection off with Defender's own PowerShell commands; Defender itself treats an app that
    // does that as a threat, so that's gone.)
    static class Defender
    {
        public static bool Known, Present, Primary, RealTime, Tamper;
        public static event Action Changed;
        static DateTime lastRead = DateTime.MinValue;
        static bool reading, again;
        static int readId;

        // Windows' status report (MSFT_MpComputerStatus, what Get-MpComputerStatus shows) can say real-time protection
        // is still off for a while after it's back on, while the setting itself (MSFT_MpPreference) changes at once.
        // So when the setting flips (you switched it in Windows Security), the circle shows the new setting with
        // "Turning on" / "Turning off" and reads every 1.5 seconds until the status report agrees (at most 2 minutes;
        // after that the status report wins). Expect: 0 nothing pending, 1 on, -1 off.
        public static int Expect;
        static DateTime expectUntil = DateTime.MinValue;
        static int lastPrefOff = -1; // DisableRealtimeMonitoring at the last reading: 1 yes, 0 no, -1 not read yet
        public const double SettleSeconds = 120;
        public static bool Settling { get { return Expect != 0; } }
        public static string SettleText { get { return Expect > 0 ? "Turning on" : Expect < 0 ? "Turning off" : ""; } }

        public const string SecurityPage = "windowsdefender://threatsettings";
        public static bool Off { get { return Known && Present && Primary && !RealTime; } }

        public static string Key()
        {
            return "" + Known + Present + Primary + RealTime + Tamper + Expect;
        }

        // Every 20 seconds (every 1.5 while a change settles), and straight away when asked (the panel or page opening).
        // A read asked for while one is already running runs again right after it, so the circle never stays on an old reading.
        public static void Poll(bool now)
        {
            if (Shell.Demo) return;
            // A read that hangs (WMI can, rarely) is given up after 30 s so the circle never freezes on an old reading.
            if (reading && (DateTime.Now - lastRead).TotalSeconds > 30) { Log.Write("defender: a status read hung, starting another"); reading = false; readId++; }
            if (reading) { if (now) again = true; return; }
            if (!now && (DateTime.Now - lastRead).TotalSeconds < (Settling ? 1.5 : 20)) return;
            reading = true;
            again = false;
            lastRead = DateTime.Now;
            int id = ++readId;
            Reading r = null;
            Procs.Background(delegate { r = ReadNow(); }, delegate
            {
                if (id != readId) return; // given up as hung; a newer read is on its way
                reading = false;
                if (r != null) Take(r, DateTime.Now);
                if (again) { again = false; Poll(true); }
            });
        }

        // What a reading means for the circle (the self-test plays readings through it).
        static void Take(Reading r, DateTime now)
        {
            Known = true;
            Present = r.Present; Primary = r.Primary; Tamper = r.Tamper;
            // The setting changed since the last reading while the status report still says the old state: show where
            // it's going while the report catches up. Not when Tamper Protection would undo a switch-off, and not on
            // the first reading.
            int prefOff = r.PrefKnown ? (r.PrefOff ? 1 : 0) : -1;
            if (prefOff >= 0 && lastPrefOff >= 0 && prefOff != lastPrefOff && r.RealTime == (prefOff == 1) && !(prefOff == 1 && r.Tamper))
            {
                Expect = prefOff == 1 ? -1 : 1;
                expectUntil = now.AddSeconds(SettleSeconds);
            }
            if (prefOff >= 0) lastPrefOff = prefOff;
            if (Expect != 0 && (r.RealTime == (Expect > 0) || now >= expectUntil || !r.Present))
            {
                if (r.RealTime != (Expect > 0)) Log.Write("defender: status still says real-time protection is " + (r.RealTime ? "on" : "off") + " after " + SettleSeconds + " s, going by that");
                Expect = 0;
            }
            RealTime = Expect != 0 ? Expect > 0 : r.RealTime;
            Raise();
        }

        static void Raise() { var h = Changed; if (h != null) h(); }

        class Reading { public bool Present, Primary, RealTime, Tamper, PrefKnown, PrefOff; }

        // WMI through Windows' scripting objects (late-bound, so the app needs no extra references).
        static Reading ReadNow()
        {
            var r = new Reading();
            object loc = null, svc = null;
            try
            {
                var type = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
                if (type == null) return r;
                loc = Activator.CreateInstance(type);
                svc = Call(loc, "ConnectServer", ".", @"root\Microsoft\Windows\Defender");
                var st = First(svc, "MSFT_MpComputerStatus");
                if (st == null) return r;
                r.Present = true;
                string mode = Convert.ToString(Prop(st, "AMRunningMode") ?? "", CultureInfo.InvariantCulture);
                r.Primary = Flag(Prop(st, "AntivirusEnabled"), true) && (mode.Length == 0 || mode.Equals("Normal", StringComparison.OrdinalIgnoreCase));
                r.RealTime = Flag(Prop(st, "RealTimeProtectionEnabled"), false);
                r.Tamper = Flag(Prop(st, "IsTamperProtected"), false);
                var pref = First(svc, "MSFT_MpPreference");
                if (pref != null)
                {
                    object off = Prop(pref, "DisableRealtimeMonitoring");
                    if (off is bool) { r.PrefKnown = true; r.PrefOff = (bool)off; }
                }
            }
            catch (Exception ex) { Log.Write("defender: couldn't read its status: " + ex.Message); }
            finally
            {
                try { if (svc != null) Marshal.ReleaseComObject(svc); } catch { }
                try { if (loc != null) Marshal.ReleaseComObject(loc); } catch { }
            }
            return r;
        }

        static object Call(object o, string name, params object[] args) { return o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, args); }
        static object GetProp(object o, string name) { return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null); }

        static object First(object svc, string cls)
        {
            var set = Call(svc, "ExecQuery", "SELECT * FROM " + cls);
            if (Convert.ToInt32(GetProp(set, "Count"), CultureInfo.InvariantCulture) == 0) return null;
            return Call(set, "ItemIndex", 0);
        }

        static object Prop(object o, string name)
        {
            try { return GetProp(Call(GetProp(o, "Properties_"), "Item", name), "Value"); }
            catch { return null; }
        }

        static bool Flag(object v, bool fallback) { return v is bool ? (bool)v : fallback; }

        // Self-test: plays readings through Take the way Windows reports them, with the status report lagging the
        // setting by about a minute, and checks the circle follows the setting at once and never flips back.
        public static int CheckSettling(StringBuilder report)
        {
            int rc = 0;
            Action<bool, string> check = delegate(bool ok, string what) { report.AppendLine((ok ? "ok: " : "FAILED: ") + what); if (!ok) rc |= 1; };
            Func<bool, bool, Reading> rd = delegate(bool status, bool prefOff)
            {
                var x = new Reading(); x.Present = x.Primary = true; x.RealTime = status; x.PrefKnown = true; x.PrefOff = prefOff; return x;
            };
            DateTime t0 = DateTime.Now;
            Expect = 0; lastPrefOff = -1;
            Take(rd(false, true), t0);
            check(Known && !RealTime && !Settling && Off, "Defender: an off reading shows off");

            // Switched back on in Windows Security: the setting flips at once, the status report says off for 70 s more.
            for (int i = 1; i <= 47; i++) Take(rd(false, false), t0.AddSeconds(i * 1.5));
            check(RealTime && Settling && SettleText == "Turning on", "Defender: a lagging status report for 70 s shows on with Turning on, not off");
            Take(rd(true, false), t0.AddSeconds(72));
            check(RealTime && !Settling, "Defender: once the status report agrees, Turning on goes away");

            // Switched off in Windows Security.
            Take(rd(true, true), t0.AddSeconds(80));
            check(!RealTime && Settling && SettleText == "Turning off", "Defender: switched off in Windows Security shows off at once");
            Take(rd(false, true), t0.AddSeconds(90));
            check(!RealTime && !Settling, "Defender: off confirmed");

            // Fast toggling: off and straight back on before Windows confirms either.
            Take(rd(false, false), t0.AddSeconds(100));
            Take(rd(false, true), t0.AddSeconds(101));
            Take(rd(false, false), t0.AddSeconds(102));
            check(RealTime && Settling, "Defender: quick on, off, on ends on");
            Take(rd(true, false), t0.AddSeconds(104));
            check(RealTime && !Settling, "Defender: and settles on");

            // The status report never agrees: after the limit it wins, so the circle can't show a state that isn't true.
            Take(rd(true, true), t0.AddSeconds(110));
            Take(rd(true, true), t0.AddSeconds(110 + SettleSeconds + 1));
            check(RealTime && !Settling, "Defender: if Windows never confirms, the tile shows what Windows reports");

            // Tamper Protection on: a setting that says off (Windows undoes it) doesn't show as off.
            Take(rd(true, false), t0.AddSeconds(300));
            var tr = rd(true, true); tr.Tamper = true;
            Take(tr, t0.AddSeconds(301));
            check(RealTime && !Settling, "Defender: with Tamper Protection on, a switched-off setting that Windows ignores still shows on");
            Expect = 0; lastPrefOff = -1;
            return rc;
        }

        // Sample data for the self-test: real-time protection off.
        public static void Sample()
        {
            Known = Present = Primary = true;
            RealTime = false; Tamper = false; Expect = 0;
            Raise();
        }
    }

    // The Privacy and security page.
    class PrivacyVm : Obs
    {
        readonly Shell shell;
        public List<PermRow> Perms { get { return Privacy.Rows; } }
        public ICommand OpenSecurity { get; private set; }

        public PrivacyVm(Shell shell)
        {
            this.shell = shell;
            OpenSecurity = new Cmd(delegate { Procs.Open(Defender.SecurityPage); });
        }

        public string DefTitle
        {
            get
            {
                if (!Defender.Known) return "Checking Microsoft Defender";
                if (!Defender.Present) return "Microsoft Defender isn't on this PC";
                if (!Defender.Primary) return "Another antivirus is protecting this PC";
                return Defender.RealTime ? "Real-time protection is on" : "Real-time protection is off";
            }
        }
        public string DefSub
        {
            get
            {
                if (!Defender.Known) return "Reading what Windows Security shows.";
                if (!Defender.Present || !Defender.Primary) return "Microsoft Defender is standing by.";
                if (Defender.Settling) return Defender.SettleText + ". Windows takes a moment to confirm it.";
                if (!Defender.RealTime) return "Your PC isn't being scanned as files open. Turn it back on in Windows Security.";
                return Defender.Tamper ? "Tamper Protection is on too." : "Tamper Protection is off. You can turn it on in Windows Security.";
            }
        }

        // The circles in the tray panel.
        public bool PanelLocation { get { return shell.Fvm.InPanel("location"); } set { shell.Fvm.SetInPanel("location", value); RaiseAll(); } }
        public bool PanelCamera { get { return shell.Fvm.InPanel("camera"); } set { shell.Fvm.SetInPanel("camera", value); RaiseAll(); } }
        public bool PanelDefender { get { return shell.Fvm.InPanel("defender"); } set { shell.Fvm.SetInPanel("defender", value); RaiseAll(); } }

        public void Refresh()
        {
            foreach (var r in Privacy.Rows) r.RaiseAll();
            RaiseAll();
        }
    }

    class MainVm : Obs
    {
        string page = "home";
        public LeanVm Lean { get; private set; }
        public MtjVm Mtj { get; private set; }
        public AzVm Az { get; private set; }
        public SmVm Sm { get; private set; }
        public FocusVm Focus { get; private set; }
        public SoundVm Sound { get; private set; }
        public TabsVm WinTabs { get; private set; }
        public GameVm Game { get; private set; }
        public LookVm Look { get; private set; }
        public AboutVm About { get; private set; }
        public HelpVm Help { get; private set; }
        public ProfilesVm Profiles { get; private set; }
        public PrivacyVm PrivacyPage { get; private set; }
        public ObservableCollection<ToolCard> Tools { get; private set; }

        readonly Shell shell;

        public MainVm(Shell shell)
        {
            this.shell = shell;
            PauseCommand = new Cmd(delegate { if (Shell.Paused) shell.Resume(); else shell.PauseAll(); });
            AllOffCommand = new Cmd(shell.ToggleAllOff);
            Updater.Changed += delegate { if (Tools != null) foreach (var t in Tools) t.RaiseAll(); RaiseAll(); };
            Profiles = new ProfilesVm(shell);
            Lean = new LeanVm(shell);
            Mtj = new MtjVm(shell);
            Az = new AzVm(shell);
            Sm = new SmVm(shell);
            Focus = new FocusVm(shell);
            Sound = new SoundVm(shell);
            Sound.Mtj = Mtj;
            WinTabs = new TabsVm(shell);
            Game = new GameVm(shell);
            Look = new LookVm(shell);
            About = new AboutVm();
            Help = new HelpVm(this);
            PrivacyPage = new PrivacyVm(shell);
            Tools = new ObservableCollection<ToolCard>();

            var lean = new ToolCard();
            lean.Id = "leanback"; lean.NameText = "Leanback Mode"; lean.MonoText = "L";
            lean.TileBrush = Theme.Tool("ToolBlue"); lean.GlyphData = Glyphs.Lean;
            lean.BlurbText = "Turn on a controller and your PC gets big and couch-friendly. Turn it off and everything goes back.";
            lean.GetInstalled = delegate { return shell.State.LeanInstalled; };
            lean.GetOn = delegate { return shell.State.LeanEnabled; };
            lean.GetRunning = delegate { return shell.State.LeanRunning; };
            lean.SetOn = shell.SetLeanback;
            lean.Open = new Cmd(delegate { Page = "lean"; });
            Lean.Card = lean;
            Tools.Add(lean);

            var mtj = new ToolCard();
            mtj.Id = "mediatabjump"; mtj.NameText = "Media Tab Jump"; mtj.MonoText = "M";
            mtj.TileBrush = Theme.Tool("ToolCoral"); mtj.GlyphData = Glyphs.Mtj;
            mtj.BlurbText = "Media keys go to what\u2019s playing, and playback pauses when headphones disconnect.";
            mtj.GetInstalled = delegate { return shell.State.MtjInstalled; };
            mtj.GetOn = delegate { return shell.State.MtjEnabled; };
            mtj.GetRunning = delegate { return shell.State.MtjRunning; };
            mtj.SetOn = shell.SetMtj;
            mtj.Open = new Cmd(delegate { Page = "mtj"; });
            mtj.GetFolded = delegate { return shell.State.SmxInstalled && shell.State.MtjInstalled; };
            Mtj.Card = mtj;
            Tools.Add(mtj);

            var az = new ToolCard();
            az.Id = "autozoom"; az.NameText = "AutoZoom"; az.MonoText = "Z";
            az.TileBrush = Theme.Tool("ToolAmber"); az.GlyphData = Glyphs.Az;
            az.BlurbText = "Pick how big each app is when its window is maximized, and when it isn\u2019t.";
            az.GetInstalled = delegate { return shell.State.AzInstalled; };
            az.GetOn = delegate { return shell.State.AzEnabled; };
            az.GetRunning = delegate { return shell.State.AzRunning; };
            az.SetOn = shell.SetAz;
            az.Open = new Cmd(delegate { Page = "az"; });
            Az.Card = az;
            Tools.Add(az);

            var sm = new ToolCard();
            sm.Id = "startupminimizer"; sm.NameText = "Startup Minimizer"; sm.MonoText = "S";
            sm.TileBrush = Theme.Tool("ToolGreen"); sm.GlyphData = Glyphs.Sm;
            sm.BlurbText = "Sign in to a calm desktop: chosen apps open minimized, or a minute later.";
            sm.GetInstalled = delegate { return shell.State.SmInstalled; };
            sm.GetOn = delegate { return shell.State.SmEnabled; };
            sm.GetRunning = delegate { return true; }; // it only runs for a few minutes after sign-in
            sm.SetOn = shell.SetSm;
            sm.Open = new Cmd(delegate { Page = "sm"; });
            Sm.Card = sm;
            Tools.Add(sm);

            var fg = new ToolCard();
            fg.Id = "focusguard"; fg.NameText = "Focus Guard"; fg.MonoText = "F";
            fg.TileBrush = Theme.Tool("ToolCyan"); fg.GlyphData = Glyphs.Focus;
            fg.BlurbText = "Block distracting sites and apps with focus modes and ready-made lists, and run a Pomodoro timer.";
            fg.GetInstalled = delegate { return shell.State.FgInstalled; };
            fg.GetOn = delegate { return shell.State.FgEnabled; };
            fg.GetRunning = delegate { return shell.State.FgRunning; };
            fg.SetOn = shell.SetFocusGuard;
            fg.Open = new Cmd(delegate { Page = "focus"; });
            Focus.Card = fg;
            Tools.Add(fg);

            var smx = new ToolCard();
            smx.Id = "soundmixer"; smx.NameText = "Sound Mixer"; smx.MonoText = "V";
            smx.TileBrush = Theme.Tool("ToolTeal"); smx.GlyphData = Glyphs.Sound;
            smx.BlurbText = "A volume for every app in the tray, and any app on any speakers or headphones.";
            smx.GetInstalled = delegate { return shell.State.SmxInstalled; };
            smx.GetOn = delegate { return true; };
            smx.GetRunning = delegate { return shell.State.SmxRunning; };
            smx.AlwaysOn = true; // no switch: the toolkit keeps it running (the microphone tile and media card need it)
            smx.Open = new Cmd(delegate { Page = "sound"; });
            Sound.Card = smx;
            Tools.Add(smx);
            var wt = new ToolCard();
            wt.Id = "windowtabs"; wt.NameText = "Window Tabs"; wt.MonoText = "T";
            wt.TileBrush = Theme.Tool("ToolIndigo"); wt.GlyphData = Glyphs.Tabs;
            wt.BlurbText = "Drag one window onto another to make browser-style tabs.";
            wt.GetInstalled = delegate { return shell.State.WtInstalled; };
            wt.GetOn = delegate { return shell.State.WtEnabled; };
            wt.GetRunning = delegate { return shell.State.WtRunning; };
            wt.SetOn = shell.SetWindowTabs;
            wt.Open = new Cmd(delegate { Page = "tabs"; });
            WinTabs.Card = wt;
            Tools.Add(wt);

            var gm = new ToolCard();
            gm.Id = "gamemode"; gm.NameText = "Game Mode"; gm.MonoText = "G";
            gm.TileBrush = Theme.Tool("ToolLime"); gm.GlyphData = Glyphs.Game;
            gm.BlurbText = "Pause or slow down the apps you pick with one press, then put them back exactly as they were.";
            gm.GetInstalled = delegate { return shell.State.GmInstalled; };
            gm.GetOn = delegate { return shell.State.GmEnabled; };
            gm.GetRunning = delegate { return shell.State.GmRunning; };
            gm.SetOn = shell.SetGameMode;
            gm.Open = new Cmd(delegate { Page = "game"; });
            Game.Card = gm;
            Tools.Add(gm);
            // Every list of tools follows one order (ToolOrder).
            var sorted = ToolOrder.Sort(Tools, delegate(ToolCard c) { return c.Id; });
            Tools.Clear();
            foreach (var c in sorted) Tools.Add(c);
        }

        public string Page
        {
            get { return page; }
            set { page = value == "mtj" && ShowSoundForMtj ? "sound" : value; if (page == "privacy" && !Shell.Demo) { Privacy.Poll(); Defender.Poll(true); } RaiseAll(); }
        }

        // With both installed, Media Tab Jump's settings sit on Sound Mixer's page and its own page leaves the list.
        // Its page stays when Sound Mixer isn't installed, or to install Media Tab Jump.
        bool ShowSoundForMtj { get { return shell.State != null && shell.State.SmxInstalled && shell.State.MtjInstalled; } }
        public bool ShowMtjNav { get { return !ShowSoundForMtj; } }

        // The tool whose page is open (null on All tools, Profiles, Appearance and Updates), for the Install banner.
        public ToolCard PageCard
        {
            get
            {
                string id = null;
                switch (page)
                {
                    case "lean": id = "leanback"; break;
                    case "mtj": id = "mediatabjump"; break;
                    case "az": id = "autozoom"; break;
                    case "sm": id = "startupminimizer"; break;
                    case "focus": id = "focusguard"; break;
                    case "sound": id = "soundmixer"; break;
                    case "tabs": id = "windowtabs"; break;
                    case "game": id = "gamemode"; break;
                }
                if (id == null || Tools == null) return null;
                foreach (var t in Tools) if (t.Id == id) return t;
                return null;
            }
        }
        public bool ShowInstallBanner { get { var c = PageCard; return c != null && c.NotInstalled; } }

        public bool IsHome { get { return page == "home"; } set { if (value) Page = "home"; } }
        public bool IsLean { get { return page == "lean"; } set { if (value) Page = "lean"; } }
        public bool IsMtj { get { return page == "mtj"; } set { if (value) Page = "mtj"; } }
        public bool IsAz { get { return page == "az"; } set { if (value) Page = "az"; } }
        public bool IsSm { get { return page == "sm"; } set { if (value) Page = "sm"; } }
        public bool IsFocus { get { return page == "focus"; } set { if (value) Page = "focus"; } }
        public bool IsSound { get { return page == "sound"; } set { if (value) Page = "sound"; } }
        public bool IsWinTabs { get { return page == "tabs"; } set { if (value) Page = "tabs"; } }
        public bool IsGame { get { return page == "game"; } set { if (value) Page = "game"; } }
        public bool IsPrivacy { get { return page == "privacy"; } set { if (value) Page = "privacy"; } }
        public bool IsProfiles { get { return page == "profiles"; } set { if (value) Page = "profiles"; } }
        public bool IsLook { get { return page == "look"; } set { if (value) Page = "look"; } }
        public bool IsAbout { get { return page == "about"; } set { if (value) Page = "about"; } }
        public bool IsHelp { get { return page == "help"; } set { if (value) Page = "help"; } }
        public string VersionText { get { return "Version " + Program.Version; } }
        // ---- the banner at the top of All tools

        public ICommand PauseCommand { get; private set; }
        public ICommand AllOffCommand { get; private set; }
        public bool AllOff { get { return shell.IsAllOff; } }
        public string AllOffText { get { return shell.IsAllOff ? "Turn everything back on" : "Turn off all tools"; } }
        public string PauseText { get { return Shell.Paused ? "Resume" : "Pause for an hour"; } }

        public string Greeting
        {
            get
            {
                if (Welcome.Active && !Shell.Paused && !AnyOn()) return "Welcome";
                int h = DateTime.Now.Hour;
                return h < 5 ? "Good evening" : h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening";
            }
        }

        public string HeroLine
        {
            get
            {
                if (Shell.Paused) return "Everything is paused until " + Shell.PausedUntil.ToString("t", CultureInfo.CurrentCulture) + ".";
                int installed = 0, on = 0;
                foreach (var t in Tools) { if (!t.Installed || t.Folded || t.AlwaysOn) continue; installed++; if (t.GetOn()) on++; }
                if (installed == 0) return "No tools installed yet. Pick one below to get started.";
                if (on == 0 && Welcome.Active) return "Your tools are installed and switched off, so nothing runs until you say so. Turn on the ones you want below.";
                if (on == 0) return shell.IsAllOff ? "Every tool is off, and stays off after a restart, until you turn them back on." : "Every tool is off right now.";
                string n = on == installed ? (on == 1 ? "Your tool is" : "All " + on + " tools are") : on + " of " + installed + " tools are";
                return n + " on.";
            }
        }

        bool AnyOn()
        {
            foreach (var t in Tools) if (t.Installed && !t.AlwaysOn && t.GetOn()) return true;
            return false;
        }

        public string HeroProfile
        {
            get
            {
                var a = Profiles.ActiveName;
                return string.IsNullOrEmpty(a) ? "" : "Profile: " + a;
            }
        }
        public bool HasHeroProfile { get { return HeroProfile.Length > 0; } }

        public string FooterText { get { return Shell.Paused ? "Paused until " + Shell.PausedUntil.ToString("t", CultureInfo.CurrentCulture) : ""; } }

        // Saves edits still waiting on a short delay (sliders), so a profile sees them.
        public void FlushAll()
        {
            Lean.Flush(); Mtj.Flush(); Az.Flush(); Sm.Flush(); Focus.Flush(); Sound.Flush(); WinTabs.Flush(); Game.Flush();
        }

        public void Refresh()
        {
            foreach (var t in Tools) t.RaiseAll();
            Lean.StatusChanged();
            Mtj.RaiseAll();
            Az.RaiseAll();
            Sm.RaiseAll();
            Focus.RaiseAll();
            Sound.StatusChanged();
            Sound.MtjChanged();
            Game.StatusChanged();
            PrivacyPage.Refresh();
            Help.Refresh();
            RaiseAll();
        }
    }

    // ------------------------------------------------------------------ tray menu

    // One round toggle in the tray panel, or the "N more" circle at the end of them.
    // The order tools appear in everywhere: the panel's circles, All tools, the sidebar and the More list (Max, 2026-12-12).
    // The microphone circle sits beside Sound Mixer, which runs it; Media Tab Jump is part of Sound Mixer; the privacy
    // circles come after the tools.
    static class ToolOrder
    {
        public static readonly string[] Ids =
        {
            "soundmixer", "mic", "mediatabjump", "windowtabs", "focusguard", "leanback", "gamemode", "autozoom", "startupminimizer",
            "location", "camera", "defender"
        };

        // The tray panel's tiles have their own order (Max, 2026-12-17).
        public static readonly string[] TileIds =
        {
            "leanback", "focusguard", "windowtabs", "gamemode", "mic", "autozoom", "defender", "location", "camera"
        };

        public static int Rank(string id)
        {
            int i = Array.IndexOf(Ids, id);
            return i < 0 ? Ids.Length : i;
        }

        public static List<Tile> SortTiles(IEnumerable<Tile> tiles)
        {
            var list = new List<Tile>(tiles);
            var at = new Dictionary<Tile, int>();
            for (int i = 0; i < list.Count; i++) at[list[i]] = i;
            Func<Tile, int> rank = delegate(Tile t) { int i = Array.IndexOf(TileIds, t.Id); return i < 0 ? TileIds.Length : i; };
            list.Sort(delegate(Tile a, Tile b) { int c = rank(a).CompareTo(rank(b)); return c != 0 ? c : at[a].CompareTo(at[b]); });
            return list;
        }

        // A stable sort by Rank (List.Sort isn't stable).
        public static List<T> Sort<T>(IEnumerable<T> items, Func<T, string> id)
        {
            var list = new List<T>(items);
            var at = new Dictionary<T, int>();
            for (int i = 0; i < list.Count; i++) at[list[i]] = i;
            list.Sort(delegate(T a, T b) { int c = Rank(id(a)).CompareTo(Rank(id(b))); return c != 0 ? c : at[a].CompareTo(at[b]); });
            return list;
        }
    }

    class Tile : Obs
    {
        public string Id { get; set; }
        string label;
        public string Label { get { return GetLabel != null ? GetLabel() : label; } set { label = value; } }
        public string BaseLabel { get { return label; } } // the tool's own name, whatever the tile says right now
        public Func<string> GetLabel;
        public string GlyphData, ColorKey;
        public bool IsMore { get; set; }
        public Geometry Glyph { get { return Glyphs.Get(GlyphData); } }
        public Brush Badge { get { return Theme.Tool(ColorKey); } }
        public ImageSource Icon { get { return IsMore ? null : OnId != null ? TonalIcons.ForId(OnId) : TonalIcons.ForGlyph(GlyphData); } }
        public ImageSource GreyIcon { get { return IsMore ? null : TonalIcons.Grey(Id); } }
        public Func<string> GetSub;
        public Func<bool> GetOn, GetEnabled, GetInstalled;
        public Action<bool> SetOn;
        public Action OnMore;
        // A two-state tile that is lit either way (the microphone: green while on, red while muted).
        // GetAlert says which; OnPress is what a click does instead of flipping IsOn.
        public Func<bool> GetAlert;
        public Action OnPress;
        public Action<bool> SwitchTo; // a switch for it (in the More list) turned on or off, when that isn't just a click
        public string AlertId, OnId; // icon and colour ids for the two states
        public bool IsAlert { get { return !IsMore && GetAlert != null && GetAlert(); } }
        public Brush AlertSoft { get { return GetAlert == null ? Brushes.Transparent : Theme.Brush(Theme.Mix(Card(), Hue(AlertId), Theme.Dark ? 0.3 : 0.2)); } }
        public Brush AlertRing { get { return GetAlert == null ? Brushes.Transparent : Theme.Brush(Color.FromArgb(Theme.Dark ? (byte)0xA0 : (byte)0x8C, Hue(AlertId).R, Hue(AlertId).G, Hue(AlertId).B)); } }
        public ImageSource AlertIcon { get { return GetAlert == null ? null : TonalIcons.ForId(AlertId); } }
        public string Sub { get { return GetSub == null ? "" : GetSub(); } }
        public bool Enabled { get { return GetEnabled == null || GetEnabled(); } }
        public bool Clickable { get { return IsMore || Enabled; } }
        public bool Installed { get { return GetInstalled != null && GetInstalled(); } }
        public bool IsOn
        {
            get { return !IsMore && GetOn(); }
            set { if (!IsMore && SetOn != null) SetOn(value); RaiseAll(); }
        }

        // The tool's own colour: a soft fill and a ring while it's on.
        public Brush HueSoft { get { return IsMore ? Brushes.Transparent : Theme.Brush(Theme.Mix(Card(), Hue(OnId ?? Id), Theme.Dark ? 0.3 : 0.2)); } }
        public Brush HueRing { get { return IsMore ? Brushes.Transparent : Theme.Brush(Color.FromArgb(Theme.Dark ? (byte)0xA0 : (byte)0x8C, Hue(OnId ?? Id).R, Hue(OnId ?? Id).G, Hue(OnId ?? Id).B)); } }
        public static Color Hue(string id) { var c = OysterGlyphs.Tones(id)[1]; return Color.FromRgb(c.R, c.G, c.B); }
        public static Color Card()
        {
            var b = Application.Current == null ? null : Application.Current.TryFindResource("BgCard") as SolidColorBrush;
            return b != null ? b.Color : (Theme.Dark ? Color.FromRgb(0x28, 0x28, 0x2F) : Colors.White);
        }

        // The "more" circle shows up to three of the missing tools' icons.
        public List<ImageSource> MoreIcons { get; set; }
        public string MoreNames;

        // The tooltip is just the state or hint; the tile already shows its name.
        public string Tip { get { if (IsMore) return MoreNames; string t = Sub; return t.Length == 0 ? Label : char.ToUpper(t[0]) + t.Substring(1); } }
        public string Aria { get { return IsMore ? "Show " + Label + ": " + MoreNames : Label + ", " + Sub; } }
        public ICommand Press
        {
            get
            {
                return new Cmd(delegate
                {
                    if (IsMore) { if (OnMore != null) OnMore(); return; }
                    bool was = IsOn && !IsAlert;
                    if (OnPress != null) { OnPress(); RaiseAll(); } else IsOn = !IsOn;
                    if (Id != "mic") ClickSound.Play(!was); // the microphone tile already plays Mic Mute's own sound
                });
            }
        }

        bool dragging;
        public bool IsDragging { get { return dragging; } set { dragging = value; Raise(); } }

        // Mid-drag over the "N more" circle: it lights up (IsDropTarget) and the held circle shrinks a little (IsDropping).
        bool dropTarget, dropping;
        public bool IsDropTarget { get { return dropTarget; } set { if (dropTarget == value) return; dropTarget = value; Raise(); } }
        public bool IsDropping { get { return dropping; } set { if (dropping == value) return; dropping = value; Raise(); } }
    }

    // A tool that isn't installed, in the panel's "More tools" list.
    // Or an installed one you took out of the panel (right-click, Remove from panel): its button puts it back.
    class MoreRow : Obs
    {
        public ToolCard Card;
        public Action OpenPage;
        public Tile Hidden;      // set for a tool taken out of the panel
        public Action AddBack;
        public string Name { get { return Hidden != null ? Hidden.BaseLabel : Card.Name; } }
        public string Blurb { get { return Hidden != null ? "Not in the panel" : Card.Blurb; } }
        public ImageSource Icon { get { return Hidden != null ? Hidden.Icon : Card.Icon; } }
        public ICommand Install { get { return Hidden != null ? new Cmd(AddBack) : Card.Install; } }
        public string InstallText { get { return Hidden != null ? "Add" : Card.InstallText; } }
        public string InstallName { get { return Hidden != null ? "Add " + Name + " to the panel" : Card.InstallName; } }
        public bool CanInstall { get { return Hidden != null || (Card.CanInstall && !Card.Installing); } }
        public ICommand Open { get { return new Cmd(OpenPage); } }

        // A circle taken out of the panel keeps a switch here, so it can still be turned on and off from the list. It
        // does what a click on the circle does (Leanback switches mode, the microphone mutes). Defender's circle only
        // shows its state, so it has none.
        public bool HasSwitch { get { return Hidden != null && Hidden.Id != "defender" && (Hidden.SetOn != null || Hidden.OnPress != null); } }
        public bool SwitchEnabled { get { return Hidden != null && Hidden.Enabled; } }
        public bool SwitchOn
        {
            get { return Hidden != null && Hidden.IsOn && !Hidden.IsAlert; }
            set
            {
                if (Hidden != null && value != SwitchOn && Hidden.Enabled)
                {
                    if (Hidden.SwitchTo != null) { Hidden.SwitchTo(value); Hidden.RaiseAll(); }
                    else Hidden.Press.Execute(null);
                }
                RaiseAll();
            }
        }
        public string SwitchName { get { return Hidden == null ? "" : Hidden.BaseLabel + ", " + Hidden.Sub; } }
        public string SwitchTip { get { return Hidden == null ? "" : Hidden.Tip; } }
    }

    // Drag a round toggle to move it. The circle follows the pointer, the others slide out of the way, and the
    // order is saved when you let go (the circle then glides into its new place). Let go over the "N more" circle
    // (it lights up like a folder) and the circle goes into it, the same as Remove from panel. A circle in the
    // "more" list can be dragged back out onto the panel too: the list slides away and the circle follows the pointer.
    class TileDrag
    {
        public static bool Active; // mid-drag: the panel doesn't rebuild its circles under the pointer

        readonly ItemsControl grid;
        readonly FlyoutVm vm;
        Point start, grab;
        Tile pressed;
        bool dragging, overMore, dropping;

        TileDrag(ItemsControl grid, FlyoutVm vm) { this.grid = grid; this.vm = vm; }

        public bool Dropping { get { return dropping; } }

        public static TileDrag Attach(ItemsControl grid, FlyoutVm vm)
        {
            var d = new TileDrag(grid, vm);
            grid.Tag = d;

            grid.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                var fe = e.OriginalSource as FrameworkElement;
                var t = fe != null ? fe.DataContext as Tile : null;
                // While a circle is still going into "more", a new press just clicks (a drag can't start yet).
                if (d.dropping || d.dragging || t == null || t.IsMore || !vm.PanelTiles.Contains(t)) t = null;
                if (!d.dragging) d.pressed = t;
                d.start = e.GetPosition(grid);
            };

            grid.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (d.pressed == null) return;
                if (e.LeftButton != MouseButtonState.Pressed) { d.End(); return; }
                var p = e.GetPosition(grid);
                if (!d.dragging)
                {
                    if (Math.Abs(p.X - d.start.X) < 6 && Math.Abs(p.Y - d.start.Y) < 6) return;
                    if (!d.Start(p, false)) return;
                }
                e.Handled = true;
                d.DragTo(p);
            };

            grid.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (d.dragging) e.Handled = true;
                d.End();
            };
            grid.LostMouseCapture += delegate(object s, MouseEventArgs e)
            {
                if (e.OriginalSource != grid) return; // a tile's button letting go, not the panel
                d.End();
            };
            return d;
        }

        // The "more" list: press on a circle you took out of the panel and move, and it comes back out onto the panel.
        public void AttachList(ItemsControl list)
        {
            Point at = new Point();
            MoreRow row = null;
            list.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                var fe = e.OriginalSource as FrameworkElement;
                row = fe != null ? fe.DataContext as MoreRow : null;
                if (row != null && row.Hidden == null) row = null; // tools that aren't installed stay in the list
                at = e.GetPosition(list);
            };
            list.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (row == null) return;
                if (e.LeftButton != MouseButtonState.Pressed) { row = null; return; }
                var p = e.GetPosition(list);
                if (Math.Abs(p.X - at.X) < 6 && Math.Abs(p.Y - at.Y) < 6) return;
                var t = row.Hidden;
                row = null;
                if (PickFromMore(t, e.GetPosition(grid))) e.Handled = true;
            };
            list.PreviewMouseLeftButtonUp += delegate { row = null; };
        }

        // Starts dragging a circle on the panel, from a point in the grid (the self-test calls this too, without
        // taking the mouse: on the test machine the panel isn't under the pointer, so Windows takes it straight back,
        // which ends the drag the way a real lost capture does).
        public bool Begin(Tile t, Point p, bool capture = true)
        {
            if (dragging || dropping || t == null || t.IsMore || !vm.PanelTiles.Contains(t)) return false;
            pressed = t;
            start = p;
            if (Start(p, false, capture)) return true;
            pressed = null;
            return false;
        }

        // Takes a circle out of the "more" list and starts dragging it, centred under the pointer.
        public bool PickFromMore(Tile t, Point p, bool capture = true)
        {
            if (dragging || dropping || t == null || t.IsMore || vm.PanelTiles.Contains(t)) return false;
            vm.AddToPanel(t);
            vm.MoreOpen = false;
            if (!vm.PanelTiles.Contains(t)) return false;
            grid.UpdateLayout();
            pressed = t;
            start = p;
            if (!Start(p, true, capture)) { pressed = null; return false; }
            DragTo(p);
            return true;
        }

        bool Start(Point p, bool centre, bool capture = true)
        {
            var c = Container(pressed);
            var panel = c == null ? null : VisualTreeHelper.GetParent(c) as Panel;
            if (c == null || panel == null) return false;
            dragging = true;
            Active = true;
            pressed.IsDragging = true;
            // Where in the circle it was picked up, so it stays under the pointer at that spot.
            var off = VisualTreeHelper.GetOffset(c);
            var tt0 = Translate(c);
            var inPanel = grid.TranslatePoint(p, panel);
            grab = centre ? new Point(c.RenderSize.Width / 2, 30) : new Point(inPanel.X - off.X - tt0.X, inPanel.Y - off.Y - tt0.Y);
            Panel.SetZIndex(c, 10);
            // The button had the mouse; taking it means no click when it's dropped. The button's
            // "lost capture" bubbles up here too, and must not end the drag (it did, so nothing moved).
            if (capture) grid.CaptureMouse();
            return true;
        }

        // The pointer moved to p (in the grid) while dragging.
        public void DragTo(Point p)
        {
            if (!dragging || pressed == null) return;
            var c = Container(pressed);
            var panel = c == null ? null : VisualTreeHelper.GetParent(c) as Panel;
            if (c == null || panel == null) return;
            bool over = OverMore(p);
            SetOver(over);
            if (!over)
            {
                int to = SlotAt(p);
                int from = vm.PanelTiles.IndexOf(pressed);
                if (to >= 0 && from >= 0 && to != from) Move(from, to, pressed);
            }
            Follow(c, panel, grid.TranslatePoint(p, panel), grab);
        }

        // Letting go (the self-test calls this too).
        public void Release() { End(); }

        // Is the pointer over the "N more" circle's cell? Read from the layout, not the moving pictures.
        bool OverMore(Point p)
        {
            var m = vm.More;
            if (!vm.PanelTiles.Contains(m)) return false;
            var c = Container(m);
            var panel = c == null ? null : VisualTreeHelper.GetParent(c) as Panel;
            if (c == null || panel == null) return false;
            var off = VisualTreeHelper.GetOffset(c);
            var at = panel.TranslatePoint(new Point(off.X, off.Y), grid);
            var r = new Rect(at, c.RenderSize);
            r.Inflate(-4, -2);
            return r.Contains(p);
        }

        void SetOver(bool over)
        {
            if (over == overMore) return;
            overMore = over;
            vm.More.IsDropTarget = over;
            if (pressed != null) pressed.IsDropping = over;
        }

        static UIElement ContainerOf(ItemsControl grid, Tile t) { return grid.ItemContainerGenerator.ContainerFromItem(t) as UIElement; }
        UIElement Container(Tile t) { return ContainerOf(grid, t); }

        static TranslateTransform Translate(UIElement c)
        {
            var tt = c.RenderTransform as TranslateTransform;
            if (tt == null || tt.IsFrozen) { tt = new TranslateTransform(); c.RenderTransform = tt; }
            return tt;
        }

        // Keeps the picked-up circle under the pointer, inside the panel.
        static void Follow(UIElement c, Panel panel, Point at, Point grab)
        {
            var tt = Translate(c);
            tt.BeginAnimation(TranslateTransform.XProperty, null);
            tt.BeginAnimation(TranslateTransform.YProperty, null);
            var off = VisualTreeHelper.GetOffset(c);
            var size = c.RenderSize;
            double x = Math.Max(0, Math.Min(panel.ActualWidth - size.Width, at.X - grab.X));
            double y = Math.Max(0, Math.Min(panel.ActualHeight - size.Height, at.Y - grab.Y));
            tt.X = x - off.X;
            tt.Y = y - off.Y;
        }

        void End()
        {
            var t = pressed;
            bool was = dragging;
            pressed = null;
            dragging = false;
            if (!was || t == null) return;
            if (grid.IsMouseCaptured) grid.ReleaseMouseCapture();
            if (overMore) { Drop(t); return; }
            Active = false;
            t.IsDragging = false;
            // Glide into its slot.
            var c = Container(t);
            if (c != null)
            {
                var tt = Translate(c);
                double x = tt.X, y = tt.Y;
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                tt.X = 0; tt.Y = 0;
                var el = c;
                if (Theme.Animate && Fx.On && (Math.Abs(x) > 0.5 || Math.Abs(y) > 0.5))
                {
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    var ax = new DoubleAnimation(x, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
                    ax.Completed += delegate { if (!Active) Panel.SetZIndex(el, 0); };
                    tt.BeginAnimation(TranslateTransform.XProperty, ax);
                    tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                }
                else Panel.SetZIndex(c, 0);
            }
            vm.SaveOrder();
        }

        // Let go over "N more": the circle glides into it and fades, then leaves the panel; the rest slide up.
        void Drop(Tile t)
        {
            dropping = true;
            vm.SaveOrder(); // the others keep the order they were dragged into
            var c = Container(t);
            var mc = Container(vm.More);
            if (c != null && mc != null && Theme.Animate && Fx.On)
            {
                var tt = Translate(c);
                var co = VisualTreeHelper.GetOffset(c);
                var mo = VisualTreeHelper.GetOffset(mc);
                double fx = tt.X, fy = tt.Y;
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
                var time = TimeSpan.FromMilliseconds(170);
                var ax = new DoubleAnimation(fx, mo.X - co.X, time) { EasingFunction = ease };
                bool done = false;
                EventHandler finish = delegate { if (done) return; done = true; Finish(t); };
                ax.Completed += finish;
                tt.BeginAnimation(TranslateTransform.XProperty, ax);
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fy, mo.Y - co.Y, time) { EasingFunction = ease });
                c.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, time));
                // In case the clock stops (the panel closing): finish anyway.
                var safety = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                safety.Tick += delegate { safety.Stop(); finish(null, EventArgs.Empty); };
                safety.Start();
            }
            else Finish(t);
        }

        void Finish(Tile t)
        {
            // Where everything is now, so the circles left behind glide on from there.
            var before = Places();
            var c = Container(t);
            if (c != null)
            {
                c.BeginAnimation(UIElement.OpacityProperty, null);
                c.Opacity = 1;
                var tt = Translate(c);
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                tt.X = 0; tt.Y = 0;
                Panel.SetZIndex(c, 0);
            }
            Active = false;
            overMore = false;
            vm.More.IsDropTarget = false;
            t.IsDropping = false;
            t.IsDragging = false;
            vm.RemoveFromPanel(t);
            Log.Write("panel: dropped " + t.Id + " into more");
            grid.UpdateLayout();
            Glide(before, null);
            dropping = false;
        }

        Dictionary<Tile, Point> Places()
        {
            var before = new Dictionary<Tile, Point>();
            foreach (var t in vm.PanelTiles)
            {
                var c = Container(t);
                if (c != null) before[t] = c.TranslatePoint(new Point(0, 0), grid);
            }
            return before;
        }

        // Each circle slides from where it was to its new place.
        void Glide(Dictionary<Tile, Point> before, Tile held)
        {
            bool animate = Theme.Animate && Fx.On;
            foreach (var t in vm.PanelTiles)
            {
                if (t == held) continue; // that one follows the pointer
                var c = Container(t);
                Point was;
                if (c == null || !before.TryGetValue(t, out was)) continue;
                var tt = Translate(c);
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                tt.X = 0; tt.Y = 0;
                var now = c.TranslatePoint(new Point(0, 0), grid);
                double dx = was.X - now.X, dy = was.Y - now.Y;
                if (!animate || (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5)) continue;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dx, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            }
        }

        // Which slot the pointer is over, from the grid's layout (not the moving pictures), so it never flips back and forth.
        int SlotAt(Point p)
        {
            int count = 0;
            foreach (var t in vm.PanelTiles) if (!t.IsMore) count++;
            if (count == 0) return -1;
            const int cols = 4;
            int rows = (vm.PanelTiles.Count + cols - 1) / cols;
            double w = grid.ActualWidth - grid.Padding.Left - grid.Padding.Right, h = grid.ActualHeight;
            if (w <= 0 || h <= 0 || rows == 0) return -1;
            int c = (int)Math.Floor(p.X / (w / cols)), r = (int)Math.Floor(p.Y / (h / rows));
            c = Math.Max(0, Math.Min(cols - 1, c));
            r = Math.Max(0, Math.Min(rows - 1, r));
            return Math.Min(count - 1, r * cols + c);
        }

        void Move(int from, int to, Tile held)
        {
            var before = Places();
            vm.PanelTiles.Move(from, to);
            grid.UpdateLayout();
            Glide(before, held);
        }
    }

    // The app you were using before you clicked the tray icon: the topmost ordinary window that isn't ours or
    // part of Windows' shell (clicking the icon makes the taskbar the active window, so that can't be asked).
    static class AppBehind
    {
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        public static string Find()
        {
            if (Shell.Demo) return "Discord";
            string found = null;
            uint me = (uint)Process.GetCurrentProcess().Id;
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    if (!IsWindowVisible(h) || IsIconic(h) || GetWindowTextLength(h) == 0) return true;
                    if (GetWindow(h, 4) != IntPtr.Zero) return true; // owned: a dialog or a pop-up
                    int ex = GetWindowLong(h, -20);
                    if ((ex & 0x80) != 0 || (ex & 0x08000000) != 0) return true; // tool windows, no-activate windows
                    int cloaked;
                    if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true; // on another desktop
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid == 0 || pid == me) return true;
                    string proc = null;
                    try { using (var p = Process.GetProcessById((int)pid)) proc = p.ProcessName; } catch { }
                    if (proc == null || AzVm.NotApps.Contains(proc)) return true;
                    found = proc;
                    return false;
                }, IntPtr.Zero);
            }
            catch { }
            return found;
        }
    }

    class FlyoutVm : Obs
    {
        readonly Shell shell;
        public ObservableCollection<Tile> Tiles { get; private set; }
        public ICommand ToggleTv { get; private set; }
        public ICommand Pause { get; private set; }
        public ICommand AllOffCommand { get; private set; }
        public bool AllOff { get { return shell.IsAllOff; } }
        public string AllOffText { get { return shell.IsAllOff ? "Turn everything back on" : "Turn off all tools"; } }
        public string AllOffHint { get { return shell.IsAllOff ? "All tools are off, even after a restart" : "Stops every tool until you turn them on"; } }
        public ICommand OpenSettings { get; private set; }
        public ICommand OpenHelp { get; private set; }
        public ICommand Quit { get; private set; }

        public FlyoutVm(Shell shell)
        {
            this.shell = shell;
            ToggleTv = new Cmd(shell.ToggleTv);
            Pause = new Cmd(delegate { if (Shell.Paused) shell.Resume(); else shell.PauseAll(); });
            AllOffCommand = new Cmd(shell.ToggleAllOff);
            OpenSettings = new Cmd(delegate { shell.ShowSettings(null); });
            OpenHelp = new Cmd(delegate { shell.ShowSettings("help"); });
            Quit = new Cmd(shell.Quit);
            Tiles = new ObservableCollection<Tile>();

            // The Leanback tile shows the mode: blue with the controller in Leanback mode, slate with a monitor in desktop mode.
            var leanTile = MakeTile("leanback", "Leanback Mode", Glyphs.Lean, "ToolBlue",
                delegate { return S.LeanInstalled; },
                delegate { return S.LeanEnabled; },
                delegate { return !S.LeanRunning ? "Starting\u2026" : S.Tv ? "Click for desktop" : "Click to lean back"; },
                shell.SetLeanback);
            leanTile.AlertId = "desktop";
            Func<bool> inDesktop = delegate { return S.LeanInstalled && S.LeanEnabled && S.LeanRunning && !Shell.Paused && !S.Tv; };
            leanTile.GetAlert = inDesktop;
            leanTile.OnPress = shell.ToggleTv; // a click switches between Leanback and desktop (it starts Leanback Mode first if it is off)
            leanTile.GetLabel = delegate { return !(S.LeanInstalled && S.LeanEnabled && S.LeanRunning && !Shell.Paused) ? "Leanback Mode" : S.Tv ? "Leanback" : "Desktop mode"; };
            Tiles.Add(leanTile);
            // Media Tab Jump has no circle: Sound Mixer's media card does its tab jump now. Its page in settings still turns it on or off.
            Tiles.Add(MakeTile("autozoom", "AutoZoom", Glyphs.Az, "ToolAmber",
                delegate { return S.AzInstalled; },
                delegate { return S.AzEnabled; },
                delegate { return S.AzRunning ? AzSummary() : "Starting\u2026"; },
                shell.SetAz));

            // The microphone tile mutes and unmutes every microphone, through Sound Mixer (which used to be Mic Mute's job).
            var mic = new Tile();
            mic.Id = "mic"; mic.OnId = "micon"; mic.AlertId = "micoff"; mic.Label = "Microphone";
            mic.GetInstalled = delegate { return S.SmxInstalled; };
            mic.GlyphData = Glyphs.Mic; mic.ColorKey = "ToolRed";
            mic.GetEnabled = delegate { return S.SmxInstalled && S.SmxRunning; };
            // Lit green while the mic is on and red (with a slash) while it's muted; grey only when it can't be reached.
            Func<bool> micReady = delegate { return S.SmxInstalled && S.SmxRunning; };
            mic.GetOn = micReady;
            mic.GetAlert = delegate { return micReady() && S.MicMuted; };
            mic.GetLabel = delegate { return !micReady() ? "Microphone" : S.MicMuted ? "Muted" : "Mic on"; };
            mic.OnPress = delegate { shell.SetMicMuted(!S.MicMuted); };
            mic.GetSub = delegate
            {
                if (!S.SmxInstalled) return "Needs Sound Mixer";
                if (!S.SmxRunning) return "Starting\u2026";
                return S.MicMuted ? "Click to unmute every app" : "Click to mute every app";
            };
            mic.SetOn = shell.SetMicMuted;
            Tiles.Add(mic);
            // Focus Guard's circle is the focus mode: lit in a mode or a timed session, and a click moves to the next mode
            // (Off, Work, Study, ... Off). Right-click picks one directly, or starts a timer.
            var focus = shell.Vm.Focus;
            var fgTile = MakeTile("focusguard", "Focus Guard", Glyphs.Focus, "ToolCyan",
                delegate { return S.FgInstalled; },
                delegate { return S.FgEnabled && (focus.InMode || focus.Active); },
                delegate { return S.FgRunning || focus.Active ? focus.TileText : "Starting\u2026"; },
                shell.SetFocusGuard);
            fgTile.GetLabel = delegate
            {
                if (!S.FgInstalled || Shell.Paused) return "Focus Guard";
                if (focus.Active) return focus.Locked ? "Locked" : focus.OnBreak ? "Break" : "Focusing";
                return S.FgEnabled && focus.InMode ? focus.CurrentModeName : "Focus off";
            };
            fgTile.GetSub = delegate
            {
                if (!S.FgInstalled) return "Not installed";
                if (Shell.Paused) return "Paused";
                if (!S.FgEnabled) return "Click for " + focus.NextModeName + " mode";
                return S.FgRunning || focus.Active ? focus.TileText : "Starting\u2026";
            };
            fgTile.OnPress = delegate
            {
                if (focus.Active) { shell.ShowSettings("focus"); return; }   // a timer is running: its page has the controls
                if (!S.FgEnabled) { focus.SetMode(focus.InMode ? focus.CurrentModeId : focus.NextModeId); shell.SetFocusGuard(true); return; }
                focus.NextMode();
            };
            fgTile.SwitchTo = delegate(bool on)
            {
                if (on) fgTile.OnPress();
                else if (focus.Active) shell.ShowSettings("focus");   // a timer is running: its page has the controls
                else focus.SetMode("off");
            };
            Tiles.Add(fgTile);
            // Sound Mixer has no tile: it is always on (2026-12-17). The microphone tile above is its quick switch.
            Tiles.Add(MakeTile("windowtabs", "Window Tabs", Glyphs.Tabs, "ToolIndigo",
                delegate { return S.WtInstalled; },
                delegate { return S.WtEnabled; },
                delegate { return S.WtRunning ? shell.Vm.WinTabs.TileText : "Starting\u2026"; },
                shell.SetWindowTabs));

            // Game Mode's tile turns the shortcut's mode on and off (turn the tool itself off in settings).
            var game = new Tile();
            game.Id = "gamemode"; game.Label = "Game Mode";
            game.GetInstalled = delegate { return S.GmInstalled; };
            game.GlyphData = Glyphs.Game; game.ColorKey = "ToolLime";
            game.GetEnabled = delegate { return S.GmInstalled && S.GmEnabled && !Shell.Paused; };
            game.GetOn = delegate { return S.GmInstalled && S.GmRunning && shell.Vm.Game.On; };
            game.GetSub = delegate
            {
                if (!S.GmInstalled) return "Not installed";
                if (Shell.Paused) return "Paused";
                if (!S.GmEnabled) return "Off";
                if (!S.GmRunning) return "Starting\u2026";
                return shell.Vm.Game.TileText;
            };
            game.SetOn = delegate(bool on) { if (on) shell.GameModeOn(shell.Vm.Game.HotkeyMode); else shell.GameModeOff(); };
            Tiles.Add(game);

            // Location and Camera: Windows' "Let apps access" switches. Lit in their colour while apps may use them,
            // red with a slash while they're off (like the microphone). Not tools, so they're always "installed".
            Tiles.Add(PermTile("location", "Location", "locationoff"));
            Tiles.Add(PermTile("camera", "Camera", "cameraoff"));

            // Microsoft Defender's real-time protection: green while it protects, red while it's off. Status only: a
            // click opens Windows Security, where every Defender setting is.
            var def = new Tile();
            def.Id = "defender"; def.OnId = "defender"; def.AlertId = "defenderoff"; def.Label = "Defender";
            def.GetInstalled = delegate { return true; };
            def.ColorKey = "ToolGreen";
            def.GetEnabled = delegate { return !Defender.Known || Defender.Present; };
            def.GetOn = delegate { return Defender.Known && Defender.Present && Defender.Primary; };
            def.GetAlert = delegate { return Defender.Off; };
            def.GetLabel = delegate { return Defender.Off ? "Protection off" : "Defender"; };
            def.GetSub = delegate
            {
                if (!Defender.Known) return "Checking";
                if (!Defender.Present) return "Not on this PC";
                if (!Defender.Primary) return "Another antivirus is on";
                if (Defender.Settling) return Defender.SettleText;
                if (Defender.Off) return "Click to open Windows Security";
                return "Real-time protection is on";
            };
            def.OnPress = shell.DefenderPress;
            def.SetOn = null; // a click opens Windows Security instead
            Tiles.Add(def);

            // A tool paused from its right-click menu shows grey with the time it comes back; a click turns it back on.
            foreach (var tile in Tiles)
            {
                if (tile.Id != "autozoom" && tile.Id != "focusguard") continue;
                string id = tile.Id;
                var sub = tile.GetSub;
                var on = tile.GetOn;
                tile.GetSub = delegate
                {
                    DateTime until;
                    return shell.ToolPausedUntil(id, out until) && !Shell.Paused ? "Paused until " + until.ToString("t", CultureInfo.CurrentCulture) : sub();
                };
                tile.GetOn = delegate { DateTime until; return !shell.ToolPausedUntil(id, out until) && on(); };
            }

            var tileOrder = ToolOrder.SortTiles(Tiles);
            Tiles.Clear();
            foreach (var t in tileOrder) Tiles.Add(t);

            more = new Tile { Id = "more", IsMore = true, Label = "More", OnMore = delegate { MoreOpen = true; } };
            more.MoreIcons = new List<ImageSource>();
            PanelTiles = new ObservableCollection<Tile>();
            MoreTools = new ObservableCollection<MoreRow>();
            order = new List<Tile>(Tiles);
            if (!Shell.Demo)
            {
                // The order you dragged the circles into last time. Tools it doesn't name keep their usual place at the end.
                // Once, the tiles take the toolkit's new order (Leanback first, Sound Mixer's tile gone, 2026-12-17) whatever order they were dragged into before.
                if (!Ini.Bool(Ini.Read(P.Settings), "PanelOrder3", false))
                    Ini.Update(P.Settings, Ini.Pairs("PanelOrder", "", "PanelOrder2", "1", "PanelOrder3", "1"));
                var saved = Ini.Get(Ini.Read(P.Settings), "PanelOrder", "").Split(',');
                var mine = new List<Tile>();
                foreach (var id in saved) foreach (var t in Tiles) if (t.Id == id.Trim() && !mine.Contains(t)) mine.Add(t);
                foreach (var t in Tiles) if (!mine.Contains(t)) mine.Add(t);
                order = mine;
                var st = Ini.Read(P.Settings);
                foreach (var id in Ini.Get(st, "PanelHidden", "").Split(','))
                    if (id.Trim().Length > 0) hidden.Add(id.Trim());
                // The privacy circles start out of the panel (in its "more" list, with Add), so nobody gets new circles they didn't ask for.
                if (!Ini.Bool(st, "PrivacyTiles", false))
                {
                    hidden.Add("location"); hidden.Add("camera"); hidden.Add("defender");
                    Ini.Update(P.Settings, Ini.Pairs("PrivacyTiles", "1", "PanelHidden", string.Join(",", hidden)));
                }
            }
        }

        Tile PermTile(string id, string name, string offId)
        {
            string key = id == "camera" ? "webcam" : id;
            var row = Privacy.Find(key);
            var t = new Tile();
            t.Id = id; t.OnId = id; t.AlertId = offId; t.Label = name;
            t.ColorKey = "ToolBlue";
            t.GetInstalled = delegate { return true; };
            // Always clickable: off for the whole PC, a click turns it back on (Windows asks for permission first).
            t.GetEnabled = delegate { return true; };
            t.GetOn = delegate { return true; };
            t.GetAlert = delegate { return row.DeviceOff || !row.Allowed; };
            t.GetLabel = delegate { return row.Allowed && !row.DeviceOff ? name : name + " off"; };
            t.GetSub = delegate
            {
                if (row.DeviceOff) return "Off for this PC. Click to turn on";
                return row.Allowed ? "Apps can use it. Click to turn off" : "Apps can't use it. Click to allow";
            };
            t.OnPress = delegate { Privacy.Switch(key, row.DeviceOff || !row.Allowed); };
            t.SetOn = delegate(bool on) { Privacy.Switch(key, on); };
            return t;
        }

        // For the switches on the Privacy and security page.
        public bool InPanel(string id) { return !hidden.Contains(id); }
        public void SetInPanel(string id, bool show)
        {
            foreach (var t in order) if (t.Id == id) { if (show) AddToPanel(t); else RemoveFromPanel(t); return; }
        }

        // ---- the round toggles: installed tools in your order, then one circle for the rest

        public ObservableCollection<Tile> PanelTiles { get; private set; }
        public ObservableCollection<MoreRow> MoreTools { get; private set; }
        readonly Tile more;
        public Tile More { get { return more; } }
        List<Tile> order;
        string panelKey;

        static readonly Dictionary<string, string> pages = new Dictionary<string, string>
        {
            { "leanback", "lean" }, { "mediatabjump", "mtj" }, { "autozoom", "az" }, { "startupminimizer", "sm" },
            { "focusguard", "focus" }, { "soundmixer", "sound" }, { "windowtabs", "tabs" }, { "gamemode", "game" }
        };

        string PanelKey()
        {
            var sb = new StringBuilder();
            foreach (var t in order) if (t.Installed) sb.Append(hidden.Contains(t.Id) ? "-" : "").Append(t.Id).Append(',');
            sb.Append('|');
            foreach (var c in shell.Vm.Tools) if (!c.Installed) sb.Append(c.Id).Append(',');
            return sb.ToString();
        }

        // Puts the circles back in step with what's installed; leaves them alone when nothing changed (or mid-drag).
        void RebuildPanel()
        {
            if (TileDrag.Active) return;
            string key = PanelKey();
            if (key == panelKey) return;
            panelKey = key;
            var want = new List<Tile>();
            foreach (var t in order) if (t.Installed && !hidden.Contains(t.Id)) want.Add(t);
            MoreTools.Clear();
            var names = new List<string>();
            more.MoreIcons = new List<ImageSource>();
            // Tools you took out of the panel come first, each with an Add button.
            foreach (var t in order)
            {
                if (!t.Installed || !hidden.Contains(t.Id)) continue;
                var tile = t;
                MoreTools.Add(new MoreRow { Hidden = tile, AddBack = delegate { AddToPanel(tile); }, OpenPage = delegate { shell.ShowSettings(PageFor(tile.Id)); } });
                names.Add(tile.BaseLabel);
                if (more.MoreIcons.Count < 3) more.MoreIcons.Add(tile.GreyIcon);
            }
            foreach (var c in shell.Vm.Tools)
            {
                if (c.Installed) continue;
                var card = c;
                string page;
                pages.TryGetValue(card.Id, out page);
                MoreTools.Add(new MoreRow { Card = card, OpenPage = delegate { shell.ShowSettings(page); } });
                names.Add(card.Name);
                if (more.MoreIcons.Count < 3) more.MoreIcons.Add(TonalIcons.Grey(card.Id));
            }
            if (names.Count > 0)
            {
                more.Label = names.Count + " more";
                more.MoreNames = string.Join(", ", names);
                more.RaiseAll();
                want.Add(more);
            }
            else MoreOpen = false;
            Sync(want);
        }

        // Changes the circles one at a time instead of clearing them, so the ones that stay keep their place on
        // screen (and can glide on from it) and don't replay their light-up animation.
        void Sync(List<Tile> want)
        {
            for (int i = PanelTiles.Count - 1; i >= 0; i--) if (!want.Contains(PanelTiles[i])) PanelTiles.RemoveAt(i);
            for (int i = 0; i < want.Count; i++)
            {
                if (i < PanelTiles.Count && PanelTiles[i] == want[i]) continue;
                int j = PanelTiles.IndexOf(want[i]);
                if (j >= 0) PanelTiles.Move(j, i); else PanelTiles.Insert(i, want[i]);
            }
        }

        // ---- taking a circle out of the panel, and putting it back (PanelHidden=id,id in settings.ini)

        readonly HashSet<string> hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static string PageFor(string id)
        {
            if (id == "mic") return "mic";
            if (id == "location" || id == "camera" || id == "defender") return "privacy";
            string page;
            return pages.TryGetValue(id, out page) ? page : null;
        }

        public void RemoveFromPanel(Tile t)
        {
            if (t == null || t.IsMore || !hidden.Add(t.Id)) return;
            SaveHidden();
            Refresh();
        }

        public void AddToPanel(Tile t)
        {
            if (t == null || !hidden.Remove(t.Id)) return;
            SaveHidden();
            Refresh();
            if (MoreTools.Count == 0) MoreOpen = false;
        }

        void SaveHidden()
        {
            Log.Write("panel: hidden " + (hidden.Count == 0 ? "none" : string.Join(",", hidden)));
            if (Shell.Demo) return;
            Ini.Update(P.Settings, Ini.Pairs("PanelHidden", string.Join(",", hidden)));
        }

        // After a drag: remember the new order (tools that aren't installed keep their places after it).
        public void SaveOrder()
        {
            var mine = new List<Tile>();
            foreach (var t in PanelTiles) if (!t.IsMore) mine.Add(t);
            foreach (var t in order) if (!mine.Contains(t)) mine.Add(t);
            order = mine;
            panelKey = PanelKey();
            if (Shell.Demo) return;
            var ids = new List<string>();
            foreach (var t in order) ids.Add(t.Id);
            Ini.Update(P.Settings, Ini.Pairs("PanelOrder", string.Join(",", ids)));
        }

        // For the self-test, which drags circles around and then puts everything back as it was.
        public List<Tile> OrderNow() { return new List<Tile>(order); }
        public void RestoreOrder(List<Tile> o) { order = new List<Tile>(o); panelKey = null; RebuildPanel(); }

        // The list of tools that aren't installed, which slides over the circles.
        bool moreOpen;
        public bool MoreOpen { get { return moreOpen; } set { if (moreOpen == value) return; moreOpen = value; Raise(); } }
        public ICommand HideMore { get { return new Cmd(delegate { MoreOpen = false; }); } }

        // ---- the Leanback card

        public bool LeanTv { get { return !Shell.Paused && S.LeanRunning && S.Tv; } }
        public Brush LeanBadge { get { return Theme.Brush(Theme.Mix(Tile.Card(), Tile.Hue("leanback"), Theme.Dark ? 0.28 : 0.16)); } }

        public string CardTitle
        {
            get
            {
                if (Shell.Paused) return "Toolkit paused";
                if (!S.LeanRunning) return "Leanback is off";
                return S.Tv ? "Leaning back" : "Desktop mode";
            }
        }

        public string CardSub
        {
            get
            {
                if (Shell.Paused) return "Back on at " + Shell.PausedUntil.ToString("t", CultureInfo.CurrentCulture);
                if (!S.LeanRunning) return "Start it to follow your controller";
                string controller = Ini.Get(S.Status, "Controller", "");
                if (S.Tv && Ini.Get(S.Status, "Why", "") == "controller asleep") return "Controller asleep";
                if (S.Tv && controller.Length > 0) return Shell.ShortName(controller) + " is on";
                return S.Tv ? "Switched by you" : "Or pick up a controller";
            }
        }

        public string LeanCta
        {
            get
            {
                if (Shell.Paused) return "Resume";
                if (!S.LeanRunning) return "Start";
                return S.Tv ? "Desktop" : "Lean back";
            }
        }

        // ---- footer chips

        public string AllOffShort { get { return shell.IsAllOff ? "Turn all back on" : "Turn off all"; } }
        public string PauseShort { get { return Shell.Paused ? "Resume" : "Pause 1 hour"; } }
        public bool Paused { get { return Shell.Paused; } }
        public bool ShowPause { get { return !Shell.Paused; } }

        string AzSummary()
        {
            int n = shell.Vm.Az.Apps.Count;
            return n == 0 ? "No apps yet" : n == 1 ? "1 app" : n + " apps";
        }

        Snap S { get { return shell.State; } }

        string GlowName()
        {
            string style = Ini.Get(Ini.Read(P.MtjSettings), "GlowStyle", "Shift");
            switch (style)
            {
                case "Accent": return "Accent color";
                case "Sunset": return "Sunset";
                case "Ocean": return "Ocean";
                case "White": return "Soft white";
                default: return "Color shift";
            }
        }

        static Tile MakeTile(string id, string label, string glyph, string color, Func<bool> installed, Func<bool> on, Func<string> sub, Action<bool> set)
        {
            var t = new Tile();
            t.Id = id; t.Label = label;
            t.GetInstalled = installed;
            t.GlyphData = glyph; t.ColorKey = color;
            t.GetEnabled = delegate { return installed() && !Shell.Paused; };
            t.GetOn = delegate { return installed() && on() && !Shell.Paused; };
            t.GetSub = delegate
            {
                if (!installed()) return "Not installed";
                if (Shell.Paused) return "Paused";
                return on() ? sub() : "Off";
            };
            t.SetOn = set;
            return t;
        }

        public bool LeanInstalled { get { return S.LeanInstalled; } }
        public ObservableCollection<ProfileRow> ProfileRows { get { return shell.Vm.Profiles.Rows; } }
        public bool HasProfiles { get { return shell.Vm.Profiles.HasProfiles; } }

        public Brush HeroBrush { get { return Theme.ForWhite(HeroBase, Theme.HeroContrast); } }
        Brush HeroBase
        {
            get
            {
                if (Shell.Paused || !S.LeanRunning) return Theme.Gradient(Theme.Parse("#5B6472", Colors.Gray), Theme.Parse("#2A2F3A", Colors.Black));
                return S.Tv ? Theme.Gradient(Theme.Accent, Theme.Parse("#22183F", Colors.Black))
                            : Theme.Gradient(Theme.Parse("#3A4256", Colors.Gray), Theme.Parse("#262B38", Colors.Black));
            }
        }

        public string HeroTitle
        {
            get
            {
                if (Shell.Paused) return "Toolkit paused";
                if (!S.LeanRunning) return "Leanback Mode is off";
                return S.Tv ? "Leanback mode" : "Desktop mode";
            }
        }

        public string HeroSub
        {
            get
            {
                if (Shell.Paused) return "Back on at " + Shell.PausedUntil.ToString("t", CultureInfo.CurrentCulture);
                if (!S.LeanRunning) return "Start it to follow your controller";
                string controller = Ini.Get(S.Status, "Controller", "");
                if (S.Tv && Ini.Get(S.Status, "Why", "") == "controller asleep") return "Controller asleep. Staying big.";
                if (S.Tv && controller.Length > 0) return Shell.ShortName(controller) + " is on";
                return S.Tv ? "Switched by you" : "Turn on a controller to lean back";
            }
        }

        public string HeroCta
        {
            get
            {
                if (Shell.Paused) return "Resume";
                if (!S.LeanRunning) return "Start Leanback Mode";
                return S.Tv ? "Back to desktop" : "Switch to Leanback mode";
            }
        }

        public string PauseText { get { return Shell.Paused ? "Resume everything" : "Pause everything for 1 hour"; } }

        // Under the title: how many tools are on, and the profile in use.
        public string HeaderSub
        {
            get
            {
                if (Shell.Paused) return "Paused until " + Shell.PausedUntil.ToString("t", CultureInfo.CurrentCulture);
                if (shell.IsAllOff) return "All tools are off";
                int installed = 0, on = 0;
                // Count the circles, so the line agrees with what you see lit (Game Mode is on only while one of its modes is).
                foreach (var t in Tiles) { if (!t.Installed) continue; installed++; if (t.IsOn) on++; }
                string text = installed == 0 ? "No tools installed" : on == installed ? (on == 1 ? "1 tool on" : "All " + on + " tools on") : on + " of " + installed + " tools on";
                string profile = shell.Vm.Profiles.ActiveName;
                return string.IsNullOrEmpty(profile) ? text : text + ", " + profile;
            }
        }

        // The update notice at the top of the panel (only when you need to do something).
        public bool HasNotice { get { return Updater.Attention.Length > 0; } }
        public string NoticeTitle { get { return Updater.AttentionTitle; } }
        public string NoticeText { get { return Updater.AttentionText; } }
        public string NoticeAction { get { return Updater.AttentionAction; } }
        public bool NoticeCanDismiss { get { return Updater.Attention == "failed"; } }
        public ICommand NoticeAct { get { return new Cmd(delegate { Updater.AttentionAct(); }); } }
        public ICommand NoticeDismiss { get { return new Cmd(delegate { Updater.Dismiss(); }); } }

        public void Refresh()
        {
            RebuildPanel();
            foreach (var t in Tiles) t.RaiseAll();
            more.RaiseAll();
            foreach (var r in MoreTools) r.RaiseAll();
            RaiseAll();
        }
    }

    // ------------------------------------------------------------------ the app

    class Shell
    {
        public static bool Demo;          // self-test: sample data, never touches files or other apps
        public static bool Paused;
        public static DateTime PausedUntil;

        public Snap State = new Snap();
        public List<ScreenInfo> ScreenList = new List<ScreenInfo>();
        string screensKey;
        readonly MainVm vm;
        readonly FlyoutVm fvm;
        WF.NotifyIcon tray;
        WF.ContextMenuStrip trayMenu;
        Action prepareTrayMenu;
        bool notifyWhenFound; // the update check came from the menu: tell about a found update with a notification
        Window main, flyout;
        DispatcherTimer poll;
        int pollSkipped;
        string lastKey;
        DateTime fgSessionStamp, fgBlocksStamp, lastFgKick;
        DateTime statusStamp, leanStamp, mtjStamp, azStamp, smStamp, fgStamp, fgRecentStamp, smxStamp, wtStamp, wtGroupsStamp, wtStatusStamp, gmStamp, gmModesStamp, flyoutHidden;
        readonly List<string> pausedWhat = new List<string>();
        SD.Icon currentIcon;
        bool lastTv;
        int lastTraySize;
        IntPtr winHwnd, winBig, winSmall;
        uint winDpi;

        public Shell(bool demo)
        {
            Demo = demo;
            vm = new MainVm(this);
            fvm = new FlyoutVm(this);
        }

        public MainVm Vm { get { return vm; } }
        public FlyoutVm Fvm { get { return fvm; } }

        public void Start(bool showSettings)
        {
            Log.Write("started (version " + Program.Version + ")");
            Thanks.NoteFirstRun();
            RefreshScreens();
            Refresh();
            vm.Lean.LoadSettings();
            vm.Lean.LoadLayout(null);
            vm.Mtj.Load();
            vm.Az.Load();
            azStamp = Stamp(P.AzSettings);
            vm.Sm.Load();
            smStamp = Stamp(P.SmSettings);
            vm.Focus.Load();
            fgStamp = Stamp(P.FgSettings);
            fgRecentStamp = Stamp(P.FgRecent);
            vm.Sound.Load();
            smxStamp = Stamp(P.SmxSettings);
            vm.WinTabs.Load();
            wtStamp = Stamp(P.WtSettings);
            wtGroupsStamp = Stamp(P.WtGroups);
            wtStatusStamp = Stamp(P.WtStatus);
            vm.Game.Load();
            gmStamp = Stamp(P.GmSettings);
            gmModesStamp = Stamp(P.GmModes);
            vm.Profiles.Load();
            LoadAllOff();
            LoadToolPauses();
            Procs.Background(Smx.KeepOn, Refresh);
            Defender.Changed += delegate { lastKey = null; Refresh(); };
            Privacy.Changed += delegate { lastKey = null; Refresh(); };
            Privacy.Poll();
            Defender.Poll(true);
            Leanback.ShowOwnIcon(false); // one tray icon for everything

            trayMenu = new WF.ContextMenuStrip();
            Action showUpdateRow;
            var updateItem = UpdateRow(trayMenu, out showUpdateRow);
            Updater.Changed += delegate
            {
                if (Updater.State == "checking") return;
                if (notifyWhenFound && Updater.State == "ready" && tray != null)
                { balloonClick = null; tray.ShowBalloonTip(8000, "Update ready", Updater.PendingText + ". Click to update now.", WF.ToolTipIcon.None); }
                notifyWhenFound = false;
            };
            var tvItem = new WF.ToolStripMenuItem("Leanback mode", null, delegate { ToggleTv(); }) { Tag = "\uE7FC" };
            var profileItem = new WF.ToolStripMenuItem("Profile") { Tag = "\uE77B" };
            var gameItem = new WF.ToolStripMenuItem("Game Mode") { Tag = "\uE7FC" };
            var pauseItem = new WF.ToolStripMenuItem("Pause for 1 hour", null, delegate { if (Paused) Resume(); else PauseAll(); }) { Tag = "\uE769" };
            var offItem = new WF.ToolStripMenuItem("Turn off all tools", null, delegate { ToggleAllOff(); }) { Tag = "\uE7E8" };
            var kofiItem = new WF.ToolStripMenuItem("Support on Ko-fi", null, delegate { Procs.Open(Program.Kofi); }) { Tag = "\uEB51" };
            kofiItem.ToolTipText = "If you're feeling generous :)";
            trayMenu.Items.Add(kofiItem); // the very top of the menu (Max, 2026-12-16)
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            trayMenu.Items.Add(new WF.ToolStripMenuItem("Open Oyster Toolkit", null, delegate { ShowSettings(null); }) { Tag = "\uE713" });
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            trayMenu.Items.Add(tvItem);
            trayMenu.Items.Add(profileItem);
            trayMenu.Items.Add(gameItem);
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            trayMenu.Items.Add(pauseItem);
            trayMenu.Items.Add(offItem);
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            trayMenu.Items.Add(updateItem);
            trayMenu.Items.Add(new WF.ToolStripMenuItem("Quit toolkit", null, delegate { Quit(); }) { Tag = "\uE711" });
            prepareTrayMenu = delegate
            {
                Fx.Off = !Theme.Motion;
                ModernMenuRenderer.Motion = Theme.Motion;
                pauseItem.Text = Paused ? "Paused until " + PausedUntil.ToString("t", CultureInfo.CurrentCulture) + " \u00B7 Resume" : "Pause for 1 hour";
                tvItem.Checked = State.Tv;
                offItem.Text = IsAllOff ? "Turn everything back on" : "Turn off all tools";
                showUpdateRow();
                profileItem.DropDownItems.Clear();
                foreach (var row in vm.Profiles.Rows)
                {
                    var r = row;
                    var item = new WF.ToolStripMenuItem(r.Name, null, delegate { vm.Profiles.Switch(r); });
                    item.Checked = r.IsActive;
                    profileItem.DropDownItems.Add(item);
                }
                if (vm.Profiles.Rows.Count > 0) profileItem.DropDownItems.Add(new WF.ToolStripSeparator());
                profileItem.DropDownItems.Add("Manage profiles\u2026", null, delegate { ShowSettings("profiles"); });
                gameItem.Visible = State.GmInstalled;
                gameItem.DropDownItems.Clear();
                bool gmOk = State.GmEnabled && !Paused;
                foreach (var row in vm.Game.Rows)
                {
                    var r = row;
                    var item = new WF.ToolStripMenuItem(r.Name, null, delegate { if (r.IsActive) GameModeOff(); else GameModeOn(r.Name); });
                    item.Checked = r.IsActive;
                    item.Enabled = gmOk;
                    gameItem.DropDownItems.Add(item);
                }
                if (vm.Game.Rows.Count > 0) gameItem.DropDownItems.Add(new WF.ToolStripSeparator());
                gameItem.DropDownItems.Add("Edit modes\u2026", null, delegate { ShowSettings("game"); });
            };

            ModernMenuRenderer.Style(trayMenu, true);
            ModernMenuRenderer.Style(profileItem.DropDown, false);
            ModernMenuRenderer.Style(gameItem.DropDown, false);
            ModernMenuRenderer.AccentSource = delegate { return SD.Color.FromArgb(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B); };

            tray = new WF.NotifyIcon();
            tray.Text = "Oyster Toolkit";
            tray.DoubleClick += delegate { HideFlyout(); ShowSettings(null); };
            tray.BalloonTipClicked += delegate
            {
                var click = balloonClick;
                balloonClick = null;
                if (click != null) click();
                else if (Updater.State == "ready") Updater.UpdateNow();
            };
            tray.MouseUp += delegate(object s, WF.MouseEventArgs e)
            {
                if (e.Button == WF.MouseButtons.Left) ToggleFlyout();
                else if (e.Button == WF.MouseButtons.Right) { HideFlyout(); ShowTrayMenu(); }
            };
            UpdateIcon();
            tray.Visible = true;
            TrayPin.Start(delegate { return AboutVm.KeepInView; }, Log.Write, delegate
            {
                // Show the icon again so Windows moves it out from under the ^ arrow.
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (tray == null) return;
                    tray.Visible = false;
                    tray.Visible = true;
                }));
            });

            Theme.Changed += delegate { UpdateIcon(); vm.Refresh(); fvm.Refresh(); if (main != null) Theme.Dress(main); };
            // Windows' own flyouts go away when the display changes (Leanback mode switching scale, a screen added or
            // removed); the panel and the menu do too, rather than staying where the old layout put them.
            SystemEvents.DisplaySettingsChanged += delegate { Application.Current.Dispatcher.BeginInvoke(new Action(DropPopups)); };
            SystemEvents.UserPreferenceChanged += delegate(object s, UserPreferenceChangedEventArgs e)
            {
                if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color || e.Category == UserPreferenceCategory.VisualStyle)
                    Application.Current.Dispatcher.BeginInvoke(new Action(Theme.Apply));
            };

            poll = new DispatcherTimer();
            poll.Interval = TimeSpan.FromMilliseconds(1000);
            // The check takes long enough to hold up a frame or more, which shows as a hitch while a page is moving:
            // it waits until the page has come to rest (but not forever, if someone keeps scrolling).
            poll.Tick += delegate
            {
                if (SmoothScroll.Moving && ++pollSkipped < 10) return;
                pollSkipped = 0;
                Refresh();
            };
            Updater.Finished += delegate { lastKey = null; Refresh(); };
            Updater.QuitRequested += Quit;
            Updater.Changed += delegate { UpdateIcon(); fvm.RaiseAll(); };
            poll.Start();

            Listen(Program.ShowEventName, delegate
            {
                string page = null;
                try { if (File.Exists(Program.PageRequest)) { page = File.ReadAllText(Program.PageRequest).Trim(); File.Delete(Program.PageRequest); } } catch { }
                ShowSettings(string.IsNullOrEmpty(page) ? null : page);
            });
            Listen(Program.ExitEventName, Quit);
            Listen(Program.ProfileEventName, delegate
            {
                string name = null;
                try { name = File.ReadAllText(Program.ProfileRequest).Trim(); File.Delete(Program.ProfileRequest); } catch { }
                if (!string.IsNullOrEmpty(name)) vm.Profiles.SwitchTo(name);
            });
            Updater.Start();

            if (showSettings) ShowSettings(Program.StartPage);
            if (Program.StartProfile != null) vm.Profiles.SwitchTo(Program.StartProfile);
        }

        // "Check for updates" keeps its menu open: the row reads "Checking" with dots that fill in, then
        // "Update now" (click to apply) or "Up to date". A found update also gets a Windows notification.
        WF.ToolStripMenuItem UpdateRow(WF.ContextMenuStrip menu, out Action show)
        {
            var updateItem = new WF.ToolStripMenuItem("Check for updates", null, delegate
            {
                if (Updater.State == "ready") { Updater.UpdateNow(); return; }
                notifyWhenFound = true;
                Updater.CheckNow();
            }) { Tag = "\uE895" };
            bool keepMenu = false;
            menu.ItemClicked += delegate(object src, WF.ToolStripItemClickedEventArgs ic) { keepMenu = ic.ClickedItem == updateItem && Updater.State != "ready"; };
            menu.Closing += delegate(object src, WF.ToolStripDropDownClosingEventArgs ce)
            {
                if (ce.CloseReason == WF.ToolStripDropDownCloseReason.ItemClicked && keepMenu) ce.Cancel = true;
                keepMenu = false;
            };
            int dots = 0;
            var dotTick = new WF.Timer { Interval = 380 };
            Action showUpdateRow = null;
            showUpdateRow = delegate
            {
                bool busy = Updater.State == "checking" || Updater.State == "updating";
                string text = Updater.State == "ready" ? "Update now"
                    : Updater.State == "checking" ? "Checking" + new string('.', dots)
                    : Updater.State == "updating" ? "Updating" + new string('.', dots)
                    : (Updater.State == "current" && DateTime.Now - Updater.LastCheck < TimeSpan.FromSeconds(8)) ? "Up to date"
                    : Updater.State == "error" && DateTime.Now - Updater.LastCheck < TimeSpan.FromSeconds(8) ? "Couldn't check, try again"
                    : "Check for updates";
                if (updateItem.Text != text) updateItem.Text = text;
                updateItem.AccessibleDescription = Updater.State == "ready" ? "dot" : "";
                if (updateItem.Enabled == busy) updateItem.Enabled = !busy;
                if (busy && menu.Visible) { if (!dotTick.Enabled) dotTick.Start(); }
                else { dotTick.Stop(); dots = 0; }
            };
            dotTick.Tick += delegate { dots = (dots + 1) % 4; showUpdateRow(); };
            menu.Opened += delegate { showUpdateRow(); };
            menu.Closed += delegate { dotTick.Stop(); dots = 0; };
            Action changed = null;
            changed = delegate
            {
                if (menu.IsDisposed) { Updater.Changed -= changed; dotTick.Dispose(); return; }
                if (menu.Visible) showUpdateRow();
            };
            Updater.Changed += changed;
            show = showUpdateRow;
            return updateItem;
        }

        // A tray menu only closes when you click elsewhere if some window of ours is in front first.
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        WF.Form menuOwner;
        void ShowTrayMenu()
        {
            if (menuOwner == null)
            {
                menuOwner = new WF.Form { ShowInTaskbar = false, FormBorderStyle = WF.FormBorderStyle.None, StartPosition = WF.FormStartPosition.Manual, Location = new SD.Point(-32000, -32000), Size = new SD.Size(1, 1), Opacity = 0 };
                var h = menuOwner.Handle; // create the window without showing it
            }
            SetForegroundWindow(menuOwner.Handle);
            if (prepareTrayMenu != null) prepareTrayMenu();
            ModernMenuRenderer.ShowFitted(trayMenu, WF.Cursor.Position);
        }

        void Listen(string name, Action action)
        {
            var d = Application.Current.Dispatcher;
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
            var t = new Thread(delegate()
            {
                while (true)
                {
                    handle.WaitOne();
                    d.BeginInvoke(action);
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // Turns "8BitDo (2DC8:301A)" into "8BitDo"; "Xbox-style controller (XInput slot 1)" into "Xbox-style controller".
        public static string ShortName(string controller)
        {
            int i = controller.IndexOf(" (", StringComparison.Ordinal);
            return i > 0 ? controller.Substring(0, i) : controller;
        }

        // ---- reading state

        static DateTime Stamp(string path)
        {
            try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; } catch { return DateTime.MinValue; }
        }

        public void RefreshTiles() { if (fvm != null) fvm.Refresh(); }

        public void NoteOwnWrite(string path)
        {
            if (path == P.FgSession) fgSessionStamp = Stamp(path);
            if (path == P.LeanSettings) leanStamp = Stamp(path);
            if (path == P.AzSettings) azStamp = Stamp(path);
            if (path == P.SmSettings) smStamp = Stamp(path);
            if (path == P.FgSettings) fgStamp = Stamp(path);
            if (path == P.SmxSettings) smxStamp = Stamp(path);
            if (path == P.WtSettings) wtStamp = Stamp(path);
            if (path == P.WtGroups) wtGroupsStamp = Stamp(path);
            if (path == P.GmSettings) gmStamp = Stamp(path);
            if (path == P.GmModes) gmModesStamp = Stamp(path);
        }

        // The connected screens. Checked every second (cheap), so plugging in a screen or switching a TV on shows up.
        public void RefreshScreens()
        {
            List<ScreenInfo> list;
            if (Demo)
            {
                list = new List<ScreenInfo>();
                var a = new ScreenInfo(); a.Name = "DELL U2723QE"; a.Primary = true; a.Right = 3840; a.Bottom = 2160; list.Add(a);
                var b = new ScreenInfo(); b.Name = "LG TV SSCR2"; b.Left = 3840; b.Right = 7680; b.Bottom = 2160; list.Add(b);
            }
            else list = Screens.List();
            var sb = new StringBuilder();
            foreach (var x in list) sb.Append(x.Name).Append(x.Primary).Append(x.Width).Append('x').Append(x.Height).Append('|');
            string key = sb.ToString();
            if (key == screensKey) return;
            screensKey = key;
            ScreenList = list;
            vm.Lean.ScreensChanged();
            vm.Mtj.RaiseAll();
            vm.Az.ScreensChanged();
        }

        public void Refresh()
        {
            if (Demo) return;
            RefreshScreens();
            var s = new Snap();
            var running = Procs.RunningNames();
            s.LeanInstalled = Leanback.Installed;
            s.LeanRunning = s.LeanInstalled && running.Contains("LeanbackMode");
            s.LeanEnabled = Leanback.Enabled;
            s.AmxInstalled = Amx.Installed;
            s.AmxRunning = s.AmxInstalled && running.Contains("antimicrox");
            s.AmxEnabled = Amx.Enabled;
            s.MtjInstalled = Mtj.Installed;
            s.MtjRunning = s.MtjInstalled && running.Contains("MediaTabJump");
            s.MtjEnabled = Mtj.Enabled;
            s.GlowOn = !File.Exists(P.MtjGlowOff);
            s.AzInstalled = Az.Installed;
            s.AzRunning = s.AzInstalled && running.Contains("AutoZoom");
            s.AzEnabled = Az.Enabled;
            s.SmInstalled = Sm.Installed;
            s.SmEnabled = Sm.Enabled;
            s.FgInstalled = Fg.Installed;
            s.FgRunning = s.FgInstalled && running.Contains("FocusGuard");
            s.FgEnabled = Fg.Enabled;
            s.SmxInstalled = Smx.Installed;
            s.SmxRunning = s.SmxInstalled && running.Contains("SoundMixer");
            s.SmxEnabled = Smx.Enabled;
            if (s.SmxRunning) s.SmxStatus = Ini.Read(P.SmxStatus);
            s.MicMuted = s.SmxRunning && Ini.Bool(s.SmxStatus, "MicMuted", false);
            s.WtInstalled = Wt.Installed;
            s.WtRunning = s.WtInstalled && running.Contains("WindowTabs");
            s.WtEnabled = Wt.Enabled;
            s.GmInstalled = Gm.Installed;
            s.GmRunning = s.GmInstalled && running.Contains("GameMode");
            s.GmEnabled = Gm.Enabled;
            if (s.GmRunning) s.GmStatus = Ini.Read(P.GmStatus);
            s.Status = s.LeanRunning ? Ini.Read(P.LeanStatus) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            State = s;

            // Leanback Mode rewrites its settings file when it starts (or when you edit it by hand): reload.
            // A tool that was just installed has brand-new files; if reading one fails, the tiles must still update.
            try
            {
                var ls = Stamp(P.LeanSettings);
                if (ls != leanStamp)
                {
                    leanStamp = ls;
                    vm.Lean.LoadSettings();
                    if (s.LeanRunning && Ini.Bool(Ini.Read(P.LeanSettings), "ShowTrayIcon", true)) Leanback.ShowOwnIcon(false);
                }
                var ms = Stamp(P.MtjSettings);
                if (ms != mtjStamp) { mtjStamp = ms; vm.Mtj.Load(); }
                var zs = Stamp(P.AzSettings);
                if (zs != azStamp) { azStamp = zs; vm.Az.Flush(); vm.Az.Load(); }
                var ss = Stamp(P.SmSettings);
                if (ss != smStamp) { smStamp = ss; vm.Sm.Flush(); vm.Sm.Load(); }
                var fs = Stamp(P.FgSettings);
                if (fs != fgStamp) { fgStamp = fs; vm.Focus.Flush(); vm.Focus.Load(); fgRecentStamp = Stamp(P.FgRecent); }
                var fr = Stamp(P.FgRecent);
                if (fr != fgRecentStamp) { fgRecentStamp = fr; vm.Focus.LoadRecent(); }
                var fss = Stamp(P.FgSession);
                if (fss != fgSessionStamp) { fgSessionStamp = fss; vm.Focus.LoadSession(); }
                var fb = Stamp(P.FgBlocks);
                if (fb != fgBlocksStamp) { fgBlocksStamp = fb; vm.Focus.CountBlocks(); }
                var xs = Stamp(P.SmxSettings);
                if (xs != smxStamp) { smxStamp = xs; vm.Sound.Flush(); vm.Sound.Load(); }
                var ws = Stamp(P.WtSettings);
                if (ws != wtStamp) { wtStamp = ws; vm.WinTabs.Flush(); vm.WinTabs.Load(); }
                var wg = Stamp(P.WtGroups);
                if (wg != wtGroupsStamp) { wtGroupsStamp = wg; vm.WinTabs.LoadGroups(); }
                var wst = Stamp(P.WtStatus);
                if (wst != wtStatusStamp) { wtStatusStamp = wst; vm.WinTabs.LoadStatus(); }
                var gs = Stamp(P.GmSettings);
                var gms = Stamp(P.GmModes);
                if (gs != gmStamp || gms != gmModesStamp) { gmStamp = gs; gmModesStamp = gms; vm.Game.Flush(); vm.Game.Load(); }
            }
            catch (Exception ex) { Log.Write("refresh: " + ex.Message); }

            if (Paused && DateTime.Now >= PausedUntil) Resume();
            vm.Profiles.Check();

            // A locked focus session keeps Focus Guard running: if it was closed some other way, start it again.
            if (s.FgInstalled && !s.FgRunning && vm.Focus.Locked && DateTime.Now - lastFgKick > TimeSpan.FromSeconds(10))
            {
                lastFgKick = DateTime.Now;
                Log.Write("a locked focus session is running: starting Focus Guard again");
                if (!s.FgEnabled) Startup.SetRun(Fg.RunName, true);
                Procs.Background(Fg.Start, Refresh);
            }

            KeepToolsRunning(s, running);

            // The display scale can change while we run (Leanback mode does it): redraw the icons for the new size.
            if (tray != null && TrayIconSize() != lastTraySize) UpdateIcon();
            if (main != null && main.IsVisible) SetWindowIcons(main);

            Privacy.Poll();
            Defender.Poll(false);
            string key = s.Key() + Paused + IsAllOff + Privacy.Key() + Defender.Key() + vm.Focus.Active + vm.Focus.Locked + vm.Focus.Paused + vm.Focus.CurrentModeId;
            if (key == lastKey) return;
            lastKey = key;
            vm.Refresh();
            fvm.Refresh();
            if (s.Tv != lastTv) { lastTv = s.Tv; UpdateIcon(); DropPopups(); }
            if (tray != null)
                tray.Text = Paused ? "Oyster Toolkit (paused)" : s.LeanRunning ? "Oyster Toolkit: " + (s.Tv ? "Leanback mode" : "desktop mode") : "Oyster Toolkit";
        }

        // ---- keeping tools that are on running
        // A tool that is switched on but whose program has gone (it was ended from outside, or quit without a crash
        // report) used to stay gone until the next sign-in, while its tile said "On, starting". Now it's started again
        // once it has been missing for a while. Never while the toolkit or that tool is paused, while it's being
        // started or stopped, during an update, or while an installer is building it. At most three tries an hour, so
        // a tool that can't stay up isn't started over and over. Leanback isn't watched: starting it changes the display.

        static readonly string[][] Kept =
        {
            new[] { "soundmixer", "SoundMixer" }, new[] { "windowtabs", "WindowTabs" }, new[] { "focusguard", "FocusGuard" },
            new[] { "autozoom", "AutoZoom" }, new[] { "gamemode", "GameMode" }
        };
        public const int KeepAfterSec = 20, KeepTries = 3;
        readonly Dictionary<string, DateTime> missingSince = new Dictionary<string, DateTime>();
        readonly Dictionary<string, List<DateTime>> keepStarts = new Dictionary<string, List<DateTime>>();
        readonly HashSet<string> keepGaveUp = new HashSet<string>();
        DateTime lastCscLook = DateTime.MinValue;
        bool cscSeen;

        static string ExeFor(string id)
        {
            switch (id)
            {
                case "autozoom": return P.AzExe;
                case "focusguard": return P.FgExe;
                case "soundmixer": return P.SmxExe;
                case "windowtabs": return P.WtExe;
                case "gamemode": return P.GmExe;
            }
            return null;
        }

        static bool KeptInstalled(Snap s, string id)
        {
            switch (id)
            {
                case "autozoom": return s.AzInstalled;
                case "focusguard": return s.FgInstalled;
                case "soundmixer": return s.SmxInstalled;
                case "windowtabs": return s.WtInstalled;
                case "gamemode": return s.GmInstalled;
            }
            return false;
        }

        // Decides whether a tool that's on but not running should be started now. Kept apart from the clock and the
        // process list so the self-test can check it.
        public static bool ShouldRestart(bool installed, bool on, bool running, bool alwaysOn, bool paused, bool toolPaused,
            bool busy, bool updating, bool building, double missingSec, int recentTries)
        {
            if (!installed || running || busy || updating || building) return false;
            if (!alwaysOn && (!on || paused)) return false;
            if (toolPaused) return false;
            return missingSec >= KeepAfterSec && recentTries < KeepTries;
        }

        void KeepToolsRunning(Snap s, HashSet<string> names)
        {
            if (Demo) return;
            var now = DateTime.Now;
            bool updating = Updater.State == "updating" || !string.IsNullOrEmpty(Updater.InstallingId);
            // Installers build each tool with the C# compiler; starting the old copy then would lock the file it writes.
            if ((now - lastCscLook).TotalSeconds >= 5) { lastCscLook = now; cscSeen = names.Contains("csc"); }
            foreach (var k in Kept)
            {
                string id = k[0], name = k[1];
                bool installed = KeptInstalled(s, id), running = ToolRunning(id);
                if (!installed || running) { missingSince.Remove(id); if (running) keepGaveUp.Remove(id); continue; }
                DateTime since;
                if (!missingSince.TryGetValue(id, out since)) { missingSince[id] = since = now; continue; }
                string exe = ExeFor(id);
                bool building = cscSeen;
                try { building = building || (now - File.GetLastWriteTime(exe)).TotalSeconds < 60; } catch { }
                List<DateTime> tries;
                if (!keepStarts.TryGetValue(id, out tries)) keepStarts[id] = tries = new List<DateTime>();
                tries.RemoveAll(delegate(DateTime t) { return (now - t).TotalHours >= 1; });
                DateTime until;
                bool on = ToolEnabled(id), alwaysOn = id == "soundmixer";
                if (!ShouldRestart(installed, on, false, alwaysOn, Paused, ToolPausedUntil(id, out until), Procs.Busy(name), updating, building,
                    (now - since).TotalSeconds, tries.Count))
                {
                    if (on && !Paused && tries.Count >= KeepTries && keepGaveUp.Add(id))
                        Log.Write(name + " keeps stopping: started it " + KeepTries + " times in the last hour, leaving it off until it's turned on again or the toolkit restarts");
                    continue;
                }
                tries.Add(now);
                missingSince.Remove(id);
                Log.Write(name + " is on but stopped running (gone for " + (int)(now - since).TotalSeconds + " s): starting it again");
                var start = StartFor(id);
                if (start != null) Procs.Background(delegate { start(); }, Refresh);
            }
        }

        // ---- actions

        public void ToggleTv()
        {
            if (Paused) { Resume(); return; }
            if (!State.LeanInstalled) { ShowSettings("lean"); return; }
            if (!State.LeanRunning) { SetLeanback(true); return; }
            if (!Leanback.Toggle()) Log.Write("couldn't reach Leanback Mode to switch modes");
        }

        public void SetLeanback(bool on)
        {
            if (Paused) Resume();
            // After a first install the controller mouse is off too; it's part of Leanback, so it comes along.
            bool mouseToo = on && Welcome.Has("leanback") && State.AmxInstalled && !State.AmxEnabled;
            Startup.SetShortcut(Leanback.Shortcut, on);
            Log.Write("Leanback Mode turned " + (on ? "on" : "off"));
            if (mouseToo) SetMouse(true);
            Procs.Background(delegate { if (on) { Leanback.Start(); Thread.Sleep(150); } else Leanback.Exit(); }, Refresh);
            Refresh();
        }

        public void SetMouse(bool on)
        {
            if (Paused) Resume();
            Startup.SetShortcut(Amx.Shortcut, on);
            Log.Write("controller mouse turned " + (on ? "on" : "off"));
            Procs.Background(delegate { if (on) Amx.Start(); else Amx.Stop(); }, Refresh);
        }

        public void SetMtj(bool on)
        {
            if (Paused) Resume();
            Startup.SetRun(Mtj.RunName, on);
            Log.Write("Media Tab Jump turned " + (on ? "on" : "off"));
            Procs.Background(delegate { if (on) Mtj.Start(); else Mtj.Stop(); }, Refresh);
        }

        public void SetAz(bool on)
        {
            if (Paused) Resume();
            ClearToolPause("autozoom");
            Startup.SetRun(Az.RunName, on);
            Log.Write("AutoZoom turned " + (on ? "on" : "off"));
            Procs.Background(delegate { if (on) Az.Start(); else Az.Stop(); }, Refresh);
        }

        public void SetSm(bool on)
        {
            Startup.SetRun(Sm.RunName, on);
            Log.Write("Startup Minimizer turned " + (on ? "on" : "off"));
            // Off: apps it was opening later go back in Windows' own startup list. On: it holds them again.
            Procs.Background(delegate { if (on) Sm.Apply(); else Sm.Restore(); }, Refresh);
            Refresh();
        }

        public void SetFocusGuard(bool on)
        {
            if (!on && Fg.Locked)
            {
                Log.Write("Focus Guard stays on: a locked focus session is running");
                lastKey = null;
                Refresh();
                return;
            }
            if (Paused) Resume();
            ClearToolPause("focusguard");
            Startup.SetRun(Fg.RunName, on);
            Log.Write("Focus Guard turned " + (on ? "on" : "off"));
            Procs.Background(delegate { if (on) Fg.Start(); else Fg.Stop(); }, Refresh);
        }

        // Sound Mixer is always on: this only ever turns it on (it ignores "off").
        public void SetSoundMixer(bool on)
        {
            if (!on) { Log.Write("Sound Mixer stays on (it has no off switch)"); return; }
            Startup.SetRun(Smx.RunName, true);
            Log.Write("Sound Mixer turned on");
            Procs.Background(delegate { Smx.Start(); }, Refresh);
        }

        public void SetGameMode(bool on)
        {
            if (Paused) Resume();
            Startup.SetRun(Gm.RunName, on);
            Log.Write("Game Mode turned " + (on ? "on" : "off"));
            Procs.Background(delegate { if (on) Gm.Start(); else Gm.Stop(); }, Refresh);
        }

        // Turns one of Game Mode's modes on (starting Game Mode if it isn't running), or turns it off.
        public void GameModeOn(string mode)
        {
            if (!State.GmInstalled) return;
            if (Paused) Resume();
            vm.Game.Flush();
            Log.Write("Game Mode: " + mode + " on");
            Procs.Start(P.GmExe, "--on \"" + mode + "\"");
        }

        public void GameModeOff()
        {
            if (!State.GmRunning) return;
            Log.Write("Game Mode: off");
            Procs.Start(P.GmExe, "--off");
        }

        public void SetWindowTabs(bool on)
        {
            if (Paused) Resume();
            Startup.SetRun(Wt.RunName, on);
            Log.Write("Window Tabs turned " + (on ? "on" : "off"));
            Procs.Background(delegate { if (on) Wt.Start(); else Wt.Stop(); }, Refresh);
        }

        public void SetMicMuted(bool muted)
        {
            if (!State.SmxRunning) { if (State.SmxInstalled && !State.SmxEnabled) SetSoundMixer(true); return; }
            if (!Smx.Signal(muted ? "MicMute" : "MicUnmute")) Log.Write("couldn't reach Sound Mixer's microphone switch");
            Thread.Sleep(120);
            Refresh();
        }

        public void SetGlow(bool on)
        {
            SetGlowFile(on);
            if (on && State.MtjInstalled && !State.MtjEnabled) SetMtj(true); // the glow needs Media Tab Jump running
            Refresh();
        }

        // Only the glow's own switch (profiles turn Media Tab Jump on or off separately).
        public void SetGlowFile(bool on)
        {
            if (!Demo)
            {
                try
                {
                    if (on) { if (File.Exists(P.MtjGlowOff)) File.Delete(P.MtjGlowOff); }
                    else { Directory.CreateDirectory(P.MtjDir); File.WriteAllText(P.MtjGlowOff, "Hover glow turned off from Oyster Toolkit. Delete this file to turn it back on." + Environment.NewLine); }
                }
                catch (Exception ex) { Log.Write("couldn't change the hover glow: " + ex.Message); }
            }
        }

        // ---- turn everything off (stays off after a restart until you turn it back on)
        // Every tool that is on is turned off the same way its own switch does it (stopped, startup entry parked).
        // The list of what was on is kept in all-off.txt so "Turn everything back on" restores exactly that.

        static string AllOffFile { get { return Path.Combine(P.Data, "all-off.txt"); } }
        bool allOffSaved;

        public bool IsAllOff
        {
            get
            {
                if (!allOffSaved) return false;
                foreach (var t in vm.Tools) if (t.Installed && !t.AlwaysOn && t.GetOn()) return false;
                return !State.AmxEnabled;
            }
        }

        public void LoadAllOff() { allOffSaved = !Demo && File.Exists(AllOffFile); }

        public void TurnOffAll()
        {
            if (Paused) { Paused = false; pausedWhat.Clear(); } // pause and off are separate; off wins
            var ids = new List<string>();
            foreach (var t in vm.Tools)
                if (t.Installed && t.GetOn() && t.SetOn != null) { ids.Add(t.Id); t.SetOn(false); }
            if (State.AmxInstalled && State.AmxEnabled) { ids.Add("mouse"); SetMouse(false); }
            if (!Demo)
            {
                try
                {
                    Directory.CreateDirectory(P.Data);
                    if (ids.Count > 0 || !File.Exists(AllOffFile)) File.WriteAllText(AllOffFile, string.Join("\n", ids.ToArray()));
                }
                catch (Exception ex) { Log.Write("couldn't save the turned-off list: " + ex.Message); }
            }
            allOffSaved = true;
            Log.Write("turned off all tools: " + string.Join(", ", ids.ToArray()));
            lastKey = null;
            Refresh();
        }

        public void TurnOnAll()
        {
            var ids = new List<string>();
            try { if (!Demo && File.Exists(AllOffFile)) ids.AddRange(File.ReadAllLines(AllOffFile)); } catch { }
            allOffSaved = false;
            foreach (var id in ids)
            {
                if (id == "mouse") { SetMouse(true); continue; }
                foreach (var t in vm.Tools)
                    if (t.Id == id && t.Installed && t.SetOn != null) t.SetOn(true);
            }
            try { if (!Demo && File.Exists(AllOffFile)) File.Delete(AllOffFile); } catch { }
            Log.Write("turned everything back on");
            lastKey = null;
            Refresh();
        }

        public void ToggleAllOff() { if (IsAllOff) TurnOnAll(); else TurnOffAll(); }

        // Stops what's running for an hour (startup entries stay as they are). Comes back on its own.
        public void PauseAll()
        {
            if (Paused) return;
            Paused = true;
            PausedUntil = DateTime.Now.AddHours(1);
            pausedWhat.Clear();
            var s = State;
            if (s.LeanRunning) pausedWhat.Add("lean");
            if (s.AmxRunning) pausedWhat.Add("amx");
            if (s.MtjRunning) pausedWhat.Add("mtj");
            if (s.AzRunning) pausedWhat.Add("az");
            if (s.FgRunning && !vm.Focus.Locked) pausedWhat.Add("fg");
            // Sound Mixer keeps running through a pause: it is always on.
            if (s.WtRunning) pausedWhat.Add("wt");
            if (s.GmRunning) pausedWhat.Add("gm");
            Log.Write("paused everything until " + PausedUntil.ToString("HH:mm", CultureInfo.InvariantCulture));
            var what = new List<string>(pausedWhat);
            Procs.Background(delegate
            {
                if (what.Contains("lean")) Leanback.Exit(); // back to desktop mode first
                if (what.Contains("amx")) Amx.Stop();
                if (what.Contains("mtj")) Mtj.Stop();
                if (what.Contains("az")) Az.Stop();
                if (what.Contains("fg")) Fg.Stop();
                if (what.Contains("wt")) Wt.Stop();
                if (what.Contains("gm")) Gm.Stop();
            }, Refresh);
            lastKey = null;
            UpdateIcon();
            Refresh();
        }

        public void Resume()
        {
            if (!Paused) return;
            Paused = false;
            Log.Write("resumed");
            var what = new List<string>(pausedWhat);
            pausedWhat.Clear();
            Procs.Background(delegate
            {
                if (what.Contains("amx")) Amx.Start();
                if (what.Contains("lean")) Leanback.Start();
                if (what.Contains("mtj")) Mtj.Start();
                if (what.Contains("az")) Az.Start();
                if (what.Contains("fg")) Fg.Start();
                if (what.Contains("smx")) Smx.Start();
                if (what.Contains("wt")) Wt.Start();
                if (what.Contains("gm")) Gm.Start();
            }, Refresh);
            lastKey = null;
            UpdateIcon();
            Refresh();
        }

        public void Quit()
        {
            Log.Write("quit");
            try { vm.Lean.Flush(); vm.Mtj.Flush(); vm.Az.Flush(); vm.Sm.Flush(); vm.Focus.Flush(); vm.Sound.Flush(); vm.WinTabs.Flush(); vm.Game.Flush(); } catch { }
            if (Paused) Resume(); // never leave tools stopped behind
            Leanback.ShowOwnIcon(true); // Leanback Mode shows its own icon again while the toolkit is closed
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            Application.Current.Shutdown();
        }

        // ---- right-click a circle in the panel: what that tool can do, like Windows' Quick Settings tiles.
        // The menu is the same native Windows 11 menu as the tray icon's.

        WF.ContextMenuStrip tileMenu;
        WF.ToolStripMenuItem tileUpdateItem;
        Action tileUpdateShow;
        string appBehind; // the app you were in when the panel opened (for AutoZoom's "Add")
        public bool TileMenuOpen { get { return tileMenu != null && tileMenu.Visible; } }

        public void ShowTileMenu(Tile t, SD.Point at)
        {
            if (t == null || t.IsMore) return;
            BuildTileMenu(t);
            ModernMenuRenderer.ShowFitted(tileMenu, at);
        }

        // The self-test's look at each menu: its rows, in order ("-" for a line, "[x]" for a checked row).
        public string TileMenuText(Tile t)
        {
            if (appBehind == null) appBehind = AppBehind.Find();
            BuildTileMenu(t);
            var parts = new List<string>();
            foreach (WF.ToolStripItem it in tileMenu.Items)
            {
                var mi = it as WF.ToolStripMenuItem;
                if (mi == null) { parts.Add("-"); continue; }
                string row = (mi.Checked ? "[x] " : "") + mi.Text;
                if (mi.HasDropDownItems)
                {
                    var subs = new List<string>();
                    foreach (WF.ToolStripItem si in mi.DropDownItems) subs.Add(((si is WF.ToolStripMenuItem && ((WF.ToolStripMenuItem)si).Checked) ? "[x] " : "") + si.Text);
                    row += " > (" + string.Join(", ", subs) + ")";
                }
                parts.Add(row);
            }
            return string.Join(" | ", parts);
        }

        void BuildTileMenu(Tile t)
        {
            if (tileMenu == null)
            {
                tileMenu = new WF.ContextMenuStrip();
                tileUpdateItem = UpdateRow(tileMenu, out tileUpdateShow);
                ModernMenuRenderer.Style(tileMenu, true);
                tileMenu.Closed += delegate(object s, WF.ToolStripDropDownClosedEventArgs e)
                {
                    // Back to the panel after a pick; a click on another app closes the panel too.
                    if (flyout == null || !flyout.IsVisible || flyout.IsActive) return;
                    if (e.CloseReason == WF.ToolStripDropDownCloseReason.AppFocusChange) HideFlyout();
                    else flyout.Activate();
                };
            }
            if (tileMenu.Visible) tileMenu.Close();
            var old = new List<WF.ToolStripItem>();
            foreach (WF.ToolStripItem it in tileMenu.Items) if (it != tileUpdateItem) old.Add(it);
            tileMenu.Items.Clear();
            foreach (var it in old) it.Dispose();
            Fx.Off = !Theme.Motion;
            ModernMenuRenderer.Motion = Theme.Motion;
            FillTileMenu(t);
            tileUpdateShow();
        }

        static WF.ToolStripMenuItem Row(string text, string glyph, Action click)
        {
            var i = new WF.ToolStripMenuItem(text, null, delegate { click(); });
            if (glyph != null) i.Tag = glyph;
            return i;
        }

        WF.ToolStripMenuItem Sub(string text, string glyph)
        {
            var i = new WF.ToolStripMenuItem(text) { Tag = glyph };
            ModernMenuRenderer.Style(i.DropDown, false);
            return i;
        }

        void FillTileMenu(Tile t)
        {
            var m = tileMenu.Items;
            var s = State;
            string id = t.Id;
            string time = "t";
            DateTime until;
            switch (id)
            {
                case "leanback":
                    if (s.LeanEnabled && s.LeanRunning && !Paused)
                        m.Add(Row(s.Tv ? "Back to desktop" : "Switch to Leanback mode", "\uE8AB", ToggleTv));
                    if (s.AmxInstalled)
                    {
                        var mouse = Row("Controller mouse", "\uE962", delegate { SetMouse(!State.AmxEnabled); });
                        mouse.Checked = s.AmxEnabled;
                        m.Add(mouse);
                        m.Add(Row("Open AntiMicroX", "\uE8A7", delegate { Procs.Start(Amx.Exe, "--profile \"" + Amx.Profile + "\""); }));
                    }
                    break;

                case "soundmixer":
                    if (s.SmxRunning && !Paused)
                    {
                        if (vm.Sound.Outputs.Count > 0)
                        {
                            var outs = Sub("Output", "\uE7F5");
                            foreach (var o in vm.Sound.Outputs)
                            {
                                var so = o;
                                var item = Row(so.Detail.Length > 0 ? so.Name + " (" + so.Detail + ")" : so.Name, null, delegate { so.Use.Execute(null); });
                                item.Checked = so.IsDefault;
                                outs.DropDownItems.Add(item);
                            }
                            m.Add(outs);
                        }
                        bool muted = Ini.Bool(s.SmxStatus, "Muted", false);
                        m.Add(Row(muted ? "Unmute all sound" : "Mute all sound", muted ? "\uE767" : "\uE74F", MuteKey));
                        m.Add(Row("Open the mixer", "\uE9E9", Smx.Open));
                    }
                    m.Add(Row("Windows sound settings", "\uE8A7", delegate { Procs.Open("ms-settings:sound"); }));
                    break;

                case "mic":
                    if (s.SmxEnabled && s.SmxRunning && !Paused)
                        m.Add(Row(s.MicMuted ? "Unmute microphone" : "Mute microphone", s.MicMuted ? "\uE720" : "\uEC54", delegate { SetMicMuted(!State.MicMuted); }));
                    var lockRow = Row("Lock mic level", "\uE72E", delegate { vm.Sound.MicLock = !vm.Sound.MicLock; vm.Sound.Flush(); });
                    lockRow.Checked = vm.Sound.MicLock;
                    m.Add(lockRow);
                    m.Add(Row("Microphone history", "\uE81C", delegate { ShowSettings("mic"); }));
                    m.Add(Row("Windows sound settings", "\uE8A7", delegate { Procs.Open("ms-settings:sound"); }));
                    break;

                case "windowtabs":
                    if (s.WtRunning && !Paused)
                        m.Add(Row("Ungroup all windows", "\uE8E6", delegate { vm.WinTabs.UngroupAll.Execute(null); }));
                    var groups = Row("Group taskbar buttons", "\uE902", delegate { vm.WinTabs.TaskbarGroups = !vm.WinTabs.TaskbarGroups; vm.WinTabs.Flush(); });
                    groups.Checked = vm.WinTabs.TaskbarGroups;
                    m.Add(groups);
                    break;

                case "autozoom":
                    if (appBehind != null)
                    {
                        string proc = appBehind, name = AzVm.FriendlyName(appBehind);
                        if (vm.Az.Has(proc)) m.Add(Row("Change " + name + "'s zoom", "\uE71E", delegate { ShowSettings("az"); }));
                        else m.Add(Row("Add " + name + " to AutoZoom", "\uE710", delegate { vm.Az.AddRunning(proc); vm.Az.Flush(); }));
                    }
                    if (ToolPausedUntil(id, out until)) m.Add(Row("Paused until " + until.ToString(time, CultureInfo.CurrentCulture) + ", resume now", "\uE768", delegate { ResumeTool("autozoom"); }));
                    else if (s.AzEnabled && s.AzRunning && !Paused) m.Add(Row("Pause for 1 hour", "\uE769", delegate { PauseTool("autozoom", 60); }));
                    break;

                case "focusguard":
                    var focus = vm.Focus;
                    if (focus.Locked)
                    {
                        var lockRowFg = Row(focus.LockText, "\uE72E", delegate { ShowSettings("focus"); });
                        m.Add(lockRowFg);
                        break;
                    }
                    if (focus.Active)
                    {
                        if (focus.CanSkip) m.Add(Row(focus.SkipText, "\uE893", delegate { focus.SkipPhase(); }));
                        m.Add(Row(focus.Paused ? "Resume focus session" : "Pause focus session", focus.Paused ? "\uE768" : "\uE769", delegate { focus.PauseSession(); }));
                        m.Add(Row("End focus session", "\uE71A", delegate { focus.StopSession(); }));
                    }
                    else if (s.FgInstalled)
                    {
                        foreach (var kv in focus.ModeMenu)
                        {
                            string modeId = kv.Key;
                            var item = Row(kv.Key == "off" ? "Focus mode off" : kv.Value, null, delegate { focus.SetMode(modeId); });
                            item.Checked = focus.CurrentModeId == modeId && (s.FgEnabled || modeId == "off");
                            m.Add(item);
                        }
                        m.Add(new WF.ToolStripSeparator());
                        string plan = focus.Pomodoro ? "Start a Pomodoro" : "Start a focus timer";
                        if (focus.LockSession) m.Add(Row("Start a locked session, until " + DateTime.Now.AddMinutes(focus.PlannedMinutesPublic).ToString(time, CultureInfo.CurrentCulture), "\uE72E", delegate { focus.StartSession(true); }));
                        else m.Add(Row(plan, "\uE916", delegate { focus.StartSession(false); }));
                    }
                    if (ToolPausedUntil(id, out until)) m.Add(Row("Paused until " + until.ToString(time, CultureInfo.CurrentCulture) + ", resume now", "\uE768", delegate { ResumeTool("focusguard"); }));
                    else if (s.FgEnabled && s.FgRunning && !Paused && !focus.Active)
                    {
                        m.Add(Row("Pause for 15 minutes", "\uE769", delegate { PauseTool("focusguard", 15); }));
                        m.Add(Row("Pause for 1 hour", "\uE769", delegate { PauseTool("focusguard", 60); }));
                    }
                    break;

                case "location":
                case "camera":
                    var perm = Privacy.Find(id == "camera" ? "webcam" : id);
                    string what = id == "camera" ? "camera" : "location";
                    if (perm.DeviceOff) m.Add(Row("Turn on " + what + " for this PC", id == "camera" ? "\uE722" : "\uE81D", delegate { Privacy.Switch(perm.Key, true); }));
                    else m.Add(Row(perm.Allowed ? "Turn off " + what + " for all apps" : "Let apps use your " + what, id == "camera" ? "\uE722" : "\uE81D", delegate { Privacy.Set(perm.Key, !perm.Allowed); }));
                    m.Add(Row("Windows " + (id == "camera" ? "camera" : "location") + " settings", "\uE8A7", delegate { Procs.Open("ms-settings:" + perm.Uri); }));
                    break;

                case "defender":
                    FillDefenderMenu(m);
                    break;

                case "gamemode":
                    bool gmOk = s.GmEnabled && !Paused;
                    foreach (var row in vm.Game.Rows)
                    {
                        var r = row;
                        var item = Row(r.Name, null, delegate { if (r.IsActive) GameModeOff(); else GameModeOn(r.Name); });
                        item.Checked = r.IsActive;
                        item.Enabled = gmOk;
                        m.Add(item);
                    }
                    break;
            }

            if (m.Count > 0) m.Add(new WF.ToolStripSeparator());
            string page = FlyoutVm.PageFor(id);
            bool own = id == "mic" || id == "location" || id == "camera" || id == "defender"; // not tools: nothing to turn off or restart
            m.Add(Row(id == "mic" ? "Microphone settings" : id == "gamemode" ? "Edit modes" : own ? "Privacy and security settings" : "Go to settings", "\uE713", delegate { ShowSettings(page); }));
            if (!own)
            {
                bool on = ToolEnabled(id);
                var onOff = Row(on ? "Turn off " + t.BaseLabel : "Turn on " + t.BaseLabel, "\uE7E8", delegate { SetTool(id, !ToolEnabled(id)); });
                if (id == "focusguard" && on && vm.Focus.Locked) onOff.Enabled = false;   // a locked session keeps it on
                m.Add(onOff);
                if (on && ToolRunning(id) && !Paused) m.Add(Row("Restart " + t.BaseLabel, "\uE72C", delegate { RestartTool(id); }));
            }
            m.Add(new WF.ToolStripSeparator());
            m.Add(Row("Remove from panel", "\uE77A", delegate { fvm.RemoveFromPanel(t); }));
            m.Add(tileUpdateItem);
        }

        // The Defender circle's menu: Windows Security, where every Defender setting is.
        void FillDefenderMenu(WF.ToolStripItemCollection m)
        {
            m.Add(Row("Open Windows Security", "\uE83D", delegate { Procs.Open(Defender.SecurityPage); }));
        }

        // A click on the Defender circle opens Windows Security at Virus & threat protection settings.
        public void DefenderPress()
        {
            Procs.Open(Defender.SecurityPage);
            Defender.Poll(true);
        }

        // A Windows notification from the toolkit; a click on it does "click" (if any).
        Action balloonClick;
        void ShowNotice(string title, string text, Action click)
        {
            if (tray == null || Demo) return;
            balloonClick = click;
            tray.ShowBalloonTip(8000, title, text, WF.ToolTipIcon.None);
        }

        // Windows' own mute key: mutes (or unmutes) the speakers every app plays through, with Windows' volume pop-up.
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        void MuteKey()
        {
            if (Demo) return;
            keybd_event(0xAD, 0, 0, UIntPtr.Zero);
            keybd_event(0xAD, 0, 2, UIntPtr.Zero);
            Procs.Background(delegate { Thread.Sleep(400); }, Refresh);
        }

        bool ToolEnabled(string id)
        {
            var s = State;
            switch (id)
            {
                case "leanback": return s.LeanEnabled;
                case "autozoom": return s.AzEnabled;
                case "focusguard": return s.FgEnabled;
                case "soundmixer": return s.SmxEnabled;
                case "windowtabs": return s.WtEnabled;
                case "gamemode": return s.GmEnabled;
            }
            return false;
        }

        bool ToolRunning(string id)
        {
            var s = State;
            switch (id)
            {
                case "leanback": return s.LeanRunning;
                case "autozoom": return s.AzRunning;
                case "focusguard": return s.FgRunning;
                case "soundmixer": return s.SmxRunning;
                case "windowtabs": return s.WtRunning;
                case "gamemode": return s.GmRunning;
            }
            return false;
        }

        void SetTool(string id, bool on)
        {
            switch (id)
            {
                case "leanback": SetLeanback(on); break;
                case "autozoom": SetAz(on); break;
                case "focusguard": SetFocusGuard(on); break;
                case "soundmixer": SetSoundMixer(on); break;
                case "windowtabs": SetWindowTabs(on); break;
                case "gamemode": SetGameMode(on); break;
            }
        }

        static Action StopFor(string id)
        {
            switch (id)
            {
                case "leanback": return Leanback.Exit;
                case "autozoom": return Az.Stop;
                case "focusguard": return Fg.Stop;
                case "soundmixer": return Smx.Stop;
                case "windowtabs": return Wt.Stop;
                case "gamemode": return Gm.Stop;
            }
            return null;
        }

        static Action StartFor(string id)
        {
            switch (id)
            {
                case "leanback": return Leanback.Start;
                case "autozoom": return Az.Start;
                case "focusguard": return Fg.Start;
                case "soundmixer": return Smx.Start;
                case "windowtabs": return Wt.Start;
                case "gamemode": return Gm.Start;
            }
            return null;
        }

        // Stops the tool and starts it again. Each tool's own lock keeps a quick second click from overlapping.
        public void RestartTool(string id)
        {
            var stop = StopFor(id);
            var start = StartFor(id);
            if (stop == null || start == null) return;
            Log.Write("restarting " + id);
            Procs.Background(delegate { stop(); Thread.Sleep(250); start(); }, Refresh);
            Refresh();
        }

        // ---- pausing one tool for a while (AutoZoom, Focus Guard). Its startup entry stays on; the time is kept
        // in settings.ini (ToolPause=id@yyyy-MM-ddTHH:mm:ss;...) so a restart of the toolkit keeps it paused.

        readonly Dictionary<string, DateTime> toolPauses = new Dictionary<string, DateTime>();
        DispatcherTimer toolPauseTimer;

        public bool ToolPausedUntil(string id, out DateTime until)
        {
            return toolPauses.TryGetValue(id, out until) && until > DateTime.Now;
        }

        public void PauseTool(string id, int minutes)
        {
            var stop = StopFor(id);
            if (stop == null) return;
            if (id == "focusguard" && Fg.Locked) return;
            toolPauses[id] = DateTime.Now.AddMinutes(minutes);
            Log.Write(id + " paused until " + toolPauses[id].ToString("HH:mm", CultureInfo.InvariantCulture));
            SaveToolPauses();
            WatchToolPauses();
            Procs.Background(delegate { stop(); }, Refresh);
            Refresh();
        }

        public void ResumeTool(string id)
        {
            if (!toolPauses.Remove(id)) return;
            Log.Write(id + " resumed");
            SaveToolPauses();
            if (!ToolEnabled(id)) { Refresh(); return; }
            if (Paused)
            {
                // The whole toolkit is paused: it comes back with everything else.
                string key = id == "autozoom" ? "az" : id == "focusguard" ? "fg" : null;
                if (key != null && !pausedWhat.Contains(key)) pausedWhat.Add(key);
                Refresh();
                return;
            }
            var start = StartFor(id);
            if (start != null) Procs.Background(delegate { start(); }, Refresh);
            Refresh();
        }

        // Turning a tool on by hand ends its pause.
        void ClearToolPause(string id)
        {
            if (toolPauses.Remove(id)) SaveToolPauses();
        }

        void SaveToolPauses()
        {
            if (Demo) return;
            var parts = new List<string>();
            foreach (var kv in toolPauses) parts.Add(kv.Key + "@" + kv.Value.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture));
            Ini.Update(P.Settings, Ini.Pairs("ToolPause", string.Join(";", parts)));
        }

        void LoadToolPauses()
        {
            if (Demo) return;
            foreach (var part in Ini.Get(Ini.Read(P.Settings), "ToolPause", "").Split(';'))
            {
                int at = part.IndexOf('@');
                if (at <= 0) continue;
                DateTime when;
                if (!DateTime.TryParseExact(part.Substring(at + 1), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out when)) continue;
                string id = part.Substring(0, at);
                if (StopFor(id) == null) continue;
                toolPauses[id] = when;
                // Still paused: Windows may have started it at sign-in, so stop it again.
                if (when > DateTime.Now) { var stop = StopFor(id); Procs.Background(delegate { stop(); }, Refresh); }
            }
            if (toolPauses.Count > 0) WatchToolPauses();
        }

        void WatchToolPauses()
        {
            if (toolPauseTimer == null)
            {
                toolPauseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                toolPauseTimer.Tick += delegate { ResumeDue(); if (toolPauses.Count == 0) toolPauseTimer.Stop(); };
            }
            toolPauseTimer.Start();
            // Once now too, so a pause that ran out while the toolkit was closed ends straight away.
            Application.Current.Dispatcher.BeginInvoke(new Action(ResumeDue));
        }

        void ResumeDue()
        {
            var due = new List<string>();
            foreach (var kv in toolPauses) if (kv.Value <= DateTime.Now) due.Add(kv.Key);
            foreach (var id in due) ResumeTool(id);
        }

        // ---- windows

        public Window BuildMain()
        {
            var w = (Window)Ui.LoadXaml("MainWindow.xaml");
            w.DataContext = vm;
            w.SourceInitialized += delegate { Theme.Dress(w); SetWindowIcons(w); };
            Ui.AnimatePages(w, vm);
            WireThanks(w);
            HeroFade.Bind(w.FindName("FocusHero") as Border, "HeroBrush");
            Responsive.Wire(w);
            // Sound Mixer's page: the microphone section folds open and closed.
            var micFold = w.FindName("MicFold") as FrameworkElement;
            var micChevron = w.FindName("MicChevron") as RotateTransform;
            bool micShown = false;
            if (micFold != null)
                vm.Sound.PropertyChanged += delegate
                {
                    if (vm.Sound.MicOpen == micShown) return;
                    micShown = vm.Sound.MicOpen;
                    Ui.Fold(w, micFold, micShown, micChevron, delegate { return micShown; });
                };
            w.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                Key k = e.Key == Key.System ? e.SystemKey : e.Key;
                if (vm.Sound.OfferKey(k, Keyboard.Modifiers)) { e.Handled = true; return; }
                if (vm.Game.OfferKey(k, Keyboard.Modifiers)) { e.Handled = true; return; }
                if (vm.Lean.OfferKey(k, Keyboard.Modifiers)) e.Handled = true;
            };
            w.IsVisibleChanged += delegate
            {
                if (w.IsVisible) return;
                string scrolled = SmoothScroll.Report();
                if (scrolled != null) Log.Write(scrolled + (RenderOptions.ProcessRenderMode == System.Windows.Interop.RenderMode.SoftwareOnly ? ", CPU drawing" : ", graphics card"));
                GpuDrawing.Closed();
            };
            w.Closing += delegate(object s, CancelEventArgs e)
            {
                vm.Lean.Capturing = false;
                vm.Lean.StopRecording();
                vm.Lean.Flush();
                vm.Mtj.Flush();
                vm.Az.Flush();
                vm.Sm.Flush();
                vm.Sound.RecordingKey = null;
                vm.Sound.Flush();
                if (!Demo) { e.Cancel = true; w.Hide(); }
            };
            return w;
        }

        // Self-test: the settings window ShowSettings opens, made ahead so the test can place it, and let go after.
        public Window SettingsWindow { get { if (main == null) main = BuildMain(); return main; } }
        public void DropSettingsWindow() { if (main != null) { main.Close(); main = null; } }

        // Every way into the settings window comes through here (the tray menu's Open Oyster Toolkit, the panel's
        // gear, a second start of the app, Help, a tool's page), so they all open it the same way: see FirstFrame.
        public void ShowSettings(string page)
        {
            HideFlyout();
            if (main == null) main = BuildMain();
            if (page == "mic") { page = "sound"; vm.Sound.MicOpen = true; } // Mic Mute's page moved into Sound Mixer's
            if (page == "leanback") page = "lean";
            bool toQuickMenu = page == "quickmenu"; // Y in Leanback Mode's quick menu: its editor on Leanback's page
            if (toQuickMenu) page = "lean";
            if (page != null) vm.Page = page;
            if (vm.Page == "privacy") { Privacy.Poll(); Defender.Poll(true); }
            Refresh();
            bool swapped = GpuDrawing.Open(main);
            if (main.IsVisible) main.Show();
            else FirstFrame.Show(main, swapped);
            if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
            WtShowTab(main);
            main.Activate();
            if (toQuickMenu)
                main.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                {
                    var card = main.FindName("QuickMenuCard") as FrameworkElement;
                    if (card != null && card.IsVisible) card.BringIntoView();
                }));
            MaybeThank();
        }

        // The window may be a tab in a Window Tabs group, hidden behind the tab in front. WPF still thinks it's
        // showing, so Show() does nothing: ask Window Tabs to switch its group to it.
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowW(string cls, string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, ref CopyData l, uint flags, uint timeout, out IntPtr result);
        [StructLayout(LayoutKind.Sequential)] struct CopyData { public IntPtr Data; public int Size; public IntPtr Ptr; }

        static void WtShowTab(Window w)
        {
            try
            {
                IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                if (h == IntPtr.Zero || IsWindowVisible(h)) return;
                IntPtr host = FindWindowW(null, "WindowTabs.Host.5c1e");
                if (host == IntPtr.Zero) return;
                AllowSetForegroundWindow(-1);
                string cmd = "show\t" + h.ToInt64().ToString(CultureInfo.InvariantCulture);
                IntPtr text = Marshal.StringToHGlobalUni(cmd);
                try
                {
                    var cds = new CopyData { Size = (cmd.Length + 1) * 2, Ptr = text };
                    IntPtr r;
                    SendMessageTimeout(host, 0x004A, IntPtr.Zero, ref cds, 2, 1500, out r);
                }
                finally { Marshal.FreeHGlobal(text); }
            }
            catch { }
        }

        // ---- the occasional thank-you card (see Thanks)

        bool thanksUp;

        void WireThanks(Window w)
        {
            var star = w.FindName("ThanksStar") as Button;
            var kofi = w.FindName("ThanksKofi") as Button;
            var later = w.FindName("ThanksLater") as Button;
            if (star != null) star.Click += delegate { Thanks.Done(); Procs.Open(Program.Repo); ShowThanks(false); };
            if (kofi != null) kofi.Click += delegate { Thanks.Done(); Procs.Open(Program.Kofi); ShowThanks(false); };
            if (later != null) later.Click += delegate { ShowThanks(false); };
        }

        // Called each time the settings window is opened; shows the card only when it's due, a moment
        // after the window has settled so it doesn't arrive in the same instant.
        void MaybeThank()
        {
            if (thanksUp || main == null || !Thanks.Due) return;
            thanksUp = true;
            Thanks.Shown();
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            wait.Tick += delegate
            {
                wait.Stop();
                if (thanksUp && main != null && main.IsVisible) ShowThanks(true);
                else thanksUp = false;
            };
            wait.Start();
        }

        // Fades in with a slight rise, and out sinking back, like the rest of the toolkit's popups.
        void ShowThanks(bool show)
        {
            var card = main == null ? null : main.FindName("ThanksCard") as FrameworkElement;
            if (card == null) return;
            thanksUp = show;
            var move = card.RenderTransform as TranslateTransform;
            if (move == null) { move = new TranslateTransform(); card.RenderTransform = move; }
            if (!Theme.Animate || !main.IsVisible)
            {
                card.BeginAnimation(UIElement.OpacityProperty, null);
                move.BeginAnimation(TranslateTransform.YProperty, null);
                card.Opacity = 1;
                move.Y = 0;
                card.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                return;
            }
            var ease = new CubicEase();
            ease.EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn;
            if (show)
            {
                card.Opacity = 0;
                card.Visibility = Visibility.Visible;
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
                card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                return;
            }
            if (card.Visibility != Visibility.Visible) return;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
            fade.Completed += delegate
            {
                if (thanksUp) return; // shown again meanwhile
                card.Visibility = Visibility.Collapsed;
                card.BeginAnimation(UIElement.OpacityProperty, null);
                move.BeginAnimation(TranslateTransform.YProperty, null);
                card.Opacity = 1;
                move.Y = 0;
            };
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            card.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        public Window BuildFlyout()
        {
            var w = (Window)Ui.LoadXaml("Flyout.xaml");
            w.DataContext = fvm;
            w.Deactivated += delegate { if (!TileMenuOpen) HideFlyout(); };
            // Keeps the edge next to the taskbar in place whenever the panel's size changes (see FlyoutPlace.Hook).
            w.SourceInitialized += delegate
            {
                var src = System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(w).Handle);
                if (src != null) src.AddHook(FlyoutPlace.Hook);
            };
            w.SizeChanged += delegate
            {
                w.Dispatcher.BeginInvoke(new Action(delegate { if (w.IsVisible) FlyoutPlace.Keep(w); }), System.Windows.Threading.DispatcherPriority.Loaded);
            };
            w.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                // The menu key, or Shift+F10, on a circle opens its right-click menu.
                if (e.Key == Key.Apps || (e.SystemKey == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))
                {
                    var fe = Keyboard.FocusedElement as FrameworkElement;
                    var tile = fe != null ? fe.DataContext as Tile : null;
                    if (tile != null && !tile.IsMore)
                    {
                        var pt = fe.PointToScreen(new Point(fe.ActualWidth / 2, fe.ActualHeight / 2));
                        ShowTileMenu(tile, new SD.Point((int)pt.X, (int)pt.Y));
                        e.Handled = true;
                    }
                    return;
                }
                if (e.Key != Key.Escape) return;
                if (fvm.MoreOpen) fvm.MoreOpen = false; else HideFlyout();
                e.Handled = true;
            };
            var grid = w.FindName("TileGrid") as ItemsControl;
            if (grid != null)
            {
                var drag = TileDrag.Attach(grid, fvm);
                var moreList = w.FindName("MoreList") as ItemsControl;
                if (moreList != null) drag.AttachList(moreList);
                // Right-click a circle for its menu. The menu opens where you clicked, in screen pixels.
                grid.PreviewMouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    var fe = e.OriginalSource as FrameworkElement;
                    var tile = fe != null ? fe.DataContext as Tile : null;
                    if (tile == null || tile.IsMore || TileDrag.Active) return;
                    e.Handled = true;
                    ShowTileMenu(tile, WF.Cursor.Position);
                };
            }

            // "N more": the list of tools that aren't installed slides in over the circles, and back out.
            var sheet = w.FindName("MoreSheet") as FrameworkElement;
            var home = w.FindName("Home") as FrameworkElement;
            var slide = w.FindName("MoreSlide") as TranslateTransform;
            if (sheet != null && home != null && slide != null)
                fvm.PropertyChanged += delegate(object s, PropertyChangedEventArgs e)
                {
                    if (e.PropertyName != "MoreOpen" && !string.IsNullOrEmpty(e.PropertyName)) return;
                    bool open = fvm.MoreOpen;
                    if (open == (sheet.Visibility == Visibility.Visible && sheet.IsHitTestVisible)) return;
                    ShowSheet(w, sheet, home, slide, open);
                };
            return w;
        }

        static void ShowSheet(Window w, FrameworkElement sheet, FrameworkElement home, TranslateTransform slide, bool open)
        {
            sheet.BeginAnimation(UIElement.OpacityProperty, null);
            home.BeginAnimation(UIElement.OpacityProperty, null);
            slide.BeginAnimation(TranslateTransform.XProperty, null);
            sheet.IsHitTestVisible = open;
            home.IsHitTestVisible = !open;
            if (!w.IsVisible || !Theme.Animate)
            {
                sheet.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                sheet.Opacity = 1; home.Opacity = open ? 0 : 1; slide.X = 0;
                return;
            }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var time = TimeSpan.FromMilliseconds(open ? 240 : 200);
            sheet.Visibility = Visibility.Visible;
            var fade = new DoubleAnimation(open ? 0 : 1, open ? 1 : 0, time) { EasingFunction = ease };
            if (!open) fade.Completed += delegate { if (!sheet.IsHitTestVisible) sheet.Visibility = Visibility.Collapsed; };
            sheet.BeginAnimation(UIElement.OpacityProperty, fade);
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(open ? 28 : 0, open ? 0 : 28, time) { EasingFunction = ease });
            home.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(open ? 0 : 1, time) { EasingFunction = ease });
        }

        bool flyoutClosing;

        void ToggleFlyout()
        {
            if (flyout != null && flyout.IsVisible && !flyoutClosing) { HideFlyout(); return; }
            if ((DateTime.Now - flyoutHidden).TotalMilliseconds < 300) return; // the click that just closed it
            appBehind = AppBehind.Find();
            if (flyout == null) flyout = BuildFlyout();
            fvm.MoreOpen = false; // always opens on the circles
            if (fvm.InPanel("defender")) Defender.Poll(true);
            Refresh();
            fvm.Refresh();

            // Place it above the tray, next to the pointer (taskbar on any edge).
            // Everything here is worked out in the screen's own pixels, read fresh on every open, and the
            // window is moved in those same pixels. Mixing pixels with a separately measured DPI broke after
            // Leanback mode changed the display scaling and back: the two disagreed and the panel opened far
            // from the tray.
            flyout.Opacity = 0;
            FlyoutPlace.Forget();
            flyout.Left = -30000;
            flyout.Show();
            flyout.UpdateLayout();
            FlyoutPlace.Move(flyout);
            // It opens from a click on the tray icon, so no circle starts with the keyboard focus ring.
            FocusManager.SetFocusedElement(flyout, null);
            flyout.Activate();
            flyout.Focus();

            var panel = flyout.FindName("Panel") as FrameworkElement;
            var slide = panel != null ? panel.RenderTransform as TranslateTransform : null;
            flyoutClosing = false;
            if (Theme.Animate && slide != null)
            {
                var ease = new CubicEase();
                ease.EasingMode = EasingMode.EaseOut;
                var move = new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(180));
                move.EasingFunction = ease;
                slide.BeginAnimation(TranslateTransform.YProperty, move);
                flyout.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
            }
            else
            {
                flyout.BeginAnimation(UIElement.OpacityProperty, null);
                flyout.Opacity = 1;
            }
        }

        // Closes the panel and the right-click menu at once, without the usual animation (the screen just changed under them).
        void DropPopups()
        {
            if (trayMenu != null && trayMenu.Visible) trayMenu.Close();
            if (flyout == null || !flyout.IsVisible) return;
            flyoutHidden = DateTime.Now;
            flyoutClosing = false;
            flyout.BeginAnimation(UIElement.OpacityProperty, null);
            flyout.Opacity = 0;
            flyout.Hide();
            var panel = flyout.FindName("Panel") as FrameworkElement;
            var slide = panel != null ? panel.RenderTransform as TranslateTransform : null;
            if (slide != null) { slide.BeginAnimation(TranslateTransform.YProperty, null); slide.Y = 0; }
        }

        // Fades and sinks back toward the taskbar, the way it came, then hides.
        void HideFlyout()
        {
            if (flyout == null || !flyout.IsVisible || flyoutClosing) return;
            flyoutHidden = DateTime.Now;
            var panel = flyout.FindName("Panel") as FrameworkElement;
            var slide = panel != null ? panel.RenderTransform as TranslateTransform : null;
            if (!Theme.Animate || slide == null)
            {
                flyout.Hide();
                return;
            }
            flyoutClosing = true;
            var ease = new CubicEase();
            ease.EasingMode = EasingMode.EaseIn;
            var move = new DoubleAnimation(10, TimeSpan.FromMilliseconds(130));
            move.EasingFunction = ease;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130));
            fade.EasingFunction = ease;
            fade.Completed += delegate
            {
                if (!flyoutClosing) return; // opened again meanwhile
                flyoutClosing = false;
                flyout.Hide();
                flyout.BeginAnimation(UIElement.OpacityProperty, null);
                flyout.Opacity = 0;
                slide.BeginAnimation(TranslateTransform.YProperty, null);
                slide.Y = 0;
            };
            slide.BeginAnimation(TranslateTransform.YProperty, move);
            flyout.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        // ---- tray icon

        // The badge dot (PowerToys style) fades in and out: dotAlpha eases toward 0 or 1 and the icon is redrawn each step.
        double dotAlpha;
        string dotKind = "";
        DispatcherTimer dotTimer;

        void StepDot()
        {
            string kind = Updater.Attention;
            if (kind.Length > 0) dotKind = kind;
            double target = kind.Length > 0 ? 1 : 0;
            bool animate = Fx.On;
            if (!animate) dotAlpha = target;
            else dotAlpha += Math.Sign(target - dotAlpha) * Math.Min(Math.Abs(target - dotAlpha), 0.12);
            if (dotAlpha == target)
            {
                if (dotTimer != null) dotTimer.Stop();
                if (target == 0) dotKind = "";
            }
            else if (dotTimer == null)
            {
                dotTimer = new DispatcherTimer();
                dotTimer.Interval = TimeSpan.FromMilliseconds(30);
                dotTimer.Tick += delegate { Draw(); };
            }
            if (dotAlpha != target && !dotTimer.IsEnabled) dotTimer.Start();
        }

        public void UpdateIcon()
        {
            if (tray == null) return;
            StepDot();
            Draw();
        }

        void Draw()
        {
            if (tray == null) return;
            if (dotTimer != null && dotTimer.IsEnabled) StepDot();
            int size = TrayIconSize();
            lastTraySize = size;
            var bmp = DrawIcon(size, Theme.Icon, Paused ? Color.FromRgb(0x8A, 0x8A, 0x96) : Theme.Accent, State.Tv, Theme.TaskbarDark());
            if (dotAlpha > 0.01) DrawBadge(bmp, dotKind, dotAlpha);
            IntPtr h = bmp.GetHicon();
            var icon = SD.Icon.FromHandle(h);
            tray.Icon = icon;
            if (currentIcon != null) { DestroyIcon(currentIcon.Handle); currentIcon.Dispose(); }
            currentIcon = icon;
            bmp.Dispose();
        }

        // A small dot at the top right. It's drawn four times larger and scaled down, which keeps its edge
        // crisp at any icon size (16 px at 100%, 24 px at 150%, 32 px at 200%). A thin clear ring around it
        // separates it from the icon underneath. Orange when you can update, red when an update failed.
        static void DrawBadge(SD.Bitmap bmp, string kind, double alpha)
        {
            int size = bmp.Width, big = size * 4;
            using (var layer = new SD.Bitmap(big, big, SD.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = SD.Graphics.FromImage(layer))
                {
                    g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
                    g.Clear(SD.Color.Transparent);
                    float d = big * 0.44f, ring = big * 0.06f;
                    float x = big - d - ring * 0.4f, y = ring * 0.4f;
                    // Cut the ring out of the icon first.
                    using (var cut = new SD.Bitmap(big, big, SD.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (var cg = SD.Graphics.FromImage(cut))
                        {
                            cg.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
                            cg.Clear(SD.Color.Transparent);
                            using (var b = new SD.SolidBrush(SD.Color.Black)) cg.FillEllipse(b, x - ring, y - ring, d + 2 * ring, d + 2 * ring);
                        }
                        // Scale the cut mask down and erase it from the icon (scaled by alpha so the ring fades too).
                        using (var mask = new SD.Bitmap(size, size, SD.Imaging.PixelFormat.Format32bppArgb))
                        {
                            using (var mg = SD.Graphics.FromImage(mask))
                            {
                                mg.InterpolationMode = SD.Drawing2D.InterpolationMode.HighQualityBicubic;
                                mg.PixelOffsetMode = SD.Drawing2D.PixelOffsetMode.HighQuality;
                                mg.DrawImage(cut, 0, 0, size, size);
                            }
                            for (int yy = 0; yy < size; yy++)
                                for (int xx = 0; xx < size; xx++)
                                {
                                    double m = mask.GetPixel(xx, yy).A / 255.0 * alpha;
                                    if (m <= 0) continue;
                                    var c = bmp.GetPixel(xx, yy);
                                    bmp.SetPixel(xx, yy, SD.Color.FromArgb((int)Math.Round(c.A * (1 - m)), c.R, c.G, c.B));
                                }
                        }
                    }
                    var fill = kind == "failed" ? SD.Color.FromArgb(0xE5, 0x48, 0x4D) : SD.Color.FromArgb(0xFF, 0x8A, 0x1F);
                    using (var b = new SD.SolidBrush(fill)) g.FillEllipse(b, x, y, d, d);
                }
                using (var g = SD.Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = SD.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = SD.Drawing2D.PixelOffsetMode.HighQuality;
                    var attr = new SD.Imaging.ImageAttributes();
                    attr.SetColorMatrix(new SD.Imaging.ColorMatrix(new float[][] {
                        new float[] {1,0,0,0,0}, new float[] {0,1,0,0,0}, new float[] {0,0,1,0,0},
                        new float[] {0,0,0,(float)alpha,0}, new float[] {0,0,0,0,1} }));
                    g.DrawImage(layer, new SD.Rectangle(0, 0, size, size), 0, 0, big, big, SD.GraphicsUnit.Pixel, attr);
                }
            }
        }

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);

        // The app's own icon (taskbar, title bar, Start menu): the oyster from the toolkit's icon set
        // (OysterGlyphs, at the end of this file), the same mark as the website and the setup app.
        public static SD.Bitmap DrawAppIcon(int size)
        {
            return OysterGlyphs.Draw("oyster", size, null, false);
        }

        // A .ico with every size Windows asks for (PNG entries).
        public static int WriteAppIcon(string path)
        {
            OysterGlyphs.WriteIco(path, DrawAppIcon);
            return 0;
        }

        // ---- crisp icons at the real display scale

        // The app is DPI aware for the scale it started at, so once Leanback mode (or Windows) changes the scale,
        // SystemInformation still reports the old icon sizes and Windows stretches the icons it is given, which
        // blurs them. So ask the taskbar and the window's screen for their real scale, and draw every icon at
        // exactly the size Windows shows it.
        const int SmCxSmIcon = 49, WmSetIcon = 0x80;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr SendIconMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        static uint TaskbarDpi()
        {
            try
            {
                var bar = FindWindow("Shell_TrayWnd", null);
                if (bar != IntPtr.Zero) return GetDpiForWindow(bar);
            }
            catch (Exception) { }
            return 0;
        }

        // The scale of the screen a window is on, as a per-monitor aware app would see it.
        static uint ScreenDpi(IntPtr hwnd)
        {
            try
            {
                IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4)); // per monitor v2
                try
                {
                    uint x, y;
                    if (GetDpiForMonitor(MonitorFromWindow(hwnd, 2), 0, out x, out y) == 0 && x > 0) return x;
                }
                finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
            }
            catch (Exception) { }
            return TaskbarDpi();
        }

        static int SmallIconFor(uint dpi)
        {
            try { if (dpi > 0) { int s = GetSystemMetricsForDpi(SmCxSmIcon, dpi); if (s > 0) return s; } }
            catch (Exception) { }
            return WF.SystemInformation.SmallIconSize.Width;
        }

        // The notification area's icon size right now: 16 at 100%, 20 at 125%, 24 at 150%, 28 at 175%, ...
        public static int TrayIconSize() { return SmallIconFor(TaskbarDpi()); }

        // The window's taskbar button and title bar icons, drawn for the screen's scale (the taskbar shows 24 px
        // per 100%, the title bar the small icon size), so neither is stretched from another size.
        void SetWindowIcons(Window w)
        {
            var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            uint dpi = ScreenDpi(h);
            if (h == winHwnd && dpi == winDpi) return;
            winHwnd = h;
            winDpi = dpi;
            IntPtr big, small;
            using (var b = DrawAppIcon((int)Math.Round(24 * (dpi > 0 ? dpi : 96) / 96.0))) big = b.GetHicon();
            using (var b = DrawAppIcon(SmallIconFor(dpi))) small = b.GetHicon();
            SendIconMessage(h, WmSetIcon, new IntPtr(1), big);
            SendIconMessage(h, WmSetIcon, IntPtr.Zero, small);
            if (winBig != IntPtr.Zero) DestroyIcon(winBig);
            if (winSmall != IntPtr.Zero) DestroyIcon(winSmall);
            winBig = big;
            winSmall = small;
        }

        static SD.Color Gdi(Color c) { return SD.Color.FromArgb(c.A, c.R, c.G, c.B); }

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

        // Oyster: the oyster in its own colours (grey while paused).  Dot: accent circle.
        // Mode: a TV (filled, accent) in Leanback mode, a monitor outline in desktop mode.
        public static SD.Bitmap DrawIcon(int size, string style, Color accent, bool tv, bool darkTaskbar)
        {
            // Drawn for this exact size, fitted and on whole pixels (see OysterGlyphs.Draw), with the shiny pearl.
            if (style != "Dot" && style != "Mode")
                return OysterGlyphs.Draw("oyster", size, Paused ? OysterGlyphs.Tones(SD.Color.FromArgb(0x8A, 0x8A, 0x96)) : null, darkTaskbar);
            var bmp = new SD.Bitmap(size, size, SD.Imaging.PixelFormat.Format32bppArgb);
            using (var g = SD.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(SD.Color.Transparent);
                float s = size / 16f;
                var fill = Gdi(accent);
                var line = darkTaskbar ? SD.Color.White : SD.Color.FromArgb(32, 32, 38);
                if (style == "Dot")
                {
                    using (var b = new SD.SolidBrush(fill)) g.FillEllipse(b, 2.5f * s, 2.5f * s, 11 * s, 11 * s);
                }
                else if (style == "Mode")
                {
                    using (var path = Rounded(1 * s, 2.5f * s, 14 * s, 9.5f * s, 2 * s))
                    using (var pen = new SD.Pen(tv ? fill : line, 1.4f * s))
                    using (var b = new SD.SolidBrush(fill))
                    {
                        if (tv) g.FillPath(b, path); else g.DrawPath(pen, path);
                        pen.StartCap = pen.EndCap = SD.Drawing2D.LineCap.Round;
                        if (tv) { g.DrawLine(pen, 4.5f * s, 14.2f * s, 11.5f * s, 14.2f * s); }
                        else { g.DrawLine(pen, 8 * s, 12 * s, 8 * s, 14 * s); g.DrawLine(pen, 5 * s, 14.3f * s, 11 * s, 14.3f * s); }
                    }
                }
            }
            return bmp;
        }
    }

    // ------------------------------------------------------------------ self-test (CI)

    // Renders every page with sample data to PNG files and fails on any binding or loading error.
    // ======================================================================
    // Legibility check for the self-test. After a picture is drawn, every piece of text in it is checked against
    // what is really behind it in that picture (the pixels, so cards, gradients, images and wash all count), in
    // whatever theme it was drawn in. Text that doesn't stand out enough is listed and fails the test. This is what
    // catches text that keeps one colour while the theme changes (dark text on the dark theme, and so on).
    // The bar is the usual one for screens (WCAG AA): 4.5 to 1 for text, 3 to 1 for large text and icons.
    // The same helper is in the tray app and in Sound Mixer.
    // ======================================================================
    // Text that doesn't fit: a word broken across lines because its box is narrower than the word (the
    // Leanback page's title came out "Lea / nba / ck" in a narrow window at 175%), or a one-line label cut off.
    // The self-test renders every page at the window's smallest size too, and fails on either.
    static class Fit
    {
        public static readonly List<string> Problems = new List<string>();
        public static int Checked;

        public static void Check(FrameworkElement root, string picture)
        {
            try { Walk(root, picture, new HashSet<string>()); }
            catch (Exception ex) { Problems.Add(picture + ": couldn't check text fit (" + ex.Message + ")"); }
        }

        static void Walk(DependencyObject d, string picture, HashSet<string> seen)
        {
            var ui = d as UIElement;
            if (ui != null && (ui.Visibility != Visibility.Visible || ui.Opacity < 0.05)) return;
            var tb = d as TextBlock;
            if (tb != null) Test(tb, picture, seen);
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i), picture, seen);
        }

        // How much of the text's width can be seen. Squeezed into less room than it asked for, WPF keeps an element at
        // its own size and clips it, so ActualWidth alone can't tell: follow each container's clip up the tree.
        static double Visible(TextBlock tb)
        {
            double visible = double.PositiveInfinity;
            DependencyObject d = tb;
            for (int depth = 0; d != null && depth < 60; depth++)
            {
                var fe = d as FrameworkElement;
                if (fe != null)
                {
                    Geometry clip = null;
                    try { clip = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(fe); } catch { }
                    if (clip != null && !clip.Bounds.IsEmpty)
                    {
                        try
                        {
                            var at = tb.TranslatePoint(new Point(0, 0), fe);
                            visible = Math.Min(visible, clip.Bounds.Right - at.X);
                        }
                        catch { }
                    }
                }
                d = VisualTreeHelper.GetParent(d);
            }
            return visible;
        }

        static double Width(TextBlock tb, string text)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, tb.FlowDirection,
                new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.Black,
                null, TextOptions.GetTextFormattingMode(tb));   // measured as it's drawn (Display text is narrower than Ideal)
            return ft.WidthIncludingTrailingWhitespace;
        }

        static void Test(TextBlock tb, string picture, HashSet<string> seen)
        {
            string text = tb.Text;
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0 || tb.ActualHeight < 1) return;
            double room = Math.Min(tb.ActualWidth, Visible(tb)) - tb.Padding.Left - tb.Padding.Right;
            if (room <= 0) return;
            Checked++;
            string problem = null;
            if (tb.TextWrapping == TextWrapping.NoWrap)
            {
                if (text.IndexOf('\n') < 0 && Width(tb, text.Trim()) > room + 1.5) problem = "\"" + text.Trim() + "\" is cut off (needs " + Math.Ceiling(Width(tb, text.Trim())) + ", has " + Math.Floor(room) + ")";
            }
            else
            {
                foreach (var raw in text.Split(new[] { ' ', '\n', '\r', '\t', '\u00A0' }, StringSplitOptions.RemoveEmptyEntries))
                    foreach (var part in raw.Split(new[] { '-', '/' }))
                    {
                        string word = part.Trim();
                        if (word.Length < 3 || word.Length > 28) continue; // web addresses and paths may break anywhere
                        double need = Width(tb, word);
                        if (need > room + 1.5) { problem = "\"" + word + "\" is broken across lines (needs " + Math.Ceiling(need) + ", has " + Math.Floor(room) + ")"; break; }
                    }
            }
            if (problem == null) problem = CutAtSides(tb, text);
            if (problem != null && seen.Add(problem)) Problems.Add(picture + ": " + problem);
        }

        // Text laid out wider than what can be seen of it: a label with a fixed width in a cell that got narrower is
        // clipped on both sides, even though every word would fit (the tray panel's "Desktop mode" came out
        // "esktop mod"). Lay the lines out the way the TextBlock does and check where they really start and end
        // against every clip above it (layout clips, ClipToBounds and Clip), on the left and the right.
        static string CutAtSides(TextBlock tb, string text)
        {
            if (text.IndexOf('\n') >= 0) return null;
            double inner = tb.ActualWidth - tb.Padding.Left - tb.Padding.Right;
            if (inner <= 1) return null;
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, tb.FlowDirection,
                new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.Black,
                null, TextOptions.GetTextFormattingMode(tb));   // measured as it's drawn (Display text is narrower than Ideal)
            if (tb.TextWrapping != TextWrapping.NoWrap) ft.MaxTextWidth = inner;
            ft.TextAlignment = tb.TextAlignment;
            double width = ft.Width;   // the widest line, without trailing spaces
            double left;
            if (tb.TextWrapping != TextWrapping.NoWrap || width <= inner)
            {
                if (tb.TextAlignment == TextAlignment.Center) left = (inner - width) / 2;
                else if (tb.TextAlignment == TextAlignment.Right) left = inner - width;
                else left = 0;
            }
            else left = 0;   // one line too wide for its box: the Fit check above already reports it
            left += tb.Padding.Left;
            var ink = new Rect(left, 0, Math.Max(0, width), Math.Max(1, tb.ActualHeight));
            DependencyObject d = tb;
            for (int depth = 0; d != null && depth < 60; depth++)
            {
                var fe = d as FrameworkElement;
                if (fe != null)
                {
                    Rect clip = Rect.Empty;
                    try
                    {
                        var g = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(fe);
                        if (g != null && !g.Bounds.IsEmpty) clip = g.Bounds;
                    }
                    catch { }
                    if (fe.ClipToBounds && fe.ActualWidth > 0) clip = Cut(clip, new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
                    if (fe.Clip != null && !fe.Clip.Bounds.IsEmpty) clip = Cut(clip, fe.Clip.Bounds);
                    // The top of the tree is the window's content: nothing past its edges is seen.
                    if (VisualTreeHelper.GetParent(fe) == null && fe.ActualWidth > 0) clip = Cut(clip, new Rect(0, 0, fe.ActualWidth, Math.Max(fe.ActualHeight, 1)));
                    if (!clip.IsEmpty)
                    {
                        string why = Lost(tb, fe, ink, clip);
                        if (why != null) return "\"" + text.Trim() + "\" is cut off at the sides (" + why + " by " + Describe(fe) + ")";
                        // Its box, not just today's words: a label with a set width wider than the space it's shown in
                        // gets cut as soon as its words are a little wider (another font, a longer name). The tray
                        // panel's labels were cut on PCs with Windows 11's font while CI's narrower font fit.
                        why = Lost(tb, fe, new Rect(0, 0, tb.ActualWidth, Math.Max(1, tb.ActualHeight)), clip);
                        if (why != null) return "\"" + text.Trim() + "\" sits in a box wider than its space (" + why + "; wider words would be cut)";
                    }
                }
                d = VisualTreeHelper.GetParent(d);
            }
            return null;
        }

        static string Lost(TextBlock tb, FrameworkElement fe, Rect what, Rect clip)
        {
            Rect r;
            try { r = tb.TransformToAncestor(fe).TransformBounds(what); }
            catch { return null; }
            // Only sideways: lists that scroll up and down clip text above and below on purpose. Text parked wholly
            // out of view (a sheet slid aside) is hidden on purpose, not cut.
            if (r.IsEmpty || r.Bottom <= clip.Top || r.Top >= clip.Bottom || r.Right <= clip.Left || r.Left >= clip.Right) return null;
            double lost = Math.Max(clip.Left - r.Left, 0) + Math.Max(r.Right - clip.Right, 0);
            return lost > 1.5 ? Math.Ceiling(lost) + " px hidden" : null;
        }

        static Rect Cut(Rect a, Rect b)
        {
            if (a.IsEmpty) return b;
            a.Intersect(b);
            return a;
        }

        static string Describe(FrameworkElement fe)
        {
            string name = fe.GetType().Name;
            return string.IsNullOrEmpty(fe.Name) ? name : name + " " + fe.Name;
        }
    }

    static class Legibility
    {
        public static readonly List<string> Problems = new List<string>();
        public static int Checked;
        static Vector origin;

        public static void Check(FrameworkElement root, BitmapSource bmp, string picture, Color behind)
        {
            try
            {
                var src = bmp.Format == PixelFormats.Pbgra32 ? bmp : new FormatConvertedBitmap(bmp, PixelFormats.Pbgra32, null, 0);
                int w = src.PixelWidth, h = src.PixelHeight;
                var px = new byte[w * h * 4];
                src.CopyPixels(px, w * 4, 0);
                double scale = bmp.DpiX > 0 ? bmp.DpiX / 96.0 : 2;
                // The picture includes the root's own margin (a panel's shadow), so text sits that much further in.
                origin = VisualTreeHelper.GetOffset(root);
                var seen = new HashSet<string>();
                Walk(root, root, 1.0, px, w, h, scale, picture, behind, seen);
            }
            catch (Exception ex) { Problems.Add(picture + ": couldn't check text (" + ex.Message + ")"); }
        }

        static void Walk(DependencyObject d, FrameworkElement root, double opacity, byte[] px, int w, int h, double scale, string picture, Color behind, HashSet<string> seen)
        {
            var ui = d as UIElement;
            if (ui != null)
            {
                if (ui.Visibility != Visibility.Visible) return;
                opacity *= ui.Opacity;
                if (opacity < 0.1) return;
                if (!ui.IsEnabled) return;   // switched-off controls are dimmed on purpose
            }
            var tb = d as TextBlock;
            if (tb != null) Test(tb, root, opacity, px, w, h, scale, picture, behind, seen);
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i), root, opacity, px, w, h, scale, picture, behind, seen);
        }

        static void Test(TextBlock tb, FrameworkElement root, double opacity, byte[] px, int w, int h, double scale, string picture, Color behind, HashSet<string> seen)
        {
            string text = tb.Text;
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0 || tb.ActualWidth < 1 || tb.ActualHeight < 1) return;
            var fgBrush = tb.Foreground as SolidColorBrush;
            if (fgBrush == null) return;   // gradient text: not used for reading
            Rect r;
            try { r = tb.TransformToAncestor(root).TransformBounds(new Rect(0, 0, tb.ActualWidth, tb.ActualHeight)); }
            catch { return; }
            r.Offset(origin);
            int x0 = Math.Max(0, (int)Math.Floor(r.Left * scale)), y0 = Math.Max(0, (int)Math.Floor(r.Top * scale));
            int x1 = Math.Min(w, (int)Math.Ceiling(r.Right * scale)), y1 = Math.Min(h, (int)Math.Ceiling(r.Bottom * scale));
            if (x1 - x0 < 2 || y1 - y0 < 2) return;

            Color f = fgBrush.Color;
            double a = f.A / 255.0 * fgBrush.Opacity * opacity;

            // What's behind the text: the most common colour in its box, leaving out the letters themselves (pixels
            // in the text's own colour), so a bold letter on a small gradient tile can't pass for its background.
            var counts = new Dictionary<int, int>();
            var sums = new Dictionary<int, double[]>();
            int best = -1, bestCount = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    Color c = Pixel(px, w, x, y, behind);
                    if (a > 0.9 && Math.Abs(c.R - f.R) + Math.Abs(c.G - f.G) + Math.Abs(c.B - f.B) <= 24) continue;
                    int key = (c.R >> 4) << 8 | (c.G >> 4) << 4 | (c.B >> 4);
                    int k; counts.TryGetValue(key, out k); counts[key] = ++k;
                    double[] s; if (!sums.TryGetValue(key, out s)) { s = new double[3]; sums[key] = s; }
                    s[0] += c.R; s[1] += c.G; s[2] += c.B;
                    if (k > bestCount) { bestCount = k; best = key; }
                }
            Color bg;
            if (best < 0) bg = f;   // nothing but the text's own colour: it can't be told apart
            else { var sb = sums[best]; bg = Color.FromRgb((byte)(sb[0] / bestCount), (byte)(sb[1] / bestCount), (byte)(sb[2] / bestCount)); }
            Color fg = Color.FromRgb((byte)(bg.R + (f.R - bg.R) * a), (byte)(bg.G + (f.G - bg.G) * a), (byte)(bg.B + (f.B - bg.B) * a));

            // Text that something else covers (a sheet sliding over it) isn't drawn in its colour anywhere: skip it.
            bool drawn = false;
            for (int y = y0; y < y1 && !drawn; y++)
                for (int x = x0; x < x1 && !drawn; x++)
                {
                    Color c = Pixel(px, w, x, y, behind);
                    if (Math.Abs(c.R - fg.R) + Math.Abs(c.G - fg.G) + Math.Abs(c.B - fg.B) <= 48) drawn = true;
                }
            if (!drawn) return;

            Checked++;
            double ratio = Ratio(fg, bg);
            double size = tb.FontSize;
            bool icon = tb.FontFamily != null && (tb.FontFamily.Source.IndexOf("Icons", StringComparison.OrdinalIgnoreCase) >= 0 || tb.FontFamily.Source.IndexOf("MDL2", StringComparison.OrdinalIgnoreCase) >= 0);
            // A one- or two-letter monogram on an app's tile works as an icon, like the initials Windows shows for a contact.
            bool mono = text.Trim().Length <= 2;
            bool large = icon || mono || size >= 24 || (size >= 18.66 && tb.FontWeight.ToOpenTypeWeight() >= 600);
            double need = large ? 3.0 : 4.5;
            if (ratio >= need) return;
            string shown = text.Length > 40 ? text.Substring(0, 40) : text;
            string what = picture + ": \"" + shown.Replace("\n", " ") + "\" " + Hex(fg) + " on " + Hex(bg) + ", " + ratio.ToString("0.00", CultureInfo.InvariantCulture) + ":1 (needs " + need.ToString("0.0", CultureInfo.InvariantCulture) + ")";
            if (seen.Add(shown + Hex(fg) + Hex(bg))) Problems.Add(what);
        }

        static Color Pixel(byte[] px, int w, int x, int y, Color behind)
        {
            int i = (y * w + x) * 4;
            double a = px[i + 3] / 255.0;
            // Premultiplied: what shows through is laid over the window's own background.
            return Color.FromRgb((byte)Math.Min(255, px[i + 2] + behind.R * (1 - a)), (byte)Math.Min(255, px[i + 1] + behind.G * (1 - a)), (byte)Math.Min(255, px[i] + behind.B * (1 - a)));
        }

        static double Lum(Color c)
        {
            Func<byte, double> ch = delegate(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); };
            return 0.2126 * ch(c.R) + 0.7152 * ch(c.G) + 0.0722 * ch(c.B);
        }

        public static double Ratio(Color a, Color b)
        {
            double la = Lum(a), lb = Lum(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
    }

    static class SelfTest
    {
        class Collector : TraceListener
        {
            public readonly StringBuilder Text = new StringBuilder();
            public int Count;
            public override void Write(string message) { Text.Append(message); }
            public override void WriteLine(string message) { Text.AppendLine(message); Count++; }
        }

        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

        // Picture-only trial: the real settings window on screen (Mica, ClearType and all), Sound Mixer's page scrolled to
        // the glass setting, copied from the screen at full size in light and dark.
        public static int TextShots(string outDir, string variant)
        {
            var report = new StringBuilder();
            try
            {
                Directory.CreateDirectory(outDir);
                Theme.TextVariant = int.Parse(variant, CultureInfo.InvariantCulture);
                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Ui.LoadTheme(app);
                Theme.Glass = true; Theme.Mica = true; Theme.Tint = "Soft";
                Theme.Mode = "Dark"; Theme.AccentKey = "#C8385F"; Theme.Apply();
                var shell = new Shell(true);
                var s = shell.State;
                s.SmxInstalled = s.SmxRunning = s.SmxEnabled = true;
                s.MtjInstalled = s.MtjRunning = s.MtjEnabled = true;
                s.LeanInstalled = s.FgInstalled = s.WtInstalled = s.GmInstalled = s.AzInstalled = s.SmInstalled = true;
                shell.Vm.Sound.Sample();
                shell.Vm.Refresh();
                int fs = 0, ft = 0; SystemParametersInfo(0x200A, 0, ref ft, 0); SystemParametersInfo(0x004A, 0, ref fs, 0);
                report.AppendLine("Mica supported " + Theme.MicaSupported + ", font smoothing " + fs + " type " + ft + ", tier " + (RenderCapability.Tier >> 16));
                foreach (var mode in new[] { "Dark", "Light" })
                {
                    Theme.Mode = mode; Theme.Apply();
                    shell.DropSettingsWindow();
                    var w = shell.SettingsWindow;
                    w.WindowStartupLocation = WindowStartupLocation.Manual;
                    w.Left = 20; w.Top = 20; w.Width = 1100; w.Height = 800;
                    shell.ShowSettings("sound");
                    Pump(1500);
                    var sv = w.FindName("Scroller") as ScrollViewer;
                    TextBlock target = null;
                    Action<DependencyObject> find = null;
                    find = delegate(DependencyObject d)
                    {
                        if (target != null || d == null) return;
                        var tb = d as TextBlock;
                        if (tb != null && tb.Text == "Glass background" && tb.IsVisible) { target = tb; return; }
                        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) find(VisualTreeHelper.GetChild(d, i));
                    };
                    find(w);
                    if (sv != null && target != null)
                    {
                        var at = target.TransformToAncestor(sv).Transform(new Point(0, 0));
                        sv.ScrollToVerticalOffset(sv.VerticalOffset + at.Y - 40);
                    }
                    report.AppendLine(mode + ": scroller " + (sv != null) + ", glass row " + (target != null) + ", Dressed with Mica " + (Theme.Mica && Theme.MicaSupported));
                    Pump(2500);
                    IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                    RECT r;
                    if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0) GetWindowRect(h, out r);
                    using (var bmp = new SD.Bitmap(r.Right - r.Left, r.Bottom - r.Top))
                    {
                        using (var g = SD.Graphics.FromImage(bmp)) g.CopyFromScreen(r.Left, r.Top, 0, 0, bmp.Size);
                        string file = Path.Combine(outDir, "text-v" + variant + "-" + mode.ToLowerInvariant() + ".png");
                        bmp.Save(file, SD.Imaging.ImageFormat.Png);
                        report.AppendLine("saved " + file + " " + bmp.Width + "x" + bmp.Height);
                    }
                }
                shell.DropSettingsWindow();
            }
            catch (Exception ex) { report.AppendLine("FAILED: " + ex); }
            File.WriteAllText(Path.Combine(outDir, "textshots-" + variant + ".txt"), report.ToString());
            return 0;
        }
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int b, ref int v, int c);
        static void Pump(int ms) { Ui.Pump(ms); }

        // Focus Guard's page in each mode (and a mode you made), so the legibility check reads the banner text on
        // every picture, and for previews of them.
        static void SaveScenes(Shell shell, FrameworkElement main, string outDir, string prefix, StringBuilder report)
        {
            var f = shell.Vm.Focus;
            foreach (var id in new[] { "off", "work", "study", "deep", "reading" })
            {
                f.SampleScene(id, "Reading");
                Save(main, 1100, Path.Combine(outDir, prefix + "focus-scene-" + id + ".png"), report);
            }
            f.DropSampleMode("reading");
            f.SampleIdle();
            if (prefix.Length > 0) return;
            // Every picture side by side, the break and pause ones and the extra ones for modes you make too.
            var all = new StackPanel { Background = Brushes.White };
            foreach (var name in FocusScenes.Names)
            {
                var card = new Border { Width = 760, Height = 190, CornerRadius = new CornerRadius(14), Margin = new Thickness(20, 20, 20, 0), Background = FocusScenes.For(name), Padding = new Thickness(26, 22, 26, 22) };
                card.Child = new TextBlock { Text = name, Foreground = Brushes.White, FontSize = 30, FontWeight = FontWeights.SemiBold };
                all.Children.Add(card);
            }
            all.Children.Add(new Border { Height = 20 });
            Save(all, 800, Path.Combine(outDir, "focus-scenes-all.png"), report);
        }

        // A tool that's on but stopped running is started again, only when it's safe to.
        static int CheckKeepRunning(StringBuilder report)
        {
            int rc = 0;
            Action<bool, string> check = delegate(bool ok, string what) { report.AppendLine((ok ? "ok: " : "FAILED: ") + what); if (!ok) rc |= 1; };
            // installed, on, running, alwaysOn, paused, toolPaused, busy, updating, building, missingSec, recentTries
            check(Shell.ShouldRestart(true, true, false, false, false, false, false, false, false, 25, 0), "keep running: a tool that's on and gone for 25 s is started again");
            check(!Shell.ShouldRestart(true, true, false, false, false, false, false, false, false, 5, 0), "keep running: not after only 5 s (a restart or update may be under way)");
            check(!Shell.ShouldRestart(true, false, false, false, false, false, false, false, false, 99, 0), "keep running: a tool that's off stays off");
            check(!Shell.ShouldRestart(true, true, false, false, true, false, false, false, false, 99, 0), "keep running: not while the toolkit is paused");
            check(Shell.ShouldRestart(true, false, false, true, true, false, false, false, false, 99, 0), "keep running: Sound Mixer (always on) comes back even while paused");
            check(!Shell.ShouldRestart(true, true, false, false, false, true, false, false, false, 99, 0), "keep running: not while that tool is paused");
            check(!Shell.ShouldRestart(true, true, false, false, false, false, true, false, false, 99, 0), "keep running: not while it's being started or stopped");
            check(!Shell.ShouldRestart(true, true, false, false, false, false, false, true, false, 99, 0), "keep running: not during an update");
            check(!Shell.ShouldRestart(true, true, false, false, false, false, false, false, true, 99, 0), "keep running: not while an installer is building it");
            check(!Shell.ShouldRestart(true, true, false, false, false, false, false, false, false, 99, Shell.KeepTries), "keep running: gives up after " + Shell.KeepTries + " tries in an hour");
            check(!Shell.ShouldRestart(false, true, false, false, false, false, false, false, false, 99, 0), "keep running: not when it isn't installed");
            check(!Procs.Busy("KeepRunningTest"), "keep running: a tool nobody is starting or stopping isn't busy");
            return rc;
        }

        static int CheckFocusModes(Shell shell, StringBuilder report)
        {
            var f = shell.Vm.Focus;
            int rc = 0;
            f.SampleIdle();
            Action<bool, string> check = delegate(bool ok, string what) { report.AppendLine((ok ? "ok: " : "FAILED: ") + what); if (!ok) rc |= 1; };
            check(f.CurrentModeId == "work" && f.InMode && !f.Active, "Focus Guard sample is in Work mode with no timer");
            var order = new List<string>();
            for (int i = 0; i < 4; i++) { f.NextMode(); order.Add(f.CurrentModeId); }
            check(f.CircleToggle && string.Join(",", order.ToArray()) == "off,work,off,work", "by default the Focus Guard tile goes between Off and Work (" + string.Join(",", order.ToArray()) + ")");
            f.CircleChips[2].Pick.Execute(null);
            order.Clear();
            for (int i = 0; i < 4; i++) { f.NextMode(); order.Add(f.CurrentModeId); }
            check(string.Join(",", order.ToArray()) == "off,deep,off,deep", "with Deep focus picked, the tile goes between Off and Deep focus (" + string.Join(",", order.ToArray()) + ")");
            f.CircleCycle = true;
            f.SetMode("work");
            order.Clear();
            for (int i = 0; i < 5; i++) { f.NextMode(); order.Add(f.CurrentModeId); }
            check(string.Join(",", order.ToArray()) == "study,deep,off,work,study", "set to every mode in turn, the tile goes through the modes and Off (" + string.Join(",", order.ToArray()) + ")");
            f.CircleToggle = true;
            f.CircleChips[0].Pick.Execute(null);
            f.SetMode("work");
            FgListTile news = null;
            foreach (var t in f.ListTiles) if (t.Id == "news") news = t;
            check(news != null && news.IsOn, "Work blocks the News list");
            if (news != null) news.IsOn = false;
            bool off = true;
            foreach (var t in f.ListTiles) if (t.Id == "news") off = !t.IsOn;
            check(off && !f.CurrentMode.Lists.Contains("news"), "unticking a list takes it out of the mode");
            f.CurrentMode.Lists.Add("news");
            f.SampleIdle();
            string menu = "";
            foreach (var t in shell.Fvm.Tiles) if (t.Id == "focusguard") menu = shell.TileMenuText(t);
            check(menu.Contains("Study") && menu.Contains("Focus mode off"), "the tile's right-click menu lists the modes: " + menu);
            // Each mode has its own banner picture, and the same one comes back while nothing changes (or the
            // clock ticking every second would restart the crossfade).
            var seen = new HashSet<Brush>();
            foreach (var id in new[] { "off", "work", "study", "deep" })
            {
                f.SetMode(id);
                var one = f.HeroBrush;
                check(one != null && ReferenceEquals(one, f.HeroBrush) && seen.Add(one), "the " + id + " banner has its own picture and keeps it");
            }
            check(!ReferenceEquals(FocusScenes.For("reading"), FocusScenes.For("work")) && ReferenceEquals(FocusScenes.For("reading"), FocusScenes.For("reading")), "a mode you make gets a picture of its own");
            f.SampleIdle();
            return rc;
        }

        public static int Run(string outDir, string layoutPath)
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
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Ui.LoadTheme(app);
                Theme.Mode = "Light"; Theme.AccentKey = "#3B6CF6"; Theme.Apply();

                var shell = new Shell(true);
                var s = shell.State;
                s.LeanInstalled = s.LeanRunning = s.LeanEnabled = true;
                s.AmxInstalled = s.AmxRunning = s.AmxEnabled = true;
                s.MtjInstalled = s.MtjRunning = s.MtjEnabled = s.GlowOn = true;
                s.AzInstalled = s.AzRunning = s.AzEnabled = true;
                s.SmInstalled = s.SmEnabled = true;
                s.MicMuted = true;
                s.FgInstalled = s.FgRunning = s.FgEnabled = true;
                s.SmxInstalled = s.SmxRunning = s.SmxEnabled = true;
                s.SmxStatus = Ini.Pairs("Output", "Speakers", "Volume", "64", "Muted", "false", "PerAppOutput", "true", "Outputs", "3",
                    "Output1", "{0.0.0.00000000}.{a1}|Speakers (Realtek(R) Audio)|Speakers|default",
                    "Output2", "{0.0.0.00000000}.{b2}|Headphones (WH-1000XM5 Stereo)|Headphones",
                    "Output3", "{0.0.0.00000000}.{c3}|LG TV SSCR2 (NVIDIA High Definition Audio)|Screen", "TakenHotkeys", "Ctrl+Alt+Insert",
                    "MicMuted", "true", "MicCount", "1", "MicHotkey", "Ctrl+Alt+M", "MicMode", "Toggle", "MicHotkeyOk", "true",
                    "MicLevel", "85", "MicId", "{0.0.1.00000000}.{m1}", "MicName", "PRO X 2", "MicLocked", "true",
                    "MicChange1", DateTime.Today.AddHours(10).AddMinutes(41).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "|85|30|3CXSoftphone;Microsoft Edge|1|3",
                    "MicChange2", DateTime.Today.AddHours(9).AddMinutes(12).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "|85|64|Microsoft Teams|1|1");
                s.WtInstalled = s.WtRunning = s.WtEnabled = true;
                s.GmInstalled = s.GmRunning = s.GmEnabled = true;
                shell.RefreshScreens();
                shell.Vm.Sm.Sample();
                shell.Vm.Az.Sample();
                shell.Vm.Focus.Sample();
                shell.Vm.WinTabs.Sample();
                shell.Vm.Game.Sample();
                shell.Vm.Sound.Sample();
                shell.Vm.Profiles.Sample();
                Defender.Sample();
                Privacy.Find("location").Allowed = false;
                s.Status = Ini.Pairs("Mode", "TV", "Why", "controller on", "Controller", "8BitDo (2DC8:301A)", "LastController", "8BitDo (2DC8:301A)", "Mouse", "on", "Hotkey", "Ctrl+Alt+T");
                shell.Vm.Lean.LoadSettings();
                shell.Vm.Lean.LoadLayout(layoutPath);
                shell.Vm.Lean.StatusChanged();
                shell.Vm.Refresh();
                report.AppendLine("controller layout " + (layoutPath != null && File.Exists(layoutPath) ? "loaded: " + shell.Vm.Lean.ActionLabel("A") + " on A" : "not given"));

                // Every answer on the Help page is open in its picture, so the legibility check reads them all.
                foreach (var g in shell.Vm.Help.Groups) foreach (var q in g.Items) q.Open = true;
                var main = Detach(shell.BuildMain());
                foreach (var page in new[] { "home", "lean", "mtj", "az", "sm", "focus", "sound", "tabs", "game", "privacy", "profiles", "look", "about", "help" })
                {
                    shell.Vm.Page = page;
                    Save(main, 1100, Path.Combine(outDir, "settings-" + page + ".png"), report);
                }
                // The Window Tabs preview follows each setting: icon tabs, no glass, compact, a number on the badge.
                {
                    var wt = shell.Vm.WinTabs;
                    wt.StyleIcons = true; wt.Glass = 0; wt.BadgeIcons = false; wt.BadgeLarge = true; wt.NewTabButton = false;
                    bool ok = wt.PvTabWidth == 40 && wt.PvTitles == Visibility.Collapsed && wt.PvBadgeNumber == Visibility.Visible && wt.PvPlus == Visibility.Collapsed && wt.PvRowBg != Brushes.Transparent;
                    shell.Vm.Page = "tabs";
                    Save(main, 1100, Path.Combine(outDir, "settings-tabs-icons.png"), report); Save(main, 744, Path.Combine(outDir, "narrow-settings-tabs-icons.png"), report);
                    wt.CompactTabs = true;
                    ok &= wt.PvRow == Visibility.Collapsed && wt.PvTucked == Visibility.Visible;
                    Save(main, 1100, Path.Combine(outDir, "settings-tabs-compact.png"), report); Save(main, 744, Path.Combine(outDir, "narrow-settings-tabs-compact.png"), report);
                    wt.StyleFull = true; wt.Glass = 60; wt.BadgeIcons = true; wt.BadgeMedium = true; wt.NewTabButton = true; wt.CompactTabs = false;
                    ok &= shell.Vm.Focus.PvTitle.EndsWith(" can wait");
                    report.AppendLine((ok ? "ok: " : "FAILED: ") + "the settings previews follow their settings");
                    if (!ok) rc |= 1;
                }
                // The window at its smallest, as a roomy desktop window can be once Leanback mode makes everything bigger:
                // the sidebar shows only icons and nothing may be cut off or broken mid-word (see Fit).
                foreach (var page in new[] { "home", "lean", "mtj", "az", "sm", "focus", "sound", "tabs", "game", "privacy", "profiles", "look", "about", "help" })
                {
                    shell.Vm.Page = page;
                    Save(main, 744, Path.Combine(outDir, "narrow-settings-" + page + ".png"), report);
                }
                // The Defender circle only shows status: its menu just opens Windows Security, and Turn off all leaves it alone.
                {
                    string dm = "";
                    foreach (var t in shell.Fvm.Tiles) if (t.Id == "defender") dm = shell.TileMenuText(t) + (t.SetOn == null ? "" : " [switchable]");
                    bool ok = dm.Contains("Open Windows Security") && !dm.Contains("Turn off") && !dm.Contains("exclusion") && !dm.Contains("[switchable]");
                    report.AppendLine((ok ? "ok: " : "FAILED: ") + "the Defender tile only opens Windows Security: " + dm);
                    if (!ok) rc |= 1;
                }
                shell.Vm.Page = "sound";
                shell.Vm.Sound.MicOpen = true;
                Save(main, 1100, Path.Combine(outDir, "settings-sound-mic.png"), report);
                Save(main, 744, Path.Combine(outDir, "narrow-settings-sound-mic.png"), report);
                shell.Vm.Sound.MicOpen = false;
                shell.Vm.Page = "az";
                foreach (var tab in shell.Vm.Az.ScreenTabs) if (tab.Key == "LG TV SSCR2") tab.IsSelected = true;
                Save(main, 1100, Path.Combine(outDir, "settings-az-screen.png"), report);
                // Focus Guard in a mode with no timer, editing a list; then a click on its circle goes through the modes.
                shell.Vm.Page = "focus";
                rc |= CheckFocusModes(shell, report);
                rc |= CheckKeepRunning(report);
                rc |= Defender.CheckSettling(report);
                Defender.Sample();
                Save(main, 1100, Path.Combine(outDir, "settings-focus-modes.png"), report);
                SaveScenes(shell, main, outDir, "", report);
                shell.Vm.Page = "about";
                Save(WithThanks(shell.BuildMain()), 1100, Path.Combine(outDir, "settings-thanks.png"), report);
                // No button, switch or circle keeps a focus ring, border or shade after a mouse press, hiding and
                // showing the window again. Circles in the panel are left out: pressing one and moving away drags it.
                var liveFly = shell.BuildFlyout();
                liveFly.WindowStartupLocation = WindowStartupLocation.Manual; liveFly.Left = 16; liveFly.Top = 16;
                if (!FocusRing.SelfTest(liveFly, "tray panel", report, 40, delegate(System.Windows.Controls.Primitives.ButtonBase btn) { return btn.DataContext is Tile; })) rc |= 1;
                liveFly.Close();
                foreach (var page in new[] { "home", "sound", "help" })
                {
                    shell.Vm.Page = page;
                    var liveMain = shell.BuildMain();
                    liveMain.WindowStartupLocation = WindowStartupLocation.Manual; liveMain.Left = 0; liveMain.Top = 0; liveMain.Width = 1000; liveMain.Height = 720;
                    if (!FocusRing.SelfTest(liveMain, "settings " + page, report, 40, null)) rc |= 1;
                    liveMain.Close();
                }
                Theme.Mode = "Dark"; Theme.AccentKey = "#7C5CFF"; Theme.Apply();
                shell.Vm.Page = "lean";
                var leanDark = Detach(shell.BuildMain());
                Save(leanDark, 1100, Path.Combine(outDir, "settings-lean-dark.png"), report);
                Save(leanDark, 744, Path.Combine(outDir, "narrow-settings-lean-dark.png"), report);
                // A window only follows theme changes while it's in a window, so build fresh ones for each theme.
                shell.Vm.Page = "home";
                Save(Detach(shell.BuildMain()), 1100, Path.Combine(outDir, "settings-home-dark.png"), report);
                shell.Vm.Page = "about";
                Save(WithThanks(shell.BuildMain()), 1100, Path.Combine(outDir, "settings-thanks-dark.png"), report);
                shell.Vm.Page = "home";
                shell.Vm.Page = "look";
                Save(Detach(shell.BuildMain()), 1100, Path.Combine(outDir, "settings-look-dark.png"), report);
                // The previews (Window Tabs' tabs, Focus Guard's blocked page) with Windows in
                // dark mode too, so the legibility and fit checks read them in both themes.
                Theme.PreviewDark = true;
                foreach (var page in new[] { "tabs", "focus" })
                {
                    shell.Vm.Page = page;
                    var pv = Detach(shell.BuildMain());
                    Save(pv, 1100, Path.Combine(outDir, "settings-" + page + "-dark.png"), report);
                    Save(pv, 744, Path.Combine(outDir, "narrow-settings-" + page + "-dark.png"), report);
                }
                Theme.PreviewDark = null;
                var flyDark = Detach(shell.BuildFlyout());
                shell.Fvm.Refresh();
                Save(flyDark, 360, Path.Combine(outDir, "tray-menu-dark.png"), report);
                Theme.Mode = "Light"; Theme.AccentKey = "#F2643D"; Theme.Tint = "Rich"; Theme.Apply();
                shell.Vm.Page = "home";
                Save(Detach(shell.BuildMain()), 1100, Path.Combine(outDir, "settings-home-coral-rich.png"), report);
                Theme.Tint = "Soft";
                Theme.Mode = "Light"; Theme.AccentKey = "#3B6CF6"; Theme.Apply();
                main = Detach(shell.BuildMain());
                shell.Vm.Page = "lean";
                shell.Vm.Lean.ShowLayer = true;
                Save(main, 1100, Path.Combine(outDir, "settings-lean-layer.png"), report);
                shell.Vm.Lean.ShowLayer = false;
                if (layoutPath != null && File.Exists(layoutPath)) rc |= CheckLayout(layoutPath, outDir, report);
                if (layoutPath != null && File.Exists(layoutPath))
                {
                    // A layout kept from before 1.27, with the layer off and Refresh on Select, gets both new defaults once.
                    var old = MouseLayout.Load(layoutPath);
                    old.Map["Select"] = "refresh"; old.Map2["Select"] = "refresh";
                    old.Map["LT"] = "space"; old.Map2["LT"] = "space";
                    old.LayerButton = null;
                    string oldPath = Path.Combine(outDir, "layout-before-1.27.amgp");
                    old.SaveAs(oldPath);
                    var lean = shell.Vm.Lean;
                    lean.LoadLayout(oldPath);
                    bool before = !lean.LayerOn && lean.ActionId("Select") == "refresh";
                    string what = lean.UpgradeLayout();
                    bool after = lean.LayerOn && lean.LayerButton == "LT" && lean.ActionId("Select") == "alttab";
                    string again = lean.UpgradeLayout();
                    bool ok = before && after && again.Length == 0;
                    report.AppendLine((ok ? "ok: " : "FAILED: ") + "an older layout gets volume and window switching and Alt+Tab on Select once (" + what + ")");
                    if (!ok) rc |= 1;
                    lean.LoadLayout(layoutPath);
                }

                var fly = Detach(shell.BuildFlyout());
                shell.Fvm.Refresh();
                Save(fly, 360, Path.Combine(outDir, "tray-menu.png"), report);
                SaveMenu(Path.Combine(outDir, "settings-menu.png"), report);

                // With three tools missing: the "3 more" circle, then the list it opens.
                shell.State.FgInstalled = shell.State.WtInstalled = shell.State.GmInstalled = false;
                var flyMore = Detach(shell.BuildFlyout());
                shell.Fvm.Refresh();
                Save(flyMore, 360, Path.Combine(outDir, "tray-menu-more.png"), report);
                shell.Fvm.MoreOpen = true;
                Save(flyMore, 360, Path.Combine(outDir, "tray-menu-more-list.png"), report);
                shell.Fvm.MoreOpen = false;
                shell.State.FgInstalled = shell.State.WtInstalled = shell.State.GmInstalled = true;
                shell.Fvm.Refresh();

                // Right-click menus: every circle's rows, and a circle taken out of the panel shows in the list with Add.
                foreach (var t in shell.Fvm.Tiles) report.AppendLine("tile menu " + t.Id + ": " + shell.TileMenuText(t));
                Tile wtTile = null;
                foreach (var t in shell.Fvm.Tiles) if (t.Id == "windowtabs") wtTile = t;
                var flyHidden = Detach(shell.BuildFlyout());
                shell.Fvm.RemoveFromPanel(wtTile);
                if (shell.Fvm.PanelTiles.Contains(wtTile)) { report.AppendLine("FAILED: Remove from panel left Window Tabs in the panel"); rc |= 1; }
                Save(flyHidden, 360, Path.Combine(outDir, "tray-menu-hidden.png"), report);
                shell.Fvm.MoreOpen = true;
                Save(flyHidden, 360, Path.Combine(outDir, "tray-menu-hidden-list.png"), report);
                shell.Fvm.AddToPanel(wtTile);
                if (!shell.Fvm.PanelTiles.Contains(wtTile)) { report.AppendLine("FAILED: Add didn't put Window Tabs back in the panel"); rc |= 1; }
                shell.Fvm.MoreOpen = false;
                shell.Fvm.Refresh();
                rc |= CheckPanelPlace(shell, report);
                rc |= CheckOpenFlash(shell, report);

                // Every page and every view of the tray panel again in the dark theme (with a lighter accent too), so
                // the legibility check reads all text in both themes. Fresh windows, since a theme change only reaches
                // a window while it's in one.
                foreach (var accent in new[] { "#3B6CF6", "#D98E04" })
                {
                    Theme.Mode = "Dark"; Theme.AccentKey = accent; Theme.Apply();
                    string tag = accent == "#3B6CF6" ? "dark" : "dark-amber";
                    var mainDark = Detach(shell.BuildMain());
                    foreach (var page in new[] { "home", "lean", "mtj", "az", "sm", "focus", "sound", "tabs", "game", "privacy", "profiles", "look", "about", "help" })
                    {
                        shell.Vm.Page = page;
                        Save(mainDark, 1100, Path.Combine(outDir, tag + "-settings-" + page + ".png"), report);
                    }
                    if (tag == "dark") { shell.Vm.Page = "focus"; SaveScenes(shell, mainDark, outDir, "dark-", report); }
                    SaveMenu(Path.Combine(outDir, tag + "-settings-menu.png"), report);
                    shell.Vm.Page = "sound";
                    shell.Vm.Sound.MicOpen = true;
                    Save(mainDark, 1100, Path.Combine(outDir, tag + "-settings-sound-mic.png"), report);
                    Theme.PreviewDark = true;
                    shell.Vm.Sound.MicOpen = false;
                    var micDark = Detach(shell.BuildMain());
                    Ui.Settle();
                    shell.Vm.Sound.MicOpen = true; // opened once it's built, as a click opens it
                    Save(micDark, 744, Path.Combine(outDir, "narrow-" + tag + "-settings-sound-mic.png"), report);
                    Theme.PreviewDark = null;
                    shell.Vm.Sound.MicOpen = false;
                    shell.Vm.Page = "home";
                    shell.State.FgInstalled = shell.State.WtInstalled = shell.State.GmInstalled = false;
                    var flyMoreDark = Detach(shell.BuildFlyout());
                    shell.Fvm.Refresh();
                    Save(flyMoreDark, 360, Path.Combine(outDir, tag + "-tray-menu-more.png"), report);
                    shell.Fvm.MoreOpen = true;
                    Save(flyMoreDark, 360, Path.Combine(outDir, tag + "-tray-menu-more-list.png"), report);
                    shell.Fvm.MoreOpen = false;
                    shell.State.FgInstalled = shell.State.WtInstalled = shell.State.GmInstalled = true;
                    shell.Fvm.Refresh();
                    shell.Fvm.RemoveFromPanel(wtTile);
                    var flyHiddenDark = Detach(shell.BuildFlyout());
                    shell.Fvm.MoreOpen = true;
                    Save(flyHiddenDark, 360, Path.Combine(outDir, tag + "-tray-menu-hidden-list.png"), report);
                    shell.Fvm.MoreOpen = false;
                    shell.Fvm.AddToPanel(wtTile);
                    shell.Fvm.Refresh();
                }
                Theme.Mode = "Light"; Theme.AccentKey = "#3B6CF6"; Theme.Apply();

                // The picture on the website: All tools with the tray menu beside it, with every circle on.
                Defender.RealTime = true;
                Privacy.Find("location").Allowed = true;
                shell.Vm.Page = "home";
                SaveSite(Detach(shell.BuildMain()), Detach(shell.BuildFlyout()), Path.Combine(outDir, "site-toolkit.png"), report);

                foreach (var style in new[] { "Oyster", "Dot", "Mode" })
                    using (var bmp = Shell.DrawIcon(64, style, Theme.Accent, true, true)) bmp.Save(Path.Combine(outDir, "icon-" + style.ToLowerInvariant() + ".png"));
                // The oyster at each size Windows shows it (tray and taskbar, 100% to 200%), on a dark and a light
                // taskbar, each drawn for its own size.
                {
                    int[] sizes = { 16, 20, 24, 28, 32, 36, 42, 48 };
                    int w = 8;
                    foreach (int px in sizes) w += px + 8;
                    using (var sheet = new SD.Bitmap(w, 2 * (48 + 8) + 8))
                    {
                        using (var g = SD.Graphics.FromImage(sheet))
                        {
                            g.Clear(SD.Color.FromArgb(0x20, 0x20, 0x20));
                            using (var light = new SD.SolidBrush(SD.Color.FromArgb(0xEE, 0xEE, 0xEE))) g.FillRectangle(light, 0, 48 + 12, w, 48 + 12);
                            int x = 8;
                            foreach (int px in sizes)
                            {
                                using (var bmp = OysterGlyphs.Draw("oyster", px, null, true)) g.DrawImageUnscaled(bmp, x, 8 + (48 - px) / 2);
                                using (var bmp = OysterGlyphs.Draw("oyster", px, null, false)) g.DrawImageUnscaled(bmp, x, 48 + 16 + (48 - px) / 2);
                                x += px + 8;
                            }
                        }
                        sheet.Save(Path.Combine(outDir, "icon-oyster-sizes.png"));
                    }
                }
                // The whole icon set at tray sizes, on light and dark taskbars, to check the drawing.
                foreach (var id in new[] { "oyster", "leanback", "mediatabjump", "autozoom", "startupminimizer", "focusguard", "soundmixer", "windowtabs", "gamemode" })
                    foreach (int px in new[] { 16, 24, 64 })
                        foreach (bool dark in new[] { false, true })
                            using (var bmp = OysterGlyphs.Draw(id, px, null, dark))
                            using (var sheet = new SD.Bitmap(px + 8, px + 8))
                            using (var g = SD.Graphics.FromImage(sheet))
                            {
                                g.Clear(dark ? SD.Color.FromArgb(0x20, 0x20, 0x20) : SD.Color.FromArgb(0xF3, 0xF3, 0xF3));
                                g.DrawImageUnscaled(bmp, 4, 4);
                                sheet.Save(Path.Combine(outDir, "glyph-" + id + "-" + px + (dark ? "-dark" : "") + ".png"));
                            }
            }
            catch (Exception ex)
            {
                report.AppendLine("FAILED: " + ex);
                rc = 1;
            }
            report.AppendLine("legibility: checked " + Legibility.Checked + " pieces of text in light and dark");
            // Right-click menus: their text against the accent wash behind it, in both modes and with pale to deep accents.
            foreach (var line in ModernMenuRenderer.ContrastProblems()) Legibility.Problems.Add("menu: " + line);
            string flip = ModernMenuRenderer.FlipSelfTest(Path.Combine(outDir, "tray-submenu-left.png"));
            if (flip != null) { report.AppendLine("FAILED: tray menu at the screen's right edge: " + flip); rc = 1; }
            else report.AppendLine("tray menu at the screen's right edge: submenu opens left, arrow on the left");
            string glide = SmoothScroll.SelfTest();
            if (glide != null) { report.AppendLine("FAILED: smooth scrolling: " + glide); rc = 1; }
            else report.AppendLine("smooth scrolling: wheel glides ease in and out, no jolts or creeping, same pace at any refresh rate");
            var took = Stopwatch.StartNew();
            for (int i = 0; i < 8; i++) Procs.Running("OysterToolkit");
            double eachLook = took.Elapsed.TotalMilliseconds;
            took.Restart();
            Procs.RunningNames();
            report.AppendLine(string.Format(CultureInfo.InvariantCulture, "once-a-second check: eight looks at the running apps take {0:0.0} ms, one shared look {1:0.0} ms", eachLook, took.Elapsed.TotalMilliseconds));
            report.AppendLine("text fit: checked " + Fit.Checked + " pieces of text");
            if (Fit.Problems.Count > 0)
            {
                report.AppendLine("FAILED: text that doesn't fit its space:");
                foreach (var line in Fit.Problems) report.AppendLine("  " + line);
                rc = 1;
            }
            if (Legibility.Problems.Count > 0)
            {
                report.AppendLine("FAILED: text that's hard to read against what's behind it:");
                foreach (var line in Legibility.Problems) report.AppendLine("  " + line);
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

        // Reads the shipped layout, changes buttons, the layer and key combos, saves a copy, and reads it back.
        static int CheckLayout(string layoutPath, string outDir, StringBuilder report)
        {
            var bad = new List<string>();
            Action<bool, string> expect = delegate(bool ok, string what) { if (!ok) bad.Add(what); };
            var m = MouseLayout.Load(layoutPath);
            expect(m.Found, "layout loads" + (m.Error != null ? ": " + m.Error : ""));
            report.AppendLine("layout: set 2 " + (m.HasSet2 ? "found" : "missing") + ", layer " + (m.LayerButton ?? "none") + ", " + m.Map.Count + "/" + m.Map2.Count + " buttons");
            expect(m.LayerButton == "LT", "shipped layout holds LT for the layer (got " + (m.LayerButton ?? "none") + ")");
            expect(m.Get(1, "A") == "left" && m.Get(2, "A") == "play", "A is left click, and play/pause while holding LT");
            expect(m.Get(1, "LB") == "back" && m.Get(2, "LB") == "prev", "LB is browser back, previous track while holding LT");
            expect(m.Get(1, "Select") == "alttab" && m.Get(2, "Select") == "alttab", "Select is Alt+Tab (got " + m.Get(1, "Select") + " / " + m.Get(2, "Select") + ")");
            var ctrlShiftT = new List<long> { 0x54, 0x1000020, 0x1000021 };
            expect(MouseLayout.IdForKeys(ctrlShiftT) == "reopentab", "Ctrl+Shift+T is the reopen-tab action");
            string ctrlK = MouseLayout.IdForKeys(new List<long> { 0x4b, 0x1000021 });
            expect(ctrlK == "combo:0x1000021,0x4b", "Ctrl+K is a combo (got " + ctrlK + ")");
            expect(MouseLayout.Label(ctrlK) == "Ctrl + K", "Ctrl+K label (got " + MouseLayout.Label(ctrlK) + ")");
            expect(LeanVm.TapText("reopentab") == "Ctrl+Shift+T", "tap text (got " + LeanVm.TapText("reopentab") + ")");
            expect(LeanVm.TapToId("Ctrl+Shift+T") == "reopentab" && LeanVm.TapToId("Space") == "space" && LeanVm.TapToId("BrowserBack") == "back", "tap text reads back");
            var e = QtKeys.ByKey(WF.Keys.OemMinus);
            expect(e != null && e.Qt == 0x2d, "minus key");

            string notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");
            expect(LeanVm.TapToId(LeanVm.TapText("app:" + notepad)) == "app:" + notepad, "app tap text reads back");
            m.Map["Start"] = "app:" + notepad;
            m.Map["X"] = ctrlK;
            m.Map2["Select"] = "alttab";
            m.Map["Home"] = "app:" + notepad;
            m.Map["\u2192"] = "next";
            m.Map["LT"] = "space"; m.Map2["LT"] = "space";
            m.LayerButton = "RB";
            string copy = Path.Combine(outDir, "layout-roundtrip.amgp");
            m.SaveAs(copy);
            var r = MouseLayout.Load(copy);
            expect(r.Found, "copy loads" + (r.Error != null ? ": " + r.Error : ""));
            expect(r.LayerButton == "RB", "layer moved to RB (got " + (r.LayerButton ?? "none") + ")");
            expect(r.Get(1, "Start") == "app:" + notepad, "Start opens Notepad (got " + r.Get(1, "Start") + ")");
            expect(MouseLayout.Label(r.Get(1, "Start")).StartsWith("Open "), "app label (got " + MouseLayout.Label(r.Get(1, "Start")) + ")");
            expect(r.Get(1, "X") == ctrlK, "X keeps Ctrl+K (got " + r.Get(1, "X") + ")");
            expect(r.Get(2, "Select") == "alttab", "Select while holding is Alt+Tab (got " + r.Get(2, "Select") + ")");
            expect(r.Get(1, "Home") == "app:" + notepad, "Home opens Notepad (got " + r.Get(1, "Home") + ")");
            expect(r.Get(1, "\u2192") == "next", "D-pad right is Next track (got " + r.Get(1, "\u2192") + ")");
            expect(r.Get(1, "\u2191") != "(missing)", "D-pad up is read");
            expect(r.Get(1, "LT") == "space", "LT is Space again (got " + r.Get(1, "LT") + ")");

            report.AppendLine(bad.Count == 0 ? "layout round trip OK" : "layout round trip FAILED: " + string.Join("; ", bad));
            return bad.Count == 0 ? 0 : 1;
        }

        // The real tray panel, on screen above the taskbar: taking circles out of it and adding them back (from the
        // "more" list too, as Max did when the Defender circle overlapped the taskbar) changes its number of rows. After
        // every change, the edge next to the taskbar must stay where it was, inside the work area.
        // Opening the settings window never shows a white frame (Max, 2026-12-17: a white flash from the tray menu's
        // Open Oyster Toolkit). The real window is opened the way the menu and the gear do it (ShowSettings), as on a
        // PC with an NVIDIA driver, where it switches to the graphics card as it opens, in the dark and light themes,
        // three new windows and three reopened ones each (a flash can be occasional). A thread copies the middle of the window from the screen as fast as it can
        // while it opens: in dark mode no copy may be mostly white, and in light mode none may be blank white. Every
        // open must end with the window revealed (not left cloaked) and fully drawn.
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        static int CheckOpenFlash(Shell shell, StringBuilder report)
        {
            int rc = 0;
            bool wasNvidia = GpuDrawing.Emulate(true);
            string wasMode = Theme.Mode;
            report.AppendLine("open flash: drawing tier " + (RenderCapability.Tier >> 16) + " (0 = no graphics card here, so CI can't show a GPU-only flash; the cloak and reveal are still checked)");
            try
            {
                foreach (var mode in new[] { "Dark", "Light" })
                {
                    Theme.Mode = mode; Theme.Apply();
                    for (int round = 1; round <= 6; round++)
                    {
                        if (round % 2 == 1) shell.DropSettingsWindow();
                        var w = shell.SettingsWindow;
                        w.WindowStartupLocation = WindowStartupLocation.Manual;
                        w.Left = 40; w.Top = 40; w.Width = 1000; w.Height = 720;
                        // Where it will be, without making its window yet: a first open makes it as it opens.
                        RECT r;
                        IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                        if (h == IntPtr.Zero || !GetWindowRect(h, out r))
                        {
                            double k;
                            using (var sg = SD.Graphics.FromHwnd(IntPtr.Zero)) k = sg.DpiX / 96.0;
                            r = new RECT { Left = (int)(w.Left * k), Top = (int)(w.Top * k), Right = (int)((w.Left + w.Width) * k), Bottom = (int)((w.Top + w.Height) * k) };
                        }
                        int cw = Math.Min(400, (r.Right - r.Left) / 2), ch = Math.Min(300, (r.Bottom - r.Top) / 2);
                        var area = new SD.Rectangle((r.Left + r.Right - cw) / 2, (r.Top + r.Bottom - ch) / 2, cw, ch);
                        bool dark = mode == "Dark";
                        int shots = 0, white = 0;
                        double worst = 0;
                        bool stop = false;
                        var clock = Stopwatch.StartNew();
                        long shownAt = long.MaxValue;
                        var whenWhite = new List<string>();
                        var t = new Thread(delegate()
                        {
                            using (var bmp = new SD.Bitmap(area.Width, area.Height, SD.Imaging.PixelFormat.Format32bppArgb))
                            using (var g = SD.Graphics.FromImage(bmp))
                                while (!Volatile.Read(ref stop))
                                {
                                    try { g.CopyFromScreen(area.Left, area.Top, 0, 0, area.Size); } catch { Thread.Sleep(5); continue; }
                                    double f = FirstFrame.WhiteShare(bmp, new SD.Rectangle(0, 0, bmp.Width, bmp.Height), dark ? 235 : 253);
                                    shots++;
                                    if (f > worst) worst = f;
                                    if (dark ? f > 0.5 : f > 0.995)
                                    {
                                        white++;
                                        long at = clock.ElapsedMilliseconds - Interlocked.Read(ref shownAt);
                                        lock (whenWhite) whenWhite.Add((at > 100000 ? "before showing" : at + " ms") + " (" + f.ToString("0.00", CultureInfo.InvariantCulture) + ")");
                                    }
                                }
                        });
                        t.IsBackground = true;
                        t.Start();
                        Ui.Pump(120); // what's behind, before the window
                        Interlocked.Exchange(ref shownAt, clock.ElapsedMilliseconds);
                        shell.ShowSettings("home");
                        Ui.Pump(900);
                        Volatile.Write(ref stop, true);
                        t.Join(2000);
                        bool cloaked = FirstFrame.IsCloaked(w);
                        var root = w.Content as UIElement;
                        double op = root == null ? 1 : root.Opacity;
                        bool ok = white == 0 && shots >= 10 && !cloaked && w.IsVisible && op > 0.99;
                        report.AppendLine((ok ? "ok: " : "FAILED: ") + "open flash " + mode.ToLowerInvariant() + " open " + round + ": " + white + " white of " + shots +
                            " screen copies (whitest " + worst.ToString("0.00", CultureInfo.InvariantCulture) + "), revealed after " + FirstFrame.LastRevealMs + " ms" +
                            (whenWhite.Count > 0 ? ", white at " + string.Join(", ", whenWhite.ToArray()) : "") + ", " + FirstFrame.LastTrace +
                            (cloaked ? ", STILL CLOAKED" : "") + (op > 0.99 ? "" : ", contents at opacity " + op.ToString("0.00", CultureInfo.InvariantCulture)));
                        if (!ok) rc |= 1;
                        w.Hide();
                        Ui.Pump(150);
                    }
                }
            }
            catch (Exception ex) { report.AppendLine("FAILED: open flash: " + ex.Message); rc |= 1; }
            finally
            {
                shell.DropSettingsWindow();
                GpuDrawing.Emulate(wasNvidia);
                Theme.Mode = wasMode; Theme.Apply();
            }
            return rc;
        }

        static int CheckPanelPlace(Shell shell, StringBuilder report)
        {
            int rc = 0;
            var w = shell.BuildFlyout();
            try
            {
                w.ShowActivated = false;
                w.Left = -30000;
                w.Show();
                w.UpdateLayout();
                Ui.Settle();
                var wa = WF.Screen.PrimaryScreen.WorkingArea;
                FlyoutPlace.MoveAt(w, wa.Right - 200, wa.Bottom - 4);
                Ui.Pump(250);
                string why;
                Func<string, bool> check = delegate(string step)
                {
                    Ui.Settle();
                    Ui.Pump(250);
                    bool ok = FlyoutPlace.Check(w, out why);
                    report.AppendLine((ok ? "panel place " : "FAILED: panel place ") + step + ": " + why);
                    if (!ok) rc |= 1;
                    return ok;
                };
                check("opened");
                int first = FlyoutPlace.Height(w);
                bool grew = false, shrank = false;
                var taken = new List<Tile>();
                foreach (var t in new List<Tile>(shell.Fvm.PanelTiles))
                {
                    if (t.IsMore || taken.Count >= 5) continue;
                    int before = FlyoutPlace.Height(w);
                    shell.Fvm.RemoveFromPanel(t);
                    taken.Add(t);
                    check("without " + t.Id);
                    if (FlyoutPlace.Height(w) < before) shrank = true;
                }
                // Back in from the "more" list, the way the panel does it, then back to the circles.
                shell.Fvm.MoreOpen = true;
                check("more list open");
                foreach (var t in taken)
                {
                    int before = FlyoutPlace.Height(w);
                    shell.Fvm.AddToPanel(t);
                    check("added " + t.Id + " from the list");
                    if (FlyoutPlace.Height(w) > before) grew = true;
                }
                shell.Fvm.MoreOpen = false;
                check("back to the tiles");
                if (FlyoutPlace.Height(w) != first) { report.AppendLine("FAILED: panel place: height " + FlyoutPlace.Height(w) + " after adding everything back, was " + first); rc |= 1; }
                if (!grew || !shrank) { report.AppendLine("FAILED: panel place: the test never changed the panel's number of rows (grew " + grew + ", shrank " + shrank + ")"); rc |= 1; }
                rc |= CheckDragToMore(shell, w, check, report);
            }
            catch (Exception ex) { report.AppendLine("FAILED: panel place: " + ex.Message); rc |= 1; }
            finally { w.Close(); }
            return rc;
        }

        // Dragging circles into the "N more" circle and back out of its list, on the real panel, the way the mouse
        // handlers do it: the "more" circle lights up under the held circle, letting go takes the circle out of the
        // panel (and the count goes up), a quick second drag while it's still going in is refused instead of
        // tangling, and a circle dragged out of the list lands in the slot it's let go over. The panel stays put.
        static int CheckDragToMore(Shell shell, Window w, Func<string, bool> check, StringBuilder report)
        {
            int rc = 0;
            var fvm = shell.Fvm;
            var grid = w.FindName("TileGrid") as ItemsControl;
            var drag = grid == null ? null : grid.Tag as TileDrag;
            if (drag == null) { report.AppendLine("FAILED: drag to more: the panel has no TileGrid drag handler"); return 1; }
            Func<Tile, Point> centre = delegate(Tile t)
            {
                var c = grid.ItemContainerGenerator.ContainerFromItem(t) as FrameworkElement;
                var panel = c == null ? null : VisualTreeHelper.GetParent(c) as UIElement;
                if (c == null || panel == null) return new Point(-1, -1);
                var off = VisualTreeHelper.GetOffset(c);
                return panel.TranslatePoint(new Point(off.X + c.ActualWidth / 2, off.Y + 30), grid);
            };
            Action<string> fail = delegate(string why) { report.AppendLine("FAILED: drag to more: " + why); rc |= 1; };
            var taken = new List<Tile>();
            var was = fvm.OrderNow();
            try
            {
                // Make sure there's a "more" circle to drop on.
                if (!fvm.PanelTiles.Contains(fvm.More))
                {
                    foreach (var t in fvm.PanelTiles) if (!t.IsMore) { fvm.RemoveFromPanel(t); taken.Add(t); break; }
                    Ui.Settle();
                }
                if (!fvm.PanelTiles.Contains(fvm.More)) { fail("no more tile"); return rc; }
                for (int round = 0; round < 2; round++)
                {
                    Tile held = null;
                    foreach (var t in fvm.PanelTiles) if (!t.IsMore) { held = t; break; }
                    if (held == null) { fail("no tile left to drag"); break; }
                    string label = fvm.More.Label;
                    int rows = fvm.MoreTools.Count;
                    if (!drag.Begin(held, centre(held), false)) { fail("couldn't pick up " + held.Id); break; }
                    var target = centre(fvm.More);
                    drag.DragTo(new Point(target.X - 30, target.Y - 30));
                    drag.DragTo(target);
                    if (!fvm.More.IsDropTarget) fail("the more tile didn't light up under " + held.Id);
                    if (!held.IsDropping) fail(held.Id + " didn't shrink over the more tile");
                    drag.Release();
                    // A second drag straight away, while the first is still going in, must be refused cleanly.
                    if (drag.Dropping)
                    {
                        Tile other = null;
                        foreach (var t in fvm.PanelTiles) if (!t.IsMore && t != held) { other = t; break; }
                        if (other != null && drag.Begin(other, centre(other), false)) { fail("a drag started while " + held.Id + " was still going in"); drag.Release(); }
                    }
                    Ui.Pump(700);
                    Ui.Settle();
                    taken.Add(held);
                    if (fvm.PanelTiles.Contains(held)) fail(held.Id + " is still in the panel after dropping it on more");
                    if (fvm.InPanel(held.Id)) fail(held.Id + " isn't marked as out of the panel");
                    if (fvm.MoreTools.Count != rows + 1) fail("more list has " + fvm.MoreTools.Count + " rows, expected " + (rows + 1));
                    if (fvm.More.Label == label) fail("more tile still says " + label);
                    if (TileDrag.Active || drag.Dropping || held.IsDragging || held.IsDropping || fvm.More.IsDropTarget) fail("drag state left behind after dropping " + held.Id);
                    report.AppendLine("drag to more: dropped " + held.Id + ", tile now says " + fvm.More.Label);
                    check("dropped " + held.Id + " on more");
                }

                // Back out of the list: drag the last one taken onto the first slot.
                var back = taken[taken.Count - 1];
                fvm.MoreOpen = true;
                Ui.Settle();
                var first = fvm.PanelTiles[0];
                var at = centre(first);
                if (!drag.PickFromMore(back, at, false)) fail("couldn't drag " + back.Id + " out of the more list");
                else
                {
                    if (fvm.MoreOpen) fail("the more list stayed open while dragging " + back.Id + " out");
                    drag.DragTo(new Point(at.X + 2, at.Y + 2));
                    drag.Release();
                    Ui.Pump(400);
                    Ui.Settle();
                    if (fvm.PanelTiles.IndexOf(back) != 0) fail(back.Id + " landed in slot " + fvm.PanelTiles.IndexOf(back) + ", expected 0");
                    if (!fvm.InPanel(back.Id)) fail(back.Id + " isn't marked as in the panel");
                    if (TileDrag.Active || back.IsDragging) fail("drag state left behind after dragging " + back.Id + " out");
                    report.AppendLine("drag to more: dragged " + back.Id + " out of the list into slot 0");
                    check("dragged " + back.Id + " out of more");
                }
            }
            catch (Exception ex) { fail(ex.Message); }
            finally
            {
                fvm.MoreOpen = false;
                foreach (var t in taken) fvm.AddToPanel(t);
                fvm.RestoreOrder(was);
            }
            return rc;
        }

        // Takes a window's content out so it can be laid out at its full height (windows are limited to the screen).
        // The settings window with the thank-you card showing.
        static FrameworkElement WithThanks(Window w)
        {
            var card = w.FindName("ThanksCard") as FrameworkElement;
            if (card == null) throw new Exception("ThanksCard is missing from MainWindow.xaml");
            card.Visibility = Visibility.Visible;
            return Detach(w);
        }

        static FrameworkElement Detach(Window w)
        {
            var root = (FrameworkElement)w.Content;
            object data = w.DataContext;
            w.Content = null;
            root.DataContext = data;
            // A window with a set width (the tray panel is always 360 wide) keeps it, so the picture and the text
            // checks see the layout people really get. Left to its content's own width, the panel came out narrower
            // than on a PC, cut off on the right, and a label too wide for its circle's spot didn't show up.
            if (w.SizeToContent == SizeToContent.Height && !double.IsNaN(w.Width) && w.Width > 0)
                root.Width = Math.Max(1, w.Width - root.Margin.Left - root.Margin.Right);
            root.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
            root.SetResourceReference(TextElement.ForegroundProperty, "Ink");
            TextElement.SetFontSize(root, 14);
            return root;
        }

        // Renders at twice the size; height may be infinite (then the content's own height).
        static BitmapSource Snapshot(FrameworkElement root, double width, double height)
        {
            for (int i = 0; i < 3; i++)
            {
                Ui.Settle();
                root.Measure(new Size(width, height));
                root.Arrange(new Rect(0, 0, width, double.IsInfinity(height) ? root.DesiredSize.Height : height));
                root.UpdateLayout();
            }
            Ui.Pump(300);
            root.UpdateLayout();
            double h = double.IsInfinity(height) ? root.DesiredSize.Height : height; // includes the margin (the tray menu's shadow)
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(width * 2), (int)Math.Ceiling(h * 2), 192, 192, PixelFormats.Pbgra32);
            rtb.Render(root);
            rtb.Freeze();
            return rtb;
        }

        static void SaveSite(FrameworkElement main, FrameworkElement fly, string file, StringBuilder report)
        {
            const double W = 1200, H = 640;
            var win = Snapshot(main, 1100, 720);
            var menu = Snapshot(fly, 360, double.PositiveInfinity);

            var stage = new Grid();
            stage.Width = W; stage.Height = H;
            stage.Background = new LinearGradientBrush(Color.FromRgb(0xE6, 0xEC, 0xFF), Color.FromRgb(0xF3, 0xEC, 0xFF), 30);

            double ww = 800, wh = ww * win.PixelHeight / win.PixelWidth;
            var winImg = new Image();
            winImg.Source = win; winImg.Width = ww; winImg.Height = wh; winImg.Stretch = Stretch.Fill;
            winImg.Clip = new RectangleGeometry(new Rect(0, 0, ww, wh), 12, 12);
            var frame = new Border();
            frame.Child = winImg;
            frame.HorizontalAlignment = HorizontalAlignment.Left; frame.VerticalAlignment = VerticalAlignment.Top;
            frame.Margin = new Thickness(36, (H - wh) / 2, 0, 0);
            frame.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 34, ShadowDepth = 8, Direction = 270, Opacity = 0.16 };
            stage.Children.Add(frame);

            double mh = Math.Min(H - 24, menu.PixelHeight / 2.0), mw = mh * menu.PixelWidth / menu.PixelHeight;
            var menuImg = new Image();
            menuImg.Source = menu; menuImg.Width = mw; menuImg.Height = mh; menuImg.Stretch = Stretch.Fill;
            menuImg.HorizontalAlignment = HorizontalAlignment.Left; menuImg.VerticalAlignment = VerticalAlignment.Top;
            menuImg.Margin = new Thickness(W - mw - 18, (H - mh) / 2, 0, 0);
            stage.Children.Add(menuImg);

            var bmp = Snapshot(stage, W, H);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(file)) enc.Save(f);
            report.AppendLine("rendered " + System.IO.Path.GetFileName(file) + " " + W + "x" + H);
        }

        // A settings-page drop-down menu (the WPF ContextMenu style in Theme.xaml), opened for real over a small window,
        // for its picture and the legibility check: a checked row, a separator, a switched-off row. (A ContextMenu
        // only lives in its own popup, so it can't be laid out on a page like the other pictures.)
        static void SaveMenu(string file, StringBuilder report)
        {
            var w = new Window { Width = 320, Height = 60, Left = 30, Top = 30, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Title = "menu test" };
            var menu = new ContextMenu();
            try
            {
                w.Show();
                menu.Items.Add(new MenuItem { Header = "Steam Big Picture", IsCheckable = true, IsChecked = true });
                menu.Items.Add(new MenuItem { Header = "Click a window to add it\u2026" });
                menu.Items.Add(new Separator());
                menu.Items.Add(new MenuItem { Header = "Discord" });
                menu.Items.Add(new MenuItem { Header = "Open the app first, then add it here", IsEnabled = false });
                menu.PlacementTarget = w;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.IsOpen = true;
                Ui.Pump(400);
                menu.UpdateLayout();
                int width = (int)Math.Ceiling(menu.ActualWidth), height = (int)Math.Ceiling(menu.ActualHeight);
                if (width < 20 || height < 20) { Legibility.Problems.Add(Path.GetFileName(file) + ": the menu didn't open (" + width + "x" + height + ")"); return; }
                var rtb = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
                rtb.Render(menu);
                var behind = Application.Current.Resources["BgWin"] as SolidColorBrush;
                Legibility.Check(menu, rtb, Path.GetFileName(file), behind != null ? behind.Color : Colors.White);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (var f = File.Create(file)) enc.Save(f);
                report.AppendLine("rendered " + Path.GetFileName(file) + " " + width + "x" + height);
            }
            catch (Exception ex) { Legibility.Problems.Add(Path.GetFileName(file) + ": couldn't show the menu (" + ex.Message + ")"); }
            finally { menu.IsOpen = false; w.Close(); }
        }

        static void Save(FrameworkElement root, double width0, string file, StringBuilder report)
        {
            for (int i = 0; i < 3; i++)
            {
                Ui.Settle();
                root.Measure(new Size(width0, double.PositiveInfinity));
                root.Arrange(new Rect(new Point(0, 0), root.DesiredSize));
                root.UpdateLayout();
            }
            Ui.Pump(300);
            root.UpdateLayout();
            // The whole box, margins included: the panel's shadow lives in its margin, and the picture is drawn from
            // the margin's outer edge, so leaving it out cut that much off the right of every panel picture.
            int width = (int)Math.Ceiling(root.ActualWidth + root.Margin.Left + root.Margin.Right);
            int height = (int)Math.Ceiling(root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
            // Twice the pixels, so the pictures stay sharp on the website.
            var rtb = new RenderTargetBitmap(Math.Max(1, width * 2), Math.Max(1, height * 2), 192, 192, PixelFormats.Pbgra32);
            rtb.Render(root);
            var behind = Application.Current.Resources["BgWin"] as SolidColorBrush;
            Legibility.Check(root, rtb, Path.GetFileName(file), behind != null ? behind.Color : Colors.White);
            Fit.Check(root, Path.GetFileName(file));
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(file)) enc.Save(f);
            report.AppendLine("rendered " + System.IO.Path.GetFileName(file) + " " + width + "x" + height);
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
        // How briskly the page follows the wheel or touchpad. The page moves like a weight on a spring that stops
        // without bouncing (critically damped), so its speed never jumps: a new notch while it's still gliding
        // adds to the speed it already has instead of starting over, and every glide eases in and out. A wheel
        // notch settles in about a fifth of a second, like Windows 11's own Settings; a touchpad, which already
        // sends small steady steps, only gets its edges softened so the page stays right under the fingers.
        const double WheelPace = 26;   // per second
        const double PadPace = 55;

        // The page sits on whole pixels so text stays sharp. Left alone, the spring's long tail would creep: a pixel,
        // a pause, a pixel, a longer pause. So the last few pixels go at this steady speed (px per second) and stop.
        const double LastSpeed = 72, LastPixels = 8;
        const int QuietMs = 50;        // no wheel or touchpad step for this long: the glide is on its way to its end

        class Glide
        {
            public double Target, Set, Speed, Pace;
            public int At;
        }
        static readonly System.Collections.Generic.Dictionary<System.Windows.Controls.ScrollViewer, Glide> glides =
            new System.Collections.Generic.Dictionary<System.Windows.Controls.ScrollViewer, Glide>();
        static System.Func<bool> allowed;
        static System.TimeSpan last;
        static bool ticking;
        static double usualMs = 1000.0 / 60; // how long this screen's frames take, from the last ones seen
        static int lastMoved = System.Environment.TickCount - 60000;
        // Frame times since the last report (see Report).
        static int frames, late, slow;
        static double frameMs, worstMs;

        // True while a page glides and just after, between two flicks of the wheel: work that can wait should.
        public static bool Moving { get { return ticking || System.Environment.TickCount - lastMoved < 300; } }

        // How well scrolling kept up with the screen since the last call, for the log; null when nothing scrolled.
        public static string Report()
        {
            if (frames == 0) return null;
            string text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "scrolling: {0} frames, {1:0.0} ms average, {2:0.0} ms worst, {3} over 12 ms, {4} over 25 ms",
                frames, frameMs / frames, worstMs, late, slow);
            frames = late = slow = 0; frameMs = worstMs = 0;
            return text;
        }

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
            g.At = System.Environment.TickCount;
            // A touchpad sends many small steps; a wheel sends whole notches of 120.
            g.Pace = e.Delta % 120 != 0 ? PadPace : WheelPace;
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

        // One step of the spring, worked out exactly for the time that passed (so a late frame catches up to where
        // the page should be instead of slowing down): 'x' is the distance from the target, 'v' the speed.
        public static void Step(ref double x, ref double v, double pace, double seconds)
        {
            double e = System.Math.Exp(-pace * seconds);
            double k = v + pace * x;
            x = (x + k * seconds) * e;
            v = (v - pace * k * seconds) * e;
        }

        // Moves the page one frame along: the spring, and once no more input is coming ('ending') a steady last few
        // pixels to a clean stop.
        static void Advance(ref double pos, ref double v, double target, double pace, double seconds, bool ending)
        {
            double away = target - pos, was = v, x = -away;
            Step(ref x, ref v, pace, seconds);
            double next = target + x;
            if (ending && System.Math.Abs(away) <= LastPixels && was * away >= 0)
            {
                double least = LastSpeed * seconds;
                bool slowNow = System.Math.Abs(next - pos) < least;
                if (slowNow && System.Math.Abs(away) <= least) { pos = target; v = 0; return; }
                if (slowNow) next = pos + System.Math.Sign(away) * least;
                if (System.Math.Abs(v) < LastSpeed) v = System.Math.Sign(away) * LastSpeed;
            }
            pos = next;
        }

        static void Tick(object sender, System.EventArgs args)
        {
            var re = args as System.Windows.Media.RenderingEventArgs;
            var now = re != null ? re.RenderingTime : System.TimeSpan.FromMilliseconds(System.Environment.TickCount);
            if (now == last) return; // the same frame reported twice
            // The frame's own time (when it will be on screen), not when this code happens to run, so the steps
            // are even. A long stall (the window was dragged, the PC was busy) counts as one ordinary frame.
            double ms = last == System.TimeSpan.Zero ? usualMs : (now - last).TotalMilliseconds;
            if (last != System.TimeSpan.Zero)
            {
                frames++; frameMs += ms;
                if (ms > worstMs) worstMs = ms;
                if (ms > 12) late++;
                if (ms > 25) slow++;
            }
            if (ms > 100) ms = usualMs;
            if (ms < 25) usualMs = ms;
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
                double next = g.Set, v = g.Speed;
                Advance(ref next, ref v, target, g.Pace, ms / 1000, System.Environment.TickCount - g.At > QuietMs);
                // Never run past either end of the page.
                if (next < 0 || next > max) { next = System.Math.Max(0, System.Math.Min(max, next)); v = 0; }
                if (System.Math.Abs(next - target) < 0.4 && System.Math.Abs(v) < 30) { next = target; v = 0; done.Add(sv); }
                g.Set = next;
                g.Speed = v;
                sv.ScrollToVerticalOffset(next);
            }
            foreach (var sv in done) glides.Remove(sv);
            if (glides.Count == 0)
            {
                System.Windows.Media.CompositionTarget.Rendering -= Tick;
                ticking = false;
                lastMoved = System.Environment.TickCount;
            }
        }

        // CI check of the motion: null when it's right, otherwise what's wrong.
        public static string SelfTest()
        {
            // One wheel notch (48 px) at 60 frames a second: always forward, never past the spot, settled in 0.4 s.
            double x = -48, v = 0, before = -48;
            int settled = -1;
            for (int f = 1; f <= 60; f++)
            {
                Step(ref x, ref v, WheelPace, 1 / 60.0);
                if (x < before - 1e-9) return "a wheel notch moved backwards at frame " + f;
                if (x > 1e-6) return "a wheel notch ran past its spot";
                before = x;
                if (settled < 0 && x > -0.5) settled = f;
            }
            if (settled < 0 || settled > 24) return "a wheel notch took " + (settled < 0 ? "over a second" : (settled * 1000 / 60) + " ms") + " to settle";
            // Four quick notches 40 ms apart: the page speeds up and slows down without jumps.
            double pos = 0, target = 0, last = 0, lastStep = 0, worst = 0;
            v = 0;
            for (int f = 0; f < 60; f++)
            {
                double t = f / 60.0;
                if (f == 0 || (t >= 0.04 && t - 1 / 60.0 < 0.04) || (t >= 0.08 && t - 1 / 60.0 < 0.08) || (t >= 0.12 && t - 1 / 60.0 < 0.12)) target += 48;
                x = pos - target;
                Step(ref x, ref v, WheelPace, 1 / 60.0);
                pos = target + x;
                double stepPx = pos - last;
                if (f > 0) worst = System.Math.Max(worst, System.Math.Abs(stepPx - lastStep));
                lastStep = stepPx; last = pos;
            }
            if (worst > 6) return string.Format(System.Globalization.CultureInfo.InvariantCulture, "quick notches jolt the page: speed changes by {0:0.0} px between frames", worst);
            // Where the page is after 0.1 s doesn't depend on the screen's refresh rate.
            double a = -48, va = 0, b = -48, vb = 0;
            for (int f = 0; f < 5; f++) Step(ref a, ref va, WheelPace, 1 / 50.0);
            for (int f = 0; f < 10; f++) Step(ref b, ref vb, WheelPace, 1 / 100.0);
            if (System.Math.Abs(a - b) > 0.05) return "the glide runs at a different pace at 50 and 100 frames a second";
            // On whole pixels, at any refresh rate, the page keeps moving until it stops: no pixel-pause-pixel creep.
            foreach (int hz in new[] { 60, 75, 120, 144, 165, 240 })
            {
                double at = 0, speed = 0, still = 0, longest = 0;
                int shown = 0, f = 0;
                for (; f < hz && at != 48; f++)
                {
                    Advance(ref at, ref speed, 48, WheelPace, 1.0 / hz, f * 1000 / hz > QuietMs);
                    int px = (int)System.Math.Floor(at + 0.5);
                    if (px < shown || px > 48) return "a notch overshoots or moves back at " + hz + " Hz";
                    still = px == shown ? still + 1000.0 / hz : 0;
                    if (shown > 0 && px != 48 && still > longest) longest = still;
                    shown = px;
                }
                if (at != 48 || f * 1000 / hz > 300) return "a notch takes over 0.3 s to stop at " + hz + " Hz";
                if (longest > 20) return string.Format(System.Globalization.CultureInfo.InvariantCulture, "the page pauses for {0:0} ms before it stops at {1} Hz", longest, hz);
            }
            return null;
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
