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
    public class SettingsTab : ITab
    {
        private IslandWindow _w;
        private AppController _app;
        private Grid _root;
        private ScrollViewer _scroll;
        private StackPanel _content;
        private Border _liveSwatch;
        private TextBlock _liveTitle, _liveHex;
        private TextBlock _opacityLabel;

        private static readonly string[] Presets = new string[]
        {
            "#202022", "#4B4E5A", "#7C6CF0", "#4F8CFF", "#38BDF8", "#14B8A6", "#22C55E", "#84CC16",
            "#F59E0B", "#F97316", "#EF4444", "#EC4899", "#A855F7", "#64748B"
        };

        public SettingsTab(IslandWindow w, AppController app)
        {
            _w = w; _app = app;
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Ui.T("Настройки", 18, ThemeManager.Text, FontWeights.SemiBold));
            TextBlock ver = Ui.T("GlassPerch 1.0", 11.5, ThemeManager.Faint);
            ver.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ver, 1);
            header.Children.Add(ver);
            _root.Children.Add(header);

            _content = new StackPanel();
            _content.Margin = new Thickness(0, 0, 8, 0);
            _scroll = Ui.Scroll(_content);
            Grid.SetRow(_scroll, 2);
            _root.Children.Add(_scroll);

            ThemeManager.Changed += OnThemeChanged;
            Build(true);
        }

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { Rebuild(true); }
        public void OnDeactivated() { }

        public void Rebuild(bool keepScroll = false)
        {
            double offset = keepScroll ? _scroll.VerticalOffset : 0;
            Build(true);
            if (keepScroll)
            {
                System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(delegate { try { _scroll.ScrollToVerticalOffset(offset); } catch { } }), DispatcherPriority.Loaded);
            }
        }

        private void OnThemeChanged()
        {
            if (_liveSwatch == null) return;
            _liveSwatch.Background = new SolidColorBrush(ThemeManager.BaseColor);
            _liveTitle.Text = "Сейчас: " + ThemeManager.SourceLabel;
            _liveHex.Text = ThemeManager.ToHex(ThemeManager.BaseColor);
        }

        private void Build(bool rebuilding)
        {
            _content.Children.Clear();
            _liveSwatch = null; _liveTitle = null; _liveHex = null; _opacityLabel = null;
            AppSettings s = SettingsStore.Current;

            _content.Children.Add(BuildColorCard(s));
            _content.Children.Add(Gap(10));
            _content.Children.Add(BuildSectionsCard(s));
            _content.Children.Add(Gap(10));
            _content.Children.Add(BuildIslandCard(s));
            _content.Children.Add(Gap(10));
            _content.Children.Add(BuildDockCard(s));
            _content.Children.Add(Gap(10));
            _content.Children.Add(BuildAboutCard(s));
            _content.Children.Add(Gap(6));
        }

        private static Border Gap(double h)
        {
            Border b = new Border(); b.Height = h; b.Background = Brushes.Transparent; return b;
        }

        private static StackPanel CardHead(string title, string subtitle)
        {
            StackPanel sp = Ui.Col();
            sp.Children.Add(Ui.T(title, 15, ThemeManager.Text, FontWeights.SemiBold));
            if (!string.IsNullOrEmpty(subtitle))
            {
                TextBlock sub = Ui.T(subtitle, 12, ThemeManager.Faint, null, true);
                sub.Margin = new Thickness(0, 4, 0, 0);
                sp.Children.Add(sub);
            }
            return sp;
        }

        // ---------------- colour ----------------
        private Border BuildColorCard(AppSettings s)
        {
            StackPanel sp = Ui.Col();
            sp.Children.Add(CardHead("Цвет приложения", "Подложка острова и дока окрашивается в выбранный цвет. Идеальный вариант — цвет панели задач: он определяется автоматически и обновляется при изменении."));

            WrapPanel modes = new WrapPanel();
            modes.Margin = new Thickness(0, 12, 0, 0);
            modes.Children.Add(ModeCard("taskbar", s.ColorMode == "taskbar", "Цвет панели задач", "идеально", ThemeManager.ReadAccentColor(), delegate
            {
                s.ColorMode = "taskbar"; SettingsStore.Save(); _app.ApplyTheme();
                _w.ShowToast("Цвет следует за панелью задач", "\uE790");
                Rebuild(false);
            }));
            modes.Children.Add(ModeCard("accent", s.ColorMode == "accent", "Акцент Windows", null, ThemeManager.ReadAccentColor(), delegate
            {
                s.ColorMode = "accent"; SettingsStore.Save(); _app.ApplyTheme(); Rebuild(false);
            }));
            Color customPrev = ThemeManager.ParseHex(s.CustomColor, Colors.MediumPurple);
            modes.Children.Add(ModeCard("custom", s.ColorMode == "custom", "Свой цвет", null, customPrev, delegate
            {
                s.ColorMode = "custom"; SettingsStore.Save(); _app.ApplyTheme(); Rebuild(false);
            }));
            sp.Children.Add(modes);

            StackPanel modeBody = Ui.Col();
            modeBody.Margin = new Thickness(0, 12, 0, 0);
            if (s.ColorMode == "custom") BuildCustomColor(modeBody, s);
            else BuildLiveColorRow(modeBody, s);
            sp.Children.Add(modeBody);

            // opacity
            Grid op = new Grid();
            op.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            op.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            op.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            op.Margin = new Thickness(0, 14, 0, 0);
            TextBlock ol = Ui.T("Прозрачность подложки", 13, ThemeManager.SubText);
            op.Children.Add(ol);
            MiniSlider slider = new MiniSlider();
            slider.Value = Math.Max(0, Math.Min(1, (s.Opacity - 0.45) / 0.55));
            slider.Margin = new Thickness(0, 0, 12, 0);
            _opacityLabel = Ui.T(((int)Math.Round(s.Opacity * 100)) + "%", 12.5, ThemeManager.Text, FontWeights.SemiBold);
            _opacityLabel.TextAlignment = TextAlignment.Right;
            slider.ValueChanged += delegate(double v)
            {
                double opv = 0.45 + 0.55 * v;
                SettingsStore.Current.Opacity = opv;
                _opacityLabel.Text = ((int)Math.Round(opv * 100)) + "%";
                ThemeManager.RefreshFromSettings();
            };
            slider.DragCompleted += delegate { SettingsStore.Save(); };
            Grid.SetColumn(slider, 1);
            op.Children.Add(slider);
            Grid.SetColumn(_opacityLabel, 2);
            op.Children.Add(_opacityLabel);
            sp.Children.Add(op);

            return Ui.Card(sp, new Thickness(18, 16, 18, 16), 16);
        }

        private Border ModeCard(string id, bool selected, string title, string badge, Color preview, Action click)
        {
            Clickable c = new Clickable();
            c.CornerRadius = new CornerRadius(12);
            c.Padding = new Thickness(12, 9, 14, 9);
            c.Margin = new Thickness(0, 0, 8, 6);
            c.NormalBg = selected ? ThemeManager.AccentSoft : ThemeManager.Card;
            c.HoverBg = selected ? ThemeManager.AccentSoft : ThemeManager.Hover;
            StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal;
            Border sw = new Border();
            sw.Width = 16; sw.Height = 16; sw.CornerRadius = new CornerRadius(8);
            sw.Background = new SolidColorBrush(preview);
            sw.BorderBrush = ThemeManager.PanelBorder; sw.BorderThickness = new Thickness(1);
            sw.Margin = new Thickness(0, 0, 9, 0);
            sw.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(sw);
            row.Children.Add(Ui.T(title, 13, ThemeManager.Text, selected ? FontWeights.SemiBold : FontWeights.Normal));
            if (!string.IsNullOrEmpty(badge))
            {
                Border b = new Border();
                b.CornerRadius = new CornerRadius(7);
                b.Background = ThemeManager.Accent;
                b.Padding = new Thickness(6, 1, 6, 2);
                b.Margin = new Thickness(8, 0, 0, 0);
                b.VerticalAlignment = VerticalAlignment.Center;
                b.Child = Ui.T(badge, 10, ThemeManager.OnAccent, FontWeights.Bold);
                row.Children.Add(b);
            }
            c.Child = row;
            c.Clicked += click;
            Border outer = new Border();
            outer.CornerRadius = new CornerRadius(12);
            outer.BorderThickness = new Thickness(1.5);
            outer.BorderBrush = selected ? ThemeManager.Accent : Brushes.Transparent;
            outer.Child = c;
            outer.Margin = new Thickness(0, 0, 2, 2);
            return outer;
        }

        private void BuildLiveColorRow(StackPanel parent, AppSettings s)
        {
            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Background = ThemeManager.Card;
            card.Padding = new Thickness(12, 10, 12, 10);
            StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal;
            _liveSwatch = new Border();
            _liveSwatch.Width = 38; _liveSwatch.Height = 38; _liveSwatch.CornerRadius = new CornerRadius(11);
            _liveSwatch.Background = new SolidColorBrush(ThemeManager.BaseColor);
            _liveSwatch.BorderBrush = ThemeManager.PanelBorder; _liveSwatch.BorderThickness = new Thickness(1);
            _liveSwatch.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(_liveSwatch);
            StackPanel texts = Ui.Col();
            _liveTitle = Ui.T("Сейчас: " + ThemeManager.SourceLabel, 13, ThemeManager.Text, FontWeights.SemiBold);
            _liveHex = Ui.T(ThemeManager.ToHex(ThemeManager.BaseColor), 12, ThemeManager.SubText);
            _liveHex.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(_liveTitle);
            texts.Children.Add(_liveHex);
            row.Children.Add(texts);
            card.Child = row;
            parent.Children.Add(card);

            string note = s.ColorMode == "taskbar"
                ? "Цвет берётся напрямую с панели задач (при перекрытии полноэкранным окном — из темы Windows) и проверяется каждые 2,5 секунды."
                : "Это акцентный цвет из «Параметры → Персонализация → Цвета». Он меняется вместе с темой Windows.";
            TextBlock nt = Ui.T(note, 11.5, ThemeManager.Faint, null, true);
            nt.Margin = new Thickness(2, 7, 0, 0);
            parent.Children.Add(nt);
        }

        private void BuildCustomColor(StackPanel parent, AppSettings s)
        {
            WrapPanel swatches = new WrapPanel();
            swatches.Margin = new Thickness(0, 0, 0, 10);
            string cur = (s.CustomColor ?? "").ToUpperInvariant();
            foreach (string hex in Presets)
            {
                string h = hex;
                Color col = ThemeManager.ParseHex(hex, Colors.Gray);
                bool sel = string.Equals(cur, hex, StringComparison.OrdinalIgnoreCase);
                Clickable c = new Clickable();
                c.Width = 30; c.Height = 30; c.CornerRadius = new CornerRadius(15);
                c.Margin = new Thickness(0, 0, 7, 7);
                c.NormalBg = new SolidColorBrush(col);
                c.HoverBg = new SolidColorBrush(col);
                c.HoverOpacity = 0.8;
                c.ToolTip = hex;
                Border ring = new Border();
                ring.CornerRadius = new CornerRadius(15);
                ring.BorderThickness = new Thickness(2);
                ring.BorderBrush = sel ? ThemeManager.Text : Brushes.Transparent;
                c.Child = ring;
                c.Clicked += delegate
                {
                    s.CustomColor = h; s.ColorMode = "custom";
                    SettingsStore.Save(); _app.ApplyTheme(); Rebuild(true);
                };
                swatches.Children.Add(c);
            }
            parent.Children.Add(swatches);

            StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal;
            InputBox hexInput = Ui.Input("#RRGGBB", 13);
            hexInput.Width = 118;
            hexInput.Margin = new Thickness(0, 0, 8, 0);
            hexInput.Box.Text = s.CustomColor;
            Action applyHex = delegate
            {
                string raw = hexInput.Box.Text.Trim();
                if (!raw.StartsWith("#")) raw = "#" + raw;
                Color col = ThemeManager.ParseHex(raw, Colors.Transparent);
                if (col.A == 0) { _w.ShowToast("Неверный формат цвета. Пример: #7C6CF0", "\uE7BA"); return; }
                s.CustomColor = ThemeManager.ToHex(col).ToUpperInvariant(); s.ColorMode = "custom";
                SettingsStore.Save(); _app.ApplyTheme(); Rebuild(true);
            };
            hexInput.Box.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; applyHex(); } };
            row.Children.Add(hexInput);
            Clickable applyBtn = Ui.Button("Применить", delegate { applyHex(); }, true, null, 12);
            applyBtn.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(applyBtn);
            Clickable pickBtn = Ui.Button("Выбрать цвет…", delegate { OpenColorDialog(s); }, false, "\uE790", 12);
            row.Children.Add(pickBtn);
            parent.Children.Add(row);
            TextBlock nt = Ui.T("Выберите готовый оттенок, введите HEX-код или откройте системный выбор цвета.", 11.5, ThemeManager.Faint);
            nt.Margin = new Thickness(2, 8, 0, 0);
            parent.Children.Add(nt);
        }

        private void OpenColorDialog(AppSettings s)
        {
            try
            {
                using (System.Windows.Forms.ColorDialog dlg = new System.Windows.Forms.ColorDialog())
                {
                    Color c = ThemeManager.ParseHex(s.CustomColor, Color.FromRgb(0x7C, 0x6C, 0xF0));
                    dlg.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
                    dlg.FullOpen = true;
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        s.CustomColor = string.Format("#{0:X2}{1:X2}{2:X2}", dlg.Color.R, dlg.Color.G, dlg.Color.B);
                        s.ColorMode = "custom";
                        SettingsStore.Save(); _app.ApplyTheme(); Rebuild(true);
                    }
                }
            }
            catch { }
        }

        // ---------------- sections ----------------
        private Border BuildSectionsCard(AppSettings s)
        {
            StackPanel sp = Ui.Col();
            sp.Children.Add(CardHead("Пункты в острове", "Отключённые пункты исчезают из верхней панели вкладок. Настройки остаются доступны всегда."));

            WrapPanel wrap = new WrapPanel();
            wrap.Margin = new Thickness(0, 10, 0, 0);
            foreach (SectionDef def in Sections.Defs)
            {
                if (def.Id == "settings") continue;
                SectionDef d = def;
                Border cell = new Border();
                cell.Width = 252;
                cell.Margin = new Thickness(0, 0, 4, 0);
                StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal;
                TextBlock ic = Ui.Icon(d.Glyph, 13, SettingsStore.IsSectionEnabled(d.Id) ? ThemeManager.Accent : ThemeManager.Faint);
                ic.Margin = new Thickness(8, 0, 3, 0);
                ic.Width = 16;
                row.Children.Add(ic);
                row.Children.Add(Ui.Check(d.Title, SettingsStore.IsSectionEnabled(d.Id), delegate(bool val)
                {
                    SettingsStore.SetSectionEnabled(d.Id, val);
                    if (!AnySectionEnabled())
                    {
                        SettingsStore.SetSectionEnabled(d.Id, true);
                        _w.ShowToast("Оставьте хотя бы один пункт", "\uE7BA");
                        Rebuild(true);
                        return;
                    }
                    _w.RefreshTabs();
                    _app.OnSectionsChanged();
                    Rebuild(true);
                }));
                cell.Child = row;
                wrap.Children.Add(cell);
            }
            sp.Children.Add(wrap);

            Clickable all = Ui.Button("Включить все пункты", delegate
            {
                foreach (SectionDef d in Sections.Defs) SettingsStore.SetSectionEnabled(d.Id, true);
                SettingsStore.Save();
                _w.RefreshTabs();
                _app.OnSectionsChanged();
                Rebuild(true);
            }, false, null, 12);
            all.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(all);

            return Ui.Card(sp, new Thickness(18, 16, 18, 14), 16);
        }

        private static bool AnySectionEnabled()
        {
            foreach (SectionDef d in Sections.Defs) if (d.Id != "settings" && SettingsStore.IsSectionEnabled(d.Id)) return true;
            return false;
        }

        // ---------------- island ----------------
        private Border BuildIslandCard(AppSettings s)
        {
            StackPanel sp = Ui.Col();
            sp.Children.Add(CardHead("Остров", null));
            StackPanel opts = Ui.Col();
            opts.Margin = new Thickness(-8, 8, 0, 0);
            opts.Children.Add(Ui.Check("Разворачивать при наведении курсора (иначе — по клику)", s.ExpandOnHover, delegate(bool v)
            {
                s.ExpandOnHover = v; SettingsStore.Save(); _w.ApplySettings();
            }));
            opts.Children.Add(Ui.Check("Показывать дату в свёрнутом виде", s.ShowDateInPill, delegate(bool v)
            {
                s.ShowDateInPill = v; SettingsStore.Save(); _w.ApplySettings();
            }));
            opts.Children.Add(Ui.Check("24-часовой формат часов", s.Clock24, delegate(bool v)
            {
                s.Clock24 = v; SettingsStore.Save(); _w.ApplySettings();
            }));
            opts.Children.Add(Ui.Check("Показывать секунды в свёрнутом виде", s.ShowSeconds, delegate(bool v)
            {
                s.ShowSeconds = v; SettingsStore.Save(); _w.ApplySettings();
            }));
            opts.Children.Add(Ui.Check("Запускать при входе в Windows", s.StartWithWindows, delegate(bool v)
            {
                s.StartWithWindows = v; SettingsStore.Save(); SettingsStore.ApplyStartup(v);
            }));
            sp.Children.Add(opts);
            TextBlock note = Ui.T("Ctrl+Shift+Space — открыть или закрыть остров с клавиатуры.", 11.5, ThemeManager.Faint);
            note.Margin = new Thickness(2, 6, 0, 0);
            sp.Children.Add(note);
            return Ui.Card(sp, new Thickness(18, 16, 18, 14), 16);
        }

        // ---------------- dock ----------------
        private Border BuildDockCard(AppSettings s)
        {
            StackPanel sp = Ui.Col();
            sp.Children.Add(CardHead("Док", "Стеклянная панель внизу, вверху или сбоку экрана вместо панели задач Windows: закреплённые и открытые приложения, часы и заряд."));
            StackPanel opts = Ui.Col();
            opts.Margin = new Thickness(-8, 8, 0, 0);
            opts.Children.Add(Ui.Check("Включить док (замена панели задач)", s.DockEnabled, delegate(bool v)
            {
                s.DockEnabled = v; SettingsStore.Save(); _app.UpdateDock(); Rebuild(true);
            }));
            opts.Children.Add(Ui.Check("Скрыть панель задач Windows, пока док включён", s.DockReplaceTaskbar, delegate(bool v)
            {
                s.DockReplaceTaskbar = v; SettingsStore.Save(); _app.UpdateDock(); Rebuild(true);
            }));
            sp.Children.Add(opts);

            StackPanel posRow = new StackPanel();
            posRow.Orientation = Orientation.Horizontal;
            posRow.Margin = new Thickness(2, 10, 0, 2);
            TextBlock plbl = Ui.T("Положение дока", 13, ThemeManager.SubText);
            plbl.Margin = new Thickness(0, 0, 12, 0);
            plbl.VerticalAlignment = VerticalAlignment.Center;
            posRow.Children.Add(plbl);
            string[] posIds = new string[] { "bottom", "top", "left", "right" };
            string[] posTitles = new string[] { "Снизу", "Сверху", "Слева", "Справа" };
            for (int pi = 0; pi < posIds.Length; pi++)
            {
                string pos = posIds[pi];
                bool sel = s.DockPosition == pos;
                Clickable pill = new Clickable();
                pill.CornerRadius = new CornerRadius(10);
                pill.Padding = new Thickness(12, 6, 12, 6);
                pill.NormalBg = sel ? ThemeManager.AccentSoft : ThemeManager.Card;
                pill.HoverBg = sel ? ThemeManager.AccentSoft : ThemeManager.Hover;
                pill.Margin = new Thickness(0, 0, 6, 0);
                pill.Child = Ui.T(posTitles[pi], 12.5, ThemeManager.Text, sel ? (FontWeight?)FontWeights.SemiBold : FontWeights.Normal);
                pill.Clicked += delegate
                {
                    s.DockPosition = pos;
                    s.DockOnTop = pos == "top";
                    SettingsStore.Save();
                    _app.UpdateDock();
                    Rebuild(true);
                };
                posRow.Children.Add(pill);
            }
            sp.Children.Add(posRow);

            TextBlock pl = Ui.T("Закреплённые программы", 12.5, ThemeManager.SubText, FontWeights.SemiBold);
            pl.Margin = new Thickness(2, 8, 0, 4);
            sp.Children.Add(pl);

            StackPanel pins = Ui.Col();
            foreach (string raw in s.PinnedApps)
            {
                string target = raw;
                string label = DockItem.LabelFor(target);
                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Margin = new Thickness(0, 1, 0, 1);
                ImageSource img = IconHelper.Get(target);
                if (img != null)
                {
                    Image im = new Image(); im.Source = img; im.Width = 18; im.Height = 18; im.Margin = new Thickness(2, 0, 10, 0);
                    RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                    row.Children.Add(im);
                }
                else
                {
                    TextBlock gi = Ui.Icon(target.StartsWith("ms-settings") ? "\uE713" : "\uE7C3", 13, ThemeManager.SubText);
                    gi.Margin = new Thickness(3, 0, 12, 0); gi.Width = 15;
                    row.Children.Add(gi);
                }
                StackPanel texts = Ui.Col(); texts.VerticalAlignment = VerticalAlignment.Center;
                texts.Children.Add(Ui.T(label, 13, ThemeManager.Text, FontWeights.Medium));
                TextBlock sub = Ui.T(target, 10.5, ThemeManager.Faint);
                sub.TextTrimming = TextTrimming.CharacterEllipsis;
                sub.MaxWidth = 460;
                texts.Children.Add(sub);
                Grid.SetColumn(texts, 1);
                row.Children.Add(texts);
                Clickable del = Ui.IconButton("\uE74D", "Открепить", delegate
                {
                    s.PinnedApps.Remove(target); SettingsStore.Save(); _app.UpdateDock(); Rebuild(true);
                }, 30, 13, null, ThemeManager.SubText);
                Grid.SetColumn(del, 2);
                row.Children.Add(del);
                pins.Children.Add(row);
            }
            if (s.PinnedApps.Count == 0)
            {
                TextBlock empty = Ui.T("Список пуст — добавьте программы, которые всегда должны быть под рукой.", 12, ThemeManager.Faint);
                empty.Margin = new Thickness(2, 4, 0, 4);
                pins.Children.Add(empty);
            }
            sp.Children.Add(pins);

            Clickable add = Ui.Button("Добавить программу…", delegate { AddProgramDialog(s); }, false, "\uE710", 12);
            add.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(add);
            TextBlock note = Ui.T("Клик по значку открывает или сворачивает окно, правый клик — меню. Win+1…9 запускают закреплённые приложения. Если скрыть панель задач, при выходе или отключении дока она вернётся автоматически.", 11.5, ThemeManager.Faint, null, true);
            note.Margin = new Thickness(2, 8, 0, 0);
            sp.Children.Add(note);
            return Ui.Card(sp, new Thickness(18, 16, 18, 14), 16);
        }

        private void AddProgramDialog(AppSettings s)
        {
            System.Windows.Forms.OpenFileDialog dlg = new System.Windows.Forms.OpenFileDialog();
            dlg.Title = "Добавить программу в док";
            dlg.Filter = "Программы и ярлыки|*.exe;*.lnk;*.bat;*.cmd|Все файлы|*.*";
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                string path = dlg.FileName;
                if (!s.PinnedApps.Contains(path))
                {
                    s.PinnedApps.Add(path);
                    SettingsStore.Save();
                    _app.UpdateDock();
                    Rebuild(true);
                }
            }
        }

        // ---------------- about ----------------
        private Border BuildAboutCard(AppSettings s)
        {
            StackPanel sp = Ui.Col();
            sp.Children.Add(CardHead("Данные и о программе", null));
            TextBlock path = Ui.T("Папка данных: " + AppPaths.DataDir, 12, ThemeManager.SubText, null, true);
            path.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(path);
            TextBlock about = Ui.T("Заметки, задачи, напоминания, история буфера и настройки хранятся только на этом компьютере.", 11.5, ThemeManager.Faint);
            about.Margin = new Thickness(0, 4, 0, 10);
            sp.Children.Add(about);
            StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal;
            Clickable open = Ui.Button("Открыть папку данных", delegate
            {
                try { Process.Start("explorer.exe", "\"" + AppPaths.DataDir + "\""); } catch { }
            }, false, "\uE8B7", 12);
            open.Margin = new Thickness(0, 0, 8, 0);
            btns.Children.Add(open);
            Clickable reset = Ui.Button("Сбросить настройки", delegate
            {
                AppSettings fresh = new AppSettings();
                fresh.FirstRunDone = true;
                fresh.PinnedApps = SettingsStore.DefaultPinned();
                bool oldStartup = s.StartWithWindows;
                SettingsStore.Current = fresh;
                SettingsStore.Save();
                if (oldStartup) SettingsStore.ApplyStartup(false);
                _app.ApplyTheme();
                _w.ApplySettings();
                _w.RefreshTabs();
                _app.UpdateDock();
                _w.ShowToast("Настройки сброшены", "\uE72C");
                Rebuild(false);
            }, false, "\uE72C", 12);
            btns.Children.Add(reset);
            sp.Children.Add(btns);
            return Ui.Card(sp, new Thickness(18, 16, 18, 16), 16);
        }
    }
}
