using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace MediaBar
{
    /// Painel com o volume de cada aplicativo, logo acima da barrinha. Fecha ao clicar fora.
    public class MixerWindow : Window
    {
        class Row
        {
            public DockPanel Root; public Slider Slider; public TextBlock Percent, Note; public Button Mute;
            public bool Muted, Updating; public DateTime Touched;
        }

        readonly Mixer mixer; readonly Settings set; readonly Func<Native.RECT> anchor;
        readonly StackPanel list = new StackPanel();
        readonly TextBlock empty = new TextBlock { Text = "Nenhum aplicativo com som aberto.", Margin = new Thickness(0, 6, 0, 6) };
        readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
        bool closing;

        public MixerWindow(Mixer mixer, Settings set, Func<Native.RECT> anchor)
        {
            this.mixer = mixer; this.set = set; this.anchor = anchor;
            Title = "MediaBar: volume por aplicativo"; Width = 380; SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -10000; Top = 0;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13;
            Resources.MergedDictionaries.Add(Theme.LoadStyles());
            Theme.Apply(Resources, set);
            SetResourceReference(ForegroundProperty, "Fg");
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Dim");

            var body = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
            body.Children.Add(new TextBlock { Text = "Volume por aplicativo", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            body.Children.Add(empty);
            body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var frame = new Border { Child = body, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
            frame.SetResourceReference(Border.BackgroundProperty, "Bg"); frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            Content = frame;

            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Finish(); };
            Deactivated += (s, e) => Finish();
            SizeChanged += (s, e) => Place();
            Loaded += (s, e) => { Place(); mixer.Watch(true); };
            Closing += (s, e) => closing = true;
            Closed += (s, e) => mixer.Watch(false);
        }

        public void Finish() { if (!closing) Close(); }

        void Place()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            var a = anchor(); var m = Native.MonitorRect(a);
            // Primeiro leva a janela ao monitor certo, para a escala dele valer; depois mede.
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            int w = (int)(ActualWidth * scale), hh = (int)(ActualHeight * scale), gap = (int)(8 * scale);
            int x = Math.Max(m.Left + gap, Math.Min(a.Left, m.Right - w - gap));
            int y = a.Top - hh - gap; if (y < m.Top) y = a.Bottom + gap; // barra no topo da tela
            Native.SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
        }

        protected override void OnDpiChanged(DpiScale o, DpiScale n) { base.OnDpiChanged(o, n); Dispatcher.BeginInvoke((Action)Place); }

        public void Update(List<MixerApp> apps)
        {
            if (closing) return;
            var seen = new HashSet<string>();
            foreach (var a in apps)
            {
                seen.Add(a.Key);
                Row r;
                if (!rows.TryGetValue(a.Key, out r)) { r = Create(a); rows[a.Key] = r; list.Children.Add(r.Root); }
                r.Note.Visibility = a.Limited ? Visibility.Visible : Visibility.Collapsed;
                // Não briga com quem está ajustando agora.
                if (r.Slider.IsMouseCaptureWithin || (DateTime.UtcNow - r.Touched).TotalMilliseconds < 900) continue;
                r.Updating = true; r.Slider.Value = Math.Round(a.Volume * 100); r.Updating = false;
                r.Muted = a.Muted; Show(r);
            }
            foreach (var k in new List<string>(rows.Keys))
                if (!seen.Contains(k)) { list.Children.Remove(rows[k].Root); rows.Remove(k); }
            empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        Row Create(MixerApp a)
        {
            var r = new Row { Root = new DockPanel { Height = 42, Background = Brushes.Transparent } };
            FrameworkElement icon;
            if (a.Icon != null) { icon = new Image { Source = a.Icon, Height = 20 }; RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality); }
            else icon = new TextBlock { Text = "\uE7F5", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 18, VerticalAlignment = VerticalAlignment.Center };
            icon.Width = 20; icon.Margin = new Thickness(0, 0, 10, 0);
            r.Mute = new Button(); r.Mute.SetResourceReference(StyleProperty, "BarButton"); r.Mute.Focusable = true;
            r.Mute.SetResourceReference(FocusVisualStyleProperty, "Focus");
            r.Percent = new TextBlock { Width = 42, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            r.Slider = new Slider { Minimum = 0, Maximum = 100, Width = 120, SmallChange = set.VolumeStep, LargeChange = 10, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            r.Slider.SetResourceReference(StyleProperty, "Range");
            AutomationProperties.SetName(r.Slider, "Volume de " + a.Name);
            var name = new TextBlock { Text = a.Name, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = a.Name };
            r.Note = new TextBlock { Text = "novo, reduzido", FontSize = 11, Visibility = Visibility.Collapsed };
            r.Note.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            names.Children.Add(name); names.Children.Add(r.Note);

            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(r.Mute, Dock.Right); DockPanel.SetDock(r.Percent, Dock.Right); DockPanel.SetDock(r.Slider, Dock.Right);
            foreach (UIElement u in new UIElement[] { icon, r.Mute, r.Percent, r.Slider, names }) r.Root.Children.Add(u);

            r.Slider.ValueChanged += (s, e) =>
            {
                if (r.Updating) return;
                r.Touched = DateTime.UtcNow;
                if (r.Muted) { r.Muted = false; mixer.SetMute(a.Key, false); }
                mixer.SetVolume(a.Key, r.Slider.Value / 100); Show(r);
            };
            r.Mute.Click += (s, e) => { r.Touched = DateTime.UtcNow; r.Muted = !r.Muted; mixer.SetMute(a.Key, r.Muted); Show(r); };
            r.Root.PreviewMouseWheel += (s, e) => { r.Slider.Value += Math.Sign(e.Delta) * set.VolumeStep; e.Handled = true; };
            return r;
        }

        static void Show(Row r)
        {
            r.Percent.Text = r.Muted ? "mudo" : (int)r.Slider.Value + "%";
            r.Slider.Opacity = r.Muted ? 0.4 : 1;
            r.Mute.Content = r.Muted ? "\uE74F" : "\uE767";
            var tip = r.Muted ? "Reativar o som" : "Silenciar";
            r.Mute.ToolTip = tip; AutomationProperties.SetName(r.Mute, tip);
        }
    }
}
