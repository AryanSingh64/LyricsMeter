using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using LyricsMeter;

class PopupPresets
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    static readonly BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
    static T Get<T>(object o,string n){return (T)o.GetType().GetField(n,Flags).GetValue(o);}
    static void Set(object o,string n,object v){o.GetType().GetField(n,Flags).SetValue(o,v);}
    static void Call(object o,string n,params object[] args){o.GetType().GetMethod(n,Flags).Invoke(o,args);}
    static void Check(bool value,string message){if(!value)throw new Exception(message);Console.WriteLine("PASS "+message);}
    static void Pump(){var t=System.Diagnostics.Stopwatch.StartNew();while(t.ElapsedMilliseconds<160){Application.DoEvents();Thread.Sleep(8);}}
    class DesktopFixture:Form
    {
        internal bool Alternate;
        internal DesktopFixture(){FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Bounds=new Rectangle(40,40,1200,760);TopMost=true;}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            using(var fill=new LinearGradientBrush(ClientRectangle,Alternate?Color.FromArgb(112,155,122):Color.FromArgb(67,116,172),Alternate?Color.FromArgb(166,144,96):Color.FromArgb(204,171,138),35f))g.FillRectangle(fill,ClientRectangle);
            using(var b=new SolidBrush(Alternate?Color.FromArgb(224,195,156):Color.FromArgb(115,151,180)))g.FillEllipse(b,0,40,540,500);
            using(var pen=new Pen(Color.FromArgb(65,Color.White),3))for(int i=0;i<900;i+=50)g.DrawLine(pen,i,0,i,650);
        }
    }
    [STAThread]static int Main()
    {
        string key=@"Software\LyricsMeterPresetTests-"+Guid.NewGuid().ToString("N");
        try
        {
            SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Check(PopupSurface.HasKnitTexture,"supplied knit image is embedded in the native application");
            Check(ThemePalette.Names.Length==9,"eight presets and Custom");
            Check(ThemePalette.Migrate(11)==1&&ThemePalette.Migrate(12)==2&&ThemePalette.Migrate(10)==0,"legacy themes migrate to named families");
            var c=new CustomTheme{BasePreset=7,Layout=4,Material=0,Appearance=1,Radius=8,Opacity=56,Font=2,Down=Color.SteelBlue.ToArgb(),Up=Color.DarkGreen.ToArgb(),ShowArt=false,ShowLyrics=false,ShowGraph=false,Compact=true};
            c.Save(key);var saved=CustomTheme.Load(key);var p=ThemePalette.For(8,false,saved);
            Check(p.Layout==PopupLayout.Poster&&p.Material==PopupMaterial.Solid&&p.Radius==8&&p.Compact,"custom structure persists");
            Check(p.Light&&!p.ShowArt&&!p.ShowLyrics&&!p.ShowGraph&&saved.Down==Color.SteelBlue.ToArgb()&&ThemePalette.Contrast(p.Down,p.CardMid)>=4.5,"custom accents, visibility and appearance persist");
            using(var k=Registry.CurrentUser.OpenSubKey(key,true)){k.SetValue("Radius",999);k.SetValue("Opacity",-10);k.SetValue("BasePreset",-50);k.SetValue("Down",123);}
            saved=CustomTheme.Load(key);Check(saved.Radius==32&&saved.Opacity==18&&saved.BasePreset==0&&Color.FromArgb(saved.Down).A==255,"malformed saved values are bounded");
            var path=Path.GetFullPath(Path.Combine("bin","preset-previews"));Directory.CreateDirectory(path);
            double[] down=new double[40],up=new double[40];for(int i=0;i<40;i++){down[i]=(2+Math.Sin(i*.8)*.7+Math.Cos(i*1.7)*.35)*1e6;up[i]=(.3+Math.Sin(i*.7)*.1)*1e6;}
            using(var desktop=new DesktopFixture())using(var net=new FlyoutForm())using(var player=new MusicPopup())
            {
                desktop.Show();Pump();
                var compositions=new System.Collections.Generic.HashSet<string>();
                for(int theme=0;theme<8;theme++)
                {
                    p=ThemePalette.For(theme,false);net.ApplyTheme(p);net.Render(p,3.1e6,450000,5.26e6,1.025e6,1331439862,299892736,true,down,up,0);
                    player.Preview(p);
                    Check(ThemePalette.Contrast(p.Ink,p.CardMid)>=7&&ThemePalette.Contrast(p.Muted,p.CardMid)>=4.5,ThemePalette.Names[theme]+" text passes surface contrast checks");
                    if(!net.Visible)net.Show(desktop);if(!player.Visible)player.Show(desktop);
                    net.Location=new Point(95,160);player.Location=new Point(545,95);Pump();
                    bool inside=true;
                    foreach(Control control in player.Controls)
                    {
                        if(!control.Visible)continue;
                        inside &= control.Left>=0&&control.Top>=0&&control.Right<=player.ClientSize.Width&&control.Bottom<=player.ClientSize.Height;
                        var label=control as Label;
                        if(label!=null)using(var bmp=new Bitmap(20,20))using(var g=Graphics.FromImage(bmp))g.MeasureString(label.Text,label.Font);
                    }
                    Check(inside,ThemePalette.Names[theme]+" controls fit at desktop DPI and label fonts remain valid");
                    var title=Get<Label>(player,"_title");title.Text="A very long song title that must ellipsize without shifting the controls";Pump();title.Text="After Hours";
                    player.Invalidate(true);Pump();
                    using(var image=new Bitmap(1070,710))using(var g=Graphics.FromImage(image)){g.CopyFromScreen(70,70,0,0,image.Size);image.Save(Path.Combine(path,theme+"-"+ThemePalette.Names[theme].Replace(" ","-")+".png"),ImageFormat.Png);}
                    Check(Get<Bitmap>(net,"_backBuffer")!=null&&Get<Bitmap>(player,"_cardSurface")!=null,ThemePalette.Names[theme]+" renders both native surfaces");
                    var lyricLabel=Get<Label>(player,"_lyricLine");
                    Check(lyricLabel.TextAlign==ContentAlignment.MiddleCenter,ThemePalette.Names[theme]+" lyrics are centered");
                    compositions.Add(player.ClientSize+"/"+Get<Rectangle>(player,"_artBounds")+"/"+lyricLabel.Top);
                    if(theme==0)Check(p.Layout==PopupLayout.Classic&&Get<Label>(player,"_title").TextAlign==ContentAlignment.MiddleCenter&&lyricLabel.Top<Get<Panel>(player,"_progress").Top,"Default restores the original artwork-first arrangement");
                    if(theme==0)
                    {
                        var location=net.PointToScreen(new Point(net.Width/2,net.Height-12));
                        using(var pixel=new Bitmap(1,1))using(var g=Graphics.FromImage(pixel))
                        {g.CopyFromScreen(location,Point.Empty,new Size(1,1));Check(pixel.GetPixel(0,0).GetBrightness()<.15,"Default network popup is visible on its very first open");}
                    }
                    string originalLyric=lyricLabel.Text;
                    lyricLabel.Text="Ain't catchin' Zs, I be in the V, on a road to Zion; and the city slowly fades.";
                    using(var text=new Bitmap(lyricLabel.Width,lyricLabel.Height))using(var g=Graphics.FromImage(text))
                    {
                        typeof(MusicPopup).GetMethod("DrawLabel",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{g,lyricLabel});
                        int top=text.Height,bottom=-1;
                        for(int y=0;y<text.Height;y++)for(int x=0;x<text.Width;x++)if(text.GetPixel(x,y).A>64){top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
                        Check(bottom-top>lyricLabel.Font.Size,ThemePalette.Names[theme]+" long lyrics wrap to a second line");
                    }
                    lyricLabel.Text=originalLyric;

                    if(theme==3)
                    {
                        Call(player,"ToggleNordicLyrics");
                        Pump();
                        Check(Get<bool>(player,"_nordicLyricsOpen"),"Nordic lyrics button opens the expanded lyric view");
                        Check(!Get<Label>(player,"_lyricLine").Visible,"Nordic expanded lyrics are painted natively instead of using the inline label");
                        bool openInside=true;
                        foreach(Control control in player.Controls)if(control.Visible)
                            openInside&=control.Left>=0&&control.Top>=0&&control.Right<=player.ClientSize.Width&&control.Bottom<=player.ClientSize.Height;
                        Check(openInside,"Nordic expanded lyrics controls stay inside the card");
                        Check(Get<Label>(player,"_title").Top<Get<Panel>(player,"_progress").Top,"Nordic expanded lyrics keeps metadata at the top");
                        Call(player,"ToggleNordicLyrics");
                        Pump();
                        Check(!Get<bool>(player,"_nordicLyricsOpen")&&!Get<Label>(player,"_lyricLine").Visible,"Nordic lyrics button returns to the cover card");
                    }
                    if(theme==4) {var artBounds=Get<Rectangle>(player,"_artBounds");Check(artBounds.Width==artBounds.Height,"Aurora displays an uncropped square album tile");}
                    if(theme==6)
                    {
                        var artBounds=Get<Rectangle>(player,"_artBounds");var frame=Get<Bitmap>(player,"_cardSurface");
                        Color edge=frame.GetPixel(player.Width/2,artBounds.Bottom-2),body=frame.GetPixel(player.Width/2,artBounds.Bottom+1);
                        Check(Math.Abs(edge.R-body.R)+Math.Abs(edge.G-body.G)+Math.Abs(edge.B-body.B)<9,"Sunset artwork feathers into the matching player surface without a seam");
                    }
                    if(theme==1)
                    {
                        var glassArt=Get<Rectangle>(player,"_artBounds");
                        Check(!glassArt.IsEmpty&&glassArt.Right<Get<Label>(player,"_title").Left,"Liquid Glass is horizontal with the album cover on the left");
                        int closedHeight=player.ClientSize.Height;
                        Call(player,"ToggleGlassLyrics");Pump();
                        Check(Get<bool>(player,"_glassLyricsOpen")&&lyricLabel.Visible,"Liquid Glass Lyrics button reveals lyrics inside the transparent strip");
                        Check(player.ClientSize.Height>closedHeight,"Liquid Glass lyrics unfold below the transport row");
                        bool glassOpenInside=true;
                        foreach(Control control in player.Controls)if(control.Visible)
                            glassOpenInside&=control.Left>=0&&control.Top>=0&&control.Right<=player.ClientSize.Width&&control.Bottom<=player.ClientSize.Height;
                        Check(glassOpenInside,"Liquid Glass expanded lyrics controls stay inside the card");
                        Call(player,"ToggleGlassLyrics");Pump();
                        Check(!Get<bool>(player,"_glassLyricsOpen")&&!lyricLabel.Visible&&player.ClientSize.Height==closedHeight,"Liquid Glass Lyrics button collapses back to the compact strip");
                        player.Location=new Point(545,95);Pump();
                        Console.WriteLine("Native backdrop active: network="+Get<bool>(net,"_backdrop")+", player="+Get<bool>(player,"_backdrop"));
                        Check(Get<Bitmap>(net,"_backBuffer").GetPixel(0,0).A==0,"glass has clear corners");
                        Check(Get<Bitmap>(net,"_backBuffer").GetPixel(net.Width/2,net.Height/2).A<255||!Get<bool>(net,"_backdrop"),"glass preserves alpha when native backdrop is enabled");
                        Point[] corners = {
                            net.PointToScreen(new Point(2, 2)),
                            net.PointToScreen(new Point(net.Width - 3, 2)),
                            net.PointToScreen(new Point(2, net.Height - 3)),
                            net.PointToScreen(new Point(net.Width - 3, net.Height - 3))
                        };
                        Color[] exposed = new Color[corners.Length];
                        net.Hide();player.Hide();Pump();
                        using(var pixel=new Bitmap(1,1))using(var g=Graphics.FromImage(pixel))
                            for(int ci=0;ci<corners.Length;ci++){g.CopyFromScreen(corners[ci],Point.Empty,new Size(1,1));exposed[ci]=pixel.GetPixel(0,0);}
                        net.Show(desktop);player.Show(desktop);Pump();
                        using(var pixel=new Bitmap(1,1))using(var g=Graphics.FromImage(pixel))
                            for(int ci=0;ci<corners.Length;ci++)
                            {
                                g.CopyFromScreen(corners[ci],Point.Empty,new Size(1,1));
                                Color glassCorner=pixel.GetPixel(0,0);
                                Check(Math.Abs(exposed[ci].R-glassCorner.R)+Math.Abs(exposed[ci].G-glassCorner.G)+Math.Abs(exposed[ci].B-glassCorner.B)<9,"rounded glass corner "+ci+" leaves the desktop unchanged");
                            }
                        Color before;
                        var sample=net.PointToScreen(new Point(net.Width/2,net.Height/2));
                        using(var image=new Bitmap(1,1))using(var g=Graphics.FromImage(image)){g.CopyFromScreen(sample,Point.Empty,new Size(1,1));before=image.GetPixel(0,0);}
                        desktop.Alternate=true;desktop.Invalidate();Pump();
                        Color after;
                        using(var image=new Bitmap(1,1))using(var g=Graphics.FromImage(image)){g.CopyFromScreen(sample,Point.Empty,new Size(1,1));after=image.GetPixel(0,0);}
                        if(Get<bool>(net,"_backdrop"))Check(Math.Abs(before.R-after.R)+Math.Abs(before.G-after.G)+Math.Abs(before.B-after.B)>15,"native glass reacts to the desktop behind it");
                        using(var image=new Bitmap(1070,710))using(var g=Graphics.FromImage(image)){g.CopyFromScreen(70,70,0,0,image.Size);image.Save(Path.Combine(path,"glass-alternate-backdrop.png"),ImageFormat.Png);}
                        desktop.Alternate=false;desktop.Invalidate();
                    }
                }
                player.Preview(ThemePalette.For(6,false));
                Bitmap originalArt=Get<Bitmap>(player,"_artwork");
                using(var white=new Bitmap(280,280))
                {
                    using(var g=Graphics.FromImage(white))g.Clear(Color.White);
                    Set(player,"_artwork",white);Call(player,"ArtworkChanged");Pump();
                    var surface=Get<ThemePalette>(player,"_surfaceTheme");
                    Check(ThemePalette.Contrast(surface.Ink,surface.CardMid)>=7&&surface.Ink.GetBrightness()<.5,"poster text automatically darkens for a bright artwork-derived surface");
                    var label=Get<Label>(player,"_lyricLine");
                    Color painted=(Color)typeof(MusicPopup).GetMethod("CaptionColor",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{label});
                    Check(painted.ToArgb()==surface.Ink.ToArgb(),"poster lyric renderer uses the adjusted foreground");
                    Set(player,"_artwork",originalArt);Call(player,"ArtworkChanged");
                }
                Check(compositions.Count==8,"all eight player presets have distinct compositions");
                p=ThemePalette.For(8,true,c);net.ApplyTheme(p);player.Preview(p);Pump();
                Check(Get<Rectangle>(player,"_artBounds").IsEmpty,"custom artwork toggle changes native layout");
                Check(!Get<Label>(player,"_lyricLine").Visible,"custom lyrics toggle hides native label");
                Call(player,"SetAvailableButtons",4);Check(Get<Array>(player,"_buttons").Length==5,"transport capability model retained");
                player.ApplyTheme(ThemePalette.For(3,false));Pump();
                var buttons=Get<Array>(player,"_buttons");Check(((Control)buttons.GetValue(2)).Visible&&!((Control)buttons.GetValue(1)).Visible,"unsupported transports stay hidden across theme changes");
                // Repeated timeline / custom-layout changes must retain usable fonts,
                // keep all native hit targets inside the card, and avoid stale bounds.
                for(int layout=0;layout<7;layout++)foreach(bool art in new[]{false,true})foreach(bool compact in new[]{false,true})foreach(bool timeline in new[]{false,true})
                {
                    var combination=new CustomTheme { BasePreset=0,Layout=layout,Material=0,Appearance=2,ShowArt=art,Compact=compact };
                    player.ApplyTheme(ThemePalette.For(8,false,combination));Set(player,"_hasTimeline",timeline);Call(player,"LayoutPlayer",false);
                    bool fits=true;
                    foreach(Control control in player.Controls)if(control.Visible)
                    {
                        fits &= control.Left>=0&&control.Top>=0&&control.Right<=player.ClientSize.Width&&control.Bottom<=player.ClientSize.Height;
                        var caption=control as Label;
                        if(caption!=null)using(var b=new Bitmap(10,10))using(var g=Graphics.FromImage(b))g.MeasureString(caption.Text,caption.Font);
                    }
                    if(!fits)throw new Exception("Custom layout overflow: "+layout+" art="+art+" compact="+compact+" timeline="+timeline);
                }
                Check(true,"56 layout/art/spacing/timeline combinations retain bounds and fonts");
                var area=Screen.PrimaryScreen.WorkingArea;
                net.PositionAboveWidget(new Rectangle(area.Right-20,area.Bottom-30,20,20),12);
                Check(area.Contains(net.Bounds),"network popup clamps to screen edges");
                player.PositionAt(new Point(area.Right-5,area.Bottom-10),new Rectangle(area.Left,area.Bottom,area.Width,40),12);
                Check(area.Contains(player.Bounds),"player popup clamps to screen edges");
                player.ApplyTheme(ThemePalette.For(1,false));Call(player,"TogglePin");
                player.Location=new Point(area.Left+90,area.Top+50);Point pinned=player.Location;player.ApplyTheme(ThemePalette.For(3,false));
                Check(player.Pinned&&player.Location==pinned,"theme changes preserve a pinned player position");
                Call(player,"TogglePin");
                foreach(bool light in new[]{false,true})for(int t=0;t<8;t++){var custom=new CustomTheme{BasePreset=t,Layout=(int)ThemePalette.For(t,light).Layout,Material=0,Appearance=light?1:2};p=ThemePalette.For(8,light,custom);net.ApplyTheme(p);player.Preview(p);Pump();Check(p.Light==light,"explicit appearance for "+ThemePalette.Names[t]);}
                player.Hide();net.Hide();desktop.Hide();
            }
            using(var editor=new ThemeEditor(false)){editor.Show();Pump();Check(editor.Visible,"native Custom editor opens with real popup preview");editor.Close();}
            Check(Application.OpenForms.Count==0,"popup and compositor host windows close without orphans");
            Console.WriteLine("Native screenshots: "+path);return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally{Registry.CurrentUser.DeleteSubKeyTree(key,false);}
    }
}



