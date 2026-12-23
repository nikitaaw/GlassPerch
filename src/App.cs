using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Threading;

namespace GlassPerch
{
    public class AppController
    {
        public MediaService Media;
        public ReminderService Reminders;
        public TodoStore Todo;
        public ShelfService Shelf;
        public ClipboardService Clipboard;
        public ScreenTimeService ScreenTime;
        public IslandWindow Island;
        public DockWindow Dock;
        public NotifyIcon Tray;

        private DispatcherTimer _themeTimer;
        private bool _taskbarHidden = false;
        private Bitmap _trayBitmap;
        private Icon _trayIcon;
        private EventWaitHandle _openEvent;
        private System.Windows.Forms.ToolStripMenuItem _dockMenuItem, _autoMenuItem;

        public AppController()
        {
            RestoreTaskbarUnconditionally();

            Media = new MediaService();
            Reminders = new ReminderService();
            Todo = new TodoStore();
            Shelf = new ShelfService();
            Clipboard = new ClipboardService();
            ScreenTime = new ScreenTimeService();

            Island = new IslandWindow(this);
            Clipboard.SetEnabled(SettingsStore.IsSectionEnabled("clipboard"));

            CreateTray();

            _themeTimer = new DispatcherTimer();
            _themeTimer.Interval = TimeSpan.FromMilliseconds(2500);
            _themeTimer.Tick += delegate { AutoRefreshTheme(); };
            _themeTimer.Start();

            if (SettingsStore.Current.DockEnabled) UpdateDock();

            // allow a second instance to ask us to open settings
            try
            {
                _openEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\GlassPerchOpen");
                Thread t = new Thread(delegate()
                {
                    while (true)
                    {
                        try
                        {
                            _openEvent.WaitOne();
                            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(delegate { OpenSettings(); }));
                        }
                        catch { break; }
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
            catch { }

            // one-time hint
            if (!SettingsStore.Current.FirstRunDone)
            {
                DispatcherTimer first = new DispatcherTimer();
                first.Interval = TimeSpan.FromMilliseconds(1400);
                first.Tick += delegate
                {
                    first.Stop();
                    SettingsStore.Current.FirstRunDone = true;
                    SettingsStore.Save();
                    Island.ShowToast("Наведите курсор на часы сверху — остров раскроется. Настройки — по правому клику на значок в трее.", "\uE946");
                };
                first.Start();
            }
        }

        // ---------------- theme ----------------
        public void ApplyTheme()
        {
            ThemeManager.RefreshFromSettings();
        }

        private void AutoRefreshTheme()
        {
            string mode = SettingsStore.Current.ColorMode;
            if (mode == "custom") return;
            string src;
            System.Windows.Media.Color c = ThemeManager.ResolveBase(out src);
            if (c != ThemeManager.BaseColor || src != ThemeManager.SourceLabel)
            {
                ThemeManager.Apply(c, SettingsStore.Current.Opacity);
            }
        }

        public void OnSectionsChanged()
        {
            Clipboard.SetEnabled(SettingsStore.IsSectionEnabled("clipboard"));
        }

        public void OpenSettings()
        {
            if (Island != null) Island.OpenSettings();
        }

        // ---------------- dock ----------------
        public void UpdateDock()
        {
            bool enabled = SettingsStore.Current.DockEnabled;
            if (enabled)
            {
                if (Dock == null) Dock = new DockWindow(this);
                SetOsTaskbarHidden(SettingsStore.Current.DockReplaceTaskbar);
                Dock.RefreshAll();
            }
            else
            {
                if (Dock != null) { Dock.Close(); Dock = null; }
                SetOsTaskbarHidden(false);
            }
        }

        private void SetOsTaskbarHidden(bool hide)
        {
            if (hide == _taskbarHidden) return;
            try
            {
                IntPtr t = Native.FindWindow("Shell_TrayWnd", null);
                IntPtr t2 = Native.FindWindow("Shell_SecondaryTrayWnd", null);
                if (t != IntPtr.Zero) Native.ShowWindow(t, hide ? Native.SW_HIDE : Native.SW_SHOW);
                if (t2 != IntPtr.Zero) Native.ShowWindow(t2, hide ? Native.SW_HIDE : Native.SW_SHOW);
                _taskbarHidden = hide;
            }
            catch { }
        }

        public void RestoreTaskbarUnconditionally()
        {
            try
            {
                IntPtr t = Native.FindWindow("Shell_TrayWnd", null);
                IntPtr t2 = Native.FindWindow("Shell_SecondaryTrayWnd", null);
                if (t != IntPtr.Zero) Native.ShowWindow(t, Native.SW_SHOW);
                if (t2 != IntPtr.Zero) Native.ShowWindow(t2, Native.SW_SHOW);
                _taskbarHidden = false;
            }
            catch { }
        }

        // ---------------- tray ----------------
        private void CreateTray()
        {
            try
            {
                _trayIcon = BuildTrayIcon();
                Tray = new NotifyIcon();
                Tray.Icon = _trayIcon;
                Tray.Text = "GlassPerch";
                Tray.Visible = true;

                ContextMenuStrip menu = new ContextMenuStrip();
                menu.Renderer = new ToolStripProfessionalRenderer(new DarkColors());
                menu.BackColor = Color.FromArgb(32, 30, 40);
                menu.ForeColor = Color.White;
                menu.ShowImageMargin = false;
                menu.Font = new Font("Segoe UI", 9f);

                menu.Items.Add(TrayItem("Открыть остров", delegate { Island.Expand(true); }));
                menu.Items.Add(TrayItem("Настройки", delegate { OpenSettings(); }));
                menu.Items.Add(new ToolStripSeparator());
                _dockMenuItem = TrayItem("Док", delegate
                {
                    SettingsStore.Current.DockEnabled = !SettingsStore.Current.DockEnabled;
                    SettingsStore.Save();
                    UpdateDock();
                });
                _dockMenuItem.CheckOnClick = false;
                menu.Items.Add(_dockMenuItem);
                _autoMenuItem = TrayItem("Запускать при входе в Windows", delegate
                {
                    SettingsStore.Current.StartWithWindows = !SettingsStore.Current.StartWithWindows;
                    SettingsStore.Save();
                    SettingsStore.ApplyStartup(SettingsStore.Current.StartWithWindows);
                });
                menu.Items.Add(_autoMenuItem);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(TrayItem("Выход", delegate { Quit(); }));
                menu.Opening += delegate
                {
                    _dockMenuItem.Checked = SettingsStore.Current.DockEnabled;
                    _autoMenuItem.Checked = SettingsStore.Current.StartWithWindows;
                };
                Tray.ContextMenuStrip = menu;
                Tray.DoubleClick += delegate { OpenSettings(); };
            }
            catch { }
        }

        private ToolStripMenuItem TrayItem(string text, Action click)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            it.ForeColor = Color.White;
            it.BackColor = Color.FromArgb(32, 30, 40);
            it.Padding = new Padding(4, 2, 4, 2);
            it.Click += delegate { click(); };
            return it;
        }

        private Icon BuildTrayIcon()
        {
            _trayBitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(_trayBitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (GraphicsPath bg = RoundRect(1, 1, 30, 30, 9))
                using (LinearGradientBrush br = new LinearGradientBrush(new Point(0, 0), new Point(32, 32), Color.FromArgb(0x86, 0x76, 0xFF), Color.FromArgb(0x25, 0x23, 0x3A)))
                {
                    g.FillPath(br, bg);
                }
                using (GraphicsPath pill = RoundRect(5, 10, 22, 12, 6))
                using (SolidBrush wp = new SolidBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)))
                {
                    g.FillPath(wp, pill);
                }
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(0x1C, 0x1A, 0x28))) g.FillEllipse(dot, 9, 14, 4.5f, 4.5f);
                using (SolidBrush dot2 = new SolidBrush(Color.FromArgb(0x6D, 0x5D, 0xF6))) g.FillEllipse(dot2, 16, 14, 4.5f, 4.5f);
            }
            IntPtr h = _trayBitmap.GetHicon();
            return Icon.FromHandle(h);
        }

        private static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = r * 2;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public void Quit()
        {
            try { ScreenTime.Flush(); } catch { }
            try { Clipboard.SaveFile(); } catch { }
            try { Reminders.Save(); } catch { }
            try { Todo.Save(); } catch { }
            try { Shelf.Save(); } catch { }
            try { SettingsStore.Save(); } catch { }
            try { if (Dock != null) { Dock.Close(); Dock = null; } } catch { }
            RestoreTaskbarUnconditionally();
            try { if (Tray != null) { Tray.Visible = false; Tray.Dispose(); Tray = null; } } catch { }
            try { System.Windows.Application.Current.Shutdown(); } catch { }
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            bool created = false;
            Mutex mutex = new Mutex(true, "Local\\GlassPerchSingleInstance", out created);
            if (!created)
            {
                try
                {
                    EventWaitHandle ev = EventWaitHandle.OpenExisting("Local\\GlassPerchOpen");
                    ev.Set();
                }
                catch { }
                return;
            }
            try
            {
                AppDomain.CurrentDomain.ProcessExit += delegate { RestoreTaskbarStatic(); };
                AppDomain.CurrentDomain.UnhandledException += delegate { RestoreTaskbarStatic(); };
                SettingsStore.Load();
                if (SettingsStore.Current.StartWithWindows) SettingsStore.ApplyStartup(true);
                ThemeManager.RefreshFromSettings();

                System.Windows.Application app = new System.Windows.Application();
                app.ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                {
                    Diag.Log("DISPATCHER EX: " + e.Exception);
                    e.Handled = true;
                };
                app.Startup += delegate
                {
                    Diag.Log("startup: load styles");
                    Ui.LoadStyles();
                    Diag.Log("startup: controller");
                    new AppController();
                    Diag.Log("startup: done");
                };
                app.Run();
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(AppPaths.DataFile("crash.log"), DateTime.Now + "\n" + ex); } catch { }
                RestoreTaskbarStatic();
            }
            finally
            {
                GC.KeepAlive(mutex);
            }
        }

        private static void RestoreTaskbarStatic()
        {
            try
            {
                IntPtr t = Native.FindWindow("Shell_TrayWnd", null);
                IntPtr t2 = Native.FindWindow("Shell_SecondaryTrayWnd", null);
                if (t != IntPtr.Zero) Native.ShowWindow(t, Native.SW_SHOW);
                if (t2 != IntPtr.Zero) Native.ShowWindow(t2, Native.SW_SHOW);
            }
            catch { }
        }
    }
}
