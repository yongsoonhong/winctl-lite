using System.Diagnostics;

namespace WinCtl.Mcp.Native;

/// <summary>
/// A picture of a pointer that shows where the AI is working. It is only a drawing: it takes no clicks, no focus, and it is not the
/// Windows pointer. It lies directly above the window that is being worked in, so it never covers the user's own work.
/// </summary>
internal static unsafe class GhostPointer
{
    private sealed record Goal(int X, int Y, nint Window, nint[] Popups);

    private const int GlideMs = 180, WaveMs = 450, StayMs = 1500;
    private const uint Mint = 0x7CF5D2, Teal = 0x14B4E6, Blue = 0x3D66F5, Glow = 0x2CC0DC, Edge = 0xFFFFFF;

    // A slim dart with a notch: these corners, rounded off by Roundness, so that the tip ends up at 0,0.
    private const double Roundness = 1.7;
    private static readonly (double X, double Y)[] Arrow = [(0.9, 1.5), (15.6, 12.6), (7.3, 12.6), (3.2, 19.8)];

    private static readonly Lock Gate = new();
    private static readonly AutoResetEvent Wake = new(false);
    private static readonly ManualResetEventSlim Arrived = new(false), Gone = new(true);
    private static volatile Goal? goal;
    private static volatile bool leave;
    private static Thread? thread;
    private static (double X, double Y)? last;

    /// <summary>Glides to a screen position and returns once it is there. A drawing must never stop the work, so problems are ignored.</summary>
    public static void Show(WindowInfo window, int x, int y)
    {
        lock (Gate)
        {
            if (thread is null)
            {
                thread = new(Loop) { IsBackground = true };
                thread.Start();
            }
            Arrived.Reset();
            leave = false;
            goal = new(x, y, window.Handle, [.. Windows.WithPopups(window)]);
            Wake.Set();
        }
        Arrived.Wait(500);
    }

    /// <summary>Takes the pointer off the screen, so that it covers nothing in a screenshot.</summary>
    public static void Hide()
    {
        leave = true;
        if (Gone.Wait(500)) _ = Win32.DwmFlush();
    }

    private static void Loop()
    {
        while (true)
        {
            Wake.WaitOne();
            try { Play(); }
            catch (Exception) { }
            Arrived.Set();
            Gone.Set();
        }
    }

    private static void Play()
    {
        if (goal is not { } now || leave) return;
        Gone.Reset();
        var scale = 1.4 * Math.Max(96, Win32.GetDpiForWindow(now.Window)) / 96;
        var side = (int)(64 * scale);
        nint window = 0, screen = 0, memory = 0, bitmap = 0, before = 0;
        try
        {
            window = Win32.CreateWindowEx(0x080800A8 /* layered, click-through, tool window, topmost, never active */, "Static", null, 0x80000000 /* popup */, 0, 0, side, side, 0, 0, 0, 0);
            screen = Win32.GetDC(0);
            memory = Win32.CreateCompatibleDC(screen);
            var header = new Win32.BitmapHeader { Size = (uint)sizeof(Win32.BitmapHeader), Width = side, Height = -side, Planes = 1, Bits = 32 };
            bitmap = Win32.CreateDIBSection(screen, &header, 0, out var pixels, 0, 0);
            if (window == 0 || bitmap == 0) return;
            before = Win32.SelectObject(memory, bitmap);

            var from = last ?? (now.X + 60, now.Y + 60);
            var clock = Stopwatch.StartNew();
            long placed = -1000;
            var shown = false;
            while (!leave && clock.ElapsedMilliseconds < GlideMs + StayMs)
            {
                if (goal is { } next && next != now)
                {
                    from = last ?? from;
                    now = next;
                    clock.Restart();
                    placed = -1000;
                }
                var time = clock.ElapsedMilliseconds;
                var way = Math.Min(1.0, (double)time / GlideMs);
                way = 1 - Math.Pow(1 - way, 3); // Slows down at the end.
                var at = (X: from.X + (now.X - from.X) * way, Y: from.Y + (now.Y - from.Y) * way);
                last = at;

                Draw((uint*)pixels, side, scale, time > GlideMs ? (double)(time - GlideMs) / WaveMs : -1);
                var position = new Win32.Point { X = (int)at.X - side / 2, Y = (int)at.Y - side / 2 };
                var size = new Win32.Size { Width = side, Height = side };
                var origin = new Win32.Point();
                var fade = Math.Clamp((GlideMs + StayMs - time) / 300.0, 0, 1);
                var blend = new Win32.Blend { Alpha = (byte)(255 * fade), Format = 1 /* alpha in the picture */ };
                Win32.UpdateLayeredWindow(window, screen, &position, &size, memory, &origin, 0, &blend, 2 /* ULW_ALPHA */);
                if (!shown || time - placed > 100)
                {
                    PutAbove(window, now);
                    (shown, placed) = (true, time);
                }
                if (time >= GlideMs) Arrived.Set();

                Win32.Message message;
                while (Win32.PeekMessage(&message, 0, 0, 0, 1)) Win32.DispatchMessage(&message);
                Thread.Sleep(12);
            }
        }
        finally
        {
            if (window != 0) Win32.DestroyWindow(window);
            if (before != 0) Win32.SelectObject(memory, before);
            if (bitmap != 0) Win32.DeleteObject(bitmap);
            if (memory != 0) Win32.DeleteDC(memory);
            if (screen != 0) _ = Win32.ReleaseDC(0, screen);
        }
    }

