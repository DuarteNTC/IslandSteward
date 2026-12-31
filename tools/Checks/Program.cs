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

// The parts do not depend on each other, so "solver", "pasture" and "rules" can run at the same time. Without an argument all run.
var only = args.Length > 0 && (args[0] is "solver" or "rules" or "pasture") ? args[0] : null;

// Pass a saved island-*.json from the plugin's config folder to print the plan for a real island.
if (args.Length > 0 && only == null)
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

if (only is null or "solver")
    WorkshopChecks.Run((name, actual, expected) => Check(name, actual, expected), workshopData);
if (only is null or "pasture")
    PastureChecks.Run((name, actual, expected) => Check(name, actual, expected), data, workshopData);
if (only is "solver" or "pasture")
    return Finish();

NextStepsChecks.Run((name, actual, expected) => Check(name, actual, expected), data, workshopData);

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
    // Rest days: moved only if that earns clearly more, never onto a day with crafts, and not at all if the player says so.
    var restWeek = island.Week with { RestDays = [0, 1, 12, 13], Agenda = [new(season, 5, [own, [], [], []]), new(season + 1, 2, [own, [], [], []])] };
    var moved = agendaPlanner.Build(island with { Week = restWeek }, goals, now, 5)!;
    Check("a day with crafts never becomes a rest day", moved.NextRestDays.Contains(2), false);
    Check("next week always has two rest days", moved.NextRestDays.Distinct().Count(), 2);
    var unmoved = new AgendaPlanner(data, workshopData) { MayChooseRestDays = false }.Build(island with { Week = restWeek }, goals, now, 5)!;
    Check("the player's rest days stay if they want that", string.Join(",", unmoved.NextRestDays), "5,6");
    Check("and moving them is only done to earn more", moved.NextWeek >= unmoved.NextWeek, true);

    // Filling the agenda ahead: everything the plan lacked must still be on the shopping list afterwards, with its day.
    var filled = island with
    {
        Week = island.Week with
        {
            RestDays = [0, 1, .. agenda.NextRestDays.Select(d => d + 7)],
            Agenda = [.. agenda.Days.Where(d => !d.Rest).Select(d => new AgendaDay(d.Season, d.Day, [.. d.Workshops.Select(w => w.ToList())]))],
        },
    };
    string Lacks(AgendaPlan p) => string.Join(", ", p.Needs.Where(n => n.Missing > 0).OrderBy(n => n.Item).Select(n => $"{n.Missing} {n.Item} {n.By:MMdd}"));
    var after = agendaPlanner.Update(agenda, filled, goals, now);
    Check("a filled agenda keeps its shopping list", Lacks(after), Lacks(agendaPlanner.Update(agenda, island, goals, now)));
    Check("and the list is not empty", after.Supply.Count > 0, true);
    Check("every missing item has a line that says how to get it", after.Needs.Where(n => n.Missing > 0).Select(n => n.Item).Order().SequenceEqual(after.Supply.Select(l => l.Item).Order()), true);
    Check("every animal item names animals", after.Supply.Where(l => l.Source == SourceKind.Animal).All(l => l.Catch.Count > 0), true);
    Console.WriteLine("    " + string.Join("\n    ", Chores.ToDo(after)));
    var again = agendaPlanner.Build(filled, goals, now, 5)!;
    Check("planning again changes nothing on filled days", again.Days.Where(d => !d.Rest).All(d => agenda.Days.Single(x => x.Season == d.Season && x.Day == d.Day).Workshops.Zip(d.Workshops).All(w => w.First.SequenceEqual(w.Second))), true);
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

// What can be gathered, against the rule that was used before the reasons were added.
{
    var random = new Random(3);
    var wrong = new HashSet<string>();
    for (var n = 0; n < 3000; n++)
    {
        var rank = random.Next(1, 21);
        var s = rank13 with { Rank = rank, VisionRow = random.Next(20, 45), CanFly = random.Next(2) == 0, KeyItems = [.. Enumerable.Range(1, 19).Where(_ => random.Next(3) > 0)], LockedItems = [.. data.Items.Select(i => i.Row)] };
        foreach (var i in Gathering.Items(data))
        {
            var tool = data.Tools.FirstOrDefault(t => t.Name == i.Tool);
            var old = i.Rank <= rank && !i.Nodes.All(x => x is "Coral Formation" or "Large Shell" or "Seaweed Tangle" || (x == "Multicolored Isleblooms" && !s.CanFly))
                && !(i.Cave && s.VisionRow <= (i.Rank < 15 ? 34 : 41)) && (tool == null || s.KeyItems.Contains(tool.Key));
            if (old != Gathering.CanGather(s, i, data) || (Gathering.Missing(s, i, data).Count == 0) != (old || (Gathering.OnlyUnderWater(i) && i.Rank <= rank && (tool == null || s.KeyItems.Contains(tool.Key)))))
                wrong.Add(i.Name);
        }
    }

    Check("the reasons fit what can be gathered", string.Join(", ", wrong), "");
    Check("all 48 items that the gathering spots give are listed", Gathering.Items(data).Count() + " " + string.Join(", ", PlaceData.Load().NodeTypes.SelectMany(t => t.Items).ToHashSet().Except(Gathering.Items(data).Select(i => i.Name))), "48 ");
    Check("six are only under water", Gathering.Items(data).Count(Gathering.OnlyUnderWater), 6);
    var mine = rank13 with { KeyItems = [.. Enumerable.Range(1, 13)], VisionRow = 31, CanFly = true, LockedTools = [15, 16, 17, 18, 19], LockedItems = [.. data.Items.Select(i => i.Row)], Stock = data.Items.ToDictionary(i => i.Id, i => i.Name == "Island Coal" ? 0 : 50) };
    string Why(string item) => string.Join(" | ", Gathering.Missing(mine, data.Item(item), data).Select(m => $"{m.Text}: {m.Hint}"));
    Check("Coal needs the cave", Why("Island Coal"), "The cave Mountain Hollow: Take the Mammet-sized Spelunking Tools to the Determined Digger. Your next step: Investigate the mossy mountains");
    Check("Marble needs the Steel Hammer, and that needs Coal", Why("Island Marble"), "Islekeep's Steel Hammer: To make it you still need 4 Coal");
    Check("Gold needs everything", Gathering.Missing(mine, data.Item("Island Gold Ore"), data).Count, 3);
    Check("Resin is open", Why("Island Resin"), "");
}

Check("feed a starving animal", FeedingRules.ShouldFeed(0, 0, false), true);
Check("not again within six hours", FeedingRules.ShouldFeed(35, 1, false), false);
Check("six drops can still be under six hours", FeedingRules.ShouldFeed(30, 1, false), false);
Check("again after six hours, to lift the mood", FeedingRules.ShouldFeed(29, 1, false), true);
Check("animals that ate are reported", FeedingRules.AlreadyFed([30, 30, 30, 28]), "3 animals have already eaten. They can eat again within 1 hour.");
Check("one that just ate", FeedingRules.AlreadyFed([36, 0]), "1 animal has already eaten. It can eat again within 7 hours.");
Check("a hungry animal that cannot be selected is a problem", FeedingRules.MayHaveEaten(20), false);
Check("nobody ate lately", FeedingRules.AlreadyFed([29, 0]), null);
Check("a content animal can wait", FeedingRules.ShouldFeed(20, 2, false), false);
Check("but not until it starves", FeedingRules.ShouldFeed(12, 2, false), true);
Check("not in paid care", FeedingRules.ShouldFeed(0, 0, true), false);

// The agenda window, with the times of the recording of 2026-12-27 02:13: the server answers late and one by one.
{
    var watch = new AgendaWatch();
    watch.Ask(8, 4, 7300); // Another week: the game asks twice.
    watch.Drawn(7540);
    Check("the first of two answers is not enough", watch.HasArrived(8, 8, 7550), false);
    watch.Drawn(7840);
    Check("the second is", watch.HasArrived(8, 8, 7850), true);
    watch.Ask(9, 8, 7860);
    Check("the number of the day alone proves nothing", watch.HasArrived(9, 8, 7900), false);
    watch.Drawn(8200);
    Check("one answer is enough within a week", watch.HasArrived(9, 9, 8210), true);
    Check("it stays there", watch.HasArrived(9, 9, 8400), true);
    Check("a day the player clicked is not read at once", watch.HasArrived(10, 10, 8450), false);
    watch.Drawn(8560);
    Check("nor right after an answer, which can be an older one", watch.HasArrived(10, 10, 8600), false);
    Check("but when no answer came for a while", watch.HasArrived(10, 10, 9600), true);
    Check("never while the window shows another day", watch.HasArrived(10, 9, 99999), false);
}

