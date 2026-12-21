using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CS2ExternalBoxEsp;

internal readonly record struct Player(Vector3 Feet, Vector3 Head);

internal sealed class Game : IDisposable
{
    private readonly Offsets offsets;
    private readonly byte[] pawnData;
    private readonly byte[]?[] pages = new byte[64][];
    private readonly bool[] loadedPages = new bool[64];
    private Process? process;
    private SafeProcessHandle? handle;
    private nint client;
    private long nextAttach, nextWindowRefresh;
    public nint Window { get; private set; }
    public Matrix4x4 Matrix { get; private set; }
    public List<Player> Players { get; } = new(64);
    public string Status { get; private set; } = "Waiting for cs2.exe";

    public Game(Offsets offsets)
    {
        this.offsets = offsets;
        int size = new[] { offsets.SceneNode + 8, offsets.Health + 4, offsets.Team + 1,
            offsets.Life + 1, offsets.ViewOffset + 12 }.Max();
        pawnData = new byte[size];
    }

    private unsafe bool Read<T>(nint address, out T value) where T : unmanaged
    {
        T buffer = default;
        bool ok = address > 0x10000 && handle is { IsInvalid: false, IsClosed: false }
            && Native.ReadProcessMemory(handle, address, &buffer, (nuint)sizeof(T), out var count) && count == (nuint)sizeof(T);
        value = ok ? buffer : default;
        return ok;
    }

    private unsafe bool ReadBlock(nint address, Span<byte> data)
    {
        fixed (byte* buffer = data)
            return address > 0x10000 && handle is { IsInvalid: false, IsClosed: false }
                && Native.ReadProcessMemory(handle, address, buffer, (nuint)data.Length, out var count) && count == (nuint)data.Length;
    }

    private T Field<T>(int offset) where T : unmanaged => MemoryMarshal.Read<T>(pawnData.AsSpan(offset));

    private nint Entity(nint list, uint handleOrIndex)
    {
        uint index = handleOrIndex & 0x7FFF;
        int pageIndex = (int)(index >> 9);
        if (!loadedPages[pageIndex])
        {
            if (!Read<nint>(list + 0x10 + 8 * pageIndex, out var page) || page == 0) return 0;
            pages[pageIndex] ??= new byte[offsets.EntityStride * 512];
            if (!ReadBlock(page, pages[pageIndex])) return 0;
            loadedPages[pageIndex] = true;
        }
        // A handle contains a serial number too; only its low 15 bits select an entity.
        return MemoryMarshal.Read<nint>(pages[pageIndex].AsSpan(offsets.EntityStride * (int)(index & 0x1FF)));
    }

    private bool Attach()
    {
        long now = Environment.TickCount64;
        if (process is not null && client != 0 && now < nextWindowRefresh) return true;
        if (process is not null && !process.HasExited && client != 0)
        {
            process.Refresh();
            Window = process.MainWindowHandle;
            nextWindowRefresh = now + 1000;
            return true;
        }
        Dispose();
        if (now < nextAttach) return false;
        nextAttach = now + 1500;
        Status = "Waiting for cs2.exe";
        try
        {
            var candidates = Process.GetProcessesByName("cs2");
            process = candidates.FirstOrDefault();
            foreach (var extra in candidates.Skip(1)) extra.Dispose();
            if (process is null) return false;
            handle = Native.OpenProcess(Native.ProcessVmRead | Native.ProcessQueryLimitedInformation, false, process.Id);
            if (handle.IsInvalid)
            {
                Status = $"OpenProcess failed: {Marshal.GetLastWin32Error()}";
                Dispose();
                return false;
            }
            foreach (ProcessModule module in process.Modules)
                if (string.Equals(module.ModuleName, "client.dll", StringComparison.OrdinalIgnoreCase)) client = module.BaseAddress;
            Window = process.MainWindowHandle;
            nextWindowRefresh = now + 1000;
            Status = "Waiting for client.dll";
            return client != 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Status = ex.Message;
            Dispose();
            return false;
        }
    }

    public void Update()
    {
        Players.Clear();
        Array.Clear(loadedPages);
        if (!Attach()) return;
        Status = "Waiting for a local pawn";
        if (!Read<nint>(client + offsets.LocalPawn, out var local) || local == 0) return;
        Status = "Read failed; check offsets.json";
        if (!Read<nint>(client + offsets.EntityList, out var list) || list == 0
            || !Read<Matrix4x4>(client + offsets.ViewMatrix, out var matrix)
            || !Read<byte>(local + offsets.Team, out var localTeam) || localTeam is < 2 or > 3) return;
        Matrix = matrix;
        for (uint slot = 1; slot <= 64; slot++)
        {
            nint controller = Entity(list, slot);
            if (controller == 0 || !Read<uint>(controller + offsets.PawnHandle, out var pawnHandle) || pawnHandle == uint.MaxValue) continue;
            nint pawn = Entity(list, pawnHandle);
            if (pawn == 0 || pawn == local || !ReadBlock(pawn, pawnData)) continue;
            int health = Field<int>(offsets.Health);
            byte team = Field<byte>(offsets.Team);
            if (health is <= 0 or > 1000 || Field<byte>(offsets.Life) != 0 || team is < 2 or > 3 || team == localTeam) continue;
            nint scene = Field<nint>(offsets.SceneNode);
            Vector3 view = Field<Vector3>(offsets.ViewOffset);
            if (scene == 0 || !Read<Vector3>(scene + offsets.Origin, out var feet) || !Finite(feet)
                || !Finite(view) || view.Z is < 10 or > 100) continue;
            Players.Add(new(feet, feet + new Vector3(0, 0, view.Z + 8)));
        }
        Status = "Attached";
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    public void Dispose()
    {
        handle?.Dispose(); handle = null;
        process?.Dispose(); process = null;
        client = 0; Window = 0;
        Players.Clear();
    }
}
