using System;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private int _popupGap, _artHeight;
        private bool _hasTimeline;
        private int _manualRow = -1;
        private double _manualOffset;
        internal event Action ResetLyricsRequested;
        private Bitmap _cardSurface, _previousGlyph;
        private readonly System.Diagnostics.Stopwatch _glyphClock = new System.Diagnostics.Stopwatch();
        private readonly System.Windows.Forms.Timer _glyphTimer = new System.Windows.Forms.Timer { Interval = 33 };
        private Point _waveOrigin;
        private ThemePalette _theme = ThemePalette.For(0, false);
        private Color PlayerAccent { get { return _theme.Light ? ThemePalette.Mix(_theme.Down, Color.White, .45, 255) : _theme.Down; } }
        private readonly bool[] _rejected = new bool[6];
        private int _visibleMask = -1;

        private readonly Label _lyricLine = Caption(false);
        private readonly CardButton _pinButton, _resetButton, _gripButton;
        private Lyrics _lyrics;
        private bool _pinned, _dragging;
        private Point _dragPointer, _dragOrigin;

        internal bool Pinned { get { return _pinned; } }

        internal void ApplyTheme(ThemePalette theme)
        {
            FinishGlyphMotion();
            _theme = theme;
            for (int i = 0; i < _buttons.Length; i++)
            {
                _buttons[i].SetTheme(theme);
                _buttons[i].ForeColor = i == 2 ? PlayerAccent : Color.White;
            }
            _pinButton.SetTheme(theme);
            _resetButton.SetTheme(theme);
            _gripButton.SetTheme(theme);
            _lyricLine.ForeColor = theme.Light ? ThemePalette.Mix(theme.Ink, Color.White, .25, 255) : Color.FromArgb(238, 241, 246);
            DropCardSurface();
            Invalidate(true);
        }

        private readonly Label _title = Caption(true), _artist = Caption(false);
        private readonly Label _elapsed = Caption(false), _duration = Caption(false);
        private readonly Panel _progress = new Panel();
        private readonly TransportButton[] _buttons = new TransportButton[5];
        private readonly ToolTip _tips = new ToolTip();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 500 };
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
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = Color.Black;
            _progress.BackColor = Color.Black;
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
            Controls.AddRange(new Control[] { _title, _artist, _lyricLine, _elapsed, _duration, _progress, _pinButton, _resetButton, _gripButton });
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
                    StartGlyphWave(new Point(button.Left + button.Width / 2, button.Top + button.Height / 2));
                    Command(command, 0);
                };
                _tips.SetToolTip(button, names[i]);
                _buttons[i] = button;
                Controls.Add(button);
            }
            _timer.Tick += (s, e) => RefreshPlayer();
            _glyphTimer.Tick += (s, e) => {
                if (_glyphClock.ElapsedMilliseconds >= 650) FinishGlyphMotion();
                Invalidate(true);
            };
            MouseDown += (s, e) => StartGlyphWave(e.Location);
            VisibleChanged += (s, e) => {
                _timer.Enabled = Visible;
                if (Visible) return;
                EndDrag();
                ++_artVersion;
                _artKey = null;
                _artReference = null;
                _artDigest = null;
                _loadingArt = false;
                _media = null;
                FinishGlyphMotion();
                DropCardSurface();
                if (_artwork != null) { _artwork.Dispose(); _artwork = null; }
            };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
            if (_theme == null) return;
            if (_cardSurface == null || _cardSurface.Size != ClientSize)
            {
                DropCardSurface();
                _cardSurface = new Bitmap(ClientSize.Width, ClientSize.Height);
                using (var g = Graphics.FromImage(_cardSurface))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Black);
                    var art = new Rectangle(0, 0, ClientSize.Width, Math.Max(1, _artHeight));
                    if (_artwork != null)
                    {
                        int width = Math.Max(1, Math.Min(art.Width, (int)Math.Round(art.Height * (_artwork.Width / (double)_artwork.Height))));
                        art = new Rectangle((ClientSize.Width - width) / 2, 0, width, art.Height);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(_artwork, art);
                        if (_theme.Glyph) PaintDither(g, _artwork, art);
                        var fade = Rectangle.FromLTRB(art.Left, art.Height * 7 / 8, art.Right, art.Bottom);
                        using (var shade = new LinearGradientBrush(fade, Color.FromArgb(0, 0, 0, 0),
                            Color.Black, LinearGradientMode.Vertical))
                        {
                            shade.InterpolationColors = new ColorBlend {
                                Positions = new[] { 0f, .55f, 1f },
                                Colors = new[] { Color.FromArgb(0, 0, 0, 0), Color.FromArgb(216, 0, 0, 0), Color.Black }
                            };
                            g.FillRectangle(shade, fade);
                        }
                        // Soft scrim behind the top bar so the pin, move and reset
                        // controls stay readable over bright artwork.
                        int scrim = Math.Max(1, (int)Math.Round(54 * (ClientSize.Width / 292f)));
                        using (var top = new LinearGradientBrush(new Rectangle(0, 0, ClientSize.Width, scrim),
                            Color.FromArgb(126, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), LinearGradientMode.Vertical))
                            g.FillRectangle(top, 0, 0, ClientSize.Width, scrim);
                    }
                    else
                    {
                        using (var note = new Font("Segoe UI Symbol", 26f))
                            TextRenderer.DrawText(g, "\u266B", note, new Rectangle(0, 0, art.Width, _title.Top),
                                Color.DimGray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                }
            }
            var target = e.Graphics;
            target.DrawImageUnscaled(_cardSurface, 0, 0);
            if (!_glyphTimer.Enabled) return;
            float t = Math.Min(1f, _glyphClock.ElapsedMilliseconds / 650f);
            float radiusPx = Math.Max(Width, Height) * 1.3f * t;
            var circle = new RectangleF(_waveOrigin.X - radiusPx, _waveOrigin.Y - radiusPx, 2*radiusPx + 1, 2*radiusPx + 1);
            if (_previousGlyph != null)
            {
                var state = target.Save();
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(circle);
                    target.SetClip(path, CombineMode.Exclude);
                    target.DrawImageUnscaled(_previousGlyph, 0, 0);
                }
                target.Restore(state);
            }
            using (var pen = new Pen(Color.FromArgb((int)(80 * (1-t)), _theme.Down), 2))
            {
                var clip = target.Save();
                target.SetClip(new Rectangle(0, 0, Width, _title.Top), CombineMode.Intersect);
                target.DrawEllipse(pen, circle);
                target.Restore(clip);
            }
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

        private void StartGlyphWave(Point origin)
        {
            if (!_theme.Glyph || !Visible || !SystemInformation.IsMenuAnimationEnabled) return;
            _waveOrigin = origin;
            _glyphClock.Restart();
            _glyphTimer.Start();
        }

        private void FinishGlyphMotion()
        {
            _glyphTimer.Stop();
            _glyphClock.Reset();
            if (_previousGlyph != null) { _previousGlyph.Dispose(); _previousGlyph = null; }
        }

        private void ArtworkChanged()
        {
            if (_theme.Glyph && Visible && SystemInformation.IsMenuAnimationEnabled)
            {
                FinishGlyphMotion();
                _previousGlyph = _cardSurface;
                _cardSurface = null;
                StartGlyphWave(new Point(ClientSize.Width / 2, _title.Top / 2));
            }
            else DropCardSurface();
            Invalidate(true);
        }

        private void DropCardSurface()
        {
            if (_cardSurface != null) { _cardSurface.Dispose(); _cardSurface = null; }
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
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
                Cursor = Cursors.Hand;
            }

            internal void SetTheme(ThemePalette theme)
            {
                if (theme != null) _theme = theme;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _pressed = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float stroke = Math.Max(1f, Math.Min(Width, Height) / 44f);
                float diameter = Math.Min(Width, Height) - 4f * stroke;
                if (diameter < 1) return;
                var bounds = new RectangleF((Width - diameter) / 2f, (Height - diameter) / 2f, diameter, diameter);

                Color tone = _primary ? _theme.Down : _theme.Up;
                double strength = _pressed ? .16 : _hover ? .40 : _raised ? .24 : .14;
                Color faceTop = ThemePalette.Mix(Color.FromArgb(22, 22, 22), tone, strength, 255);
                Color faceBottom = ThemePalette.Mix(Color.FromArgb(22, 22, 22), tone, strength * .50, 255);
                Color rimColor = _theme.MenuBorder;

                using (var face = new LinearGradientBrush(bounds, faceTop, faceBottom, LinearGradientMode.Vertical))
                using (var rim = new Pen(Focused && ShowFocusCues ? _theme.Down : rimColor, stroke))
                {
                    e.Graphics.FillEllipse(face, bounds);
                    e.Graphics.DrawEllipse(rim, bounds);
                }
                Color ink = Enabled ? ForeColor : _theme.Muted;
                if (_raised)
                {
                    var state = g.Save();
                    g.TranslateTransform(Width / 2f, Height / 2f);
                    g.ScaleTransform(stroke, stroke);
                    using (var brush = new SolidBrush(ink))
                    {
                        if (Text == "\uE769")
                        {
                            g.FillRectangle(brush, -6, -7, 4, 14);
                            g.FillRectangle(brush, 2, -7, 4, 14);
                        }
                        else
                        {
                            if (Text == "\uE892") g.ScaleTransform(-1, 1);
                            g.FillPolygon(brush, new[] { new Point(-5,-7), new Point(6,0), new Point(-5,7) });
                            if (!_primary) g.FillRectangle(brush, 6, -7, 2, 14);
                        }
                    }
                    g.Restore(state);
                }
                else TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        private enum CardGlyph { Pin, Reset, Grip }

        private sealed class CardButton : Control
        {
            private readonly CardGlyph _glyph;
            private bool _hover, _active;
            private ThemePalette _theme = ThemePalette.For(0, false);

            internal CardButton(CardGlyph glyph)
            {
                _glyph = glyph;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                    ControlStyles.SupportsTransparentBackColor | ControlStyles.StandardClick, true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
                TabStop = false;
                AccessibleRole = AccessibleRole.PushButton;
                AccessibleName = glyph == CardGlyph.Grip ? "Move player" :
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

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float diameter = Math.Min(ClientSize.Width, ClientSize.Height) - 2f;
                if (diameter <= 0) return;
                var circle = new RectangleF((Width - diameter) / 2, (Height - diameter) / 2, diameter, diameter);
                Color ink = _active ? _theme.Down : Color.White;
                using (var face = new SolidBrush(Color.FromArgb(_hover ? 228 : 185, 16, 17, 20)))
                using (var ring = new Pen(Color.FromArgb(_active ? 190 : _hover ? 130 : 65, ink)))
                {
                    g.FillEllipse(face, circle);
                    g.DrawEllipse(ring, circle);
                }
                float unit = diameter / 26f;
                var state = g.Save();
                g.TranslateTransform(Width / 2f, Height / 2f);
                if (_glyph == CardGlyph.Reset) DrawReset(g, unit, ink);
                else if (_glyph == CardGlyph.Grip) DrawGrip(g, unit, ink);
                else DrawPin(g, unit, ink);
                g.Restore(state);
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
            return new Label { BackColor = Color.Transparent, UseCompatibleTextRendering = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = title ? Color.White : Color.Silver,
                Font = new Font("Segoe UI", title ? 10 : 8, title ? FontStyle.Bold : FontStyle.Regular) };
        }

        private void LayoutPlayer(bool resetPosition = false)
        {
            Rectangle screen = Screen.FromPoint(_anchor).WorkingArea;
            float scale = ClientSize.Width / 292f;
            int controlsY = _hasTimeline ? 100 : 74;
            int footer = (int)Math.Ceiling((controlsY + 52) * scale);
            int above = _taskbarBounds.Top - _popupGap - screen.Top;
            int below = screen.Bottom - _taskbarBounds.Bottom - _popupGap;
            int space = Math.Min(screen.Height, Math.Max(above, below));
            int desired = _artwork == null ? (int)(115 * scale) :
                (int)Math.Min(int.MaxValue, Math.Round(ClientSize.Width * (_artwork.Height / (double)_artwork.Width)));
            _artHeight = Math.Max(1, Math.Min(desired, Math.Max(1, space - footer)));
            int height = _artHeight + footer;
            int x = Math.Max(screen.Left, Math.Min(_anchor.X, screen.Right - Width));
            int y = above >= height || above >= below ? _taskbarBounds.Top - _popupGap - height : _taskbarBounds.Bottom + _popupGap;
            Rectangle home = new Rectangle(x, Math.Max(screen.Top, Math.Min(y, screen.Bottom - height)), Width, height);
            // A pinned card keeps the spot the user dragged it to; it only follows
            // artwork-driven height changes and explicit resets.
            Bounds = _pinned && !resetPosition
                ? new Rectangle(Bounds.X, Bounds.Y, home.Width, home.Height)
                : home;

            _title.Top = _artHeight;
            _artist.Top = _title.Bottom;
            _lyricLine.Top = _artist.Bottom;
            _elapsed.Top = _duration.Top = _progress.Top = _artHeight + (int)Math.Round(72 * scale);
            foreach (var button in _buttons) button.Top = _artHeight + (int)Math.Round(controlsY * scale);

            int icon = Math.Max(24, (int)Math.Round(28 * scale));
            int margin = (int)Math.Round(9 * scale);
            _pinButton.Size = new Size(icon, icon);
            _resetButton.Size = new Size(icon, icon);
            _gripButton.Size = new Size(icon, icon);
            // Top bar: move handle on the left, pin and return-to-place on the right.
            _gripButton.Location = new Point(margin, margin);
            _pinButton.Location = new Point(ClientSize.Width - margin - icon, margin);
            _resetButton.Location = new Point(_pinButton.Left - icon - (int)Math.Round(6 * scale), margin);

            using (var shape = LiquidGlass.RoundedRect(ClientRectangle, 11f * scale)) Region = new Region(shape);
        }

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

        private void HookDrag(Control control)
        {
            control.MouseDown += (s, e) => { if (_pinned && e.Button == MouseButtons.Left) BeginDrag(); };
            control.MouseMove += (s, e) => DragTo();
            control.MouseUp += (s, e) => EndDrag();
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
            Location = new Point(x, y);
        }

        private void EndDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            Capture = false;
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

        private string _transcriptionText;
        internal void SetTranscription(string text)
        {
            _transcriptionText = text;
            UpdateLyricLine();
        }

        private void UpdateLyricLine()
        {
            string text = "";
            if (_lyrics != null && _lyrics.Rows != null && _lyrics.Rows.Length > 0)
            {
                int index = _manualRow >= 0
                    ? (_lyrics.Lines.Count > 0 ? _lyrics.IndexAt(_seconds + _manualOffset) : _manualRow)
                    : _lyrics.Lines.Count > 0
                    ? _lyrics.IndexAt(_seconds)
                    : (_length > 0 ? (int)(_seconds / _length * _lyrics.Rows.Length) : 0);
                if (index >= 0 && index < _lyrics.Rows.Length) text = _lyrics.Rows[index] ?? "";
            }
            if (!string.IsNullOrEmpty(_transcriptionText)) text = _transcriptionText;
            if (text == _lyricLine.Text) return;
            _lyricLine.Text = text;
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
            Show(owner);
            LayoutPlayer();
        }

        internal void SetMedia(PlayingMedia media)
        {
            _media = media;
            _title.Text = media.HasSong ? media.Title : media.AppName;
            _artist.Text = media.HasSong ? media.Artist : "";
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
                FinishGlyphMotion();
                DropCardSurface();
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
            if (media.Artwork == null) return;
            _loadingArt = true;
            try
            {
                using (var timeout = new CancellationTokenSource(3000))
                using (var stream = await MediaMonitor.ReadOperationAsync(media.Artwork.OpenReadAsync(), timeout.Token))
                using (var reader = new DataReader(stream.GetInputStreamAt(0)))
                {
                    if (stream.Size == 0 || stream.Size > 8 * 1024 * 1024)
                        return;
                    uint count = await MediaMonitor.ReadOperationAsync(reader.LoadAsync((uint)stream.Size), timeout.Token);
                    if (IsDisposed || _artVersion != version) return;
                    byte[] bytes = new byte[count];
                    reader.ReadBytes(bytes);
                    if (IsDisposed || _artVersion != version) return;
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
                    _buttons[2].Text = playing ? "\uE769" : "\uE768";
                    if (c.IsShuffleEnabled) mask |= 1;
                    if (c.IsPreviousEnabled) mask |= 2;
                    if (c.IsPlayPauseToggleEnabled || (playing ? c.IsPauseEnabled : c.IsPlayEnabled)) mask |= 4;
                    if (c.IsNextEnabled) mask |= 8;
                    if (c.IsRepeatEnabled) mask |= 16;
                    _buttons[0].ForeColor = info.IsShuffleActive == true ? PlayerAccent : Color.White;
                    _buttons[4].ForeColor = info.AutoRepeatMode.GetValueOrDefault() != MediaPlaybackAutoRepeatMode.None ? PlayerAccent : Color.White;
                    var timeline = session.GetTimelineProperties();
                    _start = timeline.StartTime;
                    _length = Math.Max(0, (timeline.EndTime - _start).TotalSeconds);
                    double advance = playing && timeline.LastUpdatedTime.Year > 1970 ?
                        Math.Max(0, (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds) * (info.PlaybackRate ?? 1) : 0;
                    _seconds = Math.Min(_length, Math.Max(0, (timeline.Position - _start).TotalSeconds + advance));
                    seek = c.IsPlaybackPositionEnabled && !_rejected[5] && _length > 0;
                }
                else _seconds = _length = 0;
            }
            catch (Exception) { return; } // Keep the last complete controls while a media session updates.
            for (int i = 0; i < _buttons.Length; i++) if (_rejected[i]) mask &= ~(1 << i);
            SetAvailableButtons(mask);
            _progress.Enabled = seek && !_busy;
            _progress.Cursor = seek ? Cursors.Hand : Cursors.Default;
            bool hasTimeline = _length > 0;
            _progress.Visible = _elapsed.Visible = _duration.Visible = hasTimeline;
            if (_hasTimeline != hasTimeline)
            {
                _hasTimeline = hasTimeline;
                LayoutPlayer();
            }
            _elapsed.Text = Clock(_seconds);
            _duration.Text = Clock(_length);
            _progress.Invalidate();
            UpdateLyricLine();
        }

        private void SetAvailableButtons(int mask)
        {
            if (mask == _visibleMask) return;
            _visibleMask = mask;
            int count = 0;
            for (int i = 0; i < 5; i++) if ((mask & (1 << i)) != 0) count++;
            int spacing = (int)(_buttons[2].Width * 1.25);
            int left = (ClientSize.Width - ((count - 1) * spacing + _buttons[2].Width)) / 2;
            for (int i = 0; i < 5; i++)
            {
                bool available = (mask & (1 << i)) != 0;
                _buttons[i].Visible = available;
                if (!available) continue;
                _buttons[i].Left = left;
                left += spacing;
            }
        }

        private void PaintProgress(object sender, PaintEventArgs e)
        {
            int y = _progress.Height / 2;
            int x = _length <= 0 ? 0 : (int)((_progress.Width-5) * _seconds / _length);
            using (var track = new SolidBrush(Color.FromArgb(74, 74, 74)))
                e.Graphics.FillRectangle(track, 0, y, _progress.Width, 2);
            using (var brush = new SolidBrush(PlayerAccent)) e.Graphics.FillRectangle(brush, 0, y, x, 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var knob = new SolidBrush(Color.White))
                e.Graphics.FillEllipse(knob, x, y-2, 5, 5);
        }

        private async void Command(int index, double fraction)
        {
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
            if (disposing)
            {
                DropCardSurface();
                FinishGlyphMotion();
                _glyphTimer.Dispose();
                _timer.Dispose(); _tips.Dispose();
                if (_artwork != null) _artwork.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
