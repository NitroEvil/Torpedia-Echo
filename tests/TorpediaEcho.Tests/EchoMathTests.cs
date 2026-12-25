namespace TorpediaEcho.Tests;

public sealed class EchoMathTests
{
    private static readonly (float X, float Y) _hullMin = (0f, 0f);

    private static readonly (float X, float Y) _hullMax = (20f, 10f);

    [Test]
    [Arguments(0f, 1f, 0.5f, 0.5f)]
    [Arguments(0f, 0.2f, 0.5f, 0.2f)]
    [Arguments(0f, -1f, 0.5f, -0.5f)]
    [Arguments(3f, -3f, 0.5f, 0.28318f)]
    public async Task Turn_goes_the_short_way_round_no_further_than_allowed(float heading, float bearing, float maxTurn, float expected)
    {
        await Assert.That(EchoMath.Turn(heading, bearing, maxTurn)).IsEqualTo(expected).Within(0.001f);
    }

    [Test]
    public async Task Route_goes_straight_to_an_aim_the_hull_is_not_in_front_of()
    {
        await Assert.That(EchoMath.Route((15f, 11f), (40f, 30f), _hullMin, _hullMax, 100f)).IsEquivalentTo([(40f, 30f)], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(5f, -4f)]
    [Arguments(15f, 24f)]
    public async Task Route_to_an_aim_close_under_the_hull_goes_up_and_around_the_nearer_end(float aimX, float sideX)
    {
        await Assert.That(EchoMath.Route((15f, 11f), (aimX, -8f), _hullMin, _hullMax, 100f))
            .IsEquivalentTo([(15f, 14f), (sideX, 14f), (sideX, -4f), (aimX, -8f)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Route_never_crosses_the_hull_after_the_climb()
    {
        for (int degrees = 0; degrees < 360; degrees += 5)
        {
            (float sin, float cos) = MathF.SinCos(float.DegreesToRadians(degrees));
            List<(float X, float Y)> route = EchoMath.Route((15f, 8f), (10f + 60f * cos, 5f + 60f * sin), _hullMin, _hullMax, 100f);
            for (int i = 1; i < route.Count; i++)
            {
                await Assert.That(EchoMath.Crosses(route[i - 1], route[i], _hullMin, _hullMax)).IsFalse().Because($"leg {i} at {degrees} degrees");
            }
        }
    }

    [Test]
    public async Task Route_stays_under_the_surface()
    {
        List<(float X, float Y)> route = EchoMath.Route((15f, 11f), (5f, -50f), _hullMin, _hullMax, 13f);
        await Assert.That(route.Max(point => point.Y)).IsEqualTo(12f);
    }

    [Test]
    public async Task Flood_goes_round_bends_and_stops_at_rock()
    {
        string[] map =
        [
            "..#..",
            ".##..",
            "...#.",
        ];
        List<(int X, int Y, float Distance)> cells = EchoMath.Flood((x, y) => y >= 0 && y < 3 && x >= 0 && x < 5 && map[y][x] == '.', 1, 0);
        await Assert.That(cells.Select(cell => (cell.X, cell.Y))).IsEquivalentTo([(1, 0), (0, 0), (0, 1), (0, 2), (1, 2), (2, 2)], CollectionOrdering.Matching);
        await Assert.That(cells[^1].Distance).IsEqualTo(5f);
    }

    [Test]
    public async Task Flood_cuts_open_corners_but_not_rock_ones()
    {
        await Assert.That(EchoMath.Flood((x, y) => x is 0 or 1 && y is 0 or 1, 0, 0)[^1].Distance).IsEqualTo(1.4142f);
        await Assert.That(EchoMath.Flood((x, y) => (x, y) is (0, 0) or (1, 1), 0, 0).Count).IsEqualTo(1);
    }

    [Test]
    public async Task Flood_from_rock_finds_nothing()
    {
        await Assert.That(EchoMath.Flood((_, _) => false, 0, 0)).IsEmpty();
    }
}
