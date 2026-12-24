using System;
using UnityEngine;
using UnityEngine.Playables;

namespace Soledad
{
    /// <summary>
    /// The film Timeline of one act (PlayableDirector, Play On Awake off, on a child of Film in Soledad_Main). In Play
    /// mode, when <see cref="Film.playTimelines"/> is on and its act is shown at full weight (the act scene opened next
    /// to Soledad_Main is shown on Play), it plays the director from its start. With <see cref="rideSpline"/> it first
    /// waits for the act to hand its path to the Spline camera, switches the camera to Spline and puts the ride at
    /// <see cref="startDistance"/>, so a ride by speed is in time with the keys and a Recorder render repeats exactly.
    /// The director follows the audio clock (DSP) in a preview, so the picture stays on the sound whatever the frame
    /// rate, and game time when <see cref="Film.record"/> is on (the Recorder steps it one frame at a time).
    /// The first image is already at the Timeline's start, by a cut (see LateUpdate): on the camera keyed at 0 (type,
    /// Spaceship manual position or take), or with <see cref="rideSpline"/> on the Spline camera at the ride's start.
    /// </summary>
    [OSCQuery.DoNotExpose]
    [DefaultExecutionOrder(-50)]        // before the cameras' Update, and LateUpdate before CinemachineBrain's (100)
    public class FilmTimeline : MonoBehaviour
    {
        public PlayableDirector director;
        public ShowController show;
        [Tooltip("Act of this Timeline (1 to 5): it plays once that act is shown.")]
        [Range(1, 5)] public int act = 1;
        public Oxipital.CameraController cameraController;

        [Tooltip("Wait for the act's path, switch the camera to Spline and restart its ride before playing.")]
        public bool rideSpline;
        [Tooltip("Distance along the act's path (m) where the shot starts, for a ride by speed. A Timeline that rides by progress places the camera itself.")]
        public float startDistance;

        [Tooltip("Preview only (a Recorder render ignores it; to have particles there at the start, use the act's own preload): steady frames to wait for before playing, once Oxipital's meshes are loaded, the camera held at the Timeline's start. On the audio clock the loading hitches counted: the preview started 2.5 s in, then skipped 1.6 s when the meshes came.")]
        [Min(0)] public int steadyFrames = 10;
        [Tooltip("Preview only: longest real frame time (s) counted as steady.")]
        [Min(0.01f)] public float steadyFrameTime = 0.1f;

        const double MaxWait = 20.0;        // a machine that never runs steady starts anyway
        const double MaxLoad = 180.0;       // meshes and act content (Hold): longer, a render's frames are slow

        Film _film;
        bool _started, _waiting, _record, _cutPending;
        int _steady;
        double _lastRealTime, _waitStart, _loadStart;

        // ---- Film clock, for act scripts that must repeat exactly (see TryGetClock) ----
        static FilmTimeline s_current;      // the Timeline started last (one plays at a time)
        static bool s_expected;             // Film.playTimelines: a Timeline will play, even if not started yet
        static int s_clockFrame = -1;
        static double s_clock, s_offset;

        // Act content still getting ready (e.g. Act 4's tree being preloaded): the Timeline waits at its start
        static readonly System.Collections.Generic.HashSet<UnityEngine.Object> s_holds = new System.Collections.Generic.HashSet<UnityEngine.Object>();

        /// <summary>Keep the act Timeline at its start (preview and Recorder render) until <see cref="Release"/>.
        /// Call it in OnEnable; the wait never exceeds MaxLoad.</summary>
        public static void Hold(UnityEngine.Object content) => s_holds.Add(content);
        /// <summary>The content that called <see cref="Hold"/> is ready (or gone).</summary>
        public static void Release(UnityEngine.Object content) => s_holds.Remove(content);

        public enum StartState
        {
            None,       // no Timeline will play (live show)
            Pending,    // the act's Timeline has not started yet
            Held,       // at its start, its keys at 0 applied, waiting for the content that called Hold
            Playing     // started
        }

