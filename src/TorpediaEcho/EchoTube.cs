using Brutal.Numerics;
using Torpedia;

namespace TorpediaEcho;

/// <summary>
/// A torpedo tube whose barrel points up out of the hull. Its Fire order does not launch at once: it starts
/// <see cref="EchoAim"/>, and the launch follows the player's click on a point in the world.
/// </summary>
public sealed class EchoTube(EchoTubeDef def) : TorpedoTube(def)
{
    /// <summary>
    /// The world point the last launch was aimed at. The projectile reads it as it leaves the tube.
    /// </summary>
    internal float2 AimPoint { get; private set; }

    internal bool CanFire => IsOperated && IsOnAndPowered && Loaded is { Quantity: > 0 } && IsMuzzleUnderWater;

    private bool IsMuzzleUnderWater => BarrelPositionSafe.Y < GameManager.SurfacePosition;

    public override float2 BarrelForward => Transform.Up;

    public override void Initialise()
    {
        base.Initialise();
        Barrel.Transform.LocalPosition = new float2(0f, 1f);
        Barrel.CachePosition();
    }

    public override InteractionResult OnInteraction(InteractionObject interaction, bool doInteraction = false)
    {
        if (interaction.Interaction != Interaction.Fire)
        {
            return base.OnInteraction(interaction, doInteraction);
        }
        InteractionResult result = base.OnInteraction(interaction, false);
        if (result.IsEnabled && !IsMuzzleUnderWater)
        {
            return InteractionResult.DisabledSilently;
        }
        if (doInteraction && result.IsEnabled)
        {
            EchoAim.Begin(this);
        }
        return result;
    }

    internal void FireAt(float2 point)
    {
        AimPoint = point;
        LaunchProjectile();
    }
}
