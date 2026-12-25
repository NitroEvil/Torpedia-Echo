using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using Torpedia;
using Torpedia.Rendering;
using Torpedia.Rendering.Lighting;
using Torpedia.Ui;
using Torpedia.Util;
using Color = Torpedia.Util.Color;

namespace TorpediaEcho;

/// <summary>
/// The sonar burst an echo torpedo sets off where its run ends. Ripples run from there through the water close by and
/// all of any cave that opens into it. The fog lifts as they pass, and the rock they strike lights up.
/// </summary>
internal sealed class SonarBurst
{
    // How far a burst reaches in open water, and so how near a cave's mouth it has to be to enter it.
    private const float _openReach = 12f;

    // How far into the rock around the water the fog lifts, as far as the game lifts it for a diver.
    private const int _rockDepth = 2;

    // How long the ripples stay clear at a place, and how long its walls stay lit.
    private const float _rippleSeconds = 5f;

    private const float _glowSeconds = 40f;

    private const float _lampSpacing = 1.8f;

    private const float _strikeSpacing = 9f;

    private const int _maxStepsPerFrame = 25;

    private static readonly float4 _rim = new(0.55f, 1f, 0.92f, 1f);

    private static readonly uint _lampColour = ColorHelper.ToPackedAbgr(new float4(0.5f, 1f, 0.88f, 1f));

    private static readonly Color _crest = new(0.8f, 1f, 0.96f);

    private static readonly ShockwavePool _shockwaves = (ShockwavePool)AccessTools.Field(typeof(ShockwaveStager), "Pool").GetValue(null)!;

    private static readonly List<SonarBurst> _bursts = [];

    // Written on the main thread before the game queues a fog sweep, read by that sweep on its worker thread.
    private static readonly List<(int X, int Y)> _toLift = [];

    private readonly VisibilityMap _map;

    private readonly float2 _centre;

    private readonly double _start;

    private readonly List<(int X, int Y, float Distance)> _cells;

    private readonly RippleField _field;

    private readonly List<(RippleField.CrestPoint From, RippleField.CrestPoint To)> _crests = [];

    // Lit places on the walls: where, how far along, and the ripple point beside them.
    private readonly List<(float2 Position, float Distance, int Point)> _lamps = [];

    // Walls that send out a shockwave as the first ripple strikes them, nearest first.
    private readonly Queue<(float2 Position, float Distance)> _strikes = [];

    // How many cells, nearest first, have been handed to the fog.
    private int _lifted;

    private SonarBurst(VisibilityMap map, float2 centre, List<(int X, int Y, float Distance)> cells)
    {
        _map = map;
        _centre = centre;
        _start = GameTime.ElapsedTime;
        _cells = cells;
        _field = new RippleField(cells, (x, y) => SeaCells.IsCave(x, y) ? 0f : Math.Clamp((DistanceTo(x, y, centre) - _openReach + 5f) / 5f, 0f, 1f));
        float2? lastStrike = null;
        for (int i = 0; i < cells.Count; i++)
        {
            (int x, int y, float distance) = cells[i];
            foreach ((int dx, int dy) in EchoMath.Sides)
            {
                // Just off the wall, so the rock does not shade its own light.
                float2 position = new(x + 0.5f + dx * 0.2f, y + 0.5f + dy * 0.2f);
                if (!SeaCells.IsBlocked(x + dx, y + dy) || _lamps.Exists(lamp => Near(lamp.Position, position, _lampSpacing)))
                {
                    continue;
                }
                _lamps.Add((position, distance, i * RippleField.Fineness * RippleField.Fineness));
                if (distance > 3f && (lastStrike is not { } last || !Near(last, position, _strikeSpacing)))
                {
                    _strikes.Enqueue((position, distance));
                    lastStrike = position;
                }
            }
        }
    }

