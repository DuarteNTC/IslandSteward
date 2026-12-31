<p align="center">
  <img src="docs/images/banner.png" alt="Island Steward: your Island Sanctuary, planned and looked after. A Dalamud plugin for FINAL FANTASY XIV." width="100%">
</p>

<p align="center">
  <a href="https://github.com/DuarteNTC/IslandSteward/actions/workflows/build.yml"><img src="https://github.com/DuarteNTC/IslandSteward/actions/workflows/build.yml/badge.svg" alt="Build status"></a>
  <img src="https://img.shields.io/badge/Dalamud_API-15-ffb02e" alt="Dalamud API 15">
  <img src="https://img.shields.io/badge/status-early_testing-c4632a" alt="Status: early testing">
</p>

**Island Steward looks at your Island Sanctuary, works out what it needs, and does the chores for you.**

An island has a lot to keep track of: animals to feed, crops to plant, granaries to send out, buildings to upgrade, and a workshop agenda that needs the right materials on the right day. Island Steward starts from the workshops. It picks the crafts that should earn the most cowries, works backwards to everything their recipes need, and then goes and gets it.

It only acts when you press a button, and you can stop it at any time.

> [!NOTE]
> **Built on the work of others.** All farm routes come from [Explorer's Icebox](https://github.com/LeontopodiumNivale14/Explorers-Icebox) by Ice, the workshop supply data from [Overseas Casuals](https://github.com/Overseas-Casuals/recs-bot-java), and many island facts from the [FFXIV wiki](https://ffxiv.consolegameswiki.com/wiki/Island_Sanctuary). See the [credits](#credits) for everyone.

> [!WARNING]
> **This is an early version.** Some parts have not been tried in the game yet, see [What works today](#what-works-today). Stay at the keyboard while it runs.
>
> Automating play is against the FINAL FANTASY XIV terms of service. Use it at your own risk.

**Contents:** [What it can do](#what-it-can-do) · [Do everything](#how-do-everything-works) · [What works today](#what-works-today) · [Install](#install) · [Commands and settings](#commands-and-settings) · [Questions](#questions) · [For developers](#for-developers) · [Credits](#credits) · [License](#license)

## What it can do

### See what your island needs today

The raccoon tells you how things are. Below it you see what happens next: when the animals want food, when crops are ripe, when granaries come back, and when the workshops start. Cards show your animals, crops, buildings and granaries, and a strip shows what the week earns.

Press **Do everything**, or pick a single job. **What would it do?** first lists what **Do everything** would do now, and does not start anything.

<img src="docs/images/today.png" alt="The Today page: a raccoon says what the island needs, above a timeline of what happens next and cards for animals, crops, buildings and granaries" width="820">

### Plan the workshops

It plans this week and the next, hour by hour, for all your workshops. The plan takes into account popularity, supply (recorded by [Overseas Casuals](https://github.com/Overseas-Casuals/recs-bot-java)), the crafts you have unlocked, and the materials you have or can get in time. It sets aside what your next buildings need and can choose your rest days.

<img src="docs/images/workshops.png" alt="The Workshops page with the week plan and the crafts of each workshop by hour" width="820">

### Know what to get, and where

The shopping list follows every material of the planned crafts to where it comes from: what to plant and by when, which animals drop it and where they live, what to gather, and where to send the granaries. It also says whether it comes in time. If a scheduled craft would lack a crop, **Fix crops** digs up plants that nothing needs and sows the right ones. It asks you first. Plots that no craft of either week needs get a mix of the crops you will have least of.

<img src="docs/images/shopping.png" alt="The Shopping list page with each missing item, its source and the day it is needed" width="820">

### Choose the best animals

The **Pasture** page works out which animals suit you best. It plans the workshops of the next weeks with different animals, whose items and prices are known in advance, and tells you which ones to catch, where they live and when they are there next. It also shows what each food changes. If planned crafts are waiting for an item, those animals come first.

**Analyze animals** compares all 43 animals for your workshops and sorts them: needed now, best, good, not needed, or not open to you yet. **Catch** then goes to the recommended ones that are there, makes the nets, catches the animals and feeds them. Many animals only come at certain hours or in certain weather: until then the button is grey, and the page says when the next one comes. It never releases an animal.

<img src="docs/images/pasture.png" alt="The Pasture page with the animals to catch, their places and times" width="820">

### Do the island quests

The **Quests** page lists the six island quests with everything each one needs. Once a quest is open, a button does it: it goes to everyone involved, reads on, gives the first answer when asked, and completes it. If a step does not work, it stops and tells you which one. Finished quests stay on the page in green.

<img src="docs/images/quests.png" alt="The Quests page with the finished quests in green and what the next ones need" width="820">

### Farm EXP or items

- **EXP:** go around a route on the ground, one on the mountain top once you can fly, or any of 22 others. It stops at the next rank, after an hour, after a time you set as hh:mm, or when you say so, and shows the EXP per hour. When it reaches that end, it can log you out, close the game or shut down the PC, at once and without asking again.
- **Items:** click everything you want and set how many of each, or one number for all. It takes the route that gives most of it, also under water, and gathers until you have them.
- **Routes:** all 24 come from [Explorer's Icebox](https://github.com/LeontopodiumNivale14/Explorers-Icebox) by Ice, point by point.
- **Selling:** while farming EXP it can sell items that fill up. This is off by default because it cannot be undone. It keeps the amount you choose and what your workshops and next buildings need.

<img src="docs/images/farm.png" alt="The Farm EXP page with the farm routes and the items to farm" width="820">

### Follow the way to rank 20

Every tool, building, landmark, vision and quest that is left, sorted by rank: what is ready, what is waiting, and what it is waiting for.

<img src="docs/images/goals.png" alt="The Goals page listing what is left for each rank" width="820">

### Read what it did

After each run, the **History** page shows every step, what was done, what went wrong, and the cowries and EXP it cost and earned.

<img src="docs/images/history.png" alt="The History page with the steps of a Do everything run" width="820">

The **My island** page shows the state of your buildings, animals and crops: how far each plant is, whether it has water, and when it is ripe.

<sub>The pictures are drawn outside the game with data from a real island. In the game, items also have their icons.</sub>

## How "Do everything" works

```mermaid
flowchart TD
    A["1. Choose the crafts<br/>for this week and next"] --> B["What do their recipes need?"]
    B --> C["2. Collect what the animals dropped"]
    C --> D["3. Feed the animals"]
    D --> E["4. Harvest, sow and water"]
    E --> F["5. Send the granaries"]
    F --> G["6. Gather what is missing"]
    G --> H["7. Finish and upgrade buildings"]
    H --> I["8. Put the same crafts<br/>in the agenda"]
```

- If one job fails, it tells you why and goes on with the next.
- It fills empty days even if some materials are still on their way, and tells you what is missing. You can turn that off in the settings.
- You can run it every day. Days that already have crafts stay as they are, and granary days you have paid for are kept.
- After collecting, a granary goes on to the next place as soon as it has brought what the planned crafts need. Changing the place is free.

**It asks before it spends cowries.** Granary trips cost 50 cowries a day each, and seeds cost 2 cowries. You see the price first and can say no. You can turn these questions off, and back on in the settings.

It does not ask about materials: upgrades use them, and feed uses up apples. Hover over a button to see what it will do.

## What works today

Version 0.15.0.0, tested on one island at ranks 13 to 18.

| Part | In the game |
|---|---|
| Reading the island, planning and goals | ✅ Works |
| The dashboard and its timeline | ✅ Works |
| **What would it do?** | 🟡 Tested outside the game, not yet compared with a real run |
| Collecting leavings and feeding animals | ✅ Works |
| Choosing animals for the pasture | 🟡 Checked outside the game, not yet confirmed by a full pasture |
| Catching small and average-sized animals, making nets and restraints | ✅ Works. Average-sized ones often break free, so they can take many tries |
| Catching large animals, Flawless restraints | 🟡 Built, not yet run in the game |
| Sowing and watering | ✅ Works |
| Choosing the crafts and filling the agenda | ✅ Works |
| Sending the granaries | ✅ Works |
| Buying seeds | ✅ Works |
| Upgrading buildings | ✅ Works |
| Gathering what the workshops need | ✅ Works |
| Replacing plants the crafts do not need | 🧪 Not tried yet |
| Harvesting | ✅ Works |
| Finishing buildings and landmarks | ✅ Works |
| Skipping the scene when a building is finished | ✅ Works |
| Farming EXP | ✅ The flying route works, also with selling in between. The other routes are not tried yet for EXP |
| Farming items | 🟡 Works under water on the Jellyfish and Coral route. It got stuck once in ten minutes and started again from the base. The routes on the ground and in the caves are not tried yet |
| Logging out after farming | ✅ Works |
| Closing the game after farming | ✅ Works |
| Shutting down the PC after farming | 🧪 Not tried yet |
| Selling | ✅ Works |
| Doing island quests | 🧪 Not tried yet |
| Flying | ✅ Works |

**Planned:** calling and petting animals, crafting island tools, and building new plots and landmarks.

## Install

You need:

- The game started through [XIVLauncher](https://goatcorp.github.io/) with Dalamud turned on
- The [MappingTheRealm](https://github.com/PunishXIV/MappingTheRealm) plugin, which finds the way for your character. Without it you can still see the plans. It replaces vnavmesh, which is no longer kept up.
- Your own Island Sanctuary

Then:

1. In the game, open `/xlsettings` > **Experimental**.
2. Under **Custom Plugin Repositories**, add both links, press **+** after each one, and save:
   ```
   https://raw.githubusercontent.com/DuarteNTC/IslandSteward/main/repo.json
   https://love.puni.sh/ment.json
   ```
   The second one is the repository of MappingTheRealm. Skip it if you already have that plugin.
3. Open `/xlplugins`, search for **Island Steward** and **MappingTheRealm**, and install both. If you still have vnavmesh, turn it off.
4. Travel to your island. The window opens by itself.

If Island Steward is not in the list, look at the [releases](https://github.com/DuarteNTC/IslandSteward/releases). If there is none yet, you can build it yourself, see [For developers](#for-developers).

The first job that needs to walk may wait a few minutes while MappingTheRealm makes a map of your island. After that, it notices new buildings and open gates by itself.

## Commands and settings

| Command | What it does |
|---|---|
| `/steward` | Opens the window |
| `/steward stop` | Stops what the plugin is doing |
| `/steward config` | Opens the settings |

In the settings you can choose:

- whether the window opens when you arrive
- whether you ride the company chocobo or a random mount
- whether it flies when the island allows it
- whether it skips the scene when a building or landmark is finished
- whether it picks next week's rest days
- whether it fills the agenda before all materials are there (they are only used when a craft starts)
- how long the granaries go out for, from 1 to 7 days
- whether tending the crops also replaces plants the crafts do not need
- whether it asks before spending cowries on granaries and on seeds, and before replacing plants

## Questions

**Can I use it together with visland or Explorer's Icebox?**
Yes, but do not let two plugins control your character at the same time.

**Why does it not fly?**
Flying on the island needs rank 10 and the quest "The Land, Wind, and Sea". The **My island** page shows what is missing.

**How good are the workshop plans?**
In a test outside the game over 100 seasons, with unlimited materials, they were worth about the same as the community agendas from Overseas Casuals: 100.3% on average, 98% at worst. On a real island, the materials you have make the difference.

**Does it send my data anywhere?**
No. Settings, history and the state of your island are saved on your PC, in `%AppData%\XIVLauncher\pluginConfigs`.

**Something went wrong. What now?**
Press **Stop** or type `/steward stop`. Then [open an issue](https://github.com/DuarteNTC/IslandSteward/issues) with what you pressed, what happened, and the lines from the **History** page.

## For developers

<details>
<summary>Folders, build, tests and releases</summary>

### Folders

| Folder | Content |
|---|---|
| `IslandSteward/Game` | Reads the island from game memory into a snapshot, and holds the actions in the game |
| `IslandSteward/Planning` | Turns a snapshot into goals, chores and an agenda. It does not touch the game, so it can be tested |
| `IslandSteward/Automation` | The jobs, movement, and a recorder that shows what the game does when you do something by hand |
| `IslandSteward/Windows` | The dashboard and the settings |
| `IslandSteward/Data` | Costs, ranks, places and seasons, made by the scripts in `tools` |
| `tools/Checks` | Tests for the planning code |
| `tools/Preview` | Draws the dashboard outside the game |
| `tools/make_art.py` | Makes `images` out of the pictures and fonts in `design/v2` |
| `images` | The icon, the pictures of the windows in one file, and the fonts |
| `design` | Mocks and icon drafts |

### Build and test

This needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [Git](https://git-scm.com/), and a game started at least once through XIVLauncher.

```
git clone https://github.com/DuarteNTC/IslandSteward.git
cd IslandSteward
dotnet build IslandSteward.slnx
dotnet run -c Release --project tools/Checks
```

To load your own build, open `/xlsettings` > **Experimental**, add the full path of `IslandSteward\IslandSteward\bin\x64\Debug\IslandSteward.dll` under **Dev Plugin Locations**, press **+** and save. Then turn it on in `/xlplugins` > **Dev Tools** > **Installed Dev Plugins**. Turn off the installed copy first.

To print the plan for a real island, pass the snapshot the plugin saved:

```
dotnet run -c Release --project tools/Checks -- "%AppData%\XIVLauncher\pluginConfigs\IslandSteward\island-XXXX.json"
```

### Release

Raise `<Version>` in `IslandSteward/IslandSteward.csproj` and push a matching tag, such as `v0.12.2.0`. GitHub Actions then builds the plugin, creates the release and updates `repo.json`. A tag such as `testing-v0.12.3.0` makes a testing release.

</details>

## Credits

Island Steward would not exist without these people and projects. Thank you!

### Used directly

These are parts of the plugin that others made. The data was taken over as it is and only brought into the plugin's own format.

| From | What it is here | Where | License |
|---|---|---|---|
| [Explorer's Icebox](https://github.com/LeontopodiumNivale14/Explorers-Icebox) by Ice | All 24 farm routes and the way to the export shop: every point, spot and stop | [`farm-routes.json`](IslandSteward/Data/farm-routes.json) | AGPL-3.0 |
| [Overseas Casuals](https://github.com/Overseas-Casuals/recs-bot-java) | The day each workshop craft peaks, for 100 seasons | [`workshop.json`](IslandSteward/Data/workshop.json) | None stated |
| [FINAL FANTASY XIV Online Wiki](https://ffxiv.consolegameswiki.com/wiki/Island_Sanctuary) and its editors | EXP values, ranks, where items come from, and where and when animals appear | [`island.json`](IslandSteward/Data/island.json), [`animals.json`](IslandSteward/Data/animals.json), [`places.json`](IslandSteward/Data/places.json) | See the wiki |
| [Alegreya](https://github.com/huertatipografica/Alegreya) and [Alegreya Sans](https://github.com/huertatipografica/Alegreya-Sans) by Huerta Tipográfica | The fonts of the windows, cut down to the letters they need | [`images/fonts`](images/fonts) | SIL Open Font License 1.1 |
| The game files of FINAL FANTASY XIV | Names, recipes, prices, popularity and positions | The same files | © SQUARE ENIX |

If you made one of these and want something changed or removed, please [open an issue](https://github.com/DuarteNTC/IslandSteward/issues).

### Needed to run

- [MappingTheRealm](https://github.com/PunishXIV/MappingTheRealm) by Knightmore and Puni.sh: finds the paths and moves the character. It began as a fork of [vnavmesh](https://github.com/awgil/ffxiv_navmesh) by veyn, which did this until version 0.14
- [Dalamud](https://github.com/goatcorp/Dalamud) and [XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher) by goatcorp: make plugins possible
- [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs) and [Lumina](https://github.com/NotAdam/Lumina): read the game's memory and files
- [SamplePlugin](https://github.com/goatcorp/SamplePlugin), [DalamudPackager](https://github.com/goatcorp/DalamudPackager) and [build-dalamud-plugin](https://github.com/redstrate/build-dalamud-plugin): showed how to set up, build and release a plugin

### Learned from

Reading these projects and guides showed how things work.

- [visland](https://github.com/awgil/ffxiv_visland) by veyn: how the island's windows, granaries, workshops and export shop are controlled
- [Explorer's Icebox](https://github.com/LeontopodiumNivale14/Explorers-Icebox) by Ice: how gathering, tools and Isle Return are used
- [Explorer's Icebox Plus](https://github.com/kaldigo/ExplorersIceboxPlus) by kaldigo: how long routes take
- [WorkshopOptimizerPlugin](https://github.com/belzaru17/WorkshopOptimizerPlugin) by belzaru17, [AutoMammetHQ](https://github.com/Cholik/AutoMammetHQ) by Cholik, and [ffxiv-island-sanctuary](https://github.com/ban-lee/ffxiv-island-sanctuary) by ban-lee: how the workshop agenda and the value of crafts work
- [TextAdvance](https://github.com/NightmareXIV/TextAdvance) and [ECommons](https://github.com/NightmareXIV/ECommons) by NightmareXIV: how quest windows, item requests and scenes are handled
- Pasture guides by [FFXIV Guild](https://ffxivguild.com/ffxiv-island-sanctuary-pasture-animals-guide/) ([best animals](https://ffxivguild.com/ffxiv-island-sanctuary-best-animal-setup-pasture/)) and [TechRaptor](https://techraptor.net/gaming/guides/final-fantasy-xiv-island-sanctuary-animal-guide): food, mood and animals

## License

Island Steward is free software under the [GNU Affero General Public License v3.0](LICENSE), the same license as Explorer's Icebox, whose routes it contains. The license does not cover what belongs to others: the data from Overseas Casuals and the wiki, and the names and data of the game.

Island Steward is a fan project and is not affiliated with Square Enix. FINAL FANTASY XIV © SQUARE ENIX.
