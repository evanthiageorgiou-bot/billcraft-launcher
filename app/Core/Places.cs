using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BillCraft;

/// What differs between Windows, macOS and Linux.
static class Places
{
    // The BILLCRAFT_ variables point the app at stand-ins for testing.
    static string Test(string name) => Environment.GetEnvironmentVariable("BILLCRAFT_" + name) is { Length: > 0 } v ? v : null;

    /// Where BillCraft keeps its own files. On Windows that is beside the program, as it always was;
    /// elsewhere programs may live where they can't write.
    public static readonly string Data = Test("DATA") ?? (OperatingSystem.IsWindows() ? AppContext.BaseDirectory
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "BillCraft Launcher"));

    public static readonly string Engine = Test("ENGINE") ?? Path.Combine(Data, "engine");
    public static readonly string Releases = Test("RELEASES");
    public static readonly bool Still = Test("STILL") != null; // no slow background movement

    static readonly string Chip = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    /// The engine's download for this computer, or null when there is none.
    public static string EngineDownload =>
        OperatingSystem.IsWindows() ? $"horizon-launcher-windows-{Chip}.zip"
        : OperatingSystem.IsMacOS() ? $"horizon-launcher-macos-{Chip}.zip"
        : OperatingSystem.IsLinux() && Chip == "x64" ? "horizon-launcher-linux-x86_64.tar.gz" : null;

    /// The program inside it. A Mac app has to stay whole, or its signature breaks.
    public static string EngineProgram =>
        OperatingSystem.IsWindows() ? "horizon-launcher.exe" : OperatingSystem.IsMacOS() ? "Horizon.app/Contents/MacOS/horizon-launcher" : "horizon-launcher";

    /// Opens a web page, and nothing else a reply might name.
    public static void Browse(string address)
    {
        if (address != null && address.StartsWith("https://", StringComparison.Ordinal)) Open(address);
    }

    public static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Open(folder);
    }

    public static void Open(string what)
    {
        if (OperatingSystem.IsWindows()) { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); return; }
        var start = new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open") { UseShellExecute = false };
        start.ArgumentList.Add(what);
        Process.Start(start);
    }

    /// Moves a file to the system's trash, where the player can get it back.
    public static void Trash(string file)
    {
        if (OperatingSystem.IsWindows())
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            return;
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var mac = OperatingSystem.IsMacOS();
        var trash = mac ? Path.Combine(home, ".Trash") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Trash");
        var files = mac ? trash : Path.Combine(trash, "files");
        Directory.CreateDirectory(files);
        var name = Path.GetFileName(file);
        for (var n = 2; File.Exists(Path.Combine(files, name)); n++) name = Path.GetFileNameWithoutExtension(file) + " " + n + Path.GetExtension(file);
        if (!mac)
        {
            // Linux desktops read where a file came from out of a note beside it.
            Directory.CreateDirectory(Path.Combine(trash, "info"));
            File.WriteAllText(Path.Combine(trash, "info", name + ".trashinfo"),
                "[Trash Info]\nPath=" + string.Join("/", Path.GetFullPath(file).Split('/').Select(Uri.EscapeDataString)) + "\nDeletionDate=" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "\n");
        }
        File.Move(file, Path.Combine(files, name));
    }

    /// What this system calls the place deleted things go to.
    public static string TrashName => OperatingSystem.IsWindows() ? "Recycle Bin" : "Trash";

    public static bool GameRunning => Process.GetProcessesByName("horizon-client").Length > 0;

    /// Whether a Java game started after this moment has had time to open its window.
    public static bool JavaGameSince(DateTime started) => Process.GetProcessesByName("javaw").Concat(Process.GetProcessesByName("java")).Any(p =>
    {
        try
        {
            if (p.StartTime <= started) return false;
            // Only Windows says whether a program has a window.
            return OperatingSystem.IsWindows() ? p.MainWindowHandle != IntPtr.Zero : DateTime.Now - p.StartTime > TimeSpan.FromSeconds(12);
        }
        catch (Exception) { return false; } // it ended, or belongs to someone else
    });
}
