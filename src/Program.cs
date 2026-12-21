using System.Text.Json;

namespace CS2ExternalBoxEsp;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var instance = new Mutex(true, @"Local\CS2ExternalBoxEsp.Overlay", out bool created);
        if (!created) return;
        try
        {
            var offsets = Offsets.Load(Path.Combine(AppContext.BaseDirectory, "offsets.json"));
            Application.Run(new Overlay(new Game(offsets)));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "CS2 External Box ESP", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
