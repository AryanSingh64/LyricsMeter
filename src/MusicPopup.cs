using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace LyricsMeter
{
    internal sealed class MusicPopup : Form
    {
        private Bitmap _artwork;
        private Point _anchor;
        private Rectangle _taskbarBounds;
        private int _popupGap;
        private Rectangle _artBounds, _transportBounds, _lyricBounds;
        private bool _backdrop;
        private float _scale = 1;
        private bool _hasTimeline;
        private int _manualRow = -1;
        private double _manualOffset;
        internal event Action ResetLyricsRequested;
        private Bitmap _cardSurface;
        private Bitmap _glassBackdrop;
        private Point _glassBackdropLoc = new Point(int.MinValue, int.MinValue);
        private long _glassBackdropMs = -100000;
        private bool _preview;
        private Bitmap _toneArtwork;
        private Color _artTone;
        private ThemePalette _surfaceTheme;
        private ThemePalette FrameTheme { get { return _surfaceTheme??_theme; } }
        private ThemePalette _theme = ThemePalette.For(0, false);
        private Color PlayerAccent { get { return _theme.Down; } }
        private readonly bool[] _rejected = new bool[6];
        private int _visibleMask = -1;

        private readonly Label _lyricLine = Caption(false);
        private readonly CardButton _pinButton, _resetButton, _gripButton, _lyricsButton;
        private Lyrics _lyrics;
        private bool _pinned, _dragging, _nordicLyricsOpen, _glassLyricsOpen, _vinylLyricsOpen, _vinylHovered, _vinylShuffle, _vinylDark, _vinylModeHover, _reduceAnimations, _playing;
        private float _vinylExpand; // 0 = compact resting card, 1 = full hovered view
        private float _vinylAngle;  // degrees, 120 deg/sec = 1 rev / 3s
        private float _cyberDiscAngle; // degrees, slow CD rotation
        private float _radioHoverAmt;  // 0 = pure Braun radio, 1 = soft hover readout
        private bool _radioHovered;
        private RectangleF _vinylModeRect;
        private long _vinylHoverLeftMs = -100000;
        private bool _vinylControlsExpanded;
        private const float VinylCanvasW = 336f, VinylCanvasH = 240f;
        private const float VinylCollapsedW = 216f, VinylCollapsedH = 116f;
        private const float VinylExpandedW = 296f, VinylExpandedH = 172f;
        private const float VinylBaseBottom = 228f;
        private const float RadioCanvasSize = 252f;
        private const float CyberCanvasW = 352f, CyberCanvasH = 248f;
        private const float SunsetCanvasW = 328f, SunsetCanvasH = 218f;
        private Point _dragPointer, _dragOrigin;
        private Font _nordicPrevFont, _nordicCurrentFont, _nordicNextFont;
        private float _nordicFontScale;
        private float _progressFraction = -1;
        private string _lyricPrevText = "";
        private long _lyricAnimStartMs = -100000;
        private const double LyricAnimMs = 300.0;
        private bool _nordicHasSnapshot, _nordicTransition;
        private string _nordicShownPrev = "", _nordicShownCur = "", _nordicShownNext = "";
        private string _nordicOldPrev = "", _nordicOldCur = "", _nordicOldNext = "";
        private long _nordicAnimStartMs = -100000;
        private const double NordicAnimMs = 380.0;
        private const float NordicRadius = 30f;

        internal bool Pinned { get { return _pinned; } }

        private static bool IsNordicCard(ThemePalette palette)
        {
            return palette != null && palette.Preset == 3 && palette.Layout == PopupLayout.Editorial;
        }

        private static bool IsLiquidGlassCard(ThemePalette palette)
        {
            return palette != null && palette.Preset == 1 && palette.Material == PopupMaterial.Glass && palette.Layout == PopupLayout.Sidecar;
        }

        private static bool IsVinylCard(ThemePalette palette)
        {
            return palette != null && palette.Preset == 4 && palette.Layout == PopupLayout.Stacked;
        }

        private static bool IsRadioGlyphCard(ThemePalette palette)
        {
            return palette != null && palette.Preset == 2 && palette.Layout == PopupLayout.Console;
        }

        private static bool IsCyberDiscCard(ThemePalette palette)
        {
            return palette != null && palette.Preset == 5 && palette.Layout == PopupLayout.Deck;
        }

        private static bool IsSunsetAnimeCard(ThemePalette palette)
        {
            return palette != null && palette.Preset == 6 && palette.Layout == PopupLayout.Poster;
        }

        internal void SetReduceAnimations(bool reduce)
        {
            if (_reduceAnimations == reduce) return;
            _reduceAnimations = reduce;
            if (reduce)
            {
                _lyricPrevText = "";
                _nordicTransition = false;
                if (IsRadioGlyphCard(_theme)) _radioHoverAmt = _radioHovered ? 1f : 0f;
                if (IsVinylCard(_theme)) { _vinylExpand = _vinylHovered ? 1f : 0f; ApplyVinylLayout(_vinylExpand); }
            }
            SyncGlassCaptureAffinity();
            UpdateAnimation();
            Invalidate(true);
        }

        private static bool LoadVinylDarkPref()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\LyricsMeter"))
                    if (key != null) return Convert.ToInt32(key.GetValue("VinylDark", 0)) != 0;
            }
            catch { }
            return false;
        }

        private static void SaveVinylDarkPref(bool dark)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\LyricsMeter"))
                    if (key != null) key.SetValue("VinylDark", dark ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
            }
            catch { }
        }

        private RectangleF VinylCardRect(float expand)
        {
            float e = Math.Max(0f, Math.Min(1f, expand));
            float w = VinylCollapsedW + (VinylExpandedW - VinylCollapsedW) * e;
            float h = VinylCollapsedH + (VinylExpandedH - VinylCollapsedH) * e;
            float x = (VinylCanvasW - w) * 0.5f;
            float y = VinylBaseBottom - h;
            return new RectangleF(x * _scale, y * _scale, w * _scale, h * _scale);
        }

        private RectangleF VinylTopDiscRect(float expand)
        {
            float e = Math.Max(0f, Math.Min(1f, expand));
            RectangleF card = VinylCardRect(e);
            float d = 128f * _scale;
            float peek = 56f * (1f - e) * _scale;
            return new RectangleF(card.X + (card.Width - d) * 0.5f, card.Y - peek, d, d);
        }

        private RectangleF VinylCornerDiscRect()
        {
            RectangleF card = VinylCardRect(1f);
            float d = 96f * _scale;
            return new RectangleF(card.X - 16f * _scale, card.Y - 24f * _scale, d, d);
        }

        private bool IsPointerOverVinyl()
        {
            if (!Visible || IsDisposed) return false;
            Point local = PointToClient(System.Windows.Forms.Cursor.Position);
            RectangleF card = VinylCardRect(_vinylExpand);
            if (RectangleF.Inflate(card, 6f * _scale, 6f * _scale).Contains(local)) return true;
            if (_vinylExpand < 0.7f)
            {
                if (VinylTopDiscRect(_vinylExpand).Contains(local)) return true;
            }
            else
            {
                if (VinylCornerDiscRect().Contains(local)) return true;
            }
            return false;
        }

        private void WakeVinylHover()
        {
            if (IsRadioGlyphCard(_theme) && !_preview) { _radioHovered = true; UpdateAnimation(); return; }
            if (!IsVinylCard(_theme) || _preview) return;
            _vinylHovered = true;
            _vinylHoverLeftMs = -100000;
            UpdateAnimation();
        }

        internal void ApplyTheme(ThemePalette theme)
        {
            if (theme == null) return;
            _theme = theme;_surfaceTheme=null;
            bool nordic = IsNordicCard(theme), glass = IsLiquidGlassCard(theme), vinyl = IsVinylCard(theme);
            if (!nordic) _nordicLyricsOpen = false;
            if (!glass) _glassLyricsOpen = false;
            if (!vinyl)
            {
                _vinylLyricsOpen = false; _vinylExpand = 0f; _vinylHovered = false; _vinylControlsExpanded = false;
                _tips.SetToolTip(_buttons[0], "Shuffle");
                _tips.SetToolTip(_buttons[4], "Repeat");
                _buttons[0].AccessibleName = "Shuffle";
                _buttons[4].AccessibleName = "Repeat";
            }
            if (!IsRadioGlyphCard(theme)) RadioGlyphCard.ReleaseCache();
            if (!IsCyberDiscCard(theme)) CyberDiscCard.ReleaseCache();
            if (!IsSunsetAnimeCard(theme)) SunsetAnimeCard.ReleaseCache();
            if (!vinyl) VinylCard.ReleaseCache();
            ResetNordicLyricFonts();
            ResetLyricMotion();
            for (int i=0;i<_buttons.Length;i++) { _buttons[i].SetTheme(theme); _buttons[i].ForeColor=theme.Ink; }
            _pinButton.SetTheme(theme); _resetButton.SetTheme(theme); _gripButton.SetTheme(theme); _lyricsButton.SetTheme(theme);
            _title.ForeColor=nordic||glass?Color.White:theme.Layout==PopupLayout.Poster?Color.White:theme.Ink;
            _artist.ForeColor=nordic?Color.FromArgb(228,255,255,255):glass?Color.FromArgb(230,255,255,255):theme.Layout==PopupLayout.Poster?Color.FromArgb(230,Color.White):theme.Muted;
            _lyricLine.ForeColor=nordic||glass?Color.White:theme.Ink;
            _elapsed.ForeColor=_duration.ForeColor=nordic?Color.FromArgb(224,255,255,255):glass?Color.FromArgb(232,255,255,255):theme.Muted;
            _backdrop=PopupSurface.Configure(this,theme);
            SyncGlassCaptureAffinity();
            LayoutPlayer();
            SyncProgressImmediate();
            DropCardSurface(); Invalidate(true);
        }

        private void ResetLyricMotion()
        {
            _lyricPrevText = "";
            _lyricAnimStartMs = -100000;
            _nordicHasSnapshot = false;
            _nordicTransition = false;
            _nordicShownPrev = _nordicShownCur = _nordicShownNext = "";
            _nordicOldPrev = _nordicOldCur = _nordicOldNext = "";
            _nordicAnimStartMs = -100000;
        }

        private void SyncProgressImmediate()
        {
            _progressFraction = _length > 0 ? (float)Math.Max(0, Math.Min(1, _seconds / _length)) : 0f;
        }

        private readonly Label _title = Caption(true), _artist = Caption(false);
        private readonly Label _elapsed = Caption(false), _duration = Caption(false);
        private readonly Panel _progress = new SurfacePanel();
        private readonly TransportButton[] _buttons = new TransportButton[5];
        private readonly ToolTip _tips = new ToolTip();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 500 };
        private readonly System.Windows.Forms.Timer _renderTimer = new System.Windows.Forms.Timer { Interval = 15 };
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        private double _animSeconds, _animAtMs, _playRate, _lastTickMs;
        private int _shownSecond = -1;
        private Bitmap _frameBuffer;
        private PlayingMedia _media;
        private string _artKey;
        private int _artVersion;
        private long _artRevision;
        private Windows.Storage.Streams.IRandomAccessStreamReference _artReference;
        private bool _loadingArt;
        private string _artDigest;
        private DateTime _retryArtAt;
        private bool _busy;
        private double _seconds, _length;
        private TimeSpan _start;

        internal MusicPopup()
        {
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = false;
            BackColor = Color.Black;
            _progress.BackColor = Color.Transparent;
            ClientSize = new Size(292, 306);
            _title.Bounds = new Rectangle(12, 0, 268, 25);
            _artist.Bounds = new Rectangle(12, 25, 268, 20);
            _lyricLine.Bounds = new Rectangle(12, 47, 268, 20);
            _lyricLine.ForeColor = Color.FromArgb(238, 241, 246);
            _lyricLine.Font = new Font("Segoe UI", 8, FontStyle.Italic);
            _elapsed.Bounds = new Rectangle(12, 72, 44, 22);
            _duration.Bounds = new Rectangle(236, 72, 44, 22);
            _progress.Bounds = new Rectangle(61, 72, 170, 22);
            _progress.Paint += PaintProgress;
            _progress.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Command(5, e.X / (double)_progress.Width); };
            _pinButton = new CardButton(CardGlyph.Pin);
            _resetButton = new CardButton(CardGlyph.Reset);
            _gripButton = new CardButton(CardGlyph.Grip) { Cursor = Cursors.SizeAll };
            _lyricsButton = new CardButton(CardGlyph.Lyrics);
            _lyricsButton.Click += (s, e) => ToggleCardLyrics();
            _pinButton.Click += (s, e) => TogglePin();
            _resetButton.Click += (s, e) => { if (_pinned) TogglePin(); else LayoutPlayer(true); };
            _gripButton.MouseDown += (s, e) => {
                if (e.Button != MouseButtons.Left) return;
                if (!_pinned) TogglePin();
                BeginDrag();
            };
            _gripButton.MouseMove += (s, e) => DragTo();
            _gripButton.MouseUp += (s, e) => EndDrag();
            _tips.SetToolTip(_pinButton, "Keep the card in place");
            _tips.SetToolTip(_resetButton, "Return the card above the widget");
            _tips.SetToolTip(_gripButton, "Drag to move the card");
            _tips.SetToolTip(_lyricsButton, "Show lyrics");
            Controls.AddRange(new Control[] { _title, _artist, _lyricLine, _elapsed, _duration, _progress, _pinButton, _resetButton, _gripButton, _lyricsButton });
            HookDrag(this);
            HookDrag(_title);
            HookDrag(_artist);
            HookDrag(_lyricLine);
            _lyricLine.DoubleClick += (s, e) => {
                if (_manualRow >= 0 && ResetLyricsRequested != null) ResetLyricsRequested();
            };
            HookDrag(_elapsed);
            HookDrag(_duration);
            string[] names = { "Shuffle", "Previous", "Play or pause", "Next", "Repeat" };
            string[] icons = { "\uE8B1", "\uE892", "\uE769", "\uE893", "\uE8EE" };
            for (int i = 0; i < names.Length; i++)
            {
                int command = i;
                bool center = i > 0 && i < 4;
                var button = new TransportButton(center, i == 2) { Text = icons[i], AccessibleName = names[i], FlatStyle = FlatStyle.Flat,
                    ForeColor = Color.White, BackColor = Color.Black,
                    Font = new Font("Segoe MDL2 Assets", center ? 14 : 10), UseVisualStyleBackColor = false,
                    Bounds = new Rectangle(13 + i * 55, 222, 44, 44) };
                button.SetTheme(_theme);
                if (i == 2) button.ForeColor = _theme.Down;
                button.FlatAppearance.BorderSize = 0;
                button.Click += (s, e) => {
                    Command(command, 0);
                };
                _tips.SetToolTip(button, names[i]);
                _buttons[i] = button;
                Controls.Add(button);
            }
            _timer.Tick += (s, e) => { if (IsLiquidGlassCard(_theme)) RefreshGlassBackdrop(false); RefreshPlayer(); };
            _renderTimer.Tick += (s, e) => OnRenderTick();
            VisibleChanged += (s, e) => {
                _timer.Enabled = Visible && !_preview;
                UpdateAnimation();
                if (Visible) { _glassOpenBloom = !_reduceAnimations ? 1f : 0f; return; }
                EndDrag();
                ++_artVersion;
                _artKey = null;
                _artReference = null;
                _artDigest = null;
                _loadingArt = false;
                _media = null;
                DropCardSurface();
                if (_cardSurface != null) { _cardSurface.Dispose(); _cardSurface = null; }
                DropGlassBackdrop();
                _glassHoverAmt = 0f;
                _glassHoverActive = false;
                _glassRippleAmp = 0f;
                _glassRippleT = 1f;
                _glassOpenBloom = 0f;
                _wasGlassHovered = false;
                PopupSurface.TrimGlassCacheIfIdle(true);
                _glassExcluded = false;
                if (IsHandleCreated) PopupSurface.SetCaptureExclusion(this, false);
                RadioGlyphCard.ReleaseCache();
                CyberDiscCard.ReleaseCache();
                SunsetAnimeCard.ReleaseCache();
                VinylCard.ReleaseCache();
                if (_frameBuffer != null) { _frameBuffer.Dispose(); _frameBuffer = null; }
                if (_artwork != null) { _artwork.Dispose(); _artwork = null; }
            };
            KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape) Hide();
                if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) {
                    if (_progress.Enabled && _length > 0) Command(5, Math.Max(0, Math.Min(1, (_seconds + (e.KeyCode == Keys.Left ? -5 : 5)) / _length)));
                }
            };
            ((PopupLabel)_lyricLine).WrapLines=true;
            ((PopupLabel)_artist).WrapLines=true;
            _progress.TabStop = true; _progress.AccessibleName = "Track position";
            foreach(Control control in Controls)
            {
                control.GotFocus+=(s,e)=>Invalidate();
                control.LostFocus+=(s,e)=>Invalidate();
                control.MouseEnter+=(s,e)=>WakeVinylHover();
            }
            MouseEnter+=(s,e)=>WakeVinylHover();
            _vinylDark = LoadVinylDarkPref();
            MouseMove += (s, e) => {
                if (!IsVinylCard(_theme)) return;
                bool over = _vinylModeRect.Contains(e.Location);
                if (over != _vinylModeHover)
                {
                    _vinylModeHover = over;
                    Cursor = over ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
            };
            MouseLeave += (s, e) => {
                if (_vinylModeHover) { _vinylModeHover = false; Cursor = Cursors.Default; Invalidate(); }
            };
            MouseClick += (s, e) => {
                if (e.Button != MouseButtons.Left) return;
                if (!_reduceAnimations && !SystemInformation.HighContrast)
                {
                    _glassRipplePos = new PointF(e.X, e.Y);
                    _glassRippleT = 0f;
                    _glassRippleAmp = 1f;
                    UpdateAnimation();
                }
                if (IsVinylCard(_theme) && _vinylModeRect.Contains(e.Location))
                {
                    _vinylDark = !_vinylDark;
                    SaveVinylDarkPref(_vinylDark);
                    ApplyVinylLayout(_vinylExpand);
                    Invalidate(true);
                    return;
                }
                if (IsRadioGlyphCard(_theme) && _length > 0 && _progress.Enabled)
                {
                    RectangleF dial = RadioGlyphCard.DialRect(new RectangleF(4f * _scale, 4f * _scale, ClientSize.Width - 8f * _scale, ClientSize.Height - 8f * _scale), _scale);
                    if (dial.Contains(e.Location))
                    {
                        float f = (e.X - (dial.X + 18f * _scale)) / Math.Max(1f, dial.Width - 36f * _scale);
                        Command(5, Math.Max(0.0, Math.Min(1.0, f)));
                    }
                }
            };
            ApplyTheme(_theme);
        }

        protected override CreateParams CreateParams
        { get { var cp=base.CreateParams;cp.ExStyle|=0x00080080;return cp; } }
        protected override bool ShowWithoutActivation { get { return _preview; } }

        protected override void OnHandleCreated(EventArgs e)
        { base.OnHandleCreated(e); _backdrop=PopupSurface.Configure(this,_theme); }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if(m.Msg==0x31E) { _backdrop=PopupSurface.Configure(this,_theme);DropCardSurface();Invalidate(true); }
            if(m.Msg==0x2E0 && _pinButton!=null) { LayoutPlayer();Invalidate(true); }
        }
        protected override void OnPaintBackground(PaintEventArgs e) {}
        private bool _composing;
        private bool _buildingSurface;
        protected override void OnPaint(PaintEventArgs e)
        {
            if(_composing)return;
            EnsureSurface();if(_cardSurface==null)return;
            EnsureFrame();if(_frameBuffer==null)return;
            _composing=true;
            try
            {
                using(var g=Graphics.FromImage(_frameBuffer))
                {
                    g.CompositingMode=CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(_cardSurface,0,0);
                    g.CompositingMode=CompositingMode.SourceOver;
                    g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    if(!_dragging&&!_reduceAnimations&&!SystemInformation.HighContrast&&(_glassHoverAmt>0.008f||_glassRippleAmp>0.008f||_glassOpenBloom>0.008f))
                    {
                        float fxR = IsNordicCard(_theme) ? NordicRadius * _scale : IsVinylCard(_theme) ? 16f * _scale : _theme.Radius * _scale;
                        LiquidGlass.DrawThemeFxNative(g,_frameBuffer,new RectangleF(.5f,.5f,Width-1,Height-1),fxR,
                            _glassHoverPos,_glassHoverAmt,_glassRipplePos,_glassRippleT,_glassRippleAmp,_glassOpenBloom,_glassVel.X,_glassVel.Y,_scale,_theme);
                    }
                    if(IsVinylCard(_theme))
                    {
                        float eAmt = _vinylExpand;
                        RectangleF card = VinylCardRect(eAmt);
                        if(eAmt < 0.98f)
                            VinylCard.DrawVinylDisc(g, VinylTopDiscRect(eAmt), _artwork, _vinylAngle, Math.Max(0f, 1f - eAmt * 1.15f), _scale);
                        VinylCard.DrawCardBase(g, card, 16f * _scale, _scale, _vinylDark);
                        float wellPad = 12f * _scale;
                        float wellY = card.Y + (eAmt * 80f + (1f - eAmt) * 26f) * _scale;
                        float wellH = (16f + 8f * eAmt) * _scale;
                        VinylCard.DrawProgressWell(g, new RectangleF(card.X + wellPad, wellY, Math.Max(8f, card.Width - wellPad * 2f), wellH), _scale, _vinylDark);
                        if(eAmt > 0.08f)
                        {
                            float dAlpha = Math.Max(0f, Math.Min(1f, (eAmt - 0.08f) / 0.6f));
                            VinylCard.DrawVinylDisc(g, VinylCornerDiscRect(), _artwork, _vinylAngle, dAlpha, _scale);
                        }
                        if(_vinylLyricsOpen && eAmt > 0.7f && _theme.ShowLyrics)
                        {
                            using(var lp = LiquidGlass.RoundedRect(new RectangleF(card.X + 12f * _scale, card.Y + 10f * _scale, card.Width - 24f * _scale, 64f * _scale), 10f * _scale))
                            using(var lb = new SolidBrush(_vinylDark ? Color.FromArgb(245, 34, 34, 46) : Color.FromArgb(245, 245, 250, 255)))
                                g.FillPath(lb, lp);
                        }
                        VinylCard.DrawModeIcon(g, _vinylModeRect, _vinylDark, _vinylModeHover, _scale);
                    }
                    else if(IsRadioGlyphCard(_theme))
                    {
                        var body = new RectangleF(4f * _scale, 4f * _scale, ClientSize.Width - 8f * _scale, ClientSize.Height - 8f * _scale);
                        RadioGlyphCard.DrawBody(g, body, _artwork, ProgressFraction(), _radioHoverAmt, _scale);
                        if(_theme.ShowLyrics && !string.IsNullOrWhiteSpace(_lyricLine.Text) && !_lyricBounds.IsEmpty)
                        {
                            var lr = new RectangleF(_lyricBounds.X - 6f * _scale, _lyricBounds.Y - 2f * _scale, _lyricBounds.Width + 12f * _scale, _lyricBounds.Height + 4f * _scale);
                            using(var lp = LiquidGlass.RoundedRect(lr, 8f * _scale))
                            using(var lf = new SolidBrush(Color.FromArgb(198, 248, 249, 252)))
                            using(var lrPen = new Pen(Color.FromArgb(128, 194, 198, 206), Math.Max(0.8f, _scale)))
                            { g.FillPath(lf, lp); g.DrawPath(lrPen, lp); }
                        }
                    }
                    else if(IsCyberDiscCard(_theme))
                    {
                        CyberDiscCard.DrawCard(g, ClientSize, _artwork, _title.Text, _artist.Text, _theme.ShowLyrics ? _lyricLine.Text : "", ProgressFraction(), _cyberDiscAngle, _scale);
                    }
                    else if(IsSunsetAnimeCard(_theme))
                    {
                        SunsetAnimeCard.DrawCard(g, ClientSize, _artwork, _scale);
                    }
                    else if(IsNordicCard(_theme))
                    {
                        DrawNordicVisualiser(g);
                        if(_nordicLyricsOpen)DrawNordicLyrics(g);
                    }
                    foreach(Control control in Controls)
                    {
                        if(!control.Visible)continue;
                        var saved=g.Save();g.TranslateTransform(control.Left,control.Top);g.SetClip(control.ClientRectangle);
                        var label=control as Label;var transport=control as TransportButton;var card=control as CardButton;
                        if(label!=null)
                        {
                            if(control==_lyricLine)DrawLyricLine(g,label);else DrawLabel(g,label);
                        }
                        else if(transport!=null)transport.DrawFace(g);
                        else if(card!=null)card.DrawGlyph(g);
                        else if(control==_progress)PaintProgress(control,new PaintEventArgs(g,control.ClientRectangle));
                        g.Restore(saved);
                    }
                }
                PopupSurface.PresentLayered(this,_frameBuffer);
            }
            finally{_composing=false;}
        }
        private void DrawLyricLine(Graphics g,Label label)
        {
            if(_lyricPrevText.Length==0||_lyricPrevText==label.Text)
            {
                _lyricPrevText="";
                DrawLabel(g,label);
                return;
            }
            double raw=(_clock.ElapsedMilliseconds-_lyricAnimStartMs)/LyricAnimMs;
            float t=(float)Math.Max(0.0,Math.Min(1.0,raw));
            if(t>=1f)
            {
                _lyricPrevText="";
                DrawLabel(g,label);
                return;
            }
            float ease=1f-(1f-t)*(1f-t)*(1f-t);
            float rise=Math.Max(10f*_scale,label.Height*.78f);
            var state=g.Save();
            try
            {
                g.SetClip(new RectangleF(0,-rise,label.Width,label.Height+rise*2f),CombineMode.Replace);
                DrawLabelAt(g,label,_lyricPrevText,-rise*ease,(int)Math.Round(255*(1f-ease)));
                DrawLabelAt(g,label,label.Text,rise*(1f-ease),(int)Math.Round(255*ease));
            }
            finally { g.Restore(state); }
        }
        private static void DrawLabel(Graphics g,Label label)
        {
            DrawLabelAt(g,label,label.Text,0f,255);
        }
        private static void DrawLabelAt(Graphics g,Label label,string text,float dy,int alpha)
        {
            if(text==null||alpha<=0)return;
            var caption=label as PopupLabel;bool wrap=caption!=null&&caption.WrapLines;
            var popup=label.Parent as MusicPopup;
            bool shadow=popup!=null&&IsLiquidGlassCard(popup._theme);
            float shadowDy=dy+(shadow?Math.Max(0.8f,1.0f*popup._scale):0f);
            Color baseInk=CaptionColor(label);
            int inkAlpha=(int)Math.Max(0,Math.Min(255,Math.Round(baseInk.A*alpha/255.0)));
            Color inkColor=Color.FromArgb(inkAlpha,baseInk.R,baseInk.G,baseInk.B);
            int shadeAlpha=(int)Math.Max(0,Math.Min(255,Math.Round(90*alpha/255.0)));
            using(var format=new StringFormat { Trimming=wrap?StringTrimming.EllipsisWord:StringTrimming.EllipsisCharacter,
                FormatFlags=wrap?0:StringFormatFlags.NoWrap,LineAlignment=StringAlignment.Center,
                Alignment=label.TextAlign==ContentAlignment.MiddleRight?StringAlignment.Far:label.TextAlign==ContentAlignment.MiddleCenter?StringAlignment.Center:StringAlignment.Near })
            using(var ink=new SolidBrush(inkColor))
            {
                if(!wrap)
                {
                    if(shadow)using(var shade=new SolidBrush(Color.FromArgb(shadeAlpha,0,0,0)))
                        g.DrawString(text,label.Font,shade,new RectangleF(0,shadowDy,label.ClientRectangle.Width,label.ClientRectangle.Height),format);
                    g.DrawString(text,label.Font,ink,new RectangleF(0,dy,label.ClientRectangle.Width,label.ClientRectangle.Height),format);
                    return;
                }
                float size=label.Font.Size;
                Font fitted=null;
                try
                {
                    while(size>label.Font.Size*.84f&&g.MeasureString(text,fitted??label.Font,new SizeF(label.Width,10000),format).Height>label.Height)
                    {size-=.5f;if(fitted!=null)fitted.Dispose();fitted=new Font(label.Font.FontFamily,size,label.Font.Style,GraphicsUnit.Pixel);}
                    Font active=fitted??label.Font;
                    if(shadow)using(var shade=new SolidBrush(Color.FromArgb(shadeAlpha,0,0,0)))
                        g.DrawString(text,active,shade,new RectangleF(0,shadowDy,label.Width,label.Height),format);
                    g.DrawString(text,active,ink,new RectangleF(0,dy,label.Width,label.Height),format);
                }
                finally{if(fitted!=null)fitted.Dispose();}
            }
        }
        private static Color CaptionColor(Label label)
        {
            var popup=label.Parent as MusicPopup;if(popup==null)return label.ForeColor;
            if(IsNordicCard(popup._theme)||IsLiquidGlassCard(popup._theme)||IsCyberDiscCard(popup._theme)||IsSunsetAnimeCard(popup._theme))
            {
                if(label==popup._title||label==popup._lyricLine)return IsSunsetAnimeCard(popup._theme)?SunsetAnimeCard.CreamFrame:Color.White;
                if(label==popup._artist)return IsCyberDiscCard(popup._theme)?Color.FromArgb(228,216,204,255):IsSunsetAnimeCard(popup._theme)?Color.FromArgb(236,255,222,190):Color.FromArgb(228,255,255,255);
                if(label==popup._elapsed||label==popup._duration)return IsSunsetAnimeCard(popup._theme)?Color.FromArgb(232,255,226,184):Color.FromArgb(224,255,255,255);
            }
            if(IsVinylCard(popup._theme))
            {
                if(label==popup._title)return popup._vinylDark?VinylCard.DarkInk:VinylCard.Zinc900;
                if(label==popup._lyricLine)return popup._vinylDark?VinylCard.DarkInk:VinylCard.Zinc900;
                return popup._vinylDark?VinylCard.DarkMuted:VinylCard.Zinc600;
            }
            if(IsRadioGlyphCard(popup._theme))
            {
                if(label==popup._title||label==popup._lyricLine)return Color.FromArgb(24,26,30);
                return Color.FromArgb(90,94,102);
            }
            bool onArt=popup._theme.Layout==PopupLayout.Poster&&popup._theme.ShowArt&&(label==popup._title||label==popup._artist);
            if(onArt)return Color.White;
            if(label==popup._artist||label==popup._elapsed||label==popup._duration)return popup.FrameTheme.Muted;
            return popup.FrameTheme.Ink;
        }
        private Color ArtworkSurface()
        {
            if(_artwork==null)return _theme.CardMid;
            if(!ReferenceEquals(_toneArtwork,_artwork))
            {
                _toneArtwork=_artwork;long r=0,g=0,b=0;int n=0;
                for(int y=_artwork.Height*2/3;y<_artwork.Height;y+=Math.Max(1,_artwork.Height/10))
                    for(int x=0;x<_artwork.Width;x+=Math.Max(1,_artwork.Width/8))
                    {Color c=_artwork.GetPixel(x,y);r+=c.R;g+=c.G;b+=c.B;n++;}
                _artTone=n>0?Color.FromArgb((int)(r/n),(int)(g/n),(int)(b/n)):_theme.CardMid;
            }
            return ThemePalette.Mix(_theme.CardMid,_artTone,.65,255);
        }
        private static void FadeArtwork(Bitmap bitmap,int fadeRows)
        {
            fadeRows=Math.Max(1,Math.Min(bitmap.Height,fadeRows));int first=bitmap.Height-fadeRows;
            var data=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadWrite,PixelFormat.Format32bppPArgb);
            try
            {
                if (NativeGfx.IsAvailable)
                {
                    NativeGfx.gfx_fade_artwork_rows(data.Scan0, bitmap.Width, bitmap.Height, data.Stride, fadeRows);
                    return;
                }
                int rowLen = bitmap.Width * 4;
                byte[] rowBuf = new byte[rowLen];
                for (int y = first; y < bitmap.Height; y++)
                {
                    float t = (y - first) / (float)Math.Max(1, fadeRows - 1), opacity = 1 - t * t * (3 - 2 * t);
                    IntPtr rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                    System.Runtime.InteropServices.Marshal.Copy(rowPtr, rowBuf, 0, rowLen);
                    for (int i = 0; i < rowLen; i++) rowBuf[i] = (byte)Math.Round(rowBuf[i] * opacity);
                    System.Runtime.InteropServices.Marshal.Copy(rowBuf, 0, rowPtr, rowLen);
                }
            }
            finally{bitmap.UnlockBits(data);}
        }

        private void EnsureFrame()
        {
            if(_frameBuffer!=null&&_frameBuffer.Size==ClientSize)return;
            if(_frameBuffer!=null){_frameBuffer.Dispose();_frameBuffer=null;}
            if(ClientSize.Width<1||ClientSize.Height<1)return;
            _frameBuffer=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format32bppPArgb);
        }

        private void EnsureSurface()
        {
            if(_buildingSurface||ClientSize.Width<1||ClientSize.Height<1)return;
            if(_cardSurface!=null&&_cardSurface.Size==ClientSize&&!_surfaceDirty)return;
            _buildingSurface=true;
            _surfaceDirty=false;
            var next = (_cardSurface != null && _cardSurface.Size == ClientSize)
                ? _cardSurface
                : new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format32bppPArgb);
            try
            {
            using(var g=Graphics.FromImage(next))
            {
                g.Clear(Color.Transparent);g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                var surface=_theme.Layout==PopupLayout.Poster?_theme.OnSurface(ArtworkSurface()):_theme;
                _surfaceTheme=surface;
                RectangleF frameRect=new RectangleF(.5f,.5f,Width-1,Height-1);
                bool nordic=IsNordicCard(_theme);
                if(IsVinylCard(_theme)||IsRadioGlyphCard(_theme)||IsCyberDiscCard(_theme)||IsSunsetAnimeCard(_theme))
                {
                    _surfaceTheme = _theme;
                }
                else if(nordic)
                {
                    // The cover card paints its own larger-radius silhouette; skip
                    // the preset surface so no light-theme corner peeks outside it.
                    using(var nordicClip=LiquidGlass.RoundedRect(frameRect,NordicRadius*_scale))g.SetClip(nordicClip);
                    DrawNordicBackground(g,frameRect);
                }
                else if(IsLiquidGlassCard(_theme)&&!SystemInformation.HighContrast)
                {
                    float glassR = _theme.Radius * _scale;
                    if(_reduceAnimations)
                    {
                        LiquidGlass.DrawCrystalGlass(g,frameRect,glassR,Color.FromArgb(182,232,255),Color.FromArgb(206,186,255),_theme.Light,_scale,false);
                    }
                    else
                    {
                        if(_glassBackdrop==null||_glassBackdrop.Size!=ClientSize)RefreshGlassBackdrop(true);
                        if(_glassLensReady&&_glassBackdrop!=null&&_glassBackdrop.Size==ClientSize)
                        {
                            g.CompositingMode=CompositingMode.SourceCopy;
                            g.DrawImageUnscaled(_glassBackdrop,0,0);
                            g.CompositingMode=CompositingMode.SourceOver;
                        }
                        else
                        {
                            LiquidGlass.DrawLiquidGlassLens(g,next,_glassBackdrop,frameRect,glassR,_theme.Light,_scale);
                        }
                    }
                    using(var cardClip=LiquidGlass.RoundedRect(frameRect,glassR))g.SetClip(cardClip);
                }
                else
                {
                PopupSurface.Draw(g,frameRect,surface,_scale,_backdrop);
                using(var cardClip=PopupSurface.Shape(frameRect,_theme,_scale))g.SetClip(cardClip);
                }
                if(!nordic&&!IsVinylCard(_theme)&&!IsRadioGlyphCard(_theme)&&!IsCyberDiscCard(_theme)&&!IsSunsetAnimeCard(_theme))
                {
                if(_artBounds.Width>0&&_artBounds.Height>0)
                {
                    RectangleF art=_artBounds;
                    var saved=g.Save();
                    bool knit=_theme.Preset==7;
                    if(IsLiquidGlassCard(_theme))
                    {
                        // Soft ambient shadow under the cover tile for gentle depth
                        // without creating a harsh dark box.
                        var shadowRect=new RectangleF(art.X,art.Y+2.5f*_scale,art.Width,art.Height);
                        using(var shadowPath=LiquidGlass.RoundedRect(shadowRect,14f*_scale))
                        using(var shadowBrush=new LinearGradientBrush(RectangleF.Inflate(shadowRect,3f*_scale,3f*_scale),Color.FromArgb(52,6,12,24),Color.FromArgb(24,6,12,24),90f))
                            g.FillPath(shadowBrush,shadowPath);
                    }
                    if(knit) { g.TranslateTransform(art.X+art.Width/2,art.Y+art.Height/2);g.RotateTransform(-4);art=new RectangleF(-art.Width/2,-art.Height/2,art.Width,art.Height); }
                    if(knit)
                    {
                        using(var paper=new SolidBrush(Color.White))g.FillRectangle(paper,RectangleF.Inflate(art,4*_scale,4*_scale));
                    }
                    using(var path=ArtShape(art))
                    {
                        g.SetClip(path,CombineMode.Intersect);
                        if(_artwork!=null)
                        {
                            bool blended=_theme.Layout==PopupLayout.Poster||_theme.Layout==PopupLayout.Classic;
                            bool contain=_theme.Layout==PopupLayout.Stacked||_theme.Layout==PopupLayout.Classic;
                            float ratio=contain?Math.Min(art.Width/_artwork.Width,art.Height/_artwork.Height):Math.Max(art.Width/_artwork.Width,art.Height/_artwork.Height);
                            float aw=_artwork.Width*ratio,ah=_artwork.Height*ratio;
                            if(blended)
                            {
                                using(var layer=new Bitmap(Math.Max(1,(int)art.Width),Math.Max(1,(int)art.Height),PixelFormat.Format32bppPArgb))
                                {
                                    using(var painter=Graphics.FromImage(layer))
                                    {
                                        painter.InterpolationMode=InterpolationMode.HighQualityBicubic;
                                        painter.DrawImage(_artwork,new RectangleF((art.Width-aw)/2,(art.Height-ah)/2,aw,ah));
                                        if(_theme.Layout==PopupLayout.Poster)
                                            using(var scrim=new LinearGradientBrush(new Rectangle(0,0,layer.Width,layer.Height),Color.FromArgb(3,Color.Black),Color.FromArgb(115,Color.Black),90f))painter.FillRectangle(scrim,0,0,layer.Width,layer.Height);
                                    }
                                    FadeArtwork(layer,(int)((_theme.Layout==PopupLayout.Poster?84:42)*_scale));
                                    g.DrawImageUnscaled(layer,(int)art.X,(int)art.Y);
                                }
                            }
                            else g.DrawImage(_artwork,new RectangleF(art.X+(art.Width-aw)/2,art.Y+(art.Height-ah)/2,aw,ah));
                            if(_theme.Glyph)PaintDither(g,_artwork,Rectangle.Round(art));
                        }
                        else
                        {
                            using(var fill=new LinearGradientBrush(art,ThemePalette.Mix(_theme.CardMid,_theme.Down,.15,255),ThemePalette.Mix(_theme.CardMid,_theme.Up,.1,255),45f))g.FillRectangle(fill,art);
                            using(var font=new Font("Segoe UI Symbol",26*_scale,FontStyle.Regular,GraphicsUnit.Pixel))
                            using(var ink=new SolidBrush(_theme.Muted))
                            using(var format=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center })g.DrawString("\u266B",font,ink,art,format);
                        }
                        if(_theme.Layout==PopupLayout.Poster||_theme.Layout==PopupLayout.Classic)
                        {
                            var top=new RectangleF(art.X,art.Y,art.Width,Math.Min(44*_scale,art.Height));
                            using(var shade=new LinearGradientBrush(top,Color.FromArgb(125,Color.Black),Color.Transparent,90f))g.FillRectangle(shade,top);
                        }
                        if(IsLiquidGlassCard(_theme))
                        {
                            // Crisp hairline edge ring framing the album cover.
                            using(var artRim=new Pen(Color.FromArgb(72,255,255,255),Math.Max(1f,1f*_scale)))
                                g.DrawPath(artRim,path);
                        }
                    }
                    g.Restore(saved);
                }
                if(IsLiquidGlassCard(_theme))
                {
                    // Layered clear-glass sub-panels create depth over the frosted card.
                    LiquidGlass.DrawClearPanel(g,_transportBounds,Math.Min(19f*_scale,_transportBounds.Height/2f),_theme.Light,_scale);
                    if(_glassLyricsOpen&&_theme.ShowLyrics)
                    {
                        RectangleF drawer=RectangleF.Inflate(_lyricBounds,2f*_scale,2f*_scale);
                        LiquidGlass.DrawClearPanel(g,drawer,14f*_scale,_theme.Light,_scale);
                    }
                }
                if(_theme.Preset==7)
                {
                    var note=RectangleF.Inflate(Rectangle.Union(_title.Bounds,_artist.Bounds),7*_scale,5*_scale);
                    using(var paper=LiquidGlass.RoundedRect(note,11*_scale))
                    using(var wash=new SolidBrush(Color.FromArgb(192,255,246,245)))g.FillPath(wash,paper);
                    using(var band=new LinearGradientBrush(_lyricBounds,Color.Transparent,Color.Transparent,90f))
                    {
                        band.InterpolationColors=new ColorBlend { Positions=new[]{0f,.25f,.75f,1f},Colors=new[]{Color.Transparent,Color.FromArgb(100,Color.White),Color.FromArgb(100,Color.White),Color.Transparent} };
                        g.FillRectangle(band,_lyricBounds);
                    }
                }
                if(_theme.Material==PopupMaterial.Glass&&!IsLiquidGlassCard(_theme))PopupSurface.Well(g,_transportBounds,_theme,28*_scale,14);
                if(_theme.Preset==7)
                {
                    using(var capsule=LiquidGlass.RoundedRect(_transportBounds,28*_scale))
                    using(var blush=new SolidBrush(Color.FromArgb(130,Color.FromArgb(255,243,244))))g.FillPath(blush,capsule);
                }
                }
            }
                var previous=_cardSurface;_cardSurface=next;next=null;
                if(previous!=null&&!ReferenceEquals(previous,_cardSurface))previous.Dispose();
            }
            finally{_buildingSurface=false;if(next!=null&&!ReferenceEquals(next,_cardSurface))next.Dispose();}
        }
        private GraphicsPath ArtShape(RectangleF r)
        {
            if(IsLiquidGlassCard(_theme))return LiquidGlass.RoundedRect(r,14f*_scale);
            return LiquidGlass.RoundedRect(r,_theme.Layout==PopupLayout.Poster||_theme.Layout==PopupLayout.Classic?1:Math.Min(14,_theme.Radius)*_scale);
        }

        private void DrawNordicBackground(Graphics g, RectangleF frame)
        {
            int pw = Math.Max(1, Width), ph = Math.Max(1, Height);
            bool showArt = _theme.ShowArt && _artwork != null;
            if (showArt)
            {
                using (var layer = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb))
                {
                    using (var lg = Graphics.FromImage(layer))
                    {
                        lg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        lg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        float ratio = Math.Max(pw / (float)_artwork.Width, ph / (float)_artwork.Height);
                        float aw = _artwork.Width * ratio, ah = _artwork.Height * ratio;
                        lg.DrawImage(_artwork, new RectangleF((pw - aw) / 2f, (ph - ah) / 2f, aw, ah));
                    }
                    g.DrawImageUnscaled(layer, 0, 0);
                    // A downscaled/upscaled pass softens the cover slightly while
                    // leaving the artwork recognizable beneath the vignette.
                    int sw = Math.Max(8, pw / 14), sh = Math.Max(8, ph / 14);
                    using (var small = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb))
                    {
                        using (var sg = Graphics.FromImage(small))
                        {
                            sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            sg.DrawImage(layer, new Rectangle(0, 0, sw, sh));
                        }
                        using (var attr = new ImageAttributes())
                        {
                            var cm = new ColorMatrix();
                            cm.Matrix33 = 0.46f;
                            attr.SetColorMatrix(cm);
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(small, new Rectangle(0, 0, pw, ph), 0, 0, sw, sh, GraphicsUnit.Pixel, attr);
                        }
                    }
                }
            }
            else
            {
                using (var fallback = new LinearGradientBrush(new Rectangle(0, 0, pw, ph),
                    ThemePalette.Mix(Color.FromArgb(30, 45, 54), _theme.Down, .24, 255),
                    Color.FromArgb(8, 11, 15), 90f))
                    g.FillRectangle(fallback, 0, 0, pw, ph);
            }
            using (var scrim = new LinearGradientBrush(new Rectangle(0, 0, pw, ph),
                Color.FromArgb(20, Color.Black), Color.FromArgb(232, Color.Black), 90f))
            {
                scrim.InterpolationColors = new ColorBlend
                {
                    Positions = new[] { 0f, .34f, .50f, .66f, 1f },
                    Colors = new[] { Color.FromArgb(16, Color.Black), Color.FromArgb(26, Color.Black),
                        Color.FromArgb(118, Color.Black), Color.FromArgb(205, Color.Black), Color.FromArgb(238, Color.Black) }
                };
                g.FillRectangle(scrim, 0, 0, pw, ph);
            }
            if (_nordicLyricsOpen)
            {
                // Expanded lyrics sit on a deeper smoked veil so the compact
                // metadata, waveform and three-line lyric window stay legible
                // over any cover.
                using (var veil = new LinearGradientBrush(new Rectangle(0, 0, pw, ph),
                    Color.FromArgb(118, 6, 10, 16), Color.FromArgb(158, 5, 8, 13), 90f))
                    g.FillRectangle(veil, 0, 0, pw, ph);
                float bandTop = 78f * _scale, bandH = Math.Max(1f, ph - bandTop - 44f * _scale);
                using (var band = new LinearGradientBrush(new Rectangle(0, (int)bandTop, pw, (int)bandH),
                    Color.Transparent, Color.Transparent, 90f))
                {
                    band.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, .32f, .5f, .68f, 1f },
                        Colors = new[] { Color.Transparent, Color.FromArgb(24, 0, 0, 0),
                            Color.FromArgb(52, 0, 0, 0), Color.FromArgb(24, 0, 0, 0), Color.Transparent }
                    };
                    g.FillRectangle(band, 0, (int)bandTop, pw, (int)bandH);
                }
            }
            using (var rimPath = LiquidGlass.RoundedRect(new RectangleF(.5f, .5f, Width - 1f, Height - 1f), NordicRadius * _scale))
            using (var rim = new Pen(Color.FromArgb(44, 255, 255, 255), Math.Max(1f, 1f * _scale)))
                g.DrawPath(rim, rimPath);
        }

        private void DrawNordicVisualiser(Graphics g)
        {
            // Drawn as a live overlay (not baked into the cached cover) so the
            // equaliser reacts smoothly while the track is playing. The default
            // card anchors it top-left; the expanded lyrics view mirrors the
            // reference by moving the live waveform to the top-right.
            float s = _scale;
            int[] idle = { 7, 12, 18, 10, 15, 23, 11, 17, 8, 21, 13, 9, 16, 10 };
            float barW = 2.05f * s, gap = 1.3f * s;
            float total = idle.Length * barW + (idle.Length - 1) * gap;
            float left = _nordicLyricsOpen ? Width - 18f * s - total : 18f * s;
            float baseline = (_nordicLyricsOpen ? 70f : 44f) * s;
            float amplitude = _nordicLyricsOpen ? .92f : 1f;
            float phase = (float)(_clock.Elapsed.TotalSeconds * 3.25);
            SmoothingMode previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                using (var brush = new SolidBrush(Color.FromArgb(_nordicLyricsOpen ? 232 : 238, 255, 255, 255)))
                {
                    float x = left;
                    for (int i = 0; i < idle.Length; i++)
                    {
                        float height = idle[i];
                        if (_playing)
                        {
                            float wave = 0.5f + 0.5f * (float)Math.Sin(phase + i * 0.86f);
                            float ripple = 0.5f + 0.5f * (float)Math.Sin(phase * 1.63f + i * 0.37f);
                            height = 5f + 14f * wave + 5f * ripple;
                        }
                        float h = Math.Max(3f, height * amplitude) * s;
                        using (var path = LiquidGlass.RoundedRect(new RectangleF(x, baseline - h, barW, h), barW / 2f))
                            g.FillPath(brush, path);
                        x += barW + gap;
                    }
                }
            }
            finally { g.SmoothingMode = previous; }
        }

        private void ResetNordicLyricFonts()
        {
            if (_nordicPrevFont != null) { _nordicPrevFont.Dispose(); _nordicPrevFont = null; }
            if (_nordicCurrentFont != null) { _nordicCurrentFont.Dispose(); _nordicCurrentFont = null; }
            if (_nordicNextFont != null) { _nordicNextFont.Dispose(); _nordicNextFont = null; }
            _nordicFontScale = 0f;
        }

        private void EnsureNordicLyricFonts()
        {
            if (_nordicPrevFont != null && Math.Abs(_nordicFontScale - _scale) < 0.0001f) return;
            ResetNordicLyricFonts();
            float s = _scale;
            _nordicPrevFont = ThemePalette.MakeFont(_theme.TextFamily, 10.6f * s, false);
            _nordicCurrentFont = ThemePalette.MakeFont(_theme.TextFamily, 18.4f * s, true);
            _nordicNextFont = ThemePalette.MakeFont(_theme.TextFamily, 10.6f * s, false);
            _nordicFontScale = s;
        }

        private void ComputeNordicRows(out string prev, out string current, out string next)
        {
            prev = current = next = "";
            if (_lyrics != null && _lyrics.Rows != null && _lyrics.Rows.Length > 0)
            {
                int index = CurrentLyricIndex();
                if (index >= 0)
                {
                    prev = PreviousLyricRow(_lyrics.Rows, index);
                    current = TrimmedLyricRow(_lyrics.Rows, index);
                    next = NextLyricRow(_lyrics.Rows, index);
                }
            }
            if (current.Length == 0) current = (_lyricLine.Text ?? "").Trim();
        }

        private void EnsureNordicSnapshot(string prev, string current, string next)
        {
            if (_nordicHasSnapshot && prev == _nordicShownPrev && current == _nordicShownCur && next == _nordicShownNext) return;
            string op = _nordicShownPrev, oc = _nordicShownCur, on = _nordicShownNext;
            bool had = _nordicHasSnapshot;
            _nordicShownPrev = prev; _nordicShownCur = current; _nordicShownNext = next; _nordicHasSnapshot = true;
            if (had && (op.Length + oc.Length + on.Length) > 0 && (op != prev || oc != current || on != next))
            {
                _nordicOldPrev = op; _nordicOldCur = oc; _nordicOldNext = on;
                _nordicTransition = true;
                _nordicAnimStartMs = _clock.ElapsedMilliseconds;
                UpdateAnimation();
            }
        }

        private void DrawNordicLyrics(Graphics g)
        {
            EnsureNordicLyricFonts();
            string prev, current, next;
            ComputeNordicRows(out prev, out current, out next);
            EnsureNordicSnapshot(prev, current, next);
            if (current.Length == 0 && prev.Length == 0 && next.Length == 0) return;
            RectangleF area = _lyricBounds;
            if (area.Width < 24f || area.Height < 20f) return;
            float s = _scale;
            float t = 1f;
            if (_nordicTransition)
            {
                t = (float)Math.Max(0.0, Math.Min(1.0, (_clock.ElapsedMilliseconds - _nordicAnimStartMs) / NordicAnimMs));
                if (t >= 1f) _nordicTransition = false;
            }
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                if (_nordicTransition && t < 1f)
                {
                    float ease = 1f - (1f - t) * (1f - t) * (1f - t);
                    float travel = Math.Max(20f * s, area.Height * .2f);
                    DrawNordicStack(g, _nordicOldPrev, _nordicOldCur, _nordicOldNext, 1f - ease, -travel * ease, area, s);
                    DrawNordicStack(g, prev, current, next, ease, travel * (1f - ease), area, s);
                }
                else DrawNordicStack(g, prev, current, next, 1f, 0f, area, s);
            }
            finally { g.SmoothingMode = mode; }
        }

        private void DrawNordicStack(Graphics g, string prev, string current, string next, float alpha, float translateY, RectangleF area, float s)
        {
            if (alpha <= 0.001f || (current.Length == 0 && prev.Length == 0 && next.Length == 0)) return;
            float left = area.Left, width = area.Width;
            float areaTop = area.Top, areaBottom = area.Bottom;
            using (var prevFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near,
                Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var currentFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near,
                Trimming = StringTrimming.EllipsisWord })
            using (var nextFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near,
                Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var brush = new SolidBrush(Color.White))
            {
                float prevH = _nordicPrevFont.GetHeight(g);
                float nextH = _nordicNextFont.GetHeight(g);
                float maxCurrentH = _nordicCurrentFont.GetHeight(g) * 2.2f;
                float currentH = current.Length == 0 ? 0f : Math.Min(maxCurrentH,
                    g.MeasureString(current, _nordicCurrentFont, new SizeF(width, maxCurrentH), currentFormat).Height);
                float gapPrev = prev.Length > 0 ? 9f * s : 0f;
                float gapNext = next.Length > 0 ? 10f * s : 0f;
                float total = (prev.Length > 0 ? prevH : 0f) + gapPrev + currentH + gapNext + (next.Length > 0 ? nextH : 0f);
                float y = areaTop + Math.Max(0f, (areaBottom - areaTop - total) / 2f) + translateY;
                if (prev.Length > 0)
                {
                    brush.Color = Color.FromArgb(MulAlpha(112, alpha), 255, 255, 255);
                    g.DrawString(prev, _nordicPrevFont, brush, new RectangleF(left, y, width, prevH + 4f * s), prevFormat);
                    y += prevH + gapPrev;
                }
                if (current.Length > 0)
                {
                    using (var shadow = new SolidBrush(Color.FromArgb(MulAlpha(86, alpha), 0, 0, 0)))
                        g.DrawString(current, _nordicCurrentFont, shadow,
                            new RectangleF(left, y + 1.5f * s, width, Math.Max(currentH, _nordicCurrentFont.GetHeight(g)) + 4f * s), currentFormat);
                    brush.Color = Color.FromArgb(MulAlpha(255, alpha), 255, 255, 255);
                    g.DrawString(current, _nordicCurrentFont, brush,
                        new RectangleF(left, y, width, Math.Max(currentH, _nordicCurrentFont.GetHeight(g)) + 4f * s), currentFormat);
                    y += currentH + gapNext;
                }
                if (next.Length > 0)
                {
                    brush.Color = Color.FromArgb(MulAlpha(100, alpha), 255, 255, 255);
                    g.DrawString(next, _nordicNextFont, brush, new RectangleF(left, y, width, nextH + 4f * s), nextFormat);
                }
            }
        }

        private static int MulAlpha(int alpha, float factor)
        {
            return (int)Math.Max(0, Math.Min(255, Math.Round(alpha * factor)));
        }

        private static string TrimmedLyricRow(string[] rows, int index)
        {
            if (rows == null || index < 0 || index >= rows.Length) return "";
            string value = rows[index];
            return value == null ? "" : value.Trim();
        }

        private static string PreviousLyricRow(string[] rows, int index)
        {
            if (rows == null) return "";
            for (int i = Math.Min(index, rows.Length) - 1; i >= 0; i--)
            {
                string value = TrimmedLyricRow(rows, i);
                if (value.Length > 0) return value;
            }
            return "";
        }

        private static string NextLyricRow(string[] rows, int index)
        {
            if (rows == null) return "";
            for (int i = Math.Max(0, index + 1); i < rows.Length; i++)
            {
                string value = TrimmedLyricRow(rows, i);
                if (value.Length > 0) return value;
            }
            return "";
        }
        internal static void PaintControl(Control control,Graphics target,Action<Graphics> paint)
        {
            var popup=control.Parent as MusicPopup;
            if(control.Width<1||control.Height<1)return;
            using(var bitmap=new Bitmap(control.Width,control.Height,PixelFormat.Format32bppPArgb))
            {
                using(var g=Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent);
                    if(popup!=null)
                    {
                        popup.EnsureSurface();
                        if(popup._cardSurface!=null) { g.CompositingMode=CompositingMode.SourceCopy;g.DrawImage(popup._cardSurface,new Rectangle(0,0,control.Width,control.Height),control.Bounds,GraphicsUnit.Pixel);g.CompositingMode=CompositingMode.SourceOver; }
                    }
                    g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;paint(g);
                }
                PopupSurface.Present(target,bitmap);
            }
        }
        private sealed class SurfacePanel : Panel
        {
            internal SurfacePanel() { SetStyle(ControlStyles.SupportsTransparentBackColor,true); }
            protected override void OnPaintBackground(PaintEventArgs e) {}
            protected override void OnPaint(PaintEventArgs e) { PaintControl(this,e.Graphics,g=>base.OnPaint(new PaintEventArgs(g,ClientRectangle))); }
        }
        private sealed class PopupLabel : Label
        {
            internal bool WrapLines;
            protected override void OnPaintBackground(PaintEventArgs e) {}
            protected override void OnPaint(PaintEventArgs e){PaintControl(this,e.Graphics,g=>DrawLabel(g,this));}
        }

        private static int Bayer2(int x, int y)
        {
            return ((x & 1) * 2 + (y & 1) * 3) % 4;
        }

        private void PaintDither(Graphics g, Image art, Rectangle bounds)
        {
            int cell = Math.Max(3, (int)Math.Round(4.0 * Width / 292));
            int columns = (bounds.Width + cell - 1) / cell, rows = (bounds.Height + cell - 1) / cell;
            if (rows < 1 || columns < 1) return;
            using (var sample = new Bitmap(columns, rows))
            using (var brush = new SolidBrush(Color.FromArgb(42, Color.Black)))
            {
                using (var sampler = Graphics.FromImage(sample))
                    sampler.DrawImage(art, new Rectangle(0, 0, columns, rows));
                for (int y = 0; y < rows; y++)
                    for (int x = 0; x < columns; x++)
                    {
                        Color c = sample.GetPixel(x, y);
                        double luma = (.2126*c.R + .7152*c.G + .0722*c.B) / 255;
                        double threshold = (16*Bayer2(x,y) + 4*Bayer2(x>>1,y>>1) + Bayer2(x>>2,y>>2) + .5)/64;
                        if (luma + .10 < threshold) continue;
                        g.FillEllipse(brush, bounds.X + 1 + x*cell, bounds.Y + 1 + y*cell, cell*.76f, cell*.76f);
                    }
            }
        }

        private void ArtworkChanged() { DropCardSurface(); Invalidate(true); }

        internal void Preview(ThemePalette theme)
        {
            _preview=true; _timer.Stop(); _renderTimer.Stop();
            if(_artwork==null)
            {
                _artwork=new Bitmap(280,280);
                using(var g=Graphics.FromImage(_artwork))
                using(var sky=new LinearGradientBrush(new Rectangle(0,0,280,280),Color.FromArgb(21,47,65),Color.FromArgb(194,153,129),70f))
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;g.FillRectangle(sky,0,0,280,280);
                    using(var sun=new SolidBrush(Color.FromArgb(255,217,183)))g.FillEllipse(sun,185,48,35,35);
                    using(var mountain=new SolidBrush(Color.FromArgb(26,54,68)))g.FillPolygon(mountain,new[]{new Point(0,225),new Point(130,110),new Point(280,250),new Point(280,280),new Point(0,280)});
                    using(var ridge=new SolidBrush(Color.FromArgb(43,72,85)))g.FillPolygon(ridge,new[]{new Point(0,260),new Point(95,218),new Point(146,240),new Point(227,191),new Point(280,230),new Point(280,280),new Point(0,280)});
                }
            }
            _title.Text="After Hours";_artist.Text="Slow Season";
            _hasTimeline=true;_length=223;_seconds=87;_availableMask=31;
            _lyricLine.Text="Let the evening take its time.";
            _elapsed.Text="1:27";_duration.Text="3:43";
            ApplyTheme(theme);
        }

        private void DropCardSurface()
        {
            _surfaceDirty = true;
        }
        private void DropGlassBackdrop()
        {
            if (_glassBackdrop != null) { _glassBackdrop.Dispose(); _glassBackdrop = null; }
            _glassLensReady = false;
            _glassBackdropLoc = new Point(int.MinValue, int.MinValue);
            _glassBackdropMs = -100000;
        }
        private bool _externalPreviewBackdrop;
        private bool _glassLensReady;
        private bool _glassExcluded;
        private float _glassHoverAmt;
        private PointF _glassHoverPos;
        private bool _glassHoverActive;
        private PointF _glassVel;
        private PointF _glassRipplePos;
        private float _glassRippleT = 1f;
        private float _glassRippleAmp;
        private float _glassOpenBloom;
        private bool _wasGlassHovered;
        private PointF _lastRenderedFxPos;
        private float _lastRenderedFxAmt = -1f;
        private float _lastRenderedRipT = -1f;
        private float _lastRenderedBloom = -1f;
        private bool _surfaceDirty;

        private void SyncGlassCaptureAffinity()
        {
            // Never set WDA_EXCLUDEFROMCAPTURE: Liquid Glass uses Windows' native GPU DWM blur
            // underneath with matched rounded corners (zero blinking, 100% screenshot & OBS visible).
            if (!_glassExcluded) return;
            PopupSurface.SetCaptureExclusion(this, false);
            _glassExcluded = false;
        }

        internal void SetPreviewBackdrop(Bitmap backdrop)
        {
            var prev = _glassBackdrop;
            _glassBackdrop = backdrop == null ? null : new Bitmap(backdrop);
            _glassLensReady = false;
            _externalPreviewBackdrop = backdrop != null;
            _glassBackdropLoc = Location;
            _glassBackdropMs = _clock.ElapsedMilliseconds;
            if (prev != null) prev.Dispose();
            SyncGlassCaptureAffinity();
            DropCardSurface();
            Invalidate(true);
        }

        private bool _capturingBackdrop;

        private void RefreshGlassBackdrop(bool force)
        {
            if (_externalPreviewBackdrop || _preview) return;
            if (!IsLiquidGlassCard(_theme) || _reduceAnimations || SystemInformation.HighContrast || IsDisposed || !IsHandleCreated) return;
            SyncGlassCaptureAffinity();
            long now = _clock.ElapsedMilliseconds;
            bool moved = Location != _glassBackdropLoc || _glassBackdrop == null || _glassBackdrop.Size != ClientSize;
            long minInterval = moved ? PopupSurface.MovingCaptureIntervalMs : PopupSurface.StationaryCaptureIntervalMs;
            if (!force && !moved && (_glassBackdrop != null && now - _glassBackdropMs < minInterval)) return;
            Size targetSize = ClientSize;
            float glassR = _theme.Radius * _scale;
            bool light = _theme.Light;
            float scale = _scale;
            RectangleF frameRect = new RectangleF(.5f, .5f, targetSize.Width - 1, targetSize.Height - 1);
            if (force && _glassBackdrop == null && !_dragging)
            {
                // Immediate synchronous first frame baked once so the card opens with real bent background right away
                using (var raw = PopupSurface.CaptureBehindTargeted(Handle, Bounds))
                {
                    if (raw != null)
                    {
                        var baked = LiquidGlass.BakeLiquidGlassLens(raw, targetSize, frameRect, glassR, light, scale);
                        if (baked != null) { _glassBackdrop = baked; _glassLensReady = true; _glassBackdropLoc = Location; _glassBackdropMs = now; }
                    }
                }
                return;
            }
            if (_capturingBackdrop) return;
            _capturingBackdrop = true;
            IntPtr h = Handle;
            Rectangle rect = Bounds;
            Point loc = Location;
            long stamp = now;
            System.Threading.Tasks.Task.Run(() =>
            {
                Bitmap baked = null;
                try
                {
                    using (var raw = PopupSurface.CaptureBehindTargeted(h, rect))
                    {
                        if (raw != null)
                            baked = LiquidGlass.BakeLiquidGlassLens(raw, targetSize, frameRect, glassR, light, scale);
                    }
                }
                catch (Exception) { }
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            _capturingBackdrop = false;
                            if (IsDisposed || !Visible || _externalPreviewBackdrop || baked == null) { if (baked != null) baked.Dispose(); return; }
                            var prev = _glassBackdrop;
                            _glassBackdrop = baked;
                            _glassLensReady = true;
                            _glassBackdropLoc = loc;
                            _glassBackdropMs = stamp;
                            if (prev != null) prev.Dispose();
                            DropCardSurface();
                            Invalidate();
                        }));
                    }
                    else
                    {
                        _capturingBackdrop = false;
                        if (baked != null) baked.Dispose();
                    }
                }
                catch (Exception) { _capturingBackdrop = false; if (baked != null) baked.Dispose(); }
            });
        }

        private sealed class TransportButton : Button
        {
            private readonly bool _raised, _primary;
            private bool _hover, _pressed;
            private ThemePalette _theme = ThemePalette.For(0, false);

            internal TransportButton(bool raised, bool primary)
            {
                _raised = raised;
                _primary = primary;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
                Cursor = Cursors.Hand;
            }

            internal void SetTheme(ThemePalette theme)
            {
                if (theme != null) _theme = theme;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); if(Parent!=null)Parent.Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _pressed = false; Invalidate(); if(Parent!=null)Parent.Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); if(Parent!=null)Parent.Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); if(Parent!=null)Parent.Invalidate(); }

            protected override void OnPaintBackground(PaintEventArgs e) {}
            protected override void OnPaint(PaintEventArgs e) { PaintControl(this,e.Graphics,DrawFace); }
            internal void DrawFace(Graphics g)
            {
                var popup=Parent as MusicPopup;var palette=popup==null?_theme:popup.FrameTheme;
                float scale=Math.Max(1,Math.Min(Width,Height)/44f);
                var bounds=new RectangleF(2,2,Width-4,Height-4);
                bool vinyl=IsVinylCard(palette);
                if(vinyl)
                {
                    bool vDark = popup != null && popup._vinylDark;
                    if(_hover||_pressed)
                        using(var fill=new SolidBrush(Color.FromArgb(_pressed?40:22,vDark?Color.FromArgb(182,148,255):VinylCard.Indigo500)))
                            g.FillEllipse(fill,bounds);
                    int idx=Text=="\uE8B1"?0:Text=="\uE892"?1:(Text=="\uE769"||Text=="\uE768")?2:Text=="\uE893"?3:4;
                    bool playing=Text=="\uE769";
                    bool shuffle=popup!=null&&popup._vinylShuffle;
                    Color activeCol=vDark?Color.FromArgb(196,166,255):VinylCard.PurpleDeep;
                    Color mutedCol=vDark?VinylCard.DarkMuted:VinylCard.IconMuted;
                    Color mainCol=vDark?VinylCard.DarkInk:VinylCard.Zinc900;
                    Color vInk=(idx==0||idx==4)?(popup!=null&&((idx==0&&popup._vinylShuffle)||(idx==4&&popup._vinylLyricsOpen))?activeCol:mutedCol):mainCol;
                    if(!Enabled)vInk=Color.FromArgb(110,vInk);
                    float iSize=(idx==0||idx==4?17f:20f)*Math.Max(0.75f,Height/34f);
                    VinylCard.DrawFeatherIcon(g,idx,playing,shuffle,vInk,iSize,new PointF(Width/2f,Height/2f));
                    return;
                }
                if(IsRadioGlyphCard(palette))
                {
                    Color rInk=_primary?RadioGlyphCard.NeedleCore:Color.FromArgb(Enabled?230:110,24,26,30);
                    if(_hover||_pressed)
                        using(var fill=new SolidBrush(Color.FromArgb(_pressed?36:18,Color.Black)))
                            g.FillEllipse(fill,bounds);
                    using(var brush=new SolidBrush(rInk))
                    using(var format=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center })
                        g.DrawString(Text,Font,brush,ClientRectangle,format);
                    return;
                }
                if(IsCyberDiscCard(palette))
                {
                    Color cInk=_primary?Color.FromArgb(248,246,255):Color.FromArgb(Enabled?238:110,32,20,70);
                    if(_primary)
                    {
                        using(var path=LiquidGlass.RoundedRect(bounds,4f))
                        using(var fill=new SolidBrush(Color.FromArgb(_pressed?245:_hover?225:195,38,24,84)))
                        using(var rim=new Pen(Color.FromArgb(_hover?255:210,224,212,255),1.1f))
                        { g.FillPath(fill,path);g.DrawPath(rim,path); }
                    }
                    else if(_hover||_pressed)
                        using(var fill=new SolidBrush(Color.FromArgb(_pressed?64:34,38,24,84)))
                            g.FillRectangle(fill,bounds);
                    using(var brush=new SolidBrush(cInk))
                    using(var format=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center })
                        g.DrawString(Text,Font,brush,ClientRectangle,format);
                    return;
                }
                if(IsSunsetAnimeCard(palette))
                {
                    Color sInk=_primary?SunsetAnimeCard.InkPlum:Color.FromArgb(Enabled?245:115,SunsetAnimeCard.CreamFrame);
                    if(_primary)
                    {
                        using(var path=LiquidGlass.RoundedRect(bounds,bounds.Height*0.5f))
                        using(var fill=new LinearGradientBrush(bounds,_pressed?SunsetAnimeCard.CoralAccent:SunsetAnimeCard.SunCore,SunsetAnimeCard.GoldAccent,90f))
                        using(var rim=new Pen(SunsetAnimeCard.InkPlum,1.7f))
                        { g.FillPath(fill,path);g.DrawPath(rim,path); }
                    }
                    else if(_hover||_pressed)
                    {
                        using(var fill=new SolidBrush(Color.FromArgb(_pressed?70:42,SunsetAnimeCard.CreamFrame)))
                            g.FillEllipse(fill,bounds);
                    }
                    using(var brush=new SolidBrush(sInk))
                    using(var format=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center })
                        g.DrawString(Text,Font,brush,ClientRectangle,format);
                    return;
                }
                if(IsNordicCard(palette))
                {
                    DrawNordicFace(g,bounds);
                    if(Focused&&ShowFocusCues)
                    {
                        using(var path=LiquidGlass.RoundedRect(new RectangleF(2,2,Width-4,Height-4),(Height-4)/2f))
                        using(var focus=new Pen(Color.FromArgb(225,255,255,255),1.5f))g.DrawPath(focus,path);
                    }
                    return;
                }
                bool liquid=IsLiquidGlassCard(palette);
                bool square=palette.Glyph||palette.Preset==5;
                Color ink=liquid?(Enabled?Color.White:Color.FromArgb(120,255,255,255)):Enabled?(ForeColor.ToArgb()==_theme.Down.ToArgb()?palette.Down:palette.Ink):palette.Muted;
                bool classic=palette.Layout==PopupLayout.Classic;
                if(liquid&&_primary)
                {
                    float ps=Math.Max(1f,Math.Min(Width,Height)/34f);
                    using(var path=LiquidGlass.RoundedRect(bounds,bounds.Height/2f))
                    using(var face=new LinearGradientBrush(bounds,
                        Color.FromArgb(_pressed?108:_hover?96:56,255,255,255),
                        Color.FromArgb(_pressed?64:_hover?56:28,214,234,255),115f))
                    using(var rim=new Pen(Color.FromArgb(_hover?220:120,255,255,255),Math.Max(1f,(_hover?1.25f:1f)*ps)))
                    {
                        g.FillPath(face,path);
                        g.DrawPath(rim,path);
                    }
                    if(_hover&&!_pressed)
                    {
                        var inner=RectangleF.Inflate(bounds,-1.5f*ps,-1.5f*ps);
                        if(inner.Width>6&&inner.Height>6)
                        using(var ip=LiquidGlass.RoundedRect(inner,inner.Height/2f))
                        using(var topGlow=new LinearGradientBrush(inner,Color.FromArgb(120,255,255,255),Color.Transparent,90f))
                        using(var ipen=new Pen(topGlow,Math.Max(0.9f,ps)))
                            g.DrawPath(ipen,ip);
                    }
                }
                else if(liquid&&(_hover||_pressed))
                {
                    float ps=Math.Max(1f,Math.Min(Width,Height)/38f);
                    using(var path=LiquidGlass.RoundedRect(bounds,bounds.Height/2f))
                    using(var face=new LinearGradientBrush(bounds,
                        Color.FromArgb(_pressed?76:54,255,255,255),
                        Color.FromArgb(_pressed?40:24,196,226,255),120f))
                    using(var rim=new LinearGradientBrush(bounds,Color.FromArgb(_pressed?185:155,255,255,255),Color.FromArgb(72,190,228,255),135f))
                    using(var rpen=new Pen(rim,Math.Max(0.9f,ps)))
                    { g.FillPath(face,path);g.DrawPath(rpen,path); }
                }
                else if(!liquid&&(_primary||(classic&&_raised)))
                {
                    Color fill=classic?Color.FromArgb(43,46,51):palette.Material==PopupMaterial.Glass?palette.Ink:palette.Down;
                    Color top=_hover?ThemePalette.Mix(fill,palette.Down,.18,255):fill;
                    if(_pressed)top=ThemePalette.Mix(top,palette.CardMid,.2,255);
                    using(var path=LiquidGlass.RoundedRect(bounds,square?3*scale:bounds.Height/2))
                    using(var face=new LinearGradientBrush(bounds,top,ThemePalette.Mix(top,palette.CardMid,.12,255),90f))
                    using(var rim=new Pen(Color.FromArgb(80,palette.Ink),1)) { g.FillPath(face,path);g.DrawPath(rim,path); }
                    ink=classic?(_primary?palette.Down:palette.Ink):ThemePalette.Readable(palette.CardMid,top,7);
                }
                else if(_hover||_pressed)
                    using(var fill=new SolidBrush(Color.FromArgb(_pressed?40:22,liquid?Color.White:palette.Ink)))g.FillEllipse(fill,bounds);
                if(Focused&&ShowFocusCues)using(var focus=new Pen(palette.Down,1.5f))g.DrawRectangle(focus,2,2,Width-4,Height-4);
                float glyphScale=_primary?(liquid?Width/38f:Width/46f)*1.1f:Math.Min(Width,Height)/32f;
                if(_raised)
                {
                    var state=g.Save();g.TranslateTransform(Width/2f,Height/2f);g.ScaleTransform(glyphScale,glyphScale);
                    using(var brush=new SolidBrush(ink))
                    {
                        if(Text=="\uE769") { g.FillRectangle(brush,-5,-6,3,12);g.FillRectangle(brush,2,-6,3,12); }
                        else { if(Text=="\uE892")g.ScaleTransform(-1,1);g.FillPolygon(brush,new[] {new Point(-4,-6),new Point(5,0),new Point(-4,6)});if(!_primary)g.FillRectangle(brush,5,-6,2,12); }
                    }
                    g.Restore(state);
                }
                else
                {
                    using(var brush=new SolidBrush(ink))
                    using(var format=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center })g.DrawString(Text,Font,brush,ClientRectangle,format);
                }
            }

            private void DrawNordicFace(Graphics g, RectangleF bounds)
            {
                SmoothingMode previous=g.SmoothingMode;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                try
                {
                    Color white=Enabled?Color.White:Color.FromArgb(125,255,255,255);
                    if(_primary)
                    {
                        float s=Math.Max(0.5f,Height/48f);
                        var pill=new RectangleF(1f,1f,Width-2f,Height-2f);
                        using(var path=LiquidGlass.RoundedRect(pill,pill.Height/2f))
                        {
                            Color top=Color.FromArgb(_pressed?84:_hover?82:64,255,255,255);
                            Color bottom=Color.FromArgb(_pressed?52:_hover?62:46,255,255,255);
                            using(var face=new LinearGradientBrush(pill,top,bottom,90f))g.FillPath(face,path);
                            if(_hover||_pressed)using(var sheen=new SolidBrush(Color.FromArgb(_pressed?18:12,255,255,255)))g.FillPath(sheen,path);
                            using(var rim=new Pen(Color.FromArgb(54,255,255,255),Math.Max(1f,s)))g.DrawPath(rim,path);
                        }
                        bool pause=Text=="\uE769";
                        string label=pause?"Pause":"Play";
                        using(var font=ThemePalette.MakeFont(ThemePalette.UiFamily,13.5f*s,false))
                        {
                            float textW;
                            using(var measureFormat=StringFormat.GenericTypographic)
                                textW=g.MeasureString(label,font,1000,measureFormat).Width;
                            float iconW=11f*s, gap=7.5f*s, total=iconW+gap+textW;
                            float x=(Width-total)/2f, cy=Height/2f;
                            using(var brush=new SolidBrush(white))
                            {
                                if(pause)
                                {
                                    float barW=3.2f*s, barH=14f*s, barGap=3.4f*s;
                                    float bx=x+(iconW-(barW*2+barGap))/2f;
                                    using(var bar1=LiquidGlass.RoundedRect(new RectangleF(bx,cy-barH/2f,barW,barH),barW/2f))g.FillPath(brush,bar1);
                                    using(var bar2=LiquidGlass.RoundedRect(new RectangleF(bx+barW+barGap,cy-barH/2f,barW,barH),barW/2f))g.FillPath(brush,bar2);
                                }
                                else
                                {
                                    float tx=x+1.5f*s;
                                    using(var play=new GraphicsPath())
                                    {
                                        play.AddPolygon(new[]{new PointF(tx,cy-7.4f*s),new PointF(tx+9.4f*s,cy),new PointF(tx,cy+7.4f*s)});
                                        g.FillPath(brush,play);
                                    }
                                }
                                using(var format=new StringFormat { Alignment=StringAlignment.Near,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap })
                                    g.DrawString(label,font,brush,new RectangleF(x+iconW+gap,0,Width,Height),format);
                            }
                        }
                    }
                    else
                    {
                        if(_hover||_pressed)using(var halo=new SolidBrush(Color.FromArgb(_pressed?44:24,255,255,255)))g.FillEllipse(halo,2,2,Width-4,Height-4);
                        bool prev=Text=="\uE892",next=Text=="\uE893";
                        if(prev||next)
                        {
                            float s=Height/44f*1.2f;
                            using(var brush=new SolidBrush(white))
                            {
                                var state=g.Save();
                                g.TranslateTransform(Width/2f,Height/2f);
                                g.ScaleTransform(s,s);
                                if(prev)
                                {
                                    using(var bar=LiquidGlass.RoundedRect(new RectangleF(-9.2f,-8f,2f,16f),1f))g.FillPath(brush,bar);
                                    using(var tri=new GraphicsPath()){tri.AddPolygon(new[]{new PointF(5.5f,-8f),new PointF(-6f,0f),new PointF(5.5f,8f)});g.FillPath(brush,tri);}
                                }
                                else
                                {
                                    using(var bar=LiquidGlass.RoundedRect(new RectangleF(7.2f,-8f,2f,16f),1f))g.FillPath(brush,bar);
                                    using(var tri=new GraphicsPath()){tri.AddPolygon(new[]{new PointF(-5.5f,-8f),new PointF(6f,0f),new PointF(-5.5f,8f)});g.FillPath(brush,tri);}
                                }
                                g.Restore(state);
                            }
                        }
                        else
                        {
                            using(var brush=new SolidBrush(white))
                            using(var format=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center })
                                g.DrawString(Text,Font,brush,ClientRectangle,format);
                        }
                    }
                }
                finally { g.SmoothingMode=previous; }
            }
        }

        private enum CardGlyph { Pin, Reset, Grip, Lyrics }

        private sealed class CardButton : Control
        {
            private readonly CardGlyph _glyph;
            private bool _hover, _active;
            private ThemePalette _theme = ThemePalette.For(0, false);

            internal CardButton(CardGlyph glyph)
            {
                _glyph = glyph;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.SupportsTransparentBackColor | ControlStyles.StandardClick, true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
                TabStop = true;
                AccessibleRole = AccessibleRole.PushButton;
                AccessibleName = glyph == CardGlyph.Grip ? "Move player" :
                    glyph == CardGlyph.Lyrics ? "Show lyrics" :
                    glyph == CardGlyph.Pin ? "Pin player" : "Reset player position";
                Size = new Size(28, 28);
            }

            internal void SetTheme(ThemePalette theme)
            {
                if (theme != null) _theme = theme;
                Invalidate();
            }

            internal void SetActive(bool active)
            {
                _active = active;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); if(Parent!=null)Parent.Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); if(Parent!=null)Parent.Invalidate(); }

            protected override void OnPaintBackground(PaintEventArgs e) {}
            protected override void OnKeyDown(KeyEventArgs e)
            { base.OnKeyDown(e);if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter){OnClick(EventArgs.Empty);e.Handled=true;} }
            protected override void OnPaint(PaintEventArgs e) { PaintControl(this,e.Graphics,DrawGlyph); }
            internal void DrawGlyph(Graphics g)
            {
                float diameter=Math.Min(Width,Height)-2f;
                if(diameter<=0)return;
                bool nordic=IsNordicCard(_theme);
                Color ink=_active?_theme.Down:_theme.Ink;
                if(nordic)ink=_active?Color.White:Color.FromArgb(242,255,255,255);
                else if(IsLiquidGlassCard(_theme)&&_glyph==CardGlyph.Lyrics)
                {
                    // Frosted clear-glass pill for the Lyrics toggle.
                    SmoothingMode oldMode=g.SmoothingMode;
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    try
                    {
                        var pill=new RectangleF(1,1,Width-2,Height-2);
                        using(var path=LiquidGlass.RoundedRect(pill,pill.Height/2f))
                        using(var fill=new LinearGradientBrush(pill,
                            Color.FromArgb(_active?104:_hover?78:48,255,255,255),
                            Color.FromArgb(_active?64:_hover?48:26,222,236,255),90f))
                        using(var rim=new Pen(Color.FromArgb(_active?185:_hover?150:108,255,255,255),Math.Max(0.9f,Height/26f)))
                        {
                            g.FillPath(fill,path);g.DrawPath(rim,path);
                        }
                        float fs=Math.Max(9.5f,Height*.44f);
                        using(var font=ThemePalette.MakeFont(ThemePalette.UiFamily,fs,false))
                        using(var text=new SolidBrush(Color.FromArgb(Enabled?255:130,255,255,255)))
                        using(var format=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap })
                            g.DrawString("Lyrics",font,text,pill,format);
                    }
                    finally { g.SmoothingMode=oldMode; }
                    if(Focused&&ShowFocusCues)using(var focus=new Pen(Color.White,1.5f))g.DrawRectangle(focus,2,2,Width-4,Height-4);
                    return;
                }
                else if(IsVinylCard(_theme))
                {
                    var p=Parent as MusicPopup;
                    bool vDark=p!=null&&p._vinylDark;
                    ink=_active?(vDark?Color.FromArgb(196,166,255):VinylCard.PurpleDeep):Color.FromArgb(_hover?255:175,vDark?VinylCard.DarkMuted:VinylCard.Zinc600);
                }
                else if(IsRadioGlyphCard(_theme))
                {
                    ink=_active?RadioGlyphCard.NeedleCore:Color.FromArgb(_hover?230:135,34,36,42);
                }
                else if(IsCyberDiscCard(_theme))
                {
                    ink=_active?Color.FromArgb(255,68,36,162):Color.FromArgb(_hover?255:205,32,20,68);
                }
                else if(IsSunsetAnimeCard(_theme))
                {
                    ink=_active?SunsetAnimeCard.GoldAccent:Color.FromArgb(_hover?255:225,SunsetAnimeCard.CreamFrame);
                }
                else if(IsLiquidGlassCard(_theme))
                {
                    ink=_active?_theme.Down:Color.FromArgb(_hover?255:195,255,255,255);
                }
                else if(_theme.Layout==PopupLayout.Poster||_theme.Layout==PopupLayout.Classic)ink=Color.White;
                if(_hover||_active||Focused)using(var face=new SolidBrush(Color.FromArgb(_hover?28:_active?30:14,ink)))g.FillEllipse(face,1,1,diameter,diameter);
                if(Focused&&ShowFocusCues)using(var focus=new Pen(nordic?Color.White:_theme.Down))g.DrawEllipse(focus,1,1,diameter,diameter);
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                float unit=diameter/30f;var state=g.Save();g.TranslateTransform(Width/2f,Height/2f);
                if(_glyph==CardGlyph.Reset)DrawReset(g,unit,ink);
                else if(_glyph==CardGlyph.Grip)DrawGrip(g,unit,ink);
                else if(_glyph==CardGlyph.Lyrics)DrawLyrics(g,unit,ink);
                else DrawPin(g,unit,ink);
                g.Restore(state);
            }

            private static void DrawLyrics(Graphics g, float unit, Color ink)
            {
                g.ScaleTransform(unit, unit);
                using(var pen=new Pen(ink, 1.75f))
                {
                    pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;
                    g.DrawLine(pen,-6.2f,-4.3f,6.2f,-4.3f);
                    g.DrawLine(pen,-6.2f,0f,6.2f,0f);
                    g.DrawLine(pen,-6.2f,4.3f,1.8f,4.3f);
                }
            }

            private static void DrawGrip(Graphics g, float unit, Color ink)
            {
                g.ScaleTransform(unit, unit);
                var spread = 4.4f;
                using (var brush = new SolidBrush(Color.FromArgb(210, ink)))
                    for (int row = -1; row <= 1; row += 2)
                        for (int column = -1; column <= 1; column++)
                        {
                            float x = column * spread;
                            g.FillEllipse(brush, x - 1.15f, row * 3.0f - 1.15f, 2.3f, 2.3f);
                        }
            }

            private static void DrawPin(Graphics g, float unit, Color ink)
            {
                g.RotateTransform(-35f);
                g.ScaleTransform(unit, unit);
                using (var brush = new SolidBrush(ink))
                {
                    g.FillRectangle(brush, -4.8f, -6.3f, 9.6f, 2.0f);
                    g.FillPolygon(brush, new[]
                    {
                        new PointF(-2.4f, -4.3f), new PointF(2.4f, -4.3f),
                        new PointF(1.0f, 1.2f), new PointF(-1.0f, 1.2f)
                    });
                    using (var needle = new Pen(ink, 1.7f))
                    {
                        needle.StartCap = LineCap.Round;
                        needle.EndCap = LineCap.Round;
                        g.DrawLine(needle, 0f, 1.2f, 0f, 6.3f);
                    }
                }
            }

            private static void DrawReset(Graphics g, float unit, Color ink)
            {
                float radius = 6.1f * unit;
                using (var pen = new Pen(ink, Math.Max(1.2f, 1.5f * unit)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, -radius, -radius, radius * 2f, radius * 2f, -30f, 290f);
                }
                double angle = 260.0 * Math.PI / 180.0;
                float px = radius * (float)Math.Cos(angle), py = radius * (float)Math.Sin(angle);
                float tx = -(float)Math.Sin(angle), ty = (float)Math.Cos(angle);
                float nx = -ty, ny = tx;
                float head = 4.2f * unit, back = head * 0.34f, wing = head * 0.62f;
                using (var brush = new SolidBrush(ink))
                    g.FillPolygon(brush, new[]
                    {
                        new PointF(px + tx * head * 0.55f, py + ty * head * 0.55f),
                        new PointF(px - tx * back + nx * wing, py - ty * back + ny * wing),
                        new PointF(px - tx * back - nx * wing, py - ty * back - ny * wing)
                    });
            }
        }

        private static Label Caption(bool title)
        {
            return new PopupLabel { BackColor = Color.Transparent, UseCompatibleTextRendering = true, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = title ? Color.White : Color.Silver,
                Font = ThemePalette.MakePointFont(title ? 10 : 8, title) };
        }

        private void LayoutPlayer(bool resetPosition = false)
        {
            if(_pinButton==null||_buttons[4]==null)return;
            _scale=this.DeviceScale();float s=_scale;
            Rectangle screen=_pinned&&!resetPosition?Screen.FromRectangle(Bounds).WorkingArea:Screen.FromPoint(_anchor).WorkingArea;
            var layout=_theme.Layout;
            bool classic=layout==PopupLayout.Classic,stack=layout==PopupLayout.Stacked,poster=layout==PopupLayout.Poster;
            bool editorial=layout==PopupLayout.Editorial,console=layout==PopupLayout.Console,deck=layout==PopupLayout.Deck;
            bool knit=_theme.Preset==7,art=_theme.ShowArt;
            bool nordic=IsNordicCard(_theme);
            bool glass=IsLiquidGlassCard(_theme);
            bool vinyl=IsVinylCard(_theme);
            if(vinyl)
            {
                ClientSize=new Size((int)Math.Round(VinylCanvasW*s),(int)Math.Round(VinylCanvasH*s));
                ApplyVinylLayout(_vinylExpand);
                int vx=Math.Max(screen.Left,Math.Min(_anchor.X,screen.Right-Width));
                int vAbove=_taskbarBounds.Top-_popupGap-screen.Top,vBelow=screen.Bottom-_taskbarBounds.Bottom-_popupGap;
                int vY=vAbove>=Height||vAbove>=vBelow?_taskbarBounds.Top-_popupGap-Height:_taskbarBounds.Bottom+_popupGap;
                if(_pinned&&!resetPosition){vx=Left;vY=Top;}
                Location=new Point(Math.Max(screen.Left,Math.Min(vx,screen.Right-Width)),Math.Max(screen.Top,Math.Min(vY,screen.Bottom-Height)));
                _backdrop=PopupSurface.Configure(this,_theme);DropCardSurface();Invalidate(true);
                return;
            }
            if(IsRadioGlyphCard(_theme))
            {
                ClientSize=new Size((int)Math.Round(RadioCanvasSize*s),(int)Math.Round(RadioCanvasSize*s));
                ApplyRadioLayout();
                int rx=Math.Max(screen.Left,Math.Min(_anchor.X,screen.Right-Width));
                int rAbove=_taskbarBounds.Top-_popupGap-screen.Top,rBelow=screen.Bottom-_taskbarBounds.Bottom-_popupGap;
                int rY=rAbove>=Height||rAbove>=rBelow?_taskbarBounds.Top-_popupGap-Height:_taskbarBounds.Bottom+_popupGap;
                if(_pinned&&!resetPosition){rx=Left;rY=Top;}
                Location=new Point(Math.Max(screen.Left,Math.Min(rx,screen.Right-Width)),Math.Max(screen.Top,Math.Min(rY,screen.Bottom-Height)));
                _backdrop=PopupSurface.Configure(this,_theme);DropCardSurface();Invalidate(true);
                return;
            }
            if(IsCyberDiscCard(_theme))
            {
                ClientSize=new Size((int)Math.Round(CyberCanvasW*s),(int)Math.Round(CyberCanvasH*s));
                ApplyCyberLayout();
                int cx=Math.Max(screen.Left,Math.Min(_anchor.X,screen.Right-Width));
                int cAbove=_taskbarBounds.Top-_popupGap-screen.Top,cBelow=screen.Bottom-_taskbarBounds.Bottom-_popupGap;
                int cY=cAbove>=Height||cAbove>=cBelow?_taskbarBounds.Top-_popupGap-Height:_taskbarBounds.Bottom+_popupGap;
                if(_pinned&&!resetPosition){cx=Left;cY=Top;}
                Location=new Point(Math.Max(screen.Left,Math.Min(cx,screen.Right-Width)),Math.Max(screen.Top,Math.Min(cY,screen.Bottom-Height)));
                _backdrop=PopupSurface.Configure(this,_theme);DropCardSurface();Invalidate(true);
                return;
            }
            if(IsSunsetAnimeCard(_theme))
            {
                ClientSize=new Size((int)Math.Round(SunsetCanvasW*s),(int)Math.Round(SunsetCanvasH*s));
                ApplySunsetLayout();
                int sx=Math.Max(screen.Left,Math.Min(_anchor.X,screen.Right-Width));
                int sAbove=_taskbarBounds.Top-_popupGap-screen.Top,sBelow=screen.Bottom-_taskbarBounds.Bottom-_popupGap;
                int sY=sAbove>=Height||sAbove>=sBelow?_taskbarBounds.Top-_popupGap-Height:_taskbarBounds.Bottom+_popupGap;
                if(_pinned&&!resetPosition){sx=Left;sY=Top;}
                Location=new Point(Math.Max(screen.Left,Math.Min(sx,screen.Right-Width)),Math.Max(screen.Top,Math.Min(sY,screen.Bottom-Height)));
                _backdrop=PopupSurface.Configure(this,_theme);DropCardSurface();Invalidate(true);
                return;
            }
            int w=glass?380:nordic?272:classic?292:deck?314:console?300:editorial?(knit?288:304):poster?278:stack?276:300;
            _title.TextAlign=_artist.TextAlign=classic||stack?ContentAlignment.MiddleCenter:ContentAlignment.MiddleLeft;
            ((PopupLabel)_title).WrapLines=editorial&&!nordic;
            ((PopupLabel)_artist).WrapLines=!nordic;
            _artBounds=Rectangle.Empty;
            if(classic)
            {
                int ah=art?(_artwork==null?180:Math.Max(130,Math.Min(310,(int)Math.Round(w*_artwork.Height/(double)_artwork.Width)))):38;
                if(art)_artBounds=R(0,0,w,ah);
                _title.Bounds=R(15,ah,w-30,25);_artist.Bounds=R(15,ah+24,w-30,19);
                _lyricBounds=R(16,ah+44,w-32,34);
                _progress.Bounds=R(20,ah+81,w-40,12);_elapsed.Bounds=R(20,ah+94,52,13);_duration.Bounds=R(w-72,ah+94,52,13);
                _transportBounds=R(19,ah+114,w-38,46);
            }
            else if(stack)
            {
                if(art)_artBounds=R((w-96)/2f,22,96,96);
                int y=art?128:32;
                _title.Bounds=R(16,y,w-32,24);_artist.Bounds=R(16,y+24,w-32,18);
                _progress.Bounds=R(18,y+48,w-36,16);_elapsed.Bounds=R(18,y+63,46,13);_duration.Bounds=R(w-64,y+63,46,13);
                _transportBounds=R(18,y+82,w-36,44);_lyricBounds=R(18,y+136,w-36,36);
            }
            else if(poster)
            {
                if(art)_artBounds=R(0,0,w,176);
                int y=art?124:30;
                _title.Bounds=R(18,y,w-36,28);_artist.Bounds=R(18,y+28,w-36,20);
                _progress.Bounds=R(18,y+54,w-36,16);_elapsed.Bounds=R(18,y+70,46,13);_duration.Bounds=R(w-64,y+70,46,13);
                _transportBounds=R(18,y+90,w-36,44);_lyricBounds=R(18,y+144,w-36,36);
            }
            else if(nordic)
            {
                if(art)_artBounds=R(0,0,w,320);
                _lyricBounds=R(16,76,w-32,134);
                if(_nordicLyricsOpen)
                {
                    _artist.Bounds=R(18,28,w-110,16);
                    _title.Bounds=R(18,43,w-110,28);
                }
                else
                {
                    _artist.Bounds=R(18,174,w-72,17);
                    _title.Bounds=R(18,190,w-72,28);
                }
                if(_nordicLyricsOpen)
                {
                    _progress.Bounds=R(18,216,w-36,14);
                    _elapsed.Bounds=R(18,230,48,14);_duration.Bounds=R(w-66,230,48,14);
                    _transportBounds=R(18,252,w-36,46);
                }
                else
                {
                    _progress.Bounds=R(18,224,w-36,14);
                    _elapsed.Bounds=R(18,238,48,14);_duration.Bounds=R(w-66,238,48,14);
                    _transportBounds=R(18,258,w-36,46);
                }
            }
            else if(glass)
            {
                // Layered frosted glass horizontal card: quiet utility icons above
                // the rounded cover on the left; crisp title, Lyrics pill, artist,
                // inline progress, and a clear-glass transport capsule on the right.
                if(art)_artBounds=R(16,36,98,98);
                int tx=130;
                _title.Bounds=R(tx,18,w-tx-82,27);
                _artist.Bounds=R(tx,45,w-tx-18,18);
                _elapsed.Bounds=R(tx,71,34,16);_duration.Bounds=R(w-50,71,34,16);
                _progress.Bounds=R(tx+36,73,w-tx-36-52,14);
                _transportBounds=R(tx,97,w-tx-16,38);
                _lyricBounds=R(20,148,w-40,34);
            }
            else if(editorial)
            {
                int shift=art?0:22;
                if(art)_artBounds=knit?R(18,34,82,92):R(20,38,94,104);
                int tx=art?(knit?116:132):18;
                if(knit)
                {
                    _title.Bounds=R(tx,36-shift,w-tx-16,46);_artist.Bounds=R(tx,84-shift,w-tx-16,28);
                    _lyricBounds=R(18,140-shift,w-36,38);
                    _progress.Bounds=R(18,184-shift,w-36,16);_elapsed.Bounds=R(18,199-shift,46,13);_duration.Bounds=R(w-64,199-shift,46,13);
                    _transportBounds=R(18,216-shift,w-36,48);
                }
                else
                {
                    _title.Bounds=R(tx,40-shift,w-tx-16,44);_artist.Bounds=R(tx,86-shift,w-tx-16,28);
                    _lyricBounds=R(20,128-shift,w-40,40);
                    _progress.Bounds=R(20,174-shift,w-40,16);_elapsed.Bounds=R(20,189-shift,46,13);_duration.Bounds=R(w-66,189-shift,46,13);
                    _transportBounds=R(20,208-shift,w-40,46);
                }
            }
            else if(console)
            {
                if(art)_artBounds=R(18,36,44,46);
                int tx=art?76:18;
                _title.Bounds=R(tx,34,w-tx-18,24);_artist.Bounds=R(tx,58,w-tx-18,20);
                _lyricBounds=R(18,86,w-36,32);
                _progress.Bounds=R(18,124,w-36,16);_elapsed.Bounds=R(18,139,46,13);_duration.Bounds=R(w-64,139,46,13);
                _transportBounds=R(18,156,w-36,42);
            }
            else if(deck)
            {
                if(art)_artBounds=R(16,34,56,64);
                int tx=art?84:18;
                int right=w-124;
                _title.Bounds=R(tx,32,right-tx,24);_artist.Bounds=R(tx,57,right-tx,32);
                _transportBounds=R(w-120,30,110,92);
                _progress.Bounds=R(18,128,w-36,16);_elapsed.Bounds=R(18,143,46,13);_duration.Bounds=R(w-64,143,46,13);
                _lyricBounds=R(18,162,w-36,38);
            }
            else
            {
                if(art)_artBounds=R(18,42,78,78);
                int tx=art?110:18;
                _title.Bounds=R(tx,48,w-tx-18,27);_artist.Bounds=R(tx,76,w-tx-18,38);
                _progress.Bounds=R(18,136,w-36,16);_elapsed.Bounds=R(18,151,46,13);_duration.Bounds=R(w-64,151,46,13);
                _transportBounds=R(18,172,w-36,50);_lyricBounds=R(18,232,w-36,42);
            }
            if(!nordic&&!glass)
            {
                if(!_hasTimeline)OffsetBelow(_progress.Top/s,-30);
                if(!_theme.ShowLyrics)OffsetBelow(_lyricBounds.Bottom/s,-(_lyricBounds.Height/s+8));
                if(_theme.Compact&&!deck)OffsetBelow(Math.Min(_progress.Top,_lyricBounds.Top)/s,-8);
            }
            float titleSize=nordic?(_nordicLyricsOpen?17.0f:19.0f):glass?17.5f:classic?16f:poster?18.6f:editorial?18.0f:stack?18.0f:console?14.8f:deck?14.8f:16.5f;
            ReplaceFont(_title, ThemePalette.MakeFont(_theme.TitleFamily, titleSize * s, !nordic && !glass));
            float artistSize=nordic?10.6f:glass?10.8f:classic?11.2f:poster?10.6f:editorial?10.6f:stack?10.3f:console?10.0f:deck?10.0f:10.5f;
            ReplaceFont(_artist, _theme.TextFont(artistSize * s, false));
            float lyricSize=nordic?10.8f:glass?(_glassLyricsOpen?12.2f:11.0f):classic?11.8f:(editorial&&!knit?11.0f:(knit?10.8f:10.4f));
            ReplaceFont(_lyricLine, ThemePalette.MakeFont(_theme.TextFamily, lyricSize * s, !nordic && !glass, classic));
            float timeSize=nordic?9.2f:glass?9.2f:classic?9.5f:8.8f;
            ReplaceFont(_elapsed,_theme.TextFont(timeSize*s,false));ReplaceFont(_duration,_theme.TextFont(timeSize*s,false));
            _lyricLine.Bounds=_lyricBounds;_lyricLine.TextAlign=ContentAlignment.MiddleCenter;_lyricLine.Visible=_theme.ShowLyrics&&(glass?_glassLyricsOpen:!nordic);
            _elapsed.TextAlign=ContentAlignment.MiddleLeft;_duration.TextAlign=ContentAlignment.MiddleRight;
            _progress.Visible=_elapsed.Visible=_duration.Visible=_hasTimeline;
            if(nordic&&_lyricsButton!=null)
            {
                _lyricsButton.Bounds=_nordicLyricsOpen?R(w-44,8,28,28):R(w-46,188,30,30);
                _lyricsButton.Visible=_theme.ShowLyrics;
                _lyricsButton.SetActive(_nordicLyricsOpen);
                _lyricsButton.AccessibleName=_nordicLyricsOpen?"Hide lyrics":"Show lyrics";
                _tips.SetToolTip(_lyricsButton,_nordicLyricsOpen?"Hide lyrics":"Show lyrics");
            }
            else if(glass&&_lyricsButton!=null)
            {
                // Compact frosted pill beside the title; unfolds a layered
                // clear-glass lyrics drawer below the transport row.
                _lyricsButton.Bounds=R(w-74,20,58,24);
                _lyricsButton.Visible=_theme.ShowLyrics;
                _lyricsButton.SetActive(_glassLyricsOpen);
                _lyricsButton.AccessibleName=_glassLyricsOpen?"Hide lyrics":"Show lyrics";
                _tips.SetToolTip(_lyricsButton,_glassLyricsOpen?"Hide lyrics":"Show lyrics");
            }
            else if(_lyricsButton!=null)_lyricsButton.Visible=false;
            for(int i=0;i<5;i++)
            {
                if(IsVinylCard(_theme)||IsRadioGlyphCard(_theme)||IsCyberDiscCard(_theme)||IsSunsetAnimeCard(_theme))
                {
                    _surfaceTheme = _theme;
                }
                else if(nordic) _buttons[i].Size=i==2?R(0,0,104,40).Size:R(0,0,38,38).Size;
                else if(glass) { int size=i==2?32:28; _buttons[i].Size=R(0,0,size,size).Size; }
                else { int size=i==2?(classic?42:44):(classic&&i>0&&i<4?38:30); _buttons[i].Size=R(0,0,size,size).Size; }
                _buttons[i].Top=_transportBounds.Top+(_transportBounds.Height-_buttons[i].Height)/2;
                ReplaceFont(_buttons[i],new Font("Segoe MDL2 Assets",(glass?13f:classic?14f:13.5f)*s,FontStyle.Regular,GraphicsUnit.Pixel));
            }
            if(nordic)
            {
                ClientSize=new Size((int)Math.Round(w*s),(int)Math.Round(320f*s));
            }
            else if(glass)
            {
                ClientSize=new Size((int)Math.Round(w*s),(int)Math.Round((_glassLyricsOpen?196f:152f)*s));
            }
            else
            {
                int bottom=Math.Max(_artist.Bottom,Math.Max(_artBounds.Bottom,_transportBounds.Bottom));
                if(_hasTimeline)bottom=Math.Max(bottom,_duration.Bottom);
                if(_theme.ShowLyrics)bottom=Math.Max(bottom,_lyricBounds.Bottom);
                ClientSize=new Size((int)Math.Round(w*s),bottom+(int)Math.Round((classic?9:12)*s));
            }
            _visibleMask=-1;SetAvailableButtons(_availableMask);
            if(glass)
            {
                _gripButton.Bounds=R(16,8,22,22);
                _resetButton.Bounds=R(41,8,22,22);
                _pinButton.Bounds=R(66,8,22,22);
            }
            else if(nordic)
            {
                if(_nordicLyricsOpen)
                {
                    _gripButton.Bounds=R(14,8,24,24);
                    _resetButton.Bounds=R(40,8,24,24);
                    _pinButton.Bounds=R(66,8,24,24);
                }
                else
                {
                    _gripButton.Bounds=R(w-88,7,26,26);
                    _resetButton.Bounds=R(w-61,7,26,26);
                    _pinButton.Bounds=R(w-34,7,26,26);
                }
            }
            else if(deck||console)
            {
                _gripButton.Bounds=R(12,5,24,24);
                _resetButton.Bounds=R(38,5,24,24);
                _pinButton.Bounds=R(64,5,24,24);
            }
            else if(classic)
            {
                _pinButton.Bounds=R(w-49,8,28,28);_resetButton.Bounds=R(w-81,8,28,28);
                _gripButton.Bounds=R(14,8,28,28);
            }
            else
            {
                _pinButton.Bounds=R(w-42,7,26,26);_resetButton.Bounds=R(w-68,7,26,26);
                _gripButton.Bounds=R(12,7,26,26);
            }
            int x=Math.Max(screen.Left,Math.Min(_anchor.X,screen.Right-Width));
            int above=_taskbarBounds.Top-_popupGap-screen.Top,below=screen.Bottom-_taskbarBounds.Bottom-_popupGap;
            int screenY=above>=Height||above>=below?_taskbarBounds.Top-_popupGap-Height:_taskbarBounds.Bottom+_popupGap;
            if(_pinned&&!resetPosition){x=Left;screenY=Top;}
            Location=new Point(Math.Max(screen.Left,Math.Min(x,screen.Right-Width)),Math.Max(screen.Top,Math.Min(screenY,screen.Bottom-Height)));
            _backdrop=PopupSurface.Configure(this,_theme);DropCardSurface();Invalidate(true);
        }
        private void ApplyVinylLayout(float expand)
        {
            float e = Math.Max(0f, Math.Min(1f, expand));
            float s = _scale;
            RectangleF card = VinylCardRect(e);
            bool expanded = e > 0.55f;
            _vinylControlsExpanded = expanded;
            RectangleF disc = expanded ? VinylCornerDiscRect() : VinylTopDiscRect(e);
            _artBounds = Rectangle.Round(disc);

            Color ink = _vinylDark ? VinylCard.DarkInk : VinylCard.Zinc900;
            Color muted = _vinylDark ? VinylCard.DarkMuted : VinylCard.Zinc600;

            float tx = card.X + 90f * s;
            float tw = Math.Max(40f * s, card.Right - 64f * s - tx);
            _title.TextAlign = ContentAlignment.MiddleLeft;
            _artist.TextAlign = ContentAlignment.MiddleLeft;
            ((PopupLabel)_title).WrapLines = false;
            ((PopupLabel)_artist).WrapLines = false;
            _title.Bounds = new Rectangle((int)tx, (int)(card.Y + 18f * s), (int)tw, (int)(26f * s));
            _artist.Bounds = new Rectangle((int)tx, (int)(card.Y + 44f * s), (int)tw, (int)(18f * s));
            ReplaceFont(_title, ThemePalette.MakeFont(_theme.TitleFamily, 17f * s, true));
            ReplaceFont(_artist, ThemePalette.MakeFont(_theme.TextFamily, 11.2f * s, false));
            _title.ForeColor = ink;
            _artist.ForeColor = muted;
            _title.Visible = expanded && !_vinylLyricsOpen;
            _artist.Visible = expanded && !_vinylLyricsOpen;

            float wellPad = 12f * s;
            float wellX = card.X + wellPad;
            float wellW = Math.Max(20f * s, card.Width - wellPad * 2f);
            float wellY = card.Y + (e * 80f + (1f - e) * 26f) * s;
            float wellH = (16f + 8f * e) * s;

            if (expanded)
            {
                _lyricBounds = new Rectangle((int)(card.X + 18f * s), (int)(card.Y + 14f * s), (int)Math.Max(40f * s, card.Width - 36f * s), (int)(56f * s));
                ReplaceFont(_lyricLine, ThemePalette.MakeFont(_theme.TextFamily, 11.6f * s, false));
                _lyricLine.Visible = _vinylLyricsOpen && _theme.ShowLyrics;
            }
            else
            {
                _lyricBounds = new Rectangle((int)(card.X + 12f * s), (int)(wellY + wellH + 3f * s), (int)Math.Max(40f * s, card.Width - 24f * s), (int)(22f * s));
                ReplaceFont(_lyricLine, ThemePalette.MakeFont(_theme.TextFamily, 9.2f * s, false));
                _lyricLine.Visible = _theme.ShowLyrics;
            }
            _lyricLine.Bounds = _lyricBounds;
            _lyricLine.TextAlign = ContentAlignment.MiddleCenter;
            _lyricLine.ForeColor = expanded ? ink : muted;

            float timeW = expanded ? 34f * s : 0f;
            _elapsed.TextAlign = ContentAlignment.MiddleLeft;
            _duration.TextAlign = ContentAlignment.MiddleRight;
            _elapsed.ForeColor = muted;
            _duration.ForeColor = muted;
            ReplaceFont(_elapsed, ThemePalette.MakeFont(_theme.TextFamily, 9.2f * s, false));
            ReplaceFont(_duration, ThemePalette.MakeFont(_theme.TextFamily, 9.2f * s, false));
            _elapsed.Bounds = new Rectangle((int)(wellX + 6f * s), (int)wellY, (int)Math.Max(1f, timeW), (int)wellH);
            _duration.Bounds = new Rectangle((int)(wellX + wellW - timeW - 6f * s), (int)wellY, (int)Math.Max(1f, timeW), (int)wellH);
            _elapsed.Visible = expanded && _hasTimeline;
            _duration.Visible = expanded && _hasTimeline;
            float px = wellX + (expanded ? timeW + 10f * s : 6f * s);
            float pw = Math.Max(20f * s, wellW - (expanded ? (timeW + 10f * s) * 2f : 12f * s));
            _progress.Bounds = new Rectangle((int)px, (int)wellY, (int)pw, (int)wellH);
            _progress.Visible = _hasTimeline;

            // Bottom transport row: Dark/Light toggle anchored on far LEFT,
            // Lyrics button anchored on far RIGHT, transport buttons in between.
            float rowTop = expanded ? (wellY + wellH + 10f * s) : (card.Y + 70f * s);
            float rowH = Math.Max(30f * s, card.Bottom - rowTop - 8f * s);
            _transportBounds = new Rectangle((int)(card.X + 8f * s), (int)rowTop, (int)Math.Max(40f * s, card.Width - 16f * s), (int)rowH);

            int modeSz = (int)Math.Round(28f * s);
            _vinylModeRect = new RectangleF(_transportBounds.Left + 2f * s, _transportBounds.Top + (_transportBounds.Height - modeSz) * 0.5f, modeSz, modeSz);

            int btnSize = (int)Math.Round((expanded ? 34f : 30f) * s);
            int[] showOrder = expanded ? new[] { 0, 1, 2, 3, 4 } : new[] { 1, 2, 3, 4 };
            for (int i = 0; i < 5; i++)
            {
                _buttons[i].Visible = false;
                _buttons[i].Size = new Size(btnSize, btnSize);
                _buttons[i].Top = _transportBounds.Top + (_transportBounds.Height - btnSize) / 2;
            }
            float availLeft = _vinylModeRect.Right + 2f * s;
            float availW = Math.Max(20f * s, _transportBounds.Right - availLeft);
            float slot = availW / showOrder.Length;
            for (int k = 0; k < showOrder.Length; k++)
            {
                int idx = showOrder[k];
                bool avail = idx == 4 ? _theme.ShowLyrics : (_availableMask == 0 || (_availableMask & (1 << idx)) != 0);
                _buttons[idx].Left = (int)Math.Round(availLeft + slot * (k + 0.5f) - btnSize * 0.5f);
                _buttons[idx].Visible = avail;
            }

            if (_lyricsButton != null) _lyricsButton.Visible = false;
            _buttons[0].AccessibleName = _vinylShuffle ? "Shuffle" : "Repeat";
            _tips.SetToolTip(_buttons[0], _vinylShuffle ? "Shuffle" : "Repeat");
            _buttons[4].AccessibleName = _vinylLyricsOpen ? "Hide lyrics" : "Show lyrics";
            _tips.SetToolTip(_buttons[4], _vinylLyricsOpen ? "Hide lyrics" : "Show lyrics");
            int uSize = (int)Math.Round(18f * s);
            _gripButton.Visible = true;
            _pinButton.Visible = true;
            _resetButton.Visible = expanded;
            if (expanded)
            {
                _gripButton.Bounds = new Rectangle((int)(card.Right - uSize * 3f - 10f * s), (int)(card.Y + 6f * s), uSize, uSize);
                _resetButton.Bounds = new Rectangle((int)(card.Right - uSize * 2f - 8f * s), (int)(card.Y + 6f * s), uSize, uSize);
                _pinButton.Bounds = new Rectangle((int)(card.Right - uSize - 6f * s), (int)(card.Y + 6f * s), uSize, uSize);
            }
            else
            {
                _gripButton.Bounds = new Rectangle((int)(card.Right - uSize * 2f - 10f * s), (int)(card.Y + 5f * s), uSize, uSize);
                _pinButton.Bounds = new Rectangle((int)(card.Right - uSize - 7f * s), (int)(card.Y + 5f * s), uSize, uSize);
            }
        }

        private void ApplyRadioLayout()
        {
            float s = _scale;
            float pad = 4f * s;
            float size = RadioCanvasSize * s - pad * 2f;
            var body = new RectangleF(pad, pad, size, size);
            float bezel = 6f * s;
            var inner = RectangleF.Inflate(body, -bezel, -bezel);
            float grilleH = inner.Height * 0.575f;
            var grille = new RectangleF(inner.X, inner.Y, inner.Width, grilleH);
            _artBounds = Rectangle.Round(grille);

            // Compact frosted metadata + controls inside bottom of speaker grille
            float scrimX = grille.X + 12f * s, scrimW = grille.Width - 24f * s;
            float scrimY = grille.Bottom - 52f * s;
            _title.TextAlign = ContentAlignment.MiddleCenter;
            _artist.TextAlign = ContentAlignment.MiddleCenter;
            ((PopupLabel)_title).WrapLines = false;
            ((PopupLabel)_artist).WrapLines = false;
            _title.Bounds = new Rectangle((int)scrimX, (int)scrimY, (int)scrimW, (int)(16f * s));
            _artist.Bounds = new Rectangle((int)scrimX, (int)(scrimY + 14f * s), (int)scrimW, (int)(13f * s));
            ReplaceFont(_title, ThemePalette.MakeFont(ThemePalette.UiFamily, 10.6f * s, true));
            ReplaceFont(_artist, ThemePalette.MakeFont(ThemePalette.UiFamily, 8.6f * s, false));
            _title.ForeColor = Color.FromArgb(24, 26, 30);
            _artist.ForeColor = Color.FromArgb(90, 94, 102);
            _title.Visible = true;
            _artist.Visible = true;

            // Compact synced lyric readout tucked cleanly into the upper speaker grille
            _lyricBounds = new Rectangle((int)(grille.X + 16f * s), (int)(grille.Y + 28f * s), (int)(grille.Width - 32f * s), (int)(32f * s));
            _lyricLine.Bounds = _lyricBounds;
            _lyricLine.TextAlign = ContentAlignment.MiddleCenter;
            _lyricLine.ForeColor = Color.FromArgb(32, 34, 40);
            ((PopupLabel)_lyricLine).WrapLines = true;
            ReplaceFont(_lyricLine, ThemePalette.MakeFont(ThemePalette.UiFamily, 9.2f * s, false));
            _lyricLine.Visible = _theme.ShowLyrics && !string.IsNullOrWhiteSpace(_lyricLine.Text);

            // Hide standard progress bar; the glowing red needle on the analog FM/AM dial IS the scrubber.
            _progress.Visible = false;
            _elapsed.Visible = false;
            _duration.Visible = false;

            int bSize = (int)Math.Round(20f * s);
            int rowY = (int)Math.Round(scrimY + 26f * s);
            _transportBounds = new Rectangle((int)(grille.X + grille.Width * 0.5f - bSize * 2f), rowY, bSize * 4, bSize);
            for (int i = 0; i < 5; i++)
            {
                _buttons[i].Size = new Size(bSize, bSize);
                _buttons[i].Top = rowY;
                ReplaceFont(_buttons[i], new Font("Segoe MDL2 Assets", 9.8f * s, FontStyle.Regular, GraphicsUnit.Pixel));
                _buttons[i].Visible = false;
            }
            int[] show = { 1, 2, 3 };
            float gap = 10f * s;
            float totalW = show.Length * bSize + (show.Length - 1) * gap;
            float startX = grille.X + (grille.Width - totalW) * 0.5f;
            for (int k = 0; k < show.Length; k++)
            {
                int idx = show[k];
                bool avail = _availableMask == 0 || (_availableMask & (1 << idx)) != 0;
                _buttons[idx].Left = (int)Math.Round(startX + k * (bSize + gap));
                _buttons[idx].Visible = avail;
            }

            if (_lyricsButton != null) _lyricsButton.Visible = false;
            _buttons[0].AccessibleName = _vinylShuffle ? "Shuffle" : "Repeat";
            _tips.SetToolTip(_buttons[0], _vinylShuffle ? "Shuffle" : "Repeat");
            _buttons[4].AccessibleName = _vinylLyricsOpen ? "Hide lyrics" : "Show lyrics";
            _tips.SetToolTip(_buttons[4], _vinylLyricsOpen ? "Hide lyrics" : "Show lyrics");
            int uSize = (int)Math.Round(18f * s);
            _gripButton.Bounds = new Rectangle((int)(grille.Right - uSize * 3f - 8f * s), (int)(grille.Y + 6f * s), uSize, uSize);
            _resetButton.Bounds = new Rectangle((int)(grille.Right - uSize * 2f - 6f * s), (int)(grille.Y + 6f * s), uSize, uSize);
            _pinButton.Bounds = new Rectangle((int)(grille.Right - uSize - 4f * s), (int)(grille.Y + 6f * s), uSize, uSize);
            _gripButton.Visible = true;
            _resetButton.Visible = true;
            _pinButton.Visible = true;
        }

        private void ApplyCyberLayout()
        {
            float s = _scale;
            float W = CyberCanvasW * s, H = CyberCanvasH * s;
            var sleeve = new RectangleF(14f * s, 14f * s, W * 0.56f, H - 30f * s);
            var artHud = new RectangleF(sleeve.X + 26f * s, sleeve.Y + 34f * s, 80f * s, 80f * s);
            _artBounds = Rectangle.Round(artHud);

            var hud = new RectangleF(sleeve.X + 114f * s, H - 118f * s, W - sleeve.X - 128f * s, 70f * s);
            _title.TextAlign = ContentAlignment.MiddleLeft;
            _artist.TextAlign = ContentAlignment.MiddleLeft;
            ((PopupLabel)_title).WrapLines = false;
            ((PopupLabel)_artist).WrapLines = false;
            _title.Bounds = new Rectangle((int)(hud.X + 10f * s), (int)(hud.Y + 11f * s), (int)(hud.Width - 20f * s), (int)(20f * s));
            _artist.Bounds = new Rectangle((int)(hud.X + 10f * s), (int)(hud.Y + 30f * s), (int)(hud.Width - 20f * s), (int)(13f * s));
            ReplaceFont(_title, ThemePalette.MakeFont(ThemePalette.TechFamily, 14.2f * s, true, true));
            ReplaceFont(_artist, ThemePalette.MakeFont(ThemePalette.TechFamily, 8.6f * s, false));
            _title.ForeColor = Color.White;
            _artist.ForeColor = Color.FromArgb(228, 216, 204, 255);
            _title.Visible = true;
            _artist.Visible = true;

            // Progress bar along bottom HUD hairline
            _elapsed.Visible = _hasTimeline;
            _duration.Visible = _hasTimeline;
            ReplaceFont(_elapsed, ThemePalette.MakeFont(ThemePalette.TechFamily, 7.5f * s, false));
            ReplaceFont(_duration, ThemePalette.MakeFont(ThemePalette.TechFamily, 7.5f * s, false));
            _elapsed.ForeColor = Color.FromArgb(215, 224, 214, 255);
            _duration.ForeColor = Color.FromArgb(215, 224, 214, 255);
            _elapsed.TextAlign = ContentAlignment.MiddleLeft;
            _duration.TextAlign = ContentAlignment.MiddleRight;
            _elapsed.Bounds = new Rectangle((int)(hud.X + 10f * s), (int)(hud.Bottom - 21f * s), (int)(32f * s), (int)(13f * s));
            _duration.Bounds = new Rectangle((int)(hud.Right - 42f * s), (int)(hud.Bottom - 21f * s), (int)(32f * s), (int)(13f * s));
            _progress.Bounds = new Rectangle((int)(hud.X + 44f * s), (int)(hud.Bottom - 21f * s), (int)Math.Max(20f * s, hud.Width - 88f * s), (int)(13f * s));
            _progress.Visible = _hasTimeline;

            // Top-right wireframe lyric badge (clears grommet punch hole, art HUD, and top-left window dots)
            var lyrBox = new RectangleF(hud.X, 56f * s, hud.Width - 34f * s, 36f * s);
            _lyricBounds = new Rectangle((int)(lyrBox.X + 8f * s), (int)(lyrBox.Y + 11f * s), (int)(lyrBox.Width - 16f * s), (int)(lyrBox.Height - 13f * s));
            _lyricLine.Bounds = _lyricBounds;
            _lyricLine.TextAlign = ContentAlignment.MiddleCenter;
            _lyricLine.ForeColor = Color.White;
            ReplaceFont(_lyricLine, ThemePalette.MakeFont(ThemePalette.TechFamily, 8.6f * s, false));
            _lyricLine.Visible = _theme.ShowLyrics && !string.IsNullOrWhiteSpace(_lyricLine.Text);

            // Compact brutalist transport buttons stacked neatly inside the sleeve below artwork
            int bSize = (int)Math.Round(24f * s);
            int trY = (int)Math.Round(artHud.Bottom + 12f * s);
            _transportBounds = new Rectangle((int)(sleeve.X + 26f * s), trY, (int)(86f * s), bSize);
            for (int i = 0; i < 5; i++)
            {
                _buttons[i].Size = new Size(bSize, bSize);
                _buttons[i].Top = trY;
                ReplaceFont(_buttons[i], new Font("Segoe MDL2 Assets", 10.5f * s, FontStyle.Regular, GraphicsUnit.Pixel));
                _buttons[i].Visible = false;
            }
            int[] show = { 1, 2, 3 };
            float gap = 5f * s;
            for (int k = 0; k < show.Length; k++)
            {
                int idx = show[k];
                bool avail = _availableMask == 0 || (_availableMask & (1 << idx)) != 0;
                _buttons[idx].Left = (int)Math.Round(_transportBounds.Left + k * (bSize + gap));
                _buttons[idx].Visible = avail;
            }

            if (_lyricsButton != null) _lyricsButton.Visible = false;
            _buttons[0].AccessibleName = _vinylShuffle ? "Shuffle" : "Repeat";
            _tips.SetToolTip(_buttons[0], _vinylShuffle ? "Shuffle" : "Repeat");
            _buttons[4].AccessibleName = _vinylLyricsOpen ? "Hide lyrics" : "Show lyrics";
            _tips.SetToolTip(_buttons[4], _vinylLyricsOpen ? "Hide lyrics" : "Show lyrics");
            int uSize = (int)Math.Round(18f * s);
            _gripButton.Bounds = new Rectangle((int)(sleeve.Right - uSize * 3f - 18f * s), (int)(sleeve.Y + 6f * s), uSize, uSize);
            _resetButton.Bounds = new Rectangle((int)(sleeve.Right - uSize * 2f - 16f * s), (int)(sleeve.Y + 6f * s), uSize, uSize);
            _pinButton.Bounds = new Rectangle((int)(sleeve.Right - uSize - 14f * s), (int)(sleeve.Y + 6f * s), uSize, uSize);
            _gripButton.Visible = true;
            _resetButton.Visible = true;
            _pinButton.Visible = true;
        }

        private void ApplySunsetLayout()
        {
            float s = _scale;
            float W = SunsetCanvasW * s, H = SunsetCanvasH * s;
            float pad = 4f * s;
            var inner = RectangleF.Inflate(new RectangleF(pad, pad, W - pad * 2f - 2f * s, H - pad * 2f - 3f * s), -5f * s, -5f * s);
            _artBounds = new Rectangle((int)(pad + 18f * s), (int)(pad + 20f * s), (int)(82f * s), (int)(88f * s));

            float tx = _artBounds.Right + 16f * s;
            float tw = Math.Max(40f * s, inner.Right - 14f * s - tx);
            _title.TextAlign = ContentAlignment.MiddleLeft;
            _artist.TextAlign = ContentAlignment.MiddleLeft;
            ((PopupLabel)_title).WrapLines = false;
            ((PopupLabel)_artist).WrapLines = false;
            _title.Bounds = new Rectangle((int)tx, (int)(inner.Y + 34f * s), (int)tw, (int)(26f * s));
            _artist.Bounds = new Rectangle((int)tx, (int)(inner.Y + 58f * s), (int)tw, (int)(18f * s));
            ReplaceFont(_title, ThemePalette.MakeFont(ThemePalette.UiFamily, 16.5f * s, true));
            ReplaceFont(_artist, ThemePalette.MakeFont(ThemePalette.UiFamily, 10.6f * s, false));
            _title.ForeColor = SunsetAnimeCard.CreamFrame;
            _artist.ForeColor = Color.FromArgb(240, 255, 226, 198);
            _title.Visible = true;
            _artist.Visible = true;

            // Minimal centered lyric strip just below title/artist
            _lyricBounds = new Rectangle((int)tx, (int)(inner.Y + 80f * s), (int)tw, (int)(32f * s));
            _lyricLine.Bounds = _lyricBounds;
            _lyricLine.TextAlign = ContentAlignment.MiddleLeft;
            _lyricLine.ForeColor = Color.FromArgb(248, 255, 246, 222);
            ReplaceFont(_lyricLine, ThemePalette.MakeFont(ThemePalette.UiFamily, 10.2f * s, false));
            _lyricLine.Visible = _theme.ShowLyrics;

            // Bottom frosted plum HUD: progress bar + timestamps + chunky anime play pill
            var hud = new RectangleF(inner.X + 8f * s, inner.Bottom - 62f * s, inner.Width - 16f * s, 54f * s);
            _elapsed.Visible = _hasTimeline;
            _duration.Visible = _hasTimeline;
            _progress.Visible = _hasTimeline;
            ReplaceFont(_elapsed, ThemePalette.MakeFont(ThemePalette.UiFamily, 8.8f * s, false));
            ReplaceFont(_duration, ThemePalette.MakeFont(ThemePalette.UiFamily, 8.8f * s, false));
            _elapsed.ForeColor = Color.FromArgb(236, 255, 226, 184);
            _duration.ForeColor = Color.FromArgb(236, 255, 226, 184);
            _elapsed.TextAlign = ContentAlignment.MiddleLeft;
            _duration.TextAlign = ContentAlignment.MiddleRight;
            _elapsed.Bounds = new Rectangle((int)(hud.X + 12f * s), (int)(hud.Y + 6f * s), (int)(34f * s), (int)(16f * s));
            _duration.Bounds = new Rectangle((int)(hud.Right - 46f * s), (int)(hud.Y + 6f * s), (int)(34f * s), (int)(16f * s));
            _progress.Bounds = new Rectangle((int)(hud.X + 48f * s), (int)(hud.Y + 6f * s), (int)Math.Max(20f * s, hud.Width - 96f * s), (int)(16f * s));

            int btnY = (int)Math.Round(hud.Y + 23f * s);
            _transportBounds = new Rectangle((int)(hud.X + 10f * s), btnY, (int)(hud.Width - 20f * s), (int)(26f * s));
            for (int i = 0; i < 5; i++)
            {
                int sz = i == 2 ? (int)Math.Round(26f * s) : (int)Math.Round(24f * s);
                _buttons[i].Size = new Size(i == 2 ? (int)Math.Round(36f * s) : sz, sz);
                _buttons[i].Top = btnY + (_transportBounds.Height - sz) / 2;
                ReplaceFont(_buttons[i], new Font("Segoe MDL2 Assets", 10.5f * s, FontStyle.Regular, GraphicsUnit.Pixel));
                _buttons[i].Visible = false;
            }
            int[] show = { 0, 1, 2, 3, 4 };
            float gap = 16f * s;
            float totalW = 0f;
            for (int k = 0; k < show.Length; k++) totalW += _buttons[show[k]].Width;
            totalW += gap * (show.Length - 1);
            float bx = hud.X + (hud.Width - totalW) * 0.5f;
            for (int k = 0; k < show.Length; k++)
            {
                int idx = show[k];
                bool avail = _availableMask == 0 || (_availableMask & (1 << idx)) != 0;
                _buttons[idx].Left = (int)Math.Round(bx);
                _buttons[idx].Visible = avail;
                bx += _buttons[idx].Width + gap;
            }

            if (_lyricsButton != null) _lyricsButton.Visible = false;
            int uSize = (int)Math.Round(20f * s);
            _gripButton.Bounds = new Rectangle((int)(inner.Right - uSize * 3f - 10f * s), (int)(inner.Y + 6f * s), uSize, uSize);
            _resetButton.Bounds = new Rectangle((int)(inner.Right - uSize * 2f - 8f * s), (int)(inner.Y + 6f * s), uSize, uSize);
            _pinButton.Bounds = new Rectangle((int)(inner.Right - uSize - 6f * s), (int)(inner.Y + 6f * s), uSize, uSize);
            _gripButton.Visible = true;
            _resetButton.Visible = true;
            _pinButton.Visible = true;
        }

        private void OffsetBelow(float logicalY,float logicalDelta)
        {
            int y=(int)Math.Round(logicalY*_scale),delta=(int)Math.Round(logicalDelta*_scale);
            foreach(var c in new Control[]{_progress,_elapsed,_duration})if(c.Top>=y)c.Top+=delta;
            if(_transportBounds.Top>=y)_transportBounds.Offset(0,delta);
            if(_lyricBounds.Top>=y)_lyricBounds.Offset(0,delta);
        }
        private Rectangle R(float x,float y,float w,float h) { return new Rectangle((int)Math.Round(x*_scale),(int)Math.Round(y*_scale),(int)Math.Round(w*_scale),(int)Math.Round(h*_scale)); }
        private static void ReplaceFont(Control control,Font font)
        {
            var previous=control.Font;
            // Control.Font ignores an equal replacement. Disposing that retained font
            // would break every subsequent label paint on a timeline/theme update.
            if(previous.Equals(font)){font.Dispose();return;}
            control.Font=font;previous.Dispose();
        }
        private int _availableMask;

        private void TogglePin()
        {
            _pinned = !_pinned;
            _pinButton.SetActive(_pinned);
            // reset button always visible
            Cursor drag = _pinned ? Cursors.SizeAll : Cursors.Default;
            Cursor = drag;
            _title.Cursor = _artist.Cursor = _lyricLine.Cursor = _elapsed.Cursor = _duration.Cursor = drag;
            LayoutPlayer(true);
            if (_pinned) Invalidate(true);
        }

        private void ToggleCardLyrics()
        {
            if(IsNordicCard(_theme))ToggleNordicLyrics();
            else if(IsLiquidGlassCard(_theme))ToggleGlassLyrics();
        }

        private void ToggleNordicLyrics()
        {
            if(!IsNordicCard(_theme)||!_theme.ShowLyrics)return;
            _nordicLyricsOpen=!_nordicLyricsOpen;
            _lyricsButton.SetActive(_nordicLyricsOpen);
            _tips.SetToolTip(_lyricsButton,_nordicLyricsOpen?"Hide lyrics":"Show lyrics");
            LayoutPlayer();
            Invalidate(true);
        }

        private void ToggleGlassLyrics()
        {
            if(!IsLiquidGlassCard(_theme)||!_theme.ShowLyrics)return;
            _glassLyricsOpen=!_glassLyricsOpen;
            _lyricsButton.SetActive(_glassLyricsOpen);
            _tips.SetToolTip(_lyricsButton,_glassLyricsOpen?"Hide lyrics":"Show lyrics");
            LayoutPlayer();
            Invalidate(true);
        }

        private void HookDrag(Control control)
        {
            control.MouseDown += (s, e) => { if (_pinned && e.Button == MouseButtons.Left) BeginDrag(); };
            control.MouseMove += (s, e) => DragTo();
            control.MouseUp += (s, e) => EndDrag();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_dragging && !Capture) EndDrag();
        }

        private void BeginDrag()
        {
            _dragging = true;
            _dragPointer = System.Windows.Forms.Cursor.Position;
            _dragOrigin = Location;
            Capture = true;
        }

        private void DragTo()
        {
            if (!_dragging) return;
            Point pointer = System.Windows.Forms.Cursor.Position;
            Rectangle screen = SystemInformation.VirtualScreen;
            int x = _dragOrigin.X + pointer.X - _dragPointer.X;
            int y = _dragOrigin.Y + pointer.Y - _dragPointer.Y;
            x = Math.Max(screen.Left - Width + 60, Math.Min(screen.Right - 60, x));
            y = Math.Max(screen.Top, Math.Min(screen.Bottom - 60, y));
            if (x == Left && y == Top) return;
            Location = new Point(x, y);
            if (IsLiquidGlassCard(_theme)) RefreshGlassBackdrop(false);
        }

        private void EndDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            Capture = false;
            if (Visible && IsLiquidGlassCard(_theme)) RefreshGlassBackdrop(false);
        }

        internal bool IsLyricLabel(IntPtr target)
        {
            return Visible && _lyricLine.IsHandleCreated && target == _lyricLine.Handle;
        }

        internal void SetManualRow(int row, double offset = 0)
        {
            _manualRow = row;
            _manualOffset = offset;
            UpdateLyricLine();
        }

        internal void SetLyrics(Lyrics lyrics)
        {
            if (_lyrics != lyrics) _manualRow = -1;
            _lyrics = lyrics;
            UpdateLyricLine();
        }

        private int CurrentLyricIndex()
        {
            if (_lyrics == null || _lyrics.Rows == null || _lyrics.Rows.Length == 0) return -1;
            int index = _manualRow >= 0
                ? (_lyrics.Lines.Count > 0 ? _lyrics.IndexAt(_seconds + _manualOffset) : _manualRow)
                : _lyrics.Lines.Count > 0
                ? _lyrics.IndexAt(_seconds)
                : (_length > 0 ? (int)(_seconds / _length * _lyrics.Rows.Length) : 0);
            return index >= 0 && index < _lyrics.Rows.Length ? index : -1;
        }

        private void UpdateLyricLine()
        {
            string text = "";
            if (_lyrics != null && _lyrics.Rows != null && _lyrics.Rows.Length > 0)
            {
                int index = CurrentLyricIndex();
                if (index >= 0) text = _lyrics.Rows[index] ?? "";
            }
            if (text == _lyricLine.Text) return;
            string previous = _lyricLine.Text ?? "";
            bool animate = Visible && !_preview && _lyricLine.Visible && previous.Length > 0 && text.Length > 0;
            _lyricLine.Text = text;
            if (IsCyberDiscCard(_theme) || IsRadioGlyphCard(_theme)) _lyricLine.Visible = _theme.ShowLyrics && !string.IsNullOrWhiteSpace(text);
            if (animate)
            {
                // Slide the outgoing line up and out while the new line rises
                // into place; DrawLyricLine eases both with the shared clock.
                _lyricPrevText = previous;
                _lyricAnimStartMs = _clock.ElapsedMilliseconds;
                UpdateAnimation();
            }
            else _lyricPrevText = "";
            Invalidate();
        }

        internal void PositionAt(Point anchor, Rectangle taskbarBounds, int gap)
        {
            if (_anchor == anchor && _taskbarBounds == taskbarBounds && _popupGap == gap) return;
            _anchor = anchor;
            _taskbarBounds = taskbarBounds;
            _popupGap = gap;
            LayoutPlayer();
        }

        internal void Open(Form owner, PlayingMedia media, Point anchor, Rectangle taskbarBounds, int gap)
        {
            PositionAt(anchor, taskbarBounds, gap);
            SetMedia(media);
            RefreshPlayer();
            if (owner != null && owner != this && Owner != owner) Owner = owner;
            if (!Visible) Show();
            LayoutPlayer();
        }

        internal void SetMedia(PlayingMedia media)
        {
            _media = media;
            _title.Text = !string.IsNullOrWhiteSpace(media.Title) ? media.Title : media.AppName;
            _artist.Text = !string.IsNullOrWhiteSpace(media.Artist) ? media.Artist : (!string.IsNullOrWhiteSpace(media.Title) && !string.Equals(media.AppName, media.Title, StringComparison.OrdinalIgnoreCase) ? media.AppName : "");
            string key = media.Source + "\n" + media.Title + "\n" + media.Artist + "\n" + media.Album;
            bool trackChanged = key != _artKey;
            bool updated = media.ArtworkRevision != _artRevision || !ReferenceEquals(media.Artwork, _artReference);
            if (!trackChanged && (_loadingArt || (!updated && (_artwork != null || DateTime.UtcNow < _retryArtAt)))) return;
            _artKey = key;
            _artRevision = media.ArtworkRevision;
            _artReference = media.Artwork;
            if (trackChanged || media.Artwork == null)
            {
                if (_artwork != null) { _artwork.Dispose(); _artwork = null; }
                _artDigest = null;
                DropCardSurface();
                if (_cardSurface != null) { _cardSurface.Dispose(); _cardSurface = null; }
                DropGlassBackdrop();
                Invalidate(true);
                LayoutPlayer();
            }
            if (trackChanged) Array.Clear(_rejected, 0, _rejected.Length);
            LoadCover(media, ++_artVersion);
        }

        private async void LoadCover(PlayingMedia media, int version)
        {
            _loadingArt = false;
            _retryArtAt = DateTime.UtcNow.AddSeconds(3);
            var artworkRef = media.Artwork;
            if (artworkRef == null) return;
            _loadingArt = true;
            try
            {
                byte[] bytes = await System.Threading.Tasks.Task.Run(async () =>
                {
                    using (var timeout = new CancellationTokenSource(3000))
                    using (var stream = await MediaMonitor.ReadOperationAsync(artworkRef.OpenReadAsync(), timeout.Token).ConfigureAwait(false))
                    using (var reader = new DataReader(stream.GetInputStreamAt(0)))
                    {
                        if (stream.Size == 0 || stream.Size > 8 * 1024 * 1024)
                            return (byte[])null;
                        uint count = await MediaMonitor.ReadOperationAsync(reader.LoadAsync((uint)stream.Size), timeout.Token).ConfigureAwait(false);
                        if (count == 0) return (byte[])null;
                        byte[] buf = new byte[count];
                        reader.ReadBytes(buf);
                        return buf;
                    }
                });
                if (bytes == null || IsDisposed || _artVersion != version) return;
                string digest;
                using (var hash = System.Security.Cryptography.SHA256.Create())
                    digest = Convert.ToBase64String(hash.ComputeHash(bytes));
                // Metadata and thumbnails can arrive separately. Compare the bytes
                // so fresh metadata can replace a delayed cover without repainting
                // the same image on every metadata poll.
                if (digest == _artDigest && _artwork != null) return;
                using (var data = new MemoryStream(bytes))
                using (var image = Image.FromStream(data))
                {
                    double scale = Math.Min(1, Math.Min(ClientSize.Width / (double)image.Width,
                        Screen.FromPoint(_anchor).WorkingArea.Height / (double)image.Height));
                    var artwork = new Bitmap(image, Math.Max(1, (int)Math.Round(image.Width * scale)),
                        Math.Max(1, (int)Math.Round(image.Height * scale)));
                    if (IsDisposed || _artVersion != version)
                    {
                        artwork.Dispose();
                        return;
                    }
                    if (_artwork != null) _artwork.Dispose();
                    _artwork = artwork;
                    _artDigest = digest;
                }
                LayoutPlayer();
                ArtworkChanged();
            }
            catch (Exception) { } // Media sessions can revoke artwork while switching tracks.
            finally { if (_artVersion == version) _loadingArt = false; }
        }

        private static string Clock(double seconds)
        {
            return ((int)seconds / 60) + ":" + ((int)seconds % 60).ToString("00");
        }

        private void RefreshPlayer()
        {
            int mask = 0;
            bool seek = false;
            try
            {
                if (_media != null && _media.Session != null)
                {
                    var session = _media.Session;
                    var info = session.GetPlaybackInfo();
                    var c = info.Controls;
                    bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    _playing = playing;
                    _buttons[2].Text = playing ? "\uE769" : "\uE768";
                    if (c.IsShuffleEnabled) mask |= 1;
                    if (c.IsPreviousEnabled) mask |= 2;
                    if (c.IsPlayPauseToggleEnabled || (playing ? c.IsPauseEnabled : c.IsPlayEnabled)) mask |= 4;
                    if (c.IsNextEnabled) mask |= 8;
                    if (c.IsRepeatEnabled) mask |= 16;
                    _buttons[0].ForeColor = info.IsShuffleActive == true ? PlayerAccent : _theme.Ink;
                    _buttons[4].ForeColor = info.AutoRepeatMode.GetValueOrDefault() != MediaPlaybackAutoRepeatMode.None ? PlayerAccent : _theme.Ink;
                    var timeline = session.GetTimelineProperties();
                    _start = timeline.StartTime;
                    _length = Math.Max(0, (timeline.EndTime - _start).TotalSeconds);
                    double advance = playing && timeline.LastUpdatedTime.Year > 1970 ?
                        Math.Max(0, (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds) * (info.PlaybackRate ?? 1) : 0;
                    _seconds = Math.Min(_length, Math.Max(0, (timeline.Position - _start).TotalSeconds + advance));
                    _animSeconds = _seconds;
                    _animAtMs = _clock.Elapsed.TotalMilliseconds;
                    _playRate = playing ? Math.Max(0, info.PlaybackRate ?? 1) : 0;
                    seek = c.IsPlaybackPositionEnabled && !_rejected[5] && _length > 0;
                }
                else { _seconds = _length = 0; _playing = false; _animSeconds = 0; _animAtMs = _clock.Elapsed.TotalMilliseconds; _playRate = 0; }
            }
            catch (Exception) { return; } // Keep the last complete controls while a media session updates.
            for (int i = 0; i < _buttons.Length; i++) if (_rejected[i]) mask &= ~(1 << i);
            SetAvailableButtons(mask);
            _progress.Enabled = seek && !_busy;
            _progress.Cursor = seek ? Cursors.Hand : Cursors.Default;
            bool hasTimeline = _length > 0;
            bool showStdTimeline = hasTimeline && !IsRadioGlyphCard(_theme);
            _progress.Visible = _elapsed.Visible = _duration.Visible = showStdTimeline;
            if (_hasTimeline != hasTimeline)
            {
                _hasTimeline = hasTimeline;
                LayoutPlayer();
            }
            _elapsed.Text = Clock(_seconds);
            _duration.Text = Clock(_length);
            _shownSecond = (int)_seconds;
            _progress.Invalidate();
            Invalidate();
            UpdateAnimation();
            UpdateLyricLine();
        }

        private float TargetProgress()
        {
            return _length > 0 ? (float)Math.Max(0, Math.Min(1, _seconds / _length)) : 0f;
        }

        private bool ProgressMoving()
        {
            if (_length <= 0) return false;
            float target = TargetProgress();
            if (_progressFraction < 0) return true;
            return Math.Abs(target - _progressFraction) > 0.0004f;
        }

        private bool LyricMoving()
        {
            return _lyricPrevText.Length > 0 && _clock.ElapsedMilliseconds - _lyricAnimStartMs < LyricAnimMs;
        }

        private bool NordicLyricMoving()
        {
            return _nordicTransition && _clock.ElapsedMilliseconds - _nordicAnimStartMs < NordicAnimMs;
        }

        private bool MotionActive()
        {
            if (_reduceAnimations)
            {
                return ProgressMoving() && _length > 0;
            }
            if (!_dragging && !_reduceAnimations && !_preview && !SystemInformation.HighContrast)
            {
                if (_glassHoverActive || _glassHoverAmt > 0.008f || _glassRippleAmp > 0.008f || _glassOpenBloom > 0.008f)
                    return true;
            }
            if (IsLiquidGlassCard(_theme) && !_externalPreviewBackdrop && !_preview && !SystemInformation.HighContrast)
                return true;
            if (IsVinylCard(_theme))
            {
                if (_playing) return true;
                if (_vinylHovered || _vinylExpand > 0.002f) return true;
            }
            if (IsCyberDiscCard(_theme) && _playing) return true;
            if (IsRadioGlyphCard(_theme) && (_radioHovered || _radioHoverAmt > 0.005f)) return true;
            return _playing || ProgressMoving() || LyricMoving() || NordicLyricMoving();
        }

        private void UpdateAnimation()
        {
            bool highFreq = !_reduceAnimations && (
                (IsVinylCard(_theme) && (_playing || _vinylHovered || _vinylExpand > 0.002f)) ||
                (IsCyberDiscCard(_theme) && _playing) ||
                (IsRadioGlyphCard(_theme) && (_radioHovered || _radioHoverAmt > 0.005f)) ||
                (_glassHoverActive || _glassHoverAmt > 0.008f || _glassRippleAmp > 0.008f || _glassOpenBloom > 0.008f) ||
                LyricMoving() || NordicLyricMoving());
            int desiredMs = highFreq ? 15 : (IsLiquidGlassCard(_theme) && !_playing && !ProgressMoving() && !LyricMoving() ? 66 : 33);
            if (_renderTimer.Interval != desiredMs) _renderTimer.Interval = desiredMs;
            bool run = Visible && !_preview && MotionActive();
            if (run) { if (!_renderTimer.Enabled) _renderTimer.Start(); }
            else if (_renderTimer.Enabled) _renderTimer.Stop();
        }

        private void OnRenderTick()
        {
            if (!Visible || _preview) { _renderTimer.Stop(); return; }
            double now = _clock.Elapsed.TotalMilliseconds;
            double dt = _lastTickMs > 0 ? now - _lastTickMs : 15.0;
            _lastTickMs = now;
            dt = Math.Max(1.0, Math.Min(64.0, dt));
            if (_length > 0)
            {
                if (_playing && _animAtMs > 0 && _playRate > 0)
                {
                    double elapsed = Math.Max(0, now - _animAtMs);
                    double seconds = _animSeconds + elapsed / 1000.0 * _playRate;
                    _seconds = Math.Min(_length, Math.Max(0, seconds));
                    int second = (int)_seconds;
                    if (second != _shownSecond)
                    {
                        _shownSecond = second;
                        _elapsed.Text = Clock(_seconds);
                    }
                }
                float target = TargetProgress();
                if (_progressFraction < 0) _progressFraction = target;
                if (Math.Abs(target - _progressFraction) > 0.00005f)
                {
                    _progressFraction = NativeGfx.SpringStep(_progressFraction, target, (float)dt, 85f, 0.0003f);
                    _progress.Invalidate();
                }
                else if (_progressFraction != target) { _progressFraction = target; _progress.Invalidate(); }
            }
            if (IsVinylCard(_theme))
            {
                if (_playing && !_reduceAnimations) _vinylAngle = (_vinylAngle + (float)(dt * 0.12)) % 360f;
                bool over = IsPointerOverVinyl();
                if (over) { _vinylHovered = true; _vinylHoverLeftMs = -100000; }
                else if (_vinylHovered)
                {
                    if (_vinylHoverLeftMs < 0) _vinylHoverLeftMs = (long)now;
                    else if (now - _vinylHoverLeftMs > 180.0) _vinylHovered = false;
                }
                float targetExp = _vinylHovered ? 1f : 0f;
                if (_reduceAnimations)
                {
                    if (Math.Abs(targetExp - _vinylExpand) > 0.01f) { _vinylExpand = targetExp; ApplyVinylLayout(_vinylExpand); }
                }
                else if (Math.Abs(targetExp - _vinylExpand) > 0.002f)
                {
                    float speed = _vinylHovered ? 9.5f : 8.0f;
                    _vinylExpand = NativeGfx.SpringStep(_vinylExpand, targetExp, (float)dt, 1000f / speed, 0.005f);
                    ApplyVinylLayout(_vinylExpand);
                }
            }
            else if (IsCyberDiscCard(_theme) && _playing && !_reduceAnimations)
            {
                _cyberDiscAngle = (_cyberDiscAngle + (float)(dt * 0.055)) % 360f;
            }
            else if (IsRadioGlyphCard(_theme))
            {
                Point p = PointToClient(System.Windows.Forms.Cursor.Position);
                _radioHovered = Visible && ClientRectangle.Contains(p);
                float target = _radioHovered ? 1f : 0f;
                if (_reduceAnimations)
                {
                    _radioHoverAmt = target;
                }
                else if (Math.Abs(target - _radioHoverAmt) > 0.004f)
                {
                    _radioHoverAmt = NativeGfx.SpringStep(_radioHoverAmt, target, (float)dt, 120f, 0.01f);
                }
            }
            bool fxChanged = false;
            if (!_dragging && !_reduceAnimations && !_preview && !SystemInformation.HighContrast)
            {
                // Theme-matched cursor-reactive hover bloom, velocity sheen, corner prism, and ripples across ALL popups.
                Point cp = PointToClient(System.Windows.Forms.Cursor.Position);
                bool inside = Visible && ClientRectangle.Contains(cp);
                if (inside && !_wasGlassHovered)
                {
                    _glassRipplePos = new PointF(cp.X, cp.Y);
                    _glassRippleT = 0f;
                    _glassRippleAmp = 0.72f;
                }
                _wasGlassHovered = inside;
                _glassHoverActive = inside;
                float targetAmt = inside ? 1f : 0f;
                if (inside)
                {
                    if (_glassHoverAmt < 0.02f) { _glassHoverPos = new PointF(cp.X, cp.Y); _glassVel = PointF.Empty; }
                    else
                    {
                        float nx = NativeGfx.SpringStep(_glassHoverPos.X, cp.X, (float)dt, 45f, 0.1f);
                        float ny = NativeGfx.SpringStep(_glassHoverPos.Y, cp.Y, (float)dt, 45f, 0.1f);
                        _glassVel = new PointF((nx - _glassHoverPos.X) * 0.08f, (ny - _glassHoverPos.Y) * 0.08f);
                        _glassHoverPos = new PointF(nx, ny);
                    }
                }
                else
                {
                    _glassVel = new PointF(_glassVel.X * 0.85f, _glassVel.Y * 0.85f);
                }
                _glassHoverAmt = NativeGfx.SpringStep(_glassHoverAmt, targetAmt, (float)dt, inside ? 85f : 220f, 0.006f);
                if (_glassRippleAmp > 0.008f)
                {
                    _glassRippleT += (float)(dt / 520.0);
                    if (_glassRippleT >= 1f) { _glassRippleT = 1f; _glassRippleAmp = 0f; }
                }
                if (_glassOpenBloom > 0.008f)
                    _glassOpenBloom = NativeGfx.SpringStep(_glassOpenBloom, 0f, (float)dt, 180f, 0.008f);
                if (IsLiquidGlassCard(_theme) && !_externalPreviewBackdrop && !_dragging)
                    RefreshGlassBackdrop(false);

                // Only run 60 fps while cursor/hover/ripple/bloom is ACTUALLY moving — saves ~30% CPU when sitting still!
                fxChanged = Math.Abs(_glassHoverPos.X - _lastRenderedFxPos.X) > 0.6f
                    || Math.Abs(_glassHoverPos.Y - _lastRenderedFxPos.Y) > 0.6f
                    || Math.Abs(_glassHoverAmt - _lastRenderedFxAmt) > 0.006f
                    || Math.Abs(_glassRippleT - _lastRenderedRipT) > 0.005f
                    || Math.Abs(_glassOpenBloom - _lastRenderedBloom) > 0.006f;
                bool activeFxMotion = fxChanged || _glassRippleAmp > 0.008f || _glassOpenBloom > 0.008f;
                int desiredMs = activeFxMotion ? 16 : (IsLiquidGlassCard(_theme) && !_playing && !ProgressMoving() && !LyricMoving() ? 100 : 33);
                if (_renderTimer.Interval != desiredMs) _renderTimer.Interval = desiredMs;
                if (fxChanged)
                {
                    _lastRenderedFxPos = _glassHoverPos;
                    _lastRenderedFxAmt = _glassHoverAmt;
                    _lastRenderedRipT = _glassRippleT;
                    _lastRenderedBloom = _glassOpenBloom;
                }
            }
            UpdateLyricLine();
            if (_lyricPrevText.Length > 0 && now - _lyricAnimStartMs >= LyricAnimMs) _lyricPrevText = "";
            if (_nordicTransition && now - _nordicAnimStartMs >= NordicAnimMs) _nordicTransition = false;
            bool otherAnim = _playing || ProgressMoving() || LyricMoving() || NordicLyricMoving()
                || (IsVinylCard(_theme) && (_vinylHovered || _vinylExpand > 0.002f))
                || (IsRadioGlyphCard(_theme) && (_radioHovered || _radioHoverAmt > 0.005f))
                || _surfaceDirty;
            if (fxChanged || otherAnim) Invalidate();
            if (!MotionActive()) _renderTimer.Stop();
        }

        private void SetAvailableButtons(int mask)
        {
            _availableMask = mask;
            if (mask == _visibleMask) return;
            _visibleMask = mask;
            if(IsVinylCard(_theme))
            {
                ApplyVinylLayout(_vinylExpand);
                return;
            }
            if(IsRadioGlyphCard(_theme))
            {
                ApplyRadioLayout();
                return;
            }
            if(IsCyberDiscCard(_theme))
            {
                ApplyCyberLayout();
                return;
            }
            if(IsSunsetAnimeCard(_theme))
            {
                ApplySunsetLayout();
                return;
            }
            if(IsNordicCard(_theme))
            {
                // Reference card exposes only previous / Pause pill / next.
                for(int i=0;i<5;i++)_buttons[i].Visible=false;
                int margin=(int)Math.Round(30f*_scale);
                _buttons[1].Left=margin;
                _buttons[2].Left=(ClientSize.Width-_buttons[2].Width)/2;
                _buttons[3].Left=ClientSize.Width-margin-_buttons[3].Width;
                _buttons[2].Visible=(mask&4)!=0;
                _buttons[1].Visible=(mask&2)!=0;
                _buttons[3].Visible=(mask&8)!=0;
                return;
            }
            if(IsLiquidGlassCard(_theme))
            {
                // Spread the transport icons evenly inside the clear-glass
                // capsule panel on the right side of the horizontal card.
                int availableCount=0;
                for(int i=0;i<5;i++)if((mask&(1<<i))!=0)availableCount++;
                if(availableCount==0)return;
                float colLeft=_transportBounds.Left+8f*_scale;
                float colRight=_transportBounds.Right-8f*_scale;
                if(colRight-colLeft<40f*_scale)return;
                float slot=(colRight-colLeft)/availableCount;
                int slotIndex=0;
                for(int i=0;i<5;i++)
                {
                    bool available=(mask&(1<<i))!=0;
                    _buttons[i].Visible=available;
                    if(!available)continue;
                    float centerX=colLeft+slot*(slotIndex+0.5f);
                    _buttons[i].Left=(int)Math.Round(centerX-_buttons[i].Width/2f);
                    _buttons[i].Top=_transportBounds.Top+(_transportBounds.Height-_buttons[i].Height)/2;
                    slotIndex++;
                }
                return;
            }
            int count = 0;
            for (int i = 0; i < 5; i++) if ((mask & (1 << i)) != 0) count++;
            if(_theme.Layout==PopupLayout.Deck)
            {
                float w=ClientSize.Width/_scale;
                _buttons[2].Bounds=R(w-86,50,48,48);_buttons[1].Bounds=R(w-131,58,30,30);_buttons[3].Bounds=R(w-38,58,30,30);
                _buttons[0].Bounds=R(w-117,112,22,22);_buttons[4].Bounds=R(w-43,112,22,22);
                for(int i=0;i<5;i++)_buttons[i].Visible=(mask&(1<<i))!=0;
                return;
            }
            int total=0;
            for(int i=0;i<5;i++)if((mask&(1<<i))!=0)total+=_buttons[i].Width;
            int gap=(int)Math.Round(17*_scale);total+=Math.Max(0,count-1)*gap;
            int left=(ClientSize.Width-total)/2;
            for(int i=0;i<5;i++)
            {
                bool available=(mask&(1<<i))!=0;_buttons[i].Visible=available;
                if(!available)continue;_buttons[i].Left=left;left+=_buttons[i].Width+gap;
            }
        }

        private float ProgressFraction()
        {
            float target = TargetProgress();
            if (_progressFraction < 0) return target;
            return (float)Math.Max(0, Math.Min(1, _progressFraction));
        }

        private static void FillPill(Graphics g, float x, float y, float w, float h, float radius, Brush brush)
        {
            if (w <= 0.01f || h <= 0.01f) return;
            using (var path = LiquidGlass.RoundedRect(new RectangleF(x, y, w, h), radius))
                g.FillPath(brush, path);
        }

        private static void StrokePill(Graphics g, float x, float y, float w, float h, float radius, Pen pen)
        {
            if (w <= 0.01f || h <= 0.01f) return;
            using (var path = LiquidGlass.RoundedRect(new RectangleF(x, y, w, h), radius))
                g.DrawPath(pen, path);
        }

        private void DrawProgressKnob(Graphics g, float x, float cy, float cap, Color glowColor, Color ringColor, Color coreColor)
        {
            float core = cap * .62f;
            using (var shadow = new SolidBrush(Color.FromArgb(54, 0, 0, 0)))
                g.FillEllipse(shadow, x - shadowSize(cap), cy - shadowSize(cap) + 1.2f * _scale, shadowSize(cap) * 2f, shadowSize(cap) * 2f);
            if (glowColor.A > 0)
                using (var halo = new SolidBrush(glowColor))
                    g.FillEllipse(halo, x - cap, cy - cap, cap * 2f, cap * 2f);
            using (var fill = new SolidBrush(coreColor))
                g.FillEllipse(fill, x - core, cy - core, core * 2f, core * 2f);
            if (ringColor.A > 0)
                using (var ring = new Pen(ringColor, Math.Max(1f, .17f * cap)))
                    g.DrawEllipse(ring, x - core, cy - core, core * 2f, core * 2f);
        }

        private static float shadowSize(float cap) { return cap * .58f; }

        private void PaintProgress(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = _scale;
            float W = _progress.Width, H = _progress.Height;
            if (W < 4f || H < 4f) return;
            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                float cy = H / 2f;
                float pad = Math.Max(1.5f, 2f * s);
                float left = pad, right = Math.Max(left + 2f, W - pad), span = right - left;
                float frac = ProgressFraction();
                float x = left + span * frac;
                float cap = Math.Max(3f, Math.Min(7.6f * s, cy - .6f));
                ThemePalette t = FrameTheme;
                Color c1 = t.Down, c2 = t.Up;
                int preset = _theme.Preset;

                if (IsNordicCard(_theme))
                {
                    // Bold white pill on a smoked track, finished with a crisp knob
                    // (Nordic card always sits on its dark cover veil).
                    float h = Math.Min(H - 4f * s, 4.8f * s);
                    if (h < 2.5f * s) h = 2.5f * s;
                    using (var trackShadow = new SolidBrush(Color.FromArgb(42, 0, 0, 0)))
                        FillPill(g, left, cy - h / 2f + 1.4f * s, span, h, h / 2f, trackShadow);
                    using (var trackFill = new SolidBrush(Color.FromArgb(94, 255, 255, 255)))
                        FillPill(g, left, cy - h / 2f, span, h, h / 2f, trackFill);
                    if (frac > 0.0005f)
                    {
                        float fw = Math.Max(h, span * frac);
                        using (var fill = new LinearGradientBrush(new RectangleF(left, cy - h / 2f, fw, h),
                            Color.FromArgb(255, 255, 255, 255), Color.FromArgb(232, 226, 242, 244), 0f))
                            FillPill(g, left, cy - h / 2f, fw, h, h / 2f, fill);
                        using (var sheen = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                            FillPill(g, left + 1f * s, cy - h / 2f + .8f * s, Math.Max(1f, fw - 2f * s), Math.Max(1f, h * .3f), h * .15f, sheen);
                    }
                    DrawProgressKnob(g, x, cy, Math.Min(cap, 5.8f * s), Color.FromArgb(58, 255, 255, 255),
                        Color.FromArgb(150, 232, 198, 164), Color.FromArgb(255, 255, 255, 255));
                    return;
                }

                if (IsLiquidGlassCard(_theme))
                {
                    // Sleek frosted capsule slider with soft ice-pearl fill.
                    float h = Math.Min(H - 4f * s, 4.2f * s);
                    if (h < 2.2f * s) h = 2.2f * s;
                    using (var track = new SolidBrush(Color.FromArgb(62, 255, 255, 255)))
                        FillPill(g, left, cy - h / 2f, span, h, h / 2f, track);
                    if (frac > 0.0005f)
                    {
                        float fw = Math.Max(h, span * frac);
                        using (var fill = new LinearGradientBrush(new RectangleF(left, cy - h / 2f, fw, h),
                            Color.FromArgb(245, 255, 255, 255), Color.FromArgb(236, 206, 230, 255), 0f))
                            FillPill(g, left, cy - h / 2f, fw, h, h / 2f, fill);
                    }
                    DrawProgressKnob(g, x, cy, Math.Min(cap, 5.2f * s), Color.FromArgb(44, 210, 232, 255),
                        Color.FromArgb(140, 255, 255, 255), Color.White);
                    return;
                }

                if (IsVinylCard(_theme))
                {
                    VinylCard.DrawSlider(g, new RectangleF(0f, 0f, W, H), frac, s, _vinylDark);
                    return;
                }

                if (preset == 2)
                {
                    // Glyph LED matrix: discrete lit cells with a smoothly filling
                    // leading cell, in the console's green→lime palette.
                    float gap = Math.Max(1f, 2f * s);
                    int n = Math.Max(8, (int)(span / (8f * s)));
                    float bw = (span - gap * (n - 1)) / n;
                    if (bw < 1.5f * s) { n = Math.Max(4, n / 2); bw = (span - gap * (n - 1)) / n; }
                    float bh = Math.Min(H - 4f * s, 6.4f * s);
                    if (bh < 2.5f * s) bh = 2.5f * s;
                    float full = frac * n;
                    int lit = (int)Math.Floor(full);
                    float part = full - lit;
                    using (var brush = new SolidBrush(Color.Black))
                    {
                        for (int i = 0; i < n; i++)
                        {
                            float bx = left + i * (bw + gap);
                            brush.Color = Color.FromArgb(t.Light ? 46 : 58, t.Ink);
                            FillPill(g, bx, cy - bh / 2f, bw, bh, 1.1f * s, brush);
                            float amt = i < lit ? 1f : i == lit ? part : 0f;
                            if (amt > 0.02f)
                            {
                                Color cell = ThemePalette.Mix(c1, c2, n > 1 ? i / (float)(n - 1) : 0f, 255);
                                brush.Color = cell;
                                float fw = Math.Max(1f, bw * amt);
                                FillPill(g, bx, cy - bh / 2f, fw, bh, 1.1f * s, brush);
                                if (fw > 2f * s && amt > .6f)
                                {
                                    brush.Color = Color.FromArgb(58, 255, 255, 255);
                                    FillPill(g, bx + .8f * s, cy - bh / 2f + .8f * s, Math.Max(1f, fw - 1.6f * s),
                                        Math.Max(1f, bh * .28f), 1f * s, brush);
                                }
                            }
                        }
                    }
                    return;
                }

                if (preset == 4)
                {
                    // Aurora ribbon: a thick gradient tube wrapped in layered
                    // glow, crowned by a luminous orb.
                    float h = Math.Min(H - 4f * s, 6.8f * s);
                    if (h < 2.8f * s) h = 2.8f * s;
                    using (var track = new SolidBrush(Color.FromArgb(46, t.Ink)))
                        FillPill(g, left, cy - h / 2f, span, h, h / 2f, track);
                    using (var rim = new Pen(Color.FromArgb(34, c1), Math.Max(1f, .8f * s)))
                        StrokePill(g, left, cy - h / 2f, span, h, h / 2f, rim);
                    if (frac > 0.0005f)
                    {
                        float fw = Math.Max(h, span * frac);
                        using (var glowWide = new Pen(Color.FromArgb(26, c1), h + 4.5f * s))
                        using (var glowTight = new Pen(Color.FromArgb(54, c2), h + 1.6f * s))
                        {
                            glowWide.StartCap = glowWide.EndCap = LineCap.Round;
                            glowTight.StartCap = glowTight.EndCap = LineCap.Round;
                            g.DrawLine(glowWide, left + h * .5f, cy, x, cy);
                            g.DrawLine(glowTight, left + h * .5f, cy, x, cy);
                        }
                        using (var fill = new LinearGradientBrush(new RectangleF(left, cy - h / 2f, fw, h), c1, c2, 0f))
                            FillPill(g, left, cy - h / 2f, fw, h, h / 2f, fill);
                        using (var sheen = new SolidBrush(Color.FromArgb(92, 255, 255, 255)))
                            FillPill(g, left + 1.2f * s, cy - h / 2f + .9f * s, Math.Max(1f, fw - 2.4f * s), Math.Max(1f, h * .28f), h * .14f, sheen);
                    }
                    DrawProgressKnob(g, x, cy, cap, Color.FromArgb(64, c2), Color.FromArgb(200, 255, 255, 255), Color.White);
                    return;
                }

                if (preset == 5)
                {
                    // Cyber slewed neon ribbon: skewed gradient fill segmented by
                    // dark slits, sharp white leading edge and square endpoint LED.
                    float h = Math.Min(H - 4f * s, 6.4f * s);
                    if (h < 2.8f * s) h = 2.8f * s;
                    float radius = 1.4f * s;
                    using (var track = new SolidBrush(Color.FromArgb(t.Light ? 40 : 64, t.Ink)))
                        FillPill(g, left, cy - h / 2f, span, h, radius, track);
                    using (var rim = new Pen(Color.FromArgb(70, c1), Math.Max(1f, .8f * s)))
                        StrokePill(g, left, cy - h / 2f, span, h, radius, rim);
                    float slant = 3.2f * s;
                    if (frac > 0.0005f)
                    {
                        float fw = Math.Max(h, span * frac);
                        var state = g.Save();
                        try
                        {
                            using (var clip = LiquidGlass.RoundedRect(new RectangleF(left, cy - h / 2f, span, h), radius))
                            {
                                g.SetClip(clip, CombineMode.Intersect);
                                using (var poly = new GraphicsPath())
                                {
                                    poly.AddPolygon(new[]
                                    {
                                        new PointF(left + slant, cy - h / 2f), new PointF(x + slant, cy - h / 2f),
                                        new PointF(x, cy + h / 2f), new PointF(left, cy + h / 2f)
                                    });
                                    using (var fill = new LinearGradientBrush(new RectangleF(left, cy - h / 2f, Math.Max(1f, fw + slant), h), c1, c2, 0f))
                                        g.FillPath(fill, poly);
                                }
                                using (var slit = new SolidBrush(Color.FromArgb(210, t.CardMid)))
                                    for (float sx = left + 9f * s; sx < x - 2f * s; sx += 11f * s)
                                        g.FillRectangle(slit, sx, cy - h / 2f, 1.7f * s, h);
                                using (var edge = new Pen(Color.FromArgb(235, 255, 255, 255), Math.Max(1.2f, 1.5f * s)))
                                    g.DrawLine(edge, x - .7f * s, cy - h / 2f + .8f * s, x - .7f * s, cy + h / 2f - .8f * s);
                            }
                        }
                        finally { g.Restore(state); }
                    }
                    float led = Math.Min(cap * .56f, 3.4f * s);
                    using (var halo = new SolidBrush(Color.FromArgb(60, c1)))
                        g.FillRectangle(halo, x - led - 2.2f * s, cy - led - 2.2f * s, (led + 2.2f * s) * 2f, (led + 2.2f * s) * 2f);
                    using (var square = new SolidBrush(Color.FromArgb(250, 240, 255, 255)))
                        g.FillRectangle(square, x - led, cy - led, led * 2f, led * 2f);
                    using (var rim = new Pen(Color.FromArgb(220, c1), Math.Max(1f, .9f * s)))
                        g.DrawRectangle(rim, x - led, cy - led, led * 2f, led * 2f);
                    return;
                }

                if (preset == 6)
                {
                    SunsetAnimeCard.DrawSlider(g, new RectangleF(0f, 0f, W, H), frac, s);
                    return;
                }

                if (preset == 7)
                {
                    // Soft Knit: dashed yarn track, stitched capsule fill and a
                    // fuzzy pom-pom marker.
                    using (var dashes = new Pen(Color.FromArgb(112, t.Muted), Math.Max(1.6f, 3.2f * s)))
                    {
                        dashes.DashStyle = DashStyle.Custom;
                        dashes.DashPattern = new[] { 1.35f, 1.05f };
                        dashes.StartCap = dashes.EndCap = LineCap.Round;
                        g.DrawLine(dashes, left, cy, right, cy);
                    }
                    if (frac > 0.0005f)
                    {
                        float fw = Math.Max(6f * s, span * frac);
                        float h = Math.Min(H - 4f * s, 6f * s);
                        if (h < 2.5f * s) h = 2.5f * s;
                        using (var fill = new LinearGradientBrush(new RectangleF(left, cy - h / 2f, fw, h), c1, c2, 0f))
                            FillPill(g, left, cy - h / 2f, fw, h, h / 2f, fill);
                        using (var stitches = new Pen(Color.FromArgb(144, 255, 248, 244), Math.Max(1f, 1.35f * s)))
                        {
                            stitches.DashStyle = DashStyle.Custom;
                            stitches.DashPattern = new[] { 1.05f, 1.35f };
                            stitches.StartCap = stitches.EndCap = LineCap.Round;
                            g.DrawLine(stitches, left + h * .45f, cy, left + fw - h * .25f, cy);
                        }
                        using (var tick = new Pen(Color.FromArgb(74, 255, 255, 255), Math.Max(1f, 1f * s)))
                            for (float sx = left + 2.5f * s; sx < left + fw - 2f * s; sx += 5.5f * s)
                                g.DrawLine(tick, sx, cy - h * .28f, sx + 1.5f * s, cy + h * .24f);
                    }
                    float pr = Math.Min(cap * .86f, 6f * s);
                    using (var halo = new SolidBrush(Color.FromArgb(42, c1)))
                        g.FillEllipse(halo, x - pr - 1.6f * s, cy - pr - 1.6f * s, (pr + 1.6f * s) * 2f, (pr + 1.6f * s) * 2f);
                    using (var pom = new LinearGradientBrush(new RectangleF(x - pr, cy - pr, pr * 2f, pr * 2f), c1, c2, 45f))
                        g.FillEllipse(pom, x - pr, cy - pr, pr * 2f, pr * 2f);
                    using (var hi = new SolidBrush(Color.FromArgb(120, 255, 248, 240)))
                        g.FillEllipse(hi, x - pr * .52f, cy - pr * .62f, pr * .72f, pr * .56f);
                    return;
                }

                // Default (Classic): restore original clean thin bar + 5px dot
                // with smooth interpolated playback position.
                if (_theme.Layout == PopupLayout.Classic)
                {
                    float y = H / 2f;
                    float kx = _length <= 0 ? 0f : (W - 5f * s) * frac;
                    using (var track = new SolidBrush(Color.FromArgb(50, t.Ink)))
                        g.FillRectangle(track, 0f, y, W, Math.Max(1.5f, 2f * s));
                    if (kx > 0.2f)
                        using (var fill = new SolidBrush(t.Down))
                            g.FillRectangle(fill, 0f, y, kx, Math.Max(1.5f, 2f * s));
                    float dot = 5f * s;
                    using (var knob = new SolidBrush(t.Ink))
                        g.FillEllipse(knob, kx, y - 2f * s, dot, dot);
                    return;
                }

                // Fallback: bold gradient pill with a glossy top highlight and a
                // crisp ringed knob.
                {
                    float h = Math.Min(H - 4f * s, 6.4f * s);
                    if (h < 2.6f * s) h = 2.6f * s;
                    using (var track = new SolidBrush(Color.FromArgb(t.Light ? 48 : 66, t.Ink)))
                        FillPill(g, left, cy - h / 2f, span, h, h / 2f, track);
                    using (var rim = new Pen(Color.FromArgb(t.Light ? 40 : 44, t.Ink), Math.Max(1f, .8f * s)))
                        StrokePill(g, left, cy - h / 2f, span, h, h / 2f, rim);
                    if (frac > 0.0005f)
                    {
                        float fw = Math.Max(h, span * frac);
                        using (var fill = new LinearGradientBrush(new RectangleF(left, cy - h / 2f, fw, h), c1, c2, 0f))
                            FillPill(g, left, cy - h / 2f, fw, h, h / 2f, fill);
                        using (var sheen = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                            FillPill(g, left + 1.2f * s, cy - h / 2f + .85f * s, Math.Max(1f, fw - 2.4f * s), Math.Max(1f, h * .3f), h * .15f, sheen);
                    }
                    DrawProgressKnob(g, x, cy, cap, Color.FromArgb(50, c1), Color.FromArgb(t.Light ? 210 : 190, c1), Color.White);
                }
            }
            finally { g.SmoothingMode = oldMode; }
        }

        private async void Command(int index, double fraction)
        {
            if (IsVinylCard(_theme) && index == 4)
            {
                _vinylLyricsOpen = !_vinylLyricsOpen;
                ApplyVinylLayout(_vinylExpand);
                Invalidate(true);
                return;
            }
            if (IsVinylCard(_theme) && index == 0)
            {
                _vinylShuffle = !_vinylShuffle;
            }
            if (_busy || _media == null || _media.Session == null) return;
            _busy = true;
            string track = _artKey;
            try
            {
                var session = _media.Session;
                var info = session.GetPlaybackInfo();
                Windows.Foundation.IAsyncOperation<bool> action;
                switch (index)
                {
                    case 0: action = session.TryChangeShuffleActiveAsync(info.IsShuffleActive != true); break;
                    case 1: action = session.TrySkipPreviousAsync(); break;
                    case 2:
                        if (info.Controls.IsPlayPauseToggleEnabled) action = session.TryTogglePlayPauseAsync();
                        else action = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ?
                            session.TryPauseAsync() : session.TryPlayAsync();
                        break;
                    case 3: action = session.TrySkipNextAsync(); break;
                    case 4: action = session.TryChangeAutoRepeatModeAsync(info.AutoRepeatMode == MediaPlaybackAutoRepeatMode.List ?
                        MediaPlaybackAutoRepeatMode.Track : info.AutoRepeatMode == MediaPlaybackAutoRepeatMode.Track ?
                        MediaPlaybackAutoRepeatMode.None : MediaPlaybackAutoRepeatMode.List); break;
                    default: action = session.TryChangePlaybackPositionAsync((_start + TimeSpan.FromSeconds(_length * fraction)).Ticks); break;
                }
                using (var timeout = new CancellationTokenSource(3000))
                {
                    bool accepted = await MediaMonitor.ReadOperationAsync(action, timeout.Token);
                    if (!accepted && _artKey == track) _rejected[index] = true;
                }
            }
            catch (Exception) { }
            finally { _busy = false; if (!IsDisposed) RefreshPlayer(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                DropCardSurface();
                if (_cardSurface != null) { _cardSurface.Dispose(); _cardSurface = null; }
                DropGlassBackdrop();
                ResetNordicLyricFonts();
                if (_frameBuffer != null) { _frameBuffer.Dispose(); _frameBuffer = null; }
                _timer.Dispose(); _renderTimer.Dispose(); _tips.Dispose();
                foreach(var label in new[] { _title,_artist,_lyricLine,_elapsed,_duration })label.Font.Dispose();
                foreach(var button in _buttons)button.Font.Dispose();
                if (_artwork != null) _artwork.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
