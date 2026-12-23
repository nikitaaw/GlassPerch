using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GlassPerch
{
    public class NotesTab : ITab
    {
        private IslandWindow _w;
        private Grid _root;
        private TextBox _box;
        private TextBlock _status;
        private DispatcherTimer _saveTimer;
        private string _path;
        private bool _loaded;
        private bool _dirty;

        public NotesTab(IslandWindow w)
        {
            _w = w;
            _path = AppPaths.DataFile("notes.txt");
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel left = Ui.Col();
            left.Children.Add(Ui.T("Заметки", 18, ThemeManager.Text, FontWeights.SemiBold));
            header.Children.Add(left);
            _status = Ui.T("", 12, ThemeManager.Faint);
            _status.HorizontalAlignment = HorizontalAlignment.Right;
            header.Children.Add(_status);
            _root.Children.Add(header);

            InputBox ib = Ui.Input("Пишите здесь… Заметка сохраняется сама", 14, true);
            _box = ib.Box;
            _box.VerticalAlignment = VerticalAlignment.Stretch;
            _box.MinHeight = 300;
            _box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _box.AcceptsReturn = true;
            _box.Padding = new Thickness(2);
            ib.Background = ThemeManager.Card;
            ib.BorderBrush = ThemeManager.CardBorder;
            ib.BorderThickness = new Thickness(1);
            ib.Padding = new Thickness(18);
            Grid.SetRow(ib, 2);
            _root.Children.Add(ib);

            try
            {
                if (File.Exists(_path)) _box.Text = File.ReadAllText(_path, Encoding.UTF8);
            }
            catch { }
            _loaded = true;
            if (_box.Text.Length > 0) _status.Text = "Сохранено";

            _saveTimer = new DispatcherTimer();
            _saveTimer.Interval = TimeSpan.FromMilliseconds(700);
            _saveTimer.Tick += delegate { _saveTimer.Stop(); Save(); };

            _box.TextChanged += delegate
            {
                if (!_loaded) return;
                _dirty = true;
                _status.Text = "Сохранение…";
                _saveTimer.Stop();
                _saveTimer.Start();
            };
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(_path, _box.Text, new UTF8Encoding(false));
                _dirty = false;
                _status.Text = "Сохранено в " + DateTime.Now.ToString("HH:mm");
            }
            catch { _status.Text = "Не удалось сохранить"; }
        }

        public FrameworkElement View { get { return _root; } }
        public void OnActivated() { _box.Focus(); }
        public void OnDeactivated() { if (_dirty) Save(); }
    }
}
