using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace MediaBar
{
    /// Preferências, gravadas como "nome=valor". Valores inválidos voltam ao padrão ou ao limite.
    public class Settings
    {
        public string Side = "left";        // left | right
        public int Offset = 0;              // px extras a partir da borda
        public int Monitor = 0;             // 0 = principal
        public bool ShowCover = true;
        public bool ShowText = true;
        public bool ShowSkip = true;
        public bool ShowVolumeSlider = true;
        public bool ShowVolumePercent = true;
        public int TextWidth = 130;
        public int SliderWidth = 80;
        public int FontSize = 12;
        public string Theme = "auto";       // auto | light | dark
        public string Accent = "#1ED760";   // #RRGGBB | windows
        public int Background = 0;          // opacidade do fundo, 0-100
        public int VolumeStep = 5;
        public bool ShowMixer = true;
        public bool LimitNewApps = false;
        public int NewAppVolume = 30;       // %
        public bool HideWhenClosed = true;
        public bool HideFullscreen = true;

        public void Normalize()
        {
            if (Side != "right") Side = "left";
            if (Theme != "light" && Theme != "dark") Theme = "auto";
            Offset = Clamp(Offset, 0, 600);
            Monitor = Clamp(Monitor, 0, 15);
            TextWidth = Clamp(TextWidth, 60, 320);
            SliderWidth = Clamp(SliderWidth, 40, 220);
            FontSize = Clamp(FontSize, 10, 15);
            Background = Clamp(Background, 0, 100);
            VolumeStep = Clamp(VolumeStep, 1, 20);
            NewAppVolume = Clamp(NewAppVolume, 5, 100);
            if (Accent != "windows" && !IsHex(Accent)) Accent = "#1ED760";
        }

        public static bool IsHex(string s)
        {
            int n;
            return s != null && s.Length == 7 && s[0] == '#' && char.IsLetterOrDigit(s[1]) &&
                int.TryParse(s.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n);
        }

        static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }

        public static Settings Parse(IEnumerable<string> lines)
        {
            var s = new Settings();
            foreach (var line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq < 1) continue;
                var f = typeof(Settings).GetField(line.Substring(0, eq).Trim());
                if (f == null) continue;
                var raw = line.Substring(eq + 1).Trim();
                int i; bool b;
                if (f.FieldType == typeof(string)) f.SetValue(s, raw);
                else if (f.FieldType == typeof(int) && int.TryParse(raw, out i)) f.SetValue(s, i);
                else if (f.FieldType == typeof(bool) && bool.TryParse(raw, out b)) f.SetValue(s, b);
            }
            s.Normalize();
            return s;
        }

        public string[] Serialize()
        {
            var o = new List<string>();
            foreach (var f in typeof(Settings).GetFields(BindingFlags.Public | BindingFlags.Instance))
                o.Add(f.Name + "=" + Convert.ToString(f.GetValue(this), CultureInfo.InvariantCulture));
            return o.ToArray();
        }

        public static string FilePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini"); }
        }

        public static Settings Load()
        {
            try { return Parse(File.ReadAllLines(FilePath)); }
            catch (IOException) { return new Settings(); }
            catch (UnauthorizedAccessException) { return new Settings(); }
        }

        public void Save()
        {
            try { File.WriteAllLines(FilePath, Serialize()); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// Identifica apps pelo identificador da sessão de áudio:
    /// {dispositivo}|\Device\HarddiskVolume3\Jogos\X\jogo.exe%b{guid}
    public static class AppIdentity
    {
        public static string PathFrom(string sessionId)
        {
            if (sessionId == null) return "";
            int a = sessionId.IndexOf('|'), b = sessionId.LastIndexOf("%b", StringComparison.Ordinal);
            if (a < 0 || b <= a + 1) return "";
            var p = sessionId.Substring(a + 1, b - a - 1);
            return p.IndexOf('\\') >= 0 ? p : "";
        }

        /// Ignora números de versão no caminho: uma atualização não vira "app novo".
        public static string Key(string path) { return Regex.Replace(path.ToLowerInvariant(), @"\d+(\.\d+)+", "#"); }

        /// O Spotify já tem controle próprio na barrinha.
        public static bool Exempt(string key) { return key.EndsWith("\\spotify.exe"); }

        public static string Name(string description, string path)
        {
            var exe = Regex.Replace(Path.GetFileNameWithoutExtension(path), "-(Win64|WinGDK)-Shipping$", "", RegexOptions.IgnoreCase);
            description = (description ?? "").Trim();
            // Descrições genéricas de motores de jogo dizem menos que o nome do arquivo.
            if (description == "" || description == "BootstrapPackagedGame" || description == "UnrealGame" || description == "UE4Game") return exe;
            return description;
        }
    }

    /// Lê a música do título da janela do Spotify ("Artista - Música" enquanto toca).
    public static class WindowTitle
    {
        public static bool Parse(string t, out string artist, out string song)
        {
            artist = song = "";
            if (string.IsNullOrEmpty(t)) return false;
            int i = t.IndexOf(" - ", StringComparison.Ordinal);
            if (i <= 0 || i + 3 >= t.Length) return false;
            artist = t.Substring(0, i); song = t.Substring(i + 3);
            return true;
        }
    }

    /// Onde a barrinha cabe. Tudo em pixels físicos.
    public static class Placement
    {
        public struct Slot { public int Start; public int End; public bool AlignRight; }

        /// iconsLeft/iconsRight: extensão do Iniciar + apps. trayLeft: início da bandeja.
        public static Slot Find(string side, int barLeft, int iconsLeft, int iconsRight, int trayLeft, int margin, int offset)
        {
            var s = new Slot();
            // Com ícones alinhados à esquerda, "esquerda" passa a ser logo depois deles.
            bool centered = iconsLeft - barLeft > 150;
            if (side == "right") { s.Start = iconsRight + margin; s.End = trayLeft - margin - offset; s.AlignRight = true; }
            else if (centered) { s.Start = barLeft + margin + offset; s.End = iconsLeft - margin; }
            else { s.Start = iconsRight + margin + offset; s.End = trayLeft - margin; }
            return s;
        }

        /// Windows 10: os ícones começam na esquerda e a área livre fica entre o último e a bandeja.
        /// Sem medida dos ícones (iconsRight < 0), encosta na bandeja, onde costuma haver espaço.
        public static Slot FindClassic(string side, int barLeft, int iconsRight, int trayLeft, int margin, int offset)
        {
            if (iconsRight < 0) { side = "right"; iconsRight = barLeft; }
            var s = new Slot { Start = iconsRight + margin, End = trayLeft - margin };
            if (side == "right") { s.AlignRight = true; s.End -= offset; }
            else s.Start += offset;
            return s;
        }

        /// Posição final. Se não couber, avança sobre os ícones, nunca sobre a bandeja e o relógio.
        public static int Left(Slot s, int width) { return s.AlignRight ? s.End - width : Math.Min(s.Start, s.End - width); }

        /// Largura do texto que faz tudo caber; 0 = esconder o texto.
        public static double FitText(double wanted, double fixedWidth, double available)
        {
            double t = Math.Min(wanted, available - fixedWidth);
            return t < 40 ? 0 : t;
        }
    }
}
