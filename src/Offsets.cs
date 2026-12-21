using System.Text.Json;

namespace CS2ExternalBoxEsp;

internal sealed record Offsets(int EntityList, int LocalPawn, int ViewMatrix, int Health, int Team,
    int Life, int SceneNode, int Origin, int ViewOffset, int PawnHandle, int EntityStride)
{
    public static Offsets Load(string path)
    {
        var offsets = JsonSerializer.Deserialize<Offsets>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Empty offset file.");
        int[] globals = [offsets.EntityList, offsets.LocalPawn, offsets.ViewMatrix];
        int[] fields = [offsets.Health, offsets.Team, offsets.Life, offsets.SceneNode,
            offsets.Origin, offsets.ViewOffset, offsets.PawnHandle];
        if (globals.Any(x => x is <= 0 or > 0x40000000) || fields.Any(x => x is <= 0 or > 65520)
            || offsets.EntityStride is < 64 or > 256)
            throw new InvalidDataException("Missing or out-of-range offsets.");
        return offsets;
    }
}
