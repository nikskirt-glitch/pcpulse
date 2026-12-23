using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace PCPulse.Win
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] public static extern bool GetProcessTimes(IntPtr h, out long create, out long exit, out long kernel, out long user);
        [StructLayout(LayoutKind.Sequential)]
        public struct IO_COUNTERS { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
        [DllImport("kernel32.dll")] public static extern bool GetProcessIoCounters(IntPtr h, out IO_COUNTERS c);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] public static extern bool IsProcessCritical(IntPtr h, out bool critical);

        public delegate bool EnumProc(IntPtr hwnd, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);

        public static string ProcessPath(IntPtr h)
        {
            var sb = new StringBuilder(1024); int n = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null;
        }

        public class TopWindow { public IntPtr Handle; public int Pid; public string Title; }

        /// <summary>Видимые окна приложений (то, что пользователь видит на панели задач).</summary>
        public static List<TopWindow> AppWindows()
        {
            var res = new List<TopWindow>();
            var shell = GetShellWindow();
            EnumWindows((h, _) =>
            {
                if (h == shell || !IsWindowVisible(h)) return true;
                long ex = GetWindowLongPtr(h, -20).ToInt64();
                bool tool = (ex & 0x80) != 0, appWindow = (ex & 0x40000) != 0;
                if (tool || (GetWindow(h, 4) != IntPtr.Zero && !appWindow)) return true;
                if (DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int cloaked, 4) == 0 && cloaked != 0) return true;
                var t = new StringBuilder(512); GetWindowText(h, t, 512);
                if (t.Length == 0) return true;
                GetWindowThreadProcessId(h, out int pid);
                var cls = new StringBuilder(128); GetClassName(h, cls, 128);
                if (cls.ToString() == "ApplicationFrameWindow")
                {
                    // приложения из Store: настоящий процесс — в дочернем окне
                    int host = pid;
                    EnumChildWindows(h, (c, __) => { GetWindowThreadProcessId(c, out int cp); if (cp != host) { pid = cp; return false; } return true; }, IntPtr.Zero);
                }
                res.Add(new TopWindow { Handle = h, Pid = pid, Title = t.ToString() });
                return true;
            }, IntPtr.Zero);
            return res;
        }

        // ---------- PDH (счётчики производительности с английскими именами) ----------
        [DllImport("pdh.dll")] public static extern int PdhOpenQuery(IntPtr source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] public static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] public static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] public static extern int PdhCloseQuery(IntPtr query);
        [StructLayout(LayoutKind.Explicit, Size = 16)]
        public struct PDH_VALUE { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Value; }
        [DllImport("pdh.dll")] public static extern int PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out PDH_VALUE value);
        [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")] public static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref int size, out int count, IntPtr buffer);
        public const uint PDH_FMT_DOUBLE = 0x200, PDH_FMT_NOCAP100 = 0x8000;
    }

    /// <summary>Обёртка над одним запросом PDH. Недоступный счётчик просто возвращает null.</summary>
    sealed class Pdh : IDisposable
    {
        IntPtr _q;
        readonly Dictionary<string, IntPtr> _c = new();
        IntPtr _buf; int _bufSize;

        public Pdh() { if (Native.PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out _q) != 0) _q = IntPtr.Zero; }
        public void Add(string key, string path) { if (_q != IntPtr.Zero && Native.PdhAddEnglishCounter(_q, path, IntPtr.Zero, out var h) == 0) _c[key] = h; }
        public void Collect() { if (_q != IntPtr.Zero) Native.PdhCollectQueryData(_q); }

        public double? Value(string key)
        {
            if (!_c.TryGetValue(key, out var h)) return null;
            if (Native.PdhGetFormattedCounterValue(h, Native.PDH_FMT_DOUBLE | Native.PDH_FMT_NOCAP100, IntPtr.Zero, out var v) != 0 || v.Status > 1) return null;
            return v.Value;
        }

        public List<(string name, double value)> Array(string key)
        {
            var res = new List<(string, double)>();
            if (!_c.TryGetValue(key, out var h)) return null;
            int size = _bufSize, count;
            int r = Native.PdhGetFormattedCounterArray(h, Native.PDH_FMT_DOUBLE | Native.PDH_FMT_NOCAP100, ref size, out count, _buf);
            if (r == unchecked((int)0x800007D2)) // PDH_MORE_DATA
            {
                if (_buf != IntPtr.Zero) Marshal.FreeHGlobal(_buf);
                _bufSize = size * 2; _buf = Marshal.AllocHGlobal(_bufSize); size = _bufSize;
                r = Native.PdhGetFormattedCounterArray(h, Native.PDH_FMT_DOUBLE | Native.PDH_FMT_NOCAP100, ref size, out count, _buf);
            }
            if (r != 0) return null;
            // PDH_FMT_COUNTERVALUE_ITEM_W на x64: указатель имени (8) + значение (16)
            for (int i = 0; i < count; i++)
            {
                var p = _buf + i * 24;
                if ((uint)Marshal.ReadInt32(p, 8) > 1) continue;
                res.Add((Marshal.PtrToStringUni(Marshal.ReadIntPtr(p)), BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, 16))));
            }
            return res;
        }

        public void Dispose()
        {
            if (_q != IntPtr.Zero) Native.PdhCloseQuery(_q);
            if (_buf != IntPtr.Zero) Marshal.FreeHGlobal(_buf);
            _q = _buf = IntPtr.Zero;
        }
    }
}
