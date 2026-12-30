using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BillCraft
{
    /// Everything that moves. Nothing does when Windows' "Animation effects" setting is off.
    static class Motion
    {
        public static readonly bool On = SystemParameters.ClientAreaAnimation;
        static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
        static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };

        /// The window's own hover effects are in its XAML; without motion they happen at once.
        public static string Prepare(string xaml) { return On ? xaml : Regex.Replace(xaml, "Duration=\"0:0:[0-9.]+\"", "Duration=\"0:0:0\""); }

        /// From one value to another after a wait. It lets go at the end, so the element keeps its own value.
        static DoubleAnimationUsingKeyFrames Go(double from, double to, int wait, int time, IEasingFunction ease)
        {
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.Zero));
            if (wait > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.FromMilliseconds(wait)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(wait + time), ease));
            return a;
        }

        /// Fades in while gliding up into place.
        public static void Rise(UIElement e, int wait = 0, double distance = 18, int time = 320)
        {
            if (!On || e == null) return;
            var move = new TranslateTransform();
            e.RenderTransform = move;
            e.BeginAnimation(UIElement.OpacityProperty, Go(0, 1, wait, time, Out));
            move.BeginAnimation(TranslateTransform.YProperty, Go(distance, 0, wait, time, Out));
        }

        /// The lines of a list, one shortly after the other.
        public static void Cascade(ItemsControl list, int from = 0, int step = 32)
        {
            if (!On) return;
            list.UpdateLayout(); // so that the lines exist before they are first drawn
            for (var i = from; i < Math.Min(list.Items.Count, from + 16); i++)
                Rise(list.ItemContainerGenerator.ContainerFromIndex(i) as UIElement, (i - from) * step);
        }

        /// A dialog: the background dims while the box springs up. Closing fades it away.
        public static void Panel(Border panel, bool open)
        {
            var was = panel.Tag as string == "open";
            panel.Tag = open ? "open" : "";
            panel.IsHitTestVisible = open;
            if (open == was) return;
            if (!On) { panel.Visibility = open ? Visibility.Visible : Visibility.Collapsed; return; }
            if (open)
            {
                panel.Visibility = Visibility.Visible;
                panel.BeginAnimation(UIElement.OpacityProperty, Go(0, 1, 0, 180, Out));
                var size = new ScaleTransform();
                panel.Child.RenderTransformOrigin = new Point(0.5, 0.5);
                panel.Child.RenderTransform = size;
                size.BeginAnimation(ScaleTransform.ScaleXProperty, Go(0.9, 1, 0, 300, Spring));
                size.BeginAnimation(ScaleTransform.ScaleYProperty, Go(0.9, 1, 0, 300, Spring));
                return;
            }
            var fade = Go(1, 0, 0, 130, Out);
            fade.Completed += delegate { if (panel.Tag as string != "open") panel.Visibility = Visibility.Collapsed; };
            panel.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        /// Things that move for as long as they are looked at.
        public class Loop
        {
            readonly Storyboard story = new Storyboard();
            readonly FrameworkElement owner;
            bool begun;

            public Loop(FrameworkElement owner)
            {
                this.owner = owner;
                Timeline.SetDesiredFrameRate(story, 30); // plenty for something this slow
            }

            public Loop Sway(DependencyObject what, string property, double from, double to, double seconds)
            {
                var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                Storyboard.SetTarget(a, what);
                Storyboard.SetTargetProperty(a, new PropertyPath(property));
                story.Children.Add(a);
                return this;
            }

            public void Run(bool run)
            {
                if (!On) return;
                if (!begun && !run) return;
                if (!begun) { story.Begin(owner, true); begun = true; }
                else if (run) story.Resume(owner);
                else story.Pause(owner);
            }
        }
    }
}
