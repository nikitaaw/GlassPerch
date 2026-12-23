using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassPerch
{
    public class ShelfTab : ITab
    {
        private IslandWindow _w;
        private ShelfService _shelf;
        private Grid _root;
        private StackPanel _list;
        private Border _card;
        private TextBlock _count;
        private TextBlock _copyLabel, _moveLabel;
        private Border _copyPill, _movePill;
        private Point _dragStart;
        private string _dragPath;

        public ShelfTab(IslandWindow w, ShelfService shelf)
        {
            _w = w; _shelf = shelf;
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
            titleRow.Children.Add(Ui.T("Полка файлов", 18, ThemeManager.Text, FontWeights.SemiBold));
            _count = Ui.T("", 12, ThemeManager.Faint);
            _count.Margin = new Thickness(12, 0, 0, 0);
            titleRow.Children.Add(_count);
            header.Children.Add(titleRow);

            StackPanel actions = new StackPanel(); actions.Orientation = Orientation.Horizontal;
            Clickable addBtn = Ui.Button("Добавить файлы", delegate { AddFilesDialog(); }, false, "\uE710");
            addBtn.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Add(addBtn);
            Clickable clearBtn = Ui.Button("Очистить", delegate { _shelf.Clear(); }, false, "\uE74D");
            actions.Children.Add(clearBtn);
            Grid.SetColumn(actions, 1);
            header.Children.Add(actions);
            _root.Children.Add(header);

            // copy/move segmented control
            Border seg = new Border();
            seg.CornerRadius = new CornerRadius(10);
            seg.Background = ThemeManager.Input;
            seg.Padding = new Thickness(3);
            seg.HorizontalAlignment = HorizontalAlignment.Left;
            StackPanel segStack = new StackPanel(); segStack.Orientation = Orientation.Horizontal;
            _copyLabel = Ui.T("Копировать", 12, ThemeManager.SubText, FontWeights.SemiBold);
            _copyPill = MakePill(_copyLabel, delegate { SetMove(false); });
            _moveLabel = Ui.T("Перемещать", 12, ThemeManager.SubText, FontWeights.SemiBold);
            _movePill = MakePill(_moveLabel, delegate { SetMove(true); });
            segStack.Children.Add(_copyPill);
            segStack.Children.Add(_movePill);
            seg.Child = segStack;
            Grid.SetRow(seg, 2);
            _root.Children.Add(seg);

            _list = new StackPanel();
            ScrollViewer sv = Ui.Scroll(_list);
            _card = Ui.Card(sv, new Thickness(10), 16);
            Grid.SetRow(_card, 4);
            _root.Children.Add(_card);

            _shelf.Changed += delegate { Rebuild(); };
            Rebuild();
        }

        private Border MakePill(TextBlock label, Action click)
        {
            Clickable c = new Clickable();
            c.CornerRadius = new CornerRadius(8);
            c.Padding = new Thickness(12, 5, 12, 5);
            c.Child = label;
            c.Clicked += click;
            return c;
        }

        private void UpdateModeUi()
        {
            bool move = SettingsStore.Current.ShelfMove;
            _copyPill.Background = move ? null : ThemeManager.Hover;
            _movePill.Background = move ? ThemeManager.Hover : null;
            _copyLabel.Foreground = move ? ThemeManager.SubText : ThemeManager.Text;
            _moveLabel.Foreground = move ? ThemeManager.Text : ThemeManager.SubText;
        }

        private void SetMove(bool move)
        {
            SettingsStore.Current.ShelfMove = move;
            SettingsStore.Save();
            UpdateModeUi();
        }

        public void AddFilesDialog()
        {
            System.Windows.Forms.OpenFileDialog dlg = new System.Windows.Forms.OpenFileDialog();
            dlg.Multiselect = true;
            dlg.Title = "Добавить файлы на полку";
            dlg.Filter = "Все файлы|*.*";
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                _shelf.AddRange(dlg.FileNames);
            }
        }

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { UpdateModeUi(); Rebuild(); }
        public void OnDeactivated() { }

        private void Rebuild()
        {
            UpdateModeUi();
            _shelf.Items.RemoveAll(delegate(string p) { return !File.Exists(p) && !Directory.Exists(p); });
            _count.Text = _shelf.Items.Count > 0 ? (_shelf.Items.Count + " " + Plural(_shelf.Items.Count)) : "";
            _list.Children.Clear();
            if (_shelf.Items.Count == 0)
            {
                StackPanel hint = Ui.Col();
                hint.HorizontalAlignment = HorizontalAlignment.Center;
                hint.VerticalAlignment = VerticalAlignment.Center;
                hint.Margin = new Thickness(0, 70, 0, 0);
                TextBlock ic = Ui.Icon("\uE896", 36, ThemeManager.Accent);
                ic.HorizontalAlignment = HorizontalAlignment.Center;
                hint.Children.Add(ic);
                TextBlock t1 = Ui.T("Перетащите файлы на остров", 16, ThemeManager.Text, FontWeights.SemiBold);
                t1.HorizontalAlignment = HorizontalAlignment.Center; t1.Margin = new Thickness(0, 12, 0, 4);
                hint.Children.Add(t1);
                TextBlock t2 = Ui.T("Полка запоминает путь к файлу, а сам файл остаётся на месте", 12, ThemeManager.Faint);
                t2.HorizontalAlignment = HorizontalAlignment.Center;
                hint.Children.Add(t2);
                ((ScrollViewer)_card.Child).Content = hint;
                return;
            }
            ((ScrollViewer)_card.Child).Content = _list;
            foreach (string path in _shelf.Items.ToArray())
            {
                _list.Children.Add(BuildRow(path));
            }
        }

        private static string Plural(int n)
        {
            int mod10 = n % 10, mod100 = n % 100;
            if (mod10 == 1 && mod100 != 11) return "файл";
            if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return "файла";
            return "файлов";
        }

        private Border BuildRow(string path)
        {
            Clickable c = new Clickable();
            c.CornerRadius = new CornerRadius(11);
            c.Padding = new Thickness(10, 7, 6, 7);
            c.HorizontalAlignment = HorizontalAlignment.Stretch;
            c.Margin = new Thickness(0, 1, 4, 1);
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border iconBox = new Border();
            iconBox.Width = 34; iconBox.Height = 34; iconBox.CornerRadius = new CornerRadius(9);
            iconBox.Background = ThemeManager.Card;
            ImageSource img = Directory.Exists(path) ? null : IconHelper.Get(path);
            if (img != null)
            {
                Image im = new Image(); im.Source = img; im.Width = 22; im.Height = 22;
                RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                iconBox.Child = im;
            }
            else
            {
                bool dir = Directory.Exists(path);
                TextBlock gi = Ui.Icon(dir ? "\uE8B7" : "\uE8A5", 16, ThemeManager.SubText);
                if (!dir)
                {
                    string ext = Path.GetExtension(path);
                    if (ext.Length > 1)
                    {
                        gi = Ui.T(ext.TrimStart('.').ToUpperInvariant(), 10, ThemeManager.SubText, FontWeights.Bold);
                        if (gi.Text.Length > 4) gi.Text = gi.Text.Substring(0, 4);
                    }
                }
                iconBox.Child = gi;
            }
            g.Children.Add(iconBox);

            StackPanel texts = Ui.Col();
            texts.Margin = new Thickness(11, 0, 8, 0);
            texts.VerticalAlignment = VerticalAlignment.Center;
            string name = Path.GetFileName(path.TrimEnd('\\'));
            if (string.IsNullOrEmpty(name)) name = path;
            TextBlock title = Ui.T(name, 13.5, ThemeManager.Text, FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            string folder = "";
            try { folder = Path.GetDirectoryName(path); } catch { }
            TextBlock sub = Ui.T(folder, 11.5, ThemeManager.Faint);
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(title);
            texts.Children.Add(sub);
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            Clickable folderBtn = Ui.IconButton("\uE8B7", "Показать в проводнике", delegate { OpenFolder(path); }, 32, 14, null, ThemeManager.SubText);
            Grid.SetColumn(folderBtn, 2);
            g.Children.Add(folderBtn);
            Clickable delBtn = Ui.IconButton("\uE74D", "Убрать с полки", delegate { _shelf.Remove(path); }, 32, 14, null, ThemeManager.SubText);
            Grid.SetColumn(delBtn, 3);
            g.Children.Add(delBtn);

            c.Child = g;
            c.ToolTip = "Клик — открыть, перетащите — вставить в другое окно";
            c.Clicked += delegate { OpenFile(path); };
            c.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { _dragStart = e.GetPosition(null); _dragPath = path; };
            c.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (e.LeftButton != MouseButtonState.Pressed || _dragPath == null) return;
                Point pos = e.GetPosition(null);
                if (Math.Abs(pos.X - _dragStart.X) < 7 && Math.Abs(pos.Y - _dragStart.Y) < 7) return;
                string p = _dragPath; _dragPath = null;
                bool move = SettingsStore.Current.ShelfMove;
                DataObject data = new DataObject(DataFormats.FileDrop, new string[] { p });
                DragDropEffects allowed = move ? DragDropEffects.Move : DragDropEffects.Copy;
                c.CancelPress();
                DragDropEffects eff = DragDrop.DoDragDrop(c, data, allowed);
                if (move && eff == DragDropEffects.Move) { _shelf.Remove(p); }
                c.Disabled = true;
                DispatcherTimer restore = new DispatcherTimer();
                restore.Interval = TimeSpan.FromMilliseconds(180);
                restore.Tick += delegate { restore.Stop(); c.Disabled = false; };
                restore.Start();
            };
            c.MouseLeftButtonUp += delegate { _dragPath = null; };
            return c;
        }

        private void OpenFile(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { _w.ShowToast("Не удалось открыть: " + ex.Message, "\uE7BA"); }
        }

        private void OpenFolder(string path)
        {
            try
            {
                if (Directory.Exists(path)) Process.Start("explorer.exe", "\"" + path + "\"");
                else Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch { }
        }
    }
}
