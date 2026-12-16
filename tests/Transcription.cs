using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LyricsMeter;

class Transcription
{
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }
    class Endpoint : HttpMessageHandler
    {
        internal bool Reject, Wait;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Check(request.Method == HttpMethod.Post, "transcription uses POST");
            Check(request.Headers.Authorization.Scheme == "Bearer" && request.Headers.Authorization.Parameter == "test-key", "user key sent in authorization header");
            Check(request.RequestUri.AbsoluteUri == "https://example.test/v1/audio/transcriptions", "user endpoint respected");
            string body = await request.Content.ReadAsStringAsync();
            Check(body.Contains("fixture-model") && body.Contains("audio/wav") && body.Contains("playback.wav") && body.Contains("response_format"), "multipart audio, model and JSON response format");
            if (Wait) await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(Reject ? HttpStatusCode.Unauthorized : HttpStatusCode.OK) {
                Content = new StringContent(Reject ? "private provider error" : "{\"text\":\"  Test transcription  \"}") };
        }
    }
    static int Main(string[] args)
    {
        try
        {
            Check(!TranscriptionSettings.ValidEndpoint("http://example.test") && !TranscriptionSettings.ValidEndpoint("https://user:key@example.test") &&
                TranscriptionSettings.ValidEndpoint("https://example.test/v1/audio/transcriptions"), "only HTTPS endpoints without embedded credentials");
            byte[] wave = LoopbackCapture.Wave(new byte[32000], 16000);
            Check(wave.Length == 32044 && BitConverter.ToInt32(wave, 24) == 16000 && BitConverter.ToInt16(wave, 22) == 1 &&
                BitConverter.ToInt16(wave, 34) == 16 && BitConverter.ToInt32(wave, 40) == 32000, "WAV length, mono PCM16 and sample rate");
            var settings = new TranscriptionSettings { Endpoint = "https://example.test/v1/audio/transcriptions", Model = "fixture-model", Key = "test-key" };
            using (var handler = new Endpoint())
            using (var client = new HttpClient(handler))
            {
                Check(LiveTranscription.SendAsync(client, settings, wave, CancellationToken.None).GetAwaiter().GetResult() == "Test transcription", "JSON transcript parsed");
                handler.Reject = true;
                bool rejected = false;
                try { LiveTranscription.SendAsync(client, settings, wave, CancellationToken.None).GetAwaiter().GetResult(); }
                catch (InvalidOperationException e) { rejected = e.Message.Contains("401") && !e.Message.Contains("private provider error"); }
                Check(rejected, "provider errors stop cleanly without exposing response contents");
                handler.Reject = false; handler.Wait = true;
                using (var cancellation = new CancellationTokenSource(100))
                {
                    bool cancelled = false;
                    try { LiveTranscription.SendAsync(client, settings, wave, cancellation.Token).GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) { cancelled = true; }
                    Check(cancelled, "stop cancels an in-flight upload");
                }
            }
            if (args.Length > 0 && args[0] == "--device")
            {
                using (var queue = new BlockingCollection<byte[]>(2))
                using (var cancellation = new CancellationTokenSource(500))
                {
                    try { Task.Run(() => LoopbackCapture.Record(queue, cancellation.Token)).GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) { }
                    Check(queue.Count == 0, "local device opens and stops; no audio uploaded or saved");
                }
            }
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
