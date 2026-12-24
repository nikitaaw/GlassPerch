using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace GlassPerch
{
    public class AppSettings
    {
        public string ColorMode = "taskbar"; // taskbar | accent | custom
        public string CustomColor = "#7C6CF0";
        public double Opacity = 0.93;
        public bool ExpandOnHover = true;
        public bool ShowDateInPill = true;
        public bool Clock24 = true;
        public bool ShowSeconds = false;
        public bool StartWithWindows = false;
        public Dictionary<string, bool> Sections = new Dictionary<string, bool>();
        public bool DockEnabled = false;
        public bool DockReplaceTaskbar = false;
        public bool DockOnTop = false;
        public string DockPosition = "bottom"; // bottom | top | left | right
        public bool ShelfMove = false;
        public List<string> PinnedApps = null;
        public bool FirstRunDone = false;
    }

    public static class AppPaths
    {
        public static string DataDir;
        public static string ExeDir;

        static AppPaths()
        {
            ExeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            DataDir = Path.Combine(ExeDir, "data");
            try
            {
                Directory.CreateDirectory(DataDir);
                string probe = Path.Combine(DataDir, ".probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
            }
            catch
            {
                DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GlassPerch", "data");
                try { Directory.CreateDirectory(DataDir); } catch { }
            }
        }

        public static string DataFile(string name) { return Path.Combine(DataDir, name); }
    }

    public static class SettingsStore
    {
        public static AppSettings Current = new AppSettings();
        private static JavaScriptSerializer _json = new JavaScriptSerializer();
        private static string FilePath { get { return AppPaths.DataFile("settings.json"); } }

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    string text = File.ReadAllText(FilePath, Encoding.UTF8);
                    AppSettings s = _json.Deserialize<AppSettings>(text);
                    if (s != null) Current = s;
                }
            }
            catch { Current = new AppSettings(); }
            if (Current.Sections == null) Current.Sections = new Dictionary<string, bool>();
            if (Current.PinnedApps == null) Current.PinnedApps = DefaultPinned();
            if (string.IsNullOrEmpty(Current.DockPosition)) Current.DockPosition = Current.DockOnTop ? "top" : "bottom";
            if (Current.DockPosition == "bottom" && Current.DockOnTop) Current.DockPosition = "top"; // migrate old setting
            if (Current.DockPosition != "bottom" && Current.DockPosition != "top" && Current.DockPosition != "left" && Current.DockPosition != "right") Current.DockPosition = "bottom";
            Current.DockOnTop = Current.DockPosition == "top";
            if (Current.Opacity < 0.35) Current.Opacity = 0.93;
            if (Current.Opacity > 1) Current.Opacity = 1;
        }

        public static List<string> DefaultPinned()
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            List<string> l = new List<string>();
            AddIfExists(l, Path.Combine(win, "explorer.exe"));
            AddIfExists(l, Path.Combine(win, "System32", "notepad.exe"));
            AddIfExists(l, Path.Combine(win, "System32", "calc.exe"));
            l.Add("ms-settings:");
            AddIfExists(l, Path.Combine(win, "System32", "cmd.exe"));
            return l;
        }

        private static void AddIfExists(List<string> l, string p)
        {
            if (File.Exists(p)) l.Add(p);
        }

        public static void Save()
        {
            try
            {
                string text = _json.Serialize(Current);
                File.WriteAllText(FilePath, text, new UTF8Encoding(false));
            }
            catch { }
        }

        public static bool IsSectionEnabled(string id)
        {
            bool v;
            if (Current.Sections != null && Current.Sections.TryGetValue(id, out v)) return v;
            return true;
        }

        public static void SetSectionEnabled(string id, bool enabled)
        {
            if (Current.Sections == null) Current.Sections = new Dictionary<string, bool>();
            Current.Sections[id] = enabled;
            Save();
        }

        public static void ApplyStartup(bool enable)
        {
            try
            {
                string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (k == null) return;
                    if (enable) k.SetValue("GlassPerch", "\"" + exe + "\"");
                    else k.DeleteValue("GlassPerch", false);
                }
            }
            catch { }
        }
    }
}