// What to plant, catch and send for, on the user's island of 2026-12-27: everything is planted except the Popoto for a craft on day 2.
{
    var now = new DateTime(2026, 12, 27, 5, 30, 0, DateTimeKind.Utc);
    var season = WorkshopData.SeasonNumber(now);
    var ripe = now.AddHours(-10); // sown ten hours ago
    int[] types = [9, 9, 9, 9, 9, 9, 7, 7, 5, 5, 5, 3, 3, 3, 3, 11, 11, 11, 7, 7];
    AgendaDay Day(int day, params AgendaSlot[] slots) => new(season + 1, day, [[.. slots], [], []]);
    var island = rank13 with
    {
        VisionRow = 27, KeyItems = Enumerable.Range(1, 12).ToHashSet(), Workshops = Built(3, 2, 1, 0), Granaries = Built(3, 2),
        Crops = [.. types.Select(t => new CropState(t, 1, 3, 0, false, false))], Sown = [.. types.Select(t => new SownPlot(t, 1, ripe))],
        Animals = [new(9, 30, 1, false, false, false), new(9, 30, 1, false, false, false), new(1, 30, 1, false, false, false)],
        GranaryRuns = [new(2, 7, 0), new(1, 7, 0)], GranariesKnown = true,
        Stock = data.Items.ToDictionary(i => i.Id, i => i.Nodes.Count > 0 ? 400 : i.Name == "Island Pumpkin" ? 25 : 0),
        Week = new WorkshopWeek
        {
            Season = season, RestDays = [5, 6, 7, 11],
            Agenda = [Day(1, new AgendaSlot(10, 0), new(26, 4), new(59, 8)), Day(2, new AgendaSlot(5, 0), new(50, 4)), Day(5, new AgendaSlot(2, 0), new(21, 4))],
        },
    };
    var supplier = new AgendaPlanner(data, workshopData) { MayChooseRestDays = false };
    var goals = planner.Build(island);
    var supplied = supplier.Build(island, goals, now, 2)!;
    SupplyLine? Line(AgendaPlan p, string item) => p.Supply.FirstOrDefault(l => l.Item == item);
    Check("growing crops are not planted again", Line(supplied, "Island Parsnip")!.State, SupplyState.OnTheWay);
    Check("a crop that nobody planted is too late, with a way out", Line(supplied, "Island Popoto") is { State: SupplyState.Replace } popoto && popoto.Text.Contains("removes 1 plot of"), true);
    IslandSnapshot Apply(IslandSnapshot s, List<CropFix> fixes) => s with
    {
        Crops = [.. s.Crops.Select((x, i) => fixes.FirstOrDefault(f => f.Plot == i) is { } f ? x with { Type = f.New.Row, Growth = 1 } : x)],
        Sown = [.. s.Sown.Select((x, i) => fixes.FirstOrDefault(f => f.Plot == i) is { } f ? new SownPlot(f.New.Row, 1, now) : x)],
    };
    Check("one plant is replaced", supplied.Fixes.Count, 1);
    Check("by Popoto, in a plot where something else grows", supplied.Fixes[0].New.Crop == "Island Popoto" && supplied.Fixes[0].Old.Row == types[supplied.Fixes[0].Plot], true);
    var mended = supplier.Update(supplied, Apply(island, supplied.Fixes), goals, now);
    Check("then nothing else has to be", mended.Fixes.Count, 0);
    Check("and Popoto is no longer short", mended.Crops.First(x => x.Crop.Crop == "Island Popoto").Short < supplied.Crops.First(x => x.Crop.Crop == "Island Popoto").Short, true);
    Check("an hour before the last moment it is too late", supplier.Update(supplied, island, goals, supplied.Fixes[0].SowBy.AddMinutes(-30)).Fixes.Count, 0);
    Check("nothing is dug up for crafts that are only planned", supplier.Update(supplied, island with { Week = island.Week with { Agenda = [] } }, goals, now).Fixes.Count, 0);
    Check("nothing is dug up without a seed or a way to get one", supplier.Update(supplied, island with { Rank = 1, Stock = island.Stock.Where(x => data.Item("Island Popoto Set").Id != x.Key).ToDictionary() }, goals, now).Fixes.Count, 0);
    Check("the crops card offers it", Chores.Today(island, goals, supplied, 7, now).First(x => x.Kind == ChoreKind.Crops).Action, Chores.FixCrops);

    // Any cropland: digging up must help the new crop, and must never take anything from another craft.
    var random = new Random(5);
    var (cases, dug, wrong) = (0, 0, new List<string>());
    var cropCrafts = workshopData.Crafts.Where(x => x.Materials.Keys.Any(m => workshopData.Crops.Any(y => y.Crop == m))).ToList();
    for (var n = 0; n < 1500; n++)
    {
        var plants = Enumerable.Range(0, 20).Select(_ => random.Next(30) == 0 ? 0 : workshopData.Crops[random.Next(workshopData.Crops.Count)].Row).ToList();
        var used = workshopData.Crops.OrderBy(_ => random.Next()).Take(random.Next(2, 9)).Select(x => x.Crop).ToHashSet();
        var makes = cropCrafts.Where(x => x.Materials.Keys.All(m => used.Contains(m) || workshopData.Crops.All(y => y.Crop != m))).ToList();
        if (makes.Count == 0)
            continue;
        var agenda = Enumerable.Range(1, 5).Select(d => new AgendaDay(season + 1, d, [.. Enumerable.Range(0, 3).Select(_ => Enumerable.Range(0, 3).Select(i => new AgendaSlot(makes[random.Next(makes.Count)].Row, i * 8)).ToList())])).ToList();
        var some = island with
        {
            Rank = 20, Cropland = new(5, 0, false),
            Crops = [.. plants.Select(t => new CropState(t, 1, 3, 0, t != 0 && random.Next(10) == 0, false))],
            Sown = [.. plants.Select(t => new SownPlot(t, 1, now.AddHours(-random.Next(12))))],
            Week = island.Week with { Agenda = agenda },
            Stock = island.Stock.ToDictionary(x => x.Key, x => workshopData.Crops.Any(y => data.Item(y.Crop).Id == x.Key) ? random.Next(4) : x.Value),
        };
        var before = supplier.Update(supplied with { Days = [.. agenda.Select(a => new PlannedDay(a.Season, a.Day, false, true, [.. a.Workshops.Select(w => w.ToArray())], 1))] }, some, goals, now);
        var late = before.Crops.ToDictionary(x => x.Crop.Row, x => x.Short);
        var fixedPlan = supplier.Update(before, Apply(some, before.Fixes), goals, now);
        cases++;
        dug += before.Fixes.Count;
        if (before.Fixes.Select(f => f.Plot).Distinct().Count() != before.Fixes.Count || before.Fixes.Any(f => some.Crops[f.Plot].Cared || some.Crops[f.Plot].Type != f.Old.Row || f.SowBy < now))
            wrong.Add($"{n}: bad plot");
        foreach (var x in fixedPlan.Crops.Where(x => x.Short > late.GetValueOrDefault(x.Crop.Row)))
            wrong.Add($"{n}: {x.Crop.Crop} got worse");
        foreach (var f in before.Fixes.Where(f => late.GetValueOrDefault(f.New.Row) == 0))
            wrong.Add($"{n}: {f.New.Crop} did not need it");
    }

    Check("replacing plants never harms another craft: " + string.Join(", ", wrong.Take(5)), wrong.Count, 0);
    Check("and the test did replace some", dug > 300, true);
    Console.WriteLine($"  {dug} plants replaced on {cases} random croplands");
    Check("granaries keep going where the agenda needs them", string.Join(",", supplied.Granaries.Select(g => g.Expedition)), "2,1");
    // Running everything again must neither pay again nor move anything.
    var swapped = supplier.Update(supplied, island with { GranaryRuns = [new(1, 6, 0), new(2, 6, 0)] }, goals, now);
    Check("granaries do not swap places", string.Join(",", swapped.Granaries.Select(g => g.Expedition)), "1,2");
    Check("and need nothing", swapped.Supply.Any(l => l is { Source: SourceKind.Granary, State: SupplyState.DoNow }), false);
    Check("so a second run sends nothing and costs nothing", Spending.Trips(swapped.Granaries.Select(g => (g.Granary, g.Expedition, g.Granary == 0 ? 1 : 2, 6)), 4, 13806, out _).Count, 0);
    var again = supplier.Build(island, goals, now, 2)!;
    var filled = island.Week.Agenda.SelectMany(a => a.Workshops.Select((w, i) => (a.Season, a.Day, i, w))).Where(x => x.w.Count > 0).ToList();
    Check("crafts that are in the agenda stay in every new plan", filled.All(x => again.Days.First(d => d.Season == x.Season && d.Day == x.Day).Workshops[x.i].SequenceEqual(x.w)), true);
    Check("and their days never become rest days", filled.All(x => !again.NextRestDays.Contains(x.Day)), true);

    // The user's second question: one crop is short, but every plot is growing something the crafts need.
    var full = supplier.Update(supplied, island with { Week = island.Week with { Agenda = [] } }, goals, now);
    Console.WriteLine("  " + string.Join("\n  ", full.Supply.Where(l => l.State == SupplyState.Later).Select(l => l.Text)));
    Check("a crop for later says there is nothing to do yet", full.Supply.Where(l => l is { State: SupplyState.Later, Source: SourceKind.Crop }).All(l => l.Text.StartsWith("Nothing to do yet")), true);
    Check("the cropland tells when to come back", Chores.CropsWait(island, now) is { } waits && waits.StartsWith("Nothing to do on the cropland until the next harvest: 20 plots are growing (") && waits.Contains("all watered. The first is ripe by Mon 28 Dec"), true);
    Check("but not with a dry plot", Chores.CropsWait(island with { Crops = [island.Crops[0] with { Water = 1 }, .. island.Crops.Skip(1)] }, now), null);
    Check("nor with an empty one", Chores.CropsWait(island with { Crops = [new(0, 0, 3, 0, false, false), .. island.Crops.Skip(1)] }, now), null);
    var early = supplier.Update(supplied, island with { Crops = [new(0, 0, 3, 0, false, false), .. island.Crops.Skip(1)], Sown = [new(0, 0, now), .. island.Sown.Skip(1)] }, goals, now);
    Check("with an empty plot it is planted now", Line(early, "Island Popoto")!.State, SupplyState.DoNow);
    Check("and first of all", early.Plant[0].Crop.Crop, "Island Popoto");
    // Plots that no craft needs: what will be scarcest goes there, not one crop everywhere.
    var unsown = island with
    {
        Rank = 16, SeafarerCowries = 20000, Cropland = new(3, 0, false),
        Crops = [.. island.Crops.Select((x, i) => i < 18 ? new CropState(0, 0, 3, 0, false, false) : x)], Sown = [.. island.Sown.Select((x, i) => i < 18 ? new SownPlot(0, 0, now) : x)],
        Stock = island.Stock.ToDictionary(x => x.Key, x => x.Key == data.Item("Island Pumpkin Seeds").Id ? 121
            : new[] { "Island Parsnip", "Island Onion", "Island Cabbage", "Isleberry", "Island Paprika", "Island Wheat" }.Any(c => data.Item(c).Id == x.Key) ? 25 : x.Value),
    };
    var stocked = supplier.Update(supplied, unsown, goals, now).Plant;
    Check("every empty plot gets something", stocked.Sum(p => p.Plots), 18);
    Check("what the crafts need comes first", stocked.TakeWhile(p => p.ForAgenda).Count(), stocked.Count(p => p.ForAgenda));
    Check("the rest is a mix", stocked.Count(p => !p.ForAgenda) >= 5 && stocked.Where(p => !p.ForAgenda).All(p => p.Plots <= 4), true);
    Check("and not the crop with the most seeds, of which there is enough", stocked.Any(p => !p.ForAgenda && p.Crop.Crop == "Island Pumpkin"), false);
    Check("without buying, only seeds at hand go there", supplier.Update(supplied, unsown, goals, now, false).Plant.Where(p => !p.ForAgenda).All(p => unsown.Stock.GetValueOrDefault(p.Crop.SeedId) >= p.Plots), true);
    Check("with few cowries nothing is bought for the stock", supplier.Update(supplied, unsown with { SeafarerCowries = 500 }, goals, now).Plant.Where(p => !p.ForAgenda).All(p => unsown.Stock.GetValueOrDefault(p.Crop.SeedId) >= p.Plots), true);
    Check("no seed is chosen that the rank does not allow", supplier.Update(supplied, unsown with { Rank = 7 }, goals, now).Plant.Where(p => !p.ForAgenda).ToList() is { Count: > 0 } low && low.All(p => p.Crop.Rank <= 7), true);

    var luck = new Random(11);
    var broken = new List<string>();
    for (var n = 0; n < 400; n++)
    {
        var rank = luck.Next(5, 21);
        var some = unsown with
        {
            Rank = rank, SeafarerCowries = luck.Next(3) == 0 ? luck.Next(600) : luck.Next(2000),
            Crops = [.. Enumerable.Range(0, 20).Select(_ => new CropState(luck.Next(2) == 0 ? 0 : luck.Next(1, 21), 1, 3, 0, false, false))],
            Stock = unsown.Stock.ToDictionary(x => x.Key, x => workshopData.Crops.Any(y => y.SeedId == x.Key) ? luck.Next(3) == 0 ? luck.Next(8) : 0 : workshopData.Crops.Any(y => data.Item(y.Crop).Id == x.Key) ? luck.Next(60) : x.Value),
        };
        some = some with { Sown = [.. some.Crops.Select(x => new SownPlot(x.Type, x.Growth, now.AddHours(-luck.Next(30))))] };
        var plan16 = supplier.Update(supplied, some, goals, now);
        var plots = some.Crops.Count(x => x.Type == 0);
        var filler = plan16.Plant.Where(p => !p.ForAgenda).ToList();
        int NeededPlots(PlantChoice p) => plan16.Plant.Where(x => x.ForAgenda && x.Crop == p.Crop).Sum(x => x.Plots);
        int Lack(PlantChoice p) => Math.Max(0, p.Plots - Math.Max(0, some.Stock.GetValueOrDefault(p.Crop.SeedId) - NeededPlots(p)));
        if (plan16.Plant.Sum(p => p.Plots) > plots)
            broken.Add($"{n}: more than the empty plots");
        if (filler.Any(p => !p.Crop.Bought && Lack(p) > 0))
            broken.Add($"{n}: a seed would have to be gathered");
        if (filler.Any(p => p.Crop.Rank > rank && Lack(p) > 0))
            broken.Add($"{n}: a seed is not sold yet");
        if (filler.Sum(Lack) is var buy and > 0 && some.SeafarerCowries - (buy * Chores.SeedPrice) < 500)
            broken.Add($"{n}: too few cowries stay");
        if (some.SeafarerCowries > 700 && rank >= 7 && plan16.Plant.Sum(p => p.Plots) < plots)
            broken.Add($"{n}: a plot stays empty");
    }

    Check("plots for the stock, on 400 random islands: " + string.Join(", ", broken.Take(5)), broken.Count, 0);

    // Several crops at once: every plot is promised to one of them only, and what is said to be in time really is. Two weeks are played hour by hour.
    var dice = new Random(3);
    var (played, inTime, lateOnes, shared, promised) = (0, 0, 0, 0, new List<string>());
    for (var n = 0; n < 250; n++)
    {
        var used = workshopData.Crops.OrderBy(_ => dice.Next()).Take(dice.Next(3, 9)).Select(x => x.Crop).ToHashSet();
        var makes = cropCrafts.Where(x => x.Materials.Keys.All(m => used.Contains(m) || workshopData.Crops.All(y => y.Crop != m))).ToList();
        if (makes.Count == 0)
            continue;
        var agenda = Enumerable.Range(0, dice.Next(4, 11)).Select(d => new AgendaDay(d < 5 ? season + 1 : season, d < 5 ? d + 1 : d - 1, [.. Enumerable.Range(0, dice.Next(1, 5)).Select(_ => Enumerable.Range(0, 3).Select(i => new AgendaSlot(makes[dice.Next(makes.Count)].Row, i * 8)).ToList())])).ToList();
        var state = unsown with
        {
            Rank = 20, Cropland = new(5, 0, false), Week = island.Week with { Agenda = agenda },
            Crops = [.. Enumerable.Range(0, 20).Select(_ => new CropState(dice.Next(3) == 0 ? 0 : dice.Next(1, 21), 1, 3, 0, false, false))],
            Stock = unsown.Stock.ToDictionary(x => x.Key, x => workshopData.Crops.Any(y => data.Item(y.Crop).Id == x.Key) ? dice.Next(12) : x.Value),
        };
        state = state with { Sown = [.. state.Crops.Select(x => new SownPlot(x.Type, x.Growth, now.AddMinutes(-30).AddHours(-dice.Next(47))))] };
        var clock = now.AddMinutes(-30);
        var days = agenda.Select(a => new PlannedDay(a.Season, a.Day, false, true, [.. a.Workshops.Select(w => w.ToArray())], 1)).OrderBy(d => d.Start).ToList();
        var plan0 = supplier.Update(supplied with { Days = days }, state, goals, clock);
        var lines = plan0.Supply.Where(l => l.Source == SourceKind.Crop).ToList();
        var sowNow = lines.Where(l => l.State == SupplyState.DoNow).Sum(l => int.Parse(System.Text.RegularExpressions.Regex.Match(l.Text, @"^Sow (\d+) plot").Groups[1].Value));
        var open = Enumerable.Range(0, 20).Count(i => state.Crops[i].Type == 0 || CropClock.IsRipe(state, i, clock));
        if (sowNow > open)
            promised.Add($"{n}: {sowNow} plots now, {open} are free");
        shared += lines.Count(l => l.Text.Contains("needed sooner")) > 0 ? 1 : 0;
        played++;
        var fits = lines.All(l => l.State is not (SupplyState.TooLate or SupplyState.Replace));
        var starts = (from d in days from w in d.Workshops from slot in w from m in workshopData.Crafts[slot.Craft - 1].Materials where workshopData.Crops.Any(y => y.Crop == m.Key) select (At: d.Start.AddHours(slot.Hour), Id: data.Item(m.Key).Id, Name: m.Key, m.Value)).Where(x => x.At > clock).OrderBy(x => x.At).ToList();
        var lacked = string.Empty;
        for (var t = clock; t < days[^1].Start.AddDays(1) && lacked.Length == 0; t = t.AddHours(1))
        {
            var pouch = state.Stock.ToDictionary();
            var crops = state.Crops.ToList();
            var sownAt = state.Sown.ToList();
            for (var i = 0; i < 20; i++)
            {
                if (crops[i].Type == 0 || CropClock.RipeAt(state, i, t) > t)
                    continue;
                pouch[data.Item(workshopData.Crops.First(x => x.Row == crops[i].Type).Crop).Id] += WorkshopSolver.PlotYield;
                (crops[i], sownAt[i]) = (new(0, 0, 3, 0, false, false), new(0, 0, t));
            }

            state = state with { Crops = crops, Sown = sownAt, Stock = pouch, Week = state.Week with { Season = WorkshopData.SeasonNumber(t) } };
            if (crops.Any(x => x.Type == 0))
            {
                var plant = supplier.Update(plan0, state, goals, t).Plant.SelectMany(p => Enumerable.Repeat(p.Crop.Row, p.Plots)).ToList();
                for (var i = 0; i < 20 && plant.Count > 0; i++)
                {
                    if (crops[i].Type != 0)
                        continue;
                    (crops[i], sownAt[i]) = (new(plant[0], 1, 3, 0, false, false), new(plant[0], 1, t));
                    plant.RemoveAt(0);
                }
            }

            foreach (var use in starts.Where(x => x.At > t.AddHours(-1) && x.At <= t))
            {
                if ((pouch[use.Id] -= use.Value) < 0)
                    lacked = $"{n}: {use.Name} at {use.At:ddd HH:mm}";
            }
        }

        if (fits && lacked.Length > 0)
            promised.Add(lacked);
        inTime += fits ? 1 : 0;
        lateOnes += !fits && lacked.Length > 0 ? 1 : 0;
    }

    Check("no plot is promised twice, and what is in time by the plan is: " + string.Join(", ", promised.Take(5)), promised.Count, 0);
    Check("the test saw croplands that are enough and some that are not", inTime > 30 && lateOnes > 10 && shared > 5, true);
    Console.WriteLine($"  {played} croplands played: {inTime} in time, {lateOnes} short as announced, {shared} with crops that wait for others");

    var noCoblyn = supplier.Update(supplied, island with { Animals = [new(1, 30, 1, false, false, false)] }, goals, now);
    var fang = Line(noCoblyn, "Sanctuary Fang")!;
    Check("without Coblyns it says to catch one", (fang.State, fang.Catch[0].Name), (SupplyState.DoNow, "Coblyn"));
    // The collection of today completes the Spruce Log: granary 1 moves on in the same visit, for free, and granary 2 stays.
    var spruce = data.Item("Island Spruce Log").Id;
    var complete = supplier.Update(supplied, island with { Stock = island.Stock.Where(x => x.Key != spruce).Append(new(spruce, 99)).ToDictionary() }, goals, now);
    Check("before the collection granary 1 brings Spruce Log", supplied.Granaries[0].Expedition, 2);
    Check("after it, granary 1 brings what the crafts lack next", complete.Granaries[0].Expedition != 2 && complete.Supply.Any(l => l.Source == SourceKind.Granary && l.Item == data.Expeditions.First(e => e.Id == complete.Granaries[0].Expedition).Rare), true);
    Check("granary 2 stays", complete.Granaries[1].Expedition, 1);
    Check("and moving costs nothing", Spending.Trips([(0, complete.Granaries[0].Expedition, 2, 6), (1, 1, 1, 6)], 4, 13806, out _).Select(t => (t.Granary, t.Days, t.Cost)).Single(), (0, 6, 0));
    var away = supplier.Update(supplied, island with { GranaryRuns = [new(2, 7, 0), new(3, 7, 0)] }, goals, now);
    Check("a granary that is elsewhere is sent to what is needed first", away.Supply.Any(l => l is { Source: SourceKind.Granary, State: SupplyState.DoNow } && l.Text.StartsWith("Send granary 2 to")), true);
    Check("and the Garnet still comes in time", Line(away, "Raw Island Garnet")!.Short, 0);
    Console.WriteLine("  " + string.Join("\n  ", Chores.ToDo(supplied).Concat(Chores.ToDo(noCoblyn).Where(l => l.StartsWith("To catch")))));

    var carried = CropClock.Carry([new(9, 1, ripe), new(9, 3, ripe), new(9, 1, ripe)], [new(9, 2, 3, 0, false, false), new(9, 1, 3, 0, false, false), new(0, 0, 0, 0, false, false)], now);
    Check("a plot keeps its time while it grows, and starts again when replanted", string.Join(",", carried.Select(p => p.At == ripe)), "True,False,False");
    // What the user's island showed on 2026-12-27: blossoms of a day that cannot be harvested yet.
    var bloom = island with { Crops = [new(9, 3, 3, 0, false, false), new(1, 2, 2, 0, false, false)], Sown = [new(9, 3, now.AddHours(-26)), new(1, 2, now.AddHours(-20))] };
    Check("a blossom of 26 hours is not ripe", CropClock.IsRipe(bloom, 0, now), false);
    Check("the card asks for water, not for a harvest", Chores.Today(bloom, goals, null, 7, now)[1].Headline, "1 needs water");
    Check("after 48 hours it should be ripe", Chores.Today(bloom, goals, null, 7, now.AddHours(22.1))[1].Headline, "1 should be ripe");
    var grown = bloom with { Crops = [new(9, 4, 3, 0, false, false), new(1, 2, 3, 0, false, false)] };
    Check("stage 4 is ripe at once", (Chores.Today(grown, goals, null, 7, now)[1].Headline, CropClock.RipeAt(grown, 0, now)), ("1 ripe", now));
    Check("the state of each plot", string.Join(" / ", Chores.Cropland(bloom, now).Select(x => x.State.Split(", ripe by")[0])), "Blossom, watered / Seedling, needs water (2 of 3)");
    Check("growing is noticed", CropClock.Grown(bloom.Sown, grown.Crops).Single().Growth, 4);
    Check("an unloaded cropland forgets nothing", CropClock.Carry(carried, [], now).Count, 3);
}

