using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.MJI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using IslandSteward.Game;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace IslandSteward.Automation;

/// <summary>
/// Writes down what the game does while the player plants, waters, feeds, crafts or builds once by hand.
/// It only listens, and only while the player has it switched on. The file stays on this PC.
/// </summary>
public sealed unsafe class Recorder : IDisposable
{
    private static readonly string[] OtherWindows = ["Talk", "ContextIconMenu", "SelectString", "SelectIconString", "SelectYesno", "InputNumeric", "Shop", "ShopExchangeCurrency", "ShopExchangeCurrencyDialog", "ShopExchangeItem", "ShopExchangeItemDialog", "InclusionShop"];
    private static readonly TimeSpan MaxLength = TimeSpan.FromMinutes(30);

    // Only exist while recording. Bool is passed as one byte by the game, so the delegates use byte.
    private Hook<CommandDelegate>? commandHook;
    private Hook<CallbackDelegate>? callbackHook;
    private Hook<InteractDelegate>? interactHook;
    private readonly Queue<string> lines = [];
    private StreamWriter? writer;
    private DateTime started;
    private uint mode;
    private uint modeItem;
    private DateTime nextCheck;
    private readonly Dictionary<string, string> lastWindow = [];
    private byte[] state = [];
    private Dictionary<uint, int> stock = [];

    private delegate byte CommandDelegate(int command, int a, int b, int c, int d);

    private delegate byte CallbackDelegate(AtkUnitBase* addon, uint count, AtkValue* values, byte close);

    private delegate ulong InteractDelegate(TargetSystem* system, NativeObject* target, byte lineOfSight);

    public bool Active => this.writer != null;

    public int Lines { get; private set; }

    public string? File { get; private set; }

