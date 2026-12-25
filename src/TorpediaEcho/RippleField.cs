namespace TorpediaEcho;

/// <summary>
/// Waves on the water that fills a set of cells, by the wave equation on a grid of points finer than the cells. Rock
/// reflects them, so they bounce off walls, squeeze through tunnels and cross each other. Free of game types.
/// </summary>
internal sealed class RippleField
{
    /// <summary>
    /// Points along the side of a cell.
    /// </summary>
    internal const int Fineness = 2;

    /// <summary>
    /// Cells a wave covers in a second.
    /// </summary>
    internal const float Speed = 22f;

    private const float _step = 0.01f;

    // Twice as long as the game's tunnels are wide, so a wave goes down one as a single front.
    private const float _wavelength = 10f;

    private const int _crests = 5;

    // How much of its speed the water beside rock keeps each step. Rock takes a little from every wave it reflects.
    private const float _wallKeep = 0.96f;

    private const float _burstSeconds = _crests * _wavelength / Speed;

    // Cells of path that share one record of how strong the waves there have been.
    private const float _shellWidth = 3f;

    // Points over which crests fade out towards rock.
    private const int _taper = 5;

    private readonly float[] _shells;

    // Points by index; a neighbour that is rock is the point itself, which is what makes rock reflect.
    private readonly int[] _neighbours;

    // How much of its height, and of its speed, each point keeps in a step.
    private readonly float[] _keep;

    private readonly float[] _keepSpeed;

    private readonly int[] _source;

    private float[] _height;

    private float[] _previous;

    /// <summary>
    /// A field over <paramref name="cells"/>, given with their distances from where the burst starts, nearest first.
    /// <paramref name="soak"/> says how much of a wave a cell swallows, from 0 for none to 1.
    /// </summary>
    internal RippleField(IReadOnlyList<(int X, int Y, float Distance)> cells, Func<int, int, float> soak)
    {
        Dictionary<(int, int), int> index = [];
        Points = new (int X, int Y, float Distance)[cells.Count * Fineness * Fineness];
        foreach ((int x, int y, float distance) in cells)
        {
            for (int point = 0; point < Fineness * Fineness; point++)
            {
                (int X, int Y) at = (x * Fineness + point % Fineness, y * Fineness + point / Fineness);
                Points[index.Count] = (at.X, at.Y, distance);
                index.Add(at, index.Count);
            }
        }
        _height = new float[Points.Length];
        _previous = new float[Points.Length];
        _neighbours = new int[Points.Length * 4];
        _keep = new float[Points.Length];
        _keepSpeed = new float[Points.Length];
        for (int i = 0; i < Points.Length; i++)
        {
            (int x, int y, _) = Points[i];
            for (int side = 0; side < 4; side++)
            {
                _neighbours[i * 4 + side] = index.GetValueOrDefault((x + EchoMath.Sides[side].X, y + EchoMath.Sides[side].Y), i);
            }
            _keep[i] = 1f - 0.15f * soak(cells[i / (Fineness * Fineness)].X, cells[i / (Fineness * Fineness)].Y);
            _keepSpeed[i] = _keep[i] * (_neighbours.AsSpan(i * 4, 4).Contains(i) ? _wallKeep : 1f);
        }
        Clearance = new float[Points.Length];
        Array.Fill(Clearance, 1f);
        for (int away = 0; away < _taper; away++)
        {
            for (int i = 0; i < Points.Length; i++)
            {
                Span<int> sides = _neighbours.AsSpan(i * 4, 4);
                float nearest = sides.Contains(i) ? 0f : MathF.Min(MathF.Min(Clearance[sides[0]], Clearance[sides[1]]), MathF.Min(Clearance[sides[2]], Clearance[sides[3]])) + 1f / _taper;
                Clearance[i] = MathF.Min(Clearance[i], nearest);
            }
        }
        _source = [.. Enumerable.Range(0, Points.Length).Where(i => Points[i].Distance < 1.1f)];
        _shells = new float[(int)(cells[^1].Distance / _shellWidth) + 2];
        // Each square between four points, with -1 for a corner in rock.
        List<(int, int, int, int)> squares = [];
        HashSet<(int, int)> made = [];
        foreach ((int x, int y, _) in Points)
        {
            foreach ((int cornerX, int cornerY) in ((int, int)[])[(x, y), (x - 1, y), (x, y - 1), (x - 1, y - 1)])
            {
                if (made.Add((cornerX, cornerY)))
                {
                    squares.Add((
                        index.GetValueOrDefault((cornerX, cornerY), -1),
                        index.GetValueOrDefault((cornerX + 1, cornerY), -1),
                        index.GetValueOrDefault((cornerX + 1, cornerY + 1), -1),
                        index.GetValueOrDefault((cornerX, cornerY + 1), -1)));
                }
            }
        }
        Squares = [.. squares];
    }

