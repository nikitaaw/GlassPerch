using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassPerch
{
    public static class IconHelper
    {
        private static Dictionary<string, ImageSource> _cache = new Dictionary<string, ImageSource>();

        public static ImageSource FromIcon(Icon icon)
        {
            if (icon == null) return null;
            try
            {
                BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            catch { return null; }
        }

        public static ImageSource Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            ImageSource cached;
            if (_cache.TryGetValue(path, out cached)) return cached;
            ImageSource res = null;
            try
            {
                if (File.Exists(path))
                {
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    string iconSource = path;
                    if (ext == ".lnk")
                    {
                        string target = ResolveShortcut(path);
                        if (!string.IsNullOrEmpty(target) && File.Exists(target)) iconSource = target;
                    }
                    using (Icon ic = Icon.ExtractAssociatedIcon(iconSource))
                    {
                        res = FromIcon(ic);
                    }
                }
            }
            catch { res = null; }
            _cache[path] = res;
            return res;
        }

        public static string ResolveShortcut(string lnk)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return null;
                object sh = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                object target = sc.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null);
                return target as string;
            }
            catch { return null; }
        }

        public static string ResolveUrl(string urlFile)
        {
            try
            {
                foreach (string line in File.ReadAllLines(urlFile))
                {
                    string l = line.Trim();
                    if (l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) return l.Substring(4).Trim();
                }
            }
            catch { }
            return null;
        }

        public static void ClearCache() { _cache.Clear(); }
    }
}
