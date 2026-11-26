using System;
using System.Diagnostics;
using System.IO;

namespace Gta6Launcher;

static class RuntimeLauncher
{
    static string BaseDir => Data.Base.TrimEnd('\\');

    public static string Runner => Path.Combine(BaseDir, Data.Raw("runner_exe"));

    public static string DumpDir()
    {
        var dir = Environment.GetEnvironmentVariable("GTA6_GAME_DIR");
        if (string.IsNullOrEmpty(dir)) dir = State.Text("gamedir", "");
        if (!string.IsNullOrEmpty(dir)) return dir;
        var cfg = Data.Raw("game_dir");
        return cfg == "" ? BaseDir : Path.IsPathRooted(cfg) ? cfg : Path.GetFullPath(Path.Combine(BaseDir, cfg));
    }

    public static string Master() => Path.Combine(DumpDir(), Data.Raw("game_master"));

    public static bool Ready => File.Exists(Runner) && File.Exists(Master());

    public static Process Start(bool console)
    {
        var psi = new ProcessStartInfo(Runner, "run \"" + Master() + "\" --console series-s --execute")
        {
            WorkingDirectory = BaseDir,
            UseShellExecute = false,
        };

        if (console)
        {
            psi.RedirectStandardOutput = psi.RedirectStandardError = true;
            LogConsole.Open(Data.Get("game", "console_header"));
        }

        var proc = Process.Start(psi);
        if (console && proc != null)
        {
            proc.OutputDataReceived += (_, e) => { if (e.Data != null) LogConsole.Info("runtime", $"{e.Data}"); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) LogConsole.Warn("runtime", $"{e.Data}"); };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
        }
        return proc;
    }
}
