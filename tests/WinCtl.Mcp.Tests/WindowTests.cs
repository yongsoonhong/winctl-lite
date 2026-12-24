using System.Text.RegularExpressions;

namespace WinCtl.Mcp.Tests;

/// <summary>Reads, scrolls and moves windows of its own on the real desktop.</summary>
[Trait("Category", "Desktop")]
[Collection("One desktop")]
public sealed class WindowTests(Server server) : IClassFixture<Server>
{
    private static Form Open(string title, Action<Form> setUp)
    {
        var ready = new TaskCompletionSource<Form>();
        var thread = new Thread(() =>
        {
            var form = new Form { Text = title, Size = new(620, 420), StartPosition = FormStartPosition.CenterScreen };
            setUp(form);
            form.Shown += (_, _) => ready.SetResult(form);
            Application.Run(form);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return ready.Task.Result;
    }

    private static void End(Form form) => form.Invoke(form.Close);

    private async Task<string> Ok(string tool, params (string, object)[] arguments)
    {
        var (error, text) = await server.Call(tool, arguments);
        Assert.False(error, text);
        return text;
    }

    [Fact]
    public async Task Reads_text_boxes_and_documents_but_no_passwords()
    {
        var lines = string.Join("\r\n", Enumerable.Range(1, 3000).Select(i => $"Line {i} 你好 👋"));
        var form = Open($"winctl read {Guid.NewGuid():N}", f =>
        {
            f.Controls.Add(new TextBox { AccessibleName = "Street", Text = "12 Main Street", Left = 10, Top = 10, Width = 200 });
            f.Controls.Add(new TextBox { AccessibleName = "Locked", Text = "read only text", ReadOnly = true, Left = 230, Top = 10, Width = 200 });
            f.Controls.Add(new TextBox { AccessibleName = "Entry", Text = "hidden-7f3a", UseSystemPasswordChar = true, Left = 10, Top = 40, Width = 200 });
            f.Controls.Add(new TextBox { AccessibleName = "Your PIN", Text = "4711-7f3a", Left = 230, Top = 40, Width = 200 });
            f.Controls.Add(new TextBox { AccessibleName = "Blank", Left = 10, Top = 70, Width = 200 });
            f.Controls.Add(new RichTextBox { AccessibleName = "Notes", Text = lines, Left = 10, Top = 100, Width = 560, Height = 250 });
        });
        try
        {
            var all = await Ok("read_text", ("window", form.Text));
            Assert.Contains("12 Main Street", all);
            Assert.Contains("read only text", all);
            Assert.Contains("\"Blank\": empty", all);
            Assert.Contains("Line 1 你好 👋\nLine 2 ", all);
            Assert.DoesNotContain("hidden", all);
            Assert.DoesNotContain("4711", all);
            Assert.Contains("password box", await Ok("read_text", ("window", form.Text), ("name", "Entry")));

            // Windows names a rich text box itself and ignores its AccessibleName.
            var notes = Regex.Match(all, "document \"([^\"]+)\"").Groups[1].Value;

            // Piece by piece, up to the end that is far out of view.
            var (text, from) = ("", 0);
            for (var i = 0; i < 20; i++)
            {
                var piece = await Ok("read_text", ("window", form.Text), ("name", notes), ("from", from));
                var next = Regex.Match(piece, @"\n\.\.\. goes on; continue with name and from (\d+)$");
                var body = next.Success ? piece[..next.Index] : piece;
                text += body[(body.IndexOf($"{notes}\"", StringComparison.Ordinal) is var at ? body.IndexOf('\n', at) + 1 : 0)..];
                if (!next.Success) break;
                from = int.Parse(next.Groups[1].Value);
            }
            Assert.Equal(lines.ReplaceLineEndings("\n"), text.TrimEnd('\n'));

            var missing = await server.Call("read_text", ("window", form.Text), ("name", "Zebra"));
            Assert.True(missing.Error);
            Assert.Contains("\"Street\"", missing.Text);
        }
        finally { End(form); }
    }

    [Fact]
    public async Task Scrolls_the_part_under_the_position()
    {
        ListBox left = null!, right = null!;
        var form = Open($"winctl scroll {Guid.NewGuid():N}", f =>
        {
            ListBox Add(string name, int x)
            {
                var list = new ListBox { AccessibleName = name, Left = x, Top = 30, Width = 280, Height = 320 };
                list.Items.AddRange([.. Enumerable.Range(1, 500).Select(i => $"{name} {i}")]);
                f.Controls.Add(list);
                return list;
            }
            left = Add("Apple", 10);
            right = Add("Pear", 310);
        });
        int Top(ListBox list) => form.Invoke(() => list.TopIndex);
        async Task<int> Settled(ListBox list, Func<int, bool> done)
        {
            for (var i = 0; i < 50 && !done(Top(list)); i++) await Task.Delay(20);
            return Top(list);
        }
        var cursor = Cursor.Position;
        try
        {
            await Ok("scroll", ("direction", "down"), ("window", form.Text), ("name", "Pear 3"), ("real_mouse", true));
            var down = await Settled(right, t => t > 0);
            Assert.True(down > 0);
            Assert.Equal(0, Top(left));
            await Ok("scroll", ("direction", "up"), ("steps", 50), ("window", form.Text), ("name", $"Pear {down + 3}"), ("real_mouse", true));
            Assert.Equal(0, await Settled(right, t => t == 0));

            var outside = await server.Call("scroll", ("direction", "down"), ("window", form.Text), ("x", -50), ("y", -50), ("real_mouse", true));
            Assert.True(outside.Error);
            Assert.Contains("steps must be", (await server.Call("scroll", ("direction", "down"), ("steps", 51))).Text);
        }
        finally
        {
            Cursor.Position = cursor;
            End(form);
        }
    }

    [Fact]
    public async Task Arranges_windows_on_every_display()
    {
        var form = Open($"winctl arrange {Guid.NewGuid():N}", _ => { });
        var dialog = Open($"winctl fixed {Guid.NewGuid():N}", f => f.FormBorderStyle = FormBorderStyle.FixedDialog);
        try
        {
            static (int X, int Y, int Width, int Height) Place(string text)
            {
                var m = Regex.Match(text, @"(\d+)x(\d+) at (-?\d+),(-?\d+)");
                Assert.True(m.Success, text);
                return (int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value), int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
            }

            var displays = Regex.Count(await Ok("arrange_window", ("window", form.Text)), "^\\d+ \"", RegexOptions.Multiline);
            Assert.Equal(Screen.AllScreens.Length, displays);
            for (var d = 1; d <= displays; d++)
            {
                async Task<string> Arrange(string position)
                {
                    var text = await Ok("arrange_window", ("window", form.Text), ("position", position), ("display", d.ToString()));
                    Assert.Contains($"on display {d} ", text);
                    return text;
                }
                var left = Place(await Arrange("left"));
                var right = Place(await Arrange("right"));
                // No gap and no overlap, which also proves that the invisible border is left out.
                Assert.InRange(right.X - left.X - left.Width, -2, 2);
                Assert.InRange(right.Y - left.Y, -2, 2);
                Assert.InRange(right.Height - left.Height, -2, 2);
                var corner = Place(await Arrange("bottom-right"));
                Assert.InRange(corner.Y + corner.Height - left.Y - left.Height, -2, 2);
                Assert.InRange(corner.Height - left.Height / 2, -2, 2);

                Assert.Contains("maximized", await Arrange("maximize"));
                Assert.Equal(FormWindowState.Maximized, form.Invoke(() => form.WindowState));
                Place(await Arrange("restore"));
                Assert.Equal(FormWindowState.Normal, form.Invoke(() => form.WindowState));

                // A dialog only moves: its content would not follow another size.
                var size = dialog.Invoke(() => dialog.Size);
                Place(await Ok("arrange_window", ("window", dialog.Text), ("position", "left"), ("display", d.ToString())));
                if (displays == 1) Assert.Equal(size, dialog.Invoke(() => dialog.Size));
            }

            // Keeps being maximized when it only changes the display.
            await Ok("arrange_window", ("window", form.Text), ("position", "maximize"), ("display", "1"));
            Assert.Contains($"maximized on display {displays} ", await Ok("arrange_window", ("window", form.Text), ("display", displays.ToString())));

            await Ok("arrange_window", ("window", form.Text), ("position", "minimize"));
            Assert.Equal(FormWindowState.Minimized, form.Invoke(() => form.WindowState));
            Place(await Ok("arrange_window", ("window", form.Text), ("position", "top-left")));

            var before = await Ok("arrange_window", ("window", form.Text));
            var nowhere = await server.Call("arrange_window", ("window", form.Text), ("display", "99"));
            Assert.True(nowhere.Error);
            Assert.Contains("No display in use matches", nowhere.Text);
            Assert.Contains("position must be", (await server.Call("arrange_window", ("window", form.Text), ("position", "middle"))).Text);
            Assert.Equal(before, await Ok("arrange_window", ("window", form.Text)));
        }
        finally
        {
            End(form);
            End(dialog);
        }
    }
}
