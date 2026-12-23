using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Xml;

namespace GlassPerch
{
    public class Clickable : Border
    {
        private bool _hover, _pressed;
        private Action _click;
        public Brush NormalBg;
        public Brush HoverBg;
        public double HoverOpacity = 1.0;
        public bool Disabled = false;

        public Clickable()
        {
            Cursor = Cursors.Hand;
            Background = Brushes.Transparent;
            Focusable = false;
            SnapsToDevicePixels = true;
            Loaded += delegate { ApplyState(); };
        }

        public event Action Clicked;

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true; ApplyState();
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false; _pressed = false; ApplyState();
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (Disabled) return;
            _pressed = true; CaptureMouse(); ApplyState();
            e.Handled = true;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (Disabled) return;
            bool was = _pressed;
            _pressed = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            ApplyState();
            if (was)
            {
                if (_click != null) _click();
                Action h = Clicked;
                if (h != null) h();
            }
            e.Handled = true;
        }

        public void Refresh() { ApplyState(); }
        public void CancelPress() { _pressed = false; if (IsMouseCaptured) ReleaseMouseCapture(); ApplyState(); }

        private void ApplyState()
        {
            if (Disabled) { Opacity = 0.4; Background = NormalBg ?? Brushes.Transparent; return; }
            Opacity = (_hover || _pressed) ? HoverOpacity : 1.0;
            if (_pressed) Background = HoverBg ?? ThemeManager.Hover;
            else if (_hover) Background = HoverBg ?? ThemeManager.Hover;
            else Background = NormalBg ?? Brushes.Transparent;
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == IsEnabledProperty) { Disabled = !IsEnabled; ApplyState(); }
        }
    }

    public class MiniSlider : Grid
    {
        private Border _track, _fill;
        private Ellipse _thumb;
        private double _value;
        private bool _dragging;
        public bool ShowThumb = true;
        public event Action<double> ValueChanged;
        public event Action DragCompleted;

        public double Value
        {
            get { return _value; }
            set { SetValueInternal(value, false); }
        }

        public MiniSlider()
        {
            Height = 22;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            _track = new Border();
            _track.Height = 4;
            _track.CornerRadius = new CornerRadius(2);
            _track.Background = ThemeManager.Divider;
            _track.VerticalAlignment = VerticalAlignment.Center;
            _track.Margin = new Thickness(0, 0, 0, 0);
            Children.Add(_track);

            _fill = new Border();
            _fill.Height = 4;
            _fill.CornerRadius = new CornerRadius(2);
            _fill.Background = ThemeManager.Accent;
            _fill.HorizontalAlignment = HorizontalAlignment.Left;
            _fill.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(_fill);

            _thumb = new Ellipse();
            _thumb.Width = 14; _thumb.Height = 14;
            _thumb.Fill = ThemeManager.Text;
            _thumb.HorizontalAlignment = HorizontalAlignment.Left;
            _thumb.VerticalAlignment = VerticalAlignment.Center;
            _thumb.Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Opacity = 0.45, Color = Colors.Black };
            Children.Add(_thumb);

            SizeChanged += delegate { UpdateVisual(); };
            MouseLeftButtonDown += OnDown;
            MouseMove += OnMove;
            MouseLeftButtonUp += OnUp;
            MouseLeave += delegate { if (!_dragging) UpdateVisual(); };
        }

        private void SetValueInternal(double v, bool raise)
        {
            if (v < 0) v = 0; if (v > 1) v = 1;
            bool changed = Math.Abs(v - _value) > 0.00001;
            _value = v;
            UpdateVisual();
            if (changed && raise) { Action<double> h = ValueChanged; if (h != null) h(_value); }
        }

        private void UpdateVisual()
        {
            double w = ActualWidth;
            if (w <= 0) return;
            double usable = w - 14;
            double x = usable * _value;
            _thumb.Margin = new Thickness(x, 0, 0, 0);
            _thumb.Visibility = ShowThumb ? Visibility.Visible : Visibility.Collapsed;
            _fill.Width = Math.Max(0, x + 7);
        }

        private void SetFromMouse(double x)
        {
            double usable = Math.Max(1, ActualWidth - 14);
            SetValueInternal((x - 7) / usable, true);
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            _dragging = true; CaptureMouse(); SetFromMouse(e.GetPosition(this).X); e.Handled = true;
        }
        private void OnMove(object sender, MouseEventArgs e)
        {
            if (_dragging) SetFromMouse(e.GetPosition(this).X);
        }
        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false; ReleaseMouseCapture(); e.Handled = true;
            Action h = DragCompleted; if (h != null) h();
        }
    }

    public class InputBox : Border
    {
        public TextBox Box;
    }

    public static class Ui
    {
        public static readonly FontFamily Family = new FontFamily("Segoe UI");
        public static readonly FontFamily IconFont = new FontFamily("Segoe MDL2 Assets");

        private static ResourceDictionary _stylesRd;

        private static void ApplyScrollColors()
        {
            if (_stylesRd == null) return;
            try
            {
                Color c = ThemeManager.IsDark ? Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x66, 0x00, 0x00, 0x00);
                _stylesRd["ScrollThumb"] = new SolidColorBrush(c);
            }
            catch { }
        }

        public static void LoadStyles()
        {
            string xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='8'/>
    <Setter Property='MinWidth' Value='8'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Grid Background='Transparent' Width='8'>
            <Track x:Name='PART_Track' IsDirectionReversed='True'>
              <Track.DecreaseRepeatButton>
                <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb MinHeight='24'>
                  <Thumb.Template>
                    <ControlTemplate TargetType='Thumb'>
                      <Border CornerRadius='4' Background='{DynamicResource ScrollThumb}' Margin='1'/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property='Orientation' Value='Horizontal'>
        <Setter Property='Height' Value='8'/>
        <Setter Property='Width' Value='Auto'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='ScrollBar'>
              <Grid Background='Transparent' Height='8'>
                <Track x:Name='PART_Track' IsDirectionReversed='False' Orientation='Horizontal'>
                  <Track.DecreaseRepeatButton>
                    <RepeatButton Command='ScrollBar.PageLeftCommand' Opacity='0' Focusable='False'/>
                  </Track.DecreaseRepeatButton>
                  <Track.IncreaseRepeatButton>
                    <RepeatButton Command='ScrollBar.PageRightCommand' Opacity='0' Focusable='False'/>
                  </Track.IncreaseRepeatButton>
                  <Track.Thumb>
                    <Thumb MinWidth='24'>
                      <Thumb.Template>
                        <ControlTemplate TargetType='Thumb'>
                          <Border CornerRadius='4' Background='{DynamicResource ScrollThumb}' Margin='1'/>
                        </ControlTemplate>
                      </Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                </Track>
              </Grid>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>
  <Style TargetType='ToolTip'>
    <Setter Property='Background' Value='#F21C1A24'/>
    <Setter Property='Foreground' Value='#FFFFFFFF'/>
    <Setter Property='BorderBrush' Value='#33FFFFFF'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Padding' Value='8,5'/>
    <Setter Property='FontFamily' Value='Segoe UI'/>
    <Setter Property='FontSize' Value='12'/>
    <Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='Placement' Value='Bottom'/>
  </Style>
</ResourceDictionary>";
            using (System.IO.StringReader sr = new System.IO.StringReader(xaml))
            using (XmlReader xr = XmlReader.Create(sr))
            {
                ResourceDictionary rd = (ResourceDictionary)XamlReader.Load(xr);
                _stylesRd = rd;
                ApplyScrollColors();
                Application.Current.Resources.MergedDictionaries.Add(rd);
            }
            ThemeManager.Changed += delegate { ApplyScrollColors(); };
        }

        public static TextBlock T(string text, double size = 14, Brush brush = null, FontWeight? weight = null, bool wrap = false)
        {
            TextBlock t = new TextBlock();
            t.Text = text;
            t.FontFamily = Family;
            t.FontSize = size;
            t.Foreground = brush ?? ThemeManager.Text;
            if (weight.HasValue) t.FontWeight = weight.Value;
            if (wrap) t.TextWrapping = TextWrapping.Wrap;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        public static TextBlock Icon(string glyph, double size = 16, Brush brush = null)
        {
            TextBlock t = new TextBlock();
            t.Text = glyph;
            t.FontFamily = IconFont;
            t.FontSize = size;
            t.Foreground = brush ?? ThemeManager.Text;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return t;
        }

        public static Border Round(UIElement child, double radius = 14, Brush bg = null, Brush border = null, Thickness? padding = null)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(radius);
            b.Background = bg;
            b.BorderBrush = border;
            b.BorderThickness = border != null ? new Thickness(1) : new Thickness(0);
            if (padding.HasValue) b.Padding = padding.Value;
            if (child != null) b.Child = child;
            return b;
        }

        public static StackPanel Col(double spacing = 0)
        {
            StackPanel p = new StackPanel();
            p.Orientation = Orientation.Vertical;
            return p;
        }

        public static StackPanel Row(double marginRight = 0)
        {
            StackPanel p = new StackPanel();
            p.Orientation = Orientation.Horizontal;
            return p;
        }

        public static Clickable IconButton(string glyph, string tip, Action click, double box = 36, double glyphSize = 16, Brush normalBg = null, Brush fg = null)
        {
            Clickable c = new Clickable();
            c.Width = box; c.Height = box;
            c.CornerRadius = new CornerRadius(box * 0.32);
            c.NormalBg = normalBg;
            c.HoverBg = ThemeManager.Hover;
            c.Child = Icon(glyph, glyphSize, fg ?? ThemeManager.Text);
            c.HorizontalAlignment = HorizontalAlignment.Center;
            c.VerticalAlignment = VerticalAlignment.Center;
            if (!string.IsNullOrEmpty(tip)) c.ToolTip = tip;
            if (click != null) c.Clicked += click;
            return c;
        }

        public static Clickable Button(string label, Action click, bool primary = false, string glyph = null, double fontSize = 13)
        {
            Clickable c = new Clickable();
            c.CornerRadius = new CornerRadius(10);
            c.Padding = new Thickness(14, 8, 14, 8);
            c.HorizontalAlignment = HorizontalAlignment.Left;
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
            if (!string.IsNullOrEmpty(glyph))
            {
                TextBlock ic = Icon(glyph, fontSize + 1, primary ? ThemeManager.OnAccent : ThemeManager.Text);
                ic.Margin = new Thickness(0, 0, 8, 0);
                sp.Children.Add(ic);
            }
            TextBlock tx = T(label, fontSize, primary ? ThemeManager.OnAccent : ThemeManager.Text, FontWeights.SemiBold);
            sp.Children.Add(tx);
            c.Child = sp;
            if (primary) { c.NormalBg = ThemeManager.Accent; c.HoverBg = ThemeManager.Accent; c.HoverOpacity = 0.85; }
            else { c.NormalBg = ThemeManager.Card; c.HoverBg = ThemeManager.Hover; }
            if (click != null) c.Clicked += click;
            return c;
        }

        public static Border Card(UIElement child, Thickness? padding = null, double radius = 16)
        {
            Border b = Round(child, radius, ThemeManager.Card, ThemeManager.CardBorder, padding ?? new Thickness(16));
            return b;
        }

        public static Border Hr()
        {
            Border b = new Border();
            b.Height = 1;
            b.Background = ThemeManager.Divider;
            b.Margin = new Thickness(0, 8, 0, 8);
            return b;
        }

        public static InputBox Input(string placeholder, double fontSize = 14, bool multiline = false)
        {
            InputBox wrap = new InputBox();
            Grid grid = new Grid();
            TextBox tb = new TextBox();
            tb.FontFamily = Family;
            tb.FontSize = fontSize;
            tb.Foreground = ThemeManager.Text;
            tb.CaretBrush = ThemeManager.Text;
            tb.SelectionBrush = ThemeManager.Accent;
            tb.SelectionTextBrush = ThemeManager.OnAccent;
            tb.Background = Brushes.Transparent;
            tb.BorderThickness = new Thickness(0);
            tb.Padding = new Thickness(0);
            tb.AcceptsReturn = multiline;
            tb.TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap;
            grid.Children.Add(tb);
            TextBlock ph = null;
            if (!string.IsNullOrEmpty(placeholder))
            {
                ph = T(placeholder, fontSize, ThemeManager.Faint);
                ph.IsHitTestVisible = false;
                ph.Margin = new Thickness(1, 0, 0, 0);
                ph.VerticalAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center;
                grid.Children.Add(ph);
                tb.TextChanged += delegate { ph.Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Visible : Visibility.Collapsed; };
                tb.GotFocus += delegate { if (string.IsNullOrEmpty(tb.Text)) ph.Visibility = Visibility.Visible; };
                tb.LostFocus += delegate { ph.Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Visible : Visibility.Collapsed; };
            }
            wrap.CornerRadius = new CornerRadius(11);
            wrap.Background = ThemeManager.Input;
            wrap.Padding = new Thickness(12, 9, 12, 9);
            wrap.Child = grid;
            wrap.Box = tb;
            wrap.Cursor = Cursors.IBeam;
            wrap.MouseLeftButtonDown += delegate { if (!tb.IsKeyboardFocusWithin) { tb.Focus(); } };
            return wrap;
        }

        public static FrameworkElement Check(string label, bool value, Action<bool> onChange, double fontSize = 13)
        {
            bool state = value;
            Border box = new Border();
            box.Width = 19; box.Height = 19;
            box.CornerRadius = new CornerRadius(6);
            box.BorderThickness = new Thickness(1.5);
            box.VerticalAlignment = VerticalAlignment.Center;
            Path check = new Path();
            check.Data = Geometry.Parse("M 3,8 L 7.2,12 L 14,4");
            check.StrokeThickness = 2;
            check.StrokeStartLineCap = PenLineCap.Round;
            check.StrokeEndLineCap = PenLineCap.Round;
            check.StrokeLineJoin = PenLineJoin.Round;
            check.Stroke = ThemeManager.OnAccent;
            check.Margin = new Thickness(1, 1, 0, 0);
            box.Child = check;
            TextBlock tx = T(label, fontSize, ThemeManager.Text);
            tx.Margin = new Thickness(10, 0, 0, 0);
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
            sp.Children.Add(box); sp.Children.Add(tx);

            Clickable c = new Clickable();
            c.CornerRadius = new CornerRadius(9);
            c.Padding = new Thickness(8, 6, 10, 6);
            c.HorizontalAlignment = HorizontalAlignment.Left;
            c.Child = sp;

            Action refresh = delegate
            {
                if (state)
                {
                    box.Background = ThemeManager.Accent;
                    box.BorderBrush = ThemeManager.Accent;
                    check.Visibility = Visibility.Visible;
                }
                else
                {
                    box.Background = Brushes.Transparent;
                    box.BorderBrush = ThemeManager.SubText;
                    check.Visibility = Visibility.Collapsed;
                }
            };
            c.Clicked += delegate
            {
                state = !state;
                refresh();
                if (onChange != null) onChange(state);
            };
            refresh();
            return c;
        }

        public static ScrollViewer Scroll(UIElement content, bool horizontal = false)
        {
            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            sv.HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            sv.PanningMode = PanningMode.VerticalOnly;
            sv.Content = content;
            sv.Focusable = false;
            return sv;
        }

        public static DropShadowEffect Shadow(double blur = 40, double opacity = 0.5, double depth = 8, double direction = 270)
        {
            return new DropShadowEffect { BlurRadius = blur, ShadowDepth = depth, Opacity = opacity, Color = Colors.Black, Direction = direction };
        }

        public static void SetVisible(UIElement e, bool visible)
        {
            e.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
