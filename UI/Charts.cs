using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PCPulse.UI
{
    public class ChartSeries
    {
        public string Name;
        public Color Color;
        public List<double?> Values = new();
    }

    /// <summary>Линейный график без сторонних библиотек. Разрывы там, где данных нет.</summary>
    public class LineChart : FrameworkElement
    {
        public List<ChartSeries> Series = new();
        public double Max = 100;
        public bool Grid = true, Fill = true;
        public Func<int, string> XLabel;
        public int Capacity;       // фиксированное число точек для «живых» графиков
        public string Unit = " %";
        Point? _mouse;

        public LineChart()
        {
            ClipToBounds = true;
            MouseMove += (_, e) => { if (Grid) { _mouse = e.GetPosition(this); InvalidateVisual(); } };
            MouseLeave += (_, _) => { _mouse = null; InvalidateVisual(); };
        }

        FormattedText Ft(string s, Brush b, double size = 11)
            => new(s, L.Culture, FlowDirection.LeftToRight, new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 10 || h < 10) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            double left = Grid ? 34 : 0, bottom = Grid && XLabel != null ? 18 : 0, pw = w - left, ph = h - bottom - 2;
            var line = Theme.B("Line"); var muted = Theme.B("Muted");
            double max = Max > 0 ? Max : Math.Max(1, Series.SelectMany(s => s.Values).Where(v => v.HasValue).Select(v => v.Value).DefaultIfEmpty(1).Max() * 1.15);
            if (Grid)
                for (int i = 0; i <= 4; i++)
                {
                    double y = 1 + ph * i / 4;
                    dc.DrawLine(new Pen(line, 1), new Point(left, y), new Point(w, y));
                    if (i % 2 == 0) dc.DrawText(Ft((max * (4 - i) / 4).ToString("0"), muted), new Point(4, Math.Max(0, y - 8)));
                }
            int n = Series.Count == 0 ? 0 : Series.Max(s => s.Values.Count);
            if (n == 0) return;
            int cap = Math.Max(2, Capacity > 0 ? Capacity : n);
            double X(int i) => left + pw * (i + cap - n) / (cap - 1);
            double Y(double v) => 1 + ph - Math.Max(0, Math.Min(1, v / max)) * ph;

            foreach (var s in Series)
            {
                var pen = new Pen(new SolidColorBrush(s.Color), 1.8) { LineJoin = PenLineJoin.Round };
                var seg = new List<Point>();
                void Flush()
                {
                    if (seg.Count > 1)
                    {
                        var g = new StreamGeometry();
                        using (var c = g.Open()) { c.BeginFigure(seg[0], false, false); c.PolyLineTo(seg.Skip(1).ToList(), true, true); }
                        if (Fill && Series.Count <= 1)
                        {
                            var a = new StreamGeometry();
                            using (var c = a.Open()) { c.BeginFigure(new Point(seg[0].X, 1 + ph), true, true); c.PolyLineTo(seg, false, false); c.LineTo(new Point(seg[^1].X, 1 + ph), false, false); }
                            dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(80, s.Color.R, s.Color.G, s.Color.B), Color.FromArgb(0, s.Color.R, s.Color.G, s.Color.B), 90), null, a);
                        }
                        dc.DrawGeometry(null, pen, g);
                    }
                    else if (seg.Count == 1) dc.DrawEllipse(pen.Brush, null, seg[0], 2, 2);
                    seg.Clear();
                }
                for (int i = 0; i < s.Values.Count; i++)
                {
                    var v = s.Values[i];
                    if (v.HasValue) seg.Add(new Point(X(i + n - s.Values.Count), Y(v.Value))); else Flush();
                }
                Flush();
            }
            if (Grid && XLabel != null)
            {
                dc.DrawText(Ft(XLabel(0), muted), new Point(left, h - 15));
                var mid = Ft(XLabel((n - 1) / 2), muted); dc.DrawText(mid, new Point(left + pw / 2 - mid.Width / 2, h - 15));
                var last = Ft(XLabel(n - 1), muted); dc.DrawText(last, new Point(w - last.Width, h - 15));
            }
            if (_mouse is Point m && m.X >= left)
            {
                int i = (int)Math.Round((m.X - left) / pw * (cap - 1)) - (cap - n);
                if (i < 0 || i >= n) return;
                dc.DrawLine(new Pen(muted, 1) { DashStyle = DashStyles.Dot }, new Point(X(i), 1), new Point(X(i), 1 + ph));
                var lines = new List<FormattedText>();
                if (XLabel != null) lines.Add(Ft(XLabel(i), muted));
                foreach (var s in Series)
                {
                    int j = i - (n - s.Values.Count);
                    if (j >= 0 && s.Values[j] is double v) lines.Add(Ft($"{s.Name}: {v:0.#}{Unit}", new SolidColorBrush(s.Color), 12));
                }
                if (lines.Count == 0) return;
                double bw = lines.Max(t => t.Width) + 16, bh = lines.Sum(t => t.Height) + 10;
                double bx = X(i) + 10 + bw > w ? X(i) - 10 - bw : X(i) + 10;
                dc.DrawRoundedRectangle(Theme.B("Raised"), new Pen(line, 1), new Rect(bx, 6, bw, bh), 6, 6);
                double ty = 11; foreach (var t in lines) { dc.DrawText(t, new Point(bx + 8, ty)); ty += t.Height; }
            }
        }
    }

    /// <summary>Дуговая шкала из делений с крупным значением в центре.</summary>
    public class Gauge : FrameworkElement
    {
        double? _value;
        public Color Color = Color.FromRgb(0x2F, 0x8C, 0xFF);
        public string Caption = "";
        public void Set(double? v) { _value = v; InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            double r = Math.Min(w / 2 - 2, h - 12);
            if (r < 20) return;
            var c = new Point(w / 2, r + 6);
            const int ticks = 41;
            var off = new Pen(Theme.B("Line"), 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            for (int i = 0; i < ticks; i++)
            {
                double f = i / (double)(ticks - 1), a = Math.PI * (1.08 - 1.16 * f);
                var p1 = new Point(c.X + Math.Cos(a) * (r - 11), c.Y - Math.Sin(a) * (r - 11));
                var p2 = new Point(c.X + Math.Cos(a) * r, c.Y - Math.Sin(a) * r);
                bool on = _value.HasValue && f * 100 <= _value.Value + 0.01 && _value.Value > 0.5;
                var pen = on ? new Pen(new SolidColorBrush(Color.FromArgb((byte)(120 + 135 * f), Color.R, Color.G, Color.B)), 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round } : off;
                dc.DrawLine(pen, p1, p2);
            }
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var big = new FormattedText(_value.HasValue ? Math.Round(_value.Value) + "%" : "—", L.Culture, FlowDirection.LeftToRight, new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), Math.Max(16, r * 0.38), Theme.B("Text"), dip);
            dc.DrawText(big, new Point(c.X - big.Width / 2, c.Y - big.Height * 0.78));
            var cap = new FormattedText(_value.HasValue ? Caption : Fmt.NA, L.Culture, FlowDirection.LeftToRight, new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11.5, Theme.B("Muted"), dip);
            dc.DrawText(cap, new Point(c.X - cap.Width / 2, c.Y + big.Height * 0.18));
        }
    }

    /// <summary>Столбики с подписями.</summary>
    public class BarChart : FrameworkElement
    {
        public List<(string label, double value)> Data = new();
        public string Format = "0.#";
        public double Progress = 1;
        public static readonly DependencyProperty GrowProperty = DependencyProperty.Register("Grow", typeof(double), typeof(BarChart),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Label;

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (Data.Count == 0 || w < 10) return;
            double max = Math.Max(0.0001, Data.Max(d => d.value)), slot = w / Data.Count, bw = Math.Min(46, slot * 0.6);
            var muted = Label ?? Theme.B("Muted");
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip, grow = (double)GetValue(GrowProperty);
            for (int i = 0; i < Data.Count; i++)
            {
                double bh = (h - 40) * Data[i].value / max * grow, x = slot * i + (slot - bw) / 2;
                dc.DrawRoundedRectangle(Theme.B("Accent"), null, new Rect(x, h - 20 - Math.Max(2, bh), bw, Math.Max(2, bh)), 4, 4);
                var t = new FormattedText(Data[i].label, L.Culture, FlowDirection.LeftToRight, new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11, muted, dip) { MaxTextWidth = slot, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
                dc.DrawText(t, new Point(slot * i, h - 16));
                if (Data[i].value > 0)
                {
                    var v = new FormattedText(Data[i].value.ToString(Format, L.Culture), L.Culture, FlowDirection.LeftToRight, new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11, muted, dip);
                    dc.DrawText(v, new Point(x + bw / 2 - v.Width / 2, h - 36 - Math.Max(2, bh)));
                }
            }
        }
    }

    public static class Palette
    {
        static Color C(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        public static Color Cpu => Theme.AccentColor;
        public static Color Ram => C(Theme.NewYear ? 0x2FC56Eu : 0xC9A2FFu);
        public static Color Gpu => C(Theme.NewYear ? 0xF0BC42u : 0x5EC8F2u);
        public static Color Disk => C(Theme.NewYear ? 0x7FD1A4u : 0xF29BD4u);
        public static Color Net => C(Theme.NewYear ? 0xF08A7Eu : 0x8FA2FFu);
        public static Color Temp => C(0xF0716Bu);
    }
}
