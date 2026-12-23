using System.Collections.Concurrent;
using WinCtl.Mcp.Core;
using WinCtl.Mcp.Native;

namespace WinCtl.Mcp.Tools;

/// <summary>"winctl-lite record name", for people. Recording is not an MCP tool, so an AI client cannot start it that way.</summary>
internal static class RecordCommand
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(15);

    public static int Run(string[] args)
    {
        try
        {
            if (args.Length != 2) throw new WinCtlException("Usage: winctl-lite record <name>");
            var path = ScriptFolder.PathOf(args[1]);
            if (File.Exists(path)) throw new WinCtlException($"{path} already exists. Choose another name, or delete that file first.");
            if (Console.IsInputRedirected || Console.IsOutputRedirected) throw new WinCtlException("Recording needs a person at a terminal window.");

            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.Title = $"winctl-lite record {args[1].Trim()}";
            Console.WriteLine($"""
                This records what you click, type and press in other windows, until you press {InputHook.StopShortcut}.

                - Password boxes are skipped, but some apps do not mark theirs. Do not type secrets while recording.
                - Text you type is saved in a plain text file on this PC.
                - What you do in this terminal window is not recorded.

                Press Enter to start, or Ctrl+C to cancel.
                """);
            Console.ReadLine();

            using var recorder = new Recorder(Win32.GetAncestor(Win32.GetForegroundWindow(), 3));
            using var queue = new BlockingCollection<InputEvent>();
            bool stopped;
            using (InputHook.Start(queue))
            {
                Console.WriteLine($"RECORDING. Do your task now, then press {InputHook.StopShortcut}. It stops by itself after {Limit.TotalMinutes:0} minutes.");
                stopped = recorder.Run(queue, Limit);
            }
            Console.WriteLine(stopped ? "Stopped.\n" : "Stopped: the time is over.\n");
            if (recorder.Actions == 0)
            {
                Console.WriteLine("Nothing was recorded, so nothing was saved.");
                return 1;
            }

            var script = $"# winctl-lite script, recorded {DateTime.Now:yyyy-MM-dd HH:mm}\n# One action per line. You can edit or delete lines; lines that start with # are notes.\n\n"
                + string.Join('\n', recorder.Steps) + "\n";
            Directory.CreateDirectory(ScriptFolder.Location);
            using (var file = new StreamWriter(new FileStream(path, FileMode.CreateNew))) file.Write(script);
            Console.WriteLine($"{script}\nSaved to {path}\nRead it now, and remove anything private. Then ask your AI: replay the winctl script \"{args[1].Trim()}\".");
            return 0;
        }
        catch (Exception e) when (e is WinCtlException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}
