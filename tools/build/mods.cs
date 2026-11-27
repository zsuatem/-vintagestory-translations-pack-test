#!/usr/bin/env dotnet

#:package Newtonsoft.Json@13.0.4

// Builds the translations pack from the files Rusty Scriptorium pushes into this repository (README.md):
// pack.json lists the projects of the pack with their working version, the numbered directory <path>/<N>/ (mods/<slug>/<N>/) holding the English
// files and the exported translations, and per language whether the project enters the pack (complete, or partly translated and forced by the
// team). Nothing is downloaded and no file of the workbench is changed here.

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Security.Cryptography;
using NJson = Newtonsoft.Json;

void Log(string msg, ConsoleColor color = ConsoleColor.Gray)
{
    Console.ForegroundColor = color;
    Console.WriteLine(msg);
    Console.ResetColor();
}

(int total, int translated) CountTranslated(NJson.Linq.JObject en, NJson.Linq.JObject pl)
{
    int total = 0;
    int translated = 0;

    foreach (var prop in en.Properties())
    {
        var enVal = prop.Value;
        var plVal = pl[prop.Name];

        if (enVal is NJson.Linq.JObject enObj)
        {
            var plObj = plVal as NJson.Linq.JObject ?? new NJson.Linq.JObject();
            var nested = CountTranslated(enObj, plObj);
            total += nested.total;
            translated += nested.translated;
        }
        else
        {
            total++;
            if (plVal != null && plVal.ToString() != "")
            {
                translated++;
            }
        }
    }

    return (total, translated);
}

string ComputeJsonHash(NJson.Linq.JObject json)
{
    NJson.Linq.JObject NormalizeJson(NJson.Linq.JObject obj)
    {
        var normalized = new NJson.Linq.JObject();
        foreach (var prop in obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            normalized[prop.Name] = prop.Value is NJson.Linq.JObject nestedObj ? NormalizeJson(nestedObj) : prop.Value;
        }
        return normalized;
    }

    var bytes = Encoding.UTF8.GetBytes(NormalizeJson(json).ToString(NJson.Formatting.None));
    return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

string? BuildTranslationReloader(string baseDir)
{
    var reloaderDir = Path.Combine(baseDir, Paths.TranslationReloaderFolder);
    var csprojPath = Path.Combine(reloaderDir, "TranslationReloader.csproj");
    if (!File.Exists(csprojPath))
    {
        Log($"⚠️  TranslationReloader.csproj not found in {reloaderDir}", ConsoleColor.DarkYellow);
        return null;
    }

    Log("🔨 Building TranslationReloader...", ConsoleColor.Cyan);
    var processInfo = new System.Diagnostics.ProcessStartInfo
    {
        FileName = "dotnet",
        Arguments = $"build \"{csprojPath}\" -c Release --nologo",
        WorkingDirectory = reloaderDir,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        CreateNoWindow = true
    };

    using var process = System.Diagnostics.Process.Start(processInfo);
    if (process == null)
    {
        Log("❌ Failed to start dotnet build", ConsoleColor.Red);
        return null;
    }

    var output = process.StandardOutput.ReadToEnd();
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0)
    {
        Log("❌ TranslationReloader build failed (is VINTAGE_STORY set?):", ConsoleColor.Red);
        if (!string.IsNullOrWhiteSpace(output)) Log(output, ConsoleColor.Gray);
        if (!string.IsNullOrWhiteSpace(error)) Log(error, ConsoleColor.Red);
        return null;
    }

    var dllPath = Path.Combine(reloaderDir, "bin", "Release", "TranslationReloader.dll");
    if (!File.Exists(dllPath))
    {
        Log($"❌ TranslationReloader.dll not found: {dllPath}", ConsoleColor.Red);
        return null;
    }

    Log("✅ TranslationReloader built successfully", ConsoleColor.Green);
    return dllPath;
}

// The part of a path inside the pack: from "assets/" on, with forward slashes.
string AssetsPath(string root, string file)
{
    var relative = Path.GetRelativePath(root, file).Replace("\\", "/");
    var index = relative.IndexOf("assets/", StringComparison.Ordinal);
    return index >= 0 ? relative[index..] : relative;
}

