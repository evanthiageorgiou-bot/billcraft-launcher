using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BillCraft.Checks;

/// On GitHub, results also go on the run's own page.
static class Report
{
    public static string Scenario = "";
    public static void Say(bool bad, string what)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            Console.WriteLine($"::{(bad ? "error" : "notice")} title={Environment.GetEnvironmentVariable("RUNNER_OS")} {Scenario}::{what.Replace("\r", "").Replace("\n", "%0A")}");
    }
}

/// Uses the window the way a person does: looks for things on it and clicks them with a mouse.
class Hand(MainWindow window, string pictures)
{
    public int Failed, Passed;

    static async Task Beat() { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); await Task.Delay(25); Dispatcher.UIThread.RunJobs(DispatcherPriority.Background); }
    public static async Task Rest(int ms) { var end = Environment.TickCount64 + ms; do await Beat(); while (Environment.TickCount64 < end); }

    public T Get<T>(string name) where T : Control => window.FindControl<T>(name) ?? throw new Exception("no control called " + name);
    public string Text(string name) => window.FindControl<Control>(name) is TextBlock { IsEffectivelyVisible: true } t ? t.Text ?? "" : null;
    public bool Shown(string name) => window.FindControl<Control>(name)?.IsEffectivelyVisible == true;

    /// Something visible that a screen reader would call this.
    public Control Named(string name) => window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.IsEffectivelyVisible && c is Button && AutomationProperties.GetName(c) == name);

    public Task Click(string name) => Click(() => Get<Control>(name), name);
    public Task ClickNamed(string name) => Click(() => Named(name) ?? throw new Exception("nothing called " + name), name);

    async Task Click(Func<Control> find, string name)
    {
        find().BringIntoView();
        await Rest(120);
        var c = find(); // a list may have been drawn again meanwhile, with new buttons in the same places
        var middle = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), window) ?? throw new Exception(name + " isn't on the window");
        // Something lying over it would get a person's click instead.
        var hit = window.InputHitTest(middle) as Visual;
        if (hit == null || !(hit == c || c.IsVisualAncestorOf(hit))) throw new Exception($"{name} is covered by {hit?.GetType().Name} {(hit as Control)?.Name} at {middle}");
        window.MouseMove(middle);
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        await Rest(120);
    }

    public async Task Type(string box, string text)
    {
        await Click(box);
        Get<TextBox>(box).SelectAll();
        window.KeyTextInput(text);
        await Beat();
    }

    public async Task Expect(string what, Func<bool> ok, int seconds = 15)
    {
        var began = Environment.TickCount64;
        while (!ok())
        {
            if (Environment.TickCount64 - began > seconds * 1000)
            {
                Failed++;
                Report.Say(true, $"{what} [{Text("Badge")} | {Text("Status")} | {Text("SetupText")} | {Text("SetupNote")} | {Text("FoundText")} | {Text("OwnedCount")}]");
                Console.WriteLine($"FAIL {what}  [{Text("Badge")} | {Text("Status")} | {Text("SetupText")} | {Text("FoundText")} | {Text("OwnedCount")}]");
                Picture("fail-" + Failed);
                return;
            }
            await Beat();
        }
        Passed++;
        Console.WriteLine($"PASS {what} ({(Environment.TickCount64 - began) / 1000.0:0.0}s)");
    }

    public void Picture(string name)
    {
        Directory.CreateDirectory(pictures);
#pragma warning disable CS0618
        window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, name + ".png"));
#pragma warning restore CS0618
    }
}
