using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace BillCraft;

/// Movement that is started from code; hover effects are in Looks.axaml.
static class Motion
{
    static Animation Go(int wait, int time, Easing ease, params (AvaloniaProperty What, object From, object To)[] changes)
    {
        var from = new KeyFrame { Cue = new Cue(0) };
        var to = new KeyFrame { Cue = new Cue(1) };
        foreach (var (what, a, b) in changes) { from.Setters.Add(new Setter(what, a)); to.Setters.Add(new Setter(what, b)); }
        // Backwards: during the wait it already looks as it will start.
        return new Animation { Delay = TimeSpan.FromMilliseconds(wait), Duration = TimeSpan.FromMilliseconds(time), Easing = ease, FillMode = FillMode.Backward, Children = { from, to } };
    }

    /// Fades in while gliding up into place.
    public static void Rise(Control c, int wait = 0, double distance = 18, int time = 320)
    {
        if (c != null) _ = Go(wait, time, new CubicEaseOut(), (Visual.OpacityProperty, 0d, 1d), (TranslateTransform.YProperty, distance, 0d)).RunAsync(c);
    }

    /// The lines of a list, one shortly after the other.
    public static void Cascade(ItemsControl list, int from = 0, int step = 32)
    {
        list.UpdateLayout(); // so that the lines exist before they are first drawn
        for (var i = from; i < Math.Min(list.ItemCount, from + 16); i++) Rise(list.ContainerFromIndex(i), (i - from) * step);
    }

    /// A dialog: the background dims while the box springs up. Closing fades it away.
    public static async void Panel(Border panel, bool open)
    {
        if (open == (panel.Tag as string == "open")) return;
        panel.Tag = open ? "open" : "";
        panel.IsHitTestVisible = open;
        if (open)
        {
            panel.IsVisible = true;
            _ = Go(0, 180, new CubicEaseOut(), (Visual.OpacityProperty, 0d, 1d)).RunAsync(panel);
            _ = Go(0, 300, new BackEaseOut(), (ScaleTransform.ScaleXProperty, 0.9, 1d), (ScaleTransform.ScaleYProperty, 0.9, 1d)).RunAsync(panel.Child);
            return;
        }
        await Go(0, 130, new CubicEaseOut(), (Visual.OpacityProperty, 1d, 0d)).RunAsync(panel);
        if (panel.Tag as string != "open") panel.IsVisible = false;
    }

    /// Something slow that goes on for as long as it is looked at. It picks up where it stopped.
    public class Loop
    {
        readonly DispatcherTimer timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) }; // 30 a second is plenty
        public Loop(Action<double> draw)
        {
            var t = 0d;
            timer.Tick += (_, _) => draw(t += 0.033);
            draw(0);
        }
        public bool Running { get => timer.IsEnabled; set => timer.IsEnabled = value; }
    }
}
