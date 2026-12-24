using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.RegularExpressions;
using ModelContextProtocol.Protocol;

namespace WinCtl.Mcp.Tests;

/// <summary>A server that takes the windows of this test for a chat app.</summary>
public sealed class ChatServer : IAsyncLifetime
{
    public Server Server { get; } = new();

    public async Task InitializeAsync()
    {
        const string setting = "WINCTL_CHAT_APPS";
        var before = Environment.GetEnvironmentVariable(setting);
        Environment.SetEnvironmentVariable(setting, System.Diagnostics.Process.GetCurrentProcess().ProcessName);
        try { await Server.InitializeAsync(); }
        finally { Environment.SetEnvironmentVariable(setting, before); }
    }

    public Task DisposeAsync() => Server.DisposeAsync();
}

/// <summary>Messages in a chat window that this test owns: written, shown, and sent only when asked. Needs an unlocked desktop.</summary>
[Trait("Category", "Desktop")]
[Collection("One desktop")]
public sealed class MessageTests(ChatServer chat) : IClassFixture<ChatServer>
{
    private const string Message = "Hello, 你好 👋\n\nsecond line\nbye";
    private readonly Server server = chat.Server;

    private sealed class ChatWindow : Form
    {
        public readonly ConcurrentQueue<string> Sent = [];
        private readonly TextBox message = new() { AccessibleName = "Type a message", Multiline = true, AcceptsReturn = true, Left = 10, Top = 50, Width = 300, Height = 100 };
        private readonly TextBox search = new() { AccessibleName = "Search chats", Left = 10, Top = 10, Width = 300 };
        private readonly Button send = new() { Text = "Send", Left = 320, Top = 50, Width = 80 };
        private DataObject? clipboard;

