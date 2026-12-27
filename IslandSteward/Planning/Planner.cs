using System;
using System.Collections.Generic;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

public sealed record MaterialNeed(ItemInfo Item, int Need, int Have, int FirstRank, string Source)
{
    public int Missing => Math.Max(0, this.Need - this.Have);
}

public sealed record RankForecast(int Rank, int ExpLeft, int GoalExp, double Days);

public sealed record Plan(
    List<Goal> Goals,
    List<MaterialNeed> Materials,
    List<RankForecast> Forecast,
    List<string> Advice,
    string Vision,
    string Objective,
    int DailyWorkshopExp,
    int DailyCareExp);

/// <summary>Turns a snapshot into a list of goals up to rank 20. Uses no game functions, so tools/Checks can test it.</summary>
public sealed class Planner(IslandData data)
{
    public const int MaxRank = 20;

    private static readonly string[] Roman = ["", "I", "II", "III", "IV", "V", "VI"];
    private static readonly int[] WorkshopRank = [3, 3, 5, 15];
    private static readonly int[] WorkshopVillage = [1, 1, 3, 6];
    private static readonly int[] GranaryRank = [5, 7];
    private static readonly int[] GranaryVillage = [3, 4];
    private static readonly int[] LandmarkRank = [4, 5, 7, 9, 15];
    private static readonly int[] LandmarkExp = [1620, 1800, 1995, 2460, 4550];

    // Pathfinder VI: the wiki gives 3,280 and 4,875. The lower one is used.
    private static readonly (int Rank, int Exp, int Cowries, int ToolKey)[] Expansions =
        [(3, 1520, 0, 0), (4, 2025, 500, 9), (5, 2160, 1000, 10), (7, 2565, 1500, 11), (9, 3280, 3000, 12), (15, 3280, 3000, 16)];

    // LastRow: last MJIProgress row of the vision. Rank: when it can be completed.
    private static readonly (string Name, int LastRow, int Rank, int Exp)[] Visions =
    [
        ("The Coziest of Cabins", 6, 1, 2500), ("Top Crops", 12, 2, 3000), ("Adorable Animals", 19, 2, 4000),
        ("A Workshop of Wonders", 25, 3, 5000), ("The Perfect Paradise", 27, 9, 7500), ("Passionate Pioneering", 29, 12, 10000),
        ("Delightful Discovery", 34, 12, 13500), ("The Land of Luxury", 36, 15, 15000),
        ("A Subterranean Investigation", 41, 15, 17500), ("An Idyllic Island", 43, 19, 20000),
    ];

    private static readonly Dictionary<string, int> Nothing = [];

    public Plan Build(IslandSnapshot s)
    {
        var goals = new List<Goal>();
        this.AddTools(goals, s);
        AddExpansions(goals, s);
        this.AddCabinAndFields(goals, s);
        this.AddBuildings(goals, s, "Workshop", s.Workshops, WorkshopRank, WorkshopVillage, GoalKind.Workshop);
        this.AddBuildings(goals, s, "Granary", s.Granaries, GranaryRank, GranaryVillage, GoalKind.Granary);
        this.AddLandmarks(goals, s);
        this.AddCaves(goals, s);
        AddVisions(goals, s);
        AddQuests(goals, s);

        goals = goals.OrderBy(g => g.Rank).ThenBy(g => g.Kind).ToList();
        this.ReserveStock(goals, s);

        var step = data.VisionSteps.FirstOrDefault(v => v.Row == s.VisionRow);
        var workshopExp = (int)Math.Round(s.Workshops.Count(w => w.Level > 0) * 24 * 70 * 5 / 7.0);
        var careExp = (s.Crops.Count(c => c.Type != 0) * 120 / 2) + (s.Animals.Count * 50);
        var materials = this.SumMaterials(goals, s);
        return new Plan(goals, materials, this.Forecast(goals, s, careExp), this.Advise(materials, s),
            step?.Vision ?? "No vision in progress", step?.Objective ?? string.Empty, workshopExp, careExp);
    }

