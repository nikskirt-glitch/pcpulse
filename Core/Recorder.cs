using System;
using System.Collections.Generic;
using System.Linq;

namespace PCPulse
{
    class Acc
    {
        public double Sum, Max; public int N;
        public void Add(double? v) { if (!v.HasValue) return; Sum += v.Value; Max = N == 0 ? v.Value : Math.Max(Max, v.Value); N++; }
        public Stat ToStat() => N == 0 ? null : new Stat { Avg = Sum / N, Max = Max, Count = N };
    }

    /// <summary>Накапливает замеры одной игровой сессии.</summary>
    public class Recorder
    {
        public GameEntry Game { get; }
        public DateTime Start { get; }
        public double DurationSec { get; private set; }
        readonly Acc _cpu = new(), _ram = new(), _gpu = new(), _ct = new(), _gt = new(), _disk = new();
        double _cpuHi, _gpuHi, _ramHi, _diskHi, _high, _cpuSq;
        int _n, _stride = 1;
        DateTime _last;
        double _ramTotal;
        readonly List<SeriesPoint> _series = new();
        readonly Dictionary<string, (double cpu, double ram, int n)> _bg = new(StringComparer.OrdinalIgnoreCase);
        int _bgSnapshots;

        public Recorder(GameEntry game, DateTime start) { Game = game; Start = start; _last = start; }

        public void Add(Sample s)
        {
            double dt = (s.Time - _last).TotalSeconds;
            _last = s.Time;
            if (dt < 0 || dt > 30) dt = 0; // сон или перевод часов
            DurationSec += dt;
            _n++;
            _cpu.Add(s.Cpu); _ram.Add(s.Ram); _gpu.Add(s.Gpu); _ct.Add(s.CpuTemp); _gt.Add(s.GpuTemp); _disk.Add(s.Disk);
            _cpuSq += s.Cpu * s.Cpu;
            _ramTotal = s.RamTotalGb;
            if (s.Cpu >= 85) _cpuHi++;
            if (s.Gpu >= 95) _gpuHi++;
            if (s.Ram >= 90) _ramHi++;
            if (s.Disk >= 80) _diskHi++;
            if (Levels.Of(s) >= 2) _high += dt;
            if (_n % _stride == 0 || _series.Count == 0)
            {
                _series.Add(new SeriesPoint { T = Math.Round(DurationSec, 1), Cpu = R(s.Cpu), Ram = R(s.Ram), Gpu = R(s.Gpu), CpuTemp = R(s.CpuTemp), GpuTemp = R(s.GpuTemp) });
                if (_series.Count > 600)
                {
                    // прореживаем вдвое, чтобы многочасовая игра не раздувала файл
                    for (int i = _series.Count - 2; i > 0; i -= 2) _series.RemoveAt(i);
                    _stride *= 2;
                }
            }
        }

        static double R(double v) => Math.Round(v, 1);
        static double? R(double? v) => v.HasValue ? Math.Round(v.Value, 1) : null;

        public void AddBackground(IEnumerable<BackgroundProc> procs)
        {
            _bgSnapshots++;
            foreach (var p in procs)
            {
                _bg.TryGetValue(p.Name, out var v);
                _bg[p.Name] = (v.cpu + p.Cpu, v.ram + p.RamMb, v.n + 1);
            }
        }

        public Session Finish(DateTime end, int logicalCores, double sysDiskFreeGb)
        {
            double n = Math.Max(1, _n), avg = _cpu.N > 0 ? _cpu.Sum / _cpu.N : 0;
            return new Session
            {
                GameId = Game.Id, GameName = Game.Name, Start = Start, End = end, DurationSec = DurationSec,
                Cpu = _cpu.ToStat(), Ram = _ram.ToStat(), Gpu = _gpu.ToStat(), CpuTemp = _ct.ToStat(), GpuTemp = _gt.ToStat(), Disk = _disk.ToStat(),
                CpuHighShare = _cpuHi / n, GpuHighShare = _gpuHi / n, RamHighShare = _ramHi / n, DiskBusyShare = _diskHi / n,
                HighLoadSec = _high, CpuStdDev = Math.Sqrt(Math.Max(0, _cpuSq / n - avg * avg)),
                LogicalCores = logicalCores, RamTotalGb = _ramTotal, SystemDiskFreeGb = sysDiskFreeGb,
                Series = _series,
                Background = _bg.Select(k => new BackgroundProc { Name = k.Key, Cpu = k.Value.cpu / Math.Max(1, _bgSnapshots), RamMb = k.Value.ram / k.Value.n })
                    .OrderByDescending(p => p.Cpu * 100 + p.RamMb).Take(8).ToList()
            };
        }
    }
}
