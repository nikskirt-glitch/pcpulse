using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PCPulse.Win;

namespace PCPulse.UI
{
    public class AnalysisPage : PageBase
    {
        int _days = 7;
        public AnalysisPage(MainWindow m) : base(m) { Render(); }
        public override void OnDataChanged() => Render();

        void Render()
        {
            var from = DateTime.Today.AddDays(-_days + 1);
            var hours = E.Usage.Since(from);
            var sessions = E.History.All().Where(s => s.Start >= from).ToList();
            var period = Ui.Combo(new[] { L.T("За сегодня", "Today"), L.T("За неделю", "Last 7 days"), L.T("За месяц", "Last 30 days") }, _days == 1 ? 0 : _days == 7 ? 1 : 2,
                i => { _days = i == 0 ? 1 : i == 1 ? 7 : 30; Render(); }, 200);
            period.HorizontalAlignment = HorizontalAlignment.Left; period.Margin = new Thickness(0, 0, 0, 14);
            var body = Ui.Stack(Ui.H1(L.T("Анализ", "Analysis")), Ui.Muted(L.T("Только то, что измерено, пока PC Pulse был запущен", "Only what was measured while PC Pulse was running"), 13, 0, 12), period);

            int n = hours.Sum(h => h.N);
            if (n < 30) { body.Children.Add(Ui.Card(Ui.Muted(L.T("Пока мало данных. Оставьте PC Pulse работать хотя бы на минуту.", "Not enough data yet. Leave PC Pulse running for a minute."), 13.5))); Content = Ui.Scroll(body); return; }
            double cpu = hours.Sum(h => h.Cpu) / n, ram = hours.Sum(h => h.Ram) / n;
            int gn = hours.Sum(h => h.GpuN); double? gpu = gn > 0 ? hours.Sum(h => h.Gpu) / gn : null;
            double sec = hours.Sum(h => h.Sec), high = hours.Sum(h => h.HighSec), share = sec > 0 ? high / sec : 0;
            var means = hours.Where(h => h.N >= 10).Select(h => h.Cpu / h.N).ToList();
            double std = means.Count > 1 ? Math.Sqrt(means.Average(x => Math.Pow(x - means.Average(), 2))) : 0;

            string overall = share < 0.05 ? L.T("Отличная", "Excellent") : share < 0.2 ? L.T("Хорошая", "Good") : share < 0.45 ? L.T("Напряжённая", "Strained") : L.T("Перегрузки часты", "Often overloaded");
            body.Children.Add(Ui.Row(
                Ui.Metric(L.T("Общая производительность", "Overall"), overall, L.T("по доле высокой нагрузки", "by share of high load")),
                Ui.Metric(L.T("Средняя нагрузка CPU", "Average CPU"), Fmt.Pct(cpu), $"RAM {Fmt.Pct(ram)} · GPU {Fmt.Pct(gpu)}"),
                Ui.Metric(L.T("Пиковая нагрузка CPU", "Peak CPU"), Fmt.Pct(hours.Max(h => h.CpuMax)), $"RAM {Fmt.Pct(hours.Max(h => h.RamMax))} · GPU {Fmt.Pct(gn > 0 ? hours.Max(h => h.GpuMax) : null)}"),
                Ui.Metric(L.T("Высокая нагрузка", "High load"), Fmt.Pct(share * 100), Fmt.Dur(high) + L.T(" из ", " of ") + Fmt.Dur(sec)),
                Ui.Metric(L.T("Стабильность", "Stability"), means.Count < 2 ? L.T("мало данных", "too little data") : std < 10 ? L.T("Ровная", "Steady") : std < 22 ? L.T("С перепадами", "Varying") : L.T("Неравномерная", "Uneven"), L.T("разброс по часам", "hour-to-hour spread"))));

            var explain = share < 0.05 ? L.T("Компьютер почти не упирался в свои возможности за выбранный период.", "Your PC rarely hit its limits in this period.")
                : share < 0.2 ? L.T("Высокая нагрузка случалась, но занимала небольшую часть времени. Во время игр это нормально.", "High load happened but only part of the time, which is normal while gaming.")
                : L.T($"Высокая нагрузка занимала {share * 100:0} % времени. Посмотрите, в какие часы и игры это происходило.", $"High load took {share * 100:0}% of the time. Check which hours and games caused it.");
            if (ram > 80) explain += L.T(" Память в среднем занята больше чем на 80 %: это похоже на нехватку запаса.", " Average memory use is above 80%, which suggests little headroom.");
            body.Children.Add(Ui.Card(Ui.Text(explain, 13.5)));

            var groups = _days == 1 ? hours.GroupBy(h => h.Hour) : hours.GroupBy(h => h.Hour.Date);
            var g = groups.OrderBy(x => x.Key).ToList();
            var chart = new LineChart { Height = 190, Unit = " %", XLabel = i => i < g.Count ? g[i].Key.ToString(_days == 1 ? "HH:00" : "dd.MM") : "" };
            chart.Series.Add(new ChartSeries { Name = "CPU", Color = Palette.Cpu, Values = g.Select(x => (double?)(x.Sum(h => h.Cpu) / Math.Max(1, x.Sum(h => h.N)))).ToList() });
            chart.Series.Add(new ChartSeries { Name = "RAM", Color = Palette.Ram, Values = g.Select(x => (double?)(x.Sum(h => h.Ram) / Math.Max(1, x.Sum(h => h.N)))).ToList() });
            chart.Series.Add(new ChartSeries { Name = "GPU", Color = Palette.Gpu, Values = g.Select(x => x.Sum(h => h.GpuN) > 0 ? (double?)(x.Sum(h => h.Gpu) / x.Sum(h => h.GpuN)) : null).ToList() });
            body.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Изменение нагрузки со временем", "Load over time")), ResultsPage.Legend(("CPU", Palette.Cpu), ("RAM", Palette.Ram), ("GPU", Palette.Gpu)), chart)));

            var use = new BarChart { Height = 160, Data = hours.GroupBy(h => h.Hour.Date).OrderBy(x => x.Key).Select(x => (x.Key.ToString("dd.MM"), x.Sum(h => h.Sec) / 3600)).ToList() };
            body.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Часы работы ПК (пока PC Pulse был запущен)", "PC hours (while PC Pulse ran)")), use)));

            if (sessions.Count > 0)
            {
                var last = sessions.Take(12).Reverse().ToList();
                var cmp = new LineChart { Height = 170, Unit = " %", XLabel = i => i < last.Count ? last[i].Start.ToString("dd.MM HH:mm") : "" };
                cmp.Series.Add(new ChartSeries { Name = "CPU", Color = Palette.Cpu, Values = last.Select(s => s.Cpu?.Avg).ToList() });
                cmp.Series.Add(new ChartSeries { Name = "RAM", Color = Palette.Ram, Values = last.Select(s => s.Ram?.Avg).ToList() });
                cmp.Series.Add(new ChartSeries { Name = "GPU", Color = Palette.Gpu, Values = last.Select(s => s.Gpu?.Avg).ToList() });
                body.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Сравнение игровых сессий", "Session comparison")), cmp,
                    Ui.Muted(L.T("Разные игры и сцены нагружают ПК по-разному, поэтому тренд — не доказательство, что компьютер стал быстрее или медленнее.", "Different games and scenes load a PC differently, so a trend doesn't prove the PC got faster or slower."), 11.5, 8))));
                var rank = GameDemand.Rank(sessions);
                body.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Самые требовательные игры", "Most demanding games")),
                    Ui.Text(string.Join("\n", rank.Take(8).Select((d, i) => $"{i + 1}. {d.Name} — CPU {d.Cpu:0} %, RAM {d.Ram:0} %, GPU {Fmt.Pct(d.Gpu)}")), 13.5))));
            }
            Content = Ui.Scroll(body);
        }
    }

    public class CompatPage : PageBase
    {
        readonly StackPanel _result = new();
        readonly List<GameEntry> _installed;

        public CompatPage(MainWindow m) : base(m)
        {
            _installed = E.Games.Visible.ToList();
            var combo = Ui.Combo(_installed.Select(g => g.Name), -1, i => Show(_installed[i]), 320);
            combo.HorizontalAlignment = HorizontalAlignment.Left;
            var head = Ui.Stack(Ui.H1(L.T("Подходит ли мой ПК?", "Can my PC run it?")),
                Ui.Muted(L.T("Выберите установленную игру", "Choose an installed game"), 13, 0, 10), combo);
            head.Margin = new Thickness(0, 0, 0, 14);
            if (_installed.Count == 0) head.Children.Add(Ui.Muted(L.T("Установленные игры не найдены. Добавьте игру в разделе «Игры».", "No games found. Add one in the Games section."), 13, 8));

            var chat = new Border
            {
                CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(1), Padding = new Thickness(20, 12, 14, 12), Margin = new Thickness(0, 10, 8, 4),
                Child = new DockPanel()
            };
            chat.SetResourceReference(Border.BackgroundProperty, "Raised"); chat.SetResourceReference(Border.BorderBrushProperty, "Line");
            var send = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Child = new TextBlock { Text = "↑", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 15 } };
            send.SetResourceReference(Border.BackgroundProperty, "Line");
            var dock = (DockPanel)chat.Child; DockPanel.SetDock(send, Dock.Right); dock.Children.Add(send);
            var hint = Ui.Muted(L.T("Пока что сообщения нельзя отправлять. Бета-версия приложения", "Messages can't be sent yet. Beta version of the app"), 13); hint.VerticalAlignment = VerticalAlignment.Center;
            dock.Children.Add(hint);

            var body = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); body.Children.Add(head);
            DockPanel.SetDock(chat, Dock.Bottom); body.Children.Add(chat);
            body.Children.Add(Ui.Scroll(_result));
            Content = body;
            if (_installed.Count > 0) combo.SelectedIndex = 0;
        }

        static KnownGame Known(GameEntry g) => GameDb.ById(g.KnownId) ?? GameDb.All.FirstOrDefault(k => k.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase));

        static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        Border GraphicsCard(GameEntry g, KnownGame known, PcSpecs pc, List<Session> played)
        {
            var spec = GraphicsAdvisor.FromSpecs(known, GpuClass.Score(pc.Gpu), pc.RamGb);
            var levels = new[] { GraphicsAdvisor.Preset.Low, GraphicsAdvisor.Preset.Medium, GraphicsAdvisor.Preset.High, GraphicsAdvisor.Preset.Ultra };
            var chips = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
            foreach (var p in levels)
            {
                var chip = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(0, 0, 8, 0),
                    Child = Ui.Text(GraphicsAdvisor.Name(p), 13.5, "Text", p == spec.Preset) };
                chip.SetResourceReference(Border.BackgroundProperty, p == spec.Preset ? "AccentSoft" : "Raised");
                chip.SetResourceReference(Border.BorderBrushProperty, p == spec.Preset ? "Accent" : "Line");
                chips.Children.Add(chip);
            }
            var measured = Ui.Text("", 13, "Text", false, 8);
            void Measured(int preset)
            {
                var a = GraphicsAdvisor.FromSessions((GraphicsAdvisor.Preset)preset, played);
                measured.Text = a != null ? L.T("По вашим замерам: ", "From your measurements: ") + GraphicsAdvisor.Name(a.Preset) + ". " + a.Why
                    : preset < 0 ? L.T("Укажите, на каком уровне вы играете, и после сессии от 5 минут PC Pulse подскажет, есть ли запас.", "Tell PC Pulse which level you use; after a 5+ minute session it will say whether there is headroom.")
                    : L.T("Замеров пока нет: поиграйте не меньше 5 минут.", "No measurements yet: play for at least 5 minutes.");
            }
            var mine = Ui.Combo(new[] { L.T("Не указано", "Not set") }.Concat(levels.Select(GraphicsAdvisor.Name)), g.Preset + 1, i => { g.Preset = i - 1; E.Games.Save(); Measured(g.Preset); }, 180);
            Measured(g.Preset);
            return Ui.Card(Ui.Stack(Ui.H2(L.T("Какую графику поставить", "Which graphics setting")),
                spec.Preset == GraphicsAdvisor.Preset.Unknown ? null : chips, Ui.Muted(spec.Why, 12.5),
                Ui.Field(L.T("Сейчас в игре у меня", "I currently play at"), mine), measured,
                Ui.Muted(L.T("Это совет, а не тест FPS. Настройки игры PC Pulse не меняет — выберите уровень в меню самой игры.", "This is advice, not an FPS test. PC Pulse doesn't change game settings; pick the level in the game's menu."), 11.5, 8)));
        }

        void Show(GameEntry g)
        {
            _result.Children.Clear();
            var known = Known(g);
            double ram = E.Last?.RamTotalGb ?? 0;
            var pc = Hardware.Specs(E.Monitor, ram, g.Path);
            var rows = Compatibility.Compare(known, pc, true);
            var played = E.History.All().Where(s => s.GameId == g.Id).ToList();
            var verdict = Compatibility.Judge(known, rows, played);
            var brush = verdict switch { Compatibility.Verdict.Great or Compatibility.Verdict.Good => "Good", Compatibility.Verdict.Limited => "Warn", Compatibility.Verdict.Problems => "Bad", _ => "Muted" };

            string text = verdict switch
            {
                Compatibility.Verdict.Great => L.T($"{g.Name} отлично подходит для вашего компьютера.", $"{g.Name} suits your PC very well."),
                Compatibility.Verdict.Good => L.T($"{g.Name} подходит для вашего компьютера.", $"{g.Name} suits your PC."),
                Compatibility.Verdict.Limited => L.T($"{g.Name} должна работать, но на высоких настройках возможны ограничения.", $"{g.Name} should work, with limits at high settings."),
                Compatibility.Verdict.Problems => L.T($"{g.Name} может работать нестабильно на текущей конфигурации. Попробуйте снизить настройки графики.", $"{g.Name} may be unstable on this PC. Try lower graphics settings."),
                _ => L.T("Официальных требований этой игры нет в локальной базе, а замеров пока мало. Поиграйте не меньше 5 минут, и PC Pulse оценит по реальным данным.", "No official requirements in the local database and too few measurements. Play for 5+ minutes to get an estimate.")
            };
            bool real = played.Any(s => s.DurationSec >= 300);
            var basis = real ? L.T("Оценка основана на замерах ваших сессий этой игры.", "Based on measurements of your own sessions.")
                : verdict == Compatibility.Verdict.Unknown ? "" : L.T("Оценка по характеристикам: память, потоки, видеопамять и приблизительный класс видеокарты. Скорость процессора по названию не сравнивается, FPS не измеряется.", "Spec-based estimate: memory, threads, VRAM and an approximate GPU class. CPU speed is not compared and FPS is not measured.");
            _result.Children.Add(Ui.Card(Ui.Stack(Ui.Text(Compatibility.Title(verdict), 22, brush, true), Ui.Text(text, 13.5, "Text", false, 6),
                known?.NoteRu != null ? Ui.Text(L.T(known.NoteRu, known.NoteEn), 13, "Muted", false, 6) : null, Ui.Muted(basis, 11.5, 8))));
            _result.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Ваш компьютер", "Your PC")),
                Ui.Text($"{pc.Os}\n{pc.Cpu} · {pc.Threads} {L.T("потоков", "threads")}\n{pc.Gpu ?? Fmt.NA}" + (pc.VramGb.HasValue ? $" · {Fmt.Gb(pc.VramGb.Value)} VRAM" : "") + $"\nRAM {Fmt.Gb(pc.RamGb)}\n{L.T("Свободно на диске", "Free disk")}: {Fmt.Gb(pc.FreeDiskGb)}", 13))));

            _result.Children.Add(GraphicsCard(g, known, pc, played));

            var extra = new StackPanel();
            var buttons = Ui.Row(
                Ui.Button(L.T("Посмотреть рекомендации", "Recommendations"), () =>
                {
                    extra.Children.Clear();
                    var tips = new List<string>();
                    if (rows.Any(r => r.State == 1)) tips.Add(L.T("Ниже минимума: ", "Below minimum: ") + string.Join(", ", rows.Where(r => r.State == 1).Select(r => r.Name)) + ".");
                    if (played.Count > 0) tips.AddRange(Advisor.Conclusion(played[0], known?.Id).Select(x => x.text));
                    var key = "game_" + known?.Id;
                    if (known != null && Phrases.All.TryGetValue(key, out var sit)) tips.AddRange((L.En ? sit.En : sit.Ru).Take(L.En ? 3 : 6));
                    if (tips.Count == 0) tips.Add(L.T("Закройте лишние программы, обновите драйвер видеокарты и начните со средних настроек графики.", "Close extra apps, update the GPU driver and start with medium settings."));
                    extra.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Рекомендации", "Recommendations")), Ui.Text(string.Join("\n\n", tips.Distinct()), 13))));
                }, true),
                Ui.Button(L.T("Сравнить с требованиями", "Compare requirements"), () =>
                {
                    extra.Children.Clear();
                    if (rows.Count == 0) { extra.Children.Add(Ui.Card(Ui.Muted(L.T("Требований этой игры нет в локальной базе. PC Pulse их не придумывает — посмотрите на официальном сайте.", "Requirements for this game are not in the local database. Check the official site."), 13))); return; }
                    var grid = new Grid();
                    for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
                    void Row(int r, string[] v, string color)
                    {
                        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        for (int i = 0; i < 4; i++) { var t = Ui.Text(v[i], 12.5, i == 1 ? color : i == 0 ? "Muted" : "Text", false, 5, 5); t.Margin = new Thickness(0, 5, 10, 5); Grid.SetRow(t, r); Grid.SetColumn(t, i); grid.Children.Add(t); }
                    }
                    Row(0, new[] { "", L.T("У вас", "Yours"), L.T("Минимум", "Minimum"), L.T("Рекомендуется", "Recommended") }, "Muted");
                    for (int i = 0; i < rows.Count; i++) Row(i + 1, new[] { rows[i].Name, rows[i].Have, rows[i].Min, rows[i].Rec }, rows[i].State == 1 ? "Bad" : rows[i].State == 3 ? "Good" : "Text");
                    extra.Children.Add(Ui.Card(Ui.Stack(Ui.H2(L.T("Требования", "Requirements")), grid,
                        Ui.Muted(L.T($"Проверено {GameDb.Checked}. Издатель может менять требования. Источник:", $"Checked {GameDb.Checked}. Publishers may change requirements. Source:"), 11.5, 8),
                        Ui.Row(Ui.Button(L.T("Открыть источник", "Open source"), () => Open(known.Source))))));
                }),
                Ui.Button(L.T("Открыть официальный сайт игры", "Official website"), () =>
                {
                    if (known?.Url != null) Open(known.Url);
                    else Dialog.Info("PC Pulse", L.T("Адрес официального сайта этой игры PC Pulse неизвестен.", "PC Pulse doesn't know this game's official site."));
                }));
            _result.Children.Add(buttons);
            _result.Children.Add(extra);
        }
    }
}
