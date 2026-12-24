using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LyricsMeter
{
    /// <summary>
    /// Y2K Cyberpunk Edgerunners / Brutalist acid-violet Compact Disc sleeve card
    /// for the Cyber theme (preset 5). Inspired by the TEAR GAS / 303 reference:
    /// asymmetric notched lavender jewel-case sleeve, ribbed spine grip, giant
    /// spinning obsidian-violet CD, peeking white technical spec-tab with
    /// grommet hole, neon-violet bloom, translucent wireframe HUD overlays,
    /// brutalist micro-metadata, and crisp italic display chrome typography.
    /// </summary>
    internal static class CyberDiscCard
    {
        internal static readonly Color SleeveTop = Color.FromArgb(182, 160, 246);
        internal static readonly Color SleeveBot = Color.FromArgb(128, 102, 224);
        internal static readonly Color NeonViolet = Color.FromArgb(156, 118, 255);
        internal static readonly Color DiscDark = Color.FromArgb(10, 8, 18);
        internal static readonly Color DiscGlow = Color.FromArgb(164, 134, 255);
        internal static readonly Color HudDark = Color.FromArgb(204, 14, 10, 28);
        internal static readonly Color HudWire = Color.FromArgb(176, 168, 136, 255);
        internal static readonly Color SpecWhite = Color.FromArgb(240, 238, 248);

        private static Bitmap _staticBack;
        private static Bitmap _staticSleeve;
        private static int _cacheW, _cacheH;
        private static float _cacheScale;

        internal static void ReleaseCache()
        {
            if (_staticBack != null) { _staticBack.Dispose(); _staticBack = null; }
            if (_staticSleeve != null) { _staticSleeve.Dispose(); _staticSleeve = null; }
            _cacheW = _cacheH = 0;
        }

        private static void EnsureStaticLayers(Size canvas, float s)
        {
            if (_staticBack != null && _staticSleeve != null && _cacheW == canvas.Width && _cacheH == canvas.Height && Math.Abs(_cacheScale - s) < 0.01f)
                return;
            ReleaseCache();
            int W = Math.Max(1, canvas.Width), H = Math.Max(1, canvas.Height);
            var sleeve = new RectangleF(14f * s, 14f * s, W * 0.56f, H - 30f * s);
            float discD = Math.Min(H - 36f * s, W * 0.62f);
            var discRect = new RectangleF(W - discD - 24f * s, (H - discD) * 0.5f - 2f * s, discD, discD);
            var topTag = new RectangleF(sleeve.Right - 40f * s, 14f * s, W - sleeve.Right + 26f * s, 56f * s);
            var botTag = new RectangleF(sleeve.Right - 46f * s, H - 48f * s, W - sleeve.Right + 32f * s, 32f * s);

            var backBmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(backBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                // Aura + grommet spec tab + 303 surround strip
                using (var aura = new GraphicsPath())
                {
                    aura.AddEllipse(discRect.X - 18f * s, discRect.Y - 14f * s, discRect.Width + 36f * s, discRect.Height + 28f * s);
                    using (var pgb = new PathGradientBrush(aura))
                    {
                        pgb.CenterColor = Color.FromArgb(110, NeonViolet);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(pgb, aura);
                    }
                }
                for (int gi = 3; gi >= 1; gi--)
                {
                    float padG = gi * 3.0f * s;
                    using (var sa = LiquidGlass.RoundedRect(RectangleF.Inflate(sleeve, padG, padG), (10f + gi * 3f) * s))
                    using (var sp = new Pen(Color.FromArgb(gi == 1 ? 30 : gi == 2 ? 18 : 9, NeonViolet), padG * 1.4f))
                        g.DrawPath(sp, sa);
                }
                using (var tp = LiquidGlass.RoundedRect(topTag, 4f * s))
                using (var tFill = new LinearGradientBrush(topTag, SpecWhite, Color.FromArgb(204, 198, 224), 90f))
                using (var tRim = new Pen(Color.FromArgb(180, Color.White), Math.Max(1f, s)))
                { g.FillPath(tFill, tp); g.DrawPath(tRim, tp); }
                float holeD = 20f * s;
                var hole = new RectangleF(topTag.Right - holeD - 10f * s, topTag.Y + 12f * s, holeD, holeD);
                using (var hb = new SolidBrush(Color.FromArgb(18, 14, 28)))
                using (var hr = new Pen(Color.FromArgb(220, 128, 108, 210), 2.5f * s))
                { g.FillEllipse(hb, hole); g.DrawEllipse(hr, hole); }
                using (var mf = ThemePalette.MakeFont(ThemePalette.TechFamily, 7.5f * s, true))
                using (var mb = new SolidBrush(Color.FromArgb(170, 56, 48, 84)))
                    g.DrawString("AUDIO // 303", mf, mb, topTag.X + 46f * s, topTag.Y + 10f * s);
                using (var mf2 = ThemePalette.MakeFont(ThemePalette.TechFamily, 6.2f * s, false))
                using (var mb2 = new SolidBrush(Color.FromArgb(150, 74, 64, 104)))
                    g.DrawString("SYS.REV 2026", mf2, mb2, topTag.X + 46f * s, topTag.Y + 24f * s);
                using (var bp = CutCornerRect(botTag, 8f * s))
                using (var bFill = new LinearGradientBrush(botTag, Color.FromArgb(236, 232, 248), Color.FromArgb(188, 178, 224), 90f))
                using (var bRim = new Pen(Color.FromArgb(180, Color.White), Math.Max(1f, s)))
                { g.FillPath(bFill, bp); g.DrawPath(bRim, bp); }
                using (var f303 = ThemePalette.MakeFont(ThemePalette.TechFamily, 14f * s, true, true))
                using (var b303 = new SolidBrush(Color.FromArgb(220, 54, 42, 92)))
                    g.DrawString("303", f303, b303, botTag.X + 12f * s, botTag.Y + 5f * s);
                using (var fMicro = ThemePalette.MakeFont(ThemePalette.TechFamily, 6.5f * s, true))
                using (var bMicro = new SolidBrush(Color.FromArgb(190, 62, 50, 104)))
                    g.DrawString("CE   COMPACT DISC   SURROUND", fMicro, bMicro, botTag.X + 54f * s, botTag.Y + 12f * s);
            }

            var sleeveBmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(sleeveBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                using (var sp = SleeveCutawayPath(sleeve, s))
                {
                    var state = g.Save();
                    g.SetClip(sp, CombineMode.Intersect);
                    using (var sFill = new LinearGradientBrush(sleeve, SleeveTop, SleeveBot, 132f))
                        g.FillPath(sFill, sp);
                    float ribW = 20f * s;
                    using (var ribBg = new SolidBrush(Color.FromArgb(34, 40, 22, 84)))
                        g.FillRectangle(ribBg, sleeve.X + 4f * s, sleeve.Y, ribW, sleeve.Height);
                    using (var ribDark = new Pen(Color.FromArgb(72, 42, 24, 92), Math.Max(1f, 1.1f * s)))
                    using (var ribLight = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(0.8f, 0.85f * s)))
                        for (float rx = sleeve.X + 6f * s; rx < sleeve.X + ribW + 2f * s; rx += 4f * s)
                        {
                            g.DrawLine(ribDark, rx, sleeve.Y + 4f * s, rx, sleeve.Bottom - 4f * s);
                            g.DrawLine(ribLight, rx + 1.2f * s, sleeve.Y + 4f * s, rx + 1.2f * s, sleeve.Bottom - 4f * s);
                        }
                    using (var sheen = new LinearGradientBrush(
                        new RectangleF(sleeve.X, sleeve.Y, sleeve.Width, sleeve.Height * 0.42f),
                        Color.FromArgb(76, 255, 255, 255), Color.Transparent, 96f))
                        g.FillRectangle(sheen, sleeve.X, sleeve.Y, sleeve.Width, sleeve.Height * 0.42f);
                    using (var stf = ThemePalette.MakeFont(ThemePalette.TechFamily, 7.2f * s, true))
                    using (var stb = new SolidBrush(Color.FromArgb(195, 30, 18, 66)))
                    {
                        g.DrawString("303 // DIGITAL AUDIO", stf, stb, sleeve.X + 32f * s, sleeve.Y + 12f * s);
                        g.DrawString("COMPACT DISC", stf, stb, sleeve.X + 32f * s, sleeve.Bottom - 26f * s);
                    }
                    float bcX = sleeve.X + 32f * s, bcY = sleeve.Bottom - 44f * s;
                    int[] bars = { 2, 1, 3, 1, 1, 2, 1, 3, 2, 1, 1, 2 };
                    using (var bb = new SolidBrush(Color.FromArgb(165, 30, 18, 66)))
                        foreach (int bw in bars) { g.FillRectangle(bb, bcX, bcY, bw * 1.1f * s, 12f * s); bcX += (bw + 1.3f) * 1.1f * s; }
                    g.Restore(state);
                    using (var rim = new Pen(Color.FromArgb(228, 224, 212, 255), Math.Max(1.2f, 1.5f * s)))
                        g.DrawPath(rim, sp);
                }
            }

            _staticBack = backBmp;
            _staticSleeve = sleeveBmp;
            _cacheW = W;
            _cacheH = H;
            _cacheScale = s;
        }

        internal static void DrawCard(Graphics g, Size canvas, Bitmap artwork, string title, string artist, string lyric, float progress, float discAngle, float s)
        {
            float W = canvas.Width, H = canvas.Height;
            EnsureStaticLayers(canvas, s);
            SmoothingMode oldMode = g.SmoothingMode;
            InterpolationMode oldInterp = g.InterpolationMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            try
            {
                var sleeve = new RectangleF(14f * s, 14f * s, W * 0.56f, H - 30f * s);
                float discD = Math.Min(H - 36f * s, W * 0.62f);
                var discRect = new RectangleF(W - discD - 24f * s, (H - discD) * 0.5f - 2f * s, discD, discD);

                // Cached aura + white spec tags
                g.DrawImageUnscaled(_staticBack, 0, 0);

                // Giant spinning metallic obsidian-violet Compact Disc
                DrawSpinningCd(g, discRect, artwork, discAngle, s);

                // Cached asymmetric acid-lavender sleeve + ribbed spine + barcode
                g.DrawImageUnscaled(_staticSleeve, 0, 0);

                // === 6. Left translucent dark wireframe artwork HUD window ===
                var artHud = new RectangleF(sleeve.X + 26f * s, sleeve.Y + 34f * s, 80f * s, 80f * s);
                DrawHudPanel(g, artHud, 6f * s, s, true);
                if (artwork != null)
                {
                    var artInner = RectangleF.Inflate(artHud, -4f * s, -4f * s);
                    var st = g.Save();
                    using (var clip = LiquidGlass.RoundedRect(artInner, 4f * s))
                    {
                        g.SetClip(clip);
                        float ratio = Math.Max(artInner.Width / artwork.Width, artInner.Height / artwork.Height);
                        float aw = artwork.Width * ratio, ah = artwork.Height * ratio;
                        g.DrawImage(artwork, artInner.X + (artInner.Width - aw) * 0.5f, artInner.Y + (artInner.Height - ah) * 0.5f, aw, ah);
                        // Subtle violet duotone glaze tying cover into Edgerunners aesthetic
                        using (var glaze = new SolidBrush(Color.FromArgb(52, 86, 48, 178)))
                            g.FillRectangle(glaze, artInner);
                    }
                    g.Restore(st);
                }

                // === 7. Bottom-right dark glass HUD plate (clears art HUD + exposes 303 spec badge below) ===
                var hud = new RectangleF(sleeve.X + 114f * s, H - 118f * s, W - sleeve.X - 128f * s, 70f * s);
                DrawHudPanel(g, hud, 8f * s, s, false);

                // Tiny lyric strip HUD badge top-right (clears grommet punch hole, art HUD & top-left dots)
                if (!string.IsNullOrWhiteSpace(lyric))
                {
                    var lyrBox = new RectangleF(hud.X, 56f * s, hud.Width - 34f * s, 36f * s);
                    DrawHudPanel(g, lyrBox, 6f * s, s, false);
                }

                // Subtle scanline hairline above progress track
                using (var ch = new Pen(Color.FromArgb(48, 204, 186, 255), 0.9f * s))
                    g.DrawLine(ch, hud.X + 8f * s, hud.Bottom - 23f * s, hud.Right - 8f * s, hud.Bottom - 23f * s);
            }
            finally
            {
                g.SmoothingMode = oldMode;
                g.InterpolationMode = oldInterp;
            }
        }

        private static void DrawSpinningCd(Graphics g, RectangleF rect, Bitmap artwork, float angleDeg, float s)
        {
            float d = Math.Min(rect.Width, rect.Height);
            float cx = rect.X + rect.Width * 0.5f, cy = rect.Y + rect.Height * 0.5f;
            float innerD = d * 0.30f;

            var saved = g.Save();
            using (var outer = new GraphicsPath())
            {
                outer.AddEllipse(rect);
                g.SetClip(outer, CombineMode.Intersect);

                // Deep metallic obsidian base
                using (var db = new LinearGradientBrush(rect, Color.FromArgb(32, 24, 60), DiscDark, 135f))
                    g.FillRectangle(db, rect);

                var rot = g.Save();
                g.TranslateTransform(cx, cy);
                g.RotateTransform(angleDeg);

                // Faint spinning cover reflection on disc face
                if (artwork != null)
                {
                    using (var ia = new ImageAttributes())
                    {
                        var cm = new ColorMatrix();
                        cm.Matrix33 = 0.24f;
                        ia.SetColorMatrix(cm);
                        g.DrawImage(artwork, Rectangle.Round(new RectangleF(-d * 0.5f, -d * 0.5f, d, d)),
                            0, 0, artwork.Width, artwork.Height, GraphicsUnit.Pixel, ia);
                    }
                }

                // Classic iridescent violet CD light wedges
                using (var cone = new GraphicsPath())
                {
                    cone.AddPie(-d * 0.5f, -d * 0.5f, d, d, -55f, 44f);
                    cone.AddPie(-d * 0.5f, -d * 0.5f, d, d, 125f, 44f);
                    using (var cb = new SolidBrush(Color.FromArgb(72, 168, 134, 255)))
                        g.FillPath(cb, cone);
                }
                using (var cone2 = new GraphicsPath())
                {
                    cone2.AddPie(-d * 0.5f, -d * 0.5f, d, d, -42f, 18f);
                    cone2.AddPie(-d * 0.5f, -d * 0.5f, d, d, 138f, 18f);
                    using (var cb = new SolidBrush(Color.FromArgb(95, 232, 224, 255)))
                        g.FillPath(cb, cone2);
                }
                g.Restore(rot);

                // Concentric data track rings
                using (var ring = new Pen(Color.FromArgb(46, 200, 178, 255), 0.9f * s))
                    for (float r = innerD * 0.65f; r < d * 0.48f; r += 6f * s)
                        g.DrawEllipse(ring, cx - r, cy - r, r * 2f, r * 2f);
            }
            g.Restore(saved);

            // Outer metallic purple rim
            using (var rim = new Pen(Color.FromArgb(228, DiscGlow), Math.Max(1.8f, 3.2f * s)))
                g.DrawEllipse(rim, rect);

            // Translucent polycarbonate center hub
            var hub = new RectangleF(cx - innerD * 0.5f, cy - innerD * 0.5f, innerD, innerD);
            using (var hf = new SolidBrush(Color.FromArgb(148, 138, 108, 224)))
            using (var hr = new Pen(Color.FromArgb(220, 232, 224, 255), 1.6f * s))
            { g.FillEllipse(hf, hub); g.DrawEllipse(hr, hub); }
            float holeD = innerD * 0.44f;
            using (var hole = new SolidBrush(Color.FromArgb(230, 8, 6, 16)))
            using (var hrim = new Pen(Color.FromArgb(200, 180, 152, 255), 1.2f * s))
            { g.FillEllipse(hole, cx - holeD * 0.5f, cy - holeD * 0.5f, holeD, holeD); g.DrawEllipse(hrim, cx - holeD * 0.5f, cy - holeD * 0.5f, holeD, holeD); }
        }

        private static void DrawHudPanel(Graphics g, RectangleF r, float rad, float s, bool showDots)
        {
            using (var p = LiquidGlass.RoundedRect(r, rad))
            using (var fill = new LinearGradientBrush(r, Color.FromArgb(206, 22, 16, 42), Color.FromArgb(226, 10, 8, 20), 120f))
            using (var wire = new Pen(HudWire, Math.Max(1f, 1.2f * s)))
            {
                g.FillPath(fill, p);
                g.DrawPath(wire, p);
            }
            if (showDots)
            {
                float d = 3.2f * s;
                using (var db = new SolidBrush(Color.FromArgb(210, 224, 214, 255)))
                    for (int i = 0; i < 3; i++)
                        g.FillEllipse(db, r.X - 6.5f * s, r.Y + 8f * s + i * 6f * s, d, d);
            }
            else
            {
                float d = 3f * s;
                using (var db = new SolidBrush(Color.FromArgb(210, 224, 214, 255)))
                    for (int i = 0; i < 3; i++)
                        g.FillEllipse(db, r.X + 7f * s + i * 5.5f * s, r.Y + 6f * s, d, d);
            }
        }

        private static GraphicsPath SleeveCutawayPath(RectangleF r, float s)
        {
            float rad = 10f * s;
            float notch = 26f * s;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, rad * 2f, rad * 2f, 180, 90);
            p.AddLine(r.X + rad, r.Y, r.Right - 14f * s, r.Y);
            // Brutalist cutaway curve/chamfer exposing the giant CD
            p.AddLine(r.Right - 14f * s, r.Y, r.Right - 4f * s, r.Y + 26f * s);
            p.AddLine(r.Right - 4f * s, r.Y + 26f * s, r.Right - notch * 1.4f, r.Y + 46f * s);
            p.AddLine(r.Right - notch * 1.4f, r.Y + 46f * s, r.Right - notch * 1.85f, r.Y + r.Height * 0.62f);
            p.AddLine(r.Right - notch * 1.85f, r.Y + r.Height * 0.62f, r.Right - 22f * s, r.Bottom - 22f * s);
            p.AddLine(r.Right - 22f * s, r.Bottom - 22f * s, r.Right - 36f * s, r.Bottom);
            p.AddLine(r.Right - 36f * s, r.Bottom, r.X + rad, r.Bottom);
            p.AddArc(r.X, r.Bottom - rad * 2f, rad * 2f, rad * 2f, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static GraphicsPath CutCornerRect(RectangleF r, float cut)
        {
            var p = new GraphicsPath();
            p.AddLine(r.X + cut, r.Y, r.Right, r.Y);
            p.AddLine(r.Right, r.Y, r.Right, r.Bottom);
            p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            p.AddLine(r.X, r.Bottom, r.X, r.Y + cut);
            p.CloseFigure();
            return p;
        }
    }
}
