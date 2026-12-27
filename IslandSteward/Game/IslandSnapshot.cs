using System;
using System.Collections.Generic;
using IslandSteward.Planning;

namespace IslandSteward.Game;

/// <param name="Level">0 = not built, 1 = level I.</param>
/// <param name="Constructing">True with 0 hours left means finished, but not yet confirmed at its logboard.</param>
public sealed record BuildingState(int Level, int HoursLeft, bool Constructing)
{
    /// <summary>Row in MJIBuildingPlace, which tells where its logboard is. 0 if not known.</summary>
    public int Place { get; init; }
}

/// <param name="Id">Row in MJILandmark, 0 = empty plot.</param>
public sealed record LandmarkState(int Id, int HoursLeft, bool Constructing);

public sealed record CropState(int Type, int Growth, int Water, int Yield, bool Cared, bool CareHalted);

public sealed record AnimalState(int Type, int Food, int Mood, bool LeavingsReady, bool Cared, bool CareHalted);

public sealed record GranaryRun(int Expedition, int DaysLeft, int RareWaiting)
{
    /// <summary>RareWaiting if something came in since the granary window was last open.</summary>
    public const int Unknown = -1;
}

/// <param name="Season">Season number, see WorkshopData.</param>
/// <param name="Day">0 to 6.</param>
/// <param name="Workshops">What each workshop makes, in the order of the game's agenda.</param>
public sealed record AgendaDay(int Season, int Day, List<List<AgendaSlot>> Workshops);

/// <summary>Workshop state that the game only fills in once the agenda has been opened.</summary>
public sealed record WorkshopWeek
{
    /// <summary>Season in which this was read. Everything below is worthless in another season.</summary>
    public int Season { get; init; }

    /// <summary>Days 0 to 13, this week and next. Empty if not known.</summary>
    public List<int> RestDays { get; init; } = [];
    public int Groove { get; init; }

    /// <summary>Rows in MJICraftworksPopularity, 0 if not known.</summary>
    public int Popularity { get; init; }
    public int NextPopularity { get; init; }

    /// <summary>Day on which <see cref="Supply"/> was read.</summary>
    public int SupplyDay { get; init; }

    /// <summary>[craft row] 0 nonexistent to 4 overflowing. Empty if not known.</summary>
    public List<int> Supply { get; init; } = [];

    /// <summary>Days that have been looked at in the agenda window.</summary>
    public List<AgendaDay> Agenda { get; init; } = [];
}

/// <summary>Everything the plugin knows about the island at one moment. Holds no game pointers, so it can be saved and tested.</summary>
public sealed record IslandSnapshot
{
    public DateTime TakenAt { get; init; }
    public int Rank { get; init; }
    public int Exp { get; init; }
    public int VisionRow { get; init; }
    public int VillageLevel { get; init; }
    public int Cabin { get; init; }
    public BuildingState Cropland { get; init; } = new(0, 0, false);
    public BuildingState Pasture { get; init; } = new(0, 0, false);
    public bool CropCareUnlocked { get; init; }
    public bool AnimalCareUnlocked { get; init; }
    public List<BuildingState> Workshops { get; init; } = [];
    public List<BuildingState> Granaries { get; init; } = [];
    public List<LandmarkState> Landmarks { get; init; } = [];
    /// <summary>The game only loads the expeditions when the granary window opens. Until then the runs look empty.</summary>
    public bool GranariesKnown { get; init; }
    public List<GranaryRun> GranaryRuns { get; init; } = [];
    public List<CropState> Crops { get; init; } = [];
    public List<AnimalState> Animals { get; init; } = [];

    /// <summary>For each plot of <see cref="Crops"/> when it was sown, as far as the plugin saw it.</summary>
    public List<SownPlot> Sown { get; init; } = [];
    public HashSet<int> KeyItems { get; init; } = [];
    public HashSet<uint> QuestsDone { get; init; } = [];
    public HashSet<uint> QuestsAccepted { get; init; } = [];

    /// <summary>The game's step number for each quest in the journal.</summary>
    public Dictionary<uint, int> QuestSteps { get; init; } = [];

    /// <summary>Pouch rows of materials that have never been obtained.</summary>
    public HashSet<int> LockedItems { get; init; } = [];
    public Dictionary<uint, int> Stock { get; init; } = [];
    public int SeafarerCowries { get; init; }

    /// <summary>Key items whose recipe the crafting log does not offer yet.</summary>
    public HashSet<int> LockedTools { get; init; } = [];

    /// <summary>Whether the game allows flying on the island right now.</summary>
    public bool CanFly { get; init; }

    public WorkshopWeek Week { get; init; } = new();

    /// <summary>The whole IslandState as hex, so wrong field positions can be found from a saved file.</summary>
    public string RawState { get; init; } = string.Empty;
}
