using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LyricsMeter
{
    /// <summary>
    /// Procedural Apple-inspired Liquid Glass renderer. Layers a weighted deep
    /// translucent body, a curved upper-left meniscus dome highlight, fine grain,
    /// bottom refraction trough, and a prismatic specular bevel rim.
    /// </summary>
    internal static class LiquidGlass
    {
        private const int GrainSize = 96;
        private static Bitmap _darkGrainTile;
        private static Bitmap _lightGrainTile;
        private static TextureBrush _darkGrain;
        private static TextureBrush _lightGrain;

        internal static void DrawCard(Graphics g, RectangleF bounds, float radius, ThemePalette theme)
        {
            if (bounds.Width < 2f || bounds.Height < 2f) return;
            DrawGlassBody(g, bounds, radius, theme.CardTop, theme.CardDeep, theme.Down, theme.Up,
                theme.Light, theme.Material == PopupMaterial.Glass ? 1f : 0.45f, 1f);
        }

        /// <summary>
        /// Draws a weighted, curved optical Liquid Glass capsule/panel used across
        /// SettingsPopup controls, dropdowns, and glass cards.
        /// </summary>
        internal static void DrawGlassBody(Graphics g, RectangleF bounds, float radius,
            Color topTint, Color bottomTint, Color accentLeft, Color accentRight,
            bool light, float strength, float scale)
        {
            if (bounds.Width < 2f || bounds.Height < 2f) return;
            EnsureGrain();
            float s = Math.Max(1f, scale);

            using (GraphicsPath path = RoundedRect(bounds, radius))
            {
                // 1. Subtle deep base body with diagonal weight gradient
                using (var body = new LinearGradientBrush(bounds, topTint, bottomTint, 125f))
                    g.FillPath(body, path);

                var state = g.Save();
                g.SetClip(path, CombineMode.Intersect);

                // 2. Soft internal caustic color bounce from opposing edges
                using (var leftCaustic = new GraphicsPath())
                {
                    float rw = bounds.Width * 0.92f;
                    float rh = bounds.Height * 1.15f;
                    leftCaustic.AddEllipse(bounds.X - rw * 0.34f, bounds.Y - rh * 0.42f, rw, rh);
                    using (var pgb = new PathGradientBrush(leftCaustic))
                    {
                        pgb.CenterColor = Color.FromArgb((int)(Math.Min(255, (light ? 30 : 44) * strength)), accentLeft);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(pgb, leftCaustic);
                    }
                }
                using (var rightCaustic = new GraphicsPath())
                {
                    float rw = bounds.Width * 0.88f;
                    float rh = bounds.Height * 1.1f;
                    rightCaustic.AddEllipse(bounds.Right - rw * 0.62f, bounds.Bottom - rh * 0.56f, rw, rh);
                    using (var pgb = new PathGradientBrush(rightCaustic))
                    {
                        pgb.CenterColor = Color.FromArgb((int)(Math.Min(255, (light ? 22 : 34) * strength)), accentRight);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(pgb, rightCaustic);
                    }
                }

                // 3. Curved optical meniscus dome (soft feathered glass curvature)
                float domeH = Math.Max(6f, bounds.Height * 0.72f);
                var domeRect = new RectangleF(bounds.X, bounds.Y, bounds.Width, domeH);
                using (var dome = new GraphicsPath())
                {
                    dome.AddEllipse(bounds.X - bounds.Width * 0.22f, bounds.Y - domeH * 0.48f,
                        bounds.Width * 1.44f, domeH * 1.08f);
                    using (var domeBrush = new LinearGradientBrush(domeRect,
                        Color.FromArgb((int)(Math.Min(255, (light ? 84 : 52) * strength)), 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255), 94f))
                    {
                        ColorBlend db = new ColorBlend(3);
                        db.Colors = new[] {
                            Color.FromArgb((int)(Math.Min(255, (light ? 84 : 50) * strength)), 255, 255, 255),
                            Color.FromArgb((int)(Math.Min(255, (light ? 26 : 16) * strength)), 228, 240, 255),
                            Color.FromArgb(0, 255, 255, 255)
                        };
                        db.Positions = new[] { 0f, 0.48f, 1f };
                        domeBrush.InterpolationColors = db;
                        g.FillPath(domeBrush, dome);
                    }
                }

                // 4. Weighted bottom optical trough (gives glass real thickness/mass)
                float troughH = Math.Max(3f, bounds.Height * 0.42f);
                var lowBand = new RectangleF(bounds.X, bounds.Bottom - troughH, bounds.Width, troughH);
                using (var trough = new LinearGradientBrush(lowBand,
                    Color.FromArgb(0, 0, 0, 0),
                    Color.FromArgb((int)(Math.Min(255, (light ? 24 : 84) * strength)), 4, 4, 12), 90f))
                {
                    g.FillRectangle(trough, lowBand);
                }

                // 5. Crisp micro-grain frosted texture
                TextureBrush grain = light ? _lightGrain : _darkGrain;
                if (grain != null) g.FillRectangle(grain, bounds);

                // 6. Inner chromatic refraction crescent along bottom-right edge
                var innerRect = RectangleF.Inflate(bounds, -1.6f * s, -1.6f * s);
                if (innerRect.Width > 4f && innerRect.Height > 4f)
                {
                    using (var innerPath = RoundedRect(innerRect, Math.Max(1f, radius - 1.6f * s)))
                    using (var innerRim = new LinearGradientBrush(innerRect,
                        Color.FromArgb((int)(Math.Min(255, (light ? 130 : 72) * strength)), 255, 255, 255),
                        Color.FromArgb((int)(Math.Min(255, (light ? 28 : 42) * strength)), accentRight), 135f))
                    using (var innerPen = new Pen(innerRim, Math.Max(0.8f, 0.9f * s)))
                    {
                        ColorBlend cb = new ColorBlend(4);
                        cb.Colors = new[] {
                            Color.FromArgb((int)(Math.Min(255, (light ? 150 : 90) * strength)), 255, 255, 255),
                            Color.FromArgb((int)(Math.Min(255, 20 * strength)), 160, 232, 255),
                            Color.FromArgb((int)(Math.Min(255, 8 * strength)), 204, 178, 255),
                            Color.FromArgb((int)(Math.Min(255, (light ? 40 : 62) * strength)), accentRight)
                        };
                        cb.Positions = new[] { 0f, 0.3f, 0.65f, 1f };
                        innerRim.InterpolationColors = cb;
                        g.DrawPath(innerPen, innerPath);
                    }
                }

                g.Restore(state);

                // 7. Crisp outer specular lens bevel (prismatic top-left → cool cyan → subtle violet → pearl bottom)
                using (var rim = new LinearGradientBrush(bounds, Color.White, accentRight, 132f))
                {
                    ColorBlend rb = new ColorBlend(4);
                    rb.Colors = new[] {
                        Color.FromArgb((int)(Math.Min(255, (light ? 210 : 185) * strength)), 255, 255, 255),
                        Color.FromArgb((int)(Math.Min(255, (light ? 110 : 108) * strength)), 168, 224, 255),
                        Color.FromArgb((int)(Math.Min(255, (light ? 78 : 88) * strength)), 186, 152, 250),
                        Color.FromArgb((int)(Math.Min(255, (light ? 130 : 128) * strength)), 238, 228, 255)
                    };
                    rb.Positions = new[] { 0f, 0.35f, 0.72f, 1f };
                    rim.InterpolationColors = rb;
                    using (var pen = new Pen(rim, Math.Max(1f, 1.25f * s)))
                        g.DrawPath(pen, path);
                }

                // 8. Razor-thin top crest glinting edge
                if (bounds.Width > radius * 2.2f + 4f && bounds.Height > 10f)
                {
                    using (var crest = new LinearGradientBrush(
                        new PointF(bounds.X + radius, bounds.Y),
                        new PointF(bounds.Right - radius, bounds.Y),
                        Color.Transparent, Color.Transparent))
                    {
                        ColorBlend cb = new ColorBlend(3);
                        cb.Colors = new[] {
                            Color.FromArgb(0, 255, 255, 255),
                            Color.FromArgb((int)(Math.Min(255, (light ? 190 : 155) * strength)), 255, 255, 255),
                            Color.FromArgb(0, 255, 255, 255)
                        };
                        cb.Positions = new[] { 0f, 0.42f, 1f };
                        crest.InterpolationColors = cb;
                        using (var cp = new Pen(crest, Math.Max(1f, 1.1f * s)))
                            g.DrawLine(cp, bounds.X + radius, bounds.Y + 0.6f * s, bounds.Right - radius, bounds.Y + 0.6f * s);
                    }
                }
            }
        }

        private static void EnsureGrain()
        {
            if (_darkGrainTile != null) return;
            _darkGrainTile = CreateNoise(12, Color.FromArgb(255, 255, 255));
            _lightGrainTile = CreateNoise(7, Color.FromArgb(0, 0, 0));
            _darkGrain = new TextureBrush(_darkGrainTile, WrapMode.Tile);
            _lightGrain = new TextureBrush(_lightGrainTile, WrapMode.Tile);
        }

        private static Bitmap CreateNoise(int maxAlpha, Color color)
        {
            Bitmap bitmap = new Bitmap(GrainSize, GrainSize, PixelFormat.Format32bppArgb);
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, GrainSize, GrainSize),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int[] pixels = new int[GrainSize * GrainSize];
                Random random = new Random(9173 + maxAlpha);
                for (int i = 0; i < pixels.Length; i++)
                {
                    int alpha = random.Next(0, maxAlpha + 1);
                    pixels[i] = (alpha << 24) | (color.R << 16) | (color.G << 8) | color.B;
                }
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            return bitmap;
        }

        internal static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            float limit = Math.Min(bounds.Width, bounds.Height) / 2f;
            if (radius > limit) radius = limit;
            if (radius < 0.5f) radius = 0.5f;
            float d = radius * 2f;

            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
