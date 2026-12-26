using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;

var failures = 0;
void Check(string name, object? actual, object? expected)
{
    var ok = Equals(actual, expected);
    failures += ok ? 0 : 1;
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}: {actual}{(ok ? "" : $", expected {expected}")}");
}

var data = IslandData.Load();
var workshopData = WorkshopData.Load();
if (args.Length > 1 && args[0] == "compare")
{
    // dotnet run -c Release -- compare <workshop-seasons.json from visland> [seasons]
    WorkshopChecks.Compare(workshopData, args[1], args.Length > 2 ? int.Parse(args[2]) : 100);
    return 0;
}

var planner = new Planner(data);

// Pass a saved island-*.json from the plugin's config folder to print the plan for a real island.
if (args.Length > 0)
{
    var saved = JsonSerializer.Deserialize<IslandSnapshot>(File.ReadAllText(args[0]))!;
    var savedPlan = planner.Build(saved);
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var agenda = new AgendaPlanner(data, workshopData).Build(saved, savedPlan, args.Length > 1 ? DateTime.Parse(args[1]).ToUniversalTime() : DateTime.UtcNow, args.Length > 3 ? int.Parse(args[3]) : 30)!;
    if (args.Length < 3)
        Print(savedPlan, all: true);
    PrintAgenda(agenda);
    Console.WriteLine($"{clock.Elapsed.TotalSeconds:0.0} s");
    return 0;
}

WorkshopChecks.Run((name, actual, expected) => Check(name, actual, expected), workshopData);

// The agenda planner, on an island like the user's: scarce leavings, a scheduled day, and materials promised to a building.
{
    var now = new DateTime(2026, 12, 26, 21, 30, 0, DateTimeKind.Utc);
    var season = WorkshopData.SeasonNumber(now);
    List<AgendaSlot> own = [new(1, 0), new(2, 4), new(1, 8), new(2, 12), new(1, 16), new(2, 20)];
    var island = new IslandSnapshot
    {
        Rank = 13, VisionRow = 27, VillageLevel = 5, Cabin = 3, Cropland = new(3, 0, false), Pasture = new(3, 0, false),
        Workshops = Built(3, 2, 1, 0), Granaries = Built(3, 2), Landmarks = Marks(1, 2, 3, 0, 0), KeyItems = Enumerable.Range(1, 12).ToHashSet(),
        Crops = Enumerable.Range(1, 20).Select(_ => new CropState(0, 0, 3, 0, false, false)).ToList(),
        Animals = [new(9, 0, 0, true, false, true), new(1, 0, 0, true, false, true)], GranaryRuns = [new(0, 0, 0), new(0, 0, 0)],
        Stock = data.Items.ToDictionary(i => i.Id, i => i.Nodes.Count > 0 ? 200 : i.Name == "Island Spruce Log" ? 0 : 4),
        Week = new WorkshopWeek { Season = season, RestDays = [0, 1, 7, 11], Groove = 9, Agenda = [new(season, 5, [own, [], [], []])] },
    };
    var agendaPlanner = new AgendaPlanner(data, workshopData);
    var goals = planner.Build(island);
    var agenda = agendaPlanner.Build(island, goals, now, 10)!;
    Check("existing craft days stay as they are", agenda.Days.Single(d => d.Season == season && d.Day == 5).Workshops[0].SequenceEqual(own), true);
    Check("rest days stay empty", agenda.Days.Where(d => d.Rest).All(d => d.Workshops.All(w => w.Length == 0)), true);
    Check("nothing starts in the past", agenda.Days[0].Workshops.All(w => w.All(x => x.Hour > 13)), true);
    Check("every day fits into 24 hours", agenda.Days.All(d => d.Workshops.All(w => w.Length == 0 || w[^1].Hour + workshopData.Crafts[w[^1].Craft - 1].Hours <= 24)), true);
    var free = agendaPlanner.FreeMaterials(island, goals, now);
    Check("scheduled crafts (9) and Cozy Cabin IV (10) keep their Islewort", free["Islewort"], 200 - 9 - 10);
    Check("building materials are not free", free["Island Clay"] < 200, true);
    var today = agenda.Days[0].Workshops.SelectMany(w => w).SelectMany(x => workshopData.Crafts[x.Craft - 1].Materials).GroupBy(m => m.Key).ToDictionary(g => g.Key, g => g.Sum(m => m.Value));
    Check("today only uses what is there", today.All(m => m.Value <= free[m.Key]), true);
    Check("granaries first bring what buildings lack", string.Join(", ", agenda.Granaries.Select(g => data.Expeditions.Single(x => x.Id == g.Expedition).Rare).Order()), "Island Spruce Log, Raw Island Garnet");
}


