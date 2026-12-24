namespace WinCtl.Mcp.Core;

/// <summary>A rectangle on the desktop, in pixels.</summary>
public readonly record struct Area(int X, int Y, int Width, int Height)
{
    public static readonly IReadOnlyList<string> Positions = ["left", "right", "top", "bottom", "top-left", "top-right", "bottom-left", "bottom-right"];

    /// <summary>The half or quarter of this area with that name. The parts fill it without a gap, also when a size is odd.</summary>
    public Area Part(string position)
    {
        var words = position.Split('-');
        int middleX = X + Width / 2, middleY = Y + Height / 2;
        var left = words.Contains("right") ? middleX : X;
        var right = words.Contains("left") ? middleX : X + Width;
        var top = words.Contains("bottom") ? middleY : Y;
        var bottom = words.Contains("top") ? middleY : Y + Height;
        return new(left, top, right - left, bottom - top);
    }

    /// <summary>The same place and share of the space on another display. The result always fits on it.</summary>
    public Area MovedFrom(Area from, Area to)
    {
        var width = Math.Min(to.Width, (int)Math.Round((double)Width * to.Width / from.Width));
        var height = Math.Min(to.Height, (int)Math.Round((double)Height * to.Height / from.Height));
        var x = to.X + (int)Math.Round((double)(X - from.X) * to.Width / from.Width);
        var y = to.Y + (int)Math.Round((double)(Y - from.Y) * to.Height / from.Height);
        return new Area(x, y, width, height).Inside(to);
    }

    /// <summary>Moved as little as possible to lie within the bounds. If it is too large, its top-left corner is what shows.</summary>
    public Area Inside(Area bounds) => this with
    {
        X = Math.Max(bounds.X, Math.Min(X, bounds.X + bounds.Width - Width)),
        Y = Math.Max(bounds.Y, Math.Min(Y, bounds.Y + bounds.Height - Height)),
    };

    public bool IsNear(Area other, int pixels) =>
        Math.Abs(X - other.X) <= pixels && Math.Abs(Y - other.Y) <= pixels
        && Math.Abs(Width - other.Width) <= pixels && Math.Abs(Height - other.Height) <= pixels;

    public override string ToString() => $"{Width}x{Height} at {X},{Y}";
}