NJson.Linq.JObject MergeJsons(string name, IEnumerable<string> files)
{
    var merged = new NJson.Linq.JObject();
    foreach (var file in files)
    {
        try
        {
            merged.Merge(NJson.Linq.JObject.Parse(File.ReadAllText(file)), new NJson.Linq.JsonMergeSettings
            {
                MergeArrayHandling = NJson.Linq.MergeArrayHandling.Union,
                MergeNullValueHandling = NJson.Linq.MergeNullValueHandling.Ignore
            });
        }
        catch (Exception ex)
        {
            Log($"⚠️  {name}: error in {Path.GetFileName(file)} – {ex.Message}", ConsoleColor.DarkYellow);
        }
    }
    return merged;
}

// The people of the pack: display names from the contributors.json of every packed directory (written by the workbench), then translators.txt.
string[] Authors(string baseDir, IEnumerable<string> directories, string language)
{
    var names = new List<string>();
    foreach (var directory in directories)
    {
        var file = Path.Combine(directory, Paths.ContributorsFile);
        if (!File.Exists(file)) continue;
        var json = NJson.Linq.JObject.Parse(File.ReadAllText(file));
        foreach (var lang in (json["languages"] as NJson.Linq.JArray ?? []).OfType<NJson.Linq.JObject>())
        {
            if (lang["language"]?.ToString() != language) continue;
            foreach (var person in (lang["people"] as NJson.Linq.JArray ?? []).OfType<NJson.Linq.JObject>())
            {
                if (person["name"]?.ToString() is { Length: > 0 } name && !names.Contains(name)) names.Add(name);
            }
        }
    }
    var listed = Path.Combine(baseDir, Paths.Translators);
    if (File.Exists(listed))
    {
        foreach (var line in File.ReadAllLines(listed).Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            if (!names.Contains(line)) names.Add(line);
        }
    }
    return names.Count > 0 ? [.. names] : ["Community Translators"];
}

