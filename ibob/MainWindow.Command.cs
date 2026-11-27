using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Ibob;

// One row in the search / command list.
public class Result : INotifyPropertyChanged
{
    public string Title { get; init; }
    public string Detail { get; init; }
    public string Glyph { get; init; }        // icon-font symbol, when there's no picture
    public ImageSource Icon { get; init; }
    public string FilePath { get; init; }     // set for files (right-click shows it in its folder, drag copies it)
    public Action Run { get; init; }

    bool selected;
    public bool Selected { get => selected; set { selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public event PropertyChangedEventHandler PropertyChanged;
}

// Search and commands: the 🔍 in the tab bar, or Alt + Space from anywhere.
// Type a file or app name, or a command: "task DBMS fri 5pm", "timer 25", "note buy milk", "25*18", "clip git".
public partial class MainWindow
{
    const int HotkeyId = 1;
    List<Result> results = new();
    int selectedResult, searchVersion;
    string hotkeyName = "Alt + Space";
    readonly Dictionary<string, ImageSource> appIcons = new();

    // ---------- Opening ----------

    void SearchClicked(object sender, RoutedEventArgs e) => OpenCommand();

    void OpenCommand()
    {
        if (!isOpen) Open(CommandIndex); else ShowPage(CommandIndex);
        Activate();   // take the keyboard so you can type straight away
        CommandBox.Focus();
        CommandBox.SelectAll();
        CommandTyped(null, null);
    }

    // Alt + Space (or Ctrl + Alt + Space if another app already uses Alt + Space) opens search from anywhere.
    void RegisterSearchHotkey()
    {
        var handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle).AddHook(HotkeyHook);
        const uint Alt = 0x1, Control = 0x2, NoRepeat = 0x4000, Space = 0x20;
        if (!RegisterHotKey(handle, HotkeyId, Alt | NoRepeat, Space))
        {
            RegisterHotKey(handle, HotkeyId, Alt | Control | NoRepeat, Space);
            hotkeyName = "Ctrl + Alt + Space";
        }
        SearchButton.ToolTip = $"Search files and apps, or type a command ({hotkeyName})";
    }

    IntPtr HotkeyHook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int HotkeyPressed = 0x0312;
        if (message == HotkeyPressed && (int)wParam == HotkeyId) { OpenCommand(); handled = true; }
        return IntPtr.Zero;
    }

    // Opened with the keyboard there's no mouse to move away, so clicking anywhere else closes it.
    void LostFocusToOtherApp(object sender, EventArgs e)
    {
        if (isOpen && page == CommandIndex) Collapse(null, null);
    }

    // ---------- Typing ----------

    // Commands and apps show at once; files follow a moment later (after you pause typing) from the search index.
    async void CommandTyped(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        string text = CommandBox.Text.Trim();
        CommandHint.Visibility = CommandBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        int version = ++searchVersion;

        var list = CommandResults(text);
        bool isCommand = list.Count > 0;
        if (!isCommand) list.AddRange(Finder.Apps(text, 4).Select(AppResult));
        ShowResults(list);
        if (isCommand || text.Length < 2 || demo) return;   // screenshot mode never shows your real files

        await Task.Delay(120);
        if (version != searchVersion) return;   // you kept typing
        var files = await Task.Run(() => Finder.Files(text, 12));
        if (version != searchVersion) return;
        list.AddRange(files.Select(FileResult));
        ShowResults(list);
    }

    void ShowResults(List<Result> list)
    {
        results = list;
        ResultList.ItemsSource = list;
        Select(0);
    }

    void Select(int index)
    {
        if (results.Count == 0) return;
        selectedResult = Math.Clamp(index, 0, results.Count - 1);
        for (int i = 0; i < results.Count; i++) results[i].Selected = i == selectedResult;
        ResultScroll.ScrollToVerticalOffset(Math.Max(0, selectedResult * 30 - 60));   // keep the selected row in view
    }

