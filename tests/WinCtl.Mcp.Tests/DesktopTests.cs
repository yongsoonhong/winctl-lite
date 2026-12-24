using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace WinCtl.Mcp.Tests;

/// <summary>Real key presses and window switches, aimed at windows this test owns. Needs an unlocked desktop.</summary>
[Trait("Category", "Desktop")]
[Collection("One desktop")] // One keyboard, so never at the same time.
public sealed class DesktopTests(Server server) : IClassFixture<Server>
{
    private sealed class TestWindow : Form
    {
        public volatile bool RefuseToClose;
        public readonly TextBox Box = new() { Multiline = true, AcceptsTab = true, Dock = DockStyle.Fill, Visible = false };
        private readonly int extraStyle;
        public readonly BlockingCollection<Keys> Pressed = [];

        private TestWindow(string title, bool textBox, int extraStyle)
        {
            this.extraStyle = extraStyle;
            Controls.Add(Box);
            Box.Visible = textBox;
            Text = title;
            Size = new(420, 160);
            StartPosition = FormStartPosition.CenterScreen;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= extraStyle;
                return p;
            }
        }

        public string Typed => Invoke(() => Box.Text);

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            e.Cancel = RefuseToClose;
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (Box.Visible) return base.ProcessCmdKey(ref msg, keyData);
            Pressed.Add(keyData);
            return true;
        }

        public static TestWindow Open(string title, bool textBox = false, int extraStyle = 0, Action<Form>? setUp = null)
        {
            var ready = new TaskCompletionSource<TestWindow>();
            var thread = new Thread(() =>
            {
                var window = new TestWindow(title, textBox, extraStyle);
                setUp?.Invoke(window);
                window.Shown += (_, _) => ready.SetResult(window);
                Application.Run(window);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            return ready.Task.Result;
        }

        public Keys WaitFor(Keys key)
        {
            while (Pressed.TryTake(out var pressed, 2000))
                if (pressed == key) return pressed;
            return Keys.None;
        }

        public void Set(FormWindowState state) => Invoke(() => WindowState = state);
        public FormWindowState State => Invoke(() => WindowState);
        public void End() => Invoke(Close);
    }

    [Fact]
    public async Task Clicks_controls_by_label_and_by_position()
    {
        var clicks = new ConcurrentQueue<string>();
        var window = TestWindow.Open($"winctl click {Guid.NewGuid():N}", setUp: form =>
        {
            var left = 10;
            void Add(string text, bool enabled = true)
            {
                var button = new Button { Text = text, Left = left, Top = 20, Width = 75, Enabled = enabled };
                button.MouseUp += (_, e) => clicks.Enqueue($"{e.Button} {text}");
                form.Controls.Add(button);
                left += 80;
            }
            Add("Save");
            Add("Save as");
            Add("Twin");
            Add("Twin");
            Add("Off", enabled: false);
            form.Controls.Add(new CheckBox { Text = "Gift wrap", Checked = true, Left = 120, Top = 60, AutoSize = true });
            form.Controls.Add(new Label { Text = "Total: 42", Left = 10, Top = 60, AutoSize = true });
        });
        var cursor = Cursor.Position;
        try
        {
            async Task<string> Click(bool error, params (string, object)[] arguments)
            {
                var result = await server.Call("click", [("window", window.Text), ("real_mouse", true), .. arguments]);
                Assert.True(error == result.Error, result.Text);
                await Task.Delay(100);
                return result.Text;
            }

            await Click(false, ("name", "save"));
            await Click(false, ("name", "Save as"), ("button", "right"));
            Assert.Equal(["Left Save", "Right Save as"], clicks);
            clicks.Clear();

            var twins = await Click(true, ("name", "Twin"));
            Assert.Contains("matches 2 controls", twins);
            var missing = await Click(true, ("name", "Off"));
            Assert.Contains("labelled 'Off'", missing);
            Assert.Contains("\"Save as\"", missing);
            Assert.Contains("outside", await Click(true, ("x", -50), ("y", -50)));
            Assert.Empty(clicks);

            var list = await Click(false);
            Assert.Contains("button \"Save as\" at ", list);
            Assert.Contains("Total: 42", list);
            Assert.Contains("checkbox \"Gift wrap\" (on)", list);
            Assert.DoesNotContain("\"Off\"", list);

            var position = System.Text.RegularExpressions.Regex.Match(twins, @"at (\d+),(\d+)");
            await Click(false, ("x", int.Parse(position.Groups[1].Value)), ("y", int.Parse(position.Groups[2].Value)), ("button", "double"));
            Assert.Equal(["Left Twin", "Left Twin"], clicks);
        }
        finally
        {
            Cursor.Position = cursor;
            window.End();
        }
    }

    [Fact]
    public async Task Clicks_in_an_open_menu_and_in_a_dialog()
    {
        var clicks = new ConcurrentQueue<string>();
        var window = TestWindow.Open($"winctl popup {Guid.NewGuid():N}", setUp: form =>
        {
            var menu = new MenuStrip();
            var actions = new ToolStripMenuItem("Actions");
            actions.DropDownItems.Add("Export copy", null, (_, _) => clicks.Enqueue("menu"));
            menu.Items.Add(actions);
            var ask = new Button { Text = "Ask me", Left = 10, Top = 50, Width = 100 };
            ask.Click += (_, _) =>
            {
                using var dialog = new Form { Text = "Question", Size = new(300, 140), ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent };
                var yes = new Button { Text = "Confirm it", Left = 40, Top = 30, Width = 110 };
                yes.Click += (_, _) => { clicks.Enqueue("dialog"); dialog.Close(); };
                dialog.Controls.Add(yes);
                dialog.ShowDialog(form);
            };
            form.Controls.Add(ask);
            form.Controls.Add(menu);
        });
        var cursor = Cursor.Position;
        try
        {
            foreach (var name in new[] { "Actions", "Export copy", "Ask me", "Confirm it" })
            {
                var result = await server.Call("click", ("window", window.Text), ("name", name));
                Assert.False(result.Error, result.Text);
                await Task.Delay(300);
            }
            Assert.Equal(["menu", "dialog"], clicks);
        }
        finally
        {
            Cursor.Position = cursor;
            window.End();
        }
    }

    [Fact]
    public async Task Types_any_language_and_presses_enter()
    {
        var window = TestWindow.Open($"winctl type {Guid.NewGuid():N}", textBox: true);
        try
        {
            // Longer than one chunk, with an emoji (two UTF-16 units), a tab and a line break.
            var text = "Hello, 你好 👋\tfirst line\n" + string.Concat(Enumerable.Repeat("去 YouTube 👀 ", 20));
            var typed = await server.Call("type_text", ("text", text), ("window", window.Text), ("enter", true));
            Assert.False(typed.Error, typed.Text);
            var expected = (text + "\n").ReplaceLineEndings("\r\n");
            for (var i = 0; i < 100 && window.Typed != expected; i++) await Task.Delay(20);
            Assert.Equal(expected, window.Typed);
        }
        finally { window.End(); }
    }

    /// <summary>A rich text box that looks like the one in the Windows 11 Notepad, which mixes up characters typed as key presses.</summary>
    private sealed class NotepadBox : RichTextBox
    {
        private const string Name50 = "RICHEDIT50W", NameNotepad = "RichEditD2DPT";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WindowClass
        {
            public int Size, Style;
            public nint Procedure;
            public int ClassExtra, WindowExtra;
            public nint Instance, Icon, Cursor, Background, Menu;
            public nint Name; // Not a string: .NET would free what belongs to Windows.
            public nint SmallIcon;
        }

        [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetClassInfoExW(nint instance, string name, ref WindowClass found);
        [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassExW(ref WindowClass added);

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams; // Loads the library with the original class.
                var type = new WindowClass { Size = Marshal.SizeOf<WindowClass>() };
                if (!GetClassInfoExW(0, NameNotepad, ref type))
                {
                    if (!GetClassInfoExW(0, Name50, ref type)) throw new System.ComponentModel.Win32Exception();
                    type.Size = Marshal.SizeOf<WindowClass>();
                    type.Style |= 0x4000; // CS_GLOBALCLASS
                    type.Name = Marshal.StringToHGlobalUni(NameNotepad);
                    if (RegisterClassExW(ref type) == 0) throw new System.ComponentModel.Win32Exception();
                }
                p.ClassName = NameNotepad;
                return p;
            }
        }
    }

    [Fact]
    public async Task Types_in_notepad_without_key_presses_that_it_mixes_up()
    {
        NotepadBox box = null!;
        var window = TestWindow.Open($"winctl rich {Guid.NewGuid():N}", setUp: form => form.Controls.Add(box = new() { Dock = DockStyle.Fill, AcceptsTab = true }));
        try
        {
            var text = string.Concat(Enumerable.Range(0, 5).Select(i => $"{i} bookkeeper committee\t你好，谢谢谢谢 👀👀\n\nnext 1000, "));
            var typed = await server.Call("type_text", ("text", text), ("window", window.Text));
            Assert.False(typed.Error, typed.Text);
            // Key presses never reach the box, because the test window takes them. And no waiting: every character has been taken by now.
            Assert.Equal(text, box.Invoke(() => box.Text));
        }
        finally { window.End(); }
    }

    [Fact]
    public async Task Finds_bars_that_never_take_focus_but_not_tool_windows()
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        var bar = TestWindow.Open($"winctl bar {id}", extraStyle: 0x08000000 /* WS_EX_NOACTIVATE */);
        var tool = TestWindow.Open($"winctl tool {id}", extraStyle: 0x80 /* WS_EX_TOOLWINDOW */);
        try
        {
            var list = await server.Call("switch_window");
            Assert.Contains(bar.Text, list.Text);
            Assert.DoesNotContain(tool.Text, list.Text);
            var switched = await server.Call("switch_window", ("query", bar.Text));
            Assert.False(switched.Error, switched.Text);
        }
        finally
        {
            bar.End();
            tool.End();
        }
    }

    [Fact]
    public async Task Closes_one_window_and_reports_one_that_stays_open()
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        var a = TestWindow.Open($"winctl close A {id}");
        var b = TestWindow.Open($"winctl close B {id}");
        try
        {
            var ambiguous = await server.Call("close_window", ("query", "winctl close"));
            Assert.True(ambiguous.Error);
            Assert.False(a.IsDisposed || b.IsDisposed);

            var closed = await server.Call("close_window", ("query", a.Text));
            Assert.False(closed.Error, closed.Text);
            Assert.False(b.IsDisposed);

            b.RefuseToClose = true;
            var refused = await server.Call("close_window", ("query", b.Text));
            Assert.True(refused.Error);
            Assert.Contains("still open", refused.Text);
        }
        finally
        {
            b.RefuseToClose = false;
            if (!b.IsDisposed) b.End();
        }
    }

    [Fact]
    public async Task Switches_windows_and_sends_keys_to_the_right_one()
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        var a = TestWindow.Open($"winctl test A {id}");
        var b = TestWindow.Open($"winctl test B {id}");
        try
        {
            // Not a common shortcut: another program's global hotkey would swallow it, and would be triggered.
            const Keys unusual = Keys.Control | Keys.Alt | Keys.Shift | Keys.F11;
            var pressed = await server.Call("press_shortcut", ("keys", "Ctrl+Alt+Shift+F11"), ("window", a.Text));
            Assert.False(pressed.Error, pressed.Text);
            Assert.Equal(unusual, a.WaitFor(unusual));

            b.Set(FormWindowState.Minimized);
            var switched = await server.Call("switch_window", ("query", b.Text));
            Assert.False(switched.Error, switched.Text);
            Assert.Equal(FormWindowState.Normal, b.State);

            // No window given: goes to the one in front. Also proves that no modifier was left down.
            var f5 = await server.Call("press_shortcut", ("keys", "F5"));
            Assert.Contains(b.Text, f5.Text);
            Assert.Equal(Keys.F5, b.WaitFor(Keys.F5));

            var ambiguous = await server.Call("switch_window", ("query", "winctl test"));
            Assert.True(ambiguous.Error);
            Assert.Contains("matches 2 windows", ambiguous.Text);
        }
        finally
        {
            a.End();
            b.End();
        }
    }
}
