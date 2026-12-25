using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using TUnit.Core.Interfaces;

namespace TorpediaEcho.InGameTests;

/// <summary>
/// Skips a test, before the game is started for it, unless TORPEDIA_TEST_COPY names the test copy of the game.
/// </summary>
public sealed class RequiresTestCopyAttribute() : SkipAttribute("Set TORPEDIA_TEST_COPY to the test copy's folder to run the in-game tests.")
{
    public override Task<bool> ShouldSkip(TestRegisteredContext context) =>
        Task.FromResult(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TORPEDIA_TEST_COPY")));
}

/// <summary>
/// One run of the test copy, shared by all tests: the kit's deploy.sh and start.sh, with commands sent through its
/// command file and results read from its log.
/// </summary>
public sealed class GameSession : IAsyncInitializer, IAsyncDisposable
{
    private const string _bash = "C:/Program Files/Git/bin/bash.exe";

    private static readonly string _kit = Path.GetFullPath(Path.Combine(SourceFolder(), "..", "..", "tools", "EchoKit"));

    private static readonly string _log = Path.Combine(_kit, "run", "ingame.log");

    private Process? _game;

    public async Task InitializeAsync()
    {
        using Process deploy = Script("deploy.sh");
        await deploy.WaitForExitAsync();
        if (deploy.ExitCode != 0)
        {
            throw new InvalidOperationException($"deploy.sh failed with exit code {deploy.ExitCode}.");
        }
        File.Delete(_log);
        _game = Script("start.sh ingame");
        await WaitFor("menu on screen", 0, 60);
        await Send("autosave off");
        await Load("Echo Cave");
    }

    /// <summary>
    /// Loads a world's main save and unpauses it. Both commands can be refused while the game is busy, so each is
    /// sent until the log shows it worked.
    /// </summary>
    public async Task Load(string world)
    {
        await SendUntil($"load {world} head", "loaded game", 10, 12);
        await SendUntil("paused off", "unpaused", 1, 30);
    }

    /// <summary>
    /// Sends a command and returns the first log line after it that matches.
    /// </summary>
    public async Task<Match> Ask(string command, string pattern, int seconds = 10)
    {
        int from = Lines().Length;
        await Send(command);
        return await WaitFor(pattern, from, seconds);
    }

    public int Mark() => Lines().Length;

    /// <summary>
    /// Waits until the tube's state matches, such as for its operator to take their seat after a load.
    /// </summary>
    public Task WaitForTube(string state) => SendUntil("echostate", $"state: tube .*{state}", 1, 30);

    public int Count(string pattern, int from) => Lines().Skip(from).Count(line => Regex.IsMatch(line, pattern));

    /// <summary>
    /// Where the torpedo was each second.
    /// </summary>
    public List<(float X, float Y)> Track(int from) =>
        [.. Lines().Skip(from).Select(line => Regex.Match(line, @"track (\S+),(\S+) ")).Where(match => match.Success).Select(match => (float.Parse(match.Groups[1].Value), float.Parse(match.Groups[2].Value)))];

    public async Task<Match> WaitFor(string pattern, int from, int seconds) =>
        await TryWaitFor(pattern, from, seconds) ?? throw new TimeoutException($"No log line matched '{pattern}' within {seconds} s. See {_log}.");

    public async ValueTask DisposeAsync()
    {
        if (_game is null)
        {
            return;
        }
        if (!_game.HasExited)
        {
            await Send("quit");
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
            await _game.WaitForExitAsync(timeout.Token);
        }
        _game.Dispose();
    }

    private async Task SendUntil(string command, string pattern, int seconds, int tries)
    {
        int from = Lines().Length;
        for (int i = 0; i < tries; i++)
        {
            await Send(command);
            if (await TryWaitFor(pattern, from, seconds) is not null)
            {
                return;
            }
        }
        throw new TimeoutException($"'{command}' never led to '{pattern}'. See {_log}.");
    }

    private async Task<Match?> TryWaitFor(string pattern, int from, int seconds)
    {
        for (Stopwatch clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds; await Task.Delay(100))
        {
            foreach (string line in Lines().Skip(from))
            {
                // Echoed commands are not results.
                if (!line.Contains(" > ") && Regex.Match(line, pattern) is { Success: true } match)
                {
                    return match;
                }
            }
            if (_game is { HasExited: true })
            {
                throw new InvalidOperationException($"The game has exited. See {_log}.");
            }
        }
        return null;
    }

    private static Task Send(string command) => File.AppendAllTextAsync(Path.Combine(_kit, "run", "cmds.txt"), command + "\n");

    private static string[] Lines()
    {
        if (!File.Exists(_log))
        {
            return [];
        }
        using StreamReader reader = new(new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        string text = reader.ReadToEnd();
        // The last piece is empty, or a line still being written.
        return text.Split('\n')[..^1];
    }

    private static Process Script(string command) => Process.Start(new ProcessStartInfo(_bash, $"-c \"./{command}\"") { WorkingDirectory = _kit })!;

    private static string SourceFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
