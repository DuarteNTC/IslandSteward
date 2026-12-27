namespace IslandSteward.Planning;

/// <summary>
/// Tells when the crafts in the agenda window belong to the day it shows. The game changes the number of the day at once, but the server
/// answers one request at a time, each a third of a second or more later. An answer for an earlier day then fills the window under the new day.
/// Every answer draws the window again, so the answers can be counted. Times are in milliseconds.
/// </summary>
public sealed class AgendaWatch
{
    /// <summary>Longer than any answer took so far (0.6 s). After this long without one, none is on its way.</summary>
    public const int Quiet = 1000;

    private int day = -1, expected, answers;
    private long lastChange;

    /// <summary>The window was drawn again.</summary>
    public void Drawn(long now)
    {
        this.answers++;
        this.lastChange = now;
    }

    /// <summary>
    /// Another day is about to be asked for, and nothing else is on its way. The game asks twice when the day is in the other week.
    /// </summary>
    public void Ask(int newDay, int shownDay, long now)
    {
        this.expected = newDay / 7 == shownDay / 7 ? 1 : 2;
        this.day = newDay;
        this.answers = 0;
        this.lastChange = now;
    }

    /// <summary>Something was asked for that is not counted, such as adding a craft.</summary>
    public void Disturb(long now)
    {
        this.expected = 0;
        this.lastChange = now;
    }

    public bool IsQuiet(long now) => now - this.lastChange >= Quiet;

    /// <summary>True if the crafts of this day are there.</summary>
    /// <param name="shownDay">The day the game is set to.</param>
    /// <param name="windowDay">The day the window was last drawn for.</param>
    public bool HasArrived(int shownDay, int windowDay, long now)
    {
        if (shownDay != this.day)
        {
            // The player picked another day.
            this.day = shownDay;
            this.Disturb(now);
        }

        return windowDay == shownDay && ((this.expected > 0 && this.answers >= this.expected) || this.IsQuiet(now));
    }
}
