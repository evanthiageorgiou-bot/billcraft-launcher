namespace BillCraft;

/// One version the player can play.
class GameVersion
{
    public string Id, Name, Home, Loader, LoaderVersion;
    public string Minecraft; // null: played by the fast engine
    public int MemoryMb;     // 0: the game's own choice
    public long PlayedSeconds;
    public DateTime? LastPlayed;
    public bool Selected, BuiltIn;

    public string Detail => Minecraft == null ? BuiltIn ? "26.4, fast engine" : "Fast engine" : Minecraft + (Loader == null ? "" : ", " + LoaderName(Loader));
    public static string LoaderName(string id) => id == "neoforge" ? "NeoForge" : char.ToUpper(id[0]) + id[1..];
    public override string ToString() => Name;
}

class Mod { public string Id, Title, Summary, Author, Number, File, Page, Problem, Picture, Banner, Minecraft; public long Downloads; }
class Pack { public string File, Title, Path, Kind; public bool On; }
class World { public string Folder, Name, Mode, Version, Path, Icon; public DateTime? Played; public long Size; public override string ToString() => Name; }
class Server { public string Name, Address; public int Position; }
class Shot { public string Name, Path; }
class Player { public string Name, Id; public bool Selected; }
class Elsewhere { public string Launcher, Name, Minecraft; }
