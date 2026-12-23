using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GlassPerch
{
    public class TodoTab : ITab
    {
        private IslandWindow _w;
        private TodoStore _store;
        private Grid _root;
        private InputBox _input;
        private TextBox _box;
        private TextBlock _hint;
        private StackPanel _list;
        private ScrollViewer _scroll;
        private bool _doneExpanded = false;

        public TodoTab(IslandWindow w, TodoStore store)
        {
            _w = w; _store = store;
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _root.Children.Add(Ui.T("Задачи", 18, ThemeManager.Text, FontWeights.SemiBold));

            _input = Ui.Input("Новая задача…  например: оплатить счёт в пятницу", 14);
            _box = _input.Box;
            _box.Padding = new Thickness(4, 2, 4, 2);
            Grid.SetRow(_input, 2);
            _root.Children.Add(_input);

            _hint = Ui.T("", 12, ThemeManager.Accent);
            _hint.Margin = new Thickness(6, 0, 0, 0);
            _hint.Visibility = Visibility.Collapsed;
            Grid.SetRow(_hint, 3);
            _root.Children.Add(_hint);

            _list = new StackPanel();
            _scroll = Ui.Scroll(_list);
            Grid.SetRow(_scroll, 5);
            _root.Children.Add(_scroll);

            _box.TextChanged += delegate { UpdateHint(); };
            _box.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    AddFromInput();
                }
            };

            _store.Changed += delegate { Rebuild(); };
            Rebuild();
        }

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { _box.Focus(); Rebuild(); }
        public void OnDeactivated() { }

        private void UpdateHint()
        {
            string text = _box.Text.Trim();
            if (text.Length == 0) { _hint.Visibility = Visibility.Collapsed; return; }
            ParsedTime p = TimeParser.Parse(text, DateTime.Now, DateTime.Now.Date, true);
            if (p.Ok && p.HasDate)
            {
                _hint.Text = "Срок: " + DateLabel(p.Due) + "  ·  задача: " + p.Text;
                _hint.Visibility = Visibility.Visible;
            }
            else _hint.Visibility = Visibility.Collapsed;
        }

        private static string DateLabel(DateTime due)
        {
            DateTime today = DateTime.Now.Date;
            if (due.Date == today) return "сегодня";
            if (due.Date == today.AddDays(1)) return "завтра";
            return TimeParser.FormatDateShort(due) + ", " + TimeParser.FormatDayShort(due);
        }

        private void AddFromInput()
        {
            string raw = _box.Text.Trim();
            if (raw.Length == 0) return;
            ParsedTime p = TimeParser.Parse(raw, DateTime.Now, DateTime.Now.Date, true);
            if (p.Ok && p.HasDate) _store.Add(p.Text, p.Due, true);
            else _store.Add(raw, DateTime.Now.Date, false);
            _box.Text = "";
            _hint.Visibility = Visibility.Collapsed;
        }

        private void Rebuild()
        {
            _list.Children.Clear();
            List<TodoItem> open = new List<TodoItem>(), done = new List<TodoItem>();
            foreach (TodoItem it in _store.Items) { if (it.Done) done.Add(it); else open.Add(it); }

            if (open.Count == 0 && done.Count == 0)
            {
                TextBlock empty = Ui.T("Задач пока нет. Напишите, что нужно сделать — можно сразу с датой.", 13, ThemeManager.Faint);
                empty.Margin = new Thickness(4, 40, 0, 0);
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                _list.Children.Add(empty);
                return;
            }

            foreach (TodoItem it in open) _list.Children.Add(BuildRow(it));
            if (done.Count > 0)
            {
                StackPanel head = new StackPanel(); head.Orientation = Orientation.Horizontal;
                head.Margin = new Thickness(6, open.Count > 0 ? 14 : 4, 0, 4);
                head.Children.Add(Ui.Icon(_doneExpanded ? "\uE70D" : "\uE76C", 10, ThemeManager.Faint));
                TextBlock ht = Ui.T("Выполнено (" + done.Count + ")", 12.5, ThemeManager.SubText, FontWeights.SemiBold);
                ht.Margin = new Thickness(7, 0, 0, 0);
                head.Children.Add(ht);
                Clickable hc = new Clickable();
                hc.CornerRadius = new CornerRadius(8); hc.Padding = new Thickness(4, 4, 8, 4);
                hc.HorizontalAlignment = HorizontalAlignment.Left;
                hc.Child = head;
                hc.Clicked += delegate { _doneExpanded = !_doneExpanded; Rebuild(); };
                _list.Children.Add(hc);
                if (_doneExpanded)
                {
                    foreach (TodoItem it in done) _list.Children.Add(BuildRow(it));
                }
            }
        }

        private Border BuildRow(TodoItem item)
        {
            Clickable row = new Clickable();
            row.CornerRadius = new CornerRadius(11);
            row.Padding = new Thickness(10, 8, 6, 8);
            row.HorizontalAlignment = HorizontalAlignment.Stretch;
            row.Margin = new Thickness(0, 1, 4, 1);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border box = new Border();
            box.Width = 22; box.Height = 22; box.CornerRadius = new CornerRadius(7);
            box.BorderThickness = new Thickness(1.6);
            box.BorderBrush = item.Done ? ThemeManager.Accent : ThemeManager.SubText;
            box.Background = item.Done ? ThemeManager.Accent : Brushes.Transparent;
            box.VerticalAlignment = VerticalAlignment.Center;
            if (item.Done)
            {
                Path check = new Path();
                check.Data = Geometry.Parse("M 4,9 L 8,13 L 15,5");
                check.Stroke = ThemeManager.OnAccent; check.StrokeThickness = 2.2;
                check.StrokeStartLineCap = PenLineCap.Round; check.StrokeEndLineCap = PenLineCap.Round; check.StrokeLineJoin = PenLineJoin.Round;
                box.Child = check;
            }
            Clickable boxClick = new Clickable();
            boxClick.Child = box;
            boxClick.CornerRadius = new CornerRadius(8);
            boxClick.Padding = new Thickness(4);
            boxClick.VerticalAlignment = VerticalAlignment.Center;
            boxClick.Clicked += delegate { _store.Toggle(item); };
            g.Children.Add(boxClick);

            StackPanel texts = Ui.Col();
            texts.Margin = new Thickness(9, 0, 8, 0);
            texts.VerticalAlignment = VerticalAlignment.Center;
            TextBlock title = Ui.T(item.Text, 14, item.Done ? ThemeManager.Faint : ThemeManager.Text, item.Done ? (FontWeight?)FontWeights.Normal : FontWeights.Medium);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            if (item.Done) title.TextDecorations = TextDecorations.Strikethrough;
            texts.Children.Add(title);
            if (item.HasDue && !item.Done)
            {
                DateTime now = DateTime.Now;
                bool overdue = item.Due.Date < now.Date;
                bool today = item.Due.Date == now.Date;
                bool tomorrow = item.Due.Date == now.Date.AddDays(1);
                string dueText;
                if (overdue) dueText = "Просрочено · " + TimeParser.FormatDateShort(item.Due);
                else if (today) dueText = "Сегодня";
                else if (tomorrow) dueText = "Завтра";
                else dueText = TimeParser.FormatDateShort(item.Due) + ", " + TimeParser.FormatDayShort(item.Due);
                TextBlock dt = Ui.T(dueText, 11.5, overdue ? ThemeManager.Danger : (today ? ThemeManager.Accent : ThemeManager.Faint), FontWeights.SemiBold);
                dt.Margin = new Thickness(0, 2, 0, 0);
                texts.Children.Add(dt);
            }
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            Clickable del = Ui.IconButton("\uE74D", "Удалить", delegate { _store.Remove(item); }, 32, 14, null, ThemeManager.SubText);
            Grid.SetColumn(del, 3);
            g.Children.Add(del);

            row.Child = g;
            row.Clicked += delegate { _store.Toggle(item); };
            return row;
        }
    }
}
