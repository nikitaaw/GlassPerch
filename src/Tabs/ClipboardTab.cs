using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GlassPerch
{
    public class ClipboardTab : ITab
    {
        private IslandWindow _w;
        private ClipboardService _clip;
        private Grid _root;
        private TextBox _search;
        private StackPanel _list;
        private Border _card;
        private TextBlock _count;
        private TextBlock _status;
        private DispatcherTimer _statusTimer;

        public ClipboardTab(IslandWindow w, ClipboardService clip)
        {
            _w = w; _clip = clip;
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel titleRow = new StackPanel(); titleRow.Orientation = Orientation.Horizontal;
            titleRow.Children.Add(Ui.T("Буфер обмена", 18, ThemeManager.Text, FontWeights.SemiBold));
            _count = Ui.T("", 12, ThemeManager.Faint);
            _count.Margin = new Thickness(12, 0, 0, 0);
            titleRow.Children.Add(_count);
            _status = Ui.T("", 12, ThemeManager.Accent, FontWeights.SemiBold);
            _status.Margin = new Thickness(12, 0, 0, 0);
            _status.Visibility = Visibility.Collapsed;
            titleRow.Children.Add(_status);
            header.Children.Add(titleRow);

            Clickable clear = Ui.Button("Очистить", delegate { _clip.ClearUnpinned(); }, false, "\uE74D");
            Grid.SetColumn(clear, 1);
            header.Children.Add(clear);
            _root.Children.Add(header);

            InputBox search = Ui.Input("Поиск по истории…", 13);
            _search = search.Box;
            _search.TextChanged += delegate { Rebuild(); };
            Grid.SetRow(search, 2);
            _root.Children.Add(search);

            _list = new StackPanel();
            _card = Ui.Card(null, new Thickness(10), 16);
            ScrollViewer sv = Ui.Scroll(_list);
            _card.Child = sv;
            Grid.SetRow(_card, 4);
            _root.Children.Add(_card);

            _clip.Changed += delegate { Rebuild(); };
            _statusTimer = new DispatcherTimer();
            _statusTimer.Interval = TimeSpan.FromSeconds(1.8);
            _statusTimer.Tick += delegate { _statusTimer.Stop(); _status.Visibility = Visibility.Collapsed; };
            Rebuild();
        }

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { Rebuild(); }
        public void OnDeactivated() { }

        private void Rebuild()
        {
            if (_list == null) return;
            _list.Children.Clear();
            string filter = _search.Text.Trim().ToLowerInvariant();
            List<ClipEntry> items = new List<ClipEntry>(_clip.Items);
            items.Sort(delegate(ClipEntry a, ClipEntry b)
            {
                if (a.Pinned != b.Pinned) return a.Pinned ? -1 : 1;
                return b.TimeTicks.CompareTo(a.TimeTicks);
            });
            int shown = 0;
            foreach (ClipEntry e in items)
            {
                if (filter.Length > 0 && (e.Text == null || e.Text.ToLowerInvariant().IndexOf(filter) < 0)) continue;
                _list.Children.Add(BuildRow(e));
                shown++;
                if (shown >= 100) break;
            }
            int pinned = 0; foreach (ClipEntry e in _clip.Items) if (e.Pinned) pinned++;
            _count.Text = _clip.Items.Count == 0 ? "" : (_clip.Items.Count + " " + EntryWord(_clip.Items.Count) + (pinned > 0 ? " · " + pinned + " закреплено" : ""));
            if (shown == 0)
            {
                StackPanel hint = Ui.Col();
                hint.HorizontalAlignment = HorizontalAlignment.Center;
                hint.Margin = new Thickness(0, 60, 0, 0);
                TextBlock ic = Ui.Icon("\uE77F", 34, ThemeManager.Accent);
                ic.HorizontalAlignment = HorizontalAlignment.Center;
                hint.Children.Add(ic);
                TextBlock t1 = Ui.T(filter.Length > 0 ? "Ничего не найдено" : "Скопируйте текст — он появится здесь", 15, ThemeManager.Text, FontWeights.SemiBold);
                t1.HorizontalAlignment = HorizontalAlignment.Center; t1.Margin = new Thickness(0, 12, 0, 4);
                hint.Children.Add(t1);
                if (filter.Length == 0)
                {
                    TextBlock t2 = Ui.T("История хранится только на этом компьютере", 12, ThemeManager.Faint);
                    t2.HorizontalAlignment = HorizontalAlignment.Center;
                    hint.Children.Add(t2);
                }
                ((ScrollViewer)_card.Child).Content = hint;
                return;
            }
            ((ScrollViewer)_card.Child).Content = _list;
        }

        private static string EntryWord(int n)
        {
            int m10 = n % 10, m100 = n % 100;
            if (m10 == 1 && m100 != 11) return "запись";
            if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return "записи";
            return "записей";
        }

        private Border BuildRow(ClipEntry e)
        {
            Clickable row = new Clickable();
            row.CornerRadius = new CornerRadius(11);
            row.Padding = new Thickness(11, 8, 6, 8);
            row.HorizontalAlignment = HorizontalAlignment.Stretch;
            row.Margin = new Thickness(0, 1, 4, 1);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string preview = (e.Text ?? "").Replace("\r", "").Replace("\n", "  ⏎  ");
            StackPanel texts = Ui.Col();
            texts.VerticalAlignment = VerticalAlignment.Center;
            TextBlock title = Ui.T(preview, 13.5, ThemeManager.Text);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.HorizontalAlignment = HorizontalAlignment.Stretch;
            texts.Children.Add(title);
            string meta = new DateTime(e.TimeTicks).ToString("dd.MM HH:mm") + " · " + e.Text.Length + " симв.";
            if (e.Pinned) meta = "Закреплено · " + meta;
            TextBlock mt = Ui.T(meta, 11, e.Pinned ? ThemeManager.Accent : ThemeManager.Faint);
            mt.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(mt);
            g.Children.Add(texts);

            Clickable pin = Ui.IconButton(e.Pinned ? "\uE840" : "\uE718", e.Pinned ? "Открепить" : "Закрепить", delegate { _clip.SetPinned(e, !e.Pinned); }, 32, 14, null, e.Pinned ? ThemeManager.Accent : ThemeManager.SubText);
            Grid.SetColumn(pin, 1);
            g.Children.Add(pin);
            Clickable del = Ui.IconButton("\uE74D", "Удалить", delegate { _clip.Remove(e); }, 32, 14, null, ThemeManager.SubText);
            Grid.SetColumn(del, 2);
            g.Children.Add(del);

            row.Child = g;
            row.ToolTip = "Нажмите, чтобы скопировать";
            row.Clicked += delegate
            {
                _clip.CopyToClipboard(e);
                _status.Text = "Скопировано";
                _status.Visibility = Visibility.Visible;
                _statusTimer.Stop();
                _statusTimer.Start();
            };
            return row;
        }
    }
}