// The walk map.
System.Numerics.Vector3 At(float x, float y, float z) => new(x, y, z);
// Measured on the real island with MappingTheRealm 2.0.0.7: a whole way ends exactly at its goal, and its last leg is as long as the ground allows.
Check("a way that ends at the goal reaches it, however long its last leg is", WalkMap.Reaches([At(-268, 40, 226), At(-272, 55, 160), At(-271.8f, 55.2f, 129.2f)], At(-271.8f, 55.2f, 129.2f)), true);
Check("a way that ends some yalms away does not", WalkMap.Reaches([At(-268, 55, 136), At(-393, 7, 191)], At(-361, 48, 152)), false);
Check("a way that ends far below does not", WalkMap.Reaches([At(0, 0, 0), At(9, 1, 9)], At(9, 20, 9)), false);
Check("no way at all does not", WalkMap.Reaches([], At(0, 0, 0)), false);
Check("a flight starts above the ground", string.Join('|', WalkMap.AfterTakeOff([At(0, 0, 0), At(1, 3, 0), At(50, 20, 0), At(90, 0, 0), At(90, 0, 0)], At(0, 0, 0)).Select(p => p.X)), "50|90|90");
Check("a very short flight keeps its goal", WalkMap.AfterTakeOff([At(0, 0, 0), At(3, 0, 0), At(3, 0, 0)], At(0, 0, 0)).Count, 1);
{
    // A house of 10 by 10 yalms with its roof at 15, seen in small steps.
    bool Free(System.Numerics.Vector3 a, System.Numerics.Vector3 b) => Enumerable.Range(0, 201).Select(i => System.Numerics.Vector3.Lerp(a, b, i / 200f))
        .All(p => Math.Abs(p.X - 50) > 5 || Math.Abs(p.Z) > 5 || p.Y > 15);
    bool Whole(System.Numerics.Vector3 start, List<System.Numerics.Vector3> way) => way.Prepend(start + At(0, 2, 0)).Zip(way, Free).All(f => f);
    var through = WalkMap.OverBuildings(At(0, 0, 0), [At(90, 0, 0)], Free)!;
    Check("a flight through a house goes over it", (Whole(At(0, 0, 0), through), through[^1], through.Max(p => p.Y) is > 15 and < 25), (true, At(90, 0, 0), true));
    Check("a flight past a house stays as it is", string.Join('|', WalkMap.OverBuildings(At(0, 0, 0), [At(40, 9, 30), At(90, 0, 30)], Free)!), string.Join('|', new[] { At(40, 9, 30), At(90, 0, 30) }));
    var inside = WalkMap.OverBuildings(At(0, 0, 0), [At(50, 9, 0), At(90, 0, 0)], Free)!;
    Check("a point inside a house is left out", (Whole(At(0, 0, 0), inside), inside[^1]), (true, At(90, 0, 0)));
    Check("only the blocked part changes", WalkMap.OverBuildings(At(0, 0, 0), [At(10, 9, 0), At(90, 9, 0), At(90, 9, 60)], Free)![^1], At(90, 9, 60));
    // A roof right above the goal, open at the sides.
    bool Roof(System.Numerics.Vector3 a, System.Numerics.Vector3 b) => Enumerable.Range(0, 201).Select(i => System.Numerics.Vector3.Lerp(a, b, i / 200f))
        .All(p => Math.Abs(p.X - 50) > 4 || Math.Abs(p.Z) > 4 || p.Y < 9 || p.Y > 10);
    var under = WalkMap.OverBuildings(At(50, 30, 0), [At(50, 0, 0)], Roof)!;
    Check("a goal under a roof is reached from the side", (under.Count, under[^1]), (4, At(50, 0, 0)));
    Check("no way over a wall without end", WalkMap.OverBuildings(At(0, 0, 0), [At(90, 0, 0)], (a, b) => (a.X < 50) == (b.X < 50)) == null, true);
}

