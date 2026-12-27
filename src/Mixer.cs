using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MediaBar
{
    public class MixerApp
    {
        public string Key, Name;
        public ImageSource Icon;
        public double Volume;
        public bool Muted, Active, Limited;
    }

    [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionNotification { [PreserveSig] int OnSessionCreated(IntPtr session); }

    public class SessionWatcher : IAudioSessionNotification
    {
        readonly Action created;
        public SessionWatcher(Action created) { this.created = created; }
        public int OnSessionCreated(IntPtr session) { created(); return 0; }
    }

    /// Volume de cada aplicativo, mais o limite para apps novos.
    /// Identifica o app pelo texto da sessão de áudio; nunca abre o processo dele.
    public class Mixer
    {
        const string SystemKey = "#sistema";

        class Info { public string Name; public ImageSource Icon; }
        class Session { public string Key, Instance; public ISimpleAudioVolume Volume; public bool Active; }
        class Watched { public IAudioSessionManager2 Manager; public SessionWatcher Watcher; }

        public event Action<List<MixerApp>> Changed;

        readonly string knownPath;
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Dictionary<string, double> wantVolume = new Dictionary<string, double>();
        readonly Dictionary<string, bool> wantMute = new Dictionary<string, bool>();
        bool watching, limitOn, baseline; double limit = 0.3; volatile int burst;

        // Usados só pela thread do mixer.
        readonly List<Session> sessions = new List<Session>();
        readonly Dictionary<string, Watched> watched = new Dictionary<string, Watched>();
        readonly Dictionary<string, Info> infos = new Dictionary<string, Info>();
        readonly Dictionary<string, DateTime> firstSeen = new Dictionary<string, DateTime>();
        readonly HashSet<string> handled = new HashSet<string>(), limited = new HashSet<string>(), adjusted = new HashSet<string>();
        HashSet<string> known;

        public Mixer(string knownPath) { this.knownPath = knownPath; }

        public void Start()
        {
            var t = new Thread(Loop); t.IsBackground = true; t.SetApartmentState(ApartmentState.MTA); t.Start();
        }

        /// Painel aberto: publica a lista continuamente.
        public void Watch(bool on) { lock (gate) watching = on; wake.Set(); }
        public void SetVolume(string key, double v) { lock (gate) wantVolume[key] = Math.Max(0, Math.Min(1, v)); wake.Set(); }
        public void SetMute(string key, bool m) { lock (gate) wantMute[key] = m; wake.Set(); }

        /// justEnabled: quem já está no mixer agora passa a ser conhecido e não é alterado.
        public void SetLimit(bool on, int percent, bool justEnabled)
        {
            lock (gate) { limitOn = on; limit = percent / 100.0; if (on && justEnabled) baseline = true; }
            wake.Set();
        }

        void Loop()
        {
            while (true)
            {
                bool w, l;
                lock (gate) { w = watching; l = limitOn; }
                try
                {
                    ApplyPending();
                    if (w || l) { Scan(); if (l) { WatchDevices(); LimitNew(); } if (w) Publish(); }
                }
                catch (Exception e) { Debug.WriteLine(e); } // dispositivo ou app saiu no meio: tenta na próxima volta
                int wait = w ? 400 : l ? 3000 : Timeout.Infinite;
                if (burst > 0) { burst--; wait = 120; } // logo após um app novo, confere mais algumas vezes
                wake.WaitOne(wait);
            }
        }

        void ApplyPending()
        {
            KeyValuePair<string, double>[] v; KeyValuePair<string, bool>[] m;
            lock (gate)
            {
                v = new List<KeyValuePair<string, double>>(wantVolume).ToArray(); wantVolume.Clear();
                m = new List<KeyValuePair<string, bool>>(wantMute).ToArray(); wantMute.Clear();
            }
            // Ajustado pela pessoa: o limite não mexe mais neste app.
            foreach (var p in v) { adjusted.Add(p.Key); limited.Remove(p.Key); }
            var ctx = Guid.Empty;
            foreach (var s in sessions)
                try
                {
                    foreach (var p in v) if (p.Key == s.Key) s.Volume.SetMasterVolume((float)p.Value, ref ctx);
                    foreach (var p in m) if (p.Key == s.Key) s.Volume.SetMute(p.Value, ref ctx);
                }
                catch (COMException) { } // app fechou
        }

        delegate void DeviceAction(IMMDevice d);
        static void EachDevice(DeviceAction act)
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDeviceCollection devs = null;
            try
            {
                int n; en.EnumAudioEndpoints(0, 1, out devs); devs.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d = null;
                    try { devs.Item(i, out d); act(d); }
                    catch (COMException) { }
                    finally { if (d != null) Marshal.ReleaseComObject(d); }
                }
            }
            finally { if (devs != null) Marshal.ReleaseComObject(devs); Marshal.ReleaseComObject(en); }
        }

        static IAudioSessionManager2 ManagerOf(IMMDevice d)
        {
            object o; var iid = typeof(IAudioSessionManager2).GUID;
            d.Activate(ref iid, 23, IntPtr.Zero, out o);
            return (IAudioSessionManager2)o;
        }

        void Scan()
        {
            foreach (var s in sessions) Marshal.ReleaseComObject(s.Volume);
            sessions.Clear();
            EachDevice(d =>
            {
                var m = ManagerOf(d); IAudioSessionEnumerator e; int n;
                m.GetSessionEnumerator(out e); e.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    object o; e.GetSession(i, out o);
                    var c = (IAudioSessionControl2)o;
                    int state; string id, inst;
                    c.GetState(out state);
                    if (state == 2) { Marshal.ReleaseComObject(o); continue; } // encerrada
                    c.GetSessionIdentifier(out id); c.GetSessionInstanceIdentifier(out inst);
                    bool system = c.IsSystemSoundsSession() == 0;
                    var path = system ? "" : AppIdentity.PathFrom(id);
                    if (!system && path == "") { Marshal.ReleaseComObject(o); continue; }
                    var key = system ? SystemKey : AppIdentity.Key(path);
                    if (!infos.ContainsKey(key)) infos[key] = system ? new Info { Name = "Sons do Windows" } : Describe(path);
                    sessions.Add(new Session { Key = key, Instance = inst, Active = state == 1, Volume = (ISimpleAudioVolume)o });
                }
                Marshal.ReleaseComObject(e); Marshal.ReleaseComObject(m);
            });
        }

        /// Pede ao Windows para avisar assim que um app abrir som, em vez de esperar a próxima busca.
        void WatchDevices()
        {
            var present = new HashSet<string>();
            EachDevice(d =>
            {
                string id; d.GetId(out id); present.Add(id);
                if (watched.ContainsKey(id)) return;
                var w = new Watched { Manager = ManagerOf(d), Watcher = new SessionWatcher(() => { burst = 8; wake.Set(); }) };
                IAudioSessionEnumerator e; w.Manager.GetSessionEnumerator(out e); Marshal.ReleaseComObject(e); // exigido para os avisos funcionarem
                w.Manager.RegisterSessionNotification(w.Watcher);
                watched[id] = w;
            });
            foreach (var id in new List<string>(watched.Keys))
                if (!present.Contains(id)) { Marshal.ReleaseComObject(watched[id].Manager); watched.Remove(id); }
        }

        void LimitNew()
        {
            bool first; double max;
            lock (gate) { first = baseline; baseline = false; max = limit; }
            if (known == null)
            {
                known = new HashSet<string>();
                if (File.Exists(knownPath)) known.UnionWith(File.ReadAllLines(knownPath)); else first = true;
            }
            bool changed = first; var now = DateTime.UtcNow; var ctx = Guid.Empty;
            foreach (var s in sessions)
            {
                if (s.Key == SystemKey || AppIdentity.Exempt(s.Key) || !handled.Add(s.Instance)) continue;
                bool isKnown = known.Contains(s.Key);
                if (first || isKnown && !firstSeen.ContainsKey(s.Key)) { changed |= known.Add(s.Key); continue; }
                bool brandNew = !isKnown;
                if (brandNew) { known.Add(s.Key); firstSeen[s.Key] = now; changed = true; }
                if (adjusted.Contains(s.Key) || (now - firstSeen[s.Key]).TotalSeconds > 60) continue;
                float v; s.Volume.GetMasterVolume(out v);
                // Jogos costumam abrir mais de uma sessão ao iniciar. As seguintes só são
                // reduzidas se vierem a 100%; outro valor já é escolha de alguém.
                if (v > max + 0.005 && (brandNew || v > 0.995)) { s.Volume.SetMasterVolume((float)max, ref ctx); limited.Add(s.Key); }
            }
            if (changed)
                try { File.WriteAllLines(knownPath, new List<string>(known).ToArray()); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        void Publish()
        {
            var apps = new Dictionary<string, MixerApp>(); var list = new List<MixerApp>();
            foreach (var s in sessions)
            {
                MixerApp a;
                if (!apps.TryGetValue(s.Key, out a))
                {
                    float v; bool m; s.Volume.GetMasterVolume(out v); s.Volume.GetMute(out m);
                    a = new MixerApp { Key = s.Key, Name = infos[s.Key].Name, Icon = infos[s.Key].Icon, Volume = v, Muted = m, Limited = limited.Contains(s.Key) };
                    apps[s.Key] = a; list.Add(a);
                }
                a.Active |= s.Active;
            }
            list.Sort((x, y) => x.Active != y.Active ? (x.Active ? -1 : 1) : string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase));
            var h = Changed; if (h != null) h(list);
        }

        /// Nome e ícone lidos do arquivo no disco.
        static Info Describe(string devicePath)
        {
            var path = Native.DosPath(devicePath);
            var i = new Info(); string desc = "";
            try { desc = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch (Exception e) { Debug.WriteLine(e); }
            i.Name = AppIdentity.Name(desc, path);
            try
            {
                using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(path))
                {
                    var b = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    b.Freeze(); i.Icon = b;
                }
            }
            catch (Exception e) { Debug.WriteLine(e); }
            return i;
        }
    }
}
