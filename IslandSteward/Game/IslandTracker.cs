using System;
using System.Collections.Generic;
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
    private CancellationTokenSource? choosing;
    private string chosenFor = string.Empty;
    private DateTime weatherWrongSince = DateTime.MaxValue;
    private bool weatherLogged;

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

    /// <summary>The best animals for the crafts of the agenda and of later weeks. Comes some seconds after the agenda.</summary>
    public PasturePlan? Pasture { get; private set; }

    /// <summary>When the animals were compared last, in UTC.</summary>
    public DateTime? PastureAt { get; private set; }

    /// <summary>The player asked for a new comparison, and it is not ready yet.</summary>
    public bool Analyzing { get; private set; }

    /// <summary>How far that is. Also shown for the first comparison, which nobody asked for. Null if nothing is worked out.</summary>
    public AnalysisProgress? Analysis => this.Analyzing || this.Pasture == null ? this.analysis : null;

    // Written by the threads that calculate.
    private volatile AnalysisProgress? analysis;
    private double craftWork;

    /// <summary>False after the game showed other weather than was calculated.</summary>
    public bool ForecastWorks { get; private set; } = true;

    /// <summary>True while the snapshot is being refreshed, false when it is the saved one from the last visit.</summary>
    public bool Live { get; private set; }

    public string SnapshotFile => Path.Combine(Plugin.PluginInterface.ConfigDirectory.FullName, $"island-{this.character:X}.json");

    public void Dispose()
    {
        Plugin.Framework.Update -= this.OnUpdate;
        this.planning?.Cancel();
        this.choosing?.Cancel();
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

    private const string PlanningCrafts = "Planning the crafts";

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
        var animalWork = AgendaPlanner.PastureWork(snapshot);
        this.craftWork = 0;
        this.analysis = new(PlanningCrafts, 0);
        void Progress(double done, double all)
        {
            if (this.planning != source)
                return;
            this.craftWork = all;
            this.analysis = new(PlanningCrafts, (float)(done / (all + animalWork)));
        }

        // A low-priority thread of its own, so the game does not stutter. The solver keeps scratch data, so each run gets a new planner.
        var thread = new Thread(() =>
        {
            try
            {
                var agenda = new AgendaPlanner(this.Data, this.Workshops) { MayChooseRestDays = mayChoose, Progress = Progress }.Build(snapshot, plan, DateTime.UtcNow, cancel: source.Token);
                Plugin.Framework.RunOnTick(() =>
                {
                    if (this.planning == source)
                    {
                        this.Agenda = agenda;
                        this.planning = null;
                        this.ChooseAnimals();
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
                Plugin.Framework.RunOnTick(() =>
                {
                    if (this.planning == source)
                        (this.planning, this.analysis) = (null, null);
                });
                result.TrySetResult(null);
            }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Island Steward agenda" };
        thread.Start();
        return result.Task;
    }

    /// <summary>Reads the island again, plans the crafts and compares all animals for them, even if nothing seems to have changed.</summary>
    public void AnalyzeAnimals()
    {
        if (this.Live)
            this.ReadNow();
        this.chosenFor = string.Empty;
        this.Analyzing = true;
        _ = this.PlanAgendaNow().ContinueWith(
            t =>
            {
                if (!t.IsCompletedSuccessfully || t.Result == null)
                    this.Analyzing = false;
            },
            TaskScheduler.Default);
    }

    /// <summary>Works out the best animals in the background, if something changed that matters for them.</summary>
    private void ChooseAnimals()
    {
        if (this.Snapshot is not { } s || this.Plan is not { } plan || this.Agenda is not { } agenda)
        {
            this.analysis = null;
            return;
        }

        var key = string.Join('|', WorkshopData.SeasonNumber(DateTime.UtcNow), s.Rank, s.VisionRow, s.Pasture.Level, s.CanFly, JsonSerializer.Serialize(new
        {
            Workshops = s.Workshops.Select(w => w.Level), Granaries = s.Granaries.Select(g => g.Level), Landmarks = s.Landmarks.Count(l => l.Id != 0 && !l.Constructing),
            Plots = s.Crops.Count, Tools = s.KeyItems.Count, Animals = s.Animals.Select(a => $"{a.Type} {a.Mood}"),
            Waiting = agenda.Supply.Where(l => l.Source == SourceKind.Animal).Select(l => $"{l.Item} {l.CatchCount}"),
        }));
        if (key == this.chosenFor)
            return;

        this.chosenFor = key;
        this.choosing?.Cancel();
        var source = this.choosing = new CancellationTokenSource();
        var crafts = this.craftWork;
        void Progress(double done, double all)
        {
            if (this.choosing == source && this.planning == null)
                this.analysis = new("Comparing the animals", (float)((crafts + done) / (crafts + all)));
        }

        Progress(0, AgendaPlanner.PastureWork(s));
        new Thread(() =>
        {
            try
            {
                var pasture = new AgendaPlanner(this.Data, this.Workshops) { Progress = Progress }.BuildPasture(s, plan, agenda, DateTime.UtcNow, source.Token);
                Plugin.Framework.RunOnTick(() =>
                {
                    if (this.choosing != source)
                        return;
                    this.Pasture = pasture;
                    this.PastureAt = DateTime.UtcNow;
                    this.Analyzing = false;
                    if (this.planning == null)
                        this.analysis = null;
                });
            }
            catch (OperationCanceledException)
            {
                // A newer calculation replaced it.
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "Could not choose the animals");
                this.Analyzing = false;
                this.analysis = null;
            }
        }) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "Island Steward pasture" }.Start();
    }

    /// <summary>Compares the calculated weather with the real one. The change itself can take the game a moment.</summary>
    private void CheckWeather(DateTime now)
    {
        var (real, calculated) = (GameActions.WeatherName, SkyClock.Weather(SkyClock.Hour(now)));
        if (real.Length == 0)
            return;
        if (!this.weatherLogged)
            Plugin.Log.Information($"Weather on the island: {real}, calculated: {calculated}");
        this.weatherLogged = true;
        if (real.Equals(calculated, StringComparison.OrdinalIgnoreCase))
        {
            this.weatherWrongSince = DateTime.MaxValue;
            this.ForecastWorks = true;
        }
        else if (this.weatherWrongSince == DateTime.MaxValue)
        {
            this.weatherWrongSince = now;
        }
        else if (this.ForecastWorks && now - this.weatherWrongSince > TimeSpan.FromMinutes(2))
        {
            this.ForecastWorks = false;
            Plugin.Log.Warning($"The weather is {real}, but {calculated} was calculated. Times for animals are hidden.");
        }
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
            this.Pasture = null;
            this.choosing?.Cancel();
            this.chosenFor = string.Empty;
            this.plannedFor = string.Empty;
            this.savedJson = string.Empty;
            if (id != 0)
                this.LoadSaved();
        }

        var snapshot = id == 0 ? null : IslandReader.Read(this.Data, this.Snapshot?.Week ?? new WorkshopWeek());
        var arrived = snapshot != null && !this.Live;
        this.Live = snapshot != null;
        if (snapshot == null)
            return;

        if (!snapshot.GranariesKnown && this.Snapshot is { GranariesKnown: true } last)
            snapshot = snapshot with { GranariesKnown = true, GranaryRuns = Spending.Carry(last.GranaryRuns, last.TakenAt.ToUniversalTime(), now) };
        foreach (var (plot, before, growth) in CropClock.Grown(this.Snapshot?.Sown ?? [], snapshot.Crops))
            Plugin.Log.Information($"Plot {plot + 1}, {this.Data.Crops.GetValueOrDefault(before.Type)}: {CropClock.Stage(before.Growth)} ({before.Growth}) to {CropClock.Stage(growth)} ({growth}), {(now - before.At).TotalHours:0.0} hours after it was first seen.");
        snapshot = snapshot with { Sown = CropClock.Carry(this.Snapshot?.Sown ?? [], snapshot.Crops, now) };
        this.Snapshot = snapshot;
        this.Plan = this.planner.Build(snapshot);
        this.CheckWeather(now);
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
