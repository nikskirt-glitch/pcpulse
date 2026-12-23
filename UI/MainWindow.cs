using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using PCPulse.Win;

namespace PCPulse.UI
{
    public abstract class PageBase : ContentControl
    {
        protected readonly MainWindow Main;
        protected Engine E => Main.Engine;
        protected PageBase(MainWindow m) { Main = m; Focusable = false; HorizontalContentAlignment = HorizontalAlignment.Stretch; VerticalContentAlignment = VerticalAlignment.Stretch; }
        public virtual void OnTick(Sample s) { }
        public virtual void OnDataChanged() { }
        public virtual void OnLeave() { }
    }

    public class MainWindow : Window
    {
        public readonly Engine Engine;
        public bool ReallyExit;
        /// <summary>Последняя сессия, если сохранение истории выключено.</summary>
        public Session LastUnsaved;
        PageBase _page;
        ContentControl _host;
        readonly Dictionary<string, Button> _nav = new();
        string _current = "home";
        Border _sessionBox; TextBlock _sessionText, _sessionName; Button _maxBtn;
        public event Action<bool> OverlayToggled;
        public event Action SettingsChanged;

        public MainWindow(Engine engine)
        {
            Engine = engine;
            Title = "PC Pulse"; Icon = Ui.Logo();
            Width = Math.Min(1220, SystemParameters.WorkArea.Width - 40);
            Height = Math.Min(780, SystemParameters.WorkArea.Height - 40);
            MinWidth = 940; MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.SingleBorderWindow;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 42, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            SourceInitialized += (_, _) =>
            {
                // скруглённые углы на Windows 11; на Windows 10 вызов просто игнорируется
                try { int v = 2; Native.DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle, 33, ref v, 4); } catch { }
            };
            Build();
            Engine.Tick += Tick;
            Engine.History.Changed += () => Dispatcher.BeginInvoke(() => _page?.OnDataChanged());
            Engine.Games.Changed += () => Dispatcher.BeginInvoke(() => { if (_current == "games") _page?.OnDataChanged(); });
        }

        public void Rebuild()
        {
            Theme.Apply(Engine.Settings);
            L.En = Engine.Settings.Language == "en";
            Dialog.AnimationsOn = Engine.Settings.Animations;
            var page = _current;
            Build();
            Go(page);
            SettingsChanged?.Invoke();
        }

        void Build()
        {
            SetResourceReference(BackgroundProperty, "Bg");
            SetResourceReference(ForegroundProperty, "Text");
            var root = new DockPanel();

            // ---- верхняя панель ----
            var bar = new DockPanel { Height = 42, LastChildFill = false };
            bar.SetResourceReference(Panel.BackgroundProperty, "Side");
            var logo = new Image { Source = Ui.Logo(), Width = 22, Height = 22, Margin = new Thickness(14, 0, 9, 0) };
            bar.Children.Add(logo);
            var title = Ui.Text("PC Pulse", 13.5, "Text", true); title.VerticalAlignment = VerticalAlignment.Center; bar.Children.Add(title);
            Button Win(string glyph, string tip, Action a, bool danger = false)
            {
                var b = Ui.Button(glyph, a, false, tip);
                b.Width = 46; b.Height = 42; b.Padding = new Thickness(0); b.BorderBrush = Brushes.Transparent; b.Background = Brushes.Transparent;
                b.HorizontalContentAlignment = HorizontalAlignment.Center;
                b.FontFamily = new FontFamily("Segoe MDL2 Assets"); b.FontSize = 10;
                WindowChrome.SetIsHitTestVisibleInChrome(b, true);
                if (danger) { b.MouseEnter += (_, _) => b.Background = new SolidColorBrush(Color.FromRgb(196, 43, 28)); b.MouseLeave += (_, _) => b.Background = Brushes.Transparent; }
                DockPanel.SetDock(b, Dock.Right);
                return b;
            }
            bar.Children.Add(Win("\uE8BB", L.T("Закрыть", "Close"), Close, true));
            _maxBtn = Win("\uE922", L.T("Развернуть", "Maximize"), () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            bar.Children.Add(_maxBtn);
            bar.Children.Add(Win("\uE921", L.T("Свернуть", "Minimize"), () => WindowState = WindowState.Minimized));
            DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);

            // ---- навигация ----
            var side = new DockPanel { Width = 224 };
            side.SetResourceReference(Panel.BackgroundProperty, "Side");
            _sessionName = Ui.Text("", 12.5, "Text", true); _sessionText = Ui.Muted("", 12);
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Good");
            if (Engine.Settings.Animations) dot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.25, TimeSpan.FromSeconds(1)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            head.Children.Add(dot); head.Children.Add(Ui.Muted(L.T("Идёт запись сессии", "Recording session"), 11.5));
            _sessionBox = Ui.Card(Ui.Stack(head, _sessionName, _sessionText, Ui.Button(L.T("Завершить запись", "Stop recording"), () => Engine.FinishCurrent())), 12, new Thickness(12));
            _sessionBox.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_sessionBox, Dock.Bottom); side.Children.Add(_sessionBox);

