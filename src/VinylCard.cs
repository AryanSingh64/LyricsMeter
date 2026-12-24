// From Uiverse.io by hoshikawamaki - https://uiverse.io/hoshikawamaki/pretty-panther-5
// MIT License, Copyright (c) hoshikawamaki (Haruhi Yunona)

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LyricsMeter
{
    /// <summary>
    /// Native GDI+ adaptation of hoshikawamaki's Tailwind CSS spinning vinyl
    /// player card from Uiverse.io, used for the Aurora theme (preset 4).
    /// Supports live album art inside the disc with the original night-sky and
    /// purple-hills vector scene as fallback, plus Feather-style outline icons.
    /// </summary>
    internal static class VinylCard
    {
        internal static readonly Color CardWhite = Color.White;
        internal static readonly Color CardDark = Color.FromArgb(24, 24, 31);
        internal static readonly Color DarkBorder = Color.FromArgb(84, 84, 102);
        internal static readonly Color DarkWell = Color.FromArgb(40, 36, 66);
        internal static readonly Color DarkInk = Color.FromArgb(244, 244, 248);
        internal static readonly Color DarkMuted = Color.FromArgb(164, 164, 186);
        internal static readonly Color Zinc400 = Color.FromArgb(161, 161, 170);
        internal static readonly Color Zinc600 = Color.FromArgb(82, 82, 91);
        internal static readonly Color Zinc900 = Color.FromArgb(24, 24, 27);
        internal static readonly Color Indigo100 = Color.FromArgb(224, 231, 255);
        internal static readonly Color Indigo500 = Color.FromArgb(99, 102, 241);
        internal static readonly Color Gray300 = Color.FromArgb(209, 213, 219);
        internal static readonly Color IconMuted = Color.FromArgb(119, 119, 119);
        internal static readonly Color PurpleDark = Color.FromArgb(128, 0, 128);       // purple
        internal static readonly Color PurpleMid = Color.FromArgb(147, 112, 219);    // mediumpurple
        internal static readonly Color PurpleDeep = Color.FromArgb(102, 51, 153);    // rebeccapurple

        private static Bitmap _fallbackScene;

        /// <summary>
        /// Draws the soft rounded-2xl white card body with a subtle zinc-400
        /// elevation shadow.
        /// </summary>
        internal static void DrawCardBase(Graphics g, RectangleF card, float radius, float s, bool dark = false)
        {
            if (card.Width < 4f || card.Height < 4f) return;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                // Soft layered shadow (equivalent to shadow-md shadow-zinc-400)
                for (int i = 3; i >= 1; i--)
                {
                    float spread = i * 1.4f * s;
                    float drop = i * 1.5f * s;
                    var sr = new RectangleF(card.X - spread * 0.5f, card.Y + drop - spread * 0.25f,
                        card.Width + spread, card.Height + spread * 0.6f);
                    using (var sp = LiquidGlass.RoundedRect(sr, radius + spread * 0.35f))
                    using (var sb = new SolidBrush(Color.FromArgb(dark ? (i == 1 ? 66 : i == 2 ? 38 : 20) : (i == 1 ? 42 : i == 2 ? 26 : 14), dark ? Color.Black : Zinc400)))
                        g.FillPath(sb, sp);
                }
                using (var path = LiquidGlass.RoundedRect(card, radius))
                using (var fill = new SolidBrush(dark ? CardDark : CardWhite))
                using (var rim = new Pen(Color.FromArgb(dark ? 115 : 90, dark ? DarkBorder : Zinc400), Math.Max(0.8f, 0.9f * s)))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(rim, path);
                }
            }
            finally { g.SmoothingMode = old; }
        }

        /// <summary>
        /// Draws a spinning vinyl disc with live album art (or the original
        /// night-sky/purple-hills SVG illustration), border-4 zinc-400 ring,
        /// soft shadow, and white center spindle hole.
        /// </summary>
        internal static void DrawVinylDisc(Graphics g, RectangleF bounds, Bitmap artwork, float angleDeg, float opacity, float s)
        {
            if (opacity <= 0.01f || bounds.Width < 4f || bounds.Height < 4f) return;
            float d = Math.Min(bounds.Width, bounds.Height);
            float cx = bounds.X + bounds.Width * 0.5f;
            float cy = bounds.Y + bounds.Height * 0.5f;
            float rimW = Math.Max(2.4f, 4f * (d / 128f));
            float holeD = d * 0.25f; // w-8 on 128px disc, w-6 on 96px disc

            SmoothingMode oldMode = g.SmoothingMode;
            InterpolationMode oldInterp = g.InterpolationMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var saved = g.Save();
            try
            {
                // Soft disc drop shadow
                float shDrop = 2.6f * s;
                using (var sh = new SolidBrush(Color.FromArgb(Mul(52, opacity), 24, 24, 30)))
                    g.FillEllipse(sh, cx - d * 0.5f, cy - d * 0.5f + shDrop, d, d);

                // Clip inner artwork area & rotate smoothly
                float innerD = Math.Max(2f, d - rimW * 2f);
                var innerRect = new RectangleF(cx - innerD * 0.5f, cy - innerD * 0.5f, innerD, innerD);
                using (var discClip = new GraphicsPath())
                {
                    discClip.AddEllipse(innerRect);
                    g.SetClip(discClip, CombineMode.Intersect);

                    var rotState = g.Save();
                    g.TranslateTransform(cx, cy);
                    g.RotateTransform(angleDeg);
                    var drawRect = new RectangleF(-innerD * 0.5f, -innerD * 0.5f, innerD, innerD);
                    Image src = artwork != null ? (Image)artwork : EnsureFallbackScene();
                    if (src != null)
                    {
                        float ratio = Math.Max(drawRect.Width / src.Width, drawRect.Height / src.Height);
                        float sw = src.Width * ratio, sh = src.Height * ratio;
                        var dest = new RectangleF(-sw * 0.5f, -sh * 0.5f, sw, sh);
                        if (opacity >= 0.99f)
                        {
                            g.DrawImage(src, dest);
                        }
                        else
                        {
                            using (var ia = new ImageAttributes())
                            {
                                var cm = new ColorMatrix();
                                cm.Matrix33 = opacity;
                                ia.SetColorMatrix(cm);
                                g.DrawImage(src, Rectangle.Round(dest), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                            }
                        }
                    }
                    // Subtle concentric vinyl groove glint
                    using (var groove = new Pen(Color.FromArgb(Mul(26, opacity), Color.White), Math.Max(0.8f, 0.9f * s)))
                        for (float r = holeD * 0.72f; r < innerD * 0.46f; r += innerD * 0.085f)
                            g.DrawEllipse(groove, -r, -r, r * 2f, r * 2f);
                    g.Restore(rotState);
                }

                // Restore clip before stroking outer rim & center spindle
                g.Restore(saved);
                saved = g.Save();

                using (var rim = new Pen(Color.FromArgb(Mul(255, opacity), Zinc400), rimW))
                    g.DrawEllipse(rim, cx - (d - rimW) * 0.5f, cy - (d - rimW) * 0.5f, d - rimW, d - rimW);

                // Center spindle shadow + white circle + zinc-400 border
                float hRim = Math.Max(2f, 4f * (d / 128f));
                using (var hs = new SolidBrush(Color.FromArgb(Mul(36, opacity), 24, 24, 30)))
                    g.FillEllipse(hs, cx - holeD * 0.5f, cy - holeD * 0.5f + 1.2f * s, holeD, holeD);
                using (var hf = new SolidBrush(Color.FromArgb(Mul(255, opacity), CardWhite)))
                    g.FillEllipse(hf, cx - holeD * 0.5f, cy - holeD * 0.5f, holeD, holeD);
                using (var hr = new Pen(Color.FromArgb(Mul(255, opacity), Zinc400), hRim))
                    g.DrawEllipse(hr, cx - (holeD - hRim) * 0.5f, cy - (holeD - hRim) * 0.5f, holeD - hRim, holeD - hRim);
            }
            finally
            {
                g.Restore(saved);
                g.SmoothingMode = oldMode;
                g.InterpolationMode = oldInterp;
            }
        }

        /// <summary>
        /// Exact 128x128 fallback SVG illustration from the Uiverse.io card:
        /// black sky, 6 white stars, glowing moon, and 5 layered purple hills.
        /// </summary>
        private static Bitmap EnsureFallbackScene()
        {
            if (_fallbackScene != null) return _fallbackScene;
            const int S = 256; // 2x supersampled for crisp rotation
            var bmp = new Bitmap(S, S, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(2f, 2f);
                g.Clear(Color.Black);
                using (var wb = new SolidBrush(Color.White))
                {
                    g.FillEllipse(wb, 18f, 18f, 4f, 4f);
                    g.FillEllipse(wb, 38f, 28f, 4f, 4f);
                    g.FillEllipse(wb, 58f, 8f, 4f, 4f);
                    g.FillEllipse(wb, 78f, 38f, 4f, 4f);
                    g.FillEllipse(wb, 98f, 18f, 4f, 4f);
                    g.FillEllipse(wb, 118f, 48f, 4f, 4f);
                    using (var halo = new SolidBrush(Color.FromArgb(128, 255, 255, 255)))
                        g.FillEllipse(halo, 80f, 20f, 20f, 20f);
                    g.FillEllipse(wb, 82f, 22f, 16f, 16f);
                }
                DrawHill(g, 0f, 128f, 32f, 64f, 64f, 128f, 128f, 128f, PurpleDark);
                DrawHill(g, 0f, 128f, 32f, 48f, 64f, 128f, 128f, 128f, PurpleMid);
                DrawHill(g, 0f, 128f, 32f, 32f, 64f, 128f, 128f, 128f, PurpleDeep);
                DrawHill(g, 0f, 128f, 16f, 64f, 32f, 128f, 64f, 128f, PurpleDark);
                DrawHill(g, 64f, 128f, 80f, 64f, 96f, 128f, 128f, 128f, PurpleMid);
            }
            _fallbackScene = bmp;
            return _fallbackScene;
        }

        private static void DrawHill(Graphics g, float x0, float y0, float cx, float cy, float x1, float y1, float x2, float y2, Color fill)
        {
            // Quadratic Bezier M(x0,y0) Q(cx,cy)(x1,y1) T(x2,y2) converted to cubic
            float c1x = x0 + (2f / 3f) * (cx - x0), c1y = y0 + (2f / 3f) * (cy - y0);
            float c2x = x1 + (2f / 3f) * (cx - x1), c2y = y1 + (2f / 3f) * (cy - y1);
            float rcx = 2f * x1 - cx, rcy = 2f * y1 - cy;
            float c3x = x1 + (2f / 3f) * (rcx - x1), c3y = y1 + (2f / 3f) * (rcy - y1);
            float c4x = x2 + (2f / 3f) * (rcx - x2), c4y = y2 + (2f / 3f) * (rcy - y2);
            using (var path = new GraphicsPath())
            {
                path.AddBezier(x0, y0, c1x, c1y, c2x, c2y, x1, y1);
                path.AddBezier(x1, y1, c3x, c3y, c4x, c4y, x2, y2);
                path.CloseFigure();
                using (var br = new SolidBrush(fill)) g.FillPath(br, path);
                using (var pen = new Pen(Color.Black, 1f)) g.DrawPath(pen, path);
            }
        }

        /// <summary>
        /// Draws the rounded indigo-100 progress bar well background.
        /// </summary>
        internal static void DrawProgressWell(Graphics g, RectangleF well, float s, bool dark = false)
        {
            if (well.Width < 4f || well.Height < 4f) return;
            using (var path = LiquidGlass.RoundedRect(well, 6f * s))
            using (var br = new SolidBrush(dark ? DarkWell : Indigo100))
                g.FillPath(br, path);
        }

        internal static void DrawModeIcon(Graphics g, RectangleF bounds, bool isDarkMode, bool hover, float s)
        {
            Color ink = isDarkMode ? Color.FromArgb(hover ? 255 : 220, 250, 232, 168) : Color.FromArgb(hover ? 255 : 190, Zinc600);
            if (hover)
                using (var hb = new SolidBrush(Color.FromArgb(isDarkMode ? 36 : 20, ink)))
                    g.FillEllipse(hb, bounds);
            float cx = bounds.X + bounds.Width * 0.5f, cy = bounds.Y + bounds.Height * 0.5f;
            float r = Math.Min(bounds.Width, bounds.Height) * 0.28f;
            using (var pen = new Pen(ink, Math.Max(1.2f, 1.4f * s)))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (isDarkMode)
                {
                    // Sun icon (click to switch to Light)
                    g.DrawEllipse(pen, cx - r * 0.55f, cy - r * 0.55f, r * 1.1f, r * 1.1f);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4.0;
                        float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
                        g.DrawLine(pen, cx + ca * r * 0.85f, cy + sa * r * 0.85f, cx + ca * r * 1.15f, cy + sa * r * 1.15f);
                    }
                }
                else
                {
                    // True crescent moon icon (click to switch to Dark)
                    using (var outer = new GraphicsPath())
                    using (var cutout = new GraphicsPath())
                    {
                        float d = r * 1.9f;
                        outer.AddEllipse(cx - d * 0.5f, cy - d * 0.5f, d, d);
                        cutout.AddEllipse(cx - d * 0.14f, cy - d * 0.62f, d * 0.88f, d * 0.88f);
                        var region = new Region(outer);
                        try
                        {
                            region.Exclude(cutout);
                            using (var br = new SolidBrush(ink)) g.FillRegion(br, region);
                        }
                        finally { region.Dispose(); }
                    }
                }
            }
        }

        /// <summary>
        /// Draws the slider track (gray-300 / purple fill) and white circular
        /// thumb with a 2px zinc-400 border and soft shadow.
        /// </summary>
        internal static void DrawSlider(Graphics g, RectangleF bar, float fraction, float s, bool dark = false)
        {
            float cy = bar.Y + bar.Height * 0.5f;
            float th = Math.Max(3f, 4f * s);
            float frac = Math.Max(0f, Math.Min(1f, fraction));
            float thumbD = 12f * s;
            float left = bar.X + thumbD * 0.5f;
            float right = Math.Max(left + 2f, bar.Right - thumbD * 0.5f);
            float span = right - left;
            float tx = left + span * frac;

            using (var track = LiquidGlass.RoundedRect(new RectangleF(left, cy - th * 0.5f, span, th), th * 0.5f))
            using (var br = new SolidBrush(dark ? Color.FromArgb(72, 68, 102) : Gray300))
                g.FillPath(br, track);

            if (frac > 0.002f)
            {
                float fw = Math.Max(th, tx - left);
                using (var fillPath = LiquidGlass.RoundedRect(new RectangleF(left, cy - th * 0.5f, fw, th), th * 0.5f))
                using (var fill = new LinearGradientBrush(new RectangleF(left, cy - th * 0.5f, fw, th), dark ? Color.FromArgb(182, 148, 255) : PurpleMid, dark ? Color.FromArgb(130, 96, 232) : PurpleDeep, 0f))
                    g.FillPath(fill, fillPath);
            }

            // Soft thumb shadow + white circle + zinc border
            using (var sh = new SolidBrush(Color.FromArgb(46, 24, 24, 30)))
                g.FillEllipse(sh, tx - thumbD * 0.5f, cy - thumbD * 0.5f + 1.2f * s, thumbD, thumbD);
            using (var tf = new SolidBrush(CardWhite))
                g.FillEllipse(tf, tx - thumbD * 0.5f, cy - thumbD * 0.5f, thumbD, thumbD);
            float bw = Math.Max(1.4f, 2f * s);
            using (var tb = new Pen(dark ? Color.FromArgb(182, 148, 255) : Zinc400, bw))
                g.DrawEllipse(tb, tx - (thumbD - bw) * 0.5f, cy - (thumbD - bw) * 0.5f, thumbD - bw, thumbD - bw);
        }

        /// <summary>
        /// Draws Feather-style rounded-stroke outline icons matching the
        /// Uiverse.io card (repeat/shuffle, skip-back, play/pause, skip-forward, list).
        /// Uses explicit pixel-space coordinates and HighQuality pixel offset so icons
        /// stay razor-sharp at 1.0x, 1.25x, and 1.5x desktop DPI.
        /// </summary>
        internal static void DrawFeatherIcon(Graphics g, int index, bool playing, bool shuffleActive, Color ink, float size, PointF center)
        {
            var oldSmooth = g.SmoothingMode;
            var oldOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float u = size / 24f;
            float ox = (float)Math.Round(center.X - 12f * u);
            float oy = (float)Math.Round(center.Y - 12f * u);
            float stroke = Math.Max(1.35f, Math.Min(2.2f, 1.9f * u));
            try
            {
                Func<float, float, PointF> P = (x, y) => new PointF(ox + x * u, oy + y * u);
                Func<float, float> Sx = x => (float)Math.Round(ox + x * u) + 0.5f;
                Func<float, float> Sy = y => (float)Math.Round(oy + y * u) + 0.5f;
                using (var pen = new Pen(ink, stroke))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    switch (index)
                    {
                        case 0: // repeat / shuffle
                            if (shuffleActive)
                            {
                                g.DrawLines(pen, new[] { P(16, 3), P(21, 3), P(21, 8) });
                                g.DrawLine(pen, P(4, 20), P(21, 3));
                                g.DrawLines(pen, new[] { P(21, 16), P(21, 21), P(16, 21) });
                                g.DrawLine(pen, P(15, 15), P(21, 21));
                                g.DrawLine(pen, P(4, 4), P(9, 9));
                            }
                            else
                            {
                                g.DrawLines(pen, new[] { P(17, 1.5f), P(21, 5.5f), P(17, 9.5f) });
                                g.DrawArc(pen, ox + 3f * u, oy + 5.5f * u, 8f * u, 8f * u, 180, 90);
                                g.DrawLine(pen, P(7, 5.5f), P(21, 5.5f));
                                g.DrawLine(pen, P(3, 9.5f), P(3, 11.5f));
                                g.DrawLines(pen, new[] { P(7, 22.5f), P(3, 18.5f), P(7, 14.5f) });
                                g.DrawArc(pen, ox + 13f * u, oy + 10.5f * u, 8f * u, 8f * u, 0, 90);
                                g.DrawLine(pen, P(17, 18.5f), P(3, 18.5f));
                                g.DrawLine(pen, P(21, 14.5f), P(21, 12.5f));
                            }
                            break;
                        case 1: // skip-back
                            g.DrawPolygon(pen, new[] { P(19, 19.5f), P(9.5f, 12), P(19, 4.5f) });
                            g.DrawLine(pen, Sx(5.2f), Sy(4.8f), Sx(5.2f), Sy(19.2f));
                            break;
                        case 2: // play or pause
                            if (playing)
                            {
                                float x1 = (float)Math.Round(ox + 6.2f * u), x2 = (float)Math.Round(ox + 14.2f * u);
                                float py = (float)Math.Round(oy + 4.5f * u), bw = Math.Max(3f, (float)Math.Round(3.8f * u)), bh = Math.Max(10f, (float)Math.Round(15f * u));
                                g.DrawRectangle(pen, x1, py, bw, bh);
                                g.DrawRectangle(pen, x2, py, bw, bh);
                            }
                            else
                            {
                                g.DrawPolygon(pen, new[] { P(5.5f, 3.5f), P(19.5f, 12), P(5.5f, 20.5f) });
                            }
                            break;
                        case 3: // skip-forward
                            g.DrawPolygon(pen, new[] { P(5, 4.5f), P(14.5f, 12), P(5, 19.5f) });
                            g.DrawLine(pen, Sx(18.8f), Sy(4.8f), Sx(18.8f), Sy(19.2f));
                            break;
                        case 4: // lyrics list
                            float y1 = Sy(6), y2 = Sy(12), y3 = Sy(18);
                            g.DrawLine(pen, Sx(8.2f), y1, Sx(21), y1);
                            g.DrawLine(pen, Sx(8.2f), y2, Sx(21), y2);
                            g.DrawLine(pen, Sx(8.2f), y3, Sx(21), y3);
                            using (var dot = new SolidBrush(ink))
                            {
                                float dr = Math.Max(1.6f, stroke * 1.15f);
                                float dx = Sx(3.6f) - dr * 0.5f;
                                g.FillEllipse(dot, dx, y1 - dr * 0.5f, dr, dr);
                                g.FillEllipse(dot, dx, y2 - dr * 0.5f, dr, dr);
                                g.FillEllipse(dot, dx, y3 - dr * 0.5f, dr, dr);
                            }
                            break;
                    }
                }
            }
            finally
            {
                g.SmoothingMode = oldSmooth;
                g.PixelOffsetMode = oldOffset;
            }
        }

        internal static void ReleaseCache()
        {
            if (_fallbackScene != null) { _fallbackScene.Dispose(); _fallbackScene = null; }
        }

        private static int Mul(int alpha, float factor)
        {
            return (int)Math.Max(0, Math.Min(255, Math.Round(alpha * factor)));
        }
    }
}
