using System.Collections.Concurrent;

namespace WinCtl.Mcp.Tests;

/// <summary>Real key presses and window switches, aimed at windows this test owns. Needs an unlocked desktop.</summary>
[Trait("Category", "Desktop")]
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

        public static TestWindow Open(string title, bool textBox = false, int extraStyle = 0)
        {
            var ready = new TaskCompletionSource<TestWindow>();
            var thread = new Thread(() =>
            {
                var window = new TestWindow(title, textBox, extraStyle);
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
