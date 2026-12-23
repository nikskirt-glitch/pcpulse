using System;
using System.Collections.Generic;
using System.Linq;

namespace PCPulse
{
    public class YearSummary
    {
        public DateTime From, To;
        public int Sessions, Games, HighLoadSessions;
        public double Hours, HighLoadHours;
        public string TopGame; public int TopGameSessions; public double TopGameHours;
        public string CpuGame; public double CpuGameAvg;
        public string RamGame; public double RamGameAvg;
        public Session Longest;
        public double[] MonthHours = new double[12];
        public List<(string name, double hours)> Ranking = new();
        public List<string> Incomplete = new();

        public static YearSummary Build(IEnumerable<Session> all, DateTime from, DateTime to, Settings st)
        {
            var list = all.Where(s => s.Start >= from && s.Start < to).ToList();
            var y = new YearSummary { From = from, To = to, Sessions = list.Count };
            if (st.HistoryDeletions.Any(d => d >= from)) y.Incomplete.Add(L.T("часть истории была удалена", "some history was deleted"));
            if (st.RecordingDisabled.Any(d => d >= from && d < to) || !st.SaveHistory || !st.AutoMonitorGames)
                y.Incomplete.Add(L.T("сбор данных выключался", "data collection was turned off"));
            if (list.Count == 0) return y;
            var games = list.GroupBy(s => s.GameName).Select(g => new
            {
                Name = g.Key, Count = g.Count(), Hours = g.Sum(x => x.DurationSec) / 3600,
                Cpu = Weighted(g, x => x.Cpu), Ram = Weighted(g, x => x.Ram)
            }).ToList();
            y.Games = games.Count;
            y.Hours = games.Sum(g => g.Hours);
            var top = games.OrderByDescending(g => g.Hours).First();
            y.TopGame = top.Name; y.TopGameHours = top.Hours; y.TopGameSessions = top.Count;
            var cpu = games.OrderByDescending(g => g.Cpu).First(); y.CpuGame = cpu.Name; y.CpuGameAvg = cpu.Cpu;
            var ram = games.OrderByDescending(g => g.Ram).First(); y.RamGame = ram.Name; y.RamGameAvg = ram.Ram;
            y.Longest = list.OrderByDescending(s => s.DurationSec).First();
            y.HighLoadSessions = list.Count(s => s.DurationSec > 0 && s.HighLoadSec / s.DurationSec > 0.25);
            y.HighLoadHours = list.Sum(s => s.HighLoadSec) / 3600;
            foreach (var s in list) y.MonthHours[s.Start.Month - 1] += s.DurationSec / 3600;
            y.Ranking = games.OrderByDescending(g => g.Hours).Take(5).Select(g => (g.Name, g.Hours)).ToList();
            return y;
        }

        static double Weighted(IEnumerable<Session> s, Func<Session, Stat> get)
        {
            double sum = 0, w = 0;
            foreach (var x in s) { var st = get(x); if (st == null) continue; var d = Math.Max(1, x.DurationSec); sum += st.Avg * d; w += d; }
            return w > 0 ? sum / w : 0;
        }
    }

    public class GameDemand
    {
        public string Name; public int Sessions; public double Cpu, Ram, Score; public double? Gpu;

        /// <summary>Рейтинг требовательности: среднее по CPU, RAM и GPU (что измерено).</summary>
        public static List<GameDemand> Rank(IEnumerable<Session> all)
            => all.Where(s => s.Cpu != null && s.Ram != null).GroupBy(s => s.GameName).Select(g =>
            {
                var gpu = g.Where(x => x.Gpu != null).ToList();
                var d = new GameDemand { Name = g.Key, Sessions = g.Count(), Cpu = g.Average(x => x.Cpu.Avg), Ram = g.Average(x => x.Ram.Avg), Gpu = gpu.Count > 0 ? gpu.Average(x => x.Gpu.Avg) : null };
                d.Score = d.Gpu.HasValue ? (d.Cpu + d.Ram + d.Gpu.Value) / 3 : (d.Cpu + d.Ram) / 2;
                return d;
            }).OrderByDescending(d => d.Score).ToList();
    }
}