Check("the rest of a way from its middle", string.Join('|', WalkMap.Rest([At(0, 0, 0), At(10, 0, 0), At(10, 0, 10), At(0, 0, 10)], At(9, 0, 5)).Select(p => $"{p.X},{p.Z}")), "10,10|0,10");
Check("the rest of a way from before its start", WalkMap.Rest([At(0, 0, 0), At(10, 0, 0)], At(-3, 0, 0)).Count, 2);
Check("the rest of a way with one point", WalkMap.Rest([At(4, 0, 0)], At(9, 0, 0)).Count, 1);
{
    // The exporter stands behind a counter, so the places around her are tried too.
    var (exporter, here) = (At(-266.3f, 41.3f, 207.9f), At(-268, 40, 226));
    var around = WalkMap.Around(exporter, 3, here).ToList();
    Check("eight places around someone behind a counter", around.Count, 8);
    Check("all of them at the same distance", around.All(p => Math.Abs(System.Numerics.Vector3.Distance(p, exporter) - 3) < 0.01f && p.Y == exporter.Y), true);
    Check("the side of the character comes first", around[0].Z > exporter.Z + 2.9f && around[^1].Z < exporter.Z - 2.9f, true);
}

// Flying: the game's own flag decides, the quest only explains why not.
Check("flying needs the quest", Flying.Describe(rank13 with { CanFly = false, QuestsDone = [70179, 70286] }).Contains("The Land, Wind, and Sea"), true);
Check("flying right after the quest", Flying.Describe(rank13 with { CanFly = false, QuestsDone = [70181] }).Contains("come back"), true);
Check("the game's flag alone does not open flying", (Flying.IsOpen(13, new HashSet<uint> { 70179 }, true), Flying.IsOpen(13, new HashSet<uint> { 70181 }, true), Flying.IsOpen(9, new HashSet<uint> { 70181 }, true)), (false, true, false));
Check("flying is open", Flying.Describe(rank13 with { CanFly = true }), "Unlocked");
var blooms = data.Items.First(i => i.Nodes.Contains("Multicolored Isleblooms"));
bool Blooms(bool fly) => new AgendaPlanner(data, WorkshopData.Load()).CanGather(rank13 with { CanFly = fly, Rank = 20, KeyItems = Enumerable.Range(1, 19).ToHashSet() }, blooms);
Check("isleblooms only by flying", (Blooms(false), Blooms(true)), (false, true));

