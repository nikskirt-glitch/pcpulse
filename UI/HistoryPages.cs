using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace PCPulse.UI
{
    public class HistoryPage : PageBase
    {
        readonly TextBox _search = new() { Width = 200 };
        readonly ComboBox _game, _order;
        readonly StackPanel _list = new();
        readonly TextBlock _count = Ui.Muted("");
        readonly HashSet<string> _marked = new();
        List<string> _names = new();

        public HistoryPage(MainWindow m) : base(m)
        {
            _names = E.History.All().Select(s => s.GameName).Distinct().OrderBy(x => x).ToList();
            _game = Ui.Combo(new[] { L.T("Все игры", "All games") }.Concat(_names), 0, _ => Fill(), 200);
            _order = Ui.Combo(new[] { L.T("Сначала новые", "Newest first"), L.T("Сначала старые", "Oldest first") }, 0, _ => Fill(), 170);
            _search.TextChanged += (_, _) => Fill();
            _search.ToolTip = L.T("Поиск по играм", "Search games");
            var filters = Ui.Row(Ui.Stack(Ui.Muted(L.T("Поиск", "Search"), 11.5, 0, 3), _search), Ui.Stack(Ui.Muted(L.T("Игра", "Game"), 11.5, 0, 3), _game), Ui.Stack(Ui.Muted(L.T("По дате", "By date"), 11.5, 0, 3), _order));
            var actions = Ui.Row(
                Ui.Button(L.T("Сравнить отмеченные", "Compare selected"), () =>
                {
                    if (_marked.Count != 2) { Dialog.Info("PC Pulse", L.T("Отметьте ровно две сессии.", "Select exactly two sessions.")); return; }
                    Main.Go("compare", _marked.ToArray());
                }),
                Ui.Button(L.T("Экспорт в CSV", "Export CSV"), ExportCsv),
                Ui.Button(L.T("Очистить всю историю", "Clear all history"), () => Clear(E, Fill)));
            var top = Ui.Stack(Ui.H1(L.T("История", "History")), _count, filters, actions);
            var body = new DockPanel();
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);
            body.Children.Add(Ui.Scroll(_list));
            Content = body;
            Fill();
        }

        public static void Clear(Win.Engine e, Action after)
        {
            if (!Dialog.Confirm(L.T("Очистить историю?", "Clear history?"), L.T("Все записи сессий будут удалены без возможности восстановления. Они не попадут в итоги года.", "All sessions will be deleted permanently and excluded from the year review."), L.T("Очистить", "Clear"))) return;
            e.History.Clear(); e.Usage.Clear();
            e.Settings.HistoryDeletions.Add(DateTime.Now); e.SaveSettings();
            after();
        }

        public override void OnDataChanged() => Fill();

        List<Session> Filtered()
        {
            IEnumerable<Session> q = E.History.All();
            var text = _search.Text.Trim();
            if (text.Length > 0) q = q.Where(s => s.GameName.Contains(text, StringComparison.OrdinalIgnoreCase));
            if (_game.SelectedIndex > 0) q = q.Where(s => s.GameName == _names[_game.SelectedIndex - 1]);
            if (_order.SelectedIndex == 1) q = q.OrderBy(s => s.Start);
            return q.ToList();
        }

        void Fill()
        {
            var list = Filtered();
            _count.Text = L.T($"Записей: {list.Count}. Данные хранятся только на этом компьютере.", $"{list.Count} records, stored only on this PC.");
            _marked.RemoveWhere(id => list.All(s => s.Id != id));
            _list.Children.Clear();
            if (list.Count == 0) _list.Children.Add(Ui.Card(Ui.Muted(L.T("Записей нет. Они появятся после первой игровой сессии.", "No records yet. They appear after your first game session."), 13.5)));
            foreach (var s in list.Take(300))
            {
                var mark = new CheckBox { IsChecked = _marked.Contains(s.Id), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = L.T("Отметить для сравнения", "Mark for comparison") };
                mark.Click += (_, _) => { if (mark.IsChecked == true) _marked.Add(s.Id); else _marked.Remove(s.Id); };
                var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                actions.Children.Add(Ui.Button(L.T("Подробнее", "Details"), () => Main.Go("results", s.Id)));
                var del = Ui.Button("✕", () =>
                {
                    if (!Dialog.Confirm(L.T("Удалить запись?", "Delete record?"), $"{s.GameName}, {Fmt.Date(s.Start)}", L.T("Удалить", "Delete"))) return;
                    E.History.Delete(s.Id); E.Settings.HistoryDeletions.Add(DateTime.Now); E.SaveSettings(); Fill();
                }, false, L.T("Удалить", "Delete"));
                del.Margin = new Thickness(6, 0, 0, 0); actions.Children.Add(del);
                var row = new DockPanel();
                DockPanel.SetDock(mark, Dock.Left); row.Children.Add(mark);
                DockPanel.SetDock(actions, Dock.Right); row.Children.Add(actions);
                row.Children.Add(Ui.Stack(Ui.Text(s.GameName, 14, "Text", true),
                    Ui.Muted($"{Fmt.Date(s.Start)} · {Fmt.Dur(s.DurationSec)}", 12, 2),
                    Ui.Muted($"CPU {Fmt.Pct(s.Cpu?.Avg)}   RAM {Fmt.Pct(s.Ram?.Avg)}   GPU {Fmt.Pct(s.Gpu?.Avg)}", 12, 2)));
                _list.Children.Add(Ui.Card(row, 14, new Thickness(0, 0, 0, 8)));
            }
        }

        void ExportCsv()
        {
            var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "pcpulse-history.csv" };
            if (d.ShowDialog() != true) return;
            var sb = new StringBuilder("game;start;duration_sec;cpu_avg;cpu_max;ram_avg;ram_max;gpu_avg;gpu_max;cpu_temp_max;gpu_temp_max\n");
            string N(double? v) => v?.ToString("0.#", CultureInfo.CurrentCulture) ?? "";
            foreach (var s in Filtered())
            {
                var name = s.GameName.Replace("\"", "\"\"");
                if (name.Length > 0 && "=+-@".IndexOf(name[0]) >= 0) name = "'" + name; // защита от формул в Excel
                sb.AppendLine(string.Join(";", "\"" + name + "\"", s.Start.ToString("yyyy-MM-dd HH:mm"), N(s.DurationSec), N(s.Cpu?.Avg), N(s.Cpu?.Max), N(s.Ram?.Avg), N(s.Ram?.Max), N(s.Gpu?.Avg), N(s.Gpu?.Max), N(s.CpuTemp?.Max), N(s.GpuTemp?.Max)));
            }
            File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
        }
    }

    public class ResultsPage : PageBase
    {
        public ResultsPage(MainWindow m, string id) : base(m)
        {
            var s = E.History.Get(id) ?? (Main.LastUnsaved?.Id == id ? Main.LastUnsaved : null);
            if (s == null) { Content = Ui.Muted(L.T("Запись не найдена.", "Record not found."), 14); return; }
            var report = new StackPanel();
            report.Children.Add(Ui.H1(s.GameName));
            report.Children.Add(Ui.Muted(L.T("Итоги игровой сессии · ", "Session results · ") + $"{Fmt.Date(s.Start)} — {s.End.ToString("HH:mm")}", 13, 0, 14));
            report.Children.Add(Ui.Row(Ui.Metric(L.T("Время игры", "Play time"), Fmt.Dur(s.DurationSec)),
                Ui.Metric(L.T("Общая продолжительность", "Total duration"), Fmt.Dur((s.End - s.Start).TotalSeconds)),
                Ui.Metric(L.T("Высокая нагрузка", "High load"), Fmt.Dur(s.HighLoadSec))));
            report.Children.Add(Ui.Columns(14, StatCard(L.T("Процессор", "Processor"), s.Cpu, " %"), StatCard(L.T("Оперативная память", "Memory"), s.Ram, " %"), StatCard(L.T("Видеокарта", "Graphics"), s.Gpu, " %")));
            report.Children.Add(Ui.Columns(14, StatCard(L.T("Температура CPU", "CPU temperature"), s.CpuTemp, " °C"), StatCard(L.T("Температура GPU", "GPU temperature"), s.GpuTemp, " °C")));

            report.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Нагрузка на протяжении игры", "Load during the session")), Legend(("CPU", Palette.Cpu), ("RAM", Palette.Ram), ("GPU", Palette.Gpu)),
                Chart(s, 100, " %", ("CPU", Palette.Cpu, p => p.Cpu), ("RAM", Palette.Ram, p => p.Ram), ("GPU", Palette.Gpu, p => p.Gpu)))));
            if (s.CpuTemp != null || s.GpuTemp != null)
                report.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Температуры", "Temperatures")), Legend(("CPU", Palette.Temp), ("GPU", Palette.Disk)),
                    Chart(s, 110, " °C", ("CPU", Palette.Temp, p => p.CpuTemp), ("GPU", Palette.Disk, p => p.GpuTemp)))));

            var concl = Ui.Stack(Ui.H2(L.T("Вывод PC Pulse", "PC Pulse conclusion")));
            var items = Advisor.Conclusion(s, E.Games.ById(s.GameId)?.KnownId);
            foreach (var (cat, text, sev) in items)
            {
                var bar = new Border { Width = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 12, 2) };
                bar.SetResourceReference(Border.BackgroundProperty, sev >= 3 ? "Bad" : sev == 2 ? "Warn" : sev == 1 ? "Accent" : "Good");
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                DockPanel.SetDock(bar, Dock.Left); row.Children.Add(bar);
                row.Children.Add(Ui.Stack(Ui.Muted(cat, 11.5), Ui.Text(text, 13.5, "Text", false, 1)));
                concl.Children.Add(row);
            }
            if (items.Count == 0) concl.Children.Add(Ui.Muted(L.T("Недостаточно данных для выводов.", "Not enough data for conclusions.")));
            report.Children.Add(Ui.Card(concl));

            if (s.Background.Count > 0)
                report.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Отчёт о фоновых процессах", "Background processes")),
                    Ui.Text(string.Join("\n", s.Background.Select(p => $"{p.Name}  —  CPU {p.Cpu:0.#} %, RAM {p.RamMb:0} {L.T("МБ", "MB")}")), 13),
                    Ui.Muted(L.T("Средние значения за сессию, системные процессы не учитываются.", "Session averages, system processes excluded."), 11.5, 6))));

            var note = Ui.Muted(string.IsNullOrEmpty(s.Note) ? "" : L.T("Заметка: ", "Note: ") + s.Note, 13, 0, 10);
            report.Children.Add(note);

            var buttons = Ui.Row(
                Ui.Button(L.T("← История", "← History"), () => Main.Go("history")),
                Ui.Button(L.T("Сохранить картинкой", "Save as image"), () => Ui.ExportPng(report, $"{s.GameName} {s.Start:yyyy-MM-dd HH-mm}"), true),
                Ui.Button(L.T("Сохранить в файл", "Save to file"), () =>
                {
                    var d = new SaveFileDialog { Filter = "JSON|*.json", FileName = Ui.Safe(s.GameName) + ".json" };
                    if (d.ShowDialog() == true) File.WriteAllText(d.FileName, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
                }),
                Ui.Button(L.T("Заметка о настройках", "Settings note"), () =>
                {
                    var n = Dialog.Prompt(L.T("Что вы меняли в настройках игры?", "What did you change in game settings?"), s.Note);
                    if (n == null) return;
                    s.Note = n; E.History.Update(); note.Text = n == "" ? "" : L.T("Заметка: ", "Note: ") + n;
                }));
            var page = new DockPanel();
            DockPanel.SetDock(buttons, Dock.Top); page.Children.Add(buttons);
            page.Children.Add(Ui.Scroll(report));
            Content = page;
        }

        static Border StatCard(string title, Stat st, string unit)
        {
            string V(double? v) => v.HasValue ? Math.Round(v.Value) + unit : Fmt.NA;
            return Ui.Card(Ui.Stack(Ui.Muted(title, 12.5),
                Ui.Text(V(st?.Avg), 24, "Text", true, 4), Ui.Muted(L.T("в среднем", "average"), 11.5),
                Ui.Text(L.T("Максимум: ", "Maximum: ") + V(st?.Max), 13, "Text", false, 6)), 14);
        }

        public static StackPanel Legend(params (string, Color)[] items)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            foreach (var (n, c) in items)
            {
                p.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(c), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
                var t = Ui.Muted(n, 12); t.Margin = new Thickness(0, 0, 14, 0); p.Children.Add(t);
            }
            return p;
        }

        static LineChart Chart(Session s, double max, string unit, params (string name, Color color, Func<SeriesPoint, double?> get)[] series)
        {
            var c = new LineChart { Height = 190, Max = max, Unit = unit, XLabel = i => i < s.Series.Count ? TimeSpan.FromSeconds(s.Series[i].T).ToString(@"h\:mm\:ss") : "" };
            foreach (var x in series) c.Series.Add(new ChartSeries { Name = x.name, Color = x.color, Values = s.Series.Select(x.get).ToList() });
            return c;
        }
    }

    /// <summary>Сравнение двух сессий, например до и после изменения настроек графики.</summary>
    public class ComparePage : PageBase
    {
        public ComparePage(MainWindow m, string[] ids) : base(m)
        {
            var list = ids.Select(E.History.Get).Where(x => x != null).OrderBy(x => x.Start).ToList();
            if (list.Count != 2) { Content = Ui.Muted(L.T("Нужно две сессии.", "Two sessions are needed.")); return; }
            var a = list[0]; var b = list[1];
            var grid = new Grid();
            for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(i == 0 ? 1.4 : 1, GridUnitType.Star) });
            int r = 0;
            void Row(string name, string va, string vb, string diff = "", bool head = false)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var v = new[] { name, va, vb, diff };
                for (int i = 0; i < 4; i++)
                {
                    var t = Ui.Text(v[i], 13.5, i == 0 || head ? "Muted" : "Text", false, 6, 6);
                    Grid.SetRow(t, r); Grid.SetColumn(t, i); grid.Children.Add(t);
                }
                r++;
            }
            void Num(string name, double? x, double? y, string unit)
                => Row(name, x.HasValue ? $"{x:0}{unit}" : "—", y.HasValue ? $"{y:0}{unit}" : "—", x.HasValue && y.HasValue ? $"{y - x:+0;-0;0}{unit}" : "—");
            Row("", "A · " + a.Start.ToString("dd.MM HH:mm"), "B · " + b.Start.ToString("dd.MM HH:mm"), L.T("Разница", "Change"), true);
            Row(L.T("Игра", "Game"), a.GameName, b.GameName);
            Row(L.T("Длительность", "Duration"), Fmt.Dur(a.DurationSec), Fmt.Dur(b.DurationSec));
            Num(L.T("CPU в среднем", "CPU average"), a.Cpu?.Avg, b.Cpu?.Avg, " %"); Num(L.T("CPU максимум", "CPU max"), a.Cpu?.Max, b.Cpu?.Max, " %");
            Num(L.T("RAM в среднем", "RAM average"), a.Ram?.Avg, b.Ram?.Avg, " %"); Num(L.T("RAM максимум", "RAM max"), a.Ram?.Max, b.Ram?.Max, " %");
            Num(L.T("GPU в среднем", "GPU average"), a.Gpu?.Avg, b.Gpu?.Avg, " %"); Num(L.T("Темп. CPU, макс.", "CPU temp max"), a.CpuTemp?.Max, b.CpuTemp?.Max, " °C");
            Num(L.T("Темп. GPU, макс.", "GPU temp max"), a.GpuTemp?.Max, b.GpuTemp?.Max, " °C");
            Row(L.T("Заметка", "Note"), a.Note ?? "—", b.Note ?? "—");
            var warn = a.GameName != b.GameName ? L.T("Это разные игры, поэтому сравнение даёт только общее представление.", "These are different games, so the comparison is rough.")
                : L.T("Разница зависит и от того, что происходило в игре, а не только от настроек.", "Differences also depend on what happened in game, not only on settings.");
            var chart = new LineChart { Height = 180, Unit = " %" };
            chart.Series.Add(new ChartSeries { Name = "A", Color = Palette.Ram, Values = a.Series.Select(p => (double?)p.Cpu).ToList() });
            chart.Series.Add(new ChartSeries { Name = "B", Color = Palette.Cpu, Values = b.Series.Select(p => (double?)p.Cpu).ToList() });
            Content = Ui.Scroll(Ui.Stack(Ui.Row(Ui.Button(L.T("← История", "← History"), () => Main.Go("history"))), Ui.H1(L.T("Сравнение сессий", "Compare sessions")),
                Ui.Card(grid), Ui.Muted(warn, 12.5, 0, 12),
                Ui.Card(Ui.Stack(Ui.H2(L.T("Нагрузка на процессор", "CPU load")), ResultsPage.Legend(("A", Palette.Ram), ("B", Palette.Cpu)), chart))));
        }
    }
}