    // ↑ / ↓ choose, Enter runs, Esc closes.
    void CommandKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down) Select(selectedResult + 1);
        else if (e.Key == Key.Up) Select(selectedResult - 1);
        else if (e.Key == Key.Enter && results.Count > 0) results[selectedResult].Run();
        else if (e.Key == Key.Escape) Collapse(null, null);
        else return;
        e.Handled = true;
    }

    // ---------- Commands ----------

    List<Result> CommandResults(string text)
    {
        var list = new List<Result>();
        Match m;
        if ((m = Regex.Match(text, @"^(task|todo|t)\s+(.+)$", RegexOptions.IgnoreCase)).Success)
        {
            var (task, due) = TaskParser.Parse(m.Groups[2].Value, DateTime.Now);
            list.Add(new Result
            {
                Glyph = "", Title = "Add task: " + task, Detail = due?.ToString("ddd d MMM, h:mm tt") ?? "no due date",
                Run = () => { tasks.Add(new TaskItem { Text = task, Due = due, Created = DateTime.Now }); SaveTasks(); ShowTasks(); Done("Task added · " + task, PlanIndex); },
            });
        }
        else if ((m = Regex.Match(text, @"^(timer|focus)\s+(\d{1,3})\s*(m|min|mins|minutes)?$", RegexOptions.IgnoreCase)).Success)
        {
            int minutes = int.Parse(m.Groups[2].Value);
            list.Add(new Result
            {
                Glyph = "", Title = $"Start a {minutes}-minute focus timer", Detail = "Focus",
                Run = () => { onBreak = false; SetFocusLength(TimeSpan.FromMinutes(minutes)); FocusStartPause(null, null); Done($"Focus · {minutes} min started", FocusIndex); },
            });
        }
        else if ((m = Regex.Match(text, @"^(note|n)\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)).Success)
        {
            string body = m.Groups[2].Value;
            list.Add(new Result
            {
                Glyph = "", Title = "New note: " + body, Detail = "Notes",
                Run = () => { notes.Add(body); note = notes.Count - 1; SaveNotes(); ShowNote(); Done("Note saved", NotesIndex); },
            });
        }
        else if ((m = Regex.Match(text, @"^(clip|c)\s+(.+)$", RegexOptions.IgnoreCase)).Success)
        {
            var words = m.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var clip in history.Where(c => words.All(w => c.Text.Contains(w, StringComparison.OrdinalIgnoreCase))).Take(8))
                list.Add(new Result { Glyph = "", Title = clip.Preview, Detail = "Copy", Run = () => { CopyClip(clip); Done("Copied", ClipboardIndex); } });
        }
        else if (Regex.IsMatch(text, @"^[\d\s.+\-*/()%]+$") && Regex.IsMatch(text, @"\d\s*[+\-*/%]\s*[\d(]"))
        {
            // A sum: "25*18", "(1200+340)/4". DataTable.Compute does the arithmetic.
            try
            {
                string answer = System.Convert.ToDouble(new DataTable().Compute(text.Replace("%", "/100"), null), CultureInfo.InvariantCulture).ToString("0.##########", CultureInfo.InvariantCulture);
                list.Add(new Result
                {
                    Glyph = "", Title = "= " + answer, Detail = "Enter copies",
                    Run = () => { ignoreClipboardUntil = DateTime.Now.AddSeconds(1); Clipboard.SetText(answer); Done("Copied " + answer, CommandIndex); },
                });
            }
            catch { }   // not a complete sum yet
        }
        return list;
    }

    // Closes the island and confirms in the pill (hovering then opens the page the action belongs to).
    void Done(string message, int page)
    {
        Collapse(null, null);
        ShowAlert(null, message, page);
    }

    // ---------- Apps and files ----------

    Result AppResult(Found app) => new()
    {
        Icon = AppIcon(app), Title = app.Name, Detail = "App",
        Run = () => { Process.Start("explorer.exe", @"shell:AppsFolder\" + app.Path); Collapse(null, null); },
    };

    ImageSource AppIcon(Found app)
    {
        if (!appIcons.TryGetValue(app.Path, out var icon))
            appIcons[app.Path] = icon = Thumbnails.Get(@"shell:AppsFolder\" + app.Path, 32, iconOk: true);
        return icon;
    }

    Result FileResult(Found file) => new()
    {
        Icon = FileIcon(file.Path), Glyph = System.IO.Directory.Exists(file.Path) ? "" : null,
        Title = file.Name, Detail = file.Folder, FilePath = file.Path,
        Run = () => { Process.Start(new ProcessStartInfo(file.Path) { UseShellExecute = true }); Collapse(null, null); },
    };

    void ResultClicked(object sender, MouseButtonEventArgs e) => ((Result)((FrameworkElement)sender).DataContext).Run();

    // Right-click a file: open its folder with the file selected.
    void ResultMenu(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var result = (Result)((FrameworkElement)sender).DataContext;
        if (result.FilePath == null) return;
        Process.Start("explorer.exe", $"/select,\"{result.FilePath}\"");
        Collapse(null, null);
    }

    // Drag a file result straight into an email, chat or folder.
    void ResultDrag(object sender, MouseEventArgs e)
    {
        var result = (Result)((FrameworkElement)sender).DataContext;
        if (e.LeftButton != MouseButtonState.Pressed || result.FilePath == null) return;
        DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(DataFormats.FileDrop, new[] { result.FilePath }), DragDropEffects.Copy);
    }

    // Loads the app list and wakes the search index in the background, so the first search is already fast.
    async void PrepareSearch()
    {
        await Converters.RunInBackground(Finder.LoadApps);
        await Task.Run(() => Finder.Files("warm-up", 1));
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
}
