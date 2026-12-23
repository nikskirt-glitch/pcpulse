using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PCPulse.Win;

namespace PCPulse.UI
{
    public class HomePage : PageBase
    {
        class MetricCard
        {
            public TextBlock Value, Sub;
            public LineChart Chart;
            public Gauge Gauge;
            public Func<Sample, double?> Get;
            public Func<Sample, string> Text, Detail;
        }
        readonly List<MetricCard> _cards = new();
        readonly TextBlock _level, _explain;
        readonly Border _levelBar;

        public HomePage(MainWindow m) : base(m)
        {
            var st = E.Settings;
            _level = Ui.Text(L.T("Измеряю…", "Measuring…"), 19, "Text", true);
            _explain = Ui.Muted("", 13, 3);
            _levelBar = new Border { Width = 5, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 16, 0) };
            var status = new DockPanel();
            DockPanel.SetDock(_levelBar, Dock.Left); status.Children.Add(_levelBar);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            buttons.Children.Add(Ui.Button(L.T("Без приложений", "Without apps"), () => new CleanMeasureWindow(E).ShowDialog()));
            var mini = Ui.Button(L.T("Мини-режим", "Mini mode"), () => Main.SetOverlay(!E.Settings.Overlay)); mini.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(mini);
            DockPanel.SetDock(buttons, Dock.Right); status.Children.Add(buttons);
            status.Children.Add(Ui.Stack(_level, _explain));

            var gauges = new List<UIElement>
            {
                GaugeCard(L.T("Процессор", "Processor"), Hardware.CpuName(), Palette.Cpu, s => s.Cpu, s => st.ShowTemps ? L.T("Температура: ", "Temperature: ") + Fmt.Temp(s.CpuTemp) : ""),
                GaugeCard(L.T("Видеокарта", "Graphics card"), E.Monitor.Gpus.Primary?.Name ?? Fmt.NA, Palette.Gpu, s => s.Gpu,
                    s => (st.ShowTemps ? L.T("Температура: ", "Temperature: ") + Fmt.Temp(s.GpuTemp) : "") + (s.VramUsedGb.HasValue ? "   " + L.T("Видеопамять: ", "VRAM: ") + Fmt.Gb(s.VramUsedGb.Value) : "")),
                GaugeCard(L.T("Оперативная память", "Memory"), "", Palette.Ram, s => s.Ram, s => Fmt.Gb(s.RamUsedGb) + L.T(" из ", " of ") + Fmt.Gb(s.RamTotalGb))
            };
            var small = new List<UIElement>
            {
                SmallCard(L.T("Использование диска", "Disk usage"), Palette.Disk, 100, s => s.Disk, s => Fmt.Pct(s.Disk), s => L.T("время активности", "active time")),
                SmallCard(L.T("Чтение и запись диска", "Disk read / write"), Palette.Disk, 0, s => (s.ReadBps + s.WriteBps) / 1048576, s => Fmt.Rate(s.ReadBps + s.WriteBps),
                    s => L.T("чтение ", "read ") + Fmt.Rate(s.ReadBps) + L.T(" · запись ", " · write ") + Fmt.Rate(s.WriteBps)),
                SmallCard(L.T("Сеть", "Network"), Palette.Net, 0, s => (s.NetDownBps + s.NetUpBps) / 1048576, s => Fmt.Rate(s.NetDownBps + s.NetUpBps),
                    s => "↓ " + Fmt.Rate(s.NetDownBps) + "   ↑ " + Fmt.Rate(s.NetUpBps))
            };

            var body = Ui.Stack(Ui.H1(L.T("Главная", "Home")), Ui.Muted(L.T("Показатели вашего компьютера в реальном времени", "Your PC in real time"), 13, 0, 14),
                Ui.Card(status), Ui.Columns(14, gauges.ToArray()), Ui.Columns(14, small.ToArray()));
            Content = Ui.Scroll(body);
            foreach (var s in E.Live.ToList()) Push(s);
        }

