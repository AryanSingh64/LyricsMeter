using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.NetworkInformation;

namespace LyricsMeter
{
    public struct NetworkSpeedSample
    {
        public double DownloadBytesPerSec { get; set; }
        public double UploadBytesPerSec { get; set; }
    }

    public class NetworkMonitor : IDisposable
    {
        private readonly List<NetworkInterface> _cachedInterfaces = new List<NetworkInterface>();
        private long _lastInBytes = 0;
        private long _lastOutBytes = 0;
        private long _lastTimestamp = 0;
        private bool _isFirstSample = true;
        private int _sampleCount = 0;
        private int _zeroStreak = 0;
        private string _lastAdapterSummary = "";

        public long SessionDownloadBytes { get; private set; }
        public long SessionUploadBytes { get; private set; }
        public double PeakDownloadBytesPerSec { get; private set; }
        public double PeakUploadBytesPerSec { get; private set; }

        public NetworkMonitor()
        {
            RefreshInterfaces();
            try
            {
                NetworkChange.NetworkAddressChanged += OnNetworkChanged;
                NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
            }
            catch {}
        }

        private void OnNetworkChanged(object sender, EventArgs e) { RefreshInterfaces(); }

        public void Dispose()
        {
            try
            {
                NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
                NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
            }
            catch { }
        }

        public void ResetSessionStats()
        {
            SessionDownloadBytes = 0;
            SessionUploadBytes = 0;
            PeakDownloadBytesPerSec = 0;
            PeakUploadBytesPerSec = 0;
        }

        public void RefreshInterfaces()
        {
            lock (_cachedInterfaces)
            {
                var previous = _cachedInterfaces.ConvertAll(network => network.Id);
                _cachedInterfaces.Clear();
                try
                {
                    NetworkInterface[] all = NetworkInterface.GetAllNetworkInterfaces();
                    var summary = new System.Text.StringBuilder();
                    foreach (NetworkInterface ni in all)
                    {
                        if (ni.OperationalStatus == OperationalStatus.Up &&
                            ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                        {
                            _cachedInterfaces.Add(ni);
                            if (summary.Length > 0) summary.Append(", ");
                            summary.Append(ni.NetworkInterfaceType).Append('(').Append(ni.Speed / 1000000).Append("Mbps)");
                        }
                    }
                    _lastAdapterSummary = summary.Length > 0 ? summary.ToString() : "none-up";
                    AppLog.InfoOncePerMinute("net_if_" + _lastAdapterSummary, "Network", "Active adapters (" + _cachedInterfaces.Count + "): " + _lastAdapterSummary);
                }
                catch (Exception ex)
                {
                    _lastAdapterSummary = "error:" + ex.GetType().Name;
                    AppLog.Error("Network.Refresh", ex);
                }
                if (previous.Count != _cachedInterfaces.Count || _cachedInterfaces.Exists(network => !previous.Contains(network.Id)))
                    _isFirstSample = true;
            }
        }

        internal string DescribeState()
        {
            lock (_cachedInterfaces)
            {
                return string.Format("adapters={0} [{1}] sessionDown={2} sessionUp={3}",
                    _cachedInterfaces.Count, _lastAdapterSummary, FormatBytes(SessionDownloadBytes), FormatBytes(SessionUploadBytes));
            }
        }

        public NetworkSpeedSample GetCurrentSpeed()
        {
            // Refresh immediately if no adapter was found yet; otherwise every 30s.
            _sampleCount++;
            bool empty;
            lock (_cachedInterfaces) empty = _cachedInterfaces.Count == 0;
            if (empty || _sampleCount >= 30 || _zeroStreak >= 10)
            {
                _sampleCount = 0;
                _zeroStreak = 0;
                RefreshInterfaces();
            }

            long currentIn = 0;
            long currentOut = 0;
            int readOk = 0;

            lock (_cachedInterfaces)
            {
                for (int i = 0; i < _cachedInterfaces.Count; i++)
                {
                    try
                    {
                        IPInterfaceStatistics stats = _cachedInterfaces[i].GetIPStatistics();
                        currentIn += stats.BytesReceived;
                        currentOut += stats.BytesSent;
                        readOk++;
                    }
                    catch (Exception ex)
                    {
                        AppLog.InfoOncePerMinute("net_stat_err_" + i, "Network", "GetIPStatistics failed on " + _cachedInterfaces[i].NetworkInterfaceType + ": " + ex.Message);
                    }
                }
            }
            if (readOk == 0) _zeroStreak++;
            else _zeroStreak = 0;

            long currentTimestamp = Stopwatch.GetTimestamp();

            if (_isFirstSample)
            {
                _lastInBytes = currentIn;
                _lastOutBytes = currentOut;
                _lastTimestamp = currentTimestamp;
                _isFirstSample = false;

                return new NetworkSpeedSample();
            }

            double elapsedSeconds = (double)(currentTimestamp - _lastTimestamp) / Stopwatch.Frequency;
            if (elapsedSeconds <= 0.05)
            {
                return new NetworkSpeedSample();
            }

            long deltaIn = currentIn >= _lastInBytes ? (currentIn - _lastInBytes) : 0;
            long deltaOut = currentOut >= _lastOutBytes ? (currentOut - _lastOutBytes) : 0;

            double inBps = deltaIn / elapsedSeconds;
            double outBps = deltaOut / elapsedSeconds;

            SessionDownloadBytes += deltaIn;
            SessionUploadBytes += deltaOut;
            if (inBps > PeakDownloadBytesPerSec) PeakDownloadBytesPerSec = inBps;
            if (outBps > PeakUploadBytesPerSec) PeakUploadBytesPerSec = outBps;

            _lastInBytes = currentIn;
            _lastOutBytes = currentOut;
            _lastTimestamp = currentTimestamp;

            return new NetworkSpeedSample
            {
                DownloadBytesPerSec = inBps,
                UploadBytesPerSec = outBps
            };
        }

        public static string FormatSpeed(double bytesPerSec, bool useBits)
        {
            if (useBits)
            {
                double bitsPerSec = bytesPerSec * 8.0;
                if (bitsPerSec < 1000.0 * 1000.0)
                {
                    return string.Format("{0:0.0} Kbps", bitsPerSec / 1000.0);
                }
                else if (bitsPerSec < 1000.0 * 1000.0 * 1000.0)
                {
                    return string.Format("{0:0.00} Mbps", bitsPerSec / (1000.0 * 1000.0));
                }
                else
                {
                    return string.Format("{0:0.00} Gbps", bitsPerSec / (1000.0 * 1000.0 * 1000.0));
                }
            }

            if (bytesPerSec < 1024.0 * 1024.0)
            {
                return string.Format("{0:0.0} KB/s", bytesPerSec / 1024.0);
            }
            else if (bytesPerSec < 1024.0 * 1024.0 * 1024.0)
            {
                return string.Format("{0:0.00} MB/s", bytesPerSec / (1024.0 * 1024.0));
            }
            else
            {
                return string.Format("{0:0.00} GB/s", bytesPerSec / (1024.0 * 1024.0 * 1024.0));
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024L * 1024L)
            {
                return string.Format("{0:0.0} KB", bytes / 1024.0);
            }
            else if (bytes < 1024L * 1024L * 1024L)
            {
                return string.Format("{0:0.0} MB", bytes / (1024.0 * 1024.0));
            }
            else
            {
                return string.Format("{0:0.00} GB", bytes / (1024.0 * 1024.0 * 1024.0));
            }
        }
    }
}
