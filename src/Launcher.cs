using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace BillCraft
{
    class Launcher
    {
        // The game engine is Horizon. The BILLCRAFT_ variables point the app at stand-ins for testing.
        static readonly string Horizon = Environment.GetEnvironmentVariable("BILLCRAFT_HORIZON") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Horizon Launcher\horizon-launcher.exe");
        static readonly string GameDir = Environment.GetEnvironmentVariable("BILLCRAFT_GAME") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "horizon");
        static readonly string ChoiceFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BillCraft.choice.txt");

        public readonly Window Window;
        readonly GameSettings settings = new GameSettings(GameDir);
        readonly List<RadioButton> cards = new List<RadioButton>();
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Button play, open, restore;
        readonly CheckBox steady;
        readonly TextBlock status;
        Mode mode;
        bool busy, playing;

        public Launcher()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
                Window = (Window)XamlReader.Load(s);
            play = Find<Button>("Play");
            open = Find<Button>("Account");
            restore = Find<Button>("Restore");
            steady = Find<CheckBox>("Steady");
            status = Find<TextBlock>("Status");
            Find<Image>("Scene").Source = Art.Scene();

            var saved = ReadChoice();
            steady.IsChecked = saved.Length < 2 || saved[1] != "uncapped";
            foreach (var m in Mode.All) AddCard(m);
            Select(Mode.Find(saved[0]) ?? Mode.Find("smooth"));

            play.Click += delegate { Guard(Play); };
            open.Click += delegate { Guard(OpenAccount); };
            restore.Click += delegate { Guard(RestoreSettings); };
            steady.Checked += delegate { SaveChoice(); };
            steady.Unchecked += delegate { SaveChoice(); };
            watch.Tick += delegate { if (GameRunning) { watch.Stop(); Window.WindowState = WindowState.Minimized; playing = true; Refresh(); status.Text = "The game is running."; } };
            Window.Activated += delegate { Refresh(); };
            Window.SourceInitialized += delegate
            {
                var on = 1; // dark title bar
                DwmSetWindowAttribute(new WindowInteropHelper(Window).Handle, 20, ref on, 4);
            };
            Refresh();
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        T Find<T>(string name) { return (T)Window.FindName(name); }
        static bool Installed { get { return File.Exists(Horizon); } }
        static bool GameRunning { get { return Process.GetProcessesByName("horizon-client").Length > 0; } }

        void AddCard(Mode m)
        {
            var card = new RadioButton { Style = (Style)Window.FindResource("Card"), Content = m, Tag = Art.Card(m.Id) };
            AutomationProperties.SetAutomationId(card, "Card-" + m.Id);
            AutomationProperties.SetName(card, m.Blurb);
            card.Checked += delegate { Select(m); SaveChoice(); };
            cards.Add(card);
            Find<Canvas>("Modes").Children.Add(card);
        }

        /// Brings a mode's card to the front and fans the other two out behind it.
        void Select(Mode m)
        {
            if (mode == m) return;
            mode = m;
            var chosen = Array.IndexOf(Mode.All, m);
            var side = -1;
            for (var i = 0; i < cards.Count; i++)
            {
                var front = i == chosen;
                Canvas.SetLeft(cards[i], front ? 170 : side < 0 ? -2 : 386);
                Canvas.SetTop(cards[i], front ? 30 : 48);
                Panel.SetZIndex(cards[i], front ? 1 : 0);
                var shape = new TransformGroup();
                shape.Children.Add(new ScaleTransform(front ? 1.06 : 0.94, front ? 1.06 : 0.94));
                shape.Children.Add(new RotateTransform(front ? 0 : side * 8));
                cards[i].RenderTransform = shape;
                if (!front) side = 1;
            }
            cards[chosen].IsChecked = true;
            Find<TextBlock>("Blurb").Text = m.Blurb;
            Find<TextBlock>("ViewDistance").Text = m.Value("renderDistance") + " chunks";
            Find<TextBlock>("Sharpness").Text = m.Value("resolutionScale") + "%";
        }

        static string[] ReadChoice()
        {
            try { return File.ReadAllText(ChoiceFile).Trim().Split(' '); }
            catch (IOException) { return new[] { "smooth" }; }
        }

        void SaveChoice()
        {
            try { File.WriteAllText(ChoiceFile, mode.Id + (steady.IsChecked == true ? " steady" : " uncapped")); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { } // only the remembered choice is lost
        }

        void Refresh()
        {
            restore.IsEnabled = settings.HasBackup && !busy;
            Find<TextBlock>("BackupText").Text = settings.HasBackup ? "Backed up" : "Not changed yet";
            open.IsEnabled = Installed;
            Badge(playing ? "Playing" : busy ? "Starting" : Installed ? "Ready" : "Set up needed", busy || !Installed ? "#FF971C" : "#AFE16F");
            if (busy) return;
            SetPlay(Installed ? "PLAY BILLCRAFT" : "SET UP BILLCRAFT");
            status.Text = !Installed
                ? "First time only. Downloads the fast game engine, Horizon (about 95 MB), from its official releases."
                : settings.Ready ? "BillCraft 26.4" : "Play once to sign in and set up. Your mode starts from the second time.";
        }

        void SetPlay(string text)
        {
            play.Content = "\u25B6   " + text;
            AutomationProperties.SetName(play, text);
        }

        void Badge(string text, string colour)
        {
            Find<TextBlock>("Badge").Text = text;
            Find<System.Windows.Shapes.Ellipse>("Dot").Fill = (Brush)new BrushConverter().ConvertFromString(colour);
        }

        void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Done(); status.Text = "That didn't work: " + e.Message; }
        }

        void Done() { busy = playing = false; watch.Stop(); play.IsEnabled = true; Refresh(); }

        void Play()
        {
            if (!Installed) { SetUp(); return; }
            if (GameRunning) { status.Text = "The game is already running. Close it first to change modes."; return; }
            settings.Apply(mode, steady.IsChecked == true);

            // Horizon checks the Microsoft sign-in and that the account owns Minecraft.
            var p = new Process { EnableRaisingEvents = true };
            p.StartInfo = new ProcessStartInfo(Horizon, "play")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            var lastError = "";
            p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) lastError = e.Data; };
            p.OutputDataReceived += delegate { };
            p.Exited += delegate
            {
                p.WaitForExit(); // lets the last error line arrive
                var code = p.ExitCode;
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    Done();
                    if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
                    if (code == 0) return;
                    Badge("Problem", "#FF6B5E");
                    status.Text = "BillCraft couldn't start: " + lastError + ". Try Account and mods to sign in.";
                }));
            };
            p.Start();
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();
            busy = true;
            play.IsEnabled = false;
            Refresh();
            status.Text = "Starting the game...";
            watch.Start();
        }

        async void SetUp()
        {
            busy = true;
            play.IsEnabled = false;
            Refresh();
            Badge("Setting up", "#FF971C");
            status.Text = "Downloading...";
            string message;
            try
            {
                var file = await EngineSetup.Download(p => status.Text = "Downloading... " + p + "%");
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = false });
                message = "Finish the setup window that opened, then come back here to play.";
            }
            catch (Exception e) { message = "Setup didn't work: " + e.Message + "."; }
            Done();
            status.Text = message;
        }

        void OpenAccount() { Process.Start(new ProcessStartInfo(Horizon) { UseShellExecute = false }); }

        void RestoreSettings()
        {
            if (GameRunning) { status.Text = "Close the game first, then restore your old settings."; return; }
            settings.Restore();
            Refresh();
            status.Text = "Your old settings are back. Pressing Play applies a mode again.";
        }
    }
}