    /// <summary>The Mountain Hollow is open once something that only exists inside has been gathered, or its vision is over.</summary>
    private bool HollowOpen(IslandSnapshot s) => s.VisionRow > 34 || this.EverHad(s, "Island Coal", "Island Glimshroom", "Island Effervescent Water");

    private bool MotherLodeOpen(IslandSnapshot s) => s.VisionRow > 41 || this.EverHad(s, "Island Yellow Copper Ore", "Island Hawk's Eye Sand");

    // Granaries never bring an item that was not gathered by hand first, so this really proves access.
    private bool EverHad(IslandSnapshot s, params string[] names) => names.Any(n => !s.LockedItems.Contains(data.Item(n).Row));

    private void AddTools(List<Goal> goals, IslandSnapshot s)
    {
        foreach (var tool in data.Tools)
        {
            // Tools handed to a mammet may leave the list, so the result of using them counts as well.
            var expansion = Array.FindIndex(Expansions, e => e.ToolKey == tool.Key);
            var used = (expansion >= 0 && s.VillageLevel > expansion)
                || (tool.Key == 7 && s.CropCareUnlocked) || (tool.Key == 8 && s.AnimalCareUnlocked)
                || (tool.Key == 15 && this.HollowOpen(s)) || (tool.Key == 19 && this.MotherLodeOpen(s));
            var blocked = tool.Key switch
            {
                13 when FinishedLandmarks(s) < 4 || s.Cabin < 3 || s.Cropland.Level < 3 || s.Pasture.Level < 3
                    => "Needs four finished landmarks, and cabin, cropland and pasture III",
                15 when s.VisionRow < 34 => "Comes with the vision \"Delightful Discovery\"",
                19 when s.VisionRow < 41 => "Comes with the vision \"A Subterranean Investigation\"",
                _ => s.LockedTools.Contains(tool.Key) ? "Not in the crafting log yet" : null,
            };
            Add(goals, s, new Goal("Craft " + tool.Name, GoalKind.Tool, tool.Rank, tool.Exp, 0, tool.Materials),
                used || s.KeyItems.Contains(tool.Key), "Sanctuary Crafting Log", blocked);
        }
    }

    private static void AddExpansions(List<Goal> goals, IslandSnapshot s)
    {
        for (var i = 0; i < Expansions.Length; i++)
        {
            var e = Expansions[i];
            var blocked = s.VillageLevel < i ? "Clear the previous area first"
                : e.ToolKey != 0 && !s.KeyItems.Contains(e.ToolKey) ? "Craft its builder's tools first" : null;
            Add(goals, s, new Goal($"Clear new land {Roman[i + 1]}", GoalKind.Expansion, e.Rank, e.Exp, e.Cowries, Nothing),
                s.VillageLevel > i, $"Talk to Pathological Pathfinder Mk. {Roman[i + 1]}", blocked);
        }
    }

    private void AddCabinAndFields(List<Goal> goals, IslandSnapshot s)
    {
        foreach (var b in data.Buildings.Where(b => b.Type == "Cabin"))
        {
            Add(goals, s, new Goal(b.Name, GoalKind.Cabin, b.Rank, b.Exp, 0, b.Materials) { Upgrade = b.Level > 1 ? new(GoalKind.Cabin, 0, b.Level) : null, Logboard = Logboards.Cabin }, s.Cabin >= b.Level,
                "Cozy cabin logboard", s.Cabin < b.Level - 1 ? "Upgrade the cabin one level at a time" : null);
        }

        foreach (var (name, npc, field) in new[] { ("Cropland", "Produce Producer", s.Cropland), ("Pasture", "Creature Comforter", s.Pasture) })
        {
            for (var level = 1; level <= 3; level++)
            {
                var goal = new Goal($"{name} {Roman[level]}", GoalKind.Field, level switch { 1 => 2, 2 => 4, _ => 7 }, 0,
                    level switch { 1 => 0, 2 => 1000, _ => 1500 }, Nothing, level switch { 1 => 0, 2 => 2, _ => 4 });
                AddBuilt(goals, s, goal, field, level, "Talk to the " + npc, s.Cabin < level ? $"Needs Cozy Cabin {Roman[level]}" : null);
            }
        }
    }

