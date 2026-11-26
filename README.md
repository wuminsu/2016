# Project2016

A native Windows launcher (WPF / .NET Framework 4.8) that starts a dumped Xbox
Series title on PC through a compatibility runtime. The launcher runs none of
the game code itself: it prepares the environment, shows the interface, and
hands execution to the runtime.

See [ARCHITECTURE.md](ARCHITECTURE.md) for the full layout.

## Build the launcher

Requires Python 3 and the Roslyn C# compiler shipped with a Visual Studio /
Build Tools install (found automatically), plus the ffmpeg path in
`config.json` for the soundtrack.

```
build.bat
```

Output: `dist/GTA6_2026/` (with `Launcher.exe`) and `dist/GTA6_2026.zip`.

## Build the runtime

The runtime source is vendored under `runtime/` (GPL-2.0). It builds with
cargo, separately from the launcher:

```
powershell -ExecutionPolicy Bypass -File scripts/build-runtime.ps1
```

This compiles `runtime/victory` and copies the result into the dist as
`GTA6.Runtime.exe`. Requirements: a `stable-x86_64-pc-windows-msvc` Rust
toolchain and the Windows SDK (for DXC). See `runtime/README.md`.

## Run

1. Build the launcher and the runtime (above).
2. Put your own complete title dump in a folder containing
   `game_scarlett_master.exe`.
3. Point the launcher at it: set `GTA6_GAME_DIR`, or use Settings →
   Installation → Dump folder → Browse.
4. Launch `Launcher.exe` and press Play.

Nothing is downloaded, decrypted or unpacked by this project. You supply the
dump.

## Requirements (runtime)

Windows x64, AVX2 CPU, Direct3D 12 GPU with Shader Model 6.6 and mesh shaders.
