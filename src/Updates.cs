using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace LyricsMeter
{
    [DataContract] internal sealed class ReleaseAsset
    {
        [DataMember(Name="name")] public string Name { get; set; }
        [DataMember(Name="browser_download_url")] public string Url { get; set; }
        [DataMember(Name="digest")] public string Digest { get; set; }
        [DataMember(Name="size")] public long Size { get; set; }
    }
    [DataContract] internal sealed class ReleaseDocument
    {
        [DataMember(Name="tag_name")] public string Tag { get; set; }
        [DataMember(Name="draft")] public bool Draft { get; set; }
        [DataMember(Name="prerelease")] public bool Prerelease { get; set; }
        [DataMember(Name="assets")] public List<ReleaseAsset> Assets { get; set; }
    }
    internal sealed class AppUpdate
    {
        internal string Tag;
        internal Version Version;
        internal ReleaseAsset Asset;
        internal string Page { get { return UpdateClient.Repository+"/releases/tag/"+Uri.EscapeDataString(Tag); } }
        internal string DisplayVersion { get { return Version.ToString(3); } }
        internal bool CanInstall { get { return UpdateClient.ValidDigest(Asset.Digest); } }
    }
    internal sealed class UpdateClient : IDisposable
    {
        internal const string Repository="https://github.com/AryanSingh64/LyricsMeter";
        internal const string Endpoint="https://api.github.com/repos/AryanSingh64/LyricsMeter/releases/latest";
        internal const long MaxInstallerBytes=64L*1024*1024;
        private readonly HttpClient _client;
        internal static Version Current { get { return Normalize(Assembly.GetExecutingAssembly().GetName().Version); } }
        internal UpdateClient(HttpMessageHandler handler=null)
        {
            _client=new HttpClient(handler??new HttpClientHandler { AllowAutoRedirect=false });
            _client.Timeout=TimeSpan.FromMinutes(3);_client.MaxResponseContentBufferSize=512*1024;
            _client.DefaultRequestHeaders.UserAgent.ParseAdd("LyricsMeter/"+Current.ToString(3));
            _client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        }
        internal static Version Normalize(Version v){return new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision));}
        internal static bool TryVersion(string tag,out Version version)
        {
            version=null;if(string.IsNullOrWhiteSpace(tag)||tag.Length>40)return false;
            string text=tag.StartsWith("v",StringComparison.OrdinalIgnoreCase)?tag.Substring(1):tag;
            Version parsed;if(!Version.TryParse(text,out parsed)||parsed.Major<0)return false;
            version=Normalize(parsed);return true;
        }
        internal static bool ValidDigest(string digest)
        {
            if(digest==null||!digest.StartsWith("sha256:",StringComparison.Ordinal)||digest.Length!=71)return false;
            for(int i=7;i<digest.Length;i++)if(!Uri.IsHexDigit(digest[i]))return false;return true;
        }
        internal static AppUpdate Parse(string json,Version current)
        {
            if(string.IsNullOrEmpty(json)||json.Length>512*1024)return null;
            ReleaseDocument release;
            try{using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json)))release=(ReleaseDocument)new DataContractJsonSerializer(typeof(ReleaseDocument)).ReadObject(stream);}
            catch(SerializationException){return null;}catch(System.Xml.XmlException){return null;}
            Version version;
            if(release==null||release.Draft||release.Prerelease||!TryVersion(release.Tag,out version)||version<=Normalize(current)||release.Assets==null)return null;
            string expected=Repository+"/releases/download/"+Uri.EscapeDataString(release.Tag)+"/LyricsMeter-Setup.exe";
            foreach(var asset in release.Assets)
                if(asset!=null&&asset.Name=="LyricsMeter-Setup.exe"&&asset.Url==expected&&asset.Size>0&&asset.Size<=MaxInstallerBytes)
                    return new AppUpdate { Tag=release.Tag,Version=version,Asset=asset };
            return null;
        }
        internal static string Cache(AppUpdate update)
        {
            if(update==null)return "";
            var doc=new ReleaseDocument { Tag=update.Tag,Assets=new List<ReleaseAsset>{update.Asset} };
            using(var stream=new MemoryStream()){new DataContractJsonSerializer(typeof(ReleaseDocument)).WriteObject(stream,doc);return Encoding.UTF8.GetString(stream.ToArray());}
        }
        internal async Task<AppUpdate> CheckAsync(Version current,CancellationToken token)
        {
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                using(var response=await _client.GetAsync(Endpoint,HttpCompletionOption.ResponseContentRead,timeout.Token).ConfigureAwait(false))
                {
                    if(response.StatusCode==HttpStatusCode.NotFound)return null;
                    response.EnsureSuccessStatusCode();return Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false),current);
                }
            }
        }
        private static bool TrustedDownload(Uri url)
        {
            return url!=null&&url.Scheme==Uri.UriSchemeHttps&&url.IsDefaultPort&&string.IsNullOrEmpty(url.UserInfo)&&
                (url.Host=="github.com"||url.Host=="release-assets.githubusercontent.com"||url.Host=="objects.githubusercontent.com"||url.Host=="github-releases.githubusercontent.com");
        }
        private async Task<HttpResponseMessage> DownloadResponse(Uri url,CancellationToken token)
        {
            for(int hop=0;hop<5;hop++)
            {
                if(!TrustedDownload(url))throw new InvalidDataException("Unexpected update download destination.");
                var response=await _client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
                int code=(int)response.StatusCode;
                if(code==301||code==302||code==303||code==307||code==308)
                {
                    Uri redirect=response.Headers.Location;response.Dispose();
                    if(redirect==null)throw new InvalidDataException("Missing update download destination.");
                    url=redirect.IsAbsoluteUri?redirect:new Uri(url,redirect);continue;
                }
                try{response.EnsureSuccessStatusCode();return response;}catch{response.Dispose();throw;}
            }
            throw new InvalidDataException("Too many update redirects.");
        }
        internal async Task<string> DownloadAsync(AppUpdate update,string directory,IProgress<int> progress,CancellationToken token)
        {
            // Revalidate cached metadata before using it as an executable source.
            var validated=Parse(Cache(update),new Version(0,0));
            if(validated==null||!validated.CanInstall)throw new InvalidDataException("A verified installer is unavailable. Open the release page instead.");
            Directory.CreateDirectory(directory);
            string partial=Path.Combine(directory,Guid.NewGuid().ToString("N")+".download");
            string final=Path.Combine(directory,"LyricsMeter-"+validated.DisplayVersion+"-Setup.exe");
            try
            {
                using(var response=await DownloadResponse(new Uri(validated.Asset.Url),token).ConfigureAwait(false))
                {
                    if(response.Content.Headers.ContentLength.HasValue&&response.Content.Headers.ContentLength.Value!=validated.Asset.Size)throw new InvalidDataException("Update size did not match the release.");
                    using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(var output=new FileStream(partial,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
                    using(var hash=SHA256.Create())
                    {
                        byte[] bytes=new byte[65536];long total=0;int count,last=-1;
                        while((count=await input.ReadAsync(bytes,0,bytes.Length,token).ConfigureAwait(false))>0)
                        {
                            total+=count;if(total>validated.Asset.Size||total>MaxInstallerBytes)throw new InvalidDataException("Update was larger than expected.");
                            await output.WriteAsync(bytes,0,count,token).ConfigureAwait(false);hash.TransformBlock(bytes,0,count,null,0);
                            int percent=(int)(total*100/validated.Asset.Size);if(percent!=last){last=percent;if(progress!=null)progress.Report(percent);}
                        }
                        hash.TransformFinalBlock(new byte[0],0,0);
                        string digest=BitConverter.ToString(hash.Hash).Replace("-","").ToLowerInvariant();
                        if(total!=validated.Asset.Size||!string.Equals(validated.Asset.Digest,"sha256:"+digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Update verification failed.");
                    }
                }
                token.ThrowIfCancellationRequested();
                if(File.Exists(final))File.Delete(final);File.Move(partial,final);return final;
            }
            finally{if(File.Exists(partial))File.Delete(partial);}
        }
        public void Dispose(){_client.Dispose();}
    }
    internal sealed class UpdateState
    {
        internal bool Automatic=true;
        internal string NotifiedTag="",Pending="";
        internal DateTime LastCheck=DateTime.MinValue;
        internal bool Due(DateTime now){return Automatic&&(now<LastCheck||now-LastCheck>=TimeSpan.FromHours(6));}
        internal bool ShouldNotify(AppUpdate update){return update!=null&&update.Tag!=NotifiedTag;}
        internal static UpdateState Load(string path=@"Software\LyricsMeter\Updates")
        {
            var state=new UpdateState();
            try{using(var k=Registry.CurrentUser.OpenSubKey(path))if(k!=null)
            {
                state.Automatic=!Equals(k.GetValue("Automatic"),0);state.NotifiedTag=k.GetValue("NotifiedTag","") as string??"";
                state.Pending=k.GetValue("Pending","") as string??"";
                DateTime stamp;if(DateTime.TryParse(k.GetValue("LastCheck","") as string,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out stamp))state.LastCheck=stamp.ToUniversalTime();
            }}catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}catch(IOException){}
            return state;
        }
        internal void Save(string path=@"Software\LyricsMeter\Updates")
        {
            try{using(var k=Registry.CurrentUser.CreateSubKey(path))
            {k.SetValue("Automatic",Automatic?1:0);k.SetValue("NotifiedTag",NotifiedTag);k.SetValue("Pending",Pending);k.SetValue("LastCheck",LastCheck.ToString("o",CultureInfo.InvariantCulture));}}
            catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}catch(IOException){}
        }
    }
}
