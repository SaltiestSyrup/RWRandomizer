using System.Linq;
using DevConsole;
using DevConsole.Commands;
using Menu.Remix;
using Newtonsoft.Json;
using RainWorldRandomizer.Generation;
using UnityEngine;

namespace RainWorldRandomizer;

public static class DevConsoleCompatibility
{
    private static bool? _enabled;

    public static bool Enabled
    {
        get
        {
            _enabled ??= BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("slime-cubed.devconsole");
            return (bool)_enabled;
        }
    }

    public static void RegisterCommands()
    {
        new CommandBuilder("fuzz_rando")
            .Run(CommandFuzz)
            .AutoComplete([
                null, CustomLogicBuilder.GetPlayableSlugcats().Select(s => s.value).ToArray()
            ])
            .Register();

        new CommandBuilder("archipelago_send_goal")
            .Run(_ => ArchipelagoConnection.SendCompletion())
            .Register();
        
        new CommandBuilder("rando_randomized_options")
            .Run(CommandRandomOptions)
            .AutoComplete(
            [
                CustomLogicBuilder.GetPlayableSlugcats().Select(s => s.value).ToArray(),
                ["False", "True"],
                ["False", "True"]
            ])
            .Register();
    }

    /// <summary>
    /// Safely attempt to write to the dev console, returning false if the mod is not enabled.
    /// </summary>
    public static bool TryWriteLine(string message)
    {
        if (!Enabled) return false;
        GameConsole.WriteLine(message);
        return true;
    }

    /// <summary>
    /// Safely attempt to write to the dev console, returning false if the mod is not enabled.
    /// </summary>
    public static bool TryWriteLine(string message, Color color)
    {
        if (!Enabled) return false;
        GameConsole.WriteLine(message, color);
        return true;
    }

    private static void CommandFuzz(string[] args)
    {
        if (args.Length == 0 || !int.TryParse(args[0], out int numGens))
        {
            GameConsole.WriteLine("Did not supply a valid integer for number of generations.", Color.red);
            return;
        }

        if (args.Length > 1)
        {
            if (ExtEnumBase.TryParse(typeof(SlugcatStats.Name), args[1], true, out ExtEnumBase slugcat))
            {
                GameConsole.WriteLine(Fuzzer.DebugBulkGeneration(numGens, (SlugcatStats.Name)slugcat));
            }
            else
            {
                GameConsole.WriteLine($"{args[1]} is not a valid SlugcatStats.Name.", Color.red);
            }
        }
        else
        {
            GameConsole.WriteLine(Fuzzer.DebugBulkGeneration(numGens));
        }
    }

    private static void CommandRandomOptions(string[] args)
    {
        if (args.Length < 1 || !ExtEnumBase.TryParse(typeof(SlugcatStats.Name), args[0], true, out ExtEnumBase slugcat))
        {
            GameConsole.WriteLine($"First argument must be a valid SlugcatStats.Name.", Color.red);
            return;
        }
        if (args.Length < 3 
            || !bool.TryParse(args[1], out bool msc) 
            || !bool.TryParse(args[2], out bool watcher))
        {
            GameConsole.WriteLine("Second and third arguments must be either \"True\" or \"False\".", Color.red);
            return;
        }
        
        CompleteOptionStruct options = new CompleteOptionStruct
        {
            slugcat = slugcat.value,
            MSC = msc,
            Watcher = watcher,
            options = OptionStruct.FromRandom(Random.Range(0, int.MaxValue))
        };
        string serialized = JsonConvert.SerializeObject(options);
        UniClipboard.SetText(serialized);
        
        GameConsole.WriteLine(serialized);
        GameConsole.WriteLine("\nRandomized options copied to Clipboard!");
    }
}