        /// <summary>Where the Timeline of an act is: content that prepares itself with the values keyed at 0 waits
        /// for Held (or None).</summary>
        public static StartState GetStartState(int act)
        {
            if (!s_expected) return StartState.None;
            if (s_current == null || s_current.act != act) return StartState.Pending;
            return s_current._waiting ? StartState.Held : StartState.Playing;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetClock()
        {
            s_holds.Clear();
            s_current = null;
            s_expected = false;
            s_clockFrame = -1;
            s_clock = s_offset = 0;
        }

        /// <summary>
        /// The film clock: the time of the playing act Timeline, so content driven by it is the same at every Play,
        /// whatever the frame rate. False when no Timeline plays (live show, <see cref="Film.playTimelines"/> off):
        /// run on game time then. When a Timeline will play but has not started (act loading, held at 0 while the
        /// meshes load), the clock is 0. A Recorder render reads the director's game time (stepped one frame at a
        /// time: exact); a preview reads the audio-clock time smoothed on the frame time (the director's time moves by
        /// audio buffers of about 20 ms: stepped motion), snapping back if it drifts by more than 0.25 s (a jump).
        /// </summary>
        public static bool TryGetClock(out double time) => TryGetClock(out time, out _);

        /// <summary>The film clock (smoothed, see above) and the director's own time this frame (what the act
        /// controllers receive from the Timeline: schedule against it, place against the smoothed one).</summary>
        public static bool TryGetClock(out double time, out double directorTime)
        {
            var c = s_current;
            if (c == null || c.director == null)
            {
                time = directorTime = 0;
                return s_expected;
            }
            directorTime = c.director.time;
            if (s_clockFrame != Time.frameCount)
            {
                s_clockFrame = Time.frameCount;
                double frame = Time.unscaledTimeAsDouble;
                if (c._waiting || c._record || c.director.state != PlayState.Playing)
                {
                    s_clock = c.director.time;
                    s_offset = s_clock - frame;
                }
                else
                {
                    double error = c.director.time - (frame + s_offset);
                    s_offset += Math.Abs(error) > 0.25 ? error : error * 0.05;
                    s_clock = frame + s_offset;
                }
            }
            time = s_clock;
            return true;
        }

        void Start()
        {
            _film = GetComponentInParent<Film>();
            if (_film != null && _film.playTimelines && Application.isPlaying) s_expected = true;
        }

        void OnDisable()
        {
            if (s_current == this) s_current = null;
        }

        void Update()
        {
            if (_waiting)
            {
                if (Ready())
                {
                    _waiting = false;
                    director.Play();
                }
                return;
            }
            if (_started || _film == null || !_film.playTimelines) return;
            if (show == null || show.ShownAct != act) return;
            if (rideSpline)
            {
                var spline = cameraController != null ? cameraController.splineCamera : null;
                if (spline == null || spline.spline == null) return;      // the act has not handed its path yet
            }
            Play();
        }

        // True once no act content holds the start (Hold) and Oxipital's emitter meshes are loaded (asynchronous at Play; their arrival is a long frame, and the
        // Orb Groups spawned before it sit on the default shape), then in a preview steadyFrames frames in a row took
        // at most steadyFrameTime of real time
        bool Ready()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (!Oxipital.MeshLoader.isLoaded || s_holds.Count > 0)
            {
                if (now - _loadStart > MaxLoad)
                {
                    Debug.LogWarning("FilmTimeline: act " + act + " starts before its content is ready (waited " + MaxLoad + " s).");
                    return true;
                }
                _waitStart = _lastRealTime = now;      // the steady frames are counted once everything is loaded
                _steady = 0;
                return false;
            }
            if (_record || now - _waitStart > MaxWait) return true;
            _steady = now - _lastRealTime <= steadyFrameTime ? _steady + 1 : 0;
            _lastRealTime = now;
            return _steady >= steadyFrames;
        }

        /// <summary>Play the Timeline from its start (ride restarted first with <see cref="rideSpline"/>).</summary>
        public void Play()
        {
            if (director == null) return;
            _started = true;
            s_current = this;
            s_clockFrame = -1;
            if (rideSpline && cameraController != null && cameraController.splineCamera != null)
            {
                var spline = cameraController.splineCamera;
                cameraController.cameraType = Oxipital.CameraController.CameraMovementType.Spline;
                spline.startDistance = startDistance;
                spline.ResetRide();
            }
            // Preview: the Timeline follows the audio clock, so a slow or long frame (act loading, Oxipital meshes)
            // drops images instead of putting the picture behind the sound (game time loses every frame longer than
            // Maximum Allowed Timestep). Recording: game time, which the Recorder steps by exactly one frame.
            _record = _film != null && _film.record;
            director.timeUpdateMode = _record ? DirectorUpdateMode.GameTime : DirectorUpdateMode.DSPClock;
            director.time = 0;
            // The keys at 0 (the Spline camera's progress, offset, look...) applied now: the director itself only
            // evaluates after the Updates, and the camera would place itself this frame from the scene's values
            director.Evaluate();
            _cutPending = true;
            // Held at 0 until Oxipital's meshes are loaded and, in a preview, the frames are steady: the first frames
            // after the act shows are long, and the audio clock counts them. A Recorder render steps game time: it
            // only waits for the meshes.
            _waiting = true;
            _steady = 0;
            _lastRealTime = _waitStart = _loadStart = Time.realtimeSinceStartupAsDouble;
        }