// Farming.
var places = PlaceData.Load();
{
    var shop = FarmRoute.ShopWay;
    var exporter = places.Npcs.Single(n => n.Id == 1043464);
    Check("the way to the shop starts where Isle Return arrives", System.Numerics.Vector3.Distance(shop[0], new(-268, 40, 226)) < 0.1f, true);
    Check("and ends within reach of the exporter", System.Numerics.Vector3.Distance(shop[^1], new(exporter.X, exporter.Y, exporter.Z)) < 2, true);
}

Check("24 routes, all with their own name", (FarmRoute.All.Count(), FarmRoute.All.Select(r => r.Name).Distinct().Count()), (24, 24));
foreach (var route in FarmRoute.All)
{
    var spots = route.Stops.Where(s => s.Node != 0).ToList();
    var first = route.Stops[0].Way[0];
    Check($"{route.Name}: at least 11 different spots, all known", spots.Select(s => s.Node).Distinct().Count() >= Farming.FewestSpots && spots.All(s => places.Nodes.Single(n => n.Id == s.Node).Type == s.Type && Farming.ItemsAt(s, data).Any()), true);
    Check($"{route.Name}: every stop is next to its spot", spots.Max(s => places.Nodes.First(n => n.Id == s.Node) is var n ? System.Numerics.Vector3.Distance(s.Way[^1], new(n.X, n.Y, n.Z)) : 0) < 3, true);
    Check($"{route.Name}: the way starts at the base", System.Numerics.Vector3.Distance(route.StartWay[0], new(-268, 40, 226)) < 1, true);
    var steps = route.Stops.Select((s, i) => (s, From: i == 0 ? route.StartWay[^1] : route.Stops[i - 1].Way[^1])).Append((route.Stops[0], route.Stops[^1].Way[^1]));
    Check($"{route.Name}: long steps are ridden", steps.All(x => x.Item1.Ride || System.Numerics.Vector3.Distance(x.Item2, x.Item1.Way[0]) < 60), true);
    var kind = Farming.Kind(route, data);
    Check($"{route.Name}: under water exactly if it goes below the sea", kind == "under water", first.Y < -20);
    Check($"{route.Name}: flies if it has to", kind == "on the ground" || route.Fly, true);
}

Check("the routes give all 48 items", Gathering.Items(data).Count(i => FarmRoute.All.Any(r => r.Stops.Any(s => Farming.ItemsAt(s, data).Contains(i)))), 48);
Check("a route leads to every item from the cave", string.Join(", ", Gathering.Items(data).Where(i => i.Cave && !FarmRoute.All.Any(r => r.Stops.Any(s => Farming.ItemsAt(s, data).Contains(i)))).Select(i => i.Name)), string.Empty);
Console.WriteLine("Cave items: " + string.Join(", ", Gathering.Items(data).Where(i => i.Cave).Select(i => i.Name)));

