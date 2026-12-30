using System;
using System.IO;
using System.Runtime.InteropServices;

namespace LyricsMeter
{
    /// <summary>
    /// Thin P/Invoke bridge to the optional native C graphics/effects DLL (LyricsMeterGfx.dll).
    /// When the DLL is unavailable (e.g., headless tests or non-x64 builds), every caller
    /// transparently falls back to its pure managed C# implementation.
    /// </summary>
    internal static class NativeGfx
    {
        private const string DllName = "LyricsMeterGfx.dll";
        private static readonly int _available = Probe();

        internal static bool IsAvailable { get { return _available == 1; } }

        private static int Probe()
        {
            try
            {
                if (!Environment.Is64BitProcess) return 0;
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string dllPath = Path.Combine(baseDir, DllName);
                if (!File.Exists(dllPath)) return 0;
                return gfx_abi_version() == 1 ? 1 : 0;
            }
            catch { return 0; }
        }

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int gfx_abi_version();

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void gfx_box_blur_bgra(
            IntPtr src, int w, int h, int srcStride,
            IntPtr tmp, IntPtr dst, int dstStride, int radius);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void gfx_render_liquid_glass_lens(
            IntPtr dst, int dstW, int dstH, int dstStride,
            IntPtr src, int srcW, int srcH, int srcStride,
            float bx, float by, float bw, float bh,
            float radius, int light, float scale);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void gfx_blend_hover_glint(
            IntPtr dst, int dstW, int dstH, int dstStride,
            float bx, float by, float bw, float bh,
            float radius, float curX, float curY, float strength, float scale, int light);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void gfx_blend_liquid_fx(
            IntPtr dst, int dstW, int dstH, int dstStride,
            float bx, float by, float bw, float bh,
            float radius,
            float curX, float curY, float hoverAmt,
            float ripX, float ripY, float ripT, float ripAmp,
            float openBloom, float velX, float velY,
            float scale, int light);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void gfx_blend_theme_fx(
            IntPtr dst, int dstW, int dstH, int dstStride,
            float bx, float by, float bw, float bh,
            float radius,
            float curX, float curY, float hoverAmt,
            float ripX, float ripY, float ripT, float ripAmp,
            float openBloom, float velX, float velY,
            float scale, int light, int style,
            uint accent1Rgb, uint accent2Rgb);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void gfx_fade_artwork_rows(
            IntPtr data, int w, int h, int stride, int fadeRows);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void gfx_force_opaque_alpha(
            IntPtr data, int w, int h, int stride);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void gfx_measure_region(
            IntPtr data, int w, int h, int stride,
            out float nonBlackRatio, out float opaqueRatio);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void gfx_create_noise(
            IntPtr data, int w, int h, int stride,
            int maxAlpha, int r, int g, int b);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern float gfx_ease_out_cubic(float t);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern float gfx_spring_step(float current, float target, float dtMs, float tauMs, float snapEps);

        internal static float EaseOutCubic(float t)
        {
            if (IsAvailable) return gfx_ease_out_cubic(t);
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        internal static float SpringStep(float current, float target, float dtMs, float tauMs, float snapEps)
        {
            if (IsAvailable) return gfx_spring_step(current, target, dtMs, tauMs, snapEps);
            if (tauMs < 1f) return target;
            float k = (float)(1.0 - Math.Exp(-dtMs / tauMs));
            float next = current + (target - current) * k;
            return Math.Abs(target - next) < snapEps ? target : next;
        }
    }
}
