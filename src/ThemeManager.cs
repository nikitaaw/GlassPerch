using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Color = System.Windows.Media.Color;
using DrawingColor = System.Drawing.Color;

namespace GlassPerch
{
    public static class ThemeManager
    {
        // Live (unfrozen) brushes shared by every view; updating their Color re-themes the whole UI.
        public static readonly SolidColorBrush Text = Solid(0xFFFFFFFF);
        public static readonly SolidColorBrush SubText = Solid(0xB8FFFFFF);
        public static readonly SolidColorBrush Faint = Solid(0x73FFFFFF);
        public static readonly SolidColorBrush Card = Solid(0x16FFFFFF);
        public static readonly SolidColorBrush CardBorder = Solid(0x1CFFFFFF);
        public static readonly SolidColorBrush Hover = Solid(0x1FFFFFFF);
        public static readonly SolidColorBrush Input = Solid(0x1A000000);
        public static readonly SolidColorBrush Divider = Solid(0x1FFFFFFF);
        public static readonly SolidColorBrush Accent = Solid(0xFFB8A8FF);
        public static readonly SolidColorBrush AccentSoft = Solid(0x38B8A8FF);
        public static readonly SolidColorBrush OnAccent = Solid(0xFF15121F);
        public static readonly SolidColorBrush PanelBorder = Solid(0x26FFFFFF);
        public static readonly SolidColorBrush Danger = Solid(0xFFFF6B6B);
        public static readonly SolidColorBrush Good = Solid(0xFF6BE8A8);
        public static readonly SolidColorBrush PopupBg = Solid(0xEE1D1B26);
        public static readonly LinearGradientBrush PanelBg = MakePanelBg();

        public static Color BaseColor = Color.FromRgb(0x20, 0x20, 0x20);
        public static string SourceLabel = "";
        public static bool IsDark = true;

        public static event Action Changed;

        private static SolidColorBrush Solid(uint argb)
        {
            SolidColorBrush b = new SolidColorBrush(FromArgb(argb));
            return b;
        }

        private static Color FromArgb(uint argb)
        {
            return Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
        }