    /// <summary>
    /// The points, in units of a cell divided by <see cref="Fineness"/>, with their cells' distances.
    /// </summary>
    internal (int X, int Y, float Distance)[] Points { get; }

    /// <summary>
    /// The squares between points, as indexes of their corners in order around them; -1 is a corner in rock.
    /// </summary>
    private (int A, int B, int C, int D)[] Squares { get; }

    /// <summary>
    /// For each point, how clear of rock it is: 0 beside it, rising to 1 a few points out, so that crests fade as they meet
    /// rock, which is drawn rounder than its cells.
    /// </summary>
    internal float[] Clearance { get; }

    internal float Time { get; private set; }

    /// <summary>
    /// The path distance the waves have covered. It runs a little ahead of them, because the distances count steps
    /// between cells and the waves cut corners.
    /// </summary>
    internal float Front => Time * Speed * 1.08f + 1f;

    /// <summary>
    /// Runs the waves on to <paramref name="time"/>, or as near as <paramref name="maxSteps"/> steps get.
    /// </summary>
    internal void Advance(float time, int maxSteps)
    {
        for (int step = 0; step < maxSteps && Time + _step <= time; step++)
        {
            Step();
        }
    }

    /// <summary>
    /// The wave passing a point: how strong it is, from 0 to 1 against the strongest seen as far from the burst, so that
    /// waves stay clear however far they have spread, and which part of it is there, from 1 at a crest to -1 in a trough.
    /// </summary>
    internal (float Strength, float Phase) WaveAt(int point)
    {
        float swing = Swing(point);
        return swing > 1e-6f ? (Math.Clamp(swing / StrongestAt(point), 0f, 1f), _height[point] / swing) : (0f, 0f);
    }

    // The widest swing seen as far from the burst as a point. Never quite 0, so it can be divided by.
    private float StrongestAt(int point)
    {
        float shell = Points[point].Distance / _shellWidth;
        int near = (int)shell;
        return MathF.Max(float.Lerp(_shells[near], _shells[near + 1], shell - near), 1e-5f);
    }

    /// <summary>
    /// A place on a crest, in cells: where it is, the way the wave runs there, how strong it is, from 0
    /// to 1, and its path distance from the burst.
    /// </summary>
    internal readonly record struct CrestPoint(float X, float Y, float FacingX, float FacingY, float Strength, float Distance);

    /// <summary>
    /// Traces the crests as they stand into <paramref name="lines"/>, as short lines that join end to end. A crest is
    /// where the water is up and has stopped rising, found between the points, so the lines are far smoother than the
    /// grid. Neighbouring lines share their ends exactly.
    /// </summary>
    internal void TraceCrests(List<(CrestPoint From, CrestPoint To)> lines)
    {
        lines.Clear();
        Span<CrestPoint> ends = stackalloc CrestPoint[4];
        foreach ((int a, int b, int c, int d) in Squares)
        {
            if (a < 0 || b < 0 || c < 0 || d < 0)
            {
                continue;
            }
            int count = 0;
            count += Cross(a, b, ref ends[count]) ? 1 : 0;
            count += Cross(b, c, ref ends[count]) ? 1 : 0;
            count += Cross(d, c, ref ends[count]) ? 1 : 0;
            count += count < 4 && Cross(a, d, ref ends[count]) ? 1 : 0;
            for (int end = 0; end + 1 < count; end += 2)
            {
                if (ends[end].Strength > 0.002f || ends[end + 1].Strength > 0.002f)
                {
                    lines.Add((ends[end], ends[end + 1]));
                }
            }
        }
    }

