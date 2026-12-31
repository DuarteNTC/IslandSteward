using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using IslandSteward.Automation;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Item = Lumina.Excel.Sheets.Item;
using TerritoryType = Lumina.Excel.Sheets.TerritoryType;

namespace IslandSteward.Windows;

/// <summary>The window around the dashboard, and its link to the rest of the plugin.</summary>
public sealed class MainWindow : Window, IDashboardHost, IDisposable
{
    private readonly Plugin plugin;
    private readonly Dashboard dashboard;
    private readonly WindowFonts fonts;
    private readonly Dictionary<uint, uint> icons = [];
    private bool canWalk;
    private long canWalkUntil;

    // Text after ### is the stable window ID, so the visible title can change freely.
    public MainWindow(Plugin plugin)
        : base("Island Steward###IslandStewardDashboard")
    {
        this.plugin = plugin;
        this.dashboard = new Dashboard(this);
        this.Size = new Vector2(1000, 740);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(500, 420), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
        this.TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Cog,
            Click = _ => plugin.ToggleConfigUi(),
            ShowTooltip = () => ImGui.SetTooltip("Settings"),
        });

        this.fonts = new WindowFonts(Plugin.PluginInterface.UiBuilder);
        Art.Texture = () => Plugin.TextureProvider.GetFromManifestResource(typeof(Plugin).Assembly, "art.png").GetWrapOrDefault()?.Handle;
    }

    public IslandSnapshot? Snapshot => this.plugin.Tracker.Snapshot;

    public Plan? Plan => this.plugin.Tracker.Plan;

    public DateTime UtcNow => DateTime.UtcNow;

    public AgendaPlan? Agenda => this.plugin.Tracker.Agenda;

    public PasturePlan? Pasture => this.plugin.Tracker.Pasture;

    public DateTime? PastureAt => this.plugin.Tracker.PastureAt;

    public bool Analyzing => this.plugin.Tracker.Analyzing;

    public AnalysisProgress? Analysis => this.plugin.Tracker.Analysis;

    public void AnalyzeAnimals() => this.plugin.Tracker.AnalyzeAnimals();

    public bool ForecastWorks => this.plugin.Tracker.ForecastWorks;

    public IslandData Data => this.plugin.Tracker.Data;

    public WorkshopData Workshops => this.plugin.Tracker.Workshops;

    public bool Live => this.plugin.Tracker.Live;

    public bool Calculating => this.plugin.Tracker.Calculating;

    public string? RunningJob => this.plugin.Runner.Current;

    public string Status => this.plugin.Runner.Status;

    public string? LastError => this.plugin.Runner.LastError;

    public IReadOnlyList<string> Log => this.plugin.Runner.Log;

    public IReadOnlyList<JobReport> Reports => this.plugin.Runner.Reports;

    public bool NewReport => this.plugin.Runner.NewReport;

    public int GranaryDays => this.plugin.Configuration.GranaryDays;

    public bool ReplacesCrops => this.plugin.Configuration.FixCrops;

    public bool AsksBefore(SpendKind kind) => kind switch
    {
        SpendKind.Granaries => this.plugin.Configuration.AskBeforeGranaries,
        SpendKind.Seeds => this.plugin.Configuration.AskBeforeSeeds,
        _ => this.plugin.Configuration.AskBeforePlants,
    };

    public bool ShowDoneGoals
    {
        get => this.plugin.Configuration.ShowDoneGoals;
        set
        {
            this.plugin.Configuration.ShowDoneGoals = value;
            this.plugin.Configuration.Save();
        }
    }

    public FarmSettings Farm => this.plugin.Configuration.Farm;

    public void SaveFarm() => this.plugin.Configuration.Save();

    private const uint IslandTerritory = 1055;

    public bool CanWalk
    {
        get
        {
            // The plugin list is long, so look only every two seconds.
            if (Environment.TickCount64 >= this.canWalkUntil)
            {
                this.canWalk = Navigator.Installed;
                this.canWalkUntil = Environment.TickCount64 + 2000;
            }

            return this.canWalk;
        }
    }

    public void Start(JobKind job)
    {
        var jobs = this.plugin.Jobs;
        var (name, run) = job switch
        {
            JobKind.Everything => ("Do everything", (Func<System.Threading.CancellationToken, System.Threading.Tasks.Task>)jobs.Everything),
            JobKind.Animals => ("Taking care of the animals", jobs.TendAnimals),
            JobKind.Crops => ("Tending the crops", jobs.TendCrops),
            JobKind.FixCrops => ("Fixing the crops", jobs.FixCrops),
            JobKind.Buildings => ("Finishing and upgrading buildings", jobs.Build),
            JobKind.Granaries => ("Sending the granaries", jobs.Granaries),
            JobKind.Gather => ("Gathering what is missing", jobs.GatherMissing),
            JobKind.FarmExp => ("Farming EXP", jobs.FarmExp),
            JobKind.FarmItems => ("Farming items", jobs.FarmItems),
            JobKind.Catch => ("Catching animals", jobs.CatchAnimals),
            JobKind.Quest => ("Doing an island quest", jobs.DoQuest),
            _ => ("Filling the workshop agenda", jobs.FillAgenda),
        };
        this.plugin.Afterwards.Cancel();
        this.plugin.Runner.Start(name, run, job == JobKind.FarmExp ? () => this.plugin.Afterwards.Begin(this.Farm.After) : null);
    }

    public void Stop() => this.plugin.Runner.Stop();

    public void Dismiss() => this.plugin.Runner.Dismiss();

    public void Recalculate() => this.plugin.Tracker.RequestPlan();

    public void OpenSettings() => this.plugin.ToggleConfigUi();

    public void ShowOnMap(float x, float y, string name)
    {
        var map = Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRow(IslandTerritory).Map.RowId;
        Plugin.GameGui.OpenMapWithMapLink(new MapLinkPayload(IslandTerritory, map, x, y));
        Plugin.Log.Information("Showed {Name} on the map at {X}, {Y}", name, x, y);
    }

    public ImTextureID? ItemIcon(uint item)
    {
        if (!this.icons.TryGetValue(item, out var icon))
            this.icons[item] = icon = Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(item)?.Icon ?? 0;
        return Plugin.TextureProvider.GetFromGameIcon(icon).GetWrapOrEmpty().Handle;
    }

    public override void PreDraw()
    {
        Ui.Scale = ImGuiHelpers.GlobalScale;
        Ui.PushTheme();
    }

    public override void Draw()
    {
        // The window itself has no padding, so the menu can touch its edge. Everything inside gets the normal one back.
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Ui.Size(12, 10));
        using var font = Ui.TextFont();
        this.dashboard.Draw();
    }

    public override void PostDraw() => Ui.PopTheme();

    public void Dispose() => this.fonts.Dispose();
}
