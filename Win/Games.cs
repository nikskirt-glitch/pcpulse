using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCPulse.Win
{
    public class GameLibrary
    {
        readonly string _path;
        public List<GameEntry> Items;
        public event Action Changed;

        public GameLibrary(string dir)
        {
            _path = Path.Combine(dir, "games.json");
            Items = Json.Load<List<GameEntry>>(_path);
        }

        public IEnumerable<GameEntry> Visible { get { lock (Items) return Items.Where(g => !g.Removed).OrderBy(g => g.Name).ToList(); } }
        public GameEntry ById(string id) { lock (Items) return Items.FirstOrDefault(g => g.Id == id); }
        public void Save() { lock (Items) Json.Save(_path, Items); Changed?.Invoke(); }

        public GameEntry Register(GameEntry g)
        {
            if (g.Id != null) return g;
            g.Id = Guid.NewGuid().ToString("N");
            lock (Items) Items.Add(g);
            Save();
            return g;
        }

        public void Remove(GameEntry g) { g.Removed = true; Save(); }

        /// <summary>Добавляет или возвращает в список выбранный пользователем EXE.</summary>
        public GameEntry AddManual(string exePath, string name = null)
        {
            var exe = Path.GetFileName(exePath).ToLowerInvariant();
            var g = Items.FirstOrDefault(x => x.Path != null && x.Path.Equals(exePath, StringComparison.OrdinalIgnoreCase));
            if (g == null)
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    try { name = FileVersionInfo.GetVersionInfo(exePath).ProductName; } catch { }
                    if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(exePath);
                }
                g = new GameEntry { Id = Guid.NewGuid().ToString("N"), Name = name.Trim(), Exe = exe, Path = exePath, KnownId = GameDb.All.FirstOrDefault(k => k.Exe.Contains(exe))?.Id };
                lock (Items) Items.Add(g);
            }
            g.Manual = true; g.Removed = false; g.Track = true;
            Save();
            return g;
        }

        /// <summary>Ищет установленные игры: Steam, Epic, Roblox, Minecraft. Возвращает число добавленных.</summary>
        public int ScanInstalled()
        {
            int added = 0;
            void Put(string name, string folder, string knownId)
            {
                if (string.IsNullOrWhiteSpace(name)) return;
                knownId ??= GameDb.All.FirstOrDefault(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id;
                lock (Items)
                {
                    var have = Items.FirstOrDefault(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || (knownId != null && g.KnownId == knownId)
                        || (folder != null && g.Path != null && g.Path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)));
                    if (have != null) return;
                    // Path = папка игры; точный EXE запомнится при первом запуске
                    Items.Add(new GameEntry { Id = Guid.NewGuid().ToString("N"), Name = name, KnownId = knownId, Path = folder });
                    added++;
                }
            }
            try
            {
                var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string;
                if (steam != null)
                {
                    var libs = new List<string> { steam.Replace('/', '\\') };
                    var vdf = Path.Combine(libs[0], @"steamapps\libraryfolders.vdf");
                    if (File.Exists(vdf)) libs.AddRange(Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace(@"\\", @"\")));
                    foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        var apps = Path.Combine(lib, "steamapps");
                        if (!Directory.Exists(apps)) continue;
                        foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
                        {
                            var t = File.ReadAllText(f);
                            var name = Regex.Match(t, "\"name\"\\s+\"([^\"]+)\"").Groups[1].Value;
                            var dir = Regex.Match(t, "\"installdir\"\\s+\"([^\"]+)\"").Groups[1].Value;
                            if (name.Contains("Redistributable") || name.StartsWith("Proton") || name.Contains("Steamworks") || name.Contains("SteamVR") || name.Contains("Wallpaper")) continue;
                            var id = Regex.Match(f, @"appmanifest_(\d+)").Groups[1].Value;
                            string known = id switch { "730" => "cs2", "578080" => "pubg", "1172470" => "apex", "3240220" => "gtav", _ => null };
                            Put(name, Path.Combine(apps, "common", dir), known);
                        }
                    }
                }
            }
            catch (Exception e) { Log.Write("steam scan: " + e.Message); }
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir, "*.item"))
                    {
                        using var d = JsonDocument.Parse(File.ReadAllText(f));
                        var r = d.RootElement;
                        if (r.TryGetProperty("bIsApplication", out var app) && !app.GetBoolean()) continue;
                        var name = r.GetProperty("DisplayName").GetString();
                        if (name != null && !name.Contains("Unreal Engine")) Put(name, r.GetProperty("InstallLocation").GetString(), name == "Fortnite" ? "fortnite" : null);
                    }
            }
            catch (Exception e) { Log.Write("epic scan: " + e.Message); }
            try
            {
                var roblox = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Roblox\Versions");
                if (Directory.Exists(roblox) && Directory.GetFiles(roblox, "RobloxPlayerBeta.exe", SearchOption.AllDirectories).Length > 0) Put("Roblox", roblox, "roblox");
                var mc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");
                if (Directory.Exists(Path.Combine(mc, "versions"))) Put("Minecraft", mc, "minecraft");
            }
            catch (Exception e) { Log.Write("scan: " + e.Message); }
            if (added > 0) Save();
            return added;
        }
    }

    public class RunningGame { public GameEntry Game; public int Pid; }

    public class GameDetector
    {
        readonly Dictionary<int, (string exe, string path)> _cache = new();

        /// <summary>Первая найденная запущенная игра (или та же, что уже записывается).</summary>
        public RunningGame Find(GameLibrary lib, bool autoDetect, string currentId)
        {
            var titles = Native.AppWindows().GroupBy(w => w.Pid).ToDictionary(g => g.Key, g => g.First().Title);
            var alive = new HashSet<int>();
            RunningGame first = null;
            List<GameEntry> snapshot; lock (lib.Items) snapshot = lib.Items.ToList();
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    if (p.Id <= 4) continue;
                    alive.Add(p.Id);
                    var exe = p.ProcessName.ToLowerInvariant() + ".exe";
                    if (!_cache.TryGetValue(p.Id, out var c) || c.exe != exe)
                    {
                        string path = null;
                        var h = Native.OpenProcess(0x1000, false, p.Id);
                        if (h != IntPtr.Zero) { path = Native.ProcessPath(h); Native.CloseHandle(h); }
                        _cache[p.Id] = c = (exe, path);
                    }
                    titles.TryGetValue(p.Id, out var title);
                    var g = GameRules.Match(new ProcCandidate { Pid = p.Id, Exe = c.exe, Path = c.path, Title = title }, snapshot, autoDetect);
                    if (g == null) continue;
                    // Пока идёт запись, не переключаемся на другую игру.
                    if (g.Id != null && g.Id == currentId) first = new RunningGame { Game = g, Pid = p.Id };
                    else if (first == null || (first.Game.Id != currentId && title != null)) first = new RunningGame { Game = g, Pid = p.Id };
                    if (GameRules.CanRemember(g, c.exe, c.path)) { g.Exe = c.exe; g.Path = c.path; lib.Save(); }
                    if (first?.Game.Id != null && first.Game.Id == currentId) break;
                }
            }
            foreach (var dead in _cache.Keys.Where(k => !alive.Contains(k)).ToList()) _cache.Remove(dead);
            return first;
        }
    }
}
