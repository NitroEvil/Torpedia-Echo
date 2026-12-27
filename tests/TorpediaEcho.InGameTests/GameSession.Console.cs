using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TorpediaEcho.InGameTests;

// Sending commands and reading what the game prints.
public sealed partial class GameSession
{
    private readonly List<string> _lines = [];

    private Task _output = Task.CompletedTask;

    public int Mark()
    {
        lock (_lines)
        {
            return _lines.Count;
        }
    }

    public int Count(string pattern, int from) => Lines().Skip(from).Count(line => Regex.IsMatch(line, pattern));

    public async Task<Match> WaitFor(string pattern, int from, int seconds) =>
        await TryWaitFor(pattern, from, seconds) ?? throw new TimeoutException($"Nothing printed matched '{pattern}' within {seconds} s. See {_log}.");

    private async Task Keep(StreamReader printed, StreamWriter log)
    {
        while (await printed.ReadLineAsync() is { } line)
        {
            line = Colour().Replace(line, "");
            lock (_lines)
            {
                _lines.Add(line);
                log.WriteLine(line);
            }
        }
    }

    private async Task SendUntil(string command, string pattern, int seconds, int tries)
    {
        int from = Mark();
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
            if (_output.IsCompleted)
            {
                throw new InvalidOperationException($"The game has closed. See {_log}.");
            }
        }
        return null;
    }

    private async Task Send(string command)
    {
        await _game!.StandardInput.WriteLineAsync(command);
        await _game.StandardInput.FlushAsync();
    }

    private string[] Lines()
    {
        lock (_lines)
        {
            return [.. _lines];
        }
    }

    [GeneratedRegex(@"\x1b\[[0-9;]*m")]
    private static partial Regex Colour();
}
