using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace BillCraft;

/// The window: its frame, the rail, playing and signing in. The pages are in the other files.
public partial class MainWindow : Window
{
    const string IconFile = "billcraft-icon"; // a modpack's picture, kept in its folder
    static readonly string ChoiceFile = Path.Combine(Places.Data, "BillCraft.choice.txt");

    readonly Engine engine = new();
    readonly DispatcherTimer watch = new() { Interval = TimeSpan.FromSeconds(1) }, clock = new() { Interval = TimeSpan.FromSeconds(1) }, hush = new();
    readonly Queue<Func<Task<string>>> waiting = new();
    readonly Dictionary<string, int> loads = [];
    Motion.Loop ambience;
    List<GameVersion> versions = [];
    GameVersion current;
    Mode mode = Mode.Find("smooth");
    string background = "glow", wanted, page = "HomePage", code, link;
    bool busy;               // a change is being made: create, delete, add a mod
    bool launching, playing; // the game is being set up or started, then runs; changes go on beside it
    bool cancelled, railShown;
    string launched;         // the version that is launching
    DateTime started, stepBegan;
    Task fetching;           // one engine download, however many wait for it
    Func<Task<string>> asked, askedOther;

    Control[] Pages => [HomePage, ContentPage, StorePage, ListPage, SettingsPage];
    Border[] Panels => [CreatePanel, PickPanel, AskPanel];

    public MainWindow()
    {
        InitializeComponent();
        Directory.CreateDirectory(Places.Data);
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
        watch.Tick += (_, _) =>
        {
            var v = versions.FirstOrDefault(x => x.Id == launched);
            if (!(v?.Minecraft == null ? Places.GameRunning : Places.JavaGameSince(started))) return;
            watch.Stop();
            playing = true;
            WindowState = WindowState.Minimized;
            Refresh();
        };
        Opened += (_, _) =>
        {
            if (engine.Present) Load("start", async () => { await Task.WhenAll(ShowPlayer(), LoadVersions()); ShowHome(); }, null);
            else ShowHome();
            Enter(HomePage);
        };
        Refresh();
    }

    // Avalonia finds a page's parts by name, so these stay small.
    void Press(Button b, Action action) => b.Click += (_, _) => Guard(action);
    static void Post(Action action) => Dispatcher.UIThread.Post(action);

