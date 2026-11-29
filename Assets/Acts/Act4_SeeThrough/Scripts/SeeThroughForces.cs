using Oxipital;
using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// Act 4: the act's two own force groups (act forces, see <see cref="Act"/>: they feed the act's Orb Groups only,
    /// Roots and Tree; their ActForceMask lets Force Group 1 reach the Roots only and Force Group 2 the Tree only) and
    /// their values to animate, without touching Oxipital.
    /// - Force Group 1, the roots' fall: one dancer under the tree, turned 90 degrees on X so its axis points down,
    ///   felt everywhere (force factor inside and outside 1): its linear force pulls the root particles down, its
    ///   Perlin pulls the curtains into strings.
    /// - Force Group 2, on the camera: one dancer kept on the camera named "Main Camera" (plus
    ///   <see cref="cameraOffset"/>, in the camera's space) and turned like it (dancer rotation 0: the dancer's
    ///   forward is the view direction), felt within <see cref="cameraRadius"/>. Its axial force pulls the particles
    ///   towards the view axis (axis multiplier (0, 0, 1) on the group: along the camera's forward), its orthoaxial
    ///   force swirls them around it, its turbulence (curl) stirs them.
    /// The [Animate] fields reach the Timeline, Chataigne and the Take Recorder through <c>Show/Act4Controller</c>
    /// (SeeThroughForces_...) and are written every frame in Play mode onto the groups. While a <c>drive...</c> switch
    /// is on, those Oxipital fields belong to this script: change them here (or on the controller), not on the group.
    /// Off, the group keeps its own values (tune the other forces on the group itself, then Keep Play Values).
    /// Edit mode writes nothing (the groups only run in Play mode, and the scene keeps its own values).
    /// </summary>
    [DefaultExecutionOrder(-50)]   // after the act controller pushes its values (-100), before the Oxipital groups read theirs
    public class SeeThroughForces : MonoBehaviour
    {
        [Header("Force Group 1: the roots' fall")]
        public StandardForceGroup rootForce;
        [Tooltip("Write the fall and Perlin values below onto Force Group 1.")]
        public bool driveRoots = true;
        [Animate] [Tooltip("Pull down (linear force along the group's axis, turned down). 0.01 = each root drips a curtain, 0.3 = all rain down at once.")]
        [PowerRange(0f, 1f, 3f)] public float rootFall;
        [Animate] [Tooltip("Perlin noise strength: pulls the falling curtains into strings.")]
        [PowerRange(0f, 1f, 3f)] public float rootPerlin;
        [Animate] [Tooltip("Perlin frequency.")]
        [Range(0f, 5f)] public float rootPerlinFrequency = 1f;

        [Header("Force Group 2: on the camera")]
        public StandardForceGroup cameraForce;
        [Tooltip("Keep Force Group 2 on the camera named \"Main Camera\", turned like it.")]
        public bool followCamera = true;
        [Tooltip("Where the force sits from the camera, in the camera's space (m; z = ahead).")]
        public Vector3 cameraOffset;
        [Tooltip("Write the axial, orthoaxial and turbulence values and the radius below onto Force Group 2.")]
        public bool driveCamera = true;
        [Animate] [Tooltip("Axial force: pulls the particles towards the camera's axis (the group's axis multiplier picks it: (0, 0, 1) = the view direction).")]
        [Range(0f, 1f)] public float cameraAxial;
        [Animate] [Tooltip("Orthoaxial force: swirls the particles around the view direction.")]
        [Range(0f, 1f)] public float cameraOrthoaxial;
        [Animate] [Tooltip("Orthoaxial direction: 1 = one way, -1 = the other, 0 = none.")]
        [Range(-1f, 1f)] public float cameraOrthoaxialClockwise = 1f;
        [Animate] [Tooltip("Turbulence (curl noise) strength around the camera.")]
        [Range(0f, 1f)] public float cameraTurbulence;
        [Animate] [Tooltip("Turbulence frequency.")]
        [Range(0f, 5f)] public float cameraTurbulenceFrequency = 1f;
        [Animate] [Tooltip("Radius of the camera's force (m): the force group's dancer size.")]
        [Range(0f, 10f)] public float cameraRadius = 1f;

        void Update()
        {
            if (!Application.isPlaying) return;

            if (driveRoots && rootForce != null)
            {
                rootForce.linearIntensity = rootFall;
                rootForce.perlinIntensity = rootPerlin;
                rootForce.perlinFrequency = rootPerlinFrequency;
            }

            if (cameraForce == null) return;
            if (driveCamera)
            {
                cameraForce.axialIntensity = cameraAxial;
                cameraForce.orthoaxialIntensity = cameraOrthoaxial;
                cameraForce.orthoaxialClockwise = cameraOrthoaxialClockwise;
                cameraForce.curlIntensity = cameraTurbulence;
                cameraForce.curlFrequency = cameraTurbulenceFrequency;
                cameraForce.dancerSize = cameraRadius;
            }
            // The camera moves in LateUpdate (Cinemachine): the force follows one frame later
            if (followCamera)
            {
                var camera = MainCamera.Find();
                if (camera != null)
                    cameraForce.transform.SetPositionAndRotation(camera.TransformPoint(cameraOffset), camera.rotation);
            }
        }
    }
}
