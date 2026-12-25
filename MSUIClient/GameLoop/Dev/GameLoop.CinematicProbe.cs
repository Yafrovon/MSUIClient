using System.Numerics;
using MSUIClient.World;

namespace MSUIClient;

// Offline proof of the cinematics and of the login screen's movies and pages, without a server.
//
//   MSUI_CINEMATIC_PROBE="play=81"            boots the offline world where the settings file left it and
//                                             flies the CinematicSequences.dbc row; skip=N presses Escape
//                                             after N seconds, shot=N takes a screenshot every N seconds
//   MSUI_CINEMATIC_PROBE="glue=movie"         opens a login screen page: movie, credits, terms
//                                             or notice (what the button says without movie files)
//
// Screenshots go to Screenshots/. The client quits by itself, with a PASS or FAIL line for a cinematic.
public sealed partial class GameLoop
{
    private static readonly string? CinematicProbeSpec =
        Environment.GetEnvironmentVariable("MSUI_CINEMATIC_PROBE");

    private int _cinematicProbeStage;
    private double _cinematicProbeAt, _cinematicProbeShotAt, _cinematicProbeWorst;
    private Vector3 _cinematicProbeBody;
    private (float Yaw, float Distance) _cinematicProbeCamera;
    private bool _cinematicProbeFlew;

    private static string CinematicProbeValue(string key) => (CinematicProbeSpec ?? "")
        .Split(';', StringSplitOptions.TrimEntries)
        .FirstOrDefault(part => part.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))?[(key.Length + 1)..] ?? "";

    private static double CinematicProbeNumber(string key, double fallback) =>
        double.TryParse(CinematicProbeValue(key), System.Globalization.CultureInfo.InvariantCulture,
            out double value) ? value : fallback;

    private void UpdateCinematicProbe(float dt)
    {
        if (CinematicProbeSpec is null || _controller is null) return;
        double now = NowSeconds();
        void Next(int stage) => (_cinematicProbeStage, _cinematicProbeAt, _cinematicProbeShotAt) = (stage, now, now);
        double here = now - _cinematicProbeAt, every = CinematicProbeNumber("shot", 5);
        string glue = CinematicProbeValue("glue");

        switch (_cinematicProbeStage)
        {
            case 0:
                Next(1);
                break;
            case 1 when here > 2 && _gl is not null:
                if (glue.Length > 0)
                {
                    if (glue == "notice") ShowGlueNotice(Engine.UI.GlueMediaLaw.MoviesMissing);
                    else OpenGlueMedia(glue switch
                    {
                        "movie" => GlueMedia.Movie, "credits" => GlueMedia.Credits, _ => GlueMedia.Terms,
                    });
                    Next(10);
                    break;
                }
                EnterOfflineWorld();
                Next(2);
                break;
            case 2 when here > 4 && !_worldLoading && _loadScreen is null && _creatorWorldRequested &&
                        _residentCentre is not null:
                _cinematicProbeBody = _controller.Position;
                _cinematicProbeCamera = (_window.Camera.Yaw, _window.Camera.Distance);
                ReceiveCinematic((uint)CinematicProbeNumber("play", 0));
                Next(3);
                break;
            case 3:
                _cinematicProbeWorst = Math.Max(_cinematicProbeWorst, dt);
                _cinematicProbeFlew |= _cinematic is { CameraFlies: true };
                if (_cinematic is { CameraFlies: true } flying && now - _cinematicProbeShotAt >= every)
                {
                    _cinematicProbeShotAt = now;
                    _screenshotPending = true;
                    Console.WriteLine($"[cinematic-probe] {flying.Phase} clock {flying.Clock:F1} s, eye {_cinematicEye:F0}, " +
                        $"resident [{_residentCentre?.col},{_residentCentre?.row}] camera tile " +
                        $"{TerrainRenderer.TileAt(_cinematicEye.X, _cinematicEye.Y)}");
                }
                if (CinematicProbeNumber("skip", 0) is > 0 and double skip && here > skip) ConsumeCinematicEscape();
                if (_cinematic is not null || _cinematicPending is not null) break;
                bool back = _window.Camera.AuthoredPosition is null &&
                    _residentCentre == TerrainRenderer.TileAt(_controller.Position.X, _controller.Position.Y) &&
                    Vector3.Distance(_controller.Position, _cinematicProbeBody) < 0.5f &&
                    MathF.Abs(_window.Camera.Yaw - _cinematicProbeCamera.Yaw) < 0.01f &&
                    MathF.Abs(_window.Camera.Distance - _cinematicProbeCamera.Distance) < 0.01f;
                Console.WriteLine($"[cinematic-probe] {(back && _cinematicProbeFlew ? "PASS" : "FAIL")}: flew " +
                    $"{_cinematicProbeFlew}, back at the character {back}, {here:F1} s, worst frame " +
                    $"{_cinematicProbeWorst * 1000:F0} ms");
                _screenshotPending = true;
                Next(20);
                break;
            case 10:
                if (now - _cinematicProbeShotAt >= every)
                {
                    _cinematicProbeShotAt = now;
                    _screenshotPending = true;
                    if (_glueMedia == GlueMedia.Terms) _glueScroll += 400f;
                }
                if (CinematicProbeNumber("next", 0) is > 0 and double next && here > next && _movieQueue.Count > 0 &&
                    GlueMovieOpen) NextGlueMovie();
                if (here <= CinematicProbeNumber("skip", 20) && _glueMedia != GlueMedia.None) break;
                Console.WriteLine($"[cinematic-probe] {glue}: open {_glueMedia}, {_glueNotice}");
                CloseGlueMedia();
                Next(20);
                break;
            case 20 when here > 1:
                _quitRequested = true;
                break;
        }
    }
}
