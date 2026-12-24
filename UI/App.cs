using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using PCPulse.UI;
using PCPulse.Win;
using Forms = System.Windows.Forms;

namespace PCPulse
{
    public class App : System.Windows.Application
    {
        public const string Version = "1.0.1";
        Engine _engine;
        MainWindow _window;
        Forms.NotifyIcon _tray;
        Overlay _overlay;
        DispatcherTimer _recapTimer;
        readonly EventWaitHandle _show;
        readonly string[] _args;
        int _errors;

        public App(EventWaitHandle show, string[] args) { _show = show; _args = args; ShutdownMode = ShutdownMode.OnExplicitShutdown; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (_, x) =>
            {
                Log.Write("ui: " + x.Exception);
                x.Handled = true;
                if (_errors++ < 2 && !_args.Contains("--shots")) Dialog.Info("PC Pulse", L.T("Произошла ошибка, подробности в журнале pcpulse.log:\n", "An error occurred, see pcpulse.log:\n") + x.Exception.Message);
            };
            AppDomain.CurrentDomain.UnhandledException += (_, x) => Log.Write("fatal: " + x.ExceptionObject);

            using (var s = typeof(App).Assembly.GetManifestResourceStream("Theme.xaml"))
                Resources.MergedDictionaries.Add(PrepareTheme(s));

            var i = Array.IndexOf(_args, "--data");
            var dir = i >= 0 && i + 1 < _args.Length ? Path.GetFullPath(_args[i + 1])
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCPulse");
            _engine = new Engine(dir, Dispatcher);
            var st = _engine.Settings;
            L.En = st.Language == "en";
            Dialog.AnimationsOn = st.Animations;
            var shots = Array.IndexOf(_args, "--shots");
            var shotsDir = shots >= 0 && shots + 1 < _args.Length ? Path.GetFullPath(_args[shots + 1]) : null;
            Theme.NewYear = _args.Contains("--purple") ? false : st.NewYear;
            Theme.AcrylicAllowed = shotsDir == null;
            Theme.Apply(st);
            if (shotsDir != null) st.StorageNoticeShown = true;

            _window = new MainWindow(_engine);
            MainWindow = _window;
            _window.Go("home");
            _window.OverlayToggled += ShowOverlay;
            _window.SettingsChanged += BuildTray;
            BuildTray();
            _window.HiddenFirstTime += () => Toast.Show(L.T("PC Pulse продолжает работать", "PC Pulse is still running"),
                L.T("Он в трее у часов. Дважды щёлкните значок, чтобы открыть.", "It is in the tray near the clock. Double-click the icon to open it."),
                L.T("Выйти совсем", "Quit"), () => { _window.ReallyExit = true; Shutdown(); }, L.T("Понятно", "Got it"));

            _engine.Tick += OnTick;
            _engine.SessionStarted += g => { if (st.NotifySessionStart) Toast.Show(L.T("Запись началась", "Recording started"), g.Name); };
            _engine.SessionEnded += OnSessionEnded;
            _engine.Unusual += m => Toast.Show(L.T("Необычная нагрузка", "Unusual load"), m, L.T("Диспетчер задач", "Task manager"), () => { _window.ShowFromTray(); _window.Go("tasks"); }, L.T("Закрыть", "Dismiss"));
            _engine.Start();

            if (shotsDir != null) { _window.Show(); TakeShots(shotsDir); return; }
            Shortcuts.UpdateIcons(dir);

            var thread = new Thread(() => { while (_show.WaitOne()) Dispatcher.BeginInvoke(() => _window.ShowFromTray()); }) { IsBackground = true };
            thread.Start();
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, x) =>
            {
                if (st.Theme == "auto" && x.Category == Microsoft.Win32.UserPreferenceCategory.General) Dispatcher.BeginInvoke(() => { bool was = Theme.IsDark; Theme.Apply(st); if (was != Theme.IsDark) _window.Rebuild(); });
            };

