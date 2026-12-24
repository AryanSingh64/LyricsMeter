using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LyricsMeter
{
    /// <summary>
    /// Cartoony golden-hour anime Sunset card for Preset 6.
    /// Styled like a cozy Makoto Shinkai / Ghibli comic frame: twilight indigo-to-sakura-to-amber
    /// sky, giant glowing sun, cel-shaded layered clouds, distant mountain/torii skyline,
    /// floating sakura petals, bold cream sticker bezel with dark-plum comic outline,
    /// tilted Polaroid cover art with washi tape strip, and crisp frosted lyric HUD.
    /// Static sky/cloud/frame artwork is pre-baked into a cached bitmap to minimize CPU & RAM.
    /// </summary>
    internal static class SunsetAnimeCard
    {
        internal static readonly Color InkPlum = Color.FromArgb(44, 24, 52);
        internal static readonly Color CreamFrame = Color.FromArgb(255, 247, 234);
        internal static readonly Color SunCore = Color.FromArgb(255, 246, 198);
        internal static readonly Color SunRim = Color.FromArgb(255, 168, 96);
        internal static readonly Color SkyTop = Color.FromArgb(62, 46, 108);
        internal static readonly Color SkyMid = Color.FromArgb(228, 114, 134);
        internal static readonly Color SkyBot = Color.FromArgb(255, 198, 112);
        internal static readonly Color CoralAccent = Color.FromArgb(255, 122, 108);
        internal static readonly Color GoldAccent = Color.FromArgb(255, 214, 116);

        private static Bitmap _cachedBg;
        private static int _cachedW, _cachedH;
        private static float _cachedScale;

        internal static void ReleaseCache()
        {
            if (_cachedBg != null) { _cachedBg.Dispose(); _cachedBg = null; }
            _cachedW = _cachedH = 0;
        }

        private static Bitmap EnsureBackground(int w, int h, float s)
        {
            if (_cachedBg != null && _cachedW == w && _cachedH == h && Math.Abs(_cachedScale - s) < 0.01f)
                return _cachedBg;
            ReleaseCache();
            var bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float pad = 4f * s;
                var card = new RectangleF(pad, pad, w - pad * 2f - 2f * s, h - pad * 2f - 3f * s);
                float rad = 20f * s;

                // Bold anime/comic solid offset drop shadow (no muddy blur)
                var shadow = new RectangleF(card.X + 3f * s, card.Y + 4f * s, card.Width, card.Height);
                using (var sp = LiquidGlass.RoundedRect(shadow, rad))
                using (var sb = new SolidBrush(Color.FromArgb(145, 28, 14, 38)))
                    g.FillPath(sb, sp);

                // Cream sticker outer rim
                using (var outerPath = LiquidGlass.RoundedRect(card, rad))
                using (var cream = new SolidBrush(CreamFrame))
                using (var inkPen = new Pen(InkPlum, Math.Max(2f, 2.4f * s)))
                {
                    g.FillPath(cream, outerPath);
                    g.DrawPath(inkPen, outerPath);
                }

                // Inner sky viewport inset inside the cream sticker frame
                var inner = RectangleF.Inflate(card, -5f * s, -5f * s);
                float innerRad = Math.Max(8f, rad - 5f * s);
                using (var ip = LiquidGlass.RoundedRect(inner, innerRad))
                {
                    var st = g.Save();
                    g.SetClip(ip, CombineMode.Intersect);

                    // Golden-hour Shinkai twilight sky gradient
                    using (var sky = new LinearGradientBrush(inner, SkyTop, SkyBot, 90f))
                    {
                        sky.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, 0.42f, 0.74f, 1f },
                            Colors = new[] {
                                Color.FromArgb(56, 40, 102),
                                Color.FromArgb(164, 78, 134),
                                Color.FromArgb(244, 130, 114),
                                Color.FromArgb(255, 212, 128)
                            }
                        };
                        g.FillRectangle(sky, inner);
                    }

                    // Twinkling 4-point anime sparkles in upper twilight
                    DrawSparkle(g, inner.X + inner.Width * 0.14f, inner.Y + 18f * s, 4.5f * s, Color.FromArgb(230, 255, 248, 224));
                    DrawSparkle(g, inner.X + inner.Width * 0.44f, inner.Y + 14f * s, 3.6f * s, Color.FromArgb(210, 255, 242, 214));
                    DrawSparkle(g, inner.X + inner.Width * 0.84f, inner.Y + 22f * s, 5.2f * s, Color.FromArgb(240, 255, 250, 226));
                    DrawSparkle(g, inner.X + inner.Width * 0.68f, inner.Y + 34f * s, 3.0f * s, Color.FromArgb(190, 255, 232, 200));

                    // Giant warm glowing sunset sun disc tucked nicely behind the ridge & right of text
                    float sunD = 72f * s;
                    float sx = inner.Right - sunD * 0.78f;
                    float sy = inner.Bottom - 112f * s;
                    using (var halo = new GraphicsPath())
                    {
                        halo.AddEllipse(sx - 20f * s, sy - 20f * s, sunD + 40f * s, sunD + 40f * s);
                        using (var pgb = new PathGradientBrush(halo))
                        {
                            pgb.CenterColor = Color.FromArgb(100, 255, 212, 118);
                            pgb.SurroundColors = new[] { Color.Transparent };
                            g.FillPath(pgb, halo);
                        }
                    }
                    using (var sunGrad = new LinearGradientBrush(new RectangleF(sx, sy, sunD, sunD), SunCore, SunRim, 90f))
                    {
                        g.FillEllipse(sunGrad, sx, sy, sunD, sunD);
                    }

                    // Solid cel-shaded anime puffy clouds (no overlapping transparent seams)
                    DrawCelCloud(g, inner.Right - 88f * s, inner.Y + 46f * s, 72f * s, 20f * s, s,
                        Color.FromArgb(255, 255, 224, 194), Color.FromArgb(255, 226, 134, 142));
                    DrawCelCloud(g, inner.X + 86f * s, inner.Y + 34f * s, 54f * s, 15f * s, s,
                        Color.FromArgb(240, 255, 208, 186), Color.FromArgb(240, 194, 112, 146));

                    // Soft dark-plum readability veil behind track title / artist / lyric
                    using (var textScrim = new LinearGradientBrush(
                        new RectangleF(inner.X + 100f * s, inner.Y + 26f * s, inner.Width - 108f * s, 96f * s),
                        Color.FromArgb(95, 36, 18, 52), Color.FromArgb(24, 36, 18, 52), 0f))
                    using (var tsp = LiquidGlass.RoundedRect(new RectangleF(inner.X + 104f * s, inner.Y + 30f * s, inner.Width - 114f * s, 86f * s), 12f * s))
                        g.FillPath(textScrim, tsp);

                    // Distant rolling anime hills + cozy rooftop/mountain silhouette
                    float baseLine = inner.Bottom;
                    using (var farHill = new GraphicsPath())
                    {
                        farHill.AddBezier(inner.X - 6f * s, baseLine - 66f * s,
                            inner.X + inner.Width * 0.25f, baseLine - 92f * s,
                            inner.X + inner.Width * 0.55f, baseLine - 58f * s,
                            inner.Right + 6f * s, baseLine - 78f * s);
                        farHill.AddLine(inner.Right + 6f * s, baseLine, inner.X - 6f * s, baseLine);
                        farHill.CloseFigure();
                        using (var fb = new SolidBrush(Color.FromArgb(195, 118, 64, 114)))
                            g.FillPath(fb, farHill);
                    }

                    // Tiny iconic torii gate silhouette on the sunlit ridge!
                    DrawMiniTorii(g, inner.Right - 58f * s, baseLine - 76f * s, 22f * s, Color.FromArgb(228, 68, 28, 56));

                    // Foreground deep plum ridge
                    using (var nearHill = new GraphicsPath())
                    {
                        nearHill.AddBezier(inner.X - 6f * s, baseLine - 46f * s,
                            inner.X + inner.Width * 0.36f, baseLine - 58f * s,
                            inner.X + inner.Width * 0.72f, baseLine - 34f * s,
                            inner.Right + 6f * s, baseLine - 52f * s);
                        nearHill.AddLine(inner.Right + 6f * s, baseLine, inner.X - 6f * s, baseLine);
                        nearHill.CloseFigure();
                        using (var nb = new SolidBrush(Color.FromArgb(242, 48, 26, 56)))
                            g.FillPath(nb, nearHill);
                    }

                    // Drifting stylized sakura petals
                    DrawPetal(g, inner.X + 128f * s, inner.Y + 26f * s, 5.2f * s, 28f, s);
                    DrawPetal(g, inner.X + 206f * s, inner.Y + 42f * s, 4.4f * s, -42f, s);
                    DrawPetal(g, inner.X + 264f * s, inner.Y + 86f * s, 4.8f * s, 18f, s);

                    // Dark translucent bottom HUD panel for crisp text & progress legibility
                    var hud = new RectangleF(inner.X + 8f * s, inner.Bottom - 62f * s, inner.Width - 16f * s, 54f * s);
                    using (var hp = LiquidGlass.RoundedRect(hud, 13f * s))
                    using (var hf = new SolidBrush(Color.FromArgb(196, 36, 20, 46)))
                    using (var hr = new Pen(Color.FromArgb(170, 255, 224, 178), Math.Max(1f, 1.25f * s)))
                    { g.FillPath(hf, hp); g.DrawPath(hr, hp); }

                    g.Restore(st);

                    // Crisp inner dark-plum comic ink stroke
                    using (var innerInk = new Pen(InkPlum, Math.Max(1.2f, 1.6f * s)))
                        g.DrawPath(innerInk, ip);
                }
            }
            _cachedBg = bmp;
            _cachedW = w;
            _cachedH = h;
            _cachedScale = s;
            return _cachedBg;
        }

        internal static void DrawCard(Graphics g, Size canvas, Bitmap artwork, float s)
        {
            var bg = EnsureBackground(canvas.Width, canvas.Height, s);
            g.DrawImageUnscaled(bg, 0, 0);

            // Tilted anime Polaroid album frame with cute washi tape sticker!
            float pad = 4f * s;
            float artSz = 78f * s;
            var artCenter = new PointF(pad + 58f * s, pad + 62f * s);
            var saved = g.Save();
            try
            {
                g.TranslateTransform(artCenter.X, artCenter.Y);
                g.RotateTransform(-5.5f);

                var pol = new RectangleF(-artSz * 0.5f - 5f * s, -artSz * 0.5f - 5f * s, artSz + 10f * s, artSz + 18f * s);
                var polSh = new RectangleF(pol.X + 2.5f * s, pol.Y + 3f * s, pol.Width, pol.Height);
                using (var sp = LiquidGlass.RoundedRect(polSh, 8f * s))
                using (var sb = new SolidBrush(Color.FromArgb(100, 32, 14, 42)))
                    g.FillPath(sb, sp);

                using (var pp = LiquidGlass.RoundedRect(pol, 8f * s))
                using (var pf = new SolidBrush(CreamFrame))
                using (var pi = new Pen(InkPlum, Math.Max(1.5f, 1.9f * s)))
                { g.FillPath(pf, pp); g.DrawPath(pi, pp); }

                var pic = new RectangleF(-artSz * 0.5f, -artSz * 0.5f, artSz, artSz);
                using (var cp = LiquidGlass.RoundedRect(pic, 4f * s))
                {
                    var st = g.Save();
                    g.SetClip(cp, CombineMode.Intersect);
                    if (artwork != null)
                    {
                        float ratio = Math.Max(pic.Width / artwork.Width, pic.Height / artwork.Height);
                        float aw = artwork.Width * ratio, ah = artwork.Height * ratio;
                        g.DrawImage(artwork, pic.X + (pic.Width - aw) * 0.5f, pic.Y + (pic.Height - ah) * 0.5f, aw, ah);
                    }
                    else
                    {
                        using (var fg = new LinearGradientBrush(pic, SkyMid, SkyBot, 135f))
                            g.FillRectangle(fg, pic);
                        DrawSparkle(g, 0f, 0f, 16f * s, CreamFrame);
                    }
                    g.Restore(st);
                    using (var pRim = new Pen(InkPlum, Math.Max(1f, 1.2f * s)))
                        g.DrawPath(pRim, cp);
                }

                // Cute sakura-coral washi tape strip across top of Polaroid
                var tape = new RectangleF(-18f * s, pol.Y - 6f * s, 36f * s, 11f * s);
                using (var tf = new SolidBrush(Color.FromArgb(228, 255, 168, 162)))
                using (var tr = new Pen(Color.FromArgb(180, InkPlum), Math.Max(0.9f, s)))
                { g.FillRectangle(tf, tape); g.DrawRectangle(tr, tape.X, tape.Y, tape.Width, tape.Height); }
            }
            finally { g.Restore(saved); }
        }

        internal static void DrawSlider(Graphics g, RectangleF bar, float fraction, float s)
        {
            if (bar.Width < 8f || bar.Height < 4f) return;
            float cy = bar.Y + bar.Height * 0.5f;
            float h = Math.Min(bar.Height - 2f * s, 8.2f * s);
            float frac = Math.Max(0f, Math.Min(1f, fraction));
            float left = bar.X + 6f * s;
            float right = Math.Max(left + 4f, bar.Right - 6f * s);
            float span = right - left;
            float x = left + span * frac;

            // Chunky cel-shaded progress track with bold plum-ink border
            using (var tp = LiquidGlass.RoundedRect(new RectangleF(left, cy - h * 0.5f, span, h), h * 0.5f))
            using (var tf = new SolidBrush(Color.FromArgb(165, 22, 12, 30)))
            using (var tr = new Pen(InkPlum, Math.Max(1.2f, 1.4f * s)))
            { g.FillPath(tf, tp); g.DrawPath(tr, tp); }

            if (frac > 0.004f)
            {
                float fw = Math.Max(h, span * frac);
                using (var fp = LiquidGlass.RoundedRect(new RectangleF(left, cy - h * 0.5f, fw, h), h * 0.5f))
                using (var fg = new LinearGradientBrush(new RectangleF(left, cy - h * 0.5f, fw, h), CoralAccent, GoldAccent, 0f))
                {
                    g.FillPath(fg, fp);
                    using (var gloss = new SolidBrush(Color.FromArgb(95, 255, 250, 232)))
                    using (var gp = LiquidGlass.RoundedRect(new RectangleF(left + 2f * s, cy - h * 0.5f + 1.2f * s, Math.Max(1f, fw - 4f * s), Math.Max(1f, h * 0.32f)), h * 0.16f))
                        g.FillPath(gloss, gp);
                }
            }

            // Cute bright sun-star knob with dark-plum comic outline
            float r = 6.2f * s;
            using (var halo = new SolidBrush(Color.FromArgb(72, 255, 214, 108)))
                g.FillEllipse(halo, x - r - 2.2f * s, cy - r - 2.2f * s, (r + 2.2f * s) * 2f, (r + 2.2f * s) * 2f);
            using (var kf = new SolidBrush(SunCore))
            using (var ki = new Pen(InkPlum, Math.Max(1.3f, 1.6f * s)))
            { g.FillEllipse(kf, x - r, cy - r, r * 2f, r * 2f); g.DrawEllipse(ki, x - r, cy - r, r * 2f, r * 2f); }
            DrawSparkle(g, x, cy, r * 0.56f, CoralAccent);
        }

        private static void DrawCelCloud(Graphics g, float x, float y, float w, float h, float s, Color topCol, Color botCol)
        {
            using (var p = new GraphicsPath(FillMode.Winding))
            {
                // Unified flat-bottom cel-shaded anime cloud silhouette
                p.AddRectangle(new RectangleF(x + w * 0.14f, y + h * 0.56f, w * 0.72f, h * 0.44f));
                p.AddEllipse(x, y + h * 0.34f, w * 0.42f, h * 0.66f);
                p.AddEllipse(x + w * 0.20f, y, w * 0.48f, h * 0.98f);
                p.AddEllipse(x + w * 0.54f, y + h * 0.30f, w * 0.44f, h * 0.70f);
                using (var fill = new LinearGradientBrush(new RectangleF(x, y, w, h), topCol, botCol, 90f))
                    g.FillPath(fill, p);
            }
        }

        private static void DrawMiniTorii(Graphics g, float cx, float bottomY, float h, Color col)
        {
            using (var pen = new Pen(col, Math.Max(1.6f, h * 0.11f)))
            {
                g.DrawLine(pen, cx - h * 0.34f, bottomY, cx - h * 0.29f, bottomY - h * 0.85f);
                g.DrawLine(pen, cx + h * 0.34f, bottomY, cx + h * 0.29f, bottomY - h * 0.85f);
                g.DrawLine(pen, cx - h * 0.52f, bottomY - h * 0.64f, cx + h * 0.52f, bottomY - h * 0.64f);
            }
            using (var topPen = new Pen(col, Math.Max(2.2f, h * 0.16f)))
            {
                topPen.StartCap = topPen.EndCap = LineCap.Round;
                g.DrawLine(topPen, cx - h * 0.64f, bottomY - h * 0.90f, cx + h * 0.64f, bottomY - h * 0.90f);
            }
        }

        private static void DrawSparkle(Graphics g, float cx, float cy, float r, Color col)
        {
            using (var p = new GraphicsPath())
            {
                float t = r * 0.26f;
                p.AddPolygon(new[] {
                    new PointF(cx, cy - r), new PointF(cx + t, cy - t),
                    new PointF(cx + r, cy), new PointF(cx + t, cy + t),
                    new PointF(cx, cy + r), new PointF(cx - t, cy + t),
                    new PointF(cx - r, cy), new PointF(cx - t, cy - t)
                });
                using (var b = new SolidBrush(col)) g.FillPath(b, p);
            }
        }

        private static void DrawPetal(Graphics g, float x, float y, float r, float angle, float s)
        {
            var st = g.Save();
            try
            {
                g.TranslateTransform(x, y);
                g.RotateTransform(angle);
                using (var b = new SolidBrush(Color.FromArgb(225, 255, 198, 214)))
                    g.FillEllipse(b, -r, -r * 0.55f, r * 2f, r * 1.1f);
            }
            finally { g.Restore(st); }
        }
    }
}
