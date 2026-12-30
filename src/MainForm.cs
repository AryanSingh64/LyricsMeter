using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Media.Control;
using Microsoft.Win32;

namespace LyricsMeter
{
    public partial class MainForm : Form
    {
        private readonly TaskbarSurface _display = new TaskbarSurface();
        private Size _widgetSize;
        private Point _widgetLocation;
        private int _desiredHeight;
        private Icon _appIcon;
        private enum TaskbarItem { None, Speed, Transport, Lyrics }
        private TaskbarItem _hoverItem;
        private const float HorizontalPadding = 12f;
        private readonly Timer _pauseGrace = new Timer { Interval = 2000 };
        private PlayingMedia _pendingMedia;
        private int _lyricsRevision;
        private Rectangle WidgetBounds { get { return _display.RectangleToScreen(_display.ClientRectangle); } }
        private Rectangle PopupAnchor
        {
            get
            {
                Rectangle widget = WidgetBounds, tray = _taskbar.TrayBounds;
                if (!tray.IsEmpty && tray.Width >= tray.Height && tray.IntersectsWith(widget))
                    return new Rectangle(widget.Left, tray.Top, widget.Width, tray.Height);
                return widget;
            }
        }
        private int PopupGapPixels { get { return (int)Math.Round(_popupGap * _dpiScale); } }
        private const string RUN_KEY = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string PREF_KEY = @"Software\LyricsMeter";
        private const string APP_NAME = "LyricsMeter";
        private const string DISPLAY_NAME = APP_NAME + " v0.4.13";
        // The taskbar widget does not take focus, so menu deactivation alone can miss outside clicks.
        private delegate IntPtr MouseHook(int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int kind, MouseHook callback, IntPtr module, uint thread);
        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string name);
        private MouseHook _outsideClick;
        private IntPtr _hook;
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);

        private void UpdateOutsideClickHook(object sender, EventArgs e)
        {
            bool needed = !Disposing && (_hoverItem == TaskbarItem.Lyrics || _contextMenu.Visible || (_flyout != null && _flyout.Visible)
                || (_musicPopup != null && _musicPopup.Visible) || (_settingsPopup != null && _settingsPopup.Visible));
            if (needed && _hook == IntPtr.Zero)
            {
                _outsideClick = WatchMouseDown;
                _hook = SetWindowsHookEx(14, _outsideClick, GetModuleHandle(null), 0);
            }
            else if (!needed && _hook != IntPtr.Zero) RemoveOutsideClickHook();
            bool anyPopupOpen = (_flyout != null && _flyout.Visible)
                || (_musicPopup != null && _musicPopup.Visible)
                || (_settingsPopup != null && _settingsPopup.Visible);
            if (!anyPopupOpen && _reduceAnimations && _settingsPopup != null && !_settingsPopup.IsDisposed && IsHandleCreated)
            {
                var toDispose = _settingsPopup;
                _settingsPopup = null;
                BeginInvoke((Action)(() =>
                {
                    try { if (!toDispose.IsDisposed) toDispose.Dispose(); } catch (Exception) { }
                    PopupSurface.TrimGlassCacheIfIdle(true);
                }));
            }
        }

        private void RemoveOutsideClickHook()
        {
            if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        private IntPtr WatchMouseDown(int code, IntPtr message, IntPtr data)
        {
            long msg = message.ToInt64();
            // A non-activating taskbar child may never receive WM_MOUSEWHEEL.
            // Consume only wheel input directly over this widget or its lyric label.
            if (code >= 0 && msg == 0x20A && !Disposing && !IsDisposed && !_contextMenu.Visible
                && _lyrics != null && _lyrics.Rows.Length > 1)
            {
                Point point = new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4));
                IntPtr target = WindowFromPoint(point);
                if ((_display.IsHandleCreated && target == _display.Handle &&
                    HitTestItem(_display.PointToClient(point)) == TaskbarItem.Lyrics)
                    || (_musicPopup != null && _musicPopup.IsLyricLabel(target)))
                {
                    int delta = Marshal.ReadInt32(data, 8) >> 16;
                    var track = _lyrics;
                    BeginInvoke((MethodInvoker)(() => { if (track == _lyrics) MoveLyrics(delta); }));
                    return (IntPtr)1;
                }
            }
            if (code >= 0 && (msg == 0x201 || msg == 0x204 || msg == 0x207 || msg == 0x20B) && !Disposing && !IsDisposed)
            {
                Point point = new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4));
                if (_contextMenu.Visible && !ContainsMenuPoint(_contextMenu, point))
                    BeginInvoke((MethodInvoker)(() => _contextMenu.Close(ToolStripDropDownCloseReason.AppClicked)));
                if (!_display.IsHandleCreated || !WidgetBounds.Contains(point))
                {
                    if (_musicPopup != null && _musicPopup.Visible && !_musicPopup.Pinned && !_musicPopup.Bounds.Contains(point))
                        BeginInvoke((MethodInvoker)_musicPopup.Hide);
                    if (_flyout != null && _flyout.Visible && !_flyout.Bounds.Contains(point))
                        BeginInvoke((MethodInvoker)_flyout.Hide);
                    if (_settingsPopup != null && _settingsPopup.Visible && !_settingsPopup.Bounds.Contains(point) && !_settingsPopup.OwnsOpenPopup(point))
                        BeginInvoke((MethodInvoker)_settingsPopup.Hide);
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        private static bool IsComboPopupPoint(Point point)
        {
            IntPtr hit = WindowFromPoint(point);
            if (hit == IntPtr.Zero) return false;
            var sb = new System.Text.StringBuilder(32);
            if (GetClassName(hit, sb, sb.Capacity) <= 0) return false;
            return sb.ToString() == "ComboLBox";
        }

        private static bool ContainsMenuPoint(ToolStripDropDown menu, Point point)
        {
            if (!menu.Visible) return false;
            if (menu.Bounds.Contains(point)) return true;
            foreach (ToolStripItem item in menu.Items)
            {
                var child = item as ToolStripDropDownItem;
                if (child != null && child.HasDropDownItems && ContainsMenuPoint(child.DropDown, point)) return true;
            }
            return false;
        }

        private MusicPopup _musicPopup;
        private int _sectionGap = 8;
        private int _customWidth = 190;
        private bool _autoWidth = true;
        private int _manualRow = -1;
        private double _manualOffset;
        private int _wheelDelta;
        private readonly Timer _marqueeTimer = new Timer { Interval = 45 };
        private readonly Stopwatch _marqueeTime = new Stopwatch();
        private string _displayedLine;
        private readonly ToolStripMenuItem _positionMenu = new ToolStripMenuItem("Position");

        private bool CanReset { get { return _manualRow >= 0 && _lyrics != null && _lyrics.Rows != null &&
            _lyrics.Rows.Length > 0 && _nowPlaying != null; } }
        private float LyricLeft { get { return _showSpeed ? _textRightX + _sectionGap * _dpiScale : HorizontalPadding * _dpiScale; } }
        private float ResetWidth { get { return 23f * _dpiScale; } }
        private const float MinLyricWidth = 90f;
        private const float MaxLyricWidth = 340f;
        private const int HISTORY_LEN = 16;

        private int CurrentLyricIndex()
        {
            if (_lyrics == null || _nowPlaying == null || _lyrics.Rows == null || _lyrics.Rows.Length == 0) return -1;
            if (_manualRow >= 0)
                return _lyrics.Lines.Count > 0
                    ? _lyrics.IndexAt(_nowPlaying.Position.GetValueOrDefault() + _manualOffset)
                    : _manualRow;
            if (_lyrics.Lines.Count > 0) return _lyrics.IndexAt(_nowPlaying.Position);
            // Plain lyrics have no timestamps: spread the rows across the track so
            // the widget still advances instead of freezing on the first line.
            double position = _nowPlaying.Position.GetValueOrDefault();
            double length = _nowPlaying.Duration;
            if (position <= 0 || length <= 0) return 0;
            return Math.Max(0, Math.Min(_lyrics.Rows.Length - 1,
                (int)(position / length * _lyrics.Rows.Length)));
        }

        private string CurrentLyricLine()
        {
            if (_nowPlaying == null) return null;
            int index = CurrentLyricIndex();
            if (index < 0 || _lyrics == null || index >= _lyrics.Rows.Length)
                return _nowPlaying.DisplayTitle;
            return _lyrics.Rows[index];
        }

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool UpdateLayeredWindow(
            IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool DeleteObject(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x; public int y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx; public int cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const uint ULW_ALPHA = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapHeader
        {
            public uint Size;
            public int Width, Height;
            public ushort Planes, BitCount;
            public uint Compression, ImageSize;
            public int XPixelsPerMeter, YPixelsPerMeter;
            public uint ColorsUsed, ImportantColors;
        }
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader header, uint colors,
            out IntPtr pixels, IntPtr section, uint offset);
        private IntPtr _surfaceDc, _surfaceBitmap, _oldSurface;

        private readonly NetworkMonitor _monitor = new NetworkMonitor();
        private readonly TaskbarController _taskbar = new TaskbarController { AlignLeft = true };
        private readonly Timer _timer = new Timer();
        private readonly ContextMenuStrip _contextMenu = new ContextMenuStrip();

        private FlyoutForm _flyout;

        private ToolStripMenuItem _bitsItem;
        private ToolStripMenuItem _startWithWindowsItem;
        private ToolStripMenuItem _sourceMenu;
        private ToolStripMenuItem[] _themeItems;
        private DarkMenuRenderer _menuRenderer;

        // Preferences
        private bool _showTaskbarText = true;
        private bool _showSpeed = true;
        private PlayingMedia _transportMedia;
        private bool _showTransport;
        private bool _transportBusy;
        private int _popupGap = 8;
        private readonly NotifyIcon _trayAccess = new NotifyIcon();
        private bool HasDisplay { get { return _showSpeed || TransportVisible || (_showTaskbarText && _nowPlaying != null); } }
        private readonly MediaMonitor _mediaMonitor = new MediaMonitor();
        private readonly ToolStripMenuItem _nowPlayingItem = new ToolStripMenuItem { Enabled = false, Visible = false };
        private bool _checkingMedia;
        private int _settingsRefreshQueued;
        private bool _renderingTaskbar;
        private PlayingMedia _nowPlaying;
        private readonly ToolStripMenuItem _lyricsItem = new ToolStripMenuItem { Visible = false };
        private readonly StringFormat _lyricFormat = new StringFormat {
            FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter,
            Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
        private System.Threading.CancellationTokenSource _lyricRequest;
        private Lyrics _lyrics;
        private string _cachedSong;
        private Lyrics _cachedLyrics;
        private DateTime _retryLyricsAt;
        private Form _lyricsWindow;

        // Liquid-glass theme + smooth transition state (timers only run while animating).
        private ThemePalette _palette;
        private readonly Timer _animTimer = new Timer { Interval = 33 };
        private readonly Stopwatch _animClock = new Stopwatch();
        private bool _lyricAnimating;
        private string _lyricFromLine, _lyricToLine;
        private double _lyricAnimStart;
        private string _measuredLine;
        private float _measuredWidth = -1f;

        private bool _useBits = false;
        private int _transition;
        private Bitmap _pixelLine;
        private static readonly string[] TransitionNames = { "Instant", "Fade", "Slide", "Spring", "Pop", "Curtain", "Shimmer", "Shift", "Pixel", "Glow reveal" };
        private int _themeIndex = 0;
        private int _lyricsSource;
        private bool _reduceAnimations;
        private bool _isLightTaskbar = false;

        // Cached GDI+ resources (zero per-tick allocations)
        private Bitmap _backBuffer;
        private Graphics _gfx;
        // Cheap change detector: the layered window is only repainted and blitted
        // when something the user can see actually differs, so an idle widget costs
        // almost nothing.

        private Rectangle _lastPosition = Rectangle.Empty;
        private Font _font = DefaultWidgetFont();
        private Font _musicFont = DefaultWidgetFont();

        private static Font DefaultWidgetFont()
        {
            return ThemePalette.MakePointFont(8.25f, false);
        }
        private float _dpiScale = 1.0f;
        private float _lineHeight = 15f;
        private float _textRightX = 76f;

        private readonly StringFormat _rightAlignFormat = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.NoWrap,
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Near
        };

        // Samples for the network details history chart.
        private readonly double[] _downHistory = new double[HISTORY_LEN];
        private readonly double[] _upHistory = new double[HISTORY_LEN];
        private int _historyHead = 0;

        private double _lastUpBps = 0;
        private double _lastDownBps = 0;
        private string _upText = "0.0 KB/s";
        private string _downText = "0.0 KB/s";

        private int SpeedHitWidth
        {
            get
            {
                if (!_showSpeed) return 0;
                if (_nowPlaying == null && !TransportVisible) return _widgetSize.Width;
                return (int)Math.Round((_textRightX + LyricLeft) / 2f);
            }
        }

        // Optional transport strip between the speed and lyric sections. The strip
        // only exists while a song is visible, so every boundary below collapses
        // to the original values when _showTransport is off or no song is up.
        private bool TransportVisible
        {
            get { return _showTransport && _transportMedia != null && _transportMedia.Session != null; }
        }
        private int TransportHitWidth
        {
            get { return TransportVisible ? (int)(86f * _dpiScale) : 0; }
        }
        private int TransportLeft
        {
            get
            {
                if (!TransportVisible) return 0;
                if (_showSpeed) return SpeedHitWidth;
                return 0;
            }
        }
        private int TransportRight { get { return TransportLeft + TransportHitWidth; } }

        private TaskbarItem HitTestItem(Point point)
        {
            if (point.X < 0 || point.Y < 0 || point.X >= _widgetSize.Width || point.Y >= _widgetSize.Height)
                return TaskbarItem.None;
            if (point.X < SpeedHitWidth) return TaskbarItem.Speed;
            if (TransportVisible && point.X < TransportRight) return TaskbarItem.Transport;
            return _nowPlaying == null ? TaskbarItem.None : TaskbarItem.Lyrics;
        }

        private int _hoverTransportCell = -1;

        private void SetHover(TaskbarItem item, int transportCell = -1)
        {
            if (_hoverItem == item && _hoverTransportCell == transportCell) return;
            _hoverItem = item;
            _hoverTransportCell = item == TaskbarItem.Transport ? transportCell : -1;
            UpdateOutsideClickHook(null, EventArgs.Empty);
            RenderLayered();
        }

        public MainForm()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.Manual;
            this.AutoScaleMode = AutoScaleMode.None;

            _marqueeTimer.Tick += (s, e) => RenderLayered();
            _pauseGrace.Tick += (s, e) => {
                _pauseGrace.Stop();
                if (_showTaskbarText) SetNowPlaying(_pendingMedia);
                _pendingMedia = null;
            };
            _display.MouseMove += (s, e) => {
                var item = HitTestItem(e.Location);
                int cell = -1;
                if (item == TaskbarItem.Transport && TransportHitWidth > 0)
                    cell = Math.Max(0, Math.Min(2, (e.X - TransportLeft) * 3 / TransportHitWidth));
                SetHover(item, cell);
            };
            _display.MouseLeave += (s, e) => SetHover(TaskbarItem.None, -1);
            _display.HandleDestroyed += (s, e) => {
                _hoverItem = TaskbarItem.None;
                UpdateOutsideClickHook(s, e);
            };
            _display.MouseWheel += ScrollLyrics;
            _display.MouseClick += (s, e) => {
                if (e.Button == MouseButtons.Right)
                {
                    if (_musicPopup != null && !_musicPopup.Pinned) _musicPopup.Hide();
                    if (_flyout != null) _flyout.Hide();
                    ToggleSettingsPopup();
                    return;
                }
                if (e.Button != MouseButtons.Left) return;
                if(_availableUpdate!=null&&e.X>=_widgetSize.Width-12*_dpiScale&&e.Y<=12*_dpiScale){ShowUpdateNotice(true);return;}
                var item = HitTestItem(e.Location);
                if (item == TaskbarItem.Speed)
                {
                    if (_musicPopup != null && !_musicPopup.Pinned) _musicPopup.Hide();
                    ToggleNetworkPanel();
                    return;
                }
                if (item == TaskbarItem.Transport)
                {
                    int cell = (e.X - TransportLeft) * 3 / TransportHitWidth;
                    TransportCommand(Math.Max(0, Math.Min(2, cell)));
                    return;
                }
                if (item != TaskbarItem.Lyrics) return;
                if (CanReset && e.X >= _widgetSize.Width - ResetWidth)
                {
                    ResetLyrics();
                }
                else
                {
                    if (_flyout != null) _flyout.Hide();
                    if (_musicPopup == null)
                    {
                        _musicPopup = new MusicPopup();
                        _musicPopup.SetReduceAnimations(_reduceAnimations);
                        _musicPopup.ResetLyricsRequested += ResetLyrics;
                        _musicPopup.ApplyTheme(_palette);
                        _musicPopup.VisibleChanged += UpdateOutsideClickHook;
                    }
                    if (_musicPopup.Visible) _musicPopup.Hide();
                    else
                    {
                        _musicPopup.SetLyrics(_lyrics);
                        _musicPopup.SetManualRow(_manualRow, _manualOffset);
                        _musicPopup.Open(this, _nowPlaying, _display.PointToScreen(new Point((int)LyricLeft, 0)), PopupAnchor, PopupGapPixels);
                    }
                }
            };
            MigrateStartupEntry();
            LoadPreferences();
            DetectTaskbarTheme();
            _palette = ThemePalette.For(_themeIndex, _isLightTaskbar);
            _animClock.Start();
            _animTimer.Tick += UiAnimTick;
            _appIcon = LoadAppIcon();
            if (_appIcon != null) this.Icon = _appIcon;
            _display.Cursor = Cursors.Hand;
            _display.Icon = Icon;
            _display.CloseRequested += (s, e) => { _timer.Stop(); Application.Exit(); };
            if(!IsHandleCreated)CreateHandle();
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            UpdateDpiMetrics();
            BuildContextMenu();
            _display.ContextMenuStrip = null;
            _trayAccess.Text = DISPLAY_NAME;
            _trayAccess.Icon = Icon;
            _trayAccess.ContextMenuStrip = _contextMenu;
            _trayAccess.Visible = true;
            _trayAccess.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleSettingsPopup(); };

            _display.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left && HitTestItem(e.Location) == TaskbarItem.Speed) OpenTaskManager(); };
            _display.MouseClick += (s, e) => { if (e.Button == MouseButtons.Middle) ResetStats(); };
            // Initial sampling
            NetworkSpeedSample initialSample = _monitor.GetCurrentSpeed();
            UpdateSampleState(initialSample);

            // Timer (1000ms)
            _timer.Interval = 1000;
            _timer.Tick += Timer_Tick;
            _timer.Start();

            // Initial placement and first render
            PositionWidget(true);
            InitializeUpdates();
            var startupTrim = new Timer { Interval = 2500 };
            startupTrim.Tick += (s, e) =>
            {
                startupTrim.Stop();
                startupTrim.Dispose();
                PopupSurface.TrimGlassCacheIfIdle(_reduceAnimations);
            };
            startupTrim.Start();
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                using (var stream = typeof(MainForm).Assembly.GetManifestResourceStream("LyricsMeter.app.ico"))
                {
                    if (stream != null) return new Icon(stream);
                }
            }
            catch { }
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { return null; }
        }

        // Keep a stable owner for dialogs and timers even while Explorer restarts.
        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            // Always queue onto the stable hidden owner. InvokeRequired is false
            // before a control has a handle and must never authorize background drawing.
            if(IsDisposed||Disposing||!IsHandleCreated)return;
            if(System.Threading.Interlocked.Exchange(ref _settingsRefreshQueued,1)!=0)return;
            try { BeginInvoke((MethodInvoker)(()=> {
                System.Threading.Interlocked.Exchange(ref _settingsRefreshQueued,0);
                ApplySystemPreferences();
            })); }
            catch(InvalidOperationException){System.Threading.Interlocked.Exchange(ref _settingsRefreshQueued,0);}
        }

        private void ApplySystemPreferences()
        {
            if (IsDisposed || Disposing) return;
            DetectTaskbarTheme();
            ApplyThemeGlobally();
        }

        private void DetectTaskbarTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("SystemUsesLightTheme");
                        if (val is int)
                        {
                            _isLightTaskbar = ((int)val) == 1;
                            return;
                        }
                    }
                }
            }
            catch {}
            _isLightTaskbar = false;
        }

        private void GetThemeColors(out Color downAccent, out Color upAccent)
        {
            if (_palette == null) _palette = ThemePalette.For(_themeIndex, _isLightTaskbar);
            downAccent = _palette.Down;
            upAccent = _palette.Up;
        }

        private void UpdateDpiMetrics()
        {
            using (Graphics g = this.CreateGraphics())
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                _dpiScale = g.DpiX / 96.0f;
                if (_dpiScale < 1.0f) _dpiScale = 1.0f;

                SizeF maxSpeedTypo = g.MeasureString("999.9 MB/s", _font, PointF.Empty, StringFormat.GenericTypographic);
                _lineHeight = _font.GetHeight(g);

                float padX = HorizontalPadding * _dpiScale;
                float arrowCol = 8.5f * _dpiScale;
                float textWidth = Math.Max(maxSpeedTypo.Width + 2.0f * _dpiScale, 48.0f * _dpiScale);

                _textRightX = padX + arrowCol + textWidth;
                float totalW = _textRightX + padX;
                if (_nowPlaying != null)
                {
                    totalW = LyricLeft;
                    float lyricWidth = _customWidth * _dpiScale;
                    if (_autoWidth)
                    {
                        // Size the pill to the line currently on screen rather than the
                        // longest row in the song. Long lines stay readable via marquee.
                        string current = CurrentLyricLine();
                        float measured = string.IsNullOrEmpty(current) ? 0f : g.MeasureString(current, _musicFont).Width;
                        lyricWidth = Math.Max(MinLyricWidth * _dpiScale,
                            Math.Min(MaxLyricWidth * _dpiScale, measured));
                    }
                    float available = Math.Max(64f, Screen.PrimaryScreen.Bounds.Width - totalW - 300f * _dpiScale);
                    totalW += Math.Min(available, lyricWidth + padX + (CanReset ? ResetWidth : 0)
                        + (TransportVisible ? TransportHitWidth : 0));
                }

                if (_nowPlaying == null && TransportVisible) totalW = TransportRight + padX;
                float lineStep = _lineHeight * 0.90f;
                _widgetSize.Width = (int)Math.Ceiling(totalW);
                _desiredHeight = (int)Math.Ceiling(Math.Max(48f * _dpiScale,
                    Math.Max(lineStep + _lineHeight, _nowPlaying == null ? 0 : _musicFont.GetHeight(g)) + 9f * _dpiScale));
                _widgetSize.Height = _desiredHeight;
            }

        }

        private void EnsureBackBuffer()
        {
            if (_backBuffer != null && _backBuffer.Size == _widgetSize)
            {
                return;
            }

            ReleaseSurface();
            int w = Math.Max(1, _widgetSize.Width), h = Math.Max(1, _widgetSize.Height);
            var header = new BitmapHeader { Size = (uint)Marshal.SizeOf(typeof(BitmapHeader)), Width = w, Height = -h,
                Planes = 1, BitCount = 32 };
            IntPtr pixels;
            try
            {
                _surfaceDc = CreateCompatibleDC(IntPtr.Zero);
                _surfaceBitmap = CreateDIBSection(_surfaceDc, ref header, 0, out pixels, IntPtr.Zero, 0);
                if (_surfaceDc == IntPtr.Zero || _surfaceBitmap == IntPtr.Zero || pixels == IntPtr.Zero)
                    throw new System.ComponentModel.Win32Exception();
                _oldSurface = SelectObject(_surfaceDc, _surfaceBitmap);
                if (_oldSurface == IntPtr.Zero || _oldSurface == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception();
                _backBuffer = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, pixels);
            }
            catch { ReleaseSurface(); throw; }
            _display.FrameDc = _surfaceDc;_display.FrameSize = _backBuffer.Size;
            _gfx = Graphics.FromImage(_backBuffer);
            _gfx.SmoothingMode = SmoothingMode.AntiAlias;
            _gfx.TextRenderingHint = TextRenderingHint.AntiAlias;
            _gfx.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _gfx.CompositingQuality = CompositingQuality.HighQuality;
        }

        private bool PositionWidget(bool force)
        {
            bool rendered = false;
            if (HasDisplay)
            {
                IntPtr previousHandle = _display.IsHandleCreated ? _display.Handle : IntPtr.Zero;
                Rectangle placement = _taskbar.ComputePlacement(_display, new Size(_widgetSize.Width, _desiredHeight));
                bool sizeChanged = placement.Size != _widgetSize;
                bool moved = placement.Location != _widgetLocation;
                _widgetSize = placement.Size;
                _widgetLocation = placement.Location;
                if (force || sizeChanged || moved || (_display.IsHandleCreated && previousHandle != _display.Handle))
                {
                    RenderLayered();
                    rendered = true;
                }
                _taskbar.Show(_display);
                if (force && _display.IsHandleCreated)
                    SetHover(HitTestItem(_display.PointToClient(Cursor.Position)));
            }
            else
            {
                _display.Detach();
                if (_backBuffer != null) ReleaseSurface();
                _animTimer.Stop();
                _marqueeTimer.Stop();
                _lyricAnimating = false;
                _lyricToLine = null;
            }
            if (_display.IsHandleCreated && _musicPopup != null && _musicPopup.Visible)
                _musicPopup.PositionAt(_display.PointToScreen(new Point((int)LyricLeft, 0)), PopupAnchor, PopupGapPixels);
            return rendered;
        }

        private void ToggleNetworkPanel()
        {
            if (_flyout != null && _flyout.Visible) { _flyout.Hide(); return; }
            if (_flyout == null)
            {
                _flyout = new FlyoutForm();
                _flyout.SetReduceAnimations(_reduceAnimations);
                _flyout.ApplyTheme(_palette);
                _flyout.VisibleChanged += UpdateOutsideClickHook;
            }

            _flyout.PositionAboveWidget(PopupAnchor, PopupGapPixels);
            RenderFlyout();
            if (!_flyout.Visible)
            {
                if (_flyout.Owner != this) _flyout.Owner = this;
                _flyout.Show();
            }
        }

        private SettingsPopup _settingsPopup;

        private SettingsState BuildSettingsState()
        {
            string updateVer = _availableUpdate == null ? null : _availableUpdate.DisplayVersion;
            bool hasSong = _nowPlaying != null && _nowPlaying.HasSong;
            string lyricsAction = !hasSong ? "No song playing"
                : (_lyrics != null ? "View lyrics (" + (_lyrics.Source ?? _lyrics.Provider) + ")" : "Retry lyrics");
            return new SettingsState
            {
                ShowSpeed = _showSpeed,
                ShowTransport = _showTransport,
                ShowLyrics = _showTaskbarText,
                AlwaysOnTop = _taskbar.AlwaysOnTop,
                UseBits = _useBits,
                AlignLeft = _taskbar.AlignLeft,
                ThemeIndex = _themeIndex,
                TransitionIndex = _transition,
                TransitionNames = TransitionNames,
                AutoWidth = _autoWidth,
                CustomWidth = _customWidth,
                SectionGap = _sectionGap,
                PopupGap = _popupGap,
                LyricsSource = _lyricsSource,
                StartWithWindows = IsAutoStartEnabled(),
                ReduceAnimations = _reduceAnimations,
                AutoUpdate = _updateState.Automatic,
                VersionText = "v" + (UpdateClient.Current.Build > 0 ? UpdateClient.Current.ToString(3) : UpdateClient.Current.ToString(2)),
                UpdateVersion = updateVer,
                HasSong = hasSong,
                HasLyrics = _lyrics != null,
                LyricsActionText = lyricsAction
            };
        }

        private void SyncSettingsPopup()
        {
            if (_settingsPopup != null && !_settingsPopup.IsDisposed)
                _settingsPopup.ApplyState(BuildSettingsState());
        }

        private void ToggleSettingsPopup()
        {
            if (_settingsPopup != null && _settingsPopup.Visible) { _settingsPopup.Hide(); return; }
            if (_settingsPopup == null || _settingsPopup.IsDisposed)
            {
                _settingsPopup = new SettingsPopup(_appIcon);
                _settingsPopup.VisibleChanged += UpdateOutsideClickHook;
                _settingsPopup.ModeChanged = (showSpeed, showLyrics) =>
                {
                    _showSpeed = showSpeed;
                    _showTaskbarText = showLyrics;
                    if (!_showSpeed && _flyout != null) _flyout.Hide();
                    if (_showTaskbarText) RefreshMedia();
                    else
                    {
                        _pauseGrace.Stop();
                        _pendingMedia = null;
                        _animTimer.Stop();
                        _marqueeTimer.Stop();
                        _lyricAnimating = false;
                        _lyricToLine = null;
                        SetNowPlaying(null);
                    }
                    SavePreferences();
                    RefreshLayout();
                    SyncSettingsPopup();
                };
                _settingsPopup.AlwaysOnTopChanged = val => { _taskbar.AlwaysOnTop = val; SavePreferences(); RefreshLayout(); };
                _settingsPopup.UseBitsChanged = val => { if (_useBits != val) ToggleBits(); SyncSettingsPopup(); };
                _settingsPopup.AlignLeftChanged = val => { _taskbar.AlignLeft = val; SavePreferences(); RefreshLayout(); };
                _settingsPopup.ThemeChanged = idx => { SelectTheme(idx); SyncSettingsPopup(); };
                _settingsPopup.CustomizeThemeClicked = () => { EditCustomTheme(); SyncSettingsPopup(); };
                _settingsPopup.TransitionChanged = mode =>
                {
                    ClearPixelLine();
                    _transition = mode;
                    _lyricAnimating = false;
                    SavePreferences();
                    RenderLayered();
                };
                _settingsPopup.WidthChanged = (auto, width) =>
                {
                    _autoWidth = auto;
                    _customWidth = Math.Max(60, Math.Min(1600, width));
                    SavePreferences();
                    RefreshLayout();
                };
                _settingsPopup.SectionGapChanged = val => { _sectionGap = Math.Max(0, Math.Min(300, val)); SavePreferences(); RefreshLayout(); };
                _settingsPopup.PopupGapChanged = val => { _popupGap = Math.Max(0, Math.Min(500, val)); SavePreferences(); RefreshLayout(); };
                _settingsPopup.TransportChanged = val =>
                {
                    if (_showTransport == val) return;
                    _showTransport = val;
                    RefreshMedia();
                    SavePreferences();
                    RefreshLayout();
                    SyncSettingsPopup();
                };
                _settingsPopup.ChooseFontClicked = music => { ChooseFont(music); SyncSettingsPopup(); };
                _settingsPopup.RestoreFontsClicked = () => { ApplyFont(true, DefaultWidgetFont()); ApplyFont(false, DefaultWidgetFont()); SavePreferences(); RefreshLayout(); };
                _settingsPopup.SourceChanged = idx => { SelectLyricsSource(idx); SyncSettingsPopup(); };
                _settingsPopup.LyricsActionClicked = () =>
                {
                    if (_lyrics != null) ShowLyrics();
                    else if (_nowPlaying != null && _nowPlaying.HasSong && _lyricRequest == null) LoadLyrics(_nowPlaying, _nowPlaying.SongKey);
                };
                _settingsPopup.ResetStatsClicked = () => ResetStats();
                _settingsPopup.OpenTaskManagerClicked = () => OpenTaskManager();
                _settingsPopup.StartWithWindowsClicked = () => { ToggleStartWithWindows(); SyncSettingsPopup(); };
                _settingsPopup.ReduceAnimationsChanged = val =>
                {
                    _reduceAnimations = val;
                    if (_musicPopup != null && !_musicPopup.IsDisposed) _musicPopup.SetReduceAnimations(val);
                    if (_flyout != null && !_flyout.IsDisposed) _flyout.SetReduceAnimations(val);
                    if (val) PopupSurface.TrimGlassCacheIfIdle(true);
                    SavePreferences();
                    SyncSettingsPopup();
                };
                _settingsPopup.CheckUpdatesClicked = () => CheckUpdates(true);
                _settingsPopup.SendLogsClicked = () => AppLog.SendToDeveloper(this, BuildDiagnosticState());
                _settingsPopup.AutoUpdateChanged = val =>
                {
                    _updateState.Automatic = val;
                    _updateState.Save();
                    if (val) { _updateChecks.Interval = 15000; _updateChecks.Start(); }
                    else { _updateChecks.Stop(); _pendingNotice = false; }
                };
                _settingsPopup.UpdateBadgeClicked = () => ShowUpdateNotice(true);
                _settingsPopup.ExitClicked = () => { _timer.Stop(); Application.Exit(); };
            }
            if (_contextMenu.Visible) _contextMenu.Close();
            if (_flyout != null && _flyout.Visible) _flyout.Hide();
            if (_musicPopup != null && _musicPopup.Visible && !_musicPopup.Pinned) _musicPopup.Hide();
            if (_showTaskbarText && _nowPlaying == null) RefreshMedia();
            _settingsPopup.ApplyState(BuildSettingsState());
            Rectangle anchor = _display.IsHandleCreated ? PopupAnchor : Screen.PrimaryScreen.WorkingArea;
            _settingsPopup.Open(this, anchor, PopupGapPixels);
            // Automatically check for updates silently when opening the main menu (throttled to 60s)
            if (_updateState.Automatic && (DateTime.UtcNow < _updateState.LastCheck || DateTime.UtcNow - _updateState.LastCheck >= TimeSpan.FromSeconds(60)))
                CheckUpdates(false, true);
        }

        private void RenderFlyout()
        {
            if (_flyout == null) return;
            _flyout.Render(
                _palette,
                _lastDownBps,
                _lastUpBps,
                _monitor.PeakDownloadBytesPerSec,
                _monitor.PeakUploadBytesPerSec,
                _monitor.SessionDownloadBytes,
                _monitor.SessionUploadBytes,
                _useBits,
                _downHistory,
                _upHistory,
                _historyHead);
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            RefreshMedia();
            try
            {
                NetworkSpeedSample sample = _monitor.GetCurrentSpeed();
                UpdateSampleState(sample);

                bool rendered = PositionWidget(false);
                if (((_flyout != null && _flyout.Visible) || (_musicPopup != null && _musicPopup.Visible))
                    && !TaskbarController.IsExposed(_display))
                {
                    if (_flyout != null) _flyout.Hide();
                    if (_musicPopup != null && !_musicPopup.Pinned) _musicPopup.Hide();
                }
                if (HasDisplay && !rendered) RenderLayered();

                if (_flyout != null && _flyout.Visible)
                {
                    RenderFlyout();
                }
            }
            catch (Exception ex) { AppLog.Error("Timer_Tick", ex); }
        }

        private string BuildDiagnosticState()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Taskbar:   " + _taskbar.DescribeHit(_display));
            sb.AppendLine(string.Format("Settings:  Speed={0} Lyrics={1} Transport={2} AlwaysOnTop={3} ReduceAnim={4} Theme={5} DPI={6:0.00}",
                _showSpeed, _showTaskbarText, _showTransport, _taskbar.AlwaysOnTop, _reduceAnimations, _themeIndex, _dpiScale));
            sb.AppendLine("Widget:    loc=" + _widgetLocation + " size=" + _widgetSize + " hasDisplay=" + HasDisplay);
            sb.AppendLine("NativeGfx: " + (NativeGfx.IsAvailable ? "LyricsMeterGfx.dll (active)" : "managed fallback"));
            sb.AppendLine("Network:   " + _monitor.DescribeState());
            sb.AppendLine("Media:     " + (_nowPlaying == null ? "none" : ("app=" + (_nowPlaying.AppName ?? "?") + " hasSong=" + _nowPlaying.HasSong + " hasLyrics=" + (_lyrics != null))));
            return sb.ToString();
        }

        private void UpdateSampleState(NetworkSpeedSample sample)
        {
            _lastUpBps = sample.UploadBytesPerSec;
            _lastDownBps = sample.DownloadBytesPerSec;
            _upText = NetworkMonitor.FormatSpeed(_lastUpBps, _useBits);
            _downText = NetworkMonitor.FormatSpeed(_lastDownBps, _useBits);

            _downHistory[_historyHead] = _lastDownBps;
            _upHistory[_historyHead] = _lastUpBps;
            _historyHead = (_historyHead + 1) % HISTORY_LEN;
        }

        private void RenderLayered()
        {
            if(_renderingTaskbar||IsDisposed||Disposing||!IsHandleCreated)return;
            if(InvokeRequired){try{BeginInvoke((MethodInvoker)RenderLayered);}catch(InvalidOperationException){}return;}
            _renderingTaskbar=true;
            try { RenderTaskbarFrame(); }
            finally{_renderingTaskbar=false;}
        }
        private void RenderTaskbarFrame()
        {
            if (this.IsDisposed || !this.IsHandleCreated || !_display.IsHandleCreated) return;
            EnsureBackBuffer();

            Graphics g = _gfx;
            int w = _backBuffer.Width;
            int h = _backBuffer.Height;
            double now = _animClock.Elapsed.TotalSeconds;
            g.Clear(Color.FromArgb(1, 0, 0, 0));
            float padX = HorizontalPadding * _dpiScale;
            if (_hoverItem != TaskbarItem.None && _hoverItem != TaskbarItem.Transport)
            {
                int left = _hoverItem == TaskbarItem.Lyrics ? (TransportVisible ? TransportRight : SpeedHitWidth)
                    : _hoverItem == TaskbarItem.Transport ? TransportLeft : 0;
                int right = _hoverItem == TaskbarItem.Speed ? SpeedHitWidth
                    : _hoverItem == TaskbarItem.Transport ? TransportRight : w;
                var bounds = new RectangleF(left + 1.5f, 2, right - left - 3, h - 4);
                if (bounds.Width > 2 && bounds.Height > 2)
                {
                    Color neutral = _isLightTaskbar ? Color.Black : Color.White;
                    using (var shape = LiquidGlass.RoundedRect(bounds, 5 * _dpiScale))
                    using (var fill = new SolidBrush(Color.FromArgb(24, neutral)))
                    {
                        g.FillPath(fill, shape);
                    }
                }
            }
            if (_showSpeed) DrawSpeeds(g, h, padX);
            if (TransportVisible) DrawTransportStrip(g, h);
            RenderLyrics(g, w, h, padX, now);
            DrawUpdateIndicator(g,w);
            CommitLayeredBitmap(_backBuffer);
        }

        private void DrawSpeeds(Graphics g, int h, float padX)
        {
            float lineStep = _lineHeight * 0.90f;
            float y1 = (h - (lineStep + _lineHeight)) / 2.0f;
            if (y1 < 1f) y1 = 1f;
            float y2 = y1 + lineStep;

            bool upActive = _lastUpBps >= 1024.0;
            bool downActive = _lastDownBps >= 1024.0;
            bool upHigh = _lastUpBps >= 1024.0 * 1024.0;
            bool downHigh = _lastDownBps >= 1024.0 * 1024.0;

            Color downAccent, upAccent;
            GetThemeColors(out downAccent, out upAccent);

            Color taskbarSurface = _isLightTaskbar ? Color.FromArgb(243,243,246) : Color.FromArgb(28,28,32);
            Color upArrowColor = ThemePalette.Readable(upAccent,taskbarSurface,4.5);
            Color downArrowColor = ThemePalette.Readable(downAccent,taskbarSurface,4.5);

            Color upTextColor = GetSpeedTextColor(upActive, upHigh);
            Color downTextColor = GetSpeedTextColor(downActive, downHigh);

            float arrowCenterX = padX + 3.5f * _dpiScale;
            DrawVectorArrow(g, arrowCenterX, y1 + _lineHeight * 0.52f, true, upArrowColor);
            DrawVectorArrow(g, arrowCenterX, y2 + _lineHeight * 0.52f, false, downArrowColor);

            using (SolidBrush upBrush = new SolidBrush(upTextColor))
            using (SolidBrush downBrush = new SolidBrush(downTextColor))
            {
                g.DrawString(_upText, _font, upBrush, _textRightX, y1, _rightAlignFormat);
                g.DrawString(_downText, _font, downBrush, _textRightX, y2, _rightAlignFormat);
            }

        }

        private int _lastRenderedRow = -1;

        private void RenderLyrics(Graphics g, int w, int h, float padX, double now)
        {
            if (_nowPlaying == null)
            {
                _marqueeTimer.Stop();
                _lyricAnimating = false;
                _lyricToLine = null;
                return;
            }

            int index = CurrentLyricIndex();
            _lastRenderedRow = index;
            string line = CurrentLyricLine();

            float lyricStart = LyricLeft + (TransportVisible ? TransportHitWidth : 0f);
            RectangleF area = new RectangleF(lyricStart, 0,
                Math.Max(1f, w - padX - lyricStart - (CanReset ? ResetWidth : 0)), h);
            Color textColor = GetSpeedTextColor(true, false);

            if (_transition == 0)
            {
                _lyricAnimating = false;
                _lyricToLine = line;
            }
            if (line != _lyricToLine)
            {
                ClearPixelLine();
                if (_lyricAnimating)
                {
                    // Mid-transition change: restart from the line that was sliding in.
                    _lyricFromLine = _lyricToLine;
                    _lyricAnimStart = now;
                }
                else
                {
                    _lyricFromLine = _lyricToLine;
                    _lyricAnimStart = now;
                    _lyricAnimating = true;
                    _animTimer.Start();
                }
                _lyricToLine = line;
                _displayedLine = null;
            }

            float overflow = MeasureLine(g, line) - area.Width;
            bool marquee = _autoWidth && overflow > 1f;

            if (_lyricAnimating)
            {
                double progress = (now - _lyricAnimStart) / (_transition >= 3 ? 0.55 : 0.34);
                if (progress >= 1.0)
                {
                    ClearPixelLine();
                    _lyricAnimating = false;
                }
                else
                {
                    float eased = EaseOutCubic((float)progress);
                    float fade = (float)progress * (float)progress * (3f - 2f * (float)progress);
                    float slide = _transition == 2 ? 10f * _dpiScale : 0f;
                    DrawLyricLine(g, _lyricFromLine, textColor, (int)((1f - fade) * 255f), -slide * eased, area);
                    float dy = 0f, scale = 1f;
                    float t = (float)progress;
                    if (_transition == 3) // Spring
                        dy = (float)(Math.Cos(t * Math.PI * 3) * (1 - t) * (1 - t)) * area.Height * 0.65f;
                    else if (_transition == 4) // Pop
                        scale = 1f - (float)(Math.Cos(t * Math.PI * 2) * (1 - t) * (1 - t)) * 0.42f;
                    else if (_transition == 5) // Curtain
                    {
                        var clipped = g.Save();
                        float reveal = area.Width * eased;
                        g.SetClip(new RectangleF(area.X, area.Y, reveal, area.Height), CombineMode.Intersect);
                        DrawLyricLine(g, _lyricToLine, textColor, 255, 0, area);
                        g.Restore(clipped);
                    }
                    if (_transition >= 6) DrawTextEffect(g, line, textColor, area, t);
                    else if (_transition != 5)
                        DrawLyricLine(g, _lyricToLine, textColor, (int)(fade * 255f), slide * (1f - eased), area, dy, scale);
                    _marqueeTimer.Enabled = false;
                }
            }

            if (!_lyricAnimating)
            {
                if (_displayedLine != line)
                {
                    _displayedLine = line;
                    _marqueeTime.Restart();
                }
                _marqueeTimer.Enabled = marquee;
                float offset = 0f;
                if (marquee)
                {
                    float speed = 45f * _dpiScale;
                    double elapsed = _marqueeTime.Elapsed.TotalSeconds % (3.0 + overflow / speed);
                    offset = Math.Min(overflow, (float)Math.Max(0.0, elapsed - 1.5) * speed);
                }
                if (!marquee && overflow > 1f)
                {
                    using (SolidBrush brush = new SolidBrush(textColor))
                    {
                        GraphicsState state = g.Save();
                        g.SetClip(area, CombineMode.Intersect);
                        g.DrawString(line, _musicFont, brush, area, _lyricFormat);
                        g.Restore(state);
                    }
                }
                else DrawLyricLine(g, line, textColor, 255, -offset, area);
            }

            if (CanReset) DrawResetIcon(g, w - ResetWidth, h);
        }

        // The reset marker is drawn as vector art rather than a font glyph: the
        // arrow characters (U+21BA and friends) are missing from Segoe UI, so a
        // DrawString call silently produced an invisible button.
        private void DrawResetIcon(Graphics g, float left, float height)
        {
            float size = Math.Max(10f, 11f * _dpiScale);
            RectangleF box = new RectangleF(left + Math.Max(1f, (ResetWidth - size) / 2f - 1f),
                (height - size) / 2f, size, size);
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;
            float radius = size / 2f;
            Color color = GetSpeedTextColor(true, false);
            if (_hoverItem == TaskbarItem.Lyrics) color = GetSpeedTextColor(true, true);

            SmoothingMode previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                float thickness = Math.Max(1f, 1.15f * _dpiScale);
                using (Pen pen = new Pen(color, thickness))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    // Clockwise loop with a small gap at the top-right for the arrow head.
                    g.DrawArc(pen, box, -5f, 300f);
                }

                double radians = 295.0 * Math.PI / 180.0;
                float px = cx + radius * (float)Math.Cos(radians);
                float py = cy + radius * (float)Math.Sin(radians);
                float tx = -(float)Math.Sin(radians), ty = (float)Math.Cos(radians);
                float nx = -ty, ny = tx;
                float head = size * 0.46f, back = head * 0.30f, wing = head * 0.42f;
                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.FillPolygon(brush, new PointF[]
                    {
                        new PointF(px + tx * head * 0.5f, py + ty * head * 0.5f),
                        new PointF(px - tx * back + nx * wing, py - ty * back + ny * wing),
                        new PointF(px - tx * back - nx * wing, py - ty * back - ny * wing)
                    });
                }
            }
            finally { g.SmoothingMode = previous; }
        }

        // Sleek capsule-grouped taskbar transport controls (prev / play-pause / next)
        // with adaptive frosted pill backing, per-button hover circles, raised
        // center play/pause disc, and crisp rounded vector icons.
        private void DrawTransportStrip(Graphics g, int h)
        {
            if (!TransportVisible) return;
            float s = _dpiScale;
            float left = TransportLeft, width = TransportHitWidth;
            float padX = 4f * s;
            float capH = Math.Min(h - 8f * s, 26f * s);
            float capY = (h - capH) / 2f;
            float capW = Math.Max(30f * s, width - padX * 2f);
            var pill = new RectangleF(left + padX, capY, capW, capH);
            float cy = h / 2f;
            float cell = capW / 3f;
            float glyphSize = Math.Max(8.5f, 9.2f * s);

            Color baseInk = _isLightTaskbar ? Color.FromArgb(24, 28, 36) : Color.FromArgb(246, 248, 255);
            Color accent = _palette != null ? _palette.Down : Color.FromArgb(168, 199, 250);
            bool isDarkBg = !_isLightTaskbar;

            bool prevEnabled = (2 & _transportMask) != 0;
            bool playEnabled = (4 & _transportMask) != 0;
            bool nextEnabled = (8 & _transportMask) != 0;

            SmoothingMode previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                // 1. Subtle frosted translucent capsule housing
                using (var pp = LiquidGlass.RoundedRect(pill, capH * 0.5f))
                using (var pf = new LinearGradientBrush(pill,
                    isDarkBg ? Color.FromArgb(_hoverItem == TaskbarItem.Transport ? 42 : 26, 255, 255, 255)
                             : Color.FromArgb(_hoverItem == TaskbarItem.Transport ? 30 : 18, 0, 0, 0),
                    isDarkBg ? Color.FromArgb(_hoverItem == TaskbarItem.Transport ? 24 : 14, 220, 232, 255)
                             : Color.FromArgb(_hoverItem == TaskbarItem.Transport ? 20 : 10, 0, 0, 0), 90f))
                using (var pr = new Pen(
                    isDarkBg ? Color.FromArgb(_hoverItem == TaskbarItem.Transport ? 88 : 48, 255, 255, 255)
                             : Color.FromArgb(_hoverItem == TaskbarItem.Transport ? 56 : 32, 0, 0, 0), Math.Max(0.8f, s)))
                {
                    g.FillPath(pf, pp);
                    g.DrawPath(pr, pp);
                }

                // 2. Per-button hover / raised play-pause disc
                float btnD = Math.Max(14f, capH - 4f * s);
                for (int i = 0; i < 3; i++)
                {
                    float bx = pill.X + cell * (i + 0.5f);
                    var circle = new RectangleF(bx - btnD / 2f, cy - btnD / 2f, btnD, btnD);
                    bool hov = _hoverItem == TaskbarItem.Transport && _hoverTransportCell == i;
                    bool en = i == 0 ? prevEnabled : i == 1 ? playEnabled : nextEnabled;
                    if (i == 1 && en)
                    {
                        // Soft signature center disc for Play/Pause
                        using (var cf = new SolidBrush(Color.FromArgb(hov ? 105 : 58, isDarkBg ? accent : baseInk)))
                        using (var cr = new Pen(Color.FromArgb(hov ? 160 : 72, isDarkBg ? accent : baseInk), Math.Max(0.8f, 0.9f * s)))
                        { g.FillEllipse(cf, circle); g.DrawEllipse(cr, circle); }
                    }
                    else if (hov && en)
                    {
                        using (var hf = new SolidBrush(Color.FromArgb(isDarkBg ? 48 : 32, baseInk)))
                            g.FillEllipse(hf, circle);
                    }
                }

                // 3. Crisp rounded vector glyphs
                float pCx = pill.X + cell * 0.5f;
                Color pCol = _hoverItem == TaskbarItem.Transport && _hoverTransportCell == 0 ? Color.FromArgb(255, baseInk) : Color.FromArgb(216, baseInk);
                DrawTransportTriangle(g, pCx + glyphSize * 0.28f, cy, glyphSize * 0.88f, true, prevEnabled, pCol);
                DrawTransportBar(g, pCx - glyphSize * 0.44f, cy, glyphSize * 0.88f, prevEnabled, pCol);

                float mCx = pill.X + cell * 1.5f;
                Color mCol = isDarkBg ? Color.White : (_hoverItem == TaskbarItem.Transport && _hoverTransportCell == 1 ? Color.White : baseInk);
                if (_transportPlaying == 1)
                {
                    DrawTransportBar(g, mCx - glyphSize * 0.25f, cy, glyphSize * 0.92f, playEnabled, mCol);
                    DrawTransportBar(g, mCx + glyphSize * 0.25f, cy, glyphSize * 0.92f, playEnabled, mCol);
                }
                else
                {
                    DrawTransportTriangle(g, mCx + 0.8f * s, cy, glyphSize * 0.98f, false, playEnabled, mCol);
                }

                float nCx = pill.X + cell * 2.5f;
                Color nCol = _hoverItem == TaskbarItem.Transport && _hoverTransportCell == 2 ? Color.FromArgb(255, baseInk) : Color.FromArgb(216, baseInk);
                DrawTransportBar(g, nCx + glyphSize * 0.44f, cy, glyphSize * 0.88f, nextEnabled, nCol);
                DrawTransportTriangle(g, nCx - glyphSize * 0.28f, cy, glyphSize * 0.88f, false, nextEnabled, nCol);
            }
            finally { g.SmoothingMode = previous; }
        }

        private void DrawTransportTriangle(Graphics g, float cx, float cy, float size, bool pointingLeft, bool enabled, Color color)
        {
            float half = size / 2f;
            float dx = size * 0.44f;
            Color c = enabled ? color : Color.FromArgb(80, color);
            PointF[] pts = new PointF[]
            {
                pointingLeft ? new PointF(cx + half * 0.58f, cy - half * 0.86f) : new PointF(cx - half * 0.58f, cy - half * 0.86f),
                pointingLeft ? new PointF(cx - dx, cy) : new PointF(cx + dx, cy),
                pointingLeft ? new PointF(cx + half * 0.58f, cy + half * 0.86f) : new PointF(cx - half * 0.58f, cy + half * 0.86f)
            };
            using (var brush = new SolidBrush(c))
            using (var pen = new Pen(c, Math.Max(1f, 1.15f * _dpiScale)))
            {
                pen.LineJoin = LineJoin.Round;
                g.FillPolygon(brush, pts);
                g.DrawPolygon(pen, pts);
            }
        }

        private void DrawTransportBar(Graphics g, float cx, float cy, float size, bool enabled, Color color)
        {
            float w = Math.Max(1.8f, 2.0f * _dpiScale);
            float h = size * 0.96f;
            using (var path = LiquidGlass.RoundedRect(new RectangleF(cx - w / 2f, cy - h / 2f, w, h), w / 2f))
            using (var brush = new SolidBrush(enabled ? color : Color.FromArgb(80, color)))
                g.FillPath(brush, path);
        }

        private void DrawLyricLine(Graphics g, string text, Color color, int alpha, float dx, RectangleF area, float dy = 0f, float scale = 1f)
        {
            if (string.IsNullOrEmpty(text) || alpha <= 0) return;
            if (alpha > 255) alpha = 255;
            float y = (area.Height - _musicFont.GetHeight(g)) / 2f;
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, color)))
            {
                GraphicsState state = g.Save();
                g.SetClip(area, CombineMode.Intersect);
                g.TranslateTransform(area.X + dx, area.Y + area.Height / 2f + dy);
                if (scale != 1f) g.ScaleTransform(scale, scale);
                g.DrawString(text, _musicFont, brush, 0, y - area.Height / 2f);
                g.Restore(state);
            }
        }

        private void ClearPixelLine()
        {
            if (_pixelLine != null) { _pixelLine.Dispose(); _pixelLine = null; }
        }

        private void DrawTextEffect(Graphics g, string line, Color ink, RectangleF area, float t)
        {
            if (string.IsNullOrEmpty(line)) return;
            t = Math.Max(0f, Math.Min(1f, t));
            float width = Math.Max(1, Math.Min(area.Width, MeasureLine(g, line)));
            float y = (area.Height - _musicFont.GetHeight(g)) / 2;
            int alpha = Math.Max(0, Math.Min(255, (int)(255 * EaseOutCubic(t))));
            var state = g.Save();
            g.SetClip(area, CombineMode.Intersect);
            float centerOffset = 0f;
            g.TranslateTransform(area.X + centerOffset, area.Y);
            if (_transition == 6)
            {
                float band = Math.Max(12, width * .3f);
                float center = (width + 2*band)*t - band;
                using (var shine = new LinearGradientBrush(new RectangleF(center - band, 0, 2 * band, area.Height),
                    ink, ink, LinearGradientMode.Horizontal))
                {
                    shine.WrapMode = WrapMode.TileFlipX;
                    using (var baseInk = new SolidBrush(Color.FromArgb(alpha, ink))) g.DrawString(line, _musicFont, baseInk, 0, y);
                    g.SetClip(new RectangleF(center-band, 0, 2*band, area.Height), CombineMode.Intersect);
                    shine.InterpolationColors = new ColorBlend { Positions = new[] { 0f, .5f, 1f },
                        Colors = new[] { Color.FromArgb(alpha, ink), ThemePalette.Readable(_palette.Down,_isLightTaskbar?Color.FromArgb(243,243,246):Color.FromArgb(28,28,32),4.5), Color.FromArgb(alpha, ink) } };
                    g.DrawString(line, _musicFont, shine, 0, y);
                }
            }
            else if (_transition == 7)
            {
                float shift = 1 - EaseOutCubic(t);
                using (var skew = new Matrix(1, 0, -.65f * shift, 1, area.Height * shift, 0))
                using (var brush = new SolidBrush(Color.FromArgb(alpha, ink)))
                {
                    g.MultiplyTransform(skew);
                    g.DrawString(line, _musicFont, brush, 0, y);
                }
            }
            else if (_transition == 8)
            {
                if (_pixelLine == null)
                {
                    _pixelLine = new Bitmap(Math.Max(1, (int)Math.Ceiling(width / 3)), Math.Max(1, (int)Math.Ceiling(area.Height/3)));
                    using (var pixels = Graphics.FromImage(_pixelLine))
                    using (var brush = new SolidBrush(ink))
                    {
                        pixels.ScaleTransform(1f/3, 1f/3);
                        pixels.DrawString(line, _musicFont, brush, 0, y);
                    }
                }
                float reveal = width*t;
                g.SetClip(new RectangleF(reveal, 0, width-reveal, area.Height), CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_pixelLine, new Rectangle(0, 0, _pixelLine.Width*3, _pixelLine.Height*3), 0, 0,
                    _pixelLine.Width, _pixelLine.Height, GraphicsUnit.Pixel);
                // Replace the coarse cells with full-resolution lettering from left to right.
                g.Restore(state);
                state = g.Save();
                g.SetClip(new RectangleF(area.X+centerOffset, area.Y, reveal, area.Height), CombineMode.Intersect);
                DrawLyricLine(g, line, ink, 255, 0, area);
            }
            else
            {
                float edge = width * EaseOutCubic(t);
                g.SetClip(new RectangleF(0, 0, edge, area.Height), CombineMode.Intersect);
                using (var brush = new SolidBrush(ink)) g.DrawString(line, _musicFont, brush, 0, y);
                float tail = Math.Max(8, _musicFont.GetHeight(g));
                g.SetClip(new RectangleF(edge-tail, 0, tail, area.Height), CombineMode.Intersect);
                using (var glow = new SolidBrush(Color.FromArgb(105, _palette.Down)))
                {
                    g.DrawString(line, _musicFont, glow, -1, y);
                    g.DrawString(line, _musicFont, glow, 1, y);
                    g.DrawString(line, _musicFont, glow, 0, y-1);
                }
            }
            g.Restore(state);
        }

        private static float EaseOutCubic(float value)
        {
            return NativeGfx.EaseOutCubic(value);
        }

        private float MeasureLine(Graphics g, string line)
        {
            if (line == _measuredLine && _measuredWidth >= 0f) return _measuredWidth;
            _measuredLine = line;
            _measuredWidth = g.MeasureString(line ?? "", _musicFont).Width;
            return _measuredWidth;
        }

        private void UiAnimTick(object sender, EventArgs e)
        {
            if (!_lyricAnimating)
            {
                _animTimer.Stop();
                return;
            }
            RenderLayered();
        }

        private Color GetSpeedTextColor(bool active, bool high)
        {
            // Popup paper/ink colors cannot be reused on the transparent taskbar.
            Color ink=_isLightTaskbar?Color.FromArgb(20,24,31):Color.FromArgb(250,251,253);
            if(SystemInformation.HighContrast)ink=SystemColors.WindowText;
            return Color.FromArgb(active||high?255:235,ink);
        }

        private void DrawVectorArrow(Graphics g, float cx, float cy, bool up, Color color)
        {
            float halfH = 3.2f * _dpiScale;
            float headW = 2.5f * _dpiScale;
            float headH = 2.2f * _dpiScale;

            using (Pen pen = new Pen(color, 1.35f * _dpiScale))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                g.DrawLine(pen, cx, cy - halfH, cx, cy + halfH);

                if (up)
                {
                    g.DrawLine(pen, cx - headW, cy - halfH + headH, cx, cy - halfH);
                    g.DrawLine(pen, cx + headW, cy - halfH + headH, cx, cy - halfH);
                }
                else
                {
                    g.DrawLine(pen, cx - headW, cy + halfH - headH, cx, cy + halfH);
                    g.DrawLine(pen, cx + headW, cy + halfH - headH, cx, cy + halfH);
                }
            }
        }

        private int _layeredErrorCount;

        private void CommitLayeredBitmap(Bitmap bitmap)
        {
            _gfx.Flush(FlushIntention.Sync);
            var size = new SIZE { cx = bitmap.Width, cy = bitmap.Height };
            var dst = new POINT { x = _widgetLocation.X, y = _widgetLocation.Y };
            var source = new POINT();
            var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            if (!_display.IsHandleCreated) return;
            if (UpdateLayeredWindow(_display.Handle, IntPtr.Zero, ref dst, ref size, _surfaceDc, ref source, 0, ref blend, ULW_ALPHA))
            {
                _layeredErrorCount = 0;
                _display.SyncFrameSize(bitmap.Size);
            }
            else
            {
                int err = Marshal.GetLastWin32Error();
                _layeredErrorCount++;
                if (_layeredErrorCount <= 3 || _layeredErrorCount % 30 == 0)
                    AppLog.Error("UpdateLayeredWindow", string.Format("failed err={0} embedded={1} fallback={2} loc={3} size={4}",
                        err, _display.Embedded, _taskbar.EmbedFallback, _widgetLocation, bitmap.Size));
                if (_display.Embedded && !_taskbar.EmbedFallback)
                {
                    _taskbar.EmbedFallback = true;
                    AppLog.Warn("Taskbar", "Auto-switching to detached topmost overlay after UpdateLayeredWindow failure (err=" + err + ")");
                    try { BeginInvoke((Action)(() => RefreshLayout())); } catch { }
                }
            }
        }

        private void ReleaseSurface()
        {
            _display.FrameDc = IntPtr.Zero;
            _display.FrameSize = Size.Empty;
            if (_gfx != null) { _gfx.Dispose(); _gfx = null; }
            if (_backBuffer != null) { _backBuffer.Dispose(); _backBuffer = null; }
            if (_oldSurface != IntPtr.Zero && _oldSurface != new IntPtr(-1)) SelectObject(_surfaceDc, _oldSurface);
            if (_surfaceBitmap != IntPtr.Zero) DeleteObject(_surfaceBitmap);
            if (_surfaceDc != IntPtr.Zero) DeleteDC(_surfaceDc);
            _oldSurface = _surfaceBitmap = _surfaceDc = IntPtr.Zero;
        }


        private void BuildContextMenu()
        {
            _contextMenu.VisibleChanged += UpdateOutsideClickHook;
            _menuRenderer = new DarkMenuRenderer(_palette);
            _contextMenu.Renderer = _menuRenderer;
            _contextMenu.ShowImageMargin = true;
            // Snapshot the status rows once so polling cannot move an open submenu.
            _contextMenu.Opening += (s, e) => {
                _nowPlayingItem.Available = _nowPlaying != null;
                _lyricsItem.Available = _nowPlaying != null && _nowPlaying.HasSong;
                if (_nowPlaying != null)
                {
                    string text = (_nowPlaying.Description ?? "Media").Replace('\r', ' ').Replace('\n', ' ');
                    _nowPlayingItem.Text = "Now playing: " + (text.Length > 48 ? text.Substring(0, 45) + "..." : text).Replace("&", "&&");
                    _nowPlayingItem.ToolTipText = text;
                }
                UpdateLyricsMenu();
                if (_musicPopup != null && !_musicPopup.Pinned) _musicPopup.Hide();
                if (_flyout != null && _flyout.Visible) _flyout.Hide();
            };

            ToolStripMenuItem titleItem = new ToolStripMenuItem(DISPLAY_NAME) { Enabled = false };
            titleItem.Font = ThemePalette.MakePointFont(9.0f, true);

            ToolStripMenuItem taskbarTextItem = new ToolStripMenuItem("Show lyrics during playback");
            taskbarTextItem.Checked = _showTaskbarText;
            taskbarTextItem.CheckOnClick = true;
            taskbarTextItem.CheckedChanged += (s, e) => {
                _showTaskbarText = taskbarTextItem.Checked;
                SavePreferences();
                if (_showTaskbarText) RefreshMedia();
                else {
                    _pauseGrace.Stop();
                    _pendingMedia = null;
                    _animTimer.Stop();
                    _marqueeTimer.Stop();
                    _lyricAnimating = false;
                    _lyricToLine = null;
                    SetNowPlaying(null);
                }
                RefreshLayout();
            };

            _bitsItem = new ToolStripMenuItem("Show in Bits (Mbps)", null, (s, e) => ToggleBits());
            _bitsItem.Checked = _useBits;

            ToolStripMenuItem themeMenu = new ToolStripMenuItem("Theme");
            string[] themeNames = ThemePalette.Names;
            _themeItems = new ToolStripMenuItem[themeNames.Length];
            for (int i = 0; i < themeNames.Length; i++)
            {
                int idx = i;
                _themeItems[i] = new ToolStripMenuItem(themeNames[i], null, (s, e) => SelectTheme(idx));
                _themeItems[i].Checked = (_themeIndex == i);
                themeMenu.DropDownItems.Add(_themeItems[i]);
            }

            themeMenu.DropDownItems.Add(new ToolStripSeparator());
            themeMenu.DropDownItems.Add("Customize...", null, (s, e) => EditCustomTheme());

            _sourceMenu = new ToolStripMenuItem("Lyrics source");
            for (int i = 0; i < LyricsLookup.SourceNames.Length; i++)
            {
                int idx = i;
                var source = new ToolStripMenuItem(LyricsLookup.SourceNames[i], null, (s, e) => SelectLyricsSource(idx));
                source.Checked = (_lyricsSource == i);
                _sourceMenu.DropDownItems.Add(source);
            }

            ToolStripMenuItem resetItem = new ToolStripMenuItem("Reset Session Stats", null, (s, e) => ResetStats());
            ToolStripMenuItem taskMgrItem = new ToolStripMenuItem("Open Task Manager", null, (s, e) => OpenTaskManager());

            _startWithWindowsItem = new ToolStripMenuItem("Start with Windows", null, (s, e) => ToggleStartWithWindows());
            _startWithWindowsItem.Checked = IsAutoStartEnabled();

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit", null, (s, e) => {
                _timer.Stop();
                Application.Exit();
            });

            _contextMenu.Items.Add(titleItem);
            _contextMenu.Items.Add(new ToolStripSeparator());
            var speedItem = new ToolStripMenuItem("Show speedmeter") { CheckOnClick = true, Checked = _showSpeed };
            speedItem.CheckedChanged += (s, e) => {
                _showSpeed = speedItem.Checked;
                if (!_showSpeed && _flyout != null) _flyout.Hide();
                SavePreferences();
                RefreshLayout();
            };
            var topItem = new ToolStripMenuItem("Always on top") { CheckOnClick = true, Checked = _taskbar.AlwaysOnTop };
            topItem.CheckedChanged += (s, e) => {
                _taskbar.AlwaysOnTop = topItem.Checked;
                SavePreferences();
                RefreshLayout();
            };
            _contextMenu.Items.Add(speedItem);
            _contextMenu.Items.Add(taskbarTextItem);
            _contextMenu.Items.Add(topItem);
            _contextMenu.Items.Add(_nowPlayingItem);
            _lyricsItem.Click += (s, e) => {
                if (_lyrics != null) ShowLyrics();
                else if (_nowPlaying != null && _nowPlaying.HasSong && _lyricRequest == null)
                    LoadLyrics(_nowPlaying, _nowPlaying.SongKey);
            };
            _contextMenu.Items.Add(_lyricsItem);
            _contextMenu.Items.Add(_sourceMenu);
            BuildLayoutMenu();
            _contextMenu.Items.Add(_bitsItem);
            _contextMenu.Items.Add(themeMenu);
            BuildUpdatesMenu();
            _contextMenu.Items.Add(new ToolStripSeparator());
            _contextMenu.Items.Add(resetItem);
            _contextMenu.Items.Add(taskMgrItem);
            _contextMenu.Items.Add(_startWithWindowsItem);
            _contextMenu.Items.Add(new ToolStripMenuItem("Send logs to developer...", null, (s, e) => AppLog.SendToDeveloper(this, BuildDiagnosticState())));
            _contextMenu.Items.Add(new ToolStripSeparator());
            _contextMenu.Items.Add(exitItem);
            foreach (ToolStripItem item in _contextMenu.Items)
            {
                var group = item as ToolStripMenuItem;
                if (group != null && group.HasDropDownItems) group.DropDown.Renderer = _menuRenderer;
            }
        }

        private void SelectLyricsSource(int index)
        {
            if (index < 0 || index >= LyricsLookup.SourceNames.Length) return;
            ++_lyricsRevision;
            _lyricsSource = index;
            LyricsLookup.PreferredSource = index == 0 ? "" : LyricsLookup.SourceNames[index];
            SavePreferences();
            if (_sourceMenu != null)
                for (int i = 0; i < _sourceMenu.DropDownItems.Count; i++)
                    ((ToolStripMenuItem)_sourceMenu.DropDownItems[i]).Checked = (i == index);

            // Drop the cached result and resolve the current track again so the switch
            // takes effect immediately instead of on the next song.
            if (_lyricRequest != null) { _lyricRequest.Cancel(); _lyricRequest = null; }
            _cachedSong = null;
            _cachedLyrics = null;
            _lyrics = null;
            _manualRow = -1;
            _wheelDelta = 0;
            if (_musicPopup != null) _musicPopup.SetLyrics(null);
            UpdateLyricsMenu();
            RefreshLayout();
            if (_nowPlaying != null && _nowPlaying.HasSong) LoadLyrics(_nowPlaying, _nowPlaying.SongKey);
        }

        private void SelectTheme(int idx)
        {
            if (idx < 0 || idx >= _themeItems.Length) return;
            _themeIndex = idx;
            ApplyThemeGlobally();
            SavePreferences();
        }

        private void EditCustomTheme()
        {
            using (var editor = new ThemeEditor(_isLightTaskbar))
                if (editor.ShowDialog() == DialogResult.OK) SelectTheme(8);
        }

        /// <summary>
        /// Rebuilds the palette once and pushes it to every rendered surface in a
        /// single pass so no window is left showing stale colours.
        /// </summary>
        private void ApplyThemeGlobally()
        {
            _palette = ThemePalette.For(_themeIndex, _isLightTaskbar);

            if (_contextMenu != null)
            {
                if (_menuRenderer == null)
                {
                    _menuRenderer = new DarkMenuRenderer(_palette);
                    _contextMenu.Renderer = _menuRenderer;
                }
                else _menuRenderer.SetTheme(_palette);
                _contextMenu.Invalidate(true);
            }
            if (_themeItems != null)
            {
                for (int i = 0; i < _themeItems.Length; i++)
                    _themeItems[i].Checked = (i == _themeIndex);
            }

            if (_musicPopup != null) _musicPopup.ApplyTheme(_palette);
            if (_flyout != null) _flyout.ApplyTheme(_palette);
            ClearPixelLine();
            ApplyLyricsWindowTheme();

            // Finish any in-flight transition instantly; a theme switch must never
            // leave half-drawn glyphs from the previous palette.
            _lyricAnimating = false;
            _lyricFromLine = _lyricToLine;
            _displayedLine = null;
            _marqueeTime.Restart();

            RefreshLayout();
            if (_flyout != null && _flyout.Visible) RenderFlyout();
        }

        private void ResetStats()
        {
            _monitor.ResetSessionStats();
            if (_flyout != null && _flyout.Visible) RenderFlyout();
        }

        private async void RefreshMedia()
        {
            if ((!_showTaskbarText && !_showTransport) || _checkingMedia) return;
            _checkingMedia = true;
            PlayingMedia media = null;
            try { media = await Task.Run(() => _mediaMonitor.GetNowPlayingAsync(_showTransport)); }
            catch (Exception) { media = null; }
            finally { _checkingMedia = false; }
            if (IsDisposed || Disposing) return;
            bool hadControls = TransportVisible;
            _transportMedia = _showTransport ? media : null;
            UpdateTransportPlayState();
            if (_showTaskbarText) ApplyPlaybackSample(media);
            if (hadControls != TransportVisible) RefreshLayout();
        }

        private void ApplyPlaybackSample(PlayingMedia media)
        {
            // A paused session can disappear from the playing list or be replaced by
            // a source-only audio reading. Keep the last position and lyrics together.
            if (_nowPlaying != null && !string.IsNullOrWhiteSpace(_nowPlaying.Title)
                && (media == null || (string.IsNullOrWhiteSpace(media.Title) && media.AppName == _nowPlaying.AppName)))
            {
                _pendingMedia = media;
                if (!_pauseGrace.Enabled) _pauseGrace.Start();
                return;
            }
            _pauseGrace.Stop();
            _pendingMedia = null;
            SetNowPlaying(media);
        }

        private int _transportPlaying = -1; // -1 unknown, 0 paused, 1 playing
        private int _transportMask; // Live read of the session controls: 2 previous, 4 play/pause, 8 next.

        private async void TransportCommand(int index)
        {
            if (_transportBusy || !TransportVisible || (_transportMask & (2 << index)) == 0) return;
            _transportBusy = true;
            var session = _transportMedia.Session;
            try
            {
                var info = session.GetPlaybackInfo();
                IAsyncOperation<bool> action;
                if (index == 0) action = session.TrySkipPreviousAsync();
                else if (index == 1) action = info.Controls.IsPlayPauseToggleEnabled ? session.TryTogglePlayPauseAsync()
                    : info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                        ? session.TryPauseAsync() : session.TryPlayAsync();
                else action = session.TrySkipNextAsync();
                using (var timeout = new System.Threading.CancellationTokenSource(3000))
                {
                    await MediaMonitor.ReadOperationAsync(action, timeout.Token);
                }
            }
            catch (Exception) { }
            finally
            {
                _transportBusy = false;
                UpdateTransportPlayState();
            }
        }

        private void UpdateTransportPlayState()
        {
            if (IsDisposed || Disposing) return;
            int playing = -1, mask = 0;
            try
            {
                if (TransportVisible)
                {
                    var info = _transportMedia.Session.GetPlaybackInfo();
                    playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ? 1 : 0;
                    var controls = info.Controls;
                    if (controls.IsPreviousEnabled) mask |= 2;
                    if (controls.IsPlayPauseToggleEnabled || (playing==1 ? controls.IsPauseEnabled : controls.IsPlayEnabled)) mask |= 4;
                    if (controls.IsNextEnabled) mask |= 8;
                }
            }
            catch (Exception) { playing=-1; mask=0; }
            if (playing==_transportPlaying && mask==_transportMask) return;
            _transportPlaying=playing;
            _transportMask=mask;
            RenderLayered();
        }

        private void ScrollLyrics(object sender, MouseEventArgs e)
        {
            if (_lyrics == null || HitTestItem(e.Location) != TaskbarItem.Lyrics || _lyrics.Rows.Length < 2) return;
            var handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
            MoveLyrics(e.Delta);
        }

        private void ResetLyrics()
        {
            _manualRow = -1;
            _wheelDelta = 0;
            _manualOffset = 0;
            if (_musicPopup != null) _musicPopup.SetManualRow(-1);
            RefreshLayout();
        }

        private void MoveLyrics(int delta)
        {
            _wheelDelta += delta;
            int steps = _wheelDelta / 120;
            _wheelDelta %= 120;
            if (steps == 0) return;
            int row = Math.Max(0, CurrentLyricIndex());
            _manualRow = Math.Max(0, Math.Min(_lyrics.Rows.Length - 1, row - steps));
            // Start the selected line now, preserving the LRC intervals after it.
            // Using playback position also preserves the adjustment across pauses and seeks.
            _manualOffset = _lyrics.Lines.Count > 0
                ? _lyrics.Lines.Keys[_manualRow] - _nowPlaying.Position.GetValueOrDefault() : 0;
            if (_musicPopup != null) _musicPopup.SetManualRow(_manualRow, _manualOffset);
            RefreshLayout();
        }

        private void BuildLayoutMenu()
        {
            var left = new ToolStripMenuItem("Left");
            var right = new ToolStripMenuItem("Right");
            _positionMenu.DropDownItems.AddRange(new ToolStripItem[] { left, right });
            left.Click += (s, e) => { _taskbar.AlignLeft = true; SavePreferences(); RefreshLayout(); };
            right.Click += (s, e) => { _taskbar.AlignLeft = false; SavePreferences(); RefreshLayout(); };
            _positionMenu.DropDownOpening += (s, e) => { left.Checked = _taskbar.AlignLeft; right.Checked = !_taskbar.AlignLeft; };
            _contextMenu.Items.Add(_positionMenu);

            var transition = new ToolStripMenuItem("Lyric transition");
            string[] names = TransitionNames;
            for (int i = 0; i < names.Length; i++)
            {
                int mode = i;
                transition.DropDownItems.Add(names[i], null, (s, e) => {
                    ClearPixelLine();
                    _transition = mode;
                    _lyricAnimating = false;
                    SavePreferences();
                    RenderLayered();
                });
            }
            transition.DropDownOpening += (s, e) => {
                for (int i = 0; i < names.Length; i++) ((ToolStripMenuItem)transition.DropDownItems[i]).Checked = i == _transition;
            };
            _contextMenu.Items.Add(transition);
            _contextMenu.Items.Add("Popup distance from taskbar...", null, (s, e) =>
                EditMeasurement("Popup distance (px)", 0, 500, _popupGap, value => _popupGap = value));
            var gapMenu = new ToolStripMenuItem("Spacing between speed and music...");
            gapMenu.Click += (s, e) => EditMeasurement("Spacing (px)", 0, 300, _sectionGap, value => _sectionGap = value);
            _contextMenu.Items.Add(gapMenu);
            var textMenu = new ToolStripMenuItem("Text appearance");
            textMenu.DropDownItems.Add("Music and lyrics...", null, (s, e) => ChooseFont(true));
            textMenu.DropDownItems.Add("Network speeds...", null, (s, e) => ChooseFont(false));
            textMenu.DropDownItems.Add("Restore default fonts", null, (s, e) => {
                ApplyFont(true, DefaultWidgetFont());
                ApplyFont(false, DefaultWidgetFont());
                SavePreferences();
                RefreshLayout();
            });
            _contextMenu.Items.Add(textMenu);
            var width = new ToolStripMenuItem("Lyrics width");
            var auto = new ToolStripMenuItem("Auto fit");
            var custom = new ToolStripMenuItem("Custom width (px)");
            width.DropDownItems.AddRange(new ToolStripItem[] { auto, custom });
            auto.Click += (s, e) => { _autoWidth = true; SavePreferences(); RefreshLayout(); };
            custom.Click += (s, e) => EditMeasurement("Lyrics width (px)", 60, 1600, _customWidth, value => { _customWidth = value; _autoWidth = false; });
            width.DropDownOpening += (s, e) => { auto.Checked = _autoWidth; custom.Checked = !_autoWidth; };
            _contextMenu.Items.Add(width);
        }

        private void EditMeasurement(string title, int minimum, int maximum, int current, Action<int> apply)
        {
            using (var dialog = new Form { Text = title, Font = SystemFonts.MessageBoxFont, Icon = Icon,
                FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, ClientSize = new Size(228, 94),
                BackColor = _palette.MenuBack, ForeColor = _palette.MenuInk })
            {
                var value = new NumericUpDown { Minimum = minimum, Maximum = maximum,
                    Value = current, Bounds = new Rectangle(12, 12, 204, 28),
                    BackColor = _palette.MenuHover, ForeColor = _palette.MenuInk };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(54, 50, 76, 30) };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(138, 50, 78, 30) };
                dialog.Controls.AddRange(new Control[] { value, ok, cancel });
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                apply((int)value.Value);
                SavePreferences();
                RefreshLayout();
            }
        }

        private static bool SameSong(PlayingMedia a, PlayingMedia b)
        {
            if (a == null || b == null) return a == b;
            if (!a.HasSong || !b.HasSong) return a.HasSong == b.HasSong && a.Source == b.Source && a.Title == b.Title;
            if (a.Source != b.Source) return false;
            return string.Equals(a.Artist, b.Artist, StringComparison.Ordinal)
                && string.Equals(a.Title, b.Title, StringComparison.Ordinal)
                && string.Equals(a.Album, b.Album, StringComparison.Ordinal)
                && Math.Abs(a.Duration - b.Duration) <= 2.0;
        }

        private void SetNowPlaying(PlayingMedia media)
        {
            string key = media == null ? null : media.SongKey;
            bool sameSong = SameSong(_nowPlaying, media);
            bool resize = (_nowPlaying == null) != (media == null) || !sameSong;
            _nowPlaying = media;
            if (_musicPopup != null && _musicPopup.Visible)
            {
                if (media == null || (!_showTaskbarText && !_musicPopup.Pinned)) _musicPopup.Hide();
                else _musicPopup.SetMedia(media);
            }
            if (!sameSong)
            {
                ++_lyricsRevision;
                if (_lyricRequest != null) _lyricRequest.Cancel();
                _lyricRequest = null;
                if (_lyricsWindow != null) _lyricsWindow.Close();
                resize |= _lyrics != null;
                _lyrics = null;
                if (_musicPopup != null) _musicPopup.SetLyrics(null);
                _manualRow = -1;
                _manualOffset = 0;
                _wheelDelta = 0;
                _displayedLine = null;
            }
            if (key != null && _lyrics == null && _lyricRequest == null)
            {
                if (key == _cachedSong && (_cachedLyrics != null || DateTime.UtcNow < _retryLyricsAt))
                {
                    _lyrics = _cachedLyrics;
                    resize |= _lyrics != null;
                    if (_musicPopup != null) _musicPopup.SetLyrics(_lyrics);
                    UpdateLyricsMenu();
                }
                else LoadLyrics(media, key);
            }
            if (resize) RefreshLayout();
            else if (_lyrics != null && CurrentLyricIndex() != _lastRenderedRow) RefreshLayout();
            SyncSettingsPopup();
        }

        private async void LoadLyrics(PlayingMedia media, string key)
        {
            int revision = ++_lyricsRevision;
            string source = LyricsLookup.PreferredSource;
            using (var request = new System.Threading.CancellationTokenSource())
            {
                _lyricRequest = request;
                UpdateLyricsMenu();
                SyncSettingsPopup();
                Lyrics found = null;
                try { found = await Task.Run(() => LyricsLookup.FindAsync(media, request.Token, source)); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { } // Keep the widget available if a provider returns unexpected data.
                finally { if (_lyricRequest == request) _lyricRequest = null; }
                if (request.IsCancellationRequested || IsDisposed || Disposing ||
                    revision != _lyricsRevision || !SameSong(media, _nowPlaying)) return;
                _cachedSong = key;
                _cachedLyrics = _lyrics = found;
                if (_musicPopup != null) _musicPopup.SetLyrics(_lyrics);
                _retryLyricsAt = DateTime.UtcNow.AddSeconds(_lyrics != null ? 300 : 20);
                UpdateLyricsMenu();
                SyncSettingsPopup();
                RefreshLayout();
            }
        }

        private void UpdateLyricsMenu()
        {
            if (!_contextMenu.Visible)
            {
                _lyricsItem.Enabled = _lyricRequest == null;
                _lyricsItem.Text = _lyricRequest != null ? "Finding lyrics..." : _lyrics == null ? "Lyrics unavailable - retry"
                    : "View lyrics (" + (_lyrics.Source ?? _lyrics.Provider) + ")";
            }
            SyncSettingsPopup();
        }

        private void ShowLyrics()
        {
            if (_lyrics == null || _nowPlaying == null) return;
            if (_lyricsWindow != null) { _lyricsWindow.Activate(); return; }
            if (_palette == null) _palette = ThemePalette.For(_themeIndex, _isLightTaskbar);
            _lyricsWindow = new Form { Font = _musicFont, Icon = Icon, Text = _nowPlaying.Description + " | " + _lyrics.Provider,
                Size = new Size(460, 520), StartPosition = FormStartPosition.CenterScreen,
                BackColor = _palette.MenuBack, ForeColor = _palette.MenuInk };
            var text = new TextBox { Multiline = true, Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None,
                ScrollBars = ScrollBars.Vertical, BackColor = _palette.MenuBack, ForeColor = _palette.MenuInk,
                Text = _lyrics.Text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine) };
            _lyricsWindow.Controls.Add(text);
            text.Select(0, 0);
            _lyricsWindow.FormClosed += (s, e) => _lyricsWindow = null;
            if (_lyricsWindow.Owner != this) _lyricsWindow.Owner = this;
            _lyricsWindow.Show();
        }

        private void ApplyLyricsWindowTheme()
        {
            if (_lyricsWindow == null) return;
            _lyricsWindow.BackColor = _palette.MenuBack;
            _lyricsWindow.ForeColor = _palette.MenuInk;
            foreach (Control control in _lyricsWindow.Controls)
            {
                control.BackColor = _palette.MenuBack;
                control.ForeColor = _palette.MenuInk;
            }
        }

        private void RefreshLayout()
        {
            UpdateDpiMetrics();
            PositionWidget(true);
        }

        private void ToggleBits()
        {
            _useBits = !_useBits;
            _bitsItem.Checked = _useBits;
            SavePreferences();
            _upText = NetworkMonitor.FormatSpeed(_lastUpBps, _useBits);
            _downText = NetworkMonitor.FormatSpeed(_lastDownBps, _useBits);
            RenderLayered();
        }

        private void ChooseFont(bool music)
        {
            using (var picker = new FontDialog { Font = music ? _musicFont : _font, MinSize = 6, MaxSize = 32,
                ShowEffects = true, ShowColor = false, FontMustExist = true, AllowVerticalFonts = false })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                ApplyFont(music, (Font)picker.Font.Clone());
                SavePreferences();
                RefreshLayout();
            }
        }

        private void ApplyFont(bool music, Font selected)
        {
            Font previous = music ? _musicFont : _font;
            if (music)
            {
                _musicFont = selected;
                _measuredLine = null;
                _measuredWidth = -1f;
                if (_lyricsWindow != null) _lyricsWindow.Font = selected;
            }
            else _font = selected;
            previous.Dispose();
        }

        private void ReadFont(RegistryKey key, string name, bool music)
        {
            string value = key.GetValue(name) as string;
            if (string.IsNullOrEmpty(value)) return;
            try
            {
                var font = (Font)new FontConverter().ConvertFromInvariantString(value);
                if (font.SizeInPoints >= 6 && font.SizeInPoints <= 32) ApplyFont(music, font);
                else font.Dispose();
            }
            catch (Exception) { } // Recover from an unavailable font or malformed saved style.
        }

        private void LoadPreferences()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PREF_KEY, false) ?? Registry.CurrentUser.OpenSubKey(@"Software\NetSpeedLite", false))
                {
                    if (key != null)
                    {
                        ReadFont(key, "NetworkFont", false);
                        ReadFont(key, "MusicFont", true);
                        _showSpeed = !Equals(key.GetValue("ShowSpeed"), 0);
                        _showTransport = Equals(key.GetValue("TaskbarPlaybackControls"), 1);
                        _taskbar.AlwaysOnTop = Equals(key.GetValue("AlwaysOnTop"), 1);
                        object popup = key.GetValue("PopupGap");
                        if (popup is int) _popupGap = Math.Min(500, Math.Max(0, (int)popup));
                        object gap = key.GetValue("SectionGap");
                        if (gap is int) _sectionGap = Math.Min(300, Math.Max(0, (int)gap));
                        _autoWidth = !Equals(key.GetValue("AutoLyricsWidth"), 0);
                        _taskbar.AlignLeft = !Equals(key.GetValue("TaskbarLeft"), 0);
                        object width = key.GetValue("LyricsWidth");
                        if (width is int) _customWidth = Math.Max(60, Math.Min(1600, (int)width));
                        object text = key.GetValue("ShowTaskbarText");
                        if (text is int) _showTaskbarText = ((int)text) != 0;

                        object bits = key.GetValue("UseBits");
                        if (bits is int) _useBits = ((int)bits) != 0;

                        object transition = key.GetValue("LyricTransition");
                        if (transition is int) _transition = Math.Max(0, Math.Min(TransitionNames.Length - 1, (int)transition));
                        object preset = key.GetValue("PopupPreset");
                        if (preset is int && (int)preset >= 0 && (int)preset < ThemePalette.Names.Length) _themeIndex = (int)preset;
                        else if (key.GetValue("Theme") is int) _themeIndex = ThemePalette.Migrate((int)key.GetValue("Theme"));
                        object source = key.GetValue("LyricsSource");
                        if (source is int)
                        {
                            int s = (int)source;
                            if (s >= 0 && s < LyricsLookup.SourceNames.Length) _lyricsSource = s;
                        }
                        _reduceAnimations = Equals(key.GetValue("ReduceAnimations"), 1);
                    }
                }
            }
            catch {}
            LyricsLookup.PreferredSource = _lyricsSource == 0 ? "" : LyricsLookup.SourceNames[_lyricsSource];
        }

        private void SavePreferences()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(PREF_KEY))
                {
                    if (key != null)
                    {
                        key.SetValue("TaskbarLeft", _taskbar.AlignLeft ? 1 : 0);
                        var converter = new FontConverter();
                        key.SetValue("NetworkFont", converter.ConvertToInvariantString(_font));
                        key.SetValue("MusicFont", converter.ConvertToInvariantString(_musicFont));
                        key.SetValue("ShowSpeed", _showSpeed ? 1 : 0);
                        key.SetValue("TaskbarPlaybackControls", _showTransport ? 1 : 0);
                        key.SetValue("AlwaysOnTop", _taskbar.AlwaysOnTop ? 1 : 0);
                        key.SetValue("PopupGap", _popupGap);
                        key.SetValue("SectionGap", _sectionGap);
                        key.SetValue("AutoLyricsWidth", _autoWidth ? 1 : 0);
                        key.SetValue("LyricsWidth", _customWidth);
                        key.SetValue("ShowTaskbarText", _showTaskbarText ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("UseBits", _useBits ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("LyricTransition", _transition);
                        key.SetValue("PopupPreset", _themeIndex, RegistryValueKind.DWord);
                        key.SetValue("LyricsSource", _lyricsSource, RegistryValueKind.DWord);
                        key.SetValue("ReduceAnimations", _reduceAnimations ? 1 : 0, RegistryValueKind.DWord);
                    }
                }
            }
            catch {}
        }

        private static void OpenTaskManager()
        {
            try { Process.Start("taskmgr.exe"); } catch {}
        }

        private static bool IsScheduledTaskEnabled()
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", "/Query /TN \"" + APP_NAME + "\"")
                {
                    CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null && p.WaitForExit(2500)) return p.ExitCode == 0;
                }
            }
            catch { }
            return false;
        }

        private static bool SetScheduledTask(bool enable)
        {
            try
            {
                string args = enable
                    ? "/Create /TN \"" + APP_NAME + "\" /TR \"\\\"" + Application.ExecutablePath + "\\\"\" /SC ONLOGON /RL LIMITED /F"
                    : "/Delete /TN \"" + APP_NAME + "\" /F";
                var psi = new ProcessStartInfo("schtasks.exe", args)
                {
                    CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null && p.WaitForExit(3500)) return p.ExitCode == 0;
                }
            }
            catch { }
            return false;
        }

        private static void MigrateStartupEntry()
        {
            try
            {
                using (var run = Registry.CurrentUser.OpenSubKey(RUN_KEY, true))
                {
                    if (run == null) return;
                    var old = run.GetValue("NetSpeedLite") as string;
                    bool hadOld = old != null && string.Equals(System.IO.Path.GetFileNameWithoutExtension(old.Trim('"')),
                        "NetSpeedLite", StringComparison.OrdinalIgnoreCase);
                    bool hadCurrent = !string.IsNullOrWhiteSpace(run.GetValue(APP_NAME) as string);
                    if (!hadOld && !hadCurrent) return;
                    // Upgrade HKCU Run entries to a zero-delay ONLOGON Task Scheduler job
                    // to bypass Windows Explorer's 10–30s StartupDelayInMSec throttle.
                    if (SetScheduledTask(true))
                    {
                        run.DeleteValue(APP_NAME, false);
                        run.DeleteValue("NetSpeedLite", false);
                    }
                    else if (hadOld)
                    {
                        if (!hadCurrent) run.SetValue(APP_NAME, "\"" + Application.ExecutablePath + "\"");
                        run.DeleteValue("NetSpeedLite", false);
                    }
                }
            }
            catch (System.UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            catch (System.IO.IOException) { }
        }

        public static bool IsAutoStartEnabled()
        {
            if (IsScheduledTaskEnabled()) return true;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RUN_KEY, false))
                {
                    if (key == null) return false;
                    var command = key.GetValue(APP_NAME) as string;
                    if (string.IsNullOrWhiteSpace(command)) return false;
                    return System.IO.File.Exists(Environment.ExpandEnvironmentVariables(command.Trim().Trim('"')));
                }
            }
            catch {}
            return false;
        }

        public static void SetAutoStart(bool enable)
        {
            bool taskOk = SetScheduledTask(enable);
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RUN_KEY))
                {
                    if (key != null)
                    {
                        if (enable && !taskOk) key.SetValue(APP_NAME, "\"" + Application.ExecutablePath + "\"");
                        else key.DeleteValue(APP_NAME, false);
                    }
                }
            }
            catch {}
        }

        private void ToggleStartWithWindows()
        {
            bool nextState = !IsAutoStartEnabled();
            SetAutoStart(nextState);
            _startWithWindowsItem.Checked = IsAutoStartEnabled();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeUpdates();
                try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch {}
                _trayAccess.Dispose();
                _display.Dispose();
                _pauseGrace.Dispose();
                _mediaMonitor.Dispose();
                _monitor.Dispose();
                RemoveOutsideClickHook();
                if (_musicPopup != null) _musicPopup.Dispose();
                if (_settingsPopup != null) _settingsPopup.Dispose();
                if (_timer != null) { _timer.Stop(); _timer.Dispose(); }
                if (_flyout != null) { _flyout.Dispose(); _flyout = null; }
                ReleaseSurface();
                ClearPixelLine();
                _font.Dispose();
                _musicFont.Dispose();
                if (_lyricRequest != null) _lyricRequest.Cancel();
                _marqueeTimer.Dispose();
                _animTimer.Dispose();
                _lyricFormat.Dispose();
                if (_rightAlignFormat != null) _rightAlignFormat.Dispose();
                if (_contextMenu != null) _contextMenu.Dispose();
                if (_appIcon != null) _appIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
