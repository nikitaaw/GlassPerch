using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace GlassPerch
{
    /// <summary>Small on-disk cache for resolved video/album covers (data\artcache).</summary>
    public static class ArtCache
    {
        private static int _saveCount = 0;

        private static string Dir
        {
            get { return Path.Combine(AppPaths.DataDir, "artcache"); }
        }

        public static string KeyFor(string title, string artist, string album)
        {
            string raw = ((title ?? "") + "|" + (artist ?? "") + "|" + (album ?? "")).Trim().ToLowerInvariant();
            using (SHA1 sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                return BitConverter.ToString(h).Replace("-", "").ToLowerInvariant();
            }
        }

        public static byte[] Load(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            try
            {
                string p = Path.Combine(Dir, key + ".img");
                if (!File.Exists(p)) return null;
                byte[] b = File.ReadAllBytes(p);
                if (!LooksLikeImage(b)) { try { File.Delete(p); } catch { } return null; }
                return b;
            }
            catch { return null; }
        }

        private static bool LooksLikeImage(byte[] b)
        {
            if (b == null || b.Length < 256) return false;
            if (b[0] == 0xFF && b[1] == 0xD8) return true;
            if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return true;
            if (b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46) return true;
            if (b.Length > 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46 && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50) return true;
            if (b.Length > 12 && b[4] == 0x66 && b[5] == 0x74 && b[6] == 0x79 && b[7] == 0x70) return true;
            return false;
        }

        public static void Save(string key, byte[] bytes)
        {
            if (string.IsNullOrEmpty(key) || bytes == null || bytes.Length < 256) return;
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllBytes(Path.Combine(Dir, key + ".img"), bytes);
                _saveCount++;
                if (_saveCount % 8 == 0) Prune();
            }
            catch { }
        }

        private static void Prune()
        {
            try
            {
                DirectoryInfo d = new DirectoryInfo(Dir);
                FileInfo[] files = d.GetFiles("*.img");
                if (files.Length <= 250) return;
                Array.Sort(files, delegate(FileInfo a, FileInfo b) { return a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc); });
                int remove = files.Length - 200;
                for (int i = 0; i < remove; i++) { try { files[i].Delete(); } catch { } }
            }
            catch { }
        }
    }
}
