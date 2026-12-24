using System;
using System.IO;
using System.Windows;

namespace PCPulse.UI
{
    /// <summary>Значок ярлыков на рабочем столе и в «Пуске» следует за выбранным стилем.</summary>
    public static class Shortcuts
    {
        public static void UpdateIcons(string dataDir)
        {
            try
            {
                var ico = Path.Combine(dataDir, "shortcut-" + Theme.IconName + ".ico");
                if (!File.Exists(ico))
                {
                    using var src = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/{Theme.IconName}.ico")).Stream;
                    using var dst = File.Create(ico);
                    src.CopyTo(dst);
                }
                var type = Type.GetTypeFromProgID("WScript.Shell");
                if (type == null) return;
                dynamic shell = Activator.CreateInstance(type);
                foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
                {
                    var lnk = Path.Combine(Environment.GetFolderPath(folder), "PC Pulse.lnk");
                    if (!File.Exists(lnk)) continue;
                    dynamic link = shell.CreateShortcut(lnk);
                    string target = link.TargetPath;
                    // чужие ярлыки с тем же именем не трогаем
                    if (!string.Equals(target, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) continue;
                    link.IconLocation = ico + ",0";
                    link.Save();
                }
            }
            catch (Exception e) { Log.Write("shortcuts: " + e.Message); }
        }
    }
}
