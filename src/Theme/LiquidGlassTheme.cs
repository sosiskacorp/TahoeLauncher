using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using WpfPath = System.Windows.Shapes.Path;

namespace MacOSTahoe
{
    public static class LiquidGlassTheme
    {
        public static readonly FontFamily UiFont = new FontFamily("-apple-system, SF Pro Display, SF Pro Text, Segoe UI Variable Display, Segoe UI");

        // =====================================================================
        // FROZEN SHARED BRUSHES & EFFECTS CACHE (0-allocation reuse)
        // =====================================================================

        private static readonly Brush _accentBlueBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(10, 132, 255)));
        private static readonly Brush _successBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(48, 209, 88)));
        private static readonly Brush _warningBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(255, 159, 10)));
        private static readonly Brush _dangerBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(255, 69, 58)));

        private static readonly Brush _primaryTextDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(250, 255, 255, 255)));
        private static readonly Brush _primaryTextLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(242, 20, 22, 28)));

        private static readonly Brush _secondaryTextDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(192, 235, 235, 245)));
        private static readonly Brush _secondaryTextLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(182, 46, 50, 62)));

        private static readonly Brush _mutedTextDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(145, 225, 225, 238)));
        private static readonly Brush _mutedTextLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(135, 84, 90, 106)));

        private static readonly Brush _dividerDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)));
        private static readonly Brush _dividerLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(34, 20, 24, 36)));

        private static readonly LinearGradientBrush _specularBorderDark = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0.25, 1),
            new GradientStop(Color.FromArgb(148, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(58, 220, 232, 255), 0.35),
            new GradientStop(Color.FromArgb(30, 255, 255, 255), 1.0));

        private static readonly LinearGradientBrush _specularBorderLight = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0.25, 1),
            new GradientStop(Color.FromArgb(228, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(120, 205, 218, 238), 0.40),
            new GradientStop(Color.FromArgb(72, 130, 145, 170), 1.0));

        private static readonly LinearGradientBrush _topSheenDark = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(44, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(14, 230, 242, 255), 0.35),
            new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));

        private static readonly LinearGradientBrush _topSheenLight = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(115, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(36, 255, 255, 255), 0.40),
            new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));

        private static readonly LinearGradientBrush _cardGlassDarkElevated = BuildGlassBrush(240, 250, true, true);
        private static readonly LinearGradientBrush _cardGlassDarkStandard = BuildGlassBrush(222, 238, true, false);
        private static readonly LinearGradientBrush _cardGlassLightElevated = BuildGlassBrush(240, 250, false, true);
        private static readonly LinearGradientBrush _cardGlassLightStandard = BuildGlassBrush(222, 238, false, false);

        private static readonly Brush _glassTileActiveBrush = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(1, 1),
            new GradientStop(Color.FromArgb(215, 34, 150, 255), 0.0),
            new GradientStop(Color.FromArgb(230, 10, 132, 255), 0.52),
            new GradientStop(Color.FromArgb(240, 0, 108, 224), 1.0));

        private static readonly Brush _glassTileDarkInactive = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(48, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(30, 255, 255, 255), 1.0));

        private static readonly Brush _glassTileLightInactive = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(165, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(115, 236, 241, 250), 1.0));

        private static readonly Brush _hoverPillDark = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(54, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(36, 255, 255, 255), 1.0));

        private static readonly Brush _hoverPillLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(28, 18, 24, 38)));

        private static readonly LinearGradientBrush _accentGradientBrush = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(1, 1),
            new GradientStop(Color.FromRgb(46, 160, 255), 0.0),
            new GradientStop(Color.FromRgb(10, 132, 255), 0.55),
            new GradientStop(Color.FromRgb(0, 102, 228), 1.0));

        // Traffic light brushes & geometries
        private static readonly Brush _tlRedFill = FreezeBrush(new SolidColorBrush(Color.FromRgb(255, 95, 87)));
        private static readonly Brush _tlRedRim = FreezeBrush(new SolidColorBrush(Color.FromArgb(110, 178, 42, 36)));
        private static readonly Brush _tlYellowFill = FreezeBrush(new SolidColorBrush(Color.FromRgb(254, 188, 46)));
        private static readonly Brush _tlYellowRim = FreezeBrush(new SolidColorBrush(Color.FromArgb(110, 178, 124, 16)));
        private static readonly Brush _tlGreenFill = FreezeBrush(new SolidColorBrush(Color.FromRgb(40, 200, 64)));
        private static readonly Brush _tlGreenRim = FreezeBrush(new SolidColorBrush(Color.FromArgb(110, 20, 135, 38)));
        private static readonly Brush _tlGlyphDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(205, 36, 18, 10)));
        private static readonly Brush _tlInactiveDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(65, 160, 165, 175)));
        private static readonly Brush _tlInactiveLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(65, 120, 125, 135)));
        private static readonly Brush _tlInactiveRimDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)));
        private static readonly Brush _tlInactiveRimLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(42, 0, 0, 0)));
        private static readonly Brush _outerHairlineDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(115, 0, 0, 0)));
        private static readonly Brush _outerHairlineLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(32, 0, 0, 0)));
        private static readonly Brush _innerRimDark = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(68, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(28, 255, 255, 255), 0.45),
            new GradientStop(Color.FromArgb(18, 255, 255, 255), 1.0));
        private static readonly Brush _innerRimLight = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(196, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(118, 255, 255, 255), 0.55),
            new GradientStop(Color.FromArgb(72, 255, 255, 255), 1.0));
        private static readonly Geometry _tlCloseGeom = FreezeGeometry(Geometry.Parse("M 3.7,3.7 L 8.3,8.3 M 8.3,3.7 L 3.7,8.3"));
        private static readonly Geometry _tlMinGeom = FreezeGeometry(Geometry.Parse("M 3.2,6.0 L 8.8,6.0"));
        private static readonly Geometry _tlMaxGeom = FreezeGeometry(Geometry.Parse("M 6.0,3.2 L 6.0,8.8 M 3.2,6.0 L 8.8,6.0"));

        // Slider & Toggle frozen brushes
        private static readonly Brush _sliderTrackDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)));
        private static readonly Brush _sliderTrackLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(46, 16, 22, 38)));
        private static readonly Brush _sliderRimDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)));
        private static readonly Brush _sliderRimLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(52, 20, 26, 42)));
        private static readonly Brush _sliderFillBrush = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(245, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(228, 236, 243, 252), 1.0));
        private static readonly Brush _sliderKnobBrush = CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromRgb(255, 255, 255), 0.0),
            new GradientStop(Color.FromRgb(242, 245, 250), 1.0));
        private static readonly Brush _sliderIconBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(220, 34, 38, 48)));
        private static readonly DropShadowEffect _knobShadow = CreateFrozenShadow(6.0, 1.5, 0.28);

        private static readonly DependencyProperty ToggleUpdaterProperty =
            DependencyProperty.RegisterAttached("ToggleUpdater", typeof(Action<bool>), typeof(LiquidGlassTheme), new PropertyMetadata(null));

        // =====================================================================
        // ADAPTIVE LIGHT / DARK MODE HELPERS
        // =====================================================================

        public static bool IsDarkMode
        {
            get
            {
                if (ShellController.Instance == null) return true;
                return ShellController.Instance.IsDarkMode;
            }
        }

        public static Brush PrimaryTextBrush
        {
            get { return IsDarkMode ? _primaryTextDark : _primaryTextLight; }
        }

        public static Brush SecondaryTextBrush
        {
            get { return IsDarkMode ? _secondaryTextDark : _secondaryTextLight; }
        }

        public static Brush MutedTextBrush
        {
            get { return IsDarkMode ? _mutedTextDark : _mutedTextLight; }
        }

        public static Brush DividerBrush
        {
            get { return IsDarkMode ? _dividerDark : _dividerLight; }
        }

        public static Brush AccentBlueBrush
        {
            get { return _accentBlueBrush; }
        }

        // =====================================================================
        // MULTI-STOP REFRACTIVE LIQUID GLASS BRUSHES & SHADOWS
        // =====================================================================

        public static LinearGradientBrush CreateGlassBrush(byte alphaTop, byte alphaBottom)
        {
            return BuildGlassBrush(alphaTop, alphaBottom, true, false);
        }

        public static LinearGradientBrush CreateCardGlassBrush(bool elevated)
        {
            if (IsDarkMode)
            {
                return elevated ? _cardGlassDarkElevated : _cardGlassDarkStandard;
            }
            return elevated ? _cardGlassLightElevated : _cardGlassLightStandard;
        }

        public static LinearGradientBrush CreateSpecularBorderBrush()
        {
            return IsDarkMode ? _specularBorderDark : _specularBorderLight;
        }

        public static Brush CreateOuterHairlineBorderBrush()
        {
            return IsDarkMode ? _outerHairlineDark : _outerHairlineLight;
        }

        public static Brush CreateInnerRimBrush()
        {
            return IsDarkMode ? _innerRimDark : _innerRimLight;
        }

        public static Border CreateInnerRimOverlay(CornerRadius radius)
        {
            CornerRadius inner = new CornerRadius(
                Math.Max(0.0, radius.TopLeft - 1.0),
                Math.Max(0.0, radius.TopRight - 1.0),
                Math.Max(0.0, radius.BottomRight - 1.0),
                Math.Max(0.0, radius.BottomLeft - 1.0));
            return new Border
            {
                CornerRadius = inner,
                BorderBrush = CreateInnerRimBrush(),
                BorderThickness = new Thickness(1.0),
                IsHitTestVisible = false
            };
        }

        public static string FormatShortcutHint(string rawShortcut, bool useCompactSymbols)
        {
            if (string.IsNullOrEmpty(rawShortcut)) return "";
            if (!useCompactSymbols) return rawShortcut;

            string s = rawShortcut;
            s = s.Replace("Ctrl+Alt+Shift+", "\u2303\u2325\u21E7");
            s = s.Replace("Win+Alt+", "\u2318\u2325");
            s = s.Replace("Win+Shift+", "\u2318\u21E7");
            s = s.Replace("Ctrl+Shift+", "\u2303\u21E7");
            s = s.Replace("Ctrl+Alt+", "\u2303\u2325");
            s = s.Replace("Alt+Shift+", "\u2325\u21E7");
            s = s.Replace("Ctrl + ", "\u2303");
            s = s.Replace("Alt + ", "\u2325");
            s = s.Replace("Shift + ", "\u21E7");
            s = s.Replace("Win + ", "\u2318");
            s = s.Replace("Ctrl+", "\u2303");
            s = s.Replace("Alt+", "\u2325");
            s = s.Replace("Shift+", "\u21E7");
            s = s.Replace("Win+", "\u2318");
            s = s.Replace("Cmd+", "\u2318");
            s = s.Replace("Space", "\u2423");
            s = s.Replace("Пробел", "\u2423");
            s = s.Replace("Enter", "\u23CE");
            s = s.Replace("Backspace", "\u232B");
            s = s.Replace("Escape", "\u238B");
            s = s.Replace("Esc", "\u238B");
            s = s.Replace("Tab", "\u21E5");
            return s;
        }

        public static string FormatHotkeyBinding(HotkeyBinding binding, bool useCompactSymbols)
        {
            if (binding == null || !binding.Enabled || binding.VkCode <= 0) return "Выкл";
            if (!useCompactSymbols) return binding.ToDisplayString();

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            if (binding.Ctrl) sb.Append('\u2303');
            if (binding.Alt) sb.Append('\u2325');
            if (binding.Shift) sb.Append('\u21E7');
            if (binding.Win) sb.Append('\u2318');

            string keyName = HotkeyBinding.FormatVkName(binding.VkCode);
            if (keyName == "Пробел") keyName = "\u2423";
            else if (keyName == "Enter") keyName = "\u23CE";
            else if (keyName == "Backspace") keyName = "\u232B";
            else if (keyName == "Esc" || keyName == "Escape") keyName = "\u238B";
            else if (keyName == "Tab") keyName = "\u21E5";
            sb.Append(keyName);
            return sb.ToString();
        }

        public static LinearGradientBrush CreateTopSheenBrush()
        {
            return IsDarkMode ? _topSheenDark : _topSheenLight;
        }

        public static Brush CreateGlassTileBrush(bool active)
        {
            if (active) return _glassTileActiveBrush;
            return IsDarkMode ? _glassTileDarkInactive : _glassTileLightInactive;
        }

        public static Brush CreateHoverPillBrush()
        {
            return IsDarkMode ? _hoverPillDark : _hoverPillLight;
        }

        public static LinearGradientBrush CreateAccentGradientBrush()
        {
            return _accentGradientBrush;
        }

        public static Brush CreateSuccessBrush()
        {
            return _successBrush;
        }

        public static Brush CreateWarningBrush()
        {
            return _warningBrush;
        }

        public static Brush CreateDangerBrush()
        {
            return _dangerBrush;
        }

        public static DropShadowEffect CreateSoftShadow(double blur = 28.0, double depth = 8.0, double opacity = 0.55)
        {
            return CreateFrozenShadow(blur, depth, opacity);
        }

        private static LinearGradientBrush BuildGlassBrush(byte alphaTop, byte alphaBottom, bool dark, bool elevated)
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(1, 1);

            if (dark)
            {
                byte topA = alphaTop;
                byte mid1A = LerpByte(alphaTop, alphaBottom, 0.28);
                byte mid2A = LerpByte(alphaTop, alphaBottom, 0.70);
                byte botA = alphaBottom;

                if (elevated)
                {
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(topA, 54, 56, 74), 0.0));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(mid1A, 38, 40, 54), 0.28));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(mid2A, 25, 27, 38), 0.70));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(botA, 17, 19, 28), 1.0));
                }
                else
                {
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(topA, 48, 50, 66), 0.0));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(mid1A, 35, 37, 49), 0.28));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(mid2A, 24, 26, 36), 0.70));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(botA, 16, 18, 26), 1.0));
                }
            }
            else
            {
                byte topA = alphaTop >= 100 ? (byte)Math.Max((int)alphaTop, 206) : alphaTop;
                byte botA = alphaBottom >= 100 ? (byte)Math.Max((int)alphaBottom, 224) : alphaBottom;
                byte mid1A = LerpByte(topA, botA, 0.28);
                byte mid2A = LerpByte(topA, botA, 0.70);

                if (elevated)
                {
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(topA, 250, 252, 255), 0.0));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(mid1A, 242, 246, 252), 0.28));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(mid2A, 232, 238, 248), 0.70));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(botA, 222, 229, 242), 1.0));
                }
                else
                {
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(topA, 246, 249, 254), 0.0));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(mid1A, 237, 242, 250), 0.28));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(mid2A, 228, 234, 245), 0.70));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(botA, 218, 226, 239), 1.0));
                }
            }

            b.Freeze();
            return b;
        }

        private static byte LerpByte(byte a, byte b, double t)
        {
            double val = a + (b - a) * t;
            if (val < 0.0) return 0;
            if (val > 255.0) return 255;
            return (byte)Math.Round(val);
        }

        public static Brush Freeze(Brush b)
        {
            if (b != null && b.CanFreeze) b.Freeze();
            return b;
        }

        public static Brush CreateFrozenBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        public static LinearGradientBrush CreateFrozenLinearBrush(Color top, Color bottom)
        {
            return CreateFrozenLinearBrush(
                new Point(0, 0),
                new Point(0, 1),
                new GradientStop(top, 0.0),
                new GradientStop(bottom, 1.0));
        }

        public static LinearGradientBrush CreateFrozenLinearBrush(Point start, Point end, params GradientStop[] stops)
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = start;
            b.EndPoint = end;
            if (stops != null)
            {
                for (int i = 0; i < stops.Length; i++)
                {
                    b.GradientStops.Add(stops[i]);
                }
            }
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        public static DropShadowEffect CreateFrozenGlow(Color color, double blur, double opacity, double depth = 0.0)
        {
            DropShadowEffect eff = new DropShadowEffect();
            eff.Color = color;
            eff.BlurRadius = blur;
            eff.ShadowDepth = depth;
            eff.Opacity = opacity;
            if (eff.CanFreeze) eff.Freeze();
            return eff;
        }

        private static Brush FreezeBrush(Brush b)
        {
            return Freeze(b);
        }

        private static DropShadowEffect CreateFrozenShadow(double blur, double depth, double opacity)
        {
            double safeBlur = (double.IsNaN(blur) || double.IsInfinity(blur)) ? 28.0 : Math.Max(0.0, blur);
            double safeDepth = (double.IsNaN(depth) || double.IsInfinity(depth)) ? 8.0 : Math.Max(0.0, depth);
            double safeOpacity = (double.IsNaN(opacity) || double.IsInfinity(opacity)) ? 0.55 : Math.Max(0.0, Math.Min(1.0, opacity));
            DropShadowEffect e = new DropShadowEffect
            {
                BlurRadius = safeBlur,
                ShadowDepth = safeDepth,
                Opacity = safeOpacity,
                Color = Colors.Black,
                Direction = 270
            };
            if (e.CanFreeze) e.Freeze();
            return e;
        }

        private static Geometry FreezeGeometry(Geometry g)
        {
            if (g != null && g.CanFreeze) g.Freeze();
            return g;
        }

        // =====================================================================
        // SF-SYMBOLS-STYLE WPF VECTOR ICON FACTORY
        // =====================================================================

        private sealed class SfIconLayer
        {
            public readonly Geometry Geom;
            public readonly bool Fill;
            public readonly bool Stroke;
            public readonly double Thickness;

            public SfIconLayer(Geometry geom, bool fill, bool stroke, double thickness)
            {
                Geom = geom;
                Fill = fill;
                Stroke = stroke;
                Thickness = thickness;
            }
        }

        private static readonly Dictionary<string, SfIconLayer[]> _sfIcons = BuildSfIconDictionary();

        private static Dictionary<string, SfIconLayer[]> BuildSfIconDictionary()
        {
            Dictionary<string, SfIconLayer[]> map = new Dictionary<string, SfIconLayer[]>(StringComparer.OrdinalIgnoreCase);

            map["search"] = new SfIconLayer[]
            {
                StrokeEllipse(10.5, 10.5, 6.2, 6.2, 1.9),
                StrokePath("M 15.0,15.0 L 20.5,20.5", 2.0)
            };

            map["settings"] = new SfIconLayer[]
            {
                new SfIconLayer(CreateGearGeometry(12.0, 12.0, 8, 9.4, 6.9), false, true, 1.8),
                StrokeEllipse(12.0, 12.0, 3.0, 3.0, 1.8)
            };

            map["windows"] = new SfIconLayer[]
            {
                FillRect(3.5, 3.5, 7.6, 7.6, 1.2),
                FillRect(12.9, 3.5, 7.6, 7.6, 1.2),
                FillRect(3.5, 12.9, 7.6, 7.6, 1.2),
                FillRect(12.9, 12.9, 7.6, 7.6, 1.2)
            };

            Geometry starGeom = CreateStarGeometry(12.0, 12.2, 9.1, 4.0, 5);
            map["star"] = new SfIconLayer[]
            {
                new SfIconLayer(starGeom, false, true, 1.8)
            };
            map["star-filled"] = new SfIconLayer[]
            {
                new SfIconLayer(starGeom, true, true, 1.1)
            };

            map["wifi"] = new SfIconLayer[]
            {
                FillEllipse(12.0, 18.0, 1.35, 1.35),
                StrokePath("M 9.03,15.03 A 4.2,4.2 0 0 1 14.97,15.03", 1.9),
                StrokePath("M 6.48,12.48 A 7.8,7.8 0 0 1 17.52,12.48", 1.9),
                StrokePath("M 3.94,9.94 A 11.4,11.4 0 0 1 20.06,9.94", 1.9)
            };

            map["ethernet"] = new SfIconLayer[]
            {
                StrokePath("M 4.0,6.0 L 20.0,6.0 L 20.0,16.5 L 15.8,16.5 L 14.4,19.0 L 9.6,19.0 L 8.2,16.5 L 4.0,16.5 Z", 1.85),
                StrokePath("M 8.5,6.0 L 8.5,10.2 M 12.0,6.0 L 12.0,10.2 M 15.5,6.0 L 15.5,10.2", 1.75)
            };

            map["bluetooth"] = new SfIconLayer[]
            {
                StrokePath("M 7.5,7.2 L 16.5,16.2 L 12.0,20.5 L 12.0,3.5 L 16.5,7.8 L 7.5,16.8", 1.9)
            };

            Geometry speakerCone = FreezeGeometry(Geometry.Parse("M 3.5,9.5 L 7.2,9.5 L 11.8,5.5 L 11.8,18.5 L 7.2,14.5 L 3.5,14.5 Z"));
            map["volume"] = new SfIconLayer[]
            {
                new SfIconLayer(speakerCone, true, true, 1.3),
                StrokePath("M 14.8,9.2 A 4.0,4.0 0 0 1 14.8,14.8", 1.85),
                StrokePath("M 17.5,6.6 A 7.6,7.6 0 0 1 17.5,17.4", 1.85)
            };
            map["volume-low"] = new SfIconLayer[]
            {
                new SfIconLayer(speakerCone, true, true, 1.3),
                StrokePath("M 14.8,9.2 A 4.0,4.0 0 0 1 14.8,14.8", 1.85)
            };
            map["volume-mute"] = new SfIconLayer[]
            {
                new SfIconLayer(speakerCone, true, true, 1.3),
                StrokePath("M 15.2,9.4 L 20.4,14.6 M 20.4,9.4 L 15.2,14.6", 1.9)
            };

            map["sun"] = new SfIconLayer[]
            {
                StrokeEllipse(12.0, 12.0, 4.0, 4.0, 1.85),
                StrokePath("M 12.0,2.6 L 12.0,4.8 M 12.0,19.2 L 12.0,21.4 M 2.6,12.0 L 4.8,12.0 M 19.2,12.0 L 21.4,12.0 M 5.35,5.35 L 6.9,6.9 M 17.1,17.1 L 18.65,18.65 M 18.65,5.35 L 17.1,6.9 M 6.9,17.1 L 5.35,18.65", 1.85)
            };

            map["moon"] = new SfIconLayer[]
            {
                StrokePath("M 20.08,13.42 A 8.2,8.2 0 1 1 10.58,3.92 A 7.2,7.2 0 0 0 20.08,13.42 Z", 1.85)
            };

            map["desktop"] = new SfIconLayer[]
            {
                StrokeRect(3.2, 4.2, 17.6, 12.2, 2.0, 1.85),
                StrokePath("M 12.0,16.4 L 12.0,19.8 M 8.0,19.8 L 16.0,19.8", 1.85)
            };

            map["widgets"] = new SfIconLayer[]
            {
                StrokeRect(3.4, 3.4, 7.6, 7.6, 1.8, 1.8),
                StrokeRect(3.4, 13.0, 7.6, 7.6, 1.8, 1.8),
                StrokeRect(13.0, 3.4, 7.6, 17.2, 1.8, 1.8),
                StrokePath("M 15.2,8.0 L 18.4,8.0 M 15.2,11.8 L 18.4,11.8", 1.55)
            };

            map["dock"] = new SfIconLayer[]
            {
                StrokeRect(3.0, 4.4, 18.0, 15.2, 2.5, 1.85),
                FillRect(5.8, 14.8, 12.4, 2.4, 1.2)
            };

            map["stage"] = new SfIconLayer[]
            {
                StrokeRect(3.0, 5.2, 4.6, 5.6, 1.2, 1.7),
                StrokeRect(3.0, 13.2, 4.6, 5.6, 1.2, 1.7),
                StrokeRect(9.6, 4.5, 11.4, 15.0, 2.0, 1.85)
            };

            map["play"] = new SfIconLayer[]
            {
                FillStrokePath("M 7.0,5.2 L 19.0,12.0 L 7.0,18.8 Z", 1.3)
            };

            map["pause"] = new SfIconLayer[]
            {
                FillRect(6.4, 5.2, 3.8, 13.6, 1.3),
                FillRect(13.8, 5.2, 3.8, 13.6, 1.3)
            };

            map["prev"] = new SfIconLayer[]
            {
                FillRect(5.2, 5.6, 2.3, 12.8, 1.0),
                FillStrokePath("M 18.6,6.0 L 9.4,12.0 L 18.6,18.0 Z", 1.2)
            };

            map["next"] = new SfIconLayer[]
            {
                FillStrokePath("M 5.4,6.0 L 14.6,12.0 L 5.4,18.0 Z", 1.2),
                FillRect(16.5, 5.6, 2.3, 12.8, 1.0)
            };

            map["close"] = new SfIconLayer[]
            {
                StrokePath("M 6.0,6.0 L 18.0,18.0 M 18.0,6.0 L 6.0,18.0", 2.0)
            };

            map["minimize"] = new SfIconLayer[]
            {
                StrokePath("M 5.2,12.0 L 18.8,12.0", 2.0)
            };

            map["maximize"] = new SfIconLayer[]
            {
                StrokePath("M 14.4,4.6 L 19.4,4.6 L 19.4,9.6 M 19.4,4.6 L 13.8,10.2 M 9.6,19.4 L 4.6,19.4 L 4.6,14.4 M 4.6,19.4 L 10.2,13.8", 1.9)
            };

            map["plus"] = new SfIconLayer[]
            {
                StrokePath("M 12.0,5.2 L 12.0,18.8 M 5.2,12.0 L 18.8,12.0", 2.0)
            };

            map["minus"] = new SfIconLayer[]
            {
                StrokePath("M 5.2,12.0 L 18.8,12.0", 2.0)
            };

            map["trash"] = new SfIconLayer[]
            {
                StrokePath("M 4.4,6.8 L 19.6,6.8 M 9.0,6.8 L 9.0,4.5 C 9.0,4.1 9.3,3.8 9.7,3.8 L 14.3,3.8 C 14.7,3.8 15.0,4.1 15.0,4.5 L 15.0,6.8 M 6.2,6.8 L 7.2,19.2 C 7.3,19.9 7.8,20.4 8.5,20.4 L 15.5,20.4 C 16.2,20.4 16.7,19.9 16.8,19.2 L 17.8,6.8 M 10.2,10.5 L 10.4,16.8 M 13.8,10.5 L 13.6,16.8", 1.85)
            };

            map["folder"] = new SfIconLayer[]
            {
                StrokePath("M 3.4,6.4 C 3.4,5.3 4.3,4.4 5.4,4.4 L 9.6,4.4 L 11.6,6.8 L 18.6,6.8 C 19.7,6.8 20.6,7.7 20.6,8.8 L 20.6,17.6 C 20.6,18.7 19.7,19.6 18.6,19.6 L 5.4,19.6 C 4.3,19.6 3.4,18.7 3.4,17.6 Z", 1.85)
            };

            map["terminal"] = new SfIconLayer[]
            {
                StrokeRect(3.2, 4.5, 17.6, 15.0, 2.4, 1.85),
                StrokePath("M 7.0,9.4 L 10.6,12.0 L 7.0,14.6 M 12.2,15.0 L 16.8,15.0", 1.85)
            };

            map["calculator"] = new SfIconLayer[]
            {
                StrokeRect(5.0, 3.0, 14.0, 18.0, 2.2, 1.85),
                StrokeRect(7.6, 5.6, 8.8, 3.6, 0.9, 1.55),
                FillEllipse(8.5, 12.2, 1.0, 1.0),
                FillEllipse(12.0, 12.2, 1.0, 1.0),
                FillEllipse(15.5, 12.2, 1.0, 1.0),
                FillEllipse(8.5, 15.6, 1.0, 1.0),
                FillEllipse(12.0, 15.6, 1.0, 1.0),
                FillEllipse(15.5, 15.6, 1.0, 1.0)
            };

            map["web"] = new SfIconLayer[]
            {
                StrokeEllipse(12.0, 12.0, 8.5, 8.5, 1.85),
                StrokeEllipse(12.0, 12.0, 3.8, 8.5, 1.6),
                StrokePath("M 3.5,12.0 L 20.5,12.0 M 4.7,7.8 L 19.3,7.8 M 4.7,16.2 L 19.3,16.2", 1.5)
            };

            map["command"] = new SfIconLayer[]
            {
                StrokePath("M 8.5,15.5 L 8.5,6.5 A 2.0,2.0 0 1 0 6.5,8.5 L 17.5,8.5 A 2.0,2.0 0 1 0 15.5,6.5 L 15.5,17.5 A 2.0,2.0 0 1 0 17.5,15.5 L 6.5,15.5 A 2.0,2.0 0 1 0 8.5,17.5 Z", 1.85)
            };

            map["clock"] = new SfIconLayer[]
            {
                StrokeEllipse(12.0, 12.0, 8.5, 8.5, 1.85),
                StrokePath("M 12.0,7.0 L 12.0,12.0 L 15.6,14.2", 1.85)
            };

            map["calendar"] = new SfIconLayer[]
            {
                StrokeRect(3.5, 5.0, 17.0, 15.5, 2.2, 1.85),
                StrokePath("M 3.5,9.6 L 20.5,9.6 M 8.2,3.2 L 8.2,6.4 M 15.8,3.2 L 15.8,6.4", 1.85),
                FillEllipse(8.2, 13.8, 1.05, 1.05),
                FillEllipse(12.0, 13.8, 1.05, 1.05),
                FillEllipse(15.8, 13.8, 1.05, 1.05)
            };

            map["cpu"] = new SfIconLayer[]
            {
                StrokeRect(6.4, 6.4, 11.2, 11.2, 1.8, 1.85),
                StrokeRect(9.6, 9.6, 4.8, 4.8, 0.7, 1.55),
                StrokePath("M 9.0,3.2 L 9.0,6.4 M 12.0,3.2 L 12.0,6.4 M 15.0,3.2 L 15.0,6.4 M 9.0,17.6 L 9.0,20.8 M 12.0,17.6 L 12.0,20.8 M 15.0,17.6 L 15.0,20.8 M 3.2,9.0 L 6.4,9.0 M 3.2,12.0 L 6.4,12.0 M 3.2,15.0 L 6.4,15.0 M 17.6,9.0 L 20.8,9.0 M 17.6,12.0 L 20.8,12.0 M 17.6,15.0 L 20.8,15.0", 1.65)
            };

            map["memory"] = new SfIconLayer[]
            {
                StrokeRect(3.0, 6.8, 18.0, 9.0, 1.6, 1.85),
                FillRect(5.6, 9.2, 3.0, 4.2, 0.5),
                FillRect(10.5, 9.2, 3.0, 4.2, 0.5),
                FillRect(15.4, 9.2, 3.0, 4.2, 0.5),
                StrokePath("M 6.0,15.8 L 6.0,18.8 M 9.0,15.8 L 9.0,18.8 M 12.0,15.8 L 12.0,18.8 M 15.0,15.8 L 15.0,18.8 M 18.0,15.8 L 18.0,18.8", 1.65)
            };

            map["disk"] = new SfIconLayer[]
            {
                StrokeRect(4.2, 4.2, 15.6, 15.6, 2.4, 1.85),
                StrokePath("M 4.2,14.2 L 19.8,14.2 M 7.5,17.0 L 10.8,17.0", 1.75),
                FillEllipse(16.2, 17.0, 1.0, 1.0)
            };

            map["lock"] = new SfIconLayer[]
            {
                StrokeRect(5.2, 10.6, 13.6, 9.6, 2.2, 1.85),
                StrokePath("M 8.2,10.6 L 8.2,7.6 A 3.8,3.8 0 0 1 15.8,7.6 L 15.8,10.6", 1.85),
                FillEllipse(12.0, 15.4, 1.25, 1.25)
            };

            map["sleep"] = new SfIconLayer[]
            {
                StrokePath("M 16.9,14.8 A 6.6,6.6 0 1 1 9.2,7.1 A 5.8,5.8 0 0 0 16.9,14.8 Z", 1.8),
                StrokePath("M 14.8,4.2 L 19.4,4.2 L 14.8,9.0 L 19.4,9.0", 1.65)
            };

            map["power"] = new SfIconLayer[]
            {
                StrokePath("M 12.0,3.4 L 12.0,11.2 M 7.1,6.1 A 7.6,7.6 0 1 0 16.9,6.1", 1.95)
            };

            map["restart"] = new SfIconLayer[]
            {
                StrokePath("M 19.6,13.4 A 7.8,7.8 0 1 1 18.9,8.6 M 14.9,8.6 L 18.9,8.6 L 18.9,4.6", 1.9)
            };

            map["check"] = new SfIconLayer[]
            {
                StrokePath("M 5.0,12.4 L 9.8,17.2 L 19.0,7.2", 2.05)
            };

            map["chevron-right"] = new SfIconLayer[]
            {
                StrokePath("M 9.2,6.0 L 15.2,12.0 L 9.2,18.0", 2.0)
            };

            map["chevron-up"] = new SfIconLayer[]
            {
                StrokePath("M 6.0,15.0 L 12.0,9.0 L 18.0,15.0", 2.0)
            };

            map["chevron-left"] = new SfIconLayer[]
            {
                StrokePath("M 14.8,6.0 L 8.8,12.0 L 14.8,18.0", 2.0)
            };

            map["chevron-down"] = new SfIconLayer[]
            {
                StrokePath("M 6.0,9.0 L 12.0,15.0 L 18.0,9.0", 2.0)
            };

            map["music"] = new SfIconLayer[]
            {
                StrokePath("M 9.2,16.8 L 9.2,6.2 L 18.8,4.2 L 18.8,14.8 M 9.2,9.2 L 18.8,7.2", 1.85),
                FillEllipse(7.3, 17.0, 2.3, 2.0),
                FillEllipse(16.9, 15.0, 2.3, 2.0)
            };

            map["note"] = new SfIconLayer[]
            {
                StrokeRect(5.0, 3.4, 14.0, 17.2, 2.2, 1.85),
                StrokePath("M 8.4,8.4 L 15.6,8.4 M 8.4,12.0 L 15.6,12.0 M 8.4,15.6 L 13.0,15.6", 1.7)
            };

            map["pin"] = new SfIconLayer[]
            {
                StrokePath("M 8.2,4.4 L 15.8,4.4 M 9.8,4.4 L 9.4,10.2 L 6.8,13.6 L 17.2,13.6 L 14.6,10.2 L 14.2,4.4 M 12.0,13.6 L 12.0,20.4", 1.85)
            };

            map["refresh"] = new SfIconLayer[]
            {
                StrokePath("M 5.4,10.2 A 7.4,7.4 0 0 1 18.3,7.9 M 14.6,7.9 L 18.4,7.9 L 18.4,4.2 M 18.6,13.8 A 7.4,7.4 0 0 1 5.7,16.1 M 9.4,16.1 L 5.6,16.1 L 5.6,19.8", 1.85)
            };

            map["apps"] = new SfIconLayer[]
            {
                FillRect(4.4, 4.4, 3.6, 3.6, 0.9),
                FillRect(10.2, 4.4, 3.6, 3.6, 0.9),
                FillRect(16.0, 4.4, 3.6, 3.6, 0.9),
                FillRect(4.4, 10.2, 3.6, 3.6, 0.9),
                FillRect(10.2, 10.2, 3.6, 3.6, 0.9),
                FillRect(16.0, 10.2, 3.6, 3.6, 0.9),
                FillRect(4.4, 16.0, 3.6, 3.6, 0.9),
                FillRect(10.2, 16.0, 3.6, 3.6, 0.9),
                FillRect(16.0, 16.0, 3.6, 3.6, 0.9)
            };

            map["eye"] = new SfIconLayer[]
            {
                StrokePath("M 2.6,12.0 C 5.2,6.8 8.6,5.0 12.0,5.0 C 15.4,5.0 18.8,6.8 21.4,12.0 C 18.8,17.2 15.4,19.0 12.0,19.0 C 8.6,19.0 5.2,17.2 2.6,12.0 Z", 1.85),
                StrokeEllipse(12.0, 12.0, 3.0, 3.0, 1.85)
            };

            map["screenshot"] = new SfIconLayer[]
            {
                StrokePath("M 4.0,8.2 L 4.0,4.8 C 4.0,4.3 4.3,4.0 4.8,4.0 L 8.2,4.0 M 15.8,4.0 L 19.2,4.0 C 19.7,4.0 20.0,4.3 20.0,4.8 L 20.0,8.2 M 20.0,15.8 L 20.0,19.2 C 20.0,19.7 19.7,20.0 19.2,20.0 L 15.8,20.0 M 8.2,20.0 L 4.8,20.0 C 4.3,20.0 4.0,19.7 4.0,19.2 L 4.0,15.8", 1.85),
                StrokeEllipse(12.0, 12.0, 3.0, 3.0, 1.7)
            };

            map["palette"] = new SfIconLayer[]
            {
                StrokePath("M 12.0,3.2 C 7.0,3.2 3.2,7.1 3.2,12.0 C 3.2,16.9 7.0,20.8 11.8,20.8 C 13.4,20.8 14.3,19.8 14.3,18.7 C 14.3,18.1 14.1,17.6 13.7,17.2 C 13.3,16.8 13.1,16.3 13.1,15.8 C 13.1,14.8 13.9,14.0 14.9,14.0 L 17.0,14.0 C 19.1,14.0 20.8,12.3 20.8,10.2 C 20.8,6.2 16.9,3.2 12.0,3.2 Z", 1.8),
                FillEllipse(7.4, 11.2, 1.1, 1.1),
                FillEllipse(9.2, 7.4, 1.1, 1.1),
                FillEllipse(13.8, 6.8, 1.1, 1.1),
                FillEllipse(16.8, 9.6, 1.1, 1.1)
            };

            map["spaces"] = new SfIconLayer[]
            {
                StrokeRect(3.0, 5.4, 8.2, 13.2, 1.8, 1.8),
                StrokeRect(12.8, 5.4, 8.2, 13.2, 1.8, 1.8),
                StrokePath("M 3.0,9.0 L 11.2,9.0 M 12.8,9.0 L 21.0,9.0", 1.55)
            };

            map["info"] = new SfIconLayer[]
            {
                StrokeEllipse(12.0, 12.0, 8.5, 8.5, 1.85),
                FillEllipse(12.0, 8.2, 1.1, 1.1),
                StrokePath("M 12.0,11.2 L 12.0,16.6", 2.0)
            };

            map["shield"] = new SfIconLayer[]
            {
                StrokePath("M 12.0,3.2 L 19.4,6.2 L 19.4,11.4 C 19.4,16.2 16.2,19.4 12.0,21.0 C 7.8,19.4 4.6,16.2 4.6,11.4 L 4.6,6.2 Z", 1.85),
                StrokePath("M 9.2,12.0 L 11.2,14.0 L 15.2,9.8", 1.85)
            };

            map["shuffle"] = new SfIconLayer[]
            {
                StrokePath("M 3.4,7.2 L 7.6,7.2 C 9.2,7.2 10.6,9.2 12.0,12.0 C 13.4,14.8 14.8,16.8 16.4,16.8 L 20.2,16.8 M 17.4,14.0 L 20.4,16.8 L 17.4,19.6", 1.85),
                StrokePath("M 3.4,16.8 L 7.6,16.8 C 8.8,16.8 9.9,15.6 10.8,14.0 M 13.2,10.0 C 14.1,8.4 15.2,7.2 16.4,7.2 L 20.2,7.2 M 17.4,4.4 L 20.4,7.2 L 17.4,10.0", 1.85)
            };

            map["repeat"] = new SfIconLayer[]
            {
                StrokePath("M 17.4,4.2 L 20.4,7.0 L 17.4,9.8 M 4.2,11.8 L 4.2,9.8 C 4.2,8.2 5.4,7.0 7.0,7.0 L 20.2,7.0", 1.85),
                StrokePath("M 6.6,19.8 L 3.6,17.0 L 6.6,14.2 M 19.8,12.2 L 19.8,14.2 C 19.8,15.8 18.6,17.0 17.0,17.0 L 3.8,17.0", 1.85)
            };

            map["repeat-one"] = new SfIconLayer[]
            {
                StrokePath("M 17.4,4.2 L 20.4,7.0 L 17.4,9.8 M 4.2,11.8 L 4.2,9.8 C 4.2,8.2 5.4,7.0 7.0,7.0 L 20.2,7.0", 1.85),
                StrokePath("M 6.6,19.8 L 3.6,17.0 L 6.6,14.2 M 19.8,12.2 L 19.8,14.2 C 19.8,15.8 18.6,17.0 17.0,17.0 L 3.8,17.0", 1.85),
                StrokePath("M 11.1,10.6 L 12.2,9.7 L 12.2,14.5", 1.6)
            };

            map["rewind-10"] = new SfIconLayer[]
            {
                StrokePath("M 12.0,4.8 A 7.6,7.6 0 1 1 4.8,14.8", 1.8),
                StrokePath("M 14.4,2.6 L 11.4,4.8 L 14.2,7.2", 1.8),
                StrokePath("M 8.5,11.2 L 9.7,10.0 L 9.7,15.2", 1.55),
                StrokeEllipse(14.0, 12.6, 1.85, 2.55, 1.55)
            };

            map["forward-10"] = new SfIconLayer[]
            {
                StrokePath("M 12.0,4.8 A 7.6,7.6 0 1 0 19.2,14.8", 1.8),
                StrokePath("M 9.6,2.6 L 12.6,4.8 L 9.8,7.2", 1.8),
                StrokePath("M 8.5,11.2 L 9.7,10.0 L 9.7,15.2", 1.55),
                StrokeEllipse(14.0, 12.6, 1.85, 2.55, 1.55)
            };

            map["airplay"] = new SfIconLayer[]
            {
                StrokePath("M 6.8,16.8 L 5.0,16.8 C 3.9,16.8 3.2,16.1 3.2,15.0 L 3.2,6.4 C 3.2,5.3 3.9,4.6 5.0,4.6 L 19.0,4.6 C 20.1,4.6 20.8,5.3 20.8,6.4 L 20.8,15.0 C 20.8,16.1 20.1,16.8 19.0,16.8 L 17.2,16.8", 1.85),
                FillStrokePath("M 12.0,13.6 L 16.4,19.6 L 7.6,19.6 Z", 1.3)
            };

            map["bolt"] = new SfIconLayer[]
            {
                FillStrokePath("M 13.6,2.8 L 5.8,13.2 L 11.4,13.2 L 10.2,21.2 L 18.2,10.8 L 12.6,10.8 Z", 1.2)
            };

            map["bell"] = new SfIconLayer[]
            {
                StrokePath("M 18.2,15.4 L 18.2,10.6 C 18.2,7.1 15.6,4.4 12.0,4.4 C 8.4,4.4 5.8,7.1 5.8,10.6 L 5.8,15.4 L 4.0,17.2 L 20.0,17.2 Z", 1.8),
                StrokePath("M 9.8,17.6 C 10.0,19.1 10.9,20.0 12.0,20.0 C 13.1,20.0 14.0,19.1 14.2,17.6", 1.75)
            };

            map["battery"] = new SfIconLayer[]
            {
                StrokePath("M 4.6,7.4 L 17.4,7.4 C 18.3,7.4 19.0,8.1 19.0,9.0 L 19.0,15.0 C 19.0,15.9 18.3,16.6 17.4,16.6 L 4.6,16.6 C 3.7,16.6 3.0,15.9 3.0,15.0 L 3.0,9.0 C 3.0,8.1 3.7,7.4 4.6,7.4 Z", 1.75),
                FillStrokePath("M 20.6,10.2 L 22.0,10.2 L 22.0,13.8 L 20.6,13.8 Z", 0.0),
                FillStrokePath("M 5.4,9.8 L 14.8,9.8 L 14.8,14.2 L 5.4,14.2 Z", 0.0)
            };

            map["_fallback"] = new SfIconLayer[]
            {
                StrokeEllipse(12.0, 12.0, 7.5, 7.5, 1.85),
                FillEllipse(12.0, 12.0, 1.8, 1.8)
            };

            return map;
        }

        private static SfIconLayer StrokePath(string pathData, double thickness)
        {
            return new SfIconLayer(FreezeGeometry(Geometry.Parse(pathData)), false, true, thickness);
        }

        private static SfIconLayer FillStrokePath(string pathData, double thickness)
        {
            return new SfIconLayer(FreezeGeometry(Geometry.Parse(pathData)), true, true, thickness);
        }

        private static SfIconLayer StrokeEllipse(double cx, double cy, double rx, double ry, double thickness)
        {
            return new SfIconLayer(FreezeGeometry(new EllipseGeometry(new Point(cx, cy), rx, ry)), false, true, thickness);
        }

        private static SfIconLayer FillEllipse(double cx, double cy, double rx, double ry)
        {
            return new SfIconLayer(FreezeGeometry(new EllipseGeometry(new Point(cx, cy), rx, ry)), true, false, 0.0);
        }

        private static SfIconLayer StrokeRect(double x, double y, double w, double h, double r, double thickness)
        {
            return new SfIconLayer(FreezeGeometry(new RectangleGeometry(new Rect(x, y, w, h), r, r)), false, true, thickness);
        }

        private static SfIconLayer FillRect(double x, double y, double w, double h, double r)
        {
            return new SfIconLayer(FreezeGeometry(new RectangleGeometry(new Rect(x, y, w, h), r, r)), true, false, 0.0);
        }

        private static Geometry CreateGearGeometry(double cx, double cy, int teeth, double rOuter, double rInner)
        {
            List<Point> pts = new List<Point>(teeth * 4);
            double step = (2.0 * Math.PI) / teeth;
            double halfTooth = step * 0.16;
            double halfValley = step * 0.32;

            for (int i = 0; i < teeth; i++)
            {
                double baseAngle = i * step - Math.PI / 2.0;
                pts.Add(PolarPoint(cx, cy, rInner, baseAngle - halfValley));
                pts.Add(PolarPoint(cx, cy, rOuter, baseAngle - halfTooth));
                pts.Add(PolarPoint(cx, cy, rOuter, baseAngle + halfTooth));
                pts.Add(PolarPoint(cx, cy, rInner, baseAngle + halfValley));
            }

            PathFigure fig = new PathFigure();
            fig.StartPoint = pts[0];
            fig.IsClosed = true;
            fig.IsFilled = true;
            PolyLineSegment seg = new PolyLineSegment();
            for (int i = 1; i < pts.Count; i++)
            {
                seg.Points.Add(pts[i]);
            }
            fig.Segments.Add(seg);

            PathGeometry pg = new PathGeometry();
            pg.Figures.Add(fig);
            if (pg.CanFreeze) pg.Freeze();
            return pg;
        }

        private static Geometry CreateStarGeometry(double cx, double cy, double rOuter, double rInner, int points)
        {
            List<Point> pts = new List<Point>(points * 2);
            double step = Math.PI / points;
            for (int i = 0; i < points * 2; i++)
            {
                double r = (i % 2 == 0) ? rOuter : rInner;
                double angle = -Math.PI / 2.0 + i * step;
                pts.Add(PolarPoint(cx, cy, r, angle));
            }

            PathFigure fig = new PathFigure();
            fig.StartPoint = pts[0];
            fig.IsClosed = true;
            fig.IsFilled = true;
            PolyLineSegment seg = new PolyLineSegment();
            for (int i = 1; i < pts.Count; i++)
            {
                seg.Points.Add(pts[i]);
            }
            fig.Segments.Add(seg);

            PathGeometry pg = new PathGeometry();
            pg.Figures.Add(fig);
            if (pg.CanFreeze) pg.Freeze();
            return pg;
        }

        private static Point PolarPoint(double cx, double cy, double r, double rad)
        {
            return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
        }

        public static UIElement CreateSfIcon(string name, double size, Brush strokeOrFill = null)
        {
            string key = string.IsNullOrEmpty(name) ? "_fallback" : name.Trim().ToLowerInvariant();
            SfIconLayer[] layers;
            if (!_sfIcons.TryGetValue(key, out layers))
            {
                layers = _sfIcons["_fallback"];
            }

            Brush brush = strokeOrFill != null ? strokeOrFill : PrimaryTextBrush;
            Canvas canvas = new Canvas
            {
                Width = 24.0,
                Height = 24.0,
                Background = Brushes.Transparent
            };

            for (int i = 0; i < layers.Length; i++)
            {
                SfIconLayer layer = layers[i];
                WpfPath path = new WpfPath
                {
                    Data = layer.Geom,
                    SnapsToDevicePixels = false
                };
                if (layer.Fill)
                {
                    path.Fill = brush;
                }
                if (layer.Stroke)
                {
                    path.Stroke = brush;
                    path.StrokeThickness = layer.Thickness;
                    path.StrokeStartLineCap = PenLineCap.Round;
                    path.StrokeEndLineCap = PenLineCap.Round;
                    path.StrokeLineJoin = PenLineJoin.Round;
                }
                canvas.Children.Add(path);
            }

            double safeSize = (double.IsNaN(size) || double.IsInfinity(size)) ? 16.0 : Math.Max(4.0, size);
            Viewbox box = new Viewbox
            {
                Width = safeSize,
                Height = safeSize,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = canvas
            };
            return box;
        }

        // =====================================================================
        // AUTHENTIC MACOS TRAFFIC-LIGHT WINDOW CONTROLS
        // =====================================================================

        public static StackPanel CreateTrafficLights(Action onClose, Action onMinimize, Action onMaximize)
        {
            StackPanel panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent
            };

            List<WpfPath> glyphs = new List<WpfPath>(3);

            Border closeDot = CreateTrafficDot(_tlRedFill, _tlRedRim, _tlCloseGeom, "Закрыть", onClose, glyphs, false);
            Border minDot = CreateTrafficDot(_tlYellowFill, _tlYellowRim, _tlMinGeom, "Свернуть", onMinimize, glyphs, false);
            Border maxDot = CreateTrafficDot(_tlGreenFill, _tlGreenRim, _tlMaxGeom, "Развернуть", onMaximize, glyphs, true);

            panel.Children.Add(closeDot);
            panel.Children.Add(minDot);
            panel.Children.Add(maxDot);

            panel.MouseEnter += delegate
            {
                for (int i = 0; i < glyphs.Count; i++)
                {
                    AnimationHelper.AnimateOpacity(glyphs[i], 1.0, 90);
                }
            };
            panel.MouseLeave += delegate
            {
                for (int i = 0; i < glyphs.Count; i++)
                {
                    AnimationHelper.AnimateOpacity(glyphs[i], 0.0, 110);
                }
            };

            return panel;
        }

        private static Border CreateTrafficDot(Brush fill, Brush rim, Geometry glyphGeom, string tooltip, Action onClick, List<WpfPath> glyphs, bool isLast)
        {
            bool active = onClick != null;
            Brush effectiveFill = active ? fill : (IsDarkMode ? _tlInactiveDark : _tlInactiveLight);
            Brush effectiveRim = active ? rim : (IsDarkMode ? _tlInactiveRimDark : _tlInactiveRimLight);

            Border dot = new Border
            {
                Width = 12.0,
                Height = 12.0,
                CornerRadius = new CornerRadius(6.0),
                Background = effectiveFill,
                BorderBrush = effectiveRim,
                BorderThickness = new Thickness(0.85),
                Margin = isLast ? new Thickness(0) : new Thickness(0, 0, 8, 0),
                Cursor = active ? Cursors.Hand : Cursors.Arrow,
                ToolTip = active ? tooltip : null
            };

            if (active)
            {
                Canvas iconCanvas = new Canvas
                {
                    Width = 12.0,
                    Height = 12.0,
                    IsHitTestVisible = false
                };

                WpfPath glyph = new WpfPath
                {
                    Data = glyphGeom,
                    Stroke = _tlGlyphDark,
                    StrokeThickness = 1.35,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    Opacity = 0.0
                };
                iconCanvas.Children.Add(glyph);
                glyphs.Add(glyph);

                dot.Child = iconCanvas;
                dot.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    onClick();
                };
            }
            return dot;
        }

        // =====================================================================
        // AUTHENTIC MACOS PILL TOGGLE SWITCH
        // =====================================================================

        public static Border CreateMacToggle(bool initialState, Action<bool> onToggled)
        {
            Action<bool> unusedSetter;
            return CreateMacToggle(initialState, onToggled, out unusedSetter);
        }

        public static Border CreateMacToggle(bool initialState, Action<bool> onToggled, out Action<bool> setVisualState)
        {
            bool state = initialState;

            Color onTrackColor = Color.FromRgb(48, 209, 88);
            Color offTrackColor = IsDarkMode ? Color.FromArgb(68, 255, 255, 255) : Color.FromArgb(52, 20, 26, 40);

            SolidColorBrush trackBrush = new SolidColorBrush(state ? onTrackColor : offTrackColor);
            Border track = new Border
            {
                Width = 38.0,
                Height = 22.0,
                CornerRadius = new CornerRadius(11.0),
                Background = trackBrush,
                BorderBrush = IsDarkMode ? _sliderRimDark : _sliderRimLight,
                BorderThickness = new Thickness(0.85),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };

            Grid inner = new Grid();
            TranslateTransform thumbTransform = new TranslateTransform(state ? 16.0 : 0.0, 0.0);
            Border thumb = new Border
            {
                Width = 18.0,
                Height = 18.0,
                CornerRadius = new CornerRadius(9.0),
                Background = _sliderKnobBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2.0, 0.0, 0.0, 0.0),
                RenderTransform = thumbTransform,
                Effect = _knobShadow
            };
            inner.Children.Add(thumb);
            track.Child = inner;

            Action<bool, bool> applyVisual = delegate(bool nextState, bool animate)
            {
                state = nextState;
                double targetX = state ? 16.0 : 0.0;
                Color targetColor = state ? onTrackColor : (IsDarkMode ? Color.FromArgb(68, 255, 255, 255) : Color.FromArgb(52, 20, 26, 40));
                track.BorderBrush = IsDarkMode ? _sliderRimDark : _sliderRimLight;

                if (animate)
                {
                    DoubleAnimation slideAnim = new DoubleAnimation
                    {
                        To = targetX,
                        Duration = TimeSpan.FromMilliseconds(160),
                        EasingFunction = AnimationHelper.DefaultEaseOut
                    };
                    thumbTransform.BeginAnimation(TranslateTransform.XProperty, slideAnim);

                    ColorAnimation colorAnim = new ColorAnimation
                    {
                        To = targetColor,
                        Duration = TimeSpan.FromMilliseconds(160),
                        EasingFunction = AnimationHelper.DefaultEaseOut
                    };
                    trackBrush.BeginAnimation(SolidColorBrush.ColorProperty, colorAnim);
                }
                else
                {
                    thumbTransform.BeginAnimation(TranslateTransform.XProperty, null);
                    thumbTransform.X = targetX;
                    trackBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                    trackBrush.Color = targetColor;
                }
            };

            setVisualState = delegate(bool nextState)
            {
                applyVisual(nextState, true);
            };
            track.SetValue(ToggleUpdaterProperty, setVisualState);

            track.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                bool next = !state;
                applyVisual(next, true);
                if (onToggled != null) onToggled(next);
            };

            return track;
        }

        public static void SetMacToggleState(Border toggle, bool isOn)
        {
            if (toggle == null) return;
            Action<bool> updater = toggle.GetValue(ToggleUpdaterProperty) as Action<bool>;
            if (updater != null)
            {
                updater(isOn);
            }
        }

        // =====================================================================
        // AUTHENTIC MACOS CONTROL CENTER PILL SLIDER
        // =====================================================================

        public static Border CreateMacPillSlider(double initialValue01, string leftSfIcon, Action<double> onValueChanged, out Action<double> setVisualValue)
        {
            double currentVal = Clamp01(initialValue01);
            bool isDragging = false;

            const double trackHeight = 28.0;
            const double thumbSize = 24.0;
            const double pad = 2.0;

            Border outer = new Border
            {
                Height = trackHeight,
                MinWidth = 110.0,
                CornerRadius = new CornerRadius(trackHeight / 2.0),
                Background = IsDarkMode ? _sliderTrackDark : _sliderTrackLight,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };

            Grid innerGrid = new Grid
            {
                Background = Brushes.Transparent
            };

            Border fillBar = new Border
            {
                Height = trackHeight,
                Width = 0.0,
                CornerRadius = new CornerRadius(trackHeight / 2.0),
                Background = _sliderFillBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            innerGrid.Children.Add(fillBar);

            TranslateTransform thumbTransform = new TranslateTransform(pad, 0.0);
            Border thumb = new Border
            {
                Width = thumbSize,
                Height = thumbSize,
                CornerRadius = new CornerRadius(thumbSize / 2.0),
                Background = _sliderKnobBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = thumbTransform,
                Effect = _knobShadow,
                IsHitTestVisible = false
            };
            innerGrid.Children.Add(thumb);

            if (!string.IsNullOrEmpty(leftSfIcon))
            {
                UIElement iconElem = CreateSfIcon(leftSfIcon, 14.0, _sliderIconBrush);
                FrameworkElement iconFe = iconElem as FrameworkElement;
                if (iconFe != null)
                {
                    iconFe.HorizontalAlignment = HorizontalAlignment.Left;
                    iconFe.VerticalAlignment = VerticalAlignment.Center;
                    iconFe.Margin = new Thickness(7.0, 0.0, 0.0, 0.0);
                    iconFe.IsHitTestVisible = false;
                }
                innerGrid.Children.Add(iconElem);
            }

            Border rimOverlay = new Border
            {
                CornerRadius = new CornerRadius(trackHeight / 2.0),
                BorderBrush = IsDarkMode ? _sliderRimDark : _sliderRimLight,
                BorderThickness = new Thickness(1.0),
                IsHitTestVisible = false
            };
            innerGrid.Children.Add(rimOverlay);

            outer.Child = innerGrid;

            Action updateVisuals = delegate
            {
                outer.Background = IsDarkMode ? _sliderTrackDark : _sliderTrackLight;
                rimOverlay.BorderBrush = IsDarkMode ? _sliderRimDark : _sliderRimLight;

                double w = innerGrid.ActualWidth;
                if (double.IsNaN(w) || double.IsInfinity(w) || w <= 0.0) return;

                double usable = Math.Max(0.0, w - (thumbSize + pad * 2.0));
                double x = pad + currentVal * usable;
                if (double.IsNaN(x) || double.IsInfinity(x)) x = pad;
                thumbTransform.X = x;

                if (currentVal <= 0.002)
                {
                    fillBar.Width = 0.0;
                }
                else
                {
                    double fw = (pad + thumbSize + pad) + currentVal * usable;
                    if (double.IsNaN(fw) || double.IsInfinity(fw)) fw = 0.0;
                    fillBar.Width = Math.Max(0.0, Math.Min(w, fw));
                }
            };

            innerGrid.SizeChanged += delegate(object s, SizeChangedEventArgs e)
            {
                double w = innerGrid.ActualWidth;
                double h = innerGrid.ActualHeight;
                if (!double.IsNaN(w) && !double.IsInfinity(w) && w > 0.0 &&
                    !double.IsNaN(h) && !double.IsInfinity(h) && h > 0.0)
                {
                    RectangleGeometry clipGeom = new RectangleGeometry(new Rect(0.0, 0.0, w, h), h / 2.0, h / 2.0);
                    if (clipGeom.CanFreeze) clipGeom.Freeze();
                    innerGrid.Clip = clipGeom;
                    updateVisuals();
                }
            };

            Action<Point> scrubFromPoint = delegate(Point pt)
            {
                double w = innerGrid.ActualWidth;
                if (double.IsNaN(w) || double.IsInfinity(w) || w <= 0.0) return;
                double usable = Math.Max(1.0, w - (thumbSize + pad * 2.0));
                double centerStart = pad + thumbSize / 2.0;
                double nextVal = Clamp01((pt.X - centerStart) / usable);
                if (Math.Abs(nextVal - currentVal) > 0.0005)
                {
                    currentVal = nextVal;
                    updateVisuals();
                    if (onValueChanged != null) onValueChanged(currentVal);
                }
            };

            outer.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                isDragging = true;
                outer.CaptureMouse();
                scrubFromPoint(e.GetPosition(innerGrid));
            };

            outer.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!isDragging) return;
                scrubFromPoint(e.GetPosition(innerGrid));
            };

            outer.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!isDragging) return;
                isDragging = false;
                if (outer.IsMouseCaptured) outer.ReleaseMouseCapture();
                e.Handled = true;
            };

            outer.LostMouseCapture += delegate
            {
                isDragging = false;
            };

            setVisualValue = delegate(double value01)
            {
                currentVal = Clamp01(value01);
                updateVisuals();
            };

            return outer;
        }

        private static double Clamp01(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0.0;
            if (v < 0.0) return 0.0;
            if (v > 1.0) return 1.0;
            return v;
        }
    }
}
