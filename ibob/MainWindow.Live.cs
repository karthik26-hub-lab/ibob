using System;
using System.Linq;
using System.Windows;
using System.Windows.Shapes;

namespace Ibob;

// Live activities: while something is going on, the closed pill widens a little to show it on either side of the eyes.
// Most important first: a meeting about to start, a running focus timer, a conversion in progress, music playing.
public partial class MainWindow
{
    const double LiveWidth = 150;   // closed pill width while showing a live activity
    string liveKind;                // null, "meeting", "focus", "work" or "music"
    string workText;                // e.g. "Merging…" while a conversion runs
    bool musicPlaying;

    // Closed width: the normal pill, or wider while a live activity is showing (scaled with the chosen pill size).
    double ClosedWidth => liveKind == null ? PillWidth : LiveWidth * PillHeight / 22;

    // Runs every second (and when music starts or stops).
    void UpdateLive()
    {
        var now = DateTime.Now;
        var meeting = meetings.FirstOrDefault(m => !m.AllDay && m.Start > now && m.Start - now <= TimeSpan.FromMinutes(15));
        string kind = meeting != null ? "meeting" : focusRunning ? "focus" : workText != null ? "work" : musicPlaying ? "music" : null;

        LiveArt.Visibility = kind == "music" ? Visibility.Visible : Visibility.Collapsed;
        LiveArt.Background = Art.Background;   // the album cover from Home
        LiveGlyph.Visibility = kind is "meeting" or "work" ? Visibility.Visible : Visibility.Collapsed;
        LiveGlyph.Text = kind == "meeting" ? "" : "";
        FocusRing.Visibility = kind == "focus" ? Visibility.Visible : Visibility.Collapsed;
        EqBars.Visibility = kind == "music" ? Visibility.Visible : Visibility.Collapsed;
        LiveText.Text = kind switch
        {
            "meeting" => $"{Math.Ceiling((meeting.Start - now).TotalMinutes)} min",
            "focus" => FocusClock.Text,
            "work" => workText,
            _ => "",
        };
        LiveText.Visibility = LiveText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (kind == liveKind) return;
        liveKind = kind;
        if (!isOpen && !alerting) SizePill(ClosedWidth, PillHeight, PillHeight / 2, 300);
    }

    // The three little music bars bounce with the sound (called ~30 times a second).
    void BounceBars()
    {
        if (liveKind != "music" || isOpen) return;
        foreach (Rectangle bar in EqBars.Children)
            bar.Height = 3 + musicLevel * 9 * (0.4 + random.NextDouble() * 0.6);
    }

    // Wraps a long job so the pill shows it ("Merging…") while it runs.
    void Working(string text)
    {
        workText = text;
        UpdateLive();
    }
}
