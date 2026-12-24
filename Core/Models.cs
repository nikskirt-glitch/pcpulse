using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PCPulse
{
    public static class L
    {
        public static bool En;
        public static string T(string ru, string en) => En ? en : ru;
        public static CultureInfo Culture => CultureInfo.GetCultureInfo(En ? "en-US" : "ru-RU");
    }

    /// <summary>Один замер. null = датчик недоступен.</summary>
    public class Sample
    {
        public DateTime Time = DateTime.Now;
        public double Cpu, Ram;
        public double RamUsedGb, RamTotalGb;
        public double? Gpu, Disk, CpuTemp, GpuTemp, VramUsedGb;
        public double ReadBps, WriteBps, NetDownBps, NetUpBps;
    }

    public class Stat
    {
        public double Avg { get; set; }
        public double Max { get; set; }
        public int Count { get; set; }
    }

    public class SeriesPoint
    {
        public double T { get; set; }
        public double Cpu { get; set; }
        public double Ram { get; set; }
        public double? Gpu { get; set; }
        public double? CpuTemp { get; set; }
        public double? GpuTemp { get; set; }
    }

    public class BackgroundProc
    {
        public string Name { get; set; }
        public double Cpu { get; set; }
        public double RamMb { get; set; }
    }

    public class PhraseRef
    {
        public string Situation { get; set; }
        public int Obs { get; set; }
        public int Adv { get; set; }
    }

    public class Session
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string GameId { get; set; }
        public string GameName { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        /// <summary>Только реально измеренное время (сон компьютера не считается).</summary>
        public double DurationSec { get; set; }
        public Stat Cpu { get; set; }
        public Stat Ram { get; set; }
        public Stat Gpu { get; set; }
        public Stat CpuTemp { get; set; }
        public Stat GpuTemp { get; set; }
        public Stat Disk { get; set; }
        public double CpuHighShare { get; set; }
        public double GpuHighShare { get; set; }
        public double RamHighShare { get; set; }
        public double DiskBusyShare { get; set; }
        public double HighLoadSec { get; set; }
        public double CpuStdDev { get; set; }
        public int LogicalCores { get; set; }
        public double RamTotalGb { get; set; }
        public double SystemDiskFreeGb { get; set; }
        public List<SeriesPoint> Series { get; set; } = new();
        public List<BackgroundProc> Background { get; set; } = new();
        public List<PhraseRef> Advice { get; set; } = new();
        public string Note { get; set; }
    }

    public class GameEntry
    {
        public int Preset { get; set; } = -1;   // уровень графики, выбранный пользователем

        public string Id { get; set; }
        public string Name { get; set; }
        public string Exe { get; set; }
        public string Path { get; set; }
        public string IconPath { get; set; }
        public bool Track { get; set; } = true;
        public bool Manual { get; set; }
        /// <summary>Пользователь удалил игру из списка: не добавлять снова.</summary>
        public bool Removed { get; set; }
        public string KnownId { get; set; }
        public DateTime Added { get; set; } = DateTime.Now;
    }

    public static class Fmt
    {
        public static string Pct(double? v) => v.HasValue ? Math.Round(v.Value).ToString("0") + " %" : NA;
        public static string Temp(double? v) => v.HasValue ? Math.Round(v.Value).ToString("0") + " °C" : NA;
        public static string NA => L.T("Недоступно", "Unavailable");
        public static string Rate(double bps)
        {
            if (bps >= 1048576) return (bps / 1048576).ToString("0.0", L.Culture) + L.T(" МБ/с", " MB/s");
            if (bps >= 1024) return (bps / 1024).ToString("0", L.Culture) + L.T(" КБ/с", " KB/s");
            return Math.Round(bps) + L.T(" Б/с", " B/s");
        }
        public static string Gb(double gb) => gb.ToString("0.0", L.Culture) + L.T(" ГБ", " GB");
        public static string Size(long bytes) => bytes >= 1048576 ? (bytes / 1048576.0).ToString("0.0", L.Culture) + L.T(" МБ", " MB") : (bytes / 1024.0).ToString("0", L.Culture) + L.T(" КБ", " KB");
        public static string Dur(double sec)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, sec));
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours} {L.T("ч", "h")} {t.Minutes:00} {L.T("мин", "min")}";
            if (t.TotalMinutes >= 1) return $"{t.Minutes} {L.T("мин", "min")} {t.Seconds:00} {L.T("с", "s")}";
            return $"{t.Seconds} {L.T("с", "s")}";
        }
        public static string Date(DateTime d) => d.ToString("d MMMM yyyy, HH:mm", L.Culture);
    }
}
