namespace TorpediaEcho.InGameTests;

/// <summary>
/// Makes the "Echo Cave" world the other tests load, in the sea of "Tweakz Wreck Test": a titanium ship with a wired,
/// crewed and loaded echo tube on top, hanging at neutral beside the cave mouth at 2037,2.
/// </summary>
[RequiresGame]
[NotInParallel]
[ClassDataSource<GameSession>(Shared = SharedType.PerTestSession)]
public sealed class TestWorld(GameSession game)
{
    /// <summary>
    /// Replaces the world the other tests load, so run it alone.
    /// </summary>
    [Test]
    [Explicit]
    public async Task Make_the_Echo_Cave_world()
    {
        await game.Load("Tweakz Wreck Test");
        await game.Ask("paused on", "paused$");
        await game.Ask("testvessel TitaniumBallastTank,WoodHelm,BatteryMedium,SteamGenerator,StowPoint,LifeRaftLauncher", "placed 6/6");
        // The ship is in place a moment after the game says so.
        await Task.Delay(1000);

        await Put("TitaniumBallastTank", 25, 2);
        await Put("TitaniumBallastTank", 30, 2);
        await game.Ask("echobuild 36 5", "build 36,5: built");
        for (int x = 9; x <= 36; x++)
        {
            await Put("Cable", x, 2);
        }
        for (int y = 3; y <= 5; y++)
        {
            await Put("Cable", 36, y);
        }
        for (int y = 2; y <= 4; y++)
        {
            await Put("Ladder", 35, y);
        }
        for (int loaded = 1; loaded <= 3; loaded++)
        {
            await game.Ask("echoload", $"load: True .*loaded={loaded} ");
        }

        await game.Ask("subat 1965 11", "subat: Test Vessel at 1965,11");
        await game.Ask("echotrim", "trim: 3 tanks");
        await game.Ask("echoman", @"man: (?!no)");
        await game.Ask("paused off", "unpaused");
        // The weight to balance changes while the ship settles and its sailor takes their seat.
        await Task.Delay(1000);
        await game.Ask("echotrim", "trim: 3 tanks");
        await Task.Delay(12000);
        await game.Ask("echotrim", "trim: 3 tanks");
        await game.WaitForTube("loaded=3 .*canFire=True");
        await game.Ask($"save {GameSession.World}", $"saved game '{GameSession.World.ToLowerInvariant()}'");
    }

    private Task Put(string def, int x, int y) => game.Ask($"echoput {def} {x} {y}", $"put {def} {x},{y}: True");
}
