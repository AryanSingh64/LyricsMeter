using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using LyricsMeter;
using Windows.Storage;
using Windows.Storage.Streams;
class CoverRefresh {
 static T Get<T>(object o,string n){return (T)o.GetType().GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);}
 static void Pump(){var t=System.Diagnostics.Stopwatch.StartNew();while(t.ElapsedMilliseconds<350){Application.DoEvents();Thread.Sleep(10);}}
 static void Wait(MusicPopup p){var t=System.Diagnostics.Stopwatch.StartNew();while(Get<bool>(p,"_loadingArt")&&t.ElapsedMilliseconds<4000)Pump();}
 static void Check(bool b,string s){if(!b)throw new Exception(s);Console.WriteLine("PASS "+s);}
 static RandomAccessStreamReference Cover(string path,Color color){using(var b=new Bitmap(120,120))using(var g=Graphics.FromImage(b)){g.Clear(color);b.Save(path,System.Drawing.Imaging.ImageFormat.Png);}var f=MediaMonitor.ReadOperationAsync(StorageFile.GetFileFromPathAsync(path),CancellationToken.None).GetAwaiter().GetResult();return RandomAccessStreamReference.CreateFromFile(f);}
 [STAThread]static int Main(){
 var dir=Path.Combine(Path.GetTempPath(),"LyricsMeter-Covers-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
 try {Application.EnableVisualStyles();using(var p=new MusicPopup()){
 var red=Cover(Path.Combine(dir,"red.png"),Color.Red);var blue=Cover(Path.Combine(dir,"blue.png"),Color.Blue);
 p.Show();p.SetMedia(new PlayingMedia{Title="First",Artwork=red});Wait(p);
 Check(Get<Bitmap>(p,"_artwork").GetPixel(20,20).R==255,"first cover");
 p.SetMedia(new PlayingMedia{Title="Second",Artwork=red});Wait(p);
 p.SetMedia(new PlayingMedia{Title="Second",Artwork=blue,ArtworkRevision=1});Wait(p);
 Check(Get<Bitmap>(p,"_artwork").GetPixel(20,20).B==255,"delayed thumbnail replaces previous song cover");
 var same=Get<Bitmap>(p,"_artwork");
 p.SetMedia(new PlayingMedia{Title="Second",Artwork=blue,ArtworkRevision=2});Wait(p);
 Check(ReferenceEquals(same,Get<Bitmap>(p,"_artwork")),"identical thumbnail keeps existing bitmap");
 p.SetMedia(new PlayingMedia{Title="Third",Artwork=red});
 p.SetMedia(new PlayingMedia{Title="Fourth",Artwork=blue});Wait(p);Pump();
 Check(Get<Bitmap>(p,"_artwork").GetPixel(20,20).B==255,"rapid track switches cannot restore stale cover");
 p.SetMedia(new PlayingMedia{Title="No art"});
 Check(Get<Bitmap>(p,"_artwork")==null,"missing artwork clears old cover");
 p.SetMedia(new PlayingMedia{Title="Late art"});
 p.SetMedia(new PlayingMedia{Title="Late art",Artwork=red});Wait(p);
 Check(Get<Bitmap>(p,"_artwork").GetPixel(20,20).R==255,"initially missing cover appears");
 p.SetMedia(new PlayingMedia{Title="Closing",Artwork=blue});p.Hide();Pump();
 Check(Get<Bitmap>(p,"_artwork")==null,"closing cancels artwork updates");
 }return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}
 finally {foreach(var name in new[]{"red.png","blue.png"}){var path=Path.Combine(dir,name);if(File.Exists(path))File.Delete(path);}Directory.Delete(dir);}
 }
}
