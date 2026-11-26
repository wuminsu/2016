import hashlib

import json

import shutil

import struct
import subprocess

import sys

import time

import zipfile
from concurrent.futures import ThreadPoolExecutor

from pathlib import Path

ROOT = Path(__file__).resolve().parent

CACHE = ROOT / "cache"

TEST = "--test" in sys.argv

KEY = 0x5A

MAGIC = b"RSC8"

START_TIME = time.monotonic()

def progress(message):

    elapsed = int(time.monotonic() - START_TIME)

    minutes, seconds = divmod(elapsed, 60)

    print(f"\n[{minutes:02d}:{seconds:02d}] {message}", flush=True)

def check_file(path, description):

    if not Path(path).is_file():

        sys.exit(f"MISSING FILE ({description}): {path}")

def run(args):

    r = subprocess.run([str(a) for a in args], capture_output=True, text=True, encoding="utf-8", errors="replace")

    if r.returncode:

        sys.exit(f"FAILED: {args[0]}\n{r.stdout[-3000:]}\n{r.stderr[-3000:]}")

def pack(values):

    text = "\n".join(f"{k}={v}" for k, v in values.items())

    return MAGIC + bytes(b ^ KEY for b in text.encode("utf-8"))

def unpack(data):

    assert data[:4] == MAGIC

    return dict(l.split("=", 1) for l in bytes(b ^ KEY for b in data[4:]).decode("utf-8").split("\n"))

def put(dest, data):

    dest.parent.mkdir(parents=True, exist_ok=True)

    dest.write_bytes(data)

def copy(src, dest):

    dest.parent.mkdir(parents=True, exist_ok=True)

    shutil.copyfile(src, dest)

def get_media_duration(cfg, src):
    ffmpeg_path = Path(cfg["ffmpeg"])
    ffprobe = ffmpeg_path.with_name("ffprobe.exe" if ffmpeg_path.suffix.lower() == ".exe" else "ffprobe")
    if not ffprobe.is_file():
        found = shutil.which("ffprobe")
        if not found:
            return None
        ffprobe = Path(found)
    try:
        result = subprocess.run(
            [str(ffprobe), "-v", "error", "-show_entries", "format=duration",
             "-of", "default=noprint_wrappers=1:nokey=1", str(src)],
            capture_output=True, text=True, encoding="utf-8", errors="replace"
        )
        return float(result.stdout.strip()) if result.returncode == 0 else None
    except (OSError, ValueError):
        return None

def format_time(seconds):
    if seconds is None or seconds < 0:
        return "--:--:--"
    seconds = int(seconds)
    hours, remainder = divmod(seconds, 3600)
    minutes, seconds = divmod(remainder, 60)
    return f"{hours:02d}:{minutes:02d}:{seconds:02d}"

def has_nvenc(cfg):
    test = [cfg["ffmpeg"], "-v", "error", "-f", "lavfi", "-i", "color=s=256x256:d=0.1", "-c:v", "h264_nvenc", "-f", "null", "-"]
    return subprocess.run(test, capture_output=True).returncode == 0