    /// <summary>
    /// Sets off a burst at a point in open water.
    /// </summary>
    internal static void SetOff(float2 centre)
    {
        if (VisibilitySystem.Map is not { } map)
        {
            return;
        }
        int x = (int)MathF.Floor(centre.X);
        int y = (int)MathF.Floor(centre.Y);
        List<(int X, int Y, float Distance)> cells = EchoMath.Flood((cellX, cellY) => SeaCells.IsCave(cellX, cellY) || (DistanceTo(cellX, cellY, centre) < _openReach && cellY < GameManager.SurfacePosition && !SeaCells.IsBlocked(cellX, cellY)), x, y);
        if (cells.Count == 0)
        {
            return;
        }
        // A new burst takes over from an earlier one in the same water, whose cells it covers again.
        HashSet<(int, int)> area = [.. cells.Select(cell => (cell.X, cell.Y))];
        _bursts.RemoveAll(burst => area.Contains((burst._cells[^1].X, burst._cells[^1].Y)));
        _bursts.Add(new SonarBurst(map, centre, cells));
        float now = GameTime.UnscaledAnimationTime;
        _shockwaves.Add(centre, now, new ShockwaveWave(16f, 0.9f, 2f, 40f, 0.7f, _rim));
        _shockwaves.Add(centre, now, new ShockwaveWave(24f, 1.3f, 4f, 30f, 0f, float4.Zero));
    }

    /// <summary>
    /// Collects the cells the ripples have reached since the last fog sweep, for <see cref="LiftFog"/>.
    /// </summary>
    internal static void Collect()
    {
        _toLift.Clear();
        foreach (SonarBurst burst in _bursts)
        {
            for (; burst._map == VisibilitySystem.Map && burst._lifted < burst._cells.Count && burst._cells[burst._lifted].Distance <= burst._field.Front; burst._lifted++)
            {
                _toLift.Add((burst._cells[burst._lifted].X, burst._cells[burst._lifted].Y));
            }
        }
    }

