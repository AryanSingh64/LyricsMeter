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
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr o);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int w, int h, IntPtr source, int sx, int sy, uint op);

        [StructLayout(LayoutKind.Sequential)] private struct AccentPolicy { internal int State, Flags, Color, Animation; }
        [StructLayout(LayoutKind.Sequential)] private struct CompositionAttribute { internal int Attribute; internal IntPtr Data; internal int Size; }
        [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowCompositionAttribute(IntPtr hwnd,ref CompositionAttribute data);

        private static bool AccentBlur(IntPtr handle,bool enabled,ThemePalette theme)
        {
            // Capability-checked Win10/11 compositor blur. Unlike transient acrylic,
            // this retains the live desktop backdrop for no-activate taskbar flyouts.
            IntPtr memory=IntPtr.Zero;
            try
            {
                var policy=new AccentPolicy { State=enabled?4:0, Flags=0, Color=(1<<24)|(theme.CardMid.B<<16)|(theme.CardMid.G<<8)|theme.CardMid.R };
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
            bool want = theme.Material != PopupMaterial.Solid && transparency && DwmIsCompositionEnabled(out composition) == 0 && composition;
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

        internal static void PresentLayered(Form form,Bitmap bitmap)
        {
            if(!form.IsHandleCreated||form.IsDisposed)return;
            IntPtr screen=GetDC(IntPtr.Zero),memory=IntPtr.Zero,dib=IntPtr.Zero,old=IntPtr.Zero;
            try
            {
                memory=CreateCompatibleDC(screen);
                var info=new BitmapInfo { Size=40,Width=bitmap.Width,Height=-bitmap.Height,Planes=1,Bits=32 };
                IntPtr bits;dib=CreateDIBSection(screen,ref info,0,out bits,IntPtr.Zero,0);
                if(memory==IntPtr.Zero||dib==IntPtr.Zero)return;
                var data=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                try{var bytes=new byte[bitmap.Width*bitmap.Height*4];Marshal.Copy(data.Scan0,bytes,0,bytes.Length);Marshal.Copy(bytes,0,bits,bytes.Length);}
                finally{bitmap.UnlockBits(data);}
                old=SelectObject(memory,dib);
                var position=new NativePoint { X=form.Left,Y=form.Top };var size=new NativeSize { Width=bitmap.Width,Height=bitmap.Height };var origin=new NativePoint();var blend=new Blend { Alpha=255,Format=1 };
                UpdateLayeredWindow(form.Handle,IntPtr.Zero,ref position,ref size,memory,ref origin,0,ref blend,2);
            }
            finally { if(old!=IntPtr.Zero)SelectObject(memory,old);if(dib!=IntPtr.Zero)DeleteObject(dib);if(memory!=IntPtr.Zero)DeleteDC(memory);ReleaseDC(IntPtr.Zero,screen); }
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
                try { var bytes = new byte[bitmap.Width * bitmap.Height * 4]; Marshal.Copy(data.Scan0, bytes, 0, bytes.Length); Marshal.Copy(bytes, 0, bits, bytes.Length); }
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
                    int alpha = backdrop ? (int)(p.SurfaceOpacity * 2.15) : 238;
                    Color top = Color.FromArgb(Math.Min(255, alpha + 18), p.CardTop);
                    Color bot = Color.FromArgb(Math.Min(255, alpha + 26), p.CardBottom);
                    LiquidGlass.DrawGlassBody(g, rect, p.Preset == 5 ? 4f * s : p.Radius * s,
                        top, bot, p.Down, p.Up, p.Light, backdrop ? 1.1f : 0.95f, s);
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
