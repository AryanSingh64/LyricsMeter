using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LyricsMeter
{
    /// <summary>
    /// Exact 1:1 Braun / Teenage Engineering inspired pocket radio card for the
    /// Glyph theme (preset 2). Features a rounded square matte-white housing,
    /// perforated square speaker grille with a subtle recessed woofer cone,
    /// dark glossy FM/AM analog tuner dial, and a glowing vertical red tuning
    /// needle that glides smoothly with song playback progress.
    /// </summary>
    internal static class RadioGlyphCard
    {
        internal static readonly Color HousingWhite = Color.FromArgb(245, 246, 248);
        internal static readonly Color HousingEdge = Color.FromArgb(212, 215, 220);
        internal static readonly Color GrilleBg = Color.FromArgb(236, 238, 242);
        internal static readonly Color GrilleHole = Color.FromArgb(174, 178, 186);
        internal static readonly Color DialTop = Color.FromArgb(30, 31, 34);
        internal static readonly Color DialMid = Color.FromArgb(18, 19, 21);
        internal static readonly Color DialBot = Color.FromArgb(12, 13, 15);
        internal static readonly Color DialMuted = Color.FromArgb(132, 135, 140);
        internal static readonly Color DialInk = Color.FromArgb(238, 240, 244);
        internal static readonly Color NeedleBright = Color.FromArgb(255, 58, 48);
        internal static readonly Color NeedleCore = Color.FromArgb(224, 24, 24);
        internal static readonly Color NeedleDark = Color.FromArgb(148, 10, 12);

        private static Bitmap _staticShell;
        private static int _shellW, _shellH;
        private static float _shellScale;
        private static Bitmap _cachedArtRef;

        internal static void ReleaseCache()
        {
            if (_staticShell != null) { _staticShell.Dispose(); _staticShell = null; }
            _cachedArtRef = null;
            _shellW = _shellH = 0;
        }

        private static Bitmap EnsureShell(int cw, int ch, RectangleF bounds, Bitmap artwork, float s)
        {
            bool artChanged = !ReferenceEquals(_cachedArtRef, artwork);
            if (!artChanged && _staticShell != null && _shellW == cw && _shellH == ch && Math.Abs(_shellScale - s) < 0.01f)
                return _staticShell;
            if (_staticShell != null) { _staticShell.Dispose(); _staticShell = null; }
            var bmp = new Bitmap(Math.Max(1, cw), Math.Max(1, ch), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                DrawStaticShell(g, bounds, artwork, s);
            }
            _staticShell = bmp;
            _shellW = cw;
            _shellH = ch;
            _shellScale = s;
            _cachedArtRef = artwork;
            return _staticShell;
        }

        internal static void DrawBody(Graphics g, RectangleF bounds, Bitmap artwork, float progress, float hoverAmt, float s)
        {
            if (bounds.Width < 20f || bounds.Height < 20f) return;
            int cw = (int)Math.Ceiling(bounds.Right + 6f * s);
            int ch = (int)Math.Ceiling(bounds.Bottom + 6f * s);
            var shell = EnsureShell(cw, ch, bounds, artwork, s);
            g.DrawImageUnscaled(shell, 0, 0);

            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                float radius = Math.Min(34f * s, Math.Min(bounds.Width, bounds.Height) * 0.14f);
                float bezel = 6f * s;
                var inner = RectangleF.Inflate(bounds, -bezel, -bezel);
                float innerRad = Math.Max(4f, radius - bezel);
                float seamGap = 3.5f * s;
                float grilleH = inner.Height * 0.575f;
                var grilleRect = new RectangleF(inner.X, inner.Y, inner.Width, grilleH);
                var dialRect = new RectangleF(inner.X, grilleRect.Bottom + seamGap, inner.Width, Math.Max(10f, inner.Bottom - (grilleRect.Bottom + seamGap)));

                // Glowing vertical RED tuning needle gliding smoothly with playback progress!
                using (var dp = BottomRoundedRect(dialRect, 4.5f * s, innerRad))
                {
                    var state = g.Save();
                    g.SetClip(dp, CombineMode.Intersect);
                    float frac = Math.Max(0f, Math.Min(1f, progress));
                    float nx = dialRect.X + 18f * s + (dialRect.Width - 36f * s) * frac;
                    float nw = Math.Max(4.2f, 5.4f * s);
                    using (var glow = new LinearGradientBrush(new RectangleF(nx - nw * 1.8f, dialRect.Y, nw * 3.6f, dialRect.Height), Color.Transparent, Color.Transparent, 0f))
                    {
                        glow.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, 0.5f, 1f },
                            Colors = new[] { Color.Transparent, Color.FromArgb(92, 255, 42, 34), Color.Transparent }
                        };
                        g.FillRectangle(glow, nx - nw * 1.8f, dialRect.Y, nw * 3.6f, dialRect.Height);
                    }
                    var needleRect = new RectangleF(nx - nw * 0.5f, dialRect.Y + 2f * s, nw, dialRect.Height - 4f * s);
                    using (var nGrad = new LinearGradientBrush(needleRect, NeedleDark, NeedleBright, 0f))
                    {
                        nGrad.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, 0.32f, 0.65f, 1f },
                            Colors = new[] { NeedleDark, NeedleCore, NeedleBright, NeedleDark }
                        };
                        using (var np = LiquidGlass.RoundedRect(needleRect, nw * 0.45f))
                            g.FillPath(nGrad, np);
                    }
                    using (var sheen = new SolidBrush(Color.FromArgb(140, 255, 220, 215)))
                        g.FillRectangle(sheen, nx - 0.6f * s, needleRect.Y + 2f * s, Math.Max(0.8f, 1.1f * s), needleRect.Height - 4f * s);
                    using (var glass = new LinearGradientBrush(
                        new RectangleF(dialRect.X, dialRect.Y, dialRect.Width, dialRect.Height * 0.36f),
                        Color.FromArgb(32, 255, 255, 255), Color.Transparent, 90f))
                        g.FillRectangle(glass, dialRect.X, dialRect.Y, dialRect.Width, dialRect.Height * 0.36f);
                    using (var dRim = new Pen(Color.FromArgb(165, 0, 0, 0), Math.Max(1.2f, 1.8f * s)))
                        g.DrawPath(dRim, dp);
                    g.Restore(state);
                }

                // Soft frosted metadata pill revealed smoothly on hover so the
                // resting state stays an exact 1:1 Braun / TE pocket radio.
                if (hoverAmt > 0.02f)
                {
                    var scrim = new RectangleF(grilleRect.X + 8f * s, grilleRect.Bottom - 54f * s, grilleRect.Width - 16f * s, 46f * s);
                    using (var sp = LiquidGlass.RoundedRect(scrim, 12f * s))
                    using (var sf = new SolidBrush(Color.FromArgb((int)(218 * hoverAmt), 255, 255, 255)))
                    using (var sr = new Pen(Color.FromArgb((int)(145 * hoverAmt), 192, 196, 204), Math.Max(0.8f, s)))
                    {
                        g.FillPath(sf, sp);
                        g.DrawPath(sr, sp);
                    }
                }
            }
            finally { g.SmoothingMode = oldMode; }
        }

        private static void DrawStaticShell(Graphics g, RectangleF bounds, Bitmap artwork, float s)
        {
            if (bounds.Width < 20f || bounds.Height < 20f) return;
            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                float radius = Math.Min(34f * s, Math.Min(bounds.Width, bounds.Height) * 0.14f);
                float bezel = 6f * s;

                // Soft grounding shadow
                var shadowRect = new RectangleF(bounds.X + 1f * s, bounds.Y + 4f * s, bounds.Width - 2f * s, bounds.Height - 2f * s);
                using (var sp = LiquidGlass.RoundedRect(shadowRect, radius))
                using (var sb = new SolidBrush(Color.FromArgb(72, 0, 0, 0)))
                    g.FillPath(sb, sp);

                // Matte white rounded square housing (exact Image 2 shell)
                using (var outer = LiquidGlass.RoundedRect(bounds, radius))
                using (var shell = new LinearGradientBrush(bounds, Color.White, Color.FromArgb(232, 234, 238), 110f))
                using (var edge = new Pen(HousingEdge, Math.Max(1f, 1.1f * s)))
                {
                    g.FillPath(shell, outer);
                    g.DrawPath(edge, outer);
                }

                // Inner bezel split: top perforated speaker grille + bottom obsidian dial
                var inner = RectangleF.Inflate(bounds, -bezel, -bezel);
                float innerRad = Math.Max(4f, radius - bezel);
                float seamGap = 3.5f * s;
                float grilleH = inner.Height * 0.575f;
                var grilleRect = new RectangleF(inner.X, inner.Y, inner.Width, grilleH);
                var dialRect = new RectangleF(inner.X, grilleRect.Bottom + seamGap, inner.Width, Math.Max(10f, inner.Bottom - (grilleRect.Bottom + seamGap)));

                // === TOP: Perforated white speaker grille + recessed woofer cone ===
                using (var gp = TopRoundedRect(grilleRect, innerRad, 5f * s))
                {
                    var state = g.Save();
                    g.SetClip(gp, CombineMode.Intersect);

                    using (var gbg = new LinearGradientBrush(grilleRect, Color.FromArgb(246, 247, 249), Color.FromArgb(228, 230, 235), 90f))
                        g.FillRectangle(gbg, grilleRect);

                    // Subtle recessed circular woofer cone behind the grille mesh
                    float coneD = Math.Min(grilleRect.Width, grilleRect.Height) * 0.88f;
                    var coneRect = new RectangleF(
                        grilleRect.X + (grilleRect.Width - coneD) * 0.5f,
                        grilleRect.Y + (grilleRect.Height - coneD) * 0.52f, coneD, coneD);
                    using (var cp = new GraphicsPath())
                    {
                        cp.AddEllipse(coneRect);
                        using (var pgb = new PathGradientBrush(cp))
                        {
                            pgb.CenterColor = Color.FromArgb(95, 118, 122, 130);
                            pgb.SurroundColors = new[] { Color.FromArgb(0, 118, 122, 130) };
                            g.FillPath(pgb, cp);
                        }
                    }

                    // Faintly tint live album art into the circular speaker cone (keeps 1:1 silhouette!)
                    if (artwork != null)
                    {
                        using (var cp = new GraphicsPath())
                        {
                            cp.AddEllipse(coneRect);
                            var cs = g.Save();
                            g.SetClip(cp, CombineMode.Intersect);
                            using (var ia = new ImageAttributes())
                            {
                                var cm = new ColorMatrix();
                                cm.Matrix33 = 0.10f;
                                ia.SetColorMatrix(cm);
                                float ratio = Math.Max(coneRect.Width / artwork.Width, coneRect.Height / artwork.Height);
                                float aw = artwork.Width * ratio, ah = artwork.Height * ratio;
                                g.DrawImage(artwork,
                                    Rectangle.Round(new RectangleF(coneRect.X + (coneRect.Width - aw) * 0.5f, coneRect.Y + (coneRect.Height - ah) * 0.5f, aw, ah)),
                                    0, 0, artwork.Width, artwork.Height, GraphicsUnit.Pixel, ia);
                            }
                            g.Restore(cs);
                        }
                    }

                    // Crisp matrix of square speaker grille perforations
                    float pitch = Math.Max(5f, 8.2f * s);
                    float hole = pitch * 0.64f;
                    float offX = (pitch - hole) * 0.5f;
                    float cx = grilleRect.X + grilleRect.Width * 0.5f;
                    float cy = grilleRect.Y + grilleRect.Height * 0.52f;
                    float maxR = coneD * 0.52f;
                    using (var hBrush = new SolidBrush(GrilleHole))
                    using (var hLight = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
                    {
                        for (float y = grilleRect.Y + 3f * s; y < grilleRect.Bottom - 2f * s; y += pitch)
                        {
                            for (float x = grilleRect.X + 3f * s; x < grilleRect.Right - 2f * s; x += pitch)
                            {
                                float dx = (x + pitch * 0.5f) - cx;
                                float dy = (y + pitch * 0.5f) - cy;
                                float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                                // Slightly darker inside the recessed speaker cone
                                int alpha = dist < maxR ? (int)(168 + 62 * (1f - dist / maxR)) : 128;
                                hBrush.Color = Color.FromArgb(alpha, 166, 170, 178);
                                g.FillRectangle(hLight, x + offX, y + offX + 0.8f * s, hole, hole);
                                g.FillRectangle(hBrush, x + offX, y + offX, hole, hole);
                            }
                        }
                    }

                    // Crisp subtle top inner shadow inside housing bevel
                    using (var rim = new Pen(Color.FromArgb(50, 0, 0, 0), Math.Max(1f, 1.2f * s)))
                        g.DrawPath(rim, gp);

                    g.Restore(state);
                }

                // === BOTTOM: Glossy black FM/AM analog radio dial window ===
                using (var dp = BottomRoundedRect(dialRect, 4.5f * s, innerRad))
                {
                    var state = g.Save();
                    g.SetClip(dp, CombineMode.Intersect);

                    using (var dbg = new LinearGradientBrush(dialRect, DialTop, DialBot, 90f))
                    {
                        dbg.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, 0.32f, 0.52f, 0.86f, 1f },
                            Colors = new[] {
                                Color.FromArgb(46, 48, 52),
                                Color.FromArgb(20, 21, 24),
                                Color.FromArgb(14, 15, 17),
                                Color.FromArgb(18, 19, 22),
                                Color.FromArgb(32, 33, 36)
                            }
                        };
                        g.FillRectangle(dbg, dialRect);
                    }

                    // Subtle horizontal divider groove between FM and AM rows
                    float midY = dialRect.Y + dialRect.Height * 0.5f;
                    using (var grooveDark = new Pen(Color.FromArgb(150, 0, 0, 0), Math.Max(1f, 1.2f * s)))
                    using (var grooveLight = new Pen(Color.FromArgb(32, 255, 255, 255), Math.Max(1f, 0.9f * s)))
                    {
                        g.DrawLine(grooveDark, dialRect.X + 8f * s, midY, dialRect.Right - 8f * s, midY);
                        g.DrawLine(grooveLight, dialRect.X + 8f * s, midY + 1f * s, dialRect.Right - 8f * s, midY + 1f * s);
                    }

                    // FM & AM labels + exact numeric frequency scales from Image 2
                    float labelX = dialRect.X + 12f * s;
                    float fmH = dialRect.Height * 0.5f;
                    var fmRow = new RectangleF(labelX, dialRect.Y + 4f * s, dialRect.Width - 24f * s, fmH - 6f * s);
                    var amRow = new RectangleF(labelX, midY + 2f * s, dialRect.Width - 24f * s, fmH - 6f * s);
                    using (var fLabel = ThemePalette.MakeFont(ThemePalette.UiFamily, 9.6f * s, false))
                    using (var fNum = ThemePalette.MakeFont(ThemePalette.UiFamily, 10.2f * s, false))
                    using (var mBr = new SolidBrush(DialMuted))
                    using (var iBr = new SolidBrush(DialInk))
                    using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
                    using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.DrawString("FM", fLabel, mBr, fmRow, sfL);
                        g.DrawString("AM", fLabel, mBr, amRow, sfL);

                        string[] fm = { "80", "86", "96", "102", "108" };
                        float[] fmPos = { 0.25f, 0.37f, 0.55f, 0.72f, 0.88f };
                        for (int i = 0; i < fm.Length; i++)
                            g.DrawString(fm[i], fNum, iBr, new RectangleF(dialRect.X + dialRect.Width * fmPos[i] - 18f * s, fmRow.Y, 36f * s, fmRow.Height), sfC);

                        string[] am = { "53", "58", "100", "130", "170" };
                        float[] amPos = { 0.20f, 0.39f, 0.54f, 0.71f, 0.88f };
                        for (int i = 0; i < am.Length; i++)
                            g.DrawString(am[i], fNum, iBr, new RectangleF(dialRect.X + dialRect.Width * amPos[i] - 18f * s, amRow.Y, 36f * s, amRow.Height), sfC);
                    }

                    // Needle & hover scrim are painted dynamically in DrawBody above
                    g.Restore(state);
                }
            }
            finally { g.SmoothingMode = oldMode; }
        }

        private static GraphicsPath TopRoundedRect(RectangleF r, float topR, float botR)
        {
            float td = Math.Min(topR * 2f, Math.Min(r.Width, r.Height));
            float bd = Math.Min(botR * 2f, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, td, td, 180, 90);
            p.AddArc(r.Right - td, r.Y, td, td, 270, 90);
            p.AddArc(r.Right - bd, r.Bottom - bd, bd, bd, 0, 90);
            p.AddArc(r.X, r.Bottom - bd, bd, bd, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static GraphicsPath BottomRoundedRect(RectangleF r, float topR, float botR)
        {
            return TopRoundedRect(r, topR, botR);
        }

        internal static RectangleF DialRect(RectangleF bounds, float s)
        {
            float bezel = 6f * s;
            var inner = RectangleF.Inflate(bounds, -bezel, -bezel);
            float seamGap = 3.5f * s;
            float grilleH = inner.Height * 0.575f;
            return new RectangleF(inner.X, inner.Y + grilleH + seamGap, inner.Width, Math.Max(10f, inner.Height - grilleH - seamGap));
        }
    }
}
