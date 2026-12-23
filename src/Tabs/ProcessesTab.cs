using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassPerch
{
    public class ProcessesTab : ITab
    {
        private class Sample { public DateTime Time; public long CpuTicks; }
        private IslandWindow _w;
        private Grid _root;
        private StackPanel _list;
        private TextBlock _summary;
        private DispatcherTimer _timer;
        private bool _active;
        private Dictionary<int, Sample> _prev = new Dictionary<int, Sample>();
        private int _myPid = Process.GetCurrentProcess().Id;

        public ProcessesTab(IslandWindow w)
        {
            _w = w;
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel hs = new StackPanel(); hs.Orientation = Orientation.Horizontal;
            hs.Children.Add(Ui.T("Диспетчер задач", 18, ThemeManager.Text, FontWeights.SemiBold));
            _summary = Ui.T("", 12, ThemeManager.Faint);
            _summary.Margin = new Thickness(12, 0, 0, 0);
            hs.Children.Add(_summary);
            header.Children.Add(hs);
            Clickable refresh = Ui.Button("Обновить", delegate { _hasPrev = true; Refresh(); }, false, "\uE72C", 12);
            refresh.Padding = new Thickness(10, 6, 10, 6);
            Grid.SetColumn(refresh, 1);
            header.Children.Add(refresh);
            _root.Children.Add(header);

            Grid colHead = new Grid();
            colHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            colHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            colHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            colHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            TextBlock c1 = Ui.T("Процесс", 11, ThemeManager.Faint, FontWeights.SemiBold);
            c1.Margin = new Thickness(12, 0, 0, 0);
            colHead.Children.Add(c1);
            TextBlock c2 = Ui.T("Память", 11, ThemeManager.Faint, FontWeights.SemiBold); c2.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(c2, 1); colHead.Children.Add(c2);
            TextBlock c3 = Ui.T("ЦП", 11, ThemeManager.Faint, FontWeights.SemiBold); c3.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(c3, 2); colHead.Children.Add(c3);
            Grid.SetRow(colHead, 2);
            _root.Children.Add(colHead);

            _list = new StackPanel();
            ScrollViewer sv = Ui.Scroll(_list);
            Border card = Ui.Card(sv, new Thickness(8), 16);
            Grid.SetRow(card, 4);
            _root.Children.Add(card);

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(2);
            _timer.Tick += delegate { if (_active) Refresh(); };
            _timer.Start();
            Refresh();
        }

        private bool _hasPrev = false;

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { _active = true; _hasPrev = false; Refresh(); }
        public void OnDeactivated() { _active = false; }

        private void Refresh()
        {
            DateTime now = DateTime.UtcNow;
            int cores = Environment.ProcessorCount;
            List<ProcInfo> procs = new List<ProcInfo>();
            Dictionary<int, Sample> next = new Dictionary<int, Sample>();
            Process[] all = Process.GetProcesses();
            foreach (Process p in all)
            {
                int pid = -1; string name = ""; long ws = 0; long cpuTicks = 0;
                try
                {
                    pid = p.Id;
                    if (pid == _myPid) continue;
                    name = p.ProcessName;
                    ws = p.WorkingSet64;
                    try { cpuTicks = p.TotalProcessorTime.Ticks; } catch { }
                    string exe = "";
                    try { exe = p.MainModule.FileName; } catch { }
                    ProcInfo pi = new ProcInfo();
                    pi.Pid = pid; pi.Name = name; pi.Memory = ws; pi.Exe = exe;
                    double cpu = 0;
                    Sample prev;
                    if (_prev.TryGetValue(pid, out prev) && _hasPrev)
                    {
                        double dt = (now - prev.Time).TotalSeconds;
                        if (dt > 0.05)
                        {
                            double dCpu = (cpuTicks - prev.CpuTicks) / 10000000.0;
                            cpu = dCpu / (dt * cores) * 100.0;
                            if (cpu < 0 || double.IsNaN(cpu) || double.IsInfinity(cpu)) cpu = 0;
                            if (cpu > 100) cpu = 100;
                        }
                    }
                    pi.Cpu = cpu;
                    Sample s = new Sample(); s.Time = now; s.CpuTicks = cpuTicks;
                    next[pid] = s;
                    procs.Add(pi);
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            _prev = next;
            _hasPrev = true;
            procs.Sort(delegate(ProcInfo a, ProcInfo b) { return b.Memory.CompareTo(a.Memory); });

            double totalRam = 0;
            Native.MEMORYSTATUSEX mem = new Native.MEMORYSTATUSEX();
            mem.dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX));
            if (Native.GlobalMemoryStatusEx(ref mem)) totalRam = mem.ullTotalPhys / (1024.0 * 1024 * 1024);
            _summary.Text = "топ по памяти" + (totalRam > 0 ? " · всего " + totalRam.ToString("0.0") + " ГБ" : "");

            _list.Children.Clear();
            int count = 0;
            foreach (ProcInfo p in procs)
            {
                if (count >= 40) break;
                _list.Children.Add(BuildRow(p));
                count++;
            }
        }

        private class ProcInfo { public int Pid; public string Name; public long Memory; public double Cpu; public string Exe; }

        private static string FormatMem(long bytes)
        {
            double mb = bytes / (1024.0 * 1024.0);
            if (mb >= 1024) return (mb / 1024.0).ToString("0.00") + " ГБ";
            return ((int)Math.Round(mb)) + " МБ";
        }

        private Border BuildRow(ProcInfo p)
        {
            Border row = new Border();
            row.CornerRadius = new CornerRadius(10);
            row.Padding = new Thickness(8, 6, 6, 6);
            row.Margin = new Thickness(0, 1, 4, 1);
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });

            ImageSource img = !string.IsNullOrEmpty(p.Exe) ? IconHelper.Get(p.Exe) : null;
            if (img != null)
            {
                Image im = new Image(); im.Source = img; im.Width = 18; im.Height = 18; im.Margin = new Thickness(0, 0, 9, 0);
                RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                im.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(im);
            }
            else
            {
                TextBlock gi = Ui.Icon("\uE9D9", 13, ThemeManager.Faint);
                gi.Margin = new Thickness(0, 0, 9, 0);
                g.Children.Add(gi);
            }

            StackPanel texts = new StackPanel(); texts.Orientation = Orientation.Horizontal; texts.VerticalAlignment = VerticalAlignment.Center;
            TextBlock name = Ui.T(p.Name, 13, ThemeManager.Text, FontWeights.Medium);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.MaxWidth = 210;
            texts.Children.Add(name);
            TextBlock pid = Ui.T("  " + p.Pid, 11, ThemeManager.Faint);
            texts.Children.Add(pid);
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            TextBlock mem = Ui.T(FormatMem(p.Memory), 12, ThemeManager.SubText, FontWeights.SemiBold);
            mem.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(mem, 2);
            g.Children.Add(mem);

            TextBlock cpu = Ui.T(p.Cpu >= 0.5 ? p.Cpu.ToString("0.0") + "%" : "0%", 12, p.Cpu > 25 ? ThemeManager.Accent : ThemeManager.Faint, FontWeights.SemiBold);
            cpu.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(cpu, 3);
            g.Children.Add(cpu);

            int pidToKill = p.Pid; string nameToKill = p.Name;
            Clickable kill = new Clickable();
            kill.Width = 28; kill.Height = 28; kill.CornerRadius = new CornerRadius(8);
            kill.HoverOpacity = 1; kill.HoverBg = ThemeManager.Danger;
            kill.Child = Ui.Icon("\uE711", 11, ThemeManager.SubText);
            kill.HorizontalAlignment = HorizontalAlignment.Right; kill.VerticalAlignment = VerticalAlignment.Center;
            kill.ToolTip = "Завершить процесс";
            kill.Clicked += delegate { EndProcess(pidToKill, nameToKill); };
            Grid.SetColumn(kill, 4);
            g.Children.Add(kill);

            row.Child = g;
            return row;
        }

        private void EndProcess(int pid, string name)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid)) { p.Kill(); }
                _w.ShowToast("Процесс завершён: " + name, "\uE73A");
            }
            catch (Exception ex)
            {
                _w.ShowToast("Не удалось завершить «" + name + "»: " + ex.Message, "\uE7BA");
            }
            DispatcherTimer t = new DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(350);
            t.Tick += delegate { t.Stop(); if (_active) Refresh(); };
            t.Start();
        }
    }
}
