using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Ibob;

// Tasks (to-do with due-date countdowns and reminders), shown on the Plan tab. Notes live in MainWindow.Notes.cs.
public partial class MainWindow
{
    static readonly string TasksFile = Path.Combine(App.DataFolder, "tasks.json");
    static readonly TimeSpan HeadsUp = TimeSpan.FromHours(1);

    List<TaskItem> tasks = new();
    readonly HashSet<string> taskReminders = new();

    void LoadTasksAndNotes()
    {
        try { tasks = JsonSerializer.Deserialize<List<TaskItem>>(File.ReadAllText(TasksFile)) ?? new(); }
        catch { tasks = new(); }   // no file yet
        ShowTasks();

        LoadNotes();
    }

    // ---------- Tasks ----------

    void SaveTasks()
    {
        Directory.CreateDirectory(App.DataFolder);
        File.WriteAllText(TasksFile, JsonSerializer.Serialize(tasks));
    }

    // Open tasks first (soonest due first, undated after), finished ones at the bottom.
    void ShowTasks()
    {
        TaskList.ItemsSource = tasks
            .OrderBy(t => t.Done)
            .ThenBy(t => t.Due ?? DateTime.MaxValue)
            .ThenBy(t => t.Created)
            .ToList();
        NoTasks.Visibility = tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Enter adds the task; a date at the end ("fri 5pm") becomes its due time.
    void NewTaskKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || NewTask.Text.Trim().Length == 0) return;
        var (text, due) = TaskParser.Parse(NewTask.Text, DateTime.Now);
        tasks.Add(new TaskItem { Text = text, Due = due, Created = DateTime.Now });
        NewTask.Clear();
        SaveTasks();
        ShowTasks();
        e.Handled = true;
    }

    void NewTaskChanged(object sender, TextChangedEventArgs e) =>
        TaskHint.Visibility = NewTask.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    void TaskToggle(object sender, MouseButtonEventArgs e)
    {
        var task = (TaskItem)((FrameworkElement)sender).DataContext;
        task.Done = !task.Done;
        SaveTasks();
        ShowTasks();
    }

    void TaskDelete(object sender, MouseButtonEventArgs e)
    {
        tasks.Remove((TaskItem)((FrameworkElement)sender).DataContext);
        SaveTasks();
        ShowTasks();
    }

    void ClearDoneTasks(object sender, RoutedEventArgs e)
    {
        tasks.RemoveAll(t => t.Done);
        SaveTasks();
        ShowTasks();
    }

    // Runs every second: a heads-up 1 hour before a task is due and again when it's due; refreshes countdowns each minute.
    void CheckTasks()
    {
        var now = DateTime.Now;
        foreach (var task in tasks.Where(t => !t.Done && t.Due != null))
        {
            var left = task.Due.Value - now;
            if (left <= HeadsUp && left > HeadsUp - TimeSpan.FromMinutes(1) && taskReminders.Add("hour" + task.Created))
                Remind($"{task.Text} · due in 1 hour");
            else if (left <= TimeSpan.Zero && left > TimeSpan.FromMinutes(-1) && taskReminders.Add("due" + task.Created))
                Remind($"{task.Text} · due now");
        }
        if (isOpen && page == PlanIndex && now.Second == 0) ShowTasks();
    }

    void Remind(string text)
    {
        Chime();
        ShowAlert(null, text, PlanIndex);
    }

}