def encode(cfg, src, name, options):
    CACHE.mkdir(exist_ok=True)
    stat = src.stat()
    tag = hashlib.sha1(
        f"{src}{stat.st_size}{stat.st_mtime_ns}{options}".encode()
    ).hexdigest()[:10]
    out = CACHE / f"{tag}_{name}"

    if out.exists():
        print(f"[OK CACHE] {name} already encoded : {out.stat().st_size >> 20} MB", flush=True)
        return out

    tmp = CACHE / f"tmp_{tag}_{name}"
    if "libx264" in options and has_nvenc(cfg):
        options = ["-c:v", "h264_nvenc", "-preset", "p5", "-tune", "hq", "-rc", "vbr", "-cq", cfg["video_crf"] + 1, "-b:v", "0", "-spatial-aq", "1", "-pix_fmt", "yuv420p", "-c:a", "copy"]
    duration = get_media_duration(cfg, src)
    print(f"\n[ENCODING] {src.name}", flush=True)
    print(f"  Source : {stat.st_size / (1024 * 1024):.1f} MB", flush=True)
    print(f"  Length : {format_time(duration)}", flush=True)
    print("  FFmpeg progress :", flush=True)

    command = [
        str(cfg["ffmpeg"]), "-y", "-hide_banner", "-v", "error",
        "-i", str(src), *[str(x) for x in options],
        "-movflags", "+faststart", "-progress", "pipe:1", "-nostats", str(tmp)
    ]

    started = time.monotonic()
    last_display = 0.0
    last_percent = -1
    process = subprocess.Popen(
        command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
        text=True, encoding="utf-8", errors="replace", bufsize=1
    )
    current = {}

    try:
        for raw_line in process.stdout:
            line = raw_line.strip()
            if "=" not in line:
                if line:
                    print(f"  FFmpeg : {line}", flush=True)
                continue

            key, value = line.split("=", 1)
            current[key] = value

            if key == "progress":

                out_time = current.get("out_time", "")
                processed = None
                try:
                    hh, mm, ss = out_time.split(":")
                    processed = int(hh) * 3600 + int(mm) * 60 + float(ss)
                except (ValueError, AttributeError):
                    pass

                now = time.monotonic()
                percent = None
                eta = None
                if duration and processed is not None:
                    percent = max(0.0, min(100.0, processed / duration * 100))
                    if processed > 0:
                        eta = (now - started) * max(0.0, duration - processed) / processed


                if now - last_display >= 1.0 or value == "end":
                    elapsed = now - started
                    if percent is None:
                        detail = f"processed {format_time(processed)}"
                    else:
                        filled = int(percent // 5)
                        bar = "#" * filled + "-" * (20 - filled)
                        detail = f"[{bar}] {percent:5.1f}%"
                    speed = current.get("speed", "?")
                    remaining = format_time(eta)
                    print(
                        f"\r  {detail} | elapsed {format_time(elapsed)}"
                        f" | remaining {remaining} | speed {speed}   ",
                        end="\n" if value == "end" else "",
                        flush=True
                    )
                    last_display = now
                    if percent is not None:
                        last_percent = int(percent)

                current.clear()

        return_code = process.wait()
        if return_code != 0:
            raise subprocess.CalledProcessError(return_code, command)
    except KeyboardInterrupt:
        process.terminate()
        process.wait()
        raise SystemExit("\nEncoding cancelled by user.")
    except Exception:
        if process.poll() is None:
            process.terminate()
            process.wait()
        if tmp.exists():
            tmp.unlink()
        raise

    if not tmp.exists():
        raise RuntimeError(f"FFmpeg did not create the expected file : {tmp}")

    if tmp.suffix.lower() == ".mp4" and tmp.stat().st_size >= stat.st_size:
        print("  Encoded file is larger: keeping the original video.", flush=True)
        shutil.copyfile(src, tmp)

    tmp.replace(out)
    print(
        f"[DONE] {src.name} : {stat.st_size >> 20} MB -> "
        f"{out.stat().st_size >> 20} MB en {format_time(time.monotonic() - started)}",
        flush=True
    )
    return out

def test_assets(cfg):

    a = CACHE / "test_assets"

    for d in ("branding", "slides", "audio", "video"):

        (a / d).mkdir(parents=True, exist_ok=True)
    for f in ("wave.png", "surfer.png"):
        shutil.copyfile(ROOT / "assets/branding" / f, a / "branding" / f)

    ff = [cfg["ffmpeg"], "-y", "-v", "error", "-f", "lavfi"]

    run(ff + ["-i", "color=0x402060:s=1280x720", "-frames:v", "1", a / "branding/splash.png"])

    run(ff + ["-i", "color=0xff4fa0:s=256x256", "-frames:v", "1", a / "branding/window_logo.png"])

    run(ff + ["-i", "color=0xffb347:s=600x300", "-frames:v", "1", a / "branding/icon-launcher.png"])
    run(ff + ["-i", "color=0xffb347:s=600x300", "-frames:v", "1", a / "branding/logo-game.png"])

    run(ff + ["-i", "color=0xff4fa0:s=64x64", "-frames:v", "1", a / "branding/app.ico"])

    for i, c in enumerate(("0x203060", "0x603040", "0x206050"), 1):

        run(ff + ["-i", f"color={c}:s=1920x1080", "-frames:v", "1", a / f"slides/slide_{i:02}.jpg"])

    run(ff + ["-i", "sine=d=20", a / "audio/theme.wav"])

    for i, s in enumerate(("testsrc", "testsrc2"), 1):

        run(ff + ["-i", f"{s}=s=1280x720:r=30:d=6", "-f", "lavfi", "-i", "sine=d=6", "-pix_fmt", "yuv420p", "-c:v", "libx264", a / f"video/intro_{i:02}.mp4"])

    return a

def roslyn():

    dotnet = shutil.which("dotnet")

    if not dotnet:

        sys.exit("DOTNET NOT FOUND: install the .NET SDK and run the build again.")

    base = Path(dotnet).parent / "sdk"

    compilers = sorted(base.glob("*/Roslyn/bincore/csc.dll"))

    if not compilers:

        sys.exit("ROSLYN NOT FOUND: install the .NET SDK, not only the runtime.")

    return compilers[-1]

def compile_exe(cfg, out, main, layout, icon):

    fw = Path("C:/Windows/Microsoft.NET/Framework64/v4.0.30319")

    refs = [fw / n for n in ("mscorlib.dll", "System.dll", "System.Core.dll", "System.Xml.dll", "System.Xaml.dll",

                             "WPF/PresentationCore.dll", "WPF/PresentationFramework.dll", "WPF/WindowsBase.dll")]

    title = cfg["sections"]["launcher"]["values"]

    info = CACHE / f"{main}.info.cs"

    info.write_text(

        "using System.Reflection;\n"

        f"[assembly: AssemblyTitle({json.dumps(title['game'] if main == 'Game' else title['game'], ensure_ascii=False)})]\n"

        f"[assembly: AssemblyProduct({json.dumps(title['game'], ensure_ascii=False)})]\n"

        "[assembly: AssemblyCompany(\"crim\")]\n"

        f"[assembly: AssemblyFileVersion({json.dumps(cfg['version'])})]\n"

        "[assembly: System.Runtime.Versioning.TargetFramework(\".NETFramework,Version=v4.8\")]\n", encoding="utf-8")

    run(["dotnet", roslyn(), "-nologo", "-noconfig", "-nostdlib", "-target:winexe", "-platform:x64", "-optimize",

         "-langversion:latest", f"-main:{main}", f"-out:{out}", f"-win32icon:{icon}",

         f"-resource:{layout},layout", f"-resource:{ROOT / 'src/UI/launcher.xaml'},launcher.xaml",

         f"-resource:{ROOT / 'src/lang.txt'},lang",

         *[f"-r:{r}" for r in refs], *sorted((ROOT / "src").rglob("*.cs")), info])

def png_icon(cfg, src):
    frames = []
    for size in (16, 32, 48, 64, 128, 256):
        out = CACHE / f"icon_{size}.png"
        run([cfg["ffmpeg"], "-y", "-v", "error", "-i", src, "-vf", f"scale={size}:{size}:force_original_aspect_ratio=decrease:flags=lanczos,format=rgba,pad={size}:{size}:(ow-iw)/2:(oh-ih)/2:color=black@0", "-frames:v", "1", out])
        frames.append((size, out.read_bytes()))
        out.unlink()
    offset = 6 + 16 * len(frames)
    head, body = struct.pack("<HHH", 0, 1, len(frames)), b""
    for size, data in frames:
        head += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset + len(body))
        body += data
    ico = CACHE / "launcher.ico"
    ico.write_bytes(head + body)
    return ico

