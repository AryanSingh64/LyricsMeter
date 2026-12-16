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
        private Bitmap _backBuffer;
        private Graphics _gfx;
        private float _dpiScale = 1.0f;
        private ThemePalette _theme = ThemePalette.For(0, false);

        internal void ApplyTheme(ThemePalette theme)
        {
            if (theme != null) _theme = theme;
        }

        private Font _labelFont;
        private Font _valueFont;
        private Font _subFont;

        private readonly StringFormat _ellipsisFormat = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter
        };

        private readonly StringFormat _rightFormat = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.NoWrap,
            Alignment = StringAlignment.Far
        };

        public FlyoutForm()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.Manual;
            this.AutoScaleMode = AutoScaleMode.None;
            this.TopMost = true;
            DoubleBuffered = true;

            UpdateMetrics();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style = unchecked((int)0x84000000); // WS_POPUP | WS_CLIPSIBLINGS
                cp.ExStyle |= 0x08000088;             // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        private void UpdateMetrics()
        {
            using (Graphics g = this.CreateGraphics())
            {
                _dpiScale = g.DpiX / 96.0f;
                if (_dpiScale < 1.0f) _dpiScale = 1.0f;
            }

            if (_labelFont != null) _labelFont.Dispose();
            if (_valueFont != null) _valueFont.Dispose();
            if (_subFont != null) _subFont.Dispose();

            _labelFont = new Font("Segoe UI", 7.5f, FontStyle.Regular, GraphicsUnit.Point);
            _valueFont = new Font("Segoe UI Semibold", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
            _subFont = new Font("Segoe UI", 7.5f, FontStyle.Regular, GraphicsUnit.Point);

            this.Width = (int)Math.Ceiling(292.0f * _dpiScale);
            this.Height = (int)Math.Ceiling(176.0f * _dpiScale);

            if (_gfx != null) { _gfx.Dispose(); _gfx = null; }
            if (_backBuffer != null) { _backBuffer.Dispose(); _backBuffer = null; }

            _backBuffer = new Bitmap(this.Width, this.Height, PixelFormat.Format32bppPArgb);
            using (var outline = LiquidGlass.RoundedRect(ClientRectangle, 11f * _dpiScale))
                Region = new Region(outline);
            _gfx = Graphics.FromImage(_backBuffer);
            _gfx.SmoothingMode = SmoothingMode.AntiAlias;
            _gfx.TextRenderingHint = TextRenderingHint.AntiAlias;
            _gfx.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _gfx.CompositingQuality = CompositingQuality.HighQuality;
        }

        public void PositionAboveWidget(Rectangle widgetBounds, int gap)
        {
            Screen scr = Screen.FromRectangle(widgetBounds);
            Rectangle wa = scr.WorkingArea;

            int x = Math.Max(wa.Left, Math.Min(widgetBounds.Left, wa.Right - Width));
            int y = widgetBounds.Top - this.Height - gap;

            if (y < wa.Top + 8) y = widgetBounds.Bottom + gap;

            this.Location = new Point(x, Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height)));
        }

        public void Render(
            ThemePalette theme,
            double downBps,
            double upBps,
            double peakDownBps,
            double peakUpBps,
            long sessionDownBytes,
            long sessionUpBytes,
            bool useBits,
            double[] downHistory,
            double[] upHistory,
            int historyHead)
        {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            if (theme != null) _theme = theme;

            Graphics g = _gfx;
            int w = _backBuffer.Width;
            int h = _backBuffer.Height;
            float s = _dpiScale;

            g.Clear(Color.Black);

            // Match the player's black card, quiet border and themed accents.
            RectangleF cardRect = new RectangleF(0.5f, 0.5f, w - 1.0f, h - 1.0f);
            float radius = 11.0f * s;
            using (var outline = LiquidGlass.RoundedRect(cardRect, radius))
            using (var rim = new Pen(Color.FromArgb(65, 255, 255, 255)))
                g.DrawPath(rim, outline);

            float pad = 13.0f * s;
            Color primaryTxt = Color.White;
            Color mutedTxt = Color.FromArgb(175, 180, 188);
            Color downAccent = _theme.Down;
            Color upAccent = _theme.Up;

            // Two-column metrics: Download (left) | Upload (right)
            float col1X = pad;
            float col2X = w * 0.52f;
            float rowLabelY = 105.0f * s;
            float rowValY = 119.0f * s;
            float rowSubY = 142.0f * s;

            using (SolidBrush downBrush = new SolidBrush(downAccent))
            using (SolidBrush upBrush = new SolidBrush(upAccent))
            using (SolidBrush valBrush = new SolidBrush(primaryTxt))
            using (SolidBrush subBrush = new SolidBrush(mutedTxt))
            {
                g.DrawString("DOWNLOAD", _labelFont, downBrush, col1X, rowLabelY);
                g.DrawString("UPLOAD", _labelFont, upBrush, col2X, rowLabelY);

                g.DrawString(NetworkMonitor.FormatSpeed(downBps, useBits), _valueFont, valBrush, col1X, rowValY);
                g.DrawString(NetworkMonitor.FormatSpeed(upBps, useBits), _valueFont, valBrush, col2X, rowValY);

                string downSub = string.Format("Peak {0} · {1}",
                    NetworkMonitor.FormatSpeed(peakDownBps, useBits),
                    NetworkMonitor.FormatBytes(sessionDownBytes));
                string upSub = string.Format("Peak {0} · {1}",
                    NetworkMonitor.FormatSpeed(peakUpBps, useBits),
                    NetworkMonitor.FormatBytes(sessionUpBytes));

                g.DrawString(downSub, _subFont, subBrush, new RectangleF(col1X, rowSubY, col2X - col1X - 4f * s, 14f * s), _ellipsisFormat);
                g.DrawString(upSub, _subFont, subBrush, new RectangleF(col2X, rowSubY, w - col2X - pad, 14f * s), _ellipsisFormat);
            }

            // Graph above the black stats footer, like artwork above player controls.
            float gx = pad;
            float gy = 14.0f * s;
            float gw = w - pad * 2.0f;
            float gh = 76.0f * s;
            DrawFlyoutSparkline(g, gx, gy, gw, gh, false, downAccent, upAccent, downHistory, upHistory, historyHead);

            Invalidate();
        }

        private void DrawFlyoutSparkline(
            Graphics g, float x, float y, float w, float h,
            bool isLight, Color downAccent, Color upAccent,
            double[] downHistory, double[] upHistory, int historyHead)
        {
            int len = downHistory.Length;
            if (len < 2 || w <= 4f || h <= 4f) return;

            // Subtle inset well
            RectangleF boxRect = new RectangleF(x, y, w, h);
            using (GraphicsPath boxPath = LiquidGlass.RoundedRect(boxRect, 5.0f * _dpiScale))
            {
                Color boxBg = isLight
                    ? Color.FromArgb(34, 15, 23, 42)
                    : Color.FromArgb(80, 0, 0, 0);
                using (SolidBrush b = new SolidBrush(boxBg))
                {
                    g.FillPath(b, boxPath);
                }
                using (Pen rim = new Pen(isLight ? Color.FromArgb(40, 15, 23, 42) : Color.FromArgb(26, 255, 255, 255), 1f))
                {
                    g.DrawPath(rim, boxPath);
                }
            }

            double maxVal = 65536.0;
            for (int i = 0; i < len; i++)
            {
                if (downHistory[i] > maxVal) maxVal = downHistory[i];
                if (upHistory[i] > maxVal) maxVal = upHistory[i];
            }

            float innerPad = 3.0f * _dpiScale;
            float ix = x + innerPad;
            float iw = w - innerPad * 2f;
            float iy = y + innerPad;
            float ih = h - innerPad * 2f;
            float bottomY = iy + ih;
            float stepX = iw / (len - 1);

            PointF[] dnPts = new PointF[len];
            PointF[] upPts = new PointF[len];
            for (int i = 0; i < len; i++)
            {
                int idx = (historyHead + i) % len;
                float px = ix + i * stepX;
                dnPts[i] = new PointF(px, bottomY - (float)(downHistory[idx] / maxVal) * ih);
                upPts[i] = new PointF(px, bottomY - (float)(upHistory[idx] / maxVal) * ih);
            }

            Color downTop = Color.FromArgb(75, downAccent.R, downAccent.G, downAccent.B);
            Color downBot = Color.FromArgb(4, downAccent.R, downAccent.G, downAccent.B);

            using (LinearGradientBrush areaBrush = new LinearGradientBrush(
                new RectangleF(ix, iy, iw, Math.Max(2f, ih)), downTop, downBot, LinearGradientMode.Vertical))
            using (GraphicsPath fillPath = new GraphicsPath())
            using (Pen downPen = new Pen(Color.FromArgb(230, downAccent), 1.4f * _dpiScale))
            using (Pen upPen = new Pen(Color.FromArgb(195, upAccent), 1.15f * _dpiScale))
            {
                downPen.LineJoin = LineJoin.Round;
                upPen.LineJoin = LineJoin.Round;

                fillPath.AddCurve(dnPts, 0, len - 1, 0.3f);
                fillPath.AddLine(ix + iw, bottomY, ix, bottomY);
                fillPath.CloseFigure();

                g.FillPath(areaBrush, fillPath);
                g.DrawCurve(upPen, upPts, 0, len - 1, 0.3f);
                g.DrawCurve(downPen, dnPts, 0, len - 1, 0.3f);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_backBuffer != null) e.Graphics.DrawImageUnscaled(_backBuffer, 0, 0);
        }


        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_gfx != null) { _gfx.Dispose(); _gfx = null; }
                if (_backBuffer != null) { _backBuffer.Dispose(); _backBuffer = null; }
                if (_labelFont != null) _labelFont.Dispose();
                if (_valueFont != null) _valueFont.Dispose();
                if (_subFont != null) _subFont.Dispose();
                if (_ellipsisFormat != null) _ellipsisFormat.Dispose();
                if (_rightFormat != null) _rightFormat.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