var tools13 = Enumerable.Range(1, 12).ToHashSet();
var (ground, air) = (Farming.Chosen(new()), Farming.Chosen(new() { Air = true }));
Check("the two cards", (ground.Name, air.Name), (FarmRoute.Ground, FarmRoute.Air));
Check("another route goes before the cards", Farming.Chosen(new() { Air = true, Route = "Iron Ore" }).Name + Farming.Chosen(new() { Route = "gone" }).Name, "Iron Ore" + FarmRoute.Ground);
Check("ground route is open at rank 13", Farming.Lacks(ground, rank13 with { KeyItems = tools13 }, data), null);
Check("ground route already gives sand before the shovel", Farming.Lacks(ground, rank13 with { Rank = 4, KeyItems = [1, 2] }, data), null);
Check("quartz route needs flying", Farming.Lacks(air, rank13 with { CanFly = false, QuestsDone = [], KeyItems = tools13 }, data)!.StartsWith("Needs flying"), true);
Check("quartz route is open with flying", Farming.Lacks(air, rank13 with { CanFly = true, KeyItems = tools13 }, data), null);
{
    var s = rank13 with { KeyItems = [.. Enumerable.Range(1, 13)], VisionRow = 31, CanFly = true, LockedItems = [.. data.Items.Select(i => i.Row)], Stock = data.Items.ToDictionary(i => i.Id, _ => 50) };
    string? Best(IslandSnapshot at, params string[] items) => Farming.Best(items.ToDictionary(i => "Island " + i, _ => 30), at, data, FarmRoute.All)?.Name;
    Check("Jellyfish and Coral are got under water", Best(s, "Jellyfish", "Coral"), "Jellyfish, Coral, Laver, Squid");
    Check("Clam too", Best(s, "Clam"), "Islefish, Clam, Laver, Squid");
    Check("the closed cave gives no stone either", Farming.Lacks(FarmRoute.All.First(r => r.Name == "Effervescent Water"), s, data), "Needs the cave Mountain Hollow");
    Check("not without flying", Best(s with { CanFly = false }, "Clam"), null);
    Check("the cave is closed", Farming.Lacks(FarmRoute.All.First(r => r.Name.StartsWith("Coal")), s, data), "Needs the cave Mountain Hollow");
    Check("and open after its vision", Farming.Lacks(FarmRoute.All.First(r => r.Name.StartsWith("Coal")), s with { VisionRow = 35, KeyItems = [.. Enumerable.Range(1, 19)] }, data), null);
    Check("a route with a full item is left out", Best(s with { Stock = new(s.Stock) { [data.Item("Island Jellyfish").Id] = 999 } }, "Coral"), null);
    var caveOpen = s with { Rank = 15, CanFly = true, VisionRow = 42, KeyItems = [.. Enumerable.Range(1, 19)], LockedItems = [] };
    string? Way(float x, float y, float z, IslandSnapshot at) => Farming.WayIntoCave(new(x, y, z), at, data)?.Route.Name;
    Check("the fixed ways into the cave", (Way(244, 53, -131, caveOpen), Way(425, 98, -300, caveOpen), Way(314, 75.5f, -290, caveOpen)), ("Gold Ore, Hawk's Eye Sand, Crystal", "Coal, Shale, Glimshroom", "Effervescent Water"));
    Check("none while the cave is closed", Way(244, 53, -131, s), null);
    Check("none without flying", Way(244, 53, -131, caveOpen with { CanFly = false }), null);
    Check("every spot in the cave has a way in", places.Nodes.Where(n => places.NodeTypes.First(t => t.Name == n.Type).Cave && Way(n.X, n.Y, n.Z, caveOpen) == null).Count(), 0);
    // Seen on 2026-12-31: stone was full, so none of the rocks in the cave could bring the four crystal clusters back.
    var fullOfStone = caveOpen with { Rank = 18, Stock = new() { [data.Item("Island Stone").Id] = 999 } };
    var (memory, crystals) = (new SpotMemory(), places.Nodes.Where(n => n.Type == "Island Crystal Cluster").ToList());
    System.Numerics.Vector3 Spot(NodeInfo n) => new(n.X, n.Y, n.Z);
    var (at, visits, length, order) = (Spot(crystals[2]), new List<NodeInfo>(), 0f, new List<string>());
    crystals.ForEach(c => memory.Empty(c.Id, 0));
    for (var step = 0; step < 47; step++)
    {
        // As the job does it: a crystal if one is back, otherwise the next one of the trip.
        var next = crystals.OrderBy(c => memory.Wait(c.Id, 0)).ThenBy(c => System.Numerics.Vector3.Distance(at, Spot(c))).First();
        if (memory.Wait(next.Id, 0) > 0)
            next = Gathering.Fillers(places, fullOfStone, data, at, Spot(next), true, true, memory.Wait(next.Id, 0), id => memory.Wait(id, 0))[0];
        if (step >= 14)
            length += System.Numerics.Vector3.Distance(at, Spot(next));
        order.Add(next.Type == "Island Crystal Cluster" ? "C" : "f");
        memory.Gathered(next.Id, 0);
        visits.Add(next);
        at = Spot(next);
    }

    Check("other spots are in the cave and give no stone", visits.All(v => places.NodeTypes.First(t => t.Name == v.Type) is { Cave: true } t && !t.Items.Contains("Island Stone")), true);
    Check("ten others first, then four crystals and seven others each round", string.Concat(order), "ffffffffffCCCC" + string.Concat(Enumerable.Repeat("fffffffCCCC", 3)));
    Console.WriteLine($"A round for crystals is about {length / 3:0} yalms in straight lines: {string.Join(", ", visits.Skip(14).Take(11).Select(v => $"{v.X:0}/{v.Y:0}/{v.Z:0}"))}");
    Check("every round takes the short way past the fungus", string.Join(", ", visits.Skip(25).Take(7).Concat(visits.Skip(36).Take(7)).Select(v => $"{v.X:0}/{v.Z:0}")),
        string.Join(", ", Enumerable.Repeat("291/-246, 332/-240, 414/-212, 433/-248, 429/-259, 433/-300, 390/-284", 2)));
    foreach (var goal in new[] { "Island Crystal Cluster", "Yellowish Rock" })
    {
        // With room for stone everything happens on the lowest floor.
        var room = fullOfStone with { Stock = [] };
        var (wants, seen, place, far, round) = (places.Nodes.Where(n => n.Type == goal).ToList(), new SpotMemory(), new System.Numerics.Vector3(263, 53, -149), 0f, new List<NodeInfo>());
        for (var step = 0; step < 44; step++)
        {
            var next = Gathering.NextOfLowestRound(places, room, data, place, id => seen.Wait(id, 0))
                ?? wants.Where(c => seen.Wait(c.Id, 0) == 0).MinBy(c => System.Numerics.Vector3.Distance(place, Spot(c)));
            if (next == null)
            {
                var first = wants.OrderBy(c => seen.Wait(c.Id, 0)).ThenBy(c => System.Numerics.Vector3.Distance(place, Spot(c))).First();
                next = Gathering.Fillers(places, room, data, place, Spot(first), true, true, seen.Wait(first.Id, 0), id => seen.Wait(id, 0))[0];
            }

            if (step >= 22)
                far += System.Numerics.Vector3.Distance(place, Spot(next));
            seen.Gathered(next.Id, 0);
            round.Add(next);
            place = Spot(next);
        }

        Check($"{goal}: only the eleven spots of the lowest floor, all in every round", (round.All(n => n.Y is > 50 and < 56), round.Skip(33).Select(n => n.Id).Distinct().Count(), round.Skip(33).Count(n => n.Type == goal)), (true, 11, wants.Count));
        Check($"{goal}: the shortest round, without a ride", (far / 2 < 180, round.Skip(33).Zip(round.Skip(34)).All(p => System.Numerics.Vector3.Distance(Spot(p.First), Spot(p.Second)) < 26)), (true, true));
        Console.WriteLine($"  A round is about {far / 2:0} yalms: {string.Join(", ", round.Skip(33).Select(n => $"{n.Type[0]}{n.X:0}/{n.Z:0}"))}");
    }

    NodeInfo? OnRound(IslandSnapshot with, float y, params uint[] gone) => Gathering.NextOfLowestRound(places, with, data, new(256, y, -113), id => gone.Contains(id) ? 3 : 0);
    var withRoom = fullOfStone with { Stock = [] };
    Check("the round goes on behind gathered and broken spots", (OnRound(withRoom, 53)?.Id, OnRound(withRoom, 53, 10187842)?.Id, OnRound(withRoom, 53, 10187842, 10187840)?.Id), ((uint?)10187842, (uint?)10187840, (uint?)10187843));
    // Seen on 2026-12-31: with only eleven spots, the order of the last round stays until ten others were gathered elsewhere.
    uint[] oldOrder = [10187843, 10187842, 10187836, 10335303, 10187837, 10187839, 10187841, 10187840, 10187838, 10187844, 10187845];
    var keeps = new SpotMemory();
    foreach (var id in oldOrder)
        keeps.Gathered(id, 0);
    List<uint> Walk(int steps)
    {
        var (stand, ids) = (new System.Numerics.Vector3(263, 53, -149), new List<uint>());
        for (var i = 0; i < steps && Gathering.NextOfLowestRound(places, withRoom, data, stand, id => keeps.Wait(id, 0)) is { } n; i++)
        {
            keeps.Gathered(n.Id, 0);
            ids.Add(n.Id);
            stand = Spot(n);
        }

        return ids;
    }

    Check("an old order stays", Walk(11).SequenceEqual(oldOrder), true);
    for (var i = 1u; i <= 10; i++)
        keeps.Gathered(i, 0);
    Check("and ends after ten spots elsewhere", string.Join(" ", Walk(11)), "10187837 10187839 10187842 10187840 10187843 10187845 10187836 10335303 10187844 10187838 10187841");
    Check("no such round from another floor or with full stone", (OnRound(withRoom, 75), OnRound(fullOfStone, 53)), ((NodeInfo?)null, (NodeInfo?)null));
    Check("these four items only come from the lowest floor", string.Join(", ", Gathering.Items(data).Where(Gathering.OnlyOnLowestFloor).Select(i => i.Name).Order()), "Island Crystal Formation, Island Gold Ore, Island Hawk's Eye Sand, Island Yellow Copper Ore");
    Check("nothing to go to with everything full", Gathering.Fillers(places, caveOpen with { Rank = 18, Stock = data.Items.ToDictionary(i => i.Id, _ => 999) }, data, new(294, 53, -124), new(294, 53, -124), true, true, 7, _ => 0).Count, 0);
    Check("a ramp up and one down", string.Join(", ", Farming.Ramps(data).Select(r => $"{r.Way[0].Y:0} to {r.Way[^1].Y:0}")), "53 to 76, 76 to 53");
    var once = new SpotMemory();
    once.Gathered(1, 0);
    for (var i = 2u; i < 11; i++)
        once.Gathered(i, 0);
    once.Empty(99, 0);
    once.Empty(1, 0);
    Check("looking at empty spots does not count", (once.Wait(1, 0), once.Wait(2, 0), once.Wait(99, 0), once.Wait(1, 1800000)), (1, 2, 10, 0));
    var unfarmed = Gathering.Items(data).Where(i => Gathering.CanFarm(s, i, data) && Farming.Best(new Dictionary<string, int> { [i.Name] = 30 }, s, data, FarmRoute.All) == null).Select(i => i.Name);
    Check("every open item has a route", string.Join(", ", unfarmed), "");
    Console.WriteLine("Routes at rank 13: " + string.Join("; ", Gathering.Items(data).Where(i => Gathering.CanFarm(s, i, data)).GroupBy(i => Farming.Best(new Dictionary<string, int> { [i.Name] = 30 }, s, data, FarmRoute.All)?.Name).Select(g => $"{g.Key} <- {string.Join(", ", g.Select(i => Planner.Short(i.Name)))}")));
    Console.WriteLine("Closed: " + string.Join("; ", FarmRoute.All.Select(r => (r.Name, L: Farming.Lacks(r, s, data))).Where(x => x.L != null)));
}

Check("EXP counts on over a new rank", Farming.TotalExp(rank13 with { Rank = 14, Exp = 10 }, data) - Farming.TotalExp(rank13 with { Rank = 13, Exp = data.RankExp[12] - 5 }, data), 15);
Check("times", string.Join(' ', new[] { "01:30", "1:30", "0130", "2", "23:59", " 00:01 " }.Select(Farming.ParseTime)), "90 90 90 120 1439 1");
Check("what is no time", new[] { "", "0", "00:00", "24:00", "1:60", "a:10", "1:2:3", "-1:00", ":30", "123456" }.All(t => Farming.ParseTime(t) == null), true);
Check("a time is shown as it is typed", Farming.TimeText(90) + Farming.TimeText(1439), "01:3023:59");
Check("only an hour or a set time limits farming", string.Join(' ', Enum.GetValues<FarmEnd>().Select(e => Farming.Limit(new() { End = e, Minutes = 90 })?.TotalMinutes.ToString() ?? "-")), "- 60 - 90");
Check("time left", Farming.TimeLeft(TimeSpan.FromSeconds(5410)) + ", " + Farming.TimeLeft(TimeSpan.FromSeconds(30)), "1 h 31 min left, 1 min left");
Check("saved choices keep their meaning", string.Join(' ', Enum.GetValues<FarmEnd>().Cast<int>().Zip(Enum.GetNames<FarmEnd>())), "(0, NextRank) (1, Hour) (2, Stop) (3, Time)");
Check("nothing happens after farming unless it was chosen", new FarmSettings().After, FarmAfter.Nothing);
Check("programs are not closed by force", PowerOff.Command.Contains("/f") || !PowerOff.Command.EndsWith("/t 0"), false);
{
    // The same way the PC is turned off, with a harmless command.
    var proof = Path.Combine(Path.GetTempPath(), $"steward {Guid.NewGuid():N}.txt");
    using var game = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ping.exe", "-n 3 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
    using var waiting = PowerOff.RunAfter(game.Id, 30, $"Set-Content -LiteralPath '{proof}' done");
    System.Threading.Thread.Sleep(1000);
    var early = File.Exists(proof);
    for (var i = 0; i < 50 && !File.Exists(proof); i++)
        System.Threading.Thread.Sleep(100);
    Check("a command runs once a program has closed", (early, File.Exists(proof)), (false, true));
    File.Delete(proof);
}

