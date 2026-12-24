using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace PCPulse.UI
{
    public class YearPage : PageBase
    {
        public YearPage(MainWindow m) : base(m) { Render(); }
        public override void OnDataChanged() => Render();

        void Render()
        {
            var all = E.History.All();
            var years = all.Select(s => s.Start.Year).Append(DateTime.Now.Year).Distinct().OrderByDescending(x => x).ToList();
            var body = Ui.Stack(Ui.H1(L.T("Итоги года", "Year in review")), Ui.Muted(L.T("Ваш игровой год в виде полноэкранной презентации", "Your gaming year as a full-screen show"), 13, 0, 14));
            foreach (var year in years)
            {
                var sum = YearSummary.Build(all, new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), E.Settings);
                var info = Ui.Stack(Ui.Text(year.ToString(), 30, "Text", true),
                    Ui.Muted(sum.Sessions == 0 ? L.T("Игровых сессий пока нет", "No sessions yet") : L.T($"Сессий: {sum.Sessions} · игр: {sum.Games} · часов: {sum.Hours:0.#}", $"{sum.Sessions} sessions · {sum.Games} games · {sum.Hours:0.#} h"), 13.5, 2),
                    year == DateTime.Now.Year && DateTime.Now < new DateTime(year, 12, 31) ? Ui.Muted(L.T("Год ещё не закончился — это промежуточные итоги.", "The year isn't over yet: interim results."), 12, 4) : null,
                    sum.Incomplete.Count > 0 ? Ui.Text(L.T("Статистика неполная: ", "Statistics are incomplete: ") + string.Join(", ", sum.Incomplete) + ".", 12, "Warn", false, 4) : null);
                var btn = Ui.Button(L.T("Смотреть", "Watch"), () => Open(sum), true);
                btn.IsEnabled = sum.Sessions > 0; btn.VerticalAlignment = VerticalAlignment.Center;
                var row = new DockPanel(); DockPanel.SetDock(btn, Dock.Right); row.Children.Add(btn); row.Children.Add(info);
                body.Children.Add(Ui.Card(row, 22));
            }
            var month = DateTime.Today.AddDays(1 - DateTime.Today.Day);
            var ms = YearSummary.Build(all, month, month.AddMonths(1), E.Settings);
            var mb = Ui.Button(L.T("Итоги этого месяца", "This month's review"), () => Open(ms)); mb.IsEnabled = ms.Sessions > 0; mb.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(mb);
            Content = Ui.Scroll(body);
        }

        void Open(YearSummary s) => new YearWindow(s, E.Settings.Animations).ShowDialog();
    }

    public class YearWindow : Window
    {
        readonly YearSummary _y;
        readonly bool _anim;
        readonly List<Func<FrameworkElement>> _slides = new();
        readonly ContentControl _stage = new() { HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Focusable = false };
        readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        readonly Button _prev, _next;
        readonly string _period;
        int _i;

        static SolidColorBrush Rgb(byte r, byte g, byte b, byte a = 255) => new(Color.FromArgb(a, r, g, b));
        static Color[] Tints => Theme.NewYear
            ? new[] { Color.FromRgb(224, 52, 64), Color.FromRgb(36, 168, 88), Color.FromRgb(240, 188, 66), Color.FromRgb(196, 30, 70), Color.FromRgb(20, 130, 90) }
            : new[] { Color.FromRgb(168, 85, 247), Color.FromRgb(201, 162, 255), Color.FromRgb(139, 92, 246), Color.FromRgb(217, 70, 239), Color.FromRgb(109, 114, 246) };
        readonly GradientStop _tint;
        readonly Polyline _pulse = new() { StrokeThickness = 3, Opacity = 0.55, IsHitTestVisible = false };

        public YearWindow(YearSummary y, bool animations)
        {
            _y = y; _anim = animations;
            _period = y.To - y.From > TimeSpan.FromDays(40) ? L.T("год", "year") : L.T("месяц", "month");
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowState = WindowState.Maximized; ShowInTaskbar = true;
            Title = "PC Pulse"; Icon = Ui.Logo(); FontFamily = Theme.Font; Foreground = Brushes.White;
            var owner = Application.Current.MainWindow;
            if (owner != null && owner.IsVisible) Owner = owner;

            _tint = new GradientStop(Tints[0], 0);
            var bg = new RadialGradientBrush { Center = new Point(0.5, 1.15), GradientOrigin = new Point(0.5, 1.15), RadiusX = 1.0, RadiusY = 0.95 };
            _tint.Color = Color.FromArgb(120, Tints[0].R, Tints[0].G, Tints[0].B);
            bg.GradientStops.Add(_tint); bg.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));

            var root = new Grid { Background = Theme.NewYear ? Rgb(14, 10, 13) : Rgb(13, 9, 22) };
            root.Children.Add(new Rectangle { Fill = bg });
            root.Children.Add(_pulse);
            root.Children.Add(_stage);

            var top = new DockPanel { Height = 48, VerticalAlignment = VerticalAlignment.Top, Background = Rgb(0, 0, 0, 60), LastChildFill = false };
            top.Children.Add(new Image { Source = Ui.Logo(), Width = 24, Height = 24, Margin = new Thickness(16, 0, 10, 0) });
            top.Children.Add(new TextBlock { Text = L.T($"PC Pulse · Итоги: {_period}", $"PC Pulse · {_period} in review"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            var exit = Ui.Button(L.T("Выйти из презентации", "Exit show"), Close); exit.Margin = new Thickness(0, 7, 12, 7); DockPanel.SetDock(exit, Dock.Right); Dark(exit); top.Children.Add(exit);
            root.Children.Add(top);

            _prev = Ui.Button(L.T("‹ Назад", "‹ Back"), () => Go(_i - 1)); Dark(_prev);
            _next = Ui.Button(L.T("Дальше ›", "Next ›"), () => Go(_i + 1)); Dark(_next);
            var nav = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(40, 0, 40, 30), LastChildFill = true };
            DockPanel.SetDock(_prev, Dock.Left); nav.Children.Add(_prev);
            DockPanel.SetDock(_next, Dock.Right); nav.Children.Add(_next);
            _dots.VerticalAlignment = VerticalAlignment.Center; nav.Children.Add(_dots);
            root.Children.Add(nav);
            var st = (Application.Current.MainWindow as MainWindow)?.Engine.Settings;
            if (Theme.NewYear && animations && st != null && (st.Snow || st.Garland))
            {
                var decor = new Decor { Snow = st.Snow, Garland = st.Garland, Amount = st.SnowAmount, GarlandTop = 48 };
                root.Children.Add(decor);
                PreviewMouseMove += (_, e) => decor.Brush(e.GetPosition(decor));
            }
            Content = root;

            BuildSlides();
            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Right) Go(_i + 1);
                else if (e.Key == Key.Left) Go(_i - 1);
            };
            SizeChanged += (_, _) => DrawPulse();
            Loaded += (_, _) =>
            {
                if (_anim) root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)));
                Go(0);
            };
        }

        static void Dark(Button b) { b.Background = Rgb(255, 255, 255, 22); b.BorderBrush = Rgb(255, 255, 255, 50); b.Foreground = Brushes.White; }

        void DrawPulse()
        {
            double w = ActualWidth, h = ActualHeight, mid = h * 0.82;
            var pts = new PointCollection();
            for (double x = 0; x <= w; x += 220)
                foreach (var (dx, dy) in new[] { (0, 0), (80, 0), (95, -18), (110, 0), (125, 14), (140, -70), (155, 38), (170, 0), (200, -10) })
                    pts.Add(new Point(x + dx, mid + dy));
            _pulse.Points = pts;
            if (!_anim) return;
            _pulse.StrokeDashArray = new DoubleCollection { 90, 40 };
            _pulse.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(130, 0, TimeSpan.FromSeconds(3)) { RepeatBehavior = RepeatBehavior.Forever });
        }

        static TextBlock T(string s, double size, byte alpha = 255, bool bold = false) => new()
        {
            Text = s, FontSize = size, Foreground = Rgb(255, 255, 255, alpha), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(0, 6, 0, 6)
        };

        TextBlock Count(double value, string format, double size = 120)
        {
            var t = T(value.ToString(format, L.Culture), size, 255, true);
            if (!_anim || value <= 0) return t;
            t.Text = "0";
            var sw = new Stopwatch();
            void Step(object s, EventArgs e)
            {
                double p = Math.Min(1, sw.Elapsed.TotalSeconds / 1.4), eased = 1 - Math.Pow(1 - p, 3);
                t.Text = (value * eased).ToString(format, L.Culture);
                if (p >= 1) CompositionTarget.Rendering -= Step;
            }
            t.Loaded += (_, _) => { sw.Restart(); CompositionTarget.Rendering += Step; };
            t.Unloaded += (_, _) => CompositionTarget.Rendering -= Step;
            return t;
        }

        BarChart Bars(List<(string, double)> data, double width)
        {
            var c = new BarChart { Width = width, Height = 210, Data = data, Label = Rgb(255, 255, 255, 180), Margin = new Thickness(0, 24, 0, 0) };
            if (_anim) c.Loaded += (_, _) => c.BeginAnimation(BarChart.GrowProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1)) { BeginTime = TimeSpan.FromMilliseconds(300), EasingFunction = new CubicEase(), FillBehavior = FillBehavior.HoldEnd });
            return c;
        }

        static StackPanel S(params UIElement[] c) { var p = new StackPanel { MaxWidth = 880, VerticalAlignment = VerticalAlignment.Center }; foreach (var x in c) if (x != null) p.Children.Add(x); return p; }

        void BuildSlides()
        {
            _slides.Add(() =>
            {
                var start = Ui.Button(L.T("Начать", "Start"), () => Go(1), true); start.FontSize = 18; start.Padding = new Thickness(46, 13, 46, 13);
                start.HorizontalAlignment = HorizontalAlignment.Center; start.Margin = new Thickness(0, 34, 0, 0);
                return S(Ui.BigLogo(190),
                    T(_period == L.T("год", "year") ? L.T("Ваш год с PC Pulse", "Your year with PC Pulse") : L.T("Ваш месяц с PC Pulse", "Your month with PC Pulse"), 58, 255, true),
                    T(_y.From.ToString(_period == L.T("год", "year") ? "yyyy" : "MMMM yyyy", L.Culture), 22, 170),
                    _y.Incomplete.Count > 0 ? T(L.T("Статистика неполная: ", "Incomplete statistics: ") + string.Join(", ", _y.Incomplete), 14, 150) : null, start);
            });
            _slides.Add(() => S(T(L.T("Вы запускали игры", "You played"), 28), Count(_y.Sessions, "0"), T(L.T("игровых сессий", "game sessions"), 28, 190)));
            _slides.Add(() => S(T(L.T("Разных игр было запущено", "Different games launched"), 28), Count(_y.Games, "0"), T(L.T("за этот период", "in this period"), 22, 170)));
            _slides.Add(() => S(T(L.T("Главная игра", "Your top game"), 28), T(_y.TopGame, 76, 255, true), T(L.T($"{_y.TopGameHours:0.#} ч за {_y.TopGameSessions} сессий", $"{_y.TopGameHours:0.#} h in {_y.TopGameSessions} sessions"), 24, 190),
                Bars(_y.Ranking.Select(r => (r.name, r.hours)).ToList(), Math.Min(720, 160 * _y.Ranking.Count))));
            _slides.Add(() => S(T(L.T("За играми вы провели", "Time spent gaming"), 28), Count(_y.Hours, "0.#"), T(L.T("часов", "hours"), 28, 190),
                Bars(Enumerable.Range(0, 12).Select(m => (L.Culture.DateTimeFormat.GetAbbreviatedMonthName(m + 1), Math.Round(_y.MonthHours[m], 1))).ToList(), 760)));
            _slides.Add(() => S(T(L.T("Сильнее всего процессор нагружала", "Hardest on your CPU"), 28), T(_y.CpuGame, 68, 255, true), Count(_y.CpuGameAvg, "0", 90), T(L.T("% средней нагрузки CPU", "% average CPU load"), 22, 180)));
            _slides.Add(() => S(T(L.T("Больше всего памяти было занято в", "Most memory used in"), 28), T(_y.RamGame, 68, 255, true), Count(_y.RamGameAvg, "0", 90), T(L.T("% оперативной памяти в среднем (вся система)", "% RAM on average (whole system)"), 22, 180)));
            _slides.Add(() => S(T(L.T("Самая долгая сессия", "Longest session"), 28), T(Fmt.Dur(_y.Longest.DurationSec), 80, 255, true), T(_y.Longest.GameName, 30), T(Fmt.Date(_y.Longest.Start), 20, 170)));
            _slides.Add(() => S(T(L.T("Компьютер работал с высокой нагрузкой", "High-load sessions"), 28), Count(_y.HighLoadSessions, "0"), T(L.T("раз (сессии, где высокая нагрузка заняла больше четверти времени)", "sessions with high load over a quarter of the time"), 20, 180), T(L.T($"Всего под высокой нагрузкой: {_y.HighLoadHours:0.#} ч", $"{_y.HighLoadHours:0.#} h under high load in total"), 20, 170)));
            _slides.Add(() => S(T(L.T("PC Pulse проанализировал", "PC Pulse analyzed"), 28), Count(_y.Sessions, "0"), T(L.T("игровых сессий", "game sessions"), 28, 190), T(L.T("Всё посчитано на вашем компьютере, без отправки данных.", "Everything was computed on your PC. Nothing was sent anywhere."), 18, 160)));
            _slides.Add(() =>
            {
                var again = Ui.Button(L.T("Посмотреть ещё раз", "Watch again"), () => Go(0)); Dark(again);
                var back = Ui.Button(L.T("Вернуться в приложение", "Back to the app"), Close, true);
                back.Margin = new Thickness(12, 0, 0, 0);
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 30, 0, 0), Children = { again, back } };
                var cards = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 22, 0, 10) };
                foreach (var (label, value) in new[] { (L.T("Сессий", "Sessions"), _y.Sessions.ToString()), (L.T("Игр", "Games"), _y.Games.ToString()), (L.T("Часов", "Hours"), _y.Hours.ToString("0.#", L.Culture)), (L.T("Главная игра", "Top game"), _y.TopGame) })
                    cards.Children.Add(new Border { Background = Rgb(255, 255, 255, 20), CornerRadius = new CornerRadius(14), Padding = new Thickness(24, 12, 24, 12), Margin = new Thickness(6), Child = S(T(value, 28, 255, true), T(label, 13, 170)) });
                return S(T(L.T("Общий итог", "The big picture"), 24, 180), cards,
                    T(L.T($"Вот таким был ваш {_period} с PC Pulse! Спасибо, что следили за производительностью своего компьютера.", $"That was your {_period} with PC Pulse! Thanks for keeping an eye on your PC."), 30, 255, true),
                    _y.Incomplete.Count > 0 ? T(L.T("Статистика неполная: ", "Incomplete statistics: ") + string.Join(", ", _y.Incomplete), 14, 150) : null, row);
            });
        }

        void Go(int i)
        {
            if (i < 0 || i >= _slides.Count) return;
            int dir = i >= _i ? 1 : -1;
            _i = i;
            var slide = _slides[i]();
            slide.Margin = new Thickness(40, 60, 40, 90);
            // Viewbox уменьшает слайд на маленьких экранах
            _stage.Content = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = slide };
            if (_anim)
            {
                var tr = new TranslateTransform();
                slide.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(90 * dir, 0, TimeSpan.FromMilliseconds(550)) { EasingFunction = new QuinticEase() });
                slide.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(550)));
                int n = 0;
                foreach (UIElement c in ((StackPanel)slide).Children)
                {
                    c.Opacity = 0;
                    c.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { BeginTime = TimeSpan.FromMilliseconds(160 * n++) });
                }
                var t = Tints[i % Tints.Length];
                _tint.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(120, t.R, t.G, t.B), TimeSpan.FromMilliseconds(800)));
            }
            _pulse.Stroke = new SolidColorBrush(Tints[i % Tints.Length]);
            _prev.Visibility = i > 0 ? Visibility.Visible : Visibility.Hidden;
            _next.Visibility = i > 0 && i < _slides.Count - 1 ? Visibility.Visible : Visibility.Hidden;
            _dots.Children.Clear();
            for (int k = 1; k < _slides.Count; k++)
                _dots.Children.Add(new Border { Width = k == i ? 26 : 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Rgb(255, 255, 255, (byte)(k == i ? 230 : 70)), Margin = new Thickness(3, 0, 3, 0) });
        }
    }
}
