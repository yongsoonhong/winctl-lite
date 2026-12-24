using System.Diagnostics;
using WinCtl.Mcp.Core;
using WinCtl.Mcp.Native;

namespace WinCtl.Mcp.Tools;

/// <summary>
/// One attempt to write a message, with a time limit. Windows and other apps can keep a call waiting for as long as they like, so
/// the work runs on a thread of its own. When time is up, that thread may still be stuck, but it starts no further step and never pastes.
/// </summary>
internal sealed class Draft
{
    private const int Open = 0, Pasted = 1, Closed = 2;
    private static Draft? stuck;

    private readonly Stopwatch total = Stopwatch.StartNew();
    private readonly List<string> done = [];
    private string stage = "start";
    private long stageStart = Stopwatch.GetTimestamp();
    private volatile bool expired, finished;
    private int paste = Open;

    public static T Within<T>(TimeSpan limit, CancellationToken cancelled, Func<Draft, T> work)
    {
        if (stuck is { finished: false } earlier)
            throw new WinCtlException($"An earlier write_message is still stuck at this step: {earlier.Stage}. Nothing was pasted now. Check that the open apps respond, or restart this server.");

        var draft = new Draft();
        T result = default!;
        Exception? problem = null;
        var ready = new ManualResetEventSlim(); // Not disposed: a stuck thread may still set it much later.
        new Thread(() =>
        {
            try { result = work(draft); }
            catch (Exception e) { problem = e; }
            draft.finished = true;
            ready.Set();
        }) { IsBackground = true, Name = "write_message" }.Start();

        bool inTime;
        try { inTime = ready.Wait(limit, cancelled); }
        catch (OperationCanceledException) { inTime = false; }
        if (inTime)
        {
            Timing.Write($"write_message: {draft.Finished()}, {draft.Stage}");
            return problem switch
            {
                null => result,
                WinCtlException e => throw new WinCtlException(e.Message),
                _ => throw new WinCtlException($"write_message failed at this step: {draft.Stage} ({problem.GetType().Name}, 0x{problem.HResult:X8}). "
                    + (draft.paste == Pasted ? "The text may be in the box. It was not sent." : "Nothing was pasted.")),
            };
        }

        draft.expired = true;
        stuck = draft;
        var pasted = Interlocked.CompareExchange(ref draft.paste, Closed, Open) == Pasted;
        throw new WinCtlException($"write_message gave up after {draft.total.Elapsed.TotalSeconds:F0} seconds, stuck at this step: {draft.Stage}. NOT SENT. "
            + (pasted ? "The text was already pasted, so it may be in the box. Look with read_text before writing it again, or it may be there twice."
                : "Nothing was pasted, and this attempt will not paste any more.")
            + $" Finished before: {draft.Finished()}.");
    }

    /// <summary>Begins the next step, or stops here if time is up.</summary>
    public void Step(string name)
    {
        if (expired) throw new WinCtlException("Too late.");
        Mark(name);
    }

    /// <summary>The same for cleaning up, which also has to happen when time is up.</summary>
    public void Mark(string name)
    {
        lock (done)
        {
            if (stage != "start") done.Add(FormattableString.Invariant($"{stage} {Stopwatch.GetElapsedTime(stageStart).TotalMilliseconds:F0} ms"));
            (stage, stageStart) = (name, Stopwatch.GetTimestamp());
        }
    }

    /// <summary>Has to be called right before pasting. Either this or the time limit wins, never both.</summary>
    public void ClaimPaste()
    {
        if (Interlocked.CompareExchange(ref paste, Pasted, Open) != Open) throw new WinCtlException("Too late.");
    }

    private string Stage { get { lock (done) return stage; } }
    private string Finished() { lock (done) return done.Count == 0 ? "nothing" : string.Join(", ", done); }
}
