using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using PCPulse.Win;

namespace PCPulse.UI
{
    public class ProcRow
    {
        public ProcInfo Main;
        public List<ProcInfo> All;
        public string Name { get; set; }
        public double Cpu { get; set; }
        public double Ram { get; set; }
        public double Gpu { get; set; }
        public double Disk { get; set; }
        public string Status { get; set; }
        public string CpuText => Cpu.ToString("0.0", L.Culture) + " %";
        public string RamText => Ram.ToString("0", L.Culture) + L.T(" МБ", " MB");
        public string GpuText => Gpu < 0 ? "—" : Gpu.ToString("0.0", L.Culture) + " %";
        public string DiskText => Fmt.Rate(Disk);
    }

    public class TasksPage : PageBase
    {
        readonly ProcessSampler _sampler = new();
        readonly DataGrid _grid = new();
        readonly TextBox _search = new() { Width = 220 };
        readonly TextBlock _summary = Ui.Muted("");
        readonly StackPanel _cats = new() { Width = 160, Margin = new Thickness(0, 0, 16, 0) };
        readonly Dictionary<string, Button> _catButtons = new();
        string _cat = "all", _sort = "Cpu";
        bool _desc = true, _auto = true, _busy;
        List<ProcInfo> _data = new();
        DateTime _next = DateTime.MinValue;

        public TasksPage(MainWindow m) : base(m)
        {
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var tools = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            _search.ToolTip = L.T("Поиск по названию", "Search by name");
            _search.Margin = new Thickness(0, 0, 10, 0);
            _search.TextChanged += (_, _) => Fill();
            var auto = new CheckBox { Content = L.T("Автообновление", "Auto refresh"), IsChecked = true, Margin = new Thickness(0, 6, 10, 0) };
            auto.Click += (_, _) => _auto = auto.IsChecked == true;
            tools.Children.Add(_search); tools.Children.Add(auto); tools.Children.Add(Ui.Button(L.T("Обновить", "Refresh"), () => Refresh()));
            DockPanel.SetDock(tools, Dock.Right); top.Children.Add(tools);
            top.Children.Add(Ui.Stack(Ui.H1(L.T("Диспетчер задач", "Task manager")), _summary));

            void Cat(string key, string name)
            {
                var b = Ui.Button(name, () => { _cat = key; Highlight(); Fill(); });
                b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 4); b.BorderBrush = Brushes.Transparent;
                _catButtons[key] = b; _cats.Children.Add(b);
            }
            Cat("all", L.T("Все процессы", "All processes")); Cat("apps", L.T("Приложения", "Apps")); Cat("bg", L.T("Фоновые", "Background"));
            Cat("system", L.T("Системные", "System")); Cat("games", L.T("Игры", "Games")); Cat("heavy", L.T("Нагружают ПК", "Heavy"));
            _cats.Children.Add(Ui.Muted(L.T("Системные и защищённые процессы завершить нельзя.", "System and protected processes can't be ended."), 11.5, 10));

            void Col(string header, string prop, string sort, double width, bool star = false)
            {
                _grid.Columns.Add(new DataGridTextColumn
                {
                    Header = header, Binding = new Binding(prop) { Mode = BindingMode.OneWay }, SortMemberPath = sort,
                    Width = star ? new DataGridLength(1, DataGridLengthUnitType.Star) : new DataGridLength(width)
                });
            }
            Col(L.T("Название", "Name"), "Name", "Name", 0, true); Col("CPU", "CpuText", "Cpu", 80); Col("RAM", "RamText", "Ram", 95);
            Col("GPU", "GpuText", "Gpu", 75); Col(L.T("Диск (ввод-вывод)", "Disk I/O"), "DiskText", "Disk", 130); Col(L.T("Статус", "Status"), "Status", "Status", 130);
            _grid.Sorting += (_, e) =>
            {
                e.Handled = true;
                var key = e.Column.SortMemberPath;
                _desc = key == _sort ? !_desc : key != "Name" && key != "Status";
                _sort = key; Fill();
            };

            var actions = Ui.Row(
                Ui.Button(L.T("Закрыть приложение", "Close app"), () => With(r =>
                {
                    var targets = r.All.Where(p => p.CanClose && p.Window != IntPtr.Zero).ToList();
                    if (targets.Count == 0) { Dialog.Info("PC Pulse", L.T("У этого процесса нет окна, которое можно закрыть, или он защищён.", "This process has no closable window or is protected.")); return; }
                    targets.ForEach(p => ProcessSampler.RequestClose(p));
                })),
                Ui.Button(L.T("Завершить процесс", "End process"), () => With(Kill)),
                Ui.Button(L.T("Расположение файла", "File location"), () => With(r =>
                {
                    if (r.Main.Path != null) Process.Start("explorer.exe", "/select,\"" + r.Main.Path + "\"");
                    else Dialog.Info("PC Pulse", L.T("Путь к файлу недоступен.", "File path is unavailable."));
                })),
                Ui.Button(L.T("Это игра", "This is a game"), () => With(r =>
                {
                    if (r.Main.Path == null || r.Main.Kind == ProcKind.System) { Dialog.Info("PC Pulse", L.T("Этот процесс нельзя добавить как игру.", "This process can't be added as a game.")); return; }
                    var g = E.Games.AddManual(r.Main.Path);
                    Dialog.Info("PC Pulse", L.T($"«{g.Name}» добавлена в список игр.", $"“{g.Name}” was added to your games."));
                })));
            actions.Margin = new Thickness(0, 10, 0, 0);

