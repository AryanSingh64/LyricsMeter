using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Runtime.CompilerServices;
using System.IO;
using Microsoft.Win32;

namespace LyricsMeter
{
    internal static class PopupSurface
    {
        [StructLayout(LayoutKind.Sequential)] private struct Margins { internal int Left, Right, Top, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo { internal uint Size; internal int Width, Height; internal ushort Planes, Bits; internal uint Compression, ImageSize; internal int X, Y; internal uint Used, Important; }
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins margins);
        [DllImport("dwmapi.dll")] private static extern int DwmIsCompositionEnabled(out bool enabled);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr minSize, IntPtr maxSize);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder sb, int max);

        /// <summary>
        /// True while the user is holding Win/PrintScreen or a Windows screenshot host is active,
        /// so temporary capture-exclusion never hides Liquid Glass during screenshots.
        /// </summary>
        internal static bool IsScreenshotInProgress()
        {
            try
            {
                if ((GetAsyncKeyState(0x2C) & 0x8000) != 0) return true; // VK_SNAPSHOT (PrintScreen)
                if ((GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0) return true; // LWIN / RWIN (Win+Shift+S)
                IntPtr fg = GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    var cls = new System.Text.StringBuilder(64);
                    GetClassName(fg, cls, cls.Capacity);
                    string c = cls.ToString();
                    if (c.IndexOf("ScreenClip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        c.IndexOf("Snipping", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                    var title = new System.Text.StringBuilder(96);
                    GetWindowText(fg, title, title.Capacity);
                    string t = title.ToString();
                    if (t.IndexOf("Snipping Tool", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.IndexOf("Snip & Sketch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.IndexOf("Screen Snip", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            catch (Exception) { }
            return false;
        }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GetLayeredWindowAttributes(IntPtr hWnd, out uint crKey, out byte bAlpha, out uint dwFlags);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out NativeRect rect, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SystemParametersInfo(uint action, uint param, System.Text.StringBuilder pvParam, uint init);
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { internal int Left, Top, Right, Bottom; internal Rectangle ToRect() { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }

        private static readonly uint SelfPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        private static readonly object WallpaperLock = new object();
        private static readonly object CaptureLock = new object();
        private static string _wallpaperPath = "";
        private static Bitmap _wallpaperBmp;
        private static Bitmap _captureScratch;
        private static long _lastWallpaperUseMs;
        private static int _capturingGlobal;
        private static long _lastCaptureMs;
        private static long _lastSlowLogMs;
        private static readonly System.Diagnostics.Stopwatch CaptureClock = System.Diagnostics.Stopwatch.StartNew();

        internal static long StationaryCaptureIntervalMs
        {
            get
            {
                long d = System.Threading.Interlocked.Read(ref _lastCaptureMs);
                return Math.Max(120L, Math.Min(350L, d * 3L));
            }
        }

        internal static long MovingCaptureIntervalMs
        {
            get { return 0L; }
        }

        internal static void ReleaseCaptureCache()
        {
            lock (WallpaperLock)
            {
                if (_wallpaperBmp != null) { _wallpaperBmp.Dispose(); _wallpaperBmp = null; _wallpaperPath = ""; }
            }
            lock (CaptureLock)
            {
                if (_captureScratch != null) { _captureScratch.Dispose(); _captureScratch = null; }
            }
            if (_knit != null) { _knit.Dispose(); _knit = null; _knitLoaded = false; }
            LiquidGlass.ReleaseScratchBuffers();
        }

        private static void TrimWallpaperIfIdle()
        {
            long now = CaptureClock.ElapsedMilliseconds;
            if (now - System.Threading.Interlocked.Read(ref _lastWallpaperUseMs) < 5000L) return;
            lock (WallpaperLock)
            {
                if (_wallpaperBmp != null && CaptureClock.ElapsedMilliseconds - _lastWallpaperUseMs >= 5000L)
                {
                    _wallpaperBmp.Dispose();
                    _wallpaperBmp = null;
                    _wallpaperPath = "";
                }
            }
        }

        internal static void TrimWorkingSet(bool compactHeap)
        {
            try
            {
                if (compactHeap)
                {
                    GC.Collect(2, GCCollectionMode.Forced, true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(2, GCCollectionMode.Forced, true);
                }
                else
                {
                    GC.Collect(2, GCCollectionMode.Optimized, false);
                }
            }
            catch (Exception) { }
            try { SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1)); }
            catch (Exception) { }
        }

        internal static void TrimGlassCacheIfIdle(bool aggressive = false)
        {
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    if ((f is MusicPopup || f is FlyoutForm) && f.Visible) return;
                }
            }
            catch (Exception) { }
            ReleaseCaptureCache();
            TrimWorkingSet(aggressive);
        }

        private static string ResolveWallpaperPath()
        {
            try
            {
                var sb = new System.Text.StringBuilder(512);
                if (SystemParametersInfo(0x0073 /* SPI_GETDESKWALLPAPER */, (uint)sb.Capacity, sb, 0))
                {
                    string p = sb.ToString();
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
                }
            }
            catch (Exception) { }
            try
            {
                string transcoded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
                if (File.Exists(transcoded)) return transcoded;
            }
            catch (Exception) { }
            return null;
        }

        private static Bitmap GetWallpaperCrop(Rectangle target)
        {
            try
            {
                string path = ResolveWallpaperPath();
                if (string.IsNullOrEmpty(path)) return null;
                var scr = Screen.FromRectangle(target).Bounds;
                lock (WallpaperLock)
                {
                    if (_wallpaperBmp == null || !string.Equals(_wallpaperPath, path, StringComparison.OrdinalIgnoreCase) || _wallpaperBmp.Size != scr.Size)
                    {
                        if (_wallpaperBmp != null) { _wallpaperBmp.Dispose(); _wallpaperBmp = null; }
                        // Decode directly from a shared FileStream straight into the screen-sized
                        // bitmap (avoids MemoryStream + intermediate full-size Bitmap spikes).
                        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var raw = Image.FromStream(fs, false, false))
                        {
                            var scaled = new Bitmap(scr.Width, scr.Height, PixelFormat.Format24bppRgb);
                            using (var g = Graphics.FromImage(scaled))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                                float sx = scr.Width / (float)raw.Width, sy = scr.Height / (float)raw.Height;
                                float sc = Math.Max(sx, sy);
                                float dw = raw.Width * sc, dh = raw.Height * sc;
                                g.DrawImage(raw, (scr.Width - dw) * 0.5f, (scr.Height - dh) * 0.5f, dw, dh);
                            }
                            _wallpaperBmp = scaled;
                            _wallpaperPath = path;
                        }
                    }
                    _lastWallpaperUseMs = CaptureClock.ElapsedMilliseconds;
                    var crop = new Bitmap(target.Width, target.Height, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(crop))
                    {
                        var src = new Rectangle(target.Left - scr.Left, target.Top - scr.Top, target.Width, target.Height);
                        g.DrawImage(_wallpaperBmp, new Rectangle(0, 0, target.Width, target.Height), src, GraphicsUnit.Pixel);
                    }
                    return crop;
                }
            }
            catch (Exception) { return null; }
        }

        private static Rectangle WindowVisualBounds(IntPtr hwnd)
        {
            NativeRect r;
            if (DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out r, Marshal.SizeOf(typeof(NativeRect))) == 0)
                return r.ToRect();
            if (GetWindowRect(hwnd, out r)) return r.ToRect();
            return Rectangle.Empty;
        }

        private static void MeasureRegion(Bitmap bmp, Rectangle src, out float nonBlackRatio, out float opaqueRatio)
        {
            nonBlackRatio = 0f;
            opaqueRatio = 0f;
            Rectangle clamped = Rectangle.Intersect(src, new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (clamped.Width < 1 || clamped.Height < 1) return;
            BitmapData data = bmp.LockBits(clamped, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (NativeGfx.IsAvailable)
                {
                    NativeGfx.gfx_measure_region(data.Scan0, clamped.Width, clamped.Height, data.Stride, out nonBlackRatio, out opaqueRatio);
                    return;
                }
                int w = clamped.Width, h = clamped.Height, stride = data.Stride;
                IntPtr scan0 = data.Scan0;
                int stepX = Math.Max(1, w / 20);
                int stepY = Math.Max(1, h / 12);
                int total = 0, nonBlack = 0, opaque = 0;
                // Sample pixels directly in unmanaged memory (0 bytes allocated).
                for (int y = 0; y < h; y += stepY)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x += stepX)
                    {
                        int px = Marshal.ReadInt32(scan0, row + x * 4);
                        int b = px & 0xFF;
                        int gr = (px >> 8) & 0xFF;
                        int r = (px >> 16) & 0xFF;
                        int a = (px >> 24) & 0xFF;
                        total++;
                        if (a >= 200) opaque++;
                        if (r > 2 || gr > 2 || b > 2) nonBlack++;
                    }
                }
                if (total > 0)
                {
                    nonBlackRatio = nonBlack / (float)total;
                    opaqueRatio = opaque / (float)total;
                }
            }
            finally { bmp.UnlockBits(data); }
        }

        private static void ForceOpaqueAlpha(Bitmap bmp)
        {
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                if (NativeGfx.IsAvailable)
                {
                    NativeGfx.gfx_force_opaque_alpha(data.Scan0, bmp.Width, bmp.Height, data.Stride);
                    return;
                }
                int stride = data.Stride, h = bmp.Height, w = bmp.Width;
                IntPtr scan0 = data.Scan0;
                byte[] rowBuf = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    IntPtr rowPtr = IntPtr.Add(scan0, y * stride);
                    Marshal.Copy(rowPtr, rowBuf, 0, rowBuf.Length);
                    for (int i = 3; i < rowBuf.Length; i += 4) rowBuf[i] = 255;
                    Marshal.Copy(rowBuf, 0, rowPtr, rowBuf.Length);
                }
            }
            finally { bmp.UnlockBits(data); }
        }

        private static bool IsSkipWindowClass(string c)
        {
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd"
                || c == "BroadcastListenerWindow" || c == "ForegroundStaging"
                || c.IndexOf("ScreenClip", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Captures the real desktop/app windows strictly behind <paramref name="target"/>
        /// using targeted PrintWindow (PW_RENDERFULLCONTENT) while skipping our own process,
        /// click-through/recording overlays, and pure-black/blank GPU frames.
        /// Never sets WDA_EXCLUDEFROMCAPTURE: zero blinking in OBS/Discord/Zoom, 100% screenshotable!
        /// </summary>
        internal static Bitmap CaptureBehindTargeted(IntPtr selfHandle, Rectangle target)
        {
            if (target.Width < 2 || target.Height < 2) return null;
            if (selfHandle != IntPtr.Zero && !IsWindowVisible(selfHandle)) return null;
            // Single-flight guard so MusicPopup and FlyoutForm never stack overlapping PrintWindow calls.
            if (System.Threading.Interlocked.CompareExchange(ref _capturingGlobal, 1, 0) != 0) return null;
            var layers = new System.Collections.Generic.List<Tuple<Bitmap, Rectangle>>();
            long printMsTotal = 0;
            string slowestClass = "";
            long slowestMs = 0;
            bool usedWallpaper = false;
            try
            {
                IntPtr cur = selfHandle != IntPtr.Zero ? GetWindow(selfHandle, 2 /* GW_HWNDNEXT */) : IntPtr.Zero;
                int guard = 0;
                int captured = 0;
                while (cur != IntPtr.Zero && guard++ < 64 && captured < 10)
                {
                    if (IsWindowVisible(cur) && !IsIconic(cur))
                    {
                        uint pid; GetWindowThreadProcessId(cur, out pid);
                        if (pid != SelfPid)
                        {
                            int cloaked = 0;
                            DwmGetWindowAttribute(cur, 14 /* DWMWA_CLOAKED */, out cloaked, 4);
                            if (cloaked == 0)
                            {
                                int exStyle = GetWindowLong(cur, -20 /* GWL_EXSTYLE */);
                                bool isTransparent = (exStyle & 0x00000020 /* WS_EX_TRANSPARENT */) != 0;
                                bool isLayered = (exStyle & 0x00080000 /* WS_EX_LAYERED */) != 0;
                                bool skipAlpha = false;
                                if (isLayered)
                                {
                                    uint crKey, flags; byte lAlpha;
                                    if (GetLayeredWindowAttributes(cur, out crKey, out lAlpha, out flags) && (flags & 2 /* LWA_ALPHA */) != 0 && lAlpha < 25)
                                        skipAlpha = true;
                                }
                                if (!isTransparent && !skipAlpha)
                                {
                                    var cls = new System.Text.StringBuilder(64);
                                    GetClassName(cur, cls, cls.Capacity);
                                    string c = cls.ToString();
                                    if (!IsSkipWindowClass(c))
                                    {
                                        Rectangle wrVis = WindowVisualBounds(cur);
                                        Rectangle inter = Rectangle.Intersect(wrVis, target);
                                        if (inter.Width >= 2 && inter.Height >= 2)
                                        {
                                            NativeRect raw;
                                            if (GetWindowRect(cur, out raw))
                                            {
                                                Rectangle wrPrint = raw.ToRect();
                                                if (wrPrint.Width >= 2 && wrPrint.Height >= 2 && wrPrint.Width <= 5120 && wrPrint.Height <= 2880)
                                                {
                                                    captured++;
                                                    lock (CaptureLock)
                                                    {
                                                        if (_captureScratch == null || _captureScratch.Width < wrPrint.Width || _captureScratch.Height < wrPrint.Height)
                                                        {
                                                            int nw = Math.Max(wrPrint.Width, _captureScratch == null ? 0 : _captureScratch.Width);
                                                            int nh = Math.Max(wrPrint.Height, _captureScratch == null ? 0 : _captureScratch.Height);
                                                            if (_captureScratch != null) { _captureScratch.Dispose(); _captureScratch = null; }
                                                            _captureScratch = new Bitmap(nw, nh, PixelFormat.Format32bppArgb);
                                                        }
                                                        bool ok;
                                                        long t0 = CaptureClock.ElapsedMilliseconds;
                                                        using (var wg = Graphics.FromImage(_captureScratch))
                                                        {
                                                            wg.SetClip(new Rectangle(0, 0, wrPrint.Width, wrPrint.Height));
                                                            wg.Clear(Color.Transparent);
                                                            IntPtr wdc = wg.GetHdc();
                                                            try { ok = PrintWindow(cur, wdc, 2 /* PW_RENDERFULLCONTENT */); }
                                                            finally { wg.ReleaseHdc(wdc); }
                                                        }
                                                        long elapsed = CaptureClock.ElapsedMilliseconds - t0;
                                                        printMsTotal += elapsed;
                                                        if (elapsed > slowestMs) { slowestMs = elapsed; slowestClass = c; }
                                                        if (ok)
                                                        {
                                                            var srcRect = new Rectangle(inter.Left - wrPrint.Left, inter.Top - wrPrint.Top, inter.Width, inter.Height);
                                                            Rectangle validSrc = Rectangle.Intersect(srcRect, new Rectangle(0, 0, wrPrint.Width, wrPrint.Height));
                                                            if (validSrc.Width >= 2 && validSrc.Height >= 2)
                                                            {
                                                                float nonBlack, opaque;
                                                                MeasureRegion(_captureScratch, validSrc, out nonBlack, out opaque);
                                                                // Reject pure-black / DRM / blank PrintWindow frames so the glass never turns black.
                                                                bool gdiNoAlpha = !isLayered && nonBlack >= 0.08f && opaque < 0.05f;
                                                                bool valid = nonBlack >= 0.04f && (opaque >= 0.15f || gdiNoAlpha);
                                                                if (valid)
                                                                {
                                                                    var dstRect = new Rectangle(inter.Left - target.Left + (validSrc.Left - srcRect.Left), inter.Top - target.Top + (validSrc.Top - srcRect.Top), validSrc.Width, validSrc.Height);
                                                                    if (gdiNoAlpha)
                                                                    {
                                                                        var crop = new Bitmap(validSrc.Width, validSrc.Height, PixelFormat.Format32bppArgb);
                                                                        using (var cg = Graphics.FromImage(crop))
                                                                        {
                                                                            cg.CompositingMode = CompositingMode.SourceCopy;
                                                                            cg.DrawImage(_captureScratch, new Rectangle(0, 0, crop.Width, crop.Height), validSrc, GraphicsUnit.Pixel);
                                                                        }
                                                                        ForceOpaqueAlpha(crop);
                                                                        layers.Add(Tuple.Create(crop, dstRect));
                                                                    }
                                                                    else
                                                                    {
                                                                        // Fast single-layer shortcut: skip extra crop alloc when opaque covers whole target
                                                                        if (wrVis.Contains(target) && opaque >= 0.90f && layers.Count == 0)
                                                                        {
                                                                            var direct = new Bitmap(target.Width, target.Height, PixelFormat.Format32bppArgb);
                                                                            using (var dg = Graphics.FromImage(direct))
                                                                            {
                                                                                dg.CompositingMode = CompositingMode.SourceCopy;
                                                                                dg.DrawImage(_captureScratch, new Rectangle(0, 0, target.Width, target.Height), srcRect, GraphicsUnit.Pixel);
                                                                            }
                                                                            return direct;
                                                                        }
                                                                        var crop = new Bitmap(validSrc.Width, validSrc.Height, PixelFormat.Format32bppArgb);
                                                                        using (var cg = Graphics.FromImage(crop))
                                                                        {
                                                                            cg.CompositingMode = CompositingMode.SourceCopy;
                                                                            cg.DrawImage(_captureScratch, new Rectangle(0, 0, crop.Width, crop.Height), validSrc, GraphicsUnit.Pixel);
                                                                        }
                                                                        layers.Add(Tuple.Create(crop, dstRect));
                                                                    }
                                                                    if (wrVis.Contains(target) && (opaque >= 0.90f || gdiNoAlpha)) break;
                                                                }
                                                            }
                                                        }
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    cur = GetWindow(cur, 2 /* GW_HWNDNEXT */);
                }

                usedWallpaper = true;
                Bitmap baseWp = GetWallpaperCrop(target);
                if (baseWp == null && layers.Count == 0) return null;
                Bitmap canvas = baseWp ?? new Bitmap(target.Width, target.Height, PixelFormat.Format32bppArgb);
                if (baseWp == null)
                {
                    using (var gFill = Graphics.FromImage(canvas))
                        gFill.Clear(Color.FromArgb(255, 20, 26, 40));
                }
                if (layers.Count > 0)
                {
                    using (var g = Graphics.FromImage(canvas))
                    {
                        g.CompositingMode = CompositingMode.SourceOver;
                        for (int i = layers.Count - 1; i >= 0; i--)
                        {
                            g.DrawImage(layers[i].Item1, layers[i].Item2, new Rectangle(0, 0, layers[i].Item1.Width, layers[i].Item1.Height), GraphicsUnit.Pixel);
                        }
                    }
                }
                return canvas;
            }
            catch (Exception) { return null; }
            finally
            {
                for (int i = 0; i < layers.Count; i++)
                    if (layers[i].Item1 != null) layers[i].Item1.Dispose();
                if (!usedWallpaper) TrimWallpaperIfIdle();
                System.Threading.Interlocked.Exchange(ref _lastCaptureMs, printMsTotal);
                long nowMs = CaptureClock.ElapsedMilliseconds;
                if (slowestMs >= 35 && nowMs - _lastSlowLogMs >= 30000L)
                {
                    _lastSlowLogMs = nowMs;
                    AppLog.Info("Glass", string.Format("Slow PrintWindow={0}ms total={1}ms class={2} backoff={3}ms",
                        slowestMs, printMsTotal, slowestClass, StationaryCaptureIntervalMs));
                }
                System.Threading.Interlocked.Exchange(ref _capturingGlobal, 0);
            }
        }

        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr o);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int w, int h, IntPtr source, int sx, int sy, uint op);

        [StructLayout(LayoutKind.Sequential)] private struct AccentPolicy { internal int State, Flags, Color, Animation; }
        [StructLayout(LayoutKind.Sequential)] private struct CompositionAttribute { internal int Attribute; internal IntPtr Data; internal int Size; }
        [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowCompositionAttribute(IntPtr hwnd,ref CompositionAttribute data);

        internal const float LiquidGlassLiveRadius = 9f;

        private static bool AccentBlur(IntPtr handle,bool enabled,ThemePalette theme)
        {
            // Capability-checked Win10/11 compositor blur. Unlike transient acrylic,
            // this retains the live desktop backdrop for no-activate taskbar flyouts
            // at full 60/120 Hz with zero capture-affinity blinking.
            IntPtr memory=IntPtr.Zero;
            try
            {
                int col = theme.Preset==1
                    ? (theme.Light ? unchecked((int)0x0EF2F8FF) : unchecked((int)0x0C101828))
                    : ((1<<24)|(theme.CardMid.B<<16)|(theme.CardMid.G<<8)|theme.CardMid.R);
                var policy=new AccentPolicy { State=enabled?4:0, Flags=0, Color=col };
                int size=Marshal.SizeOf(policy);memory=Marshal.AllocHGlobal(size);Marshal.StructureToPtr(policy,memory,false);
                var data=new CompositionAttribute { Attribute=19,Data=memory,Size=size };
                return SetWindowCompositionAttribute(handle,ref data);
            }
            catch(EntryPointNotFoundException){return false;}
            finally{if(memory!=IntPtr.Zero)Marshal.FreeHGlobal(memory);}
        }

        private static readonly ConditionalWeakTable<Form,BackdropHost> Hosts=new ConditionalWeakTable<Form,BackdropHost>();
        private sealed class BackdropHost : Form
        {
            private readonly Form _popup;
            internal bool EnabledBackdrop;
            internal int Bevel;
            internal BackdropHost(Form popup)
            {
                _popup=popup;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;TopMost=true;
                popup.LocationChanged+=(s,e)=>Sync();popup.SizeChanged+=(s,e)=>Sync();popup.VisibleChanged+=(s,e)=>Sync();popup.Activated+=(s,e)=>Sync();popup.Disposed+=(s,e)=>Dispose();
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            { get { var cp=base.CreateParams;cp.ExStyle|=0x080000A0;return cp; } }
            protected override void OnPaintBackground(PaintEventArgs e) {}
            protected override void OnPaint(PaintEventArgs e) {}
            internal void Sync()
            {
                if(IsDisposed)return;
                if(!EnabledBackdrop||!_popup.Visible){if(Visible)Hide();return;}
                Bounds=Rectangle.Inflate(_popup.Bounds,-Bevel,-Bevel);if(!Visible)Show();
                // The blur-only HWND sits directly below the alpha-composited popup;
                // it never activates or consumes pointer input.
                SetWindowPos(Handle,_popup.Handle,Left,Top,Width,Height,0x0010|0x0040);
            }
        }
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int hgt,uint flags);
        internal static void MovePopupFast(Form form, int x, int y)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
            SetWindowPos(form.Handle, IntPtr.Zero, x, y, 0, 0, 0x0001u | 0x0004u | 0x0010u /* SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE */);
            BackdropHost host;
            if (Hosts.TryGetValue(form, out host) && host != null && !host.IsDisposed && host.EnabledBackdrop && host.Visible)
                SetWindowPos(host.Handle, form.Handle, x + host.Bevel, y + host.Bevel, 0, 0, 0x0001u | 0x0010u /* SWP_NOSIZE | SWP_NOACTIVATE */);
        }
        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { internal int X,Y; }
        [StructLayout(LayoutKind.Sequential)] private struct NativeSize { internal int Width,Height; }
        [StructLayout(LayoutKind.Sequential,Pack=1)] private struct Blend { internal byte Operation,Flags,Alpha,Format; }
        [DllImport("user32.dll",SetLastError=true)] private static extern bool UpdateLayeredWindow(IntPtr h,IntPtr destination,ref NativePoint position,ref NativeSize size,IntPtr source,ref NativePoint origin,int color,ref Blend blend,int flags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window,IntPtr dc);

        internal static bool Configure(Form form, ThemePalette theme)
        {
            if (!form.IsHandleCreated) return false;
            var host=Hosts.GetValue(form,f=>new BackdropHost(f));
            bool transparency = !SystemInformation.HighContrast;
            try { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                transparency &= key == null || !Equals(key.GetValue("EnableTransparency"), 0); } catch (System.Security.SecurityException) { transparency = false; }
            bool composition;
            // True optical Liquid Glass (Preset == 1) renders real curved Snell's-law refraction
            // over targeted PrintWindow captures (never setting WDA_EXCLUDEFROMCAPTURE and
            // never putting a flat DWM frosted slab behind it).
            bool want = theme.Material != PopupMaterial.Solid && theme.Preset != 1 && transparency && DwmIsCompositionEnabled(out composition) == 0 && composition;
            bool enabled=false;
            if(want)
            {
                float scale=form.DeviceScale();
                // Acrylic ignores arbitrary HWND regions on some Windows builds.
                // Inscribe its rectangle in the rounded silhouette; the outer bevel
                // remains clear glass, so no native material can spill past a corner.
                host.Bevel=(int)Math.Ceiling(theme.Preset==5?9.5f*scale:theme.Radius*scale*(1-1/Math.Sqrt(2)))+1;
                host.Bounds=Rectangle.Inflate(form.Bounds,-host.Bevel,-host.Bevel);IntPtr handle=host.Handle;
                int dark=theme.Light?0:1,backdrop=1;
                DwmSetWindowAttribute(handle,20,ref dark,4);DwmSetWindowAttribute(handle,38,ref backdrop,4);
                var margins=new Margins { Left=-1,Right=-1,Top=-1,Bottom=-1 };
                enabled=AccentBlur(handle,true,theme)&&DwmExtendFrameIntoClientArea(handle,ref margins)==0;
                if(!enabled){backdrop=3;enabled=DwmSetWindowAttribute(handle,38,ref backdrop,4)==0;}
                var old=host.Region;
                using(var path=LiquidGlass.RoundedRect(new RectangleF(0,0,host.ClientSize.Width,host.ClientSize.Height),Math.Max(1,theme.Radius*scale-host.Bevel)))host.Region=new Region(path);
                if(old!=null)old.Dispose();
            }
            host.EnabledBackdrop=enabled;host.Sync();
            // Per-pixel alpha supplies the exact preset outline without black corners.
            var previous=form.Region;form.Region=null;if(previous!=null)previous.Dispose();
            return enabled;
        }

        [DllImport("kernel32.dll",EntryPoint="RtlMoveMemory")] private static extern void CopyMemory(IntPtr destination,IntPtr source,UIntPtr length);

        private static readonly ConditionalWeakTable<Form,LayeredPresenter> Layered=new ConditionalWeakTable<Form,LayeredPresenter>();
        private sealed class LayeredPresenter : IDisposable
        {
            private IntPtr _memory,_dib,_selected,_bits;
            private int _width,_height;
            private bool _disposed;
            internal LayeredPresenter(Form form) { form.Disposed+=(s,e)=>Dispose(); }
            internal void Present(Form form,Bitmap bitmap)
            {
                if(_disposed||!form.IsHandleCreated||form.IsDisposed)return;
                if(!Ensure(bitmap.Width,bitmap.Height))return;
                var data=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                try { CopyMemory(_bits,data.Scan0,new UIntPtr((uint)(bitmap.Width*bitmap.Height*4))); }
                finally { bitmap.UnlockBits(data); }
                var position=new NativePoint { X=form.Left,Y=form.Top };
                var size=new NativeSize { Width=bitmap.Width,Height=bitmap.Height };
                var origin=new NativePoint();
                var blend=new Blend { Alpha=255,Format=1 };
                UpdateLayeredWindow(form.Handle,IntPtr.Zero,ref position,ref size,_memory,ref origin,0,ref blend,2);
            }
            private bool Ensure(int width,int height)
            {
                if(_memory!=IntPtr.Zero&&_dib!=IntPtr.Zero&&_width==width&&_height==height)return true;
                Release();
                IntPtr screen=GetDC(IntPtr.Zero);
                try
                {
                    _memory=CreateCompatibleDC(screen);
                    var info=new BitmapInfo { Size=40,Width=width,Height=-height,Planes=1,Bits=32 };
                    _dib=CreateDIBSection(screen,ref info,0,out _bits,IntPtr.Zero,0);
                    if(_memory==IntPtr.Zero||_dib==IntPtr.Zero){Release();return false;}
                    _selected=SelectObject(_memory,_dib);
                    _width=width;_height=height;
                    return true;
                }
                finally { ReleaseDC(IntPtr.Zero,screen); }
            }
            private void Release()
            {
                if(_memory!=IntPtr.Zero&&_selected!=IntPtr.Zero)SelectObject(_memory,_selected);
                if(_dib!=IntPtr.Zero)DeleteObject(_dib);
                if(_memory!=IntPtr.Zero)DeleteDC(_memory);
                _memory=_dib=_selected=_bits=IntPtr.Zero;_width=_height=0;
            }
            public void Dispose()
            {
                if(_disposed)return;_disposed=true;Release();
            }
        }
        /// <summary>
        /// Captures the exact desktop region directly behind a popup form so
        /// the optical Liquid Glass shader can refract real live content.
        /// Temporarily excludes the popup HWND from capture (no flicker) and
        /// immediately restores normal capture affinity for screenshots.
        /// </summary>
        /// <summary>
        /// Keeps the popup excluded from screen capture while live Liquid Glass
        /// mode is active so BitBlt reads real scrolling content behind the card
        /// instantaneously with zero DwmFlush stalls or flicker.
        /// </summary>
        internal static bool SetCaptureExclusion(Form form, bool exclude)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return false;
            try { return SetWindowDisplayAffinity(form.Handle, exclude ? 0x11u /* WDA_EXCLUDEFROMCAPTURE */ : 0u); }
            catch (EntryPointNotFoundException) { return false; }
            catch (Exception) { return false; }
        }

        internal static Bitmap CaptureBehind(Form form, bool alreadyExcluded = false)
        {
            if (form == null || form.IsDisposed || form.Width < 2 || form.Height < 2) return null;
            Rectangle bounds = form.Bounds;
            bool wasVisible = form.Visible && form.IsHandleCreated;
            IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hbmp = IntPtr.Zero, old = IntPtr.Zero;
            bool tempExcluded = false;
            try
            {
                if (wasVisible && !alreadyExcluded)
                {
                    try { tempExcluded = SetWindowDisplayAffinity(form.Handle, 0x11 /* WDA_EXCLUDEFROMCAPTURE */); }
                    catch (EntryPointNotFoundException) { tempExcluded = false; }
                    if (!tempExcluded) return null;
                    try { DwmFlush(); } catch (Exception) { }
                }
                screenDc = GetDC(IntPtr.Zero);
                if (screenDc == IntPtr.Zero) return null;
                var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    IntPtr dstDc = g.GetHdc();
                    try
                    {
                        if (!BitBlt(dstDc, 0, 0, bounds.Width, bounds.Height, screenDc, bounds.Left, bounds.Top, 0x00CC0020))
                        {
                            bmp.Dispose();
                            return null;
                        }
                    }
                    finally { g.ReleaseHdc(dstDc); }
                }
                return bmp;
            }
            catch (Exception) { return null; }
            finally
            {
                if (old != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, old);
                if (hbmp != IntPtr.Zero) DeleteObject(hbmp);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
                if (tempExcluded && !form.IsDisposed && form.IsHandleCreated)
                {
                    try { SetWindowDisplayAffinity(form.Handle, 0); } catch (Exception) { }
                }
            }
        }

        internal static void PresentLayered(Form form,Bitmap bitmap)
        {
            if(!form.IsHandleCreated||form.IsDisposed)return;
            Layered.GetValue(form,f=>new LayeredPresenter(f)).Present(form,bitmap);
        }

        internal static float DeviceScale(this Control control) { using (var g = control.CreateGraphics()) return Math.Max(1, g.DpiX / 96f); }

        // A DIB copy preserves premultiplied alpha for DWM. GDI TextRenderer / a normal
        // opaque WinForms background would flatten the acrylic backdrop to black.
        internal static void Present(Graphics target, Bitmap bitmap)
        {
            IntPtr hdc = target.GetHdc(), memory = IntPtr.Zero, dib = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                memory = CreateCompatibleDC(hdc);
                var info = new BitmapInfo { Size = 40, Width = bitmap.Width, Height = -bitmap.Height, Planes = 1, Bits = 32 };
                IntPtr bits; dib = CreateDIBSection(hdc, ref info, 0, out bits, IntPtr.Zero, 0);
                if (memory == IntPtr.Zero || dib == IntPtr.Zero) return;
                var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try { CopyMemory(bits, data.Scan0, new UIntPtr((uint)(bitmap.Width * bitmap.Height * 4))); }
                finally { bitmap.UnlockBits(data); }
                old = SelectObject(memory, dib);
                BitBlt(hdc, 0, 0, bitmap.Width, bitmap.Height, memory, 0, 0, 0x00CC0020);
            }
            finally { if (old != IntPtr.Zero) SelectObject(memory, old); if (dib != IntPtr.Zero) DeleteObject(dib); if (memory != IntPtr.Zero) DeleteDC(memory); target.ReleaseHdc(hdc); }
        }

        private static Bitmap _knit;
        private static bool _knitLoaded;
        internal static bool HasKnitTexture { get { LoadKnit();return _knit!=null; } }
        private static void LoadKnit()
        {
            if(_knitLoaded)return;_knitLoaded=true;
            using(var stream=typeof(PopupSurface).Assembly.GetManifestResourceStream("LyricsMeter.soft-knit.png"))
                if(stream!=null)using(var image=Image.FromStream(stream))_knit=new Bitmap(image);
        }
        private static void DrawKnit(Graphics g,RectangleF rect,ThemePalette p,float s,bool backdrop)
        {
            LoadKnit();if(_knit==null)return;
            float tile=236*s;
            using(var attributes=new ImageAttributes())
            {
                var matrix=new ColorMatrix();matrix.Matrix33=backdrop?.18f:.72f;attributes.SetColorMatrix(matrix);
                for(float y=rect.Top;y<rect.Bottom;y+=tile)for(float x=rect.Left;x<rect.Right;x+=tile)
                    g.DrawImage(_knit,Rectangle.Round(new RectangleF(x,y,tile,tile)),0,0,_knit.Width,_knit.Height,GraphicsUnit.Pixel,attributes);
            }
        }

        internal static GraphicsPath Shape(RectangleF r, ThemePalette p, float s)
        {
            if (p.Preset == 5)
            {
                float cut = Math.Min(19*s, r.Height/3); var path = new GraphicsPath();
                path.AddPolygon(new[] { new PointF(r.Left,r.Top), new PointF(r.Right-cut,r.Top), new PointF(r.Right,r.Top+cut), new PointF(r.Right,r.Bottom), new PointF(r.Left,r.Bottom) }); return path;
            }
            if (p.Radius < .5f) { var path = new GraphicsPath(); path.AddRectangle(r); return path; }
            return LiquidGlass.RoundedRect(r, p.Radius*s);
        }

        internal static void Draw(Graphics g, RectangleF rect, ThemePalette p, float s, bool backdrop)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var path = Shape(rect,p,s))
            {
                if (p.Material == PopupMaterial.Glass && !SystemInformation.HighContrast)
                {
                    if (p.Preset == 1)
                    {
                        // Layered frosted & clear Liquid Glass: pairs with the
                        // native compositor acrylic blur behind the HWND (or a
                        // richer frosted fallback when blur is unavailable).
                        LiquidGlass.DrawFrostedGlass(g, rect, p.Radius * s,
                            p.CardTop, p.CardBottom, p.Down, p.Up, p.Light, backdrop, s);
                        return;
                    }
                    int alpha = backdrop ? (int)(p.SurfaceOpacity * 2.15) : 238;
                    Color topTint = Color.FromArgb(Math.Min(255, alpha + 18), p.CardTop);
                    Color botTint = Color.FromArgb(Math.Min(255, alpha + 26), p.CardBottom);
                    LiquidGlass.DrawGlassBody(g, rect, p.Preset == 5 ? 4f * s : p.Radius * s,
                        topTint, botTint, p.Down, p.Up, p.Light, backdrop ? 1.1f : 0.95f, s);
                    return;
                }
                int solidAlpha = backdrop ? (int)(p.SurfaceOpacity*2.55) : 255;
                using (var fill = new LinearGradientBrush(rect,Color.FromArgb(solidAlpha,p.CardTop),Color.FromArgb(solidAlpha,p.CardBottom),80f)) g.FillPath(fill,path);
                var saved = g.Save(); g.SetClip(path);
                if (p.Preset == 4 && !SystemInformation.HighContrast)
                {
                    using (var bloom = new LinearGradientBrush(rect,Color.FromArgb(28,p.Down),Color.FromArgb(21,p.Up),45f)) g.FillPath(bloom,path);
                }
                if (p.Glyph && !SystemInformation.HighContrast)
                    using (var dot = new SolidBrush(Color.FromArgb(28,p.Ink)))
                        for (float y=4*s;y<rect.Bottom;y+=5*s) for(float x=4*s;x<rect.Right;x+=5*s) g.FillEllipse(dot,x,y,.7f*s,.7f*s);
                if (p.Preset == 7 && !SystemInformation.HighContrast)DrawKnit(g,rect,p,s,backdrop);
                g.Restore(saved);
                using (var rim = new LinearGradientBrush(rect,p.RimTop,p.RimBottom,80f))
                using (var pen = new Pen(rim,Math.Max(1,.9f*s))) g.DrawPath(pen,path);
            }
        }

        internal static void Well(Graphics g, RectangleF r, ThemePalette p, float radius, int alpha)
        {
            if(r.Width<1||r.Height<1)return;
            using(var path=LiquidGlass.RoundedRect(r,radius))
            using(var fill=new SolidBrush(Color.FromArgb(alpha,p.Light?Color.White:Color.Black)))
            using(var rim=new Pen(Color.FromArgb(p.Material==PopupMaterial.Glass?65:20,p.Ink),1)) { g.FillPath(fill,path);g.DrawPath(rim,path); }
        }
        internal static void Line(Graphics g, ThemePalette p, float x, float y, float width, bool dashed)
        { using(var pen=new Pen(p.Divider,1)) { if(dashed)pen.DashStyle=DashStyle.Dash;g.DrawLine(pen,x,y,x+width,y); } }
    }
}
