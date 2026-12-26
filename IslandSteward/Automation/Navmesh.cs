using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

namespace IslandSteward.Automation;

/// <summary>Talks to the vnavmesh plugin, which finds paths and walks them.</summary>
public sealed class Navmesh
{
    private readonly ICallGateSubscriber<bool> ready = Plugin.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
    private readonly ICallGateSubscriber<float> progress = Plugin.PluginInterface.GetIpcSubscriber<float>("vnavmesh.Nav.BuildProgress");
    private readonly ICallGateSubscriber<bool> running = Plugin.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
    private readonly ICallGateSubscriber<bool> rebuild = Plugin.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.Rebuild");
    private readonly ICallGateSubscriber<bool> retrying = Plugin.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
    private readonly ICallGateSubscriber<object> stop = Plugin.PluginInterface.GetIpcSubscriber<object>("vnavmesh.Path.Stop");
    private readonly ICallGateSubscriber<List<Vector3>, bool, object> follow = Plugin.PluginInterface.GetIpcSubscriber<List<Vector3>, bool, object>("vnavmesh.Path.MoveTo");
    private readonly ICallGateSubscriber<Vector3, float, float, Vector3?> nearest = Plugin.PluginInterface.GetIpcSubscriber<Vector3, float, float, Vector3?>("vnavmesh.Query.Mesh.NearestPointReachable");
    private readonly ICallGateSubscriber<Vector3, Vector3, bool, Task<List<Vector3>>> find =
        Plugin.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, Task<List<Vector3>>>("vnavmesh.Nav.Pathfind");

    private readonly ICallGateSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> findUntil =
        Plugin.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>>("vnavmesh.Nav.PathfindCancelable");

    public static bool Installed => Plugin.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "vnavmesh" && p.IsLoaded);

    public bool Ready => Installed && this.ready.InvokeFunc();

    /// <summary>0 to 1 while the map is being prepared, below 0 when it is not.</summary>
    public float Progress => this.progress.InvokeFunc();

    public bool Running => Installed && this.running.InvokeFunc();

    /// <summary>vnavmesh got stuck and is searching a new way by itself. It would replace any path it is given meanwhile.</summary>
    public bool Retrying => this.retrying.InvokeFunc();

    /// <summary>Makes the map of this zone again and replaces the saved one.</summary>
    public void Rebuild() => this.rebuild.InvokeFunc();

    public Vector3? Nearest(Vector3 point) => this.nearest.InvokeFunc(point, 5, 10);

    public Task<List<Vector3>> Find(Vector3 from, Vector3 to, bool fly) => this.find.InvokeFunc(from, to, fly);

    /// <summary>A way through the air. The search can take many seconds when there is none, so it can be cancelled.</summary>
    public Task<List<Vector3>> FindInAir(Vector3 from, Vector3 to, CancellationToken cancel) => this.findUntil.InvokeFunc(from, to, true, cancel);

    public void Follow(List<Vector3> path, bool fly) => this.follow.InvokeAction(path, fly);

    public void Stop()
    {
        try
        {
            if (Installed)
                this.stop.InvokeAction();
        }
        catch (IpcError)
        {
            // Just unloaded, so nothing is moving.
        }
    }
}
