using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GlassPerch
{
    public class MusicTab : ITab
    {
        private IslandWindow _w;
        private MediaService _media;
        private MediaState _state = new MediaState();
        private DateTime _stateAt = DateTime.UtcNow;
        private double _duration;
        private bool _seeking;
        private bool _active;
        private DispatcherTimer _timer;
        private int _volTick;

        private Grid _root;
        private Grid _mainPanel;
        private StackPanel _emptyPanel;
        private Border _artBox;
        private TextBlock _title, _artist, _album, _source, _playGlyph, _curTime, _durTime;
        private StackPanel _dotsPanel;
        private MiniSlider _progress;
        private bool _updatingProgress;
        private List<KeyValuePair<string, string>> _sessionsShown = new List<KeyValuePair<string, string>>();
        private string _selectedShown = "";
        private string _artKeyShown = "";

        private MiniSlider _vol;
        private TextBlock _volLabel;
        private Clickable _muteBtn;
        private bool _muted;

        public MusicTab(IslandWindow w, MediaService media)
        {
            _w = w; _media = media;
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _root.Children.Add(Ui.T("Музыка", 18, ThemeManager.Text, FontWeights.SemiBold));

            Grid stage = new Grid();
            Grid.SetRow(stage, 2);
            _root.Children.Add(stage);

            // ---- empty state ----
            _emptyPanel = Ui.Col();
            _emptyPanel.VerticalAlignment = VerticalAlignment.Center;
            _emptyPanel.HorizontalAlignment = HorizontalAlignment.Center;
            Border iconWrap = new Border();
            iconWrap.Width = 104; iconWrap.Height = 104; iconWrap.CornerRadius = new CornerRadius(30);
            iconWrap.Background = ThemeManager.AccentSoft;
            iconWrap.HorizontalAlignment = HorizontalAlignment.Center;
            iconWrap.Child = Ui.Icon("\uE8D6", 44, ThemeManager.Accent);
            _emptyPanel.Children.Add(iconWrap);
            TextBlock et = Ui.T("Ничего не играет", 20, ThemeManager.Text, FontWeights.Bold);
            et.HorizontalAlignment = HorizontalAlignment.Center; et.Margin = new Thickness(0, 18, 0, 0);
            _emptyPanel.Children.Add(et);
            TextBlock es = Ui.T("Включите музыку или видео в любом приложении —\nтрек и обложка появятся здесь", 13, ThemeManager.SubText, null, true);
            es.TextAlignment = TextAlignment.Center; es.HorizontalAlignment = HorizontalAlignment.Center; es.Margin = new Thickness(0, 8, 0, 0);
            _emptyPanel.Children.Add(es);
            TextBlock eh = Ui.T("Spotify, браузеры, Media Player, AIMP и другие", 11.5, ThemeManager.Faint);
            eh.HorizontalAlignment = HorizontalAlignment.Center; eh.Margin = new Thickness(0, 14, 0, 0);
            _emptyPanel.Children.Add(eh);
            stage.Children.Add(_emptyPanel);

            // ---- now playing ----
            _mainPanel = new Grid();
            _mainPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _mainPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _mainPanel.Visibility = Visibility.Collapsed;
            stage.Children.Add(_mainPanel);

            _artBox = new Border();
            _artBox.Width = 164; _artBox.Height = 164; _artBox.CornerRadius = new CornerRadius(26);
            _artBox.VerticalAlignment = VerticalAlignment.Top;
            _artBox.Background = ThemeManager.AccentSoft;
            _artBox.Child = Ui.Icon("\uE8D6", 48, ThemeManager.Accent);
            _artBox.Effect = Ui.Shadow(24, 0.35, 6);
            _mainPanel.Children.Add(_artBox);

            StackPanel info = Ui.Col();
            info.Margin = new Thickness(24, 2, 0, 0);
            Grid.SetColumn(info, 1);
            _mainPanel.Children.Add(info);

            _title = Ui.T("", 23, ThemeManager.Text, FontWeights.Bold, true);
            _title.MaxHeight = 64;
            info.Children.Add(_title);
            _artist = Ui.T("", 15, ThemeManager.SubText);
            _artist.Margin = new Thickness(0, 5, 0, 0);
            info.Children.Add(_artist);
            _album = Ui.T("", 12, ThemeManager.Faint);
            _album.Margin = new Thickness(0, 2, 0, 0);
            info.Children.Add(_album);

            StackPanel srcRow = new StackPanel(); srcRow.Orientation = Orientation.Horizontal; srcRow.Margin = new Thickness(0, 9, 0, 0);
            TextBlock srcIcon = Ui.Icon("\uE8D6", 12, ThemeManager.Accent);
            srcIcon.Margin = new Thickness(0, 0, 6, 0);
            srcRow.Children.Add(srcIcon);
            _source = Ui.T("", 11.5, ThemeManager.SubText, FontWeights.SemiBold);
            srcRow.Children.Add(_source);
            _dotsPanel = new StackPanel(); _dotsPanel.Orientation = Orientation.Horizontal; _dotsPanel.Margin = new Thickness(10, 0, 0, 0);
            srcRow.Children.Add(_dotsPanel);
            info.Children.Add(srcRow);

            StackPanel controls = new StackPanel(); controls.Orientation = Orientation.Horizontal; controls.Margin = new Thickness(-8, 12, 0, 0);
            Clickable prev = Ui.IconButton("\uE892", "Предыдущий трек", delegate { _media.Previous(); }, 42, 17, null, ThemeManager.Text);
            controls.Children.Add(prev);
            Clickable play = new Clickable();
            play.Width = 54; play.Height = 54; play.CornerRadius = new CornerRadius(27);
            play.NormalBg = ThemeManager.Accent; play.HoverBg = ThemeManager.Accent; play.HoverOpacity = 0.85;
            play.Margin = new Thickness(6, 0, 6, 0);
            _playGlyph = Ui.Icon("\uE768", 20, ThemeManager.OnAccent);
            play.Child = _playGlyph;
            play.ToolTip = "Воспроизведение / пауза";
            play.Clicked += delegate { _media.TogglePlayPause(); };
            controls.Children.Add(play);
            Clickable next = Ui.IconButton("\uE893", "Следующий трек", delegate { _media.Next(); }, 42, 17, null, ThemeManager.Text);
            controls.Children.Add(next);
            info.Children.Add(controls);

            Grid prog = new Grid();
            prog.Margin = new Thickness(0, 10, 0, 0);
            prog.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            prog.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            prog.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            _curTime = Ui.T("0:00", 11.5, ThemeManager.SubText, FontWeights.SemiBold);
            prog.Children.Add(_curTime);
            _progress = new MiniSlider();
            _progress.Margin = new Thickness(6, 0, 6, 0);
            _progress.ValueChanged += delegate(double v)
            {
                if (_updatingProgress) return;
                _seeking = true;
                _curTime.Text = FormatTime(v * _duration);
            };
            _progress.DragCompleted += delegate
            {
                _seeking = false;
                _media.Seek(_progress.Value * _duration);
            };
            Grid.SetColumn(_progress, 1);
            prog.Children.Add(_progress);
            _durTime = Ui.T("0:00", 11.5, ThemeManager.SubText, FontWeights.SemiBold);
            _durTime.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(_durTime, 2);
            prog.Children.Add(_durTime);
            info.Children.Add(prog);

            // ---- volume bar ----
            StackPanel volRow = new StackPanel(); volRow.Orientation = Orientation.Horizontal;
            _muteBtn = new Clickable();
            _muteBtn.Width = 32; _muteBtn.Height = 32; _muteBtn.CornerRadius = new CornerRadius(9);
            _muteBtn.NormalBg = ThemeManager.Card; _muteBtn.HoverBg = ThemeManager.Hover;
            _muteBtn.Child = Ui.Icon("\uE767", 14, ThemeManager.Text);
            _muteBtn.Margin = new Thickness(0, 0, 10, 0);
            _muteBtn.ToolTip = "Выключить / включить звук";
            _muteBtn.Clicked += delegate
            {
                double v; bool m;
                if (VolumeService.TryGet(out v, out m)) { VolumeService.TrySetMute(!m); RefreshVolume(); }
            };
            volRow.Children.Add(_muteBtn);
            TextBlock vl = Ui.T("Громкость", 12, ThemeManager.SubText, FontWeights.SemiBold);
            vl.Margin = new Thickness(0, 0, 12, 0);
            volRow.Children.Add(vl);
            _vol = new MiniSlider();
            _vol.Width = 190;
            _vol.Margin = new Thickness(0, 0, 12, 0);
            _vol.ValueChanged += delegate(double v)
            {
                _volLabel.Text = ((int)Math.Round(v * 100)) + "%";
                VolumeService.TrySet(v);
                if (v > 0.001 && _muted) { VolumeService.TrySetMute(false); _muted = false; }
            };
            volRow.Children.Add(_vol);
            _volLabel = Ui.T("—", 12, ThemeManager.SubText, FontWeights.SemiBold);
            _volLabel.Width = 38;
            volRow.Children.Add(_volLabel);
            TextBlock vh = Ui.T("системная громкость", 11, ThemeManager.Faint);
            vh.Margin = new Thickness(14, 0, 0, 0);
            volRow.Children.Add(vh);
            Border volCard = Ui.Card(volRow, new Thickness(14, 9, 14, 9), 14);
            Grid.SetRow(volCard, 4);
            _root.Children.Add(volCard);

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(200);
            _timer.Tick += delegate { OnTick(); };
            _timer.Start();

            _media.Updated += OnMediaUpdated;
            OnMediaUpdated(_media.State);
        }

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { _active = true; ApplyState(_state); Diag.Log("music: refresh volume"); RefreshVolume(); Diag.Log("music: volume done"); }
        public void OnDeactivated() { _active = false; }

        private static string FormatTime(double sec)
        {
            if (double.IsNaN(sec) || sec < 0) sec = 0;
            int t = (int)Math.Floor(sec);
            int h = t / 3600, m = (t % 3600) / 60, s = t % 60;
            if (h > 0) return h + ":" + m.ToString("00") + ":" + s.ToString("00");
            return m + ":" + s.ToString("00");
        }

        private void OnMediaUpdated(MediaState s)
        {
            _state = s;
            _stateAt = DateTime.UtcNow;
            if (_active) ApplyState(s);
            else ApplyState(s); // cheap enough and keeps UI ready when switching tabs
        }

        private void ApplyState(MediaState s)
        {
            bool has = s.HasSession && (!string.IsNullOrEmpty(s.Title) || !string.IsNullOrEmpty(s.Artist));
            _emptyPanel.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            _mainPanel.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            if (!has) return;

            _title.Text = string.IsNullOrEmpty(s.Title) ? "Без названия" : s.Title;
            _artist.Text = string.IsNullOrEmpty(s.Artist) ? "Неизвестный исполнитель" : s.Artist;
            _album.Text = s.Album ?? "";
            _album.Visibility = string.IsNullOrEmpty(s.Album) ? Visibility.Collapsed : Visibility.Visible;
            _source.Text = s.Source;
            _playGlyph.Text = s.Playing ? "\uE769" : "\uE768";
            _duration = s.DurationSeconds;
            _durTime.Text = FormatTime(_duration);

            if (s.ArtKey != _artKeyShown)
            {
                _artKeyShown = s.ArtKey;
                BitmapImage bmp = MediaService.ImageFromBytes(s.Art);
                if (bmp != null)
                {
                    // Video thumbnails are 16:9 — show them as a wide card instead of centre-cropping to a square.
                    double ratio = bmp.PixelWidth / (double)Math.Max(1, bmp.PixelHeight);
                    if (ratio > 1.28)
                    {
                        _artBox.Width = 228; _artBox.Height = 128;
                        _artBox.CornerRadius = new CornerRadius(18);
                    }
                    else
                    {
                        _artBox.Width = 164; _artBox.Height = 164;
                        _artBox.CornerRadius = new CornerRadius(26);
                    }
                    ImageBrush brush = new ImageBrush(bmp);
                    brush.Stretch = Stretch.UniformToFill;
                    _artBox.Background = brush;
                    _artBox.Child = null;
                }
                else
                {
                    _artBox.Width = 164; _artBox.Height = 164;
                    _artBox.CornerRadius = new CornerRadius(26);
                    _artBox.Background = ThemeManager.AccentSoft;
                    _artBox.Child = Ui.Icon("\uE8D6", 48, ThemeManager.Accent);
                }
            }

            RebuildSessions(s);
            UpdateProgressVisual();
        }

        private void RebuildSessions(MediaState s)
        {
            bool same = _sessionsShown.Count == s.Sessions.Count && _selectedShown == s.SelectedApp;
            if (same)
            {
                for (int i = 0; i < s.Sessions.Count; i++)
                    if (_sessionsShown[i].Key != s.Sessions[i].Key) { same = false; break; }
            }
            if (same) return;
            _sessionsShown = new List<KeyValuePair<string, string>>(s.Sessions);
            _selectedShown = s.SelectedApp;
            _dotsPanel.Children.Clear();
            if (s.Sessions.Count <= 1) return;
            foreach (KeyValuePair<string, string> session in s.Sessions)
            {
                string aumid = session.Key;
                bool sel = aumid == s.SelectedApp;
                Clickable dot = new Clickable();
                dot.Height = 8; dot.Width = sel ? 18 : 8;
                dot.CornerRadius = new CornerRadius(4);
                dot.NormalBg = sel ? ThemeManager.Accent : ThemeManager.Divider;
                dot.HoverOpacity = 0.8;
                dot.Margin = new Thickness(0, 0, 5, 0);
                dot.ToolTip = session.Value;
                dot.Clicked += delegate { _media.SelectSession(aumid); };
                _dotsPanel.Children.Add(dot);
            }
        }

        private void UpdateProgressVisual()
        {
            if (_seeking) return;
            double pos = _state.PositionSeconds;
            if (_state.Playing) pos += (DateTime.UtcNow - _stateAt).TotalSeconds;
            if (_duration > 0) pos = Math.Max(0, Math.Min(_duration, pos));
            _updatingProgress = true;
            _progress.Value = _duration > 0 ? pos / _duration : 0;
            _updatingProgress = false;
            _curTime.Text = FormatTime(pos);
        }

        private void OnTick()
        {
            if (!_active) return;
            if (_mainPanel.Visibility == Visibility.Visible && _state.Playing) UpdateProgressVisual();
            _volTick++;
            if (_volTick % 6 == 0 && !_vol.IsMouseCaptured) RefreshVolume();
        }

        private void RefreshVolume()
        {
            double v; bool muted;
            if (!VolumeService.TryGet(out v, out muted)) { _volLabel.Text = "—"; return; }
            _muted = muted;
            _vol.Value = v;
            _volLabel.Text = ((int)Math.Round(v * 100)) + "%";
            _muteBtn.Child = Ui.Icon(muted ? "\uE74F" : "\uE767", 14, muted ? ThemeManager.Danger : ThemeManager.Text);
        }
    }
}
