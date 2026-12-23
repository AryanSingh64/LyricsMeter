using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace LyricsMeter
{
    public class FlyoutForm : Form
    {
        private ThemePalette _theme = ThemePalette.For(0, false);
        private Bitmap _backBuffer;
        private bool _backdrop;
        private float _dpiScale = 1;
        private double _down, _up, _peakDown, _peakUp;
        private long _sessionDown, _sessionUp;
        private bool _bits;
        private double[] _downHistory = new double[0], _upHistory = new double[0];
        private int _head;

        public FlyoutForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; TopMost = true; BackColor = Color.Black;
            AccessibleName = "Network speeds"; UpdateMetrics();
            VisibleChanged+=(s,e)=>{if(Visible)DrawFrame();};
        }
        protected override CreateParams CreateParams
        { get { var cp=base.CreateParams; cp.Style=unchecked((int)0x84000000); cp.ExStyle|=0x08080088;return cp; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _backdrop=PopupSurface.Configure(this,_theme); }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if(m.Msg==0x31E) { _backdrop=PopupSurface.Configure(this,_theme); DrawFrame(); }
            if(m.Msg==0x2E0) { UpdateMetrics(); DrawFrame(); }
        }
        internal void ApplyTheme(ThemePalette theme)
        {
            if(theme==null)return; _theme=theme; UpdateMetrics();_backdrop=PopupSurface.Configure(this,_theme);DrawFrame();
        }
        private void UpdateMetrics()
        {
            _dpiScale=this.DeviceScale();
            int height=_theme.Layout==PopupLayout.Classic?142:_theme.Compact?172:192;
            if(!_theme.ShowGraph)height-=48;
            ClientSize=new Size((int)Math.Ceiling((_theme.Layout==PopupLayout.Classic?244:262)*_dpiScale),(int)Math.Ceiling(height*_dpiScale));
            if(_backBuffer!=null)_backBuffer.Dispose();
            _backBuffer=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
            if(IsHandleCreated)_backdrop=PopupSurface.Configure(this,_theme);
        }
        public void PositionAboveWidget(Rectangle widgetBounds,int gap)
        {
            var wa=Screen.FromRectangle(widgetBounds).WorkingArea;
            int x=Math.Max(wa.Left,Math.Min(widgetBounds.Left,wa.Right-Width)), y=widgetBounds.Top-Height-gap;
            if(y<wa.Top+8)y=widgetBounds.Bottom+gap;
            Location=new Point(x,Math.Max(wa.Top,Math.Min(y,wa.Bottom-Height)));
        }
        public void Render(ThemePalette theme,double downBps,double upBps,double peakDownBps,double peakUpBps,
            long sessionDownBytes,long sessionUpBytes,bool useBits,double[] downHistory,double[] upHistory,int historyHead)
        {
            if(IsDisposed)return;
            if(theme!=null&&!ReferenceEquals(theme,_theme))ApplyTheme(theme);
            _down=downBps;_up=upBps;_peakDown=peakDownBps;_peakUp=peakUpBps;
            _sessionDown=sessionDownBytes;_sessionUp=sessionUpBytes;_bits=useBits;
            _downHistory=downHistory??new double[0];_upHistory=upHistory??new double[0];_head=historyHead;
            AccessibleDescription="Download "+NetworkMonitor.FormatSpeed(_down,_bits)+", upload "+NetworkMonitor.FormatSpeed(_up,_bits);
            DrawFrame();
        }
        private void DrawFrame()
        {
            if(_backBuffer==null)return;
            using(var g=Graphics.FromImage(_backBuffer))
            {
                g.Clear(Color.Transparent);g.ScaleTransform(_dpiScale,_dpiScale);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                float w=ClientSize.Width/_dpiScale,h=ClientSize.Height/_dpiScale;
                PopupSurface.Draw(g,new RectangleF(.5f,.5f,w-1,h-1),_theme,1,_backdrop);
                if(_theme.Layout==PopupLayout.Classic)
                {
                    float metricY=_theme.ShowGraph?62:14;
                    if(_theme.ShowGraph)Chart(g,new RectangleF(12,10,w-24,44));
                    Metric(g,"DOWNLOAD",_down,12,metricY,w/2-16,18,_theme.Down);
                    Metric(g,"UPLOAD",_up,w/2+6,metricY,w/2-18,18,_theme.Up);
                    float footer=h-38;
                    DrawText(g,"Peak "+NetworkMonitor.FormatSpeed(_peakDown,_bits),12,footer,w/2-16,13,8.5f,_theme.Muted,_theme.TextFamily,false);
                    DrawText(g,"Peak "+NetworkMonitor.FormatSpeed(_peakUp,_bits),w/2+6,footer,w/2-18,13,8.5f,_theme.Muted,_theme.TextFamily,false);
                    DrawText(g,NetworkMonitor.FormatBytes(_sessionDown),12,footer+15,w/2-16,14,9.5f,_theme.Ink,_theme.TextFamily,true);
                    DrawText(g,NetworkMonitor.FormatBytes(_sessionUp),w/2+6,footer+15,w/2-18,14,9.5f,_theme.Ink,_theme.TextFamily,true);
                }
                else
                {
                DrawText(g,"NETWORK",14,11,110,13,8.5f,_theme.Muted,_theme.TextFamily,true);
                float footer=h-40, chartBottom=footer-10;
                bool rail=_theme.Layout==PopupLayout.Sidecar && _theme.ShowGraph;
                bool console=_theme.Layout==PopupLayout.Console;
                bool deck=_theme.Layout==PopupLayout.Deck;
                bool editorial=_theme.Layout==PopupLayout.Editorial;
                bool poster=_theme.Layout==PopupLayout.Poster;
                if(_theme.Preset==7)
                {
                    if(_theme.ShowGraph)
                    {
                        PopupSurface.Well(g,new RectangleF(13,29,w-26,58),_theme,9,115);
                        Chart(g,new RectangleF(19,35,w-38,46));
                    }
                    float my=_theme.ShowGraph?95:34;
                    Metric(g,"DOWNLOAD",_down,14,my,w/2-18,20,_theme.Down);
                    Metric(g,"UPLOAD",_up,w/2+6,my,w/2-20,20,_theme.Up);
                }
                else if(rail)
                {
                    Metric(g,"↓ DOWN",_down,14,34,102,21,_theme.Down);
                    Metric(g,"↑ UP",_up,14,84,102,21,_theme.Up);
                    if(_theme.ShowGraph)Chart(g,new RectangleF(122,38,w-136,Math.Max(26,chartBottom-38)));
                }
                else if(console)
                {
                    PopupSurface.Line(g,_theme,14,27,w-28,true);
                    ConsoleMetric(g,"↓ DOWN",_down,14,34,w-28,_theme.Down);
                    ConsoleMetric(g,"↑ UP",_up,14,62,w-28,_theme.Up);
                    if(_theme.ShowGraph)Chart(g,new RectangleF(14,94,w-28,Math.Max(22,chartBottom-94)));
                }
                else
                {
                    float x=14, y=31, column=(w-28)/2;
                    if(editorial)
                    {
                        using(var b=new SolidBrush(Color.FromArgb(14,_theme.Ink)))g.FillRectangle(b,1,27,w-2,54);
                        using(var pen=new Pen(_theme.Divider))g.DrawLine(pen,w/2,27,w/2,81);
                        x=14;y=34;
                    }
                    if(_theme.Preset==4)
                    {
                        PopupSurface.Well(g,new RectangleF(12,28,column-3,52),_theme,10,16);
                        PopupSurface.Well(g,new RectangleF(w/2+3,28,column-3,52),_theme,10,16);
                        x=18;
                    }
                    Metric(g,"↓ DOWN",_down,x,y,column-8,poster?26:21,_theme.Down);
                    Metric(g,"↑ UP",_up,w/2+8,y+(poster?6:0),column-10,poster?20:21,_theme.Up);
                    float gy=poster?86:editorial?90:86;
                    if(deck)
                    {
                        using(var d=new Pen(_theme.Down,2.5f))g.DrawLine(d,14,78,w/2-6,78);
                        using(var u=new Pen(_theme.Up,2.5f))g.DrawLine(u,w/2+8,78,w-14,78);
                    }
                    if(_theme.ShowGraph)
                    {
                        if(deck||_theme.Preset==4)PopupSurface.Well(g,new RectangleF(12,gy-4,w-24,Math.Max(22,chartBottom-gy+8)),_theme,deck?2:10,20);
                        Chart(g,new RectangleF(16,gy,w-32,Math.Max(20,chartBottom-gy)));
                    }
                }
                PopupSurface.Line(g,_theme,14,footer,w-28,_theme.Preset==7||_theme.Glyph);
                float right=w/2+8;
                DrawText(g,"Peak "+NetworkMonitor.FormatSpeed(_peakDown,_bits),14,footer+6,w/2-18,13,8.5f,_theme.Muted,_theme.TextFamily,false);
                DrawText(g,"Peak "+NetworkMonitor.FormatSpeed(_peakUp,_bits),right,footer+6,w/2-22,13,8.5f,_theme.Muted,_theme.TextFamily,false);
                DrawText(g,"↓ "+NetworkMonitor.FormatBytes(_sessionDown),14,footer+20,w/2-18,14,9.5f,_theme.Ink,_theme.TextFamily,true);
                DrawText(g,"↑ "+NetworkMonitor.FormatBytes(_sessionUp),right,footer+20,w/2-22,14,9.5f,_theme.Ink,_theme.TextFamily,true);
                }
            }
            if(Visible)PopupSurface.PresentLayered(this,_backBuffer);
            Invalidate();
        }
        private void Metric(Graphics g,string label,double speed,float x,float y,float width,float size,Color accent)
        {
            DrawText(g,label,x,y,width,13,8.5f,accent,_theme.TextFamily,true);
            string full=NetworkMonitor.FormatSpeed(speed,_bits);int split=full.LastIndexOf(' ');
            string value=split>0?full.Substring(0,split):full,unit=split>0?full.Substring(split+1):"";
            for (int attempt=0; attempt<10 && size>13; attempt++)
            {
                using(var f=ThemePalette.MakeFont(_theme.NumberFamily,size,true))
                    if(g.MeasureString(value,f).Width<=width-28)break;
                size-=1.5f;
            }
            MetricValue(g,value,unit,x,y+13,width,size);
        }
        private void MetricValue(Graphics g,string value,string unit,float x,float y,float width,float size)
        {
            using(var f=ThemePalette.MakeFont(_theme.NumberFamily,size,true))
            using(var b=new SolidBrush(_theme.Ink))
            {
                var format=StringFormat.GenericTypographic;g.DrawString(value,f,b,x,y,format);
                float used=g.MeasureString(value,f,int.MaxValue,format).Width;
                DrawText(g,unit,x+used+3,y+size*.46f,Math.Max(24,width-used-3),13,8.5f,_theme.Muted,_theme.TextFamily,false);
            }
        }
        private void ConsoleMetric(Graphics g,string label,double speed,float x,float y,float width,Color accent)
        {
            DrawText(g,label,x,y+6,74,14,8.5f,accent,ThemePalette.TechFamily,true);
            DrawText(g,NetworkMonitor.FormatSpeed(speed,_bits),x+76,y,width-76,25,19,_theme.Ink,ThemePalette.TechFamily,true,true);
        }
        internal static void DrawText(Graphics g,string text,float x,float y,float w,float h,float size,Color color,string family,bool bold,bool right=false)
        {
            if(w<=0||h<=0)return;
            using(var font=ThemePalette.MakeFont(family,size,bold))
            using(var brush=new SolidBrush(color))
            using(var format=new StringFormat { FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter,Alignment=right?StringAlignment.Far:StringAlignment.Near })
                g.DrawString(text,font,brush,new RectangleF(x,y,w,h),format);
        }
        private void Chart(Graphics g,RectangleF r)
        {
            int len=Math.Min(_downHistory.Length,_upHistory.Length);if(len<2||r.Width<1||r.Height<1)return;
            using(var pen=new Pen(Color.FromArgb(22,_theme.Ink),.6f))
            {
                for(int j=1;j<=3;j++)g.DrawLine(pen,r.Left,r.Top+j*r.Height/3,r.Right,r.Top+j*r.Height/3);
                if(_theme.Layout==PopupLayout.Deck)for(float x=r.Left;x<r.Right;x+=18)g.DrawLine(pen,x,r.Top,x,r.Bottom);
            }
            double max=65536;for(int i=0;i<len;i++)max=Math.Max(max,Math.Max(_downHistory[i],_upHistory[i]));
            var down=new PointF[len];var up=new PointF[len];
            for(int i=0;i<len;i++){int n=((_head+i)%len+len)%len;float x=r.Left+i*r.Width/(len-1);down[i]=new PointF(x,r.Bottom-(float)Math.Max(0,_downHistory[n]/max)*r.Height);up[i]=new PointF(x,r.Bottom-(float)Math.Max(0,_upHistory[n]/max)*r.Height);}
            using(var fill=new GraphicsPath())
            using(var area=new LinearGradientBrush(r,Color.FromArgb(44,_theme.Down),Color.FromArgb(1,_theme.Down),90f))
            using(var dp=new Pen(_theme.Down,1.6f))using(var u=new Pen(_theme.Up,1.25f))
            { fill.AddLines(down);fill.AddLine(r.Right,r.Bottom,r.Left,r.Bottom);fill.CloseFigure();if(_theme.Layout==PopupLayout.Deck)
                {
                    using(var bar=new SolidBrush(Color.FromArgb(160,_theme.Down)))
                    for(int i=0;i<len;i+=2)g.FillRectangle(bar,down[i].X,down[i].Y,Math.Max(1,r.Width/len),Math.Max(1,r.Bottom-down[i].Y));
                }
                else {g.FillPath(area,fill);g.DrawLines(dp,down);}
                g.DrawLines(u,up); }
        }
        protected override void OnPaintBackground(PaintEventArgs e) {}
        private bool _presenting;
        protected override void OnPaint(PaintEventArgs e) { if(_presenting||_backBuffer==null)return;_presenting=true;try{PopupSurface.PresentLayered(this,_backBuffer);}finally{_presenting=false;} }
        protected override void Dispose(bool disposing) { if(disposing&&_backBuffer!=null){_backBuffer.Dispose();_backBuffer=null;}base.Dispose(disposing); }
    }
}
