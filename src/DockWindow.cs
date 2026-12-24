using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DrawingColor = System.Drawing.Color;
using WpfColor = System.Windows.Media.Color;

namespace GlassPerch
{
    public static class DockItem
    {
        public static string LabelFor(string target)
        {
            if (string.IsNullOrEmpty(target)) return "";
            if (target.StartsWith("ms-settings", StringComparison.OrdinalIgnoreCase)) return "Параметры Windows";
            string name = "";
            try { name = Path.GetFileNameWithoutExtension(target); } catch { }
            string low = (name ?? "").ToLowerInvariant();
            if (low == "explorer") return "Проводник";
            if (low == "notepad") return "Блокнот";
            if (low == "calc") return "Калькулятор";
            if (low == "cmd") return "Командная строка";
            if (low == "msedge") return "Microsoft Edge";
            if (low == "chrome") return "Google Chrome";
            if (low == "firefox") return "Firefox";
            if (low == "taskmgr") return "Диспетчер задач";
            if (low == "mstsc") return "Подключение к удалённому рабочему столу";
            if (string.IsNullOrEmpty(name)) return target;
            return char.ToUpper(name[0]) + name.Substring(1);
        }
    }

    public class DarkColors : System.Windows.Forms.ProfessionalColorTable
    {
        public override DrawingColor MenuItemSelected { get { return DrawingColor.FromArgb(58, 54, 74); } }
        public override DrawingColor MenuItemBorder { get { return DrawingColor.FromArgb(84, 78, 110); } }
        public override DrawingColor ToolStripDropDownBackground { get { return DrawingColor.FromArgb(32, 30, 40); } }
        public override DrawingColor ImageMarginGradientBegin { get { return DrawingColor.FromArgb(32, 30, 40); } }
        public override DrawingColor ImageMarginGradientMiddle { get { return DrawingColor.FromArgb(32, 30, 40); } }
        public override DrawingColor ImageMarginGradientEnd { get { return DrawingColor.FromArgb(32, 30, 40); } }
        public override DrawingColor MenuBorder { get { return DrawingColor.FromArgb(64, 60, 84); } }
        public override DrawingColor SeparatorDark { get { return DrawingColor.FromArgb(64, 60, 84); } }
        public override DrawingColor SeparatorLight { get { return DrawingColor.FromArgb(64, 60, 84); } }
    }

    public class DockWindow
    {
        private AppController _app;
        private Window _win;
        private Border _panel;
        private ScrollViewer _scroll;
        private StackPanel _itemsPanel;
        private TextBlock _clockTime, _clockDate, _batteryText;
        private TextBlock _startGlyph;
        private DispatcherTimer _windowTimer, _clockTimer, _batteryTimer;
        private string _signature = "";
        private IntPtr _hwnd = IntPtr.Zero;
        private bool _loaded = false;
        public IntPtr Handle { get { return _hwnd; } }

        private string Position { get { string p = SettingsStore.Current.DockPosition; return p ?? "bottom"; } }
        private bool Vertical { get { string p = Position; return p == "left" || p == "right"; } }

        private class WinInfo { public IntPtr Hwnd; public int Pid; public string Title; public string Exe; public string ProcName; }