            var nav = new StackPanel { Margin = new Thickness(10, 10, 10, 0) };
            _nav.Clear();
            foreach (var (key, glyph, ru, en) in new[] {
                ("home","\uE80F","Главная","Home"), ("tasks","\uE9D9","Диспетчер задач","Task manager"), ("games","\uE7FC","Игры","Games"),
                ("analysis","\uE9D2","Анализ","Analysis"), ("compat","\uE73E","Подходит ли мой ПК?","Can my PC run it?"), ("history","\uE81C","История","History"),
                ("year","\uE734","Итоги года","Year in review"), ("settings","\uE713","Настройки","Settings"), ("about","\uE946","О программе","About") })
            {
                var icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, Width = 28, VerticalAlignment = VerticalAlignment.Center };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(icon); sp.Children.Add(new TextBlock { Text = L.T(ru, en), FontSize = 13.5 });
                var b = Ui.Button("", () => Go(key));
                b.Content = sp; b.Padding = new Thickness(12, 9, 12, 9); b.Margin = new Thickness(0, 0, 0, 3);
                b.BorderBrush = Brushes.Transparent; b.Background = Brushes.Transparent; b.HorizontalContentAlignment = HorizontalAlignment.Left;
                _nav[key] = b; nav.Children.Add(b);
            }
            side.Children.Add(nav);
            DockPanel.SetDock(side, Dock.Left); root.Children.Add(side);

            _host = new ContentControl { Margin = new Thickness(24, 18, 12, 12), Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            root.Children.Add(_host);
            var frame = new Border { Child = root };
            frame.BorderThickness = new Thickness(1); frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            Content = frame;
            Frame(frame);
        }

        void Frame(Border frame)
        {
            // развёрнутое окно без рамки выходит за край экрана на толщину рамки
            var max = WindowState == WindowState.Maximized;
            frame.Padding = new Thickness(max ? 7 : 0);
            if (_maxBtn != null) _maxBtn.Content = max ? "\uE923" : "\uE922";
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (Content is Border b) Frame(b);
            if (WindowState == WindowState.Minimized && Engine.Settings.MinimizeToTray) Hide();
        }

        public void Go(string key, object arg = null)
        {
            _page?.OnLeave();
            _current = key == "results" || key == "compare" ? "history" : key;
            foreach (var kv in _nav)
            {
                bool on = kv.Key == _current;
                if (on) kv.Value.SetResourceReference(BackgroundProperty, "AccentSoft"); else kv.Value.Background = Brushes.Transparent;
            }
            _page = key switch
            {
                "tasks" => new TasksPage(this),
                "games" => new GamesPage(this),
                "analysis" => new AnalysisPage(this),
                "compat" => new CompatPage(this),
                "history" => new HistoryPage(this),
                "results" => new ResultsPage(this, (string)arg),
                "compare" => new ComparePage(this, (string[])arg),
                "year" => new YearPage(this),
                "settings" => new SettingsPage(this),
                "about" => new AboutPage(this),
                _ => new HomePage(this)
            };
            _host.Content = _page;
            Ui.FadeIn(_page, Engine.Settings.Animations);
            if (Engine.Last != null) _page.OnTick(Engine.Last);
        }

        void Tick(Sample s)
        {
            var rec = Engine.Active;
            if (rec != null)
            {
                _sessionBox.Visibility = Visibility.Visible;
                _sessionName.Text = rec.Game.Name;
                _sessionText.Text = Fmt.Dur(rec.DurationSec);
            }
            else _sessionBox.Visibility = Visibility.Collapsed;
            if (IsVisible && WindowState != WindowState.Minimized) _page?.OnTick(s);
        }

        public void ShowFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate(); Topmost = true; Topmost = false;
        }

        public void SetOverlay(bool on) { Engine.Settings.Overlay = on; Engine.SaveSettings(); OverlayToggled?.Invoke(on); }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!ReallyExit && Engine.Settings.MinimizeToTray) { e.Cancel = true; _page?.OnLeave(); Hide(); return; }
            base.OnClosing(e);
            Application.Current.Shutdown();
        }
    }
}
