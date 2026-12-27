using System.Collections.Generic;
using System.Linq;

namespace IslandSteward.Data;

/// <summary>An animal that can be caught. The place is the middle of its area, in map coordinates.</summary>
/// <param name="Leaving">What it drops every day.</param>
/// <param name="Bonus">What it sometimes drops as well, more often in a better mood.</param>
/// <param name="Time">Hours of the day in the game, null for always.</param>
/// <param name="Weather">Null for any.</param>
public sealed record WildAnimal(int Row, string Name, string Size, string Leaving, string Bonus, float MapX, float MapY, string? Time, string? Weather, bool Cave)
{
    private static List<WildAnimal>? all;

    public static List<WildAnimal> All => all ??= Resources.Read<List<WildAnimal>>("animals.json");

    public bool Always => this.Time == null && this.Weather == null;

    public string Restraint => this.Size switch { "S" => "Makeshift Net", "M" => "Makeshift Restraint", _ => "Makeshift Soporific" };

    public int Rank => this.Size switch { "S" => 2, "M" => 6, _ => 8 };

    public string When => this.Always ? "always there" : string.Join(", ", new[] { this.Time, this.Weather }.Where(x => x != null));

    /// <summary>Who drops this item, the easiest to catch first.</summary>
    public static List<WildAnimal> Dropping(string item, int rank, bool caveOpen) =>
        [.. All.Where(a => a.Leaving == item && a.Rank <= rank && (caveOpen || !a.Cave)).OrderBy(a => (a.Time != null ? 1 : 0) + (a.Weather != null ? 1 : 0)).ThenBy(a => a.Rank).ThenBy(a => a.Row)];
}
