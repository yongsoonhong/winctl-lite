using System.Diagnostics;

namespace WinCtl.Mcp.Tests;

/// <summary>Records real input in a window this test owns, then replays it. Needs an unlocked desktop.</summary>
[Trait("Category", "Desktop")]
[Collection("One desktop")] // One keyboard, so never at the same time.
public sealed class RecordTests(Server server) : IClassFixture<Server>
{
    private sealed class OrderForm : Form
    {
        public readonly TextBox Customer = new() { AccessibleName = "Customer", Left = 10, Top = 50, Width = 200 };
        public readonly TextBox Password = new() { AccessibleName = "Key", Left = 10, Top = 80, Width = 200, UseSystemPasswordChar = true };
        public readonly Button Save = new() { Text = "Save", Left = 10, Top = 10 };
        public readonly List<string> Events = [];

        public static OrderForm Open(string title)
        {
            var ready = new TaskCompletionSource<OrderForm>();
            var thread = new Thread(() =>
            {
                var form = new OrderForm { Text = title, Size = new(420, 200), StartPosition = FormStartPosition.CenterScreen, KeyPreview = true };
                form.Controls.AddRange([form.Save, form.Customer, form.Password]);
                form.Save.Click += (_, _) => form.Events.Add($"{form.Customer.Text}|{form.Password.Text}");
                form.KeyDown += (_, e) => { if (e.KeyCode == Keys.F5) form.Events.Add("F5"); };
                form.Shown += (_, _) => ready.SetResult(form);
                Application.Run(form);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            return ready.Task.Result;
        }

        public string[] Take() => Invoke(() => { var all = Events.ToArray(); Events.Clear(); Customer.Text = Password.Text = ""; Save.Focus(); return all; });
    }

    private async Task<string> Do(string tool, params (string, object)[] arguments)
    {
        var (error, text) = await server.Call(tool, arguments);
        Assert.False(error, text);
        await Task.Delay(150);
        return text;
    }

    [Fact]
    public async Task Records_a_task_without_the_password_and_replays_it()
    {
        var name = $"test {Guid.NewGuid():N}"[..13];
        var file = Path.Combine(Server.Scripts, name + ".txt");
        var form = OrderForm.Open($"winctl order {name}");
        var cursor = Cursor.Position;
        Process? recorder = null;
        try
        {
            recorder = Process.Start(new ProcessStartInfo(Server.Exe, $"record \"{name}\"") { UseShellExecute = true })!;
            var terminal = ("window", (object)$"winctl-lite record {name}");
            for (var i = 0; i < 50 && (await server.Call("switch_window", ("query", terminal.Item2))).Error; i++) await Task.Delay(100);
            await Do("press_shortcut", ("keys", "Enter"), terminal);
            await Task.Delay(1500);

            var window = ("window", (object)form.Text);
            await Do("click", ("name", "Customer"), ("real_mouse", true), window);
            await Do("type_text", ("text", "小明 \"A\" 👋"), window);
            await Do("press_shortcut", ("keys", "Tab"), window);
            await Do("type_text", ("text", "hunter2"), window);
            await Do("press_shortcut", ("keys", "F5"), window);
            await Do("click", ("name", "Save"), ("real_mouse", true), window);
            await Do("press_shortcut", ("keys", "Ctrl+Shift+F12"), window);
            for (var i = 0; i < 50 && !File.Exists(file); i++) await Task.Delay(100);
            Assert.True(File.Exists(file), "The recorder saved nothing.");
            await Task.Delay(200);
            Assert.Equal(["F5", "小明 \"A\" 👋|hunter2"], form.Take());

            var script = await Do("read_script", ("name", name));
            Assert.DoesNotContain("hunter2", script);
            var lines = script.Split('\n').Where(l => l.Length > 0 && l[0] != '#').Skip(1).ToArray();
            Assert.Equal($"window \"{form.Text}\" ({Process.GetCurrentProcess().ProcessName})", lines[0]);
            Assert.StartsWith("click \"Customer\" at ", lines[1]);
            Assert.Equal("type \"小明 \\\"A\\\" 👋\" in \"Customer\"", lines[2]);
            Assert.Equal("press Tab", lines[3]);
            Assert.StartsWith("ask \"Type the password", lines[4]);
            Assert.Equal("press F5", lines[5]);
            Assert.StartsWith("click \"Save\" at ", lines[6]);
            Assert.Equal(7, lines.Length);

            // Replay: up to the password, then on after "the user" has typed it.
            var version = ("version", (object)script.Split('\n')[0]["Version ".Length..].Trim());
            var paused = await Do("replay_script", ("name", name), version);
            Assert.Contains("Paused", paused);
            Assert.Empty(form.Events);
            var next = int.Parse(System.Text.RegularExpressions.Regex.Match(paused, @"from_line (\d+)").Groups[1].Value);
            await Do("type_text", ("text", "swordfish"), window);
            await Do("replay_script", ("name", name), version, ("from_line", next));
            Assert.Equal(["F5", "小明 \"A\" 👋|swordfish"], form.Take());

            // A changed window stops the replay instead of clicking something similar.
            form.Invoke(() => form.Save.Text = "Save as");
            var (error, text) = await server.Call("replay_script", ("name", name), version, ("from_line", next + 1));
            Assert.True(error);
            Assert.Contains("labelled exactly 'Save'", text);
            Assert.Empty(form.Events);

            // So does an edited script that nobody has read again.
            File.AppendAllText(file, "press F5\n");
            Assert.Contains("current version", (await server.Call("replay_script", ("name", name), version)).Text);
        }
        finally
        {
            if (recorder is { HasExited: false }) recorder.Kill();
            Cursor.Position = cursor;
            form.Invoke(form.Close);
            File.Delete(file);
        }
    }
}
