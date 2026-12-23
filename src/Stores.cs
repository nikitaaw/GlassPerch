using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Threading;

namespace GlassPerch
{
    public static class JsonStore
    {
        private static JavaScriptSerializer _j = Create();
        private static JavaScriptSerializer Create()
        {
            JavaScriptSerializer j = new JavaScriptSerializer();
            j.MaxJsonLength = int.MaxValue;
            j.RecursionLimit = 100;
            return j;
        }
        public static T Load<T>(string name) where T : class
        {
            try
            {
                string path = AppPaths.DataFile(name);
                if (!File.Exists(path)) return null;
                return _j.Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch { return null; }
        }
        public static void Save(string name, object value)
        {
            try { File.WriteAllText(AppPaths.DataFile(name), _j.Serialize(value), new UTF8Encoding(false)); }
            catch { }
        }
        public static string Serialize(object value) { return _j.Serialize(value); }
        public static T Deserialize<T>(string json) { return _j.Deserialize<T>(json); }
    }

    // ---------------- reminders ----------------
    public class Reminder
    {
        public string Id;
        public string Text;
        public long DueTicks;
        public bool Notified;
        public bool Done;
        [ScriptIgnore]
        public DateTime Due { get { return new DateTime(DueTicks); } set { DueTicks = value.Ticks; } }
    }

    public class ReminderService
    {
        public List<Reminder> Items = new List<Reminder>();
        public event Action<Reminder> Due;
        public event Action Changed;
        private DispatcherTimer _timer;
        private List<Reminder> _pending = new List<Reminder>();

        public ReminderService()
        {
            Load();
            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(3);
            _timer.Tick += delegate { Check(); };
            _timer.Start();
        }

        private void Load()
        {
            List<Reminder> l = JsonStore.Load<List<Reminder>>("reminders.json");
            if (l != null) Items = l;
            DateTime now = DateTime.Now;
            Items.RemoveAll(delegate(Reminder r) { return r.Done || (r.Notified && r.Due < now.AddDays(-7)); });
            Save();
        }

        public void Save()
        {
            DateTime now = DateTime.Now;
            Items.RemoveAll(delegate(Reminder r) { return r.Done || (r.Notified && r.Due < now.AddDays(-7)); });
            JsonStore.Save("reminders.json", Items);
        }

        public Reminder Add(string text, DateTime due)
        {
            Reminder r = new Reminder();
            r.Id = Guid.NewGuid().ToString("N");
            r.Text = text;
            r.Due = due;
            Items.Add(r);
            Save();
            FireChanged();
            return r;
        }

        private void FireChanged() { Action h = Changed; if (h != null) h(); }
        public void Remove(Reminder r) { Items.Remove(r); Save(); FireChanged(); }
        public void Done(Reminder r) { r.Done = true; Items.Remove(r); Save(); FireChanged(); }
        public void Snooze(Reminder r, int minutes)
        {
            r.Due = DateTime.Now.AddMinutes(minutes);
            r.Notified = false;
            Save();
            FireChanged();
        }

        public List<Reminder> Upcoming()
        {
            List<Reminder> l = new List<Reminder>(Items);
            l.Sort(delegate(Reminder a, Reminder b) { return a.DueTicks.CompareTo(b.DueTicks); });
            return l;
        }

        private void Check()
        {
            DateTime now = DateTime.Now;
            _pending.Clear();
            foreach (Reminder r in Items)
            {
                if (!r.Notified && r.Due <= now) { r.Notified = true; _pending.Add(r); }
            }
            if (_pending.Count > 0)
            {
                Save();
                foreach (Reminder r in _pending) { Action<Reminder> h = Due; if (h != null) h(r); }
            }
        }
    }

    // ---------------- todo ----------------
    public class TodoItem
    {
        public string Id;
        public string Text;
        public bool Done;
        public long DueTicks;
        public bool HasDue;
        [ScriptIgnore]
        public DateTime Due { get { return new DateTime(DueTicks); } set { DueTicks = value.Ticks; } }
    }

    public class TodoStore
    {
        public List<TodoItem> Items = new List<TodoItem>();
        public event Action Changed;

