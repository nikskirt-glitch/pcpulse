using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PCPulse.UI
{
    /// <summary>Диалоги без стандартной рамки Windows.</summary>
    public class Dialog : Window
    {
        public static bool AnimationsOn = true;

        protected Dialog(string title, double width)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; SizeToContent = SizeToContent.Height; Width = width;
            FontFamily = Theme.Font; Title = title;
            var owner = Application.Current.MainWindow;
            if (owner != null && owner != this && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        }

        protected void SetBody(UIElement body)
        {
            var head = Ui.Text(Title, 17, "Text", true, 0, 12);
            var card = Ui.Card(Ui.Stack(head, body), 22, new Thickness(14));
            card.SetResourceReference(Border.BackgroundProperty, "Raised");
            card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.45 };
            Content = card;
            Ui.FadeIn(card, AnimationsOn, 12, 180);
        }

        static FrameworkElement Buttons(params Button[] b)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            foreach (var x in b) { x.Margin = new Thickness(8, 0, 0, 0); x.MinWidth = 100; p.Children.Add(x); }
            return p;
        }

        public static void Info(string title, string text, string ok = null)
        {
            var d = new Dialog(title, 460);
            d.SetBody(Ui.Stack(Ui.Text(text, 13.5), Buttons(Ui.Button(ok ?? "OK", d.Close, true))));
            d.ShowDialog();
        }

        public static bool Confirm(string title, string text, string yes, string no = null)
        {
            var d = new Dialog(title, 440);
            bool res = false;
            d.SetBody(Ui.Stack(Ui.Text(text, 13.5), Buttons(Ui.Button(no ?? L.T("Отмена", "Cancel"), d.Close), Ui.Button(yes, () => { res = true; d.Close(); }, true))));
            d.ShowDialog();
            return res;
        }

        public static string Prompt(string title, string value)
        {
            var d = new Dialog(title, 420);
            string res = null;
            var box = new TextBox { Text = value ?? "", MaxLength = 200 };
            void Ok() { res = box.Text.Trim(); d.Close(); }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Ok(); };
            d.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
            d.SetBody(Ui.Stack(box, Buttons(Ui.Button(L.T("Отмена", "Cancel"), d.Close), Ui.Button(L.T("Сохранить", "Save"), Ok, true))));
            d.ShowDialog();
            return res;
        }
    }

    /// <summary>Небольшое уведомление в углу экрана. Не забирает фокус у игры.</summary>
    public class Toast : Window
    {
        static Toast _current;

        public static void Show(string title, string text, string primary = null, Action onPrimary = null, string secondary = null)
        {
            _current?.Close();
            var t = new Toast
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Topmost = true, Width = 380, SizeToContent = SizeToContent.Height,
                FontFamily = Theme.Font
            };
            var head = new DockPanel();
            var img = new Image { Source = Ui.Logo(), Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0) };
            head.Children.Add(img);
            var close = Ui.Button("✕", t.Close); close.Padding = new Thickness(6, 1, 6, 1); DockPanel.SetDock(close, Dock.Right); head.Children.Insert(0, close);
            head.Children.Add(Ui.Text("PC Pulse", 12, "Muted"));
            var body = Ui.Stack(head, Ui.Text(title, 14.5, "Text", true, 8), Ui.Text(text, 13, "Muted", false, 4));
            if (primary != null || secondary != null)
            {
                var row = Ui.Row(primary == null ? null : Ui.Button(primary, () => { t.Close(); onPrimary?.Invoke(); }, true),
                                 secondary == null ? null : Ui.Button(secondary, t.Close));
                row.Margin = new Thickness(0, 12, 0, -8);
                body.Children.Add(row);
            }
            var box = Ui.Card(body, 16, new Thickness(10)); box.SetResourceReference(Border.BackgroundProperty, "Raised");
            t.Content = box;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(primary == null ? 7 : 25) };
            timer.Tick += (_, _) => { timer.Stop(); t.Close(); };
            t.Loaded += (_, _) =>
            {
                var a = SystemParameters.WorkArea;
                t.Left = a.Right - t.ActualWidth - 8; t.Top = a.Bottom - t.ActualHeight - 8;
                if (Dialog.AnimationsOn) t.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
                timer.Start();
            };
            t.MouseEnter += (_, _) => timer.Stop();
            t.MouseLeave += (_, _) => timer.Start();
            t.Closed += (_, _) => { timer.Stop(); if (_current == t) _current = null; };
            _current = t;
            t.Show();
        }
    }

    /// <summary>Мини-режим поверх рабочего стола.</summary>
    public class Overlay : Window
    {
        readonly TextBlock _text = Ui.Text("…", 12.5);
        public event Action HideRequested;

        public Overlay(Settings s)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
            ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            FontFamily = Theme.Font;
            _text.TextWrapping = TextWrapping.NoWrap; _text.LineHeight = 19;
            var card = Ui.Card(_text, 10, new Thickness(0)); card.SetResourceReference(Border.BackgroundProperty, "Raised");
            card.Opacity = 0.92; card.ToolTip = L.T("Перетащите мышью. Двойной щелчок — скрыть.", "Drag to move. Double-click to hide.");
            card.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2) { HideRequested?.Invoke(); return; }
                try { DragMove(); s.OverlayX = Left; s.OverlayY = Top; } catch { }
            };
            Content = card;
            bool onScreen = s.OverlayX >= SystemParameters.VirtualScreenLeft && s.OverlayX < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 40;
            Left = onScreen ? s.OverlayX : SystemParameters.WorkArea.Right - 170;
            Top = onScreen ? s.OverlayY : SystemParameters.WorkArea.Top + 10;
        }

        public void Update(Sample x, double? sessionSec)
        {
            var t = $"CPU  {x.Cpu,3:0} %" + (x.CpuTemp.HasValue ? $"   {x.CpuTemp:0}°" : "")
                  + $"\nGPU  {(x.Gpu.HasValue ? x.Gpu.Value.ToString("0") + " %" : "—")}" + (x.GpuTemp.HasValue ? $"   {x.GpuTemp:0}°" : "")
                  + $"\nRAM  {x.Ram,3:0} %";
            if (sessionSec.HasValue) t += $"\n● {TimeSpan.FromSeconds(sessionSec.Value):hh\\:mm\\:ss}";
            _text.Text = t;
        }
    }
}
