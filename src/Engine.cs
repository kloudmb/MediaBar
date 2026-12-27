using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Storage.Streams;
using Windows.Media.Control;

namespace MediaBar
{
    public class State
    {
        public bool Running, HasMedia, Playing, HasVolume, Muted;
        public string Title = "", Artist = "";
        public double Volume;
        public byte[] Cover;
        public string Source = "";
    }

    public enum Command { PlayPause, Next, Previous }

    /// Conversa com o Spotify numa thread própria e publica o estado atual.
    public class Engine
    {
        public event Action<State> Changed;

        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Queue<Command> commands = new Queue<Command>();
        readonly SpotifyVolume audio = new SpotifyVolume();
        double? wantVolume; bool? wantMute;
        GlobalSystemMediaTransportControlsSessionManager manager;
        string coverKey; byte[] cover; int coverTries;
        HashSet<int> pids = new HashSet<int>(); DateTime rescan = DateTime.MinValue;
        IntPtr window; string lastSong = "", lastArtist = "";

        public void Start()
        {
            var t = new Thread(Loop); t.IsBackground = true; t.SetApartmentState(ApartmentState.MTA); t.Start();
        }
        public void Send(Command c) { lock (commands) commands.Enqueue(c); wake.Set(); }
        public void SetVolume(double v) { lock (commands) { wantVolume = v; } wake.Set(); }
        public void SetMute(bool m) { lock (commands) { wantMute = m; } wake.Set(); }

        void Loop()
        {
            var next = DateTime.MinValue;
            while (true)
            {
                try
                {
                    ApplyVolume();
                    if (RunCommands()) next = DateTime.UtcNow.AddMilliseconds(150);
                    if (DateTime.UtcNow >= next)
                    {
                        var s = Read();
                        next = DateTime.UtcNow.AddMilliseconds(s.Running ? 600 : 1500);
                        var h = Changed; if (h != null) h(s);
                    }
                }
                catch (Exception e)
                {
                    // Spotify ou o serviço de mídia podem sumir a qualquer momento: reconecta na próxima volta.
                    Debug.WriteLine(e);
                    manager = null;
                    next = DateTime.UtcNow.AddSeconds(1);
                }
                var wait = (int)Math.Max(10, Math.Min(1500, (next - DateTime.UtcNow).TotalMilliseconds));
                wake.WaitOne(wait);
            }
        }

        void ApplyVolume()
        {
            double? v; bool? m;
            lock (commands) { v = wantVolume; m = wantMute; wantVolume = null; wantMute = null; }
            if (v.HasValue) audio.Set(v.Value);
            if (m.HasValue) audio.SetMute(m.Value);
        }

        bool RunCommands()
        {
            bool any = false;
            while (true)
            {
                Command c;
                lock (commands) { if (commands.Count == 0) return any; c = commands.Dequeue(); }
                any = true;
                GlobalSystemMediaTransportControlsSession s = null;
                try { s = FindSession(); } catch (Exception e) { Debug.WriteLine(e); }
                if (s == null)
                {
                    // Integração de mídia desligada no Spotify: fala direto com a janela dele.
                    if (Native.IsWindow(window)) Native.AppCommand(window, c == Command.PlayPause ? 14 : c == Command.Next ? 11 : 12);
                    else if (c == Command.PlayPause) OpenSpotify();
                    continue;
                }
                if (c == Command.PlayPause) Wait(s.TryTogglePlayPauseAsync());
                else if (c == Command.Next) Wait(s.TrySkipNextAsync());
                else Wait(s.TrySkipPreviousAsync());
            }
        }

        static T Wait<T>(IAsyncOperation<T> op)
        {
            var limit = DateTime.UtcNow.AddSeconds(3);
            while (op.Status == AsyncStatus.Started)
            {
                if (DateTime.UtcNow > limit) { op.Cancel(); throw new TimeoutException(); }
                Thread.Sleep(5);
            }
            return op.GetResults(); // lança a exceção original em caso de erro
        }

        GlobalSystemMediaTransportControlsSession FindSession()
        {
            if (manager == null) manager = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            foreach (var s in manager.GetSessions())
                if (s.SourceAppUserModelId.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0) return s;
            return null;
        }

        State Read()
        {
            var st = new State();
            // Procurar processos e sessões de áudio é caro; o resto é lido a cada volta.
            if (DateTime.UtcNow >= rescan || (window != IntPtr.Zero && !Native.IsWindow(window)))
            {
                pids = new HashSet<int>();
                foreach (var p in Process.GetProcessesByName("Spotify")) { pids.Add(p.Id); p.Dispose(); }
                window = pids.Count > 0 ? Native.SpotifyWindow(pids) : IntPtr.Zero;
                try { audio.Refresh(pids); } catch (COMException) { }
                rescan = DateTime.UtcNow.AddSeconds(pids.Count == 0 || audio.Available ? 3 : 1);
            }
            st.Running = pids.Count > 0;
            if (!st.Running) { lastSong = lastArtist = ""; return st; }
            try
            {
                st.HasVolume = audio.Available;
                if (st.HasVolume) audio.Get(out st.Volume, out st.Muted);
            }
            catch (COMException) { st.HasVolume = false; rescan = DateTime.MinValue; }

            GlobalSystemMediaTransportControlsSession s = null;
            GlobalSystemMediaTransportControlsSessionMediaProperties props = null;
            string why = "sem sessão";
            try
            {
                s = FindSession();
                if (s != null) props = Wait(s.TryGetMediaPropertiesAsync());
            }
            catch (Exception e) { why = e.GetType().Name + " " + e.Message; manager = null; } // ex.: Windows 10 antigo, sem essa API
            if (props == null || string.IsNullOrEmpty(props.Title))
            {
                st.Source = "título da janela (" + why + ")";
                string a, t;
                st.Playing = WindowTitle.Parse(Native.Text(window), out a, out t);
                if (st.Playing) { lastArtist = a; lastSong = t; } // pausado, o título some: mantém a última
                st.Artist = lastArtist; st.Title = lastSong; st.HasMedia = lastSong != "";
                return st;
            }
            st.Source = "integração do Windows";
            st.HasMedia = !string.IsNullOrEmpty(props.Title);
            st.Title = props.Title ?? ""; st.Artist = props.Artist ?? "";
            st.Playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            // A capa costuma chegar depois do título; relê algumas vezes após cada troca.
            var key = st.Title + "\n" + st.Artist;
            if (key != coverKey) { coverKey = key; coverTries = 4; cover = null; }
            if (coverTries > 0)
            {
                coverTries--;
                try { cover = ReadCover(props.Thumbnail) ?? cover; }
                catch (Exception e) { Debug.WriteLine(e); }
            }
            st.Cover = cover;
            return st;
        }

        static byte[] ReadCover(Windows.Storage.Streams.IRandomAccessStreamReference r)
        {
            if (r == null) return null;
            using (var src = Wait(r.OpenReadAsync()))
            using (var reader = new DataReader(src))
            {
                if (src.Size == 0 || src.Size > 20000000) return null;
                var data = new byte[Wait(reader.LoadAsync((uint)src.Size))];
                reader.ReadBytes(data);
                return data;
            }
        }

        public static void OpenSpotify()
        {
            var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Spotify\Spotify.exe");
            try { Process.Start(File.Exists(exe) ? exe : "spotify:"); }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
