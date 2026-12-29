using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace BillCraft
{
    /// A named set of values for the game's two settings files.
    class Mode
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Headline { get; set; } // the big words on the card
        public string Blurb { get; set; }
        public string[] Options;   // options.txt
        public string[] Graphics;  // horizon-graphics.txt

        public static readonly Mode[] All =
        {
            new Mode {
                Id = "max", Title = "TURBO", Headline = "FULL\nSPEED\nAHEAD.", Blurb = "Turbo gives you the most FPS, with a shorter view and a slightly softer picture.",
                Options = new[] { "renderDistance:6", "simulationDistance:5", "entityDistanceScaling:0.5", "renderClouds:\"false\"",
                    "particles:2", "entityShadows:false", "biomeBlendRadius:0", "mipmapLevels:0", "cutoutLeaves:false", "weatherRadius:3", "graphicsPreset:\"custom\"" },
                Graphics = new[] { "preset:custom", "lodDistance:0", "opaqueIce:true", "resolutionScale:75" } },
            new Mode {
                Id = "smooth", Title = "SMOOTH", Headline = "KEEP IT\nSTEADY.", Blurb = "Smooth keeps the picture sharp, with a medium view distance.",
                Options = new[] { "renderDistance:8", "simulationDistance:6", "entityDistanceScaling:0.5", "renderClouds:\"false\"",
                    "particles:2", "entityShadows:false", "biomeBlendRadius:0", "mipmapLevels:0", "cutoutLeaves:false", "weatherRadius:3", "graphicsPreset:\"custom\"" },
                Graphics = new[] { "preset:custom", "lodDistance:0", "opaqueIce:false", "resolutionScale:100" } },
            new Mode {
                Id = "pretty", Title = "PRETTY", Headline = "TAKE IN\nTHE\nVIEW.", Blurb = "Pretty adds leaves, clouds and shadows. It has the lowest FPS of the three.",
                Options = new[] { "renderDistance:12", "simulationDistance:8", "entityDistanceScaling:0.75", "renderClouds:\"fast\"",
                    "particles:1", "entityShadows:true", "biomeBlendRadius:1", "mipmapLevels:2", "cutoutLeaves:true", "weatherRadius:5", "graphicsPreset:\"custom\"" },
                Graphics = new[] { "preset:custom", "lodDistance:0", "opaqueIce:false", "resolutionScale:100" } },
        };

        /// The value this mode gives a setting in either file.
        public string Value(string key) { return Options.Concat(Graphics).First(v => v.StartsWith(key + ":")).Substring(key.Length + 1); }

        public static Mode Find(string id) { return All.FirstOrDefault(m => m.Id == id); }
    }

    /// Edits the game's settings files, keeping every line it does not know about.
    class GameSettings
    {
        const string Suffix = ".before-billcraft";
        static readonly string[] Files = { "options.txt", "horizon-graphics.txt" };
        readonly string dir;


        public GameSettings(string dir) { this.dir = dir; }

        public bool Ready { get { return File.Exists(Path.Combine(dir, Files[0])); } }
        public bool HasBackup { get { return Files.Any(f => File.Exists(Path.Combine(dir, f + Suffix))); } }

        public void Apply(Mode mode, bool steady60)
        {
            var options = mode.Options.Concat(new[] { "maxFps:" + (steady60 ? "60" : "260") });
            Update(Files[0], options);
            Update(Files[1], mode.Graphics);
        }

        /// Puts back the files as they were before BillCraft first changed them.
        public void Restore()
        {
            foreach (var f in Files)
            {
                var path = Path.Combine(dir, f);
                if (!File.Exists(path + Suffix)) continue;
                File.Copy(path + Suffix, path, true);
                File.Delete(path + Suffix);
            }
        }

        void Update(string file, IEnumerable<string> values)
        {
            var path = Path.Combine(dir, file);
            if (!File.Exists(path)) return; // the game writes it on its first start
            var text = File.ReadAllText(path);
            var newline = text.Contains("\r\n") ? "\r\n" : "\n";
            var lines = text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList();
            foreach (var v in values)
            {
                var key = v.Substring(0, v.IndexOf(':') + 1);
                var i = lines.FindIndex(l => l.StartsWith(key, StringComparison.Ordinal));
                if (i < 0) continue; // an older game that has no such setting
                // Older games write some values without quotes.
                lines[i] = lines[i].EndsWith("\"") ? v : v.Replace("\"", "");
            }
            if (!File.Exists(path + Suffix)) File.Copy(path, path + Suffix);
            var temp = path + ".billcraft-new";
            File.WriteAllText(temp, string.Join(newline, lines) + newline, new UTF8Encoding(false));
            File.Replace(temp, path, null);
        }
    }
}
