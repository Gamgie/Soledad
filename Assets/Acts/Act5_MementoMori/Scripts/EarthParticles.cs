using Oxipital;
using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// Act 5: the particle Earth's values to animate, without touching Oxipital. The [Animate] fields reach the
    /// Timeline, Chataigne and the Take Recorder through <c>Show/Act5Controller</c> (EarthParticles_...), and are
    /// written every frame in Play mode onto the act's Orb Group (<c>Particles/Earth Spin/Orb Earth</c>, custom mesh
    /// Earth) and its Force Group 1 (<c>Particles/Force Group 1</c>: radial, axial, orthoradial, turbulence and Perlin
    /// intensities). While <see cref="driveOrb"/> / <see cref="driveForce"/> is on, those Oxipital fields belong to this script: change them here (or on
    /// the controller), not on the group, where they would be overwritten. Off, the group keeps its own value.
    /// With <see cref="followGlobe"/>, <see cref="spin"/> (the Orb Group's parent) takes the rotation of the Earth's
    /// globe every frame in Play mode, so the particles' map turns with the day like the Earth itself. The group's own
    /// Transform stays as saved (Keep Play Values writes it back into the scene). Edit mode writes nothing (the groups
    /// only run in Play mode, and the scene keeps its own values).
    /// </summary>
    [DefaultExecutionOrder(-50)]   // after the act controller pushes its values (-100), before the Oxipital groups read theirs
    public class EarthParticles : MonoBehaviour
    {
        [Header("Orb Group (Particles/Earth Spin/Orb Earth)")]
        public OrbGroup orbGroup;
        [Tooltip("Write the spawn and alpha below onto the Orb Group.")]
        public bool driveOrb = true;
        [Animate] [Tooltip("Particles spawned: the Orb Group's dancer intensity (its emitter intensity). 0 = none.")]
        [Range(0f, 1f)] public float spawn = 0f;
        [Animate] [Tooltip("Particle alpha: the Orb Group's alpha. 0 = invisible.")]
        [Range(0f, 1f)] public float alpha = 1f;

        [Header("Force Group 1 (Particles/Force Group 1)")]
        [Tooltip("None = the Force Group named \"Force Group 1\" under this object, found in Play mode.")]
        public StandardForceGroup forceGroup;
        [Tooltip("Write the intensities below onto Force Group 1.")]
        public bool driveForce = true;
        [Animate] [Tooltip("Radial force (towards / away from the dancer): radialIntensity.")]
        [Range(0f, 1f)] public float radial = 0f;
        [Animate] [Tooltip("Axial force (towards the dancer's axis): axialIntensity.")]
        [Range(0f, 1f)] public float axial = 0f;
        [Animate] [Tooltip("Orthoradial force (swirl around the dancer): orthoIntensity.")]
        [Range(0f, 1f)] public float orthoradial = 0f;
        [Animate] [Tooltip("Turbulence (curl noise) intensity: curlIntensity.")]
        [Range(0f, 1f)] public float turbulence = 0f;
        [Animate] [Tooltip("Perlin noise intensity: perlinIntensity.")]
        [Range(0f, 1f)] public float perlin = 0f;

        [Header("Turn with the Earth")]
        [Tooltip("Parent of the Orb Group, turned like the globe in Play mode.")]
        public Transform spin;
        [Tooltip("In Play mode, give the spin object the world rotation of the Earth's globe (EarthGlobe), every frame.")]
        public bool followGlobe = true;

        OrbRenderBlend _blend;      // shares the spawn between two looks, if there is one on this object
        EarthGlobe _globe;
        Transform _globeTransform;

        void Update()
        {
            if (!Application.isPlaying) return;
            if (driveOrb && orbGroup != null)
            {
                orbGroup.dancerIntensity = spawn;
                if (_blend == null) TryGetComponent(out _blend);
                if (_blend != null && _blend.groupA == orbGroup) _blend.SetSpawn(spawn);
                orbGroup.alpha = alpha;
            }
            if (driveForce)
            {
                if (forceGroup == null) forceGroup = FindForceGroup();
                if (forceGroup != null)
                {
                    forceGroup.radialIntensity = radial;
                    forceGroup.axialIntensity = axial;
                    forceGroup.orthoIntensity = orthoradial;
                    forceGroup.curlIntensity = turbulence;
                    forceGroup.perlinIntensity = perlin;
                }
            }
        }

        float _nextForceSearch;

        // Searched at most once a second while missing (never assigned in the scene so far)
        StandardForceGroup FindForceGroup()
        {
            if (Time.realtimeSinceStartup < _nextForceSearch) return null;
            _nextForceSearch = Time.realtimeSinceStartup + 1f;
            foreach (var group in GetComponentsInChildren<StandardForceGroup>(true))
                if (group.name == "Force Group 1") return group;
            return null;
        }

        void LateUpdate()
        {
            // EarthGlobe turns its globe in Update; the Oxipital groups read their dancers' rotation in their own
            // Update, so the particles follow one frame late (a fraction of a degree at any day length in use).
            if (!Application.isPlaying || !followGlobe || spin == null) return;
            if (_globeTransform == null)
            {
                if (_globe == null) _globe = GetComponentInParent<Act>()?.GetComponentInChildren<EarthGlobe>();
                if (_globe == null) return;
                _globeTransform = _globe.transform.Find("Globe");
                if (_globeTransform == null) return;
            }
            spin.SetPositionAndRotation(_globeTransform.position, _globeTransform.rotation);
        }
    }
}
