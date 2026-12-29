using System;
using System.Collections.Generic;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;

internal static class PastureChecks
{
    public static void Run(Action<string, object?, object?> check, IslandData data, WorkshopData workshops)
    {
        Rules(check);
        Sky(check);
        Plans(check, data, workshops);
    }

    private static void Rules(Action<string, object?, object?> check)
    {
        check("43 animals, each with two different items", WildAnimal.All.Count(a => a.Bonus.StartsWith("Sanctuary ") && a.Bonus != a.Leaving), 43);
        check("the Coblyn is the one from the recording", WildAnimal.All.First(a => a.Name == "Coblyn").Base, 14914u);
        check("all animals have their own number", WildAnimal.All.Select(a => a.Base).Distinct().Count(), 43);
        var places = PlaceData.Load();
        check("a place that can be reached is near every animal", string.Join(", ", WildAnimal.All.Where(a => !places.Nodes.Any(n => places.NodeTypes.First(t => t.Name == n.Type) is { Dive: false } t && t.Cave == a.Cave
            && Math.Abs(n.X - a.Middle.X) < 75 && Math.Abs(n.Z - a.Middle.Z) < 75)).Select(a => a.Name)), "");
        check("no food lowers a gleeful mood if Premium is there", PastureRules.BestFor(4, _ => 1)?.Name, "Premium Greenfeed");
        check("Sweetfeed is never right for a chipper animal", PastureRules.BestFor(3, id => id == 37612 ? 9 : 0), null);

        string Meals(int sweet, int green, int premium, params (int Food, int Mood, bool Cared)[] animals) => string.Join(", ",
            FeedingRules.Meals(animals, a => a, id => id switch { 37612 => sweet, 37613 => green, _ => premium }).Select(m => $"{m.Animal.Mood} {m.Feed.Name}"));
        check("without other food everyone who can improve gets Sweetfeed", Meals(0, 0, 0, (0, 0, false), (20, 1, false), (20, 2, false)), "1 Sweetfeed, 0 Sweetfeed");
        check("a chipper animal waits when there is only Sweetfeed", Meals(5, 0, 0, (20, 3, false)), "");
        check("but it does not starve", Meals(5, 0, 0, (10, 3, false)), "3 Sweetfeed");
        check("the best food goes to the best mood", Meals(5, 1, 1, (10, 4, false), (10, 3, false), (10, 1, false)), "4 Premium Greenfeed, 3 Greenfeed, 1 Sweetfeed");
        check("better food also lifts a content animal", Meals(5, 0, 2, (20, 2, false), (20, 2, false), (20, 2, false)), "2 Premium Greenfeed, 2 Premium Greenfeed");
        check("nobody in paid care is fed", Meals(5, 5, 5, (0, 0, true)), "");
        check("20 animals eat 27 crops a day as Premium", Math.Round(PastureRules.ProducePerDay(PastureRules.Feeds[2], 20)), 27.0);
    }

    private static void Sky(Action<string, object?, object?> check)
    {
        var now = new DateTime(2026, 12, 27, 13, 0, 0, DateTimeKind.Utc);
        var first = SkyClock.Hour(now) / 8 * 8;
        var days = Enumerable.Range(0, 30000).Select(n => SkyClock.Weather(first + (8 * n))).GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count() / 300.0);
        check("weather comes as often as the game says", string.Join(", ", days.OrderByDescending(d => d.Value).ThenBy(d => d.Key).Select(d => d.Key).Take(2)) + $", {Math.Abs(days["fair skies"] - 45) < 1.5}, {Math.Abs(days["fog"] - 5) < 1}", "fair skies, clear skies, True, True");
        var wrong = new List<string>();
        foreach (var animal in WildAnimal.All.Where(a => !a.Always))
        {
            if (SkyClock.NextChance(animal, now) is not { } c)
            {
                wrong.Add(animal.Name + " never comes");
                continue;
            }

            var hours = Enumerable.Range(0, (int)(SkyClock.Hour(c.End) - SkyClock.Hour(c.Start))).Select(n => SkyClock.Hour(c.Start) + n).ToList();
            if (c.End <= now || hours.Count == 0 || (animal.Weather != null && hours.Any(h => SkyClock.Weather(h) != animal.Weather)) || (animal.Time != null && hours.Count > 3))
                wrong.Add(animal.Name);
        }

