using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

public enum JobKind { Everything, Animals, Crops, Buildings, Granaries, Gather, Agenda, FarmExp, FarmItems, FixCrops, Quest, Catch }

/// <summary>All the dashboard knows about the plugin. It uses no game or plugin services, so tools/Preview can draw it without the game.</summary>
public interface IDashboardHost
{
    /// <summary>The time to draw for. tools/Preview holds it still, so its pictures do not depend on when they are made.</summary>
    System.DateTime UtcNow { get; }

    IslandSnapshot? Snapshot { get; }

    Plan? Plan { get; }

    AgendaPlan? Agenda { get; }

    /// <summary>Null until it is worked out, and without a pasture.</summary>
    PasturePlan? Pasture { get; }

    /// <summary>When the animals were compared last, in UTC.</summary>
    System.DateTime? PastureAt { get; }

    bool Analyzing { get; }

    /// <summary>How far the comparison of the animals is, or null if none is running.</summary>
    AnalysisProgress? Analysis { get; }

    /// <summary>Reads the island again and compares all animals.</summary>
    void AnalyzeAnimals();

    /// <summary>False if the calculated weather turned out to be wrong.</summary>
    bool ForecastWorks { get; }

    IslandData Data { get; }

    WorkshopData Workshops { get; }

    /// <summary>The player is on their island, so jobs can run.</summary>
    bool Live { get; }

    bool Calculating { get; }

    /// <summary>The plugin that finds the way is installed and on.</summary>
    bool CanWalk { get; }

    string? RunningJob { get; }

    string Status { get; }

    string? LastError { get; }

    IReadOnlyList<string> Log { get; }

    /// <summary>What the jobs did, the newest first. The first one can still be running.</summary>
    IReadOnlyList<JobReport> Reports { get; }

    /// <summary>The last job is over, and the player has not looked at its report yet.</summary>
    bool NewReport { get; }

    int GranaryDays { get; }

    /// <summary>Plants that no craft needs are dug up if a craft lacks its crops otherwise.</summary>
    bool ReplacesCrops { get; }

    /// <summary>Whether the player is asked first.</summary>
    bool AsksBefore(SpendKind kind);

    bool ShowDoneGoals { get; set; }

    FarmSettings Farm { get; }

    /// <summary>Call after changing Farm.</summary>
    void SaveFarm();

    void Start(JobKind job);

    void Stop();

    /// <summary>The player has seen how the last job ended.</summary>
    void Dismiss();

    void Recalculate();

    void OpenSettings();

    /// <summary>Opens the island's map with a flag.</summary>
    void ShowOnMap(float x, float y, string name);

    ImTextureID? ItemIcon(uint item);
}