        public TodoStore()
        {
            List<TodoItem> l = JsonStore.Load<List<TodoItem>>("todo.json");
            if (l != null) Items = l;
        }
        public void Save() { JsonStore.Save("todo.json", Items); Action h = Changed; if (h != null) h(); }
        public TodoItem Add(string text, DateTime due, bool hasDue)
        {
            TodoItem it = new TodoItem();
            it.Id = Guid.NewGuid().ToString("N"); it.Text = text; it.Due = due; it.HasDue = hasDue;
            Items.Insert(0, it); Save(); return it;
        }
        public void Toggle(TodoItem it) { it.Done = !it.Done; Save(); }
        public void Remove(TodoItem it) { Items.Remove(it); Save(); }
    }

    // ---------------- file shelf ----------------
    public class ShelfService
    {
        public List<string> Items = new List<string>();
        public event Action Changed;
        public ShelfService()
        {
            List<string> l = JsonStore.Load<List<string>>("shelf.json");
            if (l != null) Items = l;
            Items.RemoveAll(delegate(string p) { return !File.Exists(p) && !Directory.Exists(p); });
        }
        public void AddRange(IEnumerable<string> paths)
        {
            bool any = false;
            foreach (string p in paths)
            {
                if (string.IsNullOrEmpty(p)) continue;
                if (Items.Contains(p)) continue;
                Items.Add(p); any = true;
            }
            if (any) Save();
        }
        public void Remove(string p) { Items.Remove(p); Save(); }
        public void Clear() { Items.Clear(); Save(); }
        public void Save() { JsonStore.Save("shelf.json", Items); Action h = Changed; if (h != null) h(); }
    }

    // ---------------- clipboard history ----------------
    public class ClipEntry
    {
        public string Text;
        public bool Pinned;
        public long TimeTicks;
    }

    public class ClipboardService
    {
        public List<ClipEntry> Items = new List<ClipEntry>();
        public event Action Changed;
        private DispatcherTimer _timer;
        private string _lastText = null;
        private bool _enabled = false;
        private int _tick = 0;

        public ClipboardService()
        {
            List<ClipEntry> l = JsonStore.Load<List<ClipEntry>>("clipboard.json");
            if (l != null) Items = l;
        }

        public void SetEnabled(bool on)
        {
            _enabled = on;
            if (on && _timer == null)
            {
                try { _lastText = Clipboard.ContainsText() ? Clipboard.GetText() : null; } catch { }
                _timer = new DispatcherTimer();
                _timer.Interval = TimeSpan.FromMilliseconds(600);
                _timer.Tick += delegate { Poll(); };
                _timer.Start();
            }
            else if (!on && _timer != null) { _timer.Stop(); _timer = null; }
        }

        private void Poll()
        {
            _tick++;
            if (_tick % 40 == 0) SaveFile();
            try
            {
                if (!Clipboard.ContainsText()) return;
                string text = Clipboard.GetText();
                if (string.IsNullOrEmpty(text) || text == _lastText) return;
                _lastText = text;
                if (text.Length > 20000) text = text.Substring(0, 20000);
                AddEntry(text);
            }
            catch { }
        }