            bool auto = _args.Contains("--autostart");
            if (!(auto && st.StartMinimized)) _window.Show();
            if (st.Overlay) ShowOverlay(true);

            if (!st.StorageNoticeShown && _window.IsVisible)
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
                {
                    Dialog.Info(L.T("Об истории", "About history"),
                        L.T("PC Pulse автоматически сохраняет историю игровых сессий. Со временем она может занимать дополнительное место на локальном диске.\n\nВы можете очистить историю в любой момент. Обратите внимание: удалённые данные не будут учитываться в будущих итогах года.",
                            "PC Pulse automatically saves your game session history. Over time it can take extra space on your local disk.\n\nYou can clear it at any time. Note: deleted data will not count toward future year reviews."),
                        L.T("Понятно", "Got it"));
                    st.StorageNoticeShown = true; _engine.SaveSettings();
                });

            _recapTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            _recapTimer.Tick += (_, _) => { _recapTimer.Interval = TimeSpan.FromHours(1); OfferRecap(); };
            _recapTimer.Start();
        }

        /// <summary>Самопроверка для сборочного сервера: открывает все страницы и сохраняет их картинками.</summary>
        async void TakeShots(string dir)
        {
            int code = 0;
            try
            {
                Directory.CreateDirectory(dir);
                await System.Threading.Tasks.Task.Delay(3000);
                foreach (var page in new[] { "home", "tasks", "games", "analysis", "compat", "history", "year", "settings", "about", "updates" })
                {
                    _window.Go(page);
                    await System.Threading.Tasks.Task.Delay(2200);
                    var root = (FrameworkElement)_window.Content;
                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    var dv = new System.Windows.Media.DrawingVisual();
                    using (var dc = dv.RenderOpen()) dc.DrawRectangle(Theme.B("Bg"), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                    bmp.Render(dv); bmp.Render(root);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using var f = File.Create(Path.Combine(dir, (Theme.NewYear ? "newyear-" : "purple-") + page + ".png"));
                    enc.Save(f);
                }
                if (_errors > 0) code = 2;
            }
            catch (Exception e) { Log.Write("shots: " + e); code = 1; }
            Shutdown(code);
        }

        static ResourceDictionary PrepareTheme(Stream s) => (ResourceDictionary)XamlReader.Load(s);

        public void Restart()
        {
            var i = Array.IndexOf(_args, "--data");
            var p = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false };
            if (i >= 0 && i + 1 < _args.Length) { p.ArgumentList.Add("--data"); p.ArgumentList.Add(Path.GetFullPath(_args[i + 1])); }
            p.ArgumentList.Add("--restart");
            _window.ReallyExit = true;
            try { System.Diagnostics.Process.Start(p); }
            catch (Exception e) { Log.Write("restart: " + e); Dialog.Info("PC Pulse", e.Message); return; }
            Shutdown();
        }

        void OnTick(Sample s)
        {
            var rec = _engine.Active;
            _overlay?.Update(s, rec?.DurationSec);
            var tip = $"PC Pulse · CPU {s.Cpu:0}% · RAM {s.Ram:0}%" + (rec != null ? " · REC" : "");
            if (_tray != null) _tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        void OnSessionEnded(Session s)
        {
            if (s == null) return;
            _window.LastUnsaved = _engine.Settings.SaveHistory ? null : s;
            var st = _engine.Settings;
            void Open() { _window.ShowFromTray(); _window.Go("results", s.Id); }
            if (st.AutoResults)
                Toast.Show(L.T("Игровая сессия завершена! Хотите посмотреть результаты?", "Game session finished! See the results?"), $"{s.GameName} · {Fmt.Dur(s.DurationSec)}",
                    L.T("Посмотреть результаты", "View results"), Open, L.T("Позже", "Later"));
            else if (st.NotifySessionEnd)
                Toast.Show(L.T("Сессия сохранена", "Session saved"), $"{s.GameName} · {Fmt.Dur(s.DurationSec)}");
        }

        void OfferRecap()
        {
            var st = _engine.Settings;
            if (!st.AutoYear || _engine.Active != null) return;
            // не отвлекаем во время полноэкранных программ и презентаций
            try { if (Native.SHQueryUserNotificationState(out var state) == 0 && state != 5) return; } catch { }
            var now = DateTime.Now;
            DateTime from, to;
            if (st.YearPeriod == "month")
            {
                var first = new DateTime(now.Year, now.Month, 1);
                if (now.Day > 7) return;
                from = first.AddMonths(-1); to = first;
            }
            else
            {
                if (now.Month == 12 && now.Day >= 20) from = new DateTime(now.Year, 1, 1);
                else if (now.Month == 1) from = new DateTime(now.Year - 1, 1, 1);
                else return;
                to = from.AddYears(1);
            }
            var key = st.YearPeriod + from.ToString("yyyy-MM");
            if (st.LastRecapOffered == key) return;
            var y = YearSummary.Build(_engine.History.All(), from, to, st);
            if (y.Sessions == 0) return;
            st.LastRecapOffered = key; _engine.SaveSettings();
            Toast.Show(L.T("Ваши итоги готовы", "Your review is ready"), y.Incomplete.Count > 0 ? L.T("Статистика неполная: ", "Incomplete: ") + string.Join(", ", y.Incomplete) : L.T($"Сессий за период: {y.Sessions}", $"{y.Sessions} sessions"),
                L.T("Посмотреть", "Watch"), () => new YearWindow(y, st.Animations).ShowDialog(), L.T("Позже", "Later"));
        }

        void ShowOverlay(bool on)
        {
            if (on && _overlay == null)
            {
                _overlay = new Overlay(_engine.Settings);
                _overlay.HideRequested += () => _window.SetOverlay(false);
                _overlay.Show();
                if (_engine.Last != null) _overlay.Update(_engine.Last, _engine.Active?.DurationSec);
            }
            else if (!on && _overlay != null) { _overlay.Close(); _overlay = null; _engine.SaveSettings(); }
        }

        void BuildTray()
        {
            if (_tray == null)
            {
                _tray = new Forms.NotifyIcon { Text = "PC Pulse", Visible = true };
                try
                {
                    var info = GetResourceStream(new Uri("pack://application:,,,/Assets/" + Theme.IconName + ".ico"));
                    using var s = info.Stream;
                    _tray.Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
                }
                catch (Exception e) { Log.Write("tray icon: " + e.Message); _tray.Icon = System.Drawing.SystemIcons.Application; }
                _tray.DoubleClick += (_, _) => _window.ShowFromTray();
            }
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add(L.T("Открыть PC Pulse", "Open PC Pulse"), null, (_, _) => _window.ShowFromTray());
            menu.Items.Add(L.T("Мини-режим: вкл/выкл", "Toggle mini mode"), null, (_, _) => _window.SetOverlay(!_engine.Settings.Overlay));
            menu.Items.Add(L.T("Выход", "Exit"), null, (_, _) => { _window.ReallyExit = true; Shutdown(); });
            var old = _tray.ContextMenuStrip; _tray.ContextMenuStrip = menu; old?.Dispose();
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            // выключение или выход из Windows: успеваем сохранить сессию
            base.OnSessionEnding(e);
            _engine?.Dispose(); _engine = null;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _engine?.Dispose(); _engine = null;
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            base.OnExit(e);
        }
    }

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            using var mutex = new Mutex(false, @"Local\PCPulse.SingleInstance");
            bool first;
            try { first = mutex.WaitOne(args.Contains("--restart") ? 15000 : 0); }
            catch (AbandonedMutexException) { first = true; }
            if (args.Contains("--shots")) first = true;
            using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PCPulse.Show");
            if (!first) { show.Set(); return 0; }
            return new App(show, args).Run();
        }
    }
}
