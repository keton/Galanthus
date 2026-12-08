using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using Galanthus;
using StreamUtils;

namespace GalanthusCli;

internal static class Program
{
    private static int Main(string[] args)
    {
        RootCommand command = new("CLI app to load Games made with the Snowdrop engine.");

        Argument<DirectoryInfo> gameArgument = new("game-path", "The path to the games Directory.");
        Option<string?> platformOption = new("--platform", "The platform identifier, if not specified pc is going to be used.");
        Option<FileInfo?> keyOption = new("--key", "The path to a key file.");
        Option<FileInfo?> ivOption = new("--iv", "The path to a iv file.");

        Command loadCommand = new("load", "Load game")
        {
            gameArgument,
            platformOption,
            keyOption,
            ivOption
        };

        loadCommand.SetHandler(LoadGame, gameArgument, platformOption, keyOption, ivOption);

        Option<DirectoryInfo> outputOption = new("--output", () => new DirectoryInfo("assets"), "Output directory.");
        Option<string?> filterOption = new("--filter", "Only extract assets whose name contains this text (case insensitive).");
        Option<bool> overwriteOption = new("--overwrite", "Overwrite files that already exist.");
        Option<int> limitOption = new("--limit", () => int.MaxValue, "Maximum number of assets to extract.");

        Command extractCommand = new("extract", "Extract game assets")
        {
            gameArgument,
            platformOption,
            keyOption,
            ivOption,
            outputOption,
            filterOption,
            overwriteOption,
            limitOption
        };

        extractCommand.SetHandler(ExtractGame, gameArgument, platformOption, keyOption, ivOption, outputOption,
            filterOption, overwriteOption, limitOption);

        command.AddCommand(loadCommand);
        command.AddCommand(extractCommand);

        return command.InvokeAsync(args).Result;
    }

    private static bool Load(DirectoryInfo inGameDirectory, string? inPlatform, FileInfo? inKeyFileInfo, FileInfo? inIvFileInfo)
    {
        if (!inGameDirectory.Exists)
        {
            Console.WriteLine($"Game does not exist at {inGameDirectory.FullName}");
            return false;
        }

        Platform platform = Platform.Pc;
        if (!string.IsNullOrEmpty(inPlatform))
        {
            if (!Enum.TryParse(inPlatform, true, out platform))
            {
                Console.WriteLine("Failed to parse platform, has to be one of the following:");
                foreach (string variable in Enum.GetNames(typeof(Platform)))
                {
                    Console.WriteLine($"{variable}");
                }
                return false;
            }
        }

        if (inKeyFileInfo is not null && inKeyFileInfo.Exists)
        {
            using Stream stream = inKeyFileInfo.OpenRead();
            KeyManager.Key = new Block<byte>((int)inKeyFileInfo.Length);
            stream.ReadExactly(KeyManager.Key);
        }

        if (inIvFileInfo is not null && inIvFileInfo.Exists)
        {
            using Stream stream = inIvFileInfo.OpenRead();
            KeyManager.Iv = new Block<byte>((int)inIvFileInfo.Length);
            stream.ReadExactly(KeyManager.Iv);
        }

        if (!GameManager.LoadGame(inGameDirectory.FullName, platform))
        {
            Console.WriteLine("Failed to load game.");
            return false;
        }

        return true;
    }

    private static void DisposeKeys()
    {
        KeyManager.Key?.Dispose();
        KeyManager.Iv?.Dispose();
    }

    private static void LoadGame(DirectoryInfo inGameDirectory, string? inPlatform, FileInfo? inKeyFileInfo, FileInfo? inIvFileInfo)
    {
        try
        {
            Load(inGameDirectory, inPlatform, inKeyFileInfo, inIvFileInfo);
        }
        finally
        {
            DisposeKeys();
        }
    }

    private static void ExtractGame(DirectoryInfo inGameDirectory, string? inPlatform, FileInfo? inKeyFileInfo,
        FileInfo? inIvFileInfo, DirectoryInfo inOutputDirectory, string? inFilter, bool inOverwrite, int inLimit)
    {
        try
        {
            if (!Load(inGameDirectory, inPlatform, inKeyFileInfo, inIvFileInfo))
            {
                return;
            }

            List<string>? assets = GameManager.GetAssetListing();
            if (assets is null)
            {
                return;
            }

            int extracted = 0;
            int skipped = 0;
            int failed = 0;
            foreach (string name in assets)
            {
                if (extracted >= inLimit)
                {
                    break;
                }

                if (!string.IsNullOrEmpty(inFilter) &&
                    !name.Contains(inFilter, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string relative = Sanitize(name);
                if (relative.Length == 0)
                {
                    failed++;
                    continue;
                }

                string path = Path.Combine(inOutputDirectory.FullName, relative);
                if (!inOverwrite && File.Exists(path))
                {
                    skipped++;
                    continue;
                }

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    if (!GameManager.ExtractAsset(name, path))
                    {
                        Console.WriteLine($"Failed {name}: no data available");
                        failed++;
                        continue;
                    }
                }
                catch (Exception exception)
                {
                    Console.WriteLine($"Failed {name}: {exception.Message}");
                    failed++;
                    continue;
                }

                extracted++;
                if (extracted % 1000 == 0)
                {
                    Console.WriteLine($"Extracted {extracted} assets...");
                }
            }

            Console.WriteLine($"Extracted {extracted}, skipped {skipped}, failed {failed}.");
        }
        finally
        {
            DisposeKeys();
        }
    }

    private static string Sanitize(string inName)
    {
        string[] parts = inName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        List<string> clean = new(parts.Length);
        foreach (string part in parts)
        {
            if (part == ".")
            {
                continue;
            }
            clean.Add(part == ".." ? "_" : part);
        }
        return string.Join(Path.DirectorySeparatorChar, clean);
    }
}
