using System.Diagnostics;
using System.Runtime.InteropServices;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

internal sealed record MediaItem(string App, bool Playing, bool Current, string Title, string Artist)
{
    public override string ToString() =>
        $"{App}: {(Playing ? "playing" : "paused")}{(Title.Length > 0 ? $"  \"{Title}\"" : "")}{(Artist.Length > 0 ? $" by {Artist}" : "")}";
}

/// <summary>
/// The apps that tell Windows what they play, as on the lock screen: Windows.Media.Control, called by method position, like ScreenReader.
/// </summary>
internal static unsafe partial class Media
{
    private const string ManagerClass = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
    private static readonly Guid ManagerStatics = new("2050c4ee-11a0-57de-aed7-c97c70338245"), AsyncInfo = new("00000036-0000-0000-c000-000000000046");

    // Every WinRT interface starts with six common methods, so its own begin at 6.
    private const int RequestManager = 6;
    private const int CurrentSession = 6, Sessions = 7; // manager
    private const int ItemAt = 6, Size = 7; // list
    private const int AppId = 6, Properties = 7, PlaybackInfo = 9, Play = 10, Pause = 11, Next = 16, Previous = 17; // session
    private const int Title = 6, Artist = 9; // properties
    private const int Controls = 6, Status = 7; // playback info
    private const int CanPlay = 6, CanPause = 7, CanNext = 12, CanPrevious = 13; // controls
    private const int AsyncStatus = 7, Results = 8; // async info, async operation
    private const int StatusPlaying = 4;