            var right = new DockPanel();
            DockPanel.SetDock(actions, Dock.Bottom); right.Children.Add(actions);
            right.Children.Add(Ui.Card(_grid, 4, new Thickness(0)));
            var body = new DockPanel();
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);
            DockPanel.SetDock(_cats, Dock.Left); body.Children.Add(_cats);
            body.Children.Add(right);
            Content = body;
            Highlight();
            _sampler.Sample(E.Monitor.GpuByPid);
            Loaded += async (_, _) => { Refresh(); await Task.Delay(800); Refresh(); };
        }

        void Highlight()
        {
            foreach (var kv in _catButtons)
                if (kv.Key == _cat) kv.Value.SetResourceReference(BackgroundProperty, "AccentSoft"); else kv.Value.Background = Brushes.Transparent;
        }

        void With(Action<ProcRow> a)
        {
            if (_grid.SelectedItem is ProcRow r) a(r);
            else Dialog.Info("PC Pulse", L.T("Сначала выберите процесс в списке.", "Select a process first."));
        }

        void Kill(ProcRow r)
        {
            var targets = r.All.Where(p => p.CanClose).ToList();
            if (targets.Count == 0) { Dialog.Info(L.T("Защищённый процесс", "Protected process"), L.T("Это системный или защищённый процесс. Его завершение может нарушить работу Windows, поэтому PC Pulse этого не делает.", "This is a system or protected process. PC Pulse will not end it.")); return; }
            if (!Dialog.Confirm(L.T("Завершить процесс?", "End process?"), L.T($"«{r.Name}» будет принудительно закрыт. Несохранённые данные пропадут.", $"“{r.Name}” will be terminated. Unsaved data will be lost."), L.T("Завершить", "End"))) return;
            var errors = targets.Select(ProcessSampler.Kill).Where(x => x != null).Distinct().ToList();
            if (errors.Count > 0) Dialog.Info("PC Pulse", string.Join("\n", errors));
            Refresh();
        }

        async void Refresh()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                var gpu = E.Monitor.GpuByPid;
                _data = await Task.Run(() => _sampler.Sample(gpu));
                Fill();
            }
            catch (Exception e) { Log.Write("tasks: " + e.Message); }
            finally { _busy = false; }
        }

        void Fill()
        {
            var games = new HashSet<string>(E.Games.Visible.Where(g => g.Exe != null).Select(g => g.Exe), StringComparer.OrdinalIgnoreCase);
            if (E.Active != null && E.Active.Game.Exe != null) games.Add(E.Active.Game.Exe);
            var rows = _data.GroupBy(p => (p.Name, p.Kind)).Select(g =>
            {
                var main = g.FirstOrDefault(p => p.Window != IntPtr.Zero) ?? g.First();
                return new ProcRow
                {
                    Main = main, All = g.ToList(), Name = g.Key.Name + (g.Count() > 1 ? $"  ({g.Count()})" : ""),
                    Cpu = g.Sum(p => p.Cpu), Ram = g.Sum(p => p.RamMb), Disk = g.Sum(p => p.DiskBps),
                    Gpu = g.Any(p => p.Gpu.HasValue) ? Math.Min(100, g.Sum(p => p.Gpu ?? 0)) : -1,
                    Status = g.Any(p => p.Hung) ? L.T("Не отвечает", "Not responding") : g.Key.Kind switch { ProcKind.App => L.T("Работает", "Running"), ProcKind.System => L.T("Системный", "System"), _ => L.T("В фоне", "Background") }
                };
            });
            rows = _cat switch
            {
                "apps" => rows.Where(r => r.Main.Kind == ProcKind.App),
                "bg" => rows.Where(r => r.Main.Kind == ProcKind.Background),
                "system" => rows.Where(r => r.Main.Kind == ProcKind.System),
                "games" => rows.Where(r => games.Contains(r.Main.Name + ".exe")),
                "heavy" => rows.Where(r => r.Cpu >= 5 || r.Ram >= 500 || r.Gpu >= 10),
                _ => rows
            };
            var q = _search.Text.Trim();
            if (q.Length > 0) rows = rows.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || (r.Main.Title ?? "").Contains(q, StringComparison.OrdinalIgnoreCase));
            Func<ProcRow, IComparable> key = _sort switch { "Name" => r => r.Name, "Ram" => r => r.Ram, "Gpu" => r => r.Gpu, "Disk" => r => r.Disk, "Status" => r => r.Status, _ => r => r.Cpu };
            var list = (_desc ? rows.OrderByDescending(key) : rows.OrderBy(key)).ToList();
            var selected = (_grid.SelectedItem as ProcRow)?.Main.Name;
            _grid.ItemsSource = list;
            foreach (var c in _grid.Columns) c.SortDirection = c.SortMemberPath == _sort ? (_desc ? ListSortDirection.Descending : ListSortDirection.Ascending) : null;
            if (selected != null) _grid.SelectedItem = list.FirstOrDefault(r => r.Main.Name == selected);
            _summary.Text = L.T($"Процессов: {_data.Count} · память: {Fmt.Pct(E.Last?.Ram)} · процессор: {Fmt.Pct(E.Last?.Cpu)}", $"Processes: {_data.Count} · memory: {Fmt.Pct(E.Last?.Ram)} · CPU: {Fmt.Pct(E.Last?.Cpu)}");
        }

        public override void OnTick(Sample s)
        {
            if (!_auto || DateTime.Now < _next || !IsLoaded) return;
            _next = DateTime.Now.AddSeconds(2);
            Refresh();
        }
    }
}
