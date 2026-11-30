using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FamilyDocs;

/// <summary>Small, quick animations used across the app.</summary>
public static class Anim
{
    /// <summary>Turned off for screenshots.</summary>
    public static bool Enabled { get; set; } = true;

    private static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction EaseIn = new CubicEase { EasingMode = EasingMode.EaseIn };

    private static DoubleAnimation A(double from, double to, int ms, int delay = 0, IEasingFunction ease = null) =>
        new(from, to, TimeSpan.FromMilliseconds(ms))
        {
            BeginTime = TimeSpan.FromMilliseconds(delay),
            EasingFunction = ease ?? EaseOut,
        };

    private static TranslateTransform Translate(UIElement el)
    {
        if (el.RenderTransform is TranslateTransform t) return t;
        if (el.RenderTransform is TransformGroup g && g.Children.OfType<TranslateTransform>().FirstOrDefault() is { } t2) return t2;
        var nt = new TranslateTransform();
        el.RenderTransform = nt;
        return nt;
    }

    /// <summary>Fade in + slide up a little (lists, headers).</summary>
    public static void Enter(UIElement el, int delayMs = 0, double dy = 12, int ms = 280)
    {
        if (!Enabled || el == null) return;
        el.Opacity = 0;
        el.BeginAnimation(UIElement.OpacityProperty, A(0, 1, ms, delayMs));
        Translate(el).BeginAnimation(TranslateTransform.YProperty, A(dy, 0, ms, delayMs));
    }

    /// <summary>Fade in + slide in from the side (content area when switching person).</summary>
    public static void SlideIn(UIElement el, double dx = -24, int ms = 300)
    {
        if (!Enabled || el == null) return;
        el.BeginAnimation(UIElement.OpacityProperty, A(0, 1, ms));
        Translate(el).BeginAnimation(TranslateTransform.XProperty, A(dx, 0, ms));
    }

    /// <summary>Window content opens with a soft zoom + fade.</summary>
    public static void PopIn(FrameworkElement el, int ms = 240)
    {
        if (!Enabled || el == null) return;
        var st = new ScaleTransform(0.96, 0.96);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = st;
        el.BeginAnimation(UIElement.OpacityProperty, A(0, 1, ms));
        st.BeginAnimation(ScaleTransform.ScaleXProperty, A(0.96, 1, ms));
        st.BeginAnimation(ScaleTransform.ScaleYProperty, A(0.96, 1, ms));
    }

    /// <summary>Quick left-right shake (wrong password, missing field).</summary>
    public static void Shake(UIElement el)
    {
        if (!Enabled || el == null) return;
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(420) };
        double[] xs = { 0, -10, 9, -7, 5, -3, 0 };
        for (int i = 0; i < xs.Length; i++)
            a.KeyFrames.Add(new EasingDoubleKeyFrame(xs[i], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(i * 60))));
        Translate(el).BeginAnimation(TranslateTransform.XProperty, a);
    }

    /// <summary>Slides an element up from the bottom (toast), or back down and hides it.</summary>
    public static void ToastShow(UIElement el)
    {
        el.Visibility = Visibility.Visible;
        if (!Enabled) return;
        el.BeginAnimation(UIElement.OpacityProperty, A(0, 1, 220));
        Translate(el).BeginAnimation(TranslateTransform.YProperty, A(60, 0, 320, 0, new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut }));
    }

    public static void ToastHide(UIElement el)
    {
        if (!Enabled) { el.Visibility = Visibility.Collapsed; return; }
        var fade = A(1, 0, 200, 0, EaseIn);
        fade.Completed += (_, _) => { if (el.Opacity < 0.05) el.Visibility = Visibility.Collapsed; };
        el.BeginAnimation(UIElement.OpacityProperty, fade);
        Translate(el).BeginAnimation(TranslateTransform.YProperty, A(0, 50, 200, 0, EaseIn));
    }

    /// <summary>Gentle endless floating (empty-state icon).</summary>
    public static void Float(UIElement el)
    {
        if (!Enabled || el == null) return;
        var a = new DoubleAnimation(0, -7, TimeSpan.FromMilliseconds(1600))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Translate(el).BeginAnimation(TranslateTransform.YProperty, a);
    }

    /// <summary>Badge "pop" when a count appears.</summary>
    public static void Pulse(FrameworkElement el)
    {
        if (!Enabled || el == null) return;
        var st = new ScaleTransform(1, 1);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = st;
        var a = new DoubleAnimation(1.35, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = new ElasticEase { Oscillations = 2, Springiness = 4 } };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    /// <summary>Animates every window when it opens (registered once at start-up).</summary>
    public static void RegisterWindowAnimation()
    {
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is Window w && w.Content is FrameworkElement c) PopIn(c);
        }));
    }
}
