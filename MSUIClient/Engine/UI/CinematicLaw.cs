using System.Numerics;

namespace MSUIClient.Engine.UI;

/// <summary>Everything that decides whether an in-world cinematic may run, read once a frame.</summary>
public readonly record struct CinematicSituation(
    bool InWorld, bool Creator, bool CommandView, bool DrivingAnotherBody, bool Automated,
    bool OtherViewOpen, bool InCombat, bool LoggingOut, bool CarriedByServer);

/// <summary>What the player must do this frame.</summary>
public enum CinematicEvent
{
    None,
    /// <summary>A shot is on screen now: start its narration and name it to the server.</summary>
    ShotShown,
    /// <summary>The flight is over or was skipped: stop the narration and tell the server.</summary>
    Ended,
    /// <summary>The world round the character did not come back in time: load it.</summary>
    ReloadBody,
}

public enum CinematicPhase { LeavingBody, Waiting, Playing, Ending, Returning, Arriving, Done }

/// <summary>
/// The rules of 1.12's in-world cinematics (SMSG_TRIGGER_CINEMATIC): when one may start, what ends it,
/// the picture's bars and its turn about the line of sight.
/// </summary>
public static class CinematicLaw
{
    /// <summary>The quarter second to or from black at a cinematic's start, cuts and end.</summary>
    public const float FadeSeconds = 0.25f;
    /// <summary>A cut further than this stays black until the world is there.</summary>
    public const float FarCutYards = 30f;
    /// <summary>The longest black for a world that does not finish loading.</summary>
    public const double WorldWaitSeconds = 8.0;
    /// <summary>The character moved this far during the flight: the server placed them elsewhere.</summary>
    public const float MovedYards = 10f;

    /// <summary>The sound producer name; the mixer gives it no category of its own.</summary>
    public const string NarrationCategory = "cinematic";

    /// <summary>Why a cinematic may not start or go on, or null. The server is told it is over either
    /// way, so its view never stays behind.</summary>
    public static string? Refusal(in CinematicSituation now) =>
        !now.InWorld ? "not in the world"
        : now.Creator ? "Creator mode"
        : now.CommandView ? "Command View"
        : now.DrivingAnotherBody ? "driving another body"
        : now.Automated ? "automated run"
        : now.OtherViewOpen ? "another view is open"
        : now.LoggingOut ? "logging out"
        : now.InCombat ? "in combat"
        : now.CarriedByServer ? "on a ride"
        : null;