    private void AddBuildings(List<Goal> goals, IslandSnapshot s, string type, List<BuildingState> built, int[] slotRank, int[] village, GoalKind kind)
    {
        for (var slot = 0; slot < slotRank.Length; slot++)
        {
            var state = slot < built.Count ? built[slot] : new BuildingState(0, 0, false);
            foreach (var b in data.Buildings.Where(b => b.Type == type))
            {
                var hours = b.FastRank > 0 && s.Rank >= b.FastRank ? b.FastHours : b.Hours;
                var goal = new Goal($"{type} {slot + 1}: level {Roman[b.Level]}", kind, Math.Max(b.Rank, slotRank[slot]), b.Exp, 0, b.Materials, hours)
                {
                    Upgrade = b.Level > 1 ? new(kind, slot, b.Level) : null,
                    Logboard = Logboards.OfBuilding(state.Place),
                };
                AddBuilt(goals, s, goal, state, b.Level, "Its facility logboard", s.VillageLevel < village[slot] ? "Clear the land first" : null);
            }
        }
    }

    private void AddLandmarks(List<Goal> goals, IslandSnapshot s)
    {
        // The same landmark may stand on several plots, so suggest whichever costs least.
        var plots = Enumerable.Range(0, 5).Select(i => i < s.Landmarks.Count ? s.Landmarks[i] : new LandmarkState(0, 0, false)).ToList();
        var builtBefore = plots.Count(p => p.Id != 0);
        for (var plot = 0; plot < 5; plot++)
        {
            var state = plots[plot];
            if (state.Id != 0)
            {
                var name = data.Landmarks.FirstOrDefault(l => l.Id == state.Id)?.Name ?? "Landmark";
                AddBuilt(goals, s, new Goal($"Landmark {Roman[plot + 1]}: {name}", GoalKind.Landmark, LandmarkRank[plot], LandmarkExp[plot], 0, Nothing, 12) { Logboard = Logboards.OfLandmark(plot) },
                    new BuildingState(1, state.HoursLeft, state.Constructing), 1, "Its landmark logboard", null);
                continue;
            }

            var rank = Math.Max(s.Rank, LandmarkRank[plot]);
            var pick = data.Landmarks.Where(l => !l.NeedsPermit && l.Rank <= rank).MinBy(l => this.MissingFor(l.Materials, s));
            Add(goals, s, new Goal($"Landmark {Roman[plot + 1]}: {pick?.Name ?? "any"}", GoalKind.Landmark, LandmarkRank[plot], LandmarkExp[Math.Min(builtBefore++, 4)], 0,
                    pick?.Materials ?? Nothing, 12), false, "Its landmark logboard", s.VillageLevel < plot + 2 ? "Clear the land first" : null);
        }
    }

    private int MissingFor(Dictionary<string, int> materials, IslandSnapshot s) =>
        materials.Sum(m => Math.Max(0, m.Value - s.Stock.GetValueOrDefault(data.Item(m.Key).Id)) * (data.Item(m.Key).Nodes.Count == 0 ? 10 : 1));

