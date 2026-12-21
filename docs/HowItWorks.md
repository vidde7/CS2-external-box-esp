# From memory to a white box

## 1. Find the process and module

`Game.Attach` finds `cs2.exe` and the base address of `client.dll`. Windows can load a module at a different address each launch, so the configuration stores relative virtual addresses (RVAs), not absolute pointers.

`OpenProcess` requests `PROCESS_VM_READ` and `PROCESS_QUERY_LIMITED_INFORMATION`. The returned `SafeProcessHandle` owns the Windows handle and closes it on disposal. There are no write permissions. A failed attachment is retried rather than treated as valid data.

## 2. Read memory without dereferencing foreign pointers

A pointer obtained from CS2 belongs to CS2's address space. Casting it to a C# pointer and dereferencing it in this process would access the wrong address space. `ReadProcessMemory` copies those bytes into our own buffer instead.

`Read<T>` is for a small unmanaged value: a pointer, health value, vector, or matrix. `ReadBlock` copies a contiguous region. Both require the whole requested read to succeed. They return failure if an object disappears during a round transition; the caller skips it instead of drawing stale data.

The `unsafe` keyword here permits passing local buffer addresses to Windows. It does not inject code into the game.

## 3. Understand the two kinds of offsets

| JSON setting | Meaning |
| --- | --- |
| `entityList` | `client.dll` RVA of the entity-system pointer |
| `localPawn` | `client.dll` RVA of the local pawn pointer |
| `viewMatrix` | `client.dll` RVA of the 16-float matrix itself |
| `health`, `team`, `life`, `sceneNode` | Fields of `C_BaseEntity`: `m_iHealth`, `m_iTeamNum`, `m_lifeState`, `m_pGameSceneNode` |
| `origin` | `CGameSceneNode::m_vecAbsOrigin` |
| `viewOffset` | `C_BaseModelEntity::m_vecViewOffset` |
| `pawnHandle` | `CCSPlayerController::m_hPlayerPawn` |
| `entityStride` | Byte distance between entity identity entries; not a schema field |

A module RVA is added to the module base. A field offset is added to an object pointer. They are not interchangeable. Offsets also carry no type information: this code must know that team and life state are bytes, health is a 32-bit integer, a pointer is 64 bits, and a vector is three 32-bit floats.

The flat JSON is loaded once into a typed record. Range checks reject missing or clearly invalid configuration; they cannot establish that an offset matches the installed build.

## 4. Resolve an entity handle

The controller and pawn are different objects. A controller holds the pawn's handle, not a direct pawn pointer.

```text
client.dll base + entityList -> entity system
entity system + 0x10 + page * 8 -> page pointer
page pointer + slot * entityStride -> entity pointer

controller + pawnHandle -> pawn handle
resolve that handle through the same page table -> pawn pointer
```

For a handle or entity index:

```csharp
uint index = handleOrIndex & 0x7FFF;
uint page = index >> 9;
uint slot = index & 0x1FF;
```

The index is split into pages of 512 entries. The mask discards the handle's serial-number bits. This implementation resolves the index but does not validate the serial number; health, team, life state, and readable fields are checked afterward. These checks reduce bad reads but do not make a multi-read snapshot atomic.

`Entity` copies each used page once per update. It retains the allocated buffer between updates, but refreshes its contents before using it again. Permanently caching the contents would leave stale entity pointers after respawns.

## 5. Turn a pawn into two world positions

The pawn buffer covers the fields needed for filtering and positioning. One block read replaces several small Windows calls. Only living enemies proceed to the position read.

The scene node contains the world-space origin, used as the feet position. The head estimate is:

```csharp
head = feet + new Vector3(0, 0, viewOffset.Z + 8);
```

Eye height follows crouching; the extra eight units estimate the top of the head. This is deliberately simpler than reading bone transforms. Animation, leaning, death, and unusual models can make the rectangle approximate.

## 6. Project into screen pixels

The game matrix is read as 16 floats. `Projection.Screen` multiplies its rows explicitly; it does not use `Vector3.Transform`, whose conventions would need to be reconciled with this memory layout.

```text
clipX = M11*x + M12*y + M13*z + M14
clipY = M21*x + M22*y + M23*z + M24
w     = M41*x + M42*y + M43*z + M44

pixelX = (clipX / w + 1) * width / 2
pixelY = (1 - clipY / w) * height / 2
```

Dividing by `w` is the perspective step. Points with `w < 0.01` are behind or too close to the camera and are rejected. Nonfinite coordinates are rejected too. The screen origin is at the top left, hence the inverted Y mapping.

`Projection.Box` projects head and feet, takes their vertical distance as height, and uses 45% of that height for width. It rejects off-screen rectangles and implausible heights before converting to integer pixels.

## 7. Draw without interfering with input

`Overlay` is a borderless layered window. Its background color is a transparency key. Its extended styles make it a tool window, click-through, and unable to activate itself. It is positioned above CS2 without taking focus.

The window tracks the game's **client area**, not its outer frame, so borders do not shift the boxes. `OnPaint` does one thing: draw the current rectangles with `Pens.White`. No text is measured or rendered, and no keyboard state is read.

Before a new frame, the old rectangle list and new rectangle list exchange roles. Invalidating both clears old positions and draws new ones, avoiding trails. Repainting only these regions avoids copying a full desktop-sized buffer for every update.

## 8. Keep the loop bounded

A normal Windows Forms timer was too coarse for smooth boxes. A thread-pool timer requests work every eight milliseconds; a single queued flag prevents a backlog. Memory reads, projection, and painting all run on the UI thread, so the game data and drawing lists do not need locks. Timer callbacks only post work.

The flag is reset in `finally`, including failed callbacks. There is never a queue of hundreds of old frames to replay. Slow machines skip opportunities rather than progressively increasing latency. The requested interval is a target, not a rendering guarantee.

While active, the process requests a one-millisecond timer resolution. It releases that request when inactive and again during shutdown if needed. This is paired through `timeBeginPeriod`/`timeEndPeriod`.

## 9. Stop in ownership order

`Stop.cmd` invokes `Stop.ps1`, which signals the named `Local\CS2ExternalBoxEsp.Stop` event. The UI observes that event and closes the form. It does not need a global exit key or forced process termination.

Shutdown first prevents new callbacks, disposes the scheduler, and waits for callbacks already posting work to finish. Only then are the timer-resolution request, event, and game handle released. A callback never waits for the UI thread, so the UI can safely wait for the posting callback to finish.

## Reading further

- [OpenProcess](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-openprocess)
- [ReadProcessMemory](https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-readprocessmemory)
- [Timer resolution and matching requests](https://learn.microsoft.com/en-us/windows/win32/api/timeapi/nf-timeapi-timebeginperiod)
- [cs2-dumper output and schema fields](https://github.com/a2x/cs2-dumper/tree/main/output)

If the overlay suddenly draws nothing after an update, first inspect `Game.Status`, the module RVAs, and the entity stride. Readable pointers alone are insufficient: confirm that the chain resolves the known local pawn and produces plausible player data before changing the drawing code.
