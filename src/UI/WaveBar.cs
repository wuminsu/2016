using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Gta6Launcher;


class WaveBar
{
    readonly Canvas canvas = new();
    readonly RectangleGeometry mask = new();
    readonly Image surfer;
    readonly RotateTransform lean = new();
    readonly TranslateTransform place = new();
    readonly double[] crest;
    readonly double width, height, surferWidth, surferHeight;
    double value;

    public WaveBar(Panel host, double width, double surferSize)
    {
        this.width = width;
        var image = Data.Image("wave");
        height = width * image.PixelHeight / image.PixelWidth;
        crest = Profile(image);
        var rider = Data.Image("surfer");
        surferHeight = surferSize;
        surferWidth = surferSize * rider.PixelWidth / rider.PixelHeight;

        canvas.Width = width;
        canvas.Height = height;
        canvas.HorizontalAlignment = HorizontalAlignment.Left;
        canvas.VerticalAlignment = VerticalAlignment.Bottom;
        canvas.IsHitTestVisible = false;
        var swell = new ScaleTransform();
        var sea = new Canvas { Width = width, Height = height, RenderTransform = swell, RenderTransformOrigin = new Point(0.5, 1) };
        sea.Children.Add(new Image { Source = image, Width = width, Height = height, Opacity = 0.16 });
        sea.Children.Add(new Image { Source = image, Width = width, Height = height, Clip = mask });
        canvas.Children.Add(sea);

        var bob = new TranslateTransform();
        var rock = new RotateTransform();
        var moves = new TransformGroup();
        foreach (var t in new Transform[] { rock, lean, bob, place }) moves.Children.Add(t);
        surfer = new Image { Source = rider, Width = surferWidth, Height = surferHeight, RenderTransformOrigin = new Point(0.5, 1), RenderTransform = moves };
        canvas.Children.Add(surfer);
        host.Children.Add(canvas);

        Loop(swell, ScaleTransform.ScaleYProperty, 0.94, 1.05, 1.3);
        Loop(bob, TranslateTransform.YProperty, -surferSize * 0.035, surferSize * 0.035, 0.8);
        Loop(rock, RotateTransform.AngleProperty, -4, 4, 1.1);
        Value = 0;
    }

    public double Value
    {
        get => value;
        set
        {
            this.value = Math.Max(0, Math.Min(1, value));
            var x = this.value * width;
            mask.Rect = new Rect(0, -height, x, height * 2);
            var column = (int)(this.value * (crest.Length - 1));
            var span = crest.Length / 40;
            var left = Math.Max(0, column - span);
            var right = Math.Min(crest.Length - 1, column + span);
            var slope = (crest[right] - crest[left]) * height / Math.Max(1, (right - left) * width / crest.Length);
            lean.Angle = Math.Max(-22, Math.Min(22, Math.Atan(slope) * 180 / Math.PI));
            place.X = Math.Max(-surferWidth * 0.3, Math.Min(width - surferWidth * 0.7, x - surferWidth / 2));
            place.Y = crest[column] * height - surferHeight * 0.92;
        }
    }

    static void Loop(Animatable target, DependencyProperty property, double from, double to, double seconds) =>
        target.BeginAnimation(property, new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });

    static double[] Profile(BitmapSource source)
    {
        var image = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int w = image.PixelWidth, h = image.PixelHeight, run = Math.Max(4, h / 20);
        var pixels = new byte[w * h * 4];
        image.CopyPixels(pixels, w * 4, 0);
        var raw = new double[w];
        for (var x = 0; x < w; x++)
        {
            var solid = 0;
            raw[x] = 1;
            for (var y = 0; y < h; y++)
            {
                solid = pixels[(y * w + x) * 4 + 3] > 180 ? solid + 1 : 0;
                if (solid < run) continue;
                raw[x] = (y - run + 1) / (double)h;
                break;
            }
        }
        var smooth = new double[w];
        var radius = w / 50;
        for (var x = 0; x < w; x++)
        {
            double sum = 0;
            var count = 0;
            for (var i = Math.Max(0, x - radius); i <= Math.Min(w - 1, x + radius); i++, count++) sum += raw[i];
            smooth[x] = sum / count;
        }
        return smooth;
    }
}
