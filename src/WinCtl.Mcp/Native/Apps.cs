using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>The installed apps as they were at one moment, to name the app behind a window.</summary>
internal sealed class InstalledApps(IReadOnlyList<AppInfo> apps)
{
    /// <summary>A name or path that Apps.Open turns back into this window's app. Null if there is none.</summary>
    public string? NameOf(WindowInfo window)
    {
        var (path, id) = Windows.Program(window.Handle);
        var catalog = new AppCatalog(apps);
        var file = Path.GetFileNameWithoutExtension(path);
        AppInfo?[] candidates =
        [
            id.Length > 0 ? apps.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) : null,
            // Store apps share one host process; their window carries the app's name.
            window.Process == "ApplicationFrameHost" ? apps.FirstOrDefault(a => a.Name.Equals(window.Title, StringComparison.OrdinalIgnoreCase)) : null,
            file.Length > 0 && apps.Count(a => a.Executable.Equals(file, StringComparison.OrdinalIgnoreCase)) == 1 ? apps.First(a => a.Executable.Equals(file, StringComparison.OrdinalIgnoreCase)) : null,
        ];
        if (Array.Find(candidates, c => c is not null && catalog.FindExact(c.Name).Count == 1) is { } app) return app.Name;
        return id.Length == 0 && window.Process != "ApplicationFrameHost" && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? path : null;
    }
}

internal static class Apps
{
    public static InstalledApps Catalog() => OnStaThread(() => new InstalledApps(Installed()));

    private static readonly Guid AppsFolder = new("1e87508d-89c2-42f0-8a7e-645a0f50ca58");
    private static readonly Guid EnumItems = new("94f60519-2850-4924-aa5a-d15e84868039");

    /// <summary>Launches an app and returns its display name.</summary>
    public static string Open(string name) => OnStaThread(() =>
    {
        name = name.Trim().Trim('"');
        if (name.Length == 0) throw new WinCtlException("The app name is empty.");

        if (name.Contains('\\') || name.Contains('/'))
        {
            Launch(CheckPath(name));
            return Path.GetFileName(name);
        }

        var catalog = new AppCatalog(Installed());
        var hits = catalog.FindExact(name);
        if (hits.Count == 0 && AppPath(name) is { } path)
        {
            Launch(path);
            return Path.GetFileName(path);
        }

        if (hits.Count == 0) hits = catalog.Find(name);
        if (hits.Count == 0) throw new WinCtlException(NotFound(name, catalog.Suggest(name)));
        if (hits.Count > 1)
            throw new WinCtlException($"'{name}' matches {hits.Count} apps. Call again with the full name:\n" + string.Join('\n', hits.Take(20).Select(a => a.Name)));

        Launch(@"shell:AppsFolder\" + hits[0].Id);
        return hits[0].Name;
    });

    private static string NotFound(string name, IReadOnlyList<string> similar) =>
        $"No installed app matches '{name}'. This PC shows app names in {DisplayLanguage}, so try that name, or the full path of an .exe file."
        + (similar.Count == 0 ? "" : "\nSimilar names: " + string.Join(" | ", similar));

    /// <summary>The language of Windows itself, such as en-US: the one app names are listed in.</summary>
    public static unsafe string DisplayLanguage
    {
        get
        {
            var buffer = stackalloc char[85];
            var length = Win32.LCIDToLocaleName(Win32.GetUserDefaultUILanguage(), buffer, 85, 0);
            return length > 1 ? new string(buffer, 0, length - 1) : "its display language";
        }
    }

    // Local .exe files only: no scripts, documents, links or network shares.
    private static string CheckPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
            throw new WinCtlException("Use the full path of a local .exe file, such as C:\\Tools\\app.exe.");
        if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new WinCtlException("Only .exe files can be opened by path.");
        if (!File.Exists(path))
            throw new WinCtlException($"There is no file at {path}.");
        return Path.GetFullPath(path);
    }

    private static string? AppPath(string name)
    {
        var key = @"Software\Microsoft\Windows\CurrentVersion\App Paths\"
            + (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : name + ".exe");
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var entry = root.OpenSubKey(key);
            if (entry?.GetValue(null) is string value)
            {
                var path = Environment.ExpandEnvironmentVariables(value).Trim('"');
                if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path)) return path;
            }
        }
        return null;
    }

    private static void Launch(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception e) { throw new WinCtlException($"Windows could not open it: {e.Message}"); }
    }

    /// <summary>Everything in the Start menu's app list, store apps included.</summary>
    private static List<AppInfo> Installed()
    {
        Marshal.ThrowExceptionForHR(Win32.SHGetKnownFolderItem(AppsFolder, 0, 0, typeof(IShellItem).GUID, out var folder));
        folder.BindToHandler(0, EnumItems, typeof(IEnumShellItems).GUID, out var items);
        var apps = new List<AppInfo>();
        while (items.Next(1, out var item, out var fetched) == 0 && fetched == 1 && item is not null)
        {
            var name = DisplayName(item, 0);
            var id = DisplayName(item, 0x80018001 /* SIGDN_PARENTRELATIVEPARSING */);
            if (name.Length > 0 && id.Length > 0) apps.Add(new(name, id));
        }
        return apps;
    }

    private static string DisplayName(IShellItem item, uint kind)
    {
        if (item.GetDisplayName(kind, out var pointer) != 0) return "";
        try { return Marshal.PtrToStringUni(pointer) ?? ""; }
        finally { Marshal.FreeCoTaskMem(pointer); }
    }

    // Shell APIs expect a single-threaded apartment; MCP calls arrive on pool threads.
    private static T OnStaThread<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = work(); }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
        return result;
    }
}