    public void Start()
    {
        if (this.Active)
            return;
        this.commandHook = Plugin.Interop.HookFromAddress<CommandDelegate>(GameMain.Addresses.ExecuteCommand.Value, this.OnCommand);
        this.callbackHook = Plugin.Interop.HookFromAddress<CallbackDelegate>(AtkUnitBase.Addresses.FireCallback.Value, this.OnCallback);
        this.interactHook = Plugin.Interop.HookFromAddress<InteractDelegate>(TargetSystem.Addresses.InteractWithObject.Value, this.OnInteract);
        Plugin.PluginInterface.ConfigDirectory.Create();
        this.File = Path.Combine(Plugin.PluginInterface.ConfigDirectory.FullName, $"recording-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        this.writer = new StreamWriter(this.File, false, Encoding.UTF8) { AutoFlush = true };
        this.started = DateTime.UtcNow;
        this.Lines = 0;
        this.state = [];
        this.stock = [];
        this.lastWindow.Clear();
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, this.OnWindow);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PostRefresh, this.OnWindow);
        Plugin.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, this.OnWindow);
        Plugin.Framework.Update += this.OnUpdate;
        this.commandHook.Enable();
        this.callbackHook.Enable();
        this.interactHook.Enable();
    }

    public void Stop()
    {
        if (!this.Active)
            return;
        this.commandHook?.Dispose();
        this.callbackHook?.Dispose();
        this.interactHook?.Dispose();
        Plugin.Framework.Update -= this.OnUpdate;
        Plugin.AddonLifecycle.UnregisterListener(this.OnWindow);
        this.Flush();
        this.writer?.Dispose();
        this.writer = null;
    }

    public void Dispose() => this.Stop();

    private static bool Wanted(string window) => window.StartsWith("MJI", StringComparison.Ordinal) || OtherWindows.Contains(window);

    private static string Describe(uint count, AtkValue* values)
    {
        if (values == null)
            return "[]";
        var parts = new List<string>();
        for (var i = 0; i < Math.Min(count, 400); i++)
        {
            var v = values[i];
            parts.Add((v.Type & AtkValueType.TypeMask) switch
            {
                AtkValueType.Undefined or AtkValueType.Null => "-",
                AtkValueType.Bool => v.Byte != 0 ? "true" : "false",
                AtkValueType.Int => "i" + v.Int,
                AtkValueType.UInt => "u" + v.UInt,
                AtkValueType.Float => "f" + v.Float,
                AtkValueType.String or AtkValueType.ConstString => "\"" + v.String.ToString().ReplaceLineEndings(" ") + "\"",
                _ => v.Type.ToString(),
            });
        }

        return "[" + string.Join(", ", parts) + "]";
    }

    // The detours run inside game code, so nothing may throw out of them.
    private byte OnCommand(int command, int a, int b, int c, int d)
    {
        this.Add($"COMMAND {command} ({a}, {b}, {c}, {d})");
        return this.commandHook!.Original(command, a, b, c, d);
    }

    private byte OnCallback(AtkUnitBase* addon, uint count, AtkValue* values, byte close)
    {
        try
        {
            if (addon != null && Wanted(addon->NameString))
                this.Add($"CALLBACK {addon->NameString} close={close} {Describe(count, values)}");
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Could not record a callback");
        }

        return this.callbackHook!.Original(addon, count, values, close);
    }

    private ulong OnInteract(TargetSystem* system, NativeObject* target, byte lineOfSight)
    {
        if (target != null)
            this.Add($"INTERACT kind={target->ObjectKind} base={target->BaseId} layout={target->LayoutId} entity={target->EntityId:X} distance={target->CurrentDistance} mode={this.mode} item={this.modeItem}");
        return this.interactHook!.Original(system, target, lineOfSight);
    }

    private void OnWindow(AddonEvent type, AddonArgs args)
    {
        if (!Wanted(args.AddonName))
            return;
        var values = args switch
        {
            AddonSetupArgs setup => Describe(setup.AtkValueCount, (AtkValue*)setup.AtkValues),
            AddonRefreshArgs refresh => Describe(refresh.AtkValueCount, (AtkValue*)refresh.AtkValues),
            _ => string.Empty,
        };

        // Some windows refresh all the time with the same values.
        if (type == AddonEvent.PostRefresh && this.lastWindow.GetValueOrDefault(args.AddonName) == values)
            return;
        this.lastWindow[args.AddonName] = values;
        this.Add($"WINDOW {type} {args.AddonName} {values}");
    }

    private void OnUpdate(IFramework framework)
    {
        if (DateTime.UtcNow - this.started > MaxLength || !IslandReader.IsOnOwnIsland())
        {
            this.Stop();
            return;
        }

        var manager = MJIManager.Instance();
        if (manager->CurrentMode != this.mode || manager->CurrentModeItem != this.modeItem)
        {
            this.mode = manager->CurrentMode;
            this.modeItem = manager->CurrentModeItem;
            this.Add($"MODE {this.mode} item={this.modeItem}");
        }

        if (DateTime.UtcNow >= this.nextCheck)
        {
            this.nextCheck = DateTime.UtcNow.AddMilliseconds(250);
            this.RecordChanges(manager);
        }

        this.Flush();
    }

    /// <summary>Every changed byte of the island state, the plots and the animals, so actions can be matched to their effect.</summary>
    private void RecordChanges(MJIManager* manager)
    {
        var now = new List<byte>();
        now.AddRange(new ReadOnlySpan<byte>(&manager->IslandState, sizeof(IslandState)));
        if (manager->FarmState != null)
            now.AddRange(new ReadOnlySpan<byte>((byte*)manager->FarmState + 0x20, 0x64));
        if (manager->PastureHandler != null)
        {
            foreach (ref readonly var animal in manager->PastureHandler->MJIAnimals)
                now.AddRange([animal.AnimalType, animal.FoodLevel, animal.Mood, animal.ManualLeavingsAvailable ? (byte)1 : (byte)0]);
        }

        if (this.state.Length == now.Count)
        {
            var changes = Enumerable.Range(0, now.Count).Where(i => this.state[i] != now[i]).Take(60).Select(i => $"{i:X3}:{this.state[i]}>{now[i]}").ToList();
            if (changes.Count > 0)
                this.Add("STATE " + string.Join(' ', changes));
        }
        else
        {
            this.Add("STATE all " + Convert.ToHexString(now.ToArray()));
        }

        this.state = [.. now];

        var items = Plugin.Instance.Tracker.Data.Items.ToDictionary(i => i.Id, i => GameActions.Count(i.Id));
        foreach (var (id, count) in items.Where(i => this.stock.TryGetValue(i.Key, out var old) && old != i.Value))
            this.Add($"STOCK {id} {this.stock[id]}>{count}");
        this.stock = items;
    }

    private void Add(string line) => this.lines.Enqueue($"{(DateTime.UtcNow - this.started).TotalSeconds:0.00} {line}");

    private void Flush()
    {
        while (this.lines.TryDequeue(out var line))
        {
            this.writer?.WriteLine(line);
            this.Lines++;
        }
    }
}
