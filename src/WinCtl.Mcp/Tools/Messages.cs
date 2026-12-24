using System.Diagnostics;
using System.Security.Cryptography;
using WinCtl.Mcp.Core;
using WinCtl.Mcp.Native;

namespace WinCtl.Mcp.Tools;

/// <summary>Writes a message without sending it, and sends exactly that message once the user agrees.</summary>
internal static class Messages
{
    private sealed record Pending(string Code, WindowInfo Window, string? BoxName, string? Content, Stopwatch Age);

    private static readonly TimeSpan Expiry = TimeSpan.FromHours(1);
    private static readonly Shortcut Paste = Shortcut.Parse("Ctrl+V"), Enter = Shortcut.Parse("Enter");
    private static Pending? pending;

    /// <summary>Stops input that could send something in a chat app before the user has seen it.</summary>
    public static void Guard(WindowInfo window)
    {
        if (!ChatApps.IsChat(window.Process, window.Title)) return;
        using var probe = new UiProbe();
        using var box = probe.WithCursor();
        if (box is not null && ChatApps.IsSearch(box.Name)) return;
        throw Refused(window);
    }

    /// <summary>The same for a click on a button that sends.</summary>
    public static void GuardClick(WindowInfo window, int screenX, int screenY, string label)
    {
        if (!ChatApps.IsChat(window.Process, window.Title)) return;
        using var probe = new UiProbe();
        // A click by position has no label, so look what is there. The message box itself can be called "Send a message".
        var there = probe.At(screenX, screenY, 0, 0);
        if (there?.Kind == "text box" || label.StartsWith("text box", StringComparison.Ordinal)) return;
        if (ChatApps.IsSend(label) || ChatApps.IsSend(there?.Name ?? "")) throw Refused(window);
    }

    internal static WinCtlException Refused(WindowInfo window) => new(
        $"{window.Process} \"{window.Title}\" is a chat or mail app, where this could send something that the user has not seen. Nothing was done. "
        + "Use write_message, show the user the screenshot, and use send_message once they agree. Typing in a search box is allowed.");

    public static (string Text, byte[] Picture) Write(string text, WindowInfo window, string? boxName, Draft draft)
    {
        pending = null; // Only the latest message can be sent.
        draft.Step("look at the box with the cursor");
        var (box, before) = Look();
        if (box.Secret) throw new WinCtlException("The cursor is in a password box. Nothing was pasted.");
        if (box.TakesNoText) throw new WinCtlException($"The cursor is not in a text box{(box.Name.Length > 0 ? $" but on '{box.Name}'" : "")}. Nothing was pasted. Give the label of the message box as box.");

        // After an attempt that gave up too early, the text may be there already.
        var repeated = before is not null && ChatApps.Essence(before) == ChatApps.Essence(text);
        var (after, arrived, clipboardLost) = repeated ? (before, true, false) : PasteInto(text, window, before, draft);

        draft.Step("check that the window is in front");
        if (!Windows.IsForeground(window)) throw new WinCtlException($"\"{window.Title}\" is no longer in front, so there is no screenshot. The text may be in its box. It was not sent.");
        draft.Step("take the screenshot");
        var picture = Screenshot.Take(window);
        draft.Step("finish");
        pending = new(Convert.ToHexString(RandomNumberGenerator.GetBytes(3)), window, boxName, after, Stopwatch.StartNew());

        var notes = new List<string>();
        if (after is null) notes.Add("This app does not publish what is in the box, so only the screenshot shows whether the text is there.");
        else if (!arrived) notes.Add("The box does not show the text as it was given. The app may have changed it, turned it into an attachment, or not taken it. Look at the screenshot.");
        if (!repeated && !string.IsNullOrWhiteSpace(before)) notes.Add("There may already have been text in the box; it would be sent too.");
        if (clipboardLost) notes.Add("The clipboard held something other than text, such as a picture. It is gone.");
        return ((repeated ? "This text was already in the box, so it was not pasted again: " : "Pasted ") + $"{text.Length} characters in {window.Process} \"{window.Title}\". NOT SENT.\n"
            + string.Concat(notes.Select(n => n + "\n"))
            + $"Now show the user the screenshot ({Screenshot.Location}) and ask whether to send it. Stop and wait for their answer. "
            + $"Only after they say yes, call send_message with code {pending.Code}.", picture);
    }

