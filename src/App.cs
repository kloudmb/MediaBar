using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: AssemblyTitle("MediaBar")]
[assembly: AssemblyProduct("MediaBar")]
[assembly: AssemblyDescription("Controle para Spotify e volume por aplicativo na barra de tarefas do Windows")]
[assembly: AssemblyCompany("kloudmb")]
[assembly: AssemblyCopyright("© 2026 kloudmb. Licença MIT.")]
[assembly: AssemblyVersion("1.3.0.0")]

namespace MediaBar
{
    static class Startup
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "MediaBar";
        static string Cmd { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\" --startup"; } }

        public static bool Enabled
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k != null && k.GetValue(Name) != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Key))
                    if (value) k.SetValue(Name, Cmd); else k.DeleteValue(Name, false);
            }
        }
        /// Se o exe mudou de pasta, corrige o caminho.
        public static void Repair()
        {
            bool had = false;
            using (var k = Registry.CurrentUser.OpenSubKey(Key, true))
                foreach (var old in new[] { "SpotifyBar" }) // nomes de versões anteriores
                    if (k != null && k.GetValue(old) != null) { had = true; k.DeleteValue(old, false); }
            if (had || Enabled) Enabled = true;
        }
    }

    class App : Application
    {
        readonly Settings set = Settings.Load();
        readonly Engine engine = new Engine();
        readonly Mixer mixer = new Mixer(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "apps-conhecidos.txt"));
        bool limiting;
        MixerWindow panel; DateTime panelClosed;
        BarWindow bar; SettingsWindow prefs; State last = new State();
        DispatcherTimer save;

        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "MediaBar.ShowSettings", out first))
            {
                if (!first) { show.Set(); return; } // já aberto: só mostra a personalização
                bool openPrefs = !File.Exists(Settings.FilePath) || Array.IndexOf(args, "--startup") < 0;
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Startup += (s, e) => app.Begin(show, openPrefs);
                app.Run();
            }
        }

        void Begin(EventWaitHandle show, bool openPrefs)
        {
            MediaBar.Startup.Repair();
            save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            save.Tick += (s, e) => { save.Stop(); set.Save(); };
            engine.Changed += s => Dispatcher.BeginInvoke((Action)(() => { last = s; if (bar != null) bar.Update(s); }));
            engine.Start();
            mixer.Changed += apps => Dispatcher.BeginInvoke((Action)(() => { if (panel != null) panel.Update(apps); }));
            limiting = set.LimitNewApps;
            mixer.SetLimit(limiting, set.NewAppVolume, false);
            mixer.Start();
            ThreadPool.RegisterWaitForSingleObject(show, (o, t) => Dispatcher.BeginInvoke((Action)OpenSettings), null, -1, false);
            var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            tick.Tick += (s, e) => Tick();
            tick.Start();
            if (openPrefs) OpenSettings();
        }

        void Tick()
        {
            var bars = Native.Taskbars();
            if (bars.Count == 0) return; // Explorer reiniciando
            var target = bars[Math.Min(set.Monitor, bars.Count - 1)];
            if (bar != null && bar.Taskbar != target) { var old = bar; bar = null; old.Close(); }
            if (bar == null)
            {
                var b = new BarWindow(engine, set, target, Menu());
                b.MixerClicked += ToggleMixer;
                b.Closed += (s, e) => { if (bar == b) bar = null; };
                bar = b; b.Update(last);
            }
            bar.Tick();
        }

        ContextMenu Menu()
        {
            var m = new ContextMenu();
            Add(m, "Volume por aplicativo", () => { if (panel == null) ToggleMixer(); });
            var start = new MenuItem { Header = "Iniciar com o Windows", IsCheckable = true };
            start.Click += (s, e) => MediaBar.Startup.Enabled = start.IsChecked;
            m.Opened += (s, e) => start.IsChecked = MediaBar.Startup.Enabled;
            Add(m, "Personalizar…", OpenSettings);
            Add(m, "Abrir o Spotify", Engine.OpenSpotify);
            Add(m, "Salvar diagnóstico", SaveDiagnostic);
            m.Items.Add(start);
            m.Items.Add(new Separator());
            Add(m, "Sair", () => { set.Save(); Shutdown(); });
            return m;
        }
        public static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }

        void SaveDiagnostic()
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diagnostico.txt");
            var t = "MediaBar " + Version + "  Windows " + Environment.OSVersion.Version + "\r\n" +
                "spotify=" + last.Running + " musica=" + last.HasMedia + " tocando=" + last.Playing + " volume=" + last.HasVolume +
                " capa=" + (last.Cover != null) + "\r\nfonte=" + last.Source + "\r\n" + (bar != null ? bar.Diagnose() : "sem barra") +
                "\r\n\r\n" + string.Join("\r\n", set.Serialize());
            try { File.WriteAllText(path, t); System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); }
            catch (Exception e) { MessageBox.Show("Não foi possível salvar: " + e.Message); }
        }
        static void Add(ContextMenu m, string h, Action a) { var i = new MenuItem { Header = h }; i.Click += (s, e) => a(); m.Items.Add(i); }

        void ToggleMixer()
        {
            if (panel != null) { panel.Finish(); return; }
            // O clique no botão já tirou o foco do painel e o fechou: não reabre.
            if (bar == null || (DateTime.UtcNow - panelClosed).TotalMilliseconds < 300) return;
            var b = bar;
            var p = new MixerWindow(mixer, set, () => b.Bounds);
            p.Closed += (s, e) => { if (panel == p) panel = null; panelClosed = DateTime.UtcNow; };
            panel = p; p.Show(); p.Activate();
        }

        void SettingsChanged()
        {
            if (bar != null) bar.ApplySettings();
            mixer.SetLimit(set.LimitNewApps, set.NewAppVolume, set.LimitNewApps && !limiting);
            limiting = set.LimitNewApps;
            save.Stop(); save.Start();
        }

        void OpenSettings()
        {
            if (prefs == null)
            {
                prefs = new SettingsWindow(set, SettingsChanged);
                prefs.Closed += (s, e) => { prefs = null; set.Save(); };
                prefs.Show();
            }
            prefs.Activate();
        }
    }
}
