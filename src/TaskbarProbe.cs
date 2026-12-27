using System;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace MediaBar
{
    /// Mede em segundo plano onde os ícones da barra realmente estão. As janelas
    /// clássicas do Explorer (ReBarWindow32 etc.) informam limites errados no Windows 11.
    public class TaskbarProbe
    {
        public class Result { public IntPtr Bar; public int IconsLeft, IconsRight, TrayLeft; }

        volatile Result last;
        IntPtr target; readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);

        public TaskbarProbe()
        {
            var t = new Thread(Loop); t.IsBackground = true; t.SetApartmentState(ApartmentState.MTA); t.Start();
        }

        /// Última medida desta barra, ou null se ainda não houver.
        public Result For(IntPtr bar)
        {
            bool changed;
            lock (gate) { changed = target != bar; target = bar; }
            if (changed) wake.Set();
            var r = last;
            return r != null && r.Bar == bar ? r : null;
        }

        void Loop()
        {
            while (true)
            {
                IntPtr bar; lock (gate) bar = target;
                if (bar != IntPtr.Zero && Native.IsWindow(bar))
                {
                    try { last = (Native.ClassicTaskbar ? MeasureClassic(bar) : Measure(bar)) ?? last; }
                    catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); } // Explorer ocupado ou reiniciando
                }
                wake.WaitOne(2000);
            }
        }

        /// Windows 10: qualquer botão do Explorer antes da bandeja conta como ícone.
        public static Result MeasureClassic(IntPtr bar)
        {
            var root = AutomationElement.FromHandle(bar);
            int pid = root.Current.ProcessId, end = Native.ClassicEnd(bar);
            var want = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            want.Add(AutomationElement.ProcessIdProperty); want.Add(AutomationElement.BoundingRectangleProperty);
            var kinds = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.SplitButton),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem));
            double r = double.MinValue;
            using (want.Activate())
                foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, kinds))
                {
                    Rect b = e.Cached.BoundingRectangle;
                    if (e.Cached.ProcessId != pid || b.IsEmpty || b.Width < 1 || b.Right > end + 2) continue; // ignora a própria barrinha
                    r = Math.Max(r, b.Right);
                }
            if (r == double.MinValue) return null;
            return new Result { Bar = bar, IconsLeft = Native.Rect(bar).Left, IconsRight = (int)r, TrayLeft = end };
        }

        static Result Measure(IntPtr bar)
        {
            var want = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            want.Add(AutomationElement.ClassNameProperty); want.Add(AutomationElement.AutomationIdProperty);
            want.Add(AutomationElement.BoundingRectangleProperty);
            double l = double.MaxValue, r = double.MinValue, tray = Native.Rect(bar).Right;
            var root = AutomationElement.FromHandle(bar); // fora do cache: precisa permitir buscas
            using (want.Activate())
                foreach (AutomationElement e in root.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
                {
                    string cls = e.Cached.ClassName ?? "", id = e.Cached.AutomationId ?? "";
                    Rect b = e.Cached.BoundingRectangle;
                    if (b.IsEmpty || b.Width < 1) continue;
                    if (cls.StartsWith("SystemTray.")) tray = Math.Min(tray, b.Left);
                    else if (cls.StartsWith("Taskbar.") || id == "StartButton" || id == "SearchButton" || id == "TaskViewButton")
                    { l = Math.Min(l, b.Left); r = Math.Max(r, b.Right); }
                }
            if (l > r) return null;
            return new Result { Bar = bar, IconsLeft = (int)l, IconsRight = (int)r, TrayLeft = (int)tray };
        }
    }
}
