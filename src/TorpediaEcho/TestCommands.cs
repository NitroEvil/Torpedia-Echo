#if DEBUG
using System.Linq.Expressions;
using System.Reflection;
using Brutal.ImGuiApi.Abstractions;
using Brutal.Numerics;
using Torpedia;
using Torpedia.App;
using Torpedia.Commands;
using Torpedia.Util;

namespace TorpediaEcho;

/// <summary>
/// Console commands the in-game tests drive the game with.
/// </summary>
internal static class TestCommands
{
    private const string _tubeDef = "Echo.Tube";

    // A command of the game's own that it leaves out of its console.
    private const string _moveVessel = "subat";

    private static Submarine Vessel => GameManager.PlayerSubmarine;

    private static EchoTube? Tube => Vessel.Devices.OfType<EchoTube>().FirstOrDefault();

    internal static void Say(string text) => Brutal.Logging.DefaultCategory.Log.Info("echo test: " + text, nameof(Say), nameof(TestCommands), 0);

    internal static string At(float2 position) => FormattableString.Invariant($"{position.X:0.0},{position.Y:0.0}");

    internal static void Register(object owner)
    {
        foreach (MethodInfo method in typeof(Director).Assembly.GetTypes().Where(type => type.Namespace == "Torpedia").Append(typeof(TestCommands)).SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)))
        {
            if (method.GetCustomAttribute<TerminalActionAttribute>() is { } action && (method.DeclaringType == typeof(TestCommands) || action.CommandName == _moveVessel))
            {
                Type type = Expression.GetDelegateType([.. method.GetParameters().Select(parameter => parameter.ParameterType), typeof(void)]);
                GameConsole.Terminal.Register(method.CreateDelegate(type), owner);
            }
        }
    }

    [TerminalAction("echocanbuild", "whether the build tool accepts an echo tube at a vessel cell: echocanbuild <x> <y>")]
    private static void CanBuild(int x, int y)
    {
        BuildResult result = CursorManager.CanBuildAt(Find<StructureDef>(_tubeDef), Vessel, new LocalGridCoord(in x, in y));
        Say($"canbuild {x},{y}: {result.CanBuild} {result.Message}");
    }

    [TerminalAction("echobuild", "put a finished echo tube at a vessel cell if the build tool accepts it there: echobuild <x> <y>")]
    private static void Build(int x, int y)
    {
        StructureDef def = Find<StructureDef>(_tubeDef);
        LocalGridCoord cell = new(in x, in y);
        BuildResult result = CursorManager.CanBuildAt(def, Vessel, cell);
        if (!result.CanBuild)
        {
            Say($"build {x},{y}: refused {result.Message}");
            return;
        }
        Structure tube = ThingCreator.CreateInstantly(Vessel, cell, def, 0f, new float2(1f, 1f));
        (tube as NetworkedThing)?.UpdateNetworkThingConnection(addingConnection: true);
        Say($"build {x},{y}: built {tube}");
    }

    [TerminalAction("echoload", "put one echo torpedo straight into the tube")]
    private static void Load()
    {
        if (Tube is not { } tube)
        {
            Say("load: no tube");
            return;
        }
        Item torpedo = ThingCreator.Create(Vessel, tube.LocalGridCoord, Find<ItemDef>("Echo.Torpedo"));
        Say($"load: {tube.SetInStorage(torpedo)} " + Describe(tube));
    }

    [TerminalAction("echoman", "send the first living sailor to operate the tube")]
    private static void Man()
    {
        if (Tube is not { } tube)
        {
            Say("man: no tube");
            return;
        }
        if (Vessel.Crew.FirstOrDefault(human => !human.IsDead) is not { } sailor)
        {
            Say("man: nobody aboard");
            return;
        }
        tube.StartOperating(sailor);
        Say("man: " + sailor.DisplayName);
    }

    [TerminalAction("echofire", "fire the tube at a world point, if it could fire by its own rule: echofire <x> <y>")]
    private static void Fire(float x, float y)
    {
        if (Tube is not { CanFire: true } tube)
        {
            Say("fire: cannot fire " + (Tube is { } idle ? Describe(idle) : "no tube"));
            return;
        }
        tube.FireAt(new float2(x, y));
        Say($"fire: at {x},{y} " + Describe(tube));
    }

    [TerminalAction("echostate", "the tube and the echo torpedoes in flight")]
    private static void State()
    {
        Say("state: " + (Tube is { } tube ? Describe(tube) : "no tube") + $" t={GameTime.ElapsedTime:0.0}");
        foreach (EchoProjectile probe in Projectile.AliveProjectiles.OfType<EchoProjectile>())
        {
            Say($"  probe at {At(probe.Transform.Position)} speed={probe.VelocityMagnitude:0.0} lived={probe.TimeLived:0.0} inWater={probe.IsInWater}");
        }
    }

    [TerminalAction("echofog", "count the fog cells in a box of world cells: echofog <x> <y> <halfSize>")]
    private static void Fog(int x, int y, int halfSize)
    {
        VisibilityMap map = VisibilitySystem.Map;
        int[] counts = new int[3];
        (int minX, int minY) = map.WorldToIndex(x - halfSize, y - halfSize);
        (int maxX, int maxY) = map.WorldToIndex(x + halfSize, y + halfSize);
        for (int mapY = minY; mapY <= maxY; mapY++)
        {
            for (int mapX = minX; mapX <= maxX; mapX++)
            {
                if (map.InBounds(mapX, mapY))
                {
                    counts[map.Get(mapX, mapY)]++;
                }
            }
        }
        Say($"fog {x},{y} +-{halfSize}: unseen={counts[VisibilityMap.UNSEEN]} explored={counts[VisibilityMap.EXPLORED]} visible={counts[VisibilityMap.VISIBLE]}");
    }

    [TerminalAction("echocave", "how much of the cave joined to a cell, and of all other caves, has been seen: echocave <x> <y>")]
    private static void Cave(int x, int y)
    {
        HashSet<(int, int)> joined = [.. EchoMath.Flood(SeaCells.IsCave, x, y).Select(cell => (cell.X, cell.Y))];
        TerrainManager terrain = TerrainManager.Instance;
        int seen = 0, others = 0, othersSeen = 0;
        for (int i = 0; i < terrain.WorldArray.Length; i++)
        {
            if (!SeaCells.IsCave(i % terrain.WorldWidth, i / terrain.WorldWidth + terrain.WorldMinY))
            {
                continue;
            }
            (int X, int Y) cell = (i % terrain.WorldWidth, i / terrain.WorldWidth + terrain.WorldMinY);
            (int mapX, int mapY) = VisibilitySystem.Map.WorldToIndex(cell.X, cell.Y);
            int isSeen = VisibilitySystem.Map.Get(mapX, mapY) == VisibilityMap.UNSEEN ? 0 : 1;
            if (joined.Contains(cell))
            {
                seen += isSeen;
            }
            else
            {
                others++;
                othersSeen += isSeen;
            }
        }
        Say($"cave {x},{y}: cells={joined.Count} seen={seen} others={others} othersSeen={othersSeen} x={joined.Min(cell => cell.Item1)}..{joined.Max(cell => cell.Item1)} y={joined.Min(cell => cell.Item2)}..{joined.Max(cell => cell.Item2)}");
    }

    [TerminalAction("echoput", "put a finished structure on the vessel: echoput <def> <x> <y>")]
    private static void Put(string def, int x, int y)
    {
        Structure? structure = ThingCreator.CreateInstantly(Vessel, new LocalGridCoord(in x, in y), Find<StructureDef>(def), 0f, new float2(1f, 1f));
        (structure as NetworkedThing)?.UpdateNetworkThingConnection(addingConnection: true);
        Say($"put {def} {x},{y}: {structure is not null}");
    }

    [TerminalAction("echotrim", "set every ballast tank, powered or not, to share what makes the vessel float neutral where it is, and charge its batteries")]
    private static void Trim()
    {
        float share = (Vessel.CurrentBallastWaterWeight + Vessel.BuoyancyForce) / Vessel.BuoyancyTanks.Count;
        foreach (BuoyancyTank tank in Vessel.BuoyancyTanks)
        {
            tank.ForceSetWaterWeight(share);
        }
        foreach (Battery battery in Vessel.Devices.OfType<Battery>())
        {
            battery.SetCharge(battery.MaxCharge);
        }
        Say($"trim: {Vessel.BuoyancyTanks.Count} tanks at {share:0.0}");
    }

    [TerminalAction("echohull", "the vessel's depth, weights, ballast and water aboard")]
    private static void Hull() =>
        Say(FormattableString.Invariant($"hull: y={Vessel.WorldPosition.Y:0.0} v={Vessel.VerticalSpeed:0.00} mass={Vessel.Mass:0.0} air={Vessel.DisplacementByAir:0.0} blocks={Vessel.DisplacementByBlocks:0.0} net={Vessel.BuoyancyForce:0.0} tanks={Vessel.CurrentBallastWaterWeight:0.0} of +-{Vessel.MaxBallastWaterWeight:0.0} water={Vessel.TotalWater:0.00} rated={Vessel.HullRatedDepth:0} strain: {string.Join(" ", Vessel.HullPieces.OfType<StructuralHull>().Where(piece => piece.PressureRatio > 0.8f || piece.Damage > 0.01f).Select(piece => FormattableString.Invariant($"{piece.DefId}@{piece.LocalGridCoord.X},{piece.LocalGridCoord.Y}={piece.PressureRatio:0.00}/{piece.Damage:0.00}")))}"));

    [TerminalAction("echocaves", "where the vessel and the surface are, and the open cave cells nearest the vessel, each with its fog state")]
    private static void Caves()
    {
        if (VisibilitySystem.Map is null)
        {
            Say("caves: the level is not ready");
            return;
        }
        TerrainManager terrain = TerrainManager.Instance;
        WorldPosition vessel = Vessel.WorldPosition;
        Bounds hull = Vessel.WorldSpaceBounds;
        Say(FormattableString.Invariant($"caves: vessel at {vessel.X:0.0},{vessel.Y:0.0} hull {hull.Min.X:0.0},{hull.Min.Y:0.0} to {hull.Max.X:0.0},{hull.Max.Y:0.0} surface y={GameManager.SurfacePosition:0.0} world width={terrain.WorldWidth} minY={terrain.WorldMinY}"));
        List<(int X, int Y)> cells = [];
        for (int i = 0; i < terrain.WorldArray.Length; i++)
        {
            if (terrain.WorldArray[i].Type == VoxelType.Cave)
            {
                cells.Add((i % terrain.WorldWidth, i / terrain.WorldWidth + terrain.WorldMinY));
            }
        }
        Say($"caves: {cells.Count} cave cells");
        // One cell per 20-cell column band, so the list names separate caves and not one cave many times.
        foreach ((int x, int y) in cells.OrderBy(cell => Math.Abs(cell.X - vessel.X) + Math.Abs(cell.Y - vessel.Y)).DistinctBy(cell => cell.X / 20).Take(8))
        {
            (int mapX, int mapY) = VisibilitySystem.Map.WorldToIndex(x, y);
            Say($"  cave cell {x},{y} fog={VisibilitySystem.Map.Get(mapX, mapY)}");
        }
    }

    private static T Find<T>(string id) where T : ThingDef => (T)GameBoot.Defs.Find<ThingDef>(id);

    private static string Describe(EchoTube tube) =>
        $"tube cell={tube.LocalGridCoord.X},{tube.LocalGridCoord.Y} muzzle={At(tube.BarrelPositionSafe)} loaded={tube.Loaded?.Quantity ?? 0} operated={tube.IsOperated} powered={tube.IsOnAndPowered} canFire={tube.CanFire}";
}
#endif
