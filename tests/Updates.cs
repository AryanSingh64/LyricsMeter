using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using LyricsMeter;

class UpdatesTest
{
    class Handler:HttpMessageHandler
    {
        internal Func<HttpRequestMessage,HttpResponseMessage> Respond;
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {token.ThrowIfCancellationRequested();Calls++;return Task.FromResult(Respond(request));}
    }
    static void Check(bool value,string text){if(!value)throw new Exception(text);Console.WriteLine("PASS "+text);}
    static void Reject(Action action,string text)
    {try{action();throw new Exception("Did not reject: "+text);}catch(InvalidDataException){Console.WriteLine("PASS "+text);}}
    static string Hash(byte[] data){using(var h=SHA256.Create())return "sha256:"+BitConverter.ToString(h.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
    static AppUpdate Fixture(byte[] payload){return new AppUpdate{Tag="v0.4.0",Version=new Version(0,4,0,0),Asset=new ReleaseAsset{Name="LyricsMeter-Setup.exe",Url=UpdateClient.Repository+"/releases/download/v0.4.0/LyricsMeter-Setup.exe",Size=payload.Length,Digest=Hash(payload)}};}
    static int Main()
    {
        string key=@"Software\LyricsMeterUpdateTests-"+Guid.NewGuid().ToString("N");
        string directory=Path.Combine(Path.GetTempPath(),"LyricsMeterUpdateTests-"+Guid.NewGuid().ToString("N"));
        try
        {
            byte[] payload=Encoding.UTF8.GetBytes("MZ - installer fixture, never executed");
            var update=Fixture(payload);string json=UpdateClient.Cache(update);Version version;
            Check(UpdateClient.TryVersion("v0.10",out version)&&version>new Version(0,9,0,0),"versions compare numerically, not alphabetically");
            Check(!UpdateClient.TryVersion("v0.4-beta",out version),"prerelease tags are ignored");
            Check(UpdateClient.Parse(json,new Version(0,3))!=null,"newer stable release selects the matching installer");
            Check(UpdateClient.Parse(json,new Version(0,4))==null&&UpdateClient.Parse(json,new Version(0,5))==null,"equal and older releases do not trigger an update");
            Check(UpdateClient.Parse(json.Replace("\"draft\":false","\"draft\":true"),new Version(0,3))==null,"draft releases are ignored");
            Check(UpdateClient.Parse(json.Replace("\"prerelease\":false","\"prerelease\":true"),new Version(0,3))==null,"prerelease releases are ignored");
            Check(UpdateClient.Parse("broken json",new Version(0,3))==null,"malformed release metadata is ignored");
            update.Asset.Url="https://example.com/LyricsMeter-Setup.exe";
            Check(UpdateClient.Parse(UpdateClient.Cache(update),new Version(0,3))==null,"an installer outside the project release is rejected");
            update=Fixture(payload);update.Asset.Size=UpdateClient.MaxInstallerBytes+1;
            Check(UpdateClient.Parse(UpdateClient.Cache(update),new Version(0,3))==null,"oversized installer metadata is rejected");
            update=Fixture(payload);update.Asset.Digest=null;Check(!update.CanInstall,"a release without a digest uses the release-page fallback");
            var handler=new Handler{Respond=request=>new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)}};
            using(var client=new UpdateClient(handler))Check(client.CheckAsync(new Version(0,3),CancellationToken.None).GetAwaiter().GetResult().Tag=="v0.4.0","GitHub release response is parsed by the network client");
            handler=new Handler{Respond=request=>new HttpResponseMessage(HttpStatusCode.NotFound)};
            using(var client=new UpdateClient(handler))Check(client.CheckAsync(new Version(0,3),CancellationToken.None).GetAwaiter().GetResult()==null,"a project with no published release stays quiet");
            update=Fixture(payload);handler=new Handler{Respond=request=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(payload)}};
            using(var client=new UpdateClient(handler))
            {
                string path=client.DownloadAsync(update,directory,null,CancellationToken.None).GetAwaiter().GetResult();
                Check(File.Exists(path)&&File.ReadAllText(path)==Encoding.UTF8.GetString(payload),"installer is written only after size and SHA-256 verification");
                File.Delete(path);
            }
            update=Fixture(payload);update.Asset.Digest="sha256:"+new string('0',64);
            handler=new Handler{Respond=request=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(payload)}};
            using(var client=new UpdateClient(handler))Reject(()=>client.DownloadAsync(update,directory,null,CancellationToken.None).GetAwaiter().GetResult(),"a checksum mismatch cannot become an executable");
            Check(Directory.GetFiles(directory).Length==0,"failed downloads leave no partial or executable files");
            update=Fixture(payload);handler=new Handler{Respond=request=>{var response=new HttpResponseMessage(HttpStatusCode.Redirect);response.Headers.Location=new Uri("http://example.com/update.exe");return response;}};
            using(var client=new UpdateClient(handler))Reject(()=>client.DownloadAsync(update,directory,null,CancellationToken.None).GetAwaiter().GetResult(),"redirects to insecure or unrelated hosts are rejected");
            handler=new Handler{Respond=request=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(payload)}};
            using(var cancel=new CancellationTokenSource())using(var client=new UpdateClient(handler))
            {
                cancel.Cancel();bool canceled=false;
                try{client.DownloadAsync(update,directory,null,cancel.Token).GetAwaiter().GetResult();}catch(OperationCanceledException){canceled=true;}
                Check(canceled&&Directory.GetFiles(directory).Length==0,"canceling an update leaves no runnable download");
            }
            var state=new UpdateState();DateTime now=DateTime.UtcNow;Check(state.Due(now),"a fresh install checks for releases");
            state.LastCheck=now;state.Pending=json;state.NotifiedTag="v0.4.0";state.Save(key);
            state=UpdateState.Load(key);
            Check(!state.Due(now.AddHours(1))&&state.Due(now.AddHours(6)),"automatic checks are limited to once every six hours");
            Check(!state.ShouldNotify(update)&&UpdateClient.Parse(state.Pending,new Version(0,3))!=null,"dismissal persists across restarts while the red-dot release remains cached");
            update.Tag="v0.5.0";Check(state.ShouldNotify(update),"a later version may show one new notice");
            state.Automatic=false;state.Save(key);Check(!UpdateState.Load(key).Due(now.AddDays(1)),"automatic checks can be disabled");
            using(var notice=new UpdateNotice("0.4.4"))
            {
                notice.DownloadProgress(42);
                notice.Retry("Retry test");
                Check(notice.ClientSize.Width>0,"update notice constructs cleanly without resize crash");
            }
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(key,false);
            if(Directory.Exists(directory)){foreach(string file in Directory.GetFiles(directory))File.Delete(file);Directory.Delete(directory);}
        }
    }
}
