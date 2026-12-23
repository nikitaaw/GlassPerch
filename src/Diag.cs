using System;
using System.IO;

namespace GlassPerch
{
    public static class Diag
    {
        private static readonly object _lock = new object();
        public static bool Enabled = false;
        public static void Log(string s)
        {
            if (!Enabled) return;
            try { lock (_lock) { File.AppendAllText(Path.Combine(AppPaths.DataDir, "debug.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n"); } }
            catch { }
        }
    }
}
