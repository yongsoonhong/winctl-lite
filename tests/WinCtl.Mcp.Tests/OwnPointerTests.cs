using System.Collections.Concurrent;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using WinCtl.Mcp.Native;

namespace WinCtl.Mcp.Tests;

/// <summary>Clicks, text and scrolling without the mouse. The window stays behind another one the whole time.</summary>
[Trait("Category", "Desktop")]
[Collection("One desktop")]
public sealed class OwnPointerTests(Server server) : IClassFixture<Server>
{
    [DllImport("user32")] private static extern nint GetForegroundWindow();

    private static T Open<T>(Func<T> create) where T : Form
    {
        var ready = new TaskCompletionSource<T>();
        var thread = new Thread(() =>
        {
            var form = create();
            form.Shown += (_, _) => ready.SetResult(form);
            Application.Run(form);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.Result;
    }

    /// <summary>A form with one of everything, fully covered by a second window.</summary>
    private sealed class Scene : IDisposable
    {
        public readonly ConcurrentQueue<string> Seen = [];
        public readonly Form Form, Cover;
        public readonly TextBox Name = new() { AccessibleName = "Name", Left = 10, Top = 10, Width = 150 };
        public readonly TextBox Notes = new() { AccessibleName = "Notes", Left = 10, Top = 40, Width = 150, Height = 60, Multiline = true };
        public readonly TextBox Secret = new() { AccessibleName = "Password", Left = 10, Top = 110, Width = 150, UseSystemPasswordChar = true };
        public readonly TextBox Fixed = new() { AccessibleName = "Fixed", Left = 10, Top = 140, Width = 150, ReadOnly = true, Text = "as is" };
        public readonly CheckBox Wrap = new() { Text = "Gift wrap", Left = 200, Top = 50, AutoSize = true };
        public readonly RadioButton Fast = new() { Text = "Fast", Left = 200, Top = 80, AutoSize = true };
        public readonly Button Save = new() { Text = "Save", Left = 200, Top = 10 };
        public readonly Button Ask = new() { Text = "Ask", Left = 290, Top = 10 };
        public readonly ListBox List = new() { AccessibleName = "Lines", Left = 200, Top = 110, Width = 150, Height = 90 };
        public readonly Point Mouse = Cursor.Position;
        public readonly nint Front;

        public Scene(string title = "winctl own pointer")
        {
            Form = Open(() =>
            {
                var form = new Form { Text = $"{title} {Guid.NewGuid():N}", Size = new(420, 280), StartPosition = FormStartPosition.Manual, Location = new(100, 100) };
                List.Items.AddRange([.. Enumerable.Range(1, 60).Select(i => $"Line {i}")]);
                Save.Click += (_, _) => Seen.Enqueue("save");
                    Ask.Click += (_, _) => { Seen.Enqueue("ask"); MessageBox.Show(form, "Sure?", "Question"); Seen.Enqueue("answered"); };
                form.Controls.AddRange([Name, Notes, Secret, Fixed, Wrap, Fast, Save, Ask, List]);
                return form;
            });
            Cover = Open(() => new Form { Text = $"cover {Guid.NewGuid():N}", Size = new(600, 450), StartPosition = FormStartPosition.Manual, Location = new(50, 50) });
            Front = GetForegroundWindow();
        }

        public T Get<T>(Func<T> read) => Form.Invoke(read);

        public void AssertLeftAlone()
        {
            Assert.Equal(Mouse, Cursor.Position);
            Assert.Equal(Front, GetForegroundWindow());
        }

        public void Dispose()
        {
            Cover.Invoke(Cover.Close);
            Form.Invoke(Form.Close);
        }
    }

    private async Task<string> Call(bool error, string tool, params (string, object)[] arguments)
    {
        var result = await server.Call(tool, arguments);
        Assert.True(error == result.Error, result.Text);
        return result.Text;
    }

    [Fact]
    public async Task Clicks_in_a_covered_window()
    {
        using var scene = new Scene();
        var window = ("window", (object)scene.Form.Text);
        Assert.Contains("without the mouse", await Call(false, "click", ("name", "Save"), window));
        await Task.Delay(200);
        Assert.Equal(["save"], scene.Seen);

        await Call(false, "click", ("name", "Gift wrap"), window);
        await Call(false, "click", ("name", "Fast"), window);
        await Task.Delay(200);
        Assert.Equal((true, true), scene.Get(() => (scene.Wrap.Checked, scene.Fast.Checked)));
        Assert.Contains("Selected", await Call(false, "click", ("name", "Line 2"), window));
        Assert.Equal("Line 2", scene.Get(() => scene.List.SelectedItem));

        var place = System.Text.RegularExpressions.Regex.Match(await Call(false, "click", window), "\"Save\" at (\\d+),(\\d+)");
        await Call(false, "click", ("x", int.Parse(place.Groups[1].Value)), ("y", int.Parse(place.Groups[2].Value)), window);
        await Task.Delay(200);
        Assert.Equal(["save", "save"], scene.Seen);

        Assert.Contains("fill_text", await Call(true, "click", ("name", "Name"), window));
        Assert.Contains("not interrupted", await Call(true, "click", ("name", "Save"), ("button", "right"), window));
        Assert.Contains("labelled 'Nope'", await Call(true, "click", ("name", "Nope"), window));
        scene.AssertLeftAlone();
    }

    [Fact]
    public async Task A_button_that_opens_a_dialog_is_pressed_once()
    {
        using var scene = new Scene();
        var window = ("window", (object)scene.Form.Text);
        await Call(false, "click", ("name", "Ask"), window);
        await Task.Delay(300);
        Assert.Equal(["ask"], scene.Seen);
        // The window behind the dialog takes no clicks now.
        await Call(true, "click", ("name", "Save"), window);
        await Call(false, "click", ("name", "OK"), window);
        await Task.Delay(300);
        Assert.Equal(["ask", "answered"], scene.Seen);
        Assert.Equal(scene.Mouse, Cursor.Position);
    }

    [Fact]
    public async Task Fills_boxes_in_a_covered_window()
    {
        using var scene = new Scene();
        var window = ("window", (object)scene.Form.Text);
        await Call(false, "fill_text", ("text", "Ana 你好 👋"), ("name", "Name"), window);
        Assert.Equal("Ana 你好 👋", scene.Get(() => scene.Name.Text));
        await Call(false, "fill_text", ("text", "one\ntwo"), ("name", "Notes"), window);
        await Call(false, "fill_text", ("text", "\nthree"), ("name", "Notes"), ("append", true), window);
        Assert.Equal("one\r\ntwo\r\nthree", scene.Get(() => scene.Notes.Text));
        Assert.Contains("Replaced the 15", await Call(false, "fill_text", ("text", ""), ("name", "Notes"), window));
        Assert.Equal("", scene.Get(() => scene.Notes.Text));

        Assert.Contains("password box", await Call(true, "fill_text", ("text", "x"), ("name", "Password"), window));
        Assert.Contains("directly", await Call(true, "fill_text", ("text", "x"), ("name", "Fixed"), window));
        Assert.Contains("which one", await Call(true, "fill_text", ("text", "x"), window));
        Assert.Equal("as is", scene.Get(() => scene.Fixed.Text));
        scene.AssertLeftAlone();
    }

    [Fact]
    public async Task Scrolls_a_covered_list()
    {
        using var scene = new Scene();
        var window = ("window", (object)scene.Form.Text);
        Assert.Contains("already at its end", await Call(false, "scroll", ("direction", "up"), ("name", "Line 2"), window));
        Assert.Contains("without the mouse", await Call(false, "scroll", ("direction", "down"), ("steps", 3), ("name", "Line 2"), window));
        Assert.InRange(scene.Get(() => scene.List.TopIndex), 5, 12);
        scene.AssertLeftAlone();
    }

    [Fact]
    public async Task Never_sends_in_a_chat_app()
    {
        using var scene = new Scene(); // First, because creating controls after an await would tie the rest of the test to this thread.
        // Only a process name makes a chat app here, so this server is told that the test is one.
        await using var client = await ModelContextProtocol.Client.McpClient.CreateAsync(new ModelContextProtocol.Client.StdioClientTransport(new()
        { Name = "chat", Command = Server.Exe, EnvironmentVariables = new Dictionary<string, string?> { ["WINCTL_CHAT_APPS"] = System.Diagnostics.Process.GetCurrentProcess().ProcessName } }));
        scene.Form.Invoke(() => { scene.Save.Text = "Send"; scene.Notes.AccessibleName = "Message"; scene.Name.AccessibleName = "Search"; });
        async Task<string> Try(string tool, params (string Name, object? Value)[] arguments)
        {
            var result = await client.CallToolAsync(tool, arguments.Append(("window", scene.Form.Text)).ToDictionary(a => a.Item1, a => a.Item2));
            return string.Join('\n', result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(t => t.Text));
        }
        Assert.Contains("Use write_message", await Try("click", ("name", "Send")));
        Assert.Contains("Use write_message", await Try("fill_text", ("name", "Message"), ("text", "hi")));
        Assert.Contains("Wrote 3", await Try("fill_text", ("name", "Search"), ("text", "Dan")));
        await Task.Delay(200);
        Assert.Empty(scene.Seen);
        Assert.Equal("", scene.Get(() => scene.Notes.Text));
    }

    [Fact]
    public unsafe void Draws_its_pointer()
    {
        const int side = 90;
        using var picture = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
        var data = picture.LockBits(new(0, 0, side, side), ImageLockMode.WriteOnly, picture.PixelFormat);
        GhostPointer.Draw((uint*)data.Scan0, side, 1.4, 0.5);
        picture.UnlockBits(data);
        Assert.Equal(0, picture.GetPixel(0, 0).A);
        var inside = picture.GetPixel(side / 2 + 10, side / 2 + 10);
        Assert.Equal(255, inside.A);
        Assert.True(inside.B > inside.R + 80, inside.ToString()); // Blue
        if (Environment.GetEnvironmentVariable("WINCTL_DRAWING") is { } file) picture.Save(file);
    }
}
