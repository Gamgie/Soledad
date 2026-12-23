using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Soledad
{
    /// <summary>
    /// The film's switches, on the Film object of Soledad_Main (outside Root Scene: not in Chataigne), parent of the
    /// five act Timelines (<see cref="FilmTimeline"/>).
    ///
    /// <see cref="format"/> is the output of the whole project, show included: Flat (16:9, main camera) or Dome
    /// (Oxipital's <c>CameraProjection</c> on Main Camera switches mode and renders the DomeMaster in Play, with the projection
    /// chosen for the shown act in <see cref="domeProjections"/>; its size, tilt and warp height are set on that
    /// component, <see cref="DomeOutput"/> hands its image to the Recorder and the Game view). In every act Timeline it
    /// mutes the camera group of the other format ("Camera 16:9" / "Camera Dome"): the camera can be keyed apart for
    /// each format while the act's own tracks (group "Show") are shared.
    ///
    /// <see cref="record"/> unmutes the Recorder track of each camera group: Play then renders the shown act's
    /// Timeline to image sequences. Off, Play is a preview and nothing is written. It is an armed record button: when
    /// a Play session that had it on stops, it turns itself off (FilmRecordDisarm, editor), so the next Play cannot
    /// overwrite the frames just rendered; scenes are always saved with it off.
    ///
    /// A <see cref="TakeRecorder"/> whose group is a camera group follows <see cref="format"/>: its takes go into the
    /// camera group of the format in use.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-1000)]      // before the cameras, so the first frame is already in the right format
    [OSCQuery.DoNotExpose]
    public class Film : MonoBehaviour
    {
        public enum Format { Flat, Dome }

        public const string FlatCameraGroup = "Camera 16:9";
        public const string DomeCameraGroup = "Camera Dome";
        public const string ShowGroup = "Show";

        [Tooltip("Output format of the project (show and film): Flat 16:9 or Dome (Oxipital's camera projection, in Play mode).")]
        public Format format = Format.Flat;
        [Tooltip("Play mode plays the Timeline of the shown act (open the act scene next to Soledad_Main). Off for the live show.")]
        public bool playTimelines = true;
        [Tooltip("Armed record: unmutes the Recorder tracks, Play renders the shown act's Timeline. Turns itself off when Play stops. Off: preview only.")]
        public bool record;

        public Oxipital.CameraController cameraController;
        [Tooltip("Dome format: projection of each act (1 to 5). Dome180 = true fisheye, five renders (one exposure for all, see DomeOutput). DomeWarp = one render warped: an approximation, only the central 118 degrees enlarged to fill the dome.")]
        public Oxipital.CameraProjection.ProjectionMode[] domeProjections =
        {
            Oxipital.CameraProjection.ProjectionMode.Dome180,
            Oxipital.CameraProjection.ProjectionMode.Dome180,
            Oxipital.CameraProjection.ProjectionMode.Dome180,
            Oxipital.CameraProjection.ProjectionMode.Dome180,
            Oxipital.CameraProjection.ProjectionMode.DomeWarp,
        };

        [Tooltip("Dome format, acts on Dome180 / Dome210 (1 to 5): keep the act's bloom. Each of the five renders blooms on its own, so the glow of a strong light (Act 4's sun) stops at the border of its render and draws its shape. Off = one bloom on the finished dome image instead (DomeOutput), without borders.")]
        public bool[] domeBloom = { true, false, true, false, true };

        /// <summary>False when the shown act's dome image is made of several renders and gets one bloom for the whole image instead of the renders' own.</summary>
        public bool KeepBloom
        {
            get
            {
                if (_show == null) return true;
                return ActIndex >= domeBloom.Length || domeBloom[ActIndex];
            }
        }

        /// <summary>The shown act, from 0 (Act 1 when none is shown).</summary>
        public int ActIndex => Mathf.Max(_show != null ? _show.act : 1, 1) - 1;

        /// <summary>Oxipital's projection on the main camera (null if there is none).</summary>
        public Oxipital.CameraProjection Projection
        {
            get
            {
                if (_projection == null && cameraController != null && cameraController.camera != null)
                    _projection = cameraController.camera.GetComponent<Oxipital.CameraProjection>();
                return _projection;
            }
        }

        Oxipital.CameraProjection _projection;
        Oxipital.CameraProjection.ProjectionMode _applied;
        bool _hasApplied;
        ShowController _show;

        static bool IsDome(Oxipital.CameraProjection.ProjectionMode mode) =>
            mode == Oxipital.CameraProjection.ProjectionMode.Dome180 ||
            mode == Oxipital.CameraProjection.ProjectionMode.Dome210 ||
            mode == Oxipital.CameraProjection.ProjectionMode.DomeWarp;

        void Awake() => Apply();

        void Update()
        {
            if (Application.isPlaying) ApplyProjection();
        }

        // The projection itself only renders in Play mode; its mode is also set in edit mode, so Main Camera shows the
        // format chosen. Written when the wanted mode changes, not every frame: in Play a mode set from Chataigne or the
        // Inspector stays until the act or the format changes. Flat only takes a dome mode off: other projections
        // (equirectangular for VR...) can be used with it.
        void ApplyProjection()
        {
            var projection = Projection;
            if (projection == null) return;
            var mode = Oxipital.CameraProjection.ProjectionMode.Standard;
            if (format == Format.Dome)
            {
                if (_show == null) _show = FindFirstObjectByType<ShowController>();
                int index = ActIndex;
                mode = index < domeProjections.Length ? domeProjections[index] : Oxipital.CameraProjection.ProjectionMode.Dome180;
            }
            if (_hasApplied && mode == _applied) return;
            _hasApplied = Application.isPlaying;
            _applied = mode;
            if (projection.mode == mode || (format == Format.Flat && !IsDome(projection.mode))) return;
            projection.mode = mode;
            MarkDirty(projection);
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) Apply(); };
        }
