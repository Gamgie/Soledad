using Oxipital;
using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// Act 4: the roots' particle values to animate, without touching Oxipital. The [Animate] fields reach the
    /// Timeline, Chataigne and the Take Recorder through <c>Show/Act4Controller</c> (RootsParticles_...), and are
    /// written every frame in Play mode onto the roots' Orb Group (<c>Tree/Orb Roots</c>). While <see cref="driveOrb"/>
    /// is on, those Oxipital fields belong to this script: change them here (or on the controller), not on the group,
    /// where they would be overwritten. Off, the group keeps its own value. Edit mode writes nothing (the groups only
    /// run in Play mode, and the scene keeps its own values).
    /// </summary>
    [DefaultExecutionOrder(-50)]   // after the act controller pushes its values (-100), before the Oxipital groups read theirs
    public class RootsParticles : MonoBehaviour
    {
        [Tooltip("The roots' Orb Group (Tree/Orb Roots).")]
        public OrbGroup orbGroup;
        [Tooltip("Write the values below onto the Orb Group.")]
        public bool driveOrb = true;
        [Animate] [Tooltip("Particle alpha: the Orb Group's alpha. 0 = invisible.")]
        [Range(0f, 1f)] public float alpha = 0.5f;

        void Update()
        {
            if (!Application.isPlaying) return;
            if (driveOrb && orbGroup != null) orbGroup.alpha = alpha;
        }
    }
}
