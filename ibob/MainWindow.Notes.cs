using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Ibob;

// Notes tab: several notes on lined notepad paper in a handwriting font. Each saves as you type.
public partial class MainWindow
{
    const double RuleSpacing = 22;   // distance between the paper's lines; matches the text's line height
    static readonly string NotesFile = Path.Combine(App.DataFolder, "notes.json");
    static readonly string OldNotesFile = Path.Combine(App.DataFolder, "notes.txt");   // the single note from before

    List<string> notes = new();
    int note;                 // which note is showing
    bool switchingNote;       // true while swapping the text box to another note (not an edit)
    readonly DispatcherTimer notesSave = new() { Interval = TimeSpan.FromMilliseconds(800) };

    void LoadNotes()
    {
        try { notes = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(NotesFile)) ?? new(); }
        catch
        {
            notes = new();
            if (File.Exists(OldNotesFile)) notes.Add(File.ReadAllText(OldNotesFile));
        }
        if (notes.Count == 0) notes.Add("");

        notesSave.Tick += (_, _) => SaveNotes();
        // Scroll the paper's lines with the text so they stay under the writing.
        NotesBox.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) => RuleShift.Y = -(e.VerticalOffset % RuleSpacing)));
        ShowNote();
    }

    void ShowNote()
    {
        switchingNote = true;
        NotesBox.Text = notes[note];
        switchingNote = false;
        NoteCounter.Text = $"{note + 1} / {notes.Count}";
        ShowNotesHint();
    }

    // Saves shortly after you stop typing, so it never loses more than a moment of writing.
    void NotesChanged(object sender, TextChangedEventArgs e)
    {
        ShowNotesHint();
        if (switchingNote || notes.Count == 0) return;   // (no notes loaded at all in screenshot mode)
        notes[note] = NotesBox.Text;
        notesSave.Stop();
        notesSave.Start();
    }

    void SaveNotes()
    {
        notesSave.Stop();
        Directory.CreateDirectory(App.DataFolder);
        File.WriteAllText(NotesFile, JsonSerializer.Serialize(notes));
        NotesStatus.Text = "Saved";
    }

    void ShowNotesHint() => NotesHint.Visibility = NotesBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    void PreviousNote(object sender, RoutedEventArgs e) { note = Math.Max(0, note - 1); ShowNote(); }
    void NextNote(object sender, RoutedEventArgs e) { note = Math.Min(notes.Count - 1, note + 1); ShowNote(); }

    // A fresh page (reuses the current one if it's still empty).
    void NewNote(object sender, RoutedEventArgs e)
    {
        if (notes[note].Trim().Length > 0) { notes.Add(""); note = notes.Count - 1; SaveNotes(); }
        ShowNote();
        Activate();   // so you can type straight away
        NotesBox.Focus();
    }

    void DeleteNote(object sender, RoutedEventArgs e)
    {
        notes.RemoveAt(note);
        if (notes.Count == 0) notes.Add("");
        note = Math.Min(note, notes.Count - 1);
        SaveNotes();
        ShowNote();
        NotesStatus.Text = "Deleted";
    }

    void CopyNotes(object sender, RoutedEventArgs e)
    {
        if (NotesBox.Text.Length == 0) return;
        ignoreClipboardUntil = DateTime.Now.AddSeconds(1);
        Clipboard.SetText(NotesBox.Text);
        NotesStatus.Text = "Copied";
    }

    // Saves a copy of this note as a text file on the shelf (to drag into an email, chat or folder).
    void NotesToShelf(object sender, RoutedEventArgs e)
    {
        if (NotesBox.Text.Trim().Length == 0) return;
        Directory.CreateDirectory(ShelfFolder);
        AddToShelf(SaveText(NotesBox.Text));
        SaveShelf();
        NotesStatus.Text = "Added to shelf";
    }
}