Check("selling keeps what is kept", Farming.ToSell(999, 200, 50), 799);
Check("selling keeps what is needed", Farming.ToSell(999, 200, 300), 699);
Check("selling never goes below", Farming.ToSell(100, 200, 0), 0);

// "Do everything" decides on the crafts first and keeps them, while the list of missing things gets shorter.
var decided = DateTime.SpecifyKind(new DateTime(2026, 12, 26, 23, 0, 0), DateTimeKind.Utc);
var bare = rank13 with { Stock = [], Workshops = Built(3, 3) };
var crafter = new AgendaPlanner(data, WorkshopData.Load());
var firstPlan = crafter.Build(bare, planner.Build(bare), decided, 2)!;
var lacking = firstPlan.Needs.First(n => n is { Source: SourceKind.Gather, Missing: > 0, Reachable: true });
Check("the recipes give a list to gather", Chores.ToDo(firstPlan).Any(l => l.StartsWith("To gather") && l.Contains($"{lacking.Missing} {Planner.Short(lacking.Item)}")), true);
var richer = bare with { Stock = new() { [lacking.Id] = lacking.Need } };
var kept = crafter.Update(firstPlan, richer, planner.Build(richer), decided);
Check("the crafts stay the same", ReferenceEquals(kept.Days, firstPlan.Days), true);
Check("the gathered item is off the list", Chores.MissingToGather(kept).ContainsKey(lacking.Item), false);
Check("the other items are still on it", Chores.MissingToGather(kept).Count, Chores.MissingToGather(firstPlan).Count - 1);
Check("nothing changes without new items", Chores.ToDo(crafter.Update(firstPlan, bare, planner.Build(bare), decided)).SequenceEqual(Chores.ToDo(firstPlan)), true);
Console.WriteLine("  " + string.Join("\n  ", Chores.ToDo(firstPlan)));

// Granaries.
{
    GranaryChoice To(int granary, int place) => new(granary, place, $"place {place}");
    string Kept(GranaryChoice[] wanted, params GranaryRun[] runs) => string.Join(",", Spending.KeepPlaces(wanted, runs).Select(g => $"{g.Granary}>{g.Expedition}"));
    Check("swapped granaries stay", Kept([To(0, 2), To(1, 1)], new(1, 6, 0), new(2, 6, 0)), "0>1,1>2");
    Check("one stays, the other takes the new place", Kept([To(0, 3), To(1, 1)], new(1, 6, 0), new(2, 6, 0)), "0>1,1>3");
    Check("both may go to the same place", Kept([To(0, 1), To(1, 1)], new(1, 6, 0), new(2, 6, 0)), "0>1,1>1");
    Check("idle granaries follow the plan", Kept([To(0, 2), To(1, 1)], new(1, 0, 0), new(2, 0, 0)), "0>2,1>1");
    Check("so do unknown ones", Kept([To(0, 2), To(1, 1)]), "0>2,1>1");

    DateTime Utc(int day, int hour) => new(2026, 12, day, hour, 0, 0, DateTimeKind.Utc);

    // Day by day. What the first reset brings can be used on day 2 of the month, and so on. Granary 0 brings 4 a day, granary 1 brings 3.
    var collected = Enumerable.Range(2, 14).Select(d => Utc(d, 8)).ToList();
    GranaryRoute Way(RareNeed[] needs, int? first = 1, int? second = 2) => GranaryRoute.Plan(needs, [new(0, 4, first), new(1, 3, second)], collected);
    string Places(GranaryRoute r, int granary, int days = 5) => string.Join("", Enumerable.Range(0, days).Select(d => r.PlaceOf(granary, d)?.ToString() ?? "-"));
    var moving = Way([new(1, Utc(9, 0), 7), new(2, Utc(9, 0), 6), new(3, Utc(12, 0), 8)]);
    Check("a granary moves on when its item is complete", (Places(moving, 0), Places(moving, 1)), ("1133-", "223--"));
    Check("and nothing is late", moving.Missing([new(1, Utc(9, 0), 7), new(2, Utc(9, 0), 6), new(3, Utc(12, 0), 8)]), (0, 0));
    Check("both go to one place if time is short", (Places(Way([new(1, Utc(3, 9), 14), new(2, Utc(9, 0), 6)]), 0, 3), Places(Way([new(1, Utc(3, 9), 14), new(2, Utc(9, 0), 6)]), 1, 4)), ("112", "112-"));
    Check("a craft comes before a building", Places(Way([new(1, DateTime.MaxValue, 30), new(2, DateTime.MaxValue, 30), new(3, Utc(3, 9), 5)]), 0, 2), "31");
    Check("nothing is brought for a craft that is lost anyway", Places(Way([new(1, Utc(2, 9), 90), new(2, Utc(9, 0), 6)], null, null), 0, 2)[1], '2');
    Check("spare days get the spare place", Places(Way([new(1, Utc(9, 0), 4)]).Fill(new Dictionary<int, int> { [0] = 5, [1] = 6 }), 0, 3), "155");

    // Against every fixed choice of places: moving is never worse, and after the first day the rest of the plan still holds.
    var random = new Random(7);
    var (worse, better, unstable) = (0, 0, 0);
    for (var n = 0; n < 4000; n++)
    {
        var needs = Enumerable.Range(0, random.Next(1, 7)).Select(_ => new RareNeed(random.Next(1, 7), random.Next(6) == 0 ? DateTime.MaxValue : Utc(random.Next(2, 14), random.Next(24)), random.Next(1, 13))).ToList();
        var senders = new List<Sender> { new(0, random.Next(2, 7), random.Next(1, 7)), new(1, random.Next(2, 7), random.Next(1, 7)) };
        var route = GranaryRoute.Plan(needs, senders, collected);
        var fixedBest = (from a in Enumerable.Range(1, 6) from b in Enumerable.Range(1, 6)
            select GranaryRoute.Plan([], senders, collected).Fill(new Dictionary<int, int> { [0] = a, [1] = b }).Missing(needs)).Min();
        var compared = route.Missing(needs).CompareTo(fixedBest);
        worse += compared > 0 ? 1 : 0;
        better += compared < 0 ? 1 : 0;
        if (needs.All(x => x.At == DateTime.MaxValue) || route.Missing(needs).Crafts > 0)
            continue;
        var moved = GranaryRoute.Plan(needs, [.. senders.Select(s => s with { Current = route.PlaceOf(s.Granary, 0) ?? s.Current })], collected);
        unstable += moved.Missing(needs).Crafts > 0 ? 1 : 0;
    }

    Console.WriteLine($"  granary plans on 4000 random needs: better than any fixed places {better}, worse {worse}");
    Check("moving granaries are hardly ever worse than fixed ones", worse < 40, true);
    Check("planning again from there keeps every craft in time", unstable, 0);
    Check("before the reset nothing changes", Spending.Carry([new(1, 7, 2)], Utc(27, 7), Utc(27, 7).AddMinutes(59))[0], new GranaryRun(1, 7, 2));
    Check("the daily reset takes one day, and brings something", Spending.Carry([new(1, 7, 0)], Utc(27, 7), Utc(27, 13))[0], new GranaryRun(1, 6, GranaryRun.Unknown));
    Check("a trip does not end below zero", Spending.Carry([new(1, 2, 0)], Utc(20, 9), Utc(27, 13))[0].DaysLeft, 0);
}

// The cards on the Today page.
Chore Card(ChoreKind kind, IslandSnapshot island, int days = 7) => Chores.Today(island, planner.Build(island), null, days, DateTime.UtcNow).First(c => c.Kind == kind);
var tended = rank13 with
{
    Animals = [new(9, 30, 2, false, false, false)], Crops = [new(1, 1, 3, 0, false, false)],
    Granaries = Built(3, 2), GranariesKnown = true, GranaryRuns = [new(1, 7, 0), new(2, 7, 0)], SeafarerCowries = 1045,
};
Check("a fed animal is no task", Card(ChoreKind.Animals, tended), new Chore(ChoreKind.Animals, 0, "All happy", "Nothing to collect", "Check on them"));
Check("a watered sprout is no task", Card(ChoreKind.Crops, tended).Tasks, 0);
Check("granaries that are out are no task", Card(ChoreKind.Granaries, tended), new Chore(ChoreKind.Granaries, 0, "Out for 7 days", "Paid for the whole time", "Extend"));
var neglected = tended with
{
    Animals = [new(9, 0, 0, true, false, false), new(9, 0, 0, true, true, false)], Crops = [new(0, 0, 3, 0, false, false), new(1, 4, 1, 0, false, false), new(0, 0, 0, 0, true, false)],
    GranaryRuns = [new(1, 2, 0), new(0, 0, 0)],
};
Check("hungry and with leavings are two tasks, paid care is left out", Card(ChoreKind.Animals, neglected), new Chore(ChoreKind.Animals, 2, "1 is hungry", "1 leaving to collect", "Take care of them"));
Check("ripe, empty and dry are three tasks", Card(ChoreKind.Crops, neglected).Tasks, 3);
Check("one idle granary, five days for one and seven for the other", Card(ChoreKind.Granaries, neglected), new Chore(ChoreKind.Granaries, 1, "1 waiting", "Sending costs 600", "Send"));
Check("never more than the player has", Card(ChoreKind.Granaries, neglected with { SeafarerCowries = 130 }).Detail, "Sending costs 100");
Check("granaries that were not looked at are no task", Card(ChoreKind.Granaries, neglected with { GranariesKnown = false }).Tasks, 0);
Check("a finished granary needs a click", Card(ChoreKind.Buildings, tended with { Stock = [], Granaries = [new(3, 0, true), new(2, 0, false)] }).Headline, "1 finished");
Check("a granary under construction tells when it is ready", Card(ChoreKind.Buildings, tended with { Stock = [], Granaries = [new(3, 5, true), new(2, 0, false)] }).Detail, "Next one in about 5 h");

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

