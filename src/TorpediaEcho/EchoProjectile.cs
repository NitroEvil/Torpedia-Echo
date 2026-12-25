using Brutal.Numerics;
using Torpedia;
using Torpedia.Util;

namespace TorpediaEcho;

/// <summary>
/// An echo torpedo in flight. Under water it steers around its own vessel to its tube's aim point, carries straight
/// on once it gets there, and runs silent until it meets rock, the edge of the world or the end of its range. There it
/// sets off a <see cref="SonarBurst"/>.
/// </summary>
public sealed class EchoProjectile : TorpedoProjectile
{
    private const float _arriveDistance = 2f;

    private readonly Queue<(float X, float Y)> _route = [];

    // The last place the torpedo was in open water, where its burst goes off.
    private float2 _openWater;

    protected override void OnLaunched()
    {
        _openWater = Transform.Position;
        _route.Clear();
        if (Parent is EchoTube { HomeVessel: GridBase vessel } tube)
        {
            Bounds hull = vessel.WorldSpaceBounds;
            foreach ((float X, float Y) point in EchoMath.Route(
                (Transform.Position.X, Transform.Position.Y),
                (tube.AimPoint.X, tube.AimPoint.Y),
                (hull.Min.X, hull.Min.Y),
                (hull.Max.X, hull.Max.Y),
                GameManager.SurfacePosition))
            {
                _route.Enqueue(point);
            }
        }
    }

    protected override void OnFixedUpdate(float deltaTime)
    {
        if (IsActivated && IsInWater && _route.TryPeek(out (float X, float Y) next))
        {
            float2 to = new float2(next.X, next.Y) - Transform.Position;
            if (to.X * to.X + to.Y * to.Y < _arriveDistance * _arriveDistance)
            {
                _route.Dequeue();
            }
            else
            {
                float turn = EchoMath.Turn(Transform.Rotation, MathF.Atan2(to.Y, to.X), float.DegreesToRadians(TorpedoDef.TurnRate) * deltaTime);
                Transform.Rotation += turn;
                Velocity = RocketMath.Rotate(Velocity, turn);
            }
        }
        base.OnFixedUpdate(deltaTime);
        if (!IsInWater)
        {
            return;
        }
        float2 position = Transform.Position;
        bool blocked = SeaCells.IsBlocked((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y));
        if (!blocked)
        {
            _openWater = position;
        }
        if (blocked || ActualLifetime <= deltaTime)
        {
            ActualLifetime = 0f;
            SonarBurst.SetOff(_openWater);
        }
    }
}
