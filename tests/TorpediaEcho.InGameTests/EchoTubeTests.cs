using System.Text.RegularExpressions;

namespace TorpediaEcho.InGameTests;

/// <summary>
/// Runs on the test copy's "Echo Cave" world: a titanium ship hanging still beside the mouth, at 2037,2, of an
/// unexplored cave of several chambers, with a crewed and loaded echo tube at cell 36,5.
/// </summary>
[RequiresGame]
[NotInParallel]
[ClassDataSource<GameSession>(Shared = SharedType.PerTestSession)]
public sealed class EchoTubeTests(GameSession game)
{
    [Test]
    [Arguments("40 5", "True", "on top of the hull")]
    [Arguments("40 1", "False Requires location to be Outside", "underneath")]
    [Arguments("51 3", "False Requires location to be Outside", "on a side")]
    [Arguments("0 3", "False Requires Hull", "in open water")]
    public async Task Only_the_top_of_the_hull_takes_a_tube(string cell, string answer, string place)
    {
        await game.Load(GameSession.World);
        Match match = await game.Ask($"echocanbuild {cell}", @"canbuild \S+: (.*)");
        await Assert.That(match.Groups[1].Value).StartsWith(answer).Because(place);
    }

    [Test]
    public async Task One_torpedo_maps_the_whole_cave_and_no_other_and_the_map_survives_a_reload()
    {
        await Start();
        (int cells, int seen, _) = await Cave();
        await Assert.That(cells).IsGreaterThan(3000);
        await Assert.That(seen).IsEqualTo(0);

        await game.Ask("echofire 2038 -2", "fire: at");
        for (int second = 0; second < 30 && (await Cave()).Seen < cells; second++)
        {
            await Task.Delay(1000);
        }
        (_, seen, int othersSeen) = await Cave();
        await Assert.That(seen).IsEqualTo(cells);
        // Notches in the open seabed beside the mouth count as caves of a cell or two.
        await Assert.That(othersSeen).IsLessThan(10).Because("other caves stay hidden");

        await game.Ask("save Echo Cave Run", "saved game");
        await game.Load("Echo Cave Run");
        await Assert.That((await Cave()).Seen).IsEqualTo(cells);
    }

    [Test]
    public async Task A_torpedo_goes_around_its_own_hull()
    {
        await Start();
        Match hull = await game.Ask("echocaves", @"hull (\S+),(\S+) to (\S+),(\S+) ");
        float[] box = [.. hull.Groups.Values.Skip(1).Select(group => float.Parse(group.Value))];
        int launch = game.Mark();
        await game.Ask("echofire 2005 8", "fire: at");
        await game.WaitFor("retired at", launch, 40);
        List<(float X, float Y)> track = game.Track(launch);
        await Assert.That(track.Count).IsGreaterThan(3);
        await Assert.That(track[^1].Y).IsLessThan(box[1]).Because("it got below the hull");
        // The first place is the muzzle, on the hull's own edge.
        foreach ((float x, float y) in track.Skip(1))
        {
            await Assert.That(x > box[0] && x < box[2] && y > box[1] && y < box[3]).IsFalse().Because($"{x},{y} is inside the hull");
        }
    }

    [Test]
    public async Task A_torpedo_runs_silent_and_bursts_once_where_it_hits_rock()
    {
        await Start();
        await game.Ask("timescale 1", "timescale 1");
        int launch = game.Mark();
        await game.Ask("echofire 2038 -2", "fire: at");
        // Beyond the ship's sight, on the torpedo's way: unseen until the burst.
        const string ahead = "echofog 2036 4 1";
        string before = (await game.Ask(ahead, @"unseen=(\d+)")).Groups[1].Value;
        await game.WaitFor(@"track 2(02[6-9]|030)\.", launch, 20);
        await Assert.That((await game.Ask(ahead, @"unseen=(\d+)")).Groups[1].Value).IsEqualTo(before);
        await Assert.That(int.Parse(before)).IsGreaterThan(0);
        await game.WaitFor("retired at .*blocked=True", launch, 20);
        await Task.Delay(1000);
        await Assert.That(int.Parse((await game.Ask(ahead, @"unseen=(\d+)")).Groups[1].Value)).IsEqualTo(0);
        await Assert.That(game.Count("burst at", launch)).IsEqualTo(1);
    }

    [Test]
    public async Task An_empty_tube_does_not_fire()
    {
        await Start();
        for (int loaded = int.Parse((await game.Ask("echostate", @"loaded=(\d+)")).Groups[1].Value); loaded > 0; loaded--)
        {
            await game.Ask("echofire 2038 -2", "fire: at");
        }
        await game.Ask("echofire 2038 -2", "fire: cannot fire .*loaded=0");
    }

    [Test]
    public async Task The_test_ship_stays_level_dry_and_unstrained()
    {
        await Start();
        float before = await Depth();
        await Task.Delay(5000);
        await Assert.That(await Depth()).IsEqualTo(before).Within(1.5f);
    }

    private async Task Start()
    {
        await game.Load(GameSession.World);
        await game.Ask("timescale 4", "timescale 4");
        await game.WaitForTube("canFire=True");
    }

    private async Task<(int Cells, int Seen, int OthersSeen)> Cave()
    {
        Match match = await game.Ask("echocave 2037 0", @"cells=(\d+) seen=(\d+) others=\d+ othersSeen=(\d+)");
        return (int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value));
    }

    // Only matches while no water is aboard and no hull piece is strained or damaged.
    private async Task<float> Depth() => float.Parse((await game.Ask("echohull", @"hull: y=(\S+) .*water=0\.00 .*strain: *$")).Groups[1].Value);
}