// Quests.
{
    QuestCard Quest(IslandSnapshot s, uint id) => Quests.Cards(s).Single(c => c.Quest.Id == id);
    var afterYarn = rank13 with { QuestsDone = [70179, 70181, 70265, Quests.GrowingLight], QuestsAccepted = [], VisionRow = 31, Workshops = Built(3, 3, 3, 0), Granaries = Built(3, 2), Landmarks = Marks(2, 1, 2, 3, 0) };
    Check("the user's island: three quests done, none open", (Quests.Cards(afterYarn).Count(c => c.Status == QuestStatus.Done), Quests.Open(afterYarn) == null), (3, true));
    Check("what An Ideal Marriage still needs", string.Join("; ", Quest(afterYarn, 70299).Requirements.Where(r => !r.Met).Select(r => r.Text)),
        "Island rank 15, you are at 13; Workshops finished: 3 of 4; Landmarks finished: 4 of 5; Vision \"The Land of Luxury\"");
    var marriage = afterYarn with { Rank = 15, VisionRow = 37 };
    Check("it opens with rank and vision", (Quest(marriage, 70299).Status, Quests.Open(marriage)!.Quest.Id), (QuestStatus.Ready, 70299u));
    Check("a finished vision does not list its buildings", Quest(marriage, 70299).Requirements.Count, 3);
    var started = marriage with { QuestsAccepted = [70299], QuestSteps = new() { [70299] = 3 } };
    Check("a quest in the journal tells its step", (Quest(started, 70299).Status, Quest(started, 70299).Now), (QuestStatus.InJournal, "Show the cozy cabin to Emmanellain and Sicard"));
    var late = afterYarn with { Rank = 19, VisionRow = 44, QuestsDone = [70179, 70181, 70265, 70299, 70329] };
    Check("the last quest waits for the main story", Quest(late, 70330).Requirements.Single(r => !r.Met).Text, "Main story quest \"Growing Light\"");
    Check("and opens with it", Quests.Open(late with { QuestsDone = [.. late.QuestsDone, Quests.GrowingLight] })?.Quest.Id, 70330u);
    Check("a new island has nothing to start", Quests.Open(afterYarn with { QuestsDone = [], Rank = 1 }), null);
    foreach (var quest in Quests.All.Skip(1))
        Check($"{quest.Name}: steps count up to the last one", quest.Steps.Select(s => s.Sequence).SequenceEqual([.. Enumerable.Range(1, quest.Steps.Length - 1), 255]), true);
}

// Finished island.
var end = planner.Build(rank13 with
{
    Rank = 20, Exp = 0, VisionRow = 44, VillageLevel = 6, Cabin = 5, Workshops = Built(5, 5, 5, 5), Granaries = Built(5, 5), Landmarks = Marks(1, 2, 2, 4, 6),
    KeyItems = Enumerable.Range(1, 19).ToHashSet(), LockedItems = [], QuestsDone = Quests.All.Select(q => q.Id).Append(Quests.GrowingLight).ToHashSet(),
});
Check("finished island has no goals left", end.Goals.Count(g => g.Status != GoalStatus.Done), 0);

var copy = JsonSerializer.Deserialize<IslandSnapshot>(JsonSerializer.Serialize(rank13))!;
Check("a saved snapshot gives the same plan", planner.Build(copy).Materials.Sum(m => m.Need), plan.Materials.Sum(m => m.Need));

// Spending cowries. The numbers of the first case are what the game took on 2026-12-26: 500 for two granaries with 2 days left each.
var trips = Spending.Trips([(0, 4, 7, 2), (1, 5, 1, 2)], 7, 1045, out var poor);
Check("granaries cost 50 a day each", trips.Sum(t => t.Cost), 500);
Check("granaries go out for 7 days", trips.All(t => t.Days == 7), true);
trips = Spending.Trips([(0, 4, 4, 7), (1, 5, 1, 7)], 7, 545, out poor);
Check("a paid granary only changes its place", (trips.Count, trips[0].Granary, trips[0].Cost, trips[0].Days), (1, 1, 0, 7));
trips = Spending.Trips([(0, 4, 0, 0), (1, 5, 0, 0), (2, 6, 6, 1)], 7, 380, out poor);
Check("cowries go to the first granaries", string.Join(" ", trips.Select(t => $"{t.Granary}:{t.Days}")) + " poor " + string.Join(",", poor), "0:7 poor 1");
Check("never more than there is", trips.Sum(t => t.Cost) <= 380, true);
Check("a question adds up", new SpendQuestion(SpendKind.Seeds, "", [("a", 6), ("b", 8)], 20).Total, 14);

// The report of a job.
var job = new JobReport { Name = "Do everything", Start = DateTime.Now };
job.Plan(["one", "two", "three", "four"]);
job.Add("lost, nothing runs yet");
job.Begin(0);
job.Add("fine");
job.EndStep(StepState.Done);
job.Begin(1);
job.Add("broken");
job.EndStep(StepState.Problem);
job.EndStep(StepState.Done);
job.Begin(2);
job.EndStep(StepState.Stopped);
(job.End, job.Cowries, job.Exp) = (job.Start.AddSeconds(100), -506, 240);
Check("report states", string.Join(" ", job.Steps.Select(s => s.State)), "Done Problem Stopped Waiting");
Check("report lines", string.Join("|", job.Steps.SelectMany(s => s.Lines)), "fine|broken");
Check("report summary", job.Summary(), $"1 of 4 steps done, 1 problem, stopped, 2 min, {506:N0} cowries spent, {240:N0} EXP earned");
Check("a long job only shows its summary", job.Told, "");

// A job that had nothing to do says so, and why. Before, it just said "finished, 0 s".
var idle = new JobReport { Name = "Catching animals", Start = DateTime.Now };
idle.Plan(["Catching animals"]);
idle.Begin(0);
idle.Add("The animal comes at 10:08.");
idle.MarkIdle("The animal comes at 10:08.");
Check("not idle while it runs", idle.Idle, null);
idle.EndStep(StepState.Done);
(idle.End, idle.Cowries, idle.Exp) = (idle.Start, 0, 0);
Check("the reason is told", (idle.Idle, idle.Told), ("The animal comes at 10:08.", "The animal comes at 10:08."));
Check("summary of nothing", idle.Summary(), "Nothing to do, 0 s");
Check("the reason survives saving", System.Text.Json.JsonSerializer.Deserialize<JobReport>(System.Text.Json.JsonSerializer.Serialize(idle))!.Idle, idle.Idle);
Check("old reports still load", System.Text.Json.JsonSerializer.Deserialize<JobReport>("{\"Name\":\"Old\",\"Steps\":[{\"Name\":\"Old\",\"State\":2,\"Lines\":[\"Fed 3.\"]}]}")! is { Idle: null, Told: "Fed 3." }, true);
var half = new JobReport { Name = "Taking care of the animals", Start = DateTime.Now };
half.Plan(["Collect leavings", "Feed animals"]);
half.Begin(0);
half.Add("Nothing to collect.");
half.MarkIdle("Nothing to collect.");
half.EndStep(StepState.Done);
half.Begin(1);
foreach (var line in new[] { "Made 3 Sweetfeed.", "17 have already eaten.", "Fed 1 of 1." })
    half.Add(line);
half.EndStep(StepState.Done);
Check("half idle is not idle", (half.Idle == null, half.Told, half.Summary()), (true, "Made 3 Sweetfeed.\n17 have already eaten.\nFed 1 of 1.", "2 of 2 steps done"));
var failedJob = new JobReport { Name = "x", Start = DateTime.Now };
failedJob.Plan(["x"]);
failedJob.Begin(0);
failedJob.MarkIdle("why");
failedJob.EndStep(StepState.Problem);
Check("a problem is never nothing to do", failedJob.Idle, null);
Check("report survives saving", System.Text.Json.JsonSerializer.Deserialize<JobReport>(System.Text.Json.JsonSerializer.Serialize(job))!.Summary(), job.Summary());

Console.WriteLine();
Print(plan, all: false);
return Finish();

int Finish()
{
    Console.WriteLine(failures == 0 ? "\nAll checks passed" : $"\n{failures} checks FAILED");
    return failures == 0 ? 0 : 1;
}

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
    Console.WriteLine("  TO DO\n    " + string.Join("\n    ", Chores.ToDo(a)));
    Console.WriteLine("  plant " + string.Join(", ", a.Plant.Select(p => $"{p.Plots} {p.Crop.Crop}{(p.ForAgenda ? "" : " (stock)")}")));
    Console.WriteLine("  granaries " + string.Join(", ", a.Granaries.Select(g => $"{g.Granary + 1}: {data.Expeditions.First(e => e.Id == g.Expedition).Name} ({g.Reason})")));
    a.Notes.ForEach(n => Console.WriteLine("  note: " + n));
}
