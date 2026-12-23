using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PCPulse
{
    public class ProcCandidate
    {
        public int Pid;
        public string Exe;     // имя файла с .exe, в нижнем регистре
        public string Path;    // может быть null
        public string Title;   // заголовок видимого окна или null
    }

    /// <summary>Правила определения игр без обращения к Windows API.</summary>
    public static class GameRules
    {
        static readonly string[] GameFolders = { @"\steamapps\common\", @"\epic games\", @"\riot games\", @"\xboxgames\", @"\gog galaxy\games\", @"\gog games\", @"\ea games\", @"\ubisoft game launcher\games\" };

        // Не игры: лаунчеры, античиты, установщики и служебные программы из игровых папок.
        static readonly string[] NotGames = { "launcher", "crash", "unins", "setup", "install", "redist", "anticheat", "easyanti", "beservice", "helper", "report", "updater", "update", "overlay", "webhelper", "cefprocess", "vc_redist", "dxsetup", "prereq", "service", "bootstrap", "riotclient", "steamvr", "wallpaper", "editor", "server", "benchmark", "config", "eosoverlay", "unitycrash" };

        /// <summary>Можно ли запомнить EXE для игры, у которой пока известна только папка.
        /// Java не запоминаем: иначе любая Java-программа считалась бы Minecraft.</summary>
        public static bool CanRemember(GameEntry g, string exe, string path)
            => g.Id != null && g.Exe == null && g.Path != null && path != null && !exe.StartsWith("java") && !LooksLikeHelper(exe)
               && path.StartsWith(g.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

        public static bool LooksLikeHelper(string exe) => NotGames.Any(n => exe.Contains(n));

        /// <summary>Возвращает игру, которой соответствует процесс. Новую (не из списка) — с Id = null.</summary>
        public static GameEntry Match(ProcCandidate p, IReadOnlyList<GameEntry> library, bool autoDetect)
        {
            var exe = p.Exe.ToLowerInvariant();

            // Пользовательский список важнее всего: по полному пути, затем по имени файла.
            var own = library.FirstOrDefault(g => g.Path != null && p.Path != null && g.Path.Equals(p.Path, StringComparison.OrdinalIgnoreCase))
                   ?? library.FirstOrDefault(g => g.Exe != null && g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)
                        && exe != "javaw.exe" && exe != "java.exe" && (g.Path == null || p.Path == null || g.Manual == false));
            // Игра, найденная сканированием: известна только её папка, EXE запоминается при первом запуске.
            own ??= p.Path == null || p.Title == null || LooksLikeHelper(exe) ? null
                : library.FirstOrDefault(g => g.Exe == null && g.Path != null && p.Path.StartsWith(g.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
            if (own != null) return own.Removed || !own.Track ? null : own;

            var known = Known(exe, p.Title);
            if (known != null)
            {
                var entry = library.FirstOrDefault(g => g.KnownId == known.Id && (g.Exe == null || g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase) || known.Id == "minecraft"));
                if (entry != null) return entry.Removed || !entry.Track ? null : entry;
                if (!autoDetect) return null;
                return new GameEntry { Name = known.Name, KnownId = known.Id, Exe = exe, Path = exe.StartsWith("java") ? null : p.Path };
            }

            // Эвристика: программа из игровой папки с видимым окном.
            if (!autoDetect || p.Path == null || p.Title == null || LooksLikeHelper(exe)) return null;
            var path = p.Path.ToLowerInvariant();
            var folder = GameFolders.FirstOrDefault(f => path.Contains(f));
            if (folder == null) return null;
            var rest = p.Path.Substring(path.IndexOf(folder, StringComparison.Ordinal) + folder.Length);
            var name = rest.Split('\\')[0];
            if (name.Length == 0 || name.ToLowerInvariant().Contains("launcher") || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
            if (name.Equals("Steamworks Shared", StringComparison.OrdinalIgnoreCase)) return null;
            var same = library.FirstOrDefault(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (same != null) return same.Removed || !same.Track ? null : same;
            return new GameEntry { Name = name, Exe = exe, Path = p.Path };
        }

        static KnownGame Known(string exe, string title)
        {
            if (exe is "javaw.exe" or "java.exe")
                return title != null && title.StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase) && !title.Contains("Launcher", StringComparison.OrdinalIgnoreCase)
                    ? GameDb.ById("minecraft") : null;
            if (exe == "minecraft.exe" && title != null && title.Contains("Launcher", StringComparison.OrdinalIgnoreCase)) return null;
            if (exe == "minecraft.exe") return null; // это лаунчер Java Edition
            if (exe == "gta5.exe") return new KnownGame { Id = "gtav_legacy", Name = "GTA V" };
            if (exe == "gta6.exe") return new KnownGame { Id = "gta6", Name = "GTA VI" };
            return GameDb.All.FirstOrDefault(g => g.Exe.Contains(exe));
        }
    }
}
