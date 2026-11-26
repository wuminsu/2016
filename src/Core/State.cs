using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Gta6Launcher;

static class State
{
    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Data.Get("launcher", "save_folder"));
    static string FilePath => Path.Combine(Folder, "settings.ini");
    public static bool Installed, Muted;
    public static double Music, Video;
    static readonly Dictionary<string, string> Options = new();
    public static bool On(string key, bool fallback = false) => Options.TryGetValue(key, out var v) ? v == "1" : fallback;
    public static string Text(string key, string fallback) => Options.TryGetValue(key, out var v) ? v : fallback;
    public static void Set(string key, string value) => Options[key] = value;

    public static void Load()
    {
        Music = Data.Num("timing", "music_volume");
        Video = Data.Num("timing", "video_volume");
        if (!File.Exists(FilePath)) return;
        var v = File.ReadAllLines(FilePath);
        if (v.Length < 4) return;
        Installed = v[0] == "1";
        Muted = v[1] == "1";
        if (double.TryParse(v[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var m)) Music = m;
        if (double.TryParse(v[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) Video = d;
        foreach (var p in v.Skip(4).Select(l => l.Split(new[] { '=' }, 2)).Where(p => p.Length == 2)) Options[p[0]] = p[1];
    }

    public static void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllLines(FilePath, new[] { Installed ? "1" : "0", Muted ? "1" : "0", Music.ToString(CultureInfo.InvariantCulture), Video.ToString(CultureInfo.InvariantCulture) }.Concat(Options.Select(o => o.Key + "=" + o.Value)));
    }
}
