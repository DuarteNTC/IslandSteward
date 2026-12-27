using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.MJI;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Text.ReadOnly;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace IslandSteward.Game;

/// <summary>Values of MJIManager.CurrentMode. Free to Cull and Feed were seen in game, the last three follow from the MJIHudMode sheet.</summary>
public enum IslandMode : uint { Free, Gather, Sow, Water, Cull, Capture, Feed, Pet, Beckon }

/// <summary>Every call that changes something in the game. Framework thread only. Callers check the result by reading the state again.</summary>
public static unsafe class GameActions
{
    public const uint Jump = 2, Dismount = 23, MountRoulette = 9, IsleSprint = 26, IsleReturn = 27;

    public static bool Busy => Plugin.Condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.Casting, ConditionFlag.OccupiedInQuestEvent,
        ConditionFlag.OccupiedInEvent, ConditionFlag.Occupied, ConditionFlag.Occupied33, ConditionFlag.Mounting71, ConditionFlag.OccupiedInCutSceneEvent);

    /// <summary>Everything the character is doing, to notice that something started.</summary>
    public static ConditionFlag[] Conditions() => [.. Enum.GetValues<ConditionFlag>().Distinct().Where(f => Plugin.Condition[f])];

    /// <summary>The mode menu lists Capture last, so its icons are in another order than the mode numbers.</summary>
    public static uint IconOf(IslandMode mode) => 82041u + (mode switch { IslandMode.Capture => 8u, >= IslandMode.Feed => (uint)mode - 1, _ => (uint)mode });

    public static bool Mounted => Plugin.Condition[ConditionFlag.Mounted];

    public static bool Flying => Plugin.Condition[ConditionFlag.InFlight];

    /// <summary>The game's flag for flying in this zone, set while the zone loads. On the island it can be set before flying is unlocked, see Planning.Flying.</summary>
    public static unsafe bool CanFly => PlayerState.Instance()->CanFly;

    /// <summary>The game's full check for right now: it also needs a mount that is able to fly.</summary>
    public static bool CanTakeOff => Control.CanFly;

    /// <summary>The reason behind CanTakeOff, for the log.</summary>
    public static string FlightStatus => Control.GetFlightAllowedStatus().ToString();

    public static Vector3 Position => Plugin.ObjectTable.LocalPlayer?.Position ?? throw new InvalidOperationException("No character");

    public static int Count(uint item) => InventoryManager.Instance()->GetInventoryItemCount(item);

    public static uint Mode => MJIManager.Instance()->CurrentMode;

    public static uint ModeItem => MJIManager.Instance()->CurrentModeItem;

    public static bool General(uint action)
    {
        var manager = ActionManager.Instance();
        return manager->GetActionStatus(ActionType.GeneralAction, action) == 0 && manager->UseAction(ActionType.GeneralAction, action);
    }

    /// <summary>Prefers one known small mount, because big ones get stuck on trees.</summary>
    public static bool Mount(uint mount) =>
        mount != 0 && PlayerState.Instance()->IsMountUnlocked(mount)
            ? ActionManager.Instance()->UseAction(ActionType.Mount, mount)
            : General(MountRoulette);

    public static bool IsWindowReady(string name)
    {
        var addon = Plugin.GameGui.GetAddonByName(name);
        return addon.IsReady && addon.IsVisible;
    }

    /// <summary>Sends values to a window, the way its own buttons do: int, uint, or null for an empty value.</summary>
    public static bool Callback(string window, bool close, params object?[] numbers)
    {
        if (!IsWindowReady(window))
            return false;
        var values = stackalloc AtkValue[numbers.Length];
        for (var i = 0; i < numbers.Length; i++)
        {
            values[i] = numbers[i] switch
            {
                int number => new AtkValue { Type = AtkValueType.Int, Int = number },
                uint number => new AtkValue { Type = AtkValueType.UInt, UInt = number },
                null => new AtkValue { Type = AtkValueType.Undefined },
                _ => throw new ArgumentException("Unsupported value type"),
            };
        }

        ((AtkUnitBase*)Plugin.GameGui.GetAddonByName(window).Address)->FireCallback((uint)numbers.Length, values, close);
        return true;
    }

    /// <summary>A number the window was filled with, or -1.</summary>
    public static int WindowNumber(string window, int index)
    {
        var values = WindowNumbers(window);
        return index < values.Length ? values[index] : -1;
    }

    /// <summary>True if the window lists all of these materials with these amounts: amount, stock, item id.</summary>
    public static bool WindowAsksFor(string window, IEnumerable<(uint Id, int Count)> materials)
    {
        var values = WindowNumbers(window);
        return materials.All(m => Enumerable.Range(2, Math.Max(0, values.Length - 2)).Any(i => values[i] == m.Id && values[i - 2] == m.Count));
    }

    /// <summary>The lines of an open choice window.</summary>
    public static List<string> MenuLines()
    {
        var lines = new List<string>();
        if (!IsWindowReady("SelectString"))
            return lines;
        var addon = (AtkUnitBase*)Plugin.GameGui.GetAddonByName("SelectString").Address;
        for (var i = 7; i < addon->AtkValuesCount; i++)
        {
            if ((addon->AtkValues[i].Type & AtkValueType.TypeMask) is AtkValueType.String or AtkValueType.ConstString)
                lines.Add(addon->AtkValues[i].String.ToString());
        }

        return lines;
    }

    /// <summary>Entries of the island's icon menu, which is used for the modes and for seeds and feed.</summary>
    public static (uint Icon, uint Item)[] Menu()
    {
        const string window = "ContextIconMenu";
        const int first = 11, size = 8;
        var values = WindowNumbers(window);
        var count = values.Length > 4 ? values[4] : 0;
        return [.. Enumerable.Range(0, Math.Max(0, count)).Where(i => first + (i * size) + 1 < values.Length)
            .Select(i => ((uint)values[first + (i * size)], (uint)values[first + (i * size) + 1]))];
    }

    public static int? FindInMenu(Func<(uint Icon, uint Item), bool> match)
    {
        var index = Array.FindIndex(Menu(), entry => match(entry));
        return index < 0 ? null : index;
    }

    public static bool Interact(IGameObject target)
    {
        var system = TargetSystem.Instance();
        var native = (NativeObject*)target.Address;
        if (native == null || !target.IsTargetable)
            return false;
        system->Target = native;
        return system->InteractWithObject(native, false) != 0;
    }

    public static IGameObject? FindNode(uint layoutId) => Plugin.ObjectTable.FirstOrDefault(o => o.Address != 0 && ((NativeObject*)o.Address)->LayoutId == layoutId);

    public static IGameObject? FindNpc(uint baseId) => Plugin.ObjectTable.Where(o => o.BaseId == baseId && o.IsTargetable).MinBy(o => Vector3.Distance(o.Position, Position));

    /// <summary>Entity ids of pasture animals that have leavings on the ground for the player.</summary>
    public static uint[] AnimalsWithLeavings()
    {
        var pasture = MJIManager.Instance()->PastureHandler;
        if (pasture == null)
            return [];
        var result = new uint[20];
        var count = 0;
        foreach (ref readonly var animal in pasture->MJIAnimals)
        {
            if (animal.AnimalType != 0 && animal.ManualLeavingsAvailable)
                result[count++] = animal.EntityId;
        }

        return result[..count];
    }

    public readonly record struct Plot(int Slot, uint LayoutId, int Seed, int Growth, int Water, bool Cared);

    public static Plot[] Plots()
    {
        var farm = MJIManager.Instance()->FarmState;
        if (farm == null || !farm->LayoutInitialized)
            return [];
        var plots = new Plot[Math.Min((int)MJIManager.Instance()->GetFarmSlotCount(), 20)];
        for (var i = 0; i < plots.Length; i++)
            plots[i] = new(i, farm->LayoutId[i], farm->SeedType[i], farm->GrowthLevel[i], farm->WaterLevel[i], farm->FarmSlotFlags[i].HasFlag(FarmSlotFlags.UnderCare));
        return plots;
    }

    public readonly record struct Animal(uint Entity, int Food, int Mood, bool Cared);

    public static Animal[] Animals()
    {
        var pasture = MJIManager.Instance()->PastureHandler;
        if (pasture == null)
            return [];
        var result = new Animal[20];
        var count = 0;
        foreach (ref readonly var animal in pasture->MJIAnimals)
        {
            if (animal.AnimalType != 0)
                result[count++] = new(animal.EntityId, animal.FoodLevel, animal.Mood, animal.UnderCare);
        }

        return result[..count];
    }

    /// <summary>A text the window was filled with, without its colour codes.</summary>
    public static string WindowText(string window, int index)
    {
        if (!IsWindowReady(window))
            return string.Empty;
        var addon = (AtkUnitBase*)Plugin.GameGui.GetAddonByName(window).Address;
        if (index >= addon->AtkValuesCount || (addon->AtkValues[index].Type & AtkValueType.TypeMask) is not (AtkValueType.String or AtkValueType.ConstString))
            return string.Empty;
        return new ReadOnlySeStringSpan(addon->AtkValues[index].String).ExtractText();
    }

    private static int[] WindowNumbers(string window)
    {
        if (!IsWindowReady(window))
            return [];
        var addon = (AtkUnitBase*)Plugin.GameGui.GetAddonByName(window).Address;
        var result = new int[addon->AtkValuesCount];
        for (var i = 0; i < result.Length; i++)
            result[i] = (addon->AtkValues[i].Type & AtkValueType.TypeMask) is AtkValueType.Int or AtkValueType.UInt ? addon->AtkValues[i].Int : -1;
        return result;
    }

    // Workshop

    public static bool DemandLoaded => !MJIManager.Instance()->DemandDirty;

    public static void RequestDemand()
    {
        if (!DemandLoaded)
            MJIManager.Instance()->RequestDemandFull();
    }

    public static AgentMJICraftSchedule.ScheduleData* Agenda
    {
        get
        {
            var agent = AgentMJICraftSchedule.Instance();
            return WorkshopReader.IsAgendaLoaded(agent) ? agent->Data : null;
        }
    }

    public static bool AgendaShows(int cycle) => Agenda != null && Agenda->CycleDisplayed == cycle;

    public static int AgendaCycle => Agenda != null ? Agenda->CycleDisplayed : -1;

    public static uint RestMask => Agenda != null ? Agenda->RestCycles : 0;

    public static void ShowCycle(int cycle)
    {
        var agent = AgentMJICraftSchedule.Instance();
        if (agent != null && agent->Data != null)
            agent->SetDisplayedCycle(cycle);
    }

    /// <summary>Loads the shown day again and lets the game update the reserved materials.</summary>
    public static void RefreshAgenda()
    {
        var agent = AgentMJICraftSchedule.Instance();
        if (agent == null || agent->Data == null)
            return;
        agent->SetDisplayedCycle(agent->Data->CycleDisplayed);
        agent->Data->Flags1 |= AgentMJICraftSchedule.DataFlags1.MaterialsUpdated;
    }

    public static void Schedule(int craft, int hour, int cycle, int workshop) =>
        MJIManager.Instance()->ScheduleCraft((ushort)craft, (byte)((hour + 17) % 24), (byte)cycle, (byte)workshop);

    public static void SetRestDays(uint mask)
    {
        var agent = AgentMJICraftSchedule.Instance();
        if (agent == null || agent->Data == null)
            return;
        agent->Data->NewRestCycles = mask;
        var result = default(AtkValue);
        var confirm = new AtkValue { Type = AtkValueType.Int, Int = 0 };
        ((AtkModuleInterface.AtkEventInterface*)agent)->ReceiveEvent(&result, &confirm, 1, 5);
    }

    // Export shop

    public static bool ShopReady => AgentMJIDisposeShop.Instance() is var agent && agent != null && agent->Data != null
        && agent->Data->InitializationState == 3 && agent->Data->DataInitialized;

    /// <summary>Exports items the way the shop's own bulk export does. Returns a message if that is not possible, and then nothing is sold.</summary>
    public static string? Export(IReadOnlyDictionary<uint, int> items)
    {
        if (!ShopReady)
            return "The export shop was closed.";
        var agent = AgentMJIDisposeShop.Instance();
        var data = agent->Data;
        var rows = new List<(uint Row, int Count)>();
        long seafarer = data->CurrencyCounts[0], islander = data->CurrencyCounts[1];
        for (var i = 0; i < data->Items.LongCount; i++)
        {
            ref var item = ref data->Items[i];
            if (!items.TryGetValue(item.ItemId, out var count))
                continue;
            if (count > Count(item.ItemId))
                return "There are fewer items than expected.";
            rows.Add((item.ShopItemRowId, count));
            if (item.UseIslanderCowries)
                islander += (long)item.CowriesPerItem * count;
            else
                seafarer += (long)item.CowriesPerItem * count;
        }

        if (rows.Count != items.Count)
            return "The export shop does not take one of the items.";
        if (seafarer > data->CurrencyStackSizes[0] || islander > data->CurrencyStackSizes[1])
            return "You have too many cowries to sell more. Spend some first.";

        // The number of items, a limit the game only uses for its own check, then the shop row and count of each item.
        var values = stackalloc AtkValue[2 + (rows.Count * 2)];
        values[0] = new AtkValue { Type = AtkValueType.UInt, Int = rows.Count };
        values[1] = new AtkValue { Type = AtkValueType.UInt };
        for (var i = 0; i < rows.Count; i++)
        {
            values[2 + (i * 2)] = new AtkValue { Type = AtkValueType.UInt, UInt = rows[i].Row };
            values[3 + (i * 2)] = new AtkValue { Type = AtkValueType.UInt, Int = rows[i].Count };
        }

        var result = default(AtkValue);
        var listener = *(AtkModuleInterface.AtkEventInterface**)((nint)agent + 0x18);
        listener->ReceiveEvent(&result, values, (uint)(2 + (rows.Count * 2)), 0);
        return null;
    }

    // Granary

    public static bool GranaryLoaded
    {
        get
        {
            var agent = AgentMJIGatheringHouse.Instance();
            return agent != null && agent->GranariesState != null && agent->Data != null && agent->Data->Initialized;
        }
    }

    public static (int Expedition, int Days, bool Waiting) Granary(int index)
    {
        ref readonly var granary = ref AgentMJIGatheringHouse.Instance()->GranariesState->Granary[index];
        var waiting = granary.RareResourceCount > 0;
        foreach (var count in granary.NormalResourceCounts)
            waiting |= count > 0;
        return (granary.ActiveExpeditionId, granary.RemainingDays, waiting);
    }

    public static void CollectGranary(int index) => AgentMJIGatheringHouse.Instance()->GranariesState->CollectResources((byte)index);

    /// <summary>False if the destination has not been unlocked.</summary>
    public static bool SendGranary(int index, int expedition, int days)
    {
        var agent = AgentMJIGatheringHouse.Instance();
        if (expedition >= agent->Data->Expeditions.Count)
            return false;
        ref var target = ref agent->Data->Expeditions[expedition];
        fixed (AgentMJIGatheringHouse.ExpeditionData* pointer = &target)
        {
            if (!agent->IsExpeditionUnlocked(pointer))
                return false;
        }

        // The window's own fields decide what the confirmation message says.
        var (active, left, _) = Granary(index);
        agent->CurGranaryIndex = (byte)index;
        agent->CurActiveExpeditionId = (byte)active;
        agent->CurActiveDays = (byte)left;
        agent->CurSelectedExpeditionId = agent->CurHoveredExpeditionId = (byte)expedition;
        agent->CurSelectedDays = (byte)days;
        agent->CurExpeditionName.SetString(target.Name.ToString());
        agent->ConfirmType = left == 0 ? AgentMJIGatheringHouse.Confirmation.Start
            : active == expedition ? AgentMJIGatheringHouse.Confirmation.Extend
            : days > left ? AgentMJIGatheringHouse.Confirmation.ChangeExtend : AgentMJIGatheringHouse.Confirmation.Change;
        agent->GranariesState->SelectExpeditionCommit((byte)index, (byte)expedition, (byte)days);
        return true;
    }
}