        private void AddEntry(string text)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i].Text == text) { Items.RemoveAt(i); break; }
            }
            ClipEntry e = new ClipEntry();
            e.Text = text; e.TimeTicks = DateTime.Now.Ticks;
            Items.Insert(0, e);
            Trim();
            SaveFile();
            Action h = Changed; if (h != null) h();
        }

        private void Trim()
        {
            int unpinned = 0;
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                if (Items[i].Pinned) continue;
                unpinned++;
                if (unpinned > 100) Items.RemoveAt(i);
            }
        }

        public void SetPinned(ClipEntry e, bool pinned) { e.Pinned = pinned; SaveFile(); Action h = Changed; if (h != null) h(); }
        public void Remove(ClipEntry e) { Items.Remove(e); SaveFile(); Action h = Changed; if (h != null) h(); }
        public void ClearUnpinned() { Items.RemoveAll(delegate(ClipEntry e) { return !e.Pinned; }); SaveFile(); Action h = Changed; if (h != null) h(); }
        public void CopyToClipboard(ClipEntry e)
        {
            try { _lastText = e.Text; Clipboard.SetText(e.Text); } catch { }
        }
        public void SaveFile() { JsonStore.Save("clipboard.json", Items); }
    }

    // ---------------- screen time ----------------
    public class ScreenTimeService
    {
        private Dictionary<string, Dictionary<string, int>> _data = new Dictionary<string, Dictionary<string, int>>();
        private DispatcherTimer _timer;
        private string _lastApp = null;
        private int _ticks = 0;
        public int MyPid = Process.GetCurrentProcess().Id;

        public ScreenTimeService()
        {
            Dictionary<string, Dictionary<string, int>> l = JsonStore.Load<Dictionary<string, Dictionary<string, int>>>("screentime.json");
            if (l != null) _data = l;
            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(2);
            _timer.Tick += delegate { Tick(); };
            _timer.Start();
        }

        private void Tick()
        {
            _ticks++;
            if (_ticks % 15 == 0) Flush();
            try
            {
                Native.LASTINPUTINFO li = new Native.LASTINPUTINFO();
                li.cbSize = (uint)Marshal.SizeOf(typeof(Native.LASTINPUTINFO));
                if (Native.GetLastInputInfo(ref li))
                {
                    uint idle = unchecked((uint)Environment.TickCount) - li.dwTime;
                    if (idle > 120000) return; // idle for more than 2 minutes
                }
                IntPtr fg = Native.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;
                uint pid; Native.GetWindowThreadProcessId(fg, out pid);
                if ((int)pid == MyPid) return;
                string name = "unknown";
                try { using (Process p = Process.GetProcessById((int)pid)) { name = p.ProcessName; } } catch { return; }
                if (string.IsNullOrEmpty(name)) return;
                string day = DateTime.Now.ToString("yyyy-MM-dd");
                Dictionary<string, int> d;
                if (!_data.TryGetValue(day, out d)) { d = new Dictionary<string, int>(); _data[day] = d; }
                int cur;
                d.TryGetValue(name, out cur);
                d[name] = cur + 2;
                _lastApp = name;
                // keep only last 14 days
                if (_data.Count > 14)
                {
                    List<string> keys = new List<string>(_data.Keys);
                    keys.Sort();
                    while (keys.Count > 14) { _data.Remove(keys[0]); keys.RemoveAt(0); }
                }
            }
            catch { }
        }

        public void Flush() { JsonStore.Save("screentime.json", _data); }

        public Dictionary<string, int> Today()
        {
            Dictionary<string, int> d;
            if (_data.TryGetValue(DateTime.Now.ToString("yyyy-MM-dd"), out d)) return new Dictionary<string, int>(d);
            return new Dictionary<string, int>();
        }

        public List<KeyValuePair<string, int>> Last7Days()
        {
            List<KeyValuePair<string, int>> res = new List<KeyValuePair<string, int>>();
            for (int i = 6; i >= 0; i--)
            {
                string day = DateTime.Now.Date.AddDays(-i).ToString("yyyy-MM-dd");
                Dictionary<string, int> d; int total = 0;
                if (_data.TryGetValue(day, out d)) { foreach (int v in d.Values) total += v; }
                res.Add(new KeyValuePair<string, int>(day, total));
            }
            return res;
        }

        public void Clear() { _data.Clear(); Flush(); }
    }

    // ---------------- system volume (Core Audio) ----------------
    public static class VolumeService
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
            [PreserveSig] int OpenPropertyStore(int stgmAccess, out IntPtr props);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out uint count);
            [PreserveSig] int SetMasterVolumeLevel(float level, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float level);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        private static IAudioEndpointVolume GetEndpoint()
        {
            IMMDeviceEnumerator en = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
            IMMDevice dev;
            int hr = en.GetDefaultAudioEndpoint(0, 0, out dev); // eRender, eConsole
            if (hr != 0 || dev == null) return null;
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            object o;
            hr = dev.Activate(ref iid, 23, IntPtr.Zero, out o);
            if (hr != 0) return null;
            return o as IAudioEndpointVolume;
        }

        public static bool TryGet(out double volume, out bool muted)
        {
            volume = 0; muted = false;
            try
            {
                IAudioEndpointVolume ep = GetEndpoint();
                if (ep == null) return false;
                float v; bool m;
                if (ep.GetMasterVolumeLevelScalar(out v) != 0) return false;
                if (ep.GetMute(out m) != 0) return false;
                volume = v; muted = m; return true;
            }
            catch { return false; }
        }

        public static bool TrySet(double volume)
        {
            try
            {
                IAudioEndpointVolume ep = GetEndpoint();
                if (ep == null) return false;
                Guid g = Guid.Empty;
                return ep.SetMasterVolumeLevelScalar((float)Math.Max(0, Math.Min(1, volume)), ref g) == 0;
            }
            catch { return false; }
        }

        public static bool TrySetMute(bool mute)
        {
            try
            {
                IAudioEndpointVolume ep = GetEndpoint();
                if (ep == null) return false;
                Guid g = Guid.Empty;
                return ep.SetMute(mute, ref g) == 0;
            }
            catch { return false; }
        }
    }
}
