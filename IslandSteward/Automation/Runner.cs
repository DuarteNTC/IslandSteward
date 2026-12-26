using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using IslandSteward.Game;

namespace IslandSteward.Automation;

/// <summary>A job cannot go on. The message is shown to the player.</summary>
public sealed class JobException(string message) : Exception(message);

/// <summary>Runs one job at a time on the framework thread. Nothing here starts by itself: every job comes from a button.</summary>
public sealed class Runner(Navmesh navmesh) : IDisposable
{
    private const int LogSize = 60;
    private CancellationTokenSource? cancel;

    public string? Current { get; private set; }

    public string Status { get; private set; } = string.Empty;

    public string? LastError { get; private set; }

    public List<string> Log { get; } = [];

    public bool Running => this.Current != null;

    public void Start(string name, Func<CancellationToken, Task> job)
    {
        if (this.Running)
            return;
        this.Current = name;
        this.LastError = null;
        this.cancel = new CancellationTokenSource();
        var token = this.cancel.Token;
        this.Say("Started: " + name);

        // Framework.Run keeps every step after an await on the framework thread.
        _ = Plugin.Framework.Run(async () =>
        {
            try
            {
                if (!IslandReader.IsOnOwnIsland())
                    throw new JobException("Go to your own island first.");
                if (navmesh.Running)
                    throw new JobException("Another plugin is already moving your character. Stop it first.");
                await job(token);
                this.Say("Finished: " + name);
            }
            catch (OperationCanceledException)
            {
                this.Say("Stopped.");
            }
            catch (JobException ex)
            {
                this.LastError = ex.Message;
                this.Say("Stopped: " + ex.Message);
            }
            catch (Exception ex)
            {
                this.LastError = "Something went wrong. Details are in /xllog.";
                Plugin.Log.Error(ex, "Job {Name} failed", name);
                this.Say(this.LastError);
            }
            finally
            {
                navmesh.Stop();
                this.Current = null;
            }
        });
    }

    public void Stop() => this.cancel?.Cancel();

    public void Say(string text)
    {
        this.Status = text;
        this.Log.Add($"{DateTime.Now:HH:mm:ss} {text}");
        if (this.Log.Count > LogSize)
            this.Log.RemoveAt(0);
        Plugin.Log.Information("{Text}", text);
    }

    public void Show(string status) => this.Status = status;

    /// <summary>Waits a time, and stops the job if the player left the island.</summary>
    public static async Task Wait(int milliseconds, CancellationToken token)
    {
        var end = Environment.TickCount64 + milliseconds;
        do
        {
            await Plugin.Framework.DelayTicks(1, token);
            token.ThrowIfCancellationRequested();
            if (!IslandReader.IsOnOwnIsland())
                throw new JobException("You are no longer on your island.");
        }
        while (Environment.TickCount64 < end);
    }

    /// <summary>Waits until something is true. Returns false when it takes too long.</summary>
    public static async Task<bool> Until(Func<bool> done, int milliseconds, CancellationToken token)
    {
        var end = Environment.TickCount64 + milliseconds;
        while (!done())
        {
            if (Environment.TickCount64 > end)
                return false;
            await Wait(50, token);
        }

        return true;
    }

    public void Dispose()
    {
        this.Stop();
        navmesh.Stop();
    }
}
