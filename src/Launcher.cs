using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace BillCraft
{
    /// The window: its frame, the rail, playing and signing in. The pages are in the other files.
    partial class Launcher
    {
        static readonly string TestGameDir = Environment.GetEnvironmentVariable("BILLCRAFT_GAME"); // a stand-in for testing
        static readonly string ChoiceFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BillCraft.choice.txt");
        const string IconFile = "billcraft-icon"; // a modpack's picture, kept in its folder
        static readonly string[] Pages = { "HomePage", "ContentPage", "StorePage", "ListPage", "SettingsPage" };
        static readonly string[] Panels = { "CreatePanel", "PickPanel", "AskPanel" }, Animated = Panels.Concat(new[] { "SignInPanel" }).ToArray();

        public readonly Window Window;
        readonly Engine engine = new Engine();
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly DispatcherTimer hush = new DispatcherTimer();
        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly TextBlock status;
        readonly Queue<Func<Task<string>>> waiting = new Queue<Func<Task<string>>>();
        readonly Dictionary<string, int> loads = new Dictionary<string, int>();
        List<GameVersion> versions = new List<GameVersion>();
        GameVersion current;
        GameSettings settings;
        Mode mode = Mode.Find("smooth");
        string background = "glow", wanted;
        string page = "HomePage", code, link;
        bool busy;               // a change is being made: create, delete, add a mod
        bool launching, playing; // the game is being set up or started, then runs; changes go on beside it
        bool cancelled, railShown;
        string launched;         // the version that is launching
        DateTime started, stepBegan;

        public Launcher()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
            using (var r = new StreamReader(s))
                Window = (Window)XamlReader.Parse(Motion.Prepare(r.ReadToEnd()));
            status = Find<TextBlock>("Status");
            settings = new GameSettings(TestGameDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "horizon"));
            ReadChoice();
            ShowBackground();
            SetUpFrame();
            SetUpHome();
            SetUpContent();
            SetUpStore();
            SetUpLists();
            SetUpCreate();
            SetUpSettings();
            SetUpAmbience();
            watch.Tick += delegate
            {
                if (!GameOpened()) return;
                watch.Stop();
                playing = true;
                Window.WindowState = WindowState.Minimized;
                Refresh();
            };
            Window.Loaded += delegate
            {
                if (engine.Present) Load("start", async () => { await Task.WhenAll(ShowPlayer(), LoadVersions()); ShowHome(); }, null);
                else ShowHome();
                Enter("HomePage");
            };
            Refresh();
        }

        T Find<T>(string name) { return (T)Window.FindName(name); }
        void Click(string button, Action action) { Find<ButtonBase>(button).Click += delegate { Guard(action); }; }
        void Show(string name, bool on)
        {
            if (Animated.Contains(name)) { Motion.Panel(Find<Border>(name), on); return; }
            var e = Find<FrameworkElement>(name);
            if (name == "Toast" && on && e.Visibility != Visibility.Visible) Motion.Rise(e, 0, 40);
            e.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        /// The background drifts and Launch glows, but only while the window is in use:
        /// never behind another window, minimised or during a game.
        void SetUpAmbience()
        {
            var move = ((TransformGroup)Find<Image>("Scene").RenderTransform).Children;
            foreach (ScaleTransform s in move.OfType<ScaleTransform>()) s.ScaleX = s.ScaleY = 1.22; // room to move in
            var loop = new Motion.Loop(Window)
                .Sway(Find<Image>("Scene"), "(UIElement.RenderTransform).(TransformGroup.Children)[1].(RotateTransform.Angle)", -5, 5, 19)
                .Sway(Find<Image>("Scene"), "(UIElement.RenderTransform).(TransformGroup.Children)[2].(TranslateTransform.X)", -46, 46, 14)
                .Sway(Find<Image>("Scene"), "(UIElement.RenderTransform).(TransformGroup.Children)[2].(TranslateTransform.Y)", -26, 26, 11)
                .Sway(Find<FrameworkElement>("LaunchGlow"), "Opacity", 0.22, 0.8, 1.7);
            Action look = () => loop.Run(Window.IsActive && Window.WindowState != WindowState.Minimized && !playing);
            clock.Tick += delegate { ShowClock(); };
            Window.Activated += delegate { look(); };
            Window.Deactivated += delegate { look(); };
            Window.StateChanged += delegate { look(); };
        }

        void SetUpFrame()
        {
            Click("CloseWindow", Window.Close);
            Click("Minimise", () => Window.WindowState = WindowState.Minimized);
            Click("Maximise", () => Window.WindowState = Window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            Window.StateChanged += delegate
            {
                // Windows hangs a maximised window over the screen's edges by its border.
                var full = Window.WindowState == WindowState.Maximized;
                Find<Grid>("Root").Margin = new Thickness(full ? 8 : 0);
                Find<Button>("Maximise").Content = full ? "\uE923" : "\uE922";
            };
            Window.Closed += delegate { engine.StopSignIn(); };
            Window.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                foreach (var p in Panels) Show(p, false);
            };
            Click("GoStore", () => Open("StorePage"));
            Click("GoCreate", OpenCreate);
            Click("GoSettings", () => Open("SettingsPage"));
            Click("Account", OpenAccounts);
            Click("ClosePick", () => Show("PickPanel", false));
            Click("AddAccount", () => { Show("PickPanel", false); if (launching) { Tell("Wait until the game has started.", true); return; } Work(async () => { await GetEngine(); await SignIn(); return "Signed in as " + await ShowPlayer() + "."; }); });
            Click("AskNo", () => Show("AskPanel", false));
            Click("CopyCode", () => { Clipboard.SetText(code); Process.Start(link); });
            Click("CancelSignIn", () => { cancelled = true; engine.StopSignIn(); });
            OnRow("Rail", (row, action) => { Choose((GameVersion)row.Item); Open("HomePage"); });
            Window.Drop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) AddFiles(files);
            };
            hush.Tick += delegate { hush.Stop(); if (!busy) Show("Toast", false); };
        }

        /// Calls back with the line and the number of the button pressed in it.
        void OnRow(string list, Action<Row, string> action)
        {
            Find<ItemsControl>(list).AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                var button = e.OriginalSource as Button;
                var row = button == null ? null : button.DataContext as Row;
                if (row != null) Guard(() => action(row, button.Tag as string));
            }));
            // A switch also changes when its line is first shown; then it agrees with the line.
            RoutedEventHandler flip = (s, e) =>
            {
                var box = e.OriginalSource as CheckBox;
                var row = box == null ? null : box.DataContext as Row;
                if (row != null && box.IsChecked != row.On) Guard(() => action(row, "switch"));
            };
            Find<ItemsControl>(list).AddHandler(ToggleButton.CheckedEvent, flip);
            Find<ItemsControl>(list).AddHandler(ToggleButton.UncheckedEvent, flip);
        }

        public bool Ready { get { return versions.Count > 0; } }

        /// For taking pictures: a page, a list, a kind of content, "create", or "=name" of a version.
        public void Visit(string where)
        {
            if (where[0] == '=') Choose(versions.First(v => v.Name == where.Substring(1)));
            else if (where == "create") OpenCreate();
            else if (where == "worlds" || where == "shots" || where == "servers") OpenList(where);
            else if (where.EndsWith("Page")) Open(where);
            else OpenContent(where);
        }

        /// Goes to a page and fills it.
        public void Open(string name)
        {
            page = name;
            foreach (var p in Pages) Show(p, p == name);
            foreach (var p in Panels) Show(p, false);
            if (name == "HomePage") ShowHome();
            else if (name == "StorePage") OpenStore();
            else if (name == "SettingsPage") ShowSettings();
            Enter(name);
        }

        /// A page glides in; the home page brings its cards in one by one.
        void Enter(string name)
        {
            if (name != "HomePage") { Motion.Rise(Find<FrameworkElement>(name), 0, 22, 300); return; }
            var n = 0;
            foreach (var part in new[] { "VersionName", "CardMods", "CardShots", "CardWorlds", "CardPacks", "CardShaders", "CardServers", "CardGraphics" })
                Motion.Rise(Find<FrameworkElement>(part), 45 * n++, 24, 380);
        }

        // Versions

        async Task LoadVersions()
        {
            var found = await engine.GameVersions();
            versions = found.OrderBy(v => v.BuiltIn ? 0 : 1).ToList(); // BillCraft's own first
            current = versions.FirstOrDefault(v => v.Id == wanted) ?? versions.FirstOrDefault(v => v.BuiltIn) ?? versions.FirstOrDefault();
            UseSettings();
            ShowRail();
        }

        void UseSettings() { if (current != null) settings = new GameSettings(current.BuiltIn && TestGameDir != null ? TestGameDir : current.Home); }

        void ShowRail()
        {
            var rows = versions.Select(v => new Row { Title = v.Name, Item = v, Chosen = v == current, Icon = v.BuiltIn ? Art.ReadLogo() : Art.ReadFile(Path.Combine(v.Home, IconFile), 90) }).ToList();
            Find<ItemsControl>("Rail").ItemsSource = rows;
            if (!railShown) Motion.Cascade(Find<ItemsControl>("Rail"), 0, 55);
            railShown = true;
        }

        void Choose(GameVersion v)
        {
            current = v;
            wanted = v.Id;
            UseSettings();
            SaveChoice();
            foreach (Row r in Find<ItemsControl>("Rail").Items) r.Chosen = r.Item == v;
            Refresh();
        }

        // What the player picked last time: mode, frame limit, then a line each for background and version.

        void ReadChoice()
        {
            string[] lines;
            try { lines = File.ReadAllLines(ChoiceFile); }
            catch (IOException) { lines = new string[0]; }
            catch (UnauthorizedAccessException) { lines = new string[0]; }
            var first = lines.Length == 0 ? new string[0] : lines[0].Trim().Split(' ');
            mode = (first.Length == 0 ? null : Mode.Find(first[0])) ?? mode;
            Find<CheckBox>("Steady").IsChecked = first.Length < 2 || first[1] != "uncapped";
            if (lines.Length > 1 && lines[1] != "") background = lines[1];
            if (lines.Length > 2 && lines[2] != "") wanted = lines[2];
        }

        void SaveChoice()
        {
            try { File.WriteAllLines(ChoiceFile, new[] { mode.Id + (Steady ? " steady" : " uncapped"), background, wanted ?? "" }); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { } // only the remembered choice is lost
        }

        bool Steady { get { return Find<CheckBox>("Steady").IsChecked == true; } }

        void ShowBackground()
        {
            Find<Image>("Scene").Source = (Art.Backgrounds.Contains(background) ? null : Art.ReadFile(background, 1600))
                ?? Art.Background(Art.Backgrounds.Contains(background) ? background : "glow");
            Find<Border>("Shade").Background = new SolidColorBrush(Color.FromArgb((byte)(background == "plain" ? 0 : Art.Backgrounds.Contains(background) && background != "valley" ? 90 : 165), 14, 16, 15));
        }

        // Telling the player what is going on

        void Refresh()
        {
            Find<Button>("Play").IsEnabled = !launching;
            Find<Button>("Restore").IsEnabled = settings.HasBackup && !launching;
            var words = playing ? "Playing" : launching ? "Starting" : engine.Present ? "Launch" : "Set up and play";
            Find<Button>("Play").Content = words;
            AutomationProperties.SetName(Find<Button>("Play"), words);
            Find<Button>("Play").FontSize = words.Length > 8 ? 15 : 18;
            Show("Progress", busy);
            Show("SetupBar", launching && !playing);
            Badge(playing ? "Playing" : launching ? "Starting" : busy ? "Working" : "Ready", (launching || busy) && !playing ? "#FFB74D" : "#66BB6A");
        }

        void Badge(string text, string colour)
        {
            Find<TextBlock>("Badge").Text = text;
            Find<System.Windows.Shapes.Ellipse>("Dot").Fill = (Brush)new BrushConverter().ConvertFromString(colour);
        }

        /// Shows a message at the bottom. It goes away by itself unless a job is still running.
        void Tell(string text, bool problem)
        {
            status.Text = text;
            status.Foreground = problem ? new SolidColorBrush(Color.FromRgb(255, 171, 160)) : Brushes.White;
            Show("Toast", true);
            hush.Stop();
            hush.Interval = TimeSpan.FromSeconds(problem ? 20 : 7);
            hush.Start();
        }

        void Say(string text) { Tell(text, false); }

        void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Tell("That didn't work: " + e.Message, true); }
        }

        /// Does jobs that change something, one after the other, and tells how each went.
        /// A game being set up or played doesn't hold them up.
        async void Work(Func<Task<string>> job)
        {
            if (busy) { waiting.Enqueue(job); Say("Next up, when the current job is done."); return; }
            busy = true;
            Refresh();
            string message = null, problem = null;
            try { message = await job(); }
            catch (Exception e) { problem = e.Message; }
            busy = false;
            Show("SignInPanel", false);
            Refresh();
            End(message, problem);
            if (waiting.Count > 0) Work(waiting.Dequeue());
        }

        /// Work on a version's own files, which its running game must not lose.
        void WorkOn(GameVersion v, Func<Task<string>> job)
        {
            if (launching && launched == v.Id) Tell(playing ? "Close " + v.Name + " first." : v.Name + " is starting. Try again when it's closed.", true);
            else Work(job);
        }

        void End(string message, string problem)
        {
            if (cancelled) Say("Sign-in cancelled.");
            else if (problem != null) { Badge("Problem", "#FF6B5E"); Tell("That didn't work: " + problem, true); }
            else if (message != null) Say(message);
            else Show("Toast", false);
            cancelled = false;
        }

        /// Sets up and plays the chosen version.
        async void Launch(string extra)
        {
            if (launching) { Tell(playing ? "The game is already running." : "The game is already starting.", true); return; }
            launching = true;
            launched = current == null ? null : current.Id;
            Step("Getting ready");
            clock.Start();
            Refresh();
            string message = null, problem = null;
            try { message = await Play(extra); }
            catch (Exception e) { problem = e.Message; }
            watch.Stop();
            clock.Stop();
            var wasPlaying = playing;
            launching = playing = false;
            Show("SignInPanel", false);
            if (Window.WindowState == WindowState.Minimized && wasPlaying) Window.WindowState = WindowState.Normal;
            Refresh();
            if (page == "HomePage") ShowHome();
            if (message != null || problem != null || cancelled) End(message, problem);
        }

        /// Shows a step of setting up along the bottom, with the time it has taken so far.
        void Step(string text, string note = "")
        {
            Find<TextBlock>("SetupText").Text = text;
            Find<TextBlock>("SetupNote").Text = note;
            stepBegan = DateTime.Now;
            ShowClock();
        }

        void ShowClock()
        {
            var t = DateTime.Now - stepBegan;
            Find<TextBlock>("SetupTime").Text = t.TotalSeconds < 3 ? "" : (int)t.TotalMinutes + ":" + t.Seconds.ToString("00");
        }
        /// Fills a part of the window. A newer load of the same part makes an older one stop mattering:
        /// Newest says whether what was read may still be shown.
        async void Load(string part, Func<Task> job, TextBlock problems)
        {
            int n;
            loads.TryGetValue(part, out n);
            loads[part] = ++n;
            try { await job(); }
            catch (Exception e) { if (loads[part] == n && problems != null) problems.Text = "That didn't load: " + e.Message; }
        }

        Func<bool> Newest(string part) { var n = loads[part]; return () => loads[part] == n; }

        /// Asks before a job. A second answer with a job of its own can be offered beside it.
        void Ask(string title, string text, string yes, Func<Task<string>> job, string other = null, Func<Task<string>> otherJob = null)
        {
            var second = Find<Button>("AskOther");
            second.Content = other;
            second.Visibility = other == null ? Visibility.Collapsed : Visibility.Visible;
            askedOther = otherJob;
            Find<TextBlock>("AskTitle").Text = title;
            Find<TextBlock>("AskText").Text = text;
            var button = Find<Button>("AskYes");
            button.Content = yes;
            button.Background = new SolidColorBrush(other == null ? Color.FromRgb(198, 40, 40) : Color.FromRgb(56, 142, 60)); // red only for deleting
            asked = job;
            if (!askReady) { askReady = true; Click("AskYes", () => { Show("AskPanel", false); Work(asked); }); Click("AskOther", () => { Show("AskPanel", false); Work(askedOther); }); }
            Show("AskPanel", true);
            Find<Button>("AskNo").Focus();
        }
        Func<Task<string>> asked, askedOther;
        bool askReady;

        // Playing

        static bool GameRunning { get { return Process.GetProcessesByName("horizon-client").Length > 0; } }

        /// Whether the game started by this Launch has opened its window.
        bool GameOpened()
        {
            var v = versions.FirstOrDefault(x => x.Id == launched);
            if (v == null || v.Minecraft == null) return GameRunning;
            return Process.GetProcessesByName("javaw").Concat(Process.GetProcessesByName("java")).Any(p =>
            {
                try { return p.StartTime > started && p.MainWindowHandle != IntPtr.Zero; }
                catch (Exception) { return false; } // it ended, or belongs to someone else
            });
        }

        async Task GetEngine()
        {
            if (engine.Present) return;
            if (fetching == null || fetching.IsFaulted) fetching = engine.Download(p => { if (launching) Find<TextBlock>("SetupNote").Text = p + "%"; else Say("Downloading the game engine... " + p + "%"); });
            await fetching;
        }
        Task fetching; // one download, however many wait for it

        /// Everything between pressing Launch and the game closing. Steps already done are skipped.
        async Task<string> Play(string extra)
        {
            if (GameRunning) return "The game is already running. Close it first.";
            if (!engine.Present) Step("Downloading the game engine");
            await GetEngine();
            Step("Checking your account");
            if (current == null) await LoadVersions();
            var v = current;
            launched = v == null ? null : v.Id;
            var fast = v == null || v.Minecraft == null;
            var installed = !fast || await engine.Version() != null;
            // The download doesn't wait for the sign-in.
            var install = installed ? null : engine.Run("install latest");
            if (await ShowPlayer() == null) { Step("Waiting for you to sign in"); await SignIn(); await ShowPlayer(); }
            if (install != null)
            {
                Step("Downloading the game");
                Check(await install);
                await Prepare();
            }
            new GameSettings(v == null || v.BuiltIn && TestGameDir != null ? TestGameDir ?? settings.Folder : v.Home).Apply(mode, Steady);
            var game = await Start(v, extra);
            if (fast && !playing && game.Code != 0 && game.LastLine.IndexOf("not prepared", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                await Prepare();
                game = await Start(v, extra);
            }
            Check(game);
            await LoadVersions(); // the new play time
            return null;
        }

        async Task Prepare()
        {
            Step("Getting the game files ready", "Only the first time. You can use the rest of BillCraft meanwhile.");
            var r = await engine.Run("prepare --download");
            if (r.Code != 0) r = await engine.Run("prepare --download"); // once more: it keeps the steps that worked
            Check(r);
        }

        Task<Engine.Result> Start(GameVersion v, string extra)
        {
            Step("Starting " + (v == null ? "the game" : v.Name));
            started = DateTime.Now;
            watch.Start();
            // A Java version says what it downloads the first time.
            return engine.Run("play" + (v == null ? "" : " --instance " + Engine.Quote(v.Id)) + extra,
                line => Window.Dispatcher.BeginInvoke(new Action(() => { if (launching && !playing) Find<TextBlock>("SetupNote").Text = line; })));
        }
        static void Check(Engine.Result r)
        {
            if (r.Code != 0) throw new InvalidOperationException(r.LastLine == "" ? "the game stopped with code " + r.Code + "." : r.LastLine);
        }

        // The account

        async Task<string> ShowPlayer()
        {
            var name = await engine.Player();
            var face = Find<TextBlock>("Face");
            face.Text = name == null ? "\uE77B" : name.Substring(0, 1).ToUpper();
            face.FontFamily = name == null ? (FontFamily)Window.FindResource("Glyphs") : Window.FontFamily;
            var button = Find<Button>("Account");
            button.ToolTip = name ?? "Sign in";
            AutomationProperties.SetName(button, name ?? "Sign in");
            return name;
        }

        void OpenAccounts()
        {
            Find<TextBlock>("PickTitle").Text = "Accounts";
            Find<TextBlock>("PickText").Text = "Loading...";
            Find<ItemsControl>("PickRows").ItemsSource = null;
            Show("AddAccount", true);
            Show("PickPanel", true);
            Load("pick", async () =>
            {
                var still = Newest("pick");
                var players = engine.Present ? await engine.Players() : new List<Player>();
                if (!still()) return;
                Find<TextBlock>("PickText").Text = players.Count == 0 ? "Sign in with the Microsoft account that owns Minecraft: Java Edition." : "The game plays as the account you choose.";
                Find<ItemsControl>("PickRows").ItemsSource = players.Select(p => new Row { Title = p.Name, Detail = "Microsoft account", Item = p, First = p.Selected ? "Playing" : "Play as", FirstOn = !p.Selected, Third = "Sign out" }).ToList();
                Motion.Cascade(Find<ItemsControl>("PickRows"));
            }, Find<TextBlock>("PickText"));
        }

        void AccountPicked(Player p, string action)
        {
            Show("PickPanel", false);
            Work(async () =>
            {
                if (action == "1") await engine.PlayAs(p.Id); else await engine.SignOut(p.Id);
                await ShowPlayer();
                return action == "1" ? "The game now plays as " + p.Name + "." : "Signed out " + p.Name + ".";
            });
        }

        /// Microsoft gives a short code to type on its own page, so no password passes through here.
        async Task SignIn()
        {
            var refused = false;
            var said = new Regex(@"open (\S+) in a browser and enter the code (\S+)");
            var r = await engine.Run("account sign-in", line => Window.Dispatcher.BeginInvoke(new Action(() =>
            {
                var m = said.Match(line);
                if (!m.Success) return;
                Uri address;
                var microsoft = Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out address) && address.Scheme == "https"
                    && (address.Host == "microsoft.com" || address.Host.EndsWith(".microsoft.com") || address.Host.EndsWith(".microsoftonline.com") || address.Host.EndsWith(".live.com"));
                if (!microsoft) { refused = true; engine.StopSignIn(); return; }
                link = address.AbsoluteUri;
                code = m.Groups[2].Value;
                Find<TextBlock>("Code").Text = code;
                Show("SignInPanel", true);
                Find<Button>("CopyCode").Focus();
            })));
            Show("SignInPanel", false);
            Find<TextBlock>("Code").Text = "";
            if (refused) throw new InvalidOperationException("the sign-in page wasn't Microsoft's, so it was stopped.");
            if (r.Code != 0 && !cancelled && r.LastLine.StartsWith("To sign in")) throw new InvalidOperationException("the sign-in ended before it was finished. Try again.");
            Check(r);
        }

        /// Opens a web page, and nothing else a reply might name.
        static void Browse(string address)
        {
            if (address != null && address.StartsWith("https://", StringComparison.Ordinal)) Process.Start(address);
        }

        static void OpenDirectory(string folder)
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\""));
        }
    }
}
