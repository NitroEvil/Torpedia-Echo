using System.Text.RegularExpressions;
using TUnit.Core.Interfaces;

namespace TorpediaEcho.InGameTests;

/// <summary>
/// One run of the game with Echo installed, driven through its console. Its output is also kept in run/ingame.log
/// beside the tests.
/// </summary>
public sealed partial class GameSession : IAsyncInitializer, IAsyncDisposable
{
    public const string World = "Echo Cave";

    /// <summary>
    /// Ends when the game has closed, whoever closed it.
    /// </summary>
    public Task Closed => _output;

    public async Task InitializeAsync()
    {
        Deploy();
        Start();
        await WaitFor("menu on screen", 0, 60);
        await Send("autosave off");
    }

    /// <summary>
    /// Loads and unpauses a world. The game refuses either command while it is busy, so each is repeated until it works.
    /// </summary>
    public async Task Load(string world)
    {
        await SendUntil($"load {world} head", "loaded game", 10, 12);
        await SendUntil("paused off", "unpaused", 1, 30);
    }

    public async Task<Match> Ask(string command, string pattern, int seconds = 10)
    {
        int from = Mark();
        await Send(command);
        return await WaitFor(pattern, from, seconds);
    }

    /// <summary>
    /// Waits until the tube's state matches, such as for its operator to take their seat after a load.
    /// </summary>
    public Task WaitForTube(string state) => SendUntil("echostate", $"state: tube .*{state}", 1, 30);

    /// <summary>
    /// Where the torpedo was each second.
    /// </summary>
    public List<(float X, float Y)> Track(int from) =>
        [.. Lines().Skip(from).Select(line => Regex.Match(line, @"track (\S+),(\S+) ")).Where(match => match.Success).Select(match => (float.Parse(match.Groups[1].Value), float.Parse(match.Groups[2].Value)))];

    public async ValueTask DisposeAsync()
    {
        if (_game is null)
        {
            return;
        }
        if (!_output.IsCompleted)
        {
            await Send("quit");
            await _output.WaitAsync(TimeSpan.FromSeconds(30));
        }
        _game.Dispose();
    }
}
