using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using Torpedia;
using Torpedia.Rendering.Lighting;

namespace TorpediaEcho;

/// <summary>
/// Gathers what the sonar bursts have reached as the fog of war is about to be swept.
/// </summary>
[HarmonyPatch(typeof(VisibilitySystem), "CacheInputs")]
internal static class BurstsReachFog
{
    private static void Postfix() => SonarBurst.Collect();
}

/// <summary>
/// Adds what the bursts reached to a fog sweep. This is the sweep's first step after it has set up its map, and runs
/// on the sweep's own worker thread. The game marks what was seen as explored afterwards, and saves it with the rest
/// of the fog.
/// </summary>
[HarmonyPatch(typeof(VisibilitySystem), "RevealHullBox")]
internal static class BurstsLiftFog
{
    private static readonly Action<int, int> _include = AccessTools.MethodDelegate<Action<int, int>>(AccessTools.Method(typeof(VisibilitySystem), "ExpandLOSBounds"));

    private static void Postfix() => SonarBurst.LiftFog(_include);
}

/// <summary>
/// Adds the bursts' lights after the game's flares.
/// </summary>
[HarmonyPatch(typeof(FlareLightStager), nameof(FlareLightStager.StageInto))]
internal static class BurstsLightRock
{
    private static void Postfix(Light2DSystem lightSystem, int frame, floatRect cameraBounds, int tileCountX, int tileCountY) =>
        SonarBurst.Light(lightSystem, frame, cameraBounds, tileCountX, tileCountY);
}

/// <summary>
/// Echo torpedoes pass through whatever swims or floats in their way; only rock ends their run.
/// </summary>
[HarmonyPatch(typeof(Projectile), nameof(Projectile.OnHit))]
internal static class EchoTorpedoesPassThrough
{
    private static bool Prefix(Projectile __instance) => __instance is not EchoProjectile;
}

/// <summary>
/// Draws the mod's world overlays with the game's own weapon overlays.
/// </summary>
[HarmonyPatch(typeof(LoadedWeapon), nameof(LoadedWeapon.DrawTargets))]
internal static class EchoOverlays
{
    private static void Postfix()
    {
        SonarBurst.Draw(ImGui.GetBackgroundDrawList());
        EchoAim.Draw();
    }
}

/// <summary>
/// While a tube is being aimed, the world takes no clicks and shows no hover outlines or tooltips.
/// </summary>
[HarmonyPatch(typeof(Cursor), nameof(Cursor.AllowMouseInput), MethodType.Getter)]
internal static class AimingHasTheMouse
{
    private static void Postfix(ref bool __result) => __result = __result && !EchoAim.HasMouse;
}

/// <summary>
/// The right click that calls off the aiming does not also open the game's menu.
/// </summary>
[HarmonyPatch(typeof(CursorManager), "OpenInteractionMenu")]
internal static class AimingOpensNoMenu
{
    private static bool Prefix() => !EchoAim.HasMouse;
}