        check("every animal with conditions has a next chance that fits them", string.Join(", ", wrong), "");
        var night = WildAnimal.All.First(a => a is { Time: "9PM-12AM" });
        var hour = SkyClock.Hour(SkyClock.NextChance(night with { Weather = null }, now)!.Value.Start) % 24;
        check("9PM is hour 21", hour, 21L);
        Catchable(check);
    }

    /// <summary>The button and the job ask the same rule, so it must agree with the clock at any moment.</summary>
    private static void Catchable(Action<string, object?, object?> check)
    {
        // The case from the log of 2026-12-29: the button was there, but the Island Billy only comes at 3AM.
        var billy = WildAnimal.All.First(a => a.Name == "Island Billy");
        var clicked = new DateTime(2026, 12, 29, 12, 28, 18, DateTimeKind.Utc);
        var chance = Catching.NextChance(billy, clicked);
        check("the Island Billy was not there when Catch was clicked", Catching.IsThere(billy, chance, true, clicked), false);
        check("it comes from 13:08:45 to 13:17:30 UTC", (chance!.Value.Start, chance.Value.End), (clicked.Date.Add(new(13, 8, 45)), clicked.Date.Add(new(13, 17, 30))));
        var why = Catching.WhyNot(billy, chance, true, clicked);
        check("and the reason says when", why.StartsWith("Island Billy cannot be caught right now. It comes to") && why.EndsWith($" at {Local(13, 8)}, in 41 minutes, and stays until {Local(13, 17)}."), true);
        string Local(int h, int m) => clicked.Date.Add(new(h, m, 0)).ToLocalTime().ToString("HH:mm");

        var wrong = new List<string>();
        foreach (var animal in WildAnimal.All.Where(a => a.Time != null || a.Weather == "fair skies"))
        {
            for (var now = clicked; now < clicked.AddDays(2); now = now.AddSeconds(97))
            {
                bool Out(DateTime at) => (animal.Time == null || InTime(animal.Time, SkyClock.Hour(at) % 24)) && (animal.Weather == null || SkyClock.Weather(SkyClock.Hour(at)) == animal.Weather);
                var next = Catching.NextChance(animal, now);
                if (Catching.IsThere(animal, next, true, now) != (Out(now) && Out(now.AddMinutes(1)) && Out(now.AddMinutes(2))) || (next is { } n && !Catching.StillFits(n, now)))
                    wrong.Add($"{animal.Name} at {now:HH:mm:ss}");
            }
        }

        check("an animal counts as there exactly when it stays for two more minutes", string.Join(", ", wrong.Take(5)), "");
        check("one that is always there needs no forecast", Catching.IsThere(WildAnimal.All.First(a => a.Always), null, false, clicked), true);
        check("without a forecast the others are never offered", Catching.IsThere(billy, (clicked.AddMinutes(-1), clicked.AddMinutes(8)), false, clicked), false);
        check("and it says that it cannot tell", Catching.WhyNot(billy, chance, false, clicked), "Island Billy cannot be caught right now. It is only there at certain times (3AM-6AM), and the plugin cannot tell when that is next.");
        var noon = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Local);
        string Text(double hours) => Catching.Comes(billy, (noon.AddHours(hours).ToUniversalTime(), noon.AddHours(hours).AddMinutes(9).ToUniversalTime()), true, noon.ToUniversalTime());
        check("within a minute", Text(0.01), "It comes today at 12:00, in 1 minute, and stays until 12:09.");
        check("within two hours", Text(1.5), "It comes today at 13:30, in 90 minutes, and stays until 13:39.");
        check("tomorrow", Text(20), "It comes tomorrow at 08:00, in about 20 hours, and stays until 08:09.");
        check("some days ahead", Text(68), "It comes on Wed 30 Dec at 08:00 and stays until 08:09.");
    }

    private static bool InTime(string time, long hour)
    {
        // Its own reading of "9PM-12AM", so a mistake in SkyClock does not hide itself.
        var from = time.Split('-')[0];
        var start = int.Parse(from.Replace("AM", "").Replace("PM", "")) % 12 + (from.Contains("PM") ? 12 : 0);
        return hour >= start && hour < start + 3;
    }

    private static void Plans(Action<string, object?, object?> check, IslandData data, WorkshopData workshops)
    {
        var now = new DateTime(2026, 12, 27, 13, 40, 0, DateTimeKind.Utc);
        var planner = new Planner(data);
        var few = new IslandSnapshot
        {
            Rank = 13, VisionRow = 31, VillageLevel = 5, Cabin = 3, Cropland = new(3, 0, false), Pasture = new(3, 0, false),
            Workshops = [new(3, 0, false), new(3, 0, false), new(2, 0, false)], Granaries = [new(3, 0, false), new(2, 0, false)],
            Landmarks = [.. new[] { 1, 2, 3, 4, 0 }.Select(id => new LandmarkState(id, 0, false))], KeyItems = Enumerable.Range(1, 13).ToHashSet(),
            Crops = [.. Enumerable.Range(1, 20).Select(_ => new CropState(1, 1, 3, 0, false, false))],
            Animals = [.. new[] { 9, 9, 9, 15, 1 }.Select(t => new AnimalState(t, 30, 2, false, false, false))],
            GranaryRuns = [new(1, 7, 0), new(2, 7, 0)], GranariesKnown = true, CanFly = true,
            Stock = data.Items.ToDictionary(i => i.Id, i => i.Nodes.Count > 0 ? 400 : 0),
            Week = new WorkshopWeek { Season = WorkshopData.SeasonNumber(now), RestDays = [5, 6, 7, 11] },
        };
        var progress = new List<bool>();
        PasturePlan Of(IslandSnapshot s, Func<AgendaPlan, AgendaPlan>? change = null)
        {
            var goals = planner.Build(s);
            var maker = new AgendaPlanner(data, workshops) { MayChooseRestDays = false };
            var agenda = maker.Build(s, goals, now, 0)!;
            var marks = new List<double>();
            var counted = new AgendaPlanner(data, workshops) { MayChooseRestDays = false, Progress = (done, all) => marks.Add(done / all) };
            var made = counted.BuildPasture(s, goals, change?.Invoke(agenda) ?? agenda, now)!;
            lock (progress)
                progress.Add(marks.Count > 20 && Math.Abs(marks[^1] - 1) < 0.001 && marks.Zip(marks.Skip(1)).All(x => x.Second > x.First));
            return made;
        }

        AgendaPlan Waiting(AgendaPlan a, string item, int count) => a with
        {
            Supply = [new(item, 1, SourceKind.Animal, 5, 5, now.AddDays(5), SupplyState.DoNow, string.Empty, 0, WildAnimal.Dropping(item, 13, false), count)],
        };
        PasturePlan? plan = null, egg = null, full = null, small = null;
        System.Threading.Tasks.Parallel.Invoke(
            () => plan = Of(few),
            () => egg = Of(few, a => Waiting(a, "Sanctuary Egg", 2)),
            () => full = Of(few with { Animals = [.. Enumerable.Repeat(new AnimalState(6, 30, 2, false, false, false), 20)] }),
            () => small = Of(few with { Rank = 5, VisionRow = 10, Pasture = new(2, 0, false), Animals = [] }));
        check("the progress always rises and ends at 100%, also with a full pasture", progress.Count == 4 && progress.All(x => x), true);
        check("a pasture of 20 gets filled", plan!.Used + plan.ToCatch, 20);
        check("nothing has to leave while there is room", plan.Animals.Sum(a => a.Extra), 0);
        check("nothing from the closed cave", plan.Animals.Any(a => a.Animal.Cave), false);
        check("more animals earn more", plan.WeekThen > plan.WeekNow * 1.03, true);
        check("and the best crafts get at least two thirds of every item", plan.Leavings.All(l => 7 * l.Then >= 0.66 * l.PerWeek), true);
        check("20 animals drop 25 a day on Sweetfeed", Math.Round(plan.Feeds[0].PerDay), 25.0);
        check("and 36 on Premium", Math.Round(plan.Feeds[2].PerDay), 36.0);
        check("crafts that wait come first", egg!.Animals.Where(a => a.Animal.Leaving == "Sanctuary Egg").Sum(a => a.Urgent), 2);
        check("with an animal that is always there", egg.Animals.Where(a => a.Urgent > 0).All(a => a.Animal.Always), true);
        check("20 of the same bird are too many", full!.Animals.Sum(a => a.Extra) >= 8 && full.WeekThen > full.WeekNow, true);
        check("a swap keeps the number of animals", full.Animals.Sum(a => a.Extra), full.ToCatch);
        check("every animal is rated once", (plan.Ratings.Count, plan.Ratings.Select(r => r.Animal.Row).Distinct().Count()), (43, 43));
        check("the ones to catch lead the list", plan.Ratings.TakeWhile(r => r.Use is AnimalUse.Needed or AnimalUse.Best).Select(r => r.Animal.Row).Order().SequenceEqual(plan.Animals.Where(a => a.Catch > 0).Select(a => a.Animal.Row).Order()), true);
        check("closed ones are the cave and too high ranks", plan.Ratings.Where(r => r.Use == AnimalUse.Closed).All(r => r.Animal.Cave) && small!.Ratings.Where(r => r.Use == AnimalUse.Closed).All(r => r.Animal.Cave || r.Animal.Rank > 5), true);
        check("waiting crafts make an animal needed", egg.Ratings[0] is { Use: AnimalUse.Needed, Animal.Leaving: "Sanctuary Egg" }, true);
        check("an equally good stand-in is named", plan.Ratings.Where(r => r.Use == AnimalUse.Good).All(r => r.Instead != null && r.Score >= 90), true);
        check("a small pasture at rank 5 only gets small animals", (small!.Slots, small.ToCatch, small.Animals.All(a => a.Animal.Size == "S")), (10, 10, true));
        foreach (var a in plan.Animals)
            Console.WriteLine($"       {a.Have} + {a.Catch} {a.Animal.Name}: {a.Animal.Leaving}, {a.Animal.Bonus}, {a.Animal.When}");
        Console.WriteLine("       " + string.Join(", ", plan.Ratings.Select(r => $"{r.Animal.Name} {r.Use} {r.Score}")));
        Console.WriteLine($"       {plan.WeekNow} -> {plan.WeekThen}; " + string.Join(", ", plan.Feeds.Select(f => $"{f.Feed.Name} {f.Week}")));
    }
}
