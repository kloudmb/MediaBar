using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace MediaBar
{
    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int Size; public RECT Monitor, Work; public int Flags; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        public static string Text(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }

        /// Janela principal do Spotify, mesmo minimizada ou escondida na bandeja.
        public static IntPtr SpotifyWindow(ICollection<int> pids)
        {
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "Chrome_WidgetWin_1", null)) != IntPtr.Zero)
            {
                int pid; GetWindowThreadProcessId(h, out pid);
                if (pids.Contains(pid) && Text(h) != "") return h;
            }
            return IntPtr.Zero;
        }

        /// WM_APPCOMMAND: 11 próxima, 12 anterior, 14 tocar/pausar. Vai só para esta janela.
        public static void AppCommand(IntPtr h, int cmd) { PostMessage(h, 0x0319, h, (IntPtr)(cmd << 16)); }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int QueryDosDevice(string dev, StringBuilder target, int n);

        /// \Device\HarddiskVolume3\x -> C:\x
        public static string DosPath(string p)
        {
            foreach (var d in Environment.GetLogicalDrives())
            {
                var t = new StringBuilder(512); var letter = d.TrimEnd('\\');
                if (QueryDosDevice(letter, t, 512) > 0 && p.StartsWith(t + "\\", StringComparison.OrdinalIgnoreCase)) return letter + p.Substring(t.Length);
            }
            return p;
        }

        /// Barras de tarefas; a do monitor principal vem primeiro, as outras da esquerda para a direita.
        public static List<IntPtr> Taskbars()
        {
            var second = new List<IntPtr>();
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) second.Add(h);
            second.Sort((a, b) => Rect(a).Left.CompareTo(Rect(b).Left));
            var main = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            if (main != IntPtr.Zero) second.Insert(0, main);
            return second;
        }

        [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref RECT r, uint flags);
        public static RECT MonitorRect(RECT r)
        {
            var mi = new MONITORINFO(); mi.Size = Marshal.SizeOf(typeof(MONITORINFO));
            GetMonitorInfo(MonitorFromRect(ref r, 2), ref mi);
            return mi.Monitor;
        }

        public static RECT Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return r; }

        /// Extensão dos ícones (Iniciar + apps) e início da bandeja nesta barra.
        public static void TaskbarLayout(IntPtr bar, double scale, out int iconsLeft, out int iconsRight, out int trayLeft)
        {
            var b = Rect(bar);
            var start = FindWindowEx(bar, IntPtr.Zero, "Start", null);
            iconsLeft = start != IntPtr.Zero ? Rect(start).Left : (b.Left + b.Right) / 2;
            iconsRight = start != IntPtr.Zero ? Rect(start).Right : iconsLeft;
            var host = FindWindowEx(bar, IntPtr.Zero, "ReBarWindow32", null);
            if (host == IntPtr.Zero) host = FindWindowEx(bar, IntPtr.Zero, "WorkerW", null);
            if (host != IntPtr.Zero) iconsRight = Math.Max(iconsRight, Rect(host).Right);
            var tray = FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
            // As barras secundárias não expõem o relógio; reserva espaço para ele.
            trayLeft = tray != IntPtr.Zero ? Rect(tray).Left : b.Right - (int)(130 * scale);
        }

        /// Windows 10 (barra clássica). O manifesto garante a versão real aqui.
        public static readonly bool ClassicTaskbar = Environment.OSVersion.Version.Build < 22000;

        /// Fim da área de apps na barra clássica: antes da bandeja e do painel de notícias.
        public static int ClassicEnd(IntPtr bar)
        {
            int end = Rect(bar).Right;
            foreach (var c in new[] { "TrayNotifyWnd", "ClockButton" })
            {
                var h = FindWindowEx(bar, IntPtr.Zero, c, null);
                if (h != IntPtr.Zero && Rect(h).Right > Rect(h).Left) end = Math.Min(end, Rect(h).Left);
            }
            foreach (var c in new[] { "ReBarWindow32", "WorkerW" })
            {
                var h = FindWindowEx(bar, IntPtr.Zero, c, null);
                if (h != IntPtr.Zero && Rect(h).Right - Rect(h).Left > 50) end = Math.Min(end, Rect(h).Right);
            }
            return end;
        }

        /// Para o diagnóstico: janelas filhas diretas da barra.
        public static string Describe(IntPtr bar)
        {
            var o = new StringBuilder();
            IntPtr h = IntPtr.Zero;
            var b = Rect(bar); o.AppendLine("barra " + b.Left + "," + b.Top + "," + b.Right + "," + b.Bottom + " dpi " + GetDpiForWindow(bar));
            while ((h = FindWindowEx(bar, h, null, null)) != IntPtr.Zero)
            {
                var c = new StringBuilder(128); GetClassName(h, c, 128); var r = Rect(h);
                o.AppendLine("  " + c + " " + r.Left + "-" + r.Right);
            }
            return o.ToString();
        }

        public static void MakeOverlay(IntPtr h)
        {
            const int EXSTYLE = -20, NOACTIVATE = 0x08000000, TOOLWINDOW = 0x80;
            SetWindowLong(h, EXSTYLE, GetWindowLong(h, EXSTYLE) | NOACTIVATE | TOOLWINDOW);
        }

        /// Há um app em tela cheia no mesmo monitor desta barra?
        public static bool FullscreenOver(IntPtr bar)
        {
            var f = GetForegroundWindow();
            if (f == IntPtr.Zero) return false;
            var mon = MonitorFromWindow(f, 2);
            if (mon != MonitorFromWindow(bar, 2)) return false;
            const int CAPTION = 0x00C00000;
            if ((GetWindowLong(f, -16) & CAPTION) == CAPTION) return false; // maximizada comum
            var sb = new StringBuilder(128);
            GetClassName(f, sb, 128);
            var c = sb.ToString();
            if (c == "Progman" || c == "WorkerW" || c.StartsWith("Shell_") || c == "Windows.UI.Core.CoreWindow" ||
                c.StartsWith("XamlExplorerHost") || c == "ForegroundStaging" || c == "MultitaskingViewFrame") return false;
            var mi = new MONITORINFO(); mi.Size = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfo(mon, ref mi)) return false;
            var r = Rect(f);
            return r.Left <= mi.Monitor.Left && r.Top <= mi.Monitor.Top && r.Right >= mi.Monitor.Right && r.Bottom >= mi.Monitor.Bottom;
        }
    }
}
