using System;
using System.Collections.Generic;
using System.Linq;

namespace IslandSteward.Planning;

public enum StepState { Waiting, Running, Done, Problem, Stopped }

public sealed class StepReport
{
    public string Name { get; set; } = string.Empty;

    public StepState State { get; set; }

    public List<string> Lines { get; set; } = [];
}

/// <summary>What one job did, step by step. Saved, so the player can read it later.</summary>
public sealed class JobReport
{
    private const int MaxLines = 60;

    public string Name { get; set; } = string.Empty;

    public DateTime Start { get; set; }

    public DateTime? End { get; set; }

    public List<StepReport> Steps { get; set; } = [];

    /// <summary>Change since the start. Null if it could not be measured, for example after leaving the island.</summary>
    public int? Cowries { get; set; }

    public int? Exp { get; set; }

    public int Problems => this.Steps.Count(s => s.State == StepState.Problem);

    public bool Stopped => this.Steps.Any(s => s.State == StepState.Stopped);

    private StepReport? Current => this.Steps.Find(s => s.State == StepState.Running);

    /// <summary>Replaces the steps by the parts of the job. Nothing has been done before that.</summary>
    public void Plan(IEnumerable<string> names) => this.Steps = [.. names.Select(n => new StepReport { Name = n })];

    public void Begin(int step) => this.Steps[step].State = StepState.Running;

    public void Add(string line)
    {
        if (this.Current is { } step && step.Lines.Count < MaxLines)
            step.Lines.Add(line);
    }

    /// <summary>Ends the current step. A step that is over already is left as it is.</summary>
    public void EndStep(StepState state)
    {
        if (this.Current is { } step)
            step.State = state;
    }

    /// <summary>One line: how it went, how long it took, and what it cost and earned.</summary>
    public string Summary()
    {
        var parts = new List<string>();
        if (this.Steps.Count > 1)
            parts.Add($"{this.Steps.Count(s => s.State == StepState.Done)} of {this.Steps.Count} steps done");
        if (this.Problems > 0)
            parts.Add(this.Problems == 1 ? "1 problem" : $"{this.Problems} problems");
        if (this.Stopped)
            parts.Add("stopped");
        if (this.End is { } end)
            parts.Add(end - this.Start is { TotalSeconds: < 90 } t ? $"{t.TotalSeconds:0} s" : $"{(end - this.Start).TotalMinutes:0} min");
        if (this.Cowries is { } c and not 0)
            parts.Add(c < 0 ? $"{-c:N0} cowries spent" : $"{c:N0} cowries earned");
        if (this.Exp is > 0)
            parts.Add($"{this.Exp:N0} EXP earned");
        return string.Join(", ", parts);
    }
}
