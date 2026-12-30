using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BillCraft
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // Test hooks: --apply MODE DIR, --restore DIR, --shot FILE [PAGE...], --export HOME NAME MINECRAFT LOADER VERSION FILE, --add-jar DIR LOADER FILE.
            if (args.Length == 4 && args[0] == "--add-jar")
            {
                try { Jars.Add(args[1], args[2], args[3]); return 0; }
                catch (InvalidDataException e) { File.WriteAllText(Path.Combine(args[1], "refused.txt"), e.Message); return 1; }
            }
            if (args.Length == 7 && args[0] == "--export")
            {
                Task.Run(() => PackExport.Write(new GameVersion { Home = args[1], Name = args[2], Minecraft = args[3], Loader = args[4], LoaderVersion = args[5] }, args[6])).Wait();
                return 0;
            }
            if (args.Length == 3 && args[0] == "--apply")
            {
                var mode = Mode.Find(args[1]);
                if (mode == null) return 2;
                new GameSettings(args[2]).Apply(mode, true);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--restore") { new GameSettings(args[1]).Restore(); return 0; }

            var app = new Application();
            var launcher = new Launcher();
            if (args.Length >= 2 && args[0] == "--shot")
            {
                launcher.Window.WindowStartupLocation = WindowStartupLocation.Manual; // off the screen
                launcher.Window.Left = -5000;
                launcher.Window.ContentRendered += async delegate
                {
                    for (var n = 0; n < 60 && !launcher.Ready; n++) await Task.Delay(250); // the versions come from the engine
                    foreach (var page in args.Skip(2))
                    {
                        launcher.Visit(page);
                        await Task.Delay(6000);
                    }
                    Shot(launcher.Window, args[1]);
                    app.Shutdown();
                };
            }
            app.Run(launcher.Window);
            return 0;
        }

        static void Shot(Window w, string file)
        {
            var root = (FrameworkElement)w.Content;
            var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var s = File.Create(file)) png.Save(s);
        }
    }
}
