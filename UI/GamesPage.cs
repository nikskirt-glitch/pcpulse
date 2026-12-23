using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PCPulse.UI
{
    public class GamesPage : PageBase
    {
        public GamesPage(MainWindow m) : base(m) { Render(); }
        public override void OnDataChanged() => Render();

        void Render()
        {
            var games = E.Games.Visible.ToList();
            var history = E.History.All();
            var head = Ui.Row(
                Ui.Button(L.T("Добавить игру", "Add game"), Add, true),
                Ui.Button(L.T("Найти установленные", "Scan installed"), Scan),
                Ui.Button(L.T("Записать запущенное окно…", "Pick a running window…"), PickRunning));
            var body = Ui.Stack(Ui.H1(L.T("Игры", "Games")),
                Ui.Muted(L.T("Обнаруженные и добавленные игры. Запись начинается автоматически, когда игра запущена.", "Detected and added games. Recording starts automatically."), 13, 0, 14), head);
            if (!E.Settings.AutoMonitorGames) body.Children.Add(Ui.Text(L.T("Автоматический мониторинг игр выключен в настройках.", "Automatic game monitoring is off in Settings."), 13, "Warn", false, 0, 10));
            if (games.Count == 0) body.Children.Add(Ui.Card(Ui.Muted(L.T("Пока здесь пусто. Запустите игру или нажмите «Добавить игру» и выберите её EXE-файл.", "Nothing here yet. Start a game or add its EXE."), 13.5)));
            foreach (var g in games)
            {
                var played = history.Where(s => s.GameId == g.Id).ToList();
                var icon = Ui.Icon(g.IconPath ?? g.Path, g.Name, 40); icon.Margin = new Thickness(0, 0, 14, 0); icon.VerticalAlignment = VerticalAlignment.Top;
                var info = Ui.Stack(Ui.Text(g.Name, 15, "Text", true),
                    Ui.Muted(g.Exe ?? L.T("EXE запомнится при первом запуске", "EXE is remembered on first launch"), 12, 2),
                    Ui.Muted(played.Count == 0 ? L.T("Сессий пока нет", "No sessions yet") : L.T($"Сессий: {played.Count} · всего {Fmt.Dur(played.Sum(s => s.DurationSec))}", $"Sessions: {played.Count} · {Fmt.Dur(played.Sum(s => s.DurationSec))} total"), 12, 2));
                var track = new CheckBox { Content = L.T("Отслеживать", "Track"), IsChecked = g.Track, Margin = new Thickness(0, 0, 14, 8) };
                track.Click += (_, _) => { g.Track = track.IsChecked == true; E.Games.Save(); };
                var actions = Ui.Row(track,
                    Ui.Button(L.T("Название", "Rename"), () => { var n = Dialog.Prompt(L.T("Название игры", "Game name"), g.Name); if (!string.IsNullOrWhiteSpace(n)) { g.Name = n; E.Games.Save(); } }),
                    Ui.Button(L.T("Значок", "Icon"), () =>
                    {
                        var d = new OpenFileDialog { Filter = L.T("Значки и картинки", "Icons and images") + "|*.ico;*.png;*.jpg;*.exe" };
                        if (d.ShowDialog() == true) { g.IconPath = d.FileName; E.Games.Save(); }
                    }),
                    Ui.Button(L.T("Выбрать EXE", "Choose EXE"), () =>
                    {
                        var d = new OpenFileDialog { Filter = "EXE|*.exe" };
                        if (d.ShowDialog() != true) return;
                        g.Path = d.FileName; g.Exe = Path.GetFileName(d.FileName).ToLowerInvariant(); g.Manual = true; E.Games.Save();
                    }),
                    Ui.Button(L.T("Удалить", "Remove"), () =>
                    {
                        if (Dialog.Confirm(L.T("Убрать из списка?", "Remove game?"), L.T($"«{g.Name}» не будет отслеживаться. История сессий сохранится.", $"“{g.Name}” won't be tracked. History is kept."), L.T("Убрать", "Remove"))) E.Games.Remove(g);
                    }));
                actions.VerticalAlignment = VerticalAlignment.Center;
                var row = new DockPanel();
                DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
                DockPanel.SetDock(actions, Dock.Bottom); actions.Margin = new Thickness(0, 10, 0, -8); actions.HorizontalAlignment = HorizontalAlignment.Right;
                row.Children.Add(actions); row.Children.Add(info);
                body.Children.Add(Ui.Card(row, 16, new Thickness(0, 0, 0, 10)));
            }
            Content = Ui.Scroll(body);
        }

        void Add()
        {
            var d = new OpenFileDialog { Filter = "EXE|*.exe", Title = L.T("Выберите EXE-файл игры", "Choose the game EXE") };
            if (d.ShowDialog() != true) return;
            if (Path.GetFileName(d.FileName).ToLowerInvariant() is "javaw.exe" or "java.exe")
            { Dialog.Info("PC Pulse", L.T("Minecraft Java определяется автоматически по окну игры, добавлять javaw.exe не нужно.", "Minecraft Java is detected automatically; no need to add javaw.exe.")); return; }
            var g = E.Games.AddManual(d.FileName);
            var n = Dialog.Prompt(L.T("Название игры", "Game name"), g.Name);
            if (!string.IsNullOrWhiteSpace(n)) { g.Name = n; E.Games.Save(); }
        }

        async void Scan()
        {
            try
            {
                int n = await Task.Run(() => E.Games.ScanInstalled());
                Dialog.Info("PC Pulse", n > 0 ? L.T($"Добавлено игр: {n}", $"Games added: {n}") : L.T("Новых игр не найдено. Проверяются Steam, Epic Games, Roblox и Minecraft.", "No new games. Steam, Epic, Roblox and Minecraft are checked."));
            }
            catch (Exception e) { Log.Write("scan: " + e.Message); }
        }

        void PickRunning()
        {
            var apps = Win.ProcessSampler.OpenUserApps().Where(a => a.Path != null).ToList();
            if (apps.Count == 0) { Dialog.Info("PC Pulse", L.T("Не нашлось открытых приложений.", "No open apps found.")); return; }
            new PickWindow(apps, a => E.Games.AddManual(a.Path)).ShowDialog();
        }

        class PickWindow : Dialog
        {
            public PickWindow(System.Collections.Generic.List<Win.ProcInfo> apps, Action<Win.ProcInfo> pick) : base(L.T("Что сейчас является игрой?", "Which one is the game?"), 460)
            {
                var list = new StackPanel();
                foreach (var a in apps)
                {
                    var b = Ui.Button(a.Name, () => { Close(); pick(a); });
                    b.Margin = new Thickness(0, 0, 0, 6); b.HorizontalContentAlignment = HorizontalAlignment.Left;
                    list.Children.Add(b);
                }
                var s = Ui.Scroll(list); s.MaxHeight = 340;
                SetBody(Ui.Stack(s, Ui.Button(L.T("Отмена", "Cancel"), Close)));
            }
        }
    }
}
