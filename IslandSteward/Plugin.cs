using System;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using IslandSteward.Automation;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Windows;

namespace IslandSteward;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/steward";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider Interop { get; private set; } = null!;
    [PluginService] internal static ISigScanner SigScanner { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("IslandSteward");
    private readonly MainWindow mainWindow;
    private readonly ConfigWindow configWindow;
    private readonly QuestionWindow questionWindow;

    public Configuration Configuration { get; }

    public IslandTracker Tracker { get; }

    public Runner Runner { get; }

    public Jobs Jobs { get; }

    public Afterwards Afterwards { get; }

    public Recorder Recorder { get; }

    internal static Plugin Instance { get; private set; } = null!;

    // Runs off the main thread: game objects (IObjectTable etc.) are not accessible in here.
    public Plugin()
    {
        Instance = this;
        this.Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        this.mainWindow = new MainWindow(this);
        this.configWindow = new ConfigWindow(this);
        this.windowSystem.AddWindow(this.mainWindow);
        this.questionWindow = new QuestionWindow(this);
        this.windowSystem.AddWindow(this.configWindow);
        this.windowSystem.AddWindow(this.questionWindow);

        AddonLifecycle.RegisterListener(AddonEvent.PostRefresh, WorkshopReader.Window, WorkshopReader.OnDrawn);
        this.Tracker = new IslandTracker();
        var navmesh = new Navmesh();
        this.Runner = new Runner(navmesh, this.Tracker.Measure);
        this.Jobs = new Jobs(this.Runner, new Mover(navmesh, this.Runner, this.Configuration, () => this.Tracker.WalkMapKey, () => this.Tracker.Snapshot is { CanFly: true }), this.Tracker, PlaceData.Load(), this.Configuration);
        this.Afterwards = new Afterwards(this.Runner.Say);
        this.Recorder = new Recorder();
        this.Tracker.Arrived += this.OnArrived;

        // Subscribe last. If the constructor throws, Dispose is never called and subscriptions would leak.
        CommandManager.AddHandler(CommandName, new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Open the main window. \"/steward stop\" stops what the plugin is doing, \"/steward config\" opens the settings.",
        });
        PluginInterface.UiBuilder.Draw += this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += this.ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi += this.ToggleConfigUi;
    }

    public void ToggleMainUi() => this.mainWindow.Toggle();

    public void ToggleConfigUi() => this.configWindow.Toggle();

    public void Dispose()
    {
        this.Afterwards.Dispose();
        this.Runner.Dispose();
        SceneSkipper.Dispose();
        this.Recorder.Dispose();
        this.Configuration.Save();
        this.Tracker.Arrived -= this.OnArrived;
        this.Tracker.Dispose();
        AddonLifecycle.UnregisterListener(WorkshopReader.OnDrawn);
        PluginInterface.UiBuilder.OpenConfigUi -= this.ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi -= this.ToggleMainUi;
        PluginInterface.UiBuilder.Draw -= this.windowSystem.Draw;
        CommandManager.RemoveHandler(CommandName);
        this.windowSystem.RemoveAllWindows();
        this.mainWindow.Dispose();
    }

    private void OnArrived()
    {
        if (this.Configuration.OpenOnArrival)
            this.mainWindow.IsOpen = true;
    }

    private void OnCommand(string command, string arguments)
    {
        if (arguments.Trim().Equals("config", StringComparison.OrdinalIgnoreCase))
            this.ToggleConfigUi();
        else if (arguments.Trim().Equals("stop", StringComparison.OrdinalIgnoreCase))
        {
            this.Runner.Stop();
            this.Afterwards.Cancel();
        }
        else
            this.ToggleMainUi();
    }
}
