using Oxipital;
using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// Act 3: the act's own particle values to animate, without touching Oxipital. The [Animate] fields reach the
    /// Timeline, Chataigne and the Take Recorder through <c>Show/Act3Controller</c> (AbyssParticles_...), and are
    /// written every frame in Play mode onto the act's Orb Group (spawn) and Force Group 1 (turbulence and Perlin).
    /// While a <c>drive...</c> switch is on, those Oxipital fields belong to this script: change them here (or on the
    /// controller), not on the group, where they would be overwritten. Off, the group keeps its own value. Edit mode
    /// writes nothing (the groups only run in Play mode, and the scene keeps its own values).
    /// The particles spawn at a steady rate, so the orb takes one whole particle life to fill. With
    /// <see cref="preload"/> that life is simulated when the act starts, with the values keyed at 0, while the act's
    /// Timeline is held at its start: the first image, in a preview and in a Recorder render, has all the particles.
    /// </summary>
    [DefaultExecutionOrder(-50)]   // after the act controller pushes its values (-100), before the Oxipital groups read theirs
    public class AbyssParticles : MonoBehaviour
    {
        [Header("Orb Group (Particles/Orb Group)")]
        public OrbGroup orbGroup;
        [Tooltip("Write the spawn below onto the Orb Group.")]
        public bool driveOrb = true;
        [Animate] [Tooltip("Particles spawned: the Orb Group's dancer intensity (its emitter intensity). 0 = none.")]
        [Range(0f, 1f)] public float spawn = 0.589f;
        [Tooltip("Simulate one whole particle life before the act's Timeline starts (preview and render), so the first image has all the particles.")]
        public bool preload = true;
        [Tooltip("Preload time step (s). 1/60 = the VFX's own step, so the particles move as they do while playing; larger is faster but the forces are coarser.")]
        [Range(0.01f, 0.25f)] public float preloadStep = 1f / 60f;
        [Tooltip("Preload steps simulated per frame: lower = shorter freezes, more frames of waiting.")]
        [Range(1, 200)] public int preloadStepsPerFrame = 60;

        [Header("Force Group 1 (Particles/Force Group 1)")]
        public StandardForceGroup forceGroup;
        [Tooltip("Write the turbulence and Perlin values below onto Force Group 1.")]
        public bool driveForce = true;
        [Animate] [Tooltip("Turbulence (curl noise) strength: curlIntensity.")]
        [Range(0f, 1f)] public float turbulence = 0.379f;
        [Animate] [Tooltip("Turbulence frequency: curlFrequency.")]
        [Range(0f, 5f)] public float turbulenceFrequency = 0.2287f;
        [Animate] [Tooltip("Perlin noise strength: perlinIntensity.")]
        [Range(0f, 1f)] public float perlin = 0.0073f;
        [Animate] [Tooltip("Perlin frequency: perlinFrequency.")]
        [Range(0f, 5f)] public float perlinFrequency = 0.42f;

        const int Act = 3;
        const int SettleFrames = 3;     // frames for the keys at 0 to reach the groups and for the groups to send mesh, buffers and rate

        UnityEngine.VFX.VisualEffect _vfx;
        bool _preloading;
        int _readyFrames, _stepsLeft;

        void OnEnable()
        {
            if (!Application.isPlaying || !preload || orbGroup == null) return;
            _vfx = orbGroup.GetComponent<UnityEngine.VFX.VisualEffect>();
            if (_vfx == null || orbGroup.infiniteLife || orbGroup.life <= 0f) return;    // infinite particles spawn at once
            _preloading = true;
            _readyFrames = 0;
            _stepsLeft = Mathf.CeilToInt(orbGroup.life / preloadStep);
            FilmTimeline.Hold(this);
        }

        void OnDisable() => EndPreload();

        void EndPreload()
        {
            _preloading = false;
            FilmTimeline.Release(this);
        }

        // After the groups' Update: this frame's values are on the VFX
        void LateUpdate()
        {
            if (!_preloading) return;
            var start = FilmTimeline.GetStartState(Act);
            if (start == FilmTimeline.StartState.Playing) { EndPreload(); return; }      // it stopped waiting: too late
            if (start == FilmTimeline.StartState.Pending || !MeshLoader.isLoaded) return;
            if (++_readyFrames <= SettleFrames) return;
            int steps = Mathf.Min(_stepsLeft, preloadStepsPerFrame);
            _vfx.Simulate(preloadStep, (uint)steps);
            _stepsLeft -= steps;
            if (_stepsLeft <= 0) EndPreload();
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            if (driveOrb && orbGroup != null) orbGroup.dancerIntensity = spawn;
            if (driveForce && forceGroup != null)
            {
                forceGroup.curlIntensity = turbulence;
                forceGroup.curlFrequency = turbulenceFrequency;
                forceGroup.perlinIntensity = perlin;
                forceGroup.perlinFrequency = perlinFrequency;
            }
        }
    }
}
