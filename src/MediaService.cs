using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace GlassPerch
{
    public class MediaState
    {
        public string Title = "";
        public string Artist = "";
        public string Album = "";
        public bool Playing;
        public bool HasSession;
        public double PositionSeconds;
        public double DurationSeconds;
        public byte[] Art;
        public string ArtKey = "";
        public string Source = "";
        public string SelectedApp = "";
        public List<KeyValuePair<string, string>> Sessions = new List<KeyValuePair<string, string>>();
    }

    public static class DispatcherProxy
    {
        public static void Post(Action action)
        {
            try
            {
                System.Windows.Application app = System.Windows.Application.Current;
                if (app != null && app.Dispatcher != null) app.Dispatcher.BeginInvoke(action);
                else action();
            }
            catch { }
        }
    }

    public class MediaService
    {
        private SynchronizationContext _ui;
        private Timer _timer;
        private readonly object _lock = new object();
        private MediaState _state = new MediaState();
        private string _selectedApp = "";
        private string _artKey = "";
        private byte[] _art;
        private GlobalSystemMediaTransportControlsSessionManager _manager;
        private GlobalSystemMediaTransportControlsSession _current;
        private long _tlStartTicks = 0;
        public event Action<MediaState> Updated;

        public MediaService()
        {
            _timer = new Timer(delegate { Poll(); }, null, 800, 1000);
        }

        public MediaState State { get { lock (_lock) { return Clone(_state); } } }

        private static MediaState Clone(MediaState s)
        {
            MediaState c = new MediaState();
            c.Title = s.Title; c.Artist = s.Artist; c.Album = s.Album; c.Playing = s.Playing; c.HasSession = s.HasSession;
            c.PositionSeconds = s.PositionSeconds; c.DurationSeconds = s.DurationSeconds; c.Art = s.Art; c.ArtKey = s.ArtKey;
            c.Source = s.Source; c.SelectedApp = s.SelectedApp; c.Sessions = new List<KeyValuePair<string, string>>(s.Sessions);
            return c;
        }

        public void SelectSession(string app)
        {
            _selectedApp = app ?? "";
            _artKey = "";
        }

        private static T WaitOp<T>(IAsyncOperation<T> op, int timeoutMs = 2500)
        {
            if (op == null) return default(T);
            DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (op.Status == AsyncStatus.Started && DateTime.UtcNow < end) Thread.Sleep(4);
            if (op.Status == AsyncStatus.Completed) return op.GetResults();
            return default(T);
        }

        private static string FriendlyName(string aumid)
        {
            if (string.IsNullOrEmpty(aumid)) return "Приложение";
            string raw = aumid.ToLowerInvariant();
            if (raw.Contains("zunemusic") || raw.Contains("media.player") || raw.Contains("mediaplayer") || raw.Contains("wmplayer")) return "Media Player";
            if (raw.Contains("spotify")) return "Spotify";
            if (raw.Contains("msedge")) return "Microsoft Edge";
            if (raw.Contains("chrome")) return "Google Chrome";
            if (raw.Contains("firefox")) return "Firefox";
            if (raw.Contains("yandex")) return "Яндекс Музыка";
            if (raw.Contains("music")) return "Музыка";
            if (raw.Contains("vlc")) return "VLC";
            if (raw.Contains("aimp")) return "AIMP";
            if (raw.Contains("foobar")) return "foobar2000";
            string s = aumid;
            int bang = s.LastIndexOf('!');
            if (bang >= 0 && bang + 1 < s.Length) s = s.Substring(bang + 1);
            int slash = s.LastIndexOf('\\');
            if (slash >= 0 && slash + 1 < s.Length) s = s.Substring(slash + 1);
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            if (s == "App" || s.Length == 0) return "Приложение";
            s = char.ToUpper(s[0]) + s.Substring(1);
            return s;
        }

        private void Poll()
        {
            try
            {
                if (_manager == null)
                {
                    _manager = WaitOp(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                    if (_manager == null) return;
                }
                MediaState st = new MediaState();
                IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions = _manager.GetSessions();
                GlobalSystemMediaTransportControlsSession chosen = null;
                foreach (GlobalSystemMediaTransportControlsSession s in sessions)
                {
                    string aumid = "";
                    try { aumid = s.SourceAppUserModelId ?? ""; } catch { }
                    st.Sessions.Add(new KeyValuePair<string, string>(aumid, FriendlyName(aumid)));
                    if (_selectedApp.Length > 0 && aumid == _selectedApp) chosen = s;
                }
                if (chosen == null && _selectedApp.Length > 0)
                {
                    _selectedApp = "";
                }
                if (chosen == null)
                {
                    chosen = _manager.GetCurrentSession();
                    if (chosen == null)
                    {
                        foreach (GlobalSystemMediaTransportControlsSession s in sessions)
                        {
                            try
                            {
                                GlobalSystemMediaTransportControlsSessionPlaybackInfo pi = s.GetPlaybackInfo();
                                if (pi != null && pi.PlaybackStatus.ToString() == "Playing") { chosen = s; break; }
                            }
                            catch { }
                        }
                    }
                    if (chosen == null && sessions.Count > 0) chosen = sessions[0];
                }

                if (chosen != null)
                {
                    st.HasSession = true;
                    string aumid = "";
                    try { aumid = chosen.SourceAppUserModelId ?? ""; } catch { }
                    st.SelectedApp = aumid;
                    st.Source = FriendlyName(aumid);
                    try
                    {
                        GlobalSystemMediaTransportControlsSessionMediaProperties p = WaitOp(chosen.TryGetMediaPropertiesAsync());
                        if (p != null)
                        {
                            st.Title = p.Title ?? "";
                            st.Artist = p.Artist ?? "";
                            st.Album = p.AlbumTitle ?? "";
                        }
                    }
                    catch { }
                    try
                    {
                        GlobalSystemMediaTransportControlsSessionPlaybackInfo info = chosen.GetPlaybackInfo();
                        if (info != null)
                        {
                            string ps = info.PlaybackStatus.ToString();
                            st.Playing = ps == "Playing";
                        }
                    }
                    catch { }
                    try
                    {
                        var tl = chosen.GetTimelineProperties();
                        st.DurationSeconds = Math.Max(0, (tl.EndTime - tl.StartTime).TotalSeconds);
                        st.PositionSeconds = Math.Max(0, Math.Min(st.DurationSeconds, (tl.Position - tl.StartTime).TotalSeconds));
                        _tlStartTicks = tl.StartTime.Ticks;
                    }
                    catch { }
                    try
                    {
                        string key = st.Title + "|" + st.Artist + "|" + st.Album;
                        if (key != _artKey)
                        {
                            _artKey = key; _art = null;
                            GlobalSystemMediaTransportControlsSessionMediaProperties p = null;
                            try { p = WaitOp(chosen.TryGetMediaPropertiesAsync()); } catch { }
                            if (p != null && p.Thumbnail != null)
                            {
                                IRandomAccessStreamWithContentType stream = WaitOp(p.Thumbnail.OpenReadAsync());
                                if (stream != null && stream.Size > 0 && stream.Size < 6 * 1024 * 1024)
                                {
                                    try
                                    {
                                        uint size = (uint)stream.Size;
                                        DataReader dr = new DataReader(stream.GetInputStreamAt(0));
                                        WaitOp(dr.LoadAsync(size));
                                        byte[] buf = new byte[size];
                                        dr.ReadBytes(buf);
                                        dr.Dispose();
                                        _art = buf;
                                    }
                                    catch { }
                                }
                            }
                        }
                        st.Art = _art; st.ArtKey = _artKey;
                    }
                    catch { }
                }
                lock (_lock)
                {
                    _current = chosen;
                    _state = st;
                }
                MediaState snapshot = Clone(st);
                DispatcherProxy.Post(delegate { Action<MediaState> h = Updated; if (h != null) h(snapshot); });
            }
            catch { }
        }

        public void TogglePlayPause()
        {
            try { GlobalSystemMediaTransportControlsSession s; lock (_lock) { s = _current; } if (s != null) WaitOp(s.TryTogglePlayPauseAsync()); } catch { }
        }
        public void Next()
        {
            try { GlobalSystemMediaTransportControlsSession s; lock (_lock) { s = _current; } if (s != null) WaitOp(s.TrySkipNextAsync()); } catch { }
        }
        public void Previous()
        {
            try { GlobalSystemMediaTransportControlsSession s; lock (_lock) { s = _current; } if (s != null) WaitOp(s.TrySkipPreviousAsync()); } catch { }
        }
        public void Seek(double relativeSeconds)
        {
            try
            {
                GlobalSystemMediaTransportControlsSession s; lock (_lock) { s = _current; }
                if (s == null) return;
                long ticks = _tlStartTicks + (long)(Math.Max(0, relativeSeconds) * 10000000.0);
                WaitOp(s.TryChangePlaybackPositionAsync(ticks));
            }
            catch { }
        }

        public static BitmapImage ImageFromBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }
    }
}
