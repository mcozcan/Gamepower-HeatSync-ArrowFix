// Settings window: live LCD preview, arrow source and scale, minimum arrows, GPU selection,
// Windows start, automatic updates.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HeatSyncArrowFix
{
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
        }

        static readonly Color Accent = Color.FromArgb(234, 88, 12);       // orange
        static readonly Color HeaderBg = Color.FromArgb(24, 24, 27);
        static readonly Color PageBg = Color.FromArgb(246, 246, 248);
        static readonly Color Muted = Color.FromArgb(110, 110, 120);
        const string MadeByUrl = "https://mcozcan.com";

        readonly Bridge br;
        readonly RadioButton rbTemp, rbLoad;
        readonly NumericUpDown nMinC, nMaxC, nHyst, nSmooth, nLoadHyst, nMinLevel;
        readonly CheckBox cbAuto, cbUpdate;
        readonly ComboBox cbGpu;
        readonly Button btnGpu, btnCheck;
        readonly Label lblGpuNote, lblUpdate, lblScale;
        readonly ArrowMeter meter;
        readonly Timer timer;
        bool loading;

        public SettingsForm(Icon icon, Bridge bridge)
        {
            br = bridge;
            Text = "HeatSync-ArrowFix Ayarları";
            Icon = icon;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9.75f);
            BackColor = PageBg;
            ClientSize = new Size(540, 636);

            // ---- header
            var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = HeaderBg };
            header.Controls.Add(new Label { Text = "HeatSync-ArrowFix", ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 15f), AutoSize = true, Location = new Point(18, 8) });
            header.Controls.Add(new Label { Text = "GAMEPOWER HeatSync LCD düzeltmesi  ·  sürüm " + Updater.Current.ToString(3), ForeColor = Color.FromArgb(170, 170, 180), AutoSize = true, Location = new Point(20, 38) });
            var stripe = new Panel { Dock = DockStyle.Top, Height = 3, BackColor = Accent };

            // ---- live preview
            meter = new ArrowMeter { Location = new Point(16, 80), Size = new Size(508, 92) };

            // ---- tabs
            var tabs = new TabControl { Location = new Point(16, 184), Size = new Size(508, 386), Padding = new Point(14, 5) };
            var tArrows = Page("LCD okları"); var tGpu = Page("Ekran kartı"); var tGeneral = Page("Genel ve güncelleme");
            tabs.TabPages.AddRange(new[] { tArrows, tGpu, tGeneral });

            // arrows tab
            int y = 12;
            tArrows.Controls.Add(Heading("Oklar neye göre hareket etsin?", 12, y)); y += 28;
            rbTemp = new RadioButton { Text = "Sıcaklığa göre (CPU / GPU °C)", AutoSize = true, Location = new Point(18, y) }; y += 26;
            rbLoad = new RadioButton { Text = "Kullanım yüzdesine göre (CPU / GPU %)", AutoSize = true, Location = new Point(18, y) }; y += 36;
            tArrows.Controls.AddRange(new Control[] { rbTemp, rbLoad });

            tArrows.Controls.Add(Heading("Ölçek", 12, y)); y += 28;
            nMinC = Num(-20, 100, 0); nMaxC = Num(10, 130, 0); nHyst = Num(0, 10, 1); nSmooth = Num(0, 30, 1); nLoadHyst = Num(0, 20, 0); nMinLevel = Num(0, 7, 0);
            y = Row(tArrows, y, "Sıcaklık aralığı (°C)", nMinC, "–", nMaxC);
            y = Row(tArrows, y, "Titreme payı (°C)", nHyst, null, null);
            y = Row(tArrows, y, "Kullanım ortalaması (sn)", nSmooth, null, null);
            y = Row(tArrows, y, "Kullanım titreme payı (%)", nLoadHyst, null, null);
            y = Row(tArrows, y, "En az yanan ok (0–7)", nMinLevel, null, null);
            lblScale = new Label { ForeColor = Muted, AutoSize = true, MaximumSize = new Size(460, 0), Location = new Point(18, y + 2) };
            var btnDefaults = new Button { Text = "Varsayılanlara dön", AutoSize = true, Location = new Point(320, 12), FlatStyle = FlatStyle.System };
            tArrows.Controls.AddRange(new Control[] { lblScale, btnDefaults });

            // gpu tab
            y = 12;
            tGpu.Controls.Add(Heading("LCD'de hangi ekran kartı gösterilsin?", 12, y)); y += 32;
            cbGpu = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(18, y), Width = 330 };
            btnGpu = new Button { Text = "Uygula", Location = new Point(358, y - 1), Size = new Size(110, 30), Enabled = false, FlatStyle = FlatStyle.System };
            y += 40;
            lblGpuNote = new Label { Text = "GPU değişince program birkaç saniyede kendini yeniden başlatır.", ForeColor = Muted, AutoSize = true, MaximumSize = new Size(460, 0), Location = new Point(18, y) };
            tGpu.Controls.AddRange(new Control[] { cbGpu, btnGpu, lblGpuNote });

            // general tab
            y = 12;
            tGeneral.Controls.Add(Heading("Başlangıç", 12, y)); y += 28;
            cbAuto = new CheckBox { Text = "Windows açılışında otomatik başlat", AutoSize = true, Location = new Point(18, y) }; y += 40;
            tGeneral.Controls.Add(Heading("Güncelleme", 12, y)); y += 28;
            cbUpdate = new CheckBox { Text = "Yeni sürüm çıkınca otomatik indir ve kur", AutoSize = true, Location = new Point(18, y) }; y += 32;
            btnCheck = new Button { Text = "Güncellemeleri denetle", AutoSize = true, Location = new Point(18, y), FlatStyle = FlatStyle.System };
            lblUpdate = new Label { Text = "Kurulu sürüm: " + Updater.Current.ToString(3), ForeColor = Muted, AutoSize = true, MaximumSize = new Size(290, 0), Location = new Point(196, y + 6) };
            y += 50;
            tGeneral.Controls.Add(Heading("Diğer", 12, y)); y += 30;
            var btnLogs = new Button { Text = "Kayıt klasörünü aç", AutoSize = true, Location = new Point(18, y), FlatStyle = FlatStyle.System };
            var btnGit = new Button { Text = "GitHub sayfası", AutoSize = true, Location = new Point(176, y), FlatStyle = FlatStyle.System };
            tGeneral.Controls.AddRange(new Control[] { cbAuto, cbUpdate, btnCheck, lblUpdate, btnLogs, btnGit });

            // ---- footer
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Color.White };
            footer.Paint += (s, e) => e.Graphics.DrawLine(new Pen(Color.FromArgb(225, 225, 230)), 0, 0, footer.Width, 0);
            var made = new LinkLabel { Text = "mcozcan.com tarafından yapılmıştır", AutoSize = true, Location = new Point(18, 17), LinkColor = Accent, ActiveLinkColor = Accent, LinkBehavior = LinkBehavior.HoverUnderline };
            made.LinkClicked += (s, e) => Open(MadeByUrl);
            var close = new Button { Text = "Kapat", Size = new Size(110, 32), Location = new Point(412, 10), DialogResult = DialogResult.OK, FlatStyle = FlatStyle.System };
            close.Click += (s, e) => Close();
            footer.Controls.AddRange(new Control[] { made, close });
            CancelButton = close;

            Controls.AddRange(new Control[] { meter, tabs, footer, stripe, header });

            // ---- values and events
            SyncChoice();
            rbTemp.CheckedChanged += (s, e) => { if (!loading && rbTemp.Checked) { br.SetSource(false); UpdateScaleText(); } };
            rbLoad.CheckedChanged += (s, e) => { if (!loading && rbLoad.Checked) { br.SetSource(true); UpdateScaleText(); } };
            nMinC.ValueChanged += (s, e) => ApplyScale();
            nMaxC.ValueChanged += (s, e) => ApplyScale();
            nHyst.ValueChanged += (s, e) => ApplyScale();
            nSmooth.ValueChanged += (s, e) => ApplyScale();
            nLoadHyst.ValueChanged += (s, e) => ApplyScale();
            nMinLevel.ValueChanged += (s, e) => { if (loading) return; HeatSyncFix.Lcd.SetMinLevel((int)nMinLevel.Value); br.SaveIni("MinLevel", ((int)nMinLevel.Value).ToString()); };
            btnDefaults.Click += (s, e) =>
            {
                loading = true;
                nMinC.Value = 0; nMaxC.Value = 100; nHyst.Value = 1; nSmooth.Value = 3; nLoadHyst.Value = 3; nMinLevel.Value = 1;
                loading = false;
                ApplyScale();
                HeatSyncFix.Lcd.SetMinLevel(1); br.SaveIni("MinLevel", "1");
            };
            cbAuto.CheckedChanged += (s, e) =>
            {
                if (loading) return;
                string err = br.SetAutostart(cbAuto.Checked);
                if (err != null)
                {
                    MessageBox.Show(this, "Otomatik başlatma ayarlanamadı:\n" + err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    loading = true; try { cbAuto.Checked = br.GetAutostart(); } catch { cbAuto.Checked = false; } loading = false;
                }
            };
            cbUpdate.CheckedChanged += (s, e) => { if (!loading) br.SetAutoUpdate(cbUpdate.Checked); };
            btnCheck.Click += (s, e) => CheckUpdates();
            btnLogs.Click += (s, e) => br.OpenLogs();
            btnGit.Click += (s, e) => Open("https://github.com/" + Updater.Repo);

            LoadGpus();
            cbGpu.SelectedIndexChanged += (s, e) => btnGpu.Enabled = cbGpu.SelectedItem != null && (string)cbGpu.SelectedItem != SafeSelected();
            btnGpu.Click += (s, e) =>
            {
                var g = cbGpu.SelectedItem as string;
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

        // ---------------------------------------------------------------- layout helpers
        static TabPage Page(string text) { return new TabPage(text) { BackColor = Color.White, UseVisualStyleBackColor = false }; }
        static Label Heading(string text, int x, int y) { return new Label { Text = text, Font = new Font("Segoe UI Semibold", 10.5f), AutoSize = true, Location = new Point(x, y) }; }
        static NumericUpDown Num(int min, int max, int decimals)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = decimals, Increment = decimals > 0 ? 0.5m : 1, Width = 70, TextAlign = HorizontalAlignment.Right };
        }
        static int Row(Control parent, int y, string label, NumericUpDown a, string sep, NumericUpDown b)
        {
            parent.Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(18, y + 3) });
            a.Location = new Point(230, y); parent.Controls.Add(a);
            if (b != null)
            {
                parent.Controls.Add(new Label { Text = sep, AutoSize = true, Location = new Point(306, y + 3) });
                b.Location = new Point(324, y); parent.Controls.Add(b);
            }
            return y + 32;
        }
        static void Open(string url) { try { Process.Start(url); } catch { } }

        // ---------------------------------------------------------------- behaviour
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
            var L = HeatSyncFix.Lcd.MinC; var H = HeatSyncFix.Lcd.MaxC;
            lblScale.Text = HeatSyncFix.Lcd.UseLoad
                ? "Her ok yaklaşık %12,5 kullanıma karşılık gelir. Değişiklikler anında uygulanır ve kaydedilir."
                : "Her ok yaklaşık " + ((H - L) / HeatSyncFix.Lcd.Levels).ToString("0.#") + " °C'ye karşılık gelir. Değişiklikler anında uygulanır ve kaydedilir.";
        }

        void CheckUpdates()
        {
            btnCheck.Enabled = false; lblUpdate.Text = "Denetleniyor…";
            Task.Run(() => { try { return Tuple.Create(Updater.CheckNewer(), (Exception)null); } catch (Exception ex) { return Tuple.Create((Updater.Release)null, ex); } })
                .ContinueWith(t =>
                {
                    if (IsDisposed) return;
                    btnCheck.Enabled = true;
                    var r = t.Result.Item1; var err = t.Result.Item2;
                    if (err != null) { lblUpdate.Text = "Denetlenemedi: " + err.Message; return; }
                    if (r == null) { lblUpdate.Text = "En güncel sürüm kurulu (" + Updater.Current.ToString(3) + ")."; return; }
                    lblUpdate.Text = "Yeni sürüm var: " + r.Version.ToString(3);
                    if (!Updater.CanInstall(r))
                    {
                        if (MessageBox.Show(this, "Yeni sürüm " + r.Version.ToString(3) + " yayınlandı ama otomatik kurulum dosyası yok.\n\nİndirme sayfası açılsın mı?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                            Open(r.PageUrl ?? Updater.ReleasesPage);
                        return;
                    }
                    if (MessageBox.Show(this, "Yeni sürüm " + r.Version.ToString(3) + " kurulsun mu?\n\nProgram birkaç saniyeliğine kapanıp yeniden açılır; ayarlarınız korunur.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        btnCheck.Enabled = false; lblUpdate.Text = "İndiriliyor ve kuruluyor…";
                        br.InstallUpdate(r);
                    }
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        public void ShowUpdateError(string message)
        {
            btnCheck.Enabled = true; lblUpdate.Text = "Güncelleme kurulamadı: " + message;
        }

        string SafeSelected() { try { return br.GetSelectedGpu(); } catch { return null; } }

        void LoadGpus()
        {
            List<string> gpus = null;
            try { gpus = br.GetGpus(); } catch { }
            cbGpu.Items.Clear();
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

        static decimal Clamp(NumericUpDown n, double v) { return Math.Max(n.Minimum, Math.Min(n.Maximum, (decimal)v)); }

        public void SyncChoice()
        {
            loading = true;
            rbTemp.Checked = !HeatSyncFix.Lcd.UseLoad; rbLoad.Checked = HeatSyncFix.Lcd.UseLoad;
            nMinC.Value = Clamp(nMinC, HeatSyncFix.Lcd.MinC); nMaxC.Value = Clamp(nMaxC, HeatSyncFix.Lcd.MaxC);
            nHyst.Value = Clamp(nHyst, Math.Round(HeatSyncFix.Lcd.HysteresisC, 1)); nSmooth.Value = Clamp(nSmooth, Math.Round(HeatSyncFix.Lcd.LoadSmoothingSec, 1));
            nLoadHyst.Value = Clamp(nLoadHyst, Math.Round(HeatSyncFix.Lcd.LoadHysteresis)); nMinLevel.Value = Clamp(nMinLevel, HeatSyncFix.Lcd.MinLevel);
            try { cbAuto.Checked = br.GetAutostart(); } catch { cbAuto.Checked = false; }
            try { cbUpdate.Checked = br.GetAutoUpdate(); } catch { cbUpdate.Checked = true; }
            loading = false;
            UpdateScaleText();
        }

        void RefreshValues()
        {
            if (cbGpu.Items.Count == 0) LoadGpus();
            meter.Waiting = HeatSyncFix.Lcd.LastUpdate == DateTime.MinValue;
            meter.UseLoad = HeatSyncFix.Lcd.UseLoad;
            meter.Temp = (float[])HeatSyncFix.Lcd.LastTemp.Clone();
            meter.Load = (float[])HeatSyncFix.Lcd.LastLoad.Clone();
            meter.Level = (int[])HeatSyncFix.Lcd.LastLevel.Clone();
            meter.Invalidate();
        }

        // ---------------------------------------------------------------- live preview of the two LCD arrow rows
        sealed class ArrowMeter : Control
        {
            public bool Waiting = true, UseLoad;
            public float[] Temp = { float.NaN, float.NaN }, Load = { float.NaN, float.NaN };
            public int[] Level = { -1, -1 };

            public ArrowMeter() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }

            static string F(float v, string unit) { return float.IsNaN(v) ? "–" : ((int)Math.Round(v)) + unit; }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                var rc = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var path = Round(rc, 10)) using (var bg = new SolidBrush(Color.FromArgb(24, 24, 27))) g.FillPath(bg, path);
                using (var small = new Font("Segoe UI", 8.25f)) using (var big = new Font("Segoe UI Semibold", 11f))
                using (var dim = new SolidBrush(Color.FromArgb(150, 150, 160))) using (var white = new SolidBrush(Color.White))
                {
                    if (Waiting)
                    {
                        g.DrawString("LCD bağlantısı bekleniyor…", big, dim, 16, Height / 2 - 10);
                        return;
                    }
                    g.DrawString("ŞU AN LCD'YE GİDEN  ·  oklar " + (UseLoad ? "kullanım %" : "sıcaklık °C") + " değerine göre", small, dim, 14, 6);
                    for (int side = 0; side < 2; side++)
                    {
                        int y = 28 + side * 30;
                        g.DrawString(side == 0 ? "CPU" : "GPU", big, white, 14, y);
                        g.DrawString(F(Temp[side], " °C") + "   " + F(Load[side], " %"), big, white, 62, y);
                        // the LCD shows the level (0..7) as that many lit arrows
                        int segW = 28, gap = 5, x0 = Width - 14 - 7 * segW - 6 * gap;
                        for (int i = 0; i < 7; i++)
                        {
                            bool on = i < Level[side];
                            var col = on ? Lerp(Color.FromArgb(34, 197, 94), Color.FromArgb(239, 68, 68), i / 6f) : Color.FromArgb(55, 55, 62);
                            using (var b = new SolidBrush(col)) using (var p = Round(new Rectangle(x0 + i * (segW + gap), y + 3, segW, 16), 4)) g.FillPath(b, p);
                        }
                    }
                }
            }

            static Color Lerp(Color a, Color b, float t)
            {
                return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
            }

            static GraphicsPath Round(Rectangle r, int rad)
            {
                var p = new GraphicsPath(); int d = rad * 2;
                p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure(); return p;
            }
        }
    }
}