    private void AddCaves(List<Goal> goals, IslandSnapshot s)
    {
        Add(goals, s, new Goal("Open the Mountain Hollow", GoalKind.Cave, 12, 0, 0, Nothing), this.HollowOpen(s),
            "Take the spelunking tools to the Determined Digger in the mountains", s.KeyItems.Contains(15) ? null : "Craft Mammet-sized Spelunking Tools first");
        Add(goals, s, new Goal("Open the Mother Lode", GoalKind.Cave, 15, 0, 0, Nothing), this.MotherLodeOpen(s),
            "Take the splendiferous tools to the Determined Digger in the cave", s.KeyItems.Contains(19) ? null : "Craft Splendiferous Spelunking Tools first");
    }

    private static void AddVisions(List<Goal> goals, IslandSnapshot s)
    {
        for (var i = 0; i < Visions.Length; i++)
        {
            var v = Visions[i];
            var blocked = v.Name switch
            {
                // Visions come one after the other.
                _ when i > 0 && s.VisionRow <= Visions[i - 1].LastRow => $"After the vision \"{Visions[i - 1].Name}\"",
                "The Perfect Paradise" when Finished(s.Workshops) < 3 || Finished(s.Granaries) < 2 || FinishedLandmarks(s) < 4
                    => "Needs 3 workshops, 2 granaries and 4 landmarks, all finished",
                "The Land of Luxury" when Finished(s.Workshops) < 4 || Finished(s.Granaries) < 2 || FinishedLandmarks(s) < 5
                    => "Needs 4 workshops, 2 granaries and 5 landmarks, all finished",
                "Delightful Discovery" => "Opens with the Mountain Hollow",
                "A Subterranean Investigation" => "Opens with the Mother Lode",
                "An Idyllic Island" when s.Cabin < 5 || s.Workshops.Concat(s.Granaries).Any(b => b.Level < 5) => "Needs every building at level V",
                _ => null,
            };
            Add(goals, s, new Goal("Vision: " + v.Name, GoalKind.Vision, v.Rank, v.Exp, 0, Nothing), s.VisionRow > v.LastRow,
                "Talk to the Felicitous Furball", blocked);
        }
    }

    public static bool IsVisionDone(IslandSnapshot s, string vision) => s.VisionRow > Visions.First(v => v.Name == vision).LastRow;

    /// <summary>What a vision that is not finished asks for, as far as an island quest waits for it.</summary>
    public static IEnumerable<Requirement> VisionNeeds(IslandSnapshot s, string vision)
    {
        switch (vision)
        {
            case "The Perfect Paradise":
                return Built(3, 4);
            case "The Land of Luxury":
                return Built(4, 5);
            case "An Idyllic Island":
                var best = s.Workshops.Concat(s.Granaries).Count(b => b.Level == 5 && !b.Constructing);
                return [Count("Cozy cabin at level", s.Cabin, 5), Count("Workshops and granaries at level V:", best, 6)];
            default:
                return [];
        }

        IEnumerable<Requirement> Built(int workshops, int landmarks) =>
            [Count("Workshops finished:", Finished(s.Workshops), workshops), Count("Granaries finished:", Finished(s.Granaries), 2), Count("Landmarks finished:", FinishedLandmarks(s), landmarks)];

        static Requirement Count(string text, int have, int need) => new($"{text} {Math.Min(have, need)} of {need}", have >= need);
    }

    private static int Finished(List<BuildingState> buildings) => buildings.Count(b => b.Level > 1 || (b.Level == 1 && !b.Constructing));

    private static int FinishedLandmarks(IslandSnapshot s) => s.Landmarks.Count(l => l.Id != 0 && !l.Constructing);

