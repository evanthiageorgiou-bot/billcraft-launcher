using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace BillCraft
{
    /// Mod files the player downloaded themselves, such as from CurseForge.
    static class Jars
    {
        /// Copies a mod file into a version, or says why it can't work there.
        public static string Add(string home, string loader, string file)
        {
            if (!file.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("mods are .jar files, and this isn't one.");
            var made = MadeFor(file);
            if (made.Length == 0) throw new InvalidDataException(Path.GetFileName(file) + " isn't a mod this can use.");
            if (!made.Contains(loader) && !(loader == "quilt" && made.Contains("fabric")))
                throw new InvalidDataException(Path.GetFileName(file) + " is for " + string.Join(" or ", made.Select(GameVersion.LoaderName)) + ", but this version uses " + GameVersion.LoaderName(loader) + ".");
            var folder = Path.Combine(home, "mods");
            Directory.CreateDirectory(folder);
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), true);
            return Path.GetFileName(file);
        }

        static string[] MadeFor(string file)
        {
            try
            {
                using (var jar = ZipFile.OpenRead(file))
                {
                    var names = jar.Entries.Select(e => e.FullName).ToList();
                    return new[]
                    {
                        names.Contains("fabric.mod.json") ? "fabric" : null,
                        names.Contains("quilt.mod.json") ? "quilt" : null,
                        names.Contains("META-INF/mods.toml") || names.Contains("mcmod.info") ? "forge" : null,
                        names.Contains("META-INF/neoforge.mods.toml") ? "neoforge" : null,
                    }.Where(l => l != null).ToArray();
                }
            }
            catch (InvalidDataException) { return new string[0]; }
        }
    }
}
