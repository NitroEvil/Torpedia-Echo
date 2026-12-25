using System.Linq.Expressions;
using System.Reflection;
using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Abstractions;
using Brutal.Numerics;
using HarmonyLib;
using Torpedia;
using Torpedia.App;
using Torpedia.Commands;
using Torpedia.Util;
using TorpediaEcho;
using TorpediaML;

namespace EchoKit;

/// <summary>
/// Registers the kit's own commands and the game's director commands the tests use, which the game leaves out of its
/// console.
/// </summary>
public sealed class EchoKitMod : ITorpediaMod
{
    private static readonly string[] _directorCommands = ["subat", "layout", "ballast", "camzoom"];

    public void OnLoad(ModContext context)
    {
        foreach (MethodInfo method in typeof(KitCommands).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Concat(
            typeof(Director).Assembly.GetTypes().Where(type => type.Namespace == "Torpedia").SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic))))
        {
            if (method.GetCustomAttribute<TerminalActionAttribute>() is { } action && (method.DeclaringType == typeof(KitCommands) || _directorCommands.Contains(action.CommandName)))
            {
                Type type = Expression.GetDelegateType([.. method.GetParameters().Select(parameter => parameter.ParameterType), typeof(void)]);
                GameConsole.Terminal.Register(method.CreateDelegate(type), this);
            }
        }
        context.Harmony.PatchAll(typeof(EchoKitMod).Assembly);
    }
}

internal static class KitCommands
{
    private const string _tubeDef = "Echo.Tube";

    internal static int OverlayFrames;

    private static Submarine Vessel => GameManager.PlayerSubmarine;

    private static EchoTube? Tube => Vessel.Devices.OfType<EchoTube>().FirstOrDefault();

    internal static void Say(string text) => Brutal.Logging.DefaultCategory.Log.Info("echokit: " + text, "Kit", "EchoKit", 0);

    internal static string At(float2 position) => FormattableString.Invariant($"{position.X:0.0},{position.Y:0.0}");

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

    [TerminalAction("echoorder", "give the tube the Fire order as its right-click row does, which starts aiming")]
    private static void Order()
    {
        if (Tube is not { } tube)
        {
            Say("order: no tube");
            return;
        }
        Say($"order: {tube.OnInteraction(new InteractionObject(Interaction.Fire, tube, GameStrings.Reload), true).State}");
    }

    [TerminalAction("echobutton", "press or release a mouse button where the cursor is: echobutton left|right down|up")]
    private static void Button(string button, string way)
    {
        ImGui.GetIO().AddMouseButtonEvent(button == "left" ? 0 : 1, way == "down");
        WorldPosition cursor = CursorManager.CursorWorldPosition;
        Say($"button: {button} {way} cursor at {At(new float2(cursor.X, cursor.Y))} overUi={ImGui.GetIO().WantCaptureMouse} pointer={ImGui.GetMouseCursor()} aiming={EchoAim.HasMouse} worldClicks={Cursor.AllowMouseInput} mouse={ImGui.GetIO().MousePos} icon={Game.Instance.ImGuiManager.TargetReticleIcon.IsValid}");
    }