        Border GaugeCard(string title, string sub, Color color, Func<Sample, double?> get, Func<Sample, string> detail)
        {
            var c = new MetricCard { Get = get, Detail = detail, Gauge = new Gauge { Color = color, Height = 130, Caption = L.T("загрузка", "load") }, Chart = Chart(color, 100), Sub = Ui.Muted("", 11.5, 8) };
            var t = Ui.Text(title, 14, "Text", true);
            var h = Ui.Muted(string.IsNullOrEmpty(sub) ? " " : sub, 11.5, 2, 8); h.TextWrapping = TextWrapping.NoWrap; h.TextTrimming = TextTrimming.CharacterEllipsis; h.ToolTip = sub;
            var panel = Ui.Stack(t, h, c.Gauge, c.Sub);
            if (E.Settings.ShowGraphs) { c.Chart.Height = 56; c.Chart.Margin = new Thickness(0, 8, 0, 0); panel.Children.Add(c.Chart); }
            _cards.Add(c);
            return Ui.Card(panel, 16);
        }

        Border SmallCard(string title, Color color, double max, Func<Sample, double?> get, Func<Sample, string> text, Func<Sample, string> detail)
        {
            var c = new MetricCard { Get = get, Text = text, Detail = detail, Value = Ui.Text("—", 24, "Text", true, 4), Sub = Ui.Muted("", 11.5, 2), Chart = Chart(color, max) };
            var panel = Ui.Stack(Ui.Muted(title, 12.5), c.Value, c.Sub);
            if (E.Settings.ShowGraphs) { c.Chart.Height = 52; c.Chart.Margin = new Thickness(0, 10, 0, 0); panel.Children.Add(c.Chart); }
            _cards.Add(c);
            return Ui.Card(panel, 16);
        }

        static LineChart Chart(Color color, double max) => new() { Grid = false, Capacity = 120, Max = max, Series = { new ChartSeries { Color = color } } };

        void Push(Sample s)
        {
            foreach (var c in _cards)
            {
                var v = c.Chart.Series[0].Values;
                v.Add(c.Get(s)); if (v.Count > 120) v.RemoveAt(0);
            }
        }

