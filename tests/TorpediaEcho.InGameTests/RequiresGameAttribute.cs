namespace TorpediaEcho.InGameTests;

public sealed class RequiresGameAttribute() : SkipAttribute("The in-game tests need a Debug build and TORPEDIA_DIR set to the game folder.")
{
    public override Task<bool> ShouldSkip(TestRegisteredContext context) =>
#if DEBUG
        Task.FromResult(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TORPEDIA_DIR")));
#else
        Task.FromResult(true);
#endif
}
