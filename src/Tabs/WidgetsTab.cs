using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassPerch
{
    public class WidgetsTab : ITab
    {
        private IslandWindow _w;
        private Grid _root;
        private TextBlock _clockBig, _clockSec, _clockDate;
        private TextBlock _timerDisplay, _timerStatus;
        private ColumnDefinition _timerCol0, _timerCol1;
        private DispatcherTimer _tick;
        private bool _active;

        private double _remainingMs = 5 * 60 * 1000;
        private double _totalMs = 5 * 60 * 1000;
        private bool _running;
        private DateTime _endAt;
        private DateTime _lastFired = DateTime.MinValue;

        private StackPanel _sysPanel;
        private long _prevIdle, _prevKernel, _prevUser;
        private bool _hasCpuPrev;
        private double _cpuPercent;
        private int _sysCounter = 0;

        public WidgetsTab(IslandWindow w)
        {
            _w = w;
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Ui.T("Виджеты", 18, ThemeManager.Text, FontWeights.SemiBold));
            _clockSec = Ui.T("", 12, ThemeManager.Faint);
            _clockSec.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_clockSec, 1);
            header.Children.Add(_clockSec);
            _root.Children.Add(header);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(body, 2);
            _root.Children.Add(body);

            // ---- left column ----
            Grid left = new Grid();
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.35, GridUnitType.Star) });
            body.Children.Add(left);

            // clock card
            StackPanel clockPanel = Ui.Col();
            clockPanel.VerticalAlignment = VerticalAlignment.Center;
            clockPanel.HorizontalAlignment = HorizontalAlignment.Center;
            StackPanel bigRow = new StackPanel(); bigRow.Orientation = Orientation.Horizontal; bigRow.HorizontalAlignment = HorizontalAlignment.Center;
            _clockBig = Ui.T("--:--", 50, ThemeManager.Text, FontWeights.Bold);
            bigRow.Children.Add(_clockBig);
            clockPanel.Children.Add(bigRow);
            _clockDate = Ui.T("", 13, ThemeManager.SubText);
            _clockDate.HorizontalAlignment = HorizontalAlignment.Center;
            _clockDate.Margin = new Thickness(0, 2, 0, 0);
            clockPanel.Children.Add(_clockDate);
            Border clockCard = Ui.Card(clockPanel, new Thickness(16), 16);
            left.Children.Add(clockCard);

            // timer card
            StackPanel timerPanel = Ui.Col();
            StackPanel tHead = new StackPanel(); tHead.Orientation = Orientation.Horizontal;
            tHead.Children.Add(Ui.T("Таймер", 14, ThemeManager.Text, FontWeights.SemiBold));
            _timerStatus = Ui.T("", 11.5, ThemeManager.Faint);
            _timerStatus.Margin = new Thickness(10, 0, 0, 0);
            tHead.Children.Add(_timerStatus);
            timerPanel.Children.Add(tHead);

            StackPanel tDisplayRow = new StackPanel(); tDisplayRow.Orientation = Orientation.Horizontal; tDisplayRow.Margin = new Thickness(0, 6, 0, 8);
            _timerDisplay = Ui.T("05:00", 34, ThemeManager.Text, FontWeights.Bold);
            tDisplayRow.Children.Add(_timerDisplay);
            timerPanel.Children.Add(tDisplayRow);

            Grid track = new Grid();
            track.Height = 6;
            _timerCol0 = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            _timerCol1 = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
            track.ColumnDefinitions.Add(_timerCol0);
            track.ColumnDefinitions.Add(_timerCol1);
            Border trackBg = new Border(); trackBg.CornerRadius = new CornerRadius(3); trackBg.Background = ThemeManager.Divider;
            Grid.SetColumnSpan(trackBg, 2);
            track.Children.Add(trackBg);
            Border fill = new Border(); fill.CornerRadius = new CornerRadius(3); fill.Background = ThemeManager.Accent; fill.HorizontalAlignment = HorizontalAlignment.Stretch;
            track.Children.Add(fill);
            timerPanel.Children.Add(track);

            StackPanel tBtns = new StackPanel(); tBtns.Orientation = Orientation.Horizontal; tBtns.Margin = new Thickness(0, 12, 0, 0);
            Clickable startBtn = Ui.Button("Старт", delegate { ToggleTimer(); }, true, "\uE768", 13);
            startBtn.Margin = new Thickness(0, 0, 6, 0);
            startBtn.Clicked += delegate { };
            _startBtn = startBtn;
            tBtns.Children.Add(startBtn);
            tBtns.Children.Add(Ui.Button("Сброс", delegate { ResetTimer(); }, false, "\uE72C", 13));
            Clickable plusBtn = Ui.Button("+1 мин", delegate { AddMinute(1); }, false, "\uE710", 13);
            plusBtn.Margin = new Thickness(6, 0, 0, 0);
            tBtns.Children.Add(plusBtn);
            timerPanel.Children.Add(tBtns);

            StackPanel presets = new StackPanel(); presets.Orientation = Orientation.Horizontal; presets.Margin = new Thickness(0, 10, 0, 0);
            foreach (int minutes in new int[] { 1, 5, 10, 25 })
            {
                int m = minutes;
                Clickable chip = Ui.Button(m + " мин", delegate { SetPreset(m); }, false, null, 11.5);
                chip.Padding = new Thickness(10, 5, 10, 5);
                chip.Margin = new Thickness(0, 0, 6, 0);
                presets.Children.Add(chip);
            }
            timerPanel.Children.Add(presets);
            Border timerCard = Ui.Card(timerPanel, new Thickness(16), 16);
            Grid.SetRow(timerCard, 2);
            left.Children.Add(timerCard);

            // ---- right column: system ----
            _sysPanel = new StackPanel();
            ScrollViewer sysScroll = Ui.Scroll(_sysPanel);
            Border sysCard = Ui.Card(sysScroll, new Thickness(16), 16);
            Grid.SetColumn(sysCard, 2);
            body.Children.Add(sysCard);

            _tick = new DispatcherTimer();
            _tick.Interval = TimeSpan.FromMilliseconds(250);
            _tick.Tick += delegate { OnTick(); };
            _tick.Start();

            UpdateClock();
            UpdateTimerUi();
            RebuildSystem();
        }

        private Clickable _startBtn;

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { _active = true; _hasCpuPrev = false; UpdateClock(); UpdateTimerUi(); RebuildSystem(); }
        public void OnDeactivated() { _active = false; }

        private void OnTick()
        {
            UpdateClock();
            if (_running)
            {
                double rem = (_endAt - DateTime.Now).TotalMilliseconds;
                if (rem <= 0)
                {
                    _remainingMs = 0; _running = false;
                    UpdateTimerUi();
                    if ((DateTime.Now - _lastFired).TotalSeconds > 2)
                    {
                        _lastFired = DateTime.Now;
                        SystemSounds.Exclamation.Play();
                        _w.ShowToast("Таймер завершён", "\uE916");
                    }
                }
                else
                {
                    _remainingMs = rem;
                    UpdateTimerUi();
                }
            }
            _sysCounter++;
            if (_active && _sysCounter % 4 == 0) RebuildSystem();
        }

        private void UpdateClock()
        {
            DateTime now = DateTime.Now;
            _clockBig.Text = string.Format("{0:00}:{1:00}", now.Hour, now.Minute);
            _clockSec.Text = string.Format("{0:00} сек", now.Second);
            _clockDate.Text = Capitalize(TimeParser.FormatDayFull(now)) + ", " + TimeParser.FormatDateLong(now) + " " + now.Year + " г.";
        }

        private static string Capitalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        private void ToggleTimer()
        {
            if (_running)
            {
                _remainingMs = Math.Max(0, (_endAt - DateTime.Now).TotalMilliseconds);
                _running = false;
            }
            else
            {
                if (_remainingMs <= 0) { _remainingMs = 5 * 60 * 1000; _totalMs = _remainingMs; }
                _endAt = DateTime.Now.AddMilliseconds(_remainingMs);
                _running = true;
            }
            UpdateTimerUi();
        }

        private void ResetTimer()
        {
            _running = false;
            _remainingMs = _totalMs;
            UpdateTimerUi();
        }

        private void SetPreset(int minutes)
        {
            _running = false;
            _totalMs = minutes * 60 * 1000.0;
            _remainingMs = _totalMs;
            UpdateTimerUi();
        }

        private void AddMinute(int minutes)
        {
            _totalMs += minutes * 60000.0;
            if (_running) _endAt = _endAt.AddMinutes(minutes);
            else _remainingMs += minutes * 60000.0;
            UpdateTimerUi();
        }

        private void UpdateTimerUi()
        {
            long totalSec = (long)Math.Ceiling(Math.Max(0, _remainingMs) / 1000.0);
            long h = totalSec / 3600, m = (totalSec % 3600) / 60, s = totalSec % 60;
            _timerDisplay.Text = h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, s) : string.Format("{0:00}:{1:00}", m, s);
            _timerStatus.Text = _running ? "идёт отсчёт" : (_remainingMs <= 0 ? "время вышло" : "пауза");
            double frac = _totalMs > 0 ? Math.Max(0, Math.Min(1, _remainingMs / _totalMs)) : 0;
            _timerCol0.Width = new GridLength(Math.Max(0.0001, frac), GridUnitType.Star);
            _timerCol1.Width = new GridLength(Math.Max(0.0001, 1 - frac), GridUnitType.Star);
            if (_startBtn != null && _startBtn.Child is StackPanel)
            {
                StackPanel sp = (StackPanel)_startBtn.Child;
                if (sp.Children.Count > 0 && sp.Children[0] is TextBlock) ((TextBlock)sp.Children[0]).Text = _running ? "\uE769" : "\uE768";
                if (sp.Children.Count > 1 && sp.Children[1] is TextBlock) ((TextBlock)sp.Children[1]).Text = _running ? "Пауза" : "Старт";
            }
        }

        private static Grid Bar(double frac)
        {
            if (double.IsNaN(frac) || frac < 0) frac = 0; if (frac > 1) frac = 1;
            Grid g = new Grid();
            g.Height = 6;
            ColumnDefinition c0 = new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, frac), GridUnitType.Star) };
            ColumnDefinition c1 = new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - frac), GridUnitType.Star) };
            g.ColumnDefinitions.Add(c0); g.ColumnDefinitions.Add(c1);
            Border bg = new Border(); bg.CornerRadius = new CornerRadius(3); bg.Background = ThemeManager.Divider;
            Grid.SetColumnSpan(bg, 2);
            g.Children.Add(bg);
            Border fill = new Border(); fill.CornerRadius = new CornerRadius(3); fill.Background = ThemeManager.Accent;
            fill.HorizontalAlignment = HorizontalAlignment.Stretch;
            g.Children.Add(fill);
            return g;
        }

        private static void AddStat(StackPanel parent, string label, string value, double frac)
        {
            Grid head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(Ui.T(label, 13, ThemeManager.SubText));
            TextBlock v = Ui.T(value, 13, ThemeManager.Text, FontWeights.SemiBold);
            Grid.SetColumn(v, 1);
            head.Children.Add(v);
            parent.Children.Add(head);
            Grid bar = Bar(frac);
            bar.Margin = new Thickness(0, 6, 0, 0);
            parent.Children.Add(bar);
        }

        private static string FormatBytes(long bytes)
        {
            double gb = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gb >= 1000) return (gb / 1024.0).ToString("0.00") + " ТБ";
            return gb.ToString("0.0") + " ГБ";
        }

        private void RebuildSystem()
        {
            _sysPanel.Children.Clear();
            StackPanel head = new StackPanel(); head.Orientation = Orientation.Horizontal; head.Margin = new Thickness(0, 0, 0, 10);
            head.Children.Add(Ui.Icon("\uE9D9", 14, ThemeManager.SubText));
            TextBlock ht = Ui.T("Система", 14, ThemeManager.Text, FontWeights.SemiBold);
            ht.Margin = new Thickness(8, 0, 0, 0);
            head.Children.Add(ht);
            _sysPanel.Children.Add(head);

            // memory
            Native.MEMORYSTATUSEX mem = new Native.MEMORYSTATUSEX();
            mem.dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX));
            if (Native.GlobalMemoryStatusEx(ref mem))
            {
                double used = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024 * 1024);
                double total = mem.ullTotalPhys / (1024.0 * 1024 * 1024);
                AddStat(_sysPanel, "Оперативная память", used.ToString("0.0") + " / " + total.ToString("0.0") + " ГБ", total > 0 ? used / total : 0);
            }

            // CPU
            long idle, kernel, user;
            if (Native.GetSystemTimes(out idle, out kernel, out user))
            {
                if (_hasCpuPrev)
                {
                    long dIdle = idle - _prevIdle, dTotal = (kernel - _prevKernel) + (user - _prevUser);
                    if (dTotal > 0) _cpuPercent = Math.Max(0, Math.Min(100, (1.0 - (double)dIdle / dTotal) * 100.0));
                }
                _prevIdle = idle; _prevKernel = kernel; _prevUser = user; _hasCpuPrev = true;
                StackPanel cpuWrap = Ui.Col();
                AddStat(cpuWrap, "Процессор", ((int)Math.Round(_cpuPercent)) + " %", _cpuPercent / 100.0);
                cpuWrap.Margin = new Thickness(0, 12, 0, 0);
                _sysPanel.Children.Add(cpuWrap);
            }

            // battery
            Native.SYSTEM_POWER_STATUS sps;
            if (Native.GetSystemPowerStatus(out sps) && sps.BatteryLifePercent != 255 && (sps.BatteryFlag & 128) == 0)
            {
                double pct = sps.BatteryLifePercent;
                string state = sps.ACLineStatus == 1 ? "зарядка" : "от батареи";
                StackPanel batWrap = Ui.Col();
                AddStat(batWrap, "Батарея", ((int)pct) + "% · " + state, pct / 100.0);
                batWrap.Margin = new Thickness(0, 12, 0, 0);
                _sysPanel.Children.Add(batWrap);
            }

            // drives
            Border hr = Ui.Hr();
            hr.Margin = new Thickness(0, 14, 0, 10);
            _sysPanel.Children.Add(hr);
            StackPanel dhead = new StackPanel(); dhead.Orientation = Orientation.Horizontal; dhead.Margin = new Thickness(0, 0, 0, 8);
            dhead.Children.Add(Ui.Icon("\uEDA2", 14, ThemeManager.SubText));
            TextBlock dht = Ui.T("Диски", 14, ThemeManager.Text, FontWeights.SemiBold);
            dht.Margin = new Thickness(8, 0, 0, 0);
            dhead.Children.Add(dht);
            _sysPanel.Children.Add(dhead);

            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    long total = d.TotalSize, free = d.TotalFreeSpace, used = total - free;
                    string label = string.IsNullOrEmpty(d.VolumeLabel) ? "Локальный диск" : d.VolumeLabel;
                    StackPanel dw = Ui.Col();
                    dw.Margin = new Thickness(0, 3, 0, 10);
                    Grid dh = new Grid();
                    dh.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    dh.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    TextBlock dn = Ui.T(d.Name.TrimEnd('\\') + " · " + label, 13, ThemeManager.SubText);
                    dn.TextTrimming = TextTrimming.CharacterEllipsis;
                    dh.Children.Add(dn);
                    TextBlock dv = Ui.T(FormatBytes(free) + " свободно из " + FormatBytes(total), 11.5, ThemeManager.Faint);
                    Grid.SetColumn(dv, 1);
                    dh.Children.Add(dv);
                    dw.Children.Add(dh);
                    Grid bar = Bar(total > 0 ? (double)used / total : 0);
                    bar.Margin = new Thickness(0, 6, 0, 0);
                    dw.Children.Add(bar);
                    _sysPanel.Children.Add(dw);
                }
            }
            catch { }
        }
    }
}
