using System;
using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.MJI;
using IslandSteward.Data;
using IslandSteward.Planning;

namespace IslandSteward.Game;

/// <summary>Reads the island from game memory. Only reads, never writes. Must run on the framework thread.</summary>
public static unsafe class IslandReader
{
    private const uint SeafarerCowrie = 37549;
    private const int KeyItemCount = 19;

    /// <summary>False when away from the island, or when visiting someone else's.</summary>
    public static bool IsOnOwnIsland()
    {
        var manager = MJIManager.Instance();
        return manager != null && manager->IsPlayerInSanctuary && manager->IslandState.CanEditIsland && manager->IslandState.CurrentRank > 0;
    }

    public static IslandSnapshot? Read(IslandData data, WorkshopWeek week, bool granariesKnown)
    {
        var inventory = InventoryManager.Instance();
        var quests = QuestManager.Instance();
        if (!IsOnOwnIsland() || inventory == null || quests == null)
            return null;

        var manager = MJIManager.Instance();
        ref var state = ref manager->IslandState;

        var landmarks = new List<LandmarkState>();
        for (var i = 0; i < 5; i++)
            landmarks.Add(new(state.LandmarkIds[i], state.LandmarkHoursToCompletion[i], state.LandmarkUnderConstruction[i] != 0));

        var lockedItems = new HashSet<int>();
        var stock = new Dictionary<uint, int>();
        foreach (var item in data.Items)
        {
            if (manager->IsPouchItemLocked((ushort)item.Row))
                lockedItems.Add(item.Row);
            stock[item.Id] = inventory->GetInventoryItemCount(item.Id);
        }

        var keyItems = new HashSet<int>();
        for (ushort key = 1; key <= KeyItemCount; key++)
        {
            if (HasKeyItem(state.UnlockedKeyItems, key))
                keyItems.Add(key);
        }

        var questsDone = Quests.All.Select(q => q.Id).Append(Quests.GrowingLight).Where(QuestManager.IsQuestComplete).ToHashSet();
        var questsAccepted = Quests.All.Select(q => q.Id).Where(id => quests->IsQuestAccepted(id)).ToHashSet();
        return new IslandSnapshot
        {
            TakenAt = DateTime.Now,
            Rank = state.CurrentRank,
            Exp = (int)state.CurrentXP,
            VisionRow = state.CurrentProgress,
            VillageLevel = state.VillageDevelopmentLevel,
            Cabin = state.CabinLevel,
            Cropland = new(state.Farm.Level, state.Farm.HoursToCompletion, state.Farm.UnderConstruction),
            Pasture = new(state.Pasture.Level, state.Pasture.HoursToCompletion, state.Pasture.UnderConstruction),
            CropCareUnlocked = state.Farm.EligibleForCare != 0,
            AnimalCareUnlocked = state.Pasture.EligibleForCare != 0,
            Workshops = ReadBuildings((byte*)&manager->IslandState.Workshops, 4),
            Granaries = ReadBuildings((byte*)&manager->IslandState.Granaries, 2),
            Landmarks = landmarks,
            GranariesKnown = granariesKnown || GameActions.GranaryLoaded || HasRuns(manager->GranariesState),
            GranaryRuns = ReadGranaryRuns(manager->GranariesState),
            Crops = ReadCrops(manager->FarmState, manager->GetFarmSlotCount()),
            Animals = ReadAnimals(manager->PastureHandler),
            KeyItems = keyItems,
            QuestsDone = questsDone,
            QuestsAccepted = questsAccepted,
            QuestSteps = questsAccepted.ToDictionary(id => id, id => (int)QuestManager.GetQuestSequence(id)),
            LockedItems = lockedItems,
            Stock = stock,
            CanFly = Flying.IsOpen(state.CurrentRank, questsDone, GameActions.CanFly),
            SeafarerCowries = inventory->GetInventoryItemCount(SeafarerCowrie),
            LockedTools = data.Tools.Where(t => !manager->IsRecipeUnlocked((ushort)t.Recipe)).Select(t => t.Key).ToHashSet(),
            Week = WorkshopReader.Read(week),
            RawState = Convert.ToHexString(new ReadOnlySpan<byte>(&manager->IslandState, sizeof(IslandState))),
        };
    }

    /// <summary>
    /// MJIManager.IsKeyItemUnlocked gives wrong answers. On a real island with exactly the first 12 tools the bytes were 7F 8F 00,
    /// which means: the byte is chosen by the id, but the bit inside it by the id minus one.
    /// </summary>
    private static bool HasKeyItem(ReadOnlySpan<byte> bits, int key) => (bits[key >> 3] >> ((key - 1) & 7) & 1) != 0;

    /// <summary>
    /// MJIWorkshops and MJIGranaries in FFXIVClientStructs leave out the 8-byte pointer at their start, so their fields are read here.
    /// After it come five lists of one byte per building: place, appearance, hours left, level (0 = I), under construction.
    /// </summary>
    private static List<BuildingState> ReadBuildings(byte* start, int count)
    {
        var lists = start + 8;
        var result = new List<BuildingState>();
        for (var i = 0; i < count; i++)
        {
            int place = lists[i], hours = lists[(2 * count) + i], level = lists[(3 * count) + i], constructing = lists[(4 * count) + i];
            if (place > 7 || hours > 24 || level > 4 || constructing > 1)
                throw new InvalidOperationException($"Unexpected building data: place {place}, hours {hours}, level {level}, construction {constructing}");
            result.Add(place == 0 ? new(0, 0, false) : new(level + 1, hours, constructing != 0) { Place = place });
        }

        return result;
    }

    private static bool HasRuns(MJIGranariesState* state) => ReadGranaryRuns(state).Any(r => r.DaysLeft > 0);

    private static List<GranaryRun> ReadGranaryRuns(MJIGranariesState* state)
    {
        var result = new List<GranaryRun>();
        if (state == null)
            return result;

        foreach (ref readonly var g in state->Granary)
            result.Add(new(g.ActiveExpeditionId, g.RemainingDays, g.RareResourceCount));
        return result;
    }

    private static List<CropState> ReadCrops(MJIFarmState* farm, int slots)
    {
        var result = new List<CropState>();
        if (farm == null)
            return result;

        for (var i = 0; i < Math.Min(slots, farm->SeedType.Length); i++)
        {
            var flags = farm->FarmSlotFlags[i];
            result.Add(new(farm->SeedType[i], farm->GrowthLevel[i], farm->WaterLevel[i], farm->GardenerYield[i],
                flags.HasFlag(FarmSlotFlags.UnderCare), flags.HasFlag(FarmSlotFlags.CareHalted)));
        }

        return result;
    }

    private static List<AnimalState> ReadAnimals(MJIPastureHandler* pasture)
    {
        var result = new List<AnimalState>();
        if (pasture == null)
            return result;

        foreach (ref readonly var a in pasture->MJIAnimals)
        {
            if (a.AnimalType != 0)
                result.Add(new(a.AnimalType, a.FoodLevel, a.Mood, a.ManualLeavingsAvailable, a.UnderCare, a.CareHalted));
        }

        return result;
    }
}
