using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PCPulse
{
    /// <summary>Атомарное JSON-хранилище: запись во временный файл и замена, с резервной копией.</summary>
    public static class Json
    {
        static readonly JsonSerializerOptions Opt = new() { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static void Save<T>(string path, T value)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(value, Opt));
                if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
                else File.Move(tmp, path);
            }
            catch (Exception e) { Log.Write("save " + path + ": " + e.Message); }
        }

        public static T Load<T>(string path) where T : class, new()
        {
            foreach (var p in new[] { path, path + ".bak" })
            {
                try
                {
                    if (File.Exists(p)) return JsonSerializer.Deserialize<T>(File.ReadAllText(p), Opt) ?? new T();
                }
                catch (Exception e)
                {
                    Log.Write("load " + p + ": " + e.Message);
                    try { File.Copy(p, p + ".corrupt", true); } catch { }
                }
            }
            return new T();
        }
    }

    public static class Log
    {
        public static string Dir;
        static readonly object Sync = new();
        public static void Write(string msg)
        {
            if (Dir == null) return;
            try
            {
                lock (Sync)
                {
                    var p = Path.Combine(Dir, "pcpulse.log");
                    if (File.Exists(p) && new FileInfo(p).Length > 512 * 1024) File.Delete(p);
                    File.AppendAllText(p, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}{Environment.NewLine}");
                }
            }
            catch { }
        }
    }

    public class Settings
    {
        public string Theme { get; set; } = "dark";      // dark | light | auto
        public string PurpleAccent { get; set; } = "";   // пусто = цвет стиля
        public bool NewYear { get; set; } = true;          // применяется после перезапуска
        public bool Snow { get; set; } = true;
        public bool Garland { get; set; } = true;
        public int SnowAmount { get; set; } = 1;
        public bool SnowPauseInGame { get; set; } = true;
        public bool Glass { get; set; } = true;
        public bool GlassDesktop { get; set; } = true;     // размытие того, что за окном (Windows 11)
        public int GlassTransparency { get; set; } = 55;
        public int GlassShine { get; set; } = 55;
        public int UiScale { get; set; } = 110;
        public bool Animations { get; set; } = true;
        public int UpdateMs { get; set; } = 1000;
        public bool ShowTemps { get; set; } = true;
        public bool ShowGraphs { get; set; } = true;
        public bool ReadExternalSensors { get; set; } = true;
        public bool AutoMonitorGames { get; set; } = true;
        public bool AutoDetectGames { get; set; } = true;
        public bool AutoResults { get; set; } = true;
        public bool NotifySessionEnd { get; set; } = true;
        public bool NotifySessionStart { get; set; } = true;
        public bool NotifyUnusualLoad { get; set; } = true;
        public bool SaveHistory { get; set; } = true;
        public int KeepDays { get; set; } = 0;             // 0 = бессрочно
        public int MinSessionSec { get; set; } = 30;
        public bool Autostart { get; set; }
        public bool MinimizeToTray { get; set; } = true;   // крестик прячет в трей
        public bool TrayHintShown { get; set; }
        public bool StartMinimized { get; set; }
        public string Language { get; set; } = "ru";
        public bool AutoYear { get; set; } = true;
        public string YearPeriod { get; set; } = "year";   // year | month
        public string LastRecapOffered { get; set; }
        public bool Overlay { get; set; }
        public double OverlayX { get; set; } = -1;
        public double OverlayY { get; set; } = -1;
        public bool StorageNoticeShown { get; set; }
        // Честность итогов: что могло не попасть в статистику.
        public List<DateTime> HistoryDeletions { get; set; } = new();
        public List<DateTime> RecordingDisabled { get; set; } = new();
    }

    public class HistoryStore
    {
        readonly string _path;
        readonly object _sync = new();
        List<Session> _items;
        public event Action Changed;

        public HistoryStore(string dir)
        {
            _path = Path.Combine(dir, "history.json");
            _items = Json.Load<List<Session>>(_path);
        }

        public List<Session> All() { lock (_sync) return _items.OrderByDescending(s => s.Start).ToList(); }
        public Session Get(string id) { lock (_sync) return _items.FirstOrDefault(s => s.Id == id); }
        public void Add(Session s) { lock (_sync) { _items.RemoveAll(x => x.Id == s.Id); _items.Add(s); Save(); } Changed?.Invoke(); }
        public void Update() { lock (_sync) Save(); }
        public bool Delete(string id) { bool r; lock (_sync) { r = _items.RemoveAll(s => s.Id == id) > 0; if (r) { Save(); Purge(); } } if (r) Changed?.Invoke(); return r; }
        public void Clear() { lock (_sync) { _items.Clear(); Save(); Purge(); } Changed?.Invoke(); }
        public int Trim(int keepDays)
        {
            if (keepDays <= 0) return 0;
            int n;
            lock (_sync) { n = _items.RemoveAll(s => s.Start < DateTime.Now.AddDays(-keepDays)); if (n > 0) { Save(); Purge(); } }
            if (n > 0) Changed?.Invoke();
            return n;
        }
        public long SizeBytes => File.Exists(_path) ? new FileInfo(_path).Length : 0;
        void Save() => Json.Save(_path, _items);
        /// <summary>Удалённые записи не должны оставаться в резервной копии.</summary>
        void Purge() { try { File.Delete(_path + ".bak"); } catch { } }
    }

    public class HourBucket
    {
        public DateTime Hour { get; set; }
        public int N { get; set; }
        public double Cpu { get; set; }
        public double Ram { get; set; }
        public double Gpu { get; set; }
        public int GpuN { get; set; }
        public double CpuMax { get; set; }
        public double RamMax { get; set; }
        public double GpuMax { get; set; }
        public double Sec { get; set; }
        public double HighSec { get; set; }
    }

    /// <summary>Почасовая статистика работы ПК (суммы, чтобы считать средние за неделю и месяц).</summary>
    public class UsageStore
    {
        readonly string _path;
        public List<HourBucket> Hours;
        DateTime _lastSave = DateTime.Now;

        public UsageStore(string dir)
        {
            _path = Path.Combine(dir, "usage.json");
            Hours = Json.Load<List<HourBucket>>(_path);
        }

        public void Add(Sample s, double dtSec)
        {
            lock (Hours)
            {
                var h = new DateTime(s.Time.Year, s.Time.Month, s.Time.Day, s.Time.Hour, 0, 0);
                var b = Hours.Count > 0 && Hours[^1].Hour == h ? Hours[^1] : null;
                if (b == null) { Hours.Add(b = new HourBucket { Hour = h }); Hours.RemoveAll(x => x.Hour < h.AddDays(-400)); }
                b.N++; b.Cpu += s.Cpu; b.Ram += s.Ram; b.Sec += dtSec;
                b.CpuMax = Math.Max(b.CpuMax, s.Cpu); b.RamMax = Math.Max(b.RamMax, s.Ram);
                if (s.Gpu.HasValue) { b.Gpu += s.Gpu.Value; b.GpuN++; b.GpuMax = Math.Max(b.GpuMax, s.Gpu.Value); }
                if (Levels.Of(s) >= 2) b.HighSec += dtSec;
            }
            if ((DateTime.Now - _lastSave).TotalSeconds > 60) Save();
        }

        public List<HourBucket> Since(DateTime t) { lock (Hours) return Hours.Where(h => h.Hour >= t).ToList(); }
        public void Save() { _lastSave = DateTime.Now; lock (Hours) Json.Save(_path, Hours); }
        public void Clear() { lock (Hours) Hours.Clear(); Save(); try { File.Delete(_path + ".bak"); } catch { } }
        public long SizeBytes => File.Exists(_path) ? new FileInfo(_path).Length : 0;
    }

    public static class Levels
    {
        /// <summary>0 низкая, 1 умеренная, 2 высокая, 3 критическая.</summary>
        public static int Of(Sample s)
        {
            double cpu = s.Cpu, ram = s.Ram, gpu = s.Gpu ?? 0;
            // Полная загрузка видеокарты в игре нормальна, поэтому сама по себе это «высокая», но не «критическая».
            if (cpu >= 92 || ram >= 94 || s.CpuTemp >= 95 || s.GpuTemp >= 90) return 3;
            if (cpu >= 75 || ram >= 85 || gpu >= 85) return 2;
            if (cpu >= 40 || ram >= 65 || gpu >= 40) return 1;
            return 0;
        }

        public static string Name(int level) => level switch
        {
            0 => L.T("Низкая нагрузка", "Low load"),
            1 => L.T("Умеренная нагрузка", "Moderate load"),
            2 => L.T("Высокая нагрузка", "High load"),
            _ => L.T("Критически высокая нагрузка", "Critical load")
        };

        public static string Explain(Sample s)
        {
            int level = Of(s);
            if (level == 0) return L.T("Сейчас компьютер работает спокойно. Большая часть ресурсов свободна.", "Your PC is calm right now. Most resources are free.");
            var who = new List<string>();
            double limit = level == 1 ? 40 : 75;
            if (s.Cpu >= limit) who.Add(L.T($"процессор ({s.Cpu:0} %)", $"processor ({s.Cpu:0}%)"));
            if (s.Ram >= (level == 1 ? 65 : 85)) who.Add(L.T($"оперативная память ({s.Ram:0} %)", $"memory ({s.Ram:0}%)"));
            if (s.Gpu >= (level == 1 ? 40 : 85)) who.Add(L.T($"видеокарта ({s.Gpu:0} %)", $"graphics card ({s.Gpu:0}%)"));
            if (s.CpuTemp >= 95 || s.GpuTemp >= 90) who.Add(L.T("высокая температура", "high temperature"));
            var list = string.Join(", ", who);
            return level switch
            {
                1 => L.T($"Компьютер занят умеренно: {list}. Запас ресурсов ещё есть.", $"Moderately busy: {list}. There is still headroom."),
                2 => L.T($"Компьютер заметно загружен: {list}. Тяжёлые программы могут работать медленнее.", $"Heavily loaded: {list}. Demanding apps may slow down."),
                _ => L.T($"Ресурсы почти исчерпаны: {list}. Стоит закрыть ненужные программы.", $"Resources are nearly exhausted: {list}. Consider closing apps you don't need.")
            };
        }
    }
}
