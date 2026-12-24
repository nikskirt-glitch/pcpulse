using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace PCPulse.UI
{
    public static class Autostart
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static void Set(bool on)
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            if (on) k.SetValue("PCPulse", "\"" + Environment.ProcessPath + "\" --autostart");
            else k.DeleteValue("PCPulse", false);
        }
        public static bool Enabled
        {
            get { try { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue("PCPulse") != null; } catch { return false; } }
        }
    }

    public class SettingsPage : PageBase
    {
        public SettingsPage(MainWindow m) : base(m)
        {
            var s = E.Settings;
            void Save() => E.SaveSettings();
            void Apply() { Save(); Main.Rebuild(); }
            CheckBox T(string ru, string en, bool v, Action<bool> set, string hint = null) => Ui.Toggle(L.T(ru, en), hint, v, x => { set(x); Save(); });
            Border Section(string title, params UIElement[] items) => Ui.Card(Ui.Stack(new UIElement[] { Ui.H2(title) }.Concat(items).ToArray()), 18);

            var accents = new[] { "", "#8B5CF6", "#C084FC", "#D946EF", "#6D72F6" };
            var swatches = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var hex in accents)
            {
                var color = (Color)ColorConverter.ConvertFromString(hex == "" ? "#A855F7" : hex);
                var b = Ui.Button(s.PurpleAccent == hex ? "✓" : "", () => { s.PurpleAccent = hex; Apply(); });
                b.Width = b.Height = 30; b.Padding = new Thickness(0); b.Margin = new Thickness(6, 0, 0, 0); b.Background = new SolidColorBrush(color); b.Foreground = Brushes.White; b.HorizontalContentAlignment = HorizontalAlignment.Center;
                swatches.Children.Add(b);
            }

            void Look() { Save(); Main.ApplyLook(); }
            CheckBox V(string ru, string en, bool v, Action<bool> set, string hint = null) => Ui.Toggle(L.T(ru, en), hint, v, x => { set(x); Look(); });
            FrameworkElement Range(string ru, string en, int value, Action<int> set)
            {
                var sl = new Slider { Minimum = 0, Maximum = 100, Value = value, Width = 220, IsSnapToTickEnabled = true, TickFrequency = 5, VerticalAlignment = VerticalAlignment.Center };
                sl.ValueChanged += (_, e) => { set((int)e.NewValue); Theme.Apply(s); };
                sl.PreviewMouseLeftButtonUp += (_, _) => Look();
                sl.KeyUp += (_, _) => Look();
                sl.LostMouseCapture += (_, _) => Look();
                return Ui.Field(L.T(ru, en), sl);
            }

            var restart = Ui.Button(L.T("Перезапустить сейчас", "Restart now"), () => ((App)Application.Current).Restart(), true);
            restart.HorizontalAlignment = HorizontalAlignment.Left;
            restart.Visibility = s.NewYear != Theme.NewYear ? Visibility.Visible : Visibility.Collapsed;
            var style = Ui.Toggle(L.T("Новогодний стиль", "New Year style"),
                L.T("Требуется перезапуск. Включён: красно-зелёный дизайн и новогодний логотип. Выключен: фиолетовый дизайн и обычный логотип.",
                    "Needs a restart. On: red-green design and the holiday logo. Off: purple design and the regular logo."),
                s.NewYear, x => { s.NewYear = x; Save(); restart.Visibility = x != Theme.NewYear ? Visibility.Visible : Visibility.Collapsed; });

            var keep = new[] { 0, 30, 90, 180, 365 };
            var rates = new[] { 500, 1000, 2000, 5000 };
            var sizeInfo = Ui.Muted("", 12.5, 4, 8);
            void Size() => sizeInfo.Text = L.T($"Занято на диске: история {Fmt.Size(E.History.SizeBytes)}, статистика ПК {Fmt.Size(E.Usage.SizeBytes)}\nПапка: {E.DataDir}", $"On disk: history {Fmt.Size(E.History.SizeBytes)}, PC stats {Fmt.Size(E.Usage.SizeBytes)}\nFolder: {E.DataDir}");
            Size();

            var body = Ui.Stack(Ui.H1(L.T("Настройки", "Settings")),
                Section(L.T("Стиль", "Style"), style, restart),
                Theme.NewYear ? Section(L.T("Новогоднее настроение", "Holiday mood"),
                    Ui.Muted(L.T("Внимание: снег и украшения немного нагружают процессор и видеокарту, и это видно в показателях PC Pulse.", "Note: snow and decorations add a little CPU and GPU load, which shows up in PC Pulse readings."), 12.5, 0, 6),
                    V("Снег и сугробы", "Snow and snowdrifts", s.Snow, x => s.Snow = x, L.T("Сугробы внизу окна разгребаются движением мышки.", "Brush the snowdrifts away with the mouse.")),
                    V("Гирлянда с игрушками", "Garland with toys", s.Garland, x => s.Garland = x),
                    V("Останавливать снег во время игры", "Freeze snow while gaming", s.SnowPauseInGame, x => s.SnowPauseInGame = x),
                    Ui.Field(L.T("Количество снега", "Amount of snow"), Ui.Combo(new[] { L.T("Мало", "Light"), L.T("Средне", "Medium"), L.T("Много", "Heavy") }, s.SnowAmount, i => { s.SnowAmount = i; Look(); }))) : null,
                Section(L.T("Стекло", "Glass"),
                    V("Стеклянный интерфейс", "Glass interface", s.Glass, x => s.Glass = x),
                    Range("Прозрачность", "Transparency", s.GlassTransparency, x => s.GlassTransparency = x),
                    Range("Яркость бликов", "Highlight strength", s.GlassShine, x => s.GlassShine = x),
                    Theme.AcrylicSupported
                        ? V("Размывать то, что за окном", "Blur what is behind the window", s.GlassDesktop, x => s.GlassDesktop = x, L.T("Если в Windows выключены эффекты прозрачности, размытия не будет.", "No blur if Windows transparency effects are off."))
                        : Ui.Muted(L.T("Размытие рабочего стола за окном доступно только в Windows 11 22H2 и новее.", "Blurring the desktop behind the window needs Windows 11 22H2 or later."), 12.5)),
                Section(L.T("Внешний вид", "Appearance"),
                    Ui.Field(L.T("Тема", "Theme"), Ui.Combo(new[] { L.T("Тёмная", "Dark"), L.T("Светлая", "Light"), L.T("Автоматическая", "Automatic") }, s.Theme == "light" ? 1 : s.Theme == "auto" ? 2 : 0, i => { s.Theme = i == 1 ? "light" : i == 2 ? "auto" : "dark"; Apply(); })),
                    Ui.Field(L.T("Размер интерфейса", "Interface size"), Ui.Combo(new[] { "100 %", "110 %", "120 %", "130 %" }, Math.Clamp((s.UiScale - 100) / 10, 0, 3), i => { s.UiScale = 100 + i * 10; Look(); })),
                    Theme.NewYear ? null : Ui.Field(L.T("Оттенок фиолетового", "Purple shade"), swatches),
                    T("Анимации интерфейса", "Interface animations", s.Animations, x => { s.Animations = x; Dialog.AnimationsOn = x; })),
                Section(L.T("Мониторинг", "Monitoring"),
                    Ui.Field(L.T("Частота обновления", "Update interval"), Ui.Combo(new[] { L.T("0,5 секунды", "0.5 s"), L.T("1 секунда", "1 s"), L.T("2 секунды", "2 s"), L.T("5 секунд", "5 s") }, Math.Max(0, Array.IndexOf(rates, s.UpdateMs)), i => { s.UpdateMs = rates[i]; Save(); })),
                    T("Показывать температуру", "Show temperatures", s.ShowTemps, x => s.ShowTemps = x),
                    T("Показывать графики", "Show graphs", s.ShowGraphs, x => s.ShowGraphs = x),
                    T("Температура процессора из LibreHardwareMonitor", "CPU temperature from LibreHardwareMonitor", s.ReadExternalSensors, x => s.ReadExternalSensors = x,
                        L.T("Windows не отдаёт этот датчик обычным программам. Запустите LibreHardwareMonitor и включите в нём Options → Remote Web Server (порт 8085).", "Windows hides this sensor from normal apps. Run LibreHardwareMonitor and enable Options → Remote Web Server (port 8085).")),
                    T("Автоматический мониторинг игр", "Monitor games automatically", s.AutoMonitorGames, x => { s.AutoMonitorGames = x; if (!x) s.RecordingDisabled.Add(DateTime.Now); }),
                    T("Уведомления о необычной нагрузке", "Unusual load alerts", s.NotifyUnusualLoad, x => s.NotifyUnusualLoad = x),
                    T("Мини-режим поверх окон", "Mini overlay", s.Overlay, x => Main.SetOverlay(x), L.T("Поверх игр в эксклюзивном полноэкранном режиме может быть не виден.", "May not show over exclusive fullscreen games."))),
                Section(L.T("Игры", "Games"),
                    T("Автоматическое определение игр", "Detect games automatically", s.AutoDetectGames, x => s.AutoDetectGames = x),
                    Ui.Row(Ui.Button(L.T("Добавить игру вручную…", "Add a game…"), () => Main.Go("games"))),
                    T("Автоматически показывать итоги после игры", "Offer results after a game", s.AutoResults, x => s.AutoResults = x),
                    Ui.Field(L.T("Не записывать сессии короче", "Skip sessions shorter than"), Ui.Combo(new[] { L.T("10 секунд", "10 s"), L.T("30 секунд", "30 s"), L.T("2 минуты", "2 min") }, s.MinSessionSec <= 10 ? 0 : s.MinSessionSec <= 30 ? 1 : 2, i => { s.MinSessionSec = new[] { 10, 30, 120 }[i]; Save(); }))),
                Section(L.T("Уведомления", "Notifications"),
                    T("О начале записи игры", "When recording starts", s.NotifySessionStart, x => s.NotifySessionStart = x),
                    T("О завершении игры", "When a game ends", s.NotifySessionEnd, x => s.NotifySessionEnd = x),
                    T("Автоматические итоги", "Automatic reviews", s.AutoYear, x => s.AutoYear = x, L.T("Уведомление в конце периода. Презентация сама не открывается.", "A notification at the end of the period. The show never opens by itself.")),
                    Ui.Field(L.T("Период итогов", "Review period"), Ui.Combo(new[] { L.T("Год", "Year"), L.T("Месяц", "Month") }, s.YearPeriod == "month" ? 1 : 0, i => { s.YearPeriod = i == 1 ? "month" : "year"; Save(); }))),
                Section(L.T("История", "History"),
                    T("Автоматическое сохранение", "Save automatically", s.SaveHistory, x => { s.SaveHistory = x; if (!x) s.RecordingDisabled.Add(DateTime.Now); }),
                    Ui.Field(L.T("Хранить записи", "Keep records"), Ui.Combo(new[] { L.T("Всегда", "Forever"), L.T("30 дней", "30 days"), L.T("90 дней", "90 days"), L.T("180 дней", "180 days"), L.T("1 год", "1 year") }, Math.Max(0, Array.IndexOf(keep, s.KeepDays)), i =>
                    {
                        int days = keep[i];
                        if (days > 0 && E.History.All().Any(x => x.Start < DateTime.Now.AddDays(-days)) && !Dialog.Confirm(L.T("Удалить старые записи?", "Delete old records?"), L.T("Записи старше выбранного срока будут удалены.", "Older records will be deleted."), L.T("Удалить", "Delete"))) { Main.Go("settings"); return; }
                        s.KeepDays = days;
                        if (E.History.Trim(days) > 0) s.HistoryDeletions.Add(DateTime.Now);
                        Save(); Size();
                    })),
                    sizeInfo,
                    Ui.Row(Ui.Button(L.T("Очистить историю", "Clear history"), () => HistoryPage.Clear(E, Size)), Ui.Button(L.T("Открыть папку данных", "Open data folder"), () => Process.Start("explorer.exe", "\"" + E.DataDir + "\"")))),
                Section(L.T("Запуск", "Startup"),
                    Ui.Toggle(L.T("Запускать вместе с Windows", "Start with Windows"), null, Autostart.Enabled, x => { try { Autostart.Set(x); s.Autostart = x; Save(); } catch (Exception e) { Dialog.Info("PC Pulse", e.Message); } }),
                    T("Крестик прячет в трей", "Close button hides to tray", s.MinimizeToTray, x => s.MinimizeToTray = x, L.T("Запись игр продолжается. «Свернуть» оставляет программу на панели задач. Выход — через меню значка у часов.", "Recording continues. Minimize keeps the app on the taskbar. Quit from the tray icon menu.")),
                    T("Запускать свёрнутым (при автозапуске)", "Start minimized (on autostart)", s.StartMinimized, x => s.StartMinimized = x)),
                Section(L.T("Дополнительно", "Advanced"),
                    Ui.Field(L.T("Язык интерфейса", "Language"), Ui.Combo(new[] { "Русский", "English" }, s.Language == "en" ? 1 : 0, i => { s.Language = i == 1 ? "en" : "ru"; Apply(); })),
                    Ui.Field(L.T("Версия приложения", "Version"), Ui.Muted(App.Version, 13.5)),
                    Ui.Row(Ui.Button(L.T("Сбросить настройки", "Reset settings"), () =>
                    {
                        if (!Dialog.Confirm(L.T("Сбросить настройки?", "Reset settings?"), L.T("История и список игр сохранятся.", "History and games are kept."), L.T("Сбросить", "Reset"))) return;
                        var fresh = new Settings { StorageNoticeShown = true, HistoryDeletions = s.HistoryDeletions, RecordingDisabled = s.RecordingDisabled };
                        foreach (var p in typeof(Settings).GetProperties()) p.SetValue(s, p.GetValue(fresh));
                        Autostart.Set(false); Main.SetOverlay(false); Apply();
                    }))));
            body.MaxWidth = 760; body.HorizontalAlignment = HorizontalAlignment.Left;
            body.Width = 760;
            Content = Ui.Scroll(body);
            SizeChanged += (_, e) => body.Width = Math.Min(760, Math.Max(300, e.NewSize.Width - 24));
        }
    }

    public class AboutPage : PageBase
    {
        public AboutPage(MainWindow m) : base(m)
        {
            var img = Ui.BigLogo(150); img.HorizontalAlignment = HorizontalAlignment.Left; img.Margin = new Thickness(0, 0, 0, 12);
            var updates = Ui.Button(L.T("Обновления", "Updates"), () => Main.Go("updates"), true);
            updates.HorizontalAlignment = HorizontalAlignment.Left; updates.Margin = new Thickness(0, 14, 0, 0);
            Content = Ui.Scroll(Ui.Stack(Ui.H1(L.T("О программе", "About")),
                Ui.Card(Ui.Stack(img, Ui.Text("PC Pulse " + App.Version, 18, "Text", true),
                    Ui.Text(L.T("Мониторинг производительности компьютера во время игр.", "PC performance monitoring for gaming."), 13.5, "Text", false, 6),
                    Ui.Muted(L.T("Работает полностью локально: без регистрации, ключей и отправки данных. Выводы строятся по правилам из базы фраз " + Phrases.TotalVariants + " вариантов и только по реальным замерам.",
                                 "Fully local: no accounts, keys or data uploads. Conclusions come from rules and a phrase base, using real measurements only."), 13, 10), updates)),
                Ui.Card(Ui.Stack(Ui.H2(L.T("Что и откуда измеряется", "Where the numbers come from")),
                    Ui.Text(L.T("CPU, диск и GPU — счётчики производительности Windows.\nПамять — GlobalMemoryStatusEx.\nТемпература и память видеокарты — драйвер WDDM (как в диспетчере задач). Не все драйверы отдают температуру.\nТемпература процессора — только при запущенном LibreHardwareMonitor.\nЕсли датчика нет, пишется «Недоступно».\nFPS программа не измеряет.",
                                "CPU, disk, GPU: Windows performance counters.\nMemory: GlobalMemoryStatusEx.\nGPU temperature and VRAM: the WDDM driver. Not every driver reports temperature.\nCPU temperature: only with LibreHardwareMonitor running.\nMissing sensors show as “Unavailable”.\nFPS is not measured."), 13)))));
        }
    }
}
