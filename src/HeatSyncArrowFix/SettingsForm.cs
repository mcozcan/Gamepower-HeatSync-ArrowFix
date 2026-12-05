// Settings window (dark "glass" design, same palette as SystemPulse): live CPU/GPU cards that mirror the LCD,
// arrow source and scale, GPU selection, Windows start, automatic updates.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HeatSyncArrowFix
{
    // ------------------------------------------------------------------ palette + drawing helpers
    static class Ui
    {
        public static readonly Color BgTop = Color.FromArgb(10, 12, 18), BgBottom = Color.FromArgb(17, 20, 29);
        public static readonly Color Blue = Color.FromArgb(0x4F, 0xAC, 0xFE), Cyan = Color.FromArgb(0x00, 0xF2, 0xFE);
        public static readonly Color Purple = Color.FromArgb(0xB0, 0x6A, 0xFF), Pink = Color.FromArgb(0xFF, 0x6A, 0xD5);
        public static readonly Color Amber = Color.FromArgb(0xFF, 0xB3, 0x47), Danger = Color.FromArgb(0xFF, 0x5C, 0x7A);
        public static readonly Color Ok = Color.FromArgb(0x34, 0xC7, 0x59);
        public static readonly Color Text = Color.FromArgb(235, 255, 255, 255), Dim = Color.FromArgb(128, 255, 255, 255), Faint = Color.FromArgb(82, 255, 255, 255);

        public static Color White(int alpha) { return Color.FromArgb(alpha, 255, 255, 255); }

        public static Color Lerp(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        public static void Smooth(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; }

        /// the translucent "glass" panel used for cards
        public static void Glass(Graphics g, Rectangle r, int radius)
        {
            var rf = new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1);
            using (var p = Round(rf, radius))
            {
                using (var b = new LinearGradientBrush(r, White(17), White(8), 90f)) g.FillPath(b, p);
                using (var pen = new Pen(White(22))) g.DrawPath(pen, p);
            }
        }

        public static LinearGradientBrush Grad(Rectangle r, Color a, Color b) { return new LinearGradientBrush(new Rectangle(r.X, r.Y, Math.Max(1, r.Width), Math.Max(1, r.Height)), a, b, LinearGradientMode.Horizontal); }

        public static readonly StringFormat Center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        public static readonly StringFormat Left = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        public static readonly StringFormat Right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };

        /// screen scale (1.0 = 96 dpi). All drawing code works in 96-dpi "design pixels" and is scaled by this factor.
        public static readonly float S = Scale();
        static float Scale() { try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1f, g.DpiX / 96f); } catch { return 1f; } }

        /// font in design pixels (size given in points at 96 dpi); drawn through the Graphics scale transform
        public static Font F(float size, bool semibold = false) { return new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", size * 96f / 72f, GraphicsUnit.Pixel); }
        /// font for real (unscaled-by-transform) controls such as menus
        public static Font FS(float size, bool semibold = false) { return new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", size * 96f / 72f * S, GraphicsUnit.Pixel); }
    }

    /// base for owner-drawn controls that sit on the gradient background
    abstract class Surface : Control
    {
        protected Surface()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                     | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        /// size in design pixels
        protected int W { get { return (int)Math.Round(Width / Ui.S); } }
        protected int H { get { return (int)Math.Round(Height / Ui.S); } }
        protected sealed override void OnPaint(PaintEventArgs e) { var g = e.Graphics; g.ScaleTransform(Ui.S, Ui.S); Ui.Smooth(g); Draw(g); }
        protected abstract void Draw(Graphics g);
    }

    sealed class Layer : Surface { protected override void Draw(Graphics g) { } }

    sealed class GlassCard : Surface
    {
        protected override void Draw(Graphics g) { Ui.Smooth(g); Ui.Glass(g, new Rectangle(0, 0, W, H), 16); }
    }

    sealed class Line : Surface
    {
        protected override void Draw(Graphics g) { using (var p = new Pen(Ui.White(20))) g.DrawLine(p, 0, 0, W, 0); }
    }

    sealed class Caption : Surface
    {
        public Font TextFont;
        public Color Tint;
        public Caption(string text, Font font, Color tint, int width)
        {
            Text = text; TextFont = font; Tint = tint; Width = width; Height = 20;
        }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void Draw(Graphics g)
        {
            Ui.Smooth(g);
            using (var b = new SolidBrush(Enabled ? Tint : Ui.Faint))
                g.DrawString(Text, TextFont, b, new RectangleF(0, 0, W, H), Ui.Left);
        }
    }

    // ------------------------------------------------------------------ controls
    sealed class PillButton : Surface
    {
        public bool Primary;
        bool hover, down;
        public PillButton(string text, bool primary) { Text = text; Primary = primary; Cursor = Cursors.Hand; Height = 32; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void Draw(Graphics g)
        {
            Ui.Smooth(g);
            var r = new Rectangle(0, 0, W, H);
            var rf = new RectangleF(.5f, .5f, W - 1, H - 1);
            using (var path = Ui.Round(rf, 10))
            {
                if (Primary && Enabled)
                {
                    int k = down ? -22 : hover ? 24 : 0;
                    using (var br = Ui.Grad(r, Shift(Ui.Blue, k), Shift(Ui.Cyan, k))) g.FillPath(br, path);
                }
                else
                {
                    using (var br = new SolidBrush(Ui.White(!Enabled ? 8 : down ? 26 : hover ? 20 : 12))) g.FillPath(br, path);
                    using (var pen = new Pen(Ui.White(hover && Enabled ? 40 : 26))) g.DrawPath(pen, path);
                }
            }
            Color tc = !Enabled ? Ui.Faint : Primary ? Color.FromArgb(10, 12, 18) : Ui.Text;
            using (var f = Ui.F(9.5f, true)) using (var b = new SolidBrush(tc)) g.DrawString(Text, f, b, new RectangleF(0, 0, W, H), Ui.Center);
        }
        static Color Shift(Color c, int k) { return Color.FromArgb(Math.Max(0, Math.Min(255, c.R + k)), Math.Max(0, Math.Min(255, c.G + k)), Math.Max(0, Math.Min(255, c.B + k))); }
    }

    /// iOS/macOS style switch with a title and an optional description
    sealed class Toggle : Surface
    {
        public string Sub;
        bool on, hover;
        public event EventHandler CheckedChanged;
        public bool Checked { get { return on; } set { if (on == value) return; on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        public Toggle(string title, string sub) { Text = title; Sub = sub; Cursor = Cursors.Hand; Height = 52; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; }
        protected override void Draw(Graphics g)
        {
            Ui.Smooth(g);
            using (var f = Ui.F(10.5f)) using (var b = new SolidBrush(Ui.Text)) g.DrawString(Text, f, b, new RectangleF(0, 6, W - 64, 22), Ui.Left);
            if (!string.IsNullOrEmpty(Sub))
                using (var f = Ui.F(8.75f)) using (var b = new SolidBrush(Ui.Dim)) g.DrawString(Sub, f, b, new RectangleF(0, 28, W - 64, 20), Ui.Left);
            var sw = new Rectangle(W - 46, (H - 24) / 2, 44, 24);
            using (var p = Ui.Round(sw, 12))
            {
                if (on) using (var br = Ui.Grad(sw, Ui.Blue, Ui.Cyan)) g.FillPath(br, p);
                else
                {
                    using (var br = new SolidBrush(Ui.White(hover ? 30 : 22))) g.FillPath(br, p);
                    using (var pen = new Pen(Ui.White(26))) g.DrawPath(pen, p);
                }
            }
            int kx = on ? sw.Right - 21 : sw.X + 3;
            using (var br = new SolidBrush(on ? Color.FromArgb(10, 12, 18) : Color.White)) g.FillEllipse(br, kx, sw.Y + 3, 18, 18);
        }
    }

    /// "- value +" number input (hold to repeat, mouse wheel)
    sealed class Stepper : Surface
    {
        public decimal Minimum, Maximum = 100, Increment = 1;
        public int DecimalPlaces;
        public string Unit = "";
        decimal val;
        int hoverZone = 1000, repeatZone;
        readonly Timer repeat = new Timer { Interval = 380 };
        public event EventHandler ValueChanged;

        public Stepper(decimal min, decimal max, int decimals, string unit)
        {
            Minimum = min; Maximum = max; DecimalPlaces = decimals; Unit = unit; Increment = decimals > 0 ? 0.5m : 1;
            Size = new Size(116, 30); Cursor = Cursors.Hand;
            repeat.Tick += (s, e) => { repeat.Interval = 70; Step(repeatZone); };
            Disposed += (s, e) => repeat.Dispose();
        }

        public decimal Value
        {
            get { return val; }
            set
            {
                value = Math.Round(Math.Max(Minimum, Math.Min(Maximum, value)), DecimalPlaces);
                if (value == val) return;
                val = value; Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        int Zone(int x) { x = (int)(x / Ui.S); return x < 32 ? -1 : x > W - 32 ? 1 : 0; }
        void Step(int dir) { if (dir != 0 && Enabled) Value = val + dir * Increment; }
        protected override void OnMouseMove(MouseEventArgs e) { int z = Zone(e.X); if (z != hoverZone) { hoverZone = z; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverZone = 1000; repeat.Stop(); Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { repeatZone = Zone(e.X); Step(repeatZone); if (repeatZone != 0) { repeat.Interval = 380; repeat.Start(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { repeat.Stop(); base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { Step(e.Delta > 0 ? 1 : -1); base.OnMouseWheel(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void Draw(Graphics g)
        {
            Ui.Smooth(g);
            var rf = new RectangleF(.5f, .5f, W - 1, H - 1);
            using (var p = Ui.Round(rf, 9))
            {
                using (var b = new SolidBrush(Ui.White(Enabled ? 14 : 7))) g.FillPath(b, p);
                using (var pen = new Pen(Ui.White(Enabled ? 28 : 14))) g.DrawPath(pen, p);
            }
            if (Enabled && hoverZone != 0 && hoverZone != 1000)
            {
                var z = hoverZone < 0 ? new RectangleF(2, 2, 29, H - 4) : new RectangleF(W - 31, 2, 29, H - 4);
                using (var p = Ui.Round(z, 7)) using (var b = new SolidBrush(Ui.White(26))) g.FillPath(b, p);
            }
            Color sign = Enabled ? Ui.Text : Ui.Faint;
            using (var f = Ui.F(12f, true)) using (var b = new SolidBrush(sign))
            {
                g.DrawString("−", f, b, new RectangleF(0, 0, 32, H), Ui.Center);
                g.DrawString("+", f, b, new RectangleF(W - 32, 0, 32, H), Ui.Center);
            }
            using (var f = Ui.F(9.75f, true)) using (var b = new SolidBrush(Enabled ? Color.White : Ui.Faint))
                g.DrawString(val.ToString("F" + DecimalPlaces) + Unit, f, b, new RectangleF(30, 0, W - 60, H), Ui.Center);
        }
    }

    /// tab bar (underline style) or pill selector
    sealed class SegBar : Surface
    {
        readonly string[] items; readonly bool pill;
        int sel, hover = -1;
        public event EventHandler SelectedChanged;
        public SegBar(string[] items, bool pill) { this.items = items; this.pill = pill; Cursor = Cursors.Hand; Height = pill ? 38 : 36; }
        public int SelectedIndex { get { return sel; } set { if (sel == value) return; sel = value; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); } }
        int At(int x) { return Math.Max(0, Math.Min(items.Length - 1, x * items.Length / Math.Max(1, Width))); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != hover) { hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { SelectedIndex = At(e.X); base.OnMouseDown(e); }
        protected override void Draw(Graphics g)
        {
            Ui.Smooth(g);
            float w = (float)W / items.Length;
            if (pill)
            {
                var all = new RectangleF(.5f, .5f, W - 1, H - 1);
                using (var p = Ui.Round(all, 12)) { using (var b = new SolidBrush(Ui.White(10))) g.FillPath(b, p); using (var pen = new Pen(Ui.White(22))) g.DrawPath(pen, p); }
                var s = new RectangleF(sel * w + 3, 3, w - 6, H - 6);
                using (var p = Ui.Round(s, 9)) using (var b = Ui.Grad(Rectangle.Round(s), Ui.Blue, Ui.Cyan)) g.FillPath(b, p);
            }
            else
            {
                using (var pen = new Pen(Ui.White(20))) g.DrawLine(pen, 0, H - 1, W, H - 1);
                var u = new RectangleF(sel * w + 14, H - 3, w - 28, 3);
                using (var p = Ui.Round(u, 1.5f)) using (var b = Ui.Grad(Rectangle.Round(u), Ui.Blue, Ui.Cyan)) g.FillPath(b, p);
            }
            for (int i = 0; i < items.Length; i++)
            {
                Color c = i == sel ? (pill ? Color.FromArgb(10, 12, 18) : Color.White) : (i == hover ? Ui.Text : Ui.Dim);
                using (var f = Ui.F(pill ? 9.75f : 10f, true)) using (var b = new SolidBrush(c))
                    g.DrawString(items[i], f, b, new RectangleF(i * w, 0, w, pill ? H : H - 2), Ui.Center);
            }
        }
    }

    /// footer link: gradient or plain text, optional GitHub mark, underline on hover
    sealed class FooterLink : Surface
    {
        readonly bool gradient, mark; readonly float size; bool hover;
        public FooterLink(string text, float size, bool gradient, bool mark, string url)
        {
            Text = text; this.size = size; this.gradient = gradient; this.mark = mark; Cursor = Cursors.Hand;
            using (var f = Ui.F(size, true)) using (var bmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(bmp))
            { var m = g.MeasureString(text, f); Size = new Size((int)Math.Ceiling(m.Width) + (mark ? 26 : 4), (int)Math.Ceiling(m.Height) + 2); }
            Click += (s, e) => { try { Process.Start(url); } catch { } };
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void Draw(Graphics g)
        {
            Ui.Smooth(g);
            int x = 0;
            if (mark)
            {
                var c = new Rectangle(0, (H - 20) / 2, 20, 20);
                using (var b = new SolidBrush(hover ? Color.White : Color.FromArgb(215, 255, 255, 255))) g.FillEllipse(b, c);
                using (var pen = new Pen(Ui.BgTop, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, c.X + 7, c.Y + 5, c.X + 7, c.Y + 15);
                    g.DrawLine(pen, c.X + 7, c.Y + 11, c.X + 13, c.Y + 7);
                }
                using (var b = new SolidBrush(Ui.BgTop)) { g.FillEllipse(b, c.X + 5.2f, c.Y + 3.2f, 3.6f, 3.6f); g.FillEllipse(b, c.X + 5.2f, c.Y + 13.2f, 3.6f, 3.6f); g.FillEllipse(b, c.X + 11.2f, c.Y + 5.2f, 3.6f, 3.6f); }
                x = 26;
            }
            var rc = new RectangleF(x, 0, W - x, H);
            using (var f = Ui.F(size, true))
            {
                if (gradient)
                    using (var b = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1, W), H), hover ? Ui.Cyan : Ui.Blue, hover ? Color.White : Ui.Cyan, LinearGradientMode.Horizontal)) g.DrawString(Text, f, b, rc, Ui.Left);
                else using (var b = new SolidBrush(hover ? Color.White : Ui.Text)) g.DrawString(Text, f, b, rc, Ui.Left);
            }
            if (hover)
                using (var pen = new Pen(gradient ? Ui.Cyan : Color.White, 1.4f)) g.DrawLine(pen, x, H - 2, W - 3, H - 2);
        }
    }

    /// dark drop-down list (replaces the system combo box, which cannot be themed)
    sealed class Dropdown : Surface
    {
        public readonly List<string> Items = new List<string>();
        string sel; bool hover, open;
        public event EventHandler SelectedIndexChanged;
        public Dropdown() { Cursor = Cursors.Hand; Height = 32; }
        public string SelectedItem
        {
            get { return sel; }
            set { if (sel == value) return; sel = value; Invalidate(); if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty); }
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled || Items.Count == 0) return;
            var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkColors()), BackColor = Color.FromArgb(24, 27, 38), ForeColor = Color.White, ShowImageMargin = false, Font = Ui.FS(10f), MinimumSize = new Size(Width, 0) };
            foreach (var it in Items)
            {
                var item = new ToolStripMenuItem(it) { Checked = it == sel, ForeColor = Color.White, BackColor = Color.FromArgb(24, 27, 38), Padding = new Padding(4, 5, 4, 5) };
                var chosen = it;
                item.Click += (s, a) => SelectedItem = chosen;
                menu.Items.Add(item);
            }
            open = true; Invalidate();
            menu.Closed += (s, a) => { open = false; Invalidate(); menu.Dispose(); };
            menu.Show(this, new Point(0, Height + 2));
        }
        protected override void Draw(Graphics g)
        {
            Ui.Smooth(g);
            var rf = new RectangleF(.5f, .5f, W - 1, H - 1);
            using (var p = Ui.Round(rf, 10))
            {
                using (var b = new SolidBrush(Ui.White(!Enabled ? 7 : hover || open ? 20 : 13))) g.FillPath(b, p);
                using (var pen = new Pen(open ? Color.FromArgb(150, Ui.Blue) : Ui.White(Enabled ? 28 : 14))) g.DrawPath(pen, p);
            }
            using (var f = Ui.F(10f)) using (var b = new SolidBrush(Enabled ? Color.White : Ui.Faint))
                g.DrawString(sel ?? "–", f, b, new RectangleF(12, 0, W - 40, H), new StringFormat(Ui.Left) { Trimming = StringTrimming.EllipsisCharacter });
            using (var pen = new Pen(Enabled ? Ui.Dim : Ui.Faint, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(W - 24, H / 2f - 2), new PointF(W - 19, H / 2f + 3), new PointF(W - 14, H / 2f - 2) });
        }
        sealed class DarkColors : ProfessionalColorTable
        {
            public override Color MenuItemSelected { get { return Color.FromArgb(60, Ui.Blue); } }
            public override Color MenuItemBorder { get { return Color.FromArgb(0, 0, 0, 0); } }
            public override Color MenuBorder { get { return Color.FromArgb(70, 255, 255, 255); } }
            public override Color ToolStripDropDownBackground { get { return Color.FromArgb(24, 27, 38); } }
            public override Color ImageMarginGradientBegin { get { return Color.FromArgb(24, 27, 38); } }
            public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(24, 27, 38); } }
            public override Color ImageMarginGradientEnd { get { return Color.FromArgb(24, 27, 38); } }
            public override Color CheckBackground { get { return Color.FromArgb(60, Ui.Blue); } }
            public override Color CheckSelectedBackground { get { return Color.FromArgb(90, Ui.Blue); } }
        }
    }

    /// live card mirroring what is sent to the LCD for one side (CPU or GPU)
    sealed class LiveCard : Surface
    {
        readonly string name; readonly Color c1, c2;
        public bool Waiting = true, UseLoad;
        public float Temp = float.NaN, Load = float.NaN;
        public int Level = -1;
        public LiveCard(string name, Color c1, Color c2) { this.name = name; this.c1 = c1; this.c2 = c2; }

        static string V(float v, string unit) { return float.IsNaN(v) ? "–" : ((int)Math.Round(v)) + unit; }

        protected override void Draw(Graphics g)
        {
            Ui.Smooth(g);
            Ui.Glass(g, new Rectangle(0, 0, W, H), 16);
            var dot = new Rectangle(16, 17, 9, 9);
            using (var b = Ui.Grad(dot, c1, c2)) g.FillEllipse(b, dot);
            using (var f = Ui.F(9f, true)) using (var b = new SolidBrush(Ui.Dim)) g.DrawString(name, f, b, new RectangleF(30, 11, 80, 20), Ui.Left);
            if (Waiting)
            {
                using (var f = Ui.F(9.5f)) using (var b = new SolidBrush(Ui.Dim)) g.DrawString("LCD bağlantısı bekleniyor…", f, b, new RectangleF(16, 40, W - 32, 30), Ui.Left);
                DrawBar(g, -1);
                return;
            }
            float half = (W - 32) / 2f;
            Value(g, 16, V(Temp, "°"), "SICAKLIK", !UseLoad);
            Value(g, 16 + half, V(Load, "%"), "KULLANIM", UseLoad);
            DrawBar(g, Level);
        }

        void Value(Graphics g, float x, string text, string cap, bool active)
        {
            using (var f = Ui.F(22f, true)) using (var b = new SolidBrush(active ? Color.White : Ui.Dim))
                g.DrawString(text, f, b, new RectangleF(x, 30, 110, 38), Ui.Left);
            using (var f = Ui.F(7.5f, true)) using (var b = new SolidBrush(active ? Ui.Dim : Ui.Faint))
                g.DrawString(cap, f, b, new RectangleF(x + 1, 64, 110, 14), Ui.Left);
        }

        void DrawBar(Graphics g, int level)
        {
            const int n = 7, gap = 5;
            float w = (W - 32 - (n - 1) * gap - 34) / n;
            bool hot = level >= 6;
            for (int i = 0; i < n; i++)
            {
                var r = new RectangleF(16 + i * (w + gap), H - 28, w, 10);
                bool on = i < level;
                using (var p = Ui.Round(r, 5))
                {
                    if (!on) { using (var b = new SolidBrush(Ui.White(16))) g.FillPath(b, p); continue; }
                    Color a = hot ? Ui.Amber : c1, z = hot ? Ui.Danger : c2, col = Ui.Lerp(a, z, i / 6f);
                    var glow = RectangleF.Inflate(r, 2.5f, 2.5f);
                    using (var gp = Ui.Round(glow, 7)) using (var gb = new SolidBrush(Color.FromArgb(34, col))) g.FillPath(gb, gp);
                    using (var b = new SolidBrush(col)) g.FillPath(b, p);
                }
            }
            using (var f = Ui.F(8.5f, true)) using (var b = new SolidBrush(Ui.Dim))
                g.DrawString(level < 0 ? "–" : level + "/7", f, b, new RectangleF(W - 16 - 34, H - 33, 34, 20), Ui.Right);
        }
    }

    // ------------------------------------------------------------------ the window
    sealed class SettingsForm : Form
    {
        public sealed class Bridge
        {
            public Action<bool> SetSource;
            public Action<string, string> SaveIni;
            public Func<List<string>> GetGpus;
            public Func<string> GetSelectedGpu;
            public Action<string> ApplyGpu;   // saves and restarts
            public Func<bool> GetAutostart;
            public Func<bool, string> SetAutostart;   // returns error text or null
            public Func<bool> GetAutoUpdate;
            public Action<bool> SetAutoUpdate;
            public Action<Updater.Release> InstallUpdate;   // downloads, installs, restarts
            public Action OpenLogs;
            public Func<Updater.Release> GetPendingUpdate;   // newer release found by the background check (or null)
        }

        const string MadeByUrl = "https://mcozcan.com";

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        readonly Bridge br;
        readonly SegBar tabs, segSource;
        readonly Stepper nMinC, nMaxC, nHyst, nSmooth, nLoadHyst, nMinLevel;
        readonly Toggle tgAuto, tgUpdate;
        readonly Dropdown cbGpu;
        readonly PillButton btnGpu, btnCheck, btnUpdate;
        Updater.Release pending;
        readonly Caption lblGpuNote, lblUpdate, lblScale;
        readonly LiveCard cardCpu, cardGpu;
        readonly Layer[] pages;
        readonly List<Control> tempRows = new List<Control>(), loadRows = new List<Control>();
        readonly Timer timer;
        bool loading;

        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x02000000; return cp; } }   // WS_EX_COMPOSITED: no flicker

        public SettingsForm(Icon icon, Bridge bridge)
        {
            br = bridge;
            Text = "HeatSync-ArrowFix Ayarları";
            Icon = icon;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = Ui.FS(9.75f);
            BackColor = Ui.BgTop;
            ForeColor = Color.White;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(560, 668);
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };

            // ---- live cards
            cardCpu = new LiveCard("CPU", Ui.Blue, Ui.Cyan) { Location = new Point(20, 82), Size = new Size(255, 112) };
            cardGpu = new LiveCard("GPU", Ui.Purple, Ui.Pink) { Location = new Point(285, 82), Size = new Size(255, 112) };

            // ---- tabs + pages
            tabs = new SegBar(new[] { "LCD okları", "Ekran kartı", "Genel ve güncelleme" }, false) { Location = new Point(20, 208), Size = new Size(520, 36) };
            var card = new GlassCard { Location = new Point(20, 250), Size = new Size(520, 346) };
            pages = new[] { new Layer(), new Layer(), new Layer() };
            foreach (var p in pages) { p.Location = new Point(0, 0); p.Size = card.Size; card.Controls.Add(p); }

            // page 1: arrows
            var p0 = pages[0];
            p0.Controls.Add(Head("Oklar neye göre hareket etsin?", 20, 22, 330));
            var btnDefaults = new PillButton("Varsayılanlara dön", false) { Location = new Point(364, 16), Size = new Size(136, 30) };
            segSource = new SegBar(new[] { "Sıcaklığa göre  (°C)", "Kullanım yüzdesine göre  (%)" }, true) { Location = new Point(20, 56), Size = new Size(480, 38) };
            nMinC = new Stepper(-20, 100, 0, " °C"); nMaxC = new Stepper(10, 130, 0, " °C");
            nHyst = new Stepper(0, 10, 1, " °C"); nSmooth = new Stepper(0, 30, 1, " sn");
            nLoadHyst = new Stepper(0, 20, 0, " %"); nMinLevel = new Stepper(0, 7, 0, " ok");
            p0.Controls.AddRange(new Control[] { btnDefaults, segSource });
            int y = 110;
            RangeRow(p0, y, "Sıcaklık aralığı", nMinC, nMaxC, tempRows); y += 40;
            Row(p0, y, "Titreme payı (sıcaklık)", nHyst, tempRows); y += 40;
            Row(p0, y, "Kullanım ortalaması", nSmooth, loadRows); y += 40;
            Row(p0, y, "Kullanım titreme payı", nLoadHyst, loadRows); y += 40;
            Row(p0, y, "En az yanan ok (0–7)", nMinLevel, null);
            lblScale = new Caption("", Ui.F(8.75f), Ui.Dim, 480) { Location = new Point(20, 312), Height = 22 };
            p0.Controls.Add(lblScale);

            // page 2: gpu
            var p1 = pages[1];
            p1.Controls.Add(Head("LCD'de hangi ekran kartı gösterilsin?", 20, 22));
            cbGpu = new Dropdown { Location = new Point(20, 59), Width = 336 };
            btnGpu = new PillButton("Uygula", true) { Location = new Point(368, 60), Size = new Size(132, 30), Enabled = false };
            lblGpuNote = new Caption("", Ui.F(8.75f), Ui.Dim, 480) { Location = new Point(20, 104) };
            p1.Controls.AddRange(new Control[] { cbGpu, btnGpu, lblGpuNote });
            p1.Controls.Add(new Caption("İşlemcide dahili grafik varsa (ör. AMD Radeon) ve ayrıca harici kart takılıysa (ör. NVIDIA),\nLCD'nin sağ tarafında hangisinin gösterileceğini buradan seçersiniz.", Ui.F(9f), Ui.Dim, 480) { Location = new Point(20, 150), Height = 44 });

            // page 3: general
            var p2 = pages[2];
            tgAuto = new Toggle("Windows açılışında otomatik başlat", "Oturum açıldıktan 15 sn sonra, yönetici izniyle başlar") { Location = new Point(20, 16), Size = new Size(480, 52) };
            tgUpdate = new Toggle("Yeni sürümü kendiliğinden kur", "Kapalıysa yalnızca üstte \"Güncelle\" butonu çıkar; SHA-256 doğrulanır") { Location = new Point(20, 72), Size = new Size(480, 52) };
            p2.Controls.AddRange(new Control[] { tgAuto, tgUpdate, new Line { Location = new Point(20, 138), Size = new Size(480, 1) } });
            p2.Controls.Add(Head("Güncelleme", 20, 152));
            lblUpdate = new Caption("Kurulu sürüm: " + Updater.Current.ToString(3), Ui.F(9.5f), Ui.Dim, 300) { Location = new Point(20, 186), Height = 36 };
            btnCheck = new PillButton("Güncellemeleri denetle", true) { Location = new Point(330, 180), Size = new Size(170, 32) };
            p2.Controls.AddRange(new Control[] { lblUpdate, btnCheck, new Line { Location = new Point(20, 232), Size = new Size(480, 1) } });
            var btnLogs = new PillButton("Kayıt klasörü", false) { Location = new Point(20, 248), Size = new Size(140, 32) };
            var btnGit = new PillButton("GitHub sayfası", false) { Location = new Point(170, 248), Size = new Size(140, 32) };
            var btnSite = new PillButton("mcozcan.com", false) { Location = new Point(320, 248), Size = new Size(140, 32) };
            p2.Controls.AddRange(new Control[] { btnLogs, btnGit, btnSite });

            // ---- footer
            var site = new FooterLink("mcozcan.com", 13f, true, false, MadeByUrl) { Location = new Point(22, 614) };
            var madeBy = new Caption("tarafından yapılmıştır", Ui.F(9.5f), Ui.Dim, 130) { Location = new Point(site.Right + 4, 616), Height = site.Height - 2 };
            var git = new FooterLink("GitHub", 11.5f, false, true, "https://github.com/" + Updater.Repo) { Location = new Point(site.Right + 4 + 136, 617) };
            var close = new PillButton("Kapat", true) { Location = new Point(430, 616), Size = new Size(110, 34) };
            close.Click += (s, e) => Close();

            // header "Güncelle" button, shown only while a newer release is known
            btnUpdate = new PillButton("Güncelle", true) { Location = new Point(316, 26), Size = new Size(160, 28), Visible = false };
            btnUpdate.Click += (s, e) =>
            {
                if (pending == null) return;
                if (!Updater.CanInstall(pending)) { Open(pending.PageUrl ?? Updater.ReleasesPage); return; }
                btnUpdate.Enabled = false; btnUpdate.Text = "Kuruluyor…";
                br.InstallUpdate(pending);
            };

            Controls.AddRange(new Control[] { cardCpu, cardGpu, tabs, card, site, madeBy, git, close, btnUpdate });

            // everything above is laid out in 96-dpi design pixels: scale the controls to the screen
            if (Ui.S > 1.001f)
            {
                var sc = new SizeF(Ui.S, Ui.S);
                foreach (Control c in Controls) c.Scale(sc);
                ClientSize = new Size((int)Math.Round(560 * Ui.S), (int)Math.Round(668 * Ui.S));
            }

            tabs.SelectedChanged += (s, e) => ShowPage(tabs.SelectedIndex);
            ShowPage(0);

            // ---- values and events
            SyncChoice();
            segSource.SelectedChanged += (s, e) => { if (loading) return; br.SetSource(segSource.SelectedIndex == 1); UpdateEnabled(); UpdateScaleText(); };
            foreach (var n in new[] { nMinC, nMaxC, nHyst, nSmooth, nLoadHyst }) n.ValueChanged += (s, e) => ApplyScale();
            nMinLevel.ValueChanged += (s, e) => { if (loading) return; HeatSyncFix.Lcd.SetMinLevel((int)nMinLevel.Value); br.SaveIni("MinLevel", ((int)nMinLevel.Value).ToString()); };
            btnDefaults.Click += (s, e) =>
            {
                loading = true;
                nMinC.Value = 0; nMaxC.Value = 100; nHyst.Value = 1; nSmooth.Value = 3; nLoadHyst.Value = 3; nMinLevel.Value = 1;
                loading = false;
                ApplyScale();
                HeatSyncFix.Lcd.SetMinLevel(1); br.SaveIni("MinLevel", "1");
            };
            tgAuto.CheckedChanged += (s, e) =>
            {
                if (loading) return;
                string err = br.SetAutostart(tgAuto.Checked);
                if (err != null)
                {
                    MessageBox.Show(this, "Otomatik başlatma ayarlanamadı:\n" + err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    loading = true; try { tgAuto.Checked = br.GetAutostart(); } catch { tgAuto.Checked = false; } loading = false;
                }
            };
            tgUpdate.CheckedChanged += (s, e) => { if (!loading) br.SetAutoUpdate(tgUpdate.Checked); };
            btnCheck.Click += (s, e) => CheckUpdates();
            btnLogs.Click += (s, e) => br.OpenLogs();
            btnGit.Click += (s, e) => Open("https://github.com/" + Updater.Repo);
            btnSite.Click += (s, e) => Open(MadeByUrl);

            LoadGpus();
            cbGpu.SelectedIndexChanged += (s, e) => btnGpu.Enabled = cbGpu.SelectedItem != null && cbGpu.SelectedItem != SafeSelected();
            btnGpu.Click += (s, e) =>
            {
                var g = cbGpu.SelectedItem;
                if (g == null) return;
                if (MessageBox.Show(this, "Ekran kartı olarak şu seçilecek:\n" + g + "\n\nProgram yeniden başlatılsın mı?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    br.ApplyGpu(g);
            };

            timer = new Timer { Interval = 1000 };
            timer.Tick += (s, e) => RefreshValues();
            timer.Start();
            RefreshValues();
            FormClosed += (s, e) => timer.Dispose();
        }

        // ---------------------------------------------------------------- window chrome
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); DwmSetWindowAttribute(Handle, 19, ref on, 4);   // dark title bar
                int cap = 0x00120C0A; DwmSetWindowAttribute(Handle, 35, ref cap, 4);                                          // caption colour (Windows 11)
            }
            catch { }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var b = new LinearGradientBrush(ClientRectangle, Ui.BgTop, Ui.BgBottom, 90f)) e.Graphics.FillRectangle(b, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics; Ui.Smooth(g); g.ScaleTransform(Ui.S, Ui.S);
            float cw = ClientSize.Width / Ui.S;
            // logo tile
            var tile = new Rectangle(20, 18, 44, 44);
            using (var p = Ui.Round(tile, 12)) using (var b = new LinearGradientBrush(tile, Ui.Blue, Ui.Purple, 45f)) g.FillPath(b, p);
            using (var pen = new Pen(Color.White, 2.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(27, 41), new PointF(34, 41), new PointF(38, 31), new PointF(44, 51), new PointF(48, 41), new PointF(57, 41) });
            using (var f = Ui.F(16f, true)) g.DrawString("HeatSync-ArrowFix", f, Brushes.White, 74, 14);
            using (var f = Ui.F(9f)) using (var b = new SolidBrush(Ui.Dim)) g.DrawString("GAMEPOWER HeatSync LCD düzeltmesi", f, b, 76, 42);
            // version pill
            string v = "v" + Updater.Current.ToString(3);
            using (var f = Ui.F(8.75f, true))
            {
                var sz = g.MeasureString(v, f);
                var pr = new RectangleF(cw - 20 - (sz.Width + 14), 28, sz.Width + 14, 24);
                using (var p = Ui.Round(pr, 12)) { using (var b = new SolidBrush(Color.FromArgb(28, Ui.Blue))) g.FillPath(b, p); using (var pen = new Pen(Color.FromArgb(90, Ui.Blue))) g.DrawPath(pen, p); }
                using (var b = new SolidBrush(Ui.Blue)) g.DrawString(v, f, b, pr, Ui.Center);
            }
            using (var pen = new Pen(Ui.White(18))) g.DrawLine(pen, 0, 606, cw, 606);
        }

        // ---------------------------------------------------------------- layout helpers
        static Caption Head(string text, int x, int y, int w = 400) { return new Caption(text, Ui.F(10.5f, true), Ui.Text, w) { Location = new Point(x, y) }; }

        static void Row(Control parent, int y, string label, Stepper s, List<Control> group)
        {
            var l = new Caption(label, Ui.F(9.75f), Ui.Text, 250) { Location = new Point(20, y + 5) };
            s.Location = new Point(500 - s.Width, y);
            parent.Controls.Add(l); parent.Controls.Add(s);
            if (group != null) { group.Add(l); group.Add(s); }
        }

        static void RangeRow(Control parent, int y, string label, Stepper a, Stepper b, List<Control> group)
        {
            var l = new Caption(label, Ui.F(9.75f), Ui.Text, 200) { Location = new Point(20, y + 5) };
            b.Location = new Point(500 - b.Width, y);
            a.Location = new Point(500 - b.Width - 26 - a.Width, y);
            var dash = new Caption("–", Ui.F(10f), Ui.Dim, 16) { Location = new Point(500 - b.Width - 21, y + 5) };
            parent.Controls.AddRange(new Control[] { l, a, dash, b });
            group.AddRange(new Control[] { l, a, dash, b });
        }

        void ShowPage(int i)
        {
            for (int k = 0; k < pages.Length; k++) pages[k].Visible = k == i;
            Invalidate(true);
        }

        static void Open(string url) { try { Process.Start(url); } catch { } }

        // ---------------------------------------------------------------- behaviour
        void UpdateEnabled()
        {
            bool load = segSource.SelectedIndex == 1;
            foreach (var c in tempRows) c.Enabled = !load;
            foreach (var c in loadRows) c.Enabled = load;
        }

        void ApplyScale()
        {
            if (loading) return;
            float min = (float)nMinC.Value, max = (float)nMaxC.Value;
            if (max - min < 10) { max = min + 10; loading = true; nMaxC.Value = Math.Min(nMaxC.Maximum, (decimal)max); loading = false; max = (float)nMaxC.Value; }
            HeatSyncFix.Lcd.MinC = min; HeatSyncFix.Lcd.MaxC = max;
            HeatSyncFix.Lcd.HysteresisC = (float)nHyst.Value;
            HeatSyncFix.Lcd.LoadSmoothingSec = (float)nSmooth.Value;
            HeatSyncFix.Lcd.LoadHysteresis = (float)nLoadHyst.Value;
            HeatSyncFix.Lcd.Reset();
            br.SaveIni("ArrowMinC", Inv(min)); br.SaveIni("ArrowMaxC", Inv(max)); br.SaveIni("HysteresisC", Inv(nHyst.Value));
            br.SaveIni("LoadSmoothingSec", Inv(nSmooth.Value)); br.SaveIni("LoadHysteresis", Inv(nLoadHyst.Value));
            UpdateScaleText();
        }

        static string Inv(object v) { return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture); }

        void UpdateScaleText()
        {
            float L = HeatSyncFix.Lcd.MinC, H = HeatSyncFix.Lcd.MaxC;
            lblScale.Text = HeatSyncFix.Lcd.UseLoad
                ? "Her ok yaklaşık %12,5 kullanıma karşılık gelir. Değişiklikler anında uygulanır ve kaydedilir."
                : "Her ok yaklaşık " + ((H - L) / HeatSyncFix.Lcd.Levels).ToString("0.#") + " °C'ye karşılık gelir. Değişiklikler anında uygulanır ve kaydedilir.";
        }

        void SetStatus(string text, Color tint) { lblUpdate.Tint = tint; lblUpdate.Text = text; }

        void CheckUpdates()
        {
            btnCheck.Enabled = false; SetStatus("Denetleniyor…", Ui.Dim);
            Task.Run(() => { try { return Tuple.Create(Updater.CheckNewer(), (Exception)null); } catch (Exception ex) { return Tuple.Create((Updater.Release)null, ex); } })
                .ContinueWith(t =>
                {
                    if (IsDisposed) return;
                    btnCheck.Enabled = true;
                    var r = t.Result.Item1; var err = t.Result.Item2;
                    if (err != null) { SetStatus("Denetlenemedi: " + err.Message, Ui.Danger); return; }
                    if (r == null) { pending = null; btnUpdate.Visible = false; SetStatus("En güncel sürüm kurulu (" + Updater.Current.ToString(3) + ").", Ui.Ok); return; }
                    SetStatus("Yeni sürüm var: " + r.Version.ToString(3), Ui.Cyan);
                    ShowPending(r);
                    if (!Updater.CanInstall(r))
                    {
                        if (MessageBox.Show(this, "Yeni sürüm " + r.Version.ToString(3) + " yayınlandı ama otomatik kurulum dosyası yok.\n\nİndirme sayfası açılsın mı?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                            Open(r.PageUrl ?? Updater.ReleasesPage);
                        return;
                    }
                    if (MessageBox.Show(this, "Yeni sürüm " + r.Version.ToString(3) + " kurulsun mu?\n\nProgram birkaç saniyeliğine kapanıp yeniden açılır; ayarlarınız korunur.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        btnCheck.Enabled = false; SetStatus("İndiriliyor ve kuruluyor…", Ui.Dim);
                        br.InstallUpdate(r);
                    }
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void ShowPending(Updater.Release r)
        {
            pending = r;
            btnUpdate.Text = Updater.CanInstall(r) ? "Güncelle  ·  v" + r.Version.ToString(3) : "Yeni sürüm  ·  v" + r.Version.ToString(3);
            btnUpdate.Enabled = true; btnUpdate.Visible = true;
        }

        public void ShowUpdateError(string message)
        {
            if (pending != null) ShowPending(pending);
            btnCheck.Enabled = true; SetStatus("Güncelleme kurulamadı: " + message, Ui.Danger);
        }

        string SafeSelected() { try { return br.GetSelectedGpu(); } catch { return null; } }

        void LoadGpus()
        {
            List<string> gpus = null;
            try { gpus = br.GetGpus(); } catch { }
            cbGpu.Items.Clear(); cbGpu.SelectedItem = null;
            if (gpus == null || gpus.Count == 0)
            {
                cbGpu.Enabled = false; lblGpuNote.Text = "GPU listesi henüz hazır değil (sensörler yükleniyor).";
                return;
            }
            foreach (var g in gpus) cbGpu.Items.Add(g);
            var sel = SafeSelected();
            if (sel != null && cbGpu.Items.Contains(sel)) cbGpu.SelectedItem = sel;
            cbGpu.Enabled = gpus.Count > 1;
            lblGpuNote.Text = gpus.Count == 1 ? "Bu bilgisayarda tek GPU bulundu." : "GPU değişince program birkaç saniyede kendini yeniden başlatır.";
        }

        static decimal Clamp(Stepper n, double v) { return Math.Max(n.Minimum, Math.Min(n.Maximum, (decimal)v)); }

        public void SyncChoice()
        {
            loading = true;
            segSource.SelectedIndex = HeatSyncFix.Lcd.UseLoad ? 1 : 0;
            nMinC.Value = Clamp(nMinC, HeatSyncFix.Lcd.MinC); nMaxC.Value = Clamp(nMaxC, HeatSyncFix.Lcd.MaxC);
            nHyst.Value = Clamp(nHyst, Math.Round(HeatSyncFix.Lcd.HysteresisC, 1)); nSmooth.Value = Clamp(nSmooth, Math.Round(HeatSyncFix.Lcd.LoadSmoothingSec, 1));
            nLoadHyst.Value = Clamp(nLoadHyst, Math.Round(HeatSyncFix.Lcd.LoadHysteresis)); nMinLevel.Value = Clamp(nMinLevel, HeatSyncFix.Lcd.MinLevel);
            try { tgAuto.Checked = br.GetAutostart(); } catch { tgAuto.Checked = false; }
            try { tgUpdate.Checked = br.GetAutoUpdate(); } catch { tgUpdate.Checked = true; }
            loading = false;
            UpdateEnabled();
            UpdateScaleText();
        }

        void RefreshValues()
        {
            if (cbGpu.Items.Count == 0) LoadGpus();
            try { var p = br.GetPendingUpdate == null ? null : br.GetPendingUpdate(); if (p != null && (pending == null || pending.Version != p.Version)) ShowPending(p); } catch { }
            bool waiting = HeatSyncFix.Lcd.LastUpdate == DateTime.MinValue;
            bool load = HeatSyncFix.Lcd.UseLoad;
            var T = HeatSyncFix.Lcd.LastTemp; var U = HeatSyncFix.Lcd.LastLoad; var K = HeatSyncFix.Lcd.LastLevel;
            cardCpu.Waiting = cardGpu.Waiting = waiting; cardCpu.UseLoad = cardGpu.UseLoad = load;
            cardCpu.Temp = T[0]; cardCpu.Load = U[0]; cardCpu.Level = K[0];
            cardGpu.Temp = T[1]; cardGpu.Load = U[1]; cardGpu.Level = K[1];
            cardCpu.Invalidate(); cardGpu.Invalidate();
        }
    }
}
