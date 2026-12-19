# DynamicCsRunner

Run inline C# code or execute reusable `.cs` scripts live in **Stardew Valley** via the **SMAPI console**—ideal for players experimenting with quick commands or mod authors prototyping ideas, inspecting game state, and running batch/debug scripts without recompiling a full mod.

> **Source Location:** `DynamicCsRunner` in [`ordinaryboy19/SDV-Mods`](https://github.com/ordinaryboy19/SDV-Mods/tree/main/DynamicCsRunner)

---

## Contents

- [For Players](#for-players)
  - [Installation](#installation)
  - [Console Commands](#console-commands)
  - [Examples](#examples)
  - [Safety & Multiplayer Notes](#safety--multiplayer-notes)
- [For Mod Authors](#for-mod-authors)
  - [How Script Execution & Caching Work](#how-script-execution--caching-work)
  - [Available Globals (`ScriptGlobals`)](#available-globals-scriptglobals)
  - [Pre-Loaded Assemblies & Namespaces](#pre-loaded-assemblies--namespaces)
  - [Passing Arguments (`Args`) & Writing Scripts](#passing-arguments-args--writing-scripts)
  - [Multiplayer Mod Messages (`LightningFlash`)](#multiplayer-mod-messages-lightningflash)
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
| `cs --help` | Show command help and list `.cs` files found in the `scripts/` folder. |

### Examples

```text
cs Player.Name
cs Game1.chatBox.addMessage(`Hello!`, Color.Cyan)
cs --script SupplyDrop.cs --help
cs --script BatchRunnerV2.cs my_commands.txt
cs --clear-cache