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

> [!WARNING]
> **This is an early version.** Some parts have not been tried in the game yet, see [What works today](#what-works-today). Stay at the keyboard while it runs.
>
> Automating play is against the FINAL FANTASY XIV terms of service. Use it at your own risk.

**Contents:** [What it can do](#what-it-can-do) · [Do everything](#how-do-everything-works) · [What works today](#what-works-today) · [Install](#install) · [Commands and settings](#commands-and-settings) · [Questions](#questions) · [For developers](#for-developers) · [Credits](#credits)

## What it can do

### See what your island needs today

One page shows your animals, crops, buildings and granaries, next week's crafts, and what is still missing for them. Press **Do everything**, or pick a single job.

<img src="docs/images/today.png" alt="The Today page with cards for animals, crops, buildings and granaries, the week plan, and the missing materials" width="820">

### Plan the workshops

It plans this week and the next, hour by hour, for all your workshops. The plan takes into account popularity, supply, the crafts you have unlocked, and the materials you have or can get in time. It sets aside what your next buildings need and can choose your rest days.

<img src="docs/images/workshops.png" alt="The Workshops page with the week plan and the crafts of each workshop by hour" width="820">

### Know what to get, and where

The shopping list follows every material of the planned crafts to where it comes from: what to plant and by when, which animals drop it and where they live, what to gather, and where to send the granaries. It also says whether it comes in time. If a scheduled craft would lack a crop, **Fix crops** digs up plants that nothing needs and sows the right ones. It asks you first.

<img src="docs/images/shopping.png" alt="The Shopping list page with each missing item, its source and the day it is needed" width="820">

### Island quests

The **Quests** page lists the six island quests with everything each one needs. Once a quest is open, a button does it: it goes to everyone involved, reads on, gives the first answer when asked, and completes it. If a step does not work, it stops and tells you which one. Finished quests stay on the page in green.

<img src="docs/images/quests.png" alt="The Quests page with three finished quests in green and what the next ones need" width="820">

### Farm EXP or items

- **EXP:** go around a loop on the ground, or one on the mountain top once you can fly. It stops at the next rank, after an hour, after a time you set as hh:mm, or when you say so, and shows the EXP per hour. When it reaches that end, it can log you out, close the game or shut down the PC, at once and without asking again.
- **Items:** choose what you want and how many. It gathers until you have them.
- **Selling:** it can sell loop items that fill up. This is off by default because it cannot be undone. It keeps the amount you choose and what your workshops and next buildings need.

<img src="docs/images/farm.png" alt="The Farm EXP page with the ground and flying loops and a list of items to farm" width="820">

### Follow the way to rank 20

Every tool, building, landmark, vision and quest that is left, sorted by rank: what is ready, what is waiting, and what it is waiting for.

<img src="docs/images/goals.png" alt="The Goals page listing what is left for each rank" width="820">

### Read what it did

After each run, the **History** page shows every step, what was done, what went wrong, and the cowries and EXP it cost and earned.

<img src="docs/images/history.png" alt="The History page with the steps of a Do everything run" width="820">

The **My island** page shows the state of your buildings, animals and crops.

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
- Days whose materials are still missing stay empty, and it tells you which ones.
- Days that already have crafts stay as they are.

**It asks before it spends cowries.** Granary trips cost 50 cowries a day each, and seeds cost 2 cowries. You see the price first and can say no. You can turn these questions off, and back on in the settings.

It does not ask about materials: upgrades use them, and feed uses up apples. Hover over a button to see what it will do.

## What works today

Version 0.10.0.0, tested on one island at rank 13.

| Part | In the game |
|---|---|
| Reading the island, planning and goals | ✅ Works |
| Collecting leavings and feeding animals | ✅ Works |
| Sowing and watering | ✅ Works |
| Choosing the crafts and filling the agenda | ✅ Works |
| Sending the granaries | ✅ Works |
| Buying seeds | ✅ Works |
| Upgrading buildings | ✅ Works |
| Gathering what the workshops need | ✅ Works |
| Replacing plants the crafts do not need | 🧪 Not tried yet |
| Harvesting | 🧪 Not tried yet |
| Finishing buildings and landmarks | ✅ Works for workshops, landmarks not tried yet |
| Farming EXP | ✅ The flying loop works, also with selling in between. The loop on the ground is not tried yet |
| Farming items | 🧪 Not tried yet |
| Logging out after farming | ✅ Works |
| Closing the game or shutting down the PC after farming | 🧪 Not tried yet |
| Selling | ✅ Works |
| Doing island quests | 🧪 Not tried yet |
| Flying | ✅ Works |

**Planned:** catching, calling and petting animals, crafting island tools, and building new plots and landmarks.

## Install

You need:

- The game started through [XIVLauncher](https://goatcorp.github.io/) with Dalamud turned on
- The [vnavmesh](https://github.com/awgil/ffxiv_navmesh) plugin, which finds the way for your character. Without it you can still see the plans.
- Your own Island Sanctuary

There is **no ready-made download yet**, so for now you build it yourself:

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Git](https://git-scm.com/).
2. Get the code and build it:
   ```
   git clone https://github.com/DuarteNTC/IslandSteward.git
   cd IslandSteward
   dotnet build IslandSteward.slnx
   ```
3. In the game, open `/xlsettings` > **Experimental**. Under **Dev Plugin Locations**, add the full path of `IslandSteward\IslandSteward\bin\x64\Debug\IslandSteward.dll`, press **+** and save.
4. Open `/xlplugins` > **Dev Tools** > **Installed Dev Plugins** and turn on **Island Steward**.
5. Travel to your island. The window opens by itself.

The first job that needs to walk may wait a few minutes while vnavmesh makes a map of your island. This happens again when your buildings change.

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
| `design` | Mocks and icon drafts |

### Build and test

This needs the .NET 10 SDK and a game started at least once through XIVLauncher.

```
dotnet build IslandSteward.slnx
dotnet run -c Release --project tools/Checks
```

To print the plan for a real island, pass the snapshot the plugin saved:

```
dotnet run -c Release --project tools/Checks -- "%AppData%\XIVLauncher\pluginConfigs\IslandSteward\island-XXXX.json"
```

### Release

Raise `<Version>` in `IslandSteward/IslandSteward.csproj` and push a matching tag, such as `v0.6.0.0`. GitHub Actions then builds the plugin, creates the release and updates `repo.json`. A tag such as `testing-v0.6.1.0` makes a testing release.

</details>

## Credits

- [Overseas Casuals](https://github.com/Overseas-Casuals/recs-bot-java): the workshop supply peaks for each season
- [Explorer's Icebox](https://github.com/LeontopodiumNivale14/Explorers-Icebox): the two EXP loops, with their exact spots and paths (its licence is AGPL-3.0)
- [visland](https://github.com/awgil/ffxiv_visland): showed how island windows and workshops can be controlled
- [vnavmesh](https://github.com/awgil/ffxiv_navmesh): finds the paths
- [Dalamud](https://github.com/goatcorp/Dalamud) and [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs): make plugins like this possible

Island Steward is a fan project and is not affiliated with Square Enix. FINAL FANTASY XIV © SQUARE ENIX.
