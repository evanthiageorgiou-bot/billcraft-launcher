// Stands in for the game engine, and for the game when it is named horizon-client.
// Files in the folder STUB_STATE say what it should pretend; it logs what it was asked there.
using System.Diagnostics;

var state = Environment.GetEnvironmentVariable("STUB_STATE")!;
bool Has(string f) => File.Exists(Path.Combine(state, f));
void Put(string f) => File.WriteAllText(Path.Combine(state, f), "");
int Fail(string why) { Console.Error.WriteLine(why); return 1; }
if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "horizon-client") { Thread.Sleep(4000); return 0; }

var c = string.Join(" ", args);
for (var n = 0; n < 100; n++)
    try { File.AppendAllText(Path.Combine(state, "log.txt"), string.Join("|", args) + "\n"); break; }
    catch (IOException) { Thread.Sleep(15); }

var own = Path.Combine(state, "own").Replace("\\", "\\\\");
var home = Path.Combine(state, "home").Replace("\\", "\\\\");
switch (c)
{
    case "account list --json":
        Console.WriteLine(Has("signedin") ? """{"accounts":[{"name":"TestPlayer","uuid":"x","selected":true}],"owner":true}""" : """{"accounts":[],"owner":false}""");
        return 0;
    case "account sign-in":
        Console.Error.WriteLine($"To sign in, open {(Has("badlink") ? "https://microsoft.com.evil.example/link" : "https://www.microsoft.com/link")} in a browser and enter the code ABCD1234");
        for (var i = 0; i < 200; i++) { Thread.Sleep(50); if (Has("approve")) { Put("signedin"); Console.WriteLine("Signed in as TestPlayer."); return 0; } }
        return 1;
    case "versions --installed --json":
        Console.WriteLine(Has("installed") ? """{"installed":["v1"],"selected":"v1"}""" : """{"installed":[],"selected":null}""");
        return 0;
    case "install latest": Thread.Sleep(200); Put("installed"); return 0;
    case "prepare --download":
        Thread.Sleep(Has("slowprep") ? 15000 : 200);
        if (Has("noprep")) return Fail("Not enough disk space.");
        Put("ready");
        return 0;
    case "instance list --json":
        var mine = """,{"id":"own","name":"My own","kind":"own","home":"OWN","selected":false,"played_secs":4000,"java":{"minecraft":"1.21.11","loader":{"kind":"fabric","version":"0.20.1"}}}""";
        Console.WriteLine("""[{"id":"horizon","name":"Horizon","kind":"default","home":"HOME","selected":true,"java":null}""".Replace("HOME", home) + (Has("two") ? mine.Replace("OWN", own) : "") + "]");
        return 0;
    case "instance versions --json": Console.WriteLine("""[{"id":"26.4.1"},{"id":"1.21.11"}]"""); return 0;
}
if (args[0] == "play")
{
    Thread.Sleep(200);
    if (!Has("ready")) return Fail("v1 is not prepared yet. Prepare it first.");
    var game = Path.Combine(state, OperatingSystem.IsWindows() ? "horizon-client.exe" : "horizon-client");
    File.Copy(Environment.ProcessPath!, game, true);
    Process.Start(new ProcessStartInfo(game) { UseShellExecute = false, CreateNoWindow = true })!.WaitForExit();
    return 0;
}
if (c.StartsWith("worlds list")) { Console.WriteLine("""[{"folder":"W 1","name":"World one","mode":"Survival","version":"1.21.11","size":5000000,"path":"/none"}]"""); return 0; }
if (c.StartsWith("multiplayer list")) { Console.WriteLine("""[{"name":"Pals","address":"play.example.org"}]"""); return 0; }
if (c.StartsWith("mods list") || c.StartsWith("packs list") || c.StartsWith("screenshots list") || c.StartsWith("mods search")) { Console.WriteLine("[]"); return 0; }
if (args[0] is "worlds" or "multiplayer" or "instance" or "account") { Console.WriteLine("{}"); return 0; }
Console.Error.WriteLine("unknown command");
return 2;
