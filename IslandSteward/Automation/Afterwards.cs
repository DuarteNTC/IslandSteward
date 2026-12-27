using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using IslandSteward.Game;
using IslandSteward.Planning;

namespace IslandSteward.Automation;

/// <summary>Logs out, closes the game or turns the PC off as soon as farming is over. The player chose that beforehand, so nothing asks again.</summary>
public sealed class Afterwards(Action<string> say) : IDisposable
{
    private const int MostSecondsToClose = 60;
    private CancellationTokenSource? cancel;
    private Process? powerOff;

    public void Begin(FarmAfter what)
    {
        this.Cancel();
        if (what == FarmAfter.Nothing)
            return;
        this.cancel = new CancellationTokenSource();
        var token = this.cancel.Token;
        _ = Plugin.Framework.Run(async () =>
        {
            try
            {
                await this.Run(what, token);
            }
            catch (OperationCanceledException)
            {
                // The player stopped it or started something else.
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "Could not do {What}", what);
                say("Something went wrong after farming. Details are in /xllog.");
            }
        });
    }

    /// <summary>Also calls off a shutdown that still waits for the game to close.</summary>
    public void Cancel()
    {
        this.cancel?.Cancel();
        if (this.powerOff is { HasExited: false } waiting)
        {
            waiting.Kill();
            say("The PC stays on.");
        }

        this.powerOff = null;
    }

    /// <summary>The plugin also ends when the game closes, so a waiting shutdown goes on.</summary>
    public void Dispose() => this.cancel?.Cancel();

    private async Task Run(FarmAfter what, CancellationToken token)
    {
        say(what switch { FarmAfter.LogOut => "Logging out.", FarmAfter.CloseGame => "Closing the game.", _ => "Closing the game and shutting down the PC." });

        // This plugin ends with the game, so something outside of it waits for the game to close.
        if (what == FarmAfter.ShutDown)
            this.powerOff = PowerOff.RunAfter(Environment.ProcessId, MostSecondsToClose, PowerOff.Command);
        if (!await this.Leave(what != FarmAfter.LogOut, token))
            say(what == FarmAfter.LogOut ? "The game did not log out." : "The game did not close.");
    }

    /// <summary>Uses the game's own menu entry and says yes to its question.</summary>
    private async Task<bool> Leave(bool closeGame, CancellationToken token)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await Until(() => !GameActions.Busy, 5000, token);
            if (!GameActions.AsksToLeave(closeGame))
                GameActions.AskToLeave(closeGame);
            if (!await Until(() => GameActions.AsksToLeave(closeGame), 3000, token))
                continue;
            await Until(() => false, 100, token);
            GameActions.Callback("SelectYesno", true, 0);
            if (await Until(() => Plugin.Condition[ConditionFlag.LoggingOut] || !Plugin.ClientState.IsLoggedIn, 5000, token))
                return true;
        }

        return false;
    }

    private static async Task<bool> Until(Func<bool> done, int milliseconds, CancellationToken token)
    {
        var end = Environment.TickCount64 + milliseconds;
        while (!done())
        {
            if (Environment.TickCount64 > end)
                return false;
            await Plugin.Framework.DelayTicks(1, token);
        }

        return true;
    }
}
