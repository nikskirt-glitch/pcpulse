using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PCPulse.UI
{
    /// <summary>Короткие помощники для построения интерфейса из кода.</summary>
    public static class Ui
    {
        public static TextBlock Text(string text, double size = 13, string brush = "Text", bool bold = false, double top = 0, double bottom = 0)
        {
            var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, bottom) };
            if (bold) t.FontWeight = FontWeights.Bold;
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }
        public static TextBlock Muted(string text, double size = 12.5, double top = 0, double bottom = 0) => Text(text, size, "Muted", false, top, bottom);
        public static TextBlock H1(string text) => Text(text, 24, "Text", true, 0, 4);
        public static TextBlock H2(string text) => Text(text, 15, "Text", true, 0, 10);

        public static Border Card(UIElement child, double pad = 18, Thickness? margin = null)
        {
            // два слоя: заливка «стекла» с кромкой и блик сверху
            var shine = new Border { CornerRadius = new CornerRadius(19), Padding = new Thickness(pad), Child = child };
            shine.SetResourceReference(Border.BackgroundProperty, "Shine");
            var b = new Border { CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(1), Child = shine, Margin = margin ?? new Thickness(0, 0, 0, 14) };
            b.SetResourceReference(Border.BackgroundProperty, "Card");
            b.SetResourceReference(Border.BorderBrushProperty, "Edge");
            return b;
        }

        public static StackPanel Stack(params UIElement[] items)
        {
            var p = new StackPanel();
            foreach (var i in items) if (i != null) p.Children.Add(i);
            return p;
        }

        public static WrapPanel Row(params UIElement[] items)
        {
            var p = new WrapPanel();
            foreach (var i in items)
            {
                if (i == null) continue;
                if (i is FrameworkElement f && f.Margin == default) f.Margin = new Thickness(0, 0, 8, 8);
                p.Children.Add(i);
            }
            return p;
        }

        /// <summary>Равные колонки.</summary>
        public static Grid Columns(double gap, params UIElement[] items)
        {
            var g = new Grid();
            for (int i = 0; i < items.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition());
                var f = (FrameworkElement)items[i];
                f.Margin = new Thickness(i == 0 ? 0 : gap / 2, f.Margin.Top, i == items.Length - 1 ? 0 : gap / 2, f.Margin.Bottom);
                Grid.SetColumn(f, i); g.Children.Add(f);
            }
            return g;
        }

        public static Button Button(string text, Action click, bool primary = false, string tip = null)
        {
            var b = new Button { Content = text };
            if (primary)
            {
                b.SetResourceReference(Control.BackgroundProperty, "Primary");
                b.SetResourceReference(Control.BorderBrushProperty, "Edge");
                b.Foreground = Brushes.White;
            }
            if (tip != null) b.ToolTip = tip;
            b.Click += (_, _) =>
            {
                try { click(); }
                catch (Exception e) { Log.Write("button: " + e); Dialog.Info(L.T("Не получилось", "That didn't work"), e.Message); }
            };
            return b;
        }

        public static CheckBox Toggle(string title, string hint, bool value, Action<bool> set)
        {
            var c = new CheckBox { IsChecked = value, Content = Stack(Text(title, 13.5), hint == null ? null : Muted(hint, 12, 2)), Margin = new Thickness(0, 8, 0, 8) };
            c.Click += (_, _) => set(c.IsChecked == true);
            return c;
        }

        public static ComboBox Combo(IEnumerable<string> items, int selected, Action<int> changed, double width = 220)
        {
            var c = new ComboBox { Width = width };
            foreach (var i in items) c.Items.Add(new ComboBoxItem { Content = i });
            // SelectionBoxItem берёт Content элемента, поэтому строки показываются как есть
            c.SelectedIndex = Math.Max(-1, Math.Min(selected, c.Items.Count - 1));
            c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) changed(c.SelectedIndex); };
            return c;
        }

        public static FrameworkElement Field(string label, FrameworkElement control)
        {
            var d = new DockPanel { Margin = new Thickness(0, 7, 0, 7) };
            DockPanel.SetDock(control, Dock.Right);
            d.Children.Add(control);
            var t = Text(label, 13.5); t.VerticalAlignment = VerticalAlignment.Center;
            d.Children.Add(t);
            return d;
        }

        public static FrameworkElement Metric(string label, string value, string sub = null, string brush = "Text")
        {
            var s = Stack(Muted(label, 12), Text(value, 22, brush, true, 4), sub == null ? null : Muted(sub, 11.5, 2));
            var b = Card(s, 14, new Thickness(0, 0, 10, 10));
            b.MinWidth = 160;
            return b;
        }

        public static ScrollViewer Scroll(UIElement content)
            => new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content, Padding = new Thickness(0, 0, 8, 0) };

        public static void FadeIn(FrameworkElement e, bool enabled, double dy = 10, int ms = 260, int delay = 0)
        {
            if (!enabled) return;
            var tr = new TranslateTransform(0, dy);
            e.RenderTransform = tr; e.Opacity = 0;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var begin = TimeSpan.FromMilliseconds(delay);
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms)) { BeginTime = begin });
            tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, TimeSpan.FromMilliseconds(ms)) { BeginTime = begin, EasingFunction = ease });
        }

        /// <summary>Значок текущего стиля (новогодний или фиолетовый).</summary>
        public static ImageSource Logo()
        {
            var img = BitmapFrame.Create(new Uri($"pack://application:,,,/Assets/{Theme.IconName}.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return img.Decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
        }

        /// <summary>Большой логотип с названием.</summary>
        public static FrameworkElement BigLogo(double size)
        {
            var img = new Image { Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/{Theme.IconName}.png")), Width = size, Height = size };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Clip = new RectangleGeometry(new Rect(0, 0, size, size), size * 0.13, size * 0.13);
            return img;
        }

        public static ImageSource FileIcon(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    var bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 64; bi.UriSource = new Uri(path); bi.EndInit();
                    bi.Freeze(); return bi;
                }
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze(); return src;
            }
            catch { return null; }
        }

        /// <summary>Значок файла, а если его нет — первая буква названия.</summary>
        public static FrameworkElement Icon(string path, string name, double size = 28)
        {
            var src = FileIcon(path);
            if (src != null) return new Image { Source = src, Width = size, Height = size };
            var t = Text(string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpper(), size * 0.5, "Accent", true);
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 4), Child = t };
            b.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
            return b;
        }

        public static void ExportPng(FrameworkElement element, string suggested)
        {
            var dlg = new SaveFileDialog { Filter = "PNG|*.png", FileName = Safe(suggested) + ".png" };
            if (dlg.ShowDialog() != true) return;
            double w = element.ActualWidth, h = element.ActualHeight, scale = 2;
            if (h * scale > 16000) scale = 1;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Theme.B("Solid"), null, new Rect(0, 0, w + 32, h + 32));
                dc.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(16, 16, w, h));
            }
            var bmp = new RenderTargetBitmap((int)((w + 32) * scale), (int)((h + 32) * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(dv);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using var f = File.Create(dlg.FileName);
            enc.Save(f);
        }

        public static string Safe(string name) => string.Concat((name ?? "pcpulse").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
    }
}
