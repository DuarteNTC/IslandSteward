using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

public enum JobKind { Everything, Animals, Crops, Buildings, Granaries, Gather, Agenda, FarmExp, FarmItems }

/// <summary>All the dashboard knows about the plugin. It uses no game or plugin services, so tools/Preview can draw it without the game.</summary>
public interface IDashboardHost
{
    IslandSnapshot? Snapshot { get; }

    Plan? Plan { get; }

    AgendaPlan? Agenda { get; }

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

    int GranaryDays { get; }

    bool ShowDoneGoals { get; set; }

    FarmSettings Farm { get; }

    /// <summary>Call after changing Farm.</summary>
    void SaveFarm();

    void Start(JobKind job);

    void Stop();

    void DismissError();

    void Recalculate();

    void OpenSettings();

    ImTextureID? ItemIcon(uint item);

    /// <summary>The small version of the plugin icon.</summary>
    ImTextureID? Logo { get; }
}
