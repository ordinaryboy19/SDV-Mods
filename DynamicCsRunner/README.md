# DynamicCsRunner

Run inline C# code or execute reusable `.cs` scripts live in **Stardew Valley** via the **SMAPI console**—ideal for players experimenting with quick commands or mod authors prototyping ideas, inspecting game state, patching methods with **Harmony**, and running batch/debug scripts without recompiling a full mod.

> **Source Location:** `DynamicCsRunner` in [`ordinaryboy19/SDV-Mods`](https://github.com/ordinaryboy19/SDV-Mods/tree/main/DynamicCsRunner)

---

## Contents

- [For Players](#for-players)
  - [Installation](#installation)
  - [Console Commands](#console-commands)
  - [Examples](#examples)
  - [For Players Notes](#for-players-notes)
  - [Safety & Multiplayer Notes](#safety--multiplayer-notes)
- [For Mod Authors](#for-mod-authors)
  - [How Script Execution & Caching Work](#how-script-execution--caching-work)
  - [Available Globals (`ScriptGlobals`)](#available-globals-scriptglobals)
  - [Running Scripts Without Reflection](#running-scripts-without-reflection)
  - [Pre-Loaded Assemblies & Namespaces (Including Harmony)](#pre-loaded-assemblies--namespaces-including-harmony)
  - [Harmony Scripting Notes](#harmony-scripting-notes)
  - [Passing Arguments (`Args`) & Writing Scripts](#passing-arguments-args--writing-scripts)
  - [Multiplayer Mod Messages (`LightningFlash`)](#multiplayer-mod-messages-lightningflash)
  - [For Mod Authors Notes](#for-mod-authors-notes)
  - [Building From Source](#building-from-source)

---

## For Players

### Installation

1. Install the latest version of **[SMAPI](https://smapi.io/)** for Stardew Valley.
2. Download **DynamicCsRunner** (from a release archive or built from source) and place the `DynamicCsRunner` folder inside your `Stardew Valley/Mods` directory.
3. Launch Stardew Valley with SMAPI. On first load, a `scripts/` folder is automatically created inside the mod folder.

### Console Commands

Run all commands from the **SMAPI console**:

| Command | Description |
| :--- | :--- |
| `cs <c# code>` | Evaluate inline C# code. Use backticks (`` ` ``) instead of double quotes (`"`) if SMAPI strips quotes. |
| `cs --script <file.cs> [args...]` | Run a `.cs` script file (searched in `scripts/`, the mod root, or a rooted path) and pass optional arguments. |
| `cs --clear-cache` | Clear cached compiled `.cs` script delegates. |
| `cs --clear-state` | Clear persistent shared state (`State`) stored across script and inline calls. |
| `cs --help` | Show command help and list `.cs` files found in the `scripts/` folder. |

### Examples

```
cs Player.Name
cs Game1.chatBox.addMessage(`Hello!`, Color.Cyan)
cs State[`lastPos`] = Player.Tile
cs GetState<Vector2>(`lastPos`)
cs --script SupplyDrop.cs --help
cs --script BatchRunnerV2.cs my_commands.txt
cs --clear-cache
cs --clear-state
```

### For Players Notes

- Place reusable `.cs` scripts inside `DynamicCsRunner/scripts/` so you can run them anytime with `cs --script <filename.cs>` and list them with `cs --help`.
- If a `.cs` file is edited on disk, `DynamicCsRunner` detects the updated file timestamp automatically on next run—or you can run `cs --clear-cache` to clear cached scripts manually.
- Values stored in `State` persist across `cs` and `cs --script` calls for the session until cleared with `cs --clear-state` or `ClearState()`.
- Inline commands that return a non-null value log `Result: <value>`, while statements or scripts returning nothing/`null` log `Executed successfully`.

### Safety & Multiplayer Notes

- Scripts execute live in-process against Stardew Valley and SMAPI with full access to game state—always back up your save before testing state mutations or live patches.
- In multiplayer sessions, test patches carefully and watch for patch ordering or prefix/postfix conflicts with other mods.
- If a script fails to compile or throws at runtime, `DynamicCsRunner` clears any stale cache entry for that script file and logs the diagnostic or exception to the SMAPI console.

## For Mod Authors

### How Script Execution & Caching Work

- Scripts run via Roslyn (`Microsoft.CodeAnalysis.CSharp.Scripting`) with `ScriptGlobals` passed as globals.
- `.cs` script files passed to `cs --script` are compiled into delegates and cached by file path and UTC last-write timestamp (`DateTime LastWriteUtc`).
- Editing a `.cs` file automatically invalidates its cache entry on next run, or you can run `cs --clear-cache` to flush all cached scripts manually.
- Active script execution tracks the current call stack (`_activeScriptStack`) and enforces a maximum call depth (`MaxScriptCallDepth = 16`), throwing an `InvalidOperationException` on circular or overly deep script chains instead of overflowing the stack.

### Available Globals (`ScriptGlobals`)

Inside scripts and inline expressions, you have direct access to:

- `Runner` (`IScriptRunner`—exposes `RunScriptFile`, `TryRunScriptFile`, and `RunCSharp`)
- `Mod` (`Mod` instance)
- `Monitor` (`IMonitor`)
- `Helper` (`IModHelper`)
- `Args` (`string[]`)
- `State` (`Dictionary<string, object?>` shared across calls)
- `Player` (`Game1.player`)
- `Location` (`Game1.currentLocation`)
- State helpers: `SetState(key, value)`, `GetState<T>(key, fallback = default)`, `TryGetState<T>(key, out value)`, `RemoveState(key)`, and `ClearState()`
- Script helpers: `RunScript(scriptPathOrName, params string[] args)` and `TryRunScript(scriptPathOrName, out result, params string[] args)`

### Running Scripts Without Reflection

Scripts can invoke other `.cs` scripts or inline C# directly without reflection via `ScriptGlobals` or `Runner` (`IScriptRunner`):

```
// Run another script and get its return value (throws if not found or on error)
var dropResult = RunScript("SupplyDrop.cs", "--count", "3");

// Or use TryRunScript / Runner.TryRunScriptFile for safe execution
if (TryRunScript("BatchRunnerV2.cs", out var batchResult, "my_commands.txt"))
{
    Monitor.Log($"Batch result: {batchResult}", LogLevel.Info);
}

// Run inline C# via Runner
Runner.RunCSharp("Game1.chatBox.addMessage(`Chained!`, Color.Yellow)");
```

### Pre-Loaded Assemblies & Namespaces (Including Harmony)

- Assemblies: Core .NET/LINQ assemblies, Stardew Valley, SMAPI, MonoGame/XNA (`Vector2`), `DynamicCsRunner`, and `0Harmony` (resolved at runtime via `ResolveHarmonyAssembly()` when available in `AppDomain` or SMAPI/base directories and added to Roslyn `ScriptOptions` references).
- Namespaces: Standard `.NET`, `Microsoft.Xna.Framework.*`, `StardewModdingAPI.*`, `StardewValley.*` sub-namespaces, `HarmonyLib`, and `DynamicCsRunner`.

### Harmony Scripting Notes

- Because `0Harmony` is attached to Roslyn `ScriptOptions` when resolved, scripts can use `using HarmonyLib;` to construct `Harmony`, `HarmonyMethod`, and `AccessTools` patches live during a session.
- If `0Harmony` is not present or loaded in the current session, `DynamicCsRunner` logs a warning and scripts referencing `HarmonyLib` will fail compilation until `0Harmony` is available.
- When patching methods with `ref` arguments (such as `ref LanguageCode language`), prefer typed prefix parameter signatures with `ref` over `object[] __args` so parameter mutations bind reliably.

### Passing Arguments (`Args`) & Writing Scripts

- Any extra tokens after `<file.cs>` in `cs --script <file.cs> [args...]` (or passed to `RunScript` / `TryRunScript`) are available in `Args` (`string[]`).
- Return a non-null value or expression from a script/command to log `Result: <value>`, or return nothing / `null` to log `Executed successfully.`.

### Multiplayer Mod Messages (`LightningFlash`)

- `DynamicCsRunner` listens for `ModMessageReceived` events from its own `UniqueID` with message type `"LightningFlash"` and payload `LightningFlashMessage(float Alpha, string LocationName)`, updating `Game1.flashAlpha` when in the matching location.

### For Mod Authors Notes

- Setting `<EnableHarmony>true</EnableHarmony>` in `DynamicCsRunner.csproj` enables Harmony support in the project build configuration, while `ResolveHarmonyAssembly()` in `ModEntry.cs` ensures Roslyn's `ScriptOptions` actually receives the `0Harmony` metadata reference at runtime.
- Roslyn compiles scripts against the explicit assemblies added to `ScriptOptions` in `GetScriptOptions()`—if a script needs an assembly not in that list, add it there or resolve it via reflection in your script.
- When patching methods with `ref` parameters (such as `ref LanguageCode language`), bind directly to typed `ref` parameters in the prefix method rather than mutating an `object[] __args` array, which can fail to write back `ByRef` arguments.
- Use distinct patch IDs in scripts (and unpatch prior hooks before re-patching if re-running a script) so repeated runs do not stack duplicate prefixes or collide with standalone SMAPI mods.
- Snapshot mutable game collections (such as `ToList()`) and guard against null entries or unloaded world/menu states when writing diagnostic or inspection scripts.

### Building From Source

- Ensure `<EnableHarmony>true</EnableHarmony>` is set in `DynamicCsRunner.csproj` if building with Harmony support.
- Build the project with `dotnet build` (or your IDE build configuration) targeting your SMAPI / Stardew Valley references.