using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LyricsMeter
{
    // WASAPI fallback for players that do not publish Windows media sessions.
    internal static class AudioPlayback
    {
        internal static string FindAudibleApp()
        {
            int pid;
            return FindAudibleApp(out pid);
        }

        internal static string FindAudibleApp(out int processId)
        {
            processId = 0;
            var enumerator = (IDeviceEnumerator)new DeviceEnumerator();
            IDeviceCollection devices = null;
            try
            {
                enumerator.EnumAudioEndpoints(0, 1, out devices); // Active render endpoints
                uint count;
                devices.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IDevice device = null;
                    try
                    {
                        devices.Item(i, out device);
                        string app = FindOnDevice(device, out processId);
                        if (app != null) return app;
                    }
                    catch (COMException) { } // Endpoint disconnected.
                    finally { Release(device); }
                }
                return null;
            }
            finally { Release(devices); Release(enumerator); }
        }

        private static string FindOnDevice(IDevice device, out int processId)
        {
            processId = 0;
            Guid id = typeof(ISessionManager).GUID;
            object manager = null;
            ISessions sessions = null;
            try
            {
                device.Activate(ref id, 23, IntPtr.Zero, out manager);
                ((ISessionManager)manager).GetSessionEnumerator(out sessions);
                int count;
                sessions.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    object session = null;
                    try
                    {
                        sessions.GetSession(i, out session);
                        var control = (ISessionControl)session;
                        int state;
                        control.GetState(out state);
                        if (state != 1 || control.IsSystemSoundsSession() == 0) continue;
                        float peak;
                        ((IPeakMeter)session).GetPeakValue(out peak);
                        if (peak <= 0) continue;

                        uint pid;
                        control.GetProcessId(out pid);
                        try
                        {
                            using (var process = Process.GetProcessById((int)pid))
                            {
                                processId = (int)pid;
                                return process.ProcessName;
                            }
                        }
                        catch (ArgumentException) { continue; }
                    }
                    catch (COMException) { }
                    catch (InvalidCastException) { } // Session has no peak meter.
                    finally { Release(session); }
                }
                return null;
            }
            finally { Release(sessions); Release(manager); }
        }

        private static void Release(object value)
        {
            if (value != null) Marshal.ReleaseComObject(value);
        }

        // Unused methods preserve the native COM vtable order.
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class DeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDeviceEnumerator
        {
            void EnumAudioEndpoints(int flow, uint states, out IDeviceCollection devices);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDeviceCollection
        {
            void GetCount(out uint count);
            void Item(uint index, out IDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevice
        {
            void Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISessionManager
        {
            void GetAudioSessionControl();
            void GetSimpleAudioVolume();
            void GetSessionEnumerator(out ISessions sessions);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISessions
        {
            void GetCount(out int count);
            void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISessionControl
        {
            void GetState(out int state);
            void GetDisplayName();
            void SetDisplayName();
            void GetIconPath();
            void SetIconPath();
            void GetGroupingParam();
            void SetGroupingParam();
            void RegisterAudioSessionNotification();
            void UnregisterAudioSessionNotification();
            void GetSessionIdentifier();
            void GetSessionInstanceIdentifier();
            void GetProcessId(out uint pid);
            [PreserveSig] int IsSystemSoundsSession();
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPeakMeter
        {
            void GetPeakValue(out float peak);
        }
    }
}
