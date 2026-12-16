using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace LyricsMeter
{
    // Opt-in, bounded-memory loopback recording. No microphone and no audio files on disk.
    internal sealed class TranscriptionSettings
    {
        internal string Endpoint = "https://api.openai.com/v1/audio/transcriptions", Model = "", Key = "";
        internal static bool ValidEndpoint(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Scheme == "https" &&
                string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment) && string.IsNullOrEmpty(uri.Query);
        }
        internal static TranscriptionSettings Load()
        {
            var settings = new TranscriptionSettings();
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\LyricsMeter\Transcription"))
            {
                if (key == null) return settings;
                settings.Endpoint = key.GetValue("Endpoint", settings.Endpoint) as string;
                settings.Model = key.GetValue("Model", "") as string;
                try
                {
                    var encrypted = key.GetValue("Key") as byte[];
                    if (encrypted != null) settings.Key = Encoding.UTF8.GetString(ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser));
                }
                catch (CryptographicException) { settings.Key = ""; }
            }
            return settings;
        }
        internal void Save()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\LyricsMeter\Transcription"))
            {
                key.SetValue("Endpoint", Endpoint);
                key.SetValue("Model", Model);
                if (string.IsNullOrEmpty(Key)) key.DeleteValue("Key", false);
                else key.SetValue("Key", ProtectedData.Protect(Encoding.UTF8.GetBytes(Key), null, DataProtectionScope.CurrentUser), RegistryValueKind.Binary);
            }
        }
    }

    internal static class LiveTranscription
    {
        [DataContract] private sealed class Transcript { [DataMember] public string text { get; set; } }

        internal static async Task<string> SendAsync(HttpClient client, TranscriptionSettings settings, byte[] wave, CancellationToken token)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Post, settings.Endpoint))
            using (var form = new MultipartFormDataContent())
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Key);
                form.Add(new StringContent(settings.Model), "model");
                form.Add(new StringContent("json"), "response_format");
                var audio = new ByteArrayContent(wave);
                audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
                form.Add(audio, "file", "playback.wav");
                request.Content = form;
                using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("Transcription stopped: HTTP " + (int)response.StatusCode + ". Check the API URL, model, key and account quota.");
                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        var result = (Transcript)new DataContractJsonSerializer(typeof(Transcript)).ReadObject(stream);
                        return result == null ? "" : (result.text ?? "").Trim();
                    }
                }
            }
        }

        internal static async Task RunAsync(TranscriptionSettings settings, Action<string> publish, CancellationToken token)
        {
            if (!TranscriptionSettings.ValidEndpoint(settings.Endpoint)) throw new InvalidOperationException("Enter an HTTPS transcription endpoint.");
            using (var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var queue = new BlockingCollection<byte[]>(2))
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false })
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(40), MaxResponseContentBufferSize = 262144 })
            {
                lifetime.CancelAfter(TimeSpan.FromMinutes(15));
                var capture = Task.Factory.StartNew(() => {
                    try { LoopbackCapture.Record(queue, lifetime.Token); }
                    finally { queue.CompleteAdding(); }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                try
                {
                    foreach (var wave in queue.GetConsumingEnumerable(lifetime.Token))
                    {
                        string text = await SendAsync(client, settings, wave, lifetime.Token).ConfigureAwait(false);
                        lifetime.Token.ThrowIfCancellationRequested();
                        if (!string.IsNullOrWhiteSpace(text)) publish(text.Length > 1200 ? text.Substring(0, 1200) : text);
                    }
                    await capture.ConfigureAwait(false);
                }
                finally
                {
                    lifetime.Cancel();
                    try { capture.GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
                }
            }
        }
    }

    internal static class LoopbackCapture
    {
        internal static byte[] Wave(byte[] pcm, int rate)
        {
            using (var memory = new MemoryStream())
            using (var writer = new BinaryWriter(memory))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + pcm.Length);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                writer.Write((short)1); writer.Write((short)1); writer.Write(rate);
                writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(pcm.Length); writer.Write(pcm);
                return memory.ToArray();
            }
        }

        internal static void Record(BlockingCollection<byte[]> queue, CancellationToken token)
        {
            object enumerator = null, endpoint = null, audio = null, capture = null;
            IntPtr format = IntPtr.Zero;
            bool started = false;
            try
            {
                enumerator = new Enumerator();
                IDevice device;
                ((IEnum)enumerator).GetDefaultAudioEndpoint(0, 0, out device);
                endpoint = device;
                Guid audioId = typeof(IAudio).GUID;
                device.Activate(ref audioId, 23, IntPtr.Zero, out audio);
                var client = (IAudio)audio;
                client.GetMixFormat(out format);
                int channels = (ushort)Marshal.ReadInt16(format, 2);
                int rate = Marshal.ReadInt32(format, 4);
                int block = (ushort)Marshal.ReadInt16(format, 12);
                int bits = (ushort)Marshal.ReadInt16(format, 14);
                int tag = (ushort)Marshal.ReadInt16(format);
                if (tag == 65534) tag = Marshal.ReadInt32(format, 24); // WAVEFORMATEXTENSIBLE sub-format.
                bool floating = tag == 3 && bits == 32;
                if (channels < 1 || channels > 32 || rate < 8000 || rate > 192000 ||
                    block != channels * (bits / 8) || (!floating && !(tag == 1 && (bits == 16 || bits == 24 || bits == 32))))
                    throw new InvalidOperationException("This output device uses an unsupported audio format.");
                client.Initialize(0, 0x20000, 10000000, 0, format, IntPtr.Zero);
                Guid captureId = typeof(ICapture).GUID;
                client.GetService(ref captureId, out capture);
                var reader = (ICapture)capture;
                client.Start(); started = true;
                using (var pcm = new MemoryStream(rate * 16))
                using (var writer = new BinaryWriter(pcm))
                {
                    var clock = Stopwatch.StartNew();
                    bool audible = false;
                    byte[] packet = new byte[rate * block];
                    while (!token.IsCancellationRequested)
                    {
                        uint frames;
                        reader.GetNextPacketSize(out frames);
                        while (frames > 0)
                        {
                            IntPtr data; uint flags; ulong position, stamp;
                            reader.GetBuffer(out data, out frames, out flags, out position, out stamp);
                            try
                            {
                                int bytes = checked((int)frames * block);
                                if (bytes > packet.Length) throw new InvalidOperationException("Audio packet exceeds the capture limit.");
                                bool silent = (flags & 2) != 0;
                                if (!silent) Marshal.Copy(data, packet, 0, bytes);
                                for (int frame = 0; frame < frames && pcm.Length < rate * 20; frame++)
                                {
                                    double sample = 0;
                                    if (!silent)
                                        for (int channel = 0; channel < channels; channel++)
                                        {
                                            int offset = frame * block + channel * (bits / 8);
                                            if (floating) sample += BitConverter.ToSingle(packet, offset);
                                            else if (bits == 16) sample += BitConverter.ToInt16(packet, offset) / 32768.0;
                                            else if (bits == 32) sample += BitConverter.ToInt32(packet, offset) / 2147483648.0;
                                            else sample += ((packet[offset] << 8) | (packet[offset + 1] << 16) | (packet[offset + 2] << 24)) / 2147483648.0;
                                        }
                                    sample /= channels;
                                    if (double.IsNaN(sample) || double.IsInfinity(sample)) sample = 0;
                                    audible |= Math.Abs(sample) > 0.003;
                                    writer.Write((short)(Math.Max(-1, Math.Min(1, sample)) * 32767));
                                }
                            }
                            finally { reader.ReleaseBuffer(frames); }
                            token.ThrowIfCancellationRequested();
                            reader.GetNextPacketSize(out frames);
                        }
                        if (clock.ElapsedMilliseconds >= 8000)
                        {
                            if (audible && pcm.Length > rate)
                            {
                                byte[] wave = Wave(pcm.ToArray(), rate);
                                if (!queue.TryAdd(wave)) { byte[] discarded; queue.TryTake(out discarded); queue.TryAdd(wave); }
                            }
                            pcm.SetLength(0); pcm.Position = 0; audible = false; clock.Restart();
                        }
                        if (token.WaitHandle.WaitOne(30)) break;
                    }
                    token.ThrowIfCancellationRequested();
                }
            }
            finally
            {
                if (started) { try { ((IAudio)audio).Stop(); } catch (COMException) { } }
                if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
                foreach (object item in new[] { capture, audio, endpoint, enumerator })
                    if (item != null) Marshal.ReleaseComObject(item);
            }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnum { void EnumAudioEndpoints(); void GetDefaultAudioEndpoint(int flow, int role, out IDevice device); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevice { void Activate(ref Guid id, uint context, IntPtr args, [MarshalAs(UnmanagedType.IUnknown)] out object value); }
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudio
        {
            void Initialize(int mode, uint flags, long duration, long period, IntPtr format, IntPtr session);
            void GetBufferSize(); void GetStreamLatency(); void GetCurrentPadding(); void IsFormatSupported();
            void GetMixFormat(out IntPtr format); void GetDevicePeriod();
            void Start(); void Stop(); void Reset(); void SetEventHandle();
            void GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }
        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICapture
        {
            void GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong position, out ulong stamp);
            void ReleaseBuffer(uint frames); void GetNextPacketSize(out uint frames);
        }
    }
}