    // Finds where the water between two points has stopped rising.
    private bool Cross(int from, int to, ref CrestPoint crest)
    {
        float rising = _height[from] - _previous[from];
        float risingBeyond = _height[to] - _previous[to];
        if (rising > 0f == risingBeyond > 0f)
        {
            return false;
        }
        float along = rising / (rising - risingBeyond);
        (float x, float y) = Slope(from);
        (float beyondX, float beyondY) = Slope(to);
        float facingX = float.Lerp(x, beyondX, along);
        float facingY = float.Lerp(y, beyondY, along);
        float length = MathF.Sqrt(facingX * facingX + facingY * facingY);
        if (length < 1e-9f)
        {
            return false;
        }
        // A point stands in the middle of its part of the cell.
        crest = new CrestPoint(
            (float.Lerp(Points[from].X, Points[to].X, along) + 0.5f) / Fineness,
            (float.Lerp(Points[from].Y, Points[to].Y, along) + 0.5f) / Fineness,
            facingX / length,
            facingY / length,
            // Troughs stop falling just as crests stop rising. Going by height leaves them out, and lets a crest fade
            // to nothing where waves cancel out.
            Math.Clamp(float.Lerp(_height[from] * Clearance[from], _height[to] * Clearance[to], along) / StrongestAt(from), 0f, 1f),
            float.Lerp(Points[from].Distance, Points[to].Distance, along));
        return true;
    }

    // Which way the water rises more at a point, which on a crest is the way the wave runs: it is still rising ahead and
    // falling behind. The first two sides are across, the others up.
    private (float X, float Y) Slope(int point)
    {
        int side = point * 4;
        return (Rise(_neighbours[side]) - Rise(_neighbours[side + 1]), Rise(_neighbours[side + 2]) - Rise(_neighbours[side + 3]));

        float Rise(int at) => _height[at] - _previous[at];
    }

    internal float Height(int point) => _height[point];

    private void Step()
    {
        const float courant = Speed * _step * Fineness;
        const float pull = courant * courant;
        float drive = Drive(Time);
        float[] next = _previous;
        for (int i = 0; i < _height.Length; i++)
        {
            float height = _height[i];
            int side = i * 4;
            float spread = _height[_neighbours[side]] + _height[_neighbours[side + 1]] + _height[_neighbours[side + 2]] + _height[_neighbours[side + 3]] - 4f * height;
            next[i] = (height + (height - _previous[i]) * _keepSpeed[i] + pull * spread) * _keep[i];
        }
        foreach (int i in _source)
        {
            next[i] += drive;
        }
        _previous = _height;
        _height = next;
        Time += _step;
        for (int i = 0; i < _height.Length; i++)
        {
            ref float shell = ref _shells[(int)(Points[i].Distance / _shellWidth)];
            shell = MathF.Max(shell, Swing(i));
        }
    }

    // How far the water at a point swings, whichever part of the wave is passing: its height and its speed together.
    private float Swing(int point)
    {
        const float perStep = MathF.Tau * Speed / _wavelength * _step;
        float speed = (_height[point] - _previous[point]) / perStep;
        return MathF.Sqrt(_height[point] * _height[point] + speed * speed);
    }

    // A few crests that swell and die away. They are even about their middle, which leaves the water level once they
    // have passed.
    private static float Drive(float time)
    {
        if (time > _burstSeconds)
        {
            return 0f;
        }
        float fromMiddle = time / _burstSeconds - 0.5f;
        float swell = MathF.Cos(MathF.PI * fromMiddle);
        return 0.05f * swell * swell * MathF.Cos(MathF.Tau * _crests * fromMiddle);
    }
}
