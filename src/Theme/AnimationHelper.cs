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

        private static double SafeDouble(double val, double fallback)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return fallback;
            return val;
        }

        private static TimeSpan SafeDuration(double durationMs, double fallbackMs)
        {
            if (double.IsNaN(durationMs) || double.IsInfinity(durationMs) || durationMs < 0.0)
            {
                durationMs = fallbackMs;
            }
            return TimeSpan.FromMilliseconds(durationMs);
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
                Duration = SafeDuration(durationMs, 180.0),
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
                From = Math.Max(0.0, Math.Min(1.0, SafeDouble(elem.Opacity, 1.0))),
                To = 0.0,
                Duration = SafeDuration(durationMs, 140.0),
                EasingFunction = DefaultEaseIn
            };
            AttachTokenizedCompleted(elem, token, anim, onCompleted);
            elem.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        public static void ScaleAndFadeIn(UIElement elem, ScaleTransform st, double fromScale = 0.94, double durationMs = 200, Action onCompleted = null)
        {
            if (elem == null) return;
            FadeIn(elem, durationMs, onCompleted);
            if (st == null || st.IsFrozen) return;

            DoubleAnimation scaleAnim = new DoubleAnimation
            {
                From = SafeDouble(fromScale, 0.94),
                To = 1.0,
                Duration = SafeDuration(durationMs, 200.0),
                EasingFunction = DefaultEaseOut
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        public static void ScaleAndFadeOut(UIElement elem, ScaleTransform st, double toScale = 0.95, double durationMs = 140, Action onCompleted = null)
        {
            if (elem == null) return;
            FadeOut(elem, durationMs, onCompleted);
            if (st == null || st.IsFrozen) return;

            DoubleAnimation scaleAnim = new DoubleAnimation
            {
                From = SafeDouble(st.ScaleX, 1.0),
                To = SafeDouble(toScale, 0.95),
                Duration = SafeDuration(durationMs, 140.0),
                EasingFunction = DefaultEaseIn
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        public static void SlideDownAndFadeIn(UIElement elem, TranslateTransform tt, double fromY = -18.0, double durationMs = 180, Action onCompleted = null)
        {
            if (elem == null) return;
            FadeIn(elem, durationMs, onCompleted);
            if (tt == null || tt.IsFrozen) return;

            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = SafeDouble(fromY, -18.0),
                To = 0.0,
                Duration = SafeDuration(durationMs, 180.0),
                EasingFunction = DefaultEaseOut
            };
            tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);
        }

        public static void SlideUpAndFadeOut(UIElement elem, TranslateTransform tt, double toY = -14.0, double durationMs = 130, Action onCompleted = null)
        {
            if (elem == null) return;
            FadeOut(elem, durationMs, onCompleted);
            if (tt == null || tt.IsFrozen) return;

            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = SafeDouble(tt.Y, 0.0),
                To = SafeDouble(toY, -14.0),
                Duration = SafeDuration(durationMs, 130.0),
                EasingFunction = DefaultEaseIn
            };
            tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);
        }

        public static void SlideRightAndFadeIn(UIElement elem, TranslateTransform tt, double fromX = -80.0, double durationMs = 240, Action onCompleted = null)
        {
            if (elem == null) return;
            FadeIn(elem, durationMs, onCompleted);
            if (tt == null || tt.IsFrozen) return;

            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = SafeDouble(fromX, -80.0),
                To = 0.0,
                Duration = SafeDuration(durationMs, 240.0),
                EasingFunction = DefaultEaseOut
            };
            tt.BeginAnimation(TranslateTransform.XProperty, slideAnim);
        }

        public static void SlideLeftAndFadeOut(UIElement elem, TranslateTransform tt, double toX = -80.0, double durationMs = 180, Action onCompleted = null)
        {
            if (elem == null) return;
            FadeOut(elem, durationMs, onCompleted);
            if (tt == null || tt.IsFrozen) return;

            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = SafeDouble(tt.X, 0.0),
                To = SafeDouble(toX, -80.0),
                Duration = SafeDuration(durationMs, 180.0),
                EasingFunction = DefaultEaseIn
            };
            tt.BeginAnimation(TranslateTransform.XProperty, slideAnim);
        }

        public static void SpringPopIn(UIElement elem, ScaleTransform st, double fromScale = 0.88, double durationMs = 250, Action onCompleted = null)
        {
            if (elem == null) return;
            double safeDur = SafeDouble(durationMs, 250.0);
            if (safeDur < 0.0) safeDur = 250.0;
            double fadeDuration = Math.Min(safeDur, Math.Max(120.0, safeDur * 0.72));
            bool canAnimateScale = (st != null && !st.IsFrozen);
            FadeIn(elem, fadeDuration, canAnimateScale ? null : onCompleted);

            if (!canAnimateScale) return;
            int token = (int)elem.GetValue(FadeTokenProperty);
            DoubleAnimation scaleAnim = new DoubleAnimation
            {
                From = SafeDouble(fromScale, 0.88),
                To = 1.0,
                Duration = SafeDuration(safeDur, 250.0),
                EasingFunction = SpringEaseOut
            };
            AttachTokenizedCompleted(elem, token, scaleAnim, onCompleted);
            st.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        public static void SpringSlideDownIn(UIElement elem, TranslateTransform tt, ScaleTransform st, double fromY = -14.0, double durationMs = 240, Action onCompleted = null)
        {
            if (elem == null) return;
            double safeDur = SafeDouble(durationMs, 240.0);
            if (safeDur < 0.0) safeDur = 240.0;
            double fadeDuration = Math.Min(safeDur, Math.Max(120.0, safeDur * 0.70));
            bool canSlide = (tt != null && !tt.IsFrozen);
            bool canScale = (st != null && !st.IsFrozen);
            FadeIn(elem, fadeDuration, (!canSlide && !canScale) ? onCompleted : null);

            int token = (int)elem.GetValue(FadeTokenProperty);
            bool callbackAttached = false;

            if (canSlide)
            {
                DoubleAnimation slideAnim = new DoubleAnimation
                {
                    From = SafeDouble(fromY, -14.0),
                    To = 0.0,
                    Duration = SafeDuration(safeDur, 240.0),
                    EasingFunction = SpringSoftEaseOut
                };
                if (onCompleted != null)
                {
                    AttachTokenizedCompleted(elem, token, slideAnim, onCompleted);
                    callbackAttached = true;
                }
                tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);
            }

            if (canScale)
            {
                DoubleAnimation scaleAnim = new DoubleAnimation
                {
                    From = 0.94,
                    To = 1.0,
                    Duration = SafeDuration(safeDur, 240.0),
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
            if (st == null || st.IsFrozen) return;
            TimeSpan dur = SafeDuration(durationMs, 140.0);
            double safeTarget = SafeDouble(toScale, 1.0);
            DoubleAnimation animX = new DoubleAnimation
            {
                To = safeTarget,
                Duration = dur,
                EasingFunction = DefaultEaseOut
            };
            DoubleAnimation animY = new DoubleAnimation
            {
                To = safeTarget,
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
            double safeTarget = SafeDouble(toOpacity, 1.0);
            double clamped = Math.Max(0.0, Math.Min(1.0, safeTarget));
            DoubleAnimation anim = new DoubleAnimation
            {
                To = clamped,
                Duration = SafeDuration(durationMs, 150.0),
                EasingFunction = DefaultEaseOut
            };
            elem.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        public static void AnimateWidth(FrameworkElement elem, double toWidth, double durationMs = 220)
        {
            if (elem == null) return;
            double currentWidth = (double.IsNaN(elem.Width) || double.IsInfinity(elem.Width)) ? elem.ActualWidth : elem.Width;
            if (double.IsNaN(currentWidth) || double.IsInfinity(currentWidth) || currentWidth < 0.0) currentWidth = 0.0;
            double safeTo = (double.IsNaN(toWidth) || double.IsInfinity(toWidth)) ? currentWidth : toWidth;
            double targetWidth = Math.Max(0.0, safeTo);

            DoubleAnimation anim = new DoubleAnimation
            {
                From = currentWidth,
                To = targetWidth,
                Duration = SafeDuration(durationMs, 220.0),
                EasingFunction = DefaultEaseOut
            };
            elem.BeginAnimation(FrameworkElement.WidthProperty, anim);
        }

        public static void StaggerFadeSlideIn(IList<UIElement> items, double staggerMs = 16, double fromY = 10.0, double durationMs = 220)
        {
            if (items == null || items.Count == 0) return;
            double safeStagger = Math.Max(0.0, SafeDouble(staggerMs, 16.0));
            double safeFromY = SafeDouble(fromY, 10.0);
            TimeSpan dur = SafeDuration(durationMs, 220.0);

            for (int i = 0; i < items.Count; i++)
            {
                UIElement item = items[i];
                if (item == null) continue;

                double delayMs = Math.Min(i, 24) * safeStagger;
                TimeSpan begin = TimeSpan.FromMilliseconds(delayMs);

                NextFadeToken(item);
                item.Opacity = 0.0;

                TranslateTransform tt = EnsureTranslateTransform(item);
                tt.Y = safeFromY;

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
                    From = safeFromY,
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
            if (direct != null)
            {
                if (!direct.IsFrozen) return direct;
                TranslateTransform cloned = new TranslateTransform(SafeDouble(direct.X, 0.0), SafeDouble(direct.Y, 0.0));
                elem.RenderTransform = cloned;
                return cloned;
            }

            TransformGroup group = existing as TransformGroup;
            if (group != null)
            {
                if (group.IsFrozen)
                {
                    group = group.Clone();
                    elem.RenderTransform = group;
                }
                for (int i = 0; i < group.Children.Count; i++)
                {
                    TranslateTransform childTt = group.Children[i] as TranslateTransform;
                    if (childTt != null)
                    {
                        if (childTt.IsFrozen)
                        {
                            childTt = new TranslateTransform(SafeDouble(childTt.X, 0.0), SafeDouble(childTt.Y, 0.0));
                            group.Children[i] = childTt;
                        }
                        return childTt;
                    }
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
                wrapped.Children.Add(existing.IsFrozen ? existing.Clone() : existing);
                wrapped.Children.Add(created);
                elem.RenderTransform = wrapped;
            }
            return created;
        }
    }
}