    /// <summary>
    /// Shows the collected cells and the rock around them to the fog sweep in progress, which marks them explored
    /// afterwards. <paramref name="include"/> widens the area the sweep reports as changed.
    /// </summary>
    internal static void LiftFog(Action<int, int> include)
    {
        foreach ((int x, int y) in _toLift)
        {
            (int mapX, int mapY) = VisibilitySystem.Map.WorldToIndex(x, y);
            include(mapX, mapY);
            for (int nearY = y - _rockDepth; nearY <= y + _rockDepth; nearY++)
            {
                for (int nearX = x - _rockDepth; nearX <= x + _rockDepth; nearX++)
                {
                    if ((nearX == x && nearY == y) || SeaCells.IsBlocked(nearX, nearY))
                    {
                        Show(nearX, nearY);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Runs the ripples on to the present and draws them.
    /// </summary>
    internal static void Draw(ImDrawListPtr drawList)
    {
        _bursts.RemoveAll(burst => burst._map != VisibilitySystem.Map || (burst._lifted == burst._cells.Count && burst._field.Front > burst._cells[^1].Distance && burst.SinceReached(burst._cells[^1].Distance) > _glowSeconds));
        foreach (SonarBurst burst in _bursts)
        {
            burst._field.Advance((float)(GameTime.ElapsedTime - burst._start), _maxStepsPerFrame);
            for (; burst._strikes.TryPeek(out (float2 Position, float Distance) strike) && strike.Distance <= burst._field.Front; burst._strikes.Dequeue())
            {
                _shockwaves.Add(strike.Position, GameTime.UnscaledAnimationTime, new ShockwaveWave(6f, 0.6f, 1.2f, 18f, 0.3f, _rim));
            }
            burst.DrawRipples(drawList);
        }
    }

    /// <summary>
    /// Adds the burst's flash and the walls it has struck to the lights of the scene.
    /// </summary>
    internal static void Light(Light2DSystem lights, int frame, floatRect camera, int tilesX, int tilesY)
    {
        foreach (SonarBurst burst in _bursts)
        {
            float flash = MathF.Exp(-burst._field.Time / 0.35f);
            Lamp(burst._centre, 24f, 5f * flash);
            foreach ((float2 position, float distance, int point) in burst._lamps)
            {
                float since = burst.SinceReached(distance);
                if (since <= 0f)
                {
                    break;
                }
                (float strength, float phase) = burst._field.WaveAt(point);
                float struck = strength * MathF.Max(phase, 0f) * MathF.Exp(-since / 2.5f);
                Lamp(position, 8f, 1.6f * struck + 0.4f * Math.Clamp(1f - since / _glowSeconds, 0f, 1f));
            }
        }

        void Lamp(float2 position, float range, float power)
        {
            if (power > 0.02f && LightStaging.Intersects(position, range, 0f, 360f, camera))
            {
                lights.TryAppendVisible(frame, LightStaging.BuildInstance(position, range, power, _lampColour, 0.2f, 0f, 0f, 360f, camera, tilesX, tilesY));
            }
        }
    }

    private float SinceReached(float distance) => (_field.Front - distance) / RippleField.Speed;

    // Draws each crest as a ribbon: a bright line, whose front edge fades over one pixel to stay crisp at any zoom, with
    // a glowing body trailing behind it.
    private void DrawRipples(ImDrawListPtr drawList)
    {
        if (SinceReached(_cells[^1].Distance) > _rippleSeconds)
        {
            return;
        }
        _field.TraceCrests(_crests);
        float cell = WorldDraw.WorldToScreen(new float2(1f, 0f)).X - WorldDraw.WorldToScreen(float2.Zero).X;
        float core = Math.Clamp(cell * 0.06f, 0.75f, 3f);
        // From behind the crest to ahead of it.
        ReadOnlySpan<float> offsets = [-2.4f * cell, -1.1f * cell, -0.4f * cell - core, -core, core, core + 1f, core + 1f + 0.4f * cell];
        ReadOnlySpan<float> alphas = [0f, 0.17f, 0.42f, 1f, 1f, 0.1f, 0f];
        float2 white = ImGui.GetFontTexUvWhitePixel();
        foreach ((RippleField.CrestPoint from, RippleField.CrestPoint to) in _crests)
        {
            float2 start = WorldDraw.WorldToScreen(new float2(from.X, from.Y));
            if (!WorldDraw.IsOnScreen(start))
            {
                continue;
            }
            float2 end = WorldDraw.WorldToScreen(new float2(to.X, to.Y));
            float startStrength = Fade(from);
            float endStrength = Fade(to);
            PrimWriter writer = new(drawList, (offsets.Length - 1) * 6, offsets.Length * 2);
            ushort first = (ushort)writer.Next;
            for (int row = 0; row < offsets.Length; row++)
            {
                // The screen counts down from the top, the world up from the bottom.
                writer.Vertex(new float2(start.X + from.FacingX * offsets[row], start.Y - from.FacingY * offsets[row]), white, _crest.WithAlpha(alphas[row] * startStrength));
                writer.Vertex(new float2(end.X + to.FacingX * offsets[row], end.Y - to.FacingY * offsets[row]), white, _crest.WithAlpha(alphas[row] * endStrength));
                if (row > 0)
                {
                    foreach (int corner in (ReadOnlySpan<int>)[-2, -1, 1, -2, 1, 0])
                    {
                        writer.Index((ushort)(first + row * 2 + corner));
                    }
                }
            }
            writer.Done();
        }
    }

    // Weaker waves keep more than their share of brightness, so that echoes off the walls can be followed.
    private float Fade(RippleField.CrestPoint crest)
    {
        float left = Math.Clamp(1f - SinceReached(crest.Distance) / _rippleSeconds, 0f, 1f);
        return MathF.Pow(crest.Strength, 0.7f) * left;
    }

    private static float DistanceTo(int x, int y, float2 from) => MathF.Sqrt((x + 0.5f - from.X) * (x + 0.5f - from.X) + (y + 0.5f - from.Y) * (y + 0.5f - from.Y));

    private static bool Near(float2 a, float2 b, float distance) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) < distance * distance;

    private static void Show(int x, int y)
    {
        VisibilityMap map = VisibilitySystem.Map;
        (int mapX, int mapY) = map.WorldToIndex(x, y);
        for (int offsetY = 0; offsetY < VisibilityMap.RESOLUTION; offsetY++)
        {
            for (int offsetX = 0; offsetX < VisibilityMap.RESOLUTION; offsetX++)
            {
                map.Set(mapX + offsetX, mapY + offsetY, VisibilityMap.VISIBLE);
            }
        }
    }
}
