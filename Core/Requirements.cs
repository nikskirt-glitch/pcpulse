using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCPulse
{
    public class Spec
    {
        public string Cpu, Gpu;
        public double? RamGb, VramGb, DiskGb;
        public int? Threads;
        public int? GpuScore; // грубая оценка класса той же шкалы, что и GpuClass
    }

    public class KnownGame
    {
        public string Id, Name, Url, Source, NoteRu, NoteEn;
        public string[] Exe;
        public Spec Min, Rec;
    }

    public static class GameDb
    {
        public const string Checked = "2026-12-23";
        public static readonly List<KnownGame> All = new()
        {
            new KnownGame { Id="minecraft", Name="Minecraft", Exe=new[]{"minecraft.windows.exe","minecraft.exe"},
                Url="https://www.minecraft.net", Source="https://www.minecraft.net/article/minecraft-java-edition-system-requirements",
                NoteRu="Требования Java Edition. При встроенной графике минимум — 12 ГБ ОЗУ. С тяжёлыми шейдерами нагрузка заметно выше.",
                NoteEn="Java Edition requirements. Integrated graphics need 12 GB RAM. Heavy shaders raise the load considerably.",
                Min=new Spec{ Cpu="4 ядра / 4 cores", Gpu="Vulkan 1.3, 2 GB", RamGb=8, VramGb=2, Threads=4 },
                Rec=new Spec{ Gpu="6 GB VRAM", RamGb=16, VramGb=6 } },
            new KnownGame { Id="roblox", Name="Roblox", Exe=new[]{"robloxplayerbeta.exe"},
                Url="https://www.roblox.com", Source="https://en.help.roblox.com/hc/articles/203312800",
                NoteRu="Roblox указывает только память и место на диске. Нагрузка сильно зависит от конкретного мира.",
                NoteEn="Roblox lists only memory and storage. Load depends heavily on the experience.",
                Min=new Spec{ RamGb=1, DiskGb=0.3 } },
            new KnownGame { Id="cs2", Name="Counter-Strike 2", Exe=new[]{"cs2.exe"},
                Url="https://www.counter-strike.net", Source="https://store.steampowered.com/app/730",
                Min=new Spec{ Cpu="4 потока / 4 threads", Gpu="DirectX 11, Shader Model 5.0, 1 GB", RamGb=8, VramGb=1, DiskGb=85, Threads=4 } },
            new KnownGame { Id="fortnite", Name="Fortnite", Exe=new[]{"fortniteclient-win64-shipping.exe"},
                Url="https://www.fortnite.com", Source="https://www.epicgames.com/help/c-34254770/a16548002",
                Min=new Spec{ Cpu="Core i3-3225 3.3 GHz", Gpu="Intel HD 4000 / Radeon Vega 8", RamGb=8, GpuScore=8 },
                Rec=new Spec{ Cpu="Core i5-7300U / Ryzen 3 3300U", Gpu="GTX 960 / R9 280, 2 GB", RamGb=16, VramGb=2, GpuScore=35 } },
            new KnownGame { Id="gtav", Name="GTA V Enhanced", Exe=new[]{"gta5_enhanced.exe"},
                Url="https://www.rockstargames.com/gta-v", Source="https://support.rockstargames.com/articles/lMQXeP2Z1mN3g9oZiBZFR",
                NoteRu="Требования версии Enhanced. Для старой версии Legacy они ниже. Нужен SSD.", NoteEn="Enhanced edition requirements. Legacy needs less. SSD required.",
                Min=new Spec{ Cpu="Core i7-4770 / FX-9590", Gpu="GTX 1630 / RX 6400, 4 GB", RamGb=8, VramGb=4, DiskGb=105, GpuScore=35 },
                Rec=new Spec{ Cpu="Core i5-9600K / Ryzen 5 3600", Gpu="RTX 3060 / RX 6600 XT, 8 GB", RamGb=16, VramGb=8, DiskGb=105, GpuScore=70 } },
            new KnownGame { Id="valorant", Name="Valorant", Exe=new[]{"valorant-win64-shipping.exe"},
                Url="https://playvalorant.com", Source="https://support.riotgames.com/valorant/support-tools/minimum-recommended-pc-specs",
                NoteRu="На Windows 11 дополнительно нужны TPM 2.0 и Secure Boot.", NoteEn="Windows 11 also needs TPM 2.0 and Secure Boot.",
                Min=new Spec{ Cpu="Core i3-540 / Athlon 200GE", Gpu="Intel HD 4000 / GT 730", RamGb=4, VramGb=1, GpuScore=6 },
                Rec=new Spec{ Cpu="Core i3-4150 / Ryzen 3 1200", Gpu="GT 730 / R7 240", RamGb=4, VramGb=1, GpuScore=10 } },
            new KnownGame { Id="pubg", Name="PUBG: BATTLEGROUNDS", Exe=new[]{"tslgame.exe"},
                Url="https://pubg.com", Source="https://store.steampowered.com/app/578080",
                Min=new Spec{ Cpu="Core i5-4430 / FX-6300", Gpu="GTX 960 2GB / R7 370 2GB", RamGb=8, VramGb=2, GpuScore=30 } },
            new KnownGame { Id="apex", Name="Apex Legends", Exe=new[]{"r5apex.exe","r5apex_dx12.exe"},
                Url="https://www.ea.com/games/apex-legends", Source="https://www.ea.com/games/apex-legends/about/pc-system-requirements",
                Min=new Spec{ Cpu="Core i3-6300 / FX-4350", Gpu="GTX 950 / HD 7790, 2 GB", RamGb=6, VramGb=2, DiskGb=75, GpuScore=25 },
                Rec=new Spec{ Cpu="Core i5-3570K / Ryzen 5", RamGb=8 } },
        };

        public static KnownGame ById(string id) => All.FirstOrDefault(g => g.Id == id);
    }

    /// <summary>Грубая оценка класса видеокарты по названию. Это приблизительная оценка, а не тест.</summary>
    public static class GpuClass
    {
        public static int? Score(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var n = name.ToUpperInvariant().Replace("(R)", "").Replace("(TM)", "");
            var m = Regex.Match(n, @"RTX\s*(\d)0(\d)0");
            if (m.Success) return Tier(int.Parse(m.Groups[2].Value)) + (int.Parse(m.Groups[1].Value) - 3) * 10;
            m = Regex.Match(n, @"GTX\s*(\d{3,4})");
            if (m.Success) { int v = int.Parse(m.Groups[1].Value), gen = v / (v >= 1000 ? 100 : 100), t = v % 100; return Math.Max(10, (t >= 80 ? 58 : t >= 70 ? 50 : t >= 60 ? 40 : t >= 50 ? 28 : 20) + (v >= 1600 ? 4 : v >= 1000 ? 6 : v >= 900 ? -4 : -12)); }
            m = Regex.Match(n, @"\bGT\s*(\d{3,4})");
            if (m.Success) return int.Parse(m.Groups[1].Value) >= 1000 ? 16 : 9;
            m = Regex.Match(n, @"RX\s*(\d)(\d)(\d)0");
            if (m.Success && m.Groups[1].Value is "5" or "6" or "7" or "9") return Tier(int.Parse(m.Groups[2].Value)) - 4 + (int.Parse(m.Groups[1].Value) - 6) * 8;
            if (Regex.IsMatch(n, @"RX\s*(4|5)[678]0\b")) return 38;
            if (n.Contains("ARC")) return 45;
            if (n.Contains("IRIS")) return 18;
            if (n.Contains("UHD") || n.Contains("HD GRAPHICS")) return 9;
            if (Regex.IsMatch(n, @"RADEON.*(780M|680M|880M|890M)")) return 30;
            if (n.Contains("VEGA")) return 13;
            return null;
        }
        static int Tier(int d) => d >= 9 ? 120 : d == 8 ? 108 : d == 7 ? 90 : d == 6 ? 72 : d == 5 ? 55 : 45;
    }

    public class PcSpecs
    {
        public string Cpu, Gpu, Os;
        public int Threads;
        public double RamGb, FreeDiskGb;
        public double? VramGb;
    }

    public class CheckRow { public string Name, Have, Min, Rec; public int State; } // 0 нет данных, 1 ниже минимума, 2 минимум, 3 рекомендуемые

    public static class Compatibility
    {
        public enum Verdict { Great, Good, Limited, Problems, Unknown }

        public static List<CheckRow> Compare(KnownGame g, PcSpecs pc, bool alreadyInstalled)
        {
            var rows = new List<CheckRow>();
            if (g?.Min == null) return rows;
            // Система показывает чуть меньше памяти, чем установлено (часть резервирует железо).
            void Num(string name, double? have, double? min, double? rec, string unit, double tol)
            {
                if (min == null && rec == null) return;
                var r = new CheckRow { Name = name, Have = have.HasValue ? $"{have.Value:0.#} {unit}" : Fmt.NA, Min = min.HasValue ? $"{min:0.#} {unit}" : "—", Rec = rec.HasValue ? $"{rec:0.#} {unit}" : "—" };
                if (have.HasValue)
                    r.State = min.HasValue && have < min * tol ? 1 : rec.HasValue && have >= rec * tol ? 3 : 2;
                rows.Add(r);
            }
            var gb = L.T("ГБ", "GB");
            Num(L.T("Оперативная память", "Memory"), pc.RamGb > 0 ? pc.RamGb : null, g.Min.RamGb, g.Rec?.RamGb, gb, 0.92);
            Num(L.T("Видеопамять", "Video memory"), pc.VramGb, g.Min.VramGb, g.Rec?.VramGb, gb, 0.92);
            Num(L.T("Потоки процессора", "CPU threads"), pc.Threads, g.Min.Threads, g.Rec?.Threads, "", 1);
            if (g.Min.DiskGb != null)
            {
                if (alreadyInstalled) rows.Add(new CheckRow { Name = L.T("Место на диске", "Disk space"), Have = L.T("игра уже установлена", "already installed"), Min = $"{g.Min.DiskGb:0.#} {gb}", Rec = "—", State = 2 });
                else Num(L.T("Свободное место", "Free space"), pc.FreeDiskGb, g.Min.DiskGb, null, gb, 1);
            }
            if (g.Min.Cpu != null || g.Rec?.Cpu != null)
                rows.Add(new CheckRow { Name = L.T("Процессор", "Processor"), Have = pc.Cpu, Min = g.Min.Cpu ?? "—", Rec = g.Rec?.Cpu ?? "—" });
            if (g.Min.Gpu != null || g.Rec?.Gpu != null)
            {
                var r = new CheckRow { Name = L.T("Видеокарта", "Graphics card"), Have = pc.Gpu ?? Fmt.NA, Min = g.Min.Gpu ?? "—", Rec = g.Rec?.Gpu ?? "—" };
                var score = GpuClass.Score(pc.Gpu);
                if (score != null && g.Min.GpuScore != null)
                    r.State = score < g.Min.GpuScore ? 1 : g.Rec?.GpuScore != null && score >= g.Rec.GpuScore ? 3 : 2;
                rows.Add(r);
            }
            return rows;
        }

        public static Verdict Judge(KnownGame g, List<CheckRow> rows, List<Session> played)
        {
            // Реальные замеры на этом ПК важнее сравнения характеристик.
            var real = played?.Where(s => s.DurationSec >= 300 && s.Cpu != null && s.Ram != null).Take(5).ToList();
            if (real != null && real.Count > 0)
            {
                double cpu = real.Average(s => s.CpuHighShare), ram = real.Average(s => s.RamHighShare);
                if (cpu > 0.4 || ram > 0.4) return Verdict.Problems;
                if (cpu > 0.12 || ram > 0.12 || real.Average(s => s.Ram.Avg) > 85) return Verdict.Limited;
                return real.Average(s => s.Cpu.Avg) < 60 && real.Average(s => s.Ram.Avg) < 75 ? Verdict.Great : Verdict.Good;
            }
            var known = rows.Where(r => r.State > 0).ToList();
            if (g?.Min == null || known.Count == 0) return Verdict.Unknown;
            int bad = known.Count(r => r.State == 1);
            if (bad >= 1) return Verdict.Problems;
            bool gpuKnown = rows.Any(r => r.State > 0 && r.Name == L.T("Видеокарта", "Graphics card"));
            if (g.Rec != null && known.Where(r => r.Rec != "—").All(r => r.State == 3) && known.Any(r => r.Rec != "—"))
                return gpuKnown ? Verdict.Great : Verdict.Good;
            if (g.Rec != null) return Verdict.Limited;
            return Verdict.Good;
        }

        public static string Title(Verdict v) => v switch
        {
            Verdict.Great => L.T("Подходит отлично", "Runs great"),
            Verdict.Good => L.T("Подходит", "Suitable"),
            Verdict.Limited => L.T("Подходит с ограничениями", "Suitable with limits"),
            Verdict.Problems => L.T("Возможно, будут проблемы", "Problems are possible"),
            _ => L.T("Недостаточно данных для оценки", "Not enough data")
        };
    }
}
