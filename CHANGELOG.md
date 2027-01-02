# Changelog

What changed in each release, newest first. Downloads are on the [releases page](https://github.com/gahehe/GameHelper2Fork/releases).

Release names have two parts: `1.0-v1.0.12` is release `v1.0.12` for Path of Exile 2 version `1.0`.

## Path of Exile 2 1.0

### [1.0-v1.0.17] - 2027-01-02

**Added**

- **ExpeditionHelper**, a new plugin that calculates the best places for the explosives of an expedition:
  - Press F8 near an expedition. The key can be changed in the plugin's settings.
  - Numbered spots, blast circles and fuses are drawn on the ground and on the large map. The next spot is green and moves on with each explosive you place.
  - The route stays until you press the key again, set off the explosives or leave the area. With some explosives placed, it goes on from the last one.
  - Fuses are led around walls like in the game. The number of explosives comes from the game. Bonuses to blast radius and fuse length are read from the current map, but were not tested with such a map yet.
  - Runeshapes count with the price of the reward you inscribed, or of the best one they offer. This needs LootValue.
  - Choose between the best total, chests first and monsters first, and change what each kind of marker is worth. The default values come from one recorded expedition.

### [1.0-v1.0.16] - 2027-01-01

**Fixed**

- The overlay no longer freezes on maps with very many objects, such as some Act 6 areas. **Radar** and **LootValue** search for far away objects with much less CPU, and share one search.
- Two lists in the core settings grew with every start and slowed the overlay down. Repeated entries are removed at the next start, your own entries are kept.

### [1.0-v1.0.15] - 2027-01-01

**Added**

- **OffsetHelper** finds more of what a game patch breaks:
  - It compares values that have to agree, for the core and for five plugins, and often names the new position.
  - Structures with values that nothing verified are shown as "Partly checked" instead of intact.
- `GameHelper.exe --check` tests the patterns and offsets without the overlay window. The README explains how to use it.

**Changed**

- The environment variable `GH_OFFSET_DUMP` is replaced by `GameHelper.exe --check`.

**Fixed**

- **Radar:** the map no longer disappears when the game reorders its windows. The same fix applies to the Currency Exchange and Ritual windows in LootValue, the honour and water display in SekhemaHelper, and the Conqueror mission window in Atlas2.
- The list of character and monster stats matches the current game version. **ChaosTrialHelper** and **SekhemaHelper** rated with wrong resistances, life and energy shield. Flask charges, rage, hidden monsters and "cannot be damaged" were read from the wrong stats too.
- **OffsetHelper:** correct values under Recovery hints no longer show Life as degraded.

**After the update**

- If you added monster markers that filter by a stat, choose the stat again. The saved number now means a different stat.

### [1.0-v1.0.14] - 2027-01-01

**Added**

- **ChaosTrialHelper**, a new plugin for the Trial of Chaos:
  - Rates the three offered modifiers, marks the safest one and shows what each one does.
  - Rates resistances, Chaos damage, elemental damage and energy shield from your character. Every rating can be changed.
  - Lists the modifiers you have taken at the left screen edge. The list survives an overlay restart.
  - Wagers are not rated.
- **HealthBars:** rare and unique monsters with a dangerous modifier get their own healthbar color and a frame. 117 modifiers can be chosen, 22 are on by default.
- **PreloadAlert:** a default list with 229 area bosses, rogue exiles, Azmeri spirits, strongboxes and the campaign supplies chest. Your own entries are kept.
- **LootValue:** the large map shows up to three rewards per runestone, with their value and the number of runes needed.

**Changed**

- **PreloadAlert:** the window stays visible while the mouse is over it.

**Fixed**

- The overlay notices area changes again, and finds the files of the current area. PreloadAlert could not show anything without this.
- **ConquerorHelper:** recruit offers are labelled again on the campaign map.

### [1.0-v1.0.13] - 2027-01-01

**Added**

- **ConquerorHelper:** open recruit offers on the campaign world map are labelled with the troop, the units left, the total cost and how many you own. You can turn the labels off in the plugin's settings.

**Changed**

- **ConquerorHelper:** everything the plugin draws is hidden while the game is out of focus. It stays visible while you use the GameHelper window.

**Fixed**

- **ConquerorHelper:** mission windows are found even after the game reorders the windows on the world map.

### [1.0-v1.0.12] - 2026-12-28

**Fixed**

- **ConquerorHelper:** missions, sieges included, are recognised before the game has loaded your army. A hint asks you to open your Bastion once to load it.

### [1.0-v1.0.11] - 2026-12-27

**Added**

- **ConquerorHelper**, a new plugin for Conqueror missions in the campaign and on the Atlas:
  - Suggests an army from the troops you own and explains why each troop fits.
  - Marks wrong troops red, missing ones yellow and the reserves to bring in green.
  - Labels each battlefield outline with the troop that goes there. Siege missions keep the Catapult's spot free.
  - Records your real losses next to its estimates. The estimates are rough.

**Changed**

- **Atlas2:** map names and routes are hidden while a Conqueror mission or the army panel is open.

### [1.0-v1.0.10] - 2026-12-27

**Added**

- **LootValue:** a list of valuable ground items on the left side of the screen, most valuable first. Arrows show the direction, and one to three arrowheads show the distance.
- **LootValue:** stacks of 3 or more currency or crafting items are listed even below the minimum value. Gold and Scrolls of Wisdom are left out.
- **LootValue:** settings for the list's minimum value (10 ex by default), position and font size.

### [1.0-v1.0.9] - 2026-12-25

**Added**

- Updates from inside the overlay. It checks at startup and every 15 minutes, shows the release notes and offers **Update and restart**.
- Updates keep your settings and edited files. A failed update restores the previous version.
- An **Updates** section in the general settings to turn the checks off or run one.

This release and older ones have to be installed by hand.

### [1.0-v1.0.8] - 2026-12-25

**Added**

- **LootValue:** the league is now a dropdown. **Auto**, the default, follows the league of your character.

**Changed**

- **LootValue:** changing the league reloads prices immediately.

**Fixed**

- Controller mode is detected again. This restores the Radar maps and co-op centering with a controller.
- **LootValue:** prices show again on Ritual rewards.

### [1.0-v1.0.7] - 2026-12-24

**Added**

- **Atlas2:** map groups for Conqueror castles, Conqueror battles and Recruitment Outposts.
- **Atlas2:** player hideouts are labelled with their reward. Mirror of Kalandra, Mageblood, Headhunter, Hinekora's Lock and Divine Orb are highlighted with a path.

**Fixed**

- **Atlas2:** paths, link counts and available connections after the game patch of 2026-12-24.

### [1.0-v1.0.6] - 2026-12-23

**Added**

- **Radar:** 93 landmarks in 24 areas of Acts 5 and 6, and 11 more in Acts 1 to 4.

**Fixed**

- **SekhemaHelper:** updated room types, rewards and afflictions for 1.0.
- **SekhemaHelper:** breakable pots, urns and small chests are no longer marked as reward chests.

### [1.0-v1.0.5] - 2026-12-20

**Fixed**

- **Radar:** updated runestone and Expedition marker detection for 1.0.
- **Atlas2:** map connections also work with the standalone client.
- Updated the check for whether an object can be targeted.

### [1.0-v1.0.4] - 2026-12-18

**Added**

- **Radar:** labels for revealed Supplies Chests on the map, even when they are far away.

**Fixed**

- **Atlas2:** updated map connections and content for the current Steam version.

### [1.0-v1.0.3] - 2026-12-14

**Fixed**

- **Radar:** the map could stay blank when an area was still loading. It now appears once the area data is ready.

### [1.0-v1.0.2] - 2026-12-12

**Fixed**

- **Atlas2:** updated map detection for the 1.0 Atlas, including maps in the fog.
- **LootValue, SekhemaHelper:** updated how text is read from the game's windows.

### [1.0-v1.0.1] - 2026-12-12

**Fixed**

- Updated for the 1.0 hotfix of 2026-12-12: areas, entities, player data, skills and game windows.
- Updated the campaign map pages for Acts 5 and 6.

### [1.0-v1.0.0] - 2026-12-11

**Fixed**

- Updated area change detection for the 1.0 launch.

## Path of Exile 2 0.5.5

### [0.5.5-v1.0.2] - 2026-11-07

**Added**

- **OffsetHelper:** can write its results to a file, set with the environment variable `GH_OFFSET_DUMP`.

**Fixed**

- Updated areas, entities, terrain and player data for the game patch of November 2026.

### [0.5.5-v1.0.1] - 2026-10-09

**Changed**
[1.0-v1.0.17]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.17
[1.0-v1.0.15]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.15
[1.0-v1.0.14]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.14

- **LootValue:** runestone prices on the map use your chosen display currency instead of always Exalted Orbs.

### [0.5.5-v1.0.0] - 2026-09-27

The first release of this fork, based on GameHelper2 2.8.0.

**Added**

- **QuickStash**, a new plugin that moves your backpack items to the open stash or NPC shop with one key. Slots can be marked to keep.
- **SekhemaHelper**, a new plugin that scores Trial of the Sekhemas rooms, marks the best path and shows portals, levers, crystals and chests.
- **LootValue:** prices for runestones and their rewards.
- **Radar:** more landmarks, with corrected names.

**Changed**

- **Radar:** icons of opened strongboxes are removed.
- **HealthBars:** wider range for the scale setting.

## Before this fork

Versions up to 2.8.0 are in the [GameHelper2 changelog](https://github.com/Gordin/GameHelper2/blob/v2.8.0/CHANGELOG.md).

[1.0-v1.0.16]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.16
[1.0-v1.0.13]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.13
[1.0-v1.0.12]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.12
[1.0-v1.0.11]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.11
[1.0-v1.0.10]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.10
[1.0-v1.0.9]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.9
[1.0-v1.0.8]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.8
[1.0-v1.0.7]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.7
[1.0-v1.0.6]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.6
[1.0-v1.0.5]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.5
[1.0-v1.0.4]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.4
[1.0-v1.0.3]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.3
[1.0-v1.0.2]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.2
[1.0-v1.0.1]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.1
[1.0-v1.0.0]: https://github.com/gahehe/GameHelper2Fork/releases/tag/1.0-v1.0.0
[0.5.5-v1.0.2]: https://github.com/gahehe/GameHelper2Fork/releases/tag/0.5.5-v1.0.2
[0.5.5-v1.0.1]: https://github.com/gahehe/GameHelper2Fork/releases/tag/0.5.5-v1.0.1
[0.5.5-v1.0.0]: https://github.com/gahehe/GameHelper2Fork/releases/tag/0.5.5-v1.0.0
