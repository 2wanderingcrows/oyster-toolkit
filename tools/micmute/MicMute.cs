// Mic Mute  (part of Windows Unlocked Toolkit)
// ---------------------------------------------------------------------------
// One shortcut mutes your microphone everywhere: every app, every mic plugged in. A small pill on
// screen shows while you're muted, and the tray icon turns red. Or switch to hold-to-talk.
//
// It mutes the microphone in Windows itself (the same switch as Settings > System > Sound > Input),
// so apps can't hear you even if they have their own mute button showing "on". It doesn't record,
// read or send any audio and never goes online.
//
// settings.ini, next to this program (the toolkit tray app edits it; you can too; changes apply within a second):
//   Hotkey=Ctrl+Alt+M          the shortcut (Windows Forms key names, joined with +)
//   Mode=Toggle|HoldToTalk     press to mute and unmute, or stay muted except while you hold the shortcut
//   Indicator=true             show the pill while muted
//   IndicatorPlace=Top|Bottom  where the pill goes on your main screen
//   Sound=true                 a short click when it changes
//   ShowTrayIcon=true          its own tray icon (click to mute or unmute)
//   StartMuted=false           be muted when you sign in
//
// status.ini, written next to it for the toolkit tray app: Muted=true|false, Hotkey=..., HotkeyOk=false when another app has the shortcut
// The tray app switches it with the named events Local\MicMute_Toggle, Local\MicMute_Mute, Local\MicMute_Unmute.
//
// Options:  --exit   close the running copy (installer, uninstaller)
//
// Built on your PC with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MicMute
{
    // ======================================================================
    // Core Audio (mmdeviceapi.h, endpointvolume.h), only the methods used, in vtable order.
    // ======================================================================

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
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
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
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

    static class Mics
    {
        const int eCapture = 1, DEVICE_STATE_ACTIVE = 1, CLSCTX_ALL = 23;
        static Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static Guid context = new Guid("6D3F0A8E-6E7B-4C1B-9B2A-4D1C2B8E5A11"); // marks changes made by Mic Mute

        static List<IAudioEndpointVolume> All()
        {
            var list = new List<IAudioEndpointVolume>();
            IMMDeviceEnumerator en = null;
            IMMDeviceCollection col = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (en.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, out col) != 0 || col == null) return list;
                int n;
                col.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice dev;
                    if (col.Item(i, out dev) != 0 || dev == null) continue;
                    object o;
                    if (dev.Activate(ref IID_IAudioEndpointVolume, CLSCTX_ALL, IntPtr.Zero, out o) == 0 && o != null) list.Add((IAudioEndpointVolume)o);
                    Marshal.ReleaseComObject(dev);
                }
            }
            catch (Exception ex) { Program.Log("Couldn't list microphones: " + ex.Message); }
            finally
            {
                if (col != null) Marshal.ReleaseComObject(col);
                if (en != null) Marshal.ReleaseComObject(en);
            }
            return list;
        }

        // Mutes or unmutes every microphone. Returns how many there are.
        public static int Set(bool mute)
        {
            var all = All();
            foreach (var v in all)
            {
                try
                {
                    bool cur;
                    if (v.GetMute(out cur) != 0 || cur != mute) v.SetMute(mute, ref context);
                }
                catch { }
                Marshal.ReleaseComObject(v);
            }
            return all.Count;
        }

        // True when every microphone is muted (and there's at least one).
        public static bool AllMuted()
        {
            var all = All();
            bool muted = all.Count > 0;
            foreach (var v in all)
            {
                try { bool m; if (v.GetMute(out m) == 0 && !m) muted = false; } catch { }
                Marshal.ReleaseComObject(v);
            }
            return muted;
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

    // ======================================================================
    // The pill on screen
    // ======================================================================

    class Pill : Form
    {
        const int WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x8000000;
        string text = "Microphone off";
        bool muted = true;

        public Pill()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.FromArgb(1, 1, 1);
            TransparencyKey = BackColor;
            DoubleBuffered = true;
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

        public void Show(bool isMuted, string label, bool bottom)
        {
            muted = isMuted;
            text = label;
            using (var f = new Font("Segoe UI Semibold", 10.5f))
            using (var g = CreateGraphics())
            {
                float scale = g.DpiX / 96f;
                var size = g.MeasureString(text, f);
                int w = (int)Math.Ceiling(size.Width + 52 * scale), h = (int)Math.Ceiling(36 * scale);
                var area = Screen.PrimaryScreen.WorkingArea;
                int y = bottom ? area.Bottom - h - (int)(24 * scale) : area.Top + (int)(18 * scale);
                Bounds = new Rectangle(area.Left + (area.Width - w) / 2, y, w, h);
                rise = (int)Math.Round((bottom ? 8 : -8) * scale); // rises from below at the bottom, drops in at the top
            }
            Fx.Open(this, rise);
            Invalidate();
        }

        int rise;

        // Fades away instead of vanishing.
        public void SoftHide() { if (Visible && !Fx.Closing(this)) Fx.Close(this, rise, null); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float scale = g.DpiX / 96f;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Round(r, r.Height / 2))
            using (var fill = new SolidBrush(Color.FromArgb(32, 32, 38)))
            using (var edge = new Pen(Color.FromArgb(70, 70, 80), 1))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }
            float d = 10 * scale, cx = 18 * scale, cy = Height / 2f;
            using (var dot = new SolidBrush(muted ? Color.FromArgb(0xFF, 0x4D, 0x5E) : Color.FromArgb(0x2E, 0xC4, 0x8D)))
                g.FillEllipse(dot, cx - d / 2, cy - d / 2, d, d);
            using (var f = new Font("Segoe UI Semibold", 10.5f))
            using (var ink = new SolidBrush(Color.White))
            {
                var sz = g.MeasureString(text, f);
                g.DrawString(text, f, ink, 30 * scale, (Height - sz.Height) / 2f);
            }
        }

        static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float dd = radius * 2;
            p.AddArc(r.X, r.Y, dd, dd, 90, 180);
            p.AddArc(r.Right - dd, r.Y, dd, dd, 270, 180);
            p.CloseFigure();
            return p;
        }
    }

    // ======================================================================
    // The app
    // ======================================================================

    class MicApp : Form
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        const int WM_HOTKEY = 0x312;
        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

        readonly string settingsPath, statusPath;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Pill pill = new Pill();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        readonly EventWaitHandle evToggle, evMute, evUnmute, evExit;

        DateTime settingsStamp = DateTime.MinValue;
        Keys hotkey = Keys.M | Keys.Control | Keys.Alt;
        bool holdToTalk, indicator = true, bottom, sound = true, showTray = true;
        bool registered, muted, holding;
        int lastMicCount = -1;
        DateTime hidePillAt = DateTime.MaxValue, nextCheck = DateTime.MinValue;
        Icon currentIcon;

        public MicApp(string dir, bool startMutedOverride)
        {
            settingsPath = Path.Combine(dir, "settings.ini");
            statusPath = Path.Combine(dir, "status.ini");
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            Opacity = 0;
            Size = new Size(1, 1);

            evToggle = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\MicMute_Toggle");
            evMute = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\MicMute_Mute");
            evUnmute = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\MicMute_Unmute");
            evExit = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\MicMute_Exit");

            var menu = new ContextMenuStrip();
            menu.Items.Add("Mute or unmute", null, delegate { SetMuted(!muted, true); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit Mic Mute", null, delegate { Quit(); });
            tray.ContextMenuStrip = menu;
            Fx.Menu(menu);
            tray.MouseUp += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) SetMuted(!muted, true); };

            var cfg = ReadSettings();
            bool startMuted = Bool(cfg, "StartMuted", false) || startMutedOverride;
            muted = Mics.AllMuted();
            if (startMuted || holdToTalk) SetMuted(true, false);
            UpdateLook(false);

            tick.Interval = 40;
            tick.Tick += delegate { Tick(); };
            tick.Start();
        }

        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }

        void Tick()
        {
            if (evExit.WaitOne(0)) { Quit(); return; }
            if (evToggle.WaitOne(0)) SetMuted(!muted, true);
            if (evMute.WaitOne(0)) SetMuted(true, true);
            if (evUnmute.WaitOne(0)) SetMuted(false, true);

            if (holdToTalk) PollHold();

            if (DateTime.Now >= hidePillAt) { hidePillAt = DateTime.MaxValue; if (!(muted && indicator)) pill.SoftHide(); }

            if (DateTime.Now < nextCheck) return;
            nextCheck = DateTime.Now.AddSeconds(1);
            ReloadIfChanged();
            // Keep it true: a mic plugged in while muted gets muted too, and if something else unmutes
            // the mic in Windows, follow it instead of fighting it.
            int count;
            bool all = Mics.AllMuted();
            if (muted && !all)
            {
                count = Mics.Set(true);
                if (count != lastMicCount && lastMicCount >= 0) Program.Log("A microphone was added; muted it too.");
                lastMicCount = count;
            }
            else if (!muted && all && !holdToTalk)
            {
                muted = true; // muted from Windows Settings or another app
                UpdateLook(true);
            }
        }

        // Hold to talk: stay muted unless the shortcut's keys are all held down.
        void PollHold()
        {
            bool down = Down(hotkey & Keys.KeyCode)
                && ((hotkey & Keys.Control) == 0 || Down(Keys.ControlKey))
                && ((hotkey & Keys.Alt) == 0 || Down(Keys.Menu))
                && ((hotkey & Keys.Shift) == 0 || Down(Keys.ShiftKey));
            if (down == holding) return;
            holding = down;
            SetMuted(!down, true);
        }

        static bool Down(Keys k) { return k == Keys.None || (GetAsyncKeyState((int)k) & 0x8000) != 0; }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == 1) { SetMuted(!muted, true); return; }
            base.WndProc(ref m);
        }

        void SetMuted(bool on, bool announce)
        {
            int n = Mics.Set(on);
            lastMicCount = n;
            bool changed = on != muted;
            muted = on;
            if (changed) Program.Log((on ? "Muted" : "Unmuted") + " (" + n + (n == 1 ? " microphone" : " microphones") + ").");
            UpdateLook(announce && changed);
        }

        void UpdateLook(bool announce)
        {
            if (announce && sound && !holdToTalk) Beep(muted);
            if (indicator && muted) { pill.Show(true, holdToTalk ? "Hold " + KeyText(hotkey) + " to talk" : "Microphone off", bottom); hidePillAt = DateTime.MaxValue; }
            else if (indicator && announce && !holdToTalk) { pill.Show(false, "Microphone on", bottom); hidePillAt = DateTime.Now.AddMilliseconds(1200); }
            else if (!(indicator && holdToTalk && holding)) pill.SoftHide();
            if (indicator && holdToTalk && holding) { pill.Show(false, "Talking", bottom); hidePillAt = DateTime.MaxValue; }

            var old = currentIcon;
            currentIcon = MakeIcon(muted);
            tray.Icon = currentIcon;
            tray.Text = muted ? "Mic Mute: microphone off" : "Mic Mute: microphone on";
            tray.Visible = showTray;
            if (old != null) { DestroyIcon(old.Handle); old.Dispose(); }
            WriteStatus();
        }

        void WriteStatus()
        {
            try { File.WriteAllText(statusPath, "Muted=" + (muted ? "true" : "false") + Environment.NewLine + "Hotkey=" + KeyText(hotkey) + Environment.NewLine + "Mode=" + (holdToTalk ? "HoldToTalk" : "Toggle") + Environment.NewLine + "HotkeyOk=" + (holdToTalk || registered ? "true" : "false") + Environment.NewLine); }
            catch { }
        }

        // ---- settings

        Dictionary<string, string> ReadSettings()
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

            string hk;
            Keys parsed = d.TryGetValue("Hotkey", out hk) ? ParseKeys(hk) : Keys.None;
            if ((parsed & Keys.KeyCode) == Keys.None) parsed = Keys.M | Keys.Control | Keys.Alt;
            string mode;
            holdToTalk = d.TryGetValue("Mode", out mode) && mode.Equals("HoldToTalk", StringComparison.OrdinalIgnoreCase);
            indicator = Bool(d, "Indicator", true);
            string place;
            bottom = d.TryGetValue("IndicatorPlace", out place) && place.Equals("Bottom", StringComparison.OrdinalIgnoreCase);
            sound = Bool(d, "Sound", true);
            showTray = Bool(d, "ShowTrayIcon", true);
            SetHotkey(parsed);
            return d;
        }

        void ReloadIfChanged()
        {
            DateTime stamp;
            try { stamp = File.Exists(settingsPath) ? File.GetLastWriteTimeUtc(settingsPath) : DateTime.MinValue; } catch { return; }
            if (stamp == settingsStamp) return;
            bool wasHold = holdToTalk;
            ReadSettings();
            Program.Log("Settings changed: " + KeyText(hotkey) + ", " + (holdToTalk ? "hold to talk" : "press to mute and unmute") + ".");
            if (holdToTalk && !wasHold) { holding = false; SetMuted(true, false); }
            UpdateLook(false);
        }

        void SetHotkey(Keys keys)
        {
            if (registered) { UnregisterHotKey(Handle, 1); registered = false; }
            hotkey = keys;
            if (holdToTalk) return; // polled instead, so it also works while held
            uint mods = MOD_NOREPEAT;
            if ((keys & Keys.Control) != 0) mods |= MOD_CONTROL;
            if ((keys & Keys.Alt) != 0) mods |= MOD_ALT;
            if ((keys & Keys.Shift) != 0) mods |= MOD_SHIFT;
            registered = RegisterHotKey(Handle, 1, mods, (uint)(keys & Keys.KeyCode));
            if (!registered) Program.Log("Couldn't use " + KeyText(keys) + ": another app already uses that shortcut. Pick another one in the toolkit.");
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

        public static string KeyText(Keys keys)
        {
            var parts = new List<string>();
            if ((keys & Keys.Control) != 0) parts.Add("Ctrl");
            if ((keys & Keys.Alt) != 0) parts.Add("Alt");
            if ((keys & Keys.Shift) != 0) parts.Add("Shift");
            Keys code = keys & Keys.KeyCode;
            string name = code.ToString();
            if (code >= Keys.D0 && code <= Keys.D9) name = name.Substring(1);
            parts.Add(name);
            return string.Join("+", parts.ToArray());
        }

        static bool Bool(Dictionary<string, string> d, string key, bool fallback)
        {
            string v;
            if (!d.TryGetValue(key, out v)) return fallback;
            v = v.ToLowerInvariant();
            if (v == "true" || v == "1" || v == "yes" || v == "on") return true;
            if (v == "false" || v == "0" || v == "no" || v == "off") return false;
            return fallback;
        }

        // ---- look and sound

        static Icon MakeIcon(bool isMuted)
        {
            int size = SystemInformation.SmallIconSize.Width;
            using (var bmp = new Bitmap(size, size))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    float s = size / 16f;
                    var tile = isMuted ? Color.FromArgb(0xE5, 0x3E, 0x52) : Color.FromArgb(0x16, 0xA3, 0x7B);
                    using (var b = new SolidBrush(tile))
                    {
                        var p = new GraphicsPath();
                        float r = 3.6f * s, d = r * 2;
                        p.AddArc(0.5f * s, 0.5f * s, d, d, 180, 90);
                        p.AddArc(15.5f * s - d, 0.5f * s, d, d, 270, 90);
                        p.AddArc(15.5f * s - d, 15.5f * s - d, d, d, 0, 90);
                        p.AddArc(0.5f * s, 15.5f * s - d, d, d, 90, 90);
                        p.CloseFigure();
                        g.FillPath(b, p);
                        p.Dispose();
                    }
                    using (var pen = new Pen(Color.White, 1.4f * s))
                    using (var white = new SolidBrush(Color.White))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        var cap = new GraphicsPath();
                        cap.AddArc(6 * s, 3 * s, 4 * s, 4 * s, 180, 180);
                        cap.AddArc(6 * s, 6 * s, 4 * s, 4 * s, 0, 180);
                        cap.CloseFigure();
                        g.FillPath(white, cap);
                        cap.Dispose();
                        g.DrawArc(pen, 4.3f * s, 4.5f * s, 7.4f * s, 6.6f * s, 0, 180);
                        g.DrawLine(pen, 8 * s, 11.2f * s, 8 * s, 13 * s);
                        if (isMuted) g.DrawLine(pen, 3.6f * s, 3.4f * s, 12.4f * s, 12.6f * s);
                    }
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        static byte[] upTone, downTone;

        static void Beep(bool isMuted)
        {
            try
            {
                if (upTone == null) { upTone = Tone(660, 990); downTone = Tone(880, 520); }
                var player = new SoundPlayer(new MemoryStream(isMuted ? downTone : upTone));
                player.Play();
            }
            catch { }
        }

        // A short, soft two-note click as a 16-bit mono WAV.
        static byte[] Tone(double from, double to)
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

        void Quit()
        {
            tick.Stop();
            if (registered) UnregisterHotKey(Handle, 1);
            tray.Visible = false;
            tray.Dispose();
            pill.Close();
            try { File.Delete(statusPath); } catch { }
            Program.Log("Stopped. The microphone stays " + (muted ? "muted" : "on") + ".");
            Application.ExitThread();
        }
    }

    static class Program
    {
        static string logPath;

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (first == "--exit")
            {
                try { EventWaitHandle h; if (EventWaitHandle.TryOpenExisting("Local\\MicMute_Exit", out h)) { h.Set(); h.Dispose(); } } catch { }
                return 0;
            }

            bool created;
            var mutex = new Mutex(true, "Local\\MicMute", out created);
            if (!created) return 0;

            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicMute");
            try { Directory.CreateDirectory(dir); } catch { }
            logPath = Path.Combine(dir, "log.txt");
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Log("Started.");
            try
            {
                var app = new MicApp(dir, first == "--muted");
                Application.Run(app);
            }
            catch (Exception ex) { Log("Error: " + ex); return 1; }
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
                    if (fi.Exists && fi.Length > 128 * 1024) { File.Delete(logPath + ".old"); File.Move(logPath, logPath + ".old"); }
                    File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
