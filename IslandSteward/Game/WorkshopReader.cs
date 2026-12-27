using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using FFXIVClientStructs.FFXIV.Client.Game.MJI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using IslandSteward.Data;
using IslandSteward.Planning;

namespace IslandSteward.Game;

/// <summary>Reads the workshop week. The game only loads most of it when the agenda window opens, so older values are kept.</summary>
public static unsafe class WorkshopReader
{
    public const string Window = "MJICraftSchedule";

    public static AgendaWatch Watch { get; } = new();

    public static WorkshopWeek Read(WorkshopWeek before)
    {
        var season = WorkshopData.SeasonNumber(DateTime.UtcNow);
        var today = (int)(DateTime.UtcNow - WorkshopData.SeasonStart(season)).TotalDays;
        var week = before.Season == season ? before : before.Season == season - 1
            ? new WorkshopWeek { Season = season, Agenda = before.Agenda.Where(a => a.Season == season).ToList(), RestDays = before.RestDays.Where(d => d >= 7).Select(d => d - 7).ToList() }
            : new WorkshopWeek { Season = season };

        var manager = MJIManager.Instance();
        if (!manager->DemandDirty && manager->CurrentPopularity != 0)
        {
            week = week with
            {
                Popularity = manager->CurrentPopularity, NextPopularity = manager->NextPopularity, SupplyDay = today,
                Supply = Enumerable.Range(0, 82).Select(i => (int)MJIManager.Instance()->GetSupplyForCraftwork((uint)i)).ToList(),
            };
        }

        var agent = AgentMJICraftSchedule.Instance();
        if (!IsAgendaLoaded(agent))
            return week;

        var data = agent->Data;
        var agenda = week.Agenda;
        if (HasDayArrived(data))
        {
            var day = AgendaDayShown(data, season);
            agenda = agenda.Where(a => a.Season != day.Season || a.Day != day.Day).Append(day)
                .Where(a => a.Season >= season).OrderBy(a => a.Season).ThenBy(a => a.Day).ToList();
        }

        // The window can still hold crafts for a rest day, but nothing is made on it.
        agenda = agenda.Where(a => (data->RestCycles >> (((a.Season - season) * 7) + a.Day) & 1) == 0).ToList();
        return week with
        {
            RestDays = Enumerable.Range(0, 14).Where(d => (data->RestCycles >> d & 1) != 0).ToList(),
            Groove = (int)data->Groove,
            Agenda = agenda,
        };
    }

    public static bool IsAgendaLoaded(AgentMJICraftSchedule* agent) =>
        agent != null && agent->Data != null && agent->Data->UpdateState == 2 && agent->Data->CycleDisplayed < 14;

    /// <summary>True if the crafts belong to the day that is shown, and not to the one before.</summary>
    public static bool HasDayArrived(AgentMJICraftSchedule.ScheduleData* data) =>
        Watch.HasArrived(data->CycleDisplayed, GameActions.WindowNumber(Window, 0), Environment.TickCount64);

    public static void OnDrawn(AddonEvent type, AddonArgs args) => Watch.Drawn(Environment.TickCount64);

    private static AgendaDay AgendaDayShown(AgentMJICraftSchedule.ScheduleData* data, int season)
    {
        var workshops = new List<List<AgendaSlot>>();
        foreach (ref readonly var workshop in data->WorkshopSchedules)
        {
            var slots = new List<AgendaSlot>();
            for (var i = 0; i < Math.Min((int)workshop.NumScheduleEntries, 6); i++)
                slots.Add(new((int)workshop.EntryData[i].CraftObjectId, workshop.EntryData[i].StartingSlot));
            workshops.Add([.. slots.OrderBy(s => s.Hour)]);
        }

        return new(season + (data->CycleDisplayed / 7), data->CycleDisplayed % 7, workshops);
    }
}
