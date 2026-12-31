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
public class JobException(string message) : Exception(message);

/// <summary>The character logged out or left the island. Nothing may go on after this, also not a job that tries something else when a part fails.</summary>
public sealed class LeftIslandException() : JobException("You are no longer on your island.");

/// <summary>Runs one job at a time on the framework thread. Nothing here starts by itself: every job comes from a button.</summary>
public sealed class Runner : IDisposable
{
    private const int LogSize = 200, ReportsKept = 20;
    private readonly string logFile, reportFile;
    private readonly Func<(int Cowries, int Exp)> measure;
    private const int TalkMilliseconds = 300;
    private static long nextTalk;
    private static string lastTalk = string.Empty;
    private bool? answer;
    private readonly Navigator navigator;
    private CancellationTokenSource? cancel;

    /// <param name="measure">The player's cowries and total EXP now. Only called on the island.</param>
    public Runner(Navigator navigator, Func<(int Cowries, int Exp)> measure)
    {
        this.navigator = navigator;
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

    /// <param name="finished">Runs after the job, but not if it was stopped or failed.</param>
    public void Start(string name, Func<CancellationToken, Task> job, Action? finished = null)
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
            var done = false;
            try
            {
                if (!IslandReader.IsOnOwnIsland())
                    throw new JobException("Go to your own island first.");
                // The last job may just have ended, and the character stops a few frames after that.
                if (!await Until(() => !this.navigator.Busy, 2000, token))
                    throw new JobException("Another plugin is already moving your character. Stop it first.");
                before = this.measure();
                await job(token);
                report.EndStep(StepState.Done);
                this.Write("Finished: " + name);
                done = true;
            }
            catch (Exception ex) when (ex is OperationCanceledException || (token.IsCancellationRequested && ex.GetBaseException() is OperationCanceledException))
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
                this.LastError = IslandReader.IsOnOwnIsland() ? "Something went wrong. Details are in /xllog." : new LeftIslandException().Message;
                Plugin.Log.Error(ex, "Job {Name} failed", name);
                this.Say(this.LastError);
                report.EndStep(StepState.Problem);
            }
            finally
            {
                this.navigator.Stop();
                this.Question = null;
                this.Finish(report, before);
                this.Current = null;
            }

            if (done)
                finished?.Invoke();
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

    /// <summary>
    /// Says why there is nothing to do. If that is true for the whole job, the player sees the reason at once and not just that the
    /// job is over, so only call it when nothing was done before.
    /// </summary>
    public void Nothing(string reason)
    {
        this.Say(reason);
        this.Report?.MarkIdle(reason);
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

    /// <summary>A quest is being done, so a scene may take the character off the island for a moment.</summary>
    public static bool ScenesExpected { get; set; }

    /// <summary>Waits a time, and stops the job if the player left the island.</summary>
    public static async Task Wait(int milliseconds, CancellationToken token)
    {
        var end = Environment.TickCount64 + milliseconds;
        do
        {
            await Plugin.Framework.DelayTicks(1, token);
            token.ThrowIfCancellationRequested();
            if (!IslandReader.IsOnOwnIsland() && !(ScenesExpected && GameActions.InScene))
                throw new LeftIslandException();
            ReadOn();
        }
        while (Environment.TickCount64 < end);
    }

    /// <summary>
    /// A mammet can say something before or after its window opens. Nothing goes on until that text box is clicked away.
    /// Every job waits through here, so it cannot get stuck on one.
    /// </summary>
    private static void ReadOn()
    {
        if (SceneSkipper.Answer())
            Plugin.Log.Information("Skipped the scene.");
        if (Environment.TickCount64 < nextTalk || GameActions.ReadOn() is not { } text)
            return;
        nextTalk = Environment.TickCount64 + TalkMilliseconds;
        if (text != lastTalk)
            Plugin.Log.Information("Clicked on: {Text}", text);
        lastTalk = text;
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
        this.navigator.Stop();
        this.navigator.Dispose();
    }
}
