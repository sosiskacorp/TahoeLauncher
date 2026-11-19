using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;
using WpfPath = System.Windows.Shapes.Path;

namespace MacOSTahoe
{
    public class CalendarWidgetWindow : Window
    {
        private TextBlock _bigTime;
        private TextBlock _bigDate;
        private TextBlock _monthTitleText;
        private UniformGrid _calGrid;
        private DateTime _displayedMonth;
        private TranslateTransform _translateTransform;
        private Border _card;
        private bool _isClosing = false;

        public CalendarWidgetWindow()
        {
            Title = "Календарь";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 340;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height - 40;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            DateTime today = DateTime.Today;
            _displayedMonth = new DateTime(today.Year, today.Month, 1);

            BuildUI();

            SourceInitialized += delegate
            {
                NativeMethods.MakeToolWindow(this, false);
            };

            Closing += delegate(object s, CancelEventArgs e)
            {
                if (ShellController.Instance != null && !ShellController.Instance.IsCleanShutdown)
                {
                    e.Cancel = true;
                    HideAnimated();
                }
            };

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    HideAnimated();
                }
            };

            Deactivated += delegate
            {
                if (!_isClosing && IsVisible) HideAnimated();
            };
        }

        private void BuildUI()
        {
            Border card = new Border
            {
                Margin = new Thickness(12),
                CornerRadius = new CornerRadius(24),
                Background = LiquidGlassTheme.CreateGlassBrush(226, 242),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Opacity = 0.6, Color = Colors.Black }
            };

            StackPanel root = new StackPanel();

            _bigTime = new TextBlock
            {
                Text = DateTime.Now.ToString("HH:mm"),
                FontSize = 44,
                FontWeight = FontWeights.Light,
                Foreground = Brushes.White
            };
            root.Children.Add(_bigTime);

            CultureInfo ru = new CultureInfo("ru-RU");
            _bigDate = new TextBlock
            {
                Text = DateTime.Now.ToString("dddd, d MMMM yyyy г.", ru),
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromArgb(195, 235, 235, 245)),
                Margin = new Thickness(0, 0, 0, 14)
            };
            root.Children.Add(_bigDate);

            Border calCard = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10)
            };

            StackPanel calInner = new StackPanel();

            Grid navRow = new Grid { Margin = new Thickness(2, 0, 2, 8) };
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border prevBtn = CreateMonthNavBtn("◀", delegate
            {
                _displayedMonth = _displayedMonth.AddMonths(-1);
                RebuildCalendarGrid();
            });
            Grid.SetColumn(prevBtn, 0);
            navRow.Children.Add(prevBtn);

            _monthTitleText = new TextBlock
            {
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_monthTitleText, 1);
            navRow.Children.Add(_monthTitleText);

            Border todayBtn = CreateMonthNavBtn("Сегодня", delegate
            {
                DateTime t = DateTime.Today;
                _displayedMonth = new DateTime(t.Year, t.Month, 1);
                RebuildCalendarGrid();
            });
            todayBtn.Margin = new Thickness(0, 0, 6, 0);
            todayBtn.Padding = new Thickness(8, 3, 8, 3);
            Grid.SetColumn(todayBtn, 2);
            navRow.Children.Add(todayBtn);

            Border nextBtn = CreateMonthNavBtn("▶", delegate
            {
                _displayedMonth = _displayedMonth.AddMonths(1);
                RebuildCalendarGrid();
            });
            Grid.SetColumn(nextBtn, 3);
            navRow.Children.Add(nextBtn);

            calInner.Children.Add(navRow);

            _calGrid = new UniformGrid { Columns = 7 };
            RebuildCalendarGrid();
            calInner.Children.Add(_calGrid);

            calCard.Child = calInner;
            root.Children.Add(calCard);

            card.Child = root;
            _card = card;
            _translateTransform = new TranslateTransform(0, 0);
            _card.RenderTransform = _translateTransform;
            Content = card;
        }

        private Border CreateMonthNavBtn(string text, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)),
                Padding = new Thickness(7, 3, 7, 3),
                Cursor = Cursors.Hand
            };
            b.Child = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            b.MouseEnter += delegate { b.Background = LiquidGlassTheme.AccentBlueBrush; };
            b.MouseLeave += delegate { b.Background = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)); };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        private void RebuildCalendarGrid()
        {
            if (_calGrid == null) return;
            _calGrid.Children.Clear();

            CultureInfo ru = new CultureInfo("ru-RU");
            string monthTitle = _displayedMonth.ToString("MMMM yyyy", ru);
            if (!string.IsNullOrEmpty(monthTitle))
            {
                monthTitle = char.ToUpper(monthTitle[0]) + monthTitle.Substring(1);
            }
            if (_monthTitleText != null) _monthTitleText.Text = monthTitle;

            string[] days = new string[] { "ПН", "ВТ", "СР", "ЧТ", "ПТ", "СБ", "ВС" };
            for (int i = 0; i < 7; i++)
            {
                _calGrid.Children.Add(new TextBlock
                {
                    Text = days[i],
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = (i >= 5)
                        ? new SolidColorBrush(Color.FromArgb(180, 255, 105, 97))
                        : new SolidColorBrush(Color.FromArgb(150, 235, 235, 245)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 6)
                });
            }

            DateTime today = DateTime.Today;
            DateTime firstDay = new DateTime(_displayedMonth.Year, _displayedMonth.Month, 1);
            int offset = ((int)firstDay.DayOfWeek + 6) % 7;
            int daysInMonth = DateTime.DaysInMonth(_displayedMonth.Year, _displayedMonth.Month);
            bool isCurrentMonth = (_displayedMonth.Year == today.Year && _displayedMonth.Month == today.Month);

            for (int b = 0; b < offset; b++)
            {
                _calGrid.Children.Add(new Border { Width = 28, Height = 28 });
            }

            for (int d = 1; d <= daysInMonth; d++)
            {
                bool isToday = isCurrentMonth && (d == today.Day);
                Border dayPill = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    Background = isToday ? new SolidColorBrush(Color.FromRgb(255, 69, 58)) : Brushes.Transparent,
                    Margin = new Thickness(1)
                };
                dayPill.Child = new TextBlock
                {
                    Text = d.ToString(),
                    FontSize = 12,
                    FontWeight = isToday ? FontWeights.Bold : FontWeights.Medium,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _calGrid.Children.Add(dayPill);
            }
        }

        public void ShowAnimated()
        {
            _isClosing = false;
            DateTime today = DateTime.Today;
            _displayedMonth = new DateTime(today.Year, today.Month, 1);
            RefreshState();
            RebuildCalendarGrid();
            Left = SystemParameters.PrimaryScreenWidth - Width - 12;
            Top = (ShellController.Instance != null && ShellController.Instance.Config.ShowTopBar) ? 34 : 12;
            Show();
            Activate();

            AnimationHelper.SlideDownAndFadeIn(_card, _translateTransform, -16.0, 180);
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible) return;
            _isClosing = true;
            AnimationHelper.SlideUpAndFadeOut(_card, _translateTransform, -14.0, 130, delegate
            {
                Hide();
                _isClosing = false;
                if (onCompleted != null) onCompleted();
            });
        }

        public void RefreshState()
        {
            CultureInfo ru = new CultureInfo("ru-RU");
            _bigTime.Text = DateTime.Now.ToString("HH:mm");
            _bigDate.Text = DateTime.Now.ToString("dddd, d MMMM yyyy г.", ru);
        }
    }

    // =========================================================================
    // 10. ABOUT SYSTEM WINDOW (О системе — Динамическое определение железа ПК)
    // =========================================================================
}