void BuildModPack(string? versionArg, string language, bool saveHistory)
{
    if (string.IsNullOrWhiteSpace(versionArg))
    {
        Log("❌ Usage: dotnet tools/build/mods.cs build <version> [--no-history] [--language <code>]", ConsoleColor.Red);
        Environment.ExitCode = 2;
        return;
    }

    var version = versionArg.Trim();
    // The game reads modinfo.json "version" as SemVer: MAJOR.MINOR.PATCH with an optional pre-release (1.7.0, 1.7.0-test.20261127);
    // anything else loads with a warning and a guessed 0.0.0 (seen with "test-20261126" in the game, 27.11.2026).
    if (!System.Text.RegularExpressions.Regex.IsMatch(version, @"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$"))
    {
        Log($"❌ Version '{version}' is not MAJOR.MINOR.PATCH[-pre-release], e.g. 1.7.0 or 1.7.0-test.20261127; the game would warn and guess 0.0.0.", ConsoleColor.Red);
        Environment.ExitCode = 2;
        return;
    }
    var baseDir = Directory.GetCurrentDirectory();
    var packFile = Path.Combine(baseDir, Paths.PackJson);
    if (!File.Exists(packFile))
    {
        Log($"❌ {Paths.PackJson} not found: run this in a clone of the pack repository the workbench pushes to.", ConsoleColor.Red);
        Environment.ExitCode = 1;
        return;
    }

    var distDir = Path.Combine(baseDir, Paths.DistFolder);
    Directory.CreateDirectory(distDir);
    var packName = $"PolishTranslationsPack_v{version}";
    var buildDir = Path.Combine(distDir, packName);
    if (Directory.Exists(buildDir)) Directory.Delete(buildDir, true);
    Directory.CreateDirectory(buildDir);

    Log($"🏗️  Building pack {packName}...", ConsoleColor.Blue);

    var modStats = new List<(string name, string version, string hash, int translated, int total, double percent, bool complete)>();
    // The projects of the pack the workshop left out in this language for missing texts (not forced, D-934 of Rusty Scriptorium).
    var skippedMods = new List<(string name, string version, double percent)>();
    var mergedFiles = new Dictionary<string, NJson.Linq.JObject>(StringComparer.Ordinal);
    var packedDirectories = new List<string>();

    foreach (var entry in NJson.Linq.JArray.Parse(File.ReadAllText(packFile)).OfType<NJson.Linq.JObject>())
    {
        var modName = entry["name"]?.ToString() ?? entry["slug"]?.ToString() ?? "?";
        // The directory of the project as the workshop writes it (mods/<slug>, game/<slug>); the tool never builds the path itself.
        var projectPath = entry["path"]?.ToString();
        var number = entry["directory"]?.Type == NJson.Linq.JTokenType.Integer ? (int?)(int)entry["directory"]! : null;
        var modVersion = entry["version"]?.ToString() ?? "unknown";
        if (projectPath is not { Length: > 0 } || number is null)
        {
            Log($"⚠️  {modName}: no path or no working version with a directory in {Paths.PackJson} – skipping.", ConsoleColor.DarkYellow);
            continue;
        }
        if (Path.IsPathRooted(projectPath) || projectPath.Split('/').Any(s => s is "" or "." or ".."))
        {
            Log($"⚠️  {modName}: path '{projectPath}' in {Paths.PackJson} is not a directory of this repository – skipping.", ConsoleColor.DarkYellow);
            continue;
        }

        var dirName = projectPath + "/" + number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var modFolder = Path.Combine(baseDir, dirName);
        var langFiles = Directory.Exists(modFolder)
            ? Directory.GetFiles(modFolder, "*.json", SearchOption.AllDirectories).Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "lang").ToList()
            : [];
        var enFiles = langFiles.Where(f => Path.GetFileName(f) == "en.json").ToArray();
        var plFiles = langFiles.Where(f => Path.GetFileName(f) == language + ".json").ToArray();
        if (enFiles.Length == 0)
        {
            Log($"⚠️  {modName}: no en.json in {dirName} – skipping.", ConsoleColor.DarkYellow);
            continue;
        }
        if (plFiles.Length == 0)
        {
            Log($"⚠️  {modName}: no {language}.json (nothing translated) – skipping.", ConsoleColor.DarkYellow);
            skippedMods.Add((modName, modVersion, 0));
            continue;
        }

        var enJson = MergeJsons(modName, enFiles);
        var plJson = MergeJsons(modName, plFiles);
        var (total, translated) = CountTranslated(enJson, plJson);
        var complete = total > 0 && translated == total;
        // The workshop decides whether the project enters in this language (pack.json "languages" → "included", D-875 and D-934 of Rusty Scriptorium):
        // a complete one, or one the team forced ("forced": true) with at least one translated text. The tool has no rule of its own; only a pack.json
        // of an older push without "languages" falls back to the same rule. The texts without a translation are simply absent from pl.json, so the game
        // shows them in English.
        var forced = entry["forced"]?.Type == NJson.Linq.JTokenType.Boolean && (bool)entry["forced"]!;
        var state = (entry["languages"] as NJson.Linq.JArray ?? []).OfType<NJson.Linq.JObject>().FirstOrDefault(l => l["language"]?.ToString() == language);
        var included = state?["included"]?.Type == NJson.Linq.JTokenType.Boolean ? (bool)state["included"]! : complete || (forced && translated > 0);
        var percent = total == 0 ? 0 : Math.Floor(translated * 1000.0 / total) / 10;
        if (!included)
        {
            Log($"⚠️  {modName}: not in the pack in {language} ({(translated == 0 ? "nothing translated" : $"incomplete, {Percent(percent)}, not forced")}) – skipping.", ConsoleColor.DarkYellow);
            skippedMods.Add((modName, modVersion, translated == 0 ? 0 : percent));
            continue;
        }

        modStats.Add((modName, modVersion, ComputeJsonHash(plJson), translated, total, percent, complete));
        if (complete)
        {
            Log($"✅ {modName}: complete ({translated}/{total})", ConsoleColor.Green);
        }
        else
        {
            Log($"🟡 {modName}: forced, partly translated, {Percent(percent)} ({translated}/{total}, the missing {total - translated} stay in English)", ConsoleColor.DarkYellow);
        }
        packedDirectories.Add(modFolder);
        foreach (var plFile in plFiles)
        {
            var relativePath = AssetsPath(modFolder, plFile);
            if (!mergedFiles.TryGetValue(relativePath, out var merged))
            {
                merged = mergedFiles[relativePath] = new NJson.Linq.JObject();
            }
            merged.Merge(NJson.Linq.JObject.Parse(File.ReadAllText(plFile)), new NJson.Linq.JsonMergeSettings
            {
                MergeArrayHandling = NJson.Linq.MergeArrayHandling.Union,
                MergeNullValueHandling = NJson.Linq.MergeNullValueHandling.Ignore
            });
        }
    }

    var modInfo = new NJson.Linq.JObject
    {
        ["type"] = "code",
        ["side"] = "client",
        ["name"] = "Polish Translations Pack",
        ["modid"] = "polishtranslationspack",
        ["description"] = "Polish Translations Pack - a collection of Polish localizations for various Vintage Story mods with automatic translation reload system.",
        ["website"] = "https://mods.vintagestory.at/polishtranslationspack",
        ["version"] = version,
        ["authors"] = new NJson.Linq.JArray(Authors(baseDir, packedDirectories, language)),
        ["dependencies"] = new NJson.Linq.JObject { ["game"] = "" }
    };
    File.WriteAllText(Path.Combine(buildDir, "modinfo.json"), JsonHelper.FormatJson(modInfo), new UTF8Encoding(false));

    Log("📝 Saving merged translations...", ConsoleColor.Cyan);
    foreach (var (relativePath, mergedData) in mergedFiles)
    {
        var targetPath = Path.Combine(buildDir, relativePath.Replace("/", Path.DirectorySeparatorChar.ToString()));
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        File.WriteAllText(targetPath, JsonHelper.FormatJson(mergedData), new UTF8Encoding(false));
    }

    var packedMods = modStats.OrderBy(s => s.name, StringComparer.Ordinal).ToList();
    var incompleteMods = packedMods.Where(s => !s.complete).ToList();
    var leftOut = skippedMods.OrderBy(s => s.name, StringComparer.Ordinal).ToList();
    var (changelogForZip, changelogForDist) = BuildChangelog(version, packedMods, incompleteMods, leftOut, distDir);
    var changelogFilePath = Path.Combine(distDir, $"changelog_{version}.txt");
    File.WriteAllText(changelogFilePath, changelogForDist, new UTF8Encoding(false));
    File.WriteAllText(Path.Combine(buildDir, "changelog.txt"), changelogForZip, new UTF8Encoding(false));

    var reloaderDllPath = BuildTranslationReloader(baseDir);
    var zipPath = Path.Combine(distDir, $"{packName}.zip");
    if (File.Exists(zipPath)) File.Delete(zipPath);
    Log("📦 Creating ZIP...", ConsoleColor.Cyan);
    using (var archive = new ZipArchive(File.Create(zipPath), ZipArchiveMode.Create))
    {
        foreach (var file in Directory.EnumerateFiles(buildDir, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            AddFile(archive, Path.GetRelativePath(buildDir, file).Replace("\\", "/"), file);
        }
        var modiconPath = Path.Combine(baseDir, Paths.ModIcon);
        if (File.Exists(modiconPath))
        {
            AddFile(archive, Path.GetFileName(Paths.ModIcon), modiconPath);
        }
        if (reloaderDllPath != null)
        {
            AddFile(archive, Path.GetFileName(reloaderDllPath), reloaderDllPath);
            Log("🔧 Added TranslationReloader.dll", ConsoleColor.Cyan);
        }
    }

    Directory.Delete(buildDir, true);
    if (saveHistory)
    {
        SaveBuildHistory(version, packedMods, distDir);
    }
    else
    {
        Log("⚠️  Build history not saved (--no-history)", ConsoleColor.DarkYellow);
    }

    Log($"\n✅ Built pack: {zipPath}", ConsoleColor.Green);
    Log($"📝 Changelog: {changelogFilePath}", ConsoleColor.Gray);
    Log($"\n✅ Packed mods ({packedMods.Count}), of them forced partly translated ({incompleteMods.Count})", ConsoleColor.Gray);
    foreach (var stat in incompleteMods)
    {
        Log($"   - {stat.name}: {Percent(stat.percent)} ({stat.translated}/{stat.total} translated)", ConsoleColor.Gray);
    }
    if (leftOut.Count > 0)
    {
        Log($"⏭️  Left out for missing texts ({leftOut.Count}): {string.Join(", ", leftOut.Select(s => s.name))}", ConsoleColor.Gray);
    }
}

