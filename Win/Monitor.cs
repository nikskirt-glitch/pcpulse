using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace PCPulse.Win
{
    /// <summary>Видеокарты через D3DKMT — тот же источник, что у диспетчера задач Windows.</summary>
    public class GpuAdapters
    {
        [StructLayout(LayoutKind.Sequential)] struct ADAPTERINFO { public uint Handle; public uint LuidLow; public int LuidHigh; public uint Sources; public int Precise; }
        [StructLayout(LayoutKind.Sequential)] struct ENUM2 { public uint Num; public IntPtr Adapters; }
        [StructLayout(LayoutKind.Sequential)] struct QUERY { public uint Handle; public int Type; public IntPtr Data; public uint Size; }
        [StructLayout(LayoutKind.Sequential)] struct CLOSE { public uint Handle; }
        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref ENUM2 e);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref QUERY q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref CLOSE c);

        public class Adapter { public string Name; public double VramGb; public double SharedGb; public uint Handle; public string Luid; public double? TempC; }
        public List<Adapter> List = new();
        public Adapter Primary => List.OrderByDescending(a => a.VramGb).ThenByDescending(a => a.SharedGb).FirstOrDefault();

        public GpuAdapters()
        {
            try
            {
                var e = new ENUM2 { Num = 32, Adapters = Marshal.AllocHGlobal(32 * Marshal.SizeOf<ADAPTERINFO>()) };
                if (D3DKMTEnumAdapters2(ref e) == 0)
                {
                    for (int i = 0; i < e.Num; i++)
                    {
                        var info = Marshal.PtrToStructure<ADAPTERINFO>(e.Adapters + i * Marshal.SizeOf<ADAPTERINFO>());
                        var reg = Query(info.Handle, 8 /*ADAPTERREGISTRYINFO*/, 4 * 260 * 2);
                        var name = reg == null ? null : System.Text.Encoding.Unicode.GetString(reg, 0, 520).Split('\0')[0];
                        if (string.IsNullOrWhiteSpace(name) || name.Contains("Basic Render"))
                        { var c = new CLOSE { Handle = info.Handle }; D3DKMTCloseAdapter(ref c); continue; }
                        var seg = Query(info.Handle, 3 /*SEGMENTSIZE*/, 24);
                        List.Add(new Adapter
                        {
                            Name = name, Handle = info.Handle,
                            Luid = $"luid_0x{(uint)info.LuidHigh:X8}_0x{info.LuidLow:X8}",
                            VramGb = seg == null ? 0 : BitConverter.ToUInt64(seg, 0) / 1073741824.0,
                            SharedGb = seg == null ? 0 : BitConverter.ToUInt64(seg, 16) / 1073741824.0
                        });
                    }
                }
                Marshal.FreeHGlobal(e.Adapters);
            }
            catch (Exception ex) { Log.Write("gpu enum: " + ex.Message); }
        }

        static byte[] Query(uint adapter, int type, int size)
        {
            var mem = Marshal.AllocHGlobal(size);
            try
            {
                for (int i = 0; i < size; i++) Marshal.WriteByte(mem, i, 0);
                var q = new QUERY { Handle = adapter, Type = type, Data = mem, Size = (uint)size };
                if (D3DKMTQueryAdapterInfo(ref q) != 0) return null;
                var b = new byte[size]; Marshal.Copy(mem, b, 0, size); return b;
            }
            finally { Marshal.FreeHGlobal(mem); }
        }

        public double? Temperature()
        {
            var a = Primary; if (a == null) return null;
            try
            {
                // D3DKMT_ADAPTER_PERFDATA: температура в десятых долях градуса по смещению 56
                var d = Query(a.Handle, 62, 64);
                if (d == null) return null;
                double t = BitConverter.ToUInt32(d, 56) / 10.0;
                return a.TempC = t > 1 && t < 130 ? t : null;
            }
            catch { return null; }
        }
    }

    /// <summary>
    /// Температура процессора требует драйвера, поэтому берётся из веб-сервера LibreHardwareMonitor,
    /// если пользователь его запустил. Иначе — «Недоступно».
    /// </summary>
    public class ExternalSensors
    {
        static readonly HttpClient Http = new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromMilliseconds(900) };
        DateTime _next = DateTime.MinValue;
        bool _busy;
        double? _cpu; DateTime _at;
        public double? CpuTemp => (DateTime.Now - _at).TotalSeconds < 10 ? _cpu : null;

        public void Poll()
        {
            if (_busy || DateTime.Now < _next) return;
            _busy = true;
            _ = Task.Run(async () =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(await Http.GetStringAsync("http://127.0.0.1:8085/data.json"));
                    var t = FindCpuTemp(doc.RootElement, false);
                    _cpu = t; _at = DateTime.Now; _next = DateTime.Now.AddSeconds(2);
                }
                catch { _next = DateTime.Now.AddSeconds(30); }
                finally { _busy = false; }
            });
        }

        static double? FindCpuTemp(JsonElement n, bool inCpu)
        {
            string text = n.TryGetProperty("Text", out var t) ? t.GetString() ?? "" : "";
            string img = n.TryGetProperty("ImageURL", out var i) ? i.GetString() ?? "" : "";
            if (img.Contains("cpu", StringComparison.OrdinalIgnoreCase)) inCpu = true;
            string val = n.TryGetProperty("Value", out var v) ? v.GetString() ?? "" : "";
            if (inCpu && val.Contains("°C") && (text.Contains("Package") || text.Contains("Tctl") || text.Contains("Core Average")))
            {
                var m = Regex.Match(val, @"\d+([.,]\d+)?");
                if (m.Success) return double.Parse(m.Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
            }
            if (n.TryGetProperty("Children", out var ch))
                foreach (var c in ch.EnumerateArray()) { var r = FindCpuTemp(c, inCpu); if (r != null) return r; }
            return null;
        }
    }

    public class SystemMonitor : IDisposable
    {
        readonly Pdh _pdh = new();
        public GpuAdapters Gpus { get; } = new();
        public ExternalSensors External { get; } = new();
        long _idle, _kernel, _user;
        long _rx, _tx; DateTime _netAt;
        /// <summary>Загрузка GPU по процессам (pid → %), обновляется вместе с замером.</summary>
        public Dictionary<int, double> GpuByPid { get; private set; } = new();

        public SystemMonitor()
        {
            _pdh.Add("cpu", @"\Processor Information(_Total)\% Processor Utility");
            _pdh.Add("gpu", @"\GPU Engine(*)\Utilization Percentage");
            _pdh.Add("vram", @"\GPU Adapter Memory(*)\Dedicated Usage");
            _pdh.Add("idle", @"\PhysicalDisk(_Total)\% Idle Time");
            _pdh.Add("read", @"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
            _pdh.Add("write", @"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
            _pdh.Collect();
            Native.GetSystemTimes(out _idle, out _kernel, out _user);
            Net(out _rx, out _tx); _netAt = DateTime.Now;
        }

        static void Net(out long rx, out long tx)
        {
            rx = tx = 0;
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up) continue;
                    if (n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                    var s = n.GetIPStatistics(); rx += s.BytesReceived; tx += s.BytesSent;
                }
            }
            catch { }
        }

        public Sample Read(bool externalSensors)
        {
            var s = new Sample();
            _pdh.Collect();

            double? util = _pdh.Value("cpu");
            Native.GetSystemTimes(out var idle, out var kernel, out var user);
            double total = (kernel - _kernel) + (user - _user);
            double times = total > 0 ? 100.0 * (total - (idle - _idle)) / total : 0;
            _idle = idle; _kernel = kernel; _user = user;
            s.Cpu = Clamp(util ?? times);

            var m = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
            if (Native.GlobalMemoryStatusEx(ref m))
            {
                s.RamTotalGb = m.ullTotalPhys / 1073741824.0;
                s.RamUsedGb = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
                s.Ram = s.RamUsedGb / s.RamTotalGb * 100;
            }

            ReadGpu(s);

            var diskIdle = _pdh.Value("idle");
            if (diskIdle.HasValue) s.Disk = Clamp(100 - diskIdle.Value);
            s.ReadBps = Math.Max(0, _pdh.Value("read") ?? 0);
            s.WriteBps = Math.Max(0, _pdh.Value("write") ?? 0);

            Net(out var rx, out var tx);
            double sec = Math.Max(0.1, (DateTime.Now - _netAt).TotalSeconds);
            s.NetDownBps = Math.Max(0, (rx - _rx) / sec); s.NetUpBps = Math.Max(0, (tx - _tx) / sec);
            _rx = rx; _tx = tx; _netAt = DateTime.Now;

            s.GpuTemp = Gpus.Temperature();
            if (externalSensors) { External.Poll(); s.CpuTemp = External.CpuTemp; }
            return s;
        }

        void ReadGpu(Sample s)
        {
            var items = _pdh.Array("gpu");
            var byPid = new Dictionary<int, double>();
            if (items != null && items.Count > 0)
            {
                var primary = Gpus.Primary?.Luid;
                var engines = new Dictionary<string, double>();
                var pidEngine = new Dictionary<(int, string), double>();
                foreach (var (name, v) in items)
                {
                    // pid_123_luid_0x0_0x0_phys_0_eng_0_engtype_3D
                    var parts = name.Split('_');
                    if (parts.Length < 9 || !int.TryParse(parts[1], out var pid)) continue;
                    var engine = name.Substring(name.IndexOf("luid", StringComparison.Ordinal));
                    engines.TryGetValue(engine, out var e); engines[engine] = e + v;
                    pidEngine.TryGetValue((pid, engine), out var p); pidEngine[(pid, engine)] = p + v;
                }
                foreach (var kv in pidEngine)
                {
                    byPid.TryGetValue(kv.Key.Item1, out var cur);
                    byPid[kv.Key.Item1] = Math.Min(100, Math.Max(cur, kv.Value));
                }
                // показываем самую загруженную видеокарту среди всех, начиная с основной
                var mine = engines.Where(k => primary != null && k.Key.StartsWith(primary, StringComparison.OrdinalIgnoreCase)).Select(k => k.Value).DefaultIfEmpty(0).Max();
                var any = engines.Values.DefaultIfEmpty(0).Max();
                s.Gpu = Clamp(Math.Max(mine, any));
            }
            GpuByPid = byPid;
            var mem = _pdh.Array("vram");
            if (mem != null && mem.Count > 0) s.VramUsedGb = mem.Max(x => x.value) / 1073741824.0;
        }

        static double Clamp(double v) => double.IsNaN(v) ? 0 : Math.Max(0, Math.Min(100, v));
        public void Dispose() => _pdh.Dispose();
    }

    public static class Hardware
    {
        public static string CpuName()
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                return (k?.GetValue("ProcessorNameString") as string)?.Trim() ?? Fmt.NA;
            }
            catch { return Fmt.NA; }
        }

        public static string OsName()
        {
            var v = Environment.OSVersion.Version;
            return (v.Build >= 22000 ? "Windows 11" : "Windows " + v.Major) + $" (build {v.Build})";
        }

        public static string SystemDrive => Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\";

        public static double FreeGb(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(path) ?? SystemDrive).AvailableFreeSpace / 1073741824.0; }
            catch { return 0; }
        }

        public static PcSpecs Specs(SystemMonitor m, double ramGb, string gamePath)
        {
            var g = m.Gpus.Primary;
            return new PcSpecs
            {
                Cpu = CpuName(), Gpu = g?.Name, Os = OsName(), Threads = Environment.ProcessorCount, RamGb = ramGb,
                VramGb = g == null || g.VramGb < 0.3 ? null : g.VramGb,
                FreeDiskGb = FreeGb(string.IsNullOrEmpty(gamePath) ? SystemDrive : gamePath)
            };
        }
    }
}