    private static void AddQuests(List<Goal> goals, IslandSnapshot s)
    {
        for (var i = 0; i < Quests.All.Length; i++)
        {
            var q = Quests.All[i];
            var vision = Visions.FirstOrDefault(v => v.Name == q.Vision);
            var blocked = i > 0 && !s.QuestsDone.Contains(Quests.All[i - 1].Id) ? $"Finish \"{Quests.All[i - 1].Name}\" first"
                : vision.Name != null && s.VisionRow <= vision.LastRow ? $"Finish the vision \"{vision.Name}\" first"
                : q.Name == "Where Worries Melt Away" && !s.QuestsDone.Contains(Quests.GrowingLight) ? "Needs the main story quest \"Growing Light\""
                : null;
            Add(goals, s, new Goal($"Quest: {q.Name}", GoalKind.Quest, q.Rank, 0, 0, Nothing), s.QuestsDone.Contains(q.Id),
                (s.QuestsAccepted.Contains(q.Id) ? "In your journal" : i == 0 ? "Clueless Crier, Old Sharlayan" : "Curious Courier at the hideaway") + $". Reward: {q.Reward}", blocked);
        }
    }

    private static void AddBuilt(List<Goal> goals, IslandSnapshot s, Goal goal, BuildingState state, int level, string where, string? blocked)
    {
        // Seen in game: while under construction, the level read is already the one being built.
        if (state.Constructing && state.Level == level)
        {
            goal.Status = state.HoursLeft == 0 ? GoalStatus.Confirm : GoalStatus.InProgress;
            goal.Note = state.HoursLeft == 0 ? "Finished. Confirm it: " + where : $"About {state.HoursLeft} h left";
            goals.Add(goal);
            return;
        }

        if (blocked == null && (state.Level < level - 1 || (state.Level == level - 1 && state.Constructing)))
            blocked = $"After level {Roman[level - 1]}";
        Add(goals, s, goal, state.Level >= level, where, blocked);
    }

    private static void Add(List<Goal> goals, IslandSnapshot s, Goal goal, bool done, string note, string? blocked = null)
    {
        goal.Status = done ? GoalStatus.Done : s.Rank < goal.Rank ? GoalStatus.RankTooLow : blocked != null ? GoalStatus.Blocked : GoalStatus.Ready;
        goal.Note = done ? string.Empty : goal.Status == GoalStatus.Blocked ? blocked! : note;
        goals.Add(goal);
    }

    /// <summary>Marks a goal ready only if its materials are still there after paying for the ready goals before it.</summary>
    private void ReserveStock(List<Goal> goals, IslandSnapshot s)
    {
        var stock = new Dictionary<uint, int>(s.Stock);
        var cowries = s.SeafarerCowries;
        foreach (var goal in goals.Where(g => g.Status == GoalStatus.Ready))
        {
            var missing = goal.Materials.Select(m => (m.Key, Short: m.Value - stock.GetValueOrDefault(data.Item(m.Key).Id))).Where(m => m.Short > 0)
                .Select(m => $"{m.Short} {Short(m.Key)}").ToList();
            if (cowries < goal.Cowries)
                missing.Add($"{goal.Cowries - cowries} seafarer's cowries");
            if (missing.Count > 0)
            {
                goal.Status = GoalStatus.NeedMaterials;
                goal.Note = "Missing " + string.Join(", ", missing);
                continue;
            }

            cowries -= goal.Cowries;
            foreach (var (name, count) in goal.Materials)
                stock[data.Item(name).Id] = stock.GetValueOrDefault(data.Item(name).Id) - count;
        }
    }

    public static string Short(string item) => item.Replace("Raw Island ", string.Empty).Replace("Island ", string.Empty);

    private List<MaterialNeed> SumMaterials(List<Goal> goals, IslandSnapshot s) => goals
        .Where(g => g.Status is not (GoalStatus.Done or GoalStatus.InProgress or GoalStatus.Confirm))
        .SelectMany(g => g.Materials.Select(m => (Item: m.Key, Count: m.Value, g.Rank)))
        .GroupBy(m => m.Item)
        .Select(g =>
        {
            var item = data.Item(g.Key);
            return new MaterialNeed(item, g.Sum(m => m.Count), s.Stock.GetValueOrDefault(item.Id), g.Min(m => m.Rank), this.SourceOf(item, s));
        })
        .OrderBy(m => m.FirstRank).ThenBy(m => m.Item.Row).ToList();

