using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace GlassPerch
{
    public class IslandWindow
    {
        public AppController App;
        public MediaService Media { get { return App.Media; } }
        public ReminderService Reminders { get { return App.Reminders; } }
        public TodoStore Todo { get { return App.Todo; } }
        public ShelfService Shelf { get { return App.Shelf; } }
        public ClipboardService Clipboard { get { return App.Clipboard; } }
        public ScreenTimeService ScreenTime { get { return App.ScreenTime; } }

        private Window _win;
        private Border _panel;
        private Grid _closedView, _expandedView;
        private TextBlock _pillTime, _pillDate;
        private Ellipse _pillDot;
        private StackPanel _tabBar;
        private Border _contentHost;
        private Border _toast;
        private TextBlock _toastGlyph, _toastText;
        private StackPanel _toastButtons;
        private Border _dropOverlay;
        private TextBlock _pinIcon;
        private Clickable _pinBtn;

        private const double PillH = 36;
        private const double WinMargin = 28;
        private const double ShadowBottom = 42;
        private double _expW = 884, _expH = 580, _winW = 940, _winH = 622;

        private DispatcherTimer _animTimer, _clockTimer, _hoverExpandTimer, _hoverCollapseTimer, _dropLeaveTimer, _toastTimer, _toastNextTimer, _outsideTimer;
        private IntPtr _hwnd = IntPtr.Zero;
        private int _myPid = Process.GetCurrentProcess().Id;
        private bool _prevLmb = false, _prevRmb = false;
        private double _t = 0, _target = 0;
        private bool _pinned = false;
        private bool _dragging = false;
        private bool _toastForcedOpen = false;
        private bool _hoverPending = false;

        private readonly Dictionary<string, ITab> _tabs = new Dictionary<string, ITab>();
        private readonly Dictionary<string, Clickable> _tabButtons = new Dictionary<string, Clickable>();
        private readonly Dictionary<string, TextBlock> _tabIcons = new Dictionary<string, TextBlock>();
        private readonly Dictionary<string, Ellipse> _tabDots = new Dictionary<string, Ellipse>();
        private string _currentId = "";
        private ITab _currentTab = null;
        private List<SectionDef> _visibleDefs = new List<SectionDef>();

        private class ToastItem { public string Text; public string Glyph; public Reminder Reminder; public Action Action; }
        private Queue<ToastItem> _toastQueue = new Queue<ToastItem>();
        private ToastItem _toastCurrent = null;

        public IslandWindow(AppController app)
        {
            App = app;
            try { CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("ru-RU"); } catch { }

            double sw = SystemParameters.PrimaryScreenWidth;
            double sh = SystemParameters.PrimaryScreenHeight;
            _expW = Math.Min(884, Math.Max(480, sw - 40));
            _expH = Math.Min(580, Math.Max(380, sh - 70));
            _winW = _expW + WinMargin * 2;
            _winH = _expH + ShadowBottom;

            _win = new Window();
            _win.WindowStyle = WindowStyle.None;
            _win.AllowsTransparency = true;
            _win.Background = null;
            _win.ShowInTaskbar = false;
            _win.Topmost = true;
            _win.ResizeMode = ResizeMode.NoResize;
            _win.WindowStartupLocation = WindowStartupLocation.Manual;
            _win.Title = "GlassPerch";
            _win.Width = _winW;
            _win.Height = _winH;
            _win.Left = Math.Round((sw - _winW) / 2.0);
            _win.Top = 0;
            _win.AllowDrop = true;
            _win.UseLayoutRounding = true;

            _panel = new Border();
            _panel.HorizontalAlignment = HorizontalAlignment.Center;
            _panel.VerticalAlignment = VerticalAlignment.Top;
            _panel.Background = ThemeManager.PanelBg;
            _panel.BorderBrush = ThemeManager.PanelBorder;
            _panel.BorderThickness = new Thickness(1);
            _panel.CornerRadius = new CornerRadius(0, 0, 18, 18);
            _panel.Width = CollapsedWidth();
            _panel.Height = PillH;
            _panel.Effect = Ui.Shadow(34, 0.5, 6);
            _win.Content = _panel;

            Grid layers = new Grid();
            _panel.Child = layers;

            // ------- collapsed pill -------
            _closedView = new Grid();
            _closedView.Background = Brushes.Transparent;
            _closedView.Cursor = Cursors.Hand;
            StackPanel pillRow = new StackPanel();
            pillRow.Orientation = Orientation.Horizontal;
            pillRow.HorizontalAlignment = HorizontalAlignment.Center;
            pillRow.VerticalAlignment = VerticalAlignment.Center;

            _pillDot = new Ellipse();
            _pillDot.Width = 6; _pillDot.Height = 6;
            _pillDot.Fill = ThemeManager.Accent;
            _pillDot.Margin = new Thickness(0, 0, 8, 0);
            _pillDot.Visibility = Visibility.Collapsed;
            pillRow.Children.Add(_pillDot);

            _pillTime = Ui.T("--:--", 15.5, ThemeManager.Text, FontWeights.Bold);
            pillRow.Children.Add(_pillTime);
            _pillDate = Ui.T("", 13, ThemeManager.SubText);
            _pillDate.Margin = new Thickness(10, 0, 0, 0);
            pillRow.Children.Add(_pillDate);
            _closedView.Children.Add(pillRow);
            _closedView.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_target < 0.5) Expand(true);
                else if (!_pinned) { _pinned = true; RefreshPin(); }
            };
            layers.Children.Add(_closedView);

            // ------- expanded island -------
            _expandedView = new Grid();
            _expandedView.Opacity = 0;
            _expandedView.IsHitTestVisible = false;
            _expandedView.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            _expandedView.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layers.Children.Add(_expandedView);

            Grid topBar = new Grid();
            topBar.Margin = new Thickness(52, 6, 52, 0);
            _tabBar = new StackPanel();
            _tabBar.Orientation = Orientation.Horizontal;
            _tabBar.HorizontalAlignment = HorizontalAlignment.Center;
            _tabBar.VerticalAlignment = VerticalAlignment.Center;
            topBar.Children.Add(_tabBar);
            _expandedView.Children.Add(topBar);

            _pinBtn = new Clickable();
            _pinBtn.Width = 34; _pinBtn.Height = 34; _pinBtn.CornerRadius = new CornerRadius(11);
            _pinBtn.HorizontalAlignment = HorizontalAlignment.Right;
            _pinBtn.VerticalAlignment = VerticalAlignment.Center;
            _pinBtn.Margin = new Thickness(0, 0, 16, 0);
            _pinIcon = Ui.Icon("\uE718", 14, ThemeManager.SubText);
            _pinBtn.Child = _pinIcon;
            _pinBtn.ToolTip = "Закрепить остров";
            _pinBtn.HoverBg = ThemeManager.Hover;
            _pinBtn.Clicked += delegate { TogglePin(); };
            _expandedView.Children.Add(_pinBtn);

            _contentHost = new Border();
            _contentHost.Margin = new Thickness(16, 0, 16, 16);
            Grid.SetRow(_contentHost, 1);
            _expandedView.Children.Add(_contentHost);

            // toast overlay
            _toast = new Border();
            _toast.HorizontalAlignment = HorizontalAlignment.Center;
            _toast.VerticalAlignment = VerticalAlignment.Top;
            _toast.Margin = new Thickness(0, 62, 0, 0);
            _toast.Padding = new Thickness(16, 11, 12, 11);
            _toast.CornerRadius = new CornerRadius(15);
            _toast.Background = ThemeManager.PopupBg;
            _toast.BorderBrush = ThemeManager.Accent;
            _toast.BorderThickness = new Thickness(1);
            _toast.MaxWidth = 660;
            _toast.Visibility = Visibility.Collapsed;
            _toast.Effect = Ui.Shadow(22, 0.45, 5);
            Panel.SetZIndex(_toast, 30);
            Grid toastGrid = new Grid();
            toastGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            toastGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toastGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _toastGlyph = Ui.Icon("\uE946", 17, ThemeManager.Accent);
            _toastGlyph.Margin = new Thickness(0, 0, 12, 0);
            toastGrid.Children.Add(_toastGlyph);
            _toastText = Ui.T("", 13.5, ThemeManager.Text, FontWeights.SemiBold, true);
            Grid.SetColumn(_toastText, 1);
            toastGrid.Children.Add(_toastText);
            _toastButtons = new StackPanel(); _toastButtons.Orientation = Orientation.Horizontal; _toastButtons.Margin = new Thickness(12, 0, 0, 0); _toastButtons.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_toastButtons, 2);
            toastGrid.Children.Add(_toastButtons);
            _toast.Child = toastGrid;
            layers.Children.Add(_toast);

            // drop overlay
            _dropOverlay = new Border();
            _dropOverlay.Margin = new Thickness(10, 10, 10, 10);
            _dropOverlay.CornerRadius = new CornerRadius(22);
            _dropOverlay.Background = ThemeManager.AccentSoft;
            _dropOverlay.BorderBrush = ThemeManager.Accent;
            _dropOverlay.BorderThickness = new Thickness(2);
            _dropOverlay.Visibility = Visibility.Collapsed;
            _dropOverlay.IsHitTestVisible = false;
            Panel.SetZIndex(_dropOverlay, 40);
            StackPanel dropStack = Ui.Col();
            dropStack.VerticalAlignment = VerticalAlignment.Center;
            dropStack.HorizontalAlignment = HorizontalAlignment.Center;
            TextBlock dropIcon = Ui.Icon("\uE896", 34, ThemeManager.Accent);
            dropIcon.HorizontalAlignment = HorizontalAlignment.Center;
            dropStack.Children.Add(dropIcon);
            TextBlock dropText = Ui.T("Отпустите — файлы появятся на полке", 16, ThemeManager.Text, FontWeights.SemiBold);
            dropText.HorizontalAlignment = HorizontalAlignment.Center;
            dropText.Margin = new Thickness(0, 10, 0, 0);
            dropStack.Children.Add(dropText);
            _dropOverlay.Child = dropStack;
            layers.Children.Add(_dropOverlay);

            // ------- mouse hover -------
            _hoverExpandTimer = new DispatcherTimer();
            _hoverExpandTimer.Interval = TimeSpan.FromMilliseconds(110);
            _hoverExpandTimer.Tick += delegate { _hoverExpandTimer.Stop(); if (!_dragging && _target < 0.5 && SettingsStore.Current.ExpandOnHover && _panel.IsMouseOver) Expand(false); };
            _hoverCollapseTimer = new DispatcherTimer();
            _hoverCollapseTimer.Interval = TimeSpan.FromMilliseconds(280);
            _hoverCollapseTimer.Tick += delegate
            {
                _hoverCollapseTimer.Stop();
                if (_target > 0.5 && !_pinned && !_dragging && !_panel.IsMouseOver) Collapse(false);
            };
            _dropLeaveTimer = new DispatcherTimer();
            _dropLeaveTimer.Interval = TimeSpan.FromMilliseconds(160);
            _dropLeaveTimer.Tick += delegate { _dropLeaveTimer.Stop(); _dragging = false; _dropOverlay.Visibility = Visibility.Collapsed; if (!_pinned && !_panel.IsMouseOver) Collapse(false); };

            _panel.MouseEnter += delegate
            {
                _hoverCollapseTimer.Stop();
                if (_target < 0.5 && SettingsStore.Current.ExpandOnHover && !_dragging) { _hoverExpandTimer.Stop(); _hoverExpandTimer.Start(); }
            };
            _panel.MouseLeave += delegate
            {
                _hoverExpandTimer.Stop();
                if (_target > 0.5 && !_pinned && !_dragging) { _hoverCollapseTimer.Stop(); _hoverCollapseTimer.Start(); }
            };

            // ------- drag & drop -------
            _win.PreviewDragEnter += OnDragOver;
            _win.PreviewDragOver += OnDragOver;
            _win.PreviewDragLeave += delegate(object s, DragEventArgs e)
            {
                _dropLeaveTimer.Stop(); _dropLeaveTimer.Start();
            };
            _win.PreviewDrop += OnDrop;
            _win.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && _target > 0.5) { e.Handled = true; Collapse(true); }
            };
            _win.SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(_win).Handle;
                    _hwnd = hwnd;
                    HwndSource src = HwndSource.FromHwnd(hwnd);
                    if (src != null) src.AddHook(WndProc);
                    if (!Native.RegisterHotKey(hwnd, 1, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, 0x20))
                        Native.RegisterHotKey(hwnd, 1, Native.MOD_CONTROL | Native.MOD_SHIFT, 0x20);
                }
                catch { }
            };

            // Click anywhere outside the island (other apps, desktop, dock) collapses an open island.
            _outsideTimer = new DispatcherTimer();
            _outsideTimer.Interval = TimeSpan.FromMilliseconds(60);
            _outsideTimer.Tick += delegate { CheckOutsideClick(); };
            _outsideTimer.Start();

            // ------- animation & clock -------
            _animTimer = new DispatcherTimer();
            _animTimer.Interval = TimeSpan.FromMilliseconds(15);
            _animTimer.Tick += delegate { OnAnimTick(); };

            _clockTimer = new DispatcherTimer();
            _clockTimer.Interval = TimeSpan.FromMilliseconds(250);
            _clockTimer.Tick += delegate { RefreshClock(); };
            _clockTimer.Start();

            _toastTimer = new DispatcherTimer();
            _toastTimer.Tick += delegate { _toastTimer.Stop(); HideToast(true); };
            _toastNextTimer = new DispatcherTimer();
            _toastNextTimer.Interval = TimeSpan.FromMilliseconds(280);
            _toastNextTimer.Tick += delegate { _toastNextTimer.Stop(); ShowNextToast(); };

            Diag.Log("island: before show");
            _win.Show();
            Diag.Log("island: after show, clock");
            try
            {
                Point wp = _win.PointToScreen(new Point(0, 0));
                Point pp = _panel.PointToScreen(new Point(0, 0));
                Diag.Log("geom sw=" + sw + " sh=" + sh + " expW=" + _expW + " winW=" + _winW + " left=" + _win.Left + " top=" + _win.Top + " actualW=" + _win.ActualWidth + " winOrigin=" + wp.X + "," + wp.Y + " panelOrigin=" + pp.X + "," + pp.Y + " panelW=" + _panel.ActualWidth + " panelH=" + _panel.ActualHeight);
            }
            catch (Exception ex) { Diag.Log("geom err " + ex.Message); }
            RefreshClock();
            Diag.Log("island: after clock, tabs");
            RefreshTabs();
            Diag.Log("island: after tabs");
            App.Reminders.Due += OnReminderDue;
            ThemeManager.Changed += delegate { RefreshPin(); };
            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(delegate
            {
                try
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder("tabs:");
                    foreach (KeyValuePair<string, Clickable> kv in _tabButtons)
                    {
                        Point p = kv.Value.PointToScreen(new Point(kv.Value.ActualWidth / 2, kv.Value.ActualHeight / 2));
                        sb.Append(" ").Append(kv.Key).Append("=").Append((int)p.X).Append(",").Append((int)p.Y);
                    }
                    Diag.Log(sb.ToString());
                }
                catch { }
            }), DispatcherPriority.Loaded);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0312 && wParam.ToInt32() == 1) // WM_HOTKEY
            {
                handled = true;
                if (_target > 0.5 && _pinned) Collapse(true);
                else Expand(true);
            }
            return IntPtr.Zero;
        }

        // ---------------- public API ----------------
        public bool IsExpanded { get { return _target > 0.5; } }
        public bool IsPinned { get { return _pinned; } }

        private double CollapsedWidth()
        {
            double w = 232;
            if (!SettingsStore.Current.ShowDateInPill) w = 112;
            if (SettingsStore.Current.ShowSeconds) w += 40;
            return w;
        }

        private double CurrentCollapsedWidth()
        {
            return CollapsedWidth();
        }

        public void Expand(bool pin)
        {
            _hoverExpandTimer.Stop();
            if (pin) { _pinned = true; RefreshPin(); }
            _target = 1;
            _animTimer.Start();
        }

        public void Collapse(bool unpin)
        {
            _hoverCollapseTimer.Stop();
            if (unpin) { _pinned = false; RefreshPin(); }
            _target = 0;
            _toastForcedOpen = false;
            _animTimer.Start();
        }

        public void CloseAfterAction()
        {
            Collapse(true);
        }

        public void OpenSettings()
        {
            Expand(true);
            SelectTab("settings");
        }

        public void ToggleVisible()
        {
            if (_target > 0.5) Collapse(true);
            else Expand(true);
        }

        private void TogglePin()
        {
            if (_target < 0.5) { Expand(true); return; }
            if (_pinned) { Collapse(true); return; } // pinned -> close immediately
            _pinned = true;
            RefreshPin();
        }

        private void CheckOutsideClick()
        {
            bool lmb = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0;
            bool rmb = (Native.GetAsyncKeyState(0x02) & 0x8000) != 0;
            bool downEdge = (lmb && !_prevLmb) || (rmb && !_prevRmb);
            _prevLmb = lmb; _prevRmb = rmb;
            if (!downEdge || _target < 0.5 || _dragging || _hwnd == IntPtr.Zero) return;
            try
            {
                Native.POINT pt;
                if (!Native.GetCursorPos(out pt)) return;
                IntPtr under = Native.WindowFromPoint(pt);
                if (under != IntPtr.Zero)
                {
                    IntPtr root = Native.GetAncestor(under, Native.GA_ROOT);
                    if (root == IntPtr.Zero) root = under;
                    if (root != _hwnd)
                    {
                        uint pid;
                        Native.GetWindowThreadProcessId(root, out pid);
                        if ((int)pid == _myPid)
                        {
                            // Own windows: the dock counts as "outside", dialogs/menus/tooltips do not.
                            if (App.Dock != null && App.Dock.Handle == root) Collapse(true);
                            return;
                        }
                        Collapse(true);
                        return;
                    }
                }
                // Click landed on our transparent top-level window: collapse unless it is inside the visible panel.
                Point local = _panel.PointFromScreen(new Point(pt.X, pt.Y));
                bool inside = local.X >= 0 && local.Y >= 0 && local.X <= _panel.ActualWidth && local.Y <= _panel.ActualHeight;
                if (!inside) Collapse(true);
            }
            catch { }
        }

        private void RefreshPin()
        {
            if (_pinIcon == null) return;
            bool pinned = _pinned;
            _pinIcon.Text = pinned ? "\uE840" : "\uE718";
            _pinIcon.Foreground = pinned ? ThemeManager.Accent : ThemeManager.SubText;
            _pinBtn.ToolTip = pinned ? "Свернуть и открепить" : "Закрепить остров";
        }

        public void ApplySettings()
        {
            RefreshClock();
            if (_target < 0.5 && _animTimer.IsEnabled == false)
            {
                _panel.Width = CollapsedWidth();
            }
        }

        public void RefreshClock()
        {
            DateTime now = DateTime.Now;
            string tf = SettingsStore.Current.Clock24 ? "HH:mm" : "h:mm tt";
            if (SettingsStore.Current.ShowSeconds) tf += ":ss";
            string time = now.ToString(tf, SettingsStore.Current.Clock24 ? CultureInfo.GetCultureInfo("ru-RU") : CultureInfo.InvariantCulture);
            if (_pillTime.Text != time)
            {
                _pillTime.Text = time;
                _pillDate.Text = TimeParser.FormatDayShort(now) + ", " + TimeParser.FormatDateShort(now);
            }
            _pillDate.Visibility = SettingsStore.Current.ShowDateInPill ? Visibility.Visible : Visibility.Collapsed;
            _pillDot.Visibility = (Media != null && Media.State.Playing) ? Visibility.Visible : Visibility.Collapsed;
        }

        public void UpdatePlayingIndicator(bool playing)
        {
            if (_pillDot != null) _pillDot.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnAnimTick()
        {
            double diff = _target - _t;
            if (Math.Abs(diff) < 0.004) { _t = _target; _animTimer.Stop(); }
            else _t += diff * 0.23;

            double e = 1 - Math.Pow(1 - _t, 3);
            double cw = CollapsedWidth();
            _panel.Width = cw + (_expW - cw) * e;
            _panel.Height = PillH + (_expH - PillH) * e;
            double r = 18 + (28 - 18) * e;
            _panel.CornerRadius = new CornerRadius(0, 0, r, r);
            _closedView.Opacity = Math.Max(0, 1 - _t * 2.8);
            _expandedView.Opacity = Math.Max(0, Math.Min(1, (_t - 0.25) / 0.75));
            _closedView.IsHitTestVisible = _t < 0.22;
            _expandedView.IsHitTestVisible = _t > 0.6;
            if (_t <= 0.001) { _toast.Visibility = Visibility.Collapsed; }
            if (_t >= 0.999 && _target < 0.5 && _toastCurrent != null) HideToast(false);
        }

        // ---------------- tabs ----------------
        public void RefreshTabs()
        {
            List<SectionDef> enabled = new List<SectionDef>();
            foreach (SectionDef d in Sections.Defs)
            {
                if (d.IsSettings || SettingsStore.IsSectionEnabled(d.Id)) enabled.Add(d);
            }
            _visibleDefs = enabled;
            _tabBar.Children.Clear();
            _tabButtons.Clear(); _tabIcons.Clear(); _tabDots.Clear();

            foreach (SectionDef d in enabled)
            {
                SectionDef def = d;
                Clickable btn = new Clickable();
                btn.Width = 38; btn.Height = 38;
                btn.CornerRadius = new CornerRadius(12);
                btn.Margin = new Thickness(2, 0, 2, 0);
                btn.ToolTip = def.Title;
                Grid g = new Grid();
                TextBlock icon = Ui.Icon(def.Glyph, 17, ThemeManager.SubText);
                icon.VerticalAlignment = VerticalAlignment.Center;
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                icon.Margin = new Thickness(0, -2, 0, 0);
                g.Children.Add(icon);
                Ellipse dot = new Ellipse();
                dot.Width = 4; dot.Height = 4;
                dot.Fill = ThemeManager.Accent;
                dot.HorizontalAlignment = HorizontalAlignment.Center;
                dot.VerticalAlignment = VerticalAlignment.Bottom;
                dot.Margin = new Thickness(0, 0, 0, 3);
                dot.Visibility = Visibility.Collapsed;
                g.Children.Add(dot);
                btn.Child = g;
                btn.Clicked += delegate { SelectTab(def.Id); };
                _tabBar.Children.Add(btn);
                _tabButtons[def.Id] = btn;
                _tabIcons[def.Id] = icon;
                _tabDots[def.Id] = dot;
                if (def.IsSettings)
                {
                    Border sep = new Border();
                    sep.Width = 1; sep.Height = 18; sep.Background = ThemeManager.Divider;
                    sep.Margin = new Thickness(8, 0, 8, 0);
                    sep.VerticalAlignment = VerticalAlignment.Center;
                    // placed before settings: move via re-insert
                    _tabBar.Children.Remove(sep);
                    _tabBar.Children.Insert(_tabBar.Children.Count - 1, sep);
                }
            }

            bool stillVisible = false;
            foreach (SectionDef d in enabled) if (d.Id == _currentId) { stillVisible = true; break; }
            if (!stillVisible)
            {
                string first = enabled.Count > 0 ? enabled[0].Id : "settings";
                SelectTab(first);
            }
            else UpdateTabVisuals();
        }

        public void SelectTab(string id)
        {
            SectionDef def = Sections.Find(id);
            if (def == null) return;
            if (!(def.IsSettings || SettingsStore.IsSectionEnabled(id))) return;
            if (_currentId == id && _currentTab != null) return;
            if (_currentTab != null) { try { _currentTab.OnDeactivated(); } catch { } }
            ITab tab;
            if (!_tabs.TryGetValue(id, out tab))
            {
                Diag.Log("selecttab: create " + id);
                try { tab = def.Factory(this); }
                catch (Exception ex)
                {
                    StackPanel err = Ui.Col();
                    err.Margin = new Thickness(20);
                    err.Children.Add(Ui.T("Не удалось открыть раздел «" + def.Title + "»", 16, ThemeManager.Text, FontWeights.SemiBold));
                    err.Children.Add(Ui.T(ex.Message, 12, ThemeManager.Text, null, true));
                    TextBox tb = new TextBox(); tb.Text = ex.ToString(); tb.IsReadOnly = true; tb.Background = Brushes.Transparent; tb.Foreground = ThemeManager.SubText; tb.BorderThickness = new Thickness(0); tb.Margin = new Thickness(0, 10, 0, 0);
                    err.Children.Add(tb);
                    tab = new SimpleTab(err);
                }
                _tabs[id] = tab;
            }
            _currentId = id;
            _currentTab = tab;
            _contentHost.Child = tab.View;
            UpdateTabVisuals();
            Diag.Log("selecttab: activate " + id);
            try { tab.OnActivated(); } catch { }
            Diag.Log("selecttab: activated " + id);
        }

        private class SimpleTab : ITab
        {
            private FrameworkElement _v;
            public SimpleTab(FrameworkElement v) { _v = v; }
            public FrameworkElement View { get { return _v; } }
            public void OnActivated() { }
            public void OnDeactivated() { }
        }

        private void UpdateTabVisuals()
        {
            foreach (KeyValuePair<string, Clickable> kv in _tabButtons)
            {
                bool sel = kv.Key == _currentId;
                TextBlock icon = _tabIcons[kv.Key];
                Ellipse dot = _tabDots[kv.Key];
                icon.Foreground = sel ? ThemeManager.Accent : ThemeManager.SubText;
                dot.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
                kv.Value.NormalBg = sel ? ThemeManager.Hover : null;
                kv.Value.Refresh();
            }
        }

        // ---------------- drag & drop ----------------
        private void OnDragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            _dropLeaveTimer.Stop();
            if (!_dragging)
            {
                _dragging = true;
                _hoverCollapseTimer.Stop();
                if (SettingsStore.IsSectionEnabled("shelf")) SelectTab("shelf");
                if (_target < 0.5) Expand(false);
                _dropOverlay.Visibility = Visibility.Visible;
            }
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            _dropLeaveTimer.Stop();
            _dragging = false;
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            List<string> added = new List<string>();
            foreach (string f in files)
            {
                if (System.IO.File.Exists(f) || System.IO.Directory.Exists(f)) added.Add(f);
            }
            if (added.Count > 0)
            {
                Shelf.AddRange(added);
                if (SettingsStore.IsSectionEnabled("shelf")) SelectTab("shelf");
                ShowToast(added.Count == 1 ? "Файл добавлен на полку: " + System.IO.Path.GetFileName(added[0]) : "На полку добавлено файлов: " + added.Count, "\uE73A");
                if (_target < 0.5) Expand(false);
            }
            e.Handled = true;
        }

        // ---------------- toasts ----------------
        public void ShowToast(string text, string glyph)
        {
            ShowToast(text, glyph, null);
        }

        public void ShowToast(string text, string glyph, Action action, bool pinOpen = false)
        {
            ToastItem item = new ToastItem();
            item.Text = text; item.Glyph = glyph; item.Action = action;
            _toastQueue.Enqueue(item);
            if (_toastCurrent == null) ShowNextToast();
        }

        private void OnReminderDue(Reminder r)
        {
            ToastItem item = new ToastItem();
            item.Text = "Напоминание: " + r.Text + "  ·  " + TimeParser.FormatTime(r.Due);
            item.Glyph = "\uEA8F";
            item.Reminder = r;
            _toastQueue.Enqueue(item);
            if (_toastCurrent == null) ShowNextToast();
            try { if (App.Tray != null) App.Tray.ShowBalloonTip(4000, "Напоминание", r.Text, System.Windows.Forms.ToolTipIcon.Info); } catch { }
        }

        private void ShowNextToast()
        {
            if (_toastCurrent != null || _toastQueue.Count == 0) return;
            _toastCurrent = _toastQueue.Dequeue();
            ToastItem item = _toastCurrent;
            _toastGlyph.Text = item.Glyph ?? "\uE946";
            _toastText.Text = item.Text;
            _toastButtons.Children.Clear();
            if (item.Reminder != null)
            {
                Reminder r = item.Reminder;
                Clickable done = Ui.Button("Готово", delegate { App.Reminders.Done(r); HideToast(true); }, true, null, 11.5);
                done.Padding = new Thickness(10, 5, 10, 5);
                done.Margin = new Thickness(0, 0, 6, 0);
                _toastButtons.Children.Add(done);
                Clickable snooze = Ui.Button("+10 мин", delegate { App.Reminders.Snooze(r, 10); HideToast(true); }, false, null, 11.5);
                snooze.Padding = new Thickness(10, 5, 10, 5);
                _toastButtons.Children.Add(snooze);
                _toastTimer.Interval = TimeSpan.FromSeconds(22);
            }
            else
            {
                Clickable close = Ui.IconButton("\uE711", "Закрыть", delegate { HideToast(true); }, 28, 11, null, ThemeManager.SubText);
                _toastButtons.Children.Add(close);
                _toastTimer.Interval = TimeSpan.FromSeconds(5.5);
            }
            _toast.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
            if (_target < 0.5)
            {
                _toastForcedOpen = true;
                Expand(false);
            }
        }

        private void HideToast(bool showNext)
        {
            _toastTimer.Stop();
            _toast.Visibility = Visibility.Collapsed;
            _toastCurrent = null;
            if (_toastForcedOpen && !_pinned && !_panel.IsMouseOver)
            {
                _toastForcedOpen = false;
                Collapse(false);
            }
            if (showNext && _toastQueue.Count > 0) _toastNextTimer.Start();
            else if (!showNext) _toastQueue.Clear();
        }
    }
}