        private ChatWindow()
        {
            Text = $"winctl chat {Guid.NewGuid():N}";
            Size = new(440, 210);
            StartPosition = FormStartPosition.CenterScreen;
            Controls.AddRange([message, search, send]);
            ActiveControl = message;
            send.Click += (_, _) => Send();
            message.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter || e.Shift) return;
                e.SuppressKeyPress = true;
                Send();
            };
        }

        private void Send()
        {
            Sent.Enqueue(message.Text.ReplaceLineEndings("\n"));
            message.Clear();
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Written
        {
            get => Invoke(() => message.Text.ReplaceLineEndings("\n"));
            set => Invoke(() => { message.Text = value.ReplaceLineEndings(); });
        }

        public string Searched => Invoke(() => search.Text);
        public void Focus(bool onSearch) => Invoke(() => { ActiveControl = onSearch ? search : message; });
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string ClipboardText { get => Invoke(Clipboard.GetText); set => Invoke(() => Clipboard.SetText(value)); }

        public static ChatWindow Open()
        {
            var ready = new TaskCompletionSource<ChatWindow>();
            var thread = new Thread(() =>
            {
                var window = new ChatWindow();
                window.Shown += (_, _) => { window.KeepClipboard(); ready.SetResult(window); };
                Application.Run(window);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            return ready.Task.Result;
        }

        // What the user had copied comes back after the test.
        private void KeepClipboard()
        {
            var kept = new DataObject();
            if (Clipboard.ContainsText()) kept.SetText(Clipboard.GetText());
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image) kept.SetImage(image);
            if (Clipboard.ContainsFileDropList()) { var files = new StringCollection(); foreach (var f in Clipboard.GetFileDropList()) files.Add(f); kept.SetFileDropList(files); }
            clipboard = kept.GetFormats().Length > 0 ? kept : null;
        }

        public void End() => Invoke(() =>
        {
            if (clipboard is null) Clipboard.Clear();
            else Clipboard.SetDataObject(clipboard, copy: true);
            Close();
        });
    }

    private async Task InChat(Func<ChatWindow, Task> test)
    {
        var cursor = Cursor.Position;
        var window = ChatWindow.Open();
        try { await test(window); }
        finally
        {
            Cursor.Position = cursor;
            window.End();
        }
    }

    private async Task<string> Ok(string tool, params (string, object)[] arguments)
    {
        var (error, text) = await server.Call(tool, arguments);
        Assert.False(error, text);
        return text;
    }

    private async Task<string> Refused(string tool, params (string, object)[] arguments)
    {
        var (error, text) = await server.Call(tool, arguments);
        Assert.True(error, text);
        return text;
    }

    private async Task<string> Write(ChatWindow window) =>
        Code(await Ok("write_message", ("text", Message), ("window", window.Text), ("box", "Type a message")));

    private static string Code(string text) => Regex.Match(text, "with code ([0-9A-F]{6})").Groups[1].Value is { Length: 6 } code ? code : throw new Exception(text);

    [Fact]
    public Task Writes_a_message_and_shows_it_without_sending() => InChat(async window =>
    {
        window.ClipboardText = "what the user had copied";
        var result = await server.Client.CallToolAsync("write_message", new Dictionary<string, object?> { ["text"] = Message, ["window"] = window.Text });
        var text = result.Content.OfType<TextContentBlock>().Single().Text;
        Assert.False(result.IsError == true, text);
        Assert.Contains("NOT SENT", text);
        Assert.DoesNotContain("does not", text);
        Code(text);

        Assert.Equal(Message, window.Written);
        Assert.Empty(window.Sent);
        Assert.Equal("what the user had copied", window.ClipboardText);

        var picture = result.Content.OfType<ImageContentBlock>().Single();
        Assert.Equal("image/png", picture.MimeType);
        using var image = new Bitmap(new MemoryStream(picture.DecodedData.ToArray()));
        Assert.True(image.Width > 200 && image.Height > 100, $"{image.Width} x {image.Height}");
        var colors = new HashSet<int>();
        for (var x = 0; x < image.Width; x += 3)
            for (var y = 0; y < image.Height; y += 3) colors.Add(image.GetPixel(x, y).ToArgb());
        Assert.True(colors.Count > 5, $"{colors.Count} colors");
    });

    [Fact]
    public Task Sends_exactly_the_message_that_was_shown_and_only_once() => InChat(async window =>
    {
        var code = await Write(window);
        Assert.Contains("No message is waiting", await Refused("send_message", ("code", "XXXXXX"), ("user_said", "yes")));

        window.Written = Message + " and more";
        Assert.Contains("does not hold the message", await Refused("send_message", ("code", code), ("user_said", "yes")));
        Assert.Empty(window.Sent);

        // The cursor has moved to another box meanwhile.
        window.Written = Message;
        window.Focus(onSearch: true);
        // The refused call has just clicked in the message box. A second click right away is a double-click, which does not bring the cursor back.
        await Task.Delay(SystemInformation.DoubleClickTime + 100);
        await Ok("send_message", ("code", code), ("user_said", "yes"));
        Assert.Equal([Message], window.Sent);
        Assert.Equal("", window.Searched);

        window.Written = Message;
        Assert.Contains("No message is waiting", await Refused("send_message", ("code", code), ("user_said", "yes")));
        Assert.Single(window.Sent);
    });

    [Fact]
    public Task Does_not_paste_the_same_message_twice() => InChat(async window =>
    {
        await Write(window);
        Assert.Contains("already in the box", await Ok("write_message", ("text", Message), ("window", window.Text), ("box", "Type a message")));
        Assert.Equal(Message, window.Written);
        await Ok("write_message", ("text", " more"), ("window", window.Text));
        Assert.Contains("more", window.Written);
        Assert.Empty(window.Sent);
    });

    [Fact]
    public Task Gives_up_soon_when_the_owner_of_the_clipboard_hangs() => InChat(async window =>
    {
        // A second window owns the clipboard and is busy, like a hanging app.
        var owner = ChatWindow.Open();
        try
        {
            owner.ClipboardText = "copied by a busy app";
            owner.BeginInvoke(() => Thread.Sleep(6000));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.Contains("does not respond", await Refused("write_message", ("text", Message), ("window", window.Text), ("box", "Type a message")));
            Assert.InRange(clock.ElapsedMilliseconds, 0, 5000);
            Assert.Equal("", window.Written);
            Assert.Equal("copied by a busy app", owner.ClipboardText); // Waits until it responds again.
            Assert.Equal("", window.Written);
        }
        finally { owner.End(); }
    });

    [Fact]
    public Task Sends_with_the_send_button() => InChat(async window =>
    {
        var code = await Write(window);
        Assert.Contains("does not look like", await Refused("send_message", ("code", code), ("user_said", "yes"), ("button", "Search chats")));
        Assert.Empty(window.Sent);
        await Ok("send_message", ("code", code), ("user_said", "yes"), ("button", "Send"));
        Assert.Equal([Message], window.Sent);
    });

    [Fact]
    public Task Refuses_every_other_way_to_send() => InChat(async window =>
    {
        window.Written = "draft";
        var position = Regex.Match(await Ok("click", ("window", window.Text)), "button \"Send\" at (\\d+),(\\d+)");
        Assert.True(position.Success);
        (string Tool, (string, object)[] Arguments)[] ways =
        [
            ("type_text", [("text", "hi")]),
            ("type_text", [("text", "hi"), ("enter", true)]),
            ("press_shortcut", [("keys", "Enter")]),
            ("press_shortcut", [("keys", "Ctrl+Enter")]),
            ("click", [("name", "Send")]),
            ("click", [("name", "Send"), ("real_mouse", true)]),
            ("fill_text", [("text", "hi"), ("name", "Type a message")]),
            ("click", [("x", int.Parse(position.Groups[1].Value)), ("y", int.Parse(position.Groups[2].Value))]),
        ];
        foreach (var (tool, arguments) in ways)
            Assert.Contains("chat or mail app", await Refused(tool, [("window", window.Text), .. arguments]));
        await Task.Delay(200);
        Assert.Empty(window.Sent);
        Assert.Equal("draft", window.Written);

        window.Focus(onSearch: true);
        await Ok("type_text", ("text", "Ana"), ("window", window.Text));
        for (var i = 0; i < 50 && window.Searched != "Ana"; i++) await Task.Delay(20);
        Assert.Equal("Ana", window.Searched);
    });
}