    private string SourceOf(ItemInfo item, IslandSnapshot s)
    {
        if (item.Nodes.Count == 0)
            return "Granary: " + (data.Expeditions.FirstOrDefault(e => e.Rare == item.Name)?.Name ?? "?");

        var tool = data.Tools.FirstOrDefault(t => t.Name == item.Tool);
        var text = string.Join(", ", item.Nodes);
        if (item.Cave && !(item.Rank < 15 ? this.HollowOpen(s) : this.MotherLodeOpen(s)))
            return text + (item.Rank < 15 ? " (Mountain Hollow, not open yet)" : " (Mother Lode, not open yet)");
        return tool != null && !s.KeyItems.Contains(tool.Key) ? $"{text} (craft {tool.Name} first)" : text;
    }

    private List<RankForecast> Forecast(List<Goal> goals, IslandSnapshot s, int careExp)
    {
        var result = new List<RankForecast>();
        var bonus = 0; // EXP left over from the rank before
        for (var rank = s.Rank; rank < MaxRank; rank++)
        {
            var left = Math.Max(0, data.RankExp[rank - 1] - (rank == s.Rank ? s.Exp : 0));
            var goalExp = goals.Where(g => g.Status != GoalStatus.Done && (rank == s.Rank ? g.Rank <= rank : g.Rank == rank)).Sum(g => g.Exp);
            var workshops = Math.Max(s.Workshops.Count(w => w.Level > 0), rank > 15 ? 4 : rank >= 5 ? 3 : 2);
            var perDay = (workshops * 24 * 70 * 5 / 7.0) + careExp;
            var gap = left - goalExp - bonus;
            bonus = Math.Max(0, -gap);
            result.Add(new(rank, left, goalExp, Math.Max(0, gap) / perDay));
        }

        return result;
    }

    private List<string> Advise(List<MaterialNeed> materials, IslandSnapshot s)
    {
        var advice = new List<string>();
        var rare = materials.Where(m => m.Item.Nodes.Count == 0 && m.Missing > 0).ToList();
        var perDay = s.Granaries.Sum(g => g.Level == 0 ? 0 : g.Level + 1);
        if (rare.Count > 0 && perDay > 0)
        {
            var list = string.Join(", ", rare.Select(r => $"{r.Missing} {Short(r.Item.Name)} ({data.Expeditions.First(e => e.Rare == r.Item.Name).Name})"));
            advice.Add($"Granaries: still needed up to rank 20: {list}. Both granaries together bring {perDay} rare materials a day.");
        }

        if (!s.GranariesKnown && s.Granaries.Any(g => g.Level > 0))
            advice.Add("Open the granary window once, so the plugin can see where your granaries are.");
        for (var i = 0; s.GranariesKnown && i < s.GranaryRuns.Count && i < s.Granaries.Count; i++)
        {
            if (s.Granaries[i].Level > 0 && s.GranaryRuns[i].DaysLeft == 0)
                advice.Add($"Granary {i + 1} has no expedition running.");
        }

        var emptyPlots = s.Crops.Count(c => c.Type == 0);
        if (emptyPlots > 0)
            advice.Add($"{emptyPlots} cropland plots are empty.");

        var caredCrops = s.Crops.Count(c => c.Cared);
        var caredAnimals = s.Animals.Count(a => a.Cared);
        if (s.Rank < MaxRank && caredCrops + caredAnimals > 0)
            advice.Add($"{caredCrops} crops and {caredAnimals} animals are in paid care, which gives no EXP. Tending them by hand would add up to {(caredCrops * 60) + (caredAnimals * 50):N0} EXP a day.");

        var starving = s.Animals.Count(a => a.Food == 0 && !a.Cared);
        if (starving > 0)
            advice.Add($"{starving} animals are starving. Feed them, or they give no bonus leaving.");
        return advice;
    }
}
