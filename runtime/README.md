# Runtime (vendored)

Compatibility runtime source used to execute the title. Vendored as-is from
upstream; this is **not** part of the .NET launcher build.

- `xcl/` — upstream GDK / Xbox Series compatibility layer.
- `victory/` — the fork this project targets (pareto-residency Series S profile).

Both are GPL-2.0. See each subfolder's `LICENSE` and `THIRD_PARTY.md`.

## What it does

No CPU emulation: the title's native x64 code runs directly. The runtime
reimplements the console system libraries, and recompiles the console RDNA2
shaders to HLSL then DXIL.

## Build

Requires a `stable-x86_64-pc-windows-msvc` Rust toolchain and the Windows SDK
(for DXC: `dxcompiler.dll`, `dxil.dll`). From the repo root:

```
powershell -ExecutionPolicy Bypass -File scripts/build-runtime.ps1
```

The script runs `cargo build --release --locked -p victory` inside `victory/`
and copies the resulting `victory.exe` into `dist/GTA6_2026/` as
`GTA6.Runtime.exe`, which is the name the launcher invokes.

## Invocation

The launcher starts the runtime as:

```
GTA6.Runtime.exe run "<dump>\game_scarlett_master.exe" --console series-s --execute
```

The dump folder is the user's own complete title dump. Nothing here downloads,
decrypts or unpacks game packages.
