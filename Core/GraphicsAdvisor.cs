using System;
using System.Collections.Generic;
using System.Linq;

namespace PCPulse
{
    /// <summary>Какой уровень графики пробовать. Это оценка по характеристикам и замерам, а не тест FPS;
    /// настройки самой игры программа не меняет.</summary>
    public static class GraphicsAdvisor
    {
        public enum Preset { Unknown = -1, Low = 0, Medium = 1, High = 2, Ultra = 3 }

        public class Advice { public Preset Preset = Preset.Unknown; public string Why; }

        public static string Name(Preset p) => p switch
        {
            Preset.Low => L.T("Низкие", "Low"),
            Preset.Medium => L.T("Средние", "Medium"),
            Preset.High => L.T("Высокие", "High"),
            Preset.Ultra => L.T("Ультра", "Ultra"),
            _ => L.T("Недостаточно данных", "Not enough data")
        };

        /// <summary>Оценка только по железу. Без требований к видеокарте не угадываем.</summary>
        public static Advice FromSpecs(KnownGame g, int? gpuScore, double ramGb)
        {
            var a = new Advice();
            var min = g?.Min?.GpuScore;
            if (min == null || gpuScore == null)
            {
                a.Why = L.T("Для этой игры или видеокарты нет данных для сравнения. Начните со средних и поиграйте 5 минут: тогда появится совет по замерам.",
                            "No data to compare for this game or graphics card. Start at Medium and play for 5 minutes to get measured advice.");
                return a;
            }
            double s = gpuScore.Value;
            var rec = g.Rec?.GpuScore;
            // без рекомендуемой карты считаем ею полуторную минимальную и не советуем «ультра»
            double target = rec ?? min.Value * 1.6;
            if (s < min) a.Preset = Preset.Low;
            else if (s < target) a.Preset = Preset.Medium;
            else if (rec != null && s >= target * 1.35 && ramGb >= (g.Rec.RamGb ?? 16) * 0.92) a.Preset = Preset.Ultra;
            else a.Preset = Preset.High;
            double needRam = g.Min.RamGb ?? 0;
            if (needRam > 0 && ramGb < needRam * 0.92) a.Preset = Preset.Low;
            a.Why = L.T("Оценка по приблизительному классу видеокарты и объёму памяти.", "Estimated from the approximate GPU class and memory size.");
            return a;
        }

        /// <summary>Совет по замерам ваших сессий при выбранном в игре уровне.</summary>
        public static Advice FromSessions(Preset current, IEnumerable<Session> played)
        {
            var real = played?.Where(x => x.DurationSec >= 300 && x.Cpu != null && x.Ram != null).Take(5).ToList();
            if (current == Preset.Unknown || real == null || real.Count == 0) return null;
            var gpu = real.Where(x => x.Gpu != null).Select(x => x.Gpu.Avg).ToList();
            double ram = real.Average(x => x.Ram.Avg), cpu = real.Average(x => x.Cpu.Avg);
            var a = new Advice { Preset = current };
            if (ram > 90)
            {
                a.Preset = (Preset)Math.Max(0, (int)current - 1);
                a.Why = L.T($"Память в ваших сессиях занята в среднем на {ram:0} %. Снизьте качество текстур и закройте лишнее.", $"Memory averaged {ram:0}%. Lower texture quality and close extra apps.");
            }
            else if (gpu.Count > 0 && gpu.Average() > 95)
            {
                a.Why = L.T($"Видеокарта занята в среднем на {gpu.Average():0} %. Это нормально, если игра идёт плавно. Если есть рывки, опустите на ступень.", $"The GPU averaged {gpu.Average():0}%. That is fine if the game is smooth; if it stutters, go one step lower.");
            }
            else if (gpu.Count > 0 && gpu.Average() < 60 && cpu < 70 && ram < 80 && current != Preset.Ultra)
            {
                a.Preset = (Preset)((int)current + 1);
                a.Why = L.T($"Видеокарта занята всего на {gpu.Average():0} % — есть запас. Можно попробовать на ступень выше (если нет ограничения FPS).", $"The GPU averaged only {gpu.Average():0}%, so there is headroom. Try one step higher (unless FPS is capped).");
            }
            else a.Why = L.T("Замеры не показывают причин менять уровень.", "Your measurements show no reason to change.");
            return a;
        }
    }
}
