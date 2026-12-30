using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace LyricsMeter
{
    public class FlyoutForm : Form
    {
        private ThemePalette _theme = ThemePalette.For(0, false);
        private ThemePalette _skin;
        private Bitmap _backBuffer;
        private Bitmap _glassBackdrop;
        private bool _glassLensReady;
        private bool _externalBackdrop;
        private bool _reduceAnimations;
        private bool _glassExcluded;
        private bool _capturingBackdrop;
        private long _glassBackdropMs = -100000;
        private Point _glassBackdropLoc = new Point(int.MinValue, int.MinValue);
        private readonly System.Diagnostics.Stopwatch _shimmerClock = System.Diagnostics.Stopwatch.StartNew();
        private readonly Timer _shimmerTimer = new Timer { Interval = 85 };
        private float _glassHoverAmt;
        private PointF _glassHoverPos;
        private PointF _glassVel;
        private PointF _glassRipplePos;
        private float _glassRippleT = 1f;
        private float _glassRippleAmp;
        private float _glassOpenBloom;
        private bool _wasGlassHovered;
        private PointF _lastFxPos;
        private float _lastFxAmt = -1f, _lastFxRip = -1f, _lastFxBloom = -1f;
        private long _lastHoverTickMs;
        private bool _backdrop;
        private float _dpiScale = 1;
        private double _down, _up, _peakDown, _peakUp;
        private long _sessionDown, _sessionUp;
        private bool _bits;
        private double[] _downHistory = new double[0], _upHistory = new double[0];
        private int _head;

        private ThemePalette P { get { return _skin ?? _theme; } }

        public FlyoutForm()
        {
            _skin = _theme;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; TopMost = true; BackColor = Color.Black;
            AccessibleName = "Network speeds"; UpdateMetrics();
            _shimmerTimer.Tick += (s, e) =>
            {
                if (!Visible || _reduceAnimations || _externalBackdrop) { _shimmerTimer.Stop(); return; }
                long now = _shimmerClock.ElapsedMilliseconds;
                float dt = _lastHoverTickMs > 0 ? Math.Max(1f, Math.Min(64f, now - _lastHoverTickMs)) : 16f;
                _lastHoverTickMs = now;
                Point cp = PointToClient(Cursor.Position);
                bool inside = ClientRectangle.Contains(cp);
                if (inside && !_wasGlassHovered)
                {
                    _glassRipplePos = new PointF(cp.X, cp.Y);
                    _glassRippleT = 0f;
                    _glassRippleAmp = 0.72f;
                }
                _wasGlassHovered = inside;
                float targetAmt = inside ? 1f : 0f;
                if (inside)
                {
                    if (_glassHoverAmt < 0.02f) { _glassHoverPos = new PointF(cp.X, cp.Y); _glassVel = PointF.Empty; }
                    else
                    {
                        float nx = NativeGfx.SpringStep(_glassHoverPos.X, cp.X, dt, 45f, 0.1f);
                        float ny = NativeGfx.SpringStep(_glassHoverPos.Y, cp.Y, dt, 45f, 0.1f);
                        _glassVel = new PointF((nx - _glassHoverPos.X) * 0.08f, (ny - _glassHoverPos.Y) * 0.08f);
                        _glassHoverPos = new PointF(nx, ny);
                    }
                }
                else
                {
                    _glassVel = new PointF(_glassVel.X * 0.85f, _glassVel.Y * 0.85f);
                }
                _glassHoverAmt = NativeGfx.SpringStep(_glassHoverAmt, targetAmt, dt, inside ? 85f : 220f, 0.006f);
                if (_glassRippleAmp > 0.008f)
                {
                    _glassRippleT += dt / 520f;
                    if (_glassRippleT >= 1f) { _glassRippleT = 1f; _glassRippleAmp = 0f; }
                }
                if (_glassOpenBloom > 0.008f)
                    _glassOpenBloom = NativeGfx.SpringStep(_glassOpenBloom, 0f, dt, 180f, 0.008f);
                bool fxChanged = Math.Abs(_glassHoverPos.X - _lastFxPos.X) > 0.6f
                    || Math.Abs(_glassHoverPos.Y - _lastFxPos.Y) > 0.6f
                    || Math.Abs(_glassHoverAmt - _lastFxAmt) > 0.006f
                    || Math.Abs(_glassRippleT - _lastFxRip) > 0.005f
                    || Math.Abs(_glassOpenBloom - _lastFxBloom) > 0.006f;
                bool activeFxMotion = fxChanged || _glassRippleAmp > 0.008f || _glassOpenBloom > 0.008f;
                int want = activeFxMotion ? 16 : 120;
                if (_shimmerTimer.Interval != want) _shimmerTimer.Interval = want;
                if (fxChanged || (IsLiquidGlass(P) && _shimmerClock.ElapsedMilliseconds - _glassBackdropMs >= PopupSurface.StationaryCaptureIntervalMs))
                {
                    _lastFxPos = _glassHoverPos; _lastFxAmt = _glassHoverAmt; _lastFxRip = _glassRippleT; _lastFxBloom = _glassOpenBloom;
                    DrawFrame();
                }
            };
            VisibleChanged += (s, e) =>
            {
                SyncGlassCaptureAffinity();
                if (Visible)
                {
                    if (!_externalBackdrop) DropGlassBackdrop();
                    _glassOpenBloom = !_reduceAnimations ? 1f : 0f;
                    DrawFrame();
                    UpdateGlassTimer();
                }
                else
                {
                    _shimmerTimer.Stop();
                    _glassHoverAmt = 0f;
                    _glassRippleAmp = 0f;
                    _glassRippleT = 1f;
                    _glassOpenBloom = 0f;
                    _wasGlassHovered = false;
                    _lastHoverTickMs = 0;
                    if (!_externalBackdrop) DropGlassBackdrop();
                    PopupSurface.TrimGlassCacheIfIdle(true);
                }
            };
        }
        private static bool IsLiquidGlass(ThemePalette t)
        {
            return t != null && t.Material == PopupMaterial.Glass && t.Preset == 1 && !SystemInformation.HighContrast;
        }
        private void DropGlassBackdrop()
        {
            if (_glassBackdrop != null) { _glassBackdrop.Dispose(); _glassBackdrop = null; }
            _glassLensReady = false;
        }
        private void SyncGlassCaptureAffinity()
        {
            if (!_glassExcluded) return;
            PopupSurface.SetCaptureExclusion(this, false);
            _glassExcluded = false;
        }
        private void UpdateGlassTimer()
        {
            bool run = Visible && !_reduceAnimations && !_externalBackdrop;
            if (run) { if (!_shimmerTimer.Enabled) _shimmerTimer.Start(); }
            else if (_shimmerTimer.Enabled) _shimmerTimer.Stop();
        }
        protected override CreateParams CreateParams
        { get { var cp = base.CreateParams; cp.Style = unchecked((int)0x84000000); cp.ExStyle |= 0x08080088; return cp; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _backdrop = PopupSurface.Configure(this, P); SyncGlassCaptureAffinity(); }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x31E) { _backdrop = PopupSurface.Configure(this, P); DrawFrame(); }
            if (m.Msg == 0x2E0) { UpdateMetrics(); DrawFrame(); }
        }
        private static bool IsNordicNetwork(ThemePalette theme)
        {
            return theme != null && theme.Preset == 3 && theme.Layout == PopupLayout.Editorial;
        }
        private static bool LoadVinylDarkPref()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\LyricsMeter"))
                    if (key != null) return Convert.ToInt32(key.GetValue("VinylDark", 0)) != 0;
            }
            catch { }
            return false;
        }
        internal void SetReduceAnimations(bool reduce)
        {
            if (_reduceAnimations == reduce) return;
            _reduceAnimations = reduce;
            if (reduce && !_externalBackdrop) DropGlassBackdrop();
            SyncGlassCaptureAffinity();
            UpdateGlassTimer();
            DrawFrame();
        }
        internal void SetPreviewBackdrop(Bitmap backdrop)
        {
            var prev = _glassBackdrop;
            _glassBackdrop = backdrop == null ? null : new Bitmap(backdrop);
            _glassLensReady = false;
            _externalBackdrop = backdrop != null;
            if (prev != null) prev.Dispose();
            SyncGlassCaptureAffinity();
            UpdateGlassTimer();
            DrawFrame();
        }
        internal void ApplyTheme(ThemePalette theme)
        {
            if (theme == null) return;
            _theme = theme;
            _skin = IsNordicNetwork(theme) ? theme.NordicDark() : theme;
            UpdateMetrics(); _backdrop = PopupSurface.Configure(this, P);
            if (!_externalBackdrop) DropGlassBackdrop();
            SyncGlassCaptureAffinity();
            UpdateGlassTimer();
            DrawFrame();
        }
        private void UpdateMetrics()
        {
            _dpiScale = this.DeviceScale();
            bool classic = _theme.Layout == PopupLayout.Classic;
            bool bespoke = _theme.Preset == 2 || _theme.Preset == 5 || _theme.Preset == 6;
            int wLog = classic ? 244 : bespoke ? 248 : 236;
            int hLog = classic ? (_theme.ShowGraph ? 142 : 94) : (_theme.ShowGraph ? 156 : 118);
            ClientSize = new Size((int)Math.Ceiling(wLog * _dpiScale), (int)Math.Ceiling(hLog * _dpiScale));
            if (_backBuffer != null) _backBuffer.Dispose();
            _backBuffer = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            if (IsHandleCreated) _backdrop = PopupSurface.Configure(this, P);
        }
        public void PositionAboveWidget(Rectangle widgetBounds, int gap)
        {
            var wa = Screen.FromRectangle(widgetBounds).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(widgetBounds.Left, wa.Right - Width)), y = widgetBounds.Top - Height - gap;
            if (y < wa.Top + 8) y = widgetBounds.Bottom + gap;
            Location = new Point(x, Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height)));
        }
        public void Render(ThemePalette theme, double downBps, double upBps, double peakDownBps, double peakUpBps,
            long sessionDownBytes, long sessionUpBytes, bool useBits, double[] downHistory, double[] upHistory, int historyHead)
        {
            if (IsDisposed) return;
            if (theme != null && !ReferenceEquals(theme, _theme)) ApplyTheme(theme);
            _down = downBps; _up = upBps; _peakDown = peakDownBps; _peakUp = peakUpBps;
            _sessionDown = sessionDownBytes; _sessionUp = sessionUpBytes; _bits = useBits;
            _downHistory = downHistory ?? new double[0]; _upHistory = upHistory ?? new double[0]; _head = historyHead;
            AccessibleDescription = "Download " + NetworkMonitor.FormatSpeed(_down, _bits) + ", upload " + NetworkMonitor.FormatSpeed(_up, _bits);
            DrawFrame();
        }
        private void DrawFrame()
        {
            if (_backBuffer == null) return;
            ThemePalette t = P;
            bool isLiquid = IsLiquidGlass(t);
            if (isLiquid && !_externalBackdrop && !_reduceAnimations && IsHandleCreated)
            {
                SyncGlassCaptureAffinity();
                long now = _shimmerClock.ElapsedMilliseconds;
                bool moved = Location != _glassBackdropLoc || _glassBackdrop == null || _glassBackdrop.Size != _backBuffer.Size;
                long minInterval = moved ? PopupSurface.MovingCaptureIntervalMs : PopupSurface.StationaryCaptureIntervalMs;
                Size targetSize = _backBuffer.Size;
                float glassR = t.Radius * _dpiScale;
                bool light = t.Light;
                float scale = _dpiScale;
                RectangleF frameRect = new RectangleF(.5f, .5f, targetSize.Width - 1, targetSize.Height - 1);
                if (_glassBackdrop == null)
                {
                    using (var raw = PopupSurface.CaptureBehindTargeted(Handle, Bounds))
                    {
                        if (raw != null)
                        {
                            var baked = LiquidGlass.BakeLiquidGlassLens(raw, targetSize, frameRect, glassR, light, scale);
                            if (baked != null) { _glassBackdrop = baked; _glassLensReady = true; _glassBackdropLoc = Location; _glassBackdropMs = now; }
                        }
                    }
                }
                else if (now - _glassBackdropMs >= minInterval && !_capturingBackdrop)
                {
                    _capturingBackdrop = true;
                    IntPtr h = Handle;
                    Rectangle rect = Bounds;
                    Point loc = Location;
                    long stamp = now;
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        Bitmap baked = null;
                        try
                        {
                            using (var raw = PopupSurface.CaptureBehindTargeted(h, rect))
                            {
                                if (raw != null)
                                    baked = LiquidGlass.BakeLiquidGlassLens(raw, targetSize, frameRect, glassR, light, scale);
                            }
                        }
                        catch (Exception) { }
                        try
                        {
                            if (!IsDisposed && IsHandleCreated)
                            {
                                BeginInvoke((Action)(() =>
                                {
                                    _capturingBackdrop = false;
                                    if (IsDisposed || !Visible || _externalBackdrop || baked == null) { if (baked != null) baked.Dispose(); return; }
                                    var prev = _glassBackdrop;
                                    _glassBackdrop = baked;
                                    _glassLensReady = true;
                                    _glassBackdropLoc = loc;
                                    _glassBackdropMs = stamp;
                                    if (prev != null) prev.Dispose();
                                }));
                            }
                            else { _capturingBackdrop = false; if (baked != null) baked.Dispose(); }
                        }
                        catch (Exception) { _capturingBackdrop = false; if (baked != null) baked.Dispose(); }
                    });
                }
            }
            using (var g = Graphics.FromImage(_backBuffer))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float w = ClientSize.Width / _dpiScale, h = ClientSize.Height / _dpiScale;

                if (isLiquid)
                {
                    float glassR = t.Radius * _dpiScale;
                    if (_reduceAnimations && !_externalBackdrop)
                        LiquidGlass.DrawCrystalGlass(g, new RectangleF(.5f, .5f, Width - 1, Height - 1), glassR, Color.FromArgb(182, 232, 255), Color.FromArgb(206, 186, 255), t.Light, _dpiScale, false);
                    else if (_glassLensReady && _glassBackdrop != null && _glassBackdrop.Size == _backBuffer.Size)
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImageUnscaled(_glassBackdrop, 0, 0);
                        g.CompositingMode = CompositingMode.SourceOver;
                    }
                    else
                        LiquidGlass.DrawLiquidGlassLens(g, _backBuffer, _glassBackdrop,
                            new RectangleF(.5f, .5f, Width - 1, Height - 1), glassR, t.Light, _dpiScale);
                    if (!_reduceAnimations && (_glassHoverAmt > 0.008f || _glassRippleAmp > 0.008f || _glassOpenBloom > 0.008f))
                        LiquidGlass.DrawLiquidFxNative(g, _backBuffer, new RectangleF(.5f, .5f, Width - 1, Height - 1), glassR,
                            _glassHoverPos, _glassHoverAmt, _glassRipplePos, _glassRippleT, _glassRippleAmp, _glassOpenBloom, _glassVel.X, _glassVel.Y, _dpiScale, t.Light);
                    g.ScaleTransform(_dpiScale, _dpiScale);
                    DrawLiquidGlassNetwork(g, t, w, h);
                }
                else
                {
                    g.ScaleTransform(_dpiScale, _dpiScale);
                    if (t.Preset == 2 && t.Layout == PopupLayout.Console) DrawRadioGlyphNetwork(g, t, w, h);
                    else if (t.Preset == 4 && t.Layout == PopupLayout.Stacked) DrawAuroraNetwork(g, t, w, h);
                    else if (t.Preset == 5 && t.Layout == PopupLayout.Deck) DrawCyberDiscNetwork(g, t, w, h);
                    else if (t.Preset == 6 && t.Layout == PopupLayout.Poster) DrawSunsetAnimeNetwork(g, t, w, h);
                    else DrawStandardNetwork(g, t, w, h);
                    if (!_reduceAnimations && (_glassHoverAmt > 0.008f || _glassRippleAmp > 0.008f || _glassOpenBloom > 0.008f))
                    {
                        g.ResetTransform();
                        float nr = t.Preset == 2 ? 20f * _dpiScale : t.Radius * _dpiScale;
                        LiquidGlass.DrawThemeFxNative(g, _backBuffer, new RectangleF(1f, 1f, Width - 2f, Height - 2f), nr,
                            _glassHoverPos, _glassHoverAmt, _glassRipplePos, _glassRippleT, _glassRippleAmp, _glassOpenBloom, _glassVel.X, _glassVel.Y, _dpiScale, t);
                    }
                }
            }
            if (Visible) PopupSurface.PresentLayered(this, _backBuffer);
        }

        private void DrawLiquidGlassNetwork(Graphics g, ThemePalette t, float w, float h)
        {
            Color ink = Color.White;
            Color muted = Color.FromArgb(215, 232, 242, 255);
            DrawText(g, "NETWORK", 15, 11, 100, 12, 8f, muted, t.TextFamily, true);
            float footer = h - 38;
            if (t.ShowGraph)
            {
                var pill = new RectangleF(12, 26, w - 24, Math.Max(26, footer - 72));
                using (var pp = LiquidGlass.RoundedRect(pill, 11f))
                using (var pf = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
                using (var pr = new Pen(Color.FromArgb(72, 255, 255, 255), 0.9f))
                { g.FillPath(pf, pp); g.DrawPath(pr, pp); }
                ChartStyled(g, RectangleF.Inflate(pill, -5, -5), Color.FromArgb(212, 236, 255), Color.FromArgb(182, 212, 255), ink, false);
            }
            float my = t.ShowGraph ? footer - 39 : 30;
            MetricCustom(g, "↓ DOWN", _down, 15, my, w / 2 - 20, 16, Color.FromArgb(214, 238, 255), ink, muted, t.NumberFamily, true);
            MetricCustom(g, "↑ UP", _up, w / 2 + 6, my, w / 2 - 20, 16, Color.FromArgb(196, 218, 255), ink, muted, t.NumberFamily, true);
            using (var sep = new Pen(Color.FromArgb(52, 255, 255, 255), 0.9f))
                g.DrawLine(sep, 14, footer, w - 14, footer);
            DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakDown, _bits), 15, footer + 5, w / 2 - 18, 11, 8f, muted, t.TextFamily, false);
            DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakUp, _bits), w / 2 + 6, footer + 5, w / 2 - 18, 11, 8f, muted, t.TextFamily, false);
            DrawText(g, "↓ " + NetworkMonitor.FormatBytes(_sessionDown), 15, footer + 17, w / 2 - 18, 13, 9f, ink, t.TextFamily, true);
            DrawText(g, "↑ " + NetworkMonitor.FormatBytes(_sessionUp), w / 2 + 6, footer + 17, w / 2 - 18, 13, 9f, ink, t.TextFamily, true);
        }

        private void DrawRadioGlyphNetwork(Graphics g, ThemePalette t, float w, float h)
        {
            // Matching 1:1 Braun / Teenage Engineering matte-white pocket radio
            var body = new RectangleF(3, 3, w - 6, h - 6);
            using (var sp = LiquidGlass.RoundedRect(new RectangleF(body.X + 1, body.Y + 3, body.Width - 2, body.Height - 1), 20f))
            using (var sb = new SolidBrush(Color.FromArgb(72, 0, 0, 0))) g.FillPath(sb, sp);
            using (var bp = LiquidGlass.RoundedRect(body, 20f))
            using (var fill = new LinearGradientBrush(body, Color.White, Color.FromArgb(232, 234, 238), 110f))
            using (var rim = new Pen(RadioGlyphCard.HousingEdge, 1.1f))
            { g.FillPath(fill, bp); g.DrawPath(rim, bp); }

            var inner = RectangleF.Inflate(body, -5, -5);
            var topRect = new RectangleF(inner.X, inner.Y, inner.Width, 56f);
            var dialRect = new RectangleF(inner.X, topRect.Bottom + 3.5f, inner.Width, Math.Max(40f, inner.Bottom - (topRect.Bottom + 3.5f)));

            // Perforated white speaker grille metric header
            using (var tp = LiquidGlass.RoundedRect(topRect, 14f))
            {
                var st = g.Save(); g.SetClip(tp);
                using (var gbg = new SolidBrush(RadioGlyphCard.GrilleBg)) g.FillRectangle(gbg, topRect);
                using (var hb = new SolidBrush(Color.FromArgb(88, 166, 170, 178)))
                    for (float py = topRect.Y + 4; py < topRect.Bottom - 2; py += 6.5f)
                        for (float px = topRect.X + 4; px < topRect.Right - 2; px += 6.5f)
                            g.FillRectangle(hb, px, py, 3.6f, 3.6f);
                g.Restore(st);
            }
            MetricCustom(g, "↓ DOWN", _down, inner.X + 10, inner.Y + 9, inner.Width / 2 - 14, 15.5f, RadioGlyphCard.NeedleCore, Color.FromArgb(24, 26, 30), Color.FromArgb(90, 94, 102), ThemePalette.UiFamily, true);
            MetricCustom(g, "↑ UP", _up, inner.X + inner.Width / 2 + 4, inner.Y + 9, inner.Width / 2 - 14, 15.5f, Color.FromArgb(46, 50, 58), Color.FromArgb(24, 26, 30), Color.FromArgb(90, 94, 102), ThemePalette.UiFamily, true);

            // Glossy obsidian FM/AM-style telemetry graph dial + glowing red peak line
            using (var dp = LiquidGlass.RoundedRect(dialRect, 14f))
            {
                var st = g.Save(); g.SetClip(dp);
                using (var dbg = new LinearGradientBrush(dialRect, RadioGlyphCard.DialTop, RadioGlyphCard.DialBot, 90f))
                    g.FillRectangle(dbg, dialRect);
                float footer = dialRect.Bottom - 30f;
                if (t.ShowGraph)
                {
                    var chartRect = new RectangleF(dialRect.X + 10, dialRect.Y + 8, dialRect.Width - 20, Math.Max(18, footer - dialRect.Y - 14));
                    ChartStyled(g, chartRect, RadioGlyphCard.NeedleBright, Color.FromArgb(200, 224, 228, 236), RadioGlyphCard.DialInk, false);
                    // Vertical glowing red peak needle indicator
                    float frac = (float)Math.Max(0.05, Math.Min(0.95, _peakDown > 0 ? _down / _peakDown : 0.2));
                    float nx = chartRect.X + chartRect.Width * frac;
                    using (var glow = new Pen(Color.FromArgb(80, 255, 42, 34), 4.5f)) g.DrawLine(glow, nx, chartRect.Top, nx, chartRect.Bottom);
                    using (var np = new Pen(RadioGlyphCard.NeedleBright, 1.6f)) g.DrawLine(np, nx, chartRect.Top, nx, chartRect.Bottom);
                }
                using (var sep = new Pen(Color.FromArgb(46, 255, 255, 255), 0.8f))
                    g.DrawLine(sep, dialRect.X + 10, footer, dialRect.Right - 10, footer);
                DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakDown, _bits), dialRect.X + 10, footer + 4, inner.Width / 2 - 12, 11, 7.6f, RadioGlyphCard.DialMuted, ThemePalette.UiFamily, false);
                DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakUp, _bits), dialRect.X + inner.Width / 2 + 2, footer + 4, inner.Width / 2 - 12, 11, 7.6f, RadioGlyphCard.DialMuted, ThemePalette.UiFamily, false);
                DrawText(g, "↓ " + NetworkMonitor.FormatBytes(_sessionDown), dialRect.X + 10, footer + 15, inner.Width / 2 - 12, 12, 8.5f, RadioGlyphCard.DialInk, ThemePalette.UiFamily, true);
                DrawText(g, "↑ " + NetworkMonitor.FormatBytes(_sessionUp), dialRect.X + inner.Width / 2 + 2, footer + 15, inner.Width / 2 - 12, 12, 8.5f, RadioGlyphCard.DialInk, ThemePalette.UiFamily, true);
                g.Restore(st);
            }
        }

        private void DrawAuroraNetwork(Graphics g, ThemePalette t, float w, float h)
        {
            bool dark = LoadVinylDarkPref();
            Color ink = dark ? VinylCard.DarkInk : VinylCard.Zinc900;
            Color muted = dark ? VinylCard.DarkMuted : VinylCard.Zinc600;
            Color dCol = dark ? Color.FromArgb(196, 166, 255) : VinylCard.PurpleDeep;
            Color uCol = dark ? Color.FromArgb(148, 122, 232) : VinylCard.PurpleMid;
            VinylCard.DrawCardBase(g, new RectangleF(4, 4, w - 8, h - 8), 16f, 1f, dark);
            DrawText(g, "NETWORK", 16, 12, 110, 12, 8f, muted, t.TextFamily, true);
            float vFooter = h - 38;
            if (t.ShowGraph)
            {
                var well = new RectangleF(14, 28, w - 28, Math.Max(24, vFooter - 74));
                VinylCard.DrawProgressWell(g, well, 1f, dark);
                ChartStyled(g, RectangleF.Inflate(well, -4, -4), dCol, uCol, ink, false);
            }
            float my = t.ShowGraph ? vFooter - 39 : 30;
            MetricCustom(g, "↓ DOWN", _down, 16, my, w / 2 - 20, 16, dCol, ink, muted, t.NumberFamily, true);
            MetricCustom(g, "↑ UP", _up, w / 2 + 6, my, w / 2 - 20, 16, uCol, ink, muted, t.NumberFamily, true);
            using (var sep = new Pen(Color.FromArgb(dark ? 45 : 30, ink), 0.8f))
                g.DrawLine(sep, 14, vFooter, w - 14, vFooter);
            DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakDown, _bits), 16, vFooter + 5, w / 2 - 20, 11, 8f, muted, t.TextFamily, false);
            DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakUp, _bits), w / 2 + 6, vFooter + 5, w / 2 - 20, 11, 8f, muted, t.TextFamily, false);
            DrawText(g, "↓ " + NetworkMonitor.FormatBytes(_sessionDown), 16, vFooter + 17, w / 2 - 20, 13, 9f, ink, t.TextFamily, true);
            DrawText(g, "↑ " + NetworkMonitor.FormatBytes(_sessionUp), w / 2 + 6, vFooter + 17, w / 2 - 20, 13, 9f, ink, t.TextFamily, true);
        }

        private void DrawCyberDiscNetwork(Graphics g, ThemePalette t, float w, float h)
        {
            // Y2K Edgerunners brutalist acid-violet & obsidian wireframe HUD
            var outer = new RectangleF(4, 4, w - 8, h - 8);
            using (var sp = LiquidGlass.RoundedRect(outer, 10f))
            {
                var st = g.Save(); g.SetClip(sp);
                using (var bg = new LinearGradientBrush(outer, Color.FromArgb(24, 16, 48), Color.FromArgb(10, 8, 20), 135f))
                    g.FillRectangle(bg, outer);
                // Left acid-lavender ribbed spine strip matching CD sleeve
                var spine = new RectangleF(outer.X, outer.Y, 16f, outer.Height);
                using (var sf = new LinearGradientBrush(spine, CyberDiscCard.SleeveTop, CyberDiscCard.SleeveBot, 90f))
                    g.FillRectangle(sf, spine);
                using (var darkPen = new Pen(Color.FromArgb(88, 34, 18, 76), 1f))
                    for (float rx = spine.X + 4; rx < spine.Right - 2; rx += 3.5f)
                        g.DrawLine(darkPen, rx, spine.Y + 4, rx, spine.Bottom - 4);
                g.Restore(st);
                using (var rim = new Pen(CyberDiscCard.HudWire, 1.4f)) g.DrawPath(rim, sp);
            }
            float x0 = 28, cw = w - 40;
            DrawText(g, "NET // 303", x0, 10, 110, 12, 7.6f, Color.FromArgb(215, 224, 214, 255), ThemePalette.TechFamily, true);
            DrawText(g, "TELEMETRY", x0 + cw - 76, 10, 76, 12, 7.0f, Color.FromArgb(170, 182, 152, 255), ThemePalette.TechFamily, false, true);
            float footer = h - 38;
            if (t.ShowGraph)
            {
                var hud = new RectangleF(x0, 26, cw, Math.Max(26, footer - 74));
                using (var hp = LiquidGlass.RoundedRect(hud, 6f))
                using (var hf = new SolidBrush(Color.FromArgb(196, 12, 9, 26)))
                using (var hr = new Pen(Color.FromArgb(150, 168, 136, 255), 1f))
                { g.FillPath(hf, hp); g.DrawPath(hr, hp); }
                ChartStyled(g, RectangleF.Inflate(hud, -4, -4), CyberDiscCard.NeonViolet, Color.FromArgb(228, 220, 255), Color.White, true);
            }
            float my = t.ShowGraph ? footer - 40 : 28;
            MetricCustom(g, "↓ DOWN", _down, x0, my, cw / 2 - 4, 15.5f, CyberDiscCard.NeonViolet, Color.White, Color.FromArgb(204, 186, 255), ThemePalette.TechFamily, true);
            MetricCustom(g, "↑ UP", _up, x0 + cw / 2 + 4, my, cw / 2 - 4, 15.5f, Color.FromArgb(226, 214, 255), Color.White, Color.FromArgb(204, 186, 255), ThemePalette.TechFamily, true);
            using (var sep = new Pen(Color.FromArgb(80, 168, 136, 255), 0.9f))
                g.DrawLine(sep, x0, footer, x0 + cw, footer);
            DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakDown, _bits), x0, footer + 4, cw / 2 - 4, 11, 7.6f, Color.FromArgb(186, 170, 230), ThemePalette.TechFamily, false);
            DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakUp, _bits), x0 + cw / 2 + 4, footer + 4, cw / 2 - 4, 11, 7.6f, Color.FromArgb(186, 170, 230), ThemePalette.TechFamily, false);
            DrawText(g, "↓ " + NetworkMonitor.FormatBytes(_sessionDown), x0, footer + 16, cw / 2 - 4, 12, 8.6f, Color.White, ThemePalette.TechFamily, true);
            DrawText(g, "↑ " + NetworkMonitor.FormatBytes(_sessionUp), x0 + cw / 2 + 4, footer + 16, cw / 2 - 4, 12, 8.6f, Color.White, ThemePalette.TechFamily, true);
        }

        private void DrawSunsetAnimeNetwork(Graphics g, ThemePalette t, float w, float h)
        {
            // Golden-hour anime Sunset sticker card matching SunsetAnimeCard
            var card = new RectangleF(4, 4, w - 10, h - 10);
            float rad = 18f;
            using (var sp = LiquidGlass.RoundedRect(new RectangleF(card.X + 2.5f, card.Y + 3.5f, card.Width, card.Height), rad))
            using (var sb = new SolidBrush(Color.FromArgb(140, 28, 14, 38))) g.FillPath(sb, sp);
            using (var op = LiquidGlass.RoundedRect(card, rad))
            using (var cream = new SolidBrush(SunsetAnimeCard.CreamFrame))
            using (var inkPen = new Pen(SunsetAnimeCard.InkPlum, 2.2f))
            { g.FillPath(cream, op); g.DrawPath(inkPen, op); }

            var inner = RectangleF.Inflate(card, -4.5f, -4.5f);
            using (var ip = LiquidGlass.RoundedRect(inner, rad - 4.5f))
            {
                var st = g.Save(); g.SetClip(ip);
                using (var sky = new LinearGradientBrush(inner, SunsetAnimeCard.SkyTop, SunsetAnimeCard.SkyBot, 90f))
                {
                    sky.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.45f, 0.8f, 1f },
                        Colors = new[] { SunsetAnimeCard.SkyTop, Color.FromArgb(164, 78, 134), SunsetAnimeCard.SkyMid, SunsetAnimeCard.SkyBot }
                    };
                    g.FillRectangle(sky, inner);
                }
                float footer = inner.Bottom - 34f;
                var hud = new RectangleF(inner.X + 6, inner.Y + 24, inner.Width - 12, inner.Height - 30);
                using (var hp = LiquidGlass.RoundedRect(hud, 11f))
                using (var hf = new SolidBrush(Color.FromArgb(196, 36, 20, 46)))
                using (var hr = new Pen(Color.FromArgb(168, 255, 224, 178), 1.1f))
                { g.FillPath(hf, hp); g.DrawPath(hr, hp); }
                DrawText(g, "NETWORK", inner.X + 12, inner.Y + 6, 120, 14, 8f, SunsetAnimeCard.CreamFrame, ThemePalette.UiFamily, true);
                if (t.ShowGraph)
                {
                    var chart = new RectangleF(hud.X + 8, hud.Y + 6, hud.Width - 16, Math.Max(22, footer - hud.Y - 46));
                    ChartStyled(g, chart, SunsetAnimeCard.CoralAccent, SunsetAnimeCard.GoldAccent, SunsetAnimeCard.CreamFrame, false);
                }
                float my = t.ShowGraph ? footer - 37 : hud.Y + 10;
                MetricCustom(g, "↓ DOWN", _down, hud.X + 10, my, hud.Width / 2 - 14, 15f, SunsetAnimeCard.CoralAccent, SunsetAnimeCard.CreamFrame, Color.FromArgb(236, 255, 222, 190), ThemePalette.UiFamily, true);
                MetricCustom(g, "↑ UP", _up, hud.X + hud.Width / 2 + 4, my, hud.Width / 2 - 14, 15f, SunsetAnimeCard.GoldAccent, SunsetAnimeCard.CreamFrame, Color.FromArgb(236, 255, 222, 190), ThemePalette.UiFamily, true);
                using (var sep = new Pen(Color.FromArgb(72, 255, 224, 178), 0.8f))
                    g.DrawLine(sep, hud.X + 10, footer, hud.Right - 10, footer);
                DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakDown, _bits), hud.X + 10, footer + 3, hud.Width / 2 - 12, 11, 7.6f, Color.FromArgb(228, 255, 222, 190), ThemePalette.UiFamily, false);
                DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakUp, _bits), hud.X + hud.Width / 2 + 4, footer + 3, hud.Width / 2 - 12, 11, 7.6f, Color.FromArgb(228, 255, 222, 190), ThemePalette.UiFamily, false);
                DrawText(g, "↓ " + NetworkMonitor.FormatBytes(_sessionDown), hud.X + 10, footer + 14, hud.Width / 2 - 12, 12, 8.6f, SunsetAnimeCard.CreamFrame, ThemePalette.UiFamily, true);
                DrawText(g, "↑ " + NetworkMonitor.FormatBytes(_sessionUp), hud.X + hud.Width / 2 + 4, footer + 14, hud.Width / 2 - 12, 12, 8.6f, SunsetAnimeCard.CreamFrame, ThemePalette.UiFamily, true);
                g.Restore(st);
                using (var innerInk = new Pen(SunsetAnimeCard.InkPlum, 1.3f)) g.DrawPath(innerInk, ip);
            }
        }

        private void DrawStandardNetwork(Graphics g, ThemePalette t, float w, float h)
        {
            PopupSurface.Draw(g, new RectangleF(.5f, .5f, w - 1, h - 1), t, 1, _backdrop);
            if (t.Layout == PopupLayout.Classic && !t.Light && t.Material == PopupMaterial.Solid)
            {
                var state = g.Save();
                try
                {
                    using (var path = PopupSurface.Shape(new RectangleF(.5f, .5f, w - 1, h - 1), t, 1)) g.SetClip(path, CombineMode.Intersect);
                    using (var black = new SolidBrush(Color.Black)) g.FillRectangle(black, 1, 1, w - 2, h - 2);
                }
                finally { g.Restore(state); }
            }
            if (t.Layout == PopupLayout.Classic)
            {
                float metricY = t.ShowGraph ? 62 : 14;
                if (t.ShowGraph) ChartStyled(g, new RectangleF(12, 10, w - 24, 44), t.Down, t.Up, t.Ink, false);
                MetricCustom(g, "DOWNLOAD", _down, 12, metricY, w / 2 - 16, 18, t.Down, t.Ink, t.Muted, t.NumberFamily, true);
                MetricCustom(g, "UPLOAD", _up, w / 2 + 6, metricY, w / 2 - 18, 18, t.Up, t.Ink, t.Muted, t.NumberFamily, true);
                float footer = h - 38;
                DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakDown, _bits), 12, footer, w / 2 - 16, 13, 8.5f, t.Muted, t.TextFamily, false);
                DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakUp, _bits), w / 2 + 6, footer, w / 2 - 18, 13, 8.5f, t.Muted, t.TextFamily, false);
                DrawText(g, NetworkMonitor.FormatBytes(_sessionDown), 12, footer + 15, w / 2 - 16, 14, 9.5f, t.Ink, t.TextFamily, true);
                DrawText(g, NetworkMonitor.FormatBytes(_sessionUp), w / 2 + 6, footer + 15, w / 2 - 18, 14, 9.5f, t.Ink, t.TextFamily, true);
            }
            else
            {
                DrawText(g, "NETWORK", 12, 8, 110, 11, 8f, t.Muted, t.TextFamily, true);
                float footer = h - (t.Preset == 3 ? 38 : 36), chartBottom = footer - 7;
                if (t.Preset == 7)
                {
                    if (t.ShowGraph)
                    {
                        PopupSurface.Well(g, new RectangleF(10, 23, w - 20, 46), t, 9, 115);
                        ChartStyled(g, new RectangleF(16, 28, w - 32, 36), t.Down, t.Up, t.Ink, false);
                    }
                    float my = t.ShowGraph ? 74 : 26;
                    MetricCustom(g, "DOWNLOAD", _down, 12, my, w / 2 - 16, 16, t.Down, t.Ink, t.Muted, t.NumberFamily, true);
                    MetricCustom(g, "UPLOAD", _up, w / 2 + 5, my, w / 2 - 17, 16, t.Up, t.Ink, t.Muted, t.NumberFamily, true);
                }
                else
                {
                    using (var b = new SolidBrush(Color.FromArgb(18, t.Ink))) g.FillRectangle(b, 1, 21, w - 2, 46);
                    using (var pen = new Pen(t.Divider)) g.DrawLine(pen, w / 2, 21, w / 2, 67);
                    MetricCustom(g, "↓ DOWN", _down, 11, 27, (w - 22) / 2 - 8, 16, t.Down, t.Ink, t.Muted, t.NumberFamily, t.Preset != 3);
                    MetricCustom(g, "↑ UP", _up, w / 2 + 6, 27, (w - 22) / 2 - 9, 16, t.Up, t.Ink, t.Muted, t.NumberFamily, t.Preset != 3);
                    if (t.ShowGraph) ChartStyled(g, new RectangleF(14, 72, w - 28, Math.Max(18, chartBottom - 72)), t.Down, t.Up, t.Ink, false);
                }
                PopupSurface.Line(g, t, 12, footer, w - 24, t.Preset == 7 || t.Glyph);
                float right = w / 2 + 6;
                DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakDown, _bits), 12, footer + 4, w / 2 - 15, 11, 8f, t.Muted, t.TextFamily, false);
                DrawText(g, "Peak " + NetworkMonitor.FormatSpeed(_peakUp, _bits), right, footer + 4, w / 2 - 18, 11, 8f, t.Muted, t.TextFamily, false);
                DrawText(g, "↓ " + NetworkMonitor.FormatBytes(_sessionDown), 12, footer + 15, w / 2 - 15, 13, 9f, t.Ink, t.TextFamily, true);
                DrawText(g, "↑ " + NetworkMonitor.FormatBytes(_sessionUp), right, footer + 15, w / 2 - 18, 13, 9f, t.Ink, t.TextFamily, true);
            }
        }

        private void MetricCustom(Graphics g, string label, double speed, float x, float y, float width, float size, Color accent, Color ink, Color muted, string family, bool bold)
        {
            DrawText(g, label, x, y, width, 11, 7.6f, accent, _theme.TextFamily, true);
            string full = NetworkMonitor.FormatSpeed(speed, _bits); int split = full.LastIndexOf(' ');
            string value = split > 0 ? full.Substring(0, split) : full, unit = split > 0 ? full.Substring(split + 1) : "";
            for (int attempt = 0; attempt < 12 && size > 10.5f; attempt++)
            {
                using (var f = ThemePalette.MakeFont(family, size, bold))
                    if (g.MeasureString(value, f).Width <= width - 22) break;
                size -= 1f;
            }
            using (var f = ThemePalette.MakeFont(family, size, bold))
            using (var b = new SolidBrush(ink))
            {
                var format = StringFormat.GenericTypographic;
                g.DrawString(value, f, b, x, y + 11, format);
                float used = g.MeasureString(value, f, int.MaxValue, format).Width;
                DrawText(g, unit, x + used + 2.5f, y + 11 + size * .42f, Math.Max(22, width - used - 2.5f), 11, 7.6f, muted, _theme.TextFamily, false);
            }
        }

        internal void DrawText(Graphics g, string text, float x, float y, float w, float h, float size, Color color, string family, bool bold, bool right = false)
        {
            if (w <= 0 || h <= 0) return;
            ThemePalette t = P;
            using (var font = ThemePalette.MakeFont(family, size, bold && t.Preset != 3))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter, Alignment = right ? StringAlignment.Far : StringAlignment.Near })
                g.DrawString(text, font, brush, new RectangleF(x, y, w, h), format);
        }

        private void ChartStyled(Graphics g, RectangleF r, Color downCol, Color upCol, Color gridInk, bool bars)
        {
            int len = Math.Min(_downHistory.Length, _upHistory.Length);
            if (len < 2 || r.Width < 1 || r.Height < 1) return;
            using (var pen = new Pen(Color.FromArgb(24, gridInk), .6f))
            {
                for (int j = 1; j <= 3; j++) g.DrawLine(pen, r.Left, r.Top + j * r.Height / 3, r.Right, r.Top + j * r.Height / 3);
                if (bars) for (float x = r.Left; x < r.Right; x += 18) g.DrawLine(pen, x, r.Top, x, r.Bottom);
            }
            double max = 65536;
            for (int i = 0; i < len; i++) max = Math.Max(max, Math.Max(_downHistory[i], _upHistory[i]));
            var down = new PointF[len]; var up = new PointF[len];
            for (int i = 0; i < len; i++)
            {
                int n = ((_head + i) % len + len) % len;
                float x = r.Left + i * r.Width / (len - 1);
                down[i] = new PointF(x, r.Bottom - (float)Math.Max(0, _downHistory[n] / max) * r.Height);
                up[i] = new PointF(x, r.Bottom - (float)Math.Max(0, _upHistory[n] / max) * r.Height);
            }
            using (var fill = new GraphicsPath())
            using (var area = new LinearGradientBrush(r, Color.FromArgb(52, downCol), Color.FromArgb(2, downCol), 90f))
            using (var dp = new Pen(downCol, 1.7f))
            using (var u = new Pen(upCol, 1.25f))
            {
                if (bars)
                {
                    using (var bar = new SolidBrush(Color.FromArgb(180, downCol)))
                        for (int i = 0; i < len; i += 2)
                            g.FillRectangle(bar, down[i].X, down[i].Y, Math.Max(1.5f, r.Width / len), Math.Max(1, r.Bottom - down[i].Y));
                }
                else
                {
                    fill.AddLines(down);
                    fill.AddLine(r.Right, r.Bottom, r.Left, r.Bottom);
                    fill.CloseFigure();
                    g.FillPath(area, fill);
                    g.DrawLines(dp, down);
                }
                g.DrawLines(u, up);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        private bool _presenting;
        protected override void OnPaint(PaintEventArgs e)
        {
            if (_backBuffer == null) return;
            if (!Visible) { if (e.Graphics != null) PopupSurface.Present(e.Graphics, _backBuffer); return; }
            if (_presenting) return;
            _presenting = true;
            try { PopupSurface.PresentLayered(this, _backBuffer); }
            finally { _presenting = false; }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _shimmerTimer.Stop();
                _shimmerTimer.Dispose();
                if (_backBuffer != null) { _backBuffer.Dispose(); _backBuffer = null; }
                if (_glassBackdrop != null) { _glassBackdrop.Dispose(); _glassBackdrop = null; }
            }
            base.Dispose(disposing);
        }
    }
}
