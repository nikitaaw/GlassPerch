using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace GlassPerch
{
    /// <summary>
    /// Resolves a real cover/thumbnail for videos played in browsers and video services
    /// (YouTube, VK Video, Dzen, Kion, Rutube and other sites with Open Graph images).
    /// 1) Finds the page URL in recent browser history by the media title.
    /// 2) Extracts the thumbnail: YouTube id -> i.ytimg.com, Rutube API, VK/Dzen/Kion page -> og:image.
    /// 3) If history has nothing, searches YouTube and Rutube by title/artist and accepts only matching titles.
    /// </summary>
    public static class VideoArtResolver
    {
        private const string DesktopUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        private const string BotUA = "Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)";
        private const string HtmlAccept = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
        private const string ImageAccept = "image/avif,image/webp,image/apng,image/jpeg,image/png,image/*,*/*;q=0.8";
        private static JavaScriptSerializer _json = new JavaScriptSerializer();

        static VideoArtResolver()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            try { ServicePointManager.DefaultConnectionLimit = 8; } catch { }
            try { _json.MaxJsonLength = int.MaxValue; } catch { }
        }

        public static byte[] Resolve(string title, string artist, string album, string sourceAumid)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            title = title.Trim();
            artist = (artist ?? "").Trim();
            try
            {
                if (BrowserHistory.IsBrowser(sourceAumid))
                {
                    string pageUrl = BrowserHistory.FindRecentUrl(sourceAumid, title, artist);
                    if (!string.IsNullOrEmpty(pageUrl))
                    {
                        byte[] fromPage = ThumbnailFromPageUrl(pageUrl);
                        if (fromPage != null) return fromPage;
                    }
                }
                byte[] yt = SearchYouTube(title, artist);
                if (yt != null) return yt;
                byte[] rt = SearchRutube(title, artist);
                if (rt != null) return rt;
            }
            catch { }
            return null;
        }

        // ---------------- from a known page URL ----------------
        public static byte[] ThumbnailFromPageUrl(string rawUrl)
        {
            if (string.IsNullOrEmpty(rawUrl)) return null;
            string url = rawUrl.Trim();
            try
            {
                string ytId = ExtractYouTubeId(url);
                if (ytId != null) return FetchYouTubeThumb(ytId);

                Match rt = Regex.Match(url, @"rutube\.ru/video/([0-9a-fA-F]{16,})");
                if (rt.Success)
                {
                    byte[] b = FetchRutubeThumb(rt.Groups[1].Value);
                    if (b != null) return b;
                }

                string vk = NormalizeVkUrl(url);
                string target = vk ?? url;
                byte[] img = FetchPageImage(target);
                if (img != null) return img;
            }
            catch { }
            return null;
        }

        public static string ExtractYouTubeId(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            Match m = Regex.Match(url, @"(?:youtube\.com/(?:watch\?(?:[^#]*&)?v=|shorts/|live/|embed/|v/)|youtu\.be/)([A-Za-z0-9_-]{11})", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(url, @"[?&]v=([A-Za-z0-9_-]{11})", RegexOptions.IgnoreCase);
            if (m.Success && url.IndexOf("youtube", StringComparison.OrdinalIgnoreCase) >= 0) return m.Groups[1].Value;
            return null;
        }

        private static byte[] FetchYouTubeThumb(string id)
        {
            string[] names = new string[] { "maxresdefault", "hq720", "sddefault", "hqdefault", "mqdefault" };
            foreach (string name in names)
            {
                string u = "https://i.ytimg.com/vi/" + id + "/" + name + ".jpg";
                byte[] b = HttpGet(u, DesktopUA, ImageAccept, "https://www.youtube.com/", 8000, 4 * 1024 * 1024);
                if (LooksLikeImage(b)) return b;
            }
            return null;
        }

        private static byte[] FetchRutubeThumb(string videoId)
        {
            try
            {
                byte[] resp = HttpGet("https://rutube.ru/api/video/" + videoId + "/", DesktopUA, "application/json", "https://rutube.ru/", 8000, 1024 * 1024);
                if (resp == null) return null;
                string js = Encoding.UTF8.GetString(resp);
                string thumb = MatchJsonString(js, "thumbnail_url");
                if (string.IsNullOrEmpty(thumb))
                {
                    MatchCollection ms = Regex.Matches(js, @"""thumbnail_url""\s*:\s*""([^""]+)""");
                    if (ms.Count > 0) thumb = ms[0].Groups[1].Value;
                }
                if (string.IsNullOrEmpty(thumb)) return null;
                thumb = UnescapeJson(thumb);
                byte[] img = HttpGet(thumb, DesktopUA, ImageAccept, "https://rutube.ru/", 8000, 8 * 1024 * 1024);
                return LooksLikeImage(img) ? img : null;
            }
            catch { return null; }
        }

        private static string NormalizeVkUrl(string url)
        {
            try
            {
                Match m = Regex.Match(url, @"video_ext\.php\?[^#]*\boid=(-?\d+)[^#]*?\bid=(\d+)", RegexOptions.IgnoreCase);
                if (!m.Success) m = Regex.Match(url, @"video_ext\.php\?[^#]*\bid=(\d+)[^#]*?\boid=(-?\d+)", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    string oid, id;
                    if (url.IndexOf("oid=", StringComparison.OrdinalIgnoreCase) < url.IndexOf("id=", StringComparison.OrdinalIgnoreCase)) { oid = m.Groups[1].Value; id = m.Groups[2].Value; }
                    else { id = m.Groups[1].Value; oid = m.Groups[2].Value; }
                    return "https://vkvideo.ru/video" + oid + "_" + id;
                }
                m = Regex.Match(url, @"(?:vkvideo\.ru|vk\.ru|vk\.com)/video(-?\d+)_(\d+)", RegexOptions.IgnoreCase);
                if (m.Success) return "https://vkvideo.ru/video" + m.Groups[1].Value + "_" + m.Groups[2].Value;
            }
            catch { }
            return null;
        }

        private static byte[] FetchPageImage(string pageUrl)
        {
            string[] uas = new string[] { BotUA, DesktopUA };
            foreach (string ua in uas)
            {
                byte[] pageBytes = HttpGet(pageUrl, ua, HtmlAccept, null, 9000, 5 * 1024 * 1024);
                if (pageBytes == null) continue;
                string html = Encoding.UTF8.GetString(pageBytes);
                List<string> candidates = ExtractImageCandidates(html, pageUrl);
                int tried = 0;
                foreach (string imgUrl in candidates)
                {
                    if (tried >= 4) break;
                    tried++;
                    string referer = pageUrl;
                    try { Uri pu = new Uri(pageUrl); referer = pu.GetLeftPart(UriPartial.Authority) + "/"; } catch { }
                    byte[] img = HttpGet(imgUrl, DesktopUA, ImageAccept, referer, 9000, 10 * 1024 * 1024);
                    if (LooksLikeImage(img)) return img;
                    img = HttpGet(imgUrl, BotUA, ImageAccept, referer, 9000, 10 * 1024 * 1024);
                    if (LooksLikeImage(img)) return img;
                }
            }
            return null;
        }

        // ---------------- Open Graph / meta parsing ----------------
        public static List<string> ExtractImageCandidates(string html, string baseUrl)
        {
            List<KeyValuePair<int, string>> found = new List<KeyValuePair<int, string>>();
            if (string.IsNullOrEmpty(html)) return new List<string>();

            try
            {
                foreach (Match m in Regex.Matches(html, @"<meta\b[^>]*>", RegexOptions.IgnoreCase))
                {
                    Dictionary<string, string> a = ParseAttrs(m.Value);
                    string key;
                    if (!a.TryGetValue("property", out key)) { if (!a.TryGetValue("name", out key)) a.TryGetValue("itemprop", out key); }
                    string content;
                    if (string.IsNullOrEmpty(key) || !a.TryGetValue("content", out content) || string.IsNullOrEmpty(content)) continue;
                    key = key.Trim().ToLowerInvariant();
                    int score = 0;
                    if (key == "og:image:secure_url") score = 100;
                    else if (key == "og:image" || key == "og:image:url") score = 95;
                    else if (key == "twitter:image" || key == "twitter:image:src") score = 85;
                    else if (key == "image" || key == "thumbnailurl") score = 70;
                    if (score > 0) found.Add(new KeyValuePair<int, string>(score, content));
                }

                foreach (Match m in Regex.Matches(html, @"<link\b[^>]*>", RegexOptions.IgnoreCase))
                {
                    Dictionary<string, string> a = ParseAttrs(m.Value);
                    string rel, href;
                    if (a.TryGetValue("rel", out rel) && a.TryGetValue("href", out href) && rel.IndexOf("image_src", StringComparison.OrdinalIgnoreCase) >= 0)
                        found.Add(new KeyValuePair<int, string>(75, href));
                }

                foreach (Match m in Regex.Matches(html, @"""thumbnailUrl""\s*:\s*""((?:[^""\\]|\\.)+)""", RegexOptions.IgnoreCase))
                    found.Add(new KeyValuePair<int, string>(60, m.Groups[1].Value));
                foreach (Match m in Regex.Matches(html, @"""thumbnail""\s*:\s*""((?:[^""\\]|\\.)+)""", RegexOptions.IgnoreCase))
                    found.Add(new KeyValuePair<int, string>(50, m.Groups[1].Value));
            }
            catch { }

            found.Sort(delegate(KeyValuePair<int, string> x, KeyValuePair<int, string> y) { return y.Key.CompareTo(x.Key); });
            List<string> res = new List<string>();
            foreach (KeyValuePair<int, string> kv in found)
            {
                string u = CleanImageUrl(kv.Value, baseUrl);
                if (u == null) continue;
                if (u.IndexOf("favicon", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!res.Contains(u)) res.Add(u);
            }
            return res;
        }

        private static Dictionary<string, string> ParseAttrs(string tag)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(tag, @"([a-zA-Z_:][a-zA-Z0-9_:.\-]*)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))"))
            {
                string k = m.Groups[1].Value.ToLowerInvariant();
                string v = m.Groups[2].Success ? m.Groups[2].Value : (m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value);
                if (!d.ContainsKey(k)) d[k] = v;
            }
            return d;
        }

        private static string CleanImageUrl(string raw, string baseUrl)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string u = WebUtility.HtmlDecode(raw).Trim();
            u = u.Replace("\\/", "/").Replace("\\u0026", "&").Replace("\\u002F", "/").Replace("\\u003D", "=").Replace("\\u003F", "?");
            u = UnescapeJson(u);
            if (u.StartsWith("//")) u = "https:" + u;
            else if (u.StartsWith("/"))
            {
                try { Uri b = new Uri(baseUrl); u = new Uri(b, u).AbsoluteUri; } catch { return null; }
            }
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
            return u;
        }

        // ---------------- YouTube search (matched by title) ----------------
        private static byte[] SearchYouTube(string title, string artist)
        {
            string q = (title + " " + artist).Trim();
            if (q.Length == 0) return null;
            string url = "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(q);
            byte[] htmlBytes = HttpGet(url, DesktopUA, HtmlAccept, "https://www.youtube.com/", 9000, 3 * 1024 * 1024);
            if (htmlBytes == null) return null;
            string html = Encoding.UTF8.GetString(htmlBytes);

            List<string> ids = new List<string>();
            foreach (Match m in Regex.Matches(html, "\"videoId\":\"([A-Za-z0-9_-]{11})\""))
            {
                string id = m.Groups[1].Value;
                if (!ids.Contains(id)) ids.Add(id);
                if (ids.Count >= 6) break;
            }
            int checkedCount = 0;
            foreach (string id in ids)
            {
                if (checkedCount >= 4) break;
                checkedCount++;
                byte[] oe = HttpGet("https://www.youtube.com/oembed?url=https%3A%2F%2Fwww.youtube.com%2Fwatch%3Fv%3D" + id + "&format=json", DesktopUA, "application/json", "https://www.youtube.com/", 7000, 128 * 1024);
                if (oe == null) continue;
                string js = Encoding.UTF8.GetString(oe);
                string ytTitle = UnescapeJson(MatchJsonString(js, "title"));
                string ytAuthor = UnescapeJson(MatchJsonString(js, "author_name"));
                double score = BrowserHistory.TitleMatch(title, ytTitle);
                if (!string.IsNullOrEmpty(artist) && !string.IsNullOrEmpty(ytAuthor) && BrowserHistory.TitleMatch(artist, ytAuthor) >= 0.71) score += 0.05;
                if (score >= 0.72)
                {
                    byte[] img = FetchYouTubeThumb(id);
                    if (img != null) return img;
                }
            }
            return null;
        }

        // ---------------- Rutube search (matched by title) ----------------
        private static byte[] SearchRutube(string title, string artist)
        {
            try
            {
                string q = (title + " " + artist).Trim();
                if (q.Length == 0) return null;
                byte[] resp = HttpGet("https://rutube.ru/api/search/video/?query=" + Uri.EscapeDataString(q), DesktopUA, "application/json", "https://rutube.ru/", 9000, 2 * 1024 * 1024);
                if (resp == null) return null;
                string js = Encoding.UTF8.GetString(resp);
                object root = _json.DeserializeObject(js);
                Dictionary<string, object> obj = root as Dictionary<string, object>;
                if (obj == null) return null;
                object resultsObj;
                if (!obj.TryGetValue("results", out resultsObj)) return null;
                IEnumerable list = resultsObj as IEnumerable;
                if (list == null) return null;
                int checkedCount = 0;
                foreach (object item in list)
                {
                    if (checkedCount >= 10) break;
                    checkedCount++;
                    Dictionary<string, object> d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    string rt = GetStr(d, "title");
                    double score = BrowserHistory.TitleMatch(title, rt);
                    if (score < 0.72) continue;
                    string thumb = GetStr(d, "thumbnail_url");
                    if (string.IsNullOrEmpty(thumb)) continue;
                    byte[] img = HttpGet(thumb, DesktopUA, ImageAccept, "https://rutube.ru/", 9000, 8 * 1024 * 1024);
                    if (LooksLikeImage(img)) return img;
                }
            }
            catch { }
            return null;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return v.ToString();
            return "";
        }

        private static string MatchJsonString(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return "";
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static string UnescapeJson(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0) return s ?? "";
            try { return Regex.Unescape(s); } catch { return s; }
        }

        // ---------------- HTTP helpers ----------------
        private static byte[] HttpGet(string url, string ua, string accept, string referer, int timeoutMs, int maxBytes)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = ua;
                req.Accept = accept;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = true;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.Headers["Accept-Language"] = "ru-RU,ru;q=0.9,en;q=0.7";
                if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (System.IO.Stream s = resp.GetResponseStream())
                {
                    if (s == null) return null;
                    System.IO.MemoryStream ms = new System.IO.MemoryStream();
                    byte[] buf = new byte[16384];
                    int read, total = 0;
                    while ((read = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, read);
                        total += read;
                        if (total > maxBytes) return null;
                    }
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        private static bool LooksLikeImage(byte[] b)
        {
            if (b == null || b.Length < 300) return false;
            if (b[0] == 0xFF && b[1] == 0xD8) return true; // JPEG
            if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return true; // PNG
            if (b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46) return true; // GIF
            if (b.Length > 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46 && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50) return true; // WebP
            if (b.Length > 12 && b[4] == 0x66 && b[5] == 0x74 && b[6] == 0x79 && b[7] == 0x70) return true; // AVIF / HEIC (ftyp)
            return false;
        }
    }
}
