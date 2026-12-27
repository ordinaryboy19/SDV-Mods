using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace DynamicCsRunner;

internal sealed class ModEntry : Mod, IScriptRunner
{
    private const int MaxScriptCallDepth = 16;

    private sealed record CachedScriptDelegate(DateTime LastWriteUtc, ScriptRunner<object> Runner);

    private ScriptOptions? _scriptOptions;
    private readonly Dictionary<string, CachedScriptDelegate> _scriptCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object?> _sharedState = new(StringComparer.Ordinal);
    private readonly List<string> _activeScriptStack = new();

    public override void Entry(IModHelper helper)
    {
        string scriptsDir = Path.Combine(this.Helper.DirectoryPath, "scripts");
        Directory.CreateDirectory(scriptsDir);

        helper.ConsoleCommands.Add(
            "cs",
            "Run inline C# code or execute a .cs script file.\n" +
            "Usage:\n" +
            "  cs <c# code>                    (use backticks ` instead of double quotes if SMAPI strips quotes)\n" +
            "  cs --script <file.cs> [args...] (looks in mod's 'scripts' folder, mod root, or absolute path)\n" +
            "  cs --clear-cache                (clear cached compiled scripts)\n" +
            "  cs --clear-state                (clear persistent script state)\n" +
            "  cs --help                       (show command help and list available scripts)",
            this.OnCsCommand
        );
        helper.Events.Multiplayer.ModMessageReceived += this.OnModMessageReceived;
    }

    public object? RunScriptFile(string scriptPathOrName, params string[] args)
    {
        string? resolvedPath = this.ResolveScriptPath(scriptPathOrName);
        if (resolvedPath is null)
            throw new FileNotFoundException($"Script file not found: {scriptPathOrName}", scriptPathOrName);

        return this.ExecuteScriptFileInternal(resolvedPath, args ?? Array.Empty<string>());
    }

    public bool TryRunScriptFile(string scriptPathOrName, out object? result, params string[] args)
    {
        string? resolvedPath = this.ResolveScriptPath(scriptPathOrName);
        if (resolvedPath is null)
        {
            this.Monitor.Log($"Script file not found: {scriptPathOrName}", LogLevel.Error);
            result = null;
            return false;
        }

        return this.TryExecuteScriptFileInternal(resolvedPath, args ?? Array.Empty<string>(), out result);
    }

    public object? RunCSharp(string code, params string[] args)
    {
        return this.ExecuteCSharpInternal(code, args ?? Array.Empty<string>());
    }

    private void OnCsCommand(string command, string[] args)
    {
        if (args.Length == 0 || IsHelpToken(args[0]))
        {
            this.PrintHelp();
            return;
        }

        if (IsClearCacheToken(args[0]))
        {
            this.ClearScriptCache();
            return;
        }

        if (IsClearStateToken(args[0]))
        {
            this.ClearSharedState();
            return;
        }

        if (args[0].Equals("--script", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length < 2)
            {
                this.Monitor.Log("Missing script path. Usage: cs --script <file.cs> [args...] (run 'cs --help' for details)", LogLevel.Error);
                return;
            }

            if (IsHelpToken(args[1]))
            {
                this.PrintHelp();
                return;
            }

            string? scriptPath = this.ResolveScriptPath(args[1]);
            if (scriptPath is null)
            {
                this.Monitor.Log($"Script file not found: {args[1]} (run 'cs --help' to list available scripts)", LogLevel.Error);
                return;
            }

            string[] scriptArgs = args.Skip(2).ToArray();
            if (this.TryExecuteScriptFileInternal(scriptPath, scriptArgs, out object? result))
                this.LogExecutionResult(result);
            return;
        }

        string inlineCode = string.Join(" ", args).Replace('`', '"');
        if (this.TryExecuteCSharpInternal(inlineCode, Array.Empty<string>(), out object? inlineResult))
            this.LogExecutionResult(inlineResult);
    }

