using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MediaBar
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { void EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c); }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { void GetCount(out int n); void Item(int i, out IMMDevice d); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); void _2(); void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2 { void _1(); void _2(); void GetSessionEnumerator(out IAudioSessionEnumerator e); void RegisterSessionNotification(IAudioSessionNotification n); }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator { void GetCount(out int n); void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        void GetState(out int state); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9();
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out int pid);
        [PreserveSig] int IsSystemSoundsSession(); // 0 = sim
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        void SetMasterVolume(float v, ref Guid ctx);
        void GetMasterVolume(out float v);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    /// Volume do Spotify no mixer do Windows. Usar sempre da mesma thread (MTA).
    class SpotifyVolume
    {
        readonly List<ISimpleAudioVolume> sessions = new List<ISimpleAudioVolume>();
        Guid ctx = Guid.Empty;

        public void Refresh(HashSet<int> pids)
        {
            foreach (var s in sessions) Marshal.ReleaseComObject(s);
            sessions.Clear();
            if (pids.Count == 0) return;
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDeviceCollection devs = null;
            try
            {
                int n;
                en.EnumAudioEndpoints(0, 1, out devs); // saída, ativos
                devs.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    try { AddFrom(devs, i, pids); }
                    catch (COMException) { } // dispositivo saiu no meio da busca
                }
            }
            finally
            {
                if (devs != null) Marshal.ReleaseComObject(devs);
                Marshal.ReleaseComObject(en);
            }
        }

        void AddFrom(IMMDeviceCollection devs, int i, HashSet<int> pids)
        {
            IMMDevice d; object o; IAudioSessionEnumerator e; int n;
            devs.Item(i, out d);
            var iid = typeof(IAudioSessionManager2).GUID;
            d.Activate(ref iid, 23, IntPtr.Zero, out o);
            ((IAudioSessionManager2)o).GetSessionEnumerator(out e);
            e.GetCount(out n);
            for (int k = 0; k < n; k++)
            {
                object s; int pid;
                e.GetSession(k, out s);
                ((IAudioSessionControl2)s).GetProcessId(out pid);
                if (pids.Contains(pid)) sessions.Add((ISimpleAudioVolume)s);
                else Marshal.ReleaseComObject(s);
            }
            Marshal.ReleaseComObject(e); Marshal.ReleaseComObject(o); Marshal.ReleaseComObject(d);
        }

        public bool Available { get { return sessions.Count > 0; } }

        public void Get(out double vol, out bool mute)
        {
            float v; sessions[0].GetMasterVolume(out v); sessions[0].GetMute(out mute); vol = v;
        }
        public void Set(double vol) { foreach (var s in sessions) s.SetMasterVolume((float)Math.Max(0, Math.Min(1, vol)), ref ctx); }
        public void SetMute(bool m) { foreach (var s in sessions) s.SetMute(m, ref ctx); }
    }
}
