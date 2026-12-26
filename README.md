# Island Steward

A Dalamud plugin for FFXIV that shows the state of your Island Sanctuary, what is left to do to reach rank 20 and finish every island quest, plans the best workshop agenda for your materials, and does some of the work for you.

It only acts when you press a button on the Automation tab. **The automation has not been tested in the game yet, so watch it while it runs.** `/steward stop` stops it.

## Use

`/steward` opens the window, `/steward config` the settings. Travel to your island once so it can read it.

| Tab | Shows |
|---|---|
| Next | What can be done now, what is missing, and tips |
| Goals to rank 20 | Tools, buildings, landmarks, caves, visions and quests by rank |
| Materials | Everything still needed, what you have, and where it comes from |
| Island | Buildings, granaries, crops and animals |
| EXP | EXP left per rank and a rough number of days |
| Workshops | The best agenda for this week and the next, and what it needs |
| Automation | Collect leavings, feed animals, tend crops, upgrade buildings, send granaries, gather, fill the agenda, or all of it at once |

Gathering and walking need the vnavmesh plugin.

## Folders

| Folder | Content |
|---|---|
| `IslandSteward/Game` | Reads the island from game memory into a snapshot |
| `IslandSteward/Automation` | The jobs, movement and the recorder |
| `IslandSteward/Planning` | Turns a snapshot into goals and a workshop agenda. No game code, so it can be tested |
| `IslandSteward/Data` | Costs, ranks and names, made by `tools/make_data.py` and `tools/make_workshop_data.py` |
| `IslandSteward/Windows` | The windows |
| `tools/Checks` | Tests for the planner |

## Build and test

Needs the .NET 10 SDK and a game started once through XIVLauncher.

```
dotnet build IslandSteward.slnx
dotnet run --project tools/Checks
dotnet run --project tools/Checks -- "%AppData%\XIVLauncher\pluginConfigs\IslandSteward\island-XXXX.json"
```

The last one prints the plan for a real island, from the snapshot the plugin saves.

## Credits

Workshop supply peaks per season come from [Overseas Casuals](https://github.com/Overseas-Casuals/recs-bot-java). That repository has no licence file, so ask them before publishing the data.

## Before publishing

Replace `YOUR-GITHUB-NAME` in `IslandSteward.csproj`, and `images/icon.png`.
