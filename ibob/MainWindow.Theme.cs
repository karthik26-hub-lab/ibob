using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Ibob;

// Themes for the open island (the closed pill always stays black, like a notch):
//   Black      – plain black (default)
//   Wallpaper  – your Windows wallpaper, softly blurred and dimmed; the accent colour is taken from it
//   Images     – a picture you choose, or a folder that rotates each time the island opens
//   Web, Night city, Sakura – drawn here in code (no copyrighted art)
public partial class MainWindow
{
    public static readonly string[] ThemeNames = { "Black", "Wallpaper", "Images", "Web", "Night city", "Sakura" };
    static readonly string[] PictureTypes = { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".gif", ".tif", ".tiff" };
    static readonly Color DefaultAccent = Color.FromRgb(10, 132, 255);
    int nextPicture;   // which picture of an image folder shows next

    // Called from ApplySettings and each time the island opens (so a folder of images rotates).
    void ApplyTheme()
    {
        StopThemeMotion();
        BackdropArt.Children.Clear();
        BackdropImage.Source = null;
        Color accent = DefaultAccent;

        switch (settings.Theme)
        {
            case "Wallpaper":
                string wallpaper = WallpaperPath();
                if (wallpaper != null) { BackdropImage.Source = LoadPicture(wallpaper, 160); accent = AccentOf(wallpaper); }
                BackdropShade.Opacity = 0.55;
                break;
            case "Images":
                string picture = NextPicture();
                if (picture != null) { BackdropImage.Source = LoadPicture(picture, 900); accent = AccentOf(picture); }
                BackdropShade.Opacity = 0.6;
                break;
            case "Web": accent = DrawWeb(); BackdropShade.Opacity = 0.25; break;
            case "Night city": accent = DrawCity(); BackdropShade.Opacity = 0.2; break;
            case "Sakura": accent = DrawSakura(); BackdropShade.Opacity = 0.25; break;
        }

        Resources["Accent"] = new SolidColorBrush(accent);
        Backdrop.Visibility = settings.Theme == "Black" || !isOpen ? Visibility.Collapsed : Visibility.Visible;
        if (BackdropImage.Source != null && isOpen) StartImageMotion();
    }

    // ---------- Pictures ----------

    // Windows' wallpaper setting; slideshows and Spotlight leave a copy in TranscodedWallpaper instead.
    static string WallpaperPath()
    {
        var path = new StringBuilder(260);
        SystemParametersInfo(0x0073, path.Capacity, path, 0);   // SPI_GETDESKWALLPAPER
        if (File.Exists(path.ToString())) return path.ToString();
        string copy = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        return File.Exists(copy) ? copy : null;
    }

    string NextPicture()
    {
        string chosen = settings.ThemeImages;
        if (File.Exists(chosen)) return chosen;
        if (!Directory.Exists(chosen)) return null;
        var pictures = Directory.GetFiles(chosen).Where(p => PictureTypes.Contains(System.IO.Path.GetExtension(p).ToLowerInvariant())).OrderBy(p => p).ToArray();
        return pictures.Length == 0 ? null : pictures[nextPicture++ % pictures.Length];
    }

