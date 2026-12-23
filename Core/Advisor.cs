using System;
using System.Collections.Generic;
using System.Linq;

namespace PCPulse
{
    public class Situation
    {
        public string Key, Category, Pool;
        public int Severity;
        public string[] Ru, En;
    }

    public static partial class Phrases
    {
        public static readonly Dictionary<string, Situation> All = new();
        static readonly Dictionary<string, (string[] ru, string[] en)> Pools = new();
        static readonly Dictionary<string, (string ru, string en)> Cats = new();
        static Phrases() { Fill(); }
        static partial void Fill();
        static void Pool(string k, string[] ru, string[] en) => Pools[k] = (ru, en);
        static void Add(string key, string cat, int sev, string pool, string[] ru, string[] en)
            => All[key] = new Situation { Key = key, Category = cat, Severity = sev, Pool = pool, Ru = ru, En = en };
        static void Category(string k, string ru, string en) => Cats[k] = (ru, en);
        public static string CategoryName(string k) => Cats.TryGetValue(k, out var c) ? L.T(c.ru, c.en) : k;
        public static int AdviceCount(Situation s) => s.Pool == "" ? 1 : Pools[s.Pool].ru.Length;
        public static int TotalVariants => All.Values.Sum(s => s.Ru.Length * AdviceCount(s));
        public static string[] Advice(Situation s) => s.Pool == "" ? null : L.En ? Pools[s.Pool].en : Pools[s.Pool].ru;
    }

    public class Finding
    {
        public string Key;
        public double Avg, Max, Share;
        public string Proc;
    }

    /// <summary>Локальный анализ по правилам и порогам. Только измеренные значения.</summary>
    public static class Advisor
    {
        public static List<Finding> Evaluate(Session s, string knownGameId)
        {
            var f = new List<Finding>();
            void Add(string key, Stat st = null, double share = 0, string proc = null)
                => f.Add(new Finding { Key = key, Avg = st?.Avg ?? 0, Max = st?.Max ?? 0, Share = share * 100, Proc = proc });

            if (s.DurationSec < 180) Add("short");

            if (s.Cpu != null)
            {
                if (s.CpuHighShare > 0.30) Add("cpu_crit", s.Cpu, s.CpuHighShare);
                else if (s.Cpu.Avg > 70 || s.CpuHighShare > 0.12) Add("cpu_high", s.Cpu, s.CpuHighShare);
                else if (s.Cpu.Max >= 95 && s.Cpu.Avg < 55) Add("cpu_spikes", s.Cpu);
                else Add("cpu_ok", s.Cpu);
            }
            if (s.Ram != null)
            {
                if (s.Ram.Max >= 93 || s.RamHighShare > 0.2) Add("ram_full", s.Ram, s.RamHighShare);
                else if (s.Ram.Avg > 80) Add("ram_high", s.Ram);
                else Add("ram_ok", s.Ram);
            }
            if (s.Gpu != null)
            {
                if (s.Gpu.Avg < 50 && s.Cpu != null && s.Cpu.Avg > 70) Add("gpu_low_cpu", s.Gpu);
                else if (s.Gpu.Avg >= 90) Add("gpu_max", s.Gpu);
                else if (s.Gpu.Avg >= 70) Add("gpu_high", s.Gpu);
                else Add("gpu_ok", s.Gpu);
            }
            bool cpuHot = s.CpuTemp?.Max >= 90, gpuHot = s.GpuTemp?.Max >= 84;
            if (cpuHot) Add("cpu_hot", s.CpuTemp);
            if (gpuHot) Add("gpu_hot", s.GpuTemp);
            if (!cpuHot && !gpuHot && (s.CpuTemp != null || s.GpuTemp != null))
                Add("temp_ok", new Stat { Max = Math.Max(s.CpuTemp?.Max ?? 0, s.GpuTemp?.Max ?? 0) });
            if (s.DiskBusyShare > 0.10) Add("disk_busy", s.Disk, s.DiskBusyShare);
            if (s.SystemDiskFreeGb > 0 && s.SystemDiskFreeGb < 10) Add("disk_low", new Stat { Avg = s.SystemDiskFreeGb });

            if (s.Background != null && s.Background.Count > 0)
            {
                var top = s.Background.OrderByDescending(p => p.Cpu * 100 + p.RamMb).First();
                if (s.Background.Sum(p => p.Cpu) > 15 || s.Background.Sum(p => p.RamMb) > 3000) Add("bg_heavy", proc: top.Name);
                else Add("bg_ok");
            }
            if (s.DurationSec >= 180)
            {
                if (s.CpuStdDev > 20) Add("unstable"); else Add("stable");
                bool severe = f.Any(x => Phrases.All[x.Key].Severity >= 3);
                bool mid = f.Any(x => Phrases.All[x.Key].Severity == 2) || s.Gpu?.Avg >= 90;
                Add(severe ? "bad" : mid ? "mid" : "good");
            }
            // игровой совет только когда есть что улучшать
            if (knownGameId != null && Phrases.All.ContainsKey("game_" + knownGameId)
                && f.Any(x => Phrases.All[x.Key].Severity >= 2 || x.Key == "gpu_max"))
                Add("game_" + knownGameId);
            return f;
        }

