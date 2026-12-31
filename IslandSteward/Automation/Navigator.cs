using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;
using MeshStatus = (uint TerritoryId, bool GroundReady, bool FlightReady, bool JumpsReady, bool IsBuilding, float Progress);

namespace IslandSteward.Automation;

/// <summary>
/// Talks to the MappingTheRealm plugin (MTR), which finds paths and walks them. It took over from vnavmesh.
/// The calls are the ones of its own client file: https://github.com/PunishXIV/MappingTheRealm/blob/main/IPC/MappingTheRealmIpc.cs
/// </summary>
public sealed class Navigator : IDisposable
{
    private readonly ICallGateSubscriber<MeshStatus> status = Plugin.PluginInterface.GetIpcSubscriber<MeshStatus>("MappingTheRealm.GetMeshStatus");
    private readonly ICallGateSubscriber<bool> pathing = Plugin.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsPathing");
    private readonly ICallGateSubscriber<bool> moving = Plugin.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsMoving");
    private readonly ICallGateSubscriber<object> stop = Plugin.PluginInterface.GetIpcSubscriber<object>("MappingTheRealm.Stop");
    private readonly ICallGateSubscriber<Vector3[], bool, Task> follow = Plugin.PluginInterface.GetIpcSubscriber<Vector3[], bool, Task>("MappingTheRealm.MoveAlongPath");
    private readonly ICallGateSubscriber<Vector3, float, float, Vector3?> nearest = Plugin.PluginInterface.GetIpcSubscriber<Vector3, float, float, Vector3?>("MappingTheRealm.GetNearestPointOnMesh");
    private readonly ICallGateSubscriber<uint, Vector2, Vector2, object> groundChanged = Plugin.PluginInterface.GetIpcSubscriber<uint, Vector2, Vector2, object>("MappingTheRealm.GroundChanged");

    private readonly ICallGateSubscriber<Vector3, Vector3, bool, CancellationToken, Task<Vector3[]>> findAny =
        Plugin.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, CancellationToken, Task<Vector3[]>>("MappingTheRealm.CalculatePath");

    private readonly ICallGateSubscriber<Vector3, Vector3, float, CancellationToken, Task<Vector3[]>> findWalk =
        Plugin.PluginInterface.GetIpcSubscriber<Vector3, Vector3, float, CancellationToken, Task<Vector3[]>>("MappingTheRealm.CalculateWalkingPath");

    private Task route = Task.CompletedTask;
    private int mapVersion;

    public Navigator() => this.groundChanged.Subscribe(this.OnGroundChanged);

    public static bool Installed => Plugin.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "MappingTheRealm" && p.IsLoaded);

    /// <summary>Goes up whenever the map changes. MTR sees new buildings and open gates by itself.</summary>
    public int MapVersion => Volatile.Read(ref this.mapVersion);

    /// <summary>The map of this zone can be walked on. The rest of it, such as jumps, may still be in the making.</summary>
    public bool Ready => this.Status is { GroundReady: true } s && s.TerritoryId == Plugin.ClientState.TerritoryType;

    public bool CanSearchAir => this.Status.FlightReady;

    public bool Building => this.Status.IsBuilding;

    /// <summary>0 to 1 while the map is being prepared, below 0 when it is not.</summary>
    public float Progress => this.Status is { IsBuilding: true } s ? Math.Max(0, s.Progress) : -1;

    /// <summary>The way this plugin asked for is still being followed. After a stop this stays true until the character has really stopped.</summary>
    public bool Running => !this.route.IsCompleted && Installed;

    /// <summary>MTR moves the character, for whoever asked.</summary>
    public bool Busy => Ask(() => this.pathing.InvokeFunc() || this.moving.InvokeFunc(), false);

    private MeshStatus Status => Ask(this.status.InvokeFunc, new MeshStatus(0, false, false, false, false, -1));

    public Vector3? Nearest(Vector3 point) => this.nearest.InvokeFunc(point, 5, 10);

    /// <summary>
    /// A way that can be followed by just walking. CalculatePath can put jumps into a way, and those get lost when its points are followed.
    /// Empty if there is none, or none was found in time.
    /// </summary>
    public Task<List<Vector3>> FindWalk(Vector3 from, Vector3 to, CancellationToken token) =>
        Find(cancel => this.findWalk.InvokeFunc(from, to, 0, cancel), 30000, token);

    /// <summary>A way through the air. The search can take many seconds when there is none.</summary>
    public Task<List<Vector3>> FindInAir(Vector3 from, Vector3 to, int milliseconds, CancellationToken token) =>
        Find(cancel => this.findAny.InvokeFunc(from, to, true, cancel), milliseconds, token);

    /// <summary>Follows these points in straight lines. MTR refuses while it still follows another way, so stop that one first and wait until it has ended.</summary>
    public void Follow(List<Vector3> path, bool fly)
    {
        this.route = this.follow.InvokeFunc([.. path], fly);

        // It fails when the character is stuck. The mover sees that by itself, so this is only for the log.
        _ = this.route.ContinueWith(
            t => Plugin.Log.Information("The way ended early: {Reason}", t.Exception!.GetBaseException().Message),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    /// <summary>Asks to end the way of this plugin, never one of another plugin. The character stops a few frames later, see <see cref="Running"/>.</summary>
    public void Stop()
    {
        try
        {
            if (this.Running)
                this.stop.InvokeAction();
        }
        catch (IpcError)
        {
            // Just unloaded, so nothing is moving.
        }
    }

    public void Dispose() => this.groundChanged.Unsubscribe(this.OnGroundChanged);

    /// <summary>
    /// A search that MTR gives up, because its map changed for example, also ends as cancelled. That must not look like the player pressed Stop,
    /// so only the player's own token ends the job here.
    /// </summary>
    private static async Task<List<Vector3>> Find(Func<CancellationToken, Task<Vector3[]>> search, int milliseconds, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(milliseconds);
        try
        {
            return [.. await search(limit.Token)];
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            Plugin.Log.Information("No way found: {Reason}", limit.IsCancellationRequested ? $"not within {milliseconds} ms" : ex.GetBaseException().Message);
            return [];
        }
    }

    /// <summary>For the moments in which the plugin is off, or loaded but not answering yet.</summary>
    private static T Ask<T>(Func<T> question, T otherwise)
    {
        try
        {
            return Installed ? question() : otherwise;
        }
        catch (IpcError)
        {
            return otherwise;
        }
    }

    private void OnGroundChanged(uint territory, Vector2 min, Vector2 max) => Interlocked.Increment(ref this.mapVersion);
}