        bool _first = true;
        public override void OnTick(Sample s)
        {
            if (!_first) Push(s);
            _first = false;
            foreach (var c in _cards)
            {
                c.Gauge?.Set(c.Get(s));
                if (c.Value != null) c.Value.Text = c.Text(s);
                c.Sub.Text = c.Detail(s);
                c.Chart.InvalidateVisual();
            }
            int level = Levels.Of(s);
            _level.Text = Levels.Name(level);
            _explain.Text = Levels.Explain(s);
            _levelBar.SetResourceReference(Border.BackgroundProperty, level switch { 0 => "Good", 1 => "Accent", 2 => "Warn", _ => "Bad" });
        }
    }

    /// <summary>Режим «Без приложений»: ждём, пока пользователь сам закроет программы, затем измеряем.</summary>
    public class CleanMeasureWindow : Dialog
    {
        readonly Engine _e;
        readonly StackPanel _list = new();
        readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1.2) };
        Button _go;
        string _last = null;
        readonly List<Sample> _samples = new();

        public CleanMeasureWindow(Engine e) : base(L.T("Без приложений", "Without apps"), 500)
        {
            _e = e;
            _go = Ui.Button(L.T("Продолжить", "Continue"), Measure, true);
            _go.IsEnabled = false;
            var cancel = Ui.Button(L.T("Отмена", "Cancel"), Close); cancel.Margin = new Thickness(0, 0, 8, 0);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Children = { cancel, _go } };
            var scroll = Ui.Scroll(_list); scroll.MaxHeight = 280;
            SetBody(Ui.Stack(
                Ui.Text(L.T("Хотите посмотреть результаты компьютера без нагрузки сторонних приложений?\n\nЧтобы получить более точные результаты, необходимо закрыть остальные пользовательские приложения.",
                            "Want to see how your PC performs without third-party apps?\n\nFor accurate results, close your other applications."), 13.5),
                Ui.Muted(L.T("PC Pulse ничего не закрывает сам. Показаны программы с открытыми окнами:", "PC Pulse closes nothing itself. Apps with open windows:"), 12, 10, 6),
                scroll, buttons));
            _timer.Tick += (_, _) => Refresh();
            Loaded += (_, _) => { Refresh(); _timer.Start(); };
            Closed += (_, _) => { _timer.Stop(); _e.Tick -= Collect; };
        }

        void Refresh()
        {
            var apps = ProcessSampler.OpenUserApps();
            _go.IsEnabled = apps.Count == 0;
            var key = string.Join("|", apps.Select(a => a.Pid + a.Name));
            if (key == _last) return;
            _last = key;
            _list.Children.Clear();
            if (apps.Count == 0) _list.Children.Add(Ui.Text(L.T("✓ Все приложения закрыты. Можно продолжать.", "✓ All apps are closed. You can continue."), 13.5, "Good"));
            foreach (var a in apps)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
                row.Children.Add(Ui.Icon(a.Path, a.Name, 24));
                var t = Ui.Text(a.Name, 13); t.Margin = new Thickness(10, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; t.MaxWidth = 390;
                row.Children.Add(t);
                _list.Children.Add(row);
            }
        }

        TextBlock _progress;
        void Measure()
        {
            if (ProcessSampler.OpenUserApps().Count > 0) { _last = null; Refresh(); return; }
            _timer.Stop(); _samples.Clear();
            _progress = Ui.Text(L.T("Измеряю, не трогайте компьютер…", "Measuring, please don't touch the PC…"), 14);
            Content = null;
            SetBody(_progress);
            _e.Tick += Collect;
        }

        DateTime _from;
        void Collect(Sample s)
        {
            if (_samples.Count == 0) _from = DateTime.Now;
            _samples.Add(s);
            double left = 15 - (DateTime.Now - _from).TotalSeconds;
            if (left > 0) { _progress.Text = L.T($"Измеряю, не трогайте компьютер… {left:0} с", $"Measuring… {left:0}s"); return; }
            _e.Tick -= Collect;
            double cpu = _samples.Average(x => x.Cpu), ram = _samples.Average(x => x.Ram);
            double? gpu = _samples.Any(x => x.Gpu.HasValue) ? _samples.Where(x => x.Gpu.HasValue).Average(x => x.Gpu.Value) : null;
            double freeRam = _samples.Average(x => x.RamTotalGb - x.RamUsedGb);
            var sampler = new ProcessSampler(); sampler.Sample(_e.Monitor.GpuByPid);
            System.Threading.Thread.Sleep(600);
            var bg = sampler.Sample(_e.Monitor.GpuByPid).Where(p => p.Pid != Environment.ProcessId)
                .GroupBy(p => p.Name).Select(g => (name: g.Key, cpu: g.Sum(x => x.Cpu), ram: g.Sum(x => x.RamMb))).ToList();
            var top = bg.OrderByDescending(p => p.ram).Take(4).Select(p => $"• {p.name}: {p.ram:0} {L.T("МБ", "MB")}, CPU {p.cpu:0.#} %");
            string verdict = cpu < 10 && ram < 50 ? L.T("Ваш ПК работает очень свободно: почти все ресурсы доступны играм и программам.", "Your PC is very free: nearly all resources are available.")
                : cpu < 25 && ram < 70 ? L.T("Компьютер работает свободно. Фоновая нагрузка небольшая.", "Your PC is fairly free. Background load is small.")
                : L.T("Даже без открытых приложений заметна фоновая нагрузка. Проверьте автозапуск и значки в области уведомлений.", "There is noticeable background load even without open apps. Check startup programs and tray icons.");
            Content = null;
            Title = L.T("Результат без приложений", "Result without apps");
            var close = Ui.Button(L.T("Закрыть", "Close"), Close, true); close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 14, 0, 0);
            SetBody(Ui.Stack(
                Ui.Columns(8, Ui.Metric("CPU", Fmt.Pct(cpu)), Ui.Metric("RAM", Fmt.Pct(ram)), Ui.Metric("GPU", Fmt.Pct(gpu))),
                Ui.Text(L.T($"Доступно: процессор {100 - cpu:0} %, память {Fmt.Gb(freeRam)}", $"Available: CPU {100 - cpu:0}%, memory {Fmt.Gb(freeRam)}") + (gpu.HasValue ? L.T($", видеокарта {100 - gpu:0} %", $", GPU {100 - gpu:0}%") : ""), 13.5, "Text", true),
                Ui.Muted(L.T($"Фоновая активность: {bg.Count} процессов. Больше всего памяти занимают:", $"Background: {bg.Count} processes. Largest:"), 12.5, 10, 4),
                Ui.Text(string.Join("\n", top), 12.5), Ui.Text(verdict, 13.5, "Text", false, 12), close));
        }
    }
}
