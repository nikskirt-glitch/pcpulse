using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace PCPulse.UI
{
    /// <summary>Новогодние украшения поверх окна: гирлянда с игрушками, снег и сугробы.
    /// Мышь сквозь слой проходит; сугробы очищаются движением курсора.</summary>
    public class Decor : FrameworkElement
    {
        struct Flake { public double X, Y, R, V, Phase; }
        struct Puff { public double X, Y, Vx, Vy, Life; }

        const double Step = 6, MaxDrift = 42;
        readonly Random _rnd = new();
        readonly List<Flake> _flakes = new();
        readonly List<Puff> _puffs = new();
        double[] _drift = new double[0];
        TimeSpan _last;
        double _time;
        bool _running;

        public bool Snow = true, Garland = true;
        public int Amount = 1;             // 0 мало, 1 средне, 2 много
        public double GarlandTop = 42;
        /// <summary>Во время записи игры анимация замирает, чтобы не отнимать ресурсы.</summary>
        public bool Paused;

        public Decor()
        {
            IsHitTestVisible = false;
            Loaded += (_, _) => Start();
            Unloaded += (_, _) => Stop();
            IsVisibleChanged += (_, _) => { if (IsVisible) Start(); else Stop(); };
        }

        void Start() { if (!_running) { _running = true; CompositionTarget.Rendering += Frame; } }
        void Stop() { if (_running) { _running = false; CompositionTarget.Rendering -= Frame; } }

        void Frame(object sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            double dt = (now - _last).TotalSeconds;
            if (dt < 1.0 / 31) return;            // 30 кадров в секунду достаточно
            _last = now;
            var w = Window.GetWindow(this);
            if (Paused || w == null || w.WindowState == WindowState.Minimized) return;
            Advance(Math.Min(dt, 0.1));
            InvalidateVisual();
        }

        public void Advance(double dt)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 50 || h < 50) return;
            _time += dt;
            int cols = (int)(w / Step) + 2;
            if (_drift.Length != cols) Array.Resize(ref _drift, cols);
            int want = !Snow ? 0 : (int)(w * h / 9000 * (Amount == 0 ? 0.5 : Amount == 2 ? 1.8 : 1));
            want = Math.Min(want, 260);
            while (_flakes.Count < want) _flakes.Add(NewFlake(w, _rnd.NextDouble() * h));
            if (_flakes.Count > want) _flakes.RemoveRange(want, _flakes.Count - want);
            for (int i = 0; i < _flakes.Count; i++)
            {
                var f = _flakes[i];
                f.Y += f.V * dt;
                f.X += Math.Sin(_time * 0.9 + f.Phase) * 12 * dt;
                if (f.X < 0) f.X += w; else if (f.X >= w) f.X -= w;
                int c = (int)(f.X / Step);
                if (f.Y >= h - _drift[c])
                {
                    Pile(c, f.R * 0.55);
                    f = NewFlake(w, -5);
                }
                _flakes[i] = f;
            }
            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                var p = _puffs[i];
                p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Vy += 260 * dt; p.Life -= dt * 1.6;
                if (p.Life <= 0) _puffs.RemoveAt(i); else _puffs[i] = p;
            }
        }

        Flake NewFlake(double w, double y) => new() { X = _rnd.NextDouble() * w, Y = y, R = 1.1 + _rnd.NextDouble() * 2.2, V = 26 + _rnd.NextDouble() * 46, Phase = _rnd.NextDouble() * 6.28 };

        void Pile(int c, double amount)
        {
            for (int d = -3; d <= 3; d++)
            {
                int k = c + d;
                if (k >= 0 && k < _drift.Length) _drift[k] = Math.Min(MaxDrift, _drift[k] + amount * (1 - Math.Abs(d) / 4.0));
            }
        }

        /// <summary>Курсор проходит через сугроб и разбрасывает снег.</summary>
        public void Brush(Point p)
        {
            double h = ActualHeight;
            if (_drift.Length == 0 || p.Y < h - MaxDrift - 24) return;
            double removed = 0;
            for (int k = Math.Max(0, (int)((p.X - 34) / Step)); k < _drift.Length && k * Step <= p.X + 34; k++)
            {
                double dx = (k * Step - p.X) / 34;
                double keep = Math.Max(0, h - p.Y - 8) + Math.Abs(dx) * 14;
                if (_drift[k] > keep) { removed += _drift[k] - keep; _drift[k] = keep; }
            }
            for (int i = 0; i < Math.Min(8, (int)(removed / 8)) && _puffs.Count < 120; i++)
                _puffs.Add(new Puff { X = p.X, Y = p.Y, Vx = _rnd.NextDouble() * 160 - 80, Vy = -40 - _rnd.NextDouble() * 80, Life = 1 });
            if (removed > 0) InvalidateVisual();
        }

        static readonly Brush White = Frozen(Color.FromArgb(215, 255, 255, 255));
        static readonly Brush DriftFill = Frozen(Color.FromArgb(240, 236, 242, 252));
        static readonly Brush Wire = Frozen(Color.FromRgb(46, 74, 52));
        static readonly Brush Gold = Frozen(Color.FromRgb(232, 184, 74));
        static readonly Color[] Toys = { Color.FromRgb(224, 52, 64), Color.FromRgb(36, 168, 88), Color.FromRgb(240, 188, 66), Color.FromRgb(226, 232, 240) };
        static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (Snow)
            {
                foreach (var f in _flakes) dc.DrawEllipse(White, null, new Point(f.X, f.Y), f.R, f.R);
                if (_drift.Length > 1)
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(new Point(0, h), true, true);
                        for (int k = 0; k < _drift.Length; k++) c.LineTo(new Point(k * Step, h - _drift[k]), true, true);
                        c.LineTo(new Point((_drift.Length - 1) * Step, h), false, false);
                    }
                    dc.DrawGeometry(DriftFill, null, g);
                }
                foreach (var p in _puffs) dc.DrawEllipse(White, null, new Point(p.X, p.Y), 2.5 * p.Life, 2.5 * p.Life);
            }
            if (Garland) DrawGarland(dc, w);
        }

        void DrawGarland(DrawingContext dc, double w)
        {
            const double span = 150, sag = 13;
            var pen = new Pen(Wire, 2);
            int n = (int)Math.Ceiling(w / span);
            for (int i = 0; i < n; i++)
            {
                double x = i * span;
                var g = new StreamGeometry();
                using (var c = g.Open()) { c.BeginFigure(new Point(x, GarlandTop), false, false); c.QuadraticBezierTo(new Point(x + span / 2, GarlandTop + sag * 2), new Point(x + span, GarlandTop), true, true); }
                dc.DrawGeometry(null, pen, g);
                // лампочки вдоль провода
                for (int k = 1; k <= 4; k++)
                {
                    double t = k / 5.0, lx = x + span * t, ly = GarlandTop + 4 * sag * t * (1 - t);
                    var col = Toys[(i + k) % 3];
                    double glow = 0.55 + 0.45 * Math.Sin(_time * 2.2 + (i * 5 + k) * 1.3);
                    dc.DrawEllipse(Frozen(Color.FromArgb((byte)(70 * glow), col.R, col.G, col.B)), null, new Point(lx, ly + 4), 8, 8);
                    dc.DrawEllipse(Frozen(Color.FromArgb((byte)(140 + 115 * glow), col.R, col.G, col.B)), null, new Point(lx, ly + 4), 2.6, 4);
                }
                // игрушка на нитке посередине пролёта
                double swing = Math.Sin(_time * 1.3 + i * 1.7) * 0.09;
                double len = i % 2 == 0 ? 8 : 15, top = GarlandTop + sag;
                var color = Toys[i % Toys.Length];
                dc.PushTransform(new RotateTransform(swing * 180 / Math.PI, x + span / 2, top));
                dc.DrawLine(new Pen(Gold, 1), new Point(x + span / 2, top), new Point(x + span / 2, top + len));
                var centre = new Point(x + span / 2, top + len + 9);
                dc.DrawRectangle(Gold, null, new Rect(centre.X - 3, centre.Y - 11, 6, 4));
                var ball = new RadialGradientBrush { GradientOrigin = new Point(0.32, 0.3), Center = new Point(0.4, 0.4), RadiusX = 0.7, RadiusY = 0.7 };
                ball.GradientStops.Add(new GradientStop(Colors.White, 0));
                ball.GradientStops.Add(new GradientStop(color, 0.45));
                ball.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(color.R / 2), (byte)(color.G / 2), (byte)(color.B / 2)), 1));
                dc.DrawEllipse(ball, null, centre, 8, 8);
                dc.Pop();
            }
        }
    }
}