        public DockWindow(AppController app)
        {
            _app = app;
            double sw = SystemParameters.PrimaryScreenWidth;
            double sh = SystemParameters.PrimaryScreenHeight;
            double winW = Math.Min(sw, 1160);
            double winH = 104;

            _win = new Window();
            _win.WindowStyle = WindowStyle.None;
            _win.AllowsTransparency = true;
            _win.Background = null;
            _win.ShowInTaskbar = false;
            _win.Topmost = true;
            _win.ResizeMode = ResizeMode.NoResize;
            _win.WindowStartupLocation = WindowStartupLocation.Manual;
            _win.Title = "GlassPerch Dock";
            _win.Width = winW;
            _win.Height = winH;
            _win.Left = Math.Round((sw - winW) / 2.0);
            _win.UseLayoutRounding = true;

            _panel = new Border();
            _panel.HorizontalAlignment = HorizontalAlignment.Center;
            _panel.VerticalAlignment = VerticalAlignment.Bottom;
            _panel.Margin = new Thickness(0, 0, 0, 26);
            _panel.Background = ThemeManager.PanelBg;
            _panel.BorderBrush = ThemeManager.PanelBorder;
            _panel.BorderThickness = new Thickness(1);
            _panel.CornerRadius = new CornerRadius(20);
            _panel.Padding = new Thickness(12, 8, 14, 8);
            _panel.Effect = Ui.Shadow(30, 0.5, 5);
            _panel.MinHeight = 58;

            _itemsPanel = new StackPanel();
            _itemsPanel.Orientation = Orientation.Horizontal;
            _itemsPanel.VerticalAlignment = VerticalAlignment.Center;
            _scroll = new ScrollViewer();
            _scroll.Focusable = false;
            _scroll.CanContentScroll = false;
            _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _scroll.Content = _itemsPanel;
            _panel.Child = _scroll;
            _win.Content = _panel;

            _win.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                ShowDockMenu();
                e.Handled = true;
            };
            _win.SourceInitialized += delegate
            {
                _hwnd = new WindowInteropHelper(_win).Handle;
                HwndSource src = HwndSource.FromHwnd(_hwnd);
                if (src != null) src.AddHook(WndProc);
                RegisterDockHotkeys();
            };
            _win.Loaded += delegate { _loaded = true; Reposition(); };

            _windowTimer = new DispatcherTimer();
            _windowTimer.Interval = TimeSpan.FromMilliseconds(1400);
            _windowTimer.Tick += delegate { RefreshWindows(); };
            _windowTimer.Start();

            _clockTimer = new DispatcherTimer();
            _clockTimer.Interval = TimeSpan.FromSeconds(1);
            _clockTimer.Tick += delegate { RefreshClock(); };
            _clockTimer.Start();

            _batteryTimer = new DispatcherTimer();
            _batteryTimer.Interval = TimeSpan.FromSeconds(15);
            _batteryTimer.Tick += delegate { RefreshBattery(); };
            _batteryTimer.Start();

            ThemeManager.Changed += delegate { RefreshAll(); };
            _win.Show();
            RefreshClock();
            RefreshBattery();
            RefreshAll();
        }

        private void RegisterDockHotkeys()
        {
            try
            {
                for (int i = 0; i < 9; i++)
                {
                    Native.RegisterHotKey(_hwnd, 100 + i, Native.MOD_WIN | Native.MOD_NOREPEAT, (uint)(0x31 + i));
                }
            }
            catch { }
        }

