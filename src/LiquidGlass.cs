using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LyricsMeter
{
    /// <summary>
    /// Procedural liquid-glass renderer. Everything is drawn into the existing
    /// layered back buffer with a handful of cached gradient brushes, so the
    /// effect stays GPU-light, allocation-light and needs no extra window blur.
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
            EnsureGrain();

            Color top = theme.CardTop;
            Color mid = theme.CardMid;
            Color bottom = theme.CardBottom;
            Color deep = theme.CardDeep;

            using (GraphicsPath path = RoundedRect(bounds, radius))
            {
                ColorBlend blend = new ColorBlend(4);
                blend.Colors = new Color[] { top, mid, bottom, deep };
                blend.Positions = new float[] { 0f, 0.42f, 0.8f, 1f };

                using (LinearGradientBrush fill = new LinearGradientBrush(bounds, top, deep, LinearGradientMode.Vertical))
                {
                    fill.InterpolationColors = blend;
                    fill.WrapMode = WrapMode.TileFlipXY;
                    g.FillPath(fill, path);
                }

                // Accent bloom bleeding in from the top-left gives the surface its "liquid" tint.
                int glowAlpha = theme.Glow.A;
                using (LinearGradientBrush bloom = new LinearGradientBrush(bounds,
                    Color.FromArgb(glowAlpha, theme.Down), Color.FromArgb(0, theme.Up), 42f))
                {
                    g.FillPath(bloom, path);
                }

                GraphicsState state = g.Save();
                g.SetClip(path, CombineMode.Intersect);

                int sheenAlpha = theme.Sheen.A;
                RectangleF topBand = new RectangleF(bounds.X, bounds.Y, bounds.Width, bounds.Height * 0.62f);
                if (topBand.Height >= 1f)
                {
                    using (LinearGradientBrush sheen = new LinearGradientBrush(topBand,
                        Color.FromArgb(sheenAlpha, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(sheen, topBand);
                    }
                }

                RectangleF lowBand = new RectangleF(bounds.X, bounds.Y + bounds.Height * 0.58f,
                    bounds.Width, Math.Max(1f, bounds.Height * 0.42f));
                using (LinearGradientBrush shade = new LinearGradientBrush(lowBand,
                    Color.FromArgb(0, 0, 0, 0), theme.Light ? Color.FromArgb(16, 0, 0, 0) : Color.FromArgb(48, 0, 0, 0),
                    LinearGradientMode.Vertical))
                {
                    g.FillRectangle(shade, lowBand);
                }

                TextureBrush grain = theme.Light ? _lightGrain : _darkGrain;
                if (grain != null) g.FillRectangle(grain, bounds);

                g.Restore(state);

                int rimAlpha = theme.RimTop.A;
                using (LinearGradientBrush rim = new LinearGradientBrush(bounds,
                    Color.FromArgb(rimAlpha, theme.RimTop), theme.RimBottom, LinearGradientMode.Vertical))
                using (Pen pen = new Pen(rim, 1f))
                {
                    g.DrawPath(pen, path);
                }

                if (bounds.Height > 9f)
                {
                    int edgeAlpha = 64;
                    using (Pen edge = new Pen(Color.FromArgb(edgeAlpha, 255, 255, 255), 1f))
                    {
                        g.DrawLine(edge, bounds.X + radius, bounds.Y + 0.6f,
                            bounds.Right - radius, bounds.Y + 0.6f);
                    }
                }
            }
        }

        private static void EnsureGrain()
        {
            if (_darkGrainTile != null) return;
            _darkGrainTile = CreateNoise(14, Color.FromArgb(255, 255, 255));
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
