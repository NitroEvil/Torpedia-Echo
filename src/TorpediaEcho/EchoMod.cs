using TorpediaML;

namespace TorpediaEcho;

public sealed class EchoMod : ITorpediaMod
{
    public void OnLoad(ModContext context)
    {
        context.RegisterDefTag("EchoTube", typeof(EchoTubeDef));
        context.RegisterDefTag("EchoProjectile", typeof(EchoProjectileDef));
        context.Harmony.PatchAll(typeof(EchoMod).Assembly);
#if DEBUG
        TestCommands.Register(this);
#endif
    }
}
