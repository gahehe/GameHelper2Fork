# GameHelper2

An overlay for Path of Exile 2 on Windows. It reads the running game's memory and draws maps, item prices, health bars and mission advice on top of the game. Every feature is a plugin that you can turn on or off.

- **Game version:** Path of Exile 2 1.0
- **Download:** [latest release](https://github.com/gahehe/GameHelper2Fork/releases/latest)
- **What changed:** [CHANGELOG.md](https://github.com/gahehe/GameHelper2Fork/blob/main/CHANGELOG.md)

This is a fork of [Gordin/GameHelper2](https://github.com/Gordin/GameHelper2), based on its version 2.8.0. It is free. If you paid for it, you were scammed.

**Contents:** [Before you start](#before-you-start) | [Install](#install) | [First run](#first-run) | [Plugins](#plugins) | [Settings and updates](#settings-and-updates) | [Troubleshooting](#troubleshooting) | [Build from source](#build-from-source) | [Write a plugin](#write-a-plugin) | [Maintain the project](#maintain-the-project) | [Credits](#credits)

## Before you start

**Use it at your own risk.** This is a third-party tool that reads the game's memory, and using it may put your account at risk.

**Some plugins press keys or click for you.** All plugins are on after a fresh install, including these three:

| Plugin | What it does on its own |
| --- | --- |
| AutoHotKeyTrigger | Presses `1` at 80% life or less and `2` at 30% mana or less, whenever you are outside town and hideout. |
| PickupHelper | Left-clicks matching items under your cursor, only while you hold `F5`. |
| QuickStash | Moves the cursor and Ctrl+clicks your backpack items, only after you press `F4`. |

Turn off the ones you don't want in **Plugins** before you leave town.

The overlay closes itself after 20 seconds in a PvP battle royale area.

## Install

You need 64-bit Windows, administrator rights and the [.NET 10 Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).

1. Download the zip from the [latest release](https://github.com/gahehe/GameHelper2Fork/releases/latest).
2. Extract it. You get a folder named `GameHelper`.
3. Run `Launcher.exe` from that folder and accept the administrator prompt.
4. Start the game. The overlay attaches once the game window is open.

The launcher starts a copy of `GameHelper.exe` under a random name, so that is the name you see in Task Manager.

## First run

| Key | Action |
| --- | --- |
| `F12` | Show or hide the settings window |
| `F9` | Pause or resume all plugins |

Both keys can be changed in **General > Input Config**.

The settings window has two core pages, **General** and **Plugins**, and one page for each enabled plugin. To quit, close the settings window with its X button and confirm.

## Plugins

### Maps and navigation

| Plugin | What it does |
| --- | --- |
| **Radar** | Reveals the area layout on the large map and minimap. Shows icons for monsters, chests, bosses and league content, and draws walkable paths to points of interest. You can add your own points of interest. |
| **Atlas2** | Labels Atlas maps with their name, content and biome. Draws the shortest path to the map groups you choose, such as citadels, unique maps, Conqueror castles and player hideouts with valuable rewards. Also predicts Ritual rewards and shows Uncharted Waters ships and leylines. |
| **PreloadAlert** | Warns you when chosen content is loaded in the current area. Comes with a list of area bosses, rogue exiles, Azmeri spirits and strongboxes, and you can add your own entries. |

### Loot

| Plugin | What it does |
| --- | --- |
| **LootValue** | Shows prices on ground items, stash, inventory, Ritual rewards, the Currency Exchange and runestones. Lists valuable ground items with an arrow towards each one. Prices come from poe2scout or poe.ninja, for the league of your character. Inventory prices are off by default. |
| **PickupHelper** | Picks up the item under your cursor while you hold `F5`, if it matches your whitelist, categories or rarities. Press `Insert` to add the hovered item to the whitelist. It never moves the cursor. |
| **QuickStash** | Press `F4` with your inventory and a stash or NPC shop open to move your backpack items there. Mark the slots to keep in its settings first. |

### Combat

| Plugin | What it does |
| --- | --- |
| **ExpeditionHelper** | Press a key (F8 by default) near an expedition to calculate the best places for its explosives. Marks the numbered spots, blast circles and fuses on the ground and on the large map. Uses the explosives, blast radius and fuse length of the current map, and leads the fuses around walls like the game does. Goes for the best total, chests first or monsters first. Runeshapes count with the price of the reward you inscribed, which needs LootValue. |
| **HealthBars** | Draws health and energy shield bars for monsters and players, with optional culling range. Highlights rare and unique monsters with dangerous modifiers, and you choose which ones. Turn off the game's own health bars for the best result. |
| **PlayerBuffBar** | Shows your buffs, charges, rage and totems in up to four buff bars, with durations and stacks. |
| **AutoHotKeyTrigger** | Presses a key when your conditions are met, such as low life or a missing buff. Can also disconnect you at low life, which is off by default. Does not work with a controller. |

### League mechanics and trials

| Plugin | What it does |
| --- | --- |
| **ConquerorHelper** | Suggests which troops to bring to a Conqueror mission and where to place them, in the campaign and on the Atlas. Win and loss numbers are rough estimates. Also labels open recruit offers on the campaign map with their cost. If it says your army is not loaded, open your Bastion once. |
| **SekhemaHelper** | Scores the rooms of the Trial of the Sekhemas and marks the best path. Also marks portals, levers, crystals and chests. Comes with a Default and a No-Hit profile. Room scores and the best path are not available with a controller. |
| **ChaosTrialHelper** | Rates the three modifiers the Trialmaster offers in the Trial of Chaos, marks the safest one and says why. Resistances, Chaos damage and energy shield are rated from your character. You can change every rating. Lists the modifiers you have taken at the left screen edge. Wagers are not rated. |
| **RitualWispAlert** | Draws the range of Ritual wisps and changes the circle's color when you are inside it. |

## Settings and updates

**Updates.** The overlay checks for a new release at startup and every 15 minutes, then offers **Update and restart**. Your settings and edited files are kept, and a failed update restores the previous version. You can turn the checks off in **General > Updates**. Releases older than `1.0-v1.0.9` have to be updated by hand.

**Language.** Choose one of 11 languages in **General > Language**. Untranslated text, including most of Atlas2, stays in English. If characters show as boxes, turn on **Universal Font** in **General > Change Fonts**.

**Files.** Settings are saved when you hide the settings window or quit. They are stored next to `Launcher.exe`:

| Path | Content |
| --- | --- |
| `configs\core_settings.json` | Core settings |
| `configs\plugins.json` | Which plugins are on |
| `Plugins\<Name>\config\` | Settings of each plugin |
| `Plugins\Radar\important_tgt_files.txt` | Radar points of interest, including yours |
| `Error.log` | Details of the last crashes |

Back up these files before you extract a release over an existing folder by hand.

## Troubleshooting

| Problem | Try this |
| --- | --- |
| Nothing happens, or Windows asks for .NET | Install the .NET 10 **Runtime** for Windows **x64**. |
| `GameHelper.exe was not found` | Run `Launcher.exe` from the folder that also contains `GameHelper.exe`. |
| The overlay starts but shows nothing in game | Press `F9` in case plugins are paused. If the game was just patched, wait for a new release, because patches often move the data the overlay reads. |
| Radar icons are missing | Open the Radar settings, click anywhere on the window and hide it again. |
| Radar icons drift on the large map | Adjust **Large Map Fix** in the Radar settings. |
| No prices | Check the league and price source in the LootValue settings, then press **Refresh prices now**. |
| Low frame rate | Turn off plugins you don't use. **General > Misc Tools > Performance Profiler** shows what is slow. |

## Build from source

You need the [.NET 10 SDK for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Visual Studio is optional.

```powershell
dotnet build GameOverlay.sln -c Release
```

In Visual Studio, open `GameOverlay.sln`, select `Release` and choose **Build > Rebuild Solution**.

Then run `Launcher.exe` from:

```text
GameHelper\bin\Release\net10.0-windows\win-x64\
```

- **Always build the whole solution.** The launcher and plugins copy themselves into that folder when they build. Building only `GameHelper` leaves them out.
- **Close the overlay first.** A running overlay locks the files.
- **Your own builds never check for updates.** Only builds made by `create_release.bat` do.

### Project layout

| Path | Content |
| --- | --- |
| `GameHelper/` | The overlay: game reading, rendering, settings and plugin loading |
| `GameOffsets/` | Memory layouts and the patterns used to find game data |
| `Launcher/` | Starts the overlay and installs updates |
| `Plugins/` | One project per plugin |
| `CLAUDE.md` | Architecture notes and code conventions |

`SamplePluginTemplate`, `WorldDrawing` and `RunecraftHelper` are in `Plugins/` but are not part of the solution.

## Write a plugin

1. Copy `Plugins/SamplePluginTemplate/Changeme` to `Plugins/<Name>` and rename the project, classes and namespace. The DLL must have the same name as its folder.
2. Keep exactly one `sealed` class that derives from `PCore<TSettings>`.
3. Implement `OnEnable`, `OnDisable`, `DrawSettings`, `DrawUI` and `SaveSettings`. `DrawUI` runs every frame, so keep it fast.
4. Read game data through `Core`, for example `Core.States` and `Core.Process`.
   If the plugin has memory offsets of its own, override `CheckOffsets()` so OffsetHelper can test them. `OffsetProbe` has ready checks for windows and UI text.
5. Add the project to `GameOverlay.sln` and build the solution.

Debug builds have a **Reload Plugin** section in **General** that unloads and loads a single plugin while the overlay runs. To find the data you need, use **Data Visualization** and **Game UiExplorer** in **General > Misc Tools**.

Put user-facing text in `Plugins/<Name>/Localization/en-US.json`. See the [localization guide](GameHelper/Localization/README.md).

To add a plugin from another repository, clone it into `Plugins/`. `pull-external-plugins.bat` updates all plugins added this way.

## Maintain the project

### After a game patch

1. Start the overlay with the game running and open **General > Misc Tools > OffsetHelper**. Run a sweep and read it from the top:
   - **Cross-checks** compare values that have to agree, for the core and for each enabled plugin. A broken one often names the new position. "Not checked" says what to open or do before the next sweep.
   - **Partly checked** structures have correct pointers, and list the values that nothing verified.
2. Fix patterns in `GameOffsets/StaticOffsetsPatterns.cs` and field offsets in `GameOffsets/Objects/`. Some plugins, such as Atlas2, keep offsets of their own.
   When "Stat ids" is broken, write `GameHelper/RemoteEnums/GameStats.cs` again from the game's `Stats.dat`.
3. Rebuild and check the result in game.

To check everything without the overlay window, run this in the folder of `GameHelper.exe`, as administrator, with a character in the game:

```powershell
.\GameHelper.exe --check | Tee-Object offset-check.txt
```

It also works when patterns are broken. The steps build on each other, so repair the first `[Broken]` line first. The exit code is 0 when nothing is broken, 1 when something is, and 2 when the game could not be checked. Add `--life`, `--mana`, `--es` and `--xp` with your character's values to check those too.

### Publish a release

Tags look like `<game version>-v<release version>`, for example `1.0-v1.0.12`. The release version restarts at `v1.0.0` when the game version changes.

1. Add a section for the new tag to `CHANGELOG.md` and commit it.
2. Tag the commit.
3. Build the zip from the repository root:

   ```powershell
   .\create_release.bat <tag>
   ```

4. Push the commit and the tag.
5. Create a GitHub release for the tag in `gahehe/GameHelper2Fork`, attach the zip and mark it as the latest release. The release notes are shown in the update popup, so write them for players.

Always use the script. It stamps the tag into the build and adds `release-files.json`, which updates need to keep user changes.

## Credits

- [Gordin/GameHelper2](https://github.com/Gordin/GameHelper2), the project this fork is based on, and everyone who contributed to it.
- MordWraith for [PlayerBuffBar](https://github.com/MordWraith/PlayerBuffBar), with icons from [poe2db.tw](https://poe2db.tw/).
- [mooltik/poe2-helper](https://github.com/mooltik/poe2-helper) for Radar landmarks, used under the [MIT License](Plugins/Radar/CREDITS.md).
- [poe2scout](https://poe2scout.com) and [poe.ninja](https://poe.ninja) for item prices.