List<BuildingState> Built(params int[] levels) => levels.Select(l => new BuildingState(l, 0, false)).ToList();
List<LandmarkState> Marks(params int[] ids) => ids.Select(i => new LandmarkState(i, 0, false)).ToList();
var allItems = data.Items.Select(i => i.Row).ToHashSet();

// A brand-new island: the EXP of all goals per rank must equal the totals on the wiki's progression page.
var fresh = planner.Build(new IslandSnapshot
{
    Rank = 1, Workshops = Built(0, 0, 0, 0), Granaries = Built(0, 0), Landmarks = Marks(0, 0, 0, 0, 0), LockedItems = allItems,
});
foreach (var (rank, exp) in new Dictionary<int, int>
         {
             [1] = 3550, [2] = 7000, [3] = 9940, [4] = 6075, [5] = 8250, [6] = 10120,
             [7] = 14838,        // The page says 13,838, but its own list adds up to 14,838.
             [8] = 14835,
             [9] = 14470 + 2180, // The page leaves out the Iron Hatchet.
             [10] = 0, [11] = 0, [12] = 26580, [13] = 16590, [14] = 15675, [15] = 65435, [16] = 0, [17] = 31680, [18] = 16800, [19] = 68000,
         })
    Check($"goal EXP at rank {rank}", fresh.Goals.Where(g => g.Rank == rank).Sum(g => g.Exp), exp);
Check("nothing is done on a new island", fresh.Goals.Count(g => g.Status == GoalStatus.Done), 0);

// Rank 13, everything up to rank 12 finished, no materials.
var rank13 = new IslandSnapshot
{
    Rank = 13, Exp = 5000, VisionRow = 35, VillageLevel = 5, Cabin = 3, Cropland = new(3, 0, false), Pasture = new(3, 0, false),
    CropCareUnlocked = true, AnimalCareUnlocked = true, Workshops = Built(3, 3, 3, 0), Granaries = Built(3, 3), Landmarks = Marks(1, 2, 3, 4, 0),
    KeyItems = Enumerable.Range(1, 13).Append(15).ToHashSet(), QuestsDone = [70179, 70181],
    LockedItems = data.Items.Where(i => i.Rank > 12).Select(i => i.Row).ToHashSet(),
    GranaryRuns = [new(1, 0, 0), new(2, 3, 4)],
    Crops = Enumerable.Range(1, 20).Select(i => new CropState(i, 0, 0, 0, true, false)).ToList(),
    Animals = Enumerable.Range(1, 20).Select(i => new AnimalState(i, 30, 4, false, true, false)).ToList(),
};
var plan = planner.Build(rank13);
GoalStatus Of(Plan p, string name) => p.Goals.Single(g => g.Name.StartsWith(name)).Status;
Check("no old goals left", plan.Goals.Count(g => g.Rank < 13 && g.Status != GoalStatus.Done && g.Kind != GoalKind.Quest), 0);
Check("goal EXP left at rank 13", plan.Forecast[0].GoalExp, 16590);
Check("EXP left at rank 13", plan.Forecast[0].ExpLeft, 40500);
Check("Steel Hammer needs materials", Of(plan, "Craft Islekeep's Steel Hammer"), GoalStatus.NeedMaterials);
Check("workshop IV waits for rank 14", Of(plan, "Workshop 1: level IV"), GoalStatus.RankTooLow);
Check("quest Far Eastern Yarn is ready", Of(plan, "Quest: A Far Eastern Yarn"), GoalStatus.Ready);
Check("quest Ideal Marriage is not", Of(plan, "Quest: An Ideal Marriage"), GoalStatus.RankTooLow);
int Need(Plan p, string item) => p.Materials.Single(m => m.Item.Name == item).Need;
Check("Garnet: workshop 4 to III, and all four to V", Need(plan, "Raw Island Garnet"), 3 + 20);
Check("Spruce Log: both granaries to V", Need(plan, "Island Spruce Log"), 10);
Check("Mythril needs the Steel Hammer", plan.Materials.Single(m => m.Item.Name == "Island Mythril Ore").Source.Contains("Steel Hammer"), true);