        private void UnregisterDockHotkeys()
        {
            try
            {
                if (_hwnd != IntPtr.Zero) for (int i = 0; i < 9; i++) Native.UnregisterHotKey(_hwnd, 100 + i);
            }
            catch { }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0312)
            {
                int id = wParam.ToInt32();
                if (id >= 100 && id < 109)
                {
                    handled = true;
                    int index = id - 100;
                    List<string> pins = SettingsStore.Current.PinnedApps;
                    if (index < pins.Count) ClickPinned(pins[index]);
                }
            }
            return IntPtr.Zero;
        }

        public void Reposition()
        {
            double sw = SystemParameters.PrimaryScreenWidth;
            double sh = SystemParameters.PrimaryScreenHeight;
            string pos = Position;
            bool replace = SettingsStore.Current.DockReplaceTaskbar;
            double workLeft = 0, workTop = 0, workRight = sw, workBottom = sh;
            if (!replace)
            {
                Rect wa = SystemParameters.WorkArea;
                workLeft = Math.Max(0, wa.Left);
                workTop = Math.Max(0, wa.Top);
                workRight = Math.Min(sw, wa.Right);
                workBottom = Math.Min(sh, wa.Bottom);
            }
            if (pos == "left" || pos == "right")
            {
                double winW = 120;
                double bandH = Math.Max(240, workBottom - workTop);
                _win.Width = winW;
                _win.Height = bandH;
                _win.Top = workTop;
                _win.Left = pos == "left" ? workLeft : Math.Max(0, workRight - winW);
                _panel.HorizontalAlignment = pos == "left" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                _panel.VerticalAlignment = VerticalAlignment.Center;
                _panel.Margin = pos == "left" ? new Thickness(12, 0, 0, 0) : new Thickness(0, 0, 12, 0);
                _panel.CornerRadius = new CornerRadius(20);
                _panel.Padding = new Thickness(8, 10, 8, 10);
                _panel.MinHeight = 0;
                _panel.MaxHeight = Math.Max(200, bandH - 24);
                _panel.MaxWidth = double.PositiveInfinity;
            }
            else
            {
                bool top = pos == "top";
                double winW = Math.Min(workRight - workLeft, 1160);
                double winH = 104;
                _win.Width = winW;
                _win.Height = winH;
                _win.Left = Math.Round(workLeft + (workRight - workLeft - winW) / 2.0);
                // Leave room above a top dock for the island pill so they do not cover each other.
                _win.Top = top ? (workTop + 40) : Math.Max(0, workBottom - winH);
                _panel.HorizontalAlignment = HorizontalAlignment.Center;
                _panel.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                _panel.Margin = top ? new Thickness(0, 8, 0, 0) : new Thickness(0, 0, 0, 8);
                _panel.CornerRadius = new CornerRadius(20);
                _panel.Padding = new Thickness(12, 8, 14, 8);
                _panel.MinHeight = 58;
                _panel.MaxHeight = double.PositiveInfinity;
                _panel.MaxWidth = Math.Max(200, (workRight - workLeft) - 24);
            }
            ApplyOrientation();
        }

        private void ApplyOrientation()
        {
            bool v = Vertical;
            _itemsPanel.Orientation = v ? Orientation.Vertical : Orientation.Horizontal;
            _itemsPanel.HorizontalAlignment = HorizontalAlignment.Center;
            _itemsPanel.VerticalAlignment = VerticalAlignment.Center;
            if (v)
            {
                _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                _scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                _scroll.MaxHeight = Math.Max(160, _panel.MaxHeight - 20);
                _scroll.MaxWidth = double.PositiveInfinity;
            }
            else
            {
                _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                _scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                _scroll.MaxHeight = double.PositiveInfinity;
                _scroll.MaxWidth = Math.Max(160, _panel.MaxWidth - 26);
            }
        }

        public void RefreshAll()
        {
            Reposition();
            RefreshClock();
            RefreshWindows();
        }

        public void Close()
        {
            _windowTimer.Stop(); _clockTimer.Stop(); _batteryTimer.Stop();
            UnregisterDockHotkeys();
            try { _win.Close(); } catch { }
        }

        private void RefreshClock()
        {
            if (_clockTime == null || _clockDate == null) return;
            DateTime now = DateTime.Now;
            _clockTime.Text = now.ToString("HH:mm");
            _clockDate.Text = TimeParser.FormatDayShort(now) + ", " + TimeParser.FormatDateShort(now);
        }

        private void BuildRightCluster()
        {
            // (re)built inside RefreshWindows; kept small here)
        }

        private void RefreshBattery()
        {
            try
            {
                Native.SYSTEM_POWER_STATUS sps;
                if (Native.GetSystemPowerStatus(out sps) && sps.BatteryLifePercent != 255 && (sps.BatteryFlag & 128) == 0)
                {
                    if (_batteryText != null)
                    {
                        _batteryText.Text = sps.BatteryLifePercent + "%" + (sps.ACLineStatus == 1 ? " \u26A1" : "");
                        _batteryText.Visibility = Visibility.Visible;
                    }
                }
                else if (_batteryText != null) _batteryText.Visibility = Visibility.Collapsed;
            }
            catch { }
        }

        private string GetExePath(int pid)
        {
            try { using (Process p = Process.GetProcessById(pid)) { return p.MainModule.FileName; } } catch { return ""; }
        }

        private string GetProcName(int pid)
        {
            try { using (Process p = Process.GetProcessById(pid)) { return p.ProcessName; } } catch { return ""; }
        }

        private List<WinInfo> EnumRunningWindows()
        {
            List<WinInfo> res = new List<WinInfo>();
            int myPid = Process.GetCurrentProcess().Id;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                try
                {
                    if (!Native.IsWindowVisible(h)) return true;
                    if (Native.IsCloaked(h)) return true;
                    int len = Native.GetWindowTextLength(h);
                    if (len <= 0) return true;
                    string cls = "";
                    StringBuilder sb = new StringBuilder(256);
                    Native.GetClassName(h, sb, sb.Capacity);
                    cls = sb.ToString();
                    if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "Progman" || cls == "WorkerW") return true;
                    int exStyle = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                    if ((exStyle & Native.WS_EX_TOOLWINDOW) != 0) return true;
                    if (Native.GetWindow(h, 4) != IntPtr.Zero) return true; // owned popup
                    uint pid; Native.GetWindowThreadProcessId(h, out pid);
                    if ((int)pid == myPid) return true;
                    StringBuilder tb = new StringBuilder(len + 2);
                    Native.GetWindowText(h, tb, tb.Capacity);
                    string title = tb.ToString().Trim();
                    if (title.Length == 0) return true;
                    if (title == "Program Manager") return true;
                    WinInfo w = new WinInfo();
                    w.Hwnd = h; w.Pid = (int)pid; w.Title = title;
                    res.Add(w);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return res;
        }

        private void RefreshWindows()
        {
            List<WinInfo> wins = EnumRunningWindows();
            // enrich + signature
            List<WinInfo> shown = new List<WinInfo>();
            HashSet<string> seenProc = new HashSet<string>();
            StringBuilder sig = new StringBuilder();
            int runLimit = Vertical ? 5 : 8;
            foreach (WinInfo w in wins)
            {
                string proc = GetProcName(w.Pid);
                if (proc == "ApplicationFrameHost" || proc == "TextInputHost" || proc == "ShellExperienceHost" || proc == "SearchHost" || proc == "StartMenuExperienceHost" || proc == "LockApp") continue;
                if (string.IsNullOrEmpty(proc)) continue;
                // one item per process (first window), keep deterministic by Z-order
                if (!seenProc.Add(proc + "|" + w.Title)) continue;
                w.ProcName = proc;
                w.Exe = GetExePath(w.Pid);
                shown.Add(w);
                sig.Append(w.Hwnd.ToInt64()).Append('|').Append(w.Title).Append('|');
                if (shown.Count >= runLimit) break;
            }
            IntPtr fg = Native.GetForegroundWindow();
            sig.Append("|fg=").Append(fg.ToInt64());
            sig.Append("|pins=").Append(string.Join(",", SettingsStore.Current.PinnedApps.ToArray()));
            sig.Append("|theme=").Append(ThemeManager.IsDark);
            sig.Append("|pos=").Append(Position);
            string signature = sig.ToString();
            UpdateRightCluster(fg);
            if (signature == _signature && _itemsPanel.Children.Count > 0) return;
            _signature = signature;
            BuildBar(shown, fg);
        }

        private void UpdateRightCluster(IntPtr fg) { }

        private void BuildBar(List<WinInfo> running, IntPtr fg)
        {
            _itemsPanel.Children.Clear();
            _clockTime = null; _clockDate = null; _batteryText = null;
            bool v = Vertical;
            double box = v ? 38 : 44;
            double iconSz = v ? 22 : 26;
            double startBox = v ? 38 : 42;

            // start button
            Clickable start = new Clickable();
            start.Width = startBox; start.Height = startBox; start.CornerRadius = new CornerRadius(12);
            start.HoverBg = ThemeManager.Hover;
            start.Margin = v ? new Thickness(0, 0, 0, 3) : new Thickness(0, 0, 4, 0);
            start.ToolTip = "Пуск";
            System.Windows.Controls.Primitives.UniformGrid sg = new System.Windows.Controls.Primitives.UniformGrid();
            sg.Columns = 2; sg.Rows = 2;
            sg.Width = v ? 20 : 22; sg.Height = v ? 20 : 22;
            sg.HorizontalAlignment = HorizontalAlignment.Center;
            sg.VerticalAlignment = VerticalAlignment.Center;
            for (int i = 0; i < 4; i++)
            {
                Border sq = new Border();
                sq.CornerRadius = new CornerRadius(2.5);
                sq.Background = ThemeManager.Accent;
                sq.Margin = new Thickness(2);
                sg.Children.Add(sq);
            }
            start.Child = sg;
            start.Clicked += delegate { Native.SendWinKey(); };
            _itemsPanel.Children.Add(start);

            // pinned
            foreach (string raw in SettingsStore.Current.PinnedApps)
            {
                string target = raw;
                _itemsPanel.Children.Add(BuildPinnedItem(target));
            }

            _itemsPanel.Children.Add(MakeSeparator());

            // running
            foreach (WinInfo w in running)
            {
                WinInfo info = w;
                Clickable item = new Clickable();
                item.Width = box; item.Height = box; item.CornerRadius = new CornerRadius(12);
                item.HoverBg = ThemeManager.Hover;
                item.Margin = v ? new Thickness(0, 1, 0, 1) : new Thickness(2, 0, 2, 0);
                item.ToolTip = w.Title;
                Grid g = new Grid();
                ImageSource img = !string.IsNullOrEmpty(w.Exe) ? IconHelper.Get(w.Exe) : null;
                if (img != null)
                {
                    Image im = new Image();
                    im.Source = img; im.Width = iconSz; im.Height = iconSz;
                    im.HorizontalAlignment = HorizontalAlignment.Center; im.VerticalAlignment = VerticalAlignment.Center;
                    im.Margin = v ? new Thickness(0, -1, 0, 0) : new Thickness(0, -2, 0, 0);
                    RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                    g.Children.Add(im);
                }
                else
                {
                    string letter = string.IsNullOrEmpty(w.ProcName) ? "?" : w.ProcName.Substring(0, 1).ToUpperInvariant();
                    TextBlock lt = Ui.T(letter, v ? 14 : 16, ThemeManager.Text, FontWeights.Bold);
                    lt.HorizontalAlignment = HorizontalAlignment.Center; lt.VerticalAlignment = VerticalAlignment.Center;
                    lt.Margin = new Thickness(0, -2, 0, 0);
                    g.Children.Add(lt);
                }
                bool isFg = (w.Hwnd == fg);
                Border bar = new Border();
                bar.Background = isFg ? ThemeManager.Accent : ThemeManager.SubText;
                if (v)
                {
                    bar.Width = 3; bar.Height = isFg ? 14 : 4; bar.CornerRadius = new CornerRadius(1.5);
                    bar.HorizontalAlignment = HorizontalAlignment.Left; bar.VerticalAlignment = VerticalAlignment.Center;
                    bar.Margin = new Thickness(3, 0, 0, 0);
                }
                else
                {
                    bar.Height = 3; bar.Width = isFg ? 18 : 5; bar.CornerRadius = new CornerRadius(1.5);
                    bar.HorizontalAlignment = HorizontalAlignment.Center; bar.VerticalAlignment = VerticalAlignment.Bottom;
                    bar.Margin = new Thickness(0, 0, 0, 5);
                }
                g.Children.Add(bar);
                item.Child = g;
                item.Clicked += delegate { ClickWindow(info); };
                item.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ShowWindowMenu(info); };
                _itemsPanel.Children.Add(item);
            }

            _itemsPanel.Children.Add(MakeSeparator());

            // gear button
            Clickable gear = Ui.IconButton("\uE713", "Настройки GlassPerch", delegate { _app.OpenSettings(); }, v ? 32 : 36, v ? 14 : 15, null, ThemeManager.SubText);
            if (v) gear.Margin = new Thickness(0, 2, 0, 2);
            _itemsPanel.Children.Add(gear);

            // clock
            StackPanel clock = Ui.Col();
            clock.VerticalAlignment = VerticalAlignment.Center;
            clock.HorizontalAlignment = HorizontalAlignment.Center;
            clock.Margin = v ? new Thickness(0, 8, 0, 4) : new Thickness(10, 0, 8, 0);
            _clockTime = Ui.T("", 14, ThemeManager.Text, FontWeights.SemiBold);
            _clockTime.HorizontalAlignment = v ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            _clockDate = Ui.T("", 10.5, ThemeManager.SubText);
            _clockDate.HorizontalAlignment = v ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            clock.Children.Add(_clockTime);
            clock.Children.Add(_clockDate);
            _itemsPanel.Children.Add(clock);

            // battery
            _batteryText = Ui.T("", 11.5, ThemeManager.SubText, FontWeights.SemiBold);
            _batteryText.VerticalAlignment = VerticalAlignment.Center;
            _batteryText.HorizontalAlignment = v ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            _batteryText.Margin = v ? new Thickness(0, 0, 0, 2) : new Thickness(0, 0, 2, 0);
            _itemsPanel.Children.Add(_batteryText);

            RefreshClock();
            RefreshBattery();
        }

        private Border MakeSeparator()
        {
            bool v = Vertical;
            Border sep = new Border();
            sep.Background = ThemeManager.Divider;
            if (v)
            {
                sep.Width = 22; sep.Height = 1;
                sep.Margin = new Thickness(0, 6, 0, 6);
                sep.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                sep.Width = 1; sep.Height = 24;
                sep.Margin = new Thickness(8, 0, 8, 0);
                sep.VerticalAlignment = VerticalAlignment.Center;
            }
            return sep;
        }

        private Clickable BuildPinnedItem(string target)
        {
            bool v = Vertical;
            double box = v ? 38 : 44;
            double iconSz = v ? 22 : 26;
            Clickable item = new Clickable();
            item.Width = box; item.Height = box; item.CornerRadius = new CornerRadius(12);
            item.HoverBg = ThemeManager.Hover;
            item.Margin = v ? new Thickness(0, 1, 0, 1) : new Thickness(2, 0, 2, 0);
            item.ToolTip = DockItem.LabelFor(target);
            ImageSource img = IconHelper.Get(target);
            if (img != null)
            {
                Image im = new Image();
                im.Source = img; im.Width = iconSz; im.Height = iconSz;
                im.HorizontalAlignment = HorizontalAlignment.Center; im.VerticalAlignment = VerticalAlignment.Center;
                im.Margin = v ? new Thickness(0, -1, 0, 0) : new Thickness(0, -2, 0, 0);
                RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                item.Child = im;
            }
            else
            {
                TextBlock gi = Ui.Icon(target.StartsWith("ms-settings") ? "\uE713" : "\uE7C3", v ? 18 : 20, ThemeManager.Text);
                gi.Margin = v ? new Thickness(0, -1, 0, 0) : new Thickness(0, -2, 0, 0);
                item.Child = gi;
            }
            item.Clicked += delegate { ClickPinned(target); };
            item.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ShowPinnedMenu(target); };
            return item;
        }

        private void ClickWindow(WinInfo w)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == w.Hwnd && !Native.IsIconic(w.Hwnd)) Native.ShowWindow(w.Hwnd, Native.SW_MINIMIZE);
            else Native.ActivateWindow(w.Hwnd);
            RefreshWindows();
        }

        private void ClickPinned(string target)
        {
            try
            {
                if (target.StartsWith("ms-settings", StringComparison.OrdinalIgnoreCase))
                {
                    Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                    return;
                }
                string exeTarget = target;
                if (target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    string t = IconHelper.ResolveShortcut(target);
                    if (!string.IsNullOrEmpty(t)) exeTarget = t;
                }
                string procName = "";
                try { procName = Path.GetFileNameWithoutExtension(exeTarget); } catch { }
                List<WinInfo> wins = EnumRunningWindows();
                WinInfo match = null;
                foreach (WinInfo w in wins)
                {
                    if (w.Pid == Process.GetCurrentProcess().Id) continue;
                    string pn = GetProcName(w.Pid);
                    string exe = GetExePath(w.Pid);
                    if ((procName.Length > 0 && string.Equals(pn, procName, StringComparison.OrdinalIgnoreCase)) ||
                        (exe.Length > 0 && string.Equals(exe, exeTarget, StringComparison.OrdinalIgnoreCase)))
                    {
                        match = w; break;
                    }
                }
                if (match != null)
                {
                    IntPtr fg = Native.GetForegroundWindow();
                    if (fg == match.Hwnd && !Native.IsIconic(match.Hwnd)) Native.ShowWindow(match.Hwnd, Native.SW_MINIMIZE);
                    else Native.ActivateWindow(match.Hwnd);
                }
                else
                {
                    Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                }
                RefreshWindows();
            }
            catch (Exception ex)
            {
                _app.Island.ShowToast("Не удалось запустить: " + ex.Message, "\uE7BA");
            }
        }

        // ---------------- context menus ----------------
        private System.Windows.Forms.ContextMenuStrip NewMenu()
        {
            System.Windows.Forms.ContextMenuStrip m = new System.Windows.Forms.ContextMenuStrip();
            m.Renderer = new System.Windows.Forms.ToolStripProfessionalRenderer(new DarkColors());
            m.BackColor = DrawingColor.FromArgb(32, 30, 40);
            m.ForeColor = DrawingColor.White;
            m.ShowImageMargin = false;
            m.Font = new System.Drawing.Font("Segoe UI", 9f);
            return m;
        }

        private System.Windows.Forms.ToolStripMenuItem MenuItem(string text, Action click)
        {
            System.Windows.Forms.ToolStripMenuItem it = new System.Windows.Forms.ToolStripMenuItem(text);
            it.ForeColor = DrawingColor.White;
            it.BackColor = DrawingColor.FromArgb(32, 30, 40);
            it.Padding = new System.Windows.Forms.Padding(4, 2, 4, 2);
            if (click != null) it.Click += delegate { click(); };
            return it;
        }

        private void ShowMenu(System.Windows.Forms.ContextMenuStrip menu)
        {
            System.Drawing.Point p = System.Windows.Forms.Cursor.Position;
            menu.Show(p);
        }

        private void ShowDockMenu()
        {
            System.Windows.Forms.ContextMenuStrip m = NewMenu();
            m.Items.Add(MenuItem("Открыть остров", delegate { _app.OpenSettings(); }));
            m.Items.Add(MenuItem("Диспетчер задач", delegate { try { Process.Start("taskmgr.exe"); } catch { } }));
            m.Items.Add(MenuItem("Параметры Windows", delegate { try { Process.Start("ms-settings:"); } catch { } }));
            m.Items.Add(MenuItem("Скрыть док до перезапуска", delegate
            {
                SettingsStore.Current.DockEnabled = false; SettingsStore.Save(); _app.UpdateDock();
                _app.Island.ShowToast("Док отключён. Включить снова можно в настройках острова.", "\uE946");
            }));
            m.Items.Add(MenuItem("Выход из GlassPerch", delegate { _app.Quit(); }));
            ShowMenu(m);
        }

        private void ShowWindowMenu(WinInfo w)
        {
            System.Windows.Forms.ContextMenuStrip m = NewMenu();
            bool iconic = Native.IsIconic(w.Hwnd);
            m.Items.Add(MenuItem(iconic ? "Восстановить" : "Свернуть", delegate { Native.ShowWindow(w.Hwnd, iconic ? Native.SW_RESTORE : Native.SW_MINIMIZE); RefreshWindows(); }));
            m.Items.Add(MenuItem("Закрыть окно", delegate { Native.PostMessage(w.Hwnd, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); RefreshWindows(); }));
            if (!string.IsNullOrEmpty(w.Exe) && !SettingsStore.Current.PinnedApps.Contains(w.Exe))
            {
                m.Items.Add(MenuItem("Закрепить в доке", delegate
                {
                    SettingsStore.Current.PinnedApps.Add(w.Exe); SettingsStore.Save(); _app.UpdateDock();
                }));
            }
            m.Items.Add(MenuItem(_app.Island != null ? "Настройки" : "Настройки", delegate { _app.OpenSettings(); }));
            ShowMenu(m);
        }

        private void ShowPinnedMenu(string target)
        {
            System.Windows.Forms.ContextMenuStrip m = NewMenu();
            m.Items.Add(MenuItem("Запустить", delegate { ClickPinned(target); }));
            if (!target.StartsWith("ms-settings", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
            {
                m.Items.Add(MenuItem("Показать в проводнике", delegate
                {
                    try { Process.Start("explorer.exe", "/select,\"" + target + "\""); } catch { }
                }));
            }
            m.Items.Add(MenuItem("Открепить", delegate
            {
                SettingsStore.Current.PinnedApps.Remove(target); SettingsStore.Save(); _app.UpdateDock();
            }));
            ShowMenu(m);
        }
    }
}
