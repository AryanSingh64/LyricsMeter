using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LyricsMeter
{
    // Only the explicit always-on-top mode uses an independent popup.
    internal sealed class TaskbarSurface : Form
    {
        private IntPtr _tray;
        internal IntPtr FrameDc { get; set; }
        internal Size FrameSize { get; set; }
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target,int x,int y,int width,int height,IntPtr source,int sx,int sy,uint operation);
        internal event EventHandler CloseRequested;

        public TaskbarSurface()
        {
            FormBorderStyle = FormBorderStyle.None;
            // WS_EX_TOOLWINDOW keeps the floating widget out of the task switcher.
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr child);
        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

        internal void Attach(IntPtr parent)
        {
            if (IsHandleCreated && _tray == parent && (!Embedded || GetParent(Handle) == parent)) return;
            if (IsHandleCreated) DestroyHandle();
            _tray = parent;
            try
            {
                CreateHandle();
                if (Embedded && GetParent(Handle) != parent)
                {
                    SetParent(Handle, parent);
                    if (GetParent(Handle) != parent) Detach();
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Explorer may have replaced its taskbar between discovery and attachment.
                Detach();
            }
        }

        internal void Detach()
        {
            if (IsHandleCreated) DestroyHandle();
            _tray = IntPtr.Zero;
        }

        internal bool Embedded { get { return _tray != IntPtr.Zero; } }

        internal void SyncFrameSize(Size size)
        {
            // Native layered-window updates can bypass WinForms' cached client bounds.
            if (ClientSize != size) UpdateBounds();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Parent = Embedded ? GetDesktopWindow() : IntPtr.Zero;
                cp.Style = Embedded ? 0x44000000 : unchecked((int)0x84000000);
                cp.ExStyle = 0x08080080 | (Embedded ? 0 : 8);
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE
            if (m.Msg == 0x10) // WM_CLOSE
            {
                if (CloseRequested != null) CloseRequested(this, EventArgs.Empty);
                return;
            }
            if ((m.Msg == 0x317 || m.Msg == 0x318) && m.WParam != IntPtr.Zero && FrameDc != IntPtr.Zero)
            {
                BitBlt(m.WParam,0,0,FrameSize.Width,FrameSize.Height,FrameDc,0,0,0x00CC0020);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
    }

    internal sealed class TaskbarController
    {
        [DllImport("user32.dll")]
        private static extern IntPtr FindWindow(string className, string windowName);
        [DllImport("user32.dll")]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string windowName);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out RECT rect);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        internal bool AlwaysOnTop { get; set; }
        internal Rectangle TrayBounds { get; private set; }
        private Rectangle _placement;
        internal bool AlignLeft { get; set; }

        internal Rectangle ComputePlacement(TaskbarSurface surface, Size size)
        {
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            RECT trayRect;
            if (tray == IntPtr.Zero || !GetWindowRect(tray, out trayRect))
            {
                if (!AlwaysOnTop) surface.Detach();
                if (_placement.IsEmpty) _placement = new Rectangle(Point.Empty, size);
                else _placement = new Rectangle(_placement.Location, size);
                return _placement;
            }

            surface.Attach(AlwaysOnTop ? IntPtr.Zero : tray);
            int trayW = trayRect.Right - trayRect.Left;
            int trayH = trayRect.Bottom - trayRect.Top;
            bool horizontal = trayW >= trayH;
            if (horizontal && trayH > 0) size.Height = Math.Min(size.Height, trayH);

            IntPtr notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
            RECT notifyRect;
            int notifyX = trayW - 254;
            int notifyY = trayH - 194;
            if (notify != IntPtr.Zero && IsWindowVisible(notify) && GetWindowRect(notify, out notifyRect))
            {
                notifyX = notifyRect.Left - trayRect.Left;
                notifyY = notifyRect.Top - trayRect.Top;
            }

            int x, y;
            if (horizontal)
            {
                x = AlignLeft ? trayRect.Left : Math.Max(trayRect.Left, trayRect.Left + notifyX - size.Width - 6);
                y = trayRect.Top + (trayH - size.Height) / 2;
            }
            else
            {
                x = trayRect.Left + (trayW - size.Width) / 2;
                y = AlignLeft ? trayRect.Top + 6 : Math.Max(trayRect.Top, trayRect.Top + notifyY - size.Height - 6);
            }

            TrayBounds = Rectangle.FromLTRB(trayRect.Left, trayRect.Top, trayRect.Right, trayRect.Bottom);
            var point = new Point(x, y);
            var monitor = Screen.FromHandle(tray).Bounds;
            point.X = Math.Max(monitor.Left, Math.Min(point.X, monitor.Right - size.Width));
            point.Y = Math.Max(monitor.Top, Math.Min(point.Y, monitor.Bottom - size.Height));

            if (surface.Embedded) point.Offset(-trayRect.Left, -trayRect.Top);
            _placement = new Rectangle(point, size);
            return _placement;
        }

        internal void Show(TaskbarSurface surface)
        {
            if (!surface.IsHandleCreated || IsWindowVisible(surface.Handle)) return;
            SetWindowPos(surface.Handle, surface.Embedded ? IntPtr.Zero : HWND_TOPMOST,
                0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        internal static bool IsExposed(TaskbarSurface surface)
        {
            if (!surface.IsHandleCreated || !IsWindowVisible(surface.Handle)) return false;
            var center = surface.PointToScreen(new Point(surface.Width / 2, surface.Height / 2));
            IntPtr hit = WindowFromPoint(center);
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            return hit == surface.Handle || GetAncestor(hit, 2) == tray;
        }
    }
}
