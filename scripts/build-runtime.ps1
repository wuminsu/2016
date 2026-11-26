$ErrorActionPreference = "Stop"
$root   = Split-Path -Parent $PSScriptRoot
$src    = Join-Path $root "runtime\victory"
$dist   = Join-Path $root "dist\GTA6_2026"
$target = Join-Path $dist "GTA6.Runtime.exe"

if (-not (Get-Command cargo -ErrorAction SilentlyContinue)) {
    throw "cargo not found. Install the Rust toolchain (stable-x86_64-pc-windows-msvc)."
}
if (-not (Test-Path $dist)) {
    throw "dist folder not found: $dist. Run build.bat first."
}

Write-Host "Building runtime in $src ..."
Push-Location $src
try {
    cargo build --release --locked -p victory
} finally {
    Pop-Location
}

$exe = Get-ChildItem -Path (Join-Path $src "target\release") -Filter "victory.exe" -ErrorAction SilentlyContinue |
       Select-Object -First 1
if (-not $exe) {
    throw "victory.exe not produced. Check the cargo output above."
}

Copy-Item $exe.FullName $target -Force
Write-Host "Runtime ready: $target"
