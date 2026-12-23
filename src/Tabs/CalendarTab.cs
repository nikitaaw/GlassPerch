using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace GlassPerch
{
    public class CalendarTab : ITab
    {
        private static readonly string[] MonthTitle = { "", "Январь", "Февраль", "Март", "Апрель", "Май", "Июнь", "Июль", "Август", "Сентябрь", "Октябрь", "Ноябрь", "Декабрь" };
        private static readonly string[] DayHeader = { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" };

        private IslandWindow _w;
        private ReminderService _reminders;
        private Grid _root;
        private DateTime _month;      // first day of the shown month
        private DateTime _selected;   // selected date
        private TextBlock _monthLabel;
        private UniformGrid _days;
        private StackPanel _remindersList;
        private Border _remindersCard;
        private InputBox _input;
        private TextBox _box;
        private TextBlock _preview;

        public CalendarTab(IslandWindow w, ReminderService reminders)
        {
            _w = w; _reminders = reminders;
            _month = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
            _selected = DateTime.Now.Date;

            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Ui.T("Календарь", 18, ThemeManager.Text, FontWeights.SemiBold));
            TextBlock hint = Ui.T("Напоминания и события", 12, ThemeManager.Faint);
            hint.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(hint, 1);
            header.Children.Add(hint);
            _root.Children.Add(header);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });
            Grid.SetRow(body, 2);
            _root.Children.Add(body);

            // ---- calendar card ----
            Grid cal = new Grid();
            cal.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cal.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cal.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid nav = new Grid();
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _monthLabel = Ui.T("", 16, ThemeManager.Text, FontWeights.SemiBold);
            nav.Children.Add(_monthLabel);
            StackPanel navBtns = new StackPanel(); navBtns.Orientation = Orientation.Horizontal;
            Clickable todayBtn = Ui.Button("Сегодня", delegate { GoToday(); }, false, null, 12);
            todayBtn.Padding = new Thickness(10, 5, 10, 5);
            todayBtn.Margin = new Thickness(0, 0, 6, 0);
            navBtns.Children.Add(todayBtn);
            navBtns.Children.Add(Ui.IconButton("\uE76B", "Предыдущий месяц", delegate { ShiftMonth(-1); }, 32, 12));
            navBtns.Children.Add(Ui.IconButton("\uE76C", "Следующий месяц", delegate { ShiftMonth(1); }, 32, 12));
            Grid.SetColumn(navBtns, 1);
            nav.Children.Add(navBtns);
            cal.Children.Add(nav);

            UniformGrid wh = new UniformGrid();
            wh.Columns = 7;
            wh.Margin = new Thickness(0, 8, 0, 4);
            foreach (string d in DayHeader)
            {
                TextBlock t = Ui.T(d, 11, ThemeManager.Faint, FontWeights.SemiBold);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.Margin = new Thickness(0, 2, 0, 2);
                wh.Children.Add(t);
            }
            Grid.SetRow(wh, 1);
            cal.Children.Add(wh);

            _days = new UniformGrid();
            _days.Columns = 7;
            _days.Rows = 6;
            Grid.SetRow(_days, 2);
            cal.Children.Add(_days);

            Border calCard = Ui.Card(cal, new Thickness(16), 16);
            body.Children.Add(calCard);

            // ---- right column ----
            Grid right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(right, 2);
            body.Children.Add(right);

            _remindersList = new StackPanel();
            ScrollViewer rsv = Ui.Scroll(_remindersList);
            _remindersCard = Ui.Card(rsv, new Thickness(12), 16);
            right.Children.Add(_remindersCard);

            StackPanel inputCol = Ui.Col();
            _input = Ui.Input("Напр.: позвонить маме завтра в 18:00", 13);
            _box = _input.Box;
            _box.Padding = new Thickness(2, 1, 2, 1);
            inputCol.Children.Add(_input);
            _preview = Ui.T("", 11.5, ThemeManager.Faint, null, true);
            _preview.Margin = new Thickness(6, 5, 4, 0);
            inputCol.Children.Add(_preview);
            Grid.SetRow(inputCol, 2);
            right.Children.Add(inputCol);

            _box.TextChanged += delegate { UpdatePreview(); };
            _box.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { e.Handled = true; TryAdd(); }
            };
            _reminders.Changed += delegate { RebuildReminders(); RebuildDays(); };

            RebuildDays();
            RebuildReminders();
            UpdatePreview();
        }

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { RebuildDays(); RebuildReminders(); UpdatePreview(); }
        public void OnDeactivated() { }

        private void ShiftMonth(int delta)
        {
            _month = _month.AddMonths(delta);
            RebuildDays();
        }

        private void GoToday()
        {
            _selected = DateTime.Now.Date;
            _month = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
            RebuildDays();
            UpdatePreview();
        }

        private void RebuildDays()
        {
            _monthLabel.Text = MonthTitle[_month.Month] + " " + _month.Year;
            _days.Children.Clear();
            DateTime today = DateTime.Now.Date;
            DateTime first = _month;
            int offset = ((int)first.DayOfWeek + 6) % 7;
            DateTime start = first.AddDays(-offset);
            HashSet<int> dueDays = new HashSet<int>();
            foreach (Reminder r in _reminders.Items) if (r.Due.Month == _month.Month && r.Due.Year == _month.Year) dueDays.Add(r.Due.Day);

            for (int i = 0; i < 42; i++)
            {
                DateTime d = start.AddDays(i);
                bool inMonth = d.Month == _month.Month;
                bool isToday = d == today;
                bool isSel = d == _selected;
                bool hasRem = inMonth && dueDays.Contains(d.Day);

                Clickable cell = new Clickable();
                cell.Margin = new Thickness(2);
                cell.CornerRadius = new CornerRadius(11);
                cell.HorizontalAlignment = HorizontalAlignment.Stretch;
                cell.VerticalAlignment = VerticalAlignment.Stretch;
                cell.MinHeight = 40;

                Grid inner = new Grid();
                Ellipse dot = new Ellipse();
                dot.Width = 4; dot.Height = 4;
                dot.Fill = isToday ? ThemeManager.OnAccent : ThemeManager.Accent;
                dot.HorizontalAlignment = HorizontalAlignment.Center;
                dot.VerticalAlignment = VerticalAlignment.Bottom;
                dot.Margin = new Thickness(0, 0, 0, 5);
                dot.Visibility = hasRem ? Visibility.Visible : Visibility.Collapsed;
                inner.Children.Add(dot);

                TextBlock num = Ui.T(d.Day.ToString(), 13.5,
                    isToday ? ThemeManager.OnAccent : (inMonth ? (isSel ? ThemeManager.Text : ThemeManager.Text) : ThemeManager.Faint),
                    (isToday || isSel) ? (FontWeight?)FontWeights.Bold : FontWeights.Normal);
                num.HorizontalAlignment = HorizontalAlignment.Center;
                num.VerticalAlignment = VerticalAlignment.Center;
                num.Margin = new Thickness(0, 0, 0, 2);
                if (!inMonth) num.Opacity = 0.55;
                inner.Children.Add(num);
                cell.Child = inner;

                if (isToday) cell.NormalBg = ThemeManager.Accent;
                else if (isSel) cell.NormalBg = ThemeManager.Hover;
                if (isToday) cell.HoverBg = ThemeManager.Accent;
                else cell.HoverBg = ThemeManager.Hover;

                DateTime clicked = d;
                cell.Clicked += delegate
                {
                    _selected = clicked;
                    if (!inMonth) _month = new DateTime(clicked.Year, clicked.Month, 1);
                    RebuildDays();
                    UpdatePreview();
                };
                _days.Children.Add(cell);
            }
        }

        private void RebuildReminders()
        {
            _remindersList.Children.Clear();
            StackPanel head = new StackPanel(); head.Orientation = Orientation.Horizontal;
            head.Margin = new Thickness(2, 0, 0, 6);
            head.Children.Add(Ui.Icon("\uE787", 13, ThemeManager.SubText));
            TextBlock ht = Ui.T("Напоминания", 13, ThemeManager.SubText, FontWeights.SemiBold);
            ht.Margin = new Thickness(7, 0, 0, 0);
            head.Children.Add(ht);
            _remindersList.Children.Add(head);

            List<Reminder> items = _reminders.Upcoming();
            if (items.Count == 0)
            {
                TextBlock empty = Ui.T("Пока пусто. Напишите, что и когда напомнить — например, «позвонить маме завтра в 18:00» или «чай через 10 мин».", 12.5, ThemeManager.Faint, null, true);
                empty.Margin = new Thickness(2, 8, 8, 8);
                _remindersList.Children.Add(empty);
                return;
            }
            DateTime now = DateTime.Now;
            foreach (Reminder r in items)
            {
                Reminder rem = r;
                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Margin = new Thickness(0, 2, 0, 2);

                TextBlock ic = Ui.Icon("\uEA8F", 13, ThemeManager.Accent);
                ic.Margin = new Thickness(4, 0, 9, 0);
                ic.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(ic);

                StackPanel texts = Ui.Col();
                texts.VerticalAlignment = VerticalAlignment.Center;
                TextBlock tt = Ui.T(r.Text, 13.5, ThemeManager.Text, FontWeights.SemiBold);
                tt.TextTrimming = TextTrimming.CharacterEllipsis;
                texts.Children.Add(tt);
                bool past = r.Due <= now;
                string dueStr = TimeParser.FormatRelative(r.Due, now) + (past ? " · время вышло" : "");
                TextBlock dt = Ui.T(dueStr, 11.5, past ? ThemeManager.Faint : ThemeManager.Accent, null);
                dt.Margin = new Thickness(0, 2, 0, 0);
                texts.Children.Add(dt);
                Grid.SetColumn(texts, 1);
                row.Children.Add(texts);

                Clickable done = Ui.IconButton("\uE73A", "Выполнено", delegate { _reminders.Done(rem); }, 30, 13, null, ThemeManager.SubText);
                Grid.SetColumn(done, 2);
                row.Children.Add(done);
                Clickable del = Ui.IconButton("\uE74D", "Удалить", delegate { _reminders.Remove(rem); }, 30, 13, null, ThemeManager.SubText);
                Grid.SetColumn(del, 3);
                row.Children.Add(del);

                _remindersList.Children.Add(row);
            }
        }

        private void UpdatePreview()
        {
            string text = _box.Text.Trim();
            if (text.Length == 0)
            {
                _preview.Foreground = ThemeManager.Faint;
                _preview.Text = "Выбран день: " + TimeParser.FormatDateLong(_selected) + ". Укажите время — например, «в 18:00» или «через 15 мин».";
                return;
            }
            ParsedTime p = TimeParser.Parse(text, DateTime.Now, _selected, false);
            if (p.Ok)
            {
                _preview.Foreground = ThemeManager.Accent;
                _preview.Text = "Напомню " + TimeParser.FormatRelative(p.Due, DateTime.Now) + " — " + p.Text;
            }
            else
            {
                _preview.Foreground = ThemeManager.Faint;
                _preview.Text = "Не понял время. Примеры: «завтра в 9:30», «в пятницу в 10:00», «через 15 мин».";
            }
        }

        private void TryAdd()
        {
            string text = _box.Text.Trim();
            if (text.Length == 0) return;
            ParsedTime p = TimeParser.Parse(text, DateTime.Now, _selected, false);
            if (!p.Ok) { _preview.Foreground = ThemeManager.Danger; _preview.Text = "Укажите время: например, «завтра в 9:30» или «через 15 мин»."; return; }
            _reminders.Add(p.Text, p.Due);
            _box.Text = "";
            UpdatePreview();
        }
    }
}
