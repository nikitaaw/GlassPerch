using System;
using System.Diagnostics;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace GlassPerch
{
    public class ControlsTab : ITab
    {
        private IslandWindow _w;
        private Grid _root;
        private MiniSlider _vol;
        private TextBlock _volLabel;
        private Clickable _muteBtn;
        private bool _muted;
        private DispatcherTimer _timer;
        private bool _active;

        private Border _brightCard;
        private MiniSlider _bright;
        private TextBlock _brightLabel;
        private bool _brightSupported = false;
        private bool _brightChecked = false;

        public ControlsTab(IslandWindow w)
        {
            _w = w;
            _root = new Grid();
            _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Ui.T("Быстрые действия", 18, ThemeManager.Text, FontWeights.SemiBold));
            Grid.SetRow(header, 0);
            _root.Children.Add(header);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(body, 2);
            _root.Children.Add(body);

            // ---- left: volume + brightness ----
            StackPanel left = Ui.Col();
            body.Children.Add(left);

            StackPanel volPanel = Ui.Col();
            StackPanel volHead = new StackPanel(); volHead.Orientation = Orientation.Horizontal;
            volHead.Children.Add(Ui.Icon("\uE767", 14, ThemeManager.SubText));
            TextBlock vh = Ui.T("Звук", 14, ThemeManager.Text, FontWeights.SemiBold);
            vh.Margin = new Thickness(8, 0, 0, 0);
            volHead.Children.Add(vh);
            volPanel.Children.Add(volHead);

            Grid volRow = new Grid();
            volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            volRow.Margin = new Thickness(0, 12, 0, 0);
            _muteBtn = new Clickable();
            _muteBtn.Width = 38; _muteBtn.Height = 38; _muteBtn.CornerRadius = new CornerRadius(11);
            _muteBtn.NormalBg = ThemeManager.Card; _muteBtn.HoverBg = ThemeManager.Hover;
            _muteBtn.Child = Ui.Icon("\uE767", 16, ThemeManager.Text);
            _muteBtn.ToolTip = "Выключить / включить звук";
            _muteBtn.Margin = new Thickness(0, 0, 10, 0);
            _muteBtn.Clicked += delegate { ToggleMute(); };
            volRow.Children.Add(_muteBtn);
            _vol = new MiniSlider();
            _vol.Value = 0.5;
            _vol.Margin = new Thickness(0, 0, 10, 0);
            _vol.ValueChanged += delegate(double v)
            {
                _volLabel.Text = ((int)Math.Round(v * 100)) + "%";
                VolumeService.TrySet(v);
                if (v > 0.001 && _muted) { VolumeService.TrySetMute(false); _muted = false; UpdateMuteIcon(); }
            };
            Grid.SetColumn(_vol, 1);
            volRow.Children.Add(_vol);
            _volLabel = Ui.T("—", 12.5, ThemeManager.SubText, FontWeights.SemiBold);
            _volLabel.Width = 38;
            _volLabel.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(_volLabel, 2);
            volRow.Children.Add(_volLabel);
            volPanel.Children.Add(volRow);
            TextBlock vhint = Ui.T("Системная громкость", 11.5, ThemeManager.Faint);
            vhint.Margin = new Thickness(0, 8, 0, 0);
            volPanel.Children.Add(vhint);
            left.Children.Add(Ui.Card(volPanel, new Thickness(16), 16));

            StackPanel brightPanel = Ui.Col();
            StackPanel bHead = new StackPanel(); bHead.Orientation = Orientation.Horizontal;
            bHead.Children.Add(Ui.Icon("\uE706", 14, ThemeManager.SubText));
            TextBlock bh = Ui.T("Яркость", 14, ThemeManager.Text, FontWeights.SemiBold);
            bh.Margin = new Thickness(8, 0, 0, 0);
            bHead.Children.Add(bh);
            brightPanel.Children.Add(bHead);
            _bright = new MiniSlider();
            _bright.Value = 0.6;
            _bright.Margin = new Thickness(0, 14, 0, 0);
            _bright.ValueChanged += delegate(double v) { _brightLabel.Text = ((int)Math.Round(v * 100)) + "%"; };
            _bright.DragCompleted += delegate { int val = (int)Math.Round(_bright.Value * 100); Task.Run(delegate { SetBrightness(val); }); };
            brightPanel.Children.Add(_bright);
            TextBlock bHint = Ui.T("Яркость экрана", 11.5, ThemeManager.Faint);
            bHint.Margin = new Thickness(0, 8, 0, 0);
            brightPanel.Children.Add(bHint);
            _brightLabel = Ui.T("—", 12.5, ThemeManager.SubText, FontWeights.SemiBold);
            _brightLabel.HorizontalAlignment = HorizontalAlignment.Right;
            _brightLabel.Margin = new Thickness(0, -18, 0, 0);
            brightPanel.Children.Add(_brightLabel);
            _brightCard = Ui.Card(brightPanel, new Thickness(16), 16);
            _brightCard.Margin = new Thickness(0, 10, 0, 0);
            _brightCard.Visibility = Visibility.Collapsed;
            left.Children.Add(_brightCard);

            // ---- right: tiles ----
            UniformGrid tiles = new UniformGrid();
            tiles.Columns = 2;
            string[][] defs = new string[][]
            {
                new string[] { "Wi-Fi", "\uE701", "ms-settings:network-wifi" },
                new string[] { "Bluetooth", "\uE702", "ms-settings:bluetooth" },
                new string[] { "Звук", "\uE767", "ms-settings:sound" },
                new string[] { "Дисплей", "\uE7F4", "ms-settings:display" },
                new string[] { "Ночной свет", "\uE706", "ms-settings:nightlight" },
                new string[] { "Проецирование", "\uE7F4", "ms-settings:project" },
                new string[] { "Питание", "\uE945", "ms-settings:powersleep" },
                new string[] { "Блокировка", "\uE72E", "lock" }
            };
            foreach (string[] d in defs)
            {
                string target = d[2];
                Clickable tile = new Clickable();
                tile.CornerRadius = new CornerRadius(15);
                tile.NormalBg = ThemeManager.Card;
                tile.HoverBg = ThemeManager.Hover;
                tile.Margin = new Thickness(4);
                tile.MinHeight = 74;
                StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal; sp.HorizontalAlignment = HorizontalAlignment.Center; sp.VerticalAlignment = VerticalAlignment.Center;
                Border ib = new Border();
                ib.Width = 36; ib.Height = 36; ib.CornerRadius = new CornerRadius(11); ib.Background = ThemeManager.AccentSoft;
                ib.Child = Ui.Icon(d[1], 16, ThemeManager.Accent);
                ib.Margin = new Thickness(0, 0, 10, 0);
                sp.Children.Add(ib);
                sp.Children.Add(Ui.T(d[0], 13, ThemeManager.Text, FontWeights.SemiBold));
                tile.Child = sp;
                tile.Clicked += delegate
                {
                    if (target == "lock") { Native.LockWorkStation(); return; }
                    try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
                    _w.CloseAfterAction();
                };
                tiles.Children.Add(tile);
            }
            Grid.SetColumn(tiles, 2);
            body.Children.Add(tiles);

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(1.2);
            _timer.Tick += delegate { if (_active && !_vol.IsMouseCaptured) RefreshVolume(); };
            _timer.Start();
        }

        public FrameworkElement View { get { return _root; } }

        public void OnActivated()
        {
            _active = true;
            RefreshVolume();
            if (!_brightChecked)
            {
                _brightChecked = true;
                Task.Run(delegate
                {
                    int b = GetBrightness();
                    if (b >= 0)
                    {
                        System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _brightSupported = true;
                            _brightCard.Visibility = Visibility.Visible;
                            _bright.Value = b / 100.0;
                            _brightLabel.Text = b + "%";
                        }));
                    }
                });
            }
        }

        public void OnDeactivated() { _active = false; }

        private void RefreshVolume()
        {
            double v; bool muted;
            if (!VolumeService.TryGet(out v, out muted)) { _volLabel.Text = "—"; return; }
            _muted = muted;
            _vol.Value = v;
            _volLabel.Text = ((int)Math.Round(v * 100)) + "%";
            UpdateMuteIcon();
        }

        private void UpdateMuteIcon()
        {
            TextBlock ic = _muteBtn.Child as TextBlock;
            if (ic != null) ic.Text = _muted ? "\uE74F" : "\uE767";
            _muteBtn.Child = Ui.Icon(_muted ? "\uE74F" : "\uE767", 16, _muted ? ThemeManager.Danger : ThemeManager.Text);
        }

        private void ToggleMute()
        {
            double v; bool muted;
            if (VolumeService.TryGet(out v, out muted))
            {
                VolumeService.TrySetMute(!muted);
                RefreshVolume();
            }
        }

        private static int GetBrightness()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        object v = o["CurrentBrightness"];
                        if (v != null) return Convert.ToInt32(v);
                    }
                }
            }
            catch { }
            return -1;
        }

        private static void SetBrightness(int value)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        ManagementBaseObject inParams = o.GetMethodParameters("WmiSetBrightness");
                        inParams["Timeout"] = 1;
                        inParams["Brightness"] = (byte)value;
                        o.InvokeMethod("WmiSetBrightness", inParams, null);
                    }
                }
            }
            catch { }
        }
    }
}
