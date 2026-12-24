using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LyricsMeter
{
    /// <summary>
    /// Apple HIG / macOS Sequoia inspired borderless Custom Appearance editor.
    /// Features a rounded translucent inspector panel with non-clipping pill controls,
    /// a rich ambient live preview stage that feeds real backdrop pixels to Liquid Glass
    /// (preventing raw unblurred code bleed or overflow), and sleek action buttons.
    /// </summary>
    internal sealed class ThemeEditor : Form
    {
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private CustomTheme _value;
        private readonly bool _systemLight;
        private bool _loading, _ready, _networkSelected;
        private float _s = 1f;

        private readonly MacDropdown _preset;
        private readonly MacDropdown _layout;
        private readonly MacDropdown _material;
        private readonly MacDropdown _appearance;
        private readonly MacDropdown _font;
        private readonly MacStepper _radius;
        private readonly MacStepper _opacity;
        private readonly SwatchButton _down;
        private readonly SwatchButton _up;
        private readonly ToggleChip _art;
        private readonly ToggleChip _lyrics;
        private readonly ToggleChip _graph;
        private readonly ToggleChip _compact;
        private readonly SegmentedToggle _previewSwitch;
        private readonly MacButton _resetBtn, _cancelBtn, _saveBtn, _closeBtn;

        private readonly Rectangle _stageRect;
        private Bitmap _stageBackdrop;
        private readonly MusicPopup _player = new MusicPopup();
        private readonly FlyoutForm _network = new FlyoutForm();
        private readonly double[] _historyDown = new double[36], _historyUp = new double[36];

        internal ThemeEditor(bool systemLight)
        {
            _systemLight = systemLight;
            _value = CustomTheme.Load();
            _s = this.DeviceScale();

            Text = "Custom appearance";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.FromArgb(14, 14, 24);

            int W = S(864), H = S(556);
            ClientSize = new Size(W, H);
            using (var rgn = LiquidGlass.RoundedRect(new RectangleF(0, 0, W, H), S(20)))
                Region = new Region(rgn);

            // Header close button
            _closeBtn = new MacButton("×", false, true) { Bounds = new Rectangle(W - S(42), S(14), S(28), S(28)) };
            _closeBtn.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            // Left inspector panel controls (generous 108px label column — ZERO clipping!)
            int leftX = S(22), trayW = S(356);
            int lblX = leftX + S(16), ctrlX = leftX + S(124), ctrlW = trayW - S(140);
            int ry = S(76), rowH = S(38);

            _preset = new MacDropdown(Slice(ThemePalette.Names, 8));
            _layout = new MacDropdown(new[] { "Sidecar", "Stacked", "Editorial", "Console", "Poster", "Deck", "Classic" });
            _material = new MacDropdown(new[] { "Solid", "Liquid glass", "Frosted" });
            _appearance = new MacDropdown(new[] { "System", "Light", "Dark" });
            _font = new MacDropdown(new[] { "Preset", "Editorial", "Monospace", "System" });
            _radius = new MacStepper(0, 32, 2, 16);
            _opacity = new MacStepper(18, 100, 4, 80);

            _preset.Bounds = new Rectangle(ctrlX, ry, ctrlW, S(30)); ry += rowH;
            _layout.Bounds = new Rectangle(ctrlX, ry, ctrlW, S(30)); ry += rowH;
            _material.Bounds = new Rectangle(ctrlX, ry, ctrlW, S(30)); ry += rowH;
            _appearance.Bounds = new Rectangle(ctrlX, ry, ctrlW, S(30)); ry += rowH;
            _font.Bounds = new Rectangle(ctrlX, ry, ctrlW, S(30)); ry += rowH;
            _radius.Bounds = new Rectangle(ctrlX, ry, S(124), S(30)); ry += rowH;
            _opacity.Bounds = new Rectangle(ctrlX, ry, S(124), S(30)); ry += rowH;

            int swGap = S(8), swW = (ctrlW - swGap) / 2;
            _down = new SwatchButton("Download") { Bounds = new Rectangle(ctrlX, ry, swW, S(30)) };
            _up = new SwatchButton("Upload") { Bounds = new Rectangle(ctrlX + swW + swGap, ry, ctrlW - swW - swGap, S(30)) };
            ry += rowH + S(18);

            int chipGap = S(8), chipW = (trayW - S(32) - chipGap) / 2;
            _art = new ToggleChip("Artwork") { Bounds = new Rectangle(lblX, ry, chipW, S(32)) };
            _lyrics = new ToggleChip("Lyrics") { Bounds = new Rectangle(lblX + chipW + chipGap, ry, chipW, S(32)) };
            _graph = new ToggleChip("Graph") { Bounds = new Rectangle(lblX, ry + S(40), chipW, S(32)) };
            _compact = new ToggleChip("Compact") { Bounds = new Rectangle(lblX + chipW + chipGap, ry + S(40), chipW, S(32)) };

            // Right live preview stage (444px wide — easily fits 380px Liquid Glass!)
            int stX = leftX + trayW + S(18);
            int stW = W - stX - S(22);
            _previewSwitch = new SegmentedToggle(new[] { "Player", "Network" })
            {
                Bounds = new Rectangle(stX + (stW - S(196)) / 2, S(68), S(196), S(32))
            };
            _stageRect = new Rectangle(stX, S(112), stW, H - S(186));
            BuildStageBackdrop();

            // Bottom action bar
            int btnY = H - S(52);
            _resetBtn = new MacButton("Reset", false, false) { Bounds = new Rectangle(W - S(286), btnY, S(80), S(34)) };
            _cancelBtn = new MacButton("Cancel", false, false) { Bounds = new Rectangle(W - S(196), btnY, S(84), S(34)) };
            _saveBtn = new MacButton("Save", true, false) { Bounds = new Rectangle(W - S(102), btnY, S(80), S(34)) };

            Controls.AddRange(new Control[] {
                _closeBtn, _preset, _layout, _material, _appearance, _font,
                _radius, _opacity, _down, _up, _art, _lyrics, _graph, _compact,
                _previewSwitch, _resetBtn, _cancelBtn, _saveBtn
            });

            _previewSwitch.SelectedIndexChanged += idx => { _networkSelected = idx == 1; RefreshPreview(); };
            _saveBtn.Click += (s, e) =>
            {
                ReadFields();
                try { _value.Save(); DialogResult = DialogResult.OK; Close(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not save appearance", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            _cancelBtn.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            _resetBtn.Click += (s, e) => { _value = new CustomTheme(); FillFields(); RefreshPreview(); };
            _down.Click += (s, e) => PickColor(true);
            _up.Click += (s, e) => PickColor(false);

            _preset.SelectedIndexChanged += idx =>
            {
                if (_loading) return;
                var t = ThemePalette.For(idx, _systemLight);
                _value.BasePreset = idx; _value.Layout = (int)t.Layout; _value.Material = (int)t.Material;
                _value.Radius = (int)t.Radius; _value.Opacity = t.SurfaceOpacity;
                _value.Down = t.Down.ToArgb(); _value.Up = t.Up.ToArgb(); _value.Font = 0;
                _value.Appearance = t.Light ? 1 : 2;
                FillFields(); RefreshPreview();
            };
            _layout.SelectedIndexChanged += idx => Changed();
            _material.SelectedIndexChanged += idx => Changed();
            _appearance.SelectedIndexChanged += idx => Changed();
            _font.SelectedIndexChanged += idx => Changed();
            _radius.ValueChanged += v => Changed();
            _opacity.ValueChanged += v => Changed();
            foreach (var ch in new[] { _art, _lyrics, _graph, _compact })
                ch.CheckedChanged += (s, e) => Changed();

            for (int i = 0; i < _historyDown.Length; i++)
            {
                _historyDown[i] = (1.7 + Math.Sin(i * .7) * .6 + Math.Cos(i * 1.7) * .4) * 1024 * 1024;
                _historyUp[i] = (.35 + Math.Sin(i * .9) * .14) * 1024 * 1024;
            }

            AcceptButton = null;
            FillFields();
            Shown += (s, e) => { _ready = true; RefreshPreview(); Activate(); };
            Move += (s, e) => PlacePreview();
            Resize += (s, e) => PlacePreview();
        }

        private int S(float px) { return (int)Math.Round(px * _s); }
        private static string[] Slice(string[] src, int n) { var dst = new string[n]; Array.Copy(src, dst, n); return dst; }

        private void BuildStageBackdrop()
        {
            if (_stageBackdrop != null) _stageBackdrop.Dispose();
            var bmp = new Bitmap(Math.Max(2, _stageRect.Width), Math.Max(2, _stageRect.Height), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var full = new RectangleF(0, 0, bmp.Width, bmp.Height);
                using (var baseG = new LinearGradientBrush(full, Color.FromArgb(22, 24, 52), Color.FromArgb(14, 18, 38), 135f))
                    g.FillRectangle(baseG, full);
                // Soft macOS Sequoia-style colorful mesh orbs so Liquid Glass bends rich hues!
                DrawOrb(g, bmp.Width * 0.20f, bmp.Height * 0.28f, bmp.Width * 0.68f, Color.FromArgb(185, 118, 72, 232));
                DrawOrb(g, bmp.Width * 0.80f, bmp.Height * 0.30f, bmp.Width * 0.62f, Color.FromArgb(175, 58, 174, 248));
                DrawOrb(g, bmp.Width * 0.52f, bmp.Height * 0.78f, bmp.Width * 0.72f, Color.FromArgb(155, 242, 116, 152));
                DrawOrb(g, bmp.Width * 0.22f, bmp.Height * 0.82f, bmp.Width * 0.52f, Color.FromArgb(115, 76, 212, 184));
            }
            _stageBackdrop = bmp;
        }

        private static void DrawOrb(Graphics g, float cx, float cy, float d, Color col)
        {
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(cx - d * 0.5f, cy - d * 0.5f, d, d);
                using (var pgb = new PathGradientBrush(p))
                {
                    pgb.CenterColor = col;
                    pgb.SurroundColors = new[] { Color.Transparent };
                    g.FillPath(pgb, p);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < S(52))
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var full = new RectangleF(0, 0, Width, Height);

            // Deep Sequoia twilight canvas
            using (var bg = new LinearGradientBrush(full, Color.FromArgb(24, 22, 40), Color.FromArgb(12, 11, 22), 140f))
                g.FillRectangle(bg, full);
            DrawOrb(g, Width * 0.14f, Height * 0.08f, Width * 0.58f, Color.FromArgb(46, 152, 98, 240));
            DrawOrb(g, Width * 0.88f, Height * 0.92f, Width * 0.52f, Color.FromArgb(38, 64, 178, 242));

            // Header title
            using (var tf = ThemePalette.MakeFont(ThemePalette.UiFamily, S(16f), true))
            using (var tb = new SolidBrush(Color.White))
                g.DrawString("Custom Appearance", tf, tb, new RectangleF(S(24), S(14), S(320), S(28)), new StringFormat { LineAlignment = StringAlignment.Center });
            using (var div = new Pen(Color.FromArgb(26, 255, 255, 255), 1f))
                g.DrawLine(div, S(22), S(52), Width - S(22), S(52));

            // Left inspector glass tray
            var leftTray = new RectangleF(S(22), S(64), S(356), Height - S(130));
            using (var lp = LiquidGlass.RoundedRect(leftTray, S(16)))
            using (var lf = new SolidBrush(Color.FromArgb(88, 26, 24, 44)))
            using (var lr = new Pen(Color.FromArgb(52, 224, 214, 255), 1f))
            { g.FillPath(lf, lp); g.DrawPath(lr, lp); }

            // Inspector row labels (108px wide — ZERO clipping!)
            string[] labels = { "Start from", "Layout", "Surface", "Appearance", "Typography", "Corners", "Opacity", "Accents" };
            int lblX = S(38), ry = S(76), rowH = S(38);
            using (var lf = ThemePalette.MakeFont(ThemePalette.UiFamily, S(11.5f), false))
            using (var lb = new SolidBrush(Color.FromArgb(218, 232, 228, 252)))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
                for (int i = 0; i < labels.Length; i++)
                    g.DrawString(labels[i], lf, lb, new RectangleF(lblX, ry + i * rowH, S(104), S(30)), sf);

            using (var sep = new Pen(Color.FromArgb(24, 255, 255, 255), 1f))
                g.DrawLine(sep, S(36), ry + 8 * rowH + S(6), S(364), ry + 8 * rowH + S(6));

            // Right Live Preview Stage with vivid Sequoia mesh backdrop
            using (var sp = LiquidGlass.RoundedRect(_stageRect, S(18)))
            {
                var st = g.Save();
                g.SetClip(sp);
                if (_stageBackdrop != null) g.DrawImageUnscaled(_stageBackdrop, _stageRect.Location);
                g.Restore(st);
                using (var sr = new Pen(Color.FromArgb(72, 255, 255, 255), 1.2f))
                    g.DrawPath(sr, sp);
            }

            // Outer Apple hairline glass rim
            using (var bp = LiquidGlass.RoundedRect(new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f), S(20)))
            using (var br = new Pen(Color.FromArgb(118, 220, 214, 255), 1.2f))
                g.DrawPath(br, bp);
        }

        private void FillFields()
        {
            _loading = true;
            _preset.SelectedIndex = _value.BasePreset;
            _layout.SelectedIndex = _value.Layout;
            _material.SelectedIndex = _value.Material;
            _appearance.SelectedIndex = _value.Appearance;
            _font.SelectedIndex = _value.Font;
            _radius.Value = _value.Radius;
            _opacity.Value = _value.Opacity;
            _compact.Checked = _value.Compact;
            _art.Checked = _value.ShowArt;
            _lyrics.Checked = _value.ShowLyrics;
            _graph.Checked = _value.ShowGraph;
            _down.SwatchColor = Color.FromArgb(_value.Down);
            _up.SwatchColor = Color.FromArgb(_value.Up);
            _opacity.Enabled = _value.Material != 0;
            _loading = false;
        }

        private void ReadFields()
        {
            _value.BasePreset = _preset.SelectedIndex;
            _value.Layout = _layout.SelectedIndex;
            _value.Material = _material.SelectedIndex;
            _value.Appearance = _appearance.SelectedIndex;
            _value.Font = _font.SelectedIndex;
            _value.Radius = _radius.Value;
            _value.Opacity = _opacity.Value;
            _value.Compact = _compact.Checked;
            _value.ShowArt = _art.Checked;
            _value.ShowLyrics = _lyrics.Checked;
            _value.ShowGraph = _graph.Checked;
        }

        private void Changed() { if (_loading) return; ReadFields(); _opacity.Enabled = _value.Material != 0; RefreshPreview(); }

        private void PickColor(bool down)
        {
            using (var dialog = new ColorDialog { Color = Color.FromArgb(down ? _value.Down : _value.Up), FullOpen = true })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    if (down) _value.Down = dialog.Color.ToArgb();
                    else _value.Up = dialog.Color.ToArgb();
                    FillFields();
                    RefreshPreview();
                }
        }

        private Bitmap SliceStageBackdrop(Form popup)
        {
            if (_stageBackdrop == null || popup.Width < 2 || popup.Height < 2) return null;
            int sx = Math.Max(0, (_stageRect.Width - popup.Width) / 2);
            int sy = Math.Max(0, (_stageRect.Height - popup.Height) / 2);
            var crop = new Bitmap(popup.Width, popup.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(crop))
            {
                g.DrawImage(_stageBackdrop, new Rectangle(0, 0, crop.Width, crop.Height),
                    new Rectangle(sx, sy, Math.Min(popup.Width, _stageRect.Width - sx), Math.Min(popup.Height, _stageRect.Height - sy)), GraphicsUnit.Pixel);
            }
            return crop;
        }

        private void RefreshPreview()
        {
            if (!_ready) return;
            var theme = ThemePalette.For(8, _systemLight, _value);
            if (_networkSelected)
            {
                _player.Hide();
                _network.ApplyTheme(theme);
                using (var bg = SliceStageBackdrop(_network))
                    _network.SetPreviewBackdrop(bg);
                _network.Render(theme, 3.1e6, 450000, 5.26e6, 1.025e6, 1331439862, 299892736, true, _historyDown, _historyUp, 0);
                if (_network.Owner != this) _network.Owner = this;
                if (!_network.Visible) _network.Show();
            }
            else
            {
                _network.Hide();
                _player.Preview(theme);
                using (var bg = SliceStageBackdrop(_player))
                    _player.SetPreviewBackdrop(bg);
                if (_player.Owner != this) _player.Owner = this;
                if (!_player.Visible) _player.Show();
            }
            PlacePreview();
        }

        private void PlacePreview()
        {
            if (!_ready) return;
            Form popup = _networkSelected ? (Form)_network : _player;
            Point origin = PointToScreen(_stageRect.Location);
            popup.Location = new Point(
                origin.X + (_stageRect.Width - popup.Width) / 2,
                origin.Y + (_stageRect.Height - popup.Height) / 2);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _player.Dispose();
                _network.Dispose();
                if (_stageBackdrop != null) _stageBackdrop.Dispose();
            }
            base.Dispose(disposing);
        }

        // === Custom Apple-style controls ===

        private sealed class MacButton : Control
        {
            private readonly bool _primary, _round;
            private bool _hover, _press;
            internal MacButton(string text, bool primary, bool round)
            {
                Text = text; _primary = primary; _round = round;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent; Cursor = Cursors.Hand;
            }
            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; _press = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { _press = true; Invalidate(); base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { _press = false; Invalidate(); base.OnMouseUp(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var r = new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f);
                using (var p = LiquidGlass.RoundedRect(r, _round ? r.Height * 0.5f : r.Height * 0.5f))
                {
                    if (_primary)
                    {
                        using (var fill = new LinearGradientBrush(r, _press ? Color.FromArgb(148, 102, 238) : _hover ? Color.FromArgb(188, 146, 255) : Color.FromArgb(166, 122, 252), Color.FromArgb(118, 82, 224), 90f))
                        using (var rim = new Pen(Color.FromArgb(165, 255, 255, 255), 1f))
                        { g.FillPath(fill, p); g.DrawPath(rim, p); }
                    }
                    else
                    {
                        using (var fill = new SolidBrush(Color.FromArgb(_press ? 78 : _hover ? 52 : 30, 255, 255, 255)))
                        using (var rim = new Pen(Color.FromArgb(_hover ? 120 : 62, 255, 255, 255), 1f))
                        { g.FillPath(fill, p); g.DrawPath(rim, p); }
                    }
                }
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, _round ? 14f : 11.5f, _primary || _round))
                using (var b = new SolidBrush(Color.White))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(Text, font, b, r, sf);
            }
        }

        private sealed class SwatchButton : Control
        {
            internal Color SwatchColor = Color.CornflowerBlue;
            private bool _hover;
            internal SwatchButton(string text)
            {
                Text = text;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent; Cursor = Cursors.Hand;
            }
            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var r = new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f);
                using (var p = LiquidGlass.RoundedRect(r, r.Height * 0.5f))
                using (var f = new SolidBrush(Color.FromArgb(_hover ? 56 : 36, 255, 255, 255)))
                using (var rim = new Pen(Color.FromArgb(_hover ? 132 : 70, 255, 255, 255), 1f))
                { g.FillPath(f, p); g.DrawPath(rim, p); }
                float d = 12f;
                var dot = new RectangleF(9f, (Height - d) * 0.5f, d, d);
                using (var sb = new SolidBrush(SwatchColor))
                using (var sr = new Pen(Color.FromArgb(180, Color.White), 1f))
                { g.FillEllipse(sb, dot); g.DrawEllipse(sr, dot); }
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 10.5f, false))
                using (var tb = new SolidBrush(Color.White))
                using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(Text, font, tb, new RectangleF(26f, 0, Width - 32f, Height), sf);
            }
        }

        private sealed class ToggleChip : Control
        {
            private bool _checked, _hover;
            internal event EventHandler CheckedChanged;
            internal bool Checked { get { return _checked; } set { if (_checked != value) { _checked = value; Invalidate(); } } }
            internal ToggleChip(string text)
            {
                Text = text;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent; Cursor = Cursors.Hand;
            }
            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnClick(EventArgs e)
            {
                _checked = !_checked; Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                base.OnClick(e);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var r = new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f);
                using (var p = LiquidGlass.RoundedRect(r, r.Height * 0.5f))
                using (var f = new SolidBrush(_checked ? Color.FromArgb(196, 152, 108, 248) : Color.FromArgb(_hover ? 48 : 28, 255, 255, 255)))
                using (var rim = new Pen(Color.FromArgb(_checked ? 190 : 62, 255, 255, 255), 1f))
                { g.FillPath(f, p); g.DrawPath(rim, p); }
                using (var dot = new SolidBrush(_checked ? Color.White : Color.FromArgb(130, 224, 218, 246)))
                    g.FillEllipse(dot, 12f, (Height - 7f) * 0.5f, 7f, 7f);
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 11f, _checked))
                using (var tb = new SolidBrush(Color.White))
                using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
                    g.DrawString(Text, font, tb, new RectangleF(26f, 0, Width - 32f, Height), sf);
            }
        }

        private sealed class SegmentedToggle : Control
        {
            private readonly string[] _items;
            private int _index;
            internal event Action<int> SelectedIndexChanged;
            internal SegmentedToggle(string[] items)
            {
                _items = items;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent; Cursor = Cursors.Hand;
            }
            protected override void OnMouseClick(MouseEventArgs e)
            {
                int idx = Math.Max(0, Math.Min(_items.Length - 1, (int)(e.X / (float)Math.Max(1, Width) * _items.Length)));
                if (idx != _index) { _index = idx; Invalidate(); if (SelectedIndexChanged != null) SelectedIndexChanged(_index); }
                base.OnMouseClick(e);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var r = new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f);
                using (var p = LiquidGlass.RoundedRect(r, r.Height * 0.5f))
                using (var f = new SolidBrush(Color.FromArgb(42, 255, 255, 255)))
                using (var rim = new Pen(Color.FromArgb(62, 255, 255, 255), 1f))
                { g.FillPath(f, p); g.DrawPath(rim, p); }
                float sw = (Width - 6f) / _items.Length;
                var pill = new RectangleF(3f + _index * sw, 3f, sw, Height - 6f);
                using (var pp = LiquidGlass.RoundedRect(pill, pill.Height * 0.5f))
                using (var pf = new SolidBrush(Color.FromArgb(236, 248, 246, 255)))
                    g.FillPath(pf, pp);
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 11f, true))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    for (int i = 0; i < _items.Length; i++)
                    {
                        using (var tb = new SolidBrush(i == _index ? Color.FromArgb(24, 20, 38) : Color.White))
                            g.DrawString(_items[i], font, tb, new RectangleF(3f + i * sw, 0, sw, Height), sf);
                    }
            }
        }

        private sealed class MacStepper : Control
        {
            private readonly int _min, _max, _step;
            private int _value;
            internal event Action<int> ValueChanged;
            internal int Value { get { return _value; } set { int c = Math.Max(_min, Math.Min(_max, value)); if (c != _value) { _value = c; Invalidate(); } } }
            internal MacStepper(int min, int max, int step, int value)
            {
                _min = min; _max = max; _step = step; _value = value;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent; Cursor = Cursors.Hand;
            }
            protected override void OnMouseClick(MouseEventArgs e)
            {
                if (!Enabled) return;
                int delta = e.X < Width / 3 ? -_step : e.X > Width * 2 / 3 ? _step : 0;
                if (delta != 0)
                {
                    int next = Math.Max(_min, Math.Min(_max, _value + delta));
                    if (next != _value) { _value = next; Invalidate(); if (ValueChanged != null) ValueChanged(_value); }
                }
                base.OnMouseClick(e);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var r = new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f);
                using (var p = LiquidGlass.RoundedRect(r, r.Height * 0.5f))
                using (var f = new SolidBrush(Color.FromArgb(Enabled ? 36 : 16, 255, 255, 255)))
                using (var rim = new Pen(Color.FromArgb(Enabled ? 72 : 30, 255, 255, 255), 1f))
                { g.FillPath(f, p); g.DrawPath(rim, p); }
                Color ink = Enabled ? Color.White : Color.FromArgb(110, 255, 255, 255);
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 11.5f, true))
                using (var b = new SolidBrush(ink))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("−", font, b, new RectangleF(4, 0, Width / 3f - 4, Height), sf);
                    g.DrawString(_value.ToString(), font, b, new RectangleF(Width / 3f, 0, Width / 3f, Height), sf);
                    g.DrawString("+", font, b, new RectangleF(Width * 2 / 3f, 0, Width / 3f - 4, Height), sf);
                }
            }
        }

        private sealed class MacDropdown : Control
        {
            private readonly string[] _items;
            private int _index;
            private bool _hover;
            internal event Action<int> SelectedIndexChanged;
            internal int SelectedIndex { get { return _index; } set { int c = Math.Max(0, Math.Min(_items.Length - 1, value)); if (c != _index) { _index = c; Invalidate(); } } }
            internal MacDropdown(string[] items)
            {
                _items = items;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent; Cursor = Cursors.Hand;
            }
            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnClick(EventArgs e)
            {
                var menu = new ContextMenuStrip { ShowImageMargin = false, Renderer = new DarkMenuRenderer(ThemePalette.For(0, false)) };
                for (int i = 0; i < _items.Length; i++)
                {
                    int idx = i;
                    var item = new ToolStripMenuItem(_items[i]) { Checked = (i == _index) };
                    item.Click += (s, ev) => { _index = idx; Invalidate(); if (SelectedIndexChanged != null) SelectedIndexChanged(_index); };
                    menu.Items.Add(item);
                }
                menu.Show(this, new Point(0, Height + 2));
                base.OnClick(e);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var r = new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f);
                using (var p = LiquidGlass.RoundedRect(r, r.Height * 0.5f))
                using (var f = new SolidBrush(Color.FromArgb(_hover ? 52 : 34, 255, 255, 255)))
                using (var rim = new Pen(Color.FromArgb(_hover ? 128 : 68, 255, 255, 255), 1f))
                { g.FillPath(f, p); g.DrawPath(rim, p); }
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 11f, false))
                using (var b = new SolidBrush(Color.White))
                using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(_items[_index], font, b, new RectangleF(13f, 0, Width - 34f, Height), sf);
                using (var pen = new Pen(Color.FromArgb(200, 255, 255, 255), 1.5f))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    float cx = Width - 16f, cy = Height * 0.5f;
                    g.DrawLine(pen, cx - 3.6f, cy - 1.6f, cx, cy + 2.0f);
                    g.DrawLine(pen, cx, cy + 2.0f, cx + 3.6f, cy - 1.6f);
                }
            }
        }
    }
}