void AddFile(ZipArchive archive, string entryName, string path)
{
    var entry = archive.CreateEntry(entryName, CompressionLevel.SmallestSize);
    using var entryStream = entry.Open();
    using var fileStream = File.OpenRead(path);
    fileStream.CopyTo(entryStream);
}

(string changelogForZip, string changelogForDist) BuildChangelog(
    string version,
    List<(string name, string version, string hash, int translated, int total, double percent, bool complete)> packedMods,
    List<(string name, string version, string hash, int translated, int total, double percent, bool complete)> incompleteMods,
    List<(string name, string version, double percent)> leftOut,
    string distDir)
{
    var historyPath = Path.Combine(distDir, Paths.BuildHistory);
    Dictionary<string, (string version, string hash)>? previousMods = null;
    if (File.Exists(historyPath))
    {
        try
        {
            var history = NJson.Linq.JArray.Parse(File.ReadAllText(historyPath));
            if (history.Count > 0 && history[0]?["mods"] is NJson.Linq.JArray mods)
            {
                previousMods = [];
                foreach (var mod in mods.OfType<NJson.Linq.JObject>())
                {
                    if (mod["name"]?.ToString() is { } name && mod["version"]?.ToString() is { } ver && mod["hash"]?.ToString() is { } hash)
                    {
                        previousMods[name] = (ver, hash);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log($"⚠️  Failed to load previous build history: {ex.Message}", ConsoleColor.DarkYellow);
        }
    }

    var addedMods = new List<(string name, string version)>();
    var updatedMods = new List<(string name, string oldVersion, string newVersion)>();
    var fixedMods = new List<(string name, string version)>();
    foreach (var mod in packedMods)
    {
        if (previousMods == null || !previousMods.TryGetValue(mod.name, out var previous))
        {
            addedMods.Add((mod.name, mod.version));
        }
        else if (previous.version != mod.version)
        {
            updatedMods.Add((mod.name, previous.version, mod.version));
        }
        else if (previous.hash != mod.hash)
        {
            fixedMods.Add((mod.name, mod.version));
        }
    }

    var zipReport = new StringBuilder();
    zipReport.AppendLine($"📦 Polish Translations Pack v{version}");
    zipReport.AppendLine();
    void Section(string title, IEnumerable<string> lines)
    {
        var list = lines.ToList();
        if (list.Count == 0) return;
        zipReport.AppendLine(title);
        foreach (var line in list) zipReport.AppendLine(line);
        zipReport.AppendLine();
    }
    Section("✅ Added translations:", addedMods.OrderBy(m => m.name, StringComparer.Ordinal).Select(m => $"- {m.name} v{m.version}"));
    Section("🔄 Updated translations:", updatedMods.OrderBy(m => m.name, StringComparer.Ordinal).Select(m => $"- {m.name}: v{m.oldVersion} → v{m.newVersion}"));
    Section("🔧 Translation fixes:", fixedMods.OrderBy(m => m.name, StringComparer.Ordinal).Select(m => $"- {m.name} v{m.version}"));
    if (addedMods.Count == 0 && updatedMods.Count == 0 && fixedMods.Count == 0)
    {
        zipReport.AppendLine("✅ Included translations:");
    }
    else
    {
        zipReport.AppendLine();
        zipReport.AppendLine("📋 Full list of included mods:");
    }
    foreach (var mod in packedMods)
    {
        zipReport.AppendLine($"- {mod.name} v{mod.version}" + (mod.complete ? "" : $" (partly: {Percent(mod.percent)})"));
    }
    if (incompleteMods.Count > 0)
    {
        // D-875 and D-934 of Rusty Scriptorium: a partly translated mod is in the pack only when the team forced it, with what is translated; the rest
        // shows in English in the game.
        zipReport.AppendLine();
        zipReport.AppendLine("🟡 Partly translated (the untranslated texts stay in English):");
        foreach (var mod in incompleteMods)
        {
            zipReport.AppendLine($"- {mod.name} v{mod.version}: partly: {Percent(mod.percent)} ({mod.translated}/{mod.total})");
        }
    }
    if (leftOut.Count > 0)
    {
        // Short: the name and version, the share only when something is translated.
        zipReport.AppendLine();
        zipReport.AppendLine("⏭️ Not in this release (translation incomplete):");
        foreach (var mod in leftOut)
        {
            zipReport.AppendLine($"- {mod.name} v{mod.version}" + (mod.percent > 0 ? $" ({Percent(mod.percent)})" : ""));
        }
    }

    var report = zipReport.ToString().TrimEnd();
    return (report, report);
}

void SaveBuildHistory(string version, List<(string name, string version, string hash, int translated, int total, double percent, bool complete)> packedMods, string distDir)
{
    var historyPath = Path.Combine(distDir, Paths.BuildHistory);
    var history = File.Exists(historyPath) ? NJson.Linq.JArray.Parse(File.ReadAllText(historyPath)) : new NJson.Linq.JArray();
    history.Insert(0, new NJson.Linq.JObject
    {
        ["version"] = version,
        ["date"] = DateTime.UtcNow.ToString("yyyy-MM-dd"),
        ["timestamp"] = DateTime.UtcNow.ToString("o"),
        ["modsCount"] = packedMods.Count,
        ["mods"] = new NJson.Linq.JArray(packedMods.Select(m => new NJson.Linq.JObject
        {
            ["name"] = m.name,
            ["version"] = m.version,
            ["hash"] = m.hash,
            ["translated"] = m.translated,
            ["total"] = m.total,
            ["percent"] = m.percent
        }).ToArray())
    });
    File.WriteAllText(historyPath, JsonHelper.FormatJson(history), new UTF8Encoding(false));
    Log($"📊 Build history saved to {Paths.DistFolder}/{Paths.BuildHistory}", ConsoleColor.Gray);
}

// A share in per cent the way the changelog writes it: one decimal, invariant ("93.4%").
string Percent(double value) => value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";

string? Option(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;

switch (args.Length == 0 ? "help" : args[0].ToLowerInvariant())
{
    case "build":
        BuildModPack(args.Length > 1 ? args[1] : null, Option("--language") ?? "pl", saveHistory: !args.Contains("--no-history"));
        break;
    default:
        Log("Available commands:", ConsoleColor.White);
        Log("  dotnet tools/build/mods.cs build <version> [--no-history] [--language <code>]", ConsoleColor.Gray);
        break;
}

static class JsonHelper
{
    public static string FormatJson(NJson.Linq.JToken token)
    {
        var sb = new StringBuilder();
        using (var sw = new StringWriter(sb))
        using (var writer = new NJson.JsonTextWriter(sw))
        {
            writer.Formatting = NJson.Formatting.Indented;
            writer.Indentation = 4;
            writer.IndentChar = ' ';
            token.WriteTo(writer);
        }
        return sb.ToString().Replace("\r\n", "\n") + "\n";
    }
}

static class Paths
{
    public const string PackJson = "pack.json";
    public const string ContributorsFile = "contributors.json";
    public const string BuildHistory = "build-history.json";
    // The files of the tool, under tools/ of the repository (the workshop writes game/, mods/ and the root files).
    public const string ModIcon = "tools/build/modicon.png";
    public const string Translators = "tools/build/translators.txt";
    public const string DistFolder = "tools/dist";
    public const string TranslationReloaderFolder = "tools/TranslationReloader";
}
