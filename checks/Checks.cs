using System.Diagnostics;
using System.Numerics;

namespace CS2ExternalBoxEsp;

internal static class Checks
{
    private static void Check(bool success, string name)
    {
        if (!success) throw new InvalidOperationException(name);
        Console.WriteLine($"PASS {name}");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var size = new Size(1920, 1080);
        Check(Projection.Screen(Matrix4x4.Identity, Vector3.Zero, size, out var center)
            && center == new PointF(960, 540), "screen center");
        var matrix = Matrix4x4.Identity;
        matrix.M14 = 1; matrix.M24 = -1; matrix.M44 = 2;
        Check(Projection.Screen(matrix, Vector3.Zero, size, out var point)
            && point == new PointF(1440, 810), "matrix layout and perspective division");
        matrix.M44 = -1;
        Check(!Projection.Screen(matrix, Vector3.Zero, size, out _), "behind-camera rejection");
        Check(!Projection.Screen(Matrix4x4.Identity, new(float.NaN, 0, 0), size, out _), "nonfinite rejection");
        Check(!Projection.Box(Matrix4x4.Identity, new(new(10, -0.5f, 0), new(10, 0.5f, 0)), size, out _), "off-screen box rejection");
        var offsets = Offsets.Load(Path.Combine(AppContext.BaseDirectory, "offsets.json"));
        Console.WriteLine("PASS offset file loading");
        if (args.Contains("--live"))
        {
            using var game = new Game(offsets);
            var timings = new List<double>();
            int maxEnemies = 0;
            for (int i = 0; i < 90; i++)
            {
                long before = Stopwatch.GetTimestamp();
                game.Update();
                timings.Add(Stopwatch.GetElapsedTime(before).TotalMilliseconds);
                maxEnemies = Math.Max(maxEnemies, game.Players.Count);
                Thread.Sleep(8);
            }
            Check(game.Status == "Attached" && game.Window != 0, "live game attachment and globals");
            Console.WriteLine($"Live samples: {timings.Count}; average read: {timings.Average():F3} ms; maximum living enemies: {maxEnemies}");
        }
        if (args.Contains("--overlay"))
        {
            using var overlay = new Overlay(new Game(offsets));
            int paints = 0;
            overlay.Paint += (_, _) => paints++;
            using var timer = new System.Windows.Forms.Timer { Interval = 6000 };
            timer.Tick += (_, _) => overlay.Close();
            var watch = Stopwatch.StartNew();
            var cpu = Process.GetCurrentProcess().TotalProcessorTime;
            timer.Start();
            Application.Run(overlay);
            Console.WriteLine($"Paints: {paints}; elapsed: {watch.Elapsed.TotalSeconds:F2} s; CPU: {(Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds:F1} ms");
        }
        return 0;
    }
}
