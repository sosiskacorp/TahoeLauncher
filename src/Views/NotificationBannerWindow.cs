using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public sealed class TahoeNotificationItem
    {
        public string Title;
        public string Message;
        public string AppName;
        public string SfIcon;
        public Action OnClick;
        public DateTime CreatedUtc;
    }

    public class NotificationBannerWindow : Window, IThemeRefreshable
    {
        private sealed class BannerVisual
        {
            public TahoeNotificationItem Item;
            public Border Card;
            public TextBlock TitleText;
            public TextBlock MsgText;
            public TextBlock AppText;
            public TranslateTransform SlideTransform;
            public DispatcherTimer AutoDismissTimer;
            public bool IsHovered;
        }

        private const int MaxVisibleBanners = 3;
        private static readonly DropShadowEffect _bannerShadow = LiquidGlassTheme.CreateSoftShadow(24.0, 8.0, 0.48);

        private readonly StackPanel _stackPanel;
        private readonly List<BannerVisual> _activeBanners = new List<BannerVisual>();
        private readonly List<TahoeNotificationItem> _history = new List<TahoeNotificationItem>();

        public NotificationBannerWindow()
        {
            Title = "Tahoe Notifications";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            Width = 356;
            SizeToContent = SizeToContent.Height;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            _stackPanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(12, 6, 12, 12)
            };
            Content = _stackPanel;

            SourceInitialized += delegate
            {
                // Clickable (no WS_EX_TRANSPARENT), never steals focus
                NativeMethods.MakeToolWindow(this, true);
            };

            Closed += delegate
            {
                ClearAllTimers();
            };

            UpdatePosition();
        }

        public List<TahoeNotificationItem> GetRecentHistory()
        {
            return new List<TahoeNotificationItem>(_history);
        }

        public void UpdatePosition()
        {
            ScreenInfo mon = ScreenHelper.GetPrimaryMonitor();
            double topBarOffset = (ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowTopBar) ? 34.0 : 12.0;
            Left = mon.BoundsDip.Right - Width - 6.0;
            Top = mon.BoundsDip.Top + topBarOffset;
        }

        public void ApplyThemeVisuals()
        {
            for (int i = 0; i < _activeBanners.Count; i++)
            {
                BannerVisual bv = _activeBanners[i];
                bv.Card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
                bv.Card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
                if (bv.TitleText != null) bv.TitleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                if (bv.MsgText != null) bv.MsgText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
                if (bv.AppText != null) bv.AppText.Foreground = LiquidGlassTheme.MutedTextBrush;
            }
        }

        public void EnqueueNotification(string title, string message, string appName, string sfIcon, Action onClick, bool silentRecordOnly)
        {
            TahoeNotificationItem item = new TahoeNotificationItem
            {
                Title = title ?? "",
                Message = message ?? "",
                AppName = !string.IsNullOrEmpty(appName) ? appName : "Tahoe",
                SfIcon = !string.IsNullOrEmpty(sfIcon) ? sfIcon : "info",
                OnClick = onClick,
                CreatedUtc = DateTime.UtcNow
            };
            _history.Insert(0, item);
            if (_history.Count > 30) _history.RemoveAt(_history.Count - 1);

            if (silentRecordOnly) return;

            while (_activeBanners.Count >= MaxVisibleBanners)
            {
                DismissBanner(_activeBanners[_activeBanners.Count - 1], true);
            }

            BannerVisual bv = CreateBannerVisual(item);
            _activeBanners.Insert(0, bv);
            _stackPanel.Children.Insert(0, bv.Card);

            UpdatePosition();
            if (!IsVisible) Show();

            AnimationHelper.SlideRightAndFadeIn(bv.Card, bv.SlideTransform, 120.0, 220, null);
            bv.AutoDismissTimer.Start();
        }

        private BannerVisual CreateBannerVisual(TahoeNotificationItem item)
        {
            TranslateTransform slide = new TranslateTransform(360.0, 0.0);
            BannerVisual bv = new BannerVisual
            {
                Item = item,
                SlideTransform = slide
            };

            Border card = new Border
            {
                Margin = new Thickness(0, 0, 0, 10),
                CornerRadius = new CornerRadius(16),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = _bannerShadow,
                Padding = new Thickness(12, 10, 12, 10),
                Opacity = 0.0,
                Cursor = item.OnClick != null ? Cursors.Hand : Cursors.Arrow,
                RenderTransform = slide
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border iconBadge = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(10),
                Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 10, 0),
                Child = LiquidGlassTheme.CreateSfIcon(item.SfIcon, 16, Brushes.White)
            };
            Grid.SetColumn(iconBadge, 0);
            grid.Children.Add(iconBadge);

            StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock appTb = new TextBlock
            {
                Text = item.AppName.ToUpperInvariant(),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                Margin = new Thickness(0, 0, 0, 1)
            };
            TextBlock titleTb = new TextBlock
            {
                Text = item.Title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            TextBlock msgTb = new TextBlock
            {
                Text = item.Message,
                FontSize = 11.5,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 42,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            };
            textCol.Children.Add(appTb);
            textCol.Children.Add(titleTb);
            if (!string.IsNullOrEmpty(item.Message)) textCol.Children.Add(msgTb);
            Grid.SetColumn(textCol, 1);
            grid.Children.Add(textCol);

            Border closeBtn = new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(40, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = "\u00D7",
                    FontSize = 12,
                    Foreground = LiquidGlassTheme.SecondaryTextBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -1, 0, 0)
                }
            };
            closeBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                DismissBanner(bv, false);
            };
            Grid.SetColumn(closeBtn, 2);
            grid.Children.Add(closeBtn);

            card.Child = grid;

            DispatcherTimer timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(5.0);
            timer.Tick += delegate
            {
                timer.Stop();
                if (!bv.IsHovered) DismissBanner(bv, false);
            };

            card.MouseEnter += delegate
            {
                bv.IsHovered = true;
                timer.Stop();
            };
            card.MouseLeave += delegate
            {
                bv.IsHovered = false;
                timer.Stop();
                timer.Interval = TimeSpan.FromSeconds(2.5);
                timer.Start();
            };
            card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (item.OnClick != null)
                {
                    try { item.OnClick(); } catch { }
                }
                DismissBanner(bv, false);
            };

            bv.Card = card;
            bv.TitleText = titleTb;
            bv.MsgText = msgTb;
            bv.AppText = appTb;
            bv.AutoDismissTimer = timer;
            return bv;
        }

        private void DismissBanner(BannerVisual bv, bool immediate)
        {
            if (bv == null) return;
            if (bv.AutoDismissTimer != null) bv.AutoDismissTimer.Stop();
            if (!_activeBanners.Contains(bv)) return;
            _activeBanners.Remove(bv);

            if (immediate)
            {
                _stackPanel.Children.Remove(bv.Card);
                if (_activeBanners.Count == 0 && IsVisible) Hide();
                return;
            }

            AnimationHelper.FadeOut(bv.Card, 160, delegate
            {
                _stackPanel.Children.Remove(bv.Card);
                if (_activeBanners.Count == 0 && IsVisible) Hide();
            });
        }

        private void ClearAllTimers()
        {
            for (int i = 0; i < _activeBanners.Count; i++)
            {
                if (_activeBanners[i].AutoDismissTimer != null)
                {
                    _activeBanners[i].AutoDismissTimer.Stop();
                }
            }
        }
    }
}
