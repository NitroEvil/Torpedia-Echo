using Torpedia;

namespace TorpediaEcho;

/// <summary>
/// The XML tag &lt;EchoTube&gt;: a torpedo tube that stands upright through the top of the hull and fires echo
/// torpedoes at a point the player picks.
/// </summary>
public sealed class EchoTubeDef : TorpedoTubeDef
{
    public override Thing ToInstance() => new EchoTube(this);
}

/// <summary>
/// The XML tag &lt;EchoProjectile&gt;: a torpedo that steers to a point and sets off a sonar burst where its run ends.
/// </summary>
public sealed class EchoProjectileDef : TorpedoProjectileDef
{
    public override Projectile ToInstance() => new EchoProjectile();
}
