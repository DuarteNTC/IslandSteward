using System;
using System.Collections.Generic;

namespace IslandSteward.Planning;

/// <summary>Knows when gathered spots are back: each one returns after ten others were gathered. Spots that were only empty do not count.</summary>
public sealed class SpotMemory
{
    private const int OthersNeeded = 10;

    /// <summary>What the player gathers by hand is not seen, so old knowledge is dropped. Then a look at the spot tells.</summary>
    private const long KeptMs = 1800000;

    private readonly Dictionary<uint, (int At, long Time)> used = [];
    private int gathered;

    public void Gathered(uint spot, long now) => this.used[spot] = (++this.gathered, now);

    /// <summary>Someone looked and found nothing. When it was gathered may be known already, otherwise it was just now at the latest.</summary>
    public void Empty(uint spot, long now)
    {
        if (this.Wait(spot, now) == 0)
            this.used[spot] = (this.gathered, now);
    }

    /// <summary>The spot was seen, and it is there.</summary>
    public void Back(uint spot) => this.used.Remove(spot);

    /// <summary>How many others are still to be gathered before this one is back. 0 if it should be there.</summary>
    public int Wait(uint spot, long now) =>
        this.used.TryGetValue(spot, out var use) && now - use.Time < KeptMs ? Math.Max(0, OthersNeeded - (this.gathered - use.At)) : 0;
}
