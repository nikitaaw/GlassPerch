using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassPerch
{
    public class ScreenTimeTab : ITab
    {
        private IslandWindow _w;
        private ScreenTimeService _svc;
        private Grid _root;
        private StackPanel _todayList;
        private StackPanel _weekChart;
        private TextBlock _todayTotal, _weekTotal;
        private DispatcherTimer _timer;
        private bool _active;

        public ScreenTimeTab(IslandWindow w, ScreenTimeService svc)
        {
            _w = w; _svc = svc;
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Ui.T("Экранное время", 18, ThemeManager.Text, FontWeights.SemiBold));
            Clickable clear = Ui.Button("Очистить", delegate { _svc.Clear(); Refresh(); }, false, "\uE74D", 12);
            clear.Padding = new Thickness(10, 6, 10, 6);
            Grid.SetColumn(clear, 1);
            header.Children.Add(clear);
            _root.Children.Add(header);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
            Grid.SetRow(body, 2);
            _root.Children.Add(body);

            // today card
            Grid today = new Grid();
            today.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            today.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            StackPanel th = new StackPanel(); th.Orientation = Orientation.Horizontal; th.Margin = new Thickness(0, 0, 0, 8);
            th.Children.Add(Ui.T("Сегодня", 14, ThemeManager.Text, FontWeights.SemiBold));
            _todayTotal = Ui.T("", 12, ThemeManager.Faint);
            _todayTotal.Margin = new Thickness(10, 0, 0, 0);
            th.Children.Add(_todayTotal);
            today.Children.Add(th);
            _todayList = new StackPanel();
            ScrollViewer tsv = Ui.Scroll(_todayList);
            Grid.SetRow(tsv, 1);
            today.Children.Add(tsv);
            Border tcard = Ui.Card(today, new Thickness(16), 16);
            body.Children.Add(tcard);

            // week card
            Grid week = new Grid();
            week.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            week.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            week.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            StackPanel wh = new StackPanel(); wh.Orientation = Orientation.Horizontal; wh.Margin = new Thickness(0, 0, 0, 10);
            wh.Children.Add(Ui.T("Последние 7 дней", 14, ThemeManager.Text, FontWeights.SemiBold));
            week.Children.Add(wh);
            _weekChart = new StackPanel();
            Grid.SetRow(_weekChart, 1);
            week.Children.Add(_weekChart);
            _weekTotal = Ui.T("", 12, ThemeManager.SubText);
            _weekTotal.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(_weekTotal, 2);
            week.Children.Add(_weekTotal);
            Border wcard = Ui.Card(week, new Thickness(16), 16);
            Grid.SetColumn(wcard, 2);
            body.Children.Add(wcard);

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(4);
            _timer.Tick += delegate { if (_active) Refresh(); };
            _timer.Start();
            Refresh();
        }

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { _active = true; Refresh(); }
        public void OnDeactivated() { _active = false; }

        private static string FormatDur(int seconds)
        {
            if (seconds < 60) return "<1 мин";
            int mins = seconds / 60;
            int h = mins / 60, m = mins % 60;
            if (h > 0) return h + " ч" + (m > 0 ? " " + m + " мин" : "");
            return m + " мин";
        }

        private static string Capitalize(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1); }

        private void Refresh()
        {
            Dictionary<string, int> today = _svc.Today();
            List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>(today);
            list.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
            int total = 0; foreach (KeyValuePair<string, int> kv in list) total += kv.Value;
            _todayTotal.Text = list.Count > 0 ? "всего " + FormatDur(total) : "";

            _todayList.Children.Clear();
            if (list.Count == 0)
            {
                StackPanel hint = Ui.Col();
                hint.HorizontalAlignment = HorizontalAlignment.Center;
                hint.Margin = new Thickness(0, 70, 0, 0);
                TextBlock ic = Ui.Icon("\uE823", 34, ThemeManager.Accent); ic.HorizontalAlignment = HorizontalAlignment.Center;
                hint.Children.Add(ic);
                TextBlock t1 = Ui.T("Пока нет данных", 15, ThemeManager.Text, FontWeights.SemiBold);
                t1.HorizontalAlignment = HorizontalAlignment.Center; t1.Margin = new Thickness(0, 10, 0, 4);
                hint.Children.Add(t1);
                TextBlock t2 = Ui.T("Время считается по активному окну и хранится только на этом ПК", 12, ThemeManager.Faint, null, true);
                t2.TextAlignment = TextAlignment.Center; t2.MaxWidth = 240;
                hint.Children.Add(t2);
                _todayList.Children.Add(hint);
            }
            else
            {
                int max = list[0].Value;
                int shown = 0;
                foreach (KeyValuePair<string, int> kv in list)
                {
                    if (shown >= 14) break;
                    string app = Capitalize(kv.Key);
                    Grid row = new Grid();
                    row.Margin = new Thickness(0, 3, 0, 5);
                    row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    Grid head = new Grid();
                    head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    TextBlock name = Ui.T(app, 13, ThemeManager.Text, FontWeights.Medium);
                    name.TextTrimming = TextTrimming.CharacterEllipsis;
                    head.Children.Add(name);
                    TextBlock dur = Ui.T(FormatDur(kv.Value), 12, ThemeManager.SubText, FontWeights.SemiBold);
                    Grid.SetColumn(dur, 1);
                    head.Children.Add(dur);
                    row.Children.Add(head);
                    Grid bar = new Grid(); bar.Height = 5; bar.Margin = new Thickness(0, 5, 0, 0);
                    double frac = max > 0 ? (double)kv.Value / max : 0;
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, frac), GridUnitType.Star) });
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - frac), GridUnitType.Star) });
                    Border bg = new Border(); bg.CornerRadius = new CornerRadius(3); bg.Background = ThemeManager.Divider; Grid.SetColumnSpan(bg, 2); bar.Children.Add(bg);
                    Border fill = new Border(); fill.CornerRadius = new CornerRadius(3); fill.Background = ThemeManager.Accent; bar.Children.Add(fill);
                    Grid.SetRow(bar, 1);
                    row.Children.Add(bar);
                    _todayList.Children.Add(row);
                    shown++;
                }
            }

            List<KeyValuePair<string, int>> week = _svc.Last7Days();
            int maxDay = 1; int weekSum = 0;
            foreach (KeyValuePair<string, int> d in week) { if (d.Value > maxDay) maxDay = d.Value; weekSum += d.Value; }
            _weekChart.Children.Clear();
            Grid chart = new Grid();
            chart.Height = 180;
            for (int i = 0; i < week.Count; i++)
            {
                chart.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                KeyValuePair<string, int> d = week[i];
                DateTime day = DateTime.ParseExact(d.Key, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                bool isToday = i == week.Count - 1;
                Grid col = new Grid();
                col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                double frac = d.Value <= 0 ? 0 : Math.Max(0.04, (double)d.Value / maxDay);
                Border bar = new Border();
                bar.CornerRadius = new CornerRadius(5, 5, 2, 2);
                bar.Background = isToday ? ThemeManager.Accent : ThemeManager.AccentSoft;
                bar.VerticalAlignment = VerticalAlignment.Bottom;
                bar.Margin = new Thickness(4, 0, 4, 0);
                bar.Width = 24;
                bar.HorizontalAlignment = HorizontalAlignment.Center;
                bar.Height = Math.Max(3, 150.0 * frac);
                bar.ToolTip = TimeParser.FormatDateShort(day) + ": " + FormatDur(d.Value);
                col.Children.Add(bar);
                TextBlock lbl = Ui.T(isToday ? "сегодня" : TimeParser.FormatDayShort(day), 10.5, isToday ? ThemeManager.Text : ThemeManager.Faint, isToday ? FontWeights.SemiBold : FontWeights.Normal);
                lbl.HorizontalAlignment = HorizontalAlignment.Center;
                lbl.Margin = new Thickness(0, 6, 0, 0);
                Grid.SetRow(lbl, 1);
                col.Children.Add(lbl);
                Grid.SetColumn(col, i);
                chart.Children.Add(col);
            }
            _weekChart.Children.Add(chart);
            _weekTotal.Text = weekSum > 0 ? "Всего за 7 дней: " + FormatDur(weekSum) : "Данные появятся после первого дня работы";
        }
    }
}
