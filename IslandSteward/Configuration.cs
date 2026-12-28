using System;
using Dalamud.Configuration;
using IslandSteward.Planning;

namespace IslandSteward;

// The namespace and class name are written into the saved file, so renaming either one loses users' settings.
[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Open the window when arriving at the island.</summary>
    public bool OpenOnArrival { get; set; } = true;

    public bool ShowDoneGoals { get; set; }

    /// <summary>Row in the Mount sheet. 1 is the company chocobo: small, and nearly everyone has it. 0 is mount roulette.</summary>
    public uint Mount { get; set; } = 1;

    public bool Fly { get; set; } = true;

    /// <summary>Skip the scene that plays when a building is finished.</summary>
    public bool SkipScenes { get; set; } = true;

    /// <summary>How many days the granaries are sent out for.</summary>
    public int GranaryDays { get; set; } = 7;

    /// <summary>Let the plugin pick next week's rest days when it fills the agenda.</summary>
    public bool ChooseRestDays { get; set; } = true;

    /// <summary>Also schedule crafts whose materials are still growing or on their way. They are only used when the craft starts.</summary>
    public bool ScheduleAhead { get; set; } = true;

    /// <summary>Ask before cowries are spent on granary expeditions.</summary>
    public bool AskBeforeGranaries { get; set; } = true;

    /// <summary>Ask before cowries are spent on seeds.</summary>
    public bool AskBeforeSeeds { get; set; } = true;

    /// <summary>When tending the crops, dig up plants that nothing needs if a scheduled craft would lack its crops otherwise.</summary>
    public bool FixCrops { get; set; } = true;

    /// <summary>Ask before plants are dug up.</summary>
    public bool AskBeforePlants { get; set; } = true;

    /// <summary>How often to try one animal before leaving it alone.</summary>
    public int CatchTries { get; set; } = 15;

    /// <summary>Make a Flawless restraint for an animal that keeps breaking free. Costs 25 each of five materials, so it is off at first.</summary>
    public bool MakeFlawless { get; set; }

    public FarmSettings Farm { get; set; } = new();

    /// <summary>State of the island for which vnavmesh's map was made, see WalkMap.KeyOf.</summary>
    public string MapMadeFor { get; set; } = string.Empty;

    // Measured while moving, in yalms per second and seconds. Used to decide when Isle Return is quicker.
    public float MountSpeed { get; set; } = 9;

    public float FootSpeed { get; set; } = 6;

    public float ReturnSeconds { get; set; } = 6;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