    [TerminalAction("echostate", "the tube, the echo torpedoes in flight and how often the overlays were drawn")]
    private static void State()
    {
        Say("state: " + (Tube is { } tube ? Describe(tube) : "no tube") + $" overlayFrames={OverlayFrames} t={GameTime.ElapsedTime:0.0}");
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

    [TerminalAction("echomouths", "each cave with its size, its span and the places where it opens into other water")]
    private static void Mouths()
    {
        TerrainManager terrain = TerrainManager.Instance;
        HashSet<(int, int)> done = [];
        for (int i = 0; i < terrain.WorldArray.Length; i++)
        {
            (int x, int y) = (i % terrain.WorldWidth, i / terrain.WorldWidth + terrain.WorldMinY);
            if (!SeaCells.IsCave(x, y) || done.Contains((x, y)))
            {
                continue;
            }
            List<(int X, int Y, float Distance)> cells = EchoMath.Flood(SeaCells.IsCave, x, y);
            done.UnionWith(cells.Select(cell => (cell.X, cell.Y)));
            IEnumerable<string> mouths = cells
                .Where(cell => EchoMath.Sides.Any(side => !SeaCells.IsCave(cell.X + side.X, cell.Y + side.Y) && !SeaCells.IsBlocked(cell.X + side.X, cell.Y + side.Y)))
                .DistinctBy(cell => (cell.X / 8, cell.Y / 8))
                .Select(cell => $"{cell.X},{cell.Y} open to y={Enumerable.Range(0, 400).TakeWhile(up => !SeaCells.IsBlocked(cell.X, cell.Y + up)).Last() + cell.Y}");
            Say($"mouths: cells={cells.Count} x={cells.Min(cell => cell.X)}..{cells.Max(cell => cell.X)} y={cells.Min(cell => cell.Y)}..{cells.Max(cell => cell.Y)} mouths: {string.Join("; ", mouths)}");
        }
    }

    [TerminalAction("echolook", "point the camera at a world position: echolook <x> <y>")]
    private static void Look(float x, float y) => CameraController.SetCameraPosition(new float2(x, y));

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

    [TerminalAction("echoshot", "save a screenshot: echoshot <absolute path>", ArgParseMode.Unparsed)]
    private static void Shot(string path)
    {
        AccessTools.Method(typeof(Director), "SetOnForTests").Invoke(null, [true]);
        Say(DirectorScreenshot.Take(clean: false, path, out string resolved, out string error) ? "shot " + resolved : "shot failed: " + error);
    }

    private static T Find<T>(string id) where T : ThingDef => (T)GameBoot.Defs.Find<ThingDef>(id);

    private static string Describe(EchoTube tube) =>
        $"tube cell={tube.LocalGridCoord.X},{tube.LocalGridCoord.Y} muzzle={At(tube.BarrelPositionSafe)} loaded={tube.Loaded?.Quantity ?? 0} operated={tube.IsOperated} powered={tube.IsOnAndPowered} canFire={tube.CanFire}";
}

[HarmonyPatch(typeof(LoadedWeapon), nameof(LoadedWeapon.LaunchProjectile))]
internal static class TraceLaunch
{
    private static void Postfix(LoadedWeapon __instance)
    {
        if (__instance is EchoTube tube)
        {
            KitCommands.Say($"trace: launched towards {KitCommands.At(tube.AimPoint)} t={GameTime.ElapsedTime:0.0}");
        }
    }
}

[HarmonyPatch(typeof(SonarBurst), nameof(SonarBurst.SetOff))]
internal static class TraceBurst
{
    private static void Postfix(float2 centre) => KitCommands.Say($"trace: burst at {KitCommands.At(centre)} t={GameTime.ElapsedTime:0.0}");
}

[HarmonyPatch(typeof(Projectile), "Retire")]
internal static class TraceRetire
{
    private static void Prefix(Projectile __instance)
    {
        if (__instance is EchoProjectile probe)
        {
            KitCommands.Say($"trace: retired at {KitCommands.At(probe.Transform.Position)} lived={probe.TimeLived:0.0} blocked={SeaCells.IsBlocked((int)MathF.Floor(probe.Transform.Position.X), (int)MathF.Floor(probe.Transform.Position.Y))} t={GameTime.ElapsedTime:0.0}");
        }
    }
}

// Runs where the mod's own overlay patch runs, so a count above zero shows that patch is being reached.
[HarmonyPatch(typeof(LoadedWeapon), nameof(LoadedWeapon.DrawTargets))]
internal static class CountOverlayFrames
{
    private static void Postfix() => KitCommands.OverlayFrames++;
}

// Every rebuild changes the mods, and the popup that says so would hold up each console load.
[HarmonyPatch("Torpedia.Ui.ModsChangedPopup", "OpenIfChanged")]
internal static class LoadPastChangedMods
{
    private static bool Prefix(ref bool __result)
    {
        __result = false;
        return false;
    }
}

// The game's testvessel command builds its shell in metal, which leaks at the depth of the caves.
[HarmonyPatch(typeof(TestVessel), "TryFindStructure")]
internal static class TestVesselsAreTitanium
{
    private static void Prefix(ref string id) => id = id.Replace("Metal", "Titanium");
}

[HarmonyPatch(typeof(EchoProjectile), "OnFixedUpdate")]
internal static class TraceTrack
{
    private static void Postfix(EchoProjectile __instance, float deltaTime)
    {
        if (__instance.TimeLived % 1f < deltaTime)
        {
            KitCommands.Say($"trace: track {KitCommands.At(__instance.Transform.Position)} t={GameTime.ElapsedTime:0.0}");
        }
    }
}
