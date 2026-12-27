using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using IslandSteward.Game;
using IslandSteward.Planning;

namespace IslandSteward.Automation;

/// <summary>A job cannot go on. The message is shown to the player.</summary>
public sealed class JobException(string message) : Exception(message);

/// <summary>Runs one job at a time on the framework thread. Nothing here starts by itself: every job comes from a button.</summary>
public sealed class Runner : IDisposable
{
    private const int LogSize = 200, ReportsKept = 20;
    private readonly string logFile, reportFile;
    private readonly Func<(int Cowries, int Exp)> measure;
    private bool? answer;
    private readonly Navmesh navmesh;
    private CancellationTokenSource? cancel;

    /// <param name="measure">The player's cowries and total EXP now. Only called on the island.</param>
    public Runner(Navmesh navmesh, Func<(int Cowries, int Exp)> measure)
    {
        this.navmesh = navmesh;
        this.measure = measure;
        this.reportFile = Path.Combine(Plugin.PluginInterface.ConfigDirectory.FullName, "runs.json");
        this.LoadReports();
        this.logFile = Path.Combine(Plugin.PluginInterface.ConfigDirectory.FullName, "history.txt");
        if (!File.Exists(this.logFile))
            return;

        // The file only grows while playing, so it is cut back to its last lines here.
        this.Log.AddRange(File.ReadLines(this.logFile).TakeLast(LogSize));
        File.WriteAllLines(this.logFile, this.Log);
    }

    public string? Current { get; private set; }

    public string Status { get; private set; } = string.Empty;

    public string? LastError { get; private set; }

    public List<string> Log { get; } = [];

    public bool Running => this.Current != null;

    /// <summary>What the jobs did, the newest first. The first one can still be running.</summary>
    public List<JobReport> Reports { get; private set; } = [];

    /// <summary>The last job is over, and the player has not looked at its report yet.</summary>
    public bool NewReport { get; private set; }

    /// <summary>The job waits until the player answers this.</summary>
    public SpendQuestion? Question { get; private set; }

    private JobReport? Report => this.Running ? this.Reports.FirstOrDefault() : null;

    public void Start(string name, Func<CancellationToken, Task> job)
    {
        if (this.Running)
            return;
        this.Current = name;
        this.LastError = null;
        this.cancel = new CancellationTokenSource();
        var token = this.cancel.Token;
        this.NewReport = false;
        this.Write("Started: " + name);
        var report = new JobReport { Name = name, Start = DateTime.Now };
        report.Plan([name]);
        report.Begin(0);
        this.Reports.Insert(0, report);
        if (this.Reports.Count > ReportsKept)
            this.Reports.RemoveAt(this.Reports.Count - 1);

        // Framework.Run keeps every step after an await on the framework thread.
        _ = Plugin.Framework.Run(async () =>
        {
            (int Cowries, int Exp)? before = null;
            try
            {
                if (!IslandReader.IsOnOwnIsland())
                    throw new JobException("Go to your own island first.");
                if (this.navmesh.Running)
                    throw new JobException("Another plugin is already moving your character. Stop it first.");
                before = this.measure();
                await job(token);
                report.EndStep(StepState.Done);
                this.Write("Finished: " + name);
            }
            catch (OperationCanceledException)
            {
                report.EndStep(StepState.Stopped);
                this.Write("Stopped.");
            }
            catch (JobException ex)
            {
                this.LastError = ex.Message;
                report.Add(ex.Message);
                report.EndStep(StepState.Problem);
                this.Write("Stopped: " + ex.Message);
            }
            catch (Exception ex)
            {
                this.LastError = "Something went wrong. Details are in /xllog.";
                Plugin.Log.Error(ex, "Job {Name} failed", name);
                this.Say(this.LastError);
                report.EndStep(StepState.Problem);
            }
            finally
            {
                this.navmesh.Stop();
                this.Question = null;
                this.Finish(report, before);
                this.Current = null;
            }
        });
    }

    public void Stop() => this.cancel?.Cancel();

    /// <summary>The player has seen how the last job ended.</summary>
    public void Dismiss()
    {
        this.LastError = null;
        this.NewReport = false;
    }

    /// <summary>Says something that also goes into the report of the job.</summary>
    public void Say(string text)
    {
        this.Report?.Add(text);
        this.Write(text);
    }

    /// <summary>Tells the report which parts the job has.</summary>
    public void PlanSteps(IEnumerable<string> names) => this.Report?.Plan(names);

    public void BeginStep(int step, int count, string name)
    {
        this.Report?.Begin(step);
        this.Write($"Step {step + 1} of {count}: {name}");
    }

    public void EndStep() => this.Report?.EndStep(StepState.Done);

    public void FailStep(string name, string problem)
    {
        this.Report?.Add(problem);
        this.Report?.EndStep(StepState.Problem);
        this.Write($"{name}: {problem}");
    }

    /// <summary>Shows a question and waits for the answer, however long it takes. Stop and leaving the island end the wait.</summary>
    public async Task<bool> Ask(SpendQuestion question, CancellationToken token)
    {
        this.answer = null;
        this.Question = question;
        this.Show("Waiting for your answer");
        try
        {
            while (this.answer == null)
                await Wait(50, token);
            return this.answer == true;
        }
        finally
        {
            this.Question = null;
        }
    }

    public void Answer(bool yes) => this.answer = yes;

    private void Write(string text)
    {
        this.Status = text;
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text.Replace('\n', ' ')}";
        this.Log.Add(line);
        if (this.Log.Count > LogSize)
            this.Log.RemoveAt(0);
        Plugin.Log.Information("{Text}", text);
        try
        {
            Plugin.PluginInterface.ConfigDirectory.Create();
            File.AppendAllText(this.logFile, line + Environment.NewLine);
        }
        catch (IOException ex)
        {
            Plugin.Log.Warning(ex, "Could not save the history");
        }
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

    private void Finish(JobReport report, (int Cowries, int Exp)? before)
    {
        report.End = DateTime.Now;
        try
        {
            if (before is { } start && IslandReader.IsOnOwnIsland())
            {
                var now = this.measure();
                report.Cowries = now.Cowries - start.Cowries;
                report.Exp = now.Exp - start.Exp;
            }

            this.NewReport = true;
            Plugin.PluginInterface.ConfigDirectory.Create();
            File.WriteAllText(this.reportFile, JsonSerializer.Serialize(this.Reports));
        }
        catch (Exception ex)
        {
            // A report must never keep the job from ending.
            Plugin.Log.Warning(ex, "Could not complete the report");
        }
    }

    private void LoadReports()
    {
        try
        {
            if (File.Exists(this.reportFile))
                this.Reports = JsonSerializer.Deserialize<List<JobReport>>(File.ReadAllText(this.reportFile)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Plugin.Log.Warning(ex, "Could not read the old reports");
        }
    }

    public void Dispose()
    {
        this.Stop();
        this.navmesh.Stop();
    }
}
