using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace GlassPerch
{
    /// <summary>
    /// Finds the page a currently playing media came from by looking up the title in recent
    /// browser history (Chromium-based browsers and Firefox). History is read from a temporary copy
    /// through the SQLite library that ships with Windows (winsqlite3.dll).
    /// </summary>
    public static class BrowserHistory
    {
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr stmt, IntPtr tail);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr stmt);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes(IntPtr stmt, int col);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);

        private class Row { public string Url; public string Title; }

        public static bool IsBrowser(string aumid)
        {
            string l = (aumid ?? "").ToLowerInvariant();
            if (l.Contains("yandex")) return !l.Contains("music"); // Yandex Music app is not a browser
            return l.Contains("vivaldi") || l.Contains("msedge") || l.Contains("chrome") || l.Contains("chromium")
                || l.Contains("opera") || l.Contains("brave") || l.Contains("firefox");
        }

        // ---------------- text helpers ----------------
        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            bool space = false;
            foreach (char ch in s.ToLowerInvariant())
            {
                char c = ch == 'ё' ? 'е' : ch;
                if (char.IsLetterOrDigit(c)) { sb.Append(c); space = false; }
                else if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
            }
            return sb.ToString().Trim();
        }

        private static string[] Tokens(string normalized)
        {
            if (string.IsNullOrEmpty(normalized)) return new string[0];
            return normalized.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>0..1: how many distinct words of queryTitle are present in candidateTitle.</summary>
        public static double TitleMatch(string queryTitle, string candidateTitle)
        {
            string q = Normalize(queryTitle), c = Normalize(candidateTitle);
            if (q.Length == 0 || c.Length == 0) return 0;
            if (c.Contains(q)) return 1.0;
            string[] qt = Tokens(q), ct = Tokens(c);
            if (qt.Length == 0) return 0;
            HashSet<string> set = new HashSet<string>(ct);
            int matched = 0;
            foreach (string t in qt) if (set.Contains(t)) matched++;
            return (double)matched / qt.Length;
        }

        private static readonly Regex VideoUrlRx = new Regex(
            @"(youtube\.com/(watch|shorts|live|embed|v/)|youtu\.be/|vkvideo\.ru/video|vk\.ru/video|vk\.com/video|dzen\.ru/(video|watch)|kion\.ru/(film|serial|video)|rutube\.ru/video|okko\.tv|ivi\.ru/watch|wink\.ru|kinopoisk\.ru|more\.tv|start\.ru|premier\.one|twitch\.tv/videos|vimeo\.com/\d|/[^?#]*(watch|video|shorts|film|films|serial|series|movie|movies|reel|clip))",
            RegexOptions.IgnoreCase);

        private static bool LooksLikeVideoPage(string url)
        {
            try { return VideoUrlRx.IsMatch(url); } catch { return false; }
        }

        private static bool IsRootOrSearch(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return true;
            if (u.Scheme != "http" && u.Scheme != "https") return true;
            string p = u.AbsolutePath.ToLowerInvariant();
            if (p.Length == 0 || p == "/") return true;
            if (p.StartsWith("/search") || p.StartsWith("/results") || p.StartsWith("/feed") || p.StartsWith("/trending") || p.StartsWith("/explore")) return true;
            return false;
        }

        // ---------------- public entry point ----------------
        public static string FindRecentUrl(string aumid, string title, string artist)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            try
            {
                List<string> chromiumFiles = new List<string>();
                bool firefox = false;
                CollectSources(aumid, chromiumFiles, ref firefox);

                // Source browser first (newest profile first), then the rest.
                foreach (string histFile in chromiumFiles)
                {
                    string best = FindInChromium(histFile, title, artist);
                    if (best != null) return best;
                }
                if (firefox)
                {
                    string best = FindInFirefox(title, artist);
                    if (best != null) return best;
                }
            }
            catch { }
            return null;
        }

        private static void CollectSources(string aumid, List<string> files, ref bool firefox)
        {
            string raw = (aumid ?? "").ToLowerInvariant();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            if (raw.Contains("vivaldi")) AddChromium(files, Path.Combine(local, "Vivaldi", "User Data"));
            else if (raw.Contains("msedge")) AddChromium(files, Path.Combine(local, "Microsoft", "Edge", "User Data"));
            else if (raw.Contains("chrome")) AddChromium(files, Path.Combine(local, "Google", "Chrome", "User Data"));
            else if (raw.Contains("brave")) AddChromium(files, Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data"));
            else if (raw.Contains("yandex")) AddChromium(files, Path.Combine(local, "Yandex", "YandexBrowser", "User Data"));
            else if (raw.Contains("opera")) AddChromium(files, Path.Combine(roaming, "Opera Software", "Opera Stable"));
            else if (raw.Contains("firefox")) firefox = true;
            else
            {
                // Unknown browser AUMID: look through all known Chromium browsers.
                AddChromium(files, Path.Combine(local, "Vivaldi", "User Data"));
                AddChromium(files, Path.Combine(local, "Microsoft", "Edge", "User Data"));
                AddChromium(files, Path.Combine(local, "Google", "Chrome", "User Data"));
                AddChromium(files, Path.Combine(local, "Yandex", "YandexBrowser", "User Data"));
                AddChromium(files, Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data"));
            }
            if (raw.Contains("firefox") || raw.Length == 0) firefox = true;
            else if (!raw.Contains("vivaldi") && !raw.Contains("msedge") && !raw.Contains("chrome") && !raw.Contains("brave") && !raw.Contains("yandex") && !raw.Contains("opera"))
                firefox = true;
        }

        private static void AddChromium(List<string> files, string baseDir)
        {
            try
            {
                if (!Directory.Exists(baseDir)) return;
                List<string> candidates = new List<string>();
                string direct = Path.Combine(baseDir, "History");
                if (File.Exists(direct)) candidates.Add(direct);
                foreach (string dir in Directory.GetDirectories(baseDir))
                {
                    string h = Path.Combine(dir, "History");
                    if (File.Exists(h)) candidates.Add(h);
                }
                DateTime cutoff = DateTime.UtcNow.AddDays(-4);
                List<KeyValuePair<DateTime, string>> recent = new List<KeyValuePair<DateTime, string>>();
                foreach (string c in candidates)
                {
                    try
                    {
                        DateTime wt = File.GetLastWriteTimeUtc(c);
                        if (wt >= cutoff) recent.Add(new KeyValuePair<DateTime, string>(wt, c));
                    }
                    catch { }
                }
                recent.Sort(delegate(KeyValuePair<DateTime, string> a, KeyValuePair<DateTime, string> b) { return b.Key.CompareTo(a.Key); });
                int taken = 0;
                foreach (KeyValuePair<DateTime, string> kv in recent)
                {
                    if (files.Contains(kv.Value)) continue;
                    files.Add(kv.Value);
                    taken++;
                    if (taken >= 4) break;
                }
            }
            catch { }
        }

        private static string FindInChromium(string historyFile, string title, string artist)
        {
            string tempDir = null;
            try
            {
                tempDir = Path.Combine(Path.GetTempPath(), "GlassPerchHist", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempDir);
                string db = Path.Combine(tempDir, "History");
                CopyWithWal(historyFile, db);
                long cutoff = ChromeMicros(DateTime.UtcNow.AddHours(-72));
                string sql = "SELECT url, title FROM urls WHERE last_visit_time >= " + cutoff.ToString(CultureInfo.InvariantCulture) + " ORDER BY last_visit_time DESC LIMIT 800";
                List<Row> rows = Query(db, sql);
                return PickBest(rows, title, artist);
            }
            catch { return null; }
            finally { Cleanup(tempDir); }
        }

        private static string FindInFirefox(string title, string artist)
        {
            string profiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mozilla", "Firefox", "Profiles");
            if (!Directory.Exists(profiles)) return null;
            try
            {
                foreach (string dir in Directory.GetDirectories(profiles))
                {
                    string src = Path.Combine(dir, "places.sqlite");
                    if (!File.Exists(src)) continue;
                    if (File.GetLastWriteTimeUtc(src) < DateTime.UtcNow.AddDays(-4)) continue;
                    string tempDir = null;
                    try
                    {
                        tempDir = Path.Combine(Path.GetTempPath(), "GlassPerchHist", Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(tempDir);
                        string db = Path.Combine(tempDir, "places.sqlite");
                        CopyWithWal(src, db);
                        long cutoff = FirefoxMicros(DateTime.UtcNow.AddHours(-72));
                        string sql = "SELECT url, title FROM moz_places WHERE last_visit_date >= " + cutoff.ToString(CultureInfo.InvariantCulture) + " AND title IS NOT NULL ORDER BY last_visit_date DESC LIMIT 800";
                        List<Row> rows = Query(db, sql);
                        string best = PickBest(rows, title, artist);
                        if (best != null) return best;
                    }
                    catch { }
                    finally { Cleanup(tempDir); }
                }
            }
            catch { }
            return null;
        }

        private static long ChromeMicros(DateTime utc)
        {
            const long epoch1601 = 504911232000000000L;
            long micros = (utc.Ticks - epoch1601) / 10L;
            return micros > 0 ? micros : 0;
        }

        private static long FirefoxMicros(DateTime utc)
        {
            const long epoch1970 = 621355968000000000L;
            long micros = (utc.Ticks - epoch1970) / 10L;
            return micros > 0 ? micros : 0;
        }

        private static void CopyWithWal(string src, string dst)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    File.Copy(src, dst, true);
                    if (File.Exists(src + "-wal")) File.Copy(src + "-wal", dst + "-wal", true);
                    if (File.Exists(src + "-shm")) File.Copy(src + "-shm", dst + "-shm", true);
                    return;
                }
                catch (IOException) { System.Threading.Thread.Sleep(80); }
                catch (UnauthorizedAccessException) { System.Threading.Thread.Sleep(80); }
            }
        }

        private static void Cleanup(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }

        private static List<Row> Query(string dbPath, string sql)
        {
            List<Row> rows = new List<Row>();
            IntPtr db;
            int rc = sqlite3_open_v2(Encoding.UTF8.GetBytes(dbPath + "\0"), out db, 1, IntPtr.Zero); // READONLY
            if (rc != 0) { try { sqlite3_close(db); } catch { } return rows; }
            try
            {
                IntPtr st;
                rc = sqlite3_prepare_v2(db, Encoding.UTF8.GetBytes(sql + "\0"), -1, out st, IntPtr.Zero);
                if (rc != 0) return rows;
                try
                {
                    while (sqlite3_step(st) == 100)
                    {
                        string url = ColText(st, 0);
                        string title = ColText(st, 1);
                        if (string.IsNullOrEmpty(url)) continue;
                        Row r = new Row(); r.Url = url; r.Title = title;
                        rows.Add(r);
                    }
                }
                finally { sqlite3_finalize(st); }
            }
            finally { sqlite3_close(db); }
            return rows;
        }

        private static string ColText(IntPtr st, int col)
        {
            IntPtr p = sqlite3_column_text(st, col);
            int n = sqlite3_column_bytes(st, col);
            if (p == IntPtr.Zero || n <= 0) return "";
            byte[] b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return Encoding.UTF8.GetString(b);
        }

        private static string PickBest(List<Row> rows, string title, string artist)
        {
            if (rows == null || rows.Count == 0) return null;
            string normArtist = Normalize(artist);
            string[] artistTokens = Tokens(normArtist);
            string bestUrl = null;
            double bestScore = 0;
            foreach (Row r in rows)
            {
                if (r == null || string.IsNullOrEmpty(r.Url) || string.IsNullOrEmpty(r.Title)) continue;
                if (IsRootOrSearch(r.Url)) continue;
                double score = TitleMatch(title, r.Title);
                if (score < 0.70) continue;
                bool videoish = LooksLikeVideoPage(r.Url);
                if (videoish) score += 0.06;
                if (artistTokens.Length > 0)
                {
                    HashSet<string> rt = new HashSet<string>(Tokens(Normalize(r.Title)));
                    int m = 0, total = 0;
                    foreach (string t in artistTokens)
                    {
                        if (t.Length < 2) continue;
                        total++;
                        if (rt.Contains(t)) m++;
                    }
                    if (total > 0 && (double)m / total >= 0.6) score += 0.04;
                }
                if (score > bestScore + 0.0001)
                {
                    bestScore = score;
                    bestUrl = r.Url;
                }
            }
            return bestScore >= 0.72 ? bestUrl : null;
        }
    }
}