    private static readonly Dictionary<string, (int Method, int Allowed)> Actions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["play"] = (Play, CanPlay), ["pause"] = (Pause, CanPause), ["next"] = (Next, CanNext), ["previous"] = (Previous, CanPrevious),
    };

    [LibraryImport("combase")]
    private static partial int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [LibraryImport("combase", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string text, uint length, out nint result);
    [LibraryImport("combase")]
    private static partial int WindowsDeleteString(nint text);
    [LibraryImport("combase")]
    private static partial char* WindowsGetStringRawBuffer(nint text, out uint length);

    public static List<MediaItem> Read() => WithSessions(all => all.ConvertAll(s => s.Item));

    /// <summary>Sends the command to one app and returns what that app reports afterwards.</summary>
    public static (string Note, MediaItem Now) Do(string action, string? app)
    {
        action = action.Trim();
        if (!Actions.TryGetValue(action, out var command)) throw new WinCtlException("The action must be play, pause, next or previous.");
        return WithSessions(all =>
        {
            var (session, before) = Choose(all, app);
            var starts = command.Method == Play;
            if ((starts && before.Playing) || (command.Method == Pause && !before.Playing)) return ("Nothing to change", before);
            if (!Allows(session, command.Allowed)) throw new WinCtlException($"{before.App} does not offer '{action}' at the moment. Nothing was changed.");

            byte accepted = 0;
            Await(session, command.Method, &accepted);
            if (accepted == 0) throw new WinCtlException($"{before.App} did not accept '{action}'.");

            // Apps answer first and act a moment later.
            var skips = command.Method is Next or Previous;
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 3000; Thread.Sleep(50))
            {
                var now = Describe(session, before.Current);
                if (skips ? now.Title != before.Title && now.Title.Length > 0 : now.Playing == starts) return ($"Sent {action}", now);
            }
            return ($"Sent {action}, but {before.App} still reports the same as before", Describe(session, before.Current));
        });
    }

    private static (nint Session, MediaItem Item) Choose(List<(nint Session, MediaItem Item)> all, string? app)
    {
        if (all.Count == 0) throw new WinCtlException("No app reports that it has something to play. Open one and start the music there first.");
        var list = string.Join('\n', all.Select(s => s.Item));
        if (!string.IsNullOrWhiteSpace(app))
        {
            var hits = NameMatcher.Find(all, app, s => s.Item.App);
            return hits.Count == 1 ? hits[0] : throw new WinCtlException($"{(hits.Count == 0 ? $"No app that plays media matches '{app}'" : $"'{app}' matches {hits.Count} apps")}. Nothing was changed.\n{list}");
        }
        var playing = all.FindAll(s => s.Item.Playing);
        if (playing.Count > 1) throw new WinCtlException($"Several apps are playing. Choose one with app. Nothing was changed.\n{list}");
        if (playing.Count == 1) return playing[0];
        var current = all.FindIndex(s => s.Item.Current);
        return all[Math.Max(current, 0)];
    }

    private static T WithSessions<T>(Func<List<(nint Session, MediaItem Item)>, T> action)
    {
        nint factory = 0, manager = 0, list = 0, current = 0;
        var sessions = new List<(nint Session, MediaItem Item)>();
        Check(WindowsCreateString(ManagerClass, (uint)ManagerClass.Length, out var name));
        try
        {
            Check(RoGetActivationFactory(name, ManagerStatics, out factory));
            Await(factory, RequestManager, &manager);
            Check(ScreenReader.Get(manager, Sessions, &list));
            _ = ScreenReader.Get(manager, CurrentSession, &current); // empty when nothing plays
            var currentId = current == 0 ? "" : Text(current, AppId);
            uint count;
            Check(ScreenReader.Get(list, Size, &count));
            for (uint i = 0; i < count; i++)
            {
                nint session = 0;
                if (((delegate* unmanaged<nint, uint, nint*, int>)ScreenReader.Method(list, ItemAt))(list, i, &session) < 0) continue;
                try { sessions.Add((session, Describe(session, Text(session, AppId) == currentId))); }
                catch (WinCtlException) { ScreenReader.Free(session); } // The app closed in the meantime.
            }
            return action(sessions);
        }
        finally
        {
            foreach (var (session, _) in sessions) ScreenReader.Free(session);
            foreach (var pointer in new[] { current, list, manager, factory }) ScreenReader.Free(pointer);
            _ = WindowsDeleteString(name);
        }
    }

    private static MediaItem Describe(nint session, bool current)
    {
        nint info = 0, properties = 0;
        var status = 0;
        string title = "", artist = "";
        Check(ScreenReader.Get(session, PlaybackInfo, &info));
        try { Check(ScreenReader.Get(info, Status, &status)); }
        finally { ScreenReader.Free(info); }
        try
        {
            Await(session, Properties, &properties);
            (title, artist) = (Text(properties, Title), Text(properties, Artist));
        }
        catch (WinCtlException) { } // Some apps give no title.
        finally { ScreenReader.Free(properties); }
        return new(AppName(Text(session, AppId)), status == StatusPlaying, current, title, artist);
    }

    private static bool Allows(nint session, int control)
    {
        nint info = 0, controls = 0;
        byte allowed = 0;
        try
        {
            Check(ScreenReader.Get(session, PlaybackInfo, &info));
            Check(ScreenReader.Get(info, Controls, &controls));
            Check(ScreenReader.Get(controls, control, &allowed));
            return allowed != 0;
        }
        finally { ScreenReader.Free(controls); ScreenReader.Free(info); }
    }

    /// <summary>Turns the id that Windows keeps, such as SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify or chrome.exe, into a name.</summary>
    internal static string AppName(string id)
    {
        var bang = id.IndexOf('!');
        if (bang > 0) id = id[(bang + 1)..] is var app && !app.Equals("App", StringComparison.OrdinalIgnoreCase) ? app : id[..bang].Split('_')[0];
        id = id[(id.LastIndexOf('\\') + 1)..];
        return id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? id[..^4] : id;
    }

    /// <summary>Starts a WinRT operation, waits for it and stores its result.</summary>
    private static void Await(nint target, int method, void* result)
    {
        nint operation = 0, info = 0;
        try
        {
            Check(ScreenReader.Get(target, method, &operation));
            Check(Marshal.QueryInterface(operation, AsyncInfo, out info));
            var status = 0;
            for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(5))
            {
                Check(ScreenReader.Get(info, AsyncStatus, &status));
                if (status != 0) break;
                if (clock.ElapsedMilliseconds > 3000) throw new WinCtlException("The media app did not answer in time.");
            }
            if (status != 1) throw new WinCtlException("The media app reported an error.");
            Check(ScreenReader.Get(operation, Results, result));
        }
        finally { ScreenReader.Free(info); ScreenReader.Free(operation); }
    }

    private static string Text(nint target, int property)
    {
        nint text = 0;
        Check(ScreenReader.Get(target, property, &text));
        try
        {
            var characters = WindowsGetStringRawBuffer(text, out var length);
            return string.Join(' ', new string(characters, 0, (int)length).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }
        finally { _ = WindowsDeleteString(text); }
    }

    private static void Check(int result)
    {
        if (result < 0) throw new WinCtlException($"The Windows media controls reported an error (0x{result:X8}).");
    }
}
