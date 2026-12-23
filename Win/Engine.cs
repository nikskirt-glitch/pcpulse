using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace PCPulse.Win
{
    /// <summary>
    /// Фоновый поток: замеры, определение игр, запись сессий. События приходят в поток интерфейса.
    /// </summary>
    public class Engine : IDisposable
    {
        public readonly string DataDir;
        public readonly Settings Settings;
        public readonly HistoryStore History;
        public readonly UsageStore Usage;
        public readonly GameLibrary Games;
        public readonly SystemMonitor Monitor;
        readonly GameDetector _detector = new();
        readonly ProcessSampler _bgSampler = new();
        readonly Dispatcher _ui;
        Thread _thread;
        volatile bool _stop;
        volatile bool _finishNow;
        Recorder _rec;
        int _recPid;
        DateTime _lastSeen, _lastDetect, _lastBg, _lastActiveSave, _lastSample = DateTime.Now, _lastAlert;
        int _highStreak, _ramStreak;

        public Sample Last { get; private set; }
        public readonly List<Sample> Live = new();   // последние 120 замеров, только для интерфейса
        public Recorder Active => _rec;
        public event Action<Sample> Tick;
        public event Action<GameEntry> SessionStarted;
        public event Action<Session> SessionEnded;
        public event Action<string> Unusual;

        public Engine(string dataDir, Dispatcher ui)
        {
            DataDir = dataDir; _ui = ui;
            Directory.CreateDirectory(dataDir);
            Log.Dir = dataDir;
            Settings = Json.Load<Settings>(Path.Combine(dataDir, "settings.json"));
            History = new HistoryStore(dataDir);
            Usage = new UsageStore(dataDir);
            Games = new GameLibrary(dataDir);
            Monitor = new SystemMonitor();
            RecoverActive();
            History.Trim(Settings.KeepDays);
        }

        public void SaveSettings() => Json.Save(Path.Combine(DataDir, "settings.json"), Settings);
        string ActivePath => Path.Combine(DataDir, "active.json");

        /// <summary>Если компьютер выключили во время игры, сохраняем то, что успели записать.</summary>
        void RecoverActive()
        {
            if (!File.Exists(ActivePath)) return;
            var s = Json.Load<Session>(ActivePath);
            if (s.GameName != null && s.DurationSec >= Settings.MinSessionSec && Settings.SaveHistory)
            {
                Advise(s);
                s.Note = L.T("Запись восстановлена после неожиданного завершения.", "Recovered after an unexpected shutdown.");
                History.Add(s);
            }
            DeleteActive();
        }

        void DeleteActive() { try { File.Delete(ActivePath); File.Delete(ActivePath + ".bak"); } catch { } }

        public void Start()
        {
            _thread = new Thread(Loop) { IsBackground = true, Name = "pulse-monitor", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        public void FinishCurrent() => _finishNow = true;

        void Post(Action a) => _ui.BeginInvoke(a);

        void Loop()
        {
            var bgScan = Task.Run(() => { try { Games.ScanInstalled(); } catch (Exception e) { Log.Write("scan: " + e.Message); } });
            while (!_stop)
            {
                var started = DateTime.Now;
                try { Step(); }
                catch (Exception e) { Log.Write("loop: " + e); }
                int wait = Math.Clamp(Settings.UpdateMs, 500, 10000) - (int)(DateTime.Now - started).TotalMilliseconds;
                Thread.Sleep(Math.Max(100, wait));
            }
        }

        void Step()
        {
            var s = Monitor.Read(Settings.ReadExternalSensors);
            Last = s;
            double dt = Math.Min(15, (s.Time - _lastSample).TotalSeconds);
            _lastSample = s.Time;
            if (Settings.SaveHistory) Usage.Add(s, Math.Max(0, dt));

            if ((s.Time - _lastDetect).TotalSeconds >= 3)
            {
                _lastDetect = s.Time;
                Detect(s);
            }

            if (_finishNow) { _finishNow = false; if (_rec != null) { _rec.Game.Track = _rec.Game.Track; _ignorePid = _recPid; Finish(); } }

            if (_rec != null)
            {
                _rec.Add(s);
                if ((s.Time - _lastBg).TotalSeconds >= 10) { _lastBg = s.Time; SampleBackground(); }
                if ((s.Time - _lastActiveSave).TotalSeconds >= 30) { _lastActiveSave = s.Time; Json.Save(ActivePath, Snapshot()); }
            }
            CheckUnusual(s);
            Post(() =>
            {
                Live.Add(s); if (Live.Count > 120) Live.RemoveAt(0);
                Tick?.Invoke(s);
            });
        }

        int _ignorePid;

        void Detect(Sample s)
        {
            if (!Settings.AutoMonitorGames) { if (_rec != null) Finish(); return; }
            var found = _detector.Find(Games, Settings.AutoDetectGames, _rec?.Game.Id);
            if (found != null && found.Pid == _ignorePid) found = null;
            if (_rec == null)
            {
                if (found == null) return;
                var game = Games.Register(found.Game);
                _rec = new Recorder(game, DateTime.Now);
                _recPid = found.Pid; _lastSeen = DateTime.Now; _lastBg = DateTime.MinValue;
                _bgSampler.Sample(Monitor.GpuByPid);
                Post(() => SessionStarted?.Invoke(game));
            }
            else if (found != null && (found.Game.Id == _rec.Game.Id)) { _lastSeen = DateTime.Now; _recPid = found.Pid; }
            else if ((DateTime.Now - _lastSeen).TotalSeconds >= 9) Finish(); // пауза на случай перезапуска игры
        }

        void SampleBackground()
        {
            try
            {
                var gameExe = _rec.Game.Exe;
                var list = _bgSampler.Sample(Monitor.GpuByPid)
                    .Where(p => p.Pid != _recPid && p.Pid != Environment.ProcessId && !string.Equals(p.Name + ".exe", gameExe, StringComparison.OrdinalIgnoreCase))
                    .Where(p => p.Kind != ProcKind.System)
                    .GroupBy(p => p.Name)
                    .Select(g => new BackgroundProc { Name = g.Key, Cpu = g.Sum(x => x.Cpu), RamMb = g.Sum(x => x.RamMb) })
                    .Where(b => b.Cpu >= 1 || b.RamMb >= 150);
                _rec.AddBackground(list);
            }
            catch (Exception e) { Log.Write("bg: " + e.Message); }
        }

        Session Snapshot() => _rec.Finish(DateTime.Now, Environment.ProcessorCount, Hardware.FreeGb(Hardware.SystemDrive));

        void Finish()
        {
            var session = Snapshot();
            // Конец сессии — момент, когда игру видели в последний раз.
            var rec = _rec; _rec = null;
            DeleteActive();
            if (session.DurationSec < Settings.MinSessionSec) { Post(() => SessionEnded?.Invoke(null)); return; }
            Advise(session);
            if (Settings.SaveHistory) History.Add(session);
            Post(() => SessionEnded?.Invoke(session));
        }

        void Advise(Session s)
        {
            var known = Games.ById(s.GameId)?.KnownId;
            var recent = History.All().Take(12).Reverse().SelectMany(x => x.Advice);
            s.Advice = Advisor.Choose(Advisor.Evaluate(s, known), recent);
        }

        void CheckUnusual(Sample s)
        {
            // Во время игры высокая нагрузка ожидаема, поэтому предупреждаем только вне игры.
            _highStreak = _rec == null && s.Cpu >= 90 ? _highStreak + 1 : 0;
            _ramStreak = s.Ram >= 93 ? _ramStreak + 1 : 0;
            double need = 120000.0 / Math.Clamp(Settings.UpdateMs, 500, 10000);
            if (!Settings.NotifyUnusualLoad || (DateTime.Now - _lastAlert).TotalMinutes < 30) return;
            string msg = null;
            if (_highStreak >= need) msg = L.T("Процессор уже две минуты загружен выше 90 %, хотя игра не запущена.", "CPU has been above 90% for two minutes with no game running.");
            else if (_ramStreak >= need) msg = L.T("Оперативная память почти заполнена уже две минуты.", "Memory has been almost full for two minutes.");
            if (msg == null) return;
            _lastAlert = DateTime.Now;
            Post(() => Unusual?.Invoke(msg));
        }

        public void Dispose()
        {
            _stop = true;
            _thread?.Join(3000);
            // при выходе из программы во время игры сессия не теряется
            if (_rec != null) { try { Finish(); } catch (Exception e) { Log.Write("finish on exit: " + e.Message); } }
            Usage.Save();
            SaveSettings();
            Monitor.Dispose();
        }
    }
}
