# CS2 External Box ESP

A small C# learning project: read player positions from CS2 and draw **white enemy boxes** in a separate Windows overlay. No HUD, labels, health bars, hotkeys, menu, or third-party packages.

## Run

1. Use Windows x64, build the project as described below, and set CS2 to **Fullscreen Windowed** or **Windowed**.
2. Launch `bin\JaxESP.exe` and enter a match. Keep `offsets.json` beside the executable.
3. Run `Stop.cmd` to close it. Starting the executable twice does not create a second overlay.

It waits silently for the game, follows the client area, and hides when the game loses focus. There are deliberately no keyboard controls.

## Build

Install the **.NET 10 SDK**, open PowerShell, and clone the repository:

```powershell
git clone https://github.com/vidde7/CS2-external-box-esp.git
cd CS2-external-box-esp
```

Then build from the repository directory:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```

This creates a self-contained executable in `bin`: the person running it does not need .NET installed. The project file and executable retain their current names, `JaxESP.csproj` and `JaxESP.exe`. To build and run with the SDK instead:

```powershell
dotnet run --project .\src\JaxESP.csproj -c Release
```

## Read the code in this order

| File | Responsibility |
| --- | --- |
| `src/Program.cs` | Startup, one-instance mutex, offset loading |
| `src/Offsets.cs` | Typed, validated configuration |
| `src/Native.cs` | Windows API declarations and named flags |
| `src/Game.cs` | Process attachment, entity lookup, memory reads |
| `src/Projection.cs` | World positions to screen rectangles |
| `src/Overlay.cs` | Transparent window, scheduling, painting, shutdown |

[How it works](docs/HowItWorks.md) walks through the pointer chain, matrix math, and performance decisions. There is no dependency injection framework or renderer abstraction to learn first. The application contains about 350 nonblank C# lines; checks are a separate project.

## Check changes

```powershell
# Pure projection and configuration checks; no game attachment.
dotnet run --project .\checks\Checks.csproj -c Release

# Also sample reads from a running game in a match.
dotnet run --project .\checks\Checks.csproj -c Release -- --live

# Also show the real overlay for six seconds and report paint count and CPU time.
# Stop the normal overlay first to avoid overlapping test windows.
dotnet run --project .\checks\Checks.csproj -c Release -- --live --overlay
```

Checks compile the same source files; measurement and test code stay outside the application. Paint count varies with how many enemies enter the view, because unchanged empty regions need no painting.

## Performance and limits

The scheduler requests an update every **8 ms** (125 updates/second). It queues at most one UI callback and drops redundant requests. This avoids delayed frames when the UI cannot keep up. It reuses entity pages, pawn buffers, player lists, and rectangle lists; only old and new box regions are invalidated. Game-window discovery runs once a second. When unfocused, the scheduler slows to 250 ms and game reads to at most once a second.

The predecessor using the same scheduler measured about 124 updates/second. After this simplification, projection/configuration checks and live attachment passed; 90 live read samples averaged 0.600 ms including attachment, and the six-second overlay check completed with 301 paint events and 515.6 ms CPU time. These are local observations, not a game-FPS benchmark or a promised render rate.

Boxes approximate standing/crouching height from scene origin and eye offset, not skeleton bones. Only controller slots 1–64 and living enemies on teams 2 or 3 are considered. The overlay cannot show entities the client has not received. Exclusive fullscreen is unsupported. This is a read-only user-mode implementation; it includes no injection, driver, game-memory writes, or anti-cheat bypass, and makes no anti-cheat compatibility claim.

## Offsets are build-specific

Schema fields started from [a2x/cs2-dumper](https://github.com/a2x/cs2-dumper/tree/main/output). The installed build needed a corrected entity-list RVA, `0x2714590`, and a `0x70` (112-byte) entity stride. Both were checked against the running game on 2026-12-21 by resolving player pawns and matching the known local pawn. Other installations or later updates may differ.

Edit the flat `offsets.json`, rebuild or copy it beside the executable, then restart. Do not copy offsets from an unrelated game build. The guide maps each setting to its module or schema field. For debugging attachment failures, inspect `Game.Status` in the debugger; no status text is drawn over the game.
