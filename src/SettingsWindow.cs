using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MediaBar
{
    public class SettingsWindow : Window
    {
        readonly Settings set; readonly Action changed; StackPanel list;
        int groups; bool building;

        public SettingsWindow(Settings set, Action changed)
        {
            this.set = set; this.changed = changed;
            Title = "MediaBar: personalizar"; Width = 500; Height = Math.Min(760, SystemParameters.WorkArea.Height - 40);
            MinWidth = 460; MinHeight = 320; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13; UseLayoutRounding = true;
            Resources.MergedDictionaries.Add(Theme.LoadStyles());
            SetResourceReference(BackgroundProperty, "Bg"); SetResourceReference(ForegroundProperty, "Fg");
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Build();
        }

        void Changed() { if (building) return; set.Normalize(); Theme.Apply(Resources, set); changed(); }

        void Build()
        {
            building = true;
            Theme.Apply(Resources, set);
            list = new StackPanel { Margin = new Thickness(24, 8, 24, 24) };

            Head("Posição");
            Choice("Lado da barra", set.Side, v => set.Side = v, "left", "Esquerda", "right", "Direita");
            Range("Afastar da borda", 0, 600, 1, " px", set.Offset, v => set.Offset = v);
            int n = Native.Taskbars().Count;
            if (n > 1)
            {
                var o = new string[n * 2];
                for (int i = 0; i < n; i++) { o[i * 2] = i.ToString(); o[i * 2 + 1] = i == 0 ? "Principal" : "Monitor " + (i + 1); }
                Choice("Monitor", Math.Min(set.Monitor, n - 1).ToString(), v => set.Monitor = int.Parse(v), o);
            }

            Head("O que mostrar");
            Toggle("Capa do álbum", set.ShowCover, v => set.ShowCover = v);
            Toggle("Música e artista", set.ShowText, v => set.ShowText = v);
            Toggle("Anterior e próxima", set.ShowSkip, v => set.ShowSkip = v);
            Toggle("Controle de volume", set.ShowVolumeSlider, v => set.ShowVolumeSlider = v);
            Toggle("Porcentagem do volume", set.ShowVolumePercent, v => set.ShowVolumePercent = v);

            Head("Volume dos aplicativos");
            Toggle("Botão do mixer na barra", set.ShowMixer, v => set.ShowMixer = v);
            Toggle("Baixar o volume de apps novos", set.LimitNewApps, v => set.LimitNewApps = v);
            Range("Volume inicial dos apps novos", 5, 100, 5, "%", set.NewAppVolume, v => set.NewAppVolume = v);
            var hint = new TextBlock { Text = "Vale só na primeira vez que um app toca som, útil para jogos que começam a 100%. Depois, fica o volume que você escolher.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            list.Children.Add(hint);

            Head("Aparência");
            Choice("Tema", set.Theme, v => set.Theme = v, "auto", "Do Windows", "light", "Claro", "dark", "Escuro");
            Accent();
            Range("Fundo", 0, 100, 5, "%", set.Background, v => set.Background = v);
            Range("Largura do texto", 60, 320, 5, " px", set.TextWidth, v => set.TextWidth = v);
            Range("Largura do volume", 40, 220, 5, " px", set.SliderWidth, v => set.SliderWidth = v);
            Range("Tamanho da letra", 10, 15, 1, "", set.FontSize, v => set.FontSize = v);

            Head("Comportamento");
            Range("Roda do mouse muda", 1, 20, 1, "%", set.VolumeStep, v => set.VolumeStep = v);
            Toggle("Esconder com o Spotify fechado", set.HideWhenClosed, v => set.HideWhenClosed = v);
            Toggle("Esconder em tela cheia", set.HideFullscreen, v => set.HideFullscreen = v);
            Toggle("Iniciar com o Windows", Startup.Enabled, v => Startup.Enabled = v);

            var reset = new Button { Content = "Restaurar padrões", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 22, 0, 0) };
            reset.SetResourceReference(StyleProperty, "PlainButton");
            reset.Click += (s, e) =>
            {
                var d = new Settings();
                foreach (var f in typeof(Settings).GetFields()) if (!f.IsStatic) f.SetValue(set, f.GetValue(d));
                Build(); Changed();
            };
            list.Children.Add(reset);
            Head("Sobre");
            var about = new TextBlock { Text = "MediaBar " + App.Version + ", criado por kloudmb.\nCódigo aberto, licença MIT. Não é afiliado ao Spotify.", TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            about.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            list.Children.Add(about);
            Content = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            building = false;
        }

        void Head(string t)
        {
            list.Children.Add(new TextBlock { Text = t, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 6) });
        }

        void Row(string label, FrameworkElement control)
        {
            var g = new DockPanel { MinHeight = 38, LastChildFill = true };
            control.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(control, label);
            DockPanel.SetDock(control, Dock.Right);
            g.Children.Add(control);
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            list.Children.Add(g);
        }

        void Toggle(string label, bool val, Action<bool> on)
        {
            var c = new CheckBox { IsChecked = val };
            c.SetResourceReference(StyleProperty, "Toggle");
            c.Click += (s, e) => { on(c.IsChecked == true); Changed(); };
            Row(label, c);
        }

        void Range(string label, int min, int max, int step, string unit, int val, Action<int> on)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            var s = new Slider { Minimum = min, Maximum = max, Value = val, Width = 190, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step };
            var t = new TextBlock { Text = val + unit, Width = 56, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            s.SetResourceReference(StyleProperty, "Range");
            System.Windows.Automation.AutomationProperties.SetName(s, label);
            s.ValueChanged += (o, e) => { int v = (int)Math.Round(s.Value); t.Text = v + unit; on(v); Changed(); };
            p.Children.Add(s); p.Children.Add(t);
            Row(label, p);
        }

        void Choice(string label, string val, Action<string> on, params string[] opts)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            var group = "g" + groups++;
            for (int i = 0; i < opts.Length; i += 2)
            {
                var v = opts[i];
                var r = new RadioButton { Content = opts[i + 1], GroupName = group, IsChecked = v == val, Margin = new Thickness(2, 0, 0, 0) };
                r.SetResourceReference(StyleProperty, "Segment");
                r.Checked += (s, e) => { on(v); Changed(); };
                p.Children.Add(r);
            }
            Row(label, p);
        }

        void Accent()
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            var hex = new TextBox { Width = 72, Padding = new Thickness(4, 3, 4, 3), MaxLength = 7, Text = set.Accent == "windows" ? "" : set.Accent, ToolTip = "Outra cor, como #FF8800" };
            hex.SetResourceReference(ForegroundProperty, "Fg"); hex.SetResourceReference(BackgroundProperty, "Hover");
            hex.SetResourceReference(BorderBrushProperty, "Line"); hex.SetResourceReference(TextBox.CaretBrushProperty, "Fg");
            System.Windows.Automation.AutomationProperties.SetName(hex, "Código da cor");
            var group = "g" + groups++;
            bool picking = false;
            var names = new[] { "windows", "Cor do Windows", "#1ED760", "Verde", "#4CC2FF", "Azul", "#B18CFF", "Roxo", "#FF6FAE", "Rosa", "#FF9F43", "Laranja" };
            for (int i = 0; i < names.Length; i += 2)
            {
                var v = names[i];
                var r = new RadioButton { GroupName = group, IsChecked = v == set.Accent, ToolTip = names[i + 1], Background = new SolidColorBrush(Theme.AccentColor(new Settings { Accent = v })) };
                System.Windows.Automation.AutomationProperties.SetName(r, names[i + 1]);
                r.SetResourceReference(StyleProperty, "Swatch");
                r.Checked += (s, e) => { picking = true; set.Accent = v; hex.Text = v == "windows" ? "" : v; picking = false; Changed(); };
                p.Children.Add(r);
            }
            hex.TextChanged += (s, e) =>
            {
                if (picking || !Settings.IsHex(hex.Text)) return;
                foreach (var c in p.Children) { var r = c as RadioButton; if (r != null) r.IsChecked = false; }
                set.Accent = hex.Text; Changed();
            };
            p.Children.Add(hex);
            Row("Cor de destaque", p);
        }
    }
}
