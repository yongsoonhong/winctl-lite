using System.Windows.Forms;
using Windows.Media;
using WinCtl.Mcp.Native;

namespace WinCtl.Mcp.Tests;

public sealed class MediaNameTests
{
    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("Contoso.Player_abc123!App", "Contoso.Player")]
    [InlineData(@"{6D809377-6AF0-444B-8957-A3773F02200E}\Player\player.exe", "player")]
    [InlineData("MSEdge", "MSEdge")]
    public void Turns_ids_into_names(string id, string name) => Assert.Equal(name, Media.AppName(id));
}

/// <summary>Controls a player of its own that makes no sound. Music that the user is playing is never touched.</summary>
[Trait("Category", "Desktop")]
[Collection("One desktop")]
public sealed class MediaTests(Server server) : IClassFixture<Server>
{
    private async Task<string> Do(string action, string app)
    {
        var (error, text) = await server.Call("media", ("action", action), ("app", app));
        Assert.False(error, text);
        return text;
    }

    [Fact]
    public async Task Plays_pauses_and_skips()
    {
        using var player = new FakePlayer();
        var shown = "";
        for (var i = 0; i < 50 && !shown.Contains("静音 1"); i++)
        {
            await Task.Delay(100);
            shown = (await server.Call("media")).Text;
        }
        Assert.Contains("静音 1", shown);
        var line = shown.Split('\n').Single(l => l.Contains("静音 1"));
        Assert.Contains("by winctl test", line);
        var app = line[..line.IndexOf(": ", StringComparison.Ordinal)];

        Assert.Contains($"{app}: paused", await Do("pause", app));
        Assert.StartsWith("Nothing to change", await Do("pause", app));
        Assert.Contains($"{app}: playing", await Do("play", app));
        Assert.Contains("静音 2", await Do("next", app));
        Assert.Contains("静音 1", await Do("previous", app));
        Assert.Equal("Pause Play Next Previous", string.Join(' ', player.Received));

        var (failed, message) = await server.Call("media", ("action", "previous"), ("app", app));
        Assert.True(failed);
        Assert.Contains("does not offer 'previous'", message);
        (failed, message) = await server.Call("media", ("action", "play"), ("app", "no-such-app-7f3a"));
        Assert.True(failed);
        Assert.Contains("matches 'no-such-app-7f3a'", message);
    }

    /// <summary>A window that reports two tracks to Windows and answers the media buttons, as a browser does.</summary>
    private sealed class FakePlayer : IDisposable
    {
        private readonly Thread _thread;
        private Form _form = null!;
        private SystemMediaTransportControls _controls = null!;
        private int _track = 1;

        public System.Collections.Concurrent.ConcurrentQueue<string> Received { get; } = new();

        public FakePlayer()
        {
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                _form = new Form { Text = "winctl silent player", Width = 300, Height = 120, ShowInTaskbar = false };
                _controls = SystemMediaTransportControlsInterop.GetForWindow(_form.Handle);
                _controls.IsEnabled = _controls.IsPlayEnabled = _controls.IsPauseEnabled = true;
                _controls.ButtonPressed += (_, e) =>
                {
                    Received.Enqueue(e.Button.ToString());
                    if (e.Button == SystemMediaTransportControlsButton.Next) _track++;
                    if (e.Button == SystemMediaTransportControlsButton.Previous) _track--;
                    Report(playing: e.Button != SystemMediaTransportControlsButton.Pause);
                };
                Report(playing: true);
                ready.Set();
                Application.Run(_form);
            });
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            ready.Wait();
        }

        private void Report(bool playing)
        {
            _controls.IsNextEnabled = _track == 1;
            _controls.IsPreviousEnabled = _track == 2;
            _controls.PlaybackStatus = playing ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused;
            var display = _controls.DisplayUpdater;
            display.Type = MediaPlaybackType.Music;
            display.MusicProperties.Title = $"静音 {_track}";
            display.MusicProperties.Artist = "winctl test";
            display.Update();
        }

        public void Dispose()
        {
            _form.Invoke(_form.Close);
            _thread.Join();
        }
    }
}
