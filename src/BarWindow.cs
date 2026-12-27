using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MediaBar
{
    /// Trilha de volume: clique ou arraste.
    class VolumeTrack : FrameworkElement
    {
        public event Action<double> Picked;
        public bool Dragging { get { return IsMouseCaptured; } }
        double val;
        public double Value { get { return val; } set { if (val != value) { val = value; InvalidateVisual(); } } }

        public VolumeTrack()
        {
            Height = 32; Cursor = Cursors.Hand;
            MouseEnter += (s, e) => InvalidateVisual();
            MouseLeave += (s, e) => InvalidateVisual();
            LostMouseCapture += (s, e) => InvalidateVisual();
            MouseLeftButtonDown += (s, e) => { CaptureMouse(); Pick(e); e.Handled = true; };
            MouseMove += (s, e) => { if (Dragging) Pick(e); };
            MouseLeftButtonUp += (s, e) => ReleaseMouseCapture();
        }

        void Pick(MouseEventArgs e)
        {
            Value = Math.Max(0, Math.Min(1, (e.GetPosition(this).X - 6) / (ActualWidth - 12)));
            var h = Picked; if (h != null) h(Value);
        }

        protected override void OnRender(DrawingContext d)
        {
            double y = ActualHeight / 2, w = Math.Max(0, ActualWidth - 12), x = 6 + w * Value;
            d.DrawRectangle(new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)), null, new Rect(0, 0, ActualWidth, ActualHeight));
            d.DrawRoundedRectangle((Brush)FindResource("Line"), null, new Rect(6, y - 2, w, 4), 2, 2);
            d.DrawRoundedRectangle((Brush)FindResource("Accent"), null, new Rect(6, y - 2, x - 6, 4), 2, 2);
            if (IsMouseOver || Dragging) d.DrawEllipse((Brush)FindResource("Fg"), null, new Point(x, y), 6, 6);
        }
    }

    public class BarWindow : Window
    {
        static readonly TaskbarProbe probe = new TaskbarProbe();
        readonly Engine engine; readonly Settings set; readonly IntPtr taskbar;
        readonly Border panel = new Border(), cover = new Border();
        readonly StackPanel text = new StackPanel();
        readonly TextBlock title = new TextBlock(), artist = new TextBlock(), percent = new TextBlock(), note = new TextBlock();
        readonly Button prev, play, next, speaker, mixer;
        public event Action MixerClicked;
        readonly VolumeTrack track = new VolumeTrack();
        readonly StackPanel row = new StackPanel();
        State state = new State();
        byte[] shownCover; DateTime touched = DateTime.MinValue;
        double volume; bool muted; IntPtr handle; int lastX = int.MinValue, lastY; bool lightNow; double fit = -1; int wheel, ticks;

        string place = "";
        public string Diagnose()
        {
            return Native.Describe(taskbar) + place + " texto=" + fit + " largura=" + ActualWidth + " visível=" + IsVisible;
        }

        public IntPtr Taskbar { get { return taskbar; } }

        public BarWindow(Engine engine, Settings set, IntPtr taskbar, ContextMenu menu)
        {
            this.engine = engine; this.set = set; this.taskbar = taskbar;
            Title = "MediaBar"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false;
            SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -10000; Top = 0;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Resources.MergedDictionaries.Add(Theme.LoadStyles());

            prev = Btn("\uE892", "Anterior", () => engine.Send(Command.Previous));
            play = Btn("\uE768", "Tocar", OnPlay);
            next = Btn("\uE893", "Próxima", () => engine.Send(Command.Next));
            speaker = Btn("\uE767", "Silenciar o Spotify", ToggleMute);
            mixer = Btn("\uE9E9", "Volume por aplicativo", () => { var h = MixerClicked; if (h != null) h(); });

            cover.Width = cover.Height = 32; cover.CornerRadius = new CornerRadius(4); cover.Margin = new Thickness(0, 0, 8, 0);
            cover.SetResourceReference(Border.BackgroundProperty, "Hover");
            note.Text = "\uE8D6"; note.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            note.HorizontalAlignment = HorizontalAlignment.Center; note.VerticalAlignment = VerticalAlignment.Center;
            note.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            cover.Child = note;
            text.VerticalAlignment = VerticalAlignment.Center; text.Margin = new Thickness(0, 0, 6, 0);
            text.Background = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128));
            title.FontWeight = FontWeights.SemiBold;
            title.TextTrimming = artist.TextTrimming = TextTrimming.CharacterEllipsis;
            title.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            artist.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            percent.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            text.Children.Add(title); text.Children.Add(artist);
            foreach (FrameworkElement f in new FrameworkElement[] { cover, text })
            {
                f.Cursor = Cursors.Hand;
                f.MouseLeftButtonUp += (s, e) => Engine.OpenSpotify();
            }
            percent.Width = 36; percent.VerticalAlignment = VerticalAlignment.Center; percent.TextAlignment = TextAlignment.Right;
            track.Picked += v => ChangeVolume(v);

            row.Orientation = Orientation.Horizontal;
            foreach (UIElement u in new UIElement[] { cover, text, prev, play, next, speaker, track, percent, mixer }) row.Children.Add(u);
            panel.Child = row; panel.CornerRadius = new CornerRadius(6); panel.Padding = new Thickness(4, 0, 6, 0);
            panel.SetResourceReference(Border.BackgroundProperty, "Panel");
            Content = panel;

            ContextMenu = menu;
            ContextMenuOpening += (s, e) => Native.SetForegroundWindow(handle); // para o menu fechar ao clicar fora
            new WindowInteropHelper(this).Owner = taskbar; // fica sempre logo acima da barra
            SourceInitialized += (s, e) => { handle = new WindowInteropHelper(this).Handle; Native.MakeOverlay(handle); HwndSource.FromHwnd(handle).AddHook(Wheel); };
            SizeChanged += (s, e) => { lastX = int.MinValue; if (IsVisible) Place(); };
            ApplySettings();
            Update(state);
        }

        /// Roda em qualquer ponto da barrinha. Acumula frações, comuns em touchpads.
        IntPtr Wheel(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != 0x020A) return IntPtr.Zero;
            wheel += (short)((long)w >> 16);
            int steps = wheel / 120; wheel -= steps * 120;
            if (steps != 0) ChangeVolume((muted ? 0 : volume) + steps * set.VolumeStep / 100.0);
            handled = true;
            return IntPtr.Zero;
        }

        Button Btn(string glyph, string tip, Action act)
        {
            var b = new Button { Content = glyph, ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.SetResourceReference(StyleProperty, "BarButton");
            b.Click += (s, e) => act();
            return b;
        }

        public Native.RECT Bounds { get { return Native.Rect(handle); } }

        /// Spotify fechado: sobra só o botão do mixer.
        bool Compact { get { return set.HideWhenClosed && !state.Running && set.ShowMixer; } }

        void ApplyVisibility()
        {
            bool full = !Compact;
            cover.Visibility = Vis(full && set.ShowCover);
            prev.Visibility = next.Visibility = Vis(full && set.ShowSkip);
            play.Visibility = speaker.Visibility = Vis(full);
            track.Visibility = Vis(full && set.ShowVolumeSlider);
            percent.Visibility = Vis(full && set.ShowVolumePercent);
            mixer.Visibility = Vis(set.ShowMixer);
            fit = -1;
        }

        static Visibility Vis(bool b) { return b ? Visibility.Visible : Visibility.Collapsed; }

        public void ApplySettings()
        {
            lightNow = Theme.IsLight(set);
            Theme.Apply(Resources, set);
            ApplyVisibility();
            track.Width = set.SliderWidth;
            title.FontSize = percent.FontSize = set.FontSize; artist.FontSize = set.FontSize - 1;
            track.InvalidateVisual();
            lastX = int.MinValue; fit = -1;
            if (IsVisible) Place();
        }

        void OnPlay()
        {
            engine.Send(Command.PlayPause);
            if (state.HasMedia) SetPlayIcon(!state.Playing);
        }
        void SetPlayIcon(bool playing)
        {
            play.Content = playing ? "\uE769" : "\uE768"; play.ToolTip = playing ? "Pausar" : "Tocar";
            System.Windows.Automation.AutomationProperties.SetName(play, (string)play.ToolTip);
        }

        void ChangeVolume(double v)
        {
            if (!state.HasVolume) return;
            volume = Math.Round(Math.Max(0, Math.Min(1, v)), 2);
            touched = DateTime.UtcNow;
            if (muted) { muted = false; engine.SetMute(false); }
            engine.SetVolume(volume);
            ShowVolume();
        }
        void ToggleMute()
        {
            if (!state.HasVolume) return;
            muted = !muted; touched = DateTime.UtcNow;
            engine.SetMute(muted); ShowVolume();
        }
        void ShowVolume()
        {
            if (!track.Dragging) track.Value = muted ? 0 : volume;
            percent.Text = !state.HasVolume ? "–" : muted ? "mudo" : (int)Math.Round(volume * 100) + "%";
            speaker.Content = muted ? "\uE74F" : volume < 0.01 ? "\uE992" : volume < 0.34 ? "\uE993" : volume < 0.67 ? "\uE994" : "\uE995";
            speaker.ToolTip = !state.HasVolume ? "O volume aparece quando o Spotify tocar algo" : muted ? "Reativar o som" : "Silenciar o Spotify";
            speaker.Opacity = track.Opacity = state.HasVolume ? 1 : 0.4;
        }

        public void Update(State s)
        {
            bool opened = s.Running != state.Running;
            state = s;
            if (opened) { ApplyVisibility(); if (IsVisible) Place(); }
            title.Text = s.HasMedia ? s.Title : "Spotify";
            artist.Text = s.HasMedia ? s.Artist : s.Running ? "Nada tocando" : "Clique para abrir";
            text.ToolTip = s.HasMedia ? s.Title + "\n" + s.Artist : null;
            prev.IsEnabled = next.IsEnabled = s.HasMedia;
            SetPlayIcon(s.Playing);
            // Logo após um ajuste, o valor lido ainda pode ser o antigo.
            if (!track.Dragging && (DateTime.UtcNow - touched).TotalMilliseconds > 900) { volume = s.Volume; muted = s.Muted; }
            ShowVolume();
            if (!ReferenceEquals(shownCover, s.Cover)) { shownCover = s.Cover; ShowCover(s.Cover); }
        }

        void ShowCover(byte[] data)
        {
            if (data != null)
            {
                try
                {
                    var img = new BitmapImage();
                    img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.DecodePixelWidth = 96;
                    img.StreamSource = new MemoryStream(data); img.EndInit(); img.Freeze();
                    var b = new ImageBrush(img); b.Stretch = Stretch.UniformToFill;
                    cover.Background = b; note.Visibility = Visibility.Hidden;
                    return;
                }
                catch (NotSupportedException) { }
                catch (FileFormatException) { }
            }
            cover.SetResourceReference(Border.BackgroundProperty, "Hover"); note.Visibility = Visibility.Visible;
        }

        /// Chamado periodicamente: decide se aparece e acompanha a barra.
        public void Tick()
        {
            bool hide = (set.HideWhenClosed && !state.Running && !set.ShowMixer) || (set.HideFullscreen && Native.FullscreenOver(taskbar));
            if (hide) { if (IsVisible) Hide(); return; }
            if (!IsVisible) { lastX = int.MinValue; Show(); }
            if (++ticks % 8 == 0 && Theme.IsLight(set) != lightNow) ApplySettings();
            Place();
        }

        void Place()
        {
            if (handle == IntPtr.Zero) return;
            double scale = Math.Max(96, Native.GetDpiForWindow(taskbar)) / 96.0;
            var bar = Native.Rect(taskbar);
            int il, ir, tl, gap = (int)(8 * scale), off = (int)(set.Offset * scale);
            var m = probe.For(taskbar);
            Placement.Slot slot;
            if (Native.ClassicTaskbar)
                slot = Placement.FindClassic(set.Side, bar.Left, m != null ? m.IconsRight : -1, m != null ? m.TrayLeft : Native.ClassicEnd(taskbar), gap, off);
            else
            {
            if (m != null) { il = m.IconsLeft; ir = m.IconsRight; tl = m.TrayLeft; }
            else Native.TaskbarLayout(taskbar, scale, out il, out ir, out tl);
            slot = Placement.Find(set.Side, bar.Left, il, ir, tl, gap, off);
            }
            place = "medida=" + (m == null ? "nenhuma" : m.IconsLeft + "-" + m.IconsRight + " bandeja " + m.TrayLeft) + " espaço=" + slot.Start + "-" + slot.End;

            panel.Height = Math.Max(24, Math.Min(40, (bar.Bottom - bar.Top) / scale - 4));
            double f = 0;
            if (set.ShowText && !Compact)
            {
                double others = panel.Padding.Left + panel.Padding.Right + text.Margin.Right;
                foreach (FrameworkElement e in row.Children)
                    if (e != text && e.Visibility == Visibility.Visible) others += e.Width + e.Margin.Left + e.Margin.Right;
                f = Placement.FitText(set.TextWidth, others, (slot.End - slot.Start) / scale);
            }
            if (f != fit) { fit = f; text.Visibility = Vis(f > 0); if (f > 0) text.Width = f; UpdateLayout(); }

            int w = (int)Math.Ceiling(ActualWidth * scale), h = (int)Math.Ceiling(ActualHeight * scale);
            int x = Placement.Left(slot, w), y = bar.Top + (bar.Bottom - bar.Top - h) / 2;
            if (x == lastX && y == lastY) return;
            lastX = x; lastY = y;
            Native.SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); // sem tamanho, ordem ou foco
        }
    }
}