    private static (string? After, bool Arrived, bool ClipboardLost) PasteInto(string text, WindowInfo window, string? before, Draft draft)
    {
        text = text.ReplaceLineEndings("\r\n");
        draft.Step("ask the program that owns the clipboard");
        Clipboard.RequireOwnerAnswers();
        draft.Step("read the clipboard");
        var old = Clipboard.Read();
        string? after = null;
        var arrived = false;
        draft.Step("put the text on the clipboard");
        uint untouched = Win32.GetClipboardSequenceNumber(), ours = untouched;
        try
        {
            try { Clipboard.Write(text); }
            finally { ours = Win32.GetClipboardSequenceNumber(); }
            draft.Step("paste");
            if (!Windows.IsForeground(window)) throw new WinCtlException($"\"{window.Title}\" is no longer in front. Nothing was pasted.");
            draft.ClaimPaste();
            Keyboard.Press(Paste);
            draft.Step("wait for the text in the box");
            // The app fetches the text a moment later, so the clipboard has to keep it until then.
            var clock = Stopwatch.StartNew();
            do
            {
                Thread.Sleep(100);
                after = Look().Content;
                arrived = after is not null && ChatApps.Essence(after).Contains(ChatApps.Essence(text), StringComparison.Ordinal) && after != before;
            } while (clock.ElapsedMilliseconds < (arrived ? 500 : 2000));
        }
        finally
        {
            draft.Mark("restore the clipboard");
            // Not if the user has copied something else in the meantime.
            if (ours != untouched && (Win32.GetClipboardSequenceNumber() == ours || Clipboard.Read().Text == text)) Clipboard.Write(old.Text);
        }
        return (after, arrived, old.Other);
    }

    public static string Send(string code, string? button, Func<WindowInfo, string, (int X, int Y, string Label)> locate)
    {
        if (pending is not { } message || !message.Code.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase) || message.Age.Elapsed > Expiry)
            throw new WinCtlException("No message is waiting with this code: it was sent already, replaced by a newer one, or is older than an hour. Nothing was sent. Use write_message again, after checking whether the text is still in the box.");
        if (button is not null && !ChatApps.IsSend(button)) throw new WinCtlException($"'{button}' does not look like a button that sends. Nothing was sent.");

        var window = Windows.List().Find(w => w.Handle == message.Window.Handle) ?? throw new WinCtlException("The window of this message has been closed. Nothing was sent.");
        // Chat apps show the open conversation in the title. In another one, the message would go to the wrong person.
        if (ChatApps.SteadyTitle(window.Title) != ChatApps.SteadyTitle(message.Window.Title))
            throw new WinCtlException($"The window was \"{message.Window.Title}\" and is now \"{window.Title}\", so another chat may be open. Nothing was sent.");
        Windows.RequireReach(window);
        Windows.Activate(window);

        if (message.BoxName is not null && (message.Content is null || !IsUnchanged(message)))
        {
            var (x, y, _) = locate(window, message.BoxName);
            Mouse.Click(x, y, right: false, times: 1);
            Thread.Sleep(150);
        }
        if (!IsUnchanged(message))
            throw new WinCtlException("The box with the cursor does not hold the message that the user saw. It was changed, or the cursor is somewhere else. Nothing was sent.");

        if (button is null)
        {
            if (!Windows.IsForeground(window)) throw new WinCtlException($"\"{window.Title}\" is no longer in front. Nothing was sent.");
            pending = null; // From here on it may be sent, so never a second time.
            Keyboard.Press(Enter);
        }
        else
        {
            var (x, y, _) = locate(window, button);
            pending = null;
            Mouse.Click(x, y, right: false, times: 1);
        }

        Thread.Sleep(700);
        try { File.Delete(Screenshot.Location); }
        catch (IOException) { } // Someone is still looking at it; the next one replaces it.
        var how = button is null ? "Pressed Enter" : $"Clicked '{button}'";
        return message.Content is null ? $"{how} in {window.Process} \"{window.Title}\". The app does not publish its box, so check in the window whether the message was sent."
            : IsUnchanged(message) ? $"{how}, but the text is still in the box, so it was probably NOT sent. Tell the user. In some apps Enter only starts a new line; then use write_message again, and send_message with the label of the send button."
            : $"{how} in {window.Process} \"{window.Title}\", and the text has left the box.";
    }

    private static bool IsUnchanged(Pending message) =>
        message.Content is null || (Look().Content is { } now && ChatApps.Essence(now) == ChatApps.Essence(message.Content));

    private static ((string Name, bool Secret, bool TakesNoText) Box, string? Content) Look()
    {
        using var probe = new UiProbe();
        using var box = probe.WithCursor();
        return box is null ? (("", false, false), null) : ((box.Name, box.Secret, box.TakesNoText), box.Content());
    }
}
