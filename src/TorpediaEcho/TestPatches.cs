#if DEBUG
using Brutal.Numerics;
using HarmonyLib;
using Torpedia;

namespace TorpediaEcho;

[HarmonyPatch(typeof(LoadedWeapon), nameof(LoadedWeapon.LaunchProjectile))]
internal static class TraceLaunch
{
    private static void Postfix(LoadedWeapon __instance)
    {
        if (__instance is EchoTube tube)
        {
            TestCommands.Say($"trace: launched towards {TestCommands.At(tube.AimPoint)} t={GameTime.ElapsedTime:0.0}");
        }
    }
}

[HarmonyPatch(typeof(SonarBurst), nameof(SonarBurst.SetOff))]
internal static class TraceBurst
{
    private static void Postfix(float2 centre) => TestCommands.Say($"trace: burst at {TestCommands.At(centre)} t={GameTime.ElapsedTime:0.0}");
}

[HarmonyPatch(typeof(Projectile), "Retire")]
internal static class TraceRetire
{
    private static void Prefix(Projectile __instance)
    {
        if (__instance is EchoProjectile probe)
        {
            TestCommands.Say($"trace: retired at {TestCommands.At(probe.Transform.Position)} lived={probe.TimeLived:0.0} blocked={SeaCells.IsBlocked((int)MathF.Floor(probe.Transform.Position.X), (int)MathF.Floor(probe.Transform.Position.Y))} t={GameTime.ElapsedTime:0.0}");
        }
    }
}

// The popup would block every load after a rebuild.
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
            TestCommands.Say($"trace: track {TestCommands.At(__instance.Transform.Position)} t={GameTime.ElapsedTime:0.0}");
        }
    }
}
#endif