        // The frame the Timeline starts, once the cameras have updated and before Cinemachine places the main camera:
        // the Spline camera at the Timeline's start, shown by a cut. Otherwise the first image came from the camera the
        // brain had picked before Oxipital raised the Spline camera's priority (the Orbital one, at the origin), then an
        // 8 s blend (cameraTransitionDuration) to the path; and the Spline camera rode this frame from the distance
        // the act left at load (see below), so it rides again here (RideNow; its own LateUpdate then skips).
        // Without rideSpline, the same cut onto the camera the Timeline keys at 0 (CutToKeyedCamera).
        void LateUpdate()
        {
            if (!_cutPending) return;
            _cutPending = false;
            if (!rideSpline)
            {
                CutToKeyedCamera();
                return;
            }
            var spline = cameraController != null ? cameraController.splineCamera : null;
            if (spline == null) return;
            // The ride's state again, now that the Timeline's keys are applied: offset (otherwise smoothed from the
            // scene's value), turn rate and look.
            spline.ResetRide();
            // A ride by progress takes its direction of travel from the change of distance. The ride of this frame's
            // Update came from the distance the act left at load (1.7 km on): it read a move backwards and the
            // camera looked behind (progress 0 does not move, so it stayed so), then turned round as the progress
            // rose, a turn the bank took for 900 degrees/s: the camera rolled 60 degrees and took 3 s to level.
            // From just below the start, the first ride reads a move forwards.
            if (spline.useProgress) spline.distance = -1f;
            spline.RideNow();                                                                          // ride now
            var look = spline.GetComponent<SplineCameraLook>();                                       // its keyed look too
            if (look != null) look.Apply();
            var brain = cameraController.cinemachineBrain;
            // No damping: one update with a negative deltaTime puts the camera on the target, so the damped follow
            // and rotation (Rotation Damping 3.9) start from there. PreviousStateIsValid = false was not enough: the
            // components only skip their damping on a negative deltaTime, and the first image was 6 degrees off.
            if (spline.virtualCamera != null)
                spline.virtualCamera.InternalUpdateCameraState(brain != null ? brain.DefaultWorldUp : Vector3.up, -1f);
            // Cinemachine re-sorts a camera's new priority only in that camera's own Update, which may already have run
            // this frame: the brain then still picked the old camera here and blended for 8 s from the next frame on
            // (Act 3 opened rolled over, rising from the origin). Prioritize re-sorts it now.
            if (spline.virtualCamera != null) spline.virtualCamera.Prioritize();
            if (brain != null) brain.ResetState();                                                       // no blend
        }

        // The first image on the camera type keyed at 0 (e.g. Spaceship in manual position), by a cut. Otherwise the
        // brain blended over cameraTransitionDuration (8 s) from the camera the scene was left on (the Spline camera
        // after working on Act 2, kilometres away), and the switch handed that far pose to the incoming camera.
        void CutToKeyedCamera()
        {
            var controller = cameraController;
            if (controller == null) return;
            Oxipital.CameraMovement camera = null;
            switch (controller.cameraType)
            {
                case Oxipital.CameraController.CameraMovementType.Orbital: camera = controller.orbitalCamera; break;
                case Oxipital.CameraController.CameraMovementType.Spaceship: camera = controller.spaceshipCamera; break;
                case Oxipital.CameraController.CameraMovementType.Sensor: camera = controller.sensorCamera; break;
                case Oxipital.CameraController.CameraMovementType.Spline: camera = controller.splineCamera; break;
            }
            if (camera == null) return;
            // The controller switches in its Update: already done this frame when Play came from this Update
            if (!camera.IsActive) controller.SendMessage("Update", SendMessageOptions.DontRequireReceiver);

            // Spaceship: its pose now, not at the next physics step (the switch left it on the previous camera's pose)
            if (camera is Oxipital.SpaceshipMovement ship)
            {
                var body = ship.GetComponent<Rigidbody>();
                var playback = ship.GetComponent<SpaceshipTakePlayback>();
                var t = ship.transform;
                bool place = true;
                if (playback != null && playback.followTransform) { }      // a take keys the Transform itself
                else if (ship.manualControl)
                {
                    t.position = ship.cameraPosition;
                    t.localEulerAngles = ship.cameraRotation;
                }
                else place = false;                                       // free flight: from where it is
                if (place && body != null)
                {
                    body.isKinematic = true;
                    body.position = t.position;                           // a teleport: no interpolation from the old pose
                    body.rotation = t.rotation;
                }
            }

            var brain = controller.cinemachineBrain;
            if (camera.virtualCamera != null)
                camera.virtualCamera.InternalUpdateCameraState(brain != null ? brain.DefaultWorldUp : Vector3.up, -1f);
            if (camera.virtualCamera != null) camera.virtualCamera.Prioritize();      // sorted now, see LateUpdate
            if (brain != null) brain.ResetState();                                                       // no blend
        }
    }
}
