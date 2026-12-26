using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using IslandSteward.Game;

namespace IslandSteward.Automation;

/// <summary>Moves the character: finds a real path each time, uses Isle Return when that is quicker, and reacts when stuck.</summary>
public sealed class Mover(Navmesh navmesh, Runner runner, Configuration config)
{
    private static readonly Vector3 Base = new(-268, 40, 226);

    /// <summary>Goes to a place. False if it cannot be reached.</summary>
    public async Task<bool> GoTo(Vector3 target, float range, bool fly, CancellationToken token)
    {
        if (InRange(target, range))
            return true;
        await this.WaitForMesh(token);
        await this.ReturnIfShorter(target, token);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (attempt == 4 && !await this.IsleReturn(token))
                return false;
            await GetReady(target, attempt == 3, config.Mount, token);

            var goal = navmesh.Nearest(target) ?? target;
            var flying = fly && GameActions.Mounted;
            var path = await navmesh.Find(GameActions.Position, goal, flying).WaitAsync(TimeSpan.FromSeconds(30), token);
            await Runner.Wait(1, token);
            if (path.Count == 0)
                continue;

            navmesh.Follow(path, flying);
            if (await this.Watch(target, range, token))
                return true;

            // Stuck, or the path ended too far away. A jump often frees the character; after that a new path is searched from here.
            navmesh.Stop();
            if (InRange(target, range + 3))
                return true;
            GameActions.General(GameActions.Jump);
            await Runner.Wait(700, token);
        }

        return false;
    }

    public async Task<bool> IsleReturn(CancellationToken token)
    {
        navmesh.Stop();
        if (GameActions.Flying)
        {
            GameActions.General(GameActions.Dismount);
            await Runner.Until(() => !GameActions.Flying, 5000, token);
        }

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
        while (!navmesh.Ready)
        {
            var progress = navmesh.Progress;
            runner.Show(progress >= 0 ? $"vnavmesh is preparing the map: {progress:P0}" : "Waiting for vnavmesh");
            await Runner.Wait(500, token);
        }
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

    private static async Task GetReady(Vector3 target, bool walk, uint mount, CancellationToken token)
    {
        await Runner.Until(() => !GameActions.Busy, 8000, token);
        if (walk && GameActions.Mounted)
        {
            GameActions.General(GameActions.Dismount);
            await Runner.Until(() => !GameActions.Mounted, 5000, token);
        }

        var distance = Vector3.Distance(GameActions.Position, target);
        if (!walk && !GameActions.Mounted && distance > 40 && GameActions.Mount(mount))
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
            await Runner.Wait(100, token);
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
