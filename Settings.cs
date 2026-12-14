using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DivXPlayerModern
{
    /// <summary>Réglages enregistrés dans %AppData%\DivXPlayerModern\settings.ini</summary>
    internal sealed class Settings
    {
        public bool AutoFullscreen;            // « Autoswitch to fullscreen on play »
        public bool HideBarInFullscreen = true; // « Hide control in fullscreen »
        public bool AlwaysOnTop;
        public bool RememberWindow = true;
        public bool ShowPlaylist;
        public int Volume = 80;
        public bool Muted;
        public int X = -1, Y = -1, W = 960, H = 600;

        private static string FilePath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "DivXPlayerModern");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.ini");
            }
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
                s.AutoFullscreen = B(d, "AutoFullscreen", s.AutoFullscreen);
                s.HideBarInFullscreen = B(d, "HideBarInFullscreen", s.HideBarInFullscreen);
                s.AlwaysOnTop = B(d, "AlwaysOnTop", s.AlwaysOnTop);
                s.RememberWindow = B(d, "RememberWindow", s.RememberWindow);
                s.ShowPlaylist = B(d, "ShowPlaylist", s.ShowPlaylist);
                s.Muted = B(d, "Muted", s.Muted);
                s.Volume = I(d, "Volume", s.Volume);
                s.X = I(d, "X", s.X);
                s.Y = I(d, "Y", s.Y);
                s.W = I(d, "W", s.W);
                s.H = I(d, "H", s.H);
            }
            catch { /* premier lancement ou fichier illisible : valeurs par défaut */ }
            return s;
        }

        public void Save()
        {
            try
            {
                var lines = new List<string>
                {
                    "AutoFullscreen=" + AutoFullscreen,
                    "HideBarInFullscreen=" + HideBarInFullscreen,
                    "AlwaysOnTop=" + AlwaysOnTop,
                    "RememberWindow=" + RememberWindow,
                    "ShowPlaylist=" + ShowPlaylist,
                    "Muted=" + Muted,
                    "Volume=" + Volume.ToString(CultureInfo.InvariantCulture),
                    "X=" + X.ToString(CultureInfo.InvariantCulture),
                    "Y=" + Y.ToString(CultureInfo.InvariantCulture),
                    "W=" + W.ToString(CultureInfo.InvariantCulture),
                    "H=" + H.ToString(CultureInfo.InvariantCulture)
                };
                File.WriteAllLines(FilePath, lines);
            }
            catch { }
        }

        private static bool B(Dictionary<string, string> d, string k, bool def)
        {
            bool v;
            return d.ContainsKey(k) && bool.TryParse(d[k], out v) ? v : def;
        }

        private static int I(Dictionary<string, string> d, string k, int def)
        {
            int v;
            return d.ContainsKey(k) && int.TryParse(d[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }
    }
}
