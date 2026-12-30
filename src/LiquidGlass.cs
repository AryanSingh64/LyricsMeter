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
        private static readonly object LensScratchLock = new object();
        private static byte[] _srcScratch;
        private static byte[] _dstScratch;
        private static Bitmap _softTmp;
        private static Bitmap _softOut;
        private static IntPtr _blurTmpPtr;
        private static IntPtr _blurDstPtr;
        private static int _blurBufBytes;

        internal static void ReleaseScratchBuffers()
        {
            lock (LensScratchLock)
            {
                _srcScratch = null;
                _dstScratch = null;
                if (_softTmp != null) { _softTmp.Dispose(); _softTmp = null; }
                if (_softOut != null) { _softOut.Dispose(); _softOut = null; }
                if (_blurTmpPtr != IntPtr.Zero) { Marshal.FreeHGlobal(_blurTmpPtr); _blurTmpPtr = IntPtr.Zero; }
                if (_blurDstPtr != IntPtr.Zero) { Marshal.FreeHGlobal(_blurDstPtr); _blurDstPtr = IntPtr.Zero; }
                _blurBufBytes = 0;
            }
        }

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
            float st = Math.Max(0f, Math.Min(1.7f, strength));
            bool lens = bounds.Width >= 104f * s && bounds.Height >= 56f * s;

            using (GraphicsPath path = RoundedRect(bounds, radius))
            {
                // 1. Luminous translucent body with diagonal weight gradient
                using (var body = new LinearGradientBrush(bounds, topTint, bottomTint, 118f))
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
                        pgb.CenterColor = Tint(accentLeft, Math.Min(255, (light ? 38 : 58) * st));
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
                        pgb.CenterColor = Tint(accentRight, Math.Min(255, (light ? 30 : 46) * st));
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
                    using (var domeBrush = new LinearGradientBrush(domeRect, Color.White, Color.White, 94f))
                    {
                        ColorBlend db = new ColorBlend(3);
                        db.Colors = new[] {
                            Tint(Color.White, (light ? 104 : 74) * st),
                            Tint(Color.FromArgb(220, 238, 255), (light ? 34 : 24) * st),
                            Color.FromArgb(0, 255, 255, 255)
                        };
                        db.Positions = new[] { 0f, 0.48f, 1f };
                        domeBrush.InterpolationColors = db;
                        g.FillPath(domeBrush, dome);
                    }
                }

                if (lens)
                {
                    // 4. Icy caustic pool and soft chromatic bounce that give the
                    // large Liquid Glass surfaces their iPhone-like sheen.
                    using (var pool = new GraphicsPath())
                    {
                        pool.AddEllipse(bounds.X + bounds.Width * 0.02f, bounds.Y + bounds.Height * 0.01f,
                            bounds.Width * 0.66f, bounds.Height * 0.48f);
                        using (var pgb = new PathGradientBrush(pool))
                        {
                            pgb.CenterColor = Color.FromArgb((int)Math.Min(255, (light ? 54 : 40) * st), 176, 230, 255);
                            pgb.SurroundColors = new[] { Color.Transparent };
                            g.FillPath(pgb, pool);
                        }
                    }
                    using (var prism = new GraphicsPath())
                    {
                        prism.AddEllipse(bounds.Right - bounds.Width * 0.52f, bounds.Bottom - bounds.Height * 0.46f,
                            bounds.Width * 0.64f, bounds.Height * 0.62f);
                        using (var pgb = new PathGradientBrush(prism))
                        {
                            pgb.CenterColor = Color.FromArgb((int)Math.Min(255, 30 * st), 186, 154, 255);
                            pgb.SurroundColors = new[] { Color.Transparent };
                            g.FillPath(pgb, prism);
                        }
                    }

                    // Soft diagonal liquid sheen sweeping across the upper glass.
                    // A radial gradient keeps the ellipse edge fully feathered so
                    // it reads as a refraction band rather than a hard shape.
                    using (var sweep = new GraphicsPath())
                    {
                        sweep.AddEllipse(bounds.X - bounds.Width * 0.14f, bounds.Y - bounds.Height * 0.46f,
                            bounds.Width * 0.48f, bounds.Height * 1.8f);
                        using (var mx = new Matrix())
                        {
                            mx.RotateAt(-24f, new PointF(bounds.X + bounds.Width * 0.18f, bounds.Y + bounds.Height * 0.45f));
                            sweep.Transform(mx);
                        }
                        using (var pgb = new PathGradientBrush(sweep))
                        {
                            pgb.CenterColor = Color.FromArgb((int)Math.Min(255, 42 * st), 255, 255, 255);
                            pgb.SurroundColors = new[] { Color.Transparent };
                            g.FillPath(pgb, sweep);
                        }
                    }
                }

                // 5. Weighted bottom optical trough (gives glass real thickness/mass).
                // Large clear lenses keep only a slim refraction lip so the desktop
                // behind them stays plainly visible through the glass.
                float troughH = Math.Max(3f, bounds.Height * (lens ? 0.34f : 0.42f));
                var lowBand = new RectangleF(bounds.X, bounds.Bottom - troughH, bounds.Width, troughH);
                using (var trough = new LinearGradientBrush(lowBand,
                    Color.FromArgb(0, 0, 0, 0),
                    Color.FromArgb((int)Math.Min(255, (light ? 30 : lens ? 50 : 96) * st), 4, 4, 14), 90f))
                {
                    g.FillRectangle(trough, lowBand);
                }

                // 6. Crisp micro-grain frosted texture
                TextureBrush grain = light ? _lightGrain : _darkGrain;
                if (grain != null && !lens) g.FillRectangle(grain, bounds);

                // 7. Inner chromatic refraction rim along the glass thickness
                float inset = Math.Max(1.8f, 2.1f * s);
                var innerRect = RectangleF.Inflate(bounds, -inset, -inset);
                if (innerRect.Width > 4f && innerRect.Height > 4f)
                {
                    using (var innerPath = RoundedRect(innerRect, Math.Max(1f, radius - inset)))
                    using (var innerRim = new LinearGradientBrush(innerRect, Color.White, accentRight, 135f))
                    using (var innerPen = new Pen(innerRim, Math.Max(1.1f, 1.55f * s)))
                    {
                        ColorBlend cb = new ColorBlend(5);
                        cb.Colors = new[] {
                            Tint(Color.White, 245 * st),
                            Color.FromArgb((int)Math.Min(255, 210 * st), 118, 226, 255),
                            Color.FromArgb((int)Math.Min(255, 138 * st), 214, 178, 255),
                            Color.FromArgb((int)Math.Min(255, 150 * st), 255, 196, 238),
                            Tint(accentRight, 170 * st)
                        };
                        cb.Positions = new[] { 0f, 0.24f, 0.5f, 0.74f, 1f };
                        innerRim.InterpolationColors = cb;
                        g.DrawPath(innerPen, innerPath);
                    }
                }

                if (lens)
                {
                    // 8. Razor-bright liquid crescents hugging the rounded corners.
                    float edge = Math.Max(3f, 3.4f * s);
                    var arcRect = RectangleF.Inflate(bounds, -edge, -edge);
                    if (arcRect.Width > 8f && arcRect.Height > 8f)
                    {
                        float ar = Math.Max(1f, radius - edge);
                        float ad = ar * 2f;
                        using (var arcs = new GraphicsPath())
                        {
                            arcs.AddArc(arcRect.X, arcRect.Y, ad, ad, 182f, 66f);
                            arcs.StartFigure();
                            arcs.AddArc(arcRect.Right - ad, arcRect.Y, ad, ad, 286f, 46f);
                            using (var glow = new Pen(Color.FromArgb((int)Math.Min(255, 34 * st), 188, 236, 255), Math.Max(4.5f, 7.5f * s)))
                            {
                                glow.StartCap = LineCap.Round; glow.EndCap = LineCap.Round;
                                g.DrawPath(glow, arcs);
                            }
                            using (var core = new Pen(Color.FromArgb((int)Math.Min(255, 200 * st), 255, 255, 255), Math.Max(1.4f, 2.2f * s)))
                            {
                                core.StartCap = LineCap.Round; core.EndCap = LineCap.Round;
                                g.DrawPath(core, arcs);
                            }
                        }
                        using (var lowArc = new GraphicsPath())
                        {
                            lowArc.AddArc(arcRect.Right - ad, arcRect.Bottom - ad, ad, ad, 18f, 48f);
                            using (var cool = new Pen(Color.FromArgb((int)Math.Min(255, 126 * st), 198, 236, 255), Math.Max(1.1f, 1.7f * s)))
                            {
                                cool.StartCap = LineCap.Round; cool.EndCap = LineCap.Round;
                                g.DrawPath(cool, lowArc);
                            }
                        }
                    }
                }

                g.Restore(state);

                // 9. Crisp outer specular lens bevel (white → cyan → violet → pink → pearl)
                using (var rim = new LinearGradientBrush(bounds, Color.White, accentRight, 132f))
                {
                    ColorBlend rb = new ColorBlend(5);
                    rb.Colors = new[] {
                        Tint(Color.White, (light ? 245 : 236) * st),
                        Color.FromArgb((int)Math.Min(255, (light ? 205 : 196) * st), 136, 230, 255),
                        Color.FromArgb((int)Math.Min(255, (light ? 160 : 158) * st), 206, 170, 255),
                        Color.FromArgb((int)Math.Min(255, (light ? 150 : 148) * st), 255, 202, 236),
                        Tint(Color.FromArgb(244, 246, 255), (light ? 220 : 212) * st)
                    };
                    rb.Positions = new[] { 0f, 0.26f, 0.5f, 0.76f, 1f };
                    rim.InterpolationColors = rb;
                    using (var pen = new Pen(rim, Math.Max(1.35f, 1.55f * s)))
                        g.DrawPath(pen, path);
                }

                // 10. Razor-thin top crest glinting edge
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
                            Color.FromArgb((int)Math.Min(255, (light ? 230 : 212) * st), 255, 255, 255),
                            Color.FromArgb(0, 255, 255, 255)
                        };
                        cb.Positions = new[] { 0f, 0.42f, 1f };
                        crest.InterpolationColors = cb;
                        using (var cp = new Pen(crest, Math.Max(1.1f, 1.25f * s)))
                            g.DrawLine(cp, bounds.X + radius, bounds.Y + 0.65f * s, bounds.Right - radius, bounds.Y + 0.65f * s);
                    }
                }
            }
        }

        /// <summary>
        /// True optical Apple Liquid Glass renderer (iOS 26 / WWDC 2025 style).
        /// Uses a rounded-rectangle SDF meniscus heightfield, Snell's-law edge
        /// refraction, subtle chromatic dispersion along the curved bevel,
        /// gentle saturation boost, Fresnel specular highlights, and minimal
        /// clarity-preserving softening so background content visibly bends
        /// like a physical lens rather than turning into flat frosted grey.
        /// </summary>
        /// <summary>
        /// Renders a ready-to-blit Liquid Glass lens Bitmap strictly off the UI thread.
        /// Keeps the UI thread completely free of blur/refraction math during hover & scrolling.
        /// </summary>
        internal static Bitmap BakeLiquidGlassLens(Bitmap screenBackdrop, Size targetSize,
            RectangleF bounds, float radius, bool light, float scale)
        {
            if (targetSize.Width < 4 || targetSize.Height < 4) return null;
            var baked = new Bitmap(targetSize.Width, targetSize.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(baked))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawLiquidGlassLens(g, baked, screenBackdrop, bounds, radius, light, scale);
            }
            return baked;
        }

        internal static void DrawLiquidGlassLens(Graphics g, Bitmap target, Bitmap screenBackdrop,
            RectangleF bounds, float radius, bool light, float scale)
        {
            if (target == null || bounds.Width < 4f || bounds.Height < 4f) return;
            float s = Math.Max(0.75f, scale);
            int w = target.Width, h = target.Height;
            float bx = bounds.X, by = bounds.Y, bw = bounds.Width, bh = bounds.Height;
            float r = Math.Max(2f, Math.Min(radius, Math.Min(bw, bh) * 0.5f));
            float halfW = bw * 0.5f, halfH = bh * 0.5f;
            float cx = bx + halfW, cy = by + halfH;
            float bevel = Math.Max(14f, Math.Min(26f * s, Math.Min(halfW, halfH) * 0.56f));
            float refractPx = Math.Max(12f, 28.0f * s);
            float dispPx = Math.Max(1.4f, 3.8f * s);

            // Multi-pass silky Apple Liquid Glass optical blur: blurs away sharp
            // underlying code/text so foreground labels stay breathtakingly clear
            // while preserving vivid colors, luminance gradients, and lens bending.
            Bitmap soft = null;
            bool ownsSoft = false;
            BitmapData softData = null;
            byte[] srcBytes = null;
            int srcStride = 0, srcW = 0, srcH = 0;
            float avgLuma = 0.25f;

            lock (LensScratchLock)
            {
            // Fast native C path: zero managed byte[] copies, zero GDI+ soften bitmaps!
            if (NativeGfx.IsAvailable && screenBackdrop != null && screenBackdrop.Width >= 2 && screenBackdrop.Height >= 2)
            {
                int sw = screenBackdrop.Width, sh = screenBackdrop.Height;
                int needBytes = sw * sh * 4;
                if (_blurBufBytes < needBytes)
                {
                    if (_blurTmpPtr != IntPtr.Zero) Marshal.FreeHGlobal(_blurTmpPtr);
                    if (_blurDstPtr != IntPtr.Zero) Marshal.FreeHGlobal(_blurDstPtr);
                    _blurTmpPtr = Marshal.AllocHGlobal(needBytes);
                    _blurDstPtr = Marshal.AllocHGlobal(needBytes);
                    _blurBufBytes = needBytes;
                }
                int blurRadius = Math.Max(1, Math.Min(4, (int)Math.Round(1.8f * s)));
                BitmapData srcData = screenBackdrop.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    NativeGfx.gfx_box_blur_bgra(srcData.Scan0, sw, sh, srcData.Stride, _blurTmpPtr, _blurDstPtr, sw * 4, blurRadius);
                }
                finally { screenBackdrop.UnlockBits(srcData); }

                if (g != null) g.Flush(FlushIntention.Sync);
                BitmapData ndst = target.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
                try
                {
                    NativeGfx.gfx_render_liquid_glass_lens(
                        ndst.Scan0, w, h, ndst.Stride,
                        _blurDstPtr, sw, sh, sw * 4,
                        bx, by, bw, bh, r, light ? 1 : 0, s);
                }
                finally { target.UnlockBits(ndst); }
                return;
            }
            if (screenBackdrop != null && screenBackdrop.Width >= 2 && screenBackdrop.Height >= 2)
            {
                // Crystal-clear Liquid Glass: very light optical polish (no heavy frosted blur!)
                // so real shapes, album art, and text visibly refract and bend around the curved glass edges.
                int softFactor = Math.Max(2, (int)Math.Round(2.6f * s));
                soft = SoftenBackdropCached(screenBackdrop, softFactor, out ownsSoft);
                srcW = soft.Width; srcH = soft.Height;
                softData = soft.LockBits(new Rectangle(0, 0, srcW, srcH), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                srcStride = softData.Stride;
                int srcLen = srcStride * srcH;
                if (_srcScratch == null || _srcScratch.Length < srcLen) _srcScratch = new byte[srcLen];
                srcBytes = _srcScratch;
                Marshal.Copy(softData.Scan0, srcBytes, 0, srcLen);
                soft.UnlockBits(softData);
                softData = null;

                // Sample average luminance so we add a minimal adaptive dimming
                // glaze only over bright backdrops (Apple Liquid Glass rule).
                long lsum = 0; int ln = 0;
                int stepY = Math.Max(1, srcH / 16), stepX = Math.Max(1, srcW / 16);
                for (int sy = 0; sy < srcH; sy += stepY)
                {
                    int row = sy * srcStride;
                    for (int sx = 0; sx < srcW; sx += stepX)
                    {
                        int idx = row + sx * 4;
                        lsum += (srcBytes[idx + 2] * 21 + srcBytes[idx + 1] * 72 + srcBytes[idx] * 7) / 100;
                        ln++;
                    }
                }
                if (ln > 0) avgLuma = (lsum / (float)ln) / 255f;
            }

            try
            {
                if (srcBytes != null)
                {
                    // Ultra-clear Apple Liquid Glass glaze: transparent over dark apps,
                    // subtle adaptive dimming only over very bright white pages.
                    float tintAlpha = light
                        ? (avgLuma < 0.45f ? 0.28f : 0.16f)
                        : (avgLuma > 0.65f ? 0.34f : avgLuma > 0.42f ? 0.22f : 0.14f);
                    float tr = light ? 250f : 14f;
                    float tg = light ? 252f : 20f;
                    float tb = light ? 255f : 34f;
                    float satBoost = 1.52f;

                    BitmapData dstData = target.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
                    int dstStride = dstData.Stride;
                    int dstLen = dstStride * h;
                    if (_dstScratch == null || _dstScratch.Length < dstLen) _dstScratch = new byte[dstLen];
                    byte[] dstBytes = _dstScratch;
                    Marshal.Copy(dstData.Scan0, dstBytes, 0, dstLen);

                    // Upper-left key light & lower-right secondary bounce
                    float lx = -0.68f, ly = -0.73f;
                    float lx2 = 0.70f, ly2 = 0.71f;

                    int x0 = Math.Max(0, (int)Math.Floor(bx - 1f));
                    int y0 = Math.Max(0, (int)Math.Floor(by - 1f));
                    int x1 = Math.Min(w - 1, (int)Math.Ceiling(bx + bw + 1f));
                    int y1 = Math.Min(h - 1, (int)Math.Ceiling(by + bh + 1f));
                    float invInnerW = 1f / Math.Max(1f, halfW);
                    float invInnerH = 1f / Math.Max(1f, halfH);

                    for (int y = y0; y <= y1; y++)
                    {
                        float py = (y + 0.5f) - cy;
                        float ay = Math.Abs(py);
                        float qy = ay - (halfH - r);
                        float dyy = qy > 0f ? qy : 0f;
                        int dRow = y * dstStride;

                        for (int x = x0; x <= x1; x++)
                        {
                            float px = (x + 0.5f) - cx;
                            float ax = Math.Abs(px);
                            float qx = ax - (halfW - r);
                            float dxx = qx > 0f ? qx : 0f;

                            float outDist = (float)Math.Sqrt(dxx * dxx + dyy * dyy);
                            float inDist = Math.Min(Math.Max(qx, qy), 0f);
                            float sdf = outDist + inDist - r;
                            if (sdf > 1.0f) continue;

                            // Smooth anti-aliased silhouette coverage
                            float cov = sdf <= -0.5f ? 1f : Clamp01(0.5f - sdf / 1.5f);
                            if (cov <= 0.004f) continue;

                            // Outward SDF unit normal (points from center toward glass edge)
                            float gx, gy;
                            if (qx > 0f && qy > 0f)
                            {
                                float inv = outDist > 1e-4f ? 1f / outDist : 0f;
                                gx = (px >= 0f ? dxx : -dxx) * inv;
                                gy = (py >= 0f ? dyy : -dyy) * inv;
                            }
                            else if (qx > qy) { gx = px >= 0f ? 1f : -1f; gy = 0f; }
                            else { gx = 0f; gy = py >= 0f ? 1f : -1f; }

                            // Inward depth & curved meniscus profile (flat crystal center,
                            // steeply curving optical lens along the outer bevel!)
                            float depth = sdf < 0f ? -sdf : 0f;
                            float t = Clamp01(depth / bevel);
                            float invT = 1f - t;
                            // Smooth convex lens slope (peaks cleanly at the outer rim)
                            float curve = invT * invT * (1.2f + 0.8f * invT);
                            // Gentle dome magnification across the center (subtle depth)
                            float magX = (px * invInnerW) * 2.2f * s;
                            float magY = (py * invInnerH) * 2.2f * s;

                            // Snell-style offset pulling pixels across the curved rim
                            float offX = -gx * refractPx * curve - magX;
                            float offY = -gy * refractPx * curve - magY;

                            // Map pixel into backdrop coordinates
                            float baseSX = (x + 0.5f) * (srcW / (float)w) + offX;
                            float baseSY = (y + 0.5f) * (srcH / (float)h) + offY;

                            // Real chromatic dispersion concentrated strictly in the curved rim
                            float dMag = dispPx * invT * invT;
                            float rr, gg, bb;
                            if (dMag > 0.12f)
                            {
                                float tmpG, tmpB;
                                SampleBilinear(srcBytes, srcW, srcH, srcStride, baseSX - gx * dMag, baseSY - gy * dMag, out rr, out tmpG, out tmpB);
                                float tmpR;
                                SampleBilinear(srcBytes, srcW, srcH, srcStride, baseSX, baseSY, out tmpR, out gg, out tmpB);
                                SampleBilinear(srcBytes, srcW, srcH, srcStride, baseSX + gx * dMag, baseSY + gy * dMag, out tmpR, out tmpG, out bb);
                            }
                            else
                            {
                                SampleBilinear(srcBytes, srcW, srcH, srcStride, baseSX, baseSY, out rr, out gg, out bb);
                            }

                            // Apple Liquid Glass vividness boost (keeps underlying colors alive)
                            float lum = rr * 0.2126f + gg * 0.7152f + bb * 0.0722f;
                            rr = lum + (rr - lum) * satBoost;
                            gg = lum + (gg - lum) * satBoost;
                            bb = lum + (bb - lum) * satBoost;

                            // Apply minimal adaptive glass glaze (slightly denser near bottom
                            // for subtle optical mass, crystal-clear in the upper body)
                            float localTint = tintAlpha + (py / Math.Max(1f, bh)) * 0.06f;
                            if (localTint < 0f) localTint = 0f;
                            rr = rr * (1f - localTint) + tr * localTint;
                            gg = gg * (1f - localTint) + tg * localTint;
                            bb = bb * (1f - localTint) + tb * localTint;

                            // Subtle internal liquid sheen (overhead soft dome glaze)
                            float dome = Clamp01(1f - (y - by) / Math.Max(1f, bh * 0.55f));
                            float sheen = dome * dome * (light ? 0.14f : 0.065f);
                            rr += (255f - rr) * sheen;
                            gg += (255f - gg) * sheen;
                            bb += (255f - bb) * sheen;

                            // Tight, glassy Fresnel specular highlights along the curved bevel
                            // (sleek crisp reflection rather than a wide pillow glow).
                            float fresnel = invT * invT * invT * invT;
                            float ndl1 = Math.Max(0f, gx * lx + gy * ly);
                            float ndl2 = Math.Max(0f, gx * lx2 + gy * ly2);
                            float spec = fresnel * (0.08f + 0.56f * ndl1 * ndl1 * ndl1 + 0.28f * ndl2 * ndl2 * ndl2);
                            // Razor-fine bright caustic ring tucked right inside the edge
                            float causticBand = (float)Math.Exp(-Math.Pow((t - 0.08f) / 0.065f, 2.0)) * (0.05f + 0.14f * ndl1);
                            float rimBright = Math.Min(0.88f, spec + causticBand);

                            // Delicate cyan/violet prismatic shimmer strictly inside the outer rim
                            float prism = invT * invT * invT * 0.18f;
                            float pr = 255f - prism * 42f * (gy > 0f ? 0f : 1f);
                            float pg = 255f - prism * 20f;
                            float pb = 255f;

                            rr = rr * (1f - rimBright) + pr * rimBright;
                            gg = gg * (1f - rimBright) + pg * rimBright;
                            bb = bb * (1f - rimBright) + pb * rimBright;

                            // Crisp 1.3px outer specular lip catch
                            if (depth < 1.35f * s)
                            {
                                float lip = (1f - depth / (1.35f * s)) * (0.28f + 0.62f * ndl1 + 0.24f * ndl2);
                                rr += (255f - rr) * lip;
                                gg += (255f - gg) * lip;
                                bb += (255f - bb) * lip;
                            }

                            int ri = (int)Clamp255(rr), gi = (int)Clamp255(gg), bi = (int)Clamp255(bb);
                            int outIdx = dRow + x * 4;
                            // Premultiplied ARGB
                            float a = cov;
                            int ai = (int)Clamp255(a * 255f);
                            dstBytes[outIdx]     = (byte)(bi * a);
                            dstBytes[outIdx + 1] = (byte)(gi * a);
                            dstBytes[outIdx + 2] = (byte)(ri * a);
                            dstBytes[outIdx + 3] = (byte)ai;
                        }
                    }

                    Marshal.Copy(dstBytes, 0, dstData.Scan0, dstLen);
                    target.UnlockBits(dstData);
                    return;
                }
            }
            finally
            {
                if (ownsSoft && soft != null) soft.Dispose();
            }
            }

            // Fallback when no backdrop bitmap is available: render clean translucent
            // Apple Liquid Glass instead of an invisible hollow outline or black box.
            DrawCrystalGlass(g, bounds, radius, Color.FromArgb(182, 232, 255), Color.FromArgb(206, 186, 255), light, scale, false);
        }

        private static Bitmap SoftenBackdropCached(Bitmap src, int factor, out bool ownsBitmap)
        {
            if (factor <= 3)
            {
                int wf = Math.Max(16, (int)Math.Round(src.Width / Math.Max(1.6, factor * 0.72)));
                int hf = Math.Max(12, (int)Math.Round(src.Height / Math.Max(1.6, factor * 0.72)));
                if (_softTmp == null || _softTmp.Width != wf || _softTmp.Height != hf)
                {
                    if (_softTmp != null) _softTmp.Dispose();
                    _softTmp = new Bitmap(wf, hf, PixelFormat.Format32bppArgb);
                }
                if (_softOut == null || _softOut.Width != src.Width || _softOut.Height != src.Height)
                {
                    if (_softOut != null) _softOut.Dispose();
                    _softOut = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
                }
                using (var gt = Graphics.FromImage(_softTmp))
                {
                    gt.CompositingMode = CompositingMode.SourceCopy;
                    gt.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gt.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    gt.DrawImage(src, new Rectangle(0, 0, wf, hf));
                }
                using (var go = Graphics.FromImage(_softOut))
                {
                    go.CompositingMode = CompositingMode.SourceCopy;
                    go.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    go.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    go.DrawImage(_softTmp, new Rectangle(0, 0, src.Width, src.Height));
                }
                ownsBitmap = false;
                return _softOut;
            }
            ownsBitmap = true;
            return SoftenBackdrop(src, factor);
        }

        private static Bitmap SoftenBackdrop(Bitmap src, int factor)
        {
            // Keep clear Liquid Glass genuinely clear when factor <= 3 (single light pass, no muddy frost).
            if (factor <= 3)
            {
                int wf = Math.Max(16, (int)Math.Round(src.Width / Math.Max(1.6, factor * 0.72)));
                int hf = Math.Max(12, (int)Math.Round(src.Height / Math.Max(1.6, factor * 0.72)));
                using (var tmp = new Bitmap(wf, hf, PixelFormat.Format32bppArgb))
                {
                    using (var gt = Graphics.FromImage(tmp))
                    {
                        gt.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        gt.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        gt.DrawImage(src, new Rectangle(0, 0, wf, hf));
                    }
                    var clearOut = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
                    using (var go = Graphics.FromImage(clearOut))
                    {
                        go.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        go.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        go.DrawImage(tmp, new Rectangle(0, 0, src.Width, src.Height));
                    }
                    return clearOut;
                }
            }
            // Two-stage downsample/upsample for heavier frosted modes.
            int f1 = Math.Max(3, (int)Math.Round(factor * 0.55));
            int w1 = Math.Max(12, src.Width / f1);
            int h1 = Math.Max(8, src.Height / f1);
            int w2 = Math.Max(8, src.Width / Math.Max(4, factor));
            int h2 = Math.Max(6, src.Height / Math.Max(4, factor));
            using (var mid = new Bitmap(w1, h1, PixelFormat.Format32bppArgb))
            using (var tiny = new Bitmap(w2, h2, PixelFormat.Format32bppArgb))
            {
                using (var g1 = Graphics.FromImage(mid))
                {
                    g1.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g1.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g1.DrawImage(src, new Rectangle(0, 0, w1, h1));
                }
                using (var g2 = Graphics.FromImage(tiny))
                {
                    g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g2.DrawImage(mid, new Rectangle(0, 0, w2, h2));
                }
                using (var midUp = new Bitmap(w1, h1, PixelFormat.Format32bppArgb))
                {
                    using (var g3 = Graphics.FromImage(midUp))
                    {
                        g3.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g3.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g3.DrawImage(tiny, new Rectangle(0, 0, w1, h1));
                    }
                    var outBmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
                    using (var og = Graphics.FromImage(outBmp))
                    {
                        og.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        og.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        og.DrawImage(midUp, new Rectangle(0, 0, src.Width, src.Height));
                    }
                    return outBmp;
                }
            }
        }

        private static void SampleBilinear(byte[] data, int w, int h, int stride, float fx, float fy, out float r, out float g, out float b)
        {
            if (fx < 0f) fx = 0f; else if (fx > w - 1.001f) fx = w - 1.001f;
            if (fy < 0f) fy = 0f; else if (fy > h - 1.001f) fy = h - 1.001f;
            int x0 = (int)fx, y0 = (int)fy;
            int x1 = x0 + 1 < w ? x0 + 1 : x0;
            int y1 = y0 + 1 < h ? y0 + 1 : y0;
            float tx = fx - x0, ty = fy - y0;
            float w00 = (1f - tx) * (1f - ty);
            float w10 = tx * (1f - ty);
            float w01 = (1f - tx) * ty;
            float w11 = tx * ty;
            int i00 = y0 * stride + x0 * 4;
            int i10 = y0 * stride + x1 * 4;
            int i01 = y1 * stride + x0 * 4;
            int i11 = y1 * stride + x1 * 4;
            b = data[i00] * w00 + data[i10] * w10 + data[i01] * w01 + data[i11] * w11;
            g = data[i00 + 1] * w00 + data[i10 + 1] * w10 + data[i01 + 1] * w01 + data[i11 + 1] * w11;
            r = data[i00 + 2] * w00 + data[i10 + 2] * w10 + data[i01 + 2] * w01 + data[i11 + 2] * w11;
        }

        private static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }
        private static float Clamp255(float v) { return v < 0f ? 0f : (v > 255f ? 255f : v); }

        /// <summary>
        /// Apple HIG-inspired frosted glass surface for floating cards over
        /// busy desktop content. Uses soft translucent gradients, gentle
        /// directional lighting, fine frost grain, and a single delicate
        /// specular rim—never a hollow wireframe or harsh shadow.
        /// </summary>
        internal static void DrawFrostedGlass(Graphics g, RectangleF bounds, float radius,
            Color topTint, Color bottomTint, Color accentLeft, Color accentRight,
            bool light, bool hasBackdrop, float scale)
        {
            if (bounds.Width < 2f || bounds.Height < 2f) return;
            EnsureGrain();
            float s = Math.Max(0.75f, scale);

            // Balanced translucency: lets the blurred backdrop breathe while
            // keeping text contrast rock-solid over bright or busy apps.
            int topAlpha = hasBackdrop ? (light ? 168 : 138) : (light ? 236 : 226);
            int botAlpha = hasBackdrop ? (light ? 182 : 162) : (light ? 244 : 238);
            Color baseTop = light
                ? Color.FromArgb(topAlpha, 244, 247, 252)
                : Color.FromArgb(topAlpha, topTint.R, topTint.G, topTint.B);
            Color baseBot = light
                ? Color.FromArgb(botAlpha, 224, 232, 242)
                : Color.FromArgb(botAlpha, Math.Max(0, bottomTint.R - 10), Math.Max(0, bottomTint.G - 10), Math.Max(0, bottomTint.B - 8));

            using (GraphicsPath path = RoundedRect(bounds, radius))
            {
                // 1. Serene translucent frosted body gradient
                using (var body = new LinearGradientBrush(bounds, baseTop, baseBot, 132f))
                    g.FillPath(body, path);

                var state = g.Save();
                g.SetClip(path, CombineMode.Intersect);

                // 2. Soft diffused lighting from upper-left & subtle cool bounce bottom-right
                using (var keyLight = new GraphicsPath())
                {
                    float rw = bounds.Width * 0.95f, rh = bounds.Height * 1.15f;
                    keyLight.AddEllipse(bounds.X - rw * 0.28f, bounds.Y - rh * 0.45f, rw, rh);
                    using (var pgb = new PathGradientBrush(keyLight))
                    {
                        pgb.CenterColor = Color.FromArgb(light ? 64 : 42, 255, 255, 255);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(pgb, keyLight);
                    }
                }
                using (var coolBounce = new GraphicsPath())
                {
                    float rw = bounds.Width * 0.85f, rh = bounds.Height * 1.1f;
                    coolBounce.AddEllipse(bounds.Right - rw * 0.62f, bounds.Bottom - rh * 0.50f, rw, rh);
                    using (var pgb = new PathGradientBrush(coolBounce))
                    {
                        pgb.CenterColor = Color.FromArgb(light ? 26 : 30, accentRight.R, accentRight.G, accentRight.B);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(pgb, coolBounce);
                    }
                }
                using (var warmMist = new GraphicsPath())
                {
                    float rw = bounds.Width * 0.72f, rh = bounds.Height * 0.9f;
                    warmMist.AddEllipse(bounds.X + bounds.Width * 0.04f, bounds.Y - rh * 0.42f, rw, rh);
                    using (var pgb = new PathGradientBrush(warmMist))
                    {
                        pgb.CenterColor = Color.FromArgb(light ? 24 : 24, accentLeft.R, accentLeft.G, accentLeft.B);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(pgb, warmMist);
                    }
                }

                // 3. Soft upper frosted dome sheen (gentle, no hard seam)
                float domeH = Math.Max(14f, bounds.Height * 0.58f);
                var domeRect = new RectangleF(bounds.X, bounds.Y, bounds.Width, domeH);
                using (var dome = new LinearGradientBrush(domeRect, Color.White, Color.White, 90f))
                {
                    dome.WrapMode = WrapMode.TileFlipXY;
                    dome.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.36f, 0.78f, 1f },
                        Colors = new[] {
                            Color.FromArgb(light ? 64 : 30, 255, 255, 255),
                            Color.FromArgb(light ? 22 : 11, 232, 242, 255),
                            Color.FromArgb(light ? 4 : 2, 232, 242, 255),
                            Color.FromArgb(0, 255, 255, 255)
                        }
                    };
                    g.FillRectangle(dome, domeRect.X, domeRect.Y, domeRect.Width, domeRect.Height - 1f);
                }

                // 4. Subtle bottom depth vignette (grounds controls gently)
                float lowH = Math.Max(10f, bounds.Height * 0.42f);
                var lowRect = new RectangleF(bounds.X, bounds.Bottom - lowH, bounds.Width, lowH);
                using (var low = new LinearGradientBrush(lowRect,
                    Color.FromArgb(0, 6, 10, 18),
                    Color.FromArgb(light ? 16 : 42, 6, 10, 18), 90f))
                {
                    low.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(low, lowRect.X, lowRect.Y + 1f, lowRect.Width, lowRect.Height - 1f);
                }

                // 5. Fine micro-grain frosted texture
                TextureBrush grain = light ? _lightGrain : _darkGrain;
                if (grain != null) g.FillRectangle(grain, bounds);

                // 6. Delicate inner bevel for subtle glass thickness
                float inset = Math.Max(1f, 1.15f * s);
                var innerRect = RectangleF.Inflate(bounds, -inset, -inset);
                if (innerRect.Width > 6f && innerRect.Height > 6f)
                {
                    using (var innerPath = RoundedRect(innerRect, Math.Max(1f, radius - inset)))
                    using (var innerRim = new LinearGradientBrush(innerRect, Color.White, Color.White, 132f))
                    {
                        innerRim.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, 0.35f, 0.7f, 1f },
                            Colors = new[] {
                                Color.FromArgb(light ? 70 : 38, 255, 255, 255),
                                Color.FromArgb(light ? 20 : 10, 255, 255, 255),
                                Color.FromArgb(light ? 14 : 8, 200, 224, 255),
                                Color.FromArgb(light ? 38 : 24, 255, 255, 255)
                            }
                        };
                        using (var ip = new Pen(innerRim, Math.Max(0.85f, 0.9f * s)))
                            g.DrawPath(ip, innerPath);
                    }
                }

                g.Restore(state);

                // 7. Single serene 1px specular glass rim (top-left bright → soft pearl)
                using (var rim = new LinearGradientBrush(bounds, Color.White, accentRight, 135f))
                {
                    rim.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.28f, 0.58f, 0.82f, 1f },
                        Colors = new[] {
                            Color.FromArgb(light ? 220 : 168, 255, 255, 255),
                            Color.FromArgb(light ? 120 : 76, 224, 238, 255),
                            Color.FromArgb(light ? 70 : 42, 205, 218, 240),
                            Color.FromArgb(light ? 96 : 56, 214, 228, 252),
                            Color.FromArgb(light ? 140 : 96, 255, 255, 255)
                        }
                    };
                    using (var pen = new Pen(rim, Math.Max(1f, 1.15f * s)))
                        g.DrawPath(pen, path);
                }

                // 8. Soft top-edge crest light catch
                if (bounds.Width > radius * 2.4f + 6f && bounds.Height > 12f)
                {
                    float y = bounds.Y + 0.7f * s;
                    using (var crest = new LinearGradientBrush(
                        new PointF(bounds.X + radius, y),
                        new PointF(bounds.Right - radius, y),
                        Color.Transparent, Color.Transparent))
                    {
                        crest.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, 0.38f, 0.65f, 1f },
                            Colors = new[] {
                                Color.FromArgb(0, 255, 255, 255),
                                Color.FromArgb(light ? 190 : 148, 255, 255, 255),
                                Color.FromArgb(light ? 110 : 76, 228, 242, 255),
                                Color.FromArgb(0, 255, 255, 255)
                            }
                        };
                        using (var cp = new Pen(crest, Math.Max(1f, 1.1f * s)))
                            g.DrawLine(cp, bounds.X + radius, y, bounds.Right - radius, y);
                    }
                }
            }
        }

        /// <summary>
        /// Delicate clear inner glass panel layered on top of a frosted glass
        /// card (used for the transport capsule, lyrics drawer, and utility wells).
        /// </summary>
        internal static void DrawClearPanel(Graphics g, RectangleF bounds, float radius, bool light, float scale)
        {
            if (bounds.Width < 2f || bounds.Height < 2f) return;
            float s = Math.Max(0.75f, scale);
            using (GraphicsPath path = RoundedRect(bounds, radius))
            {
                Color top = light ? Color.FromArgb(92, 255, 255, 255) : Color.FromArgb(52, 12, 18, 28);
                Color bot = light ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(36, 18, 26, 40);
                using (var fill = new LinearGradientBrush(bounds, top, bot, 96f))
                    g.FillPath(fill, path);

                using (var rim = new LinearGradientBrush(bounds, Color.White, Color.White, 130f))
                {
                    rim.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.45f, 1f },
                        Colors = new[] {
                            Color.FromArgb(light ? 160 : 112, 255, 255, 255),
                            Color.FromArgb(light ? 72 : 34, 255, 255, 255),
                            Color.FromArgb(light ? 105 : 70, 214, 234, 255)
                        }
                    };
                    using (var pen = new Pen(rim, Math.Max(0.85f, 0.95f * s)))
                        g.DrawPath(pen, path);
                }
            }
        }

        /// <summary>
        /// Near-zero-fill optical glass. Unlike the weighted body used by small
        /// controls, the interior is 96%+ transparent and contains no color wash;
        /// only a crisp prismatic rim, inner bevel, corner glints and thin top
        /// gloss streaks are drawn.
        /// </summary>
        internal static void DrawClearGlass(Graphics g, RectangleF bounds, float radius,
            Color accentLeft, Color accentRight, bool light, float scale)
        {
            if (bounds.Width < 2f || bounds.Height < 2f) return;
            float s = Math.Max(.75f, scale);
            using (GraphicsPath path = RoundedRect(bounds, radius))
            {
                // 1. Barely-there glass face so the backdrop stays visible.
                using (var face = new LinearGradientBrush(bounds,
                    Color.FromArgb(14, 255, 255, 255), Color.FromArgb(3, 255, 255, 255), 112f))
                    g.FillPath(face, path);

                var state = g.Save();
                g.SetClip(path, CombineMode.Intersect);

                // 2. Thin, elongated top gloss streaks (not a body overlay).
                float inset = Math.Max(3f, 4f * s);
                float lidY = bounds.Y + inset;
                float lidH = Math.Max(1.8f, 2.6f * s);
                float lidLeft = bounds.X + radius * .82f;
                float lidW = bounds.Width * .34f;
                using (var lid = new LinearGradientBrush(
                    new RectangleF(lidLeft, lidY, lidW, lidH),
                    Color.Transparent, Color.Transparent, 0f))
                {
                    lid.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, .3f, .62f, 1f },
                        Colors = new[] { Color.Transparent, Color.FromArgb(150, 255, 255, 255),
                            Color.FromArgb(210, 255, 255, 255), Color.Transparent }
                    };
                    using (var lidPath = RoundedRect(new RectangleF(lidLeft, lidY, lidW, lidH), lidH / 2f))
                        g.FillPath(lid, lidPath);
                }
                float glintW = bounds.Width * .09f;
                float glintX = bounds.Right - radius * .95f - glintW;
                using (var glint = new LinearGradientBrush(
                    new RectangleF(glintX, lidY + .6f * s, glintW, Math.Max(1.2f, 1.6f * s)),
                    Color.Transparent, Color.Transparent, 0f))
                {
                    glint.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, .5f, 1f },
                        Colors = new[] { Color.Transparent, Color.FromArgb(155, 226, 247, 255), Color.Transparent }
                    };
                    using (var gp = RoundedRect(new RectangleF(glintX, lidY + .6f * s, glintW, Math.Max(1.2f, 1.6f * s)), 1.5f * s))
                        g.FillPath(glint, gp);
                }

                // 3. Soft external-edge color refraction, confined to a narrow lip.
                using (var leftGlow = new LinearGradientBrush(
                    new RectangleF(bounds.X, bounds.Y + radius * .6f, bounds.Width * .12f, bounds.Height - radius * 1.2f),
                    Color.FromArgb(46, accentLeft), Color.Transparent, 0f))
                    g.FillRectangle(leftGlow, bounds.X, bounds.Y + radius * .6f, bounds.Width * .12f, bounds.Height - radius * 1.2f);
                using (var rightGlow = new LinearGradientBrush(
                    new RectangleF(bounds.Right - bounds.Width * .11f, bounds.Y + radius * .6f, bounds.Width * .11f, bounds.Height - radius * 1.2f),
                    Color.Transparent, Color.FromArgb(42, accentRight), 0f))
                    g.FillRectangle(rightGlow, bounds.Right - bounds.Width * .11f, bounds.Y + radius * .6f, bounds.Width * .11f, bounds.Height - radius * 1.2f);

                // 4. Crisp inner bevel following the rounded silhouette.
                float bevel = Math.Max(2.2f, 2.6f * s);
                var innerRect = RectangleF.Inflate(bounds, -bevel, -bevel);
                if (innerRect.Width > 6f && innerRect.Height > 6f)
                {
                    using (var innerPath = RoundedRect(innerRect, Math.Max(1f, radius - bevel)))
                    using (var innerRim = new LinearGradientBrush(innerRect, Color.White, accentRight, 132f))
                    using (var innerPen = new Pen(innerRim, Math.Max(1f, 1.15f * s)))
                    {
                        ColorBlend cb = new ColorBlend(5);
                        cb.Positions = new[] { 0f, .24f, .5f, .76f, 1f };
                        cb.Colors = new[] {
                            Color.FromArgb(190, 255, 255, 255), Color.FromArgb(118, 156, 232, 255),
                            Color.FromArgb(42, 205, 170, 255), Color.FromArgb(82, 255, 196, 236),
                            Color.FromArgb(140, accentRight)
                        };
                        innerRim.InterpolationColors = cb;
                        g.DrawPath(innerPen, innerPath);
                    }
                }

                // 5. Corner caustic crescents.
                var arcRect = RectangleF.Inflate(bounds, -Math.Max(2.4f, 2.8f * s), -Math.Max(2.4f, 2.8f * s));
                if (arcRect.Width > 8f && arcRect.Height > 8f)
                {
                    float ar = Math.Max(1f, radius - Math.Max(2.4f, 2.8f * s));
                    float ad = ar * 2f;
                    using (var arcs = new GraphicsPath())
                    {
                        arcs.AddArc(arcRect.X, arcRect.Y, ad, ad, 186f, 62f);
                        arcs.StartFigure();
                        arcs.AddArc(arcRect.Right - ad, arcRect.Y, ad, ad, 292f, 42f);
                        arcs.StartFigure();
                        arcs.AddArc(arcRect.Right - ad, arcRect.Bottom - ad, ad, ad, 18f, 42f);
                        using (var glow = new Pen(Color.FromArgb(72, 186, 235, 255), Math.Max(2.2f, 3.2f * s)))
                        {
                            glow.StartCap = LineCap.Round; glow.EndCap = LineCap.Round;
                            g.DrawPath(glow, arcs);
                        }
                        using (var core = new Pen(Color.FromArgb(246, 255, 255, 255), Math.Max(1.25f, 1.7f * s)))
                        {
                            core.StartCap = LineCap.Round; core.EndCap = LineCap.Round;
                            g.DrawPath(core, arcs);
                        }
                    }
                }

                // 6. Razor-thin bottom refraction line.
                if (bounds.Width > radius * 2.4f)
                {
                    using (var bottomLine = new LinearGradientBrush(
                        new PointF(bounds.X + radius, bounds.Bottom - 1.5f * s),
                        new PointF(bounds.Right - radius, bounds.Bottom - 1.5f * s),
                        Color.Transparent, Color.Transparent))
                    {
                        bottomLine.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, .35f, .72f, 1f },
                            Colors = new[] { Color.Transparent, Color.FromArgb(95, 215, 242, 255),
                                Color.FromArgb(125, 255, 228, 246), Color.Transparent }
                        };
                        using (var bp = new Pen(bottomLine, Math.Max(1f, 1.25f * s)))
                            g.DrawLine(bp, bounds.X + radius, bounds.Bottom - 1.5f * s, bounds.Right - radius, bounds.Bottom - 1.5f * s);
                    }
                }

                g.Restore(state);

                // 7. Prismatic outer rim (white -> cyan -> violet -> rose -> white).
                using (var rim = new LinearGradientBrush(bounds, Color.White, accentRight, 128f))
                {
                    ColorBlend rb = new ColorBlend(5);
                    rb.Positions = new[] { 0f, .24f, .5f, .76f, 1f };
                    rb.Colors = new[] {
                        Color.FromArgb(252, 255, 255, 255), Color.FromArgb(228, 142, 230, 255),
                        Color.FromArgb(190, 206, 168, 255), Color.FromArgb(202, 255, 196, 236),
                        Color.FromArgb(238, 240, 247, 255)
                    };
                    rim.InterpolationColors = rb;
                    using (var pen = new Pen(rim, Math.Max(1.2f, 1.55f * s)))
                        g.DrawPath(pen, path);
                }
            }
        }

        /// <summary>
        /// Crystal-clear optical glass. The interior receives no fill at all so
        /// the desktop shows through pixel-for-pixel. Every layer is confined to
        /// the perimeter: a hairline prismatic rim, inner bevel, top meniscus
        /// streak, short side glints and corner specular crescents.
        /// </summary>
        /// <summary>
        /// Draws a subtle animated "liquid glass" shimmer layer (gliding caustic ripples,
        /// undulating top meniscus wave, and breathing chromatic bevel gleam) purely inside
        /// the popup's own alpha bitmap — zero WDA_EXCLUDEFROMCAPTURE, zero screen-share flicker.
        /// </summary>
        /// <summary>
        /// Draws a subtle cursor-reactive Apple Liquid Glass specular sheen
        /// (viscous spotlight bloom, gentle opposite-edge caustic bounce, and
        /// a cursor-aligned rim highlight). Purely static when idle and zero
        /// allocation on the Large Object Heap.
        /// </summary>
        internal static void DrawThemeFxNative(Graphics g, Bitmap target, RectangleF bounds, float radius,
            PointF cursor, float hoverAmt,
            PointF ripplePos, float rippleT, float rippleAmp,
            float openBloom, float velX, float velY,
            float scale, ThemePalette theme)
        {
            if (theme == null || (hoverAmt <= 0.008f && rippleAmp <= 0.008f && openBloom <= 0.008f)) return;
            if (bounds.Width < 12f || bounds.Height < 12f) return;
            if (NativeGfx.IsAvailable && target != null)
            {
                if (g != null) g.Flush(FlushIntention.Sync);
                uint a1 = ((uint)theme.Down.R << 16) | ((uint)theme.Down.G << 8) | theme.Down.B;
                uint a2 = ((uint)theme.Up.R << 16) | ((uint)theme.Up.G << 8) | theme.Up.B;
                BitmapData data = target.LockBits(new Rectangle(0, 0, target.Width, target.Height),
                    ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
                try
                {
                    NativeGfx.gfx_blend_theme_fx(
                        data.Scan0, target.Width, target.Height, data.Stride,
                        bounds.X, bounds.Y, bounds.Width, bounds.Height,
                        radius,
                        cursor.X, cursor.Y, hoverAmt,
                        ripplePos.X, ripplePos.Y, rippleT, rippleAmp,
                        openBloom, velX, velY,
                        scale, theme.Light ? 1 : 0, theme.Preset, a1, a2);
                }
                finally { target.UnlockBits(data); }
                return;
            }
            if (hoverAmt > 0.008f && theme.Preset == 1)
                DrawHoverGlint(g, bounds, radius, cursor, hoverAmt, scale, theme.Light);
        }

        internal static void DrawLiquidFxNative(Graphics g, Bitmap target, RectangleF bounds, float radius,
            PointF cursor, float hoverAmt,
            PointF ripplePos, float rippleT, float rippleAmp,
            float openBloom, float velX, float velY,
            float scale, bool light)
        {
            if (hoverAmt <= 0.008f && rippleAmp <= 0.008f && openBloom <= 0.008f) return;
            if (bounds.Width < 12f || bounds.Height < 12f) return;
            if (NativeGfx.IsAvailable && target != null)
            {
                if (g != null) g.Flush(FlushIntention.Sync);
                BitmapData data = target.LockBits(new Rectangle(0, 0, target.Width, target.Height),
                    ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
                try
                {
                    NativeGfx.gfx_blend_liquid_fx(
                        data.Scan0, target.Width, target.Height, data.Stride,
                        bounds.X, bounds.Y, bounds.Width, bounds.Height,
                        radius,
                        cursor.X, cursor.Y, hoverAmt,
                        ripplePos.X, ripplePos.Y, rippleT, rippleAmp,
                        openBloom, velX, velY,
                        scale, light ? 1 : 0);
                }
                finally { target.UnlockBits(data); }
                return;
            }
            if (hoverAmt > 0.008f)
                DrawHoverGlint(g, bounds, radius, cursor, hoverAmt, scale, light);
        }

        internal static void DrawHoverGlintNative(Graphics g, Bitmap target, RectangleF bounds, float radius,
            PointF cursor, float strength, float scale, bool light)
        {
            if (strength <= 0.008f || bounds.Width < 12f || bounds.Height < 12f) return;
            if (NativeGfx.IsAvailable && target != null)
            {
                if (g != null) g.Flush(FlushIntention.Sync);
                BitmapData data = target.LockBits(new Rectangle(0, 0, target.Width, target.Height),
                    ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
                try
                {
                    NativeGfx.gfx_blend_hover_glint(
                        data.Scan0, target.Width, target.Height, data.Stride,
                        bounds.X, bounds.Y, bounds.Width, bounds.Height,
                        radius, cursor.X, cursor.Y, strength, scale, light ? 1 : 0);
                }
                finally { target.UnlockBits(data); }
                return;
            }
            DrawHoverGlint(g, bounds, radius, cursor, strength, scale, light);
        }

        internal static void DrawHoverGlint(Graphics g, RectangleF bounds, float radius,
            PointF cursor, float strength, float scale, bool light)
        {
            float st = Clamp01(strength);
            if (st <= 0.008f || bounds.Width < 12f || bounds.Height < 12f) return;
            float s = Math.Max(0.75f, scale);
            float cx = Math.Max(bounds.Left, Math.Min(bounds.Right, cursor.X));
            float cy = Math.Max(bounds.Top, Math.Min(bounds.Bottom, cursor.Y));

            using (GraphicsPath clip = RoundedRect(bounds, radius))
            {
                var saved = g.Save();
                g.SetClip(clip, CombineMode.Intersect);

                // 1. Soft liquid specular bloom following the cursor
                float rw = Math.Max(90f * s, bounds.Width * 0.62f);
                float rh = Math.Max(70f * s, bounds.Height * 0.92f);
                using (var spot = new GraphicsPath())
                {
                    spot.AddEllipse(cx - rw * 0.5f, cy - rh * 0.5f, rw, rh);
                    using (var pgb = new PathGradientBrush(spot))
                    {
                        pgb.CenterPoint = new PointF(cx, cy);
                        pgb.CenterColor = Color.FromArgb((int)Math.Round((light ? 44 : 34) * st), 255, 255, 255);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(pgb, spot);
                    }
                }

                // 2. Subtle icy-cyan inner refraction pool slightly offset around cursor
                float crw = rw * 0.58f, crh = rh * 0.58f;
                using (var core = new GraphicsPath())
                {
                    core.AddEllipse(cx - crw * 0.5f, cy - crh * 0.5f, crw, crh);
                    using (var pgb = new PathGradientBrush(core))
                    {
                        pgb.CenterPoint = new PointF(cx, cy);
                        pgb.CenterColor = Color.FromArgb((int)Math.Round((light ? 24 : 26) * st), 186, 232, 255);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(pgb, core);
                    }
                }

                // 3. Delicate counter-caustic bounce on the opposite corner
                float ox = bounds.Left + (bounds.Right - cx);
                float oy = bounds.Top + (bounds.Bottom - cy);
                float brw = bounds.Width * 0.50f, brh = bounds.Height * 0.72f;
                using (var bounce = new GraphicsPath())
                {
                    bounce.AddEllipse(ox - brw * 0.5f, oy - brh * 0.5f, brw, brh);
                    using (var pgb = new PathGradientBrush(bounce))
                    {
                        pgb.CenterPoint = new PointF(ox, oy);
                        pgb.CenterColor = Color.FromArgb((int)Math.Round(18 * st), 198, 178, 255);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(pgb, bounce);
                    }
                }

                g.Restore(saved);

                // 4. Cursor-aligned specular rim gleam along the curved glass edge
                float midX = bounds.Left + bounds.Width * 0.5f;
                float midY = bounds.Top + bounds.Height * 0.5f;
                float angleDeg = (float)(Math.Atan2(cy - midY, cx - midX) * (180.0 / Math.PI));
                using (var rimBrush = new LinearGradientBrush(bounds, Color.Transparent, Color.Transparent, angleDeg))
                {
                    rimBrush.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.36f, 0.72f, 1f },
                        Colors = new[]
                        {
                            Color.FromArgb((int)Math.Round(24 * st), 198, 180, 255),
                            Color.FromArgb(0, 255, 255, 255),
                            Color.FromArgb((int)Math.Round(72 * st), 182, 232, 255),
                            Color.FromArgb((int)Math.Round((light ? 190 : 172) * st), 255, 255, 255)
                        }
                    };
                    using (var rimPen = new Pen(rimBrush, Math.Max(1.1f, 1.45f * s)))
                        g.DrawPath(rimPen, clip);
                }
            }
        }

        internal static void DrawLiquidShimmer(Graphics g, RectangleF bounds, float radius, double phaseSec, float scale, bool light)
        {
            if (bounds.Width < 16f || bounds.Height < 16f) return;
            float s = Math.Max(0.75f, scale);
            float t = (float)phaseSec;
            using (GraphicsPath clip = RoundedRect(bounds, radius))
            {
                var st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);

                // 1. Two gently undulating translucent liquid caustic pools (cyan + lavender prism)
                float c1x = bounds.X + bounds.Width * (0.28f + 0.19f * (float)Math.Sin(t * 0.85f));
                float c1y = bounds.Y + bounds.Height * (0.24f + 0.16f * (float)Math.Cos(t * 0.68f));
                float r1w = bounds.Width * 0.56f, r1h = bounds.Height * 0.72f;
                using (var p1 = new GraphicsPath())
                {
                    p1.AddEllipse(c1x - r1w * 0.5f, c1y - r1h * 0.5f, r1w, r1h);
                    using (var b1 = new PathGradientBrush(p1))
                    {
                        b1.CenterColor = Color.FromArgb(light ? 26 : 30, 156, 226, 255);
                        b1.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(b1, p1);
                    }
                }
                float c2x = bounds.X + bounds.Width * (0.72f + 0.18f * (float)Math.Cos(t * 0.72f + 1.4f));
                float c2y = bounds.Y + bounds.Height * (0.70f + 0.16f * (float)Math.Sin(t * 0.94f + 0.8f));
                float r2w = bounds.Width * 0.52f, r2h = bounds.Height * 0.68f;
                using (var p2 = new GraphicsPath())
                {
                    p2.AddEllipse(c2x - r2w * 0.5f, c2y - r2h * 0.5f, r2w, r2h);
                    using (var b2 = new PathGradientBrush(p2))
                    {
                        b2.CenterColor = Color.FromArgb(light ? 22 : 28, 198, 168, 255);
                        b2.SurroundColors = new[] { Color.Transparent };
                        g.FillPath(b2, p2);
                    }
                }

                // 2. Wavy ("wiggly") translucent liquid meniscus ribbon drifting across the upper lip
                int segs = 14;
                float xStart = bounds.X + Math.Max(4f, radius * 0.35f);
                float xEnd = bounds.Right - Math.Max(4f, radius * 0.35f);
                if (xEnd - xStart > 24f)
                {
                    var pts = new PointF[segs + 1];
                    for (int i = 0; i <= segs; i++)
                    {
                        float u = i / (float)segs;
                        float xx = xStart + (xEnd - xStart) * u;
                        float env = (float)Math.Sin(u * Math.PI);
                        float wave = (float)Math.Sin(u * 8.5f - t * 2.1f) * (2.6f * s) + (float)Math.Cos(u * 5.0f + t * 1.35f) * (1.4f * s);
                        pts[i] = new PointF(xx, bounds.Y + 6.5f * s + wave * env);
                    }
                    using (var waveBrush = new LinearGradientBrush(new PointF(xStart, bounds.Y), new PointF(xEnd, bounds.Y), Color.Transparent, Color.Transparent))
                    {
                        float pos = 0.2f + 0.6f * (0.5f + 0.5f * (float)Math.Sin(t * 0.65f));
                        float pA = Math.Max(0.01f, pos - 0.22f);
                        float pB = Math.Min(0.99f, pos + 0.22f);
                        waveBrush.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, pA, pos, pB, 1f },
                            Colors = new[] {
                                Color.Transparent,
                                Color.FromArgb(24, 175, 228, 255),
                                Color.FromArgb(light ? 115 : 96, 255, 255, 255),
                                Color.FromArgb(28, 212, 186, 255),
                                Color.Transparent
                            }
                        };
                        using (var wp = new Pen(waveBrush, Math.Max(1.4f, 1.9f * s)))
                        {
                            wp.StartCap = LineCap.Round; wp.EndCap = LineCap.Round; wp.LineJoin = LineJoin.Round;
                            g.DrawCurve(wp, pts, 0.45f);
                        }
                    }
                }

                // 3. Soft diagonal liquid sheen gliding slowly across the glass body
                float sx = bounds.X + bounds.Width * (0.1f + 0.8f * (0.5f + 0.5f * (float)Math.Sin(t * 0.45f)));
                float bandW = bounds.Width * 0.28f;
                var bandRect = new RectangleF(sx - bandW * 0.5f, bounds.Y, bandW, bounds.Height);
                using (var sb = new LinearGradientBrush(bandRect, Color.Transparent, Color.Transparent, 28f))
                {
                    sb.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.5f, 1f },
                        Colors = new[] { Color.Transparent, Color.FromArgb(light ? 24 : 18, 255, 255, 255), Color.Transparent }
                    };
                    g.FillRectangle(sb, bandRect);
                }
                g.Restore(st);

                // 4. Breathing prismatic specular bevel rim orbiting subtly around the glass edge
                float rimAng = (t * 36f) % 360f;
                using (var rb = new LinearGradientBrush(bounds, Color.Transparent, Color.Transparent, rimAng))
                {
                    rb.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.25f, 0.5f, 0.75f, 1f },
                        Colors = new[] {
                            Color.FromArgb(145, 210, 244, 255),
                            Color.FromArgb(52, 168, 200, 255),
                            Color.FromArgb(128, 255, 224, 250),
                            Color.FromArgb(58, 174, 242, 248),
                            Color.FromArgb(145, 210, 244, 255)
                        }
                    };
                    using (var rp = new Pen(rb, Math.Max(1.0f, 1.35f * s)))
                        g.DrawPath(rp, clip);
                }
            }
        }

        internal static void DrawCrystalGlass(Graphics g, RectangleF bounds, float radius,
            Color accentLeft, Color accentRight, bool light, float scale, bool liveBackdrop = false)
        {
            if (bounds.Width < 2f || bounds.Height < 2f) return;
            float s = Math.Max(1f, scale);
            using (GraphicsPath path = RoundedRect(bounds, radius))
            {
                // 1. Faint outer edge bloom (lives on the silhouette only).
                using (var halo = new Pen(Color.FromArgb(34, 190, 228, 255), Math.Max(3f, 4.2f * s)))
                    g.DrawPath(halo, path);

                var state = g.Save();
                g.SetClip(path, CombineMode.Intersect);

                // 1b. Pure clear crystal glass glaze when sitting over live GPU DWM blur;
                // weighted frosted body when in Reduce animations / static fallback mode.
                using (var body = new LinearGradientBrush(bounds,
                    liveBackdrop
                        ? (light ? Color.FromArgb(14, 250, 253, 255) : Color.FromArgb(12, 210, 232, 255))
                        : (light ? Color.FromArgb(220, 246, 248, 255) : Color.FromArgb(204, 22, 26, 40)),
                    liveBackdrop
                        ? (light ? Color.FromArgb(8, 225, 238, 255) : Color.FromArgb(22, 12, 20, 38))
                        : (light ? Color.FromArgb(204, 228, 234, 248) : Color.FromArgb(218, 12, 15, 26)), 125f))
                    g.FillPath(body, path);

                // 2. Top meniscus: thin broken specular streak near the upper lip.
                float lidH = Math.Max(1.1f, 1.35f * s);
                float lidY = bounds.Y + 1.2f * s;
                float lidX = bounds.X + radius * .72f;
                float lidW = Math.Max(18f, bounds.Width * .32f);
                using (var lid = new LinearGradientBrush(new RectangleF(lidX, lidY, lidW, lidH), Color.Transparent, Color.Transparent, 0f))
                {
                    lid.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, .16f, .55f, .86f, 1f },
                        Colors = new[] { Color.Transparent, Color.FromArgb(160, 255, 255, 255),
                            Color.FromArgb(238, 238, 251, 255), Color.FromArgb(140, 255, 255, 255), Color.Transparent }
                    };
                    using (var p = RoundedRect(new RectangleF(lidX, lidY, lidW, lidH), lidH / 2f))
                        g.FillPath(lid, p);
                }
                float gw = Math.Max(12f, bounds.Width * .08f);
                float gx = bounds.Right - radius * .96f - gw;
                using (var glint = new LinearGradientBrush(new RectangleF(gx, lidY + .2f * s, gw, lidH), Color.Transparent, Color.Transparent, 0f))
                {
                    glint.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, .5f, 1f },
                        Colors = new[] { Color.Transparent, Color.FromArgb(185, 210, 242, 255), Color.Transparent }
                    };
                    using (var p = RoundedRect(new RectangleF(gx, lidY + .2f * s, gw, lidH), lidH / 2f))
                        g.FillPath(glint, p);
                }

                // 3. Bottom refraction hairline along the lower lip.
                if (bounds.Width > radius * 2.2f)
                {
                    float by = bounds.Bottom - 1.25f * s;
                    using (var bottom = new LinearGradientBrush(new PointF(bounds.X + radius, by), new PointF(bounds.Right - radius, by), Color.Transparent, Color.Transparent))
                    {
                        bottom.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, .2f, .5f, .8f, 1f },
                            Colors = new[] { Color.Transparent, Color.FromArgb(64, 186, 232, 255),
                                Color.FromArgb(146, 255, 224, 244), Color.FromArgb(74, 220, 235, 255), Color.Transparent }
                        };
                        using (var p = new Pen(bottom, Math.Max(1f, 1.15f * s)))
                            g.DrawLine(p, bounds.X + radius, by, bounds.Right - radius, by);
                    }
                }

                // 4. Short vertical side-edge glints (no interior wash).
                float sideSpan = Math.Max(10f, bounds.Height * .26f);
                using (var left = new LinearGradientBrush(new RectangleF(bounds.X + 1.2f * s, bounds.Y + bounds.Height * .28f, Math.Max(1f, 1.3f * s), sideSpan), Color.Transparent, Color.Transparent, 90f))
                {
                    left.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, .45f, 1f },
                        Colors = new[] { Color.Transparent, Color.FromArgb(140, 255, 255, 255), Color.Transparent }
                    };
                    g.FillRectangle(left, bounds.X + 1.2f * s, bounds.Y + bounds.Height * .28f, Math.Max(1f, 1.3f * s), sideSpan);
                }
                using (var right = new LinearGradientBrush(new RectangleF(bounds.Right - 2.5f * s, bounds.Y + bounds.Height * .48f, Math.Max(1f, 1.3f * s), sideSpan), Color.Transparent, Color.Transparent, 90f))
                {
                    right.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, .5f, 1f },
                        Colors = new[] { Color.Transparent, Color.FromArgb(104, 214, 238, 255), Color.Transparent }
                    };
                    g.FillRectangle(right, bounds.Right - 2.5f * s, bounds.Y + bounds.Height * .48f, Math.Max(1f, 1.3f * s), sideSpan);
                }
                g.Restore(state);

                // 5. Corner specular crescents following the curve.
                float inset = Math.Max(1.7f, 2.0f * s);
                var arcRect = RectangleF.Inflate(bounds, -inset, -inset);
                if (arcRect.Width > 8f && arcRect.Height > 8f)
                {
                    float ar = Math.Max(1f, radius - inset);
                    float ad = ar * 2f;
                    using (var arcs = new GraphicsPath())
                    {
                        arcs.AddArc(arcRect.X, arcRect.Y, ad, ad, 196f, 48f);
                        arcs.StartFigure();
                        arcs.AddArc(arcRect.Right - ad, arcRect.Y, ad, ad, 310f, 28f);
                        arcs.StartFigure();
                        arcs.AddArc(arcRect.Right - ad, arcRect.Bottom - ad, ad, ad, 22f, 34f);
                        using (var glow = new Pen(Color.FromArgb(48, 180, 232, 255), Math.Max(2f, 2.6f * s)))
                        {
                            glow.StartCap = LineCap.Round; glow.EndCap = LineCap.Round;
                            g.DrawPath(glow, arcs);
                        }
                        using (var core = new Pen(Color.FromArgb(236, 255, 255, 255), Math.Max(1f, 1.3f * s)))
                        {
                            core.StartCap = LineCap.Round; core.EndCap = LineCap.Round;
                            g.DrawPath(core, arcs);
                        }
                    }
                }

                // 6. Inner bevel hairline for thickness/depth, still edge-only.
                var innerRect = RectangleF.Inflate(bounds, -Math.Max(1.6f, 1.9f * s), -Math.Max(1.6f, 1.9f * s));
                if (innerRect.Width > 6f && innerRect.Height > 6f)
                {
                    using (var innerPath = RoundedRect(innerRect, Math.Max(1f, radius - 1.9f * s)))
                    using (var inner = new LinearGradientBrush(innerRect, Color.FromArgb(118, 255, 255, 255), Color.FromArgb(66, accentRight), 128f))
                    using (var pen = new Pen(inner, Math.Max(.8f, .85f * s)))
                        g.DrawPath(pen, innerPath);
                }

                // 7. Outer prismatic rim.
                using (var rim = new LinearGradientBrush(bounds, Color.White, accentRight, 128f))
                {
                    ColorBlend rb = new ColorBlend(5);
                    rb.Positions = new[] { 0f, .24f, .5f, .76f, 1f };
                    rb.Colors = new[] {
                        Color.FromArgb(248, 255, 255, 255), Color.FromArgb(224, 150, 230, 255),
                        Color.FromArgb(198, 202, 170, 255), Color.FromArgb(206, 255, 198, 236),
                        Color.FromArgb(232, 240, 247, 255)
                    };
                    rim.InterpolationColors = rb;
                    using (var pen = new Pen(rim, Math.Max(1.15f, 1.45f * s)))
                        g.DrawPath(pen, path);
                }
            }
        }

        private static Color Tint(Color color, float alpha)
        {
            return Color.FromArgb((int)Math.Max(0f, Math.Min(255f, alpha)), color.R, color.G, color.B);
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
                if (NativeGfx.IsAvailable)
                {
                    NativeGfx.gfx_create_noise(data.Scan0, GrainSize, GrainSize, data.Stride, maxAlpha, color.R, color.G, color.B);
                }
                else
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
