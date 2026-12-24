using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using PCPulse.Win;

namespace PCPulse.UI
{
    public static class Theme
    {
        public static bool IsDark = true;
        /// <summary>Новогодний стиль. Выбирается один раз при запуске: смена требует перезапуска.</summary>
        public static bool NewYear = true;
        public static bool Acrylic { get; private set; }
        public static Color AccentColor = Color.FromRgb(0xE5, 0x3B, 0x46);
        public static readonly FontFamily Font = new(new Uri("pack://application:,,,/"), "./Assets/Fonts/#PulseSans, Segoe UI");
        /// <summary>Windows 11 22H2+ умеет размывать то, что находится за окном.</summary>
        public static bool AcrylicSupported => Environment.OSVersion.Version.Build >= 22621;
        public static bool AcrylicAllowed = true;

        public static string IconName => NewYear ? "ny" : "purple";

        static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        static Color A(Color c, double a) => Color.FromArgb((byte)Math.Round(255 * Math.Clamp(a, 0, 1)), c.R, c.G, c.B);
        static void Put(string key, Brush b) { b.Freeze(); Application.Current.Resources[key] = b; }
        static void Put(string key, Color c) => Put(key, new SolidColorBrush(c));

        public static void Apply(Settings s)
        {
            IsDark = s.Theme != "light";
            if (s.Theme == "auto")
            {
                try
                {
                    using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                    IsDark = k?.GetValue("AppsUseLightTheme") is not int v || v == 0;
                }
                catch { IsDark = true; }
            }
            AccentColor = NewYear ? C("#E53B46") : C("#A855F7");
            if (!NewYear && !string.IsNullOrEmpty(s.PurpleAccent)) try { AccentColor = C(s.PurpleAccent); } catch { }

            Color bg = C(NewYear ? (IsDark ? "#100D12" : "#FBF3F2") : (IsDark ? "#100B1A" : "#F5F0FF"));
            Color glowA = C(NewYear ? "#D9313D" : "#8B2CF5"), glowB = C(NewYear ? "#17A04E" : "#C9A2FF");
            Color card = C(NewYear ? (IsDark ? "#2A222C" : "#FFFFFF") : (IsDark ? "#2A1F42" : "#FFFFFF"));
            Color side = C(NewYear ? (IsDark ? "#1B151D" : "#FFFFFF") : (IsDark ? "#1B1330" : "#FFFFFF"));

            Acrylic = s.Glass && s.GlassDesktop && AcrylicSupported && AcrylicAllowed;
            double glass = s.Glass ? Math.Clamp(s.GlassTransparency, 0, 100) / 100.0 : 0;
            // Чем прозрачнее стекло, тем слабее заливка; нижняя граница сохраняет читаемость текста.
            double cardAlpha = s.Glass ? 0.92 - glass * 0.57 : 1;
            double winAlpha = Acrylic ? 0.95 - glass * 0.45 : 1;

            var back = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            double glow = s.Glass ? (IsDark ? 0.34 : 0.24) : 0.08;
            Color Mix(Color x, double k) => Color.FromRgb((byte)(bg.R + (x.R - bg.R) * k), (byte)(bg.G + (x.G - bg.G) * k), (byte)(bg.B + (x.B - bg.B) * k));
            back.GradientStops.Add(new GradientStop(A(Mix(glowA, glow), winAlpha), 0));
            back.GradientStops.Add(new GradientStop(A(bg, winAlpha), 0.42));
            back.GradientStops.Add(new GradientStop(A(bg, winAlpha), 0.62));
            back.GradientStops.Add(new GradientStop(A(Mix(glowB, glow), winAlpha), 1));
            Put("Bg", back);
            Put("Solid", bg);
            Put("Side", A(side, s.Glass ? cardAlpha * 0.8 : 1));
            Put("Card", A(card, cardAlpha));
            Put("Raised", C(NewYear ? (IsDark ? "#322834" : "#FFF9F8") : (IsDark ? "#32264E" : "#FBF8FF")));
            Put("Line", C(IsDark ? "#30FFFFFF" : "#24000000"));

            // блик по верхней кромке «стекла»
            if (s.Glass)
            {
                double edge = Math.Clamp(s.GlassShine, 0, 100) / 100.0;
                var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.35, 1) };
                rim.GradientStops.Add(new GradientStop(A(Colors.White, IsDark ? 0.08 + edge * 0.55 : 0.5 + edge * 0.5), 0));
                rim.GradientStops.Add(new GradientStop(A(IsDark ? Colors.White : Colors.Black, 0.07), 0.45));
                rim.GradientStops.Add(new GradientStop(A(IsDark ? Colors.White : Colors.Black, IsDark ? 0.04 + edge * 0.18 : 0.1), 1));
                Put("Edge", rim);
                var shine = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                shine.GradientStops.Add(new GradientStop(A(Colors.White, edge * (IsDark ? 0.09 : 0.35)), 0));
                shine.GradientStops.Add(new GradientStop(A(Colors.White, 0), 0.5));
                Put("Shine", shine);
            }
            else
            {
                Put("Edge", C(IsDark ? "#30FFFFFF" : "#24000000"));
                Put("Shine", Colors.Transparent);
            }

            Put("Text", C(IsDark ? "#F6F2F8" : "#1C1522"));
            Put("Muted", C(IsDark ? "#B9AFC2" : "#665C70"));
            Put("Hover", C(IsDark ? "#1CFFFFFF" : "#10000000"));
            Put("Good", C(IsDark ? "#3FDB8A" : "#12834C"));
            Put("Warn", C(IsDark ? "#F5C04E" : "#A9680C"));
            Put("Bad", C(IsDark ? "#FF7A72" : "#C02F2F"));
            Put("Accent", AccentColor);
            Put("AccentSoft", A(AccentColor, 0.22));
            var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            fill.GradientStops.Add(new GradientStop(AccentColor, 0));
            fill.GradientStops.Add(new GradientStop(NewYear ? C("#B81F33") : Color.FromRgb((byte)(AccentColor.R * 0.72), (byte)(AccentColor.G * 0.55), (byte)(AccentColor.B * 0.92)), 1));
            Put("Primary", fill);
        }

        /// <summary>Настоящее размытие за окном средствами Windows 11. Вызывается после создания окна.</summary>
        public static void ApplyBackdrop(Window w)
        {
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            try
            {
                int dark = IsDark ? 1 : 0; Native.DwmSetWindowAttribute(h, 20, ref dark, 4);
                if (!AcrylicSupported) return;
                var src = HwndSource.FromHwnd(h);
                if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Acrylic ? Colors.Transparent : Colors.Black;
                var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(w);
                if (chrome != null) chrome.GlassFrameThickness = new Thickness(Acrylic ? -1 : 0);
                int type = Acrylic ? 3 : 1; Native.DwmSetWindowAttribute(h, 38, ref type, 4);
            }
            catch (Exception e) { Log.Write("backdrop: " + e.Message); }
        }

        public static Brush B(string key) => (Brush)Application.Current.Resources[key];
    }
}
