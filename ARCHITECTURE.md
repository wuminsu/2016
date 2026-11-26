# Architecture

Two independent parts: a .NET launcher (this repo's own code) and a vendored
Rust compatibility runtime that actually executes the title.

```
Project2016/
├── config.json              Single source of truth: names, exe names, dump location, section data, assets
├── build.py                 Builds the launcher: encodes audio, writes data files, compiles Launcher.exe, zips dist
├── build.bat                Convenience wrapper around build.py
├── dllbuild.bat             Publishes the optional svc.dll into an existing dist
├── assets/                  Launcher inputs (branding, slides, audio) — NOT game data
│   ├── branding/            Window/taskbar icons, splash, game logo
│   ├── slides/              Loading-screen artwork shown by the launcher
│   └── audio/theme.wav      Launcher soundtrack
├── src/                     Launcher source (C#, WPF, .NET Framework 4.8), one namespace: Gta6Launcher
│   ├── Core/
│   │   ├── Data.cs          Embedded layout table, packed section files, asset loading, app bootstrap, folder picker
│   │   └── State.cs         Persisted settings (settings.ini under %LOCALAPPDATA%)
│   ├── Runtime/
│   │   └── RuntimeLauncher.cs  Resolves the runtime + dump and starts the title; streams output to the loading console
│   ├── UI/
│   │   ├── Launcher.cs       Main window, home screen, settings tabs, install animation
│   │   ├── WaveBar.cs        Animated progress bar
│   │   └── launcher.xaml     Window layout (loaded at runtime via XamlReader)
│   ├── Diagnostics/
│   │   └── LogConsole.cs     The loading console: host telemetry + live runtime stdout/stderr
│   └── lang.txt             Translation table (pipe-separated)
├── runtime/                 Vendored compatibility runtime source (Rust). Built separately, not by build.py.
│   ├── xcl/                 Upstream GDK/Xbox Series compatibility layer
│   └── victory/             Fork used for this project (pareto-residency profile)
├── scripts/
│   └── build-runtime.ps1    Builds the runtime with cargo and drops GTA6.Runtime.exe into dist
└── dist/                    Build output (launcher + data files + zip)
```

## Launch flow

1. `Launcher.cs` shows the home screen. Pressing Play (when installed) calls `Launch()`.
2. `Launch()` delegates to `RuntimeLauncher`:
   - `Runner` = `<launcher folder>\GTA6.Runtime.exe` (user-supplied).
   - `DumpDir()` = `GTA6_GAME_DIR` env, else the folder picked in Settings, else `config.json` `game_dir`.
   - `Ready` is false when either the runtime or `game_master` is missing; the UI then shows a hint instead of launching.
3. `RuntimeLauncher.Start()` runs:
   ```
   GTA6.Runtime.exe run "<dump>\game_scarlett_master.exe" --console series-s --execute
   ```
   working directory = launcher folder.
4. When the "Log console" setting is on, the runtime is started with redirected stdout/stderr and every line is
   streamed into `LogConsole`.

## Boundaries

- The launcher ships no game data and no runtime binary. The user supplies their own dump and builds (or drops in)
  the runtime executable.
- `config.json` placeholders (`{name}`, `{file_name}`, `{id}`) are substituted by `build.py` before anything else.
- The runtime under `runtime/` is GPL-2.0 and has its own toolchain (cargo + Windows SDK DXC); it is not part of the
  .NET build.
