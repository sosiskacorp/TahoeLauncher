using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MacOSTahoe
{
    public static class AnimationHelper
    {
        public static readonly IEasingFunction DefaultEaseOut = CreateFrozenQuinticEase(EasingMode.EaseOut);
        public static readonly IEasingFunction DefaultEaseIn = CreateFrozenQuinticEase(EasingMode.EaseIn);
        public static readonly IEasingFunction DefaultEaseInOut = CreateFrozenQuinticEase(EasingMode.EaseInOut);

        public static readonly IEasingFunction ExpoEaseOut = CreateFrozenExpoEase(EasingMode.EaseOut, 5.5);
        public static readonly IEasingFunction SpringEaseOut = CreateFrozenBackEase(EasingMode.EaseOut, 0.24);
        public static readonly IEasingFunction SpringSoftEaseOut = CreateFrozenBackEase(EasingMode.EaseOut, 0.16);

        private static readonly DependencyProperty FadeTokenProperty =
            DependencyProperty.RegisterAttached("FadeToken", typeof(int), typeof(AnimationHelper), new PropertyMetadata(0));

        private static IEasingFunction CreateFrozenQuinticEase(EasingMode mode)
        {
            QuinticEase ease = new QuinticEase { EasingMode = mode };
            if (ease.CanFreeze) ease.Freeze();
            return ease;
        }

        private static IEasingFunction CreateFrozenExpoEase(EasingMode mode, double exponent)
        {
            ExponentialEase ease = new ExponentialEase { EasingMode = mode, Exponent = exponent };
            if (ease.CanFreeze) ease.Freeze();
            return ease;
        }

        private static IEasingFunction CreateFrozenBackEase(EasingMode mode, double amplitude)
        {
            BackEase ease = new BackEase { EasingMode = mode, Amplitude = amplitude };
            if (ease.CanFreeze) ease.Freeze();
            return ease;
        }

        private static int NextFadeToken(UIElement elem)
        {
            int next = ((int)elem.GetValue(FadeTokenProperty)) + 1;
            elem.SetValue(FadeTokenProperty, next);
            return next;
        }

        private static void AttachTokenizedCompleted(UIElement elem, int token, AnimationTimeline anim, Action onCompleted)
        {
            if (elem == null || anim == null || onCompleted == null) return;
            anim.Completed += delegate
            {
                if ((int)elem.GetValue(FadeTokenProperty) == token)
                {
                    onCompleted();
                }
            };
        }

        public static void FadeIn(UIElement elem, double durationMs = 180, Action onCompleted = null)
        {
            if (elem == null) return;
            int token = NextFadeToken(elem);
            DoubleAnimation anim = new DoubleAnimation
            {
                From = 0.0,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseOut
            };
            AttachTokenizedCompleted(elem, token, anim, onCompleted);
            elem.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        public static void FadeOut(UIElement elem, double durationMs = 140, Action onCompleted = null)
        {
            if (elem == null) return;
            int token = NextFadeToken(elem);
            DoubleAnimation anim = new DoubleAnimation
            {
                From = elem.Opacity,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseIn
            };
            AttachTokenizedCompleted(elem, token, anim, onCompleted);
            elem.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        public static void ScaleAndFadeIn(UIElement elem, ScaleTransform st, double fromScale = 0.94, double durationMs = 200, Action onCompleted = null)
        {
            if (elem == null || st == null) return;
            FadeIn(elem, durationMs, onCompleted);

            DoubleAnimation scaleAnim = new DoubleAnimation
            {
                From = fromScale,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseOut
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        public static void ScaleAndFadeOut(UIElement elem, ScaleTransform st, double toScale = 0.95, double durationMs = 140, Action onCompleted = null)
        {
            if (elem == null || st == null) return;
            FadeOut(elem, durationMs, onCompleted);

            DoubleAnimation scaleAnim = new DoubleAnimation
            {
                From = st.ScaleX,
                To = toScale,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseIn
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        public static void SlideDownAndFadeIn(UIElement elem, TranslateTransform tt, double fromY = -18.0, double durationMs = 180, Action onCompleted = null)
        {
            if (elem == null || tt == null) return;
            FadeIn(elem, durationMs, onCompleted);

            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = fromY,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseOut
            };
            tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);
        }

        public static void SlideUpAndFadeOut(UIElement elem, TranslateTransform tt, double toY = -14.0, double durationMs = 130, Action onCompleted = null)
        {
            if (elem == null || tt == null) return;
            FadeOut(elem, durationMs, onCompleted);

            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = tt.Y,
                To = toY,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseIn
            };
            tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);
        }

        public static void SlideRightAndFadeIn(UIElement elem, TranslateTransform tt, double fromX = -80.0, double durationMs = 240, Action onCompleted = null)
        {
            if (elem == null || tt == null) return;
            FadeIn(elem, durationMs, onCompleted);

            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = fromX,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseOut
            };
            tt.BeginAnimation(TranslateTransform.XProperty, slideAnim);
        }

        public static void SlideLeftAndFadeOut(UIElement elem, TranslateTransform tt, double toX = -80.0, double durationMs = 180, Action onCompleted = null)
        {
            if (elem == null || tt == null) return;
            FadeOut(elem, durationMs, onCompleted);

            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = tt.X,
                To = toX,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseIn
            };
            tt.BeginAnimation(TranslateTransform.XProperty, slideAnim);
        }

        public static void SpringPopIn(UIElement elem, ScaleTransform st, double fromScale = 0.88, double durationMs = 250, Action onCompleted = null)
        {
            if (elem == null) return;
            double fadeDuration = Math.Min(durationMs, Math.Max(120.0, durationMs * 0.72));
            FadeIn(elem, fadeDuration, st == null ? onCompleted : null);

            if (st == null) return;
            int token = (int)elem.GetValue(FadeTokenProperty);
            DoubleAnimation scaleAnim = new DoubleAnimation
            {
                From = fromScale,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = SpringEaseOut
            };
            AttachTokenizedCompleted(elem, token, scaleAnim, onCompleted);
            st.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        public static void SpringSlideDownIn(UIElement elem, TranslateTransform tt, ScaleTransform st, double fromY = -14.0, double durationMs = 240, Action onCompleted = null)
        {
            if (elem == null) return;
            double fadeDuration = Math.Min(durationMs, Math.Max(120.0, durationMs * 0.70));
            FadeIn(elem, fadeDuration, (tt == null && st == null) ? onCompleted : null);

            int token = (int)elem.GetValue(FadeTokenProperty);
            bool callbackAttached = false;

            if (tt != null)
            {
                DoubleAnimation slideAnim = new DoubleAnimation
                {
                    From = fromY,
                    To = 0.0,
                    Duration = TimeSpan.FromMilliseconds(durationMs),
                    EasingFunction = SpringSoftEaseOut
                };
                if (onCompleted != null)
                {
                    AttachTokenizedCompleted(elem, token, slideAnim, onCompleted);
                    callbackAttached = true;
                }
                tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);
            }

            if (st != null)
            {
                DoubleAnimation scaleAnim = new DoubleAnimation
                {
                    From = 0.94,
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(durationMs),
                    EasingFunction = SpringEaseOut
                };
                if (!callbackAttached && onCompleted != null)
                {
                    AttachTokenizedCompleted(elem, token, scaleAnim, onCompleted);
                }
                st.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            }
        }

        public static void AnimateScale(ScaleTransform st, double toScale, double durationMs = 140)
        {
            if (st == null) return;
            TimeSpan dur = TimeSpan.FromMilliseconds(durationMs);
            DoubleAnimation animX = new DoubleAnimation
            {
                To = toScale,
                Duration = dur,
                EasingFunction = DefaultEaseOut
            };
            DoubleAnimation animY = new DoubleAnimation
            {
                To = toScale,
                Duration = dur,
                EasingFunction = DefaultEaseOut
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, animX);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, animY);
        }

        public static void AnimateOpacity(UIElement elem, double toOpacity, double durationMs = 150)
        {
            if (elem == null) return;
            NextFadeToken(elem);
            double clamped = Math.Max(0.0, Math.Min(1.0, toOpacity));
            DoubleAnimation anim = new DoubleAnimation
            {
                To = clamped,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseOut
            };
            elem.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        public static void AnimateWidth(FrameworkElement elem, double toWidth, double durationMs = 220)
        {
            if (elem == null) return;
            double currentWidth = double.IsNaN(elem.Width) ? elem.ActualWidth : elem.Width;
            if (double.IsNaN(currentWidth)) currentWidth = 0.0;
            double targetWidth = Math.Max(0.0, toWidth);

            DoubleAnimation anim = new DoubleAnimation
            {
                From = currentWidth,
                To = targetWidth,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = DefaultEaseOut
            };
            elem.BeginAnimation(FrameworkElement.WidthProperty, anim);
        }

        public static void StaggerFadeSlideIn(IList<UIElement> items, double staggerMs = 16, double fromY = 10.0, double durationMs = 220)
        {
            if (items == null || items.Count == 0) return;

            for (int i = 0; i < items.Count; i++)
            {
                UIElement item = items[i];
                if (item == null) continue;

                double delayMs = Math.Min(i, 24) * Math.Max(0.0, staggerMs);
                TimeSpan begin = TimeSpan.FromMilliseconds(delayMs);
                TimeSpan dur = TimeSpan.FromMilliseconds(durationMs);

                NextFadeToken(item);
                item.Opacity = 0.0;

                TranslateTransform tt = EnsureTranslateTransform(item);
                tt.Y = fromY;

                DoubleAnimation fadeAnim = new DoubleAnimation
                {
                    From = 0.0,
                    To = 1.0,
                    BeginTime = begin,
                    Duration = dur,
                    EasingFunction = DefaultEaseOut
                };
                DoubleAnimation slideAnim = new DoubleAnimation
                {
                    From = fromY,
                    To = 0.0,
                    BeginTime = begin,
                    Duration = dur,
                    EasingFunction = DefaultEaseOut
                };

                item.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
                tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);
            }
        }

        private static TranslateTransform EnsureTranslateTransform(UIElement elem)
        {
            Transform existing = elem.RenderTransform;
            TranslateTransform direct = existing as TranslateTransform;
            if (direct != null && !direct.IsFrozen) return direct;

            TransformGroup group = existing as TransformGroup;
            if (group != null && !group.IsFrozen)
            {
                for (int i = 0; i < group.Children.Count; i++)
                {
                    TranslateTransform childTt = group.Children[i] as TranslateTransform;
                    if (childTt != null && !childTt.IsFrozen) return childTt;
                }
                TranslateTransform added = new TranslateTransform();
                group.Children.Add(added);
                return added;
            }

            TranslateTransform created = new TranslateTransform();
            if (existing == null || existing == Transform.Identity)
            {
                elem.RenderTransform = created;
            }
            else
            {
                TransformGroup wrapped = new TransformGroup();
                wrapped.Children.Add(existing);
                wrapped.Children.Add(created);
                elem.RenderTransform = wrapped;
            }
            return created;
        }
    }
}