    private static bool IsHelpToken(string token)
    {
        string trimmed = token.Trim();
        return trimmed.Equals("--help", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("-h", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("help", StringComparison.OrdinalIgnoreCase)
            || trimmed == "/?";
    }

    private static bool IsClearCacheToken(string token)
    {
        string trimmed = token.Trim();
        return trimmed.Equals("--clear-cache", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("clear-cache", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("--reset-cache", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsClearStateToken(string token)
    {
        string trimmed = token.Trim();
        return trimmed.Equals("--clear-state", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("clear-state", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("--reset-state", StringComparison.OrdinalIgnoreCase);
    }

    private void ClearScriptCache()
    {
        int count = this._scriptCache.Count;
        this._scriptCache.Clear();
        this.Monitor.Log($"Cleared {count} cached script(s).", LogLevel.Info);
    }

    private void ClearSharedState()
    {
        int count = this._sharedState.Count;
        this._sharedState.Clear();
        this.Monitor.Log($"Cleared {count} shared state entry/entries.", LogLevel.Info);
    }

    private void PrintHelp()
    {
        string scriptsDir = Path.Combine(this.Helper.DirectoryPath, "scripts");
        List<string> scriptFiles = Directory.Exists(scriptsDir)
            ? Directory.GetFiles(scriptsDir, "*.cs", SearchOption.TopDirectoryOnly)
                .Select(Path.GetFileName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Cast<string>()
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : new List<string>();

        string scriptsSection = scriptFiles.Count > 0
            ? string.Join(Environment.NewLine, scriptFiles.Select(f => $"  - {f}"))
            : "  (none found in scripts folder)";

        string helpText = string.Join(Environment.NewLine, new[]
        {
            "DynamicCsRunner ('cs') - Usage & Options:",
            "  cs <c# code>                    Execute inline C# (use ` instead of \" if SMAPI strips quotes)",
            "  cs --script <file.cs> [args...] Execute a .cs script with optional arguments",
            "  cs --clear-cache                Clear cached compiled scripts",
            "  cs --clear-state                Clear persistent script state",
            "  cs --help                       Show this help message and list available scripts",
            "",
            "Examples:",
            "  cs State[`counter`] = 42",
            "  cs GetState<int>(`counter`) + 8",
            "  cs --script SupplyDrop.cs --help",
            "  cs --script BatchRunnerV2.cs my_commands.txt",
            "  cs --clear-cache",
            "  cs --clear-state",
            "",
            $"Available Scripts ({scriptsDir}):",
            scriptsSection
        });

        this.Monitor.Log(helpText, LogLevel.Info);
    }

    private string? ResolveScriptPath(string rawPath)
    {
        if (Path.IsPathRooted(rawPath) && File.Exists(rawPath))
            return Path.GetFullPath(rawPath);

        string inScriptsFolder = Path.Combine(this.Helper.DirectoryPath, "scripts", rawPath);
        if (File.Exists(inScriptsFolder))
            return Path.GetFullPath(inScriptsFolder);

        string inModRoot = Path.Combine(this.Helper.DirectoryPath, rawPath);
        if (File.Exists(inModRoot))
            return Path.GetFullPath(inModRoot);

        return null;
    }

    private ScriptOptions GetScriptOptions()
    {
        if (this._scriptOptions is not null)
            return this._scriptOptions;

        Assembly? harmonyAssembly = this.ResolveHarmonyAssembly();

        var referenceList = new List<Assembly>
        {
            typeof(object).Assembly,
            typeof(Enumerable).Assembly,
            typeof(Game1).Assembly,
            typeof(IModHelper).Assembly,
            typeof(Vector2).Assembly,
            typeof(IManifest).Assembly,
            this.GetType().Assembly
        };

        if (harmonyAssembly is not null)
        {
            referenceList.Add(harmonyAssembly);
            this.Monitor.Log("Added 0Harmony assembly reference to Roslyn ScriptOptions.", LogLevel.Trace);
        }
        else
        {
            this.Monitor.Log(
                "0Harmony assembly was not found; scripts using HarmonyLib will fail to compile until 0Harmony is present.",
                LogLevel.Warn
            );
        }

        string[] imports =
        {
            // .NET Core
            "System",
            "System.Collections.Generic",
            "System.IO",
            "System.Linq",
            "System.Text",

            // MonoGame / XNA
            "Microsoft.Xna.Framework",
            "Microsoft.Xna.Framework.Graphics",
            "Microsoft.Xna.Framework.Input",

            // SMAPI
            "StardewModdingAPI",
            "StardewModdingAPI.Events",
            "StardewModdingAPI.Utilities",

            // Stardew Valley Core & Sub-namespaces
            "StardewValley",
            "StardewValley.Buffs",
            "StardewValley.Buildings",
            "StardewValley.Characters",
            "StardewValley.Locations",
            "StardewValley.Menus",
            "StardewValley.Monsters",
            "StardewValley.Objects",
            "StardewValley.TerrainFeatures",
            "StardewValley.Tools",

            // Harmony & Mod
            "HarmonyLib",
            "DynamicCsRunner"
        };

        this._scriptOptions = ScriptOptions.Default
            .AddReferences(referenceList)
            .AddImports(imports);

        return this._scriptOptions;
    }

    private Assembly? ResolveHarmonyAssembly()
    {
        Assembly? loaded = AppDomain.CurrentDomain
            .GetAssemblies()
            .FirstOrDefault(a => string.Equals(a.GetName().Name, "0Harmony", StringComparison.OrdinalIgnoreCase));

        if (loaded is not null)
            return loaded;

        string[] candidatePaths =
        {
            Path.Combine(AppContext.BaseDirectory, "0Harmony.dll"),
            Path.Combine(Path.GetDirectoryName(typeof(IModHelper).Assembly.Location) ?? string.Empty, "0Harmony.dll")
        };

        foreach (string path in candidatePaths)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                try
                {
                    return Assembly.LoadFrom(path);
                }
                catch (Exception ex)
                {
                    this.Monitor.Log($"Failed to load 0Harmony from '{path}': {ex.Message}", LogLevel.Warn);
                }
            }
        }

        return null;
    }

    private ScriptGlobals CreateGlobals(string[] args)
    {
        return new ScriptGlobals(this, this, args, this._sharedState);
    }

    private object? ExecuteScriptFileInternal(string fullPath, string[] args)
    {
        string normalizedPath = Path.GetFullPath(fullPath);

        if (this._activeScriptStack.Contains(normalizedPath, StringComparer.OrdinalIgnoreCase))
        {
            string chain = string.Join(" -> ", this._activeScriptStack.Append(normalizedPath).Select(Path.GetFileName));
            throw new InvalidOperationException($"Circular script execution detected: {chain}");
        }

        if (this._activeScriptStack.Count >= MaxScriptCallDepth)
        {
            string chain = string.Join(" -> ", this._activeScriptStack.Append(normalizedPath).Select(Path.GetFileName));
            throw new InvalidOperationException($"Maximum script call depth ({MaxScriptCallDepth}) exceeded: {chain}");
        }

        this._activeScriptStack.Add(normalizedPath);
        try
        {
            DateTime lastWriteUtc = File.GetLastWriteTimeUtc(normalizedPath);

            if (!this._scriptCache.TryGetValue(normalizedPath, out CachedScriptDelegate? cached) || cached.LastWriteUtc != lastWriteUtc)
            {
                string fileCode = File.ReadAllText(normalizedPath);
                Script<object> script = CSharpScript.Create<object>(
                    fileCode,
                    this.GetScriptOptions(),
                    globalsType: typeof(ScriptGlobals)
                );
                ScriptRunner<object> runner = script.CreateDelegate();
                cached = new CachedScriptDelegate(lastWriteUtc, runner);
                this._scriptCache[normalizedPath] = cached;
            }

            ScriptGlobals globals = this.CreateGlobals(args);
            return cached.Runner(globals).GetAwaiter().GetResult();
        }
        finally
        {
            this._activeScriptStack.RemoveAt(this._activeScriptStack.Count - 1);
        }
    }

    private bool TryExecuteScriptFileInternal(string fullPath, string[] args, out object? result)
    {
        try
        {
            result = this.ExecuteScriptFileInternal(fullPath, args);
            return true;
        }
        catch (CompilationErrorException ex)
        {
            this._scriptCache.Remove(Path.GetFullPath(fullPath));
            this.Monitor.Log(
                $"Compilation error:{Environment.NewLine}{string.Join(Environment.NewLine, ex.Diagnostics)}",
                LogLevel.Error
            );
            result = null;
            return false;
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"Runtime error:{Environment.NewLine}{ex}", LogLevel.Error);
            result = null;
            return false;
        }
    }

    private object? ExecuteCSharpInternal(string code, string[] args)
    {
        ScriptGlobals globals = this.CreateGlobals(args);
        return CSharpScript
            .EvaluateAsync(code, this.GetScriptOptions(), globals: globals)
            .GetAwaiter()
            .GetResult();
    }

    private bool TryExecuteCSharpInternal(string code, string[] args, out object? result)
    {
        try
        {
            result = this.ExecuteCSharpInternal(code, args);
            return true;
        }
        catch (CompilationErrorException ex)
        {
            this.Monitor.Log(
                $"Compilation error:{Environment.NewLine}{string.Join(Environment.NewLine, ex.Diagnostics)}",
                LogLevel.Error
            );
            result = null;
            return false;
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"Runtime error:{Environment.NewLine}{ex}", LogLevel.Error);
            result = null;
            return false;
        }
    }

    private void LogExecutionResult(object? result)
    {
        if (result is not null)
            this.Monitor.Log($"Result: {result}", LogLevel.Info);
        else
            this.Monitor.Log("Executed successfully.", LogLevel.Info);
    }

    private void OnModMessageReceived(object? sender, ModMessageReceivedEventArgs e)
    {
        if (e.FromModID != this.ModManifest.UniqueID || e.Type != "LightningFlash")
            return;

        LightningFlashMessage payload = e.ReadAs<LightningFlashMessage>();
        if (!Context.IsWorldReady || Game1.currentLocation?.NameOrUniqueName != payload.LocationName)
            return;

        Game1.flashAlpha = Math.Max(Game1.flashAlpha, payload.Alpha);
    }
}

public sealed record LightningFlashMessage(float Alpha, string LocationName);

public interface IScriptRunner
{
    object? RunScriptFile(string scriptPathOrName, params string[] args);
    bool TryRunScriptFile(string scriptPathOrName, out object? result, params string[] args);
    object? RunCSharp(string code, params string[] args);
}

public sealed class ScriptGlobals
{
    public ScriptGlobals(IScriptRunner runner, Mod mod, string[] args, Dictionary<string, object?> state)
    {
        this.Runner = runner;
        this.Mod = mod;
        this.Monitor = mod.Monitor;
        this.Helper = mod.Helper;
        this.Args = args;
        this.State = state;
    }

    public IScriptRunner Runner { get; }
    public Mod Mod { get; }
    public IMonitor Monitor { get; }
    public IModHelper Helper { get; }
    public string[] Args { get; }
    public Dictionary<string, object?> State { get; }
    public Farmer Player => Game1.player;
    public GameLocation Location => Game1.currentLocation;

    public object? RunScript(string scriptPathOrName, params string[] args) =>
        this.Runner.RunScriptFile(scriptPathOrName, args);

    public bool TryRunScript(string scriptPathOrName, out object? result, params string[] args) =>
        this.Runner.TryRunScriptFile(scriptPathOrName, out result, args);

    public void SetState(string key, object? value) =>
        this.State[key] = value;

    public T? GetState<T>(string key, T? fallback = default) =>
        this.State.TryGetValue(key, out object? value) && value is T typed ? typed : fallback;

    public bool TryGetState<T>(string key, out T? value)
    {
        if (this.State.TryGetValue(key, out object? raw) && raw is T typed)
        {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }

    public bool RemoveState(string key) => this.State.Remove(key);

    public void ClearState() => this.State.Clear();
}