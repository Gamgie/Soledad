using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// On the Spline camera target (Cameras/Spline Camera target): a keyable rotation for the Spline camera. The Spline
    /// camera only looks along its path (plus the gamepad); a Timeline keys <see cref="weight"/> 1 and world angles here
    /// to aim it independently of the path, e.g. a camera take converted to a spline (Act 3: diving into the pit while
    /// looking down, where a look along a vertical path is undefined). The angles are Unity's Euler angles in world
    /// space (rotation = Quaternion.Euler(pitch, yaw, roll)), kept continuous by the keys (no wrap at 360).
    /// Applied in LateUpdate, after SplineMovement places the target (by progress it rides in LateUpdate too, order 0,
    /// since Oxipital 1.7.10) and before Cinemachine's brain (100), only when SplineMovement has moved the target (the
    /// target keeps its pose while the Spline camera is not shown).
    /// </summary>
    [OSCQuery.DoNotExpose]
    [DefaultExecutionOrder(50)]     // after SplineMovement's LateUpdate (0), before CinemachineBrain's (100)
    public class SplineCameraLook : MonoBehaviour
    {
        [Tooltip("0 = the Spline camera's own rotation (along the path), 1 = the angles below.")]
        [Range(0f, 1f)] public float weight;
        [Tooltip("World Euler angles (degrees): x.")]
        public float pitch;
        [Tooltip("World Euler angles (degrees): y.")]
        public float yaw;
        [Tooltip("World Euler angles (degrees): z.")]
        public float roll;

        Quaternion _written = new Quaternion(0f, 0f, 0f, 0f);

        /// <summary>The rotation the angles give (world).</summary>
        public Quaternion Rotation => Quaternion.Euler(pitch, yaw, roll);

        void LateUpdate() => Apply();

        /// <summary>Applies the look to the pose SplineMovement gave the target this frame (nothing if it did not move
        /// it since the last call). FilmTimeline calls it in its start cut, right after riding the Spline camera.</summary>
        public void Apply()
        {
            if (weight <= 0f) return;
            Quaternion current = transform.rotation;
            if (current == _written) return;
            _written = weight >= 1f ? Rotation : Quaternion.Slerp(current, Rotation, weight);
            transform.rotation = _written;
        }
    }
}
