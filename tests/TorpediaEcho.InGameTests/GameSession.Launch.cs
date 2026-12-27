using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace TorpediaEcho.InGameTests;

// Installing the mod and starting the game.
public sealed partial class GameSession
{
    private static readonly string _run = Path.Combine(AppContext.BaseDirectory, "run");

    private static readonly string _log = Path.Combine(_run, "ingame.log");

    private Process? _game;

    private static string GameDir => Environment.GetEnvironmentVariable("TORPEDIA_DIR")!;

    /// <summary>
    /// Installs the mod the build laid out beside the tests, and disables every other mod in the game folder.
    /// </summary>
    private static void Deploy()
    {
        string data = Path.Combine(GameDir, "UserData");
        string mods = Path.Combine(data, "Mods");
        if (!Directory.Exists(mods))
        {
            throw new InvalidOperationException($"{GameDir} has no UserData\\Mods folder.");
        }
        string built = Path.Combine(AppContext.BaseDirectory, "Echo");
        string installed = Path.Combine(mods, "Echo");
        if (Directory.Exists(installed))
        {
            Directory.Delete(installed, recursive: true);
        }
        foreach (string file in Directory.GetFiles(built, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(installed, Path.GetRelativePath(built, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        StringBuilder manifest = new("mods = [\n\t{ enabled = true, id = \"core\" },\n");
        foreach (string folder in Directory.GetDirectories(mods).Order())
        {
            string toml = Path.Combine(folder, "mod.toml");
            if (File.Exists(toml) && ModId().Match(File.ReadAllText(toml)) is { Success: true } id)
            {
                manifest.Append($"\t{{ enabled = {(id.Groups[1].Value == "echo" ? "true" : "false")}, id = \"{id.Groups[1].Value}\" }},\n");
            }
        }
        File.WriteAllText(Path.Combine(data, "ModManifest.toml"), manifest.Append("]\n").ToString());
    }

    /// <summary>
    /// Gives the game its own user profile, so the player's settings and logs stay untouched.
    /// </summary>
    private void Start()
    {
        string home = Path.Combine(_run, "home");
        Directory.CreateDirectory(home);
        ProcessStartInfo start = new(Path.Combine(GameDir, "TorpediaML.exe"), "--debug --windowed")
        {
            WorkingDirectory = GameDir,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // The game stops reading its console at a byte order mark.
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.Environment["TORPEDIA_STDIN_COMMANDS"] = "1";
        start.Environment["USERPROFILE"] = home;
        start.Environment["LOCALAPPDATA"] = Path.Combine(home, "AppData", "Local");
        start.Environment["APPDATA"] = Path.Combine(home, "AppData", "Roaming");
        _game = Process.Start(start)!;
        StreamWriter log = new(new FileStream(_log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
        // The launcher hands the game its output, so the game has closed when the output ends, not when the launcher exits.
        _output = Task.WhenAll(Keep(_game.StandardOutput, log), Keep(_game.StandardError, log)).ContinueWith(_ => log.Dispose(), TaskScheduler.Default);
    }

    [GeneratedRegex(@"(?m)^id *= *""(.*?)""")]
    private static partial Regex ModId();
}
