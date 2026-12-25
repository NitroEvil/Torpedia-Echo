namespace TorpediaEcho;

/// <summary>
/// The mod's arithmetic, free of game types.
/// </summary>
internal static class EchoMath
{
    // How far from the hull a torpedo's turning points lie. It turns off up to 2 cells before a point, so this keeps
    // it clear of the corner.
    private const float _hullClearance = 4f;

    /// <summary>
    /// The turn, in radians, that takes <paramref name="heading"/> towards <paramref name="bearing"/> the short way
    /// round, no larger than <paramref name="maxTurn"/> either way.
    /// </summary>
    internal static float Turn(float heading, float bearing, float maxTurn) =>
        Math.Clamp(MathF.IEEERemainder(bearing - heading, MathF.Tau), -maxTurn, maxTurn);

    /// <summary>
    /// The points a torpedo steers through from a muzzle on top of a hull to <paramref name="aim"/>: up clear of the
    /// hull, then around the end nearer the aim for as long as the hull is in the way. It never climbs out of the
    /// water to do so.
    /// </summary>
    internal static List<(float X, float Y)> Route((float X, float Y) muzzle, (float X, float Y) aim, (float X, float Y) hullMin, (float X, float Y) hullMax, float surface)
    {
        float top = MathF.Max(MathF.Min(hullMax.Y + _hullClearance, surface - 1f), muzzle.Y);
        float side = aim.X < (hullMin.X + hullMax.X) / 2f ? hullMin.X - _hullClearance : hullMax.X + _hullClearance;
        List<(float X, float Y)> route = [];
        (float X, float Y) from = muzzle;
        foreach ((float X, float Y) turn in new (float X, float Y)[] { (muzzle.X, top), (side, top), (side, hullMin.Y - _hullClearance) })
        {
            if (!Crosses(from, aim, hullMin, hullMax))
            {
                break;
            }
            route.Add(turn);
            from = turn;
        }
        route.Add(aim);
        return route;
    }

    /// <summary>
    /// Whether the straight line between two points touches a box.
    /// </summary>
    internal static bool Crosses((float X, float Y) from, (float X, float Y) to, (float X, float Y) min, (float X, float Y) max)
    {
        float enter = 0f;
        float exit = 1f;
        return Clip(from.X, to.X - from.X, min.X, max.X, ref enter, ref exit) && Clip(from.Y, to.Y - from.Y, min.Y, max.Y, ref enter, ref exit);
    }

    private static bool Clip(float origin, float delta, float low, float high, ref float enter, ref float exit)
    {
        if (delta == 0f)
        {
            return origin >= low && origin <= high;
        }
        float first = (low - origin) / delta;
        float second = (high - origin) / delta;
        enter = MathF.Max(enter, MathF.Min(first, second));
        exit = MathF.Min(exit, MathF.Max(first, second));
        return enter <= exit;
    }

    /// <summary>
    /// The four neighbours that share a side with a cell.
    /// </summary>
    internal static readonly (int X, int Y)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>
    /// Every open cell joined to (<paramref name="x"/>, <paramref name="y"/>) through cell sides, with its walking
    /// distance from there, nearest first. A diagonal step is allowed where both cells beside it are open.
    /// </summary>
    internal static List<(int X, int Y, float Distance)> Flood(Func<int, int, bool> isOpen, int x, int y)
    {
        List<(int X, int Y, float Distance)> cells = [];
        HashSet<(int, int)> done = [];
        PriorityQueue<(int X, int Y), float> next = new();
        next.Enqueue((x, y), 0f);
        while (next.TryDequeue(out (int X, int Y) cell, out float distance))
        {
            if (!isOpen(cell.X, cell.Y) || !done.Add(cell))
            {
                continue;
            }
            cells.Add((cell.X, cell.Y, distance));
            foreach ((int dx, int dy) in Sides)
            {
                next.Enqueue((cell.X + dx, cell.Y + dy), distance + 1f);
            }
            foreach ((int dx, int dy) in ((int, int)[])[(1, 1), (1, -1), (-1, 1), (-1, -1)])
            {
                if (isOpen(cell.X + dx, cell.Y) && isOpen(cell.X, cell.Y + dy))
                {
                    next.Enqueue((cell.X + dx, cell.Y + dy), distance + 1.4142f);
                }
            }
        }
        return cells;
    }
}
