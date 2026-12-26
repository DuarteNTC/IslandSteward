using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using IslandSteward.Game;
using IslandSteward.Planning;

namespace IslandSteward.Automation;

/// <summary>Moves the character: finds a real path each time, uses Isle Return when that is quicker, and reacts when stuck.</summary>
public sealed class Mover(Navmesh navmesh, Runner runner, Configuration config, Func<string> mapKey, Func<bool> flyingOpen)
{
    private const float SecondsToMount = 4;
    private const float WorthFlying = 40; // taking off and landing takes about as long as this many yalms on the ground
    private const int AirSearchMs = 4000, WaitAfterFailedTakeOffMs = 600000;
    private static readonly Vector3 Base = new(-268, 40, 226);
    private readonly List<(Vector3 Goal, Vector3 From)> notByAir = [];
    private long noTakeOffBefore;
    private string flightStatus = string.Empty;

    /// <summary>Goes to a place. False if it cannot be reached. The character does not move at all if there is no way.</summary>
    public async Task<bool> GoTo(Vector3 target, float range, CancellationToken token, bool ride = true, bool fly = true)
    {
        if (InRange(target, range))
            return true;
        await this.PrepareMap(token);
        await this.ReturnIfShorter(target, token);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (attempt == 4 && !await this.IsleReturn(token))
                return false;
            await this.GetReady(target, attempt == 3, ride, token);

            var goal = navmesh.Nearest(target) ?? target;
            var (path, flying) = await this.FindWay(goal, ride && fly && attempt < 2, token);
            if (path == null)
            {
                // Either the goal is closed off, or the character stands somewhere closed off. Only the second one can be helped.
                var fromBase = await navmesh.Find(Base, goal, false).WaitAsync(TimeSpan.FromSeconds(30), token);
                await Runner.Wait(1, token);
                if (!WalkMap.IsWhole(fromBase) || !await this.IsleReturn(token))
                    return false;
                continue;
            }

            await this.TakeOver(token);
            navmesh.Follow(path, flying);
            if (await this.Watch(target, range, token))
                return true;

            // Stuck, or the path ended too far away. A jump often frees the character; after that a new path is searched from here.
            navmesh.Stop();
            if (InRange(target, range + 3))
                return true;
            if (GameActions.Flying)
                continue;
            GameActions.General(GameActions.Jump);
            await Runner.Wait(500, token);
        }

