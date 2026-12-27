using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;
using IslandSteward.Data;
using IslandSteward.Planning;

namespace IslandSteward.Game;

/// <summary>Reads the island once a second while the player is there, and remembers the last state for when they are not.</summary>
public sealed class IslandTracker : IDisposable
{
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly Planner planner;
    private DateTime nextRead;
    private DateTime nextSave;
    private ulong character;
    private string savedJson = string.Empty;
    private bool errorLogged;
    private string plannedFor = string.Empty;
    private DateTime plannedAt;
    private CancellationTokenSource? planning;

    public IslandTracker()
    {
        this.Data = IslandData.Load();
        this.Workshops = WorkshopData.Load();
        this.planner = new Planner(this.Data);
        this.AgendaPlanner = new AgendaPlanner(this.Data, this.Workshops);
        Plugin.Framework.Update += this.OnUpdate;
    }

    public event Action? Arrived;

    public IslandData Data { get; }

    public IslandSnapshot? Snapshot { get; private set; }

    public Plan? Plan { get; private set; }

    public WorkshopData Workshops { get; }

    public AgendaPlanner AgendaPlanner { get; }

    /// <summary>Best workshop agenda for the rest of this week and the next.</summary>
    public AgendaPlan? Agenda { get; private set; }

    public bool Calculating => this.planning != null;

    /// <summary>True while the snapshot is being refreshed, false when it is the saved one from the last visit.</summary>
    public bool Live { get; private set; }

    public string SnapshotFile => Path.Combine(Plugin.PluginInterface.ConfigDirectory.FullName, $"island-{this.character:X}.json");

    public void Dispose()
    {
        Plugin.Framework.Update -= this.OnUpdate;
        this.planning?.Cancel();
    }

    /// <summary>What vnavmesh's map of the island depends on.</summary>
    public string WalkMapKey => this.Snapshot is { } s ? WalkMap.KeyOf(s, this.character) : string.Empty;

    /// <summary>Reads the island at once instead of at the next second.</summary>
    public void ReadNow() => this.Refresh(DateTime.UtcNow);

    /// <summary>Cowries and total EXP now, to see what a job cost and earned. Only works on the island.</summary>
    public (int Cowries, int Exp) Measure()
    {
        this.ReadNow();
        return (this.Snapshot!.SeafarerCowries, Farming.TotalExp(this.Snapshot, this.Data));
    }

    /// <summary>Calculates the agenda again as soon as possible.</summary>
    public void RequestPlan() => this.plannedFor = string.Empty;

    /// <summary>Calculates the agenda from the current state, in the background. Stops an older calculation.</summary>
    public Task<AgendaPlan?> PlanAgendaNow()
    {
        if (this.Snapshot is not { } snapshot || this.Plan is not { } plan)
            return Task.FromResult<AgendaPlan?>(null);

        this.planning?.Cancel();
        var source = this.planning = new CancellationTokenSource();
        this.plannedFor = this.Fingerprint(snapshot);
        this.plannedAt = DateTime.UtcNow;
        var result = new TaskCompletionSource<AgendaPlan?>(TaskCreationOptions.RunContinuationsAsynchronously);

        var mayChoose = Plugin.Instance.Configuration.ChooseRestDays;

        // A low-priority thread of its own, so the game does not stutter. The solver keeps scratch data, so each run gets a new planner.
        var thread = new Thread(() =>
        {
            try
            {
                var agenda = new AgendaPlanner(this.Data, this.Workshops) { MayChooseRestDays = mayChoose }.Build(snapshot, plan, DateTime.UtcNow, cancel: source.Token);
                Plugin.Framework.RunOnTick(() =>
                {
                    if (this.planning == source)
                    {
                        this.Agenda = agenda;
                        this.planning = null;
                    }

                    result.TrySetResult(agenda);
                });
            }
            catch (OperationCanceledException)
            {
                result.TrySetCanceled();
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "Could not calculate the agenda");
                Plugin.Framework.RunOnTick(() => this.planning = this.planning == source ? null : this.planning);
                result.TrySetResult(null);
            }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Island Steward agenda" };
        thread.Start();
        return result.Task;
    }

    private void OnUpdate(IFramework framework)
    {
        var now = DateTime.UtcNow;
        if (now < this.nextRead)
            return;
        this.nextRead = now + ReadInterval;

        try
        {
            this.Refresh(now);
            this.PlanIfChanged();
            this.errorLogged = false;
        }
        catch (Exception ex)
        {
            this.Live = false;
            if (!this.errorLogged)
                Plugin.Log.Error(ex, "Could not read the island");
            this.errorLogged = true;
        }
    }

    private void Refresh(DateTime now)
    {
        var id = Plugin.PlayerState.IsLoaded ? Plugin.PlayerState.ContentId : 0;
        if (id != this.character)
        {
            this.character = id;
            this.Snapshot = null;
            this.Plan = null;
            this.Agenda = null;
            this.plannedFor = string.Empty;
            this.savedJson = string.Empty;
            if (id != 0)
                this.LoadSaved();
        }

        var snapshot = id == 0 ? null : IslandReader.Read(this.Data, this.Snapshot?.Week ?? new WorkshopWeek(), this.Live && this.Snapshot?.GranariesKnown == true);
        var arrived = snapshot != null && !this.Live;
        this.Live = snapshot != null;
        if (snapshot == null)
            return;

        snapshot = snapshot with { Sown = CropClock.Carry(this.Snapshot?.Sown ?? [], snapshot.Crops, now) };
        this.Snapshot = snapshot;
        this.Plan = this.planner.Build(snapshot);
        if (arrived)
            this.Arrived?.Invoke();
        if (now >= this.nextSave)
            this.Save(snapshot, now);
    }

    /// <summary>What the agenda depends on. Stock counts are left out, because they change all the time while gathering.</summary>
    private string Fingerprint(IslandSnapshot s) => string.Join('|', DateTime.UtcNow.ToString("yyyyMMddHH"), s.Rank, s.VisionRow,
        JsonSerializer.Serialize(new { s.Workshops, s.Granaries, s.Landmarks, s.KeyItems, s.Week, Crops = s.Crops.Select(c => c.Type), Animals = s.Animals.Select(a => (a.Type, a.LeavingsReady).ToString()) }));

    private void PlanIfChanged()
    {
        if (this.Snapshot is not { } s || this.Plan == null || this.Calculating || Plugin.Instance.Runner is { Running: true })
            return;
        if (this.plannedFor.Length > 0 && DateTime.UtcNow - this.plannedAt < TimeSpan.FromSeconds(20))
            return;
        if (this.plannedFor != this.Fingerprint(s))
            _ = this.PlanAgendaNow();
    }

    private void Save(IslandSnapshot snapshot, DateTime now)
    {
        this.nextSave = now + SaveInterval;
        var json = JsonSerializer.Serialize(snapshot with { TakenAt = default }, JsonOptions);
        if (json == this.savedJson)
            return;

        this.savedJson = json;
        Plugin.PluginInterface.ConfigDirectory.Create();
        File.WriteAllText(this.SnapshotFile, JsonSerializer.Serialize(snapshot, JsonOptions));
    }

    private void LoadSaved()
    {
        if (!File.Exists(this.SnapshotFile))
            return;

        this.Snapshot = JsonSerializer.Deserialize<IslandSnapshot>(File.ReadAllText(this.SnapshotFile));
        if (this.Snapshot != null)
            this.Plan = this.planner.Build(this.Snapshot);
    }
}
