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
        private readonly CardButton _pinButton, _resetButton, _gripButton;
        private Lyrics _lyrics;
        private bool _pinned, _dragging;
        private Point _dragPointer, _dragOrigin;

        internal bool Pinned { get { return _pinned; } }

        internal void ApplyTheme(ThemePalette theme)
        {
            if (theme == null) return;
            _theme = theme;_surfaceTheme=null;
            for (int i=0;i<_buttons.Length;i++) { _buttons[i].SetTheme(theme); _buttons[i].ForeColor=theme.Ink; }
            _pinButton.SetTheme(theme); _resetButton.SetTheme(theme); _gripButton.SetTheme(theme);
            _title.ForeColor=theme.Layout==PopupLayout.Poster?Color.White:theme.Ink;
            _artist.ForeColor=theme.Layout==PopupLayout.Poster?Color.FromArgb(230,Color.White):theme.Muted;
            _lyricLine.ForeColor=theme.Ink; _elapsed.ForeColor=_duration.ForeColor=theme.Muted;
            _backdrop=PopupSurface.Configure(this,theme);
            LayoutPlayer(); DropCardSurface(); Invalidate(true);
        }

        private readonly Label _title = Caption(true), _artist = Caption(false);
        private readonly Label _elapsed = Caption(false), _duration = Caption(false);
        private readonly Panel _progress = new SurfacePanel();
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
                    Command(command, 0);
                };
                _tips.SetToolTip(button, names[i]);
                _buttons[i] = button;
                Controls.Add(button);
            }
            _timer.Tick += (s, e) => RefreshPlayer();
            VisibleChanged += (s, e) => {
                _timer.Enabled = Visible && !_preview;
                if (Visible) return;
                EndDrag();
                ++_artVersion;
                _artKey = null;
                _artReference = null;
                _artDigest = null;
                _loadingArt = false;
                _media = null;
                DropCardSurface();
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
            }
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
            _composing=true;
            try
            {
                using(var frame=(Bitmap)_cardSurface.Clone())
                {
                    using(var g=Graphics.FromImage(frame))
                    {
                        g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                        foreach(Control control in Controls)
                        {
                            if(!control.Visible)continue;
                            var saved=g.Save();g.TranslateTransform(control.Left,control.Top);g.SetClip(control.ClientRectangle);
                            var label=control as Label;var transport=control as TransportButton;var card=control as CardButton;
                            if(label!=null)DrawLabel(g,label);
                            else if(transport!=null)transport.DrawFace(g);
                            else if(card!=null)card.DrawGlyph(g);
                            else if(control==_progress)PaintProgress(control,new PaintEventArgs(g,control.ClientRectangle));
                            g.Restore(saved);
                        }
                    }
                    PopupSurface.PresentLayered(this,frame);
                }
            }
            finally{_composing=false;}
        }
        private static void DrawLabel(Graphics g,Label label)
        {
            var caption=label as PopupLabel;bool wrap=caption!=null&&caption.WrapLines;
            using(var format=new StringFormat { Trimming=wrap?StringTrimming.EllipsisWord:StringTrimming.EllipsisCharacter,
                FormatFlags=wrap?0:StringFormatFlags.NoWrap,LineAlignment=StringAlignment.Center,
                Alignment=label.TextAlign==ContentAlignment.MiddleRight?StringAlignment.Far:label.TextAlign==ContentAlignment.MiddleCenter?StringAlignment.Center:StringAlignment.Near })
            using(var ink=new SolidBrush(CaptionColor(label)))
            {
                if(!wrap){g.DrawString(label.Text,label.Font,ink,label.ClientRectangle,format);return;}
                float size=label.Font.Size;
                Font fitted=null;
                try
                {
                    while(size>label.Font.Size*.84f&&g.MeasureString(label.Text,fitted??label.Font,new SizeF(label.Width,10000),format).Height>label.Height)
                    {size-=.5f;if(fitted!=null)fitted.Dispose();fitted=new Font(label.Font.FontFamily,size,label.Font.Style,GraphicsUnit.Pixel);}
                    g.DrawString(label.Text,fitted??label.Font,ink,label.ClientRectangle,format);
                }
                finally{if(fitted!=null)fitted.Dispose();}
            }
        }
        private static Color CaptionColor(Label label)
        {
            var popup=label.Parent as MusicPopup;if(popup==null)return label.ForeColor;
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
                byte[] bytes=new byte[data.Stride*bitmap.Height];System.Runtime.InteropServices.Marshal.Copy(data.Scan0,bytes,0,bytes.Length);
                for(int y=first;y<bitmap.Height;y++)
                {
                    float t=(y-first)/(float)Math.Max(1,fadeRows-1),opacity=1-t*t*(3-2*t);
                    for(int x=0;x<bitmap.Width;x++)for(int k=0;k<4;k++){int i=y*data.Stride+x*4+k;bytes[i]=(byte)Math.Round(bytes[i]*opacity);}
                }
                System.Runtime.InteropServices.Marshal.Copy(bytes,0,data.Scan0,bytes.Length);
            }
            finally{bitmap.UnlockBits(data);}
        }

        private void EnsureSurface()
        {
            if(_buildingSurface||ClientSize.Width<1||ClientSize.Height<1)return;
            if(_cardSurface!=null&&_cardSurface.Size==ClientSize)return;
            _buildingSurface=true;
            var next=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format32bppPArgb);
            try
            {
            using(var g=Graphics.FromImage(next))
            {
                g.Clear(Color.Transparent);g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                var surface=_theme.Layout==PopupLayout.Poster?_theme.OnSurface(ArtworkSurface()):_theme;
                _surfaceTheme=surface;
                PopupSurface.Draw(g,new RectangleF(.5f,.5f,Width-1,Height-1),surface,_scale,_backdrop);
                using(var cardClip=PopupSurface.Shape(new RectangleF(.5f,.5f,Width-1,Height-1),_theme,_scale))g.SetClip(cardClip);
                if(_artBounds.Width>0&&_artBounds.Height>0)
                {
                    RectangleF art=_artBounds;
                    var saved=g.Save();
                    bool knit=_theme.Preset==7;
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
                                    FadeArtwork(layer,(int)((_theme.Layout==PopupLayout.Poster?110:52)*_scale));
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
                            var top=new RectangleF(art.X,art.Y,art.Width,Math.Min(58*_scale,art.Height));
                            using(var shade=new LinearGradientBrush(top,Color.FromArgb(125,Color.Black),Color.Transparent,90f))g.FillRectangle(shade,top);
                        }
                    }
                    g.Restore(saved);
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
                if(_theme.Material==PopupMaterial.Glass)PopupSurface.Well(g,_transportBounds,_theme,28*_scale,14);
                if(_theme.Preset==7)
                {
                    using(var capsule=LiquidGlass.RoundedRect(_transportBounds,28*_scale))
                    using(var blush=new SolidBrush(Color.FromArgb(130,Color.FromArgb(255,243,244))))g.FillPath(blush,capsule);
                }
            }
                var previous=_cardSurface;_cardSurface=next;next=null;
                if(previous!=null)previous.Dispose();
            }
            finally{_buildingSurface=false;if(next!=null)next.Dispose();}
        }
        private GraphicsPath ArtShape(RectangleF r)
        {
            return LiquidGlass.RoundedRect(r,_theme.Layout==PopupLayout.Poster||_theme.Layout==PopupLayout.Classic?1:Math.Min(14,_theme.Radius)*_scale);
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
            _preview=true; _timer.Stop();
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
                bool square=palette.Glyph||palette.Preset==5;
                Color ink=Enabled?(ForeColor.ToArgb()==_theme.Down.ToArgb()?palette.Down:palette.Ink):palette.Muted;
                bool classic=palette.Layout==PopupLayout.Classic;
                if(_primary||(classic&&_raised))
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
                    using(var fill=new SolidBrush(Color.FromArgb(_pressed?40:22,palette.Ink)))g.FillEllipse(fill,bounds);
                if(Focused&&ShowFocusCues)using(var focus=new Pen(palette.Down,1.5f))g.DrawRectangle(focus,2,2,Width-4,Height-4);
                float glyphScale=_primary?Width/46f*1.1f:Math.Min(Width,Height)/32f;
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
                    ControlStyles.ResizeRedraw |
                    ControlStyles.SupportsTransparentBackColor | ControlStyles.StandardClick, true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
                TabStop = true;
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
                Color ink=_active?_theme.Down:_theme.Ink;
                if(_theme.Layout==PopupLayout.Poster||_theme.Layout==PopupLayout.Classic)ink=Color.White;
                if(_hover||_active||Focused)using(var face=new SolidBrush(Color.FromArgb(_hover?28:14,ink)))g.FillEllipse(face,1,1,diameter,diameter);
                if(Focused&&ShowFocusCues)using(var focus=new Pen(_theme.Down))g.DrawEllipse(focus,1,1,diameter,diameter);
                float unit=diameter/30f;var state=g.Save();g.TranslateTransform(Width/2f,Height/2f);
                if(_glyph==CardGlyph.Reset)DrawReset(g,unit,ink);else if(_glyph==CardGlyph.Grip)DrawGrip(g,unit,ink);else DrawPin(g,unit,ink);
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
            int w=classic?292:deck?376:console?352:editorial?(knit?336:344):poster?336:stack?328:340;
            _title.TextAlign=_artist.TextAlign=classic||stack?ContentAlignment.MiddleCenter:ContentAlignment.MiddleLeft;
            ((PopupLabel)_title).WrapLines=editorial;
            _artBounds=Rectangle.Empty;
            if(classic)
            {
                int ah=art?(_artwork==null?180:Math.Max(130,Math.Min(310,(int)Math.Round(w*_artwork.Height/(double)_artwork.Width)))):38;
                if(art)_artBounds=R(0,0,w,ah);
                _title.Bounds=R(15,ah, w-30,25);_artist.Bounds=R(15,ah+24,w-30,19);
                _lyricBounds=R(16,ah+44,w-32,34);
                _progress.Bounds=R(20,ah+81,w-40,12);_elapsed.Bounds=R(20,ah+94,52,13);_duration.Bounds=R(w-72,ah+94,52,13);
                _transportBounds=R(19,ah+114,w-38,46);
            }
            else if(stack)
            {
                if(art)_artBounds=R((w-152)/2f,42,152,152);
                int y=art?205:44;
                _title.Bounds=R(20,y,w-40,29);_artist.Bounds=R(20,y+32,w-40,23);
                _progress.Bounds=R(20,y+65,w-40,14);_elapsed.Bounds=R(20,y+81,52,13);_duration.Bounds=R(w-72,y+81,52,13);
                _transportBounds=R(20,y+105,w-40,52);_lyricBounds=R(20,y+171,w-40,44);
            }
            else if(poster)
            {
                if(art)_artBounds=R(0,0,w,282);
                int y=art?199:43;
                _title.Bounds=R(21,y,w-42,36);_artist.Bounds=R(21,y+37,w-42,26);
                _progress.Bounds=R(20,y+85,w-40,14);_elapsed.Bounds=R(20,y+101,52,13);_duration.Bounds=R(w-72,y+101,52,13);
                _transportBounds=R(20,y+127,w-40,52);_lyricBounds=R(20,y+190,w-40,46);
            }
            else if(editorial)
            {
                if(art)_artBounds=knit?R(24,43,106,122):R(24,46,116,128);
                int tx=art?(knit?151:157):24;
                _title.Bounds=R(tx,knit?57:62,w-tx-22,53);_artist.Bounds=R(tx,knit?111:118,w-tx-22,35);
                if(knit)
                {
                    _progress.Bounds=R(20,189,w-40,14);_elapsed.Bounds=R(20,205,52,13);_duration.Bounds=R(w-72,205,52,13);
                    _transportBounds=R(20,234,w-40,54);_lyricBounds=R(22,305,w-44,46);
                }
                else
                {
                    _lyricBounds=R(24,185,w-48,46);
                    _progress.Bounds=R(24,244,w-48,14);_elapsed.Bounds=R(24,260,52,13);_duration.Bounds=R(w-76,260,52,13);
                    _transportBounds=R(24,285,w-48,50);
                }
                if(!art)
                {
                    OffsetBelow(150,-36);
                }
            }
            else if(console)
            {
                if(art)_artBounds=R(20,43,52,54);
                int tx=art?88:20;
                _title.Bounds=R(tx,41,w-tx-20,27);_artist.Bounds=R(tx,70,w-tx-20,23);
                _lyricBounds=R(20,106,w-40,36);
                _progress.Bounds=R(20,151,w-40,12);_elapsed.Bounds=R(20,166,52,13);_duration.Bounds=R(w-72,166,52,13);
                _transportBounds=R(20,187,w-40,46);
            }
            else if(deck)
            {
                if(art)_artBounds=R(18,47,66,80);
                int tx=art?100:20;
                _title.Bounds=R(tx,47,240-tx,28);_artist.Bounds=R(tx,79,240-tx,43);
                _transportBounds=R(w-134,43,126,105);
                _progress.Bounds=R(20,162,w-40,12);_elapsed.Bounds=R(20,177,52,13);_duration.Bounds=R(w-72,177,52,13);
                _lyricBounds=R(20,198,w-40,38);
            }
            else
            {
                if(art)_artBounds=R(20,45,86,86);
                int tx=art?122:20;
                _title.Bounds=R(tx,52,w-tx-20,29);_artist.Bounds=R(tx,83,w-tx-20,41);
                _progress.Bounds=R(20,151,w-40,14);_elapsed.Bounds=R(20,167,52,13);_duration.Bounds=R(w-72,167,52,13);
                _transportBounds=R(20,190,w-40,56);_lyricBounds=R(20,258,w-40,46);
            }
            if(!_hasTimeline)OffsetBelow(_progress.Top/s,-30);
            if(!_theme.ShowLyrics)OffsetBelow(_lyricBounds.Bottom/s,-(_lyricBounds.Height/s+8));
            if(_theme.Compact&&!deck)OffsetBelow(Math.Min(_progress.Top,_lyricBounds.Top)/s,-8);
            float titleSize=classic?16:poster?25:editorial?22:stack?21:console?17:deck?17:19;
            ReplaceFont(_title, ThemePalette.MakeFont(_theme.TitleFamily, titleSize * s, true));
            ReplaceFont(_artist, _theme.TextFont(11.2f * s, false));
            ReplaceFont(_lyricLine, ThemePalette.MakeFont(_theme.TextFamily, (editorial && !knit ? 12.5f : 11.8f) * s, true, classic));
            ReplaceFont(_elapsed,_theme.TextFont(9.5f*s,false));ReplaceFont(_duration,_theme.TextFont(9.5f*s,false));
            _lyricLine.Bounds=_lyricBounds;_lyricLine.TextAlign=ContentAlignment.MiddleCenter;_lyricLine.Visible=_theme.ShowLyrics;
            _elapsed.TextAlign=ContentAlignment.MiddleLeft;_duration.TextAlign=ContentAlignment.MiddleRight;
            _progress.Visible=_elapsed.Visible=_duration.Visible=_hasTimeline;
            for(int i=0;i<5;i++)
            {
                int size=i==2?(classic?42:46):(classic&&i>0&&i<4?38:32);
                _buttons[i].Size=R(0,0,size,size).Size;
                _buttons[i].Top=_transportBounds.Top+(_transportBounds.Height-_buttons[i].Height)/2;
                ReplaceFont(_buttons[i],new Font("Segoe MDL2 Assets",14*s,FontStyle.Regular,GraphicsUnit.Pixel));
            }
            int bottom=Math.Max(_artist.Bottom,Math.Max(_artBounds.Bottom,_transportBounds.Bottom));
            if(_hasTimeline)bottom=Math.Max(bottom,_duration.Bottom);
            if(_theme.ShowLyrics)bottom=Math.Max(bottom,_lyricBounds.Bottom);
            ClientSize=new Size((int)Math.Round(w*s),bottom+(int)Math.Round((classic?9:14)*s));
            _visibleMask=-1;SetAvailableButtons(_availableMask);
            _pinButton.Bounds=R(w-49,8,28,28);_resetButton.Bounds=R(w-81,8,28,28);_gripButton.Bounds=R(14,8,28,28);
            int x=Math.Max(screen.Left,Math.Min(_anchor.X,screen.Right-Width));
            int above=_taskbarBounds.Top-_popupGap-screen.Top,below=screen.Bottom-_taskbarBounds.Bottom-_popupGap;
            int screenY=above>=Height||above>=below?_taskbarBounds.Top-_popupGap-Height:_taskbarBounds.Bottom+_popupGap;
            if(_pinned&&!resetPosition){x=Left;screenY=Top;}
            Location=new Point(Math.Max(screen.Left,Math.Min(x,screen.Right-Width)),Math.Max(screen.Top,Math.Min(screenY,screen.Bottom-Height)));
            _backdrop=PopupSurface.Configure(this,_theme);DropCardSurface();Invalidate(true);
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
            if (text == _lyricLine.Text) return;
            _lyricLine.Text = text;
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
                    _buttons[0].ForeColor = info.IsShuffleActive == true ? PlayerAccent : _theme.Ink;
                    _buttons[4].ForeColor = info.AutoRepeatMode.GetValueOrDefault() != MediaPlaybackAutoRepeatMode.None ? PlayerAccent : _theme.Ink;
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
            Invalidate();
            UpdateLyricLine();
        }

        private void SetAvailableButtons(int mask)
        {
            _availableMask = mask;
            if (mask == _visibleMask) return;
            _visibleMask = mask;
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

        private void PaintProgress(object sender, PaintEventArgs e)
        {
            int y = _progress.Height / 2;
            int x = _length <= 0 ? 0 : (int)((_progress.Width-5) * _seconds / _length);
            using (var track = new SolidBrush(Color.FromArgb(50,FrameTheme.Ink)))
                e.Graphics.FillRectangle(track, 0, y, _progress.Width, 2);
            using (var brush = new SolidBrush(FrameTheme.Down)) e.Graphics.FillRectangle(brush, 0, y, x, 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var knob = new SolidBrush(FrameTheme.Ink))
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
            if (disposing && !IsDisposed)
            {
                DropCardSurface();
                _timer.Dispose(); _tips.Dispose();
                foreach(var label in new[] { _title,_artist,_lyricLine,_elapsed,_duration })label.Font.Dispose();
                foreach(var button in _buttons)button.Font.Dispose();
                if (_artwork != null) _artwork.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