#endif

        /// <summary>Applies the format and the record switch to the cameras and to every act Timeline.</summary>
        public void Apply()
        {
            bool dome = format == Format.Dome;
            if (cameraController != null)
            {
                // The former Dome Tools rig is gone: the main camera stays on, the projection switches it off itself
                if (cameraController.isFullDome)
                {
                    cameraController.isFullDome = false;
                    MarkDirty(cameraController);
                }
                var camera = cameraController.camera;
                if (camera != null && !camera.enabled && (Projection == null || !Projection.IsActive))
                {
                    camera.enabled = true;
                    MarkDirty(camera);
                }
            }
            ApplyProjection();

            foreach (var timeline in GetComponentsInChildren<FilmTimeline>(true))
                ApplyTo(timeline.director, dome);

            // Take recorders writing into a camera group follow the format
            string cameraGroup = dome ? DomeCameraGroup : FlatCameraGroup;
            foreach (var recorder in FindObjectsByType<TakeRecorder>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if ((recorder.timelineGroup == FlatCameraGroup || recorder.timelineGroup == DomeCameraGroup) && recorder.timelineGroup != cameraGroup)
                {
                    recorder.timelineGroup = cameraGroup;
                    MarkDirty(recorder);
                }
        }

        void ApplyTo(PlayableDirector director, bool dome)
        {
            var asset = director != null ? director.playableAsset as TimelineAsset : null;
            if (asset == null) return;

            bool changed = false;
            foreach (var track in asset.GetRootTracks())
            {
                if (!(track is GroupTrack)) continue;
                bool isFlat = track.name == FlatCameraGroup, isDome = track.name == DomeCameraGroup;
                if (!isFlat && !isDome) continue;
                changed |= SetMuted(track, isFlat ? dome : !dome);
                foreach (var child in track.GetChildTracks())
                    if (child.GetType().Name == "RecorderTrack")
                        changed |= SetMuted(child, !record);
            }
            if (!changed) return;
            MarkDirty(asset);
            if (!director.playableGraph.IsValid()) return;
            // Rebuilding starts the Timeline over: keep its place when the format changes during Play
            double time = director.time;
            bool playing = director.state == PlayState.Playing;
            director.RebuildGraph();
            director.time = time;
            if (playing && Application.isPlaying) director.Play();
        }

        static bool SetMuted(TrackAsset track, bool muted)
        {
            if (track.muted == muted) return false;
            track.muted = muted;
            MarkDirty(track);
            return true;
        }

        static void MarkDirty(Object target)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(target);
#endif
        }
    }
}