    void SetUpFrame()
    {
        if (OperatingSystem.IsWindows())
        {
            // The title bar is BillCraft's own. Other systems keep theirs above it.
            WindowDecorations = WindowDecorations.BorderOnly;
            ExtendClientAreaToDecorationsHint = true;
            WindowButtons.IsVisible = true;
            Press(Minimise, () => WindowState = WindowState.Minimized);
            Press(Maximise, () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            Press(CloseWindow, Close);
            PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) MaximiseIcon.Data = (Geometry)this.FindResource(WindowState == WindowState.Maximized ? "I.Normal" : "I.Maximise"); };
            PropertyChanged += (_, e) => { if (e.Property == OffScreenMarginProperty) Root.Margin = OffScreenMargin; };
        }
        TitleBar.PointerPressed += (_, e) =>
        {
            if (!OperatingSystem.IsWindows() || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else BeginMoveDrag(e);
        };
        Closed += (_, _) => { engine.StopSignIn(); ambience.Running = false; };
        AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Escape) foreach (var p in Panels) Motion.Panel(p, false); }, RoutingStrategies.Tunnel);
        Press(GoStore, () => Open(StorePage));
        Press(GoCreate, OpenCreate);
        Press(GoSettings, () => Open(SettingsPage));
        Press(Account, OpenAccounts);
        Press(ClosePick, () => Motion.Panel(PickPanel, false));
        Press(AddAccount, () =>
        {
            Motion.Panel(PickPanel, false);
            if (launching) { Tell("Wait until the game has started.", true); return; }
            Work(async () => { await GetEngine(); await SignIn(); return "Signed in as " + await ShowPlayer() + "."; });
        });
        Press(AskNo, () => Motion.Panel(AskPanel, false));
        Press(AskYes, () => { Motion.Panel(AskPanel, false); Work(asked); });
        Press(AskOther, () => { Motion.Panel(AskPanel, false); Work(askedOther); });
        CopyCode.Click += async (_, _) =>
        {
            try { if (Clipboard != null) await Clipboard.SetTextAsync(code); }
            catch (Exception) { } // the code can still be typed
            Guard(() => Places.Browse(link));
        };
        Press(CancelSignIn, () => { cancelled = true; engine.StopSignIn(); });
        OnRow(Rail, (row, _) => { Choose((GameVersion)row.Item); Open(HomePage); });
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            var files = e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).Where(f => f != null).ToArray();
            if (files is { Length: > 0 }) AddFiles(files);
        });
        hush.Tick += (_, _) => { hush.Stop(); if (!busy) Toast.IsVisible = false; };
        clock.Tick += (_, _) => ShowClock();
    }

    /// The background drifts and Launch glows, but only while the window is in use:
    /// never behind another window, minimised or during a game.
    void SetUpAmbience()
    {
        var turn = new RotateTransform();
        var move = new TranslateTransform();
        Scene.RenderTransform = new TransformGroup { Children = { new ScaleTransform(1.22, 1.22), turn, move } }; // room to move in
        ambience = new Motion.Loop(t =>
        {
            turn.Angle = 5 * Math.Sin(t / 6.0);
            move.X = 46 * Math.Sin(t / 4.5);
            move.Y = 26 * Math.Cos(t / 3.5);
            LaunchGlow.Opacity = 0.5 + 0.28 * Math.Sin(t * 1.9);
        });
        void Look() => ambience.Running = !Places.Still && IsActive && WindowState != WindowState.Minimized && !playing;
        Activated += (_, _) => Look();
        Deactivated += (_, _) => Look();
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) Look(); };
    }

    /// Calls back with the line and the number of the button pressed in it, or "switch".
    void OnRow(ItemsControl list, Action<Row, string> action)
    {
        list.AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is Button { DataContext: Row row } b and not ToggleButton) Guard(() => action(row, b.Tag as string));
        });
        // A switch also changes when its line is first shown; then it agrees with the line.
        list.AddHandler(ToggleButton.IsCheckedChangedEvent, (_, e) =>
        {
            if (e.Source is ToggleSwitch { DataContext: Row row } s && s.IsChecked != row.On) Guard(() => action(row, "switch"));
        });
    }

    /// Goes to a page and fills it.
    void Open(Control name)
    {
        page = name.Name;
        foreach (var p in Pages) p.IsVisible = p == name;
        foreach (var p in Panels) Motion.Panel(p, false);
        if (name == HomePage) ShowHome();
        else if (name == StorePage) OpenStore();
        else if (name == SettingsPage) ShowSettings();
        Enter(name);
    }

    /// A page glides in; the home page brings its cards in one by one.
    void Enter(Control name)
    {
        if (name != HomePage) { Motion.Rise(name, 0, 22, 300); return; }
        var n = 0;
        foreach (var part in new Control[] { HomeTop, CardMods, CardShots, CardWorlds, CardPacks, CardShaders, CardServers, CardGraphics }) Motion.Rise(part, 45 * n++, 24, 380);
    }

    // Versions

    async Task LoadVersions()
    {
        versions = (await engine.GameVersions()).OrderBy(v => v.BuiltIn ? 0 : 1).ToList(); // BillCraft's own first
        current = versions.FirstOrDefault(v => v.Id == wanted) ?? versions.FirstOrDefault(v => v.BuiltIn) ?? versions.FirstOrDefault();
        Rail.ItemsSource = versions.Select(v => new Row { Title = v.Name, Item = v, Chosen = v == current, Icon = v.BuiltIn ? Art.Logo() : Art.ReadFile(Path.Combine(v.Home, IconFile), 90) }).ToList();
        if (!railShown) Motion.Cascade(Rail, 0, 55);
        railShown = true;
    }

    void Choose(GameVersion v)
    {
        current = v;
        wanted = v.Id;
        SaveChoice();
        foreach (var r in Rail.Items.OfType<Row>()) r.Chosen = r.Item == v;
        Refresh();
    }

    GameSettings SettingsOf(GameVersion v) => v == null ? null : new GameSettings(v.Home);

    // What the player picked last time: mode and frame limit, then a line each for background and version.

    void ReadChoice()
    {
        string[] lines;
        try { lines = File.ReadAllLines(ChoiceFile); }
        catch (IOException) { lines = []; }
        catch (UnauthorizedAccessException) { lines = []; }
        var first = lines.Length == 0 ? [] : lines[0].Trim().Split(' ');
        mode = (first.Length == 0 ? null : Mode.Find(first[0])) ?? mode;
        Steady.IsChecked = first.Length < 2 || first[1] != "uncapped";
        if (lines.Length > 1 && lines[1] != "") background = lines[1];
        if (lines.Length > 2 && lines[2] != "") wanted = lines[2];
    }

    void SaveChoice()
    {
        try { File.WriteAllLines(ChoiceFile, [mode.Id + (Steady.IsChecked == true ? " steady" : " uncapped"), background, wanted ?? ""]); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { } // only the remembered choice is lost
    }

    void ShowBackground()
    {
        var known = Art.Backgrounds.Contains(background);
        Scene.Source = (known ? null : Art.ReadFile(background, 1600)) ?? Art.Background(known ? background : "glow");
        Shade.Background = new SolidColorBrush(Color.FromArgb((byte)(background == "plain" ? 0 : known && background != "valley" ? 90 : 165), 14, 16, 15));
    }

    // Telling the player what is going on

    void Refresh()
    {
        Play.IsEnabled = !launching;
        Restore.IsEnabled = SettingsOf(current)?.HasBackup == true && !launching;
        var words = playing ? "Playing" : launching ? "Starting" : engine.Present ? "Launch" : "Set up and play";
        PlayText.Text = words;
        PlayText.FontSize = words.Length > 8 ? 15 : 18;
        AutomationProperties.SetName(Play, words);
        Progress.IsVisible = busy;
        SetupBar.IsVisible = launching && !playing;
        Light(playing ? "Playing" : launching ? "Starting" : busy ? "Working" : "Ready", (launching || busy) && !playing ? "#FFB74D" : "#66BB6A");
    }

    void Light(string text, string colour) { Badge.Text = text; Dot.Fill = Brush.Parse(colour); }

    /// Shows a message at the bottom. It goes away by itself unless a job is still running.
    void Tell(string text, bool problem)
    {
        Status.Text = text;
        Status.Foreground = problem ? Brush.Parse("#FFABA0") : Brushes.White;
        if (!Toast.IsVisible) { Toast.IsVisible = true; Motion.Rise(Toast, 0, 40); }
        hush.Stop();
        hush.Interval = TimeSpan.FromSeconds(problem ? 20 : 7);
        hush.Start();
    }

    void Say(string text) => Tell(text, false);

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
        Motion.Panel(SignInPanel, false);
        Refresh();
        End(message, problem);
        if (waiting.Count > 0) Work(waiting.Dequeue());
    }

    /// Whether a version's own files must be left alone because its game uses them. Says so if they must.
    bool InUse(GameVersion v)
    {
        if (!launching || launched != v.Id) return false;
        Tell(playing ? "Close " + v.Name + " first." : v.Name + " is starting. Try again when it's closed.", true);
        return true;
    }

    void WorkOn(GameVersion v, Func<Task<string>> job) { if (!InUse(v)) Work(job); }

    void End(string message, string problem)
    {
        if (cancelled) Say("Sign-in cancelled.");
        else if (problem != null) { Light("Problem", "#FF6B5E"); Tell("That didn't work: " + problem, true); }
        else if (message != null) Say(message);
        else Toast.IsVisible = false;
        cancelled = false;
    }

    /// Fills a part of the window. A newer load of the same part makes an older one stop mattering:
    /// Newest says whether what was read may still be shown.
    async void Load(string part, Func<Task> job, TextBlock problems)
    {
        var n = loads[part] = loads.GetValueOrDefault(part) + 1;
        try { await job(); }
        catch (Exception e) { if (loads[part] == n && problems != null) problems.Text = "That didn't load: " + e.Message; }
    }

    Func<bool> Newest(string part) { var n = loads[part]; return () => loads[part] == n; }

    /// Asks before a job. A second answer with a job of its own can be offered beside it.
    void Ask(string title, string text, string yes, Func<Task<string>> job, string other = null, Func<Task<string>> otherJob = null)
    {
        AskTitle.Text = title;
        AskText.Text = text;
        AskYes.Content = yes;
        AskYes.Classes.Set("danger", other == null); // red only for deleting
        AskYes.Classes.Set("strong", other != null);
        AskOther.Content = other;
        AskOther.IsVisible = other != null;
        (asked, askedOther) = (job, otherJob);
        Motion.Panel(AskPanel, true);
        AskNo.Focus();
    }

    // Playing

    /// Sets up and plays the chosen version.
    async void Launch(params string[] extra)
    {
        if (launching) { Tell(playing ? "The game is already running." : "The game is already starting.", true); return; }
        launching = true;
        launched = current?.Id;
        Step("Getting ready");
        clock.Start();
        Refresh();
        string message = null, problem = null;
        try { message = await PlayGame(extra); }
        catch (Exception e) { problem = e.Message; }
        watch.Stop();
        clock.Stop();
        if (WindowState == WindowState.Minimized && playing) WindowState = WindowState.Normal;
        launching = playing = false;
        Motion.Panel(SignInPanel, false);
        Refresh();
        if (page == "HomePage") ShowHome();
        if (message != null || problem != null || cancelled) End(message, problem);
    }

    /// Shows a step of setting up along the bottom, with the time it has taken so far.
    void Step(string text, string note = "")
    {
        SetupText.Text = text;
        SetupNote.Text = note;
        stepBegan = DateTime.Now;
        ShowClock();
    }

    void ShowClock()
    {
        var t = DateTime.Now - stepBegan;
        SetupTime.Text = t.TotalSeconds < 3 ? "" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }

    async Task GetEngine()
    {
        if (engine.Present) return;
        if (fetching == null || fetching.IsFaulted)
            fetching = Task.Run(() => engine.Download(p => Post(() => { if (launching) SetupNote.Text = p + "%"; else Say("Downloading the game engine... " + p + "%"); })));
        await fetching;
    }

    /// Everything between pressing Launch and the game closing. Steps already done are skipped.
    async Task<string> PlayGame(string[] extra)
    {
        if (Places.GameRunning) return "The game is already running. Close it first.";
        if (!engine.Present) Step("Downloading the game engine");
        await GetEngine();
        Step("Checking your account");
        if (current == null) await LoadVersions();
        var v = current;
        launched = v.Id;
        var fast = v.Minecraft == null;
        // The download doesn't wait for the sign-in.
        var install = fast && await engine.Version() == null ? engine.Run("install", "latest") : null;
        if (await ShowPlayer() == null) { Step("Waiting for you to sign in"); await SignIn(); await ShowPlayer(); }
        if (install != null)
        {
            Step("Downloading the game");
            Check(await install);
            await Prepare();
        }
        SettingsOf(v).Apply(mode, Steady.IsChecked == true);
        var game = await Start(v, extra);
        if (fast && !playing && game.Code != 0 && game.LastLine.Contains("not prepared", StringComparison.OrdinalIgnoreCase))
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
        var r = await engine.Run("prepare", "--download");
        if (r.Code != 0) r = await engine.Run("prepare", "--download"); // once more: it keeps the steps that worked
        Check(r);
    }

    Task<Engine.Result> Start(GameVersion v, string[] extra)
    {
        Step("Starting " + v.Name);
        started = DateTime.Now;
        watch.Start();
        // A Java version says what it downloads the first time.
        return engine.Run(["play", "--instance", v.Id, .. extra], line => Post(() => { if (launching && !playing) SetupNote.Text = line; }));
    }

    static void Check(Engine.Result r)
    {
        if (r.Code != 0) throw new InvalidOperationException(r.LastLine == "" ? "the game stopped with code " + r.Code + "." : r.LastLine);
    }

    // The account

    async Task<string> ShowPlayer()
    {
        var name = await engine.Player();
        Face.Text = name == null ? "" : name[..1].ToUpperInvariant();
        FaceIcon.IsVisible = name == null;
        ToolTip.SetTip(Account, name ?? "Sign in");
        AutomationProperties.SetName(Account, name ?? "Sign in");
        return name;
    }

    void OpenAccounts()
    {
        PickTitle.Text = "Accounts";
        PickText.Text = "Loading...";
        PickRows.ItemsSource = null;
        AddAccount.IsVisible = true;
        Motion.Panel(PickPanel, true);
        Load("pick", async () =>
        {
            var still = Newest("pick");
            var players = engine.Present ? await engine.Players() : [];
            if (!still()) return;
            PickText.Text = players.Count == 0 ? "Sign in with the Microsoft account that owns Minecraft: Java Edition." : "The game plays as the account you choose.";
            PickRows.ItemsSource = players.Select(p => new Row { Title = p.Name, Detail = "Microsoft account", Item = p, First = p.Selected ? "Playing" : "Play as", FirstOn = !p.Selected, Third = "Sign out" }).ToList();
            Motion.Cascade(PickRows);
        }, PickText);
    }

    void AccountPicked(Player p, string action)
    {
        Motion.Panel(PickPanel, false);
        Work(async () =>
        {
            await (action == "1" ? engine.PlayAs(p.Id) : engine.SignOut(p.Id));
            await ShowPlayer();
            return action == "1" ? "The game now plays as " + p.Name + "." : "Signed out " + p.Name + ".";
        });
    }

    [GeneratedRegex(@"open (\S+) in a browser and enter the code (\S+)")]
    private static partial Regex SignInLine();

    /// Microsoft gives a short code to type on its own page, so no password passes through here.
    async Task SignIn()
    {
        var refused = false;
        var r = await engine.Run(["account", "sign-in"], line => Post(() =>
        {
            var m = SignInLine().Match(line);
            if (!m.Success) return;
            var microsoft = Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out var address) && address.Scheme == "https"
                && (address.Host == "microsoft.com" || address.Host.EndsWith(".microsoft.com") || address.Host.EndsWith(".microsoftonline.com") || address.Host.EndsWith(".live.com"));
            if (!microsoft) { refused = true; engine.StopSignIn(); return; }
            link = address.AbsoluteUri;
            Code.Text = code = m.Groups[2].Value;
            Motion.Panel(SignInPanel, true);
            CopyCode.Focus();
        }));
        Motion.Panel(SignInPanel, false);
        Code.Text = "";
        if (refused) throw new InvalidOperationException("the sign-in page wasn't Microsoft's, so it was stopped.");
        if (r.Code != 0 && !cancelled && r.LastLine.StartsWith("To sign in")) throw new InvalidOperationException("the sign-in ended before it was finished. Try again.");
        Check(r);
    }

    // Choosing files

    async void PickFiles(string title, string what, string[] patterns, Action<string[]> then, bool many = true)
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = many, FileTypeFilter = [new FilePickerFileType(what) { Patterns = patterns }] });
        var files = picked.Select(f => f.TryGetLocalPath()).Where(f => f != null).ToArray();
        if (files.Length > 0) Guard(() => then(files));
    }
}
