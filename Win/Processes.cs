using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace PCPulse.Win
{
    public enum ProcKind { App, Background, System }

    public class ProcInfo
    {
        public int Pid;
        public string Name, Path, Title;
        public double Cpu, RamMb, DiskBps;
        public double? Gpu;
        public ProcKind Kind;
        public bool Hung, CanClose;
        public IntPtr Window;
        public DateTime Started;
    }

    public class ProcessSampler
    {
        readonly Dictionary<int, (long created, long cpu, ulong io)> _prev = new();
        DateTime _prevAt = DateTime.MinValue;
        static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        static readonly int Session = Process.GetCurrentProcess().SessionId;
        static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
        {
            "system","idle","registry","smss","csrss","wininit","winlogon","services","lsass","lsaiso","svchost","dwm","fontdrvhost","explorer",
            "sihost","taskhostw","ctfmon","runtimebroker","searchhost","searchapp","startmenuexperiencehost","shellexperiencehost","textinputhost",
            "applicationframehost","systemsettings","lockapp","spoolsv","audiodg","conhost","wudfhost","memory compression","secure system",
            "msmpeng","nissrv","securityhealthservice","securityhealthsystray","smartscreen","dllhost","wmiprvse","searchindexer","vmmem",
            "shellhost","widgets","widgetservice","phoneexperiencehost","crossdeviceservice",
            // драйверы, звук, видеокарты и античиты: завершать опасно
            "nvcontainer","nvdisplay.container","atiesrxx","atieclxx","amdrsserv","igfxem","igfxcuiservice","rtkauduservice64",
            "vgc","vgtray","easyanticheat","easyanticheat_eos","beservice"
        };

        public static bool IsProtected(string name, string path, int session, int pid)
        {
            if (pid <= 4 || Protected.Contains(name)) return true;
            if (path == null) return true;                                   // нет доступа — считаем системным
            if (path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase)) return true;
            if (path.IndexOf("\\Windows Defender", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return session != Session;
        }

        public List<ProcInfo> Sample(Dictionary<int, double> gpuByPid)
        {
            var now = DateTime.Now;
            double sec = _prevAt == DateTime.MinValue ? 0 : (now - _prevAt).TotalSeconds;
            _prevAt = now;
            var windows = Native.AppWindows();
            var byPid = windows.GroupBy(w => w.Pid).ToDictionary(g => g.Key, g => g.First());
            var res = new List<ProcInfo>();
            var alive = new HashSet<int>();
            int self = Environment.ProcessId;

            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    if (p.Id == 0) continue;
                    var info = new ProcInfo { Pid = p.Id, Name = p.ProcessName };
                    try { info.RamMb = p.WorkingSet64 / 1048576.0; } catch { }
                    int session = -1; try { session = p.SessionId; } catch { }
                    bool critical = false;
                    var h = Native.OpenProcess(0x1000 /*QUERY_LIMITED*/, false, p.Id);
                    if (h != IntPtr.Zero)
                    {
                        info.Path = Native.ProcessPath(h);
                        Native.IsProcessCritical(h, out critical);
                        if (Native.GetProcessTimes(h, out var created, out _, out var k, out var u))
                        {
                            long cpu = k + u; ulong io = 0;
                            if (Native.GetProcessIoCounters(h, out var c)) io = c.ReadBytes + c.WriteBytes;
                            try { info.Started = DateTime.FromFileTime(created); } catch { }
                            if (sec > 0 && _prev.TryGetValue(p.Id, out var old) && old.created == created)
                            {
                                info.Cpu = Math.Max(0, Math.Min(100, (cpu - old.cpu) / 1e7 / sec / Environment.ProcessorCount * 100));
                                info.DiskBps = io >= old.io ? (io - old.io) / sec : 0;
                            }
                            _prev[p.Id] = (created, cpu, io);
                            alive.Add(p.Id);
                        }
                        Native.CloseHandle(h);
                    }
                    if (gpuByPid.Count > 0) info.Gpu = gpuByPid.TryGetValue(p.Id, out var g) ? g : 0;
                    bool prot = critical || IsProtected(info.Name, info.Path, session, p.Id);
                    if (byPid.TryGetValue(p.Id, out var w)) { info.Title = w.Title; info.Window = w.Handle; info.Hung = Native.IsHungAppWindow(w.Handle); }
                    info.Kind = prot && p.Id != self ? ProcKind.System : info.Window != IntPtr.Zero ? ProcKind.App : ProcKind.Background;
                    info.CanClose = !prot && p.Id != self;
                    res.Add(info);
                }
            }
            foreach (var dead in _prev.Keys.Where(k => !alive.Contains(k)).ToList()) _prev.Remove(dead);
            return res;
        }

        /// <summary>Сторонние приложения с открытыми окнами (для режима «Без приложений»).</summary>
        public static List<ProcInfo> OpenUserApps()
        {
            var res = new List<ProcInfo>();
            int self = Environment.ProcessId;
            foreach (var w in Native.AppWindows())
            {
                if (w.Pid == self || res.Any(r => r.Pid == w.Pid)) continue;
                try
                {
                    using var p = Process.GetProcessById(w.Pid);
                    string path = null;
                    var h = Native.OpenProcess(0x1000, false, w.Pid);
                    if (h != IntPtr.Zero) { path = Native.ProcessPath(h); Native.CloseHandle(h); }
                    // Приложения из Store лежат в WindowsApps и тоже считаются пользовательскими.
                    bool system = p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)
                        ? !w.Title.Any() || IsDesktopOnly(w)
                        : Protected.Contains(p.ProcessName) || (path != null && path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase));
                    // Окно проводника с папкой — тоже приложение пользователя.
                    if (system) continue;
                    string name = w.Title;
                    try { var d = path == null ? null : FileVersionInfo.GetVersionInfo(path).FileDescription; if (!string.IsNullOrWhiteSpace(d)) name = d; } catch { }
                    if (res.Any(r => r.Path != null && r.Path == path)) continue;
                    res.Add(new ProcInfo { Pid = w.Pid, Name = name, Title = w.Title, Path = path, Window = w.Handle });
                }
                catch { }
            }
            return res.OrderBy(r => r.Name).ToList();
        }

        static bool IsDesktopOnly(Native.TopWindow w)
        {
            var cls = new System.Text.StringBuilder(128);
            Native.GetClassName(w.Handle, cls, 128);
            return cls.ToString() != "CabinetWClass";
        }

        /// <summary>Мягкое закрытие: как крестик окна, программа может спросить о сохранении.</summary>
        public static bool RequestClose(ProcInfo p)
            => p.CanClose && p.Window != IntPtr.Zero && Native.PostMessage(p.Window, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);

        /// <summary>Принудительное завершение только пользовательских процессов, с повторной проверкой.</summary>
        public static string Kill(ProcInfo info)
        {
            try
            {
                using var p = Process.GetProcessById(info.Pid);
                string path = null; bool critical = false;
                var h = Native.OpenProcess(0x1000, false, p.Id);
                if (h != IntPtr.Zero) { path = Native.ProcessPath(h); Native.IsProcessCritical(h, out critical); Native.CloseHandle(h); }
                if (critical || p.Id == Environment.ProcessId || IsProtected(p.ProcessName, path, p.SessionId, p.Id) || !string.Equals(path, info.Path, StringComparison.OrdinalIgnoreCase))
                    return L.T("Этот процесс защищён от завершения.", "This process is protected.");
                p.Kill();
                return null;
            }
            catch (Exception e) { return e.Message; }
        }
    }
}
