namespace TorpediaEcho.Tests;

public sealed class RippleFieldTests
{
    [Test]
    public async Task Ripples_reach_round_a_bend_no_sooner_than_their_speed_allows()
    {
        // Down one arm of an L and along the other, 4 cells wide.
        RippleField field = Field((x, y) => (x is >= 0 and < 4 && y is >= 0 and < 30) || (y is >= 0 and < 4 && x is >= 0 and < 30), 2, 28);
        float before = 0f;
        float after = 0f;
        for (float time = 0f; time < 5f; time += 0.05f)
        {
            field.Advance(time, 100);
            float level = Strongest(field, 27, 2);
            if (time < 1.5f)
            {
                before = MathF.Max(before, level);
            }
            after = MathF.Max(after, level);
        }
        await Assert.That(before).IsLessThan(0.02f * after);
        await Assert.That(after).IsGreaterThan(0.001f);
    }

    [Test]
    public async Task Ripples_bounce_back_off_rock()
    {
        // A closed channel: once the burst has passed a point, only an echo from the far end can bring waves back.
        RippleField field = Field((x, y) => x is >= 0 and < 60 && y is >= 0 and < 2, 30, 1);
        field.Advance(2.1f, 1000);
        float quiet = Strongest(field, 30, 1);
        float echo = 0f;
        for (float time = 2.1f; time < 4.5f; time += 0.05f)
        {
            field.Advance(time, 100);
            echo = MathF.Max(echo, Strongest(field, 30, 1));
        }
        await Assert.That(echo).IsGreaterThan(3f * quiet);
    }

    [Test]
    public async Task Ripples_never_grow_out_of_hand()
    {
        RippleField field = Field((x, y) => x is >= 0 and < 20 && y is >= 0 and < 20, 10, 10);
        field.Advance(1f, 1000);
        float early = Enumerable.Range(0, field.Points.Length).Max(point => MathF.Abs(field.Height(point)));
        field.Advance(40f, 10000);
        float late = Enumerable.Range(0, field.Points.Length).Max(point => MathF.Abs(field.Height(point)));
        await Assert.That(late).IsLessThan(2f * early);
        await Assert.That(Enumerable.Range(0, field.Points.Length).Max(point => field.WaveAt(point).Strength)).IsLessThanOrEqualTo(1f);
    }

    [Test]
    public async Task Soaked_cells_swallow_ripples()
    {
        RippleField open = Field((x, y) => x is >= 0 and < 40 && y is >= 0 and < 2, 1, 1);
        RippleField soaked = Field((x, y) => x is >= 0 and < 40 && y is >= 0 and < 2, 1, 1, (x, _) => x > 5 ? 1f : 0f);
        open.Advance(2f, 1000);
        soaked.Advance(2f, 1000);
        await Assert.That(Strongest(soaked, 35, 1)).IsLessThan(0.05f * Strongest(open, 35, 1));
    }

    [Test]
    public async Task Crests_in_open_water_are_smooth_closed_rings()
    {
        RippleField field = Field((x, y) => x is >= 0 and < 60 && y is >= 0 and < 60, 30, 30);
        // The strongest crest is the middle one, which leaves half way through the burst.
        field.Advance(2f, 1000);
        List<(RippleField.CrestPoint From, RippleField.CrestPoint To)> lines = [];
        field.TraceCrests(lines);
        List<(RippleField.CrestPoint From, RippleField.CrestPoint To)> outer = [.. lines.Where(line => FromMiddle(line.From) is > 14f and < 26f && line.From.Strength > 0.5f)];
        await Assert.That(outer.Count).IsGreaterThan(100);

        // Every end of a line is the end of another one.
        HashSet<(float, float)> once = [];
        foreach (RippleField.CrestPoint end in outer.SelectMany(line => new[] { line.From, line.To }))
        {
            if (!once.Remove((end.X, end.Y)))
            {
                once.Add((end.X, end.Y));
            }
        }
        await Assert.That(once).IsEmpty();

        // The first rings run outwards.
        await Assert.That(outer.All(line => line.From.FacingX * (line.From.X - 30.5f) + line.From.FacingY * (line.From.Y - 30.5f) > 0f)).IsTrue();

        // Along each ring the distance from the middle hardly changes, and never in half-cell steps.
        await Assert.That(outer.Max(line => MathF.Abs(FromMiddle(line.From) - FromMiddle(line.To)))).IsLessThan(0.1f);

        static float FromMiddle(RippleField.CrestPoint point) => MathF.Sqrt((point.X - 30.5f) * (point.X - 30.5f) + (point.Y - 30.5f) * (point.Y - 30.5f));
    }

    [Test]
    public async Task Advance_stops_at_the_step_limit()
    {
        RippleField field = Field((x, y) => x is 0 or 1 && y is 0 or 1, 0, 0);
        field.Advance(10f, 25);
        await Assert.That(field.Time).IsEqualTo(0.25f).Within(0.001f);
    }

    private static RippleField Field(Func<int, int, bool> isOpen, int x, int y, Func<int, int, float>? soak = null) =>
        new(EchoMath.Flood(isOpen, x, y), soak ?? ((_, _) => 0f));

    private static float Strongest(RippleField field, int cellX, int cellY) =>
        Enumerable.Range(0, field.Points.Length)
            .Where(point => field.Points[point].X / RippleField.Fineness == cellX && field.Points[point].Y / RippleField.Fineness == cellY)
            .Max(point => MathF.Abs(field.Height(point)));
}
