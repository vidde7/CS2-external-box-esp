# CS2 External Box ESP

A simple, read-only external box ESP for CS2, written in C#.

## Build

Requires Windows x64 and the .NET 10 SDK.

```powershell
git clone https://github.com/vidde7/CS2-external-box-esp.git
cd CS2-external-box-esp
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```

## Run

1. Set CS2 to **Fullscreen Windowed** or **Windowed**.
2. Run `bin\CS2ExternalBoxEsp.exe` and enter a match. Keep `offsets.json` beside it.
3. Run `Stop.cmd` to close the overlay.

Offsets may need updating after CS2 updates.

See [How it works](docs/HowItWorks.md) for a walkthrough of the code.
