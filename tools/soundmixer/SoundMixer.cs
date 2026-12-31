// Sound Mixer  (part of Oyster Toolkit)
// ---------------------------------------------------------------------------
// A volume mixer that lives in the tray. Click the speaker icon to set the volume of each app on its
// own, send an app to different speakers or headphones, switch the output for everything, and see
// what is playing. Plus things Windows doesn't do:
//   - shortcuts that change the volume of the app in front, mute it, or switch to the next output
//   - scroll on the tray icon to change the volume, middle-click to mute
//   - apps keep the volume you gave them the next time they make sound
//   - pin outputs (headphones, a TV) to switch to them automatically when they connect
//   - the microphone right below, plus one shortcut that mutes every microphone in every app, with a
//     small pill on screen while it's off (this used to be the separate Mic Mute tool)
//
//   - what's playing at the top, with play, pause and skip, like the card in Windows 11's volume flyout;
//     click it to go to the browser tab or window that's playing
//
// It only changes volumes and outputs in Windows; it doesn't record, read or send any audio and
// never goes online.
//
// settings.ini next to this program (the toolkit tray app edits it; you can too; changes apply within a second):
//   ShowTrayIcon=true             the speaker icon in the tray (turn off to use only shortcuts)
//   ReplaceWindowsIcon=false      pin the speaker icon on the taskbar and hide Windows' own volume icon
//   KeepIconInView=true           keep the icon next to the clock, not under the ^ arrow (Windows 11)
//   ShowMic=true                  the microphone row
//   RememberVolumes=true          apps get back the volume they had last time
//   ScrollOnTray=true             scroll on the tray icon to change the volume
//   MiddleClickMutes=true         middle-click the tray icon to mute
//   ScrollStep=2                  percent per scroll notch
//   HotkeyStep=5                  percent per shortcut press
//   AppVolumeUp=Ctrl+Alt+PageUp   louder for the app in front (Windows Forms key names, joined with +; empty = none)
//   AppVolumeDown=Ctrl+Alt+PageDown
//   AppMute=Ctrl+Alt+End          mute or unmute the app in front
//   NextOutput=Ctrl+Alt+Insert    switch everything to the next output
//   OpenMixer=                    open the mixer
//   ShowOsd=true                  show a small panel when a shortcut changes something
//   VolumeSound=true              play Windows' volume sound when you change the main volume, like Windows does
//   SliderColors=Accent           slider colours: Accent, Ocean, Sunset, Aurora, Forest, Graphite or #RRGGBB
//   SliderStyle=AppColors         AppColors (shown as Pills, the default) or Standard (shown as Classic)
//   GlassPanel=true               a frosted glass background with soft pools of color behind the rows
//   HiddenApps=                   apps left out of the list (right-click an app, Hide from mixer): key>name>path, joined with |
//   HiddenOutputs=                outputs left out of every list (right-click an output, Hide from list): id>name>, joined with |
//   HiddenInputs=                 microphones left out of the microphone list (right-click one, Hide from list): id>name>, joined with |
//   OutputNames=                  names you gave outputs (right-click an output, Rename): id>name>Windows' name, joined with |
//   PreferredOutputs=             pinned outputs, best first (device ids joined with |)
//   MicHotkey=Ctrl+Alt+M          mute or unmute every microphone (empty = no shortcut)
//   MicMode=Toggle|HoldToTalk     press to mute and unmute, or stay muted except while you hold the shortcut
//   MicIndicator=true             a small pill on screen while the microphone is off
//   MicIndicatorPlace=Top|Bottom  where the pill goes on your main screen
//   MicSound=true                 a soft click when it changes
//   MicTrayIcon=false             a microphone icon of its own in the tray (click to mute or unmute)
//   MicStartMuted=false           be muted when you sign in
//   MicLock=false                 keep the microphone at MicLockLevel: if an app or Windows changes it, put it back
//   MicLockLevel=85               the level to keep (percent)
//   MicLockDevice=                the microphone the lock is for (device id; the default microphone when it was locked)
//   MicLog=true                   keep a short history of microphone level changes, with the app that likely made each
//   MicLogClearedAt=              changes before this time (yyyy-MM-ddTHH:mm:ss) are cleared from the history
//   MediaCard=true                what's playing, at the top of the mixer, like Windows' own media card
//   MediaGlow=true                a soft glow around that card while the pointer is on it (from Media Tab Jump)
//   GlowStyle=White               the glow's colours: Shift, Accent, Sunset, Ocean or White
//   GlowColor=#3B6CF6             the colour GlowStyle=Accent uses
//   GlowBrightness=100            10 to 150 (percent)
//   GlowSize=100                  50 to 200 (percent)
//   SplitWebApps=false            give every web app installed in Chrome, Edge or Brave its own slider (each runs in a
//                                 separate copy of its browser: sign in there once; uses more memory). Off moves them back.
//   WebAppLinks=true              a link to a web app with its own slider, opened from another app, moves into that web app's
//                                 window (the browser tab it opened in is closed)
// WebApps\<id>\: a web app with its own slider (app.ini, its icon, and the browser profile it runs in).
// volumes.ini: the volume each app had last time (RememberVolumes). status.ini: written for the toolkit tray app.
// mic-changes.txt: the microphone level history (MicLog), newest last.
// The tray app mutes the microphone with the named events Local\SoundMixer_MicToggle, _MicMute and _MicUnmute.
//
// Options:  --exit                       close the running copy
//           --open                       open the mixer of the running copy
//           --set-output <id or name>    make a device the default output for everything, then quit
//           --web-apps-back              move every web app with its own slider back into its browser (the uninstaller)
//           --rescaled <pid> <dpi>       started again by the running copy for a new display scaling (ScreenScale)
//           --selftest <folder>          draw the mixer with sample data into PNG files (used by CI)
//
// Built by Build.ps1 with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5) and WPF.
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using SD = System.Drawing;
using SD2 = System.Drawing.Drawing2D;
#if MEDIACARD
using WMC = Windows.Media.Control;
#endif

namespace SoundMixer
{
    // ======================================================================
    // Entry point
    // ======================================================================

    static class Program
    {
        public static string Dir;
        static string logPath;

        [STAThread]
        static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoundMixer");

            if (first == "--exit") { Signal("Exit"); return 0; }
            if (first == "--selftest") return SelfTest.Run(args.Length > 1 ? args[1] : ".");
            if (first == "--policy") return SystemIcon.Helper(args);
            if (first == "--web-apps-back") { foreach (var w in WebApps.All()) WebApps.Merge(w); return 0; }
            if (first == "--set-output") return SetOutput(args.Length > 1 ? string.Join(" ", args, 1, args.Length - 1) : "");

            // Started again for a new display scaling: the old copy closes first.
            if (first == "--rescaled" && args.Length > 2)
            {
                int old;
                if (int.TryParse(args[1], out old)) { try { using (var p = Process.GetProcessById(old)) p.WaitForExit(15000); } catch { } }
                int.TryParse(args[2], out ScreenScale.StartedFor);
            }

            bool created;
            var mutex = new Mutex(true, "Local\\SoundMixer", out created);
            if (!created)
            {
                if (first == "--rescaled") return 0; // something else already started it again
                Signal("Open"); // a second start (from the Start menu, say) opens the mixer of the one running
                return 0;
            }

            try { Directory.CreateDirectory(Dir); } catch { }
            logPath = Path.Combine(Dir, "log.txt");
            CleanLogs();
            Log("Started.");
            try
            {
                Tips.Defaults();
                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Log("Drawn for " + ScreenScale.Percent(ScreenScale.Own()) + " display scaling; the screen is at " + ScreenScale.Percent(ScreenScale.MainScreen()) + ".");
                SmoothScroll.Install(delegate { return Look.Motion && SystemParameters.ClientAreaAnimation; });
                var mixer = new Mixer(first == "--open");
                app.Run();
                GC.KeepAlive(mixer);
            }
            catch (Exception ex) { Log("Error: " + ex); return 1; }
            finally { GC.KeepAlive(mutex); }
            return 0;
        }

        static bool Signal(string what)
        {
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

        static int SetOutput(string want)
        {
            want = want.Trim().Trim('"');
            if (want.Length == 0) { Console.Error.WriteLine("Give a device id or name."); return 2; }
            var all = Audio.Devices(Audio.Render, false);
            DeviceInfo hit = all.FirstOrDefault(d => d.Id.Equals(want, StringComparison.OrdinalIgnoreCase))
                          ?? all.FirstOrDefault(d => d.Name.Equals(want, StringComparison.OrdinalIgnoreCase))
                          ?? all.FirstOrDefault(d => d.Name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
            if (hit == null) return 1;
            Audio.SetDefault(hit.Id);
            return 0;
        }

        static readonly object gate = new object();
        // A sign-in token or key inside a web address (some players put the whole address in their sound's name) never
        // goes in the log.
        internal static string NoSecrets(string text)
        {
            return System.Text.RegularExpressions.Regex.Replace(text ?? "", @"([\w-]*(?:token|api_?key|password|secret|signature)[\w-]*=)[^&\s""'|>]+", "$1(removed)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        // Cleans logs written before version 1.86, which could hold one.
        static void CleanLogs()
        {
            foreach (var f in new[] { logPath, logPath + ".old" })
            {
                try
                {
                    if (!File.Exists(f)) continue;
                    string was = File.ReadAllText(f), now = NoSecrets(was);
                    if (now != was) File.WriteAllText(f, now);
                }
                catch { }
            }
        }

        public static void Log(string text)
        {
            if (logPath == null) return;
            text = NoSecrets(text);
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

    // ======================================================================
    // Settings files
    // ======================================================================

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
                    int eq = line.IndexOf('=');
                    if (line.StartsWith("#") || line.StartsWith(";") || eq <= 0) continue;
                    d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return d;
        }

        // Changes or adds keys, keeping the other lines and comments as they are.
        public static void Update(string path, Dictionary<string, string> values)
        {
            var lines = new List<string>();
            try { if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path)); } catch { }
            var left = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                int eq = t.IndexOf('=');
                if (t.StartsWith("#") || eq <= 0) continue;
                string k = t.Substring(0, eq).Trim();
                string v;
                if (left.TryGetValue(k, out v)) { lines[i] = k + "=" + v; left.Remove(k); }
            }
            foreach (var kv in left) lines.Add(kv.Key + "=" + kv.Value);
            try { File.WriteAllLines(path, lines.ToArray()); } catch (Exception ex) { Program.Log("Couldn't save " + Path.GetFileName(path) + ": " + ex.Message); }
        }

        public static string Get(Dictionary<string, string> d, string key, string fallback)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : fallback;
        }

        public static bool Bool(Dictionary<string, string> d, string key, bool fallback)
        {
            string v;
            if (!d.TryGetValue(key, out v)) return fallback;
            v = v.ToLowerInvariant();
            if (v == "true" || v == "1" || v == "yes" || v == "on") return true;
            if (v == "false" || v == "0" || v == "no" || v == "off") return false;
            return fallback;
        }

        public static int Int(Dictionary<string, string> d, string key, int fallback, int min, int max)
        {
            int n;
            string v;
            if (!d.TryGetValue(key, out v) || !int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return fallback;
            return Math.Max(min, Math.Min(max, n));
        }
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
                            // The microphone's own icon ("Microphone on/off") stays where you put it: under the ^ arrow
                            // unless you drag it out. Before 1.54 it was pinned along with the speaker, so it is put
                            // back under the arrow once.
                            string tip = k.GetValue("InitialTooltip") as string ?? "";
                            if (tip.StartsWith("Microphone", StringComparison.OrdinalIgnoreCase))
                            {
                                if (cur == 1 && !MicUnpinnedOnce())
                                {
                                    k.SetValue("IsPromoted", 0, RegistryValueKind.DWord);
                                    if (log != null) log("Put the microphone tray icon back under the ^ arrow (once; drag it out to keep it by the clock).");
                                    n++;
                                }
                                continue;
                            }
                            if (cur == 1) continue;
                            k.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                            n++;
                        }
                }
            }
            catch (Exception ex) { if (log != null) log("Couldn't keep the tray icon next to the clock: " + ex.Message); }
            return n;
        }

        // Remembers that the microphone icon was put back under the arrow, so it's done only once.
        static bool MicUnpinnedOnce()
        {
            try
            {
                string f = Path.Combine(Program.Dir ?? "", "mic-icon-unpinned.txt");
                if (File.Exists(f)) return true;
                File.WriteAllText(f, "The microphone tray icon was moved back under the ^ arrow once (Sound Mixer 1.54).");
            }
            catch { }
            return false;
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

    class Settings
    {
        public bool ShowTray = true, ReplaceWindows = false, ShowMic = true, Remember = true, ScrollOnTray = true, MiddleMutes = true, Osd = true, SliderGlow = false, VolumeSound = true, KeepInView = true;
        public string SliderColors = "Accent";
        public bool Pills, GlassPanel;
        public int ScrollStep = 2, HotkeyStep = 5;
        public string AppUp = "Ctrl+Alt+PageUp", AppDown = "Ctrl+Alt+PageDown", AppMute = "Ctrl+Alt+End", NextOutput = "Ctrl+Alt+Insert", OpenMixer = "";
        public List<string> Preferred = new List<string>();
        // The microphone shortcut and its pill.
        public string MicHotkey = "Ctrl+Alt+M";
        public bool MicHold, MicPill = true, MicPillBottom, MicSound = true, MicTray, MicStartMuted;
        // Keeping the microphone level, and its history.
        public bool MicLock, MicLog = true;
        public int MicLockLevel = -1;
        public string MicLockDevice = "", MicLogClearedAt = "";
        // The media card and its glow.
        public bool MediaCard = true, MediaGlow = true;
        public bool SplitWebApps, WebAppLinks = true;
        public string GlowStyle = "White", GlowColor = "";
        public int GlowBrightness = 100, GlowSize = 100;
        // Apps hidden from the list: each is { key, name, path }. Their volume isn't touched.
        public List<string[]> HiddenApps = new List<string[]>();
        public HashSet<string> HiddenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Outputs left out of every list (Steam's virtual speakers, say): each is { id, name, "" }. Windows' default
        // output always shows.
        public List<string[]> HiddenOutputs = new List<string[]>();
        public HashSet<string> HiddenOutputIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Microphones left out of the microphone list, the same way. Windows' default microphone always shows.
        public List<string[]> HiddenInputs = new List<string[]>();
        public HashSet<string> HiddenInputIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Names you gave outputs (right-click, Rename): device id -> name.
        public Dictionary<string, string> OutputNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string PathOf { get { return Path.Combine(Program.Dir, "settings.ini"); } }

        public static Settings Load()
        {
            var d = Ini.Read(PathOf);
            var s = new Settings();
            s.ShowTray = Ini.Bool(d, "ShowTrayIcon", true);
            s.ReplaceWindows = Ini.Bool(d, "ReplaceWindowsIcon", false);
            s.ShowMic = Ini.Bool(d, "ShowMic", true);
            s.Remember = Ini.Bool(d, "RememberVolumes", true);
            s.ScrollOnTray = Ini.Bool(d, "ScrollOnTray", true);
            s.MiddleMutes = Ini.Bool(d, "MiddleClickMutes", true);
            s.Osd = Ini.Bool(d, "ShowOsd", true);
            s.VolumeSound = Ini.Bool(d, "VolumeSound", true);
            s.KeepInView = Ini.Bool(d, "KeepIconInView", true);
            s.SliderColors = Ini.Get(d, "SliderColors", "Accent");
            s.Pills = !Ini.Get(d, "SliderStyle", "AppColors").Equals("Standard", StringComparison.OrdinalIgnoreCase);
            s.GlassPanel = Ini.Bool(d, "GlassPanel", true); // on unless you turn it off (2026-12-15)
            s.ScrollStep = Ini.Int(d, "ScrollStep", 2, 1, 20);
            s.HotkeyStep = Ini.Int(d, "HotkeyStep", 5, 1, 25);
            s.AppUp = Ini.Get(d, "AppVolumeUp", s.AppUp);
            s.AppDown = Ini.Get(d, "AppVolumeDown", s.AppDown);
            s.AppMute = Ini.Get(d, "AppMute", s.AppMute);
            s.NextOutput = Ini.Get(d, "NextOutput", s.NextOutput);
            s.OpenMixer = Ini.Get(d, "OpenMixer", s.OpenMixer);
            foreach (var id in Ini.Get(d, "PreferredOutputs", "").Split('|'))
                if (id.Trim().Length > 0 && !s.Preferred.Contains(id.Trim())) s.Preferred.Add(id.Trim());
            s.MicHotkey = Ini.Get(d, "MicHotkey", s.MicHotkey);
            s.MicHold = Ini.Get(d, "MicMode", "Toggle").Equals("HoldToTalk", StringComparison.OrdinalIgnoreCase);
            s.MicPill = Ini.Bool(d, "MicIndicator", true);
            s.MicPillBottom = Ini.Get(d, "MicIndicatorPlace", "Top").Equals("Bottom", StringComparison.OrdinalIgnoreCase);
            s.MicSound = Ini.Bool(d, "MicSound", true);
            s.MicTray = Ini.Bool(d, "MicTrayIcon", false);
            s.MicStartMuted = Ini.Bool(d, "MicStartMuted", false);
            s.MicLock = Ini.Bool(d, "MicLock", false);
            s.MicLockLevel = Ini.Int(d, "MicLockLevel", -1, -1, 100);
            s.MicLockDevice = Ini.Get(d, "MicLockDevice", "");
            s.MicLog = Ini.Bool(d, "MicLog", true);
            s.MicLogClearedAt = Ini.Get(d, "MicLogClearedAt", "");
            s.MediaCard = Ini.Bool(d, "MediaCard", true);
            s.MediaGlow = Ini.Bool(d, "MediaGlow", true);
            s.GlowStyle = Ini.Get(d, "GlowStyle", "White");
            s.GlowColor = Ini.Get(d, "GlowColor", "");
            s.GlowBrightness = Ini.Int(d, "GlowBrightness", 100, 10, 150);
            s.GlowSize = Ini.Int(d, "GlowSize", 100, 50, 200);
            s.SplitWebApps = Ini.Bool(d, "SplitWebApps", false);
            s.WebAppLinks = Ini.Bool(d, "WebAppLinks", true);
            s.HiddenApps = ParseHidden(Ini.Get(d, "HiddenApps", ""));
            foreach (var h in s.HiddenApps)
            {
                s.HiddenKeys.Add(h[0]);
                if (Glyphs.LooksPlayed(h[1])) h[1] = Glyphs.AppName(h[2].Length > 0 ? h[2] : h[0]); // saved by 1.85 or older
            }
            s.HiddenOutputs = ParseHidden(Ini.Get(d, "HiddenOutputs", ""));
            foreach (var h in s.HiddenOutputs) s.HiddenOutputIds.Add(h[0]);
            s.HiddenInputs = ParseHidden(Ini.Get(d, "HiddenInputs", ""));
            foreach (var h in s.HiddenInputs) s.HiddenInputIds.Add(h[0]);
            foreach (var h in ParseHidden(Ini.Get(d, "OutputNames", ""))) if (h[1] != h[0]) s.OutputNames[h[0]] = h[1];
            return s;
        }

        // HiddenApps=key>name>path|key>name>path. Neither | nor > can be in a program's path or an app id.
        public static List<string[]> ParseHidden(string v)
        {
            var list = new List<string[]>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in (v ?? "").Split('|'))
            {
                var f = entry.Split('>');
                string key = f[0].Trim();
                if (key.Length == 0 || !seen.Add(key)) continue;
                string name = f.Length > 1 && f[1].Trim().Length > 0 ? f[1].Trim() : key;
                list.Add(new[] { key, name, f.Length > 2 ? f[2].Trim() : "" });
            }
            return list;
        }

        public static string JoinHidden(List<string[]> list)
        {
            Func<string, string> clean = t => (t ?? "").Replace('|', ' ').Replace('>', ' ').Trim();
            return string.Join("|", list.Select(h => clean(h[0]) + ">" + clean(h[1]) + ">" + clean(h[2])).ToArray());
        }

        public static void Save(string key, string value)
        {
            var d = new Dictionary<string, string>();
            d[key] = value;
            Ini.Update(PathOf, d);
        }

        public static void SaveMany(Dictionary<string, string> pairs) { Ini.Update(PathOf, pairs); }

        public static void SavePreferred(List<string> ids)
        {
            var d = new Dictionary<string, string>();
            d["PreferredOutputs"] = string.Join("|", ids.ToArray());
            Ini.Update(PathOf, d);
        }
    }

    // ======================================================================
    // Look: light or dark and the accent colour, following the toolkit's choice
    // ======================================================================

    static class Look
    {
        public static bool Dark;
        public static bool Motion = true;
        public static Color Accent = Color.FromRgb(0x3B, 0x6C, 0xF6);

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

        public static bool TaskbarDark() { return !RegLight("SystemUsesLightTheme"); }

        static Color WindowsAccent()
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

        static Color Parse(string hex, Color fallback)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return fallback; }
        }

        public static double Luma(Color c) { return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0; }

        // Text colours that read (WCAG contrast, 4.5 to 1 is the bar for text), as in the tray app's Theme.
        static double Lin(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        static double Luminance(Color c) { return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B); }
        static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }
        static Color Readable(Color fg, Color bg, double need)
        {
            Color to = Luminance(bg) > 0.18 ? Colors.Black : Colors.White;
            for (int i = 0; i < 40 && Contrast(fg, bg) < need; i++) fg = Mix(fg, to, 0.05);
            return fg;
        }

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        public static SolidColorBrush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        // Reads the toolkit's Theme (System, Light, Dark) and Accent (Windows or #RRGGBB).
        public static void FromToolkit()
        {
            var d = Ini.Read(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OysterToolkit", "settings.ini"));
            string mode = Ini.Get(d, "Theme", "System");
            string accent = Ini.Get(d, "Accent", "Windows");
            Motion = Ini.Bool(d, "Motion", true);
            tint = ModernMenuRenderer.TintAmount(Ini.Get(d, "Tint", "Soft"));
            bool dark = mode == "Dark" || (mode != "Light" && !RegLight("AppsUseLightTheme"));
            Apply(dark, accent == "Windows" ? WindowsAccent() : Parse(accent, Color.FromRgb(0x3B, 0x6C, 0xF6)));
        }

        public static void Apply(bool dark, Color accent)
        {
            Dark = dark;
            if (dark && Luma(accent) < 0.18) accent = Mix(accent, Colors.White, 0.3);
            Accent = accent;
            var r = Application.Current.Resources;
            string[] keys = { "Bg", "Card", "Line", "Ink", "Ink2", "Mut", "Soft", "Off", "Rail", "Chip" };
            string[] light = { "#FBFBFD", "#FFFFFF", "#E4E4EB", "#1B1B21", "#3B3B45", "#6B6B76", "#EEEEF3", "#C4C4CE", "#E7E7EE", "#F0F0F5" };
            string[] darkc = { "#232329", "#2C2C33", "#3A3A43", "#F2F2F5", "#D2D2DA", "#9C9CA8", "#35353D", "#5A5A63", "#3A3A42", "#303037" };
            for (int i = 0; i < keys.Length; i++) r[keys[i]] = Brush(Parse(dark ? darkc[i] : light[i], Colors.Magenta));
            // Muted and accent-coloured text read on every surface they sit on (the soft grey of chips, cards, the
            // panel, and the glass look's tinted panel), in both themes and with any accent.
            // The last is the header under its accent wash at full strength, as the glass look shows it over its own
            // pools of colour (the wash now always starts at the panel's top, so the header text sits on its deepest part).
            Color[] surfaces = { Parse(dark ? darkc[0] : light[0], Colors.White), Parse(dark ? darkc[1] : light[1], Colors.White), Parse(dark ? darkc[6] : light[6], Colors.White),
                                 Mix(accent, Parse(dark ? darkc[0] : light[0], Colors.White), dark ? 0.70 : 0.75) };
            Func<Color, Color> legible = delegate(Color c) { foreach (var bgc in surfaces) c = Readable(c, bgc, 5.0); return c; };
            r["Mut"] = Brush(legible(((SolidColorBrush)r["Mut"]).Color));
            r["Ink2"] = Brush(legible(((SolidColorBrush)r["Ink2"]).Color));
            r["AccentText"] = Brush(legible(dark ? Mix(accent, Colors.White, 0.35) : accent));
            // WPF's built-in control styles colour their text with Windows' classic system colours, which stay black
            // in the dark theme: point them at the theme's own, so text in any control follows light and dark.
            var ink = (SolidColorBrush)r["Ink"]; var mut = (SolidColorBrush)r["Mut"];
            r[SystemColors.ControlTextBrushKey] = ink; r[SystemColors.WindowTextBrushKey] = ink; r[SystemColors.MenuTextBrushKey] = ink;
            r[SystemColors.InfoTextBrushKey] = ink; r[SystemColors.GrayTextBrushKey] = mut;
            r[SystemColors.ControlTextColorKey] = ink.Color; r[SystemColors.WindowTextColorKey] = ink.Color; r[SystemColors.MenuTextColorKey] = ink.Color;
            r[SystemColors.InfoTextColorKey] = ink.Color; r[SystemColors.GrayTextColorKey] = mut.Color;
            Color bg = Parse(dark ? darkc[0] : light[0], Colors.White);
            r["Accent"] = Brush(accent);
            r["AccentSoft"] = Brush(Mix(accent, bg, dark ? 0.55 : 0.62));
            r["AccentInk"] = Brush(Luma(accent) > 0.62 ? Color.FromRgb(0x1B, 0x1B, 0x21) : Colors.White);
            // A wash of the accent behind the output, fading into the panel. It always starts at the top of the mixer
            // panel: the media cards show their own artwork now, so the wash no longer runs down through them.
            // The toolkit's tray panel draws the same wash (Theme.FlyoutWash in OysterToolkit.cs): keep the numbers in step.
            // The toolkit's Tint setting (Appearance) sets how strong it is: None takes it away, More is half as much again.
            heroTop = Mix(accent, bg, 1 - (dark ? Math.Min(0.25, 0.20 * tint) : 0.12 * tint));
            // Right-click menus wear the same wash (ModernMenuRenderer.Wash), following this app's mode and accent.
            ModernMenuRenderer.DarkSource = delegate { return Dark; };
            ModernMenuRenderer.WashSource = delegate { return SD.Color.FromArgb(Accent.R, Accent.G, Accent.B); };
            Bg = bg;
            HeroSpan(heroSpan, false);
            r["TipBg"] = Brush(Parse(dark ? "#2C2C2C" : "#F9F9F9", Colors.White));   // Windows 11's own tooltip colours
            r["TipLine"] = Brush(Parse(dark ? "#454545" : "#E0E0E0", Colors.Gray));
            r["TipInk"] = Brush(Parse(dark ? "#FFFFFF" : "#1B1B1B", Colors.Black));
            r["Danger"] = Brush(Parse("#E5484D", Colors.Red));
            r["Live"] = Brush(Parse("#2EB67D", Colors.Green));
            Bg = bg;
            Sliders(sliderStyle, sliderGlow, false);
            pillCache.Clear();
            GlassBrushes();
        }

        // ---- slider colours: a preset (some are two-colour gradients) or one colour, with an optional glow.
        // The brushes are made once and their colours animated, so a change fades over instead of snapping.

        public static Color Bg = Colors.White;
        static Color heroTop = Colors.White;
        static double tint = 1; // the toolkit's Tint: None 0, A little 1, More 1.5
        static double heroSpan = -1;
        // The wash as three colours: top of the media card, where the card meets the header, and the panel.
        static Color[] washNow, washFrom, washTo;
        static DispatcherTimer washTimer;
        static DateTime washStart;

        // How much of the wash the media card takes: 0 to 1 (its share of the card plus header height), or
        // below 0 with no card. The colours glide over when the card comes or goes. (Brushes in the app's
        // resources are frozen, so each step puts new ones in.)
        public static void HeroSpan(double share, bool animate)
        {
            heroSpan = share;
            // The panel's wash starts at its top whether or not the media card shows (it used to start up at the
            // card and reach the panel half faded). A card with no picture gets a little wash of its own.
            var target = new[] { heroTop, Mix(heroTop, Bg, 0.5), heroTop };
            if (washTimer != null) washTimer.Stop();
            if (!animate || !Motion || washNow == null) { PaintWash(target); return; }
            washFrom = washNow; washTo = target; washStart = DateTime.UtcNow;
            if (washTimer == null)
            {
                washTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
                washTimer.Tick += delegate
                {
                    double p = Math.Min(1, (DateTime.UtcNow - washStart).TotalMilliseconds / 320.0);
                    double e = p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
                    var c = new Color[3];
                    for (int n = 0; n < 3; n++) c[n] = Mix(washFrom[n], washTo[n], e);
                    PaintWash(c);
                    if (p >= 1) washTimer.Stop();
                };
            }
            washTimer.Start();
        }

        static void PaintWash(Color[] c)
        {
            washNow = c;
            if (Application.Current == null) return;
            var media = new LinearGradientBrush(c[0], c[1], new Point(0, 0), new Point(0, 1));
            media.Freeze();
            // On glass the wash is see-through, so the pools of colour behind it still show.
            var hero = Glass ? new LinearGradientBrush(Color.FromArgb(90, c[2].R, c[2].G, c[2].B), Color.FromArgb(0, c[2].R, c[2].G, c[2].B), new Point(0, 0), new Point(0, 1))
                             : new LinearGradientBrush(c[2], Bg, new Point(0, 0), new Point(0, 1));
            hero.Freeze();
            var r = Application.Current.Resources;
            r["MediaBg"] = media;
            r["Hero"] = hero;
        }
        static string sliderStyle = "Accent";
        static bool sliderGlow;
        static LinearGradientBrush fillBrush, levelBrush;
        static SolidColorBrush dotBrush;
        static System.Windows.Media.Effects.DropShadowEffect glow;

        // The same list the toolkit's Sound page shows.
        public static void SliderPair(string style, out Color a, out Color b)
        {
            switch (style)
            {
                case "Ocean": a = Parse("#2F8FE8", Accent); b = Parse("#20B8A0", Accent); return;
                case "Sunset": a = Parse("#F2793A", Accent); b = Parse("#E0457A", Accent); return;
                case "Aurora": a = Parse("#6E7CF5", Accent); b = Parse("#C95FD0", Accent); return;
                case "Forest": a = Parse("#2E9E62", Accent); b = Parse("#8CC63F", Accent); return;
                case "Graphite": a = b = Parse("#5B6472", Accent); return;
            }
            a = b = style != null && style.StartsWith("#") ? Parse(style, Accent) : Accent;
        }

        public static void Sliders(string style, bool glowOn, bool animate)
        {
            sliderStyle = style ?? "Accent";
            sliderGlow = glowOn;
            Color a, b;
            SliderPair(sliderStyle, out a, out b);
            if (Dark && Luma(a) < 0.18) a = Mix(a, Colors.White, 0.3);
            if (Dark && Luma(b) < 0.18) b = Mix(b, Colors.White, 0.3);
            // The filled part: a little deeper than before, so it reads clearly against the rail.
            double soft = Dark ? 0.38 : 0.42;
            bool motion = animate && Motion && fillBrush != null;
            // WPF freezes brushes once they are in use, so each change builds fresh ones and fades them
            // from the old colours (a brush that is still animating can't be frozen).
            fillBrush = Pair(fillBrush, Mix(a, Bg, soft), Mix(b, Bg, soft), motion);
            levelBrush = Pair(levelBrush, a, b, motion);
            var dot = new SolidColorBrush(a);
            if (motion && dotBrush.Color != a) dot.BeginAnimation(SolidColorBrush.ColorProperty, Fade(dotBrush.Color, a));
            dotBrush = dot;
            var g = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 0, Color = a, Opacity = glowOn ? 0.5 : 0 };
            if (motion)
            {
                g.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.ColorProperty, Fade(glow.Color, a));
                g.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty,
                    new DoubleAnimation(glow.Opacity, g.Opacity, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase() });
            }
            glow = g;
            var r = Application.Current.Resources;
            r["SliderFill"] = fillBrush; r["SliderLevel"] = levelBrush; r["SliderDot"] = dotBrush; r["SliderGlow"] = glow;
            // A soft round halo behind the knob, drawn as a gradient (no effect) so it stays smooth while you drag.
            var halo = new RadialGradientBrush();
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(glowOn ? (byte)110 : (byte)0, a.R, a.G, a.B), 0.35));
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(0, a.R, a.G, a.B), 1));
            r["SliderHalo"] = halo;
        }

        static ColorAnimation Fade(Color from, Color to)
        {
            return new ColorAnimation(from, to, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase() };
        }

        static LinearGradientBrush Pair(LinearGradientBrush old, Color a, Color b, bool motion)
        {
            var n = new LinearGradientBrush(a, b, new Point(0, 0.5), new Point(1, 0.5));
            if (motion)
            {
                for (int i = 0; i < 2; i++)
                {
                    Color from = old.GradientStops[i].Color, to = n.GradientStops[i].Color;
                    if (from != to) n.GradientStops[i].BeginAnimation(GradientStop.ColorProperty, Fade(from, to));
                }
            }
            return n;
        }

        public static bool SlidersDiffer(string style, bool glowOn) { return style != sliderStyle || glowOn != sliderGlow; }

        // ---- the "App colours" slider style: thick pill bars, a light tint for the filled part, a deeper shade of the
        // same colour for the rest and a dark round knob, each app in the colour of its own icon.

        public static bool Pills, Glass;
        // The colour for rows that have no icon colour of their own (the output, the microphone, grey icons).
        public static Color SliderBase { get { Color a, b; SliderPair(sliderStyle, out a, out b); return a; } }

        // Picks the slider style and the glass background. The slider style lives in the panel's own resources.
        public static void Shape(Window w, bool pills, bool glass)
        {
            Pills = pills;
            bool glassChanged = glass != Glass;
            Glass = glass;
            if (w != null)
            {
                object st = w.Resources[pills ? "VolPill" : "Vol"];
                if (w.Resources["VolStyle"] != st) w.Resources["VolStyle"] = st;
            }
            if (glassChanged || Application.Current.Resources["PanelBg"] == null)
            {
                GlassBrushes();
                if (washNow != null) PaintWash(washNow);
            }
        }

        // Hue 0..360, saturation and lightness 0..1.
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

        static Color FromHsl(double h, double s, double l, byte alpha = 255)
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
            return Color.FromArgb(alpha, (byte)Math.Round(255 * hue(p2, q2, h + 1 / 3.0)), (byte)Math.Round(255 * hue(p2, q2, h)), (byte)Math.Round(255 * hue(p2, q2, h - 1 / 3.0)));
        }

        // The four brushes of one pill slider, made from one colour: [0] the filled part (a light tint), [1] the rest
        // of the bar (a deeper shade), [2] the knob (nearly black, in the same hue), [3] the knob's thin light ring.
        static readonly Dictionary<string, Brush[]> pillCache = new Dictionary<string, Brush[]>();
        public static Brush[] PillBrushes(Color c)
        {
            string key = c.ToString() + (Dark ? "d" : "l");
            Brush[] hit;
            if (pillCache.TryGetValue(key, out hit)) return hit;
            double h, s, l;
            ToHsl(c, out h, out s, out l);
            double sat = Math.Max(0.38, Math.Min(0.9, s));
            var fill = FromHsl(h, sat * 0.95, Dark ? 0.84 : 0.82);
            var track = FromHsl(h, sat * 0.58, Dark ? 0.40 : 0.46);
            var knob = FromHsl(h, sat * 0.55, 0.13);
            var ring = Color.FromArgb(110, 255, 255, 255);
            // The live level inside the tint: the same hue a step deeper, so it reads without shouting.
            var level = FromHsl(h, Math.Min(1, sat * 1.02), Dark ? 0.75 : 0.73);
            hit = new Brush[] { Brush(fill), Brush(track), Brush(knob), Brush(ring), Brush(level) };
            if (pillCache.Count > 400) pillCache.Clear();
            pillCache[key] = hit;
            return hit;
        }

        // The microphone, the master volume and System sounds: a neutral graphite pill, so they never look like an
        // app's row whatever colours the apps' icons have. Light silver with a dark knob in dark mode, deep graphite
        // with a white knob in light mode.
        static Brush[] graphite;
        static bool graphiteDark;
        public static Brush[] GraphitePills()
        {
            if (graphite != null && graphiteDark == Dark) return graphite;
            graphiteDark = Dark;
            graphite = Dark
                ? new Brush[] { Brush(FromHsl(220, 0.06, 0.86)), Brush(FromHsl(220, 0.05, 0.36)), Brush(Color.FromRgb(24, 25, 28)), Brush(Color.FromArgb(110, 255, 255, 255)), Brush(FromHsl(220, 0.06, 0.77)) }
                : new Brush[] { Brush(FromHsl(220, 0.06, 0.30)), Brush(FromHsl(220, 0.05, 0.80)), Brush(Colors.White), Brush(Color.FromArgb(60, 0, 0, 0)), Brush(FromHsl(220, 0.06, 0.39)) };
            return graphite;
        }

        // How far apart (degrees) two app colours must be to tell apart as light tints, and how far one may move
        // from its icon's own hue to get there.
        public const double HueGap = 30, HueReach = 32;

        public static double Hue(Color c) { double h, s, l; ToHsl(c, out h, out s, out l); return h; }
        public static double HueDistance(double a, double b) { double d = Math.Abs(((a - b) % 360 + 360) % 360); return Math.Min(d, 360 - d); }
        public static Color WithHue(Color c, double hue) { double h, s, l; ToHsl(c, out h, out s, out l); return FromHsl(hue, s, l); }

        // Pulls hues that are too close apart, each staying within HueReach of where it started (so a row keeps
        // its icon's colour family). Returns the new hues, in the same order.
        public static double[] SpreadHues(double[] start)
        {
            int n = start.Length;
            var h = (double[])start.Clone();
            for (int round = 0; round < 200; round++)
            {
                bool moved = false;
                for (int i = 0; i < n; i++)
                    for (int j = i + 1; j < n; j++)
                    {
                        double d = ((h[j] - h[i] + 540) % 360) - 180;   // signed, -180..180
                        if (Math.Abs(d) >= HueGap - 0.01) continue;
                        double push = (HueGap - Math.Abs(d)) / 2 + 0.01, sg = d >= 0 ? 1 : -1;
                        double hi = Clamp(h[i] - sg * push, start[i]), hj = Clamp(h[j] + sg * push, start[j]);
                        if (Math.Abs(hi - h[i]) + Math.Abs(hj - h[j]) > 0.001) moved = true;
                        h[i] = hi; h[j] = hj;
                    }
                if (!moved) break;
            }
            for (int i = 0; i < n; i++) h[i] = (h[i] % 360 + 360) % 360;
            return h;
        }
        static double Clamp(double v, double around)
        {
            // v and around may sit on either side of 0/360: compare along the short way round
            double d = ((v - around + 540) % 360) - 180;
            return around + Math.Max(-HueReach, Math.Min(HueReach, d));
        }

        // An app icon cut to what you can see of it, so every row's icon shows at the same size: many icons carry
        // empty space around the picture (Steam's round logo sits small inside its square). The see-through margin
        // is trimmed and the picture centred in a square; a picture that fills its square (a tile) keeps a thin
        // margin, since a full square looks bigger than a round logo of the same width.
        static readonly Dictionary<ImageSource, ImageSource> trimmed = new Dictionary<ImageSource, ImageSource>();
        public static ImageSource Trimmed(ImageSource img)
        {
            var src = img as BitmapSource;
            if (src == null) return img;
            ImageSource hit;
            if (trimmed.TryGetValue(img, out hit)) return hit;
            hit = img;
            try
            {
                var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth, h = bgra.PixelHeight;
                var px = new byte[w * h * 4];
                bgra.CopyPixels(px, w * 4, 0);
                int x0 = w, y0 = h, x1 = -1, y1 = -1, solid = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (px[(y * w + x) * 4 + 3] > 40)
                        {
                            solid++;
                            if (x < x0) x0 = x; if (x > x1) x1 = x;
                            if (y < y0) y0 = y; if (y > y1) y1 = y;
                        }
                if (x1 >= x0 && y1 >= y0)
                {
                    int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
                    double cover = solid / (double)(bw * bh);
                    int side = Math.Max(bw, bh);
                    if (cover > 0.85) side = (int)Math.Round(side * 1.08);
                    side = Math.Max(side, 1);
                    if (side != w || bw != w || bh != h)
                    {
                        var outPx = new byte[side * side * 4];
                        int ox = (side - bw) / 2, oy = (side - bh) / 2;
                        for (int y = 0; y < bh; y++)
                            Buffer.BlockCopy(px, ((y0 + y) * w + x0) * 4, outPx, ((oy + y) * side + ox) * 4, bw * 4);
                        var bmp = BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgra32, null, outPx, side * 4);
                        bmp.Freeze();
                        hit = bmp;
                    }
                }
            }
            catch { hit = img; }
            if (trimmed.Count > 300) trimmed.Clear();
            trimmed[img] = hit;
            return hit;
        }

        // The main colour of an app's icon: the most common vivid hue, weighted by how vivid each pixel is. Null for
        // an icon that is mostly grey, black or white (those rows use the slider colour instead).
        public static Color? IconColor(ImageSource img)
        {
            var all = IconColors(img);
            return all.Length > 0 ? all[0] : (Color?)null;
        }

        // The icon's main colour and, when the icon clearly has one, a second colour of another hue (Edge's green
        // beside its blue). Empty for a grey icon.
        static readonly Dictionary<ImageSource, Color[]> iconColors = new Dictionary<ImageSource, Color[]>();
        public static Color[] IconColors(ImageSource img)
        {
            var src = img as BitmapSource;
            if (src == null) return new Color[0];
            Color[] hit;
            if (iconColors.TryGetValue(img, out hit)) return hit;
            var found = new List<Color>();
            try
            {
                var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth, hgt = bgra.PixelHeight;
                var px = new byte[w * hgt * 4];
                bgra.CopyPixels(px, w * 4, 0);
                const int Buckets = 24;
                var weight = new double[Buckets];
                var sumR = new double[Buckets]; var sumG = new double[Buckets]; var sumB = new double[Buckets];
                int opaque = 0, vivid = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    if (px[i + 3] < 140) continue;
                    opaque++;
                    // CopyPixels gives premultiplied-free BGRA here (Bgra32 is straight alpha).
                    byte b = px[i], g = px[i + 1], r = px[i + 2];
                    int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                    double v = max / 255.0, sv = max == 0 ? 0 : (max - min) / (double)max;
                    if (sv < 0.28 || v < 0.22) continue;
                    vivid++;
                    double hh, ss, ll;
                    ToHsl(Color.FromRgb(r, g, b), out hh, out ss, out ll);
                    int k = (int)(hh / (360.0 / Buckets)) % Buckets;
                    double wt = sv * v;
                    weight[k] += wt; sumR[k] += r * wt; sumG[k] += g * wt; sumB[k] += b * wt;
                }
                if (opaque > 0 && vivid >= Math.Max(6, opaque * 0.06))
                {
                    int best = 0; double bestW = -1;
                    for (int k = 0; k < Buckets; k++)
                    {
                        // neighbours count too, so a hue that straddles two buckets isn't split
                        double sc = weight[k] + 0.5 * (weight[(k + 1) % Buckets] + weight[(k + Buckets - 1) % Buckets]);
                        if (sc > bestW) { bestW = sc; best = k; }
                    }
                    double tw = weight[best];
                    if (tw > 0)
                    {
                        found.Add(Color.FromRgb((byte)(sumR[best] / tw), (byte)(sumG[best] / tw), (byte)(sumB[best] / tw)));
                        // The second colour: the strongest bucket at least HueGap + a bit away, with a real share of the icon.
                        int second = -1; double secondW = 0;
                        for (int k = 0; k < Buckets; k++)
                        {
                            int apart = Math.Min(Math.Abs(k - best), Buckets - Math.Abs(k - best));
                            if (apart * (360.0 / Buckets) < HueGap + 15) continue;
                            double sc = weight[k] + 0.5 * (weight[(k + 1) % Buckets] + weight[(k + Buckets - 1) % Buckets]);
                            if (sc > secondW) { secondW = sc; second = k; }
                        }
                        if (second >= 0 && weight[second] > 0 && secondW >= bestW * 0.3)
                        {
                            double w2 = weight[second];
                            found.Add(Color.FromRgb((byte)(sumR[second] / w2), (byte)(sumG[second] / w2), (byte)(sumB[second] / w2)));
                        }
                    }
                }
            }
            catch { found.Clear(); }
            hit = found.ToArray();
            iconColors[img] = hit;
            return hit;
        }

        // The glass background: the panel in a deep frosted shade with soft pools of colour (the accent and two hues
        // beside it) glowing through, and every row on a see-through card with a faint light edge.
        static void GlassBrushes()
        {
            var r = Application.Current.Resources;
            if (!Glass)
            {
                r["PanelBg"] = r["Bg"];
                r["RowGlass"] = Brush(Colors.Transparent);
                r["RowGlassLine"] = Brush(Colors.Transparent);
                r["MasterBg"] = r["Card"];
                return;
            }
            double h, s, l;
            ToHsl(Accent, out h, out s, out l);
            double sat = Math.Max(0.45, Math.Min(0.85, s));
            Color baseC = Dark ? FromHsl(h, 0.16, 0.11) : FromHsl(h, 0.20, 0.95);
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(Brush(baseC), null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
            Action<double, double, double, double, Color, byte> blob = (cx, cy, rx, ry, c, a) =>
            {
                var rg = new RadialGradientBrush();
                rg.GradientStops.Add(new GradientStop(Color.FromArgb(a, c.R, c.G, c.B), 0));
                rg.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(a * 0.45), c.R, c.G, c.B), 0.5));
                rg.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
                rg.Freeze();
                g.Children.Add(new GeometryDrawing(rg, null, new EllipseGeometry(new Point(cx, cy), rx, ry)));
            };
            byte strong = Dark ? (byte)150 : (byte)110;
            blob(0.05, 0.10, 0.75, 0.40, FromHsl(h, sat, Dark ? 0.42 : 0.70), strong);
            blob(0.95, 0.55, 0.70, 0.35, FromHsl(h + 150, sat * 0.8, Dark ? 0.40 : 0.72), (byte)(strong * 0.85));
            blob(0.20, 0.95, 0.70, 0.30, FromHsl(h - 45, sat * 0.9, Dark ? 0.38 : 0.74), (byte)(strong * 0.7));
            // the window's edge: the background has to stop exactly at the panel's corners, which a drawing over
            // the unit square does once it is stretched to fill
            g.ClipGeometry = new RectangleGeometry(new Rect(0, 0, 1, 1));
            g.Freeze();
            var db = new DrawingBrush(g) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 1, 1) };
            db.Freeze();
            r["PanelBg"] = db;
            r["RowGlass"] = Brush(Dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255));
            r["RowGlassLine"] = Brush(Dark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(150, 255, 255, 255));
            r["MasterBg"] = Brush(Dark ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(150, 255, 255, 255));
        }
    }

    // ======================================================================
    // Pictures
    // ======================================================================

    static class Glyphs
    {
        static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }

        const string Box = "M 0,0 M 24,24 ";
        const string Spk = "M 3.5,9 H 7.5 L 12.5,4.5 V 19.5 L 7.5,15 H 3.5 Z ";
        const string W1 = "M 15.5,9.5 A 3.5,3.5 0 0 1 15.5,14.5 ";
        const string W2 = "M 18,6.5 A 7.5,7.5 0 0 1 18,17.5 ";
        const string X = "M 16.5,9.5 L 21.5,14.5 M 21.5,9.5 L 16.5,14.5 ";
        const string MicBody = "M 12,3 A 3,3 0 0 1 15,6 V 11 A 3,3 0 0 1 9,11 V 6 A 3,3 0 0 1 12,3 Z M 5.5,11 A 6.5,6.5 0 0 0 18.5,11 M 12,17.5 V 21 ";

        public static readonly Geometry SpeakerMuted = G(Box + Spk + X);
        public static readonly Geometry Speaker0 = G(Box + Spk);
        public static readonly Geometry Speaker1 = G(Box + Spk + W1);
        public static readonly Geometry Speaker2 = G(Box + Spk + W1 + W2);
        public static readonly Geometry Mic = G(Box + MicBody);
        public static readonly Geometry MicMuted = G(Box + MicBody + "M 4,3.5 L 20,20.5");

        public static readonly Geometry Speakers = G("M 6.5,3 H 17.5 A 1.5,1.5 0 0 1 19,4.5 V 19.5 A 1.5,1.5 0 0 1 17.5,21 H 6.5 A 1.5,1.5 0 0 1 5,19.5 V 4.5 A 1.5,1.5 0 0 1 6.5,3 Z M 12,11 A 3.75,3.75 0 1 0 12,18.5 A 3.75,3.75 0 1 0 12,11 Z M 12,6.25 A 1,1 0 1 0 12,8.25 A 1,1 0 1 0 12,6.25 Z");
        public static readonly Geometry Headphones = G("M 4,16 V 12.5 A 8,8 0 0 1 20,12.5 V 16 M 4,14.5 H 7.5 V 20.5 H 5.5 A 1.5,1.5 0 0 1 4,19 Z M 20,14.5 H 16.5 V 20.5 H 18.5 A 1.5,1.5 0 0 0 20,19 Z");
        public static readonly Geometry Screen = G("M 4,5 H 20 A 1.5,1.5 0 0 1 21.5,6.5 V 15.5 A 1.5,1.5 0 0 1 20,17 H 4 A 1.5,1.5 0 0 1 2.5,15.5 V 6.5 A 1.5,1.5 0 0 1 4,5 Z M 8.5,20.5 H 15.5 M 12,17 V 20.5");
        public static readonly Geometry Other = G(Spk + W1 + W2);
        public static readonly Geometry Follow = G("M 12,3.5 A 8.5,8.5 0 1 0 12,20.5 A 8.5,8.5 0 1 0 12,3.5 Z M 12,9.5 A 2.5,2.5 0 1 0 12,14.5 A 2.5,2.5 0 1 0 12,9.5 Z");
        public static readonly Geometry Down = G("M 6,9 L 12,15 L 18,9");
        // Like and dislike on the media card: a heart where the app keeps liked songs, thumbs where it rates them.
        public static readonly Geometry Heart = G("M 12,20 C 12,20 3.5,14.8 3.5,9 A 4.5,4.5 0 0 1 12,6.8 A 4.5,4.5 0 0 1 20.5,9 C 20.5,14.8 12,20 12,20 Z");
        public static readonly Geometry ThumbUp = G("M 7.5,10.5 V 20 H 5 A 1.5,1.5 0 0 1 3.5,18.5 V 12 A 1.5,1.5 0 0 1 5,10.5 Z M 7.5,10.5 L 11,3.5 A 2.2,2.2 0 0 1 14.2,5.8 L 13.4,9.5 H 18.6 A 2,2 0 0 1 20.5,12 L 18.9,18.4 A 2,2 0 0 1 17,20 H 7.5 Z");
        public static readonly Geometry ThumbDown = G("M 7.5,13.5 V 4 H 5 A 1.5,1.5 0 0 0 3.5,5.5 V 12 A 1.5,1.5 0 0 0 5,13.5 Z M 7.5,13.5 L 11,20.5 A 2.2,2.2 0 0 0 14.2,18.2 L 13.4,14.5 H 18.6 A 2,2 0 0 0 20.5,12 L 18.9,5.6 A 2,2 0 0 0 17,4 H 7.5 Z");
        public static readonly Geometry Up = G("M 6,15 L 12,9 L 18,15");

        public static Geometry Kind(DeviceKind k)
        {
            switch (k)
            {
                case DeviceKind.Headphones: return Headphones;
                case DeviceKind.Screen: return Screen;
                case DeviceKind.Speakers: return Speakers;
                case DeviceKind.Mic: return Mic;
                default: return Other;
            }
        }

        public static Geometry Level(double volume, bool muted)
        {
            if (muted) return SpeakerMuted;
            if (volume < 0.5) return Speaker0;
            return volume < 50 ? Speaker1 : Speaker2;
        }

        static readonly string[] Tints = { "#3B6CF6", "#16A37B", "#B87503", "#E5487A", "#7C5CFF", "#0E8FA3", "#F2643D", "#4B5563" };
        public static Brush Tint(string key)
        {
            int h = 0;
            foreach (char c in key) h = (h * 31 + c) & 0x7FFFFFFF;
            return Look.Brush((Color)ColorConverter.ConvertFromString(Tints[h % Tints.Length]));
        }

        // ---- app icons, from the program file

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, uint count, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource AppIcon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            ImageSource hit;
            if (icons.TryGetValue(path, out hit)) return hit;
            ImageSource img = ExtractIcon(path);
            icons[path] = img;
            return img;
        }

        // The icon of a program file, without the cache (safe to call from any thread).
        public static ImageSource ExtractIcon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            ImageSource img = null;
            try
            {
                var handles = new IntPtr[1];
                var ids = new int[1];
                if (PrivateExtractIcons(path, 0, 64, 64, handles, ids, 1, 0) == 1 && handles[0] != IntPtr.Zero)
                {
                    try
                    {
                        var src = Imaging.CreateBitmapSourceFromHIcon(handles[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        img = src;
                    }
                    finally { DestroyIcon(handles[0]); }
                }
            }
            catch { }
            return img;
        }

        // A friendly name for a program: its description ("Google Chrome"), else its file name.
        public static string AppName(string path)
        {
            try
            {
                var v = FileVersionInfo.GetVersionInfo(path);
                string own = OwnName(v.FileDescription, v.ProductName, path);
                if (own.Length > 0) return own;
            }
            catch { }
            string n = Path.GetFileNameWithoutExtension(path ?? "");
            return n.Length == 0 ? "App" : char.ToUpperInvariant(n[0]) + n.Substring(1);
        }

        // The name inside a program file, or "" when it has none.
        static string OwnName(string description, string product, string path)
        {
            string file = Path.GetFileNameWithoutExtension(path ?? "");
            foreach (var x in new[] { description, product })
            {
                string n = (x ?? "").Trim();
                if (n.Length == 0 || n.Length >= 48 || n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                // "plezy" in plezy.exe is just the file's name again, so it gets the same capital letter.
                return n == file && n == n.ToLowerInvariant() ? char.ToUpperInvariant(n[0]) + n.Substring(1) : n;
            }
            return "";
        }

        // Programs that run other people's apps: their own name ("Microsoft Edge WebView2") says nothing about the app.
        static readonly string[] Hosts = { "msedgewebview2", "java", "javaw", "python", "pythonw", "electron", "nw", "dotnet" };

        // The name for an app's row. An app can name its sound itself, but players put whatever they like there: the
        // file or address they're playing ("file.mkv?... - mpv"), or the library that plays it ("LibVLC 3.0.24"). So
        // the program's own name wins, and the sound's name only fills in when the program has none.
        public static string RowName(string sound, string path)
        {
            string own = "";
            try { var v = FileVersionInfo.GetVersionInfo(path); own = OwnName(v.FileDescription, v.ProductName, path); }
            catch { }
            return PickName(sound, own, path);
        }

        internal static string PickName(string sound, string own, string path) { return CommonName(LongName(sound, own, path)); }

        // What people call the app, by one rule for every app: no maker in front ("Google Chrome" is Chrome), and no
        // brackets, version or kind of program behind ("VLC media player (LibVLC 3.0.24)" is VLC).
        public static string CommonName(string name)
        {
            const System.Text.RegularExpressions.RegexOptions any = System.Text.RegularExpressions.RegexOptions.IgnoreCase;
            string n = System.Text.RegularExpressions.Regex.Replace(name ?? "", "[\u00AE\u2122\u00A9]|\\((?:R|TM|C)\\)", "", any).Trim();
            foreach (var cut in new[] {
                @"\s*[\(\[][^\)\]]*[\)\]]$",                                    // (64-bit), (LibVLC 3.0.24)
                @"\s+v?\d+(?:\.\d+)+$",                                          // 3.0.24; a year or a sequel's number stays
                @"\s+(?:for Windows|desktop app|desktop client|media player)$",
                @"^(?:Microsoft|Google|Mozilla)\s+" })
            {
                string s = System.Text.RegularExpressions.Regex.Replace(n, cut, "", any).Trim();
                // Never down to nothing, a bare number, or a word that names no app ("Windows Media Player").
                if (s.Length > 1 && s.Any(char.IsLetter) && !Makers.Contains(s, StringComparer.OrdinalIgnoreCase)) n = s;
            }
            return n.Length > 0 ? n : (name ?? "");
        }
        static readonly string[] Makers = { "Microsoft", "Google", "Mozilla", "Windows" };

        static string LongName(string sound, string own, string path)
        {
            string file = Path.GetFileNameWithoutExtension(path ?? "");
            bool host = Hosts.Contains(file, StringComparer.OrdinalIgnoreCase);
            sound = (sound ?? "").Trim();
            if ((own.Length == 0 || host) && sound.Length > 0 && sound.Length < 48 && !sound.StartsWith("@") && !LooksPlayed(sound)) return sound;
            return own.Length > 0 ? own : file.Length == 0 ? "App" : char.ToUpperInvariant(file[0]) + file.Substring(1);
        }

        // A file name, path or web address rather than an app's name.
        internal static bool LooksPlayed(string s)
        {
            return s.IndexOf("://", StringComparison.Ordinal) >= 0 || s.IndexOf('\\') >= 0 || s.IndexOf('?') >= 0 || s.IndexOf('=') >= 0 ||
                System.Text.RegularExpressions.Regex.IsMatch(s, @"\.(mkv|mp4|m4v|avi|mov|webm|ts|m3u8?|mpd|mp3|m4a|m4b|flac|ogg|opus|wav|aac|wma|wmv)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        internal static string NameSelfCheck()
        {
            var rows = new[] {
                // sound's name, description, product, path, wanted
                new[] { "file.mkv?X-Plex-Token=MADE-UP - mpv", "plezy", "plezy", @"C:\a\plezy.exe", "Plezy" },
                new[] { "Some Movie - mpv", "", "Plezy", @"C:\a\plezy.exe", "Plezy" },
                new[] { "file.mkv?X-Plex-Token=MADE-UP - mpv", "", "", @"C:\a\plezy.exe", "Plezy" },
                new[] { "VLC media player (LibVLC 3.0.24)", "VLC media player", "VLC media player", @"C:\a\vlc.exe", "VLC" },
                new[] { "My Game", "", "", @"C:\a\game-win64.exe", "My Game" },
                new[] { "My Phone", "Microsoft Edge WebView2", "Microsoft Edge WebView2", @"C:\a\msedgewebview2.exe", "My Phone" },
                new[] { "https://x.example/a", "Microsoft Edge WebView2", "", @"C:\a\msedgewebview2.exe", "Edge WebView2" },
                new[] { "", "Google Chrome", "Google Chrome", @"C:\a\chrome.exe", "Chrome" },
                new[] { "", "Microsoft Edge", "", @"C:\a\msedge.exe", "Edge" },
                new[] { "", "Windows Media Player", "", @"C:\a\wmplayer.exe", "Windows Media Player" },
                new[] { "", "Zoom Player 17.1 (64-bit)", "", @"C:\a\zplayer.exe", "Zoom Player" },
                new[] { "", "Portal 2", "", @"C:\a\portal2.exe", "Portal 2" },
                new[] { "", "Steam", "Steam", @"C:\a\steam.exe", "Steam" } };
            foreach (var r in rows)
            {
                string got = PickName(r[0], OwnName(r[1], r[2], r[3]), r[3]);
                if (got != r[4]) return "the row for \"" + r[0] + "\" says \"" + got + "\", not \"" + r[4] + "\"";
            }
            string log = Program.NoSecrets("Hid file.mkv?X-Plex-Token=MADE-UP&a=1 - mpv from the mixer");
            return log == "Hid file.mkv?X-Plex-Token=(removed)&a=1 - mpv from the mixer" ? "" : "a token reached the log: " + log;
        }
    }

    // ======================================================================
    // View models
    // ======================================================================

    abstract class Obs : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Raise(string name) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(name)); }
        protected void RaiseAll() { Raise(null); }
    }

    class Cmd : ICommand
    {
        readonly Action run;
        public Cmd(Action run) { this.run = run; }
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object p) { return true; }
        public void Execute(object p) { run(); }
    }

    // A row with a volume: an output, an app or the microphone.
    abstract class LevelVm : Obs
    {
        protected double volume;
        protected bool muted;
        double peak;
        DateTime touched = DateTime.MinValue;
        public ICommand ToggleMute { get; protected set; }

        // The live level, as a transform the slider's fill uses (cheaper than a binding per frame).
        public readonly ScaleTransform PeakScale = new ScaleTransform(0, 1);
        public ScaleTransform PeakTransform { get { return PeakScale; } }
        // The App colors pill draws the level differently: the shade has the tint's own pill shape, and a mask uncovers it
        // from the very left edge up to the level, so it follows the pill's rounded start instead of being a squeezed bar.
        readonly GradientStop maskOn = new GradientStop(Colors.Black, 0), maskEdge = new GradientStop(Colors.Black, 0), maskOff = new GradientStop(Colors.Transparent, 0);
        LinearGradientBrush peakMask;
        public Brush PeakMask
        {
            get
            {
                if (peakMask == null)
                {
                    peakMask = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                    peakMask.GradientStops.Add(maskOn); peakMask.GradientStops.Add(maskEdge); peakMask.GradientStops.Add(maskOff);
                    ShowPeak();
                }
                return peakMask;
            }
        }

        protected LevelVm() { ToggleMute = new Cmd(delegate { Touch(); SetMuted(!muted); }); }

        string name = "";
        public string Name { get { return name; } set { if (name == value) return; name = value ?? ""; Raise("Name"); Raise("MuteTip"); Raise("VolumeTip"); } }

        public double Volume
        {
            get { return volume; }
            set
            {
                double v = Math.Round(Math.Max(0, Math.Min(100, value)));
                if (v == volume) return;
                volume = v;
                Touch();
                ApplyVolume(v / 100.0);
                if (muted && v > 0 && UnmuteOnDrag) { muted = false; ApplyMute(false); }
                RaiseLevel();
            }
        }

        public bool Muted { get { return muted; } }

        // Dragging a muted row's slider up unmutes it, except the microphone's (that stays a deliberate click).
        protected virtual bool UnmuteOnDrag { get { return true; } }

        public void SetMuted(bool on)
        {
            muted = on;
            ApplyMute(on);
            RaiseLevel();
        }

        // The standard slider squeezes its level bar narrower. The App colors pill uncovers a pill-shaped shade instead
        // (PeakMask): it starts at the pill's left edge and follows its rounded start, with a crisp edge on the right
        // (about a pixel, just enough to move smoothly), and fades in over the first few percent, so a very low level is never a hard thin sliver. (1.65 started the
        // shade 13 px in to avoid that sliver, which left it looking detached from the start of the pill.)
        public const double PeakEdge = 0.004;   // share of the tint's width: about 1 px on a full slider
        void ShowPeak()
        {
            PeakScale.ScaleX = peak;
            if (peakMask == null) return;
            double soft = PeakEdge, at = Math.Max(0, Math.Min(1, peak));
            byte a = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, (at - 0.015) / 0.045)));
            var c = Color.FromArgb(a, 0, 0, 0);
            maskOn.Color = c; maskEdge.Color = c;
            maskEdge.Offset = Math.Max(0, at - soft);
            maskOff.Offset = at;
        }

        // Peak is the live sound level (0..1); the slider draws it over its fill.
        public double Peak
        {
            get { return peak; }
            set
            {
                double p = Math.Max(0, Math.Min(1, value));
                p = Math.Max(p, peak * 0.82); // falls back gently
                if (p < 0.01) p = 0;
                if (Math.Abs(p - peak) < 0.004) return;
                peak = p;
                ShowPeak();
                Raise("Peak");
            }
        }

        protected void Touch() { touched = DateTime.UtcNow; }

        // From Windows. Ignored for a moment after you drag, so the slider doesn't jump back.
        public void Load(double vol01, bool isMuted)
        {
            if ((DateTime.UtcNow - touched).TotalMilliseconds < 700) return;
            double v = Math.Round(vol01 * 100);
            if (v == volume && isMuted == muted) return;
            volume = v;
            muted = isMuted;
            RaiseLevel();
        }

        protected virtual void RaiseLevel()
        {
            Raise("Volume"); Raise("Muted"); Raise("VolumeText"); Raise("Glyph"); Raise("GlyphInk"); Raise("MuteTip"); Raise("VolumeTip");
        }

        protected abstract void ApplyVolume(double v01);
        protected abstract void ApplyMute(bool on);

        // The pill slider style: the bar's colours. Apps use their icon's colour (pulled apart from look-alikes);
        // the microphone, the outputs and System sounds a neutral graphite, so they never look like an app.
        protected virtual Brush[] Pills { get { return Look.GraphitePills(); } }
        public Brush PillFill { get { return Pills[0]; } }
        public Brush PillTrack { get { return Pills[1]; } }
        public Brush PillKnob { get { return Pills[2]; } }
        public Brush PillRing { get { return Pills[3]; } }
        public Brush PillLevel { get { return Pills[4]; } }
        public void RaisePills() { ShowPeak(); Raise("PillFill"); Raise("PillTrack"); Raise("PillKnob"); Raise("PillRing"); Raise("PillLevel"); }

        public string VolumeText { get { return volume.ToString("0", CultureInfo.InvariantCulture); } }
        public virtual Geometry Glyph { get { return Glyphs.Level(volume, muted); } }
        public Brush GlyphInk { get { return (Brush)(muted ? Application.Current.Resources["Danger"] : Application.Current.Resources["Ink"]); } }
        public virtual string MuteTip { get { return (muted ? "Unmute " : "Mute ") + Name; } }
        public string VolumeTip { get { return Name + " volume"; } }
    }

    class DeviceVm : LevelVm
    {
        readonly Mixer owner;
        public string Id { get; set; }
        public string Detail { get; set; }
        public DeviceKind Kind;
        public IAudioEndpointVolume Endpoint;
        public IAudioMeterInformation Meter;
        bool isDefault, preferred;
        public ICommand MakeDefault { get; private set; }

        public DeviceVm(Mixer owner)
        {
            this.owner = owner;
            Name = "No output found";
            Id = "";
            Detail = "";
            MakeDefault = new Cmd(delegate
            {
                // Not while its name is being typed, nor from the click that ended the typing.
                if (owner == null || renaming || (DateTime.UtcNow - renameEnded).TotalMilliseconds < 400) return;
                owner.UseOutput(Id);
            });
        }

        // A name you gave it (right-click, Rename), shown everywhere in Sound Mixer instead of Windows' name.
        // OrigName and OrigDetail are Windows' own; with a name of your own, the line under it says what Windows calls it.
        public string Custom = "", OrigName = "", OrigDetail = "";
        bool renaming;
        string editName = "";
        DateTime renameEnded = DateTime.MinValue;
        public bool Renaming { get { return renaming; } }
        public string EditName { get { return editName; } set { editName = value ?? ""; Raise("EditName"); } }

        public void BeginRename()
        {
            EditName = Name;
            renaming = true;
            Raise("Renaming");
        }

        // Enter or clicking away keeps the name; Esc, or the same name, leaves it as it was. Empty goes back to Windows' name.
        public void EndRename(bool keep)
        {
            if (!renaming) return;
            renaming = false;
            renameEnded = DateTime.UtcNow;
            Raise("Renaming");
            string text = (editName ?? "").Trim();
            if (keep && owner != null && text != Name) owner.RenameOutput(Id, OrigName, OrigDetail, text);
        }

        public bool IsDefault { get { return isDefault; } set { if (isDefault == value) return; isDefault = value; Raise("IsDefault"); } }

        // The name to show on its own (the panel's header, the master volume card): outputs that share a name
        // ("Speakers") go by their hardware ("PRO X 2 LIGHTSPEED"), as the card's output menu does.
        string label;
        public string Label { get { return string.IsNullOrEmpty(label) ? Name : label; } }
        public void SetLabel(string text) { if (label == text) return; label = text; Raise("Label"); }
        public void RaiseDetail() { Raise("Detail"); }

        public static string LabelFor(DeviceVm d, IList<DeviceVm> all)
        {
            if (d == null) return "";
            bool shared = all.Count(x => string.Equals(x.Name, d.Name, StringComparison.OrdinalIgnoreCase)) > 1;
            if (!shared || string.IsNullOrEmpty(d.Detail) || d.Detail == d.Name) return d.Name;
            bool detailShared = all.Count(x => x != d && string.Equals(x.Name, d.Name, StringComparison.OrdinalIgnoreCase) &&
                                               string.Equals(x.Detail, d.Detail, StringComparison.OrdinalIgnoreCase)) > 0;
            return detailShared ? d.Name + " (" + d.Detail + ")" : d.Detail;
        }

        public bool Preferred
        {
            get { return preferred; }
            set
            {
                if (preferred == value) return;
                preferred = value;
                Raise("Preferred"); Raise("PinTip");
                if (owner != null) owner.SetPreferred(Id, value);
            }
        }
        public void LoadPreferred(bool on) { if (preferred == on) return; preferred = on; Raise("Preferred"); Raise("PinTip"); }

        public string PinTip { get { return preferred ? "Pinned: switches to " + Name + " when it connects. Click to unpin." : "Pin: switch to " + Name + " whenever it connects"; } }
        public Geometry KindGlyph { get { return Glyphs.Kind(Kind); } }

        public void Describe(DeviceInfo d, string custom)
        {
            Id = d.Id;
            Kind = d.Kind;
            Name = d.Name;
            // "Speakers (Realtek(R) Audio)": the part in brackets is the hardware.
            int open = d.Name.IndexOf(" (", StringComparison.Ordinal);
            if (open > 0 && d.Name.EndsWith(")")) { Name = d.Name.Substring(0, open); Detail = d.Name.Substring(open + 2, d.Name.Length - open - 3); }
            else Detail = d.Short != d.Name ? d.Short : "";
            if (Detail.Length == 0) Detail = d.Kind == DeviceKind.Headphones ? "Headphones" : d.Kind == DeviceKind.Screen ? "Screen or TV" : "Speakers";
            OrigName = Name; OrigDetail = Detail;
            Custom = custom ?? "";
            if (Custom.Length > 0) Name = Custom;   // its Detail is set once every output is known (Mixer.ShowOutputs)
            RaiseAll();
        }

        // What Windows calls an output, as short as it can be: "Speakers" alone says nothing when several share it.
        public static string OriginalLabel(DeviceVm d, IList<DeviceVm> all)
        {
            bool shared = all.Count(x => string.Equals(x.OrigName, d.OrigName, StringComparison.OrdinalIgnoreCase)) > 1;
            return shared && d.OrigDetail.Length > 0 && d.OrigDetail != d.OrigName ? d.OrigDetail : d.OrigName;
        }

        protected override void ApplyVolume(double v01)
        {
            if (Endpoint == null) return;
            LevelWriter.Set(Id, v01);
            if (owner != null) { if (IsDefault) owner.MasterMoved((float)v01); if (IsDefault && !muted) owner.VolumeFeedback(); }
        }

        protected override void ApplyMute(bool on)
        {
            if (Endpoint == null) return;
            try { Guid g = Audio.Context; Endpoint.SetMute(on, ref g); } catch { }
            if (owner != null) owner.OutputChanged();
        }

        public void Release()
        {
            Audio.Release(Endpoint); Audio.Release(Meter);
            Endpoint = null; Meter = null;
        }
    }

    class MicVm : LevelVm
    {
        public IAudioEndpointVolume Endpoint;
        public IAudioMeterInformation Meter;
        public string Id = "";
        Mixer owner;
        bool showOptions;
        Settings cfg = new Settings();

        public MicVm()
        {
            Name = "Microphone";
            // Muting goes through the microphone switch, so every microphone goes quiet and the pill shows.
            ToggleMute = new Cmd(delegate
            {
                if (owner != null && owner.Mic != null) { owner.Mic.Set(!muted, true); return; }
                SetMuted(!muted);
            });
            ToggleOptions = new Cmd(delegate
            {
                ShowOptions = !ShowOptions;
                if (owner != null && ShowOptions) owner.CollapseOthers(null);
            });
            MoreSettings = new Cmd(delegate { if (owner != null) owner.OpenToolkit(); });
            ToggleTest = new Cmd(delegate { if (testing) StopTest(); else StartTest(); });
            TogglePlay = new Cmd(delegate { if (playing) StopPlay(); else Play(); });
            ClearChanges = new Cmd(delegate { if (owner != null && owner.Guard != null) owner.Guard.ClearNow(); });
            Inputs = new ObservableCollection<RouteVm>();
            ToggleInputs = new Cmd(delegate
            {
                ShowInputs = !ShowInputs;
                if (owner != null && ShowInputs) owner.CollapseOthers(null, true);
            });
        }

        public void Attach(Mixer owner) { this.owner = owner; }

        // ---- every microphone that is plugged in, under the name (only when there's more than one)

        bool showInputs;
        public ObservableCollection<RouteVm> Inputs { get; private set; }
        public ICommand ToggleInputs { get; private set; }
        public bool ShowInputs { get { return showInputs; } set { if (showInputs == value) return; showInputs = value; Raise("ShowInputs"); Raise("InputsChevron"); } }
        public Geometry InputsChevron { get { return showInputs ? Glyphs.Up : Glyphs.Down; } }
        public bool HasInputs { get { return Inputs.Count > 1; } }
        public bool OneInput { get { return Inputs.Count <= 1; } }
        public string InputsTip { get { return Name + ". " + Inputs.Count + " microphones plugged in; choose which one apps use"; } }

        // From the mixer: the microphones (the default first in Windows' order, ticked), each one making itself the default.
        public void ShowInputList(List<DeviceInfo> mics, Action<string> use)
        {
            var list = new List<RouteVm>();
            foreach (var d in mics)
            {
                string id = d.Id, name = d.Name, detail = "";
                // "Microphone (PRO X 2 LIGHTSPEED)": the hardware as the name, "Microphone" under it.
                int open = name.IndexOf(" (", StringComparison.Ordinal);
                if (open > 0 && name.EndsWith(")")) { detail = name.Substring(0, open); name = name.Substring(open + 2, name.Length - open - 3); }
                list.Add(new RouteVm { Id = id, Name = name, Detail = detail, Selected = d.IsDefault, Glyph = Glyphs.Mic,
                                       Pick = new Cmd(delegate { ShowInputs = false; use(id); }) });
            }
            bool same = list.Count == Inputs.Count;
            for (int i = 0; same && i < list.Count; i++) same = list[i].Id == Inputs[i].Id && list[i].Selected == Inputs[i].Selected && list[i].Name == Inputs[i].Name;
            if (same) return;
            Inputs.Clear();
            foreach (var r in list) Inputs.Add(r);
            if (Inputs.Count <= 1) ShowInputs = false;
            Raise("HasInputs"); Raise("OneInput"); Raise("InputsTip");
        }

        public override Geometry Glyph { get { return muted ? Glyphs.MicMuted : Glyphs.Mic; } }
        public Geometry GlyphOn { get { return Glyphs.Mic; } }
        public Geometry GlyphOff { get { return Glyphs.MicMuted; } }
        public override string MuteTip { get { return muted ? "Muted. Click to turn the microphone on" : "Microphone on. Click to mute"; } }
        protected override bool UnmuteOnDrag { get { return false; } }

        // Called by the microphone switch when it mutes or unmutes (from a shortcut, the tray or Windows).
        public void ShowMuted(bool on)
        {
            if (muted == on) return;
            muted = on;
            RaiseLevel();
            if (!testing && verdict == MicVerdict.Muted) ShowTest(false, MicVerdict.None);
        }

        protected override void ApplyVolume(double v01)
        {
            if (!testing && verdict == MicVerdict.LevelZero) ShowTest(false, MicVerdict.None);
            if (Endpoint == null) return;
            if (owner != null && owner.Guard != null && owner.Guard.Id == Id) owner.Guard.Own(v01);
            LevelWriter.Set(Id, v01);
        }

        // ---- the lock beside the slider, and the history under it

        bool locked, logOn;
        int lockLevel;
        public readonly ObservableCollection<MicChange> changes = new ObservableCollection<MicChange>();
        public ObservableCollection<MicChange> Changes { get { return changes; } }
        public ICommand ClearChanges { get; private set; }
        public bool Locked
        {
            get { return locked; }
            set
            {
                if (locked == value) return;
                locked = value;
                Raise("Locked"); Raise("LockTip");
                if (owner != null && owner.Guard != null) owner.Guard.SetLock(value);
            }
        }
        public string LockTip
        {
            get { return locked ? "Locked at " + lockLevel + "%. Apps can't change it; you still can, here. Click to unlock" : "Lock this level, so apps and Windows can't change it"; }
        }
        public bool HasChanges { get { return logOn && changes.Count > 0; } }

        public void ShowGuard(bool isLocked, int level, bool log, List<MicChange> entries)
        {
            locked = isLocked; lockLevel = level; logOn = log;
            var recent = entries.AsEnumerable().Reverse().Take(3).ToList();
            bool same = recent.Count == changes.Count;
            for (int i = 0; same && i < recent.Count; i++) same = recent[i].Line() == changes[i].Line();
            if (!same)
            {
                changes.Clear();
                foreach (var c in recent) changes.Add(new MicChange { At = c.At, From = c.From, To = c.To, Who = c.Who, Blocked = c.Blocked, Count = c.Count });
            }
            Raise("Locked"); Raise("LockTip"); Raise("HasChanges");
        }

        protected override void ApplyMute(bool on)
        {
            if (owner != null && owner.Mic != null) { owner.Mic.Set(on, true); return; }
            if (Endpoint == null) return;
            try { Guid g = Audio.Context; Endpoint.SetMute(on, ref g); } catch { }
        }

        public void Release() { Audio.Release(Endpoint); Audio.Release(Meter); Endpoint = null; Meter = null; }

        // ---- the little options menu beside the mute button

        public ICommand ToggleOptions { get; private set; }
        public ICommand MoreSettings { get; private set; }

        public bool ShowOptions { get { return showOptions; } set { if (showOptions == value) return; showOptions = value; if (!value) StopTest(); Raise("ShowOptions"); Raise("OptionsChevron"); } }
        // ---- the microphone test at the top of the options: listens for a few seconds and says whether sound came through

        MicTest test;
        DispatcherTimer testTick;
        MicVerdict verdict = MicVerdict.None;
        bool testing;
        double testLevel;
        readonly ScaleTransform testScale = new ScaleTransform(0, 1);
        public ICommand ToggleTest { get; private set; }
        public bool Testing { get { return testing; } }
        public ScaleTransform TestScale { get { return testScale; } }
        public string TestButton { get { return testing ? "Stop" : "Test"; } }
        // Hearing the test back: the sound of the last test, in memory only, until the options close or a new test starts.
        byte[] recording;
        System.Media.SoundPlayer player;
        readonly Stopwatch playClock = new Stopwatch();
        double playMs, playLead;
        bool playing, playSilent;
        public ICommand TogglePlay { get; private set; }
        public bool Playing { get { return playing; } }
        public bool CanPlay { get { return !testing && recording != null; } }
        public bool TestBar { get { return testing || playing; } }
        public string PlayTip { get { return playing ? "Stop" : "Play back"; } }
        public Geometry PlayGlyph { get { return playing ? stopGlyph : playGlyph; } }
        static readonly Geometry playGlyph = Geometry.Parse("M 1.5,0 L 10,5.5 L 1.5,11 Z"), stopGlyph = Geometry.Parse("M 1,1 H 10 V 10 H 1 Z");

        public string TestTitle { get { return playing ? "Playing it back" : testing ? (muted && cfg.MicHold ? "Hold the shortcut and speak" : "Say something now") : MicTest.Title(verdict); } }
        public string TestDetail { get { return playSilent ? "Your sound is muted or at 0%" : MicTest.Detail(verdict, cfg.MicHold); } }
        public bool TestGood { get { return !testing && !playing && verdict == MicVerdict.Works; } }
        public bool TestBad { get { return !testing && !playing && verdict != MicVerdict.Works && verdict != MicVerdict.None; } }

        // Also what the self-test uses to draw each state.
        public void ShowTest(bool on, MicVerdict v, byte[] heard = null, bool play = false)
        {
            testing = on; verdict = v; recording = heard; playing = play; playSilent = false;
            testLevel = 0; testScale.ScaleX = 0;
            RaiseTest();
        }

        void RaiseTest()
        {
            Raise("Testing"); Raise("Playing"); Raise("CanPlay"); Raise("TestBar"); Raise("PlayTip"); Raise("PlayGlyph"); Raise("TestButton"); Raise("TestTitle"); Raise("TestDetail"); Raise("TestGood"); Raise("TestBad");
        }

        void StartTest()
        {
            EnsureTick();
            EndTest();
            // Hold to talk is muted until the shortcut is held, so there it listens and waits for that.
            if (muted && !cfg.MicHold) { ShowTest(false, MicVerdict.Muted); return; }
            if (volume <= 0) { ShowTest(false, MicVerdict.LevelZero); return; }
            test = new MicTest(Id);
            ShowTest(true, MicVerdict.None);
            testTick.Start();
        }

        public void EnsureTick()
        {
            if (testTick != null) return;
            testTick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
            testTick.Tick += delegate { TestTick(); };
        }

        void Play()
        {
            if (recording == null || testing) return;
            StopPlay();
            if (OutputWake.OutputSilent != null && OutputWake.OutputSilent()) { playSilent = true; RaiseTest(); return; }
            // A wireless headset that's asleep misses the first moment, so the sound leads with silence then.
            int lead = OutputWake.LeadMs;
            byte[] wav = lead > 0 ? OutputWake.Pad(recording, lead) : null;
            playLead = wav == null ? 0 : lead;
            playMs = MicTest.WavMs(recording);
            try
            {
                player = new System.Media.SoundPlayer(new MemoryStream(wav ?? recording));
                player.Play();
            }
            catch (Exception ex) { Program.Log("Microphone test: couldn't play it back: " + ex.Message); player = null; return; }
            OutputWake.Heard((int)(playLead + playMs));
            playing = true; playSilent = false;
            playClock.Restart();
            RaiseTest();
            testTick.Start();
        }

        void StopPlay()
        {
            if (!playing) return;
            playing = false;
            testTick.Stop();
            try { if (player != null) { player.Stop(); player.Dispose(); } } catch { }
            player = null;
            testScale.ScaleX = 0;
            RaiseTest();
        }

        void TestTick()
        {
            if (playing)
            {
                double at = playClock.ElapsedMilliseconds - playLead;
                testScale.ScaleX = Math.Max(0, Math.Min(1, at / playMs));
                if (at > playMs + 150) StopPlay();
                return;
            }
            if (test == null) { testTick.Stop(); return; }
            // Up at once, down gently, like Windows' own level bars.
            double now = MicTest.Bar(test.TakePeak());
            testLevel = Math.Max(now, testLevel * 0.86);
            testScale.ScaleX = testLevel;
            Raise("TestTitle");
            MicVerdict v = muted && !cfg.MicHold || test.Id != Id ? (muted ? MicVerdict.Muted : MicVerdict.Gone) : test.Result;
            if (v == MicVerdict.None) return;
            if (muted && v == MicVerdict.Silent) v = MicVerdict.Muted;
            byte[] heard = v == MicVerdict.Works || v == MicVerdict.Faint ? test.Recording : null;
            EndTest();
            Program.Log("Microphone test: " + MicTest.Title(v) + ".");
            ShowTest(false, v, heard);
        }

        void EndTest()
        {
            StopPlay();
            if (testTick != null) testTick.Stop();
            if (test != null) test.Stop();
            test = null;
        }

        // The options or the mixer closed: stop listening at once, and start afresh next time.
        public void StopTest()
        {
            EndTest();
            if (testing || verdict != MicVerdict.None) ShowTest(false, MicVerdict.None);
        }

        public Geometry OptionsChevron { get { return showOptions ? Glyphs.Up : Glyphs.Down; } }

        public void LoadSettings(Settings s)
        {
            cfg = s;
            Raise("ShortcutText"); Raise("ShortcutChip"); Raise("Hold"); Raise("Press"); Raise("Pill"); Raise("Sound"); Raise("TrayIcon"); Raise("OptionsTip");
            // The history switch shows or hides the list under the slider at once.
            if (logOn != s.MicLog) { logOn = s.MicLog; Raise("HasChanges"); }
            Raise("History");
        }

        string Combo { get { return (cfg.MicHotkey ?? "").Trim(); } }
        public string ShortcutText { get { return Combo.Length == 0 ? "No shortcut" : Combo.Replace("+", " + "); } }
        public string ShortcutChip { get { return Combo.Length == 0 ? "Options" : Combo; } }
        public string OptionsTip { get { return "Microphone options" + (Combo.Length > 0 ? ": " + ShortcutText + (cfg.MicHold ? " (hold to talk)" : " mutes every app") : ""); } }
        public bool Hold { get { return cfg.MicHold; } set { if (value) Save("MicMode", "HoldToTalk"); } }
        public bool Press { get { return !cfg.MicHold; } set { if (value) Save("MicMode", "Toggle"); } }
        public bool Pill { get { return cfg.MicPill; } set { Save("MicIndicator", value ? "true" : "false"); } }
        public bool Sound { get { return cfg.MicSound; } set { Save("MicSound", value ? "true" : "false"); } }
        public bool TrayIcon { get { return cfg.MicTray; } set { Save("MicTrayIcon", value ? "true" : "false"); } }
        // The list of recent level changes under the slider (MicLog). Off: hidden, and nothing new is kept.
        public bool History { get { return cfg.MicLog; } set { Save("MicLog", value ? "true" : "false"); } }

        void Save(string key, string value)
        {
            if (owner == null) return;
            owner.SaveSetting(key, value);
        }
    }

    class RouteVm
    {
        public string Name { get; set; }
        public string Detail { get; set; }   // the adapter, shown under the name when two outputs share a name
        public string Id { get; set; }
        public bool Selected { get; set; }
        public Geometry Glyph { get; set; }
        public bool HasDetail { get { return !string.IsNullOrEmpty(Detail); } }
        public ICommand Pick { get; set; }
    }

    class AppVm : LevelVm
    {
        readonly Mixer owner;
        public string Key = "", Path = "";
        public List<SessionInfo> Sessions = new List<SessionInfo>();
        public bool Leaving; // hidden just now: its row is folding away
        bool playing, expanded, canRoute;
        string routeId = "";
        public ICommand ToggleRoutes { get; private set; }
        public ObservableCollection<RouteVm> Routes { get; private set; }

        public AppVm(Mixer owner, string key, string path, string name)
        {
            this.owner = owner;
            Key = key; Path = path; Name = name;
            Routes = new ObservableCollection<RouteVm>();
            ToggleMute = new Cmd(delegate { Touch(); bool was = muted; SetMuted(!was); ClickTone.Play(was); }); // the same one click as the toolkit's switches
            Icon = key == "#system" ? null : Glyphs.AppIcon(path);
            Tint = key == "#system" ? Look.Brush(Color.FromRgb(0x4B, 0x55, 0x63)) : Glyphs.Tint(key);
            Initial = name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?";
            // The outputs menu opens over the mixer (the same menu the media card had); picking one closes it.
            ToggleRoutes = new Cmd(delegate { if (owner != null) { owner.CollapseOthers(null); owner.ShowAppOutputs(this); } });
        }

        ImageSource icon;
        public ImageSource Icon { get { return icon; } set { if (icon == value) return; icon = value; Raise("Icon"); Raise("RowIcon"); Raise("HasIcon"); Raise("ShowInitial"); if (owner != null) owner.Vm.PillsChanged(); else RaisePills(); } }
        public bool HasIcon { get { return Icon != null; } }
        // The icon as the row shows it: trimmed to what you can see, so every row's icon is the same size.
        public ImageSource RowIcon { get { return Look.Trimmed(Icon); } }
        public bool ShowInitial { get { return Icon == null; } }
        public Brush Tint { get; set; }
        public string Initial { get; set; }

        // A browser's row can go by the web app it's playing for a while (null: its own name and icon again).
        string ownName, shownAs;
        ImageSource ownIcon;
        string splitHint = "";
        public string SplitHint { get { return splitHint; } set { value = value ?? ""; if (splitHint == value) return; splitHint = value; Raise("SplitHint"); Raise("HasSplitHint"); } }
        public bool HasSplitHint { get { return splitHint.Length > 0; } }

        public void ShowAs(string name, ImageSource img)
        {
            if (shownAs == name) return;
            if (ownName == null) { ownName = Name; ownIcon = Icon; }
            shownAs = name;
            Name = name ?? ownName;
            Icon = name != null ? (img ?? ownIcon) : ownIcon;
            Raise("RouteTip"); Raise("RouteHeading");
        }
        // The browser's own name, even while its row goes by a web app.
        public string OwnName { get { return ownName ?? Name; } }

        // The icon's own colour; an app without an icon has the coloured letter tile, so its colour; a grey icon gets
        // the slider colour. These are the starting points: the mixer pulls look-alike rows apart (PillColor).
        public bool IsSystemSounds { get { return Key == "#system"; } }
        public Color[] PillChoices
        {
            get
            {
                if (Icon != null) { var all = Look.IconColors(Icon); return all.Length > 0 ? all : new[] { Look.SliderBase }; }
                var t = Tint as SolidColorBrush;
                return new[] { t != null ? t.Color : Look.SliderBase };
            }
        }
        protected override Brush[] Pills
        {
            get
            {
                if (IsSystemSounds) return base.Pills;
                return Look.PillBrushes(owner != null ? owner.Vm.PillColor(this) : PillChoices[0]);
            }
        }

        public bool Playing { get { return playing; } set { if (playing == value) return; playing = value; Raise("Playing"); } }
        public bool Expanded { get { return expanded; } set { if (expanded == value) return; expanded = value; Raise("Expanded"); } }
        public bool CanRoute { get { return canRoute; } set { if (canRoute == value) return; canRoute = value; Raise("CanRoute"); } }

        public string RouteId
        {
            get { return routeId; }
            set { if (routeId == value) return; routeId = value ?? ""; Raise("RouteText"); Raise("RouteInk"); Raise("RouteTip"); Raise("RouteGlyph"); }
        }

        public string RouteText
        {
            get
            {
                if (routeId.Length == 0) return "Default";
                string n = owner == null ? "" : owner.DeviceName(routeId);
                return n.Length > 0 ? n : "Other output";
            }
        }
        public Brush RouteInk { get { return (Brush)Application.Current.Resources[routeId.Length == 0 ? "Mut" : "AccentText"]; } }
        public string RouteTip
        {
            get
            {
                if (routeId.Length > 0) return Name + " plays on " + RouteText + ". Click to change";
                var d = routeDevices.FirstOrDefault(x => x.IsDefault);
                return Name + " plays on " + (d != null ? d.Name + ", the default output" : "the default output") + ". Click to change";
            }
        }
        // The chip shows the kind of output the app plays on (headset, speakers, screen) instead of its name: the
        // default output's while it follows the default, in grey; the chosen one's in the accent colour.
        List<DeviceVm> routeDevices = new List<DeviceVm>();
        public Geometry RouteGlyph
        {
            get
            {
                var d = routeId.Length == 0 ? routeDevices.FirstOrDefault(x => x.IsDefault) : routeDevices.FirstOrDefault(x => x.Id == routeId);
                return d != null ? d.KindGlyph : routeId.Length == 0 ? Glyphs.Follow : Glyphs.Other;
            }
        }
        public string RouteHeading { get { return "Play " + Name + " on"; } }

        public void BuildRoutes(List<DeviceVm> devices)
        {
            var list = new List<RouteVm>();
            string def = "";
            // Several outputs are often all called "Speakers"; those get their adapter on a second line.
            var count = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in devices) { int n; count.TryGetValue(d.Name ?? "", out n); count[d.Name ?? ""] = n + 1; }
            Func<DeviceVm, string> detail = d => count[d.Name ?? ""] > 1 && !string.IsNullOrEmpty(d.Detail) && d.Detail != d.Name ? d.Detail : "";
            string defDetail = "";
            Geometry defGlyph = Glyphs.Follow;
            foreach (var d in devices) if (d.IsDefault) { def = d.Name; defDetail = detail(d); defGlyph = d.KindGlyph; }
            routeDevices = devices.ToList();
            Raise("RouteGlyph"); Raise("RouteTip");
            list.Add(new RouteVm { Name = "Default" + (def.Length > 0 ? " (" + def + ")" : ""), Detail = defDetail, Id = "", Selected = routeId.Length == 0, Glyph = defGlyph, Pick = new Cmd(delegate { Pick(""); }) });
            foreach (var d in devices)
            {
                string id = d.Id;
                list.Add(new RouteVm { Name = d.Name, Detail = detail(d), Id = id, Selected = routeId == id, Glyph = d.KindGlyph, Pick = new Cmd(delegate { Pick(id); }) });
            }
            bool same = list.Count == Routes.Count;
            for (int i = 0; same && i < list.Count; i++) same = list[i].Id == Routes[i].Id && list[i].Selected == Routes[i].Selected && list[i].Name == Routes[i].Name && list[i].Detail == Routes[i].Detail;
            if (same) return;
            Routes.Clear();
            foreach (var r in list) Routes.Add(r);
        }

        void Pick(string id)
        {
            Expanded = false;
            if (owner != null) owner.Route(this, id);
        }

        protected override void ApplyVolume(double v01)
        {
            foreach (var s in Sessions) s.Volume = (float)v01;
            SessionWriter.Set(Key, Sessions.Select(s => s.DeviceId + "|" + s.Instance).ToArray(), v01);
        }

        protected override void ApplyMute(bool on)
        {
            foreach (var s in Sessions) { try { Guid g = Audio.Context; s.Simple.SetMute(on, ref g); s.Muted = on; } catch { } }
        }

        public void SetPeakFromSessions()
        {
            float p = 0;
            foreach (var s in Sessions) p = Math.Max(p, Audio.Peak(s.Meter));
            Peak = p;
        }
    }

    class MixerVm : Obs
    {
        bool showDevices;
        DeviceVm output;
        double listMax = 420;

        public MixerVm()
        {
            Devices = new ObservableCollection<DeviceVm>();
            Apps = new ObservableCollection<AppVm>();
            Apps.CollectionChanged += delegate { PillsChanged(); };
            output = new DeviceVm(null);
            Mic = new MicVm();
            Media = new MediaVm();
            ToggleDevices = new Cmd(delegate { ShowDevices = !ShowDevices; });
            OpenSoundSettings = new Cmd(delegate { Open("ms-settings:sound", "mmsys.cpl"); });
            OpenWindowsMixer = new Cmd(delegate { Open("ms-settings:apps-volume", "sndvol.exe"); });
            OpenSettings = new Cmd(delegate { });
            OpenKofi = new Cmd(delegate { Open("https://ko-fi.com/wanderingcrow", null); });
        }

        public static void Open(string uri, string fallback)
        {
            try { Process.Start(uri); }
            catch { try { Process.Start(fallback); } catch { } }
        }

        public ObservableCollection<DeviceVm> Devices { get; private set; }
        public ObservableCollection<AppVm> Apps { get; private set; }

        // Each app row's pill colour. Rows whose icons share a colour family (3CX, Edge and Steam are all one blue)
        // are told apart: going down the list, a row whose colour is taken uses its icon's second colour when that is
        // free, then hues still too close are pulled apart, none more than Look.HueReach from its own.
        Dictionary<AppVm, Color> pillColors;
        public Color PillColor(AppVm app)
        {
            if (pillColors == null) pillColors = SpreadPills();
            Color c;
            return pillColors.TryGetValue(app, out c) ? c : app.PillChoices[0];
        }
        public void PillsChanged()
        {
            pillColors = null;
            foreach (var a in Apps) a.RaisePills();
        }
        Dictionary<AppVm, Color> SpreadPills()
        {
            var rows = Apps.Where(a => !a.IsSystemSounds).ToList();
            var picked = new List<Color>();
            foreach (var a in rows)
            {
                var choices = a.PillChoices;
                Color pick = choices[0];
                if (picked.Any(p => Look.HueDistance(Look.Hue(p), Look.Hue(pick)) < Look.HueGap))
                    foreach (var alt in choices.Skip(1))
                        if (!picked.Any(p => Look.HueDistance(Look.Hue(p), Look.Hue(alt)) < Look.HueGap)) { pick = alt; break; }
                picked.Add(pick);
            }
            var hues = Look.SpreadHues(picked.Select(Look.Hue).ToArray());
            var map = new Dictionary<AppVm, Color>();
            for (int i = 0; i < rows.Count; i++) map[rows[i]] = Look.WithHue(picked[i], hues[i]);
            return map;
        }

        public MicVm Mic { get; private set; }
        public MediaVm Media { get; private set; }
        public ICommand ToggleDevices { get; private set; }
        public ICommand OpenSoundSettings { get; private set; }
        public ICommand OpenWindowsMixer { get; private set; }
        public ICommand ResetApps { get; set; }
        public ICommand OpenSettings { get; set; }
        public ICommand OpenKofi { get; private set; }

        public DeviceVm Output { get { return output; } set { output = value; Raise("Output"); Raise("OutputSub"); } }
        public bool ShowDevices { get { return showDevices; } set { showDevices = value; Raise("ShowDevices"); Raise("Chevron"); Raise("OutputSub"); } }
        public Geometry Chevron { get { return showDevices ? Glyphs.Up : Glyphs.Down; } }
        public string OutputSub
        {
            get
            {
                if (showDevices) return "Choose where sound plays";
                return Devices.Count > 1 ? "Output, " + Devices.Count + " available" : "Output";
            }
        }
        public string DevicesTip { get { return "Output: " + output.Label + ". Choose where sound plays"; } }

        bool showMic = true, hasMic;
        public bool ShowMic { get { return showMic && hasMic; } }
        public void SetMic(bool show, bool has) { showMic = show; hasMic = has; Raise("ShowMic"); }

        public bool NoApps { get { return Apps.Count == 0; } }
        public string EmptyText { get { return "No app is using sound right now. Apps show up here as soon as they make a sound."; } }
        public string AppsNote
        {
            get
            {
                int n = Apps.Count(a => a.Playing);
                return n == 0 ? "" : n == 1 ? "1 playing" : n + " playing";
            }
        }
        public void AppsChanged() { Raise("NoApps"); Raise("AppsNote"); Raise("OutputSub"); Raise("DevicesTip"); }

        public double ListMax { get { return listMax; } set { listMax = value; Raise("ListMax"); } }
        double panelMax = double.PositiveInfinity;
        public double PanelMax { get { return panelMax; } set { panelMax = value; Raise("PanelMax"); } }
        // Below 1 when the whole panel is shrunk to fit a scaled-up screen (see Mixer.Fit).
        double panelScale = 1;
        public double PanelScale { get { return panelScale; } set { panelScale = value; Raise("PanelScale"); Raise("PanelTextMode"); } }
        // Shrunk, words are drawn the way that stays crisp at any size (Display mode is sharp only at the size it was laid out for).
        public TextFormattingMode PanelTextMode { get { return panelScale < 1 ? TextFormattingMode.Ideal : TextFormattingMode.Display; } }
    }

    // ======================================================================
    // The app: tray icon, mixer panel, shortcuts, memory, auto-switch
    // ======================================================================

    // ======================================================================
    // Reveal: lists in the mixer open and close with a short eased slide instead of popping in
    // ======================================================================

    // The text box that takes an output's new name (right-click an output, Rename): it takes the keyboard when it
    // shows, with the name selected; Enter or clicking away keeps what you typed, Esc leaves the name as it was.
    public static class RenameBox
    {
        public static readonly DependencyProperty ActiveProperty = DependencyProperty.RegisterAttached(
            "Active", typeof(bool), typeof(RenameBox), new PropertyMetadata(false, Changed));
        public static bool GetActive(DependencyObject d) { return (bool)d.GetValue(ActiveProperty); }
        public static void SetActive(DependencyObject d, bool v) { d.SetValue(ActiveProperty, v); }

        static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var box = d as TextBox;
            if (box == null) return;
            if (box.Tag as string != "wired")
            {
                box.Tag = "wired";
                box.PreviewKeyDown += delegate(object s, KeyEventArgs k)
                {
                    var dev = box.DataContext as DeviceVm;
                    if (dev == null) return;
                    if (k.Key == Key.Enter) { k.Handled = true; dev.EditName = box.Text; dev.EndRename(true); }
                    else if (k.Key == Key.Escape) { k.Handled = true; dev.EndRename(false); }
                };
                box.LostKeyboardFocus += delegate
                {
                    var dev = box.DataContext as DeviceVm;
                    if (dev != null && dev.Renaming) { dev.EditName = box.Text; dev.EndRename(true); }
                };
            }
            if (!(bool)e.NewValue) return;
            // After the right-click menu has closed and the mixer is active again, and the list has opened.
            box.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate
            {
                if (!GetActive(box)) return;
                var win = Window.GetWindow(box);
                if (win != null && win.IsVisible && !win.IsActive) win.Activate();
                box.Focus();
                Keyboard.Focus(box);
                box.SelectAll();
            }));
        }
    }

    public static class Reveal
    {
        public static readonly DependencyProperty OpenProperty = DependencyProperty.RegisterAttached(
            "Open", typeof(bool), typeof(Reveal), new PropertyMetadata(false, Changed));
        public static bool GetOpen(DependencyObject d) { return (bool)d.GetValue(OpenProperty); }
        public static void SetOpen(DependencyObject d, bool v) { d.SetValue(OpenProperty, v); }

        static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var el = d as FrameworkElement;
            if (el == null) return;
            bool open = (bool)e.NewValue;
            var win = Window.GetWindow(el);
            el.BeginAnimation(FrameworkElement.MaxHeightProperty, null);
            el.BeginAnimation(UIElement.OpacityProperty, null);
            if (!Look.Motion || win == null || !win.IsVisible)
            {
                el.Opacity = 1;
                el.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                return;
            }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            if (open)
            {
                el.Visibility = Visibility.Visible;
                var parent = VisualTreeHelper.GetParent(el) as FrameworkElement;
                double width = parent != null && parent.ActualWidth > 0 ? parent.ActualWidth : 360;
                el.Measure(new Size(width, double.PositiveInfinity));
                double h = Math.Max(1, el.DesiredSize.Height - el.Margin.Top - el.Margin.Bottom);
                var grow = new DoubleAnimation(0, h, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
                grow.Completed += delegate { if (GetOpen(el)) el.BeginAnimation(FrameworkElement.MaxHeightProperty, null); };
                el.BeginAnimation(FrameworkElement.MaxHeightProperty, grow);
                el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            }
            else
            {
                if (el.Visibility != Visibility.Visible) return;
                var shrink = new DoubleAnimation(el.ActualHeight, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
                shrink.Completed += delegate
                {
                    if (GetOpen(el)) return;
                    el.Visibility = Visibility.Collapsed;
                    el.BeginAnimation(FrameworkElement.MaxHeightProperty, null);
                    el.BeginAnimation(UIElement.OpacityProperty, null);
                    el.Opacity = 1;
                };
                el.BeginAnimation(FrameworkElement.MaxHeightProperty, shrink);
                el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(el.Opacity, 0, TimeSpan.FromMilliseconds(120)));
            }
        }
    }

    // Is the window in front Oyster Toolkit's settings window? (Its tray panel doesn't count: that's a captionless
    // pop-up, the settings window a normal window with a title bar.)
    static class BesideSettings
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000;
        static uint lastPid;
        static bool lastToolkit;

        public static bool InFront()
        {
            try
            {
                IntPtr w = GetForegroundWindow();
                if (w == IntPtr.Zero || (GetWindowLong(w, GWL_STYLE) & WS_CAPTION) != WS_CAPTION) return false;
                uint pid;
                GetWindowThreadProcessId(w, out pid);
                if (pid != lastPid)
                {
                    lastPid = pid;
                    using (var p = Process.GetProcessById((int)pid)) lastToolkit = p.ProcessName.Equals("OysterToolkit", StringComparison.OrdinalIgnoreCase);
                }
                return lastToolkit;
            }
            catch { return false; }
        }

        public static DateTime LookStamp()
        {
            try { return File.GetLastWriteTimeUtc(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OysterToolkit", "settings.ini")); }
            catch { return DateTime.MinValue; }
        }
    }

    // Windows gives an app like this one the display scaling it started with, for as long as it runs. When Leanback
    // mode then scales the screen up, Windows stretches the finished picture: blurry, and Fit still saw a screen at
    // 100%, so the panel never shrank and the sliders didn't fit. So the closed mixer starts itself again for the new
    // scaling (Mixer.Rescale), and Fit goes by the screen's real scaling until then.
    static class ScreenScale
    {
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        // The scaling (in dots per inch) this copy was started again for, or 0.
        public static int StartedFor;

        // The scaling this copy draws at, or 0 when Windows can't say (before Windows 10 1607).
        public static int Own() { try { return (int)GetDpiForSystem(); } catch { return 0; } }

        // The main screen's scaling right now, or 0.
        public static int MainScreen() { return Of(new POINT(), 1); }

        // The scaling right now of the screen the mouse is on, or 0.
        public static int AtMouse()
        {
            var c = WF.Cursor.Position;
            return Of(new POINT { X = c.X, Y = c.Y }, 2);
        }

        static int Of(POINT p, uint flags)
        {
            try
            {
                IntPtr m = MonitorFromPoint(p, flags);
                IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4)); // per monitor: the real number, not this copy's
                try { uint x, y; return GetDpiForMonitor(m, 0, out x, out y) == 0 ? (int)x : 0; }
                finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
            }
            catch { return 0; }
        }

        public static string Percent(int dpi) { return dpi <= 0 ? "unknown" : Math.Round(dpi / 0.96).ToString(CultureInfo.InvariantCulture) + "%"; }

        // Start again? Only for a scaling this copy doesn't draw at, and never twice for the same one.
        public static bool Stale(int own, int screen, int startedFor) { return own > 0 && screen > 0 && own != screen && screen != startedFor; }
    }

    class Mixer
    {
        public readonly MixerVm Vm = new MixerVm();
        Settings cfg = new Settings();
        DateTime cfgStamp = DateTime.MinValue;
        readonly bool demo;

        Window panel;
        DateTime hiddenAt = DateTime.MinValue;
        bool warming;
        readonly DispatcherTimer slow = new DispatcherTimer(), fast = new DispatcherTimer();
        int tickCount;

        // The default output, kept open for the tray icon even while the panel is closed.
        string masterId = "";
        IAudioEndpointVolume master;
        float masterVol = -1;
        bool masterMuted;

        List<SessionInfo> held = new List<SessionInfo>(); // sessions the panel's rows use
        HashSet<string> knownOutputs;
        string lastDefault = "";
        readonly Dictionary<string, string> names = new Dictionary<string, string>();

        Tray tray;
        Hotkeys keys;
        Osd osd;
        Memory memory;
        MicSwitch mic;
        MicGuard guard;
        string lastStatus = "";

        public MicSwitch Mic { get { return mic; } }
        public MicGuard Guard { get { return guard; } }

        public Mixer(bool open)
        {
            Look.FromToolkit();
            memory = new Memory(Path.Combine(Program.Dir, "volumes.ini"));
            Vm.Mic.Attach(this);
            mic = new MicSwitch(this);
            guard = new MicGuard(this);
            ReloadSettings(true);
            Vm.OpenSettings = new Cmd(OpenToolkit);
            Vm.ResetApps = new Cmd(ResetApps);
            panel = BuildPanel();
            StartMedia();
            // Web apps with their own slider: point shortcuts the browser wrote again back at them, then keep
            // "Split all installed web apps" in line (new web apps get split while it's on).
            var tidy = new Thread(WebAppWorker);
            tidy.IsBackground = true;
            tidy.SetApartmentState(ApartmentState.STA);
            tidy.Name = "Sound Mixer web apps";
            tidy.Start();
            osd = new Osd();
            tray = new Tray(this);
            keys = new Hotkeys(this);
            keys.Register(cfg);
            mic.Start(cfg);
            tray.Visible = cfg.ShowTray;
            SystemIcon.Changed = delegate { if (tray != null) tray.Redraw(); };
            SystemIcon.Apply(cfg.ShowTray && cfg.ReplaceWindows && SystemIcon.Supported);
            TrayPin.Start(delegate { var c = cfg; return c.ShowTray && c.KeepInView; }, Program.Log, delegate
            {
                // Show the icon again so Windows moves it out from under the ^ arrow.
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (tray == null || !cfg.ShowTray) return;
                    tray.Visible = false;
                    tray.Visible = true;
                }));
            });

            slow.Interval = TimeSpan.FromMilliseconds(1000);
            slow.Tick += delegate { SlowTick(); };
            slow.Start();
            fast.Interval = TimeSpan.FromMilliseconds(33);
            fast.Tick += delegate { Meters(); };

            Listen("Exit", delegate
            {
                // Turned off in the toolkit: give Windows its volume icon back. Updates stop it the same way
                // but start it again right after, so they leave the icon as it is.
                if (File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OysterToolkit\\turned-off\\SoundMixer.run.txt")))
                    SystemIcon.Apply(false);
                Quit();
            });
            Listen("Open", delegate { if (!panel.IsVisible || warming) Show(); else panel.Activate(); });
            Listen("MicToggle", delegate { mic.Set(!mic.Muted, true); });
            Listen("MicMute", delegate { mic.Set(true, true); });
            Listen("MicUnmute", delegate { mic.Set(false, true); });
            SystemEvents.UserPreferenceChanged += delegate { Look.FromToolkit(); RefreshPills(); tray.Redraw(); };
            // Links to a web app with its own slider open in its own window (see LinkCatcher).
            OutputWake.OutputSilent = () => MasterMuted || MasterVolume < 0.005f;
            LinkCatcher.Enabled = cfg.WebAppLinks;
            try { LinkCatcher.Start(); } catch (Exception ex) { Program.Log("Links: couldn't watch for links (" + ex.Message + ")."); }

            SystemEvents.SessionSwitch += delegate(object sender, SessionSwitchEventArgs e)
            {
                if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
                else if (e.Reason == SessionSwitchReason.SessionUnlock) locked = false;
            };

            SlowTick();
            if (open) Show();
            else WarmUp();
        }

        // Draws the panel once, out of sight, when Sound Mixer starts, so the first click opens it at once.
        void WarmUp()
        {
            var h = new WindowInteropHelper(panel).EnsureHandle();
            warming = true;
            Cloak(h, true);
            panel.ShowActivated = false;
            panel.Opacity = 0;
            panel.Show();
            panel.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(delegate
            {
                panel.ShowActivated = true;
                if (warming) panel.Hide();
                warming = false;
            }));
        }

        // For the self-test: sample data only, no Windows audio, no tray.
        public Mixer() { demo = true; }

        // ---- the media card

        MediaGlow glow;
        FrameworkElement mediaWrap;
        public MediaGlow Glow { get { return glow; } }

        // Reading Windows' media controls happens on a thread of its own; the mixer only gets finished lists.
        void StartMedia()
        {
            Vm.Media.Send = delegate(MediaItem item, string what)
            {
                NowPlaying.Command(item.Id, what, item.Playing);   // for a toggle: the state the card now shows
                if (what == "toggle" && item.Playing) ListenAfterPlay(item.Id);   // the card has already flipped to Playing
            };
            Vm.Media.Changed = LabelOutput;
            Vm.Media.OpenOutputs = ShowCardOutputs;
            Vm.Media.Enabled = cfg.MediaCard && NowPlaying.Built;
            NowPlaying.SetEnabled(cfg.MediaCard);
            var d = Dispatcher.CurrentDispatcher;
            NowPlaying.Start(delegate(List<MediaItem> list)
            {
                d.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    try
                    {
                        bool was = Vm.Media.Show;
                        Vm.Media.Load(list);
                        if (was != Vm.Media.Show) Place();
                        media = list ?? new List<MediaItem>();
                        LabelBrowsers();
                    }
                    catch (Exception ex) { Program.Log("Media card: " + ex.Message); }
                }));
            });
        }

        Carousel carousel;
        FrameworkElement glowBack, glowFront, mediaList;
        public Carousel MediaCarousel { get { return carousel; } }

        void WireMedia(Window w)
        {
            try
            {
                var card = w.FindName("MediaCard") as FrameworkElement;
                mediaWrap = w.FindName("MediaWrap") as FrameworkElement;
                mediaCard = card;
                heroBox = w.FindName("HeroBox") as FrameworkElement;
                appScroll = w.FindName("AppScroll") as FrameworkElement;
                appList = w.FindName("AppList") as FrameworkElement;
                panelBox = w.FindName("Panel") as FrameworkElement;
                panelBody = w.FindName("PanelBody") as FrameworkElement;
                glowBack = w.FindName("GlowBack") as FrameworkElement;
                glowFront = w.FindName("GlowFront") as FrameworkElement;
                mediaList = w.FindName("MediaList") as FrameworkElement;
                if (card == null || mediaList == null) return;
                glow = new MediaGlow(card, (FrameworkElement)w.FindName("GlowHalo"), (Border)w.FindName("GlowBloom"), (Border)w.FindName("GlowCore"),
                                     (FrameworkElement)w.FindName("GlowRim"), (FrameworkElement)w.FindName("GlowSpec"), (FrameworkElement)w.FindName("MediaShade"));
                ConfigureGlow();
                // The carousel is the list's panel: it exists once the list has drawn.
                // (Each panel built, for the self-test's pictures too, hooks its own carousel.)
                carousel = null;
                var list = mediaList;
                EventHandler hook = null;
                hook = delegate
                {
                    var c = FindChild<Carousel>(list);
                    if (c == null) return;
                    list.LayoutUpdated -= hook;
                    HookCarousel(c);
                };
                list.LayoutUpdated += hook;
                if (demo) return;
                bool inside = false;
                // The glow lights the card in the middle only, not the side cards.
                mediaList.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    var at = e.GetPosition(card);
                    bool over = at.X >= 0 && at.Y >= 0 && at.X <= card.ActualWidth && at.Y <= card.ActualHeight;
                    if (over && !inside) { inside = true; glow.Enter(); }
                    else if (!over && inside) { inside = false; glow.Leave(); }
                    // The glow stays on over the card's buttons too, as long as the pointer is on the card.
                    if (over) glow.Move(e, false);
                };
                mediaList.MouseLeave += delegate { if (inside) { inside = false; glow.Leave(); } };
                // A touchpad's sideways swipe (and a mouse's tilt wheel) comes as WM_MOUSEHWHEEL, which WPF doesn't pass on.
                w.SourceInitialized += delegate
                {
                    var src = HwndSource.FromHwnd(new WindowInteropHelper(w).Handle);
                    if (src == null) return;
                    src.AddHook(delegate(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
                    {
                        if (msg == 0x020E && carousel != null && mediaList.IsMouseOver)
                        {
                            int delta = (short)(((long)wp >> 16) & 0xFFFF);
                            try { carousel.Wheel(delta, true); } catch { }
                            handled = true;
                        }
                        return IntPtr.Zero;
                    });
                };
            }
            catch (Exception ex) { Program.Log("Media card: couldn't set up the card (" + ex.Message + ")."); }
        }

        void HookCarousel(Carousel c)
        {
            if (c == null || carousel == c) return;
            carousel = c;
            c.ActiveMoved += PlaceGlow;
            c.InvalidateArrange();   // places the glow now, not at the next change
            if (!demo) c.Clicked += delegate { JumpToMedia(); };
            c.PreviewMouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                var d = e.OriginalSource as DependencyObject;
                CardVm card = null;
                while (d != null && card == null)
                {
                    var fe = d as FrameworkElement;
                    if (fe != null) card = fe.DataContext as CardVm;
                    d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
                }
                if (card == null) return;
                e.Handled = true;
                ShowCardMenu(card);
            };
        }

        // Right-click a card: take that player out of the lineup (it comes back when it next starts playing).
        void ShowCardMenu(CardVm card)
        {
            if (panel == null) return;
            if (rowMenu != null && !rowMenu.Visible) { rowMenu.Dispose(); rowMenu = null; }
            if (rowMenu != null) return;
            var m = new WF.ContextMenuStrip();
            string who = card.AppName.Length > 0 ? card.AppName : "this player";
            m.Items.Add(new WF.ToolStripMenuItem("Remove from lineup", null, delegate { Vm.Media.Dismiss(card); })
                { Tag = "\uE711", ToolTipText = who + " comes back the next time it starts playing." });
            ModernMenuRenderer.Style(m, true);
            bool picked = false;
            m.ItemClicked += delegate { picked = true; };
            m.Closed += delegate
            {
                panel.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    rowMenuUp = false;
                    if (rowMenu == m) rowMenu = null;
                    if (panel.IsVisible && !panel.IsActive)
                    {
                        if (picked) panel.Activate();
                        else Hide();
                    }
                }));
            };
            rowMenu = m;
            rowMenuUp = true;
            ModernMenuRenderer.ShowAt(m, WF.Cursor.Position);
        }

        // The glow (and the hover shade) follow the card in the middle as the cards move.
        void PlaceGlow(Rect r)
        {
            foreach (var g in new[] { glowBack, glowFront })
            {
                if (g == null) continue;
                var m = new Thickness(r.X, r.Y, 0, 0);
                if (g.Margin != m) g.Margin = m;
                if (Math.Abs(g.Width - r.Width) > 0.01 || double.IsNaN(g.Width)) g.Width = r.Width;
                if (Math.Abs(g.Height - r.Height) > 0.01 || double.IsNaN(g.Height)) g.Height = r.Height;
            }
        }

        static T FindChild<T>(DependencyObject d) where T : DependencyObject
        {
            if (d == null) return null;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                var t = c as T;
                if (t != null) return t;
                t = FindChild<T>(c);
                if (t != null) return t;
            }
            return null;
        }

        // ---- the output button on a card (Android's output switcher, top right)

        // The mixer row a player belongs to, to move just that app to other speakers (null: none to move).
        // After a play press, listens to the player's own audio. A web page Edge or Chrome let go quiet in the
        // background (YouTube Music after a long pause, minimized) can report Playing to Windows and still put out
        // no sound until its window is shown. Silence the whole time from 1.5 to 3.1 s after the press, while
        // Windows still says it's playing, means just that: it's paused and played again through Windows, without its
        // window coming forward. A quiet moment in a song rarely lasts that long right at a resume, and every step is logged.
        void ListenAfterPlay(string id)
        {
            int gen = NowPlaying.Presses(id);
            int samples = 0;
            float loudest = 0;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            t.Tick += delegate
            {
                t.Interval = TimeSpan.FromMilliseconds(200);
                var card = Vm.Media.Cards.FirstOrDefault(c => c.Id == id);
                if (card == null || !card.Item.Playing) { t.Stop(); return; }   // paused again, or gone: the play check handles "said yes, stayed paused"
                if (!NowPlaying.StillWanted(id, gen)) { t.Stop(); return; }     // pressed again: that press starts its own listening
                var app = AppFor(card.Item);
                var meters = app == null ? new List<IAudioMeterInformation>() : app.Sessions.Where(x => x.Meter != null).Select(x => x.Meter).ToList();
                if (meters.Count == 0) { t.Stop(); Program.Log("Media card: play: " + id + " has no sound session to listen to yet."); return; }
                foreach (var m in meters) loudest = Math.Max(loudest, Audio.Peak(m));
                if (loudest > 0.0005f) { t.Stop(); return; }
                if (++samples < 9) return;
                t.Stop();
                Program.Log("Media card: play: " + id + " says it's playing but no sound is coming out; nudging it with pause and play.");
                NowPlaying.Command(id, "wake:" + gen);
            };
            t.Start();
        }

        AppVm AppFor(MediaItem i)
        {
            if (i == null) return null;
            var rows = Vm.Apps.Where(a => !a.Leaving).ToList();
            if (WebApps.IsSeparate(i))
                return rows.FirstOrDefault(a => a.Key.StartsWith("web:", StringComparison.Ordinal) && string.Equals(a.Name, i.AppName, StringComparison.OrdinalIgnoreCase));
            if (i.Process.Length == 0) return null;
            var mine = rows.Where(a => !a.Key.StartsWith("web:", StringComparison.Ordinal) && a.Path.Length > 0 &&
                                       string.Equals(Path.GetFileNameWithoutExtension(a.Path), i.Process, StringComparison.OrdinalIgnoreCase)).ToList();
            return mine.FirstOrDefault(a => a.Playing) ?? mine.FirstOrDefault();
        }

        static string KindGlyph(DeviceKind k)
        {
            switch (k)
            {
                case DeviceKind.Headphones: return "\uE7F6";
                case DeviceKind.Screen: return "\uE7F4";
                default: return "\uE7F5";
            }
        }

        // Several outputs are often all called "Speakers" (a USB headset, the motherboard, a screen); those go by
        // their hardware ("PRO X 2 LIGHTSPEED") so they can be told apart, as the mixer's output list does.
        string OutLabel(DeviceVm d) { return DeviceVm.LabelFor(d, Vm.Devices); }

        // Where a player's sound really goes: the output its app's playing session is on, else the app's chosen
        // output, else Windows' default.
        DeviceVm PlaysOn(AppVm app)
        {
            if (app != null && app.Sessions != null)
            {
                var live = app.Sessions.Where(s => s.Active).Select(s => s.DeviceId).Distinct().ToList();
                if (live.Count == 1) { var d = Vm.Devices.FirstOrDefault(x => x.Id == live[0]); if (d != null) return d; }
            }
            string id = app != null ? app.RouteId : "";
            return id.Length > 0 ? Vm.Devices.FirstOrDefault(d => d.Id == id) : Vm.Devices.FirstOrDefault(d => d.IsDefault);
        }

        void LabelOutput(CardVm card)
        {
            if (card == null) return;
            var dev = PlaysOn(AppFor(card.Item));
            if (dev == null || dev.Id.Length == 0) { card.SetOutput("", "\uE7F5", ""); return; }
            string who = card.AppName.Length > 0 ? card.AppName : "It";
            string name = OutLabel(dev);
            card.SetOutput(name, KindGlyph(dev.Kind), who + " plays on " + name + ". Click to change");
        }

        public void LabelOutputs() { foreach (var c in Vm.Media.Cards) LabelOutput(c); }

        // Lists the outputs: picking one moves just this app there (or, if it can't be moved on its own, changes
        // the default output). At the bottom, Cast opens Windows' own Cast panel (Win+K) for TVs and speakers.
        void ShowCardOutputs(CardVm card)
        {
            if (card == null) return;
            ShowAppOutputs(AppFor(card.Item));
        }

        // An app's round output button: the outputs menu, over the mixer, at the pointer.
        public void ShowAppOutputs(AppVm app)
        {
            if (panel == null) return;
            if (rowMenu != null && !rowMenu.Visible) { rowMenu.Dispose(); rowMenu = null; }
            if (rowMenu != null) return;
            bool perApp = app != null && Routing.Available && Vm.Devices.Count > 1;
            var m = new WF.ContextMenuStrip();
            var def = Vm.Devices.FirstOrDefault(d => d.IsDefault);
            if (perApp)
            {
                string cur = app.RouteId;
                var item = new WF.ToolStripMenuItem("Default" + (def != null ? " (" + OutLabel(def) + ")" : ""), null, delegate { Route(app, ""); LabelOutputs(); })
                    { Tag = def != null ? KindGlyph(def.Kind) : "\uE7F5", Checked = cur.Length == 0, ToolTipText = app.Name + " follows Windows' default output." };
                m.Items.Add(item);
                foreach (var d in Vm.Devices.ToList())
                {
                    string id = d.Id;
                    m.Items.Add(new WF.ToolStripMenuItem(OutLabel(d), null, delegate { Route(app, id); LabelOutputs(); })
                        { Tag = KindGlyph(d.Kind), Checked = cur == id, ToolTipText = OutLabel(d) != d.Name ? d.Name + " on " + d.Detail : "" });
                }
            }
            else
            {
                var on = PlaysOn(app);
                foreach (var d in Vm.Devices.ToList())
                {
                    string id = d.Id;
                    string label = OutLabel(d);
                    m.Items.Add(new WF.ToolStripMenuItem(label, null, delegate { UseOutput(id); LabelOutputs(); })
                        { Tag = KindGlyph(d.Kind), Checked = on != null ? d == on : d.IsDefault, ToolTipText = "Everything plays on " + (label != d.Name ? d.Name + " (" + d.Detail + ")" : d.Name) + "." });
                }
            }
            if (m.Items.Count > 0) m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add(new WF.ToolStripMenuItem("Cast to a device", null, delegate { castAfter = true; })
                { Tag = "\uEC15", ToolTipText = "Opens Windows' Cast panel, for TVs and wireless speakers nearby." });
            ModernMenuRenderer.Style(m, true);
            bool picked = false;
            m.ItemClicked += delegate { picked = true; };
            m.Closed += delegate
            {
                panel.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    rowMenuUp = false;
                    if (rowMenu == m) rowMenu = null;
                    if (castAfter) { castAfter = false; Hide(); OpenCast(); return; }
                    if (panel.IsVisible && !panel.IsActive)
                    {
                        if (picked) panel.Activate();
                        else Hide();
                    }
                }));
            };
            rowMenu = m;
            rowMenuUp = true;
            ModernMenuRenderer.ShowAt(m, WF.Cursor.Position);
        }
        bool castAfter;

        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        // Win+K: Windows' Cast panel (Quick Settings on Windows 11, Connect on Windows 10).
        static void OpenCast()
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            t.Tick += delegate
            {
                t.Stop();
                try
                {
                    keybd_event(0x5B, 0, 0, UIntPtr.Zero);
                    keybd_event(0x4B, 0, 0, UIntPtr.Zero);
                    keybd_event(0x4B, 0, 2, UIntPtr.Zero);
                    keybd_event(0x5B, 0, 2, UIntPtr.Zero);
                }
                catch (Exception ex) { Program.Log("Couldn't open Cast: " + ex.Message); }
            };
            t.Start();
        }

        void ConfigureGlow()
        {
            if (glow != null) glow.Configure(cfg.MediaGlow, cfg.GlowStyle, cfg.GlowColor, cfg.GlowBrightness, cfg.GlowSize);
        }

        // Clicking the card: a short pulse of the glow, the mixer closes, and the tab or window that's playing comes forward.
        void JumpToMedia()
        {
            var item = Vm.Media.Current;
            if (item == null) return;
            glow.Pulse();
            TabJump.Start(item);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
            t.Tick += delegate { t.Stop(); Hide(); };
            t.Start();
        }

        // While the mixer stays open beside the toolkit's settings window: a quick look, a few times a second, for the
        // settings window losing the front (then the mixer closes, as if it had lost it itself) and for changes to
        // the mixer's settings and the toolkit's look (accent, light or dark, tint), so they show at once.
        DispatcherTimer beside;
        DateTime lookStamp;

        void KeepBesideSettings()
        {
            if (beside == null)
            {
                beside = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                beside.Tick += delegate
                {
                    if (!panel.IsVisible || panel.IsActive || closing) { beside.Stop(); return; }
                    if (!BesideSettings.InFront()) { beside.Stop(); Hide(); return; }
                    ReloadSettings(false);
                    DateTime stamp = BesideSettings.LookStamp();
                    if (stamp != lookStamp) { lookStamp = stamp; Look.FromToolkit(); RefreshPills(); }
                };
            }
            lookStamp = BesideSettings.LookStamp();
            beside.Start();
        }

        void Listen(string what, Action act)
        {
            var ev = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\SoundMixer_" + what);
            var d = Dispatcher.CurrentDispatcher;
            ThreadPool.RegisterWaitForSingleObject(ev, delegate { d.BeginInvoke(act); }, null, -1, false);
        }

        public Window BuildPanel()
        {
            Window w;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Mixer.xaml"))
            {
                if (s == null) throw new FileNotFoundException("Sound Mixer was built without Mixer.xaml.");
                Tips.Defaults();
                // The carousel's attached properties must exist before the XAML names them.
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Carousel).TypeHandle);
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Morph).TypeHandle);
                w = (Window)XamlReader.Load(s);
            }
            Tips.Place(w.Resources[typeof(ToolTip)] as Style);
            Look.Shape(w, Look.Pills, Look.Glass);
            w.DataContext = Vm;
            WireMedia(w);
            if (demo) return w;
            w.Deactivated += delegate
            {
                if (rowMenuUp) return;
                // Pressing a player's like button can pull its window forward for a moment (the browser focuses the
                // button it clicks); the press puts the mixer back in front, so it stays open.
                if ((DateTime.UtcNow - Likes.LastPress).TotalSeconds < 2) return;
                // Oyster Toolkit's settings window came to the front: the mixer stays open beside it, so each change
                // made there shows here as it's made. It closes as usual once anything else comes to the front.
                // (Windows can say which window is in front a moment after it tells the mixer it lost the front: look again then.)
                if (BesideSettings.InFront()) { KeepBesideSettings(); return; }
                w.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
                {
                    if (w.IsActive || !w.IsVisible) return;
                    if (BesideSettings.InFront()) { KeepBesideSettings(); return; }
                    Hide();
                }));
            };
            // Right-click an output or a microphone, in its list, for Hide from list. Right-click the output's name at
            // the top, or the microphone's name, to bring back one you hid, even when its list has nothing left to open.
            w.PreviewMouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                FrameworkElement outRow;
                string header = DeviceTarget(e.OriginalSource as DependencyObject, w, out outRow);
                if (header == "OutputHeader")
                {
                    var cur = Vm.Devices.FirstOrDefault(x => x.IsDefault);
                    if (cur == null) return;
                    e.Handled = true;
                    ShowOutputMenu(cur, WF.Cursor.Position);
                    return;
                }
                if (header == "MicHeader")
                {
                    var cur = Vm.Mic.Inputs.FirstOrDefault(x => x.Selected);
                    if (cfg.HiddenInputs.Count == 0 && Vm.Mic.Inputs.Count <= 1) return;   // nothing to hide or bring back
                    e.Handled = true;
                    ShowInputMenu(cur, WF.Cursor.Position);
                    return;
                }
                if (outRow == null) return;
                var outRoute = outRow.DataContext as RouteVm;
                var outDev = outRow.DataContext as DeviceVm;
                string outId = outRoute != null ? outRoute.Id : outDev != null ? outDev.Id : null;
                if (string.IsNullOrEmpty(outId)) return;   // not an output (or the "Default" row under a pill)
                if (outRoute != null && Vm.Mic.Inputs.Contains(outRoute))
                {
                    e.Handled = true;
                    ShowInputMenu(outRoute, WF.Cursor.Position);
                    return;
                }
                var outVm = Vm.Devices.FirstOrDefault(x => x.Id == outId);
                if (outVm == null) return;
                e.Handled = true;
                ShowOutputMenu(outVm, WF.Cursor.Position);
            };
            // Right-click an app (or press the menu key on it) for Hide from mixer.
            var appList = w.FindName("AppList") as UIElement;
            if (appList != null)
            {
                appList.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    var a = RowOf(e.OriginalSource as DependencyObject);
                    if (a == null) return;
                    e.Handled = true;
                    ShowRowMenu(a, WF.Cursor.Position);
                };
                appList.PreviewKeyDown += delegate(object s, KeyEventArgs e)
                {
                    bool menuKey = e.Key == Key.Apps || (e.Key == Key.System && e.SystemKey == Key.F10 && (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
                    if (!menuKey) return;
                    var el = e.OriginalSource as FrameworkElement;
                    var a = RowOf(el);
                    if (a == null || el == null) return;
                    e.Handled = true;
                    var pt = el.PointToScreen(new Point(0, el.ActualHeight));
                    ShowRowMenu(a, new SD.Point((int)pt.X, (int)pt.Y));
                };
            }
            // Esc closes the mixer, except while an output's name is being typed (there it puts the name back).
            w.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape && !(e.OriginalSource is TextBox)) { Hide(); e.Handled = true; } };
            w.SizeChanged += delegate { Place(); };
            // The window keeps its size, so also fit again whenever the panel inside it grows or shrinks (a list or
            // the microphone's options opening, the history under the mic slider).
            var box = w.FindName("PanelBody") as FrameworkElement;
            if (box != null) box.SizeChanged += delegate(object s, SizeChangedEventArgs e) { if (e.HeightChanged) Place(); };
            // And when an app joins or leaves while the list scrolls (the panel itself doesn't change size then).
            var rows = w.FindName("AppList") as FrameworkElement;
            if (rows != null) rows.SizeChanged += delegate(object s, SizeChangedEventArgs e) { if (e.HeightChanged) Place(); };
            // Scroll over a slider to change it, a little at a time.
            w.AddHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(delegate(object s, MouseWheelEventArgs e)
            {
                var slider = FindParent<Slider>(e.OriginalSource as DependencyObject);
                if (slider == null) return;
                slider.Value = Math.Max(0, Math.Min(100, slider.Value + Math.Sign(e.Delta) * cfg.ScrollStep));
                e.Handled = true;
            }), true);
            return w;
        }

        // ---- hiding apps from the list

        bool rowMenuUp;
        WF.ContextMenuStrip rowMenu;

        // The app row something in the list belongs to (not the outputs listed under a row's pill).
        static AppVm RowOf(DependencyObject d)
        {
            var fe = d as FrameworkElement ?? FindParent<FrameworkElement>(d);
            return fe == null ? null : fe.DataContext as AppVm;
        }

        void ShowRowMenu(AppVm a, SD.Point at)
        {
            if (a.Leaving) return;
            if (rowMenu != null && !rowMenu.Visible) { rowMenu.Dispose(); rowMenu = null; }
            if (rowMenu != null) return; // one is still fading out
            var m = new WF.ContextMenuStrip();
            // Web apps: a browser's row offers its installed web apps a slider of their own; such an app's row
            // offers to move it back.
            if (a.Key.StartsWith("web:", StringComparison.Ordinal))
            {
                var web = WebApps.All().FirstOrDefault(w => w.Key == a.Key);
                if (web != null)
                    m.Items.Add(new WF.ToolStripMenuItem("Move back into " + web.BrowserName, null, delegate { MergeWebApp(web); })
                    { Tag = "\uE7A7", ToolTipText = web.Name + " goes back to sharing " + web.BrowserName + "'s slider. Its shortcuts open it in " + web.BrowserName + " again." });
            }
            else if (WebApps.IsBrowser(a.Key))
            {
                foreach (var inst in WebApps.InstalledIn(a.Key).Take(6))
                {
                    var i = inst;
                    m.Items.Add(new WF.ToolStripMenuItem("Give " + i.Name + " its own slider", null, delegate { SeparateWebApp(i); })
                    { Tag = "\uE8A7", ToolTipText = i.Name + " opens in a window of its own, so Windows can set its volume apart from your other tabs. You sign in there once." });
                }
            }
            if (m.Items.Count > 0) m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add(new WF.ToolStripMenuItem("Hide from mixer", null, delegate { HideApp(a); }) { Tag = "\uED1A", ToolTipText = "It keeps playing at its volume. Bring it back from this menu or the toolkit's Sound Mixer page." });
            var hidden = cfg.HiddenApps;
            if (hidden.Count > 0)
            {
                m.Items.Add(new WF.ToolStripSeparator());
                foreach (var h in hidden.Take(8))
                {
                    string key = h[0];
                    m.Items.Add(new WF.ToolStripMenuItem("Show " + h[1], null, delegate { ShowHiddenApp(key); }) { Tag = "\uE890" });
                }
            }
            ModernMenuRenderer.Style(m, true);
            bool picked = false;
            m.ItemClicked += delegate { picked = true; };
            m.Closed += delegate
            {
                panel.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    rowMenuUp = false;
                    if (rowMenu == m) rowMenu = null;
                    // The mixer stays open after a pick; a click somewhere else closes both, as usual.
                    if (panel.IsVisible && !panel.IsActive)
                    {
                        if (picked) panel.Activate();
                        else Hide();
                    }
                }));
            };
            rowMenu = m;
            rowMenuUp = true;
            ModernMenuRenderer.ShowAt(m, at);
        }

        void ShowOutputMenu(DeviceVm d, SD.Point at)
        {
            if (rowMenu != null && !rowMenu.Visible) { rowMenu.Dispose(); rowMenu = null; }
            if (rowMenu != null) return;
            var m = new WF.ContextMenuStrip();
            string id = d.Id, name = OutLabel(d);
            var dev = d;
            m.Items.Add(new WF.ToolStripMenuItem("Rename", null, delegate { StartRename(dev); }) { Tag = "\uE8AC" });
            if (d.Custom.Length > 0)
                m.Items.Add(new WF.ToolStripMenuItem("Use Windows' name (" + d.OrigName + ")", null, delegate { RenameOutput(dev.Id, dev.OrigName, dev.OrigDetail, ""); }) { Tag = "\uE7A7" });
            if (d.IsDefault)
                m.Items.Add(new WF.ToolStripMenuItem("Hide from list", null, (EventHandler)null)
                    { Tag = "\uED1A", Enabled = false, ToolTipText = "It's Windows' default output. Pick another one first to hide it." });
            else
                m.Items.Add(new WF.ToolStripMenuItem("Hide from list", null, delegate { HideOutput(id, name); })
                    { Tag = "\uED1A", ToolTipText = name + " leaves every list in Sound Mixer. Apps already playing on it keep playing there." });
            AddShowHidden(m, cfg.HiddenOutputs, ShowHiddenOutput);
            PopMenu(m, at);
        }

        // What a right-click landed on: "OutputHeader" or "MicHeader" (the output's or the microphone's name), or a row
        // of a list (row set; returns null). Not the master volume card, which shows the default output too.
        public static string DeviceTarget(DependencyObject from, DependencyObject stop, out FrameworkElement row)
        {
            row = null;
            for (var up = from; up != null && up != stop; up = up is Visual ? VisualTreeHelper.GetParent(up) : null)
            {
                var fe = up as FrameworkElement;
                if (fe != null && (fe.Name == "OutputHeader" || fe.Name == "MicHeader")) return fe.Name;
                if (up is ContentPresenter && ItemsControl.ItemsControlFromItemContainer(up) != null) { row = (FrameworkElement)up; return null; }
            }
            return null;
        }

        // The microphones the list shows: hidden ones are left out, but never Windows' default (the one in use).
        public static List<DeviceInfo> VisibleInputs(List<DeviceInfo> mics, HashSet<string> hidden)
        {
            return mics.Where(d => d.IsDefault || !hidden.Contains(d.Id)).ToList();
        }

        // Right-click a microphone in the microphone list (or the microphone's name) for Hide from list, and to bring
        // back the ones you hid. cur is the row clicked, or the microphone in use; null when there's no row for it.
        void ShowInputMenu(RouteVm cur, SD.Point at)
        {
            if (rowMenu != null && !rowMenu.Visible) { rowMenu.Dispose(); rowMenu = null; }
            if (rowMenu != null) return;
            var m = new WF.ContextMenuStrip();
            if (cur != null)
            {
                string id = cur.Id, name = cur.Name;
                if (cur.Selected)
                    m.Items.Add(new WF.ToolStripMenuItem("Hide from list", null, (EventHandler)null)
                        { Tag = "\uED1A", Enabled = false, ToolTipText = "It's the microphone in use. Pick another one first to hide it." });
                else
                    m.Items.Add(new WF.ToolStripMenuItem("Hide from list", null, delegate { HideInput(id, name); })
                        { Tag = "\uED1A", ToolTipText = name + " leaves the microphone list. Apps using it keep using it." });
            }
            AddShowHidden(m, cfg.HiddenInputs, ShowHiddenInput);
            if (m.Items.Count == 0) { m.Dispose(); return; }
            PopMenu(m, at);
        }

        // "Show <name>" for each hidden device, under a line, so a right-click brings any of them back.
        static void AddShowHidden(WF.ContextMenuStrip m, List<string[]> hidden, Action<string> show)
        {
            if (hidden.Count == 0) return;
            if (m.Items.Count > 0) m.Items.Add(new WF.ToolStripSeparator());
            foreach (var h in hidden.Take(8))
            {
                string hid = h[0];
                m.Items.Add(new WF.ToolStripMenuItem("Show " + h[1], null, delegate { show(hid); })
                    { Tag = "\uE890", ToolTipText = "Puts " + h[1] + " back in the list." });
            }
        }

        // Shows a device menu over the mixer; the mixer stays open after a pick and closes if you click away.
        void PopMenu(WF.ContextMenuStrip m, SD.Point at)
        {
            ModernMenuRenderer.Style(m, true);
            bool picked = false;
            m.ItemClicked += delegate { picked = true; };
            m.Closed += delegate
            {
                panel.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    rowMenuUp = false;
                    if (rowMenu == m) rowMenu = null;
                    if (panel.IsVisible && !panel.IsActive)
                    {
                        if (picked) panel.Activate();
                        else Hide();
                    }
                }));
            };
            rowMenu = m;
            rowMenuUp = true;
            ModernMenuRenderer.ShowAt(m, at);
        }

        // A name of your own for an output (right-click, Rename). Kept in settings.ini by the device's id, which
        // stays the same while the device is plugged in, out, or into another port of the same kind.
        string CustomName(string id)
        {
            string n;
            return id != null && cfg.OutputNames.TryGetValue(id, out n) ? n : "";
        }

        string Shown(DeviceInfo d)
        {
            string c = CustomName(d.Id);
            return c.Length > 0 ? c : d.Name;
        }

        public void StartRename(DeviceVm d)
        {
            foreach (var x in Vm.Devices) if (x != d) x.EndRename(false);
            // Typed in place, in the outputs list, which opens if it's closed.
            if (!Vm.ShowDevices) Vm.ShowDevices = true;
            d.BeginRename();
        }

        public void RenameOutput(string id, string origName, string origDetail, string name)
        {
            name = (name ?? "").Replace('|', ' ').Replace('>', ' ').Trim();
            if (name.Length > 60) name = name.Substring(0, 60).Trim();
            // The same as Windows' name is no name of its own.
            if (string.Equals(name, origName, StringComparison.Ordinal)) name = "";
            var list = new List<string[]>();
            foreach (var kv in cfg.OutputNames)
                if (!string.Equals(kv.Key, id, StringComparison.OrdinalIgnoreCase)) list.Add(new[] { kv.Key, kv.Value, "" });
            if (name.Length > 0) list.Add(new[] { id, name, origName + (origDetail.Length > 0 ? " (" + origDetail + ")" : "") });
            Program.Log(name.Length > 0 ? "Renamed the output " + origName + " (" + id + ") to " + name + "." : "The output " + origName + " (" + id + ") goes by Windows' name again.");
            SaveSettings(new Dictionary<string, string> { { "OutputNames", Settings.JoinHidden(list) } });
            Refresh(panel != null && panel.IsVisible);
            if (tray != null) tray.Redraw();
        }

        public void HideOutput(string id, string name)
        {
            var list = new List<string[]>(cfg.HiddenOutputs);
            list.RemoveAll(h => string.Equals(h[0], id, StringComparison.OrdinalIgnoreCase));
            list.Add(new[] { id, name, "" });
            Program.Log("Hid the output " + name + " (" + id + ").");
            SaveSettings(new Dictionary<string, string> { { "HiddenOutputs", Settings.JoinHidden(list) } });
            if (panel != null && panel.IsVisible) Refresh(true);
        }

        public void ShowHiddenOutput(string id)
        {
            var list = new List<string[]>(cfg.HiddenOutputs);
            if (list.RemoveAll(h => string.Equals(h[0], id, StringComparison.OrdinalIgnoreCase)) == 0) return;
            Program.Log("Showing the output " + id + " again.");
            SaveSettings(new Dictionary<string, string> { { "HiddenOutputs", Settings.JoinHidden(list) } });
            if (panel != null && panel.IsVisible) Refresh(true);
        }

        public void HideInput(string id, string name)
        {
            var list = new List<string[]>(cfg.HiddenInputs);
            list.RemoveAll(h => string.Equals(h[0], id, StringComparison.OrdinalIgnoreCase));
            list.Add(new[] { id, name, "" });
            Program.Log("Hid the microphone " + name + " (" + id + ").");
            SaveSettings(new Dictionary<string, string> { { "HiddenInputs", Settings.JoinHidden(list) } });
            if (panel != null && panel.IsVisible) Refresh(true);
        }

        public void ShowHiddenInput(string id)
        {
            var list = new List<string[]>(cfg.HiddenInputs);
            if (list.RemoveAll(h => string.Equals(h[0], id, StringComparison.OrdinalIgnoreCase)) == 0) return;
            Program.Log("Showing the microphone " + id + " again.");
            SaveSettings(new Dictionary<string, string> { { "HiddenInputs", Settings.JoinHidden(list) } });
            if (panel != null && panel.IsVisible) Refresh(true);
        }

        // ---- web apps with a slider of their own

        // One thread does all the automatic web app work, a pass at a time, so turning the switch off and on
        // quickly never runs two passes at once: each pass does what the switch says when it starts, and a change
        // during a pass just makes another pass follow. While on, it looks for newly installed web apps each minute.
        readonly AutoResetEvent webAppWake = new AutoResetEvent(false);

        void WebAppWorker()
        {
            try { WebApps.Tidy(); } catch (Exception ex) { Program.Log("Web apps: " + ex.Message); }
            bool? last = null;
            var d = panel != null ? panel.Dispatcher : null;
            while (true)
            {
                webWork = true;
                bool on = cfg.SplitWebApps;
                if (on || last == true || (last == null && WebApps.All().Any(a => a.Auto)))
                {
                    int n = 0;
                    try { n = WebApps.SplitAll(on); }
                    catch (Exception ex) { Program.Log("Split all web apps: " + ex.Message); }
                    if (n > 0)
                    {
                        Program.Log((on ? "Gave " + n + " web app(s) their own slider." : "Moved " + n + " web app(s) back into their browser."));
                        if (d != null) d.BeginInvoke(new Action(delegate
                        {
                            if (statusOutputs != null) WriteStatus(statusOutputs);
                            if (panel != null && panel.IsVisible) Refresh(true);
                        }));
                    }
                }
                // Each one installed inside its own copy too, so its site stops offering to install it.
                int waiting = 0;
                try { waiting = WebApps.InstallMissing(); }
                catch (Exception ex) { Program.Log("Web apps: " + ex.Message); }
                last = on;
                webWork = false;
                webAppWake.WaitOne(on || waiting > 0 ? 60000 : Timeout.Infinite);
            }
        }

        // Reads the browser's files and starts the app's own window off the mixer's thread; a note says how it went.
        void SeparateWebApp(WebApps.Installed i)
        {
            var d = Dispatcher.CurrentDispatcher;
            var t = new Thread(delegate()
            {
                string problem;
                WebApps.App made = null;
                try { problem = WebApps.Separate(i, out made); }
                catch (Exception ex) { problem = "Couldn't give " + i.Name + " its own slider"; Program.Log(problem + ": " + ex.Message); }
                var icon = made != null ? WebApps.IconOf(made) : null;
                d.BeginInvoke(new Action(delegate
                {
                    osd.Show(icon, null, problem ?? i.Name + " has its own slider now", -1);
                    if (panel != null && panel.IsVisible) Refresh(true);
                }));
                if (made != null) WebApps.Learn(made);
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Name = "Sound Mixer web app";
            t.Start();
        }

        void MergeWebApp(WebApps.App web)
        {
            WebApps.Merge(web);
            osd.Show(WebApps.IconOf(web), null, web.Name + " is back in " + web.BrowserName, -1);
            if (panel != null && panel.IsVisible) Refresh(true);
        }

        public void HideApp(AppVm a)
        {
            if (a == null || a.Leaving) return;
            var list = new List<string[]>(cfg.HiddenApps);
            list.RemoveAll(h => string.Equals(h[0], a.Key, StringComparison.OrdinalIgnoreCase));
            list.Add(new[] { a.Key, a.OwnName, a.Path });
            Program.Log("Hid " + a.Name + " from the mixer (" + a.Key + ").");
            SaveSettings(new Dictionary<string, string> { { "HiddenApps", Settings.JoinHidden(list) } });
        }

        public void ShowHiddenApp(string key)
        {
            var list = new List<string[]>(cfg.HiddenApps);
            if (list.RemoveAll(h => string.Equals(h[0], key, StringComparison.OrdinalIgnoreCase)) == 0) return;
            Program.Log("Showing " + key + " in the mixer again.");
            SaveSettings(new Dictionary<string, string> { { "HiddenApps", Settings.JoinHidden(list) } });
        }

        // After the hidden list changes: hidden rows fold away; shown-again apps come back at once.
        void ApplyHidden(HashSet<string> before)
        {
            if (panel == null) return;
            foreach (var a in Vm.Apps.ToList()) if (!a.Leaving && cfg.HiddenKeys.Contains(a.Key)) Leave(a);
            if (before != null && before.Any(k => !cfg.HiddenKeys.Contains(k)) && panel.IsVisible) Refresh(true);
        }

        // Folds the row away (height and opacity), then takes it out of the list. The app's volume isn't touched.
        void Leave(AppVm a)
        {
            a.Leaving = true;
            a.Expanded = false;
            a.Sessions = new List<SessionInfo>(); // still held by the mixer, released with the rest
            var list = panel.FindName("AppList") as ItemsControl;
            var box = list == null ? null : list.ItemContainerGenerator.ContainerFromItem(a) as FrameworkElement;
            Action gone = delegate
            {
                Vm.Apps.Remove(a);
                Vm.AppsChanged();
            };
            if (box == null || !Look.Motion || !panel.IsVisible || box.ActualHeight <= 0) { gone(); return; }
            box.ClipToBounds = true;
            box.IsHitTestVisible = false;
            var shrink = new DoubleAnimation(box.ActualHeight, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
            shrink.Completed += delegate { gone(); };
            box.BeginAnimation(FrameworkElement.MaxHeightProperty, shrink);
            box.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(box.Opacity, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && !(d is T)) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }

        // ---- settings

        void ReloadSettings(bool force)
        {
            DateTime stamp;
            try { stamp = File.Exists(Settings.PathOf) ? File.GetLastWriteTimeUtc(Settings.PathOf) : DateTime.MinValue; } catch { return; }
            if (!force && stamp == cfgStamp) return;
            cfgStamp = stamp;
            bool wanted = cfg.ShowTray && cfg.ReplaceWindows && SystemIcon.Supported;
            bool kept = cfg.ShowTray && cfg.KeepInView;
            var hiddenBefore = cfg.HiddenKeys;
            cfg = Settings.Load();
            LinkCatcher.Enabled = cfg.WebAppLinks;
            if (!force && !kept && cfg.ShowTray && cfg.KeepInView) TrayPin.Soon();
            if (Look.SlidersDiffer(cfg.SliderColors, cfg.SliderGlow)) Look.Sliders(cfg.SliderColors, cfg.SliderGlow, !force);
            Look.Shape(panel, cfg.Pills, cfg.GlassPanel);
            RefreshPills();
            if (keys != null) keys.Register(cfg);
            if (mic != null) mic.Configure(cfg);
            if (guard != null) guard.Configure(cfg);
            Vm.Mic.LoadSettings(cfg);
            Vm.Media.Enabled = cfg.MediaCard && NowPlaying.Built;
            NowPlaying.SetEnabled(cfg.MediaCard);
            ConfigureGlow();
            if (tray != null) tray.Visible = cfg.ShowTray;
            if (tray != null)
            {
                bool want = cfg.ShowTray && cfg.ReplaceWindows && SystemIcon.Supported;
                if (want != wanted) SystemIcon.Retry();
                SystemIcon.Apply(want);
            }
            foreach (var d in Vm.Devices) d.LoadPreferred(cfg.Preferred.Contains(d.Id));
            if (!hiddenBefore.SetEquals(cfg.HiddenKeys)) ApplyHidden(hiddenBefore);
            webAppWake.Set();
            if (!force) Program.Log("Settings changed.");
        }

        public Settings Cfg { get { return cfg; } }

        public void SaveSettings(Dictionary<string, string> pairs)
        {
            Settings.SaveMany(pairs);
            ReloadSettings(true);
        }

        // The lock or the history changed: show it in the mixer and tell the tray app.
        public void MicGuardChanged()
        {
            if (guard == null) return;
            Vm.Mic.ShowGuard(guard.LockedHere, guard.LockLevel, cfg.MicLog, guard.Entries);
            if (!demo && tray != null) WriteStatus(statusOutputs);
        }

        // The lock just put the level back: move the slider now rather than at the next refresh.
        public void MicLevelShown(string id, int level)
        {
            if (Vm.Mic.Id == id) Vm.Mic.Load(level / 100.0, Vm.Mic.Muted);
        }

        // A change from the mixer's own options menu: saved, then used at once.
        public void SaveSetting(string key, string value)
        {
            Settings.Save(key, value);
            ReloadSettings(true);
            Program.Log("Settings changed in the mixer: " + key + "=" + value + ".");
        }

        // ---- panel

        public void TogglePanel()
        {
            if (panel.IsVisible && !warming) { Hide(); return; }
            if ((DateTime.UtcNow - hiddenAt).TotalMilliseconds < 350) return; // the click that closed it
            Show();
        }

        // The pill sliders' colours follow the theme and the slider colour, so rows pick them up again after a change.
        void RefreshPills()
        {
            if (Vm.Output != null) Vm.Output.RaisePills();
            Vm.Mic.RaisePills();
            Vm.PillsChanged();
        }

        public void Show()
        {
            Look.FromToolkit();
            RefreshPills();
            ConfigureGlow();
            NowPlaying.SetOpen(true);
            Vm.Media.Alive = !NowPlaying.Stuck;
            Refresh(true);
            Vm.ShowDevices = false;
            Vm.Mic.ShowOptions = false;
            foreach (var a in Vm.Apps) a.Expanded = false;
            var h = new WindowInteropHelper(panel).EnsureHandle();
            warming = false;
            closing = false;
            panel.ShowActivated = true;
            // Opened hidden from view (cloaked) so the last picture of the panel never flashes up: it is laid
            // out, moved into place and drawn first, then uncloaked and faded in.
            panel.BeginAnimation(UIElement.OpacityProperty, null);
            panel.Opacity = Look.Motion ? 0 : 1;
            Cloak(h, true);
            panel.Show();
            panel.UpdateLayout();
            spanQuiet = true;
            Place();
            panel.UpdateLayout();
            Place();
            spanQuiet = false;
            panel.Activate();
            SetForegroundWindow(h);
            panel.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(delegate
            {
                if (!panel.IsVisible) return;
                Cloak(h, false);
                Animate();
            }));
            fast.Start();
        }

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        static void Cloak(IntPtr h, bool on)
        {
            int v = on ? 1 : 0;
            try { DwmSetWindowAttribute(h, 13, ref v, 4); } catch { } // DWMWA_CLOAK
        }

        void Animate()
        {
            var slide = panel.FindName("Slide") as TranslateTransform;
            if (!Look.Motion || slide == null) { panel.Opacity = 1; return; }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            bool top = taskbarEdge == "top";
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(top ? -14 : 14, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            panel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        }

        // Closes with a short fade and a slide toward the taskbar, the way Windows' own flyouts go.
        bool closing;
        public void Hide()
        {
            if (!panel.IsVisible || closing) return;
            hiddenAt = DateTime.UtcNow;
            fast.Stop();
            Vm.Mic.StopTest();
            var slide = panel.FindName("Slide") as TranslateTransform;
            if (!Look.Motion || slide == null || warming) { FinishHide(); return; }
            closing = true;
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var fade = new DoubleAnimation(panel.Opacity, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
            fade.Completed += delegate { if (closing) FinishHide(); };
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, taskbarEdge == "top" ? -12 : 12, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            panel.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        void FinishHide()
        {
            closing = false;
            panel.BeginAnimation(UIElement.OpacityProperty, null);
            panel.Opacity = 0;
            var slide = panel.FindName("Slide") as TranslateTransform;
            if (slide != null) { slide.BeginAnimation(TranslateTransform.YProperty, null); slide.Y = 0; }
            panel.Hide();
            NowPlaying.SetOpen(false);
            if (glow != null) glow.Reset();
            ReleaseHeld();
        }

        string taskbarEdge = "bottom";

        // Next to the tray: the corner of the screen the mouse is on, on the taskbar's side.
        void Place()
        {
            if (!panel.IsVisible) return;
            var src = PresentationSource.FromVisual(panel);
            if (src == null || src.CompositionTarget == null) return;
            var toDip = src.CompositionTarget.TransformFromDevice;
            var screen = WF.Screen.FromPoint(WF.Cursor.Position);
            var b = screen.Bounds;
            var wa = screen.WorkingArea;
            taskbarEdge = wa.Top > b.Top ? "top" : wa.Left > b.Left ? "left" : wa.Right < b.Right ? "right" : "bottom";
            Point tl = toDip.Transform(new Point(wa.Left, wa.Top));
            Point br = toDip.Transform(new Point(wa.Right, wa.Bottom));
            int real = ScreenScale.AtMouse();
            Fit(br.Y - tl.Y, real > 0 ? real / 96.0 : toDip.M22 > 0 ? 1 / toDip.M22 : 1);
            SpanHero();
            // The window takes the whole height next to the taskbar and the card sits at its taskbar end, so
            // opening a list grows the card inside it; the window itself never resizes or moves, which is
            // what made the card flash. The clear part of the window lets clicks through.
            double full = br.Y - tl.Y;
            panel.SizeToContent = SizeToContent.Manual;
            if (Math.Abs(panel.Height - full) > 0.5) panel.Height = full;
            var card = panel.Content as FrameworkElement;
            if (card != null)
            {
                card.VerticalAlignment = taskbarEdge == "top" ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                // The extra 40 px on the side away from the screen edge is room for the media card's glow.
                var room = taskbarEdge == "left" ? new Thickness(0, 0, 40, 0) : new Thickness(40, 0, 0, 0);
                if (card.Margin != room) card.Margin = room;
                // Scaled down (Fit), the panel keeps to the taskbar's corner.
                var side = taskbarEdge == "left" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                if (card.HorizontalAlignment != side) card.HorizontalAlignment = side;
                double cw = panel.Width - 40;
                if (cw > 0 && (double.IsNaN(card.Width) || Math.Abs(card.Width - cw) > 0.5)) card.Width = cw;
            }
            double w = panel.ActualWidth;
            panel.Left = taskbarEdge == "left" ? tl.X : br.X - w;
            panel.Top = tl.Y;
        }

        // Fits the panel into a screen this tall (in the window's units). On a scaled-up screen (Leanback's 175%,
        // say) the whole panel first shrinks, just enough for every app's slider to show without scrolling, but
        // never below 125% of normal size, so the words stay easy to read from the couch. On a screen at 100% or
        // 125% it keeps its size. What still doesn't fit is then handled as before: the apps list gets what is left
        // once everything else is laid out, measured rather than guessed (a short screen with the microphone's
        // history, its options or the output list open used to push the top of the panel off the screen), and when
        // even a short list doesn't fit, the media card folds away until there is room again.
        // dpi: the screen's scaling (1.75 at 175%). Returns how tall the panel will be.
        public double Fit(double full, double dpi = 1)
        {
            const double MinList = 120, Slack = 4;
            // Everything but the apps list and the media card. The panel's StackPanel measures its children with no
            // height limit, so these are their whole heights, margins included, even when the window is too short.
            // (The body sits in a scroll viewer, which measures it with no height limit as well.)
            double rest = 380, frame = 30, apps = 0;
            var border = panelBox as Border;
            if (border != null) frame = border.Margin.Top + border.Margin.Bottom + border.BorderThickness.Top + border.BorderThickness.Bottom;
            if (panelBody != null && appScroll != null && panelBody.DesiredSize.Height > 0)
                rest = panelBody.DesiredSize.Height - appScroll.DesiredSize.Height + frame;
            if (appList != null && appScroll != null && appList.DesiredSize.Height > 0)
                apps = appList.DesiredSize.Height + appScroll.Margin.Top + appScroll.Margin.Bottom;
            double media = MediaRoom();
            bool wants = Vm.Media.Wanted;

            // How small it may get: 125% of normal size at the least, and only on a screen scaled above that.
            double least = dpi > 1.3 ? Math.Max(0.6, 1.25 / dpi) : 1;
            // The media card is as tall as Windows' own on the desktop, a little shorter on a scaled-up screen. A change
            // resizes the card, and the panel's size change calls this again with the new height.
            Vm.Media.CardMin = dpi > 1.3 ? 150 : 178;
            double whole = rest + apps + (wants ? media : 0) + Slack;
            double scale = whole > full ? Math.Max(least, full / whole) : 1;
            scale = Math.Max(least, Math.Floor(scale * 50) / 50);   // in steps of 2%, so small changes don't jiggle it
            if (scale > 0.995) scale = 1;
            // A little give before it grows back, so it doesn't step back and forth at the edge.
            if (scale > Vm.PanelScale && scale < 1 && scale - Vm.PanelScale < 0.03) scale = Vm.PanelScale;
            if (Math.Abs(Vm.PanelScale - scale) > 0.001) Vm.PanelScale = scale;
            full /= scale;

            double room = full - rest - Slack;
            // A little give before it comes back, so it doesn't fold and unfold at the edge.
            bool squeeze = wants && room - media < (Vm.Media.Squeezed ? MinList + 30 : MinList);
            Vm.Media.Squeezed = squeeze;
            double list = Math.Max(60, room - (Vm.Media.Show ? media : 0));
            if (Math.Abs(Vm.ListMax - list) > 1) Vm.ListMax = list;
            // The last resort, on a screen too short even for that: the whole panel scrolls.
            double body = Math.Max(120, full - frame - (Vm.Media.Show ? media : 0));
            if (Math.Abs(Vm.PanelMax - body) > 1) Vm.PanelMax = body;
            return (Math.Min(rest + Vm.ListMax - 2, body + frame) + (Vm.Media.Show ? media : 0)) * scale;
        }

        // How tall every app's slider together is (the apps list with nothing scrolled away).
        public double AppsHeight { get { return appList == null || appScroll == null ? 0 : appList.DesiredSize.Height + appScroll.Margin.Top + appScroll.Margin.Bottom; } }

        // The media card's whole height with its margins, from the last time it showed fully open.
        double MediaRoom()
        {
            // The carousel's own height (the cards' glow layer only follows it after it has drawn).
            if (mediaWrap != null && mediaList != null && mediaWrap.Visibility == Visibility.Visible
                && double.IsPositiveInfinity(mediaWrap.MaxHeight) && mediaList.ActualHeight > 0)
                mediaFull = mediaList.ActualHeight + mediaWrap.Margin.Top + mediaWrap.Margin.Bottom;
            return mediaFull;
        }
        double mediaFull = 178;
        FrameworkElement appScroll, appList, panelBox, panelBody;

        // How much of the height the media card takes (kept for the glide; the panel's wash itself always starts
        // at the panel's top, see Look.HeroSpan).
        void SpanHero()
        {
            double share = -1;
            if (Vm.Media.Show && mediaCard != null && heroBox != null)
            {
                double card = mediaList != null && mediaList.ActualHeight > 0 ? mediaList.ActualHeight : 170;
                double head = heroBox.ActualHeight > 0 ? heroBox.ActualHeight : 64;
                share = (card + 14) / (card + 14 + head);
                share = Math.Round(share * 20) / 20; // small size changes don't restart the glide
            }
            if (Math.Abs(share - lastSpan) < 0.001) return;
            bool animate = lastSpan > -2 && panel.IsVisible && !warming && !spanQuiet;
            lastSpan = share;
            Look.HeroSpan(share, animate);
        }
        double lastSpan = -2;
        bool spanQuiet;
        FrameworkElement mediaCard, heroBox;

        // One list open at a time. keep is the app whose list is opening (null: the microphone's options).
        // One list open at a time: the outputs, the microphones or the microphone's options.
        public void CollapseOthers(AppVm keep, bool inputs = false)
        {
            foreach (var a in Vm.Apps) if (a != keep) a.Expanded = false;
            Vm.ShowDevices = false;
            if (keep != null || inputs) Vm.Mic.ShowOptions = false;
            if (!inputs) Vm.Mic.ShowInputs = false;
        }

        public void OpenToolkit()
        {
            Hide();
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OysterToolkit", "App", "OysterToolkit.exe");
            try
            {
                if (File.Exists(exe)) Process.Start(exe, "--settings --page sound");
                else Process.Start("notepad.exe", "\"" + Settings.PathOf + "\"");
            }
            catch (Exception ex) { Program.Log("Couldn't open settings: " + ex.Message); }
        }

        // ---- reading Windows

        // After the display scaling changes, the closed mixer starts itself again to be drawn for the new one (see
        // ScreenScale). It waits until the scaling has held for three looks, and never does it while the mixer is open,
        // while a web app is being set up, or on the lock screen (Leanback puts desktop scaling back there for a while).
        volatile bool locked, webWork;
        int newScale, newScaleLooks;
        bool Rescale()
        {
            int own = ScreenScale.Own(), now = ScreenScale.MainScreen();
            if (locked || webWork || warming || closing || panel.IsVisible || !ScreenScale.Stale(own, now, ScreenScale.StartedFor)) { newScaleLooks = 0; return false; }
            if (now != newScale) { newScale = now; newScaleLooks = 0; }
            if (++newScaleLooks < 3) return false;
            newScaleLooks = 0;
            try
            {
                using (var me = Process.GetCurrentProcess())
                    using (Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--rescaled " + me.Id + " " + now) { UseShellExecute = false })) { }
            }
            catch (Exception ex) { ScreenScale.StartedFor = now; Program.Log("Couldn't start again for the new display scaling: " + ex.Message); return false; }
            Program.Log("Display scaling went from " + ScreenScale.Percent(own) + " to " + ScreenScale.Percent(now) + ": starting again to match.");
            Quit();
            return true;
        }

        void SlowTick()
        {
            if (Rescale()) return;
            tickCount++;
            ReloadSettings(false);
            mic.Check();
            guard.Tick();
            bool open = panel.IsVisible;
            // A player that stopped answering only takes the media card away, never the mixer.
            bool alive = !NowPlaying.Stuck;
            if (Vm.Media.Alive != alive) { Vm.Media.Alive = alive; if (open) Place(); }
            // The panel refreshes every second; closed, it looks every two (for memory and pinned outputs).
            // Not while a slider is being dragged: re-reading every app and output takes a moment on this thread,
            // and the drag would stutter. The next tick catches up.
            if (open && panel.IsMouseCaptureWithin) { }
            else if (open || tickCount % 2 == 0) Refresh(open);
            else ReadMaster();
            if (tickCount % 2 == 0 && tray != null) tray.UpdateRect();
        }

        void ReadMaster()
        {
            string id = Audio.DefaultId(Audio.Render);
            if (id != masterId || master == null)
            {
                UnwatchMaster();
                Audio.Release(master);
                master = null;
                masterId = id;
                var d = id.Length == 0 ? null : Audio.Default(Audio.Render);
                if (d != null) { master = d.Endpoint; Audio.Release(d.Meter); names[d.Id] = Shown(d); WatchMaster(); }
            }
            float v = 0; bool m = false;
            if (master != null) { try { master.GetMasterVolumeLevelScalar(out v); master.GetMute(out m); } catch { } }
            if (Math.Abs(v - masterVol) > 0.001 || m != masterMuted)
            {
                masterVol = v; masterMuted = m;
                if (tray != null) tray.Redraw();
            }
        }

        // Windows tells us the moment the output is muted or its level changes (keyboard keys, Windows'
        // flyout, another app), so the tray icon's x comes and goes right away instead of on the next check.
        VolumeWatch masterWatch;
        IntPtr masterWatchPtr = IntPtr.Zero;
        volatile bool masterPending;

        void WatchMaster()
        {
            if (master == null) return;
            try
            {
                var ui = Dispatcher.CurrentDispatcher; // ReadMaster runs on the UI thread
                masterWatch = new VolumeWatch();
                masterWatch.Changed = delegate(Guid ctx, float v)
                {
                    // Many notes arrive while a slider moves: read Windows once for the lot.
                    if (masterPending) return;
                    masterPending = true;
                    ui.BeginInvoke(new Action(delegate { masterPending = false; ReadMaster(); ShowMasterNow(); }));
                };
                masterWatchPtr = Marshal.GetComInterfaceForObject(masterWatch, typeof(IAudioEndpointVolumeCallback));
                if (master.RegisterControlChangeNotify(masterWatchPtr) != 0) { Marshal.Release(masterWatchPtr); masterWatchPtr = IntPtr.Zero; }
            }
            catch (Exception ex) { Program.Log("Output volume: couldn't listen for changes (" + ex.Message + "); checking every two seconds instead."); masterWatchPtr = IntPtr.Zero; }
        }

        // A change from outside (a mouse wheel over the taskbar icon, volume keys, another app) shows on the open
        // panel's output slider straight away, notch by notch. Before, the slider only caught up at the panel's next
        // once-a-second refresh, so it trailed behind the wheel. A slider the user is moving here is left alone
        // (Load skips one touched in the last 0.7 s).
        void ShowMasterNow()
        {
            if (masterVol < 0 || !panel.IsVisible) return;
            foreach (var d in Vm.Devices)
                if (d.Id == masterId) d.Load(masterVol, masterMuted);
        }

        void UnwatchMaster()
        {
            if (master != null && masterWatchPtr != IntPtr.Zero) { try { master.UnregisterControlChangeNotify(masterWatchPtr); } catch { } }
            if (masterWatchPtr != IntPtr.Zero) { try { Marshal.Release(masterWatchPtr); } catch { } }
            masterWatchPtr = IntPtr.Zero;
            if (masterWatch != null) masterWatch.Changed = null;
            masterWatch = null;
        }

        public float MasterVolume { get { return masterVol < 0 ? 0 : masterVol; } }
        public bool MasterMuted { get { return masterMuted; } }
        public string MasterName { get { string n; return names.TryGetValue(masterId, out n) ? n : "No output"; } }

        public void Refresh(bool full)
        {
            if (demo) return;
            ReadMaster();
            var outputs = Audio.Devices(Audio.Render, full);
            foreach (var d in outputs) names[d.Id] = Shown(d);
            WatchOutputs(outputs);

            // Read while closed too: a new stream (an app's sound moving to another output) gets the app's level.
            var sessions = Audio.Sessions(outputs);
            memory.Apply(sessions, cfg.Remember, DeviceName);
            var defOut = outputs.FirstOrDefault(d => d.IsDefault);
            if (defOut != null && sessions.Any(x => x.Active && x.DeviceId == defOut.Id)) OutputWake.Heard();

            if (full)
            {
                ShowOutputs(outputs);
                ShowApps(sessions);
                ShowMic();
            }
            else
            {
                foreach (var s in sessions) Audio.Release(s.Simple);
                foreach (var d in outputs) { Audio.Release(d.Endpoint); Audio.Release(d.Meter); }
            }
            WriteStatus(outputs);
        }

        // Hidden outputs stay out of every list; Windows' default output always shows, so the header can name it.
        bool OutputHidden(DeviceInfo d) { return !d.IsDefault && cfg.HiddenOutputIds.Contains(d.Id); }

        void ShowOutputs(List<DeviceInfo> outputs)
        {
            foreach (var d in outputs.Where(OutputHidden)) { Audio.Release(d.Endpoint); Audio.Release(d.Meter); d.Endpoint = null; d.Meter = null; }
            outputs = outputs.Where(d => !OutputHidden(d)).ToList();
            var old = Vm.Devices.ToList();
            bool same = old.Count == outputs.Count;
            for (int i = 0; same && i < outputs.Count; i++) same = old[i].Id == outputs[i].Id;
            if (!same)
            {
                foreach (var d in old) d.Release();
                Vm.Devices.Clear();
                foreach (var info in outputs) { var vm = new DeviceVm(this); vm.Describe(info, CustomName(info.Id)); Vm.Devices.Add(vm); }
            }
            for (int i = 0; i < outputs.Count; i++)
            {
                var vm = Vm.Devices[i];
                var info = outputs[i];
                if (vm.Custom != CustomName(info.Id)) vm.Describe(info, CustomName(info.Id));
                vm.Release();
                vm.Endpoint = info.Endpoint; vm.Meter = info.Meter;
                vm.IsDefault = info.IsDefault;
                vm.LoadPreferred(cfg.Preferred.Contains(info.Id));
                vm.Load(info.Volume, info.Muted);
            }
            foreach (var vm in Vm.Devices)
                if (vm.Custom.Length > 0)
                {
                    string was = DeviceVm.OriginalLabel(vm, Vm.Devices);
                    if (vm.Detail != was) { vm.Detail = was; vm.RaiseDetail(); }
                }
            foreach (var vm in Vm.Devices) vm.SetLabel(DeviceVm.LabelFor(vm, Vm.Devices));
            var def = Vm.Devices.FirstOrDefault(d => d.IsDefault);
            if (def == null) def = new DeviceVm(null);
            if (Vm.Output != def) Vm.Output = def;
            Vm.AppsChanged();
            LabelOutputs();
        }

        void ShowApps(List<SessionInfo> sessions)
        {
            var groups = new Dictionary<string, List<SessionInfo>>();
            foreach (var s in sessions)
            {
                // Apps hidden from the list (right-click, Hide from mixer) keep playing and keep their volume.
                if (cfg.HiddenKeys.Contains(s.Key)) continue;
                List<SessionInfo> g;
                if (!groups.TryGetValue(s.Key, out g)) groups[s.Key] = g = new List<SessionInfo>();
                g.Add(s);
            }
            var oldHeld = held;
            held = sessions;

            // Gone apps leave; new ones join in name order, with System sounds last.
            for (int i = Vm.Apps.Count - 1; i >= 0; i--) if (!groups.ContainsKey(Vm.Apps[i].Key) && !Vm.Apps[i].Leaving) Vm.Apps.RemoveAt(i);
            bool route = Routing.Available && Vm.Devices.Count > 1;
            var devices = Vm.Devices.ToList();
            foreach (var kv in groups)
            {
                var first = kv.Value[0];
                var app = Vm.Apps.FirstOrDefault(a => a.Key == kv.Key && !a.Leaving);
                if (app == null)
                {
                    var packaged = first.Aumid.Length > 0 ? MediaApps.Get(first.Aumid) : null;
                    string name = first.System ? "System sounds" : first.Name.Length > 0 ? first.Name
                        : packaged != null && packaged.Name.Length > 0 ? Glyphs.CommonName(packaged.Name) : Glyphs.RowName(first.Sound, first.Path);
                    app = new AppVm(this, kv.Key, first.Path, name);
                    if (packaged != null && packaged.Icon != null) app.Icon = packaged.Icon;
                    if (first.Web != null) { var ic = WebApps.IconOf(first.Web); if (ic != null) app.Icon = ic; }
                    int at = 0;
                    while (at < Vm.Apps.Count && Order(Vm.Apps[at]).CompareTo(Order(app)) <= 0) at++;
                    Vm.Apps.Insert(at, app);
                }
                app.Sessions = kv.Value;
                app.Playing = kv.Value.Any(s => s.Active);
                // The slider shows the sound that is playing; a stream just sitting on another output may hold an old level.
                var heard = kv.Value.Where(s => s.Active).ToList();
                if (heard.Count == 0) heard = kv.Value;
                if (!SessionWriter.Busy(app.Key)) app.Load(heard.Max(s => s.Volume), heard.All(s => s.Muted));
                app.CanRoute = route && !first.System;
                if (app.CanRoute)
                {
                    app.RouteId = Routing.Get(first.Pid);
                    app.BuildRoutes(devices);
                }
            }
            foreach (var s in oldHeld) Audio.Release(s.Simple);
            LabelBrowsers();
            Vm.AppsChanged();
        }

        // What the media card last saw, for the browsers' rows.
        List<MediaItem> media = new List<MediaItem>();

        // A browser's row goes by the web app it's playing (YouTube Music, say) while that's the only thing
        // the browser has in the media card; otherwise by the browser's own name.
        void LabelBrowsers()
        {
            foreach (var a in Vm.Apps)
            {
                if (!WebApps.IsBrowser(a.Key)) continue;
                var only = cfg.MediaCard ? WebApps.OnlyWebApp(a.Key, media) : null;
                if (only != null && only.AppName.Length > 0) a.ShowAs(only.AppName, only.Icon);
                else a.ShowAs(null, null);
                // While a web app plays through the browser's stream, a small "i" says it can have a slider of its own.
                var web = a.Playing ? WebApps.SharedWebApp(a.Key, media) : null;
                a.SplitHint = web == null ? "" : "To set " + web.AppName + "'s volume apart from your other tabs, right-click here and choose \"Give " +
                    web.AppName + " its own slider\". It then opens in its own window, where you sign in once." +
                    " To split every web app at once, see Advanced on Sound Mixer's settings page.";
            }
        }

        static string Order(AppVm a) { return (a.Key == "#system" ? "1" : "0") + a.Name.ToLowerInvariant(); }

        void ReleaseHeld()
        {
            foreach (var a in Vm.Apps) a.Sessions = new List<SessionInfo>();
            foreach (var s in held) Audio.Release(s.Simple);
            held = new List<SessionInfo>();
        }

        void ShowMic()
        {
            Vm.Mic.Release();
            DeviceInfo mic = null;
            if (cfg.ShowMic)
            {
                var mics = Audio.Devices(Audio.Capture, true);
                foreach (var d in mics) { if (d.IsDefault && mic == null) mic = d; else { Audio.Release(d.Endpoint); Audio.Release(d.Meter); d.Endpoint = null; d.Meter = null; } }
                // Hidden microphones stay out of the list; Windows' default one always shows, since it's the one in use.
                Vm.Mic.ShowInputList(VisibleInputs(mics, cfg.HiddenInputIds), UseInput);
            }
            if (mic != null)
            {
                Vm.Mic.Endpoint = mic.Endpoint; Vm.Mic.Meter = mic.Meter; Vm.Mic.Id = mic.Id;
                string n = mic.Name;
                int open = n.IndexOf(" (", StringComparison.Ordinal);
                if (open > 0 && n.EndsWith(")")) n = n.Substring(0, open) + " \u00B7 " + n.Substring(open + 2, n.Length - open - 3);
                if (Vm.Mic.Name != n) { Vm.Mic.Name = n; }
                Vm.Mic.Load(mic.Volume, mic.Muted);
            }
            Vm.SetMic(cfg.ShowMic, mic != null);
        }

        void Meters()
        {
            if (!panel.IsVisible) { fast.Stop(); return; }
            foreach (var a in Vm.Apps)
            {
                a.SetPeakFromSessions();
                if (a.Peak > 0.0005 && a.Path.Length > 0) NowPlaying.Heard(a.Path);
            }
            Vm.Output.Peak = Audio.Peak(Vm.Output.Meter);
            Vm.Mic.Peak = Audio.Peak(Vm.Mic.Meter);
        }

        public string DeviceName(string id)
        {
            var d = Vm.Devices.FirstOrDefault(x => x.Id == id);
            if (d != null) return d.Name;
            string n;
            return names.TryGetValue(id, out n) ? n : "";
        }

        // ---- changing things

        public void OutputChanged() { ReadMaster(); }

        // The mixer's own slider moved the default output. The level is written on a thread of its own, so the
        // tray icon takes the new level from the slider rather than reading Windows before it has it.
        public void MasterMoved(float v)
        {
            if (Math.Abs(v - masterVol) <= 0.001) return;
            masterVol = v;
            if (tray != null) tray.Redraw();
        }

        // Windows' own volume sound, played once you let go of the slider (or stop scrolling), like Windows does.
        public void VolumeFeedback() { if (cfg.VolumeSound) VolumeTone.Request(); }

        // Reset, at the bottom right, like Windows' own volume mixer's "Reset sound devices and volumes for all apps to
        // the recommended defaults": every app plays on the default output again, at full volume and not muted, and
        // Sound Mixer forgets the levels it remembered. The outputs' own volumes and the default output stay as they are.
        public void ResetApps()
        {
            if (demo) return;
            bool routes = Routing.ClearAll();
            int n = 0;
            var outputs = Audio.Devices(Audio.Render, false);
            var sessions = Audio.Sessions(outputs);
            foreach (var pid in sessions.Select(x => x.Pid).Distinct()) Routing.Set(pid, "");
            foreach (var x in sessions)
            {
                try
                {
                    Guid g = Audio.Context;
                    if (x.Volume < 0.999f) x.Simple.SetMasterVolume(1f, ref g);
                    if (x.Muted) x.Simple.SetMute(false, ref g);
                    n++;
                }
                catch { }
                finally { Audio.Release(x.Simple); }
            }
            memory.ForgetAll();
            Program.Log("Reset: " + n + " app sounds back to 100% on the default output" + (routes ? "" : " (Windows' list of app outputs couldn't be cleared)") + "; remembered levels forgotten.");
            Refresh(panel.IsVisible);
        }

        // A microphone picked under the microphone's name: Windows' default input for every app.
        public void UseInput(string id)
        {
            if (demo) return;
            if (string.IsNullOrEmpty(id)) return;
            Audio.SetDefault(id);
            Program.Log("Input: " + id);
            Refresh(panel.IsVisible);
            if (mic != null) mic.Check();
        }

        public void UseOutput(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            Audio.SetDefault(id);
            Program.Log("Output: " + DeviceName(id));
            lastDefault = id;
            Refresh(panel.IsVisible);
        }

        public void Route(AppVm app, string id)
        {
            var pids = app.Sessions.Select(s => s.Pid).Distinct().ToList();
            bool ok = pids.Count > 0;
            foreach (var pid in pids) ok &= Routing.Set(pid, id);
            Program.Log(app.Name + (ok ? " now plays on " : " couldn't be moved to ") + (id.Length == 0 ? "the default output" : DeviceName(id)));
            app.RouteId = id;
            app.BuildRoutes(Vm.Devices.ToList());
        }

        public void SetPreferred(string id, bool on)
        {
            var list = new List<string>(cfg.Preferred);
            list.Remove(id);
            if (on) list.Add(id);
            cfg.Preferred = list;
            Settings.SavePreferred(list);
            try { cfgStamp = File.GetLastWriteTimeUtc(Settings.PathOf); } catch { }
            Program.Log((on ? "Pinned " : "Unpinned ") + DeviceName(id));
        }

        // Pinned outputs: when one connects and ranks above the output in use, switch to it. When the
        // output in use goes away, switch to the best pinned one that is still there.
        void WatchOutputs(List<DeviceInfo> outputs)
        {
            var now = new HashSet<string>(outputs.Select(d => d.Id));
            string def = outputs.Where(d => d.IsDefault).Select(d => d.Id).FirstOrDefault() ?? "";
            if (knownOutputs == null) { knownOutputs = now; lastDefault = def; return; }
            var added = now.Where(id => !knownOutputs.Contains(id)).ToList();
            bool lostDefault = lastDefault.Length > 0 && !now.Contains(lastDefault);
            knownOutputs = now;
            if ((added.Count > 0 || lostDefault) && cfg.Preferred.Count > 0)
            {
                string best = cfg.Preferred.FirstOrDefault(id => now.Contains(id));
                if (best != null && best != def)
                {
                    int rankBest = cfg.Preferred.IndexOf(best), rankDef = cfg.Preferred.IndexOf(def);
                    if (lostDefault || rankDef < 0 || rankBest < rankDef)
                    {
                        if (added.Contains(best) || lostDefault)
                        {
                            Audio.SetDefault(best);
                            def = best;
                            string n = DeviceName(best);
                            Program.Log("Switched to " + n + (lostDefault ? " (the output in use went away)." : " (it connected and it's pinned)."));
                            if (cfg.Osd) osd.Show(null, Glyphs.Kind(outputs.First(d => d.Id == best).Kind), "Playing on " + n, -1);
                        }
                    }
                }
            }
            lastDefault = def;
        }

        // ---- shortcuts

        public void Hotkey(string what)
        {
            switch (what)
            {
                case "open": TogglePanel(); return;
                case "next": NextOutput(); return;
                case "up": AppVolume(+1); return;
                case "down": AppVolume(-1); return;
                case "mute": AppVolume(0); return;
                case "mic": mic.Set(!mic.Muted, true); return;
            }
        }

        void NextOutput()
        {
            var outs = Audio.Devices(Audio.Render, false);
            if (outs.Count == 0) return;
            int at = outs.FindIndex(d => d.IsDefault);
            var next = outs[(at + 1) % outs.Count];
            UseOutput(next.Id);
            if (cfg.Osd) osd.Show(null, Glyphs.Kind(next.Kind), "Playing on " + next.Name, -1);
        }

        // The app in front, louder (+1), quieter (-1) or muted/unmuted (0).
        void AppVolume(int dir)
        {
            string path = Helpers.Owner(Procs.ForegroundPath());
            string key = Path.GetFileName(path).ToLowerInvariant();
            string name = path.Length > 0 ? Glyphs.AppName(path) : "This app";
            ImageSource icon = Glyphs.AppIcon(path);
            // A web app with its own slider is in front: its sound, not the browser's.
            var web = WebApps.ForProcess(Procs.ForegroundPid(), path);
            if (web != null) { key = web.Key; name = web.Name; icon = WebApps.IconOf(web) ?? icon; }
            var outs = Audio.Devices(Audio.Render, false);
            var all = Audio.Sessions(outs);
            var mine = all.Where(s => key.Length > 0 && (s.Key == key || (web == null && s.Web == null && !s.System && Path.GetFileName(s.Path).ToLowerInvariant() == key))).ToList();
            try
            {
                if (mine.Count == 0)
                {
                    if (cfg.Osd) osd.Show(icon, null, name + " isn't making sound", -1);
                    return;
                }
                float vol = mine.Max(s => s.Volume);
                bool muted = mine.All(s => s.Muted);
                Guid g = Audio.Context;
                if (dir == 0)
                {
                    muted = !muted;
                    foreach (var s in mine) { try { s.Simple.SetMute(muted, ref g); } catch { } }
                }
                else
                {
                    vol = (float)Math.Max(0, Math.Min(1, Math.Round(vol * 100 + dir * cfg.HotkeyStep) / 100.0));
                    foreach (var s in mine) { try { s.Simple.SetMasterVolume(vol, ref g); if (muted && dir > 0) s.Simple.SetMute(false, ref g); } catch { } }
                    if (dir > 0) muted = false;
                }
                if (cfg.Osd) osd.Show(icon, null, name, muted ? 0 : vol * 100, muted);
            }
            finally { foreach (var s in all) Audio.Release(s.Simple); }
            if (panel.IsVisible) Refresh(true);
        }

        // Scroll on the tray icon.
        public void Nudge(int notches)
        {
            if (master == null) ReadMaster();
            if (master == null) return;
            try
            {
                float v;
                master.GetMasterVolumeLevelScalar(out v);
                v = (float)Math.Max(0, Math.Min(1, Math.Round(v * 100 + notches * cfg.ScrollStep) / 100.0));
                Guid g = Audio.Context;
                master.SetMasterVolumeLevelScalar(v, ref g);
                if (notches > 0 && masterMuted) master.SetMute(false, ref g);
            }
            catch { }
            ReadMaster();
            if (!masterMuted) VolumeFeedback();
            if (panel.IsVisible) Vm.Output.Load(masterVol, masterMuted);
        }

        public void ToggleMasterMute()
        {
            if (master == null) ReadMaster();
            if (master == null) return;
            try { Guid g = Audio.Context; master.SetMute(!masterMuted, ref g); } catch { }
            ReadMaster();
            if (panel.IsVisible) Vm.Output.Load(masterVol, masterMuted);
        }

        // ---- for the toolkit tray app

        List<DeviceInfo> statusOutputs = new List<DeviceInfo>();

        // The microphone switch changed (a shortcut, the tray, Windows): show it in the mixer and tell the tray app.
        public void MicChanged()
        {
            Vm.Mic.ShowMuted(mic.Muted);
            if (!demo) WriteStatus(statusOutputs);
        }

        void WriteStatus(List<DeviceInfo> outputs)
        {
            statusOutputs = outputs;
            var sb = new StringBuilder();
            sb.AppendLine("Output=" + MasterName);
            sb.AppendLine("OutputId=" + masterId);
            sb.AppendLine("Volume=" + Math.Round(MasterVolume * 100).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Muted=" + (masterMuted ? "true" : "false"));
            sb.AppendLine("PerAppOutput=" + (Routing.Available ? "true" : "false"));
            var listed = outputs.Where(d => !OutputHidden(d)).ToList();
            sb.AppendLine("Outputs=" + listed.Count);
            for (int i = 0; i < listed.Count; i++)
                sb.AppendLine("Output" + (i + 1) + "=" + listed[i].Id + "|" + Shown(listed[i]).Replace("|", "/") + "|" + listed[i].Kind + (listed[i].IsDefault ? "|default" : ""));
            sb.AppendLine("IconProblem=" + SystemIcon.Problem);
            sb.AppendLine("CanReplaceIcon=" + (SystemIcon.Supported ? "true" : "false"));
            sb.AppendLine("TakenHotkeys=" + (keys == null ? "" : string.Join(",", keys.Taken.ToArray())));
            sb.AppendLine("MicMuted=" + (mic.Muted ? "true" : "false"));
            sb.AppendLine("MicCount=" + mic.Count.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("MicHotkey=" + cfg.MicHotkey);
            sb.AppendLine("MicMode=" + (cfg.MicHold ? "HoldToTalk" : "Toggle"));
            if (guard != null)
            {
                sb.AppendLine("MicLevel=" + guard.Level.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("MicId=" + guard.Id);
                sb.AppendLine("MicName=" + guard.LockName);
                sb.AppendLine("MicLocked=" + (guard.LockedHere ? "true" : "false"));
                var recent = guard.Entries.AsEnumerable().Reverse().Take(5).ToList();
                for (int i = 0; i < recent.Count; i++) sb.AppendLine("MicChange" + (i + 1) + "=" + recent[i].Line());
            }
            var webs = WebApps.All();
            sb.AppendLine("WebApps=" + webs.Count.ToString(CultureInfo.InvariantCulture) + "|" + webs.Count(w => w.Auto).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("MicHotkeyOk=" + (cfg.MicHold || keys == null || !keys.Taken.Contains(cfg.MicHotkey) ? "true" : "false"));
            string text = sb.ToString();
            if (text == lastStatus) return;
            lastStatus = text;
            try { File.WriteAllText(Path.Combine(Program.Dir, "status.ini"), text); } catch { }
        }

        public void Quit()
        {
            slow.Stop(); fast.Stop();
            memory.Save();
            if (keys != null) keys.Dispose();
            if (tray != null) tray.Dispose();
            if (mic != null) mic.Dispose();
            if (guard != null) guard.Dispose();
            UnwatchMaster();
            try { File.Delete(Path.Combine(Program.Dir, "status.ini")); } catch { }
            Program.Log("Stopped.");
            Application.Current.Shutdown();
        }
    }

    // ======================================================================
    // The microphone switch: one shortcut mutes every microphone in every app (this used to be Mic Mute)
    // ======================================================================

    // It uses the switch Windows itself has for each microphone (Settings > System > Sound > Input), so apps
    // hear nothing even if their own mute button still shows on. A microphone plugged in while muted is
    // muted too. If something else turns a microphone back on, it follows that instead of fighting it.
    class MicSwitch : IDisposable
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        static Guid context = new Guid("6D3F0A8E-6E7B-4C1B-9B2A-4D1C2B8E5A11"); // the same mark Mic Mute used

        readonly Mixer owner;
        readonly MicPill pill = new MicPill();
        readonly DispatcherTimer hold = new DispatcherTimer();
        readonly HashSet<string> ours = new HashSet<string>(); // microphones it muted
        WF.NotifyIcon icon;
        SD.Icon iconImage;
        int iconState = -1;
        Settings cfg = new Settings();
        bool muted, holding, started;
        int count;

        public MicSwitch(Mixer owner)
        {
            this.owner = owner;
            hold.Interval = TimeSpan.FromMilliseconds(40);
            hold.Tick += delegate { PollHold(); };
        }

        public bool Muted { get { return muted; } }
        public int Count { get { return count; } }

        public void Start(Settings s)
        {
            started = true;
            Configure(s);
            var state = Read();
            count = state.Count;
            muted = count > 0 && state.Values.All(m => m);
            if (muted) foreach (var id in state.Keys) ours.Add(id);
            if (s.MicStartMuted || s.MicHold) Set(true, false);
            else { UpdateLook(false); owner.MicChanged(); }
        }

        public void Configure(Settings s)
        {
            bool wasHold = cfg.MicHold;
            cfg = s;
            if (!started) return;
            uint mods, vk;
            hold.IsEnabled = s.MicHold && Hotkeys.Parse(s.MicHotkey, out mods, out vk);
            if (s.MicHold && !wasHold) { holding = false; Set(true, false); return; }
            UpdateLook(false);
        }

        static Dictionary<string, bool> Read()
        {
            var state = new Dictionary<string, bool>();
            Audio.ForEachCapture(delegate(string id, IAudioEndpointVolume v)
            {
                bool m;
                state[id] = v.GetMute(out m) == 0 && m;
            });
            return state;
        }

        // Mutes or unmutes every microphone.
        public void Set(bool on, bool announce)
        {
            if (!started) return;
            int n = 0;
            if (!on) ours.Clear();
            Audio.ForEachCapture(delegate(string id, IAudioEndpointVolume v)
            {
                n++;
                bool cur;
                Guid g = context;
                if (v.GetMute(out cur) != 0 || cur != on) v.SetMute(on, ref g);
                if (on) ours.Add(id);
            });
            count = n;
            bool changed = on != muted;
            muted = on;
            if (changed) Program.Log((on ? "Microphone muted" : "Microphone on") + " (" + n + (n == 1 ? " microphone)." : " microphones)."));
            UpdateLook(announce && changed);
            owner.MicChanged();
        }

        // Every second: keep it true.
        public void Check()
        {
            if (!started) return;
            var state = Read();
            count = state.Count;
            if (muted)
            {
                var add = new List<string>();
                foreach (var kv in state)
                {
                    if (kv.Value) continue;
                    if (ours.Contains(kv.Key) && !cfg.MicHold)
                    {
                        // Turned back on in Windows or another app: follow it.
                        muted = false;
                        ours.Clear();
                        Program.Log("A microphone was turned on outside Sound Mixer; the microphone switch follows it.");
                        UpdateLook(false);
                        owner.MicChanged();
                        return;
                    }
                    add.Add(kv.Key);
                }
                if (add.Count == 0) return;
                Audio.ForEachCapture(delegate(string id, IAudioEndpointVolume v)
                {
                    if (!add.Contains(id)) return;
                    Guid g = context;
                    v.SetMute(true, ref g);
                    ours.Add(id);
                });
                Program.Log("A microphone was plugged in while muted; muted it too.");
            }
            else if (!cfg.MicHold && count > 0 && state.Values.All(m => m))
            {
                // Muted in Windows or another app: show it.
                muted = true;
                foreach (var id in state.Keys) ours.Add(id);
                UpdateLook(false);
                owner.MicChanged();
            }
        }

        // Hold to talk: muted except while every key of the shortcut is held down.
        void PollHold()
        {
            uint mods, vk;
            if (!Hotkeys.Parse(cfg.MicHotkey, out mods, out vk)) return;
            bool down = Down((int)vk)
                && ((mods & 2) == 0 || Down(0x11))
                && ((mods & 1) == 0 || Down(0x12))
                && ((mods & 4) == 0 || Down(0x10))
                && ((mods & 8) == 0 || Down(0x5B) || Down(0x5C));
            if (down == holding) return;
            holding = down;
            Set(!down, true);
        }

        static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

        string KeyText { get { return (cfg.MicHotkey ?? "").Trim(); } }

        void UpdateLook(bool announce)
        {
            if (announce && cfg.MicSound && !cfg.MicHold) MicTone.Play(muted);
            bool bottom = cfg.MicPillBottom;
            if (!cfg.MicPill) pill.Hide();
            else if (cfg.MicHold && holding) pill.Show(false, "Talking", bottom, 0);
            else if (muted) pill.Show(true, cfg.MicHold && KeyText.Length > 0 ? "Hold " + KeyText + " to talk" : "Microphone off", bottom, 0);
            else if (announce && !cfg.MicHold) pill.Show(false, "Microphone on", bottom, 1.2);
            else pill.Hide();
            UpdateIcon();
        }

        // A microphone icon of its own in the tray (optional): green when on, red when off. Click to switch.
        void UpdateIcon()
        {
            if (!cfg.MicTray)
            {
                if (icon != null) icon.Visible = false;
                return;
            }
            if (icon == null)
            {
                icon = new WF.NotifyIcon();
                var menu = new WF.ContextMenuStrip();
                menu.Items.Add(new WF.ToolStripMenuItem("Mute or unmute", null, delegate { Set(!muted, true); }) { Tag = "\uE720" });
                menu.Items.Add(new WF.ToolStripMenuItem("Open Sound Mixer", null, delegate { owner.Show(); }) { Tag = "\uE767" });
                ModernMenuRenderer.Style(menu, true);
                icon.MouseUp += delegate(object s, WF.MouseEventArgs e)
                {
                    if (e.Button == WF.MouseButtons.Left) Set(!muted, true);
                    else if (e.Button == WF.MouseButtons.Right) ModernMenuRenderer.ShowAtCursor(menu);
                };
            }
            int want = muted ? 1 : 0;
            if (want != iconState)
            {
                iconState = want;
                var old = iconImage;
                using (var bmp = PaintIcon(WF.SystemInformation.SmallIconSize.Width, muted)) iconImage = SD.Icon.FromHandle(bmp.GetHicon());
                icon.Icon = iconImage;
                icon.Text = muted ? "Microphone off" : "Microphone on";
                if (old != null) { DestroyIcon(old.Handle); old.Dispose(); }
            }
            icon.Visible = true;
        }

        public static SD.Bitmap PaintIcon(int size, bool isMuted)
        {
            var bmp = new SD.Bitmap(size, size);
            using (var g = SD.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SD2.SmoothingMode.AntiAlias;
                g.Clear(SD.Color.Transparent);
                float s = size / 16f;
                var tile = isMuted ? SD.Color.FromArgb(0xE5, 0x3E, 0x52) : SD.Color.FromArgb(0x16, 0xA3, 0x7B);
                using (var b = new SD.SolidBrush(tile))
                using (var p = new SD2.GraphicsPath())
                {
                    float r = 3.6f * s, d = r * 2;
                    p.AddArc(0.5f * s, 0.5f * s, d, d, 180, 90);
                    p.AddArc(15.5f * s - d, 0.5f * s, d, d, 270, 90);
                    p.AddArc(15.5f * s - d, 15.5f * s - d, d, d, 0, 90);
                    p.AddArc(0.5f * s, 15.5f * s - d, d, d, 90, 90);
                    p.CloseFigure();
                    g.FillPath(b, p);
                }
                using (var pen = new SD.Pen(SD.Color.White, 1.4f * s))
                using (var white = new SD.SolidBrush(SD.Color.White))
                using (var cap = new SD2.GraphicsPath())
                {
                    pen.StartCap = pen.EndCap = SD2.LineCap.Round;
                    cap.AddArc(6 * s, 3 * s, 4 * s, 4 * s, 180, 180);
                    cap.AddArc(6 * s, 6 * s, 4 * s, 4 * s, 0, 180);
                    cap.CloseFigure();
                    g.FillPath(white, cap);
                    g.DrawArc(pen, 4.3f * s, 4.5f * s, 7.4f * s, 6.6f * s, 0, 180);
                    g.DrawLine(pen, 8 * s, 11.2f * s, 8 * s, 13 * s);
                    if (isMuted) g.DrawLine(pen, 3.6f * s, 3.4f * s, 12.4f * s, 12.6f * s);
                }
            }
            return bmp;
        }

        public void Dispose()
        {
            hold.Stop();
            pill.Close();
            if (icon != null) { icon.Visible = false; icon.Dispose(); icon = null; }
            Program.Log("The microphone stays " + (muted ? "muted." : "on."));
        }
    }

    // ======================================================================
    // Keeping the microphone level: the lock, and the history of who changed it
    // ======================================================================

    // One change of the microphone level made outside Sound Mixer.
    class MicChange
    {
        public DateTime At;
        public int From, To, Count = 1;
        public string Who = "";   // the apps that had the microphone open at that moment, joined with ";"
        public bool Blocked;      // the lock put it back

        public string Line()
        {
            return At.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "|" + From + "|" + To + "|" + Who.Replace("\n", " ") + "|" + (Blocked ? "1" : "0") + "|" + Count;
        }

        public static MicChange Parse(string line)
        {
            var f = (line ?? "").Split('|');
            if (f.Length < 6) return null;
            var c = new MicChange();
            if (!DateTime.TryParseExact(f[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out c.At)) return null;
            int.TryParse(f[1], out c.From); int.TryParse(f[2], out c.To); int.TryParse(f[5], out c.Count);
            c.Who = f[3]; c.Blocked = f[4] == "1";
            if (c.Count < 1) c.Count = 1;
            return c;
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

        public string Levels { get { return From + "% → " + To + "%"; } }

        // "likely Zoom", "likely Zoom or Chrome", "app unknown"
        public string Likely
        {
            get
            {
                var names = Who.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                if (names.Length == 0) return "app unknown";
                if (names.Length == 1) return "likely " + names[0];
                if (names.Length == 2) return "likely " + names[0] + " or " + names[1];
                return "likely " + names[0] + ", " + names[1] + " or " + (names.Length - 2) + " more";
            }
        }

        public string Outcome { get { return (Blocked ? "Put back" : "") + (Count > 1 ? (Blocked ? ", " : "") + Count + " times" : ""); } }
    }

    // While the lock is on, a change to the microphone level from anything but Sound Mixer is put back,
    // gently: it waits until the change has settled, glides back over a quarter of a second, and an app
    // that keeps changing it is answered less and less often (up to every 15 seconds), so the two never
    // fight. Every change from outside goes in the history, lock or not. Windows doesn't say which app
    // made a change, so the history names the apps that had the microphone open at that moment.
    class MicGuard : IDisposable
    {
        const int KeepEntries = 60;
        readonly Mixer owner;
        readonly Dispatcher ui;
        readonly string file;
        Settings cfg = new Settings();
        string id = "", name = "";
        IAudioEndpointVolume ep;
        VolumeWatch watch;
        IntPtr watchPtr = IntPtr.Zero;
        int known = -1;                 // the level as Sound Mixer last saw it
        bool outside;                   // a change from outside is going on
        int from, to;
        DateTime firstAt;
        readonly List<string> who = new List<string>();
        readonly DispatcherTimer settle = new DispatcherTimer(), putBack = new DispatcherTimer(), ramp = new DispatcherTimer(), saveLevel = new DispatcherTimer();
        int rampFrom, rampTo, rampStep;
        readonly List<DateTime> putBacks = new List<DateTime>();
        public readonly List<MicChange> Entries = new List<MicChange>();

        public MicGuard(Mixer owner) : this(owner, Path.Combine(Program.Dir, "mic-changes.txt")) { }

        public MicGuard(Mixer owner, string historyFile)
        {
            this.owner = owner;
            file = historyFile;
            ui = Dispatcher.CurrentDispatcher;
            settle.Interval = TimeSpan.FromMilliseconds(500);
            settle.Tick += delegate { settle.Stop(); Settled(); };
            putBack.Tick += delegate { putBack.Stop(); PutBack(); };
            ramp.Interval = TimeSpan.FromMilliseconds(30);
            ramp.Tick += delegate { RampTick(); };
            saveLevel.Interval = TimeSpan.FromMilliseconds(700);
            saveLevel.Tick += delegate
            {
                saveLevel.Stop();
                if (LockedHere && known >= 0 && known != cfg.MicLockLevel) owner.SaveSettings(Pairs("MicLockLevel", known.ToString(CultureInfo.InvariantCulture)));
            };
            LoadEntries();
        }

        static Dictionary<string, string> Pairs(params string[] kv)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
            return d;
        }

        public string Id { get { return id; } }
        public int Level { get { return known; } }
        public bool LockedHere { get { return cfg.MicLock && id.Length > 0 && (cfg.MicLockDevice.Length == 0 || cfg.MicLockDevice == id) && cfg.MicLockLevel >= 0; } }
        public int LockLevel { get { return cfg.MicLockLevel; } }
        public string LockName { get { return name; } }
        bool Ramping { get { return ramp.IsEnabled; } }

        public void Configure(Settings s)
        {
            string cleared = cfg.MicLogClearedAt;
            cfg = s;
            if (s.MicLogClearedAt != cleared && s.MicLogClearedAt.Length > 0) Clear(s.MicLogClearedAt);
            // Locked, or a new level chosen in the toolkit: go there now. That's the user's choice, so not in the history.
            if (LockedHere && known >= 0 && known != cfg.MicLockLevel && !outside && !Ramping && !putBack.IsEnabled && !saveLevel.IsEnabled) Ramp(known, cfg.MicLockLevel);
            Show();
        }

        // Every second: follow the default microphone, and look at its level in case a notice was missed.
        public void Tick()
        {
            string now = Audio.DefaultId(Audio.Capture);
            if (now != id) Bind(now);
            if (ep == null || outside || Ramping || LevelWriter.Busy(id)) return;
            int lv = Read();
            if (lv >= 0 && lv != known) Seen(Guid.Empty, lv);
        }

        int Read()
        {
            if (ep == null) return -1;
            try { float v; return ep.GetMasterVolumeLevelScalar(out v) == 0 ? (int)Math.Round(v * 100) : -1; } catch { return -1; }
        }

        void Bind(string newId)
        {
            Unbind();
            id = newId ?? "";
            name = "";
            known = -1;
            if (id.Length == 0) { Show(); return; }
            var d = Audio.Default(Audio.Capture);
            if (d == null || d.Endpoint == null) { id = ""; Show(); return; }
            Audio.Release(d.Meter);
            Attach(d.Endpoint, d.Name, d.Volume);
        }

        // Listens to this microphone's level (the self-test hands it a stand-in for a real one).
        public bool Listening { get { return watchPtr != IntPtr.Zero; } }

        public void Attach(string newId, IAudioEndpointVolume endpoint, string deviceName, float volume)
        {
            Unbind();
            id = newId ?? "";
            Attach(endpoint, deviceName, volume);
        }

        void Attach(IAudioEndpointVolume endpoint, string deviceName, float volume)
        {
            ep = endpoint;
            name = deviceName ?? "";
            int open = name.IndexOf(" (", StringComparison.Ordinal);
            if (open > 0) name = name.Substring(0, open);
            known = (int)Math.Round(volume * 100);
            try
            {
                watch = new VolumeWatch();
                watch.Changed = delegate(Guid ctx, float v) { ui.BeginInvoke(new Action(delegate { Seen(ctx, (int)Math.Round(v * 100)); })); };
                watchPtr = Marshal.GetComInterfaceForObject(watch, typeof(IAudioEndpointVolumeCallback));
                if (ep.RegisterControlChangeNotify(watchPtr) != 0) { Marshal.Release(watchPtr); watchPtr = IntPtr.Zero; }
            }
            catch (Exception ex) { Program.Log("Microphone level: couldn't listen for changes (" + ex.Message + "); checking every second instead."); watchPtr = IntPtr.Zero; }
            // Changed while Sound Mixer wasn't running or the microphone was unplugged: put it back.
            if (LockedHere && known != cfg.MicLockLevel)
            {
                Add(new MicChange { At = DateTime.Now, From = cfg.MicLockLevel, To = known, Blocked = true });
                Ramp(known, cfg.MicLockLevel);
            }
            Show();
        }

        void Unbind()
        {
            settle.Stop(); putBack.Stop(); ramp.Stop();
            outside = false;
            if (ep != null && watchPtr != IntPtr.Zero) { try { ep.UnregisterControlChangeNotify(watchPtr); } catch { } }
            if (watchPtr != IntPtr.Zero) { try { Marshal.Release(watchPtr); } catch { } }
            watchPtr = IntPtr.Zero;
            if (watch != null) watch.Changed = null;
            watch = null;
            Audio.Release(ep);
            ep = null;
        }

        // The mixer's own slider moved it: that's the user, so while locked it becomes the level to keep.
        public void Own(double v01)
        {
            if (ep == null) return;
            known = (int)Math.Round(v01 * 100);
            if (LockedHere) { saveLevel.Stop(); saveLevel.Start(); }
        }

        // A change Windows told us about (or the once-a-second look found).
        void Seen(Guid ctx, int lv)
        {
            if (ep == null) return;
            if (ctx == Audio.Context) return;                           // Sound Mixer's own change (Own and the glide keep track)
            if (lv == known && !outside) return;                        // only the mute switch changed
            if (Ramping) ramp.Stop();
            if (!outside)
            {
                outside = true;
                from = known;
                firstAt = DateTime.Now;
                who.Clear();
                Suspects();
            }
            to = lv;
            known = lv;
            settle.Stop();
            settle.Start();
        }

        // The change has stopped moving: write it down, and put it back if it's locked.
        void Settled()
        {
            outside = false;
            Suspects();
            if (to == from) return;
            bool locked = LockedHere && to != cfg.MicLockLevel;
            Add(new MicChange { At = firstAt, From = from, To = to, Who = string.Join(";", who.ToArray()), Blocked = locked });
            Program.Log("Microphone level changed from " + from + "% to " + to + "% (" + new MicChange { Who = string.Join(";", who.ToArray()) }.Likely + ")" + (locked ? "; putting it back." : "."));
            if (!locked) { Show(); return; }
            // Answer an app that keeps changing it less and less often.
            DateTime now = DateTime.UtcNow;
            putBacks.RemoveAll(t => (now - t).TotalMinutes > 2);
            int n = putBacks.Count;
            putBack.Interval = TimeSpan.FromMilliseconds(n < 2 ? 100 : n < 4 ? 2000 : n < 6 ? 5000 : 15000);
            putBack.Stop();
            putBack.Start();
            Show();
        }

        void PutBack()
        {
            if (!LockedHere || outside) return;
            if (LevelWriter.Busy(id)) { putBack.Stop(); putBack.Interval = TimeSpan.FromMilliseconds(100); putBack.Start(); return; }
            int lv = Read();
            if (lv < 0 || lv == cfg.MicLockLevel) return;
            putBacks.Add(DateTime.UtcNow);
            Ramp(lv, cfg.MicLockLevel);
        }

        // Glides the level over about a quarter of a second, so the people on a call don't hear a jump.
        void Ramp(int a, int b)
        {
            if (ep == null || a == b) return;
            rampFrom = a; rampTo = b; rampStep = 0;
            ramp.Stop();
            if (!Look.Motion) rampStep = 7;
            ramp.Start();
            RampTick();
        }

        void RampTick()
        {
            rampStep++;
            double p = Math.Min(1, rampStep / 8.0);
            double e = 1 - Math.Pow(1 - p, 3);
            int lv = (int)Math.Round(rampFrom + (rampTo - rampFrom) * e);
            known = lv;
            LevelWriter.Set(id, lv / 100.0);
            if (p >= 1) { ramp.Stop(); known = rampTo; owner.MicLevelShown(id, known); }
        }

        // The apps that had this microphone open: the ones capturing now first, else any that have it open.
        void Suspects()
        {
            if (id.Length == 0) return;
            var sessions = Audio.Sessions(new List<DeviceInfo> { new DeviceInfo { Id = id, Name = "the microphone" } });
            try
            {
                var live = sessions.Where(x => !x.System && x.Active).ToList();
                if (live.Count == 0) live = sessions.Where(x => !x.System).ToList();
                foreach (var x in live)
                {
                    string n = x.Name.Length > 0 ? x.Name : Glyphs.RowName(x.Sound, x.Path);
                    n = n.Replace("|", "/").Replace(";", ",");
                    if (n.Length > 0 && !who.Contains(n)) who.Add(n);
                }
            }
            finally { foreach (var x in sessions) { Audio.Release(x.Simple); } }
        }

        // ---- the lock, from the mixer's button

        public void SetLock(bool on)
        {
            if (on && (id.Length == 0 || known < 0)) return;
            if (on) owner.SaveSettings(Pairs("MicLock", "true", "MicLockLevel", known.ToString(CultureInfo.InvariantCulture), "MicLockDevice", id));
            else owner.SaveSettings(Pairs("MicLock", "false"));
            Program.Log(on ? "Microphone level locked at " + known + "%." : "Microphone level unlocked.");
        }

        // ---- the history

        void Add(MicChange c)
        {
            if (!cfg.MicLog) return;
            var last = Entries.Count > 0 ? Entries[Entries.Count - 1] : null;
            // The same app changing it again and again: one line that counts.
            if (last != null && last.Who == c.Who && last.Blocked == c.Blocked && last.From == c.From && (c.At - last.At).TotalMinutes < 3)
            {
                last.Count++;
                last.To = c.To;
                last.At = c.At;
            }
            else Entries.Add(c);
            while (Entries.Count > KeepEntries) Entries.RemoveAt(0);
            SaveEntries();
        }

        public void ClearNow()
        {
            owner.SaveSettings(Pairs("MicLogClearedAt", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)));
        }

        void Clear(string before)
        {
            DateTime at;
            if (!DateTime.TryParseExact(before, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out at)) return;
            int n = Entries.RemoveAll(e => e.At <= at);
            if (n > 0) SaveEntries();
        }

        void LoadEntries()
        {
            try
            {
                if (!File.Exists(file)) return;
                foreach (var line in File.ReadAllLines(file))
                {
                    var c = MicChange.Parse(line);
                    if (c != null) Entries.Add(c);
                }
                while (Entries.Count > KeepEntries) Entries.RemoveAt(0);
            }
            catch { }
        }

        void SaveEntries()
        {
            try { File.WriteAllLines(file, Entries.Select(e => e.Line()).ToArray()); } catch { }
        }

        void Show() { owner.MicGuardChanged(); }

        public void Dispose() { saveLevel.Stop(); Unbind(); }
    }

    // Writes device volume levels on a thread of its own. Some microphones and headsets (USB and wireless ones
    // especially) take tens of milliseconds to take each new level, and every change also wakes each app that
    // listens for it. Writing every step of a slider drag on the window's thread froze the mixer and flooded the
    // device, so the whole pointer stuttered. Now only the newest level is written, at most every 40 ms, and
    // the window never waits for it.
    // App volumes, like LevelWriter does for outputs: a slider drag only records the newest level, and a
    // background thread sets it on the app's sessions at most every 30 ms. Setting a session's volume asks the
    // audio service across processes (a browser can have a dozen sessions), so doing it on the window's thread
    // for every pixel of a drag made app sliders lag and jump.
    static class SessionWriter
    {
        const int Gap = 30;
        static readonly object gate = new object();
        static readonly Dictionary<string, KeyValuePair<string[], double>> want = new Dictionary<string, KeyValuePair<string[], double>>();
        static readonly Dictionary<string, DateTime> lastWrite = new Dictionary<string, DateTime>();
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static Thread worker;

        // The self-test catches the levels here instead of writing them.
        public static Action<string, double> Test;

        // targets: "<device id>|<session instance id>" for each of the app's sessions.
        public static void Set(string key, string[] targets, double v01)
        {
            if (string.IsNullOrEmpty(key) || targets == null || targets.Length == 0) return;
            v01 = Math.Max(0, Math.Min(1, v01));
            var t = Test;
            if (t != null) { t(key, v01); return; }
            lock (gate)
            {
                want[key] = new KeyValuePair<string[], double>(targets, v01);
                lastWrite[key] = DateTime.UtcNow;
                if (worker == null)
                {
                    worker = new Thread(Run);
                    worker.IsBackground = true;
                    worker.Name = "Sound Mixer app levels";
                    worker.SetApartmentState(ApartmentState.MTA);
                    worker.Start();
                }
            }
            wake.Set();
        }

        // A level for this app is still on its way, or was set a moment ago (Windows may not report it yet).
        public static bool Busy(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            lock (gate)
            {
                DateTime t;
                return want.ContainsKey(key) || (lastWrite.TryGetValue(key, out t) && (DateTime.UtcNow - t).TotalMilliseconds < 500);
            }
        }

        static readonly Guid IID_Manager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

        static void Run()
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            var cache = new Dictionary<string, ISimpleAudioVolume>();
            while (true)
            {
                wake.WaitOne(2000);
                while (true)
                {
                    string key; KeyValuePair<string[], double> job;
                    lock (gate)
                    {
                        if (want.Count == 0) break;
                        var first = want.First();
                        key = first.Key; job = first.Value;
                        want.Remove(key);
                    }
                    var sw = Stopwatch.StartNew();
                    foreach (var target in job.Key)
                    {
                        ISimpleAudioVolume sv;
                        if (!cache.TryGetValue(target, out sv) || sv == null)
                        {
                            Find(en, target, cache);
                            cache.TryGetValue(target, out sv);
                        }
                        if (sv == null) continue;
                        try
                        {
                            Guid g = Audio.Context;
                            if (sv.SetMasterVolume((float)job.Value, ref g) != 0) { cache.Remove(target); Audio.Release(sv); }
                        }
                        catch { cache.Remove(target); Audio.Release(sv); }
                    }
                    lock (gate) { lastWrite[key] = DateTime.UtcNow; }
                    long ms = sw.ElapsedMilliseconds;
                    if (ms < Gap) Thread.Sleep((int)(Gap - ms));
                }
            }
        }

        // Reads every session on the target's output into the cache (sessions come and go; old ones are dropped).
        static void Find(IMMDeviceEnumerator en, string target, Dictionary<string, ISimpleAudioVolume> cache)
        {
            int bar = target.IndexOf('|');
            if (bar <= 0) return;
            string devId = target.Substring(0, bar);
            foreach (var k in cache.Keys.Where(k => k.StartsWith(devId + "|", StringComparison.Ordinal)).ToList()) { Audio.Release(cache[k]); cache.Remove(k); }
            IMMDevice dev = null; IAudioSessionManager2 mgr = null; IAudioSessionEnumerator list = null;
            try
            {
                if (en.GetDevice(devId, out dev) != 0 || dev == null) return;
                object o; Guid iid = IID_Manager2;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || o == null) return;
                mgr = (IAudioSessionManager2)o;
                if (mgr.GetSessionEnumerator(out list) != 0 || list == null) return;
                int n; list.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IAudioSessionControl2 c;
                    if (list.GetSession(i, out c) != 0 || c == null) continue;
                    bool keep = false;
                    try
                    {
                        string inst;
                        c.GetSessionInstanceIdentifier(out inst);
                        string k = devId + "|" + (inst ?? "");
                        if (!string.IsNullOrEmpty(inst) && !cache.ContainsKey(k)) { cache[k] = (ISimpleAudioVolume)c; keep = true; }
                    }
                    catch { }
                    finally { if (!keep) Audio.Release(c); }
                }
            }
            catch (Exception ex) { Program.Log("Couldn't find an app's sound to change its volume: " + ex.Message); }
            finally { Audio.Release(list); Audio.Release(mgr); Audio.Release(dev); }
        }
    }

    static class LevelWriter
    {
        const int Gap = 40;
        static readonly object gate = new object();
        static readonly Dictionary<string, double> want = new Dictionary<string, double>();
        static readonly Dictionary<string, DateTime> lastWrite = new Dictionary<string, DateTime>();
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static Thread worker;
        static string slowLogged = "";

        // The self-test catches the levels here instead of writing them to a real device.
        public static Action<string, double> Test;

        public static void Set(string id, double v01)
        {
            if (string.IsNullOrEmpty(id)) return;
            var t = Test;
            if (t != null) { t(id, Math.Max(0, Math.Min(1, v01))); return; }
            lock (gate)
            {
                want[id] = Math.Max(0, Math.Min(1, v01));
                lastWrite[id] = DateTime.UtcNow;
                if (worker == null)
                {
                    worker = new Thread(Run);
                    worker.IsBackground = true;
                    worker.Name = "Sound Mixer levels";
                    worker.SetApartmentState(ApartmentState.MTA);
                    worker.Start();
                }
            }
            wake.Set();
        }

        // A level for this device is still on its way, or was written a moment ago (Windows may not show it yet).
        public static bool Busy(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (gate)
            {
                DateTime t;
                return want.ContainsKey(id) || (lastWrite.TryGetValue(id, out t) && (DateTime.UtcNow - t).TotalMilliseconds < 400);
            }
        }

        static void Run()
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            var eps = new Dictionary<string, IAudioEndpointVolume>();
            Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
            while (true)
            {
                wake.WaitOne(2000);
                while (true)
                {
                    string id; double v;
                    lock (gate)
                    {
                        if (want.Count == 0) break;
                        var first = want.First();
                        id = first.Key; v = first.Value;
                        want.Remove(id);
                    }
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        IAudioEndpointVolume ep;
                        if (!eps.TryGetValue(id, out ep))
                        {
                            IMMDevice dev = null;
                            object o = null;
                            try
                            {
                                if (en.GetDevice(id, out dev) == 0 && dev != null && dev.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 && o != null)
                                {
                                    ep = (IAudioEndpointVolume)o;
                                    eps[id] = ep;
                                }
                            }
                            finally { Audio.Release(dev); }
                        }
                        if (ep != null)
                        {
                            Guid g = Audio.Context;
                            if (ep.SetMasterVolumeLevelScalar((float)v, ref g) != 0) { eps.Remove(id); Audio.Release(ep); }
                        }
                    }
                    catch (Exception ex)
                    {
                        IAudioEndpointVolume bad;
                        if (eps.TryGetValue(id, out bad)) { eps.Remove(id); Audio.Release(bad); }
                        Program.Log("Couldn't set a volume level: " + ex.Message);
                    }
                    long ms = sw.ElapsedMilliseconds;
                    lock (gate) { lastWrite[id] = DateTime.UtcNow; }
                    if (ms >= 15 && slowLogged != id) { slowLogged = id; Program.Log("This device takes " + ms + " ms to change its volume; slider moves are sent at most every " + Gap + " ms."); }
                    if (ms < Gap) Thread.Sleep((int)(Gap - ms));
                }
            }
        }
    }

    // Windows calls this (on a thread of its own) when a device's level or mute changes.
    // Both this class and the interface must be public: Windows reaches them through a COM wrapper, and
    // .NET only makes one for types that are visible from COM ("The specified type must be visible from
    // COM" otherwise, and Sound Mixer fell back to checking every second or two).
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class VolumeWatch : IAudioEndpointVolumeCallback
    {
        public Action<Guid, float> Changed;
        public int OnNotify(IntPtr data)
        {
            try
            {
                var c = Changed;
                if (c == null || data == IntPtr.Zero) return 0;
                // AUDIO_VOLUME_NOTIFICATION_DATA: GUID guidEventContext; BOOL bMuted; float fMasterVolume; ...
                var bytes = new byte[16];
                Marshal.Copy(data, bytes, 0, 16);
                float v = BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(data, 20)), 0);
                c(new Guid(bytes), v);
            }
            catch { }
            return 0;
        }
    }

    // The pill on screen while the microphone is off: a dot and a few words. Clicks go straight through it.
    class MicPill
    {
        readonly Window win = new Window();
        readonly System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse();
        readonly TextBlock text = new TextBlock();
        readonly TranslateTransform slide = new TranslateTransform();
        readonly DispatcherTimer hideLater = new DispatcherTimer();
        bool want; // shown, or on its way in

        public MicPill()
        {
            win.WindowStyle = WindowStyle.None;
            win.AllowsTransparency = true;
            win.Background = Brushes.Transparent;
            win.ShowInTaskbar = false;
            win.Topmost = true;
            win.ShowActivated = false;
            win.ResizeMode = ResizeMode.NoResize;
            win.SizeToContent = SizeToContent.WidthAndHeight;
            win.Focusable = false;
            win.Title = "Microphone";
            win.SourceInitialized += delegate
            {
                var h = new WindowInteropHelper(win).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x20 | 0x8000000 | 0x8); // tool window, click-through, no activate, topmost
            };
            win.Content = Build();
            hideLater.Tick += delegate { hideLater.Stop(); Hide(); };
        }

        public FrameworkElement Build()
        {
            var pillBox = new Border();
            pillBox.Margin = new Thickness(12);
            pillBox.CornerRadius = new CornerRadius(18);
            pillBox.Padding = new Thickness(14, 8, 18, 9);
            pillBox.Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x20, 0x20, 0x26));
            pillBox.BorderBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x46, 0x46, 0x50));
            pillBox.BorderThickness = new Thickness(1);
            pillBox.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.3 };
            pillBox.RenderTransform = slide;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            dot.Width = dot.Height = 10;
            dot.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(10, 0, 0, 0);
            text.FontSize = 14;
            text.FontWeight = FontWeights.SemiBold;
            text.Foreground = Brushes.White;
            text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(dot);
            row.Children.Add(text);
            pillBox.Child = row;
            var root = new Grid();
            root.Children.Add(pillBox);
            TextElement.SetFontFamily(root, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            return root;
        }

        // seconds > 0: fades away after that long; 0: stays until hidden.
        public void Show(bool isMuted, string label, bool bottom, double seconds)
        {
            dot.Fill = new SolidColorBrush(isMuted ? Color.FromRgb(0xFF, 0x4D, 0x5E) : Color.FromRgb(0x2E, 0xC4, 0x8D));
            text.Text = label;
            hideLater.Stop();
            bool appear = !want || !win.IsVisible;
            want = true;
            if (!win.IsVisible) { win.Opacity = 0; win.Show(); }
            win.UpdateLayout();
            var wa = SystemParameters.WorkArea; // the main screen, in the same units as the window
            win.Left = wa.Left + (wa.Width - win.ActualWidth) / 2;
            win.Top = bottom ? wa.Bottom - win.ActualHeight - 12 : wa.Top + 6;
            if (appear)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                if (Animate)
                {
                    win.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(win.Opacity, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                    slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(bottom ? 8 : -8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                }
                else { win.BeginAnimation(UIElement.OpacityProperty, null); win.Opacity = 1; }
            }
            if (seconds > 0)
            {
                hideLater.Interval = TimeSpan.FromSeconds(seconds);
                hideLater.Start();
            }
        }

        public void Hide()
        {
            hideLater.Stop();
            if (!want) return;
            want = false;
            if (!win.IsVisible) return;
            if (!Animate) { win.BeginAnimation(UIElement.OpacityProperty, null); win.Hide(); return; }
            var fade = new DoubleAnimation(win.Opacity, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            fade.Completed += delegate { if (!want) win.Hide(); };
            win.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        public void Close() { hideLater.Stop(); try { win.Close(); } catch { } }

        // For the self-test.
        public FrameworkElement TakeContent(bool isMuted, string label)
        {
            dot.Fill = new SolidColorBrush(isMuted ? Color.FromRgb(0xFF, 0x4D, 0x5E) : Color.FromRgb(0x2E, 0xC4, 0x8D));
            text.Text = label;
            var c = (FrameworkElement)win.Content;
            win.Content = null;
            return c;
        }

        // The toolkit's Motion switch, and Windows' own Animation effects setting.
        static bool Animate
        {
            get
            {
                if (!Look.Motion) return false;
                int v = 1;
                try { if (!SystemParametersInfo(0x1042, 0, ref v, 0)) v = 1; } catch { v = 1; } // SPI_GETCLIENTAREAANIMATION
                return v != 0;
            }
        }

        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action, int param, ref int value, int ini);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }

    // Why the microphone's click and the volume sound only played if something had played lately (Max, 2026-12-12):
    // with nothing playing, Windows lets the output go idle, and a wireless or USB headset (Max's PRO X 2
    // LIGHTSPEED) powers its sound down. Waking it takes a moment, and whatever plays during that moment is lost: a
    // 90 ms click is over before the headset is back, so it was never heard. Now, when nothing has played on the
    // default output for a while, the sound starts with a short stretch of silence that the headset wakes up during.
    static class OutputWake
    {
        static DateTime heard = DateTime.MinValue;
        // Set when any app plays on the default output (checked every second or two), and by Sound Mixer's own sounds.
        public static void Heard() { heard = DateTime.UtcNow; }
        public static void Heard(int ms) { var until = DateTime.UtcNow.AddMilliseconds(ms); if (until > heard) heard = until; }
        // How much silence to lead with: none while the output is awake.
        public const int WakeMs = 600;
        public static int LeadMs { get { return (DateTime.UtcNow - heard).TotalSeconds < 8 ? 0 : WakeMs; } }

        // A WAV file with ms of silence put in front of its sound (same format). Null if it isn't plain PCM WAV.
        public static byte[] Pad(byte[] wav, int ms)
        {
            if (ms <= 0) return wav;
            try
            {
                if (wav.Length < 44 || Encoding.ASCII.GetString(wav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(wav, 8, 4) != "WAVE") return null;
                int pos = 12, blockAlign = 0, byteRate = 0, fmtTag = 0, bits = 0;
                while (pos + 8 <= wav.Length)
                {
                    string id = Encoding.ASCII.GetString(wav, pos, 4);
                    int size = BitConverter.ToInt32(wav, pos + 4);
                    if (size < 0 || pos + 8 + size > wav.Length) size = wav.Length - pos - 8;
                    if (id == "fmt ")
                    {
                        fmtTag = BitConverter.ToInt16(wav, pos + 8);
                        byteRate = BitConverter.ToInt32(wav, pos + 16);
                        blockAlign = BitConverter.ToInt16(wav, pos + 20);
                        bits = BitConverter.ToInt16(wav, pos + 22);
                    }
                    else if (id == "data")
                    {
                        // PCM (1), float (3) or extensible (0xFFFE, PCM inside for Windows' sounds): zero bytes are silence,
                        // except 8-bit PCM, where silence is 128.
                        if (blockAlign <= 0 || byteRate <= 0 || (fmtTag != 1 && fmtTag != 3 && fmtTag != unchecked((short)0xFFFE))) return null;
                        int pad = (int)((long)byteRate * ms / 1000) / blockAlign * blockAlign;
                        var outp = new byte[wav.Length + pad];
                        Buffer.BlockCopy(wav, 0, outp, 0, pos + 8);
                        if (bits == 8) for (int i = 0; i < pad; i++) outp[pos + 8 + i] = 128;
                        Buffer.BlockCopy(wav, pos + 8, outp, pos + 8 + pad, wav.Length - pos - 8);
                        Buffer.BlockCopy(BitConverter.GetBytes(size + pad), 0, outp, pos + 4, 4);
                        Buffer.BlockCopy(BitConverter.GetBytes(outp.Length - 8), 0, outp, 4, 4);
                        return outp;
                    }
                    pos += 8 + size + (size & 1);
                }
            }
            catch { }
            return null;
        }

        // Self-test: the click gains exactly the silence asked for, and still reads as a WAV of the same format.
        internal static string SelfCheck()
        {
            try
            {
                var ms = new MemoryStream();
                var w = new BinaryWriter(ms);
                const int rate = 22050, n = 1000;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
                for (int i = 0; i < n; i++) w.Write((short)1000);
                w.Flush();
                var wav = ms.ToArray();
                var padded = Pad(wav, 500);
                int extra = rate * 2 / 2;
                if (padded == null) return "FAILED: not padded";
                if (padded.Length != wav.Length + extra) return "FAILED: " + (padded.Length - wav.Length) + " bytes added, wanted " + extra;
                if (BitConverter.ToInt32(padded, 40) != n * 2 + extra || BitConverter.ToInt32(padded, 4) != padded.Length - 8) return "FAILED: sizes not updated";
                if (padded[44] != 0 || BitConverter.ToInt16(padded, 44 + extra) != 1000) return "FAILED: silence not in front";
                new System.Media.SoundPlayer(new MemoryStream(padded)).Load();
                return "ok (" + extra + " bytes of silence for 500 ms)";
            }
            catch (Exception ex) { return "FAILED: " + ex.Message; }
        }

        // Plays a WAV once, on the default output, without waiting (Sound Mixer's own sounds aren't in its app list,
        // so they count as sound heard here).
        // Whether the default output is muted or at 0% (set by the mixer), so a sound nobody heard can be told apart
        // from one the sleeping output lost.
        public static Func<bool> OutputSilent;
        static DateTime toldSilent = DateTime.MinValue;

        public static void Play(byte[] wav, int lengthMs)
        {
            try
            {
                if (OutputSilent != null && OutputSilent() && (DateTime.UtcNow - toldSilent).TotalMinutes >= 10)
                {
                    toldSilent = DateTime.UtcNow;
                    Program.Log("Sounds: played a sound while the output is muted or at 0%, so it can't be heard.");
                }
            }
            catch { }
            int lead = LeadMs;
            byte[] data = lead > 0 ? (Pad(wav, lead) ?? wav) : wav;
            Heard(lead + lengthMs);
            new System.Media.SoundPlayer(new MemoryStream(data)).Play();
        }
    }

    // The toolkit's soft switch click (ClickSound in OysterToolkit.cs: keep the numbers in step): one 14 ms tap, a little higher
    // for on (unmuting) than for off (muting). Follows Click sounds in the toolkit's Appearance, is never played twice within
    // 120 ms, stays silent while the output itself is muted or at 0%, and leads with silence for a sleeping wireless headset.
    static class ClickTone
    {
        static byte[] on, off;
        static DateTime last = DateTime.MinValue, read = DateTime.MinValue;
        static bool enabled = true;

        static bool Enabled()
        {
            if ((DateTime.UtcNow - read).TotalSeconds > 5)
            {
                read = DateTime.UtcNow;
                try { enabled = Ini.Bool(Ini.Read(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OysterToolkit", "settings.ini")), "ClickSounds", true); }
                catch { enabled = true; }
            }
            return enabled;
        }

        public static void Play(bool up)
        {
            try
            {
                if (!Enabled()) return;
                if (OutputWake.OutputSilent != null && OutputWake.OutputSilent()) return;
                if ((DateTime.UtcNow - last).TotalMilliseconds < 120) return;
                last = DateTime.UtcNow;
                if (on == null) { on = Wave(1.0); off = Wave(0.82); }
                OutputWake.Play(up ? on : off, 14);
            }
            catch { }
        }

        public static byte[] Wave(double pitch)
        {
            const int rate = 44100;
            int n = rate * 14 / 1000;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate;
                double v = Math.Min(1, t / 0.0004) * Math.Sin(2 * Math.PI * 2400 * pitch * t) * Math.Exp(-t / 0.0022);
                w.Write((short)Math.Round(v * 0.05 * short.MaxValue));
            }
            w.Flush();
            return ms.ToArray();
        }
    }

    // A short, soft two-note click: down when the microphone goes off, up when it comes back on.
    // The "Default Beep" from the Windows sound scheme, which is what Windows plays after a volume change.
    // It goes to the default output, follows the user's sound scheme (silent with "No Sounds"),
    // and waits until the mouse button is up so a drag plays it once, on release.
    static class VolumeTone
    {
        static DispatcherTimer wait;

        public static void Request()
        {
            if (wait == null)
            {
                wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
                wait.Tick += delegate
                {
                    if (Mouse.LeftButton == MouseButtonState.Pressed) return; // still dragging: check again soon
                    wait.Stop();
                    Play();
                };
            }
            wait.Stop();
            wait.Start();
        }

        // Windows' Default Beep, read from the sound scheme so it can lead with silence while the output wakes up.
        // No sound set (the "No Sounds" scheme): nothing, as Windows does.
        static string file; static byte[] bytes; static int lengthMs;
        static void Play()
        {
            try
            {
                string path = "";
                using (var k = Registry.CurrentUser.OpenSubKey(@"AppEvents\Schemes\Apps\.Default\.Default\.Current"))
                    if (k != null) path = Environment.ExpandEnvironmentVariables(Convert.ToString(k.GetValue("")) ?? "");
                if (path.Length == 0) return;
                if (!Path.IsPathRooted(path)) path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", path);
                if (path != file)
                {
                    file = path;
                    bytes = File.Exists(path) && new FileInfo(path).Length < 4 * 1024 * 1024 ? File.ReadAllBytes(path) : null;
                    lengthMs = 400;
                    if (bytes != null && OutputWake.Pad(bytes, 1) == null) bytes = null;   // not plain WAV: Windows plays it instead
                }
                if (bytes != null) { OutputWake.Play(bytes, lengthMs); return; }
            }
            catch { }
            try { OutputWake.Heard(400); System.Media.SystemSounds.Beep.Play(); } catch { }
        }
    }

    static class MicTone
    {
        static byte[] up, down;

        public static void Play(bool muted)
        {
            try
            {
                if (up == null) { up = Make(660, 990); down = Make(880, 520); }
                OutputWake.Play(muted ? down : up, 90);
            }
            catch { }
        }

        static byte[] Make(double from, double to)
        {
            const int rate = 22050;
            int n = rate * 90 / 1000;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                double f = t < 0.5 ? from : to;
                phase += 2 * Math.PI * f / rate;
                double env = Math.Sin(Math.PI * (t < 0.5 ? t * 2 : (t - 0.5) * 2)) * 0.18;
                w.Write((short)(Math.Sin(phase) * env * short.MaxValue));
            }
            w.Flush();
            return ms.ToArray();
        }
    }

    // ======================================================================
    // Volume memory: each app gets back the volume it had last time
    // ======================================================================

    class Memory
    {
        readonly string path;
        readonly Dictionary<string, string> saved;
        // The level each app is playing at now, from sound that is really playing. Kept whether or not volumes are
        // remembered between runs: it's what a new stream from the same app gets (see Apply).
        readonly Dictionary<string, string> live = new Dictionary<string, string>();
        readonly HashSet<string> seen = new HashSet<string>();
        bool first = true, dirty;
        DateTime lastSave = DateTime.UtcNow;

        public Memory(string path)
        {
            this.path = path;
            saved = Ini.Read(path);
        }

        static string Value(float vol, bool muted) { return Math.Round(vol * 100).ToString(CultureInfo.InvariantCulture) + (muted ? ",muted" : ""); }

        // New sound from an app gets the level the app was just playing at, else (remember on) the one it had last
        // time. Switching the output is the common case: the app's sound moves to the new output as a new stream,
        // and Windows gives that stream whatever level the app last had on that output, which can be long out of
        // date or muted (Windows keeps a level per app per output). Up to 1.55 the level it was given could also
        // be wrong: one value per app was remembered, taken from every stream it had on any output, including old
        // silent ones still sitting on the other output, so it flipped between them. A muted or 0% leftover then
        // came back on the new output, and the sound only came through once you moved the app's slider.
        // Now only sound that is really playing counts.
        public void Apply(List<SessionInfo> sessions, bool remember, Func<string, string> deviceName)
        {
            var fresh = new HashSet<SessionInfo>();
            foreach (var s in sessions)
            {
                string inst = s.Instance + "|" + s.DeviceId;
                if (seen.Add(inst) && !first) fresh.Add(s);
            }
            foreach (var s in fresh)
            {
                string v, from;
                if (live.TryGetValue(s.Key, out v)) from = "it was just playing at";
                else if (remember && saved.TryGetValue(s.Key, out v)) from = "it had last time";
                else continue;
                var parts = v.Split(',');
                int pct;
                if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out pct)) continue;
                bool m = parts.Length > 1 && parts[1] == "muted";
                float want = Math.Max(0, Math.Min(100, pct)) / 100f;
                try
                {
                    Guid g = Audio.Context;
                    bool changed = false;
                    if (Math.Abs(s.Volume - want) > 0.005) { s.Simple.SetMasterVolume(want, ref g); changed = true; }
                    if (s.Muted != m) { s.Simple.SetMute(m, ref g); changed = true; }
                    if (changed)
                        Program.Log("Gave " + s.Key + " on " + deviceName(s.DeviceId) + " the volume " + from + " (" + pct + "%" + (m ? ", muted" : "") +
                                    "); Windows had it at " + Math.Round(s.Volume * 100) + "%" + (s.Muted ? ", muted" : "") + ".");
                    s.Volume = want; s.Muted = m;
                }
                catch { }
            }
            // What each app is at now. Only streams that are playing count, and the loudest one if there are several,
            // as the app's slider shows; a stream that is just sitting there may hold an old level.
            var now = new Dictionary<string, SessionInfo>();
            foreach (var s in sessions)
            {
                if (!s.Active || fresh.Contains(s)) continue;
                SessionInfo cur;
                if (!now.TryGetValue(s.Key, out cur) || (s.Muted ? 0 : s.Volume + 1) > (cur.Muted ? 0 : cur.Volume + 1)) now[s.Key] = s;
            }
            foreach (var kv in now)
            {
                string value = Value(kv.Value.Volume, kv.Value.Muted), was;
                live[kv.Key] = value;
                if (!remember || (saved.TryGetValue(kv.Key, out was) && was == value)) continue;
                saved[kv.Key] = value;
                dirty = true;
            }
            first = false;
            if (seen.Count > 2000) seen.Clear();
            if (dirty && (DateTime.UtcNow - lastSave).TotalSeconds > 5) Save();
        }

        // Reset (the mixer's footer): every app's remembered level is forgotten.
        public void ForgetAll()
        {
            saved.Clear();
            live.Clear();
            dirty = true;
            Save();
        }

        public void Save()
        {
            if (!dirty) return;
            dirty = false;
            lastSave = DateTime.UtcNow;
            var lines = new List<string> { "# The volume each app had last time (Sound Mixer gives it back). Delete a line to forget an app." };
            foreach (var kv in saved.OrderBy(k => k.Key)) lines.Add(kv.Key + "=" + kv.Value);
            try { File.WriteAllLines(path, lines.ToArray()); } catch { }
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

        // Shows a menu the way Windows shows a right-click menu: its corner at the pointer, opening down and to
        // the right, or up or left where there's no room, always fully on screen.
        public static void ShowAt(WF.ToolStripDropDown m, SD.Point at)
        {
            Prepare(m);
            var size = Measure(m);
            var wa = WF.Screen.FromPoint(at).WorkingArea;
            int edge = Px(4);
            int x = at.X, y = at.Y;
            if (x + size.Width > wa.Right - edge) x = at.X - size.Width;
            if (y + size.Height > wa.Bottom - edge) y = at.Y - size.Height;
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

    // ======================================================================
    // Tray icon: click for the panel, scroll for volume, middle-click to mute
    // ======================================================================
    class Tray : IDisposable
    {
        readonly Mixer owner;
        readonly WF.NotifyIcon icon = new WF.NotifyIcon();
        SD.Icon current;
        IntPtr hwnd = IntPtr.Zero;
        int id;
        RECT rect;
        bool hasRect;
        IntPtr hook = IntPtr.Zero;
        static HookProc proc; // kept alive while the hook is set

        public Tray(Mixer owner)
        {
            this.owner = owner;
            var menu = new WF.ContextMenuStrip();
            var kofi = new WF.ToolStripMenuItem("Support on Ko-fi", null, delegate { MixerVm.Open("https://ko-fi.com/wanderingcrow", null); }) { Tag = "\uEB51" };
            kofi.ToolTipText = "If you're feeling generous :)";
            menu.Items.Add(kofi); // the very top of the menu (Max, 2026-12-16)
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(new WF.ToolStripMenuItem("Open Sound Mixer", null, delegate { owner.Show(); }) { Tag = "\uE767" });
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(new WF.ToolStripMenuItem("Sound Mixer settings", null, delegate { owner.OpenToolkit(); }) { Tag = "\uE713" });
            menu.Items.Add(new WF.ToolStripMenuItem("Windows sound settings", null, delegate { MixerVm.Open("ms-settings:sound", "mmsys.cpl"); }) { Tag = "\uE7F5" });
            menu.Items.Add(new WF.ToolStripMenuItem("Windows volume mixer", null, delegate { MixerVm.Open("ms-settings:apps-volume", "sndvol.exe"); }) { Tag = "\uE8D6" });
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(new WF.ToolStripMenuItem("Check for updates", null, delegate { OysterUpdates.Open(); }) { Tag = "\uE895" });
            menu.Items.Add(new WF.ToolStripMenuItem("Quit Sound Mixer", null, delegate { SystemIcon.Apply(false); owner.Quit(); }) { Tag = "\uE711" });
            ModernMenuRenderer.Style(menu, true);
            icon.MouseUp += delegate(object s, WF.MouseEventArgs e)
            {
                if (e.Button == WF.MouseButtons.Right) ModernMenuRenderer.ShowAtCursor(menu);
                else if (e.Button == WF.MouseButtons.Left) owner.TogglePanel();
                else if (e.Button == WF.MouseButtons.Middle && owner.Cfg.MiddleMutes) owner.ToggleMasterMute();
            };
            Redraw();
            try
            {
                var t = typeof(WF.NotifyIcon);
                var win = t.GetField("window", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(icon) as WF.NativeWindow;
                id = (int)t.GetField("id", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(icon);
                if (win != null) hwnd = win.Handle;
            }
            catch { hwnd = IntPtr.Zero; }
            proc = HookCallback;
            hook = SetWindowsHookEx(14, proc, GetModuleHandle(null), 0); // WH_MOUSE_LL
        }

        public bool Visible { get { return icon.Visible; } set { icon.Visible = value; } }

        public void Redraw()
        {
            float v = owner.MasterVolume;
            bool m = owner.MasterMuted;
            var old = current;
            int px = WF.SystemInformation.SmallIconSize.Width;
            current = SystemIcon.Active ? Draw(px, v, m, Look.TaskbarDark()) : DrawMixer(px, v, m, Look.TaskbarDark());
            icon.Icon = current;
            string tip = owner.MasterName + ": " + (m ? "muted" : Math.Round(v * 100) + "%");
            icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            if (old != null) { DestroyIcon(old.Handle); old.Dispose(); }
        }

        // Next to Windows' own speaker the icon is a green slider above a green speaker, so the two are easy
        // to tell apart. Standing in for Windows' icon, it is the familiar speaker instead.
        public static SD.Icon DrawMixer(int size, float vol, bool muted, bool darkTaskbar)
        {
            using (var bmp = PaintMixer(size, vol, muted, darkTaskbar)) return SD.Icon.FromHandle(bmp.GetHicon());
        }

        // Muted, an x takes the place of the sound waves, like Windows' own speaker.
        public static SD.Bitmap PaintMixer(int size, float vol, bool muted, bool darkTaskbar)
        {
            return OysterGlyphs.DrawMixer(size, vol, muted, darkTaskbar);
        }

        public static SD.Icon Draw(int size, float vol, bool muted, bool darkTaskbar)
        {
            using (var bmp = Paint(size, vol, muted, darkTaskbar)) return SD.Icon.FromHandle(bmp.GetHicon());
        }

        // The same speaker Windows draws next to the clock, from its icon font (Segoe Fluent Icons on
        // Windows 11, Segoe MDL2 Assets on Windows 10): no waves at 0, then one, two or three, or a cross when muted.
        static readonly string iconFont = FindIconFont();

        static string FindIconFont()
        {
            foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
                try { using (var f = new SD.FontFamily(name)) if (f.Name == name) return name; } catch { }
            return null;
        }

        public static SD.Bitmap Paint(int size, float vol, bool muted, bool darkTaskbar)
        {
            if (iconFont != null)
                try { return PaintGlyph(size, vol, muted, darkTaskbar); } catch { }
            return PaintDrawn(size, vol, muted, darkTaskbar);
        }

        static SD.Bitmap PaintGlyph(int size, float vol, bool muted, bool darkTaskbar)
        {
            string glyph = muted ? "\uE74F" : vol <= 0.005f ? "\uE992" : vol < 0.34f ? "\uE993" : vol < 0.67f ? "\uE994" : "\uE995";
            var bmp = new SD.Bitmap(size, size);
            using (var g = SD.Graphics.FromImage(bmp))
            using (var family = new SD.FontFamily(iconFont))
            using (var path = new SD2.GraphicsPath())
            using (var full = new SD2.GraphicsPath())
            using (var ink = new SD.SolidBrush(darkTaskbar ? SD.Color.White : SD.Color.FromArgb(0x1B, 0x1B, 0x21)))
            {
                g.SmoothingMode = SD2.SmoothingMode.AntiAlias;
                g.PixelOffsetMode = SD2.PixelOffsetMode.HighQuality;
                g.Clear(SD.Color.Transparent);
                var fmt = SD.StringFormat.GenericTypographic;
                path.AddString(glyph, family, 0, 100f, SD.PointF.Empty, fmt);
                // Place every glyph by the loudest one, so the speaker stays put as the waves come and go.
                full.AddString("\uE995", family, 0, 100f, SD.PointF.Empty, fmt);
                var b = full.GetBounds();
                if (b.Width <= 0 || b.Height <= 0) throw new InvalidOperationException("empty glyph");
                float scale = size * 0.94f / Math.Max(b.Width, b.Height);
                using (var m = new SD2.Matrix())
                {
                    m.Translate(size / 2f, size / 2f);
                    m.Scale(scale, scale);
                    m.Translate(-(b.X + b.Width / 2f), -(b.Y + b.Height / 2f));
                    path.Transform(m);
                }
                g.FillPath(ink, path);
            }
            return bmp;
        }

        static SD.Bitmap PaintDrawn(int size, float vol, bool muted, bool darkTaskbar)
        {
            var bmp = new SD.Bitmap(size, size);
            using (var g = SD.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SD2.SmoothingMode.AntiAlias;
                g.Clear(SD.Color.Transparent);
                float s = size / 24f;
                var ink = darkTaskbar ? SD.Color.White : SD.Color.FromArgb(0x1B, 0x1B, 0x21);
                using (var pen = new SD.Pen(ink, 1.9f * s))
                using (var fill = new SD.SolidBrush(ink))
                {
                    pen.LineJoin = SD2.LineJoin.Round;
                    pen.StartCap = pen.EndCap = SD2.LineCap.Round;
                    var body = new SD2.GraphicsPath();
                    body.AddPolygon(new[] { new SD.PointF(2.5f * s, 9 * s), new SD.PointF(7 * s, 9 * s), new SD.PointF(12.5f * s, 4 * s), new SD.PointF(12.5f * s, 20 * s), new SD.PointF(7 * s, 15 * s), new SD.PointF(2.5f * s, 15 * s) });
                    g.FillPath(fill, body);
                    g.DrawPath(pen, body);
                    body.Dispose();
                    if (muted)
                    {
                        g.DrawLine(pen, 16 * s, 9 * s, 22 * s, 15 * s);
                        g.DrawLine(pen, 22 * s, 9 * s, 16 * s, 15 * s);
                    }
                    else
                    {
                        if (vol > 0.005f) g.DrawArc(pen, 11.5f * s, 8.5f * s, 7 * s, 7 * s, -55, 110);
                        if (vol >= 0.34f) g.DrawArc(pen, 9.5f * s, 5 * s, 12.5f * s, 14 * s, -55, 110);
                        if (vol >= 0.67f) g.DrawArc(pen, 7.5f * s, 1.5f * s, 16 * s, 21 * s, -55, 110);
                    }
                }
            }
            return bmp;
        }

        // Where the icon is (for scrolling on it). Windows moves icons around, so this is read every few seconds.
        public void UpdateRect()
        {
            if (hwnd == IntPtr.Zero || !owner.Cfg.ScrollOnTray || !icon.Visible) { hasRect = false; return; }
            var nid = new NOTIFYICONIDENTIFIER();
            nid.cbSize = (uint)Marshal.SizeOf(typeof(NOTIFYICONIDENTIFIER));
            nid.hWnd = hwnd;
            nid.uID = (uint)id;
            RECT r;
            hasRect = Shell_NotifyIconGetRect(ref nid, out r) == 0 && r.Right > r.Left;
            if (hasRect) rect = r;
        }

        IntPtr HookCallback(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && wParam == (IntPtr)0x20A && hasRect)
            {
                var info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                if (info.X >= rect.Left && info.X < rect.Right && info.Y >= rect.Top && info.Y < rect.Bottom)
                {
                    int delta = (short)((info.MouseData >> 16) & 0xFFFF);
                    int notches = delta == 0 ? 0 : Math.Sign(delta) * Math.Max(1, Math.Abs(delta) / 120);
                    Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate { owner.Nudge(notches); }));
                    return (IntPtr)1;
                }
            }
            return CallNextHookEx(hook, code, wParam, lParam);
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
            icon.Visible = false;
            icon.Dispose();
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct NOTIFYICONIDENTIFIER { public uint cbSize; public IntPtr hWnd; public uint uID; public Guid guidItem; }
        [StructLayout(LayoutKind.Sequential)] struct MSLLHOOKSTRUCT { public int X, Y; public uint MouseData, Flags, Time; public IntPtr Extra; }
        delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER id, out RECT rect);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    }

    // ======================================================================
    // Windows' own volume icon: hidden while Sound Mixer's speaker takes its place
    // ======================================================================

    // Uses the setting Windows has for this ("Remove the volume control icon", HideSCAVolume), so on Windows 11
    // only the speaker leaves the grouped wifi and sound button; the button and its quick settings stay.
    // The taskbar reads it when it starts, so changing it restarts the taskbar for a moment.
    // replaced-windows-icon.txt remembers that Sound Mixer hid it, and what the setting was before.
    static class SystemIcon
    {
        const string PolicyKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
        const string Value = "HideSCAVolume";
        static string Marker { get { return Path.Combine(Program.Dir, "replaced-windows-icon.txt"); } }
        static string Declined { get { return Path.Combine(Program.Dir, "replace-icon-declined.txt"); } }
        public static string Problem = ""; // shown on the toolkit's Sound page
        public static bool Active { get { try { return File.Exists(Marker); } catch { return false; } } }
        public static Action Changed; // redraws the tray icon in its new style

        // Windows 11 draws the speaker inside its grouped wifi and sound button and ignores this setting
        // (tried on 26H2), so there the switch isn't offered; Sound Mixer's own icon is pinned beside it.
        public static readonly bool Supported = WindowsBuild() < 22000;

        static int WindowsBuild()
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

        // The switch was changed: if Windows asked for permission before and you said no, ask again.
        public static void Retry() { try { File.Delete(Declined); } catch { } }

        public static void Apply(bool replace)
        {
            try
            {
                bool done = File.Exists(Marker);
                if (!replace) Problem = "";
                if (replace == done) return;
                try { ApplyNow(replace); }
                finally { if (Changed != null) Changed(); }
            }
            catch (Exception ex) { Program.Log("Couldn't change Windows' volume icon: " + ex.Message); }
        }

        static void ApplyNow(bool replace)
        {
            if (replace)
            {
                object before = ReadValue();
                if (!IsOne(before))
                {
                    string err = Write("1");
                    if (err != null) { Fail(err); return; }
                }
                File.WriteAllText(Marker, before == null ? "none" : Convert.ToString(before, CultureInfo.InvariantCulture));
                Problem = "";
                Program.Log("Took the place of Windows' volume icon.");
                if (!IsOne(before)) RestartTaskbar();
            }
            else
            {
                string before = "none";
                try { before = File.ReadAllText(Marker).Trim(); } catch { }
                int n;
                bool keep = before != "none" && int.TryParse(before, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                if (before != "1")
                {
                    string err = Write(keep ? before : "delete");
                    if (err != null) { Program.Log("Couldn't give Windows its volume icon back: " + err); return; } // the marker stays, so it tries again later
                }
                File.Delete(Marker);
                Program.Log("Gave Windows its volume icon back.");
                if (before != "1") RestartTaskbar();
            }
        }

        static void Fail(string err)
        {
            Program.Log("Couldn't hide Windows' volume icon: " + err);
            Problem = err == "declined"
                ? "Windows needs your OK to hide its volume icon. Turn this off and on again to be asked once more."
                : "Sound Mixer couldn't hide Windows' volume icon. Its own icon is still pinned on the taskbar.";
        }

        static object ReadValue()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(PolicyKey)) return k == null ? null : k.GetValue(Value); }
            catch { return null; }
        }

        // Sets the value ("1", another number, or "delete"). Windows lets only administrators change this
        // part of your settings, so when writing it directly is refused, Sound Mixer asks Windows for
        // permission (the usual prompt) and a second copy of itself makes just this one change.
        // Returns null when it worked, "declined" when you said no, or what went wrong.
        static string Write(string what)
        {
            try { WriteDirect(Registry.CurrentUser, what); return null; }
            catch (Exception ex) { if (!(ex is UnauthorizedAccessException || ex is System.Security.SecurityException)) return ex.Message; }
            if (File.Exists(Declined)) return "declined";
            try
            {
                string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
                var psi = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--policy " + sid + " " + what);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (var p = Process.Start(psi))
                {
                    if (!p.WaitForExit(60000)) return "the permission step didn't finish";
                    return p.ExitCode == 0 ? null : "the permission step failed (" + p.ExitCode + ")";
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) { try { File.WriteAllText(Declined, "1"); } catch { } return "declined"; }
                return ex.Message;
            }
            catch (Exception ex) { return ex.Message; }
        }

        static void WriteDirect(RegistryKey hive, string what)
        {
            using (var k = hive.CreateSubKey(PolicyKey))
            {
                if (what == "delete") k.DeleteValue(Value, false);
                else k.SetValue(Value, int.Parse(what, CultureInfo.InvariantCulture), RegistryValueKind.DWord);
            }
        }

        // The elevated copy: --policy <your account's id> <value or delete>. Writes into your settings
        // (not the administrator's, if another account approved the prompt) and quits.
        public static int Helper(string[] args)
        {
            try
            {
                if (args.Length < 3) return 2;
                string sid = args[1], what = args[2];
                if (!System.Text.RegularExpressions.Regex.IsMatch(sid, @"^S-1-[0-9-]+$")) return 2;
                int n;
                if (what != "delete" && !int.TryParse(what, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return 2;
                using (var hive = Registry.Users.OpenSubKey(sid, true))
                {
                    if (hive == null) return 3;
                    WriteDirect(hive, what);
                }
                return 0;
            }
            catch { return 1; }
        }

        static bool IsOne(object v) { try { return v != null && Convert.ToInt32(v, CultureInfo.InvariantCulture) == 1; } catch { return false; } }

        // Restarts the taskbar from a small hidden PowerShell, so it finishes even when Sound Mixer is
        // closing. The tray icons of running apps come back by themselves.
        static void RestartTaskbar()
        {
            try
            {
                string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                string cmd = "Get-Process -Name explorer -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq (Get-Process -Id $PID).SessionId } | Stop-Process -Force; " +
                             "Start-Sleep -Seconds 2; if (-not (Get-Process -Name explorer -ErrorAction SilentlyContinue)) { Start-Process -FilePath '" + explorer + "' }";
                var psi = new ProcessStartInfo(ps, "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"" + cmd + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
            }
            catch (Exception ex) { Program.Log("Couldn't restart the taskbar: " + ex.Message); }
        }
    }

    // ======================================================================
    // Shortcuts
    // ======================================================================

    class Hotkeys : WF.NativeWindow, IDisposable
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        const int WM_HOTKEY = 0x312;
        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

        readonly Mixer owner;
        readonly string[] what = { "up", "down", "mute", "next", "open", "mic" };
        readonly List<int> registered = new List<int>();
        public readonly List<string> Taken = new List<string>();
        string lastKey = "";

        public Hotkeys(Mixer owner)
        {
            this.owner = owner;
            CreateHandle(new WF.CreateParams());
        }

        public void Register(Settings s)
        {
            // Hold to talk watches the microphone shortcut's keys itself, so it isn't registered then.
            string[] combos = { s.AppUp, s.AppDown, s.AppMute, s.NextOutput, s.OpenMixer, s.MicHold ? "" : s.MicHotkey };
            string key = string.Join("|", combos);
            if (key == lastKey) return;
            lastKey = key;
            foreach (var i in registered) UnregisterHotKey(Handle, i);
            registered.Clear();
            Taken.Clear();
            for (int i = 0; i < combos.Length; i++)
            {
                uint mods, vk;
                if (!Parse(combos[i], out mods, out vk)) continue;
                bool repeat = what[i] == "up" || what[i] == "down"; // hold to keep changing
                if (RegisterHotKey(Handle, i + 1, mods | (repeat ? 0 : MOD_NOREPEAT), vk)) registered.Add(i + 1);
                else { Taken.Add(combos[i]); Program.Log("Couldn't use " + combos[i] + ": another app already uses that shortcut."); }
            }
        }

        public static bool Parse(string text, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            foreach (var part in text.Split('+'))
            {
                string p = part.Trim();
                switch (p.ToLowerInvariant())
                {
                    case "": continue;
                    case "ctrl": case "control": mods |= MOD_CONTROL; continue;
                    case "alt": mods |= MOD_ALT; continue;
                    case "shift": mods |= MOD_SHIFT; continue;
                    case "win": mods |= MOD_WIN; continue;
                }
                WF.Keys k;
                if (p.Length == 1 && char.IsDigit(p[0])) vk = (uint)WF.Keys.D0 + (uint)(p[0] - '0');
                else if (Enum.TryParse(p, true, out k)) vk = (uint)(k & WF.Keys.KeyCode);
            }
            return vk != 0;
        }

        protected override void WndProc(ref WF.Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int i = m.WParam.ToInt32() - 1;
                if (i >= 0 && i < what.Length) { string w = what[i]; Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate { owner.Hotkey(w); })); }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            foreach (var i in registered) UnregisterHotKey(Handle, i);
            registered.Clear();
            DestroyHandle();
        }
    }

    // ======================================================================
    // The small panel a shortcut shows: which app, and its volume
    // ======================================================================

    class Osd
    {
        readonly Window win = new Window();
        readonly Border panel = new Border();
        readonly Image pic = new Image();
        readonly System.Windows.Shapes.Path glyph = new System.Windows.Shapes.Path();
        readonly TextBlock title = new TextBlock(), pct = new TextBlock();
        readonly Border track = new Border(), fill = new Border();
        readonly Grid barRow = new Grid();
        readonly DispatcherTimer hide = new DispatcherTimer();

        public Osd()
        {
            win.WindowStyle = WindowStyle.None;
            win.AllowsTransparency = true;
            win.Background = Brushes.Transparent;
            win.ShowInTaskbar = false;
            win.Topmost = true;
            win.ShowActivated = false;
            win.ResizeMode = ResizeMode.NoResize;
            win.SizeToContent = SizeToContent.WidthAndHeight;
            win.Focusable = false;
            win.SourceInitialized += delegate
            {
                var h = new WindowInteropHelper(win).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x20 | 0x8000000 | 0x8); // tool window, click-through, no activate, topmost
            };
            win.Content = Build();
            hide.Interval = TimeSpan.FromMilliseconds(1400);
            hide.Tick += delegate { hide.Stop(); win.Hide(); };
        }

        public FrameworkElement Build()
        {
            panel.Margin = new Thickness(16);
            panel.CornerRadius = new CornerRadius(16);
            panel.Padding = new Thickness(14, 10, 18, 12);
            panel.Width = 300;
            panel.SetResourceReference(Border.BackgroundProperty, "Bg");
            panel.SetResourceReference(Border.BorderBrushProperty, "Line");
            panel.BorderThickness = new Thickness(1);
            panel.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Direction = 270, Opacity = 0.28 };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            pic.Width = pic.Height = 28;
            pic.VerticalAlignment = VerticalAlignment.Center;
            RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            glyph.Width = glyph.Height = 22;
            glyph.Stretch = Stretch.Uniform;
            glyph.StrokeThickness = 1.8;
            glyph.StrokeLineJoin = PenLineJoin.Round;
            glyph.StrokeStartLineCap = glyph.StrokeEndLineCap = PenLineCap.Round;
            glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
            glyph.VerticalAlignment = VerticalAlignment.Center;
            glyph.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Children.Add(pic);
            grid.Children.Add(glyph);

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(stack, 1);
            title.FontSize = 13.5;
            title.FontWeight = FontWeights.SemiBold;
            title.TextWrapping = TextWrapping.Wrap;
            title.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            stack.Children.Add(title);

            barRow.Margin = new Thickness(0, 7, 0, 0);
            barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            track.Height = 6;
            track.CornerRadius = new CornerRadius(3);
            track.SetResourceReference(Border.BackgroundProperty, "Rail");
            fill.Height = 6;
            fill.CornerRadius = new CornerRadius(3);
            fill.HorizontalAlignment = HorizontalAlignment.Left;
            fill.SetResourceReference(Border.BackgroundProperty, "Accent");
            var bar = new Grid { VerticalAlignment = VerticalAlignment.Center };
            bar.Children.Add(track);
            bar.Children.Add(fill);
            barRow.Children.Add(bar);
            pct.FontSize = 13;
            pct.TextAlignment = TextAlignment.Right;
            pct.SetResourceReference(TextBlock.ForegroundProperty, "Ink2");
            Grid.SetColumn(pct, 1);
            barRow.Children.Add(pct);
            stack.Children.Add(barRow);
            grid.Children.Add(stack);
            panel.Child = grid;
            var root = new Grid();
            root.Children.Add(panel);
            TextElement.SetFontFamily(root, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            return root;
        }

        // level < 0: no bar (a message only).
        public void Show(ImageSource icon, Geometry kind, string text, double level, bool muted = false)
        {
            Fill(icon, kind, text, level, muted);
            if (!win.IsVisible) { win.Opacity = 1; win.Show(); }
            win.UpdateLayout();
            var src = PresentationSource.FromVisual(win);
            var wa = WF.Screen.FromPoint(WF.Cursor.Position).WorkingArea;
            if (src != null && src.CompositionTarget != null)
            {
                var m = src.CompositionTarget.TransformFromDevice;
                Point tl = m.Transform(new Point(wa.Left, wa.Top)), br = m.Transform(new Point(wa.Right, wa.Bottom));
                win.Left = tl.X + (br.X - tl.X - win.ActualWidth) / 2;
                win.Top = br.Y - win.ActualHeight - 48;
            }
            hide.Stop();
            hide.Start();
        }

        public void Fill(ImageSource icon, Geometry kind, string text, double level, bool muted)
        {
            pic.Source = icon;
            pic.Visibility = icon != null ? Visibility.Visible : Visibility.Collapsed;
            glyph.Data = kind ?? Glyphs.Speaker2;
            glyph.Visibility = icon == null ? Visibility.Visible : Visibility.Collapsed;
            title.Text = text;
            barRow.Visibility = level < 0 ? Visibility.Collapsed : Visibility.Visible;
            pct.Text = muted ? "Muted" : Math.Round(Math.Max(0, level)).ToString(CultureInfo.InvariantCulture);
            pct.Width = muted ? 50 : double.NaN;
            fill.Width = Math.Max(6, 196 * Math.Max(0, Math.Min(100, level)) / 100.0);
            fill.Visibility = muted || level <= 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        // For the self-test.
        public FrameworkElement TakeContent() { var c = (FrameworkElement)win.Content; win.Content = null; return c; }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }

    // ======================================================================
    // Self-test (CI): draws the panel with sample data and tries the audio parts
    // ======================================================================

    // ======================================================================
    // Legibility check for the self-test. After a picture is drawn, every piece of text in it is checked against
    // what is really behind it in that picture (the pixels, so cards, gradients, images and wash all count), in
    // whatever theme it was drawn in. Text that doesn't stand out enough is listed and fails the test. This is what
    // catches text that keeps one colour while the theme changes (dark text on the dark theme, and so on).
    // The bar is the usual one for screens (WCAG AA): 4.5 to 1 for text, 3 to 1 for large text and icons.
    // The same helper is in the tray app and in Sound Mixer.
    // ======================================================================
    // ======================================================================
    // Text that doesn't fit: a word broken across lines because its box is narrower than the word, a one-line label
    // cut off, or text cut off at its sides by whatever holds it. The same check is in the tray app (as Fit).
    // ======================================================================
    static class TextFit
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
            // Only the part that shows: a row scrolled partly out of a list is cut off there, and what is drawn
            // where its hidden part would be is not what's behind it. Text mostly out of view is not judged.
            double fullHeight = r.Height;
            for (var p = VisualTreeHelper.GetParent(tb) as UIElement; p != null && p != root; p = VisualTreeHelper.GetParent(p) as UIElement)
            {
                if (!(p is ScrollContentPresenter) && !p.ClipToBounds) continue;
                Rect clip;
                try { clip = p.TransformToAncestor(root).TransformBounds(new Rect(p.RenderSize)); }
                catch { continue; }
                r.Intersect(clip);
                if (r.IsEmpty || r.Height < fullHeight * 0.6) return;
            }
            // A panel shrunk to fit a scaled-up screen (Mixer.Fit) is drawn through its layout transform.
            var shrink = root.LayoutTransform;
            if (shrink != null && !shrink.Value.IsIdentity) r = shrink.TransformBounds(r);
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

        // A stand-in for a device's volume control: keeps a level, and calls the listener the way Windows does,
        // through its COM pointer from a thread of its own.
        class FakeEndpoint : IAudioEndpointVolume
        {
            public float Level;
            public IntPtr Notify = IntPtr.Zero;
            public int Registered;

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            delegate int OnNotifyFn(IntPtr self, IntPtr data);

            public int RegisterControlChangeNotify(IntPtr notify) { Marshal.AddRef(notify); Notify = notify; Registered++; return 0; }
            public int UnregisterControlChangeNotify(IntPtr notify)
            {
                if (notify == IntPtr.Zero || notify != Notify) return unchecked((int)0x80070490);
                Marshal.Release(notify); Notify = IntPtr.Zero; Registered--; return 0;
            }
            public int GetChannelCount(out int count) { count = 1; return 0; }
            public int SetMasterVolumeLevel(float levelDb, ref Guid context) { return 0; }
            public int SetMasterVolumeLevelScalar(float level, ref Guid context) { Level = level; return 0; }
            public int GetMasterVolumeLevel(out float levelDb) { levelDb = 0; return 0; }
            public int GetMasterVolumeLevelScalar(out float level) { level = Level; return 0; }
            public int SetChannelVolumeLevel(int channel, float levelDb, ref Guid context) { return 0; }
            public int SetChannelVolumeLevelScalar(int channel, float level, ref Guid context) { return 0; }
            public int GetChannelVolumeLevel(int channel, out float levelDb) { levelDb = 0; return 0; }
            public int GetChannelVolumeLevelScalar(int channel, out float level) { level = Level; return 0; }
            public int SetMute(bool mute, ref Guid context) { return 0; }
            public int GetMute(out bool mute) { mute = false; return 0; }

            // Another app moved the level: change it, then tell the listener.
            public void Move(float level, Guid context) { Level = level; Call(Notify, level, context); }

            // Calls IAudioEndpointVolumeCallback::OnNotify through the pointer, on a thread of its own, with
            // AUDIO_VOLUME_NOTIFICATION_DATA laid out as Windows lays it out.
            public static int Call(IntPtr callback, float level, Guid context)
            {
                if (callback == IntPtr.Zero) return -1;
                int hr = -1;
                var t = new Thread(delegate()
                {
                    IntPtr data = Marshal.AllocHGlobal(32);
                    try
                    {
                        Marshal.Copy(context.ToByteArray(), 0, data, 16);
                        Marshal.WriteInt32(data, 16, 0);                                                         // bMuted
                        Marshal.WriteInt32(data, 20, BitConverter.ToInt32(BitConverter.GetBytes(level), 0));    // fMasterVolume
                        Marshal.WriteInt32(data, 24, 1);                                                         // nChannels
                        Marshal.WriteInt32(data, 28, BitConverter.ToInt32(BitConverter.GetBytes(level), 0));    // afChannelVolumes[0]
                        IntPtr vtable = Marshal.ReadIntPtr(callback);
                        var fn = (OnNotifyFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtable, 3 * IntPtr.Size), typeof(OnNotifyFn));
                        hr = fn(callback, data);
                    }
                    finally { Marshal.FreeHGlobal(data); }
                });
                t.SetApartmentState(ApartmentState.MTA);
                t.Start();
                t.Join();
                return hr;
            }
        }

        // Lets the window's timers run until done() or the time is up.
        static void Pump(Func<bool> done, int ms)
        {
            var sw = Stopwatch.StartNew();
            while (!done() && sw.ElapsedMilliseconds < ms)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate { frame.Continue = false; }));
                Dispatcher.PushFrame(frame);
                Thread.Sleep(5);
            }
        }

        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();

        // Like Pump, but leaves the message queue empty in between, so WinForms timers (the tooltip's delay,
        // the menu's fade) tick as they do in the app. Pump keeps a message waiting all the time, and Windows
        // only makes timer messages when nothing else is waiting.
        static void Wait(Func<bool> done, int ms)
        {
            var sw = Stopwatch.StartNew();
            if (done()) return;
            var frame = new DispatcherFrame();
            var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(15) };
            t.Tick += delegate { if (done() || sw.ElapsedMilliseconds >= ms) { t.Stop(); frame.Continue = false; } };
            t.Start();
            Dispatcher.PushFrame(frame);
        }

        // A level Windows keeps for an app on one output, standing in for a real stream in MoveCheck.
        class FakeLevel : ISimpleAudioVolume
        {
            public float Level; public bool Muted;
            public int SetMasterVolume(float level, ref Guid context) { Level = level; return 0; }
            public int GetMasterVolume(out float level) { level = Level; return 0; }
            public int SetMute(bool mute, ref Guid context) { Muted = mute; return 0; }
            public int GetMute(out bool mute) { mute = Muted; return 0; }
        }

        // Switching the output: the app's sound moves to the new output as a new stream that Windows starts at an
        // old, muted level. It must get the level the app was playing at, and a silent leftover stream on the
        // other output must not count (up to 1.55 it could, and the sound stayed muted until the slider moved).
        static bool MoveCheck(StringBuilder report)
        {
            bool ok = true;
            foreach (bool remember in new[] { true, false })
            {
                string file = Path.Combine(Path.GetTempPath(), "sm-movecheck-" + Guid.NewGuid().ToString("N") + ".ini");
                var mem = new Memory(file);
                Func<string, string> name = id => id;
                var spk = new FakeLevel { Level = 0.8f };
                var oldHead = new FakeLevel { Level = 0.0f, Muted = true };
                Func<string, string, FakeLevel, bool, SessionInfo> make = (dev, inst, f, active) =>
                    new SessionInfo { Key = "msedge.exe", DeviceId = dev, Instance = inst, Active = active, Simple = f, Volume = f.Level, Muted = f.Muted };
                // Playing on the speakers; a silent leftover stream sits on the headset, muted at 0%.
                for (int i = 0; i < 3; i++)
                    mem.Apply(new List<SessionInfo> { make("speakers", "a", spk, true), make("headset", "b", oldHead, false) }, remember, name);
                // The output switches: the speakers stream goes quiet and a new stream starts on the headset, muted.
                var newHead = new FakeLevel { Level = 0.0f, Muted = true };
                mem.Apply(new List<SessionInfo> { make("speakers", "a", spk, false), make("headset", "b", oldHead, false), make("headset", "c", newHead, true) }, remember, name);
                bool good = Math.Abs(newHead.Level - 0.8f) < 0.01 && !newHead.Muted;
                report.AppendLine("output switch (remember " + (remember ? "on" : "off") + "): new stream got " + Math.Round(newHead.Level * 100) + "%" +
                                  (newHead.Muted ? ", muted" : "") + (good ? "" : "  FAILED: should be 80%, not muted"));
                if (!good) ok = false;
                try { File.Delete(file); } catch { }
            }
            return ok;
        }

        // Hide from list: a right-click on a microphone row, the microphone's name and the output's name each reach
        // the right menu, and hidden microphones leave the list but the one in use never does.
        static bool HideDeviceCheck(MixerVm vm, FrameworkElement root, StringBuilder report)
        {
            var fails = new List<string>();
            var all = new List<DependencyObject>();
            var stack = new Stack<DependencyObject>(); stack.Push(root);
            while (stack.Count > 0)
            {
                var d = stack.Pop(); all.Add(d);
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) stack.Push(VisualTreeHelper.GetChild(d, i));
            }
            FrameworkElement row;
            // The deepest thing inside a named element or a row is what the pointer would be over.
            Func<Func<DependencyObject, bool>, DependencyObject> leafIn = delegate(Func<DependencyObject, bool> inside)
            {
                return all.LastOrDefault(d => d is TextBlock && inside(d));
            };
            Func<string, Func<DependencyObject, bool>> under = name => d =>
            {
                for (var up = d; up != null; up = VisualTreeHelper.GetParent(up)) { var fe = up as FrameworkElement; if (fe != null && fe.Name == name) return true; }
                return false;
            };
            foreach (var name in new[] { "OutputHeader", "MicHeader" })
            {
                var leaf = leafIn(under(name));
                if (leaf == null) { fails.Add(name + " not found in the panel"); continue; }
                string got = Mixer.DeviceTarget(leaf, root, out row);
                if (got != name) fails.Add("a right-click on " + name + " reached " + (got ?? "nothing"));
            }
            var spare = vm.Mic.Inputs.FirstOrDefault(r => !r.Selected);
            if (spare == null) fails.Add("the sample has no second microphone");
            else
            {
                var leaf = all.LastOrDefault(d => d is TextBlock && ((TextBlock)d).DataContext == spare);
                if (leaf == null) fails.Add("the second microphone's row isn't in the open list");
                else
                {
                    string got = Mixer.DeviceTarget(leaf, root, out row);
                    if (got != null || row == null || row.DataContext != spare) fails.Add("a right-click on a microphone row didn't reach that microphone");
                }
            }
            var mics = new List<DeviceInfo> {
                new DeviceInfo { Id = "{mic-1}", Name = "Microphone (A)", IsDefault = true },
                new DeviceInfo { Id = "{mic-2}", Name = "Microphone (B)" },
                new DeviceInfo { Id = "{mic-3}", Name = "Microphone (C)" } };
            var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "{mic-1}", "{MIC-2}" };
            var shown = Mixer.VisibleInputs(mics, hidden).Select(d => d.Id).ToArray();
            if (string.Join(",", shown) != "{mic-1},{mic-3}") fails.Add("hidden microphones: the list kept " + string.Join(",", shown) + " (wanted the one in use and C)");
            foreach (var f in fails) report.AppendLine("FAILED: hide from list: " + f);
            if (fails.Count == 0) report.AppendLine("hide from list: right-clicks reach the output name, the microphone name and a microphone row; hidden microphones leave the list but the one in use stays, OK");
            return fails.Count == 0;
        }

        // A right-click menu opened from the mixer stays open while the pointer rests on an item and its tooltip
        // shows, the tooltip stays too, and the mixer keeps the focus. (Up to 1.45 showing the tooltip took the
        // focus, so WinForms' menu code saw another window become active, closed the menu, and the mixer hid.)
        // Done with the taskbar in light and in dark mode; menu-tooltip-light.png / -dark.png show how it looks.
        static bool MenuTipCheck(string outDir, StringBuilder report)
        {
            var fails = new List<string>();
            bool lookDark = Look.Dark; Color lookAccent = Look.Accent;
            const string themes = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            object before = null;
            try { using (var k = Registry.CurrentUser.OpenSubKey(themes)) before = k == null ? null : k.GetValue("SystemUsesLightTheme"); } catch { }
            try
            {
                foreach (bool dark in new[] { false, true })
                {
                    string mode = dark ? "dark" : "light";
                    try { using (var k = Registry.CurrentUser.CreateSubKey(themes)) k.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord); } catch { }
                    // The menu wears the app's own mode and wash (ModernMenuRenderer.Wash), so switch the app too.
                    Look.Apply(dark, Color.FromRgb(0x3B, 0x6C, 0xF6));
                    var w = new Window
                    {
                        Width = 360, Height = 260, Left = 40, Top = 40, WindowStartupLocation = WindowStartupLocation.Manual,
                        ShowActivated = true, Title = "Sound Mixer menu test", Background = new SolidColorBrush(dark ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xF3, 0xF3, 0xF3))
                    };
                    WF.ContextMenuStrip m = null;
                    try
                    {
                        w.Show();
                        w.Activate();
                        Wait(delegate { return w.IsActive; }, 3000);
                        var hwnd = new WindowInteropHelper(w).Handle;
                        if (!w.IsActive) { fails.Add(mode + ": the test window never became active"); continue; }
                        m = new WF.ContextMenuStrip();
                        var item = new WF.ToolStripMenuItem("Hide from mixer") { Tag = "", ToolTipText = "It keeps playing at its volume. Bring it back from this menu or the toolkit's Sound Mixer page." };
                        m.Items.Add(item);
                        m.Items.Add(new WF.ToolStripSeparator());
                        m.Items.Add(new WF.ToolStripMenuItem("Show Steam") { Tag = "" });
                        ModernMenuRenderer.Style(m, true);
                        var log = new List<string>();
                        var clock = Stopwatch.StartNew();
                        m.Opened += delegate { log.Add("opened " + clock.ElapsedMilliseconds); };
                        m.Closing += delegate(object s2, WF.ToolStripDropDownClosingEventArgs e2) { log.Add("closing " + e2.CloseReason + " " + clock.ElapsedMilliseconds); };
                        m.Closed += delegate { log.Add("closed " + clock.ElapsedMilliseconds); };
                        item.MouseEnter += delegate { log.Add("hover " + clock.ElapsedMilliseconds); };
                        var at = w.PointToScreen(new Point(40, 90));
                        SetCursorPos((int)at.X, (int)at.Y);
                        Wait(delegate { return false; }, 150);
                        ModernMenuRenderer.ShowAt(m, new SD.Point((int)at.X, (int)at.Y));
                        Wait(delegate { return false; }, 400); // the opening fade
                        var r = m.RectangleToScreen(item.Bounds);
                        SetCursorPos(r.Left + r.Width / 2, r.Top + r.Height / 2);
                        Wait(delegate { return item.Selected; }, 600);
                        if (!item.Selected && m.Visible)
                        {
                            // The test machine doesn't always pass a moved pointer on as a hover: do what a hover does.
                            report.AppendLine("menu tooltip " + mode + ": hover not seen, selecting the item directly");
                            item.Select();
                            ModernMenuRenderer.TestHover(item);
                        }
                        Wait(delegate { return ModernMenuRenderer.TipShowing || !m.Visible; }, 2500);
                        if (!ModernMenuRenderer.TipShowing) fails.Add(mode + ": the tooltip never showed" + (m.Visible ? "" : " (the menu had closed)") + "; " + (ModernMenuRenderer.TipNote ?? "no note") + "; " + string.Join(", ", log.ToArray()));
                        // Then rest there a while, as a person reading the tooltip would.
                        Wait(delegate { return !m.Visible || !ModernMenuRenderer.TipShowing; }, 2500);
                        if (!m.Visible) fails.Add(mode + ": the menu closed by itself while the pointer rested on an item; " + string.Join(", ", log.ToArray()));
                        else if (!ModernMenuRenderer.TipShowing) fails.Add(mode + ": the tooltip went away while the pointer rested on its item");
                        if (GetActiveWindow() != hwnd) fails.Add(mode + ": the mixer lost the focus to the menu or its tooltip");
                        if (m.Visible)
                        {
                            try
                            {
                                var shot = SD.Rectangle.Union(r, m.Bounds);
                                shot.Inflate(60, 60);
                                using (var bmp = new SD.Bitmap(shot.Width, shot.Height))
                                {
                                    using (var g = SD.Graphics.FromImage(bmp)) g.CopyFromScreen(shot.Location, SD.Point.Empty, shot.Size);
                                    bmp.Save(Path.Combine(outDir, "menu-tooltip-" + mode + ".png"), SD.Imaging.ImageFormat.Png);
                                }
                            }
                            catch (Exception ex) { report.AppendLine("menu tooltip " + mode + ": no picture (" + ex.Message + ")"); }
                        }
                    }
                    finally
                    {
                        if (m != null) { m.Close(); Wait(delegate { return !m.Visible; }, 1000); m.Dispose(); }
                        SetCursorPos(1, 1);
                        w.Close();
                        Wait(delegate { return false; }, 100);
                    }
                }
            }
            catch (Exception ex) { fails.Add("crashed: " + ex.Message); }
            finally
            {
                Look.Apply(lookDark, lookAccent);
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(themes))
                    {
                        if (before == null) k.DeleteValue("SystemUsesLightTheme", false);
                        else k.SetValue("SystemUsesLightTheme", before, RegistryValueKind.DWord);
                    }
                }
                catch { }
            }
            foreach (var f in fails) report.AppendLine("menu tooltip: " + f);
            report.AppendLine("menu stays open under its tooltip " + (fails.Count == 0 ? "OK" : "FAILED"));
            return fails.Count == 0;
        }

        // The microphone test: what it hears is judged right, a microphone that isn't there gets an answer, and no
        // result changes the height of the options box or loses part of its text.
        static bool MicTestCheck(Mixer mixer, string outDir, StringBuilder report)
        {
            var fails = new List<string>();
            var mic = mixer.Vm.Mic;
            bool wasOpen = mic.ShowOptions, dark = Look.Dark, had = mixer.Vm.ShowMic;
            var accent = Look.Accent;
            try
            {
                if (MicTest.Judge(0, 0) != MicVerdict.Silent) fails.Add("zeros weren't called silent");
                if (MicTest.Judge(0.9, 1) != MicVerdict.Faint) fails.Add("one click counted as a voice");
                if (MicTest.Judge(0.004, 0) != MicVerdict.Faint) fails.Add("a faint sound wasn't called quiet");
                if (MicTest.Judge(0.2, 5) != MicVerdict.Works) fails.Add("a voice wasn't heard");
                if (Math.Abs(MicTest.Loudest(BitConverter.GetBytes(-0.5f), 4, 32, true) - 0.5) > 0.001) fails.Add("float sound read wrong");
                if (Math.Abs(MicTest.Loudest(BitConverter.GetBytes((short)-16384), 2, 16, false) - 0.5) > 0.001) fails.Add("16-bit sound read wrong");
                if (Math.Abs(MicTest.Loudest(new byte[] { 0, 0, 0xC0 }, 3, 24, false) - 0.5) > 0.001) fails.Add("24-bit sound read wrong");

                // Playing it back: 3-channel float sound become a WAV Windows takes, right values and length.
                var raw = new MemoryStream();
                for (int f = 0; f < 4800; f++) foreach (float x in new[] { 0.5f, -2f, 0.1f }) raw.Write(BitConverter.GetBytes(x), 0, 4);
                var pcm = new MemoryStream();
                MicTest.Keep(pcm, raw.ToArray(), 4800, 12, 32, true, 3);
                MicTest.Keep(pcm, null, 4800, 12, 32, true, 3);
                var wav = MicTest.Wav(pcm.ToArray(), (int)pcm.Length, 2, 48000);
                if (wav.Length != 44 + 9600 * 4 || Math.Abs(BitConverter.ToInt16(wav, 44) - 16383) > 1 || BitConverter.ToInt16(wav, 46) != -32768 || BitConverter.ToInt16(wav, wav.Length - 2) != 0) fails.Add("the recording was kept wrong");
                if (Math.Abs(MicTest.WavMs(wav) - 200) > 0.1) fails.Add("the recording's length is wrong");
                new System.Media.SoundPlayer(new MemoryStream(wav)).Load();

                // The play button plays to the end by itself, a second click stops it, and closing the options forgets it.
                var silent = OutputWake.OutputSilent;
                try
                {
                    mic.EnsureTick();
                    OutputWake.OutputSilent = () => true;
                    mic.ShowTest(false, MicVerdict.Works, wav);
                    mic.TogglePlay.Execute(null);
                    if (mic.Playing || !mic.TestDetail.Contains("muted")) fails.Add("playing to a muted output didn't say so");
                    OutputWake.OutputSilent = () => false;
                    mic.TogglePlay.Execute(null);
                    if (!mic.Playing) fails.Add("the recording didn't play");
                    Wait(delegate { return !mic.Playing; }, 6000);
                    if (mic.Playing || !mic.CanPlay || !mic.TestGood) fails.Add("playing back didn't end on its own");
                    mic.TogglePlay.Execute(null); mic.TogglePlay.Execute(null);
                    if (mic.Playing) fails.Add("a second click didn't stop playing");
                    mic.TogglePlay.Execute(null);
                    mic.StopTest();
                    if (mic.Playing || mic.CanPlay) fails.Add("the recording outlived the test");
                }
                finally { OutputWake.OutputSilent = silent; }

                var gone = new MicTest("{0.0.1.00000000}.{00000000-0000-0000-0000-000000000000}");
                Pump(() => gone.Result != MicVerdict.None, 7000);
                if (gone.Result != MicVerdict.Gone) fails.Add("a missing microphone gave " + gone.Result);

                string id = Audio.DefaultId(Audio.Capture);
                if (id.Length == 0) report.AppendLine("microphone test: no microphone on this PC, listening skipped");
                else
                {
                    var real = new MicTest(id);
                    Pump(() => real.Result != MicVerdict.None, 9000);
                    report.AppendLine("microphone test on this PC's microphone: " + real.Result);
                    if (real.Result == MicVerdict.None) fails.Add("a real test never ended");
                }

                mixer.Vm.SetMic(true, true);    // the PC running this may have no microphone, which hides the row
                foreach (bool d in new[] { false, true })
                {
                    Look.Apply(d, accent);
                    mic.ShowOptions = false;
                    var root = Detach(mixer.BuildPanel());
                    Settle();
                    root.Measure(new Size(W, double.PositiveInfinity));
                    double closed = root.DesiredSize.Height;
                    mic.ShowOptions = true;
                    double idle = 0;
                    foreach (MicVerdict v in Enum.GetValues(typeof(MicVerdict)))
                        for (int on = 0; on < (v == MicVerdict.None || v == MicVerdict.Works ? 2 : 1); on++)
                        {
                            bool heard = v == MicVerdict.Works || v == MicVerdict.Faint;
                            mic.ShowTest(on == 1 && !heard, v, heard ? wav : null, on == 1 && heard);
                            if (on == 1) mic.TestScale.ScaleX = 0.6;
                            Settle();
                            root.Measure(new Size(W, double.PositiveInfinity));
                            root.Arrange(new Rect(0, 0, W, root.DesiredSize.Height));
                            root.UpdateLayout();
                            if (idle == 0) { idle = root.DesiredSize.Height; if (idle < closed + 100) fails.Add("the options box wasn't drawn"); }
                            else if (Math.Abs(root.DesiredSize.Height - idle) > 0.5) fails.Add((on == 1 ? "listening" : v.ToString()) + ": the box changed height by " + (root.DesiredSize.Height - idle).ToString("0.0"));
                            string shot = on == 1 ? (heard ? "playing" : "listening") : v == MicVerdict.Works ? "works" : v == MicVerdict.Silent ? "silent" : v == MicVerdict.None ? "idle" : null;
                            if (shot != null) Save(root, W, Path.Combine(outDir, "mic-test-" + shot + (d ? "-dark" : "") + ".png"), report);
                        }
                    mic.ShowOptions = false;
                    if (mic.Testing || mic.TestGood || mic.TestBad) fails.Add("closing the options didn't clear the test");
                }
            }
            catch (Exception ex) { fails.Add(ex.GetType().Name + ": " + ex.Message); }
            finally { mic.StopTest(); mic.ShowOptions = wasOpen; mixer.Vm.SetMic(true, had); Look.Apply(dark, accent); }
            report.AppendLine("microphone test: " + (fails.Count == 0 ? "ok" : "FAILED: " + string.Join("; ", fails.ToArray())));
            return fails.Count == 0;
        }

        static bool ListenerCheck(Mixer mixer, string outDir, StringBuilder report)
        {
            var fails = new List<string>();
            string history = Path.Combine(outDir, "mic-changes-test.txt");
            MicGuard guard = null;
            try
            {
                // 1. Windows can get a COM pointer for the listener (this is what failed from 1.26 to 1.43), and a
                //    call through it arrives with the right level and context.
                var watch = new VolumeWatch();
                Guid gotCtx = Guid.Empty; float gotLevel = -1; int calls = 0;
                watch.Changed = delegate(Guid c, float v) { gotCtx = c; gotLevel = v; calls++; };
                IntPtr ptr = IntPtr.Zero;
                try { ptr = Marshal.GetComInterfaceForObject(watch, typeof(IAudioEndpointVolumeCallback)); }
                catch (Exception ex) { fails.Add("no COM pointer for the listener: " + ex.Message); }
                if (ptr != IntPtr.Zero)
                {
                    Guid ctx = Guid.NewGuid();
                    int hr = FakeEndpoint.Call(ptr, 0.37f, ctx);
                    if (hr != 0 || calls != 1 || gotCtx != ctx || Math.Abs(gotLevel - 0.37f) > 0.0001f)
                        fails.Add("a change note came through wrong (hr " + hr + ", " + calls + " calls, level " + gotLevel + ")");
                    Marshal.Release(ptr);
                }

                // 2. The mic lock, on a stand-in microphone: a change from another app is noticed through the listener
                //    alone (nothing checks the level by hand here), written down, and put back within about a second.
                //    Sound Mixer's own changes are neither written down nor fought.
                try { File.Delete(history); } catch { }
                var fake = new FakeEndpoint { Level = 0.6f };
                LevelWriter.Test = delegate(string id, double v) { if (id == "test-mic") fake.Move((float)v, Audio.Context); };
                guard = new MicGuard(mixer, history);
                guard.Configure(new Settings { MicLock = true, MicLockLevel = 60, MicLockDevice = "test-mic", MicLog = true });
                guard.Attach("test-mic", fake, "Test microphone (USB Audio)", 0.6f);
                if (!guard.Listening || fake.Registered != 1) fails.Add("mic lock: not listening to the microphone");
                else
                {
                    var sw = Stopwatch.StartNew();
                    fake.Move(0.2f, Guid.Empty);
                    Pump(() => Math.Abs(fake.Level - 0.6f) < 0.001f, 4000);
                    long back = sw.ElapsedMilliseconds;
                    report.AppendLine("mic lock: another app set 20%, back at " + Math.Round(fake.Level * 100) + "% after " + back + " ms");
                    if (Math.Abs(fake.Level - 0.6f) > 0.001f) fails.Add("mic lock: level not put back (" + Math.Round(fake.Level * 100) + "%)");
                    else if (back > 2000) fails.Add("mic lock: put back too slowly (" + back + " ms)");
                    var last = guard.Entries.Count > 0 ? guard.Entries[guard.Entries.Count - 1] : null;
                    if (last == null || last.From != 60 || last.To != 20 || !last.Blocked) fails.Add("mic lock: the change wasn't written down as blocked");

                    int before = guard.Entries.Count;
                    Pump(() => false, 300);                          // let the glide's own notes settle
                    fake.Move(0.5f, Audio.Context);
                    Pump(() => false, 1200);
                    if (Math.Abs(fake.Level - 0.5f) > 0.001f) fails.Add("mic lock: fought Sound Mixer's own change");
                    if (guard.Entries.Count != before) fails.Add("mic lock: wrote down Sound Mixer's own change");
                }
                guard.Dispose();
                guard = null;
                if (fake.Registered != 0 || fake.Notify != IntPtr.Zero) fails.Add("mic lock: still listening after it stopped");
            }
            catch (Exception ex) { fails.Add(ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                LevelWriter.Test = null;
                if (guard != null) { try { guard.Dispose(); } catch { } }
                try { File.Delete(history); } catch { }
            }
            report.AppendLine("level change listener + mic lock: " + (fails.Count == 0 ? "ok" : "FAILED: " + string.Join("; ", fails.ToArray())));

            // 3. A real output, when this PC has one: Windows calls the listener when its level moves.
            try
            {
                var d = Audio.Default(Audio.Render);
                if (d == null || d.Endpoint == null) report.AppendLine("real output listener: no speakers on this PC, skipped");
                else
                {
                    Audio.Release(d.Meter);
                    var watch = new VolumeWatch();
                    var heard = new ManualResetEvent(false);
                    watch.Changed = delegate(Guid c, float v) { heard.Set(); };
                    IntPtr ptr = Marshal.GetComInterfaceForObject(watch, typeof(IAudioEndpointVolumeCallback));
                    int hr = d.Endpoint.RegisterControlChangeNotify(ptr);
                    if (hr != 0) { report.AppendLine("real output listener: Windows said 0x" + hr.ToString("X8")); fails.Add("real output: couldn't register"); }
                    else
                    {
                        float v0; d.Endpoint.GetMasterVolumeLevelScalar(out v0);
                        Guid g = Guid.NewGuid();
                        d.Endpoint.SetMasterVolumeLevelScalar(v0 > 0.5f ? v0 - 0.02f : v0 + 0.02f, ref g);
                        bool ok = heard.WaitOne(2000);
                        d.Endpoint.SetMasterVolumeLevelScalar(v0, ref g);
                        d.Endpoint.UnregisterControlChangeNotify(ptr);
                        report.AppendLine("real output listener: " + (ok ? "Windows called it" : "registered, but no call within 2 s (is Windows Audio running?)"));
                    }
                    Marshal.Release(ptr);
                    Audio.Release(d.Endpoint);
                }
            }
            catch (Exception ex) { report.AppendLine("real output listener: " + ex.Message); fails.Add("real output: " + ex.Message); }
            return fails.Count == 0;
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

                Tips.Defaults();
                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Stall.Start(outDir);
                Look.Apply(false, Color.FromRgb(0x3B, 0x6C, 0xF6));

                var mixer = new Mixer();
                var vm = mixer.Vm;
                Sample(mixer);
                vm.Media.Sample();
                mixer.LabelOutputs();
                Look.HeroSpan(0.72, false);
                var root = Detach(mixer.BuildPanel());
                Save(root, W, Path.Combine(outDir, "mixer.png"), report);

                // The media card with its hover glow, as if the pointer were on its left half.
                mixer.Glow.Configure(true, "Shift", "", 100, 100);
                mixer.Glow.ShowStill(new Point(90, 40));
                Save(root, W, Path.Combine(outDir, "mixer-media-glow.png"), report);
                mixer.Glow.Reset();

                // The carousel: three players, the one in the middle full width with a pill on each side; a swipe
                // (a tilt of the wheel here) moves to the next; dragging the bar seeks.
                if (!CarouselCheck(mixer, root, outDir, report)) rc = 1;

                // Hidden outputs: device ids (braces, dots, #) survive the settings line.
                {
                    string oid = "{0.0.0.00000000}.{a1b2c3d4-0000-4000-8000-000000000001}";
                    var back = Settings.ParseHidden(Settings.JoinHidden(new List<string[]> { new[] { oid, "Speakers (Steam Streaming Speakers)", "" } }));
                    bool hidOk = back.Count == 1 && back[0][0] == oid && back[0][1] == "Speakers (Steam Streaming Speakers)";
                    report.AppendLine(hidOk ? "hidden outputs: saved and read back, OK" : "FAILED: hidden outputs: a device id didn't survive settings.ini");
                    if (!hidOk) rc = 1;
                }

                // Play/pause must change the icon once and hold it, whatever order Windows' reports arrive in (Max, 1.67:
                // the button blinked between play and pause before settling). Late and out-of-order reports are fed in.
                {
                    var phPf = new List<string>();
                    var phT0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
                    Func<double, DateTime> phAt = phSec => phT0.AddSeconds(phSec);
                    var phH = new CardVm.PlayHold { Want = true, Until = phAt(0) + CardVm.PlayHoldFor };
                    if (!CardVm.Settle(phH, false, phAt(0.05))) phPf.Add("old 'paused' right after pressing play flipped it back");
                    if (!CardVm.Settle(phH, false, phAt(0.6))) phPf.Add("late 'paused' flipped it back");
                    if (!CardVm.Settle(phH, true, phAt(0.9))) phPf.Add("'playing' not shown");
                    if (!CardVm.Settle(phH, false, phAt(1.4))) phPf.Add("out-of-order 'paused' just after 'playing' flipped it back");
                    if (CardVm.Settle(phH, false, phAt(2.5))) phPf.Add("a player that really paused again was ignored");
                    var phH2 = new CardVm.PlayHold { Want = false, Until = phAt(10) + CardVm.PlayHoldFor };
                    if (CardVm.Settle(phH2, true, phAt(13))) phPf.Add("old 'playing' after pressing pause flipped it back");
                    if (!CardVm.Settle(phH2, true, phAt(10) + CardVm.PlayHoldFor + TimeSpan.FromSeconds(0.1))) phPf.Add("a player that never paused still showed paused after the hold");
                    if (CardVm.Settle(null, true, phAt(20)) != true || CardVm.Settle(null, false, phAt(20)) != false) phPf.Add("no press: reports not shown as they are");

                    // The whole card: press, then the background thread's lists (stale, stale, real, stale) arrive.
                    var phMvm = new MediaVm();
                    var phSent = new List<string>();
                    phMvm.Send = (phMi, phW) => phSent.Add(phW + ":" + phMi.Playing);
                    Func<bool, MediaItem> phRep = phOn => new MediaItem { Id = "selftest.player", AppName = "Player", Title = "Song", Playing = phOn, CanToggle = true };
                    phMvm.Load(new List<MediaItem> { phRep(false) });
                    var phPc = phMvm.Cards.FirstOrDefault();
                    if (phPc == null) phPf.Add("card not made");
                    else
                    {
                        var phShown = new List<bool>();
                        phPc.PropertyChanged += (phO, phE) => { if ((phE.PropertyName == null || phE.PropertyName == "PlayGlyph") && (phShown.Count == 0 || phShown[phShown.Count - 1] != phPc.Playing)) phShown.Add(phPc.Playing); };
                        phPc.Toggle.Execute(null);
                        foreach (bool phIs in new[] { false, false, true, false, true }) phMvm.Load(new List<MediaItem> { phRep(phIs) });
                        if (phShown.Count != 1 || !phShown[0]) phPf.Add("card icon changed " + phShown.Count + " times (" + string.Join(",", phShown.Select(phB => phB ? "play" : "pause").ToArray()) + "), wanted once to playing");
                        if (phSent.Count != 1 || phSent[0] != "toggle:True") phPf.Add("press sent " + string.Join(",", phSent.ToArray()) + ", wanted toggle asking to play");
                        phShown.Clear();
                        phPc.Toggle.Execute(null);
                        foreach (bool phIs in new[] { true, true, false, true }) phMvm.Load(new List<MediaItem> { phRep(phIs) });
                        if (phShown.Count != 1 || phShown[0]) phPf.Add("pause: card icon changed " + phShown.Count + " times, wanted once to paused");
                    }

                    // A player that ignores the press (a page the browser put to sleep): Windows says the same "paused"
                    // all along, and the card must still go back to paused, both when the play check gives up and when
                    // the hold just runs out (Max, 1.79: the card kept saying playing with no sound).
                    foreach (bool phGives in new[] { true, false })
                    {
                        const string phPid = "selftest.asleep", phSig = "asleep, paused";
                        Func<MediaItem> phAsleep = () => new MediaItem { Id = phPid, Process = "msedge", AppName = "Player", Title = "Song", Playing = false, CanToggle = true };
                        var phAvm = new MediaVm();
                        phAvm.Send = (phMi, phW) => NowPlaying.Command(phMi.Id, phW, phMi.Playing);
                        phAvm.Load(new List<MediaItem> { phAsleep() });
                        NowPlaying.Tell(phSig, DateTime.UtcNow);
                        var phCard = phAvm.Cards[0];
                        phCard.Toggle.Execute(null);
                        if (!phCard.Playing) phPf.Add("a press on a sleeping player didn't show at once");
                        if (NowPlaying.Tell(phSig, DateTime.UtcNow)) phPf.Add("an unchanged report was sent before the play check was done");
                        if (phGives) NowPlaying.GiveUp(phPid, NowPlaying.Presses(phPid));
                        else Thread.Sleep(CardVm.PlayHoldFor + TimeSpan.FromMilliseconds(400));
                        if (NowPlaying.Tell(phSig, DateTime.UtcNow)) phAvm.Load(new List<MediaItem> { phAsleep() });
                        if (phGives && CardVm.AsleepText("msedge").Length == 0 || CardVm.AsleepText("Spotify").Length > 0) phPf.Add("the asleep note is for browsers only");
                        if (phCard.Asleep != phGives) phPf.Add("the asleep note " + (phGives ? "didn't show" : "showed without a play that was given up on"));
                        if (phCard.Playing) phPf.Add("the card kept saying playing for a player that never started (" + (phGives ? "play check gave up" : "hold ran out") + ")");
                        phCard.Toggle.Execute(null);
                        if (phCard.Asleep) phPf.Add("the asleep note stayed after a new press");
                        if (NowPlaying.GaveUp(phPid)) phPf.Add("a new press was still taken for the one given up on");
                    }
                    report.AppendLine(phPf.Count == 0 ? "play/pause holds: icon changes once with late and out-of-order reports, and goes back to paused if the player never starts, OK"
                                                    : "FAILED: play/pause holds: " + string.Join("; ", phPf.ToArray()));
                    if (phPf.Count > 0) rc = 1;
                }

                // Play, pause, play, pause in quick succession: only the last press may still act. A play check from an
                // earlier press waking the player's window would close the mixer (Max, 1.54).
                {
                    string pid = "selftest.fast-toggle";
                    var gens = new List<int>();
                    for (int k = 0; k < 6; k++) gens.Add(NowPlaying.Pressed(pid));
                    bool fastOk = NowPlaying.StillWanted(pid, gens[5]);
                    for (int k = 0; k < 5; k++) if (NowPlaying.StillWanted(pid, gens[k])) fastOk = false;
                    report.AppendLine(fastOk ? "fast play/pause: only the last of 6 quick presses may check or wake its player, OK"
                                             : "FAILED: fast play/pause: an earlier press could still wake its player (and close the mixer)");
                    if (!fastOk) rc = 1;
                }

                vm.ShowDevices = true;
                vm.Apps[1].Expanded = true;
                Save(root, W, Path.Combine(outDir, "mixer-open.png"), report);
                vm.Apps[1].Expanded = false;
                // Renaming an output: its name turns into a text box, in place.
                vm.Devices[1].BeginRename();
                vm.Devices[1].EditName = "Desk headphones";
                Save(root, W, Path.Combine(outDir, "mixer-rename.png"), report);
                vm.Devices[1].EndRename(false);
                vm.ShowDevices = false;

                // The microphone's options menu, open.
                vm.Mic.ShowOptions = true;
                Save(root, W, Path.Combine(outDir, "mixer-mic-options.png"), report);
                vm.Mic.ShowOptions = false;
                // Two microphones: the list under the microphone's name, open.
                vm.Mic.ShowInputs = true;
                Save(root, W, Path.Combine(outDir, "mixer-mic-inputs.png"), report);
                if (!HideDeviceCheck(vm, root, report)) rc = 1;
                vm.Mic.ShowInputs = false;

                SaveSite(root, Path.Combine(outDir, "site-soundmixer.png"), report);

                // No button keeps a focus ring, border or shade after a mouse press, then hiding and showing the panel
                // (a click on "Windows mixer" opens another app, and the panel hides).
                Stall.Step = "focus ring check";
                var live = mixer.BuildPanel();
                live.WindowStartupLocation = WindowStartupLocation.Manual; live.Left = 16; live.Top = 16;
                if (!FocusRing.SelfTest(live, "Sound Mixer", report, 40, null)) rc = 1;
                live.Close();

                // A right-click menu stays open under its tooltip (Hide from mixer closed by itself up to 1.45).
                Stall.Step = "menu tooltip check";
                if (!MenuTipCheck(outDir, report)) rc = 1;

                if (!MoveCheck(report)) rc = 1;

                // Leanback's 175% scaling makes the screen short. Nothing may be cut off at the top, with the
                // microphone's history and options and the output list open too, in light and dark.
                if (!FitsShort(mixer, outDir, report, "light")) rc = 1;

                // Dark. (A drawn panel only follows a theme change while it's in a window, so draw a new one too.)
                Look.Apply(true, Color.FromRgb(0x7C, 0x5C, 0xFF));
                if (!FitsShort(mixer, outDir, report, "dark")) rc = 1;
                Save(root, W, Path.Combine(outDir, "mixer-dark.png"), report);
                Save(Detach(mixer.BuildPanel()), W, Path.Combine(outDir, "mixer-dark-new.png"), report);

                // The "App colours" sliders, then with the glass background, dark and light.
                // Look-alike app colours are pulled apart: three icons in one blue (3CX, Edge, Steam) end up at least
                // HueGap apart, each within HueReach of its own hue.
                {
                    var st = new[] { 198.0, 204.0, 202.0, 245.0, 14.0 };
                    var sp = Look.SpreadHues(st);
                    for (int i = 0; i < sp.Length; i++)
                    {
                        if (Look.HueDistance(sp[i], st[i]) > Look.HueReach + 0.5) { report.AppendLine("FAIL pill hue " + i + " moved too far: " + st[i] + " -> " + sp[i]); rc = 1; }
                        for (int j = i + 1; j < sp.Length; j++)
                            if (Look.HueDistance(sp[i], sp[j]) < Look.HueGap - 1) { report.AppendLine("FAIL pill hues too close: " + sp[i].ToString("0") + " and " + sp[j].ToString("0")); rc = 1; }
                    }
                    report.AppendLine("pill hue spread: " + string.Join(", ", st.Select((h, i) => h.ToString("0") + "->" + sp[i].ToString("0"))));
                }
                // Row icons are trimmed to what you can see: a 40 px round logo in a 64 px icon comes out 40 px square.
                {
                    var dv = new DrawingVisual();
                    using (var dc = dv.RenderOpen()) dc.DrawEllipse(Brushes.SteelBlue, null, new Point(32, 32), 20, 20);
                    var rtb = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(dv); rtb.Freeze();
                    var t = Look.Trimmed(rtb) as BitmapSource;
                    int side = t == null ? 0 : t.PixelWidth;
                    report.AppendLine("row icon trim: 64 px icon with a 40 px logo -> " + side + " px");
                    if (t == null || side < 38 || side > 43 || t.PixelHeight != side) { report.AppendLine("FAIL row icon trim"); rc = 1; }
                }
                foreach (var a in vm.Apps)
                {
                    report.AppendLine("pill color " + a.Name + ": " + (a.IsSystemSounds ? "graphite" : vm.PillColor(a).ToString()));
                    var ic = Look.IconColor(a.Icon);
                    report.AppendLine("icon color " + a.Name + ": " + (a.Icon == null ? "no icon" : ic.HasValue ? ic.Value.ToString() : "gray, uses the slider color"));
                }
                Look.Shape(null, true, false);
                foreach (var a in vm.Apps) a.RaisePills();   // like the real panel: pills in, so the level shade hides while it is only a sliver
                vm.Output.RaisePills();
                Save(Detach(mixer.BuildPanel()), W, Path.Combine(outDir, "mixer-pills-dark.png"), report);
                Look.Shape(null, true, true);
                Save(Detach(mixer.BuildPanel()), W, Path.Combine(outDir, "mixer-glass-dark.png"), report);
                Look.Apply(false, Color.FromRgb(0x3B, 0x6C, 0xF6));
                Save(Detach(mixer.BuildPanel()), W, Path.Combine(outDir, "mixer-glass.png"), report);
                Look.Shape(null, true, false);
                Save(Detach(mixer.BuildPanel()), W, Path.Combine(outDir, "mixer-pills.png"), report);
                if (!KnobSeam(mixer, outDir, report)) rc = 1;
                if (!LevelEdge(mixer, report)) rc = 1;
                Look.Shape(null, false, false);
                Look.Apply(true, Color.FromRgb(0x7C, 0x5C, 0xFF));

                Look.Apply(false, Color.FromRgb(0x16, 0xA3, 0x7B));
                vm.Apps.Clear();
                vm.AppsChanged();
                vm.Media.Load(new List<MediaItem>());
                Look.HeroSpan(-1, false);
                vm.SetMic(true, false);
                Save(root, W, Path.Combine(outDir, "mixer-empty.png"), report);

                Look.Apply(false, Color.FromRgb(0x3B, 0x6C, 0xF6));
                var osd = new Osd();
                osd.Fill(null, Glyphs.Headphones, "Spotify", 45, false);
                Save(osd.TakeContent(), 332, Path.Combine(outDir, "osd.png"), report);
                var osd2 = new Osd();
                osd2.Fill(null, Glyphs.Screen, "Playing on LG TV", -1, false);
                Save(osd2.TakeContent(), 332, Path.Combine(outDir, "osd-output.png"), report);

                Save(new MicPill().TakeContent(true, "Microphone off"), 220, Path.Combine(outDir, "mic-pill.png"), report);
                Save(new MicPill().TakeContent(true, "Hold Ctrl+Alt+M to talk"), 300, Path.Combine(outDir, "mic-pill-hold.png"), report);
                using (var bmp = MicSwitch.PaintIcon(64, true)) bmp.Save(Path.Combine(outDir, "tray-mic-muted.png"));
                using (var bmp = MicSwitch.PaintIcon(64, false)) bmp.Save(Path.Combine(outDir, "tray-mic-on.png"));

                for (int i = 0; i < 4; i++)
                {
                    float v = new[] { 0f, 0.2f, 0.5f, 0.9f }[i];
                    using (var bmp = Tray.Paint(64, v, false, true)) bmp.Save(Path.Combine(outDir, "tray-" + (int)(v * 100) + ".png"));
                }
                using (var bmp = Tray.Paint(64, 0.5f, true, false)) bmp.Save(Path.Combine(outDir, "tray-muted-light.png"));
                foreach (var v in new[] { 0f, 0.5f, 1f })
                    using (var bmp = Tray.PaintMixer(64, v, false, true)) bmp.Save(Path.Combine(outDir, "tray-mixer-" + (int)(v * 100) + ".png"));
                using (var bmp = Tray.PaintMixer(64, 0.5f, true, false)) bmp.Save(Path.Combine(outDir, "tray-mixer-muted-light.png"));
                // Muted: an x where the sound waves were, at every tray size (100% to 200%). The x's centre is
                // inked, and the bottom-right quarter looks different from unmuted.
                bool xOk = true;
                foreach (var px in new[] { 16, 20, 24, 32 })
                    foreach (var dark in new[] { false, true })
                        using (var bmp = Tray.PaintMixer(px, 0.5f, true, dark))
                        using (var plain = Tray.PaintMixer(px, 0.5f, false, dark))
                        {
                            bmp.Save(Path.Combine(outDir, "tray-mixer-muted-" + px + (dark ? "-dark" : "-light") + ".png"));
                            var sh = OysterGlyphs.MixerShape;
                            int cx = (int)((sh[7] + sh[8] + sh[10] + 3.2f) * px / 24f), cy = (int)(sh[4] * px / 24f);
                            bool inked = bmp.GetPixel(cx, cy).A > 100 || bmp.GetPixel(cx - 1, cy).A > 100 || bmp.GetPixel(cx, cy - 1).A > 100;
                            int diff = 0;
                            for (int y = px / 2; y < px; y++)
                                for (int x = px / 2; x < px; x++)
                                    if (Math.Abs(bmp.GetPixel(x, y).A - plain.GetPixel(x, y).A) > 60) diff++;
                            if (!inked || diff < 4) { xOk = false; report.AppendLine("muted tray icon " + px + "px: no x where the sound waves were"); }
                        }
                report.AppendLine("muted tray icon x " + (xOk ? "OK" : "FAILED"));
                if (!xOk) rc = 1;

                // The knob slides with the volume and is green at every size; a sheet of all sizes on a dark and a
                // light taskbar, 4x, for checking by eye.
                bool knobOk = true;
                var knobShape = OysterGlyphs.MixerShape;
                foreach (var px in new[] { 16, 20, 24, 32 })
                    foreach (var dark in new[] { false, true })
                        foreach (var v in new[] { 0f, 1f })
                            using (var bmp = Tray.PaintMixer(px, v, false, dark))
                            {
                                float kx = v == 0 ? knobShape[0] + knobShape[5] : knobShape[1] - knobShape[5];
                                var kc = bmp.GetPixel((int)(kx * px / 24f), (int)(knobShape[3] * px / 24f));
                                if (kc.A < 200 || kc.G < kc.R + 50 || kc.G < kc.B + 30) { knobOk = false; report.AppendLine("tray icon " + px + "px " + (dark ? "dark" : "light") + " at " + v + ": knob not green where expected"); }
                            }
                report.AppendLine("tray icon knob " + (knobOk ? "OK" : "FAILED"));
                if (!knobOk) rc = 1;
                using (var sheet = new SD.Bitmap(4 * (16 + 20 + 24 + 32 + 5 * 8) * 2, 4 * (32 + 16) * 2))
                {
                    using (var sg = SD.Graphics.FromImage(sheet))
                    {
                        sg.InterpolationMode = SD.Drawing2D.InterpolationMode.NearestNeighbor;
                        sg.PixelOffsetMode = SD.Drawing2D.PixelOffsetMode.Half;
                        for (int row = 0; row < 2; row++)
                        {
                            bool dark = row == 0;
                            sg.FillRectangle(new SD.SolidBrush(dark ? SD.Color.FromArgb(0x1C, 0x1C, 0x1C) : SD.Color.FromArgb(0xEE, 0xEE, 0xEE)), 0, row * sheet.Height / 2, sheet.Width, sheet.Height / 2);
                            int sx = 32;
                            for (int half = 0; half < 2; half++)
                                foreach (var px in new[] { 16, 20, 24, 32 })
                                    using (var bmp = Tray.PaintMixer(px, 0.6f, half == 1, dark))
                                    {
                                        sg.DrawImage(bmp, sx, row * sheet.Height / 2 + 32, px * 4, px * 4);
                                        sx += px * 4 + 32;
                                    }
                        }
                    }
                    sheet.Save(Path.Combine(outDir, "tray-mixer-sizes.png"));
                }

                uint mods, vk;
                bool ok = Hotkeys.Parse("Ctrl+Alt+PageUp", out mods, out vk) && mods == 3 && vk == 0x21;
                ok &= Hotkeys.Parse("Ctrl+Shift+9", out mods, out vk) && mods == 6 && vk == 0x39;
                ok &= !Hotkeys.Parse("", out mods, out vk);
                ok &= Hotkeys.Parse("Ctrl+Alt+M", out mods, out vk) && mods == 3 && vk == 0x4D;
                report.AppendLine("shortcut parsing " + (ok ? "OK" : "FAILED"));
                if (!ok) rc = 1;

                // Hidden apps survive a save and load, names with | or > can't break the list, and doubles collapse.
                var hid = Settings.ParseHidden(Settings.JoinHidden(new List<string[]> {
                    new[] { "ticktick.exe", "Tick|Tick > Pro", @"C:\Program Files\TickTick\TickTick.exe" },
                    new[] { "app:microsoft.teams_8wekyb3d8bbwe!app", "Microsoft Teams", "" } }) + "|ticktick.exe>Again>|");
                bool hok = hid.Count == 2 && hid[0][0] == "ticktick.exe" && hid[0][1] == "Tick Tick   Pro" && hid[0][2].EndsWith("TickTick.exe")
                    && hid[1][0] == "app:microsoft.teams_8wekyb3d8bbwe!app" && hid[1][1] == "Microsoft Teams" && Settings.ParseHidden("").Count == 0;
                report.AppendLine("hidden apps list " + (hok ? "OK" : "FAILED"));
                if (!hok) rc = 1;

                // The media card follows what's playing, and web apps: the pieces that don't need a real player.
                {
                    var fails = new List<string>();
                    Func<string, bool, MediaItem> mk = (id, on) => new MediaItem { Id = id, AppName = id, Title = id, Playing = on };
                    var none = new HashSet<string>();
                    if (MediaVm.Follow(new List<MediaItem> { mk("A", false), mk("B", true) }, "", none, true, false) != "B") fails.Add("first look: not the one playing");
                    if (MediaVm.Follow(new List<MediaItem> { mk("A", false), mk("B", true) }, "A", none, false, true) != "B") fails.Add("just started: not shown");
                    if (MediaVm.Follow(new List<MediaItem> { mk("A", false), mk("B", true) }, "A", new HashSet<string> { "B" }, false, true) != "A") fails.Add("picked with the arrows: jumped away");
                    if (MediaVm.Follow(new List<MediaItem> { mk("A", false), mk("B", true) }, "A", new HashSet<string> { "B" }, false, false) != "B") fails.Add("paused on the card while another plays: stayed");
                    if (MediaVm.Follow(new List<MediaItem> { mk("A", true), mk("B", true) }, "A", new HashSet<string> { "A" }, false, false) != "B") fails.Add("second player started: not shown");
                    if (MediaVm.Follow(new List<MediaItem> { mk("A", true), mk("B", true) }, "A", new HashSet<string> { "A", "B" }, false, false) != "A") fails.Add("both playing: jumped");

                    // Remove from lineup: blips and drop-outs keep a player out; a real pause and play brings it back.
                    {
                        var lineupDm = new Dictionary<string, MediaVm.Dismissal>();
                        var lineupT0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
                        Func<double, DateTime> lineupAt = lsec => lineupT0.AddSeconds(lsec);
                        Func<bool, double, bool> lineupShown = (lon, lsec) => MediaVm.Lineup(new List<MediaItem> { mk("A", lon), mk("B", true) }, lineupDm, lineupAt(lsec), null).Any(lmi => lmi.Id == "A");
                        Func<double, bool> lineupGone = lsec => MediaVm.Lineup(new List<MediaItem> { mk("B", true) }, lineupDm, lineupAt(lsec), null).Any(lmi => lmi.Id == "A");
                        lineupDm["A"] = new MediaVm.Dismissal();                                    // removed while playing
                        if (lineupShown(true, 0) || lineupShown(true, 5)) fails.Add("lineup: removed player came back while still playing");
                        if (lineupShown(false, 6) || lineupShown(true, 7) || lineupShown(true, 9)) fails.Add("lineup: a one-second pause brought it back");
                        lineupGone(10); lineupGone(30);                                               // drops off Windows' list for a while
                        if (lineupShown(true, 31) || lineupShown(true, 33)) fails.Add("lineup: dropping off the list for a moment brought it back");
                        if (lineupShown(false, 34) || lineupShown(false, 38)) fails.Add("lineup: shown while paused");
                        if (lineupShown(true, 39)) fails.Add("lineup: back before playing steadily");
                        if (!lineupShown(true, 40.5)) fails.Add("lineup: didn't come back after a real pause and play");
                        lineupDm.Clear(); lineupDm["A"] = new MediaVm.Dismissal { QuietSince = lineupAt(100) };  // removed while paused
                        if (lineupShown(true, 101) || lineupShown(false, 101.5) || lineupShown(true, 102) || lineupShown(true, 104)) fails.Add("lineup: a playing blip right after removing it brought it back");
                        lineupGone(110); lineupGone(171);
                        if (lineupDm.ContainsKey("A")) fails.Add("lineup: a player gone for a minute wasn't forgotten");
                    }

                    // A card keeps its place when its player drops off Windows' list for a moment (changing song).
                    {
                        var hm = new Dictionary<string, DateTime>();
                        var h0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
                        var shown = new List<MediaItem> { mk("A", true), mk("B", false), mk("C", false) };
                        var got = MediaVm.Hold(new List<MediaItem> { mk("B", false), mk("C", false) }, shown, hm, new string[0], h0);
                        if (string.Join("", got.Select(x => x.Id)) != "ABC") fails.Add("hold: a player changing song lost its place (" + string.Join("", got.Select(x => x.Id)) + ")");
                        got = MediaVm.Hold(new List<MediaItem> { mk("B", false), mk("C", false) }, shown, hm, new string[0], h0.AddSeconds(5));
                        if (got.Any(x => x.Id == "A")) fails.Add("hold: a closed player's card stayed");
                        got = MediaVm.Hold(new List<MediaItem> { mk("B", false), mk("C", false) }, shown, hm, new[] { "A" }, h0);
                        if (got.Any(x => x.Id == "A")) fails.Add("hold: a player removed from the lineup stayed");
                        var sl = new Dictionary<string, KeyValuePair<int, DateTime>>();
                        sl["A"] = new KeyValuePair<int, DateTime>(0, h0);
                        if (MediaVm.SlotFor("A", 2, sl, h0.AddSeconds(10)) != 0) fails.Add("slot: a returning player went to the end");
                        if (MediaVm.SlotFor("D", 2, sl, h0) != 2) fails.Add("slot: a new player didn't join at the end");
                        sl["A"] = new KeyValuePair<int, DateTime>(0, h0);
                        if (MediaVm.SlotFor("A", 2, sl, h0.AddMinutes(5)) != 2) fails.Add("slot: an old place was kept");
                    }

                    string ytId = WebApps.AppIdOf("https://music.youtube.com/?source=pwa");
                    if (ytId != "hdlinipmgijhmcflchogagdngjpcmmhp") fails.Add("web app id: " + ytId);
                    var rec = new List<byte> { 0x0A, 0x20 };
                    rec.AddRange(Encoding.ASCII.GetBytes("https://www.example.com/x"));
                    rec.Add(0x12); rec.Add((byte)"https://music.youtube.com/?source=pwa".Length);
                    rec.AddRange(Encoding.ASCII.GetBytes("https://music.youtube.com/?source=pwa"));
                    rec.AddRange(Encoding.ASCII.GetBytes("\"YouTube Music*"));
                    string url = WebApps.Scan(rec.ToArray(), ytId);
                    if (url != "https://music.youtube.com/?source=pwa") fails.Add("finding a web app's address: " + (url ?? "nothing"));
                    string named = Glyphs.NameSelfCheck();
                    if (named.Length > 0) fails.Add("app names: " + named);
                    string helped = Helpers.SelfCheck(outDir);
                    if (helped.Length > 0) fails.Add("helper programs: " + helped);
                    if (!ScreenScale.Stale(96, 144, 0) || ScreenScale.Stale(144, 144, 0) || ScreenScale.Stale(96, 144, 144) || ScreenScale.Stale(96, 0, 0) || !ScreenScale.Stale(144, 96, 144))
                        fails.Add("when to start again for a new display scaling");
                    if (WebApps.Arg("--profile-directory=\"Profile 1\" --app-id=abc", "--app-id") != "abc" || WebApps.Arg("--profile-directory=\"Profile 1\" --app-id=abc", "--profile-directory") != "Profile 1") fails.Add("reading a shortcut's switches");

                    Func<string, string, bool, MediaItem> pl = (pid, proc, on) => new MediaItem { Id = pid, AppName = pid, Process = proc, Title = "t", Playing = on };
                    var only = WebApps.OnlyWebApp("chrome.exe", new List<MediaItem> { pl("Chrome", "chrome", false), pl("Chrome._crx_abc", "chrome", true) });
                    if (only == null || only.Id != "Chrome._crx_abc") fails.Add("browser row: should go by the web app playing");
                    if (WebApps.OnlyWebApp("chrome.exe", new List<MediaItem> { pl("Chrome", "chrome", true), pl("Chrome._crx_abc", "chrome", true) }) != null) fails.Add("browser row: a tab plays too, should stay the browser");
                    if (WebApps.OnlyWebApp("msedge.exe", new List<MediaItem> { pl("Chrome._crx_abc", "chrome", true) }) != null) fails.Add("browser row: another browser's web app");

                    // A web app Edge installed like a Store app: what its package manifest says.
                    string man = "<?xml version=\"1.0\" encoding=\"utf-8\"?><Package xmlns=\"http://schemas.microsoft.com/appx/manifest/foundation/windows10\" xmlns:uap=\"http://schemas.microsoft.com/appx/manifest/uap/windows10\" xmlns:uap3=\"http://schemas.microsoft.com/appx/manifest/uap/windows10/3\" xmlns:uap10=\"http://schemas.microsoft.com/appx/manifest/uap/windows10/10\">" +
                        "<Identity Name=\"music.youtube.com-5929F88E\" Publisher=\"CN=x\" Version=\"1.0.0.3\"/><Properties><DisplayName>YouTube Music</DisplayName><uap10:AllowExternalContent>true</uap10:AllowExternalContent></Properties>" +
                        "<Dependencies><uap10:HostRuntimeDependency Name=\"Microsoft.MicrosoftEdge.Stable\" Publisher=\"CN=y\" MinVersion=\"1.0.0.0\"/></Dependencies>" +
                        "<Applications><Application Id=\"App\" uap10:HostId=\"PWA\" uap10:Parameters=\"--app-id=cinhimbnkkaeohfgghhklpknlkffjgod --profile-directory=&quot;Profile 1&quot;\">" +
                        "<uap:VisualElements DisplayName=\"YouTube Music\" Description=\"YouTube Music\" BackgroundColor=\"transparent\" Square150x150Logo=\"a.png\" Square44x44Logo=\"b.png\"/>" +
                        "<Extensions><uap3:Extension Category=\"windows.appExtension\"><uap3:AppExtension Name=\"com.ms.webapp.internals.4\" Id=\"x\" DisplayName=\"x\" PublicFolder=\"Public\"><uap3:Properties><StartUrl>https://music.youtube.com/?source=pwa</StartUrl><Scope>https://music.youtube.com/</Scope></uap3:Properties></uap3:AppExtension></uap3:Extension></Extensions>" +
                        "</Application></Applications></Package>";
                    var pk = WebApps.FromManifest("music.youtube.com-5929F88E_1.0.0.3_neutral__vezhnr0wkvrcy", man);
                    if (pk == null) fails.Add("Store-style web app: not read (is Edge on this PC?)");
                    else if (pk.Aumid != "music.youtube.com-5929F88E_vezhnr0wkvrcy!App" || pk.Url != "https://music.youtube.com/?source=pwa" || pk.Name != "YouTube Music" || !pk.ProfileDir.EndsWith("Profile 1") || pk.AppId != "cinhimbnkkaeohfgghhklpknlkffjgod" || !pk.Browser.EndsWith("msedge.exe", StringComparison.OrdinalIgnoreCase))
                        fails.Add("Store-style web app read wrong: " + pk.Aumid + " " + pk.Url + " " + pk.Name + " " + pk.ProfileDir + " " + pk.Browser);

                    // A shortcut, changed and read back with its taskbar id.
                    string lnk = Path.Combine(outDir, "webapp-test.lnk");
                    string exe = Path.Combine(Environment.SystemDirectory, "notepad.exe");
                    if (!Shortcut.Write(lnk, exe, "--app-id=abc", "Test.WebApp", exe, 0)) fails.Add("writing a shortcut");
                    else
                    {
                        var back = Shortcut.Read(lnk);
                        if (back == null || back.Args != "--app-id=abc" || back.Aumid != "Test.WebApp" || !back.Target.Equals(exe, StringComparison.OrdinalIgnoreCase)) fails.Add("shortcut read back wrong: " + (back == null ? "null" : back.Target + " " + back.Args + " " + back.Aumid));
                        try { File.Delete(lnk); } catch { }
                    }
                    report.AppendLine("media card follows playing + web app pieces: " + (fails.Count == 0 ? "ok" : "FAILED: " + string.Join("; ", fails.ToArray())));
                    if (fails.Count > 0) rc = 1;
                    report.AppendLine("web app in a browser copy of its own: " + WebAppCheck());
                    string jump = TabJumpCheck();
                    report.AppendLine("card opens the paused tab behind a newer one: " + jump);
                    if (jump.StartsWith("FAILED")) rc = 1;
                    foreach (var browser in new[] {
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe") })
                    {
                        if (!File.Exists(browser)) continue;
                        string told = "FAILED: no answer in 2 minutes", which = browser;
                        var tt = new Thread(delegate() { told = NowPlaying.ToldSelfCheck(which); });
                        tt.IsBackground = true;
                        tt.SetApartmentState(ApartmentState.MTA);
                        tt.Start();
                        tt.Join(120000);
                        report.AppendLine("card shows the playing tab, not a paused one (" + Path.GetFileName(browser) + "): " + told);
                        if (told.StartsWith("FAILED")) rc = 1;
                    }
                    string playIn = PlayCheck();
                    report.AppendLine("play that didn't take: only media controls used, window in front never changes: " + playIn);
                    if (playIn.StartsWith("FAILED")) rc = 1;
                    string likes = LikeCheck();
                    report.AppendLine("like buttons read and pressed in a minimized page: " + likes);
                    if (likes.StartsWith("FAILED")) rc = 1;
                    string late = ArtTrack.SelfCheck();
                    report.AppendLine("media card picture follows the video, never the last one's: " + late);
                    if (late.StartsWith("FAILED")) rc = 1;
                    string art = BrowserArt.SelfCheck();
                    report.AppendLine("full-size picture from the browser's saved files: " + art);
                    if (art.StartsWith("FAILED")) rc = 1;
                    {
                        var hosts = new[] { LinkCatcher.Host("https://music.youtube.com/watch?v=abc&list=x"), LinkCatcher.Host("music.youtube.com/playlist?list=1"),
                                            LinkCatcher.Host("https://www.youtube.com/watch?v=1"), LinkCatcher.Host("") };
                        bool hostsOk = hosts[0] == "music.youtube.com" && hosts[1] == "music.youtube.com" && hosts[2] == "youtube.com" && hosts[3] == "";
                        report.AppendLine("links to a web app with its own slider: " + (hostsOk ? "ok" : "FAILED: sites read as " + string.Join(", ", hosts)));
                        if (!hostsOk) rc = 1;
                    }
                    string pad = OutputWake.SelfCheck();
                    report.AppendLine("sounds lead with silence while the output wakes: " + pad);
                    if (pad.StartsWith("FAILED")) rc = 1;
                    string split = SplitAllCheck();
                    report.AppendLine("split all installed web apps: " + split);
                    if (split.StartsWith("FAILED")) rc = 1;
                    foreach (var browser in new[] {
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe") })
                    {
                        if (!File.Exists(browser)) continue;
                        string orig = LinkCatcher.OriginalCheck(browser);
                        report.AppendLine("a split web app opened from its old button gets its own window (" + Path.GetFileName(browser) + "): " + orig);
                        if (orig.StartsWith("FAILED")) rc = 1;
                        string inst = InstallCheck(browser);
                        report.AppendLine("web app installed inside its own copy (" + Path.GetFileName(browser) + "): " + inst);
                        if (inst.StartsWith("FAILED")) rc = 1;
                    }
                }

                // Windows can tell Sound Mixer about level changes the moment they happen, and the mic lock answers them.
                if (!ListenerCheck(mixer, outDir, report)) rc = 1;
                Stall.Step = "microphone test check";
                if (!MicTestCheck(mixer, outDir, report)) rc = 1;

                // The real thing, on whatever this PC has (build machines often have no sound devices).
                try
                {
                    var outs = Audio.Devices(Audio.Render, true);
                    report.AppendLine("outputs: " + outs.Count + (outs.Count > 0 ? " (" + string.Join(", ", outs.Select(d => d.Name + (d.IsDefault ? " *" : "") + " " + d.Kind + " " + Math.Round(d.Volume * 100) + "%").ToArray()) + ")" : ""));
                    var ins = Audio.Devices(Audio.Capture, false);
                    report.AppendLine("inputs: " + ins.Count);
                    int mics = 0;
                    Audio.ForEachCapture(delegate(string id, IAudioEndpointVolume v) { bool m; v.GetMute(out m); mics++; });
                    report.AppendLine("microphones the switch can reach: " + mics);
                    var ss = Audio.Sessions(outs);
                    report.AppendLine("apps with sound: " + ss.Count);
                    foreach (var s in ss) Audio.Release(s.Simple);
                    foreach (var d in outs) { Audio.Release(d.Endpoint); Audio.Release(d.Meter); }
                    report.AppendLine("per-app output: " + (Routing.Available ? "available" : "not available"));
                    report.AppendLine("foreground app: " + Path.GetFileName(Procs.ForegroundPath()));
                    report.AppendLine("media card: " + NowPlaying.Probe());
                    var edge = MediaApps.Get("MSEdge");
                    report.AppendLine("media app lookup: MSEdge -> " + edge.Name + (edge.Icon != null ? " (with icon)" : " (no icon)") + ", program " + edge.Process);
                }
                catch (Exception ex) { report.AppendLine("audio check: " + ex.Message); }
            }
            catch (Exception ex)
            {
                report.AppendLine("FAILED: " + ex);
                rc = 1;
            }
            report.AppendLine("legibility: checked " + Legibility.Checked + " pieces of text in light and dark");
            // Right-click menus: their text against the accent wash behind it, in both modes and with pale to deep accents.
            foreach (var line in ModernMenuRenderer.ContrastProblems()) Legibility.Problems.Add("menu: " + line);
            report.AppendLine("text fit: checked " + TextFit.Checked + " pieces of text");
            if (TextFit.Problems.Count > 0)
            {
                report.AppendLine("FAILED: text that doesn't fit its space:");
                foreach (var line in TextFit.Problems) report.AppendLine("  " + line);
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

        // With Chrome or Edge on this PC: starts a separate copy the way a web app with its own slider runs, and
        // checks that its helper processes (the audio one among them) are recognised, and what its window is called.
        static string LikeCheck()
        {
            foreach (var c in new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe") })
                if (File.Exists(c)) return TabJump.LikeSelfCheck(c);
            return "no Chrome or Edge here, skipped";
        }

        static string PlayCheck()
        {
            foreach (var c in new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe") })
                if (File.Exists(c)) return TabJump.ResumeSelfCheck(c);
            return "no Chrome or Edge here, skipped";
        }

        static string TabJumpCheck()
        {
            foreach (var c in new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe") })
                if (File.Exists(c)) return TabJump.SelfCheck(c);
            return "no Chrome or Edge here, skipped";
        }

        static string WebAppCheck()
        {
            string exe = "";
            foreach (var c in new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe") })
                if (File.Exists(c)) { exe = c; break; }
            if (exe.Length == 0) return "no Chrome or Edge here, skipped";
            var a = new WebApps.App { Id = "selftest", Name = "Self Test", Browser = exe, AppId = "x" };
            var sb = new StringBuilder();
            try
            {
                Directory.CreateDirectory(a.Profile);
                string page = Path.Combine(a.Folder, "page.html");
                File.WriteAllText(page, "<!doctype html><title>Self Test</title><p>Sound Mixer self-test");
                a.Url = new Uri(page).AbsoluteUri;
                File.WriteAllText(Path.Combine(a.Folder, "app.ini"), "Name=Self Test\r\nUrl=" + a.Url + "\r\nBrowser=" + exe + "\r\nAppId=x\r\n");
                WebApps.Reset();
                WebApps.Launch(a);
                Thread.Sleep(8000);
                int helpers = 0, known = 0;
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                {
                    uint pid = (uint)p.Id;
                    string cl = Procs.CommandLine(pid);
                    bool ours = cl.IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!ours)
                    {
                        // a helper that doesn't repeat the folder: its parent might
                        uint par = Procs.ParentPid(pid);
                        ours = par != 0 && Procs.CommandLine(par).IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                    if (!ours || cl.IndexOf("--type=", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    helpers++;
                    var w = WebApps.ForProcess(pid, exe);
                    if (w != null && w.Id == "selftest") known++;
                    if (cl.IndexOf("audio", StringComparison.OrdinalIgnoreCase) >= 0) sb.Append("audio process " + (w != null ? "recognized" : "NOT recognized") + "; ");
                }
                sb.Append(known + " of " + helpers + " helper processes recognized; window app id: " + WebApps.WindowAumid(a) + "; windows: " + WebApps.Describe(a));
            }
            catch (Exception ex) { sb.Append("error: " + ex.Message); }
            finally
            {
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                    try { if (Procs.CommandLine((uint)p.Id).IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) >= 0) p.Kill(); } catch { }
                Thread.Sleep(1500);
                try { Directory.Delete(a.Folder, true); } catch { }
            }
            return sb.ToString();
        }

        // A web app with its own slider is installed inside its own copy too, so its site stops offering to install
        // it (YouTube Music's "Install" banner). A little web app is served from this PC: before, the copy's page
        // hears the browser's install offer (beforeinstallprompt); after installing, it mustn't, and none of the
        // browser's own shortcuts or Apps list entries for the copy may be left behind.
        static string InstallCheck(string exe)
        {
            var fails = new List<string>();
            var notes = new List<string>();
            var a = new WebApps.App { Id = "selftest-install", Name = "Oyster Install Test", Browser = exe, AppId = "" };
            // offers: install offers the page heard. In the check after installing (twice) the page loads a second time
            // by itself, and what that second load hears is counted apart.
            int offers = 0, again = 0, loads2 = 0;
            bool stop = false, twice = false;
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            byte[] icon192 = TestIcon(192), icon512 = TestIcon(512);
            var server = new Thread(delegate()
            {
                while (!stop)
                {
                    System.Net.Sockets.TcpClient c;
                    try { c = listener.AcceptTcpClient(); } catch { return; }
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            using (c)
                            {
                                var st = c.GetStream();
                                var rd = new StreamReader(st, Encoding.ASCII);
                                string line = rd.ReadLine() ?? "";
                                while (!string.IsNullOrEmpty(rd.ReadLine())) { }
                                string[] parts = line.Split(' ');
                                string path = parts.Length > 1 ? parts[1] : "/";
                                string type = "text/html";
                                byte[] body;
                                if (path.StartsWith("/offer2")) { Interlocked.Increment(ref again); body = new byte[0]; type = "text/plain"; }
                                else if (path.StartsWith("/loaded2")) { Interlocked.Increment(ref loads2); body = new byte[0]; type = "text/plain"; }
                                else if (path.StartsWith("/offer")) { Interlocked.Increment(ref offers); body = new byte[0]; type = "text/plain"; }
                                else if (path == "/m.json") { type = "application/manifest+json"; body = Encoding.UTF8.GetBytes("{\"name\":\"Oyster Install Test\",\"short_name\":\"Oyster Test\",\"start_url\":\"/\",\"display\":\"standalone\",\"icons\":[{\"src\":\"/i192.png\",\"sizes\":\"192x192\",\"type\":\"image/png\"},{\"src\":\"/i512.png\",\"sizes\":\"512x512\",\"type\":\"image/png\"}]}"); }
                                else if (path == "/i192.png") { type = "image/png"; body = icon192; }
                                else if (path == "/i512.png") { type = "image/png"; body = icon512; }
                                else body = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>Oyster Install Test</title><link rel=\"manifest\" href=\"/m.json\"><script>var n=sessionStorage.n||'';addEventListener('beforeinstallprompt',function(){fetch('/offer'+n+'?'+Date.now());});" +
                                        (twice ? "if(n)addEventListener('load',function(){fetch('/loaded2?'+Date.now());});else setTimeout(function(){sessionStorage.n=2;location.reload();},4000);" : "") + "</script></head><body><p>Sound Mixer self-test</p></body></html>");
                                var head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
                                st.Write(head, 0, head.Length);
                                st.Write(body, 0, body.Length);
                            }
                        }
                        catch { }
                    });
                }
            }) { IsBackground = true };
            server.Start();
            Action close = delegate { if (!WebApps.Stop(a, 10000)) notes.Add("the copy was still running 10 s after closing it"); };
            try
            {
                try { Directory.Delete(a.Folder, true); } catch { }
                Directory.CreateDirectory(a.Profile);
                a.Url = "http://127.0.0.1:" + port + "/";
                File.WriteAllText(Path.Combine(a.Folder, "app.ini"), "Name=" + a.Name + "\r\nUrl=" + a.Url + "\r\nBrowser=" + exe + "\r\n");
                WebApps.Reset();

                // Before: the copy hears the install offer, as YouTube Music did.
                WebApps.Launch(a);
                for (int i = 0; i < 40 && offers == 0; i++) Thread.Sleep(250);
                int before = offers;
                notes.Add("before: " + (before > 0 ? "offered install" : "no install offer heard") + ", window app id " + WebApps.WindowAumid(a));
                close();

                var sw = Stopwatch.StartNew();
                string problem = WebApps.InstallInCopy(a);
                notes.Add("installed in " + sw.ElapsedMilliseconds + " ms");
                if (problem != null) fails.Add("install: " + problem);
                if (!a.InCopy) fails.Add("not marked as installed");
                var d = Ini.Read(Path.Combine(a.Folder, "app.ini"));
                if (!Ini.Bool(d, "InCopy", false)) fails.Add("app.ini doesn't say it's installed");
                // The settings text itself: nothing there yet, a look-alike elsewhere, other sites already on the list.
                foreach (var c in new[]
                {
                    new[] { "{}", "{\"profile\":{\"content_settings\":{\"exceptions\":{\"sleeping_tabs\":{*}}}}}" },
                    new[] { "{\"a\":{\"profile\":1,\"t\":\"}\\\"{\"},\"profile\":{\"content_settings\":{\"exceptions\":{\"sleeping_tabs\":{\"x,*\":{}}}},\"n\":[1]}}",
                            "{\"a\":{\"profile\":1,\"t\":\"}\\\"{\"},\"profile\":{\"content_settings\":{\"exceptions\":{\"sleeping_tabs\":{*,\"x,*\":{}}}},\"n\":[1]}}" },
                    new[] { "", null }, new[] { "{\"profile\":{", null }, new[] { "{\"profile\":3}", null }
                })
                {
                    var at = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);
                    string got = WebApps.WithAwake(c[0], "https://music.youtube.com/?source=pwa", at);
                    string entry = "\"https://music.youtube.com,*\":{\"last_modified\":\"" + at.ToFileTimeUtc() / 10 + "\",\"setting\":2}";
                    int star = c[1] == null ? -1 : c[1].IndexOf('*');
                    string want = c[1] == null ? null : c[1].Substring(0, star) + entry + c[1].Substring(star + 1);
                    if (got != want) fails.Add("keep-awake entry in " + c[0] + " came out as " + (got ?? "nothing"));
                    else if (got != null && WebApps.WithAwake(got, "https://music.youtube.com/", at) != got) fails.Add("keep-awake entry added twice");
                }
                bool edge = Path.GetFileName(exe).Equals("msedge.exe", StringComparison.OrdinalIgnoreCase);
                if (edge && (!a.Awake || !Ini.Bool(d, "Awake", false))) fails.Add("not marked as kept awake");
                if (edge && !WebApps.OnAwakeList(a)) fails.Add("not on its copy's list of sites that never sleep");
                DateTime saved = WebApps.SettingsSaved(a);
                foreach (var left in WebApps.Leftovers(a)) fails.Add("left behind: " + left);
                if (WebApps.Running(a)) fails.Add("the hidden copy is still running");

                // After: the same page in the copy hears no offer. It loads twice, and the second load decides: Edge reads
                // its list of installed apps while the first page is already loading, and a page served from this same PC
                // can be ready first. It's then offered an install once, although the app is installed (seen in CI
                // 2026-12-28; a list made slow to read does it every time, until it has been read). An install that
                // is really missing is offered on every load.
                twice = true;
                Interlocked.Exchange(ref offers, 0);
                WebApps.Launch(a);
                for (int i = 0; i < 160 && loads2 == 0; i++) Thread.Sleep(250);
                Thread.Sleep(4000);
                notes.Add("after: window app id " + WebApps.WindowAumid(a) + ", windows " + WebApps.Describe(a));
                if (offers > 0 && again == 0) notes.Add("offered once at startup, before the browser had read its list of apps");
                if (loads2 == 0) fails.Add("its page didn't load again after installing");
                if (again > 0) fails.Add("its page still hears the browser's install offer");
                else if (before == 0) notes.Add("(no offer before either, so this can't tell)");
                close();
                if (WebApps.NeedsInstall(a)) fails.Add("would install again");
                if (edge)
                {
                    // Edge has read its settings and saved them itself: it kept the entry.
                    WebApps.Launch(a);
                    for (int i = 0; i < 80 && WebApps.SettingsSaved(a) == saved; i++) Thread.Sleep(250);
                    notes.Add(WebApps.SettingsSaved(a) == saved ? "Edge didn't save its settings, so keeping awake can't be told" : "Edge saved its settings");
                    close();
                    if (!WebApps.OnAwakeList(a)) fails.Add("Edge dropped the site from its list of sites that never sleep");
                }
            }
            catch (Exception ex) { fails.Add("error: " + ex.Message); }
            finally
            {
                close();
                stop = true;
                try { listener.Stop(); } catch { }
                Thread.Sleep(1000);
                try { Directory.Delete(a.Folder, true); } catch { }
                WebApps.Reset();
            }
            return (fails.Count == 0 ? "ok" : "FAILED: " + string.Join("; ", fails.ToArray())) + " (" + string.Join("; ", notes.ToArray()) + ")";
        }

        static byte[] TestIcon(int size)
        {
            using (var bmp = new SD.Bitmap(size, size))
            {
                using (var g = SD.Graphics.FromImage(bmp)) g.Clear(SD.Color.FromArgb(255, 40, 120, 220));
                using (var ms = new MemoryStream()) { bmp.Save(ms, SD.Imaging.ImageFormat.Png); return ms.ToArray(); }
            }
        }

        // "Split all installed web apps": a web app's Start menu shortcut is pointed at a copy of its own when the
        // switch is on (without opening it), and put back as it was, with the copy gone, when it's turned off.
        static string SplitAllCheck()
        {
            string exe = "";
            foreach (var c in new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe") })
                if (File.Exists(c)) { exe = c; break; }
            if (exe.Length == 0) return "no Chrome or Edge here, skipped";
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Sound Mixer self-test apps");
            string lnk = Path.Combine(dir, "Spotify.lnk");
            const string id = "pjibgclleladliembfgfagdaldikeohf";
            string args = "--profile-directory=Default --app-id=" + id;
            var fails = new List<string>();
            var before = new HashSet<string>(WebApps.All().Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
            try
            {
                Directory.CreateDirectory(dir);
                if (!Shortcut.Write(lnk, exe, args, "", exe, 0)) return "FAILED: couldn't write a test shortcut";
                WebApps.Reset();
                if (!WebApps.AllInstalled().Any(i => i.AppId == id)) fails.Add("the test web app wasn't found");
                int n = WebApps.SplitAll(true);
                var made = WebApps.All().FirstOrDefault(a => a.AppId == id);
                if (made == null) fails.Add("on: no copy of its own (" + n + " split)");
                else
                {
                    if (!made.Auto) fails.Add("on: not marked as split by the switch");
                    if (made.Url != "https://open.spotify.com/") fails.Add("on: address " + made.Url);
                    var l = Shortcut.Read(lnk);
                    if (l == null || l.Args.IndexOf(made.Profile, StringComparison.OrdinalIgnoreCase) < 0) fails.Add("on: shortcut not pointed at the copy: " + (l == null ? "null" : l.Args));
                    foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                        try { if (Procs.CommandLine((uint)p.Id).IndexOf(made.Profile, StringComparison.OrdinalIgnoreCase) >= 0) { fails.Add("on: it was opened"); break; } } catch { }
                    if (WebApps.SplitAll(true) != 0) fails.Add("on again: split twice");
                }
                WebApps.SplitAll(false);
                WebApps.Reset();
                if (WebApps.All().Any(a => a.AppId == id)) fails.Add("off: still has a copy of its own");
                if (made != null && Directory.Exists(made.Folder)) fails.Add("off: its folder is still there");
                var back = Shortcut.Read(lnk);
                if (back == null || back.Args != args || !back.Target.Equals(exe, StringComparison.OrdinalIgnoreCase)) fails.Add("off: shortcut not put back: " + (back == null ? "null" : back.Target + " " + back.Args));
                // Ones split by hand stay when the switch goes off.
                foreach (var a in WebApps.All()) if (!before.Contains(a.Id)) fails.Add("off: left " + a.Id);
            }
            catch (Exception ex) { fails.Add("error: " + ex.Message); }
            finally
            {
                foreach (var a in WebApps.All()) if (!before.Contains(a.Id)) WebApps.Merge(a);
                try { Directory.Delete(dir, true); } catch { }
                WebApps.Reset();
            }
            return fails.Count == 0 ? "ok" : "FAILED: " + string.Join("; ", fails.ToArray());
        }

        const double W = 436;   // the window: the panel plus room for the media card's glow

        static void Sample(Mixer mixer)
        {
            var vm = mixer.Vm;
            string[][] outs =
            {
                new[] { "out-1", "Speakers (Realtek(R) Audio)", "Speakers" },
                new[] { "out-2", "Headphones (WH-1000XM5 Stereo)", "Headphones" },
                new[] { "out-3", "LG TV SSCR2 (NVIDIA High Definition Audio)", "Screen" },
            };
            foreach (var o in outs)
            {
                var d = new DeviceVm(mixer);
                d.Describe(new DeviceInfo { Id = o[0], Name = o[1], Kind = (DeviceKind)Enum.Parse(typeof(DeviceKind), o[2]) }, "");
                d.IsDefault = o[0] == "out-1";
                d.LoadPreferred(o[0] == "out-2");
                vm.Devices.Add(d);
            }
            vm.Output = vm.Devices[0];
            vm.Output.Load(0.64, false);
            vm.Output.Peak = 0.6;

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string chrome = Path.Combine(pf, @"Google\Chrome\Application\chrome.exe");
            string edge = Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe");
            object[][] apps =
            {
                new object[] { "discord.exe", "", "Discord", 0.35, true, false, "" },
                new object[] { "chrome.exe", chrome, "Chrome", 0.72, false, true, "" },
                new object[] { "msedge.exe", edge, "Edge", 0.5, false, true, "", 0.02 },   // a very low level: the pill's level shade must not show as a bar
                new object[] { "spotify.exe", "", "Spotify", 0.4, false, true, "out-2", 0.0 },   // playing at level zero
            };
            foreach (var a in apps)
            {
                var row = new AppVm(mixer, (string)a[0], (string)a[1], (string)a[2]);
                row.Load((double)a[3], (bool)a[4]);
                row.Playing = (bool)a[5];
                row.Peak = a.Length > 7 ? (double)a[7] : (bool)a[5] ? 0.7 : 0;
                row.CanRoute = (string)a[0] != "#system";
                row.RouteId = (string)a[6];
                row.BuildRoutes(vm.Devices.ToList());
                if ((string)a[0] == "chrome.exe") row.SplitHint = "To set YouTube Music's volume apart from your other tabs, right-click here and choose \"Give YouTube Music its own slider\".";
                vm.Apps.Add(row);
            }
            vm.Mic.Name = "Microphone \u00B7 HyperX Cloud III Wireless";
            vm.Mic.Load(0.8, false);
            vm.Mic.ShowInputList(new List<DeviceInfo> {
                new DeviceInfo { Id = "{mic-1}", Name = "Microphone (HyperX Cloud III Wireless)", IsDefault = true, Kind = DeviceKind.Mic },
                new DeviceInfo { Id = "{mic-2}", Name = "Microphone (Blue Yeti)", Kind = DeviceKind.Mic } }, delegate(string id) { });
            vm.Mic.Peak = 0.25;
            vm.SetMic(true, true);
            var today = DateTime.Today;
            vm.Mic.ShowGuard(true, 85, true, new List<MicChange>
            {
                new MicChange { At = today.AddHours(9).AddMinutes(12), From = 85, To = 64, Who = "Microsoft Teams", Blocked = true },
                new MicChange { At = today.AddHours(10).AddMinutes(41), From = 85, To = 30, Who = "3CXSoftphone;Microsoft Edge", Blocked = true, Count = 3 },
            });
            vm.AppsChanged();
        }

        static List<T> FindAll<T>(DependencyObject d) where T : DependencyObject
        {
            var list = new List<T>();
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T) list.Add((T)c);
                list.AddRange(FindAll<T>(c));
            }
            return list;
        }

        // The carousel is as tall as the card in the middle, whatever the other players' titles are (up to 1.74 a long
        // title on a side card stretched every card to its height), and a long title or a whole post in the middle doesn't
        // make it any taller than Windows' own media card (up to 1.84 it did).
        static bool CardHeightCheck(MixerVm vm, Carousel car, FrameworkElement root, string outDir, StringBuilder report)
        {
            bool ok = true;
            Func<CardVm, string, MediaItem> retitle = (c, title) =>
            {
                var i = c.Item;
                return new MediaItem { Id = i.Id, AppName = i.AppName, Title = title, Artist = i.Artist, Playing = i.Playing, CanPrev = i.CanPrev, CanNext = i.CanNext,
                                       CanToggle = i.CanToggle, CanSeek = i.CanSeek, Position = i.Position, Duration = i.Duration, Updated = i.Updated, Icon = i.Icon,
                                       Thumb = i.Thumb, LikeKind = i.LikeKind, CanLike = i.CanLike, CanDislike = i.CanDislike, Liked = i.Liked,
                                       CanShuffle = i.CanShuffle, ShuffleOn = i.ShuffleOn, ShuffleNative = i.ShuffleNative };
            };
            Action layout = delegate
            {
                for (int i = 0; i < 3; i++) { Settle(); root.Measure(new Size(W, double.PositiveInfinity)); root.Arrange(new Rect(0, 0, W, root.DesiredSize.Height)); root.UpdateLayout(); }
            };
            int mid = vm.Media.ActiveIndex, side = mid == 0 ? 1 : 0;
            var sideCard = vm.Media.Cards[side];
            string oldTitle = sideCard.Item.Title;
            layout();
            double before = car.ActualHeight;
            string longTitle = string.Join(" ", Enumerable.Repeat("A very long title that a web page might send as its whole description", 8).ToArray());
            sideCard.Update(retitle(sideCard, longTitle));
            layout();
            double with = car.ActualHeight;
            report.AppendLine("media card height: " + before.ToString("0.#", CultureInfo.InvariantCulture) + " px, with a long title on a side card " +
                              with.ToString("0.#", CultureInfo.InvariantCulture) + " px");
            if (before < vm.Media.CardMin - 0.5 || before > vm.Media.CardMin + 40)
            { report.AppendLine("media card height: FAILED: expected about " + vm.Media.CardMin + " px, as tall as Windows' own media card"); ok = false; }
            if (Math.Abs(with - before) > 0.5)
            { report.AppendLine("media card height: FAILED: a side card's long title changed the card's height"); ok = false; }
            // Every card, pills included, is as tall as the carousel.
            foreach (var cp in FindAll<ContentPresenter>(car).Where(x => VisualTreeHelper.GetParent(x) == car))
                if (cp.ActualWidth > 0.5 && Math.Abs(cp.ActualHeight - with) > 0.5)
                { report.AppendLine("media card height: FAILED: a card is " + cp.ActualHeight.ToString("0.#", CultureInfo.InvariantCulture) + " px, not the carousel's height"); ok = false; break; }
            Save(root, W, Path.Combine(outDir, "mixer-media-long-side.png"), report);

            // That player in the middle: still no taller than Windows' own media card, with every word shown in sight.
            vm.Media.ActiveIndex = side;
            car.Snap();
            layout();
            string post = MediaVm.Post;
            string video = "How we built a tiny cabin in the woods with only hand tools in thirty days, start to finish, no cuts";
            double most = Math.Max(178, vm.Media.CardMin);
            foreach (var t in new[] { longTitle, "https://example.com/" + new string('a', 400), video, post })
            {
                sideCard.Update(retitle(sideCard, t));
                layout();
                var words = FindAll<CardWords>(car).FirstOrDefault(x => x.Title == t);
                string shown = words == null ? "" : ((TextBlock)words.Children[0]).Text;
                report.AppendLine("media card height: a " + t.Length + " character title in the middle " + car.ActualHeight.ToString("0.#", CultureInfo.InvariantCulture) + " px, shows \"" + shown + "\"");
                if (car.ActualHeight > most + 0.5) { report.AppendLine("media card height: FAILED: a long title made the card taller than " + most + " px"); ok = false; }
                if (shown.Length == 0) { report.AppendLine("media card height: FAILED: the title isn't shown"); ok = false; }
                else if (t == video && (shown != video || words.ToolTip != null)) { report.AppendLine("media card height: FAILED: a video's title should be shown whole"); ok = false; }
                else if (t != video && !Equals(words.ToolTip, t)) { report.AppendLine("media card height: FAILED: a shortened title should show in full on hover"); ok = false; }
                if (t == post && !post.StartsWith(shown + "\n")) { report.AppendLine("media card height: FAILED: a post should show its first paragraph"); ok = false; }
            }
            Save(root, W, Path.Combine(outDir, "mixer-media-long-middle.png"), report);

            sideCard.Update(retitle(sideCard, oldTitle));
            vm.Media.ActiveIndex = mid;
            car.Snap();
            layout();
            if (Math.Abs(car.ActualHeight - before) > 0.5)
            { report.AppendLine("media card height: FAILED: back to " + car.ActualHeight.ToString("0.#", CultureInfo.InvariantCulture) + " px, not " + before.ToString("0.#", CultureInfo.InvariantCulture)); ok = false; }
            return ok;
        }

        static bool CarouselCheck(Mixer mixer, FrameworkElement root, string outDir, StringBuilder report)
        {
            bool ok = true;
            var vm = mixer.Vm;
            var car = mixer.MediaCarousel;
            if (car == null) { report.AppendLine("media carousel: FAILED: no carousel in the card"); return false; }
            var ws = car.SettledWidths();
            report.AppendLine("media carousel: " + ws.Length + " cards, widths " + string.Join(", ", ws.Select(x => x.ToString("0.#", CultureInfo.InvariantCulture)).ToArray()) + ", middle " + car.Index);
            if (ws.Length != 3 || car.Index != 1 || ws[1] < 250 || Math.Abs(ws[0] - Carousel.Pill) > 0.5 || Math.Abs(ws[2] - Carousel.Pill) > 0.5)
            { report.AppendLine("media carousel: FAILED: expected a full card between two pills"); ok = false; }

            if (!CardHeightCheck(vm, car, root, outDir, report)) ok = false;

            // Light: the card without a picture; then scrubbing (the times show where previous and next were).
            string first = vm.Media.Current.Id;
            vm.Media.SampleNoArt();
            Save(root, W, Path.Combine(outDir, "mixer-media-noart.png"), report);
            var ac = vm.Media.ActiveCard;
            string sent = null;
            var oldSend = vm.Media.Send;
            vm.Media.Send = delegate(MediaItem it, string what) { sent = it.Id + " " + what; };
            ac.BeginScrub(0.5);
            foreach (var sq in FindAll<Squiggle>(root)) sq.Wake();
            Save(root, W, Path.Combine(outDir, "mixer-media-scrub.png"), report);
            ac.EndScrub(true);
            string want = first + " seek:" + TimeSpan.FromSeconds(121.5).Ticks;
            report.AppendLine("media seek: sent \"" + sent + "\"");
            if (sent != want) { report.AppendLine("media seek: FAILED: expected \"" + want + "\""); ok = false; }
            vm.Media.Send = oldSend;

            // A tilt of the wheel to the right brings the next player to the middle.
            car.Wheel(120, true);
            report.AppendLine("media swipe: middle now " + (vm.Media.Current == null ? "none" : vm.Media.Current.Id));
            if (vm.Media.Current == null || vm.Media.Current.Id != "Chrome") { report.AppendLine("media swipe: FAILED: expected Chrome"); ok = false; }
            vm.Media.ActiveIndex = 0;
            Save(root, W, Path.Combine(outDir, "mixer-media-first.png"), report);
            // The first card: both pills sit to its right, as on Android.
            var w0 = car.SettledWidths();
            report.AppendLine("media carousel first: widths " + string.Join(", ", w0.Select(x => x.ToString("0.#", CultureInfo.InvariantCulture)).ToArray()));
            if (w0.Length != 3 || w0[0] < 250 || Math.Abs(w0[1] - Carousel.Pill) > 0.5 || Math.Abs(w0[2] - Carousel.Pill) > 0.5)
            { report.AppendLine("media carousel first: FAILED: expected the full card then two pills"); ok = false; }

            // A play the browser couldn't do because the page is asleep: the note on its card, light and dark.
            vm.Media.SampleAsleep();
            if (vm.Media.ActiveCard == null || !vm.Media.ActiveCard.Asleep) { report.AppendLine("media card asleep note: FAILED: it doesn't show"); ok = false; }
            car.Snap();
            Save(root, W, Path.Combine(outDir, "mixer-media-asleep.png"), report);
            vm.Media.ClearSamples();

            // Dark, with pictures.
            Look.Apply(true, Color.FromRgb(0x7C, 0x5C, 0xFF));
            vm.Media.Sample();
            mixer.LabelOutputs();
            var dark = Detach(mixer.BuildPanel());
            Save(dark, W, Path.Combine(outDir, "mixer-media-dark.png"), report);
            // A page that sends a whole post as its title.
            var had = vm.Media.ActiveCard.Item;
            vm.Media.SamplePost();
            Save(dark, W, Path.Combine(outDir, "mixer-media-long-middle-dark.png"), report);
            vm.Media.ActiveCard.Update(had);
            vm.Media.SampleNoArt();
            Save(dark, W, Path.Combine(outDir, "mixer-media-noart-dark.png"), report);
            vm.Media.SampleAsleep();
            Save(dark, W, Path.Combine(outDir, "mixer-media-asleep-dark.png"), report);
            vm.Media.ClearSamples();
            Look.Apply(false, Color.FromRgb(0x3B, 0x6C, 0xF6));
            vm.Media.Sample();
            mixer.LabelOutputs();
            return ok;
        }

        static FrameworkElement Detach(Window w)
        {
            var root = (FrameworkElement)w.Content;
            object data = w.DataContext;
            var res = w.Resources;
            w.Content = null;
            w.Resources = new ResourceDictionary();
            root.Resources.MergedDictionaries.Add(res);
            root.DataContext = data;
            var names = new NameScope();
            names.RegisterName(root.Name.Length > 0 ? root.Name : "Root", root);
            NameScope.SetNameScope(root, names);
            TextElement.SetFontFamily(root, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            TextElement.SetFontSize(root, 14);
            root.SetResourceReference(TextElement.ForegroundProperty, "Ink");
            return root;
        }

        // The picture on the website: the mixer beside a little screen, on a soft background.
        static void SaveSite(FrameworkElement panel, string file, StringBuilder report)
        {
            Stall.Step = "drawing the site picture " + Path.GetFileName(file);
            const double W = 1200, H = 640;
            var shot = Snapshot(panel, W);
            var stage = new Grid { Width = W, Height = H };
            stage.Background = new LinearGradientBrush(Color.FromRgb(0xD9, 0xF7, 0xF2), Color.FromRgb(0xE4, 0xEC, 0xFF), 30);
            double h = H - 24, w = h * shot.PixelWidth / shot.PixelHeight;
            var img = new Image { Source = shot, Width = w, Height = h, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 120, 0) };
            stage.Children.Add(img);
            var words = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(96, 0, 0, 0), Width = 520 };
            var big = new TextBlock { Text = "A volume for every app.", FontSize = 44, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x21)), TextWrapping = TextWrapping.Wrap };
            big.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            var small = new TextBlock { Text = "Music on the headphones, the game on the speakers, the call a little louder. All from the tray.", FontSize = 20, Foreground = new SolidColorBrush(Color.FromRgb(0x4B, 0x4B, 0x55)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0) };
            small.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            words.Children.Add(big);
            words.Children.Add(small);
            stage.Children.Add(words);
            for (int i = 0; i < 3; i++) { Settle(); stage.Measure(new Size(W, H)); stage.Arrange(new Rect(0, 0, W, H)); stage.UpdateLayout(); }
            var rtb = new RenderTargetBitmap((int)W, (int)H, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(stage);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(file)) enc.Save(f);
            report.AppendLine("rendered " + Path.GetFileName(file) + " " + W + "x" + H);
        }

        static BitmapSource Snapshot(FrameworkElement root, double width)
        {
            for (int i = 0; i < 3; i++)
            {
                Settle();
                root.Measure(new Size(width, double.PositiveInfinity));
                root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
                root.UpdateLayout();
            }
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(width * 2), (int)Math.Ceiling(root.DesiredSize.Height * 2), 192, 192, PixelFormats.Pbgra32);
            rtb.Render(root);
            rtb.Freeze();
            return rtb;
        }

        // The panel on screens the height of a 1440p and a 1080p screen at 175%, less the taskbar (in 96-dpi units,
        // as the app sees them), with the lists closed and with the output list or the microphone's options open.
        // The pill slider's tint must meet its round knob with no sliver of the darker track between them, at any
        // position and at 100% and 175% scaling. Drawn with the tint and knob both white on a black track, the bar left
        // of the knob's middle must be as white, row for row, as a plain stretch of tint further left.
        public class PillProbe
        {
            public Brush PillFill { get { return Brushes.White; } }
            public Brush PillLevel { get { return Brushes.White; } }
            public Brush PillKnob { get { return Brushes.White; } }
            public Brush PillTrack { get { return Brushes.Black; } }
            public Brush PeakMask { get { return null; } }
            public bool Muted { get { return false; } }
            public string VolumeText { get { return ""; } }
        }
        // The live level's right edge must be crisp (Max's rule): drawn white on black at half level, going from white to
        // black may take 2 px at most, at 100% and 175% scaling.
        class EdgeProbe : LevelVm
        {
            protected override Brush[] Pills { get { return new Brush[] { Brushes.Black, Brushes.Black, Brushes.Black, Brushes.Black, Brushes.White }; } }
            protected override void ApplyVolume(double v01) { }
            protected override void ApplyMute(bool on) { }
        }
        static bool LevelEdge(Mixer mixer, StringBuilder report)
        {
            bool ok = true;
            var style = mixer.BuildPanel().Resources["VolPill"] as Style;
            if (style == null) { report.AppendLine("FAIL level edge: no VolPill style"); return false; }
            foreach (double dpi in new[] { 96.0, 168.0 })
            {
                var host = new Grid { Background = Brushes.Black, Width = 300, Height = 40, DataContext = new EdgeProbe { Peak = 0.5 } };
                host.Children.Add(new Slider { Style = style, Width = 300, Value = 100 });
                host.Measure(new Size(300, 40)); host.Arrange(new Rect(0, 0, 300, 40)); host.UpdateLayout();
                int pw = (int)Math.Ceiling(300 * dpi / 96), ph = (int)Math.Ceiling(40 * dpi / 96);
                var rtb = new RenderTargetBitmap(pw, ph, dpi, dpi, PixelFormats.Pbgra32);
                rtb.Render(host);
                var px = new byte[pw * 4];
                rtb.CopyPixels(new Int32Rect(0, ph / 2, pw, 1), px, pw * 4, 0);
                int lit = 0, between = 0;
                for (int x = pw / 4; x < pw * 9 / 10; x++) { int g = px[x * 4 + 1]; if (g > 240) lit++; else if (g > 15) between++; }
                string what = "level edge " + (int)(dpi / 96 * 100) + "%: " + between + " px soft";
                if (lit == 0 || between > 2) { report.AppendLine("FAIL " + what + ", " + lit + " px lit"); ok = false; }
                else report.AppendLine(what);
            }
            return ok;
        }
        static bool KnobSeam(Mixer mixer, string outDir, StringBuilder report)
        {
            Stall.Step = "checking the pill knob seam";
            bool ok = true;
            var style = mixer.BuildPanel().Resources["VolPill"] as Style;
            if (style == null) { report.AppendLine("FAIL knob seam: no VolPill style"); return false; }
            var strips = new List<BitmapSource>();
            foreach (double dpi in new[] { 96.0, 168.0 })
                foreach (double v in new[] { 10.0, 37.0, 63.0, 90.0, 100.0 })
                {
                    var host = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)), Width = 300, Height = 40, DataContext = new PillProbe() };
                    var sl = new Slider { Style = style, Width = 300, Value = v };
                    host.Children.Add(sl);
                    host.Measure(new Size(300, 40)); host.Arrange(new Rect(0, 0, 300, 40)); host.UpdateLayout();
                    var track = sl.Template.FindName("PART_Track", sl) as Track;
                    if (track == null || track.Thumb == null) { report.AppendLine("FAIL knob seam: no track"); return false; }
                    double k = dpi / 96;
                    Point c = track.Thumb.TranslatePoint(new Point(track.Thumb.ActualWidth / 2, track.Thumb.ActualHeight / 2), host);
                    int pw = (int)Math.Ceiling(300 * k), ph = (int)Math.Ceiling(40 * k);
                    var rtb = new RenderTargetBitmap(pw, ph, dpi, dpi, PixelFormats.Pbgra32);
                    rtb.Render(host); rtb.Freeze();
                    strips.Add(rtb);
                    var px = new byte[pw * ph * 4];
                    rtb.CopyPixels(px, pw * 4, 0);
                    Func<int, int, int> lum = (x, y) => { int i = (y * pw + x) * 4; return (px[i] + px[i + 1] + px[i + 2]) / 3; };
                    int refX = (int)Math.Round((c.X - 20) * k), top = (int)Math.Floor((c.Y - 14) * k), bottom = (int)Math.Ceiling((c.Y + 14) * k);
                    int worst = 0, wx = 0, wy = 0;
                    for (int x = (int)Math.Round((c.X - 13) * k); x <= (int)Math.Floor(c.X * k); x++)
                        for (int y = Math.Max(0, top); y < Math.Min(ph, bottom); y++)
                        {
                            int d = lum(refX, y) - lum(x, y);
                            if (d > worst) { worst = d; wx = x; wy = y; }
                        }
                    string what = "knob seam " + (int)(k * 100) + "% at " + v + ": darkest drop " + worst;
                    if (worst > 24) { report.AppendLine("FAIL " + what + " at " + wx + "," + wy + " px (the track shows between tint and knob)"); ok = false; }
                    else report.AppendLine(what);
                }
            // One picture of every case, enlarged 4 times, for a look in the CI log.
            int sw = 0, sh = 0;
            foreach (var b in strips) { sw = Math.Max(sw, b.PixelWidth); sh += b.PixelHeight; }
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.NearestNeighbor);
                double y = 0;
                foreach (var b in strips) { dc.DrawImage(b, new Rect(0, y, b.PixelWidth * 4, b.PixelHeight * 4)); y += b.PixelHeight * 4; }
            }
            var all = new RenderTargetBitmap(sw * 4, sh * 4, 96, 96, PixelFormats.Pbgra32);
            all.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(all));
            using (var f = File.Create(Path.Combine(outDir, "pill-knobs.png"))) enc.Save(f);
            return ok;
        }

        static bool FitsShort(Mixer mixer, string outDir, StringBuilder report, string theme)
        {
            bool ok = true;
            var vm = mixer.Vm;
            var root = Detach(mixer.BuildPanel());
            // As in the window: the panel keeps its width and shrinks as a whole (Place sets this).
            root.Width = W - 40;
            root.HorizontalAlignment = HorizontalAlignment.Right;
            // Open: "" nothing, "out" the output list, "mic" the microphone's options (one list opens at a time).
            var cases = new[]
            {
                new { Full = 1440 / 1.75 - 48, Dpi = 1.75, Open = "", Name = "1440p" },
                new { Full = 1440 / 1.5 - 48, Dpi = 1.5, Open = "", Name = "1440p-at-150" },
                new { Full = 1440 / 1.75 - 48, Dpi = 1.75, Open = "out", Name = "1440p-outputs" },
                new { Full = 1440 / 1.75 - 48, Dpi = 1.75, Open = "mic", Name = "1440p-mic" },
                new { Full = 1080 / 1.75 - 48, Dpi = 1.75, Open = "", Name = "1080p" },
                new { Full = 1080 / 1.75 - 48, Dpi = 1.75, Open = "mic", Name = "1080p-mic" },
            };
            foreach (var c in cases)
            {
                // Max's Leanback screen: eight apps, more than fit at full size.
                var more = new List<AppVm>();
                for (int n = vm.Apps.Count; c.Dpi < 1.6 && n < 8; n++)
                {
                    var row = new AppVm(mixer, "extra" + n + ".exe", "", "App " + (n + 1));
                    row.Load(0.8, false);
                    row.CanRoute = true;
                    row.BuildRoutes(vm.Devices.ToList());
                    more.Add(row);
                    vm.Apps.Add(row);
                }
                vm.Media.Squeezed = false;
                vm.Mic.ShowOptions = c.Open == "mic";
                vm.ShowDevices = c.Open == "out";
                double planned = 0;
                for (int i = 0; i < 4; i++)
                {
                    Settle();
                    root.Measure(new Size(W, double.PositiveInfinity));
                    root.Arrange(new Rect(0, 0, W, root.DesiredSize.Height));
                    root.UpdateLayout();
                    planned = mixer.Fit(c.Full, c.Dpi);
                }
                Settle();
                root.Measure(new Size(W, double.PositiveInfinity));
                root.Arrange(new Rect(0, 0, W, root.DesiredSize.Height));
                root.UpdateLayout();
                double h = root.DesiredSize.Height;
                bool fits = h <= c.Full + 0.5;
                report.AppendLine("short screen " + theme + " " + c.Name + ": screen " + c.Full.ToString("0") + ", panel " + h.ToString("0") +
                                  " (planned " + planned.ToString("0") + "), shrunk to " + Math.Round(vm.PanelScale * 100) + "%, list " + vm.ListMax.ToString("0") +
                                  " for " + mixer.AppsHeight.ToString("0") + " of sliders, media card " + (vm.Media.Show ? "shown" : vm.Media.Wanted ? "folded away" : "none") +
                                  (fits ? "" : "  FAILED: the top would be cut off"));
                if (!fits) ok = false;
                // Leanback on a 1440p screen: every app's slider shows without scrolling (Max, 2026-12-14), and never
                // smaller than 125% of normal size.
                if (c.Name.StartsWith("1440p") && c.Open == "" && vm.ListMax + 1 < mixer.AppsHeight) { report.AppendLine("short screen " + theme + " 1440p: FAILED: the apps list still scrolls"); ok = false; }
                if (vm.PanelScale * c.Dpi < 1.25 - 0.01) { report.AppendLine("short screen " + theme + " " + c.Name + ": FAILED: shrunk below 125%"); ok = false; }
                // Room to spare should go to the media card: on the taller screen with the lists closed it stays.
                if (c.Name.StartsWith("1440p") && c.Open == "" && !vm.Media.Show) { report.AppendLine("short screen " + theme + " 1440p: FAILED: the media card folded away with room for it"); ok = false; }
                Save(root, W, Path.Combine(outDir, "mixer-175-" + c.Name + (theme == "dark" ? "-dark" : "") + ".png"), report);
                foreach (var row in more) vm.Apps.Remove(row);
            }
            vm.Mic.ShowOptions = false;
            vm.ShowDevices = false;
            vm.Media.Squeezed = false;
            vm.ListMax = 420;
            vm.PanelMax = double.PositiveInfinity;
            vm.PanelScale = 1;
            vm.Media.CardMin = 178;
            return ok;
        }

        static void Settle() { Stall.Settles++; Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { })); Stall.Settled++; }

        // Finds where a self-test that stops moving is stuck: every 20 s it writes what the main thread's dispatcher
        // ran since the last look (most frequent first), the carousel's layout counts and the last step started.
        // (Up to 1.56's first CI run a hang left nothing behind but a cancelled job.)
        static class Stall
        {
            public static volatile string Step = "";
            public static volatile int Settles, Settled;
            static readonly Dictionary<string, int> ran = new Dictionary<string, int>();
            static readonly object gate = new object();
            static readonly System.Reflection.FieldInfo methodField = typeof(DispatcherOperation).GetField("_method", BindingFlags.NonPublic | BindingFlags.Instance);

            public static void Start(string outDir)
            {
                Dispatcher.CurrentDispatcher.Hooks.OperationCompleted += delegate(object s, DispatcherHookEventArgs e)
                {
                    string name = e.Operation.Priority.ToString();
                    try
                    {
                        var m = methodField == null ? null : methodField.GetValue(e.Operation) as Delegate;
                        if (m != null) name += " " + (m.Method.DeclaringType != null ? m.Method.DeclaringType.Name + "." : "") + m.Method.Name;
                    }
                    catch { }
                    lock (gate) { int n; ran.TryGetValue(name, out n); ran[name] = n + 1; }
                };
                var t = new Thread(delegate()
                {
                    string file = Path.Combine(outDir, "selftest-stall.txt");
                    while (true)
                    {
                        Thread.Sleep(20000);
                        var sb = new StringBuilder();
                        sb.AppendLine(DateTime.UtcNow.ToString("HH:mm:ss") + " step: " + Step + "; settles started " + Settles + ", finished " + Settled +
                                      "; carousel measures " + Carousel.Measures + ", arranges " + Carousel.Arranges);
                        lock (gate)
                        {
                            foreach (var kv in ran.OrderByDescending(k => k.Value).Take(8)) sb.AppendLine("  " + kv.Value + "x " + kv.Key);
                            ran.Clear();
                        }
                        try { File.AppendAllText(file, sb.ToString()); } catch { }
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
        }

        static void Save(FrameworkElement root, double width0, string file, StringBuilder report)
        {
            Stall.Step = "drawing " + Path.GetFileName(file);
            // The report so far, so a run that stops partway (or hangs) shows how far it got.
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(file), "selftest.txt"), report + "(still running: drawing " + Path.GetFileName(file) + ")" + Environment.NewLine); } catch { }
            for (int i = 0; i < 3; i++)
            {
                Settle();
                root.Measure(new Size(width0, double.PositiveInfinity));
                root.Arrange(new Rect(0, 0, width0, root.DesiredSize.Height));
                root.UpdateLayout();
            }
            // The whole box, margins included (the panel's shadow lives in its margin).
            int width = (int)Math.Ceiling(width0), height = (int)Math.Ceiling(root.DesiredSize.Height);
            var rtb = new RenderTargetBitmap(Math.Max(1, width * 2), Math.Max(1, height * 2), 192, 192, PixelFormats.Pbgra32);
            rtb.Render(root);
            var behind = Application.Current.Resources["Bg"] as SolidColorBrush;
            Legibility.Check(root, rtb, Path.GetFileName(file), behind != null ? behind.Color : Colors.White);
            TextFit.Check(root, Path.GetFileName(file));
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(file)) enc.Save(f);
            report.AppendLine("rendered " + Path.GetFileName(file) + " " + width + "x" + height);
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

// ===========================================================================
// The Windows audio parts. Core Audio (mmdeviceapi.h, audiopolicy.h, endpointvolume.h), declared with
// only what Sound Mixer uses, each interface in its vtable order. Plus two parts of Windows that have
// no public header:
//   - IPolicyConfig: sets the default output (what Settings > Sound does). Stable since Windows 7.
//   - AudioPolicyConfig: sends one app to another output (Settings > Sound > Volume mixer > Output
//     device). Windows 10 1803 and later. The layout of this interface was worked out by the
//     EarTrumpet project (MIT licence, github.com/File-New-Project/EarTrumpet); thanks to them.
// Everything here runs on the app's UI thread.
// ===========================================================================

namespace SoundMixer
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropKey
    {
        public Guid Fmt;
        public int Pid;
        public PropKey(string fmt, int pid) { Fmt = new Guid(fmt); Pid = pid; }
    }

    // PROPVARIANT is 16 bytes on 32-bit Windows and 24 on 64-bit; this is 24 either way.
    [StructLayout(LayoutKind.Explicit)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort Vt;
        [FieldOffset(8)] public IntPtr Ptr;
        [FieldOffset(8)] public uint UInt;
        [FieldOffset(16)] public IntPtr Pad;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropKey key);
        [PreserveSig] int GetValue(ref PropKey key, out PropVariant value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int flags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long normal, out long minimum);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    // How a microphone test ended (None: not run yet, or still listening).
    enum MicVerdict { None, Works, Faint, Silent, Muted, LevelZero, Gone, Busy, Denied, NoAnswer }

    // The microphone test: opens the microphone for a few seconds, only when Test is clicked, and looks at how loud
    // it is. The sound stays in memory only, so it can be played back, until the options close or a new test starts.
    // It runs on a thread of its own, since a wireless dongle that's stuck can take seconds to answer (or never does).
    class MicTest
    {
        public const double LoudPeak = 0.015;     // about -36 dB: quiet speech into a headset is above it
        public const double SilentPeak = 0.0005;  // about -66 dB: a stuck dongle sends plain zeros
        const int ListenMs = 6000, AtLeastMs = 4000, BlockMs = 100, LoudBlocks = 3, AnswerMs = 8000;

        public readonly string Id;
        readonly object gate = new object();
        readonly Stopwatch age = Stopwatch.StartNew();
        volatile bool stop, opened;
        double peak;
        MicVerdict result = MicVerdict.None;

        public MicTest(string id)
        {
            Id = id ?? "";
            var t = new Thread(Run) { IsBackground = true, Name = "Microphone test" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        public void Stop() { stop = true; }

        // What it heard, as a WAV in memory (never a file); null until the test has ended.
        byte[] recording;
        public byte[] Recording { get { lock (gate) return recording; } }

        public static byte[] Wav(byte[] pcm, int length, int channels, int rate)
        {
            var ms = new MemoryStream(44 + length);
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + length); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate);
            w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(length); w.Write(pcm, 0, length);
            w.Flush();
            return ms.ToArray();
        }

        // How long a WAV made above plays.
        public static double WavMs(byte[] wav) { return (wav.Length - 44) * 1000.0 / Math.Max(1, BitConverter.ToInt32(wav, 28)); }

        // Adds a packet to the recording as 16-bit sound, at most two channels of it. data is null for silence.
        public static void Keep(MemoryStream to, byte[] data, int frames, int align, int bits, bool isFloat, int channels)
        {
            int keep = Math.Min(2, channels), step = bits / 8;
            for (int f = 0; f < frames; f++)
                for (int c = 0; c < keep; c++)
                {
                    double v = data == null ? 0 : Sample(data, f * align + c * step, bits, isFloat);
                    int n = v >= 1 ? 32767 : v <= -1 ? -32768 : v == v ? (int)(v * 32767) : 0;     // v != v: not a number
                    to.WriteByte((byte)n); to.WriteByte((byte)(n >> 8));
                }
        }

        static double Sample(byte[] data, int i, int bits, bool isFloat)
        {
            return isFloat && bits == 32 ? BitConverter.ToSingle(data, i)
                 : bits == 16 ? BitConverter.ToInt16(data, i) / 32768.0
                 : bits == 24 ? ((data[i] << 8 | data[i + 1] << 16 | data[i + 2] << 24) >> 8) / 8388608.0
                 : bits == 32 ? BitConverter.ToInt32(data, i) / 2147483648.0 : 0;
        }

        // The loudest since the last look, for the bar.
        public double TakePeak() { lock (gate) { double p = peak; peak = 0; return p; } }

        public MicVerdict Result
        {
            get
            {
                lock (gate) if (result != MicVerdict.None) return result;
                return !opened && age.ElapsedMilliseconds > AnswerMs ? MicVerdict.NoAnswer : MicVerdict.None;
            }
        }

        // Where a peak sits on the bar: -60 dB is empty, 0 dB is full.
        public static double Bar(double p) { return p <= 0.001 ? 0 : Math.Min(1, (20 * Math.Log10(p) + 60) / 60); }

        public static MicVerdict Judge(double loudest, int loudBlocks)
        {
            return loudBlocks >= LoudBlocks ? MicVerdict.Works : loudest < SilentPeak ? MicVerdict.Silent : MicVerdict.Faint;
        }

        static MicVerdict Refused(int hr)
        {
            switch (unchecked((uint)hr))
            {
                case 0x80070005: return MicVerdict.Denied;                      // Windows' microphone privacy switch
                case 0x88890004: case 0x80070490: return MicVerdict.Gone;       // unplugged, or no such device
                case 0x8889000A: case 0x88890017: return MicVerdict.Busy;       // held by one app (exclusive mode)
                default: return MicVerdict.NoAnswer;
            }
        }

        public static string Title(MicVerdict v)
        {
            switch (v)
            {
                case MicVerdict.Works: return "It works";
                case MicVerdict.Faint: return "Very quiet";
                case MicVerdict.Silent: return "No sound came through";
                case MicVerdict.Muted: return "It's muted";
                case MicVerdict.LevelZero: return "The level is at 0%";
                case MicVerdict.Gone: return "It disconnected";
                case MicVerdict.Busy: return "Another app is holding it";
                case MicVerdict.Denied: return "Windows is blocking it";
                case MicVerdict.NoAnswer: return "It didn't respond";
                default: return "Microphone test";
            }
        }

        public static string Detail(MicVerdict v, bool hold)
        {
            switch (v)
            {
                case MicVerdict.Works: return "Sound came through";
                case MicVerdict.Faint: return "Speak up, or raise the level";
                case MicVerdict.Silent: return "Try unplugging it and back in";
                case MicVerdict.Muted: return hold ? "Hold the shortcut while you speak" : "Turn it on, then test again";
                case MicVerdict.LevelZero: return "Raise the slider, then test again";
                case MicVerdict.Gone: return "Plug it back in, then test again";
                case MicVerdict.Busy: return "Close that app, then test again";
                case MicVerdict.Denied: return "Allow it in Windows' privacy settings";
                case MicVerdict.NoAnswer: return "Try unplugging it and back in";
                default: return "See if it picks up your voice";
            }
        }

        // The loudest sample in a packet, 0 to 1. Windows' shared format is 32-bit float on nearly every PC.
        public static double Loudest(byte[] data, int length, int bits, bool isFloat)
        {
            double top = 0;
            int step = bits / 8;
            for (int i = 0; step > 0 && i + step <= length; i += step)
            {
                double v = Math.Abs(Sample(data, i, bits, isFloat));
                if (v > top) top = v;     // a NaN never is
            }
            return Math.Min(1, top);
        }

        void Run()
        {
            MicVerdict v;
            try { v = Listen(); }
            catch (Exception ex) { Program.Log("Microphone test failed: " + ex.Message); v = MicVerdict.NoAnswer; }
            lock (gate) result = v;
        }

        MicVerdict Listen()
        {
            object en = null, client = null, service = null;
            IMMDevice dev = null;
            IAudioClient ac = null;
            IntPtr fmt = IntPtr.Zero;
            bool started = false;
            try
            {
                en = new MMDeviceEnumeratorCom();
                int hr = ((IMMDeviceEnumerator)en).GetDevice(Id, out dev);
                if (hr != 0 || dev == null) return MicVerdict.Gone;
                var iid = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
                hr = dev.Activate(ref iid, 23, IntPtr.Zero, out client);
                if (hr != 0 || client == null) return Fail("open", hr);
                ac = (IAudioClient)client;
                hr = ac.GetMixFormat(out fmt);
                if (hr != 0 || fmt == IntPtr.Zero) return Fail("format", hr);
                int channels = (ushort)Marshal.ReadInt16(fmt, 2), rate = Marshal.ReadInt32(fmt, 4);
                int tag = (ushort)Marshal.ReadInt16(fmt, 0), align = (ushort)Marshal.ReadInt16(fmt, 12), bits = (ushort)Marshal.ReadInt16(fmt, 14);
                bool isFloat = tag == 3 || tag == 0xFFFE && Marshal.ReadInt32(fmt, 24) == 3;
                hr = ac.Initialize(0, 0, 5000000, 0, fmt, IntPtr.Zero);     // shared with other apps, half a second of room
                if (hr != 0) return Fail("start", hr);
                iid = new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
                hr = ac.GetService(ref iid, out service);
                if (hr != 0 || service == null) return Fail("read", hr);
                var cap = (IAudioCaptureClient)service;
                if (stop) return MicVerdict.None;
                hr = ac.Start();
                if (hr != 0) return Fail("start", hr);
                started = opened = true;

                var clock = Stopwatch.StartNew();
                double loudest = 0, block = 0;
                int loud = 0;
                long blockEnd = BlockMs;
                byte[] buf = new byte[0];
                var kept = new MemoryStream();
                while (!stop && clock.ElapsedMilliseconds < ListenMs)
                {
                    Thread.Sleep(15);
                    uint next;
                    while ((hr = cap.GetNextPacketSize(out next)) == 0 && next > 0 && !stop)
                    {
                        IntPtr data; uint frames, flags; ulong a, b;
                        hr = cap.GetBuffer(out data, out frames, out flags, out a, out b);
                        if (hr != 0) break;
                        double p = 0;
                        if ((flags & 2) == 0 && data != IntPtr.Zero)        // 2: Windows says this packet is silence
                        {
                            int n = (int)frames * align;
                            if (buf.Length < n) buf = new byte[n];
                            Marshal.Copy(data, buf, 0, n);
                            p = Loudest(buf, n, bits, isFloat);
                            Keep(kept, buf, (int)frames, align, bits, isFloat, channels);
                        }
                        else Keep(kept, null, (int)frames, align, bits, isFloat, channels);
                        cap.ReleaseBuffer(frames);
                        if (p > block) block = p;
                        lock (gate) if (p > peak) peak = p;
                    }
                    if (hr < 0) return Fail("read", hr);
                    if (clock.ElapsedMilliseconds < blockEnd) continue;
                    blockEnd = clock.ElapsedMilliseconds + BlockMs;
                    if (block > loudest) loudest = block;
                    if (block >= LoudPeak) loud++;
                    block = 0;
                    if (loud >= LoudBlocks && clock.ElapsedMilliseconds >= AtLeastMs) break;
                }
                Array.Clear(buf, 0, buf.Length);
                if (stop) return MicVerdict.None;
                if (kept.Length > 0) { var wav = Wav(kept.GetBuffer(), (int)kept.Length, Math.Min(2, channels), rate); lock (gate) recording = wav; }
                return Judge(loudest, loud);
            }
            finally
            {
                if (started) { try { ac.Stop(); } catch { } }
                if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt);
                Audio.Release(service); Audio.Release(client); Audio.Release(dev); Audio.Release(en);
            }
        }

        static MicVerdict Fail(string step, int hr)
        {
            Program.Log("Microphone test: couldn't " + step + " it (0x" + hr.ToString("X8") + ").");
            return Refused(hr);
        }
    }

    [ComVisible(true), Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioEndpointVolumeCallback
    {
        [PreserveSig] int OnNotify(IntPtr data);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    class PolicyConfigCom { }

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetPropertyValue(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    // What kind of thing an output is, for its picture.
    enum DeviceKind { Speakers, Headphones, Screen, Other, Mic }

    class DeviceInfo
    {
        public string Id = "", Name = "", Short = "", Container = "";
        public DeviceKind Kind;
        public bool IsDefault;
        public float Volume;
        public bool Muted;
        public IAudioEndpointVolume Endpoint;   // may be null
        public IAudioMeterInformation Meter;    // may be null
    }

    class SessionInfo
    {
        public string Key = "", Path = "", Name = "", Instance = "", DeviceId = "", Aumid = "";
        public string Sound = "";  // what the app calls its sound; not always an app's name (Glyphs.RowName)
        public uint Pid;
        public bool System, Active;
        public float Volume;
        public bool Muted;
        public ISimpleAudioVolume Simple;
        public IAudioMeterInformation Meter;
        public WebApps.App Web;   // a web app running in a separate copy of its browser (it has its own row)
    }

    // Some apps play part of their sound from a helper program in their own folder: Steam's windows are drawn, and
    // heard, by steamwebhelper.exe. A helper belongs to its app's row, so an app has one slider.
    static class Helpers
    {
        static readonly Dictionary<string, string> known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // The app a helper belongs to: "steam.exe" for "steamwebhelper.exe", when it's in one of the folders the
        // helper is in. Any other program is its own.
        public static string Owner(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            string owner;
            lock (known) if (known.TryGetValue(path, out owner)) return owner;
            owner = path;
            try
            {
                string app = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(path), @"[\s._-]*(?:web)?[\s._-]*helper$", "",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (app.Length > 1 && app.Length < Path.GetFileNameWithoutExtension(path).Length)
                {
                    string dir = Path.GetDirectoryName(path);
                    for (int i = 0; i < 5 && !string.IsNullOrEmpty(dir); i++, dir = Path.GetDirectoryName(dir))
                    {
                        string exe = Path.Combine(dir, app + ".exe");
                        if (File.Exists(exe)) { owner = exe; break; }
                    }
                }
            }
            catch { }
            lock (known) known[path] = owner;
            return owner;
        }

        internal static string SelfCheck(string folder)
        {
            string root = Path.Combine(folder, "helper-check"), deep = Path.Combine(root, "bin", "cef", "cef.win64");
            try
            {
                Directory.CreateDirectory(deep);
                File.WriteAllText(Path.Combine(root, "steam.exe"), "");
                string steam = Path.Combine(root, "steam.exe");
                var rows = new[] {
                    new[] { Path.Combine(deep, "steamwebhelper.exe"), steam },
                    new[] { Path.Combine(deep, "Steam Helper.exe"), steam },
                    new[] { steam, steam },
                    new[] { Path.Combine(deep, "otherhelper.exe"), Path.Combine(deep, "otherhelper.exe") },
                    new[] { Path.Combine(deep, "helper.exe"), Path.Combine(deep, "helper.exe") } };
                foreach (var r in rows)
                    if (!string.Equals(Owner(r[0]), r[1], StringComparison.OrdinalIgnoreCase)) return Path.GetFileName(r[0]) + " went to " + Owner(r[0]);
                return "";
            }
            catch (Exception ex) { return ex.Message; }
            finally { try { Directory.Delete(root, true); } catch { } }
        }
    }

    static class Audio
    {
        public const int Render = 0, Capture = 1;
        const int DEVICE_STATE_ACTIVE = 1, CLSCTX_ALL = 23, STGM_READ = 0;
        const ushort VT_LPWSTR = 31, VT_UI4 = 19;
        static Guid IID_EndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static Guid IID_Meter = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        static Guid IID_SessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        public static Guid Context = new Guid("2E6B1C4A-3F5D-4B8E-9A61-7C0D5E2F8B13"); // marks changes made by Sound Mixer

        static readonly PropKey FriendlyName = new PropKey("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static readonly PropKey DeviceDesc = new PropKey("a45c254e-df1c-4efd-8020-67d146a850e0", 2);
        static readonly PropKey FormFactor = new PropKey("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 0);

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);

        static IMMDeviceEnumerator enumerator;
        static IMMDeviceEnumerator En
        {
            get
            {
                if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                return enumerator;
            }
        }

        public static void Release(object o)
        {
            try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch { }
        }

        public static string DefaultId(int flow)
        {
            IMMDevice d = null;
            try
            {
                if (En.GetDefaultAudioEndpoint(flow, 1, out d) != 0 || d == null) return "";
                string id;
                return d.GetId(out id) == 0 && id != null ? id : "";
            }
            catch { return ""; }
            finally { Release(d); }
        }

        // Each microphone that is plugged in and turned on, with its volume control (released afterwards).
        public static void ForEachCapture(Action<string, IAudioEndpointVolume> act)
        {
            IMMDeviceCollection col = null;
            try
            {
                if (En.EnumAudioEndpoints(Capture, DEVICE_STATE_ACTIVE, out col) != 0 || col == null) return;
                int n;
                col.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice dev;
                    if (col.Item(i, out dev) != 0 || dev == null) continue;
                    object o = null;
                    try
                    {
                        string id;
                        if (dev.GetId(out id) != 0 || id == null) continue;
                        if (dev.Activate(ref IID_EndpointVolume, CLSCTX_ALL, IntPtr.Zero, out o) == 0 && o != null) act(id, (IAudioEndpointVolume)o);
                    }
                    catch (Exception ex) { Program.Log("Couldn't reach a microphone: " + ex.Message); }
                    finally { Release(o); Release(dev); }
                }
            }
            catch (Exception ex) { Program.Log("Couldn't list microphones: " + ex.Message); }
            finally { Release(col); }
        }

        // The outputs (or inputs) that are plugged in and turned on. With full=false only the id, name and kind are read.
        public static List<DeviceInfo> Devices(int flow, bool full)
        {
            var list = new List<DeviceInfo>();
            IMMDeviceCollection col = null;
            string def = DefaultId(flow);
            try
            {
                if (En.EnumAudioEndpoints(flow, DEVICE_STATE_ACTIVE, out col) != 0 || col == null) return list;
                int n;
                col.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice dev;
                    if (col.Item(i, out dev) != 0 || dev == null) continue;
                    try
                    {
                        var info = new DeviceInfo();
                        string id;
                        if (dev.GetId(out id) != 0 || id == null) continue;
                        info.Id = id;
                        info.IsDefault = id == def;
                        ReadNames(dev, info, flow);
                        if (full)
                        {
                            object o;
                            if (dev.Activate(ref IID_EndpointVolume, CLSCTX_ALL, IntPtr.Zero, out o) == 0 && o != null)
                            {
                                info.Endpoint = (IAudioEndpointVolume)o;
                                info.Endpoint.GetMasterVolumeLevelScalar(out info.Volume);
                                info.Endpoint.GetMute(out info.Muted);
                            }
                            if (dev.Activate(ref IID_Meter, CLSCTX_ALL, IntPtr.Zero, out o) == 0 && o != null) info.Meter = (IAudioMeterInformation)o;
                        }
                        list.Add(info);
                    }
                    catch (Exception ex) { Program.Log("Couldn't read an audio device: " + ex.Message); }
                    finally { Release(dev); }
                }
            }
            catch (Exception ex) { Program.Log("Couldn't list audio devices: " + ex.Message); }
            finally { Release(col); }
            if (flow == Render) MarkHeadsets(list);
            return list;
        }

        // Many headsets (Logitech's PRO X 2, for one) call their output plain speakers. A headset is one piece of
        // hardware with both an output and a microphone, so an output whose device also has a microphone is a
        // headset. Not the PC's own sound chip (its built-in speakers and mic share the computer's own container),
        // and not a screen.
        const string ComputerContainer = "{00000000-0000-0000-ffff-ffffffffffff}";
        static HashSet<string> micContainers;
        static DateTime micContainersAt;

        static void MarkHeadsets(List<DeviceInfo> outputs)
        {
            if (!outputs.Any(d => d.Kind == DeviceKind.Speakers || d.Kind == DeviceKind.Other)) return;
            if (micContainers == null || (DateTime.UtcNow - micContainersAt).TotalSeconds > 10)
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                IMMDeviceCollection col = null;
                try
                {
                    if (En.EnumAudioEndpoints(Capture, DEVICE_STATE_ACTIVE, out col) == 0 && col != null)
                    {
                        int n; col.GetCount(out n);
                        for (int i = 0; i < n; i++)
                        {
                            IMMDevice dev;
                            if (col.Item(i, out dev) != 0 || dev == null) continue;
                            IPropertyStore store = null;
                            try { if (dev.OpenPropertyStore(STGM_READ, out store) == 0 && store != null) { string c = ReadGuid(store, ContainerId); if (c.Length > 0) set.Add(c); } }
                            catch { }
                            finally { Release(store); Release(dev); }
                        }
                    }
                }
                catch { }
                finally { Release(col); }
                micContainers = set; micContainersAt = DateTime.UtcNow;
            }
            foreach (var d in outputs)
                if ((d.Kind == DeviceKind.Speakers || d.Kind == DeviceKind.Other) && d.Container.Length > 0 &&
                    !string.Equals(d.Container, ComputerContainer, StringComparison.OrdinalIgnoreCase) && micContainers.Contains(d.Container))
                    d.Kind = DeviceKind.Headphones;
        }

        static readonly PropKey ContainerId = new PropKey("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);
        const ushort VT_CLSID = 72;

        static string ReadGuid(IPropertyStore store, PropKey key)
        {
            var pv = new PropVariant();
            try
            {
                if (store.GetValue(ref key, out pv) != 0) return "";
                if (pv.Vt != VT_CLSID || pv.Ptr == IntPtr.Zero) return "";
                var g = (Guid)Marshal.PtrToStructure(pv.Ptr, typeof(Guid));
                return g.ToString("B").ToLowerInvariant();
            }
            catch { return ""; }
            finally { try { PropVariantClear(ref pv); } catch { } }
        }

        static void ReadNames(IMMDevice dev, DeviceInfo info, int flow)
        {
            IPropertyStore store = null;
            try
            {
                if (dev.OpenPropertyStore(STGM_READ, out store) != 0 || store == null) return;
                info.Name = ReadString(store, FriendlyName);
                info.Short = ReadString(store, DeviceDesc);
                info.Container = ReadGuid(store, ContainerId);
                uint ff = ReadUInt(store, FormFactor, 10);
                if (flow == Capture) info.Kind = DeviceKind.Mic;
                else if (ff == 3 || ff == 5 || ff == 6) info.Kind = DeviceKind.Headphones;
                else if (ff == 9) info.Kind = DeviceKind.Screen;
                else if (ff == 1) info.Kind = DeviceKind.Speakers;
                else info.Kind = DeviceKind.Other;
                // Headsets often report themselves as plain speakers; their names give them away.
                string lower = (info.Name + " " + info.Short).ToLowerInvariant();
                if (info.Kind != DeviceKind.Mic && (lower.Contains("headphone") || lower.Contains("headset") || lower.Contains("earbud") || lower.Contains("airpods") || lower.Contains("buds")))
                    info.Kind = DeviceKind.Headphones;
            }
            catch { }
            finally { Release(store); }
            if (info.Name.Length == 0) info.Name = info.Short.Length > 0 ? info.Short : "Audio device";
        }

        static string ReadString(IPropertyStore store, PropKey key)
        {
            var pv = new PropVariant();
            try
            {
                if (store.GetValue(ref key, out pv) != 0) return "";
                return pv.Vt == VT_LPWSTR && pv.Ptr != IntPtr.Zero ? (Marshal.PtrToStringUni(pv.Ptr) ?? "") : "";
            }
            catch { return ""; }
            finally { try { PropVariantClear(ref pv); } catch { } }
        }

        static uint ReadUInt(IPropertyStore store, PropKey key, uint fallback)
        {
            var pv = new PropVariant();
            try
            {
                if (store.GetValue(ref key, out pv) != 0) return fallback;
                return pv.Vt == VT_UI4 ? pv.UInt : fallback;
            }
            catch { return fallback; }
            finally { try { PropVariantClear(ref pv); } catch { } }
        }

        // Rows nobody needs: Sound Mixer itself (its volume-change sound gives it a session), the other
        // Oyster Toolkit apps, and script hosts like PowerShell, which only make sound while a helper or
        // installer script runs in the background.
        static readonly string[] ToolkitFolders = { "AutoZoom", "FocusGuard", "GameMode", "LeanbackMode",
            "MediaTabJump", "SoundMixer", "StartupMinimizer", "OysterToolkit", "WindowTabs" };
        static readonly string[] ScriptHosts = { "powershell.exe", "pwsh.exe", "cmd.exe", "conhost.exe",
            "wscript.exe", "cscript.exe" };
        static uint selfPid = (uint)Process.GetCurrentProcess().Id;

        static bool Hidden(uint pid, string path)
        {
            if (pid == selfPid) return true;
            string exe = System.IO.Path.GetFileName(path);
            foreach (var h in ScriptHosts) if (string.Equals(exe, h, StringComparison.OrdinalIgnoreCase)) return true;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var f in ToolkitFolders)
            {
                string dir = System.IO.Path.Combine(local, f) + System.IO.Path.DirectorySeparatorChar;
                if (path.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // Every app with sound on any output (sessions that haven't ended).
        public static List<SessionInfo> Sessions(List<DeviceInfo> outputs)
        {
            var list = new List<SessionInfo>();
            foreach (var d in outputs)
            {
                IMMDevice dev = null;
                IAudioSessionManager2 mgr = null;
                IAudioSessionEnumerator en = null;
                try
                {
                    if (En.GetDevice(d.Id, out dev) != 0 || dev == null) continue;
                    object o;
                    if (dev.Activate(ref IID_SessionManager2, CLSCTX_ALL, IntPtr.Zero, out o) != 0 || o == null) continue;
                    mgr = (IAudioSessionManager2)o;
                    if (mgr.GetSessionEnumerator(out en) != 0 || en == null) continue;
                    int n;
                    en.GetCount(out n);
                    for (int i = 0; i < n; i++)
                    {
                        IAudioSessionControl2 c;
                        if (en.GetSession(i, out c) != 0 || c == null) continue;
                        bool keep = false;
                        try
                        {
                            int state;
                            c.GetState(out state);
                            if (state == 2) continue; // ended
                            var s = new SessionInfo();
                            s.DeviceId = d.Id;
                            s.Active = state == 1;
                            c.GetProcessId(out s.Pid);
                            s.System = c.IsSystemSoundsSession() == 0;
                            string inst;
                            c.GetSessionInstanceIdentifier(out inst);
                            s.Instance = inst ?? "";
                            // System sounds stays with Windows' own mixer; Max asked not to see it here.
                            if (s.System) continue;
                            else
                            {
                                if (s.Pid == 0) continue;
                                s.Path = Procs.ImagePath(s.Pid);
                                if (s.Path.Length == 0) continue; // the app has closed
                                if (Hidden(s.Pid, s.Path)) continue;
                                s.Path = Helpers.Owner(s.Path);
                                s.Key = System.IO.Path.GetFileName(s.Path).ToLowerInvariant();
                                // Store apps (and the helpers they start, like the WebView2 behind Microsoft Teams) go by
                                // their app, as Windows' volume mixer lists them. Settings is left out there, so here too.
                                string aumid = Procs.AppId(s.Pid);
                                if (aumid.IndexOf("immersivecontrolpanel", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                if (aumid.Length > 0) { s.Aumid = aumid; s.Key = "app:" + aumid.ToLowerInvariant(); }
                                string dn;
                                if (c.GetDisplayName(out dn) == 0 && !string.IsNullOrEmpty(dn)) s.Sound = dn;
                                // A web app given its own slider: the browser copy it runs in goes by the app.
                                var web = aumid.Length == 0 ? WebApps.ForProcess(s.Pid, s.Path) : null;
                                if (web != null) { s.Web = web; s.Key = web.Key; s.Name = web.Name; }
                            }
                            s.Simple = (ISimpleAudioVolume)c;
                            s.Simple.GetMasterVolume(out s.Volume);
                            s.Simple.GetMute(out s.Muted);
                            s.Meter = (IAudioMeterInformation)c;
                            list.Add(s);
                            keep = true;
                        }
                        catch { }
                        finally { if (!keep) Release(c); }
                    }
                }
                catch (Exception ex) { Program.Log("Couldn't list the apps playing on " + d.Name + ": " + ex.Message); }
                finally { Release(en); Release(mgr); Release(dev); }
            }
            return list;
        }

        public static void SetDefault(string id)
        {
            object pc = null;
            try
            {
                pc = new PolicyConfigCom();
                var cfg = (IPolicyConfig)pc;
                for (int role = 0; role < 3; role++) cfg.SetDefaultEndpoint(id, role);
            }
            catch (Exception ex) { Program.Log("Couldn't change the default device: " + ex.Message); }
            finally { Release(pc); }
        }

        public static float Peak(IAudioMeterInformation m)
        {
            if (m == null) return 0;
            try { float p; return m.GetPeakValue(out p) == 0 ? p : 0; } catch { return 0; }
        }

        // Opens the endpoint volume of one device (the microphone row uses it).
        public static DeviceInfo Default(int flow)
        {
            string id = DefaultId(flow);
            if (id.Length == 0) return null;
            foreach (var d in Devices(flow, true)) { if (d.Id == id) return d; Release(d.Endpoint); Release(d.Meter); }
            return null;
        }
    }

    // ======================================================================
    // Sending one app to another output (AudioPolicyConfig, no public header)
    // ======================================================================

    static class Routing
    {
        [DllImport("combase.dll", PreserveSig = true)] static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", PreserveSig = true)] static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string s, int length, out IntPtr hstring);
        [DllImport("combase.dll", PreserveSig = true)] static extern int WindowsDeleteString(IntPtr hstring);
        [DllImport("combase.dll", PreserveSig = true)] static extern IntPtr WindowsGetStringRawBuffer(IntPtr hstring, out uint length);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int SetFn(IntPtr self, uint pid, int flow, int role, IntPtr deviceId);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int GetFn(IntPtr self, uint pid, int flow, int role, out IntPtr deviceId);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int ClearFn(IntPtr self);

        // IUnknown (3) + IInspectable (3) + 19 methods Sound Mixer doesn't use, then these (Set, Get, ClearAll).
        const int SlotSet = 25, SlotGet = 26, SlotClear = 27;
        const string Prefix = @"\\?\SWD#MMDEVAPI#";
        const string RenderSuffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";

        static IntPtr factory = IntPtr.Zero;
        static bool tried;
        static SetFn set;
        static GetFn get;
        static ClearFn clear;

        public static bool Available { get { Init(); return factory != IntPtr.Zero; } }

        static void Init()
        {
            if (tried) return;
            tried = true;
            IntPtr name = IntPtr.Zero;
            try
            {
                const string cls = "Windows.Media.Internal.AudioPolicyConfig";
                if (WindowsCreateString(cls, cls.Length, out name) != 0) return;
                // Windows 11 and Windows 10 21H2+ use the first; older Windows 10 the second.
                foreach (var iid in new[] { "ab3d4648-e242-459f-b02f-541c70306324", "2a59116d-6c4f-45e0-a74f-707e3fef9258" })
                {
                    Guid g = new Guid(iid);
                    IntPtr f;
                    if (RoGetActivationFactory(name, ref g, out f) == 0 && f != IntPtr.Zero)
                    {
                        factory = f;
                        IntPtr vtbl = Marshal.ReadIntPtr(f);
                        set = (SetFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtbl, SlotSet * IntPtr.Size), typeof(SetFn));
                        get = (GetFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtbl, SlotGet * IntPtr.Size), typeof(GetFn));
                        clear = (ClearFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtbl, SlotClear * IntPtr.Size), typeof(ClearFn));
                        return;
                    }
                }
                Program.Log("Sending single apps to another output isn't available on this version of Windows.");
            }
            catch (Exception ex) { Program.Log("Per-app output isn't available: " + ex.Message); factory = IntPtr.Zero; }
            finally { if (name != IntPtr.Zero) WindowsDeleteString(name); }
        }

        // The output an app is set to ("" = it follows the default).
        public static string Get(uint pid)
        {
            Init();
            if (factory == IntPtr.Zero) return "";
            IntPtr h = IntPtr.Zero;
            try
            {
                if (get(factory, pid, Audio.Render, 1, out h) != 0 || h == IntPtr.Zero) return "";
                uint len;
                IntPtr raw = WindowsGetStringRawBuffer(h, out len);
                string s = raw == IntPtr.Zero ? "" : Marshal.PtrToStringUni(raw, (int)len);
                return Unwrap(s);
            }
            catch { return ""; }
            finally { if (h != IntPtr.Zero) WindowsDeleteString(h); }
        }

        // Sends an app's sound to a device ("" = back to the default).
        public static bool Set(uint pid, string deviceId)
        {
            Init();
            if (factory == IntPtr.Zero) return false;
            IntPtr h = IntPtr.Zero;
            try
            {
                if (!string.IsNullOrEmpty(deviceId))
                {
                    string full = Prefix + deviceId + RenderSuffix;
                    if (WindowsCreateString(full, full.Length, out h) != 0) return false;
                }
                int a = set(factory, pid, Audio.Render, 0, h);
                int b = set(factory, pid, Audio.Render, 1, h);
                return a == 0 && b == 0;
            }
            catch (Exception ex) { Program.Log("Couldn't change an app's output: " + ex.Message); return false; }
            finally { if (h != IntPtr.Zero) WindowsDeleteString(h); }
        }

        // What Windows' own "Reset" in its volume mixer does for outputs: no app keeps an output of its own, including
        // apps that aren't running (Windows remembers those too).
        public static bool ClearAll()
        {
            Init();
            if (factory == IntPtr.Zero || clear == null) return false;
            try { return clear(factory) == 0; }
            catch (Exception ex) { Program.Log("Couldn't reset the apps' outputs: " + ex.Message); return false; }
        }

        static string Unwrap(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) s = s.Substring(Prefix.Length);
            int hash = s.IndexOf('#');
            if (hash >= 0) s = s.Substring(0, hash);
            return s;
        }
    }

    // ======================================================================
    // Processes
    // ======================================================================

    static class Procs
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        delegate bool EnumProc(IntPtr hwnd, IntPtr param);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr param);

        static readonly Dictionary<uint, Memo> cache = new Dictionary<uint, Memo>();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
        static readonly Dictionary<uint, Memo> appIds = new Dictionary<uint, Memo>();

        // The Store app a process belongs to ("MSTeams_8wekyb3d8bbwe!MSTeams"), or "" for an ordinary program.
        public static string AppId(uint pid)
        {
            Memo hit;
            long born = Started(pid);
            lock (appIds) if (appIds.TryGetValue(pid, out hit) && Fresh(hit, born, 20)) return hit.Value;
            string id = "";
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(512);
                    int len = sb.Capacity;
                    if (GetApplicationUserModelId(h, ref len, sb) == 0) id = sb.ToString();
                }
                catch { }
                finally { CloseHandle(h); }
            }
            lock (appIds)
            {
                if (appIds.Count > 400) appIds.Clear();
                appIds[pid] = Note(born, id);
            }
            return id;
        }

        public static string ImagePath(uint pid)
        {
            Memo hit;
            long born = Started(pid);
            lock (cache) if (cache.TryGetValue(pid, out hit) && Fresh(hit, born, 20)) return hit.Value;
            string path = "";
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref size)) path = sb.ToString(0, size);
                }
                finally { CloseHandle(h); }
            }
            lock (cache)
            {
                if (cache.Count > 400) cache.Clear();
                cache[pid] = Note(born, path);
            }
            return path;
        }

        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int infoClass, IntPtr info, int length, out int returned);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);

        // When the process with this id started (0 if Windows won't say). Windows soon hands a closed process's id to
        // a new one, so what's remembered for an id is only used for the same process: on a test PC a browser copy's
        // command line was remembered for another browser process that got its id, so the copy itself was never
        // closed and the other was taken for it (CI, 2026-12-17). Focus Guard had the same trouble with names.
        public static long Started(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return 0;
            try { long c, e, k, u; return GetProcessTimes(h, out c, out e, out k, out u) ? c : 0; }
            finally { CloseHandle(h); }
        }

        // What's remembered about a process: when it was looked up, which process it was (its start time), and the answer.
        sealed class Memo { public DateTime At; public long Born; public string Value; }
        static Memo Note(long born, string value) { return new Memo { At = DateTime.UtcNow, Born = born, Value = value }; }
        static bool Fresh(Memo m, long born, int seconds) { return m.Born == born && born != 0 && (DateTime.UtcNow - m.At).TotalSeconds < seconds; }
        static readonly Dictionary<uint, Memo> lines = new Dictionary<uint, Memo>();

        // The process that started this one (0 if Windows won't say).
        public static uint ParentPid(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return 0;
            int size = IntPtr.Size * 6;   // PROCESS_BASIC_INFORMATION
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                int got;
                if (NtQueryInformationProcess(h, 0, buf, size, out got) != 0) return 0;
                return (uint)Marshal.ReadIntPtr(buf, IntPtr.Size * 5).ToInt64();   // InheritedFromUniqueProcessId
            }
            catch { return 0; }
            finally { Marshal.FreeHGlobal(buf); CloseHandle(h); }
        }

        // A process's command line ("" if Windows won't say). Windows 8.1 and later.
        public static string CommandLine(uint pid)
        {
            Memo hit;
            long born = Started(pid);
            lock (lines) if (lines.TryGetValue(pid, out hit) && Fresh(hit, born, 30)) return hit.Value;
            string text = "";
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h != IntPtr.Zero)
            {
                IntPtr buf = IntPtr.Zero;
                try
                {
                    int need;
                    NtQueryInformationProcess(h, 60, IntPtr.Zero, 0, out need);   // ProcessCommandLineInformation
                    if (need > 0 && need < 1 << 20)
                    {
                        buf = Marshal.AllocHGlobal(need);
                        int got;
                        if (NtQueryInformationProcess(h, 60, buf, need, out got) == 0)
                        {
                            int len = (ushort)Marshal.ReadInt16(buf);             // UNICODE_STRING: Length in bytes,
                            IntPtr str = Marshal.ReadIntPtr(buf, IntPtr.Size);   // then (aligned) the text
                            if (len > 0 && str != IntPtr.Zero) text = Marshal.PtrToStringUni(str, len / 2);
                        }
                    }
                }
                catch { }
                finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); CloseHandle(h); }
            }
            // A process just starting or just ending can have none yet: that answer isn't kept, or a browser copy asked
            // about too early would go unseen for half a minute.
            if (text.Length == 0) return text;
            lock (lines)
            {
                if (lines.Count > 400) lines.Clear();
                lines[pid] = Note(born, text);
            }
            return text;
        }

        // The process of the window in front (Store apps: the app inside ApplicationFrameHost).
        public static uint ForegroundPid()
        {
            IntPtr w = GetForegroundWindow();
            if (w == IntPtr.Zero) return 0;
            uint pid;
            GetWindowThreadProcessId(w, out pid);
            if (System.IO.Path.GetFileName(ImagePath(pid)).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                uint inner = 0;
                EnumChildWindows(w, delegate(IntPtr c, IntPtr p)
                {
                    uint cp;
                    GetWindowThreadProcessId(c, out cp);
                    if (cp != pid) { inner = cp; return false; }
                    return true;
                }, IntPtr.Zero);
                if (inner != 0) pid = inner;
            }
            return pid;
        }

        // The program of the window in front. Store apps run inside ApplicationFrameHost; look past it.
        public static string ForegroundPath()
        {
            IntPtr w = GetForegroundWindow();
            if (w == IntPtr.Zero) return "";
            uint pid;
            GetWindowThreadProcessId(w, out pid);
            string path = ImagePath(pid);
            if (System.IO.Path.GetFileName(path).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                string inner = "";
                EnumChildWindows(w, delegate(IntPtr c, IntPtr p)
                {
                    uint cp;
                    GetWindowThreadProcessId(c, out cp);
                    if (cp != pid) { inner = ImagePath(cp); return false; }
                    return true;
                }, IntPtr.Zero);
                if (inner.Length > 0) path = inner;
            }
            return path;
        }
    }

    // ======================================================================
    // Web apps with a slider of their own
    // ======================================================================
    //
    // Chrome, Edge and Brave play every tab and every installed web app through one audio process, so Windows
    // (and so the mixer) hears them all as one app. Right-click the browser's row for "Give <web app> its own
    // slider": the web app then runs in a separate copy of its browser, with a settings folder of its own
    // (WebApps\<id>\Profile next to this program), which Windows hears as an app of its own. Its Start menu,
    // desktop and taskbar shortcuts are pointed at that copy, and put back as they were if you move it back.
    // The web address comes from the browser's own record of the app (or a short list of well-known ones);
    // nothing goes online.

    static class WebApps
    {
        public class App
        {
            public string Id = "", Name = "", Url = "", Browser = "", Icon = "", AppId = "", Aumid = "";
            public bool Auto;   // split by "Split all installed web apps": moved back when that's turned off
            public bool Awake;  // its copy was told to never put the app's site to sleep (once: taking it off the list there sticks)
            public bool InCopy; // installed as a web app inside its own copy too, so sites don't offer to install it
            public List<string> Links = new List<string>();   // path>target>args>aumid>icon, as each shortcut was
            public string Folder { get { return Path.Combine(Root, Id); } }
            // The browser names its windows on the taskbar after this folder's name, so it's the app's own id.
            public string Profile { get { return Path.Combine(Folder, Id); } }
            public string Key { get { return "web:" + Id; } }
            public string Args { get { return "--user-data-dir=\"" + Profile + "\" --app=\"" + Url + "\" --no-first-run --no-default-browser-check"; } }
            public string BrowserName { get { return File.Exists(Browser) ? Glyphs.AppName(Browser) : "the browser"; } }
        }

        // A web app installed in a browser (from its shortcut).
        // Aumid and Url are set for one installed like a Store app (Edge can do that): it has no shortcut of its
        // own, its manifest gives its address, and its Start menu entry and pin belong to Windows.
        public class Installed { public string Name = "", Browser = "", AppId = "", ProfileDir = "", Icon = "", Link = "", Aumid = "", Url = ""; }

        public static string Root { get { return Path.Combine(Program.Dir, "WebApps"); } }
        static readonly string[] Browsers = { "chrome.exe", "msedge.exe", "brave.exe" };

        public static bool IsBrowser(string pathOrKey)
        {
            string f = Path.GetFileName(pathOrKey ?? "").ToLowerInvariant();
            return Array.IndexOf(Browsers, f) >= 0;
        }

        // ---- the web apps that have their own slider

        static List<App> apps;
        static DateTime readAt;
        static readonly object gate = new object();

        public static List<App> All()
        {
            lock (gate)
            {
                if (apps != null && (DateTime.UtcNow - readAt).TotalSeconds < 5) return apps;
                var list = new List<App>();
                try
                {
                    if (Directory.Exists(Root))
                        foreach (var dir in Directory.GetDirectories(Root))
                        {
                            var d = Ini.Read(Path.Combine(dir, "app.ini"));
                            if (d.Count == 0) continue;
                            var a = new App
                            {
                                Id = Path.GetFileName(dir), Name = Ini.Get(d, "Name", ""), Url = Ini.Get(d, "Url", ""), Browser = Ini.Get(d, "Browser", ""),
                                Icon = Ini.Get(d, "Icon", ""), AppId = Ini.Get(d, "AppId", ""), Aumid = Ini.Get(d, "Aumid", ""),
                                Auto = Ini.Bool(d, "Auto", false), InCopy = Ini.Bool(d, "InCopy", false), Awake = Ini.Bool(d, "Awake", false)
                            };
                            for (int i = 0; i < 16; i++) { string l = Ini.Get(d, "Link" + i, ""); if (l.Length > 0) a.Links.Add(l); }
                            if (a.Name.Length > 0 && a.Url.Length > 0) list.Add(a);
                        }
                }
                catch { }
                apps = list;
                readAt = DateTime.UtcNow;
                return apps;
            }
        }

        static void Save(App a)
        {
            var lines = new List<string>
            {
                "# A web app with its own slider in Sound Mixer. Delete this folder (with the app closed) to forget it.",
                "Name=" + a.Name, "Url=" + a.Url, "Browser=" + a.Browser, "Icon=" + a.Icon, "AppId=" + a.AppId, "Aumid=" + a.Aumid
            };
            if (a.Auto) lines.Add("Auto=true");
            if (a.InCopy) lines.Add("InCopy=true");
            if (a.Awake) lines.Add("Awake=true");
            for (int i = 0; i < a.Links.Count; i++) lines.Add("Link" + i + "=" + a.Links[i]);
            Directory.CreateDirectory(a.Folder);
            File.WriteAllLines(Path.Combine(a.Folder, "app.ini"), lines.ToArray());
            lock (gate) apps = null;
        }

        static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        public static ImageSource IconOf(App a)
        {
            if (a == null || a.Icon.Length == 0) return null;
            lock (icons)
            {
                ImageSource hit;
                if (icons.TryGetValue(a.Icon, out hit)) return hit;
                hit = Glyphs.ExtractIcon(a.Icon);
                icons[a.Icon] = hit;
                return hit;
            }
        }

        // The web app a browser process (or the audio process under it) runs, or null. It goes by the settings
        // folder on the browser's command line, which the browser's helper processes don't always repeat, so it
        // also looks at the process that started it.
        // Remembered with the process's start time: Windows soon hands a closed process's id to a new one.
        static readonly Dictionary<uint, KeyValuePair<DateTime, App>> byPid = new Dictionary<uint, KeyValuePair<DateTime, App>>();
        static readonly Dictionary<uint, long> byPidBorn = new Dictionary<uint, long>();

        public static App ForProcess(uint pid, string path)
        {
            if (pid == 0 || !IsBrowser(path)) return null;
            var all = All();
            if (all.Count == 0) return null;
            long born = Procs.Started(pid);
            lock (byPid)
            {
                KeyValuePair<DateTime, App> hit;
                long was;
                if (byPid.TryGetValue(pid, out hit) && byPidBorn.TryGetValue(pid, out was) && was == born && born != 0
                    && (DateTime.UtcNow - hit.Key).TotalSeconds < 30) return hit.Value;
            }
            App match = null;
            string root = Root + "\\";
            uint p = pid;
            for (int depth = 0; depth < 4 && p != 0; depth++)
            {
                string cl = Procs.CommandLine(p);
                int at = cl.IndexOf(root, StringComparison.OrdinalIgnoreCase);
                if (at >= 0)
                {
                    string rest = cl.Substring(at + root.Length);
                    int end = rest.IndexOfAny(new[] { '\\', '"', ' ' });
                    string id = end < 0 ? rest : rest.Substring(0, end);
                    match = all.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                    break;
                }
                if (cl.IndexOf("--type=", StringComparison.OrdinalIgnoreCase) < 0) break;   // the browser itself: not one of ours
                uint parent = Procs.ParentPid(p);
                if (parent == 0 || !IsBrowser(Procs.ImagePath(parent))) break;
                p = parent;
            }
            lock (byPid)
            {
                if (byPid.Count > 400) { byPid.Clear(); byPidBorn.Clear(); }
                byPid[pid] = new KeyValuePair<DateTime, App>(DateTime.UtcNow, match);
                byPidBorn[pid] = born;
            }
            return match;
        }

        // Forget what was read (the self-test changes the folder under it).
        public static void Reset()
        {
            lock (gate) { apps = null; found = null; }
            lock (byPid) byPid.Clear();
        }

        // ---- the web apps installed in a browser

        static List<Installed> found;
        static DateTime foundAt;

        // Web apps installed in this browser (key "chrome.exe") that don't have their own slider yet.
        public static List<Installed> InstalledIn(string browserKey)
        {
            List<Installed> list;
            lock (gate)
            {
                if (found == null || (DateTime.UtcNow - foundAt).TotalSeconds > 30)
                {
                    found = new List<Installed>();
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var f in Shortcuts())
                    {
                        var l = Shortcut.Read(f);
                        if (l == null) continue;
                        string appId = Arg(l.Args, "--app-id");
                        if (appId.Length == 0 || !seen.Add(appId)) continue;
                        string exe = Path.GetFileName(l.Target).ToLowerInvariant().Replace("_proxy", "");
                        if (!IsBrowser(exe)) continue;
                        var i = new Installed { Name = Path.GetFileNameWithoutExtension(f), Browser = Path.Combine(Path.GetDirectoryName(l.Target), exe), AppId = appId, Icon = l.Icon, Link = f };
                        string data = Arg(l.Args, "--user-data-dir");
                        if (data.Length == 0) data = UserData(exe);
                        string prof = Arg(l.Args, "--profile-directory");
                        i.ProfileDir = Path.Combine(data, prof.Length > 0 ? prof : "Default");
                        found.Add(i);
                    }
                    var theirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var i in Packaged())
                    {
                        // Edge makes a package for the app installed inside its own copy too. That one is the copy, not
                        // an app of the browser's: counted as one, it hid the real app (same app id) from Sound Mixer.
                        if (i.ProfileDir.StartsWith(Root + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                        theirs[i.Aumid] = i.AppId;
                        if (seen.Add(i.AppId)) found.Add(i);
                    }
                    originals = theirs;
                    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var i in found) if (i.Aumid.Length > 0) map[i.Aumid] = Path.GetFileName(i.Browser).ToLowerInvariant();
                    packaged = map;
                    foundAt = DateTime.UtcNow;
                }
                list = found;
            }
            var mine = All();
            return list.Where(i => Path.GetFileName(i.Browser).Equals(browserKey, StringComparison.OrdinalIgnoreCase) && !mine.Any(a => a.AppId == i.AppId))
                       .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // Web apps installed like Store apps: a package whose manifest starts a browser with --app-id. Windows
        // lists packages for this account in the registry, with the folder each is in.
        static Dictionary<string, string> packaged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Each Store-style web app of the browsers' own (not the ones in a copy): its taskbar id, and its app id.
        static volatile Dictionary<string, string> originals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // The web app with its own slider whose original, still installed in the browser, goes by this taskbar id.
        // look: read the installed web apps again if it isn't known (reads files, so never on the mixer's own thread).
        public static App ForOriginal(string aumid, bool look = false)
        {
            if (string.IsNullOrEmpty(aumid)) return null;
            var all = All();
            if (all.Count == 0) return null;
            string appId;
            if (!originals.TryGetValue(aumid, out appId) && look && aumid.IndexOf('!') > 0) { InstalledIn(""); originals.TryGetValue(aumid, out appId); }
            foreach (var a in all)
            {
                if (a.Aumid.Equals(aumid, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(appId) && a.AppId.Equals(appId, StringComparison.OrdinalIgnoreCase)) return a;
                // One with shortcuts: the id they had before they were pointed at the copy.
                foreach (var x in a.Links) { var p = x.Split('>'); if (p.Length > 3 && p[3].Equals(aumid, StringComparison.OrdinalIgnoreCase)) return a; }
                // Any other way in (the browser's own "open in app", a shortcut Sound Mixer can't change): the id itself.
                if (IsCrx(aumid, a.AppId)) return a;
            }
            return null;
        }

        // Does this taskbar id ("Chrome._crx_<app id>", with ".<profile>" after it in some) name this app? Browsers
        // take a piece out of the middle of the app id to keep it short.
        internal static bool IsCrx(string aumid, string appId)
        {
            int at = aumid.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase);
            if (at < 0 || appId.Length != 32) return false;
            string id = aumid.Substring(at + 5).TrimStart('_').ToLowerInvariant();
            int dot = id.IndexOf('.');
            if (dot >= 0) id = id.Substring(0, dot);
            if (id.Length < 16 || id.Length > appId.Length) return false;
            int head = 0, tail = 0;
            while (head < id.Length && id[head] == appId[head]) head++;
            while (tail < id.Length && id[id.Length - 1 - tail] == appId[appId.Length - 1 - tail]) tail++;
            return head + tail >= id.Length;
        }

        static List<Installed> Packaged()
        {
            var list = new List<Installed>();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                {
                    if (k == null) return list;
                    foreach (var full in k.GetSubKeyNames())
                    {
                        try
                        {
                            string root = "";
                            using (var pk = k.OpenSubKey(full)) if (pk != null) root = (pk.GetValue("PackageRootFolder") as string) ?? "";
                            if (root.Length == 0) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps", full);
                            string manifest = Path.Combine(root, "AppxManifest.xml");
                            if (!File.Exists(manifest)) continue;
                            string text = File.ReadAllText(manifest);
                            if (text.IndexOf("--app-id=", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            var i = FromManifest(full, text);
                            if (i != null) list.Add(i);
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return list;
        }

        public static Installed FromManifest(string fullName, string text)
        {
            var doc = new System.Xml.XmlDocument();
            doc.LoadXml(text);
            System.Xml.XmlElement app = null;
            foreach (System.Xml.XmlNode n in doc.GetElementsByTagName("*"))
            {
                var e = n as System.Xml.XmlElement;
                if (e != null && e.LocalName == "Application" && e.GetAttribute("Id").Length > 0) { app = e; break; }
            }
            if (app == null) return null;
            string args = "";
            foreach (System.Xml.XmlAttribute a in app.Attributes) if (a.LocalName == "Parameters") args = a.Value;
            string appId = Arg(args, "--app-id");
            if (appId.Length == 0) return null;
            // The browser: Edge is the one that installs web apps like this.
            string exe = text.IndexOf("Chrome", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("MicrosoftEdge", StringComparison.OrdinalIgnoreCase) < 0 ? "chrome.exe" : "msedge.exe";
            string browser = BrowserPath(exe);
            if (browser.Length == 0) return null;
            var parts = fullName.Split('_');
            if (parts.Length < 2) return null;
            string family = parts[0] + "_" + parts[parts.Length - 1];
            var i = new Installed { Browser = browser, AppId = appId, Aumid = family + "!" + app.GetAttribute("Id") };
            // Its name: the visual elements' display name, else the package's.
            foreach (System.Xml.XmlNode n in doc.GetElementsByTagName("*"))
            {
                var e = n as System.Xml.XmlElement;
                if (e == null) continue;
                if (e.LocalName == "VisualElements" && e.GetAttribute("DisplayName").Length > 0 && !e.GetAttribute("DisplayName").StartsWith("ms-resource:")) { i.Name = e.GetAttribute("DisplayName"); break; }
                if (e.LocalName == "DisplayName" && i.Name.Length == 0 && !e.InnerText.StartsWith("ms-resource:")) i.Name = e.InnerText.Trim();
            }
            if (i.Name.Length == 0) return null;
            string data = Arg(args, "--user-data-dir");
            if (data.Length == 0) data = UserData(exe);
            string prof = Arg(args, "--profile-directory");
            i.ProfileDir = Path.Combine(data, prof.Length > 0 ? prof : "Default");
            // Its address: the web address in the manifest on the app's own site (the package is named after it).
            string host = parts[0];
            int dash = host.LastIndexOf('-');
            if (dash > 0) host = host.Substring(0, dash);
            var urls = System.Text.RegularExpressions.Regex.Matches(text, "https://[^\"'<>\\s]+");
            foreach (System.Text.RegularExpressions.Match m in urls)
            {
                string u = System.Net.WebUtility.HtmlDecode(m.Value);
                Uri uri;
                if (!Uri.TryCreate(u, UriKind.Absolute, out uri) || uri.Host.EndsWith("schemas.microsoft.com", StringComparison.OrdinalIgnoreCase)) continue;
                if (uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase)) { i.Url = u; break; }
                if (i.Url.Length == 0) i.Url = u;
            }
            return i;
        }

        static string BrowserPath(string exe)
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe))
                {
                    string p = k == null ? null : k.GetValue("") as string;
                    if (!string.IsNullOrEmpty(p) && File.Exists(p.Trim('"'))) return p.Trim('"');
                }
            }
            catch { }
            foreach (var pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
            {
                string p = Path.Combine(pf, exe == "msedge.exe" ? @"Microsoft\Edge\Application\msedge.exe" : @"Google\Chrome\Application\chrome.exe");
                if (File.Exists(p)) return p;
            }
            return "";
        }

        // The browser (key "msedge.exe") a player from a Store-style web app belongs to, or null.
        public static string PackagedBrowser(string aumid)
        {
            string b;
            lock (gate) return packaged.TryGetValue(aumid ?? "", out b) ? b : null;
        }

        static string UserData(string exe)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (exe == "msedge.exe") return Path.Combine(local, @"Microsoft\Edge\User Data");
            if (exe == "brave.exe") return Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data");
            return Path.Combine(local, @"Google\Chrome\User Data");
        }

        // A switch's value on a command line: --app-id=abc or --user-data-dir="C:\x y".
        public static string Arg(string args, string name)
        {
            if (string.IsNullOrEmpty(args)) return "";
            int at = args.IndexOf(name + "=", StringComparison.OrdinalIgnoreCase);
            if (at < 0) return "";
            int start = at + name.Length + 1;
            if (start < args.Length && args[start] == '"')
            {
                int close = args.IndexOf('"', start + 1);
                return close < 0 ? args.Substring(start + 1) : args.Substring(start + 1, close - start - 1);
            }
            int end = args.IndexOf(' ', start);
            return (end < 0 ? args.Substring(start) : args.Substring(start, end - start)).Trim();
        }

        // Shortcuts that could start a web app: the Start menu, the desktop and the taskbar's pinned ones.
        static IEnumerable<string> Shortcuts()
        {
            var dirs = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar")
            };
            var files = new List<string>();
            foreach (var d in dirs) Collect(d, 0, files);
            return files;
        }

        static void Collect(string dir, int depth, List<string> files)
        {
            if (files.Count > 3000 || string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                files.AddRange(Directory.GetFiles(dir, "*.lnk"));
                if (depth < 3) foreach (var d in Directory.GetDirectories(dir)) Collect(d, depth + 1, files);
            }
            catch { }
        }

        // ---- finding a web app's address

        // Browsers name an installed web app by a fingerprint of its address: SHA-256, first 16 bytes, each half
        // byte written as a letter from a to p.
        public static string AppIdOf(string url)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return AppIdOf(url, sha);
        }

        static string AppIdOf(string url, System.Security.Cryptography.SHA256 sha)
        {
            var h = sha.ComputeHash(Encoding.UTF8.GetBytes(url));
            var sb = new StringBuilder(32);
            for (int i = 0; i < 16; i++) { sb.Append((char)('a' + (h[i] >> 4))); sb.Append((char)('a' + (h[i] & 15))); }
            return sb.ToString();
        }

        // Every web address in these bytes whose fingerprint is the app's id: that address is the app.
        public static string Scan(byte[] b, string appId)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return Scan(b, appId, sha);
        }

        static string Scan(byte[] b, string appId, System.Security.Cryptography.SHA256 sha)
        {
            for (int i = 0; i + 8 < b.Length; i++)
            {
                if (b[i] != 'h' || b[i + 1] != 't' || b[i + 2] != 't' || b[i + 3] != 'p') continue;
                int end = i;
                while (end < b.Length && end - i < 512 && b[end] > 0x20 && b[end] < 0x7F) end++;
                int max = end - i;
                if (max < 10) continue;
                string s = Encoding.ASCII.GetString(b, i, max);
                // Records usually give the length just before the text.
                int len = i > 0 ? b[i - 1] : 0;
                if (len >= 10 && len <= max && AppIdOf(s.Substring(0, len), sha) == appId) return s.Substring(0, len);
                for (int n = max; n >= 10; n--) if (AppIdOf(s.Substring(0, n), sha) == appId) return s.Substring(0, n);
                i = end - 1;
            }
            return null;
        }

        static readonly string[,] Known =
        {
            { "YouTube Music", "https://music.youtube.com/" }, { "YouTube", "https://www.youtube.com/" }, { "Spotify", "https://open.spotify.com/" },
            { "SoundCloud", "https://soundcloud.com/" }, { "Apple Music", "https://music.apple.com/" }, { "Amazon Music", "https://music.amazon.com/" },
            { "Pandora", "https://www.pandora.com/" }, { "TIDAL", "https://listen.tidal.com/" }, { "Deezer", "https://www.deezer.com/" },
            { "Twitch", "https://www.twitch.tv/" }, { "Netflix", "https://www.netflix.com/" }, { "Disney+", "https://www.disneyplus.com/" },
            { "Prime Video", "https://www.primevideo.com/" }, { "Discord", "https://discord.com/app" }, { "Plex", "https://app.plex.tv/" }
        };

        static string FindUrl(Installed i)
        {
            if (i.Url.Length > 0) return i.Url;
            var files = new List<string>();
            try
            {
                string db = Path.Combine(i.ProfileDir, @"Sync Data\LevelDB");
                if (Directory.Exists(db)) files.AddRange(Directory.GetFiles(db).Where(f => f.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ldb", StringComparison.OrdinalIgnoreCase)));
                files.Add(Path.Combine(i.ProfileDir, "Preferences"));
            }
            catch { }
            foreach (var f in files)
            {
                try
                {
                    var fi = new FileInfo(f);
                    if (!fi.Exists || fi.Length > 32 * 1024 * 1024) continue;
                    byte[] bytes;
                    using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        bytes = new byte[fs.Length];
                        int got = 0;
                        while (got < bytes.Length) { int n = fs.Read(bytes, got, bytes.Length - got); if (n <= 0) break; got += n; }
                    }
                    string url = Scan(bytes, i.AppId);
                    if (url != null) { Program.Log("Web app " + i.Name + ": found its address in " + Path.GetFileName(f) + "."); return url; }
                }
                catch { }
            }
            for (int k = 0; k < Known.GetLength(0); k++)
                if (Known[k, 0].Equals(i.Name, StringComparison.OrdinalIgnoreCase)) { Program.Log("Web app " + i.Name + ": using its well-known address."); return Known[k, 1]; }
            return null;
        }

        // ---- giving a web app its own slider, and taking it back

        // Runs on a thread of its own (it reads files and waits for the window). Returns a problem to show, or null.
        // auto: split by the "Split all installed web apps" switch; it isn't started (it opens the next time you
        // start it from its shortcut) and goes back when the switch is turned off.
        public static string Separate(Installed i, out App made, bool auto = false)
        {
            made = null;
            string url = FindUrl(i);
            if (url == null) return "Couldn't find " + i.Name + "'s web address";
            var a = new App { Name = i.Name, Url = url, Browser = i.Browser, AppId = i.AppId, Auto = auto };
            string baseId = new string(i.Name.ToLowerInvariant().Where(char.IsLetterOrDigit).Take(24).ToArray());
            if (baseId.Length == 0) baseId = "webapp";
            a.Id = baseId;
            for (int n = 2; Directory.Exists(a.Folder); n++) a.Id = baseId + n;
            try
            {
                Directory.CreateDirectory(a.Profile);
                // Its icon stays with it, even if the browser's copy of the app goes.
                string ico = i.Icon;
                if (File.Exists(ico))
                {
                    string mine = Path.Combine(a.Folder, "icon" + Path.GetExtension(ico));
                    File.Copy(ico, mine, true);
                    a.Icon = mine;
                }
                else if (i.Aumid.Length > 0 && SaveIcon(MediaApps.Image(i.Aumid, 256), Path.Combine(a.Folder, "icon.ico"))) a.Icon = Path.Combine(a.Folder, "icon.ico");
                else a.Icon = i.Browser;
                if (i.Aumid.Length > 0)
                {
                    // Installed like a Store app: its Start menu entry and pin are Windows' own and can't be changed,
                    // so the separate copy gets a Start menu shortcut of its own (taken away again when moved back).
                    string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Safe(a.Name) + " (own slider).lnk");
                    if (Shortcut.Write(lnk, a.Browser, a.Args, "", a.Icon, 0)) a.Links.Add(lnk + ">>>>");
                }
                else Repoint(a);
                Save(a);
            }
            catch (Exception ex)
            {
                Program.Log("Couldn't give " + i.Name + " its own slider: " + ex.Message);
                Restore(a);
                try { Directory.Delete(a.Folder, true); } catch { }
                return "Couldn't give " + i.Name + " its own slider";
            }
            Program.Log("Gave " + a.Name + " (" + a.Url + ") its own slider: it runs in " + a.Folder + ".");
            lock (gate) found = null;
            if (!auto) { InstallInCopy(a); Launch(a); }
            made = a;
            return null;
        }

        // ---- "Split all installed web apps"

        // Installed web apps whose address couldn't be found: not tried again until Sound Mixer restarts.
        static readonly HashSet<string> missed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Every web app installed in a browser that doesn't have its own slider yet.
        public static List<Installed> AllInstalled()
        {
            var list = new List<Installed>();
            foreach (var b in Browsers) list.AddRange(InstalledIn(b));
            return list;
        }

        // Brings things in line with the switch. On: every installed web app gets its own slider (without opening
        // it), and those split before learn their taskbar id once their window is up. Off: the ones the switch split
        // go back into their browser; ones you split yourself stay. Runs on the web app worker only, one pass at a time.
        public static int SplitAll(bool on)
        {
            int changed = 0;
            if (on)
            {
                foreach (var i in AllInstalled())
                {
                    lock (missed) if (missed.Contains(i.AppId)) continue;
                    App made;
                    string problem = null;
                    try { problem = Separate(i, out made, true); }
                    catch (Exception ex) { made = null; problem = ex.Message; }
                    if (made != null) { changed++; continue; }
                    lock (missed) missed.Add(i.AppId);
                    Program.Log("Split all web apps: skipped " + i.Name + " (" + problem + ").");
                }
                foreach (var a in All().Where(x => x.Aumid.Length == 0))
                {
                    string id = WindowAumid(a);
                    if (id.Length == 0) continue;
                    a.Aumid = id;
                    foreach (var x in a.Links) Shortcut.Write(x.Split('>')[0], a.Browser, a.Args, a.Aumid, a.Icon, 0);
                    try { Save(a); } catch { }
                    Program.Log(a.Name + " is " + a.Aumid + " on the taskbar.");
                }
            }
            else
            {
                foreach (var a in All().Where(x => x.Auto).ToList()) { Merge(a); changed++; }
            }
            return changed;
        }

        // Points the browser's shortcuts for the web app at the separate copy, keeping how each was.
        static void Repoint(App a)
        {
            foreach (var f in Shortcuts())
            {
                var l = Shortcut.Read(f);
                if (l == null || !Arg(l.Args, "--app-id").Equals(a.AppId, StringComparison.OrdinalIgnoreCase)) continue;
                string was = string.Join(">", new[] { f, l.Target, l.Args, l.Aumid, l.Icon + "," + l.IconIndex });
                a.Links.RemoveAll(x => x.StartsWith(f + ">", StringComparison.OrdinalIgnoreCase));
                a.Links.Add(was);
                bool ok = Shortcut.Write(f, a.Browser, a.Args, a.Aumid, a.Icon, 0);
                Program.Log((ok ? "Pointed " : "Couldn't point ") + f + " at " + a.Name + "'s own window.");
            }
        }

        static void Restore(App a)
        {
            foreach (var x in a.Links)
            {
                var p = x.Split('>');
                if (p.Length < 5) continue;
                if (p[1].Length == 0) { try { File.Delete(p[0]); Program.Log("Took away " + p[0] + "."); } catch { } continue; }
                int comma = p[4].LastIndexOf(',');
                int index = 0;
                if (comma > 0) int.TryParse(p[4].Substring(comma + 1), out index);
                bool ok = Shortcut.Write(p[0], p[1], p[2], p[3], comma > 0 ? p[4].Substring(0, comma) : p[4], index);
                Program.Log((ok ? "Put back " : "Couldn't put back ") + p[0] + ".");
            }
        }

        static string Safe(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
            return name.Trim();
        }

        // An .ico file holding one PNG picture (Windows reads those since Vista).
        static bool SaveIcon(ImageSource img, string path)
        {
            var src = img as BitmapSource;
            if (src == null) return false;
            try
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(src));
                byte[] png;
                using (var ms = new MemoryStream()) { enc.Save(ms); png = ms.ToArray(); }
                using (var fs = new FileStream(path, FileMode.Create))
                using (var w = new BinaryWriter(fs))
                {
                    w.Write((short)0); w.Write((short)1); w.Write((short)1);
                    w.Write((byte)(src.PixelWidth >= 256 ? 0 : src.PixelWidth)); w.Write((byte)(src.PixelHeight >= 256 ? 0 : src.PixelHeight));
                    w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                    w.Write(png.Length); w.Write(22);
                    w.Write(png);
                }
                return true;
            }
            catch { return false; }
        }

        public static void Launch(App a)
        {
            try { Process.Start(new ProcessStartInfo(a.Browser, a.Args) { UseShellExecute = false }); }
            catch (Exception ex) { Program.Log("Couldn't start " + a.Name + ": " + ex.Message); }
        }

        // ---- the web app installed inside its own copy
        //
        // The separate copy is a browser profile of its own that never installed the app, so the browser tells
        // the site it can be installed and sites like YouTube Music show an "Install" banner in their own window.
        // The browser offers no switch to stop that; only the app being installed in that profile does. So the
        // copy is started once, hidden, and asked to install the app through the browser's own DevTools
        // (PWA.install, the same install as its menu's). The browser then also makes shortcuts and an Apps list
        // entry of its own for that copy; those are taken away again, and any of yours it wrote over go back.

        static readonly Dictionary<string, int> installTries = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Does it still need installing inside its copy (and is it worth trying now)?
        public static bool NeedsInstall(App a)
        {
            if (a.InCopy || !File.Exists(a.Browser) || !a.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return false;
            int n;
            lock (installTries) installTries.TryGetValue(a.Id, out n);
            return n < 3;
        }

        // Installs every web app with its own slider that isn't installed in its copy yet and isn't open now.
        // Returns how many still wait (open ones are tried again later).
        public static int InstallMissing()
        {
            int waiting = 0;
            foreach (var a in All().ToList())
            {
                bool install = NeedsInstall(a), sleepy = NeedsAwake(a);
                if (!install && !sleepy) continue;
                if (Running(a)) { waiting++; continue; }
                if (sleepy) KeepAwake(a);
                if (!install) continue;
                InstallInCopy(a);
                if (NeedsInstall(a)) waiting++;
            }
            return waiting;
        }

        // ---- never put to sleep
        //
        // Edge puts a page it hasn't used for a while to sleep, and a sleeping page can't play until its window is
        // shown, so pressing play did nothing. The separate copy is Sound Mixer's own, made for this one app, so the
        // app's site goes on that copy's "Always keep these sites active" list, the same entry Edge's settings page
        // writes. Only ever in the copy's own folder and only while it's closed; the browser you use yourself is never touched.

        static string SettingsFile(App a) { return Path.Combine(Path.Combine(a.Profile, "Default"), "Preferences"); }

        public static bool NeedsAwake(App a)
        {
            return !a.Awake && string.Equals(Path.GetFileName(a.Browser), "msedge.exe", StringComparison.OrdinalIgnoreCase) &&
                   a.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) && File.Exists(SettingsFile(a));
        }

        public static string AwakeKey(string url) { return "\"" + new Uri(url).GetLeftPart(UriPartial.Authority) + ",*\""; }

        // The settings text with the site added, or the same text if it's there already. A new copy's settings may not
        // have the list yet, so whatever is missing on the way to it is added too. Null if the text isn't as expected.
        public static string WithAwake(string prefs, string url, DateTime utcNow)
        {
            int at = 0;
            while (at < prefs.Length && char.IsWhiteSpace(prefs[at])) at++;
            if (at >= prefs.Length || prefs[at] != '{') return null;
            foreach (var name in new[] { "profile", "content_settings", "exceptions", "sleeping_tabs" })
            {
                int v = ValueOf(prefs, at, "\"" + name + "\"");
                if (v == -1)
                {
                    prefs = Insert(prefs, at, "\"" + name + "\":{}");
                    v = ValueOf(prefs, at, "\"" + name + "\"");
                }
                if (v < 0 || prefs[v] != '{') return null;
                at = v;
            }
            string key = AwakeKey(url);
            int had = ValueOf(prefs, at, key);
            if (had >= 0) return prefs;
            if (had < -1) return null;
            return Insert(prefs, at, key + ":{\"last_modified\":\"" + (utcNow.ToFileTimeUtc() / 10).ToString(CultureInfo.InvariantCulture) + "\",\"setting\":2}");
        }

        // Puts an entry first in the JSON object that opens at open.
        static string Insert(string json, int open, string entry)
        {
            int next = open + 1;
            while (next < json.Length && char.IsWhiteSpace(json[next])) next++;
            return json.Substring(0, open + 1) + entry + (next < json.Length && json[next] == '}' ? "" : ",") + json.Substring(open + 1);
        }

        // Where the value of a key (with its quotes) starts in the JSON object that opens at open, looking only at that
        // object's own keys. -1: no such key. -2: the object never closes.
        static int ValueOf(string json, int open, string key)
        {
            int depth = 0;
            for (int i = open; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '{' || c == '[') depth++;
                else if (c == '}' || c == ']') { if (--depth == 0) return -1; }
                else if (c == '"')
                {
                    int end = i + 1;
                    while (end < json.Length && json[end] != '"') end += json[end] == '\\' ? 2 : 1;
                    if (end >= json.Length) return -2;
                    if (depth == 1 && end - i + 1 == key.Length && string.CompareOrdinal(json, i, key, 0, key.Length) == 0)
                    {
                        int v = end + 1;
                        while (v < json.Length && char.IsWhiteSpace(json[v])) v++;
                        if (v < json.Length && json[v] == ':')
                        {
                            v++;
                            while (v < json.Length && char.IsWhiteSpace(json[v])) v++;
                            return v < json.Length ? v : -2;
                        }
                    }
                    i = end;
                }
            }
            return -2;
        }

        static void KeepAwake(App a)
        {
            string f = SettingsFile(a), tmp = f + ".oyster";
            try
            {
                string was = File.ReadAllText(f, Encoding.UTF8), now = WithAwake(was, a.Url, DateTime.UtcNow);
                if (now == null) { Program.Log(a.Name + ": its copy's settings couldn't be read, so it may still go to sleep."); return; }
                if (now != was)
                {
                    File.WriteAllText(tmp, now, new UTF8Encoding(false));
                    if (Running(a)) { File.Delete(tmp); return; }
                    File.Replace(tmp, f, null);
                }
                a.Awake = true;
                Save(a);
                Program.Log(a.Name + " is on its own copy's list of sites that never go to sleep.");
            }
            catch (Exception ex) { try { File.Delete(tmp); } catch { } Program.Log(a.Name + ": couldn't keep it from going to sleep: " + ex.Message); }
        }

        // For the self-test: is the site on the copy's list, as the browser last saved it?
        public static bool OnAwakeList(App a)
        {
            try { string t = File.ReadAllText(SettingsFile(a), Encoding.UTF8); return WithAwake(t, a.Url, DateTime.UtcNow) == t; } catch { return false; }
        }
        public static DateTime SettingsSaved(App a) { try { return File.GetLastWriteTimeUtc(SettingsFile(a)); } catch { return DateTime.MinValue; } }

        // Is the separate copy running (its window open, or still closing)?
        public static bool Running(App a)
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(a.Browser)))
                try { if (Procs.CommandLine((uint)p.Id).IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) >= 0) return true; } catch { }
            return false;
        }

        // Closes the separate copy for good. One pass of killing isn't enough: a Chromium browser starts new helper
        // processes while it runs, and Edge, on its first start in a new folder, starts more of itself a moment
        // later, so a copy closed in one pass could be found running again (and wasn't installed: "its window is
        // open", CI 2026-12-17). The main process (no --type=) goes first, so nothing is left to start new ones,
        // and it's looked at again until none is left.
        public static bool Stop(App a, int ms)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                var mine = new List<KeyValuePair<Process, bool>>();
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(a.Browser)))
                {
                    string cl = "";
                    try { cl = Procs.CommandLine((uint)p.Id) ?? ""; } catch { }
                    if (cl.IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) >= 0) mine.Add(new KeyValuePair<Process, bool>(p, cl.IndexOf("--type=", StringComparison.OrdinalIgnoreCase) < 0));
                    else p.Dispose();
                }
                if (mine.Count == 0) return true;
                foreach (var kv in mine.OrderBy(kv => kv.Value ? 0 : 1)) { try { kv.Key.Kill(); } catch { } }
                foreach (var kv in mine) { try { kv.Key.WaitForExit(1000); } catch { } kv.Key.Dispose(); }
                if (sw.ElapsedMilliseconds > ms) return !Running(a);
                Thread.Sleep(250);
            }
        }

        // Returns null when it's installed in its copy, or what went wrong.
        public static string InstallInCopy(App a)
        {
            lock (installTries) { int n; installTries.TryGetValue(a.Id, out n); installTries[a.Id] = n + 1; }
            if (Running(a)) return "its window is open";
            var links = LinkFiles();
            var entries = UninstallEntries();
            string problem = null;
            for (int pass = 0; pass < 2; pass++)
            {
                // Hidden first; a browser that can't install without a window gets one far off screen.
                problem = InstallOnce(a, pass == 0);
                if (problem == null) break;
                Program.Log(a.Name + ": installing it in its own copy" + (pass == 0 ? " (hidden)" : "") + " didn't work: " + problem);
            }
            TidyAfterInstall(a, links, entries);
            if (NeedsAwake(a)) KeepAwake(a);   // the hidden copy is closed now, and has made its settings
            if (problem != null) return problem;
            a.InCopy = true;
            try { Save(a); } catch { }
            Program.Log(a.Name + " is installed in its own copy, so its site no longer offers to install it.");
            return null;
        }

        static string InstallOnce(App a, bool hidden)
        {
            string portFile = Path.Combine(a.Profile, "DevToolsActivePort");
            try { File.Delete(portFile); } catch { }
            Process browser = null;
            try
            {
                Directory.CreateDirectory(a.Profile);
                string args = "--user-data-dir=\"" + a.Profile + "\" --remote-debugging-port=0 --enable-devtools-pwa-handler --no-first-run --no-default-browser-check --no-startup-window " +
                              (hidden ? "--headless=new " : "--window-position=-32000,-32000 --window-size=200,200 ") + "about:blank";
                browser = Process.Start(new ProcessStartInfo(a.Browser, args) { UseShellExecute = false });
                string[] port = null;
                for (int i = 0; i < 60 && port == null; i++)
                {
                    Thread.Sleep(250);
                    try { if (File.Exists(portFile)) { var l = File.ReadAllLines(portFile); if (l.Length >= 2 && l[1].Length > 0) port = l; } } catch { }
                    if (browser.HasExited && port == null && i > 8) return "the browser closed (exit " + browser.ExitCode + ")";
                }
                if (port == null) return "the browser didn't open DevTools";
                using (var cdp = new Cdp("ws://127.0.0.1:" + port[0].Trim() + port[1].Trim()))
                {
                    string target = Cdp.Str(cdp.Call("Target.createTarget", "{\"url\":" + Cdp.Js(a.Url) + (hidden ? "" : ",\"left\":-32000,\"top\":-32000,\"width\":200,\"height\":200") + "}", null), "targetId");
                    if (target == null) return "couldn't open its page";
                    string session = Cdp.Str(cdp.Call("Target.attachToTarget", "{\"targetId\":" + Cdp.Js(target) + ",\"flatten\":true}", null), "sessionId");
                    if (session == null) return "couldn't reach its page";
                    // The app's id comes from the site's manifest, once the page has loaded it.
                    string id = null, last = "";
                    for (int i = 0; i < 40 && id == null; i++)
                    {
                        last = cdp.Call("Page.getAppId", "{}", session);
                        id = Cdp.Str(last, "appId");
                        if (id == null) Thread.Sleep(750);
                    }
                    if (id == null) return "its page has no web app manifest (" + Cdp.Short(last) + ")";
                    string res = cdp.Call("PWA.install", "{\"manifestId\":" + Cdp.Js(id) + "}", session);
                    if (res.IndexOf("\"error\"", StringComparison.Ordinal) >= 0)
                    {
                        // From its address instead of the open page.
                        string again = cdp.Call("PWA.install", "{\"manifestId\":" + Cdp.Js(id) + ",\"installUrlOrBundleUrl\":" + Cdp.Js(a.Url) + "}", null);
                        if (again.IndexOf("\"error\"", StringComparison.Ordinal) >= 0) return "the browser said " + Cdp.Short(res) + " / " + Cdp.Short(again);
                    }
                    // Installed to open in a tab, the browser still offers it as an app of its own; so it opens in its own window.
                    string mode = cdp.Call("PWA.changeAppUserSettings", "{\"manifestId\":" + Cdp.Js(id) + ",\"displayMode\":\"standalone\"}", null);
                    if (mode.IndexOf("\"error\"", StringComparison.Ordinal) >= 0) Program.Log(a.Name + ": couldn't set it to open in its own window: " + Cdp.Short(mode));
                    // Did it take? The page is loaded again, listening for the browser's install offer.
                    cdp.Call("Page.enable", "{}", session);
                    cdp.Call("Page.addScriptToEvaluateOnNewDocument", "{\"source\":\"addEventListener('beforeinstallprompt',function(){window.__oysterOffer=1;});\"}", session);
                    cdp.Call("Page.reload", "{}", session);
                    for (int i = 0; i < 12; i++)
                    {
                        Thread.Sleep(500);
                        string v = cdp.Call("Runtime.evaluate", "{\"expression\":\"window.__oysterOffer===1\",\"returnByValue\":true}", session);
                        if (v.IndexOf("\"value\":true", StringComparison.Ordinal) >= 0) { cdp.Call("Browser.close", "{}", null, 5000); return "installed, but the site is still offered an install"; }
                    }
                    cdp.Call("Browser.close", "{}", null, 5000);
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
            finally
            {
                if (browser != null) { try { browser.WaitForExit(10000); } catch { } }
                // Whatever is left of the hidden copy (nothing else runs this folder: it wasn't open when this began).
                Stop(a, 8000);
                try { File.Delete(portFile); } catch { }
            }
        }

        // Every shortcut the browser might write, as it is now.
        static Dictionary<string, byte[]> LinkFiles()
        {
            var d = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Shortcuts()) try { d[f] = File.ReadAllBytes(f); } catch { }
            return d;
        }

        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        static HashSet<string> UninstallEntries()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey)) if (k != null) foreach (var n in k.GetSubKeyNames()) set.Add(n); } catch { }
            return set;
        }

        // Takes away the shortcuts and Apps list entry the browser made for the copy, and puts back any shortcut it wrote over.
        static void TidyAfterInstall(App a, Dictionary<string, byte[]> before, HashSet<string> entries)
        {
            foreach (var f in Shortcuts())
            {
                byte[] was, now;
                try { now = File.ReadAllBytes(f); } catch { continue; }
                if (before.TryGetValue(f, out was))
                {
                    if (was.SequenceEqual(now)) continue;
                    try { File.WriteAllBytes(f, was); Program.Log("Put back " + f + " after installing " + a.Name + " in its copy."); } catch { }
                    continue;
                }
                var l = Shortcut.Read(f);
                if (l == null || (l.Args + " " + l.Target).IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) < 0) continue;
                try
                {
                    File.Delete(f);
                    Program.Log("Took away the browser's extra shortcut " + f + ".");
                    string dir = Path.GetDirectoryName(f);
                    if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any() && !before.Keys.Any(k => k.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase))) Directory.Delete(dir);
                }
                catch { }
            }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey, true))
                    if (k != null)
                        foreach (var n in k.GetSubKeyNames())
                        {
                            if (entries.Contains(n)) continue;
                            bool ours = false;
                            using (var e = k.OpenSubKey(n))
                                if (e != null) foreach (var v in e.GetValueNames()) { var s = e.GetValue(v) as string; if (s != null && s.IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) >= 0) ours = true; }
                            if (!ours) continue;
                            k.DeleteSubKeyTree(n, false);
                            Program.Log("Took away the browser's extra Apps list entry for " + a.Name + ".");
                        }
            }
            catch (Exception ex) { Program.Log("Web apps: " + ex.Message); }
        }

        // Shortcuts and Apps list entries that start this copy but aren't Sound Mixer's own (the self-test's check).
        public static List<string> Leftovers(App a)
        {
            var list = new List<string>();
            var mine = new HashSet<string>(a.Links.Select(x => x.Split('>')[0]), StringComparer.OrdinalIgnoreCase);
            foreach (var f in Shortcuts())
            {
                if (mine.Contains(f)) continue;
                var l = Shortcut.Read(f);
                if (l != null && (l.Args + " " + l.Target).IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) >= 0) list.Add(f);
            }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey))
                    if (k != null)
                        foreach (var n in k.GetSubKeyNames())
                            using (var e = k.OpenSubKey(n))
                                if (e != null && e.GetValueNames().Any(v => { var s = e.GetValue(v) as string; return s != null && s.IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) >= 0; })) list.Add("Apps list entry " + n);
            }
            catch { }
            return list;
        }

        // A DevTools connection to a browser (one command at a time).
        sealed class Cdp : IDisposable
        {
            readonly System.Net.WebSockets.ClientWebSocket ws = new System.Net.WebSockets.ClientWebSocket();
            int next;

            public Cdp(string url)
            {
                if (!ws.ConnectAsync(new Uri(url), CancellationToken.None).Wait(10000)) throw new TimeoutException("DevTools didn't answer");
            }

            // Sends a command and waits for its answer (events in between are skipped). Returns the raw answer.
            public string Call(string method, string json, string session, int ms = 60000)
            {
                int id = ++next;
                string msg = "{\"id\":" + id + ",\"method\":" + Js(method) + ",\"params\":" + json + (session != null ? ",\"sessionId\":" + Js(session) : "") + "}";
                var bytes = Encoding.UTF8.GetBytes(msg);
                ws.SendAsync(new ArraySegment<byte>(bytes), System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None).Wait(10000);
                var until = DateTime.UtcNow.AddMilliseconds(ms);
                var buf = new byte[65536];
                string head = "{\"id\":" + id + ",";
                while (DateTime.UtcNow < until)
                {
                    var all = new MemoryStream();
                    System.Net.WebSockets.WebSocketReceiveResult r;
                    do
                    {
                        var left = until - DateTime.UtcNow;
                        if (left <= TimeSpan.Zero) return "{\"error\":\"timed out\"}";
                        var t = ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
                        if (!t.Wait(left)) return "{\"error\":\"timed out\"}";
                        r = t.Result;
                        if (r.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) return "{\"error\":\"closed\"}";
                        all.Write(buf, 0, r.Count);
                    } while (!r.EndOfMessage);
                    string text = Encoding.UTF8.GetString(all.ToArray());
                    if (text.StartsWith(head, StringComparison.Ordinal)) return text;
                }
                return "{\"error\":\"timed out\"}";
            }

            public void Dispose() { try { ws.Dispose(); } catch { } }

            public static string Js(string s)
            {
                var sb = new StringBuilder("\"");
                foreach (char c in s ?? "")
                {
                    if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                    else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                }
                return sb.Append('"').ToString();
            }

            // A string value from an answer, or null.
            public static string Str(string json, string key)
            {
                var m = System.Text.RegularExpressions.Regex.Match(json ?? "", "\"" + key + "\":\"((?:[^\"\\\\]|\\\\.)*)\"");
                if (!m.Success || m.Groups[1].Value.Length == 0) return null;
                return System.Text.RegularExpressions.Regex.Unescape(m.Groups[1].Value);
            }

            public static string Short(string s) { s = s ?? ""; return s.Length > 200 ? s.Substring(0, 200) : s; }
        }

        // The taskbar groups windows by their app id. Once the separate copy's window is up, its id goes on the
        // shortcuts too, so the pinned button and the window are one button.
        public static void Learn(App a)
        {
            for (int tries = 0; tries < 60 && a.Aumid.Length == 0; tries++)
            {
                Thread.Sleep(500);
                a.Aumid = WindowAumid(a);
            }
            if (a.Aumid.Length == 0) { Program.Log(a.Name + ": its window didn't say what it's called on the taskbar."); return; }
            Program.Log(a.Name + " is " + a.Aumid + " on the taskbar.");
            foreach (var x in a.Links)
            {
                string f = x.Split('>')[0];
                Shortcut.Write(f, a.Browser, a.Args, a.Aumid, a.Icon, 0);
            }
            try { Save(a); } catch { }
        }

        delegate bool EnumWin(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWin f, IntPtr p);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        // The separate copy's app windows that are on screen.
        public static List<IntPtr> Windows(App a)
        {
            var list = new List<IntPtr>();
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                if (!IsWindowVisible(h)) return true;
                var cls = new StringBuilder(64);
                GetClassName(h, cls, cls.Capacity);
                if (cls.ToString() != "Chrome_WidgetWin_1") return true;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (!IsBrowser(Procs.ImagePath(pid))) return true;
                if (Procs.CommandLine(pid).IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) < 0) return true;
                var title = new StringBuilder(256);
                if (GetWindowText(h, title, title.Capacity) == 0) return true;
                list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static string WindowAumid(App a)
        {
            string id = "";
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                if (!IsWindowVisible(h)) return true;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (!IsBrowser(Procs.ImagePath(pid))) return true;
                if (Procs.CommandLine(pid).IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) < 0) return true;
                string v = Shortcut.WindowAumid(h);
                if (!string.IsNullOrEmpty(v)) { id = v; return false; }
                return true;
            }, IntPtr.Zero);
            return id;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);

        // For the self-test: the copy's top-level windows, with their class, title and app id.
        public static string Describe(App a)
        {
            var sb = new StringBuilder();
            int n = 0;
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (Procs.CommandLine(pid).IndexOf(a.Profile, StringComparison.OrdinalIgnoreCase) < 0) return true;
                var c = new StringBuilder(128); GetClassName(h, c, 128);
                var t = new StringBuilder(128); GetWindowText(h, t, 128);
                if (n++ < 8) sb.Append("[" + c + " '" + t + "' " + (IsWindowVisible(h) ? "visible" : "hidden") + " id=" + Shortcut.WindowAumid(h) + "] ");
                return true;
            }, IntPtr.Zero);
            return n + " " + sb;
        }

        // Moves the web app back into its browser: its shortcuts go back as they were, and its folder goes
        // (now, or the next time Sound Mixer starts if its window is still open).
        public static void Merge(App a)
        {
            Restore(a);
            try { File.Delete(Path.Combine(a.Folder, "app.ini")); } catch { }
            Reset();
            try { Directory.Delete(a.Folder, true); } catch { }
            Program.Log("Moved " + a.Name + " back into " + a.BrowserName + ".");
        }

        // At start: browsers sometimes write their shortcuts again (after an update to the app); point them back
        // at the separate copy. Folders left from apps moved back go now.
        public static void Tidy()
        {
            try
            {
                InstalledIn("");   // reads the installed web apps once, for the browsers' rows
                if (!Directory.Exists(Root)) return;
                foreach (var dir in Directory.GetDirectories(Root))
                    if (!File.Exists(Path.Combine(dir, "app.ini"))) { try { Directory.Delete(dir, true); } catch { } }
                foreach (var a in All())
                {
                    bool stale = false;
                    foreach (var f in Shortcuts())
                    {
                        var l = Shortcut.Read(f);
                        if (l != null && Arg(l.Args, "--app-id").Equals(a.AppId, StringComparison.OrdinalIgnoreCase)) { stale = true; break; }
                    }
                    if (!stale) continue;
                    Repoint(a);
                    if (a.Aumid.Length > 0) foreach (var x in a.Links) Shortcut.Write(x.Split('>')[0], a.Browser, a.Args, a.Aumid, a.Icon, 0);
                    Save(a);
                }
            }
            catch (Exception ex) { Program.Log("Web apps: " + ex.Message); }
        }

        // ---- labelling the browser's row

        // Is this player (from the media card) a web app installed in a browser? Its id then names the app,
        // like "Chrome._crx_<app id>".
        public static bool IsWebAppPlayer(MediaItem i) { return i.Id.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) >= 0 || PackagedBrowser(i.Id) != null; }

        // Is this player one of the web apps with their own slider (so not the browser's)?
        // The settings folder of the separate copy a player runs in ("" when it isn't one).
        public static string ProfileFor(MediaItem i)
        {
            if (ForOriginal(i.Id) != null) return "";
            foreach (var a in All())
                if ((a.Aumid.Length > 0 && a.Aumid.Equals(i.Id, StringComparison.OrdinalIgnoreCase)) || (!IsWebAppPlayer(i) && i.AppName.Equals(a.Name, StringComparison.OrdinalIgnoreCase)))
                    return a.Profile;
            return "";
        }

        public static bool IsSeparate(MediaItem i)
        {
            if (ForOriginal(i.Id) != null) return false;   // the original, open in the browser: it plays through the browser's slider
            foreach (var a in All())
            {
                if (a.Aumid.Length > 0 && a.Aumid.Equals(i.Id, StringComparison.OrdinalIgnoreCase)) return true;
                // The separate copy isn't an installed app, so its player has no _crx_ id; it may go by the app's name.
                if (!IsWebAppPlayer(i) && i.AppName.Equals(a.Name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // The one web app behind everything this browser is playing (or, with nothing playing, everything it
        // has open in the media card), or null when it's tabs, several apps, or nothing.
        public static MediaItem OnlyWebApp(string browserKey, List<MediaItem> media)
        {
            if (media == null) return null;
            string proc = Path.GetFileNameWithoutExtension(browserKey ?? "");
            var mine = media.Where(i => (i.Process.Equals(proc, StringComparison.OrdinalIgnoreCase) || string.Equals(PackagedBrowser(i.Id), browserKey, StringComparison.OrdinalIgnoreCase)) && !IsSeparate(i)).ToList();
            var pool = mine.Any(i => i.Playing) ? mine.Where(i => i.Playing).ToList() : mine;
            if (pool.Count == 0 || !pool.All(IsWebAppPlayer)) return null;
            if (pool.Select(i => i.Id.ToLowerInvariant()).Distinct().Count() != 1) return null;
            return pool[0];
        }

        // A web app (YouTube Music, say) playing through this browser's shared stream, even beside other tabs.
        public static MediaItem SharedWebApp(string browserKey, List<MediaItem> media)
        {
            if (media == null) return null;
            string proc = Path.GetFileNameWithoutExtension(browserKey ?? "");
            return media.FirstOrDefault(i => i.Playing && IsWebAppPlayer(i) && !IsSeparate(i) && i.AppName.Length > 0 &&
                (i.Process.Equals(proc, StringComparison.OrdinalIgnoreCase) || string.Equals(PackagedBrowser(i.Id), browserKey, StringComparison.OrdinalIgnoreCase)));
        }
    }

    // A shortcut (.lnk) file: read and write its program, arguments, icon and taskbar app id; and a window's app id.
    static class Shortcut
    {
        public class Info { public string Target = "", Args = "", Icon = "", Aumid = ""; public int IconIndex; }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr fd, int flags);
            [PreserveSig] int GetIDList(out IntPtr pidl);
            [PreserveSig] int SetIDList(IntPtr pidl);
            [PreserveSig] int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
            [PreserveSig] int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            [PreserveSig] int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
            [PreserveSig] int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            [PreserveSig] int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
            [PreserveSig] int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            [PreserveSig] int GetHotkey(out short key);
            [PreserveSig] int SetHotkey(short key);
            [PreserveSig] int GetShowCmd(out int cmd);
            [PreserveSig] int SetShowCmd(int cmd);
            [PreserveSig] int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int cch, out int index);
            [PreserveSig] int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            [PreserveSig] int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
            [PreserveSig] int Resolve(IntPtr hwnd, int flags);
            [PreserveSig] int SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        struct PropKey { public Guid Fmt; public int Pid; public PropKey(Guid g, int p) { Fmt = g; Pid = p; } }

        [StructLayout(LayoutKind.Sequential)]
        struct PropVar { public ushort vt; ushort r1, r2, r3; public IntPtr p; public IntPtr p2; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint c);
            [PreserveSig] int GetAt(uint i, out PropKey k);
            [PreserveSig] int GetValue(ref PropKey k, out PropVar v);
            [PreserveSig] int SetValue(ref PropKey k, ref PropVar v);
            [PreserveSig] int Commit();
        }

        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVar v);

        static PropKey KeyId = new PropKey(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
        static Guid IidStore = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
        static readonly Guid ClsidLink = new Guid("00021401-0000-0000-C000-000000000046");

        static string ReadId(IPropertyStore st)
        {
            PropVar v;
            if (st.GetValue(ref KeyId, out v) != 0) return "";
            string id = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : "";
            PropVariantClear(ref v);
            return id ?? "";
        }

        public static Info Read(string path)
        {
            object o = null;
            try
            {
                o = Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidLink));
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)o).Load(path, 0);
                var l = (IShellLinkW)o;
                var i = new Info();
                var sb = new StringBuilder(1024);
                if (l.GetPath(sb, sb.Capacity, IntPtr.Zero, 0x4) == 0) i.Target = sb.ToString();   // SLGP_RAWPATH
                sb = new StringBuilder(4096);
                if (l.GetArguments(sb, sb.Capacity) == 0) i.Args = sb.ToString();
                sb = new StringBuilder(1024);
                int idx;
                if (l.GetIconLocation(sb, sb.Capacity, out idx) == 0) { i.Icon = Environment.ExpandEnvironmentVariables(sb.ToString()); i.IconIndex = idx; }
                i.Target = Environment.ExpandEnvironmentVariables(i.Target);
                var st = o as IPropertyStore;
                if (st != null) i.Aumid = ReadId(st);
                return i;
            }
            catch { return null; }
            finally { if (o != null) try { Marshal.ReleaseComObject(o); } catch { } }
        }

        // Changes a shortcut in place (or makes it). An empty aumid takes the app id off.
        public static bool Write(string path, string target, string args, string aumid, string icon, int iconIndex)
        {
            object o = null;
            try
            {
                o = Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidLink));
                var pf = (System.Runtime.InteropServices.ComTypes.IPersistFile)o;
                if (File.Exists(path)) pf.Load(path, 2);   // STGM_READWRITE
                var l = (IShellLinkW)o;
                l.SetIDList(IntPtr.Zero);
                l.SetPath(target);
                l.SetArguments(args ?? "");
                l.SetWorkingDirectory(Path.GetDirectoryName(target) ?? "");
                if (!string.IsNullOrEmpty(icon)) l.SetIconLocation(icon, iconIndex);
                var st = o as IPropertyStore;
                if (st != null)
                {
                    var v = new PropVar();
                    if (!string.IsNullOrEmpty(aumid)) { v.vt = 31; v.p = Marshal.StringToCoTaskMemUni(aumid); }
                    st.SetValue(ref KeyId, ref v);
                    if (!string.IsNullOrEmpty(aumid)) PropVariantClear(ref v);
                    st.Commit();
                }
                pf.Save(path, true);
                return true;
            }
            catch (Exception ex) { Program.Log("Couldn't change " + path + ": " + ex.Message); return false; }
            finally { if (o != null) try { Marshal.ReleaseComObject(o); } catch { } }
        }

        public static string WindowAumid(IntPtr h)
        {
            IPropertyStore st = null;
            try
            {
                if (SHGetPropertyStoreForWindow(h, ref IidStore, out st) != 0 || st == null) return "";
                return ReadId(st);
            }
            catch { return ""; }
            finally { if (st != null) try { Marshal.ReleaseComObject(st); } catch { } }
        }
    }

    // ======================================================================
    // The media card: what's playing, at the top of the mixer, like the card in Windows 11's volume flyout
    // ======================================================================
    //
    // It reads the same "now playing" list Windows shows (System Media Transport Controls). Everything that
    // talks to it runs on a background thread of its own, with a time limit on every call, so a player that
    // doesn't answer can never hold up the mixer. If Windows' media controls aren't there, or something
    // goes wrong, the card simply stays hidden. Clicking the card jumps to the browser tab or the window
    // that's playing (the trick from Media Tab Jump).

    // One player, as the card shows it. Made on the background thread; only the card flips Playing after a click.
    class MediaItem
    {
        public string Id = "", AppName = "", Title = "", Artist = "", Process = "";
        // Like and dislike, read from the player's own buttons (Likes): "" none, "heart" or "thumbs".
        public string LikeKind = "";
        public bool CanLike, CanDislike, Liked, Disliked, LikeLocked;
        // Shuffle: Windows' own when the player offers it (Native), else the page's own button (read like the likes).
        public bool CanShuffle, ShuffleOn, ShuffleNative;
        public ImageSource Icon, Thumb;
        public bool Playing, CanPrev, CanNext, CanToggle, CanSeek;
        // Where the player is, as Windows last heard it (Updated, UTC). Duration zero: the player doesn't say.
        public TimeSpan Position, Duration;
        public DateTime Updated;
    }

    // One card in the carousel: one player. Kept while the player stays, so its card doesn't redraw when the list
    // changes; only Update copies the new details in.
    class CardVm : Obs
    {
        readonly MediaVm owner;
        MediaItem item;
        bool active, scrubbing;
        double scrubAt;
        // A seek just sent: the bar holds it until Windows' timeline catches up (or a few seconds pass).
        TimeSpan heldAt; DateTime heldUntil = DateTime.MinValue;
        string outputText = "", outputGlyph = "", outputTip = "";

        public CardVm(MediaVm owner, MediaItem item)
        {
            this.owner = owner;
            this.item = item;
            Prev = new Cmd(delegate { owner.Do(this, "prev"); });
            Next = new Cmd(delegate { owner.Do(this, "next"); });
            Toggle = new Cmd(delegate
            {
                if (!this.item.CanToggle) return;
                // Shows at once; the next look at Windows confirms it. The bar freezes where it is.
                var now = DateTime.UtcNow;
                if (this.item.Playing && HasTimeline) { this.item.Position = PositionAt(now); this.item.Updated = now; }
                else if (!this.item.Playing) this.item.Updated = now;
                this.item.Playing = !this.item.Playing;
                // Hold the new state: a look at Windows taken before the player caught up must not flip it back.
                playHold = new PlayHold { Want = this.item.Playing, Until = now + PlayHoldFor };
                owner.Touch();
                Raise("Playing"); Raise("PlayGlyph"); Raise("PlayTip");
                owner.Do(this, "toggle");
                Raise("Asleep"); Raise("AsleepTip");
            });
            Pick = new Cmd(delegate { owner.PickCard(this); });
            Outputs = new Cmd(delegate { var h = owner.OpenOutputs; if (h != null) h(this); });
            Like = new Cmd(delegate { Rate(false); });
            Dislike = new Cmd(delegate { Rate(true); });
            Shuffle = new Cmd(delegate
            {
                if (!this.item.CanShuffle) return;
                owner.Touch();
                if (this.item.ShuffleNative)
                {
                    // Shows at once; the next look at Windows confirms it.
                    this.item.ShuffleOn = !this.item.ShuffleOn;
                    Raise("ShuffleOn"); Raise("ShuffleTip");
                    owner.Do(this, this.item.ShuffleOn ? "shuffle:on" : "shuffle:off");
                }
                else Likes.PressShuffle(this.item);
            });
        }

        public ICommand Shuffle { get; private set; }
        public bool HasShuffle { get { return item.CanShuffle; } }
        public bool ShuffleOn { get { return item.ShuffleOn; } }
        public string ShuffleTip { get { return item.ShuffleNative ? (item.ShuffleOn ? "Shuffle is on. Click to turn it off" : "Shuffle") : "Shuffle"; } }

        // Like or dislike: shows at once, then the player's own button is pressed (Likes.Press), and the next look
        // at the player confirms it.
        void Rate(bool dislike)
        {
            if (dislike ? !item.CanDislike : (!item.CanLike || item.LikeLocked)) return;
            owner.Touch();
            if (dislike) { item.Disliked = !item.Disliked; if (item.Disliked) item.Liked = false; }
            else { item.Liked = !item.Liked; if (item.Liked) item.Disliked = false; }
            RaiseAll();
            Likes.Press(item, dislike);
        }
        public ICommand Like { get; private set; }
        public ICommand Dislike { get; private set; }
        public bool HasLike { get { return item.CanLike && item.LikeKind.Length > 0; } }
        public bool HasDislike { get { return item.CanDislike && item.LikeKind.Length > 0; } }
        public bool Liked { get { return item.Liked; } }
        public bool Disliked { get { return item.Disliked; } }
        public bool LikeEnabled { get { return !item.LikeLocked; } }
        public Geometry LikeGlyph { get { return item.LikeKind == "heart" ? Glyphs.Heart : Glyphs.ThumbUp; } }
        public Geometry DislikeGlyph { get { return Glyphs.ThumbDown; } }
        public string LikeTip
        {
            get
            {
                bool heart = item.LikeKind == "heart";
                if (item.LikeLocked) return "In your liked songs. Remove it in " + (item.AppName.Length > 0 ? item.AppName : "the app");
                if (item.Liked) return heart ? "Remove from liked songs" : "Liked. Click to undo";
                return heart ? "Add to liked songs" : "Like";
            }
        }
        public string DislikeTip { get { return item.Disliked ? "Disliked. Click to undo" : "Dislike"; } }

        // Shown after a play that a browser said yes to and didn't do: its page is asleep, and only its own window
        // being shown wakes it. Says how to play it now, and how to keep it awake.
        public bool Asleep { get { return AsleepTip.Length > 0; } }
        public string AsleepTip
        {
            get { return !item.Playing && NowPlaying.GaveUp(item.Id) ? AsleepText(item.Process) : ""; }
        }
        public static string AsleepText(string process)
        {
            if (!TabJump.IsBrowser(process)) return "";
            string p = process.ToLowerInvariant();
            string name = p == "msedge" ? "Edge" : p == "chrome" ? "Chrome" : p == "brave" ? "Brave" : "The browser";
            string how = p == "msedge" ? " To keep it awake, add the site under \"Always keep these sites active\" in Edge's Settings > System and performance > Performance."
                       : p == "chrome" || p == "brave" ? " To keep it awake, add the site under \"Always keep these sites active\" in " + name + "'s Settings > Performance." : "";
            return name + " put this page to sleep, so it can't play until you open it. Click the card to open it." + how;
        }

        public MediaItem Item { get { return item; } }
        public string Id { get { return item.Id; } }

        public void Update(MediaItem now)
        {
            // While a seek is held, a timeline from before it doesn't move the bar back.
            if (DateTime.UtcNow < heldUntil && now.Updated < heldUntil.AddSeconds(-4)) { now.Position = heldAt; now.Updated = item.Updated; }
            // While a play or pause press is held, a report of the old state keeps the button (and the bar) as pressed.
            // A play that was given up on isn't held any longer: the card says paused, as the player does.
            if (playHold != null && playHold.Want && NowPlaying.GaveUp(now.Id)) playHold = null;
            if (Settle(playHold, now.Playing, DateTime.UtcNow) != now.Playing)
            {
                now.Playing = playHold.Want;
                now.Position = item.Position; now.Updated = item.Updated;
            }
            bool flipped = now.Playing != item.Playing;
            item = now;
            if (flipped) Program.Log("Media card: " + item.Id + " is now " + (item.Playing ? "playing" : "paused") + ".");
            RaiseAll();
        }

        // Play/pause shows the new state the moment it's pressed. Browsers take a moment to tell Windows, and a look at
        // Windows can land in between (or a late report can arrive after a newer one), so up to 1.67 the button
        // blinked: pause, play, pause. Now the pressed state holds until Windows reports it, plus a short settle for
        // a player that wobbles as it starts (a browser loading the stream), or until PlayHoldFor passes: only then does
        // a player that really stayed in the other state win. Kept apart, with the clock passed in, for the self-test.
        public class PlayHold { public bool Want, Confirmed; public DateTime Until = DateTime.MinValue; }
        public static readonly TimeSpan PlayHoldFor = TimeSpan.FromSeconds(5), PlaySettle = TimeSpan.FromSeconds(1);
        PlayHold playHold;

        // The state to show, given what Windows reported.
        public static bool Settle(PlayHold h, bool reported, DateTime now)
        {
            if (h == null || now >= h.Until) return reported;
            if (reported != h.Want) return h.Want;
            if (!h.Confirmed) { h.Confirmed = true; var end = now + PlaySettle; if (end < h.Until) h.Until = end; }
            return reported;
        }

        public ICommand Prev { get; private set; }
        public ICommand Next { get; private set; }
        public ICommand Toggle { get; private set; }
        public ICommand Pick { get; private set; }
        public ICommand Outputs { get; private set; }

        double open = 1, full = 300;
        // Set by the carousel: 1 while this is the full card, 0 once it's a side card; and its full width.
        public double Open { get { return open; } set { if (Math.Abs(open - value) < 0.001) return; open = value; Raise("Open"); } }
        public double Full { get { return full; } set { if (Math.Abs(full - value) < 0.5) return; full = value; Raise("Full"); } }

        public bool IsActive { get { return active; } set { if (active == value) return; active = value; Raise("IsActive"); Raise("Tip"); } }
        public string Title { get { return item.Title; } }
        public string Artist { get { return item.Artist; } }
        public bool HasArtist { get { return item.Artist.Length > 0; } }
        public string AppName { get { return item.AppName; } }
        public ImageSource Icon { get { return item.Icon; } }
        public bool HasIcon { get { return item.Icon != null; } }
        public bool NoIcon { get { return item.Icon == null; } }
        public string Initial { get { string n = item.AppName; return n.Length > 0 ? n.Substring(0, 1).ToUpperInvariant() : "?"; } }
        public Brush Tint { get { return Glyphs.Tint(item.Id); } }
        public ImageSource Thumb { get { return item.Thumb; } }
        // The picture as the card's background (made here: a brush bound inside a template loses its data).
        ImageSource artFor; Brush art;
        public Brush Art
        {
            get
            {
                if (item.Thumb == null) return null;
                if (artFor != item.Thumb)
                {
                    // Shown as sharp as the player sends it, scaled smoothly. Chrome and Edge only hand Windows a picture
                    // of about 150 px; only a really tiny one (under 120 px) is softened rather than shown blocky.
                    var bs = item.Thumb as BitmapSource;
                    ImageSource pic = item.Thumb;
                    if (bs != null && bs.PixelWidth > 0 && bs.PixelWidth < 120) { var soft = Soften(bs); if (soft != null) pic = soft; }
                    else if (bs != null && Math.Min(bs.PixelWidth, bs.PixelHeight) < Enlarged) { var big = Enlarge(bs); if (big != null) pic = big; }
                    var b = new ImageBrush(pic) { Stretch = Stretch.UniformToFill };
                    RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
                    b.Freeze();
                    art = b; artFor = item.Thumb;
                }
                return art;
            }
        }
        public bool HasThumb { get { return item.Thumb != null; } }
        public bool NoThumb { get { return item.Thumb == null; } }
        public bool Playing { get { return item.Playing; } }
        public bool CanPrev { get { return item.CanPrev; } }
        public bool CanNext { get { return item.CanNext; } }
        public bool CanToggle { get { return item.CanToggle; } }
        public bool CanSeek { get { return item.CanSeek && HasTimeline; } }
        // Segoe Fluent Icons (Segoe MDL2 Assets on Windows 10): the same pictures Windows' own card uses.
        public string PlayGlyph { get { return item.Playing ? "" : ""; } }
        public string PlayTip { get { return item.Playing ? "Pause" : "Play"; } }
        public string Tip
        {
            get
            {
                if (active) return item.AppName.Length > 0 ? "Go to " + item.AppName : "Go to what's playing";
                return (item.AppName.Length > 0 ? item.AppName + ": " : "") + item.Title;
            }
        }

        // The bar under the title: only when the player says how long it is (up to a day; live streams say 0).
        public bool HasTimeline { get { return item.Duration.TotalSeconds >= 1 && item.Duration.TotalHours <= 24; } }
        public bool NoTimeline { get { return !HasTimeline; } }

        public TimeSpan PositionAt(DateTime utcNow)
        {
            var p = item.Position;
            if (item.Playing && item.Updated > DateTime.MinValue)
            {
                var since = utcNow - item.Updated;
                if (since > TimeSpan.Zero && since.TotalHours < 24) p += since;
            }
            if (p < TimeSpan.Zero) p = TimeSpan.Zero;
            if (p > item.Duration) p = item.Duration;
            return p;
        }

        // 0 to 1, now (the bar asks every frame while it plays, so it moves smoothly).
        public double ProgressAt(DateTime utcNow)
        {
            if (scrubbing) return scrubAt;
            if (!HasTimeline) return 0;
            return Math.Max(0, Math.Min(1, PositionAt(utcNow).TotalSeconds / item.Duration.TotalSeconds));
        }

        // A browser's picture is about 150 px wide, and a video's only about 84 px tall: the card and its pills show it
        // two to three times larger on a high-DPI screen, and Windows' own scaling leaves stair-stepped edges. So a
        // small picture is enlarged once here with a Lanczos filter (what photo editors use), short side to 480 px,
        // which keeps edges clean. It can't add detail the picture doesn't have.
        public const int Enlarged = 300;
        public static BitmapSource Enlarge(BitmapSource src)
        {
            try
            {
                var conv = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
                int sw = conv.PixelWidth, sh = conv.PixelHeight;
                if (sw < 2 || sh < 2) return null;
                double f = 480.0 / Math.Min(sw, sh);
                int dw = Math.Max(1, (int)Math.Round(sw * f)), dh = Math.Max(1, (int)Math.Round(sh * f));
                var px = new byte[sw * sh * 4];
                conv.CopyPixels(px, sw * 4, 0);
                var mid = Resample(px, sw, sh, dw, true);            // across
                var outPx = Resample(mid, dw, sh, dh, false);        // down
                var bmp = BitmapSource.Create(dw, dh, 96, 96, PixelFormats.Pbgra32, null, outPx, dw * 4);
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        static double Lanczos(double x)
        {
            x = Math.Abs(x);
            if (x < 1e-9) return 1;
            if (x >= 3) return 0;
            double px = Math.PI * x;
            return 3 * Math.Sin(px) * Math.Sin(px / 3) / (px * px);
        }

        // One pass of a separable Lanczos-3 resize, along rows (across) or columns. Pixels are premultiplied BGRA.
        static byte[] Resample(byte[] src, int w, int h, int to, bool across)
        {
            int from = across ? w : h, ow = across ? to : w, oh = across ? h : to;
            var dst = new byte[ow * oh * 4];
            double scale = (double)from / to;
            var taps = new int[to][]; var wts = new double[to][];
            for (int o = 0; o < to; o++)
            {
                double c = (o + 0.5) * scale - 0.5;
                int a = (int)Math.Floor(c) - 2, n = 6;
                taps[o] = new int[n]; wts[o] = new double[n];
                double sum = 0;
                for (int k = 0; k < n; k++)
                {
                    int i = a + k;
                    double wt = Lanczos(c - i);
                    taps[o][k] = Math.Max(0, Math.Min(from - 1, i));
                    wts[o][k] = wt; sum += wt;
                }
                for (int k = 0; k < n; k++) wts[o][k] /= sum;
            }
            for (int y = 0; y < oh; y++)
                for (int x = 0; x < ow; x++)
                {
                    int o = across ? x : y;
                    var t = taps[o]; var wt = wts[o];
                    double b = 0, g = 0, r = 0, al = 0;
                    for (int k = 0; k < t.Length; k++)
                    {
                        int si = across ? (y * w + t[k]) * 4 : (t[k] * w + x) * 4;
                        b += src[si] * wt[k]; g += src[si + 1] * wt[k]; r += src[si + 2] * wt[k]; al += src[si + 3] * wt[k];
                    }
                    int A = Clip(al);
                    int di = (y * ow + x) * 4;
                    dst[di] = (byte)Math.Min(A, Clip(b)); dst[di + 1] = (byte)Math.Min(A, Clip(g)); dst[di + 2] = (byte)Math.Min(A, Clip(r)); dst[di + 3] = (byte)A;
                }
            return dst;
        }
        static int Clip(double v) { return v <= 0 ? 0 : v >= 255 ? 255 : (int)(v + 0.5); }

        static ImageSource Soften(BitmapSource src)
        {
            try
            {
                int w = 480, h = Math.Max(1, (int)Math.Round(480.0 * src.PixelHeight / src.PixelWidth));
                // Drawn a little larger than the frame, so the blur's soft edges fall outside it.
                var img = new Image { Source = src, Stretch = Stretch.Fill, Width = w * 1.1, Height = h * 1.1, Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 7 } };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                var host = new Canvas { Width = w, Height = h, ClipToBounds = true };
                Canvas.SetLeft(img, -w * 0.05); Canvas.SetTop(img, -h * 0.05);
                host.Children.Add(img);
                host.Measure(new Size(w, h));
                host.Arrange(new Rect(0, 0, w, h));
                var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(host);
                rtb.Freeze();
                return rtb;
            }
            catch { return null; }
        }

        // ---- dragging the bar (scrubbing): the times show where previous and next were, like on Android.
        public bool Scrubbing { get { return scrubbing; } }
        public bool NotScrubbing { get { return !scrubbing; } }
        public void BeginScrub(double at) { scrubbing = true; scrubAt = Clamp(at); owner.Touch(); Raise("Scrubbing"); Raise("NotScrubbing"); Raise("Elapsed"); Raise("Total"); }
        public void ScrubTo(double at) { scrubAt = Clamp(at); Raise("Elapsed"); }
        public void EndScrub(bool apply)
        {
            if (!scrubbing) return;
            scrubbing = false;
            if (apply && CanSeek)
            {
                var to = TimeSpan.FromTicks((long)(item.Duration.Ticks * scrubAt));
                item.Position = to; item.Updated = DateTime.UtcNow;
                heldAt = to; heldUntil = DateTime.UtcNow.AddSeconds(4);
                owner.Seek(this, to);
            }
            owner.Touch();
            Raise("Scrubbing"); Raise("NotScrubbing");
        }
        static double Clamp(double v) { return Math.Max(0, Math.Min(1, v)); }

        public string Elapsed
        {
            get { return Clock(scrubbing ? TimeSpan.FromTicks((long)(item.Duration.Ticks * scrubAt)) : PositionAt(DateTime.UtcNow)); }
        }
        public string Total { get { return Clock(item.Duration); } }
        string Clock(TimeSpan t)
        {
            bool hours = item.Duration.TotalHours >= 1;
            return hours ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds) : string.Format("{0}:{1:00}", (int)t.TotalMinutes, t.Seconds);
        }

        // ---- the output button, top right (what Android shows as the cast / output switcher)
        public string OutputText { get { return outputText; } }
        public string OutputGlyph { get { return outputGlyph; } }
        public string OutputTip { get { return outputTip; } }
        public bool HasOutput { get { return outputText.Length > 0; } }
        public void SetOutput(string text, string glyph, string tip)
        {
            if (text == outputText && glyph == outputGlyph && tip == outputTip) return;
            outputText = text ?? ""; outputGlyph = glyph ?? ""; outputTip = tip ?? "";
            Raise("OutputText"); Raise("OutputGlyph"); Raise("OutputTip"); Raise("HasOutput");
        }
    }

    class MediaVm : Obs
    {
        List<MediaItem> items = new List<MediaItem>();
        string pickedId = "";
        bool enabled = true, alive = true, loaded;
        int activeIndex;
        // What was playing at the last look, to see what has just started.
        HashSet<string> wasPlaying = new HashSet<string>();
        // When you last picked a player or pressed something on the card.
        DateTime touched = DateTime.MinValue;
        public Action<MediaItem, string> Send;   // (player, "toggle" | "prev" | "next" | "seek:<ticks>")
        public Action<CardVm> Changed;           // a card's player changed (the mixer labels its output)
        public Action<CardVm> OpenOutputs;       // the output button on a card

        public MediaVm()
        {
            Cards = new ObservableCollection<CardVm>();
        }

        // Every player, in Windows' order (the one Windows calls current first). The carousel shows them all.
        public ObservableCollection<CardVm> Cards { get; private set; }

        public void Do(CardVm card, string what)
        {
            if (card != null && Send != null) try { Send(card.Item, what); } catch { }
        }
        public void Seek(CardVm card, TimeSpan to) { Do(card, "seek:" + to.Ticks); }
        public void Touch() { touched = DateTime.UtcNow; }

        // The card in the middle of the carousel. Set by a swipe, a click on a side card, or the media card following
        // what's playing.
        public int ActiveIndex
        {
            get { return activeIndex; }
            set
            {
                if (Cards.Count == 0) return;
                int v = Math.Max(0, Math.Min(Cards.Count - 1, value));
                touched = DateTime.UtcNow;
                if (Cards[v].Id == pickedId && v == activeIndex) return;
                pickedId = Cards[v].Id;
                Mark();
            }
        }

        public void PickCard(CardVm c) { int i = Cards.IndexOf(c); if (i >= 0) ActiveIndex = i; }

        public void Step(int dir) { ActiveIndex = activeIndex + dir; }

        void Mark()
        {
            int at = Math.Max(0, Cards.ToList().FindIndex(c => c.Id == pickedId));
            for (int i = 0; i < Cards.Count; i++) Cards[i].IsActive = i == at;
            bool moved = at != activeIndex;
            activeIndex = at;
            if (moved) Raise("ActiveIndex");
            Raise("CardTip"); Raise("AppName");
        }

        // A new list from the background thread. The card follows what's playing: a player that has just started
        // is shown at once, and when the one in the middle isn't playing but another is, the carousel moves to that
        // one (Windows puts the player it calls current first). A player you picked, or just paused or played on the
        // card, stays for a few seconds, so the card doesn't move away under your pointer.
        public void Load(List<MediaItem> list)
        {
            bool had = Show;
            raw = list ?? new List<MediaItem>();
            items = Lineup(raw);
            items = Hold(items, Cards.Select(c => c.Item).ToList(), missing, dismissed.Keys, DateTime.UtcNow);
            bool scrubbing = Cards.Any(c => c.Scrubbing);
            string pick = Follow(items, pickedId, wasPlaying, !loaded, scrubbing || (DateTime.UtcNow - touched).TotalSeconds < 8);
            if (pick != null) pickedId = pick;
            wasPlaying = new HashSet<string>(items.Where(i => i.Playing).Select(i => i.Id));
            loaded = true;
            Sync();
            Mark();
            if (had != Show) RaiseAll();
        }

        // Players taken out of the lineup (right-click a card). One comes back only when it truly starts playing again:
        // it has been paused or stopped for a few seconds, then plays steadily. Players that flicker between playing
        // and paused (a browser loading the next video, a page with looping clips, a tab Windows briefly reports as
        // paused) stay out. A player that drops off Windows' list for a moment (no title while a page loads, a
        // browser re-creating its media session, a look at Windows that failed) keeps its place out of the lineup;
        // it is forgotten only once it has been gone for a minute.
        public class Dismissal { public DateTime Gone = DateTime.MinValue, QuietSince = DateTime.MinValue, PlayingSince = DateTime.MinValue; }
        public static readonly TimeSpan DismissQuiet = TimeSpan.FromSeconds(3), DismissSteady = TimeSpan.FromSeconds(1), DismissForget = TimeSpan.FromSeconds(60);
        readonly Dictionary<string, Dismissal> dismissed = new Dictionary<string, Dismissal>();
        List<MediaItem> raw = new List<MediaItem>();

        List<MediaItem> Lineup(List<MediaItem> list)
        {
            var back = new List<string>();
            var keep = Lineup(list, dismissed, DateTime.UtcNow, back);
            foreach (var id in back) Program.Log("Media card: " + id + " is back in the lineup (it started playing again).");
            return keep;
        }

        // Kept apart from the card, with the clock passed in, so the self-test can check it.
        public static List<MediaItem> Lineup(List<MediaItem> list, Dictionary<string, Dismissal> dismissed, DateTime now, List<string> back)
        {
            foreach (var id in dismissed.Keys.ToList())
            {
                var d = dismissed[id];
                if (list.Any(i => i.Id == id)) { d.Gone = DateTime.MinValue; continue; }
                if (d.Gone == DateTime.MinValue) d.Gone = now;
                else if (now - d.Gone >= DismissForget) dismissed.Remove(id);
            }
            var keep = new List<MediaItem>();
            foreach (var i in list)
            {
                Dismissal d;
                if (!dismissed.TryGetValue(i.Id, out d)) { keep.Add(i); continue; }
                if (!i.Playing)
                {
                    if (d.QuietSince == DateTime.MinValue || d.PlayingSince != DateTime.MinValue) d.QuietSince = now;
                    d.PlayingSince = DateTime.MinValue;
                    continue;
                }
                if (d.PlayingSince == DateTime.MinValue)
                {
                    // Only a real pause counts: a short one is a blip, and the player stays out.
                    if (d.QuietSince == DateTime.MinValue || now - d.QuietSince < DismissQuiet) { d.QuietSince = DateTime.MinValue; continue; }
                    d.PlayingSince = now;
                }
                if (now - d.PlayingSince < DismissSteady) continue;
                dismissed.Remove(i.Id);
                keep.Add(i);
                if (back != null) back.Add(i.Id);
            }
            return keep;
        }

        public void Dismiss(CardVm card)
        {
            if (card == null) return;
            var d = new Dismissal();
            if (!card.Item.Playing) d.QuietSince = DateTime.UtcNow;
            dismissed[card.Id] = d;
            touched = DateTime.MinValue;
            Load(raw);
        }

        // A player that drops off Windows' list for a moment (YouTube Music going to the previous song has no title
        // for a beat, a browser re-creating its media session) keeps its card, as it last was, for a few seconds, so
        // the carousel doesn't lose it and slide it back in at the far end. Players removed from the lineup on purpose
        // go at once. Kept apart from the card, with the clock passed in, so the self-test can check it.
        public static readonly TimeSpan HoldGone = TimeSpan.FromSeconds(4), SlotKept = TimeSpan.FromSeconds(60);
        readonly Dictionary<string, DateTime> missing = new Dictionary<string, DateTime>();
        readonly Dictionary<string, KeyValuePair<int, DateTime>> slots = new Dictionary<string, KeyValuePair<int, DateTime>>();

        public static List<MediaItem> Hold(List<MediaItem> items, List<MediaItem> shown, Dictionary<string, DateTime> missing, ICollection<string> skip, DateTime now)
        {
            var list = new List<MediaItem>(items);
            foreach (var id in missing.Keys.ToList())
                if (items.Any(i => i.Id == id) || !shown.Any(i => i.Id == id)) missing.Remove(id);
            for (int n = 0; n < shown.Count; n++)
            {
                var c = shown[n];
                if (items.Any(i => i.Id == c.Id) || skip.Contains(c.Id)) continue;
                DateTime since;
                if (!missing.TryGetValue(c.Id, out since)) missing[c.Id] = since = now;
                if (now - since >= HoldGone) continue;
                list.Insert(Math.Min(n, list.Count), c);
            }
            return list;
        }

        // Where a card that left should come back: the place it had, if it left in the last minute (a player closed
        // and opened again, or gone longer than the hold above); otherwise the end.
        public static int SlotFor(string id, int count, Dictionary<string, KeyValuePair<int, DateTime>> slots, DateTime now)
        {
            KeyValuePair<int, DateTime> s;
            if (!slots.TryGetValue(id, out s)) return count;
            slots.Remove(id);
            return now - s.Value < SlotKept ? Math.Min(s.Key, count) : count;
        }

        // Brings Cards in line with the list, keeping each player's card where it is, so the cards never shuffle
        // under you when Windows changes which player it calls current or a player changes song. A new player's
        // card joins at the end; one that was here a moment ago returns to its place.
        void Sync()
        {
            var now = DateTime.UtcNow;
            for (int i = Cards.Count - 1; i >= 0; i--)
                if (!items.Any(x => x.Id == Cards[i].Id))
                {
                    if (!dismissed.ContainsKey(Cards[i].Id)) slots[Cards[i].Id] = new KeyValuePair<int, DateTime>(i, now);
                    Cards.RemoveAt(i);
                }
            foreach (var it in items)
            {
                var card = Cards.FirstOrDefault(c => c.Id == it.Id);
                if (card == null) { card = new CardVm(this, it); Cards.Insert(SlotFor(it.Id, Cards.Count, slots, now), card); }
                else if (!Same(card.Item, it)) card.Update(it);
                var h = Changed;
                if (h != null) try { h(card); } catch { }
            }
        }

        static bool Same(MediaItem a, MediaItem b)
        {
            return a.Title == b.Title && a.Artist == b.Artist && a.AppName == b.AppName && a.Playing == b.Playing && a.CanPrev == b.CanPrev &&
                   a.CanNext == b.CanNext && a.CanToggle == b.CanToggle && a.CanSeek == b.CanSeek && a.Thumb == b.Thumb && a.Icon == b.Icon &&
                   a.Position == b.Position && a.Duration == b.Duration && a.Updated == b.Updated &&
                   a.LikeKind == b.LikeKind && a.CanLike == b.CanLike && a.CanDislike == b.CanDislike && a.Liked == b.Liked && a.Disliked == b.Disliked && a.LikeLocked == b.LikeLocked;
        }

        // Which player the card should show (null: none). Kept apart from the card so the self-test can check it.
        public static string Follow(List<MediaItem> items, string picked, HashSet<string> wasPlaying, bool first, bool recentlyTouched)
        {
            if (items.Count == 0) return null;
            var cur = items.FirstOrDefault(i => i.Id == picked);
            // Something just started playing: show it (whatever you touched last; you started it, or it started itself).
            var started = first ? null : items.FirstOrDefault(i => i.Playing && !wasPlaying.Contains(i.Id) && i.Id != picked);
            if (started != null) return started.Id;
            if (cur == null) return (items.FirstOrDefault(i => i.Playing) ?? items[0]).Id;
            if (!cur.Playing && !recentlyTouched)
            {
                var playing = items.FirstOrDefault(i => i.Playing);
                if (playing != null) return playing.Id;
            }
            return cur.Id;
        }

        public bool Enabled { get { return enabled; } set { if (enabled == value) return; enabled = value; RaiseAll(); } }
        public bool Alive { get { return alive; } set { if (alive == value) return; alive = value; RaiseAll(); } }

        public CardVm ActiveCard { get { return activeIndex >= 0 && activeIndex < Cards.Count ? Cards[activeIndex] : null; } }
        public MediaItem Current { get { var c = ActiveCard; return c == null ? null : c.Item; } }

        public bool Show { get { return Wanted && !squeezed; } }
        // It would show, but the screen is too short for it and the apps (Mixer.Fit).
        public bool Wanted { get { return enabled && alive && Cards.Count > 0; } }
        bool squeezed;
        public bool Squeezed { get { return squeezed; } set { if (squeezed == value) return; squeezed = value; RaiseAll(); } }
        // How tall the card in the middle is at the least: 178, the height of Windows 11's own media card in its
        // quick settings, on the desktop; 150 on a scaled-up screen (Leanback), where the room goes to the sliders.
        double cardMin = 178;
        public double CardMin { get { return cardMin; } set { if (Math.Abs(cardMin - value) < 0.5) return; cardMin = value; Raise("CardMin"); } }
        public bool Multiple { get { return Cards.Count > 1; } }
        public string AppName { get { var c = Current; return c == null ? "" : c.AppName; } }
        public string CardTip { get { return AppName.Length > 0 ? "Go to " + AppName : "Go to what's playing"; } }

        // For the self-test: three players, the middle one in the carousel's middle.
        public void Sample()
        {
            var now = DateTime.UtcNow;
            var a = new MediaItem { Id = "MSEdge", AppName = "Microsoft Edge", Title = "How the James Webb telescope sees the early universe", Artist = "Science Channel", CanToggle = true, CanNext = true, CanSeek = true,
                                    Duration = TimeSpan.FromMinutes(14.5), Position = TimeSpan.FromMinutes(3.2), Updated = now };
            var b = new MediaItem { Id = "Spotify.exe", AppName = "Spotify", Title = "Midnight City (Extended Mix, Remastered Edition 2024)", Artist = "M83", Playing = true, CanPrev = true, CanNext = true, CanToggle = true, CanSeek = true,
                                    Duration = TimeSpan.FromSeconds(243), Position = TimeSpan.FromSeconds(84), Updated = now };
            var c = new MediaItem { Id = "Chrome", AppName = "Google Chrome", Title = "Lo-fi beats to study to", Artist = "Lofi Girl", CanToggle = true };
            // Like buttons as a player that has them shows them: Spotify's heart (liked), YouTube's thumbs.
            b.LikeKind = "heart"; b.CanLike = true; b.Liked = true;
            a.LikeKind = "thumbs"; a.CanLike = a.CanDislike = true;
            // Spotify offers Windows its shuffle (on here); YouTube's page has a Shuffle button of its own.
            b.CanShuffle = b.ShuffleNative = b.ShuffleOn = true;
            a.CanShuffle = true;
            // A small video still, as browsers often send: the card softens it.
            a.Thumb = Small(SampleArt(Color.FromRgb(0x1E, 0x3A, 0x8A), Color.FromRgb(0x0E, 0xA5, 0xE9), true), 192, 108);
            b.Thumb = SampleArt(Color.FromRgb(0xFF, 0x8A, 0x5B), Color.FromRgb(0x7B, 0x4D, 0xFF), false);
            c.Thumb = SampleArt(Color.FromRgb(0x14, 0x53, 0x2D), Color.FromRgb(0xA3, 0xE6, 0x35), false);
            pickedId = ""; loaded = false; touched = DateTime.MinValue;
            Load(new List<MediaItem> { a, b, c });
            pickedId = b.Id;
            Mark();
        }

        // A player that's gone keeps its card for a moment; samples start clean.
        public void ClearSamples() { Cards.Clear(); missing.Clear(); slots.Clear(); }

        // A web app whose page the browser put to sleep, in the middle, after a play that didn't take.
        public void SampleAsleep()
        {
            var art = SampleArt(Color.FromRgb(0xB9, 0x1C, 0x1C), Color.FromRgb(0x1E, 0x1B, 0x4B), false);
            const string id = "selftest.asleep-sample";
            NowPlaying.GiveUp(id, NowPlaying.Pressed(id));
            ClearSamples();
            pickedId = ""; loaded = false; touched = DateTime.MinValue;
            Load(new List<MediaItem> { new MediaItem { Id = id, Process = "msedge", AppName = "YouTube Music", Title = "Midnight City", Artist = "M83", CanToggle = true, CanPrev = true, CanNext = true,
                CanSeek = true, Duration = TimeSpan.FromSeconds(243), Position = TimeSpan.FromSeconds(84), Updated = DateTime.UtcNow,
                LikeKind = "thumbs", CanLike = true, CanDislike = true, CanShuffle = true, Thumb = art } });
            pickedId = id;
            Mark();
        }

        // The middle card without its picture (a player that sends none).
        public const string Post = "A new multiplayer card game has been announced where you cheat by painting your cards to look like a different card\n\n" +
                                   "- Every card is played face up\n- Fool your friends and catch their lies too\n- For 2 to 6 players\n\nIt's called Draw a Lie and it's planned for January 14.";
        public void SamplePost()
        {
            var i = ActiveCard.Item;
            ActiveCard.Update(new MediaItem { Id = i.Id, AppName = i.AppName, Title = Post, Artist = i.Artist, Playing = i.Playing, CanPrev = i.CanPrev, CanNext = i.CanNext,
                                              CanToggle = i.CanToggle, CanSeek = i.CanSeek, Position = i.Position, Duration = i.Duration, Updated = i.Updated, Icon = i.Icon, Thumb = i.Thumb });
        }
        public void SampleNoArt()
        {
            var c = ActiveCard;
            if (c == null) return;
            var i = c.Item;
            var copy = new MediaItem { Id = i.Id, AppName = i.AppName, Title = i.Title, Artist = i.Artist, Playing = i.Playing, CanPrev = i.CanPrev, CanNext = i.CanNext,
                                       CanToggle = i.CanToggle, CanSeek = i.CanSeek, Position = i.Position, Duration = i.Duration, Updated = i.Updated, Icon = i.Icon };
            c.Update(copy);
        }

        static ImageSource Small(ImageSource art, int w, int h)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawImage(art, new Rect(0, 0, w, h));
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        static ImageSource SampleArt(Color from, Color to, bool wide)
        {
            double w = wide ? 640 : 400, h = wide ? 360 : 400;
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(new LinearGradientBrush(from, to, 45), null, new RectangleGeometry(new Rect(0, 0, w, h))));
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), null, new EllipseGeometry(new Point(w * 0.62, h * 0.45), h * 0.26, h * 0.26)));
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x00, 0x00)), null, new EllipseGeometry(new Point(w * 0.3, h * 0.8), h * 0.4, h * 0.22)));
            g.ClipGeometry = new RectangleGeometry(new Rect(0, 0, w, h));
            var img = new DrawingImage(g);
            img.Freeze();
            return img;
        }
    }

    // ======================================================================
    // The media carousel, after Android 17's (QPR1): the player in the middle is a full card, the others shrink
    // into slim pill cards on each side. Swipe (drag, touchpad, mouse wheel) or click a side card to bring it to
    // the middle; the cards morph between the two sizes on a spring, as Material 3 Expressive's motion does.
    // ======================================================================
    // Holds a media card's words and buttons. It gives them the full card's width (the carousel's Full, so the words
    // don't rewrap while the card shrinks into a pill) and measures them at their full height, which it hands to the
    // carousel (Carousel.Natural, on the card) instead of asking for it; then it lays them out in whatever height the
    // carousel gives the card. A card asking for its own height would be laid out that tall and cut off at the
    // carousel's height, which pushed a tall side card's rounded foot and its small play button out of sight.
    // Both values live on this card's own elements, not its data: the self-test draws several mixers from one set
    // of cards, and a value kept in the card's data was overwritten by whichever mixer was laid out last.
    public class Snug : Decorator
    {
        static Snug()
        {
            Carousel.FullProperty.OverrideMetadata(typeof(Snug), new FrameworkPropertyMetadata(300.0,
                FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));
        }

        protected override Size MeasureOverride(Size avail)
        {
            var child = Child as FrameworkElement;
            if (child == null) return new Size();
            double w = Math.Max(0, Carousel.GetFull(this) - 2);   // less the card's 1 px border
            if (double.IsNaN(child.Width) || Math.Abs(child.Width - w) > 0.5) child.Width = w;
            child.Measure(new Size(avail.Width, double.PositiveInfinity));
            var card = Card();
            if (card != null) Carousel.SetNatural(card, child.DesiredSize.Height);
            return new Size(Math.Min(avail.Width, child.DesiredSize.Width), 0);
        }

        protected override Size ArrangeOverride(Size size)
        {
            var child = Child;
            if (child != null) child.Arrange(new Rect(size));
            return size;
        }

        // The carousel's child this sits in.
        UIElement Card()
        {
            DependencyObject d = this;
            while (d != null)
            {
                var up = VisualTreeHelper.GetParent(d);
                if (up is Carousel) return d as UIElement;
                d = up;
            }
            return null;
        }
    }

    // A card's title over its artist, in no more room than Windows' own media card has for them, so a card never grows
    // with its title (up to 1.84 a web page that sent a whole post as its title made a card 440 px tall). The title is
    // drawn whole, in smaller type if it needs it. One that still doesn't fit is a post rather than a title: its first
    // paragraph is shown, or as many of its sentences as fit, and pointing at the words shows all of it.
    public class CardWords : Panel
    {
        public static readonly DependencyProperty TitleProperty = DependencyProperty.Register("Title", typeof(string), typeof(CardWords),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty RoomProperty = DependencyProperty.Register("Room", typeof(double), typeof(CardWords),
            new FrameworkPropertyMetadata(90.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public string Title { get { return (string)GetValue(TitleProperty); } set { SetValue(TitleProperty, value); } }
        public double Room { get { return (double)GetValue(RoomProperty); } set { SetValue(RoomProperty, value); } }

        static readonly double[] Sizes = { 16, 14, 13 }, Lines = { 21, 18, 17 };
        string fitted; double fittedWidth = -1, fittedRoom = -1;

        protected override Size MeasureOverride(Size avail)
        {
            if (InternalChildren.Count < 2) return new Size();
            var title = (TextBlock)InternalChildren[0];
            var artist = InternalChildren[1];
            artist.Measure(new Size(avail.Width, double.PositiveInfinity));
            double room = Room - artist.DesiredSize.Height;
            string text = Title ?? "";
            // The card is measured on every frame while the cards move: fit again only when something changed.
            if (text != fitted || Math.Abs(avail.Width - fittedWidth) > 0.5 || Math.Abs(room - fittedRoom) > 0.5)
            {
                string shown = Fit(title, text, avail.Width, room);
                string all = shown == OneLine(text) ? null : text;
                if (!Equals(ToolTip, all)) ToolTip = all;
                fitted = text; fittedWidth = avail.Width; fittedRoom = room;
            }
            title.Measure(new Size(avail.Width, double.PositiveInfinity));
            return new Size(Math.Max(title.DesiredSize.Width, artist.DesiredSize.Width), title.DesiredSize.Height + artist.DesiredSize.Height);
        }

        protected override Size ArrangeOverride(Size size)
        {
            double y = 0;
            foreach (UIElement c in InternalChildren) { c.Arrange(new Rect(0, y, size.Width, c.DesiredSize.Height)); y += c.DesiredSize.Height; }
            return size;
        }

        static string OneLine(string s) { return System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim(); }

        static bool Try(TextBlock tb, string s, int size, double width, double room)
        {
            tb.FontSize = Sizes[size]; tb.LineHeight = Lines[size]; tb.Text = s;
            tb.Measure(new Size(width, double.PositiveInfinity));
            return tb.DesiredSize.Height <= room + 0.5;
        }

        // Leaves the title's text and size set, and returns the text.
        static string Fit(TextBlock tb, string text, double width, double room)
        {
            string all = OneLine(text), first = "";
            foreach (var line in text.Split('\n')) { first = OneLine(first + " " + line); if (first.Length >= 20) break; }
            foreach (var s in new[] { all, first })
                for (int i = 0; i < Sizes.Length; i++) if (Try(tb, s, i, width, room)) return s;
            // Whole sentences, else whole phrases, else whole words, else (one endless word) letters.
            int small = Sizes.Length - 1;
            foreach (var part in new[] { @"(?<=[.!?\u3002\uFF01\uFF1F])\s*(?=\s|$|[\u3000-\u9FFF])", @"(?<=[,;:])\s|\s(?=[-|\u2013\u2014]\s)", @"\s", "" })
            {
                int least = part.Length > 2 ? 20 : 1;
                var ends = part.Length == 0 ? Enumerable.Range(1, first.Length).ToList()
                                            : System.Text.RegularExpressions.Regex.Matches(first, part).Cast<System.Text.RegularExpressions.Match>().Select(m => m.Index).ToList();
                int lo = 0, hi = ends.Count;   // the first lo ends fit
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (Try(tb, first.Substring(0, ends[mid - 1]), small, width, room)) lo = mid; else hi = mid - 1;
                }
                if (lo == 0 || ends[lo - 1] < least) continue;
                int end = ends[lo - 1];
                if (part.Length == 0 && char.IsHighSurrogate(first[end - 1]) && end > 1) end--;
                string cut = first.Substring(0, end).TrimEnd(' ', ',', ';', ':');
                Try(tb, cut, small, width, room);
                return cut;
            }
            return tb.Text;
        }
    }

    public class Carousel : Panel
    {
        public static int Measures, Arranges;   // for the self-test's stall report
        // The full card's content width when that card is in the middle: set on each card, inherited by what's in it,
        // so text keeps its width (and doesn't rewrap) while the card grows or shrinks.
        public static readonly DependencyProperty FullProperty = DependencyProperty.RegisterAttached("Full", typeof(double), typeof(Carousel),
            new FrameworkPropertyMetadata(300.0, FrameworkPropertyMetadataOptions.Inherits));
        public static double GetFull(DependencyObject d) { return (double)d.GetValue(FullProperty); }
        public static void SetFull(DependencyObject d, double v) { d.SetValue(FullProperty, v); }

        // 1 for the card in the middle, 0 once it's a side card: what's on the card fades with it.
        public static readonly DependencyProperty OpenProperty = DependencyProperty.RegisterAttached("Open", typeof(double), typeof(Carousel),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits));
        public static double GetOpen(DependencyObject d) { return (double)d.GetValue(OpenProperty); }

        // How tall a card's words and buttons are, set by the Snug around them (see Snug).
        public static readonly DependencyProperty NaturalProperty = DependencyProperty.RegisterAttached("Natural", typeof(double), typeof(Carousel),
            new PropertyMetadata(0.0));
        public static double GetNatural(DependencyObject d) { return (double)d.GetValue(NaturalProperty); }
        public static void SetNatural(DependencyObject d, double v) { d.SetValue(NaturalProperty, v); }
        public static void SetOpen(DependencyObject d, double v) { d.SetValue(OpenProperty, v); }

        public static readonly DependencyProperty IndexProperty = DependencyProperty.Register("Index", typeof(int), typeof(Carousel),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((Carousel)d).IndexChanged()));
        public int Index { get { return (int)GetValue(IndexProperty); } set { SetValue(IndexProperty, value); } }

        // Sizes, in device-independent pixels: a pill is 36 wide, 6 apart, as tall as the full card (about the share of the
        // width Android 17 gives them). Wide enough that its 16 px rounded corners fit on both sides.
        public const double Pill = 36, Gap = 6;
        // Material 3 Expressive's default spatial spring (stiffness 700, damping ratio 0.9).
        const double Stiffness = 700, Damping = 0.9;

        double pos, vel, target;
        bool running, settled = true;
        DateTime lastFrame;

        public event Action<Rect> ActiveMoved;     // where the middle card is, for the glow
        public event Action<FrameworkElement> Clicked;

        public Carousel()
        {
            ClipToBounds = false;
            Unloaded += delegate { Stop(); };
            IsVisibleChanged += delegate { if (!IsVisible) Snap(); };
        }

        public double Position { get { return pos; } }

        UIElement lastChild;
        int lastIndex;

        // Reading InternalChildren makes an items panel build its cards at once, which WPF forbids while the list
        // is still putting its template together. So nothing touches them before the first layout.
        bool ready;

        void IndexChanged()
        {
            if (!ready) { pos = target = Index; vel = 0; lastIndex = Index; return; }
            int n = InternalChildren.Count;
            var child = Index >= 0 && Index < n ? InternalChildren[Index] : null;
            // The same card at a new place (one before it went away): move with it rather than sliding.
            if (child != null && child == lastChild && Index != lastIndex) { pos += Index - lastIndex; target = Index; lastIndex = Index; InvalidateMeasure(); return; }
            lastChild = child; lastIndex = Index;
            target = Index;
            if (dragging) return;
            if (!CanAnimate) { Snap(); return; }
            Start();
        }

        bool CanAnimate { get { return Look.Motion && IsVisible && PresentationSource.FromVisual(this) != null; } }

        public void Snap()
        {
            Stop(); pos = target = Index; vel = 0; lastIndex = Index;
            if (!ready) return;
            lastChild = Index >= 0 && Index < InternalChildren.Count ? InternalChildren[Index] : null;
            InvalidateMeasure();
        }

        void Start()
        {
            settled = false;
            if (running) return;
            running = true;
            lastFrame = DateTime.UtcNow;
            CompositionTarget.Rendering += Frame;
        }

        void Stop()
        {
            if (!running) return;
            running = false;
            CompositionTarget.Rendering -= Frame;
        }

        void Frame(object s, EventArgs e)
        {
            var now = DateTime.UtcNow;
            double dt = Math.Min(1 / 30.0, Math.Max(0.001, (now - lastFrame).TotalSeconds));
            lastFrame = now;
            if (dragging || wheeling) { InvalidateMeasure(); return; }
            // A damped spring, stepped in small slices so it stays steady at any frame rate.
            double c = 2 * Damping * Math.Sqrt(Stiffness);
            for (int i = 0; i < 4; i++)
            {
                double h = dt / 4;
                double a = -Stiffness * (pos - target) - c * vel;
                vel += a * h;
                pos += vel * h;
            }
            if (Math.Abs(pos - target) < 0.0008 && Math.Abs(vel) < 0.002) { pos = target; vel = 0; settled = true; Stop(); }
            InvalidateMeasure();
        }

        // ---- layout

        // Which cards show with card a in the middle: it and two more, as on Android. The first card's pills both sit
        // to its right, the last card's to its left, and any other has one on each side.
        static void Shown(int a, int n, out int lo, out int hi)
        {
            lo = hi = a;
            if (n <= 1) return;
            if (a <= 0) { lo = 0; hi = Math.Min(n - 1, 2); }
            else if (a >= n - 1) { hi = n - 1; lo = Math.Max(0, n - 3); }
            else { lo = a - 1; hi = a + 1; }
        }

        // The settled layout with card a full: the pills a fixed width, the full card takes the rest.
        double[] Layout(double width, int a, out double[] gaps)
        {
            int n = InternalChildren.Count;
            var w = new double[n];
            gaps = new double[n];
            if (n == 0) return w;
            a = Math.Max(0, Math.Min(n - 1, a));
            int lo, hi;
            Shown(a, n, out lo, out hi);
            int pills = hi - lo;
            double full = Math.Max(0, width - pills * (Pill + Gap));
            for (int k = lo; k <= hi; k++) { w[k] = k == a ? full : Pill; gaps[k] = k < hi ? Gap : 0; }
            return w;
        }

        // Every card's width (and the gap after it) with the carousel at position p: between two settled layouts,
        // a blend of them, so one card narrows into a pill as the next widens into the full card.
        double[] Widths(double width, double p, out double[] gaps)
        {
            int n = InternalChildren.Count;
            p = Math.Max(0, Math.Min(Math.Max(0, n - 1), p));
            int a = (int)Math.Floor(p), b = Math.Min(n - 1, a + 1);
            double f = p - a;
            double[] ga, gb;
            var wa = Layout(width, a, out ga);
            if (f < 1e-6 || b == a) { gaps = ga; return wa; }
            var wb = Layout(width, b, out gb);
            gaps = new double[n];
            var w = new double[n];
            for (int k = 0; k < n; k++) { w[k] = wa[k] + (wb[k] - wa[k]) * f; gaps[k] = ga[k] + (gb[k] - ga[k]) * f; }
            return w;
        }

        protected override Size MeasureOverride(Size avail)
        {
            Measures++;
            ready = true;
            double width = double.IsInfinity(avail.Width) ? 360 : avail.Width;
            double h = 0;
            int n = InternalChildren.Count;
            // Each card is measured at the width it has now, not its full width: a card bigger than its slot would be
            // laid out full size and cut off, so a pill lost its right-hand rounded corners and anything centred on it.
            // (The words inside keep the full card's width, so they don't rewrap as it shrinks.)
            double[] nowGaps;
            var now = Widths(width, pos, out nowGaps);
            var tall = new double[n];
            for (int k = 0; k < n; k++)
            {
                var child = InternalChildren[k];
                double[] g;
                double full = Layout(width, k, out g)[k];
                if (Math.Abs(GetFull(child) - full) > 0.5) SetFull(child, full);
                var cv = VmOf(child);
                if (cv != null) cv.Full = full;
                child.Measure(new Size(Math.Max(0, k < now.Length ? now[k] : full), double.PositiveInfinity));
                // The card's frame (its least height) or its words and buttons plus the 1 px border, whichever is taller.
                double natural = GetNatural(child);
                tall[k] = Math.Max(child.DesiredSize.Height, natural > 0 ? natural + 2 : 0);
            }
            // As tall as the card in the middle needs, never as tall as the tallest card in the lineup: up to 1.74 a
            // side card or one out of sight with a long title stretched the middle card and every pill to its height,
            // with an empty band above and below the words. (A card's words sit in a Snug, which tells the carousel how
            // tall they are without making the card that tall, so a pill with a long title is still cut to the same height.)
            // While the cards move, the height glides from one middle card's to the next.
            if (n > 0)
            {
                double p = Math.Max(0, Math.Min(n - 1, pos));
                int a = (int)Math.Floor(p), b = Math.Min(n - 1, a + 1);
                double f = p - a;
                h = tall[a] + (tall[b] - tall[a]) * f;
            }
            return new Size(width, h);
        }

        protected override Size ArrangeOverride(Size size)
        {
            Arranges++;
            int n = InternalChildren.Count;
            if (n == 0) return size;
            if (pos > n - 1 || target > n - 1) { target = Math.Min(target, n - 1); pos = Math.Min(pos, n - 1); }
            double[] gaps;
            var w = Widths(size.Width, pos, out gaps);
            double x = 0;
            Rect active = Rect.Empty;
            int mid = (int)Math.Round(Math.Max(0, Math.Min(n - 1, pos)));
            for (int k = 0; k < n; k++)
            {
                var child = InternalChildren[k];
                double d = Math.Abs(k - pos);
                double inset = 0;
                var r = new Rect(x, inset, Math.Max(0, w[k]), Math.Max(0, size.Height - 2 * inset));
                child.Arrange(r);
                // What's on the card shows only once it's nearly full size, and goes first when it shrinks.
                double open = Math.Max(0, Math.Min(1, 1 - d * 2.2));
                if (Math.Abs(GetOpen(child) - open) > 0.001) SetOpen(child, open);
                var cv = VmOf(child);
                if (cv != null) cv.Open = open;
                double shown = w[k] < 0.5 ? 0 : 1;
                if (child.Opacity != shown) child.Opacity = shown;
                if (k == mid) active = r;
                x += w[k] + gaps[k];
            }
            var h = ActiveMoved;
            if (h != null && !active.IsEmpty) h(active);
            return size;
        }

        // The card's own data: what's on it reads its size and openness from there (XAML in a template can't name
        // the carousel's attached properties).
        static CardVm VmOf(UIElement child)
        {
            var fe = child as FrameworkElement;
            return fe == null ? null : fe.DataContext as CardVm;
        }

        // ---- swiping

        Point downAt;
        double downPos;
        bool pressed, dragging, wheeling;
        FrameworkElement pressedCard;
        readonly List<KeyValuePair<DateTime, double>> trail = new List<KeyValuePair<DateTime, double>>();
        double wheelSum;
        DateTime wheelStep = DateTime.MinValue;
        DispatcherTimer wheelSettle;

        // The width one card step takes under the pointer.
        double StepWidth { get { return Math.Max(120, ActualWidth - 2 * (Pill + Gap)); } }

        static bool OnControl(object src)
        {
            var d = src as DependencyObject;
            while (d != null)
            {
                if (d is ButtonBase || d is Squiggle) return true;
                if (d is Carousel) return false;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        FrameworkElement CardOf(object src)
        {
            var d = src as DependencyObject;
            while (d != null)
            {
                var parent = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
                if (parent == this) return d as FrameworkElement;
                d = parent;
            }
            return null;
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            if (!ready) return;
            var card = CardOf(e.OriginalSource);
            // A button gets its click (a side card's only one is its small play/pause; the rest of the pill is one target).
            bool control = OnControl(e.OriginalSource) && card != null;
            if (control) return;
            pressed = true; dragging = false;
            pressedCard = card;
            downAt = e.GetPosition(this);
            downPos = running ? pos : Index;
            trail.Clear();
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (!pressed) return;
            if (e.LeftButton != MouseButtonState.Pressed) { pressed = false; EndDrag(false); return; }
            double dx = e.GetPosition(this).X - downAt.X;
            if (!dragging)
            {
                if (Math.Abs(dx) < 6 || InternalChildren.Count < 2) return;
                dragging = true;
                CaptureMouse();
                Start();
            }
            int n = InternalChildren.Count;
            double p = downPos - dx / StepWidth;
            // Past the first or last card it gives, but only a little (like Android's overscroll).
            if (p < 0) p = -Rubber(-p);
            if (p > n - 1) p = n - 1 + Rubber(p - (n - 1));
            pos = p;
            trail.Add(new KeyValuePair<DateTime, double>(DateTime.UtcNow, p));
            if (trail.Count > 6) trail.RemoveAt(0);
            InvalidateMeasure();
            e.Handled = true;
        }

        static double Rubber(double over) { return 0.3 * (1 - Math.Exp(-over * 3)); }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            if (!pressed) return;
            pressed = false;
            if (dragging) { EndDrag(true); e.Handled = true; return; }
            var card = CardOf(e.OriginalSource);
            if (card != null && card == pressedCard)
            {
                int i = InternalChildren.IndexOf(card);
                if (i != Index) { Index = i; e.Handled = true; }
                else { var h = Clicked; if (h != null) h(card); }
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (dragging) { pressed = false; EndDrag(true); }
        }

        void EndDrag(bool apply)
        {
            if (!dragging) return;
            dragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            int n = InternalChildren.Count;
            // Speed over the last moments of the drag, in cards per second.
            double v = 0;
            if (trail.Count >= 2)
            {
                var a = trail[0]; var b = trail[trail.Count - 1];
                double t = (b.Key - a.Key).TotalSeconds;
                if (t > 0.005) v = (b.Value - a.Value) / t;
            }
            int to = (int)Math.Round(pos + v * 0.12);
            // A deliberate swipe always moves at least one card.
            if (apply && Math.Abs(pos - downPos) > 0.18 && to == (int)Math.Round(downPos)) to += pos > downPos ? 1 : -1;
            to = Math.Max(0, Math.Min(n - 1, to));
            vel = Math.Max(-12, Math.Min(12, v));
            target = to;
            if (Index != to) Index = to; else IndexChanged();
            Start();
        }

        // A mouse wheel notch moves one card. A touchpad's horizontal swipe moves the cards with your fingers, and
        // they settle on the nearest card when you lift them.
        public void Wheel(int delta, bool horizontal)
        {
            if (!ready) return;
            int n = InternalChildren.Count;
            if (n < 2) return;
            if (horizontal && Math.Abs(delta) < 120)
            {
                if (!wheeling) { wheeling = true; downPos = running ? pos : Index; wheelSum = 0; Start(); }
                wheelSum += delta;
                double p = downPos + wheelSum / 600.0;
                if (p < 0) p = -Rubber(-p);
                if (p > n - 1) p = n - 1 + Rubber(p - (n - 1));
                pos = p;
                if (wheelSettle == null)
                {
                    wheelSettle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
                    wheelSettle.Tick += delegate
                    {
                        wheelSettle.Stop();
                        wheeling = false;
                        int to = (int)Math.Round(pos);
                        if (Math.Abs(pos - downPos) > 0.18 && to == (int)Math.Round(downPos)) to += pos > downPos ? 1 : -1;
                        to = Math.Max(0, Math.Min(InternalChildren.Count - 1, to));
                        target = to;
                        if (Index != to) Index = to; else IndexChanged();
                        Start();
                    };
                }
                wheelSettle.Stop(); wheelSettle.Start();
                InvalidateMeasure();
                return;
            }
            // Mouse notches (and vertical touchpad scrolling, added up): one card per notch, not too fast.
            if ((DateTime.UtcNow - wheelStep).TotalMilliseconds > 600) wheelSum = 0;
            wheelSum += delta;
            if (Math.Abs(wheelSum) < 120) return;
            if ((DateTime.UtcNow - wheelStep).TotalMilliseconds < 220) { wheelSum = 0; return; }
            int dir = wheelSum > 0 ? 1 : -1;
            wheelSum = 0;
            wheelStep = DateTime.UtcNow;
            // Horizontal: right is forward. Vertical: down (a negative delta) is forward, like a list.
            int step = horizontal ? dir : -dir;
            int next = Math.Max(0, Math.Min(n - 1, Index + step));
            if (next != Index) Index = next;
        }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            base.OnPreviewMouseWheel(e);
            if (!ready || InternalChildren.Count < 2) return;
            Wheel(e.Delta, false);
            e.Handled = true;
        }

        // For the self-test: the settled widths of the cards.
        public double[] SettledWidths() { double[] g; return Layout(ActualWidth, Index, out g); }
    }

    // The bar under the title, after Android's media seek bar: the played part is a gentle wave that drifts while
    // it plays and flattens when it pauses or while you drag it; the rest is a thin faint line; a slim upright
    // handle marks the spot when the player lets you move it. The numbers are Android's (SystemUI's SeekBarTrack):
    // a 20 px wave, 3 px high, drifting 8 px a second, 2 px lines, a 4 x 16 handle.
    public class Squiggle : FrameworkElement
    {
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(Squiggle),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) => ((Squiggle)d).pens = null));
        public Brush Ink { get { return (Brush)GetValue(InkProperty); } set { SetValue(InkProperty, value); } }

        public static readonly DependencyProperty PlayingProperty = DependencyProperty.Register("Playing", typeof(bool), typeof(Squiggle),
            new FrameworkPropertyMetadata(false, (d, e) => ((Squiggle)d).Wake()));
        public bool Playing { get { return (bool)GetValue(PlayingProperty); } set { SetValue(PlayingProperty, value); } }

        public static readonly DependencyProperty SeekableProperty = DependencyProperty.Register("Seekable", typeof(bool), typeof(Squiggle),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public bool Seekable { get { return (bool)GetValue(SeekableProperty); } set { SetValue(SeekableProperty, value); } }

        const double WaveLength = 20, Amplitude = 3, Speed = 8, Line = 2, ThumbW = 4, ThumbH = 16, HeadGap = 4;
        double amp, phase;
        bool running;
        DateTime last;
        Pen[] pens;
        DispatcherTimer slow;

        public Squiggle()
        {
            Height = 24;
            SnapsToDevicePixels = false;
            Focusable = false;
            IsVisibleChanged += delegate { Wake(); };
            Loaded += delegate { Wake(); };
            Unloaded += delegate { Halt(); if (slow != null) slow.Stop(); };
            DataContextChanged += delegate { InvalidateVisual(); Wake(); };
        }

        internal CardVm Card { get { return DataContext as CardVm; } }
        bool Wavy { get { var c = Card; return Playing && (c == null || !c.Scrubbing); } }

        // Draws every frame only while it moves (playing, or the wave growing or flattening) and can be seen.
        public void Wake()
        {
            bool live = IsVisible && Look.Motion && PresentationSource.FromVisual(this) != null;
            if (!live)
            {
                amp = Wavy && Look.Motion ? Amplitude : 0; Halt(); InvalidateVisual();
                // Without animations the bar still moves along while it plays, a step a second.
                bool tick = IsVisible && Playing && PresentationSource.FromVisual(this) != null;
                if (tick && slow == null) { slow = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; slow.Tick += delegate { InvalidateVisual(); }; }
                if (slow != null) { if (tick) slow.Start(); else slow.Stop(); }
                return;
            }
            if (slow != null) slow.Stop();
            if (Wavy || amp > 0.01) Run(); else { Halt(); InvalidateVisual(); }
        }

        void Run()
        {
            if (running) return;
            running = true;
            last = DateTime.UtcNow;
            CompositionTarget.Rendering += Frame;
        }

        void Halt()
        {
            if (!running) return;
            running = false;
            CompositionTarget.Rendering -= Frame;
        }

        void Frame(object s, EventArgs e)
        {
            var now = DateTime.UtcNow;
            double dt = Math.Min(0.05, Math.Max(0, (now - last).TotalSeconds));
            last = now;
            // Grows over about 0.8 s when it starts playing, flattens in about 0.55 s.
            double goal = Wavy ? Amplitude : 0;
            double rate = goal > amp ? Amplitude / 0.8 : Amplitude / 0.55;
            amp = goal > amp ? Math.Min(goal, amp + rate * dt) : Math.Max(goal, amp - rate * dt);
            phase = (phase + Speed * dt) % WaveLength;
            InvalidateVisual();
            if (!Wavy && amp <= 0.001) Halt();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 4) return;
            // Hit area: the whole strip.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            var c = Card;
            double p = c == null ? 0 : c.ProgressAt(DateTime.UtcNow);
            double y = Math.Round(h / 2) ;
            if (pens == null)
            {
                var ink = Ink as SolidColorBrush;
                Color col = ink != null ? ink.Color : Colors.White;
                var on = new SolidColorBrush(col); on.Freeze();
                var off = new SolidColorBrush(Color.FromArgb((byte)(col.A * 0.3), col.R, col.G, col.B)); off.Freeze();
                var a = new Pen(on, Line) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; a.Freeze();
                var b = new Pen(off, Line) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; b.Freeze();
                pens = new[] { a, b };
            }
            bool thumb = Seekable;
            double pad = thumb ? ThumbW / 2 : Line / 2;
            double x0 = pad, x1 = w - pad;
            double head = x0 + (x1 - x0) * p;
            double gap = thumb ? HeadGap + ThumbW / 2 : 0;

            // The rest of the track, faint and flat.
            if (x1 - (head + gap) > 0.5) dc.DrawLine(pens[1], new Point(head + gap, y), new Point(x1, y));

            // The played part: a wave whose height tapers to flat over the last wavelength before the handle.
            double end = head - gap;
            if (end - x0 > 0.5)
            {
                if (amp < 0.05) dc.DrawLine(pens[0], new Point(x0, y), new Point(end, y));
                else
                {
                    var g = new StreamGeometry();
                    using (var ctx = g.Open())
                    {
                        ctx.BeginFigure(new Point(x0, y + Wave(x0, end)), false, false);
                        var pts = new List<Point>();
                        for (double x = x0 + 1; x < end; x += 1) pts.Add(new Point(x, y + Wave(x, end)));
                        pts.Add(new Point(end, y + Wave(end, end)));
                        ctx.PolyLineTo(pts, true, true);
                    }
                    g.Freeze();
                    dc.DrawGeometry(null, pens[0], g);
                }
            }

            if (thumb)
            {
                double tx = Math.Round(head - ThumbW / 2);
                dc.DrawRoundedRectangle(pens[0].Brush, null, new Rect(tx, y - ThumbH / 2, ThumbW, ThumbH), ThumbW / 2, ThumbW / 2);
            }
        }

        double Wave(double x, double end)
        {
            double taper = Math.Max(0, Math.Min(1, (end - x) / WaveLength));
            return -amp * taper * Math.Sin((x - phase) * 2 * Math.PI / WaveLength);
        }

        // ---- dragging (scrubbing)

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            var c = Card;
            if (c == null || !c.CanSeek || !c.IsActive) return;
            CaptureMouse();
            c.BeginScrub(At(e));
            Wake();
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var c = Card;
            if (c == null || !c.Scrubbing || !IsMouseCaptured) return;
            c.ScrubTo(At(e));
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            var c = Card;
            if (c == null || !c.Scrubbing) return;
            c.ScrubTo(At(e));
            if (IsMouseCaptured) ReleaseMouseCapture();
            else Finish(true);
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            Finish(true);
        }

        void Finish(bool apply)
        {
            var c = Card;
            if (c == null || !c.Scrubbing) return;
            c.EndScrub(apply);
            Wake();
            InvalidateVisual();
        }

        double At(MouseEventArgs e)
        {
            double pad = ThumbW / 2;
            double w = Math.Max(1, ActualWidth - 2 * pad);
            return Math.Max(0, Math.Min(1, (e.GetPosition(this).X - pad) / w));
        }

        // Paused (or not drawing every frame): still redraw now and then so the bar follows a seek from elsewhere.
        public void Nudge() { if (!running) InvalidateVisual(); }
    }

    // Small sums for the card's XAML: "minus:2" (a width less the card's border), "fade:0.45" (up to 0.45 as a card
    // closes), "lerp:0.5:1" (0.5 for a pill, 1 for the full card).
    public class Calc : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type type, object param, CultureInfo culture)
        {
            double v = value is double ? (double)value : 0;
            string[] p = (param as string ?? "").Split(':');
            double n = 0;
            if (p.Length > 1) double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out n);
            switch (p[0])
            {
                case "minus": return Math.Max(0, v - n);
                case "fade": return n * Math.Max(0, Math.Min(1, 1 - v));
                case "below": return n <= 0 ? 0 : Math.Max(0, Math.Min(1, 1 - v / n));   // 1 when closed, gone by v = n
                case "lerp":
                {
                    double m = 1;
                    if (p.Length > 2) double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out m);
                    return n + (m - n) * Math.Max(0, Math.Min(1, v));
                }
                default: return v;
            }
        }
        public object ConvertBack(object value, Type type, object param, CultureInfo culture) { return System.Windows.Data.Binding.DoNothing; }
    }

    // A rounded corner that glides to a new radius: the play button is a rounded square while playing and a circle
    // while paused, as on Android 16 and later.
    public static class Morph
    {
        public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached("Radius", typeof(double), typeof(Morph),
            new PropertyMetadata(-1.0, RadiusChanged));
        public static double GetRadius(DependencyObject d) { return (double)d.GetValue(RadiusProperty); }
        public static void SetRadius(DependencyObject d, double v) { d.SetValue(RadiusProperty, v); }

        static readonly DependencyProperty NowProperty = DependencyProperty.RegisterAttached("Now", typeof(double), typeof(Morph),
            new PropertyMetadata(0.0, (d, e) => { var b = d as Border; if (b != null) b.CornerRadius = new CornerRadius((double)e.NewValue); }));

        static void RadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var b = d as Border;
            if (b == null) return;
            double to = (double)e.NewValue;
            if ((double)e.OldValue < 0 || !Look.Motion || !b.IsVisible) { b.BeginAnimation(NowProperty, null); b.SetValue(NowProperty, to); return; }
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(350)) { EasingFunction = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut } };
            b.BeginAnimation(NowProperty, a);
        }
    }

    // ---- the background thread that reads Windows' media controls

    static class NowPlaying
    {
        static Thread worker;
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static volatile bool open, on = true;
        static readonly Queue<KeyValuePair<string, string>> commands = new Queue<KeyValuePair<string, string>>();
        static Action<List<MediaItem>> post;
        static long beat = DateTime.UtcNow.Ticks;

        // Everything a play press may do once the player said yes and stayed paused. It's given only the player's
        // media controls (askPlay, askToggle), so it has no way to touch a window; the self-test checks that the
        // window in front, the browser's place and its tabs stay just as they were.
        internal static string ResumeQuietly(Func<bool> playing, Func<bool> stillWanted, Func<bool> askPlay, Func<bool> askToggle, int waitMs)
        {
            if (playing()) return "is playing.";
            if (!stillWanted()) return "was pressed again; not checked.";
            bool again = askPlay();
            if (WaitPlaying(playing, waitMs)) return "said yes but stayed paused; asked again, and it played.";
            if (!stillWanted()) return "said yes but stayed paused; pressed again since, so left alone.";
            if (playing()) return "said yes but stayed paused; asked again, and it played.";
            bool toggled = askToggle();
            if (WaitPlaying(playing, waitMs)) return "said yes but stayed paused; asked again (" + (again ? "accepted" : "refused") + "), then Windows' play/pause toggle started it.";
            return "said yes but stayed paused; asked again (" + (again ? "accepted" : "refused") + ") and tried the play/pause toggle (" + (toggled ? "accepted" : "refused") +
                   "), still paused. It doesn't take play from Windows' media controls right now (Edge does this with a tab it has put to sleep). Left alone: nothing was brought forward.";
        }

        static bool WaitPlaying(Func<bool> playing, int ms)
        {
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < ms) { if (playing()) return true; Thread.Sleep(50); }
            return playing();
        }

        // Programs heard making sound lately, by process name (from the mixer's level meters, so only while it's open).
        static readonly Dictionary<string, DateTime> heard = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        public static void Heard(string path)
        {
            string name;
            try { name = System.IO.Path.GetFileNameWithoutExtension(path); } catch { return; }
            lock (heard) heard[name] = DateTime.UtcNow;
        }
        static bool HeardNow(string process)
        {
            DateTime at;
            lock (heard) return heard.TryGetValue(process ?? "", out at) && (DateTime.UtcNow - at).TotalMilliseconds < 700;
        }

        // False when Sound Mixer was built without Windows' media controls (very old Windows).
#if MEDIACARD
        public static readonly bool Built = true;
#else
        public static readonly bool Built = false;
#endif

        public static void Start(Action<List<MediaItem>> onChange)
        {
            if (!Built || worker != null) return;
            post = onChange;
            BrowserArt.Ready = delegate { wake.Set(); };
            try
            {
                worker = new Thread(Run);
                worker.IsBackground = true;
                worker.Name = "Sound Mixer media card";
                worker.SetApartmentState(ApartmentState.MTA);
                worker.Priority = ThreadPriority.BelowNormal;
                worker.Start();
            }
            catch (Exception ex) { Program.Log("Media card: couldn't start (" + ex.Message + ")."); }
        }

        // The mixer is open: look often. Closed: look now and then, so the card is ready when it opens.
        public static void SetOpen(bool v) { open = v; if (v) wake.Set(); }
        public static void SetEnabled(bool v) { if (on == v) return; on = v; wake.Set(); }

        // Play/pause presses per player. A check started by one press (is it really playing?) gives up as soon as the
        // player is pressed again: quick play, pause, play must never end with Sound Mixer pulling the player's window
        // forward (which closes the mixer) or overriding the last press. Up to 1.54 a pause pressed within 1.5 s of a
        // play looked like "said yes but stayed paused", so the browser came forward and was told to play again.
        static readonly Dictionary<string, int> presses = new Dictionary<string, int>();
        public static int Pressed(string id) { lock (presses) { int n; presses.TryGetValue(id, out n); presses[id] = ++n; return n; } }
        public static int Presses(string id) { lock (presses) { int n; presses.TryGetValue(id, out n); return n; } }
        // True while no other press of this player came after press number gen.
        public static bool StillWanted(string id, int gen) { return Presses(id) == gen; }

        public static void Command(string id, string what, bool play = false)
        {
            // The press's number goes with it, for its play check, and so does what the press asks for: play or pause.
            if (what == "toggle")
            {
                what = "toggle:" + Pressed(id) + ":" + (play ? "play" : "pause");
                TellAgain(DateTime.UtcNow + CardVm.PlayHoldFor + TimeSpan.FromMilliseconds(200));
            }
            lock (commands) { commands.Enqueue(new KeyValuePair<string, string>(id, what)); if (commands.Count > 8) commands.Dequeue(); }
            wake.Set();
        }

        // True if the background thread hasn't checked in for a while (a player stopped answering).
        public static bool Stuck
        {
            get { return worker != null && on && (DateTime.UtcNow - new DateTime(Interlocked.Read(ref beat))).TotalSeconds > 15; }
        }

        static void Beat() { Interlocked.Exchange(ref beat, DateTime.UtcNow.Ticks); }

        // The card shows a press at once, before Windows confirms it. A player that ignores the press never changes what
        // Windows says, and only changes are sent to the card, so up to 1.80 the card went on saying "playing" over a
        // paused player (a page Edge had put to sleep). Now what Windows says is sent once more when the press's hold
        // ends, or as soon as the play check gives up.
        static readonly object tellGate = new object();
        static string lastSig = null;
        static DateTime tellAgain = DateTime.MaxValue;
        static readonly Dictionary<string, int> gaveUp = new Dictionary<string, int>();
        static void TellAgain(DateTime at) { lock (tellGate) tellAgain = at; }

        // True when the card has to hear this: it's news, or a press may have left the card showing something else.
        internal static bool Tell(string sig, DateTime now)
        {
            lock (tellGate)
            {
                if (sig == lastSig && now < tellAgain) return false;
                if (now >= tellAgain) tellAgain = DateTime.MaxValue;
                lastSig = sig;
                return true;
            }
        }

        // The player didn't start for this press. A later press of the same player makes this out of date.
        internal static void GiveUp(string id, int gen)
        {
            lock (presses)
            {
                int n;
                if (!presses.TryGetValue(id, out n) || n != gen) return;
                gaveUp[id] = gen;
            }
            TellAgain(DateTime.MinValue);
            wake.Set();
        }
        internal static bool GaveUp(string id)
        {
            int n, g;
            lock (presses) return presses.TryGetValue(id, out n) && gaveUp.TryGetValue(id, out g) && n == g;
        }

        static void Post(List<MediaItem> list, string sig)
        {
            if (!Tell(sig, DateTime.UtcNow)) return;
            var p = post;
            if (p != null) try { p(list); } catch { }
        }

#if MEDIACARD
        static WMC.GlobalSystemMediaTransportControlsSessionManager manager;

        static void Run()
        {
            try
            {
                // Nothing at startup: the first look is a few seconds in (sooner if the mixer opens).
                wake.WaitOne(2500);
                int failures = 0;
                DateTime retryAt = DateTime.MinValue;
                int backoff = 30;
                while (true)
                {
                    Beat();
                    try
                    {
                        if (!on)
                        {
                            Post(new List<MediaItem>(), "");
                            manager = null;
                            wake.WaitOne(3000);
                            continue;
                        }
                        if (manager == null)
                        {
                            if (DateTime.UtcNow < retryAt) { wake.WaitOne(2000); continue; }
                            manager = Wait(WMC.GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 5000);
                            if (manager == null)
                            {
                                Program.Log("Media card: Windows' media controls didn't answer; the card stays hidden for now.");
                                retryAt = DateTime.UtcNow.AddSeconds(backoff);
                                backoff = Math.Min(600, backoff * 2);
                                Post(new List<MediaItem>(), "");
                                continue;
                            }
                            backoff = 30;
                        }
                        RunCommands();
                        Poll();
                        failures = 0;
                    }
                    catch (Exception ex)
                    {
                        failures++;
                        if (failures <= 3) Program.Log("Media card: " + ex.GetType().Name + ": " + ex.Message);
                        if (failures >= 3)
                        {
                            manager = null;
                            retryAt = DateTime.UtcNow.AddSeconds(10);
                            Post(new List<MediaItem>(), "");
                        }
                    }
                    wake.WaitOne(open ? 450 : 3000);
                }
            }
            catch (Exception ex)
            {
                // Never take Sound Mixer down with it: the card just goes away.
                try { Program.Log("Media card stopped: " + ex.Message); } catch { }
                try { Post(new List<MediaItem>(), ""); } catch { }
            }
        }

        // Waits for a Windows Runtime call without the Task helpers (they need the Windows SDK to build).
        static T Wait<T>(global::Windows.Foundation.IAsyncOperation<T> op, int ms)
        {
            if (op == null) return default(T);
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            while (op.Status == global::Windows.Foundation.AsyncStatus.Started && DateTime.UtcNow < until) Thread.Sleep(4);
            if (op.Status == global::Windows.Foundation.AsyncStatus.Completed) return op.GetResults();
            try { op.Cancel(); } catch { }
            return default(T);
        }

        // A play press only ever talks to the player through Windows' media controls. It never brings a window, tab or
        // app forward, never switches tabs and never takes the keyboard focus, not even for a moment: only a click on
        // the card itself goes to the player. Up to 1.68 a play that didn't take brought the browser forward on its
        // tab; 1.70 and 1.72 switched to the tab inside its window and pressed the page's Play button, which also
        // pulled the window forward for a moment. Both are gone.
        // A player can say yes to Play and still not play (Edge does this with a tab it has put to sleep after a long
        // pause). Then it's asked once more, and then Windows' play/pause toggle is tried. If it still won't play,
        // it's left alone, the card goes back to paused, and the log says so.
        static void CheckPlayed(global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession s, string id, int gen)
        {
            try
            {
                var t = new Thread(delegate()
                {
                    try
                    {
                        Thread.Sleep(1500);
                        string said = ResumeQuietly(delegate { return PlayingNow(s, id); }, delegate { return StillWanted(id, gen); },
                            delegate { return Wait(s.TryPlayAsync(), 1500); }, delegate { return Wait(s.TryTogglePlayPauseAsync(), 1500); }, 700);
                        Program.Log("Media card: play: " + id + " " + said);
                        if (!PlayingNow(s, id)) GiveUp(id, gen);
                    }
                    catch (Exception ex) { try { Program.Log("Media card: play check failed (" + ex.Message + ")."); } catch { } }
                });
                t.IsBackground = true;
                t.Name = "Sound Mixer play check";
                t.SetApartmentState(ApartmentState.MTA);
                t.Start();
            }
            catch { }
        }

        // Is the player playing? Looks at every session with its id, not just the one the press went to: a browser
        // that woke a sleeping tab can hand Windows a new session for it.
        static bool PlayingNow(global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession s, string id)
        {
            if (IsPlaying(s)) return true;
            try
            {
                var m = manager;
                if (m == null) return false;
                foreach (var x in m.GetSessions())
                    if (string.Equals(x.SourceAppUserModelId ?? "", id, StringComparison.Ordinal) && IsPlaying(x)) return true;
            }
            catch { }
            return false;
        }

        static void RunCommands()
        {
            while (true)
            {
                KeyValuePair<string, string> c;
                lock (commands) { if (commands.Count == 0) return; c = commands.Dequeue(); }
                foreach (var s in manager.GetSessions())
                {
                    if (!string.Equals(s.SourceAppUserModelId ?? "", c.Key, StringComparison.Ordinal)) continue;
                    if (c.Value.StartsWith("toggle:", StringComparison.Ordinal))
                    {
                        int tgen;
                        var parts = c.Value.Split(':');
                        int.TryParse(parts[1], out tgen);
                        string asked = parts.Length > 2 ? parts[2] : "";
                        // Ask for play or pause by name: browsers (YouTube Music and other web apps in Chrome or Edge)
                        // only offer Play and Pause to Windows, not the combined toggle, so a toggle alone could do
                        // nothing until their window was brought forward. The toggle stays as the fallback.
                        bool playing = false, canPlay = true, canPause = true;
                        try
                        {
                            var info = s.GetPlaybackInfo();
                            playing = info.PlaybackStatus == global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                            canPlay = info.Controls.IsPlayEnabled; canPause = info.Controls.IsPauseEnabled;
                        }
                        catch { }
                        // Go by what the press asked for, not by Windows' status: right after a press the status can
                        // still be the old one, and a quick second press would then send the first press's command again.
                        if (asked == "play") playing = false; else if (asked == "pause") playing = true;
                        bool done = playing ? (canPause && Wait(s.TryPauseAsync(), 1500)) : (canPlay && Wait(s.TryPlayAsync(), 1500));
                        if (!done) done = Wait(s.TryTogglePlayPauseAsync(), 1500);
                        if (!done)
                        {
                            Program.Log("A player didn't take " + (playing ? "pause" : "play") + ": " + c.Key);
                            if (!playing) GiveUp(c.Key, tgen);
                        }
                        else if (!playing) CheckPlayed(s, c.Key, tgen);
                        break;
                    }
                    if (c.Value.StartsWith("wake:", StringComparison.Ordinal))
                    {
                        // Says it's playing but no sound comes out: pause and play again through Windows, which
                        // nudges the page, without bringing its window forward (a play press never moves a window).
                        int wgen;
                        if (!int.TryParse(c.Value.Substring(5), out wgen) || !StillWanted(c.Key, wgen)) { Program.Log("Media card: play: " + c.Key + " was pressed again; not woken."); break; }
                        var ses = s;
                        var w = new Thread(delegate()
                        {
                            try
                            {
                                bool paused = Wait(ses.TryPauseAsync(), 1500);
                                Thread.Sleep(400);
                                if (!StillWanted(c.Key, wgen)) { Program.Log("Media card: play: nudged " + c.Key + " (pause " + (paused ? "accepted" : "refused") + "); pressed again since, so not asked to play."); return; }
                                bool again = Wait(ses.TryPlayAsync(), 1500);
                                Program.Log("Media card: play: nudged " + c.Key + " with pause (" + (paused ? "accepted" : "refused") + ") and play (" + (again ? "accepted" : "refused") + ").");
                            }
                            catch (Exception ex) { try { Program.Log("Media card: nudge failed (" + ex.Message + ")."); } catch { } }
                        });
                        w.IsBackground = true;
                        w.Name = "Sound Mixer nudge player";
                        w.SetApartmentState(ApartmentState.MTA);
                        w.Start();
                        break;
                    }
                    if (c.Value.StartsWith("shuffle:", StringComparison.Ordinal))
                    {
                        bool want = c.Value == "shuffle:on";
                        bool took = false;
                        try { took = Wait(s.TryChangeShuffleActiveAsync(want), 1500); } catch { }
                        Program.Log("Media card: shuffle " + (want ? "on" : "off") + " for " + c.Key + (took ? "." : ": the player refused."));
                        break;
                    }
                    if (c.Value.StartsWith("seek:", StringComparison.Ordinal))
                    {
                        long ticks;
                        if (long.TryParse(c.Value.Substring(5), out ticks))
                        {
                            // Windows counts from the timeline's start (nearly always zero).
                            try { var tl = s.GetTimelineProperties(); if (tl != null) ticks += tl.StartTime.Ticks; } catch { }
                            Wait(s.TryChangePlaybackPositionAsync(Math.Max(0, ticks)), 1500);
                        }
                        break;
                    }
                    bool next = c.Value == "next";
                    bool native = false;
                    try
                    {
                        var ctl = s.GetPlaybackInfo().Controls;
                        native = next ? ctl.IsNextEnabled : ctl.IsPreviousEnabled;
                    }
                    catch { }
                    if (native) { Wait(next ? s.TrySkipNextAsync() : s.TrySkipPreviousAsync(), 1500); break; }
                    var known = lastList;
                    MediaItem item = known == null ? null : known.FirstOrDefault(i => i.Id == c.Key);
                    // Off this thread: finding the page's button can take a moment.
                    try
                    {
                        var press = new Thread(delegate()
                        {
                            try { Program.Log("Media card: " + (next ? "next" : "previous") + ": " + TabJump.PressPageButton(item, next)); }
                            catch { }
                        });
                        press.IsBackground = true;
                        press.Name = "Sound Mixer page button";
                        press.SetApartmentState(ApartmentState.MTA);
                        press.Start();
                    }
                    catch { }
                    break;
                }
            }
        }

        static void Poll()
        {
            var sessions = manager.GetSessions();
            string current = "";
            try { var cur = manager.GetCurrentSession(); if (cur != null) current = cur.SourceAppUserModelId ?? ""; } catch { }
            var list = new List<MediaItem>();
            var sig = new StringBuilder();
            var seen = new HashSet<string>();
            // A browser can hold more than one session under the same id (one per tab or window, as Aloha does). Use
            // the one that's playing, so the card doesn't flip between a paused and a playing tab from look to look.
            var pick = new Dictionary<string, WMC.GlobalSystemMediaTransportControlsSession>();
            var order = new List<string>();
            foreach (var s in sessions)
            {
                string id = s.SourceAppUserModelId ?? "";
                if (id.Length == 0) continue;
                WMC.GlobalSystemMediaTransportControlsSession had;
                if (!pick.TryGetValue(id, out had)) { pick[id] = s; order.Add(id); continue; }
                if (!IsPlaying(had) && IsPlaying(s)) pick[id] = s;
            }
            int n = 0;
            foreach (var oid in order)
            {
                if (++n > 8) break;
                Beat();
                var s = pick[oid];
                string id = oid;
                if (!seen.Add(id)) continue;
                var item = new MediaItem { Id = id };
                try
                {
                    var info = s.GetPlaybackInfo();
                    if (info != null)
                    {
                        item.Playing = info.PlaybackStatus == WMC.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        var c = info.Controls;
                        if (c != null)
                        {
                            item.CanPrev = c.IsPreviousEnabled;
                            item.CanNext = c.IsNextEnabled;
                            item.CanToggle = c.IsPlayPauseToggleEnabled || c.IsPlayEnabled || c.IsPauseEnabled;
                            item.CanSeek = c.IsPlaybackPositionEnabled;
                            // Windows' own shuffle (Spotify and other apps offer it; browsers don't).
                            if (c.IsShuffleEnabled)
                            {
                                item.CanShuffle = item.ShuffleNative = true;
                                item.ShuffleOn = info.IsShuffleActive.HasValue && info.IsShuffleActive.Value;
                            }
                        }
                    }
                }
                catch { }
                WMC.GlobalSystemMediaTransportControlsSessionMediaProperties props = null;
                try { props = Wait(s.TryGetMediaPropertiesAsync(), 1500); } catch { }
                if (props != null)
                {
                    item.Title = (props.Title ?? "").Trim();
                    item.Artist = (props.Artist ?? "").Trim();
                    if (item.Artist.Length == 0) item.Artist = (props.AlbumArtist ?? "").Trim();
                }
                if (item.Title.Length == 0 && item.Artist.Length == 0) continue;   // Windows doesn't show these either
                // Where it is in the song or video, for the bar under the title.
                try
                {
                    var tl = s.GetTimelineProperties();
                    if (tl != null)
                    {
                        var len = tl.EndTime - tl.StartTime;
                        if (len > TimeSpan.Zero)
                        {
                            item.Duration = len;
                            item.Position = tl.Position - tl.StartTime;
                            item.Updated = tl.LastUpdatedTime.UtcDateTime;
                            if (item.Updated > DateTime.UtcNow) item.Updated = DateTime.UtcNow;
                        }
                    }
                }
                catch { }
                var app = MediaApps.Get(id);
                // A web app given its own slider has a Start menu shortcut named "... (own slider)"; the card just says its name.
                item.AppName = app.Name.EndsWith(" (own slider)") ? app.Name.Substring(0, app.Name.Length - 13) : app.Name;
                item.Icon = app.Icon; item.Process = app.Process;
                Likes.Apply(item, open);
                // Some pages (YouTube with a queue, say) don't tell Windows they can skip. While the playing tab is
                // the one showing in its browser window, the card can press the page's own buttons instead.
                if (open && item.CanToggle && (!item.CanPrev || !item.CanNext) && TabJump.ShowingInFront(item))
                    item.CanPrev = item.CanNext = true;

                // The picture: see ArtTrack. Read for the whole song, so one that arrives late replaces the old one, and
                // noted on each song change even while the mixer is closed.
                string key = item.Title + "|" + item.Artist;
                var thumbRef = props != null ? props.Thumbnail : null;
                string artId = id;
                var art = ArtTrack.Update(id, key, DateTime.UtcNow, open, delegate(out bool failed)
                {
                    int srcW, srcH;
                    var pic = ReadThumb(thumbRef, out srcW, out srcH);
                    failed = pic == null && thumbRef != null;
                    if (pic != null)
                    {
                        string sizeKey = artId + " " + srcW + "x" + srcH;
                        if (!loggedArt.Contains(sizeKey)) { if (loggedArt.Count > 300) loggedArt.Clear(); loggedArt.Add(sizeKey); Program.Log("Media card: " + artId + " sends its picture at " + srcW + " x " + srcH + " px."); }
                    }
                    return pic;
                });
                // A browser's small picture: the full-size one from the browser's own saved files, once found.
                if (open && art.Small != null && art.Shown == art.Small && art.Print != null)
                {
                    var big = BrowserArt.Bigger(id, key, item.Process, WebProfileOf(item), art.Small, art.Print, ArtTrack.Earlier(id, key));
                    if (big != null) art.Shown = big;
                }
                item.Thumb = art.Shown;
                if (id == current) list.Insert(0, item); else list.Add(item);
            }
            ArtTrack.Keep(seen);
            if (open) foreach (var i in list) CheckTold(i, pick[i.Id], list);
            foreach (var i in list)
                sig.Append(i.Id).Append('\u0001').Append(i.Title).Append('\u0001').Append(i.Artist).Append('\u0001')
                   .Append(i.Playing).Append(i.CanPrev).Append(i.CanNext).Append(i.CanToggle).Append(i.CanSeek).Append(i.Thumb != null ? i.Thumb.GetHashCode() : 0)
                   .Append('\u0001').Append(i.Duration.Ticks).Append('\u0001').Append(i.Updated.Ticks).Append('\u0001').Append(i.Position.Ticks)
                   .Append('\u0001').Append(i.LikeKind).Append(i.CanLike).Append(i.CanDislike).Append(i.Liked).Append(i.Disliked).Append(i.LikeLocked)
                   .Append(i.CanShuffle).Append(i.ShuffleOn).Append('\u0002');
            lastList = list;
            Post(list, sig.ToString());
        }
        static volatile List<MediaItem> lastList;

        // A browser tells Windows about one tab only: the last one that started playing. When that one is paused while
        // an earlier one still plays, Windows (and so the card) keeps showing the paused one, with buttons that only
        // reach the paused one. Asking the paused one to stop makes the browser tell Windows about the tab that's
        // playing instead. It's paused already, so nothing changes in it: it stays where it is and can be played again.
        // Only done when the browser is heard, and one of its tabs says it's making sound and is another one.
        static readonly Dictionary<string, DateTime> toldPaused = new Dictionary<string, DateTime>();
        static readonly Dictionary<string, DateTime> toldTried = new Dictionary<string, DateTime>();
        static int telling;

        static void CheckTold(MediaItem i, WMC.GlobalSystemMediaTransportControlsSession s, List<MediaItem> list)
        {
            if (!TabJump.IsBrowser(i.Process)) return;
            var now = DateTime.UtcNow;
            string key = i.Id + "|" + i.Title;
            // A web app's window belongs to the same browser: the sound can be its own.
            if (i.Playing || !HeardNow(i.Process) || list.Any(x => x.Playing && string.Equals(x.Process, i.Process, StringComparison.OrdinalIgnoreCase))) { toldPaused.Remove(key); return; }
            DateTime since, tried;
            if (!toldPaused.TryGetValue(key, out since)) { if (toldPaused.Count > 50) toldPaused.Clear(); toldPaused[key] = now; return; }
            if ((now - since).TotalMilliseconds < 1000) return;   // sound fades out a moment after a pause
            if (toldTried.TryGetValue(key, out tried) && (now - tried).TotalSeconds < 30) return;
            if (Interlocked.Exchange(ref telling, 1) == 1) return;
            if (toldTried.Count > 50) toldTried.Clear();
            toldTried[key] = now;
            var t = new Thread(delegate()
            {
                try { string said = TellPlaying(s, i.Process, i.Title, null); if (said.Length > 0) Program.Log("Media card: " + i.Id + " " + said); }
                catch (Exception ex) { try { Program.Log("Media card: couldn't look for the playing tab (" + ex.Message + ")."); } catch { } }
                finally { Interlocked.Exchange(ref telling, 0); wake.Set(); }
            });
            t.IsBackground = true;
            t.Name = "Sound Mixer find the playing tab";
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        static string TellPlaying(WMC.GlobalSystemMediaTransportControlsSession s, string process, string title, StringBuilder saw)
        {
            if (TabJump.OtherTabWithSound(process, title, saw).Length == 0) return "";
            // Looking takes a moment. Only the same media, still paused, may be asked to stop.
            var props = Wait(s.TryGetMediaPropertiesAsync(), 1500);
            if (props == null || (props.Title ?? "").Trim() != title || IsPlaying(s))
            {
                if (saw != null) saw.Append("then Windows said: " + (props == null ? "nothing" : props.Title) + (IsPlaying(s) ? ", playing" : ", paused") + "; ");
                return "";
            }
            bool took = Wait(s.TryStopAsync(), 1500);
            return "told Windows about a paused tab while another one plays; asked it for the playing one (" + (took ? "accepted" : "refused") + ").";
        }

        // Two real tabs with sound: the first plays on, the second starts later and pauses itself.
        internal static string ToldSelfCheck(string exe)
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "oyster-told-test");
            string process = System.IO.Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            const string plays = "Sample Show #213 - Second Guest", pauses = "Sample Show #158 - First Guest";
            try
            {
                Directory.CreateDirectory(dir);
                // 60 s of a quiet tone, 8 kHz mono 16-bit.
                const int rate = 8000, secs = 60;
                using (var f = new BinaryWriter(File.Create(System.IO.Path.Combine(dir, "tone.wav"))))
                {
                    int bytes = rate * secs * 2;
                    f.Write(Encoding.ASCII.GetBytes("RIFF")); f.Write(36 + bytes); f.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); f.Write(16); f.Write((short)1); f.Write((short)1);
                    f.Write(rate); f.Write(rate * 2); f.Write((short)2); f.Write((short)16); f.Write(Encoding.ASCII.GetBytes("data")); f.Write(bytes);
                    for (int n = 0; n < rate * secs; n++) f.Write((short)(3000 * Math.Sin(n * 2 * Math.PI * 440 / rate)));
                }
                Func<string, string, string, string> page = (file, title, more) =>
                {
                    string path = System.IO.Path.Combine(dir, file);
                    File.WriteAllText(path, "<!doctype html><title>" + title + " - YouTube</title><audio id=a loop autoplay src=tone.wav></audio><script>navigator.mediaSession.metadata=new MediaMetadata({title:'" + title + "',artist:'Sample Show'});" + more + "</script>");
                    return "\"" + new Uri(path).AbsoluteUri + "\"";
                };
                string one = page("plays.html", plays, ""), two = page("pauses.html", pauses, "setTimeout(function(){a.pause()},4000);");
                string common = "--user-data-dir=\"" + System.IO.Path.Combine(dir, "profile") + "\" --no-first-run --no-default-browser-check --autoplay-policy=no-user-gesture-required --disable-gpu --disable-extensions --disable-background-networking ";
                var m = Wait(WMC.GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 5000);
                if (m == null) return "Windows' media controls didn't answer, skipped";
                Func<string, WMC.GlobalSystemMediaTransportControlsSession> find = title =>
                {
                    foreach (var x in m.GetSessions())
                    {
                        try { var pr = Wait(x.TryGetMediaPropertiesAsync(), 1500); if (pr != null && (pr.Title ?? "").Trim() == title) return x; } catch { }
                    }
                    return null;
                };
                Func<string, bool, int, WMC.GlobalSystemMediaTransportControlsSession> until = (title, playing, ms) =>
                {
                    var w = Stopwatch.StartNew();
                    while (w.ElapsedMilliseconds < ms) { var x = find(title); if (x != null && IsPlaying(x) == playing) return x; Thread.Sleep(250); }
                    return null;
                };
                Process.Start(exe, common + one);
                if (until(plays, true, 45000) == null) return "the browser didn't tell Windows about its sound here, skipped (players: " +
                    string.Join(", ", m.GetSessions().Select(x => x.SourceAppUserModelId + (IsPlaying(x) ? " playing" : " paused")).ToArray()) + "; tabs: " + TabJump.TabNames(process) + ")";
                Process.Start(exe, common + "--new-window " + two);
                var told = until(pauses, false, 30000);
                if (told == null) return "FAILED: the second page's pause wasn't seen";
                Thread.Sleep(1500);
                if (find(plays) != null) return "ok (this browser tells Windows about the playing tab by itself)";
                var saw = new StringBuilder();
                string said = TellPlaying(told, process, pauses, saw);
                bool ok = until(plays, true, 6000) != null;
                return (ok ? "ok" : "FAILED") + " (" + (said.Length > 0 ? said : "didn't ask") + " Saw: " + saw + "after: " + string.Join(", ", m.GetSessions().Select(x => x.SourceAppUserModelId + (IsPlaying(x) ? " playing" : " paused")).ToArray()) + ")";
            }
            catch (Exception ex) { return "FAILED: " + ex.Message; }
            finally
            {
                foreach (var p in Process.GetProcessesByName(process))
                    try { if (Procs.CommandLine((uint)p.Id).IndexOf(dir, StringComparison.OrdinalIgnoreCase) >= 0) p.Kill(); } catch { }
                Thread.Sleep(1500);
                try { Directory.Delete(dir, true); } catch { }
            }
        }
        static string WebProfileOf(MediaItem i) { try { return WebApps.ProfileFor(i); } catch { return ""; } }

        static bool IsPlaying(WMC.GlobalSystemMediaTransportControlsSession s)
        {
            try { var info = s.GetPlaybackInfo(); return info != null && info.PlaybackStatus == WMC.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
            catch { return false; }
        }

        static readonly HashSet<string> loggedArt = new HashSet<string>();

        static ImageSource ReadThumb(global::Windows.Storage.Streams.IRandomAccessStreamReference reference, out int srcW, out int srcH)
        {
            srcW = srcH = 0;
            if (reference == null) return null;
            global::Windows.Storage.Streams.IRandomAccessStreamWithContentType stream = null;
            global::Windows.Storage.Streams.DataReader reader = null;
            try
            {
                stream = Wait(reference.OpenReadAsync(), 2000);
                if (stream == null) return null;
                ulong size = stream.Size;
                if (size == 0 || size > 8 * 1024 * 1024) return null;
                reader = new global::Windows.Storage.Streams.DataReader(stream.GetInputStreamAt(0));
                uint got = Wait<uint>(reader.LoadAsync((uint)size), 2000);
                if (got == 0) return null;
                var bytes = new byte[got];
                reader.ReadBytes(bytes);
                // Kept at the picture's full size up to what the widest card needs on a 4K screen at 200%; never
                // made bigger here (the card scales it smoothly as it draws).
                int px = 1200;
                try
                {
                    var dec = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (dec.Frames.Count > 0 && dec.Frames[0].PixelWidth > 0) { srcW = dec.Frames[0].PixelWidth; srcH = dec.Frames[0].PixelHeight; px = Math.Min(1200, srcW); }
                }
                catch { }
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                img.DecodePixelWidth = px;
                img.StreamSource = new MemoryStream(bytes);
                img.EndInit();
                img.Freeze();
                return img;
            }
            catch { return null; }
            finally
            {
                try { if (reader != null) ((IDisposable)reader).Dispose(); } catch { }
                try { if (stream != null) ((IDisposable)stream).Dispose(); } catch { }
            }
        }
        // For the self-test: asks Windows for its players once, on a thread of its own, with a time limit.
        public static string Probe()
        {
            string result = "no answer within 8 s";
            var t = new Thread(delegate()
            {
                try
                {
                    var m = Wait(WMC.GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 5000);
                    result = m == null ? "Windows' media controls didn't answer" : "Windows' media controls answered, " + m.GetSessions().Count + " players";
                }
                catch (Exception ex) { result = "error: " + ex.Message; }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            t.Join(8000);
            return result;
        }
#else
        static void Run() { }
        internal static string ToldSelfCheck(string exe) { return "built without Windows' media controls, skipped"; }
        public static string Probe() { return "built without Windows' media controls"; }
#endif
    }

    // ---- links to a web app open in its own window
    //
    // Max (2026-12-12): with YouTube Music given its own slider, a YouTube Music link from another app opened in a
    // normal Edge window, so the song played through Edge's slider and there were two YouTube Music windows. A web
    // app with its own slider runs in a separate copy of the browser, and links from other apps go to the main one.
    // Now, when another app opens a link and the browser comes forward with a new tab (or window) at the address of
    // a web app that has its own slider, the link is opened in that web app's window instead, the new tab is closed,
    // and the web app's older window (if it had one open) is closed too, so there's one window, playing the link.
    // Only a tab that has just appeared this way counts: going back to a tab you opened yourself is left alone.
    static class LinkCatcher
    {
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        delegate bool EnumWin(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWin f, IntPtr p);

        const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;
        static WinEventProc proc;
        static IntPtr hook = IntPtr.Zero;
        static IntPtr lastFront = IntPtr.Zero;
        static bool lastWasBrowser;
        // Each main-browser window seen, with its address as it was when it last went to the back.
        static readonly Dictionary<IntPtr, string> left = new Dictionary<IntPtr, string>();
        static readonly HashSet<IntPtr> known = new HashSet<IntPtr>();
        static readonly Queue<Action> work = new Queue<Action>();
        static Thread worker;
        static readonly uint selfPid = (uint)Process.GetCurrentProcess().Id;
        // WebAppLinks in settings.ini (the toolkit's "Open links in their web app" switch).
        public static volatile bool Enabled = true;

        public static void Start()
        {
            if (hook != IntPtr.Zero) return;
            proc = OnForeground;
            hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, proc, 0, 0, WINEVENT_OUTOFCONTEXT);
            foreach (var w in MainBrowserWindows()) known.Add(w);
            bool signIn = JustSignedIn();
            if (!signIn) foreach (var w in BrowserWindows()) seen.Add(w);
            else
            {
                // Web apps set to open at sign-in can be up before Sound Mixer is, or open behind other windows.
                var t = new Thread(delegate()
                {
                    for (int i = 0; i < 30; i++)
                    {
                        foreach (var w in BrowserWindows())
                        {
                            var opened = w;
                            lock (seen) if (!seen.Add(w)) continue;
                            Queue(delegate { Original(opened); });
                        }
                        Thread.Sleep(2000);
                    }
                }) { IsBackground = true, Name = "Sound Mixer sign-in" };
                t.Start();
            }
        }

        // Is this Sound Mixer's first start since you signed in to Windows, within 5 minutes of it? Only the first:
        // after a restart (an update, say) an open window may be one you're listening to.
        static bool JustSignedIn()
        {
            try
            {
                if (WebApps.All().Count == 0) return false;
                int session = Process.GetCurrentProcess().SessionId;
                foreach (var p in Process.GetProcessesByName("sihost"))   // Windows starts it at sign-in
                    using (p)
                    {
                        if (p.SessionId != session) continue;
                        long born = Procs.Started((uint)p.Id);
                        if (born == 0) return false;
                        string mark = Path.Combine(WebApps.Root, "signin.txt"), now = p.Id + " " + born;
                        if (File.Exists(mark) && File.ReadAllText(mark) == now) return false;
                        File.WriteAllText(mark, now);
                        return DateTime.UtcNow - DateTime.FromFileTimeUtc(born) < TimeSpan.FromMinutes(5);
                    }
            }
            catch (Exception ex) { Program.Log("Web apps: " + ex.Message); }
            return false;
        }

        public static void Stop()
        {
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
            hook = IntPtr.Zero;
        }

        static bool IsChromium(IntPtr h)
        {
            var sb = new StringBuilder(64);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString() == "Chrome_WidgetWin_1";
        }

        // A window of a browser's main copy (not a web app's own copy, not Sound Mixer's test copies).
        static bool IsMainBrowser(IntPtr h, out string browser)
        {
            browser = "";
            if (h == IntPtr.Zero || !IsChromium(h)) return false;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            string path = Procs.ImagePath(pid);
            if (!WebApps.IsBrowser(path)) return false;
            string cl = Procs.CommandLine(pid);
            if (cl.IndexOf(WebApps.Root, StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (cl.IndexOf("--app=", StringComparison.OrdinalIgnoreCase) >= 0 || cl.IndexOf("--app-id=", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            browser = path;
            return true;
        }

        static List<IntPtr> MainBrowserWindows()
        {
            var list = new List<IntPtr>();
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr p)
                {
                    string b;
                    if (IsWindowVisible(h) && IsChromium(h) && IsMainBrowser(h, out b)) list.Add(h);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return list;
        }

        static void OnForeground(IntPtr hk, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
        {
            try
            {
                if (hwnd == IntPtr.Zero || obj != 0) return;
                IntPtr was = lastFront;
                bool wasBrowser = lastWasBrowser;
                string browser;
                bool isBrowser = IsMainBrowser(hwnd, out browser);
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                lastFront = hwnd;
                lastWasBrowser = isBrowser;
                if (pid != selfPid && IsChromium(hwnd))
                {
                    bool first;
                    lock (seen)
                    {
                        seen.RemoveWhere(w => !IsWindow(w));   // Windows hands a closed window's number out again
                        first = seen.Add(hwnd);
                    }
                    if (first && WebApps.All().Count > 0) { var opened = hwnd; Queue(delegate { Original(opened); }); }
                }
                if (!Enabled || WebApps.All().Count == 0) return;   // switched off, or no web app has a slider of its own
                // A browser window went to the back: remember what it was showing.
                if (wasBrowser && was != hwnd) { var w0 = was; Queue(delegate { string a = TabJump.AddressOf(w0); lock (left) left[w0] = a; }); }
                // A browser came forward from another app (not from another browser window, and not from Sound Mixer).
                if (!isBrowser || wasBrowser || pid == selfPid) return;
                bool fresh = !known.Contains(hwnd);
                foreach (var w in MainBrowserWindows()) known.Add(w);
                known.Add(hwnd);
                var target = hwnd;
                string exe = browser;
                Queue(delegate { Check(target, exe, fresh); });
            }
            catch { }
        }

        // ---- the original of a web app that has its own slider
        //
        // Max (2026-12-28): his YouTube Music had a copy of its own but no slider, because he opened it from its
        // taskbar button. Edge installs web apps like Store apps, and Windows owns their Start menu entry and pin, so
        // those can't be pointed at the copy: they open the original, in the browser, on the browser's slider. (The
        // browser's own "open in app" does the same for every web app.) So when the original's window opens, the
        // copy's window takes its place. Only a window that has just opened counts: one that was open already may be
        // playing, and is left alone, and so are the further windows it opens.
        static readonly HashSet<IntPtr> seen = new HashSet<IntPtr>();
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

        // Every browser window on screen that isn't in a web app's own copy.
        static List<IntPtr> BrowserWindows()
        {
            var list = new List<IntPtr>();
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr p)
                {
                    if (IsWindowVisible(h) && IsChromium(h) && !InCopy(h)) list.Add(h);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return list;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        static string Title(IntPtr h) { var sb = new StringBuilder(256); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }

        // In a web app's own copy, or not a browser's window at all.
        static bool InCopy(IntPtr h)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            return !WebApps.IsBrowser(Procs.ImagePath(pid)) || Procs.CommandLine(pid).IndexOf(WebApps.Root, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // On the worker: a window that just opened. True when the web app's own window took its place.
        internal static bool Original(IntPtr window)
        {
            if (InCopy(window)) return false;
            string id = "";
            for (int i = 0; i < 20 && id.Length == 0; i++)   // the browser names a window as it opens, or a moment later
            {
                if (i > 0) Thread.Sleep(50);
                id = Shortcut.WindowAumid(window);
            }
            var app = WebApps.ForOriginal(id, true);
            if (app == null) return false;
            if (BrowserWindows().Any(w => w != window && Shortcut.WindowAumid(w).Equals(id, StringComparison.OrdinalIgnoreCase))) return false;
            var open = WebApps.Windows(app);
            bool started = open.Count == 0;
            if (started)
            {
                // Closed a moment ago, the copy can still be shutting down (it takes about a quarter of a second). A start
                // made then is handed to it and lost, or now and then hangs with it, so let it finish first. Measured in
                // CI on 2026-12-28: 12 of 480 starts lost without waiting, none of 480 with it.
                var quit = Stopwatch.StartNew();
                while (WebApps.Running(app) && WebApps.Windows(app).Count == 0 && quit.ElapsedMilliseconds < 5000) Thread.Sleep(50);
                open = WebApps.Windows(app);
                started = open.Count == 0;
                if (started) WebApps.Launch(app);
            }
            var t = Stopwatch.StartNew();
            bool again = false;
            while (open.Count == 0 && t.ElapsedMilliseconds < 15000)
            {
                Thread.Sleep(100);
                open = WebApps.Windows(app);
                // Gone again without a window: the start was lost after all, so once more.
                if (open.Count == 0 && !again && t.ElapsedMilliseconds > 2000 && !WebApps.Running(app)) { again = true; WebApps.Launch(app); }
            }
            if (open.Count == 0) { Program.Log(app.Name + ": its own window didn't open, so the one in " + app.BrowserName + " stays."); return false; }
            PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE
            TabJump.BringToFront(open[0]);
            Program.Log(app.Name + " was opened in " + app.BrowserName + "; its own window " + (started ? "opened" : "came forward") + " instead, so it has its own slider.");
            return true;
        }

        // Self-test, with a real browser: a "main" copy opens the original's window; the web app's own window must take
        // its place, the same one must come forward the next time, and a second window of an open original stays.
        internal static string OriginalCheck(string exe)
        {
            var fails = new List<string>();
            const string yt = "cinhimbnkkaeohfgghhklpknlkffjgod";
            if (!WebApps.IsCrx("Chrome._crx_cinhimbnkkghhklpknlkffjgod", yt) || !WebApps.IsCrx("MSEdge._crx_" + yt + ".Profile1", yt)
                || WebApps.IsCrx("Chrome._crx_pjibgclleladliembfgfagdaldikeohf", yt) || WebApps.IsCrx("Chrome", yt)) fails.Add("app ids read wrong");
            var a = new WebApps.App { Id = "selftest-original", Name = "Original Test", Browser = exe, AppId = "x" };
            // The "main" browser runs outside the web apps' folder, as a real one does.
            string main = Path.Combine(Path.GetTempPath(), "oyster-original-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Func<List<IntPtr>> mains = delegate
            {
                var l = new List<IntPtr>();
                foreach (var w in BrowserWindows())
                {
                    uint pid; GetWindowThreadProcessId(w, out pid);
                    if (Procs.CommandLine(pid).IndexOf(main, StringComparison.OrdinalIgnoreCase) >= 0 && Title(w).StartsWith("Original Test") && Shortcut.WindowAumid(w).Length > 0) l.Add(w);
                }
                return l;
            };
            Func<int, bool> wait = delegate(int n)
            {
                for (int i = 0; i < 150; i++) { if (mains().Count == n) return true; Thread.Sleep(100); }
                return false;
            };
            Func<string> state = delegate
            {
                int n = 0;
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                    try { string cl = Procs.CommandLine((uint)p.Id); if (cl.IndexOf(main, StringComparison.OrdinalIgnoreCase) >= 0 && cl.IndexOf("--type=", StringComparison.OrdinalIgnoreCase) < 0) n++; } catch { }
                return " (main browser " + (n > 0 ? "running" : "not running") + ", " + mains().Count + " of its windows)";
            };
            Action openMain = delegate
            {
                Process.Start(new ProcessStartInfo(exe, "--user-data-dir=\"" + main + "\" --app=\"" + a.Url + "\" --no-first-run --no-default-browser-check") { UseShellExecute = false });
            };
            try
            {
                Directory.CreateDirectory(a.Profile);
                string page = Path.Combine(a.Folder, "page.html");
                File.WriteAllText(page, "<!doctype html><title>Original Test</title><p>Sound Mixer self-test");
                a.Url = new Uri(page).AbsoluteUri;
                // The main browser has a window of its own throughout, as it does on a real PC. Without one it shuts down
                // each time the original closes, and a request to open it again in that moment is lost (CI, 2026-12-28).
                Process.Start(new ProcessStartInfo(exe, "--user-data-dir=\"" + main + "\" --no-first-run --no-default-browser-check about:blank") { UseShellExecute = false });
                bool up = false;
                for (int i = 0; i < 150 && !up; i++)
                {
                    Thread.Sleep(100);
                    up = BrowserWindows().Any(delegate(IntPtr w) { uint pid; GetWindowThreadProcessId(w, out pid); return Title(w).Length > 0 && Procs.CommandLine(pid).IndexOf(main, StringComparison.OrdinalIgnoreCase) >= 0; });
                }
                if (!up) return "FAILED: the main browser didn't open";
                openMain();
                if (!wait(1)) return "FAILED: the original's window didn't open" + state();
                var first = mains()[0];
                string id = Shortcut.WindowAumid(first);
                string ini = "Name=" + a.Name + "\r\nUrl=" + a.Url + "\r\nBrowser=" + exe + "\r\nAppId=x\r\nLink0=C:\\none.lnk>C:\\none.exe>>";
                File.WriteAllText(Path.Combine(a.Folder, "app.ini"), ini + "Some.Other.App>\r\n");
                WebApps.Reset();
                if (Original(first)) fails.Add("another app's window was replaced");
                File.WriteAllText(Path.Combine(a.Folder, "app.ini"), ini + id + ">\r\n");
                WebApps.Reset();
                if (!Original(first)) fails.Add("its own window didn't take the original's place");
                if (!wait(0)) fails.Add("the original stayed open");
                if (WebApps.Windows(a).Count != 1) fails.Add("own windows: " + WebApps.Windows(a).Count);
                for (int round = 2; round <= 5 && fails.Count == 0; round++)
                {
                    openMain();
                    if (!wait(1)) { fails.Add("time " + round + ": the original didn't open again" + state()); break; }
                    if (!Original(mains()[0])) fails.Add("time " + round + ": not replaced");
                    if (!wait(0)) fails.Add("time " + round + ": the original stayed open" + state());
                    if (WebApps.Windows(a).Count != 1) fails.Add("time " + round + ": own windows: " + WebApps.Windows(a).Count);
                }
                // Its own window closed, and the app opened again at once: the copy may still be shutting down and lose the
                // request. Its own window must come all the same.
                for (int round = 1; round <= 3 && fails.Count == 0; round++)
                {
                    openMain();
                    if (!wait(1)) { fails.Add("after closing " + round + ": the original didn't open" + state()); break; }
                    var original = mains()[0];
                    foreach (var w in WebApps.Windows(a)) PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero);
                    for (int i = 0; i < 500 && WebApps.Windows(a).Count > 0; i++) Thread.Sleep(10);
                    bool quitting = WebApps.Running(a);
                    if (!Original(original)) fails.Add("after closing " + round + ": its own window didn't come back (the copy was " + (quitting ? "still shutting down" : "gone") + ")");
                    if (!wait(0)) fails.Add("after closing " + round + ": the original stayed open" + state());
                }
                openMain(); wait(1); openMain();
                if (!wait(2)) fails.Add("two originals didn't open");
                else if (Original(mains()[0]) || mains().Count != 2) fails.Add("an original that was already open lost a window");
            }
            catch (Exception ex) { fails.Add("error: " + ex.Message); }
            finally
            {
                WebApps.Stop(a, 10000);
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                    try { if (Procs.CommandLine((uint)p.Id).IndexOf(main, StringComparison.OrdinalIgnoreCase) >= 0) p.Kill(); } catch { }
                Thread.Sleep(1500);
                try { Directory.Delete(a.Folder, true); } catch { }
                try { Directory.Delete(main, true); } catch { }
                WebApps.Reset();
            }
            return fails.Count == 0 ? "ok" : "FAILED: " + string.Join("; ", fails.ToArray());
        }

        static void Queue(Action a)
        {
            lock (work)
            {
                work.Enqueue(a);
                if (work.Count > 100) work.Dequeue();
                if (worker == null)
                {
                    worker = new Thread(delegate()
                    {
                        while (true)
                        {
                            Action next;
                            lock (work)
                            {
                                while (work.Count == 0) Monitor.Wait(work);
                                next = work.Dequeue();
                            }
                            try { next(); } catch { }
                        }
                    }) { IsBackground = true, Name = "Sound Mixer links" };
                    worker.SetApartmentState(ApartmentState.MTA);
                    worker.Start();
                }
                Monitor.PulseAll(work);
            }
        }

        public static string Host(string address)
        {
            string a = (address ?? "").Trim().ToLowerInvariant();
            int s = a.IndexOf("://", StringComparison.Ordinal);
            if (s >= 0) a = a.Substring(s + 3);
            int e = a.IndexOfAny(new[] { '/', '?', '#', ' ' });
            if (e >= 0) a = a.Substring(0, e);
            int colon = a.IndexOf(':');
            if (colon >= 0) a = a.Substring(0, colon);
            if (a.StartsWith("www.")) a = a.Substring(4);
            return a;
        }

        // The web app with its own slider that an address belongs to (same browser, same site), or null.
        public static WebApps.App AppFor(string address, string browser)
        {
            string host = Host(address);
            if (host.Length == 0) return null;
            foreach (var a in WebApps.All())
            {
                if (!string.Equals(Path.GetFileName(a.Browser), Path.GetFileName(browser), StringComparison.OrdinalIgnoreCase)) continue;
                if (Host(a.Url) == host) return a;
            }
            return null;
        }

        // On the worker: watch the window that just came forward for up to 3 s. A link from another app shows its
        // address there within a moment. It only counts if the window is new or shows something other than it did
        // when it last went to the back (a new tab on another site).
        static void Check(IntPtr window, string browser, bool fresh)
        {
            string before;
            lock (left) left.TryGetValue(window, out before);
            if (before == null && !fresh) return;   // a window seen before Sound Mixer looked at it: unknown, left alone
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < 3000)
            {
                if (GetForegroundWindow() != window) return;
                string now = TabJump.AddressOf(window);
                // By site, not by address: a web app's own page changes its address as it plays (YouTube Music does
                // with each song), and going back to it must not count as a new link.
                if (now.Length > 0 && (fresh || Host(now) != Host(before)))
                {
                    var app = AppFor(now, browser);
                    if (app != null) { Move(window, now, app); return; }
                    if (now.IndexOf("://", StringComparison.Ordinal) > 0 || now.Contains(".")) { if (t.ElapsedMilliseconds > 800) return; }
                }
                Thread.Sleep(250);
            }
        }

        static void Move(IntPtr window, string address, WebApps.App app)
        {
            string url = address.IndexOf("://", StringComparison.Ordinal) > 0 ? address : "https://" + address;
            var older = WebApps.Windows(app);
            try { Process.Start(new ProcessStartInfo(app.Browser, "--user-data-dir=\"" + app.Profile + "\" --app=\"" + url.Replace("\"", "%22") + "\" --no-first-run --no-default-browser-check") { UseShellExecute = false }); }
            catch (Exception ex) { Program.Log("Links: couldn't open " + app.Name + " for a link: " + ex.Message); return; }
            // Close the tab the link opened in (Ctrl+W), while it's still the one in front showing that address.
            string closed = "left open (it was no longer in front)";
            if (GetForegroundWindow() == window && AppFor(TabJump.AddressOf(window), app.Browser) == app)
            {
                keybd_event(0x11, 0, 0, UIntPtr.Zero); keybd_event(0x57, 0, 0, UIntPtr.Zero);
                keybd_event(0x57, 0, 2, UIntPtr.Zero); keybd_event(0x11, 0, 2, UIntPtr.Zero);
                closed = "closed";
            }
            // Once the web app's new window is up, its older ones close, so there's one window playing the link.
            int gone = 0;
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < 8000)
            {
                Thread.Sleep(300);
                var now = WebApps.Windows(app);
                if (now.Any(w => !older.Contains(w)))
                {
                    foreach (var w in older) { PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); gone++; }   // WM_CLOSE
                    break;
                }
            }
            Program.Log("Links: a link to " + Host(address) + " opened in " + app.Name + "'s own window; the browser tab was " + closed + (gone > 0 ? ", and " + gone + " older " + app.Name + " window" + (gone > 1 ? "s were" : " was") + " closed." : "."));
        }
    }

    // ---- which picture the media card shows for the song or video playing now
    //
    // Max (2026-12-23): the card showed an Edge YouTube video's title over the last video's picture. A browser names
    // the new video before it has fetched its picture, and Windows keeps handing over the old one until then. Up to
    // 1.76 Sound Mixer held back a picture that matched the last song's for 4 s, then took it as the real one and
    // never read it again for that song, so a new picture that came later never showed. And it read pictures only
    // while the mixer was open, so a video played while it was closed wasn't known as "the last one" at all.
    // Now:
    //  - the picture is read again for the whole song (every second at first, then every few seconds), so the card
    //    always follows what the player hands Windows, and a late picture replaces the old one;
    //  - a picture seen with any of the player's last few songs isn't shown for the first 4 s of another song (songs
    //    from one album really do share a picture, so after that it's shown, and still replaced if a new one comes);
    //  - each song's picture is noted even while the mixer is closed (a small read per song, then now and then).
    // An unchanged picture keeps the same image, so the card doesn't redraw.
    static class ArtTrack
    {
        internal class Art
        {
            public string Key = "";
            public DateTime First, NextRead;
            public ImageSource Small, Shown;      // the picture Windows hands over, and what the card shows (maybe a bigger copy)
            public BrowserArt.Prints Print;       // the fingerprint of Small
            public bool Logged;
        }

        internal delegate ImageSource Reader(out bool failed);

        public static readonly TimeSpan Hold = TimeSpan.FromSeconds(4);
        static readonly object gate = new object();
        static readonly Dictionary<string, Art> arts = new Dictionary<string, Art>();
        static readonly Dictionary<string, List<Tuple<string, BrowserArt.Prints>>> earlier = new Dictionary<string, List<Tuple<string, BrowserArt.Prints>>>();

        // The player's picture for this song, read again when it's due. read gives the picture now (null when the
        // player has none) and says when it couldn't be read this time (then the last one stays).
        internal static Art Update(string id, string key, DateTime now, bool open, Reader read)
        {
            Art a;
            lock (gate)
            {
                if (!arts.TryGetValue(id, out a) || a.Key != key)
                {
                    // A song that lasted only a moment is usually the page filling in its title and artist one by one.
                    if (a != null && a.Print != null && now - a.First >= TimeSpan.FromSeconds(1.5)) Remember(id, a.Key, a.Print);
                    a = new Art { Key = key, First = now, NextRead = now };
                    arts[id] = a;
                }
                if (now < a.NextRead) return a;
            }
            bool failed;
            var pic = read(out failed);
            lock (gate)
            {
                var age = now - a.First;
                a.NextRead = now + (age < TimeSpan.FromSeconds(20) ? TimeSpan.FromSeconds(open ? 1 : 3) : TimeSpan.FromSeconds(open ? 5 : 30));
                if (failed) return a;
                if (pic == null) { a.Small = a.Shown = null; a.Print = null; return a; }
                var bs = pic as BitmapSource;
                var print = bs != null ? BrowserArt.Print(bs) : null;
                if (print == null) { if (a.Small == null) a.Small = a.Shown = pic; return a; }
                if (age < Hold && SeenBefore(id, key, print))
                {
                    if (!a.Logged) Program.Log("Media card: " + id + " still sends an earlier song's picture; waiting for the new one.");
                    a.Logged = true;
                    a.Small = a.Shown = null; a.Print = null;
                    return a;
                }
                if (a.Print != null && BrowserArt.Differ(a.Print, print) < 3) return a;
                if (a.Print != null || a.Logged) Program.Log("Media card: " + id + " sent " + (a.Logged ? "its" : "a new") + " picture " + (int)age.TotalSeconds + " s into the song; showing it.");
                a.Small = a.Shown = pic; a.Print = print;
                return a;
            }
        }

        static void Remember(string id, string key, BrowserArt.Prints print)
        {
            List<Tuple<string, BrowserArt.Prints>> list;
            if (!earlier.TryGetValue(id, out list)) earlier[id] = list = new List<Tuple<string, BrowserArt.Prints>>();
            list.RemoveAll(e => e.Item1 == key);
            list.Insert(0, Tuple.Create(key, print));
            if (list.Count > 6) list.RemoveAt(list.Count - 1);
        }

        static bool SeenBefore(string id, string key, BrowserArt.Prints print)
        {
            List<Tuple<string, BrowserArt.Prints>> list;
            if (!earlier.TryGetValue(id, out list)) return false;
            foreach (var e in list) if (e.Item1 != key && BrowserArt.Differ(e.Item2, print) < 3) return true;
            return false;
        }

        // The pictures of the player's earlier songs, so a bigger copy of one of them is never taken for this song's.
        public static List<BrowserArt.Prints> Earlier(string id, string key)
        {
            lock (gate)
            {
                List<Tuple<string, BrowserArt.Prints>> list;
                if (!earlier.TryGetValue(id, out list)) return new List<BrowserArt.Prints>();
                return list.Where(e => e.Item1 != key).Select(e => e.Item2).ToList();
            }
        }

        // Forgets players that are gone.
        public static void Keep(ICollection<string> ids)
        {
            lock (gate)
            {
                foreach (var old in arts.Keys.ToList()) if (!ids.Contains(old) && !old.StartsWith("selftest:")) arts.Remove(old);
                foreach (var old in earlier.Keys.ToList()) if (!ids.Contains(old) && !old.StartsWith("selftest:")) earlier.Remove(old);
            }
        }

        // Self-test: a browser that names a new video while still sending the last video's picture, then sends the
        // new one late, after the 4 s hold (as Edge did on Max's PC). The card must never show the old picture for
        // the new video while it's held, must show the new picture as soon as it comes, and must keep the same image
        // while the picture doesn't change.
        internal static string SelfCheck()
        {
            string id = "selftest:" + Guid.NewGuid().ToString("N");
            try
            {
                Func<Color, Color, BitmapSource> art = delegate(Color c1, Color c2)
                {
                    var wb = new WriteableBitmap(160, 90, 96, 96, PixelFormats.Bgra32, null);
                    var px = new byte[160 * 90 * 4];
                    for (int y = 0; y < 90; y++)
                        for (int x = 0; x < 160; x++)
                        {
                            var c = (x / 20 + y / 15) % 2 == 0 ? c1 : c2;
                            int i = (y * 160 + x) * 4;
                            px[i] = c.B; px[i + 1] = c.G; px[i + 2] = c.R; px[i + 3] = 255;
                        }
                    wb.WritePixels(new Int32Rect(0, 0, 160, 90), px, 160 * 4, 0);
                    wb.Freeze();
                    return wb;
                };
                var picA = art(Colors.OrangeRed, Colors.Navy);
                var picB = art(Colors.LimeGreen, Colors.White);
                ImageSource sending = picA;
                Reader read = delegate(out bool failed)
                {
                    failed = false;
                    if (sending == null) return null;
                    // A fresh copy each time, as Windows hands over.
                    var copy = new WriteableBitmap((BitmapSource)sending); copy.Freeze(); return copy;
                };
                var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
                Func<double, string, ImageSource> at = (sec, key) => Update(id, key, t0.AddSeconds(sec), true, read).Shown;
                Func<ImageSource, BitmapSource, bool> looks = (shown, want) =>
                    shown is BitmapSource && BrowserArt.Differ(BrowserArt.Print((BitmapSource)shown), BrowserArt.Print(want)) < 3;

                // Video A plays for a while, with its picture.
                var first = at(0, "A|ch");
                if (!looks(first, picA)) return "FAILED: the first video's picture didn't show";
                if (at(1, "A|ch") != first || at(30, "A|ch") != first) return "FAILED: an unchanged picture was swapped for a new image (the card would redraw)";
                // Video B starts; the browser still sends A's picture for 6 s.
                for (double sec = 40; sec < 44; sec += 0.5)
                    if (at(sec, "B|ch") != null) return "FAILED: the last video's picture showed for the new one " + (sec - 40) + " s in";
                // Past the hold the same picture is taken as real (one album's songs share a picture)...
                var held = at(44.5, "B|ch");
                if (!looks(held, picA)) return "FAILED: after the hold, the shared picture didn't show";
                // ...and the new picture, when it comes, replaces it within a read or two.
                sending = picB;
                var late = at(46, "B|ch");
                if (!looks(late, picB)) return "FAILED: the new picture that came late didn't replace the old one";
                // Video C, much later, with A's picture again: A is still known as an earlier one.
                sending = picA;
                if (at(200, "C|ch") != null) return "FAILED: a picture from two videos back showed for the new one";
                // The player hands over no picture: none shows.
                sending = null;
                if (at(206, "C|ch") != null) return "FAILED: a picture showed while the player had none";
                return "ok";
            }
            catch (Exception ex) { return "FAILED: " + ex.Message; }
            finally { lock (gate) { arts.Remove(id); earlier.Remove(id); } }
        }
    }

    // ---- the full-size picture, from the browser's own saved copy
    //
    // Max (2026-12-12): "why is this background art still so low resolution? is there a workaround?" Chrome and Edge
    // only hand Windows a picture of about 150 px (and 84 px tall for a video), whatever the page has. But the page
    // itself usually shows the same picture much bigger (YouTube Music's player, YouTube's video page), and the browser
    // keeps what it downloaded in its cache on disk. So, for a small picture from a browser, Sound Mixer looks through
    // the files that browser saved in the last few minutes for an image that looks the same, only bigger, and uses
    // that. Nothing goes online: it only reads files already on the PC, and keeps nothing.
    static class BrowserArt
    {
        static readonly object gate = new object();
        static readonly Queue<Job> jobs = new Queue<Job>();
        static readonly Dictionary<string, Tuple<ImageSource, Prints>> found = new Dictionary<string, Tuple<ImageSource, Prints>>();
        static readonly Dictionary<string, int> tries = new Dictionary<string, int>();
        static readonly Dictionary<string, DateTime> due = new Dictionary<string, DateTime>();
        static Thread worker;
        public static Action Ready;   // a bigger picture was found: look at the players again

        class Job { public string Key = "", Process = "", WebProfile = ""; public BitmapSource Small; public List<Prints> Others = new List<Prints>(); }
        static readonly Dictionary<string, Prints> askedFor = new Dictionary<string, Prints>();

        // On the media thread, with the small picture: a bigger one if it's been found, else null (and a look is
        // asked for, at most three times per song: now, and twice more as the page may load its picture later).
        public static ImageSource Bigger(string id, string songKey, string process, string webProfile, ImageSource small, Prints smallPrint, List<Prints> others)
        {
            var bs = small as BitmapSource;
            if (bs == null || Math.Min(bs.PixelWidth, bs.PixelHeight) >= 300) return null;
            if (!WebApps.IsBrowser(process + ".exe")) return null;
            string key = id + "|" + songKey;
            lock (gate)
            {
                // A full picture is only used while the small one Windows has is still the one it was matched to.
                Tuple<ImageSource, Prints> hit;
                if (found.TryGetValue(key, out hit))
                {
                    if (Differ(smallPrint, hit.Item2) < 10) return hit.Item1;
                    found.Remove(key); tries.Remove(key); due.Remove(key);
                    Program.Log("Media card: the small picture changed after the full one was found; looking again.");
                }
                // A new small picture for the same song (the page sent its own late) gets looks of its own.
                Prints was;
                if (askedFor.TryGetValue(key, out was) && Differ(was, smallPrint) >= 3) { tries.Remove(key); due.Remove(key); }
                int n; tries.TryGetValue(key, out n);
                DateTime when; due.TryGetValue(key, out when);
                if (n >= 3 || DateTime.UtcNow < when) return null;
                tries[key] = n + 1;
                askedFor[key] = smallPrint;
                due[key] = DateTime.UtcNow.AddSeconds(n == 0 ? 4 : 10);
                if (tries.Count > 300) { tries.Clear(); due.Clear(); askedFor.Clear(); }
                jobs.Enqueue(new Job { Key = key, Process = process.ToLowerInvariant(), WebProfile = webProfile ?? "", Small = bs, Others = others ?? new List<Prints>() });
                if (worker == null)
                {
                    worker = new Thread(Work) { IsBackground = true, Name = "Sound Mixer art", Priority = ThreadPriority.BelowNormal };
                    worker.Start();
                }
                Monitor.PulseAll(gate);
            }
            return null;
        }

        static void Work()
        {
            while (true)
            {
                Job job;
                lock (gate)
                {
                    while (jobs.Count == 0) Monitor.Wait(gate);
                    job = jobs.Dequeue();
                }
                ImageSource big = null;
                string how = "";
                Prints small = null;
                try { small = Print(job.Small); big = Search(job, out how); } catch (Exception ex) { how = "error " + ex.Message; }
                if (big == null || small == null) continue;
                lock (gate)
                {
                    if (found.Count > 40) found.Clear();
                    found[job.Key] = Tuple.Create(big, small);
                }
                Program.Log("Media card: found the full picture (" + how + ") in the browser's saved files for " + job.Key.Split('|')[0] + ".");
                var r = Ready;
                if (r != null) try { r(); } catch { }
            }
        }

        // The cache folders the player's browser keeps: its profiles' (Default, Profile 1, ...), and a web app's own copy.
        static List<string> Folders(Job job)
        {
            var list = new List<string>();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Action<string> profiles = delegate(string userData)
            {
                try
                {
                    if (!Directory.Exists(userData)) return;
                    foreach (var prof in Directory.GetDirectories(userData))
                    {
                        string c = Path.Combine(prof, "Cache", "Cache_Data");
                        if (Directory.Exists(c)) list.Add(c);
                    }
                }
                catch { }
            };
            if (job.WebProfile.Length > 0) profiles(job.WebProfile);
            if (job.Process == "msedge") profiles(Path.Combine(local, @"Microsoft\Edge\User Data"));
            else if (job.Process == "chrome") profiles(Path.Combine(local, @"Google\Chrome\User Data"));
            else if (job.Process == "brave") profiles(Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data"));
            // Web apps given their own slider run in a copy of the browser of their own.
            try
            {
                if (job.WebProfile.Length == 0 && Directory.Exists(WebApps.Root))
                    foreach (var a in WebApps.All())
                        if (string.Equals(Path.GetFileNameWithoutExtension(a.Browser), job.Process, StringComparison.OrdinalIgnoreCase)) profiles(a.Profile);
            }
            catch { }
            return list;
        }

        static ImageSource Search(Job job, out string how)
        {
            how = "";
            var small = Print(job.Small);
            if (small == null) return null;
            double aspect = small.Aspect;
            var since = DateTime.UtcNow.AddMinutes(-20);
            var files = new List<FileInfo>();
            foreach (var dir in Folders(job))
            {
                try
                {
                    foreach (var f in new DirectoryInfo(dir).EnumerateFiles())
                        if (f.LastWriteTimeUtc > since && f.Length > 12 * 1024 && f.Length < 6 * 1024 * 1024) files.Add(f);
                }
                catch { }
            }
            var t = Stopwatch.StartNew();
            int looked = 0;
            byte[] best = null; double bestScore = double.MaxValue; int bestW = 0, bestH = 0;
            foreach (var f in files.OrderByDescending(x => x.LastWriteTimeUtc).Take(400))
            {
                if (t.ElapsedMilliseconds > 6000) break;
                byte[] img = ImageIn(f.FullName);
                if (img == null) continue;
                looked++;
                int w, h;
                var print = Print(img, out w, out h);
                if (print == null || Math.Min(w, h) < Math.Min(job.Small.PixelWidth, job.Small.PixelHeight) * 1.5) continue;
                if (Math.Abs(print.Aspect - aspect) / aspect > 0.07) continue;
                double score = Differ(small, print);
                // Closer to an earlier song's picture than to this one's: that's the earlier song's, still in the cache.
                // (An earlier song with this very picture, from the same album, doesn't count.)
                if (job.Others.Any(o => Differ(o, small) >= 3 && Differ(o, print) <= score)) continue;
                if (score < 16 && (score < bestScore - 2 || (score < bestScore + 2 && w * h > bestW * bestH))) { best = img; bestScore = score; bestW = w; bestH = h; }
            }
            if (best == null) { Program.Log("Media card: no bigger copy of the picture in the browser's saved files (" + looked + " pictures of " + files.Count + " recent files, " + t.ElapsedMilliseconds + " ms)."); return null; }
            how = bestW + " x " + bestH + " px, " + looked + " pictures looked at in " + t.ElapsedMilliseconds + " ms";
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.DecodePixelWidth = Math.Min(1200, bestW);
                bmp.StreamSource = new MemoryStream(best);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        static readonly byte[] SimpleStart = { 0x30, 0x5c, 0x72, 0xa7, 0x1b, 0x6d, 0xfb, 0xfc };
        static readonly byte[] SimpleEnd = { 0xd8, 0x41, 0x0d, 0x97, 0x45, 0x6f, 0xfa, 0xf4 };

        // The picture inside one cache file, or null. Chromium keeps big bodies either as a file of their own (f_...,
        // the bytes as downloaded) or in one entry file (a header, the address, the body, then an end marker).
        internal static byte[] ImageIn(string path)
        {
            byte[] head = new byte[8192];
            int got;
            try { using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) got = fs.Read(head, 0, head.Length); }
            catch { return null; }
            if (got < 32) return null;
            int start = -1;
            if (IsImage(head, 0, got)) start = 0;
            else if (Same(head, 0, SimpleStart))
            {
                int keyLen = BitConverter.ToInt32(head, 12);
                foreach (int at in new[] { 24, 20 })
                    if (keyLen > 0 && at + keyLen + 16 < got && IsImage(head, at + keyLen, got)) { start = at + keyLen; break; }
            }
            if (start < 0) return null;
            byte[] all;
            try { using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { all = new byte[fs.Length]; int n = 0, r; while (n < all.Length && (r = fs.Read(all, n, all.Length - n)) > 0) n += r; } }
            catch { return null; }
            int end = all.Length;
            if (start > 0) for (int i = start; i + 8 <= all.Length; i++) if (all[i] == SimpleEnd[0] && Same(all, i, SimpleEnd)) { end = i; break; }
            if (end - start < 1024) return null;
            var img = new byte[end - start];
            Buffer.BlockCopy(all, start, img, 0, img.Length);
            return img;
        }

        static bool Same(byte[] b, int at, byte[] want)
        {
            if (at + want.Length > b.Length) return false;
            for (int i = 0; i < want.Length; i++) if (b[at + i] != want[i]) return false;
            return true;
        }

        // JPEG, PNG, WebP or AVIF.
        static bool IsImage(byte[] b, int at, int len)
        {
            if (at + 12 > len) return false;
            if (b[at] == 0xFF && b[at + 1] == 0xD8 && b[at + 2] == 0xFF) return true;
            if (b[at] == 0x89 && b[at + 1] == 0x50 && b[at + 2] == 0x4E && b[at + 3] == 0x47) return true;
            if (b[at] == 'R' && b[at + 1] == 'I' && b[at + 2] == 'F' && b[at + 3] == 'F' && b[at + 8] == 'W' && b[at + 9] == 'E' && b[at + 10] == 'B' && b[at + 11] == 'P') return true;
            if (b[at + 4] == 'f' && b[at + 5] == 't' && b[at + 6] == 'y' && b[at + 7] == 'p' && b[at + 8] == 'a' && b[at + 9] == 'v' && b[at + 10] == 'i') return true;
            return false;
        }

        // A picture's fingerprint: dark bands above and below cut off (a video's still often has them), then a 12 x 12
        // grid of average colors, and the shape that's left.
        internal class Prints { public double[] Cells; public double Aspect; }
        const int Grid = 12;

        static Prints Print(byte[] img, out int w, out int h)
        {
            w = h = 0;
            try
            {
                var dec = BitmapDecoder.Create(new MemoryStream(img), BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                if (dec.Frames.Count == 0) return null;
                w = dec.Frames[0].PixelWidth; h = dec.Frames[0].PixelHeight;
                if (w < 64 || h < 64) return null;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.DecodePixelWidth = 96;
                bmp.StreamSource = new MemoryStream(img);
                bmp.EndInit();
                bmp.Freeze();
                return Print(bmp);
            }
            catch { return null; }
        }

        internal static Prints Print(BitmapSource src)
        {
            try
            {
                var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth, h = bgra.PixelHeight;
                if (w < 8 || h < 8) return null;
                var px = new byte[w * h * 4];
                bgra.CopyPixels(px, w * 4, 0);
                Func<int, bool> dark = delegate(int y)
                {
                    double sum = 0;
                    for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; sum += px[i] + px[i + 1] + px[i + 2]; }
                    return sum / (w * 3) < 14;
                };
                int top = 0, bottom = h - 1;
                while (top < h / 3 && dark(top)) top++;
                while (bottom > h * 2 / 3 && dark(bottom)) bottom--;
                int ch = bottom - top + 1;
                var cells = new double[Grid * Grid * 3];
                var count = new int[Grid * Grid];
                for (int y = top; y <= bottom; y++)
                {
                    int gy = Math.Min(Grid - 1, (y - top) * Grid / ch);
                    for (int x = 0; x < w; x++)
                    {
                        int gx = Math.Min(Grid - 1, x * Grid / w), c = gy * Grid + gx, i = (y * w + x) * 4;
                        cells[c * 3] += px[i + 2]; cells[c * 3 + 1] += px[i + 1]; cells[c * 3 + 2] += px[i];
                        count[c]++;
                    }
                }
                for (int c = 0; c < count.Length; c++) if (count[c] > 0) for (int k = 0; k < 3; k++) cells[c * 3 + k] /= count[c];
                return new Prints { Cells = cells, Aspect = (double)w / ch };
            }
            catch { return null; }
        }

        // Self-test: a made-up browser profile whose cache holds the song's picture at 600 px (once in each of
        // Chromium's two file layouts) among other pictures; given the 150 px copy Windows gets, it must find a big one.
        internal static string SelfCheck()
        {
            string dir = Path.Combine(Path.GetTempPath(), "oyster-art-test");
            try
            {
                try { Directory.Delete(dir, true); } catch { }
                string cache = Path.Combine(dir, "Default", "Cache", "Cache_Data");
                Directory.CreateDirectory(cache);
                Func<int, int, BitmapSource> art = delegate(int seed, int size)
                {
                    var wb = new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null);
                    var px = new byte[size * size * 4];
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            double u = (double)x / size, v = (double)y / size;
                            int i = (y * size + x) * 4;
                            px[i] = (byte)(127 + 120 * Math.Sin(seed + u * 7));
                            px[i + 1] = (byte)(127 + 120 * Math.Cos(seed * 2 + v * 5));
                            px[i + 2] = (byte)(((u - 0.5) * (u - 0.5) + (v - 0.4) * (v - 0.4) < 0.05 + seed * 0.01) ? 240 : 40);
                            px[i + 3] = 255;
                        }
                    wb.WritePixels(new Int32Rect(0, 0, size, size), px, size * 4, 0);
                    wb.Freeze();
                    return wb;
                };
                Func<BitmapSource, byte[]> jpeg = delegate(BitmapSource b)
                {
                    var enc = new JpegBitmapEncoder { QualityLevel = 88 };
                    enc.Frames.Add(BitmapFrame.Create(b));
                    using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
                };
                // Other pictures first (a different song), then the one wanted: as a raw file, and inside an entry file.
                File.WriteAllBytes(Path.Combine(cache, "f_000001"), jpeg(art(5, 600)));
                File.WriteAllBytes(Path.Combine(cache, "f_000002"), jpeg(art(2, 544)));
                string key = "1/0/_dk_https://music.youtube.com https://music.youtube.com https://lh3.googleusercontent.com/test=w544-h544";
                var entry = new MemoryStream();
                var w = new BinaryWriter(entry);
                w.Write(SimpleStart); w.Write(5); w.Write(Encoding.ASCII.GetByteCount(key)); w.Write(0x1234); w.Write(0);
                w.Write(Encoding.ASCII.GetBytes(key));
                w.Write(jpeg(art(1, 600)));
                w.Write(SimpleEnd); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                w.Write(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK content-type: image/jpeg"));
                w.Flush();
                File.WriteAllBytes(Path.Combine(cache, "0123456789abcdef_0"), entry.ToArray());
                var small = new TransformedBitmap(art(1, 600), new ScaleTransform(0.25, 0.25));
                var smallJpeg = new BitmapImage();
                smallJpeg.BeginInit(); smallJpeg.CacheOption = BitmapCacheOption.OnLoad; smallJpeg.StreamSource = new MemoryStream(jpeg(small)); smallJpeg.EndInit(); smallJpeg.Freeze();
                string how;
                var found = Search(new Job { Key = "test|song", Process = "chrome", WebProfile = dir, Small = smallJpeg }, out how) as BitmapSource;
                if (found == null) return "FAILED: not found";
                var again = Print(found); var want = Print(art(1, 600)); var other = Print(art(2, 544));
                double right = Differ(again, want), wrong = Differ(again, other);
                if (found.PixelWidth < 500 || right > wrong) return "FAILED: found the wrong one (" + how + ", " + right.ToString("0.0") + " vs " + wrong.ToString("0.0") + ")";
                if (ImageIn(Path.Combine(cache, "0123456789abcdef_0")) == null) return "FAILED: entry file not read";
                return "ok (" + how + ")";
            }
            catch (Exception ex) { return "FAILED: " + ex.Message; }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // The average difference per color, 0 to 255 (the same picture at two sizes comes out well under 10).
        internal static double Differ(Prints a, Prints b)
        {
            double sum = 0;
            for (int i = 0; i < a.Cells.Length; i++) sum += Math.Abs(a.Cells[i] - b.Cells[i]);
            return sum / a.Cells.Length;
        }
    }

    // ---- which app a player belongs to: its name, its icon and its program

    static class MediaApps
    {
        public class Info { public string Name = "", Process = ""; public ImageSource Icon; }

        static readonly Dictionary<string, Info> cache = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemInKnownFolder(ref Guid folder, uint flags, string item, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object shellItem);

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr bc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint sigdn, out IntPtr name);
            void GetAttributes(uint mask, out uint attribs);
            void Compare(IShellItem other, uint hint, out int order);
        }

        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFO { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; public int m0, m1, m2, m3; }

        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, out BITMAP bm);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, [Out] byte[] bits, ref BITMAPINFO info, uint usage);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

        // Players Windows names with a short id: their program.
        static readonly string[,] Known =
        {
            { "msedge", "msedge" }, { "chrome", "chrome" }, { "brave", "brave" }, { "firefox", "firefox" }, { "opera", "opera" },
            { "vivaldi", "vivaldi" }, { "spotify", "spotify" }, { "vlc", "vlc" }
        };

        // The app's picture from the Start menu, at this size (Store apps' tiles, web apps' icons).
        public static ImageSource Image(string aumid, int size)
        {
            try
            {
                Guid apps = new Guid("1e87508d-89c2-42f0-8a7e-645a0f50ca58"), iid = typeof(IShellItem).GUID;
                object o;
                if (SHCreateItemInKnownFolder(ref apps, 0, aumid, ref iid, out o) != 0 || o == null) return null;
                try
                {
                    var f = o as IShellItemImageFactory;
                    IntPtr bmp;
                    if (f != null && f.GetImage(new SIZE { cx = size, cy = size }, 0x1 | 0x4, out bmp) == 0 && bmp != IntPtr.Zero)
                    {
                        try { return FromBitmap(bmp); } finally { DeleteObject(bmp); }
                    }
                }
                finally { Marshal.ReleaseComObject(o); }
            }
            catch { }
            return null;
        }

        public static Info Get(string aumid)
        {
            Info hit;
            lock (cache) if (cache.TryGetValue(aumid, out hit)) return hit;
            var info = new Info();
            string path = "";
            try
            {
                Guid apps = new Guid("1e87508d-89c2-42f0-8a7e-645a0f50ca58"), iid = typeof(IShellItem).GUID;
                object o;
                if (SHCreateItemInKnownFolder(ref apps, 0, aumid, ref iid, out o) == 0 && o != null)
                {
                    var item = (IShellItem)o;
                    IntPtr p;
                    item.GetDisplayName(0, out p);
                    if (p != IntPtr.Zero) { info.Name = Marshal.PtrToStringUni(p) ?? ""; Marshal.FreeCoTaskMem(p); }
                    var f = o as IShellItemImageFactory;
                    IntPtr bmp;
                    if (f != null && f.GetImage(new SIZE { cx = 48, cy = 48 }, 0x1 | 0x4, out bmp) == 0 && bmp != IntPtr.Zero)
                    {
                        try { info.Icon = FromBitmap(bmp); } finally { DeleteObject(bmp); }
                    }
                    Marshal.ReleaseComObject(o);
                }
            }
            catch { }

            // The program behind it: "Spotify.exe", "Chrome", "MSEdge", or the app's name.
            string lower = (aumid + " " + info.Name).ToLowerInvariant();
            if (aumid.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) info.Process = Path.GetFileNameWithoutExtension(aumid);
            else
            {
                for (int i = 0; i < Known.GetLength(0); i++)
                    if (lower.Contains(Known[i, 0]) || (Known[i, 0] == "msedge" && lower.Contains("microsoft edge"))) { info.Process = Known[i, 1]; break; }
            }
            if (info.Process.Length > 0)
            {
                try
                {
                    foreach (var p in System.Diagnostics.Process.GetProcessesByName(info.Process))
                    {
                        try { if (path.Length == 0) path = p.MainModule.FileName; } catch { }
                        p.Dispose();
                    }
                }
                catch { }
            }
            if (info.Name.Length == 0) info.Name = path.Length > 0 ? Glyphs.AppName(path) : (info.Process.Length > 0 ? char.ToUpperInvariant(info.Process[0]) + info.Process.Substring(1) : Friendly(aumid));
            if (info.Icon == null && path.Length > 0) info.Icon = Glyphs.ExtractIcon(path);
            lock (cache) { if (cache.Count > 64) cache.Clear(); cache[aumid] = info; }
            return info;
        }

        static string Friendly(string aumid)
        {
            string s = aumid;
            int bang = s.IndexOf('!');
            if (bang > 0) s = s.Substring(bang + 1);
            int dot = s.LastIndexOf('.');
            if (dot >= 0 && dot < s.Length - 1) s = s.Substring(dot + 1);
            return s.Length == 0 ? "Media" : s;
        }

        // A shell picture, keeping its see-through parts.
        static ImageSource FromBitmap(IntPtr h)
        {
            BITMAP bm;
            if (GetObject(h, Marshal.SizeOf(typeof(BITMAP)), out bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight == 0) return null;
            int w = bm.bmWidth, ht = Math.Abs(bm.bmHeight);
            var bi = new BITMAPINFO { biSize = 40, biWidth = w, biHeight = -ht, biPlanes = 1, biBitCount = 32 };
            var px = new byte[w * ht * 4];
            IntPtr dc = GetDC(IntPtr.Zero);
            try { if (GetDIBits(dc, h, 0, (uint)ht, px, ref bi, 0) == 0) return null; }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            bool alpha = false;
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { alpha = true; break; }
            var src = BitmapSource.Create(w, ht, 96, 96, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, px, w * 4);
            src.Freeze();
            return src;
        }
    }

    // ---- the hover glow from Media Tab Jump, drawn around the card

    // A soft light around the card's edge while the pointer is on it. It slowly shifts colour, is brightest
    // near the pointer, and pulses when you click. It switches off over the buttons (they just control the
    // player). Settings: MediaGlow, GlowStyle, GlowColor, GlowBrightness and GlowSize, the same choices
    // Media Tab Jump has. With animations off in Windows or the toolkit, it stays still.
    class MediaGlow
    {
        readonly FrameworkElement card, halo, rim, spec, shade;
        readonly Border bloom, core;
        readonly RotateTransform turn = new RotateTransform(0, 0.5, 0.5);
        readonly RadialGradientBrush sheen, rimSheen, glint;
        LinearGradientBrush brush;
        bool on = true, lit, inside, overButton;
        double bright = 1, size = 1;
        string style = "White";
        Color colour = Color.FromRgb(0x3B, 0x6C, 0xF6);

        static readonly string[] Shift = { "#8D9FFF", "#BC82F3", "#F5B9EA", "#FF6778", "#FFBA71", "#C686FF" };
        static readonly string[] Sunset = { "#FF9A5A", "#FF5E7E", "#FFB86B", "#FF7A6B" };
        static readonly string[] Ocean = { "#5AB8FF", "#6BE3C4", "#8D9FFF", "#4FD1FF" };
        static readonly string[] White = { "#FFFFFF", "#E4EAFF" };

        public MediaGlow(FrameworkElement card, FrameworkElement halo, Border bloom, Border core, FrameworkElement rim, FrameworkElement spec, FrameworkElement shade)
        {
            this.card = card; this.halo = halo; this.bloom = bloom; this.core = core; this.rim = rim; this.spec = spec; this.shade = shade;
            // Brightest near the pointer, never below half anywhere on the edge (like Media Tab Jump).
            sheen = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = 150, RadiusY = 150 };
            sheen.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 0));
            sheen.GradientStops.Add(new GradientStop(Color.FromArgb(128, 0, 0, 0), 1));
            halo.OpacityMask = sheen;
            rimSheen = sheen.Clone();
            rim.OpacityMask = rimSheen;
            glint = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = 64, RadiusY = 64 };
            glint.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 0));
            glint.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            spec.OpacityMask = glint;
            halo.Opacity = rim.Opacity = spec.Opacity = shade.Opacity = 0;
            Build();
        }

        public void Configure(bool enabled, string glowStyle, string glowColor, int brightness, int glowSize)
        {
            string s = string.IsNullOrEmpty(glowStyle) ? "White" : glowStyle;
            Color c = Look.Accent;
            try { if (!string.IsNullOrEmpty(glowColor)) c = (Color)ColorConverter.ConvertFromString(glowColor); } catch { }
            double b = Math.Max(0.1, Math.Min(1.5, brightness / 100.0)), z = Math.Max(0.5, Math.Min(2.0, glowSize / 100.0));
            bool changed = s != style || c != colour || b != bright || z != size;
            on = enabled; style = s; colour = c; bright = b; size = z;
            if (changed) Build();
            if (!on) Fade(false);
        }

        static bool Moving { get { return Look.Motion && SystemParameters.ClientAreaAnimation; } }

        void Build()
        {
            string[] list;
            switch (style.ToLowerInvariant())
            {
                case "accent":
                    list = new[] { Hex(colour), Hex(Look.Mix(colour, Colors.White, 0.35)), Hex(colour), Hex(Look.Mix(colour, Colors.Black, 0.15)) };
                    break;
                case "sunset": list = Sunset; break;
                case "ocean": list = Ocean; break;
                case "white": list = White; break;
                default: list = Shift; break;
            }
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1), RelativeTransform = turn };
            for (int i = 0; i <= list.Length; i++)
                g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(list[i % list.Length]), (double)i / list.Length));
            brush = g;
            bloom.BorderBrush = core.BorderBrush = brush;
            core.BorderThickness = new Thickness(Math.Max(2, 3 * size));
            var r = rim as Border;
            if (r != null) r.BorderBrush = brush;
            bloom.BorderThickness = new Thickness(6 * size);
            var bb = bloom.Effect as System.Windows.Media.Effects.BlurEffect;
            if (bb != null) bb.Radius = 20 * size;
            var cb = core.Effect as System.Windows.Media.Effects.BlurEffect;
            if (cb != null) cb.Radius = 5 * size;
            if (lit) Fade(true);
        }

        static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        // ---- the pointer

        public void Enter() { inside = true; Update(); }
        public void Leave() { inside = false; overButton = false; Update(); }

        public void Move(MouseEventArgs e, bool onButton)
        {
            overButton = onButton;
            try { Aim(e.GetPosition(card)); } catch { }
            Update();
        }

        // The halo reaches 40 px past the card, so its picture starts 40 px further up and left.
        void Aim(Point at)
        {
            sheen.Center = sheen.GradientOrigin = new Point(at.X + 40, at.Y + 40);
            rimSheen.Center = rimSheen.GradientOrigin = at;
            glint.Center = glint.GradientOrigin = at;
        }

        void Update()
        {
            bool want = inside && !overButton;
            Animate(shade, want ? 0.045 : 0, want ? 150 : 200);
            Fade(on && want);
        }

        void Fade(bool show)
        {
            if (show == lit && show) return;
            lit = show;
            double target = Math.Min(1, 0.85 * bright);
            int ms = show ? 260 : 150;
            Animate(halo, show ? target : 0, ms);
            Animate(rim, show ? Math.Min(1, 0.7 * bright) : 0, ms);
            Animate(spec, show ? 0.3 : 0, ms);
            if (show && Moving)
            {
                turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(turn.Angle, turn.Angle + 360, TimeSpan.FromSeconds(7)) { RepeatBehavior = RepeatBehavior.Forever });
                bloom.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0.84, TimeSpan.FromSeconds(1.4)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
            }
            else if (!show)
            {
                // Stop the colour shift once it has faded, so nothing is drawn while the glow is off.
                var stop = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms + 40) };
                stop.Tick += delegate
                {
                    stop.Stop();
                    if (lit) return;
                    double a = turn.Angle;
                    turn.BeginAnimation(RotateTransform.AngleProperty, null);
                    turn.Angle = a % 360;
                    bloom.BeginAnimation(UIElement.OpacityProperty, null);
                    bloom.Opacity = 1;
                };
                stop.Start();
            }
        }

        static void Animate(UIElement el, double to, int ms)
        {
            if (!Moving) { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = to; return; }
            el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        // A short brighter flash when the card is clicked.
        public void Pulse()
        {
            if (!on || !lit || !Moving) return;
            double target = Math.Min(1, 0.85 * bright);
            var a = new DoubleAnimation(Math.Min(1, target * 1.6), TimeSpan.FromMilliseconds(85)) { AutoReverse = true };
            halo.BeginAnimation(UIElement.OpacityProperty, a);
        }

        // The panel closed: no glow left behind for next time.
        public void Reset()
        {
            inside = overButton = false;
            lit = false;
            foreach (var el in new[] { halo, rim, spec, shade }) { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 0; }
            turn.BeginAnimation(RotateTransform.AngleProperty, null);
            bloom.BeginAnimation(UIElement.OpacityProperty, null);
            bloom.Opacity = 1;
        }

        // For the self-test: the glow as it looks with the pointer at a spot on the card.
        public void ShowStill(Point at)
        {
            Aim(at);
            halo.Opacity = Math.Min(1, 0.85 * bright);
            rim.Opacity = Math.Min(1, 0.7 * bright);
            spec.Opacity = 0.3;
            shade.Opacity = 0.045;
        }
    }

    // ---- jumping to what's playing (Media Tab Jump's tab finder, reading the browser with UI Automation)

    [StructLayout(LayoutKind.Sequential)]
    struct UiaPoint { public int X, Y; }

    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomation
    {
        [return: MarshalAs(UnmanagedType.Bool)]
        bool CompareElements(IUIAutomationElement el1, IUIAutomationElement el2);
        void CompareRuntimeIds_Unused();
        IUIAutomationElement GetRootElement();
        IUIAutomationElement ElementFromHandle(IntPtr hwnd);
        IUIAutomationElement ElementFromPoint(UiaPoint pt);
        IUIAutomationElement GetFocusedElement();
        void GetRootElementBuildCache_Unused();
        void ElementFromHandleBuildCache_Unused();
        void ElementFromPointBuildCache_Unused();
        void GetFocusedElementBuildCache_Unused();
        void CreateTreeWalker_Unused();
        IUIAutomationTreeWalker get_ControlViewWalker();
        IUIAutomationTreeWalker get_ContentViewWalker();
        IUIAutomationTreeWalker get_RawViewWalker();
        IUIAutomationCondition get_RawViewCondition();
        IUIAutomationCondition get_ControlViewCondition();
        IUIAutomationCondition get_ContentViewCondition();
        IUIAutomationCacheRequest CreateCacheRequest();
        IUIAutomationCondition CreateTrueCondition();
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationElement
    {
        void SetFocus();
        void GetRuntimeId_Unused();
        void FindFirst_Unused();
        void FindAll_Unused();
        void FindFirstBuildCache_Unused();
        void FindAllBuildCache_Unused();
        IUIAutomationElement BuildUpdatedCache(IUIAutomationCacheRequest cacheRequest);
        [return: MarshalAs(UnmanagedType.Struct)]
        object GetCurrentPropertyValue(int propertyId);
        void GetCurrentPropertyValueEx_Unused();
        [return: MarshalAs(UnmanagedType.Struct)]
        object GetCachedPropertyValue(int propertyId);
        void GetCachedPropertyValueEx_Unused();
        void GetCurrentPatternAs_Unused();
        void GetCachedPatternAs_Unused();
        [return: MarshalAs(UnmanagedType.IUnknown)]
        object GetCurrentPattern(int patternId);
        void GetCachedPattern_Unused();
        IUIAutomationElement GetCachedParent();
        IUIAutomationElementArray GetCachedChildren();
    }

    [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationElementArray
    {
        int get_Length();
        IUIAutomationElement GetElement(int index);
    }

    [ComImport, Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationCacheRequest
    {
        void AddProperty(int propertyId);
        void AddPattern(int patternId);
        void Clone_Unused();
        int get_TreeScope();
        void put_TreeScope(int scope);
        IUIAutomationCondition get_TreeFilter();
        void put_TreeFilter(IUIAutomationCondition filter);
        int get_AutomationElementMode();
        void put_AutomationElementMode(int mode);
    }

    [ComImport, Guid("4042c624-389c-4afc-a630-9df854a541fc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationTreeWalker
    {
        IUIAutomationElement GetParentElement(IUIAutomationElement element);
        IUIAutomationElement GetFirstChildElement(IUIAutomationElement element);
        IUIAutomationElement GetLastChildElement(IUIAutomationElement element);
        IUIAutomationElement GetNextSiblingElement(IUIAutomationElement element);
        IUIAutomationElement GetPreviousSiblingElement(IUIAutomationElement element);
        IUIAutomationElement NormalizeElement(IUIAutomationElement element);
    }

    [ComImport, Guid("352ffba8-0973-437c-a61f-f64cafd81df9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationCondition { }

    [ComImport, Guid("a8efa66a-0fda-421a-9194-38021f3578ea"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationSelectionItemPattern
    {
        void Select();
        void AddToSelection();
        void RemoveFromSelection();
        [return: MarshalAs(UnmanagedType.Bool)]
        bool get_CurrentIsSelected();
    }

    [ComImport, Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationInvokePattern { void Invoke(); }

    [ComImport, Guid("94cf8058-9b8d-4ab9-8bfd-4cd0a33c8c70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationTogglePattern { void Toggle(); }

    [ComImport, Guid("828055ad-355b-4435-86d5-3b51c14a9b1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationLegacyIAccessiblePattern
    {
        void Select(int flagsSelect);
        void DoDefaultAction();
    }

    // Like and dislike for the media cards: the player's own buttons, read in the background while the mixer is
    // open (TabJump.ReadLikes), at most once every few seconds per player and again when the song changes.
    static class Likes
    {
        // Held: what a press on the card set, kept until a read agrees. A minimized browser takes the press but
        // doesn't update what UI Automation sees until it's back on screen (checked in the self-test), so a read in
        // the meantime would flip the card back. Kept for the same song, for up to two minutes.
        class Entry { public string Key = ""; public DateTime At = DateTime.MinValue; public TabJump.LikeInfo Info; public bool HeldLike, HeldDislike; public DateTime HeldUntil = DateTime.MinValue; public int Misses; }
        static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();
        static readonly Queue<MediaItem> queue = new Queue<MediaItem>();
        static readonly HashSet<string> queued = new HashSet<string>();
        static readonly object gate = new object();
        static Thread worker;
        static readonly TimeSpan Fresh = TimeSpan.FromSeconds(6);

        static string KeyOf(MediaItem i) { return i.Title + "|" + i.Artist; }
        public static DateTime LastPress = DateTime.MinValue;

        // Which players have which buttons, kept between runs (likes.ini), so a card shows its like, dislike and
        // shuffle buttons from the moment it appears, with everything else on it, instead of popping them in a
        // second or two later once the player has been read. Max (2026-12-12): every part of a card loads at once.
        static Dictionary<string, string> kinds;
        static string KindsPath { get { return Path.Combine(Program.Dir, "likes.ini"); } }
        static string KindsOf(TabJump.LikeInfo i) { return i.Service + "|" + i.Kind + "|" + (i.CanLike ? "1" : "0") + (i.CanDislike ? "1" : "0") + (i.CanShuffle ? "1" : "0"); }
        static TabJump.LikeInfo Known(string id)
        {
            if (kinds == null) { try { kinds = Ini.Read(KindsPath); } catch { kinds = new Dictionary<string, string>(); } }
            string v;
            if (!kinds.TryGetValue(id, out v)) return null;
            var p = v.Split('|');
            if (p.Length < 3 || p[2].Length < 3) return null;
            return new TabJump.LikeInfo { Service = p[0], Kind = p[1], CanLike = p[2][0] == '1', CanDislike = p[2][1] == '1', CanShuffle = p[2][2] == '1' };
        }
        static void Learn(string id, TabJump.LikeInfo info)
        {
            if (kinds == null) Known(id);
            string want = info == null ? null : KindsOf(info), had;
            bool has = kinds.TryGetValue(id, out had);
            if (want == null ? !has : (has && had == want)) return;
            if (want == null) kinds.Remove(id); else kinds[id] = want;
            try
            {
                var lines = new List<string> { "# Which players have like, dislike and shuffle buttons, so the media card can show them at once." };
                foreach (var kv in kinds.OrderBy(k => k.Key).Take(100)) lines.Add(kv.Key + "=" + kv.Value);
                File.WriteAllLines(KindsPath, lines.ToArray());
            }
            catch { }
        }

        // On the media thread: fill in what's known, and ask for a fresh look if it's due.
        public static void Apply(MediaItem item, bool open)
        {
            Entry e;
            lock (gate)
            {
                cache.TryGetValue(item.Id, out e);
                var info = e == null ? null : e.Info;
                bool same = e != null && e.Key == KeyOf(item);
                // Not read yet this run: the buttons this player had last time, none of them pressed.
                if (info == null && e == null) { info = Known(item.Id); same = false; }
                if (info != null)
                {
                    // A new song keeps the buttons in place (no jump), unliked until the player is read again.
                    item.LikeKind = info.Kind; item.CanLike = info.CanLike; item.CanDislike = info.CanDislike;
                    item.Liked = same && info.Liked; item.Disliked = same && info.Disliked; item.LikeLocked = same && info.Locked;
                    if (!item.ShuffleNative) { item.CanShuffle = info.CanShuffle; item.ShuffleOn = same && info.ShuffleOn; }
                }
                if (!open || queued.Contains(item.Id)) return;
                if (e != null && e.Key == KeyOf(item) && DateTime.UtcNow - e.At < Fresh) return;
                queued.Add(item.Id);
                queue.Enqueue(new MediaItem { Id = item.Id, Title = item.Title, Artist = item.Artist, Process = item.Process, AppName = item.AppName });
                if (worker == null)
                {
                    worker = new Thread(Work) { IsBackground = true, Name = "Sound Mixer likes" };
                    worker.SetApartmentState(ApartmentState.MTA);
                    worker.Start();
                }
                Monitor.PulseAll(gate);
            }
        }

        static void Work()
        {
            while (true)
            {
                MediaItem item;
                lock (gate)
                {
                    while (queue.Count == 0) Monitor.Wait(gate);
                    item = queue.Dequeue();
                }
                TabJump.LikeInfo info = null;
                try { info = TabJump.ReadLikes(item); } catch { }
                lock (gate)
                {
                    Entry e;
                    if (!cache.TryGetValue(item.Id, out e)) cache[item.Id] = e = new Entry();
                    bool firstTime = e.Info == null && info != null;
                    // Nothing read (a song change often catches the page mid-update, or its title hasn't caught up):
                    // keep the buttons it had, and look again shortly. Only after a few misses in a row do they go.
                    if (info == null && e.Info != null && e.Misses < 3)
                    {
                        e.Misses++;
                        if (e.Key != KeyOf(item)) { e.Info.Liked = e.Info.Disliked = e.Info.Locked = e.Info.ShuffleOn = false; }
                        e.Key = KeyOf(item); e.At = DateTime.UtcNow - Fresh + TimeSpan.FromSeconds(1.5);
                        queued.Remove(item.Id);
                        continue;
                    }
                    e.Misses = 0;
                    if (DateTime.UtcNow < e.HeldUntil && e.Key == KeyOf(item) && info != null)
                    {
                        if (info.Liked == e.HeldLike && info.Disliked == e.HeldDislike) e.HeldUntil = DateTime.MinValue;
                        else { info.Liked = e.HeldLike; info.Disliked = e.HeldDislike; }
                    }
                    e.Key = KeyOf(item); e.At = DateTime.UtcNow; e.Info = info;
                    queued.Remove(item.Id);
                    Learn(item.Id, info);
                    if (cache.Count > 50) cache.Clear();
                    if (firstTime) Program.Log("Media card: " + item.Id + " has " + info.Service + " like buttons (" + (info.CanDislike ? "like and dislike" : "like") + ").");
                }
            }
        }

        // From the card: the page's own shuffle button, off the UI thread.
        public static void PressShuffle(MediaItem item)
        {
            var copy = new MediaItem { Id = item.Id, Title = item.Title, Artist = item.Artist, Process = item.Process, AppName = item.AppName };
            LastPress = DateTime.UtcNow;
            lock (gate) { Entry e; if (cache.TryGetValue(item.Id, out e)) e.At = DateTime.UtcNow - Fresh + TimeSpan.FromSeconds(1.5); }
            var t = new Thread(delegate()
            {
                try { LastPress = DateTime.UtcNow; Program.Log("Media card: shuffle: " + TabJump.PressShuffle(copy)); LastPress = DateTime.UtcNow; }
                catch (Exception ex) { try { Program.Log("Media card: shuffle failed (" + ex.Message + ")."); } catch { } }
            });
            t.IsBackground = true;
            t.Name = "Sound Mixer shuffle";
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        // From the card: press the player's button off the UI thread. What the card shows is kept until the
        // player is read again a moment later, so it doesn't flick back.
        public static void Press(MediaItem item, bool dislike)
        {
            var copy = new MediaItem { Id = item.Id, Title = item.Title, Artist = item.Artist, Process = item.Process, AppName = item.AppName };
            LastPress = DateTime.UtcNow;
            lock (gate)
            {
                Entry e;
                if (cache.TryGetValue(item.Id, out e) && e.Info != null)
                {
                    e.Info.Liked = item.Liked; e.Info.Disliked = item.Disliked;
                    e.HeldLike = item.Liked; e.HeldDislike = item.Disliked; e.HeldUntil = DateTime.UtcNow.AddMinutes(2);
                    e.At = DateTime.UtcNow - Fresh + TimeSpan.FromSeconds(1.5);
                }
            }
            var t = new Thread(delegate()
            {
                try { LastPress = DateTime.UtcNow; Program.Log("Media card: " + (dislike ? "dislike" : "like") + ": " + TabJump.PressLike(copy, dislike)); LastPress = DateTime.UtcNow; }
                catch (Exception ex) { try { Program.Log("Media card: like failed (" + ex.Message + ")."); } catch { } }
            });
            t.IsBackground = true;
            t.Name = "Sound Mixer like";
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }
    }

    static class TabJump
    {
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr hwnd, bool unknown);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out UiaPoint p);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        const uint GW_OWNER = 4;
        const int SW_RESTORE = 9;
        const byte VK_MENU = 0x12, VK_ESCAPE = 0x1B;
        const int NameProperty = 30005, ControlTypeProperty = 30003, BoundingRectangleProperty = 30001, EnabledProperty = 30010, AriaProperty = 30102;
        const int InvokePattern = 10000, SelectionItemPattern = 10010, LegacyPattern = 10018;
        const int TButton = 50000, TCheckBox = 50002, TComboBox = 50003, TEdit = 50004, THyperlink = 50005, TImage = 50006, TMenuItem = 50011,
                  TProgressBar = 50012, TRadioButton = 50013, TScrollBar = 50014, TSlider = 50015, TTab = 50018, TTabItem = 50019, TText = 50020,
                  TToolBar = 50021, TToolTip = 50022, TDocument = 50030, TSplitButton = 50031, TWindow = 50032, TSeparator = 50038;

        static readonly string[] Browsers = { "msedge", "chrome", "brave", "firefox", "opera", "vivaldi" };

        // The browser window showing the playing tab: its title carries the page's title. Zero if the tab is
        // behind another one (or the player isn't a browser).
        static IntPtr FrontWindow(MediaItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.Process) || !Browsers.Contains(item.Process.ToLowerInvariant())) return IntPtr.Zero;
            IntPtr best = IntPtr.Zero;
            int bestMatch = 1;   // the title just somewhere in the window's title (a search for it) isn't enough
            foreach (var w in BrowserWindows(item.Process.ToLowerInvariant()))
            {
                int match = TitleMatch(Title(w), item.Title);
                if (match > bestMatch) { best = w; bestMatch = match; }
            }
            if (best != IntPtr.Zero) return best;
            return IntPtr.Zero;
        }

        public static bool ShowingInFront(MediaItem item)
        {
            try { return FrontWindow(item) != IntPtr.Zero; } catch { return false; }
        }

        // Next or previous for a page that doesn't offer them to Windows: presses the page's own button
        // ("Next (SHIFT+n)" on YouTube) with UI Automation, without bringing the browser forward. Browsers only
        // show the page of the tab in front, so this works only while the playing tab is the one showing.
        public static string PressPageButton(MediaItem item, bool next)
        {
            try
            {
                IntPtr w = FrontWindow(item);
                if (w == IntPtr.Zero) return "the playing tab isn't in front in its window, so its buttons can't be reached.";
                lock (pageLock)
                {
                    if (pageAutomation == null) pageAutomation = CreateAutomation();
                    if (pageAutomation == null) return "UI Automation isn't available.";
                    var t = Stopwatch.StartNew();
                    IUIAutomationElement button = null;
                    while (button == null && t.ElapsedMilliseconds < 1500)
                    {
                        button = PageButton(pageAutomation, w, next);
                        if (button == null) Thread.Sleep(150);
                    }
                    if (button == null) return "the page has no " + (next ? "Next" : "Previous") + " button.";
                    var inv = button.GetCurrentPattern(InvokePattern) as IUIAutomationInvokePattern;
                    if (inv != null) { inv.Invoke(); return "pressed the page's own button (" + t.ElapsedMilliseconds + " ms)."; }
                    var legacy = button.GetCurrentPattern(LegacyPattern) as IUIAutomationLegacyIAccessiblePattern;
                    if (legacy != null) { legacy.DoDefaultAction(); return "pressed the page's own button (" + t.ElapsedMilliseconds + " ms)."; }
                    return "the button couldn't be pressed.";
                }
            }
            catch (Exception ex) { return "the page's button didn't work (" + ex.Message + ")."; }
        }
        static readonly object pageLock = new object();
        static IUIAutomation pageAutomation;

        // Looks through the window, web page included, for the player's Next or Previous button. One naming the
        // YouTube shortcut (SHIFT+n / SHIFT+p) or saying video/track/song wins over a bare "Next", which can
        // also be a scroll arrow somewhere on the page.
        static IUIAutomationElement PageButton(IUIAutomation ua, IntPtr window, bool next)
        {
            string want = next ? "next" : "previous";
            string key = next ? "shift+n" : "shift+p";
            var req = ua.CreateCacheRequest();
            req.AddProperty(NameProperty);
            req.AddProperty(ControlTypeProperty);
            req.AddProperty(EnabledProperty);
            req.AddProperty(AriaProperty);
            req.put_TreeScope(1 | 2);
            var queue = new List<IUIAutomationElement> { ua.ElementFromHandle(window) };
            IUIAutomationElement plain = null;
            int looked = 0;
            var t = Stopwatch.StartNew();
            for (int q = 0; q < queue.Count && looked < 8000 && t.ElapsedMilliseconds < 2000; q++)
            {
                IUIAutomationElementArray kids;
                try { kids = queue[q].BuildUpdatedCache(req).GetCachedChildren(); } catch { continue; }
                if (kids == null) continue;
                int count = 0;
                try { count = kids.get_Length(); } catch { }
                for (int i = 0; i < count; i++)
                {
                    looked++;
                    try
                    {
                        var kid = kids.GetElement(i);
                        object ty = kid.GetCachedPropertyValue(ControlTypeProperty);
                        int type = ty is int ? (int)ty : 0;
                        string name = (kid.GetCachedPropertyValue(NameProperty) as string ?? "").Trim().ToLowerInvariant();
                        if (type == TButton || type == THyperlink)
                        {
                            if (name == want || name.StartsWith(want + " (") || name.StartsWith(want + " video") || name.StartsWith(want + " track") || name.StartsWith(want + " song"))
                            {
                                object en = kid.GetCachedPropertyValue(EnabledProperty);
                                if (en is bool && !(bool)en) continue;
                                string aria = (kid.GetCachedPropertyValue(AriaProperty) as string ?? "").ToLowerInvariant();
                                if (name != want || name.Contains(key) || aria.Contains(key)) return kid;
                                if (plain == null) plain = kid;
                            }
                            continue;
                        }
                        if (type == TText || type == TImage || type == TEdit || type == TTabItem || type == TSlider || type == TScrollBar) continue;
                        queue.Add(kid);
                    }
                    catch { }
                }
            }
            return plain;
        }

        // The tab the card's media plays in, out of every tab in these windows. Every window is looked at before one is
        // picked: two tabs of the same show or channel (two episodes of a podcast, say) look alike, so the first
        // good-looking one can be the wrong one. unread: some window gave no tabs.
        static Tab FindTab(MediaItem item, List<IntPtr> windows, List<IntPtr> own, out int seen, out bool unread)
        {
            var tabs = new List<Tab>();
            unread = false;
            // Reading a window with a few hundred tabs takes most of a second, so the ones already showing the title go
            // first, and a tab that fits in every way (its title, and sound when the media plays) ends the search.
            foreach (var w in windows.OrderByDescending(x => TitleMatch(Title(x), item.Title) >= 2))
            {
                var here = Tabs(w);
                if (here.Count == 0) unread = true;
                string title = Title(w);
                foreach (var tab in here)
                {
                    tab.Own = own.Contains(w);
                    tab.Front = Normalize(title).StartsWith(Normalize(PageTitle(tab.Name)), StringComparison.Ordinal);
                }
                tabs.AddRange(here);
                if (here.Any(t => TitleMatch(t.Name, item.Title) >= 3 && AudioPart(t.Name) >= 0 == item.Playing)) break;
            }
            seen = tabs.Count;
            return Pick(item, tabs);
        }

        // The media's own title decides. Among tabs that carry it equally well: the one making sound if the media is
        // playing (or a silent one if it's paused), then the player's own profile, the artist, and the tab in front in
        // its window. With no such title anywhere (some sites name their tab another way), sound and the artist can
        // point to a tab, but only if they point to just one. Null rather than a guess.
        static Tab Pick(MediaItem item, List<Tab> tabs)
        {
            string artist = Normalize(item.Artist);
            Tab best = null;
            bool tie = false;
            foreach (var tab in tabs)
            {
                int match = TitleMatch(tab.Name, item.Title);
                bool sound = AudioPart(tab.Name) >= 0;
                bool byArtist = artist.Length >= 3 && FindWhole(Normalize(tab.Name), artist) >= 0;
                if (match == 0)
                {
                    bool playingHere = item.Playing && sound;
                    // YouTube always puts the video's title in the tab, so a silent YouTube tab without it is another video.
                    bool youTube = Normalize(PageTitle(tab.Name)).EndsWith("- youtube", StringComparison.Ordinal);
                    if (!playingHere && (youTube || !(byArtist || SameWords(item.Title, tab.Name)))) continue;
                }
                tab.Score = match * 100 + (sound == item.Playing ? 40 : 0) + (tab.Own ? 20 : 0) + (byArtist ? 10 : 0) + (tab.Front ? 5 : 0);
                if (best == null || tab.Score > best.Score) { best = tab; tie = false; }
                else if (tab.Score == best.Score) tie = true;
            }
            return best != null && best.Score < 100 && tie ? null : best;
        }

        // The browser's tab making sound right now, by its name, when that isn't the media Windows was told about ("" if
        // it is, or if no tab says it makes sound).
        // saw: what was read, for the self-test.
        internal static string OtherTabWithSound(string process, string mediaTitle, StringBuilder saw)
        {
            if (automation == null) automation = CreateAutomation();
            if (automation == null) return "";
            string other = "";
            var wait = Stopwatch.StartNew();
            var read = new HashSet<IntPtr>();
            while (true)
            {
                bool unread = false, itself = false;
                foreach (var w in BrowserWindows((process ?? "").ToLowerInvariant()))
                {
                    if (read.Contains(w)) continue;
                    var tabs = Tabs(w);
                    if (tabs.Count == 0) unread = true; else read.Add(w);
                    if (saw != null) saw.Append(wait.ElapsedMilliseconds + " ms: " + (tabs.Count == 0 ? "no tabs" : string.Join(" / ", tabs.Select(t => t.Name).ToArray())) + "; ");
                    foreach (var tab in tabs)
                    {
                        int at = AudioPart(tab.Name);
                        if (at < 0 || tab.Name.IndexOf("muted", at, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (TitleMatch(tab.Name, mediaTitle) >= 2) { itself = true; break; }
                        if (other.Length == 0) other = PageTitle(tab.Name);
                    }
                    if (itself) break;
                }
                if (itself)
                {
                    // The mark stays on a tab for a few seconds after it's paused, so look again once it's had time to go.
                    // A tab that keeps it plays something else besides (a second player on its page): left alone.
                    if (wait.ElapsedMilliseconds > 8000) return "";
                    other = "";
                    read.Clear();
                    Thread.Sleep(1000);
                    continue;
                }
                // A browser never asked for its tabs before can say it has none for a moment: look again a little later.
                if (other.Length > 0 || !unread || wait.ElapsedMilliseconds > 8000) return other;
                Thread.Sleep(250);
            }
        }
        internal static string TabNames(string process) { return string.Join(" / ", BrowserWindows(process).SelectMany(w => Tabs(w).Select(t => t.Name).DefaultIfEmpty("[" + Title(w) + "]")).ToArray()); }
        internal static bool IsBrowser(string process) { return Browsers.Contains((process ?? "").ToLowerInvariant()); }

        // How well a tab's name (or a window's title) carries the media's title: 4 it's the title and at most the
        // site's name, 3 the title and then more, 2 the title running on, or its start cut short with "...", 1 the title is
        // somewhere inside (a search for it, say), 0 not there.
        static int TitleMatch(string name, string mediaTitle)
        {
            string title = Normalize(mediaTitle);
            string page = Normalize(PageTitle(name));
            if (title.Length < 2 || page.Length == 0) return 0;
            int at = FindWhole(page, title);
            if (at >= 0 && !page.Substring(0, at).Any(char.IsLetterOrDigit))   // a play mark or the like may come before it
            {
                string after = page.Substring(at + title.Length).Trim();
                if (after.Length == 0) return 4;
                if ("-|\u2013\u2014\u2022\u00b7".IndexOf(after[0]) < 0) return 2;
                return after.IndexOf(" - ", 1, StringComparison.Ordinal) < 0 && after.IndexOf(" | ", 1, StringComparison.Ordinal) < 0 ? 4 : 3;
            }
            if (at > 0) return title.Length >= 4 ? 1 : 0;
            string whole = PageTitle(name);
            int dots = whole.IndexOf('\u2026');
            if (dots < 0) dots = whole.IndexOf("...", StringComparison.Ordinal);
            if (dots < 0) return 0;
            string start = Normalize(whole.Substring(0, dots));
            return start.Length >= 20 && title.StartsWith(start, StringComparison.Ordinal) ? 2 : 0;
        }

        // Where a text stands in another as whole words ("Episode 1" isn't in "Episode 12"); -1 if nowhere.
        static int FindWhole(string text, string part)
        {
            if (part.Length == 0) return -1;
            for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + 1, StringComparison.Ordinal))
            {
                int end = at + part.Length;
                if (at > 0 && char.IsLetterOrDigit(text[at - 1]) && char.IsLetterOrDigit(part[0])) continue;
                if (end < text.Length && char.IsLetterOrDigit(text[end]) && char.IsLetterOrDigit(part[part.Length - 1])) continue;
                return at;
            }
            return -1;
        }

        // Most of the title's words are in the tab's name, and every number in it (episode 158 isn't episode 213).
        static bool SameWords(string title, string tab)
        {
            string t = Normalize(title), n = Normalize(tab);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t, "[0-9]+"))
                if (FindWhole(n, m.Value) < 0) return false;
            return Overlap(t, n) >= 60;
        }

        // Browsers add " - Audio playing" (or similar) to the name of a tab making sound. Where that starts; -1 if it isn't there.
        static int AudioPart(string name)
        {
            for (int at = name.LastIndexOf(" - ", StringComparison.Ordinal); at > 0; at = name.LastIndexOf(" - ", at - 1, StringComparison.Ordinal))
            {
                int end = name.IndexOf(" - ", at + 3, StringComparison.Ordinal);
                string part = (end < 0 ? name.Substring(at + 3) : name.Substring(at + 3, end - at - 3)).Trim();
                if (part.Length > 6 && part.Length <= 30 && part.StartsWith("audio", StringComparison.OrdinalIgnoreCase) && !char.IsLetterOrDigit(part[5])) return at;
            }
            return -1;
        }

        // A tab's name without what the browser adds (sound, memory use, asleep) and without "(3) ", a count of new messages.
        static string PageTitle(string name)
        {
            name = name ?? "";
            int cut = AudioPart(name);
            if (cut >= 0) name = name.Substring(0, cut);
            foreach (var extra in new[] { " - Memory usage", " - High memory usage", " - Discarded", " - Sleeping" })
            {
                int at = name.LastIndexOf(extra, StringComparison.OrdinalIgnoreCase);
                if (at > 0) name = name.Substring(0, at);
            }
            return System.Text.RegularExpressions.Regex.Replace(name, "^\\s*\\([0-9]+\\+?\\)\\s*", "");
        }

        static IUIAutomation automation;
        static int busy;

        public static void Start(MediaItem item)
        {
            if (item == null || Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                var t = new Thread(delegate()
                {
                    try { Program.Log("Media card: " + Go(item)); }
                    catch (Exception ex) { Program.Log("Media card: couldn't switch (" + ex.Message + ")."); }
                    finally { Interlocked.Exchange(ref busy, 0); }
                });
                t.IsBackground = true;
                t.Name = "Sound Mixer jump to media";
                t.SetApartmentState(ApartmentState.MTA);
                t.Start();
            }
            catch { Interlocked.Exchange(ref busy, 0); }
        }

        internal static string Go(MediaItem item)
        {
            var timer = Stopwatch.StartNew();
            string process = (item.Process ?? "").ToLowerInvariant();
            bool browser = Browsers.Contains(process);
            // The windows that carry the player's app id. For a web app in its own window or a Store app that's
            // the player's own window. Matching by the song's title only works while it plays (paused, the window
            // just says "YouTube Music"), and then the browser's main window came forward instead.
            // A browser's ordinary windows carry its app id too ("MSEdge", "Chrome", one per profile), so for a
            // browser these windows only narrow the search: the tab still has to be found and selected, or a
            // paused video behind a New Tab page brought the window forward on the New Tab page.
            var own = new List<IntPtr>();
            if (!string.IsNullOrEmpty(item.Id))
                foreach (var w in AllWindows())
                    if (string.Equals(Shortcut.WindowAumid(w), item.Id, StringComparison.OrdinalIgnoreCase)) own.Add(w);
            if (own.Count > 0 && !browser)
                return "brought the player's own window forward: " + (BringToFront(own[0]) ?? "Windows refused") + ".";
            if (!browser)
            {
                // Any other app: bring its window forward.
                var wins = process.Length > 0 ? BrowserWindows(process) : new List<IntPtr>();
                if (wins.Count == 0 && item.AppName.Length >= 3)
                    wins = AllWindows().Where(w => Title(w).IndexOf(item.AppName, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (wins.Count == 0) return "no window found for the player.";
                return "brought the player's window forward: " + (BringToFront(wins[0]) ?? "Windows refused") + ".";
            }

            // The player's own windows first (its profile, or its web app window), then the browser's others.
            var windows = BrowserWindows(process);
            var first = windows.Where(w => own.Contains(w)).ToList();
            foreach (var w in own) if (!first.Contains(w)) first.Add(w);
            var rest = windows.Where(w => !first.Contains(w)).ToList();
            if (first.Count + rest.Count == 0) return "no open " + process + " windows.";
            IntPtr fallback = first.Count > 0 ? first[0] : rest[0];
            if (automation == null) automation = CreateAutomation();
            if (automation == null) { BringToFront(fallback); return "UI Automation isn't available; brought the browser forward."; }
            // A web app, installed or with its own slider, has a window of its own, without tabs.
            if (first.Count > 0 && (WebApps.IsWebAppPlayer(item) || WebApps.IsSeparate(item)))
            {
                IntPtr mine = first.FirstOrDefault(w => TitleMatch(Title(w), item.Title) > 0);
                return "brought the player's own window forward: " + (BringToFront(mine != IntPtr.Zero ? mine : first[0]) ?? "Windows refused") + ".";
            }
            // A browser that was never asked for its tabs before can say it has none for a moment (seen with Chrome).
            // So while the title isn't found and some window gave no tabs, keep looking a little.
            var all = first.Concat(rest).ToList();
            int seen;
            bool unread;
            var wait = Stopwatch.StartNew();
            Tab best = FindTab(item, all, own, out seen, out unread);
            while (unread && (best == null || best.Score < 300) && wait.ElapsedMilliseconds < 2000)
            {
                // A window without tabs that shows the media itself: a web app's.
                foreach (var w in all)
                    if (TitleMatch(Title(w), item.Title) >= 3 && wait.ElapsedMilliseconds >= 600 && Tabs(w).Count == 0)
                        return "the player's window has no tabs; " + (BringToFront(w) ?? "Windows refused to bring it forward") + ".";
                Thread.Sleep(100);
                best = FindTab(item, all, own, out seen, out unread);
            }
            if (best == null)
            {
                BringToFront(fallback);
                return "none of " + seen + " tabs was surely the player's, so the browser was brought forward.";
            }
            string raised = BringToFront(best.Window);
            string how = Select(best);
            KeepFocusOffTabs(best.Window, 300);
            return "switched to the playing tab (" + (raised ?? "window not raised") + ", " + how + ", " + seen + " tabs, " + timer.ElapsedMilliseconds + " ms).";
        }

        // When the browser never shows a window: what its processes are doing, and the end of its own log
        // (chrome_debug.log in the profile folder, from --enable-logging), so the cause can be read from the report.
        static string StartupClues(string process, string dir)
        {
            var sb = new StringBuilder();
            try
            {
                foreach (var p in Process.GetProcessesByName(process))
                {
                    try
                    {
                        string cl = Procs.CommandLine((uint)p.Id);
                        int t = cl.IndexOf("--type=", StringComparison.OrdinalIgnoreCase);
                        string type = t < 0 ? "browser" : cl.Substring(t + 7).Split(' ')[0];
                        bool ours = cl.IndexOf(dir, StringComparison.OrdinalIgnoreCase) >= 0;
                        int waiting = 0, running = 0;
                        foreach (ProcessThread th in p.Threads) { if (th.ThreadState == System.Diagnostics.ThreadState.Wait) waiting++; else running++; }
                        sb.Append("\n    pid " + p.Id + " " + type + (ours ? " (test profile)" : "") + ", started " + p.StartTime.ToString("HH:mm:ss.fff")
                            + ", cpu " + Math.Round(p.TotalProcessorTime.TotalMilliseconds) + " ms, threads " + running + " running/" + waiting + " waiting, responding " + p.Responding);
                    }
                    catch (Exception ex) { sb.Append("\n    pid " + p.Id + ": " + ex.Message); }
                }
                string log = Path.Combine(Path.Combine(dir, "profile"), "chrome_debug.log");
                if (File.Exists(log))
                {
                    string[] lines;
                    using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var rd = new StreamReader(fs)) lines = rd.ReadToEnd().Split('\n');
                    sb.Append("\n    chrome_debug.log (" + lines.Length + " lines), last ones:");
                    for (int i = Math.Max(0, lines.Length - 40); i < lines.Length; i++) if (lines[i].Trim().Length > 0) sb.Append("\n      " + lines[i].TrimEnd());
                }
                else sb.Append("\n    no chrome_debug.log");
            }
            catch (Exception ex) { sb.Append("\n    (couldn't look: " + ex.Message + ")"); }
            return sb.ToString();
        }

        class Tab { public IUIAutomationElement Element; public string Name = ""; public IntPtr Window; public int Score; public bool Own, Front; }

        // ---- like and dislike, with the player's own buttons
        // Windows' media controls carry no like or dislike, so the card reads the app's own buttons with UI
        // Automation (the way a screen reader does), shows whether the song is liked, and presses them without
        // bringing the window forward. Each service is matched by name, and only its exact button names count, so a
        // button elsewhere on the page ("Like this comment") is never pressed. The last match in page order wins: the
        // player bar comes after the lists in these apps. A browser only shows the tab in front, so a player in a
        // background tab gets no buttons.
        const int TogglePattern = 10015, ToggleStateProperty = 30086;
        internal class LikeRule
        {
            public string Service, Kind;
            public string[] Match, Processes, Like, Liked, Dislike, Disliked, LockedWhenOn;
            public bool Prefix;
        }
        internal static readonly LikeRule[] LikeRules = {
            new LikeRule { Service = "YouTube Music", Kind = "thumbs", Match = new[] { "youtube music", "music.youtube" }, Processes = new string[0],
                           Like = new[] { "like" }, Liked = new string[0], Dislike = new[] { "dislike" }, Disliked = new string[0], LockedWhenOn = new string[0] },
            new LikeRule { Service = "YouTube", Kind = "thumbs", Match = new[] { "- youtube" }, Processes = new string[0], Prefix = true,
                           Like = new[] { "like this video" }, Liked = new string[0], Dislike = new[] { "dislike this video" }, Disliked = new string[0], LockedWhenOn = new string[0] },
            new LikeRule { Service = "Spotify", Kind = "heart", Match = new[] { "spotify" }, Processes = new[] { "spotify" },
                           Like = new[] { "add to liked songs", "save to your liked songs" }, Liked = new[] { "remove from liked songs", "remove from your liked songs" },
                           Dislike = new string[0], Disliked = new string[0], LockedWhenOn = new[] { "add to playlist" } },
            new LikeRule { Service = "Pandora", Kind = "thumbs", Match = new[] { "pandora" }, Processes = new[] { "pandora" },
                           Like = new[] { "thumb up" }, Liked = new string[0], Dislike = new[] { "thumb down" }, Disliked = new string[0], LockedWhenOn = new string[0] },
            new LikeRule { Service = "Deezer", Kind = "heart", Match = new[] { "deezer" }, Processes = new[] { "deezer" },
                           Like = new[] { "add to favourite tracks", "add to favorite tracks" }, Liked = new[] { "remove from favourite tracks", "remove from favorite tracks" }, // spelling-ok: Deezer's own button names
                           Dislike = new string[0], Disliked = new string[0], LockedWhenOn = new string[0] },
            new LikeRule { Service = "TIDAL", Kind = "heart", Match = new[] { "tidal" }, Processes = new[] { "tidal" },
                           Like = new[] { "add to my collection", "add to favorites" }, Liked = new[] { "remove from my collection", "remove from favorites" },
                           Dislike = new string[0], Disliked = new string[0], LockedWhenOn = new string[0] },
            new LikeRule { Service = "SoundCloud", Kind = "heart", Match = new[] { "soundcloud" }, Processes = new string[0],
                           Like = new[] { "like" }, Liked = new[] { "liked", "unlike" }, Dislike = new string[0], Disliked = new string[0], LockedWhenOn = new string[0] },
        };

        internal class LikeInfo { public string Kind = "", Service = ""; public bool CanLike, CanDislike, Liked, Disliked, Locked, CanShuffle, ShuffleOn; }

        // The window the player's buttons are in, and its title (for telling the service).
        static IntPtr PlayerWindow(MediaItem item)
        {
            string process = (item.Process ?? "").ToLowerInvariant();
            bool browser = Browsers.Contains(process);
            if (browser)
            {
                IntPtr w = FrontWindow(item);
                if (w != IntPtr.Zero) return w;
                // A web app in a window of its own carries an app id of its own (not the browser's plain one).
                string id = item.Id ?? "";
                if (id.IndexOf('_') < 0 && id.IndexOf('!') < 0) return IntPtr.Zero;
                foreach (var x in BrowserWindows(process))
                    if (string.Equals(Shortcut.WindowAumid(x), id, StringComparison.OrdinalIgnoreCase)) return x;
                return IntPtr.Zero;
            }
            if (!string.IsNullOrEmpty(item.Id))
                foreach (var x in AllWindows())
                    if (string.Equals(Shortcut.WindowAumid(x), item.Id, StringComparison.OrdinalIgnoreCase)) return x;
            return process.Length > 0 ? BrowserWindows(process).FirstOrDefault() : IntPtr.Zero;
        }

        internal static LikeRule RuleFor(MediaItem item, string windowTitle)
        {
            string process = (item.Process ?? "").ToLowerInvariant();
            string text = ((windowTitle ?? "") + " | " + (item.AppName ?? "") + " | " + (item.Id ?? "")).ToLowerInvariant();
            foreach (var r in LikeRules)
                if (r.Processes.Contains(process) || r.Match.Any(m => m == "- youtube" ? (windowTitle ?? "").ToLowerInvariant().Contains(m) && !text.Contains("youtube music") : text.Contains(m)))
                    return r;
            return null;
        }

        static bool NameIs(string name, string[] list, bool prefix)
        {
            foreach (var n in list) if (prefix ? name.StartsWith(n, StringComparison.Ordinal) : name == n) return true;
            return false;
        }

        class Found { public IUIAutomationElement Element; public string Name = ""; public bool On, Dislike; }

        // Walks the window, page included, in page order, and keeps the last like-family and dislike-family button.
        // The page's own shuffle button (YouTube Music's player bar says just "Shuffle"; Spotify "Enable shuffle" or
        // "Disable shuffle"). Not "Shuffle play" and the like, which start a list rather than shuffle what's playing.
        static readonly string[] ShuffleNames = { "shuffle", "enable shuffle", "disable shuffle", "turn on shuffle", "turn off shuffle", "shuffle on", "shuffle off" };
        static readonly string[] ShuffleOnNames = { "disable shuffle", "turn off shuffle", "shuffle on" };

        static void FindLikeButtons(IUIAutomation ua, IntPtr window, LikeRule r, out Found like, out Found dislike)
        {
            Found shuffle;
            FindLikeButtons(ua, window, r, out like, out dislike, out shuffle);
        }

        static void FindLikeButtons(IUIAutomation ua, IntPtr window, LikeRule r, out Found like, out Found dislike, out Found shuffle)
        {
            like = dislike = shuffle = null;
            var req = ua.CreateCacheRequest();
            req.AddProperty(NameProperty);
            req.AddProperty(ControlTypeProperty);
            req.AddProperty(EnabledProperty);
            req.AddProperty(AriaProperty);
            req.AddProperty(ToggleStateProperty);
            req.put_TreeScope(1 | 2);
            // True page order (depth first, each element looked at when it is reached): a browser leaves plain
            // containers out of the tree, so buttons in an unnamed <div> sit higher up than ones in a list, and looking
            // at all of an element's children before going deeper would put them out of order.
            var stack = new Stack<IUIAutomationElement>();
            stack.Push(null);
            // The first look at a browser window makes it build its page tree for UI Automation, which can take longer
            // than UI Automation waits (it then throws a timeout): that's "nothing found yet", and the caller looks again.
            IUIAutomationElement root;
            try { root = ua.ElementFromHandle(window); }
            catch (Exception ex) { LastWalk = "window not readable yet (" + ex.Message + ")"; return; }
            if (root == null) { LastWalk = "window not readable yet"; return; }
            int looked = 0;
            var buttons = new List<string>();
            var t = Stopwatch.StartNew();
            bool first = true;
            while (stack.Count > 0 && looked < 12000 && t.ElapsedMilliseconds < 2500)
            {
                var el = stack.Pop();
                if (!first)
                {
                    try
                    {
                        object ty = el.GetCachedPropertyValue(ControlTypeProperty);
                        int type = ty is int ? (int)ty : 0;
                        if (type == TButton || type == TCheckBox || type == THyperlink)
                        {
                            string name = (el.GetCachedPropertyValue(NameProperty) as string ?? "").Trim().ToLowerInvariant();
                            object st = el.GetCachedPropertyValue(ToggleStateProperty);
                            string aria = (el.GetCachedPropertyValue(AriaProperty) as string ?? "").ToLowerInvariant();
                            bool on = (st is int && (int)st == 1) || aria.Contains("pressed=true") || aria.Contains("checked=true");
                            if (buttons.Count < 16) buttons.Add(name + (on ? "*" : ""));
                            if (NameIs(name, ShuffleNames, false))
                            {
                                object sen = el.GetCachedPropertyValue(EnabledProperty);
                                if (!(sen is bool && !(bool)sen)) shuffle = new Found { Element = el, Name = name, On = on || NameIs(name, ShuffleOnNames, false) };
                                continue;
                            }
                            bool isLike = NameIs(name, r.Like, r.Prefix) || NameIs(name, r.Liked, r.Prefix) || NameIs(name, r.LockedWhenOn, false);
                            bool isDislike = !isLike && (NameIs(name, r.Dislike, r.Prefix) || NameIs(name, r.Disliked, r.Prefix));
                            if (isLike || isDislike)
                            {
                                object en = el.GetCachedPropertyValue(EnabledProperty);
                                if (en is bool && !(bool)en) continue;
                                // "Add to playlist" only says liked when it's switched on (Spotify, once a song is saved).
                                if (NameIs(name, r.LockedWhenOn, false) && !on) continue;
                                var f = new Found { Element = el, Name = name, On = on, Dislike = isDislike };
                                if (isDislike) dislike = f; else like = f;
                            }
                            continue;
                        }
                        if (type == TText || type == TImage || type == TEdit || type == TSlider || type == TScrollBar || type == TProgressBar) continue;
                    }
                    catch { continue; }
                }
                IUIAutomationElementArray kids;
                try { kids = (first ? root : el).BuildUpdatedCache(req).GetCachedChildren(); } catch { first = false; continue; }
                first = false;
                if (kids == null) continue;
                int count = 0;
                try { count = kids.get_Length(); } catch { }
                looked += count;
                for (int i = count - 1; i >= 0; i--)
                    try { stack.Push(kids.GetElement(i)); } catch { }
            }
            LastWalk = looked + " elements in " + t.ElapsedMilliseconds + " ms; buttons: " + string.Join(", ", buttons.ToArray());
        }
        internal static string LastWalk = "";

        static readonly object likeLock = new object();
        static IUIAutomation likeAutomation;

        // What the player's own like and dislike buttons say right now (null: none reachable).
        internal static LikeInfo ReadLikes(MediaItem item)
        {
            IntPtr w = PlayerWindow(item);
            if (w == IntPtr.Zero) return null;
            var r = RuleFor(item, Title(w));
            if (r == null) return null;
            lock (likeLock)
            {
                if (likeAutomation == null) likeAutomation = CreateAutomation();
                if (likeAutomation == null) return null;
                Found like, dislike, shuffle;
                FindLikeButtons(likeAutomation, w, r, out like, out dislike, out shuffle);
                if (like == null && dislike == null && shuffle == null) return null;
                var info = new LikeInfo { Kind = r.Kind, Service = r.Service };
                if (shuffle != null) { info.CanShuffle = true; info.ShuffleOn = shuffle.On; }
                if (like != null)
                {
                    info.CanLike = true;
                    info.Locked = NameIs(like.Name, r.LockedWhenOn, false);
                    info.Liked = info.Locked || NameIs(like.Name, r.Liked, r.Prefix) || like.On;
                }
                if (dislike != null)
                {
                    info.CanDislike = true;
                    info.Disliked = NameIs(dislike.Name, r.Disliked, r.Prefix) || dislike.On;
                }
                return info;
            }
        }

        // Presses the player's own like (or dislike) button.
        internal static string PressLike(MediaItem item, bool dislike)
        {
            IntPtr w = PlayerWindow(item);
            if (w == IntPtr.Zero) return "the player's window (or its tab) isn't reachable.";
            var r = RuleFor(item, Title(w));
            if (r == null) return "no like buttons known for this player.";
            lock (likeLock)
            {
                if (likeAutomation == null) likeAutomation = CreateAutomation();
                if (likeAutomation == null) return "UI Automation isn't available.";
                Found like, dis;
                FindLikeButtons(likeAutomation, w, r, out like, out dis);
                var b = dislike ? dis : like;
                if (b == null) return "the " + r.Service + " " + (dislike ? "dislike" : "like") + " button wasn't found.";
                if (!dislike && NameIs(b.Name, r.LockedWhenOn, false)) return "already in liked songs; " + r.Service + " removes it only from its own window.";
                IntPtr front = GetForegroundWindow();
                try { return PressFound(b, r) + KeepFront(front); }
                catch (Exception ex) { return "the button didn't work (" + ex.Message + ")." + KeepFront(front); }
            }
        }

        // Presses the page's own shuffle button (for players that don't offer shuffle to Windows).
        internal static string PressShuffle(MediaItem item)
        {
            IntPtr w = PlayerWindow(item);
            if (w == IntPtr.Zero) return "the player's window (or its tab) isn't reachable.";
            var r = RuleFor(item, Title(w));
            if (r == null) return "no buttons known for this player.";
            lock (likeLock)
            {
                if (likeAutomation == null) likeAutomation = CreateAutomation();
                if (likeAutomation == null) return "UI Automation isn't available.";
                Found like, dis, shuffle;
                FindLikeButtons(likeAutomation, w, r, out like, out dis, out shuffle);
                if (shuffle == null) return "the " + r.Service + " shuffle button wasn't found.";
                IntPtr front = GetForegroundWindow();
                try { return PressFound(shuffle, r) + KeepFront(front); }
                catch (Exception ex) { return "the button didn't work (" + ex.Message + ")." + KeepFront(front); }
            }
        }

        // A browser may bring its window forward when its button is pressed; put back whatever was in front (the
        // mixer), so the mixer stays open.
        static string KeepFront(IntPtr front) { return KeepFront(front, "It"); }

        static string KeepFront(IntPtr front, string what)
        {
            if (front == IntPtr.Zero) return "";
            for (int i = 0; i < 6; i++)
            {
                Thread.Sleep(50);
                if (GetForegroundWindow() != front) return " " + what + " pulled its window forward; the mixer was put back in front (" + (BringToFront(front) ?? "Windows refused") + ").";
            }
            return "";
        }

        static string PressFound(Found b, LikeRule r)
        {
            {
                var inv = b.Element.GetCurrentPattern(InvokePattern) as IUIAutomationInvokePattern;
                if (inv != null) { inv.Invoke(); return "pressed " + r.Service + "'s \"" + b.Name + "\" button."; }
                var tog = b.Element.GetCurrentPattern(TogglePattern) as IUIAutomationTogglePattern;
                if (tog != null) { tog.Toggle(); return "toggled " + r.Service + "'s \"" + b.Name + "\" button."; }
                var legacy = b.Element.GetCurrentPattern(LegacyPattern) as IUIAutomationLegacyIAccessiblePattern;
                if (legacy != null) { legacy.DoDefaultAction(); return "pressed " + r.Service + "'s \"" + b.Name + "\" button (default action)."; }
                return "the button couldn't be pressed.";
            }
        }

        // Self-test: a page with YouTube Music's player bar buttons (and a liked "Like" in a list above it, which
        // must be ignored). The card must read "not liked", press Like, and then read "liked", all with the window
        // minimized.
        internal static string LikeSelfCheck(string exe)
        {
            string dir = Path.Combine(Path.GetTempPath(), "oyster-like-test");
            string process = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            var sb = new StringBuilder();
            try
            {
                Directory.CreateDirectory(dir);
                string a = Path.Combine(dir, "ytm.html");
                const string tg = "onclick=\"this.setAttribute('aria-pressed', this.getAttribute('aria-pressed')=='true'?'false':'true')\"";
                File.WriteAllText(a, "<!doctype html><title>Like Sample Song - YouTube Music</title>" +
                    "<ul><li>Older song <button aria-label=\"Like\" aria-pressed=\"true\">+</button></li></ul>" +
                    "<p>Comment <button aria-label=\"Like this comment\">+</button></p>" +
                    "<div id=player-bar><button aria-label=\"Dislike\" aria-pressed=\"false\" " + tg + ">-</button>" +
                    "<button aria-label=\"Like\" aria-pressed=\"false\" " + tg + ">+</button><button aria-label=\"Shuffle\">~</button></div>");
                string common = "--user-data-dir=\"" + Path.Combine(dir, "profile") + "\" --no-first-run --no-default-browser-check --new-window --disable-gpu --disable-extensions --disable-background-networking ";
                string likeArgs = common + "\"" + new Uri(a).AbsoluteUri + "\"";
                Process.Start(exe, likeArgs);
                IntPtr win = IntPtr.Zero;
                var wait = Stopwatch.StartNew();
                while (win == IntPtr.Zero && wait.ElapsedMilliseconds < 60000)
                {
                    Thread.Sleep(500);
                    foreach (var w in BrowserWindows(process))
                        if (Title(w).IndexOf("Like Sample Song", StringComparison.OrdinalIgnoreCase) >= 0) { win = w; break; }
                }
                if (win == IntPtr.Zero) return "FAILED: test window not found";
                Thread.Sleep(1200);
                var item = new MediaItem { Process = process, Id = Shortcut.WindowAumid(win), Title = "Like Sample Song", AppName = "Browser" };
                Func<LikeInfo, string> d = i => i == null ? "nothing" : i.Service + " " + i.Kind + (i.CanLike ? " like" : "") + (i.CanDislike ? " dislike" : "") + (i.Liked ? " LIKED" : "") + (i.Disliked ? " DISLIKED" : "") + (i.CanShuffle ? " shuffle" : "");
                // Open on screen: read, press Like, read again. Then minimized: press Dislike, read again.
                LikeInfo before = null, after = null, minBefore = null, minAfter = null, restored = null; string said = "", said2 = "", walk1 = "", walk2 = "";
                var t = new Thread(delegate()
                {
                    try
                    {
                        // The browser builds its page tree for UI Automation on the first look: give it a moment.
                        for (int i = 0; i < 10 && before == null; i++) { before = ReadLikes(item); if (before == null) Thread.Sleep(400); }
                        walk1 = LastWalk;
                        said = PressLike(item, false);
                        for (int i = 0; i < 10 && (after == null || !after.Liked); i++) { Thread.Sleep(300); after = ReadLikes(item); }
                        ShowWindow(win, 6); // minimize
                        Thread.Sleep(1500);
                        minBefore = ReadLikes(item);
                        said2 = PressLike(item, true);
                        for (int i = 0; i < 10 && (minAfter == null || !minAfter.Disliked); i++) { Thread.Sleep(300); minAfter = ReadLikes(item); }
                        walk2 = LastWalk;
                        // Did the press land? A minimized browser may not update what it shows UI Automation until
                        // it's back on screen, so look again once it is.
                        ShowWindow(win, 9);
                        for (int i = 0; i < 10 && (restored == null || !restored.Disliked); i++) { Thread.Sleep(300); restored = ReadLikes(item); }
                    }
                    catch (Exception ex) { said = "error " + ex.Message; }
                });
                t.SetApartmentState(ApartmentState.MTA);
                t.Start();
                t.Join(45000);
                bool ok = before != null && before.Service == "YouTube Music" && before.CanLike && before.CanDislike && before.CanShuffle && !before.Liked && after != null && after.Liked && !after.Disliked;
                // The test page doesn't clear Like when Dislike is pressed (YouTube Music does), so only Dislike is checked.
                bool okMin = minBefore != null && minBefore.Liked && restored != null && restored.Disliked;
                sb.Append((ok && okMin ? "ok" : "FAILED") + " (on screen: " + d(before) + "; " + said + " then " + d(after) + " [" + walk1 + "]; minimized: " + d(minBefore) + "; " + said2 + " then " + d(minAfter) + " while minimized, " + d(restored) + " back on screen [" + walk2 + "])");
            }
            catch (Exception ex) { sb.Append("FAILED: " + ex.Message); }
            finally
            {
                foreach (var p in Process.GetProcessesByName(process))
                    try { if (Procs.CommandLine((uint)p.Id).IndexOf(dir, StringComparison.OrdinalIgnoreCase) >= 0) p.Kill(); } catch { }
                Thread.Sleep(1500);
                try { Directory.Delete(dir, true); } catch { }
            }
            return sb.ToString();
        }

        // Self-test: a play press the player said yes to and didn't start (a sleeping Edge tab). A real browser window
        // with the paused "video" tab behind another page, and a window of Sound Mixer's own in front, as the mixer is.
        // The whole resume runs with a player that never starts. It fails if the window in front changes even for a
        // moment (watched every few milliseconds), if the browser's tab or place in the stack of windows changes, or
        // if anything but the player's media controls was used.
        internal static string ResumeSelfCheck(string exe)
        {
            string dir = Path.Combine(Path.GetTempPath(), "oyster-resume-test");
            string process = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            var sb = new StringBuilder();
            System.Windows.Forms.Form stand = null;
            try
            {
                Directory.CreateDirectory(dir);
                string a = Path.Combine(dir, "other.html"), b = Path.Combine(dir, "video.html");
                File.WriteAllText(a, "<!doctype html><title>Some Other Page</title><p>other");
                File.WriteAllText(b, "<!doctype html><title>Video Sample Title - YouTube</title><button aria-label=\"Play (k)\" onclick=\"document.title='PLAYED'\">&gt;</button>");
                string common = "--user-data-dir=\"" + Path.Combine(dir, "profile") + "\" --no-first-run --no-default-browser-check --disable-features=msEdgeTabPreview ";
                Process.Start(exe, common + "\"" + new Uri(a).AbsoluteUri + "\" \"" + new Uri(b).AbsoluteUri + "\"");
                IntPtr win = IntPtr.Zero;
                var wait = Stopwatch.StartNew();
                while (win == IntPtr.Zero && wait.ElapsedMilliseconds < 20000)
                {
                    Thread.Sleep(500);
                    foreach (var w in BrowserWindows(process))
                        if (Title(w).IndexOf("Some Other Page", StringComparison.OrdinalIgnoreCase) >= 0) { win = w; break; }
                }
                if (win == IntPtr.Zero) return "FAILED: test window not found";
                Thread.Sleep(1500);
                IntPtr otherWin = IntPtr.Zero;
                var ready = new ManualResetEvent(false);
                var ui = new Thread(delegate()
                {
                    try
                    {
                        stand = new System.Windows.Forms.Form { Text = "Oyster resume test", Width = 420, Height = 300, StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen };
                        stand.Shown += delegate { ready.Set(); };
                        System.Windows.Forms.Application.Run(stand);
                    }
                    catch { ready.Set(); }
                });
                ui.IsBackground = true;
                ui.SetApartmentState(ApartmentState.STA);
                ui.Start();
                ready.WaitOne(8000);
                if (stand == null) return "FAILED: couldn't open a window to put in front";
                otherWin = (IntPtr)stand.Invoke(new Func<IntPtr>(() => stand.Handle));
                BringToFront(otherWin);
                Thread.Sleep(800);
                IntPtr frontBefore = GetForegroundWindow();
                if (frontBefore != otherWin) return "FAILED: the test window couldn't be put in front (in front: " + Title(frontBefore) + ")";
                IntPtr aboveBefore = GetWindow(win, 3);
                string titleBefore = Title(win);
                // Watch the window in front every few milliseconds for the whole resume.
                var changes = new List<string>();
                bool watching = true;
                var watch = new Thread(delegate()
                {
                    while (watching)
                    {
                        IntPtr f = GetForegroundWindow();
                        if (f != frontBefore && changes.Count < 5) changes.Add(Title(f));
                        Thread.Sleep(3);
                    }
                });
                watch.IsBackground = true;
                watch.Start();
                int plays = 0, toggles = 0;
                string said = NowPlaying.ResumeQuietly(delegate { return false; }, delegate { return true; },
                    delegate { plays++; return true; }, delegate { toggles++; return true; }, 700);
                Thread.Sleep(1500);   // anything started late would show by now
                watching = false;
                watch.Join(1000);
                string titleAfter = Title(win);
                IntPtr aboveAfter = GetWindow(win, 3);
                bool frontOk = changes.Count == 0 && GetForegroundWindow() == frontBefore;
                bool tabOk = titleAfter == titleBefore;
                bool placeOk = aboveAfter == aboveBefore && !IsIconic(win);
                bool asked = plays == 1 && toggles == 1;
                bool ok = frontOk && tabOk && placeOk && asked;
                sb.Append((ok ? "ok" : "FAILED") + " (" + said + " Window in front " + (frontOk ? "never changed" : "CHANGED to: " + string.Join(", ", changes.ToArray())) +
                          "; browser shows " + titleAfter + (tabOk ? "" : " (WAS " + titleBefore + ")") + "; its place " + (placeOk ? "unchanged" : "CHANGED") +
                          "; asked to play " + plays + "x, toggle " + toggles + "x)");
            }
            catch (Exception ex) { sb.Append("FAILED: " + ex.Message); }
            finally
            {
                try { if (stand != null) stand.Invoke(new Action(() => stand.Close())); } catch { }
                foreach (var p in Process.GetProcessesByName(process))
                    try { if (Procs.CommandLine((uint)p.Id).IndexOf(dir, StringComparison.OrdinalIgnoreCase) >= 0) p.Kill(); } catch { }
                Thread.Sleep(1500);
                try { Directory.Delete(dir, true); } catch { }
            }
            return sb.ToString();
        }

        // Self-test: a real browser window with a paused "video" tab behind a newer tab, minimized. Clicking the
        // card must bring the window back on the video's tab, not on the newer one (the window carries the same
        // app id Windows' media controls report for the browser, so it used to count as "the player's own window").
        // Which tab is picked, from made-up tab names. "" when all is well.
        static string PickCheck()
        {
            var bad = new List<string>();
            Action<string, MediaItem, int, string[]> check = delegate(string what, MediaItem item, int want, string[] names)
            {
                var tabs = names.Select(n => new Tab { Name = n }).ToList();
                var got = Pick(item, tabs);
                int at = got == null ? -1 : tabs.IndexOf(got);
                if (at != want) bad.Add(what + ": picked " + at + " instead of " + want);
            };
            const string show = "Stavvy's World", ep = "Stavvy's World #158 - Beck Bennett | Full Episode", other = "Stavvy's World #213 - Someone Else | Full Episode - YouTube";
            var paused = new MediaItem { Title = ep, Artist = show };
            var playing = new MediaItem { Title = ep, Artist = show, Playing = true };
            check("two episodes", paused, 1, new[] { other, ep + " - YouTube" });
            check("two episodes, the other one making sound", paused, 1, new[] { other + " - Audio playing", ep + " - YouTube" });
            check("two episodes, playing", playing, 1, new[] { other + " - Audio playing", "(3) " + ep + " - YouTube - Audio playing - Memory usage - 312 MB" });
            check("a search for the episode", paused, 1, new[] { ep + " episode notes - Search", ep + " - YouTube" });
            check("the same video twice, playing", playing, 1, new[] { ep + " - YouTube", ep + " - YouTube - Audio playing" });
            check("the same video twice, paused", paused, 1, new[] { ep + " - YouTube - Audio playing", ep + " - YouTube" });
            check("only the other episode is open", paused, -1, new[] { other, "New Tab" });
            check("episode 1 and 12", new MediaItem { Title = "Sample Show Episode 1", Artist = "Sample Show" }, 1, new[] { "Sample Show Episode 12 - YouTube", "Sample Show Episode 1 - YouTube" });
            check("a site that names its tab by the channel", new MediaItem { Title = "Ranked all night", Artist = "SomeStreamer" }, 1, new[] { "New Tab", "SomeStreamer - Twitch" });
            check("a site with its own title, playing", new MediaItem { Title = "Track", Artist = "Band", Playing = true }, 1, new[] { "News", "My radio - Audio playing" });
            check("two that could be it", new MediaItem { Title = "Track", Artist = "Band", Playing = true }, -1, new[] { "My radio - Audio playing", "Other radio - Audio playing" });
            check("an audiobook page", new MediaItem { Title = "Track", Artist = "Band", Playing = true }, -1, new[] { "Shop - Audiobooks", "News" });
            return string.Join("; ", bad.ToArray());
        }

        internal static string SelfCheck(string exe)
        {
            string dir = Path.Combine(Path.GetTempPath(), "oyster-tabjump-test");
            string process = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            var sb = new StringBuilder();
            try
            {
                Directory.CreateDirectory(dir);
                string picks = PickCheck();
                if (picks.Length > 0) return "FAILED: " + picks;
                string a = Path.Combine(dir, "video.html"), b = Path.Combine(dir, "other.html"), c = Path.Combine(dir, "episode.html");
                File.WriteAllText(a, "<!doctype html><title>Sample Show #158 - First Guest | Full Episode - YouTube</title><p>video");
                File.WriteAllText(c, "<!doctype html><title>Sample Show #213 - Second Guest | Full Episode - YouTube</title><p>other episode");
                File.WriteAllText(b, "<!doctype html><title>Some Other Page</title><p>other");
                string common = "--user-data-dir=\"" + Path.Combine(dir, "profile") + "\" --no-first-run --no-default-browser-check --disable-features=msEdgeTabPreview --enable-logging --v=1 --disable-gpu --disable-extensions --disable-background-networking ";
                // One window, two tabs: the browser shows the first address it's given, the video waits behind it.
                string jumpArgs = common + "\"" + new Uri(b).AbsoluteUri + "\" \"" + new Uri(a).AbsoluteUri + "\"";
                Process.Start(exe, jumpArgs);
                IntPtr win = IntPtr.Zero;
                var wait = Stopwatch.StartNew();
                string titles = "";
                while (win == IntPtr.Zero && wait.ElapsedMilliseconds < 60000)
                {
                    Thread.Sleep(500);
                    titles = "";
                    foreach (var w in BrowserWindows(process))
                    {
                        string tt = Title(w);
                        titles += "[" + tt + "] ";
                        if (tt.IndexOf("Some Other Page", StringComparison.OrdinalIgnoreCase) >= 0) { win = w; break; }
                    }
                }
                if (win == IntPtr.Zero) return "FAILED: test window not found; " + process + " windows: " + titles + StartupClues(process, dir);
                Thread.Sleep(1500); // let the second tab finish loading
                // A second window, in front, with another episode of the same show: it must not be taken for the card's one.
                Process.Start(exe, common + "--new-window \"" + new Uri(c).AbsoluteUri + "\"");
                IntPtr second = IntPtr.Zero;
                wait.Restart();
                while (second == IntPtr.Zero && wait.ElapsedMilliseconds < 30000)
                {
                    Thread.Sleep(300);
                    second = BrowserWindows(process).FirstOrDefault(w => Title(w).IndexOf("Sample Show #213", StringComparison.Ordinal) >= 0);
                }
                if (second == IntPtr.Zero) return "FAILED: the second test window wasn't found";
                ShowWindow(win, 6); // minimize
                Thread.Sleep(800);
                string id = Shortcut.WindowAumid(win);
                var item = new MediaItem { Process = process, Id = id, Title = "Sample Show #158 - First Guest | Full Episode", Artist = "Sample Show", AppName = "Browser" };
                string said = "";
                var t = new Thread(delegate() { try { said = Go(item); } catch (Exception ex) { said = "error " + ex.Message; } });
                t.SetApartmentState(ApartmentState.MTA);
                t.Start();
                t.Join(15000);
                Thread.Sleep(1000);
                string now = Title(win);
                bool ok = now.IndexOf("Sample Show #158", StringComparison.OrdinalIgnoreCase) >= 0 && !IsIconic(win) && GetForegroundWindow() != second;
                sb.Append((ok ? "ok" : "FAILED") + " (window app id \"" + id + "\", " + said + " window now: " + now + (IsIconic(win) ? ", still minimized" : "") + ")");
            }
            catch (Exception ex) { sb.Append("FAILED: " + ex.Message); }
            finally
            {
                foreach (var p in Process.GetProcessesByName(process))
                    try { if (Procs.CommandLine((uint)p.Id).IndexOf(dir, StringComparison.OrdinalIgnoreCase) >= 0) p.Kill(); } catch { }
                Thread.Sleep(1500);
                try { Directory.Delete(dir, true); } catch { }
            }
            return sb.ToString();
        }

        // The address in a browser window's address bar ("" if none could be read). The page itself isn't walked:
        // the bar is part of the browser's own frame, a few levels down.
        static IUIAutomation addressAutomation;
        internal static string AddressOf(IntPtr window)
        {
            const int ValueProperty = 30045;
            lock (likeLock)
            {
                if (addressAutomation == null) addressAutomation = CreateAutomation();
                var ua = addressAutomation;
                if (ua == null) return "";
                var req = ua.CreateCacheRequest();
                req.AddProperty(NameProperty);
                req.AddProperty(ControlTypeProperty);
                req.put_TreeScope(1 | 2);
                var queue = new Queue<IUIAutomationElement>();
                IUIAutomationElement root;
                try { root = ua.ElementFromHandle(window); } catch { return ""; }
                if (root == null) return "";
                queue.Enqueue(root);
                int looked = 0;
                IUIAutomationElement firstEdit = null;
                var t = Stopwatch.StartNew();
                while (queue.Count > 0 && looked < 3000 && t.ElapsedMilliseconds < 1500)
                {
                    var el = queue.Dequeue();
                    IUIAutomationElementArray kids;
                    try { kids = el.BuildUpdatedCache(req).GetCachedChildren(); } catch { continue; }
                    if (kids == null) continue;
                    int n = 0;
                    try { n = kids.get_Length(); } catch { }
                    looked += n;
                    for (int i = 0; i < n; i++)
                    {
                        IUIAutomationElement k;
                        try { k = kids.GetElement(i); } catch { continue; }
                        object ty = null;
                        try { ty = k.GetCachedPropertyValue(ControlTypeProperty); } catch { }
                        int type = ty is int ? (int)ty : 0;
                        if (type == TDocument) continue;   // the page: not where the address is
                        if (type == TEdit)
                        {
                            string name = "";
                            try { name = (k.GetCachedPropertyValue(NameProperty) as string ?? "").ToLowerInvariant(); } catch { }
                            if (name.Contains("address")) return ValueOf(k, ValueProperty);
                            if (firstEdit == null) firstEdit = k;
                            continue;
                        }
                        queue.Enqueue(k);
                    }
                }
                return firstEdit != null ? ValueOf(firstEdit, ValueProperty) : "";
            }
        }

        static string ValueOf(IUIAutomationElement el, int prop)
        {
            try { return (el.GetCurrentPropertyValue(prop) as string ?? "").Trim(); } catch { return ""; }
        }

        static IUIAutomation CreateAutomation()
        {
            foreach (var id in new[] { "e22ad333-b25f-460c-83d0-0581107395c9", "ff48dba4-60ef-4201-aa87-54103eef594e" })
            {
                try
                {
                    var r = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(id))) as IUIAutomation;
                    if (r != null) return r;
                }
                catch { }
            }
            return null;
        }

        static string ProcessName(uint pid)
        {
            try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return ""; }
        }

        static List<IntPtr> AllWindows()
        {
            var list = new List<IntPtr>();
            EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                if (IsWindowVisible(h) && GetWindowTextLength(h) > 0 && GetWindow(h, GW_OWNER) == IntPtr.Zero) list.Add(h);
                return true;
            };
            EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return list;
        }

        // Top-level windows of a program, front to back.
        static List<IntPtr> BrowserWindows(string process)
        {
            var names = new Dictionary<uint, string>();
            return AllWindows().Where(h =>
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                string n;
                if (!names.TryGetValue(pid, out n)) names[pid] = n = ProcessName(pid);
                return string.Equals(n, process, StringComparison.OrdinalIgnoreCase);
            }).ToList();
        }

        static string Title(IntPtr w)
        {
            int len = GetWindowTextLength(w);
            if (len <= 0) return "";
            var sb = new StringBuilder(len + 2);
            GetWindowText(w, sb, sb.Capacity);
            return sb.ToString();
        }

        static IUIAutomationCacheRequest ChildrenRequest()
        {
            var r = automation.CreateCacheRequest();
            r.AddProperty(NameProperty);
            r.AddProperty(ControlTypeProperty);
            r.put_TreeScope(1 | 2); // the element and its children
            return r;
        }

        static List<Tab> Tabs(IntPtr window)
        {
            var tabs = new List<Tab>();
            try
            {
                int budget = 800;
                Find(automation.ElementFromHandle(window), ChildrenRequest(), 0, ref budget, tabs, window);
            }
            catch { }
            return tabs;
        }

        static void Find(IUIAutomationElement el, IUIAutomationCacheRequest req, int depth, ref int budget, List<Tab> tabs, IntPtr window)
        {
            if (depth > 30 || budget <= 0) return;
            budget--;
            IUIAutomationElementArray kids;
            try { kids = el.BuildUpdatedCache(req).GetCachedChildren(); } catch { return; }
            if (kids == null) return;
            int count = 0;
            try { count = kids.get_Length(); } catch { }
            var containers = new List<IUIAutomationElement>();
            for (int i = 0; i < count; i++)
            {
                IUIAutomationElement kid;
                int type;
                string name;
                try
                {
                    kid = kids.GetElement(i);
                    object t = kid.GetCachedPropertyValue(ControlTypeProperty);
                    type = t is int ? (int)t : 0;
                    name = kid.GetCachedPropertyValue(NameProperty) as string ?? "";
                }
                catch { continue; }
                if (type == TTabItem) tabs.Add(new Tab { Element = kid, Name = name, Window = window });
                else if (CanHoldTabs(type)) containers.Add(kid);
            }
            foreach (var c in containers) Find(c, req, depth + 1, ref budget, tabs, window);
        }

        // Web pages (Document) and simple controls never contain the browser's own tabs.
        static bool CanHoldTabs(int t)
        {
            return t != TDocument && t != TButton && t != TSplitButton && t != TMenuItem && t != TText && t != TImage && t != TEdit && t != THyperlink &&
                   t != TCheckBox && t != TRadioButton && t != TSeparator && t != TScrollBar && t != TSlider && t != TProgressBar && t != TToolTip &&
                   t != TComboBox && t != TTabItem;
        }

        static int Overlap(string candidate, string tab)
        {
            var words = Words(candidate);
            if (words.Count < 3) return 0;
            var have = new HashSet<string>(Words(tab));
            return words.Count(w => have.Contains(w)) * 100 / words.Count;
        }

        static List<string> Words(string s)
        {
            var words = new List<string>();
            var sb = new StringBuilder();
            foreach (char ch in s)
            {
                if (char.IsLetterOrDigit(ch)) { sb.Append(ch); continue; }
                if (sb.Length >= 3) words.Add(sb.ToString());
                sb.Length = 0;
            }
            if (sb.Length >= 3) words.Add(sb.ToString());
            return words;
        }

        static string Normalize(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            bool space = false;
            foreach (char raw in s)
            {
                // Invisible marks (Edge puts one in its own name) aren't part of a title.
                if (char.GetUnicodeCategory(raw) == System.Globalization.UnicodeCategory.Format) continue;
                char ch = char.ToLowerInvariant(raw);
                if (char.IsWhiteSpace(ch)) { space = true; continue; }
                if (space && sb.Length > 0) sb.Append(' ');
                space = false;
                sb.Append(ch);
            }
            string r = sb.ToString();
            while (true)
            {
                if (r.EndsWith("…")) r = r.Substring(0, r.Length - 1).TrimEnd();
                else if (r.EndsWith("...")) r = r.Substring(0, r.Length - 3).TrimEnd();
                else break;
            }
            return r;
        }

        static string Select(Tab tab)
        {
            try
            {
                var sel = tab.Element.GetCurrentPattern(SelectionItemPattern) as IUIAutomationSelectionItemPattern;
                if (sel != null)
                {
                    if (sel.get_CurrentIsSelected()) return "tab was already selected";
                    sel.Select();
                    var t = Stopwatch.StartNew();
                    while (t.ElapsedMilliseconds < 700)
                    {
                        if (sel.get_CurrentIsSelected()) return "tab selected";
                        Thread.Sleep(10);
                    }
                }
            }
            catch { }
            try
            {
                var legacy = tab.Element.GetCurrentPattern(LegacyPattern) as IUIAutomationLegacyIAccessiblePattern;
                if (legacy != null) { legacy.DoDefaultAction(); return "tab activated"; }
            }
            catch { }
            try
            {
                var inv = tab.Element.GetCurrentPattern(InvokePattern) as IUIAutomationInvokePattern;
                if (inv != null) { inv.Invoke(); return "tab invoked"; }
            }
            catch { }
            try
            {
                var d = tab.Element.GetCurrentPropertyValue(BoundingRectangleProperty) as double[];
                if (d != null && d.Length == 4 && d[2] > 8 && d[3] > 8)
                {
                    UiaPoint was;
                    GetCursorPos(out was);
                    SetCursorPos((int)(d[0] + d[2] * 0.4), (int)(d[1] + d[3] / 2));
                    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                    mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(30);
                    SetCursorPos(was.X, was.Y);
                    return "tab clicked";
                }
            }
            catch { }
            return "couldn't select the tab";
        }

        // If keyboard focus lands on the tab (Edge then shows its hover preview), move it to the page.
        static void KeepFocusOffTabs(IntPtr window, int ms)
        {
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < ms)
            {
                if (GetForegroundWindow() != window) return;
                if (FocusOnTab())
                {
                    if (FocusPage(window)) { Thread.Sleep(30); if (!FocusOnTab()) return; }
                    keybd_event(VK_ESCAPE, 0, 0, UIntPtr.Zero);
                    keybd_event(VK_ESCAPE, 0, 2, UIntPtr.Zero);
                    return;
                }
                Thread.Sleep(15);
            }
        }

        static bool FocusOnTab()
        {
            try
            {
                var e = automation.GetFocusedElement();
                var walker = automation.get_ControlViewWalker();
                for (int i = 0; i < 3 && e != null; i++)
                {
                    object v = e.GetCurrentPropertyValue(ControlTypeProperty);
                    int type = v is int ? (int)v : 0;
                    if (type == TTabItem) return true;
                    if (type == TDocument || type == TWindow) return false;
                    e = walker.GetParentElement(e);
                }
            }
            catch { }
            return false;
        }

        static bool FocusPage(IntPtr window)
        {
            try
            {
                var req = automation.CreateCacheRequest();
                req.AddProperty(ControlTypeProperty);
                req.AddProperty(BoundingRectangleProperty);
                req.put_TreeScope(1 | 2);
                IUIAutomationElement best = null;
                double bestArea = 0;
                var queue = new List<IUIAutomationElement> { automation.ElementFromHandle(window) };
                for (int q = 0; q < queue.Count && q < 400; q++)
                {
                    IUIAutomationElementArray kids;
                    try { kids = queue[q].BuildUpdatedCache(req).GetCachedChildren(); } catch { continue; }
                    if (kids == null) continue;
                    int count = 0;
                    try { count = kids.get_Length(); } catch { }
                    for (int i = 0; i < count; i++)
                    {
                        try
                        {
                            var kid = kids.GetElement(i);
                            object t = kid.GetCachedPropertyValue(ControlTypeProperty);
                            int type = t is int ? (int)t : 0;
                            var d = kid.GetCachedPropertyValue(BoundingRectangleProperty) as double[];
                            double area = d != null && d.Length == 4 ? d[2] * d[3] : 0;
                            if (type == TDocument) { if (area > bestArea) { best = kid; bestArea = area; } }
                            else if (CanHoldTabs(type) && type != TTab && type != TToolBar) queue.Add(kid);
                        }
                        catch { }
                    }
                }
                if (best == null) return false;
                best.SetFocus();
                return true;
            }
            catch { return false; }
        }

        // Brings the window to the front the way clicking its taskbar button would. Null if Windows refused.
        internal static string BringToFront(IntPtr window)
        {
            if (GetForegroundWindow() == window) return "was already in front";
            bool minimized = IsIconic(window);
            string how = minimized ? "restored" : "brought forward";
            IntPtr fg = GetForegroundWindow();
            uint unused;
            uint fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out unused);
            uint me = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
            try
            {
                if (minimized) ShowWindow(window, SW_RESTORE);
                SetForegroundWindow(window);
            }
            finally { if (attached) AttachThreadInput(me, fgThread, false); }
            if (WaitFront(window, 60)) return how;
            SwitchToThisWindow(window, true);
            if (WaitFront(window, 80)) return how + " (Alt+Tab-style switch)";
            keybd_event(VK_MENU, 0, 0, UIntPtr.Zero);
            SetForegroundWindow(window);
            keybd_event(VK_MENU, 0, 2, UIntPtr.Zero);
            if (WaitFront(window, 80)) return how + " (Alt key fallback)";
            return null;
        }

        static bool WaitFront(IntPtr window, int ms)
        {
            var t = Stopwatch.StartNew();
            while (true)
            {
                if (GetForegroundWindow() == window) return true;
                if (t.ElapsedMilliseconds >= ms) return false;
                Thread.Sleep(5);
            }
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