    /// <summary>Directly above the window and its menus, but below whatever the user has in front of it.</summary>
    private static void PutAbove(nint ghost, Goal goal)
    {
        nint top = goal.Window, over = 0;
        for (var w = Win32.GetWindow(goal.Window, 3 /* the next one up */); w != 0; w = Win32.GetWindow(w, 3))
            if (goal.Popups.Contains(w)) top = w;
        for (over = Win32.GetWindow(top, 3); over == ghost && over != 0;) over = Win32.GetWindow(over, 3);

        var topmost = IsTopmost(top);
        if (over == 0 || (IsTopmost(over) && !topmost)) over = topmost ? -1 /* HWND_TOPMOST */ : 0 /* HWND_TOP */;
        if (!topmost && IsTopmost(ghost)) Win32.SetWindowPos(ghost, -2 /* HWND_NOTOPMOST */, 0, 0, 0, 0, 0x13);
        Win32.SetWindowPos(ghost, over, 0, 0, 0, 0, 0x0253 /* no size, no move, no activation, show, leave owners */);
    }

    private static bool IsTopmost(nint window) => (Win32.GetWindowLongPtr(window, -20) & 8) != 0;

    /// <summary>The arrow with its tip in the middle of the picture, in a soft glow, and a wave of light that spreads on a click. The wave goes from 0 to 1.</summary>
    internal static void Draw(uint* pixels, int side, double scale, double wave)
    {
        double middle = side / 2;
        var reach = Math.Sqrt(Math.Max(wave, 0)) * 24; // Fast at first.
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                double px = (x + 0.5 - middle) / scale, py = (y + 0.5 - middle) / scale;
                var distance = DistanceToArrow(px, py) - Roundness;

                var alpha = distance > 0 ? 0.5 * Math.Exp(-distance * distance / 22) : 0.5;
                if (wave is >= 0 and < 1)
                {
                    var from = Math.Sqrt(px * px + py * py) / Math.Max(reach, 0.1);
                    if (from < 1) alpha = Math.Max(alpha, 0.55 * (1 - wave) * (0.35 + 0.65 * from * from) * Math.Min(1, (1 - from) * reach / 2));
                }
                // Nothing may reach the border of the picture, or the glow would end in a straight line.
                alpha *= Math.Clamp((middle / scale - Math.Max(Math.Abs(px), Math.Abs(py))) / 4, 0, 1);

                var color = Glow;
                var rim = Math.Clamp((1.5 - distance) * scale + 0.5, 0, 1);
                if (rim > 0)
                {
                    var down = Math.Clamp((px * 0.35 + py) / 20, 0, 1);
                    var body = down < 0.5 ? Mix(Mint, Teal, down * 2) : Mix(Teal, Blue, down * 2 - 1);
                    // Lighter towards the edge, as if lit from behind.
                    body = Mix(body, Edge, 0.45 * Math.Clamp(1 + distance / 2.2, 0, 1));
                    color = Mix(Glow, Mix(Edge, body, Math.Clamp(0.5 - distance * scale, 0, 1)), rim);
                    alpha = Math.Max(alpha, rim);
                }
                pixels[y * side + x] = Premultiplied(color, alpha);
            }
    }

    private static uint Mix(uint a, uint b, double share)
    {
        uint Part(int shift) => (uint)(((a >> shift) & 255) * (1 - share) + ((b >> shift) & 255) * share) << shift;
        return Part(16) | Part(8) | Part(0);
    }

    private static uint Premultiplied(uint color, double alpha)
    {
        uint Part(int shift) => (uint)(((color >> shift) & 255) * alpha) << shift;
        return (uint)(alpha * 255) << 24 | Part(16) | Part(8) | Part(0);
    }

    /// <summary>The distance from a point to the outline of the arrow; negative inside.</summary>
    private static double DistanceToArrow(double x, double y)
    {
        var nearest = double.MaxValue;
        var inside = false;
        for (int i = 0, j = Arrow.Length - 1; i < Arrow.Length; j = i++)
        {
            var (a, b) = (Arrow[i], Arrow[j]);
            double ex = b.X - a.X, ey = b.Y - a.Y, wx = x - a.X, wy = y - a.Y;
            var along = Math.Clamp((wx * ex + wy * ey) / (ex * ex + ey * ey), 0, 1);
            double dx = wx - ex * along, dy = wy - ey * along;
            nearest = Math.Min(nearest, dx * dx + dy * dy);
            if (a.Y > y != b.Y > y && x < ex * (y - a.Y) / ey + a.X) inside = !inside;
        }
        return inside ? -Math.Sqrt(nearest) : Math.Sqrt(nearest);
    }
}