// The user's island on 2026-12-26: rank 13, but the fourth landmark is still being built, and that holds everything back.
var held = planner.Build(rank13 with { VisionRow = 27, Landmarks = [new(2, 0, false), new(1, 0, false), new(2, 0, false), new(3, 5, true), new(0, 0, false)],
    KeyItems = Enumerable.Range(1, 12).ToHashSet(), LockedItems = data.Items.Where(i => i.Cave || i.Rank > 12).Select(i => i.Row).ToHashSet(), QuestsDone = [70179, 70286] });
Check("Iron Hatchet waits for landmark 4", Of(held, "Craft Islekeep's Iron Hatchet"), GoalStatus.Blocked);
Check("Perfect Paradise waits for landmark 4", Of(held, "Vision: The Perfect Paradise"), GoalStatus.Blocked);
Check("Passionate Pioneering waits for Perfect Paradise", Of(held, "Vision: Passionate Pioneering"), GoalStatus.Blocked);
Check("the Hollow is closed", held.Materials.Single(m => m.Item.Name == "Island Coal").Source.Contains("not open"), true);

// Buildings the plugin may upgrade by itself, on the user's island after Workshop 2 was started.
{
    var island = planner.Build(rank13 with { VisionRow = 27, Stock = data.Items.ToDictionary(i => i.Id, _ => 999),
        Workshops = [new(3, 0, false), new(3, 12, true), new(1, 0, false), new(0, 0, false)], Granaries = Built(3, 2) });
    var upgrades = island.Goals.Where(g => g.Upgrade != null && g.Status == GoalStatus.Ready).Select(g => $"{g.Upgrade!.Kind} {g.Upgrade.Slot} {g.Upgrade.Level}").Order();
    Check("upgrades that can start now", string.Join(", ", upgrades), "Cabin 0 4, Granary 0 4, Granary 1 3, Workshop 2 2");
    Check("workshop 2 is in progress", Of(island, "Workshop 2: level III"), GoalStatus.InProgress);
    Check("a new building is never an upgrade", island.Goals.Where(g => g.Name.EndsWith("level I")).All(g => g.Upgrade == null), true);
}

// Finished constructions must lead to the right sign, on the user's own building places.
{
    var island = planner.Build(rank13 with { VisionRow = 27, Landmarks = [new(2, 0, false), new(1, 0, false), new(2, 0, false), new(3, 0, true), new(0, 0, false)],
        Workshops = [new(3, 0, false) { Place = 2 }, new(3, 0, true) { Place = 1 }, new(1, 0, false) { Place = 5 }, new(0, 0, false)] });
    Check("signs to click when finished", string.Join(", ", island.Goals.Where(g => g.Status == GoalStatus.Confirm).Select(g => g.Logboard).Order()), "2013005, 2013013");
    Check("Workshop 3 is upgraded at facility V", island.Goals.Single(g => g.Name == "Workshop 3: level II").Logboard, 2013009u);
}

Check("granaries that were not read yet are not called idle", planner.Build(rank13 with { GranaryRuns = [new(0, 0, 0), new(0, 0, 0)] }).Advice.Any(a => a.Contains("no expedition")), false);
Check("granaries that were read and are idle are", planner.Build(rank13 with { GranariesKnown = true, GranaryRuns = [new(0, 0, 0), new(0, 0, 0)] }).Advice.Count(a => a.Contains("no expedition")), 2);

Check("feed a starving animal", FeedingRules.ShouldFeed(0, 0, false), true);
Check("not again within six hours", FeedingRules.ShouldFeed(35, 1, false), false);
Check("again after six hours, to lift the mood", FeedingRules.ShouldFeed(30, 1, false), true);
Check("a content animal can wait", FeedingRules.ShouldFeed(20, 2, false), false);
Check("but not until it starves", FeedingRules.ShouldFeed(12, 2, false), true);
Check("not in paid care", FeedingRules.ShouldFeed(0, 0, true), false);