        return false;
    }

    /// <summary>Gets off the mount. In the air the first press only lands, so it presses until the character stands.</summary>
    public async Task GetOff(CancellationToken token)
    {
        navmesh.Stop();
        for (var press = 0; press < 8 && GameActions.Mounted; press++)
        {
            GameActions.General(GameActions.Dismount);
            await Runner.Until(() => !GameActions.Mounted, 1200, token);
        }
    }

    /// <summary>
    /// The way to a goal, in the air or on the ground. Far trips try the air first and near ones the ground, and each falls back to the other.
    /// Null if neither reaches the goal.
    /// </summary>
    private async Task<(List<Vector3>? Path, bool Flying)> FindWay(Vector3 goal, bool mayFly, CancellationToken token)
    {
        if (GameActions.Mounted && this.flightStatus != GameActions.FlightStatus)
        {
            this.flightStatus = GameActions.FlightStatus;
            Plugin.Log.Information($"Flying on this mount: {this.flightStatus}, zone flag {GameActions.CanFly}, unlocked {flyingOpen()}");
        }

        mayFly &= config.Fly && flyingOpen() && Environment.TickCount64 >= this.noTakeOffBefore && !this.notByAir.Any(n => n.Goal == goal && Vector3.Distance(n.From, GameActions.Position) < 100) && GameActions.Mounted && (GameActions.Flying || GameActions.CanTakeOff);
        var airFirst = GameActions.Flying || Vector3.Distance(GameActions.Position, goal) > WorthFlying;
        bool[] order = !mayFly ? [false] : airFirst ? [true, false] : [false, true];
        foreach (var air in order)
        {
            if (air)
            {
                if (await this.FindInAir(goal, token) is { } flight && await this.TakeOff(token))
                    return (flight, true);
                continue;
            }

            if (GameActions.Flying)
                await this.GetOff(token);
            var walk = await navmesh.Find(GameActions.Position, goal, false).WaitAsync(TimeSpan.FromSeconds(30), token);
            await Runner.Wait(1, token);
            if (WalkMap.IsWhole(walk))
                return (walk, false);
        }

        return (null, false);
    }

    private async Task<List<Vector3>?> FindInAir(Vector3 goal, CancellationToken token)
    {
        var start = GameActions.Position;
        List<Vector3> path = [];
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(AirSearchMs);
        try
        {
            path = await navmesh.FindInAir(start, goal, limit.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            // Goals under a roof or in the cave: the search would go through the whole sky.
        }

        await Runner.Wait(1, token);
        if (WalkMap.IsWhole(path))
            return WalkMap.AfterTakeOff(path, start);
        this.notByAir.Add((goal, start));
        return null;
    }

    /// <summary>One jump leaves the ground and the next one in the air starts to fly. vnavmesh only does this by itself when the next point is higher.</summary>
    private async Task<bool> TakeOff(CancellationToken token)
    {
        await this.TakeOver(token);
        for (var press = 0; press < 8 && !GameActions.Flying; press++)
        {
            GameActions.General(GameActions.Jump);
            await Runner.Until(() => GameActions.Flying, 350, token);
        }

        if (GameActions.Flying)
            return true;
        this.noTakeOffBefore = Environment.TickCount64 + WaitAfterFailedTakeOffMs;
        runner.Say("Could not take off, so it goes on the ground.");
        return false;
    }

    /// <summary>Walks in a straight line without looking at the map. Only for open ground.</summary>
    public async Task<bool> GoStraight(Vector3 target, float range, CancellationToken token)
    {
        await this.TakeOver(token);
        navmesh.Follow([target], false);
        var arrived = await this.Watch(target, range, token);
        await this.TakeOver(token);
        return arrived;
    }

    public async Task<bool> IsleReturn(CancellationToken token)
    {
        navmesh.Stop();
        if (GameActions.Flying)
            await this.GetOff(token);

        var start = Environment.TickCount64;
        if (!await Runner.Until(() => !GameActions.Busy && GameActions.General(GameActions.IsleReturn), 6000, token))
            return false;
        if (!await Runner.Until(() => Vector3.Distance(GameActions.Position, Base) < 20 && !GameActions.Busy, 15000, token))
            return false;
        config.ReturnSeconds = Blend(config.ReturnSeconds, (Environment.TickCount64 - start) / 1000f, 0.3f);
        await Runner.Wait(300, token);
        return true;
    }

    private static bool InRange(Vector3 target, float range)
    {
        var d = target - GameActions.Position;
        return new Vector2(d.X, d.Z).Length() <= range && Math.Abs(d.Y) <= 5;
    }

    private static float Blend(float old, float measured, float weight) => old + ((measured - old) * weight);

    private async Task WaitForMesh(CancellationToken token)
    {
        if (!Navmesh.Installed)
            throw new JobException("Moving needs the vnavmesh plugin. Install and enable it.");
        var lastSign = Environment.TickCount64;
        while (!navmesh.Ready)
        {
            var progress = navmesh.Progress;
            if (progress >= 0)
                lastSign = Environment.TickCount64;
            else if (Environment.TickCount64 - lastSign > 60000)
                throw new JobException("vnavmesh has no map of the island. Type /vnav rebuild, wait until it is done, and try again.");
            runner.Show(progress >= 0 ? $"vnavmesh is preparing the map: {progress:P0}" : "Waiting for vnavmesh");
            await Runner.Wait(500, token);
        }
    }

    /// <summary>Has vnavmesh make its map again when something was built since the last time.</summary>
    private async Task PrepareMap(CancellationToken token)
    {
        await this.WaitForMesh(token);
        var key = mapKey();
        if (key.Length == 0 || config.MapMadeFor == key)
            return;

        navmesh.Stop();
        runner.Say("Your island changed, so vnavmesh makes its walk map again. This happens once and can take a few minutes.");
        var start = Environment.TickCount64;
        navmesh.Rebuild();
        await Runner.Until(() => !navmesh.Ready, 5000, token);
        await this.WaitForMesh(token);
        this.notByAir.Clear();
        config.MapMadeFor = key;
        config.Save();
        runner.Say($"The new walk map is ready, after {(Environment.TickCount64 - start) / 1000} seconds.");
    }

    /// <summary>Stops vnavmesh for good, also when it is searching a new way by itself after getting stuck.</summary>
    private async Task TakeOver(CancellationToken token)
    {
        navmesh.Stop();
        if (!navmesh.Retrying)
            return;
        await Runner.Until(() => !navmesh.Retrying, 5000, token);
        navmesh.Stop();
    }

    private async Task ReturnIfShorter(Vector3 target, CancellationToken token)
    {
        var speed = GameActions.Mounted ? config.MountSpeed : (config.MountSpeed + config.FootSpeed) / 2;
        var direct = Vector3.Distance(GameActions.Position, target);
        var shortcut = Vector3.Distance(Base, target) + (config.ReturnSeconds * speed);
        if (Vector3.Distance(GameActions.Position, Base) > 80 && shortcut * 1.1f < direct)
        {
            runner.Show("Isle Return is quicker");
            await this.IsleReturn(token);
        }
    }

    private async Task GetReady(Vector3 target, bool walk, bool ride, CancellationToken token)
    {
        await Runner.Until(() => !GameActions.Busy, 8000, token);
        if ((walk && GameActions.Mounted) || (!ride && GameActions.Flying))
            await this.GetOff(token);

        var distance = Vector3.Distance(GameActions.Position, target);
        var worthIt = distance / config.FootSpeed > (distance / config.MountSpeed) + SecondsToMount;
        if (!walk && ride && !GameActions.Mounted && worthIt && GameActions.Mount(config.Mount))
            await Runner.Until(() => GameActions.Mounted && !GameActions.Busy, 4000, token);
        if (!GameActions.Mounted && distance > 15)
            GameActions.General(GameActions.IsleSprint);
    }

    /// <summary>Follows the walk. True on arrival, false when stuck or when the path ended.</summary>
    private async Task<bool> Watch(Vector3 target, float range, CancellationToken token)
    {
        var last = GameActions.Position;
        var lastMoved = Environment.TickCount64;
        var end = Environment.TickCount64 + 30000 + (int)(Vector3.Distance(last, target) * 400);
        var lastCheck = lastMoved;
        while (Environment.TickCount64 < end)
        {
            await Runner.Wait(40, token);
            if (InRange(target, range))
            {
                navmesh.Stop();
                return true;
            }

            if (!navmesh.Running)
                return false;

            var now = Environment.TickCount64;
            if (now - lastCheck < 1000)
                continue;
            var moved = Vector3.Distance(GameActions.Position, last);
            var seconds = (now - lastCheck) / 1000f;
            last = GameActions.Position;
            lastCheck = now;
            if (moved < 1)
            {
                if (now - lastMoved > 2500)
                    return false;
                continue;
            }

            // Learn the real speed, for the comparison with Isle Return.
            lastMoved = now;
            if (GameActions.Mounted && moved / seconds > 5)
                config.MountSpeed = Blend(config.MountSpeed, moved / seconds, 0.02f);
            else if (!GameActions.Mounted && moved / seconds > 3)
                config.FootSpeed = Blend(config.FootSpeed, moved / seconds, 0.02f);
        }

        return false;
    }
}
