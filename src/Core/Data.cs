using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

namespace Gta6Launcher;

static class Data
{
    public static readonly string Base = AppDomain.CurrentDomain.BaseDirectory;
    static readonly Dictionary<string, string> Layout = Parse(Resource("layout"));
    static readonly Dictionary<string, Dictionary<string, string>> Sections = new();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool CreateHardLink(string link, string target, IntPtr security);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);

    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string file, int index, int width, int height, IntPtr[] icons, IntPtr ids, uint count, uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct BrowseInfo { public IntPtr Owner, Root, Display; public string Title; public uint Flags; public IntPtr Callback, Param; public int Image; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHBrowseForFolder(ref BrowseInfo bi);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHGetPathFromIDList(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder path);
    [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);

    public static string PickFolder(string title)
    {
        var bi = new BrowseInfo { Title = title, Flags = 0x41 };
        var pidl = SHBrowseForFolder(ref bi);
        if (pidl == IntPtr.Zero) return null;
        var sb = new StringBuilder(260);
        var ok = SHGetPathFromIDList(pidl, sb);
        CoTaskMemFree(pidl);
        return ok ? sb.ToString() : null;
    }

    public static BitmapSource AppIcon()
    {
        var icon = new IntPtr[1];
        if (PrivateExtractIcons(Assembly.GetExecutingAssembly().Location, 0, 128, 128, icon, IntPtr.Zero, 1, 0) != 1 || icon[0] == IntPtr.Zero) return null;
        return System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
    }

    public static void TaskbarIcon(Window window)
    {
        var large = new IntPtr[1];
        if (ExtractIconEx(Assembly.GetExecutingAssembly().Location, 0, large, null, 1) == 0 || large[0] == IntPtr.Zero) return;
        SendMessage(new System.Windows.Interop.WindowInteropHelper(window).Handle, 0x80, (IntPtr)1, large[0]);
    }

    static readonly string[][] Words = Encoding.UTF8.GetString(Resource("lang")).TrimStart('﻿').Replace("\r", "").Split('\n').Where(l => l != "").Select(l => l.Split('|')).ToArray();
    public static string[] Languages => Words[0];

    public static string Tr(string text)
    {
        var column = Array.IndexOf(Languages, State.Text("language", "English"));
        return column < 1 ? text : Words.FirstOrDefault(w => w[0] == text)?[column] ?? text;
    }

    static byte[] Resource(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    static Dictionary<string, string> Parse(byte[] raw)
    {
        var text = Encoding.UTF8.GetString(raw.Skip(4).Select(b => (byte)(b ^ 0x5A)).ToArray());
        return text.Split('\n').Select(l => l.Split(new[] { '=' }, 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
    }

    public static string Raw(string key) => Layout[key];
    public static string PathOf(string key) => Path.Combine(Base, Layout[key].Replace('/', '\\'));

    public static string Get(string section, string key)
    {
        if (!Sections.TryGetValue(section, out var values))
            Sections[section] = values = Parse(File.ReadAllBytes(PathOf("section." + section)));
        return values[key];
    }

    public static double Num(string section, string key) => double.Parse(Get(section, key), CultureInfo.InvariantCulture);

    public static Window LoadWindow(string name)
    {
        using var s = new MemoryStream(Resource(name));
        return (Window)XamlReader.Load(s);
    }

    public static BitmapImage Image(string key, int width = 0)
    {
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        b.StreamSource = new MemoryStream(File.ReadAllBytes(PathOf(key)));
        if (width > 0) b.DecodePixelWidth = width;
        b.EndInit();
        b.Freeze();
        return b;
    }

    public static Uri Media(string key, string extension)
    {
        var source = PathOf(key);
        if (!File.Exists(source)) throw new FileNotFoundException(source);
        var link = source + extension;
        Release(key, extension);
        if (File.Exists(link) || CreateHardLink(link, source, IntPtr.Zero)) return new Uri(link);
        var copy = Path.Combine(Path.GetTempPath(), "wm_" + key + extension);
        var old = new FileInfo(copy);
        if (!old.Exists || old.Length != new FileInfo(source).Length) File.Copy(source, copy, true);
        return new Uri(copy);
    }

    public static void Release(string key, string extension)
    {
        try { File.Delete(PathOf(key) + extension); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void Run(Func<Window> create)
    {
        var app = new Application();
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; Fail(e.Exception); app.Shutdown(1); };
        try { app.Run(create()); }
        catch (Exception e) { Fail(e); }
    }

    static void Fail(Exception e)
    {
        var text = e is IOException ? "File missing or locked. Extract the whole ZIP archive before launching.\n\n" : "";
        MessageBox.Show(text + e.Message, "2016", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
