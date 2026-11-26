using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;

namespace Gta6Launcher;


static class LogConsole
{
    [StructLayout(LayoutKind.Sequential)]
    struct IoCounters { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }

    [StructLayout(LayoutKind.Sequential)]
    struct Region { public IntPtr Base, AllocationBase; public uint AllocationProtect, Align1; public IntPtr Size; public uint State, Protect, Type, Align2; }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus { public uint Length, Load; public ulong TotalRam, FreeRam, TotalPage, FreePage, TotalVirtual, FreeVirtual, Extended; }

    [DllImport("kernel32.dll")] static extern IntPtr VirtualQuery(IntPtr address, out Region region, IntPtr size);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")] static extern bool AllocConsole();
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int id);
    [DllImport("kernel32.dll")] static extern bool GetConsoleMode(IntPtr handle, out uint mode);
    [DllImport("kernel32.dll")] static extern bool SetConsoleMode(IntPtr handle, uint mode);
    [DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

    static readonly BlockingCollection<string> queue = new(4000);
    static readonly Process process = Process.GetCurrentProcess();
    static readonly Stopwatch watch = new();
    static readonly string prefix = Data.Get("game", "log_prefix");
    static IoCounters lastIo;
    static TimeSpan lastCpu, lastFrame;
    static double worst;
    static int frames;
    static long total;
    static long cursor, regions;
    static int modules;

    public static void Open(string title)
    {
        if (!AllocConsole()) return;
        var output = GetStdHandle(-11);
        if (GetConsoleMode(output, out var mode)) SetConsoleMode(output, mode | 4);
        Console.Title = title;
        var writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        new Thread(() => { foreach (var line in queue.GetConsumingEnumerable()) writer.WriteLine(line); }) { IsBackground = true }.Start();
        GetProcessIoCounters(process.Handle, out lastIo);
        lastCpu = process.TotalProcessorTime;
        watch.Start();
        Info("host", $"maded by @crim not affiliated with any game publisher");
        var boot = new Thread(Components) { IsBackground = true };
        boot.Start();
        CompositionTarget.Rendering += (_, e) =>
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == lastFrame) return;
            if (lastFrame != TimeSpan.Zero) worst = Math.Max(worst, (now - lastFrame).TotalMilliseconds);
            lastFrame = now;
            frames++;
            total++;
        };
    }

    static string Registry(string path, string name) => (Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + path, name, null) as string)?.Trim() ?? "unknown";

    static void Components()
    {
        Info("cpu", $"{Registry(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString")}; {Environment.ProcessorCount} logical processors");
        const string video = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\0000";
        var size = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + video, "HardwareInformation.qwMemorySize", null);
        Info("gpu", $"{Registry(video, "DriverDesc")}; driver {Registry(video, "DriverVersion")}; vram {(size is long bytes ? bytes / 1048576 : 0)} MB; render tier {RenderCapability.Tier >> 16}");
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
        if (GlobalMemoryStatusEx(ref memory)) Info("ram", $"{memory.TotalRam / 1073741824.0:F2} GB; {memory.FreeRam / 1073741824.0:F2} GB free; load {memory.Load}%");
        Info("os", $"{Registry(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion")}; build {Registry(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild")}");
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Data.Base)));
        Info("disk", $"{drive.Name} {drive.DriveFormat}; {drive.AvailableFreeSpace / 1073741824.0:F2} GB free of {drive.TotalSize / 1073741824.0:F2} GB");
    }

    static void Modules()
    {
        var list = process.Modules;
        for (; modules < list.Count; modules++)
        {
            var m = list[modules];
            Info("module", $"{m.ModuleName} mapped 0x{m.BaseAddress.ToInt64():x12}+0x{m.ModuleMemorySize:x}; entry 0x{m.EntryPointAddress.ToInt64():x12}; {m.ModuleMemorySize / 1048576.0:F2} MB");
        }
    }

    static void Walk()
    {
        var shown = 0;
        var size = (IntPtr)Marshal.SizeOf(typeof(Region));
        for (var i = 0; i < 400 && shown < 5; i++)
        {
            if (VirtualQuery((IntPtr)cursor, out var region, size) == IntPtr.Zero) { cursor = 0; regions = 0; return; }
            var start = region.Base.ToInt64();
            cursor = start + region.Size.ToInt64();
            if (region.State != 0x1000) continue;
            regions++;
            if (region.Size.ToInt64() < 0x40000) continue;
            var kind = region.Type == 0x1000000 ? "image" : region.Type == 0x40000 ? "mapped" : "private";
            Info("pages", $"region {regions} at 0x{start:x12}+0x{region.Size.ToInt64():x} (alloc 0x{region.AllocationBase.ToInt64():x12}); {kind}; protect 0x{region.Protect:x2}; {region.Size.ToInt64() / 1048576.0:F2} MB");
            shown++;
        }
    }

    public static void Info(string module, FormattableString message) => Write("32", "INFO", module, message.ToString(CultureInfo.InvariantCulture));
    public static void Warn(string module, FormattableString message) => Write("33", "WARN", module, message.ToString(CultureInfo.InvariantCulture));

    static void Write(string color, string level, string module, string message)
    {
        if (!watch.IsRunning) return;
        var text = Regex.Replace(message, @"\d+\.\d+(?= (fps|ms))", "\x1b[33m$0\x1b[0m");
        queue.TryAdd($"\x1b[90m{DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.ffffff", CultureInfo.InvariantCulture)}Z\x1b[0m  \x1b[{color}m{level}\x1b[0m \x1b[36m{prefix}::{module}\x1b[0m: {text}");
    }

    public static void Sample()
    {
        var seconds = watch.Elapsed.TotalSeconds;
        if (!watch.IsRunning || seconds < 0.5) return;
        watch.Restart();
        process.Refresh();
        GetProcessIoCounters(process.Handle, out var io);
        var cpu = process.TotalProcessorTime;
        var load = (cpu - lastCpu).TotalSeconds / seconds / Environment.ProcessorCount * 100;
        Info("frame", $"{frames / seconds:F2} fps; {(frames > 0 ? seconds * 1000 / frames : 0):F2} ms/frame; worst {worst:F2} ms; {total} frames");
        Info("memory", $"working set {process.WorkingSet64 / 1048576.0:F2} MB; private {process.PrivateMemorySize64 / 1048576.0:F2} MB; managed {GC.GetTotalMemory(false) / 1048576.0:F2} MB; {process.Threads.Count} threads; {process.HandleCount} handles");
        Info("io", $"read {(io.ReadBytes - lastIo.ReadBytes) / 1048576.0:F2} MB in {io.ReadOps - lastIo.ReadOps} ops; wrote {(io.WriteBytes - lastIo.WriteBytes) / 1048576.0:F2} MB; cpu {load:F1}%");
        Modules();
        Walk();
        lastIo = io;
        lastCpu = cpu;
        frames = 0;
        worst = 0;
    }
}