    // Decoding at a small width blurs the picture for free when it's stretched back up (160 px = soft wallpaper blur).
    static BitmapSource LoadPicture(string path, int width)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path);
            image.DecodePixelWidth = width;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch { return null; }
    }

    // The most colourful bright pixel of a tiny copy of the picture, e.g. red for a red Spider-Man web.
    static Color AccentOf(string path)
    {
        try
        {
            var tiny = new FormatConvertedBitmap(LoadPicture(path, 24), PixelFormats.Bgra32, null, 0);
            var pixels = new byte[tiny.PixelWidth * tiny.PixelHeight * 4];
            tiny.CopyPixels(pixels, tiny.PixelWidth * 4, 0);
            Color best = DefaultAccent;
            double bestScore = 0.15;   // greyish pictures keep the default blue
            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                double max = Math.Max(r, Math.Max(g, b)) / 255.0, min = Math.Min(r, Math.Min(g, b)) / 255.0;
                double score = (max - min) * max;   // saturation × brightness
                if (score > bestScore) { bestScore = score; best = Color.FromRgb(r, g, b); }
            }
            return Brighter(best);
        }
        catch { return DefaultAccent; }
    }

    // Lifts dark accents so white text on them stays readable and they stand out on the dimmed background.
    static Color Brighter(Color c)
    {
        double max = Math.Max(c.R, Math.Max(c.G, c.B));
        double lift = max < 200 ? 200 / Math.Max(1, max) : 1;
        return Color.FromRgb((byte)Math.Min(255, c.R * lift), (byte)Math.Min(255, c.G * lift), (byte)Math.Min(255, c.B * lift));
    }

    // Slow drift and zoom ("Ken Burns"); the picture also leans a little towards the mouse.
    void StartImageMotion()
    {
        var zoom = new DoubleAnimation(1.06, 1.14, TimeSpan.FromSeconds(20)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        BackdropZoom.BeginAnimation(ScaleTransform.ScaleXProperty, zoom);
        BackdropZoom.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);
    }

    void StopThemeMotion()
    {
        BackdropZoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        BackdropZoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    void BackdropFollowMouse(object sender, MouseEventArgs e)
    {
        if (!isOpen || BackdropImage.Source == null) return;
        var p = e.GetPosition(Pill);
        BackdropShift.X = -(p.X - Pill.ActualWidth / 2) * 0.03;
        BackdropShift.Y = -(p.Y - Pill.ActualHeight / 2) * 0.03;
    }

    // The theme layer follows the pill's rounded corners (a plain clip would leave square corners poking out).
    void ClipBackdrop(object sender, SizeChangedEventArgs e) =>
        Backdrop.Clip = new RectangleGeometry(new Rect(0, 0, Pill.ActualWidth, Pill.ActualHeight), Pill.CornerRadius.TopLeft, Pill.CornerRadius.TopLeft);

    // ---------- Drawn themes (sized to the open island, 420 × 230) ----------

    // Dark red with a spider web spreading from the top-right corner.
    Color DrawWeb()
    {
        BackdropArt.Children.Add(Fill(new RadialGradientBrush(Color.FromRgb(120, 12, 22), Color.FromRgb(22, 3, 6)) { Center = new Point(0.85, 0.1), GradientOrigin = new Point(0.85, 0.1), RadiusX = 1, RadiusY = 1.2 }));
        var thread = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
        var hub = new Point(400, -10);
        const int spokes = 9;
        for (int i = 0; i <= spokes; i++)
        {
            double angle = Math.PI / 2 + i * (Math.PI / 2) / spokes;   // fan from straight down to straight left
            BackdropArt.Children.Add(new Line { X1 = hub.X, Y1 = hub.Y, X2 = hub.X + Math.Cos(angle) * 600, Y2 = hub.Y + Math.Sin(angle) * 600, Stroke = thread, StrokeThickness = 1 });
        }
        for (int ring = 1; ring <= 9; ring++)
        {
            double radius = ring * 55;
            var figure = new PathFigure { StartPoint = Around(hub, radius, Math.PI / 2) };
            for (int i = 1; i <= spokes; i++)
            {
                double a0 = Math.PI / 2 + (i - 1) * (Math.PI / 2) / spokes, a1 = Math.PI / 2 + i * (Math.PI / 2) / spokes;
                var sag = Around(hub, radius * 0.92, (a0 + a1) / 2);   // each thread sags a little towards the centre
                figure.Segments.Add(new QuadraticBezierSegment(sag, Around(hub, radius, a1), true));
            }
            BackdropArt.Children.Add(new System.Windows.Shapes.Path { Data = new PathGeometry(new[] { figure }), Stroke = thread, StrokeThickness = 1 });
        }
        return Color.FromRgb(232, 48, 58);
    }

    static Point Around(Point center, double radius, double angle) => new(center.X + Math.Cos(angle) * radius, center.Y + Math.Sin(angle) * radius);

    // Navy sky with stars, and a skyline of buildings with a few lit windows.
    Color DrawCity()
    {
        BackdropArt.Children.Add(Fill(new LinearGradientBrush(Color.FromRgb(10, 14, 38), Color.FromRgb(30, 44, 82), 90)));
        var random = new Random(4);   // same skyline every time
        for (int i = 0; i < 40; i++)
            BackdropArt.Children.Add(Dot(random.NextDouble() * 420, random.NextDouble() * 120, random.NextDouble() * 1.4 + 0.6, Color.FromArgb((byte)random.Next(90, 200), 255, 255, 255)));
        var building = new SolidColorBrush(Color.FromRgb(8, 11, 26));
        for (double x = -10; x < 430; )
        {
            double width = random.Next(24, 52), height = random.Next(50, 140);
            var block = new Rectangle { Width = width, Height = height, Fill = building };
            Canvas.SetLeft(block, x); Canvas.SetTop(block, 230 - height);
            BackdropArt.Children.Add(block);
            for (double wy = 230 - height + 8; wy < 222; wy += 12)
                for (double wx = x + 5; wx < x + width - 6; wx += 9)
                    if (random.NextDouble() < 0.22)
                        BackdropArt.Children.Add(Box(wx, wy, 4, 5, Color.FromArgb((byte)random.Next(120, 230), 255, 210, 122)));
            x += width + random.Next(2, 8);
        }
        return Color.FromRgb(90, 169, 255);
    }

    // Plum-pink dusk with cherry-blossom petals slowly drifting down.
    Color DrawSakura()
    {
        BackdropArt.Children.Add(Fill(new LinearGradientBrush(Color.FromRgb(58, 23, 48), Color.FromRgb(122, 59, 94), 90)));
        var random = new Random(9);
        for (int i = 0; i < 16; i++)
        {
            var petal = new Ellipse { Width = 9, Height = 6, Fill = new SolidColorBrush(Color.FromArgb(210, 255, 183, 197)), RenderTransformOrigin = new Point(0.5, 0.5) };
            var fall = new TranslateTransform(random.NextDouble() * 420, 0);
            var spin = new RotateTransform(random.Next(0, 360));
            petal.RenderTransform = new TransformGroup { Children = { spin, fall } };
            BackdropArt.Children.Add(petal);

            var seconds = TimeSpan.FromSeconds(7 + random.NextDouble() * 6);
            var begin = TimeSpan.FromSeconds(-random.NextDouble() * 12);   // start mid-fall so petals are spread out from the first moment
            fall.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-15, 245, seconds) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin });
            fall.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fall.X, fall.X - 40, seconds) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin });
            spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(spin.Angle, spin.Angle + 360, seconds) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin });
        }
        return Color.FromRgb(255, 143, 177);
    }

    static Rectangle Fill(Brush brush) => new() { Width = 420, Height = 240, Fill = brush };

    static Ellipse Dot(double x, double y, double size, Color color)
    {
        var dot = new Ellipse { Width = size, Height = size, Fill = new SolidColorBrush(color) };
        Canvas.SetLeft(dot, x); Canvas.SetTop(dot, y);
        return dot;
    }

    static Rectangle Box(double x, double y, double width, double height, Color color)
    {
        var box = new Rectangle { Width = width, Height = height, Fill = new SolidColorBrush(color) };
        Canvas.SetLeft(box, x); Canvas.SetTop(box, y);
        return box;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool SystemParametersInfo(int action, int size, StringBuilder text, int flags);
}