        private static LinearGradientBrush MakePanelBg()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new System.Windows.Point(0.05, 0);
            b.EndPoint = new System.Windows.Point(0.95, 1);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(235, 40, 40, 44), 0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(235, 30, 30, 34), 0.55));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(235, 20, 20, 24), 1));
            return b;
        }

        // ---------- colour helpers ----------
        public static Color Hsl(double h, double s, double l)
        {
            h = ((h % 360) + 360) % 360;
            double c = (1 - Math.Abs(2 * l - 1)) * s;
            double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
            double m = l - c / 2;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }

        public static void ToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double d = max - min;
            l = (max + min) / 2;
            if (d == 0) { h = 0; s = 0; return; }
            s = d / (1 - Math.Abs(2 * l - 1));
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
        }

        public static Color Blend(Color a, Color b, double t)
        {
            if (t < 0) t = 0; if (t > 1) t = 1;
            return Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static Color Lighten(Color c, double t) { return Blend(c, Colors.White, t); }
        public static Color Darken(Color c, double t) { return Blend(c, Colors.Black, t); }
        public static Color WithAlpha(Color c, byte a) { return Color.FromArgb(a, c.R, c.G, c.B); }

        public static double Luma(Color c)
        {
            return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
        }

        public static Color Adjust(Color c, double satMul, double lightAdd, double lightMul)
        {
            double h, s, l; ToHsl(c, out h, out s, out l);
            s = Clamp(s * satMul, 0, 1);
            l = Clamp(l * lightMul + lightAdd, 0, 1);
            return Hsl(h, s, l);
        }

        private static double Clamp(double v, double min, double max) { return v < min ? min : (v > max ? max : v); }

        public static Color ParseHex(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            hex = hex.Trim().TrimStart('#');
            if (hex.Length == 3) hex = new string(new char[] { hex[0], hex[0], hex[1], hex[1], hex[2], hex[2] });
            if (hex.Length != 6) return fallback;
            try
            {
                int v = int.Parse(hex, System.Globalization.NumberStyles.HexNumber);
                return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            }
            catch { return fallback; }
        }

        public static string ToHex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        // ---------- Windows colours ----------
        public static Color ReadAccentColor()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    if (k != null)
                    {
                        object o = k.GetValue("AccentColor");
                        if (o != null)
                        {
                            int v = Convert.ToInt32(o);
                            return Color.FromRgb((byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF));
                        }
                    }
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    if (k != null)
                    {
                        object o = k.GetValue("AccentColorMenu");
                        if (o != null)
                        {
                            int v = Convert.ToInt32(o);
                            return Color.FromRgb((byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF));
                        }
                    }
                }
            }
            catch { }
            return Color.FromRgb(0x4C, 0x8B, 0xF5);
        }

        public static int ReadPersonalize(string name, int fallback)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k != null)
                    {
                        object o = k.GetValue(name);
                        if (o != null) return Convert.ToInt32(o);
                    }
                }
            }
            catch { }
            return fallback;
        }

        // ---------- taskbar sampling ----------
        public static bool TrySampleTaskbarColor(out Color color, out string note)
        {
            color = Colors.Black; note = "";
            try
            {
                IntPtr h = Native.FindWindow("Shell_TrayWnd", null);
                if (h == IntPtr.Zero) { note = "панель задач не найдена"; return false; }
                if (!Native.IsWindowVisible(h)) { note = "панель задач скрыта"; return false; }
                Native.RECT r;
                if (!Native.GetWindowRect(h, out r)) return false;
                int w = r.Width, hh = r.Height;
                if (w < 40 || hh < 16) { note = "панель задач скрыта"; return false; }

                // If a fullscreen window covers the taskbar, sampling would read that window instead.
                IntPtr fg = Native.GetForegroundWindow();
                if (fg != IntPtr.Zero && fg != h)
                {
                    Native.RECT fr;
                    if (Native.GetWindowRect(fg, out fr))
                    {
                        Native.RECT inter;
                        inter.Left = Math.Max(r.Left, fr.Left); inter.Top = Math.Max(r.Top, fr.Top);
                        inter.Right = Math.Min(r.Right, fr.Right); inter.Bottom = Math.Min(r.Bottom, fr.Bottom);
                        long iw = Math.Max(0, inter.Right - inter.Left), ih = Math.Max(0, inter.Bottom - inter.Top);
                        if (iw * ih >= (long)(w * hh) * 0.75) { note = "панель задач перекрыта окном"; return false; }
                    }
                }

                Rectangle rect = new Rectangle(r.Left, r.Top, w, hh);
                System.Drawing.Rectangle vs = System.Windows.Forms.SystemInformation.VirtualScreen;
                Rectangle clipped = Rectangle.Intersect(rect, vs);
                if (clipped.Width < 20 || clipped.Height < 10) { note = "панель задач вне экрана"; return false; }

                using (Bitmap bmp = new Bitmap(clipped.Width, clipped.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(clipped.Location, System.Drawing.Point.Empty, clipped.Size, CopyPixelOperation.SourceCopy);
                    }
                    List<int> rs = new List<int>(), gs = new List<int>(), bs = new List<int>();
                    bool horizontal = clipped.Width >= clipped.Height;
                    double[] fractions = horizontal
                        ? new double[] { 0.21, 0.25, 0.29, 0.33, 0.67, 0.71, 0.75, 0.79 }
                        : new double[] { 0.16, 0.21, 0.26, 0.74, 0.79, 0.84 };
                    foreach (double f in fractions)
                    {
                        for (int k = -2; k <= 2; k++)
                        {
                            int x, y;
                            if (horizontal) { x = (int)(clipped.Width * f); y = clipped.Height / 2 + k * 3; }
                            else { x = clipped.Width / 2 + k * 3; y = (int)(clipped.Height * f); }
                            if (x < 0 || y < 0 || x >= clipped.Width || y >= clipped.Height) continue;
                            DrawingColor c = bmp.GetPixel(x, y);
                            rs.Add(c.R); gs.Add(c.G); bs.Add(c.B);
                        }
                    }
                    if (rs.Count == 0) return false;
                    rs.Sort(); gs.Sort(); bs.Sort();
                    color = Color.FromRgb((byte)rs[rs.Count / 2], (byte)gs[gs.Count / 2], (byte)bs[bs.Count / 2]);
                    note = "цвет панели задач";
                    return true;
                }
            }
            catch (Exception e) { note = e.Message; return false; }
        }

        public static Color ResolveBase(out string source)
        {
            string mode = SettingsStore.Current.ColorMode;
            if (mode == "custom")
            {
                source = "свой цвет";
                return ParseHex(SettingsStore.Current.CustomColor, Color.FromRgb(0x7C, 0x6C, 0xF0));
            }
            if (mode == "accent")
            {
                source = "акцент Windows";
                return ReadAccentColor();
            }
            // taskbar (ideal)
            Color sampled; string note;
            if (TrySampleTaskbarColor(out sampled, out note))
            {
                source = note;
                return sampled;
            }
            Color accent = ReadAccentColor();
            if (ReadPersonalize("ColorPrevalence", 0) == 1)
            {
                source = "цвет панели задач (акцент)";
                return accent;
            }
            bool light = ReadPersonalize("AppsUseLightTheme", 0) == 1;
            source = "тема Windows";
            return light ? Color.FromRgb(0xF2, 0xF2, 0xF2) : Color.FromRgb(0x20, 0x20, 0x22);
        }

        public static void RefreshFromSettings()
        {
            string src;
            Color baseColor = ResolveBase(out src);
            SourceLabel = src;
            Apply(baseColor, SettingsStore.Current.Opacity);
        }

        public static void Apply(Color baseColor, double opacity)
        {
            BaseColor = baseColor;
            double luma = Luma(baseColor);
            IsDark = luma < 0.56;
            byte a = (byte)Math.Round(Clamp(opacity, 0.35, 1.0) * 255);

            Color top, mid, bottom;
            if (IsDark)
            {
                top = Lighten(Adjust(baseColor, 1.08, 0.09, 1.0), 0.05);
                mid = Adjust(baseColor, 1.05, 0.015, 1.0);
                bottom = Darken(Adjust(baseColor, 1.05, 0.0, 1.0), 0.13);
            }
            else
            {
                top = Lighten(Adjust(baseColor, 0.85, 0.28, 1.0), 0.10);
                mid = Lighten(Adjust(baseColor, 0.9, 0.08, 1.0), 0.02);
                bottom = Darken(Adjust(baseColor, 0.95, 0.0, 1.0), 0.05);
            }
            PanelBg.GradientStops[0].Color = WithAlpha(top, a);
            PanelBg.GradientStops[1].Color = WithAlpha(mid, a);
            PanelBg.GradientStops[2].Color = WithAlpha(bottom, a);

            if (IsDark)
            {
                Text.Color = Color.FromRgb(0xFF, 0xFF, 0xFF);
                SubText.Color = Color.FromArgb(0xBA, 0xFF, 0xFF, 0xFF);
                Faint.Color = Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF);
                Card.Color = Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF);
                CardBorder.Color = Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF);
                Hover.Color = Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF);
                Input.Color = Color.FromArgb(0x26, 0x00, 0x00, 0x00);
                Divider.Color = Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
                PanelBorder.Color = Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF);
                PopupBg.Color = WithAlpha(Darken(baseColor, 0.35), 0xF2);
            }
            else
            {
                Text.Color = Color.FromRgb(0x16, 0x18, 0x1D);
                SubText.Color = Color.FromArgb(0xC0, 0x16, 0x18, 0x1D);
                Faint.Color = Color.FromArgb(0x80, 0x16, 0x18, 0x1D);
                Card.Color = Color.FromArgb(0x12, 0x00, 0x00, 0x00);
                CardBorder.Color = Color.FromArgb(0x1C, 0x00, 0x00, 0x00);
                Hover.Color = Color.FromArgb(0x28, 0x00, 0x00, 0x00);
                Input.Color = Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF);
                Divider.Color = Color.FromArgb(0x22, 0x00, 0x00, 0x00);
                PanelBorder.Color = Color.FromArgb(0x30, 0x00, 0x00, 0x00);
                PopupBg.Color = WithAlpha(Lighten(baseColor, 0.45), 0xF4);
            }

            Color accent;
            double h, s, l; ToHsl(baseColor, out h, out s, out l);
            if (s < 0.14)
            {
                accent = IsDark ? Lighten(baseColor, 0.62) : Darken(baseColor, 0.5);
            }
            else
            {
                accent = IsDark ? Adjust(baseColor, 1.25, 0.22, 1.0) : Adjust(baseColor, 1.3, -0.04, 0.82);
                accent = IsDark ? Lighten(accent, 0.30) : Darken(accent, 0.12);
            }
            if (Luma(accent) < 0.25) accent = Lighten(accent, 0.35);
            Accent.Color = accent;
            AccentSoft.Color = WithAlpha(accent, 0x42);
            OnAccent.Color = Luma(accent) > 0.55 ? Color.FromRgb(0x12, 0x13, 0x18) : Colors.White;

            Action ev = Changed;
            if (ev != null) ev();
        }
    }
}
