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
