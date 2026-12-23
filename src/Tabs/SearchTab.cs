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
    public class SearchTab : ITab
    {
        private class AppEntry
        {
            public string Name;
            public string Path;
            public string Lower;
            public bool IsUrl;
        }

        private class ResultRow
        {
            public Clickable Control;
            public string Hint;
            public Action Run;
        }

        private IslandWindow _w;
        private Grid _root;
        private InputBox _input;
        private TextBox _box;
        private StackPanel _list;
        private ScrollViewer _scroll;
        private TextBlock _hint;
        private List<AppEntry> _entries = new List<AppEntry>();
        private List<string> _recent = new List<string>();
        private List<ResultRow> _rows = new List<ResultRow>();
        private int _selected = 0;
        private bool _indexed = false;

        public SearchTab(IslandWindow w)
        {
            _w = w;
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _root.Children.Add(Ui.T("Поиск", 18, ThemeManager.Text, FontWeights.SemiBold));

            Grid inputRow = new Grid();
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock ic = Ui.Icon("\uE721", 16, ThemeManager.SubText);
            ic.Margin = new Thickness(14, 0, 0, 0);
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            ic.VerticalAlignment = VerticalAlignment.Center;
            _input = Ui.Input("Приложения, файлы, путь или запрос…   (Alt+Space)", 15);
            _box = _input.Box;
            _box.Padding = new Thickness(38, 12, 14, 12);
            _input.Padding = new Thickness(0);
            Grid.SetColumn(_input, 0); Grid.SetColumnSpan(_input, 2);
            inputRow.Children.Add(_input);
            inputRow.Children.Add(ic);
            Grid.SetRow(inputRow, 2);
            _root.Children.Add(inputRow);

            _hint = Ui.T("", 12, ThemeManager.Faint);
            _hint.Margin = new Thickness(4, 0, 0, 0);
            _hint.Visibility = Visibility.Collapsed;
            Grid.SetRow(_hint, 4);
            _root.Children.Add(_hint);

            _list = new StackPanel();
            _scroll = Ui.Scroll(_list);
            Grid.SetRow(_scroll, 6);
            _root.Children.Add(_scroll);

            List<string> rec = JsonStore.Load<List<string>>("search.json");
            if (rec != null) _recent = rec;

            _box.TextChanged += delegate { Rebuild(); };
            _box.PreviewKeyDown += OnKeyDown;

            Rebuild();
        }

        public FrameworkElement View { get { return _root; } }

        public void OnActivated()
        {
            if (!_indexed) { EnsureIndex(); Rebuild(); }
            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(delegate
            {
                _box.Focus();
                _box.SelectAll();
            }), DispatcherPriority.Input);
        }

        public void OnDeactivated() { }

        private void EnsureIndex()
        {
            if (_indexed) return;
            _indexed = true;
            try
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                List<string> dirs = new List<string>();
                dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"));
                dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"));
                dirs.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
                dirs.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                foreach (string dir in dirs)
                {
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                    try
                    {
                        foreach (string f in Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories))
                        {
                            string ext = Path.GetExtension(f).ToLowerInvariant();
                            if (ext != ".lnk" && ext != ".url") continue;
                            string name = Path.GetFileNameWithoutExtension(f);
                            if (string.IsNullOrEmpty(name)) continue;
                            if (name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;
                            if (!seen.Add(name + "|" + f)) continue;
                            AppEntry e = new AppEntry();
                            e.Name = name; e.Path = f; e.Lower = name.ToLowerInvariant(); e.IsUrl = ext == ".url";
                            _entries.Add(e);
                        }
                    }
                    catch { }
                }
                _entries.Sort(delegate(AppEntry a, AppEntry b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            }
            catch { }
        }

        private AppEntry FindByPath(string path)
        {
            foreach (AppEntry e in _entries) if (string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        private void Rebuild()
        {
            _list.Children.Clear();
            _rows.Clear();
            _selected = 0;
            string query = _box.Text.Trim();

            if (query.Length == 0)
            {
                _hint.Visibility = Visibility.Visible;
                _hint.Text = _recent.Count > 0 ? "Недавние" : "Например";
                foreach (string p in _recent)
                {
                    string path = p; AppEntry e = FindByPath(path);
                    if (e == null) { if (!File.Exists(path)) continue; e = new AppEntry { Name = Path.GetFileNameWithoutExtension(path), Path = path, Lower = "" }; }
                    AddResult(e, "Недавнее", 0, delegate { RunEntry(e); }, e.IsUrl ? "\uE774" : null);
                    if (_rows.Count >= 8) break;
                }
                if (_rows.Count < 8)
                {
                    int seed = 0;
                    foreach (AppEntry e in _entries)
                    {
                        if (_rows.Count >= 8) break;
                        bool dup = false; foreach (ResultRow r in _rows) if (r.Hint == e.Path) dup = true;
                        if (dup) continue;
                        AppEntry entry = e;
                        AddResult(entry, e.IsUrl ? "Ссылка" : FolderOf(e.Path), 0, delegate { RunEntry(entry); }, e.IsUrl ? "\uE774" : null);
                        seed++;
                    }
                }
            }
            else
            {
                _hint.Visibility = Visibility.Collapsed;
                string q = query.ToLowerInvariant();
                string expanded = query;
                if (expanded == "~" || expanded.StartsWith("~\\") || expanded.StartsWith("~/")) expanded = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + expanded.Substring(1);
                bool looksPath = expanded.IndexOf('\\') >= 0 || expanded.IndexOf('/') >= 0 && expanded.Length > 2;
                bool exists = false;
                try { exists = File.Exists(expanded) || Directory.Exists(expanded); } catch { }
                if (exists)
                {
                    string target = expanded;
                    AddResult(new AppEntry { Name = Path.GetFileName(target.TrimEnd('\\')), Path = target, Lower = "" }, "Открыть путь", 1000,
                        delegate { OpenTarget(target, target); }, Directory.Exists(target) ? "\uE8B7" : "\uE8A5", "\uE721");
                }

                string[] tokens = q.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                List<KeyValuePair<int, AppEntry>> scored = new List<KeyValuePair<int, AppEntry>>();
                foreach (AppEntry e in _entries)
                {
                    int score = 0;
                    bool all = true;
                    foreach (string tok in tokens)
                    {
                        if (e.Lower.Contains(tok)) score += 6;
                        else if (e.Path.ToLowerInvariant().Contains(tok)) score += 1;
                        else { all = false; break; }
                    }
                    if (!all) continue;
                    if (e.Lower == q) score += 100;
                    else if (e.Lower.StartsWith(q)) score += 50;
                    foreach (string tok in tokens) if (e.Lower.StartsWith(tok)) score += 20;
                    scored.Add(new KeyValuePair<int, AppEntry>(score, e));
                }
                scored.Sort(delegate(KeyValuePair<int, AppEntry> a, KeyValuePair<int, AppEntry> b)
                {
                    int c = b.Key.CompareTo(a.Key);
                    if (c != 0) return c;
                    return string.Compare(a.Value.Name, b.Value.Name, StringComparison.CurrentCultureIgnoreCase);
                });
                int count = 0;
                foreach (KeyValuePair<int, AppEntry> pair in scored)
                {
                    if (count >= 12) break;
                    AppEntry entry = pair.Value;
                    AddResult(entry, FolderOf(entry.Path), 0, delegate { RunEntry(entry); }, entry.IsUrl ? "\uE774" : null);
                    count++;
                }

                // web search row
                string webQuery = query;
                ResultRow web = AddResult(new AppEntry { Name = "Найти в интернете: «" + webQuery + "»", Path = "", Lower = "" }, "Google", 0, delegate
                {
                    OpenUrl("https://www.google.com/search?q=" + Uri.EscapeDataString(webQuery));
                    _w.CloseAfterAction();
                }, "\uE774");
                if (web != null) web.Control.Child.Opacity = 0.85;
                if (_rows.Count == 1) _hint.Visibility = Visibility.Visible;
                _hint.Text = _rows.Count == 1 ? "Ничего не найдено среди приложений. Enter откроет поиск в браузере." : "";
            }
            Select(0);
        }

        private static string FolderOf(string path)
        {
            try { return Path.GetDirectoryName(path); } catch { return ""; }
        }

        private ResultRow AddResult(AppEntry e, string sub, int score, Action run, string glyph, string glyphOverride = null)
        {
            Clickable c = new Clickable();
            c.CornerRadius = new CornerRadius(11);
            c.Padding = new Thickness(10, 7, 10, 7);
            c.HorizontalAlignment = HorizontalAlignment.Stretch;
            c.Margin = new Thickness(0, 1, 6, 1);
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border iconBox = new Border();
            iconBox.Width = 32; iconBox.Height = 32; iconBox.CornerRadius = new CornerRadius(9);
            iconBox.Background = ThemeManager.Card;
            ImageSource img = e.IsUrl ? null : IconHelper.Get(e.Path);
            if (img != null)
            {
                Image im = new Image();
                im.Source = img; im.Width = 20; im.Height = 20;
                im.HorizontalAlignment = HorizontalAlignment.Center; im.VerticalAlignment = VerticalAlignment.Center;
                RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                iconBox.Child = im;
            }
            else
            {
                TextBlock gi = Ui.Icon(glyph ?? e.Name.Substring(0, 1).ToUpperInvariant(), glyph != null ? 14 : 13, glyph != null ? ThemeManager.Accent : ThemeManager.Text);
                if (glyph == null) { gi.FontFamily = Ui.Family; gi.FontWeight = FontWeights.SemiBold; }
                iconBox.Child = gi;
            }
            g.Children.Add(iconBox);

            StackPanel texts = Ui.Col();
            texts.Margin = new Thickness(11, 0, 8, 0);
            texts.VerticalAlignment = VerticalAlignment.Center;
            TextBlock title = Ui.T(e.Name, 14, ThemeManager.Text, FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.HorizontalAlignment = HorizontalAlignment.Stretch;
            TextBlock subT = Ui.T(sub, 11.5, ThemeManager.Faint);
            subT.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(title);
            if (!string.IsNullOrEmpty(sub)) texts.Children.Add(subT);
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            if (glyphOverride != null)
            {
                TextBlock go = Ui.Icon(glyphOverride, 12, ThemeManager.Faint);
                Grid.SetColumn(go, 2);
                g.Children.Add(go);
            }
            c.Child = g;
            ResultRow row = new ResultRow();
            row.Control = c; row.Hint = e.Path; row.Run = run;
            c.Clicked += delegate { run(); };

            _rows.Add(row);
            _list.Children.Add(c);
            return row;
        }

        private void Select(int index)
        {
            if (_rows.Count == 0) { _selected = -1; return; }
            if (index < 0) index = _rows.Count - 1;
            if (index >= _rows.Count) index = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].Control.NormalBg = (i == index) ? ThemeManager.Hover : null;
                _rows[i].Control.Refresh();
            }
            _selected = index;
            try { _rows[index].Control.BringIntoView(); } catch { }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down) { Select(_selected + 1); e.Handled = true; }
            else if (e.Key == Key.Up) { Select(_selected - 1); e.Handled = true; }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    if (_selected >= 0 && _selected < _rows.Count && !string.IsNullOrEmpty(_rows[_selected].Hint))
                        OpenFolder(_rows[_selected].Hint);
                    return;
                }
                if (_selected >= 0 && _selected < _rows.Count && _rows[_selected].Run != null) _rows[_selected].Run();
            }
            else if (e.Key == Key.Back && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                string text = _box.Text;
                int pos = _box.CaretIndex;
                if (pos > 0)
                {
                    int i = pos - 1;
                    if (i > 0 && char.IsWhiteSpace(text[i])) i--;
                    while (i > 0 && !char.IsWhiteSpace(text[i - 1])) i--;
                    _box.Text = text.Remove(i, pos - i);
                    _box.CaretIndex = i;
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (_box.Text.Length > 0) { _box.Text = ""; e.Handled = true; }
            }
        }

        private void RunEntry(AppEntry e)
        {
            OpenTarget(e.Path, e.Path);
        }

        private void OpenTarget(string path, string recentPath)
        {
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                AddRecent(recentPath);
                _w.CloseAfterAction();
            }
            catch (Exception ex)
            {
                _w.ShowToast("Не удалось открыть: " + ex.Message, "\uE7BA");
            }
        }

        private void OpenFolder(string path)
        {
            try
            {
                string target = path;
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    string t = IconHelper.ResolveShortcut(path);
                    if (!string.IsNullOrEmpty(t) && File.Exists(t)) target = t;
                }
                if (File.Exists(target) || Directory.Exists(target))
                    Process.Start("explorer.exe", "/select,\"" + target + "\"");
                else
                    Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(path) + "\"");
                _w.CloseAfterAction();
            }
            catch { }
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private void AddRecent(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            _recent.Remove(path);
            _recent.Insert(0, path);
            while (_recent.Count > 10) _recent.RemoveAt(_recent.Count - 1);
            JsonStore.Save("search.json", _recent);
        }
    }
}