    /// <summary>The environment names of the scripted runs (MSUI_*_PROBE and their kin). A setting such
    /// as MSUI_SETTINGS_PATH or MSUI_AUDIO_OFF does not make a run automated.</summary>
    public static bool IsAutomationVariable(string name)
    {
        if (!name.StartsWith("MSUI_", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (string mark in (string[])["PROBE", "STUDIO", "SHOWCASE", "SCRIPT", "PREVIEW", "LESSON",
                     "TABLETOP", "COMPOSITE"])
            if (name.Contains(mark, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>One black bar's height: the picture is twice as wide as high, but a bar never takes more
    /// than a sixth of the window.</summary>
    public static float BarHeight(float width, float height) =>
        MathF.Max(0f, MathF.Min((height - MathF.Min(width * 0.5f, height)) * 0.5f, height / 6f));

    /// <summary>The camera's up for a roll about its line of sight.</summary>
    public static Vector3 Up(Vector3 eye, Vector3 target, float roll)
    {
        Vector3 forward = target - eye;
        return MathF.Abs(MathF.IEEERemainder(roll, MathF.Tau)) < 1e-5f || forward.LengthSquared() < 1e-8f
            ? Vector3.UnitZ
            : Vector3.Transform(Vector3.UnitZ,
                Quaternion.CreateFromAxisAngle(Vector3.Normalize(forward), roll));
    }

    /// <summary>The longest a cinematic can take, however the world loads: past it, it is ended.</summary>
    public static double LongestSeconds(IReadOnlyList<double> shots) =>
        shots.Sum() + (shots.Count + 1) * (WorldWaitSeconds + 2 * FadeSeconds) + 5.0;
}

/// <summary>
/// One running cinematic, without a world: the phases, the clock and the black curtain. It always ends:
/// every wait has a limit and <see cref="CinematicLaw.LongestSeconds"/> bounds the whole.
/// </summary>
public sealed class CinematicPlayer
{
    private readonly double[] _shots;
    private readonly double _limit;
    private double _phaseSeconds, _total;
    private float _endingFrom;

    public CinematicPlayer(IReadOnlyList<double> shotSeconds)
    {
        if (shotSeconds.Count == 0) throw new ArgumentException("a cinematic has at least one shot");
        _shots = [.. shotSeconds];
        _limit = CinematicLaw.LongestSeconds(_shots);
    }

    public CinematicPhase Phase { get; private set; } = CinematicPhase.LeavingBody;
    public int Shot { get; private set; }
    /// <summary>Seconds into the shot. It stands still while the picture is black for loading.</summary>
    public double Clock { get; private set; }
    /// <summary>0 is a clear picture, 1 is black.</summary>
    public float Curtain { get; private set; }

    /// <summary>The camera and the streamed world follow the flight.</summary>
    public bool CameraFlies => Phase is CinematicPhase.Waiting or CinematicPhase.Playing or
        CinematicPhase.Ending;
    /// <summary>The character stands still, and keys do nothing but Escape and the screenshot.</summary>
    public bool HoldsBody => Phase is not (CinematicPhase.Arriving or CinematicPhase.Done);
    public bool Done => Phase == CinematicPhase.Done;

    /// <summary>One frame.</summary>
    /// <param name="dt">Real seconds since the last one.</param>
    /// <param name="cutYards">How far the shot's first eye is from the view it replaces.</param>
    /// <param name="worldReady">The world is loaded where the camera is: at the shot's eye while it
    /// waits, at the character on the way back.</param>
    public CinematicEvent Advance(double dt, float cutYards, bool worldReady)
    {
        dt = Math.Max(dt, 0);
        _phaseSeconds += dt;
        _total += dt;
        if (_total > _limit && Phase is (CinematicPhase.Waiting or CinematicPhase.Playing)) return Return();
        float fade = Math.Clamp((float)(_phaseSeconds / CinematicLaw.FadeSeconds), 0f, 1f);
        switch (Phase)
        {
            case CinematicPhase.LeavingBody:
                Curtain = fade;
                if (fade >= 1f) Enter(CinematicPhase.Waiting);
                break;
            case CinematicPhase.Waiting:
                Curtain = 1f;
                if (cutYards > CinematicLaw.FarCutYards && !worldReady &&
                    _phaseSeconds < CinematicLaw.WorldWaitSeconds) break;
                Clock = 0;
                Enter(CinematicPhase.Playing);
                return CinematicEvent.ShotShown;
            case CinematicPhase.Playing:
                Clock = Math.Min(Clock + dt, _shots[Shot]);
                Curtain = Math.Max(1f - fade, Math.Clamp(
                    1f - (float)((_shots[Shot] - Clock) / CinematicLaw.FadeSeconds), 0f, 1f));
                if (Clock < _shots[Shot]) break;
                if (Shot + 1 >= _shots.Length) return Return();
                Shot++;
                Clock = 0;
                Curtain = 1f;
                Enter(CinematicPhase.Waiting);
                break;
            case CinematicPhase.Ending:
                Curtain = Math.Max(_endingFrom, fade);
                if (fade >= 1f || Curtain >= 1f) Back();
                break;
            case CinematicPhase.Returning:
                Curtain = 1f;
                if (worldReady) Enter(CinematicPhase.Arriving);
                else if (_phaseSeconds >= CinematicLaw.WorldWaitSeconds)
                {
                    Enter(CinematicPhase.Done);
                    Curtain = 0f;
                    return CinematicEvent.ReloadBody;
                }
                break;
            case CinematicPhase.Arriving:
                Curtain = 1f - fade;
                if (fade >= 1f) Enter(CinematicPhase.Done);
                break;
        }
        return CinematicEvent.None;
    }

    /// <summary>Escape: fade out from where it is. False once it is already on its way back.</summary>
    public bool Skip()
    {
        if (Phase is not (CinematicPhase.LeavingBody or CinematicPhase.Waiting or CinematicPhase.Playing))
            return false;
        _endingFrom = Curtain;
        bool atBody = Phase == CinematicPhase.LeavingBody;
        Enter(atBody ? CinematicPhase.Returning : CinematicPhase.Ending);
        return true;
    }

    /// <summary>Cut straight back to the character. True when it had not ended yet.</summary>
    public bool Abort()
    {
        if (Phase is CinematicPhase.Returning or CinematicPhase.Arriving or CinematicPhase.Done) return false;
        Back();
        return true;
    }

    private CinematicEvent Return()
    {
        Back();
        return CinematicEvent.Ended;
    }

    private void Back()
    {
        Curtain = 1f;
        Enter(CinematicPhase.Returning);
    }

    private void Enter(CinematicPhase phase) => (Phase, _phaseSeconds) = (phase, 0);
}
