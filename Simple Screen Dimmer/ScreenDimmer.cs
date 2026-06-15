// Simple Screen Dimmer — tiny per-monitor brightness + warmth tool for Windows.
// Adjusts each monitor's gamma ramp (the same technique f.lux uses), so it does
// not draw over other windows and cannot interfere with other programs.
// No admin rights, no network, no background services. Restores your monitors'
// original gamma when you quit, so it leaves zero trace.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SimpleScreenDimmer
{
    // ---------- Win32 interop ----------
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RAMP
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)] public ushort[] Red;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)] public ushort[] Green;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)] public ushort[] Blue;
        }

        [DllImport("gdi32.dll")] public static extern bool SetDeviceGammaRamp(IntPtr hDC, ref RAMP ramp);
        [DllImport("gdi32.dll")] public static extern bool GetDeviceGammaRamp(IntPtr hDC, ref RAMP ramp);
        [DllImport("gdi32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr CreateDC(string driver, string device, string output, IntPtr initData);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool EnumDisplayDevices(string device, uint devNum, ref DISPLAY_DEVICE dd, uint flags);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        public const int ATTACHED = 0x1;
        public const int MIRRORING = 0x8;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    }

    // ---------- One physical display ----------
    class Display
    {
        public string DeviceName;          // \\.\DISPLAY1
        public string Friendly;            // monitor model
        public IntPtr Hdc;
        public Native.RAMP Original;
        public bool HasOriginal;
        public int Brightness = 100;       // 20..100  (%)
        public int Warmth = 0;             // 0..100   (0 = neutral, 100 = warmest)

        public void Apply()
        {
            if (Hdc == IntPtr.Zero) return;
            var r = new Native.RAMP();
            r.Red = new ushort[256]; r.Green = new ushort[256]; r.Blue = new ushort[256];

            double b = 0.20 + 0.80 * (Brightness / 100.0); // never fully black
            double gr = 1, gg = 1, gb = 1;
            if (Warmth > 0)
            {
                double kelvin = 6500 - (Warmth / 100.0) * 3500; // 6500K -> 3000K
                KelvinToRGB(kelvin, out gr, out gg, out gb);
            }
            for (int i = 0; i < 256; i++)
            {
                double v = i / 255.0;
                r.Red[i]   = Q(v * b * gr);
                r.Green[i] = Q(v * b * gg);
                r.Blue[i]  = Q(v * b * gb);
            }
            Native.SetDeviceGammaRamp(Hdc, ref r);
        }

        public void Restore()
        {
            if (Hdc != IntPtr.Zero && HasOriginal)
                Native.SetDeviceGammaRamp(Hdc, ref Original);
        }

        static ushort Q(double v)
        {
            double x = v * 65535.0;
            if (x < 0) x = 0; if (x > 65535) x = 65535;
            return (ushort)x;
        }

        // Tanner Helland's black-body approximation
        static void KelvinToRGB(double kelvin, out double r, out double g, out double b)
        {
            double t = kelvin / 100.0, rr, gg, bb;
            rr = t <= 66 ? 255 : 329.698727446 * Math.Pow(t - 60, -0.1332047592);
            gg = t <= 66 ? 99.4708025861 * Math.Log(t) - 161.1195681661
                         : 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
            bb = t >= 66 ? 255 : (t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307);
            r = C01(rr / 255.0); g = C01(gg / 255.0); b = C01(bb / 255.0);
        }
        static double C01(double x) { return x < 0 ? 0 : (x > 1 ? 1 : x); }
    }

    // ---------- Minimal slider control ----------
    class Slider : Control
    {
        public int Min = 0, Max = 100, Value = 0;
        public Color Accent = Color.FromArgb(107, 140, 175);
        public event EventHandler ValueChanged;
        bool drag;

        public Slider() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                                   ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                          Height = 26; Cursor = Cursors.Hand; }

        protected override void OnMouseDown(MouseEventArgs e) { drag = true; SetX(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetX(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; }

        void SetX(int x)
        {
            int pad = 9, w = Width - 2 * pad;
            double t = (x - pad) / (double)w; t = t < 0 ? 0 : (t > 1 ? 1 : t);
            int v = (int)Math.Round(Min + t * (Max - Min));
            if (v != Value) { Value = v; Invalidate(); if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            int pad = 9, cy = Height / 2, w = Width - 2 * pad;
            double t = (Value - Min) / (double)(Max - Min);
            int tx = pad + (int)(t * w);

            using (var track = new Pen(Color.FromArgb(38, 255, 255, 255), 4f))
            { track.StartCap = track.EndCap = LineCap.Round; g.DrawLine(track, pad, cy, pad + w, cy); }
            using (var fill = new Pen(Accent, 4f))
            { fill.StartCap = fill.EndCap = LineCap.Round; if (tx > pad) g.DrawLine(fill, pad, cy, tx, cy); }
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, tx - 7, cy - 7, 14, 14);
            using (var b = new SolidBrush(Accent)) g.FillEllipse(b, tx - 4, cy - 4, 8, 8);
        }
    }

    // ---------- Simple "sun" app icon, drawn in code (no image files) ----------
    static class IconFactory
    {
        static readonly Color Glyph = Color.FromArgb(174, 182, 194); // neutral slate

        public static Bitmap Sun(int s)
        {
            var bmp = new Bitmap(s, s);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float cx = s / 2f, cy = s / 2f;

                // rays
                using (var pen = new Pen(Glyph, Math.Max(1.5f, s * 0.07f)))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    float r1 = s * 0.30f, r2 = s * 0.44f;
                    for (int k = 0; k < 8; k++)
                    {
                        double a = k * Math.PI / 4.0;
                        float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a);
                        g.DrawLine(pen, cx + dx * r1, cy + dy * r1, cx + dx * r2, cy + dy * r2);
                    }
                }
                // disc
                float rd = s * 0.20f;
                using (var b = new SolidBrush(Glyph)) g.FillEllipse(b, cx - rd, cy - rd, rd * 2, rd * 2);
            }
            return bmp;
        }

        public static Icon AsIcon(int s) { return Icon.FromHandle(Sun(s).GetHicon()); }

        // Write a real multi-size .ico file (PNG-encoded frames).
        public static void WriteIco(string path)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
            var data = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
                using (var ms = new MemoryStream()) { Sun(sizes[i]).Save(ms, ImageFormat.Png); data[i] = ms.ToArray(); }

            using (var fs = File.Create(path))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int s = sizes[i];
                    bw.Write((byte)(s >= 256 ? 0 : s));
                    bw.Write((byte)(s >= 256 ? 0 : s));
                    bw.Write((byte)0); bw.Write((byte)0);
                    bw.Write((short)1); bw.Write((short)32);
                    bw.Write(data[i].Length); bw.Write(offset);
                    offset += data[i].Length;
                }
                for (int i = 0; i < sizes.Length; i++) bw.Write(data[i]);
            }
        }
    }

    // ---------- Main window ----------
    class MainForm : Form
    {
        readonly List<Display> displays = new List<Display>();
        NotifyIcon tray;
        bool reallyExit;
        static readonly Color BG = Color.FromArgb(27, 29, 33);
        static readonly Color CARD = Color.FromArgb(38, 41, 47);
        static readonly Color BORDER = Color.FromArgb(58, 62, 70);
        static readonly Color TEXT = Color.FromArgb(230, 232, 236);
        static readonly Color DIM = Color.FromArgb(154, 160, 168);
        static readonly Color ACCENT_B = Color.FromArgb(107, 140, 175); // brightness — steel blue
        static readonly Color ACCENT_W = Color.FromArgb(190, 162, 116); // warmth — muted amber

        public MainForm()
        {
            EnumerateDisplays();
            LoadSettings();
            BuildUI();
            SetupTray();
            foreach (var d in displays) d.Apply();
        }

        void SetupTray()
        {
            var menu = new ContextMenuStrip();
            var open = new ToolStripMenuItem("Open", null, (s, e) => ShowWindow());
            var rst = new ToolStripMenuItem("Reset all", null, (s, e) => ResetAll());
            var quit = new ToolStripMenuItem("Quit", null, (s, e) => { reallyExit = true; Close(); });
            menu.Items.Add(open); menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(rst); menu.Items.Add(quit);

            tray = new NotifyIcon
            {
                Icon = IconFactory.AsIcon(32), Text = "Simple Screen Dimmer", Visible = true, ContextMenuStrip = menu
            };
            tray.DoubleClick += (s, e) => ShowWindow();
        }

        void ShowWindow()
        {
            Show(); WindowState = FormWindowState.Normal; Activate();
        }

        void ResetAll() { foreach (Control c in Controls) ResetCard(c); }

        void EnumerateDisplays()
        {
            uint i = 0;
            while (true)
            {
                var dd = new Native.DISPLAY_DEVICE(); dd.cb = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
                if (!Native.EnumDisplayDevices(null, i, ref dd, 0)) break;
                i++;
                if ((dd.StateFlags & Native.ATTACHED) == 0) continue;
                if ((dd.StateFlags & Native.MIRRORING) != 0) continue;

                var hdc = Native.CreateDC(dd.DeviceName, null, null, IntPtr.Zero);
                if (hdc == IntPtr.Zero) continue;

                var d = new Display { DeviceName = dd.DeviceName, Hdc = hdc };
                d.Original.Red = new ushort[256]; d.Original.Green = new ushort[256]; d.Original.Blue = new ushort[256];
                d.HasOriginal = Native.GetDeviceGammaRamp(hdc, ref d.Original);

                // friendly monitor name
                var mon = new Native.DISPLAY_DEVICE(); mon.cb = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
                d.Friendly = Native.EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0) && mon.DeviceString.Length > 0
                             ? mon.DeviceString : ("Display " + (displays.Count + 1));
                displays.Add(d);
            }
        }

        // ---------- UI ----------
        void BuildUI()
        {
            Text = "Simple Screen Dimmer";
            Icon = IconFactory.AsIcon(32);
            BackColor = BG; ForeColor = TEXT;
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            int W = 416, x = 18, cardW = 380, y = 0;

            // Header
            var brand = new Label
            {
                Text = "Simple Screen Dimmer", AutoSize = false, Size = new Size(W, 36),
                Location = new Point(0, 16), Font = new Font("Segoe UI Semibold", 14f),
                ForeColor = TEXT, TextAlign = ContentAlignment.MiddleCenter
            };
            var sub = new Label
            {
                Text = "per-monitor brightness and warmth", AutoSize = false, Size = new Size(W, 18),
                Location = new Point(0, 50), ForeColor = DIM, TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 8.5f)
            };
            Controls.Add(brand); Controls.Add(sub);
            y = 82;

            if (displays.Count == 0)
            {
                var none = new Label { Text = "No adjustable displays found.", AutoSize = false,
                    Size = new Size(W, 40), Location = new Point(0, y), ForeColor = DIM,
                    TextAlign = ContentAlignment.MiddleCenter };
                Controls.Add(none); y += 50;
            }

            foreach (var d in displays)
            {
                var card = MakeCard(d, x, cardW);
                card.Location = new Point(x, y);
                Controls.Add(card);
                y += card.Height + 14;
            }

            // Reset button
            var reset = new Button
            {
                Text = "Reset all", FlatStyle = FlatStyle.Flat, Size = new Size(cardW, 38),
                Location = new Point(x, y), BackColor = CARD, ForeColor = TEXT, Cursor = Cursors.Hand
            };
            reset.FlatAppearance.BorderColor = BORDER;
            reset.Click += (s, e) => ResetAll();
            Controls.Add(reset);
            y += 52;

            ClientSize = new Size(W, y);
        }

        Panel MakeCard(Display d, int x, int cardW)
        {
            var card = new Panel { Size = new Size(cardW, 156), BackColor = CARD };
            card.Paint += (s, e) =>
            {
                using (var p = new Pen(BORDER)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
            };
            int pad = 16, innerW = cardW - pad * 2;

            var name = new Label { Text = d.Friendly, AutoSize = false, Size = new Size(innerW, 20),
                Location = new Point(pad, 12), ForeColor = TEXT, Font = new Font("Segoe UI Semibold", 9.5f),
                AutoEllipsis = true };
            card.Controls.Add(name);

            // Brightness
            var bLbl = new Label { Text = "Brightness", AutoSize = true, Location = new Point(pad, 40), ForeColor = DIM };
            var bVal = new Label { Text = d.Brightness + "%", AutoSize = false, Size = new Size(60, 16),
                Location = new Point(cardW - pad - 60, 40), ForeColor = ACCENT_B, TextAlign = ContentAlignment.TopRight };
            var bSld = new Slider { Min = 20, Max = 100, Value = d.Brightness, Accent = ACCENT_B,
                Location = new Point(pad - 2, 60), Size = new Size(innerW + 4, 26) };
            bSld.ValueChanged += (s, e) => { d.Brightness = bSld.Value; bVal.Text = d.Brightness + "%"; d.Apply(); };
            card.Controls.Add(bLbl); card.Controls.Add(bVal); card.Controls.Add(bSld);

            // Warmth
            var wLbl = new Label { Text = "Warmth", AutoSize = true, Location = new Point(pad, 96), ForeColor = DIM };
            var wVal = new Label { Text = WarmText(d.Warmth), AutoSize = false, Size = new Size(80, 16),
                Location = new Point(cardW - pad - 80, 96), ForeColor = ACCENT_W, TextAlign = ContentAlignment.TopRight };
            var wSld = new Slider { Min = 0, Max = 100, Value = d.Warmth, Accent = ACCENT_W,
                Location = new Point(pad - 2, 116), Size = new Size(innerW + 4, 26) };
            wSld.ValueChanged += (s, e) => { d.Warmth = wSld.Value; wVal.Text = WarmText(d.Warmth); d.Apply(); };
            card.Controls.Add(wLbl); card.Controls.Add(wVal); card.Controls.Add(wSld);

            // tag so Reset can find the sliders
            card.Tag = new object[] { d, bSld, bVal, wSld, wVal };
            return card;
        }

        static string WarmText(int w)
        {
            if (w == 0) return "neutral";
            int k = (int)Math.Round((6500 - (w / 100.0) * 3500) / 50.0) * 50;
            return k + "K";
        }

        void ResetCard(Control c)
        {
            var p = c as Panel;
            if (p == null || !(p.Tag is object[])) return;
            var t = (object[])p.Tag;
            var d = (Display)t[0];
            var bSld = (Slider)t[1]; var bVal = (Label)t[2];
            var wSld = (Slider)t[3]; var wVal = (Label)t[4];
            d.Brightness = 100; d.Warmth = 0;
            bSld.Value = 100; bSld.Invalidate(); bVal.Text = "100%";
            wSld.Value = 0; wSld.Invalidate(); wVal.Text = "neutral";
            d.Apply();
        }

        // ---------- persistence (%APPDATA%\SimpleScreenDimmer\settings.txt) ----------
        static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SimpleScreenDimmer");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.txt");
            }
        }

        void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                foreach (var line in File.ReadAllLines(SettingsPath))
                {
                    var parts = line.Split('|');
                    if (parts.Length != 3) continue;
                    foreach (var d in displays)
                        if (d.DeviceName == parts[0])
                        {
                            int b, w;
                            if (int.TryParse(parts[1], out b)) d.Brightness = Math.Max(20, Math.Min(100, b));
                            if (int.TryParse(parts[2], out w)) d.Warmth = Math.Max(0, Math.Min(100, w));
                        }
                }
            }
            catch { }
        }

        void SaveSettings()
        {
            try
            {
                var sb = new StringBuilder();
                foreach (var d in displays) sb.AppendLine(d.DeviceName + "|" + d.Brightness + "|" + d.Warmth);
                File.WriteAllText(SettingsPath, sb.ToString());
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int dark = 1; // dark title bar on Windows 11
            Native.DwmSetWindowAttribute(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Pressing X just hides to the tray — the effect stays active.
            // We only really quit via the tray "Quit" item (or Windows shutdown).
            if (!reallyExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                SaveSettings();
                Hide();
                return;
            }

            SaveSettings();
            foreach (var d in displays) { d.Restore(); if (d.Hdc != IntPtr.Zero) Native.DeleteDC(d.Hdc); }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            base.OnFormClosing(e);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--genicon")
            { IconFactory.WriteIco(args[1]); return; }

            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
