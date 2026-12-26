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
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr window, uint cmd);
        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, System.Text.StringBuilder sb, int max);
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOP = IntPtr.Zero;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        internal bool AlwaysOnTop { get; set; }
        internal bool EmbedFallback { get; set; }
        internal Rectangle TrayBounds { get; private set; }
        private Rectangle _placement;
        private bool _lastFallbackState;
        internal bool AlignLeft { get; set; }

        internal Rectangle ComputePlacement(TaskbarSurface surface, Size size)
        {
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            RECT trayRect;
            if (tray == IntPtr.Zero || !GetWindowRect(tray, out trayRect) || (trayRect.Right - trayRect.Left) < 10 || (trayRect.Bottom - trayRect.Top) < 10)
            {
                if (!AlwaysOnTop && !EmbedFallback) surface.Detach();
                AppLog.InfoOncePerMinute("tray_missing", "Taskbar", "Shell_TrayWnd missing or degenerate; waiting for taskbar");
                if (_placement.IsEmpty) _placement = new Rectangle(Point.Empty, size);
                else _placement = new Rectangle(_placement.Location, size);
                return _placement;
            }

            bool wantEmbed = !AlwaysOnTop && !EmbedFallback;
            surface.Attach(wantEmbed ? tray : IntPtr.Zero);
            if (wantEmbed && !surface.Embedded)
            {
                EmbedFallback = true;
                AppLog.Warn("Taskbar", "SetParent to Shell_TrayWnd failed; auto-switching to detached topmost overlay");
                surface.Attach(IntPtr.Zero);
            }
            if (EmbedFallback && !_lastFallbackState)
            {
                _lastFallbackState = true;
                AppLog.Warn("Taskbar", "Running in detached topmost fallback mode");
            }
            else if (!EmbedFallback) _lastFallbackState = false;

            int trayW = trayRect.Right - trayRect.Left;
            int trayH = trayRect.Bottom - trayRect.Top;
            bool horizontal = trayW >= trayH;
            if (horizontal && trayH > 0) size.Height = Math.Min(size.Height, trayH);

            IntPtr notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
            RECT notifyRect;
            int notifyX = Math.Max(size.Width + 6, trayW - 254);
            int notifyY = Math.Max(size.Height + 6, trayH - 194);
            if (notify != IntPtr.Zero && IsWindowVisible(notify) && GetWindowRect(notify, out notifyRect))
            {
                int nx = notifyRect.Left - trayRect.Left;
                int ny = notifyRect.Top - trayRect.Top;
                if (nx > 40 && nx <= trayW) notifyX = nx;
                if (ny > 20 && ny <= trayH) notifyY = ny;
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

        private static bool IsBehindWindow(IntPtr target, IntPtr other)
        {
            if (target == IntPtr.Zero || other == IntPtr.Zero || target == other) return false;
            IntPtr cur = GetWindow(target, 3 /* GW_HWNDPREV */);
            int guard = 0;
            while (cur != IntPtr.Zero && guard++ < 256)
            {
                if (cur == other) return true;
                cur = GetWindow(cur, 3 /* GW_HWNDPREV */);
            }
            return false;
        }

        private static IntPtr GetVisibleSiblingAbove(IntPtr child)
        {
            if (child == IntPtr.Zero) return IntPtr.Zero;
            IntPtr cur = GetWindow(child, 3 /* GW_HWNDPREV */);
            int guard = 0;
            while (cur != IntPtr.Zero && guard++ < 64)
            {
                if (IsWindowVisible(cur))
                {
                    RECT r;
                    if (GetWindowRect(cur, out r) && (r.Right - r.Left) > 0 && (r.Bottom - r.Top) > 0)
                        return cur;
                }
                cur = GetWindow(cur, 3 /* GW_HWNDPREV */);
            }
            return IntPtr.Zero;
        }

        internal string DescribeHit(TaskbarSurface surface)
        {
            if (surface == null || !surface.IsHandleCreated) return "handle=none";
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                var center = surface.PointToScreen(new Point(surface.Width / 2, surface.Height / 2));
                IntPtr hit = WindowFromPoint(center);
                var sb = new System.Text.StringBuilder(64);
                if (hit != IntPtr.Zero) GetClassName(hit, sb, sb.Capacity);
                bool behindTray = !surface.Embedded && IsBehindWindow(surface.Handle, tray);
                IntPtr parent = GetParent(surface.Handle);
                return string.Format("visible={0} embedded={1} fallback={2} behindTray={3} parent=0x{4:X} center={5} hit=0x{6:X}({7}) tray={8}",
                    IsWindowVisible(surface.Handle), surface.Embedded, EmbedFallback, behindTray, parent.ToInt64(), center, hit.ToInt64(), sb, TrayBounds);
            }
            catch (Exception ex) { return "err=" + ex.Message; }
        }

        internal void Show(TaskbarSurface surface)
        {
            if (!surface.IsHandleCreated) return;
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            bool visible = IsWindowVisible(surface.Handle);
            if (!visible)
            {
                SetWindowPos(surface.Handle, surface.Embedded ? HWND_TOP : HWND_TOPMOST,
                    0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                return;
            }
            if (surface.Embedded)
            {
                // Keep embedded widget above Shell_TrayWnd's own child windows
                // (e.g. DesktopWindowXamlSource) without detaching over fullscreen apps.
                IntPtr sibling = GetVisibleSiblingAbove(surface.Handle);
                if (sibling != IntPtr.Zero)
                {
                    RECT cr, sr;
                    if (GetWindowRect(surface.Handle, out cr) && GetWindowRect(sibling, out sr))
                    {
                        Rectangle childRect = Rectangle.FromLTRB(cr.Left, cr.Top, cr.Right, cr.Bottom);
                        Rectangle sibRect = Rectangle.FromLTRB(sr.Left, sr.Top, sr.Right, sr.Bottom);
                        if (childRect.IntersectsWith(sibRect))
                        {
                            SetWindowPos(surface.Handle, HWND_TOP, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                        }
                    }
                }
            }
            else if (tray != IntPtr.Zero && IsBehindWindow(surface.Handle, tray))
            {
                // On Windows 11, clicking the taskbar raises Shell_TrayWnd above
                // existing HWND_TOPMOST windows — hiding AlwaysOnTop widgets behind
                // the taskbar while still floating over fullscreen apps like Discord.
                // Re-raise directly above Shell_TrayWnd using true Z-order check.
                SetWindowPos(surface.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                AppLog.InfoOncePerMinute("reraise_topmost", "Taskbar", "Re-raised AlwaysOnTop widget above Shell_TrayWnd");
            }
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
