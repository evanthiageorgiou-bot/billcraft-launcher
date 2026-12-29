using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace BillCraft
{
    partial class Launcher
    {
        static readonly string TestGameDir = Environment.GetEnvironmentVariable("BILLCRAFT_GAME"); // a stand-in for testing
        static readonly string ChoiceFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BillCraft.choice.txt");

        public readonly Window Window;
        readonly Engine engine = new Engine();
        GameSettings settings = new GameSettings(TestGameDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "horizon"));
        readonly List<RadioButton> cards = new List<RadioButton>();
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Button play, account, restore;
        readonly CheckBox steady;
        readonly TextBlock status;
        Mode mode;
        bool busy, playing, cancelled;
        string code, link;
        TextBlock voice; // where the running job reports
        DateTime started;
        readonly Queue<KeyValuePair<Func<Task<string>>, TextBlock>> waiting = new Queue<KeyValuePair<Func<Task<string>>, TextBlock>>(); // page jobs asked for while another runs

        public Launcher()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
                Window = (Window)XamlReader.Load(s);
            play = Find<Button>("Play");
            account = Find<Button>("Account");
            restore = Find<Button>("Restore");
            steady = Find<CheckBox>("Steady");
            status = voice = Find<TextBlock>("Status");
            Find<Image>("Scene").Source = Art.Scene();

            var saved = ReadChoice();
            steady.IsChecked = saved.Length < 2 || saved[1] != "uncapped";
            foreach (var m in Mode.All) AddCard(m);
            Select(Mode.Find(saved[0]) ?? Mode.Find("smooth"));

            play.Click += delegate { Work(Play); };
            account.Click += delegate { Work(async () => { await SignIn(); return "Signed in as " + await ShowPlayer() + "."; }); };
            Find<Button>("CopyCode").Click += delegate { Guard(OpenSignInPage); };
            Find<Button>("CancelSignIn").Click += delegate { cancelled = true; engine.StopSignIn(); };
            Window.Closed += delegate { engine.StopSignIn(); };
            SetUpPages();
            restore.Click += delegate { Guard(RestoreSettings); };
            steady.Checked += delegate { SaveChoice(); };
            steady.Unchecked += delegate { SaveChoice(); };
            watch.Tick += delegate { if (GameOpened()) { watch.Stop(); Window.WindowState = WindowState.Minimized; playing = true; Badge("Playing", "#AFE16F"); status.Text = "The game is running."; } };
            Window.Activated += delegate { Refresh(); };
            Window.SourceInitialized += delegate
            {
                var on = 1; // dark title bar
                DwmSetWindowAttribute(new WindowInteropHelper(Window).Handle, 20, ref on, 4);
            };
            Window.Loaded += async delegate
            {
                if (!engine.Present) return;
                try { await Task.WhenAll(ShowPlayer(), LoadVersions()); Refresh(); }
                catch (Exception) { } // only the names are missing; Play reports real problems
            };
            SetPlay("PLAY BILLCRAFT");
            Refresh();
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        T Find<T>(string name) { return (T)Window.FindName(name); }
        static bool GameRunning { get { return Process.GetProcessesByName("horizon-client").Length > 0; } }

        /// Whether the game started by this Play has opened its window.
        bool GameOpened()
        {
            if (Current == null || Current.Minecraft == null) return GameRunning;
            return Process.GetProcessesByName("javaw").Concat(Process.GetProcessesByName("java")).Any(p =>
            {
                try { return p.StartTime > started && p.MainWindowHandle != IntPtr.Zero; }
                catch (Exception) { return false; } // it ended, or belongs to someone else
            });
        }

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
            ShowMode();
        }

        void ShowMode()
        {
            Find<TextBlock>("ViewDistance").Text = mode.Value("renderDistance") + " chunks";
            Find<TextBlock>("Sharpness").Text = (Current == null || Current.Minecraft == null ? mode.Value("resolutionScale") : "100") + "%"; // only the fast engine can lower it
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
            play.IsEnabled = !busy;
            account.IsEnabled = !busy && engine.Present;
            if (busy) return;
            Badge("Ready", "#AFE16F");
            status.Text = Current != null ? Current.Name + (Current.BuiltIn ? "" : ", " + Current.Detail) : engine.Present ? "BillCraft 26.4" : "The first time, BillCraft downloads the game and asks you to sign in.";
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
            catch (Exception e) { voice.Text = "That didn't work: " + e.Message; }
        }

        /// Runs a longer job with the buttons locked, then shows what it returns or why it failed.
        async void Work(Func<Task<string>> job, TextBlock reports = null)
        {
            if (busy)
            {
                if (playing) (reports ?? status).Text = "Close the game first.";
                else if (reports != null && !waiting.Any(j => j.Key == job)) waiting.Enqueue(new KeyValuePair<Func<Task<string>>, TextBlock>(job, reports));
                return;
            }
            voice = reports ?? status;
            busy = true;
            cancelled = false;
            Refresh();
            string message = null, problem = null;
            try { message = await job(); }
            catch (Exception e) { problem = e.Message; }
            watch.Stop();
            busy = playing = false;
            Find<Border>("SignInPanel").Visibility = Visibility.Collapsed;
            if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
            Refresh();
            if (cancelled) voice.Text = "Sign-in cancelled.";
            else if (problem != null) { Badge("Problem", "#FF6B5E"); voice.Text = "That didn't work: " + problem; }
            else if (message != null) voice.Text = message;
            if (waiting.Count == 0) return;
            var job2 = waiting.Dequeue();
            Work(job2.Key, job2.Value);
        }

        void Say(string badge, string text) { Badge(badge, "#FF971C"); voice.Text = text; }

        async Task GetEngine()
        {
            if (engine.Present) return;
            Say("Setting up", "Downloading the game engine...");
            await engine.Download(p => Say("Setting up", "Downloading the game engine... " + p + "%"));
        }

        /// Everything between pressing Play and the game closing. Steps already done are skipped.
        async Task<string> Play()
        {
            if (GameRunning) return "The game is already running. Close it first.";
            await GetEngine();
            Say("Starting", "Checking your account...");
            if (await ShowPlayer() == null) { await SignIn(); await ShowPlayer(); }

            Say("Starting", "Checking the game...");
            await LoadVersions();
            var fast = Current == null || Current.Minecraft == null;
            if (fast && await engine.Version() == null)
            {
                Say("Setting up", "Downloading the game. This can take a few minutes.");
                Check(await engine.Run("install latest"));
                await Prepare();
            }

            settings.Apply(mode, steady.IsChecked == true);
            var game = await Start();
            if (fast && game.Code != 0 && !playing)
            {
                // It never opened: its files may be missing or from an older version.
                await Prepare();
                game = await Start();
            }
            Check(game);
            return null;
        }

        async Task Prepare()
        {
            Say("Setting up", "Getting the game files ready. The first time can take several minutes.");
            Check(await engine.Run("prepare --download"));
        }

        Task<Engine.Result> Start()
        {
            Say("Starting", "Starting the game...");
            started = DateTime.Now;
            watch.Start();
            // A Java version says what it downloads the first time.
            return engine.Run("play", line => Window.Dispatcher.BeginInvoke(new Action(() => { if (busy && !playing) status.Text = line; })));
        }

        static void Check(Engine.Result r)
        {
            if (r.Code != 0) throw new InvalidOperationException(r.LastLine == "" ? "the game stopped with code " + r.Code + "." : r.LastLine);
        }

        async Task<string> ShowPlayer()
        {
            var name = await engine.Player();
            account.Content = name ?? "Sign in";
            account.ToolTip = name == null ? null : "Use another account";
            return name;
        }

        /// Microsoft gives a short code to type on its own page, so no password passes through here.
        async Task SignIn()
        {
            Say("Sign in", "Waiting for you to sign in.");
            var refused = false;
            var said = new Regex(@"open (\S+) in a browser and enter the code (\S+)");
            var r = await engine.Run("account sign-in", line => Window.Dispatcher.BeginInvoke(new Action(() =>
            {
                var m = said.Match(line);
                if (!m.Success) return;
                Uri page;
                var microsoft = Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out page) && page.Scheme == "https"
                    && (page.Host == "microsoft.com" || page.Host.EndsWith(".microsoft.com") || page.Host.EndsWith(".microsoftonline.com") || page.Host.EndsWith(".live.com"));
                if (!microsoft) { refused = true; engine.StopSignIn(); return; }
                link = page.AbsoluteUri;
                code = m.Groups[2].Value;
                Find<TextBlock>("Code").Text = code;
                Find<Border>("SignInPanel").Visibility = Visibility.Visible;
                Find<Button>("CopyCode").Focus();
            })));
            Find<Border>("SignInPanel").Visibility = Visibility.Collapsed;
            Find<TextBlock>("Code").Text = "";
            if (refused) throw new InvalidOperationException("the sign-in page wasn't Microsoft's, so it was stopped.");
            if (r.Code != 0 && !cancelled && r.LastLine.StartsWith("To sign in")) throw new InvalidOperationException("the sign-in ended before it was finished. Try again.");
            Check(r);
        }

        void OpenSignInPage()
        {
            Clipboard.SetText(code);
            Process.Start(link);
        }
        void RestoreSettings()
        {
            if (GameRunning) { status.Text = "Close the game first, then restore your old settings."; return; }
            settings.Restore();
            Refresh();
            status.Text = "Your old settings are back. Pressing Play applies a mode again.";
        }
    }
}