        /// <summary>Выбирает формулировки, избегая недавно показанных.</summary>
        public static List<PhraseRef> Choose(List<Finding> findings, IEnumerable<PhraseRef> recent, Random rnd = null)
        {
            rnd ??= new Random();
            var used = recent.ToList();
            var res = new List<PhraseRef>();
            var usedAdv = new HashSet<string>();
            foreach (var f in findings)
            {
                var s = Phrases.All[f.Key];
                int obs = Fresh((L.En ? s.En : s.Ru).Length, used.Where(u => u.Situation == f.Key).Select(u => u.Obs), rnd);
                int n = Phrases.Advice(s)?.Length ?? 1;
                var block = used.Where(u => Phrases.All.TryGetValue(u.Situation, out var o) && o.Pool == s.Pool).Select(u => u.Adv).ToList();
                int adv = Fresh(n, block, rnd);
                for (int i = 0; i < n && usedAdv.Contains(s.Pool + adv); i++) adv = (adv + 1) % n;
                usedAdv.Add(s.Pool + adv);
                res.Add(new PhraseRef { Situation = f.Key, Obs = obs, Adv = adv });
            }
            return res;
        }

        static int Fresh(int n, IEnumerable<int> history, Random rnd)
        {
            var recentSet = history.Reverse().Take(n - 1).ToHashSet();
            var free = Enumerable.Range(0, n).Where(i => !recentSet.Contains(i)).ToList();
            return free.Count > 0 ? free[rnd.Next(free.Count)] : rnd.Next(n);
        }

        public static (string category, string text, int severity) Render(PhraseRef p, Session s, string knownGameId)
        {
            if (!Phrases.All.TryGetValue(p.Situation, out var sit)) return ("", "", 0);
            var f = Evaluate(s, knownGameId).FirstOrDefault(x => x.Key == p.Situation) ?? new Finding();
            var obs = L.En ? sit.En : sit.Ru;
            var text = obs[p.Obs % obs.Length]
                .Replace("{avg}", f.Avg.ToString("0")).Replace("{max}", f.Max.ToString("0"))
                .Replace("{share}", f.Share.ToString("0")).Replace("{proc}", f.Proc ?? "").Replace("{game}", s.GameName);
            var adv = Phrases.Advice(sit);
            if (adv != null) text += " " + adv[p.Adv % adv.Length];
            return (Phrases.CategoryName(sit.Category), text, sit.Severity);
        }

        /// <summary>Вывод для экрана результатов: сначала самое важное.</summary>
        public static List<(string category, string text, int severity)> Conclusion(Session s, string knownGameId)
            => s.Advice.Select(p => Render(p, s, knownGameId)).Where(x => x.text != "")
                .OrderByDescending(x => x.severity).ToList();
    }
}
