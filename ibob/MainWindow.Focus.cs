using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ibob;

// Today's focus so far; resets on a new day.
public record FocusStats(DateTime Day, int Sessions, int Minutes);

// Focus timer (Pomodoro): pick a length and start it. A big ring on the Focus tab and a small one in the pill
// show the time left. When a focus session ends, ibob counts it and suggests a 5-minute break.
public partial class MainWindow
{
    static readonly Brush FocusOrange = new SolidColorBrush(Color.FromRgb(255, 159, 10));
    static readonly string FocusFile = Path.Combine(App.DataFolder, "focus.json");
    const int BreakMinutes = 5;
    const double BigRing = 140, BigRingThickness = 8;

    readonly DispatcherTimer focusTick = new() { Interval = TimeSpan.FromSeconds(1) };
    TimeSpan focusLength = TimeSpan.FromMinutes(25), focusLeft = TimeSpan.FromMinutes(25);
    DateTime focusEnds;
    bool focusRunning, onBreak;
    FocusStats today = new(DateTime.Today, 0, 0);

    void SetUpFocus()
    {
        focusTick.Tick += (_, _) => FocusTicked();
        try { today = JsonSerializer.Deserialize<FocusStats>(File.ReadAllText(FocusFile)) ?? today; } catch { }
        ShowFocus();
    }

    // Preset chips carry their minutes in Tag ("15", "25", ...).
    void FocusPreset(object sender, RoutedEventArgs e)
    {
        onBreak = false;
        SetFocusLength(TimeSpan.FromMinutes(int.Parse((string)((Button)sender).Tag)));
    }

    void SetFocusLength(TimeSpan length)
    {
        focusRunning = false;
        focusTick.Stop();
        focusLength = focusLeft = length;
        ShowFocus();
    }

    void FocusStartPause(object sender, RoutedEventArgs e)
    {
        focusRunning = !focusRunning;
        if (focusRunning) { focusEnds = DateTime.Now + focusLeft; focusTick.Start(); }
        else { focusLeft = focusEnds - DateTime.Now; focusTick.Stop(); }
        ShowFocus();
    }

    void FocusReset(object sender, RoutedEventArgs e) => SetFocusLength(focusLength);

    void FocusTicked()
    {
        focusLeft = focusEnds - DateTime.Now;
        if (focusLeft > TimeSpan.Zero) { ShowFocus(); return; }

        // Time's up: chime, flash the pill, and line up the next step.
        Chime();
        if (onBreak)
        {
            ShowAlert(null, "Break over · back to it", FocusIndex);
            onBreak = false;
            SetFocusLength(TimeSpan.FromMinutes(25));
        }
        else
        {
            CountSession(focusLength);
            ShowAlert(null, $"Focus done · take a {BreakMinutes} min break", FocusIndex);
            onBreak = true;
            SetFocusLength(TimeSpan.FromMinutes(BreakMinutes));
        }
    }

    void CountSession(TimeSpan length)
    {
        today = today.Day == DateTime.Today
            ? today with { Sessions = today.Sessions + 1, Minutes = today.Minutes + (int)length.TotalMinutes }
            : new FocusStats(DateTime.Today, 1, (int)length.TotalMinutes);
        Directory.CreateDirectory(App.DataFolder);
        File.WriteAllText(FocusFile, JsonSerializer.Serialize(today));
    }

    void ShowFocus()
    {
        var left = focusLeft < TimeSpan.Zero ? TimeSpan.Zero : focusLeft;
        double fraction = left.TotalSeconds / focusLength.TotalSeconds;
        Brush color = onBreak ? Green : FocusOrange;

        FocusClock.Text = left.ToString(left.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss");
        FocusMode.Text = onBreak ? "Break" : "Focus";
        FocusStartText.Text = focusRunning ? "Pause" : left < focusLength ? "Resume" : "Start";
        bool counted = today.Day == DateTime.Today && today.Sessions > 0;
        FocusStats.Text = counted ? $"{today.Sessions} session{(today.Sessions == 1 ? "" : "s")} today · {today.Minutes} min" : "No sessions yet today";

        // Big ring on the Focus tab, small ring in the pill (only while running); both shrink as time runs out.
        FocusArc.Stroke = color;
        FocusArc.Data = Arc(fraction, BigRing, BigRingThickness / 2);
        FocusRing.Visibility = focusRunning ? Visibility.Visible : Visibility.Collapsed;
        FocusRing.Stroke = color;
        FocusRing.Data = Arc(fraction, 12, 1);
    }

    // A circular arc starting at 12 o'clock, going clockwise, covering `fraction` of a circle
    // `size` wide, drawn `inset` in from the edge (half the line thickness, so the line isn't cut off).
    static Geometry Arc(double fraction, double size, double inset)
    {
        double r = size / 2 - inset;
        var center = new Point(size / 2, size / 2);
        if (fraction >= 0.999) return new EllipseGeometry(center, r, r);

        double angle = Math.Max(0, fraction) * 2 * Math.PI;
        var end = new Point(center.X + r * Math.Sin(angle), center.Y - r * Math.Cos(angle));
        var figure = new PathFigure { StartPoint = new Point(center.X, center.Y - r) };
        figure.Segments.Add(new ArcSegment(end, new Size(r, r), 0, fraction > 0.5, SweepDirection.Clockwise, true));
        return new PathGeometry(new[] { figure });
    }
}
