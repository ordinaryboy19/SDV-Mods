# DynamicCsRunner

A **Stardew Valley** SMAPI mod that lets you run inline C# expressions or execute `.cs` script files directly from the SMAPI console using Roslyn scripting.

## Features

- **Inline C# execution:** Run quick snippets directly from the SMAPI console (`cs <code>`), with backtick-to-quote conversion (`` ` `` → `"`) for convenient console input.
- **Script files with arguments:** Run `.cs` scripts from the mod's `scripts/` folder, the mod root, or an absolute path (`cs --script <file.cs> [args...]`).
- **Automatic script caching:** Compiles and caches script delegates keyed by file `LastWriteUtc` timestamp, with a `--clear-cache` command to reset on demand.
- **Game & SMAPI context (`ScriptGlobals`):** Scripts get direct access to `Mod`, `Monitor`, `Helper`, `Args`, `Player` (`Game1.player`), and `Location` (`Game1.currentLocation`).
- **Multiplayer flash hook:** Listens for `LightningFlash` mod messages to trigger `Game1.flashAlpha` in the matching location.

## Installation

1. Install **Stardew Valley** and **SMAPI**.
2. Build or download **DynamicCsRunner** and place the mod folder (containing `DynamicCsRunner.dll` and `manifest.json`) into your `Stardew Valley/Mods/` directory.
3. Launch the game through SMAPI. A `scripts/` folder is created automatically inside the mod directory on startup.

## Console Commands

| Command | Description |
| :--- | :--- |
| `cs <c# code>` | Evaluate inline C# code. Use backticks (`` ` ``) instead of double quotes if SMAPI strips or alters quotes. |
| `cs --script <file.cs> [args...]` | Execute a `.cs` script file and pass optional arguments via `Args`. |
| `cs --clear-cache` | Clear all cached compiled script delegates. |
| `cs --help` | Display usage info, examples, and `.cs` files found in `scripts/`. |

## Examples

### Inline C#

```text
cs Player.Name
cs Game1.chatBox.addMessage(`Hello!`, Color.Cyan)