// Exactly enough Coal for one of the goals that need it: only one may be ready.
var stock = data.Items.ToDictionary(i => i.Id, _ => 999);
Check("with 999 of everything, all open rank 13 goals are ready", planner.Build(rank13 with { Stock = stock }).Goals.Count(g => g.Rank == 13 && g.Status == GoalStatus.Ready), 4);
stock[data.Item("Island Coal").Id] = 15;
var tight = planner.Build(rank13 with { Stock = stock });
Check("15 Coal is not promised twice", tight.Goals.Count(g => g.Rank == 13 && g.Status == GoalStatus.Ready), 2);

// Construction.
var building = planner.Build(rank13 with { Granaries = [new(4, 5, true), new(4, 0, true)] });
Check("granary 1 is building", Of(building, "Granary 1: level IV"), GoalStatus.InProgress);
Check("granary 2 must be confirmed", Of(building, "Granary 2: level IV"), GoalStatus.Confirm);

// Finished island.
var end = planner.Build(rank13 with
{
    Rank = 20, Exp = 0, VisionRow = 44, VillageLevel = 6, Cabin = 5, Workshops = Built(5, 5, 5, 5), Granaries = Built(5, 5), Landmarks = Marks(1, 2, 2, 4, 6),
    KeyItems = Enumerable.Range(1, 19).ToHashSet(), LockedItems = [], QuestsDone = Quests.All.Select(q => q.Id).Append(Quests.GrowingLight).ToHashSet(),
});
Check("finished island has no goals left", end.Goals.Count(g => g.Status != GoalStatus.Done), 0);

var copy = JsonSerializer.Deserialize<IslandSnapshot>(JsonSerializer.Serialize(rank13))!;
Check("a saved snapshot gives the same plan", planner.Build(copy).Materials.Sum(m => m.Need), plan.Materials.Sum(m => m.Need));

Console.WriteLine();
Print(plan, all: false);
Console.WriteLine(failures == 0 ? "\nAll checks passed" : $"\n{failures} checks FAILED");
return failures == 0 ? 0 : 1;

static void Print(Plan plan, bool all)
{
    Console.WriteLine($"Vision: {plan.Vision}. {plan.Objective}");
    plan.Advice.ForEach(a => Console.WriteLine("* " + a));
    foreach (var g in plan.Goals.Where(g => g.Status != GoalStatus.Done && (all || g.Status != GoalStatus.RankTooLow)))
        Console.WriteLine($"  {g.Rank,2} {g.Status,-13} {g.Name} [{g.Exp}] {g.Note}");
    foreach (var m in plan.Materials)
        Console.WriteLine($"  {m.Item.Name}: {m.Have}/{m.Need}, rank {m.FirstRank}, {m.Source}");
    foreach (var f in plan.Forecast)
        Console.WriteLine($"  rank {f.Rank}: {f.ExpLeft} EXP, {f.GoalExp} from goals, {f.Days:0.#} days");
    Console.WriteLine($"  total days {plan.Forecast.Sum(f => f.Days):0}, workshops {plan.DailyWorkshopExp}/day, care {plan.DailyCareExp}/day");
}

void PrintAgenda(AgendaPlan a)
{
    Console.WriteLine($"\nThis week {a.ThisWeek:N0} cowries, next week {a.NextWeek:N0}");
    foreach (var d in a.Days)
        Console.WriteLine($"  S{d.Season} day {d.Day + 1} {(d.Rest ? "rest" : d.Value.ToString("N0"))}: " + string.Join(" | ", d.Workshops.Select(w => string.Join(", ", w.Select(x => $"{x.Hour}h {workshopData.Crafts[x.Craft - 1].Name}")))));
    foreach (var n in a.Needs.Where(n => n.Missing > 0))
        Console.WriteLine($"  missing {n.Missing} {n.Item} ({n.Have}/{n.Need}, {n.Source}, by {(n.By == DateTime.MaxValue ? "goal" : n.By.ToString("ddd dd HH:mm"))}{(n.Reachable ? "" : ", not reachable")})");
    Console.WriteLine("  plant " + string.Join(", ", a.Plant.Select(p => $"{p.Plots} {p.Crop.Crop}{(p.ForAgenda ? "" : " (EXP)")}")));
    Console.WriteLine("  granaries " + string.Join(", ", a.Granaries.Select(g => $"{g.Granary + 1}: {data.Expeditions.First(e => e.Id == g.Expedition).Name} ({g.Reason})")));
    a.Notes.ForEach(n => Console.WriteLine("  note: " + n));
}
