using System;
using System.Collections.Generic;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;

/// <summary>What the raccoon says: what happens next, and what "Do everything" would do.</summary>
internal static class NextStepsChecks
{
    public static void Run(Action<string, object?, object?> check, IslandData data, WorkshopData workshops)
    {
        // Counted in hours and asked every hour, the rule for feeding must give the same answer.
        var wrong = (from food in Enumerable.Range(0, 37) from mood in Enumerable.Range(0, 4) from best in Enumerable.Range(1, 3)
            let hours = FeedingRules.HoursToFeed(food, mood, false, best)!.Value
            where !FeedingRules.ShouldFeed(food - hours, mood, false, best) || (hours > 0 && FeedingRules.ShouldFeed(food - hours + 1, mood, false, best))
            select $"{food}/{mood}/{best}").ToList();
        check("the hours to the next meal agree with the feeding rule: " + string.Join(", ", wrong.Take(5)), wrong.Count, 0);
        check("an animal in paid care never waits for food", FeedingRules.HoursToFeed(0, 0, true), null);

        // Local times, because the texts are in local time.
        static DateTime Utc(int day, int hour, int minute) => new DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Local).ToUniversalTime();
        var noon = Utc(15, 12, 0); // a Tuesday
        static NextStep At(DateTime at, bool exact) => new(NextKind.Crops, at, exact, string.Empty, string.Empty, true, string.Empty);
        check("today", (NextSteps.When(At(Utc(15, 19, 15), true), noon), NextSteps.WhenLong(At(Utc(15, 19, 15), true), noon)), ("Today 19:15", "19:15 today"));
        check("today, to the hour", (NextSteps.When(At(Utc(15, 17, 50), false), noon), NextSteps.WhenLong(At(Utc(15, 17, 50), false), noon)), ("Today, about 18:00", "about 18:00 today"));
        check("tomorrow", (NextSteps.When(At(Utc(16, 5, 0), true), noon), NextSteps.WhenLong(At(Utc(16, 5, 0), true), noon)), ("Wed 05:00", "05:00 tomorrow"));
        check("rounded into the next day", NextSteps.WhenLong(At(Utc(15, 23, 40), false), noon), "about 00:00 tomorrow");
        check("this week", (NextSteps.When(At(Utc(18, 9, 0), true), noon), NextSteps.WhenLong(At(Utc(18, 9, 0), true), noon)), ("Fri 09:00", "Friday, 09:00"));
        check("the same weekday a week later has its date", NextSteps.When(At(Utc(22, 9, 0), true), noon), "22 Dec 09:00");

        // A calm island: everything grows, everyone has eaten, both granaries are out.
        var now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        var calm = new IslandSnapshot
        {
            Rank = 16, SeafarerCowries = 20000, Granaries = [new(4, 0, false), new(4, 0, false)], GranariesKnown = true, GranaryRuns = [new(1, 4, 0), new(2, 6, 0)],
            Crops = [.. Enumerable.Repeat(new CropState(1, 2, 3, 0, false, false), 3)], Sown = [new(1, 2, now.AddHours(-20)), new(1, 2, now.AddHours(-19.5)), new(1, 2, now.AddHours(-10))],
            Animals = [new(9, 20, 2, false, false, false), new(1, 15, 2, false, false, false)], Stock = data.Items.ToDictionary(i => i.Id, i => PastureRules.Feeds.Skip(1).Any(f => f.Id == i.Id) ? 0 : 50), // better food would be given at once
        };
        var plan = new Planner(data).Build(calm);
        var steps = NextSteps.Coming(calm, [], null, data, workshops, now);
        check("nothing to do comes first", (steps[0].Kind, steps[0].Title), (NextKind.Now, "All fed, all watered"));
        check("then everything in order of time", steps.Skip(1).Select(x => x.At).SequenceEqual(steps.Skip(1).Select(x => x.At).Order()), true);
        check("the first meal is when the first animal wants it", (steps[1].Kind, steps[1].At, steps[1].Detail), (NextKind.Animals, now.AddHours(3), "1 of 2 animals"));
        var harvests = steps.Where(x => x.Kind == NextKind.Crops).ToList();
        check("plots ripe within an hour are one harvest, at the time of the last", string.Join(" / ", harvests.Select(h => $"{h.Title}, {h.Detail.Split(':')[0]}, {(h.At - now).TotalHours:0.0} h")), "First crops ripe, 2 plots, 28.5 h / More crops ripe, 1 plot, 38.0 h");
        check("a granary comes back at a daily reset", steps.Single(x => x.Kind == NextKind.Granary) is var back && back.At == new DateTime(2026, 12, 19, 8, 0, 0, DateTimeKind.Utc) ? back.Title : $"{back.At}", "A granary is back");
        check("things to do now are named", NextSteps.Coming(calm, ["feeding", "crops"], null, data, workshops, now)[0] is var open ? $"{open.Title}: {open.Detail}" : null, "2 things to do: Feeding and crops.");
        check("an island without anything has only now", NextSteps.Coming(new IslandSnapshot(), [], null, data, workshops, now).Count, 1);

        // The list of "What would it do?" and the cards must never disagree.
        var quiet = NextSteps.Everything(calm, plan, null, data, 7, false, _ => true, now);
        check("a calm island needs no food, water or harvest", string.Join(",", quiet.Where(d => d.Name is "Collect leavings" or "Feed animals" or "Tend crops" && d.Does).Select(d => d.Name)), string.Empty);
        var dice = new Random(11);
        var disagree = new List<string>();
        for (var n = 0; n < 3000; n++)
        {
            var island = calm with
            {
                Crops = [.. Enumerable.Range(0, 20).Select(_ => dice.Next(4) == 0 ? new CropState(0, 0, 0, 0, false, false) : new CropState(dice.Next(1, 10), dice.Next(1, 5), dice.Next(0, 4), 0, false, false))],
                Animals = [.. Enumerable.Range(0, dice.Next(0, 21)).Select(_ => new AnimalState(dice.Next(1, 10), dice.Next(0, 37), dice.Next(0, 4), dice.Next(5) == 0, false, false))],
            };
            island = island with { Sown = CropClock.Carry([], island.Crops, now) };
            var cards = Chores.Today(island, plan, null, 7, now);
            var does = NextSteps.Everything(island, plan, null, data, 7, false, _ => true, now).ToDictionary(d => d.Name, d => d.Does);
            if (does["Tend crops"] != cards.First(c => c.Kind == ChoreKind.Crops).Tasks > 0)
                disagree.Add($"{n}: crops");
            if ((does["Feed animals"] || does["Collect leavings"]) != cards.First(c => c.Kind == ChoreKind.Animals).Tasks > 0)
                disagree.Add($"{n}: animals");
        }

        check("the list agrees with the cards on 3000 random islands: " + string.Join(", ", disagree.Take(5)), disagree.Count, 0);
    }
}
