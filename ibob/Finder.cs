using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Linq;

namespace Ibob;

// One file or app found by search.
public record Found(string Name, string Path, string Folder, bool IsApp);

// Fast search. Files come straight from the Windows Search index (the database Explorer's search box uses; Explorer
// is slow mostly because of its own window, the index itself answers in milliseconds). Apps come from the same list
// the Start menu shows, read once and kept in memory.
static class Finder
{
    const string Index = "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';";
    static List<Found> apps;

    // Every installed app (desktop and Store apps), from the Start menu's "All apps" folder. Needs an STA thread.
    public static List<Found> LoadApps()
    {
        var list = new List<Found>();
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
                list.Add(new Found((string)item.Name, (string)item.Path, "App", true));
        }
        catch { }
        return apps = list;
    }

    // Apps whose name starts with the words typed rank first, then apps that merely contain them.
    public static List<Found> Apps(string text, int count)
    {
        if (apps == null || text.Length == 0) return new();
        return apps.Where(a => a.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
                   .OrderByDescending(a => a.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
                   .ThenBy(a => a.Name.Length)
                   .Take(count).ToList();
    }

    // Files and folders whose name contains the text, most recently changed first.
    public static List<Found> Files(string text, int count)
    {
        var list = new List<Found>();
        if (text.Trim().Length < 2) return list;
        string pattern = text.Trim().Replace("'", "''").Replace("%", "[%]").Replace("_", "[_]");
        string query = $"SELECT TOP {count} System.ItemPathDisplay, System.ItemNameDisplay, System.ItemFolderPathDisplay FROM SystemIndex " +
                       $"WHERE SCOPE='file:' AND System.FileName LIKE '%{pattern}%' ORDER BY System.DateModified DESC";
        try
        {
            using var connection = new OleDbConnection(Index);
            connection.Open();
            using var reader = new OleDbCommand(query, connection).ExecuteReader();
            while (reader.Read())
                list.Add(new Found(reader.GetString(1), reader.GetString(0), reader.IsDBNull(2) ? "" : reader.GetString(2), false));
        }
        catch { }   // the Windows Search service is off: no file results, apps still work
        return list;
    }
}
