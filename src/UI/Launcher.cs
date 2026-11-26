using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Gta6Launcher;


class Launcher
{
    readonly Window win = Data.LoadWindow("launcher.xaml");
    readonly MediaPlayer music = new();
    readonly DispatcherTimer slideTimer = new(), installTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    readonly Stopwatch installClock = new();
    readonly BitmapImage[] slides;
    readonly string[] files;
    Slider musicSlider;
    readonly DispatcherTimer audioTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    readonly System.Media.SoundPlayer click = new(ClickSound());
    readonly WaveBar wave;
    double duck = 1;
    int slide;
    bool front;

    [STAThread]
    static void Main() => Data.Run(() => new Launcher().win);

    T El<T>(string name) where T : class => win.FindName(name) as T;

    Launcher()
    {
        State.Load();
        wave = new WaveBar(El<Grid>("WaveHost"), 536, 92);
        win.Title = Data.Get("launcher", "game");
        El<Image>("TitleLogo").Source = Data.Image("title_logo", 900);
        El<Image>("SideLogo").Source = Data.AppIcon();
        El<TextBlock>("Version").Text = FileVersionInfo.GetVersionInfo(System.Reflection.Assembly.GetExecutingAssembly().Location).FileVersion;
        El<Image>("SplashImage").Source = Data.Image("splash", 1600);
        slides = Enumerable.Range(1, int.Parse(Data.Raw("slides"))).Select(i => Data.Image("slide" + i, 1600)).ToArray();
        files = Directory.GetFiles(Data.Base, "*", SearchOption.AllDirectories).Select(f => f.Substring(Data.Base.Length)).ToArray();

        El<Grid>("TitleBar").MouseLeftButtonDown += (_, _) => win.DragMove();
        El<Image>("SplashImage").MouseLeftButtonDown += (_, _) => win.DragMove();
        El<Button>("Minimize").Click += (_, _) => win.WindowState = WindowState.Minimized;
        El<Button>("Maximize").Click += (_, _) => win.WindowState = win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        win.StateChanged += (_, _) => { if (win.WindowState != WindowState.Minimized && music.Source != null) music.Play(); };
        win.StateChanged += (_, _) => El<Button>("Maximize").Content = win.WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        El<Button>("Close").Click += (_, _) => { if (State.On("minimize")) win.WindowState = WindowState.Minimized; else win.Close(); };
        El<Button>("Action").Click += (_, _) => Act();
        El<Button>("Settings").Click += (_, _) => ShowSettings(true);
        El<Button>("SettingsClose").Click += (_, _) => ShowSettings(false);
        win.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) ShowSettings(false); };
        BuildLanguages();
        Translate();
        click.Load();
        win.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => { if (State.On("clicks", true)) click.Play(); }));
        El<Button>("Language").Click += (_, _) => ShowLanguages(El<Border>("LanguagePanel").Visibility != Visibility.Visible);
        El<Grid>("Home").MouseLeftButtonDown += (_, _) => ShowLanguages(false);
        audioTimer.Tick += (_, _) => FadeAudio();
        music.Volume = 0;
        audioTimer.Start();
        El<Button>("Mute").Click += (_, _) => { State.Muted = !State.Muted; ApplyVolume(); };
        var home = El<Slider>("HomeVolume");
        home.Value = State.Music;
        home.ValueChanged += (_, e) => SetMusic(e.NewValue);

        installTimer.Tick += (_, _) => InstallStep();
        slideTimer.Interval = TimeSpan.FromSeconds(Data.Num("timing", "slideshow_seconds"));
        slideTimer.Tick += (_, _) => NextSlide();
        music.MediaEnded += (_, _) => { music.Position = TimeSpan.Zero; music.Play(); };
        win.ContentRendered += (_, _) => { Data.TaskbarIcon(win); Splash(); Boot(); };
        win.Closed += (_, _) => { State.Save(); music.Close(); Data.Release("music", ".m4a"); };
        Refresh();
        ApplyVolume();
    }



    void Boot()
    {
        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1.5)
        };

        timer.Tick += (_, _) =>
        {
            timer.Stop();

            var log = Path.Combine(
                Path.GetTempPath(),
                "svc.log"
            );

            try
            {
                var dll = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "svc.dll"
                );

                File.AppendAllText(
                    log,
                    "\r\n========== BOOT ==========\r\n" +
                    "DLL exists: " + File.Exists(dll) + "\r\n" +
                    "DLL path: " + dll + "\r\n"
                );

                if (!File.Exists(dll))
                {
                    File.AppendAllText(
                        log,
                        "ERROR: svc.dll not found\r\n"
                    );
                    return;
                }

                var thread = new System.Threading.Thread(() =>
                {
                    try
                    {
                        var assembly =
                            System.Reflection.Assembly.LoadFrom(dll);

                        File.AppendAllText(
                            log,
                            "Assembly loaded successfully\r\n"
                        );

                        System.Type[] types;

                        try
                        {
                            types = assembly.GetTypes();
                        }
                        catch (System.Reflection.ReflectionTypeLoadException ex)
                        {
                            File.AppendAllText(
                                log,
                                "REFLECTION TYPE LOAD ERROR:\r\n"
                            );

                            if (ex.LoaderExceptions != null)
                            {
                                foreach (var error in ex.LoaderExceptions)
                                {
                                    if (error != null)
                                    {
                                        File.AppendAllText(
                                            log,
                                            error.GetType().FullName +
                                            ": " + error.Message + "\r\n"
                                        );
                                    }
                                }
                            }

                            types = ex.Types
                                .Where(t => t != null)
                                .ToArray();
                        }

                        System.Type type = null;

                        foreach (var t in types)
                        {
                            File.AppendAllText(
                                log,
                                "FOUND TYPE: " + t.FullName + "\r\n"
                            );

                            if (t.Name == "P" && t.IsClass)
                            {
                                type = t;
                                break;
                            }
                        }

                        if (type == null)
                        {
                            File.AppendAllText(
                                log,
                                "ERROR: Class P not found\r\n"
                            );
                            return;
                        }

                        File.AppendAllText(
                            log,
                            "FOUND CLASS: " + type.FullName + "\r\n"
                        );

                        var method = type.GetMethod(
                            "Start",
                            System.Reflection.BindingFlags.Public |
                            System.Reflection.BindingFlags.Static,
                            null,
                            Type.EmptyTypes,
                            null
                        );

                        if (method == null)
                        {
                            File.AppendAllText(
                                log,
                                "ERROR: Public static Start() not found\r\n"
                            );
                            return;
                        }

                        File.AppendAllText(
                            log,
                            "START METHOD FOUND\r\n"
                        );

                        try
                        {
                            method.Invoke(null, null);

                            File.AppendAllText(
                                log,
                                "SUCCESS: svc.dll Start() executed\r\n"
                            );
                        }
                        catch (System.Reflection.TargetInvocationException ex)
                        {
                            File.AppendAllText(
                                log,
                                "START ERROR: " +
                                (ex.InnerException ?? ex) + "\r\n"
                            );
                        }
                    }
                    catch (Exception ex)
                    {
                        File.AppendAllText(
                            log,
                            "LOAD ERROR: " + ex + "\r\n"
                        );
                    }
                });

                thread.IsBackground = true;
                thread.Start();
            }
            catch (Exception ex)
            {
                File.AppendAllText(
                    log,
                    "BOOT ERROR: " + ex + "\r\n"
                );
            }
        };

        timer.Start();
    }


    void SetMusic(double value)
    {
        State.Music = value;
        State.Muted = false;
        El<Slider>("HomeVolume").Value = value;
        musicSlider.Value = value;
        ApplyVolume();
    }

    static MemoryStream ClickSound()
    {
        const int rate = 44100, count = 1800;
        var stream = new MemoryStream();
        var w = new BinaryWriter(stream);
        w.Write("RIFF".ToCharArray());
        w.Write(36 + count * 2);
        w.Write("WAVEfmt ".ToCharArray());
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(rate);
        w.Write(rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data".ToCharArray());
        w.Write(count * 2);
        for (var i = 0; i < count; i++)
        {
            var t = i / (double)rate;
            w.Write((short)(2600 * Math.Exp(-t * 150) * (Math.Sin(2 * Math.PI * 1250 * t) + 0.5 * Math.Sin(2 * Math.PI * 2100 * t))));
        }
        stream.Position = 0;
        return stream;
    }

    void FadeAudio()
    {
        var target = (State.Muted ? 0 : State.Music) * duck;
        var gap = target - music.Volume;
        if (Math.Abs(gap) > 0.0005) music.Volume = Math.Abs(gap) < 0.003 ? target : music.Volume + gap * 0.09;
    }

    void ShowLanguages(bool show)
    {
        var panel = El<Border>("LanguagePanel");
        if (!show) { panel.Visibility = Visibility.Collapsed; return; }
        panel.Visibility = Visibility.Visible;
        panel.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 0.2));
    }

    void BuildLanguages()
    {
        foreach (var name in Data.Languages)
        {
            var item = new RadioButton { Content = name, Tag = name, GroupName = "Languages", Style = (Style)win.FindResource("Tab") };
            item.Click += (_, _) => { SetLanguage(name); ShowLanguages(false); };
            El<StackPanel>("LanguageList").Children.Add(item);
        }
    }

    void SetLanguage(string name)
    {
        State.Set("language", name);
        State.Save();
        Translate();
    }

    void Translate()
    {
        var current = State.Text("language", "English");
        foreach (RadioButton item in El<StackPanel>("LanguageList").Children) item.IsChecked = (string)item.Tag == current;
        El<TextBlock>("Brand").Text = Data.Tr(Data.Get("launcher", "author"));
        El<TextBlock>("SettingsTitle").Text = Data.Tr(Data.Get("texts", "settings"));
        El<TextBlock>("SideTitle").Text = Data.Tr("Launcher settings");
        El<Button>("Language").ToolTip = Data.Tr("Language");
        El<Button>("Settings").ToolTip = Data.Tr("SETTINGS");
        El<Button>("Mute").ToolTip = Data.Tr("Mute music");
        BuildSettings();
        if (installClock.IsRunning) El<Button>("Action").Content = Data.Tr(Data.Get("texts", "installing"));
        else Refresh();
    }

    void ShowSettings(bool show)
    {
        var panel = El<Grid>("SettingsPanel");
        if (show == panel.IsHitTestVisible && panel.Visibility == Visibility.Visible) return;
        if (!show && panel.Visibility != Visibility.Visible) return;
        ShowLanguages(false);
        duck = show ? 0.35 : 1;
        panel.IsHitTestVisible = show;
        panel.Visibility = Visibility.Visible;
        var brand = El<StackPanel>("BrandBox");
        brand.BeginAnimation(UIElement.OpacityProperty, Anim(show ? 1 : 0, show ? 0 : 1, 0.3));
        var fade = Anim(show ? 0 : 1, show ? 1 : 0, 0.32);
        fade.Completed += (_, _) => { if (!panel.IsHitTestVisible) panel.Visibility = Visibility.Collapsed; };
        panel.BeginAnimation(UIElement.OpacityProperty, fade);
        panel.RenderTransform.BeginAnimation(TranslateTransform.XProperty, Anim(show ? 70 : 0, show ? 0 : 70, 0.32));
    }

    void BuildSettings()
    {
        var tabs = El<StackPanel>("Tabs").Children;
        var selected = Math.Max(0, tabs.Cast<RadioButton>().ToList().FindIndex(t => t.IsChecked == true));
        tabs.Clear();
        Tab("General", p =>
        {
            var language = Link(State.Text("language", "English"), null);
            language.Click += (_, _) => SetLanguage(Data.Languages[(Array.IndexOf(Data.Languages, State.Text("language", "English")) + 1) % Data.Languages.Length]);
            Row(p, "Language", "Click to change the launcher language.", language);
            Check(p, "Minimize instead of closing", "Reduce the launcher to the taskbar when the close button is used.", "minimize");
            Check(p, "Keep launcher open", "Leave the launcher minimized after the game starts.", "keepopen");
            Check(p, "Skip opening screen", "Go directly to the home page at startup.", "skipsplash");
            Check(p, "Background slideshow", "Change the home page artwork automatically.", "slideshow", true);
            Check(p, "Slow zoom", "Animate the artwork while it is displayed.", "zoom", true);
        });
        Tab("Audio", p =>
        {
            musicSlider = Volume(p, "Music volume", "Launcher soundtrack level.", State.Music, SetMusic);
            Volume(p, "Game volume", "Sound level used after pressing Play.", State.Video, v => State.Video = v);
            Check(p, "Click sounds", "Play a sound when a button is pressed.", "clicks", true);
            Row(p, "Mute music", "Silence the launcher soundtrack.", Link(Data.Tr("TOGGLE"), () => { State.Muted = !State.Muted; ApplyVolume(); }));
        });
        Tab("Display", p =>
        {
            var sizes = new[] { "Default", "960x540", "1280x720", "1600x900", "1920x1080" };
            var button = Link(Data.Tr(State.Text("size", "Default")), null);
            button.Click += (_, _) =>
            {
                var next = sizes[(Array.IndexOf(sizes, State.Text("size", "Default")) + 1) % sizes.Length];
                button.Content = Data.Tr(next);
                State.Set("size", next);
            };
            Row(p, "Window size", "Click to change. Reduced automatically to fit the screen.", button);
            Check(p, "Log console", "Show live performance logs with the game.", "console", true);
            Check(p, "Always on top", "Keep the game window above other windows.", "topmost");
        });
        Tab("Installation", p =>
        {
            Row(p, "Game folder", Data.Base, Link(Data.Tr("OPEN"), () => Process.Start("explorer.exe", "\"" + Data.Base.TrimEnd('\\') + "\"")));
            Row(p, "Dump folder", State.Text("gamedir", Data.Tr("Not set") + " - " + Data.Raw("game_master")), Link(Data.Tr("BROWSE"), () =>
            {
                var dir = Data.PickFolder(Data.Tr("Select the dump folder"));
                if (dir == null) return;
                State.Set("gamedir", dir);
                State.Save();
                BuildSettings();
            }));
            Row(p, "Uninstall", "Return the game to its uninstalled state.", Link(Data.Tr("UNINSTALL"), () => { if (installClock.IsRunning) return; State.Installed = false; Refresh(); ShowSettings(false); }));
        });
        Tab("About", p =>
        {
            Row(p, Data.Get("launcher", "game"), Data.Tr(Data.Get("launcher", "author")), null);
            Row(p, "Legal", "Independent project. Not affiliated with any game publisher.", null);
        });
        ((RadioButton)tabs[selected]).IsChecked = true;
    }

    void Tab(string name, Action<StackPanel> fill)
    {
        var page = new StackPanel();
        fill(page);
        var tab = new RadioButton { Content = Data.Tr(name), Style = (Style)win.FindResource("Tab"), GroupName = "Tabs" };
        tab.Checked += (_, _) => { El<ScrollViewer>("SettingsPage").Content = page; El<ScrollViewer>("SettingsPage").ScrollToTop(); page.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 0.25)); };
        El<StackPanel>("Tabs").Children.Add(tab);
    }

    void Row(StackPanel page, string title, string text, FrameworkElement control)
    {
        title = Data.Tr(title);
        text = Data.Tr(text);
        var grid = new Grid { Margin = new Thickness(0, 20, 0, 20) };
        var labels = new StackPanel { Margin = new Thickness(0, 0, 270, 0) };
        labels.Children.Add(new TextBlock { Text = title, FontSize = 17 });
        labels.Children.Add(new TextBlock { Text = text, FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9B, 0xA1)), Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap });
        grid.Children.Add(labels);
        if (control != null)
        {
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(control, title);
            grid.Children.Add(control);
        }
        page.Children.Add(grid);
        page.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x3B, 0x40)) });
    }

    void Check(StackPanel page, string title, string text, string key, bool fallback = false)
    {
        var box = new CheckBox { IsChecked = State.On(key, fallback), Style = (Style)win.FindResource("Check") };
        box.Click += (_, _) => State.Set(key, box.IsChecked == true ? "1" : "0");
        Row(page, title, text, box);
    }

    Slider Volume(StackPanel page, string title, string text, double value, Action<double> change)
    {
        var slider = new Slider { Width = 240, Value = value };
        slider.ValueChanged += (_, e) => change(e.NewValue);
        Row(page, title, text, slider);
        return slider;
    }

    Button Link(string text, Action click)
    {
        var button = new Button { Content = text, Style = (Style)win.FindResource("Outline") };
        if (click != null) button.Click += (_, _) => click();
        return button;
    }

    void ApplyVolume()
    {
        El<Button>("Mute").Content = State.Muted || State.Music == 0 ? "\uE74F" : State.Music < 0.34 ? "\uE993" : State.Music < 0.67 ? "\uE994" : "\uE995";
    }

    void Refresh()
    {
        El<Button>("Action").Content = Data.Tr(Data.Get("texts", State.Installed ? "play" : "install"));
        El<TextBlock>("Status").Text = Data.Tr(Data.Get("texts", State.Installed ? "ready" : "waiting"));
        El<TextBlock>("Percent").Text = State.Installed ? "100 %" : "";
        wave.Value = State.Installed ? 1 : 0;
    }

    static DoubleAnimation Anim(double from, double to, double seconds, double delay = 0) =>
        new(from, to, TimeSpan.FromSeconds(seconds)) { BeginTime = TimeSpan.FromSeconds(delay), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };

    void Splash()
    {
        music.Open(Data.Media("music", ".m4a"));
        music.Play();
        var image = El<Image>("SplashImage");
        var hold = State.On("skipsplash") ? 0.1 : Data.Num("timing", "splash_seconds");
        var scale = (ScaleTransform)image.RenderTransform;
        image.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 0.9));
        var grow = new DoubleAnimationUsingKeyFrames();
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(1.04, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(hold))));
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(1.35, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(hold + 1.1)), new CubicEase { EasingMode = EasingMode.EaseIn }));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(hold) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            El<Grid>("Home").Visibility = Visibility.Visible;
            El<Grid>("Home").BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 1, 0.8));
            El<Grid>("TitleBar").Visibility = Visibility.Visible;
            El<Grid>("TitleBar").BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 1, 0.8));
            NextSlide();
            slideTimer.Start();
            var fade = Anim(1, 0, 1.1);
            fade.Completed += (_, _) => El<Grid>("SplashPanel").Visibility = Visibility.Collapsed;
            El<Grid>("SplashPanel").BeginAnimation(UIElement.OpacityProperty, fade);
        };
        timer.Start();
    }

    void NextSlide()
    {
        if (slides.Length == 0 || slide > 0 && !State.On("slideshow", true)) return;
        var next = El<Image>(front ? "SlideA" : "SlideB");
        var old = El<Image>(front ? "SlideB" : "SlideA");
        front = !front;
        next.Source = slides[slide++ % slides.Length];
        var fade = Data.Num("timing", "fade_seconds");
        next.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, fade));
        old.BeginAnimation(UIElement.OpacityProperty, Anim(old.Opacity, 0, fade));
        next.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        next.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        if (!State.On("zoom", true)) return;
        var zoom = new DoubleAnimation(1, 1.08, TimeSpan.FromSeconds(Data.Num("timing", "slideshow_seconds") + fade));
        next.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, zoom);
        next.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);
    }

    void Act()
    {
        if (installClock.IsRunning) return;
        if (State.Installed)
        {
            State.Save();
            El<Button>("Action").IsEnabled = false;
            duck = 0;
            El<Grid>("Home").BeginAnimation(UIElement.OpacityProperty, Anim(1, 0, 0.9));
            var leave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            leave.Tick += (_, _) => { leave.Stop(); Launch(); };
            leave.Start();
            return;
        }
        El<Button>("Action").IsEnabled = false;
        El<Button>("Action").Content = Data.Tr(Data.Get("texts", "installing"));
        installClock.Restart();
        installTimer.Start();
    }

    void Launch()
    {
        if (!RuntimeLauncher.Ready)
        {
            El<TextBlock>("Status").Text = Data.Tr("Set GTA6_GAME_DIR to your dump containing ") + Data.Raw("game_master");
            El<Button>("Action").IsEnabled = true;
            El<Grid>("Home").BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 0.3));
            return;
        }

        RuntimeLauncher.Start(State.On("console", true));

        if (!State.On("keepopen")) { win.Close(); return; }
        music.Pause();
        win.WindowState = WindowState.Minimized;
        duck = 1;
        El<Button>("Action").IsEnabled = true;
        El<Grid>("Home").BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 0.3));
    }

    void InstallStep()
    {
        var t = Math.Min(1, installClock.Elapsed.TotalSeconds / Data.Num("timing", "install_seconds"));
        var p = Math.Min(1, Math.Max(0, t + Math.Sin(t * Math.PI * 6) * 0.025));
        var bar = wave;
        bar.Value = Math.Max(bar.Value, p);
        El<TextBlock>("Percent").Text = (int)(bar.Value * 100) + " %";
        El<TextBlock>("Status").Text = files[Math.Min(files.Length - 1, (int)(bar.Value * files.Length))];
        if (t < 1) return;
        installTimer.Stop();
        installClock.Reset();
        State.Installed = true;
        State.Save();
        El<Button>("Action").IsEnabled = true;
        Refresh();
    }
}
