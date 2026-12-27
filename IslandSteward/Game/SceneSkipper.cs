using System;
using Dalamud;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;

namespace IslandSteward.Game;

/// <summary>
/// Skips the scene that plays when a building is finished, the way Escape and "Yes" would. The game's own checks stay in place,
/// so a scene that it does not let anyone skip plays to its end. The way to do it comes from ECommons (AutoCutsceneSkipper).
/// </summary>
public static unsafe class SceneSkipper
{
    /// <summary>Runs every frame of a scene and looks whether the player wants to skip it.</summary>
    private const string InputSignature = "48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC 40 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 44 24 ?? 80 79 29 00";

    /// <summary>The place in it that goes on if the key for skipping is pressed: "jump if pressed".</summary>
    private const string KeySignature = "75 11 BA ?? ?? ?? ?? 48 8B CF E8 ?? ?? ?? ?? 84 C0 74 4C";

    private const byte JumpIfPressed = 0x75, JumpAlways = 0xEB;
    private const int CanSkipOffset = 0x38, MaxDistance = 0x200, AnswerPause = 500;

    private static Hook<HandleInput>? hook;
    private static nint keyCheck;
    private static bool searched;
    private static long nextAnswer;

    private delegate byte HandleInput(nint scene, float seconds);

    /// <summary>From now on scenes are skipped, until Stop. If the game has changed too much for it, they just play.</summary>
    public static void Start()
    {
        if (!searched)
            Find();
        hook?.Enable();
    }

    public static void Stop() => hook?.Disable();

    public static void Dispose()
    {
        hook?.Dispose();
        hook = null;
        searched = false;
    }

    /// <summary>Says yes to "Skip cutscene?". True if it did.</summary>
    public static bool Answer()
    {
        if (hook is not { IsEnabled: true } || Environment.TickCount64 < nextAnswer || !Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent] || !GameActions.AsksToSkipScene)
            return false;
        nextAnswer = Environment.TickCount64 + AnswerPause;
        return GameActions.Callback("SelectString", true, 0);
    }

    private static void Find()
    {
        searched = true;
        if (!Plugin.SigScanner.TryScanText(InputSignature, out var input) || !Plugin.SigScanner.TryScanText(KeySignature, out keyCheck)
            || keyCheck < input || keyCheck > input + MaxDistance)
        {
            Plugin.Log.Warning("Could not find how the game skips scenes, so they are not skipped");
            return;
        }

        hook = Plugin.Interop.HookFromAddress<HandleInput>(input, OnInput);
    }

    private static byte OnInput(nint scene, float seconds)
    {
        // Another plugin may do the same thing at this moment. Then the byte is not the usual one, and nothing is to be done here.
        var skip = Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent] && *(nint*)(scene + CanSkipOffset) != 0 && *(byte*)keyCheck == JumpIfPressed;
        if (!skip || !SafeMemory.WriteBytes(keyCheck, [JumpAlways]))
            return hook!.Original(scene, seconds);
        try
        {
            return hook!.Original(scene, seconds);
        }
        finally
        {
            SafeMemory.WriteBytes(keyCheck, [JumpIfPressed]);
        }
    }
}