def main():

    progress("Starting build")

    config_path = ROOT / "config.json"

    check_file(config_path, "configuration")

    text = config_path.read_text(encoding="utf-8")
    names = json.loads(text)["names"]
    for key, value in names.items():
        if not value.strip() or any(c in value for c in '\\/:*?"<>|{}='):
            sys.exit(f"INVALID NAME: {key}")
    for key, value in names.items():
        text = text.replace("{" + key + "}", value)
    cfg = json.loads(text)

    CACHE.mkdir(exist_ok=True)

    if TEST:

        cfg.update(launcher_exe="TestLauncher.exe", zip_name="Test.zip")

        cfg["sections"]["game"]["values"].update(window_title="Test", console_header="TEST")
        cfg["sections"]["launcher"]["values"]["game"] = "TEST"

        cfg["sections"]["launcher"]["values"]["save_folder"] = "WhyMeTest"

    assets = test_assets(cfg) if TEST else ROOT / "assets"

    if not TEST:

        progress("Checking source files")

        theme = assets / "audio/theme.wav"
        if not theme.exists():
            parts = sorted(theme.parent.glob("theme.wav.0*"))
            if parts:
                with theme.open("wb") as whole:
                    for part in parts:
                        whole.write(part.read_bytes())

        required = [

            ROOT / "src/UI/launcher.xaml", ROOT / "src/lang.txt",

            assets / "branding/logo-game.png", assets / "branding/icon-launcher.png", assets / "branding/splash.png",
            assets / "branding/wave.png", assets / "branding/surfer.png",

            assets / "audio/theme.wav",

        ]

        for required_file in required:

            check_file(required_file, "build source")

        if not any((ROOT / "src").rglob("*.cs")):

            sys.exit(f"NO C# FILE FOUND IN: {ROOT / 'src'}")

        if not assets.joinpath("slides").is_dir():

            sys.exit(f"MISSING FOLDER: {assets / 'slides'}")

    if TEST:

        cfg["sections"]["timing"]["values"].update(install_seconds="6", loading_seconds="8")

    progress("Step 1/6 - Encoding media")

    music = encode(cfg, assets / "audio/theme.wav", "theme.m4a", ["-vn", "-c:a", "aac", "-b:a", f"{cfg['audio_kbps']}k"])

    if "--encode" in sys.argv:

        return

    progress("Step 2/6 - Preparing output folder")

    name = Path(cfg["zip_name"]).stem

    dist = (CACHE / "test_dist" if TEST else ROOT / "dist") / name

    if dist.exists():

        shutil.rmtree(dist)

    dist.mkdir(parents=True)

    layout = {"runner_exe": cfg["runner_exe"], "game_dir": cfg["game_dir"], "game_master": cfg["game_master"]}

    for key, sec in cfg["sections"].items():

        layout["section." + key] = sec["file"]

        data = pack(sec["values"])

        assert unpack(data) == {k: str(v) for k, v in sec["values"].items()}

        put(dist / sec["file"], data)

    sources = {"title_logo": assets / "branding/logo-game.png",
               "splash": assets / "branding/splash.png",
               "wave": assets / "branding/wave.png",
               "surfer": assets / "branding/surfer.png",
               "music": music}

    for key, src in sources.items():

        layout[key] = cfg["assets"][key]

        copy(src, dist / layout[key])

    slides = sorted((assets / "slides").iterdir())

    layout["slides"] = str(len(slides))

    for i, src in enumerate(slides, 1):

        layout[f"slide{i}"] = cfg["assets"]["slide"].format(i)

        copy(src, dist / layout[f"slide{i}"])

    paths = [v.lower() for k, v in layout.items() if k != "slides"]

    assert len(paths) == len(set(paths)), "two entries share one path"

    progress("Checking languages and compiling launcher")

    rows = [l.split("|") for l in (ROOT / "src/lang.txt").read_text(encoding="utf-8").splitlines() if l]

    assert all(len(r) == len(rows[0]) for r in rows), [r[0] for r in rows if len(r) != len(rows[0])]

    assert len({r[0] for r in rows}) == len(rows)

    layout_file = CACHE / "layout.bin"

    layout_file.write_bytes(pack(layout))

    launcher_icon = png_icon(cfg, assets / "branding/icon-launcher.png")

    compile_exe(cfg, dist / cfg["launcher_exe"], "Gta6Launcher.Launcher", layout_file, launcher_icon)

    if TEST:

        return

    progress("Step 6/6 - Creating ZIP")

    archive = dist.parent / cfg["zip_name"]

    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=1) as z:

        big = {dist / layout["music"]}

        files_to_zip = [f for f in sorted(dist.rglob("*")) if f.is_file()]

        total = len(files_to_zip)

        for index, f in enumerate(files_to_zip, 1):

            z.write(f, Path(name) / f.relative_to(dist), zipfile.ZIP_STORED if f in big else None)

            if index == total or index % 10 == 0:

                print(f"[ZIP] {index}/{total} files added", flush=True)

    with zipfile.ZipFile(archive) as z:

        assert z.testzip() is None

    print(f"{archive}: {archive.stat().st_size >> 20} MB")

    progress("BUILD COMPLETE")

main()
