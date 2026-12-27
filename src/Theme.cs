using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace MediaBar
{
    public static class Theme
    {
        const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        public static ResourceDictionary LoadStyles()
        {
            using (var s = typeof(Theme).Assembly.GetManifestResourceStream("Styles.xaml"))
                return (ResourceDictionary)XamlReader.Load(s);
        }

        public static bool IsLight(Settings s)
        {
            if (s.Theme != "auto") return s.Theme == "light";
            var v = Registry.GetValue(Personalize, "SystemUsesLightTheme", 0);
            return v is int && (int)v == 1;
        }

        public static Color AccentColor(Settings s)
        {
            if (s.Accent == "windows")
            {
                var c = SystemParameters.WindowGlassColor;
                return Color.FromRgb(c.R, c.G, c.B);
            }
            return (Color)ColorConverter.ConvertFromString(s.Accent);
        }

        static Brush B(byte a, byte v) { return B(Color.FromArgb(a, v, v, v)); }
        static Brush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static void Apply(ResourceDictionary r, Settings s)
        {
            bool light = IsLight(s);
            byte ink = light ? (byte)0x1A : (byte)0xFF;
            var ac = AccentColor(s);
            r["Fg"] = B(255, ink);
            r["Dim"] = B(light ? (byte)165 : (byte)185, ink);
            r["Line"] = B(light ? (byte)60 : (byte)70, ink);
            r["Hover"] = B(light ? (byte)22 : (byte)28, ink);
            r["Bg"] = light ? B(Color.FromRgb(0xF6, 0xF6, 0xF6)) : B(Color.FromRgb(0x20, 0x20, 0x20));
            r["Accent"] = B(ac);
            double lum = 0.299 * ac.R + 0.587 * ac.G + 0.114 * ac.B;
            r["OnAccent"] = lum > 140 ? Brushes.Black : Brushes.White;
            byte p = light ? (byte)0xFF : (byte)0x2C;
            // Alfa mínimo de 1: mantém a barrinha clicável mesmo "sem fundo".
            byte a = (byte)System.Math.Max(1, s.Background * 255 / 100);
            r["Panel"] = B(Color.FromArgb(a, p, p, p));
        }
    }
}
