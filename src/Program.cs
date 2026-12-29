using System;
using System.IO;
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
            // Test hooks: --apply MODE DIR, --restore DIR, --shot FILE.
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
            if (args.Length == 2 && args[0] == "--shot")
                launcher.Window.ContentRendered += delegate { Shot(launcher.Window, args[1]); app.Shutdown(); };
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
