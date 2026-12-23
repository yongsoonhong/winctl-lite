using System.Collections.Concurrent;

namespace WinCtl.Mcp.Tests;

/// <summary>Real key presses and window switches, aimed at windows this test owns. Needs an unlocked desktop.</summary>
[Trait("Category", "Desktop")]
public sealed class DesktopTests(Server server) : IClassFixture<Server>
{
    private sealed class TestWindow : Form
    {
        public readonly BlockingCollection<Keys> Pressed = [];

        private TestWindow(string title)
        {
            Text = title;
            Size = new(420, 160);
            StartPosition = FormStartPosition.CenterScreen;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Pressed.Add(keyData);
            return true;
        }

        public static TestWindow Open(string title)
        {
            var ready = new TaskCompletionSource<TestWindow>();
            var thread = new Thread(() =>
            {
                var window = new TestWindow(title);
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
    public async Task Switches_windows_and_sends_keys_to_the_right_one()
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        var a = TestWindow.Open($"winctl test A {id}");
        var b = TestWindow.Open($"winctl test B {id}");
        try
        {
            var pressed = await server.Call("press_shortcut", ("keys", "Ctrl+Shift+Space"), ("window", a.Text));
            Assert.False(pressed.Error, pressed.Text);
            Assert.Equal(Keys.Control | Keys.Shift | Keys.Space, a.WaitFor(Keys.Control | Keys.Shift | Keys.Space));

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
